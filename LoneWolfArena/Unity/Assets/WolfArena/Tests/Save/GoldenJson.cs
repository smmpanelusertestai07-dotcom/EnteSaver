// Data lane, tests only: reads the golden files the real Godot 4.7.2 wrote into LoneWolfArena/Unity/Goldens/
// (PLAN 3.5). The game itself reads JSON with WolfArena.Core.GodotJson; this reader exists so the save code can be
// checked against Godot without it, and it keeps two things GodotJson's parse drops on purpose: an object's key
// order (GoldenObject) and whether a number was spelled as an integer. The same reader as
// Tests/Core.Rules/SaveTables/GoldenJson.cs (Unity builds a file into the test assembly of its folder): change both.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Save.Tests
{
    /// A golden file's JSON, strict (make_save.gd turns what Godot's own writer leaves invalid into \u escapes):
    /// null, bool, long (an integer's spelling), double (a '.' or an exponent: Godot writes every float so, 1.0 as
    /// "1.0"), string, List&lt;object&gt; and GoldenObject. Numbers are read with the invariant culture.
    internal static class GoldenJson
    {
        /// LoneWolfArena/Unity/Goldens/&lt;area&gt;: the first folder up from the working folder (the project folder
        /// in Unity) or from the test assembly's folder (its bin folder under dotnet) that has Goldens/.
        public static string Dir(string area)
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory })
            {
                if (string.IsNullOrEmpty(start))      // (a runner that gives no test folder)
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

        public static object Load(string area, string file) =>
            Parse(File.ReadAllText(Path.Combine(Dir(area), file), new UTF8Encoding(false, true)));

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
                    throw Bad("a value");
                char c = s[i];
                if (c == '{') return Object();
                if (c == '[') return Array();
                if (c == '"') return String();
                if (c == '-' || (c >= '0' && c <= '9')) return Number();
                if (Word("true")) return true;
                if (Word("false")) return false;
                if (Word("null")) return null;
                throw Bad("a value");
            }

            GoldenObject Object()
            {
                var o = new GoldenObject();
                i++;
                Space();
                if (Take('}'))
                    return o;
                do
                {
                    Space();
                    if (i >= s.Length || s[i] != '"')
                        throw Bad("a key");
                    string key = String();
                    Space();
                    if (!Take(':'))
                        throw Bad("':'");
                    if (!o.Add(key, Value()))
                        throw Bad("a key not seen before in this object (\"" + key + "\" twice)");
                    Space();
                } while (Take(','));
                if (!Take('}'))
                    throw Bad("',' or '}'");
                return o;
            }

            List<object> Array()
            {
                var a = new List<object>();
                i++;
                Space();
                if (Take(']'))
                    return a;
                do
                {
                    a.Add(Value());
                    Space();
                } while (Take(','));
                if (!Take(']'))
                    throw Bad("',' or ']'");
                return a;
            }

            string String()
            {
                var b = new StringBuilder();
                i++;
                while (true)
                {
                    if (i >= s.Length)
                        throw Bad("the string's closing quote");
                    char c = s[i++];
                    if (c == '"')
                        return b.ToString();
                    if (c < 0x20)
                        throw Bad("no raw control character inside a string");
                    if (c != '\\')
                    {
                        b.Append(c);
                        continue;
                    }
                    if (i >= s.Length)
                        throw Bad("an escape");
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
                            if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.AllowHexSpecifier,
                                    CultureInfo.InvariantCulture, out int unit))
                                throw Bad("4 hex digits after \\u");
                            b.Append((char)unit);         // a surrogate pair comes as two escapes, in order
                            i += 4;
                            break;
                        default:
                            throw Bad("a JSON escape");
                    }
                }
            }

            object Number()
            {
                int start = i;
                bool whole = true;
                if (s[i] == '-')
                    i++;
                if (!Digits())
                    throw Bad("a digit");
                if (i < s.Length && s[i] == '.')
                {
                    whole = false;
                    i++;
                    if (!Digits())
                        throw Bad("a digit after '.'");
                }
                if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
                {
                    whole = false;
                    i++;
                    if (i < s.Length && (s[i] == '+' || s[i] == '-'))
                        i++;
                    if (!Digits())
                        throw Bad("a digit in the exponent");
                }
                string t = s.Substring(start, i - start);
                if (whole)
                    return long.Parse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                return double.Parse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                    CultureInfo.InvariantCulture);
            }

            bool Digits()
            {
                int start = i;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9')
                    i++;
                return i > start;
            }

            bool Word(string w)
            {
                if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0)
                    return false;
                i += w.Length;
                return true;
            }

            bool Take(char c)
            {
                if (i < s.Length && s[i] == c)
                {
                    i++;
                    return true;
                }
                return false;
            }

            void Space()
            {
                while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r'))
                    i++;
            }

            FormatException Bad(string wanted) =>
                new FormatException("golden JSON: expected " + wanted + " at character " + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// A JSON object of a golden file: its keys in the file's order (Godot's dictionaries keep insertion order).
    internal sealed class GoldenObject
    {
        readonly Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.Ordinal);

        public List<string> Keys { get; } = new List<string>();

        public object this[string key] =>
            values.TryGetValue(key, out object v) ? v : throw new KeyNotFoundException("the golden has no \"" + key + "\"");

        public bool Has(string key) => values.ContainsKey(key);

        public bool Add(string key, object value)
        {
            if (values.ContainsKey(key))
                return false;
            values.Add(key, value);
            Keys.Add(key);
            return true;
        }
    }
}
