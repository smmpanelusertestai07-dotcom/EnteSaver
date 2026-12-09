// Foundation lane: WolfArena.Core.Rules.SecureNum against Goldens/Rules/secure_num.json, which
// Goldens/Rules/make_rules.gd wrote with the Godot game's own scripts/secure_num.gd and Guard autoload
// (autoload/guard.gd) at the pin 19eeff1 (Godot 4.7.2), from set mask states and salts: every word the number keeps
// in memory (_enc, _mask, _chk), every value it reads back, the Guard's mask state and flags after each step and what
// Godot reported, for the edges of set_value (the clamp, rounding half away from zero, NaN, the infinities, -0.0,
// ints past 2^53), the HP and ammo patterns of fighter.gd and weapon_state.gd, a memory editor's bit flips and writes
// on each word, repeated detections and a Guard.tampered listener that reads the number again while it is flagged.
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
            Assert.That(keys, Is.EqualTo(new[] { "about", "godot", "maker", "new", "ops", "pin" }));
            Assert.That(top["pin"], Is.EqualTo("19eeff1"));
            Assert.That(top["maker"], Is.EqualTo("Goldens/Rules/make_rules.gd"));
            long rows = RulesGolden.Rows(FILE, "new").Count + RulesGolden.Rows(FILE, "ops").Count;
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
        public void EveryEditTheGoldenReadsBackIsCaught()
        {
            // The golden tests the detection: a memory editor's write of a word (xor, set) that value() then reads
            // gives 0, unless the write left the number's value as it was (the same bits in a word and its mask, a
            // word set to itself). It never shows an edit that reads back changed: make_rules.gd's cases keep it so
            // (the repository is public; see the integrator's note on the checksum).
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
            Assert.That(escapes, Is.Empty, "edits the golden reads back changed");
            Assert.That(checkedReads, Is.GreaterThanOrEqualTo(40), "reads right after an edit");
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
