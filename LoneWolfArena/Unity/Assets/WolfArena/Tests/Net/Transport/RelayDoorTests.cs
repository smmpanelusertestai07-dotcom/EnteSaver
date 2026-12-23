// Relay-door lane, tests only: Assets/WolfArena/Tests/Net/Transport/RelayDoorTests.cs (WolfArena.Net.Tests, EditMode).
// THE GAME'S LINE TO THE RELAY ITSELF, both sides as they are: Cloud as the game makes it (NetHost.MakeCloud: the game's
// own sockets behind THE LIVE RELAY GATE), each with a golden test key (Goldens/Crypto), and server/relay on the runtime
// its host runs it on (server/relay/test/local.mjs, which this class starts with node and stops: this machine only).
// Held, with the relay's setting relay_signed_door off and on: the sign-in the game's request brings opens a line; one
// that is wrong, old or of an account the relay does not know opens none, never reaches the hub and is waited out as a
// refusal; a request without one (a game that came out before) is let in only while the setting is off. And THE WAY BACK:
// the relay ends every line at once, and the phones are back at their first try, still in their match, whose talk goes on.
// Ignored where node is not on the PATH, or where the server's code or its packages (npm ci) are not there: beside this
// Unity project, else where LW_SERVER_CODE says (a Unity slot mirrors only the project: uwrun and uwarm name the worktree's).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol;

namespace WolfArena.Net.Tests
{
    public class RelayDoorTests
    {
        const double StartS = 120.0, AskS = 60.0;       // (a busy machine: the relay's runtime takes its time to start)
        const string Script = "relay/test/local.mjs";
        static readonly string[] EnvNames = { "LW_MQTT_URL", "LW_NET_ROLE", "LW_AWAY_GRACE_MS" };

        // the relay on this machine (one for the class), as local.mjs: a line of JSON in, a line of JSON out
        Process relay;
        Task<string> relayErr;
        string url;

        readonly Dictionary<string, string> envBefore = new Dictionary<string, string>();
        readonly List<Phone> phones = new List<Phone>();

        /// <summary>The game's own socket, and what Cloud gave its request to bring. bare: a game that came out before, whose
        /// request brings nothing.</summary>
        sealed class Socket : IWebSocketPeer
        {
            readonly IWebSocketPeer ws = new NetFactory().NewWebSocket();
            readonly bool bare;
            string[] lines = Array.Empty<string>();

            internal Socket(bool bare) => this.bare = bare;

            public string[] HandshakeHeaders
            {
                get => lines;
                set
                {
                    lines = value;
                    if (!bare)
                        ws.HandshakeHeaders = value;
                }
            }

            public string[] SupportedProtocols { get => ws.SupportedProtocols; set => ws.SupportedProtocols = value; }
            public double HeartbeatInterval { get => ws.HeartbeatInterval; set => ws.HeartbeatInterval = value; }
            public int InboundBufferSize { get => ws.InboundBufferSize; set => ws.InboundBufferSize = value; }
            public int OutboundBufferSize { get => ws.OutboundBufferSize; set => ws.OutboundBufferSize = value; }
            public int MaxQueuedPackets { get => ws.MaxQueuedPackets; set => ws.MaxQueuedPackets = value; }
            public int ConnectToUrl(string to) => ws.ConnectToUrl(to);
            public void Poll() => ws.Poll();
            public WsState GetReadyState() => ws.GetReadyState();
            public int GetAvailablePacketCount() => ws.GetAvailablePacketCount();
            public byte[] GetPacket() => ws.GetPacket();
            public int Send(byte[] data) => ws.Send(data);
            public int GetCurrentOutboundBufferedAmount() => ws.GetCurrentOutboundBufferedAmount();
            public void Close(int code = 1000, string reason = "") => ws.Close(code, reason);
            public int GetCloseCode() => ws.GetCloseCode();
            public string GetCloseReason() => ws.GetCloseReason();
            public string GetSelectedProtocol() => ws.GetSelectedProtocol();
            public int GetHandshakeStatus() => ws.GetHandshakeStatus();
        }

        sealed class Sockets : INetFactory
        {
            internal readonly List<Socket> Made = new List<Socket>();
            internal bool Bare;

            public IWebSocketPeer NewWebSocket()
            {
                var ws = new Socket(Bare);
                Made.Add(ws);
                return ws;
            }

            public IUdpPeer NewUdp() => null;
        }

