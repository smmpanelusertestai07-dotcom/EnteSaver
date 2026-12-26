// The speed test of a test build (App/SpeedTest), its rules without an engine: the steps and where the view looks in them,
// how a step's pictures are counted, which part of the phone is slow, which level suits it, and the texts of the page and
// of the log.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class SpeedTestRulesTests
    {
        const double NONE = double.NaN;

        // ------------------------------------------------------------------ the steps

        [Test]
        public void TheFourLevelsComeFirstThenOneThingAfterAnotherIsTakenFromHigh()
        {
            Assert.That(SpeedTestRules.STEPS.Select(s => s.Name), Is.EqualTo(new[]
            {
                "LOW", "MEDIUM", "HIGH", "EXTREME", "HUD OFF", "SUN SHADOW OFF", "GLOW OFF", "EDGE SMOOTHING OFF", "EXTRA LAMPS OFF",
                "3D SIZE HALF", "FIGHTERS HIDDEN", "MEDIUM, RUN AND FIRE",
            }));
            Assert.That(SpeedTestRules.STEPS.Select(s => s.Level), Is.EqualTo(new[] { 0, 1, 2, 3, 2, 2, 2, 2, 2, 2, 2, 1 }));
            Assert.That(SpeedTestRules.STEPS.Take(4).Select(s => s.Off), Is.All.EqualTo(SpeedOff.Nothing));
            Assert.That(SpeedTestRules.STEPS.Skip(4).Take(7).Select(s => s.Off), Is.EqualTo(new[]
            {
                SpeedOff.Hud, SpeedOff.SunShadow, SpeedOff.Glow, SpeedOff.EdgeSmoothing, SpeedOff.ExtraLamps, SpeedOff.HalfSize,
                SpeedOff.Fighters,
            }));
            Assert.That(SpeedTestRules.STEPS[SpeedTestRules.LOW].Name, Is.EqualTo("LOW"));
            Assert.That(SpeedTestRules.STEPS[SpeedTestRules.HIGH].Name, Is.EqualTo("HIGH"));
            Assert.That(SpeedTestRules.STEPS[SpeedTestRules.EXTREME].Name, Is.EqualTo("EXTREME"));
            Assert.That(SpeedTestRules.STEPS[SpeedTestRules.NO_HUD].Off, Is.EqualTo(SpeedOff.Hud));
            Assert.That(SpeedTestRules.STEPS[SpeedTestRules.HALF_SIZE].Off, Is.EqualTo(SpeedOff.HalfSize));
        }

        [Test]
        public void InTheLastStepHeRunsAndDoesWhatAFightHas()
        {
            Assert.That(SpeedTestRules.STEPS.Select(s => s.Run).ToList().IndexOf(true), Is.EqualTo(SpeedTestRules.RUN));
            Assert.That(SpeedTestRules.STEPS.Count(s => s.Run), Is.EqualTo(1));
            SpeedStep run = SpeedTestRules.STEPS[SpeedTestRules.RUN];
            Assert.That((run.Level, run.Off, run.Seconds), Is.EqualTo((1, SpeedOff.Nothing, 12.0)));
            Assert.That(SpeedTestRules.STEPS[0].Seconds, Is.EqualTo(SpeedTestRules.MEASURE_S));
            Assert.That(SpeedTestRules.ACTS.Select(a => a.Act), Is.EqualTo(new[]
            {
                SpeedAct.Fire, SpeedAct.Stop, SpeedAct.Reload, SpeedAct.SideGun, SpeedAct.Gun, SpeedAct.TakeGrenade, SpeedAct.Throw, SpeedAct.Wall,
            }), "one magazine, its reload, the other gun and back, a grenade, a wall");
            for (int i = 1; i < SpeedTestRules.ACTS.Count; i++)
                Assert.That(SpeedTestRules.ACTS[i].At, Is.GreaterThan(SpeedTestRules.ACTS[i - 1].At));
            Assert.That(SpeedTestRules.ACTS[SpeedTestRules.ACTS.Count - 1].At, Is.LessThan(SpeedTestRules.RUN_S - 1.0), "the wall stands a while");
        }

        [Test]
        public void HeTurnsToHisWayAtHisPaceAndTheShortWayRound()
        {
            Assert.That(SpeedTestRules.Turn(0.01, 0.1), Is.EqualTo(0.01).Within(1e-9), "he is nearly there");
            Assert.That(SpeedTestRules.Turn(2.0, 0.1), Is.EqualTo(0.1 * SpeedTestRules.RUN_TURN).Within(1e-9));
            Assert.That(SpeedTestRules.Turn(2.0 - GMath.TAU, 0.1), Is.EqualTo(0.1 * SpeedTestRules.RUN_TURN).Within(1e-9), "not the long way round");
            Assert.That(SpeedTestRules.Turn(-2.0, 0.1), Is.EqualTo(-0.1 * SpeedTestRules.RUN_TURN).Within(1e-9));
        }

        [TestCase(0.5, 80.0, true, "RUN AND FIRE: GOOD")]
        [TestCase(0.6, 80.0, false, "RUN AND FIRE: 0.6 PICTURES MISSING A SECOND, THE SLOWEST 80 MS")]
        [TestCase(0.0, 81.0, false, "RUN AND FIRE: 0.0 PICTURES MISSING A SECOND, THE SLOWEST 81 MS")]
        public void AtMostHalfAPictureASecondIsMissingAndNoneIsLongerThan80(double missed, double worst, bool good, string words)
        {
            var row = new SpeedRow { Missed = missed, WorstMs = worst };
            Assert.That(SpeedTestRules.RunsWell(row), Is.EqualTo(good));
            Assert.That(SpeedTestReport.RunLine(row), Is.EqualTo(words));
        }

        [Test]
        public void APictureIsMissingWhereOneCameLaterThanABeatAndAHalf()
        {
            var m = new SpeedMeter();
            m.Begin(0);
            for (int i = 0; i < 100; i++)
                m.Picture(1.0 / 60.0);
            m.Picture(1.49 / 60.0);
            m.Picture(1.51 / 60.0);
            m.Picture(2.0 / 60.0);
            Assert.That(m.Row("", 0).Missed, Is.EqualTo(2.0 / (105.0 / 60.0)).Within(1e-9));
            m.Begin(0, 30.0);
            m.Picture(1.0 / 30.0);
            m.Picture(1.4 / 30.0);
            Assert.That(m.Row("", 0).Missed, Is.Zero, "under a cap of 30 the beat is 30's");
        }

        [Test]
        public void TheRunDoesNotChangeWhatTheOtherStepsSayOfThePhone()
        {
            SpeedRow[] rows = Rows(Row(0, 34, 9, 28, 8), Row(1, 33, 9, 29, 11), Row(2, 32, 9, 30, 15), Row(3, 31, 9, 31, 19));
            var memory = new SpeedMemory { TotalMb = 3700, FreeMb = 100, AppMb = 400 };
            (SlowPart, int, string) before = (SpeedTestRules.Slow(rows, 60, memory), SpeedTestRules.BestLevel(rows, 60), SpeedTestReport.HelpsLine(rows, 60));
            rows[SpeedTestRules.RUN].Long = 300;
            rows[SpeedTestRules.RUN].Garbage = 300;
            rows[SpeedTestRules.RUN].Fps = 200;
            rows[SpeedTestRules.RUN].Main = rows[SpeedTestRules.RUN].Gpu = 0.1;
            Assert.That((SpeedTestRules.Slow(rows, 60, memory), SpeedTestRules.BestLevel(rows, 60), SpeedTestReport.HelpsLine(rows, 60)), Is.EqualTo(before));
        }

        [Test]
        public void ItTakesAboutAMinute()
        {
            Assert.That(SpeedTestRules.Whole(), Is.EqualTo(11 * (SpeedTestRules.SETTLE_S + SpeedTestRules.MEASURE_S) + SpeedTestRules.SETTLE_S + SpeedTestRules.RUN_S));
            Assert.That(SpeedTestRules.Whole(), Is.InRange(55.0, 75.0), "the hall takes about a minute");
        }

        [Test]
        public void TheViewLooksInEachDirectionOnceWhileItSettlesAndOnceWhileItIsMeasured()
        {
            var seen = new List<int>();
            double all = SpeedTestRules.SETTLE_S + SpeedTestRules.MEASURE_S;
            for (int i = 0; i < 5500; i++)
            {
                int k = SpeedTestRules.View(i * all / 5500.0);
                if (seen.Count == 0 || seen[seen.Count - 1] != k)
                    seen.Add(k);
            }
            Assert.That(seen, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 0, 1, 2, 3, 4, 5, 6, 7 }));
            Assert.That(SpeedTestRules.View(SpeedTestRules.SETTLE_S), Is.Zero, "the measured part begins with the first");
            Assert.That(SpeedTestRules.View(all + 1.0), Is.EqualTo(7), "a late picture still looks somewhere");
            Assert.That(SpeedTestRules.View(-0.1), Is.Zero);
            Assert.That(SpeedTestRules.Yaw(2), Is.EqualTo(Math.PI / 2.0).Within(1e-12), "an eighth of a turn each");
        }

        // ------------------------------------------------------------------ a step's pictures

        [Test]
        public void AStepsRowIsTheMeanTheSlowestAndTheMiddleOfTheParts()
        {
            var m = new SpeedMeter();
            m.Begin(7);
            for (int i = 0; i < 97; i++)
                m.Picture(0.02);
            m.Picture(0.05);                 // just not longer than 50 ms
            m.Picture(0.051);
            m.Picture(0.134);
            m.Parts(10.0, 5.0, 21.0, 3.0);
            m.Parts(90.0, 6.0, 20.0);        // one that hung: the middle value does not move
            m.Parts(11.0, 7.0, 22.0, 4.0);
            SpeedRow r = m.Row("HIGH", 9);
            Assert.That(r.Name, Is.EqualTo("HIGH"));
            Assert.That(r.Fps, Is.EqualTo(100.0 / (97 * 0.02 + 0.235)).Within(1e-9));
            Assert.That(r.Ms, Is.EqualTo(1000.0 / r.Fps).Within(1e-9));
            Assert.That(r.WorstMs, Is.EqualTo(134.0).Within(1e-9));
            Assert.That(r.Long, Is.EqualTo(2));
            Assert.That((r.Main, r.Draw, r.Gpu), Is.EqualTo((11.0, 6.0, 21.0)));
            Assert.That(r.Wait, Is.EqualTo(3.0), "of 3, 0 and 4: a picture that did not wait counts");
            Assert.That(r.Garbage, Is.EqualTo(2));

            m.Begin(9);                      // the next step starts afresh
            m.Picture(0.01);
            r = m.Row("LOW", 9);
            Assert.That((r.Fps, r.WorstMs, r.Long, r.Garbage), Is.EqualTo((100.0, 10.0, 0, 0)));
            Assert.That(double.IsNaN(r.Main) && double.IsNaN(r.Draw) && double.IsNaN(r.Gpu) && double.IsNaN(r.Wait), Is.True, "nothing told: not known");
        }

        [Test]
        public void WhatThePhoneDoesNotTellIsNotCounted()
        {
            var m = new SpeedMeter();
            m.Begin(0);
            m.Picture(double.NaN);
            m.Picture(0.0);
            m.Picture(-1.0);
            Assert.That(m.Frames, Is.Zero);
            Assert.That(m.Row("x", 0).Fps, Is.Zero, "no picture: no rate, and no division by 0");
            m.Parts(8.0, 0.0, 0.0);
            m.Parts(8.0, double.NaN, -1.0);
            m.Parts(10.0, 3.0, 0.0);
            SpeedRow r = m.Row("x", 0);
            Assert.That(r.Main, Is.EqualTo(8.0));
            Assert.That(r.Draw, Is.EqualTo(3.0));
            Assert.That(r.Gpu, Is.NaN);
        }

        [Test]
        public void TheMiddleOfAnEvenNumberIsBetweenTheTwo()
        {
            Assert.That(SpeedMeter.Median(new[] { 4.0, 1.0, 3.0, 2.0 }, 4), Is.EqualTo(2.5));
            Assert.That(SpeedMeter.Median(new[] { 9.0, 1.0, 5.0, 0.0 }, 3), Is.EqualTo(5.0), "only the first three");
            Assert.That(SpeedMeter.Median(new double[2], 0), Is.NaN);
        }

        [Test]
        public void MorePicturesThanItKeepsAreStillCounted()
        {
            var m = new SpeedMeter();
            m.Begin(0);
            for (int i = 0; i < SpeedMeter.MOST + 500; i++)
            {
                m.Picture(0.002);
                m.Parts(1.0, 1.0, 1.0);
            }
            Assert.That(m.Frames, Is.EqualTo(SpeedMeter.MOST + 500));
            Assert.That(m.Row("x", 0).Gpu, Is.EqualTo(1.0));
        }

        [Test]
        public void APictureAllocatesNothing()
        {
            var m = new SpeedMeter();
            Allocations.AssertNone("a step of 300 pictures", () =>
            {
                m.Begin(0);
                for (int i = 0; i < 300; i++)
                {
                    m.Picture(0.016);
                    m.Parts(5.0, 4.0, 9.0);
                }
            });
        }

        // ------------------------------------------------------------------ which part is slow

        static SpeedRow Row(int i, double fps, double main, double draw, double gpu, int longs = 0, int garbage = 0) => new SpeedRow
        {
            Name = SpeedTestRules.STEPS[i].Name, Fps = fps, Ms = 1000.0 / fps, WorstMs = 1000.0 / fps, Main = main, Draw = draw,
            Gpu = gpu, Long = longs, Garbage = garbage,
        };

        /// <summary>A phone's eleven rows: LOW, MEDIUM, HIGH and EXTREME, then every step like HIGH but those `but` names.</summary>
        static SpeedRow[] Rows(SpeedRow low, SpeedRow medium, SpeedRow high, SpeedRow extreme, params (int i, SpeedRow row)[] but)
        {
            var rows = new SpeedRow[SpeedTestRules.STEPS.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = i == 0 ? low : i == 1 ? medium : i == 3 ? extreme : high;
                rows[i].Name = SpeedTestRules.STEPS[i].Name;
            }
            foreach ((int i, SpeedRow row) in but)
                rows[i] = row;
            return rows;
        }

        static readonly SpeedMemory ROOMY = new SpeedMemory { TotalMb = 3700, FreeMb = 900, AppMb = 420 };

        [Test]
        public void AChipThatWorksLongerThanTheProcessorIsTheSlowPart()
        {
            SpeedRow[] rows = Rows(Row(0, 50, 9, 6, 19), Row(1, 38, 9, 7, 26), Row(2, 25, 10, 8, 39), Row(3, 18, 10, 8, 55),
                (SpeedTestRules.HALF_SIZE, Row(9, 45, 10, 8, 21)));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.GraphicsChip));
            Assert.That(SpeedTestRules.Most(rows, 60), Is.EqualTo(SpeedTestRules.HALF_SIZE));
            Assert.That(SpeedTestRules.Saved(rows, SpeedTestRules.HALF_SIZE, 60), Is.EqualTo(18.0).Within(1e-9));
        }

        [Test]
        public void AProcessorPartThatWorksLongerThanTheChipIsTheSlowPart()
        {
            SpeedRow[] rows = Rows(Row(0, 34, 28, 9, 8), Row(1, 33, 29, 10, 11), Row(2, 32, 30, 12, 15), Row(3, 31, 31, 12, 19));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor), "the game's thread");
            rows = Rows(Row(0, 34, 9, 28, 8), Row(1, 33, 9, 29, 11), Row(2, 32, 9, 30, 15), Row(3, 31, 9, 31, 19));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor), "its drawing thread");
        }

        /// <summary>On some phones the drawing thread waits for the chip inside its own work and looks as busy as the chip is.</summary>
        [Test]
        public void WhatHalfTheSizeDoesCountsMoreThanTheTimes()
        {
            SpeedRow[] rows = Rows(Row(0, 50, 9, 20, 19), Row(1, 38, 9, 27, 26), Row(2, 25, 10, 41, 39), Row(3, 18, 10, 56, 55),
                (SpeedTestRules.HALF_SIZE, Row(9, 45, 10, 22, 21)));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.GraphicsChip));
            rows[SpeedTestRules.HALF_SIZE] = Row(9, 26, 10, 38, 21);
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor), "half the size and hardly faster: the drawing thread itself");
        }

        [Test]
        public void WhereTheChipIsNotToldTheStepsTell()
        {
            // Half the size makes the pictures come faster: the chip.
            SpeedRow[] rows = Rows(Row(0, 40, 8, 6, NONE), Row(1, 33, 8, 6, NONE), Row(2, 25, 8, 6, NONE), Row(3, 20, 8, 6, NONE),
                (SpeedTestRules.HALF_SIZE, Row(9, 38, 8, 6, NONE)));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.GraphicsChip));
            // It does not, and the processor's part fills the picture.
            rows = Rows(Row(0, 27, 33, 9, NONE), Row(1, 26, 34, 9, NONE), Row(2, 25, 35, 9, NONE), Row(3, 25, 35, 9, NONE));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor));
            // Nothing is told at all: a phone that is as slow on LOW is slow in its processor, one that is fast there in its chip.
            rows = Rows(Row(0, 26, NONE, NONE, NONE), Row(1, 26, NONE, NONE, NONE), Row(2, 25, NONE, NONE, NONE), Row(3, 25, NONE, NONE, NONE));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor));
            rows = Rows(Row(0, 45, NONE, NONE, NONE), Row(1, 35, NONE, NONE, NONE), Row(2, 25, NONE, NONE, NONE), Row(3, 20, NONE, NONE, NONE));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.GraphicsChip));
        }

        [Test]
        public void TheHudIsTheSlowPartWhenAQuarterOfTheWorkGoesWithIt()
        {
            SpeedRow[] rows = Rows(Row(0, 34, 27, 9, 9), Row(1, 33, 28, 9, 12), Row(2, 32, 29, 10, 15), Row(3, 31, 30, 10, 18),
                (SpeedTestRules.NO_HUD, Row(4, 47, 18, 8, 13)));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Hud));
            rows[SpeedTestRules.NO_HUD] = Row(4, 36, 24, 8, 13);
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor), "a sixth of it: not the HUD alone");
            rows[SpeedTestRules.NO_HUD] = Row(4, 47, 18, 8, 13);
            rows[10] = Row(10, 60, 12, 6, 11);
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor), "the fighters cost more than the HUD");
        }

        /// <summary>HIGH, HUD OFF and 3D SIZE HALF as (processor, graphics chip) in ms on a phone that shows them at `fps`, the
        /// other steps like HIGH.</summary>
        static SpeedRow[] Steps(double fps, (double main, double gpu) high, (double main, double gpu) noHud, (double main, double gpu) half,
            double halfFps) =>
            Rows(Row(0, fps, high.main, 5, high.gpu), Row(1, fps, high.main, 5, high.gpu), Row(2, fps, high.main, 5, high.gpu),
                Row(3, fps, high.main, 5, high.gpu), (SpeedTestRules.NO_HUD, Row(4, fps, noHud.main, 5, noHud.gpu)),
                (SpeedTestRules.HALF_SIZE, Row(9, halfFps, half.main, 5, half.gpu)));

        /// <summary>What a step saves is what it takes from the part of the phone it helps, also where another part works as
        /// long: the longest one before against the longest one after hid most of what the buttons cost the processor.</summary>
        [Test]
        public void WhatAStepSavesIsReadFromThePartItHelps()
        {
            SpeedRow[] rows = Steps(30, (19.5, 17.8), (5.8, 16.3), (19.1, 8.2), 30);
            Assert.That(SpeedTestRules.Saved(rows, SpeedTestRules.NO_HUD, 30), Is.EqualTo(13.7).Within(1e-9));
            Assert.That(SpeedTestRules.Saved(rows, SpeedTestRules.HALF_SIZE, 30), Is.EqualTo(9.6).Within(1e-9));
            Assert.That(SpeedTestRules.Most(rows, 30), Is.EqualTo(SpeedTestRules.NO_HUD));
            Assert.That(SpeedTestReport.HelpsLine(rows, 30), Is.EqualTo("HELPS MOST: HUD OFF -13.7 ms, 3D SIZE HALF -9.6 ms"));
            Assert.That(SpeedTestRules.Slow(rows, 30, ROOMY), Is.EqualTo(SlowPart.Nothing), "its screen's rate held");
            rows[SpeedTestRules.NO_HUD] = Row(4, 30, 21, 6, 19);
            Assert.That(SpeedTestRules.Saved(rows, SpeedTestRules.NO_HUD, 30), Is.Zero, "a step that takes longer saves nothing");
            rows[SpeedTestRules.NO_HUD] = Row(4, 30, NONE, 3.5, NONE);
            Assert.That(SpeedTestRules.Saved(rows, SpeedTestRules.NO_HUD, 30), Is.EqualTo(1.5), "a part that is not told saves nothing");
        }

        /// <summary>The HUD is drawn by the processor's main part. It is the slow part where a quarter of that part goes with it
        /// and nothing else of the phone works longer; on a phone whose chip works longer the chip is, however much the HUD
        /// takes.</summary>
        [Test]
        public void TheHudIsTheSlowPartOnlyWhereTheProcessorsMainPartIs()
        {
            Assert.That(SpeedTestRules.Slow(Steps(20, (41, 38), (14, 36), (41, 16), 20), 60, ROOMY), Is.EqualTo(SlowPart.Hud));
            Assert.That(SpeedTestRules.Slow(Steps(20, (30, 40), (8, 38), (30, 20), 27), 60, ROOMY), Is.EqualTo(SlowPart.GraphicsChip));
            Assert.That(SpeedTestRules.Slow(Steps(20, (19.5, 40), (5.8, 38.5), (19.5, 16), 40), 60, ROOMY), Is.EqualTo(SlowPart.GraphicsChip));
        }

        /// <summary>A phone that tells no part of its work: the pictures' time, as it was.</summary>
        [Test]
        public void WhereNoPartIsToldThePicturesTimeTells()
        {
            SpeedRow Told(int i, double fps) => Row(i, fps, NONE, NONE, NONE);
            SpeedRow[] rows = Rows(Told(0, 28), Told(1, 26), Told(2, 25), Told(3, 24), (SpeedTestRules.NO_HUD, Told(4, 40)),
                (SpeedTestRules.HALF_SIZE, Told(9, 27)));
            Assert.That(SpeedTestRules.Saved(rows, SpeedTestRules.NO_HUD, 60), Is.EqualTo(15.0).Within(1e-9), "40 ms and 25");
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Hud));
            rows[SpeedTestRules.NO_HUD] = Told(4, 31);
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor), "under a quarter of it");
            Assert.That(SpeedTestRules.Saved(rows, SpeedTestRules.NO_HUD, 25), Is.EqualTo(40.0 - 1000.0 / 31.0).Within(1e-9),
                "also at the screen's rate, where nothing else is told");
        }

        [Test]
        public void AShortMemoryIsTheSlowPartOnlyWherePicturesHang()
        {
            var tight = new SpeedMemory { TotalMb = 3700, FreeMb = 210, AppMb = 640 };
            SpeedRow[] good = Rows(Row(0, 59, 9, 6, 9), Row(1, 58, 9, 6, 11), Row(2, 57, 9, 6, 14), Row(3, 50, 9, 6, 19));
            Assert.That(SpeedTestRules.Slow(good, 60, tight), Is.EqualTo(SlowPart.Nothing), "no picture hangs");
            var hanging = good.Select(r => { r.Long = 2; return r; }).ToArray();
            Assert.That(SpeedTestRules.Slow(hanging, 60, tight), Is.EqualTo(SlowPart.Memory));
            Assert.That(SpeedTestRules.Slow(hanging, 60, ROOMY), Is.EqualTo(SlowPart.Processor), "memory enough: something else holds it up");
            var garbage = hanging.Select(r => { r.Garbage = 1; return r; }).ToArray();
            Assert.That(SpeedTestRules.Slow(garbage, 60, ROOMY), Is.EqualTo(SlowPart.Memory), "garbage collected in every step");
            // Where every picture is long, that is the rate, not a hang.
            var slow = Rows(Row(0, 19, 9, 6, 50, 76), Row(1, 18, 9, 6, 55, 72), Row(2, 15, 9, 6, 66, 60), Row(3, 12, 9, 6, 80, 48));
            Assert.That(SpeedTestRules.Hangs(slow), Is.Zero);
            Assert.That(SpeedTestRules.Slow(slow, 60, tight), Is.EqualTo(SlowPart.GraphicsChip));
        }

        [Test]
        public void TheMemoryIsShortByThePhonesWordByWhatIsFreeOrByWhatTheGameTakes()
        {
            Assert.That(SpeedTestRules.Short(ROOMY), Is.False);
            Assert.That(SpeedTestRules.Short(new SpeedMemory { TotalMb = 3700, FreeMb = 900, AppMb = 420, Low = true }), Is.True);
            Assert.That(SpeedTestRules.Short(new SpeedMemory { TotalMb = 3700, FreeMb = 290, AppMb = 420 }), Is.True, "under a twelfth free");
            Assert.That(SpeedTestRules.Short(new SpeedMemory { TotalMb = 3700, FreeMb = 900, AppMb = 760 }), Is.True, "over a fifth for the game");
            Assert.That(SpeedTestRules.Short(new SpeedMemory { TotalMb = -1, FreeMb = -1, AppMb = -1 }), Is.False, "nothing told");
        }

        [Test]
        public void NothingIsSlowOnAPhoneThatHoldsItsScreensRate()
        {
            SpeedRow[] rows = Rows(Row(0, 60, 6, 4, 5), Row(1, 60, 6, 4, 7), Row(2, 59, 6, 4, 9), Row(3, 58, 6, 4, 12));
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Nothing));
            rows = Rows(Row(0, 30, 6, 4, NONE), Row(1, 30, 6, 4, NONE), Row(2, 29, 6, 4, NONE), Row(3, 28, 6, 4, NONE));
            Assert.That(SpeedTestRules.Slow(rows, 30, ROOMY), Is.EqualTo(SlowPart.Nothing), "a screen of 30 a second");
            Assert.That(SpeedTestRules.Slow(rows, 60, ROOMY), Is.EqualTo(SlowPart.Processor), "the same on one of 60, where LOW is no faster");
        }

        // ------------------------------------------------------------------ the level

        [Test]
        public void TheBestLevelIsTheHighestSmoothOne()
        {
            int Best(double limit, params double[] fps) =>
                SpeedTestRules.BestLevel(fps.Select((f, i) => Row(i, f, 5, 5, 5)).ToArray(), limit);

            Assert.That(Best(60, 60, 60, 60, 60), Is.EqualTo(3));
            Assert.That(Best(60, 60, 59, 57, 41), Is.EqualTo(2));
            Assert.That(Best(60, 60, 55, 45, 30), Is.EqualTo(1), "MEDIUM is smooth, HIGH could only be played with");
            Assert.That(Best(60, 58, 45, 38, 30), Is.Zero, "LOW is smooth");
            Assert.That(Best(60, 52, 48, 41, 40), Is.EqualTo(2), "none is smooth: the highest up to HIGH that can be played with");
            Assert.That(Best(60, 50, 42, 31, 22), Is.EqualTo(1));
            Assert.That(Best(60, 30, 24, 18, 12), Is.Zero, "none can: the lightest");
            Assert.That(Best(30, 30, 30, 29, 28), Is.EqualTo(3), "a screen of 30 a second holds every level");
            Assert.That(Best(0, 60, 60, 60, 50), Is.EqualTo(2), "no limit told: 60");
        }

        // ------------------------------------------------------------------ the texts

        [Test]
        public void ARowReadsAsTheTablesCellsAndAsALineOfTheLog()
        {
            var r = new SpeedRow
            {
                Name = "HIGH", Fps = 31.24, Ms = 32.01, WorstMs = 88.4, Long = 2, Main = 14.06, Draw = 9.2, Gpu = double.NaN, Wait = 12.0, Garbage = 1,
                Missed = 0.52,
            };
            Assert.That(SpeedTestReport.Cells(r), Is.EqualTo(new[] { "HIGH", "31.2", "32.0", "88", "2", "0.5", "14.1", "9.2", "-", "1" }));
            Assert.That(SpeedTestReport.COLUMNS, Has.Count.EqualTo(SpeedTestReport.Cells(r).Length));
            Assert.That(SpeedTestReport.Line(r, 3, 11),
                Is.EqualTo("SPEEDTEST 3/11 HIGH: fps 31.2 ms 32.0 slowest 88 over50 2 cpu 14.1 wait 12.0 draw 9.2 gpu - garbage 1 missed 0.5"));
        }

        [Test]
        public void TheWordsOfTheVerdict()
        {
            Assert.That(new[] { SlowPart.GraphicsChip, SlowPart.Processor, SlowPart.Hud, SlowPart.Memory, SlowPart.Nothing }
                .Select(SpeedTestReport.SlowLine), Is.EqualTo(new[]
            {
                "SLOW PART: GRAPHICS CHIP", "SLOW PART: PROCESSOR", "SLOW PART: HUD", "SLOW PART: MEMORY", "SLOW PART: NOTHING",
            }));
            Assert.That(SpeedTestReport.BestLine(1), Is.EqualTo("BEST LEVEL FOR THIS PHONE: MEDIUM"));
        }

        [Test]
        public void WhatHelpsMostIsNamedWithWhatItSaves()
        {
            SpeedRow[] rows = Rows(Row(0, 50, 9, 6, 19), Row(1, 38, 9, 7, 26), Row(2, 25, 10, 8, 39), Row(3, 18, 10, 8, 55),
                (SpeedTestRules.HALF_SIZE, Row(9, 45, 10, 8, 21)), (5, Row(5, 27, 10, 8, 35)), (6, Row(6, 26, 10, 8, 37)),
                (7, Row(7, 26, 10, 8, 38.8)));
            Assert.That(SpeedTestReport.HelpsLine(rows, 60),
                Is.EqualTo("HELPS MOST: 3D SIZE HALF -18.0 ms, SUN SHADOW OFF -4.0 ms, GLOW OFF -2.0 ms"));
            Assert.That(SpeedTestReport.HelpsLine(Rows(Row(0, 60, 6, 4, 5), Row(1, 60, 6, 4, 7), Row(2, 59, 6, 4, 9), Row(3, 58, 6, 4, 12)), 60),
                Is.EqualTo(""), "nothing saves half a ms");
        }

        static SpeedPhone Phone() => new SpeedPhone
        {
            Model = "MAKER P 1", Android = "13", Chip = "CH 100", Cores = 8, GraphicsChip = "GP 5", Interface = "Vulkan", MemoryMb = 3700,
            FreeMb = 911.4, AppMb = 402.6, EngineMb = 230, DriverMb = double.NaN, Width = 1600, Height = 720, Hz = 90.003, LimitFps = 60,
            HeatBefore = 0, HeatAfter = 1, Build = "1.14.1-unity.4 (1004)",
        };

        [Test]
        public void ThePhonesFactsAreShortLinesAndSayWhatIsNotTold()
        {
            Assert.That(SpeedTestReport.Facts(Phone()).Select(f => f.name + ": " + f.value), Is.EqualTo(new[]
            {
                "PHONE: MAKER P 1", "ANDROID: 13", "CHIP: CH 100, 8 cores", "GRAPHICS: GP 5, Vulkan", "MEMORY: 3700 MB, free 911 MB",
                "THIS APP: 403 MB, engine 230 MB, driver -", "SCREEN: 1600 x 720, 90 Hz, limit 60 FPS", "HEAT: cool, after the test warm",
                "BUILD: 1.14.1-unity.4 (1004)",
            }));
            Assert.That(SpeedTestReport.Facts(new SpeedPhone { MemoryLow = true }).Select(f => f.name + ": " + f.value), Is.EqualTo(new[]
            {
                "PHONE: -", "ANDROID: -", "CHIP: -", "GRAPHICS: -", "MEMORY: -, free - (SHORT)", "THIS APP: -, engine -, driver -",
                "SCREEN: 0 x 0, -", "HEAT: -", "BUILD: -",
            }));
        }

        [Test]
        public void TheLogGetsTheSameWithOneWordInFrontOfEachLine()
        {
            SpeedRow[] rows = Rows(Row(0, 50, 9, 6, 19), Row(1, 38, 9, 7, 26), Row(2, 25, 10, 8, 39), Row(3, 18, 10, 8, 55),
                (SpeedTestRules.HALF_SIZE, Row(9, 45, 10, 8, 21)));
            List<string> lines = SpeedTestReport.Lines(Phone(), rows);
            Assert.That(lines, Has.Count.EqualTo(9 + 12 + 4));
            Assert.That(lines, Is.All.StartsWith("SPEEDTEST "));
            Assert.That(lines[0], Is.EqualTo("SPEEDTEST PHONE: MAKER P 1"));
            Assert.That(lines[9], Does.StartWith("SPEEDTEST 1/12 LOW: fps 50.0 "));
            Assert.That(lines[19], Does.StartWith("SPEEDTEST 11/12 FIGHTERS HIDDEN: fps 25.0 "));
            Assert.That(lines[20], Does.StartWith("SPEEDTEST 12/12 MEDIUM, RUN AND FIRE: fps "));
            Assert.That(lines.Skip(21), Is.EqualTo(new[]
            {
                "SPEEDTEST SLOW PART: GRAPHICS CHIP", "SPEEDTEST BEST LEVEL FOR THIS PHONE: LOW", "SPEEDTEST HELPS MOST: 3D SIZE HALF -18.0 ms",
                "SPEEDTEST RUN AND FIRE: GOOD",
            }));
        }

        [Test]
        public void TheBigMapHasItsOwnRowsAndItsOwnMeasure()
        {
            Assert.That(SpeedTestRules.BayWhole(4), Is.EqualTo(148.5), "three levels, four places each");
            Assert.That(SpeedTestRules.Whole() + SpeedTestRules.BayWhole(4), Is.InRange(190.0, 240.0), "with the ways in the button says 4 MINUTES");
            var good = new SpeedRow { Name = SpeedTestRules.BAY_LEVELS[0], Fps = 59.8, Ms = 16.7, WorstMs = 41, Main = 11.2, Draw = 5, Gpu = 7.4, Garbage = 1 };
            SpeedRow dark = good, main = good, chip = good, hangs = good;
            dark.Main = dark.Gpu = double.NaN;               // (a phone that does not tell its parts)
            main.Main = 12.1;
            chip.Gpu = 8.1;
            hangs.WorstMs = 51;
            Assert.That(SpeedTestRules.BayWell(good) && SpeedTestRules.BayWell(dark), Is.True);
            Assert.That(SpeedTestRules.BayWell(main) || SpeedTestRules.BayWell(chip) || SpeedTestRules.BayWell(hangs), Is.False);
            SpeedRow[] rows = Rows(Row(0, 50, 9, 6, 19), Row(1, 38, 9, 7, 26), Row(2, 25, 10, 8, 39), Row(3, 18, 10, 8, 55));
            hangs.Name = SpeedTestRules.BAY_LEVELS[1];
            List<string> lines = SpeedTestReport.Lines(Phone(), rows, new[] { good, hangs }), without = SpeedTestReport.Lines(Phone(), rows);
            Assert.That(lines.Take(without.Count), Is.EqualTo(without), "the hall's lines are as they were");
            Assert.That(lines.Skip(without.Count), Is.EqualTo(new[]
            {
                "SPEEDTEST BIG MAP LOW: GOOD, main 11.2 ms, graphics chip 7.4 ms, slowest picture 41 ms, 59.8 a second, garbage 1",
                "SPEEDTEST BIG MAP MEDIUM: TOO SLOW, main 11.2 ms, graphics chip 7.4 ms, slowest picture 51 ms, 59.8 a second, garbage 1",
            }));
        }

        [Test]
        public void TheNumbersReadTheSameInEveryLanguage()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");      // a decimal comma
                Assert.That(SpeedTestReport.One(31.24), Is.EqualTo("31.2"));
                Assert.That(SpeedTestReport.Whole(1234.6), Is.EqualTo("1235"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }
    }
}
