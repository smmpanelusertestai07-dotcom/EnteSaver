// World lane, Unity's own (no Godot source): the governor on a phone whose frames are held back from outside the game, by a
// battery saver, a 30 Hz screen mode or a heat limit on the screen (PerfGovernor.HeldFromOutside). Godot's governor goes by
// the frame time alone: AUTO graphics fell to LOW there and the 3D resolution went down and up again, for nothing. Such
// frames take nothing off the picture here, nor do frames that the processor makes long; a phone whose graphics chip really is
// too slow steps down exactly as in Godot. The last tests play back the frames of the phone test of 22 Dec, a phone held at 30
// from outside: the numbers of its log.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using static WolfArena.Game.Tests.World.GodotChecks;

namespace WolfArena.Game.Tests.World
{
    public class PerfGovernorHeldTests
    {
        const double T60 = 1000.0 / 60.0;
        /// Every second refresh of a 60 Hz screen.
        const double AT30 = 1000.0 / 30.0;

        readonly List<GameObject> made = new List<GameObject>();
        readonly List<string> lines = new List<string>();        // the governor's lines in the log
        PerfGovernor.TimingSource gameTiming;

        [SetUp]
        public void SetUp()
        {
            PerfGovernor.KnowsTheBeat = false;                       // Godot's rule; ModelPhoneTests has the one that is on
            GraphicsLevels.Scale3D = 1f;
            GraphicsLevels.ShortSide = () => 1080;
            Services.Reset();
            gameTiming = PerfGovernor.LatestTiming;
            lines.Clear();
            Application.logMessageReceived += Hear;
        }

        [TearDown]
        public void TearDown()
        {
            PerfGovernor.KnowsTheBeat = true;
            Application.logMessageReceived -= Hear;
            PerfGovernor.LatestTiming = gameTiming;
            foreach (GameObject go in made)
                if (go != null)
                    UnityEngine.Object.DestroyImmediate(go);
            made.Clear();
            GraphicsLevels.Scale3D = 1f;
            GraphicsLevels.ShortSide = GraphicsLevels.TheScreensShortSide;
            Services.Reset();
        }

        void Hear(string text, string stack, LogType type)
        {
            if (text.StartsWith("WolfArena: AUTO graphics", StringComparison.Ordinal)
                || text.StartsWith("WolfArena: the 3D resolution", StringComparison.Ordinal))
                lines.Add(text);
        }

        // ---------------------------------------------------------------- the rule

        /// `count` frames of `ms` with `busy` ms of work each, at an `fps` setting on a screen of `hz` (0: unknown).
        static bool Held(double ms, double busy, int fps = 60, double hz = 60.0, int count = 60) =>
            Held(fps, hz, (count, ms, busy));

        static bool Held(int fps, double hz, params (int count, double ms, double busy)[] parts)
        {
            float[] frames = parts.SelectMany(p => Enumerable.Repeat((float)p.ms, p.count)).ToArray();
            float[] work = parts.SelectMany(p => Enumerable.Repeat((float)p.busy, p.count)).ToArray();
            return PerfGovernor.HeldFromOutside(frames, work, frames.Length, 1000.0 / PerfGovernor.TargetFps(fps, hz),
                hz > 1.0 ? 1000.0 / hz : 0.0);
        }

        [Test]
        public void LongEvenFramesWhoseWorkFitsTheTargetAreHeld()
        {
            All(() =>
            {
                Check(Held(AT30, 12.2), "the phone test: a 60 Hz phone held at 30 with 12.2 ms of work (MEDIUM)");
                Check(Held(AT30, 8.5), "... and with 8.5 (LOW)");
                Check(Held(AT30, 13.3), "work at 80 % of the target");
                Check(Held(50.0, 9.0) && Held(1000.0 / 15.0, 12.0), "every third and every fourth refresh");
                Check(Held(AT30, 12.2, 60, 0.0), "a screen that does not tell its rate: the target alone is the beat");
                Check(Held(1000.0 / 45.0, 12.0, 60, 90.0), "60 FPS on a 90 Hz screen that shows every second refresh");
                Check(Held(AT30, 12.0, 60, 90.0) && Held(25.0, 12.0, 60, 120.0) && Held(1000.0 / 48.0, 12.0, 60, 144.0),
                    "whole refreshes of a 90, 120 and 144 Hz screen that are no whole number of the target");
                Check(Held(T60, 5.0, 120, 120.0) && Held(AT30, 5.0, 120, 120.0), "held at 60 and at 30 where 120 is asked");
                Check(Held(1000.0 / 15.0, 25.0, 30, 60.0), "30 FPS asked, 15 shown");
                Check(Held(60, 60.0, (55, AT30, 12.2), (5, 300.0, 12.2)), "a long frame now and then (one in twelve)");
                Check(Held(60, 60.0, (15, AT30 - 3.0, 12.2), (30, AT30, 12.2), (15, AT30 + 3.0, 12.2)), "a clock that is 3 ms off");
                Check(Held(60, 60.0, (55, AT30, 12.2), (5, AT30, 0.0)), "the timer late with one frame in twelve");
                Check(Held(60, 60.0, (55, AT30, 12.2), (5, AT30, 40.0)), "one frame in twelve of real work");
            });
        }

