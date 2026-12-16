// Relay lane, STEP 2e: UnityWebSocketPeer (Scripts/Net/Transport) held to Godot 4.7.2's own WebSocketPeer:
// Goldens/Relay/transport.txt (make_transport.gd, its ws.* cases), call by call, against LocalWsServer on 127.0.0.1 where
// make_transport.gd has Godot's own server. Real sockets, this machine only: each test is over in seconds. The states a
// link goes through are what Poll() shows on this (the main) thread, as cloud.gd's _process sees Godot's.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Tests
{
    public class UnityWebSocketPeerTests
    {
        LocalWsServer server;

        [TearDown]
        public void TearDown()
        {
            server?.Dispose();
            server = null;
        }

        /// <summary>Poll()s (every 5 ms) until `done`, writing down each new state; the test fails after `ms`.</summary>
        static List<WsState> PollUntil(UnityWebSocketPeer ws, Func<bool> done, int ms = 5000)
        {
            var seen = new List<WsState>();
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (true)
            {
                ws.Poll();
                WsState s = ws.GetReadyState();
                if (seen.Count == 0 || seen[seen.Count - 1] != s)
                    seen.Add(s);
                if (done())
                    return seen;
                if (DateTime.UtcNow > end)
                    Assert.Fail("not after " + ms + " ms; states seen: " + string.Join(",", seen));
                Thread.Sleep(5);
            }
        }

        static string States(List<WsState> seen)
        {
            var parts = new List<string>();
            foreach (WsState s in seen)
                parts.Add(((int)s).ToString(System.Globalization.CultureInfo.InvariantCulture));
            return string.Join(",", parts);
        }

        static string Bytes(byte[] p)
        {
            var parts = new List<string>();
            foreach (byte b in p)
                parts.Add(b.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return string.Join(",", parts);
        }

        /// <summary>A peer asking for "mqtt" (as cloud.gd's _connect), open on the tests' server, and its connection there.</summary>
        UnityWebSocketPeer OpenPeer(out WsConn conn, Action<UnityWebSocketPeer> setUp = null)
        {
            server ??= new LocalWsServer();
            var ws = new UnityWebSocketPeer { SupportedProtocols = new[] { "mqtt" } };
            setUp?.Invoke(ws);
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            conn = server.Accept();
            PollUntil(ws, () => ws.GetReadyState() == WsState.Open);
            return ws;
        }

        [Test]
        public void ANewPeerHasGodotsDefaults()
        {
            var ws = new UnityWebSocketPeer();
            Assert.That(string.Join(",", ws.SupportedProtocols), Is.EqualTo(NetGolden.Transport("ws.default.supported_protocols")));
            Assert.That(ws.HeartbeatInterval, Is.EqualTo(double.Parse(NetGolden.Transport("ws.default.heartbeat_interval"),
                System.Globalization.CultureInfo.InvariantCulture)));
            Assert.That(ws.InboundBufferSize, Is.EqualTo(NetGolden.TransportInt("ws.default.inbound_buffer_size")));
            Assert.That(ws.OutboundBufferSize, Is.EqualTo(NetGolden.TransportInt("ws.default.outbound_buffer_size")));
            Assert.That(ws.MaxQueuedPackets, Is.EqualTo(NetGolden.TransportInt("ws.default.max_queued_packets")));
            Assert.That((int)ws.GetReadyState(), Is.EqualTo(NetGolden.TransportInt("ws.default.state")));
            Assert.That(ws.GetCloseCode(), Is.EqualTo(NetGolden.TransportInt("ws.default.close_code")));
            Assert.That(ws.GetCloseReason(), Is.EqualTo(NetGolden.Transport("ws.default.close_reason")));
            Assert.That(ws.GetSelectedProtocol(), Is.EqualTo(NetGolden.Transport("ws.default.selected_protocol")));
            Assert.That(ws.GetCurrentOutboundBufferedAmount(), Is.EqualTo(NetGolden.TransportInt("ws.default.buffered")));
            Assert.That(ws.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("ws.default.count")));
        }

        [Test]
        public void CallsOutOfTurnAnswerAsGodots()
        {
            var ws = new UnityWebSocketPeer();
            Assert.That(ws.Send(new byte[] { 1, 2 }), Is.EqualTo(NetGolden.TransportInt("ws.closed.send")));
            Assert.That(ws.GetPacket().Length, Is.EqualTo(NetGolden.TransportInt("ws.closed.get_packet.size")));
            ws.Close();
            Assert.That((int)ws.GetReadyState(), Is.EqualTo(NetGolden.TransportInt("ws.closed.close.state")));
            Assert.That(ws.GetCloseCode(), Is.EqualTo(NetGolden.TransportInt("ws.closed.close.code")));
            var urls = new Dictionary<string, string>
            {
                ["empty"] = "", ["http"] = "http://127.0.0.1:1/x", ["ftp"] = "ftp://127.0.0.1:1/x",
                ["port_zero"] = "ws://127.0.0.1:0/x", ["port_big"] = "ws://127.0.0.1:65536/x", ["port_word"] = "ws://127.0.0.1:ab/x",
                ["no_host"] = "ws:///x", ["ipv6_open"] = "ws://[::1/x",
            };
            foreach (KeyValuePair<string, string> u in urls)
            {
                Assert.That(new UnityWebSocketPeer().ConnectToUrl(u.Value), Is.EqualTo(NetGolden.TransportInt("ws.connect." + u.Key)), u.Key);
            }
            var w2 = new UnityWebSocketPeer();
            int closedPort = ClosedPort();
            Assert.That(w2.ConnectToUrl("127.0.0.1:" + closedPort), Is.EqualTo(NetGolden.TransportInt("ws.connect.no_scheme")),
                "no scheme is ws://");
            Assert.That((int)w2.GetReadyState(), Is.EqualTo(NetGolden.TransportInt("ws.connecting.state")));
            Assert.That(w2.Send(new byte[] { 1 }), Is.EqualTo(NetGolden.TransportInt("ws.connecting.send")));
            Assert.That(w2.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("ws.connecting.count")));
            Assert.That(w2.ConnectToUrl("ws://127.0.0.1:" + closedPort), Is.EqualTo(NetGolden.TransportInt("ws.connect.again")));
            w2.Close();
            Assert.That((int)w2.GetReadyState(), Is.EqualTo(NetGolden.TransportInt("ws.connecting.close.state")));
            Assert.That(w2.GetCloseCode(), Is.EqualTo(NetGolden.TransportInt("ws.connecting.close.code")));
        }

        /// <summary>A port on this machine where nothing listens (the system gave it, then it was let go).</summary>
        static int ClosedPort()
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
            return port;
        }

        [Test]
        public void ALinkOpensWithMqttAndCarriesBinaryMessagesBothWays()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn);
            Assert.That(conn.AskedProtocol, Is.EqualTo("mqtt"), "the handshake asks for cloud.gd's supported_protocols");
            Assert.That(ws.GetSelectedProtocol(), Is.EqualTo(NetGolden.Transport("ws.open.selected_protocol")));
            Assert.That(ws.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("ws.open.count")));
            Assert.That(ws.Send(new byte[] { 1, 2, 3 }), Is.EqualTo(NetGolden.TransportInt("ws.open.send")));
            WsFrame f = conn.NextDataOrClose();
            Assert.That(f, Is.Not.Null, "the server got the message");
            Assert.That(Bytes(f.Payload), Is.EqualTo(NetGolden.Transport("ws.open.server_got")));
            Assert.That(f.Op == 1, Is.EqualTo(NetGolden.TransportBool("ws.open.server_got_text")), "a binary frame (cloud.gd's _wire)");
            Assert.That(f.Masked, Is.True, "a client's frame is masked (RFC 6455)");
            conn.SendBinary(new byte[] { 4, 5 });
            conn.SendText("hi");
            PollUntil(ws, () => ws.GetAvailablePacketCount() >= 2);
            Assert.That(ws.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("ws.open.got_count")));
            Assert.That(Bytes(ws.GetPacket()), Is.EqualTo(NetGolden.Transport("ws.open.got")));
            Assert.That(Bytes(ws.GetPacket()), Is.EqualTo(NetGolden.Transport("ws.open.got_text")), "a text frame is read as its bytes");
            Assert.That(ws.GetPacket().Length, Is.EqualTo(NetGolden.TransportInt("ws.open.none.size")));
            ws.Close(-1);
        }

        /// <summary>cloud.gd closed_as_refused: "the WebSocket keeps nothing of what came with a close (STATE_CLOSED, no
        /// packet to read)": the relay's CONNACK 5 and its close come together and only the close is seen.</summary>
        [Test]
        public void TheOtherSidesCloseGoesStraightToClosedAndKeepsNothing()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn);
            conn.SendTogether(WsConn.Frame(2, new byte[] { 9 }), WsConn.CloseFrame(4000, "bye now"));
            List<WsState> seen = PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            seen.RemoveAll(s => s == WsState.Open);
            Assert.That(States(seen), Is.EqualTo(NetGolden.Transport("ws.remote_close.states")), "OPEN, then CLOSED: never CLOSING");
            Assert.That(ws.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("ws.remote_close.count")));
            Assert.That(ws.GetPacket().Length, Is.EqualTo(NetGolden.TransportInt("ws.remote_close.get_packet.size")));
            Assert.That(ws.GetCloseCode(), Is.EqualTo(NetGolden.TransportInt("ws.remote_close.code")));
            Assert.That(ws.GetCloseReason(), Is.EqualTo(NetGolden.Transport("ws.remote_close.reason")));
            Assert.That(ws.Send(new byte[] { 1 }), Is.EqualTo(NetGolden.TransportInt("ws.remote_close.send")));
            Assert.That(ws.GetSelectedProtocol(), Is.EqualTo(NetGolden.Transport("ws.remote_close.selected_protocol")));
            ws.Close();
            Assert.That((int)ws.GetReadyState(), Is.EqualTo(NetGolden.TransportInt("ws.remote_close.close_again.state")));
            WsFrame echo = conn.NextDataOrClose();
            Assert.That(echo?.Op, Is.EqualTo(8), "the close is answered");
            Assert.That(echo.CloseCode, Is.EqualTo(4000));
        }

        /// <summary>cloud.gd stop_lobby: the DISCONNECT, then close(): what was sent goes first, the close last; CLOSING
        /// until the other side answers, then CLOSED with its code.</summary>
        [Test]
        public void ALocalCloseSaysWhatWasSentFirstThenWaitsForTheAnswer()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn);
            Assert.That(ws.Send(new byte[] { 0xE0, 0 }), Is.EqualTo(0));
            Assert.That(ws.Send(new byte[] { 7 }), Is.EqualTo(0));
            ws.Close();
            Assert.That((int)ws.GetReadyState(), Is.EqualTo(NetGolden.TransportInt("ws.local_close.state")));
            Assert.That(ws.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("ws.local_close.count")));
            Assert.That(ws.Send(new byte[] { 1 }), Is.EqualTo(NetGolden.TransportInt("ws.local_close.send")));
            ws.Close();
            Assert.That((int)ws.GetReadyState(), Is.EqualTo(NetGolden.TransportInt("ws.local_close.close_again.state")));
            var got = new List<string>();
            for (WsFrame f = conn.NextDataOrClose(); f != null; f = f.Op == 8 ? null : conn.NextDataOrClose())
                got.Add(f.Op == 8 ? "close " + f.CloseCode : Bytes(f.Payload));
            Assert.That(string.Join("|", got), Is.EqualTo("224,0|7|close " + NetGolden.Transport("ws.local_close.server_code")),
                "in order, the close last (the relay reads the DISCONNECT before the close)");
            List<WsState> seen = PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            seen.RemoveAll(s => s == WsState.Closing);
            Assert.That(States(seen), Is.EqualTo(NetGolden.Transport("ws.local_close.states")));
            Assert.That(ws.GetCloseCode(), Is.EqualTo(NetGolden.TransportInt("ws.local_close.code")), "the answer's code");
            Assert.That(ws.GetCloseReason(), Is.EqualTo(NetGolden.Transport("ws.local_close.reason")));
        }

        [Test]
        public void TheOutboundBufferAndCloseNowAnswerAsGodots()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn _, w => w.OutboundBufferSize = 16);
            var sixteen = new byte[16];
            var seventeen = new byte[17];
            Assert.That(ws.Send(sixteen), Is.EqualTo(NetGolden.TransportInt("ws.big_send.fits")));
            ws.Poll();
            Assert.That(ws.Send(seventeen), Is.EqualTo(NetGolden.TransportInt("ws.big_send.over")), "ERR_OUT_OF_MEMORY");
            ws.Close(-1);
            Assert.That((int)ws.GetReadyState(), Is.EqualTo(NetGolden.TransportInt("ws.close_now.state")));
            Assert.That(ws.GetCloseCode(), Is.EqualTo(NetGolden.TransportInt("ws.close_now.code")));
        }

        [Test]
        public void AMessageLongerThanTheInboundBufferClosesWith1009()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn, w => w.InboundBufferSize = 1024);
            conn.SendTogether(WsConn.Frame(2, new byte[2000]), WsConn.Frame(2, new byte[10]));
            List<WsState> seen = PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            seen.RemoveAll(s => s == WsState.Open);
            Assert.That(States(seen), Is.EqualTo(NetGolden.Transport("ws.big_message.states")));
            Assert.That(ws.GetAvailablePacketCount(), Is.EqualTo(NetGolden.TransportInt("ws.big_message.count")));
            Assert.That(ws.GetCloseCode(), Is.EqualTo(NetGolden.TransportInt("ws.big_message.code")));
            WsFrame close = conn.NextDataOrClose();
            Assert.That(close?.Op, Is.EqualTo(8), "the server is told");
            Assert.That(close.CloseCode, Is.EqualTo(1009));
        }

        [Test]
        public void ALinkCutWithoutACloseFrameIsClosedWithMinusOne()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn);
            conn.Drop();
            List<WsState> seen = PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            Assert.That(seen, Has.No.Member(WsState.Closing));
            Assert.That(ws.GetCloseCode(), Is.EqualTo(-1), "no close frame: Godot's -1 (cloud.gd: the network went away)");
            Assert.That(ws.GetCloseReason(), Is.EqualTo(""));
        }

        [Test]
        public void NoServerThereIsClosedWithMinusOne()
        {
            var ws = new UnityWebSocketPeer { SupportedProtocols = new[] { "mqtt" } };
            Assert.That(ws.ConnectToUrl("ws://127.0.0.1:" + ClosedPort() + "/mqtt"), Is.EqualTo(0), "OK: the try begins");
            PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            Assert.That(ws.GetCloseCode(), Is.EqualTo(-1));
        }

        /// <summary>Godot's handshake: "Requested sub-protocol(s) but received none." fails the link.</summary>
        [Test]
        public void ARequestedSubprotocolTheServerDoesNotPickFailsTheLink()
        {
            server = new LocalWsServer(protocol: null);
            var ws = new UnityWebSocketPeer { SupportedProtocols = new[] { "mqtt" } };
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            List<WsState> seen = PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            Assert.That(seen, Has.No.Member(WsState.Open));
            Assert.That(ws.GetCloseCode(), Is.EqualTo(-1));
        }

        /// <summary>HEARTBEAT_S: the link's own PINGs, without a message of the game's, as Godot's heartbeat_interval.</summary>
        [Test]
        public void TheHeartbeatSendsKeepAliveFramesOnlyWhenAsked()
        {
            UnityWebSocketPeer quiet = OpenPeer(out WsConn quietConn);
            UnityWebSocketPeer beating = OpenPeer(out WsConn conn, w => w.HeartbeatInterval = 0.5);
            WsFrame f = conn.NextFrame(4000);
            Assert.That(f, Is.Not.Null, "a keep-alive frame within 4 s at 0.5 s");
            Assert.That(f.Op, Is.EqualTo(9), "a PING, as Godot's heartbeat sends: " + f);
            Assert.That(quietConn.NextFrame(1000), Is.Null, "heartbeat_interval 0 (Godot's default): no frame of its own");
            quiet.Close(-1);
            beating.Close(-1);
        }

        /// <summary>
        /// THE KNOWN DIFFERENCE (UnityWebSocketPeer.cs's header): Godot closes a link whose PING got no PONG by the next
        /// one (cloud.gd HEARTBEAT_S); Unity's ClientWebSocket keeps sending PINGs and waits for none, and shows no PONG
        /// to this class. Held here so that the day it changes is seen (and the header with it).
        /// </summary>
        [Test]
        public void APongThatNeverComesDoesNotCloseTheLinkHereAsItWouldInGodot()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn, w => w.HeartbeatInterval = 0.25);
            conn.AnswerPing = false;
            DateTime end = DateTime.UtcNow.AddSeconds(2.5);
            while (DateTime.UtcNow < end)
            {
                ws.Poll();
                Thread.Sleep(10);
            }
            int pings = 0;
            for (WsFrame f = conn.NextFrame(0); f != null; f = conn.NextFrame(0))
            {
                if (f.Op == 9)
                    pings++;
            }
            Assert.That(pings, Is.GreaterThanOrEqualTo(5), "PINGs every 0.25 s, none answered");
            Assert.That(ws.GetReadyState(), Is.EqualTo(WsState.Open), "Godot's would be CLOSED after the second");
            ws.Close(-1);
        }

        /// <summary>Unread messages stop the reading at max_queued_packets (Godot's buffer); none is lost or reordered.</summary>
        [Test]
        public void UnreadMessagesHoldTheRestBackInOrder()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn, w => w.MaxQueuedPackets = 3);
            for (int i = 0; i < 10; i++)
                conn.SendBinary(new[] { (byte)i });
            Thread.Sleep(200);
            for (int i = 0; i < 20; i++)
            {
                ws.Poll();
                Thread.Sleep(5);
            }
            Assert.That(ws.GetAvailablePacketCount(), Is.EqualTo(3), "three held, the rest waits");
            var got = new List<string>();
            PollUntil(ws, () =>
            {
                while (ws.GetAvailablePacketCount() > 0)
                    got.Add(Bytes(ws.GetPacket()));
                return got.Count == 10;
            });
            Assert.That(string.Join(" ", got), Is.EqualTo("0 1 2 3 4 5 6 7 8 9"));
            ws.Close(-1);
        }
    }
}
