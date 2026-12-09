using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Server;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// A golden suite (PLAN 3.6): Wa1 against what the Godot game itself makes of a request, Goldens/Server/wa1.json,
    /// written by Godot 4.7.2 from the game's scripts/server_api.gd at the pin (Goldens/Server/make_wa1.gd): the body's
    /// text as _send writes it (JSON.stringify), its SHA-256 (String.sha256_text), the signed text (signed_text) and a
    /// request's time (next_ts). The goldens APK runs it on a phone, under IL2CPP and in German. (The server lane's
    /// signing.json covers the base path and the signed headers.)
    /// </summary>
    [Category("Golden")]
    public class Wa1GoldenTests
    {
        const string GoldenFile = "wa1.json";

        Dictionary<string, object> top;
        List<object> requests;
        List<object> times;

        [OneTimeSetUp]
        public void ReadTheGolden()
        {
            string path = Path.Combine(GoldensServer(), GoldenFile);
            byte[] bytes = File.ReadAllBytes(path);
            Assert.That(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, Is.False,
                path + " starts with a byte order mark (Godot's store_string writes none)");
            top = Obj(Json.Parse(new UTF8Encoding(false, true).GetString(bytes)), GoldenFile);
            requests = List(top, "signed");
            times = List(top, "next_ts");
        }

        [Test]
        public void TheGoldenIsGodotsAtThePin()
        {
            // make_wa1.gd PIN and GODOT: the game's commit the port follows and the Godot that ran its code.
            Assert.That(Str(top, "pin"), Is.EqualTo("19eeff1"));
            Assert.That(Str(top, "godot"), Is.EqualTo("4.7.2"));
            Assert.That(requests.Count, Is.EqualTo(8), "requests");
            Assert.That(times.Count, Is.EqualTo(8), "times");
        }

        [Test]
        public void TheSignedTextIsGodotsForEveryRequest()
        {
            // "server: the signed text is WA1, method, path with its query, time, SHA-256 of the body (of "" for a GET),
            // no LF at the end": signed_text, for times up to 9007199254740991 and paths with a query.
            foreach (object request in requests)
            {
                Dictionary<string, object> r = Obj(request, "a request");
                string what = Str(r, "method") + " " + Str(r, "path");
                string text = Wa1.SignedText(Str(r, "method"), Str(r, "path"), Long(r, "ts"), Str(r, "body"));
                Assert.That(text, Is.EqualTo(Str(r, "text")), what);
                Assert.That(text.EndsWith("\n", StringComparison.Ordinal), Is.False, what);
            }
        }

        [Test]
        public void TheBodyHashIsGodotsSha256OfItsUtf8Bytes()
        {
            // String.sha256_text of the body as sent: "" for a GET; letters past ASCII, one past U+FFFF (two UTF-16
            // units, four UTF-8 bytes); a control character JSON.stringify leaves as it is (U+0001: wa1.json holds it raw).
            foreach (object request in requests)
            {
                Dictionary<string, object> r = Obj(request, "a request");
                Assert.That(Wa1.Sha256Hex(Str(r, "body")), Is.EqualTo(Str(r, "body_sha256")),
                    Str(r, "method") + " " + Str(r, "path"));
            }
        }

        [Test]
        public void AJsonBodyIsSentWithItsKeysSorted()
        {
            // Wa1Tests hashes {"name":"JOSÉ","a":1}, its keys in the order written. Godot's JSON.stringify sorts them
            // (sort_keys is true unless asked otherwise): the game sends and signs {"a":1,"name":"JOSÉ"}.
            Dictionary<string, object> r = Request("POST", "/v1/x", 1);
            Assert.That(Str(r, "body"), Is.EqualTo("{\"a\":1,\"name\":\"JOS\u00C9\"}"));
            Assert.That(Wa1.Sha256Hex(Str(r, "body")), Is.EqualTo(Str(r, "body_sha256")));
            Assert.That(Wa1.Sha256Hex("{\"name\":\"JOS\u00C9\",\"a\":1}"), Is.Not.EqualTo(Str(r, "body_sha256")),
                "the text with its keys as written is not the one the game signs");
        }

        [Test]
        public void TheTimeIsGodotsNextTs()
        {
            // "server: a request's time is the clock, always above the last one sent": next_ts, a clock behind the
            // last time and up to 9007199254740991 too.
            foreach (object time in times)
            {
                Dictionary<string, object> t = Obj(time, "a time");
                long now = Long(t, "now_ms"), last = Long(t, "last");
                Assert.That(Wa1.NextTs(now, last), Is.EqualTo(Long(t, "ts")),
                    string.Format(CultureInfo.InvariantCulture, "next_ts({0}, {1})", now, last));
            }
        }

        Dictionary<string, object> Request(string method, string path, long ts)
        {
            foreach (object request in requests)
            {
                Dictionary<string, object> r = Obj(request, "a request");
                if (Str(r, "method") == method && Str(r, "path") == path && Long(r, "ts") == ts)
                    return r;
            }
            throw new AssertionException(GoldenFile + " has no " + method + " " + path + " at "
                                         + ts.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Goldens/Server, where wa1.json is: the first one up from the current directory (the project folder in Unity,
        /// the runner's own folder on the phone, the bin folder under dotnet), else from the test assembly's folder,
        /// else from the app's base folder; each asked only when the one before had none (under IL2CPP an assembly has
        /// no folder of its own).
        /// </summary>
        static string GoldensServer()
        {
            foreach (string start in Starts())
            {
                for (string dir = start; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                {
                    string folder = Path.Combine(dir, "Goldens", "Server");
                    if (File.Exists(Path.Combine(folder, GoldenFile)))
                        return folder;
                }
            }
            throw new FileNotFoundException("Goldens/Server/" + GoldenFile + " is not above "
                                            + Directory.GetCurrentDirectory());
        }

        static IEnumerable<string> Starts()
        {
            yield return Directory.GetCurrentDirectory();
            yield return TestContext.CurrentContext.TestDirectory;
            yield return AppContext.BaseDirectory;
        }

        static Dictionary<string, object> Obj(object v, string what)
        {
            if (v is Dictionary<string, object> o)
                return o;
            throw new AssertionException(what + " is not an object in " + GoldenFile);
        }

        static List<object> List(Dictionary<string, object> o, string key)
        {
            if (o.TryGetValue(key, out object v) && v is List<object> list)
                return list;
            throw new AssertionException("\"" + key + "\" is not a list in " + GoldenFile);
        }

        static string Str(Dictionary<string, object> o, string key)
        {
            if (o.TryGetValue(key, out object v) && v is string s)
                return s;
            throw new AssertionException("\"" + key + "\" is not a string in " + GoldenFile);
        }

        static long Long(Dictionary<string, object> o, string key)
        {
            if (o.TryGetValue(key, out object v) && v is long n)
                return n;
            throw new AssertionException("\"" + key + "\" is not a whole number in " + GoldenFile);
        }

        /// <summary>
        /// The suite's own JSON reader, for what Godot's JSON.stringify writes, so the golden is read the same way
        /// whatever the code under test does: a whole number stays a long (a time such as 9007199254740991 exactly), any
        /// other number is a double, an object a Dictionary (ordinal keys), an array a List. A string may hold a control
        /// character as it is: JSON.stringify escapes only \b \f \n \r \t (and \v), and leaves the others raw.
        /// </summary>
        static class Json
        {
            public static object Parse(string s)
            {
                int at = 0;
                object v = ReadValue(s, ref at);
                Space(s, ref at);
                if (at != s.Length)
                    throw Bad(at, "text after the value");
                return v;
            }

            static FormatException Bad(int at, string what) =>
                new FormatException(GoldenFile + " at character " + at.ToString(CultureInfo.InvariantCulture) + ": " + what);

            static void Space(string s, ref int at)
            {
                while (at < s.Length && (s[at] == ' ' || s[at] == '\t' || s[at] == '\n' || s[at] == '\r'))
                    at++;
            }

            static void Expect(string s, ref int at, char c)
            {
                Space(s, ref at);
                if (at >= s.Length || s[at] != c)
                    throw Bad(at, "'" + c + "' expected");
                at++;
            }

            static bool Next(string s, ref int at, char c)
            {
                Space(s, ref at);
                if (at >= s.Length || s[at] != c)
                    return false;
                at++;
                return true;
            }

            static object ReadValue(string s, ref int at)
            {
                Space(s, ref at);
                if (at >= s.Length)
                    throw Bad(at, "the text ends early");
                switch (s[at])
                {
                    case '{':
                        return ReadObject(s, ref at);
                    case '[':
                        return ReadArray(s, ref at);
                    case '"':
                        return ReadString(s, ref at);
                    case 't':
                        return ReadWord(s, ref at, "true", true);
                    case 'f':
                        return ReadWord(s, ref at, "false", false);
                    case 'n':
                        return ReadWord(s, ref at, "null", null);
                    default:
                        return ReadNumber(s, ref at);
                }
            }

            static object ReadWord(string s, ref int at, string word, object value)
            {
                if (at + word.Length > s.Length || string.CompareOrdinal(s, at, word, 0, word.Length) != 0)
                    throw Bad(at, "not " + word);
                at += word.Length;
                return value;
            }

            static Dictionary<string, object> ReadObject(string s, ref int at)
            {
                var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                at++;
                if (Next(s, ref at, '}'))
                    return obj;
                do
                {
                    Space(s, ref at);
                    if (at >= s.Length || s[at] != '"')
                        throw Bad(at, "a key expected");
                    string key = ReadString(s, ref at);
                    Expect(s, ref at, ':');
                    if (obj.ContainsKey(key))
                        throw Bad(at, "the key \"" + key + "\" twice");
                    obj[key] = ReadValue(s, ref at);
                } while (Next(s, ref at, ','));
                Expect(s, ref at, '}');
                return obj;
            }

            static List<object> ReadArray(string s, ref int at)
            {
                var list = new List<object>();
                at++;
                if (Next(s, ref at, ']'))
                    return list;
                do
                    list.Add(ReadValue(s, ref at));
                while (Next(s, ref at, ','));
                Expect(s, ref at, ']');
                return list;
            }

            static string ReadString(string s, ref int at)
            {
                var text = new StringBuilder();
                at++;
                while (true)
                {
                    if (at >= s.Length)
                        throw Bad(at, "a string without its end");
                    char c = s[at++];
                    if (c == '"')
                        return text.ToString();
                    if (c != '\\')
                    {
                        text.Append(c);
                        continue;
                    }
                    if (at >= s.Length)
                        throw Bad(at, "a string without its end");
                    char e = s[at++];
                    switch (e)
                    {
                        case '"':
                        case '\\':
                        case '/':
                            text.Append(e);
                            break;
                        case 'b':
                            text.Append('\b');
                            break;
                        case 'f':
                            text.Append('\f');
                            break;
                        case 'n':
                            text.Append('\n');
                            break;
                        case 'r':
                            text.Append('\r');
                            break;
                        case 't':
                            text.Append('\t');
                            break;
                        case 'v':
                            text.Append('\v');
                            break;
                        case 'u':
                            if (at + 4 > s.Length || !int.TryParse(s.Substring(at, 4), NumberStyles.AllowHexSpecifier,
                                    CultureInfo.InvariantCulture, out int unit))
                                throw Bad(at, "\\u without four hex digits");
                            text.Append((char)unit);
                            at += 4;
                            break;
                        default:
                            throw Bad(at - 1, "the escape \\" + e);
                    }
                }
            }

            static object ReadNumber(string s, ref int at)
            {
                int start = at;
                bool whole = true;
                if (at < s.Length && s[at] == '-')
                    at++;
                Digits(s, ref at);
                if (at < s.Length && s[at] == '.')
                {
                    whole = false;
                    at++;
                    Digits(s, ref at);
                }
                if (at < s.Length && (s[at] == 'e' || s[at] == 'E'))
                {
                    whole = false;
                    at++;
                    if (at < s.Length && (s[at] == '+' || s[at] == '-'))
                        at++;
                    Digits(s, ref at);
                }
                string number = s.Substring(start, at - start);
                if (whole && long.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n))
                    return n;
                if (!whole && double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                    return d;
                throw Bad(start, "not a number" + (number.Length > 0 ? ": " + number : ""));
            }

            static void Digits(string s, ref int at)
            {
                while (at < s.Length && s[at] >= '0' && s[at] <= '9')
                    at++;
            }
        }
    }
}
