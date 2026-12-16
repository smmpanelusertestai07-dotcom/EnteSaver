// The qa lane (STEP 4): FlowSoakRules', PerfBodiesRules' and BenchLobbyRules' unit tests (tests/flow_soak.gd pin 6882252,
// tests/perf_bodies.gd f706aaf, tests/bench_lobby.gd d979e41): their options, their limits and checks, and their lines
// byte for byte. Engine-free: dotnet runs them (Dotnet/WolfArena.Tour.Tests, also under de-DE), Unity too. The runs
// themselves: FlowSoakTests, PerfBodiesTests, BenchLobbyTests (PlayMode).
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public class FlowSoakRulesTests
    {
        static Func<string, string> Env(params (string key, string value)[] vars)
        {
            var map = vars.ToDictionary(v => v.key, v => v.value);
            return key => map.TryGetValue(key, out string v) ? v : "";
        }

        // ------------------------------------------------------------------ the flow soak

        [Test]
        public void TheSoakPlaysSixRoundsUnlessToldOtherwise()
        {
            Assert.That(FlowSoakRules.Rounds(Env()), Is.EqualTo(6));
            Assert.That(FlowSoakRules.Rounds(Env(("LW_ROUNDS", "4"))), Is.EqualTo(4), "run_checks.sh's soak");
            Assert.That(FlowSoakRules.Rounds(Env(("LW_ROUNDS", "0"))), Is.EqualTo(1), "at least one");
            Assert.That(FlowSoakRules.Rounds(Env(("LW_ROUNDS", "many"))), Is.EqualTo(1), "int(\"many\") is 0");
            Assert.That(FlowSoakRules.Rounds(k => null), Is.EqualTo(6));
        }

        [Test]
        public void EachRoundEndsItsOwnWay()
        {
            Assert.That(Enumerable.Range(0, 7).Select(i => FlowSoakRules.KindOf(i)), Is.EqualTo(new[]
                { "bot killed", "player killed", "time-out", "bot killed", "player killed", "time-out", "bot killed" }));
        }

        [Test]
        public void TheSoaksLinesAreGodots()
        {
            Assert.That(FlowSoakRules.RoundLine(1, 1234, 56789, 4321, 0, 123456789),
                Is.EqualTo("round 1 (player killed): nodes=1234 objects=56789 resources=4321 orphans=0 static_mem=117.7 MB"));
            Assert.That(FlowSoakRules.FailLine(FlowSoakRules.NeverFightWhat(3)), Is.EqualTo("FAIL round 3: never reached FIGHT"));
            Assert.That(FlowSoakRules.NoResultsWhat(0), Is.EqualTo("round 0: results never shown"));
            Assert.That(FlowSoakRules.SankWhat(2, -0.4567), Is.EqualTo("round 2: the dead fighter sank to y=-0.46"));
            Assert.That(FlowSoakRules.OrphansWhat(4, 3), Is.EqualTo("round 4: 3 orphan nodes"));
            Assert.That(FlowSoakRules.MeasuredAgainLine(2.5, 1000, 50000, 4000, 52428800),
                Is.EqualTo("measured again 2.5 s later: nodes=1000 objects=50000 resources=4000 static_mem=50.0 MB"));
            Assert.That(FlowSoakRules.DoneLine(0), Is.EqualTo("FLOW SOAK DONE bad=0"));
        }

        [Test]
        public void GrowthOverTheLimitsFails()
        {
            const long mib = 1048576;
            Assert.That(FlowSoakRules.Over(100 * mib + 24 * mib, 1400, 100 * mib, 1000), Is.False, "at the limits: no");
            Assert.That(FlowSoakRules.Over(100 * mib + 24 * mib + 1, 1000, 100 * mib, 1000), Is.True);
            Assert.That(FlowSoakRules.Over(100 * mib, 1401, 100 * mib, 1000), Is.True);
            Assert.That(FlowSoakRules.Growth(500, 505, 1000, 1400, 100 * mib, 124 * mib), Is.Empty);
            Assert.That(FlowSoakRules.Growth(500, 506, 1000, 1401, 100 * mib, 124 * mib + mib / 2), Is.EqualTo(new[]
            {
                "node count grew from 500 to 506 across rounds",
                "object count grew from 1000 to 1401 across rounds",
                "static memory grew 24.5 MB across rounds",
            }));
        }

        // ------------------------------------------------------------------ the bodies' frame costs

        [Test]
        public void TheSetsAreWornFirstAsAskedThenInTheirOrder()
        {
            Assert.That(PerfBodiesRules.Order(""), Is.EqualTo(new[] { "today", "new", "rookie", "mixed", "game" }));
            Assert.That(PerfBodiesRules.Order("rookie"), Is.EqualTo(new[] { "rookie", "today", "new", "mixed", "game" }));
            Assert.That(PerfBodiesRules.Order("game"), Is.EqualTo(new[] { "game", "today", "new", "rookie", "mixed" }));
            Assert.That(PerfBodiesRules.Order("bogus"), Is.EqualTo(new[] { "today", "new", "rookie", "mixed", "game" }));
            Assert.That(PerfBodiesRules.Order(null), Is.EqualTo(new[] { "today", "new", "rookie", "mixed", "game" }));
            Assert.That(PerfBodiesRules.Set("new"), Is.EqualTo(new[] { "wolf", "blaze", "phantom", "strike", "blaze", "phantom", "strike", "blaze" }));
            Assert.That(PerfBodiesRules.Set("game"), Is.Empty);
            Assert.That(PerfBodiesRules.Sets().Keys, Is.EquivalentTo(PerfBodiesRules.SET_NAMES));
            List<string> copy = PerfBodiesRules.Set("today");
            copy[0] = "x";
            Assert.That(PerfBodiesRules.Set("today")[0], Is.EqualTo("wolf"), "a copy");
        }

        [Test]
        public void TheMatchStartsOnLowOrMedium()
        {
            Assert.That(PerfBodiesRules.Level(Env()), Is.EqualTo(1));
            Assert.That(PerfBodiesRules.Level(Env(("LW_PERF_LEVEL", "0"))), Is.EqualTo(0));
            Assert.That(PerfBodiesRules.Level(Env(("LW_PERF_LEVEL", "2"))), Is.EqualTo(1), "no higher than MEDIUM");
            Assert.That(PerfBodiesRules.Level(Env(("LW_PERF_LEVEL", "-1"))), Is.EqualTo(0));
        }

        [Test]
        public void TheGamesSetIsThePlayerInRookieAndTheBotsInTheirPicks()
        {
            Assert.That(PerfBodiesRules.GameSet(new[] { "neon", "desert", "shadow" }), Is.EqualTo(new[]
                { "default", "desert", "shadow", "neon", "desert", "shadow", "neon", "desert" }));
        }

        [Test]
        public void TheEightStandInTwoRowsInFrontOfThePlayer()
        {
            var at = new GVec3(1f, 0.5f, 5.2f);
            Assert.That(PerfBodiesRules.Spot(at, 0), Is.EqualTo(at + new GVec3(-2.4f, 0f, -4.5f)));
            Assert.That(PerfBodiesRules.Spot(at, 3), Is.EqualTo(at + new GVec3((float)(-2.4 + 3 * 1.6), 0f, -4.5f)));
            Assert.That(PerfBodiesRules.Spot(at, 4), Is.EqualTo(at + new GVec3((float)(-2.4 + 0.8), 0f, -7.5f)));
            Assert.That(PerfBodiesRules.Spot(at, 6), Is.EqualTo(at + new GVec3((float)(-2.4 + 2 * 1.6 + 0.8), 0f, -7.5f)));
        }

        [Test]
        public void EveryFighterWearsItsOutfitWithABodyWhenItHasOne()
        {
            var outfits = new[] { "wolf", "blaze", "default" };
            var asked = new List<string>();
            string keyOf(string b)
            {
                asked.Add(b);
                return b == "default" ? "" : b;
            }
            Assert.That(PerfBodiesRules.AllWorn(outfits, i => i < 2, outfits, true, keyOf), Is.True);
            Assert.That(asked, Is.EqualTo(outfits));
            asked.Clear();
            Assert.That(PerfBodiesRules.AllWorn(outfits, i => false, outfits, false, keyOf), Is.True, "bodies off: none");
            Assert.That(asked, Is.Empty, "key_of is asked only with bodies on");
            Assert.That(PerfBodiesRules.AllWorn(outfits, i => i == 0, outfits, true, keyOf), Is.False, "blaze without its body");
            Assert.That(PerfBodiesRules.AllWorn(new[] { "wolf", "neon", "default" }, i => i < 2, outfits, true, keyOf), Is.False);
        }

        [Test]
        public void AFramesCostIsTheLargestOfItsFrames()
        {
            var c = new PerfBodiesRules.Cost();
            c.Take(120, 50000, 30);
            c.Take(110, 52000, 31);
            c.Take(125, 49000, 29);
            Assert.That(new[] { c.DrawCalls, c.Primitives, c.Objects }, Is.EqualTo(new[] { 125L, 52000L, 31L }));
            Assert.That(PerfBodiesRules.MeasureLine("squad8 new LOW", c, 3.5 * 1048576),
                Is.EqualTo("PERF squad8 new LOW draw_calls=125 primitives=52000 objects=31 texture_mem=3.5 MiB"));
            var today = new PerfBodiesRules.Cost { DrawCalls = 125, Primitives = 52000 };
            Assert.That(PerfBodiesRules.BudgetOk(today, c), Is.True, "no more than today's");
            Assert.That(PerfBodiesRules.BudgetOk(new PerfBodiesRules.Cost { DrawCalls = 125, Primitives = 51999 }, c), Is.False);
            Assert.That(PerfBodiesRules.CheckLine(false, PerfBodiesRules.BudgetWhat(1, today, c)), Is.EqualTo(
                "FAIL  SQUAD on MEDIUM: the new outfits cost no more than today's (draw calls 125 vs 125, primitives 52000 vs 52000)"));
            var empty = new PerfBodiesRules.Cost { DrawCalls = 100, Primitives = 40000 };
            Assert.That(PerfBodiesRules.AloneLine("wolf|today", 0, c, empty),
                Is.EqualTo("PERF character wolf|today LOW: draw_calls=25 primitives=12000 (its frame minus the empty one)"));
        }

        [Test]
        public void TheBodiesLinesAreGodots()
        {
            Assert.That(PerfBodiesRules.CheckLine(true, PerfBodiesRules.SquadWhat(8)), Is.EqualTo("ok    a SQUAD training match: 8 fighters (8)"));
            Assert.That(PerfBodiesRules.NoBodyWhat(0, new List<object> { "default", "neon" }),
                Is.EqualTo("a SQUAD started on LOW: no bot in a body ([\"default\", \"neon\"])"));
            Assert.That(PerfBodiesRules.WornLine("new", new List<object> { PerfBodiesRules.WornEntry("wolf", true), PerfBodiesRules.WornEntry("neon", false) }),
                Is.EqualTo("PERF set new worn [\"wolf*\", \"neon\"] (* = a body)"));
            Assert.That(PerfBodiesRules.WornWhat("mixed"), Is.EqualTo("set mixed: every fighter wears its outfit"));
            Assert.That(PerfBodiesRules.CostKey("today", 1), Is.EqualTo("today 1"));
            Assert.That(PerfBodiesRules.SquadTag("today", 2), Is.EqualTo("squad8 today HIGH"));
            Assert.That(PerfBodiesRules.NoneTag(0), Is.EqualTo("none LOW"));
            Assert.That(PerfBodiesRules.AloneTag("blaze", 1), Is.EqualTo("alone blaze MEDIUM"));
            Assert.That(PerfBodiesRules.ShotName("rookie", 1), Is.EqualTo("perf_squad8_rookie_medium"));
            Assert.That(PerfBodiesRules.TextureLine("rookie", 41.24, 300.0 * 1048576),
                Is.EqualTo("PERF texture memory with only set rookie ever worn: 41.2 MiB (video memory 300.0 MiB)"));
            Assert.That(PerfBodiesRules.TextureOk(41.5, "41"), Is.True, "the monitor's noise");
            Assert.That(PerfBodiesRules.TextureOk(41.6, "41"), Is.False);
            Assert.That(PerfBodiesRules.TextureWhat("game", 0, 41.6, "41"),
                Is.EqualTo("set game, the match started on LOW: texture memory 41.6 MiB, no more than 41.0 (+0.5)"));
            Assert.That(PerfBodiesRules.AloneBodies("wolf|today"), Is.False);
            Assert.That(PerfBodiesRules.AloneBodies("wolf"), Is.True);
            Assert.That(PerfBodiesRules.AloneOutfit("wolf|today"), Is.EqualTo("wolf"));
            Assert.That(PerfBodiesRules.AloneOutfit("strike"), Is.EqualTo("strike"));
            Assert.That(PerfBodiesRules.DoneLine(2), Is.EqualTo("PERF done: 2 failed"));
        }

        // ------------------------------------------------------------------ the lobby's bench

        [Test]
        public void TheBenchsOptionsDefaultAsGodotsDo()
        {
            BenchLobbyRules.Options o = BenchLobbyRules.Read(Env());
            Assert.That(o.Bundle, Is.EqualTo("wolf"));
            Assert.That(o.Graphics, Is.EqualTo(0));
            Assert.That(o.Warm, Is.EqualTo(3.0));
            Assert.That(o.Frames, Is.EqualTo(400));
            o = BenchLobbyRules.Read(Env(("LW_BENCH_BUNDLE", "neon"), ("LW_BENCH_GRAPHICS", "2"), ("LW_BENCH_WARM", "0.5"),
                ("LW_BENCH_FRAMES", "60")));
            Assert.That(new object[] { o.Bundle, o.Graphics, o.Warm, o.Frames }, Is.EqualTo(new object[] { "neon", 2L, 0.5, 60L }));
        }

        [Test]
        public void TheBenchsLineHasTheMedianThe90thAndTheMean()
        {
            BenchLobbyRules.Options o = BenchLobbyRules.Read(Env(("LW_BENCH_FRAMES", "5")));
            var times = new List<float> { 16.7f, 33.4f, 16.6f, 17.0f, 50.1f };
            Assert.That(BenchLobbyRules.Line(o, times, 21.5, 120, 45000, 33), Is.EqualTo(
                "BENCH lobby graphics=0 bundle=wolf frames=5 median_ms=17.00 p90_ms=50.10 mean_ms=26.76 cpu_ms=4.30 draw_calls=120 " +
                "primitives=45000 objects=33"));
            Assert.That(times[0], Is.EqualTo(16.7f), "the times are kept in their order");
            Assert.That(BenchLobbyRules.FrameMs(1016667, 1000000), Is.EqualTo(16.667f), "microseconds to float32 milliseconds");
            Assert.Throws<ArgumentOutOfRangeException>(() => BenchLobbyRules.Line(BenchLobbyRules.Read(Env(("LW_BENCH_FRAMES", "0"))),
                new List<float>(), 0.0, 0, 0, 0), "no frame: no median (Godot errors there too)");
        }
    }
}
