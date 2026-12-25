// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchSocketTests.cs. MatchSocket call by call over the
// tests' loopback (MatchLoopback.cs: Godot's WebSocketPeer as the relay lane's golden holds it), against
// design/MATCH_SERVER.txt PROTOCOL V1 (GENERAL, CLIENT -> ROOM, KICK), RECONNECT, TICKETS, LIMITS and ANTI-CHEAT b and
// room.js _message, _kick, _timeouts and _close at lane/matchsrv 5678864: only the url wa-api makes (wss://, ws:// to
// 127.0.0.1 in tests only); no subprotocol, no WebSocket pings; HELLO first and once, when the socket opens, byte for
// byte the vectors' (Goldens/Match/protocol_v1.json), and every other message of the phone's too; nothing before the
// open or after the room's KICK; an INPUT that is not an INPUT's layout never sent; the room's messages read in order,
// its PING answered at once, what does not decode dropped and counted; the KICK read, or its close code 4000 + reason
// when the KICK came with the close (every reason of the vectors), and how else a socket ends (1000, 1012, a cut, a
// refusal, the time limits); the phone's pace inside the room's bucket; the ticket kept nowhere once HELLO went; a
// reconnect a new socket; and nothing allocated per frame or message. MatchSocketLoopbackTests plays it against a room.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    [Category("Golden")]
    public class MatchSocketTests
    {
        /// A url wa-api could give (src/match.js wsUrl); ".invalid" never resolves, and the loopback makes no connection.
        const string Url = "wss://match.invalid/v1/match/r-1";

        static byte[] sink;

        static string Ticket => (string)MatchVectors.Message("hello").Fields["ticket"];

        static byte[] V(string name) => MatchVectors.Message(name).Bytes;

        static string Hex(byte[] b) => MatchVectors.HexOf(b, b.Length);

        static string I(long v) => v.ToString(CultureInfo.InvariantCulture);

        static MatchSocket Connecting(out LoopbackNet net, out LoopbackLink link, double at = 0)
        {
            net = new LoopbackNet();
            var s = new MatchSocket(net);
            Assert.That(s.Connect(Url, Ticket, at), Is.EqualTo(MatchConnect.Ok));
            link = net.Last;
            return s;
        }

        /// A socket open (HELLO sent) at `at`, nothing read yet.
        static MatchSocket Opened(out LoopbackNet net, out LoopbackLink link, double at = 0)
        {
            MatchSocket s = Connecting(out net, out link, at);
            link.Accept();
            s.Poll(at);
            Assert.That(s.State, Is.EqualTo(MatchSocketState.Open), "open");
            return s;
        }

        /// Open and welcomed (the room's first word) at `at`.
        static MatchSocket Welcomed(out LoopbackNet net, out LoopbackLink link, double at = 0)
        {
            MatchSocket s = Opened(out net, out link, at);
            link.Send(V("welcome"));
            s.Poll(at);
            Assert.That(s.Read(), Is.True);
            Assert.That(s.Message.Type, Is.EqualTo(RoomMsg.Welcome));
            Assert.That(s.Read(), Is.False);
            return s;
        }

        static byte[] Kick(MatchKick reason) => new byte[] { RoomMsg.Kick, (byte)reason };

        // ------------------------------------------------------------------------------------- the url and the ticket

        [Test]
        public void OnlyTheUrlWaApiMakesIsAMatchUrl()
        {
            string id64 = new string('a', 64);
            string[] ok =
            {
                Url,
                "wss://wa-match.example.test/v1/match/AZaz09_-",          // (.test, .invalid: reserved names, no host of ours)
                "WSS://Match.Invalid:443/v1/match/x",                       // (the scheme's case: Godot's parse_url lowers it)
                "wss://10.0.0.1:8443/v1/match/" + id64,
                "wss://match.invalid:1/v1/match/r",
                "wss://match.invalid:65535/v1/match/r",
            };
            string[] refused =
            {
                null, "", "wss://", "wss:///v1/match/r", "wss://match.invalid", "wss://match.invalid/",
                "https://match.invalid/v1/match/r", "http://match.invalid/v1/match/r", "ftp://match.invalid/v1/match/r",
                "match.invalid/v1/match/r", "//match.invalid/v1/match/r",
                "ws://match.invalid/v1/match/r",                            // no TLS: never to a server
                "ws://127.0.0.1:47861/v1/match/r",                          // not even the local host, unless the tests allow it
                "wss://match.invalid/v1/match/", "wss://match.invalid/v1/match/" + id64 + "a",
                "wss://match.invalid/v1/match/r/", "wss://match.invalid/v1/match/r?x=1", "wss://match.invalid/v1/match/r#f",
                "wss://match.invalid/v1/match/r.1", "wss://match.invalid/v1/match/r 1", "wss://match.invalid/v1/match/r\n",
                "wss://match.invalid/v1/match/é", "wss://match.invalid/V1/match/r", "wss://match.invalid/v1/matchx/r",
                "wss://match.invalid//v1/match/r", "wss://match.invalid/v1/match//r", " wss://match.invalid/v1/match/r",
                "wss://user@match.invalid/v1/match/r", "wss://[::1]/v1/match/r", "wss://ma tch/v1/match/r",
                "wss://match.invalid:0/v1/match/r", "wss://match.invalid:65536/v1/match/r", "wss://match.invalid:123456/v1/match/r",
                "wss://match.invalid:/v1/match/r", "wss://match.invalid:44a/v1/match/r", "wss://match.invalid:-1/v1/match/r",
            };
            foreach (string u in ok)
            {
                Assert.That(MatchSocket.IsMatchUrl(u, false), Is.True, u);
                Assert.That(MatchSocket.IsMatchUrl(u, true), Is.True, u + " (local ws allowed)");
            }
            foreach (string u in refused)
                Assert.That(MatchSocket.IsMatchUrl(u, false), Is.False, u ?? "null");
            // ws:// only to 127.0.0.1 and only while the tests allow it
            string[] local = { "ws://127.0.0.1:47861/v1/match/q-loopback", "ws://127.0.0.1/v1/match/r", "WS://127.0.0.1:1/v1/match/r" };
            string[] notLocal =
            {
                "ws://localhost/v1/match/r", "ws://127.0.0.10/v1/match/r", "ws://127.0.0.2/v1/match/r", "ws://10.0.0.1/v1/match/r",
                "ws://127.0.0.1.match.invalid/v1/match/r", "ws://x127.0.0.1/v1/match/r", "ws://127.0.0.1:0/v1/match/r",
            };
            foreach (string u in local)
            {
                Assert.That(MatchSocket.IsMatchUrl(u, true), Is.True, u);
                Assert.That(MatchSocket.IsMatchUrl(u, false), Is.False, u + " (local ws not allowed)");
            }
            foreach (string u in notLocal)
                Assert.That(MatchSocket.IsMatchUrl(u, true), Is.False, u);

            // Connect refuses each before a socket is made
            var net = new LoopbackNet();
            var s = new MatchSocket(net);
            foreach (string u in refused)
                Assert.That(s.Connect(u, Ticket, 0), Is.EqualTo(MatchConnect.BadUrl), u ?? "null");
            Assert.That(s.Connect(local[0], Ticket, 0), Is.EqualTo(MatchConnect.BadUrl), "AllowLocalWs is off by default");
            Assert.That(net.Peers, Is.EqualTo(0), "no WebSocket made");
            Assert.That(s.State, Is.EqualTo(MatchSocketState.Idle));
            Assert.That(s.Connects, Is.EqualTo(0));
            s.AllowLocalWs = true;
            Assert.That(s.Connect(local[0], Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            Assert.That(net.Last.Url, Is.EqualTo(local[0]), "the url as given");
        }

        [Test]
        public void ATicketHelloCannotCarryMakesNoSocket()
        {
            var net = new LoopbackNet();
            var s = new MatchSocket(net);
            string[] bad = { null, "", new string('A', 1025), "tickét", "a\nb", "a\u0000b", "\u007f" };
            foreach (string t in bad)
                Assert.That(s.Connect(Url, t, 0), Is.EqualTo(MatchConnect.BadTicket), t == null ? "null" : I(t.Length) + " characters");
            Assert.That(net.Peers, Is.EqualTo(0));
            Assert.That(s.Connect(Url, new string('A', 1024), 0), Is.EqualTo(MatchConnect.Ok), "1024 printable ASCII characters");
            net.Last.Accept();
            s.Poll(0);
            Assert.That(net.Last.Sent[0].Length, Is.EqualTo(MatchProtocol.HelloBytes(1024)));
            Assert.That(net.Last.Sent[0].Length, Is.LessThanOrEqualTo(MatchProtocol.MaxHelloBytes), "the room's HELLO limit");
        }

        [Test]
        public void TheSocketAsksForNoSubprotocolNoWebSocketPingsAndRoomForTheSnapshots()
        {
            Connecting(out _, out LoopbackLink link);
            Assert.That(link.Url, Is.EqualTo(Url));
            Assert.That(link.Protocols, Is.Empty, "the hosts answer no subprotocol (src/node/ws.js)");
            Assert.That(link.Headers, Is.Empty, "its HELLO brings the ticket; the account's sign-in goes to the relay alone (gap_relay_door.txt)");
            Assert.That(link.Heartbeat, Is.EqualTo(0), "the protocol's own PING both ways; every frame counts in the room's bucket");
            Assert.That(link.Inbound, Is.EqualTo(1 << 20), "unread messages up to 1 MiB");
            Assert.That(link.Outbound, Is.EqualTo(65535), "Godot's default");
            Assert.That(link.MaxQueued, Is.EqualTo(4096), "Godot's default");
        }

        [Test]
        public void APeerThatRefusesTheUrlSaysItsErrorAndNothingStarts()
        {
            var net = new LoopbackNet { ConnectError = LoopbackPeer.ERR_INVALID_PARAMETER };
            var s = new MatchSocket(net);
            Assert.That(s.Connect(Url, Ticket, 0), Is.EqualTo(MatchConnect.PeerRefused));
            Assert.That(s.PeerError, Is.EqualTo(31));
            Assert.That(s.State, Is.EqualTo(MatchSocketState.Idle));
            Assert.That(s.HoldsTicket, Is.False, "HELLO's bytes are made only for a socket under way");
            Assert.That(net.Links, Is.Empty);
            s.Poll(100);
            Assert.That(s.Read(), Is.False);
        }

        // ------------------------------------------------------------------------------------- what the phone sends

        [Test]
        public void HelloGoesFirstAndOnceWhenTheSocketOpensAsTheVectorsBytes()
        {
            MatchSocket s = Connecting(out _, out LoopbackLink link);
            Assert.That(s.State, Is.EqualTo(MatchSocketState.Connecting));
            Assert.That(s.HoldsTicket, Is.True);
            s.Poll(10);                                     // (the upgrade not answered yet)
            Assert.That(s.State, Is.EqualTo(MatchSocketState.Connecting));
            Assert.That(link.Sent, Is.Empty, "nothing before the open");
            link.Accept();
            s.Poll(20);
            Assert.That(s.State, Is.EqualTo(MatchSocketState.Open));
            Assert.That(s.HelloSent, Is.True);
            Assert.That(s.OpenedAt, Is.EqualTo(20));
            Assert.That(link.Sent.Count, Is.EqualTo(1));
            Assert.That(Hex(link.Sent[0]), Is.EqualTo(Hex(V("hello"))), "HELLO, byte for byte the room's codec's");
            Assert.That(s.HoldsTicket, Is.False, "HELLO's bytes cleared once it went");
            for (int i = 0; i < 5; i++) s.Poll(30 + i);
            Assert.That(link.Sent.Count, Is.EqualTo(1), "once");
            Assert.That(s.Sent, Is.EqualTo(1));
            Assert.That(s.BytesUp, Is.EqualTo(V("hello").Length));
        }

        [Test]
        public void ThePhonesMessagesAreTheVectorsBytes()
        {
            MatchSocket s = Welcomed(out _, out LoopbackLink link);
            var want = new List<byte[]> { V("hello") };
            Assert.That(s.SendPing((uint)(long)MatchVectors.Message("ping").Fields["time"]), Is.True);
            want.Add(V("ping"));
            Assert.That(s.SendPick((byte)(long)MatchVectors.Message("pick").Fields["gun"]), Is.True);
            want.Add(V("pick"));
            Assert.That(s.SendReady((long)MatchVectors.Message("ready").Fields["ready"] != 0), Is.True);
            want.Add(V("ready"));
            Assert.That(s.TrySendInput(V("input_2_ticks")), Is.True);
            want.Add(V("input_2_ticks"));
            ((IMatchInputSink)s).SendInput(V("input_4_ticks"));
            want.Add(V("input_4_ticks"));
            // the room's PING with the pong vector's time: the phone's answer is that vector, at once (in the Read)
            byte[] pong = V("pong");
            link.Send(new byte[] { RoomMsg.Ping, pong[1], pong[2], pong[3], pong[4] });
            s.Poll(50);
            Assert.That(s.Read(), Is.True);
            Assert.That(s.Message.Type, Is.EqualTo(RoomMsg.Ping), "the PING is read too (the session may count it)");
            want.Add(pong);
            Assert.That(link.Sent.Count, Is.EqualTo(want.Count), "the PONG went in the Read");
            Assert.That(s.PingsAnswered, Is.EqualTo(1));
            s.Leave();
            want.Add(V("leave"));
            Assert.That(link.Sent.Count, Is.EqualTo(want.Count));
            long bytes = 0;
            for (int i = 0; i < want.Count; i++)
            {
                Assert.That(Hex(link.Sent[i]), Is.EqualTo(Hex(want[i])), "frame " + I(i));
                bytes += want[i].Length;
            }
            Assert.That(s.Sent, Is.EqualTo(want.Count));
            Assert.That(s.BytesUp, Is.EqualTo(bytes));
            Assert.That(s.LeaveSent, Is.True);
            Assert.That(link.PhoneClosed, Is.True, "LEAVE, then the close");
            Assert.That(link.PhoneCloseCode, Is.EqualTo(1000));
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Closed));
            // every frame left as a binary frame: IWebSocketPeer has no other send, and nothing here makes text
            foreach (byte[] f in link.Sent) Assert.That(f[0] == ClientMsg.Hello || MatchCodec.DecodeClient(f, new MatchClientMessage()) == MatchDecodeError.None, Is.True);
        }

        [Test]
        public void AnInputThatIsNotAnInputsLayoutIsNeverSent()
        {
            MatchSocket s = Welcomed(out _, out LoopbackLink link);
            var bad = new List<byte[]>();
            foreach (MatchVector v in MatchVectors.Bad)
                if (v.Name.StartsWith("input", StringComparison.Ordinal)) bad.Add(v.Bytes);
            Assert.That(bad.Count, Is.EqualTo(6), "the vectors' bad INPUTs: short, long, count 0, count 9");
            bad.Add(V("ping"));
            bad.Add(new byte[0]);
            byte[] wrongType = (byte[])V("input_2_ticks").Clone();
            wrongType[0] = ClientMsg.Ping;
            bad.Add(wrongType);
            byte[] countSaysMore = (byte[])V("input_2_ticks").Clone();
            countSaysMore[1] = 3;
            bad.Add(countSaysMore);
            int sentBefore = link.Sent.Count;
            foreach (byte[] b in bad) Assert.That(s.TrySendInput(b), Is.False, Hex(b));
            Assert.That(s.InputsRefused, Is.EqualTo(bad.Count));
            Assert.That(link.Sent.Count, Is.EqualTo(sentBefore), "never sent: a BAD_MESSAGE after HELLO bans the account");
            Assert.That(s.IsOpen, Is.True);
        }

        [Test]
        public void NothingGoesBeforeTheOpen()
        {
            MatchSocket s = Connecting(out _, out LoopbackLink link);
            Assert.That(s.CanSend, Is.False);
            Assert.That(s.SendPing(1), Is.False);
            Assert.That(s.SendReady(true), Is.False);
            Assert.That(s.SendPick(0), Is.False);
            Assert.That(s.TrySendInput(V("input_2_ticks")), Is.False);
            Assert.That(s.SendsFailed, Is.EqualTo(4));
            Assert.That(link.Sent, Is.Empty);
            link.Accept();
            s.Poll(1);
            Assert.That(link.Sent.Count, Is.EqualTo(1), "and HELLO is the first");
            Assert.That(link.Sent[0][0], Is.EqualTo(ClientMsg.Hello));
        }

        // ------------------------------------------------------------------------------------- what the room sends

        [Test]
        public void TheRoomsMessagesAreReadInOrderAndItsPingAnsweredAtOnce()
        {
            MatchSocket s = Opened(out _, out LoopbackLink link);
            var sent = new List<MatchVector>();
            long bytes = 0;
            foreach (MatchVector v in MatchVectors.Messages)
            {
                if (!v.FromRoom || v.Name == "kick") continue;
                sent.Add(v);
                link.Send(v.Bytes);
                bytes += v.Bytes.Length;
            }
            Assert.That(sent.Count, Is.EqualTo(13));
            s.Poll(100);
            int i = 0;
            while (s.Read())
            {
                Assert.That(i, Is.LessThan(sent.Count));
                Assert.That(s.Message.Type, Is.EqualTo((byte)(long)sent[i].Fields["type"]), sent[i].Name);
                Assert.That(s.MessageFromClose, Is.False);
                if (s.Message.Type == RoomMsg.Ping)
                {
                    byte[] p = sent[i].Bytes;
                    Assert.That(Hex(link.Sent[link.Sent.Count - 1]), Is.EqualTo(Hex(new byte[] { ClientMsg.Pong, p[1], p[2], p[3], p[4] })),
                        "PONG with the PING's server_time, sent in the Read that gave the PING");
                }
                i++;
            }
            Assert.That(i, Is.EqualTo(sent.Count), "every message, in the room's order");
            Assert.That(s.Received, Is.EqualTo(sent.Count));
            Assert.That(s.BytesDown, Is.EqualTo(bytes));
            Assert.That(s.Welcomed, Is.True);
            Assert.That(s.ResultRead, Is.True);
            Assert.That(s.PingsAnswered, Is.EqualTo(1));
            Assert.That(link.Sent.Count, Is.EqualTo(2), "HELLO and the PONG");
        }

        [Test]
        public void WhatDoesNotDecodeIsDroppedAndCountedNeverRead()
        {
            MatchSocket s = Opened(out _, out LoopbackLink link);
            int bad = 0;
            foreach (MatchVector v in MatchVectors.Bad)
            {
                if (!v.FromRoom) continue;
                link.Send(v.Bytes);
                bad++;
            }
            Assert.That(bad, Is.EqualTo(33));
            link.SendText("hello");                         // (a text frame: the room sends none; read as its UTF-8 bytes)
            link.Send(V("welcome"));
            s.Poll(10);
            Assert.That(s.Read(), Is.True);
            Assert.That(s.Message.Type, Is.EqualTo(RoomMsg.Welcome), "only what decodes is read");
            Assert.That(s.Read(), Is.False);
            Assert.That(s.RefusedMessages, Is.EqualTo(bad + 1));
            Assert.That(s.LastRefusal, Is.EqualTo(MatchDecodeError.UnknownType), "'h' is no type of the room's");
            Assert.That(s.Received, Is.EqualTo(bad + 2));
            Assert.That(s.IsOpen, Is.True, "dropped, not a reason to close");
        }

        // ------------------------------------------------------------------------------------- KICK and close codes

        [Test]
        public void AKickReadDecidesAndNothingIsSentAfterIt()
        {
            MatchSocket s = Welcomed(out _, out LoopbackLink link);
            link.Send(V("kick"));                           // FLOOD
            s.Poll(100);
            Assert.That(s.Read(), Is.True);
            Assert.That(s.Message.Type, Is.EqualTo(RoomMsg.Kick));
            Assert.That(s.KickRead, Is.True);
            Assert.That(s.Kick, Is.EqualTo((MatchKick)(long)MatchVectors.Message("kick").Fields["reason"]));
            Assert.That(s.Kick, Is.EqualTo(MatchKick.Flood));
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.None), "the socket ends with the room's close");
            Assert.That(s.CanSend, Is.False);
            int sent = link.Sent.Count;
            Assert.That(s.SendPing(1), Is.False);
            Assert.That(s.TrySendInput(V("input_2_ticks")), Is.False);
            Assert.That(link.Sent.Count, Is.EqualTo(sent), "nothing after the room's KICK");
            link.Close(MatchProtocol.CloseCode(MatchKick.Flood));
            s.Poll(110);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Kicked));
            Assert.That(s.CloseCode, Is.EqualTo(4011));
            Assert.That(s.KickMismatches, Is.EqualTo(0));
            Assert.That(s.Read(), Is.False, "the KICK was read once: no second one from the close");

            // a close code that says another reason: the KICK read decides, the difference is counted
            s = Welcomed(out _, out link);
            link.Send(Kick(MatchKick.Replaced));
            s.Poll(100);
            while (s.Read()) { }
            link.Close(MatchProtocol.CloseCode(MatchKick.Idle));
            s.Poll(110);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Kicked));
            Assert.That(s.Kick, Is.EqualTo(MatchKick.Replaced));
            Assert.That(s.KickMismatches, Is.EqualTo(1));

            // the phone closing after a KICK read: still Kicked
            s = Welcomed(out _, out link);
            link.Send(Kick(MatchKick.Left));
            s.Poll(100);
            while (s.Read()) { }
            s.Close();
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Kicked));
            Assert.That(s.Kick, Is.EqualTo(MatchKick.Left));
        }

        [Test]
        public void WhenTheKickComesWithItsCloseTheCloseCodeIsTheKick()
        {
            // room.js _kick: KICK, then the close with 4000 + reason at once. Godot's peer goes CLOSED with the close and
            // what came with it is gone (ws.remote_close): the close code says the kick. Every reason of the vectors.
            var kicks = MatchVectors.Obj(MatchVectors.Constants["kick"]);
            Assert.That(kicks.Count, Is.EqualTo(17));
            var mq = new MatchRoomMessage();
            foreach (KeyValuePair<string, object> k in kicks)
            {
                var reason = (MatchKick)(long)k.Value;
                MatchSocket s = Welcomed(out _, out LoopbackLink link);
                link.Send(Kick(reason));
                link.Close(4000 + (int)(long)k.Value);
                s.Poll(100);
                Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Kicked), k.Key);
                Assert.That(s.Kick, Is.EqualTo(reason), k.Key);
                Assert.That(s.KickRead, Is.False, k.Key + ": the KICK itself was lost with the close");
                Assert.That(s.CloseCode, Is.EqualTo(4000 + (int)reason), k.Key);
                Assert.That(MatchProtocol.IsKnownKick(s.Kick), Is.True, k.Key);
                Assert.That(s.Read(), Is.True, k.Key + ": the KICK, as the socket's last message");
                Assert.That(s.MessageFromClose, Is.True, k.Key);
                Assert.That(s.Message.Type, Is.EqualTo(RoomMsg.Kick), k.Key);
                Assert.That(s.Message.Reason, Is.EqualTo((byte)reason), k.Key);
                // the same message the KICK's own bytes decode to
                Assert.That(MatchCodec.DecodeRoom(Kick(reason), mq), Is.EqualTo(MatchDecodeError.None));
                Assert.That(s.Message.Type == mq.Type && s.Message.Reason == mq.Reason, Is.True, k.Key);
                Assert.That(s.Read(), Is.False, k.Key + ": once");
                Assert.That(s.MessageFromClose, Is.False);
            }

            // a newer room's reason: still a kick, not one v1 knows
            MatchSocket n = Welcomed(out _, out LoopbackLink l2);
            l2.Close(4200);
            n.Poll(100);
            Assert.That(n.End, Is.EqualTo(MatchSocketEnd.Kicked));
            Assert.That((int)n.Kick, Is.EqualTo(200));
            Assert.That(MatchProtocol.IsKnownKick(n.Kick), Is.False);
            Assert.That(n.Read() && n.MessageFromClose && n.Message.Reason == 200, Is.True);
            // 4000 and 4256 are no kick
            foreach (int code in new[] { 4000, 4256 })
            {
                MatchSocket o = Welcomed(out _, out LoopbackLink l3);
                l3.Close(code);
                o.Poll(100);
                Assert.That(o.End, Is.EqualTo(MatchSocketEnd.Dropped), I(code));
                Assert.That(o.Kick, Is.EqualTo(MatchKick.None), I(code));
                Assert.That(o.Read(), Is.False, I(code));
            }
        }

        [Test]
        public void HowASocketEnds()
        {
            // open, then the room's close: 1000 the match is over, 1012 its host restarts, any other code a drop
            var codes = new Dictionary<int, MatchSocketEnd>
            {
                { 1000, MatchSocketEnd.Over }, { 1012, MatchSocketEnd.Restart }, { 1001, MatchSocketEnd.Dropped },
                { 1005, MatchSocketEnd.Dropped }, { 1006, MatchSocketEnd.Dropped }, { 1009, MatchSocketEnd.Dropped },
                { 1011, MatchSocketEnd.Dropped }, { 3000, MatchSocketEnd.Dropped },
            };
            foreach (KeyValuePair<int, MatchSocketEnd> c in codes)
            {
                MatchSocket s = Welcomed(out _, out LoopbackLink link);
                link.Close(c.Key, "why");
                s.Poll(100);
                Assert.That(s.State, Is.EqualTo(MatchSocketState.Closed), I(c.Key));
                Assert.That(s.End, Is.EqualTo(c.Value), I(c.Key));
                Assert.That(s.CloseCode, Is.EqualTo(c.Key));
                Assert.That(s.CloseReason, Is.EqualTo("why"));
                Assert.That(s.TimedOut, Is.False);
                Assert.That(s.Kick, Is.EqualTo(MatchKick.None));
                Assert.That(s.Read(), Is.False);
            }
            // open, then the line breaks (no close frame)
            MatchSocket cut = Welcomed(out _, out LoopbackLink l1);
            l1.Cut();
            cut.Poll(100);
            Assert.That(cut.End, Is.EqualTo(MatchSocketEnd.Dropped));
            Assert.That(cut.CloseCode, Is.EqualTo(-1));
            // never open: no server, no TLS, the upgrade refused
            MatchSocket never = Connecting(out _, out LoopbackLink l2);
            l2.Refuse();
            never.Poll(100);
            Assert.That(never.End, Is.EqualTo(MatchSocketEnd.Unreachable));
            Assert.That(never.CloseCode, Is.EqualTo(-1));
            Assert.That(never.HelloSent, Is.False);
            Assert.That(never.HoldsTicket, Is.False, "HELLO's bytes cleared with the end");
            // a finished room's KICK at the open (room.js open: KICK and the close before anything is read)
            MatchSocket late = Connecting(out _, out LoopbackLink l3);
            l3.Accept();
            l3.Send(Kick(MatchKick.RoomClosed));
            l3.Close(MatchProtocol.CloseCode(MatchKick.RoomClosed));
            late.Poll(100);
            Assert.That(late.End, Is.EqualTo(MatchSocketEnd.Kicked));
            Assert.That(late.Kick, Is.EqualTo(MatchKick.RoomClosed));
            Assert.That(late.Opens, Is.EqualTo(0), "never seen open");
            Assert.That(late.HelloSent, Is.False);
            Assert.That(l3.Sent, Is.Empty);
            Assert.That(late.Read() && late.MessageFromClose && late.Message.Reason == (byte)MatchKick.RoomClosed, Is.True);
        }

        // ------------------------------------------------------------------------------------- the time limits

        [Test]
        public void ASocketNotOpenInTenSecondsIsCut()
        {
            MatchSocket s = Connecting(out _, out LoopbackLink link, 1000);
            s.Poll(1000 + MatchSocket.ConnectWaitMs - 1);
            Assert.That(s.State, Is.EqualTo(MatchSocketState.Connecting));
            s.Poll(1000 + MatchSocket.ConnectWaitMs);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Unreachable));
            Assert.That(s.TimedOut, Is.True);
            Assert.That(link.PhoneCut, Is.True, "cut at once (close -1), no handshake");
            Assert.That(s.HoldsTicket, Is.False);
            Assert.That(MatchSocket.ConnectWaitMs, Is.EqualTo(10000), "cloud.gd CONNACK_WAIT_S");
        }

        [Test]
        public void TheRoomsAnswerToHelloComesWithinTwelveSecondsOfTheOpenOrTheSocketIsCut()
        {
            // room.js _timeouts: no answer from the ticket check 10 s after the open is KICK BAD_TICKET; 2 s more for the line
            Assert.That(MatchSocket.FirstWordWaitMs, Is.EqualTo(2 * MatchProtocol.HelloWithinMs + 2000));
            MatchSocket s = Opened(out _, out LoopbackLink link, 100);
            link.Send(V("server_pong"));                    // (a PONG is no answer to HELLO)
            s.Poll(5000);
            while (s.Read()) { }
            s.Poll(100 + MatchSocket.FirstWordWaitMs - 1);
            Assert.That(s.IsOpen, Is.True);
            s.Poll(100 + MatchSocket.FirstWordWaitMs);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Dropped));
            Assert.That(s.TimedOut, Is.True);
            Assert.That(link.PhoneCut, Is.True);

            // WELCOME at 11 s: the room spoke; from then on its silence counts
            s = Opened(out _, out link, 100);
            link.Send(V("welcome"));
            s.Poll(11000);
            while (s.Read()) { }
            s.Poll(100 + MatchSocket.FirstWordWaitMs);
            Assert.That(s.IsOpen, Is.True);
            s.Poll(11000 + MatchSocket.SilentMs - 1);
            Assert.That(s.IsOpen, Is.True);
            s.Poll(11000 + MatchSocket.SilentMs);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Dropped));
            Assert.That(s.TimedOut, Is.True);
        }

        [Test]
        public void FiveSecondsOfSilenceIsADropButWhatWaitsUnreadIsHeard()
        {
            MatchSocket s = Welcomed(out _, out LoopbackLink link, 100);
            link.Send(V("snapshot"));                       // (it came at about 3 s; the phone's next frame is at 9 s)
            s.Poll(9000);
            Assert.That(s.IsOpen, Is.True, "a long frame, or the app paused: what waits is heard, not silence");
            Assert.That(s.HeardAt, Is.EqualTo(9000));
            Assert.That(s.Read(), Is.True);
            s.Poll(9000 + MatchSocket.SilentMs - 1);
            Assert.That(s.IsOpen, Is.True);
            s.Poll(9000 + MatchSocket.SilentMs);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Dropped));
            Assert.That(s.TimedOut, Is.True);
            Assert.That(MatchSocket.SilentMs, Is.LessThan(MatchProtocol.IdleMs), "the phone finds a dead link before the room's IDLE");
        }

        [Test]
        public void AKickWhoseCloseNeverComesIsCutAfterThreeSeconds()
        {
            MatchSocket s = Welcomed(out _, out LoopbackLink link);
            link.Send(Kick(MatchKick.Impossible));
            s.Poll(1000);
            while (s.Read()) { }
            s.Poll(1000 + MatchSocket.KickCloseWaitMs - 1);
            Assert.That(s.IsOpen, Is.True);
            s.Poll(1000 + MatchSocket.KickCloseWaitMs);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Kicked));
            Assert.That(s.Kick, Is.EqualTo(MatchKick.Impossible));
            Assert.That(s.TimedOut, Is.False);
            Assert.That(link.PhoneCut, Is.True);
        }

        // ------------------------------------------------------------------------------------- closing here

        [Test]
        public void CloseAndLeave()
        {
            MatchSocket s = Welcomed(out _, out LoopbackLink link);
            s.Close();
            Assert.That(s.State, Is.EqualTo(MatchSocketState.Closed));
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Closed));
            Assert.That(s.CloseCode, Is.EqualTo(1000));
            Assert.That(link.PhoneClosed && link.PhoneCloseCode == 1000, Is.True, "a normal close the room hears");
            link.Send(V("snapshot"));
            s.Poll(10);
            Assert.That(s.Read(), Is.False, "nothing more is read");
            Assert.That(s.SendPing(1), Is.False);

            // closing while the socket is made: at once
            s = Connecting(out _, out link);
            s.Close();
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Closed));
            Assert.That(link.PhoneCut, Is.True, "Godot: close() while CONNECTING is CLOSED at once");

            // LEAVE, then the close; even with the phone's pace spent
            s = Welcomed(out _, out link);
            for (int i = 0; i < 1000 && s.SendPing(7); i++) { }     // (bounded: a pace that never says no fails here)
            Assert.That(s.SendsRefused, Is.EqualTo(1));
            s.Leave();
            Assert.That(s.LeaveSent, Is.True);
            Assert.That(Hex(link.Sent[link.Sent.Count - 1]), Is.EqualTo(Hex(V("leave"))));
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Closed));
            Assert.That(link.PhoneClosed, Is.True);

            // LEAVE before the open: nothing to say it on
            s = Connecting(out _, out link);
            s.Leave();
            Assert.That(s.LeaveSent, Is.False);
            Assert.That(link.Sent, Is.Empty);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Closed));
        }

        // ------------------------------------------------------------------------------------- the pace

        [Test]
        public void ThePhonesPaceStaysInsideTheRoomsBucket()
        {
            // the numbers: whatever a frozen line hands the room at once (up to 10 s of it before IDLE) finds a token
            Assert.That(MatchSocket.SendBurst + 10 * MatchSocket.SendRate + 1, Is.LessThanOrEqualTo(MatchProtocol.BucketDepth),
                "the burst, 10 s at the rate and the unpaced LEAVE");
            Assert.That(MatchSocket.SendRate, Is.LessThanOrEqualTo(MatchProtocol.BucketPerSecond));
            // an honest phone's most (LIMITS: about 33 a second): 30 INPUTs with the clock 2 % fast, a PONG, a PING
            Assert.That(30 * (1 + MatchClock.MaxTrim) + 1 + 0.5, Is.LessThan(MatchSocket.SendRate));
            // and its first second: HELLO, 4 PINGs, 30 INPUTs, a PONG, inside the burst and the second's refill
            Assert.That(1 + 4 + 30 * (1 + MatchClock.MaxTrim) + 1, Is.LessThan(MatchSocket.SendBurst + MatchSocket.SendRate));

            MatchSocket s = Welcomed(out _, out LoopbackLink link);      // (HELLO took one)
            int ok = 0;
            for (int i = 0; i < 40; i++) if (s.SendPing(1)) ok++;
            Assert.That(ok, Is.EqualTo((int)MatchSocket.SendBurst - 1));
            Assert.That(s.SendsRefused, Is.EqualTo(40 - ok));
            // a session that tries 100 a second for 10 s: the burst and the rate, no more
            s = Welcomed(out _, out link);
            s.Poll(2000);                                   // (the bucket full again)
            int sent = 0, tried = 0;
            for (double t = 2000; t < 12000; t += 10)
            {
                s.Poll(t);
                while (s.Read()) { }
                tried++;
                if (s.SendPing(1)) sent++;
                link.Send(V("server_pong"));                // (the room still speaks)
            }
            Assert.That(tried, Is.EqualTo(1000));
            Assert.That(sent, Is.LessThanOrEqualTo(MatchSocket.SendBurst + 10 * MatchSocket.SendRate));
            Assert.That(sent, Is.GreaterThanOrEqualTo(MatchSocket.SendBurst + 10 * MatchSocket.SendRate - 2));
            TestContext.WriteLine("100 PINGs a second for 10 s: " + I(sent) + " sent, " + I(s.SendsRefused) + " held back");
        }

        // ------------------------------------------------------------------------------------- the ticket

        [Test]
        public void TheTicketIsKeptNowhereOnceHelloWentAndNeverShown()
        {
            string ticket = "TEST-TICKET-ONLY." + new string('Q', 40) + ".c2ln";       // TEST KEY ONLY: no ticket of wa-api's
            var net = new LoopbackNet();
            var s = new MatchSocket(net);
            Assert.That(s.Connect(Url, ticket, 0), Is.EqualTo(MatchConnect.Ok));
            Assert.That(s.HoldsTicket, Is.True, "in HELLO's bytes until HELLO goes");
            Assert.That(s.ToString(), Does.Not.Contain("TEST-TICKET"));
            net.Last.Accept();
            s.Poll(0);
            Assert.That(Encoding.ASCII.GetString(net.Last.Sent[0], MatchProtocol.HelloHeadBytes, ticket.Length), Is.EqualTo(ticket));
            Assert.That(s.HoldsTicket, Is.False);
            NoTicketIn(s, ticket, "after HELLO");
            net.Last.Send(V("welcome"));
            s.Poll(1);
            while (s.Read()) { }
            net.Last.Close(MatchProtocol.CloseCode(MatchKick.TicketUsed));
            s.Poll(2);
            NoTicketIn(s, ticket, "after the end");
            Assert.That(s.ToString(), Does.Not.Contain("TEST-TICKET"));

            // a socket that ended before HELLO, and one cut before the open
            var s2 = new MatchSocket(net);
            s2.Connect(Url, ticket, 0);
            net.Last.Refuse();
            s2.Poll(1);
            Assert.That(s2.HoldsTicket, Is.False);
            NoTicketIn(s2, ticket, "refused before the open");
            var s3 = new MatchSocket(net);
            s3.Connect(Url, ticket, 0);
            s3.Poll(MatchSocket.ConnectWaitMs);
            Assert.That(s3.End, Is.EqualTo(MatchSocketEnd.Unreachable));
            NoTicketIn(s3, ticket, "cut before the open");
        }

        /// No field of the socket (strings, byte arrays, arrays of them) holds the ticket or a piece of it 8 long.
        static void NoTicketIn(MatchSocket s, string ticket, string when)
        {
            byte[] t = Encoding.ASCII.GetBytes(ticket);
            foreach (FieldInfo f in typeof(MatchSocket).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object v = f.GetValue(s);
                if (v is string str) Assert.That(str.IndexOf(ticket.Substring(0, 8), StringComparison.Ordinal), Is.LessThan(0), when + ": " + f.Name);
                if (v is byte[] b) Assert.That(Holds(b, t), Is.False, when + ": " + f.Name);
                if (v is byte[][] bb)
                    foreach (byte[] x in bb)
                        if (x != null) Assert.That(Holds(x, t), Is.False, when + ": " + f.Name);
            }
        }

        static bool Holds(byte[] hay, byte[] ticket)
        {
            for (int at = 0; at + ticket.Length <= hay.Length; at++)
            {
                int i = 0;
                while (i < ticket.Length && hay[at + i] == ticket[i]) i++;
                if (i == ticket.Length) return true;
            }
            // any 8 bytes of it in a row
            for (int from = 0; from + 8 <= ticket.Length; from++)
                for (int at = 0; at + 8 <= hay.Length; at++)
                {
                    int i = 0;
                    while (i < 8 && hay[at + i] == ticket[from + i]) i++;
                    if (i == 8) return true;
                }
            return false;
        }

        // ------------------------------------------------------------------------------------- a new socket

        [Test]
        public void AConnectWhileOneIsUnderWayIsBusyAndAReconnectIsANewSocket()
        {
            MatchSocket s = Connecting(out LoopbackNet net, out LoopbackLink link);
            Assert.That(s.Connect(Url, Ticket, 1), Is.EqualTo(MatchConnect.Busy));
            link.Accept();
            s.Poll(2);
            Assert.That(s.Connect(Url, Ticket, 3), Is.EqualTo(MatchConnect.Busy));
            Assert.That(net.Peers, Is.EqualTo(1));
            link.Send(V("welcome"));
            link.Send(Kick(MatchKick.Restarted));
            s.Poll(4);
            while (s.Read()) { }
            link.Close(MatchProtocol.CloseCode(MatchKick.Restarted));
            s.Poll(5);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Kicked));
            // the host's restart (1012) on the next one, then a third with the same ticket (RECONNECT)
            Assert.That(s.Connect(Url, Ticket, 6), Is.EqualTo(MatchConnect.Ok));
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.None), "a new socket starts afresh");
            Assert.That(s.Kick, Is.EqualTo(MatchKick.None));
            Assert.That(s.KickRead || s.Welcomed || s.ResultRead || s.HelloSent || s.LeaveSent || s.TimedOut, Is.False);
            Assert.That(s.CloseCode, Is.EqualTo(0));
            LoopbackLink second = net.Last;
            Assert.That(second, Is.Not.SameAs(link));
            second.Accept();
            s.Poll(7);
            second.Close(1012);
            s.Poll(8);
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Restart));
            Assert.That(s.Connect(Url, Ticket, 9), Is.EqualTo(MatchConnect.Ok));
            LoopbackLink third = net.Last;
            third.Accept();
            s.Poll(10);
            Assert.That(Hex(third.Sent[0]), Is.EqualTo(Hex(V("hello"))), "the same HELLO with the same ticket");
            Assert.That(net.Peers, Is.EqualTo(3), "a new WebSocket each time");
            Assert.That(s.Connects, Is.EqualTo(3));
            Assert.That(s.Opens, Is.EqualTo(3));
            // the peer refusing a url: the socket before stays as it ended
            third.Close(1000);
            s.Poll(11);
            net.ConnectError = 22;
            Assert.That(s.Connect(Url, Ticket, 12), Is.EqualTo(MatchConnect.PeerRefused));
            Assert.That(s.PeerError, Is.EqualTo(22));
            Assert.That(s.End, Is.EqualTo(MatchSocketEnd.Over));
        }

        // ------------------------------------------------------------------------------------- allocations

        /// A peer that allocates nothing: the room's messages are arrays made once, what is sent is copied into one buffer.
        sealed class StillPeer : IWebSocketPeer
        {
            public readonly byte[][] Ring = new byte[16][];
            public int Head, Count;
            public readonly byte[] Out = new byte[2048];
            public long OutFrames;
            public WsState State = WsState.Connecting;

            public string[] SupportedProtocols { get; set; }
            public string[] HandshakeHeaders { get; set; }
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; }
            public int OutboundBufferSize { get; set; }
            public int MaxQueuedPackets { get; set; }
            public int ConnectToUrl(string url) => 0;
            public void Poll() { }
            public WsState GetReadyState() => State;
            public int GetAvailablePacketCount() => Count;
            public byte[] GetPacket()
            {
                byte[] p = Ring[Head];
                Head = (Head + 1) % Ring.Length;
                Count--;
                return p;
            }
            public void Put(byte[] p)
            {
                Ring[(Head + Count) % Ring.Length] = p;
                Count++;
            }
            public int Send(byte[] data)
            {
                Buffer.BlockCopy(data, 0, Out, 0, data.Length);
                OutFrames++;
                return 0;
            }
            public int GetCurrentOutboundBufferedAmount() => 0;
            public void Close(int code = 1000, string reason = "") => State = WsState.Closed;
            public int GetCloseCode() => -1;
            public string GetCloseReason() => "";
            public string GetSelectedProtocol() => "";
            public int GetHandshakeStatus() => 0;
        }

        sealed class StillNet : INetFactory
        {
            public readonly StillPeer Peer = new StillPeer();
            public IWebSocketPeer NewWebSocket() => Peer;
            public IUdpPeer NewUdp() => throw new NotSupportedException();
        }

        static long Allocated(Action body, int times)
        {
            body();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < times; i++) body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test, Category("NotOnThePhone")]   // (IL2CPP counts no thread's allocations)
        public void NothingIsAllocatedPerFrameOrMessage()
        {
            // A 1 v 1's frame at 60 FPS: a SNAPSHOT every other frame, the room's PING every 60th, an INPUT of 2 ticks
            // every other frame, the phone's PING every 120th; Poll, every Read and the sends.
            var net = new StillNet();
            var s = new MatchSocket(net);
            Assert.That(s.Connect(Url, Ticket, 0), Is.EqualTo(MatchConnect.Ok));
            net.Peer.State = WsState.Open;
            s.Poll(0);
            Assert.That(s.HelloSent, Is.True);
            byte[] snapshot = V("snapshot"), ping = V("server_ping"), welcome = V("welcome"), input = V("input_2_ticks");
            net.Peer.Put(welcome);
            s.Poll(1);
            while (s.Read()) { }
            int frame = 0;
            double now = 1;
            Action one = () =>
            {
                frame++;
                now += 1000.0 / 60;
                if (frame % 2 == 0) net.Peer.Put(snapshot);
                if (frame % 60 == 0) net.Peer.Put(ping);
                s.Poll(now);
                while (s.Read()) if (s.Message.Type == RoomMsg.Snapshot && s.Message.Snapshot.Tick == 0) throw new InvalidOperationException();
                if (frame % 2 == 1) s.TrySendInput(input);
                if (frame % 120 == 0) s.SendPing(MatchClock.PhoneTime(now));
            };
            long probe = Allocated(() => sink = new byte[1024], 4);
            if (probe >= 4 * 1024)
            {
                Assert.That(Allocated(one, 10000), Is.EqualTo(0), "bytes allocated by 10000 frames");
            }
            else
            {
#if UNITY_5_3_OR_NEWER
                // Unity's Mono counts no thread's bytes: the Test Framework's GC.Alloc recorder does (MatchOthersTests).
                TestContext.WriteLine("GC.GetAllocatedBytesForCurrentThread counted " + I(probe) + " of 4096 bytes: Unity's GC.Alloc recorder measures instead");
                Assert.That(() => { sink = new byte[1024]; }, UnityEngine.TestTools.Constraints.Is.AllocatingGCMemory(), "Unity's GC.Alloc recorder, given a 1 KB array");
                one();
                Assert.That(() => { for (int i = 0; i < 10000; i++) one(); }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not), "10000 frames");
#else
                Assert.Fail("GC.GetAllocatedBytesForCurrentThread counted " + I(probe) + " of 4096 bytes on this runtime");
#endif
            }
            // (and the frames did what a match's do)
            Assert.That(s.IsOpen, Is.True);
            Assert.That(s.Received, Is.GreaterThan(5000));
            Assert.That(s.PingsAnswered, Is.GreaterThan(100));
            Assert.That(s.Sent, Is.GreaterThan(5000));
            Assert.That(s.SendsRefused + s.SendsFailed + s.InputsRefused + s.RefusedMessages, Is.EqualTo(0));
        }
    }
}
