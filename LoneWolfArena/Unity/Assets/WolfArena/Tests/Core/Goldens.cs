// Goldens/Core/*.json (made by Godot 4.7.2 with Goldens/Core/make_core.gd) for the tests: where they are, the
// encoding make_core.gd's header describes (texts, float bits, int64 strings, values) decoded to the port's C#
// values, exact comparisons (type for type, floats bit for bit) and a list of mismatches that names each one.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    public static class Goldens
    {
        static string folder;

        /// The Goldens/Core folder: found from the test assembly's folder (dotnet) or the current one (Unity: the
        /// project folder) by walking up.
        public static string Folder => folder ?? (folder = FindFolder());

        static string FindFolder()
        {
            var starts = new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
            foreach (string start in starts)
            {
                if (string.IsNullOrEmpty(start)) continue;
                for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
                {
                    string candidate = Path.Combine(dir.FullName, "Goldens", "Core");
                    if (File.Exists(Path.Combine(candidate, "index.json"))) return candidate;
                }
            }
            throw new FileNotFoundException("Goldens/Core/index.json is not above the test folder or the current folder");
        }

        public static Dictionary<string, object> Load(string name)
        {
            string text = File.ReadAllText(Path.Combine(Folder, name), new UTF8Encoding(false, true));
            return (Dictionary<string, object>)MiniJson.Parse(text);
        }

        /// The rows of a section ("cases", "values", ...).
        public static List<Dictionary<string, object>> Rows(string name, string section)
        {
            var rows = new List<Dictionary<string, object>>();
            foreach (object row in (List<object>)Load(name)[section]) rows.Add((Dictionary<string, object>)row);
            return rows;
        }

        /// index.json's row count for a file (every section together).
        public static long IndexCount(string name)
        {
            foreach (object row in (List<object>)Load("index.json")["files"])
            {
                var pair = (List<object>)row;
                if ((string)pair[0] == name) return (long)pair[1];
            }
            throw new KeyNotFoundException(name + " is not in index.json");
        }

        // --- the encoding --------------------------------------------------------------------------------------

        /// A text: "abc", or {"u": [code points]}.
        public static string Text(object node)
        {
            if (node is string s) return s;
            var sb = new StringBuilder();
            foreach (object cp in (List<object>)((Dictionary<string, object>)node)["u"])
            {
                int c = checked((int)(long)cp);
                if (c >= 0xD800 && c <= 0xDFFF) sb.Append((char)c);
                else sb.Append(char.ConvertFromUtf32(c));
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

        /// A value: ["nil"] ["bool", b] ["int", "n"] ["float", "bits"] ["str", text] ["arr", [...]] and
        /// ["dict", [[key, value]...]] (string keys, in Godot's order) as the port's C# values.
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
                    foreach (object item in (List<object>)v[1]) list.Add(Value(item));
                    return list;
                }
                case "dict":
                {
                    var d = new GDict();
                    foreach (object pair in (List<object>)v[1])
                    {
                        var kv = (List<object>)pair;
                        if (!(Value(kv[0]) is string key)) throw new NotSupportedException("a GDict key that is not a String");
                        d[key] = Value(kv[1]);
                    }
                    return d;
                }
                default:
                    throw new NotSupportedException("the golden value kind " + (string)v[0]);
            }
        }

        public static bool IsDepth(object node) => node is List<object> v && v.Count == 2 && (v[0] as string) == "depth";

        public static List<string> Log(object node)
        {
            var log = new List<string>();
            foreach (object line in (List<object>)node) log.Add(Text(line));
            return log;
        }

        /// How many arrays / dictionaries deep a value nests, the first item each time (make_core.gd's
        /// _depth_value).
        public static long Depth(object v)
        {
            long n = 0;
            while (v is List<object> || v is GDict)
            {
                n++;
                if (v is List<object> list)
                {
                    if (list.Count == 0) break;
                    v = list[0];
                }
                else
                {
                    var d = (GDict)v;
                    if (d.Count == 0) break;
                    v = d.Values()[0];
                }
            }
            return n;
        }

        // --- exact comparison ----------------------------------------------------------------------------------

        /// The same C# value: the same type (long is not double), floats bit for bit (any NaN matches a NaN),
        /// lists item for item, dictionaries key for key in the same order.
        public static bool Same(object expected, object actual)
        {
            if (expected == null || actual == null) return expected == null && actual == null;
            if (expected.GetType() != actual.GetType()) return false;
            switch (expected)
            {
                case double x:
                    double y = (double)actual;
                    return double.IsNaN(x) ? double.IsNaN(y) : BitConverter.DoubleToInt64Bits(x) == BitConverter.DoubleToInt64Bits(y);
                case List<object> a:
                {
                    var b = (List<object>)actual;
                    if (a.Count != b.Count) return false;
                    for (int i = 0; i < a.Count; i++)
                    {
                        if (!Same(a[i], b[i])) return false;
                    }
                    return true;
                }
                case GDict a:
                {
                    var b = (GDict)actual;
                    List<string> ka = a.Keys(), kb = b.Keys();
                    if (ka.Count != kb.Count) return false;
                    for (int i = 0; i < ka.Count; i++)
                    {
                        if (!string.Equals(ka[i], kb[i], StringComparison.Ordinal) || !Same(a[ka[i]], b[kb[i]])) return false;
                    }
                    return true;
                }
                case string s:
                    return string.Equals(s, (string)actual, StringComparison.Ordinal);
                default:
                    return expected.Equals(actual);
            }
        }

        /// A value for a failure message, independent of the code under test: strings quoted with \u escapes
        /// for anything not printable ASCII, floats with their bits.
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
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)).Append('L'); break;
                case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)).Append("(0x").Append(BitsOf(d)).Append(')'); break;
                case string s: Quote(sb, s); break;
                case GDict d:
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in d)
                    {
                        if (!first) sb.Append(", ");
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
                        if (i > 0) sb.Append(", ");
                        AppendShow(sb, list[i]);
                    }
                    sb.Append(']');
                    break;
                }
                default: sb.Append(v.GetType().Name).Append(' ').Append(Convert.ToString(v, CultureInfo.InvariantCulture)); break;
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
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c >= 0x20 && c < 0x7F) sb.Append(c);
                else sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            sb.Append('"');
        }
    }

    /// The mismatches of one golden file: each names the case and the field, and the test fails with all of them.
    public sealed class Mismatches
    {
        readonly string file;
        readonly List<string> lines = new List<string>();
        int count;

        public Mismatches(string file)
        {
            this.file = file;
        }

        public int Count => count;

        public void Add(string label, string field, string expected, string actual)
        {
            count++;
            if (lines.Count < 40) lines.Add(label + " / " + field + ": Godot " + expected + ", port " + actual);
        }

        public void Text(string label, string field, string expected, string actual)
        {
            if (!string.Equals(expected, actual, StringComparison.Ordinal)) Add(label, field, Goldens.Quote(expected), Goldens.Quote(actual));
        }

        public void Value(string label, string field, object expected, object actual)
        {
            if (!Goldens.Same(expected, actual)) Add(label, field, Goldens.Show(expected), Goldens.Show(actual));
        }

        public void Bits(string label, string field, double expected, double actual) => Value(label, field, expected, actual);

        /// A value that comes out of a function of the C library: the golden's bit for bit, or, where that library
        /// itself gives the function another last digit (`differs`), a step or two beside it (LibraryDigits).
        public void FromLibrary(string label, string field, double expected, double actual, bool differs)
        {
            if (!LibraryDigits.Passes(expected, actual, differs)) Add(label, field, Goldens.Show(expected), Goldens.Show(actual));
        }

        public void Log(string label, string field, IList<string> expected, IList<string> actual)
        {
            bool same = expected.Count == actual.Count;
            for (int i = 0; same && i < expected.Count; i++) same = string.Equals(expected[i], actual[i], StringComparison.Ordinal);
            if (!same) Add(label, field, Goldens.Show(new List<object>(expected)), Goldens.Show(new List<object>(actual)));
        }

        /// Fails with every mismatch (the first 40 shown) unless there are none.
        public void AssertNone(int casesChecked)
        {
            Assert.That(casesChecked, Is.GreaterThan(0), file + ": no case was checked");
            if (count > 0)
            {
                Assert.Fail(file + ": " + count.ToString(CultureInfo.InvariantCulture) + " mismatches with Godot in " +
                            casesChecked.ToString(CultureInfo.InvariantCulture) + " cases:\n" + string.Join("\n", lines));
            }
        }
    }
}