        [Test]
        public void EveryOtherWindowIsNotHeld()
        {
            All(() =>
            {
                Check(!Held(T60, 5.0) && !Held(19.0, 5.0), "frames on target, or nearly");
                Check(!Held(AT30, 12.0, 30), "30 FPS asked and shown");
                // too slow, or not known to be fast enough
                Check(!Held(AT30, 0.0), "no work told: a driver without a GPU timer");
                Check(!Held(AT30, 13.5) && !Held(AT30, 15.0), "work near the target");
                Check(!Held(AT30, 17.0) && !Held(AT30, 30.0), "work over the target");
                Check(!Held(AT30, 26.0), "a GPU that clocks itself down while it is held");
                Check(!Held(T60, 6.0, 120, 120.0), "120 FPS: 6 of 8.3 ms leave less than 3 to spare");
                Check(!Held(60, 60.0, (50, AT30, 12.2), (10, AT30, 0.0)), "the timer silent for one frame in six");
                Check(!Held(60, 60.0, (50, AT30, 12.2), (10, AT30, 20.0)), "one frame in six of real work");
                // not even, or no whole number of refreshes
                Check(!Held(60, 60.0, (40, AT30, 12.2), (20, T60, 12.2)), "a phone at its limit: some refreshes missed, others not");
                Check(!Held(60, 60.0, (30, AT30, 12.2), (30, 50.0, 12.2)), "two and three refreshes by turns");
                Check(!Held(20.0, 8.0) && !Held(27.0, 12.0) && !Held(42.0, 12.0), "frames of no whole number of refreshes");
                Check(!Held(27.0, 12.0, 60, 0.0), "... nor of targets, on a screen that does not tell");
                // nothing to go by
                Check(!Held(AT30, 12.2, 60, 60.0, PerfGovernor.HELD_MIN - 1), "too few frames");
                Check(!PerfGovernor.HeldFromOutside(new float[0], new float[0], 0, T60, T60), "none at all");
                Check(!Held(AT30, double.NaN) && !Held(AT30, double.PositiveInfinity) && !Held(double.NaN, 12.2),
                    "a timer that tells no number");
            });
        }

        // ---------------------------------------------------------------- the dynamic resolution

        /// A phone: the frame it shows `t` s into the run with the 3D scale at `scale` (ms), and what its CPU and GPU were busy
        /// with it (0: not told).
        delegate (double ms, double cpu, double gpu) Phone(double t, double scale);

        /// Runs a phone's frames through the governor for `seconds` in the middle of a round: each change of the 3D scale, as
        /// "2.8 s 0.95".
        static List<string> Play(PerfGovernor g, double seconds, Phone phone)
        {
            var steps = new List<string>();
            double t = 0.0;
            while (t < seconds)
            {
                (double ms, double cpu, double gpu) = phone(t, g.Scale);
                double was = g.Scale;
                g.Advance(ms / 1000.0, 99.0, cpu, gpu);
                t += ms / 1000.0;
                if (Math.Abs(g.Scale - was) > 0.0005)
                    steps.Add(Text(t, "0.0") + " s " + Text(g.Scale, "0.00"));
            }
            return steps;
        }

        static string Text(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);

        static double Second(string step) => double.Parse(step.Substring(0, step.IndexOf(' ')), CultureInfo.InvariantCulture);

        PerfGovernor NewGovernor(double hz = 60.0, int fps = 60)
        {
            var go = new GameObject("PerfGovernorHeldTests");
            made.Add(go);
            PerfGovernor g = go.AddComponent<PerfGovernor>();
            PerfGovernor.LatestTiming = NoTimer;
            g.Process(0.001, -1, fps, hz);                // (sets the target and the screen's tick)
            g.ResetLevel(1.0);
            return g;
        }

