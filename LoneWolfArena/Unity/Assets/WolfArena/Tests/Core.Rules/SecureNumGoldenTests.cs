// Foundation lane: WolfArena.Core.Rules.SecureNum against Goldens/Rules/secure_num.json, which
// Goldens/Rules/make_rules.gd wrote with the Godot game's own scripts/secure_num.gd at 4469e3c (the Godot game's two
// fixes after the pin 19eeff1, db1e007 and 4469e3c, caught up before the pin moves) and Guard autoload
// (autoload/guard.gd, the same file at the pin and at 4469e3c) (Godot 4.7.2), from set mask states and salts: every
// word the number keeps in memory (_enc, _mask, _chk), every value it reads back, the Guard's mask state and flags
// after each step and what Godot reported, for the edges of set_value (the clamp, rounding half away from zero, NaN,
// the infinities, -0.0, ints past 2^53), run_tests.gd _test_guard's checks, the HP and ammo patterns of fighter.gd
// and weapon_state.gd, a memory editor's bit flips and writes on each word, repeated detections, a Guard.tampered
// listener that reads the number again while it is flagged, and (its range section) the words set_value makes at its
// clamp's ends and for NaNs, and one bit of the stored word or its mask changed, every bit from each starting value.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class SecureNumGoldenTests
    {
        const string FILE = "secure_num.json";
        const string GUARD = "res://autoload/guard.gd";

        [Test]
        public void EveryRowOfTheGoldenIsATestCase()
        {
            // A section make_rules.gd adds (a new pin: PLAN 0.1) fails here until a test below checks it.
            Dictionary<string, object> top = RulesGolden.Load(FILE);
            var keys = new List<string>(top.Keys);
            keys.Sort(StringComparer.Ordinal);
            Assert.That(keys, Is.EqualTo(new[] { "about", "godot", "maker", "new", "ops", "pin", "range" }));
            // Its Godot file is caught up past the pin 19eeff1 (make_rules.gd's CAUGHT_UP): the golden names the commit
            // it comes from, and index.json lists the file under caught_up. When the pin moves past 4469e3c, both go
            // back to the pin.
            Assert.That(top["pin"], Is.EqualTo("4469e3c"));
            var caughtUp = new List<string>();
            foreach (object row in (List<object>)RulesGolden.Load("index.json")["caught_up"])
                caughtUp.Add(string.Join(" ", ((List<object>)row).ConvertAll(x => (string)x)));
            Assert.That(caughtUp, Is.EqualTo(new[] { "scripts/secure_num.gd 4469e3c" }));
            Assert.That(RulesGolden.Load("index.json")["pin"], Is.EqualTo("19eeff1"), "the other goldens stay at the pin");
            Assert.That(top["maker"], Is.EqualTo("Goldens/Rules/make_rules.gd"));
            long rows = RulesGolden.Rows(FILE, "new").Count + RulesGolden.Rows(FILE, "ops").Count +
                        RulesGolden.Rows(FILE, "range").Count;
            Assert.That(rows, Is.EqualTo(RulesGolden.IndexCount(FILE)), "index.json's count of " + FILE);
        }

        [Test]
        public void NewEncodesTheNumberWithTheGuardsMaskAndChecksum()
        {
            List<List<object>> rows = RulesGolden.Rows(FILE, "new");
            var bad = new RulesMismatches(FILE + " new");
            var sawNegativeZero = false;
            var sawNegativeNaN = false;
            foreach (List<object> r in rows)
            {
                object v = RulesGolden.Value(r[0]);
                double x = Num(v);
                sawNegativeZero |= x == 0.0 && double.IsNegative(x);
                sawNegativeNaN |= double.IsNaN(x) && double.IsNegative(x);
                var log = new RulesLog();
                var guard = new GodotGuard(log) { MaskState = RulesGolden.I64(r[1]), Salt = RulesGolden.I64(r[2]) };
                string label = "SecureNum.new(" + RulesGolden.Show(v) + ") from mask state " + (string)r[1] + ", salt " +
                               (string)r[2];
                var n = new SecureNum(guard, x);
                bad.Value(label, "_enc", RulesGolden.I64(r[3]), n.Enc);
                bad.Value(label, "_mask", RulesGolden.I64(r[4]), n.Mask);
                bad.Value(label, "_chk", RulesGolden.I64(r[5]), n.Chk);
                bad.Value(label, "value()", RulesGolden.Value(r[6]), n.Value());
                bad.Value(label, "mask state after", RulesGolden.I64(r[7]), guard.MaskState);
                bad.Log(label, RulesGolden.Log(r[8], GUARD), log.Take());
            }
            // make_rules.gd builds these two at run time (GDScript's compiler would fold them into 0.0 and NAN).
            Assert.That(sawNegativeZero && sawNegativeNaN, "the golden holds -0.0 and a negative NaN");
            bad.AssertNone(rows.Count, rows.Count);
        }

        [Test]
        public void OpsReplayGodotStepForStep()
        {
            List<List<object>> rows = RulesGolden.Rows(FILE, "ops");
            var bad = new RulesMismatches(FILE + " ops");
            GodotGuard guard = null;
            RulesLog log = null;
            SecureNum n = null;
            var heard = new List<object>();
            Action<string> listener = _ => heard.Add(n.Value());
            int scenarios = 0;
            foreach (List<object> r in rows)
            {
                string op = (string)r[2];
                var args = (List<object>)r[3];
                string label = "scenario " + Int((long)r[0]) + " step " + Int((long)r[1]) + " " + op + " " +
                               RulesGolden.Show(args);
                object result = null;
                switch (op)
                {
                    case "guard":
                        // Godot sets the one Guard's state and clears its flags (no listener is left connected).
                        log = new RulesLog();
                        guard = new GodotGuard(log) { MaskState = RulesGolden.I64(args[0]), Salt = RulesGolden.I64(args[1]) };
                        n = null;
                        scenarios++;
                        break;
                    case "flag":
                        guard.Flag(RulesGolden.Text(args[0]));
                        break;
                    case "new":
                        n = args.Count == 0 ? new SecureNum(guard) : new SecureNum(guard, Num(RulesGolden.Value(args[0])));
                        break;
                    case "set_value":
                        n.SetValue(Num(RulesGolden.Value(args[0])));
                        break;
                    case "add":
                        // fighter.gd's `hp -= damage`: hp's getter is value(), its setter set_value().
                        n.SetValue(n.Value() + Num(RulesGolden.Value(args[0])));
                        break;
                    case "value":
                        result = n.Value();
                        break;
                    case "xor":
                        Write(n, (string)args[0], Read(n, (string)args[0]) ^ RulesGolden.I64(args[1]));
                        break;
                    case "set":
                        Write(n, (string)args[0], RulesGolden.I64(args[1]));
                        break;
                    case "listen":
                        guard.Tampered += listener;
                        break;
                    case "unlisten":
                        guard.Tampered -= listener;
                        result = new List<object>(heard);
                        heard.Clear();
                        break;
                    default:
                        Assert.Fail(label + ": no such op in the golden's text");
                        break;
                }
                if (r[4] == null)
                {
                    if (result != null)
                        bad.Add(label, "result", "none", RulesGolden.Show(result));
                }
                else if (op == "unlisten")
                {
                    var want = new List<object>();
                    foreach (object e in (List<object>)r[4])
                        want.Add(RulesGolden.Value(e));
                    bad.Value(label, "what the listener read", want, result);
                }
                else
                {
                    bad.Value(label, "result", RulesGolden.Value(r[4]), result);
                }
                var state = (List<object>)r[5];
                if (state[0] == null)
                {
                    if (n != null)
                        bad.Add(label, "number", "none", "one");
                }
                else if (n == null)
                {
                    bad.Add(label, "number", "one", "none");
                }
                else
                {
                    bad.Value(label, "_enc", RulesGolden.I64(state[0]), n.Enc);
                    bad.Value(label, "_mask", RulesGolden.I64(state[1]), n.Mask);
                    bad.Value(label, "_chk", RulesGolden.I64(state[2]), n.Chk);
                }
                bad.Value(label, "mask state", RulesGolden.I64(state[3]), guard.MaskState);
                var flags = new List<object>();
                foreach (object f in (List<object>)state[4])
                    flags.Add(RulesGolden.Text(f));
                bad.Value(label, "flags", flags, new List<object>(guard.Flags));
                bad.Log(label, RulesGolden.Log(r[6], GUARD), log.Take());
            }
            Assert.That(scenarios, Is.EqualTo(51), "scenarios");
            bad.AssertNone(rows.Count, rows.Count);
        }

        [Test]
        public void RangeReplaysGodotRowForRow()
        {
            // secure_num.gd's RAW_MAX (db1e007) and its NaN kept as 0 (4469e3c): each row is SecureNum.new(v) from a
            // Guard state, one word XORed (or none), then value(); the raw word is _enc ^ _mask as value() reads it.
            List<List<object>> rows = RulesGolden.Rows(FILE, "range");
            var bad = new RulesMismatches(FILE + " range");
            int ends = 0, changed = 0, nans = 0;
            var bitsSeen = new HashSet<string>(StringComparer.Ordinal);
            foreach (List<object> r in rows)
            {
                object v = RulesGolden.Value(r[0]);
                string field = (string)r[3];
                long bits = RulesGolden.I64(r[4]);
                var log = new RulesLog();
                var guard = new GodotGuard(log) { MaskState = RulesGolden.I64(r[1]), Salt = RulesGolden.I64(r[2]) };
                string label = "SecureNum.new(" + RulesGolden.Show(v) + ") from mask state " + (string)r[1] + ", salt " +
                               (string)r[2] + (field.Length == 0 ? "" : ", " + field + " ^ " + (string)r[4]);
                var n = new SecureNum(guard, Num(v));
                if (field.Length == 0)
                {
                    Assert.That(bits, Is.EqualTo(0L), label + ": a row with no field changes nothing");
                    ends++;
                    // Godot's own answer for a NaN, whatever its sign and payload: the word 0, unflagged.
                    if (double.IsNaN(Num(v)))
                    {
                        nans++;
                        if (RulesGolden.I64(r[5]) != 0L || ((List<object>)r[8]).Count != 0)
                            bad.Add(label, "Godot's row for a NaN", "the word 0, no flag",
                                    (string)r[5] + " " + RulesGolden.Show(r[8]));
                    }
                }
                else
                {
                    Write(n, field, Read(n, field) ^ bits);
                    bitsSeen.Add(field + " " + (string)r[4]);
                    changed++;
                }
                bad.Value(label, "raw word", RulesGolden.I64(r[5]), n.Enc ^ n.Mask);
                bad.Value(label, "value()", RulesGolden.Value(r[6]), n.Value());
                bad.Value(label, "mask state after", RulesGolden.I64(r[7]), guard.MaskState);
                var flags = new List<object>();
                foreach (object f in (List<object>)r[8])
                    flags.Add(RulesGolden.Text(f));
                bad.Value(label, "flags", flags, new List<object>(guard.Flags));
                bad.Log(label, RulesGolden.Log(r[9], GUARD), log.Take());
            }
            Assert.That(ends, Is.EqualTo(18), "the clamp's ends, past them and NaNs");
            Assert.That(nans, Is.EqualTo(4), "NaNs of both signs, a signalling one and one with every bit set");
            Assert.That(changed, Is.EqualTo(640), "one bit of _enc or _mask, every bit from five starting values");
            Assert.That(bitsSeen.Count, Is.EqualTo(128), "every bit of both words");
            bad.AssertNone(rows.Count, rows.Count);
        }

        [Test]
        public void EveryEditTheGoldenReadsBackIsCaught()
        {
            // The golden tests the detection: in its ops, every write of a word (xor, set) that changes the number's
            // value reads back 0 at the next value() (detected); a write that leaves the value as it was (the same bits
            // in a word and its mask, a word set to itself) reads back that value or 0.
            List<List<object>> rows = RulesGolden.Rows(FILE, "ops");
            long? before = null;       // the number's raw word (_enc ^ _mask) before the writes since the last op
            bool edited = false;
            int checkedReads = 0;
            var escapes = new List<string>();
            foreach (List<object> r in rows)
            {
                string op = (string)r[2];
                var state = (List<object>)r[5];
                long? raw = state[0] == null ? (long?)null : RulesGolden.I64(state[0]) ^ RulesGolden.I64(state[1]);
                if (op == "xor" || op == "set")
                {
                    edited = true;
                    continue;
                }
                if (op == "value" && edited)
                {
                    checkedReads++;
                    object got = RulesGolden.Value(r[4]);
                    bool zero = got is double d && d == 0.0;
                    if (!zero && raw != before)
                        escapes.Add("scenario " + Int((long)r[0]) + " step " + Int((long)r[1]) + " reads " + RulesGolden.Show(got));
                }
                edited = false;
                before = raw;
            }
            // The range section: every row whose word was changed reads 0 and is flagged.
            int rangeEdits = 0;
            foreach (List<object> r in RulesGolden.Rows(FILE, "range"))
            {
                if (((string)r[3]).Length == 0)
                    continue;
                rangeEdits++;
                object got = RulesGolden.Value(r[6]);
                bool zero = got is double d && d == 0.0;
                var flags = (List<object>)r[8];
                if (!zero || flags.Count != 1 || RulesGolden.Text(flags[0]) != "memory")
                    escapes.Add("range: " + RulesGolden.Show(RulesGolden.Value(r[0])) + " " + (string)r[3] + " ^ " +
                                (string)r[4] + " reads " + RulesGolden.Show(got));
            }
            Assert.That(escapes, Is.Empty, "edits the golden reads back changed");
            Assert.That(checkedReads, Is.GreaterThanOrEqualTo(40), "reads right after an edit");
            Assert.That(rangeEdits, Is.EqualTo(640), "the range section's edits");
        }

        /// What SecureNum.new / set_value get for a golden value: a float as it is, an int as the typed float
        /// parameter converts it (to the nearest double: 2^53 + 1 and the int64 ends have none of their own).
        static double Num(object v)
        {
            switch (v)
            {
                case double d:
                    return d;
                case long l:
                    return l;
            }
            throw new ArgumentException("not a number in the golden: " + RulesGolden.Show(v));
        }

        static long Read(SecureNum n, string field)
        {
            switch (field)
            {
                case "_enc": return n.Enc;
                case "_mask": return n.Mask;
                case "_chk": return n.Chk;
            }
            throw new ArgumentException("SecureNum has no " + field);
        }

        static void Write(SecureNum n, string field, long word)
        {
            switch (field)
            {
                case "_enc": n.Enc = word; return;
                case "_mask": n.Mask = word; return;
                case "_chk": n.Chk = word; return;
            }
            throw new ArgumentException("SecureNum has no " + field);
        }

        static string Int(long x) => x.ToString(CultureInfo.InvariantCulture);
    }
}