        /// <summary>One phone: its Cloud, its sockets, its log, the server's word on its account and its match's TEAM lines.</summary>
        sealed class Phone
        {
            internal readonly RecordingLog Log = new RecordingLog();
            internal readonly Sockets Net = new Sockets();
            internal readonly FakeServerLink Server = new FakeServerLink();
            internal readonly Cloud Cloud;
            internal readonly List<string> Team = new List<string>();
            internal readonly List<string> Ended = new List<string>();

            internal Phone(int key)
            {
                var files = new MemoryFileStore();
                files.WriteBytes(Cloud.KeyPath(), NetGolden.SavedKeyFile(key));
                Cloud = NetHost.MakeCloud(Net, new MachineClock(), files, null, Server, Log);
                Cloud.ChatFrom += (text, from, team) => Team.Add((team ? "" : "ALL ") + text);
                Cloud.SessionEnded += reason => Ended.Add(reason);
                Cloud.Ready();
                Cloud.PrepareIdentity();         // (the key file read, no line asked for yet)
            }
        }

        // ---------------------------------------------------------------- the relay

        static string NodeOnPath()
        {
            string exe = Environment.OSVersion.Platform == PlatformID.Win32NT ? "node.exe" : "node";
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                if (dir.Length > 0 && File.Exists(Path.Combine(dir, exe)))
                    return Path.Combine(dir, exe);
            }
            return null;
        }

        /// <summary>The server's code (LoneWolfArena/server), or null: beside this Unity project, else LW_SERVER_CODE's.</summary>
        static string ServerDir()
        {
            foreach (string at in new[] { Path.Combine(NetGolden.Dir, "..", "..", "server"), Environment.GetEnvironmentVariable("LW_SERVER_CODE") })
            {
                if (!string.IsNullOrEmpty(at) && File.Exists(Path.Combine(at, Script)))
                    return Path.GetFullPath(at);
            }
            return null;
        }

        /// <summary>The public key of golden test key n as the relay's database holds an account's (its id is its hash).</summary>
        static string PublicPem(int n)
        {
            string text = File.ReadAllText(Path.Combine(NetGolden.Dir, "Crypto", "key" + n + "_public.txt"));
            Assert.That(text, Does.StartWith(NetGolden.TestKeyLine));
            return text.Substring(NetGolden.TestKeyLine.Length);
        }

