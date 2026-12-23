using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>PlayMode: what a test build has to find slow pictures with, on its own (the speed test in a match: Tests/Tour/
    /// SpeedTestTourTests.cs): the reader of the engine's frame times, the watch over long pictures, and that a release build
    /// has none of it.</summary>
    public class SpeedTestWatchTests
    {
        const string TestApp = "com.lonewolf.arena.unity";

        readonly List<string> said = new List<string>();
        Action<string> say;

        [SetUp]
        public void Listen()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
            FrameTimes.ResetForTests();
            FrameMarks.Take();
            say = SlowFrames.Say;
            said.Clear();
            SlowFrames.Say = said.Add;
        }

        [TearDown]
        public void Restore()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = true;
            FrameTimes.ResetForTests();
            SlowFrames.Say = say;
        }

        static FrameTiming Timing(ulong start, double total, double main, double wait, double draw, double gpu) => new FrameTiming
        {
            frameStartTimestamp = start, cpuFrameTime = total, cpuMainThreadFrameTime = main, cpuMainThreadPresentWaitTime = wait,
            cpuRenderThreadFrameTime = draw, gpuFrameTime = gpu,
        };

        static void Tells(params FrameTiming[] timings)
        {
            FrameTimes.Latest = into =>
            {
                timings.CopyTo(into, 0);
                return timings.Length;
            };
            FrameTimes.Take();
        }

        static double[] Totals() => Enumerable.Range(0, FrameTimes.Count).Select(i => FrameTimes.At(i).Total).ToArray();

        [Test]
        public void EachPicturesTimesAreTakenOnceInTheOrderTheyWereMade()
        {
            Tells(Timing(300, 17, 9, 0, 4, 8), Timing(100, 15, 9, 0, 4, 8), Timing(200, 16, 9, 0, 4, 8));
            Assert.That(Totals(), Is.EqualTo(new[] { 15.0, 16.0, 17.0 }), "the engine gives the latest first");
            Tells(Timing(400, 18, 9, 0, 4, 8), Timing(300, 17, 9, 0, 4, 8), Timing(200, 16, 9, 0, 4, 8));
            Assert.That(Totals(), Is.EqualTo(new[] { 18.0 }), "only the new one");
            Tells(Timing(400, 18, 9, 0, 4, 8));
            Assert.That(Totals(), Is.Empty);
            Tells();
            Assert.That(Totals(), Is.Empty, "a phone that tells nothing");
        }

        [Test]
        public void TheWaitForTheScreenIsNoWork()
        {
            FrameTimes.Parts p = FrameTimes.Of(Timing(1, 33.4, 12.1, 21.0, 9.0, 14.0));
            Assert.That((p.Total, p.Main, p.Wait, p.Draw, p.Gpu, p.Cpu), Is.EqualTo((33.4, 12.1, 21.0, 9.0, 14.0, 12.1)), "the game's thread worked 12.1 ms, then it waited");
            p = FrameTimes.Of(Timing(1, 33.4, 33.1, 21.0, 9.0, 14.0));
            Assert.That(p.Main, Is.EqualTo(12.1).Within(1e-9), "a phone whose answer has the wait inside: 33.1 and 21.0 are no parts of 33.4");
            Assert.That(FrameTimes.Of(Timing(1, 33.4, 33.1, 0.2, 9.0, 14.0)).Main, Is.EqualTo(33.1), "a busy thread that hardly waits");
            Assert.That(FrameTimes.Of(Timing(1, 0.0, 12.1, 21.0, 9.0, 0.0)).Main, Is.EqualTo(12.1), "the whole is not told");
        }

        [Test]
        public void ALongPictureGetsOneLineWithItsPartsAndWhatElseHappened()
        {
            var watch = DebugOverlay.Ensure(TestApp).GetComponent<SlowFrames>();
            Assert.That(watch, Is.Not.Null, "every test build has the watch");
            FrameTimes.Latest = into => 0;
            watch.Picture(16.7, 0, 0, false);
            watch.Picture(134.0, FrameMarks.Heat, 1, false);
            watch.Picture(900.0, FrameMarks.Asset, 0, true);              // (a scene loads)
            Assert.That(said, Is.Empty, "its parts are not known yet");
            Tells(Timing(100, 16.8, 9, 0, 4, 8), Timing(200, 134.2, 118, 12, 4, 9));
            watch.Picture(16.7, 0, 0, false);
            Assert.That(said, Has.Count.EqualTo(1));
            Assert.That(said[0], Does.StartWith("SLOWFRAME 134 ms: cpu 118.0 wait 12.0 draw 4.0 gpu 9.0, garbage 1, "));
            Assert.That(said[0], Does.EndWith(", with heat"));
        }

        /// <summary>In the app's own loop: the picture that hung has the mark that was set in it, and only that one.</summary>
        [UnityTest]
        public IEnumerator APictureThatHangsIsToldWithWhatHappenedInIt()
        {
            DebugOverlay.Ensure(TestApp);
            yield return new WaitForSecondsRealtime(SlowFrames.QUIET_S + 0.2f);
            FrameMarks.Set(FrameMarks.Sweep);
            Thread.Sleep(120);
            for (int i = 0; i < SlowFrameRules.WAIT + 4; i++)
                yield return null;
            string[] lines = said.Where(l => l.EndsWith(", with sweep", StringComparison.Ordinal)).ToArray();
            Assert.That(lines, Has.Length.EqualTo(1), string.Join("\n", said));
            int ms = int.Parse(lines[0].Split(' ')[1], CultureInfo.InvariantCulture);
            Assert.That(ms, Is.GreaterThanOrEqualTo(119), lines[0]);
        }

        [Test]
        public void ANormalPictureAllocatesNothing()
        {
            var watch = DebugOverlay.Ensure(TestApp).GetComponent<SlowFrames>();
            FrameTimes.Take();
            watch.Picture(16.7, 0, 0, false);
            Assert.That(() =>
            {
                for (int i = 0; i < 100; i++)
                {
                    FrameTimes.Take();
                    watch.Picture(16.7, FrameMarks.BotWay, 0, false);
                }
            }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }

        [Test]
        public void AReleaseBuildHasNoWatch()
        {
            Assert.That(DebugOverlay.Ensure(BuildInfo.ReleasePackage), Is.Null);
            Assert.That(UnityEngine.Object.FindObjectsByType<SlowFrames>(FindObjectsSortMode.None), Is.Empty);
        }

        [Test]
        public void TheSettingsOfferTheSpeedTestInATestBuildOnly()
        {
            Assert.That(DebugOverlay.Ensure(BuildInfo.ReleasePackage), Is.Null);
            Assert.That(SettingsPanel.SpeedTest, Is.Null, "a release build has no such row");
            DebugOverlay.Ensure(TestApp);
            Assert.That(SettingsPanel.SpeedTest, Is.Not.Null);
            DebugOverlay.ResetForTests();
            Assert.That(SettingsPanel.SpeedTest, Is.Null);
        }
    }
}
