// World lane (lanes/world.txt STEP 3, "shader_warmup.gd"): the port of scripts/shader_warmup.gd (Scripts/Game/World/
// ShaderWarmup.cs) against Godot: Goldens/World/warmup_dump.json, made by Goldens/World/make_warmup_dump.gd with the
// game's own warm-up at the pin (its header says what each part holds): the viewport and its camera, where the camera
// is in each of the 12 frames Godot draws and the frame finish() runs in, and the map materials it keeps (by map_kit.gd
// key: the 24 it keeps, the 22 of the prop sets it does not). The Editor of these tests draws nothing (batch mode without
// a graphics device), so they run Godot's frames themselves (Ready, then Process and Draw a frame, as Start, Update and
// LateUpdate do) with the draw seam (ShaderWarmup.Render) recording what each frame would draw, and check what the
// stage does to the rest of the game (no collider, no light, nothing a camera of the game can see) and what finish()
// leaves. What it draws into is held to what the arena scene's own camera draws into (URP's own function for it), at every
// graphics level and for a GPU with and without 2 samples a pixel: a GPU program made for another target is of no use in
// the match. Not checked here: the fighters and NIGHT ALPHA's skins (STEP 2; with them tests/bundle_unit.gd _warmup) and
// what a GPU compiles (a phone's first match: the integrator's APK runs).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Save;
// (UnityEngine.Experimental.Rendering has a ShaderWarmup of its own: Unity's experimental shader prewarm API)
using ShaderWarmup = WolfArena.Game.World.ShaderWarmup;
using static WolfArena.Game.Tests.World.GodotChecks;
using static WolfArena.Game.Tests.World.WorldJson;

namespace WolfArena.Game.Tests.World
{
    public partial class ShaderWarmupTests
    {
        /// The SHA-256 of scripts/shader_warmup.gd at the pin 19eeff1 (its last commit 3226adb): a golden made from
        /// changed code fails here until the port follows it.
        const string SHADER_WARMUP_GD_SHA256 = "55bcc360b26841b3c4497714f113e8e8f575cd9f35fcadb24a7b60243794b469";

        static Dictionary<string, object> golden;

        static Dictionary<string, object> Golden => golden ?? (golden = LoadObject("World", "warmup_dump.json"));

        /// What a draw saw: the camera's place (Godot space, the map's), its world place, and the state around it (read as
        /// it draws: the target and the sky are destroyed with the stage).
        struct Drawn
        {
            public int Frames;
            public Vector3 Origin, X, Y, Z, World;
            public bool CameraOn, LightsOn, SunIsMain, Fog;
            public int TargetId;                     // the target's instance id (0: none)
            public bool IntoTheTarget;               // the camera's target is the viewport's, and the one drawn into
            public bool MapsSky;                     // the camera's Skybox is the map's sky, of the sky's shader
        }

        readonly List<Drawn> drawn = new List<Drawn>();
        readonly List<string> marks = new List<string>();
        Func<long> keepTicks;
        Action<string> keepMark;
        Action<Camera, RenderTexture> keepRender;
        List<Material> keepKept;
        Material keepSkybox;
        bool keepFog, lookBefore;
        Light keepSun;
        int keepLevel, keepMsaa;
        float keepScale;
        Func<UniversalRenderPipelineAsset> keepPipeline;
        Func<RenderTextureDescriptor, int> keepGpu;
        Func<bool> keepHasAGpu;
        GameObject sceneSunGo;
        Light sceneSun;
        ShaderWarmup warm;
        long now;

        [SetUp]
        public void SetUp()
        {
            keepTicks = ShaderWarmup.TicksMsec;
            keepMark = ShaderWarmup.Mark;
            keepRender = ShaderWarmup.Render;
            keepKept = new List<Material>(ShaderWarmup.Kept);
            ShaderWarmup.Kept.Clear();
            keepSkybox = RenderSettings.skybox;
            keepFog = RenderSettings.fog;
            keepSun = RenderSettings.sun;
            lookBefore = MapLook.IsOn;
            keepLevel = QualitySettings.GetQualityLevel();
            keepMsaa = GraphicsLevels.Msaa;
            keepScale = GraphicsLevels.Scale3D;
            keepPipeline = GraphicsLevels.Pipeline;
            keepGpu = GraphicsLevels.GpuSamples;
            keepHasAGpu = ShaderWarmup.HasAGpu;
            drawn.Clear();
            marks.Clear();
            now = 5000;
            ShaderWarmup.TicksMsec = () => now;
            ShaderWarmup.Mark = marks.Add;
            ShaderWarmup.Render = Record;
            // the scene's own sun and fog (the boot screen's, the next screen's): the warm-up's draws must leave them be
            sceneSunGo = new GameObject("ShaderWarmupTests scene sun");
            sceneSun = sceneSunGo.AddComponent<Light>();
            sceneSun.type = LightType.Directional;
            RenderSettings.sun = sceneSun;
            RenderSettings.fog = true;
        }

        [TearDown]
        public void TearDown()
        {
            if (warm != null)
            {
                warm.Free();
                UnityEngine.Object.DestroyImmediate(warm.gameObject);
            }
            warm = null;
            foreach (Material m in ShaderWarmup.Kept)
                if (m != null && !AssetDatabase.Contains(m))
                    UnityEngine.Object.DestroyImmediate(m);
            ShaderWarmup.Kept.Clear();
            ShaderWarmup.Kept.AddRange(keepKept);
            ShaderWarmup.TicksMsec = keepTicks;
            ShaderWarmup.Mark = keepMark;
            ShaderWarmup.Render = keepRender;
            ShaderWarmup.HasAGpu = keepHasAGpu;
            ShaderWarmup.NothingIsMade();
            UnityEngine.Object.DestroyImmediate(sceneSunGo);
            RenderSettings.skybox = keepSkybox;
            RenderSettings.fog = keepFog;
            RenderSettings.sun = keepSun;
            GraphicsLevels.RestoreRenderScales();
            GraphicsLevels.RestoreMsaa();
            GraphicsLevels.GpuSamples = keepGpu;
            GraphicsLevels.Pipeline = keepPipeline;
            GraphicsLevels.Msaa = keepMsaa;
            GraphicsLevels.Scale3D = keepScale;
            if (QualitySettings.GetQualityLevel() != keepLevel)
                QualitySettings.SetQualityLevel(keepLevel, true);
        }

