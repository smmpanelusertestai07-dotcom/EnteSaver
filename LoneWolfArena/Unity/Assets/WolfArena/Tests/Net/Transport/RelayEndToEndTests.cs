// Relay lane, STEP 2e: the whole way to a relay. Two Clouds made as the game makes them (NetHost.MakeCloud: the game's
// sockets, NetFactory, behind THE LIVE RELAY GATE), each with a golden test key (Goldens/Crypto) as its
// user://net_identity.key, log in to the Godot game's own mock relay (tests/mqtt_mock.gd) on 127.0.0.1:47821, pointed at
// it the way cloud.gd's relay_url() allows outside a release build (LW_MQTT_URL). The mock holds the login to the
// relay's form (an account id; "<unix ms>.<signature>" within 12 hours of this machine's clock: else CONNACK 5 and the
// link closed) and the topics to the relay's rules ("RELAY RULE BROKEN" in its output otherwise). Each Cloud subscribes
// (its inbox, at the CONNACK), measures its round trip (PINGREQ), publishes to the other's inbox and receives the
// other's message, then leaves (DISCONNECT, a clean close). Only this machine: the gate would refuse any other relay.
// Ignored when nothing listens on 127.0.0.1:47821. The mock, from the worktree's LoneWolfArena folder, with the lane's
// own Godot user folder:
//   XDG_DATA_HOME=<lane folder>/xdg LW_MOCK_S=600 godot --headless --path . -s res://tests/mqtt_mock.gd -- 47821
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.Net.Tests
{
    public class RelayEndToEndTests
    {
        const int MockPort = 47821;
        const string MockUrl = "ws://127.0.0.1:47821/mqtt";
        static readonly string[] EnvNames = { "LW_MQTT_URL", "LW_NET_ROLE", "LW_AWAY_GRACE_MS" };

        readonly Dictionary<string, string> envBefore = new Dictionary<string, string>();
        readonly List<Phone> phones = new List<Phone>();

        /// <summary>One phone: its Cloud, its log, and what reached _on_publish (topic, payload, kept).</summary>
        sealed class Phone
        {
            internal readonly RecordingLog Log = new RecordingLog();
            internal readonly Cloud Cloud;
            internal readonly List<(string topic, byte[] payload, bool kept)> Got = new List<(string, byte[], bool)>();

            internal Phone(int key)
            {
                var files = new MemoryFileStore();
                files.WriteBytes(Cloud.KeyPath(), NetGolden.SavedKeyFile(key));
                Cloud = NetHost.MakeCloud(new NetFactory(), new MachineClock(), files, null, new FakeServerLink(), Log);
                Cloud.publishTap = (topic, payload, kept) => Got.Add((topic, payload, kept));
            }

            internal bool Received(string topic, string text) =>
                Got.Exists(g => g.topic == topic && !g.kept && Encoding.UTF8.GetString(g.payload) == text);
        }

        [SetUp]
        public void SetUp()
        {
            if (!MockListens())
                Assert.Ignore("no mock relay on 127.0.0.1:" + MockPort + " (tests/mqtt_mock.gd -- " + MockPort + ")");
            foreach (string n in EnvNames)
            {
                envBefore[n] = Environment.GetEnvironmentVariable(n);
                Environment.SetEnvironmentVariable(n, null);
            }
            Environment.SetEnvironmentVariable("LW_MQTT_URL", MockUrl);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Phone p in phones)
                p.Cloud.StopLobby();
            phones.Clear();
            foreach (KeyValuePair<string, string> e in envBefore)
                Environment.SetEnvironmentVariable(e.Key, e.Value);
            envBefore.Clear();
        }

        static bool MockListens()
        {
            using (var probe = new TcpClient())
            {
                try
                {
                    return probe.ConnectAsync(IPAddress.Loopback, MockPort).Wait(1000) && probe.Connected;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        /// <summary>Frames (every 10 ms of this machine's time, each phone's Process) until `done`; fails after `seconds`.</summary>
        void RunUntil(Func<bool> done, double seconds, string what)
        {
            var since = Stopwatch.StartNew();
            double last = 0.0;
            while (!done())
            {
                if (since.Elapsed.TotalSeconds > seconds)
                    Assert.Fail(what + ": not after " + seconds + " s. Logs:\n" + Logs());
                Thread.Sleep(10);
                double now = since.Elapsed.TotalSeconds;
                foreach (Phone p in phones)
                    p.Cloud.Process(now - last);
                last = now;
            }
        }

        string Logs()
        {
            var all = new StringBuilder();
            foreach (Phone p in phones)
                all.Append(p.Cloud.MyId).Append(": ").Append(string.Join(" | ", p.Log.Lines)).Append('\n');
            return all.ToString();
        }

        /// <summary>`from` says `text` on `topic` (again every 0.5 s: a SUBSCRIBE sent at the CONNACK may still be on its
        /// way) until `to` received it.</summary>
        void SayUntilHeard(Phone from, Phone to, string topic, string text)
        {
            double next = 0.0;
            var since = Stopwatch.StartNew();
            RunUntil(() =>
            {
                if (since.Elapsed.TotalSeconds >= next)
                {
                    from.Cloud.Publish(topic, Encoding.UTF8.GetBytes(text));
                    next += 0.5;
                }
                return to.Received(topic, text);
            }, 10.0, from.Cloud.MyId + " heard by " + to.Cloud.MyId + " on " + topic);
        }

        [Test]
        public void TwoCloudsLogInToTheMockRelaySubscribePublishAndReceive()
        {
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(MockUrl), "LW_MQTT_URL: the mock, never the live relay");
            var a = new Phone(1);
            var b = new Phone(2);
            phones.Add(a);
            phones.Add(b);
            a.Cloud.Ready();
            b.Cloud.Ready();
            a.Cloud.StartLobby();
            b.Cloud.StartLobby();
            Assert.That(a.Cloud.MyId, Is.EqualTo(NetGolden.KeyId(1)), "the key file's account");
            Assert.That(b.Cloud.MyId, Is.EqualTo(NetGolden.KeyId(2)));
            RunUntil(() => a.Cloud.Status == "online" && b.Cloud.Status == "online", 20.0, "both online (CONNACK 0: the login taken)");
            RunUntil(() => a.Cloud.RelayRtt >= 0 && b.Cloud.RelayRtt >= 0, 10.0, "the round trip measured (PINGREQ, PINGRESP)");
            string inboxA = Cloud.ROOT + "/u/" + a.Cloud.MyId;
            string inboxB = Cloud.ROOT + "/u/" + b.Cloud.MyId;
            SayUntilHeard(a, b, inboxB, "e2e from a");
            SayUntilHeard(b, a, inboxA, "e2e from b");
            Assert.That(a.Got.Exists(g => g.topic == inboxB), Is.False, "an inbox is its owner's only");
            Assert.That(b.Got.Exists(g => g.topic == inboxA), Is.False);
            foreach (Phone p in phones)
            {
                Assert.That(p.Log.With("error:"), Is.Empty);
                Assert.That(p.Log.With("refused"), Is.Empty);
            }

            // stop_lobby: the DISCONNECT, then the close; the relay answers it (Godot's server echoes the code).
            IWebSocketPeer wsA = a.Cloud.Ws;
            IWebSocketPeer wsB = b.Cloud.Ws;
            a.Cloud.StopLobby();
            b.Cloud.StopLobby();
            Assert.That(a.Cloud.Ws, Is.Null, "cloud.gd lets the socket go at once");
            Assert.That(wsA.GetReadyState(), Is.EqualTo(WsState.Closing));
            RunUntil(() =>
            {
                wsA.Poll();
                wsB.Poll();
                return wsA.GetReadyState() == WsState.Closed && wsB.GetReadyState() == WsState.Closed;
            }, 10.0, "both links closed");
            Assert.That(wsA.GetCloseCode(), Is.EqualTo(1000), "a clean close, answered");
            Assert.That(wsB.GetCloseCode(), Is.EqualTo(1000));
        }
    }
}
