using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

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

        /// <summary>A golden file's bytes (a file as Godot wrote it: "files/server_recovery.json").</summary>
        public static byte[] Bytes(string file) => File.ReadAllBytes(Path.Combine(Root(), "Server", file));

        /// <summary>The files make_server.gd writes. It made them again at the pin 2e3ed58 (the game's 1.14.1:
        /// VERSION_CODE 32, UPDATE_HOSTS, the feature direct_strangers, the dead base URL without LW_SERVER_URL).
        /// The other makers' files are still the pin 19eeff1's.</summary>
        static readonly HashSet<string> AT_1_14_1 = new HashSet<string>(StringComparer.Ordinal)
            { "signing.json", "texts.json", "clean.json", "consts.json", "files.json" };

        /// <summary>The pin a golden file was made at.</summary>
        public static string PinOf(string file) => AT_1_14_1.Contains(file) ? "2e3ed58" : "19eeff1";

        /// <summary>A golden file's top object (read once per test run).</summary>
        public static Dictionary<string, object> Load(string file)
        {
            if (!Cache.TryGetValue(file, out object data))
            {
                data = Json.Parse(Text(file));
                Cache[file] = data;
            }
            var top = (Dictionary<string, object>)data;
            Assert.That(top["pin"], Is.EqualTo(PinOf(file)), file + " names the pin");
            return top;
        }

        public static List<object> List(string file, string key) => (List<object>)Load(file)[key];

        /// <summary>files.json "orders" "keep_order_at": the clock (unix ms) at which Godot kept its BUY COINS order
        /// `i` (0 the first, 1 the second): make_server.gd takes the clock of its run, so they change with each run of
        /// it, and the tests read them here.</summary>
        public static long OrderAt(int i) => Long(((List<object>)Obj(Load("files.json")["orders"])["keep_order_at"])[i]);

        public static Dictionary<string, object> Obj(object v) => (Dictionary<string, object>)v;

        public static string Str(object v) => (string)v;

        public static long Long(object v) => (long)v;

        /// <summary>
        /// The tests whose code reaches GMath (Godot's floorf, roundf, snappedf, is_equal_approx, clampi: clean_int,
        /// clean_packs, inr_text, ist_text), the foundation lane's (merged): one that gives a probe a value Godot does
        /// not give fails here, naming it. ([sp-release] Its skip while the lane was not merged is gone: it is.)
        /// </summary>
        public static void NeedMath()
        {
            double floorf = GMath.Floorf(1.5);
            double roundf = GMath.Roundf(2.5);
            double snapped = GMath.Snapped(1.004, 0.01);
            bool approx = GMath.IsEqualApprox(1.0, 1.0);
            long clampi = GMath.Clampi(5, 0, 3);
            Assert.That(floorf, Is.EqualTo(1.0), "GMath.Floorf(1.5) as Godot's floorf");
            Assert.That(roundf, Is.EqualTo(3.0), "GMath.Roundf(2.5) as Godot's roundf (halfway cases away from zero)");
            Assert.That(snapped, Is.EqualTo(1.0), "GMath.Snapped(1.004, 0.01) as Godot's snappedf");
            Assert.That(approx, Is.True, "GMath.IsEqualApprox(1.0, 1.0) as Godot's is_equal_approx");
            Assert.That(clampi, Is.EqualTo(3L), "GMath.Clampi(5, 0, 3) as Godot's clampi");
        }

        /// RoomRules.text(RoomRules.classic(1, "X")) with hp 100 as Godot writes it (ui3_unit.gd _paid_details' card):
        /// rooms.json's first card_rules case is this text, and the foundation lane's RoomRules.Text gives it
        /// (ServerRoomsGoldenTests.CardRulesIsGodots checks both).
        public const string HP100_RULES = "[1,5,false,false,false,true,100,100,100,\"pick\",\"ar\",true,true,\"X\"]";

        /// <summary>
        /// The tests whose code reaches Game.clean_name (the data lane's GameState.CleanName, merged: STEP 2c's CARD
        /// host names, a challenge page's player names): one that cleans a probe otherwise than Godot fails here.
        /// ([sp-release] Its skip while the lane was not merged is gone: it is.)
        /// </summary>
        public static void NeedNames(GameState game)
        {
            string name = game.CleanName("  Jos\u00e9 M\u00fcller  ");
            string cut = game.CleanName("abcdefghijklmnopqrst");
            Assert.That(name, Is.EqualTo("JOSE MULLER"), "GameState.CleanName(\"  Jos\u00e9 M\u00fcller  \") as Game.clean_name");
            Assert.That(cut, Is.EqualTo("ABCDEFGHIJKLMN"), "GameState.CleanName cuts at Game.NAME_MAX (14)");
        }

        /// <summary>
        /// The tests whose code reaches RoomRules.parse (card_rules), the foundation lane's Core.Rules RoomRules.Parse
        /// (merged): one that reads a probe otherwise than Godot fails here. ([sp-release] Its skip while the lane was
        /// not merged is gone: it is.)
        /// </summary>
        public static void NeedRoomRules()
        {
            GDict rules = ServerApi.CardRules(new GDict { ["rules"] = HP100_RULES });
            GDict free = ServerApi.CardRules(new GDict { ["rules"] = "free text" });
            Assert.That(GV.Int(rules.Get("hp", 0L)) == 100 && GV.Int(rules.Get("rounds", 0L)) == 5 && GV.Str(rules.Get("name", "")) == "X"
                && free.IsEmpty(), Is.True, "RoomRules.Parse as room_rules.gd parse (" + GodotJson.Stringify(rules) + ")");
        }

        /// <summary>
        /// The tests whose code reaches clean_card: GMath (clean_int: NeedMath), Game.clean_name (NeedNames), RoomRules
        /// (NeedRoomRules) and its clean_name (a CARD's room name, probed here): each probe answered otherwise than Godot
        /// fails here. ([sp-release] Its skip while those lanes were not merged is gone: they are.)
        /// </summary>
        public static void NeedCards(GameState game)
        {
            NeedMath();
            NeedNames(game);
            NeedRoomRules();
            GDict card = new ServerApi(null, new TestClock(), new MemoryFiles(), game, null).CleanCard(new GDict {
                ["tid"] = "t", ["host"] = "h", ["code"] = "1", ["fee"] = 5L, ["name"] = "nightfox21\u2019s room" });
            string name = GV.Str(card.Get("name", ""));
            Assert.That(name, Is.EqualTo("NIGHTFOX21'S ROOM"), "RoomRules.CleanName as room_rules.gd clean_name (a CARD's room name)");
        }

        /// <summary>
        /// The tests whose code reaches RoomRules.clean_name alone (create_challenge's room name: the foundation lane's
        /// RoomRules.CleanName, merged): one that cleans the probe otherwise than Godot fails here. ([sp-release] Its
        /// skip while the lane was not merged is gone: it is.)
        /// </summary>
        public static void NeedRoomNames()
        {
            string name = RoomRules.CleanName("nightfox21’s room");
            Assert.That(name, Is.EqualTo("NIGHTFOX21'S ROOM"), "RoomRules.CleanName as room_rules.gd clean_name (a room's name)");
        }

        /// <summary>
        /// The tests whose code reaches Game.is_blocked or Game.profile (next_invite: a blocked host's invite never
        /// shows), the data lane's GameState.IsBlocked and Profile (merged): one that answers the probe otherwise than
        /// game.gd's is_blocked fails here. ([sp-release] Its skip while the lane was not merged is gone: it is.)
        /// </summary>
        public static void NeedBlocked(GameState game)
        {
            var probe = new GameState(new MemoryFiles(), new TestClock(), null, new TestLog());
            probe.Profile["blocked"] = new List<object> { new GDict { ["id"] = "x", ["name"] = "DAN", ["t"] = 0L } };
            bool blocked = probe.IsBlocked("x");
            bool other = probe.IsBlocked("y");
            Assert.That(game.Profile, Is.Not.Null);
            Assert.That(blocked && !other, Is.True, "GameState.IsBlocked as game.gd is_blocked (the id of profile.blocked's entry, not another one)");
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
