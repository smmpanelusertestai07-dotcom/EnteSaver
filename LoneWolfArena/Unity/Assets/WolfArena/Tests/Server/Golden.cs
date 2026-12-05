using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// The server lane's golden files (LoneWolfArena/Unity/Goldens/Server, made by Godot 4.7.2 from the game's own
    /// scripts/server_api.gd at the pin: make_server.gd). Read with a small JSON reader of the tests' own, so the
    /// files are read the same way whatever the code under test does: an integer literal stays a long (a time
    /// such as 9007199254740991 exactly), any other number is a double, an object a Dictionary, an array a List.
    /// </summary>
    public static class Golden
    {
        static readonly Dictionary<string, object> Cache = new Dictionary<string, object>(StringComparer.Ordinal);

        /// <summary>The Goldens/ folder: the first one up from the test's working folder (the Unity project in
        /// Unity, the test's bin folder under dotnet) or from the test assembly's folder.</summary>
        public static string Root()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), TestContext.CurrentContext.TestDirectory, AppContext.BaseDirectory })
            {
                string dir = start;
                while (!string.IsNullOrEmpty(dir))
                {
                    string candidate = Path.Combine(dir, "Goldens");
                    if (Directory.Exists(Path.Combine(candidate, "Server")))
                        return candidate;
                    dir = Path.GetDirectoryName(dir);
                }
            }
            throw new DirectoryNotFoundException("Goldens/Server not found above " + Directory.GetCurrentDirectory());
        }

        public static string Text(string file) => File.ReadAllText(Path.Combine(Root(), "Server", file), new UTF8Encoding(false));

        /// <summary>A golden file's top object (read once per test run).</summary>
        public static Dictionary<string, object> Load(string file)
        {
            if (!Cache.TryGetValue(file, out object data))
            {
                data = Json.Parse(Text(file));
                Cache[file] = data;
            }
            var top = (Dictionary<string, object>)data;
            Assert.That(top["pin"], Is.EqualTo("19eeff1"), file + " names the pin");
            return top;
        }

        public static List<object> List(string file, string key) => (List<object>)Load(file)[key];

        public static Dictionary<string, object> Obj(object v) => (Dictionary<string, object>)v;

        public static string Str(object v) => (string)v;

        public static long Long(object v) => (long)v;

        /// <summary>
        /// The tests that need the foundation lane's Godot runtime (GDict, GV, GodotJson, GStr, GMath): skipped
        /// with this line until it is merged (its contract bodies throw NotImplementedException until then).
        /// </summary>
        public static void NeedRuntime()
        {
            try
            {
                var d = new GDict();
                d["a"] = 1L;
                if (d.Count == 1 && GodotJson.Stringify(d) == "{\"a\":1}" && GStr.Format("%d", 1L) == "1"
                    && GMath.Floorf(1.5) == 1.0 && GStr.Length("a") == 1)
                    return;
            }
            catch (NotImplementedException)
            {
            }
            Assert.Ignore("needs the foundation lane's Godot runtime (GDict, GodotJson, GStr, GMath): runs once it is merged");
        }

        /// <summary>
        /// A case's input as make_server.gd's _val gives it: the JSON text parsed as the game parses an answer
        /// (GodotJson: every number a double), and with `ints` its whole numbers turned into longs (_ints: finite,
        /// no fraction, below 9e15), as the game's own literals are.
        /// </summary>
        public static object Input(string json, bool ints)
        {
            Assert.That(GodotJson.TryParse(json, out object data, out _, out string why), Is.True, "a case is not JSON: " + json + " " + why);
            return ints ? Whole(data) : data;
        }

        static object Whole(object v)
        {
            if (v is double f && !double.IsInfinity(f) && !double.IsNaN(f) && f == Math.Floor(f) && Math.Abs(f) < 9.0e15)
                return (long)f;
            if (v is List<object> list)
            {
                var a = new List<object>(list.Count);
                foreach (object x in list)
                    a.Add(Whole(x));
                return a;
            }
            if (v is GDict d)
            {
                var o = new GDict();
                foreach (var kv in d)
                    o[kv.Key] = Whole(kv.Value);
                return o;
            }
            return v;
        }

        /// <summary>A golden output that is not a String: JSON.stringify's text of it (sorted keys, exact number types).</summary>
        public static string Out(object v) => GodotJson.Stringify(v);

        /// <summary>A minimal JSON reader for the golden files (RFC 8259; what Godot's JSON.stringify writes).</summary>
        public static class Json
        {
            public static object Parse(string text)
            {
                int at = 0;
                object v = Value(text, ref at);
                Skip(text, ref at);
                if (at != text.Length)
                    throw new FormatException("JSON: text after the value at " + at);
                return v;
            }

            static void Skip(string s, ref int at)
            {
                while (at < s.Length && (s[at] == ' ' || s[at] == '\t' || s[at] == '\n' || s[at] == '\r'))
                    at++;
            }

            static object Value(string s, ref int at)
            {
                Skip(s, ref at);
                if (at >= s.Length)
                    throw new FormatException("JSON: the text ends early");
                char c = s[at];
                if (c == '{')
                {
                    at++;
                    var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                    Skip(s, ref at);
                    if (s[at] == '}')
                    {
                        at++;
                        return obj;
                    }
                    while (true)
                    {
                        Skip(s, ref at);
                        string key = Str(s, ref at);
                        Skip(s, ref at);
                        Expect(s, ref at, ':');
                        obj[key] = Value(s, ref at);
                        Skip(s, ref at);
                        if (s[at] == ',')
                        {
                            at++;
                            continue;
                        }
                        Expect(s, ref at, '}');
                        return obj;
                    }
                }
                if (c == '[')
                {
                    at++;
                    var list = new List<object>();
                    Skip(s, ref at);
                    if (s[at] == ']')
                    {
                        at++;
                        return list;
                    }
                    while (true)
                    {
                        list.Add(Value(s, ref at));
                        Skip(s, ref at);
                        if (s[at] == ',')
                        {
                            at++;
                            continue;
                        }
                        Expect(s, ref at, ']');
                        return list;
                    }
                }
                if (c == '"')
                    return Str(s, ref at);
                if (Word(s, ref at, "true"))
                    return true;
                if (Word(s, ref at, "false"))
                    return false;
                if (Word(s, ref at, "null"))
                    return null;
                return Number(s, ref at);
            }

            static bool Word(string s, ref int at, string word)
            {
                if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0)
                    return false;
                at += word.Length;
                return true;
            }

            static void Expect(string s, ref int at, char c)
            {
                if (at >= s.Length || s[at] != c)
                    throw new FormatException("JSON: '" + c + "' expected at " + at);
                at++;
            }

            static string Str(string s, ref int at)
            {
                Expect(s, ref at, '"');
                var sb = new StringBuilder();
                while (true)
                {
                    char c = s[at++];
                    if (c == '"')
                        return sb.ToString();
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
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
                            sb.Append((char)int.Parse(s.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            at += 4;
                            break;
                        default: throw new FormatException("JSON: bad escape at " + at);
                    }
                }
            }

            static object Number(string s, ref int at)
            {
                int start = at;
                bool whole = true;
                while (at < s.Length && "+-0123456789.eE".IndexOf(s[at]) >= 0)
                {
                    if (s[at] == '.' || s[at] == 'e' || s[at] == 'E')
                        whole = false;
                    at++;
                }
                string t = s.Substring(start, at - start);
                if (t.Length == 0)
                    throw new FormatException("JSON: a value expected at " + start);
                if (whole && long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n))
                    return n;
                return double.Parse(t, NumberStyles.Float, CultureInfo.InvariantCulture);
            }
        }
    }
}
