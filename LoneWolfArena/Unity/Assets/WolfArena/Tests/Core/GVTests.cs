// GV and Godot's number texts against Godot 4.7.2: Goldens/Core/variant.json (typeof, str, truthiness, bool /
// int / float, ==), float_text.json (str, JSON and String.num of doubles, and what Godot reads back from them)
// and text_number.json (to_float, to_int and the JSON reader on number texts), plus Godot's recursion limits
// seen with probes of the same Godot build.
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GVTests
    {
        RecordingLog log;

        [SetUp]
        public void SetUp()
        {
            log = new RecordingLog();
            Services.Reset();
            Services.Register<ILog>(log);
            GodotNumbers.nanWarned = true;
        }

        [TearDown]
        public void TearDown()
        {
            Services.Reset();
            GodotNumbers.nanWarned = false;
        }

        // Godot's typeof() numbers for GV.T.
        static long GodotTypeId(GV.T t)
        {
            switch (t)
            {
                case GV.T.Nil: return 0;
                case GV.T.Bool: return 1;
                case GV.T.Int: return 2;
                case GV.T.Float: return 3;
                case GV.T.String: return 4;
                case GV.T.Dictionary: return 27;
                case GV.T.Array: return 28;
                default: return -1;
            }
        }

        [Test]
        public void VariantRulesMatchGodotForEveryValue()
        {
            var bad = new Mismatches("variant.json values");
            List<Dictionary<string, object>> rows = Goldens.Rows("variant.json", "values");
            foreach (var row in rows)
            {
                object v = Goldens.Value(row["v"]);
                string label = Goldens.Show(v);
                bad.Value(label, "type", (long)row["type"], GodotTypeId(GV.TypeOf(v)));
                bad.Text(label, "str", Goldens.Text(row["str"]), GV.Str(v));
                bad.Value(label, "truthy", (bool)row["truthy"], GV.Truthy(v));
                if (row.ContainsKey("bool")) bad.Value(label, "bool", (bool)row["bool"], GV.Truthy(v));
                if (row.ContainsKey("float")) bad.Bits(label, "float", Goldens.Bits(row["float"]), GV.Float(v));
                if (row.ContainsKey("int")) bad.Value(label, "int", Goldens.I64(row["int"]), GV.Int(v));
                if (row.ContainsKey("int_x86")) bad.Value(label, "int_x86", Goldens.I64(row["int_x86"]), GV.Int(v));
                if (!row.ContainsKey("int") && !row.ContainsKey("int_x86"))
                {
                    // Godot has no int() of these (Godot 4.7.2: "Invalid call. Nonexistent 'int' constructor.").
                    var e = Assert.Throws<InvalidOperationException>(() => GV.Int(v), label);
                    bad.Text(label, "int error", "Invalid call. Nonexistent 'int' constructor.", e.Message);
                }
                if (!row.ContainsKey("float"))
                {
                    var e = Assert.Throws<InvalidOperationException>(() => GV.Float(v), label);
                    bad.Text(label, "float error", "Invalid call. Nonexistent 'float' constructor.", e.Message);
                }
                bad.Log(label, "log", Goldens.Log(row["log"]), log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
        }

        [Test]
        public void EqualityMatchesGodotForEveryPair()
        {
            var bad = new Mismatches("variant.json pairs");
            List<Dictionary<string, object>> rows = Goldens.Rows("variant.json", "pairs");
            foreach (var row in rows)
            {
                object a = Goldens.Value(row["a"]), b = Goldens.Value(row["b"]);
                string label = Goldens.Show(a) + " == " + Goldens.Show(b);
                List<string> godotLog = Goldens.Log(row["log"]);
                if (row["eq"] == null)
                {
                    // Godot stopped with an error: "Invalid operands ... in operator '=='." (and '!=').
                    string message = null;
                    try
                    {
                        GV.Equal(a, b);
                    }
                    catch (InvalidOperationException e)
                    {
                        message = e.Message;
                    }
                    bad.Text(label, "error", godotLog[0], message);
                    continue;
                }
                bool eq = GV.Equal(a, b);
                bad.Value(label, "eq", (bool)row["eq"], eq);
                bad.Value(label, "ne", (bool)row["ne"], !GV.Equal(a, b));
                bad.Log(label, "log", godotLog, log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
            Assert.That(rows.Count + Goldens.Rows("variant.json", "values").Count, Is.EqualTo(Goldens.IndexCount("variant.json")));
        }

        [Test]
        public void FloatTextsMatchGodotForEveryDouble()
        {
            // make_core.gd wrote this file first: the first NaN of the run printed Godot's warning here.
            GodotNumbers.nanWarned = false;
            Dictionary<string, object> file = Goldens.Load("float_text.json");
            var decimals = new List<int>();
            foreach (object d in (List<object>)file["num_decimals"]) decimals.Add(checked((int)(long)d));
            var bad = new Mismatches("float_text.json");
            var rows = (List<object>)file["cases"];
            foreach (Dictionary<string, object> row in rows)
            {
                double x = Goldens.Bits(row["x"]);
                string label = (string)row["label"] + " (0x" + (string)row["x"] + ")";
                string str = GV.Str(x);
                bad.Text(label, "str", Goldens.Text(row["str"]), str);
                string json = GodotJson.Stringify(x);
                bad.Text(label, "json", Goldens.Text(row["json"]), json);
                string jsonFull = GodotJson.Stringify(x, "", true, true);
                bad.Text(label, "json_full", Goldens.Text(row["json_full"]), jsonFull);
                string num = GodotNumbers.Num(x, -1);
                bad.Text(label, "num", Goldens.Text(row["num"]), num);
                bad.Text(label, "num_scientific", Goldens.Text(row["num_scientific"]), GodotNumbers.NumScientific(x));
                var numD = (List<object>)row["num_d"];
                for (int i = 0; i < decimals.Count; i++)
                {
                    bad.Text(label, "num_d " + decimals[i].ToString(System.Globalization.CultureInfo.InvariantCulture),
                        Goldens.Text(numD[i]), GodotNumbers.Num(x, decimals[i]));
                }
                if (row.ContainsKey("int")) bad.Value(label, "int", Goldens.I64(row["int"]), GV.Int(x));
                bad.Bits(label, "str_back", Goldens.Bits(row["str_back"]), GV.Float(str));
                bad.Bits(label, "num_back", Goldens.Bits(row["num_back"]), GodotNumbers.ToFloat(num));
                bad.Value(label, "json_back", row["json_back"] == null ? null : (object)Goldens.Bits(row["json_back"]), JsonBack(json));
                bad.Value(label, "json_full_back", row["json_full_back"] == null ? null : (object)Goldens.Bits(row["json_full_back"]), JsonBack(jsonFull));
                bad.Log(label, "log", Goldens.Log(row["log"]), log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
        }

        // make_core.gd's _json_back: the double Godot's JSON reader gives for a text, null when it is no float.
        static object JsonBack(string text) =>
            GodotJson.TryParse(text, out object data, out _, out _) && data is double d ? (object)d : null;

        [Test]
        public void NumberTextsReadAsGodotReadsThem()
        {
            var bad = new Mismatches("text_number.json");
            List<Dictionary<string, object>> rows = Goldens.Rows("text_number.json", "cases");
            foreach (var row in rows)
            {
                string t = Goldens.Text(row["t"]);
                string label = Goldens.Quote(t);
                log.Clear();
                // float(t) and int(t) are t.to_float() and t.to_int().
                bad.Bits(label, "to_float", Goldens.Bits(row["to_float"]), GV.Float(t));
                bad.Value(label, "to_int", Goldens.I64(row["to_int"]), GV.Int(t));
                bad.Log(label, "log", Goldens.Log(row["log"]), log.TakeProblems());
                bool ok = GodotJson.TryParse(t, out object data, out int line, out string msg);
                bad.Value(label, "json_ok", (bool)row["json_ok"], ok);
                bad.Value(label, "json", Goldens.Value(row["json"]), data);
                bad.Value(label, "json_line", (long)row["json_line"], (long)line);
                bad.Text(label, "json_msg", Goldens.Text(row["json_msg"]), msg);
                bad.Log(label, "json_log", Goldens.Log(row["json_log"]), log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
            int fuzz = ((List<object>)Goldens.Load("text_number.json")["to_int_fuzz"]).Count;
            Assert.That(rows.Count + fuzz, Is.EqualTo(Goldens.IndexCount("text_number.json")));
        }

        // int(text) is text.to_int() (review round 3: past int64 Godot wraps up to 19 digits and clamps from 20).
        [Test]
        public void IntOfTextWrapsAndClampsAsGodotDoes()
        {
            var bad = new Mismatches("text_number.json to_int_fuzz");
            var rows = (List<object>)Goldens.Load("text_number.json")["to_int_fuzz"];
            foreach (List<object> row in rows)
            {
                string t = Goldens.Text(row[0]);
                log.Clear();
                bad.Value(Goldens.Quote(t), "int", Goldens.I64(row[1]), GV.Int(t));
                bad.Log(Goldens.Quote(t), "log", Goldens.Log(row[2]), log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
        }

        // --- Godot's limits and errors (probes of Godot 4.7.2 with the goldens' build) -------------------------

        static List<object> NestedLists(int levels, object leaf)
        {
            var top = new List<object> { leaf };
            for (int i = 1; i < levels; i++) top = new List<object> { top };
            return top;
        }

        static GDict NestedDicts(int levels, object leaf)
        {
            var top = new GDict { ["a"] = leaf };
            for (int i = 1; i < levels; i++) top = new GDict { ["a"] = top };
            return top;
        }

        [Test]
        public void EqualityStopsLookingPast51LevelsLikeGodot()
        {
            // Godot compares arrays (and dictionaries) 51 levels deep; deeper it prints "Max recursion reached"
            // and counts the rest as equal.
            foreach (int n in new[] { 2, 49, 50, 51 })
            {
                Assert.That(GV.Equal(NestedLists(n, 1L), NestedLists(n, 2L)), Is.False, "lists " + n);
                Assert.That(GV.Equal(NestedDicts(n, 1L), NestedDicts(n, 2L)), Is.False, "dicts " + n);
            }
            Assert.That(log.TakeProblems(), Is.Empty);
            foreach (int n in new[] { 52, 53, 100, 600 })
            {
                Assert.That(GV.Equal(NestedLists(n, 1L), NestedLists(n, 2L)), Is.True, "lists " + n);
                Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Max recursion reached" }));
                Assert.That(GV.Equal(NestedDicts(n, 1L), NestedDicts(n, 2L)), Is.True, "dicts " + n);
                Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Max recursion reached" }));
            }
            var circ = new List<object> { 1L };
            circ.Add(circ);
            var circ2 = new List<object> { 1L };
            circ2.Add(circ2);
            Assert.That(GV.Equal(circ, circ2), Is.True);
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Max recursion reached" }));
            Assert.That(GV.Equal(new GDict { ["a"] = 1L }, new GDict { ["a"] = 1.0 }), Is.False);
            Assert.That(GV.Equal(new List<object> { new List<object> { 1L } }, new List<object> { new List<object> { 1.0 } }), Is.False);
            Assert.That(log.TakeProblems(), Is.Empty);
        }

        [Test]
        public void DeepCopyStopsPast101LevelsLikeGodot()
        {
            foreach (int n in new[] { 2, 50, 101 })
            {
                var copy = (List<object>)GV.Deep(NestedLists(n, 7L));
                Assert.That(Goldens.Depth(copy), Is.EqualTo(n));
                Assert.That(Leaf(copy), Is.EqualTo(7L));
                var dict = NestedDicts(n, 7L).Duplicate(true);
                Assert.That(Goldens.Depth(dict), Is.EqualTo(n));
                Assert.That(Leaf(dict), Is.EqualTo(7L));
            }
            Assert.That(log.TakeProblems(), Is.Empty);
            foreach (int n in new[] { 102, 200, 600 })
            {
                // Level 102 comes back empty.
                var copy = (List<object>)GV.Deep(NestedLists(n, 7L));
                Assert.That(Goldens.Depth(copy), Is.EqualTo(102));
                Assert.That(Leaf(copy), Is.EqualTo("EMPTY"));
                Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Max recursion reached" }));
                var dict = (GDict)GV.Deep(NestedDicts(n, 7L));
                Assert.That(Goldens.Depth(dict), Is.EqualTo(102));
                Assert.That(Leaf(dict), Is.EqualTo("EMPTY"));
                Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Max recursion reached" }));
            }
        }

        static object Leaf(object v)
        {
            while (v is List<object> || v is GDict)
            {
                if (v is List<object> list)
                {
                    if (list.Count == 0) return "EMPTY";
                    v = list[0];
                }
                else
                {
                    var d = (GDict)v;
                    if (d.Count == 0) return "EMPTY";
                    v = d["a"];
                }
            }
            return v;
        }

        [Test]
        public void StrStopsPast101LevelsLikeGodot()
        {
            for (int n = 99; n <= 101; n++)
            {
                Assert.That(GV.Str(NestedLists(n, 7L)), Is.EqualTo(new string('[', n) + "7" + new string(']', n)));
                Assert.That(GV.Str(NestedDicts(n, 7L)).Length, Is.EqualTo(9 * n + 1));   // "{ \"a\": " + ... + " }" each
            }
            Assert.That(log.TakeProblems(), Is.Empty);
            Assert.That(GV.Str(NestedLists(102, 7L)), Is.EqualTo(new string('[', 101) + "[...]" + new string(']', 101)));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Maximum array recursion reached!" }));
            string dicts = GV.Str(NestedDicts(102, 7L));
            Assert.That(dicts.Length, Is.EqualTo(916));
            Assert.That(dicts.Substring(dicts.IndexOf("{ .", StringComparison.Ordinal) - 4, 12), Is.EqualTo("a\": { ... } "));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Maximum dictionary recursion reached!" }));
            var circ = new List<object> { 1L };
            circ.Add(circ);
            Assert.That(GV.Str(circ).Length, Is.EqualTo(510));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Maximum array recursion reached!" }));
        }

        [Test]
        public void StrEscapesStringsInsideContainersLikeGodot()
        {
            var v = new List<object> { "it's", "a?b", "\a", "\\", "tab\t", new GDict { ["k'"] = "v?" } };
            Assert.That(GV.Str(v), Is.EqualTo("[\"it\\'s\", \"a?b\", \"\\a\", \"\\\\\", \"tab\\t\", { \"k\\'\": \"v?\" }]"));
            Assert.That(GV.Str(new GDict { ["a"] = new GDict { ["b"] = new List<object>() }, ["c"] = new GDict() }),
                Is.EqualTo("{ \"a\": { \"b\": [] }, \"c\": {  } }"));
            Assert.That(GV.Str(new List<object> { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -0.0 }),
                Is.EqualTo("[nan, inf, -inf, 0.0]"));
            Assert.That(GV.Str("top \"level\" stays raw"), Is.EqualTo("top \"level\" stays raw"));
            Assert.That(new GDict { ["n"] = null }.ToString(), Is.EqualTo("{ \"n\": <null> }"));
        }

        [Test]
        public void ConversionsGodotHasNoneOfAreErrors()
        {
            // Godot 4.7.2: int(null), float(null), int([]), float({}) stop the script with these messages.
            foreach (object v in new object[] { null, new List<object>(), new GDict() })
            {
                Assert.That(Assert.Throws<InvalidOperationException>(() => GV.Int(v)).Message, Is.EqualTo("Invalid call. Nonexistent 'int' constructor."));
                Assert.That(Assert.Throws<InvalidOperationException>(() => GV.Float(v)).Message, Is.EqualTo("Invalid call. Nonexistent 'float' constructor."));
            }
            Assert.That(Assert.Throws<InvalidOperationException>(() => GV.Equal(new List<object>(), new GDict())).Message,
                Is.EqualTo("Invalid operands 'Array' and 'Dictionary' in operator '=='."));
            // null == anything is false, never an error, either way round.
            foreach (object v in new object[] { 0L, 0.0, false, "", new List<object>(), new GDict() })
            {
                Assert.That(GV.Equal(null, v), Is.False);
                Assert.That(GV.Equal(v, null), Is.False);
            }
            Assert.That(GV.Equal(null, null), Is.True);
        }

        [Test]
        public void CSharpNumberTypesActAsGodotIntAndFloat()
        {
            Assert.That(GV.TypeOf(5), Is.EqualTo(GV.T.Int));
            Assert.That(GV.TypeOf((byte)5), Is.EqualTo(GV.T.Int));
            Assert.That(GV.TypeOf(DayOfWeek.Monday), Is.EqualTo(GV.T.Int));
            Assert.That(GV.TypeOf(1.5f), Is.EqualTo(GV.T.Float));
            Assert.That(GV.TypeOf(new[] { "a" }), Is.EqualTo(GV.T.Array));
            Assert.That(GV.TypeOf(new byte[] { 1 }), Is.EqualTo(GV.T.Other));
            Assert.That(GV.Equal(5, 5L), Is.True);
            Assert.That(GV.Equal(0.5f, 0.5), Is.True);
            Assert.That(GV.Equal(new List<object> { 5 }, new List<object> { 5L }), Is.True);
            Assert.That(GV.Int(ulong.MaxValue), Is.EqualTo(-1L));
            Assert.That(GV.Float(DayOfWeek.Friday), Is.EqualTo(5.0));
            Assert.That(GV.Str(0.1f), Is.EqualTo("0.10000000149012"));
            Assert.That(GV.Truthy(new byte[0]), Is.False);
            Assert.That(GV.Truthy(double.NaN), Is.True);
            Assert.That(GV.Truthy(-0.0), Is.False);
            var bytes = new byte[] { 1, 2 };
            var copy = (byte[])GV.Deep(bytes);
            Assert.That(copy, Is.EqualTo(bytes));
            Assert.That(ReferenceEquals(copy, bytes), Is.False);
            var typed = new List<string> { "x" };
            Assert.That(GV.Deep(typed), Is.TypeOf<List<string>>());
            var objects = new object[] { new GDict { ["a"] = 1L } };
            var objectsCopy = (object[])GV.Deep(objects);
            Assert.That(ReferenceEquals(objectsCopy[0], objects[0]), Is.False);
            Assert.That(GV.Equal(objectsCopy, objects), Is.True);
        }
    }
}
