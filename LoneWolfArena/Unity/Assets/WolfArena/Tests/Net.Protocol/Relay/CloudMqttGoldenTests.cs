// Relay lane, STEP 2d: Cloud.Mqtt and NetPing held to Godot's own answers, Goldens/Relay/relay_mqtt.txt
// (make_relay_mqtt.gd, Godot 4.7.2 at the pin 19eeff1): the bytes of every packet the phone makes for fixed inputs,
// the pace's exact doubles, scripted runs of _flush (its WebSocket messages, the pace, the PINGREQ that rides with the
// traffic, its answer) and of the parser (streams whole, cut, oversized, malformed), the topic rule, the ids and room
// IDs, the waiting filters, and NetPing. Godot's runs use a Cloud whose _wire_open, _send_packet, _wire and
// _on_publish are the test's (relay_unit.gd's WireSpy): here the wire is a FakeWebSocketPeer, the packets go into
// OutQ as the spy's _send_packet puts them, and publishTap sees what _on_publish is handed. [Category("Golden")]: plain
// .NET and files under Goldens/ only (core's IL2CPP golden runner runs this suite on the phone, in de-DE: PLAN 3.6).
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    [Category("Golden")]
    public sealed class CloudMqttGoldenTests
    {
        static readonly string R = Cloud.ROOT;
        const string ID = "0123456789abcdef0123456789abcdef";

        /// A Cloud on an open fake WebSocket, as Godot's spy (its wire open, nothing logged in).
        static Cloud Spy(out FakeWebSocketPeer ws)
        {
            ws = new FakeWebSocketPeer { State = WsState.Open };
            var c = new Cloud(new FakeNetFactory(), new FakeClock(), new MemoryFileStore(), null, new FakeServerLink(), new RecordingLog());
            c.Ws = ws;
            return c;
        }

        static string Hex(byte[] b) => RelayGolden.HexOf(b);

        static string Joined(List<byte[]> q)
        {
            var parts = new List<string>();
            foreach (byte[] p in q)
                parts.Add(Hex(p));
            return string.Join(",", parts);
        }

        static double Le(string hex) => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(RelayGolden.Hex(hex)));

        static string Le(double x)
        {
            var b = new byte[8];
            BinaryPrimitives.WriteInt64LittleEndian(b, BitConverter.DoubleToInt64Bits(x));
            return Hex(b);
        }

        static string Sha(byte[] b)
        {
            if (b.Length == 0)
                return "";
            using (SHA256 sha = SHA256.Create())
                return Hex(sha.ComputeHash(b));
        }

        static int Int(GoldenLine c, string field) => (int)RelayGolden.Long(c, field);

        // ---------------------------------------------------------------- the packets

        [Test]
        public void StringsPacketLengthsAndConnectsAreGodotsBytes()
        {
            foreach (GoldenLine c in RelayGolden.MqttCases("str"))
                Assert.That(Hex(Cloud.Str(RelayGolden.TextOf(c, "text_hex"))), Is.EqualTo(c.Get("bytes_hex")), c.ToString());
            foreach (GoldenLine c in RelayGolden.MqttCases("packet"))
            {
                int n = Int(c, "body_len");
                byte[] p = Cloud.Packet(RelayGolden.Long(c, "header"), new byte[n]);
                Assert.That(p.Length, Is.EqualTo(Int(c, "size")), "packet of " + n);
                var head = new byte[p.Length - n];
                Buffer.BlockCopy(p, 0, head, 0, head.Length);
                Assert.That(Hex(head), Is.EqualTo(c.Get("head_hex")), "packet of " + n);
            }
            foreach (GoldenLine c in RelayGolden.MqttCases("connect"))
                Assert.That(Hex(Cloud.ConnectPacket(c.Get("client"), c.Get("user"), c.Get("password"))), Is.EqualTo(c.Get("hex")), c.Get("client"));
        }

        [Test]
        public void PublishesAreGodotsBytesAndOnlyWhereGodotSendsThem()
        {
            Cloud c = Spy(out _);
            foreach (GoldenLine k in RelayGolden.MqttCases("publish"))
            {
                c.Connected = RelayGolden.Bool(k, "connected");
                c.OutQ.Clear();
                c.Publish(RelayGolden.TextOf(k, "topic_hex"), RelayGolden.Hex(k.Get("payload_hex")), RelayGolden.Bool(k, "retain"));
                Assert.That(Joined(c.OutQ), Is.EqualTo(k.Get("packets_hex")), RelayGolden.TextOf(k, "topic_hex") + " connected " + k.Get("connected"));
            }
            c.Connected = true;
            foreach (GoldenLine k in RelayGolden.MqttCases("publish_json"))
            {
                c.OutQ.Clear();
                c.PublishJson(R + "/lobby", JsonCase(k.Get("name")));
                Assert.That(Joined(c.OutQ), Is.EqualTo(k.Get("packets_hex")), "publish_json " + k.Get("name"));
            }
        }

        /// make_relay_mqtt.gd's _json_case.
        static GDict JsonCase(string name)
        {
            if (name != "hi")
                return new GDict();
            var inner = new GDict { ["z"] = 1L, ["a"] = 2L };
            return new GDict
            {
                ["t"] = "hi", ["n"] = 3L, ["f"] = 0.5, ["s"] = "é\U0001F600",
                ["a"] = new List<object> { 1L, "x", true, null }, ["d"] = inner,
            };
        }

        [Test]
        public void SubscribesUnsubscribesAndPacketIdsAreGodots()
        {
            Cloud c = Spy(out _);
            foreach (string kind in new[] { "subscribe", "unsubscribe" })
            {
                foreach (GoldenLine k in RelayGolden.MqttCases(kind))
                {
                    string topic = RelayGolden.TextOf(k, "topic_hex");
                    Assert.That(c.Pid, Is.EqualTo(RelayGolden.Long(k, "pid_before")), kind + " " + topic);
                    c.OutQ.Clear();
                    if (kind == "subscribe")
                        c.Subscribe(topic);
                    else
                        c.Unsubscribe(topic);
                    Assert.That(Joined(c.OutQ), Is.EqualTo(k.Get("packets_hex")), kind + " " + topic);
                    Assert.That(c.Pid, Is.EqualTo(RelayGolden.Long(k, "pid_after")), kind + " " + topic);
                }
            }
            foreach (GoldenLine k in RelayGolden.MqttCases("next_pid"))
            {
                c.Pid = RelayGolden.Long(k, "start");
                Assert.That(Hex(c.NextPid()), Is.EqualTo(k.Get("hex")), "next_pid from " + k.Get("start"));
                Assert.That(c.Pid, Is.EqualTo(RelayGolden.Long(k, "after")));
            }
        }

        // ---------------------------------------------------------------- the pace, the topic rule, ids, filters

        [Test]
        public void ThePacesDoublesAreGodotsBitForBit()
        {
            foreach (GoldenLine k in RelayGolden.MqttCases("pace_refill"))
                Assert.That(Le(Cloud.PaceRefill(Le(k.Get("tokens_le")), RelayGolden.Long(k, "elapsed"))), Is.EqualTo(k.Get("result_le")),
                    "pace_refill(" + Le(k.Get("tokens_le")).ToString("R", CultureInfo.InvariantCulture) + ", " + k.Get("elapsed") + ")");
        }

        [Test]
        public void TheTopicRuleIdsRoomIdsAndWaitingFiltersAreGodots()
        {
            foreach (GoldenLine k in RelayGolden.MqttCases("ok_topic"))
            {
                string t = RelayGolden.TextOf(k, "topic_hex");
                Assert.That(Cloud.OkTopic(t), Is.EqualTo(RelayGolden.Bool(k, "topic")), "as a topic: " + t);
                Assert.That(Cloud.OkTopic(t, true), Is.EqualTo(RelayGolden.Bool(k, "filter")), "as a filter: " + t);
                Assert.That(k.Get("mock_topic") == k.Get("topic") && k.Get("mock_filter") == k.Get("filter"), Is.True,
                    "the checks' relay (tests/mqtt_mock.gd) agrees: " + t);
            }
            foreach (GoldenLine k in RelayGolden.MqttCases("is_id_text"))
                Assert.That(Cloud.IsIdText(RelayGolden.TextOf(k, "text_hex")), Is.EqualTo(RelayGolden.Bool(k, "ok")), RelayGolden.TextOf(k, "text_hex"));
            foreach (GoldenLine k in RelayGolden.MqttCases("is_room_code"))
                Assert.That(Cloud.IsRoomCode(RelayGolden.TextOf(k, "text_hex")), Is.EqualTo(RelayGolden.Bool(k, "ok")), RelayGolden.TextOf(k, "text_hex"));
            foreach (GoldenLine k in RelayGolden.MqttCases("waiting"))
                Assert.That(Cloud.WaitingFilters(k.Get("id")), Is.EqualTo(new[] { k.Get("f1"), k.Get("f2"), k.Get("f3") }));
        }

        // ---------------------------------------------------------------- _flush, scripted

        /// A packet of make_relay_mqtt.gd's step language (_kind_packet).
        static byte[] KindPacket(string kind)
        {
            switch (kind[0])
            {
                case 'p':
                    byte[] t = Cloud.Str(R + "/r/x");
                    var body = new byte[t.Length + int.Parse(kind.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture)];
                    Buffer.BlockCopy(t, 0, body, 0, t.Length);
                    return Cloud.Packet(0x30, body);
                case 's':
                    var sub = new List<byte> { 0, 1 };
                    sub.AddRange(Cloud.Str(R + "/lobby"));
                    sub.Add(0);
                    return Cloud.Packet(0x82, sub.ToArray());
                case 'i':
                    return new byte[] { 0xC0, 0x00 };
                case 'd':
                    return new byte[] { 0xE0, 0x00 };
            }
            Assert.Fail("no packet kind " + kind);
            return null;
        }

        static long Arg(string step) => long.Parse(step.Substring(1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

        [Test]
        public void FlushRunsPutGodotsMessagesOnTheWireAtGodotsPace()
        {
            List<GoldenLine> steps = RelayGolden.MqttCases("step");
            int at = 0, runs = 0;
            foreach (GoldenLine run in RelayGolden.MqttCases("flush_run"))
            {
                runs++;
                string name = run.Get("name");
                Cloud c = Spy(out FakeWebSocketPeer ws);
                string[] script = run.Get("steps").Split(';');
                for (int n = 0; n < script.Length; n++)
                {
                    string st = script[n];
                    int before = ws.Sent.Count;
                    switch (st[0])
                    {
                        case 'o':
                            ws.State = st == "o1" ? WsState.Open : WsState.Closed;
                            break;
                        case 'c':
                            c.Connected = st == "c1";
                            break;
                        case 't':
                            c.OutTokens = double.Parse(st.Substring(1), NumberStyles.Float, CultureInfo.InvariantCulture);
                            break;
                        case 'b':
                            c.ByeAfterFlush = st == "b1";
                            break;
                        case 'q':
                            int x = st.LastIndexOf('x');
                            byte[] p = KindPacket(st.Substring(1, x - 1));
                            int count = int.Parse(st.Substring(x + 1), NumberStyles.None, CultureInfo.InvariantCulture);
                            for (int i = 0; i < count; i++)
                                c.OutQ.Add(p);
                            break;
                        case 'f':
                        case 'F':
                            c.Flush(st[0] == 'F', Arg(st));
                            break;
                        case 'a':
                            c.OnPingresp(Arg(st));
                            break;
                        case 'g':
                            c.SendPing(Arg(st));
                            break;
                        default:
                            Assert.Fail(name + ": no step " + st);
                            break;
                    }
                    if ("fFag".IndexOf(st[0]) < 0)
                        continue;
                    GoldenLine k = steps[at++];
                    string what = name + " step " + n + " (" + st + ")";
                    Assert.That(k.Get("name") + "/" + k.Get("step") + "/" + k.Get("do"), Is.EqualTo(name + "/" + n + "/" + st), "the golden's order");
                    var counts = new List<string>();
                    var sizes = new List<string>();
                    var lasts = new List<string>();
                    var all = new List<byte>();
                    for (int m = before; m < ws.Sent.Count; m++)
                    {
                        List<byte[]> packets = Mqtt.Split(ws.Sent[m]);
                        counts.Add(packets.Count.ToString(CultureInfo.InvariantCulture));
                        sizes.Add(ws.Sent[m].Length.ToString(CultureInfo.InvariantCulture));
                        lasts.Add(packets.Count > 0 && Cloud.IsPingreq(packets[packets.Count - 1]) ? "1" : "0");
                        all.AddRange(ws.Sent[m]);
                    }
                    Assert.That(ws.Sent.Count - before, Is.EqualTo(Int(k, "msgs")), what + ": messages");
                    Assert.That(string.Join(",", counts), Is.EqualTo(k.Get("packets")), what + ": packets");
                    Assert.That(string.Join(",", sizes), Is.EqualTo(k.Get("sizes")), what + ": sizes");
                    Assert.That(string.Join(",", lasts), Is.EqualTo(k.Get("pingreq_last")), what + ": PINGREQ last");
                    Assert.That(Sha(all.ToArray()), Is.EqualTo(k.Get("sha")), what + ": the bytes");
                    Assert.That(Le(c.OutTokens), Is.EqualTo(k.Get("tokens_le")), what + ": _out_tokens " + c.OutTokens.ToString("R", CultureInfo.InvariantCulture));
                    Assert.That(new[] { c.OutMs, c.WireN, c.ProbeN, c.HeardN, c.PingreqMs, c.ProbeMs, c.OutQ.Count, c.RelayRtt },
                        Is.EqualTo(new[] { RelayGolden.Long(k, "out_ms"), RelayGolden.Long(k, "wire_n"), RelayGolden.Long(k, "probe_n"),
                            RelayGolden.Long(k, "heard_n"), RelayGolden.Long(k, "pingreq_ms"), RelayGolden.Long(k, "probe_ms"),
                            RelayGolden.Long(k, "left"), RelayGolden.Long(k, "rtt") }),
                        what + ": out_ms, wire_n, probe_n, heard_n, pingreq_ms, probe_ms, left, rtt");
                    Assert.That(c.ByeAfterFlush, Is.EqualTo(RelayGolden.Bool(k, "bye")), what + ": bye");
                    if (st[0] == 'f' && k.Get("bye") == "false" && run.Get("steps").Contains("b1"))
                        Assert.That(ws.Closes, Is.EqualTo(c.OutQ.Count == 0 ? 1 : 0), what + ": the link closed once the queue was out");
                }
            }
            Assert.That(at, Is.EqualTo(steps.Count), "every step line replayed");
            Assert.That(runs, Is.GreaterThanOrEqualTo(10));
        }

        // ---------------------------------------------------------------- _parse, scripted

        /// A chunk of make_relay_mqtt.gd's PARSE_RUNS as bytes (its _chunk_bytes).
        static byte[] ChunkBytes(string chunk)
        {
            string t = Hex(Cloud.Str(R + "/lobby"));
            string p = Hex(Cloud.Str(R + "/p/" + ID));
            var output = new List<byte>();
            foreach (string part in chunk.Split('+'))
            {
                if (part[0] == 'z')
                    output.AddRange(new byte[int.Parse(part.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture)]);
                else
                {
                    string hex = part.Substring(1).Replace(" ", "").Replace("{T}", t).Replace("{P}", p);
                    hex = hex.Replace("{L1}", (t.Length / 2 + 7).ToString("x2", CultureInfo.InvariantCulture))
                        .Replace("{L2}", (p.Length / 2 + 1).ToString("x2", CultureInfo.InvariantCulture));
                    output.AddRange(RelayGolden.Hex(hex));
                }
            }
            return output.ToArray();
        }

        [Test]
        public void ParseRunsHandOnWhatGodotHandsOnAndKeepWhatGodotKeeps()
        {
            Cloud c = null;
            string name = null;
            var heard = new List<string>();
            int lines = 0;
            foreach (GoldenLine k in RelayGolden.MqttCases("parse"))
            {
                if (k.Get("name") != name)
                {
                    name = k.Get("name");
                    c = Spy(out _);
                    c.publishTap = (topic, payload, kept) =>
                        heard.Add(Hex(GStr.Utf8(topic)) + "/" + payload.Length.ToString(CultureInfo.InvariantCulture) + "/"
                                  + (Sha(payload).Length > 0 ? Sha(payload).Substring(0, 16) : "") + "/" + (kept ? "1" : "0"));
                }
                heard.Clear();
                c.Rx.AddRange(ChunkBytes(k.Get("chunk")));
                c.Parse();
                string what = name + " step " + k.Get("step") + " (" + k.Get("chunk") + ")";
                Assert.That(string.Join(",", heard), Is.EqualTo(k.Get("heard")), what + ": what reached _on_publish");
                Assert.That(c.Rx.Count, Is.EqualTo(Int(k, "rx")), what + ": _rx");
                Assert.That(c.RxSkip, Is.EqualTo(RelayGolden.Long(k, "skip")), what + ": _rx_skip");
                lines++;
            }
            Assert.That(lines, Is.GreaterThanOrEqualTo(30));
        }

        // ---------------------------------------------------------------- NetPing

        static string Le(GColor col)
        {
            var b = new byte[16];
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(0), BitConverter.SingleToInt32Bits(col.r));
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), BitConverter.SingleToInt32Bits(col.g));
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8), BitConverter.SingleToInt32Bits(col.b));
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(12), BitConverter.SingleToInt32Bits(col.a));
            return Hex(b);
        }

        [Test]
        public void NetPingIsGodots()
        {
            // (where the first game turned yellow and red, this one takes the two tones of its own table of colours: Tones)
            const string YELLOW = "0000803fcdcc4c3fcdcc4c3e0000803f", RED = "3333733f9a99993e8fc2753e0000803f";
            foreach (GoldenLine k in RelayGolden.MqttCases("net_ping"))
            {
                long ms = RelayGolden.Long(k, "ms");
                string godots = k.Get("color_le");
                string ours = godots == YELLOW ? Le(NetPing.YELLOW) : godots == RED ? Le(NetPing.RED) : godots;
                Assert.That(Le(NetPing.Color(ms)), Is.EqualTo(ours), "color(" + ms + ")");
                Assert.That(NetPing.Bars(ms), Is.EqualTo(RelayGolden.Long(k, "bars")), "bars(" + ms + ")");
                Assert.That(NetPing.Label(ms), Is.EqualTo(k.Get("label")), "label(" + ms + ")");
            }
            foreach (GoldenLine k in RelayGolden.MqttCases("smooth"))
                Assert.That(NetPing.Smooth(RelayGolden.Long(k, "prev"), RelayGolden.Long(k, "sample")), Is.EqualTo(RelayGolden.Long(k, "out")),
                    "smooth(" + k.Get("prev") + ", " + k.Get("sample") + ")");
            foreach (GoldenLine k in RelayGolden.MqttCases("match_ms"))
                Assert.That(NetPing.MatchMs(RelayGolden.Long(k, "peer"), RelayGolden.Long(k, "relay"), RelayGolden.Bool(k, "connected")),
                    Is.EqualTo(RelayGolden.Long(k, "out")));
        }
    }
}