        void Record(Camera cam, RenderTexture rt)
        {
            GodotBasis b = GodotBasis.FromUnity(cam.transform.localRotation);
            drawn.Add(new Drawn
            {
                Frames = warm.Frames,
                Origin = GodotVec.ToGodot(cam.transform.localPosition),
                X = b.X,
                Y = b.Y,
                Z = b.Z,
                World = cam.transform.position,
                CameraOn = cam.enabled,
                LightsOn = StageLights().All(l => l.enabled),
                SunIsMain = RenderSettings.sun == warm.Map.Sun,
                Fog = RenderSettings.fog,
                TargetId = rt != null ? rt.GetInstanceID() : 0,
                IntoTheTarget = rt != null && rt == warm.Target && cam.targetTexture == rt,
                MapsSky = cam.TryGetComponent(out Skybox sky) && sky.material != null && sky.material == MapLook.SkyMaterial
                    && sky.material.shader == MapLook.SkyShader,
            });
        }

        Light[] StageLights() => warm.Stage.GetComponentsInChildren<Light>(true);

        /// Godot's frames: the frame the warm-up enters the tree in (_ready, drawn), then each frame _process and the
        /// draw (none once finish() has run). Returns the frame finish() ran in (-1: not within 100 frames). `between`
        /// runs after each draw, `beforeDraw` before it.
        int RunFrames(Action between = null, Action beforeDraw = null)
        {
            warm = ShaderWarmup.Create();
            warm.Ready();
            beforeDraw?.Invoke();
            warm.Draw();
            between?.Invoke();
            ShaderWarmup w = warm;
            for (int frame = 1; frame <= 100; frame++)
            {
                w.Process();
                if (w.Finished)
                    return frame;
                beforeDraw?.Invoke();
                w.Draw();
                between?.Invoke();
            }
            return -1;
        }

        static Vector3 V(object v)
        {
            double[] n = Nums(v);
            return new Vector3((float)n[0], (float)n[1], (float)n[2]);
        }

        static string Show(Vector3 v) => "(" + v.x.ToString("F6", System.Globalization.CultureInfo.InvariantCulture) + ", "
            + v.y.ToString("F6", System.Globalization.CultureInfo.InvariantCulture) + ", "
            + v.z.ToString("F6", System.Globalization.CultureInfo.InvariantCulture) + ")";

        static void NearV(Vector3 got, Vector3 want, double eps, string what) =>
            Check((got - want).magnitude <= eps, what + ": " + Show(got) + ", Godot " + Show(want));

        // ---------------------------------------------------------------- the golden, the viewport, the camera

        [Test]
        public void Golden_IsTheGamesWarmupAtThePin()
        {
            Dictionary<string, object> meta = Obj(Golden["meta"]);
            Assert.AreEqual("19eeff1", Str(meta["pin"]), "the pin the golden was made at");
            Assert.That(Str(meta["godot"]), Does.StartWith("4.7.2"), "Godot's version");
            Assert.AreEqual(SHADER_WARMUP_GD_SHA256, Str(Obj(meta["sources_sha256"])["scripts/shader_warmup.gd"]),
                "the golden was made from another shader_warmup.gd: port what changed, then update SHADER_WARMUP_GD_SHA256");
        }

        /// FRAMES, the SubViewport (160 x 90, a world of its own, drawn every frame) and its Camera3D (perspective, a
        /// vertical fov of 75, Godot's near and far planes, every visual layer), as the stage's camera and target have
        /// them; the target has the formats and samples of the game's cameras (URP's LDR colour, the device's
        /// depth-stencil, the settings' level's MSAA: TheTargetIsWhatTheArenasCameraDrawsInto).
        [Test]
        public void ViewportAndCamera_AreGodots()
        {
            Dictionary<string, object> vp = Obj(Golden["viewport"]);
            Dictionary<string, object> cg = Obj(Golden["camera"]);
            Assert.AreEqual(Num(Obj(Golden["constants"])["FRAMES"]), ShaderWarmup.FRAMES, "FRAMES");
            Assert.AreEqual(new[] { 160.0, 90.0 }, Nums(vp["size"]), "the golden's viewport");
            Assert.AreEqual(new Vector2Int(160, 90), ShaderWarmup.SIZE, "SIZE");
            Assert.IsTrue(Bool(vp["own_world_3d"]), "Godot's viewport has a world of its own (the stage here)");
            Assert.AreEqual(4.0, Num(vp["render_target_update_mode"]), "UPDATE_ALWAYS: drawn every frame (Draw)");
            Assert.AreEqual(0.0, Num(cg["projection"]), "PROJECTION_PERSPECTIVE");
            Assert.AreEqual(1.0, Num(cg["keep_aspect"]), "KEEP_HEIGHT: the fov is vertical, as Unity's fieldOfView");
            Assert.AreEqual(Num(cg["fov"]), ShaderWarmup.FOV, 1e-6, "fov");
            Assert.AreEqual(Num(cg["near"]), ShaderWarmup.NEAR, 1e-6, "near");
            Assert.AreEqual(Num(cg["far"]), ShaderWarmup.FAR, 1e-6, "far");
            Assert.AreEqual((1 << 20) - 1, (int)Num(cg["cull_mask"]), "Godot's 20 visual layers, all");

            warm = ShaderWarmup.Create();
            Assert.AreEqual("ShaderWarmup", warm.gameObject.name, "the viewport's name");
            Assert.IsNull(warm.transform.parent, "at the root (it outlives the boot screen)");
            Assert.IsNull(warm.Map, "nothing built before Ready (_ready)");
            warm.Ready();
            Camera cam = warm.Camera;
            Assert.IsFalse(cam.enabled, "drawn only by Draw (no frame of the screen draws it)");
            Assert.IsFalse(cam.orthographic);
            Assert.AreEqual(ShaderWarmup.FOV, cam.fieldOfView, 1e-4f);
            Assert.AreEqual(ShaderWarmup.NEAR, cam.nearClipPlane, 1e-6f);
            Assert.AreEqual(ShaderWarmup.FAR, cam.farClipPlane, 1e-3f);
            Assert.AreEqual(~0, cam.cullingMask, "every layer");
            Assert.AreEqual(CameraClearFlags.Skybox, cam.clearFlags, "the environment's sky behind the map");
            Assert.IsTrue(cam.TryGetComponent(out Skybox sky));
            Assert.That(sky.material, Is.SameAs(MapLook.SkyMaterial), "the map's own sky, whatever the scene's skybox");
            RenderTexture rt = warm.Target;
            Assert.That(cam.targetTexture, Is.SameAs(rt));
            Assert.AreEqual(160, rt.width);
            Assert.AreEqual(90, rt.height);
            GraphicsFormat color = SystemInfo.GetGraphicsFormat(DefaultFormat.LDR);
            if (color == GraphicsFormat.None)
                color = QualitySettings.activeColorSpace == ColorSpace.Linear ? GraphicsFormat.R8G8B8A8_SRGB
                    : GraphicsFormat.R8G8B8A8_UNorm;
            GraphicsFormat depth = SystemInfo.GetGraphicsFormat(DefaultFormat.DepthStencil);
            if (depth == GraphicsFormat.None)
                depth = GraphicsFormat.D24_UNorm_S8_UInt;
            Assert.AreEqual(color, rt.graphicsFormat, "URP's colour target without HDR");
            Assert.AreEqual(depth, rt.depthStencilFormat, "the device's depth-stencil");
            Assert.AreEqual(GraphicsLevels.Samples(ArenaLookRules.Msaa(1)), rt.antiAliasing,
                "the arena's MSAA at the settings' level (a new install's: MEDIUM)");
            Assert.IsFalse(rt.useMipMap);
        }

