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
using WolfArena.Core.Rules;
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
            PerfGovernor.KnowsTheBeat = false;                       // Godot's rule; ModelPhoneTests has the one that is on
            GraphicsLevels.Scale3D = 1f;
            GraphicsLevels.ShortSide = () => 1080;
            Services.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            PerfGovernor.KnowsTheBeat = true;
            foreach (GameObject go in made)
                if (go != null)
                    UnityEngine.Object.DestroyImmediate(go);
            made.Clear();
            GraphicsLevels.Scale3D = 1f;
            GraphicsLevels.ShortSide = GraphicsLevels.TheScreensShortSide;
            ThisPhone.AskTheDevice();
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
                // Room to spare: back up one slow step at a time to the level's own scale, never above it. (Godot's test has a
                // level of 0.85 and five steps from 0.6. A step is a share of the level's own scale here: ported_from/world.txt)
                g.ResetLevel(1.0);
                g.Scale = 0.75;
                r = Govern(g, _ => t60, 60.0);
                Near(r.Scale, 1.0, "frames on target: back up to the level's own scale");
                Check(r.Highest <= 1.001 && r.Raises == 5, "0.05 at a time, never above it (" + Num(r.Raises) + " steps)");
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
            Assert.That(again.Ceiling, Is.EqualTo(0.4).Within(1e-9), "a level's own scale, however small (LOW on a sharp screen)");
            Assert.That(again.Scale, Is.EqualTo(0.4).Within(1e-9), "reset to the level's scale");
            Assert.That(PerfGovernor.Attach(scene, 1.5).Ceiling, Is.EqualTo(1.0).Within(1e-9), "... and 1 at the most");
            Assert.That(PerfGovernor.Attach(scene, 0.01).Ceiling, Is.EqualTo(0.1).Within(1e-9), "... and what URP draws at the least");
        }

        /// Unity's own (ported_from/world.txt): the governor's steps and its floor are shares of the level's own scale, so every
        /// level goes down by the same steps on every screen, eight to 0.6 of its own size, or as many as leave it 400 lines
        /// (every one a whole step: a bit of one would help too little and be taken back). And back up again.
        [TestCase(1080, new[] { 1.0, 900.0 / 1080.0, 720.0 / 1080.0, 0.5 }, new[] { 648, 540, 432, 405 }, new[] { 8, 8, 8, 5 })]
        [TestCase(1440, new[] { 0.75, 0.625, 0.5, 0.375 }, new[] { 648, 540, 432, 405 }, new[] { 8, 8, 8, 5 })]
        [TestCase(720, new[] { 1.0, 1.0, 0.85, 0.7 }, new[] { 432, 432, 428, 403 }, new[] { 8, 8, 6, 4 })]
        public void ASlowPhoneGoesDownByTheSameStepsWhateverTheScreen(int shortSide, double[] own, int[] lines, int[] steps)
        {
            GraphicsLevels.ShortSide = () => shortSide;
            PerfGovernor g = NewGovernor();
            g.TargetS = 1.0 / 60.0;
            for (int i = 0; i < own.Length; i++)
            {
                string what = shortSide + " lines, own scale " + own[i].ToString("F3", CultureInfo.InvariantCulture);
                g.ResetLevel(own[i]);
                int down = 0;
                double last = g.Scale;
                for (int f = 0; f < 60 * 60; f++)
                {
                    double s = g.Advance(0.06 * Math.Pow(g.Scale / own[i], 2.0), 99.0);       // a GPU far too slow
                    Assert.That(s, Is.LessThanOrEqualTo(last + 1e-9), what + ": only down");
                    if (s < last - 1e-9)
                    {
                        Assert.That(last - s, Is.LessThanOrEqualTo(own[i] * PerfGovernor.STEP + 0.0011), what + ": one step at a time");
                        down++;
                    }
                    last = s;
                }
                Assert.That(g.Scale * shortSide, Is.EqualTo(lines[i]).Within(1.0), what + ": the lines it ends at");
                Assert.That(g.Scale, Is.EqualTo(g.Lowest).Within(0.001), what);
                Assert.That(down, Is.EqualTo(steps[i]), what + ": the steps down");
                for (int f = 0; f < 60 * 600 && g.Scale < own[i] - 0.001; f++)
                    g.Advance(1.0 / 60.0, 99.0);
                Assert.That(g.Scale, Is.EqualTo(own[i]).Within(0.001), what + ": back up to the level's own size");
            }
        }

        /// A match too slow for its level however small its 3D picture: it says so in the break and goes a level down there, never
        /// in the fight, once a match. A phone whose frames a smaller picture does not shorten too, where it does not tell why
        /// (AMatchThatTheProcessorSlowsKeepsItsLevel). One that runs as well as its level is worth keeps it, below the frame rate
        /// asked for as well: every other picture of a screen of 60 Hz. A phone sold with 4 GB (`memoryMb`; 0: a computer) goes from EXTREME at once to MEDIUM, what it can
        /// hold.
        [TestCase(2, 0.05, true, 1, 0)]
        [TestCase(2, 0.05, false, 1, 0)]
        [TestCase(1, 1.0 / 25.0, false, 0, 0)]
        [TestCase(3, 1.0 / 25.0, false, 2, 0)]
        [TestCase(3, 1.0 / 25.0, false, 1, 3700)]
        [TestCase(2, 1.0 / 30.0, false, 2, 0)]
        [TestCase(1, 1.0 / 30.0, false, 1, 3700)]
        [TestCase(0, 0.05, true, 0, 0)]
        public void AMatchTooSlowForItsLevelGoesDownInTheBreak(int level, double frame, bool smallerHelps, int then, int memoryMb)
        {
            if (memoryMb > 0)
            {
                ThisPhone.Mobile = () => true;
                ThisPhone.MemoryMb = () => memoryMb;
                ThisPhone.Gpu = () => "Mali-G57 MC2";
            }
            GameState game = AutoGraphicsTests.NewGame();
            game.Settings["graphics_auto"] = false;
            game.Settings["graphics"] = (long)level;
            int saves = 0;
            PerfGovernor g = NewGovernor();
            g.Auto = new AutoGraphics(game, () => { saves++; g.ResetLevel(1.0); });
            var said = new List<string>();
            g.Say = (line, why) => said.Add(line + "|" + why);
            g.ResetLevel(1.0);
            void Play(int phase, double seconds)
            {
                for (double t = 0.0; t < seconds; t += frame)
                    g.Process(smallerHelps ? frame * (0.7 + 0.3 * g.Scale * g.Scale) : frame, phase, 60, 60.0);
            }
            for (int round = 0; round < 3; round++)
            {
                Play(0, 3.0);
                Assert.That(PerfGovernor.LowersInThisBreak, Is.False, "before round " + round);
                int before = (int)GV.Int(game.Settings["graphics"]);
                Play(1, 90.0);
                Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(before), "never in a fight, round " + round);
                Assert.That(PerfGovernor.LowersInThisBreak, Is.False, "in round " + round);
                Play(3, RoundRules.BREAK_SCORE_AT);
                Assert.That(PerfGovernor.LowersInThisBreak, Is.EqualTo(round == 0 && then != level), "the screen with the scores is dark for it");
                Play(3, RoundRules.BREAK_S - RoundRules.BREAK_SCORE_AT);
                Assert.That(PerfGovernor.LowersInThisBreak, Is.EqualTo(round == 0 && then != level), "to its end");
                Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(then), "after round " + round);
            }
            Assert.That(saves, Is.EqualTo(then == level ? 0 : 1), "once a match");
            Assert.That(said, Is.EqualTo(then == level ? new string[0] : new[]
            {
                "GRAPHICS GO DOWN TO " + GameState.GRAPHICS_NAMES[then] + "|" + GameState.GRAPHICS_NAMES[level] + " IS TOO SLOW ON THIS PHONE",
            }));
        }

        /// The processor is the slow part of a picture and the graphics chip is done long before it: a lower level would take the
        /// looks and give nothing, so the match keeps its level and says nothing. The chip is the slow part, both are, or the
        /// driver does not tell of the chip: down.
        [TestCase(45.0, 20.0, 2)]
        [TestCase(20.0, 45.0, 1)]
        [TestCase(48.0, 46.0, 1)]
        [TestCase(45.0, 0.0, 1)]
        public void AMatchThatTheProcessorSlowsKeepsItsLevel(double cpuMs, double gpuMs, int then)
        {
            GameState game = AutoGraphicsTests.NewGame();
            game.Settings["graphics_auto"] = false;
            game.Settings["graphics"] = 2L;
            PerfGovernor g = NewGovernor();
            g.Auto = new AutoGraphics(game, () => { });
            int said = 0;
            g.Say = (line, why) => said++;
            g.ResetLevel(1.0);
            PerfGovernor.TimingSource timing = PerfGovernor.LatestTiming;
            ulong frames = 0;
            PerfGovernor.LatestTiming = (out FrameTiming t) =>
            {
                t = new FrameTiming
                {
                    frameStartTimestamp = ++frames, cpuFrameTime = 50.0, cpuMainThreadFrameTime = cpuMs, cpuMainThreadPresentWaitTime = 50.0 - cpuMs,
                    gpuFrameTime = gpuMs,
                };
                return true;
            };
            try
            {
                for (double t = 0.0; t < 90.0; t += 0.05)
                    g.Process(0.05, 1, 60, 60.0);
                for (double t = 0.0; t < RoundRules.BREAK_S; t += 0.05)
                    g.Process(0.05, 3, 60, 60.0);
            }
            finally
            {
                PerfGovernor.LatestTiming = timing;
            }
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(then));
            Assert.That(said, Is.EqualTo(then == 2 ? 0 : 1));
        }

        /// The slow seconds of the pick before the first round, of the break itself and of the lobby (no dynamic resolution there)
        /// are no fight's, and counting them leaves no garbage.
        [Test]
        public void OnlyAFightsSlowPicturesCount()
        {
            GameState game = AutoGraphicsTests.NewGame();
            game.Settings["graphics_auto"] = false;
            game.Settings["graphics"] = 2L;
            PerfGovernor g = NewGovernor();
            g.Auto = new AutoGraphics(game, () => { });
            g.ResetLevel(1.0);
            void Play(int phase, double seconds)
            {
                for (double t = 0.0; t < seconds; t += 0.05)
                    g.Process(0.05, phase, 60, 60.0);
            }
            Play(0, 60.0);
            Play(3, RoundRules.BREAK_S);
            Play(2, 60.0);
            Play(3, RoundRules.BREAK_S);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2));
            g.Dynamic = false;
            Play(1, 60.0);
            g.Dynamic = true;
            Play(3, RoundRules.BREAK_S);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(2));
            QuietFrame.AllocatesNothing(() => Play(1, 60.0), "a slow minute of a fight");
        }

        /// A phone that unfolds, or an app beside this one: the level's own scale is set again for the screen as it is now, and
        /// the 3D view follows at once; a screen that stays as it is changes nothing and allocates nothing.
        [Test]
        public void AScreenThatChangesItsSizeSetsTheLevelsScaleAgain()
        {
            var scene = new GameObject("Arena");
            made.Add(scene);
            int side = 1080;
            GraphicsLevels.ShortSide = () => side;
            PerfGovernor g = PerfGovernor.Attach(scene, s => ArenaLookRules.Scale3D(2, s));
            Assert.That(g.Ceiling, Is.EqualTo(900.0 / 1080.0).Within(1e-6), "HIGH: 900 lines of 1080");
            g.Scale = 0.6;
            GraphicsLevels.Scale3D = 0.6f;
            Assert.That(g.FollowTheScreen(), Is.False);
            Assert.That((g.Scale, GraphicsLevels.Scale3D), Is.EqualTo((0.6, 0.6f)), "the same screen: the governor's own step stays");
            QuietFrame.AllocatesNothing(() => g.FollowTheScreen(), "a frame on the same screen");
            side = 1800;
            Assert.That(g.FollowTheScreen(), Is.True, "unfolded");
            Assert.That(g.Ceiling * side, Is.EqualTo(900.0).Within(0.01), "900 lines there too");
            Assert.That(g.Scale, Is.EqualTo(g.Ceiling));
            Assert.That(GraphicsLevels.Scale3D * side, Is.EqualTo(900f).Within(0.01f), "the 3D view at once");
            side = 0;
            Assert.That(g.FollowTheScreen(), Is.False, "a screen that is not known: as it was");
            side = 540;
            Assert.That(g.FollowTheScreen(), Is.True, "half the screen");
            Assert.That(GraphicsLevels.Scale3D, Is.EqualTo(1f), "fewer lines than the level draws: all of them");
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

        /// The rule that knows the screen's beat asks when it matters: at a level's first frame, after a pause or a load, and before
        /// late pictures change anything. While they are in time it does not ask at all.
        [Test]
        public void TheScreensRateIsAskedWhenItMattersAndNotEveryTwoSeconds()
        {
            PerfGovernor.KnowsTheBeat = true;
            var phone = new ScreenPhone { Hz = 60f };
            Services.Register<IPlatform>(phone);
            PerfGovernor g = NewGovernor();
            g.ResetLevel(1.0);
            void Fight(double seconds, double frame)
            {
                for (double t = 0.0; t < seconds; t += frame)
                    g.Process(frame, 1, 120, g.RefreshRate(frame));
            }
            Fight(60.0, 1.0 / 60.0);
            Assert.That(phone.Asked, Is.EqualTo(1), "a minute in time: the first frame's");
            g.WhilePaused(false);
            Fight(10.0, 1.0 / 60.0);
            Assert.That(phone.Asked, Is.EqualTo(2), "after a pause");
            g.Process(1.0, 1, 120, g.RefreshRate(1.0));
            Fight(10.0, 1.0 / 60.0);
            Assert.That(phone.Asked, Is.EqualTo(3), "after a load");
            phone.Hz = 30f;                                  // a battery saver sets the screen to 30
            Fight(10.0, 1.0 / 30.0);
            Assert.That((phone.Asked, g.Scale), Is.EqualTo((4, 1.0)), "late pictures: asked first, and then they are not late");
        }

        /// While a level's GPU programs are made (ShaderWarmup: on a slow phone the app's start reaches into the lobby) the frames
        /// say nothing about the phone: AUTO measures after them, from the start.
        [Test]
        public void AutoMeasuresNothingWhileALevelsProgramsAreMade()
        {
            GameState game = AutoGraphicsTests.NewGame();
            var auto = new AutoGraphics(game, () => { }, () => 1);
            auto.StartAutoGraphics();
            PerfGovernor g = NewGovernor();
            g.Auto = auto;
            g.ResetLevel(1.0);
            for (int i = 0; i < 100; i++)
                g.Process(1.0 / 60.0, 1, 60, 60.0);
            ShaderWarmup warm = ShaderWarmup.Create();
            try
            {
                for (int i = 0; i < 100; i++)
                    g.Process(0.2, 1, 60, 60.0);
                Assert.That(auto.AutoGraphicsPending, Is.True, "20 s of five frames a second: no answer from them");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(warm.gameObject);
            }
            int frames = 0;
            while (auto.AutoGraphicsPending && frames < 2000)
            {
                g.Process(1.0 / 60.0, 1, 60, 60.0);
                frames++;
            }
            Assert.That(frames, Is.InRange(230, 250), "the settle and the whole window after it");
            Assert.That(GV.Int(game.Settings["graphics"]), Is.InRange(1, 2), "frames on target: not LOW");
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
        Func<bool> gameTakesAView, gameTextures, gameScreen;
        readonly PhoneScreen screen = new PhoneScreen();
        Camera camera;                                      // the game's own, which draws to the screen
        float scale3D;
        int mapLevelWas;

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
            GraphicsLevels.ShortSide = () => 720;           // (a screen that HIGH and EXTREME draw at its own size)
            low.renderScale = 0.8f;
            high.renderScale = 1f;
            low.msaaSampleCount = 1;
            high.msaaSampleCount = 2;
            low.supportsHDR = high.supportsHDR = false;     // (as the project's four)
            GraphicsLevels.Pipeline = () => low;
            gameScreenSamples = GraphicsLevels.ScreenSamples;
            screen.Clear();
            GraphicsLevels.ScreenSamples = screen.Give;
            gameTakesAView = GraphicsLevels.ScreenTakesAView;
            GraphicsLevels.ScreenTakesAView = () => true;
            gameTextures = GraphicsLevels.TexturesKeepSamples;
            GraphicsLevels.TexturesKeepSamples = () => true;
            gameScreen = GraphicsLevels.ScreenKeepsSamples;
            GraphicsLevels.ScreenKeepsSamples = () => true;
            gameGpuSamples = GraphicsLevels.GpuSamples;
            Assert.That(MapLook.IsOn || LobbyLook.IsOn, Is.False, "no look is on before a test");
            mapLevelWas = MapLook.Level;
            MapLook.SetLevel(2);                            // (HIGH, as the app starts: a map built by a test before leaves its own)
            camera = new GameObject("GraphicsLevelsTests camera").AddComponent<Camera>();
            GraphicsLevels.Begin();                         // (nothing is known of the screen)
        }

        [TearDown]
        public void TearDown()
        {
            GraphicsLevels.End();
            GraphicsLevels.Begin();
            GraphicsLevels.GpuSamples = gameGpuSamples;
            GraphicsLevels.Msaa = 0;
            GraphicsLevels.ScreenSamples = gameScreenSamples;
            GraphicsLevels.ScreenTakesAView = gameTakesAView;
            GraphicsLevels.TexturesKeepSamples = gameTextures;
            GraphicsLevels.ScreenKeepsSamples = gameScreen;
            GraphicsLevels.RestoreRenderScales();
            GraphicsLevels.Pipeline = gamePipeline;
            GraphicsLevels.Scale3D = scale3D;
            GraphicsLevels.ShortSide = GraphicsLevels.TheScreensShortSide;
            while (LobbyLook.IsOn)
                LobbyLook.Clear();
            while (MapLook.IsOn)
                MapLook.Clear();
            MapLook.SetLevel(mapLevelWas);
            GlowPass.Enabled = true;
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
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

        /// URP has one render scale for every camera, so the minimap's picture and the results' hero lost as many pixels as the
        /// 3D view. A camera that says it draws at a size of its own has the full one while it draws, and the 3D view its own
        /// again right after; a project's asset the game has not written stays as it is.
        [Test]
        public void APictureInsideTheInterfaceKeepsItsOwnSize()
        {
            var picture = new GameObject("GraphicsLevelsTests picture").AddComponent<Camera>();
            try
            {
                GraphicsLevels.SizeFor(picture, true);
                Assert.That(low.renderScale, Is.EqualTo(0.8f), "a camera that has not said so");
                GraphicsLevels.DrawsAtItsOwnSize(picture);
                GraphicsLevels.SizeFor(picture, true);
                Assert.That(low.renderScale, Is.EqualTo(0.8f), "an asset the game has not written");
                GraphicsLevels.Scale3D = 0.5f;
                GraphicsLevels.SizeFor(camera, true);
                Assert.That(low.renderScale, Is.EqualTo(0.5f), "the game's own camera");
                GraphicsLevels.SizeFor(camera, false);
                ACameraDraws.Say(picture, () => Assert.That(low.renderScale, Is.EqualTo(1f), "the picture: full size"));
                Assert.That(low.renderScale, Is.EqualTo(0.5f), "the 3D view after it");
                GraphicsLevels.Scale3D = float.NaN;
                GraphicsLevels.SizeFor(picture, false);
                Assert.That(low.renderScale, Is.EqualTo(1f), "never a render target of no size");
                GraphicsLevels.Scale3D = 0.5f;
                QuietFrame.AllocatesNothing(() =>
                {
                    GraphicsLevels.SizeFor(picture, true);
                    GraphicsLevels.SizeFor(picture, false);
                    GraphicsLevels.SizeFor(camera, true);
                    GraphicsLevels.SizeFor(camera, false);
                }, "a frame of two cameras");
                GraphicsLevels.End();
                GraphicsLevels.SizeFor(picture, true);
                Assert.That(low.renderScale, Is.EqualTo(0.8f), "play has ended: the project's own stays");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(picture.gameObject);
            }
        }

        /// The render pipeline's own words that a camera begins and ends, said by a pipeline that draws nothing.
        sealed class ACameraDraws : UnityEngine.Rendering.RenderPipeline
        {
            protected override void Render(UnityEngine.Rendering.ScriptableRenderContext context, List<Camera> cameras) { }

            public static void Say(Camera camera, Action between)
            {
                GlowPass.Enabled = false;                           // (it would add its passes to a renderer that draws nothing)
                BeginCameraRendering(default, camera);
                between();
                EndCameraRendering(default, camera);
                GlowPass.Enabled = true;
            }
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

        /// Unity's own: the sun's shadow map is the match's to set, on the asset that draws; each asset's own again as the match
        /// goes, and as play ends.
        [Test]
        public void TheSunsShadowMapIsTheMatchsAndEachAssetGetsItsOwnBack()
        {
            low.mainLightShadowmapResolution = 1024;
            high.mainLightShadowmapResolution = 2048;
            Assert.That(GraphicsLevels.SunShadowMap, Is.EqualTo(0), "each asset's own, as the game starts");
            GraphicsLevels.SunShadowMap = 1024;
            Assert.That((low.mainLightShadowmapResolution, high.mainLightShadowmapResolution), Is.EqualTo((1024, 2048)), "as it is");
            GraphicsLevels.Pipeline = () => high;                  // EXTREME, on a phone that holds its map
            GraphicsLevels.SunShadowMap = 4096;
            Assert.That((low.mainLightShadowmapResolution, high.mainLightShadowmapResolution), Is.EqualTo((1024, 4096)));
            GraphicsLevels.SunShadowMap = 2048;                    // a second write keeps the first one's original
            GraphicsLevels.SunShadowMap = 4096;
            GraphicsLevels.SunShadowMap = 0;                       // the match goes
            Assert.That((low.mainLightShadowmapResolution, high.mainLightShadowmapResolution), Is.EqualTo((1024, 2048)));
            GraphicsLevels.SunShadowMap = 4096;
            GraphicsLevels.End();                                  // the Editor's play mode ends in a match
            Assert.That(high.mainLightShadowmapResolution, Is.EqualTo(2048), "the project's file is as it was");
            GraphicsLevels.SunShadowMap = 4096;
            Assert.That(high.mainLightShadowmapResolution, Is.EqualTo(2048), "and nothing is written after the end");
            GraphicsLevels.Begin();                                // play begins again, in an Editor that keeps the last one's statics
            Assert.That(GraphicsLevels.SunShadowMap, Is.EqualTo(0), "each asset's own again");
            GraphicsLevels.SunShadowMap = 4096;
            GraphicsLevels.Begin();                                // after a match that never went (an edit-mode test's)
            Assert.That((GraphicsLevels.SunShadowMap, high.mainLightShadowmapResolution), Is.EqualTo((0, 2048)));
        }

        /// Unity's own: the assets hold the lamps of a match's objects; the lobby sets its stage's five while it is open, and the
        /// results' hero, whose picture is drawn in a match, has all his while his camera draws. Each asset's own again after it.
        [Test]
        public void TheLobbysAndTheResultsHeroHaveAllTheirLamps()
        {
            low.maxAdditionalLightsCount = 1;
            high.maxAdditionalLightsCount = 3;
            Assert.That(GraphicsLevels.Lamps, Is.EqualTo(0), "each asset's own, as the game starts");
            GraphicsLevels.Lamps = LobbyLookRules.LAMPS;
            Assert.That((low.maxAdditionalLightsCount, high.maxAdditionalLightsCount), Is.EqualTo((5, 3)), "the asset that draws");
            GraphicsLevels.Pipeline = () => high;                  // another level picked in the lobby
            GraphicsLevels.Lamps = LobbyLookRules.LAMPS;
            Assert.That(high.maxAdditionalLightsCount, Is.EqualTo(5));
            GraphicsLevels.Lamps = 0;                              // the lobby goes
            Assert.That((low.maxAdditionalLightsCount, high.maxAdditionalLightsCount), Is.EqualTo((1, 3)));

            GraphicsLevels.Pipeline = () => low;
            GraphicsLevels.Scale3D = 0.5f;                         // a match on LOW
            var picture = new GameObject("GraphicsLevelsTests picture").AddComponent<Camera>();
            try
            {
                GraphicsLevels.DrawsAtItsOwnSize(picture);
                ACameraDraws.Say(camera, () => Assert.That(low.maxAdditionalLightsCount, Is.EqualTo(1), "the match's own camera"));
                ACameraDraws.Say(picture, () => Assert.That(low.maxAdditionalLightsCount, Is.EqualTo(5), "the hero's"));
                Assert.That(low.maxAdditionalLightsCount, Is.EqualTo(1), "the match after it");
                GraphicsLevels.Lamps = 4;
                ACameraDraws.Say(picture, () => { });
                Assert.That(low.maxAdditionalLightsCount, Is.EqualTo(4), "and the scene's, where it has set one");
                GraphicsLevels.End();                              // the Editor's play mode ends in the lobby
                Assert.That(low.maxAdditionalLightsCount, Is.EqualTo(1), "the project's file is as it was");
                GraphicsLevels.Begin();
                Assert.That(GraphicsLevels.Lamps, Is.EqualTo(0), "play begins again: each asset's own");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(picture.gameObject);
                GraphicsLevels.Begin();
                GraphicsLevels.Lamps = 0;
            }
        }

        // ---------------------------------------------------------------- the screen's own buffer

        /// The screen of a phone, and what URP does with it as it draws a frame: a new level's pipeline gives it the samples of its
        /// asset (UniversalRenderPipeline.cs, the constructor), then the frame's cameras are announced (beginContextRendering), and
        /// in a frame of one camera whose view goes into a texture URP takes it down to 1 by itself (ScriptableRenderer.cs
        /// AdjustAndGetScreenMSAASamples).
        sealed class PhoneScreen
        {
            public int Samples { get; private set; } = 1;
            /// The samples it had as something was drawn, each time they were others than in the frame before: a buffer made anew.
            public readonly List<int> Made = new List<int>();
            /// How often the game itself gave it samples, and how often URP took them away again: a buffer made for nothing.
            public int Words { get; private set; }
            public int TakenDown { get; private set; }

            UniversalRenderPipelineAsset asset;
            object pipeline;
            int drawn = 1;

            public void Give(int samples)
            {
                Samples = samples;
                Words++;
            }

            public void Clear()
            {
                Samples = drawn = 1;
                Words = TakenDown = 0;
                Made.Clear();
                asset = null;
            }

            /// One frame of these cameras; `texture`: the one that draws to the screen goes through a texture of URP's own.
            /// The samples a pixel its view is drawn with.
            public int Frame(UniversalRenderPipelineAsset urp, bool texture, params Camera[] cameras)
            {
                if (urp != asset)
                {
                    asset = urp;
                    pipeline = new object();
                    Samples = Math.Max(urp.msaaSampleCount, 1);
                }
                GraphicsLevels.SetTheScreen(new List<Camera>(cameras), pipeline);
                if (texture && cameras.Length == 1 && Samples > 1)
                {
                    Samples = 1;
                    TakenDown++;
                }
                if (Samples != drawn)
                    Made.Add(drawn = Samples);
                return texture ? Math.Max(urp.msaaSampleCount, 1) : Samples;
            }
        }

        /// The glow as on a phone that draws it, or that does not.
        static IDisposable APhoneThatGlows(bool glows)
        {
            var says = GlowPass.UnitySays;
            var trial = GlowPass.Trial;
            GlowPass.UnitySays = (format, usage) => glows;
            GlowPass.Trial = (format, samples) => null;
            return new Undo(() =>
            {
                GlowPass.UnitySays = says;
                GlowPass.Trial = trial;
            });
        }

        sealed class Undo : IDisposable
        {
            readonly Action undo;
            public Undo(Action undo) => this.undo = undo;
            public void Dispose() => undo();
        }

        /// What the screen needs, one frame each on HIGH (4 samples a pixel here): the view's samples where URP draws straight
        /// into it, else 1: the finished picture alone.
        [Test]
        public void OnlyAViewDrawnStraightIntoTheScreenGivesItItsSamples()
        {
            var table = new (string what, bool glows, Action set, int want)[]
            {
                ("a map with the glow", true, () => MapLook.Apply(), 1),
                ("the lobby with the glow", true, () => LobbyLook.Apply(2, Vector3.up, Color.grey), 1),
                ("a map on a phone without the glow", false, () => MapLook.Apply(), 4),
                ("the lobby there", false, () => LobbyLook.Apply(2, Vector3.up, Color.grey), 4),
                ("the glow switched off", true, () => { MapLook.Apply(); GlowPass.Enabled = false; }, 4),
                ("a scale that URP takes for full size", false, () => { MapLook.Apply(); high.renderScale = 0.96f; }, 4),
                ("the dynamic resolution's first step", false, () => { MapLook.Apply(); high.renderScale = 0.95f; }, 1),
                ("a view larger than the screen", false, () => { MapLook.Apply(); high.renderScale = 1.5f; }, 1),
                ("HDR", false, () => { MapLook.Apply(); high.supportsHDR = true; }, 1),
                ("a camera without HDR on such an asset", false, () => { MapLook.Apply(); high.supportsHDR = true; camera.allowHDR = false; }, 4),
                ("a camera without samples", false, () => { MapLook.Apply(); camera.allowMSAA = false; }, 1),
                ("a half of the screen", false, () => { MapLook.Apply(); camera.rect = new Rect(0f, 0f, 0.5f, 1f); }, 1),
                ("a screen that cannot be drawn into", false, () => { MapLook.Apply(); GraphicsLevels.ScreenTakesAView = () => false; }, 1),
                ("no world: the loading screen", false, () => { }, 1),
                ("a level without samples", false, () => { MapLook.Apply(); high.msaaSampleCount = 1; }, 1),
                ("OpenGL ES: no glow at the cost of the edges", true, () => { MapLook.Apply(); GraphicsLevels.TexturesKeepSamples = () => false; }, 4),
            };
            foreach (var row in table)
            {
                TearDown();
                SetUp();
                high.msaaSampleCount = 4;
                GraphicsLevels.Pipeline = () => high;
                using (APhoneThatGlows(row.glows))
                {
                    row.set();
                    GraphicsLevels.SetTheScreen(new List<Camera> { camera }, this);
                    Assert.That(screen.Samples, Is.EqualTo(row.want), row.what);
                    Assert.That(screen.Words, Is.EqualTo(1), row.what + ": one word");
                }
            }
        }

        /// While the game loads, the map of the warm-up stands and no scene has set the level yet: its asset still asks for the
        /// project's 2. A GPU that has no 2 is not asked for them by the screen either: a frame that begins with another count
        /// than its buffer has is an error, and nothing of it is drawn.
        [Test]
        public void TheScreenIsNeverAskedForACountTheGpuHasNot()
        {
            GraphicsLevels.GpuSamples = Gpu(NoTwo);
            GraphicsLevels.Pipeline = () => high;
            using (APhoneThatGlows(false))
            {
                screen.Frame(high, false, camera);
                Assert.That(screen.Samples, Is.EqualTo(1), "the loading screen");
                MapLook.Apply();                                    // ShaderWarmup.BuildStage
                Assert.That(high.msaaSampleCount, Is.EqualTo(2), "as the project ships it");
                Assert.That(screen.Frame(high, false, camera), Is.EqualTo(4), "... with the warm-up's map");
                GraphicsLevels.Scale3D = 1f;                        // the match (ArenaSetup.Apply)
                Assert.That(high.msaaSampleCount, Is.EqualTo(4));
                Assert.That(screen.Frame(high, false, camera), Is.EqualTo(4));
                Assert.That(screen.Made, Is.EqualTo(new[] { 4 }));
            }
        }

        /// Where a view with samples goes straight into the screen, by what Unity says of the device, as URP decides it: it takes a
        /// texture for one whose samples the screen does not resolve by itself, but gives every view one sample where no texture
        /// keeps more, and then has nothing to resolve.
        [Test]
        public void AViewGoesStraightIntoTheScreenWhereUrpDrawsItSo([Values] bool needsABlit, [Values] bool resolves, [Values] bool keeps)
        {
            int samples = keeps ? 4 : 1;                            // CreateRenderTextureDescriptor
            bool texture = needsABlit || (samples > 1 && !resolves);        // RequiresIntermediateColorTexture
            Assert.That(GraphicsLevels.TakesAView(needsABlit, resolves, keeps), Is.EqualTo(!texture));
        }

        /// On a phone whose textures keep no samples (OpenGL ES: URP gives every view in a texture one, whatever its level asks
        /// for) the glow would cost a level its smooth edges. They stay, in the screen's own buffer, and the glow goes: in the
        /// lobby from MEDIUM up, in a match from HIGH up. A match on MEDIUM asks for none and glows, and so does a level whose
        /// edges are steps in any case (a screen without samples, or one that URP does not draw into). The warm-up of a match's
        /// effects draws as the match does.
        [Test]
        public void TheGlowNeverCostsALevelItsSmoothEdges([Values(0, 1, 2, 3)] int level)
        {
            GraphicsLevels.GpuSamples = Gpu(NoTwo);
            GraphicsLevels.Pipeline = () => high;
            high.msaaSampleCount = ArenaLookRules.Msaa(level);
            var ctx = new GameObject("GraphicsLevelsTests ctx");
            EffectsRunner effects = Effects.Scene(ctx.transform);
            RenderTexture picture = null;
            void OnEveryPhone(string what, int asked, Camera warm)
            {
                for (int phone = 0; phone < 8; phone++)
                {
                    bool textures = (phone & 1) != 0, keeps = (phone & 2) != 0, takes = (phone & 4) != 0;
                    GraphicsLevels.TexturesKeepSamples = () => textures;
                    GraphicsLevels.ScreenKeepsSamples = () => keeps;
                    GraphicsLevels.ScreenTakesAView = () => takes;
                    bool costs = asked > 1 && !textures && keeps && takes;
                    string text = what + ", level " + level + ", textures keep samples " + textures + ", the screen " + keeps + ", it takes a view " + takes;
                    bool glow = GlowPass.Draws(camera);
                    Assert.That(glow, Is.EqualTo(level >= 1 && !costs), text);
                    if (warm != null)
                        Assert.That(GlowPass.Draws(warm), Is.EqualTo(glow), text + ": the warm-up");
                    screen.Frame(high, glow, camera);
                    Assert.That(screen.Samples, Is.EqualTo(costs ? 4 : 1), text + ": the screen's samples");
                }
            }
            try
            {
                using (APhoneThatGlows(true))
                {
                    MapLook.Apply();
                    MapLook.SetLevel(level);
                    GraphicsLevels.Scale3D = 1f;                    // (full size: the glow alone decides)
                    Effects.WarmUp(ctx.transform);
                    Camera warm = effects.GetComponentInChildren<Camera>();
                    picture = warm.targetTexture;
                    OnEveryPhone("a match", ArenaLookRules.Msaa(level), warm);
                    LobbyLook.Apply(level, Vector3.up, Color.grey);
                    GraphicsLevels.Msaa = LobbyLookRules.Msaa(level);
                    OnEveryPhone("the lobby", LobbyLookRules.Msaa(level), null);
                }
            }
            finally
            {
                effects.Release();
                UnityEngine.Object.DestroyImmediate(effects.gameObject);
                UnityEngine.Object.DestroyImmediate(ctx);
                if (picture != null)
                    UnityEngine.Object.DestroyImmediate(picture);
            }
        }

        /// ... and where a level's own 3D picture is smaller than the screen, the view is in a texture anyway: there are no smooth
        /// edges to keep on such a phone, so the level has its glow. HIGH in a match and MEDIUM in the lobby on a 1080 screen.
        [TestCase(2, false, 1080, true)]
        [TestCase(2, false, 720, false)]
        [TestCase(3, false, 1080, false)]
        [TestCase(3, false, 1440, true)]
        [TestCase(1, true, 1080, true)]
        [TestCase(1, true, 720, false)]
        [TestCase(2, true, 1080, false)]
        public void ALevelSmallerThanTheScreenHasItsGlowOnEveryPhone(int level, bool lobby, int shortSide, bool glows)
        {
            GraphicsLevels.ShortSide = () => shortSide;
            GraphicsLevels.TexturesKeepSamples = () => false;       // (an older phone: smooth edges in the screen's buffer alone)
            using (APhoneThatGlows(true))
            {
                if (lobby)
                    LobbyLook.Apply(level, Vector3.up, Color.grey);
                else
                {
                    MapLook.Apply();
                    MapLook.SetLevel(level);
                }
                Assert.That(GlowPass.Draws(camera), Is.EqualTo(glows));
                QuietFrame.AllocatesNothing(() => GlowPass.Draws(camera), "a frame's question");
            }
        }

        /// A player's way through the game on a phone without 2 samples, frame by frame: every view of the 3D world has its
        /// level's samples in its first frame already, and the screen is made anew once for each change that needs it: never
        /// on a phone with the glow; without it as the view goes straight into it and as it no longer does.
        [Test]
        public void EveryFrameHasItsSamplesAndTheScreenIsMadeOnceForEachChange([Values] bool glows)
        {
            GraphicsLevels.GpuSamples = Gpu(NoTwo);
            UniversalRenderPipelineAsset on = high;
            GraphicsLevels.Pipeline = () => on;
            bool world = false;
            var other = new GameObject("GraphicsLevelsTests other camera").AddComponent<Camera>();
            var picture = new RenderTexture(16, 16, 16);
            other.targetTexture = picture;
            other.transform.SetParent(camera.transform);
            void Frames(string what, int samples, bool texture, bool two = false)
            {
                for (int i = 0; i < 3; i++)
                {
                    int got = two ? screen.Frame(on, texture, other, camera) : screen.Frame(on, texture, camera);
                    if (world)
                        Assert.That(got, Is.EqualTo(samples), what + ", frame " + i + ": the view's samples");
                    if (texture || !world)
                        Assert.That(screen.Samples, Is.EqualTo(1), what + ", frame " + i + ": the screen only takes the picture");
                }
            }
            void Lobby(int level, UniversalRenderPipelineAsset asset, float to)        // LobbyEntry.ApplyQuality
            {
                on = asset;
                GraphicsLevels.Msaa = LobbyLookRules.Msaa(level);
                GraphicsLevels.Scale3D = to;
                if (!LobbyLook.IsOn)
                    LobbyLook.Apply(level, Vector3.up, Color.grey);
                LobbyLook.SetLevel(level);
                world = true;
            }
            void Match(int level, UniversalRenderPipelineAsset asset)                   // ArenaSetup.Begin, Apply
            {
                on = asset;
                if (!MapLook.IsOn)
                    MapLook.Apply();
                GraphicsLevels.Scale3D = ArenaLookRules.Scale3D(level);
                MapLook.SetLevel(level);
                world = true;
            }
            void Gone()
            {
                while (LobbyLook.IsOn)
                    LobbyLook.Clear();
                while (MapLook.IsOn)
                    MapLook.Clear();
                GraphicsLevels.Msaa = 0;                                                // LobbyEntry.OnDestroy
                world = false;
            }
            using (APhoneThatGlows(glows))
            {
                Frames("the boot screen", 1, false);
                Lobby(2, high, 1f);
                Frames("the lobby on HIGH", 4, glows);
                Lobby(0, low, 0.85f);
                Frames("LOW in the settings", 1, true);
                Lobby(2, high, 1f);
                Frames("HIGH again", 4, glows);
                Gone();
                Frames("the loading screen", 1, false);
                Match(2, high);
                Frames("a match on HIGH, its effects' warm-up beside it (URP leaves the screen alone in a frame of two)", 4, glows, true);
                Frames("the match", 4, glows);
                GraphicsLevels.Scale3D = 0.95f;
                Frames("the dynamic resolution's first step", 4, true);
                GraphicsLevels.Scale3D = 0.9f;
                Frames("... its second", 4, true);
                GraphicsLevels.Scale3D = 1f;
                Frames("... and back", 4, glows);
                Match(0, low);
                Frames("LOW in the pause menu", 1, true);
                Match(2, high);
                Frames("HIGH in the pause menu", 4, glows);
                Gone();
                Frames("the loading screen again", 1, false);
                Lobby(2, high, 1f);
                Frames("the lobby after the match", 4, glows);
            }
            other.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(picture);
            Assert.That(screen.Made, Is.EqualTo(glows ? new int[0]
                : new[] { 4, 1, 4, 1, 4, 1, 4, 1, 4, 1, 4 }), "the buffers of the screen, one after the other");
            Assert.That(screen.TakenDown, Is.EqualTo(0), "none made with samples that URP took away in the same frame");
            Assert.That(screen.Words, Is.EqualTo(glows ? 5 : 12), "a word a change, none for a frame like the one before");
        }

        /// A frame in which no camera draws to the screen (the minimap's picture, the boot's warm-up, a page over an empty
        /// scene) changes nothing, and beside the game's camera such a one does not count.
        [Test]
        public void AFrameOfOtherCamerasLeavesTheScreenAsItIs()
        {
            high.msaaSampleCount = 4;
            GraphicsLevels.Pipeline = () => high;
            using (APhoneThatGlows(false))
            {
                MapLook.Apply();
                Assert.That(screen.Frame(high, false, camera), Is.EqualTo(4));
                var other = new GameObject("GraphicsLevelsTests minimap").AddComponent<Camera>();
                var picture = new RenderTexture(16, 16, 16);
                try
                {
                    other.targetTexture = picture;
                    screen.Frame(high, false, other);
                    screen.Frame(high, false);
                    other.targetTexture = null;
                    other.cameraType = CameraType.Preview;
                    screen.Frame(high, false, other);
                    other.cameraType = CameraType.Game;
                    other.targetTexture = picture;
                    Assert.That(screen.Frame(high, false, other, camera), Is.EqualTo(4), "beside the game's own");
                    Assert.That((screen.Made.Count, screen.Words), Is.EqualTo((1, 1)));
                    // two that draw to it (a scene over another): the one drawn straight into it has its samples
                    other.targetTexture = null;
                    other.rect = new Rect(0f, 0f, 0.5f, 0.5f);
                    Assert.That(screen.Frame(high, false, other, camera), Is.EqualTo(4));
                    Assert.That((screen.Made.Count, screen.Words), Is.EqualTo((1, 1)));
                }
                finally
                {
                    other.targetTexture = null;
                    UnityEngine.Object.DestroyImmediate(other.gameObject);
                    UnityEngine.Object.DestroyImmediate(picture);
                }
            }
        }

        /// The render pipeline's own word that a frame begins (RenderPipeline.BeginContextRendering), said by a pipeline that
        /// draws nothing.
        sealed class AFrameBegins : UnityEngine.Rendering.RenderPipeline
        {
            protected override void Render(UnityEngine.Rendering.ScriptableRenderContext context, List<Camera> cameras) { }
            public static void Say(List<Camera> cameras) => BeginContextRendering(default, cameras);
        }

        [Test]
        public void TheScreenIsSetAsAFrameBegins_AndAFrameAllocatesNothing()
        {
            high.msaaSampleCount = 4;
            GraphicsLevels.Pipeline = () => high;
            var cameras = new List<Camera> { camera };
            using (APhoneThatGlows(false))
            {
                MapLook.Apply();
                AFrameBegins.Say(cameras);
                Assert.That((screen.Samples, screen.Words), Is.EqualTo((4, 1)));
                GraphicsLevels.Begin();                             // (play begins again: one ear, not two)
                AFrameBegins.Say(cameras);
                Assert.That((screen.Samples, screen.Words), Is.EqualTo((4, 2)));
                QuietFrame.AllocatesNothing(() => GraphicsLevels.SetTheScreen(cameras, null), "a frame straight into the screen");
            }
            using (APhoneThatGlows(true))
            {
                GraphicsLevels.SetTheScreen(cameras, null);
                Assert.That(screen.Samples, Is.EqualTo(1));
                QuietFrame.AllocatesNothing(() => GraphicsLevels.SetTheScreen(cameras, null), "a frame with the glow");
            }
            GraphicsLevels.End();
            GraphicsLevels.SetTheScreen(cameras, this);
            Assert.That(screen.Words, Is.EqualTo(3), "play has ended: nothing more");
        }

        /// The glow's last pass draws the finished picture into the screen, and on Vulkan its program belongs to that kind of
        /// target. The loading screen's own camera makes it while the warm-up's map stands under it, on a screen with the one
        /// sample it has from then on in the lobby and in a match.
        [Test]
        public void TheGlowsLastProgramIsMadeOnTheScreenItselfWhileTheGameLoads()
        {
            high.msaaSampleCount = 4;
            GraphicsLevels.Pipeline = () => high;
            using (APhoneThatGlows(true))
            {
                MapLook.SetLevel(2);                                // (as the app starts: no match has set one)
                MapLook.Apply();                                    // ShaderWarmup.BuildStage: MapBuilder.Build
                Assert.That(GlowPass.Draws(camera), Is.True, "the loading screen's camera");
                screen.Frame(high, true, camera);
                int loading = screen.Samples;
                MapLook.Clear();
                LobbyLook.Apply(2, Vector3.up, Color.grey);
                screen.Frame(high, true, camera, camera);           // (more than one camera: URP leaves the screen alone)
                Assert.That((loading, screen.Samples), Is.EqualTo((1, 1)));
                Assert.That(screen.Made, Is.Empty);
            }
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
            MapLook.Apply();
            GlowPass.Enabled = false;
            Assert.That(screen.Frame(high, false, camera), Is.EqualTo(4), "drawn straight into the screen's buffer");
            GraphicsLevels.Scale3D = 0.9f;                         // the dynamic resolution: a texture of URP's own
            Assert.That(high.msaaSampleCount, Is.EqualTo(4), "a smaller view too");
            GraphicsLevels.Scale3D = 1f;
            GraphicsLevels.Msaa = 2;                               // the lobby at HIGH
            Assert.That(GraphicsLevels.Msaa, Is.EqualTo(2), "what the lobby asks for");
            Assert.That(high.msaaSampleCount, Is.EqualTo(4));
            low.renderScale = 1f;
            GraphicsLevels.Pipeline = () => low;                   // the lobby at MEDIUM, whose asset has none of its own
            GraphicsLevels.Msaa = 2;
            Assert.That(low.msaaSampleCount, Is.EqualTo(4));
            Assert.That(screen.Frame(low, false, camera), Is.EqualTo(4), "at full size");
            GraphicsLevels.Msaa = 1;                               // ... and at LOW
            Assert.That(low.msaaSampleCount, Is.EqualTo(1), "none asked, none given");
            Assert.That(screen.Frame(low, false, camera), Is.EqualTo(1));
            Assert.That(screen.Made, Is.EqualTo(new[] { 4, 1 }));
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
                MapLook.Apply();
                GlowPass.Enabled = false;                          // (straight into the screen)
                GraphicsLevels.Scale3D = 1f;
                GraphicsLevels.Msaa = 2;
                Assert.That(high.msaaSampleCount, Is.EqualTo(2));
                Assert.That(screen.Frame(high, false, camera), Is.EqualTo(2));
                GraphicsLevels.Msaa = 4;
                Assert.That(high.msaaSampleCount, Is.EqualTo(4), "EXTREME's own 4");
                Assert.That(screen.Frame(high, false, camera), Is.EqualTo(4));
                Assert.That(lines, Is.Empty, "nothing to say: every level gets what it asks for");
                GraphicsLevels.GpuSamples = Gpu(new int[0]);
                GraphicsLevels.Msaa = 2;
                Assert.That(high.msaaSampleCount, Is.EqualTo(1), "a count the GPU has not is never asked of it");
                Assert.That(screen.Frame(high, false, camera), Is.EqualTo(1));
                Assert.That(screen.Made, Is.EqualTo(new[] { 2, 4, 1 }));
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
