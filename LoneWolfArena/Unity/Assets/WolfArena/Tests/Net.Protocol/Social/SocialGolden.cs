// Social lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Social/SocialGolden.cs.
// Reads the social goldens: LoneWolfArena/Unity/Goldens/Social/*.txt, made by the real Godot 4.7.2 from the
// game's own scripts at the pin with Goldens/Social/make_social.gd (PLAN 3.5). The game reads JSON with
// WolfArena.Core.GodotJson; these files are read with a reader of the tests' own, so they read the same
// whatever the code under test does, and so that two things GodotJson's parse drops on purpose survive: an
// object's key order (Godot's, GoldenObject) and whether a number was written as an int or a float.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Social
{
    /// One case of a golden file: a line "<fn> TAB <args JSON> TAB <out JSON>" (make_social.gd's _case).
    internal sealed class GoldenCase
    {
        public string File;
        public int Line;                // 1-based, as an editor shows it
        public string Fn;
        public List<object> Args;
        public object Out;
        public string ArgsText;
        public string OutText;

        public override string ToString() => File + ":" + Line.ToString(CultureInfo.InvariantCulture) + " " + Fn + " " + ArgsText;
    }

    /// A JSON object of a golden file with its keys in the order Godot wrote them (a Dictionary's own order:
    /// make_social.gd writes without sorting).
    internal sealed class GoldenObject : IEnumerable<KeyValuePair<string, object>>
    {
        readonly List<string> keys = new List<string>();
        readonly Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);

        public int Count => keys.Count;
        public IReadOnlyList<string> Keys => keys;
        public bool Has(string key) => values.ContainsKey(key);
        public object this[string key] => values[key];

        public void Add(string key, object value)
        {
            if (values.ContainsKey(key))
                throw new FormatException("the key \"" + key + "\" twice in one object");
            keys.Add(key);
            values.Add(key, value);
        }

        public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
        {
            foreach (string k in keys)
                yield return new KeyValuePair<string, object>(k, values[k]);
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal static class SocialGolden
    {
        /// The Godot commit every golden was made from (PLAN 0.1) but MAIN_MADE's.
        public const string PIN = "19eeff1";

        /// The Godot game on main the MAIN_MADE goldens were made at (the port follows main: the rooms protocol's wire).
        public const string MAIN = "ead26469";

        /// The goldens made at MAIN (make_rooms.gd's): their head names it instead of the pin.
        public static readonly HashSet<string> MAIN_MADE = new HashSet<string>(StringComparer.Ordinal) { "rooms_main.txt" };

        static readonly Dictionary<string, List<GoldenCase>> Loaded = new Dictionary<string, List<GoldenCase>>(StringComparer.Ordinal);

        /// LoneWolfArena/Unity/Goldens/Social: under the first folder up from the working folder (the project
        /// folder in Unity) or from the test assembly's folder (its bin folder under dotnet) that has Goldens/.
        public static string Dir()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                if (string.IsNullOrEmpty(start))      // (a runner that gives no test folder)
                    continue;
                for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                {
                    string social = Path.Combine(d.FullName, "Goldens", "Social");
                    if (Directory.Exists(social))
                        return social;
                }
            }
            throw new DirectoryNotFoundException("no Goldens/Social folder above the working folder or the test assembly");
        }

        /// The golden text files (net_rooms.txt ...), sorted by name.
        public static List<string> Files()
        {
            var names = new List<string>();
            foreach (string path in Directory.GetFiles(Dir(), "*.txt"))
                names.Add(Path.GetFileName(path));
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// The first line of a golden file: what it holds, the pin and the Godot that made it.
        public static string Head(string file)
        {
            using (var reader = new StreamReader(Path.Combine(Dir(), file), new UTF8Encoding(false, true)))
                return reader.ReadLine() ?? "";
        }

        /// Every case of a golden file, in the file's order (read once per test run).
        public static List<GoldenCase> Cases(string file)
        {
            if (Loaded.TryGetValue(file, out List<GoldenCase> cases))
                return cases;
            cases = new List<GoldenCase>();
            string text = File.ReadAllText(Path.Combine(Dir(), file), new UTF8Encoding(false, true));
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.Length == 0 || line[0] == '#')
                    continue;
                string[] parts = line.Split('\t');
                if (parts.Length != 3)
                    throw new FormatException(file + ":" + (i + 1).ToString(CultureInfo.InvariantCulture) + ": not <fn> TAB <args> TAB <out>");
                var c = new GoldenCase { File = file, Line = i + 1, Fn = parts[0], ArgsText = parts[1], OutText = parts[2] };
                try
                {
                    c.Args = Parse(parts[1]) as List<object>
                        ?? throw new FormatException("the arguments are not a JSON array");
                    c.Out = Parse(parts[2]);
                }
                catch (FormatException e)
                {
                    throw new FormatException(file + ":" + c.Line.ToString(CultureInfo.InvariantCulture) + ": " + e.Message, e);
                }
                cases.Add(c);
            }
            Loaded[file] = cases;
            return cases;
        }

        /// The cases of one function of a golden file; a function with none fails the test (a golden made
        /// without it, or a misspelt name).
        public static List<GoldenCase> Of(string file, string fn)
        {
            var found = new List<GoldenCase>();
            foreach (GoldenCase c in Cases(file))
            {
                if (string.Equals(c.Fn, fn, StringComparison.Ordinal))
                    found.Add(c);
            }
            Assert.That(found, Is.Not.Empty, file + " has no case of " + fn);
            return found;
        }

        /// Runs `check` on every case of `fn` in `file` and fails with every case that went wrong (not only
        /// the first), each with its line, arguments, the golden's result and ours. Returns how many ran.
        public static int Check(string file, string fn, Func<GoldenCase, object> run)
        {
            var wrong = new StringBuilder();
            int n = 0;
            foreach (GoldenCase c in Of(file, fn))
            {
                n++;
                object got;
                try
                {
                    got = run(c);
                }
                catch (Exception e) when (!(e is AssertionException))
                {
                    wrong.Append(c).Append("\n    threw ").Append(e.GetType().Name).Append(": ").Append(e.Message).Append('\n');
                    continue;
                }
                if (!Same(c.Out, got))
                    wrong.Append(c).Append("\n    Godot: ").Append(c.OutText).Append("\n    C#:    ").Append(Show(got)).Append('\n');
            }
            if (wrong.Length > 0)
                Assert.Fail(fn + ": the C# port differs from Godot (" + file + ")\n" + wrong);
            return n;
        }

        /// A golden value as the port's values (an argument for the code under test): a GoldenObject as a GDict
        /// with its keys in the same order, a list element by element, the rest as it is.
        public static object ToGodot(object v)
        {
            switch (v)
            {
                case GoldenObject o:
                    var d = new GDict();
                    foreach (KeyValuePair<string, object> kv in o)
                        d[kv.Key] = ToGodot(kv.Value);
                    return d;
                case List<object> list:
                    var l = new List<object>(list.Count);
                    foreach (object x in list)
                        l.Add(ToGodot(x));
                    return l;
                default:
                    return v;
            }
        }

        /// A value of the port as a golden value (to compare with Same): a GDict as a GoldenObject in its own
        /// order, a list element by element, the rest as it is.
        public static object FromGodot(object v)
        {
            switch (v)
            {
                case GDict d:
                    var o = new GoldenObject();
                    foreach (KeyValuePair<string, object> kv in d)
                        o.Add(kv.Key, FromGodot(kv.Value));
                    return o;
                case List<object> list:
                    var l = new List<object>(list.Count);
                    foreach (object x in list)
                        l.Add(FromGodot(x));
                    return l;
                default:
                    return v;
            }
        }

        /// Whether `got` is the golden value `want`: the same type (a long is not a double: an int in Godot is
        /// not a float), the same value (a string by its characters), lists and objects element by element and
        /// objects in the same key order.
        public static bool Same(object want, object got)
        {
            switch (want)
            {
                case null:
                    return got == null;
                case bool b:
                    return got is bool gb && gb == b;
                case long l:
                    return got is long gl && gl == l;
                case double d:
                    return got is double gd && (gd.Equals(d));     // (Equals: NaN is NaN, as a golden would say)
                case string s:
                    return got is string gs && string.Equals(gs, s, StringComparison.Ordinal);
                case List<object> list:
                    if (!(got is List<object> glist) || glist.Count != list.Count)
                        return false;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!Same(list[i], glist[i]))
                            return false;
                    }
                    return true;
                case GoldenObject o:
                    if (!(got is GoldenObject go) || go.Count != o.Count)
                        return false;
                    for (int i = 0; i < o.Count; i++)
                    {
                        if (!string.Equals(o.Keys[i], go.Keys[i], StringComparison.Ordinal) || !Same(o[o.Keys[i]], go[go.Keys[i]]))
                            return false;
                    }
                    return true;
                default:
                    throw new ArgumentException("not a golden value: " + want.GetType().Name);
            }
        }

        /// A value as the goldens spell it (a failure's message): Godot's JSON, a float always with "." or an
        /// exponent, INF as 1e99999; a control character Godot writes raw shows as \u00XX, to be seen.
        public static string Show(object v)
        {
            var sb = new StringBuilder();
            Write(sb, v);
            return sb.ToString();
        }

        static void Write(StringBuilder sb, object v)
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
                    sb.Append(l.ToString(CultureInfo.InvariantCulture));
                    break;
                case int i:
                    sb.Append(i.ToString(CultureInfo.InvariantCulture)).Append(" (a C# int, not a long)");
                    break;
                case double d:
                    if (double.IsPositiveInfinity(d))
                        sb.Append("1e99999");
                    else if (double.IsNegativeInfinity(d))
                        sb.Append("-1e99999");
                    else
                    {
                        string t = d.ToString("R", CultureInfo.InvariantCulture);
                        sb.Append(t);
                        if (t.IndexOf('.') < 0 && t.IndexOf('E') < 0 && t.IndexOf('N') < 0)
                            sb.Append(".0");
                    }
                    break;
                case string s:
                    sb.Append('"');
                    foreach (char ch in s)
                    {
                        switch (ch)
                        {
                            case '"': sb.Append("\\\""); break;
                            case '\\': sb.Append("\\\\"); break;
                            case '\n': sb.Append("\\n"); break;
                            case '\t': sb.Append("\\t"); break;
                            case '\r': sb.Append("\\r"); break;
                            case '\b': sb.Append("\\b"); break;
                            case '\f': sb.Append("\\f"); break;
                            case '\v': sb.Append("\\v"); break;
                            default:
                                if (ch < ' ')
                                    sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                                else
                                    sb.Append(ch);
                                break;
                        }
                    }
                    sb.Append('"');
                    break;
                case List<object> list:
                    sb.Append('[');
                    for (int k = 0; k < list.Count; k++)
                    {
                        if (k > 0)
                            sb.Append(',');
                        Write(sb, list[k]);
                    }
                    sb.Append(']');
                    break;
                case GoldenObject o:
                    sb.Append('{');
                    bool first = true;
                    foreach (KeyValuePair<string, object> kv in o)
                    {
                        if (!first)
                            sb.Append(',');
                        first = false;
                        Write(sb, kv.Key);
                        sb.Append(':');
                        Write(sb, kv.Value);
                    }
                    sb.Append('}');
                    break;
                default:
                    sb.Append('<').Append(v.GetType().Name).Append(' ').Append(Convert.ToString(v, CultureInfo.InvariantCulture)).Append('>');
                    break;
            }
        }

        /// One JSON value, strict (RFC 8259) plus what Godot's JSON.stringify writes beyond it: INF and -INF
        /// as 1e99999 and -1e99999, a control character inside a string raw (all but the six it escapes:
        /// \b \t \n \f \r, and U+000B as "\v", which is not JSON): null, bool, long (a number written
        /// without ".", "e" or "E"), double (any other number), string, List&lt;object&gt; or GoldenObject.
        /// Numbers are read in the invariant culture.
        public static object Parse(string text)
        {
            var r = new Reader(text);
            object v = r.Value();
            r.End();
            return v;
        }

        sealed class Reader
        {
            readonly string s;
            int i;

            public Reader(string text) { s = text; }

            public void End()
            {
                Space();
                if (i != s.Length)
                    throw Bad("text after the value");
            }

            public object Value()
            {
                Space();
                if (i >= s.Length)
                    throw Bad("no value");
                char c = s[i];
                switch (c)
                {
                    case '{': return Obj();
                    case '[': return Arr();
                    case '"': return Str();
                    case 't': Word("true"); return true;
                    case 'f': Word("false"); return false;
                    case 'n': Word("null"); return null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                            return Num();
                        throw Bad("unexpected '" + c + "'");
                }
            }

            GoldenObject Obj()
            {
                var o = new GoldenObject();
                i++;
                Space();
                if (Peek() == '}')
                {
                    i++;
                    return o;
                }
                while (true)
                {
                    Space();
                    if (Peek() != '"')
                        throw Bad("a key must be a string");
                    string key = Str();
                    Space();
                    Expect(':');
                    o.Add(key, Value());
                    Space();
                    if (Peek() == ',')
                    {
                        i++;
                        continue;
                    }
                    Expect('}');
                    return o;
                }
            }

            List<object> Arr()
            {
                var list = new List<object>();
                i++;
                Space();
                if (Peek() == ']')
                {
                    i++;
                    return list;
                }
                while (true)
                {
                    list.Add(Value());
                    Space();
                    if (Peek() == ',')
                    {
                        i++;
                        continue;
                    }
                    Expect(']');
                    return list;
                }
            }

            string Str()
            {
                var sb = new StringBuilder();
                i++;
                while (true)
                {
                    if (i >= s.Length)
                        throw Bad("a string without its end");
                    char c = s[i++];
                    if (c == '"')
                        return sb.ToString();
                    if (c < ' ' && Escaped(c))
                        throw Bad("a raw control character Godot writes escaped");
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    if (i >= s.Length)
                        throw Bad("a string without its end");
                    char e = s[i++];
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
                        case 'v': sb.Append('\v'); break;       // (Godot's spelling of U+000B)
                        case 'u':
                            if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code))
                                throw Bad("a bad \\u escape");
                            sb.Append((char)code);      // (a surrogate pair is two escapes: the halves join up)
                            i += 4;
                            break;
                        default:
                            throw Bad("a bad escape \\" + e);
                    }
                }
            }

            /// The control characters Godot 4.7.2's JSON.stringify never writes raw: the five with a JSON
            /// escape and U+000B ("\v"); U+0000 cannot be in a Godot string. Every other one it writes as
            /// it is (U+0001 is the one byte 0x01 in the file).
            static bool Escaped(char c) =>
                c == '\0' || c == '\b' || c == '\t' || c == '\n' || c == '\v' || c == '\f' || c == '\r';

            object Num()
            {
                int start = i;
                if (Peek() == '-')
                    i++;
                int digits = i;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9')
                    i++;
                if (i == digits || (s[digits] == '0' && i - digits > 1))
                    throw Bad("a bad number");
                bool isFloat = false;
                if (Peek() == '.')
                {
                    isFloat = true;
                    i++;
                    int frac = i;
                    while (i < s.Length && s[i] >= '0' && s[i] <= '9')
                        i++;
                    if (i == frac)
                        throw Bad("a bad number");
                }
                if (Peek() == 'e' || Peek() == 'E')
                {
                    isFloat = true;
                    i++;
                    if (Peek() == '+' || Peek() == '-')
                        i++;
                    int exp = i;
                    while (i < s.Length && s[i] >= '0' && s[i] <= '9')
                        i++;
                    if (i == exp)
                        throw Bad("a bad number");
                }
                string t = s.Substring(start, i - start);
                if (!isFloat)
                {
                    if (!long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l))
                        throw Bad("an int beyond 64 bits: " + t);
                    return l;
                }
                // Godot writes INF as 1e99999: too big for a double, so infinity (said here, because an older
                // runtime's double.Parse throws on a number out of range instead of giving infinity).
                if (t == "1e99999")
                    return double.PositiveInfinity;
                if (t == "-1e99999")
                    return double.NegativeInfinity;
                return double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            void Word(string w)
            {
                if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0)
                    throw Bad("expected " + w);
                i += w.Length;
            }

            void Expect(char c)
            {
                if (Peek() != c)
                    throw Bad("expected '" + c + "'");
                i++;
            }

            char Peek() => i < s.Length ? s[i] : '\0';

            void Space()
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r'))
                    i++;
            }

            FormatException Bad(string why) =>
                new FormatException("golden JSON, at character " + i.ToString(CultureInfo.InvariantCulture) + ": " + why);
        }
    }
}
