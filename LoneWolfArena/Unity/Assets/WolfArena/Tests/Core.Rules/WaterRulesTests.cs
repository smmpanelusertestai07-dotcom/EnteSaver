// The flood lane: WolfArena.Core.Rules.WaterRules against Goldens/Match/water_rules.json, which the match server's own
// rule wrote (server/match/test/water_vectors.mjs, src/core/water.js): the plans, the level at every step and its
// neighbours and all through a round, what it does to feet at many heights, and the harm, whole numbers and bits. Then
// what the phone asks alone: the clock's tick, the call to the dry place, and that a fight's frame allocates nothing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class WaterRulesTests
    {
        const int SHED = 2;

        static Dictionary<string, object> golden;

        static Dictionary<string, object> Golden()
        {
            if (golden != null)
                return golden;
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory, AppContext.BaseDirectory })
            {
                for (DirectoryInfo dir = string.IsNullOrEmpty(start) ? null : new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    string file = Path.Combine(dir.FullName, "Goldens", "Match", "water_rules.json");
                    if (File.Exists(file))
                        return golden = (Dictionary<string, object>)RulesJson.Parse(File.ReadAllText(file, new UTF8Encoding(false, true)));
                }
            }
            throw new FileNotFoundException("Goldens/Match/water_rules.json is not above the working folder or the test folder");
        }

        static List<object> List(object node) => (List<object>)node;
        static long N(object node) => (long)node;
        static double Bits(object node) => BitConverter.Int64BitsToDouble(long.Parse((string)node, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

        static IEnumerable<(WaterPlan plan, Dictionary<string, object> of)> Plans()
        {
            foreach (object node in List(Golden()["plans"]))
            {
                var of = (Dictionary<string, object>)node;
                var plan = (Dictionary<string, object>)of["plan"];
                yield return (WaterRules.Of((int)N(plan["map"]), N(plan["stage2"])), of);
            }
        }

        /// One double, bit for bit.
        static void Same(double got, object bits, string what) =>
            Assert.That(BitConverter.DoubleToInt64Bits(got), Is.EqualTo(BitConverter.DoubleToInt64Bits(Bits(bits))),
                what + ": " + got.ToString("R", CultureInfo.InvariantCulture) + ", the server's " + Bits(bits).ToString("R", CultureInfo.InvariantCulture));

        [Test]
        public void ThePlansAreTheServers()
        {
            int n = 0;
            foreach ((WaterPlan plan, Dictionary<string, object> of) in Plans())
            {
                var want = (Dictionary<string, object>)of["plan"];
                List<object> ticks = List(want["ticks"]), um = List(want["um"]), dps = List(want["dps"]), safe = List(want["safe"]);
                Assert.That(plan.Steps, Is.EqualTo(ticks.Count));
                for (int i = 0; i < plan.Steps; i++)
                {
                    Assert.That(plan.TickOf(i), Is.EqualTo(N(ticks[i])), "step " + i);
                    Assert.That(plan.LevelOf(i), Is.EqualTo(N(um[i]) / 1e6), "step " + i);
                }
                Assert.That(plan.Full, Is.EqualTo(N(want["full"])));
                Assert.That(plan.Hurts, Is.EqualTo(N(want["hurts"])));
                Same(plan.Top, want["top"], "top");
                Same(plan.Wet, want["wet"], "wet");
                Same(plan.Loud, want["loud"], "loud");
                Same(plan.Hurt, want["hurt"], "hurt");
                Same(plan.Dry, want["dry"], "dry");
                Same(plan.SafeX, safe[0], "safe x");
                Same(plan.SafeZ, safe[1], "safe z");
                Same(plan.SafeR, safe[2], "safe r");
                Assert.That(new[] { WaterRules.Dps(plan, 1), WaterRules.Dps(plan, 600), WaterRules.Dps(plan, 1200) },
                    Is.EqualTo(dps.ConvertAll(d => (double)N(d))));
                n++;
            }
            Assert.That(n, Is.EqualTo(2), "the duel's clock and four against four");
        }

        [Test]
        public void TheLevelAndTheNextStepAreTheServersAtEveryTick()
        {
            foreach ((WaterPlan plan, Dictionary<string, object> of) in Plans())
            {
                List<object> rows = List(of["levels"]);
                Assert.That(rows.Count, Is.GreaterThan(200));
                foreach (object node in rows)
                {
                    List<object> row = List(node);
                    long tick = N(row[0]);
                    Assert.That(WaterRules.Level(plan, tick), Is.EqualTo(N(row[1]) / 1e6), "tick " + tick);
                    Assert.That(WaterRules.Next(plan, tick), Is.EqualTo(N(row[2])), "tick " + tick);
                    Assert.That(WaterRules.Wait(plan, tick), Is.EqualTo(N(row[3])), "tick " + tick);
                }
            }
        }

        [Test]
        public void WhatItDoesAndWhatItCostsIsTheServers()
        {
            foreach ((WaterPlan plan, Dictionary<string, object> of) in Plans())
            {
                var seen = new HashSet<WaterState>();
                foreach (object node in List(of["states"]))
                {
                    List<object> row = List(node);
                    long tick = N(row[0]);
                    double feet = Bits(row[1]);
                    Same(WaterRules.Depth(WaterRules.Level(plan, tick), feet), row[2], "depth at tick " + tick + ", feet " + feet.ToString("R", CultureInfo.InvariantCulture));
                    WaterState state = WaterRules.State(plan, tick, feet);
                    Assert.That((long)state, Is.EqualTo(N(row[3])), "tick " + tick + ", feet " + feet.ToString("R", CultureInfo.InvariantCulture));
                    seen.Add(state);
                    if (tick >= plan.Full)
                        Assert.That(WaterRules.DryAtTheEnd(plan, feet), Is.EqualTo(state != WaterState.Hurt), "feet " + feet.ToString("R", CultureInfo.InvariantCulture));
                }
                Assert.That(seen.Count, Is.EqualTo(4), "the rows know dry, wet, loud and hurt");
                foreach (object node in List(of["harm"]))
                {
                    List<object> row = List(node);
                    Assert.That(WaterRules.Dps(plan, N(row[0])), Is.EqualTo((double)N(row[1])), "tick " + N(row[0]) + " in it");
                    Same(WaterRules.Damage(plan, N(row[0])), row[2], "tick " + N(row[0]) + " in it");
                }
            }
        }

        [Test]
        public void AHallWithoutAPlanHasNoWater()
        {
            Assert.That(WaterRules.Of(1, RoundRules.STAGE2_S), Is.Null, "the first hall: its zone is the circle");
            Assert.That(WaterRules.Of(0, RoundRules.STAGE2_S), Is.Null);
            Assert.That(WaterRules.Of(SHED, RoundRules.STAGE2_S), Is.Not.Null);
            Assert.That(WaterRules.Of(SHED, RoundRules.SQUAD_STAGE2_S), Is.Not.SameAs(WaterRules.Of(SHED, RoundRules.STAGE2_S)));
            Assert.That(WaterRules.Of(SHED, RoundRules.STAGE2_S), Is.SameAs(WaterRules.Of(SHED, RoundRules.STAGE2_S)), "one plan, asked for as often as wanted");
        }

        [Test]
        public void ThePhonesClockGivesTheTick()
        {
            Assert.That(WaterRules.TickAt(0.0), Is.EqualTo(0));
            Assert.That(WaterRules.TickAt(20.0), Is.EqualTo(1200));
            Assert.That(WaterRules.TickAt(20.0 - 1e-9), Is.EqualTo(1200), "a clock that adds up frames is a hair off");
            Assert.That(WaterRules.TickAt(19.99), Is.EqualTo(1199));
            Assert.That(WaterRules.TickAt(-0.5), Is.LessThan(0), "before the fight");
            double elapsed = 0.0;
            for (int i = 1; i <= 6600; i++)
            {
                elapsed += 1.0 / 60.0;
                Assert.That(WaterRules.TickAt(elapsed), Is.EqualTo(i), "tick by tick");
            }
        }

        [Test]
        public void EveryoneIsCalledToTheDryPlaceTenSecondsBeforeItHurts()
        {
            WaterPlan duel = WaterRules.Of(SHED, RoundRules.STAGE2_S), squad = WaterRules.Of(SHED, RoundRules.SQUAD_STAGE2_S);
            Assert.That(WaterRules.Called(duel, WaterRules.TickAt(70.0) - 1), Is.False);
            Assert.That(WaterRules.Called(duel, WaterRules.TickAt(70.0)), Is.True, "1:10 of 1:20");
            Assert.That(WaterRules.Called(squad, WaterRules.TickAt(90.0) - 1), Is.False);
            Assert.That(WaterRules.Called(squad, WaterRules.TickAt(90.0)), Is.True, "1:30 of 1:40");
            Assert.That(WaterRules.Called(duel, WaterRules.TickAt(600.0)), Is.True, "and from then on");
            Assert.That(WaterRules.State(duel, duel.Hurts - 1, 0.0), Is.Not.EqualTo(WaterState.Hurt));
            Assert.That(WaterRules.State(duel, duel.Hurts, 0.0), Is.EqualTo(WaterState.Hurt));
        }

        [Test]
        public void AFramesQuestionsAllocateNothing()
        {
            WaterPlan plan = WaterRules.Of(SHED, RoundRules.STAGE2_S);
            double sum = 0.0;
            Allocations.AssertNone("a round's water, asked at every tick", () =>
            {
                for (long tick = 0; tick < 6600; tick++)
                {
                    WaterPlan w = WaterRules.Of(SHED, RoundRules.STAGE2_S);
                    sum += WaterRules.Level(w, tick) + WaterRules.Next(w, tick) + WaterRules.Wait(w, tick) + WaterRules.Dps(w, tick);
                    if (WaterRules.State(w, tick, 0.2) == WaterState.Hurt && WaterRules.Called(w, tick) && !WaterRules.DryAtTheEnd(w, 0.2))
                        sum += 1.0;
                }
            });
            Assert.That(sum, Is.GreaterThan(0.0));
            Assert.That(plan.Steps, Is.EqualTo(4));
        }
    }
}
