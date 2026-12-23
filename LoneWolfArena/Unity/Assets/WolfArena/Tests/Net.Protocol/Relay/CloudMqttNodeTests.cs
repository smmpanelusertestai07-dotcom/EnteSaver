// Relay lane, STEP 2d: THE NODE CHECK grows (PLAN 7 kind 8): a whole session of this code given to the relay's own
// code. Two phones (golden TEST KEYS 1 and 2: no account ever uses them) run frame by frame on FakeWebSocketPeers and
// one clock: they log in, ask for what they listen to, phone A publishes in the lobby, its card and a friend request
// (both retained), an inbox message to B and a burst of 300 more (the pace), B asks for the cards again (the relay's
// kept copy), A subscribes and unsubscribes the room cards and leaves (StopLobby: its UNSUBSCRIBE, the DISCONNECT).
// While they run, a stand-in answers what the phones wait for as the relay does, at once: a CONNACK 0 for each
// CONNECT, a PINGRESP for each PINGREQ (so the PINGREQ rides with the traffic every PROBE_MS, as on a live link).
// Every WebSocket message each phone sent, with the time it left, is Goldens/Relay/from_unity/relay_session.txt
// (CloudMqttSessionMaker, WA_MAKE_GOLDENS=relay); with them the topic cases of relay_mqtt.txt.
// Goldens/Relay/check_relay_mqtt.mjs (node 22, no npm install, no network) gives the messages, in order and on the
// relay's clock set to their times, to hub.js's Hub on the relay's own test stand-ins (server/relay/test/fakes.mjs:
// its storage on node:sqlite, its sockets) with the two golden keys as the accounts, and asks mqtt.js's okTopic about
// the topic cases: from_unity/relay_session_node.txt. Held here: the relay took both logins and every filter, answered
// every SUBSCRIBE, UNSUBSCRIBE and PINGREQ, cut no link (RATE_PER_S, a bad packet, MAX_SUBS) but A's at its
// DISCONNECT, passed every PUBLISH on to the phone listening and kept the retained ones; what it sent each phone,
// read by this code's parser, is what the other phone said; the topic rule is the relay's but for one case (below).
// The node check's answers are for exactly the committed session: check_relay_mqtt.mjs writes the SHA-256 of the
// session file it read (session_sha256), held to from_unity/relay_session.txt's bytes here. [Category("Golden")]: plain
// .NET and files under Goldens/ only (core's IL2CPP golden runner runs this suite on the phone, in de-DE: PLAN 3.6);
// CloudMqttSessionMaker, which writes into Goldens/, is not one.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol.Tests.Relay
{
    /// The session of THE NODE CHECK, as this code makes it now.
    internal static class NodeSession
    {
        internal const string SessionFile = "relay_session.txt";
        internal const string NodeFile = "relay_session_node.txt";
        internal const int Burst = 300;
        static readonly string R = Cloud.ROOT;

        /// One phone: its Cloud on its own fakes (the clock is the session's).
        internal sealed class Phone
        {
            internal readonly string Name;
            internal readonly FakeNetFactory Net = new FakeNetFactory();
            internal readonly Cloud C;
            internal int Seen;          // its messages already in the session

            internal Phone(string name, int key, FakeClock clock)
            {
                Name = name;
                C = new Cloud(Net, clock, new MemoryFileStore(), null, new FakeServerLink { HelloOk = true }, new RecordingLog());
                C.randf = () => 0.5;
                C.UseKey(RelayGolden.Key(key));
            }

            internal FakeWebSocketPeer Ws => Net.Last;
        }

        /// What A publishes, in order: its lobby announce, its card (retained), an inbox message to B, a friend
        /// request to B (retained), then the burst to B's inbox.
        internal static List<(string topic, string payload, bool retain)> Published(string a, string b)
        {
            var list = new List<(string, string, bool)>
            {
                (R + "/lobby", GodotJson.Stringify(new GDict { ["t"] = "hi", ["id"] = a, ["name"] = "NODE CHECK" }), false),
                (R + "/p/" + a, GodotJson.Stringify(new GDict { ["t"] = "card", ["id"] = a, ["name"] = "NODE CHECK" }), true),
                (R + "/u/" + b, GodotJson.Stringify(new GDict { ["t"] = "inv", ["from"] = a }), false),
                (R + "/fr/" + b + "/" + a, GodotJson.Stringify(new GDict { ["t"] = "frq", ["from"] = a, ["name"] = "NODE CHECK" }), true),
            };
            for (int i = 0; i < Burst; i++)
                list.Add((R + "/u/" + b, "n" + i.ToString(CultureInfo.InvariantCulture), false));
            return list;
        }

        /// The session's lines (relay_session.txt without its header).
        internal static List<string> Make()
        {
            Services.Reset();
            CarryOver.ResetForTests();
            try
            {
                return Run();
            }
            finally
            {
                Services.Reset();
                CarryOver.ResetForTests();
            }
        }

        static List<string> Run()
        {
            var clock = new FakeClock { TicksUs = 1000L * 1000 * 1000 };
            long ticks0 = clock.TicksUs;
            long unix0 = clock.UnixMs;
            var a = new Phone("A", 1, clock);
            var b = new Phone("B", 2, clock);
            var lines = new List<string>
            {
                "phone\tname=A\tkey=1\tid=" + a.C.MyId,
                "phone\tname=B\tkey=2\tid=" + b.C.MyId,
            };
            // The phone's new messages into the session, at the clock's time; what the relay answers at once (a
            // CONNACK 0, a PINGRESP) arrives for the phone's next frame. Nothing after a DISCONNECT is read.
            void Collect(Phone p)
            {
                for (; p.Seen < p.Ws.Sent.Count; p.Seen++)
                {
                    byte[] msg = p.Ws.Sent[p.Seen];
                    lines.Add("msg\tphone=" + p.Name + "\tat=" + clock.UnixMs.ToString(CultureInfo.InvariantCulture) + "\thex=" + RelayGolden.HexOf(msg));
                    foreach (byte[] packet in Mqtt.Split(msg))
                    {
                        if (packet[0] == 0xE0)
                            break;
                        if (packet[0] == 0x10)
                            p.Ws.Arrive(RelayLimits.ConnackOk);
                        else if (Cloud.IsPingreq(packet))
                            p.Ws.Arrive(RelayLimits.Pingresp);
                    }
                }
            }
            void Frame()
            {
                clock.TicksUs += 16000;
                // (the wall clock with it, on whole ms as the relay's times are)
                clock.UnixTime = (unix0 + (clock.TicksUs - ticks0) / 1000 + 0.5) / 1000.0;
                a.C.Process(0.016);
                Collect(a);
                b.C.Process(0.016);
                Collect(b);
            }
            void Drain(Phone p)
            {
                for (int f = 0; f < 1000 && p.C.OutQ.Count > 0; f++)
                    Frame();
                Assert.That(p.C.OutQ, Is.Empty, "phone " + p.Name + "'s queue went out");
            }
            b.C.DirWants["node"] = true;                 // B lists the player cards (ROOT/p/+)
            // (the phones ask for their links at the wall clock's time of the first frame, in which their CONNECTs leave: a
            // CONNECT's sign-in is the one its link's request brought, gap_relay_door.txt)
            clock.UnixTime = (unix0 + 16 + 0.5) / 1000.0;
            a.C.StartLobby();
            b.C.StartLobby();
            a.Ws.State = WsState.Open;
            b.Ws.State = WsState.Open;
            for (int f = 0; f < 10; f++)
                Frame();                                  // the CONNECTs, the CONNACKs: what each one listens to
            Assert.That(a.C.Connected && b.C.Connected, Is.True, "both phones online");
            List<(string topic, string payload, bool retain)> said = Published(a.C.MyId, b.C.MyId);
            for (int i = 0; i < 4; i++)
                a.C.Publish(said[i].topic, Encoding.UTF8.GetBytes(said[i].payload), said[i].retain);
            Drain(a);
            Frame();
            b.C.Unsubscribe(R + "/p/+");                  // ... and asks for the cards again: the relay's kept copy
            b.C.Subscribe(R + "/p/+");
            Drain(b);
            Frame();
            for (int i = 4; i < said.Count; i++)
                a.C.Publish(said[i].topic, Encoding.UTF8.GetBytes(said[i].payload), said[i].retain);
            Drain(a);
            a.C.Subscribe(R + "/rm/+");
            a.C.Unsubscribe(R + "/rm/+");
            Drain(a);
            for (int f = 0; f < 20; f++)
                Frame();
            a.C.StopLobby();                              // its UNSUBSCRIBE of the lobby, the DISCONNECT, the close
            Collect(a);
            Assert.That(a.C.Ws, Is.Null, "A's link closed");
            Frame();
            foreach (GoldenLine k in RelayGolden.MqttCases("ok_topic"))
                lines.Add("topic\ttopic_hex=" + k.Get("topic_hex"));
            return lines;
        }

        /// A line with a CONNECT's random client id as one fixed id (the rest of its bytes as they are).
        internal static string Fixed(string line)
        {
            int at = line.IndexOf("\thex=10", StringComparison.Ordinal);
            if (!line.StartsWith("msg\t", StringComparison.Ordinal) || at < 0)
                return line;
            List<byte[]> packets = Mqtt.Split(RelayGolden.Hex(line.Substring(at + 5)));
            if (packets.Count != 1 || packets[0][0] != 0x10)
                return line;
            return line.Substring(0, at + 5) + RelayGolden.HexOf(Mqtt.WithClientId(packets[0], "lw00000000000000000000"));
        }
    }

    [Category("Golden")]
    public sealed class CloudMqttNodeTests
    {
        static GoldenLine NodePhone(string name)
        {
            foreach (GoldenLine k in RelayGolden.NodeSession("phone"))
            {
                if (k.Get("name") == name)
                    return k;
            }
            Assert.Fail("no phone " + name + " in from_unity/" + NodeSession.NodeFile);
            return null;
        }

        /// The committed session file's bytes (from_unity/relay_session.txt).
        static byte[] SessionBytes() => File.ReadAllBytes(Path.Combine(RelayGolden.FromUnityDir, NodeSession.SessionFile));

        /// The node check's answers are for this very session file: the SHA-256 check_relay_mqtt.mjs wrote of the
        /// session it read is that of the committed one. (Else the session was made again and the relay's code never
        /// read it: its verdicts below would be an older session's.)
        static void AnswersAreForTheCommittedSession()
        {
            string sha;
            using (var h = SHA256.Create())
                sha = RelayGolden.HexOf(h.ComputeHash(SessionBytes()));
            Assert.That(RelayGolden.NodeSession("session")[0].Get("session_sha256"), Is.EqualTo(sha),
                "from_unity/" + NodeSession.NodeFile + " is the relay's answer to another session than from_unity/" + NodeSession.SessionFile
                + ": run check_relay_mqtt.mjs again (and commit both files)");
        }

        /// Everything the relay sent a phone, its messages one after the other.
        static byte[] Stream(string name)
        {
            var all = new List<byte>();
            foreach (GoldenLine k in RelayGolden.NodeSession("sent"))
            {
                if (k.Get("phone") == name)
                    all.AddRange(RelayGolden.Hex(k.Get("hex")));
            }
            return all.ToArray();
        }

        [Test]
        public void TheRelaysOwnHubTakesAWholeSessionThisCodeMade()
        {
            AnswersAreForTheCommittedSession();
            GoldenLine a = NodePhone("A"), b = NodePhone("B");
            long most = (long)(Cloud.SEND_BURST + Cloud.SEND_RATE) + 1;
            Assert.That(RelayGolden.Long(a, "rate_per_s"), Is.EqualTo(RelayLimits.RATE_PER_S), "the RATE_PER_S the tests hold the pace to is hub.js's");
            Assert.That(most, Is.LessThan(RelayGolden.Long(a, "rate_per_s")), "the pace's most in a second is under it");
            foreach (GoldenLine p in new[] { a, b })
            {
                string who = "phone " + p.Get("name");
                Assert.That(RelayGolden.Bool(p, "id_ok"), Is.True, who + ": its id is the account the relay looks up");
                Assert.That(RelayGolden.Long(p, "connects"), Is.EqualTo(1), who + ": one login");
                Assert.That(RelayGolden.Long(p, "connack"), Is.EqualTo(0), who + ": the relay took it (hub.js login)");
                Assert.That(RelayGolden.Long(p, "subscribes"), Is.GreaterThanOrEqualTo(6), who + ": what it listens to, asked for");
                Assert.That(RelayGolden.Long(p, "subacks"), Is.EqualTo(RelayGolden.Long(p, "subscribes")), who + ": every SUBSCRIBE answered");
                Assert.That(RelayGolden.Long(p, "refused_filters"), Is.EqualTo(0), who + ": ... every filter granted (maySubscribe)");
                Assert.That(RelayGolden.Long(p, "unsubscribes"), Is.GreaterThanOrEqualTo(1), who + ": its UNSUBSCRIBEs");
                Assert.That(RelayGolden.Long(p, "unsubacks"), Is.EqualTo(RelayGolden.Long(p, "unsubscribes")), who + ": every UNSUBSCRIBE answered");
                Assert.That(RelayGolden.Long(p, "pingreqs"), Is.GreaterThanOrEqualTo(1), who + ": its PINGREQs");
                Assert.That(RelayGolden.Long(p, "pingresps"), Is.EqualTo(RelayGolden.Long(p, "pingreqs")), who + ": every PINGREQ answered");
                Assert.That(RelayGolden.Long(p, "max_per_s"), Is.LessThanOrEqualTo(most), who + ": the relay's own count of its busiest second");
                Assert.That(RelayGolden.Long(p, "after_close"), Is.EqualTo(0), who + ": nothing sent on a link the relay had cut");
            }
            // (each phone's first PUBLISH clears its own room card topic, an empty retained message at the CONNACK: a
            // card a killed app left there goes, cloud.gd _room_card_back; nobody here listens to the room cards)
            Assert.That(RelayGolden.Long(a, "publishes"), Is.EqualTo(1 + 4 + NodeSession.Burst), "A's PUBLISHes all read");
            Assert.That(RelayGolden.Long(b, "publishes"), Is.EqualTo(1), "B's one PUBLISH: its room card topic cleared");
            Assert.That(RelayGolden.Long(a, "pingreqs"), Is.GreaterThan(4), "A's PINGREQ rode with the burst");
            Assert.That(RelayGolden.Long(a, "max_per_s"), Is.GreaterThan((long)Cloud.SEND_RATE), "the burst ran at the pace's full rate");
            Assert.That(RelayGolden.Long(a, "disconnects"), Is.EqualTo(1));
            Assert.That(RelayGolden.Long(a, "closed_at"), Is.EqualTo(RelayGolden.Long(a, "messages") - 1),
                "A's link was cut at its DISCONNECT, its last message, never before (RATE_PER_S, a bad packet, MAX_SUBS)");
            Assert.That(RelayGolden.Long(b, "disconnects"), Is.EqualTo(0));
            Assert.That(RelayGolden.Long(b, "closed_at"), Is.EqualTo(-1), "B's link stayed up");
            Assert.That(RelayGolden.Long(b, "publishes_in"), Is.EqualTo(RelayGolden.Long(a, "publishes") - 1 + 1),
                "B heard all A said but its room card topic cleared, and the card the relay kept once more");
            Assert.That(RelayGolden.Long(b, "retained_in"), Is.EqualTo(1), "... that one flagged retained");
            Assert.That(RelayGolden.Long(a, "publishes_in"), Is.EqualTo(1), "A heard its own lobby announce");
            List<(string topic, string payload, bool retain)> said = NodeSession.Published(a.Get("id"), b.Get("id"));
            var kept = new Dictionary<string, string>();
            foreach (GoldenLine k in RelayGolden.NodeSession("kept"))
                kept[RelayGolden.TextOf(k, "topic_hex")] = RelayGolden.TextOf(k, "payload_hex");
            Assert.That(kept, Is.EquivalentTo(new Dictionary<string, string> { [said[1].topic] = said[1].payload, [said[3].topic] = said[3].payload }),
                "the relay keeps A's card and its request to B (mayRetain)");
        }

        [Test]
        public void WhatTheRelaySentIsReadByThisCodesParserAsWhatWasSaid()
        {
            AnswersAreForTheCommittedSession();
            var heard = new Dictionary<string, List<(string topic, string payload, bool kept)>>();
            foreach (string name in new[] { "A", "B" })
            {
                GoldenLine p = NodePhone(name);
                var c = new Cloud(new FakeNetFactory(), new FakeClock { TicksUs = 5000L * 1000 * 1000 }, new MemoryFileStore(), null,
                    new FakeServerLink { HelloOk = true }, new RecordingLog());
                c.UseKey(RelayGolden.Key((int)RelayGolden.Long(p, "key")));
                Assert.That(c.MyId, Is.EqualTo(p.Get("id")));
                c.Ws = new FakeWebSocketPeer { State = WsState.Open };
                var list = new List<(string, string, bool)>();
                c.publishTap = (topic, payload, kept) => list.Add((topic, Encoding.UTF8.GetString(payload), kept));
                c.Rx.AddRange(Stream(name));
                c.Parse();
                Assert.That(c.Rx, Is.Empty, name + ": every byte the relay sent read as whole packets");
                Assert.That(c.Connected, Is.True, name + ": its CONNACK took the phone");
                Assert.That(c.RelayRtt, Is.GreaterThanOrEqualTo(0), name + ": a PINGRESP timed the round trip");
                heard[name] = list;
            }
            GoldenLine a = NodePhone("A"), b = NodePhone("B");
            List<(string topic, string payload, bool retain)> said = NodeSession.Published(a.Get("id"), b.Get("id"));
            var expected = new List<(string, string, bool)>();
            for (int i = 0; i < 4; i++)
                expected.Add((said[i].topic, said[i].payload, false));
            expected.Add((said[1].topic, said[1].payload, true));         // the card again: the relay's kept copy
            for (int i = 4; i < said.Count; i++)
                expected.Add((said[i].topic, said[i].payload, false));
            Assert.That(heard["B"], Is.EqualTo(expected), "B heard what A said, in order, byte for byte");
            Assert.That(heard["A"], Is.EqualTo(new[] { (said[0].topic, said[0].payload, false) }), "A heard its own lobby announce");
        }

        [Test]
        public void TheNodeChecksSessionIsWhatThisCodeMakesNow()
        {
            var made = new List<string>();
            foreach (string line in Encoding.UTF8.GetString(SessionBytes()).Split('\n'))
            {
                if (line.Length > 0 && line[0] != '#')
                    made.Add(NodeSession.Fixed(line));
            }
            var now = new List<string>();
            foreach (string line in NodeSession.Make())
                now.Add(NodeSession.Fixed(line));
            Assert.That(now, Is.EqualTo(made), "from_unity/" + NodeSession.SessionFile
                + " is this code's session but for the CONNECTs' random client ids: make it again (CloudMqttSessionMaker), then run check_relay_mqtt.mjs");
            var ids = new List<string>();
            foreach (GoldenLine p in RelayGolden.NodeSession("phone"))
                ids.Add(p.Get("id"));
            var sessionIds = new List<string>();
            int messages = 0;
            foreach (string line in made)
            {
                if (line.StartsWith("phone\t", StringComparison.Ordinal))
                    sessionIds.Add(RelayGolden.Line(line, NodeSession.SessionFile).Get("id"));
                if (line.StartsWith("msg\t", StringComparison.Ordinal))
                    messages++;
            }
            Assert.That(ids, Is.EqualTo(sessionIds), "check_relay_mqtt.mjs read this session's phones");
            Assert.That(RelayGolden.Long(RelayGolden.NodeSession("session")[0], "messages"), Is.EqualTo(messages), "... and all its messages");
            AnswersAreForTheCommittedSession();             // ... and that file, byte for byte (session_sha256)
        }

        /// The topic rule against the relay's own okTopic. One case differs, and it is Godot's: cloud.gd counts a
        /// topic's characters as Godot's String does (code points), the relay's JavaScript as UTF-16 units, so a
        /// character outside the Basic Multilingual Plane counts once here and twice there: ROOT/ and 100 emoji are
        /// 117 characters here, 217 there. No topic the game makes has one (ids, room IDs and codes are ASCII).
        [Test]
        public void TheTopicRuleIsTheRelaysOwnButWhereGodotCountsCodePoints()
        {
            int differ = 0, n = 0;
            foreach (GoldenLine k in RelayGolden.NodeSession("topic"))
            {
                string t = RelayGolden.TextOf(k, "topic_hex");
                n++;
                if (Cloud.OkTopic(t) == RelayGolden.Bool(k, "ok") && Cloud.OkTopic(t, true) == RelayGolden.Bool(k, "ok_filter"))
                    continue;
                differ++;
                bool astral = false;
                foreach (char ch in t)
                    astral |= char.IsSurrogate(ch);
                Assert.That(astral && GStr.Length(t) <= Cloud.TOPIC_MAX && t.Length > Cloud.TOPIC_MAX, Is.True,
                    "differs from the relay's okTopic only by the count of characters outside the BMP: " + k.Get("topic_hex"));
                Assert.That(RelayGolden.Bool(k, "ok") || RelayGolden.Bool(k, "ok_filter"), Is.False, "the relay refuses it, this code sends it");
            }
            Assert.That(n, Is.EqualTo(RelayGolden.MqttCases("ok_topic").Count), "every case of relay_mqtt.txt asked");
            Assert.That(differ, Is.EqualTo(1), "the one case of 100 emoji");
        }
    }

    /// Makes THE NODE CHECK's session, only when asked for by name with WA_MAKE_GOLDENS=relay: NodeSession's messages to
    /// Goldens/Relay/from_unity/relay_session.txt. Then `node LoneWolfArena/Unity/Goldens/Relay/check_relay_mqtt.mjs`
    /// gives them to the relay's own code and writes relay_session_node.txt, which CloudMqttNodeTests reads. It writes
    /// into the Goldens folder: not a golden suite, never run on the phone.
    public class CloudMqttSessionMaker
    {
        [Test, Explicit("writes Goldens/Relay/from_unity/relay_session.txt (WA_MAKE_GOLDENS=relay)")]
        public void MakeTheSessionForTheRelaysOwnCode()
        {
            if (Environment.GetEnvironmentVariable("WA_MAKE_GOLDENS") != "relay")
                Assert.Ignore("WA_MAKE_GOLDENS=relay makes the node check's session");
            List<string> lines = NodeSession.Make();
            var text = new StringBuilder();
            text.Append("# THE SESSION REVERSE GOLDEN of the Unity port (THE NODE CHECK's input, PLAN 7 kind 8): every WebSocket message\n");
            text.Append("# two phones of Cloud (Cloud.Connection.cs, Cloud.Mqtt.cs) sent, frame by frame on FakeWebSocketPeers, with the\n");
            text.Append("# golden TEST KEYS 1 and 2 of Goldens/Crypto (no account ever uses them), made by CloudMqttSessionMaker (the\n");
            text.Append("# session: CloudMqttNodeTests.cs NodeSession), then the topic cases of relay_mqtt.txt. check_relay_mqtt.mjs gives\n");
            text.Append("# them to the relay's own code (relay_session_node.txt).\n");
            text.Append("# phone  name  key=<golden key n>  id=<its player id>\n");
            text.Append("# msg    phone=<name>  at=<the unix ms it left: the relay's clock>  hex=<the WebSocket message>\n");
            text.Append("# topic  topic_hex\n");
            foreach (string line in lines)
                text.Append(line).Append('\n');
            Directory.CreateDirectory(RelayGolden.FromUnityDir);
            File.WriteAllText(Path.Combine(RelayGolden.FromUnityDir, NodeSession.SessionFile), text.ToString(), new UTF8Encoding(false));
            TestContext.WriteLine("wrote from_unity/" + NodeSession.SessionFile + " (" + lines.Count + " lines)");
        }
    }
}
