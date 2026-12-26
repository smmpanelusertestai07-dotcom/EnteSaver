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
// it the first shot and the first frag would stop the game for their programs). To compare a phone's frame rate with and
// without it: a test build started with `am start ... --ez wa_glow false` (LaunchExtra).
// WHETHER A PHONE CAN: decided once, under LOADING (Prepare, from ShaderWarmup), by trying (Choose, Try). Unity's own word is
// asked only for what it holds a texture to: whether one can be made to draw into (GraphicsFormatUsage.Render; without it
// new RenderTexture throws) and with which samples. Its other words are not about this: Linear and Sample ("regular
// texture sampling") are no for every picture that only the GPU writes, the engine's own HDR frame (B10G11R11, which every
// bloom reads smoothly) among them, and a phone whose driver has all of it had no glow for that no. A phone on which no such
// picture works does without the glow.
// Nothing is allocated from frame to frame.
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Game.World
{
    public static class GlowPass
    {
        /// The shader (Shaders/Resources/Glow.shader), and its passes.
        public const string SHADER = "Glow";
        public const int FILTER = 0, DOWN = 1, UP = 2, FINISH = 3, FINISH_LONG = 4;

        /// The pass that tones the finished picture: the short curve, or Godot's own maths (WorldShort.On).
        public static int LastStep => WorldShort.On ? FINISH : FINISH_LONG;

        /// What the buffer and the glow's sizes can be kept in, the best first; the first that works on this device is taken:
        ///  - ten bits a colour and two of alpha, 4 bytes a pixel: Godot's own. A step is one of the picture's 256.
        ///  - the same with red and blue changed over: no difference to see.
        ///  - floats of 11, 11 and 10 bits, 4 bytes too, what the engine keeps its own HDR frame in on a phone: finer in the
        ///    dark, 2 of 256 in the bright half for red and green and 4 for blue (a clear sky can show faint bands), and a spot
        ///    brighter than Godot's buffer can hold (4.0) glows more than there. Better than no glow, for no more memory.
        ///  - on a computer also sixteen bits, 8 bytes: twice the memory, for nothing a phone's player would see.
        /// Not among them: eight bits (4 bytes): a quarter of the values in them leaves 64 steps, broad bands on every wall.
        public static readonly GraphicsFormat[] FORMATS =
        {
            GraphicsFormat.A2B10G10R10_UNormPack32, GraphicsFormat.A2R10G10B10_UNormPack32, GraphicsFormat.B10G11R11_UFloatPack32,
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
            {
                int level = ThisPhone.Draws(ArenaLookRules.Level(GV.Int(Arena.Setting("graphics"))));
                return InAMatch(level, ThisPhone.Samples(level));
            }
            // (a match's warm-up: its camera sits under the scene's effects)
            if (camera.targetTexture != null && camera.GetComponentInParent<EffectsRunner>() == null)
                return false;
            return MapLook.LobbyDraws ? Shows(LobbyLookRules.Glow(LobbyLook.Level), LobbyLookRules.Msaa(LobbyLook.Level),
                    LobbyLookRules.Scale3D(LobbyLook.Level, GraphicsLevels.ShortSide()))
                : MapLook.IsOn && InAMatch(MapLook.Level, MapLook.Samples);
        }

        static bool InAMatch(int level, int samples) => Shows(ArenaLookRules.Glow(level), samples,
            ArenaLookRules.Scale3D(level, GraphicsLevels.ShortSide()));

        /// A level's glow, unless it would cost the level its smooth edges (`samples`: what it asks for a pixel): the glow needs the
        /// view in a texture, and some older phones smooth edges only in the screen's own buffer. Steps along every edge of the
        /// picture are seen sooner than a lamp that does not shine. A level whose own 3D picture (`scale`) is smaller than the
        /// screen is in a texture anyway and has no such edges to lose. By the level, not by how a frame is drawn: the glow must
        /// not come and go with the dynamic resolution.
        static bool Shows(bool glow, int samples, float scale) =>
            glow && (samples <= 1 || !GraphicsLevels.FullSize(scale) || !GraphicsLevels.EdgesNeedTheScreen());

        /// Whether `camera` draws with the glow, on this device: its view then goes into the 3D buffer, a texture, and the screen
        /// only gets the finished picture (GraphicsLevels.SetTheScreen).
        public static bool Draws(Camera camera) => Wanted(camera) && Prepare();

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
            bool on = Draws(camera);
            Shader.SetGlobalFloat(GlowId, on ? 1f : 0f);
            if (!on)
                return;
            ScriptableRenderer renderer = camera.GetUniversalAdditionalCameraData().scriptableRenderer;
            renderer.EnqueuePass(bufferPass);
            renderer.EnqueuePass(lightPass);
        }

        /// Whether this device draws the glow: the launch's word, the shader and the picture it is kept in, looked up once in a
        /// run. The boot's warm-up asks first, while the game loads and on every level (LOW has no glow, but a player can go to
        /// HIGH in a match): the trial draws and waits for the GPU, which no fight may do. After it this is only an answer.
        public static bool Prepare()
        {
            if (material != null)
                return true;
            if (failed || !Enabled)
                return false;
            var shader = Resources.Load<Shader>(SHADER);
            string why = OffAtLaunch() ? "the launch says so (" + LaunchExtra + ")" : shader == null ? "its shader is not in this build"
                : !shader.isSupported ? "its shader does not run here" : null;
            if (why == null)
            {
                format = Choose(Guard.MarksLogged() ? Debug.Log : (Action<string>)(_ => { }));
                if (format == GraphicsFormat.None)
                    why = "no picture to keep it in works here";
            }
            if (why != null)
            {
                failed = true;
                Debug.LogWarning("WolfArena: no glow: " + why);
                return false;
            }
            if (GraphicsLevels.EdgesNeedTheScreen() && Guard.MarksLogged())
                Debug.Log("WolfArena: the glow only on levels without smooth edges: no texture of this device keeps their samples");
            material = new Material(shader) { name = "Glow", hideFlags = HideFlags.HideAndDontSave };
            bufferPass = new BufferPass();
            lightPass = new LightPass();
            return true;
        }

        /// What the glow is kept in on this device (None: it has not been asked yet, or does without).
        public static GraphicsFormat Format => material != null ? format : GraphicsFormat.None;

        // ---------------------------------------------------------------- which picture this device can keep it in

        static Func<GraphicsFormat, GraphicsFormatUsage, bool> unitySays = SystemInfo.IsFormatSupported;
        static Func<GraphicsFormat, int, string> trial = Try;

        /// Unity's word on a format, and the trial of one with that many samples a pixel (null: it works, else what went wrong).
        /// Tests put a phone of theirs in; the answer is then looked up again.
        public static Func<GraphicsFormat, GraphicsFormatUsage, bool> UnitySays
        {
            get => unitySays;
            set
            {
                unitySays = value;
                Forget();
            }
        }

        public static Func<GraphicsFormat, int, string> Trial
        {
            get => trial;
            set
            {
                trial = value;
                Forget();
            }
        }

        static void Forget()
        {
            if (material != null)
                UnityEngine.Object.DestroyImmediate(material);
            material = null;
            failed = false;
        }

        /// The first of FORMATS that works on this device (None: none does). `say` gets one line for each: "WolfArena: glow
        /// picture A2B10G10R10_UNormPack32 (4 bytes a pixel): Unity says draw yes, blend yes, smooth read no; the view's samples
        /// yes; tried with 4 samples: works: CHOSEN". A trial that fails is tried once in what the view itself is drawn in: if
        /// that fails too, it is the trial that does not work here, and Unity's word on drawing and blending counts, as for the
        /// engine's own ten-bit frame (UniversalRenderPipelineCore.cs MakeUnormRenderTextureGraphicsFormat).
        public static GraphicsFormat Choose(Action<string> say)
        {
            int samples = GraphicsLevels.Samples(ArenaLookRules.Msaa(ArenaLookRules.Level(2)));      // (HIGH's: smooth edges)
            GraphicsFormat view = GraphicsLevels.ViewTarget(1, 1, 1).graphicsFormat, chosen = GraphicsFormat.None;
            bool proved = false;            // the trial works for the view's own format, or does not (broken)
            string broken = null;
            foreach (GraphicsFormat f in FORMATS)
            {
                bool draws = UnitySays(f, GraphicsFormatUsage.Render), blends = UnitySays(f, GraphicsFormatUsage.Blend);
                string line = "WolfArena: glow picture " + f + " (" + Number(GraphicsFormatUtility.GetBlockSize(f)) + " bytes a pixel): Unity says draw "
                    + YesNo(draws) + ", blend " + YesNo(blends) + ", smooth read " + YesNo(UnitySays(f, GraphicsFormatUsage.Linear)) + "; ";
                if (chosen != GraphicsFormat.None)
                {
                    say(line + "not needed");
                    continue;
                }
                if (!draws)
                {
                    say(line + "it cannot be made: no");
                    continue;
                }
                bool alike = GraphicsLevels.HasTheViewsSamples(f);
                line += "the view's samples " + YesNo(alike);
                if (!alike)
                {
                    say(line + ": no");
                    continue;
                }
                string wrong = Trial(f, samples);
                line += "; tried with " + Number(samples) + (samples == 1 ? " sample: " : " samples: ") + (wrong ?? "works");
                if (wrong != null)
                {
                    if (!proved)
                        broken = Trial(view, samples);
                    proved = true;
                    if (broken != null)
                    {
                        line += "; the view's own " + view + " " + broken + ": the trial does not work here, Unity's word counts";
                        wrong = blends ? null : wrong;
                    }
                }
                if (wrong == null)
                    chosen = f;
                say(line + (wrong == null ? ": CHOSEN" : ": no"));
            }
            return chosen;
        }

        static string YesNo(bool yes) => yes ? "yes" : "no";

        static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);

        // the trial's picture, TRIAL pixels a side: all of it drawn in DRAWN, then its right half half and half with OVER
        const int TRIAL = 4;
        static readonly Color DRAWN = new Color(0.25f, 0.5f, 0.125f, 1f), OVER = new Color(1f, 0f, 0.5f, 0.5f);
        // what comes out, in bytes: the left half, between the two (the smooth read), the right half; and how far off is right
        static readonly Color32[] RIGHT = { new Color32(64, 128, 32, 255), new Color32(112, 96, 56, 255), new Color32(159, 64, 80, 255) };
        const int OFF = 6;

        /// A small picture really made in `f` with `samples` samples a pixel, drawn into, blended over (the interface's own
        /// blend, always in a build), read smoothly by the glow's shader into a plain picture, and that one looked at. Null: it
        /// works; else what went wrong. It waits for the GPU: only while the game loads (Prepare).
        public static string Try(GraphicsFormat f, int samples)
        {
            RenderTexture made = null, seen = null, active = RenderTexture.active;
            Texture2D read = null;
            Mesh mesh = null;
            Material blend = null, smooth = null;
            CommandBuffer commands = null;
            try
            {
                Shader sprites = Shader.Find("Sprites/Default"), glow = Resources.Load<Shader>(SHADER);
                if (sprites == null || glow == null)
                    return "has no shader to be tried with";
                made = new RenderTexture(new RenderTextureDescriptor(TRIAL, TRIAL) { graphicsFormat = f, msaaSamples = samples })
                    { name = "Glow trial", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                seen = new RenderTexture(new RenderTextureDescriptor(RIGHT.Length, 1) { graphicsFormat = GraphicsFormat.R8G8B8A8_UNorm, msaaSamples = 1 })
                    { name = "Glow trial, read" };
                if (!made.Create() || !seen.Create())
                    return "was not made";
                // two squares over each other, the second over the right half (0: the middle)
                mesh = new Mesh
                {
                    name = "Glow trial",
                    vertices = new[]
                    {
                        new Vector3(-1f, -1f), new Vector3(-1f, 1f), new Vector3(1f, 1f), new Vector3(1f, -1f),
                        new Vector3(0f, -1f), new Vector3(0f, 1f), new Vector3(1f, 1f), new Vector3(1f, -1f),
                    },
                    colors = new[] { DRAWN, DRAWN, DRAWN, DRAWN, OVER, OVER, OVER, OVER },
                    uv = new Vector2[8],
                    triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 },
                };
                blend = new Material(sprites);
                smooth = new Material(glow);
                var values = new MaterialPropertyBlock();
                values.SetTexture(FromId, made);
                values.SetVector(SidesId, Vector4.zero);        // (the pass then reads one place, five times)
                values.SetVector(FrameId, new Vector4(1f, 1f, 0f, 0f));
                commands = new CommandBuffer { name = "Glow trial" };
                commands.SetRenderTarget(made);
                commands.ClearRenderTarget(false, true, Color.clear);
                commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                commands.DrawMesh(mesh, Matrix4x4.identity, blend, 0, 0);
                commands.SetRenderTarget(seen);
                commands.ClearRenderTarget(false, true, Color.clear);
                commands.DrawProcedural(Matrix4x4.identity, smooth, DOWN, MeshTopology.Triangles, 3, 1, values);
                Graphics.ExecuteCommandBuffer(commands);
                read = new Texture2D(RIGHT.Length, 1, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None);
                RenderTexture.active = seen;
                read.ReadPixels(new Rect(0f, 0f, RIGHT.Length, 1f), 0, 0, false);
                return Wrong(read.GetPixels32());
            }
            catch (Exception e)
            {
                return "threw " + e.GetType().Name + " (" + (e.Message ?? "").Split('\n')[0] + ")";
            }
            finally
            {
                RenderTexture.active = active;
                commands?.Dispose();
                foreach (UnityEngine.Object o in new UnityEngine.Object[] { made, seen, read, mesh, blend, smooth })
                    if (o != null)
                        UnityEngine.Object.DestroyImmediate(o);
            }
        }

        /// What is wrong with the trial's three pixels, in words with their numbers (null: nothing).
        public static string Wrong(Color32[] got)
        {
            bool right = true;
            for (int i = 0; i < RIGHT.Length; i++)
                right &= Math.Abs(got[i].r - RIGHT[i].r) <= OFF && Math.Abs(got[i].g - RIGHT[i].g) <= OFF && Math.Abs(got[i].b - RIGHT[i].b) <= OFF;
            return right ? null : "came out as " + Text(got) + ", not " + Text(RIGHT);
        }

        static string Text(Color32[] pixels) => string.Join(" ", Array.ConvertAll(pixels, p => "(" + Number(p.r) + " " + Number(p.g) + " " + Number(p.b) + ")"));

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
                    data.Pass = LastStep;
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
