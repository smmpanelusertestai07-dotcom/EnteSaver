// Relay lane, STEP 2e: UnityWebSocketPeer (Scripts/Net/Transport) held to Godot 4.7.2's own WebSocketPeer:
// Goldens/Relay/transport.txt (make_transport.gd, its ws.* cases), call by call, against LocalWsServer on 127.0.0.1 where
// make_transport.gd has Godot's own server. Real sockets, this machine only: each test is over in seconds. The states a
// link goes through are what Poll() shows on this (the main) thread, as cloud.gd's _process sees Godot's.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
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
            Assert.That(ws.HandshakeHeaders, Is.Empty, "WSLPeer's handshake_headers: none");
            Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(0));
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

        // ------------------------------------------------------------------ the request's own lines, and its refusal

        static readonly string[] Lines = { "X-One: 0123456789abcdef", "X-Two: 1796400000123", "X-Three: aZ+/9==" };

        /// <summary>A request's lines by their names, those every WebSocket request has left out.</summary>
        static List<string> OwnLines(string head)
        {
            var own = new List<string>();
            foreach (string line in head.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string name = line.Split(':')[0].ToLowerInvariant();
                if (!line.StartsWith("GET ", StringComparison.Ordinal) && name != "host" && name != "connection" && name != "upgrade"
                    && !name.StartsWith("sec-websocket-", StringComparison.Ordinal))
                    own.Add(line);
            }
            return own;
        }

        /// <summary>A try at a server that answers with `refusal`: the peer once it is closed.</summary>
        UnityWebSocketPeer Refused(string refusal, string[] lines)
        {
            server ??= new LocalWsServer();
            server.Refusal = refusal;
            var ws = new UnityWebSocketPeer { SupportedProtocols = new[] { "mqtt" }, HandshakeHeaders = lines };
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            List<WsState> seen = PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            Assert.That(seen, Has.No.Member(WsState.Open), "never open");
            Assert.That(ws.GetCloseCode(), Is.EqualTo(-1), "Godot's close code of a link that did not open");
            Assert.That(ws.GetCloseReason(), Is.EqualTo(""));
            return ws;
        }

        /// <summary>Godot's handshake_headers: lines "Name: value" of the request that opens the link, as they are given.</summary>
        [Test]
        public void TheRequestForALinkBringsTheLinesItIsGiven()
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn, w => w.HandshakeHeaders = Lines);
            Assert.That(OwnLines(conn.Head), Is.EqualTo(Lines));
            Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(0), "it opened: nothing refused it");
            Assert.That(server.Requests.Count, Is.EqualTo(1));
            ws.Close(-1);
            OpenPeer(out WsConn bare).Close(-1);
            Assert.That(OwnLines(bare.Head), Is.Empty, "none given: Godot's request");
        }

        /// <summary>The status a request with lines of its own was refused with, from the one answer to its one request.</summary>
        [TestCase("403 Forbidden", 403)]
        [TestCase("401 Unauthorized", 401)]
        [TestCase("503 Service Unavailable", 503)]
        [TestCase("404 Not Found", 404)]
        public void ARefusedRequestSaysItsStatus(string refusal, int status)
        {
            UnityWebSocketPeer ws = Refused(refusal, Lines);
            Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(status));
            string[] asked = server.Requests.ToArray();
            Assert.That(asked.Length, Is.EqualTo(1), "asked once");
            foreach (string head in asked)
            {
                Assert.That(head, Does.StartWith("GET /mqtt HTTP/1.1\r\nHost: 127.0.0.1:" + server.Port + "\r\n"));
                Assert.That(OwnLines(head), Is.EqualTo(Lines));
                foreach (string line in new[] { "Connection: Upgrade", "Upgrade: websocket", "Sec-WebSocket-Version: 13", "Sec-WebSocket-Protocol: mqtt" })
                    Assert.That(head, Does.Contain("\r\n" + line + "\r\n"));
                Assert.That(head, Does.Match("\r\nSec-WebSocket-Key: [A-Za-z0-9+/]{22}==\r\n"));
            }

            // the same peer's next try, let in: nothing of the refusal stays
            server.Refusal = null;
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetReadyState() == WsState.Open);
            ws.Close(-1);
        }

        /// <summary>An answer that names another address is no link, and nobody is asked there: the lines go to the address the link
        /// was opened for and to no other.</summary>
        [TestCase("301 Moved Permanently", 301)]
        [TestCase("302 Found", 302)]
        [TestCase("307 Temporary Redirect", 307)]
        public void AnotherAddressInTheAnswerIsNotAsked(string refusal, int status)
        {
            using (var other = new LocalWsServer())
            {
                foreach (string scheme in new[] { "ws://", "http://" })
                {
                    UnityWebSocketPeer ws = Refused(refusal + "\r\nLocation: " + other.Url().Replace("ws://", scheme), Lines);
                    Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(status));
                }
                Assert.That(server.Requests.Count, Is.EqualTo(2), "two tries, each asked once");
                Assert.That(other.Requests, Is.Empty);
            }
        }

        /// <summary>A link that brings no lines (the match server's): who refused it does not matter there.</summary>
        [Test]
        public void ARefusedRequestWithoutLinesIsNotAskedAgain()
        {
            Assert.That(Refused("403 Forbidden", new string[0]).GetHandshakeStatus(), Is.EqualTo(0));
            Assert.That(server.Requests.Count, Is.EqualTo(1));
        }

        /// <summary>No answer at all is no refusal: the line is closed without a word, nobody listens, or the certificate's side
        /// of a wss:// address does not speak TLS (and then no line of the request was ever written).</summary>
        [Test]
        public void NoAnswerIsNoStatus()
        {
            Assert.That(Refused("", Lines).GetHandshakeStatus(), Is.EqualTo(0), "closed without a word");
            Assert.That(server.Requests.Count, Is.EqualTo(1), "and not asked again");
            var ws = new UnityWebSocketPeer { SupportedProtocols = new[] { "mqtt" }, HandshakeHeaders = Lines };
            Assert.That(ws.ConnectToUrl("ws://127.0.0.1:" + ClosedPort() + "/mqtt"), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(0), "nobody there");

            var got = new List<byte>();
            var plain = new TcpListener(IPAddress.Loopback, 0);
            plain.Start();
            var reader = new Thread(() =>
            {
                try
                {
                    using (TcpClient c = plain.AcceptTcpClient())
                    {
                        var b = new byte[4096];
                        int n = c.GetStream().Read(b, 0, b.Length);
                        for (int i = 0; i < n; i++)
                            got.Add(b[i]);
                        byte[] no = Encoding.ASCII.GetBytes("HTTP/1.1 403 Forbidden\r\n\r\n");
                        c.GetStream().Write(no, 0, no.Length);
                    }
                }
                catch (Exception)
                {
                }
            }) { IsBackground = true };
            reader.Start();
            Assert.That(ws.ConnectToUrl("wss://127.0.0.1:" + ((IPEndPoint)plain.LocalEndpoint).Port + "/mqtt"), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            plain.Stop();
            reader.Join(5000);
            Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(0), "no TLS there: what it says is not listened to");
            Assert.That(got.Count, Is.GreaterThan(5));
            Assert.That(got[0], Is.EqualTo(0x16), "TLS's own first bytes");
            Assert.That(Encoding.ASCII.GetString(got.ToArray()), Does.Not.Contain("X-One").And.Not.Contain("GET "));
        }

        /// <summary>A peer that is let go while its request is answered: nothing is left running, and its next link is its own.</summary>
        [Test]
        public void AClosedPeerWaitsForNoAnswer()
        {
            server = new LocalWsServer { Refusal = "403 Forbidden" };
            var ws = new UnityWebSocketPeer { SupportedProtocols = new[] { "mqtt" }, HandshakeHeaders = Lines };
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            DateTime end = DateTime.UtcNow.AddSeconds(5);
            while (server.Requests.IsEmpty && DateTime.UtcNow < end)
                Thread.Sleep(1);
            ws.Close();
            Assert.That(ws.GetReadyState(), Is.EqualTo(WsState.Closed));
            Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(0));
            server.Refusal = null;
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetReadyState() == WsState.Open);
            Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(0));
            ws.Close(-1);
        }

        // ------------------------------------------------------------------ a link opened by hand, as ClientWebSocket opens it

        /// <summary>A peer on a phone where a link cannot be opened by hand: ClientWebSocket opens its links, as it did before.</summary>
        static UnityWebSocketPeer OldWay() => new UnityWebSocketPeer(at => throw new PlatformNotSupportedException());

        /// <summary>The two ways ask for a link with the same bytes, but for the key each makes.</summary>
        [Test]
        public void TheRequestIsTheOneClientWebSocketWrites()
        {
            foreach (string[] lines in new[] { new string[0], Lines })
            {
                foreach (string[] protocols in new[] { new string[0], new[] { "mqtt" }, new[] { "one", "mqtt" } })
                {
                    server = new LocalWsServer();
                    foreach (UnityWebSocketPeer ws in new[] { new UnityWebSocketPeer(), OldWay() })
                    {
                        ws.SupportedProtocols = protocols;
                        ws.HandshakeHeaders = lines;
                        Assert.That(ws.ConnectToUrl(server.Url("/v1/match/Room_1-2?a=b%20c")), Is.EqualTo(0));
                        server.Accept();
                        ws.Close(-1);
                    }
                    string[] asked = Array.ConvertAll(server.Requests.ToArray(), head => Regex.Replace(head, "Sec-WebSocket-Key: [A-Za-z0-9+/]{22}==\r\n", "KEY\r\n"));
                    Assert.That(asked.Length, Is.EqualTo(2));
                    Assert.That(asked[0], Does.Contain("\r\nKEY\r\n"));
                    Assert.That(asked[0], Is.EqualTo(asked[1]));
                    server.Dispose();
                }
            }
        }

        /// <summary>Where a step by hand is missing, the link opens the old way in the same try, and carries what it carried.</summary>
        [Test]
        public void WhereAStepByHandIsMissingTheLinkOpensTheOldWay()
        {
            server = new LocalWsServer();
            UnityWebSocketPeer ws = OldWay();
            ws.SupportedProtocols = new[] { "mqtt" };
            ws.HandshakeHeaders = Lines;
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            WsConn conn = server.Accept();
            List<WsState> seen = PollUntil(ws, () => ws.GetReadyState() == WsState.Open);
            Assert.That(seen, Has.No.Member(WsState.Closed));
            Assert.That(ws.GetSelectedProtocol(), Is.EqualTo("mqtt"));
            Assert.That(OwnLines(conn.Head), Is.EqualTo(Lines));
            Assert.That(ws.Send(new byte[] { 1, 2, 3 }), Is.EqualTo(0));
            Assert.That(Bytes(conn.NextDataOrClose().Payload), Is.EqualTo("1,2,3"));
            conn.SendBinary(new byte[] { 4, 5 });
            PollUntil(ws, () => ws.GetAvailablePacketCount() == 1);
            Assert.That(Bytes(ws.GetPacket()), Is.EqualTo("4,5"));
            ws.Close();
            PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            Assert.That(ws.GetCloseCode(), Is.EqualTo(1000));
            Assert.That(server.Requests.Count, Is.EqualTo(1));

            // a refusal there: the link failed, and nobody says why (ClientWebSocket does not)
            server.Refusal = "403 Forbidden";
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            Assert.That(ws.GetCloseCode() + " " + ws.GetHandshakeStatus(), Is.EqualTo("-1 0"));
        }

        /// <summary>A network that fails is no step that is missing: the link failed, and is not tried a second time.</summary>
        [Test]
        public void ANetworkThatFailsIsNotTriedTheOldWay()
        {
            server = new LocalWsServer();
            var made = new List<IPAddress>();
            var ws = new UnityWebSocketPeer(at =>
            {
                made.Add(at);
                throw new SocketException((int)SocketError.NetworkUnreachable);
            });
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
            Assert.That(ws.GetCloseCode(), Is.EqualTo(-1));
            Assert.That(made, Is.EqualTo(new[] { IPAddress.Loopback }));
            Thread.Sleep(100);
            Assert.That(server.Requests, Is.Empty);
        }

        /// <summary>Each of a host's addresses is tried until one takes the connection.</summary>
        [Test]
        public void TheNextAddressIsTriedWhereOneFails()
        {
            server = new LocalWsServer();
            var made = new List<IPAddress>();
            var ws = new UnityWebSocketPeer(at =>
            {
                made.Add(at);
                if (at.AddressFamily == AddressFamily.InterNetworkV6)
                    throw new SocketException((int)SocketError.AddressFamilyNotSupported);     // (a phone without IPv6)
                return new Socket(at.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            });
            Assert.That(ws.ConnectToUrl("ws://localhost:" + server.Port + "/mqtt"), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetReadyState() == WsState.Open);
            Assert.That(made[made.Count - 1], Is.EqualTo(IPAddress.Loopback), string.Join(" ", made));
            ws.Close(-1);
        }

        const string Usual = "HTTP/1.1 101 Switching Protocols|Connection: Upgrade|Upgrade: websocket|Sec-WebSocket-Accept: {0}";

        /// <summary>Opens a link that is answered with `answer` ("|": a line's end; "{0}": the key's answer): the peer's last state. (The
        /// answer is read byte by byte: thousands of them take some seconds on a busy machine.)</summary>
        WsState AnsweredWith(UnityWebSocketPeer ws, string answer)
        {
            server ??= new LocalWsServer();
            server.Answer = accept => Encoding.ASCII.GetBytes(answer.Replace("{0}", accept).Replace("|", "\r\n") + "\r\n\r\n");
            ws.SupportedProtocols = new[] { "mqtt", "two" };
            ws.HandshakeHeaders = Lines;
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetReadyState() == WsState.Closed || ws.GetReadyState() == WsState.Open, 30000);
            return ws.GetReadyState();
        }

        /// <summary>What is a link and what is none: both ways say the same of every answer.</summary>
        [TestCase(Usual + "|Sec-WebSocket-Protocol: mqtt", WsState.Open)]
        [TestCase(Usual + "|Sec-WebSocket-Protocol: two|Server: x|Date: today", WsState.Open)]
        [TestCase("HTTP/1.1 101|connection: upgrade|UPGRADE:WebSocket|sec-websocket-accept:   {0}  |sec-websocket-protocol: mqtt", WsState.Open)]
        [TestCase(Usual, WsState.Closed)]                                                      // (no subprotocol picked: Godot's rule)
        [TestCase(Usual + "|Sec-WebSocket-Protocol: other", WsState.Closed)]
        [TestCase(Usual + "|Sec-WebSocket-Protocol: mqtt|Sec-WebSocket-Protocol: mqtt", WsState.Closed)]
        [TestCase(Usual + "|Sec-WebSocket-Protocol: mqtt|a line of nothing", WsState.Closed)]
        [TestCase(Usual + "|Sec-WebSocket-Protocol: mqtt|Upgrade: websocket", WsState.Closed)]
        [TestCase("HTTP/1.1 101 x|Upgrade: websocket|Sec-WebSocket-Accept: {0}|Sec-WebSocket-Protocol: mqtt", WsState.Closed)]
        [TestCase("HTTP/1.1 101 x|Connection: Upgrade|Sec-WebSocket-Accept: {0}|Sec-WebSocket-Protocol: mqtt", WsState.Closed)]
        [TestCase("HTTP/1.1 101 x|Connection: Upgrade|Upgrade: websocket|Sec-WebSocket-Protocol: mqtt", WsState.Closed)]
        [TestCase("HTTP/1.1 101 x|Connection: close|Upgrade: websocket|Sec-WebSocket-Accept: {0}|Sec-WebSocket-Protocol: mqtt", WsState.Closed)]
        [TestCase("HTTP/1.1 101 x|Connection: Upgrade|Upgrade: h2c|Sec-WebSocket-Accept: {0}|Sec-WebSocket-Protocol: mqtt", WsState.Closed)]
        [TestCase("HTTP/1.1 101 x|Connection: Upgrade|Upgrade: websocket|Sec-WebSocket-Accept: AAAAAAAAAAAAAAAAAAAAAAAAAAA=|Sec-WebSocket-Protocol: mqtt",
            WsState.Closed)]
        [TestCase("HTTP/1.0 101 x|Connection: Upgrade|Upgrade: websocket|Sec-WebSocket-Accept: {0}|Sec-WebSocket-Protocol: mqtt", WsState.Closed)]
        [TestCase("HTTP/1.1 1010 x|Connection: Upgrade|Upgrade: websocket|Sec-WebSocket-Accept: {0}|Sec-WebSocket-Protocol: mqtt", WsState.Closed)]
        [TestCase("hello", WsState.Closed)]
        public void AnAnswerIsALinkForBothWaysOrForNone(string answer, WsState state)
        {
            foreach (UnityWebSocketPeer ws in new[] { new UnityWebSocketPeer(), OldWay() })
            {
                Assert.That(AnsweredWith(ws, answer), Is.EqualTo(state));
                Assert.That(ws.GetHandshakeStatus(), Is.EqualTo(0), "no status that refused it");
                if (state == WsState.Closed)
                    Assert.That(ws.GetCloseCode(), Is.EqualTo(-1));
                ws.Close(-1);
            }
            Assert.That(server.Requests.Count, Is.EqualTo(2), "one request a try");
        }

        /// <summary>An answer that goes on and on is none.</summary>
        [Test]
        public void AnAnswerWithoutAnEndIsNoLink()
        {
            string link = Usual + "|Sec-WebSocket-Protocol: mqtt|X: ";
            Assert.That(AnsweredWith(new UnityWebSocketPeer(), link + new string('x', 8000)), Is.EqualTo(WsState.Open));
            Assert.That(AnsweredWith(new UnityWebSocketPeer(), link + new string('x', UnityWebSocketPeer.MOST_ANSWER)), Is.EqualTo(WsState.Closed));
        }

        /// <summary>A server's first message may come in one piece with its answer: it is the link's, and not lost.</summary>
        [Test]
        public void AMessageThatComesWithTheAnswerIsRead()
        {
            server = new LocalWsServer();
            server.Answer = accept =>
            {
                var all = new List<byte>(Encoding.ASCII.GetBytes((Usual + "|Sec-WebSocket-Protocol: mqtt||").Replace("{0}", accept).Replace("|", "\r\n")));
                all.AddRange(WsConn.Frame(2, new byte[] { 7, 8, 9 }));
                all.AddRange(WsConn.Frame(2, new byte[] { 10 }));
                return all.ToArray();
            };
            var ws = new UnityWebSocketPeer { SupportedProtocols = new[] { "mqtt" } };
            Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
            PollUntil(ws, () => ws.GetAvailablePacketCount() == 2);
            Assert.That(Bytes(ws.GetPacket()) + " " + Bytes(ws.GetPacket()), Is.EqualTo("7,8,9 10"));
            ws.Close(-1);
        }

        /// <summary>A line that would not stay a line of the request is never sent: no link, and nobody was asked.</summary>
        [TestCase("X-One: a\r\nX-Two: b")]
        [TestCase("X-One: a\nb")]
        [TestCase("X-One: caf\u00e9")]
        [TestCase("no colon")]
        public void ALineThatCannotBeSentOpensNoLink(string line)
        {
            server = new LocalWsServer();
            foreach (UnityWebSocketPeer ws in new[] { new UnityWebSocketPeer(), OldWay() })
            {
                ws.HandshakeHeaders = new[] { line };
                Assert.That(ws.ConnectToUrl(server.Url()), Is.EqualTo(0));
                PollUntil(ws, () => ws.GetReadyState() == WsState.Closed);
                Assert.That(ws.GetCloseCode(), Is.EqualTo(-1));
            }
            Thread.Sleep(50);
            Assert.That(server.Requests, Is.Empty);
        }

        /// <summary>A server that takes the connection and says nothing: the peer that is let go ends it at once.</summary>
        [Test]
        public void APeerLetGoWhileItOpensEndsItsConnection()
        {
            var silent = new TcpListener(IPAddress.Loopback, 0);
            silent.Start();
            try
            {
                foreach (string scheme in new[] { "ws://", "wss://" })
                {
                    var ws = new UnityWebSocketPeer();
                    Assert.That(ws.ConnectToUrl(scheme + "127.0.0.1:" + ((IPEndPoint)silent.LocalEndpoint).Port + "/x"), Is.EqualTo(0));
                    using (TcpClient there = silent.AcceptTcpClient())
                    {
                        there.ReceiveTimeout = 5000;
                        var b = new byte[4096];
                        Assert.That(there.GetStream().Read(b, 0, b.Length), Is.GreaterThan(0), "asked (or TLS's first words)");
                        ws.Close(-1);
                        int more;
                        try
                        {
                            do
                                more = there.GetStream().Read(b, 0, b.Length);
                            while (more > 0);
                        }
                        catch (System.IO.IOException e) when (!(e.InnerException is SocketException s && s.SocketErrorCode == SocketError.TimedOut))
                        {
                            more = 0;                   // (reset: ended too)
                        }
                        Assert.That(more, Is.EqualTo(0), scheme + ": the connection ended");
                    }
                }
            }
            finally
            {
                silent.Stop();
            }
        }

        /// <summary>A wss:// server has to show a certificate that the system trusts, for the very host the link was asked for (the name
        /// TLS is given). Nobody vouches for this one's: the link fails, the server reads not a byte of the request, and it is not asked
        /// a second time. (A client that takes any certificate is heard there: the server does speak TLS.)</summary>
        [TestCase("localhost")]
        [TestCase("other.example")]
        public void AServerWhoseCertificateIsNotTrustedIsNotSpokenTo(string certificate)
        {
            using (var there = new LocalTlsServer(certificate))
            {
                var ws = new UnityWebSocketPeer { SupportedProtocols = new[] { "mqtt" }, HandshakeHeaders = Lines };
                Assert.That(ws.ConnectToUrl("wss://localhost:" + there.Port + "/mqtt"), Is.EqualTo(0));
                List<WsState> seen = PollUntil(ws, () => ws.GetReadyState() == WsState.Closed, 20000);
                Assert.That(seen, Has.No.Member(WsState.Open));
                Assert.That(ws.GetCloseCode() + " " + ws.GetHandshakeStatus(), Is.EqualTo("-1 0"), "a link that failed");
                there.WaitForEnds(1);
                Thread.Sleep(100);
                Assert.That("host " + string.Join(",", there.Names) + ", heard [" + string.Join("|", there.Heard) + "]", Is.EqualTo("host localhost, heard []"));
                using (var anyone = new TcpClient())
                {
                    anyone.Connect(IPAddress.Loopback, there.Port);
                    using (var tls = new SslStream(anyone.GetStream(), false, (from, shown, chain, errors) => true))
                    {
                        tls.AuthenticateAsClient("localhost");
                        tls.Write(Encoding.ASCII.GetBytes("hello"));
                    }
                }
                there.WaitForEnds(2);
                Assert.That(string.Join("|", there.Heard), Is.EqualTo("hello"));
            }
        }

        // ------------------------------------------------------------------ small messages

        /// <summary>What the system itself says of a TCP connection of this process (the kernel's word, whoever made the socket).</summary>
        static class OwnSocket
        {
            const int AF_INET = 2, IPPROTO_TCP = 6, TCP_NODELAY = 1, MOST = 65536;

            [DllImport("libc")]
            static extern int getsockname(int fd, byte[] address, ref int size);

            [DllImport("libc")]
            static extern int getpeername(int fd, byte[] address, ref int size);

            [DllImport("libc")]
            static extern int getsockopt(int fd, int level, int name, ref int value, ref int size);

            static bool IsPort(byte[] address, int port) => address[0] == AF_INET && ((address[2] << 8) | address[3]) == port;

            /// <summary>Whether the connection from `port` to `server` sends small packets at once.</summary>
            internal static bool SendsAtOnce(int port, int server)
            {
                var address = new byte[128];
                for (int fd = 0; fd < MOST; fd++)
                {
                    int size = address.Length;
                    if (getsockname(fd, address, ref size) != 0 || !IsPort(address, port))
                        continue;
                    size = address.Length;
                    if (getpeername(fd, address, ref size) != 0 || !IsPort(address, server))
                        continue;
                    int value = 0, four = 4;
                    Assert.That(getsockopt(fd, IPPROTO_TCP, TCP_NODELAY, ref value, ref four), Is.EqualTo(0));
                    return value != 0;
                }
                throw new AssertionException("this process has no connection from " + port + " to " + server);
            }
        }

        /// <summary>A small message leaves at once, as Godot's (its WebSocketPeer sets TCP_NODELAY as it connects). TCP's own default
        /// holds one back until the message before it is acknowledged: over a phone network up to a round trip more for each INPUT
        /// of a match, 30 a second, and for the voice.</summary>
        [TestCase("mqtt")]                          // (the relay's link)
        [TestCase("")]                              // (the match server's: no subprotocol)
        public void ASmallMessageLeavesAtOnce(string protocol)
        {
            UnityWebSocketPeer ws = OpenPeer(out WsConn conn, w => w.SupportedProtocols = protocol.Length > 0 ? new[] { protocol } : new string[0]);
            Assert.That(OwnSocket.SendsAtOnce(conn.ClientPort, server.Port), Is.True, "TCP_NODELAY on this side of the link");
            ws.Close(-1);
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