        static bool NoTimer(out FrameTiming t)
        {
            t = default;
            return false;
        }

        /// Minutes held at 30: Godot's governor lowers the 3D resolution at 3, 26, 70, 153 and 277 s, each with a frame of its
        /// own to make, and takes it back 3 s later; here it stays, and a test build's log says once for a level why.
        [Test]
        public void AHeldPhoneKeepsItsResolution()
        {
            PerfGovernor g = NewGovernor();
            List<string> godot = Play(g, 300.0, (t, s) => (AT30, 0.0, 0.0));
            Assert.That(godot.Where(x => x.EndsWith("0.95")).Select(x => Math.Round(Second(x))).ToArray(),
                Is.EqualTo(new[] { 3.0, 26.0, 70.0, 153.0, 277.0 }), "without the frames' work (Godot's rule): " + string.Join(", ", godot));
            Assert.That(lines, Is.Empty);

            g.ResetLevel(1.0);
            Assert.That(Play(g, 600.0, (t, s) => (AT30, 9.0, 12.2)), Is.Empty, "12.2 of 16.7 ms busy: held");
            Assert.That(lines, Is.EqualTo(new[] { "WolfArena: the 3D resolution stays at 100 %: median frame 33.3 ms, busy 12.2 ms, "
                + "target 16.7 ms, held from outside the game" }), "one line for a level");
            g.ResetLevel(0.85);
            Assert.That(Play(g, 60.0, (t, s) => (AT30, 6.0, 8.5)), Is.Empty);
            Assert.That(lines, Has.Count.EqualTo(2), "another level: a line of its own");
            Assert.That(lines[1], Does.Contain("stays at 85 %").And.Contain("busy 8.5 ms"));
        }

        /// A phone whose graphics chip really is too slow, or may be, steps down exactly as Godot's governor, which knows of no work.
        [Test]
        public void ASlowPhoneStepsDownAsInGodot()
        {
            double Paced(double work) => Math.Ceiling(work / T60) * T60;      // Android's frame pacing: whole refreshes only
            var slow = new Dictionary<string, Phone>
            {
                ["a GPU too slow at full size"] = (t, s) => (Math.Max(10.0, 25.0 * s * s), 8.0, Math.Max(10.0, 25.0 * s * s)),
                ["the same with its frames paced"] = (t, s) => (Paced(25.0 * s * s), 8.0, 25.0 * s * s),
                ["a very slow GPU"] = (t, s) => (60.0 * s * s, 8.0, 60.0 * s * s),
                ["work near the target"] = (t, s) => (AT30, 9.0, 14.5),
                ["a GPU that clocks itself down"] = (t, s) => (AT30, 9.0, 26.0),
                ["a GPU without a timer"] = (t, s) => (AT30, 9.0, 0.0),
                ["a GPU timer that tells next to nothing"] = (t, s) => (AT30, 9.0, 0.02),
                ["a CPU that is not told"] = (t, s) => (AT30, 0.0, 12.2),
                ["refreshes missed now and then"] = (t, s) => ((int)(t * 12.0) % 3 == 0 ? T60 : AT30, 9.0, 12.2),
            };
            All(() =>
            {
                foreach (KeyValuePair<string, Phone> p in slow)
                {
                    PerfGovernor g = NewGovernor();
                    List<string> godot = Play(g, 200.0, (t, s) => (p.Value(t, s).ms, 0.0, 0.0));
                    g.ResetLevel(1.0);
                    List<string> here = Play(g, 200.0, p.Value);
                    Check(godot.Count > 0 && Second(godot[0]) < 5.0, p.Key + ": Godot steps down (" + string.Join(", ", godot) + ")");
                    Check(here.SequenceEqual(godot), p.Key + ": " + string.Join(", ", here) + ", Godot " + string.Join(", ", godot));
                }
            });
            Assert.That(lines, Is.Empty, "none of them is held");
        }

