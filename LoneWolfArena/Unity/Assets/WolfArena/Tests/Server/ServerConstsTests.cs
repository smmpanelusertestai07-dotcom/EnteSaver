using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// Every const of scripts/server_api.gd at the pin (Goldens/Server/consts.json: JSON.stringify's text of each,
    /// so 8.0 is a float and 8 an int) is ServerApi's const of the same UPPER_SNAKE name with the same value, and
    /// ServerApi has no other but the Unity game's own (UNITY_ONLY).
    /// </summary>
    [Category("Golden")]
    public class ServerConstsTests
    {
        static readonly Regex UpperSnake = new Regex("^[A-Z][A-Z0-9_]*$");

        /// The consts ServerApi has that the Godot game never had: each one an owner's change with its block in
        /// Tools/ported_from/unity_only.txt (no Godot source, so no golden). REPORT A PLAYER and MY REPORTS (OWNER
        /// CHANGE 15 Dec): ServerApi.Report.cs's two paths. [sp-coins] The paid rooms across apps: the app a paid room's
        /// create and join name, the server's refusal of the other app's and its words (ServerApi.Paid.cs, ServerApi.cs).
        /// [sp-fixnow] Cloudflare's daily cap page (S18 W04): its error and words. The words of the answers Godot has none
        /// for (ServerApi.Answers.cs), the team sizes of the paid rooms (ServerApi.Config.cs) and the seat of a started paid match
        /// (ServerApi.Seat.cs; PAID_AGAIN_TEXT, PAID_MATCH_TITLE, PAID_ROOM_TEXT and PAID_WAIT_TEXT are Godot's, newer than the pin),
        /// KICK in a paid room (ServerApi.Kick.cs):
        /// Tools/ported_from/gap_money.txt. The money parts before the first answer and what the phone keeps for them
        /// (ServerApi.Config.cs, ServerApi.Kept.cs), a phone no account is made for (ServerApi.NoAccount.cs), the question ARE YOU
        /// 18 OR OLDER? (ServerApi.Adult.cs), the recovery code that comes by itself (ServerApi.CodeDue.cs): gap_doors.txt.
        static readonly string[] UNITY_ONLY = { "REPORTS_SEND_PATH", "REPORTS_PATH", "APP", "OTHER_APP", "OTHER_APP_TEXT",
            "DAY_CAP_ERR", "DAY_CAP_TEXT", "MORE_ERR_TEXT", "BANNED_UNTIL", "BANNED_FOR_GOOD", "SIZE_OFF_TEXT", "ROOMS_DAY_TEXT",
            "RESTORED_WAIT_FMT", "PAID_SIZES", "SEAT_S", "CALL_OFF_GAP_S", "CALL_OFF_TRIES", "PAID_AGAIN_TEXT",
            "PAID_MATCH_TITLE", "PAID_ROOM_TEXT", "PAID_WAIT_TEXT", "KICK_GAP_S", "REMOVED_FMT", "ROOM_OFF_FMT", "MY_ROOM_OFF_FMT",
            "MONEY_PARTS", "KEPT_PATH", "CROWDED_TEXT", "CROWDED_RETRY_S", "CROWDED_SOON_S", "ADULT_PATH", "ADULT_ERR", "ADULT_TEXT",
            "CODE_AFTER_MS" };

        [Test]
        public void EveryConstIsGodots()
        {
            var golden = Golden.Obj(Golden.Load("consts.json")["consts"]);
            var mine = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (FieldInfo f in typeof(ServerApi).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (UpperSnake.IsMatch(f.Name) && (f.IsLiteral || f.IsInitOnly))
                    mine[f.Name] = f.GetValue(null);
            }
            foreach (string name in UNITY_ONLY)
            {
                Assert.That(mine.ContainsKey(name), Is.True, name + ": a Unity-only const ServerApi has (else take it off UNITY_ONLY)");
                Assert.That(golden.ContainsKey(name), Is.False, name + ": Godot has it now, so it is no longer Unity's own: compare it");
            }
            var missing = new List<string>();
            foreach (string name in golden.Keys)
            {
                if (!mine.ContainsKey(name))
                    missing.Add(name);
            }
            var extra = new List<string>();
            foreach (string name in mine.Keys)
            {
                if (!golden.ContainsKey(name) && Array.IndexOf(UNITY_ONLY, name) < 0)
                    extra.Add(name);
            }
            Assert.That(missing, Is.Empty, "Godot's consts ServerApi lacks");
            Assert.That(extra, Is.Empty, "ServerApi consts Godot does not have (a Unity-only one goes on UNITY_ONLY with its block in unity_only.txt or its lane's tracker)");
            Assert.That(golden.Count, Is.EqualTo(97), "server_api.gd's consts at the pin 2e3ed58 (1.14.1 added DEAD_BASE_URL and UPDATE_HOSTS)");
            foreach (var kv in golden)
            {
                if (NOT_AS_GODOT.TryGetValue(kv.Key, out var change))
                {
                    Assert.That(Golden.Str(kv.Value), Is.EqualTo(GodotText(change.godot)), kv.Key + ": Godot's, at the pin");
                    Assert.That(mine[kv.Key], Is.EqualTo(change.ours), kv.Key + ": not as Godot on purpose");
                    continue;
                }
                if (LISTS_NOT_AS_GODOT.TryGetValue(kv.Key, out var lists))
                {
                    Assert.That(Golden.Str(kv.Value), Is.EqualTo(lists.godot), kv.Key + ": Godot's, at the pin");
                    Assert.That(GodotText(mine[kv.Key]), Is.EqualTo(lists.ours), kv.Key + ": not as Godot on purpose");
                    continue;
                }
                Assert.That(GodotText(mine[kv.Key]), Is.EqualTo(Golden.Str(kv.Value)), kv.Key);
            }
        }

        /// The consts that are not Godot's on purpose: [Godot's value, this game's]. OWNER CHANGE 15 Dec: PLAY WITHOUT
        /// INTERNET is hidden in this game (UI's LobbyRules.LAN_SHOWN), so no text promises it: TRAINING instead. SERVER IS FULL:
        /// Godot's words call the game a private test (gap_money.txt SERVER IS FULL).
        internal static readonly Dictionary<string, (string godot, string ours)> NOT_AS_GODOT = new Dictionary<string, (string godot, string ours)>(StringComparer.Ordinal)
        {
            ["SERVER_FULL_FMT"] = ("SERVER IS FULL: THIS IS A PRIVATE TEST (%d PLAYERS MAX). THE GAME ASKS AGAIN THE NEXT TIME IT STARTS.",
                "SERVER IS FULL (%d PLAYERS MAX). THE GAME ASKS AGAIN THE NEXT TIME IT STARTS."),
            ["SERVER_FULL_TEXT"] = ("SERVER IS FULL: THIS IS A PRIVATE TEST (100 PLAYERS MAX). THE GAME ASKS AGAIN THE NEXT TIME IT STARTS.",
                "SERVER IS FULL (100 PLAYERS MAX). THE GAME ASKS AGAIN THE NEXT TIME IT STARTS."),
            ["UPDATE_OFFLINE"] = ("PRACTICE AND PLAY WITHOUT INTERNET STILL WORK.", "TRAINING STILL WORKS."),
            // (it names no diamonds: it also shows while no money part does, gap_doors.txt)
            ["UPDATE_TEXT"] = ("A NEW VERSION OF THE GAME IS OUT. UPDATE IT TO PLAY ONLINE AND USE YOUR COINS AND DIAMONDS: THEY ARE SAFE ON THE SERVER.",
                "A NEW VERSION OF THE GAME IS OUT. UPDATE IT TO PLAY ONLINE AND USE YOUR COINS: EVERYTHING YOU HAVE IS SAFE ON THE SERVER."),
        };

        /// The same for lists, as text. TRANSACTIONS > ADDED shows the coins the server gives a new player and every day as well:
        /// they are coins that were added.
        static readonly Dictionary<string, (string godot, string ours)> LISTS_NOT_AS_GODOT = new Dictionary<string, (string godot, string ours)>(StringComparer.Ordinal)
        {
            ["TX_ADDED_ONLY"] = ("[\"bonus\",\"admin_bonus\"]", "[\"bonus\",\"admin_bonus\",\"start\",\"daily\"]"),
            ["TX_FILTERS"] = ("{\"added\":[\"buy\",\"test\",\"bonus\",\"admin_bonus\"],\"all\":[],\"matches\":[\"fee\",\"prize\",\"refund\"],\"withdrawals\":[\"withdraw\",\"withdraw_back\"]}",
                "{\"added\":[\"buy\",\"test\",\"bonus\",\"admin_bonus\",\"start\",\"daily\"],\"all\":[],\"matches\":[\"fee\",\"prize\",\"refund\"],\"withdrawals\":[\"withdraw\",\"withdraw_back\"]}"),
        };

        [Test]
        public void VersionCodeIsTheGodotGamesAndTheVersionNameIsBuildInfos()
        {
            // tests/server_unit.gd _version: VERSION_CODE is export_presets.cfg's version/code (32 at the pin 2e3ed58,
            // 1.14.1; so is BuildInfo.VersionCode, core's copy of both numbers), and hello says the version name
            Assert.That(ServerApi.VERSION_CODE, Is.EqualTo(32));
            Assert.That(ServerApi.VERSION_CODE, Is.EqualTo(WolfArena.Core.BuildInfo.VersionCode));
            Assert.That(Golden.Str(Golden.Load("signing.json")["version_name"]), Is.EqualTo(WolfArena.Core.BuildInfo.Version));
        }

        /// A C# const as Godot's JSON.stringify writes the GDScript one (sorted keys, no spaces); ServerRestoreGoldenTests too.
        internal static string GodotText(object v)
        {
            switch (v)
            {
                case string s:
                    return Quote(s);
                case long n:
                    return n.ToString(CultureInfo.InvariantCulture);
                case double d:
                    // (the consts' floats are whole, or 1.5: Godot writes a whole float with ".0")
                    return d == Math.Floor(d) ? d.ToString("0", CultureInfo.InvariantCulture) + ".0" : d.ToString("R", CultureInfo.InvariantCulture);
                case IReadOnlyList<long> ints:
                    return "[" + string.Join(",", Map(ints, x => GodotText(x))) + "]";
                case IReadOnlyList<string> texts:
                    return "[" + string.Join(",", Map(texts, Quote)) + "]";
                case IReadOnlyList<(string id, long coins, long inr)> packs:
                    return "[" + string.Join(",", Map(packs, p => "{\"coins\":" + GodotText(p.coins) + ",\"id\":" + Quote(p.id) + ",\"inr\":" + GodotText(p.inr) + "}")) + "]";
                case IReadOnlyDictionary<string, string> words:
                    return Dict(words, Quote);
                case IReadOnlyDictionary<string, IReadOnlyList<string>> lists:
                    return Dict(lists, GodotText);
            }
            throw new ArgumentException("a const of a kind this test does not write: " + v?.GetType());
        }

        static string Dict<T>(IReadOnlyDictionary<string, T> d, Func<T, string> value)
        {
            var keys = new List<string>(d.Keys);
            keys.Sort(StringComparer.Ordinal);
            return "{" + string.Join(",", Map(keys, k => Quote(k) + ":" + value(d[k]))) + "}";
        }

        static List<string> Map<T>(IEnumerable<T> items, Func<T, string> f)
        {
            var list = new List<string>();
            foreach (T x in items)
                list.Add(f(x));
            return list;
        }

        static string Quote(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\')
                    sb.Append('\\');
                sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
