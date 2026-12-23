// matchmake lane, tests only: Assets/WolfArena/Tests/UI/Search/OnlineMatchSeatedTests.cs (EditMode, WolfArena.UI.Tests).
// Game/Online/OnlineMatch.Seated.cs: the TeamArenaNet scene plays the seat the lobby's search found (Searches.TakeSeated,
// OnlineMatch.BeginSeated) instead of searching again: nothing without a seat (the scene's own search then), the seat's
// url and ticket straight into the match session (here a url no match socket takes: the match fails at once on
// "connect" and gives the seat back with {leave: true}, no new ask), one match an OnlineMatch; over a socket the test opens:
// the seat's url, its ticket in the socket's HELLO, LEAVE and the seat given up when the player leaves.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Tests
{
    public class OnlineMatchSeatedTests
    {
        /// Sockets the test never expects to be made.
        sealed class NoNet : INetFactory
        {
            public IWebSocketPeer NewWebSocket() => throw new InvalidOperationException("no socket in this test");
            public IUdpPeer NewUdp() => throw new InvalidOperationException("no socket in this test");
        }

        /// One socket, opened by the test: every frame sent kept (a copy: the socket clears HELLO's bytes once sent).
        sealed class TestPeer : IWebSocketPeer
        {
            public readonly List<byte[]> Sent = new List<byte[]>();
            public string Url = "";
            public WsState State = WsState.Connecting;

            public string[] SupportedProtocols { get; set; }
            public string[] HandshakeHeaders { get; set; }
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; }
            public int OutboundBufferSize { get; set; }
            public int MaxQueuedPackets { get; set; }

            public int ConnectToUrl(string url)
            {
                Url = url;
                return 0;
            }

            public void Poll()
            {
            }

            public WsState GetReadyState() => State;
            public int GetAvailablePacketCount() => 0;
            public byte[] GetPacket() => Array.Empty<byte>();

            public int Send(byte[] data)
            {
                Sent.Add((byte[])data.Clone());
                return 0;
            }

            public int GetCurrentOutboundBufferedAmount() => 0;
            public void Close(int code = 1000, string reason = "") => State = WsState.Closed;
            public int GetCloseCode() => 1000;
            public string GetCloseReason() => "";
            public string GetSelectedProtocol() => "";
            public int GetHandshakeStatus() => 0;
        }

        sealed class OneSocket : INetFactory
        {
            public readonly TestPeer Peer = new TestPeer();
            public IWebSocketPeer NewWebSocket() => Peer;
            public IUdpPeer NewUdp() => throw new InvalidOperationException("no UDP in this test");
        }

        TicketDesk desk;
        GameObject go;

        [SetUp]
        public void SetUp()
        {
            desk = new TicketDesk();
            Searches.ResetForTests();
            go = new GameObject("Online match");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(go);
            Searches.ResetForTests();
        }

        MatchSearch SeatedSearch(string url)
        {
            MatchSearch s = desk.NewSearch();
            s.Quick((int)MatchMode.Duo, MatchProtocol.Proto, MatchProtocol.Numbers);
            desk.Seat((int)MatchMode.Duo, url);
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
            return s;
        }

        [Test]
        public void WithoutASeatTheSceneSearchesItself()
        {
            var match = go.AddComponent<OnlineMatch>();
            Assert.That(match.BeginSeated(null, new NoNet(), false), Is.False);
            MatchSearch asking = desk.NewSearch();
            asking.Quick((int)MatchMode.Solo, MatchProtocol.Proto, MatchProtocol.Numbers);
            Assert.That(match.BeginSeated(asking, new NoNet(), false), Is.False, "still asking: no seat");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Idle));
            Assert.That(match.Search, Is.Null);
        }

        [Test]
        public void TheSeatGoesStraightToTheMatchSession()
        {
            MatchSearch s = SeatedSearch("http://127.0.0.1:1/match");
            int asks = desk.Searches;
            var match = go.AddComponent<OnlineMatch>();
            int done = 0;
            match.Done += _ => done++;
            Assert.That(match.BeginSeated(s, new NoNet(), false), Is.True);
            Assert.That(match.Search, Is.SameAs(s));
            Assert.That(match.Mode, Is.EqualTo((int)MatchMode.Duo), "the seat's mode");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Failed), "not a match url: no socket");
            Assert.That(match.Err, Is.EqualTo("connect"));
            Assert.That(done, Is.EqualTo(1));
            Assert.That(desk.Leaves, Is.EqualTo(1), "the seat given back");
            Assert.That(desk.Searches, Is.EqualTo(asks), "no new ask: the lobby's seat is played");
        }

        [Test]
        public void TheSeatsTicketGoesInTheHelloOfItsSocket()
        {
            const string url = "wss://127.0.0.1:1/v1/match/room_1";
            MatchSearch s = SeatedSearch(url);
            int asks = desk.Searches;
            double now = 1000;
            var session = go.AddComponent<MatchSession>();
            session.Clock = () => now;
            var net = new OneSocket();
            var match = go.AddComponent<OnlineMatch>();
            Assert.That(match.BeginSeated(s, net, false), Is.True);
            Assert.That(match.Session, Is.SameAs(session));
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Joining), "seated: the socket is being made");
            Assert.That(net.Peer.Url, Is.EqualTo(url), "the seat's url");
            Assert.That(net.Peer.Sent, Is.Empty, "HELLO waits for the socket to open");
            net.Peer.State = WsState.Open;
            now += 16;
            session.Step(now);
            Assert.That(net.Peer.Sent, Is.Not.Empty);
            var hello = new MatchClientMessage();
            Assert.That(MatchCodec.DecodeClient(net.Peer.Sent[0], hello), Is.EqualTo(MatchDecodeError.None));
            Assert.That(hello.Type, Is.EqualTo(ClientMsg.Hello), "HELLO first");
            Assert.That(hello.Proto, Is.EqualTo(MatchProtocol.Proto));
            Assert.That(hello.Numbers, Is.EqualTo(MatchProtocol.Numbers));
            Assert.That(hello.Ticket, Is.EqualTo("payload.mac"), "the seat's ticket, as wa-api gave it");
            Assert.That(desk.Searches, Is.EqualTo(asks), "no new ask: the lobby's seat is played");
            Assert.That(desk.Leaves, Is.EqualTo(0));
            match.Leave();
            Assert.That(desk.Leaves, Is.EqualTo(1), "leaving gives the seat up ({leave: true})");
            Assert.That(net.Peer.Sent[net.Peer.Sent.Count - 1][0], Is.EqualTo(ClientMsg.Leave), "LEAVE, then the socket closes");
            Assert.That(net.Peer.State, Is.EqualTo(WsState.Closed));
        }

        [Test]
        public void AnOnlineMatchPlaysOneMatch()
        {
            var match = go.AddComponent<OnlineMatch>();
            match.BeginSeated(SeatedSearch("http://127.0.0.1:1/match"), new NoNet(), false);
            Assert.Throws<InvalidOperationException>(() =>
                match.BeginSeated(SeatedSearch("http://127.0.0.1:1/match"), new NoNet(), false));
        }
    }
}