        /// The processor is what makes the frames long, and the graphics chip is done well before it: a smaller picture gives nothing.
        /// The size stays, where Godot's governor makes it smaller and bigger again, and a test build's log says once for a level why.
        [Test]
        public void ASlowProcessorKeepsTheSize()
        {
            var slow = new Dictionary<string, Phone>
            {
                ["a slow processor"] = (t, s) => (22.0, 21.0, 9.0),
                ["the same with its frames paced"] = (t, s) => (AT30, 21.0, 9.0),
                ["a little too slow, the chip not far behind"] = (t, s) => (AT30, 19.5, 13.0 * s * s),
            };
            All(() =>
            {
                foreach (KeyValuePair<string, Phone> p in slow)
                {
                    PerfGovernor g = NewGovernor();
                    lines.Clear();
                    List<string> godot = Play(g, 200.0, (t, s) => (p.Value(t, s).ms, 0.0, 0.0));
                    g.ResetLevel(1.0);
                    List<string> here = Play(g, 200.0, p.Value);
                    Check(godot.Count > 4, p.Key + ": Godot's size goes down and up (" + string.Join(", ", godot) + ")");
                    Check(here.Count == 0, p.Key + ": the size stays (" + string.Join(", ", here) + ")");
                    Check(lines.Count == 1 && lines[0].StartsWith("WolfArena: the 3D resolution stays at 100 %: median frame ", StringComparison.Ordinal)
                        && lines[0].Contains(" the graphics chip only "), p.Key + ": one line (" + string.Join("; ", lines) + ")");
                }
            });
        }

        /// A step down that did not help is taken back, once, also when it is the processor that turns out to be the slow part.
        [Test]
        public void AStepThatTheProcessorMadeUselessIsTakenBack()
        {
            PerfGovernor g = NewGovernor();
            List<string> steps = Play(g, 200.0, (t, s) => (AT30, 21.0, t < 3.0 ? 25.0 : 10.0));
            Assert.That(steps.Select(x => x.Substring(x.Length - 4)), Is.EqualTo(new[] { "0.95", "1.00" }), string.Join(", ", steps));
        }

        /// A battery saver that comes and goes: nothing is taken off while it holds the frames, and once it lets go the
        /// resolution goes back up as ever, one step each RAISE_HOLD s. A real step down before it is neither undone nor added to.
        [Test]
        public void AHoldOfSomeSecondsChangesNothingAndAfterItTheResolutionGoesUpAsEver()
        {
            PerfGovernor g = NewGovernor();
            const double FREE = 24.0;
            // too slow for 3.3 s (a step down to 0.95 after 2.8), then held at 30 until FREE, then 60 FPS
            List<string> steps = Play(g, 60.0, (t, s) => t < 3.3 ? (22.0, 9.0, 21.0) : t < FREE ? (AT30, 9.0, 12.2) : (T60, 9.0, 12.2));
            Assert.That(steps, Has.Count.EqualTo(2), string.Join(", ", steps));
            Assert.That(steps[0], Does.EndWith("0.95"));
            Assert.That(Second(steps[0]), Is.LessThan(3.3), "the real step down");
            Assert.That(steps[1], Does.EndWith("1.00"));
            Assert.That(Second(steps[1]), Is.InRange(FREE + PerfGovernor.RAISE_HOLD, FREE + PerfGovernor.RAISE_HOLD + 2.0),
                "back up once 60 FPS has held for RAISE_HOLD s");
        }

        /// The average lags behind the frames for a second: once the phone lets go, the last window of long frames ends on
        /// frames that are on target. Whenever that is, the end of a hold takes nothing off.
        [Test]
        public void TheEndOfAHoldTakesNothingOff()
        {
            // the screen, the FPS asked, the frames while the phone holds them, the work, how much the clock is off
            var holds = new (double hz, int fps, double ms, double busy, double off)[]
            {
                (60.0, 60, AT30, 12.2, 0.0), (60.0, 60, AT30, 12.2, 2.0), (60.0, 60, 50.0, 12.2, 1.0),
                (90.0, 90, AT30, 7.0, 1.0), (90.0, 60, 1000.0 / 45.0, 12.0, 1.0),
                (120.0, 120, AT30, 5.0, 0.5), (120.0, 120, T60, 5.0, 0.5), (60.0, 30, 1000.0 / 15.0, 20.0, 2.0),
            };
            All(() =>
            {
                foreach ((double hz, int fps, double ms, double busy, double off) in holds)
                {
                    PerfGovernor g = NewGovernor(hz, fps);
                    var late = new List<string>();
                    for (double free = 10.0; free < 13.0; free += 0.05)
                    {
                        int i = 0;
                        g.ResetLevel(1.0);
                        // (one frame in 47 of the free ones is long: a phone that changes its mode is not at rest yet)
                        List<string> steps = Play(g, 16.0, (t, s) => (off * (i++ % 3 - 1)
                            + (t < free ? ms : i % 47 == 0 ? 2.0 * g.TargetS * 1000.0 : g.TargetS * 1000.0), 0.6 * busy, busy));
                        if (steps.Count > 0)
                            late.Add(Text(free, "0.00") + " s: " + string.Join(", ", steps));
                    }
                    Check(late.Count == 0, fps + " FPS on " + hz + " Hz held at " + Text(1000.0 / ms, "0") + ": " + late.Count
                        + " of 60 ends lower the resolution (" + string.Join("; ", late.Take(3)) + ")");
                }
            });
        }