        // ---------------------------------------------------------------- what it draws into

        /// A GPU as Unity tells of it: the count asked for where it has it, else the next lower one (its "MSAA Fallback").
        static Func<RenderTextureDescriptor, int> Gpu(bool hasTwo) => d => d.msaaSamples == 2 && !hasTwo ? 1 : d.msaaSamples;

        /// What URP has a camera of the game that draws to the screen draw into, with `urp` as the asset of its level: its
        /// own function (UniversalRenderPipelineCore.cs CreateRenderTextureDescriptor), called as CreateCameraData does
        /// (UniversalRenderPipeline.cs). `samples`: the count it asks for (this Editor's Null device answers 1 to every one).
        static RenderTextureDescriptor UrpTarget(Camera cam, UniversalRenderPipelineAsset urp, out int samples)
        {
            Assert.That(cam.targetTexture, Is.Null, "the camera draws to the screen");
            samples = cam.allowMSAA && urp.msaaSampleCount > 1 ? urp.msaaSampleCount : 1;
            MethodInfo create = typeof(UniversalRenderPipeline).GetMethod("CreateRenderTextureDescriptor",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(create, Is.Not.Null, "URP's own function: look for its new name, and at what it does now");
            var data = new UniversalCameraData { scaledWidth = 1280, scaledHeight = 720 };
            return (RenderTextureDescriptor)create.Invoke(null, new object[]
            {
                cam, data, cam.allowHDR && urp.supportsHDR, urp.hdrColorBufferPrecision, samples,
                Graphics.preserveFramebufferAlpha, urp.supportsCameraOpaqueTexture,
            });
        }

        /// A GPU program is made for the formats and samples it draws into (Vulkan), so at every level, on a GPU that has 2
        /// samples a pixel and on one that has not, the warm-up's target is what the arena scene's own camera draws into with
        /// the level's own URP asset as the arena leaves it (ArenaSetup.Apply); and the texture is asked for with a count the
        /// GPU has. (The phone test of 22 Dec: it asked for 2 where the GPU has none, got 1, and URP began its pass with 2:
        /// all 12 draws of every start at HIGH failed.)
        [Test]
        public void TheTargetIsWhatTheArenasCameraDrawsInto([Values] bool gpuHasTwo, [Values(0, 1, 2, 3)] int level)
        {
            Func<RenderTextureDescriptor, int> gpu = Gpu(gpuHasTwo);
            GraphicsLevels.GpuSamples = gpu;
            var urp = UnityEngine.Object.Instantiate((UniversalRenderPipelineAsset)QualitySettings.GetRenderPipelineAssetAt(level));
            Scene boot = SceneManager.GetActiveScene();
            Scene arena = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Additive);
            RenderTexture rt = null;
            try
            {
                GraphicsLevels.Pipeline = () => urp;
                GraphicsLevels.Msaa = 0;                                        // (the lobby has gone)
                GraphicsLevels.Scale3D = ArenaLookRules.Scale3D(level);         // as the arena puts the level on
                Camera cam = arena.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Camera>(true)).Single();
                RenderTextureDescriptor match = UrpTarget(cam, urp, out int samples);
                RenderTextureDescriptor warmUp = ShaderWarmup.TargetAt(level);
                Assert.AreEqual(match.graphicsFormat, warmUp.graphicsFormat, "the colour format");
                Assert.AreEqual(match.depthStencilFormat, warmUp.depthStencilFormat, "the depth-stencil format");
                Assert.AreEqual(match.sRGB, warmUp.sRGB, "sRGB");
                Assert.AreEqual(samples, warmUp.msaaSamples, "the samples a pixel");
                Assert.AreEqual(warmUp.msaaSamples, gpu(warmUp), "a count this GPU has: the texture gets what it asks for");
                Assert.AreEqual(level < 2 ? 1 : gpuHasTwo ? 2 : 4, warmUp.msaaSamples, "smooth edges from HIGH up");
                rt = new RenderTexture(warmUp);
                // URP's pass takes the target's own count while its asset has MSAA, else 1 (CreateCameraData, ImportBackBuffers)
                Assert.AreEqual(warmUp.msaaSamples, urp.msaaSampleCount > 1 ? rt.antiAliasing : 1, "the pass URP begins for it");
            }
            finally
            {
                if (rt != null)
                    UnityEngine.Object.DestroyImmediate(rt);
                SceneManager.SetActiveScene(boot);
                EditorSceneManager.CloseScene(arena, true);      // (unsaved: the scene file stays as it is)
                GraphicsLevels.RestoreRenderScales();
                GraphicsLevels.RestoreMsaa();
                GraphicsLevels.Pipeline = keepPipeline;
                UnityEngine.Object.DestroyImmediate(urp);
            }
        }

