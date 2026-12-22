// Pcg32 against Godot 4.7.2: every section of Goldens/Core/rng.json (made by Godot itself with
// Goldens/Core/make_core.gd): RandomNumberGenerator's numbers for 9 seeds and every call kind, bit for bit with
// the generator's state after each call, set state, the global functions (seed, randi, randf, randf_range,
// randi_range, randfn), rand_from_seed, Array.shuffle / pick_random, ints past int32, and rand_weighted's edges
// and errors. Plus randomize()'s formula, which Godot reads from the clock (checked here with a set clock).
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class Pcg32Tests
    {
        RecordingLog log;
        static Dictionary<string, object> golden;

        [SetUp]
        public void SetUp()
        {
            log = new RecordingLog();
            Services.Reset();
            Services.Register<ILog>(log);
        }

        [TearDown]
        public void TearDown() => Services.Reset();

        static List<object> Section(string name)
        {
            if (golden == null) golden = Goldens.Load("rng.json");
            return (List<object>)golden[name];
        }

        static readonly string[] Sections =
        {
            "sequences", "mixed", "set_state", "crafted_states", "global", "rand_from_seed", "shuffle", "pick_random",
            "randi_range_wide", "rand_weighted_edge",
        };

        // A uint64 written as its int64 text.
        static ulong U64(object node) => unchecked((ulong)Goldens.I64(node));

        static string Show(ulong x) => unchecked((long)x).ToString(CultureInfo.InvariantCulture);

        static double[] Weights(object node)
        {
            var list = (List<object>)node;
            var w = new double[list.Count];
            for (int i = 0; i < w.Length; i++) w[i] = Goldens.Bits(list[i]);
            return w;
        }

        // A golden value: a float's bits, or an int (randi, randi_range, rand_weighted).
        static object Expected(object node) => node is string ? (object)Goldens.Bits(node) : (long)node;

        static string Args(List<object> args)
        {
            var parts = new List<string>();
            foreach (object a in args)
            {
                if (a is string) parts.Add(Goldens.Show(Goldens.Bits(a)));
                else if (a is List<object> w) parts.Add(Goldens.Show(new List<object>(Array.ConvertAll(Weights(w), x => (object)x))));
                else parts.Add(Goldens.Show(a));
            }
            return string.Join(", ", parts);
        }

        // One call of a RandomNumberGenerator method (or of a global function, on Pcg32.Global).
        static object Call(Pcg32 rng, string call, List<object> args)
        {
            switch (call)
            {
                case "randi": return (long)rng.Randi();
                case "randf": return rng.Randf();
                case "randf_range": return rng.RandfRange(Goldens.Bits(args[0]), Goldens.Bits(args[1]));
                case "randi_range": return rng.RandiRange((long)args[0], (long)args[1]);
                case "randfn": return rng.Randfn(Goldens.Bits(args[0]), Goldens.Bits(args[1]));
                case "rand_weighted": return rng.RandWeighted(Weights(args[0]));
                default: throw new NotSupportedException("rng.json call " + call);
            }
        }

        [Test]
        public void RngGoldenSectionsAreAllKnown()
        {
            if (golden == null) golden = Goldens.Load("rng.json");
            var known = new HashSet<string>(StringComparer.Ordinal) { "about", "godot", "pin", "maker" };
            known.UnionWith(Sections);
            long rows = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in golden)
            {
                Assert.That(known.Contains(kv.Key), "rng.json has a section this test does not know: " + kv.Key);
                seen.Add(kv.Key);
                if (kv.Value is List<object> list) rows += list.Count;
            }
            foreach (string s in Sections) Assert.That(seen.Contains(s), "rng.json has no section " + s);
            Assert.That(rows, Is.EqualTo(Goldens.IndexCount("rng.json")));
        }

        [Test]
        public void SequencesMatchGodotForEverySeedAndCall()
        {
            var bad = new Mismatches("rng.json sequences");
            int count = 0;
            foreach (Dictionary<string, object> row in Section("sequences"))
            {
                var rng = new Pcg32();
                rng.Seed = U64(row["seed"]);
                string call = (string)row["call"];
                var args = (List<object>)row["args"];
                string label = "seed " + (string)row["seed"] + " " + call + "(" + Args(args) + ")";
                bad.Value(label, "state after seed", U64(row["state_after_seed"]), rng.State);
                var values = (List<object>)row["values"];
                for (int i = 0; i < values.Count; i++)
                {
                    bad.Value(label, "value " + i.ToString(CultureInfo.InvariantCulture), Expected(values[i]), Call(rng, call, args));
                    count++;
                }
                bad.Value(label, "state after", U64(row["state_after"]), rng.State);
                bad.Value(label, "seed after", U64(row["seed_after"]), rng.Seed);
            }
            bad.Log("sequences", "log", new List<string>(), log.TakeProblems());
            bad.AssertNone(count);
        }

        [Test]
        public void MixedCallsMatchGodotStateByState()
        {
            var bad = new Mismatches("rng.json mixed");
            int count = 0;
            foreach (Dictionary<string, object> row in Section("mixed"))
            {
                var rng = new Pcg32 { Seed = U64(row["seed"]) };
                int step = 0;
                foreach (List<object> c in (List<object>)row["calls"])
                {
                    string call = (string)c[0];
                    var args = (List<object>)c[1];
                    string label = "seed " + (string)row["seed"] + " step " + step.ToString(CultureInfo.InvariantCulture) + " " + call + "(" + Args(args) + ")";
                    bad.Value(label, "value", Expected(c[2]), Call(rng, call, args));
                    bad.Value(label, "state after", U64(c[3]), rng.State);
                    step++;
                    count++;
                }
            }
            bad.AssertNone(count);
        }

        [Test]
        public void SettingTheStateMatchesGodot()
        {
            var bad = new Mismatches("rng.json set_state");
            int count = 0;
            foreach (Dictionary<string, object> row in Section("set_state"))
            {
                var rng = new Pcg32 { Seed = U64(row["seed"]) };
                rng.State = U64(row["state"]);
                string label = "state " + (string)row["state"];
                bad.Value(label, "state back", U64(row["state_back"]), rng.State);
                var values = (List<object>)row["values"];
                for (int i = 0; i < values.Count; i++)
                {
                    object got = i < 5 ? (object)(long)rng.Randi() : rng.Randf();
                    bad.Value(label, "value " + i.ToString(CultureInfo.InvariantCulture), Expected(values[i]), got);
                }
                bad.Value(label, "state after", U64(row["state_after"]), rng.State);
                bad.Value(label, "seed after", U64(row["seed_after"]), rng.Seed);
                count++;
            }
            bad.AssertNone(count);
        }

        // States whose next draw is 0 or 0xFFFFFFFF: randf of a first draw of 0 (0, one draw), randi_range's
        // rejected draws (0 is below 2^32 % 10) and its whole-int32 range (a plain draw), randfn's log(0) guard.
        [Test]
        public void RareBranchesMatchGodot()
        {
            var bad = new Mismatches("rng.json crafted_states");
            int count = 0;
            foreach (List<object> row in Section("crafted_states"))
            {
                var rng = new Pcg32 { Seed = 12345, State = U64(row[0]) };
                string call = (string)row[1];
                var args = (List<object>)row[2];
                string label = "state " + (string)row[0] + " " + call + "(" + Args(args) + ")";
                bad.Value(label, "value", Expected(row[3]), Call(rng, call, args));
                bad.Value(label, "state after", U64(row[4]), rng.State);
                count++;
            }
            bad.AssertNone(count);
        }

        // The double draws' 64-bit significands are rounded to a double once, to nearest (ties to even): a .NET
        // or Mono runtime that converts ulong -> double through a signed conversion plus 2^64 rounds twice and
        // gets some of these wrong.
        [Test]
        public void SignificandsRoundToADoubleOnce()
        {
            ulong two63 = 1UL << 63;
            // just past halfway between 2^63 and 2^63 + 2^11: up
            Assert.That(Pcg32.U64ToDouble(two63 + 1024 + 1), Is.EqualTo(9223372036854777856.0));
            // exactly halfway: to the even one, 2^63
            Assert.That(Pcg32.U64ToDouble(two63 + 1024), Is.EqualTo(9223372036854775808.0));
            // just below halfway: down
            Assert.That(Pcg32.U64ToDouble(two63 + 1023), Is.EqualTo(9223372036854775808.0));
            // halfway above an odd significand: up to the even one
            Assert.That(Pcg32.U64ToDouble(two63 + 2048 + 1024), Is.EqualTo(9223372036854779904.0));
            Assert.That(Pcg32.U64ToDouble(ulong.MaxValue), Is.EqualTo(18446744073709551616.0));
            Assert.That(Pcg32.U64ToDouble(0x8000000000000001UL), Is.EqualTo(9223372036854775808.0));
            Assert.That(Pcg32.U64ToDouble(12345UL), Is.EqualTo(12345.0));
            Assert.That(Pcg32.U64ToDouble(0UL), Is.EqualTo(0.0));
        }

        /// A value of a global function. randfn's is a double out of the C library's cos and log, whose last digit is that
        /// library's own (LibraryDigits); every other one asks no library and is exact everywhere.
        internal static void CheckGlobal(Mismatches bad, string label, string field, string call, object golden, object got, LibraryDigits library)
        {
            if (call == "randfn" && golden is double g && got is double x)
                bad.FromLibrary(label, field, g, x, library.CosDiffers || library.LogDiffers);
            else
                bad.Value(label, field, golden, got);
        }

        [Test]
        public void GlobalFunctionsMatchGodot()
        {
            var bad = new Mismatches("rng.json global");
            int count = 0;
            foreach (Dictionary<string, object> row in Section("global"))
            {
                Pcg32.Global.Seed = U64(row["seed"]);
                string call = (string)row["call"];
                var args = (List<object>)row["args"];
                string label = "seed(" + (string)row["seed"] + ") " + call + "(" + Args(args) + ")";
                var values = (List<object>)row["values"];
                for (int i = 0; i < values.Count; i++)
                {
                    CheckGlobal(bad, label, "value " + i.ToString(CultureInfo.InvariantCulture), call, Expected(values[i]),
                        Call(Pcg32.Global, call, args), LibraryDigits.Here);
                    count++;
                }
                bad.Value(label, "next randi", (long)row["next_randi"], (long)Pcg32.Global.Randi());
            }
            bad.AssertNone(count);
        }

        // The global randf() is (float)randi() / (float)0xFFFFFFFF: a randi() from 4294967168 up rounds to 2^32 and
        // gives 1.0. This state's next randi() is 0xFFFFFFFF (PCG's output: bits 27..58 of state ^ (state >> 18),
        // rotated by the top 5 bits, here 0).
        [Test]
        public void GlobalRandfCanReachOne()
        {
            const ulong allOnesNext = 0x07FFFE0000000000UL;
            var probe = new Pcg32(0) { State = allOnesNext };
            Assert.That(probe.Randi(), Is.EqualTo(0xFFFFFFFFu));
            Pcg32.Global.State = allOnesNext;
            Assert.That(Pcg32.Global.Randf(), Is.EqualTo(1.0));
        }

        [Test]
        public void RandFromSeedMatchesGodot()
        {
            var bad = new Mismatches("rng.json rand_from_seed");
            int count = 0;
            foreach (List<object> row in Section("rand_from_seed"))
            {
                ulong seed = U64(row[0]);
                bad.Value("rand_from_seed(" + Show(seed) + ")", "value", Goldens.I64(row[1]), (long)Pcg32.RandFromSeed(seed));
                // Godot 4 hands the seed back unchanged as the "next seed".
                bad.Value("rand_from_seed(" + Show(seed) + ")", "next seed", U64(row[2]), seed);
                count++;
            }
            bad.AssertNone(count);
        }

        [Test]
        public void ShuffleAndPickRandomMatchGodot()
        {
            var bad = new Mismatches("rng.json shuffle / pick_random");
            int count = 0;
            foreach (Dictionary<string, object> row in Section("shuffle"))
            {
                Pcg32.Global.Seed = U64(row["seed"]);
                var items = new List<object>((List<object>)row["items"]);
                string label = "seed(" + (string)row["seed"] + ") " + Goldens.Show(items) + ".shuffle()";
                Pcg32.Global.Shuffle(items);
                bad.Value(label, "result", row["result"], items);
                bad.Value(label, "next randi", (long)row["next_randi"], (long)Pcg32.Global.Randi());
                count++;
            }
            foreach (Dictionary<string, object> row in Section("pick_random"))
            {
                Pcg32.Global.Seed = U64(row["seed"]);
                var items = (List<object>)row["items"];
                string label = "seed(" + (string)row["seed"] + ") " + Goldens.Show(items) + ".pick_random()";
                var picks = new List<object>();
                for (int i = 0; i < ((List<object>)row["picks"]).Count; i++) picks.Add(Pcg32.Global.PickRandom(items));
                bad.Value(label, "picks", row["picks"], picks);
                var expectedLog = row.TryGetValue("log", out object l) ? Goldens.Log(l) : new List<string>();
                bad.Log(label, "log", expectedLog, log.TakeProblems());
                bad.Value(label, "next randi", (long)row["next_randi"], (long)Pcg32.Global.Randi());
                count++;
            }
            bad.AssertNone(count);
        }

        [Test]
        public void IntsPastInt32AreCutToTheirLow32BitsAsInGodot()
        {
            var bad = new Mismatches("rng.json randi_range_wide");
            int count = 0;
            foreach (Dictionary<string, object> row in Section("randi_range_wide"))
            {
                long from = Goldens.I64(row["from"]), to = Goldens.I64(row["to"]);
                string label = "randi_range(" + (string)row["from"] + ", " + (string)row["to"] + ")";
                var rng = new Pcg32 { Seed = 0 };
                var got = new List<object>();
                foreach (object unused in (List<object>)row["values"]) got.Add(rng.RandiRange(from, to));
                bad.Value(label, "values", row["values"], got);
                bad.Value(label, "state after", U64(row["state_after"]), rng.State);
                Pcg32.Global.Seed = 0;
                got = new List<object>();
                foreach (object unused in (List<object>)row["global_values"]) got.Add(Pcg32.Global.RandiRange(from, to));
                bad.Value(label, "global values", row["global_values"], got);
                count++;
            }
            bad.AssertNone(count);
        }

        [Test]
        public void RandWeightedEdgesAndErrorsMatchGodot()
        {
            var bad = new Mismatches("rng.json rand_weighted_edge");
            int count = 0;
            foreach (Dictionary<string, object> row in Section("rand_weighted_edge"))
            {
                double[] w = Weights(row["weights"]);
                string label = "rand_weighted(" + Goldens.Show(new List<object>(Array.ConvertAll(w, x => (object)x))) + ")";
                var rng = new Pcg32 { Seed = 42 };
                log.Clear();
                var got = new List<object>();
                foreach (object unused in (List<object>)row["values"]) got.Add(rng.RandWeighted(w));
                bad.Value(label, "values", row["values"], got);
                bad.Log(label, "log", Goldens.Log(row["log"]), log.TakeProblems());
                bad.Value(label, "state after", U64(row["state_after"]), rng.State);
                count++;
            }
            // A null array is Godot's empty one.
            var r = new Pcg32 { Seed = 42 };
            Assert.That(r.RandWeighted(null), Is.EqualTo(-1L));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Weights array is empty." }));
            bad.AssertNone(count);
        }

        // Seeding replaces the whole state: what came before (randomize, other calls) leaves no trace, and the
        // seeding constructor equals new() then .Seed = s.
        [Test]
        public void SeedingForgetsEverythingBefore()
        {
            var a = new Pcg32();
            a.Randi();
            a.Randomize();
            a.Seed = 12345;
            var b = new Pcg32(12345);
            Assert.That(a.State, Is.EqualTo(b.State));
            Assert.That(b.Seed, Is.EqualTo(12345UL));
            for (int i = 0; i < 20; i++) Assert.That(a.Randi(), Is.EqualTo(b.Randi()));
        }

        sealed class SetClock : IClock
        {
            public long TicksMs => TicksUs / 1000;
            public long TicksUs { get; set; }
            public double UnixTime { get; set; }
            public long UnixMs => (long)(UnixTime * 1000.0);
        }

        // RandomPCG::randomize(): seed((uint64(unix time) + ticks in microseconds) * state + PCG's default
        // increment). Godot printed, with the state set first: state 1 -> unix + usec + 1442695040888963407,
        // state 0 -> 1442695040888963407 (Goldens/Core: the probe in this step's report).
        [Test]
        public void RandomizeUsesGodotsClockFormula()
        {
            var clock = new SetClock { UnixTime = 1796509598.75, TicksUs = 366850 };
            Services.Register<IClock>(clock);
            var rng = new Pcg32 { State = 1 };
            rng.Randomize();
            Assert.That(rng.Seed, Is.EqualTo(1796509598UL + 366850UL + 1442695040888963407UL));
            rng.State = 0;
            rng.Randomize();
            Assert.That(rng.Seed, Is.EqualTo(1442695040888963407UL));
            rng.State = 3;
            rng.Randomize();
            Assert.That(rng.Seed, Is.EqualTo(unchecked((1796509598UL + 366850UL) * 3UL + 1442695040888963407UL)));
            // new() is RandomNumberGenerator.new(): randomized from the state of Godot's default seed.
            var fresh = new Pcg32();
            var expected = new Pcg32(12047754176567800795UL);
            Assert.That(fresh.Seed, Is.EqualTo(unchecked((1796509598UL + 366850UL) * expected.State + 1442695040888963407UL)));
            // Without a clock service the system clock is read: a new generator still gets a seed of its own.
            Services.Reset();
            var a = new Pcg32();
            Assert.That(a.Seed, Is.Not.EqualTo(new Pcg32(12047754176567800795UL).Seed));
        }
    }
}