        /// Real work that ends in the same second: its frames were long for a reason, and the governor steps down as in Godot.
        [Test]
        public void TheEndOfRealWorkStepsDownAsInGodot()
        {
            PerfGovernor g = NewGovernor();
            int down = 0;
            All(() =>
            {
                for (double end = 5.0; end < 9.0; end += 0.05)
                {
                    var told = new Queue<double>(Enumerable.Repeat(10.0, 4));       // (the timer tells a frame four frames late)
                    double Work(double t)
                    {
                        told.Enqueue(t >= 3.0 && t < end ? 21.0 : 10.0);
                        return told.Dequeue();
                    }
                    double Ms(double t) => t >= 3.0 && t < end ? AT30 : T60;
                    g.ResetLevel(1.0);
                    List<string> godot = Play(g, 20.0, (t, s) => (Ms(t), 0.0, 0.0));
                    g.ResetLevel(1.0);
                    List<string> here = Play(g, 20.0, (t, s) => (Ms(t), 9.0, Work(t)));
                    down += godot.Count > 0 ? 1 : 0;
                    Check(here.SequenceEqual(godot), Text(end - 3.0, "0.00") + " s of it: " + string.Join(", ", here) + ", Godot "
                        + string.Join(", ", godot));
                }
            });
            Assert.That(down, Is.GreaterThan(40), "most of them are long enough for a step");
        }

        /// Every screen, every frame rate asked, a weak GPU, a little and much too slow, its frames paced to whole refreshes or not:
        /// the same steps at the same times as Godot's rule. A weak CPU instead: the size stays.
        [Test]
        public void EveryPhoneWhoseGpuIsTooSlowStepsDownAsInGodot()
        {
            int phones = 0, stepped = 0;
            All(() =>
            {
                foreach (double hz in new[] { 60.0, 90.0, 120.0, 144.0 })
                    foreach (int fps in new[] { 30, 60, 90, 120 })
                        foreach (double much in new[] { 1.02, 1.2, 1.5, 2.0, 3.0 })
                            for (int kind = 0; kind < 4; kind++)
                            {
                                bool weakGpu = kind < 2, paced = kind % 2 == 0;
                                double target = 1000.0 / PerfGovernor.TargetFps(fps, hz), tick = 1000.0 / hz;
                                double Work(double s) => target * much * (weakGpu ? s * s : 1.0);
                                double Ms(double s) => paced ? Math.Ceiling(Math.Max(Work(s), target) / tick - 0.001) * tick : Math.Max(Work(s), target);
                                PerfGovernor g = NewGovernor(hz, fps);
                                List<string> godot = Play(g, 40.0, (t, s) => (Ms(s), 0.0, 0.0));
                                g.ResetLevel(1.0);
                                List<string> here = Play(g, 40.0, (t, s) => (Ms(s), weakGpu ? 0.5 * target : Work(s), weakGpu ? Work(s) : 0.5 * target));
                                phones++;
                                stepped += godot.Count > 0 ? 1 : 0;
                                Check(weakGpu ? here.SequenceEqual(godot) : here.Count == 0, hz + " Hz, " + fps + " FPS, "
                                    + Text(target * much, "0.0") + " ms of " + (weakGpu ? "GPU" : "CPU") + " work" + (paced ? ", paced" : "")
                                    + ": " + string.Join(", ", here) + ", Godot " + string.Join(", ", godot));
                            }
            });
            Assert.That(stepped, Is.GreaterThan(phones / 2), stepped + " of " + phones + " phones step down at all");
        }