        /// The first match draws at the settings' level (ArenaSetup.Apply), and Unity starts on the last run's: the warm-up
        /// puts it on before anything is built or drawn, and its target is that level's.
        [Test]
        public void TheSettingsLevelIsOnBeforeAnythingIsDrawn([Values(0, 1, 2, 3)] int level)
        {
            GraphicsLevels.GpuSamples = Gpu(false);
            GameState game = AutoGraphicsTests.NewGame();
            game.Settings["graphics"] = (long)level;
            Services.Reset();
            try
            {
                Services.Register(game);
                QualitySettings.SetQualityLevel(level == 0 ? 3 : 0, true);       // the last run's
                var at = new List<int>();
                RunFrames(beforeDraw: () => at.Add(QualitySettings.GetQualityLevel() * 10 + warm.Target.antiAliasing));
                Assert.AreEqual(3 * ShaderWarmup.FRAMES, at.Count, "the frames drawn");
                Assert.That(at.Distinct(), Is.EqualTo(new[] { level * 10 + (level < 2 ? 1 : 4) }), "the level and the target's samples");
            }
            finally
            {
                Services.Reset();
            }
        }

        /// Which picture the glow can be kept in is found out while the game loads (a trial draws and waits for the GPU), before
        /// the warm-up draws anything, once in a run, and on LOW too, which has no glow: a player can go to HIGH in a match.
        [Test]
        public void TheGlowIsTriedUnderLoadingOnEveryLevel([Values(0, 1, 2, 3)] int level)
        {
            var says = GlowPass.UnitySays;
            var trial = GlowPass.Trial;
            GameState game = AutoGraphicsTests.NewGame();
            game.Settings["graphics"] = (long)level;
            Services.Reset();
            try
            {
                Services.Register(game);
                int tried = 0;
                GlowPass.UnitySays = (f, usage) => usage != GraphicsFormatUsage.Linear;     // (what Unity says of a phone's)
                GlowPass.Trial = (f, samples) =>
                {
                    tried++;
                    Assert.That(drawn, Is.Empty, "before the warm-up's first draw");
                    return null;
                };
                var at = new List<int>();
                RunFrames(beforeDraw: () => at.Add(tried));
                Assert.That(at.Distinct(), Is.EqualTo(new[] { 1 }), "one trial, before the first draw");
                Assert.That(GlowPass.Prepare(), Is.True);
                Assert.That(GlowPass.Format, Is.EqualTo(GlowPass.FORMATS[0]));
                Assert.That(tried, Is.EqualTo(1), "never again: a match's first frame with the glow only asks for the answer");
            }
            finally
            {
                GlowPass.UnitySays = says;
                GlowPass.Trial = trial;
                Services.Reset();
            }
        }

        // ---------------------------------------------------------------- each graphics level once in a run of the app

        /// A run of the app on a phone (this Editor draws nothing), its settings at `graphics`; `run` with them.
        void OnAPhone(int graphics, Action<GameState> run)
        {
            GameState game = AutoGraphicsTests.NewGame();
            game.Settings["graphics"] = (long)graphics;
            Services.Reset();
            try
            {
                Services.Register(game);
                ShaderWarmup.HasAGpu = () => true;
                ShaderWarmup.NothingIsMade();
                run(game);
            }
            finally
            {
                Services.Reset();
            }
        }

        /// The frames of a page that waits for the level's programs (the match card, the lobby's plate), with the warm-up's own
        /// Start, Update and LateUpdate: how many it waited (-1: more than 100).
        int Wait(Action<int> eachFrame = null)
        {
            for (int frame = 0; frame <= 100; frame++)
            {
                if (ShaderWarmup.Prepare())
                    return frame;
                warm = ShaderWarmup.Running;
                if (warm.Stage == null)
                    warm.Ready();
                else
                    warm.Process();
                if (warm != null)
                    warm.Draw();
                eachFrame?.Invoke(frame);
            }
            return -1;
        }

