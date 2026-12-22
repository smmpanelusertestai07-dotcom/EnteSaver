// The lan lane, STEP 1: the port's PLAY WITHOUT INTERNET protocol (Scripts/Net.Protocol/Lan: Lan.cs, LanPairing.cs)
// against Godot's own answers (Goldens/Lan/lan.json, make_lan.gd at main b2353d6), under the golden's protocol number
// (the Unity game has its own, so a Unity phone and a Godot phone never pair): the constants, what the local match
// changes of Cloud, the pairing keys, the texts the pairing signs, the room keys, the frames, the host's beacons byte
// for byte, every datagram read_beacon and is_seek were given, and Godot's host's answer (with its room keys) to every
// pairing message of Godot's guest.
// The outfits main added after SaveTables' first table (blaze, phantom, strike: SaveTables has them since the wardrobe
// save fix) are in every row and have a test of their own.
// The 21 Dec LAN fixes: what the port took from main a685a805 (Goldens/Lan/lan_main.json, make_lan_main.gd) against
// Godot's answers there: read_json for every datagram and message above and a stranger's junk (each read without a log
// line), _numbers_tame, and is_seek of main's seek (a random number, never the player id). Where main's reader drops
// what that main read (bytes that are not ASCII; since then a protocol or a port that is no whole number, a key text
// not of the one form the game writes, a tag in capitals), the rows above expect main's answer. The one constant the port does
// not take from lan.gd is PROTOCOL (the Unity game's own: TheProtocolIsTheUnityGamesOwnAboveEveryGodotOne); the
// golden's phones speak Godot's (Proto).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    [Category("Golden")]
    public class LanGoldenTests
    {
        FakeClock clock;
        MemoryFileStore files;
        RecordingLog log;
        GameState game;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock();
            files = new MemoryFileStore();
            log = new RecordingLog();
            game = new GameState(files, clock, null, log);
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        /// The protocol lan.json's datagrams and messages carry: Godot's at main b2353d6.
        static long GodotProto => GV.Int(LanGolden.Section("constants")["PROTOCOL"]);

        /// A Lan as Game.lan_service() makes it, speaking the golden's protocol (Godot's: the Unity game's own is
        /// Lan.PROTOCOL, which no Godot phone speaks).
        Lan NewLan(string key)
        {
            Lan lan = LanGolden.NewLan(clock, files, game, log, key);
            lan.Proto = GodotProto;
            return lan;
        }

        /// What Godot gave for a datagram at main b2353d6 (`pin`), or {} where main a685a805's read_json reads nothing of
        /// it (lan_main.json's row `name`): main's answer.
        static string MainAnswer(string name, byte[] bytes, string pin) => LanGolden.QuietRead(name, bytes) == "{}" ? "{}" : pin;

        /// Whether `b` holds a byte main's read_json drops a message for (a NUL, or one outside ASCII).
        static bool NotAscii(byte[] b) => Array.Exists(b, c => c == 0 || c > 0x7F);

        // ---------------------------------------------------------------- the file

        [Test]
        public void TheGoldenIsOfLanGdAtMain()
        {
            Assert.That(LanGolden.Data.Get("main"), Is.EqualTo(LanGolden.Main));
            GDict sources = LanGolden.Section("sources");
            Assert.That(sources.Get("scripts/lan.gd"), Is.EqualTo(LanGolden.LanGdCommit), "lan.gd's last commit at main");
            Assert.That(sources.Get("tests/lan_unit_check.gd"), Is.EqualTo(LanGolden.LanGdCommit));
            // lan_main.json: main's quiet reader and seek
            Assert.That(LanGolden.Quiet.Get("main"), Is.EqualTo(LanGolden.QuietMain));
            GDict now = LanGolden.QuietSection("sources");
            Assert.That(now.Get("scripts/lan.gd"), Is.EqualTo(LanGolden.QuietLanGdCommit), "lan.gd's last commit at main " + LanGolden.QuietMain);
            Assert.That(now.Get("tests/lan_unit_check.gd"), Is.EqualTo(LanGolden.QuietLanGdCommit));
            Assert.That(GV.Int(LanGolden.QuietSection("seek")["protocol"]), Is.EqualTo(GodotProto),
                "lan_main.json's is_seek rows were asked of a host of lan.json's protocol");
        }

        // ---------------------------------------------------------------- constants and Cloud's rules

        [Test]
        public void TheConstantsAreLanGds()
        {
            GDict c = LanGolden.Section("constants");
            // (all but PROTOCOL, the Unity game's own: TheProtocolIsTheUnityGamesOwnAboveEveryGodotOne)
            var want = new Dictionary<string, long>
            {
                ["DISCOVERY_PORT"] = Lan.DISCOVERY_PORT, ["GAME_PORT"] = Lan.GAME_PORT,
                ["CODE_DIGITS"] = Lan.CODE_DIGITS, ["MAX_TRIES"] = Lan.MAX_TRIES, ["HOST_TIMEOUT_MS"] = Lan.HOST_TIMEOUT_MS,
                ["PAIR_WAIT_MS"] = Lan.PAIR_WAIT_MS, ["MAX_DATAGRAM"] = Lan.MAX_DATAGRAM, ["MAX_HOSTS"] = Lan.MAX_HOSTS,
                ["MAX_PENDING"] = Lan.MAX_PENDING, ["STRETCH"] = Lan.STRETCH,
                ["Cloud.MAX_MESSAGE"] = Cloud.MAX_MESSAGE, ["Cloud.SILENCE_MS"] = Cloud.SILENCE_MS, ["Cloud.AWAY_MS"] = Cloud.AWAY_MS,
                ["Cloud.AWAY_GRACE_MS"] = Cloud.AWAY_GRACE_MS, ["Cloud.SELF_GRACE_MS"] = Cloud.SELF_GRACE_MS,
            };
            Assert.That(c.Count, Is.EqualTo(want.Count + 1), "every constant of the golden is checked (PROTOCOL below)");
            Assert.That(c.Has("PROTOCOL"), Is.True);
            foreach (var kv in want)
                Assert.That(GV.Int(c[kv.Key]), Is.EqualTo(kv.Value), kv.Key);
        }

        [Test]
        public void TheProtocolIsTheUnityGamesOwnAboveEveryGodotOne()
        {
            // The one deliberate difference from lan.gd's constants (Tools/ported_from/lan.txt, the 21 Dec LAN fixes):
            // phones of two protocols never pair, and lan.gd keeps the Godot game's numbers below 100 ("the Unity game's
            // start at 100, so the two engines never pair": LanUnitTests TheProtocolIsTheUnityGamesOwn). The goldens'
            // Godot numbers, at both mains, are below the port's.
            long pin = GodotProto, now = GV.Int(LanGolden.QuietSection("constants")["PROTOCOL"]);
            Assert.That(pin, Is.LessThan(Lan.PROTOCOL), "lan.json's (main " + LanGolden.Main + ")");
            Assert.That(now, Is.LessThan(Lan.PROTOCOL), "lan_main.json's (main " + LanGolden.QuietMain + ")");
            Assert.That(now, Is.GreaterThan(pin), "main's lan.gd moved on from the pin's");
            // So a Unity phone takes nothing of a Godot phone: no beacon is listed, no seek answered, no pairing taken.
            Lan unity = LanGolden.NewLan(clock, files, game, log, "key1_private");
            Assert.That(unity.Proto, Is.EqualTo(Lan.PROTOCOL), "a Lan speaks the Unity game's own");
            Assert.That(GV.Int(unity.Beacon()["lw"]), Is.EqualTo(Lan.PROTOCOL), "its beacon says so");
            int listedByGodot = 0, seeksOfGodot = 0, pairsOfGodot = 0;
            foreach (List<object> r in LanGolden.Rows("read_beacon"))
            {
                if (GV.Str(r[2]) == "{}")
                    continue;
                listedByGodot++;
                Assert.That(Lan.ReadBeacon(LanGolden.Hex(r[1]), game).Count, Is.EqualTo(0), "a Godot host's beacon " + GV.Str(r[0]));
            }
            foreach (List<object> r in LanGolden.QuietRows("is_seek"))
            {
                if (!(bool)r[2])
                    continue;
                seeksOfGodot++;
                Assert.That(unity.IsSeek(LanGolden.Hex(r[1])), Is.False, "a Godot phone's seek " + GV.Str(r[0]));
            }
            unity.Role = "host";
            unity.ShowNewCode();
            foreach (GDict c in LanGolden.Rows("check_pair"))
            {
                if (!GV.Truthy(((GDict)c["answer"]).Get("ok")))
                    continue;
                pairsOfGodot++;
                Assert.That(unity.CheckPairFrame(GStr.Utf8(GV.Str(c["message"]))).Get("why"), Is.EqualTo("bad"),
                    "a Godot guest's pairing message " + GV.Str(c["name"]));
            }
            Assert.That(listedByGodot, Is.GreaterThan(0));
            Assert.That(seeksOfGodot, Is.GreaterThan(0));
            Assert.That(pairsOfGodot, Is.GreaterThan(0));
        }

        [Test]
        public void TheLocalMatchChangesCloudsRulesAsGodot()
        {
            GDict o = LanGolden.Section("overrides");
            Lan lan = NewLan(null);
            Assert.That(lan.GraceMs(), Is.EqualTo(GV.Int(o["grace_ms"])), "grace_ms");
            Assert.That(lan.SelfGraceMs(), Is.EqualTo(GV.Int(o["self_grace_ms"])), "self_grace_ms");
            Assert.That(lan.ResumeAllowed(), Is.EqualTo((bool)o["resume_allowed"]), "resume_allowed");
            Assert.That(lan.DirectAllowed(), Is.EqualTo((bool)o["direct_allowed"]), "direct_allowed");
            Assert.That(lan.LinkTag(), Is.EqualTo(GV.Str(o["link_tag"])), "link_tag");
        }

        [Test]
        public void TheGoldenKeysGiveGodotsIds()
        {
            GDict k = LanGolden.Section("keys");
            foreach (string who in new[] { "host", "guest", "third" })
                Assert.That(NewLan(GV.Str(k[who])).Cloud.MyId, Is.EqualTo(GV.Str(k[who + "_id"])), who);
        }

        // ---------------------------------------------------------------- the pairing's keys and texts

        [Test]
        public void ThePairingKeyIsGodots()
        {
            var rows = LanGolden.Rows("pairing_key");
            Assert.That(rows.Count, Is.EqualTo(10));
            foreach (List<object> r in rows)
            {
                byte[] key = Lan.PairingKey(GV.Str(r[0]), GV.Str(r[1]), GV.Str(r[2]));
                Assert.That(LanGolden.Hex(key), Is.EqualTo(GV.Str(r[3])), "pairing_key(" + GV.Str(r[0]) + ", " + GV.Str(r[1]) + ", " + GV.Str(r[2]) + ")");
            }
        }

        [Test]
        public void ThePairTextIsGodots()
        {
            foreach (List<object> r in LanGolden.Rows("pair_text"))
            {
                string text = Lan.PairText(GV.Str(r[0]), GV.Str(r[1]), GV.Str(r[2]), GV.Str(r[3]), GV.Str(r[4]), GV.Str(r[5]));
                Assert.That(text, Is.EqualTo(GV.Str(r[6])));
            }
        }

        [Test]
        public void TheRoomKeysAreGodots()
        {
            var rows = LanGolden.Rows("room_keys");
            Assert.That(rows.Count, Is.EqualTo(5));
            foreach (List<object> r in rows)
            {
                List<object> keys = Lan.RoomKeys(LanGolden.Hex(r[0]), LanGolden.Hex(r[1]));
                string at = "room_keys(" + GV.Str(r[0]) + ", " + GV.Str(r[1]) + ")";
                Assert.That(keys.Count, Is.EqualTo(2), at);
                Assert.That(LanGolden.Hex((byte[])keys[0]), Is.EqualTo(GV.Str(r[2])), at + " aes");
                Assert.That(LanGolden.Hex((byte[])keys[1]), Is.EqualTo(GV.Str(r[3])), at + " mac");
            }
        }

        // ---------------------------------------------------------------- frames and datagrams

        [Test]
        public void AFrameIsTheBytesGodotPutOnTheConnection()
        {
            Lan lan = NewLan(null);
            var rows = LanGolden.Rows("frames");
            Assert.That(rows.Count, Is.EqualTo(8));
            foreach (List<object> r in rows)
            {
                string json = GV.Str(r[0]);
                var d = GodotJson.ParseString(json) as GDict;
                Assert.That(d, Is.Not.Null, json);
                Assert.That(GodotJson.Stringify(d), Is.EqualTo(json), "the message reads back to its JSON");
                var tcp = new RecordingTcp();
                lan.FrameTo(tcp, d);
                Assert.That(tcp.Put.Count, Is.EqualTo(1), "one put_data");
                Assert.That(LanGolden.Hex(tcp.Put[0]), Is.EqualTo(GV.Str(r[1])), GStr.Left(json, 40));
            }
        }

        [Test]
        public void TheHostsBeaconIsGodotsByteForByte()
        {
            Lan host = NewLan("key1_private");
            foreach (List<object> r in LanGolden.Rows("beacons"))
            {
                game.Profile["name"] = GV.Str(r[1]);
                game.Profile["bundle"] = GV.Str(r[2]);
                host.Role = "host";
                host.ServerPort = GV.Int(r[3]);
                host.Code = "4821";
                host.Nonce = GV.Str(r[4]);
                host.Tries = 0;
                Assert.That(LanGolden.Hex(LanGolden.Bytes(host.Beacon())), Is.EqualTo(GV.Str(r[5])), GV.Str(r[0]));
            }
        }

        /// The rows that main's read_beacon answers {} (asked of main a685a805's lan.gd), which the pin's took: a protocol or a
        /// port that is no whole number, a key text that is not of the one form the game writes (key_text_ok).
        static readonly List<string> NotOnMain = new List<string> { "lw_float", "port_float", "key_1200" };

        [Test]
        public void ReadBeaconGivesWhatGodotGave()
        {
            var rows = LanGolden.Rows("read_beacon");
            Assert.That(rows.Count, Is.EqualTo(53));
            var failures = new List<string>();
            var stricter = new List<string>();
            var dropped = new List<string>();      // (read at the pin, dropped by main's read_json: their bytes are not ASCII)
            foreach (List<object> r in rows)
            {
                string name = GV.Str(r[0]);
                byte[] pkt = LanGolden.Hex(r[1]);
                string want = MainAnswer("read_beacon/" + name, pkt, GV.Str(r[2]));
                if (want != GV.Str(r[2]))
                {
                    dropped.Add(name);
                    if (!NotAscii(pkt))
                        failures.Add(name + ": main dropped bytes that are ASCII");
                }
                else if (NotOnMain.Contains(name) && want != "{}")
                {
                    stricter.Add(name);
                    want = "{}";
                }
                string got = GodotJson.Stringify(Lan.ReadBeacon(pkt, game, GodotProto));
                if (got != want)
                    failures.Add(name + ": " + got + " (Godot: " + want + ")");
            }
            Assert.That(failures, Is.Empty);
            Assert.That(dropped.Count, Is.EqualTo(4), "the beacons whose names or nonce are not ASCII: " + string.Join(", ", dropped));
            Assert.That(stricter, Is.EquivalentTo(NotOnMain), "read at the pin, not on main");
        }

        [Test]
        public void ReadJsonReadsWhatGodotReadAndLogsNothing()
        {
            // main's read_json for every datagram and message of lan.json and a stranger's junk (lan_unit_check.gd's
            // _quiet, _unclosed and _nul_flood; the probe's datagrams of 21 Dec: one of \u0000 escapes logged 229 lines)
            var heard = new RecordingLog();
            Services.Register<ILog>(heard);
            var rows = LanGolden.QuietRows("read_json");
            Assert.That(rows.Count, Is.EqualTo(149));
            var failures = new List<string>();
            int read = 0;
            foreach (List<object> r in rows)
            {
                GDict d = Lan.ReadJson(LanGolden.Hex(r[1]));
                if (!d.IsEmpty())
                    read++;
                string got = GodotJson.Stringify(d);
                if (got != GV.Str(r[2]))
                    failures.Add(GV.Str(r[0]) + ": " + GStr.Left(got, 120) + " (Godot: " + GStr.Left(GV.Str(r[2]), 120) + ")");
            }
            Assert.That(failures, Is.Empty);
            Assert.That(heard.Lines, Is.Empty, "read_json logs nothing");
            Assert.That(read, Is.GreaterThan(0).And.LessThan(rows.Count), "some rows read, some dropped");
            GodotJson.ParseString("{");
            Assert.That(heard.Lines.Count, Is.EqualTo(1), "(the log hears a parse that logs: its own control)");
        }

        [Test]
        public void NumbersTameGivesWhatGodotGave()
        {
            var rows = LanGolden.QuietRows("numbers_tame");
            Assert.That(rows.Count, Is.EqualTo(32));
            var failures = new List<string>();
            foreach (List<object> r in rows)
            {
                string text = GV.Str(r[0]);
                if (Lan.NumbersTame(GStr.Utf8(text)) != (bool)r[1])
                    failures.Add(text + " (Godot: " + r[1] + ")");
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void IsSeekGivesWhatGodotGave()
        {
            // main's is_seek (lan_main.json): a seek of main's shape ({lw, t "seek", n: 16 lower-case hex digits}), each
            // with one thing changed, and lan.json's seeks (the pin's shape: a player id, no number), asked of a host of
            // lan.json's protocol whose own last JOIN's number is seek.own_n
            GDict seek = LanGolden.QuietSection("seek");
            Lan host = NewLan("key1_private");
            Assert.That(host.Cloud.MyId, Is.EqualTo(GV.Str(LanGolden.Section("keys")["host_id"])));
            host.SeekN = GV.Str(seek["own_n"]);
            var rows = LanGolden.QuietRows("is_seek");
            Assert.That(rows.Count, Is.EqualTo(48));
            var failures = new List<string>();
            var answers = new Dictionary<string, List<object>>();
            foreach (List<object> r in rows)
            {
                answers[GV.Str(r[0])] = r;
                if (host.IsSeek(LanGolden.Hex(r[1])) != (bool)r[2])
                    failures.Add(GV.Str(r[0]) + " (Godot: " + r[2] + ")");
            }
            Assert.That(failures, Is.Empty);
            Assert.That(answers.Values, Has.Some.Matches<List<object>>(r => (bool)r[2]), "main's own seeks are answered");
            // every seek of lan.json is there, its bytes the same: main answers none of the pin's shape
            var pin = LanGolden.Rows("is_seek");
            Assert.That(pin.Count, Is.EqualTo(16));
            foreach (List<object> r in pin)
            {
                string name = "golden/" + GV.Str(r[0]);
                Assert.That(answers.ContainsKey(name), Is.True, name);
                Assert.That(answers[name][1], Is.EqualTo(r[1]), name + ": lan.json's bytes");
                Assert.That(answers[name][2], Is.EqualTo(false), name + ": main answers no seek of the pin's shape");
            }
        }

        // ---------------------------------------------------------------- the host's answer to a pairing message

        /// check_pair's answer as the golden keeps it: the room keys as hex.
        static string Answer(GDict r)
        {
            GDict a = r.Duplicate();
            if (a.Get("keys") is List<object> keys)
                a["keys"] = new List<object> { LanGolden.Hex((byte[])keys[0]), LanGolden.Hex((byte[])keys[1]) };
            return GodotJson.Stringify(a);
        }

        /// One check_pair case on the host (key1) in the case's state, its message read as _poll_server reads the frame
        /// (main's read_json: CheckPairFrame); "" when the port answered as Godot. Where main's read_json reads nothing of
        /// the message (lan_main.json: bytes that are not ASCII), Godot's host there answers "bad" and counts no try; the
        /// tag in capitals, which the pin's host took, is a wrong code there (main's _hex_ok: lower-case hex only).
        string CheckPairCase(Lan host, GDict c)
        {
            string name = GV.Str(c["name"]);
            var s = (GDict)c["host"];
            host.Role = GV.Str(s["role"]);
            host.Code = GV.Str(s["code"]);
            host.Nonce = GV.Str(s["nonce"]);
            host.Cloud.Room = GV.Str(s["room"]);
            host.Cloud.InSession = (bool)s["in_session"];
            host.Tries = GV.Int(s["tries"]);
            // (the pin's host checked every try at once: each case starts past the gap and the lock of the 21 Dec LAN
            // fixes, with no guest asking; LanUnitTests check those)
            host.NextCheckMs = 0;
            host.LockUntil = 0;
            host.Asking = null;
            var blocked = (List<object>)s["blocked"];
            foreach (object id in blocked)
                game.Block(GV.Str(id), "GUEST");
            int changes = 0;
            Action count = () => changes++;
            host.CodeChanged += count;
            byte[] message = GStr.Utf8(GV.Str(c["message"]));
            bool unread = LanGolden.QuietRead("check_pair/" + name, message) == "{}";
            GDict r;
            try
            {
                r = host.CheckPairFrame(message);
            }
            finally
            {
                host.CodeChanged -= count;
                foreach (object id in blocked)
                    game.Unblock(GV.Str(id));
                host.Cloud.Room = "";
                host.Cloud.InSession = false;
            }
            var why = new List<string>();
            // (where main's host refuses what the pin's took: a protocol that is no whole number, a tag in capitals)
            string mainWhy = unread || name == "protocol_float" ? "bad" : name == "tag_capitals" ? "code" : "";
            string got = Answer(r);
            string want = GodotJson.Stringify(mainWhy != "" ? new GDict { ["ok"] = false, ["why"] = mainWhy } : c["answer"]);
            long wantTries = mainWhy == "bad" ? GV.Int(s["tries"]) : mainWhy == "code" ? GV.Int(s["tries"]) + 1 : GV.Int(c["tries"]);
            bool wantChanged = mainWhy == "" && (bool)c["code_changed"];
            if (unread && !NotAscii(message))
                why.Add("main read nothing of a message that is ASCII");
            if (got != want)
                why.Add("answer " + got + " (Godot: " + want + ")");
            if (host.Tries != wantTries)
                why.Add("tries " + host.Tries + " (Godot: " + wantTries + ")");
            if (changes > 0 != wantChanged)
                why.Add("code_changed " + (changes > 0) + " (Godot: " + wantChanged + ")");
            if (changes > 0 && (GStr.Length(host.Code) != Lan.CODE_DIGITS || GStr.Length(host.Nonce) != 32 || host.Tries != 0))
                why.Add("a new code " + host.Code + " and nonce " + host.Nonce + ", tries " + host.Tries);
            if (changes > 0 && host.LockUntil != clock.TicksMs + Lan.LOCK_MS)
                why.Add("no LOCK_MS after the new code (lock until " + host.LockUntil + ")");
            return why.Count == 0 ? "" : name + ": " + string.Join("; ", why);
        }

        [Test]
        public void CheckPairAnswersEveryMessageAsGodotsHost()
        {
            Lan host = NewLan("key1_private");
            var rows = LanGolden.Rows("check_pair");
            Assert.That(rows.Count, Is.EqualTo(41));
            var failures = new List<string>();
            var unread = new List<string>();       // (paired at the pin, "bad" on main: names that are not ASCII)
            foreach (GDict c in rows)
            {
                string f = CheckPairCase(host, c);
                if (f != "")
                    failures.Add(f);
                if (LanGolden.QuietRead("check_pair/" + GV.Str(c["name"]), GStr.Utf8(GV.Str(c["message"]))) == "{}")
                    unread.Add(GV.Str(c["name"]));
            }
            Assert.That(failures, Is.Empty);
            Assert.That(unread.Count, Is.EqualTo(2), "the guests' names that are not ASCII: " + string.Join(", ", unread));
        }

        [Test]
        public void TheRightCodeGivesGodotsGuestsRoomKeys()
        {
            // (make_lan.gd checked that Godot's host got its guest's keys; the port's host gets the same ones)
            Lan host = NewLan("key1_private");
            var right = (GDict)LanGolden.Rows("check_pair")[0];
            Assert.That(right["name"], Is.EqualTo("right_code"));
            Assert.That(CheckPairCase(host, right), Is.EqualTo(""));
            GDict who = (GDict)((GDict)right["answer"])["who"];
            Assert.That(who["id"], Is.EqualTo(GV.Str(LanGolden.Section("keys")["guest_id"])));
        }

        [Test]
        public void TheOutfitsMainAddedAreReadAsGodot()
        {
            Assert.That(LanGolden.OutfitKnown("blaze"), "SaveTables.BUNDLE_INFO_IDS has the outfits main added (blaze, phantom, strike)");
            Lan host = NewLan("key1_private");
            int beacons = 0, pairs = 0;
            foreach (List<object> r in LanGolden.Rows("read_beacon"))
            {
                if (GV.Str(r[0]) != "bundle_blaze")
                    continue;
                beacons++;
                Assert.That(GodotJson.Stringify(Lan.ReadBeacon(LanGolden.Hex(r[1]), game, GodotProto)), Is.EqualTo(GV.Str(r[2])));
            }
            foreach (GDict c in LanGolden.Rows("check_pair"))
            {
                if (GV.Str(c["name"]) != "outfit_blaze")
                    continue;
                pairs++;
                Assert.That(CheckPairCase(host, c), Is.EqualTo(""));
            }
            Assert.That(beacons, Is.EqualTo(1), "read_beacon's bundle_blaze case");
            Assert.That(pairs, Is.EqualTo(1), "check_pair's outfit_blaze case");
        }
    }
}
