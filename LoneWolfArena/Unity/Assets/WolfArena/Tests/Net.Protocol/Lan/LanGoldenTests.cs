// The lan lane, STEP 1: the port's PLAY WITHOUT INTERNET protocol (Scripts/Net.Protocol/Lan: Lan.cs, LanPairing.cs)
// against Godot's own answers (Goldens/Lan/lan.json, make_lan.gd at main a404eb58), under the golden's protocol number
// (the Unity game has its own, so a Unity phone and a Godot phone never pair): the constants, what the local match
// changes of Cloud, the pairing keys, the texts the pairing signs, the room keys, the frames, the host's beacons and a
// JOIN's question byte for byte, every datagram read_beacon, is_seek and other_seek were given (those of other versions
// of the game too: UPDATE NEEDED), the versions and optional features as they come from the network (version_text,
// caps_ok, caps_of, shared_caps), what the page says of another version (update_text, line_for), and Godot's host's
// answer (with its room keys) to every pairing message of Godot's guest.
// The outfits main added after SaveTables' first table (blaze, phantom, strike: SaveTables has them since the wardrobe
// save fix) are in every row and have a test of their own.
// Beside it Goldens/Lan/lan_main.json (make_lan_main.gd, the same main): read_json for every datagram and message above
// and a stranger's junk (each read without a log line), _numbers_tame, and is_seek of a JOIN's question changed in every
// way. What the port does not take from lan.gd: PROTOCOL (the Unity game's own:
// TheProtocolIsTheUnityGamesOwnAboveEveryGodotOne; the golden's phones speak Godot's, Proto) and the word for a pairing
// message of another protocol ("version", where Godot says "bad": OtherProtocols).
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

        /// The protocol lan.json's datagrams and messages carry: Godot's.
        static long GodotProto => GV.Int(LanGolden.Section("constants")["PROTOCOL"]);

        /// A Lan as Game.lan_service() makes it, speaking the golden's protocol (Godot's: the Unity game's own is
        /// Lan.PROTOCOL, which no Godot phone speaks).
        Lan NewLan(string key)
        {
            Lan lan = LanGolden.NewLan(clock, files, game, log, key);
            lan.Proto = GodotProto;
            return lan;
        }

        // ---------------------------------------------------------------- the file

        [Test]
        public void TheGoldenIsOfLanGdAtMain()
        {
            Assert.That(LanGolden.Data.Get("main"), Is.EqualTo(LanGolden.Main));
            GDict sources = LanGolden.Section("sources");
            Assert.That(sources.Get("scripts/lan.gd"), Is.EqualTo(LanGolden.LanGdCommit), "lan.gd's last commit at main");
            Assert.That(sources.Get("scripts/lobby_lan.gd"), Is.EqualTo(LanGolden.LobbyLanGdCommit));
            Assert.That(sources.Get("tests/lan_unit_check.gd"), Is.EqualTo(LanGolden.LanCheckCommit));
            // lan_main.json: the quiet reader and the seek, the same main
            Assert.That(LanGolden.Quiet.Get("main"), Is.EqualTo(LanGolden.Main));
            GDict quiet = LanGolden.QuietSection("sources");
            Assert.That(quiet.Get("scripts/lan.gd"), Is.EqualTo(LanGolden.LanGdCommit), "lan.gd's last commit at main " + LanGolden.Main);
            Assert.That(quiet.Get("tests/lan_unit_check.gd"), Is.EqualTo(LanGolden.LanCheckCommit));
            Assert.That(GV.Int(LanGolden.QuietSection("constants")["PROTOCOL"]), Is.EqualTo(GodotProto));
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
                ["PAIR_WAIT_MS"] = Lan.PAIR_WAIT_MS, ["ACCEPT_WAIT_MS"] = Lan.ACCEPT_WAIT_MS, ["WRONG_GAP_MS"] = Lan.WRONG_GAP_MS,
                ["LOCK_MS"] = Lan.LOCK_MS, ["MAX_QUEUE"] = Lan.MAX_QUEUE, ["MAX_DATAGRAM"] = Lan.MAX_DATAGRAM,
                ["MAX_HOSTS"] = Lan.MAX_HOSTS, ["MAX_PENDING"] = Lan.MAX_PENDING, ["STRETCH"] = Lan.STRETCH, ["CAPS_MAX"] = Lan.CAPS_MAX,
                ["Cloud.MAX_MESSAGE"] = Cloud.MAX_MESSAGE, ["Cloud.SILENCE_MS"] = Cloud.SILENCE_MS, ["Cloud.AWAY_MS"] = Cloud.AWAY_MS,
                ["Cloud.AWAY_GRACE_MS"] = Cloud.AWAY_GRACE_MS, ["Cloud.SELF_GRACE_MS"] = Cloud.SELF_GRACE_MS,
            };
            Assert.That(c.Count, Is.EqualTo(want.Count + 1), "every constant of the golden is checked (PROTOCOL below)");
            Assert.That(c.Has("PROTOCOL"), Is.True);
            foreach (var kv in want)
                Assert.That(GV.Int(c[kv.Key]), Is.EqualTo(kv.Value), kv.Key);
            Assert.That(Lan.CAPS, Is.EqualTo(LanGolden.TextsOf(LanGolden.Section("app")["caps"])), "CAPS: no optional feature yet, as Godot's");
        }

        [Test]
        public void TheProtocolIsTheUnityGamesOwnAboveEveryGodotOne()
        {
            // The one deliberate difference from lan.gd's constants (Tools/ported_from/lan.txt, the 21 Dec LAN fixes):
            // phones of two protocols never pair, and lan.gd keeps the Godot game's numbers below 100 ("the Unity game's
            // start at 100, so the two engines never pair": LanUnitTests TheProtocolIsTheUnityGamesOwn).
            Assert.That(GodotProto, Is.LessThan(Lan.PROTOCOL), "lan.json's (main " + LanGolden.Main + ")");
            // So a Unity phone joins no Godot phone and lets none in, and says why: a Godot host is listed as UPDATE
            // NEEDED, a Godot phone that looks for games is noticed, its pairing is refused by that reason.
            Lan unity = LanGolden.NewLan(clock, files, game, log, "key1_private");
            Assert.That(unity.Proto, Is.EqualTo(Lan.PROTOCOL), "a Lan speaks the Unity game's own");
            Assert.That(GV.Int(unity.Beacon()["lw"]), Is.EqualTo(Lan.PROTOCOL), "its beacon says so");
            int listedByGodot = 0, seeksOfGodot = 0, pairsOfGodot = 0;
            foreach (List<object> r in LanGolden.Rows("read_beacon"))
            {
                var godot = (GDict)GodotJson.ParseString(GV.Str(r[2]));
                if (godot.IsEmpty() || godot.Has("update"))
                    continue;
                listedByGodot++;
                Assert.That(GodotJson.Stringify(Lan.ReadBeacon(LanGolden.Hex(r[1]), game)), Is.EqualTo(GodotJson.Stringify(new GDict
                {
                    ["id"] = godot["id"], ["name"] = godot["name"], ["v"] = godot["v"], ["proto"] = GodotProto, ["update"] = true,
                })), "a Godot host's beacon " + GV.Str(r[0]));
            }
            foreach (List<object> r in LanGolden.QuietRows("is_seek"))
            {
                if (!(bool)r[2])
                    continue;
                seeksOfGodot++;
                Assert.That(unity.IsSeek(LanGolden.Hex(r[1])), Is.False, "a Godot phone's seek " + GV.Str(r[0]));
                Assert.That(unity.OtherSeek(LanGolden.Hex(r[1])), Is.EqualTo(GodotProto), "a Godot phone's seek " + GV.Str(r[0]));
            }
            unity.Role = "host";
            unity.ShowNewCode();
            foreach (GDict c in LanGolden.Rows("check_pair"))
            {
                if (!GV.Truthy(((GDict)c["answer"]).Get("ok")))
                    continue;
                pairsOfGodot++;
                Assert.That(unity.CheckPairFrame(GStr.Utf8(GV.Str(c["message"]))).Get("why"), Is.EqualTo("version"),
                    "a Godot guest's pairing message " + GV.Str(c["name"]));
            }
            Assert.That(listedByGodot, Is.GreaterThan(0));
            Assert.That(seeksOfGodot, Is.GreaterThan(0));
            Assert.That(pairsOfGodot, Is.GreaterThan(0));
            // And a Godot phone says the same of a Unity one: main's lan.gd lists another protocol's host (the golden's row
            // of protocol 100) and notices its question.
            Assert.That(Row("read_beacon", "protocol_100")[2], Does.Contain("\"proto\":100").And.Contain("\"update\":true"));
            Assert.That(GV.Int(Row("is_seek", "protocol_100")[3]), Is.EqualTo(Lan.PROTOCOL));
        }

        /// The golden's row `name` of a section whose rows begin with their name.
        static List<object> Row(string section, string name)
        {
            foreach (List<object> r in LanGolden.Rows(section))
            {
                if (GV.Str(r[0]) == name)
                    return r;
            }
            Assert.Fail(section + " has no row " + name);
            return null;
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
            var rows = LanGolden.Rows("pair_text");
            Assert.That(rows.Count, Is.EqualTo(5));
            foreach (List<object> r in rows)
            {
                List<string> caps = LanGolden.TextsOf(r[6]);
                string text = Lan.PairText(GV.Str(r[0]), GV.Str(r[1]), GV.Str(r[2]), GV.Str(r[3]), GV.Str(r[4]), GV.Str(r[5]), caps);
                Assert.That(text, Is.EqualTo(GV.Str(r[7])));
                if (caps.Count == 0)
                    Assert.That(Lan.PairText(GV.Str(r[0]), GV.Str(r[1]), GV.Str(r[2]), GV.Str(r[3]), GV.Str(r[4]), GV.Str(r[5])),
                        Is.EqualTo(GV.Str(r[7])), "no caps: an empty last field");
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
            host.Version = GV.Str(LanGolden.Section("app")["version"]);
            Assert.That(host.AppVersion(), Is.EqualTo(host.Version));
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
        public void AJoinsQuestionIsGodotsByteForByte()
        {
            Lan guest = NewLan("key2_private");
            guest.Version = GV.Str(LanGolden.Section("app")["version"]);
            var rows = LanGolden.Rows("seek_msg");
            Assert.That(rows.Count, Is.EqualTo(3));
            foreach (List<object> r in rows)
            {
                guest.SeekN = GV.Str(r[0]);
                Assert.That(LanGolden.Hex(LanGolden.Bytes(guest.SeekMsg())), Is.EqualTo(GV.Str(r[1])), "seek_msg of " + GV.Str(r[0]));
            }
        }

        [Test]
        public void ReadBeaconGivesWhatGodotGave()
        {
            var rows = LanGolden.Rows("read_beacon");
            Assert.That(rows.Count, Is.EqualTo(83));
            var failures = new List<string>();
            int listed = 0, update = 0;
            foreach (List<object> r in rows)
            {
                string want = GV.Str(r[2]);
                GDict b = Lan.ReadBeacon(LanGolden.Hex(r[1]), game, GodotProto);
                string got = GodotJson.Stringify(b);
                if (got != want)
                    failures.Add(GV.Str(r[0]) + ": " + got + " (Godot: " + want + ")");
                if (Lan.NeedsUpdate(b))
                    update++;
                else if (!b.IsEmpty())
                    listed++;
            }
            Assert.That(failures, Is.Empty);
            Assert.That(listed, Is.GreaterThan(10), "hosts to join");
            Assert.That(update, Is.GreaterThan(10), "hosts of another version");
        }

        // ---------------------------------------------------------------- other versions of the game

        [Test]
        public void OtherSeekAndIsSeekGiveWhatGodotGave()
        {
            Lan host = NewLan("key1_private");
            host.SeekN = GV.Str(LanGolden.QuietSection("seek")["own_n"]);
            var rows = LanGolden.Rows("is_seek");
            Assert.That(rows.Count, Is.EqualTo(26));
            var failures = new List<string>();
            foreach (List<object> r in rows)
            {
                byte[] pkt = LanGolden.Hex(r[1]);
                if (host.IsSeek(pkt) != (bool)r[2])
                    failures.Add(GV.Str(r[0]) + ": is_seek " + r[2] + " in Godot");
                if (host.OtherSeek(pkt) != GV.Int(r[3]))
                    failures.Add(GV.Str(r[0]) + ": other_seek " + host.OtherSeek(pkt) + " (Godot: " + r[3] + ")");
            }
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void TheVersionAndTheCapsAreReadAsGodots()
        {
            var failures = new List<string>();
            var versions = LanGolden.Rows("version_text");
            Assert.That(versions.Count, Is.EqualTo(18));
            foreach (List<object> r in versions)
            {
                string got = Lan.VersionText(GodotJson.ParseString(GV.Str(r[0])));
                if (got != GV.Str(r[1]))
                    failures.Add("version_text(" + GV.Str(r[0]) + "): " + got + " (Godot: " + GV.Str(r[1]) + ")");
            }
            var caps = LanGolden.Rows("caps");
            Assert.That(caps.Count, Is.EqualTo(22));
            foreach (List<object> r in caps)
            {
                object v = GodotJson.ParseString(GV.Str(r[0]));
                if (Lan.CapsOk(v) != (bool)r[1])
                    failures.Add("caps_ok(" + GV.Str(r[0]) + ") is " + r[1] + " in Godot");
                Assert.That(Lan.CapsOf(v), Is.EqualTo(LanGolden.TextsOf(r[2])), "caps_of(" + GV.Str(r[0]) + ")");
            }
            var shared = LanGolden.Rows("shared_caps");
            Assert.That(shared.Count, Is.EqualTo(7));
            foreach (List<object> r in shared)
                Assert.That(Lan.SharedCaps(LanGolden.TextsOf(r[0]), LanGolden.TextsOf(r[1])), Is.EqualTo(LanGolden.TextsOf(r[2])),
                    "shared_caps(" + GodotJson.Stringify(r[0]) + ", " + GodotJson.Stringify(r[1]) + ")");
            Assert.That(failures, Is.Empty);
        }

        [Test]
        public void ThePageSaysOfAnotherVersionWhatGodotsSays()
        {
            GDict texts = LanGolden.Section("texts");
            var rows = (List<object>)texts["update_text"];
            Assert.That(rows.Count, Is.EqualTo(7));
            foreach (List<object> r in rows)
            {
                var h = new GDict { ["name"] = "X", ["proto"] = GV.Int(r[0]), ["v"] = GV.Str(r[1]), ["update"] = true };
                Assert.That(LanTexts.UpdateText(h, GV.Int(r[2])), Is.EqualTo(GV.Str(r[3])));
            }
            Assert.That(LanTexts.OTHER_VERSION_LOOKING, Is.EqualTo(GV.Str(texts["host_other_seek"])));
            Assert.That(LanTexts.WAITING, Is.EqualTo(GV.Str(texts["host_waiting"])));
            Assert.That(LanTexts.ALL_NEED_UPDATE, Is.EqualTo(GV.Str(texts["join_all_update"])));
            Assert.That(LanTexts.TAP_A_GAME, Is.EqualTo(GV.Str(texts["join_one_playable"])));
        }

        [Test]
        public void ReadJsonReadsWhatGodotReadAndLogsNothing()
        {
            // main's read_json for every datagram and message of lan.json and a stranger's junk (lan_unit_check.gd's
            // _quiet, _unclosed and _nul_flood; the probe's datagrams of 21 Dec: one of \u0000 escapes logged 229 lines)
            var heard = new RecordingLog();
            Services.Register<ILog>(heard);
            var rows = LanGolden.QuietRows("read_json");
            Assert.That(rows.Count, Is.EqualTo(196));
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
            // main's is_seek (lan_main.json): a seek of main's shape ({lw, t "seek", n: 16 lower-case hex digits, v}), each
            // with one thing changed, and lan.json's seeks, asked of a host of lan.json's protocol whose own last JOIN's
            // number is seek.own_n
            GDict seek = LanGolden.QuietSection("seek");
            Lan host = NewLan("key1_private");
            Assert.That(host.Cloud.MyId, Is.EqualTo(GV.Str(LanGolden.Section("keys")["host_id"])));
            host.SeekN = GV.Str(seek["own_n"]);
            var rows = LanGolden.QuietRows("is_seek");
            Assert.That(rows.Count, Is.EqualTo(58));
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
            // every seek of lan.json is there, its bytes and its answer the same
            foreach (List<object> r in LanGolden.Rows("is_seek"))
            {
                string name = "golden/" + GV.Str(r[0]);
                Assert.That(answers.ContainsKey(name), Is.True, name);
                Assert.That(answers[name][1], Is.EqualTo(r[1]), name + ": lan.json's bytes");
                Assert.That(answers[name][2], Is.EqualTo(r[2]), name + ": lan.json's answer");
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

        /// The pairing messages of another protocol: the port's host says so ("version": Unity only,
        /// Tools/ported_from/gap_lan_page.txt), where Godot's answers "bad".
        static readonly List<string> OtherProtocols = new List<string> { "protocol_2", "protocol_100" };

        /// One check_pair case on the host (key1) in the case's state, its message read as _poll_server reads the frame
        /// (read_json: CheckPairFrame); "" when the port answered as Godot (but for the word for another protocol).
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
            // (each case starts past the gap between two tries and the lock, with no guest asking, as make_lan.gd's)
            host.NextCheckMs = 0;
            host.LockUntil = 0;
            host.Asking = null;
            var blocked = (List<object>)s["blocked"];
            foreach (object id in blocked)
                game.Block(GV.Str(id), "GUEST");
            int changes = 0;
            Action count = () => changes++;
            host.CodeChanged += count;
            GDict r;
            try
            {
                r = host.CheckPairFrame(GStr.Utf8(GV.Str(c["message"])));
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
            string got = Answer(r);
            string want = GodotJson.Stringify(c["answer"]);
            if (OtherProtocols.Contains(name))
            {
                if (GV.Str(((GDict)c["answer"]).Get("why")) != "bad")
                    why.Add("Godot no longer says bad of another protocol: " + want);
                want = GodotJson.Stringify(new GDict { ["ok"] = false, ["why"] = "version" });
            }
            long wantTries = GV.Int(c["tries"]);
            bool wantChanged = (bool)c["code_changed"];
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
            Assert.That(rows.Count, Is.EqualTo(48));
            var failures = new List<string>();
            int others = 0;
            foreach (GDict c in rows)
            {
                string f = CheckPairCase(host, c);
                if (f != "")
                    failures.Add(f);
                if (OtherProtocols.Contains(GV.Str(c["name"])))
                    others++;
            }
            Assert.That(failures, Is.Empty);
            Assert.That(others, Is.EqualTo(OtherProtocols.Count), "the messages of another protocol are in the golden");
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