        /// The app starts with MEDIUM saved and makes its programs; then other levels are picked: each finds its own made before
        /// the next match, and none is made twice. The materials that keep the shaders loaded are kept once, whatever the levels.
        [Test]
        public void EachLevelsProgramsAreMadeOnceBeforeTheMatchThatNeedsThem()
        {
            OnAPhone(1, game =>
            {
                RunFrames();                                            // the app's start
                Assert.That(ShaderWarmup.IsPrepared(), Is.True, "MEDIUM, the level saved");
                int kept = ShaderWarmup.Kept.Count;
                var had = new HashSet<int> { 1 };
                foreach (int level in new[] { 1, 2, 1, 2, 3, 0, 3 })
                {
                    bool first = had.Add(level);
                    drawn.Clear();
                    game.Settings["graphics"] = (long)level;
                    Assert.That(ShaderWarmup.IsPrepared(), Is.EqualTo(!first), "level " + level);
                    Assert.That(ShaderWarmup.IsMissing(), Is.EqualTo(first), "level " + level);
                    int waited = Wait(_ => Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(level), "drawn at its own level"));
                    Assert.That(waited, Is.EqualTo(first ? 3 * ShaderWarmup.FRAMES + 1 : 0), "level " + level + ": the frames the card waits");
                    Assert.That(drawn.Count, Is.EqualTo(first ? 3 * ShaderWarmup.FRAMES : 0), "level " + level);
                    Assert.That(ShaderWarmup.Running == null, Is.True);
                    Assert.That(ShaderWarmup.Kept.Count, Is.EqualTo(kept), "nothing kept twice");
                }
            });
        }

        /// EXTREME on a phone that does not hold it is HIGH: the same programs, so nothing is made twice.
        [Test]
        public void ExtremeNeedsNoProgramsOfItsOwnWhereItIsDrawnAsHigh()
        {
            ThisPhone.Mobile = () => true;
            ThisPhone.MemoryMb = () => 3700;
            ThisPhone.Gpu = () => "Mali-G57 MC2";
            try
            {
                OnAPhone(2, game =>
                {
                    RunFrames();
                    game.Settings["graphics"] = 3L;
                    Assert.That((ShaderWarmup.LevelNow(), ShaderWarmup.IsMissing(), ShaderWarmup.IsPrepared()), Is.EqualTo((2, false, true)));
                    ThisPhone.MemoryMb = () => 7400;
                    ThisPhone.Gpu = () => "Adreno (TM) 740";
                    Assert.That((ShaderWarmup.LevelNow(), ShaderWarmup.IsMissing()), Is.EqualTo((3, true)), "a phone that holds it");
                });
            }
            finally
            {
                ThisPhone.AskTheDevice();
            }
        }

        /// A level picked while another's programs are made: never two warm-ups at once, and the new one gets its own after it.
        [Test]
        public void ALevelPickedMeanwhileGetsItsOwnAfterwards()
        {
            OnAPhone(1, game =>
            {
                var warmUps = new HashSet<int>();
                int waited = Wait(frame =>
                {
                    if (ShaderWarmup.Running != null)
                        warmUps.Add(ShaderWarmup.Running.GetInstanceID());
                    if (frame < 5)
                        Assert.That(ShaderWarmup.IsMissing(), Is.False, "MEDIUM is on its way");
                    if (frame == 5)
                    {
                        game.Settings["graphics"] = 2L;
                        Assert.That(ShaderWarmup.IsMissing(), Is.True, "HIGH is not");
                    }
                });
                Assert.That(waited, Is.EqualTo(2 * (3 * ShaderWarmup.FRAMES + 1)), "HIGH's own after MEDIUM's");
                Assert.That(warmUps.Count, Is.EqualTo(2), "one after the other");
                Assert.That(ShaderWarmup.IsPrepared(), Is.True, "HIGH");
                game.Settings["graphics"] = 1L;
                Assert.That(ShaderWarmup.IsPrepared(), Is.False, "MEDIUM's last draws were HIGH's");
            });
        }

        /// A level that cannot be prepared (its stage cannot be built, its draws report errors) is not tried before every match:
        /// the player would wait each time for nothing.
        [Test]
        public void ALevelThatCannotBePreparedIsTriedOnce()
        {
            OnAPhone(1, game =>
            {
                ShaderWarmup.TicksMsec = () => throw new InvalidOperationException("ShaderWarmupTests: no clock");
                LogAssert.Expect(LogType.Error, new Regex("^WolfArena: the shader warm-up could not build its stage.*no clock"));
                Assert.That(Wait(), Is.EqualTo(1));
                Assert.That(Wait(), Is.EqualTo(0), "not again");
                ShaderWarmup.TicksMsec = () => now;
                game.Settings["graphics"] = 2L;
                ShaderWarmup.Render = (cam, rt) =>
                {
                    Record(cam, rt);
                    if (drawn.Count == 1)
                        Debug.LogError("ShaderWarmupTests: the first draw");
                };
                LogAssert.Expect(LogType.Error, "ShaderWarmupTests: the first draw");
                Assert.That(Wait(), Is.EqualTo(3 * ShaderWarmup.FRAMES + 1));
                Assert.That(marks.Single(), Does.StartWith("shader warm-up DID NOT WORK"));
                Assert.That(Wait(), Is.EqualTo(0), "not again");
            });
        }

        /// Without a GPU (an automated run with -nographics) there is nothing to make and nothing to wait for. A match that is
        /// drawn at a level makes its programs itself: there is no warm-up for it afterwards.
        [Test]
        public void NothingIsMadeWithoutAGpuNorAfterAMatchAtThatLevel()
        {
            OnAPhone(1, game =>
            {
                ShaderWarmup.HasAGpu = () => false;
                Assert.That((ShaderWarmup.Prepare(), ShaderWarmup.IsPrepared(), ShaderWarmup.IsMissing()), Is.EqualTo((true, true, false)));
                Assert.That(ShaderWarmup.Running == null, Is.True);
                ShaderWarmup.HasAGpu = () => true;
                Assert.That((ShaderWarmup.IsPrepared(), ShaderWarmup.IsMissing()), Is.EqualTo((false, true)));
                ShaderWarmup.Made(1);                                   // (ArenaSetup.Apply)
                Assert.That((ShaderWarmup.Prepare(), ShaderWarmup.IsMissing()), Is.EqualTo((true, false)));
                Assert.That(ShaderWarmup.Running == null, Is.True);
            });
        }

        // ---------------------------------------------------------------- a draw that failed

        /// Unity reports a draw that failed as an error in the log and throws nothing (the phone test of 22 Dec: 24 error lines,
        /// and Godot's "46 materials in 1.0 s" after them). The mark then says in plain words that the warm-up did not work,
        /// with the draws that failed and the first error; an error between two draws is not the warm-up's.
        [Test]
        public void ADrawThatReportsAnErrorIsSaidInPlainWords()
        {
            var mesh = new Mesh();
            try
            {
                ShaderWarmup.Render = (cam, rt) =>
                {
                    Record(cam, rt);
                    if (drawn.Count == 2)
                        mesh.triangles = new[] { 0, 1, 2 };         // Unity's own code reports it, as it does a failed pass
                    if (drawn.Count == 5)
                        Debug.LogError("ShaderWarmupTests: the fifth draw");
                };
                LogAssert.Expect(LogType.Error, new Regex("out of bounds"));
                LogAssert.Expect(LogType.Error, "ShaderWarmupTests: the fifth draw");
                LogAssert.Expect(LogType.Error, "ShaderWarmupTests: another part of the game");
                RunFrames(between: () =>
                {
                    if (drawn.Count == 7)
                        Debug.LogError("ShaderWarmupTests: another part of the game");
                });
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            Assert.AreEqual(12, drawn.Count, "it goes on drawing: the others may help");
            Assert.AreEqual(1, marks.Count);
            Assert.That(marks[0], Does.Match(
                "^shader warm-up DID NOT WORK, the first match will stutter: 2 of 12 draws reported an error, first \".*out of bounds.*\"$"));
        }

        /// A draw that throws (Unity logs it and goes on with the next frame) counts too.
        [Test]
        public void ADrawThatThrowsIsSaidInPlainWords()
        {
            warm = ShaderWarmup.Create();
            warm.Ready();
            ShaderWarmup.Render = (cam, rt) => throw new InvalidOperationException("ShaderWarmupTests: no device");
            Assert.Throws<InvalidOperationException>(warm.Draw);
            Assert.That(StageLights().Any(l => l.enabled), Is.False, "the stage's lights are off again");
            Assert.That(RenderSettings.sun, Is.SameAs(sceneSun), "and the scene's sun back");
            warm.Finish();
            Assert.AreEqual(new[] { "shader warm-up DID NOT WORK, the first match will stutter: 1 of 1 draws reported an error, "
                + "first \"ShaderWarmupTests: no device\"" }, marks);
        }

        /// A warning is no error: Godot's line.
        [Test]
        public void ADrawThatOnlyWarnsWorked()
        {
            warm = ShaderWarmup.Create();
            warm.Ready();
            ShaderWarmup.Render = (cam, rt) => Debug.LogWarning("ShaderWarmupTests: a warning");
            warm.Draw();
            warm.Finish();
            Assert.AreEqual(new[] { "shader warm-up: " + ShaderWarmup.Kept.Count + " materials in 0.0 s" }, marks);
        }

        // ---------------------------------------------------------------- the frames

        /// Every frame Godot draws, in order: the camera at spawn A (the _ready frame and _frames 1 to 3), at spawn B
        /// (4 to 7), 30 m above the centre looking down (8 to 11), each within 0.1 mm and 1e-5 of Godot's transform;
        /// finish() in the frame _frames reaches 12, which is not drawn. Each draw sees the stage's lights on, its Sun as
        /// URP's main light and URP's fog off, into the same target; between draws the scene's own sun and fog are back
        /// and the lights off.
        [Test]
        public void Frames_AreGodots()
        {
            List<object> frames = Arr(Golden["frames"]);
            var between = new List<string>();
            int finishFrame = RunFrames(
                between: () =>
                {
                    if (RenderSettings.sun != sceneSun)
                        between.Add("the scene's sun not back after draw " + drawn.Count);
                    if (!RenderSettings.fog)
                        between.Add("the scene's fog not back after draw " + drawn.Count);
                    if (StageLights().Any(l => l.enabled))
                        between.Add("a stage light on after draw " + drawn.Count);
                },
                // the scene of the moment may have its fog on (the next screen's, once the boot screen is gone)
                beforeDraw: () => RenderSettings.fog = true);
            Assert.That(between, Is.Empty, string.Join("\n", between));
            Assert.AreEqual((int)Num(Golden["finish"]), finishFrame, "the frame finish() runs in");
            Assert.AreEqual(frames.Count, drawn.Count, "the frames drawn");
            Assert.IsTrue(warm == null, "the warm-up is gone with its finish (queue_free)");
            All(() =>
            {
                for (int i = 0; i < Math.Min(frames.Count, drawn.Count); i++)
                {
                    Dictionary<string, object> g = Obj(frames[i]);
                    Drawn d = drawn[i];
                    string f = "frame " + i + ": ";
                    Check(d.Frames == (int)Num(g["frame"]), f + "_frames " + d.Frames + ", Godot " + Num(g["frame"]));
                    NearV(d.Origin, V(g["origin"]), 1e-4, f + "the camera's place");
                    NearV(d.X, V(g["x"]), 1e-5, f + "the camera's X");
                    NearV(d.Y, V(g["y"]), 1e-5, f + "the camera's Y");
                    NearV(d.Z, V(g["z"]), 1e-5, f + "the camera's Z");
                    NearV(d.World, ShaderWarmup.STAGE + GodotVec.ToUnity(V(g["origin"])), 2e-3, f + "on the stage");
                    Check(!d.CameraOn, f + "the camera is drawn by request only");
                    Check(d.LightsOn, f + "the stage's lights are on while it draws");
                    Check(d.SunIsMain, f + "its Sun is URP's main light (RenderSettings.sun)");
                    Check(!d.Fog, f + "URP's fog off, as the arena draws");
                    Check(d.IntoTheTarget && d.TargetId != 0 && d.TargetId == drawn[0].TargetId,
                        f + "into the viewport's one target");
                    Check(d.MapsSky, f + "with the map's sky");
                }
            });
            Assert.That(RenderSettings.sun, Is.SameAs(sceneSun));
            Assert.That(MapLook.IsOn, Is.EqualTo(lookBefore), "the map's look is off again with the stage");
            Assert.IsTrue(RenderSettings.fog, "the scene's fog back");
        }

        /// The map the camera looks at is the one Godot's warm-up builds (its spawns and zone centre).
        [Test]
        public void Map_IsGodots()
        {
            Dictionary<string, object> g = Obj(Golden["map"]);
            warm = ShaderWarmup.Create();
            warm.Ready();
            All(() =>
            {
                NearV(GodotVec.ToGodot(warm.Map.SpawnA), V(g["spawn_a"]), 1e-6, "spawn_a");
                NearV(GodotVec.ToGodot(warm.Map.SpawnB), V(g["spawn_b"]), 1e-6, "spawn_b");
                NearV(GodotVec.ToGodot(warm.Map.ZoneCenter), V(g["zone_center"]), 1e-6, "zone_center");
                Check(warm.Map.Root.transform.parent == warm.Stage, "the map is built on the stage");
            });
        }

        // ---------------------------------------------------------------- a world of its own

        /// The stage reaches no other part of the game: none of its colliders is on (a ray through it hits nothing), its
        /// lights are off between its draws, and all of it is farther below the origin than any camera of the game sees.
        [Test]
        public void Stage_IsAWorldOfItsOwn()
        {
            warm = ShaderWarmup.Create();
            warm.Ready();
            Collider[] colliders = warm.Stage.GetComponentsInChildren<Collider>(true);
            Assert.That(colliders.Length, Is.GreaterThan(100), "the map's colliders are there");
            Assert.That(colliders.Where(c => c.enabled).Select(c => c.name), Is.Empty, "colliders on");
            Physics.SyncTransforms();
            Vector3 above = warm.Stage.position + GodotVec.ToUnity(new Vector3(-10f, 50f, 0f));
            Assert.That(Physics.RaycastAll(above, Vector3.down, 200f, ~0, QueryTriggerInteraction.Collide), Is.Empty,
                "a ray down through the map's floor and containers hits nothing");
            Light[] lights = StageLights();
            Assert.AreEqual(2, lights.Length, "the map's Sun and Fill");
            Assert.That(lights.Where(l => l.enabled).Select(l => l.name), Is.Empty, "lights on between draws");
            Assert.That(RenderSettings.sun, Is.SameAs(sceneSun), "the scene's sun stays its main light");
            Assert.That(warm.Stage.gameObject.activeInHierarchy, Is.True, "the stage draws");
            Assert.That(warm.Stage.position, Is.EqualTo(ShaderWarmup.STAGE));
            Renderer[] renderers = warm.Stage.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.GreaterThan(10));
            float top = renderers.Max(r => r.bounds.max.y);
            Assert.That(top, Is.LessThan(-ShaderWarmup.FAR - 1000f), "the stage's top, far below every camera's far plane");
        }

        // ---------------------------------------------------------------- what finish() keeps and frees

        /// finish() keeps what Godot's keeps: the materials of the map's meshes, by map_kit.gd key the golden's 24, and
        /// none of the prop sets' (Godot's _keep_materials does not read a MultiMeshInstance3D's mesh: the golden's 22
        /// map_not_kept); the kept materials live on, the rest of the stage is gone: its meshes, the materials not kept,
        /// the camera's target, the map's look.
        [Test]
        public void Finish_KeepsWhatGodotKeeps()
        {
            using IDisposable row = GodotRow.Use();
            Dictionary<string, object> kg = Obj(Golden["kept"]);
            var meshes = new List<Mesh>();
            var materials = new List<Material>();
            var names = new List<string>();            // each material's key, read while it lives
            RenderTexture rt = null;
            Transform stage = null;
            RunFrames(beforeDraw: () =>
            {
                if (rt != null)
                    return;
                rt = warm.Target;
                stage = warm.Stage;
                foreach (MeshFilter mf in stage.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null && !AssetDatabase.Contains(mf.sharedMesh))
                        meshes.Add(mf.sharedMesh);
                foreach (Renderer r in stage.GetComponentsInChildren<Renderer>(true))
                    foreach (Material m in r.sharedMaterials)
                        if (m != null && !materials.Contains(m))
                        {
                            materials.Add(m);
                            names.Add(m.name);
                        }
            });
            var keys = new SortedSet<string>(ShaderWarmup.Kept.Select(m => m.name), StringComparer.Ordinal);
            List<string> want = Arr(kg["map_keys"]).Select(Str).ToList();
            List<string> notKept = Arr(kg["map_not_kept"]).Select(Str).ToList();
            Assert.AreEqual(24, want.Count);
            Assert.AreEqual(22, notKept.Count);
            Assert.AreEqual(want, keys.ToList(), "the kept materials' keys");
            All(() =>
            {
                foreach (Material m in ShaderWarmup.Kept)
                    Check(m != null && m.shader != null, "a kept material lives on: " + (m != null ? m.name : "(destroyed)"));
                Check(ShaderWarmup.Kept.Distinct().Count() == ShaderWarmup.Kept.Count, "each material kept once");
                for (int i = 0; i < materials.Count; i++)
                {
                    Material m = materials[i];
                    if (ShaderWarmup.Kept.Contains(m) || AssetDatabase.Contains(m))
                        Check(m != null, "kept or an asset, alive: " + names[i]);
                    else
                        Check(m == null, "a material not kept is freed with the stage: " + names[i]);
                }
                foreach (string key in notKept)
                    Check(names.Contains(key), "the stage drew " + key);
                Check(meshes.Count > 10 && meshes.All(m => m == null), "the stage's meshes are freed");
                Check(rt == null, "the target is freed");
                Check(stage == null, "the stage is freed");
                Check(MapLook.IsOn == lookBefore, "the map's look is off");
            });
        }

        /// tests/bundle_unit.gd's warm-up: finish() at once, without a frame drawn, keeps the same materials.
        [Test]
        public void Finish_AtOnce()
        {
            using IDisposable row = GodotRow.Use();
            warm = ShaderWarmup.Create();
            warm.Ready();
            ShaderWarmup w = warm;
            w.Finish();
            Assert.IsTrue(w.Finished);
            Assert.IsTrue(warm == null, "gone");
            Assert.AreEqual(0, drawn.Count, "nothing drawn");
            Assert.AreEqual(0, w.Frames);
            List<string> want = Arr(Obj(Golden["kept"])["map_keys"]).Select(Str).ToList();
            Assert.AreEqual(want, ShaderWarmup.Kept.Select(m => m.name).Distinct().OrderBy(n => n, StringComparer.Ordinal)
                .ToList());
            Assert.AreEqual(1, marks.Count);
            w.Finish();
            w.Process();
            w.Draw();
            Assert.AreEqual(1, marks.Count, "finish() runs once; nothing runs after it");
            Assert.AreEqual(0, drawn.Count);
        }

        /// Destroyed before it finished (OnDestroy: the app quits during the boot): the stage goes, nothing is kept, no
        /// mark; finish() does nothing after it.
        [Test]
        public void Free_BeforeFinish_KeepsNothing()
        {
            warm = ShaderWarmup.Create();
            warm.Ready();
            warm.Draw();
            Transform stage = warm.Stage;
            warm.Free();
            Assert.IsTrue(stage == null, "the stage is freed");
            Assert.That(ShaderWarmup.Kept, Is.Empty);
            Assert.That(MapLook.IsOn, Is.EqualTo(lookBefore));
            warm.Finish();
            Assert.That(marks, Is.Empty, "no mark");
            Assert.That(ShaderWarmup.Kept, Is.Empty);
        }

        /// Unity's own (no Godot counterpart: a Godot warm-up has a world of its own). The warm-up can outlive the boot
        /// screen (loading.gd cuts to the next scene STATUS_S, 0.3 s, after starting it, and its frames are the slow ones
        /// on a phone), and the map's look (MapLook) is shared: an arena built in the next scene while the warm-up's map
        /// still holds the look on (SceneFlow.TrainingOnly goes from LOADING straight to the Arena) gets the map's sky and
        /// URP's fog off in its own scene; the warm-up's finish leaves them, and the arena's Dispose gives that scene its
        /// own back.
        [Test]
        public void Warmup_OutlivingItsScene_TheNextScenesMapHasItsLook()
        {
            Scene boot = SceneManager.GetActiveScene();
            warm = ShaderWarmup.Create();
            warm.Ready();
            warm.Draw();
            Assert.That(MapLook.IsOn, Is.True, "the warm-up's map holds the look on");
            Scene next = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Additive);
            var arena = new MapBuilder();
            try
            {
                SceneManager.SetActiveScene(next);
                RenderSettings.skybox = null;               // the arena scene's own: no skybox, the fog on
                RenderSettings.fog = true;
                var parent = new GameObject("ShaderWarmupTests arena");      // (in the active scene: the arena's)
                arena.Build(parent.transform);
                Assert.That(RenderSettings.skybox, Is.SameAs(MapLook.SkyMaterial), "the arena's scene shows the map's sky");
                Assert.That(RenderSettings.fog, Is.False, "URP's fog off in the arena's scene");
                ShaderWarmup w = warm;
                for (int frame = 1; frame <= 100 && !w.Finished; frame++)
                {
                    w.Process();
                    w.Draw();
                }
                Assert.That(w.Finished, Is.True);
                Assert.That(drawn.Count, Is.EqualTo(Arr(Golden["frames"]).Count), "the warm-up drew its frames");
                Assert.That(MapLook.IsOn, Is.True, "the arena's map holds the look on");
                Assert.That(RenderSettings.skybox, Is.SameAs(MapLook.SkyMaterial), "the warm-up's finish leaves the sky");
                Assert.That(RenderSettings.fog, Is.False, "and the fog");
                arena.Dispose();
                Assert.That(MapLook.IsOn, Is.EqualTo(lookBefore));
                Assert.That(RenderSettings.skybox == null, Is.True, "the arena's scene has its own skybox back");
                Assert.That(RenderSettings.fog, Is.True, "and its fog");
            }
            finally
            {
                arena.Dispose();
                SceneManager.SetActiveScene(boot);
                EditorSceneManager.CloseScene(next, true);       // (unsaved: the scene file stays as it is)
            }
        }

        const string ArenaScenePath = "Assets/WolfArena/Scenes/" + SceneNames.Arena + ".unity";

        /// A warm-up that cannot build its stage (a world shader missing from the build, here the clock failing) must
        /// not break the boot: one error, the warm-up gone, nothing kept, no mark, the look off; nothing runs after it.
        [Test]
        public void Ready_ThatFails_RemovesTheWarmup()
        {
            ShaderWarmup.TicksMsec = () => throw new InvalidOperationException("ShaderWarmupTests: no clock");
            warm = ShaderWarmup.Create();
            ShaderWarmup w = warm;
            LogAssert.Expect(LogType.Error, new Regex("^WolfArena: the shader warm-up could not build its stage.*no clock"));
            w.Ready();
            Assert.That(w.Finished, Is.True, "finished");
            Assert.That(warm == null, Is.True, "gone");
            Assert.That(ShaderWarmup.Kept, Is.Empty, "nothing kept");
            Assert.That(MapLook.IsOn, Is.EqualTo(lookBefore), "the look off");
            w.Process();
            w.Draw();
            w.Finish();
            Assert.That(drawn, Is.Empty, "nothing drawn");
            Assert.That(marks, Is.Empty, "no mark");
            LogAssert.NoUnexpectedReceived();
        }

        /// The mark: "shader warm-up: %d materials in %.1f s" % [kept.size(), (ticks - _t0) / 1000.0], with the ticks of
        /// _ready and of finish().
        [Test]
        public void Mark_IsGodots()
        {
            now = 1000;
            warm = ShaderWarmup.Create();
            warm.Ready();
            now = 3470;
            warm.Finish();
            Assert.AreEqual(new[] { "shader warm-up: " + ShaderWarmup.Kept.Count + " materials in 2.5 s" }, marks);
            Assert.That(ShaderWarmup.Kept.Count, Is.GreaterThanOrEqualTo(24));
        }

        /// Without a GameState, the mark goes out as game.gd prints it: "[LoneWolf] <what>" through the game's log.
        [Test]
        public void Mark_WithoutAGameState_GoesToTheLog()
        {
            var log = new Lines();
            Services.Reset();
            try
            {
                Services.Register<ILog>(log);
                keepMark("shader warm-up: 3 materials in 0.4 s");
            }
            finally
            {
                Services.Reset();
            }
            Assert.AreEqual(new[] { "[LoneWolf] shader warm-up: 3 materials in 0.4 s" }, log.Printed);
        }

        /// ... in the builds that log the markers only (Guard.MarksLogged, as GameState.Mark): a release build's Guard
        /// logs none of them.
        [Test]
        public void Mark_WithoutAGameState_GoesToTheLogOnlyInTheBuildsThatLogMarkers()
        {
            var log = new Lines();
            Services.Reset();
            try
            {
                Services.Register<ILog>(log);
                var guard = new Guard("test-device-0001", "dev", null);     // (the game's: LogsMarks false until DataStart)
                Services.Register(guard);
                keepMark("shader warm-up: 3 materials in 0.4 s");
                Assert.AreEqual(new string[0], log.Printed, "a release build's: nothing");
                guard.LogsMarks = true;
                keepMark("shader warm-up: 3 materials in 0.4 s");
            }
            finally
            {
                Services.Reset();
            }
            Assert.AreEqual(new[] { "[LoneWolf] shader warm-up: 3 materials in 0.4 s" }, log.Printed, "a test build's");
        }

        sealed class Lines : ILog
        {
            public readonly List<string> Printed = new List<string>();
            public void Print(string line) => Printed.Add(line);
            public void Warn(string line) => Printed.Add("WARN " + line);
            public void Error(string line) => Printed.Add("ERROR " + line);
        }

        /// MapBuilder.Dispose(keep): the materials given live on, the rest go with the map.
        [Test]
        public void MapBuilderDispose_KeepsTheGivenMaterials()
        {
            var parent = new GameObject("ShaderWarmupTests map");
            var map = new MapBuilder();
            try
            {
                map.Build(parent.transform);
                Material[] all = map.Batches.Values.SelectMany(r => r.sharedMaterials).Distinct().ToArray();
                Assert.That(all.Length, Is.GreaterThan(3));
                var keep = new List<Material> { all[0], all[2] };
                map.Dispose(keep);
                Assert.IsTrue(all[0] != null && all[2] != null, "kept");
                Assert.IsTrue(all[1] == null && all.Skip(3).All(m => m == null || AssetDatabase.Contains(m)),
                    "the others are destroyed");
                foreach (Material m in keep)
                    UnityEngine.Object.DestroyImmediate(m);
            }
            finally
            {
                map.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }
    }
}