        /// Held at first, then hot: once the work no longer fits the target the governor steps down as in Godot.
        [Test]
        public void AHeldPhoneThatGetsTooSlowStepsDown()
        {
            PerfGovernor g = NewGovernor();
            List<string> steps = Play(g, 40.0, (t, s) => (AT30, 9.0, t < 20.0 ? 12.2 : 25.0));
            Assert.That(steps, Is.Not.Empty);
            Assert.That(Second(steps[0]), Is.InRange(20.0, 20.0 + 2.0 * PerfGovernor.SLOW_HOLD + 0.5), string.Join(", ", steps));
        }

        // ---------------------------------------------------------------- what the timer tells

        /// _process: each frame's work is FrameTimingManager's latest: the main thread's, which it tells without the wait for the screen
        /// (`waitInside`: a phone that counts it in), or the render thread's, and the GPU's. A timer with nothing to tell yet, a silent
        /// GPU, and a timer that stands still tell nothing: the governor steps down as in Godot.
        [Test]
        public void TheWorkIsTheFrameTimersAndAStandingTimerTellsNothing([Values] bool waitInside)
        {
            PerfGovernor g = NewGovernor();
            ulong frame = 0;
            bool stands = false;
            double gpu = 12.2;
            PerfGovernor.LatestTiming = (out FrameTiming t) =>
            {
                if (!stands)
                    frame++;
                t = new FrameTiming
                {
                    frameStartTimestamp = frame * 33333,
                    cpuFrameTime = AT30,
                    cpuMainThreadFrameTime = waitInside ? AT30 : 9.0,
                    cpuMainThreadPresentWaitTime = AT30 - 9.0,
                    cpuRenderThreadFrameTime = 6.0,
                    gpuFrameTime = gpu,
                };
                return frame > 4;                            // (it tells a frame some frames late)
            };
            double Lowest(double seconds)
            {
                double lowest = 1.0;
                for (double t = 0.0; t < seconds; t += 1.0 / 30.0)
                {
                    g.Process(1.0 / 30.0, 1, 60, 60.0);
                    lowest = Math.Min(lowest, g.Scale);
                    Assert.That(GraphicsLevels.Scale3D, Is.EqualTo((float)g.Scale), "the 3D view follows");
                }
                return lowest;
            }

            Assert.That(Lowest(60.0), Is.EqualTo(1.0), "9 ms of the CPU and 12.2 of the GPU in 33.3: held");
            stands = true;
            Assert.That(Lowest(5.0), Is.EqualTo(0.95).Within(1e-9), "the same frame told again and again");
            stands = false;
            g.ResetLevel(1.0);
            Assert.That(Lowest(60.0), Is.EqualTo(1.0));
            gpu = 0.0;
            Assert.That(Lowest(5.0), Is.EqualTo(0.95).Within(1e-9), "the GPU's time no longer told");
        }

        /// 19.5 ms of the main thread's work beside a wait of 13.8 for the screen, as the engine tells them, are 19.5 and not the 5.7 that
        /// are left when the wait is taken off once more: too much for 60 a second, so nothing here is held from outside.
        [Test]
        public void TheWaitForTheScreenIsNotTakenOffTwice()
        {
            PerfGovernor g = NewGovernor();
            PerfGovernor.LatestTiming = (out FrameTiming t) =>
            {
                t = new FrameTiming
                {
                    cpuFrameTime = AT30, cpuMainThreadFrameTime = 19.5, cpuMainThreadPresentWaitTime = AT30 - 19.5, cpuRenderThreadFrameTime = 1.0,
                    gpuFrameTime = 13.0,
                };
                return true;
            };
            for (int i = 0; i < 30 * 60; i++)
                g.Process(1.0 / 30.0, 1, 60, 60.0);
            Assert.That(g.Scale, Is.EqualTo(1.0));
            Assert.That(lines, Is.EqualTo(new[] { "WolfArena: the 3D resolution stays at 100 %: median frame 33.3 ms, busy 19.5 ms, "
                + "target 16.7 ms, the graphics chip only 13.0 ms" }));
        }

        /// Every frame of a match asks the timer and keeps its answer: nothing of it is garbage, the look at a full window too.
        [Test]
        public void AFrameLeavesNoGarbage()
        {
            PerfGovernor g = NewGovernor();
            PerfGovernor.LatestTiming = (out FrameTiming t) =>
            {
                t = new FrameTiming { cpuMainThreadFrameTime = 9.0, gpuFrameTime = 12.2 };
                return true;
            };
            void Match()
            {
                for (int i = 0; i < 300; i++)
                    g.Process(1.0 / 30.0, 1, 60, 60.0);
            }

            Match();                                         // (the level's one line in the log)
            Assert.That(lines, Has.Count.EqualTo(1));
            QuietFrame.AllocatesNothing(Match, "300 frames, five windows");
            Assert.That(g.Scale, Is.EqualTo(1.0));
        }

