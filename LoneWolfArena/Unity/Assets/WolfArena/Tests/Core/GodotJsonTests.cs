// GodotJson against Godot 4.7.2: Goldens/Core/json_stringify.json and json_parse.json (every case, every
// column, and what Godot printed), the round trip Godot's text -> ParseString -> Stringify, and Godot's limits
// seen with probes of the same Godot build (deep nesting, circular structures, the NaN warning, "\u0000").
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class GodotJsonTests
    {
        RecordingLog log;

        // Godot's reader prints this with print_error, which reaches a Logger's _log_message, not the _log_error
        // that make_core.gd records: the goldens' logs never show it, so the golden comparisons leave it out
        // (NulBecomesReplacementCharacterAndGodotSaysSo checks it).
        const string NulReplaced = "Unicode parsing error, some characters were replaced with \uFFFD (U+FFFD): Unexpected NUL character";

        [SetUp]
        public void SetUp()
        {
            log = new RecordingLog();
            Services.Reset();
            Services.Register<ILog>(log);
            // make_core.gd wrote float_text.json first: its NaN row printed Godot's once-per-run warning there.
            GodotNumbers.nanWarned = true;
        }

        [TearDown]
        public void TearDown()
        {
            Services.Reset();
            GodotNumbers.nanWarned = false;
        }

        List<string> Problems()
        {
            List<string> got = log.TakeProblems();
            got.RemoveAll(line => line == NulReplaced);
            return got;
        }

        [Test]
        public void StringifyMatchesGodotForEveryCase()
        {
            var bad = new Mismatches("json_stringify.json");
            List<Dictionary<string, object>> rows = Goldens.Rows("json_stringify.json", "cases");
            foreach (var row in rows)
            {
                object v = Goldens.Value(row["v"]);
                string label = Goldens.Show(v);
                string compact = GodotJson.Stringify(v);
                bad.Text(label, "compact", Goldens.Text(row["compact"]), compact);
                bad.Text(label, "unsorted", Goldens.Text(row["unsorted"]), GodotJson.Stringify(v, "", false));
                bad.Text(label, "tab", Goldens.Text(row["tab"]), GodotJson.Stringify(v, "\t"));
                bad.Text(label, "tab_unsorted", Goldens.Text(row["tab_unsorted"]), GodotJson.Stringify(v, "\t", false));
                bad.Text(label, "space2", Goldens.Text(row["space2"]), GodotJson.Stringify(v, "  "));
                bad.Text(label, "full", Goldens.Text(row["full"]), GodotJson.Stringify(v, "", true, true));
                bad.Text(label, "full_tab_unsorted", Goldens.Text(row["full_tab_unsorted"]), GodotJson.Stringify(v, "\t", false, true));
                // Godot's reader on Godot's compact text, then Godot's text of what it read.
                bool ok = GodotJson.TryParse(Goldens.Text(row["compact"]), out object data, out _, out _);
                if (ok != (bool)row["reparse_ok"]) bad.Add(label, "reparse_ok", ((bool)row["reparse_ok"]).ToString(), ok.ToString());
                if (ok && row.ContainsKey("reparsed"))
                {
                    bad.Value(label, "reparsed", Goldens.Value(row["reparsed"]), data);
                    bad.Text(label, "restringified", Goldens.Text(row["restringified"]), GodotJson.Stringify(data));
                }
                bad.Log(label, "log", Goldens.Log(row["log"]), Problems());
            }
            bad.AssertNone(rows.Count);
        }

        [Test]
        public void RoundTripGodotTextThroughParseStringAndStringify()
        {
            // The task's round trip: Godot's text -> ParseString -> Stringify == Godot's Stringify of that value.
            var bad = new Mismatches("json_stringify.json (round trip)");
            int checkedRows = 0;
            foreach (var row in Goldens.Rows("json_stringify.json", "cases"))
            {
                if (!(bool)row["reparse_ok"]) continue;
                string godotText = Goldens.Text(row["compact"]);
                object data = GodotJson.ParseString(godotText);
                bad.Text(Goldens.Quote(godotText), "restringified", Goldens.Text(row["restringified"]), GodotJson.Stringify(data));
                checkedRows++;
            }
            bad.AssertNone(checkedRows);
            // Texts Godot 4.7.2 itself gave for JSON.stringify(JSON.parse_string(text)) (a probe of the goldens'
            // build): every number reads back as a float ("1.0", "-3.0"), "-0.0" reads as 0.0, 1e+20 is written
            // out whole, and the keys come back sorted.
            var godot = new Dictionary<string, string>
            {
                ["{\"a\":[1.0,2.5,{\"b\":null}],\"c\":\"x\"}"] = "{\"a\":[1.0,2.5,{\"b\":null}],\"c\":\"x\"}",
                ["[0.1,0.3,1e+20,-0.0]"] = "[0.1,0.3,100000000000000000000.0,0.0]",
                ["[1,2.0,-3,4e0]"] = "[1.0,2.0,-3.0,4.0]",
                ["{\"b\":1,\"a\":[]}"] = "{\"a\":[],\"b\":1.0}",
            };
            foreach (var kv in godot) Assert.That(GodotJson.Stringify(GodotJson.ParseString(kv.Key)), Is.EqualTo(kv.Value), kv.Key);
        }

        [Test]
        public void StringifyOfPackedArraysMatchesGodot()
        {
            // json_stringify.json's "others" document types the JSON-shaped port does not model. C# arrays are
            // the port's packed arrays: they must write as Godot writes PackedInt32Array and friends, and byte[]
            // as PackedByteArray (a string of its str()).
            var ported = new Dictionary<string, object>
            {
                ["PackedByteArray"] = new byte[] { 1, 2, 255 },
                ["PackedInt32Array"] = new[] { 1, -2 },
                ["PackedInt64Array"] = new[] { 9007199254740993L },
                ["PackedFloat32Array"] = new[] { 0.5f, 0.1f },
                ["PackedFloat64Array"] = new[] { 0.1, 1.0 },
                ["PackedStringArray"] = new[] { "a", "b" },
            };
            var bad = new Mismatches("json_stringify.json (others)");
            int checkedRows = 0;
            foreach (var row in Goldens.Rows("json_stringify.json", "others"))
            {
                if (!ported.TryGetValue((string)row["type"], out object v)) continue;
                string label = (string)row["type"];
                bad.Text(label, "str", Goldens.Text(row["str"]), GV.Str(v));
                bad.Text(label, "compact", Goldens.Text(row["compact"]), GodotJson.Stringify(v));
                bad.Text(label, "unsorted", Goldens.Text(row["unsorted"]), GodotJson.Stringify(v, "", false));
                bad.Text(label, "tab", Goldens.Text(row["tab"]), GodotJson.Stringify(v, "\t"));
                bad.Log(label, "log", Goldens.Log(row["log"]), Problems());
                checkedRows++;
            }
            Assert.That(checkedRows, Is.EqualTo(ported.Count));
            bad.AssertNone(checkedRows);
        }

        [Test]
        public void ParseMatchesGodotForEveryCase()
        {
            var bad = new Mismatches("json_parse.json");
            List<Dictionary<string, object>> rows = Goldens.Rows("json_parse.json", "cases");
            foreach (var row in rows)
            {
                string text = Goldens.Text(row["t"]);
                string label = Goldens.Quote(text.Length > 60 ? text.Substring(0, 60) : text);
                bool ok = GodotJson.TryParse(text, out object data, out int line, out string msg);
                if (ok != (bool)row["ok"]) bad.Add(label, "ok", ((bool)row["ok"]).ToString(), ok.ToString());
                bad.Value(label, "line", (long)row["line"], (long)line);
                bad.Text(label, "msg", Goldens.Text(row["msg"]), msg);
                CheckData(bad, label, "data", row["data"], data);
                bad.Log(label, "log", Goldens.Log(row["log"]), Problems());
                object viaParseString = GodotJson.ParseString(text);
                CheckData(bad, label, "parse_string", row["parse_string"], viaParseString);
                bad.Log(label, "parse_string_log", Goldens.Log(row["parse_string_log"]), Problems());
            }
            bad.AssertNone(rows.Count);
            Assert.That(rows.Count, Is.EqualTo(Goldens.IndexCount("json_parse.json")));
        }

        static void CheckData(Mismatches bad, string label, string field, object expected, object actual)
        {
            if (Goldens.IsDepth(expected)) bad.Value(label, field, (long)((List<object>)expected)[1], Goldens.Depth(actual));
            else bad.Value(label, field, Goldens.Value(expected), actual);
        }

        // --- Godot's limits (probes of Godot 4.7.2 with the goldens' build) ------------------------------------

        static List<object> Nested(int levels)
        {
            var top = new List<object>();
            var cur = top;
            for (int i = 1; i < levels; i++)
            {
                var next = new List<object>();
                cur.Add(next);
                cur = next;
            }
            return top;
        }

        [Test]
        public void StringifyPast1024LevelsWritesDotsOnceLikeGodot()
        {
            // 1031 arrays inside each other (the innermost empty): Godot writes 2053 characters, "..." at level
            // 1025, and prints its error once.
            List<object> deep = Nested(1031);
            string compact = GodotJson.Stringify(deep);
            Assert.That(compact.Length, Is.EqualTo(2053));
            Assert.That(compact.Substring(compact.IndexOf(']') - 8, 16), Is.EqualTo("[[[[[...]]]]]]]]"));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "JSON structure is too deep. Bailing." }));
            Assert.That(GodotJson.Stringify(deep, "\t").Length, Is.EqualTo(1054728));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "JSON structure is too deep. Bailing." }));
            // Dictionaries: the key and the value of level 1025 are both "...", two errors.
            var top = new GDict();
            GDict d = top;
            for (int i = 0; i < 1030; i++)
            {
                var next = new GDict();
                d["k"] = next;
                d = next;
            }
            string dicts = GodotJson.Stringify(top);
            Assert.That(dicts.Length, Is.EqualTo(6153));
            Assert.That(dicts.Substring(dicts.IndexOf('}') - 12, 20), Is.EqualTo("\"k\":{...:...}}}}}}}}"));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "JSON structure is too deep. Bailing.", "JSON structure is too deep. Bailing." }));
        }

        [Test]
        public void StringifyOfACircularStructureLikeGodot()
        {
            var circ = new List<object> { 1L };
            circ.Add(circ);
            Assert.That(GodotJson.Stringify(circ), Is.EqualTo("[1,\"[...]\"]"));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Converting circular structure to JSON." }));
            var cd = new GDict { ["x"] = 1L };
            cd["self"] = cd;
            Assert.That(GodotJson.Stringify(cd), Is.EqualTo("{\"self\":\"{...}\",\"x\":1}"));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Converting circular structure to JSON." }));
            // The same array twice is not circular.
            var shared = new List<object> { 1L };
            Assert.That(GodotJson.Stringify(new List<object> { shared, shared, new GDict { ["a"] = shared } }), Is.EqualTo("[[1],[1],{\"a\":[1]}]"));
            Assert.That(log.TakeProblems(), Is.Empty);
        }

        [Test]
        public void TheNanWarningComesOncePerRunLikeGodot()
        {
            GodotNumbers.nanWarned = false;
            Assert.That(GodotJson.Stringify(new List<object> { double.NaN, double.PositiveInfinity }), Is.EqualTo("[null,1e99999]"));
            Assert.That(log.TakeProblems(), Is.EqualTo(new[] { GodotNumbers.NanWarning }));
            Assert.That(GodotJson.Stringify(double.NaN, "", true, true), Is.EqualTo("null"));
            Assert.That(log.TakeProblems(), Is.Empty);
        }

        [Test]
        public void ParseNests1025LevelsAndStopsAt1026LikeGodot()
        {
            for (int n = 1025; n <= 1027; n++)
            {
                string text = new string('[', n) + new string(']', n);
                bool ok = GodotJson.TryParse(text, out object data, out int line, out string msg);
                Assert.That(ok, Is.EqualTo(n == 1025), "levels " + n);
                if (ok)
                {
                    Assert.That(Goldens.Depth(data), Is.EqualTo(1025));
                    continue;
                }
                Assert.That(data, Is.Null);
                Assert.That(line, Is.EqualTo(0));
                Assert.That(msg, Is.EqualTo("JSON structure is too deep"));
                Assert.That(GodotJson.ParseString(text), Is.Null);
                Assert.That(log.TakeProblems(), Is.EqualTo(new[] { "Parse JSON failed. Error at line 0: JSON structure is too deep" }));
            }
        }

        [Test]
        public void ParseErrorsGodotGaveInProbes()
        {
            var cases = new[]
            {
                // text, line, message (Godot 4.7.2, JSON.new().parse)
                ("\"ab\\", 0, "Unterminated string"),
                ("\"ab\\\"", 0, "Unterminated string"),
                ("\"\\ud83d\\v\"", 0, "Invalid UTF-16 sequence in string, unpaired lead surrogate"),
                ("\"\\ud83d", 0, "Invalid UTF-16 sequence in string, unpaired lead surrogate"),
                ("\"\\ud83d\\", 0, "Invalid UTF-16 sequence in string, unpaired lead surrogate"),
                ("\"\\ud83d\\u", 0, "Unterminated string"),
                ("\"\\ud83d\\uZZZZ\"", 0, "Malformed hex constant in string"),
                ("\"\\ud83d\\ud83d\"", 0, "Invalid UTF-16 sequence in string, unpaired lead surrogate"),
                ("\"\\ude00\\ud83d\"", 0, "Invalid UTF-16 sequence in string, unpaired trail surrogate"),
                ("[1,\n\"\\ud83d\"]", 1, "Invalid UTF-16 sequence in string, unpaired lead surrogate"),
                ("[1.5e]", 0, "Expected ','"),
                ("[1.5e, 2]", 0, "Expected ','"),
                ("[1,2", 0, "Expected ']'"),
                ("{\"a\":1", 0, "Expected '}'"),
                ("{\"a\"", 0, "Expected ':'"),
                ("{\"a\":", 0, "Expected '}'"),
                ("[\"a\" ", 0, "Expected ','"),
                ("[ ", 0, "Expected value, got 'EOF'"),
                ("{ ", 0, "Expected key"),
                ("nul l", 0, "Expected 'true', 'false', or 'null', got 'nul'"),
                ("truex", 0, "Expected 'true', 'false', or 'null', got 'truex'"),
                ("-1.5e3x", 0, "Expected 'EOF'"),
                ("1.5.5", 0, "Expected 'EOF'"),
                ("- 1", 0, "Expected 'EOF'"),
                ("\u00a0 1", 0, "Unexpected character"),
                ("\u3000[1]", 0, "Unexpected character"),
                ("[1]\uFFFD", 0, "Expected 'EOF'"),
            };
            foreach (var (text, line, message) in cases)
            {
                bool ok = GodotJson.TryParse(text, out object data, out int gotLine, out string gotMessage);
                Assert.That(ok, Is.False, Goldens.Quote(text));
                Assert.That(data, Is.Null, Goldens.Quote(text));
                Assert.That(gotLine, Is.EqualTo(line), Goldens.Quote(text));
                Assert.That(gotMessage, Is.EqualTo(message), Goldens.Quote(text));
            }
            foreach (string text in new[] { "1 ", "\u0001[1]", "\t\r\n[1]" })
            {
                Assert.That(GodotJson.TryParse(text, out _, out int okLine, out string okMessage), Is.True, Goldens.Quote(text));
                Assert.That(okLine, Is.EqualTo(0));
                Assert.That(okMessage, Is.EqualTo(""));
            }
            Assert.That(log.TakeProblems(), Is.Empty);
        }

        [Test]
        public void NulBecomesReplacementCharacterAndGodotSaysSo()
        {
            Assert.That(GodotJson.TryParse("\"a\\u0000b\\u0000\"", out object data, out _, out _), Is.True);
            Assert.That(data, Is.EqualTo("a\uFFFDb\uFFFD"));
            Assert.That(log.Errors, Is.EqualTo(new[] { NulReplaced, NulReplaced }));
        }

        [Test]
        public void SortKeysUsesCodePointOrderNotUtf16Order()
        {
            // U+FF01 sorts before U+1F600 by code point; by UTF-16 units (0xFF01 > 0xD83D) it would not.
            var d = new GDict { ["\U0001F600"] = 1L, ["\uFF01"] = 2L, ["\uE000"] = 3L, ["~"] = 4L };
            Assert.That(GodotJson.Stringify(d), Is.EqualTo("{\"~\":4,\"\uE000\":3,\"\uFF01\":2,\"\U0001F600\":1}"));
            Assert.That(GodotJson.Stringify(d, "", false), Is.EqualTo("{\"\U0001F600\":1,\"\uFF01\":2,\"\uE000\":3,\"~\":4}"));
            Assert.That(GodotJson.CompareCodePoints("a", "ab"), Is.LessThan(0));
            Assert.That(GodotJson.CompareCodePoints("\U0001F600", "\uFFFF"), Is.GreaterThan(0));
            Assert.That(GodotJson.CompareCodePoints("\uD7FF", "\U00010000"), Is.LessThan(0));
        }

        [Test]
        public void StringifyWritesCSharpNumbersAndListsAsGodotWouldTheirVariants()
        {
            var d = new GDict { ["i"] = 5, ["f"] = 0.5f, ["l"] = new List<string> { "x" }, ["e"] = DayOfWeek.Tuesday, ["u"] = (byte)7 };
            Assert.That(GodotJson.Stringify(d), Is.EqualTo("{\"e\":2,\"f\":0.5,\"i\":5,\"l\":[\"x\"],\"u\":7}"));
            var sb = new StringBuilder();
            GodotJson.JsonEscape(sb, "\"\\/\b\f\n\r\t\v\a\u001f\u00e9");
            Assert.That(sb.ToString(), Is.EqualTo("\\\"\\\\/\\b\\f\\n\\r\\t\\v\a\u001f\u00e9"));
        }
    }
}
