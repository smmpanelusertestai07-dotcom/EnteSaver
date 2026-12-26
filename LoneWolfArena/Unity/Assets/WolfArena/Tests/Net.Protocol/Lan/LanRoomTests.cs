// The lan lane, STEP 2: the match room on top of a pairing (Cloud.MatchRoom.cs over the Lan's transport). First the rest
// of tests/lan_unit_check.gd (main b2353d6), in its order, after "a second guest is refused while the host is paired"
// (LanUnitTests): a tampered room message is dropped, the room handshake starts the session, a replayed state and an
// event with a nested value are dropped, a normal frame keeps the local match, a silent other phone has left it
// ("left"), a phone away about as long as the other waits ends it as "connection lost". Then cloud.gd's own rules for
// that room as the two phones use them (_on_room, _tick_room's sends, send_state, _on_state_msg, send_event,
// end_session's "bye", _other_numbers, the talk and the voice), each held to what cloud.gd does.
// The phones: the golden test keys (key1 the host's, key2 the guest's), paired by their own pairing messages, each on a
// connection that records its frames (RecordingTcp); what a phone said is read back from them with the room's keys.
// The 21 Dec LAN fixes: the send queue of main a685a805's lan.gd (_send_frame, _drain, _queue_clear, _poll_tcp's
// MAX_QUEUE) on a connection that takes part of a frame, or nothing.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Tests.Relay;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    [Category("Golden")]
    public class LanRoomTests
    {
        FakeClock clock;
        MemoryFileStore files;
        RecordingLog log;
        GameState game;
        Lan h, g;
        RecordingTcp hTcp, gTcp;
        byte[] aes, mac;
        readonly List<string> ended = new List<string>();
        int states;
        readonly List<List<object>> events = new List<List<object>>();

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
            clock = new FakeClock { TicksUs = 100_000_000 };     // (100 s into the run)
            files = new MemoryFileStore();
            log = new RecordingLog();
            game = new GameState(files, clock, null, log);
            ended.Clear();
            states = 0;
            events.Clear();
            Pair();
        }

        [TearDown]
        public void Forget()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            Cloud.KeyTextsStrict = true;
        }

        /// lan_unit_check.gd's last pairing: the host takes the guest's pairing, both enter the room with its keys; each
        /// phone's connection records what goes on it, and the host took the pairing (_ok) on both.
        void Pair()
        {
            h = LanGolden.NewLan(clock, files, game, log, "key1_private");
            g = LanGolden.NewLan(clock, files, game, log, "key2_private");
            h.Autotest = "unit";
            g.Autotest = "unit";
            h.Role = "host";
            h.ServerPort = Lan.GAME_PORT;
            h.ShowNewCode();
            GDict listed = Lan.ReadBeacon(LanGolden.Bytes(h.Beacon()), game);
            List<object> made = g.PairMessage(listed, h.Code);
            GDict r = h.CheckPair((GDict)made[0]);
            Assert.That(r.Get("ok"), Is.EqualTo(true), "a new pairing with the code works");
            var who = (GDict)r["who"];
            var keys = (List<object>)r["keys"];
            aes = (byte[])keys[0];
            mac = (byte[])keys[1];
            h.Cloud.EnterRoom(new GDict
            {
                ["id"] = who["id"], ["name"] = who["name"], ["bundle"] = who["bundle"], ["room"] = "lan", ["aes"] = aes, ["mac"] = mac,
            });
            var gKeys = (List<object>)made[1];
            g.Cloud.EnterRoom(new GDict
            {
                ["id"] = h.Cloud.MyId, ["name"] = "WIFI WOLF", ["bundle"] = "default", ["room"] = "lan", ["aes"] = gKeys[0],
                ["mac"] = gKeys[1],
            });
            hTcp = new RecordingTcp();
            gTcp = new RecordingTcp();
            h.Tcp = hTcp;
            g.Tcp = gTcp;
            h.Ok = true;
            g.Ok = true;
            h.Cloud.IsHost = true;
            h.Cloud.SessionEnded += ended.Add;
            h.Cloud.StateReceived += _ => states++;
        }

        /// What `tcp`'s phone said in the room since the last look, opened with the room's keys (each with its "f" and "n").
        List<GDict> Said(RecordingTcp tcp)
        {
            var said = new List<GDict>();
            foreach (byte[] f in tcp.Put)
            {
                Assert.That((f[0] << 8 | f[1]) + 2, Is.EqualTo(f.Length), "a frame's length bytes");
                var packet = new byte[f.Length - 2];
                Buffer.BlockCopy(f, 2, packet, 0, packet.Length);
                GDict d = h.Cloud.Unseal(packet, aes, mac);
                Assert.That(d.IsEmpty(), Is.False, "a room packet the other phone opens");
                said.Add(d);
            }
            tcp.Put.Clear();
            return said;
        }

        static List<string> Kinds(List<GDict> said) => said.ConvertAll(d => GV.Str(d.Get("k", "")));

        byte[] From(Lan who, GDict d) => who.Cloud.RoomPacket(d);

        static GDict Join() => new GDict { ["k"] = "join", ["wv"] = 4L };

        /// The host in its session: the guest's "join" taken.
        void InSession()
        {
            h.Cloud.OnRoom(From(g, Join()));
            Assert.That(h.Cloud.InSession, Is.True);
            Said(hTcp);
        }

        void Listen() => h.Cloud.EventReceived += (k, d) => events.Add(new List<object> { k, d });

        static float[] Ones()
        {
            var s = new float[10];
            for (int i = 0; i < s.Length; i++)
                s[i] = 1f;
            return s;
        }

        void Frame(long ms = 16)
        {
            clock.TicksUs += ms * 1000;
            h.Process(ms / 1000.0);
        }

        // ---------------------------------------------------------------- lan_unit_check.gd, its order

        [Test]
        public void ATamperedRoomMessageIsDropped()
        {
            byte[] tampered = From(g, Join());
            tampered[20] ^= 0x01;
            h.Cloud.OnRoom(tampered);
            Assert.That(h.Cloud.InSession, Is.False);
            Assert.That(Said(hTcp), Is.Empty, "no answer to it");
        }

        [Test]
        public void TheRoomHandshakeStartsTheSession()
        {
            var started = new List<bool>();
            h.Cloud.SessionStarted += started.Add;
            h.Cloud.OnRoom(From(g, Join()));
            Assert.That(h.Cloud.InSession, Is.True);
            Assert.That(h.Cloud.Opponent.Get("id"), Is.EqualTo(g.Cloud.MyId));
            Assert.That(started, Is.EqualTo(new[] { true }), "session_started(is_host)");
            List<GDict> said = Said(hTcp);
            Assert.That(Kinds(said), Is.EqualTo(new[] { "joined" }), "a \"join\" is answered");
            Assert.That(said[0].Get("wv"), Is.EqualTo(4.0), "with this build's gun numbers (Weapons.NUMBERS_V)");
            Assert.That(said[0].Get("f"), Is.EqualTo(h.Cloud.MyId));
            Assert.That(said[0].Get("n"), Is.EqualTo(1.0), "the host's first room message");
            // The guest takes the "joined": its session starts too, and it does not answer that.
            var gStarted = new List<bool>();
            g.Cloud.SessionStarted += gStarted.Add;
            g.Cloud.OnRoom(From(h, new GDict { ["k"] = "joined", ["wv"] = 4L }));
            Assert.That(g.Cloud.InSession, Is.True);
            Assert.That(gStarted, Is.EqualTo(new[] { false }));
            Assert.That(Said(gTcp), Is.Empty);
            // A second "join" (the other phone said it again before our "joined" came) does not start another session.
            h.Cloud.OnRoom(From(g, Join()));
            Assert.That(started, Is.EqualTo(new[] { true }));
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "joined" }));
        }

        [Test]
        public void AReplayedStateAndAnEventWithANestedValueAreDropped()
        {
            InSession();
            Listen();
            var state = new List<object>();
            for (int i = 0; i < 10; i++)
                state.Add(1L);
            byte[] st = From(g, new GDict { ["k"] = "st", ["s"] = state, ["t"] = 5L });
            h.Cloud.OnRoom(st);
            h.Cloud.OnRoom(st);
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ev", ["e"] = "hit", ["d"] = new List<object> { 10L, "head", new GDict { ["x"] = 1L } } }));
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ev", ["e"] = "pick", ["d"] = new List<object> { "rifle", 1L } }));
            Assert.That(states, Is.EqualTo(1));
            Assert.That(events.Count, Is.EqualTo(1));
            Assert.That(events[0][0], Is.EqualTo("pick"));
            Assert.That(GV.Equal(events[0][1], new List<object> { "rifle", 1.0 }), Is.True);
        }

        [Test]
        public void SilenceIsLeftAndAwayIsConnectionLost()
        {
            InSession();
            Listen();
            Frame();
            Assert.That(h.Cloud.InSession, Is.True, "a normal frame keeps the local match");
            h.Cloud.LastHeard = clock.TicksMs - Cloud.SILENCE_MS - 100;
            Frame();
            Assert.That(h.Cloud.InSession, Is.False);
            Assert.That(ended, Is.EqualTo(new[] { "left" }), "a silent other phone has left the local match");
            // Again in a match: this phone away about as long as the other waits.
            h.Cloud.EnterRoom(new GDict { ["id"] = g.Cloud.MyId, ["name"] = "GUEST", ["bundle"] = "default", ["room"] = "lan", ["aes"] = aes, ["mac"] = mac });
            h.Tcp = hTcp;
            h.Ok = true;
            h.Cloud.OnRoom(From(g, Join()));
            Frame();
            Assert.That(h.Cloud.InSession, Is.True);
            // (well into the match: a frame gap in the first LOAD_STALL_MS after the arena listens is the load)
            h.Cloud.FrameMs = Math.Max(h.Cloud.FrameMs, Cloud.LOAD_STALL_MS + 2000);
            h.Cloud.ListenMs = h.Cloud.FrameMs - Cloud.LOAD_STALL_MS - 1000;
            h.Cloud.CheckAway(h.Cloud.FrameMs + Cloud.AWAY_MS + 500);
            Assert.That(h.Cloud.InSession, Is.False);
            Assert.That(ended, Is.EqualTo(new[] { "left", "connection lost" }),
                "a phone away about as long as the other waits ends the local match as connection lost");
        }

        [Test]
        public void AnOtherPhoneThatJustSaidItWasLoadingHasTheLoadStallMore()
        {
            // The 21 Dec LAN fixes: cloud.gd's wait (its _process, which the Lan's Cloud never runs): a keep-alive heard
            // SILENCE_MS + LOAD_STALL_MS ago at most, the other arena's first frames may stall a while longer.
            InSession();
            Listen();
            Frame();
            h.Cloud.PeerKaMs = clock.TicksMs - 1000;
            h.Cloud.LastHeard = clock.TicksMs - Cloud.SILENCE_MS - 100;
            Frame();
            Assert.That(h.Cloud.InSession, Is.True, "a keep-alive a second ago: SILENCE_MS + 100 is the load");
            Assert.That(ended, Is.Empty);
            h.Cloud.LastHeard = clock.TicksMs - Cloud.SILENCE_MS - Cloud.LOAD_STALL_MS - 100;
            Frame();
            Assert.That(h.Cloud.InSession, Is.False);
            Assert.That(ended, Is.EqualTo(new[] { "left" }), "SILENCE_MS + LOAD_STALL_MS + 100: it has left");
        }

        [Test]
        public void AKeepAliveLongAgoAddsNothingToTheSilence()
        {
            InSession();
            Listen();
            Frame();
            h.Cloud.PeerKaMs = clock.TicksMs - Cloud.SILENCE_MS - Cloud.LOAD_STALL_MS - 100;
            h.Cloud.LastHeard = clock.TicksMs - Cloud.SILENCE_MS - 100;
            Frame();
            Assert.That(h.Cloud.InSession, Is.False);
            Assert.That(ended, Is.EqualTo(new[] { "left" }), "the keep-alive is past SILENCE_MS + LOAD_STALL_MS: SILENCE_MS + 100 has left");
        }

        // ---------------------------------------------------------------- the handshake and the session (cloud.gd)

        [Test]
        public void JoinGoesOutEverySecondUntilTheSessionStarts()
        {
            Frame();
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "join" }), "the first frame in the room says it");
            for (int i = 0; i < 9; i++)
                Frame(100);
            Assert.That(Said(hTcp), Is.Empty, "not again within the second");
            Frame(150);
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "join" }), "then once a second");
            InSession();
            Frame(1000);
            Assert.That(Kinds(Said(hTcp)), Does.Not.Contain("join"), "never in the session");
        }

        [Test]
        public void NothingGoesOutBeforeTheHostTookThePairing()
        {
            g.Ok = false;
            clock.TicksUs += 16000;
            g.Process(0.016);
            Assert.That(gTcp.Put, Is.Empty, "lan.gd _room_send: not before the host's \"ok\"");
            g.Ok = true;
            clock.TicksUs += 1000000;
            g.Process(1.0);
            Assert.That(Kinds(Said(gTcp)), Is.EqualTo(new[] { "join" }));
        }

        [Test]
        public void AKeepAliveGoesOutWhileTheMatchLoads()
        {
            InSession();
            Frame();
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "ka" }), "the arena does not listen yet: a keep-alive");
            Frame(500);
            Assert.That(Said(hTcp), Is.Empty);
            Frame(500);
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "ka" }), "once a second");
            Listen();
            Frame(1000);
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "pi" }), "the arena is up: the room ping instead");
            // The other phone's keep-alive is heard, but it is not word that its arena is up.
            long live = h.Cloud.LastLive;
            clock.TicksUs += 1000;
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ka" }));
            Assert.That(h.Cloud.PeerKaMs, Is.EqualTo(clock.TicksMs));
            Assert.That(h.Cloud.LastLive, Is.EqualTo(live), "LOAD_KINDS");
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ev", ["e"] = "ready", ["d"] = new List<object>() }));
            Assert.That(h.Cloud.LastLive, Is.EqualTo(clock.TicksMs));
        }

        [Test]
        public void ThePingIsAnsweredOnceTheArenaListensWithinItsBudget()
        {
            InSession();
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "pi", ["i"] = 7L }));
            Assert.That(Said(hTcp), Is.Empty, "no arena listening: no answer");
            Listen();
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "pi", ["i"] = 8L }));
            List<GDict> said = Said(hTcp);
            Assert.That(Kinds(said), Is.EqualTo(new[] { "po" }));
            Assert.That(said[0].Get("i"), Is.EqualTo(8.0));
            Assert.That(h.Cloud.PongBudget, Is.EqualTo(2.0));
            h.Cloud.PongBudget = 0.5;
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "pi", ["i"] = 9L }));
            Assert.That(Said(hTcp), Is.Empty, "a flood of pings is not answered in kind");
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "pi", ["i"] = "9" }));
            Assert.That(Said(hTcp), Is.Empty);
        }

        [Test]
        public void APongMeasuresTheRoundTrip()
        {
            InSession();
            h.Cloud.PeerPings[3] = clock.TicksMs - 40;
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "po", ["i"] = 3L }));
            Assert.That(h.Cloud.PeerRtt, Is.EqualTo(NetPing.Smooth(-1, 40)));
            Assert.That(h.Cloud.PeerPings.ContainsKey(3), Is.False);
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "po", ["i"] = 3L }));
            Assert.That(h.Cloud.PeerRtt, Is.EqualTo(NetPing.Smooth(-1, 40)), "an answer to no ping of ours");
            Assert.That(h.Cloud.MatchPing(), Is.EqualTo(NetPing.MatchMs(h.Cloud.PeerRtt, h.Cloud.RelayRtt, h.Cloud.Status == "online")));
            Assert.That(h.Cloud.RelayPing(), Is.EqualTo(-1), "no relay in a local match");
        }

        [Test]
        public void OtherGunNumbersEndThePairing()
        {
            var failed = new List<string>();
            h.Cloud.InviteFailed += failed.Add;
            string name = GV.Str(h.Cloud.Opponent["name"]);
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "join", ["wv"] = 1L }));
            Assert.That(h.Cloud.InSession, Is.False);
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "ev" }), "a \"bye\" first");
            Assert.That(failed, Is.EqualTo(new[] { name }), "invite_failed(who)");
            Assert.That(h.Cloud.Room, Is.EqualTo(""), "the room is left");
            Assert.That(h.Tcp, Is.Null, "and the connection closed (lan.gd _leave_room)");
            Assert.That(h.Cloud.Status, Is.EqualTo("offline"));
        }

        [Test]
        public void AHandshakeWithoutNumbersOrFromABlockedPlayerStartsNothing()
        {
            game.Block(g.Cloud.MyId, "GUEST");
            h.Cloud.OnRoom(From(g, Join()));
            Assert.That(h.Cloud.InSession, Is.False, "blocked meanwhile");
            Assert.That(Said(hTcp), Is.Empty);
            game.Unblock(g.Cloud.MyId);
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "join" }));
            Assert.That(h.Cloud.InSession, Is.False, "an older build (no \"wv\")");
        }

        [Test]
        public void ByeEndsTheSessionAsLeftAndThisPhoneSaysByeToo()
        {
            InSession();
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ev", ["e"] = "bye", ["d"] = new List<object>() }));
            Assert.That(ended, Is.EqualTo(new[] { "left" }));
            Assert.That(h.Cloud.LastEndReason, Is.EqualTo("left"));
            List<GDict> said = Said(hTcp);
            Assert.That(Kinds(said), Is.EqualTo(new[] { "ev" }));
            Assert.That(said[0].Get("e"), Is.EqualTo("bye"));
            Assert.That(h.Tcp, Is.Null);
            Assert.That(h.Ok, Is.False);
            Assert.That(h.Cloud.Room, Is.EqualTo(""));
        }

        [Test]
        public void EventsWaitForTheArenaAtMostMaxQueued()
        {
            InSession();
            for (int i = 0; i < Cloud.MAX_QUEUED + 3; i++)
                h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ev", ["e"] = "ready", ["d"] = new List<object> { (long)i } }));
            Assert.That(h.Cloud.Queue.Count, Is.EqualTo(Cloud.MAX_QUEUED));
            Assert.That(GV.Equal(h.Cloud.Queue[0], new List<object> { "ready", new List<object> { 0.0 } }), Is.True);
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ev", ["e"] = 5L, ["d"] = new List<object>() }));
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ev", ["e"] = "x", ["d"] = "no list" }));
            var many = new List<object>();
            for (int i = 0; i < 17; i++)
                many.Add(1L);
            Listen();
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "ev", ["e"] = "x", ["d"] = many }));
            Assert.That(events, Is.Empty, "a kind that is no text, data that is no list or more than 16 values");
        }

        // ---------------------------------------------------------------- states

        [Test]
        public void AStateGoesOutCompactAndARepeatOnlySoOften()
        {
            InSession();
            float[] s = { 1.234f, 2f, -0.005f, 0.0004f, 3.14159f, 100f, 99.95f, 0f, 1e10f, 7.5f };
            long t = clock.TicksMs;
            Assert.That(h.Cloud.SendState(s, t), Is.True);
            List<GDict> said = Said(hTcp);
            Assert.That(Kinds(said), Is.EqualTo(new[] { "st" }));
            Assert.That(said[0].Get("t"), Is.EqualTo((double)t));
            // (what the other phone reads: the compact numbers, each a float once JSON parsed it)
            var sent = (List<object>)said[0]["s"];
            List<object> compact = Cloud.CompactState(s);
            Assert.That(sent.Count, Is.EqualTo(compact.Count));
            for (int i = 0; i < sent.Count; i++)
                Assert.That(GV.Float(sent[i]), Is.EqualTo(GV.Float(compact[i])), "value " + i);
            Assert.That(h.Cloud.RelayStatesOut, Is.EqualTo(1));
            Assert.That(h.Cloud.SendState(s, t), Is.False, "one state a millisecond");
            Assert.That(h.Cloud.SendState(s, t + 50), Is.True, "the same state once more");
            Assert.That(h.Cloud.SendState(s, t + 100), Is.False, "then not within STATE_IDLE_MS");
            Assert.That(h.Cloud.SendState(s, t + 50 + Cloud.STATE_IDLE_MS), Is.True, "and every STATE_IDLE_MS");
            s[0] = 5f;
            Assert.That(h.Cloud.SendState(s, t + 51 + Cloud.STATE_IDLE_MS), Is.True, "a new state at once");
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "st", "st", "st" }));
            h.Cloud.InSession = false;
            Assert.That(h.Cloud.SendState(s, t + 1000), Is.False, "no session");
        }

        [Test]
        public void TheCompactStateIsGodots()
        {
            float[] s = { 1.234f, 2f, -0.005f, 0.0004f, 3.14159f, 100f, 99.95f, 0f, 1e10f, 7.5f };
            List<object> a = Cloud.CompactState(s);
            Assert.That(a[0], Is.EqualTo(1.23));
            Assert.That(a[1], Is.EqualTo(2L), "a whole value as an int");
            Assert.That(a[2], Is.EqualTo(0L), "-0.005 to a hundredth (the float just above it)");
            Assert.That(a[3], Is.EqualTo(0L), "0.0004 to a thousandth");
            Assert.That(a[4], Is.EqualTo(3.142));
            Assert.That(a[5], Is.EqualTo(100L));
            Assert.That(a[6], Is.EqualTo(GMath.Snapped(99.95f, 0.1)));
            Assert.That(a[7], Is.EqualTo(0L));
            Assert.That(a[8], Is.InstanceOf<double>(), "1e10 is no int (1e9 at most)");
            Assert.That(a[9], Is.EqualTo(7.5));
            Assert.That(GodotJson.Stringify(a), Is.EqualTo("[1.23,2,0,0,3.142,100,99.9,0,10000000000.0,7.5]"),
                "the text on the wire: a whole value with no fraction");
            Assert.That(Cloud.CompactState(new float[0]), Is.Empty);
        }

        [Test]
        public void AStateIsTakenOnceAndInOrder()
        {
            InSession();
            var got = new List<float[]>();
            h.Cloud.StateReceived += got.Add;
            var ten = new List<object> { 1L, 2.5, 3L, 4L, 5L, 6L, 7L, 8L, 9L, 10L };
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "st", ["s"] = ten, ["t"] = 100L }));
            Assert.That(got.Count, Is.EqualTo(1));
            Assert.That(got[0][1], Is.EqualTo(2.5f));
            Assert.That(h.Cloud.LastStateSentMs, Is.EqualTo(100));
            Assert.That(h.Cloud.RelayStatesIn, Is.EqualTo(1));
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "st", ["s"] = ten, ["t"] = 100L }));
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "st", ["s"] = ten, ["t"] = 99L }));
            Assert.That(got.Count, Is.EqualTo(1), "a \"t\" no newer than the newest taken");
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "st", ["s"] = new List<object> { 1L, 2L }, ["t"] = 200L }));
            var text = new List<object>(ten) { [3] = "4" };
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "st", ["s"] = text, ["t"] = 201L }));
            Assert.That(got.Count, Is.EqualTo(1), "not STATE_SIZE numbers");
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "st", ["s"] = ten }));
            Assert.That(got.Count, Is.EqualTo(2), "an older build's state without its clock");
            Assert.That(h.Cloud.LastStateSentMs, Is.EqualTo(-1));
            Assert.That(h.Cloud.RelayStatesIn, Is.EqualTo(2));
        }

        [Test]
        public void ANewSessionTakesStatesFromTheStart()
        {
            InSession();
            var ten = new List<object> { 1L, 2L, 3L, 4L, 5L, 6L, 7L, 8L, 9L, 10L };
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "st", ["s"] = ten, ["t"] = 5000L }));
            h.Cloud.EndSession("left");
            h.Cloud.EnterRoom(new GDict { ["id"] = g.Cloud.MyId, ["name"] = "GUEST", ["bundle"] = "default", ["room"] = "lan", ["aes"] = aes, ["mac"] = mac });
            h.Tcp = hTcp;
            h.Ok = true;
            h.Cloud.OnRoom(From(g, Join()));
            Assert.That(h.Cloud.RelayStatesIn, Is.EqualTo(0), "_direct_begin's counters");
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "st", ["s"] = ten, ["t"] = 10L }));
            Assert.That(states, Is.EqualTo(2), "an earlier clock in a new session (_direct_begin: _state_in_t = -1)");
        }

        [Test]
        public void ATickIsDroppedWhileTheLinkStalls()
        {
            InSession();
            h.Cloud.SendEvent("tk", new List<object> { 1L }, clock.TicksMs);
            Assert.That(Kinds(Said(hTcp)), Is.EqualTo(new[] { "ev" }));
            h.Cloud.PingreqMs = clock.TicksMs - Cloud.STALL_MS;
            h.Cloud.SendEvent("tk", new List<object> { 2L }, clock.TicksMs);
            Assert.That(Said(hTcp), Is.Empty);
            Assert.That(h.Cloud.RelayStallDrops, Is.EqualTo(1));
            h.Cloud.SendEvent("hit", null, clock.TicksMs);
            List<GDict> said = Said(hTcp);
            Assert.That(said[0].Get("e"), Is.EqualTo("hit"));
            Assert.That(said[0].Get("d"), Is.EqualTo(new List<object>()));
            h.Cloud.InSession = false;
            h.Cloud.SendEvent("hit");
            Assert.That(Said(hTcp), Is.Empty, "no session");
        }

        // ---------------------------------------------------------------- talk and voice

        [Test]
        public void ChatLinesComeCleanedAtTheChatsRate()
        {
            InSession();
            var lines = new List<string>();
            var from = new List<string>();
            h.Cloud.ChatReceived += lines.Add;
            h.Cloud.ChatFrom += (line, id, team) => from.Add(line + "|" + id + "|" + team);
            for (int i = 0; i < 3; i++)
                h.Cloud.OnRoom(From(g, new GDict { ["k"] = "chat", ["x"] = "  hello  there " + i }));
            Assert.That(lines, Is.EqualTo(new[] { "HELLO THERE 0", "HELLO THERE 1" }), "a burst of two");
            Assert.That(from[0], Is.EqualTo("HELLO THERE 0|" + g.Cloud.MyId + "|False"));
            clock.TicksUs += (long)(NetChat.RATE_S * 1000000);
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "chat", ["x"] = "again" }));
            Assert.That(lines.Count, Is.EqualTo(3), "one per RATE_S");
            game.Settings["chat"] = false;
            clock.TicksUs += 10000000;
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "chat", ["x"] = "muted" }));
            Assert.That(lines.Count, Is.EqualTo(3), "CHAT off");
        }

        [Test]
        public void QuickPhrasesAndStickersComeByTheirIds()
        {
            InSession();
            var said = new List<string>();
            var stickers = new List<long>();
            h.Cloud.ChatFrom += (line, id, team) => said.Add(line);
            h.Cloud.StickerFrom += (id, f) => stickers.Add(id);
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "chat", ["x"] = "GG", ["i"] = 0L }));
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "chat", ["x"] = "LAUGH", ["stk"] = 1L }));
            Assert.That(said, Is.EqualTo(new[] { NetChat.QuickText(0L) }), "\"chat\" with \"i\": a quick phrase (\"qc\")");
            Assert.That(stickers, Is.EqualTo(new[] { 1L }), "\"chat\" with \"stk\": a sticker");
            var d = new GDict { ["k"] = "chat", ["x"] = "LAUGH", ["stk"] = 1L };
            Assert.That(Cloud.TalkKind(d, "chat"), Is.EqualTo("stk"));
            Assert.That(d.Get("i"), Is.EqualTo(1L));
            Assert.That(d.Get("k"), Is.EqualTo("stk"));
            Assert.That(Cloud.TalkKind(new GDict { ["k"] = "chat", ["x"] = "hi" }, "chat"), Is.EqualTo("chat"));
            Assert.That(Cloud.TalkKind(new GDict { ["i"] = 1L }, "st"), Is.EqualTo("st"));
        }

        [Test]
        public void VoiceFramesPlayWithTheSpeakerOnAndNotTooMany()
        {
            InSession();
            var frames = new List<byte[]>();
            var from = new List<string>();
            h.Cloud.VoiceReceived += frames.Add;
            h.Cloud.VoiceFrom += (f, id, mate) => from.Add(id + "|" + mate);
            var frame = new byte[NetVoice.HEADER + 10];
            frame[0] = 1;
            string b64 = GStr.Base64(frame);
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "vo", ["a"] = b64 }));
            Assert.That(frames.Count, Is.EqualTo(1));
            Assert.That(from, Is.EqualTo(new[] { g.Cloud.MyId + "|False" }), "the 1 vs 1's opponent is no teammate");
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "vo", ["a"] = new string('A', NetVoice.MAX_B64 + 4) }));
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "vg", ["s"] = b64 }));
            Assert.That(frames.Count, Is.EqualTo(1), "too long, or a team frame from no teammate");
            for (int i = 0; i < 20; i++)
                h.Cloud.OnRoom(From(g, new GDict { ["k"] = "vo", ["a"] = b64 }));
            Assert.That(frames.Count, Is.EqualTo((int)NetVoice.MAX_FRAMES_S), "MAX_FRAMES_S at once");
            game.Settings["speaker_mode"] = (long)NetVoice.OFF;
            clock.TicksUs += 10000000;
            h.Cloud.OnRoom(From(g, new GDict { ["k"] = "vo", ["a"] = b64 }));
            Assert.That(frames.Count, Is.EqualTo((int)NetVoice.MAX_FRAMES_S), "the SPEAKER off");
        }

        // ---------------------------------------------------------------- the transport and the arena's note

        [Test]
        public void LeavingTheRoomClosesTheConnection()
        {
            h.MyIp = "192.168.1.4";
            h.Cloud.Status = "online";
            h.Rxb = new byte[] { 0, 1 };
            h.OutQ.Add(new byte[] { 0, 1, 7 });
            h.OutQOff = 1;
            h.OutQBytes = 2;
            h.WaitingAccept = true;
            h.LeaveRoom();
            Assert.That(h.Cloud.Room, Is.EqualTo(""));
            Assert.That(h.Cloud.Opponent.Count, Is.EqualTo(0));
            Assert.That(h.Tcp, Is.Null);
            Assert.That(h.Rxb, Is.Empty);
            Assert.That(h.OutQ, Is.Empty);
            Assert.That(h.OutQOff + h.OutQBytes, Is.EqualTo(0), "_queue_clear");
            Assert.That(h.MyIp, Is.EqualTo(""));
            Assert.That(h.Ok, Is.False);
            Assert.That(h.WaitingAccept, Is.False);
            Assert.That(h.Cloud.Status, Is.EqualTo("offline"));
        }

        // ---------------------------------------------------------------- the send queue (the 21 Dec LAN fixes, main's lan.gd)

        /// `n` bytes of a pattern (each byte its own place's, from `seed`).
        static byte[] Pattern(int n, int seed)
        {
            var b = new byte[n];
            for (int i = 0; i < n; i++)
                b[i] = (byte)(seed + i * 31);
            return b;
        }

        static byte[] Joined(List<byte[]> parts)
        {
            var all = new List<byte>();
            foreach (byte[] p in parts)
                all.AddRange(p);
            return all.ToArray();
        }

        [Test]
        public void WhatTheConnectionDoesNotTakeNowGoesOnLaterInOrder()
        {
            // (_send_frame, _drain: put_partial_data, never a write that waits; the rest waits for the next frame)
            hTcp.Takes = 1500;                       // (the connection takes 1500 bytes now)
            byte[] a = Pattern(3000, 11), b = Pattern(500, 77);
            h.SendFrame(a);
            h.SendFrame(b);
            Assert.That(h.OutQ.Count, Is.EqualTo(2), "the rest of the first frame and the second wait");
            Assert.That(h.OutQOff, Is.EqualTo(1500));
            Assert.That(h.OutQBytes, Is.EqualTo(3002 + 502 - 1500));
            hTcp.Takes = 2000;
            h.PollTcp();                             // (the next frame: what waits goes first)
            Assert.That(h.OutQ.Count, Is.EqualTo(1));
            Assert.That(h.OutQOff, Is.EqualTo(498));
            Assert.That(h.OutQBytes, Is.EqualTo(4));
            hTcp.Takes = int.MaxValue;
            h.PollTcp();
            Assert.That(h.OutQ, Is.Empty);
            Assert.That(h.OutQOff + h.OutQBytes, Is.EqualTo(0));
            Assert.That(hTcp.Put.ConvertAll(p => p.Length), Is.EqualTo(new[] { 1500, 1502, 498, 4 }), "as the connection took them");
            Assert.That(Joined(hTcp.Put), Is.EqualTo(Joined(new List<byte[]> { Lan.Frame(a), Lan.Frame(b) })), "every byte, in order");
            Assert.That(h.Tcp, Is.SameAs(hTcp), "the connection is kept");
            Assert.That(ended, Is.Empty);
        }

        [Test]
        public void ANewMatchOrPairingStartsWithNothingWaiting()
        {
            hTcp.Takes = 0;
            h.SendFrame(Pattern(100, 3));
            Assert.That(h.OutQBytes, Is.EqualTo(102));
            h.QueueClear();
            Assert.That(h.OutQ, Is.Empty);
            Assert.That(h.OutQOff + h.OutQBytes, Is.EqualTo(0));
            hTcp.Takes = int.MaxValue;
            h.SendFrame(Pattern(10, 5));
            Assert.That(hTcp.Put.ConvertAll(p => p.Length), Is.EqualTo(new[] { 12 }), "nothing of the cleared frame goes");
            Assert.That(h.OutQBytes, Is.EqualTo(0));
        }

        [Test]
        public void PastMaxQueueWaitingTheMatchEndsAsConnectionLost()
        {
            h.Cloud.OnRoom(From(g, Join()));
            Assert.That(h.Cloud.InSession, Is.True);
            hTcp.Takes = 0;                          // (the other phone froze: its connection takes nothing more)
            int frames = 0;
            while (h.OutQBytes <= Lan.MAX_QUEUE)
            {
                h.SendFrame(new byte[4000]);
                frames++;
            }
            Assert.That(frames, Is.EqualTo((int)(Lan.MAX_QUEUE / 4002) + 1));
            long waiting = h.OutQBytes;
            h.SendFrame(new byte[4000]);
            Assert.That(h.OutQBytes, Is.EqualTo(waiting), "over MAX_QUEUE nothing more piles up");
            Assert.That(h.Cloud.InSession, Is.True, "until the next look at the connection");
            h.PollTcp();
            Assert.That(h.Tcp, Is.Null);
            Assert.That(hTcp.Closed, Is.True, "this phone closes it");
            Assert.That(h.Cloud.InSession, Is.False);
            Assert.That(ended, Is.EqualTo(new[] { "connection lost" }), "not \"left\": the other phone said nothing");
            Assert.That(h.OutQ, Is.Empty);
            Assert.That(h.OutQOff + h.OutQBytes, Is.EqualTo(0));
            Assert.That(h.Cloud.Status, Is.EqualTo("offline"));
        }

        [Test]
        public void PastMaxQueueWaitingBeforeTheMatchThePairingIsGone()
        {
            var failed = new List<string>();
            h.PairFailed += failed.Add;
            hTcp.Takes = 0;
            while (h.OutQBytes <= Lan.MAX_QUEUE)
                h.SendFrame(new byte[4000]);
            h.PollTcp();
            Assert.That(failed, Is.EqualTo(new[] { "gone" }), "in the room only: pair_failed(\"gone\")");
            Assert.That(h.Cloud.Room, Is.EqualTo(""));
            Assert.That(h.Tcp, Is.Null);
            Assert.That(hTcp.Closed, Is.True);
            Assert.That(ended, Is.Empty);
        }

        [Test]
        public void TheOnlineCloudsRoomSendsNothing()
        {
            var online = new Cloud(null, clock, files, game, null, log);
            online.EnterRoom(new GDict { ["id"] = "x", ["name"] = "X", ["bundle"] = "default", ["room"] = "r", ["aes"] = aes, ["mac"] = mac });
            online.RoomSend(new GDict { ["k"] = "ka" });
            Assert.That(online.Seq, Is.EqualTo(0), "no room packet made: the online match room is not ported");
            online.LeaveRoom();
            Assert.That(online.Room, Is.EqualTo(""));
        }

        [Test]
        public void TheArenasNoteAndRecordAreKept()
        {
            h.Cloud.NoteMatch(true, 2, 1, "LONE WOLF", 3, "ab");
            Assert.That(GodotJson.Stringify(h.Cloud.ResumeNote), Is.EqualTo(GodotJson.Stringify(new GDict
            {
                ["counted"] = true, ["mine"] = 2L, ["theirs"] = 1L, ["mode"] = "LONE WOLF", ["round"] = 3L, ["picks"] = "ab",
                ["mode_id"] = "lonewolf",
            })));
            h.Cloud.MatchRecorded();
            Assert.That(h.Cloud.ResumeOff, Is.True);
            Assert.That(h.Cloud.AppPaused(), Is.False);
            h.Cloud.PauseChanged(true);
            Assert.That(h.Cloud.AppPaused(), Is.True);
            h.Cloud.PauseChanged(false);
            Assert.That(h.Cloud.AppPaused(), Is.False);
        }

        [Test]
        public void TheLansCloudWaitsAsLanGd()
        {
            Assert.That(h.Cloud.GraceMs(), Is.EqualTo(h.GraceMs()), "grace_ms: SILENCE_MS");
            Assert.That(h.Cloud.SelfGraceMs(), Is.EqualTo(h.SelfGraceMs()), "self_grace_ms: AWAY_MS");
        }

        [Test]
        public void ASessionIsTheLansOnlyWhenItsRoomRunsOverTheLan()
        {
            // game.gd local_match(): `session is Lan` (App's LanHooks asks Lan.Of)
            Assert.That(Lan.Of(h.Cloud), Is.SameAs(h));
            Assert.That(Lan.Of(g.Cloud), Is.SameAs(g));
            Assert.That(Lan.Of(new Cloud(null, clock, files, game, null, log)), Is.Null, "the online Cloud is no Lan");
            Assert.That(Lan.Of(null), Is.Null);
        }
    }
}
