// The test-world build, tests only: Assets/WolfArena/Tests/App/MatchNetOverlayTests.cs (PlayMode, WolfArena.App.Tests). THE
// ONLINE MATCH'S NETWORK NUMBERS on the debug overlay's plate and the one line of the log at a match's end (App/DebugOverlay
// NetNumbers, over Net.Protocol's MatchNetMeter, whose own tests hold what each number counts): in the server line's place
// while a match is on, gone after it, read from the online match NetarenaHooks attached to the scene, and in no build but
// the test-world one (this run is none: the tests turn them on). The match's socket is the test's; nothing leaves the
// machine.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.App.Tests
{
    public class MatchNetOverlayTests
    {
        const string TestApp = "com.lonewolf.arena.unity";
        const string Url = "ws://127.0.0.1:47861/v1/match/q-net-numbers";
        const string Ticket = "TEST-TICKET-ONLY.eyJyIjoibmV0In0.c2ln";

        [SetUp]
        public void AnOverlayThatAsksNoServer()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
        }

        [TearDown]
        public void PutBack()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = true;
            DebugOverlay.NetNumbers = ServerConfig.TestWorld;
            NetarenaHooks.NewHud = null;
            Services.Reset();
        }

        [Test]
        public void OnlyTheTestWorldBuildHasThem()
        {
            Assert.That(DebugOverlay.NetNumbers, Is.False, "this run is no test-world build");
            DebugOverlay overlay = DebugOverlay.Ensure(TestApp);
            Assert.That(overlay.NetLabel.gameObject.activeSelf, Is.False);
            Assert.That(overlay.ServerLabel.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void TheyTakeTheServerLinesPlaceWhileAMatchIsOnAndTheLogGetsOneLineAtItsEnd()
        {
            DebugOverlay overlay = DebugOverlay.Ensure(TestApp);
            overlay.ShowStatus(new StatusResult(true, 200, 85, ""));
            string server = overlay.ServerLabel.text;
            var match = new MatchNetReading { On = true, Welcomes = 1, Socket = 1, SnapEvery = 2, Tick = 1000, RttMs = 38 };
            double now = 0;
            for (int i = 0; i < 130; i++)
            {
                now += 1000.0 / 60;
                match.Frames++;
                match.Tick += 2;
                match.Snapshots++;
                if (i % 2 == 0) { match.Tick -= 2; match.Snapshots--; }
                Assert.That(overlay.MeasureNet(in match, now), Is.Null);
            }
            Assert.That(overlay.NetLabel.text, Does.Match("^ping 38 ms  tick 1[0-9]{3} 60/s\nsnap 30/s  lost 0  late 0$"));
            Assert.That(overlay.NetLabel.gameObject.activeSelf, Is.True);
            Assert.That(overlay.ServerLabel.gameObject.activeSelf, Is.False, "in the server line's place: the plate gets one line taller, no more");
            Assert.That(overlay.NetLabel.raycastTarget, Is.False, "it takes no touch");
            Assert.That(overlay.NetLabel.preferredWidth, Is.LessThan(320f), "no wider than a corner of the screen (1280 wide)");

            match.Ended = true;
            Assert.That(overlay.MeasureNet(in match, now + 16), Does.StartWith("WolfArena: online match over: 2 s, ping "));
            Assert.That(overlay.MeasureNet(in match, now + 32), Is.Null, "one line a match");
            Assert.That(overlay.NetLabel.gameObject.activeSelf, Is.False);
            Assert.That(overlay.ServerLabel.gameObject.activeSelf, Is.True);
            Assert.That(overlay.ServerLabel.text, Is.EqualTo(server), "the server's answer is back");
        }

        [UnityTest]
        public IEnumerator TheyAreTheOnlineMatchsOfTheScene()
        {
            DebugOverlay.NetNumbers = true;
            DebugOverlay overlay = DebugOverlay.Ensure(TestApp);
            var game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            game.TeamMatch = new GDict { { "size", 2L }, { "online", true }, { "mode_id", "duo" } };
            Services.Register<GameState>(game);
            var entryGo = new GameObject("Team arena net entry (test)");
            var matchGo = new GameObject("Online match (test)");
            try
            {
                var net = new OneSocket();
                var match = matchGo.AddComponent<OnlineMatch>();
                Action<ServerReply> answer = null;
                match.Begin(new MatchSearch((body, reply) => answer = reply), net, (int)MatchMode.Duo, true);
                NetarenaHooks.NewHud = _ => new NetarenaHooksTests.MatchHud();
                NetarenaHooks.Attach(entryGo.transform, match, null, null, null);
                yield return null;
                Assert.That(overlay.NetLabel.gameObject.activeSelf, Is.False, "searching: no match yet");
                answer(new ServerReply
                {
                    Ok = true,
                    Data = new GDict
                    {
                        { "room", "q-net-numbers" }, { "slot", 0L }, { "team", 0L }, { "mode", (long)MatchMode.Duo }, { "url", Url }, { "ticket", Ticket },
                    },
                });
                for (int i = 0; i < 60 && net.Peer == null; i++)
                    yield return null;
                Assert.That(net.Peer, Is.Not.Null, "seated: the socket is made");
                net.Peer.Start();
                double until = Time.realtimeSinceStartupAsDouble + 20;      // (a slow machine: the text comes after a second)
                while (overlay.NetLabel.text.Length == 0 && Time.realtimeSinceStartupAsDouble < until)
                    yield return null;
                Assert.That(overlay.NetLabel.gameObject.activeSelf, Is.True);
                Assert.That(overlay.NetLabel.text, Does.Match("^ping .*  tick [0-9]+ [0-9]+/s\nsnap [0-9]+/s  lost 0  late [0-9]+$"));

                LogAssert.Expect(LogType.Log, new Regex("^WolfArena: online match left before its result: [0-9]+ s, ping "));
                UnityEngine.Object.DestroyImmediate(matchGo);       // (the scene goes: Android's own back, a crash of the match)
                yield return null;
                yield return null;
                Assert.That(overlay.NetLabel.gameObject.activeSelf, Is.False);
                Assert.That(overlay.ServerLabel.gameObject.activeSelf, Is.True);
            }
            finally
            {
                if (matchGo != null)
                    UnityEngine.Object.DestroyImmediate(matchGo);
                UnityEngine.Object.DestroyImmediate(entryGo);
            }
        }

        /// The match's one socket: a room that lets the phone in and sends its 30 snapshots a second.
        sealed class OneSocket : INetFactory
        {
            public RoomPeer Peer;
            public IWebSocketPeer NewWebSocket() => Peer = new RoomPeer();
            public IUdpPeer NewUdp() => throw new NotSupportedException();
        }

        sealed class RoomPeer : IWebSocketPeer
        {
            readonly Queue<byte[]> inbox = new Queue<byte[]>();
            readonly MatchRoomMessage m = new MatchRoomMessage();
            WsState state = WsState.Connecting;
            double t0;
            uint tick;

            public void Start()
            {
                state = WsState.Open;
                t0 = Time.realtimeSinceStartupAsDouble;
                m.Clear();
                m.Type = RoomMsg.Welcome;
                m.Welcome = new MatchWelcome
                {
                    Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Duo,
                    Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 4,
                    Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100,
                    GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
                };
                inbox.Enqueue(MatchCodec.EncodeRoom(m));
            }

            public void Poll()
            {
                if (state != WsState.Open)
                    return;
                var due = (uint)((Time.realtimeSinceStartupAsDouble - t0) * MatchProtocol.TickHz);
                while (tick + 2 <= due)
                {
                    tick += 2;
                    m.Clear();
                    m.Type = RoomMsg.Snapshot;
                    m.Snapshot.Tick = tick;
                    m.Snapshot.AckSeq = MatchProtocol.NoSeq;
                    m.Snapshot.Phase = (byte)MatchPhase.Lobby;
                    m.Snapshot.Me.Flags = MeFlags.Alive | MeFlags.OnFloor;
                    m.Snapshot.Me.Hp = 2000;
                    inbox.Enqueue(MatchCodec.EncodeRoom(m));
                }
            }

            public string[] SupportedProtocols { get; set; } = new string[0];
            public string[] HandshakeHeaders { get; set; } = new string[0];
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; }
            public int OutboundBufferSize { get; set; }
            public int MaxQueuedPackets { get; set; }
            public int ConnectToUrl(string url) => 0;
            public WsState GetReadyState() => state;
            public int GetAvailablePacketCount() => state == WsState.Open ? inbox.Count : 0;
            public byte[] GetPacket() => inbox.Count > 0 ? inbox.Dequeue() : new byte[0];
            public int Send(byte[] data) => state == WsState.Open ? 0 : 1;
            public int GetCurrentOutboundBufferedAmount() => 0;
            public void Close(int code = 1000, string reason = "") => state = WsState.Closed;
            public int GetCloseCode() => -1;
            public string GetCloseReason() => "";
            public string GetSelectedProtocol() => "";
            public int GetHandshakeStatus() => 0;
        }
    }
}
