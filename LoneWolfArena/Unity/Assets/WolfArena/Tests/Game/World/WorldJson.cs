// World lane, tests only: reads the golden files in LoneWolfArena/Unity/Goldens/World (map_dump.json, made by the
// real Godot 4.7.2) for the Unity-side world tests (the Core.Rules tests keep their own copy: no test assembly
// references another). Strict JSON: objects (ordinal keys, no repeats, kept in the file's order), arrays, strings,
// true / false / null, and every number as a double read with the invariant culture.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Game.Tests.World
{
    internal static class WorldJson
    {
        /// LoneWolfArena/Unity/Goldens/&lt;area&gt;: the first folder up from the working folder (the project folder in
        /// Unity) or from the test assembly's folder (its bin folder under dotnet) that has Goldens/.
        public static string Dir(string area)
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                if (string.IsNullOrEmpty(start))
                    continue;
                for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                {
                    string goldens = Path.Combine(d.FullName, "Goldens");
                    if (Directory.Exists(goldens))
                        return Path.Combine(goldens, area);
                }
            }
            throw new DirectoryNotFoundException("no Goldens folder above the working folder or the test assembly");
        }

        public static Dictionary<string, object> LoadObject(string area, string file) =>
            Obj(Parse(File.ReadAllText(Path.Combine(Dir(area), file), new UTF8Encoding(false, true))));

        public static object Parse(string text)
        {
            var r = new Reader(text);
            object v = r.Value();
            r.End();
            return v;
        }

        public static Dictionary<string, object> Obj(object v) =>
            v as Dictionary<string, object> ?? throw new InvalidDataException("not a JSON object: " + Describe(v));

        /// A JSON object's keys in the order the file has them.
        public static IReadOnlyList<string> Keys(object v) =>
            (v as Ordered ?? throw new InvalidDataException("not a JSON object: " + Describe(v))).Order;

        /// A JSON object: a dictionary that also remembers the order of its keys.
        sealed class Ordered : Dictionary<string, object>
        {
            public readonly List<string> Order = new List<string>();

            public Ordered() : base(StringComparer.Ordinal) { }
        }

        public static List<object> Arr(object v) =>
            v as List<object> ?? throw new InvalidDataException("not a JSON array: " + Describe(v));

        public static double Num(object v) => v is double d ? d : throw new InvalidDataException("not a number: " + Describe(v));

        public static string Str(object v) => v as string ?? throw new InvalidDataException("not a string: " + Describe(v));

        public static bool Bool(object v) => v is bool b ? b : throw new InvalidDataException("not true or false: " + Describe(v));

        /// A JSON array of numbers.
        public static double[] Nums(object v)
        {
            List<object> a = Arr(v);
            var o = new double[a.Count];
            for (int i = 0; i < o.Length; i++)
                o[i] = Num(a[i]);
            return o;
        }

        static string Describe(object v) => v == null ? "null" : v.GetType().Name;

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
                    throw Bad("the text ends where a value should be");
                char c = s[i];
                switch (c)
                {
                    case '{': return Object();
                    case '[': return Array();
                    case '"': return String();
                    case 't': Word("true"); return true;
                    case 'f': Word("false"); return false;
                    case 'n': Word("null"); return null;
                }
                if (c == '-' || (c >= '0' && c <= '9'))
                    return Number();
                throw Bad("unexpected '" + c + "'");
            }

            Dictionary<string, object> Object()
            {
                var o = new Ordered();
                i++;
                Space();
                if (Peek() == '}') { i++; return o; }
                while (true)
                {
                    Space();
                    if (Peek() != '"')
                        throw Bad("a key must be a string");
                    string key = String();
                    Space();
                    Expect(':');
                    if (o.ContainsKey(key))
                        throw Bad("the key \"" + key + "\" twice");
                    o[key] = Value();
                    o.Order.Add(key);
                    Space();
                    if (Peek() == ',') { i++; continue; }
                    Expect('}');
                    return o;
                }
            }

            List<object> Array()
            {
                var a = new List<object>();
                i++;
                Space();
                if (Peek() == ']') { i++; return a; }
                while (true)
                {
                    a.Add(Value());
                    Space();
                    if (Peek() == ',') { i++; continue; }
                    Expect(']');
                    return a;
                }
            }

            string String()
            {
                i++;
                var b = new StringBuilder();
                while (true)
                {
                    if (i >= s.Length)
                        throw Bad("a string does not end");
                    char c = s[i++];
                    if (c == '"')
                        return b.ToString();
                    if (c < ' ')
                        throw Bad("a control character in a string");
                    if (c != '\\') { b.Append(c); continue; }
                    if (i >= s.Length)
                        throw Bad("a string does not end");
                    char e = s[i++];
                    switch (e)
                    {
                        case '"': b.Append('"'); break;
                        case '\\': b.Append('\\'); break;
                        case '/': b.Append('/'); break;
                        case 'b': b.Append('\b'); break;
                        case 'f': b.Append('\f'); break;
                        case 'n': b.Append('\n'); break;
                        case 'r': b.Append('\r'); break;
                        case 't': b.Append('\t'); break;
                        case 'u':
                            if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int u))
                                throw Bad("a bad \\u escape");
                            b.Append((char)u);
                            i += 4;
                            break;
                        default: throw Bad("a bad escape \\" + e);
                    }
                }
            }

            double Number()
            {
                int start = i;
                if (Peek() == '-') i++;
                Digits();
                if (Peek() == '.') { i++; Digits(); }
                if (Peek() == 'e' || Peek() == 'E')
                {
                    i++;
                    if (Peek() == '+' || Peek() == '-') i++;
                    Digits();
                }
                return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            void Digits()
            {
                int from = i;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9')
                    i++;
                if (i == from)
                    throw Bad("a digit expected");
            }

            void Word(string w)
            {
                if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0)
                    throw Bad("unexpected text");
                i += w.Length;
            }

            void Expect(char c)
            {
                if (Peek() != c)
                    throw Bad("'" + c + "' expected");
                i++;
            }

            char Peek() => i < s.Length ? s[i] : '\0';

            void Space()
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r'))
                    i++;
            }

            InvalidDataException Bad(string what) =>
                new InvalidDataException("JSON: " + what + " at character " + i.ToString(CultureInfo.InvariantCulture));
        }
    }
}
