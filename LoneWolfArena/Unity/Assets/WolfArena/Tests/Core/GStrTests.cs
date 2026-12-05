// GStr against Godot 4.7.2: Goldens/Core/string.json (every section but capitalize and uri_decode, which GStr
// does not port yet: Godot's capitalize needs its Unicode upper / lower case LETTER tables, and the game uses
// neither), case_table.json (to_upper / to_lower of every code point), format.json (GDScript's % operator),
// float_text.json's format columns and text_number.json's is_valid_* and hex_to_int columns.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [TestFixture]
    public sealed class GStrTests
    {
        RecordingLog log;
        static Dictionary<string, object> stringGolden;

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

        // The sections of string.json this file checks, and the ones it leaves for later.
        static readonly string[] CheckedSections =
        {
            "texts", "pad_zeros", "pad_decimals", "lpad_rpad", "strip_edges", "split", "substr", "left_right",
            "hex_encode", "hex_decode", "base64_encode", "base64_decode", "utf8_decode", "c_escape_json_escape",
            "uri_encode", "chr", "unicode_at", "utf8_fuzz", "base64_fuzz",
        };

        static readonly string[] DeferredSections = { "capitalize", "uri_decode" };

        static List<object> Section(string name)
        {
            if (stringGolden == null) stringGolden = Goldens.Load("string.json");
            return (List<object>)stringGolden[name];
        }

        static string I(long v) => v.ToString(CultureInfo.InvariantCulture);

        static int Int(object node) => checked((int)(long)node);

        static byte[] Bytes(object node)
        {
            var list = (List<object>)node;
            var bytes = new byte[list.Count];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = checked((byte)(long)list[i]);
            return bytes;
        }

        // Lowercase hex written here, not with the code under test.
        static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        static string ShowBytes(byte[] bytes) => "[" + Hex(bytes) + "]";

        static List<object> Strings(List<string> parts)
        {
            var list = new List<object>();
            foreach (string p in parts) list.Add(p);
            return list;
        }

        static List<object> Texts(object node)
        {
            var list = new List<object>();
            foreach (object t in (List<object>)node) list.Add(Goldens.Text(t));
            return list;
        }

        [Test]
        public void StringGoldenSectionsAreAllKnown()
        {
            if (stringGolden == null) stringGolden = Goldens.Load("string.json");
            var known = new HashSet<string>(StringComparer.Ordinal) { "about", "godot", "pin", "maker" };
            known.UnionWith(CheckedSections);
            known.UnionWith(DeferredSections);
            long rows = 0;
            foreach (var kv in stringGolden)
            {
                Assert.That(known.Contains(kv.Key), "string.json has a section this test does not know: " + kv.Key);
                if (kv.Value is List<object> list) rows += list.Count;
            }
            Assert.That(rows, Is.EqualTo(Goldens.IndexCount("string.json")));
        }

        [Test]
        public void TextsMatchGodot()
        {
            var bad = new Mismatches("string.json texts");
            List<object> rows = Section("texts");
            foreach (Dictionary<string, object> row in rows)
            {
                string t = Goldens.Text(row["t"]);
                string label = Goldens.Quote(t);
                bad.Value(label, "length", (long)row["length"], (long)GStr.Length(t));
                bad.Value(label, "hash", (long)row["hash"], (long)GStr.Hash(t));
                bad.Text(label, "sha256", (string)row["sha256"], GStr.Sha256Text(t));
                bad.Text(label, "md5", (string)row["md5"], GStr.Md5Text(t));
                bad.Text(label, "sha256_buffer", (string)row["sha256_buffer"], Hex(GStr.Sha256Buffer(t)));
                bad.Text(label, "utf8", (string)row["utf8"], Hex(GStr.Utf8(t)));
                bad.Text(label, "upper", Goldens.Text(row["upper"]), GStr.ToUpper(t));
                bad.Text(label, "lower", Goldens.Text(row["lower"]), GStr.ToLower(t));
                bad.Log(label, "log", new List<string>(), log.TakeProblems());
            }
            bad.AssertNone(rows.Count);
        }

        // The one code point a text is, -1 when it is not one.
        static int Single(string s)
        {
            if (s.Length == 1 && !char.IsSurrogate(s[0])) return s[0];
            if (s.Length == 2 && char.IsSurrogatePair(s[0], s[1])) return char.ConvertToUtf32(s[0], s[1]);
            return -1;
        }

        [Test]
        public void CaseTablesMatchGodotForEveryCodePoint()
        {
            Dictionary<string, object> golden = Goldens.Load("case_table.json");
            var upper = new Dictionary<int, int>();
            var lower = new Dictionary<int, int>();
            foreach (List<object> pair in (List<object>)golden["upper"]) upper.Add(Int(pair[0]), Int(pair[1]));
            foreach (List<object> pair in (List<object>)golden["lower"]) lower.Add(Int(pair[0]), Int(pair[1]));
            Assert.That(upper.Count + lower.Count, Is.EqualTo(Goldens.IndexCount("case_table.json")));
            var bad = new Mismatches("case_table.json");
            int changed = 0;
            for (int cp = 1; cp <= 0x10FFFF; cp++)
            {
                if (cp >= 0xD800 && cp <= 0xDFFF) continue;
                string s = cp < 0x10000 ? ((char)cp).ToString() : char.ConvertFromUtf32(cp);
                int up = upper.TryGetValue(cp, out int u) ? u : cp;
                int low = lower.TryGetValue(cp, out int l) ? l : cp;
                int gotUp = Single(GStr.ToUpper(s)), gotLow = Single(GStr.ToLower(s));
                if (gotUp != up) bad.Add("U+" + cp.ToString("X4", CultureInfo.InvariantCulture), "upper", I(up), I(gotUp));
                if (gotLow != low) bad.Add("U+" + cp.ToString("X4", CultureInfo.InvariantCulture), "lower", I(low), I(gotLow));
                if (up != cp) changed++;
                if (low != cp) changed++;
            }
            Assert.That(changed, Is.EqualTo(upper.Count + lower.Count));
            bad.AssertNone(changed);
            // Whole texts: unchanged ones come back as they are, mapped ones in place, pairs kept together.
            Assert.That(GStr.ToUpper("a\U00010428b\u00DF"), Is.EqualTo("A\U00010400B\u00DF"));
            Assert.That(GStr.ToLower("\U00010400X\uD800y"), Is.EqualTo("\U00010428x\uD800y"));
            Assert.That(GStr.ToUpper(null), Is.EqualTo(""));
            Assert.That(log.TakeProblems(), Is.Empty);
        }

        [Test]
        public void PaddingMatchesGodot()
        {
            var bad = new Mismatches("string.json padding");
            int count = 0;
            foreach (List<object> row in Section("pad_zeros"))
            {
                string t = Goldens.Text(row[0]);
                int n = Int(row[1]);
                bad.Text(Goldens.Quote(t) + " " + I(n), "pad_zeros", Goldens.Text(row[2]), GStr.PadZeros(t, n));
                count++;
            }
            foreach (List<object> row in Section("pad_decimals"))
            {
                string t = Goldens.Text(row[0]);
                int n = Int(row[1]);
                bad.Text(Goldens.Quote(t) + " " + I(n), "pad_decimals", Goldens.Text(row[2]), GStr.PadDecimals(t, n));
                count++;
            }
            foreach (List<object> row in Section("lpad_rpad"))
            {
                string t = Goldens.Text(row[0]), pad = Goldens.Text(row[2]);
                int n = Int(row[1]);
                string label = Goldens.Quote(t) + " " + I(n) + " " + Goldens.Quote(pad);
                bad.Text(label, "lpad", Goldens.Text(row[3]), GStr.Lpad(t, n, pad));
                bad.Text(label, "rpad", Goldens.Text(row[4]), GStr.Rpad(t, n, pad));
                count++;
            }
            bad.Log("padding", "log", new List<string>(), log.TakeProblems());
            bad.AssertNone(count);
        }

        [Test]
        public void StripSplitAndSubstringsMatchGodot()
        {
            var bad = new Mismatches("string.json strip / split / substr");
            int count = 0;
            foreach (List<object> row in Section("strip_edges"))
            {
                string t = Goldens.Text(row[0]);
                string label = Goldens.Quote(t);
                bad.Text(label, "both", Goldens.Text(row[1]), GStr.StripEdges(t));
                bad.Text(label, "left", Goldens.Text(row[2]), GStr.StripEdges(t, true, false));
                bad.Text(label, "right", Goldens.Text(row[3]), GStr.StripEdges(t, false, true));
                bad.Text(label, "neither", Goldens.Text(row[4]), GStr.StripEdges(t, false, false));
                count++;
            }
            foreach (List<object> row in Section("split"))
            {
                string t = Goldens.Text(row[0]), delimiter = Goldens.Text(row[1]);
                bool allowEmpty = (bool)row[2];
                int maxsplit = Int(row[3]);
                string label = Goldens.Quote(t) + " by " + Goldens.Quote(delimiter) + (allowEmpty ? " allow_empty" : "") +
                               " maxsplit " + I(maxsplit);
                bad.Value(label, "parts", Texts(row[4]), Strings(GStr.Split(t, delimiter, allowEmpty, maxsplit)));
                bad.Log(label, "log", Goldens.Log(row[5]), log.TakeProblems());
                count++;
            }
            foreach (List<object> row in Section("substr"))
            {
                string t = Goldens.Text(row[0]);
                int from = Int(row[1]), len = Int(row[2]);
                string label = Goldens.Quote(t) + " " + I(from) + " " + I(len);
                bad.Text(label, "substr", Goldens.Text(row[3]), GStr.Substr(t, from, len));
                bad.Log(label, "log", Goldens.Log(row[4]), log.TakeProblems());
                count++;
            }
            foreach (List<object> row in Section("left_right"))
            {
                string t = Goldens.Text(row[0]);
                int n = Int(row[1]);
                string label = Goldens.Quote(t) + " " + I(n);
                bad.Text(label, "left", Goldens.Text(row[2]), GStr.Left(t, n));
                bad.Text(label, "right", Goldens.Text(row[3]), GStr.Right(t, n));
                count++;
            }
            bad.Log("strip / split / substr", "log", new List<string>(), log.TakeProblems());
            bad.AssertNone(count);
            // Length and Substr count code points: an emoji is one.
            Assert.That(GStr.Length("a\U0001F600b"), Is.EqualTo(3));
            Assert.That(GStr.Substr("a\U0001F600b", 1, 1), Is.EqualTo("\U0001F600"));
            Assert.That(GStr.Length(null), Is.EqualTo(0));
            Assert.That(GStr.Split(null, ","), Is.EqualTo(new List<string> { "" }));
        }

        [Test]
        public void BytesMatchGodot()
        {
            var bad = new Mismatches("string.json bytes");
            int count = 0;
            foreach (List<object> row in Section("hex_encode"))
            {
                byte[] b = Bytes(row[0]);
                bad.Text(ShowBytes(b), "hex_encode", Goldens.Text(row[1]), GStr.HexEncode(b));
                count++;
            }
            foreach (List<object> row in Section("hex_decode"))
            {
                string t = Goldens.Text(row[0]);
                bad.Text(Goldens.Quote(t), "hex_decode", Hex(Bytes(row[1])), Hex(GStr.HexDecode(t)));
                bad.Log(Goldens.Quote(t), "log", Goldens.Log(row[2]), log.TakeProblems());
                count++;
            }
            foreach (List<object> row in Section("base64_encode"))
            {
                byte[] b = Bytes(row[0]);
                bad.Text(ShowBytes(b), "base64_encode", Goldens.Text(row[1]), GStr.Base64(b));
                count++;
            }
            foreach (string section in new[] { "base64_decode", "base64_fuzz" })
            {
                foreach (List<object> row in Section(section))
                {
                    string t = Goldens.Text(row[0]);
                    bad.Text(Goldens.Quote(t), section, Hex(Bytes(row[1])), Hex(GStr.FromBase64(t)));
                    bad.Log(Goldens.Quote(t), section + " log", Goldens.Log(row[2]), log.TakeProblems());
                    count++;
                }
            }
            foreach (string section in new[] { "utf8_decode", "utf8_fuzz" })
            {
                foreach (List<object> row in Section(section))
                {
                    byte[] b = Bytes(row[0]);
                    bad.Text(ShowBytes(b), section, Goldens.Text(row[1]), GStr.FromUtf8(b));
                    bad.Log(ShowBytes(b), section + " log", Goldens.Log(row[2]), log.TakeProblems());
                    count++;
                }
            }
            bad.AssertNone(count);
            // A lone UTF-16 surrogate (no Godot String holds one) is U+FFFD wherever its value matters.
            Assert.That(Hex(GStr.Utf8("a\uD800")), Is.EqualTo("61efbfbd"));
            Assert.That(GStr.Hash("\uDC00"), Is.EqualTo(GStr.Hash("\uFFFD")));
            Assert.That(GStr.FromBase64(null), Is.Empty);
            Assert.That(GStr.FromUtf8(null), Is.EqualTo(""));
            Assert.That(log.TakeProblems(), Is.Empty);
        }

        [Test]
        public void EscapesAndCharactersMatchGodot()
        {
            var bad = new Mismatches("string.json escapes / characters");
            int count = 0;
            foreach (List<object> row in Section("c_escape_json_escape"))
            {
                string t = Goldens.Text(row[0]);
                bad.Text(Goldens.Quote(t), "c_escape", Goldens.Text(row[1]), GStr.CEscape(t));
                bad.Text(Goldens.Quote(t), "json_escape", Goldens.Text(row[2]), GStr.JsonEscape(t));
                count++;
            }
            foreach (List<object> row in Section("uri_encode"))
            {
                string t = Goldens.Text(row[0]);
                bad.Text(Goldens.Quote(t), "uri_encode", Goldens.Text(row[1]), GStr.UriEncode(t));
                count++;
            }
            foreach (List<object> row in Section("chr"))
            {
                long code = (long)row[0];
                string c = GStr.Chr(code);
                bad.Text(I(code), "chr", Goldens.Text(row[1]), c);
                bad.Value(I(code), "length", (long)row[2], (long)GStr.Length(c));
                bad.Value(I(code), "unicode_at(0)", (long)row[3], (long)GStr.UnicodeAt(c, 0));
                count++;
            }
            foreach (List<object> row in Section("unicode_at"))
            {
                string t = Goldens.Text(row[0]);
                int index = Int(row[1]);
                string label = Goldens.Quote(t) + " " + I(index);
                bad.Value(label, "unicode_at", (long)row[2], (long)GStr.UnicodeAt(t, index));
                bad.Log(label, "log", Goldens.Log(row[3]), log.TakeProblems());
                count++;
            }
            bad.Log("escapes", "log", new List<string>(), log.TakeProblems());
            bad.AssertNone(count);
        }

        // --- the % operator -------------------------------------------------------------------------------------

        // A format.json "vector" argument: a value, or ["v2", [x, y]] / ["v3", [x, y, z]] (float32s as float bits).
        static object VectorArg(object node)
        {
            var v = (List<object>)node;
            string kind = (string)v[0];
            if (kind != "v2" && kind != "v3") return Goldens.Value(node);
            var c = (List<object>)v[1];
            float x = (float)Goldens.Bits(c[0]), y = (float)Goldens.Bits(c[1]);
            return kind == "v2" ? (object)new GVec2(x, y) : new GVec3(x, y, (float)Goldens.Bits(c[2]));
        }

        static string ShowArg(object v)
        {
            switch (v)
            {
                case GVec2 a: return "Vector2(" + Goldens.Show((double)a.x) + ", " + Goldens.Show((double)a.y) + ")";
                case GVec3 b: return "Vector3(" + Goldens.Show((double)b.x) + ", " + Goldens.Show((double)b.y) + ", " + Goldens.Show((double)b.z) + ")";
                default: return Goldens.Show(v);
            }
        }

        // Format against a golden: out is the text, or null when Godot stopped with an error (the last log line).
        void CheckFormat(Mismatches bad, string label, Func<string> format, object outNode, object logNode)
        {
            string got;
            string error = null;
            try
            {
                got = format();
            }
            catch (InvalidOperationException e)
            {
                got = null;
                error = e.Message;
            }
            List<string> problems = log.TakeProblems();
            if (error != null) problems.Add(error);
            if (outNode == null) bad.Value(label, "out", null, got);
            else bad.Text(label, "out", Goldens.Text(outNode), got);
            bad.Log(label, "log", Goldens.Log(logNode), problems);
        }

        [Test]
        public void FormatMatchesGodot()
        {
            Dictionary<string, object> golden = Goldens.Load("format.json");
            var bad = new Mismatches("format.json");
            int count = 0;
            foreach (Dictionary<string, object> row in (List<object>)golden["cases"])
            {
                string fmt = Goldens.Text(row["fmt"]);
                object[] args = ((List<object>)Goldens.Value(row["args"])).ToArray();
                CheckFormat(bad, Goldens.Quote(fmt) + " % " + Goldens.Show(new List<object>(args)), () => GStr.Format(fmt, args),
                    row["out"], row["log"]);
                count++;
            }
            foreach (Dictionary<string, object> row in (List<object>)golden["single"])
            {
                // fmt % value, the value not an Array: params puts the one value in the array.
                string fmt = Goldens.Text(row["fmt"]);
                object arg = Goldens.Value(row["arg"]);
                CheckFormat(bad, Goldens.Quote(fmt) + " % " + Goldens.Show(arg), () => GStr.Format(fmt, arg), row["out"], row["log"]);
                if (arg == null) CheckFormat(bad, Goldens.Quote(fmt) + " % null (literal)", () => GStr.Format(fmt, null), row["out"], row["log"]);
                count++;
            }
            foreach (Dictionary<string, object> row in (List<object>)golden["vector"])
            {
                string fmt = Goldens.Text(row["fmt"]);
                var args = new List<object>();
                foreach (object a in (List<object>)row["args"]) args.Add(VectorArg(a));
                string shown = string.Join(", ", args.ConvertAll(ShowArg));
                CheckFormat(bad, Goldens.Quote(fmt) + " % [" + shown + "]", () => GStr.Format(fmt, args.ToArray()), row["out"], row["log"]);
                count++;
            }
            Assert.That(count, Is.EqualTo(Goldens.IndexCount("format.json")));
            bad.AssertNone(count);
        }

        [Test]
        public void FloatTextFormatsAndNumMatchGodotForEveryDouble()
        {
            Dictionary<string, object> file = Goldens.Load("float_text.json");
            var formats = new List<string>();
            foreach (object f in (List<object>)file["fmt_formats"]) formats.Add(Goldens.Text(f));
            var decimals = new List<int>();
            foreach (object d in (List<object>)file["num_decimals"]) decimals.Add(Int(d));
            var bad = new Mismatches("float_text.json formats");
            var rows = (List<object>)file["cases"];
            foreach (Dictionary<string, object> row in rows)
            {
                double x = Goldens.Bits(row["x"]);
                string label = (string)row["label"] + " (0x" + (string)row["x"] + ")";
                var fmt = (List<object>)row["fmt"];
                for (int i = 0; i < formats.Count; i++) CheckFormat(bad, label + " " + formats[i], () => GStr.Format(formats[i], x), fmt[i], new List<object>());
                if (row.TryGetValue("fmt_d", out object fmtD) && fmtD != null) CheckFormat(bad, label + " %d", () => GStr.Format("%d", x), fmtD, new List<object>());
                bad.Text(label, "num", Goldens.Text(row["num"]), GStr.Num(x));
                var numD = (List<object>)row["num_d"];
                for (int i = 0; i < decimals.Count; i++) bad.Text(label, "num_d " + I(decimals[i]), Goldens.Text(numD[i]), GStr.Num(x, decimals[i]));
            }
            bad.AssertNone(rows.Count);
        }

        [Test]
        public void NumberTextsAreValidOrNotAsInGodot()
        {
            var bad = new Mismatches("text_number.json validity and hex");
            List<Dictionary<string, object>> rows = Goldens.Rows("text_number.json", "cases");
            foreach (var row in rows)
            {
                string t = Goldens.Text(row["t"]);
                string label = Goldens.Quote(t);
                bad.Bits(label, "to_float", Goldens.Bits(row["to_float"]), GStr.ToFloat(t));
                bad.Value(label, "to_int", Goldens.I64(row["to_int"]), GStr.ToInt(t));
                bad.Log(label, "log", Goldens.Log(row["log"]), log.TakeProblems());
                bad.Value(label, "valid_float", (bool)row["valid_float"], GStr.IsValidFloat(t));
                bad.Value(label, "valid_int", (bool)row["valid_int"], GStr.IsValidInt(t));
                bad.Value(label, "valid_hex", (bool)row["valid_hex"], GStr.IsValidHexNumber(t));
                bad.Value(label, "valid_hex_prefix", (bool)row["valid_hex_prefix"], GStr.IsValidHexNumber(t, true));
                bad.Value(label, "hex_to_int", Goldens.I64(row["hex_to_int"]), GStr.HexToInt(t));
                bad.Log(label, "hex_log", Goldens.Log(row["hex_log"]), log.TakeProblems());
            }
            Assert.That(rows.Count, Is.EqualTo(Goldens.IndexCount("text_number.json")));
            bad.AssertNone(rows.Count);
        }
    }
}