        [OneTimeSetUp]
        public void StartTheRelay()
        {
            string dir = ServerDir(), node = NodeOnPath();
            if (dir == null)
                Assert.Ignore("the server's code (LoneWolfArena/server/" + Script + ") is neither beside this Unity project nor where LW_SERVER_CODE says");
            if (node == null)
                Assert.Ignore("node is not on the PATH: the relay did not run here");
            if (!Directory.Exists(Path.Combine(dir, "node_modules", "miniflare")))
                Assert.Ignore("the relay's runtime is not there: npm ci in " + dir);
            relay = Process.Start(new ProcessStartInfo(node, "--disable-warning=ExperimentalWarning \"" + Path.Combine(dir, Script) + "\"")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = dir,
            });
            relayErr = relay.StandardError.ReadToEndAsync();
            // (keys 1 and 2 are accounts of the relay's; key 3 is nobody's)
            GDict up = Ask(new GDict { ["accounts"] = new List<object> { PublicPem(1), PublicPem(2) } }, StartS);
            url = GV.Str(up.Get("url", ""));
            Assert.That(url, Does.StartWith("ws://127.0.0.1:").And.EndWith("/mqtt"), "this machine only");
            Assert.That(up.Get("ids"), Is.EqualTo(new List<object> { NetGolden.KeyId(1), NetGolden.KeyId(2) }), "its accounts");
        }

        [OneTimeTearDown]
        public void StopTheRelay()
        {
            if (relay == null)
                return;
            try
            {
                relay.StandardInput.Close();         // (local.mjs stops its runtime and ends when its stdin closes)
                if (!relay.WaitForExit(30000))
                    relay.Kill();
                relay.WaitForExit();
            }
            finally
            {
                relay.Dispose();
                relay = null;
            }
        }

        GDict Ask(GDict what, double seconds = AskS)
        {
            relay.StandardInput.WriteLine(GodotJson.Stringify(what));
            relay.StandardInput.Flush();
            Task<string> line = relay.StandardOutput.ReadLineAsync();
            if (!line.Wait(TimeSpan.FromSeconds(seconds)) || line.Result == null)
                Assert.Fail("local.mjs did not answer " + GodotJson.Stringify(what).Split(':')[0] + " within " + seconds + " s"
                    + (relayErr.Wait(100) ? "\n" + relayErr.Result : ""));
            var answer = GodotJson.ParseString(line.Result) as GDict;
            Assert.That(answer, Is.Not.Null, line.Result);
            return answer;
        }

        /// <summary>relay_signed_door as the owner sets it, in force at once.</summary>
        void SignedOnly(bool on) => Ask(new GDict { ["set"] = new GDict { ["relay_signed_door"] = on } });

        /// <summary>How many requests for a line have reached the relay's hub.</summary>
        long Asked() => GV.Int(Ask(new GDict { ["counts"] = 1L }).Get("asked", -1L));

        // ---------------------------------------------------------------- the phones

        [SetUp]
        public void SetUp()
        {
            foreach (string n in EnvNames)
            {
                envBefore[n] = Environment.GetEnvironmentVariable(n);
                Environment.SetEnvironmentVariable(n, null);
            }
            Environment.SetEnvironmentVariable("LW_MQTT_URL", url);
            Assert.That(Cloud.RelayUrl(), Is.EqualTo(url), "this relay, never the live one");
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Phone p in phones)
            {
                p.Cloud.StopLobby();
                foreach (Socket ws in p.Net.Made)
                    ws.Close(-1);
            }
            phones.Clear();
            foreach (KeyValuePair<string, string> e in envBefore)
                Environment.SetEnvironmentVariable(e.Key, e.Value);
            envBefore.Clear();
        }

        Phone Add(int key)
        {
            var p = new Phone(key);
            phones.Add(p);
            Assert.That(p.Cloud.MyId, Is.EqualTo(NetGolden.KeyId(key)), "the key file's account");
            return p;
        }

        /// <summary>Frames (every 10 ms of this machine's time, each phone's Process) until `done`; fails after `seconds`.</summary>
        void RunUntil(Func<bool> done, double seconds, string what)
        {
            var since = Stopwatch.StartNew();
            double last = 0.0;
            while (!done())
            {
                if (since.Elapsed.TotalSeconds > seconds)
                    Assert.Fail(what + ": not after " + seconds + " s. " + string.Join("; ", phones.ConvertAll(p =>
                        p.Cloud.Status + " " + p.Cloud.RelayRefused + " " + p.Cloud.FailN + " [" + string.Join(" | ", p.Log.Lines) + "]")));
                Thread.Sleep(10);
                double now = since.Elapsed.TotalSeconds;
                foreach (Phone p in phones)
                    p.Cloud.Process(now - last);
                last = now;
            }
        }

        /// <summary>Nothing of a sign-in in a phone's log: not the account, the time or the signature.</summary>
        static void SaysNothingOfIt(Phone p)
        {
            foreach (Socket ws in p.Net.Made)
            {
                Assert.That(ws.HandshakeHeaders.Length, Is.EqualTo(3), "each request was given its sign-in");
                foreach (string line in ws.HandshakeHeaders)
                    Assert.That(p.Log.With(line.Substring(line.IndexOf(' ') + 1)), Is.Empty, line.Substring(0, line.IndexOf(':')));
            }
        }

        // ---------------------------------------------------------------- the door

        [TestCase(false)]
        [TestCase(true)]
        public void TheGamesSignInOpensItsLine(bool signedOnly)
        {
            SignedOnly(signedOnly);
            long before = Asked();
            Phone p = Add(1);
            p.Cloud.StartLobby();
            RunUntil(() => p.Cloud.Status == "online" && p.Cloud.RelayRtt >= 0, 60.0, "online");
            Assert.That(p.Net.Made.Count, Is.EqualTo(1), "at the first try");
            Assert.That(Asked() - before, Is.EqualTo(1), "one request, one line");
            Assert.That(p.Log.With("error:"), Is.Empty);
            SaysNothingOfIt(p);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ASignInThatIsNotRightOpensNoneAndIsWaitedOut(bool signedOnly)
        {
            SignedOnly(signedOnly);
            long before = Asked();
            Phone other = Add(1), old = Add(2), nobody = Add(3);
            other.Cloud.MyId = NetGolden.KeyId(2);                  // (signed with a key that is not that account's)
            old.Server.ServerOffset = -13L * 3600 * 1000;           // (signed for a time that is long over)
            foreach (Phone p in phones)
                p.Cloud.StartLobby();
            RunUntil(() => phones.TrueForAll(p => p.Cloud.RelayRefused != ""), 60.0, "each one refused");
            foreach (Phone p in new[] { other, old, nobody })
            {
                Assert.That(p.Cloud.RelayRefused, Is.EqualTo("refused"));
                Assert.That(p.Cloud.Status, Is.EqualTo("offline"));
                Assert.That(p.Cloud.RetryT, Is.GreaterThan(Cloud.REFUSED_RETRY_S - 60.0), "asked again in minutes, not in seconds");
                Assert.That(p.Net.Made.Count, Is.EqualTo(1));
                SaysNothingOfIt(p);
            }
            Assert.That(Asked(), Is.EqualTo(before), "the hub was asked for no line");
        }

        [Test]
        public void ARequestWithoutASignInIsLetInWhileTheRelayTakesIt()
        {
            SignedOnly(false);
            Phone p = Add(1);
            p.Net.Bare = true;
            p.Cloud.StartLobby();
            RunUntil(() => p.Cloud.Status == "online", 60.0, "online: its CONNECT signs it in, as before");
            p.Cloud.StopLobby();

            SignedOnly(true);
            long before = Asked();
            Phone q = Add(2);
            q.Net.Bare = true;
            q.Cloud.StartLobby();
            RunUntil(() => q.Cloud.FailN >= 2, 60.0, "no line, tried again");
            Assert.That(q.Cloud.Status, Is.EqualTo("offline"));
            Assert.That(q.Cloud.RelayRefused, Is.EqualTo(""));
            Assert.That(Asked(), Is.EqualTo(before), "the hub was asked for no line");
        }

        // ---------------------------------------------------------------- the way back

        /// <summary>The match's seats as this phone knows them (OnlineTalk): the two phones are one team's.</summary>
        static List<object> Seats(string me, long mine)
        {
            var seats = new List<object>();
            for (long s = 0; s < 4; s++)
                seats.Add(new GDict
                {
                    ["slot"] = s, ["id"] = s == mine ? me : "", ["name"] = "P" + s, ["bundle"] = "default", ["team"] = s % 2, ["left"] = false,
                });
            return seats;
        }

        void TeamLine(Phone from, Phone to, string text)
        {
            // (the chat's own pace, a line every NetChat.RATE_S, is waited out: the way back may be shorter. No other answer is)
            string said = "WAIT";
            RunUntil(() => (said = from.Cloud.SendChat(text, true)) != "WAIT", 10.0, "the chat's pace over");
            Assert.That(said, Is.EqualTo(""), text);
            RunUntil(() => to.Team.Contains(text), 20.0, "\"" + text + "\" heard");
        }

        [Test]
        public void AfterTheRelayEndedEveryLineThePhonesAreBackInSecondsAndTheirMatchGoesOn()
        {
            SignedOnly(false);
            Phone a = Add(1), b = Add(2);
            foreach (Phone p in phones)
                p.Cloud.StartLobby();
            RunUntil(() => phones.TrueForAll(p => p.Cloud.Status == "online"), 60.0, "online");
            var room = new byte[32];
            for (int i = 0; i < room.Length; i++)
                room[i] = (byte)(i + 1);
            a.Cloud.EnterMatchTalk("0f1e2d3c4b5a69788796a5b4c3d2e1f0", room, room, 2, Seats(a.Cloud.MyId, 0));
            b.Cloud.EnterMatchTalk("0f1e2d3c4b5a69788796a5b4c3d2e1f0", room, room, 2, Seats(b.Cloud.MyId, 2));
            RunUntil(() => phones.TrueForAll(p => p.Cloud.TeamLineMates().Takers == 1), 30.0, "one team");
            TeamLine(a, b, "PUSH LEFT");

            // (another line goes on after the relay closed it, until the relay ends them all)
            Task<GDict> end = Task.Run(() => Ask(new GDict { ["end"] = 1L }));
            RunUntil(() => phones.TrueForAll(p => p.Cloud.FailN > 0), 60.0, "every line ended");
            var gone = Stopwatch.StartNew();
            RunUntil(() => phones.TrueForAll(p => p.Cloud.Status == "online"), 60.0, "back online");
            double back = gone.Elapsed.TotalSeconds;
            TestContext.WriteLine("back online " + back.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s after the last line ended");
            Assert.That(end.Wait(TimeSpan.FromSeconds(AskS)), Is.True);
            foreach (Phone p in phones)
            {
                Assert.That(p.Net.Made.Count, Is.EqualTo(2), "let in at its first try");
                Assert.That(p.Cloud.InSession, Is.True, "still in its match");
                Assert.That(p.Ended, Is.Empty);
                SaysNothingOfIt(p);
            }
            Assert.That(back, Is.LessThan(10.0), "seconds (the first wait is 0.7 to 1.3 s; this machine may be busy)");
            TeamLine(b, a, "STILL HERE");
            TeamLine(a, b, "GO");
        }
    }
}
