using System;
using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game.World;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the log's frame-rate line (FrameRateLog): when it is due, what it says, and that the overlay writes it at
    /// the app's first frame and after a change of the FPS setting; and that a scene's PerfGovernor aims at the phone's own
    /// rate while it runs (its rules: Tests/Game/World/PerfGovernorTests.cs).
    /// </summary>
    public class FrameRateLogTests
    {
        const string TestApp = "com.lonewolf.arena.unity";
        const double Frame = 1.0 / 60.0;

        int frameRate;

        [SetUp]
        public void Prepare()
        {
            frameRate = Application.targetFrameRate;
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
        }

        [TearDown]
        public void Restore()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = true;
            Application.targetFrameRate = frameRate;
        }

        /// <summary>Runs `log` for `seconds` with the same readings: what the lines were about, and how long until each.</summary>
        static string Run(FrameRateLog log, double seconds, int target, double hz)
        {
            string lines = "";
            for (int i = 1; i * Frame <= seconds + 1e-9; i++)
            {
                string when = log.Step(Frame, target, hz);
                if (when != null)
                    lines += when + " @" + (i * Frame).ToString("0.0", CultureInfo.InvariantCulture) + ";";
            }
            return lines;
        }

        [Test]
        public void OneLineAtTheFirstFrameAndOneOnceTheScreenHasAnswered()
        {
            var log = new FrameRateLog();
            Assert.That(log.Step(0.0, 60, 60.0), Is.EqualTo("at the first frame"));
            Assert.That(Run(log, 10.0, 60, 60.0), Is.EqualTo("after the start @2.0;"), "and then nothing: no change");
            Assert.That(Run(log, 60.0, 60, 60.000004), Is.EqualTo(""), "a phone's 60.000004 Hz is 60 Hz");
        }

        [Test]
        public void AChangeOfTheSettingIsLoggedOnceTheScreenHasAnswered()
        {
            var log = new FrameRateLog();
            log.Step(0.0, 60, 60.0);
            Run(log, 5.0, 60, 60.0);
            Assert.That(Run(log, 5.0, 30, 60.0), Is.EqualTo("after a settings change @2.0;"));
            // the player tries two choices, one second apart: one line, for the one that stayed
            Assert.That(Run(log, 1.0, 90, 60.0), Is.EqualTo(""));
            Assert.That(Run(log, 5.0, 60, 60.0), Is.EqualTo("after a settings change @2.0;"));
            // the screen's answer to it comes while the line waits: that line has it, and no second one follows
            Assert.That(Run(log, 1.0, 90, 60.0), Is.EqualTo(""));
            Assert.That(Run(log, 5.0, 90, 90.0), Is.EqualTo("after a settings change @1.0;"));
        }

        [Test]
        public void AChangeOfTheScreensRateIsLoggedAtMostEveryTwoSeconds()
        {
            var log = new FrameRateLog();
            log.Step(0.0, 60, 60.0);
            Run(log, 5.0, 60, 60.0);
            Assert.That(Run(log, 10.0, 60, 30.0), Is.EqualTo("after the screen's rate changed @2.0;"), "paced to half the screen's rate");
            Assert.That(Run(log, 10.0, 60, 60.0), Is.EqualTo("after the screen's rate changed @2.0;"), "and back");
            // a rate that goes to and fro every half second: never more than one line in two seconds
            int lines = 0;
            for (int i = 0; i < 40; i++)
                if (Run(log, 0.5, 60, i % 2 == 0 ? 30.0 : 60.0) != "")
                    lines++;
            Assert.That(lines, Is.InRange(8, 10), "in 20 s");
            // a rate Unity cannot tell yet (no number, or endless) and then can
            log = new FrameRateLog();
            log.Step(0.0, 60, double.NaN);
            Assert.That(Run(log, 5.0, 60, double.PositiveInfinity), Is.EqualTo("after the start @2.0;"));
            Assert.That(Run(log, 5.0, 60, 60.0), Is.EqualTo("after the screen's rate changed @2.0;"));
        }

        [Test]
        public void TheLineReadsTheSameInEveryLanguage()
        {
            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");   // a decimal comma
                Assert.That(FrameRateLog.Line(FrameRateLog.AtFirstFrame, 60, 0, 60.000004, 29.97, true), Is.EqualTo(
                    "WolfArena: frame rate at the first frame: targetFrameRate 60, vSyncCount 0, screen 60.00 Hz (Android), "
                    + "29.97 Hz (Unity), frame pacing on"));
                Assert.That(FrameRateLog.Line(FrameRateLog.AfterSetting, -1, 1, -1.0, double.NaN, false), Is.EqualTo(
                    "WolfArena: frame rate after a settings change: targetFrameRate -1, vSyncCount 1, screen unknown (Android), "
                    + "unknown (Unity), frame pacing off"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Test]
        public void TheAndroidRateIsThePhonesOwn()
        {
            bool had = Services.TryGet(out IPlatform before);
            Services.Register<IPlatform>(new Platform(new PlatformTests.FakeOs { DisplayHz = 59.94, TopHz = 120.0, UnityHz = 30.0 }, null));
            try
            {
                LogAssert.Expect(LogType.Log, new Regex("^WolfArena: frame rate at the first frame: .*, screen 59\\.94 Hz \\(Android\\), "));
                new FrameRateLog().Tick(0.0);
            }
            finally
            {
                if (had)
                    Services.Register(before);
                else
                    Services.Reset();   // (none was in before: the tests' reset, PLAN 2.2)
            }
        }

        [UnityTest]
        public IEnumerator ARunningGovernorAimsAtThePhonesOwnRate()
        {
            bool had = Services.TryGet(out IPlatform before);
            // 48: a rate that no test machine's screen has, so a target taken from Unity's reading is another one
            Services.Register<IPlatform>(new Platform(new PlatformTests.FakeOs { DisplayHz = 48.0, TopHz = 120.0 }, null));
            Application.targetFrameRate = 60;
            var scene = new GameObject("FrameRateLogTests.Scene");
            try
            {
                PerfGovernor governor = PerfGovernor.Attach(scene, 1.0, false);
                governor.Auto = null;   // (whatever ran before this test: no automated run, nothing to measure)
                for (int i = 0; i < 3; i++)
                    yield return null;   // the first frame starts its clock, the next one sets the target
                Assert.That(governor.TargetS, Is.EqualTo(1.0 / 48.0), "60 FPS asked for on a 48 Hz phone");
            }
            finally
            {
                UnityEngine.Object.Destroy(scene);
                if (had)
                    Services.Register(before);
                else
                    Services.Reset();   // (as above)
            }
        }

        [UnityTest]
        public IEnumerator TheOverlayWritesItAtTheFirstFrameAndAfterASettingsChange()
        {
            Application.targetFrameRate = 45;   // (no player's choice: these lines are this test's)
            LogAssert.Expect(LogType.Log, new Regex("^WolfArena: frame rate at the first frame: targetFrameRate 45, vSyncCount \\d+, "
                + "screen (\\d+\\.\\d\\d Hz|unknown) \\(Android\\), (\\d+\\.\\d\\d Hz|unknown) \\(Unity\\), frame pacing on$"));
            Assert.That(DebugOverlay.Ensure(TestApp), Is.Not.Null);
            yield return null;
            yield return null;
            Application.targetFrameRate = 50;   // what the FPS setting does (DataServices.ApplySettings)
            LogAssert.Expect(LogType.Log, new Regex("^WolfArena: frame rate after a settings change: targetFrameRate 50, "));
            float until = Time.realtimeSinceStartup + (float)FrameRateLog.SettleS + 0.5f;
            while (Time.realtimeSinceStartup < until)
                yield return null;
        }
    }
}
