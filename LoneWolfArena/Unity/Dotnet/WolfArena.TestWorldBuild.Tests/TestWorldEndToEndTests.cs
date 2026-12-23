// THE TEST-WORLD BUILD END TO END: its own code (this project compiles it with its define) signs two phones in, finds them a
// match and plays it on our servers' real code, THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs, which this test starts
// and stops: the real wa-api and the match server's real Node host, on 127.0.0.1 only), behind a front that keeps to what a
// test world serves (Scripts/Core/TestWorldUrl.cs, server/world):
//   https://<host>/<gate>/v1/...       to wa-api, which sees the path without the gate (and so checks the signature over it)
//   wss://<host>/v1/match/<room>       to the match server
//   anything else                      404 with an empty body
// The front is Front below, this test's own: the phones are given the world's address (*.example is never on the internet),
// and what they ask for goes to the stack. Every address is first put to ServerConfig.MayOpen, as the game's own HTTP client
// and sockets do. The match's numbers (MatchNetMeter: the debug overlay's text, the log's line) are read on the real room.
// Ignored where node is not on the PATH, or where the server's code is not beside this Unity project (ServerCode).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;
using WolfArena.Server.Tests;

namespace WolfArena.TestWorldBuild.Tests
{
    using Build = WolfArena.Server.TestWorldBuild;

    public class TestWorldEndToEndTests
    {
        const string Host = "world.example";
        const string Gate = "0123456789abcdefghijklmn";
        const string World = "https://" + Host + "/" + Gate;
        const double WaitS = 20.0;

        Process stack;
        string stackErr = "";
        readonly List<Phone> phones = new List<Phone>();

        // ------------------------------------------------------------------ the world's front

        /// What stands at the world's address: see the file's head. The answers of wa-api name the match server's address as
        /// a world's do (its own host, wss).
        sealed class Front : IHttp, INetFactory
        {
            readonly string api, match;
            readonly ConcurrentQueue<Action> answered = new ConcurrentQueue<Action>();
            /// Every address the phones asked for; those the world answers 404; those the game's own sockets would not open.
            public readonly List<string> Asked = new List<string>(), NotFound = new List<string>(), NotAllowed = new List<string>();
            /// wa-api's answers: "POST /v1/hello 200 ".
            public readonly ConcurrentQueue<string> Answers = new ConcurrentQueue<string>();

            public Front(string api, string match)
            {
                this.api = api;
                this.match = match;
            }

            /// The address as the world's front takes it: the local one, or null (404).
            string Way(string url, string start, string to)
            {
                Asked.Add(url);
                if (!ServerConfig.MayOpen(url))
                    NotAllowed.Add(url);
                if (url.StartsWith(start, StringComparison.Ordinal))
                    return to + url.Substring(url.IndexOf("/v1/", StringComparison.Ordinal));
                NotFound.Add(url);
                return null;
            }

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string to = Way(req.Url, World + "/v1/", api);
                if (to == null)
                {
                    answered.Enqueue(() => done(new HttpResp { Code = 404 }));
                    return;
                }
                string method = req.Method;
                byte[] body = method == "POST" ? new UTF8Encoding(false).GetBytes(req.Body ?? "") : null;
                string[] headers = (string[])req.Headers.Clone();
                Task.Run(() =>
                {
                    var resp = new HttpResp { Result = 2 };
                    try
                    {
                        LoopbackHttp.Answer r = LoopbackHttp.Send(method, to, headers, body, TimeSpan.FromSeconds(10));
                        string text = r.Text.Replace("ws://" + match.Substring("http://".Length) + "/", "wss://" + Host + "/");
                        resp = new HttpResp { Code = r.Code, Headers = r.Headers.ToArray(), Body = new UTF8Encoding(false).GetBytes(text) };
                        string err = r.Code == 200 ? "" : GV.Str((GodotJson.ParseString(text) as GDict)?.Get("err"));
                        Answers.Enqueue(method + " " + to.Substring(api.Length) + " " + GV.Str((long)r.Code) + " " + err);
                    }
                    catch (Exception)
                    {
                        // no answer: Result 2, code 0
                    }
                    answered.Enqueue(() => done(resp));
                });
            }

            /// The answers that came, on the test's thread (the game's frame loop).
            public void Process()
            {
                while (answered.TryDequeue(out Action a))
                    a();
            }

            public IWebSocketPeer NewWebSocket() => new Line(this);
            public IUdpPeer NewUdp() => null;

            public string SocketWay(string url) => Way(url, "wss://" + Host + "/v1/match/", "ws" + match.Substring("http".Length));
        }

