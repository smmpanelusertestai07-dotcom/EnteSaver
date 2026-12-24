// World lane (lanes/world.txt STEP 3): the graphics levels' 3D render scale and MSAA, what Godot keeps in the root
// viewport's scaling_3d_scale and msaa_3d. PerfGovernor writes the scale (Scripts/Game/World/PerfGovernor.cs); the levels'
// own values (arena.gd apply_graphics, lobby.gd _apply_quality) join here with the levels themselves.
// sp-fixnow (R6-2, weak phones): the scale reaches URP. It is the render scale of the URP asset the quality level
// draws with (GraphicsSettings.currentRenderPipeline), which is what Godot's scaling_3d_scale does to the root viewport;
// each asset the game writes gets its own value back as play ends (Application.quitting), so the Editor's project keeps
// the files as ProjectSetup makes them.
// fix22 (the lobby's edges): so does the MSAA, for the lobby, whose steps are not the arena's (Msaa).
// The samples a GPU has (Samples): the levels ask for 2, as the Godot game does, and Vulkan promises every GPU only 1 and 4
// (its "Required Limits"); many Mali GPUs have no 2. Godot draws with OpenGL ES, whose driver gives at least what is asked
// (4 for 2). Unity goes down instead (its player setting "MSAA Fallback" is Downgrade; before that setting, 2022.3.12,
// Vulkan went up to 4 too): 2 became 1 and the edges were hard steps. So a level never asks a GPU for a count it has not:
// every place that draws the 3D view, or a texture as it draws (the shader warm-up), takes its samples here.
// speed (weak phones): a level's 3D picture has a most of lines, whatever the screen (ShortSide, PictureSize), and the
// pictures inside the interface keep their own size meanwhile (DrawsAtItsOwnSize). The sun's shadow map is the match's to set
// (SunShadowMap): the assets hold what every phone can take. The lamps of an object are the lobby's to set (Lamps): the assets
// hold a match's.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Game.World
{
    /// The graphics levels (settings.graphics: LOW 0, MEDIUM 1, HIGH 2, EXTREME 3) as the 3D view draws them.
    public static class GraphicsLevels
    {
        static float scale3D = 1f;
        // each URP asset's render scale as the project ships it (ProjectSetup: LOW 0.8, the others 1.0), kept the first
        // time the game writes that asset
        static readonly Dictionary<UniversalRenderPipelineAsset, float> shipped =
            new Dictionary<UniversalRenderPipelineAsset, float>();
        static bool endHooked, ended;

        /// The 3D view's render scale: Godot's root viewport scaling_3d_scale (1.0, project.godot's), the 3D picture
        /// rendered that much smaller and upscaled bilinear while the HUD, 2D, keeps the screen's full resolution. A
        /// scene sets its level's own scale (arena.gd apply_graphics: LOW 0.7, MEDIUM 0.85, HIGH and EXTREME 1.0;
        /// lobby.gd _apply_quality: LOW 0.85, else 1.0; Unity's own: less on a screen with more lines than the level draws,
        /// ArenaLookRules.Scale3D, LobbyLookRules.Scale3D) right after the level's QualitySettings, and hands it to
        /// PerfGovernor.Attach, whose dynamic resolution lowers it on a slow phone (PerfGovernor.Process). Every set
        /// reaches URP (ApplyRenderScale), the same value too: a new quality level draws with its own asset.
        public static float Scale3D
        {
            get => scale3D;
            set
            {
                if (value != scale3D)
                    FrameMarks.Set(FrameMarks.Size3D);
                scale3D = value;
                ApplyRenderScale();
            }
        }

        /// The screen's short side in pixels, which the lines of a level's 3D picture are counted along (PictureSize). Tests put
        /// theirs in.
        public static Func<int> ShortSide = TheScreensShortSide;

        /// The game's own ShortSide.
        public static int TheScreensShortSide() => Mathf.Min(Screen.width, Screen.height);

        /// The URP asset the 3D view draws with now: the quality level's own, else the project's default. None outside
        /// play: the Editor's edit mode keeps the project's assets as they are (its tests set the scale freely). Tests
        /// put theirs in.
        public static Func<UniversalRenderPipelineAsset> Pipeline = () =>
            Application.isPlaying ? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset : null;

        /// Scale3D as the render scale of the asset that draws now (URP keeps it within 0.1 to 3; a scale that is not a
        /// number draws at full size), and its samples (ApplySamples: a new level's asset). The first write to an asset
        /// keeps its own value for RestoreRenderScales.
        public static void ApplyRenderScale()
        {
            UniversalRenderPipelineAsset urp = Drawing();
            if (urp == null)
                return;
            if (!shipped.ContainsKey(urp))
            {
                shipped.Add(urp, urp.renderScale);
                HookEnd();
            }
            urp.renderScale = Wanted;
            ApplySamples(urp);
        }

        static UniversalRenderPipelineAsset Drawing() => ended ? null : Pipeline?.Invoke();

        /// A value of the URP assets that a scene sets while it plays. Each asset's own is kept the first time it gets
        /// another one, and goes back as play ends.
        sealed class Kept
        {
            readonly Func<UniversalRenderPipelineAsset, int> read;
            readonly Action<UniversalRenderPipelineAsset, int> write;
            readonly Dictionary<UniversalRenderPipelineAsset, int> own = new Dictionary<UniversalRenderPipelineAsset, int>();

            public Kept(Func<UniversalRenderPipelineAsset, int> read, Action<UniversalRenderPipelineAsset, int> write)
            {
                this.read = read;
                this.write = write;
            }

            /// `value` for the asset, 0 for its own again.
            public void Set(UniversalRenderPipelineAsset urp, int value)
            {
                bool kept = own.TryGetValue(urp, out int its);
                int now = read(urp);
                if (value <= 0)
                    value = kept ? its : now;
                if (now == value)
                    return;
                if (!kept)
                {
                    own.Add(urp, now);
                    HookEnd();
                }
                write(urp, value);
            }

            public void Restore()
            {
                foreach (KeyValuePair<UniversalRenderPipelineAsset, int> entry in own)
                {
                    if (entry.Key != null)
                        write(entry.Key, entry.Value);
                }
                own.Clear();
            }
        }

        // ---------------------------------------------------------------- the sun's shadow

        static int sunShadowMap;
        static readonly Kept shadowMaps = new Kept(urp => urp.mainLightShadowmapResolution, (urp, v) => urp.mainLightShadowmapResolution = v);

        /// The sun's shadow map in texels (Godot's directional_shadow_atlas_set_size), for the asset that draws now. A match sets
        /// its level's right after the level's QualitySettings (ArenaSetup.Apply): EXTREME's is bigger than its asset's on a
        /// phone that holds it (ArenaLookRules.SunShadowMap). 0, as the game starts: each asset's own, which they all have back.
        public static int SunShadowMap
        {
            get => sunShadowMap;
            set
            {
                sunShadowMap = Mathf.Max(value, 0);
                if (sunShadowMap == 0)
                {
                    shadowMaps.Restore();
                    return;
                }
                UniversalRenderPipelineAsset urp = Drawing();
                if (urp != null)
                    shadowMaps.Set(urp, sunShadowMap);
            }
        }

        // ---------------------------------------------------------------- the lamps of an object

        static int lamps;
        static readonly Kept lampLimits = new Kept(urp => urp.maxAdditionalLightsCount, (urp, v) => urp.maxAdditionalLightsCount = v);

        /// The most lamps besides the sun that light one object, for the asset that draws now. The assets hold a match's
        /// (ArenaLookRules.Lamps); the lobby sets its stage's right after the level's QualitySettings (LobbyLookRules.LAMPS) and 0
        /// as it goes: each asset's own, which they all have back.
        public static int Lamps
        {
            get => lamps;
            set
            {
                lamps = Mathf.Max(value, 0);
                if (lamps == 0)
                {
                    lampLimits.Restore();
                    return;
                }
                UniversalRenderPipelineAsset urp = Drawing();
                if (urp != null)
                    lampLimits.Set(urp, lamps);
            }
        }

        // ---------------------------------------------------------------- pictures of their own size

        // the cameras that draw a picture of a size of its own
        static readonly List<Camera> pictures = new List<Camera>();

        /// `camera` draws into a texture whose size is the picture's own (the minimap, the results' hero): Scale3D, the 3D view's,
        /// does not make that one smaller, and its hero has all his lamps, as in the lobby. URP has one render scale and one limit
        /// of lamps for every camera and gives a texture the same share of its pixels as the screen (UniversalRenderPipeline.cs
        /// InitializeStackedCameraData, CreateLightData). Until the camera is gone.
        public static void DrawsAtItsOwnSize(Camera camera)
        {
            pictures.RemoveAll(c => c == null);
            if (camera != null && !pictures.Contains(camera))
                pictures.Add(camera);
        }

        /// Whether `camera` films somebody under lamps of his own in such a picture (the results' hero). The levels' short programs know
        /// no lamps, nor whom the hall's sun leaves out: he is drawn the long way (StageLight.Follow). The small map, seen straight
        /// from above, has the match's light.
        public static bool HasLampsOfItsOwn(Camera camera) => camera != null && pictures.Contains(camera) && !camera.orthographic;

        // URP reads the scale and the lamps after it has said that a camera begins, and again for the next one.
        static void BeforeACamera(ScriptableRenderContext context, Camera camera) => SizeFor(camera, true);

        static void AfterACamera(ScriptableRenderContext context, Camera camera) => SizeFor(camera, false);

        /// The render scale and the lamps while `camera` draws (`begins`) and after it: full size and all lamps for a picture of
        /// its own size, else Scale3D and Lamps.
        public static void SizeFor(Camera camera, bool begins)
        {
            if (pictures.Count == 0 || !pictures.Contains(camera))
                return;
            UniversalRenderPipelineAsset urp = Drawing();
            if (urp == null)
                return;
            lampLimits.Set(urp, begins ? LobbyLookRules.LAMPS : lamps);
            if (shipped.ContainsKey(urp))                           // (an asset the game has not written is at its own scale)
                urp.renderScale = begins ? 1f : Wanted;
        }

        static float Wanted => float.IsNaN(scale3D) || float.IsInfinity(scale3D) ? 1f : scale3D;

        static void HookEnd()
        {
            if (endHooked)
                return;
            endHooked = true;
            Application.quitting += End;             // the Editor sends it as play mode ends
        }

        /// Play ends: every asset the game wrote gets its own values back, and none is written again (the scenes still set
        /// theirs as they go, after this).
        public static void End()
        {
            ended = true;
            RestoreRenderScales();
            RestoreMsaa();
            shadowMaps.Restore();
            lampLimits.Restore();
        }

        /// Play begins (also in an Editor that keeps the last play's statics): nothing is set that a match or the lobby sets.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Begin()
        {
            ended = false;
            SunShadowMap = 0;
            Lamps = 0;
            screenHas = 0;
            screenPipeline = null;
            pictures.Clear();
            RenderPipelineManager.beginContextRendering -= BeforeAFrame;
            RenderPipelineManager.beginContextRendering += BeforeAFrame;
            RenderPipelineManager.beginCameraRendering -= BeforeACamera;
            RenderPipelineManager.beginCameraRendering += BeforeACamera;
            RenderPipelineManager.endCameraRendering -= AfterACamera;
            RenderPipelineManager.endCameraRendering += AfterACamera;
        }

        /// Every asset the game wrote gets its own render scale back (play ends; tests). Scale3D stays as it is.
        public static void RestoreRenderScales()
        {
            foreach (KeyValuePair<UniversalRenderPipelineAsset, float> entry in shipped)
            {
                if (entry.Key != null)
                    entry.Key.renderScale = entry.Value;
            }
            shipped.Clear();
        }

        static int msaa;
        // each URP asset's MSAA as the project ships it (ProjectSetup: 1, 1, 2, 2, the arena's), kept the first time the
        // game gives that asset another count
        static readonly Dictionary<UniversalRenderPipelineAsset, int> shippedMsaa =
            new Dictionary<UniversalRenderPipelineAsset, int>();
        /// The first level whose matches have smooth edges (ArenaLookRules.Msaa).
        const int HIGH = 2;
        /// A render scale this close to 1 is full size (URP's kRenderScaleThreshold, UniversalRenderPipeline.cs).
        const float FULL_SIZE = 0.05f;

        /// Whether a view of this render scale has the screen's own size, as URP draws it.
        public static bool FullSize(float scale) => Mathf.Abs(1f - scale) < FULL_SIZE;

        /// The MSAA the 3D view asks for, in samples a pixel (1: none, 2, 4): Godot's root viewport msaa_3d. 0, as the game
        /// starts: each level's own, what its URP asset ships with, which is the arena's (arena.gd apply_graphics: 2 from
        /// HIGH up; ArenaLookRules.Msaa), and 1 on a phone that does not hold HIGH (PhoneHolds.Samples). The lobby sets its stage's
        /// (lobby.gd STAGE_QUALITY: LobbyLookRules.Msaa) right after the level's QualitySettings and 0 as it goes (_exit_tree). What
        /// the view gets is the GPU's answer to it (Samples). Every set reaches URP, the same value too: a new quality level draws
        /// with its own asset.
        public static int Msaa
        {
            get => msaa;
            set
            {
                msaa = Mathf.Max(value, 0);
                if (msaa == 0)
                    RestoreMsaa();
                UniversalRenderPipelineAsset urp = Drawing();
                if (urp != null)
                    ApplySamples(urp);
            }
        }

        // ---------------------------------------------------------------- what the GPU has

        /// The most samples a pixel that is ever asked for (EXTREME's lobby asks for 4).
        const int MOST = 8;
        static Func<RenderTextureDescriptor, int> gpuSamples = AskTheGpu;
        // by colour format: the counts the GPU has besides 1, each its own bit (2, 4 and 8, as Vulkan's VkSampleCountFlags)
        static readonly Dictionary<GraphicsFormat, int> gpuCounts = new Dictionary<GraphicsFormat, int>();
        static readonly HashSet<(int level, int asked)> said = new HashSet<(int level, int asked)>();

        /// The samples the GPU gives a target that asks for its msaaSamples: that count where it has it, another where not.
        /// Asked once for a format. Tests put a GPU of theirs in.
        public static Func<RenderTextureDescriptor, int> GpuSamples
        {
            get => gpuSamples;
            set
            {
                gpuSamples = value;
                gpuCounts.Clear();
                said.Clear();
            }
        }

        // (a run without a GPU, the Null device, says 1 to every count and draws nothing: the levels' own values stay)
        static int AskTheGpu(RenderTextureDescriptor target) =>
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ? target.msaaSamples
                : SystemInfo.GetRenderTextureSupportedMSAASampleCount(target);

        /// The samples a view that asks for `asked` really gets: that count where the GPU has it, else the next higher one it
        /// has (what the OpenGL ES driver gives the Godot game), else none (1).
        public static int Samples(int asked)
        {
            if (asked <= 1)
                return 1;
            int has = Counts(ViewFormats(1, 1));
            for (int n = asked; n <= MOST; n *= 2)
                if ((has & n) != 0)
                    return n;
            return 1;
        }

        // the counts besides 1 the GPU has for `target`'s colour format, asked once
        static int Counts(RenderTextureDescriptor target)
        {
            if (gpuCounts.TryGetValue(target.graphicsFormat, out int has))
                return has;
            for (int n = 2; n <= MOST; n *= 2)
            {
                target.msaaSamples = n;
                if (gpuSamples(target) == n)
                    has |= n;
            }
            gpuCounts.Add(target.graphicsFormat, has);
            return has;
        }

        /// Whether a view kept in `color` (the glow's buffer) can have every count of samples the view's own format can: the
        /// levels' counts are asked for that one (Samples), and a colour with fewer than its depth is an error in every frame.
        public static bool HasTheViewsSamples(GraphicsFormat color)
        {
            RenderTextureDescriptor view = ViewFormats(1, 1), other = view;
            other.graphicsFormat = color;
            int counts = Counts(view);
            return (Counts(other) & counts) == counts;
        }

        /// A texture drawn exactly as the game's 3D view is at a level that asks for `asked` samples: in the formats URP
        /// gives a camera of the game that draws to the screen (UniversalRenderPipelineCore.cs CreateRenderTextureDescriptor)
        /// and with the samples such a level gets. A GPU program made for one works for the other (on Vulkan it is made for
        /// the target's formats and samples).
        public static RenderTextureDescriptor ViewTarget(int width, int height, int asked)
        {
            RenderTextureDescriptor target = ViewFormats(width, height);
            target.msaaSamples = Samples(asked);
            return target;
        }

        // URP's colour target without HDR (MakeRenderTextureGraphicsFormat) and the device's depth-stencil
        static RenderTextureDescriptor ViewFormats(int width, int height)
        {
            GraphicsFormat color = SystemInfo.GetGraphicsFormat(DefaultFormat.LDR);
            if (color == GraphicsFormat.None)
                color = QualitySettings.activeColorSpace == ColorSpace.Linear ? GraphicsFormat.R8G8B8A8_SRGB
                    : GraphicsFormat.R8G8B8A8_UNorm;
            GraphicsFormat depth = SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil);
            if (depth == GraphicsFormat.None)
                depth = GraphicsFormat.D24_UNorm_S8_UInt;
            return new RenderTextureDescriptor(width, height) { graphicsFormat = color, depthStencilFormat = depth };
        }

        /// The asset that draws now gets the samples its level asks for (the scene's, Msaa, else the asset's own, a match's: none on a
        /// phone that does not hold HIGH, ThisPhone.Samples) as this GPU has them. The first other count keeps the asset's own for
        /// RestoreMsaa.
        static void ApplySamples(UniversalRenderPipelineAsset urp)
        {
            bool kept = shippedMsaa.TryGetValue(urp, out int own);
            if (!kept)
                own = urp.msaaSampleCount;
            int asked = msaa > 0 ? msaa : ThisPhone.Samples(HIGH) > 1 ? Mathf.Max(own, 1) : 1;
            int gets = Samples(asked);
            if (gets != asked)
                Say(asked, gets);
            if (gets != urp.msaaSampleCount)
            {
                if (!kept)
                {
                    shippedMsaa.Add(urp, own);
                    HookEnd();
                }
                urp.msaaSampleCount = gets;
            }
        }

        /// Every asset the game wrote gets its own MSAA back (the lobby goes, play ends; tests). Msaa stays as it is.
        public static void RestoreMsaa()
        {
            foreach (KeyValuePair<UniversalRenderPipelineAsset, int> entry in shippedMsaa)
            {
                if (entry.Key != null)
                    entry.Key.msaaSampleCount = entry.Value;
            }
            shippedMsaa.Clear();
        }

        /// A test build's log says it once for a level: "WolfArena: smooth edges at HIGH: 2 samples a pixel asked, this GPU
        /// does not have 2: it draws with 4".
        static void Say(int asked, int gets)
        {
            int level = QualitySettings.GetQualityLevel();
            if (!said.Add((level, asked)) || !Guard.MarksLogged())
                return;
            Debug.Log(GStr.Format("WolfArena: smooth edges at %s: %d samples a pixel asked, this GPU does not have %d: it draws with %d",
                QualitySettings.names[level], (long)asked, (long)asked, (long)gets));
        }

        // ---------------------------------------------------------------- the screen's own buffer

        /// Whether the screen's own buffer can have more than one sample a pixel: only a player's on a phone (never the
        /// Editor's). Tests put theirs in, as for the three below.
        public static Func<bool> ScreenKeepsSamples = () => SystemInfo.supportsMultisampledBackBuffer;

        /// Gives the screen's own buffer `samples` samples a pixel.
        public static Action<int> ScreenSamples = samples =>
        {
            if (ScreenKeepsSamples() && Screen.msaaSamples != samples)
                Screen.SetMSAASamples(samples);
        };

        /// Whether a view that goes into a texture keeps the samples its level asks for. Where a device cannot store them
        /// (OpenGL ES, on the older phones), URP gives every view one (UniversalRenderPipelineCore.cs
        /// CreateRenderTextureDescriptor), and only the screen's own buffer can smooth the edges.
        public static Func<bool> TexturesKeepSamples = () => SystemInfo.supportsStoreAndResolveAction;

        /// Whether this device's screen can be drawn into directly. Where it cannot, URP draws into a texture first.
        public static Func<bool> ScreenTakesAView = () =>
            TakesAView(Display.main.requiresSrgbBlitToBackbuffer, SystemInfo.supportsMultisampleAutoResolve, TexturesKeepSamples());

        /// URP's own answer to that (UniversalRenderer.cs RequiresIntermediateColorTexture): not where linear colours have to be
        /// turned into the screen's first (`needsABlit`), nor where the view has samples and the screen does not turn them into
        /// pixels by itself (`resolves`). A view has none where no texture keeps them (`keeps`): it goes straight into the screen.
        public static bool TakesAView(bool needsABlit, bool resolves, bool keeps) => !needsABlit && (resolves || !keeps);

        /// Whether a level that asks for smooth edges has them only while its view is drawn straight into the screen's own
        /// buffer, so that whatever needs the view in a texture costs them (GlowPass.Wanted).
        public static bool EdgesNeedTheScreen() => !TexturesKeepSamples() && ScreenKeepsSamples() && ScreenTakesAView();

        static int screenHas;                   // the samples the screen was given last (0: not yet) ...
        static object screenPipeline;           // ... and the pipeline that drew then

        static void BeforeAFrame(ScriptableRenderContext context, List<Camera> cameras) =>
            SetTheScreen(cameras, RenderPipelineManager.currentPipeline);

        /// Before a frame is drawn: the screen's own buffer gets the samples that frame needs of it.
        ///  - 1 where the 3D view goes into a texture first (IntoATexture) and the screen only takes the finished picture: on
        ///    every phone with the glow, from MEDIUM up. With the view's 4 samples it was a second buffer of 41 MB at
        ///    2400 x 1080, and its depth as much again.
        ///  - the view's own where URP draws it straight into the screen: the asset's value alone does not change them.
        ///  - 1 where no world is drawn (the loading screen): the interface smooths its own edges.
        /// Only here, once a frame, from what that frame is drawn with: a match or the lobby sets its level, scale, samples and
        /// look one after the other, and a word at each of them made one buffer for the old look and another for the new. The
        /// word is given when it changes, and again to a new pipeline, which gives the screen its asset's count as it is made
        /// (UniversalRenderPipeline.cs, its constructor: QualitySettings.antiAliasing). URP takes a screen down to 1 by itself in
        /// a frame of one camera that goes through a texture (ScriptableRenderer.cs AdjustAndGetScreenMSAASamples); as no word
        /// is repeated, the two cannot change it back and forth.
        public static void SetTheScreen(List<Camera> cameras, object pipeline)
        {
            UniversalRenderPipelineAsset urp = Drawing();
            if (urp == null)
                return;
            int needs = 0;                      // (0: no camera draws to the screen, whose samples then do not matter)
            for (int i = 0; i < cameras.Count; i++)
                needs = Mathf.Max(needs, ScreenNeeds(cameras[i], urp));
            if (needs == 0 || (needs == screenHas && ReferenceEquals(pipeline, screenPipeline)))
                return;
            screenHas = needs;
            screenPipeline = pipeline;
            ScreenSamples?.Invoke(needs);
        }

        static int ScreenNeeds(Camera camera, UniversalRenderPipelineAsset urp)
        {
            if (camera.targetTexture != null || camera.cameraType != CameraType.Game)
                return 0;
            bool world = MapLook.IsOn || LobbyLook.IsOn;
            // (the asset's count as this GPU has it: while the game loads, no scene has given the asset one yet)
            return world && camera.allowMSAA && !IntoATexture(camera, urp) ? Samples(urp.msaaSampleCount) : 1;
        }

        /// Whether URP draws `camera`, one that draws to the screen, into a texture of its own first (UniversalRenderer.cs
        /// RequiresIntermediateColorTexture and HasPassesRequiringIntermediateTexture): the glow, whose passes ask for one, a
        /// render scale that is not full size, HDR, a part of the screen only, a screen that cannot be drawn into. Not asked for,
        /// since no camera of the game has it: URP's post-processing, its copies of the colour and the depth, a stack of cameras,
        /// deferred lights.
        public static bool IntoATexture(Camera camera, UniversalRenderPipelineAsset urp)
        {
            Rect part = camera.rect;
            return GlowPass.Draws(camera) || !FullSize(urp.renderScale) || (urp.supportsHDR && camera.allowHDR)
                || part.x != 0f || part.y != 0f || part.width < 1f || part.height < 1f || !ScreenTakesAView();
        }
    }
}
