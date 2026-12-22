// Foundation lane, tests only: Goldens/Rules/*.json, which Goldens/Rules/make_rules.gd writes with the Godot game's
// own scripts/room_rules.gd, scripts/team_referee.gd, scripts/round_rules.gd, scripts/secure_num.gd (with the Guard
// autoload), scripts/arena.gd (with team_arena.gd) and scripts/bot.gd at the pin (Godot 4.7.2; secure_num.gd caught
// up to 4469e3c: make_rules.gd's CAUGHT_UP and index.json's caught_up), for RoomRulesGoldenTests,
// TeamRefereeGoldenTests, RoundRulesGoldenTests, RoundRulesTests, SecureNumGoldenTests, ArenaRulesGoldenTests and
// BotRulesGoldenTests: where they are; a strict JSON reader of its own (these tests never read what they expect with
// GodotJson, which RoomRules.Parse uses); make_rules.gd's encoding (texts, float bits, int64 strings, values,
// vectors and rects) decoded to the port's C# values; Godot's log entries as the lines the port's ILog gets; exact
// comparisons; and a list of mismatches that names each one.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    internal static class RulesGolden
    {
        static string folder;
        static readonly Dictionary<string, Dictionary<string, object>> Files =
            new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);

        /// LoneWolfArena/Unity/Goldens/Rules: the first folder up from the working folder (the project folder in
        /// Unity), the test assembly's folder (its bin folder under dotnet) or the app's own folder that has it.
        public static string Folder => folder ?? (folder = FindFolder());

        static string FindFolder()
        {
            var starts = new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory, AppContext.BaseDirectory };
            foreach (string start in starts)
            {
                if (string.IsNullOrEmpty(start))
                    continue;
                for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    string candidate = Path.Combine(dir.FullName, "Goldens", "Rules");
                    if (File.Exists(Path.Combine(candidate, "index.json")))
                        return candidate;
                }
            }
            throw new FileNotFoundException("Goldens/Rules/index.json is not above the working folder or the test folder");
        }

        /// A golden file's top object (read once a run: room_rules.json is 430 KB).
        public static Dictionary<string, object> Load(string name)
        {
            lock (Files)
            {
                if (!Files.TryGetValue(name, out var top))
                {
                    string text = File.ReadAllText(Path.Combine(Folder, name), new UTF8Encoding(false, true));
                    top = (Dictionary<string, object>)RulesJson.Parse(text);
                    Files[name] = top;
                }
                return top;
            }
        }

        /// The rows of a section, each a list ([in, out, log] and so on).
        public static List<List<object>> Rows(string name, string section)
        {
            var rows = new List<List<object>>();
            foreach (object row in (List<object>)Load(name)[section])
                rows.Add((List<object>)row);
            return rows;
        }

        /// index.json's row count for a file (every section together).
        public static long IndexCount(string name)
        {
            foreach (object row in (List<object>)Load("index.json")["files"])
            {
                var pair = (List<object>)row;
                if ((string)pair[0] == name)
                    return (long)pair[1];
            }
            throw new KeyNotFoundException(name + " is not in Goldens/Rules/index.json");
        }

        /// The signs of the zeros that argument `column` of a section holds over all its rows: "+" (0.0 only), "-"
        /// (-0.0 only), "+-" (both) or "" (none), counting floats and the components of vectors and rects, in arrays
        /// and dictionaries too. GDScript makes one constant of the literals of a function that compare equal, 0.0
        /// and -0.0 among them (whichever comes first), so a golden can lose one of the two without a word:
        /// make_rules.gd builds -0.0 at run time (_f64), and the golden tests check here that both arrived.
        public static string ZeroSigns(string name, string section, int column)
        {
            bool plus = false, minus = false;
            foreach (List<object> row in Rows(name, section))
                ZeroSigns(row[column], ref plus, ref minus);
            return (plus ? "+" : "") + (minus ? "-" : "");
        }

        static void ZeroSigns(object node, ref bool plus, ref bool minus)
        {
            var v = (List<object>)node;
            switch ((string)v[0])
            {
                case "float":
                    ZeroSign((string)v[1], ref plus, ref minus);
                    break;
                case "v2":
                case "v3":
                case "rect2":
                    foreach (object c in (List<object>)v[1])
                        ZeroSign((string)c, ref plus, ref minus);
                    break;
                case "arr":
                    foreach (object item in (List<object>)v[1])
                        ZeroSigns(item, ref plus, ref minus);
                    break;
                case "dict":
                    foreach (object pair in (List<object>)v[1])
                    {
                        var kv = (List<object>)pair;
                        ZeroSigns(kv[0], ref plus, ref minus);
                        ZeroSigns(kv[1], ref plus, ref minus);
                    }
                    break;
            }
        }

        static void ZeroSign(string bits, ref bool plus, ref bool minus)
        {
            plus |= bits == "0000000000000000";
            minus |= bits == "8000000000000000";
        }

        // --- the encoding (make_rules.gd's header) ---------------------------------------------------------------

        /// A text: "abc", or {"u": [code points]}.
        public static string Text(object node)
        {
            if (node is string s)
                return s;
            var sb = new StringBuilder();
            foreach (object cp in (List<object>)((Dictionary<string, object>)node)["u"])
            {
                int c = checked((int)(long)cp);
                if (c >= 0xD800 && c <= 0xDFFF)
                    sb.Append((char)c);
                else
                    sb.Append(char.ConvertFromUtf32(c));
            }
            return sb.ToString();
        }

        /// A double from its IEEE-754 bits, 16 hex digits.
        public static double Bits(object node)
        {
            ulong bits = ulong.Parse((string)node, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            return BitConverter.Int64BitsToDouble(unchecked((long)bits));
        }

        public static string BitsOf(double x) =>
            unchecked((ulong)BitConverter.DoubleToInt64Bits(x)).ToString("x16", CultureInfo.InvariantCulture);

        /// An int64 written as a decimal string.
        public static long I64(object node) =>
            long.Parse((string)node, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        /// A value: ["nil"] ["bool", b] ["int", "n"] ["float", "bits"] ["str", text] ["arr", [...]], ["dict",
        /// [[key, value]...]] (string keys, in Godot's order), ["v2", [x, y]], ["v3", [x, y, z]] and ["rect2",
        /// [position x, position y, size x, size y]] (float32 components as double bits) as the port's C# values:
        /// null, bool, long, double, string, List&lt;object&gt;, GDict, GVec2, GVec3 and GRect2.
        public static object Value(object node)
        {
            var v = (List<object>)node;
            switch ((string)v[0])
            {
                case "nil": return null;
                case "bool": return (bool)v[1];
                case "int": return I64(v[1]);
                case "float": return Bits(v[1]);
                case "str": return Text(v[1]);
                case "arr":
                {
                    var list = new List<object>();
                    foreach (object item in (List<object>)v[1])
                        list.Add(Value(item));
                    return list;
                }
                case "dict":
                {
                    var d = new GDict();
                    foreach (object pair in (List<object>)v[1])
                    {
                        var kv = (List<object>)pair;
                        if (!(Value(kv[0]) is string key))
                            throw new NotSupportedException("a GDict key that is not a String");
                        d[key] = Value(kv[1]);
                    }
                    return d;
                }
                case "v2":
                {
                    float[] c = Floats(v[1], 2);
                    return new GVec2(c[0], c[1]);
                }
                case "v3":
                {
                    float[] c = Floats(v[1], 3);
                    return new GVec3(c[0], c[1], c[2]);
                }
                case "rect2":
                {
                    float[] c = Floats(v[1], 4);
                    return new GRect2(c[0], c[1], c[2], c[3]);
                }
                default:
                    throw new NotSupportedException("the golden value kind " + (string)v[0]);
            }
        }

        /// `count` float32 components, each the bits of the double that holds it exactly (refused otherwise: a
        /// golden that held a value float32 cannot would be a broken golden).
        static float[] Floats(object node, int count)
        {
            var bits = (List<object>)node;
            if (bits.Count != count)
                throw new FormatException("a vector or rect of " + bits.Count.ToString(CultureInfo.InvariantCulture) + " components");
            var c = new float[count];
            for (int i = 0; i < count; i++)
            {
                double d = Bits(bits[i]);
                c[i] = (float)d;
                if (!double.IsNaN(d) && (double)c[i] != d)
                    throw new FormatException("a component that is not a float32: " + (string)bits[i]);
            }
            return c;
        }

        /// What the port's ILog gets for a case's log (RulesLog's lines): a GDScript runtime error
        /// ["script", text, function, line] as Godot prints it, "SCRIPT ERROR: <text>" and "          at:
        /// <function> (<file>:<line>)" (`file` the script's res:// path), an engine error ["error", text] and a
        /// warning ["warning", text] as their messages.
        public static List<string> Log(object node, string file)
        {
            var lines = new List<string>();
            foreach (object entry in (List<object>)node)
            {
                var e = (List<object>)entry;
                switch ((string)e[0])
                {
                    case "script":
                        lines.Add("error: SCRIPT ERROR: " + Text(e[1]) + "\n          at: " + Text(e[2]) + " (" + file + ":" +
                                  ((long)e[3]).ToString(CultureInfo.InvariantCulture) + ")");
                        break;
                    case "error":
                        lines.Add("error: " + Text(e[1]));
                        break;
                    case "warning":
                        lines.Add("warn: " + Text(e[1]));
                        break;
                    default:
                        throw new NotSupportedException("the golden log entry kind " + (string)e[0]);
                }
            }
            return lines;
        }

        // --- exact comparison --------------------------------------------------------------------------------------

        /// The same C# value: the same type (long is not double), floats bit for bit (any NaN matches a NaN), the
        /// float32 components of vectors and rects alike, lists item for item, dictionaries key for key in the same
        /// order.
        public static bool Same(object expected, object actual)
        {
            if (expected == null || actual == null)
                return expected == null && actual == null;
            if (expected.GetType() != actual.GetType())
                return false;
            switch (expected)
            {
                case double x:
                    double y = (double)actual;
                    return double.IsNaN(x) ? double.IsNaN(y) : BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y);
                case List<object> a:
                {
                    var b = (List<object>)actual;
                    if (a.Count != b.Count)
                        return false;
                    for (int i = 0; i < a.Count; i++)
                    {
                        if (!Same(a[i], b[i]))
                            return false;
                    }
                    return true;
                }
                case GDict a:
                {
                    var b = (GDict)actual;
                    List<string> ka = a.Keys(), kb = b.Keys();
                    if (ka.Count != kb.Count)
                        return false;
                    for (int i = 0; i < ka.Count; i++)
                    {
                        if (!string.Equals(ka[i], kb[i], StringComparison.Ordinal) || !Same(a[ka[i]], b[kb[i]]))
                            return false;
                    }
                    return true;
                }
                case string s:
                    return string.Equals(s, (string)actual, StringComparison.Ordinal);
                case GVec2 a:
                {
                    var b = (GVec2)actual;
                    return SameFloat(a.x, b.x) && SameFloat(a.y, b.y);
                }
                case GVec3 a:
                {
                    var b = (GVec3)actual;
                    return SameFloat(a.x, b.x) && SameFloat(a.y, b.y) && SameFloat(a.z, b.z);
                }
                case GRect2 a:
                {
                    var b = (GRect2)actual;
                    return Same(a.position, b.position) && Same(a.size, b.size);
                }
                default:
                    return expected.Equals(actual);
            }
        }

        /// Two float32 values bit for bit (any NaN matches a NaN): 0.0 is not -0.0 here.
        public static bool SameFloat(float x, float y) =>
            float.IsNaN(x) ? float.IsNaN(y) : BitConverter.SingleToInt32Bits(x) == BitConverter.SingleToInt32Bits(y);

        /// A value for a failure message, independent of the code under test: strings quoted with \u escapes for
        /// anything not printable ASCII, floats with their bits, longs with an L.
        public static string Show(object v)
        {
            var sb = new StringBuilder();
            AppendShow(sb, v);
            return sb.ToString();
        }

        static void AppendShow(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null:
                    sb.Append("null");
                    break;
                case bool b:
                    sb.Append(b ? "true" : "false");
                    break;
                case long l:
                    sb.Append(l.ToString(CultureInfo.InvariantCulture)).Append('L');
                    break;
                case double d:
                    sb.Append(d.ToString("R", CultureInfo.InvariantCulture)).Append("(0x").Append(BitsOf(d)).Append(')');
                    break;
                case float f:
                    sb.Append(f.ToString("R", CultureInfo.InvariantCulture)).Append("f(0x")
                        .Append(BitConverter.SingleToInt32Bits(f).ToString("x8", CultureInfo.InvariantCulture)).Append(')');
                    break;
                case GVec2 v2:
                    sb.Append("Vector2(");
                    AppendShow(sb, v2.x);
                    sb.Append(", ");
                    AppendShow(sb, v2.y);
                    sb.Append(')');
                    break;
                case GVec3 v3:
                    sb.Append("Vector3(");
                    AppendShow(sb, v3.x);
                    sb.Append(", ");
                    AppendShow(sb, v3.y);
                    sb.Append(", ");
                    AppendShow(sb, v3.z);
                    sb.Append(')');
                    break;
                case GRect2 rect:
                    sb.Append("Rect2(");
                    AppendShow(sb, rect.position);
                    sb.Append(", ");
                    AppendShow(sb, rect.size);
                    sb.Append(')');
                    break;
                case string s:
                    Quote(sb, s);
                    break;
                case GDict d:
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in d)
                    {
                        if (!first)
                            sb.Append(", ");
                        first = false;
                        Quote(sb, kv.Key);
                        sb.Append(": ");
                        AppendShow(sb, kv.Value);
                    }
                    sb.Append('}');
                    break;
                }
                case IList list:
                {
                    sb.Append('[');
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0)
                            sb.Append(", ");
                        AppendShow(sb, list[i]);
                    }
                    sb.Append(']');
                    break;
                }
                default:
                    sb.Append(v.GetType().Name).Append(' ').Append(Convert.ToString(v, CultureInfo.InvariantCulture));
                    break;
            }
        }

        public static string Quote(string s)
        {
            var sb = new StringBuilder();
            Quote(sb, s);
            return sb.ToString();
        }

        static void Quote(StringBuilder sb, string s)
        {
            if (s == null)
            {
                sb.Append("(null string)");
                return;
            }
            sb.Append('"');
            int shown = 0;
            foreach (char c in s)
            {
                if (++shown > 300)
                {
                    sb.Append("...(").Append(s.Length.ToString(CultureInfo.InvariantCulture)).Append(" chars)");
                    break;
                }
                if (c == '"' || c == '\\')
                    sb.Append('\\').Append(c);
                else if (c >= 0x20 && c < 0x7F)
                    sb.Append(c);
                else
                    sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            sb.Append('"');
        }
    }

    /// The game's log for the tests: every warning and error the code under test reports, in order, as
    /// "warn: <text>" / "error: <text>" (RulesGolden.Log's lines); Take() hands them over and starts again.
    internal sealed class RulesLog : ILog
    {
        readonly List<string> lines = new List<string>();

        public void Print(string line)
        {
        }

        public void Warn(string line) => lines.Add("warn: " + line);

        public void Error(string line) => lines.Add("error: " + line);

        public List<string> Take()
        {
            var taken = new List<string>(lines);
            lines.Clear();
            return taken;
        }
    }

    /// The mismatches of one golden file: each names the case and the field, and the test fails with all of them.
    internal sealed class RulesMismatches
    {
        readonly string file;
        readonly List<string> lines = new List<string>();
        int count;

        public RulesMismatches(string file)
        {
            this.file = file;
        }

        public int Count => count;

        public void Add(string label, string field, string expected, string actual)
        {
            count++;
            if (lines.Count < 40)
                lines.Add(label + " / " + field + ": Godot " + expected + ", port " + actual);
        }

        public void Value(string label, string field, object expected, object actual)
        {
            if (!RulesGolden.Same(expected, actual))
                Add(label, field, RulesGolden.Show(expected), RulesGolden.Show(actual));
        }

        /// A value that comes out of a function of the C library: the golden's bit for bit, or, where that library
        /// itself gives the function another last digit (`differs`), a step or two beside it (LibraryDigits).
        public void FromLibrary(string label, string field, double expected, double actual, bool differs)
        {
            if (!LibraryDigits.Passes(expected, actual, differs))
                Add(label, field, RulesGolden.Show(expected), RulesGolden.Show(actual));
        }

        public void Log(string label, IList<string> expected, IList<string> actual)
        {
            bool same = expected.Count == actual.Count;
            for (int i = 0; same && i < expected.Count; i++)
                same = string.Equals(expected[i], actual[i], StringComparison.Ordinal);
            if (!same)
                Add(label, "log", RulesGolden.Show(new List<object>(expected)), RulesGolden.Show(new List<object>(actual)));
        }

        /// Fails with every mismatch (the first 40 shown) unless there are none; `casesChecked` must be the
        /// section's whole row count.
        public void AssertNone(int casesChecked, int casesInGolden)
        {
            Assert.That(casesChecked, Is.GreaterThan(0), file + ": no case was checked");
            Assert.That(casesChecked, Is.EqualTo(casesInGolden), file + ": cases checked");
            if (count > 0)
                Assert.Fail(file + ": " + count.ToString(CultureInfo.InvariantCulture) + " mismatches of " +
                            casesChecked.ToString(CultureInfo.InvariantCulture) + " cases:\n" + string.Join("\n", lines));
        }
    }

    /// A small strict JSON reader for the golden files only: objects become Dictionary&lt;string, object&gt; (keys
    /// once each), arrays List&lt;object&gt;, numbers long (the goldens hold only whole numbers there: floats and
    /// int64 values are strings), plus string, bool and null.
    internal static class RulesJson
    {
        public static object Parse(string text)
        {
            int at = 0;
            object value = ReadValue(text, ref at, 0);
            SkipBlanks(text, ref at);
            if (at != text.Length)
                throw Bad(text, at, "text after the value");
            return value;
        }

        static object ReadValue(string s, ref int at, int depth)
        {
            if (depth > 4000)
                throw Bad(s, at, "nested too deep");
            SkipBlanks(s, ref at);
            if (at >= s.Length)
                throw Bad(s, at, "a value is missing");
            char c = s[at];
            switch (c)
            {
                case '{':
                {
                    at++;
                    var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                    SkipBlanks(s, ref at);
                    if (Peek(s, at) == '}')
                    {
                        at++;
                        return obj;
                    }
                    while (true)
                    {
                        SkipBlanks(s, ref at);
                        if (Peek(s, at) != '"')
                            throw Bad(s, at, "a key");
                        string key = ReadString(s, ref at);
                        SkipBlanks(s, ref at);
                        if (Peek(s, at) != ':')
                            throw Bad(s, at, "':'");
                        at++;
                        if (obj.ContainsKey(key))
                            throw Bad(s, at, "the key \"" + key + "\" once");
                        obj[key] = ReadValue(s, ref at, depth + 1);
                        SkipBlanks(s, ref at);
                        char next = Peek(s, at);
                        at++;
                        if (next == '}')
                            return obj;
                        if (next != ',')
                            throw Bad(s, at - 1, "',' or '}'");
                    }
                }
                case '[':
                {
                    at++;
                    var list = new List<object>();
                    SkipBlanks(s, ref at);
                    if (Peek(s, at) == ']')
                    {
                        at++;
                        return list;
                    }
                    while (true)
                    {
                        list.Add(ReadValue(s, ref at, depth + 1));
                        SkipBlanks(s, ref at);
                        char next = Peek(s, at);
                        at++;
                        if (next == ']')
                            return list;
                        if (next != ',')
                            throw Bad(s, at - 1, "',' or ']'");
                    }
                }
                case '"':
                    return ReadString(s, ref at);
                case 't':
                    Word(s, ref at, "true");
                    return true;
                case 'f':
                    Word(s, ref at, "false");
                    return false;
                case 'n':
                    Word(s, ref at, "null");
                    return null;
                default:
                {
                    int from = at;
                    if (c == '-')
                        at++;
                    while (at < s.Length && s[at] >= '0' && s[at] <= '9')
                        at++;
                    if (at == from || (at == from + 1 && c == '-'))
                        throw Bad(s, from, "a value");
                    if (at < s.Length && (s[at] == '.' || s[at] == 'e' || s[at] == 'E'))
                        throw Bad(s, at, "a whole number");
                    return long.Parse(s.Substring(from, at - from), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                }
            }
        }

        static string ReadString(string s, ref int at)
        {
            at++;   // the opening quote
            var sb = new StringBuilder();
            while (true)
            {
                if (at >= s.Length)
                    throw Bad(s, at, "the end of the string");
                char c = s[at++];
                if (c == '"')
                    return sb.ToString();
                if (c < 0x20)
                    throw Bad(s, at - 1, "no raw control character");
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (at >= s.Length)
                    throw Bad(s, at, "an escape");
                char e = s[at++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (at + 4 > s.Length)
                            throw Bad(s, at, "4 hex digits");
                        sb.Append((char)int.Parse(s.Substring(at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                        at += 4;
                        break;
                    default:
                        throw Bad(s, at - 1, "a JSON escape");
                }
            }
        }

        static void Word(string s, ref int at, string word)
        {
            if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0)
                throw Bad(s, at, word);
            at += word.Length;
        }

        static void SkipBlanks(string s, ref int at)
        {
            while (at < s.Length && (s[at] == ' ' || s[at] == '\n' || s[at] == '\r' || s[at] == '\t'))
                at++;
        }

        static char Peek(string s, int at) => at < s.Length ? s[at] : '\0';

        static FormatException Bad(string s, int at, string wanted)
        {
            int line = 1;
            for (int i = 0; i < at && i < s.Length; i++)
            {
                if (s[i] == '\n')
                    line++;
            }
            return new FormatException("golden JSON: expected " + wanted + " at line " + line.ToString(CultureInfo.InvariantCulture));
        }
    }
}
