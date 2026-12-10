// Relay lane, STEP 3b: Cloud.RoomCrypto, cloud.gd's section "the room (end-to-end encrypted)" at the pin 19eeff1 as far
// as the OWNER CHANGE of 5 Dec 22:40 keeps it on the phones: _seal and _unseal (the lobby's group rooms and their voice
// topic seal and open with them, the session file's reader opens with _unseal) and end_session (forget_me, the
// connection's _process and _check_away end a session with it). Held to Godot's own answers (Goldens/Relay/
// room_crypto.txt, make_room_crypto.gd):
//   seal: _seal draws one thing at random, the IV (bytes 1-16 of the packet). Sealed from the IV of Godot's packet, the
//     C# gives Godot's packet byte for byte, for messages of every JSON shape and for keys of the wrong size: so every
//     packet this code seals is the one Godot's _seal makes from that IV, which Godot's _unseal opens as it opened its
//     own. Seal writes the sender "f" and the counter "n" into the caller's dictionary as _seal does, and Unseal opens
//     each packet to what Godot's _unseal gave ({} for a vertical tab, which Godot writes as "\v" and its own JSON
//     reader refuses, and for keys of the wrong size).
//   end: EndSession on a phone in each state end_session tells apart, every field it resets, the notice it leaves for
//     the lobby (texts word for word), what it records in the profile and the session_ended it emits.
// Not held here yet, and why: what end_session's _leave_room resets is the social lane's (STEP 2d: a stub on this
// branch; EndSessionLeavesTheRoomAsGodot runs by itself once it is merged); a counted rejoin's record goes through
// GameState (the data lane's RecordMatch and what it uses, a stub on this branch: ACountedRejoinEndedIsRecordedOnce-
// AsGodotRecordsIt runs by itself once they are merged; until then WhatAnEndRecordsIsGodots holds the record itself).
// The C# differences (OWNER CHANGE: the match room's traffic, the all-human match and the direct path are not ported):
// no "bye" goes out in the match room (EndSessionSendsNothing), and an all-human case keeps its session_multi, roster
// and host (_multi_reset), where Godot empties them.
// [Category("Golden")]: the sealed packets are what a group room's members exchange, Godot phones and Unity phones
// alike: core's IL2CPP golden runner runs these on the phone (PLAN 3.6).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public class CloudRoomCryptoTests
    {
        const long TS = 1796400000123L;   // make_room_crypto.gd's TS

        MemoryFileStore files;
        FakeClock clock;
        RecordingLog log;

        [SetUp]
        public void Fresh()
        {
            files = new MemoryFileStore();
            clock = new FakeClock();
            log = new RecordingLog();
            Services.Reset();
            CarryOver.ResetForTests();
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
        }

        // ---------------------------------------------------------------- make_room_crypto.gd's helpers

        /// _id: a player id from a readable seed.
        static string Id(string seed) => GStr.Sha256Text(seed).Substring(0, 32);

        /// _bytes: n bytes of a fixed pattern.
        static byte[] Bytes(int n, int seed)
        {
            var b = new byte[n];
            for (int i = 0; i < n; i++)
                b[i] = (byte)((i * 37 + seed * 101 + 7) % 256);
            return b;
        }

        /// _unicode: a chat line in three scripts and an emoji.
        static string Unicode() => "Wolf Arena \u2713 \u0928\u092E\u0938\u094D\u0924\u0947 \U0001F43A";

        static string Json(object v) => GodotJson.Stringify(v);

        static byte[] Part(byte[] b, int at, int size)
        {
            var part = new byte[size];
            Buffer.BlockCopy(b, at, part, 0, size);
            return part;
        }

        // ---------------------------------------------------------------- _seal

        /// The message of each "seal" case: make_room_crypto.gd's _seal_table (a whole number is a long, a float a
        /// double, an Array a List<object>, a Dictionary a GDict).
        static readonly Dictionary<string, Func<GDict>> SealTable = new Dictionary<string, Func<GDict>>(StringComparer.Ordinal)
        {
            ["beat"] = () => new GDict { ["k"] = "gbeat" },
            ["chat_unicode"] = () => new GDict { ["k"] = "gchat", ["x"] = Unicode(), ["ts"] = TS },
            ["escapes"] = () => new GDict
            {
                ["k"] = "gchat", ["x"] = "\"quoted\" back\\slash /slash\ttab\nline\rret\bbs\fff\u0001\u007Fend", ["ts"] = 0L,
            },
            ["vertical_tab"] = () => new GDict { ["k"] = "gchat", ["x"] = "a\vb", ["ts"] = 1L },
            ["roster"] = () => new GDict
            {
                ["k"] = "groster",
                ["m"] = new List<object>
                {
                    new List<object> { 0L, Id("alpha"), "ALPHA", "default", 0L },
                    new List<object> { 1L, Id("bravo"), "BRAVO", "default", 1L },
                },
                ["size"] = 2L, ["open"] = true, ["cj"] = false, ["lk"] = null,
                ["rules"] = new GDict { ["rounds"] = 3L, ["time"] = 90.5, ["map"] = "TRAINING GROUND" },
            },
            ["floats"] = () => new GDict
            {
                ["k"] = "fl", ["a"] = 0.1, ["b"] = -0.0, ["c"] = 1e20, ["d"] = 3.0, ["e"] = 1.0 / 3.0, ["g"] = -2.5e-7,
                ["h"] = 123456789.125, ["i"] = 1e-300, ["j"] = 2.0e15, ["l"] = new List<object> { 0.5, -1.25 },
            },
            ["replaced"] = () => new GDict { ["f"] = "someone else", ["n"] = 999L, ["k"] = "gend" },
            ["sorted"] = () => new GDict
            {
                ["z"] = 1L, ["a"] = 2L, ["M"] = 3L, ["\u00E9"] = 4L, ["\U0001F600"] = 5L, ["\uFFFF"] = 6L, ["10"] = 7L, ["9"] = 8L,
                [""] = 9L,
            },
            ["empty"] = () => new GDict(),
            ["whole_block"] = () => new GDict { ["k"] = "ABCDEFGHIJK" },
            ["one_byte_pad"] = () => new GDict { ["k"] = "ABCDEFGHIJ" },
            ["voice"] = () => new GDict { ["k"] = "gv", ["a"] = GStr.Base64(Bytes(60, 9)) },
            ["counter_2_40"] = () => new GDict { ["k"] = "gbeat" },
            ["counter_negative"] = () => new GDict { ["k"] = "gbeat" },
            ["aes_16"] = () => new GDict { ["k"] = "gbeat" },
            ["aes_none"] = () => new GDict { ["k"] = "gbeat" },
            ["mac_none"] = () => new GDict { ["k"] = "gbeat" },
        };

        [Test]
        public void TheGoldenIsThePinsAndTheTablesMirrorItsCases()
        {
            Assert.That(RelayGolden.RoomCases("meta")[0].Get("pin"), Is.EqualTo(RelayGolden.Pin));
            var names = new List<string>();
            foreach (GoldenLine c in RelayGolden.RoomCases("seal"))
                names.Add(c.Get("name"));
            Assert.That(names, Is.EquivalentTo(SealTable.Keys), "SealTable mirrors make_room_crypto.gd's _seal_table");
            Assert.That(RelayGolden.RoomCases("end"), Has.Count.EqualTo(16), "make_room_crypto.gd's _end_table");
        }

        [Test]
        public void SealedFromTheIvOfGodotsPacketItIsGodotsPacketByteForByte()
        {
            var phone = new Cloud(null, clock, files, null, null, log);
            var failures = new List<string>();
            var pads = new HashSet<int>();
            foreach (GoldenLine c in RelayGolden.RoomCases("seal"))
            {
                string name = c.Get("name");
                byte[] godot = GStr.FromBase64(c.Get("packet_b64"));
                Assert.That(godot.Length, Is.EqualTo((int)RelayGolden.Long(c, "size")), name);
                GDict d = SealTable[name]();
                byte[] made = phone.Seal(d, c.Get("from"), RelayGolden.Long(c, "n"), RelayGolden.Hex(c.Get("aes")),
                    RelayGolden.Hex(c.Get("mac")), Part(godot, 1, 16));
                if (RelayGolden.HexOf(made) != RelayGolden.HexOf(godot))
                    failures.Add(name + ": not Godot's packet (" + RelayGolden.Number(made.Length) + " bytes, Godot's " + RelayGolden.Number(godot.Length) + ")");
                // (_seal writes the sender and the counter into the caller's dictionary, then seals its JSON)
                if (Json(d) != RelayGolden.TextOf(c, "after_hex"))
                    failures.Add(name + ": the caller's dictionary after is " + Json(d) + ", Godot's " + RelayGolden.TextOf(c, "after_hex"));
                int text = GStr.Utf8(RelayGolden.TextOf(c, "after_hex")).Length;
                if (c.Get("mac") != "" && c.Get("aes").Length == 64)
                {
                    pads.Add(16 - text % 16);
                    if (godot.Length != 1 + 16 + (text / 16 + 1) * 16 + 32)
                        failures.Add(name + ": not 0x01 | IV | CBC | HMAC");
                }
            }
            Assert.That(failures, Is.Empty);
            Assert.That(pads, Has.Member(16), "a whole block of padding");
            Assert.That(pads, Has.Member(1), "and one byte of it");
            Assert.That(log.Lines, Is.Empty, "nothing logged");
        }

        [Test]
        public void UnsealOpensEachPacketAsGodotsUnsealDoes()
        {
            int opened = 0, refused = 0;
            foreach (GoldenLine c in RelayGolden.RoomCases("seal"))
            {
                string name = c.Get("name");
                GDict d = new Cloud(null, clock, files, null, null, log).Unseal(GStr.FromBase64(c.Get("packet_b64")),
                    RelayGolden.Hex(c.Get("aes")), RelayGolden.Hex(c.Get("mac")));
                if (c.Get("opened_hex") == "")
                {
                    Assert.That(d.Count, Is.EqualTo(0), name + ": {} as Godot's");
                    refused++;
                }
                else
                {
                    Assert.That(Json(d), Is.EqualTo(RelayGolden.TextOf(c, "opened_hex")), name);
                    opened++;
                }
            }
            Assert.That(opened, Is.EqualTo(13));
            Assert.That(refused, Is.EqualTo(4), "the vertical tab and the keys of the wrong size");
        }

        [Test]
        public void EverySealHasANewRandomIvAndIsGodotsPacketForIt()
        {
            // The game's Seal (no IV given) draws the IV (GCrypto.GenerateRandomBytes, as _crypto.generate_random_bytes):
            // two packets of one message differ from the IV on, and each is the packet Godot's _seal makes from its IV.
            var phone = new Cloud(null, clock, files, null, null, log);
            byte[] aes = Bytes(32, 7), mac = Bytes(32, 13);
            string from = Id("sender");
            byte[] a = phone.Seal(new GDict { ["k"] = "gbeat" }, from, 1, aes, mac);
            byte[] b = phone.Seal(new GDict { ["k"] = "gbeat" }, from, 1, aes, mac);
            Assert.That(a.Length, Is.EqualTo(b.Length));
            Assert.That(Part(a, 1, 16), Is.Not.EqualTo(Part(b, 1, 16)), "a new IV each time");
            Assert.That(Part(a, 17, a.Length - 17), Is.Not.EqualTo(Part(b, 17, b.Length - 17)), "so a new ciphertext and HMAC");
            foreach (byte[] p in new[] { a, b })
            {
                Assert.That(p[0], Is.EqualTo(1), "version byte 1");
                Assert.That(phone.Seal(new GDict { ["k"] = "gbeat" }, from, 1, aes, mac, Part(p, 1, 16)), Is.EqualTo(p), "the packet of its IV");
                Assert.That(Json(phone.Unseal(p, aes, mac)), Is.EqualTo("{\"f\":\"" + from + "\",\"k\":\"gbeat\",\"n\":1.0}"));
            }
            // (the counter given is the caller's: group packets count with _grp.seq, Seal takes it as it is)
            var d = new GDict { ["k"] = "gbeat" };
            phone.Seal(d, from, 1L << 40, aes, mac);
            Assert.That(d["n"], Is.EqualTo(1L << 40));
            Assert.That(d["f"], Is.EqualTo(from));
        }

        // ---------------------------------------------------------------- end_session

        /// The phone of an "end" case, in the state make_room_crypto.gd's _end_phone sets: the case's fields, and
        /// everything else end_session resets set to something it is not after. game: its GameState (null: none, nothing
        /// may be recorded).
        Cloud EndPhone(GoldenLine e, GameState game = null)
        {
            var c = new Cloud(null, clock, files, game, null, log) { MyId = Id("me") };
            c.InSession = RelayGolden.Bool(e, "in_session");
            c.Resumed = RelayGolden.Bool(e, "resumed");
            if (e.Get("listens") == "event_received")
                c.EventReceived += (k, data) => { };
            else if (e.Get("listens") == "event_from")
                c.EventFrom += (k, data, from) => { };
            else
                Assert.That(e.Get("listens"), Is.EqualTo(""), e.ToString());
            bool multi = RelayGolden.Bool(e, "multi");
            c.ResumeNote = new GDict
            {
                ["counted"] = RelayGolden.Bool(e, "counted"), ["mine"] = 1L, ["theirs"] = 2L, ["mode"] = multi ? "DUO" : "LONE WOLF",
                ["mode_id"] = multi ? "duo" : "lonewolf", ["round"] = 2L, ["picks"] = "",
            };
            c.Opponent = RelayGolden.Bool(e, "opp_named")
                ? new GDict { ["id"] = Id("opponent"), ["name"] = "WOLF HUNTER", ["bundle"] = "default" }
                : new GDict { ["id"] = Id("opponent") };
            c.SessionMulti = multi;
            if (multi)
            {
                c.SessionHostId = Id("host");
                c.SessionRoster = new List<object>
                {
                    new GDict
                    {
                        ["slot"] = 0L, ["id"] = e.Get("host") == "named" ? Id("host") : Id("someone"), ["name"] = "\u00C5LPHA \U0001F43A",
                        ["bundle"] = "default", ["team"] = 0L,
                    },
                    new GDict { ["slot"] = 1L, ["id"] = Id("me"), ["name"] = "BRAVO", ["bundle"] = "default", ["team"] = 1L },
                };
            }
            c.LastEndReason = "before";
            c.RejoinNotice = new List<object> { "OLD", "old notice" };
            c.ResumeEmit = true;
            c.ResumeWait = true;
            c.SeqKept = 500;
            c.Absent = true;
            c.Rejoin = true;
            c.AwayIds = new GDict { [Id("away")] = true };
            c.SessionTeam = new GDict { ["size"] = 2L, ["coop"] = false };
            c.Markers = new GDict { [Id("marked")] = new List<object> { 1.5, 0.0, -2.0 } };
            c.PeerRtt = 120;
            c.PeerPings[3] = 1000;
            c.Outgoing = new GDict { ["id"] = Id("outgoing"), ["name"] = "OUT" };
            c.Aes = Bytes(32, 21);
            c.Mac = Bytes(32, 22);
            if (RelayGolden.Bool(e, "file"))
                files.Files[Cloud.ResumePath()] = new byte[] { 1, 2, 3 };
            return c;
        }

        /// end_session on the case's phone: the reasons session_ended gave.
        static List<object> End(Cloud c, GoldenLine e)
        {
            var ended = new List<object>();
            c.SessionEnded += reason => ended.Add(reason);
            c.EndSession(e.Get("reason"), RelayGolden.Bool(e, "theirs"));
            return ended;
        }

        /// What end_session itself left (all of the case's fields but _leave_room's and _multi_reset's), as Godot's;
        /// quiet: nothing logged (no GameState: the game's own lines are GameState's business).
        void AsGodot(Cloud c, GoldenLine e, List<object> ended, bool quiet = true)
        {
            string name = e.Get("name");
            Assert.That(Json(ended), Is.EqualTo(RelayGolden.TextOf(e, "ended_hex")), name + ": session_ended");
            Assert.That(c.LastEndReason, Is.EqualTo(e.Get("last_end_reason")), name + ": last_end_reason");
            Assert.That(Json(c.RejoinNotice), Is.EqualTo(RelayGolden.TextOf(e, "notice_hex")), name + ": rejoin_notice");
            Assert.That(c.InSession, Is.EqualTo(RelayGolden.Bool(e, "in_session_after")), name + ": in_session");
            Assert.That(c.Resumed, Is.EqualTo(RelayGolden.Bool(e, "resumed_after")), name + ": resumed");
            Assert.That(Json(c.ResumeNote), Is.EqualTo(RelayGolden.TextOf(e, "note_hex")), name + ": resume_note");
            Assert.That(c.ResumeEmit, Is.EqualTo(RelayGolden.Bool(e, "resume_emit")), name + ": _resume_emit");
            Assert.That(c.ResumeWait, Is.EqualTo(RelayGolden.Bool(e, "resume_wait")), name + ": _resume_wait");
            Assert.That(c.SeqKept, Is.EqualTo(RelayGolden.Long(e, "seq_kept")), name + ": _seq_kept");
            Assert.That(files.Exists(Cloud.ResumePath()), Is.EqualTo(RelayGolden.Bool(e, "file_kept")), name + ": the session file");
            Assert.That(c.Absent, Is.EqualTo(RelayGolden.Bool(e, "absent")), name + ": _absent");
            Assert.That(c.Rejoin, Is.EqualTo(RelayGolden.Bool(e, "rejoin")), name + ": _rejoin");
            Assert.That(Json(c.AwayIds), Is.EqualTo(RelayGolden.TextOf(e, "away_hex")), name + ": _away_ids");
            Assert.That(Json(c.SessionTeam), Is.EqualTo(RelayGolden.TextOf(e, "team_hex")), name + ": session_team");
            Assert.That(Json(c.Markers), Is.EqualTo(RelayGolden.TextOf(e, "markers_hex")), name + ": markers");
            Assert.That(c.PeerRtt, Is.EqualTo(RelayGolden.Long(e, "peer_rtt")), name + ": peer_rtt");
            Assert.That(c.PeerPings.Count, Is.EqualTo((int)RelayGolden.Long(e, "pings")), name + ": _peer_pings");
            Assert.That(Json(c.Outgoing), Is.EqualTo(RelayGolden.TextOf(e, "outgoing_hex")), name + ": _outgoing");
            if (!RelayGolden.Bool(e, "multi"))
            {
                Assert.That(c.SessionMulti, Is.EqualTo(RelayGolden.Bool(e, "multi_after")), name + ": session_multi");
                Assert.That(Json(c.SessionRoster), Is.EqualTo(RelayGolden.TextOf(e, "roster_hex")), name + ": session_roster");
                Assert.That(c.SessionHostId, Is.EqualTo(e.Get("host_id")), name + ": session_host_id");
            }
            else
            {
                // [C#] _multi_reset is not ported (OWNER CHANGE: nothing in this game starts an all-human match, so
                // session_multi is never true here): what Godot's empties stays.
                Assert.That(c.SessionMulti, Is.True, name + ": session_multi (Godot's _multi_reset: not ported)");
                Assert.That(c.SessionRoster, Has.Count.EqualTo(2), name + ": session_roster (_multi_reset: not ported)");
                Assert.That(c.SessionHostId, Is.EqualTo(Id("host")), name + ": session_host_id (_multi_reset: not ported)");
            }
            if (quiet)
                Assert.That(log.Lines, Is.Empty, name + ": nothing logged");
        }

        [Test]
        public void EndSessionDoesWhatGodotsDoesInEachStateThatRecordsNothing()
        {
            int n = 0;
            foreach (GoldenLine e in RelayGolden.RoomCases("end"))
            {
                if (e.Get("recorded_hex") != "")
                    continue;
                Fresh();
                Cloud c = EndPhone(e);      // (no GameState: nothing may be recorded)
                AsGodot(c, e, End(c, e));
                n++;
            }
            Assert.That(n, Is.EqualTo(12), "not in a session (3), in one (3), rejoined with the arena up (2), the rejoin's end with " +
                                           "nothing counted (4)");
        }

        [Test]
        public void WhatAnEndRecordsIsGodots()
        {
            // What end_session hands Game.record_match for a counted rejoin ended before its arena was up: LEFT, or
            // ENDED when an all-human match's host left (_record_resume_left(true)), as Godot's record.
            int n = 0;
            foreach (GoldenLine e in RelayGolden.RoomCases("end"))
            {
                if (e.Get("recorded_hex") == "")
                    continue;
                Fresh();
                Cloud c = EndPhone(e);
                bool ended = RelayGolden.Bool(e, "theirs") && RelayGolden.Bool(e, "multi");
                Assert.That(e.Get("history"), Is.EqualTo(ended ? "ended" : "left"), e.Get("name"));
                Assert.That(Json(c.ResumeLeftResult(ended)), Is.EqualTo(RelayGolden.TextOf(e, "recorded_hex")), e.Get("name") + ": the record");
                n++;
            }
            Assert.That(n, Is.EqualTo(4));
        }

        [Test]
        public void ACountedRejoinEndedIsRecordedOnceAsGodotRecordsIt()
        {
            var waiting = new List<string>();
            foreach (GoldenLine e in RelayGolden.RoomCases("end"))
            {
                if (e.Get("recorded_hex") == "")
                    continue;
                Fresh();
                var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
                try
                {
                    game.LoadAll();
                    log.Lines.Clear();
                    var history = (List<object>)game.Profile["history"];
                    int before = history.Count;
                    Cloud c = EndPhone(e, game);
                    List<object> ended = End(c, e);
                    history = (List<object>)game.Profile["history"];
                    Assert.That(history.Count, Is.EqualTo(before + 1), e.Get("name") + ": one entry");
                    Assert.That(GV.Str(((GDict)history[0])["result"]), Is.EqualTo(e.Get("history")), e.Get("name"));
                    AsGodot(c, e, ended, false);
                }
                catch (NotImplementedException ex)
                {
                    waiting.Add(e.Get("name") + " (" + (ex.TargetSite != null ? ex.TargetSite.DeclaringType?.Name + "." + ex.TargetSite.Name : ex.Message) + ")");
                }
            }
            if (waiting.Count > 0)
                Assert.Ignore("waits for other lanes' code that is a stub on this branch (each case names the one that threw): " +
                              "GameState's profile and RecordMatch (the data lane's game.gd record_match, with what it uses): " +
                              string.Join(", ", waiting));
        }

        [Test]
        public void EndSessionLeavesTheRoomAsGodot()
        {
            // _leave_room (the social lane's, STEP 2d): the room and its keys gone, no opponent.
            var probe = new Cloud(null, clock, files, null, null, log) { Opponent = new GDict { ["id"] = "x" } };
            probe.LeaveRoom();
            if (probe.Opponent.Count != 0)
                Assert.Ignore("waits for the social lane's _leave_room (STEP 2d, Cloud.QuickMatch.cs), a stub on this branch");
            foreach (GoldenLine e in RelayGolden.RoomCases("end"))
            {
                if (e.Get("recorded_hex") != "")
                    continue;
                Fresh();
                Cloud c = EndPhone(e);
                End(c, e);
                string name = e.Get("name");
                Assert.That(Json(c.Opponent), Is.EqualTo(RelayGolden.TextOf(e, "opponent_hex")), name + ": opponent");
                Assert.That(c.Room, Is.EqualTo(e.Get("room")), name + ": _room");
                Assert.That(c.Aes.Length, Is.EqualTo((int)RelayGolden.Long(e, "aes_size")), name + ": _aes");
                Assert.That(c.Mac.Length, Is.EqualTo((int)RelayGolden.Long(e, "mac_size")), name + ": _mac");
            }
        }

        [Test]
        public void EndSessionSendsNothing()
        {
            // [C#] Godot's end_session says "bye" in the match room (_room_send) when it ends a session that has one: the
            // match room's own traffic is not ported (OWNER CHANGE: online matches go to the match server), so here
            // nothing goes out.
            var rig = new RelayRig(1);
            rig.Online();
            rig.Frame();
            int publishes = Publishes(rig);
            rig.C.InSession = true;
            rig.C.Room = Id("a room");
            rig.C.Aes = Bytes(32, 1);
            rig.C.Mac = Bytes(32, 2);
            var ended = new List<string>();
            rig.C.SessionEnded += ended.Add;
            rig.C.EndSession("left");
            Assert.That(ended, Is.EqualTo(new[] { "left" }));
            Assert.That(rig.C.InSession, Is.False);
            Assert.That(Publishes(rig), Is.EqualTo(publishes), "no message sent or queued (Godot's \"bye\")");
        }

        /// The PUBLISH packets sent and queued (what leaving the room unsubscribes, _leave_room, is Godot's and not counted).
        static int Publishes(RelayRig rig)
        {
            int n = 0;
            foreach (byte[] p in rig.Packets())
            {
                if ((p[0] & 0xF0) == 0x30)
                    n++;
            }
            return n;
        }
    }
}
