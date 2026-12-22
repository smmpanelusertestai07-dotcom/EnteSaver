// World lane (lanes/world.txt STEP 3): the frame-rate governor, tests/run_tests.gd _test_perf_governor at the pin
// 19eeff1, every check of it with Godot's words: the frame target, and the dynamic resolution driven with modelled frame
// times (no viewport) through advance(). Then what the port adds around advance(): attach() (one governor per scene, a
// level's own scale), the frame as _process takes it (automated runs and the first frame skipped, the round's first
// second held, the wanted scale written to the 3D view), the screen's refresh rate (the phone's own, not the rate its
// frames are paced to), and AUTO's measurement (_probe_frame: the settle, the window, refine_level's answer handed to
// finish_auto_graphics).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using static WolfArena.Game.Tests.World.GodotChecks;

namespace WolfArena.Game.Tests.World
{
    public class PerfGovernorTests
    {
        readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            GraphicsLevels.Scale3D = 1f;
            Services.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in made)
                if (go != null)
                    UnityEngine.Object.DestroyImmediate(go);
            made.Clear();
            GraphicsLevels.Scale3D = 1f;
            Services.Reset();
        }

        /// run_tests.gd _test_perf_governor: dynamic resolution, driven with modelled frame times (no viewport): it settles
        /// where the frames fit, never below the floor or above the level's own scale, holds in the first second of a round,
        /// on a single long frame and in the band between its thresholds, undoes a step down that did not help, and backs
        /// off after a step up that had to be undone.
        [Test]
        public void TestPerfGovernor()
        {
            double t60 = 1.0 / 60.0;
            PerfGovernor g = NewGovernor();
            GodotChecks.All(() =>
            {
                Near(PerfGovernor.TargetFps(60, 60.0), 60.0, "60 FPS on a 60 Hz screen");
                Near(PerfGovernor.TargetFps(90, 60.0), 60.0, "a 90 FPS cap on a 60 Hz screen runs at 60");
                Near(PerfGovernor.TargetFps(120, 120.0), 120.0, "120 FPS on a 120 Hz screen");
                Near(PerfGovernor.TargetFps(30, 120.0), 30.0, "a lower frame cap is the target");
                Near(PerfGovernor.TargetFps(60, double.NaN), 60.0, "an unknown refresh rate counts as 60 Hz");
                Near(PerfGovernor.TargetFps(0, 144.0), 144.0, "no frame cap: the screen's rate");
                g.TargetS = t60;
                // GPU-bound (25 ms at full size, growing with the pixels): it settles at 0.85 (18 ms, in the band).
                g.ResetLevel(1.0);
                Run r = Govern(g, s => Math.Max(0.010, 0.025 * s * s), 40.0);
                Near(r.Scale, 0.85, "GPU-bound frames: the 3D scale steps down to where they fit");
                Near(r.Lowest, 0.85, "... and no lower");
                g.ResetLevel(1.0);
                r = Govern(g, s => 0.06 * s * s, 60.0);
                Near(r.Lowest, PerfGovernor.FLOOR, "a very slow GPU: down to the floor, never below");
                // CPU-bound: a step down does not help, so it is undone and lowering pauses.
                g.ResetLevel(1.0);
                r = Govern(g, _ => 0.022, 60.0);
                Check(r.Lowest >= 0.949 && r.Below < 0.2, "CPU-bound frames: a step down that does not help is undone (lowest "
                    + r.Lowest.ToString("F2", CultureInfo.InvariantCulture) + ", lowered "
                    + (r.Below * 100.0).ToString("F0", CultureInfo.InvariantCulture) + " % of the time)");
                // Room to spare: back up one slow step at a time to the level's own scale, never above it.
                g.ResetLevel(0.85);
                g.Scale = 0.6;
                r = Govern(g, _ => t60, 60.0);
                Near(r.Scale, 0.85, "frames on target: back up to the level's own scale");
                Check(r.Highest <= 0.851 && r.Raises == 5, "0.05 at a time, never above it (" + Num(r.Raises) + " steps)");
                // Hysteresis: frames between FAST and SLOW x the target change nothing.
                g.ResetLevel(1.0);
                g.Scale = 0.8;
                r = Govern(g, _ => t60 * 1.1, 60.0);
                Check(IsEqualApprox(r.Scale, 0.8) && r.Lowest >= 0.799 && r.Raises == 0, "frames 10 % over the target: no change");
                // A step up that has to be undone: the next try waits twice as long (no pumping).
                g.ResetLevel(1.0);
                g.Scale = 0.9;
                r = Govern(g, s => s <= 0.901 ? t60 : 0.02, 150.0);
                Check(r.Raises <= 4 && r.Highest <= 0.951 && r.Lowest >= 0.899,
                    "a step up that is too much backs off (" + Num(r.Raises) + " tries in 150 s)");
                g.ResetLevel(1.0);
                r = Govern(g, _ => 0.025, 10.0, 0.5);
                Check(IsEqualApprox(r.Scale, 1.0), "nothing changes in the first second of a round");
                g.ResetLevel(1.0);
                Check(IsEqualApprox(g.Advance(2.0, 99.0), 1.0) && IsEqualApprox(g.Advance(0.6, 99.0), 1.0) && g.AverageFrame == 0.0,
                    "a load or a pause (one long frame) is left out");
            });
        }

        /// attach(): one governor per scene (a child named PerfGovernor), reset to the level's own scale (clamped to
        /// FLOOR..1) each time a scene applies a graphics level; dyn = false measures only.
        [Test]
        public void AttachMakesOneGovernorPerSceneAtTheLevelsScale()
        {
            var scene = new GameObject("Arena");
            made.Add(scene);
            PerfGovernor g = PerfGovernor.Attach(scene, 0.85);
            Assert.That(g.gameObject.name, Is.EqualTo("PerfGovernor"));
            Assert.That(g.transform.parent, Is.SameAs(scene.transform));
            Assert.That(g.Dynamic, Is.True);
            Assert.That(g.Ceiling, Is.EqualTo(0.85).Within(1e-9));
            Assert.That(g.Scale, Is.EqualTo(0.85).Within(1e-9));
            g.Scale = 0.7;
            PerfGovernor again = PerfGovernor.Attach(scene, 0.4, false);
            Assert.That(again, Is.SameAs(g), "the scene's governor (added on the first call)");
            Assert.That(scene.transform.childCount, Is.EqualTo(1));
            Assert.That(again.Dynamic, Is.False, "measuring only (the lobby)");
            Assert.That(again.Ceiling, Is.EqualTo(PerfGovernor.FLOOR).Within(1e-9), "a level's scale is FLOOR at the least");
            Assert.That(again.Scale, Is.EqualTo(PerfGovernor.FLOOR).Within(1e-9), "reset to the level's scale");
            Assert.That(PerfGovernor.Attach(scene, 1.5).Ceiling, Is.EqualTo(1.0).Within(1e-9), "... and 1 at the most");
        }

        /// _process: the frame target from the frame cap and the screen; automated runs and a frame of no length change
        /// nothing; the round's first second (PREP, FIGHT) holds; the wanted scale is what the 3D view gets.
        [Test]
        public void EachFrameTheWantedScaleGoesToThe3DView()
        {
            PerfGovernor g = NewGovernor();
            var auto = new AutoGraphics(AutoGraphicsTests.NewGame(), () => { }) { Autotest = "unit" };
            g.Auto = auto;
            g.ResetLevel(1.0);
            for (int i = 0; i < 600; i++)
                g.Process(0.05, 1, 60, 60.0);
            Assert.That(g.Scale, Is.EqualTo(1.0).Within(1e-9), "automated runs keep the scale (screenshots, budgets)");
            Assert.That(g.TargetS, Is.EqualTo(1.0 / 60.0).Within(1e-12));

            auto.Autotest = "";
            g.Process(0.0, 1, 30, 60.0);
            Assert.That(g.TargetS, Is.EqualTo(1.0 / 60.0).Within(1e-12), "a frame of no length (the first) changes nothing");
            g.Process(0.02, 1, 30, 60.0);
            Assert.That(g.TargetS, Is.EqualTo(1.0 / 30.0).Within(1e-12), "the target: the frame cap or the screen, the lower");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(1f), "frames on target: the level's scale");

            // 50 ms frames at a 30 FPS cap (33 ms): one step down once the round's first second and the settle are over and
            // the average has been over target x SLOW for SLOW_HOLD s.
            int n = 0;
            while (g.Scale > 0.999 && n < 400)
            {
                g.Process(0.05, 1, 30, 60.0);
                n++;
            }
            Assert.That(g.Scale, Is.EqualTo(0.95).Within(1e-9), "a step down");
            Assert.That(n * 0.05, Is.GreaterThan(PerfGovernor.ROUND_HOLD + PerfGovernor.SLOW_HOLD - 0.1).And.LessThan(3.5),
                "after the round's first second and SLOW_HOLD s of long frames");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.95f), "the 3D view follows the governor");

            // A new round (the phase changes to PREP): its first second holds.
            g.Process(0.05, 0, 30, 60.0);
            for (double t = 0.0; t < PerfGovernor.ROUND_HOLD - 0.1; t += 0.05)
                g.Process(0.05, 0, 30, 60.0);
            Assert.That(g.Scale, Is.EqualTo(0.95).Within(1e-9), "nothing changes in the round's first second");

            g.Dynamic = false;
            for (int i = 0; i < 200; i++)
                g.Process(0.05, 1, 30, 60.0);
            Assert.That(g.Scale, Is.EqualTo(0.95).Within(1e-9), "measuring only (the lobby): no dynamic resolution");
        }

        /// The target is the phone's own screen rate (Godot's screen_get_refresh_rate), not Unity's reading, which
        /// Android's frame pacing takes down to 30 on a 60 Hz phone whose frames run long: 33 ms frames there are far over
        /// the target, so AUTO goes down until 60 fits. The paced rate would call them on time and keep the heavy level.
        [Test]
        public void ThePhonesOwnScreenRateSetsTheTargetNotTheRateItsFramesArePacedTo()
        {
            Assert.That(PerfGovernor.ScreenRate(60.0, 30.0), Is.EqualTo(60.0), "a 60 Hz phone, its frames paced to 30");
            Assert.That(PerfGovernor.ScreenRate(30.0, 60.0), Is.EqualTo(30.0), "a screen that runs at 30 itself");
            Assert.That(PerfGovernor.ScreenRate(-1.0, 144.0), Is.EqualTo(144.0), "no phone to ask: Unity's reading");
            Assert.That(PerfGovernor.ScreenRate(double.NaN, 75.0), Is.EqualTo(75.0));
            Assert.That(PerfGovernor.TargetFps(60, PerfGovernor.ScreenRate(-1.0, 0.0)), Is.EqualTo(60.0), "nobody tells: 60");

            var at30 = new List<float>();
            for (int i = 0; i < 90; i++)
                at30.Add(1000f / 30f);
            double phone = 1000.0 / PerfGovernor.TargetFps(60, PerfGovernor.ScreenRate(60.0, 30.0));
            Assert.That(PerfGovernor.RefineLevel(2, at30, 12.0, phone), Is.EqualTo(0), "30 FPS at HIGH on a 60 Hz phone: LOW");
            Assert.That(PerfGovernor.RefineLevel(2, at30, 12.0, 1000.0 / PerfGovernor.TargetFps(60, 30.0)), Is.EqualTo(2),
                "(what the paced rate made of it: HIGH stays, at 30)");
        }

        /// ... and it is asked at the first frame of a level and then every REFRESH_EVERY s, not every frame (on a phone it
        /// is a call into Java, which makes garbage).
        [Test]
        public void TheScreensRateIsAskedEveryTwoSecondsAndAgainForANewLevel()
        {
            var phone = new ScreenPhone { Hz = 60f };
            Services.Register<IPlatform>(phone);
            PerfGovernor g = NewGovernor();
            g.ResetLevel(1.0);
            Assert.That(g.RefreshRate(0.0), Is.EqualTo(60.0), "the first frame asks");
            phone.Hz = 90f;
            for (int i = 0; i < 19; i++)
                Assert.That(g.RefreshRate(0.1), Is.EqualTo(60.0));
            Assert.That(phone.Asked, Is.EqualTo(1), "nothing asked for 1.9 s");
            Assert.That(g.RefreshRate(0.2), Is.EqualTo(90.0), "2 s on: asked again");
            Assert.That(phone.Asked, Is.EqualTo(2));
            phone.Hz = 48f;
            g.ResetLevel(1.0);
            Assert.That(g.RefreshRate(0.01), Is.EqualTo(48.0), "a new level asks at once");

            Services.Reset();
            g.ResetLevel(1.0);
            Assert.That(g.RefreshRate(0.01), Is.EqualTo(Screen.currentResolution.refreshRateRatio.value), "no phone: Unity's reading");
        }

        /// _probe_frame (AUTO graphics): a settle of PROBE_SETTLE s and PROBE_SETTLE_FRAMES frames, then PROBE_TIME s of
        /// frames (PROBE_MIN at least) and refine_level's answer for them hands to finish_auto_graphics; the dynamic
        /// resolution holds meanwhile. A second, lowered measurement may only go down.
        [Test]
        public void AutoMeasuresAWindowOfFramesAndHandsOverRefineLevelsAnswer()
        {
            GameState game = AutoGraphicsTests.NewGame();
            int saves = 0;
            var auto = new AutoGraphics(game, () => saves++, () => 1);
            auto.StartAutoGraphics();
            Assert.That(auto.AutoGraphicsPending, Is.True);
            PerfGovernor g = NewGovernor();
            g.Auto = auto;
            g.ResetLevel(1.0);

            // _process while AUTO measures: the measurement (the frame times and what the driver tells of the busy time; this
            // Editor, without graphics, tells none: then no level up), its answer handed over and saved; the dynamic
            // resolution holds meanwhile.
            int frames = 0;
            while (auto.AutoGraphicsPending && frames < 2000)
            {
                g.Process(1.0 / 60.0, 1, 60, 60.0);
                frames++;
            }
            Assert.That(auto.AutoGraphicsPending, Is.False, "AUTO answered");
            Assert.That(frames, Is.InRange(230, 250), "the settle (1 s) and the window (3 s) at 60 FPS");
            Assert.That(GV.Int(game.Settings["graphics"]), Is.InRange(1, 2), "frames on target: MEDIUM, or HIGH if the driver tells");
            Assert.That(saves, Is.EqualTo(1));
            Assert.That(g.Scale, Is.EqualTo(1.0).Within(1e-9), "the dynamic resolution held");

            auto.StartAutoGraphics();
            g.ResetLevel(1.0);
            Assert.That(g.Probing, Is.False);
            g.ProbeFrame(0.2, 3.0, 5.0);
            Assert.That(g.Probing, Is.True, "the first frame starts the measurement");
            int calls = 0;
            while (g.ProbeCount == 0 && calls < 100)
            {
                g.ProbeFrame(0.2, 3.0, 5.0);
                calls++;
            }
            Assert.That(calls - 1, Is.EqualTo(PerfGovernor.PROBE_SETTLE_FRAMES), "long frames: the settle is PROBE_SETTLE_FRAMES frames");
            g.ResetLevel(1.0);
            g.ProbeFrame(1.0 / 60.0, 3.0, 5.0);
            calls = 0;
            while (g.ProbeCount == 0 && calls < 100)
            {
                g.ProbeFrame(1.0 / 60.0, 3.0, 5.0);
                calls++;
            }
            Assert.That(calls - 1, Is.InRange(60, 61), "short frames: the settle is PROBE_SETTLE s");
            while (auto.AutoGraphicsPending)
                g.ProbeFrame(1.0 / 60.0, 3.0, 5.0);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2), "frames on target, the GPU idle most of the time: a level up");
            Assert.That(g.Probing, Is.False);

            // HIGH measured too slow: a level down, then a second window that may only go down.
            auto.StartAutoGraphics();
            game.Settings["graphics"] = 2L;
            int window = 0;
            while (auto.AutoGraphicsPending && GV.Int(game.Settings["graphics"]) == 2 && window < 2000)
            {
                g.ProbeFrame(0.02, 18.0, 19.0);
                window++;
            }
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(1), "20 ms frames at a 16.7 ms target: a level down");
            Assert.That(auto.AutoGraphicsPending && !auto.AutoGraphicsFirstPass(), Is.True, "a lowered level is measured once more");
            while (auto.AutoGraphicsPending)
                g.ProbeFrame(1.0 / 60.0, 3.0, 5.0);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(1), "the second measurement never goes up");

            // A very slow phone: the window ends after 3 x PROBE_TIME s, even with fewer than PROBE_MIN frames.
            auto.StartAutoGraphics();
            game.Settings["graphics"] = 2L;
            int slow = 0;
            while (GV.Int(game.Settings["graphics"]) == 2 && slow < 100)
            {
                g.ProbeFrame(0.6, 500.0, 600.0);
                slow++;
            }
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(0), "far too slow: two levels down");
            Assert.That(slow - 1 - PerfGovernor.PROBE_SETTLE_FRAMES, Is.InRange(15, 16), "9 s of 0.6 s frames (15 of them, not PROBE_MIN)");
            Assert.That(auto.AutoGraphicsPending, Is.True, "a lowered level is measured once more");
        }

        /// Every pick of AUTO is one line in the log, with what it went by: the phone test of 21 Dec could not tell which
        /// level was on, nor why HIGH stayed at 30 FPS.
        [Test]
        public void EachPickOfAutoIsOneLineInTheLog()
        {
            var lines = new List<string>();
            void Hear(string text, string stack, LogType type)
            {
                if (text.StartsWith("WolfArena: AUTO graphics", StringComparison.Ordinal))
                    lines.Add(text);
            }

            var auto = new AutoGraphics(AutoGraphicsTests.NewGame(), () => { }, () => 2);
            Services.Register<IPlatform>(new ScreenPhone { Hz = 60f });
            PerfGovernor g = NewGovernor();
            g.Auto = auto;
            auto.StartAutoGraphics();
            g.ResetLevel(1.0);
            double hz = g.RefreshRate(0.0);
            string screen = ", target 16.7 ms, screen " + PerfGovernor.ScreenText(60.0, Screen.currentResolution.refreshRateRatio.value);
            LogAssert.Expect(LogType.Log, "WolfArena: AUTO graphics picked LOW (measured at HIGH): median frame 33.3 ms, busy 26.0 ms"
                + screen);
            LogAssert.Expect(LogType.Log, "WolfArena: AUTO graphics picked LOW (measured at LOW): median frame 16.7 ms, busy unknown"
                + screen);
            Application.logMessageReceived += Hear;
            try
            {
                g.Process(1.0 / 30.0, -1, 60, hz);                                  // (sets the target; starts the window)
                for (int i = 0; auto.AutoGraphicsFirstPass() && i < 2000; i++)
                    g.ProbeFrame(1.0 / 30.0, 26.0, 11.0);
                Assert.That(lines, Has.Count.EqualTo(1), "the first pick");
                for (int i = 0; auto.AutoGraphicsPending && i < 2000; i++)
                    g.ProbeFrame(1.0 / 60.0, 5.0, 0.0);
                Assert.That(auto.AutoGraphicsPending, Is.False);
                Assert.That(lines, Has.Count.EqualTo(2), "a lowered level is measured once more: a line of its own");
                for (int i = 0; i < 300; i++)
                    g.Process(1.0 / 60.0, -1, 60, hz);
                Assert.That(lines, Has.Count.EqualTo(2), "nothing between two picks");
            }
            finally
            {
                Application.logMessageReceived -= Hear;
            }
        }

        [Test]
        public void AutosLineReadsTheSameInEveryLanguage()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");     // a decimal comma
                Assert.That(PerfGovernor.PickLine(2, 1, 1000.0 / 30.0, 12.06, 1000.0 / 60.0, 60.000004, 29.97), Is.EqualTo(
                    "WolfArena: AUTO graphics picked MEDIUM (measured at HIGH): median frame 33.3 ms, busy 12.1 ms, target 16.7 ms, "
                    + "screen 60.00 Hz (Android), 29.97 Hz (Unity)"));
                Assert.That(PerfGovernor.ScreenText(-1.0, double.NaN), Is.EqualTo("unknown (Android), unknown (Unity)"));
                Assert.That(PerfGovernor.ScreenText(0.0, double.PositiveInfinity), Is.EqualTo("unknown (Android), unknown (Unity)"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        // ---------------------------------------------------------------- helpers

        PerfGovernor NewGovernor()
        {
            var go = new GameObject("PerfGovernorTests");
            made.Add(go);
            return go.AddComponent<PerfGovernor>();
        }

        /// A phone whose screen runs at Hz.
        sealed class ScreenPhone : IPlatform
        {
            public float Hz;
            public int Asked;

            public float ScreenRefreshRate
            {
                get
                {
                    Asked++;
                    return Hz;
                }
            }

            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
            public bool HasFeature(string tag) => false;
            public void Vibrate(int ms) { }
            public int VirtualKeyboardHeight => 0;
            public string ClipboardGet() => "";
            public void ClipboardSet(string text) { }
            public void OpenUrl(string url) { }
            public float[] SafeAreaInsets => new float[4];
            public bool MicGranted => false;
            public void RequestMic(Action<bool> done) => done?.Invoke(false);
            public string SigningCheck(IList<byte[]> acceptedCertSha256) => "ok";
            public string ArchitectureName => "arm64";
            public bool PerAppIds() => false;
        }

        sealed class Run
        {
            public double Lowest, Highest, Scale, Below;
            public int Raises;
        }

        /// run_tests.gd _govern: runs a governor on frames from model(scale) -> seconds for `seconds`, `roundT` s into the
        /// round (99: mid-round): the final, lowest and highest scale, the share of the time below the ceiling and the
        /// steps up.
        static Run Govern(PerfGovernor g, Func<double, double> model, double seconds, double roundT = 99.0)
        {
            double t = 0.0;
            double below = 0.0;
            var r = new Run { Lowest = g.Scale, Highest = g.Scale };
            while (t < seconds)
            {
                double dt = model(g.Scale);
                double was = g.Scale;
                g.Advance(dt, roundT);
                if (g.Scale > was + 0.001)
                    r.Raises++;
                r.Lowest = Math.Min(r.Lowest, g.Scale);
                r.Highest = Math.Max(r.Highest, g.Scale);
                if (g.Scale < g.Ceiling - 0.001)
                    below += dt;
                t += dt;
            }
            r.Scale = g.Scale;
            r.Below = below / t;
            return r;
        }

        /// Godot's is_equal_approx.
        static bool IsEqualApprox(double a, double b)
        {
            if (a == b)
                return true;
            double tolerance = 0.00001 * Math.Abs(a);
            if (tolerance < 0.00001)
                tolerance = 0.00001;
            return Math.Abs(a - b) < tolerance;
        }

        static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);
    }

    /// sp-fixnow (R6-2, weak phones): GraphicsLevels.Scale3D is the render scale of the URP asset that draws (Godot's
    /// root viewport scaling_3d_scale), and each asset gets the project's own value back as play ends. fix22 (the lobby's
    /// edges): so is GraphicsLevels.Msaa its MSAA (msaa_3d), and the screen's own buffer follows. Two stand-in
    /// assets (the quality levels' own, LOW's 0.8 as ProjectSetup makes it), never the project's.
    public class GraphicsLevelsTests
    {
        UniversalRenderPipelineAsset low, high;
        Func<UniversalRenderPipelineAsset> gamePipeline;
        Action<int> gameScreenSamples;
        Func<RenderTextureDescriptor, int> gameGpuSamples;
        readonly List<int> screen = new List<int>();        // the samples asked for the screen's own buffer
        float scale3D;

        [OneTimeSetUp]
        public void MakeTheAssets()
        {
            low = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            high = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
        }

        [OneTimeTearDown]
        public void RemoveTheAssets()
        {
            UnityEngine.Object.DestroyImmediate(low);
            UnityEngine.Object.DestroyImmediate(high);
        }

        [SetUp]
        public void SetUp()
        {
            gamePipeline = GraphicsLevels.Pipeline;
            scale3D = GraphicsLevels.Scale3D;
            low.renderScale = 0.8f;
            high.renderScale = 1f;
            low.msaaSampleCount = 1;
            high.msaaSampleCount = 2;
            GraphicsLevels.Pipeline = () => low;
            gameScreenSamples = GraphicsLevels.ScreenSamples;
            screen.Clear();
            GraphicsLevels.ScreenSamples = screen.Add;
            gameGpuSamples = GraphicsLevels.GpuSamples;
        }

        [TearDown]
        public void TearDown()
        {
            GraphicsLevels.End();
            GraphicsLevels.Begin();
            GraphicsLevels.GpuSamples = gameGpuSamples;
            GraphicsLevels.Msaa = 0;
            GraphicsLevels.ScreenSamples = gameScreenSamples;
            GraphicsLevels.RestoreRenderScales();
            GraphicsLevels.Pipeline = gamePipeline;
            GraphicsLevels.Scale3D = scale3D;
        }

        [Test]
        public void TheThreeDScaleIsTheRenderScaleOfTheAssetThatDraws()
        {
            GraphicsLevels.Scale3D = 0.7f;
            Assert.That(low.renderScale, Is.EqualTo(0.7f), "arena.gd apply_graphics: LOW's 0.7, not the asset's own 0.8");
            GraphicsLevels.Scale3D = 0.65f;
            Assert.That(low.renderScale, Is.EqualTo(0.65f), "the governor's step down reaches the picture");
            Assert.That(high.renderScale, Is.EqualTo(1f), "another level's asset is left alone");
        }

        [Test]
        public void ANewLevelsAssetGetsTheScaleEvenWhenTheValueIsTheSame()
        {
            GraphicsLevels.Scale3D = 0.85f;                        // MEDIUM's, on the LOW asset (a level change to come)
            GraphicsLevels.Pipeline = () => high;                  // QualitySettings.SetQualityLevel: the new level's asset
            GraphicsLevels.Scale3D = 0.85f;
            Assert.That(high.renderScale, Is.EqualTo(0.85f), "the scene sets its scale after the level, the same value too");
        }

        [Test]
        public void PlaysEndGivesEveryAssetItsOwnScaleBackAndKeepsTheScale()
        {
            GraphicsLevels.Scale3D = 0.7f;
            GraphicsLevels.Pipeline = () => high;
            GraphicsLevels.Scale3D = 0.9f;
            GraphicsLevels.Scale3D = 0.95f;                        // a second write keeps the first one's original
            GraphicsLevels.RestoreRenderScales();
            Assert.That(low.renderScale, Is.EqualTo(0.8f), "the project's LOW asset as ProjectSetup makes it");
            Assert.That(high.renderScale, Is.EqualTo(1f));
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.95f), "what the scenes read stays");
            GraphicsLevels.RestoreRenderScales();
            Assert.That(high.renderScale, Is.EqualTo(1f), "twice: nothing more to give back");
        }

        [Test]
        public void ABrokenScaleDrawsAtFullSizeAndNoAssetChangesNothing()
        {
            GraphicsLevels.Scale3D = float.NaN;
            Assert.That(low.renderScale, Is.EqualTo(1f), "never a render target of no size");
            GraphicsLevels.Scale3D = 0.01f;
            Assert.That(low.renderScale, Is.EqualTo(UniversalRenderPipeline.minRenderScale), "URP's own floor");
            GraphicsLevels.Pipeline = () => null;
            GraphicsLevels.Scale3D = 0.5f;
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(0.5f), "the scale is kept without a URP asset");
            Assert.That(low.renderScale, Is.EqualTo(UniversalRenderPipeline.minRenderScale));
        }

        /// lobby.gd _apply_quality and _exit_tree: the stage's own MSAA steps on the asset that draws, each asset's own
        /// (the arena's: none below HIGH) again as the lobby goes.
        [Test]
        public void TheLobbysAntiAliasingIsTheAssetsThatDrawsAndEachGetsItsOwnBack()
        {
            Assert.That(GraphicsLevels.Msaa, Is.EqualTo(0), "the levels' own, as the game starts");
            GraphicsLevels.Msaa = 4;
            Assert.That(low.msaaSampleCount, Is.EqualTo(4), "the asset that draws");
            Assert.That(high.msaaSampleCount, Is.EqualTo(2), "another level's asset is left alone");
            GraphicsLevels.Pipeline = () => high;                  // a level picked in the lobby
            GraphicsLevels.Msaa = 4;
            Assert.That(high.msaaSampleCount, Is.EqualTo(4), "the new level's asset, the same value too");
            GraphicsLevels.Msaa = 1;                               // a second write keeps the first one's original
            Assert.That(high.msaaSampleCount, Is.EqualTo(1));
            GraphicsLevels.Msaa = 0;
            Assert.That(low.msaaSampleCount, Is.EqualTo(1), "a match draws with the level's own: none");
            Assert.That(high.msaaSampleCount, Is.EqualTo(2), "... and 2x from HIGH up");
            GraphicsLevels.Pipeline = () => null;
            GraphicsLevels.Msaa = 4;
            Assert.That(GraphicsLevels.Msaa, Is.EqualTo(4), "kept without a URP asset");
            Assert.That(high.msaaSampleCount, Is.EqualTo(2));
        }

        /// A full-size view is drawn straight into the screen's own buffer, whose samples URP does not change with the
        /// asset's: they follow at full size, and after a smaller view (for which URP takes them down to 1).
        [Test]
        public void TheScreensSamplesFollowTheAssetsWhileTheViewIsAtFullSize()
        {
            GraphicsLevels.Pipeline = () => high;
            GraphicsLevels.Scale3D = 1f;
            Assert.That(screen, Is.EqualTo(new[] { 2 }), "HIGH in a match");
            GraphicsLevels.Msaa = 4;
            Assert.That(screen, Is.EqualTo(new[] { 2, 4 }), "EXTREME in the lobby");
            GraphicsLevels.Msaa = 0;
            Assert.That(screen, Is.EqualTo(new[] { 2, 4, 2 }), "the lobby gone");
            GraphicsLevels.Scale3D = 0.95f;                        // the dynamic resolution: a step down ...
            GraphicsLevels.Scale3D = 0.9f;
            GraphicsLevels.Msaa = 2;
            Assert.That(screen, Is.EqualTo(new[] { 2, 4, 2 }), "a smaller view has its samples in a texture of its own");
            GraphicsLevels.Scale3D = 1f;                           // ... and back
            Assert.That(screen, Is.EqualTo(new[] { 2, 4, 2, 2 }), "full size again: the samples again");
            low.renderScale = 0.7f;
            GraphicsLevels.Pipeline = () => low;
            GraphicsLevels.Msaa = 1;
            Assert.That(screen, Has.Count.EqualTo(4), "LOW is never at full size");
        }

        [Test]
        public void TheGamesOwnPipelineIsNoneInTheEditorsEditMode()
        {
            Assert.That(gamePipeline(), Is.Null, "edit mode keeps the project's URP assets as they are");
        }

        // ---------------------------------------------------------------- the samples the GPU has

        /// A GPU that has these counts besides 1, as Unity answers for it with the project's "MSAA Fallback" (Downgrade:
        /// the next lower count it has; `up`: Upgrade, the next higher one first). Vulkan promises every GPU 1 and 4 only.
        static Func<RenderTextureDescriptor, int> Gpu(int[] has, bool up = false, List<RenderTextureDescriptor> asked = null) => desc =>
        {
            asked?.Add(desc);
            int n = Math.Max(desc.msaaSamples, 1);
            if (n == 1 || has.Contains(n))
                return n;
            if (up)
                foreach (int h in has.OrderBy(h => h))
                    if (h > n)
                        return h;
            return has.Where(h => h < n).DefaultIfEmpty(1).Max();
        };

        static readonly int[] NoTwo = { 4 }, Every = { 2, 4, 8 };

        /// What a level gets for what it asks for: that count where the GPU has it, else the next higher one it has, as the
        /// OpenGL ES driver gives it under the Godot game (glRenderbufferStorageMultisample: "greater than or equal to
        /// samples"), else none. Whatever the project's fallback answers.
        [Test]
        public void ALevelGetsTheCountItAsksForOrTheNextHigherOneTheGpuHas()
        {
            var table = new[]
            {
                (what: "a GPU with every count", has: Every, up: false, want: new[] { 1, 1, 2, 4, 8 }),
                (what: "no 2 (many Mali)", has: NoTwo, up: false, want: new[] { 1, 1, 4, 4, 1 }),
                (what: "no 2, Unity's fallback up", has: NoTwo, up: true, want: new[] { 1, 1, 4, 4, 1 }),
                (what: "no 2, but 4 and 8", has: new[] { 4, 8 }, up: false, want: new[] { 1, 1, 4, 4, 8 }),
                (what: "2 and no more", has: new[] { 2 }, up: false, want: new[] { 1, 1, 2, 1, 1 }),
                (what: "8 only", has: new[] { 8 }, up: false, want: new[] { 1, 1, 8, 8, 8 }),
                (what: "none at all", has: new int[0], up: false, want: new[] { 1, 1, 1, 1, 1 }),
            };
            int[] asks = { 0, 1, 2, 4, 8 };
            foreach (var (what, has, up, want) in table)
            {
                GraphicsLevels.GpuSamples = Gpu(has, up);
                Assert.That(asks.Select(GraphicsLevels.Samples), Is.EqualTo(want), what + ": 0, 1, 2, 4, 8 asked");
            }
        }

        /// The lobby's 2x (MEDIUM and HIGH) and the arena's own (HIGH and EXTREME: the asset's) on a GPU without it: 4 on the
        /// asset and on the screen's own buffer, never the 1 Unity falls back to; each asset its own again after.
        [Test]
        public void WithoutTwoTheLobbyAndTheMatchDrawWithFourAndTheAssetsGetTheirOwnBack()
        {
            GraphicsLevels.GpuSamples = Gpu(NoTwo);
            GraphicsLevels.Pipeline = () => high;
            GraphicsLevels.Scale3D = 1f;                           // ArenaSetup.Apply: the level's own samples
            Assert.That(high.msaaSampleCount, Is.EqualTo(4), "HIGH in a match asks for 2");
            Assert.That(screen, Is.EqualTo(new[] { 4 }), "drawn straight into the screen's buffer");
            GraphicsLevels.Scale3D = 0.9f;                         // the dynamic resolution: a texture of URP's own
            Assert.That(high.msaaSampleCount, Is.EqualTo(4), "a smaller view too");
            GraphicsLevels.Scale3D = 1f;
            screen.Clear();
            GraphicsLevels.Msaa = 2;                               // the lobby at HIGH
            Assert.That(GraphicsLevels.Msaa, Is.EqualTo(2), "what the lobby asks for");
            Assert.That(high.msaaSampleCount, Is.EqualTo(4));
            low.renderScale = 1f;
            GraphicsLevels.Pipeline = () => low;                   // the lobby at MEDIUM, whose asset has none of its own
            GraphicsLevels.Msaa = 2;
            Assert.That(low.msaaSampleCount, Is.EqualTo(4));
            GraphicsLevels.Msaa = 1;                               // ... and at LOW
            Assert.That(low.msaaSampleCount, Is.EqualTo(1), "none asked, none given");
            Assert.That(screen, Is.EqualTo(new[] { 4, 4, 1 }));
            GraphicsLevels.Pipeline = () => high;
            GraphicsLevels.Msaa = 0;                               // a match at HIGH: 2 asked again, not the 4 it got
            Assert.That(high.msaaSampleCount, Is.EqualTo(4));
            Assert.That(low.msaaSampleCount, Is.EqualTo(1), "the level that draws no more: its own");
            GraphicsLevels.End();
            Assert.That(high.msaaSampleCount, Is.EqualTo(2), "play ends: the project's own");
            Assert.That(high.renderScale, Is.EqualTo(1f));
            GraphicsLevels.Msaa = 0;                               // the lobby's scene goes after that (OnDestroy)
            GraphicsLevels.Scale3D = 0.7f;
            Assert.That(high.msaaSampleCount, Is.EqualTo(2), "no asset is written once play has ended");
            Assert.That(high.renderScale, Is.EqualTo(1f));
        }

        [Test]
        public void AGpuThatHasTwoKeepsTwoAndOneWithoutAnyDrawsWithNone()
        {
            var lines = new List<string>();
            Application.LogCallback log = (text, trace, type) => lines.Add(text);
            Application.logMessageReceived += log;
            try
            {
                GraphicsLevels.GpuSamples = Gpu(Every);
                GraphicsLevels.Pipeline = () => high;
                GraphicsLevels.Scale3D = 1f;
                GraphicsLevels.Msaa = 2;
                Assert.That(high.msaaSampleCount, Is.EqualTo(2));
                GraphicsLevels.Msaa = 4;
                Assert.That(high.msaaSampleCount, Is.EqualTo(4), "EXTREME's own 4");
                Assert.That(screen, Is.EqualTo(new[] { 2, 2, 4 }));
                Assert.That(lines, Is.Empty, "nothing to say: every level gets what it asks for");
                GraphicsLevels.GpuSamples = Gpu(new int[0]);
                GraphicsLevels.Msaa = 2;
                Assert.That(high.msaaSampleCount, Is.EqualTo(1), "a count the GPU has not is never asked of it");
                Assert.That(screen, Is.EqualTo(new[] { 2, 2, 4, 1 }));
            }
            finally
            {
                Application.logMessageReceived -= log;
            }
        }

        /// The GPU is asked once for a format, for a target with the formats of a camera of the game (URP's LDR colour, the
        /// device's depth-stencil), and the log of a test build says once what a level gets instead.
        [Test]
        public void TheGpuIsAskedOnceAndTheLogSaysOnceWhatALevelGetsInstead()
        {
            var asked = new List<RenderTextureDescriptor>();
            var lines = new List<string>();
            Application.LogCallback log = (text, trace, type) => lines.Add(type + ": " + text);
            Application.logMessageReceived += log;
            try
            {
                GraphicsLevels.GpuSamples = Gpu(NoTwo, asked: asked);
                GraphicsLevels.Pipeline = () => high;
                for (int i = 0; i < 5; i++)
                {
                    GraphicsLevels.Scale3D = 1f;                   // a match
                    GraphicsLevels.Msaa = 2;                       // the lobby
                    GraphicsLevels.Msaa = 0;
                }
            }
            finally
            {
                Application.logMessageReceived -= log;
            }
            Assert.That(asked.Select(d => d.msaaSamples), Is.EqualTo(new[] { 2, 4, 8 }), "each count once, whatever the levels ask");
            RenderTextureDescriptor view = GraphicsLevels.ViewTarget(8, 8, 1);
            Assert.That(asked.Select(d => d.graphicsFormat), Has.All.EqualTo(view.graphicsFormat));
            Assert.That(asked.Select(d => d.depthStencilFormat), Has.All.EqualTo(view.depthStencilFormat));
            string level = QualitySettings.names[QualitySettings.GetQualityLevel()];
            Assert.That(lines, Is.EqualTo(new[] { "Log: WolfArena: smooth edges at " + level
                + ": 2 samples a pixel asked, this GPU does not have 2: it draws with 4" }));
        }
    }
}
