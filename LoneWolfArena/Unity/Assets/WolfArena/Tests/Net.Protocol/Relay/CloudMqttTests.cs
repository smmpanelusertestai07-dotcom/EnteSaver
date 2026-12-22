// Relay lane, STEP 2d: Cloud.Mqtt, cloud.gd's section "MQTT 3.1.1 (QoS 0)" at the pin 19eeff1 (the packets, the
// pace and _flush, the probe and the stall, the parser, the subscriptions, the topic rule, _on_connack and
// _on_publish), held to:
//   relay_unit.gd's cases: the CONNACK half of _refused (online, the refusal forgotten, the round trip at once, the
//     inbox, the waiting filters and the lobby asked for, every SUBSCRIBE the end of its WebSocket message, and the
//     refusals read by the parser), _pace, the MQTT half of _topics and _junk_senders (the waiting filters, ids and
//     room IDs, the topic rule, Cloud's own guard) and of _stall (the PINGREQ that rides with the traffic, a stall
//     found within STALL_MS, its answer's backlog under the relay's limit; the match's senders are a stand-in here:
//     their stall rule, cloud.gd 4376, 4872, 4905, 5326, is one line each, and the match traffic itself is not
//     ported: OWNER CHANGE 5 Dec 22:40): CloudMqttTests;
//   net_feature_check.gd's PINGRESP (the relay's round trip) and net_security_unit.gd's oversized packet (dropped as
//     it comes, the next one read), menus_unit.gd's CONNACK with the room list open (told once): CloudMqttTests;
//   Godot's own bytes and numbers (Goldens/Relay/relay_mqtt.txt, make_relay_mqtt.gd): CloudMqttGoldenTests;
//   THE NODE CHECK: a whole session of this code given to the relay's own Hub (check_relay_mqtt.mjs):
//     CloudMqttNodeTests.
// The frames run on RelayRig (CloudConnectionTests.cs): a FakeWebSocketPeer, a FakeClock, golden test key 1.
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    /// What the relay is and does, as the tests here need it (server/relay/src/hub.js: THE NODE CHECK reads the same
    /// values from the relay's own code, CloudMqttNodeTests).
    internal static class RelayLimits
    {
        /// hub.js RATE_PER_S: packets a second a connection may send (one more and the relay closes the link).
        internal const long RATE_PER_S = 120;

        /// MQTT 3.1.1 packets as the relay sends them.
        internal static readonly byte[] ConnackOk = { 0x20, 0x02, 0x00, 0x00 };
        internal static readonly byte[] ConnackRefused = { 0x20, 0x02, 0x00, 0x05 };
        internal static readonly byte[] Pingresp = { 0xD0, 0x00 };

        /// A PUBLISH as the relay sends one (QoS 0; kept: the retained flag), the topic's length `sayLength` when > 0
        /// (net_security_unit.gd _mqtt_publish's say_len: a length that does not match what follows).
        internal static byte[] Publish(string topic, byte[] payload, bool kept = false, long sayLength = 0)
        {
            byte[] t = Encoding.UTF8.GetBytes(topic);
            var rest = new List<byte> { (byte)(t.Length >> 8), (byte)(t.Length & 0xFF) };
            rest.AddRange(t);
            rest.AddRange(payload);
            long n = sayLength > 0 ? sayLength : rest.Count;
            var output = new List<byte> { (byte)(kept ? 0x31 : 0x30) };
            while (true)
            {
                long b = n % 128;
                n /= 128;
                output.Add((byte)(b | (n > 0 ? 0x80L : 0L)));
                if (n == 0)
                    break;
            }
            output.AddRange(rest);
            return output.ToArray();
        }

        /// The packets' topic or filter: a SUBSCRIBE's, UNSUBSCRIBE's (after the packet id) or PUBLISH's.
        internal static string TopicOf(byte[] p)
        {
            int o = 1;
            while ((p[o] & 0x80) != 0)
                o++;
            o++;
            if ((p[0] & 0xF0) == 0x80 || (p[0] & 0xF0) == 0xA0)
                o += 2;                                  // the packet id
            int n = (p[o] << 8) | p[o + 1];
            return Encoding.UTF8.GetString(p, o + 2, n);
        }
    }

    [Category("Golden")]
    public sealed class CloudMqttTests
    {
        static readonly string R = Cloud.ROOT;

        /// The link open and the relay's CONNACK 0 read in the next frame: what _on_connack sends is then on the wire
        /// (its deferred _flush runs at the start of the frame after).
        static RelayRig OnlineByConnack(Action<Cloud> before = null)
        {
            var rig = new RelayRig();
            FakeWebSocketPeer ws = rig.Open();
            before?.Invoke(rig.C);
            ws.Arrive(RelayLimits.ConnackOk);
            rig.Frame();
            Assert.That(rig.C.Connected, Is.True, "the CONNACK took the phone");
            rig.Frame();
            return rig;
        }

        /// The topics of the SUBSCRIBE packets Cloud put on the wire, in order.
        static List<string> Subscribed(RelayRig rig)
        {
            var subs = new List<string>();
            foreach (byte[] p in rig.Packets())
            {
                if (p[0] == 0x82)
                    subs.Add(RelayLimits.TopicOf(p));
            }
            return subs;
        }

        // ---------------------------------------------------------------- relay_unit.gd _refused: the CONNACK

        [Test]
        public void ConnackZeroTakesThePhoneOnlineAndAsksForWhatWaits()
        {
            RelayRig rig = OnlineByConnack();
            Cloud c = rig.C;
            Assert.That(c.Connected && c.Status == "online" && c.RelayRefused == "" && c.PingreqMs > 0, Is.True,
                "CONNACK 0: online, the refusal forgotten, the round trip measured at once");
            List<string> subs = Subscribed(rig);
            Assert.That(subs, Does.Contain(R + "/u/" + c.MyId), "the inbox");
            Assert.That(subs, Is.SupersetOf(Cloud.WaitingFilters(c.MyId)), "a filter for each class of what waits (fr / fa / fm)");
            Assert.That(subs, Does.Contain(R + "/lobby"), "the lobby (start_lobby wants it)");
            foreach (string f in subs)
                Assert.That(Cloud.OkTopic(f, true), Is.True, "a filter the relay takes: " + f);
            // Each SUBSCRIBE ends its WebSocket message, nothing else does.
            foreach (byte[] msg in rig.Ws.Sent)
            {
                List<byte[]> packets = Mqtt.Split(msg);
                for (int i = 0; i < packets.Count; i++)
                {
                    Assert.That(Cloud.EndsMessage(packets[i]), Is.EqualTo(packets[i][0] == 0x82), "ends_message is a SUBSCRIBE");
                    if (packets[i][0] == 0x82)
                        Assert.That(i, Is.EqualTo(packets.Count - 1), "a SUBSCRIBE is the last packet of its WebSocket message");
                }
            }
            Assert.That(Cloud.EndsMessage(new byte[0]), Is.False, "an empty packet ends nothing");
            Assert.That(rig.Ws.Sent.Count, Is.GreaterThanOrEqualTo(1 + subs.Count), "the CONNECT, then a message per SUBSCRIBE");
        }

        [Test]
        public void TheParserReadsEachRefusalAndNothingAfterIt()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            rig.Open();
            var heard = new List<string>();
            c.publishTap = (topic, payload, kept) => heard.Add(topic);
            // (the case, the server's state, the refusal and the least wait)
            var cases = new (string why, bool helloOk, bool full, bool closed, string refused, double wait)[]
            {
                ("before the server's hello answered", false, false, false, "hello", 30.0),
                ("with an account the server knows", true, false, false, "refused", Cloud.REFUSED_RETRY_S),
                ("while the server is full", true, true, false, "full", Cloud.REFUSED_RETRY_S),
                ("while the account is blocked", true, false, true, "blocked", Cloud.REFUSED_RETRY_S),
            };
            foreach (var k in cases)
            {
                rig.Server.HelloOk = k.helloOk;
                rig.Server.Full = k.full;
                rig.Server.Closed = k.closed;
                rig.Server.AccountBlocked = k.closed;
                var ws = new FakeWebSocketPeer { State = WsState.Open };
                c.Ws = ws;
                int hellos = rig.Server.Hellos;
                c.Rx.Clear();
                c.Rx.AddRange(RelayLimits.ConnackRefused);
                c.Rx.AddRange(RelayLimits.Publish(R + "/lobby", Encoding.UTF8.GetBytes("{}")));
                c.Parse();
                Assert.That(c.Connected, Is.False, k.why);
                Assert.That(c.Status, Is.EqualTo("offline"), k.why);
                Assert.That(c.RelayRefused, Is.EqualTo(k.refused), k.why);
                Assert.That(c.RetryT, Is.GreaterThanOrEqualTo(k.wait), k.why + ": no retry storm");
                Assert.That(rig.Server.Hellos - hellos, Is.EqualTo(k.refused == "hello" ? 1 : 0), k.why + ": the hello asked again only without an account");
                Assert.That(ws.Closes, Is.EqualTo(1), k.why + ": the link closed");
                Assert.That(c.Ws, Is.Null, k.why);
                Assert.That(heard, Is.Empty, k.why + ": nothing after the refusal is read (the relay closes the link)");
            }
        }

        // ---------------------------------------------------------------- net_feature_check.gd: the relay's PINGRESP

        [Test]
        public void APingrespTimesTheRelaysRoundTripOnce()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            c.PingreqMs = rig.Now - 120;
            c.Rx.AddRange(RelayLimits.Pingresp);
            c.Parse();
            Assert.That(c.RelayRtt, Is.EqualTo(120), "a PINGRESP times the relay's round trip");
            Assert.That(c.PingreqMs, Is.EqualTo(0));
            Assert.That(c.RttMs, Is.EqualTo(rig.Now), "... now");
            Assert.That(c.Rx, Is.Empty);
            rig.Clock.TicksUs += 300000;
            c.Rx.AddRange(RelayLimits.Pingresp);
            c.Parse();
            Assert.That(c.RelayRtt, Is.EqualTo(120), "a PINGRESP nobody asked for changes nothing");
            c.PingreqMs = rig.Now - 200;
            c.Rx.AddRange(RelayLimits.Pingresp);
            c.Parse();
            Assert.That(c.RelayRtt, Is.EqualTo(160), "the next sample is averaged with the last value (NetPing.smooth)");
        }

        // ---------------------------------------------------------------- the parser

        [Test]
        public void APacketIsReadOnceItIsWholeAndEachOneInAFrameIs()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            var heard = new List<string>();
            c.publishTap = (topic, payload, kept) => heard.Add(topic + "=" + Encoding.UTF8.GetString(payload) + (kept ? " kept" : ""));
            byte[] one = RelayLimits.Publish(R + "/lobby", Encoding.UTF8.GetBytes("{\"a\":1}"));
            for (int cut = 1; cut < one.Length; cut++)
            {
                heard.Clear();
                c.Rx.Clear();
                c.Rx.AddRange(Slice(one, 0, cut));
                c.Parse();
                Assert.That(heard, Is.Empty, "a packet cut after " + cut + " bytes waits for the rest");
                Assert.That(c.Rx.Count, Is.EqualTo(cut), "... and keeps what came");
                c.Rx.AddRange(Slice(one, cut, one.Length));
                c.Parse();
                Assert.That(heard, Is.EqualTo(new[] { R + "/lobby={\"a\":1}" }), "... and is read once it is whole");
                Assert.That(c.Rx, Is.Empty);
            }
            heard.Clear();
            c.Rx.AddRange(one);
            c.Rx.AddRange(RelayLimits.Publish(R + "/p/" + c.MyId, Encoding.UTF8.GetBytes("x"), kept: true));
            c.Rx.AddRange(new byte[] { 0x90, 0x03, 0x00, 0x01, 0x00 });              // a SUBACK: nothing to do
            c.Rx.AddRange(new byte[] { 0xB0, 0x02, 0x00, 0x01 });                    // an UNSUBACK
            c.Rx.AddRange(RelayLimits.Publish(R + "/lobby", new byte[0]));
            c.Parse();
            Assert.That(heard, Is.EqualTo(new[] { R + "/lobby={\"a\":1}", R + "/p/" + c.MyId + "=x kept", R + "/lobby=" }),
                "every packet of a message, in order; the relay's kept copy marked");
            Assert.That(c.Rx, Is.Empty);
            Assert.That(c.LastRxMs, Is.EqualTo(rig.Now), "any packet: the link is alive");
        }

        [Test]
        public void APublishsOddFormsAreReadAsGodotReadsThem()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            var heard = new List<(string topic, byte[] payload, bool kept)>();
            c.publishTap = (topic, payload, kept) => heard.Add((topic, payload, kept));
            // QoS 1 (its packet id skipped), a payload of MAX_MESSAGE (taken) and one byte more (dropped), a body too
            // short for its topic's length (skipped, the next packet read), a topic that is not UTF-8.
            byte[] t = Encoding.UTF8.GetBytes(R + "/lobby");
            var qos1 = new List<byte> { (byte)(t.Length >> 8), (byte)t.Length };
            qos1.AddRange(t);
            qos1.AddRange(new byte[] { 0x12, 0x34, 0x41, 0x42 });
            c.Rx.AddRange(Cloud.Packet(0x32, qos1.ToArray()));
            c.Rx.AddRange(RelayLimits.Publish(R + "/lobby", new byte[Cloud.MAX_MESSAGE]));
            c.Rx.AddRange(RelayLimits.Publish(R + "/lobby", new byte[Cloud.MAX_MESSAGE + 1]));
            c.Rx.AddRange(new byte[] { 0x30, 0x01, 0x00 });                         // a body of 1 byte
            c.Rx.AddRange(new byte[] { 0x30, 0x03, 0x00, 0x09, 0x41 });             // a topic longer than the body
            c.Rx.AddRange(Cloud.Packet(0x30, new byte[] { 0x00, 0x02, 0xC3, 0x28, 0x7A }));   // a topic that is not UTF-8
            c.Parse();
            Assert.That(heard.Count, Is.EqualTo(3), "QoS 1, MAX_MESSAGE and the broken topic; not the rest");
            Assert.That(heard[0].topic, Is.EqualTo(R + "/lobby"));
            Assert.That(heard[0].payload, Is.EqualTo(new byte[] { 0x41, 0x42 }), "a QoS 1 PUBLISH: its packet id is not payload");
            Assert.That(heard[1].payload.Length, Is.EqualTo(Cloud.MAX_MESSAGE), "MAX_MESSAGE bytes are taken, one more is not");
            Assert.That(heard[2].topic, Is.EqualTo(GStr.FromUtf8(new byte[] { 0xC3, 0x28 })), "the topic as get_string_from_utf8 reads it");
            Assert.That(heard[2].payload, Is.EqualTo(new byte[] { 0x7A }));
            Assert.That(c.Rx, Is.Empty);
        }

        [Test]
        public void ALengthThatDoesNotEndInFourBytesDropsEverything()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            c.Rx.AddRange(new byte[] { 0x30, 0x80 });
            c.Parse();
            Assert.That(c.Rx.Count, Is.EqualTo(2), "a length still coming waits");
            c.Rx.AddRange(new byte[] { 0x80, 0x80 });
            c.Parse();
            Assert.That(c.Rx.Count, Is.EqualTo(4), "... up to its fourth byte");
            c.Rx.AddRange(new byte[] { 0x80, 0x01, 0x30, 0x00 });
            c.Parse();
            Assert.That(c.Rx, Is.Empty, "a fifth length byte: malformed, everything is dropped");
        }

        /// net_security_unit.gd: a packet whose length says 300 kB (anyone can publish on the lobby topic) comes in
        /// pieces: it is dropped as it comes, never kept whole, and the next packet is read as usual.
        [Test]
        public void AnOversizedPacketIsDroppedAsItComes()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            var heard = new List<string>();
            c.publishTap = (topic, payload, kept) => heard.Add(topic + "=" + Encoding.UTF8.GetString(payload));
            c.Rx.AddRange(RelayLimits.Publish(R + "/lobby", new byte[0], sayLength: 300000));
            c.Parse();
            int most = 0;
            for (int i = 0; i < 3; i++)
            {
                c.Rx.AddRange(new byte[100000]);
                most = Math.Max(most, c.Rx.Count);
                c.Parse();
                most = Math.Max(most, c.Rx.Count);
            }
            c.Rx.AddRange(RelayLimits.Publish(R + "/lobby", Encoding.UTF8.GetBytes("{\"t\":\"hi\"}")));
            c.Parse();
            Assert.That(most, Is.LessThanOrEqualTo(100000 + 16), "at most a piece is kept");
            Assert.That(heard, Is.EqualTo(new[] { R + "/lobby={\"t\":\"hi\"}" }), "the next packet is read");
            Assert.That(c.RxSkip, Is.EqualTo(0));
            Assert.That(c.LastRxMs, Is.EqualTo(rig.Now));
        }

        // ---------------------------------------------------------------- relay_unit.gd _pace

        [Test]
        public void TheBurstStaysUnderTheRelaysRateAndAMatchIsNeverHeldBack()
        {
            // 400 packets at once (DELETE MY DATA with many friends), sent at 60 frames a second.
            double tokens = Cloud.SEND_BURST;
            long waiting = 400, last = 0, ms = 0;
            var perS = new Dictionary<long, long>();
            while (waiting > 0 && ms < 60000)
            {
                tokens = Cloud.PaceRefill(tokens, ms - last);
                last = ms;
                long n = 0;
                while (waiting > 0 && tokens >= 1.0)
                {
                    waiting--;
                    tokens -= 1.0;
                    n++;
                }
                perS[ms / 1000] = (perS.TryGetValue(ms / 1000, out long had) ? had : 0) + n;
                ms += 16;
            }
            long worst = 0;
            foreach (long v in perS.Values)
                worst = Math.Max(worst, v);
            Assert.That(waiting, Is.EqualTo(0), "the burst goes out");
            Assert.That(worst, Is.LessThanOrEqualTo(RelayLimits.RATE_PER_S), "the busiest second under the relay's limit");
            // A heavy match over the relay (a packet a frame at 60 frames a second) is never held back.
            tokens = Cloud.SEND_BURST;
            last = 0;
            int held = 0;
            for (int f = 0; f < 600; f++)
            {
                ms = f * 16;
                tokens = Cloud.PaceRefill(tokens, ms - last);
                last = ms;
                if (tokens >= 1.0)
                    tokens -= 1.0;
                else
                    held++;
            }
            Assert.That(held, Is.EqualTo(0), "a packet every frame (62 a second) is never held back");
            Assert.That(Cloud.SEND_BURST + Cloud.SEND_RATE, Is.LessThan(RelayLimits.RATE_PER_S), "the pace's worst second stays under RATE_PER_S");
            Assert.That(Cloud.PaceRefill(3.0, -50), Is.EqualTo(3.0), "time going back adds nothing");
        }

        /// The same burst on the wire: Flush every frame, 400 packets queued at once, the relay's seconds counted as
        /// the messages leave.
        [Test]
        public void TheWireCarriesTheBurstAtThePace()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            c.Ws = ws;
            c.Connected = true;
            for (int i = 0; i < 400; i++)
                c.OutQ.Add(Cloud.Packet(0x30, Cloud.Str(R + "/u/x" + i)));
            var perS = new Dictionary<long, long>();
            int seen = 0;
            for (long ms = 0; ms < 20000 && c.OutQ.Count > 0; ms += 16)
            {
                c.Flush(false, ms);
                for (; seen < ws.Sent.Count; seen++)
                    perS[ms / 1000] = (perS.TryGetValue(ms / 1000, out long had) ? had : 0) + Mqtt.Split(ws.Sent[seen]).Count;
            }
            Assert.That(c.OutQ, Is.Empty, "everything went");
            foreach (KeyValuePair<long, long> s in perS)
                Assert.That(s.Value, Is.LessThanOrEqualTo(Cloud.SEND_BURST + Cloud.SEND_RATE + 1), "second " + s.Key + " (with the probes)");
            Assert.That(ws.Sent.Count, Is.LessThanOrEqualTo(perS.Count * 63), "one WebSocket message a frame at most");
        }

        // ---------------------------------------------------------------- _flush

        [Test]
        public void AFramesPacketsLeaveAsOneMessageAndASubscribeEndsIt()
        {
            RelayRig rig = OnlineByConnack();
            Cloud c = rig.C;
            FakeWebSocketPeer ws = rig.Ws;
            int before = ws.Sent.Count;
            c.Publish(R + "/lobby", Encoding.UTF8.GetBytes("1"));
            c.Publish(R + "/lobby", Encoding.UTF8.GetBytes("2"));
            c.Subscribe(R + "/p/+");
            c.Publish(R + "/lobby", Encoding.UTF8.GetBytes("3"));
            Assert.That(ws.Sent.Count, Is.EqualTo(before), "nothing on the wire within the frame");
            Assert.That(c.FlushDue, Is.True, "a _flush is due");
            rig.Frame();
            Assert.That(ws.Sent.Count - before, Is.EqualTo(2), "two messages: the SUBSCRIBE ends the first");
            List<byte[]> first = Mqtt.Split(ws.Sent[before]);
            List<byte[]> second = Mqtt.Split(ws.Sent[before + 1]);
            Assert.That(first.Count, Is.EqualTo(3));
            Assert.That(first[2][0], Is.EqualTo(0x82));
            Assert.That(RelayLimits.TopicOf(second[0]), Is.EqualTo(R + "/lobby"));
            Assert.That(c.FlushDue, Is.False);
            Assert.That(c.OutQ, Is.Empty);
        }

        [Test]
        public void AMessageStopsAtFlushMaxForceSendsAllAndAClosedLinkDropsTheQueue()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            c.Ws = ws;
            for (int i = 0; i < 6; i++)
                c.OutQ.Add(Cloud.Packet(0x30, new byte[20000]));
            c.Flush(false, 0);
            Assert.That(ws.Sent.Count, Is.EqualTo(2), "FLUSH_MAX bytes a message (the packet that reaches it is the last)");
            Assert.That(Mqtt.Split(ws.Sent[0]).Count, Is.EqualTo(4));
            Assert.That(Mqtt.Split(ws.Sent[1]).Count, Is.EqualTo(2));
            Assert.That(c.OutTokens, Is.EqualTo(Cloud.SEND_BURST - 6), "a token each");
            // force: everything now, whatever the pace says
            c.OutTokens = -10.0;
            for (int i = 0; i < 50; i++)
                c.OutQ.Add(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            c.Flush(false, 0);
            Assert.That(ws.Sent.Count, Is.EqualTo(2), "no token: nothing goes");
            c.Flush(true, 0);
            Assert.That(ws.Sent.Count, Is.EqualTo(3), "force: all of them in one message");
            Assert.That(Mqtt.Split(ws.Sent[2]).Count, Is.EqualTo(50));
            Assert.That(c.WireN, Is.EqualTo(56));
            // the link closed: what waits is dropped
            c.OutQ.Add(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            ws.State = WsState.Closing;
            c.Flush();
            Assert.That(c.OutQ, Is.Empty);
            Assert.That(ws.Sent.Count, Is.EqualTo(3));
        }

        [Test]
        public void TheLinkClosesOnceTheQueueIsOutWhenTheByeWaitsForIt()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            c.Ws = ws;
            c.Connected = true;
            c.ByeAfterFlush = true;
            c.OutTokens = 2.0;
            for (int i = 0; i < 4; i++)
                c.OutQ.Add(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            c.OutQ.Add(new byte[] { 0xE0, 0x00 });
            c.Flush(false, 0);
            Assert.That(ws.Closes, Is.EqualTo(0), "the queue is not out yet");
            Assert.That(Mqtt.Split(ws.Sent[0]).Count, Is.EqualTo(2), "no PINGREQ rides with a goodbye");
            c.Flush(false, 1000);
            Assert.That(c.OutQ, Is.Empty);
            Assert.That(ws.Closes, Is.EqualTo(1), "the DISCONNECT out: the link closes");
            Assert.That(c.ByeAfterFlush, Is.False);
            List<byte[]> last = Mqtt.Split(ws.Sent[ws.Sent.Count - 1]);
            Assert.That(last[last.Count - 1], Is.EqualTo(new byte[] { 0xE0, 0x00 }));
        }

        [Test]
        public void TheQueueHoldsSendQueueMaxPackets()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            c.Ws = new FakeWebSocketPeer { State = WsState.Open };
            for (int i = 0; i < Cloud.SEND_QUEUE_MAX + 5; i++)
                c.SendPacket(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            Assert.That(c.OutQ.Count, Is.EqualTo(Cloud.SEND_QUEUE_MAX));
            c.Ws = null;
            c.OutQ.Clear();
            c.SendPacket(new byte[] { 0xC0, 0x00 });
            Assert.That(c.OutQ, Is.Empty, "no link: nothing waits");
        }

        // ---------------------------------------------------------------- relay_unit.gd _stall, the MQTT half

        [Test]
        public void ThePingreqRidesWithTheTrafficAndFindsAStall()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            c.Ws = ws;
            c.Connected = true;
            c.OutQ.Add(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            c.Flush(false, 5000);
            List<byte[]> m = Mqtt.Split(ws.Sent[0]);
            Assert.That(m.Count, Is.EqualTo(2), "the packet and a PINGREQ after it");
            Assert.That(Cloud.IsPingreq(m[1]), Is.True);
            Assert.That(c.PingreqMs == 5000 && c.ProbeMs == 5000 && c.ProbeN == 2 && c.WireN == 2, Is.True);
            c.OutQ.Add(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            c.Flush(false, 5300);
            Assert.That(Mqtt.Split(ws.Sent[1]).Count, Is.EqualTo(1), "one PINGREQ waits at a time");
            Assert.That(c.RelayStalled(5000 + Cloud.STALL_MS - 1), Is.False);
            Assert.That(c.RelayStalled(5000 + Cloud.STALL_MS), Is.True, "unanswered STALL_MS: the link stalls");
            c.OnPingresp(5100);
            Assert.That(c.PingreqMs == 0 && c.HeardN == 2 && c.RelayRtt == 100, Is.True, "the answer: all up to the PINGREQ is there");
            c.OutQ.Add(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            c.Flush(false, 5249);
            Assert.That(Mqtt.Split(ws.Sent[2]).Count, Is.EqualTo(1), "the next PINGREQ waits PROBE_MS");
            c.OutQ.Add(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            c.Flush(false, 5250);
            Assert.That(Mqtt.Split(ws.Sent[3]).Count, Is.EqualTo(2), "... and rides then");
            // not on a link the relay has not taken, never behind a SUBSCRIBE
            c.OnPingresp(5260);
            c.Connected = false;
            c.OutQ.Add(new byte[] { 0x30, 0x02, 0x00, 0x00 });
            c.Flush(false, 9000);
            Assert.That(Mqtt.Split(ws.Sent[4]).Count, Is.EqualTo(1), "no CONNACK yet: no PINGREQ");
            c.Connected = true;
            c.OutQ.Add(Cloud.Packet(0x82, new byte[] { 0, 1, 0, 1, 0x41, 0 }));
            c.Flush(false, 9000);
            Assert.That(Mqtt.Split(ws.Sent[5]).Count, Is.EqualTo(1), "a SUBSCRIBE ends its message: no PINGREQ behind it");
            // a PINGREQ of _send_ping's own counts as the probe
            c.SendPing(9001);
            c.Flush(false, 9001);
            Assert.That(c.ProbeN, Is.EqualTo(c.WireN));
        }

        [Test]
        public void AStallsLateAnswerCountsTheBacklogAsSentNow()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            c.PingreqMs = 1000;
            c.WireN = 50;
            c.HeardN = 10;
            c.ProbeN = 45;
            c.OutTokens = 25.0;
            c.OnPingresp(1000 + Cloud.STALL_MS);
            Assert.That(c.OutTokens, Is.EqualTo(Cloud.SEND_BURST - 40.0), "the 40 packets the relay just got at once count as sent now");
            Assert.That(c.HeardN, Is.EqualTo(45));
            c.PingreqMs = 3000;
            c.OutTokens = 25.0;
            c.WireN = 100;
            c.OnPingresp(3000 + Cloud.STALL_MS - 1);
            Assert.That(c.OutTokens, Is.EqualTo(25.0), "an answer within STALL_MS leaves the pace alone");
        }

        /// relay_unit.gd _stall_run: `up` ms each way, a network that holds everything from 2 s on for `stallMs` (both
        /// ways: what was sent meanwhile reaches the relay at once when it ends). The match's senders are a stand-in:
        /// a state every third frame and a voice frame after it, a "tk" event every sixth, all three dropped while the
        /// link stalls (their rule in cloud.gd), and a shot every 30th (never dropped). Returns the relay's packets per
        /// calendar second, what was dropped, the PINGREQs and the states after the stall.
        static (long worst, long drops, long probes, long after) StallRun(long stallMs, long up)
        {
            var c = new Cloud(new FakeNetFactory(), new FakeClock(), new MemoryFileStore(), null, new FakeServerLink(), new RecordingLog());
            var ws = new FakeWebSocketPeer { State = WsState.Open };
            c.Ws = ws;
            c.MyId = "a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1";
            c.Connected = true;
            long s0 = 2000, s1 = s0 + stallMs;
            var perS = new Dictionary<long, long>();
            var answers = new Queue<long>();
            long drops = 0, probes = 0, after = 0;
            int seen = 0;
            byte[] packet = Cloud.Packet(0x30, Cloud.Str(R + "/r/r"));
            for (int f = 0; f < 600; f++)
            {
                long now = f * 16;
                while (answers.Count > 0 && answers.Peek() <= now)
                {
                    answers.Dequeue();
                    c.OnPingresp(now);
                }
                bool stalled = c.RelayStalled(now);
                if (f % 3 == 0 || f % 3 == 1 || f % 6 == 2)
                {
                    if (stalled)
                        drops++;
                    else
                    {
                        c.OutQ.Add(packet);
                        if (f % 3 == 0 && now >= s1 + 2 * up)
                            after++;
                    }
                }
                if (f % 30 == 5)
                    c.OutQ.Add(packet);
                c.Flush(false, now);
                for (; seen < ws.Sent.Count; seen++)
                {
                    List<byte[]> msg = Mqtt.Split(ws.Sent[seen]);
                    long at = now + up;
                    if (at >= s0 && at < s1)
                        at = s1;                     // (held: it reaches the relay when the stall ends)
                    perS[at / 1000] = (perS.TryGetValue(at / 1000, out long had) ? had : 0) + msg.Count;
                    if (Cloud.IsPingreq(msg[msg.Count - 1]))
                    {
                        probes++;
                        long back = at + up;
                        if (back >= s0 && back < s1)
                            back = s1;
                        answers.Enqueue(back);
                    }
                }
            }
            long worst = 0;
            foreach (long v in perS.Values)
                worst = Math.Max(worst, v);
            return (worst, drops, probes, after);
        }

        [Test]
        public void AStalledLinksBacklogStaysUnderTheRelaysLimitAndAHealthyOneDropsNothing()
        {
            var ok = StallRun(0, 40);
            Assert.That(ok.drops, Is.EqualTo(0), "a healthy link: nothing dropped");
            Assert.That(ok.worst, Is.LessThanOrEqualTo(70), "... its busiest second");
            Assert.That(ok.probes, Is.LessThanOrEqualTo(10 * (1000 / Cloud.PROBE_MS) + 10), "... the PINGREQs in 9.6 s");
            var slow = StallRun(0, 400);
            Assert.That(slow.drops, Is.EqualTo(0), "a slow link (an 800 ms round trip) is not taken for a stalled one");
            foreach (long ms in new long[] { 3000, 6000 })
            {
                var r = StallRun(ms, 40);
                Assert.That(r.drops, Is.GreaterThan(0), ms + " ms stalled: the match's packets dropped meanwhile");
                Assert.That(r.worst, Is.LessThanOrEqualTo((long)(Cloud.SEND_BURST + Cloud.SEND_RATE)),
                    ms + " ms stalled: the relay's busiest second");
                Assert.That(r.worst, Is.LessThan(RelayLimits.RATE_PER_S));
                Assert.That(r.after, Is.GreaterThan(20), ms + " ms stalled: states flow again after it");
            }
        }

        // ---------------------------------------------------------------- the round trip the ping chip shows

        [Test]
        public void AChipsTapMeasuresAtOnceUnlessJustDone()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            c.Ws = new FakeWebSocketPeer { State = WsState.Open };
            c.WantRtt();
            Assert.That(c.RttWantMs, Is.EqualTo(rig.Now), "the chip on screen asks");
            Assert.That(c.OutQ, Is.Empty, "... and sends nothing itself (Process measures it: RTT_FRESH_MS)");
            c.WantRtt(true);
            Assert.That(c.OutQ, Is.Empty, "a tap before the relay took the phone: nothing");
            c.Connected = true;
            c.WantRtt(true);
            Assert.That(c.OutQ.Count, Is.EqualTo(1), "a tap: a PINGREQ at once");
            Assert.That(c.PingreqMs, Is.EqualTo(rig.Now));
            c.WantRtt(true);
            Assert.That(c.OutQ.Count, Is.EqualTo(1), "one waits: no other");
            c.PingreqMs = 0;
            c.RttMs = rig.Now - 5000;
            c.WantRtt(true);
            Assert.That(c.OutQ.Count, Is.EqualTo(1), "measured 5 s ago: not again");
            c.RttMs = rig.Now - 5001;
            c.WantRtt(true);
            Assert.That(c.OutQ.Count, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- the packets' ids

        [Test]
        public void PacketIdsCountFromOneAndWrapAfter65535()
        {
            var c = new RelayRig().C;
            Assert.That(c.NextPid(), Is.EqualTo(new byte[] { 0, 1 }));
            Assert.That(c.NextPid(), Is.EqualTo(new byte[] { 0, 2 }));
            c.Pid = 65534;
            Assert.That(c.NextPid(), Is.EqualTo(new byte[] { 0xFF, 0xFF }));
            Assert.That(c.NextPid(), Is.EqualTo(new byte[] { 0, 1 }), "never 0");
        }

        // ---------------------------------------------------------------- relay_unit.gd _junk_senders, _topics

        [Test]
        public void IdsAndRoomIdsAreTheirExactForm()
        {
            Assert.That(Cloud.IsIdText("0123456789abcdef0123456789abcdef"), Is.True, "a player id is 32 of 0-9 a-f");
            string a31 = new string('a', 31);
            foreach (string bad in new[] { "+" + a31, "-" + a31, "ABABABABABABABABABABABABABABABAB", a31 + "#", a31 + "/", a31 + " ",
                         a31 + "aa", a31, "0x" + new string('a', 30), "", null, "١" + a31 })
                Assert.That(Cloud.IsIdText(bad), Is.False, "not an id: " + bad);
            Assert.That(Cloud.IsRoomCode("123456") && Cloud.IsRoomCode("000000"), Is.True, "a room ID is 6 digits");
            foreach (string bad in new[] { "+12345", "-12345", " 12345", "12345", "1234567", "12345a", "1e5000", "12 456",
                         "١٢٣٤٥٦", "", null })
                Assert.That(Cloud.IsRoomCode(bad), Is.False, "not a room ID: " + bad);
        }

        [Test]
        public void CloudSendsNoTopicTheRelayRefusesAndEveryOneItTakes()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            c.Ws = new FakeWebSocketPeer { State = WsState.Open };
            c.Connected = true;
            rig.Log.Lines.Clear();
            c.Publish(R + "/u/#", new byte[] { 123 });
            c.Publish(R + "/c/+12345", new byte[] { 123 });
            c.Publish(R + "/p/+", new byte[0], true);
            c.Subscribe(R + "/c/+12345");
            c.Subscribe(R + "/u/a+");
            c.Unsubscribe(R + "/u/a#");
            Assert.That(c.OutQ, Is.Empty, "Cloud sends no topic the relay refuses");
            Assert.That(c.Subs.IsEmpty(), Is.True);
            Assert.That(rig.Log.Lines, Is.EqualTo(new[]
            {
                "warn: Cloud: not a topic the relay takes: " + R + "/u/#",
                "warn: Cloud: not a topic the relay takes: " + R + "/c/+12345",
                "warn: Cloud: not a topic the relay takes: " + R + "/p/+",
                "warn: Cloud: not a topic the relay takes: " + R + "/c/+12345",
                "warn: Cloud: not a topic the relay takes: " + R + "/u/a+",
            }), "push_warning's words (the unsubscribe says nothing)");
            string o = "0123456789abcdef0123456789abcdef";
            c.Publish(R + "/u/" + o, new byte[] { 123 });
            c.Subscribe(R + "/p/+");
            Assert.That(c.OutQ.Count, Is.EqualTo(2), "... and every one it takes");
            // a topic out of another phone's text is cut and escaped in the warning (c_escape of its first 80)
            rig.Log.Lines.Clear();
            c.Subscribe(R + "/u/\n" + new string('x', 100) + "#");
            Assert.That(rig.Log.Lines, Is.EqualTo(new[] { "warn: Cloud: not a topic the relay takes: " + GStr.CEscape(GStr.Left(R + "/u/\n" + new string('x', 100), 80)) }));
            // not connected: no PUBLISH at all (a SUBSCRIBE still waits in the queue for the CONNACK's own)
            c.Connected = false;
            c.OutQ.Clear();
            c.Publish(R + "/lobby", new byte[] { 1 });
            Assert.That(c.OutQ, Is.Empty, "no PUBLISH before the relay took the phone");
        }

        [Test]
        public void TheWaitingFiltersAreThisPhonesOwn()
        {
            string me = "0123456789abcdef0123456789abcdef";
            Assert.That(Cloud.WaitingFilters(me), Is.EqualTo(new[] { R + "/fr/" + me + "/+", R + "/fa/" + me + "/+", R + "/fm/" + me + "/+" }));
            foreach (string f in Cloud.WaitingFilters(me))
            {
                Assert.That(Cloud.OkTopic(f, true), Is.True, f + " as a filter");
                Assert.That(Cloud.OkTopic(f), Is.False, f + " only as a filter");
            }
        }

        [Test]
        public void TheTopicRuleIsTheRelays()
        {
            string o = "0123456789abcdef0123456789abcdef";
            // (topic, as a topic, as a filter): relay_unit.gd _junk_senders' cases, as server/relay mqtt.js okTopic
            // answers them (THE NODE CHECK asks it again: CloudMqttNodeTests)
            var cases = new (string t, bool topic, bool filter)[]
            {
                (R + "/lobby", true, true), (R + "/u/" + o, true, true), (R + "/u/#", false, true), (R + "/u/+", false, true),
                (R + "/c/+12345", false, false), (R + "/c/12#456", false, false), (R + "/p/+", false, true),
                (R + "/fr/" + o + "/+", false, true), (R + "/+/" + o, false, true), (R + "/#", false, true), (R + "/a/#/b", false, false),
                (R + "/a/b#", false, false), (R + "/a+/b", false, false), (R + "/a/++", false, false), ("lonewolfarena/v2/lobby", false, false),
                ("lonewolfarena/v1", false, false), (R + "/", true, true), (R + "//x", true, true), (R + "/" + new string('x', 200), false, false),
                (R + "/" + new string('x', 183), true, true), ("x/" + R, false, false), (R + "/u/a b", true, true),
                (R + "/u/a\0b", false, false), (R + "/" + new string('é', 183), true, true), (R + "/" + new string('é', 184), false, false),
                (R + "/+", false, true), (R + "/#/", false, false), (null, false, false),
            };
            foreach (var k in cases)
            {
                Assert.That(Cloud.OkTopic(k.t), Is.EqualTo(k.topic), "as a topic: " + k.t);
                Assert.That(Cloud.OkTopic(k.t, true), Is.EqualTo(k.filter), "as a filter: " + k.t);
            }
        }

        [Test]
        public void MaxSubsAtMostAndOnlyWhileTheLinkIsOpen()
        {
            var rig = new RelayRig();
            Cloud c = rig.C;
            rig.Log.Lines.Clear();
            c.Subscribe(R + "/lobby");
            Assert.That(c.Subs.IsEmpty(), Is.True, "no link: nothing counted");
            c.Ws = new FakeWebSocketPeer { State = WsState.Open };
            for (int i = 0; i < Cloud.MAX_SUBS; i++)
                c.Subscribe(R + "/r/" + i);
            Assert.That(c.Subs.Count, Is.EqualTo(Cloud.MAX_SUBS));
            Assert.That(c.OutQ.Count, Is.EqualTo(Cloud.MAX_SUBS));
            c.Subscribe(R + "/r/x");
            Assert.That(c.OutQ.Count, Is.EqualTo(Cloud.MAX_SUBS), "one more would cut the link: not sent");
            Assert.That(rig.Log.Lines, Is.EqualTo(new[] { "warn: Cloud: no more than 40 subscriptions on the relay: " + R + "/r/x is not listened to" }));
            c.Subscribe(R + "/r/7");
            Assert.That(c.OutQ.Count, Is.EqualTo(Cloud.MAX_SUBS + 1), "one held already: asked again");
            c.Unsubscribe(R + "/r/7");
            Assert.That(c.Subs.Count, Is.EqualTo(Cloud.MAX_SUBS - 1));
            c.Subscribe(R + "/r/x");
            Assert.That(c.Subs.Has(R + "/r/x"), Is.True, "room for one again");
        }

        // ---------------------------------------------------------------- _on_connack: a new link asks for everything again

        [Test]
        public void ANewLinkAsksForEverythingItListensTo()
        {
            int roomsTold = 0;
            var started = new List<bool>();
            RelayRig rig = OnlineByConnack(c =>
            {
                c.DirWants["online"] = true;
                c.RoomsWants["check"] = true;
                c.Room = "r0123456789abcdef";
                c.ResumeEmit = true;
                c.IsHost = true;
                c.Grp["gid"] = "cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd";
                c.GrpBeatT = 2.5;                    // (_grp.beat_t: the Cloud's field)
                c.RoomCode = "123456";
                c.GvTopic = R + "/g/cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd/v";
                c.CardT = 99.0;
                c.RoomsChanged += () => roomsTold++;
                c.SessionStarted += host => started.Add(host);
            });
            Cloud cl = rig.C;
            List<string> subs = Subscribed(rig);
            foreach (string f in new[] { R + "/p/+", R + "/r/r0123456789abcdef", R + "/g/cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd", R + "/c/123456",
                                         R + "/g/cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd/v" })
                Assert.That(subs, Does.Contain(f), "listened to again: " + f);
            Assert.That(roomsTold, Is.EqualTo(1), "the open room list is told once (menus_unit.gd)");
            Assert.That(started, Is.EqualTo(new[] { true }), "a session from the file starts once the relay is up, deferred");
            Assert.That(cl.ResumeEmit, Is.False);
            // (the CONNACK sets beat_t to 0.0, so the group hears this phone again at once: _tick_group sends the beat in
            // that frame and the next one is a beat away)
            bool beat = false;
            foreach (byte[] p in rig.Packets())
                beat |= (p[0] & 0xF0) == 0x30 && RelayLimits.TopicOf(p) == R + "/g/cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd";
            Assert.That(beat, Is.True, "the group hears this phone again at once");
            Assert.That(cl.GrpBeatT, Is.GreaterThan(Cloud.GROUP_BEAT_S - 0.1), "... and its next beat is a beat away");
            Assert.That(cl.GvTopic, Is.EqualTo(R + "/g/cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd/v"),
                "the voice topic is listened to again: forgotten at the CONNACK, asked for in the same frame (_sync_group_voice: "
                + "the speaker on ALL, Godot's default)");
            Assert.That(cl.CardT, Is.LessThanOrEqualTo(0.0), "a card never published this run is due at once (it was 99 s off)");
            Assert.That(cl.UpMs, Is.GreaterThan(0));
            Assert.That(cl.WantMs, Is.EqualTo(-1));
        }

        [Test]
        public void TheSessionStartedFromTheFileIsToldInTheNextFrame()
        {
            var rig = new RelayRig();
            FakeWebSocketPeer ws = rig.Open();
            var started = new List<bool>();
            rig.C.ResumeEmit = true;
            rig.C.IsHost = false;
            rig.C.SessionStarted += host => started.Add(host);
            ws.Arrive(RelayLimits.ConnackOk);
            rig.Frame();
            Assert.That(started, Is.Empty, "call_deferred: not within the CONNACK's frame");
            rig.C.IsHost = true;
            rig.Frame();
            Assert.That(started, Is.EqualTo(new[] { false }), "is_host as it was when the CONNACK came");
        }

        [Test]
        public void AnAwayCodeIsListenedToOnlyWithoutARoomOfItsOwn()
        {
            RelayRig rig = OnlineByConnack(c => c.RoomCode = "");
            foreach (string f in Subscribed(rig))
                Assert.That(f, Does.Not.StartWith(R + "/c/"), "no room, no away code (social STEP 3): no c/ filter");
        }

        // ---------------------------------------------------------------- _on_publish

        [Test]
        public void WhatTheRelayHandsOverReachesOnPublishAsItCame()
        {
            RelayRig rig = OnlineByConnack();
            var heard = new List<string>();
            rig.C.publishTap = (topic, payload, kept) => heard.Add(topic + (kept ? " kept" : ""));
            string me = rig.C.MyId;
            foreach (string t in new[] { "/p/" + me, "/rm/" + me, "/mm/g4", "/gc/48", "/mm/seek", "/mm/t2", "/fm/" + me + "/x", "/fr/" + me + "/x",
                         "/fa/" + me + "/x", "/lobby", "/u/" + me, "/r/x", "/g/x", "/c/123456", "/zz" })
                rig.Ws.Arrive(RelayLimits.Publish(R + t, Encoding.UTF8.GetBytes("not json"), t == "/p/" + me));
            rig.Frame();
            Assert.That(heard.Count, Is.EqualTo(15), "every one, whatever its section");
            Assert.That(heard[0], Is.EqualTo(R + "/p/" + me + " kept"));
            Assert.That(rig.C.Connected, Is.True, "text that is not JSON breaks nothing");
        }

        static byte[] Slice(byte[] b, int from, int to)
        {
            var output = new byte[to - from];
            Buffer.BlockCopy(b, from, output, 0, output.Length);
            return output;
        }
    }
}