        /// The game's socket on .NET's ClientWebSocket, read and written beside the test's frames.
        sealed class Line : IWebSocketPeer
        {
            readonly Front front;
            readonly ClientWebSocket ws = new ClientWebSocket();
            readonly ConcurrentQueue<byte[]> read = new ConcurrentQueue<byte[]>();
            Task sending = Task.CompletedTask;
            volatile bool open, ended, closing;
            volatile int code = -1;

            public Line(Front front) => this.front = front;

            public string[] SupportedProtocols { get; set; } = Array.Empty<string>();
            public string[] HandshakeHeaders { get; set; } = Array.Empty<string>();
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; } = 65535;
            public int OutboundBufferSize { get; set; } = 65535;
            public int MaxQueuedPackets { get; set; } = 4096;

            public int ConnectToUrl(string url)
            {
                string to = front.SocketWay(url);
                if (to == null)
                {
                    ended = true;
                    return 1;
                }
                ws.Options.Proxy = null;                // 127.0.0.1 only
                Task.Run(() => Read(new Uri(to)));
                return 0;
            }

            async Task Read(Uri to)
            {
                try
                {
                    await ws.ConnectAsync(to, CancellationToken.None).ConfigureAwait(false);
                    open = true;
                    var buffer = new byte[65536];
                    var message = new MemoryStream();
                    while (true)
                    {
                        WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None).ConfigureAwait(false);
                        if (r.MessageType == WebSocketMessageType.Close)
                        {
                            code = r.CloseStatus.HasValue ? (int)r.CloseStatus.Value : 1005;
                            break;
                        }
                        message.Write(buffer, 0, r.Count);
                        if (!r.EndOfMessage)
                            continue;
                        read.Enqueue(message.ToArray());
                        message.SetLength(0);
                    }
                }
                catch (Exception)
                {
                    // the line is gone: no close code (-1)
                }
                finally
                {
                    ended = true;
                }
            }

            void Then(Func<Task> step) => sending = sending.ContinueWith(_ => step(), TaskScheduler.Default).Unwrap();

            public void Poll() { }
            public WsState GetReadyState() => ended && read.IsEmpty ? WsState.Closed : closing ? WsState.Closing : open ? WsState.Open : WsState.Connecting;
            public int GetAvailablePacketCount() => read.Count;
            public byte[] GetPacket() => read.TryDequeue(out byte[] p) ? p : null;

            public int Send(byte[] data)
            {
                if (!open || closing || ended)
                    return 1;
                byte[] copy = (byte[])data.Clone();
                Then(() => ws.SendAsync(new ArraySegment<byte>(copy), WebSocketMessageType.Binary, true, CancellationToken.None));
                return 0;
            }

            public int GetCurrentOutboundBufferedAmount() => 0;

            public void Close(int closeCode = 1000, string reason = "")
            {
                if (closing)
                    return;
                closing = true;
                if (!open || closeCode < 0)
                    ws.Abort();
                else
                    Then(() => ws.CloseOutputAsync((WebSocketCloseStatus)closeCode, reason ?? "", CancellationToken.None));
            }

            public int GetCloseCode() => code;
            public string GetCloseReason() => "";
            public string GetSelectedProtocol() => "";
            public int GetHandshakeStatus() => 0;
        }

        // ------------------------------------------------------------------ the phones

        /// One phone of the build: a key made for the run, the game's server client, its search, its match and its numbers.
        sealed class Phone : ICloudLink
        {
            readonly CryptoKey key = GCrypto.GenerateRsa(2048);
            readonly string pem;
            public readonly TestLog Log = new TestLog();
            public readonly ServerApi Api;
            public readonly MatchSearch Search;
            public readonly MatchClient Client;
            public readonly MatchNetMeter Meter = new MatchNetMeter();
            public readonly List<string> Failures = new List<string>();

            public Phone(Front front)
            {
                pem = key.SaveToString(true);
                MyId = GStr.Left(GStr.Sha256Text(pem), 32);
                Api = new ServerApi(front, new MachineClock(), new MemoryFiles(), null, Log)
                {
                    Cloud = this, RecoveryPath = "user://world_recovery.json", BonusPath = "user://world_bonus.json",
                };
                Api.ShownForTests = () => false;
                Api.CfgT = 1.0e9;
                Api.OrdersChecked = true;
                Api.InTree = false;
                Search = new MatchSearch(Api);
                Search.Failed += Failures.Add;
                Client = new MatchClient(front);            // (no AllowLocalWs: a phone's client opens wss alone)
            }

            public string MyId { get; }
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => pem;
            public string SignText(string text) => GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(text), key));
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        /// The machine's clock (wa-api checks a call's time against its own).
        sealed class MachineClock : IClock
        {
            readonly Stopwatch since = Stopwatch.StartNew();
            public long TicksMs => since.ElapsedMilliseconds;
            public long TicksUs => since.ElapsedTicks * 1000000L / Stopwatch.Frequency;
            public double UnixTime => (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds;
            public long UnixMs => (long)(UnixTime * 1000.0);
        }

        // ------------------------------------------------------------------ the stack

        static string NodeOnPath() => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Where(dir => dir.Length > 0).Select(dir => Path.Combine(dir, "node")).FirstOrDefault(File.Exists);

        /// The stack on ports the system picks: its wa-api's address and its match server's.
        (string api, string match) StartStack()
        {
            string tree = ServerCode.Tree();
            if (tree == null || !File.Exists(Path.Combine(tree, "server", "match", "src", "node", "server.js")))
                Assert.Ignore("the server's code (LoneWolfArena/server) is not beside this Unity project");
            string node = NodeOnPath();
            if (node == null)
                Assert.Ignore("node is not on the PATH: the local match stack did not run here");
            string script = Path.Combine(tree, "Unity", "Goldens", "Match", "local_match.mjs");
            stack = Process.Start(new ProcessStartInfo(node, "--disable-warning=ExperimentalWarning \"" + script + "\" 0 0")
            {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(script),
            });
            Task<string> err = stack.StandardError.ReadToEndAsync();
            Task<string> line = stack.StandardOutput.ReadLineAsync();
            Assert.That(line.Wait(TimeSpan.FromSeconds(WaitS)), Is.True, "local_match.mjs listens within " + WaitS + " s");
            System.Text.RegularExpressions.Match m = Regex.Match(line.Result ?? "",
                "^local_match: api (http://127\\.0\\.0\\.1:[0-9]+) match (http://127\\.0\\.0\\.1:[0-9]+)$");
            Assert.That(m.Success, Is.True, "local_match.mjs: " + line.Result);
            err.ContinueWith(t => stackErr = t.Result, TaskScheduler.Default);
            return (m.Groups[1].Value, m.Groups[2].Value);
        }

        [TearDown]
        public void StopStack()
        {
            foreach (Phone p in phones)
                p.Client.Close();
            phones.Clear();
            TestWorldUrl.Take(null);
            if (stack == null)
                return;
            try
            {
                stack.StandardInput.Close();         // local_match.mjs stops when its stdin closes
                if (!stack.WaitForExit(5000))
                    stack.Kill();
                stack.WaitForExit();
            }
            finally
            {
                stack.Dispose();
                stack = null;
            }
        }

        /// The game's frames, every 10 ms of real time, until `done` or WaitS.
        void Frames(Front front, Stopwatch clock, Func<bool> done, string what)
        {
            double until = clock.Elapsed.TotalSeconds + WaitS, last = clock.Elapsed.TotalSeconds;
            while (!done())
            {
                double now = clock.Elapsed.TotalSeconds;
                Assert.That(now, Is.LessThan(until), what + ": " + string.Join(", ", front.Answers) + "\n" + stackErr);
                Thread.Sleep(10);
                front.Process();
                foreach (Phone p in phones)
                {
                    p.Api.Process(now - last);
                    p.Search.Process(now - last);
                    p.Client.Frame(now * 1000);
                    p.Meter.Step(MatchNetReading.Of(p.Client), now * 1000);
                }
                last = now;
            }
        }

        // ------------------------------------------------------------------ the tests

        [Test]
        public void TwoPhonesSignInFindEachOtherAndPlayOnOurServersBehindTheGate()
        {
            (string api, string match) = StartStack();
            var front = new Front(api, match);
            Assert.That(Build.Begin(World + "\n", "x"), Does.Contain("https://<host hidden>"));
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < 2; i++)
            {
                var p = new Phone(front);
                phones.Add(p);
                p.Search.Quick((int)MatchMode.Solo, MatchProtocol.Proto, MatchProtocol.Numbers);
            }

            // signed in and seated: wa-api took every signature, made over the path without the gate
            Frames(front, clock, () => phones.TrueForAll(p => p.Search.Seat != null || p.Failures.Count > 0), "both seated");
            Assert.That(phones.SelectMany(p => p.Failures), Is.Empty, string.Join(", ", front.Answers) + "\n" + stackErr);
            MatchSeat a = phones[0].Search.Seat, b = phones[1].Search.Seat;
            Assert.That(a.Room, Is.EqualTo(b.Room), "one room");
            Assert.That(a.Url, Is.EqualTo("wss://" + Host + "/v1/match/" + a.Room), "the seat's address, as a world names it");
            Assert.That(front.Answers.Where(x => x.EndsWith(" 401 sig", StringComparison.Ordinal)), Is.Empty);
            Assert.That(front.Answers.Where(x => x == "POST /v1/hello 200 "), Has.Exactly(2).Items, string.Join(", ", front.Answers));

            // the match: both come in with their tickets, it starts, and the sticks move the fighters
            foreach (Phone p in phones)
            {
                Assert.That(p.Client.Begin(p.Search.Seat.Url, p.Search.Seat.Ticket, clock.Elapsed.TotalMilliseconds), Is.EqualTo(MatchConnect.Ok));
                p.Client.Ready(true);
            }
            Frames(front, clock, () => phones.TrueForAll(p => p.Client.View.HasRound && p.Client.View.Phase != MatchPhase.Lobby && p.Client.Own.Has),
                "the match starts");
            MatchClient first = phones[0].Client;
            double x0 = first.Own.X, z0 = first.Own.Z;
            double playUntil = clock.Elapsed.TotalSeconds + 3.5;
            foreach (Phone p in phones)
                p.Client.Input.MoveY = 1.0;
            Frames(front, clock, () => clock.Elapsed.TotalSeconds >= playUntil && first.Clock.Pongs > 0, "3.5 s of play");
            double moved = Math.Sqrt((first.Own.X - x0) * (first.Own.X - x0) + (first.Own.Z - z0) * (first.Own.Z - z0));
            Assert.That(moved, Is.GreaterThan(1.0), "the match server moved the fighter by its inputs");

            // its numbers, as the debug overlay shows them and as the log gets them when the match is left
            string text = phones[0].Meter.Text;
            TestContext.WriteLine(text);
            Assert.That(text, Does.Match("^ping [0-9]+ ms  tick [0-9]+ [0-9]+/s\nsnap [0-9]+/s  lost [0-9]+  late [0-9]+$"));
            foreach (Phone p in phones)
                p.Client.Leave();
            Frames(front, clock, () => phones.TrueForAll(p => p.Client.Socket.State == MatchSocketState.Closed), "both leave");
            phones[0].Meter.Step(MatchNetReading.Of(null), clock.Elapsed.TotalMilliseconds);
            string summary = phones[0].Meter.TakeSummary();
            TestContext.WriteLine(summary);
            Assert.That(summary, Does.Match("^WolfArena: online match (over|left before its result): [0-9]+ s, ping [0-9]+ ms \\([0-9]+ to [0-9]+\\), "
                + "server tick [0-9]+\\.[0-9]/s, snapshots [0-9]+\\.[0-9]/s, lost [0-9]+, late [0-9]+, longest wait [0-9]+ ms, "
                + "phone stood still [0-9]+x, line lost and back 0x, [0-9]+ KB down, [0-9]+ KB up$"));

            // nothing but the world was asked for, by its front's three ways; no text of the phones names it
            Assert.That(front.NotFound, Is.Empty, "the world serves all this build asks for");
            Assert.That(front.NotAllowed, Is.Empty, "the game's own sockets would open all of it");
            Assert.That(front.Asked.Count(url => url.StartsWith("wss://", StringComparison.Ordinal)), Is.EqualTo(2), "two match lines");
            string said = string.Join("\n", phones.SelectMany(p => p.Log.Lines)) + text + summary;
            foreach (string secret in new[] { Host, Gate, a.Room, a.Ticket, phones[0].MyId, phones[1].MyId })
                Assert.That(said, Does.Not.Contain(secret));
        }

        /// The other way round: the same call signed over the path WITH the gate, which the world's server never sees, is refused.
        [Test]
        public void ACallSignedOverTheGateIsRefusedByOurServer()
        {
            (string api, string match) = StartStack();
            var front = new Front(api, match);
            Build.Begin(World, "x");
            var phone = new Phone(front);
            foreach (var (signedPath, code, err) in new[] { ("/" + Gate + "/v1/hello", 401, "sig"), ("/v1/hello", 200, "") })
            {
                string body = GodotJson.Stringify(new GDict { ["pk"] = phone.PublicKeyPem(), ["name"] = "A", ["v"] = 1L });
                long ts = new MachineClock().UnixMs;
                var headers = new[]
                {
                    "Content-Type: application/json", "X-WA-Id: " + phone.MyId, "X-WA-Ts: " + GV.Str(ts),
                    "X-WA-Sig: " + phone.SignText(ServerApi.SignedText("POST", signedPath, ts, body)),
                };
                HttpResp got = null;
                front.Send(new HttpReq { Method = "POST", Url = World + "/v1/hello", Headers = headers, Body = body }, r => got = r);
                var clock = Stopwatch.StartNew();
                while (got == null && clock.Elapsed.TotalSeconds < WaitS)
                {
                    Thread.Sleep(10);
                    front.Process();
                }
                Assert.That(got?.Code, Is.EqualTo(code), signedPath.Replace(Gate, "<gate>") + ": " + string.Join(", ", front.Answers));
                Assert.That(front.Answers.Last(), Is.EqualTo("POST /v1/hello " + GV.Str((long)code) + " " + err));
            }
        }
    }
}