        // ---------------------------------------------------------------- AUTO graphics

        [Test]
        public void AutoTakesNoLevelDownForHeldFrames()
        {
            List<float> frames = Enumerable.Repeat((float)AT30, 90).ToList();
            All(() =>
            {
                for (int level = 0; level <= 2; level++)
                {
                    Check(PerfGovernor.RefineLevel(level, frames, 12.2, T60, true, true) == level, "level " + level + ": held, it stays");
                    Check(PerfGovernor.RefineLevel(level, frames, 5.0, T60, true, true) == level, "... with little work too: no level up on "
                        + "frames that show nothing of the next level");
                    Check(PerfGovernor.RefineLevel(level, frames, 12.2, T60) == Math.Max(level - 2, 0), "... and Godot's rule: two down");
                }
            });
        }

        /// AUTO on a held phone keeps the level it measured, in one measurement, and its line in the log says why. With the GPU's
        /// time not told it goes down as in Godot.
        [Test]
        public void AutoKeepsTheLevelOfAHeldPhone([Values] bool gpuTold)
        {
            GameState game = AutoGraphicsTests.NewGame();
            var auto = new AutoGraphics(game, () => { }, () => 1);
            PerfGovernor g = NewGovernor();
            g.Auto = auto;
            auto.StartAutoGraphics();
            g.ResetLevel(1.0);
            for (int i = 0; auto.AutoGraphicsPending && i < 2000; i++)
                g.ProbeFrame(1.0 / 30.0, 9.0, gpuTold ? 12.2 : 0.0);
            Assert.That(auto.AutoGraphicsPending, Is.False);
            Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(gpuTold ? 1 : 0), gpuTold ? "MEDIUM stays" : "LOW, as in Godot");
            Assert.That(lines[0], Does.StartWith("WolfArena: AUTO graphics picked " + (gpuTold ? "MEDIUM" : "LOW") + " (measured at MEDIUM): "
                + "median frame 33.3 ms, busy " + (gpuTold ? "12.2 ms" : "unknown") + ", target 16.7 ms, screen "));
            Assert.That(lines[0].EndsWith(" (Unity), held from outside the game"), Is.EqualTo(gpuTold), lines[0]);
            Assert.That(lines, Has.Count.EqualTo(gpuTold ? 1 : 2), "a lowered level is measured once more");
        }

        // ---------------------------------------------------------------- the phone test of 22 Dec, played back

        /// Seven runs of the game on a phone that was held at 30 from outside (without the game on the screen too), as a test
        /// build's log has them: how many lines in a row, each of 5 s, with the mean frame and the longest one in ms. Without each
        /// run's first line (the app starting). Lobby and matches, at every level from LOW to HIGH.
        static readonly string[] LOGGED =
        {
            "38x33.3/33.3",
            "30x33.3/33.3 1x33.6/66.7 1x36.6/374.2 1x33.6/66.7 3x33.3/33.3 1x33.6/66.7 7x33.3/33.3 1x33.6/66.7 11x33.3/33.3 "
                + "1x33.6/66.7 4x33.3/33.3 1x33.8/100.0 12x33.3/33.3",
            "30x33.3/33.3 1x35.2/239.4 1x33.9/84.1 4x33.3/33.3 1x33.6/66.7 8x33.3/33.3 1x33.8/66.7 1x33.6/66.7 7x33.3/33.3 "
                + "1x33.6/66.7 6x33.3/33.3 2x33.6/66.7 1x33.3/33.3 1x33.6/66.7 1x33.3/33.3 1x33.6/66.7 3x33.3/33.3 3x33.6/66.7 "
                + "4x33.3/33.3 2x33.6/66.7 1x33.3/33.3 1x33.6/66.7 2x33.3/33.3 1x33.6/66.7 2x33.3/33.3 1x33.6/66.7",
            "7x33.3/33.3 1x33.6/66.7 1x33.3/33.3 1x33.8/100.0 1x35.4/285.7 23x33.3/33.3 1x36.0/325.7 40x33.3/33.3 1x33.6/66.7 "
                + "50x33.3/33.3",
            "6x33.3/33.3 1x33.6/66.7 2x33.3/33.3 2x33.6/66.7 23x33.3/33.3 1x35.7/335.4 72x33.3/33.3 1x33.6/66.7 38x33.3/33.3",
            "7x33.3/33.3 1x33.6/66.7 28x33.3/33.3 1x35.5/281.4 18x33.3/33.3 1x33.6/66.7 13x33.3/33.3 1x34.5/168.3 131x33.3/33.3 "
                + "1x33.8/100.0 9x33.3/33.3",
            "15x33.3/33.3 1x33.9/162.5 6x33.3/33.3 1x36.6/333.5 4x33.3/33.3 1x33.6/66.7 8x33.3/33.3 1x33.6/66.7 40x33.3/33.3 "
                + "1x33.8/100.0 34x33.3/33.3",
        };
        /// What the CPU or the GPU was busy, ms a frame: the log tells it where AUTO measured, MEDIUM 12.2 and 12.3, LOW 8.5 twice.
        const double BUSY_MEDIUM = 12.3, BUSY_LOW = 8.5;

