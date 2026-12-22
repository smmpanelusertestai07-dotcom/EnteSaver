// Looks lane: the glow from MEDIUM up (scripts/lobby.gd _apply_quality and scripts/arena.gd apply_graphics: glow_enabled =
// g >= 1; the values: _build_stage's and map_builder.gd _build_environment's), drawn as Godot's Compatibility renderer
// draws it. While it is on for a camera:
//  - the camera's colour target is Godot's 3D buffer: ten bits a colour for values up to 4.0 (BufferPass gives URP that
//    texture in place of its own; the world shaders write their value of the buffer: WorldLook.hlsl, _WorldGlow);
//  - after the last transparent surface LightPass takes what is brighter than the threshold, blurs it over four sizes
//    (GlowRules), adds it to the frame, tones the frame and writes it to the screen: the tone every fragment does for
//    itself without the glow is done once a pixel, and URP's own last copy to the screen falls away.
// ONE SWITCH: Enabled. False, or a level without the glow (LOW), and nothing of this runs: no pass, no texture, the
// shaders tone each fragment as before. Not on for a camera that draws into a texture (the minimap, the results' hero)
// either, but for the two warm-ups': a phone's Vulkan makes a program for each kind of target, so they must draw into the
// match's (ShaderWarmup.cs at the boot, on LOW the plain one: WarmsTheBoot; Effects.WarmUp in a match's prep phase: without
// it the first shot and the first frag would stop the game for their programs). A phone that cannot draw into such a
// texture does without the glow. To compare a phone's frame rate with and without it: a test build started with
// `am start ... --ez wa_glow false` (LaunchExtra).
// Nothing is allocated from frame to frame.
using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Game.World
{
    public static class GlowPass
    {
        /// The shader (Shaders/Resources/Glow.shader), and its passes.
        public const string SHADER = "Glow";
        public const int FILTER = 0, DOWN = 1, UP = 2, FINISH = 3;

        /// What the buffer can be kept in, the first this device draws into, blends and reads smoothed: ten bits a colour, two
        /// of alpha (the first of them on every phone: OpenGL ES 3.0 and Vulkan demand it, with MSAA). On a computer, whose
        /// OpenGL may have neither (the Editor's pictures), also sixteen.
        public static readonly GraphicsFormat[] FORMATS =
        {
            GraphicsFormat.A2B10G10R10_UNormPack32, GraphicsFormat.A2R10G10B10_UNormPack32,
#if UNITY_EDITOR || UNITY_STANDALONE
            GraphicsFormat.R16G16B16A16_UNorm, GraphicsFormat.R16G16B16A16_SFloat,
#endif
        };

        /// The switch: false draws no glow on any level (a phone it costs too much).
        public static bool Enabled { get; set; } = true;

        /// The launch intent's boolean extra that, when false, leaves the glow out of one run (never read in a release build).
        public const string LaunchExtra = "wa_glow";

        /// WorldLook.hlsl _WorldGlow: 1 while the camera's target is the 3D buffer.
        public static readonly int GlowId = Shader.PropertyToID("_WorldGlow");

        static readonly int FromId = Shader.PropertyToID("_GlowFrom");
        static readonly int LightId = Shader.PropertyToID("_GlowLight");
        static readonly int SidesId = Shader.PropertyToID("_GlowSides");
        static readonly int ValuesId = Shader.PropertyToID("_GlowValues");
        static readonly int FrameId = Shader.PropertyToID("_GlowFrame");
        static readonly int EncodedId = Shader.PropertyToID("_GlowEncoded");

        static Material material;
        static bool failed;
        static GraphicsFormat format;
        static BufferPass bufferPass;
        static LightPass lightPass;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Install()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.beginCameraRendering += Begin;
        }

        /// Whether `camera` should draw with the glow: the switch, the level the look draws, the camera's kind.
        public static bool Wanted(Camera camera)
        {
            if (!Enabled || camera.cameraType != CameraType.Game)
                return false;
            if (WarmsTheBoot(camera))
                return ArenaLookRules.Glow(ArenaLookRules.Level(GV.Int(Arena.Setting("graphics"))));
            // (a match's warm-up: its camera sits under the scene's effects)
            if (camera.targetTexture != null && camera.GetComponentInParent<EffectsRunner>() == null)
                return false;
            return MapLook.LobbyDraws ? LobbyLookRules.Glow(LobbyLook.Level) : MapLook.IsOn && ArenaLookRules.Glow(MapLook.Level);
        }

        /// The camera of the boot's warm-up (it sits under it), which makes the programs of the first match. How that match
        /// draws, the look cannot say yet: its level is HIGH until a match sets one (MapLook.Level), and the lobby, which
        /// opens while the warm-up still draws, has a look of its own. So the settings' level decides (Wanted), and the
        /// stage's light stays off (StageLight.Follow).
        internal static bool WarmsTheBoot(Camera camera) =>
            camera.targetTexture != null && camera.GetComponentInParent<ShaderWarmup>() != null;

        /// The values of the look that draws, as Glow.shader's _GlowValues.
        public static Vector4 Values => MapLook.LobbyDraws
            ? new Vector4(LobbyLookRules.GLOW_HDR_THRESHOLD, LobbyLookRules.GLOW_BLOOM, LobbyLookRules.GLOW_INTENSITY,
                GlowRules.White(LobbyLookRules.TONEMAP_WHITE))
            : new Vector4(ArenaLookRules.GLOW_HDR_THRESHOLD, ArenaLookRules.GLOW_BLOOM, ArenaLookRules.GLOW_INTENSITY,
                GlowRules.White(ArenaLookRules.TONEMAP_WHITE));

        /// A clear colour (linear) as the 3D buffer holds it.
        public static Color Stored(Color linear, float exposure) => new Color(
            MapLook.LinearToSrgb(linear.r * exposure) * GlowRules.LUMINANCE, MapLook.LinearToSrgb(linear.g * exposure) * GlowRules.LUMINANCE,
            MapLook.LinearToSrgb(linear.b * exposure) * GlowRules.LUMINANCE, 1f);

        /// Before URP records each camera's frame: the camera's two passes, or none.
        static void Begin(ScriptableRenderContext context, Camera camera)
        {
            bool on = Wanted(camera) && Ready();
            Shader.SetGlobalFloat(GlowId, on ? 1f : 0f);
            if (!on)
                return;
            ScriptableRenderer renderer = camera.GetUniversalAdditionalCameraData().scriptableRenderer;
            renderer.EnqueuePass(bufferPass);
            renderer.EnqueuePass(lightPass);
        }

        // the launch's word, the shader and the format, looked up once
        static bool Ready()
        {
            if (material != null)
                return true;
            if (failed)
                return false;
            var shader = Resources.Load<Shader>(SHADER);
            format = Array.Find(FORMATS, Drawable);         // (None: 0)
            string why = OffAtLaunch() ? "the launch says so (" + LaunchExtra + ")" : shader == null ? "its shader is not in this build"
                : !shader.isSupported ? "its shader does not run here" : format == GraphicsFormat.None ? "no ten-bit picture to draw into"
                : null;
            if (why != null)
            {
                failed = true;
                Debug.LogWarning("WolfArena: no glow: " + why);
                return false;
            }
            material = new Material(shader) { name = "Glow", hideFlags = HideFlags.HideAndDontSave };
            bufferPass = new BufferPass();
            lightPass = new LightPass();
            return true;
        }

        static bool Drawable(GraphicsFormat f) => SystemInfo.IsFormatSupported(f, GraphicsFormatUsage.Render)
            && SystemInfo.IsFormatSupported(f, GraphicsFormatUsage.Blend) && SystemInfo.IsFormatSupported(f, GraphicsFormatUsage.Linear);

        static bool OffAtLaunch()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (BuildInfo.IsReleasePackage(Application.identifier))
                return false;
            try
            {
                var activity = UnityEngine.Android.AndroidApplication.currentActivity;   // Unity's own: not disposed here
                using (var intent = activity != null ? activity.Call<AndroidJavaObject>("getIntent") : null)
                    return intent != null && !intent.Call<bool>("getBooleanExtra", LaunchExtra, true);
            }
            catch (Exception e)
            {
                Debug.LogWarning("WolfArena: the launch's " + LaunchExtra + " could not be read (" + e.Message + ")");
            }
#endif
            return false;
        }

        /// The camera's colour target: the 3D buffer, in all else as URP described its own (which is then never made).
        sealed class BufferPass : ScriptableRenderPass
        {
            public BufferPass()
            {
                renderPassEvent = RenderPassEvent.BeforeRendering;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                UniversalResourceData resources = frame.Get<UniversalResourceData>();
                TextureDesc desc = graph.GetTextureDesc(resources.cameraColor);
                desc.name = "_World3DBuffer";
                desc.format = format;
                desc.clearColor = Stored(desc.clearColor, MapLook.LobbyDraws ? LobbyLookRules.TONEMAP_EXPOSURE : MapLook.TONEMAP_EXPOSURE);
                resources.cameraColor = graph.CreateTexture(desc);
            }
        }

        /// The glow and the tone.
        sealed class LightPass : ScriptableRenderPass
        {
            sealed class Data
            {
                public TextureHandle From, Light, To;
                public int Pass;
                public Vector4 Sides, Values;
                public float Encoded;
            }

            static readonly string[] Names = { "_Glow2", "_Glow4", "_Glow8", "_Glow16" };
            static readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
            readonly TextureHandle[] sizes = new TextureHandle[GlowRules.SIZES];

            public LightPass()
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                UniversalResourceData resources = frame.Get<UniversalResourceData>();
                UniversalCameraData camera = frame.Get<UniversalCameraData>();
                Vector4 values = Values;
                TextureHandle buffer = resources.cameraColor;
                TextureDesc from = graph.GetTextureDesc(buffer);
                for (int i = 0; i < sizes.Length; i++)
                {
                    sizes[i] = graph.CreateTexture(new TextureDesc(GlowRules.Side(from.width, i), GlowRules.Side(from.height, i))
                    {
                        name = Names[i],
                        format = format,
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp,
                        msaaSamples = MSAASamples.None,
                    });
                }
                Add(graph, "Glow filter", buffer, sizes[0], FILTER, values);
                for (int i = 1; i < sizes.Length; i++)
                    Add(graph, "Glow down", sizes[i - 1], sizes[i], DOWN, values);
                for (int i = sizes.Length - 2; i >= GlowRules.SHOWN; i--)
                    Add(graph, "Glow up", sizes[i + 1], sizes[i], UP, values);

                // straight to the screen where the camera fills it and nobody waits for URP's own picture; else as URP's
                // colour target, which URP then brings there
                bool straight = camera.resolveFinalTarget && camera.isDefaultViewport && camera.captureActions == null;
                TextureHandle to = resources.backBufferColor;
                if (!straight)
                {
                    from.name = "_WorldFrame";
                    from.format = camera.cameraTargetDescriptor.graphicsFormat;
                    from.msaaSamples = MSAASamples.None;
                    from.clearBuffer = false;
                    to = graph.CreateTexture(from);
                }
                bool encoded = straight && camera.targetTexture == null && Display.main.requiresSrgbBlitToBackbuffer;
                using (IRasterRenderGraphBuilder builder = graph.AddRasterRenderPass("Glow and tone", out Data data))
                {
                    data.From = buffer;
                    data.Light = sizes[GlowRules.SHOWN];
                    data.To = to;
                    data.Pass = FINISH;
                    data.Sides = default;
                    data.Values = values;
                    data.Encoded = encoded ? 1f : 0f;
                    builder.UseTexture(buffer);
                    builder.UseTexture(data.Light);
                    builder.SetRenderAttachment(to, 0, AccessFlags.WriteAll);
                    builder.SetRenderFunc(static (Data d, RasterGraphContext c) => Draw(d, c));
                }
                if (straight)
                    resources.SwitchActiveTexturesToBackbuffer();
                else
                    resources.cameraColor = to;
            }

            static void Add(RenderGraph graph, string name, TextureHandle from, TextureHandle to, int pass, Vector4 values)
            {
                TextureDesc read = graph.GetTextureDesc(from), drawn = graph.GetTextureDesc(to);
                using IRasterRenderGraphBuilder builder = graph.AddRasterRenderPass(name, out Data data);
                data.From = from;
                data.Light = TextureHandle.nullHandle;
                data.To = to;
                data.Pass = pass;
                data.Sides = new Vector4(0.5f / drawn.width, 0.5f / drawn.height, read.width, read.height);
                data.Values = values;
                data.Encoded = 0f;
                builder.UseTexture(from);
                builder.SetRenderAttachment(to, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (Data d, RasterGraphContext c) => Draw(d, c));
            }

            static void Draw(Data d, RasterGraphContext context)
            {
                block.Clear();
                block.SetTexture(FromId, (Texture)(RTHandle)d.From);
                if (d.Light.IsValid())
                    block.SetTexture(LightId, (Texture)(RTHandle)d.Light);
                Vector4 sides = d.Sides;
                if (d.Pass == FILTER)       // (which row of the texture is the upper one)
                    (sides.x, sides.y) = (0.25f, context.GetTextureUVOrigin(in d.From) == TextureUVOrigin.BottomLeft ? 0.25f : -0.25f);
                block.SetVector(SidesId, sides);
                block.SetVector(ValuesId, d.Values);
                // the screen and a texture can have their first row at opposite ends
                bool turned = context.GetTextureUVOrigin(in d.From) != context.GetTextureUVOrigin(in d.To);
                block.SetVector(FrameId, turned ? new Vector4(1f, -1f, 0f, 1f) : new Vector4(1f, 1f, 0f, 0f));
                block.SetFloat(EncodedId, d.Encoded);
                context.cmd.DrawProcedural(Matrix4x4.identity, material, d.Pass, MeshTopology.Triangles, 3, 1, block);
            }
        }
    }
}
