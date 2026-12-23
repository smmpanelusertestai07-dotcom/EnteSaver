// The lan lane, STEP 4: the match room's talk and voice (Cloud.MatchRoom.Talk.cs: cloud.gd's send half at main 65f9cbc)
// and the voice hub's "match" channel (net_voice.gd at main faf0b6b), engine-free: each phone's room traffic is read
// on a transport that records it (Spy: relay_unit.gd's RoomSpy and the RecordingCloud of the net checks). First
// tests/team_net_unit.gd's _talk_unit (main 762307b), all its checks in its order. Its room.call goes through the
// all-human match's _on_multi, which is not ported (OWNER CHANGE): those packets come through the 1 vs 1's _on_room
// (OnRoom) instead, "b" as the other phone of a co-op DUO (a teammate) and "c" as a 1 vs 1's opponent (no teammate),
// each with a fresh chat rate (the 1 vs 1's _chat_in, where _on_multi has the _bucket the test clears). Then
// tests/relay_unit.gd's _voice_rides (the voice's hold for the next state), the sending checks of
// tests/net_feature_check.gd's _match_chat, and the rest of the sending half as cloud.gd has it: send_quick and
// send_sticker's answers, send_marker and live_markers, send_voice's kinds and drops, the GROUP keys in the match room
// (_vk_out), _tick_room's held frame, and the voice hub's "match" channel (Game.session and Game.lan). Two phones on
// the LAN: LanPlayTests and LanSessionTests (in memory), LanLoopbackTests (real sockets on 127.0.0.1).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    [Category("Golden")]
    public class LanTalkTests
    {
        /// RemoteFighter.STATE_SIZE (remote_fighter.gd): a fighter's state.
        const int STATE_SIZE = 10;

        FakeClock clock;
        MemoryFileStore files;
        RecordingLog log;
        GameState game;
        Spy spy;
        long roomN;
        bool savedTone;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            savedTone = NetVoice.ToneSource;
            NetVoice.ToneSource = false;
            NetVoice.ResetForTests();
            clock = new FakeClock { TicksUs = 100_000_000 };     // (100 s into the run)
            files = new MemoryFileStore();
            log = new RecordingLog();
            game = new GameState(files, clock, null, log);
            roomN = 0;
        }

        [TearDown]
        public void Forget()
        {
            NetVoice.ToneSource = savedTone;
            NetVoice.ResetForTests();
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        // ---------------------------------------------------------------- the phones

        /// What a Cloud's match room sent (its RoomTransport): each message's kind, the message, and its packet as the
        /// other phone gets it (sealed with the room's keys, when the room has them).
        sealed class Spy : IRoomTransport
        {
            readonly Cloud cloud;
            internal readonly List<string> Kinds = new List<string>();
            internal readonly List<GDict> Said = new List<GDict>();
            internal readonly List<byte[]> Sent = new List<byte[]>();
            internal int Left;

            internal Spy(Cloud cloud)
            {
                this.cloud = cloud;
            }

            public void RoomSend(GDict d)
            {
                Kinds.Add(GV.Str(d.Get("k", "")));
                Said.Add(d);
                if (cloud.Aes.Length > 0)
                    Sent.Add(cloud.RoomPacket(d));
            }

            public void LeftRoom() => Left++;

            public bool ResumeAllowed() => false;   // (a Lan's answer; the talk never asks)

            internal int Count(string kind) => Kinds.FindAll(k => k == kind).Count;
        }

        /// A phone's Cloud (player `id`) on the test's clock and GameState (CHAT on, nobody blocked), its match room's
        /// keys made, what its room sends read by `spy`.
        Cloud Phone(string id)
        {
            var c = new Cloud(null, clock, files, game, null, log) { MyId = id };
            spy = new Spy(c);
            c.RoomTransport = spy;
            c.Aes = GCrypto.GenerateRandomBytes(32);
            c.Mac = GCrypto.GenerateRandomBytes(32);
            return c;
        }

        /// _talk_unit's all-human match: this phone "a" and "b" on team 0, "c" on team 1, in the room r1.
        Cloud AllHuman()
        {
            Cloud cl = Phone("a");
            cl.InSession = true;
            cl.SessionMulti = true;
            cl.Room = "r1";
            cl.SessionRoster = new List<object> { Member("a", 0, 0, "A"), Member("b", 0, 1, "B"), Member("c", 1, 2, "C") };
            cl.Multi = new GDict
            {
                ["ids"] = new GDict { ["a"] = 0L, ["b"] = 1L, ["c"] = 2L }, ["seq"] = new GDict(), ["heard"] = new GDict(),
                ["live"] = new GDict(), ["ka"] = new GDict(), ["joined"] = new GDict(), ["left"] = new GDict(),
                ["state_t"] = new GDict(), ["t0"] = 0L,
            };
            return cl;
        }

        /// A 1 vs 1 (or, `coop`, a two-phone DUO) with the other phone "b", in the room r1.
        Cloud OneVsOne(bool coop)
        {
            Cloud c = Phone("a");
            c.InSession = true;
            c.Room = "r1";
            c.Opponent = new GDict { ["id"] = "b", ["name"] = "B" };
            c.SessionTeam = coop ? new GDict { ["size"] = 2L, ["coop"] = true } : new GDict();
            return c;
        }

        static GDict Member(string id, long team, long slot, string name)
            => new GDict { ["id"] = id, ["team"] = team, ["slot"] = slot, ["name"] = name };

        /// A Cloud that only seals under the GROUP key `raw` as player `id` (_talk_unit's mate, enemy and other_key).
        Cloud Sealer(string id, byte[] raw)
        {
            var c = new Cloud(null, clock, null, null, null, null) { MyId = id };
            c.Vk = new GDict { ["aes"] = Slice(raw, 0, 32), ["mac"] = Slice(raw, 32, 64) };
            return c;
        }

        /// The teammate "b" of `of` ("a") in the same match, holding the GROUP key `of` gave it (as _vk_on keeps a "vk")
        /// and the room's keys: it opens what `of` sealed for the team. Its own room sends nothing (no transport).
        Cloud MateOf(Cloud of)
        {
            var m = new Cloud(null, clock, files, game, null, log) { MyId = "b" };
            m.InSession = true;
            m.Room = of.Room;
            m.SessionMulti = of.SessionMulti;
            m.SessionRoster = of.SessionRoster;
            m.Multi = of.Multi;
            m.Opponent = new GDict { ["id"] = of.MyId };
            m.SessionTeam = of.SessionTeam;
            m.Aes = of.Aes;
            m.Mac = of.Mac;
            m.Vkeys = new GDict { [of.MyId] = new GDict { ["aes"] = of.Vk["aes"], ["mac"] = of.Vk["mac"], ["ch"] = "m:" + of.Room } };
            return m;
        }

        /// _talk_unit's seal: `text` under that player's GROUP key, as "s" carries it.
        static string Seal(Cloud c, string text) => GStr.Base64(c.VkSeal(GStr.Utf8(text)));

        static byte[] Slice(byte[] b, int from, int to)
        {
            var s = new byte[to - from];
            Buffer.BlockCopy(b, from, s, 0, s.Length);
            return s;
        }

        static GDict Key(byte[] raw, string ch) => new GDict { ["aes"] = Slice(raw, 0, 32), ["mac"] = Slice(raw, 32, 64), ["ch"] = ch };

        static string Line(string x, string f, bool team) => x + "|" + f + "|" + (team ? "true" : "false");

        /// _talk_unit's room.call(d, f): a match-room packet from player `f`, as it comes. [C#: through the 1 vs 1's
        /// _on_room (OnRoom): the all-human match's _on_multi is not ported (OWNER CHANGE). "b" is the other phone of a
        /// co-op DUO (session_team.coop: a teammate), "c" a 1 vs 1's opponent (no teammate), each with a fresh chat rate
        /// (the 1 vs 1's _chat_in; _on_multi's is the _bucket the test clears); the all-human match is back after.]
        void Room(Cloud cl, GDict d, string f)
        {
            roomN += 1;
            cl.SessionMulti = false;
            cl.Opponent = new GDict { ["id"] = f };
            cl.SessionTeam = f == "b" ? new GDict { ["size"] = 2L, ["coop"] = true } : new GDict();
            cl.ChatIn = new List<object> { 2.0, clock.TicksMs };
            cl.OnRoom(cl.Seal(d, f, roomN, cl.Aes, cl.Mac));
            cl.SessionMulti = true;
            cl.SessionTeam = new GDict();
            cl.Opponent = new GDict();
        }

        /// relay_unit.gd's frame: FRAME_SAMPLES of 0.3 * sin(i * 0.35), encoded.
        static byte[] VoiceFrame()
        {
            var samples = new float[NetVoice.FRAME_SAMPLES];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = (float)(0.3 * Math.Sin(i * 0.35));
            return NetVoice.Encode(samples);
        }

        // ---------------------------------------------------------------- team_net_unit.gd _talk_unit

        [Test]
        public void TheTalkOfTeamNetUnit()
        {
            game.Settings["chat"] = true;
            Cloud cl = AllHuman();
            byte[] raw = GCrypto.GenerateRandomBytes(64);
            Cloud mate = Sealer("b", raw);
            Cloud enemy = Sealer("c", raw);                                  // (enemy._vk = mate._vk.duplicate())
            Cloud otherKey = Sealer("b", GCrypto.GenerateRandomBytes(64));
            cl.Vkeys = new GDict { ["b"] = Key(raw, "m:r1"), ["c"] = Key(raw, "m:r1") };
            var got = new List<string>();
            cl.ChatFrom += (x, f, team) => got.Add(Line(x, f, team));
            Room(cl, new GDict { ["k"] = "tc", ["s"] = Seal(mate, "PUSH LEFT") }, "b");
            Assert.That(got, Is.EqualTo(new[] { Line("PUSH LEFT", "b", true) }), "a teammate's TEAM line is shown as TEAM");
            cl.Buckets.Clear();
            Room(cl, new GDict { ["k"] = "tc", ["s"] = Seal(enemy, "I SEE YOU") }, "c");
            Assert.That(got.Count, Is.EqualTo(1), "a TEAM line from the other team is dropped");
            cl.Buckets.Clear();
            Room(cl, new GDict { ["k"] = "tc", ["s"] = Seal(otherKey, "FORGED") }, "b");
            Assert.That(got.Count, Is.EqualTo(1), "a TEAM line under a key the teammate did not give is dropped");
            cl.Buckets.Clear();
            cl.OnTalk(new GDict { ["k"] = "tq", ["s"] = Seal(mate, GV.Str(NetChat.TEAM_BASE + 1)) }, "b");
            cl.Buckets.Clear();
            cl.OnTalk(new GDict { ["k"] = "qc", ["i"] = 0L }, "c");
            cl.Buckets.Clear();
            cl.OnTalk(new GDict { ["k"] = "qc", ["i"] = 57L }, "c");
            Assert.That(got.Count == 3 && got[1] == Line(NetChat.TEAM_QUICK[1], "b", true) && got[2] == Line(NetChat.QUICK[0], "c", false),
                Is.True, "quick phrases come as ids and show this phone's own text; an unknown id is dropped (" + string.Join(", ", got) + ")");
            var stk = new List<string>();
            cl.StickerFrom += (i, f) => stk.Add(GV.Str(i) + "|" + f);
            cl.Buckets.Clear();
            cl.OnTalk(new GDict { ["k"] = "stk", ["i"] = (long)NetChat.STICKERS.Count }, "c");
            cl.Buckets.Clear();
            cl.OnTalk(new GDict { ["k"] = "stk", ["i"] = -1L }, "c");
            cl.Buckets.Clear();
            cl.OnTalk(new GDict { ["k"] = "stk", ["i"] = 2L }, "c");
            Assert.That(stk, Is.EqualTo(new[] { "2|c" }), "a sticker id out of range is dropped");
            cl.OnTalk(new GDict { ["k"] = "tm", ["s"] = Seal(enemy, "1.00,2.00,3.00") }, "c");
            Assert.That(cl.Markers.Has("c"), Is.False, "a map marker from the other team is dropped");
            cl.OnTalk(new GDict { ["k"] = "tm", ["s"] = Seal(mate, "1.00,2.00,nan") }, "b");
            Assert.That(cl.Markers.Has("b"), Is.False, "a marker that is not a finite point is dropped");
            cl.Buckets.Clear();
            cl.OnTalk(new GDict { ["k"] = "tm", ["s"] = Seal(mate, "4.00,0.50,-6.25") }, "b");
            Assert.That(cl.LiveMarkers().Get("b"), Is.EqualTo(new GVec3(4f, 0.5f, -6.25f)), "a teammate's marker is kept");
            ((GDict)cl.Markers["b"])["t"] = clock.TicksMs - Cloud.MARKER_MS - 1;
            Assert.That(cl.LiveMarkers().Has("b"), Is.False, "a marker is gone after 15 s");
            // Phrases and stickers to ALL go as plain "chat" lines with the id beside the text (1.9.1 shows the text,
            // 1.10 its own copy / the icon); TEAM lines only once a teammate says it takes them.
            cl.Buckets.Clear();
            Room(cl, new GDict { ["k"] = "chat", ["x"] = "WHATEVER", ["i"] = 1L }, "c");
            Assert.That(got.Count == 4 && got[3] == Line(NetChat.QUICK[1], "c", false), Is.True,
                "a phrase as a chat line shows this phone's own text (" + string.Join(", ", got) + ")");
            cl.Buckets.Clear();
            Room(cl, new GDict { ["k"] = "chat", ["x"] = "LAUGH", ["stk"] = 1L }, "c");
            Assert.That(got.Count == 4 && stk.Count == 2 && stk[1] == "1|c", Is.True, "a sticker as a chat line shows as the sticker, not as text");
            cl.Aes = GCrypto.GenerateRandomBytes(32);
            cl.Mac = GCrypto.GenerateRandomBytes(32);
            GDict Out() => cl.Unseal(spy.Sent[spy.Sent.Count - 1], cl.Aes, cl.Mac);
            Assert.That(cl.SendQuick(2), Is.EqualTo(""));
            GDict o = Out();
            Assert.That(GV.Str(o["k"]) == "chat" && GV.Str(o["x"]) == NetChat.QUICK[2] && GV.Int(o["i"]) == 2, Is.True,
                "a quick phrase to ALL goes as a chat line every build shows (" + GV.Str(o) + ")");
            cl.ChatOutMs = 0;
            Assert.That(cl.SendSticker(3), Is.EqualTo(""));
            o = Out();
            Assert.That(GV.Str(o["k"]) == "chat" && GV.Str(o["x"]) == NetChat.STICKERS[3] && GV.Int(o["stk"]) == 3, Is.True,
                "a sticker goes as a chat line with its name (" + GV.Str(o) + ")");
            cl.ChatOutMs = 0;
            Assert.That(cl.TeamLineMates() == (1L, 0L) && cl.SendChat("hold here", true) == "OLD TEAM"
                && cl.SendQuick(NetChat.TEAM_BASE, true) == "OLD TEAM", Is.True,
                "with a teammate that never said it takes TEAM lines (1.9.1), nothing goes out as TEAM");
            ((GDict)cl.Vkeys["b"])["v2"] = true;
            Assert.That(cl.TeamLineMates() == (1L, 1L) && cl.SendChat("hold here", true) == "" && GV.Str(Out()["k"]) == "tc", Is.True,
                "a teammate that takes TEAM lines gets them");
            // [C#: what _vk_sync said meanwhile went in the match room too (_vk_out's _room_send): this phone's key offer.]
            Assert.That(spy.Count("vp"), Is.GreaterThan(0), "the GROUP key's \"vp\" goes in the match room");
            Assert.That(spy.Kinds.FindAll(k => k != "vp"), Is.EqualTo(new[] { "chat", "chat", "tc" }), "and nothing else went out");
            cl.InSession = false;
            cl.SessionMulti = false;
        }

        // ---------------------------------------------------------------- relay_unit.gd _voice_rides

        [Test]
        public void TheVoiceRidesWithTheNextState()
        {
            Cloud c = Phone("a");
            c.InSession = true;
            c.Room = "r";
            byte[] frame = VoiceFrame();
            var st = new float[STATE_SIZE];
            c.SendVoice(frame);
            Assert.That(spy.Kinds, Is.EqualTo(new[] { "vo" }), "before the first state a voice frame goes through the relay at once");
            Assert.That(c.VoiceHeld.IsEmpty(), Is.True);
            spy.Kinds.Clear();
            c.SendState(st);
            c.SendVoice(frame);
            Assert.That(spy.Kinds, Is.EqualTo(new[] { "st" }), "while the states flow a frame waits for the next one");
            Assert.That(c.VoiceHeld.IsEmpty(), Is.False);
            Assert.That(c.RelayVoiceOut, Is.EqualTo(2));
            clock.TicksUs += 2000;                                           // (OS.delay_msec(2))
            st[0] = 1f;
            c.SendState(st);
            Assert.That(spy.Kinds, Is.EqualTo(new[] { "st", "st", "vo" }), "... and leaves right after it, in the same WebSocket message");
            Assert.That(c.VoiceHeld.IsEmpty(), Is.True);
            spy.Kinds.Clear();
            c.SendVoice(frame);
            long at = c.VoiceHeldMs;
            c.TickHeldVoice(at + Cloud.VOICE_HOLD_MS - 1);
            Assert.That(spy.Kinds, Is.Empty, "a frame that meets no state still waits under VOICE_HOLD_MS");
            c.TickHeldVoice(at + Cloud.VOICE_HOLD_MS);
            Assert.That(spy.Kinds, Is.EqualTo(new[] { "vo" }), "... and goes alone at VOICE_HOLD_MS");
            Assert.That(c.VoiceHeld.IsEmpty(), Is.True);
            spy.Kinds.Clear();
            c.StateMs = clock.TicksMs;
            c.SendVoice(frame);
            c.SendVoice(frame);
            Assert.That(spy.Kinds, Is.EqualTo(new[] { "vo" }), "a new frame sends the one that waits first, in order");
            Assert.That(c.VoiceHeld.IsEmpty(), Is.False);
            c.LeaveRoom();
            Assert.That(c.VoiceHeld.IsEmpty(), Is.True, "leaving the room drops a frame that waits");
            Assert.That(spy.Left, Is.EqualTo(1), "(a Lan's connection closes)");
            c.Room = "r";
            spy.Kinds.Clear();
            c.StateMs = clock.TicksMs;
            c.SameN = 2;
            c.SendVoice(frame);
            Assert.That(spy.Kinds, Is.EqualTo(new[] { "vo" }), "standing still (a state only every STATE_IDLE_MS) a frame goes at once");
            Assert.That(c.VoiceHeld.IsEmpty(), Is.True);
            c.InSession = false;
            c.Room = "";
        }

        [Test]
        public void TheRoomsTickSendsAFrameThatWaitedVoiceHoldMs()
        {
            // _tick_room's _tick_held_voice (every frame while connected; a Lan's Process runs it).
            Cloud c = OneVsOne(false);
            c.SendState(new float[STATE_SIZE]);
            c.SendVoice(VoiceFrame());
            Assert.That(c.VoiceHeld.IsEmpty(), Is.False, "the frame waits for the next state");
            c.TickRoom(0.016, c.VoiceHeldMs + Cloud.VOICE_HOLD_MS - 1);
            Assert.That(spy.Count("vo"), Is.EqualTo(0));
            c.TickRoom(0.016, c.VoiceHeldMs + Cloud.VOICE_HOLD_MS);
            Assert.That(spy.Count("vo"), Is.EqualTo(1), "no state came: it goes alone");
            Assert.That(c.VoiceHeld.IsEmpty(), Is.True);
        }

        [Test]
        public void AFrameIsDroppedWhileTheLinkStalls()
        {
            Cloud c = OneVsOne(false);
            byte[] frame = VoiceFrame();
            c.SendState(new float[STATE_SIZE]);
            c.SendVoice(frame);
            Assert.That(c.VoiceHeld.IsEmpty(), Is.False);
            c.PingreqMs = clock.TicksMs - Cloud.STALL_MS;                    // (the relay's PINGREQ unanswered STALL_MS)
            long drops = c.RelayStallDrops;
            c.SendVoice(frame);
            Assert.That(c.RelayStallDrops, Is.EqualTo(drops + 1), "late by the stall: no use");
            Assert.That(c.VoiceHeld.IsEmpty(), Is.True, "and the one that waited goes too");
            Assert.That(spy.Count("vo"), Is.EqualTo(0));
            c.PingreqMs = 0;
            c.SendVoice(frame);
            c.PingreqMs = clock.TicksMs - Cloud.STALL_MS;
            c.SendHeldVoice(clock.TicksMs);
            Assert.That(c.RelayStallDrops, Is.EqualTo(drops + 2), "a held frame is dropped while the link stalls");
            Assert.That(c.VoiceHeld.IsEmpty() && spy.Count("vo") == 0, Is.True);
        }

        // ---------------------------------------------------------------- send_voice's kinds

        [Test]
        public void AFrameIsVoToEveryoneAndVgSealedForTheTeam()
        {
            Cloud c = OneVsOne(true);
            byte[] frame = VoiceFrame();
            c.SendVoice(frame);
            GDict d = spy.Said[spy.Said.Count - 1];
            Assert.That(GV.Str(d["k"]), Is.EqualTo("vo"));
            Assert.That(GStr.FromBase64(GV.Str(d["a"])), Is.EqualTo(frame), "to everyone: the frame in \"a\"");
            c.SessionMulti = true;
            c.SessionRoster = new List<object> { Member("a", 0, 0, "A"), Member("b", 0, 1, "B") };
            c.Multi = new GDict { ["left"] = new GDict() };
            c.SendVoice(frame);
            d = spy.Said[spy.Said.Count - 1];
            Assert.That(d.Has("au") && !d.Has("a"), Is.True, "an all-human match's frame is \"au\" (\"a\" is its member tags)");
            c.SessionMulti = false;
            // To the own team only: sealed under this phone's GROUP key, which only the teammates hold.
            spy.Kinds.Clear();
            c.SendVoice(frame, true);
            Assert.That(spy.Kinds[spy.Kinds.Count - 1], Is.EqualTo("vg"));
            Assert.That(spy.Count("vp"), Is.EqualTo(spy.Kinds.Count - 1), "the GROUP key offered first, in the match room (_vk_sync)");
            d = spy.Said[spy.Said.Count - 1];
            Assert.That(MateOf(c).VkOpen(d["s"], "a"), Is.EqualTo(frame), "the teammate opens it");
            // Nothing goes out of a session, nor a frame NetVoice would not play.
            int before = spy.Kinds.Count;
            c.SendVoice(new byte[0]);
            c.SendVoice(new byte[NetVoice.MAX_B64]);
            c.InSession = false;
            c.SendVoice(frame);
            Assert.That(spy.Kinds.Count, Is.EqualTo(before), "an empty frame, one too long, one out of a session");
        }

        // ---------------------------------------------------------------- send_chat, send_quick, send_sticker

        [Test]
        public void SendingAChatLineAsMatchChatHasIt()
        {
            // net_feature_check.gd _match_chat's sending checks.
            Cloud a = OneVsOne(false);
            game.Settings["chat"] = true;
            Assert.That(a.SendChat("gg") == "" && a.SendChat("again") == "WAIT" && a.SendChat("   ") == "EMPTY", Is.True,
                "sending: one line per " + GV.Str((long)NetChat.RATE_S) + " s, an empty line is not sent");
            a.ChatOutMs -= (long)(NetChat.RATE_S * 1000.0) + 10;
            game.Settings["chat"] = false;
            Assert.That(a.SendChat("gg"), Is.EqualTo("OFF"), "with CHAT off nothing is sent");
            game.Settings["chat"] = true;
            // What went out: the line cleaned (NetChat.clean), as every build shows it.
            Assert.That(spy.Kinds, Is.EqualTo(new[] { "chat" }));
            Assert.That(GV.Str(spy.Said[0]["x"]), Is.EqualTo("GG"));
            Assert.That(a.SendChat("hold", true), Is.EqualTo("NO TEAM"), "a 1 vs 1 has no team");
            Assert.That(a.SendChat("well played " + new string('x', 100)), Is.EqualTo(""));
            Assert.That(GStr.Length(GV.Str(spy.Said[1]["x"])), Is.EqualTo(NetChat.MATCH_MAX), "cut to MATCH_MAX");
            a.InSession = false;
            Assert.That(a.SendChat("gg"), Is.EqualTo("OFF"), "out of a session nothing is sent");
        }

        [Test]
        public void QuickPhrasesAndStickersAnswerAsChatLinesDo()
        {
            Cloud a = OneVsOne(false);
            Assert.That(a.SendQuick(57), Is.EqualTo("EMPTY"), "no such phrase");
            Assert.That(a.SendSticker(NetChat.STICKERS.Count), Is.EqualTo("EMPTY"), "no such sticker");
            Assert.That(a.SendQuick(1), Is.EqualTo(""));
            Assert.That(a.SendSticker(1), Is.EqualTo("WAIT"), "the chat's rate is the phrases' and the stickers' too");
            Assert.That(a.SendChat("gg"), Is.EqualTo("WAIT"));
            clock.TicksUs += (long)(NetChat.RATE_S * 1000000);
            Assert.That(a.SendSticker(1), Is.EqualTo(""));
            clock.TicksUs += (long)(NetChat.RATE_S * 1000000);
            Assert.That(a.SendQuick(NetChat.TEAM_BASE, true), Is.EqualTo("NO TEAM"), "a 1 vs 1 has no team");
            Assert.That(spy.Kinds, Is.EqualTo(new[] { "chat", "chat" }));
            Assert.That(GV.Str(spy.Said[0]["x"]) == NetChat.QUICK[1] && GV.Int(spy.Said[0]["i"]) == 1, Is.True);
            Assert.That(GV.Str(spy.Said[1]["x"]) == NetChat.STICKERS[1] && GV.Int(spy.Said[1]["stk"]) == 1, Is.True);
            game.Settings["chat"] = false;
            Assert.That(a.SendQuick(1) == "OFF" && a.SendSticker(1) == "OFF", Is.True, "with CHAT off nothing is sent");
            game.Settings["chat"] = true;
            a.InSession = false;
            Assert.That(a.SendQuick(1) == "OFF" && a.SendSticker(1) == "OFF", Is.True, "nor out of a session");
        }

        [Test]
        public void TeamLinesGoToACoopTeammateThatTakesThem()
        {
            Cloud a = OneVsOne(true);
            Spy said = spy;
            Assert.That(a.TeamLineMates(), Is.EqualTo((1L, 0L)), "the other phone of a co-op DUO is the team");
            Assert.That(a.SendQuick(NetChat.TEAM_BASE + 2, true), Is.EqualTo("OLD TEAM"), "until it gave its key with v 2");
            a.Vkeys = new GDict { ["b"] = Key(GCrypto.GenerateRandomBytes(64), "m:r1") };
            ((GDict)a.Vkeys["b"])["v2"] = true;
            Assert.That(a.TeamLineMates(), Is.EqualTo((1L, 1L)));
            Assert.That(a.SendQuick(NetChat.TEAM_BASE + 2, true), Is.EqualTo(""));
            Assert.That(said.Kinds[said.Kinds.Count - 1], Is.EqualTo("tq"));
            Cloud mate = MateOf(a);
            var lines = new List<string>();
            mate.ChatFrom += (x, f, team) => lines.Add(Line(x, f, team));
            mate.OnRoom(said.Sent[said.Sent.Count - 1]);
            Assert.That(lines, Is.EqualTo(new[] { Line(NetChat.TEAM_QUICK[2], "a", true) }), "the teammate shows the phrase as TEAM");
            clock.TicksUs += (long)(NetChat.RATE_S * 1000000);
            Assert.That(a.SendChat("  push   now ", true), Is.EqualTo(""));
            Assert.That(said.Kinds[said.Kinds.Count - 1], Is.EqualTo("tc"));
            mate.OnRoom(said.Sent[said.Sent.Count - 1]);
            Assert.That(lines[lines.Count - 1], Is.EqualTo(Line("PUSH NOW", "a", true)), "and the line, cleaned, as TEAM");
            Assert.That(said.Kinds.FindAll(k => k != "vp"), Is.EqualTo(new[] { "tq", "tc" }));
        }

        // ---------------------------------------------------------------- send_marker, live_markers

        /// [Unity only] A mute stops all a player says, not the voice alone (NetVoice.SetMuted; a block does too, as in Godot).
        [Test]
        public void AMutedPlayersLinesStickersAndMarksStayAway()
        {
            game.Settings["chat"] = true;
            Cloud cl = AllHuman();
            byte[] raw = GCrypto.GenerateRandomBytes(64);
            Cloud mate = Sealer("b", raw);
            cl.Vkeys = new GDict { ["b"] = Key(raw, "m:r1") };
            var got = new List<string>();
            cl.ChatFrom += (x, f, team) => got.Add(Line(x, f, team));
            cl.StickerFrom += (i, f) => got.Add("sticker " + GV.Str(i) + "|" + f);
            cl.MarkerFrom += (f, pos) => got.Add("mark|" + f);
            void Everything()
            {
                got.Clear();
                foreach (GDict d in new[]
                {
                    new GDict { ["k"] = "tc", ["s"] = Seal(mate, "PUSH LEFT") }, new GDict { ["k"] = "tq", ["s"] = Seal(mate, GV.Str(NetChat.TEAM_BASE + 1)) },
                    new GDict { ["k"] = "tm", ["s"] = Seal(mate, "4.00,0.50,-6.25") },
                })
                {
                    cl.Buckets.Clear();
                    Room(cl, d, "b");
                }
                foreach (GDict d in new[]
                {
                    new GDict { ["k"] = "chat", ["x"] = "HELLO" }, new GDict { ["k"] = "qc", ["i"] = 0L }, new GDict { ["k"] = "stk", ["i"] = 2L },
                })
                {
                    cl.Buckets.Clear();
                    Room(cl, d, "c");
                }
            }
            var all = new[]
            {
                Line("PUSH LEFT", "b", true), Line(NetChat.TEAM_QUICK[1], "b", true), "mark|b",
                Line("HELLO", "c", false), Line(NetChat.QUICK[0], "c", false), "sticker 2|c",
            };
            Everything();
            Assert.That(got, Is.EqualTo(all));
            Assert.That(cl.LiveMarkers().Has("b"), Is.True);
            NetVoice.SetMuted("b", true);
            Assert.That(cl.LiveMarkers().Has("b"), Is.False, "the mark that stood there goes too");
            Everything();
            Assert.That(got, Is.EqualTo(new[] { all[3], all[4], all[5] }), "the teammate muted");
            Assert.That(cl.Markers.Has("b"), Is.False);
            NetVoice.SetMuted("c", true);
            Everything();
            Assert.That(got, Is.Empty, "both");
            NetVoice.SetMuted("b", false);
            NetVoice.SetMuted("c", false);
            Everything();
            Assert.That(got, Is.EqualTo(all), "and both again");
        }

        [Test]
        public void AMarkerGoesToTheTeamAtMostOnceIn2sAndLives15s()
        {
            Cloud cl = AllHuman();
            byte[] raw = GCrypto.GenerateRandomBytes(64);
            cl.Vkeys = new GDict { ["b"] = Key(raw, "m:r1") };
            var pos = new GVec3(4f, 0.5f, -6.25f);
            Assert.That(cl.SendMarker(pos), Is.EqualTo(""), "placed");
            GDict d = spy.Said[spy.Said.Count - 1];
            Assert.That(GV.Str(d["k"]), Is.EqualTo("tm"));
            Assert.That(spy.Count("vp"), Is.GreaterThan(0), "the GROUP key offered first (_vk_sync)");
            Cloud mate = MateOf(cl);
            Assert.That(mate.TeamLineOpen(d["s"], "a"), Is.EqualTo("4.00,0.50,-6.25"), "the point to the centimetre, sealed for the team");
            Assert.That(cl.LiveMarkers().Get("a"), Is.EqualTo(pos), "kept here too");
            Assert.That(cl.SendMarker(new GVec3(1f, 0f, 1f)), Is.EqualTo("WAIT"), "at most one per MARKER_EVERY_MS");
            clock.TicksUs += Cloud.MARKER_EVERY_MS * 1000;
            var other = new GVec3(-2.5f, 0f, 12.126f);
            Assert.That(cl.SendMarker(other), Is.EqualTo(""));
            Assert.That(mate.TeamLineOpen(spy.Said[spy.Said.Count - 1]["s"], "a"), Is.EqualTo("-2.50,0.00,12.13"), "\"%.2f\" as Godot's (GStr.Format)");
            Assert.That(cl.LiveMarkers().Get("a"), Is.EqualTo(other), "it replaces the last one");
            // The match HUD's every-frame read: a list it keeps, cleared first.
            var into = new List<KeyValuePair<string, GVec3>> { new KeyValuePair<string, GVec3>("x", pos) };
            cl.LiveMarkers(into);
            Assert.That(into, Is.EqualTo(new[] { new KeyValuePair<string, GVec3>("a", other) }));
            clock.TicksUs += Cloud.MARKER_MS * 1000;
            cl.LiveMarkers(into);
            Assert.That(into, Is.Empty, "gone after MARKER_MS");
            Assert.That(cl.Markers.IsEmpty(), Is.True, "and forgotten");
            // A teammate's marker goes when the player is one no more (live_markers: voice_mate).
            cl.Markers["b"] = new GDict { ["p"] = pos, ["t"] = clock.TicksMs };
            Assert.That(cl.LiveMarkers().Has("b"), Is.True);
            cl.SessionRoster = new List<object> { Member("a", 0, 0, "A"), Member("b", 1, 1, "B"), Member("c", 1, 2, "C") };
            Assert.That(cl.LiveMarkers().Has("b"), Is.False, "the other team's now");
            Assert.That(cl.LiveMarkers(clock.TicksMs).IsEmpty(), Is.True);
            clock.TicksUs += Cloud.MARKER_EVERY_MS * 1000;
            Assert.That(cl.SendMarker(pos), Is.EqualTo("NO TEAM"), "no teammate: nobody to show it to");
            cl.InSession = false;
            Assert.That(cl.SendMarker(pos), Is.EqualTo("OFF"));
        }

        // ---------------------------------------------------------------- the voice hub's "match" channel

        /// Loud frames into the microphone (300 Hz at 0.3, at the codec's rate), each followed by the hub's Process.
        static void Speak(NetVoice v, FakeVoiceIo io, int frames)
        {
            for (int k = 0; k < frames; k++)
            {
                for (int i = 0; i < NetVoice.FRAME_SAMPLES; i++)
                    io.Mic.Add((float)(0.3 * Math.Sin(Math.PI * 2.0 * 300.0 * i / 8000.0)));
                v.Process(0.1);
            }
        }

        [Test]
        public void TheVoicesMatchChannelIsGameSessionsRoom()
        {
            Cloud c = OneVsOne(false);
            c.InSession = false;
            var io = new FakeVoiceIo { SourceRate = 8000.0 };
            var v = new NetVoice(game, null, clock, log, io);
            v.Ready();
            Assert.That(v.Channel(), Is.EqualTo(""), "no Game.session and no Game.cloud: no channel");
            NetVoice.GameSession = () => c;
            Assert.That(v.Channel(), Is.EqualTo(""), "a session not in session");
            c.InSession = true;
            Assert.That(v.Channel(), Is.EqualTo("match"), "Game.session in session: the match room");
            Assert.That(v.Mates(), Is.EqualTo(0), "a 1 vs 1 has no teammate");
            c.SessionTeam = new GDict { ["size"] = 2L, ["coop"] = true };
            Assert.That(v.Mates(), Is.EqualTo(1), "a co-op DUO's other phone");
            c.SessionTeam = new GDict();
            // Game.cloud in a session (Godot's Game.session online: "match") gives none: the online match's voice is
            // not the match room's (OWNER CHANGE).
            var online = new NetVoice(game, null, clock, log, io, () => c);
            NetVoice.GameSession = null;
            Assert.That(online.Channel(), Is.EqualTo(""));
            NetVoice.GameSession = () => c;
            NetVoice.ResetForTests();
            Assert.That(NetVoice.GameSession == null && NetVoice.GameLan == null, Is.True, "ResetForTests forgets Game.session and Game.lan");
        }

        [Test]
        public void TheHubSendsTheMicInTheMatchRoom()
        {
            Cloud c = OneVsOne(false);
            NetVoice.GameSession = () => c;
            var io = new FakeVoiceIo { SourceRate = 8000.0 };
            var v = new NetVoice(game, null, clock, log, io);
            v.Ready();
            game.Settings["mic_mode"] = (long)NetVoice.ALL;
            v.Process(1.0 / 60.0);
            Assert.That(v.Capturing, Is.True, "MIC MODE ALL in a match: the microphone runs");
            Speak(v, io, 3);
            Assert.That(v.Sending, Is.True, "the gate opened");
            Assert.That(v.FramesSent, Is.GreaterThan(0));
            Assert.That(spy.Count("vo"), Is.EqualTo((int)v.FramesSent), "each frame one \"vo\" in the match room (send_voice)");
            // GROUP in a 1 vs 1: no teammate, so nothing runs; in a co-op DUO the frames go to the team ("vg").
            game.Settings["mic_mode"] = (long)NetVoice.GROUP;
            v.Process(0.1);
            Assert.That(v.Capturing, Is.False, "MIC GROUP without a teammate: the microphone stops");
            c.SessionTeam = new GDict { ["size"] = 2L, ["coop"] = true };
            long sent = v.FramesSent;
            v.Process(0.1);
            Speak(v, io, 3);
            Assert.That(v.FramesSent, Is.GreaterThan(sent));
            Assert.That(spy.Count("vg"), Is.EqualTo((int)(v.FramesSent - sent)), "to the team: \"vg\"");
            Assert.That(spy.Count("vo"), Is.EqualTo((int)sent));
        }

        [Test]
        public void TheHubPlaysTheMatchOnceThoughGameLanIsGameSession()
        {
            // net_voice.gd _process connects voice_from of Game.cloud, Game.lan and Game.session, each once: a LAN
            // match's Game.session is Game.lan.
            Cloud c = OneVsOne(false);
            NetVoice.GameSession = () => c;
            NetVoice.GameLan = () => c;
            var io = new FakeVoiceIo();
            var v = new NetVoice(game, null, clock, log, io, () => null);
            v.Ready();
            v.Process(1.0 / 60.0);
            v.Process(1.0 / 60.0);
            byte[] frame = VoiceFrame();
            roomN += 1;
            c.OnRoom(c.Seal(new GDict { ["k"] = "vo", ["a"] = GStr.Base64(frame) }, "b", roomN, c.Aes, c.Mac));
            NetVoice.Talker t = v.TalkerOf("b");
            Assert.That(t, Is.Not.Null, "the other phone's frame reaches the hub");
            Assert.That(t.Queue.Count, Is.EqualTo(1), "once");
            Assert.That(v.Heard.ContainsKey("b"), Is.True, "speaking(b)");
        }
    }
}