        /// The frames of a run in ms: a line's long frames (as many as its mean needs) in the middle of its 5 s, the others all
        /// the same.
        static List<double> Frames(string run)
        {
            var frames = new List<double>();
            foreach (string part in run.Split(' '))
            {
                double[] n = part.Split('x', '/').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                double mean = n[1], worst = n[2];
                int count = (int)Math.Round(5000.0 / mean);
                int many = worst > mean + 1.0 ? Math.Max((int)Math.Round((5000.0 - count * AT30) / (worst - AT30)), 1) : 0;
                double other = (5000.0 - many * worst) / (count - many);
                for (int line = 0; line < (int)n[0]; line++)
                    for (int i = 0; i < count; i++)
                        frames.Add(i >= count / 2 && i < count / 2 + many ? worst : other);
            }
            return frames;
        }

        /// 66 minutes of the phone's frames: the 3D resolution never moves; by Godot's rule it goes down and up again
        /// in every run.
        [Test]
        public void ThePhoneTestsFramesPlayedBackKeepTheResolution()
        {
            double minutes = 0.0;
            All(() =>
            {
                for (int run = 0; run < LOGGED.Length; run++)
                {
                    List<double> frames = Frames(LOGGED[run]);
                    minutes += frames.Sum() / 60000.0;
                    PerfGovernor g = NewGovernor();
                    foreach (double busy in new[] { BUSY_MEDIUM, BUSY_LOW, 0.0 })
                    {
                        int i = 0;
                        g.ResetLevel(1.0);
                        List<string> steps = Play(g, frames.Sum() / 1000.0 - 0.01, (t, s) => (frames[Math.Min(i++, frames.Count - 1)], 6.0, busy));
                        if (busy > 0.0)
                            Check(steps.Count == 0, "run " + run + ", busy " + busy + ": " + string.Join(", ", steps));
                        else
                            Check(steps.Count(x => x.EndsWith("0.95")) >= 3, "run " + run + " by Godot's rule: " + string.Join(", ", steps));
                    }
                }
            });
            Assert.That(minutes, Is.InRange(65.0, 67.0), "38 + 74 + 87 + 126 + 146 + 211 + 112 lines of 5 s");
        }

        /// AUTO measured MEDIUM twice in those runs (busy 12.2 and 12.3 ms) and went down to LOW both times; now MEDIUM stays,
        /// with one measurement.
        [Test]
        public void ThePhoneTestsMeasurementsPlayedBackKeepMedium()
        {
            foreach (double busy in new[] { 12.2, 12.3 })
            {
                GameState game = AutoGraphicsTests.NewGame();
                var auto = new AutoGraphics(game, () => { }, () => 1);
                PerfGovernor g = NewGovernor();
                g.Auto = auto;
                auto.StartAutoGraphics();
                g.ResetLevel(1.0);
                // the lines around the measurement: 33.8 ms with one frame of 100 (AUTO's first frames), then 33.3
                List<double> frames = Frames("1x33.8/100.0 2x33.3/33.3");
                for (int i = 0; auto.AutoGraphicsPending && i < frames.Count; i++)
                    g.ProbeFrame(frames[i] / 1000.0, 6.0, busy);
                Assert.That(auto.AutoGraphicsPending, Is.False, "one measurement is enough");
                Assert.That(GV.Int(game.Settings["graphics"]), Is.EqualTo(1), "busy " + busy + " ms: MEDIUM stays");
            }
        }
    }
}
