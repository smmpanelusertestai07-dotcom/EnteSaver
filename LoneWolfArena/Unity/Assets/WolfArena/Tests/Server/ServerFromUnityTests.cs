using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// The server lane's reverse golden (PLAN 3.5): the files this port writes (Goldens/Server/from_unity/: STEP 2a's
    /// recovery code and shown welcome bonus, STEP 2b's BUY COINS orders, each with its .bak; escapes and other
    /// scripts' letters; a later version's keys carried over; 1.12's single order moved into the list; STEP 3a's
    /// copies for RESTORE AFTER A REINSTALL, sealed here) read by the Godot game's own loaders at the pin
    /// (Goldens/Server/read_from_unity.gd: server_api.gd's kept_recovery, bonus_seen and kept_orders, game.gd's
    /// read_json, device_restore.gd's open_blob with the keys its derive makes from the same phone id) give what this
    /// port reads from them (from_unity/read.json, Godot's answers). To make them again: WA_WRITE_FROM_UNITY=1 with
    /// dotnet test (then TheFilesAreWhatThisBuildWrites writes the folder), then read_from_unity.gd with the folder as
    /// its argument.
    /// </summary>
    [Category("Golden")]
    public class ServerFromUnityTests
    {
        const string FOLDER = "from_unity";
        const string WRITE_ENV = "WA_WRITE_FROM_UNITY";
        const string OLD_ID = "0123456789abcdef0123456789abcdef";
        const string OID = "WA0123456789ABCDEF01234567";
        const long ORDER_AT = 1796484327693;         // (a BUY COINS order's clock, unix ms: 5 Dec 2026)
        const string PHONE = "3f9a6c1e2b7d4058";      // (restore_unit.gd's phone id ..
        const string OTHER_PHONE = "a17c09e44b2d6f38";   // .. and its other phone's)
        const string PID = "2d33ecef4c6207ffbef52a4bcd514cac";    // (an account's id in a copy)
        const string BAD_COPY = "{\"err\":\"bad\",\"fields\":{}}";

        [SetUp]
        [TearDown]
        public void ForgetQuarantines() => CarryOver.ResetForTests();     // (CarryOver.Lines: this run's, static)

        static GDict Ask(string fn, string file, string id, long at, object want)
        {
            var a = new GDict { ["fn"] = fn, ["file"] = file };
            if (id != null)
                a["id"] = id;
            if (at != long.MinValue)
                a["at"] = at;
            a["want"] = want;
            return a;
        }

        static readonly Dictionary<string, RestoreKeys> KeysMade = new Dictionary<string, RestoreKeys>(StringComparer.Ordinal);

        /// derive(id, rounds), made once a test run (ROUNDS takes a while).
        static RestoreKeys KeysOf(string id, long rounds)
        {
            string k = id + "/" + rounds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!KeysMade.TryGetValue(k, out RestoreKeys keys))
            {
                keys = DeviceRestore.Derive(id, rounds);
                KeysMade[k] = keys;
            }
            return keys;
        }

        /// open_blob's question: the copy in `file` opened with derive(id, rounds) (JSON.stringify's text of the answer).
        static GDict OpenAsk(string file, string id, long rounds, object want) =>
            new GDict { ["fn"] = "open_blob", ["file"] = file, ["id"] = id, ["rounds"] = rounds, ["want"] = want };

        /// open_blob's answer for a copy that opens to `fields` (JSON.stringify's text, keys sorted).
        static string Opens(GDict fields) => GodotJson.Stringify(new GDict { ["err"] = "", ["fields"] = fields });

        /// A copy sealed here with the IV 16 bytes from `first` on (Seal's own IV is random: a file that stays the same).
        static string Sealed(GDict fields, RestoreKeys keys, byte first)
        {
            var iv = new byte[16];
            for (int i = 0; i < 16; i++)
                iv[i] = (byte)(first + i);
            return DeviceRestore.Seal(fields, keys, iv);
        }

        /// The files as this build writes them (by name), cases.json (Godot's questions) among them. A question's
        /// "want" is the answer both games must give (none for read_json, nor for a copy only Godot's quirks decide:
        /// the JSON text of what this build reads).
        static SortedDictionary<string, byte[]> UnityWrites(out List<object> asks)
        {
            var files = new MemoryFiles();
            var clock = new TestClock();
            var api = new ServerApi(null, clock, files, null, new TestLog()) { Cloud = new GoldenCloud() };
            string id = api.Cloud.MyId;
            // the recovery code: two accounts' (the newer one's file, the older one's .bak)
            Assert.That(api.KeepRecovery("ABCD-EFGH-JKLM", OLD_ID) && api.KeepRecovery("QRST-UVWX-YZAB", id), Is.True);
            // a code and an id with escapes and other scripts' letters (what write_json escapes, and what it does not)
            string odd = "ÄÖ \"q\" \\ é/€ A\nB\u2028C\ttab ✓ 😀";
            Assert.That(api.KeepRecovery(odd, "x/y", "user://server_recovery_text.json"), Is.True);
            // a later version's keys, written back with the new code
            files.Put("user://server_recovery_newer.json", "{\"code\": \"C\", \"id\": \"abc\", \"newer\": {\"by\": \"a later version\", \"n\": 3}}");
            Assert.That(api.KeepRecovery("ABCD-EFGH-JKLM", "abc", "user://server_recovery_newer.json"), Is.True);
            // the shown welcome bonus, twice (the first as .bak); then over a later version's file
            foreach (long at in new[] { 1764900000000, 1764990000000 })
            {
                api.BonusDue = new GDict { ["d"] = 10L, ["at"] = at };
                api.BonusShown();
            }
            api.BonusPath = "user://server_bonus_newer.json";
            files.Put(api.BonusPath, "{\"at\": 1, \"id\": \"abc\", \"by\": [\"x\", true]}");
            api.BonusDue = new GDict { ["d"] = 25L, ["at"] = 9007199254740991 };      // (the biggest time a JSON number holds exactly)
            api.BonusShown();
            // the BUY COINS orders: two kept (the first list as .bak), then the first one paid
            clock.UnixMs = ORDER_AT;
            api.KeepOrder(Order(OID, 10, "10.00", "p10"));
            clock.UnixMs = ORDER_AT + 6;
            api.KeepOrder(Order("WA76543210FEDCBA9876543210", 50, "50.50", "p50"));
            api.MarkOrder(OID, "paid");
            // an order's texts with escapes and other scripts' letters (keep_order keeps any id it is given)
            api.OrderPath = "user://server_last_order_text.json";
            clock.UnixMs = ORDER_AT + 100;
            api.KeepOrder(Order("WAé\"q\"\\/€😀00000000000000000007", 5, "4.50", "pé €\n\u2028😀\t"));
            // a later version's keys, written back with the orders
            api.OrderPath = "user://server_last_order_newer.json";
            files.Put(api.OrderPath, "{\"v\": 2, \"orders\": [], \"later\": {\"by\": \"a later version\", \"n\": 3}}");
            api.KeepOrder(Order("WA00000000000000000000000A", 100, "100.00", "p100"));
            // 1.12's single order of today, moved into the list by the next order (its keys not kept)
            api.OrderPath = "user://server_last_order_112.json";
            api.TodayForTests = () => "2026-12-05";
            files.Put(api.OrderPath, "{\"oid\": \"WA00000000000000000000000B\", \"coins\": 100, \"inr\": \"100.00\", \"pack\": \"p100\", \"day\": \"2026-12-05\"}");
            clock.UnixMs = ORDER_AT + 200;
            api.KeepOrder(Order("WA00000000000000000000000C", 500, "500.00", "p500"));
            long later = ORDER_AT + 60000;
            // STEP 3a: copies for RESTORE AFTER A REINSTALL sealed here (the server keeps them; a file carries each
            // here): this phone's progress, with the profile's other keys left out; escapes and other scripts' letters;
            // every field at its limit; the shared mark; one with ROUNDS, the game's own; another phone's
            RestoreKeys keys = KeysOf(PHONE, 1000);
            GDict copy = DeviceRestore.FieldsOf(new GDict
            {
                ["name"] = "WOLFIE", ["bundle"] = "default", ["avatar"] = "wolf", ["banner"] = "hive", ["xp"] = 4321L, ["matches"] = 12L,
                ["wins"] = 7L, ["kills"] = 30L, ["friends"] = new GDict { ["f"] = new GDict { ["name"] = "FRED" } }, ["signature"] = "hello there",
            }, PID, "0f1e2d3c4b5a69788796a5b4c3d2e1f0", 1764990000000);
            files.WriteText("user://restore_copy.txt", Sealed(copy, keys, 0x10));
            GDict text = copy.Duplicate();
            text["name"] = "Jos\u00e9 \"q\" \\ \u20ac \ud83d\ude00 A\nB\u2028C\ttab \u0001/";
            text["outfit"] = "";
            text["install"] = "\u00e9\u00e9 \u2713";
            files.WriteText("user://restore_copy_text.txt", Sealed(text, keys, 0x20));
            GDict max = copy.Duplicate();
            max["name"] = string.Concat(System.Linq.Enumerable.Repeat("\ud83d\ude00", 64));
            max["avatar"] = new string('x', 64);
            max["install"] = new string('\u00e9', 64);
            foreach (string k in new[] { "xp", "matches", "wins", "kills" })
                max[k] = DeviceRestore.COUNTER_MAX;
            max["at"] = 9007199254740991;           // (the biggest time a JSON number holds exactly)
            files.WriteText("user://restore_copy_max.txt", Sealed(max, keys, 0x30));
            var mark = new GDict { ["shared"] = true, ["at"] = 1764990000000 };
            files.WriteText("user://restore_copy_mark.txt", Sealed(mark, keys, 0x40));
            files.WriteText("user://restore_copy_rounds.txt", Sealed(copy, KeysOf(PHONE, DeviceRestore.ROUNDS), 0x50));
            files.WriteText("user://restore_copy_other.txt", Sealed(copy, KeysOf(OTHER_PHONE, 1000), 0x60));
            GDict tab = copy.Duplicate();
            tab["name"] = "A\u000bB";              // (a vertical tab: JSON.stringify writes \v, which Godot's JSON reader refuses)
            files.WriteText("user://restore_copy_vt.txt", Sealed(tab, keys, 0x70));
            asks = new List<object>
            {
                Ask("kept_recovery", "server_recovery.json", id, long.MinValue, "QRST-UVWX-YZAB"),
                Ask("kept_recovery", "server_recovery.json", OLD_ID, long.MinValue, ""),
                Ask("kept_recovery", "server_recovery_text.json", "x/y", long.MinValue, odd),
                Ask("kept_recovery", "server_recovery_newer.json", "abc", long.MinValue, "ABCD-EFGH-JKLM"),
                Ask("read_json", "server_recovery.json", null, long.MinValue, null),
                Ask("read_json", "server_recovery.json.bak", null, long.MinValue, null),
                Ask("read_json", "server_recovery_newer.json", null, long.MinValue, null),
                Ask("bonus_seen", "server_bonus.json", id, 1764990000000, true),
                Ask("bonus_seen", "server_bonus.json", id, 1764900000000, false),
                Ask("bonus_seen", "server_bonus.json.bak", id, 1764900000000, true),
                Ask("bonus_seen", "server_bonus_newer.json", id, 9007199254740991, true),
                Ask("read_json", "server_bonus_newer.json", null, long.MinValue, null),
                Ask("read_json", "server_bonus_newer.json.bak", null, long.MinValue, null),
                Ask("kept_orders", "server_last_order.json", null, later, null),
                Ask("kept_orders", "server_last_order.json.bak", null, later, null),
                Ask("kept_orders", "server_last_order.json", null, ORDER_AT + ServerApi.ORDERS_AGE_MS + 1, null),
                Ask("kept_orders", "server_last_order_text.json", null, later, null),
                Ask("kept_orders", "server_last_order_newer.json", null, later, null),
                Ask("kept_orders", "server_last_order_112.json", null, later, null),
                Ask("read_json", "server_last_order.json", null, long.MinValue, null),
                Ask("read_json", "server_last_order_newer.json", null, long.MinValue, null),
                Ask("read_json", "server_last_order_112.json", null, long.MinValue, null),
                OpenAsk("restore_copy.txt", PHONE, 1000, Opens(copy)),
                OpenAsk("restore_copy.txt", OTHER_PHONE, 1000, BAD_COPY),
                OpenAsk("restore_copy.txt", PHONE, 1, BAD_COPY),
                OpenAsk("restore_copy_text.txt", PHONE, 1000, Opens(text)),
                OpenAsk("restore_copy_max.txt", PHONE, 1000, Opens(max)),
                OpenAsk("restore_copy_mark.txt", PHONE, 1000, Opens(mark)),
                OpenAsk("restore_copy_rounds.txt", PHONE, DeviceRestore.ROUNDS, Opens(copy)),
                OpenAsk("restore_copy_rounds.txt", PHONE, 1000, BAD_COPY),
                OpenAsk("restore_copy_other.txt", OTHER_PHONE, 1000, Opens(copy)),
                OpenAsk("restore_copy_other.txt", PHONE, 1000, BAD_COPY),
                OpenAsk("restore_copy_vt.txt", PHONE, 1000, null),
            };
            var output = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, byte[]> e in files.Files)
                output[e.Key.Substring("user://".Length)] = e.Value;
            var cases = new GDict { ["asks"] = asks, ["pin"] = "19eeff1", ["source"] = "Tests/Server/ServerFromUnityTests.cs" };
            output["cases.json"] = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(cases, "\t") + "\n");
            return output;
        }

        static GDict Order(string oid, long coins, string inr, string pack) =>
            new GDict { ["oid"] = oid, ["coins"] = coins, ["inr"] = inr, ["pack"] = pack };

        static string Folder() => Path.Combine(Golden.Root(), "Server", FOLDER);

        [Test]
        public void TheFilesAreWhatThisBuildWrites()
        {
            SortedDictionary<string, byte[]> made = UnityWrites(out _);
            if (Environment.GetEnvironmentVariable(WRITE_ENV) == "1")
            {
                Directory.CreateDirectory(Folder());
                foreach (string old in Directory.GetFiles(Folder()))
                    File.Delete(old);
                foreach (KeyValuePair<string, byte[]> e in made)
                    File.WriteAllBytes(Path.Combine(Folder(), e.Key), e.Value);
                Assert.Ignore(WRITE_ENV + "=1: Goldens/Server/" + FOLDER + "/ written; now run read_from_unity.gd on it");
            }
            var there = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(Folder()))
                there.Add(Path.GetFileName(path));
            var want = new SortedSet<string>(made.Keys, StringComparer.Ordinal) { "read.json" };
            Assert.That(there, Is.EqualTo(want), "Goldens/Server/" + FOLDER + "/ holds this build's files, cases.json and Godot's read.json");
            foreach (KeyValuePair<string, byte[]> e in made)
                Assert.That(File.ReadAllBytes(Path.Combine(Folder(), e.Key)), Is.EqualTo(e.Value), e.Key + ": this build writes it as it is there (else make it again)");
        }

        [Test]
        public void GodotReadsThemAsThisBuildDoes()
        {
            SortedDictionary<string, byte[]> made = UnityWrites(out List<object> asks);
            Dictionary<string, object> top = Golden.Load(FOLDER + "/read.json");
            Assert.That(top["source"], Is.EqualTo("scripts/server_api.gd, autoload/game.gd, scripts/device_restore.gd"), "read by the game's own loaders");
            var read = (List<object>)top["read"];
            Assert.That(read.Count, Is.EqualTo(asks.Count), "Godot answered every question of cases.json");
            var files = new MemoryFiles();
            foreach (KeyValuePair<string, byte[]> e in made)
                files.Files["user://" + e.Key] = e.Value;
            var api = new ServerApi(null, new TestClock(), files, null, new TestLog()) { Cloud = new GoldenCloud() };
            for (int i = 0; i < asks.Count; i++)
            {
                var ask = (GDict)asks[i];
                var godot = Golden.Obj(read[i]);
                string fn = GV.Str(ask["fn"]), file = GV.Str(ask["file"]), path = "user://" + file;
                string what = fn + " " + file + (ask.Has("id") ? " " + GV.Str(ask["id"]) : "") + (ask.Has("at") ? " " + GV.Str(ask["at"]) : "")
                    + (ask.Has("rounds") ? " " + GV.Str(ask["rounds"]) : "");
                Assert.That(Golden.Str(godot["fn"]) == fn && Golden.Str(godot["file"]) == file, Is.True, "read.json's question " + i + " is cases.json's: " + what);
                object mine;
                if (fn == "kept_recovery")
                    mine = api.KeptRecovery(GV.Str(ask["id"]), path);
                else if (fn == "bonus_seen")
                    mine = api.BonusSeen(GV.Str(ask["id"]), GV.Int(ask["at"]), path);
                else if (fn == "kept_orders")
                {
                    api.OrderPath = path;
                    mine = GodotJson.Stringify(api.KeptOrders(GV.Int(ask["at"])));
                }
                else if (fn == "open_blob")
                    mine = GodotJson.Stringify(DeviceRestore.OpenBlob(files.ReadText(path), KeysOf(GV.Str(ask["id"]), GV.Int(ask["rounds"]))));
                else
                    mine = GodotJson.Stringify(CarryOver.ReadJson(files, new TestClock(), null, path, out _, out _));
                object want = ask["want"] ?? mine;
                Assert.That(mine, Is.EqualTo(want), "this build reads " + what);
                Assert.That(godot["out"], Is.EqualTo(want), "the Godot game reads " + what);
            }
            Assert.That(CarryOver.Lines(), Is.Empty, "nothing quarantined");
        }
    }
}
