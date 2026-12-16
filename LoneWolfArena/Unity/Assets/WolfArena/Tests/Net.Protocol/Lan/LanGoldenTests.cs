// The lan lane, STEP 1: the port's PLAY WITHOUT INTERNET protocol (Scripts/Net.Protocol/Lan: Lan.cs, LanPairing.cs)
// against Godot's own answers (Goldens/Lan/lan.json, make_lan.gd at main b2353d6), so a Unity phone and a Godot phone
// find and pair with each other: the constants, what the local match changes of Cloud, the pairing keys, the texts the
// pairing signs, the room keys, the frames, the host's beacons byte for byte, every datagram read_beacon and is_seek
// were given, and Godot's host's answer (with its room keys) to every pairing message of Godot's guest.
// The outfits main added after SaveTables' table (blaze: the data lane's, TODO(data)) are checked by their own test,
// ignored until the table has them.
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

        Lan NewLan(string key) => LanGolden.NewLan(clock, files, game, log, key);

        /// The cases whose outfit main has and SaveTables not yet (blaze; TODO(data)).
        static bool OutfitGap(string name) => (name == "bundle_blaze" || name == "outfit_blaze") && !LanGolden.OutfitKnown("blaze");

        // ---------------------------------------------------------------- the file

        [Test]
        public void TheGoldenIsOfLanGdAtMain()
        {
            Assert.That(LanGolden.Data.Get("main"), Is.EqualTo(LanGolden.Main));
            GDict sources = LanGolden.Section("sources");
            Assert.That(sources.Get("scripts/lan.gd"), Is.EqualTo(LanGolden.LanGdCommit), "lan.gd's last commit at main");
            Assert.That(sources.Get("tests/lan_unit_check.gd"), Is.EqualTo(LanGolden.LanGdCommit));
        }

        // ---------------------------------------------------------------- constants and Cloud's rules

        [Test]
        public void TheConstantsAreLanGds()
        {
            GDict c = LanGolden.Section("constants");
            var want = new Dictionary<string, long>
            {
                ["DISCOVERY_PORT"] = Lan.DISCOVERY_PORT, ["GAME_PORT"] = Lan.GAME_PORT, ["PROTOCOL"] = Lan.PROTOCOL,
                ["CODE_DIGITS"] = Lan.CODE_DIGITS, ["MAX_TRIES"] = Lan.MAX_TRIES, ["HOST_TIMEOUT_MS"] = Lan.HOST_TIMEOUT_MS,
                ["PAIR_WAIT_MS"] = Lan.PAIR_WAIT_MS, ["MAX_DATAGRAM"] = Lan.MAX_DATAGRAM, ["MAX_HOSTS"] = Lan.MAX_HOSTS,
                ["MAX_PENDING"] = Lan.MAX_PENDING, ["STRETCH"] = Lan.STRETCH,
                ["Cloud.MAX_MESSAGE"] = Cloud.MAX_MESSAGE, ["Cloud.SILENCE_MS"] = Cloud.SILENCE_MS, ["Cloud.AWAY_MS"] = Cloud.AWAY_MS,
                ["Cloud.AWAY_GRACE_MS"] = Cloud.AWAY_GRACE_MS, ["Cloud.SELF_GRACE_MS"] = Cloud.SELF_GRACE_MS,
            };
            Assert.That(c.Count, Is.EqualTo(want.Count), "every constant of the golden is checked");
            foreach (var kv in want)
                Assert.That(GV.Int(c[kv.Key]), Is.EqualTo(kv.Value), kv.Key);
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

        [Test]
        public void ReadBeaconGivesWhatGodotGave()
        {
            var rows = LanGolden.Rows("read_beacon");
            Assert.That(rows.Count, Is.EqualTo(53));
            var failures = new List<string>();
            foreach (List<object> r in rows)
            {
                string name = GV.Str(r[0]);
                if (OutfitGap(name))
                    continue;
                string got = GodotJson.Stringify(Lan.ReadBeacon(LanGolden.Hex(r[1]), game));
                if (got != GV.Str(r[2]))
                    failures.Add(name + ": " + got + " (Godot: " + GV.Str(r[2]) + ")");
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void IsSeekGivesWhatGodotGave()
        {
            Lan host = NewLan("key1_private");
            Assert.That(host.Cloud.MyId, Is.EqualTo(GV.Str(LanGolden.Section("keys")["host_id"])));
            var rows = LanGolden.Rows("is_seek");
            Assert.That(rows.Count, Is.EqualTo(16));
            foreach (List<object> r in rows)
                Assert.That(host.IsSeek(LanGolden.Hex(r[1])), Is.EqualTo((bool)r[2]), GV.Str(r[0]));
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

        /// One check_pair case on the host (key1) in the case's state; "" when the port answered as Godot.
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
            var blocked = (List<object>)s["blocked"];
            foreach (object id in blocked)
                game.Block(GV.Str(id), "GUEST");
            int changes = 0;
            Action count = () => changes++;
            host.CodeChanged += count;
            var msg = GodotJson.ParseString(GV.Str(c["message"])) as GDict;     // (as _poll_server parses the frame)
            GDict r;
            try
            {
                r = host.CheckPair(msg);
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
            string got = Answer(r), want = GodotJson.Stringify(c["answer"]);
            if (got != want)
                why.Add("answer " + got + " (Godot: " + want + ")");
            if (host.Tries != GV.Int(c["tries"]))
                why.Add("tries " + host.Tries + " (Godot: " + GV.Int(c["tries"]) + ")");
            if (changes > 0 != (bool)c["code_changed"])
                why.Add("code_changed " + (changes > 0) + " (Godot: " + c["code_changed"] + ")");
            if (changes > 0 && (GStr.Length(host.Code) != Lan.CODE_DIGITS || GStr.Length(host.Nonce) != 32 || host.Tries != 0))
                why.Add("a new code " + host.Code + " and nonce " + host.Nonce + ", tries " + host.Tries);
            return why.Count == 0 ? "" : name + ": " + string.Join("; ", why);
        }

        [Test]
        public void CheckPairAnswersEveryMessageAsGodotsHost()
        {
            Lan host = NewLan("key1_private");
            var rows = LanGolden.Rows("check_pair");
            Assert.That(rows.Count, Is.EqualTo(41));
            var failures = new List<string>();
            foreach (GDict c in rows)
            {
                if (OutfitGap(GV.Str(c["name"])))
                    continue;
                string f = CheckPairCase(host, c);
                if (f != "")
                    failures.Add(f);
            }
            Assert.That(failures, Is.Empty);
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
            if (!LanGolden.OutfitKnown("blaze"))
                Assert.Ignore("TODO(data): SaveTables.BUNDLE_INFO_IDS lacks the outfits main added (blaze, phantom, strike: "
                    + "character_model.gd's BUNDLES at main " + LanGolden.Main + "); read_beacon and check_pair give them as \"default\"");
            Lan host = NewLan("key1_private");
            foreach (List<object> r in LanGolden.Rows("read_beacon"))
            {
                if (GV.Str(r[0]) == "bundle_blaze")
                    Assert.That(GodotJson.Stringify(Lan.ReadBeacon(LanGolden.Hex(r[1]), game)), Is.EqualTo(GV.Str(r[2])));
            }
            foreach (GDict c in LanGolden.Rows("check_pair"))
            {
                if (GV.Str(c["name"]) == "outfit_blaze")
                    Assert.That(CheckPairCase(host, c), Is.EqualTo(""));
            }
        }
    }
}
