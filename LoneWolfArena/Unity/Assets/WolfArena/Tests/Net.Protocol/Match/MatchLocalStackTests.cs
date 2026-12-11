// online lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchLocalStackTests.cs (WolfArena.Net.Protocol.Tests).
// MatchClient end to end on THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs, which this test starts and stops: the
// real wa-api and the match server's real Node host, on 127.0.0.1 only), over real WebSockets (.NET's ClientWebSocket,
// behind a small IWebSocketPeer of the test's own: the game's UnityWebSocketPeer lives in an assembly these tests do not
// see). The stack's phones take the two seats of a 1 v 1 (POST /local/seats: tickets wa-api signed), two MatchClients
// play them (READY, then 3 s of INPUTs with the stick forward: the room moves the fighter), and LEAVE. The room then shows
// both left and counts none of their ticks early, twice, impossible or dropped, and the host reported no action (no ban,
// no kick for cheating). The engine-free half of the TeamArenaNet scene's PlayMode test, run by Tools/dotnet_test.sh on
// its own (that test needs the stack started beside the Unity run).
// Ignored where the server's code is not beside this Unity project (a Unity slot mirrors only the project) or node is
// not on the PATH.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    public class MatchLocalStackTests
    {
        const double WaitS = 20.0;

        Process stack;
        string stackErr = "";
        readonly List<MatchClient> clients = new List<MatchClient>();

        /// Godot's WebSocketPeer on .NET's ClientWebSocket, polled from the test's frames: a worker connects and reads
        /// every message into a queue; another sends what the frames queued, in order, the close last.
        sealed class ThreadWebSocket : IWebSocketPeer
        {
            readonly ClientWebSocket ws = new ClientWebSocket();
            readonly ConcurrentQueue<byte[]> read = new ConcurrentQueue<byte[]>();
            readonly BlockingCollection<byte[]> toSend = new BlockingCollection<byte[]>();
            readonly Queue<byte[]> packets = new Queue<byte[]>();
            volatile bool opened, ended, closing;
            volatile int endCode = -1;
            volatile string endReason = "";
            int closeCode = 1000;
            string closeReason = "";

            public string[] SupportedProtocols { get; set; } = Array.Empty<string>();
            public double HeartbeatInterval { get; set; }
            public int InboundBufferSize { get; set; } = 65535;
            public int OutboundBufferSize { get; set; } = 65535;
            public int MaxQueuedPackets { get; set; } = 4096;

            public int ConnectToUrl(string url)
            {
                ws.Options.Proxy = null;                // 127.0.0.1 only
                var uri = new Uri(url);
                Task.Run(() => Run(uri));
                return 0;
            }

            async Task Run(Uri uri)
            {
                try
                {
                    await ws.ConnectAsync(uri, CancellationToken.None).ConfigureAwait(false);
                    opened = true;
                    _ = Task.Factory.StartNew(SendAll, TaskCreationOptions.LongRunning);
                    var buffer = new byte[65536];
                    var message = new MemoryStream();
                    while (true)
                    {
                        WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None).ConfigureAwait(false);
                        if (r.MessageType == WebSocketMessageType.Close)
                        {
                            endCode = r.CloseStatus.HasValue ? (int)r.CloseStatus.Value : 1005;
                            endReason = r.CloseStatusDescription ?? "";
                            if (ws.State == WebSocketState.CloseReceived)
                                await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).ConfigureAwait(false);
                            break;
                        }
                        message.Write(buffer, 0, r.Count);
                        if (r.EndOfMessage)
                        {
                            read.Enqueue(message.ToArray());
                            message.SetLength(0);
                        }
                    }
                }
                catch (Exception)
                {
                    // the link dropped: no close code (Godot's -1)
                }
                finally
                {
                    ended = true;
                    toSend.CompleteAdding();
                }
            }

            void SendAll()
            {
                try
                {
                    foreach (byte[] data in toSend.GetConsumingEnumerable())
                    {
                        if (data != null)
                        {
                            ws.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, CancellationToken.None).GetAwaiter().GetResult();
                            continue;
                        }
                        if (closeCode < 0)
                            ws.Abort();
                        else
                            ws.CloseOutputAsync((WebSocketCloseStatus)closeCode, closeReason, CancellationToken.None).GetAwaiter().GetResult();
                        return;
                    }
                }
                catch (Exception)
                {
                    // the link dropped: the reader ends too
                }
            }

            public void Poll()
            {
                while (read.TryDequeue(out byte[] p))
                    packets.Enqueue(p);
            }

            public WsState GetReadyState()
            {
                if (ended && read.IsEmpty) return WsState.Closed;
                if (closing) return WsState.Closing;
                return opened ? WsState.Open : WsState.Connecting;
            }

            public int GetAvailablePacketCount() => packets.Count;
            public byte[] GetPacket() => packets.Count > 0 ? packets.Dequeue() : null;

            public int Send(byte[] data)
            {
                if (!opened || closing || ended) return 1;
                try
                {
                    toSend.Add((byte[])data.Clone());
                    return 0;
                }
                catch (InvalidOperationException)
                {
                    return 1;
                }
            }

            public int GetCurrentOutboundBufferedAmount() => 0;

            public void Close(int code = 1000, string reason = "")
            {
                if (closing) return;
                closing = true;
                closeCode = code;
                closeReason = reason ?? "";
                if (!opened)
                {
                    ws.Abort();
                    return;
                }
                try
                {
                    toSend.Add(null);
                }
                catch (InvalidOperationException)
                {
                    // already ended
                }
            }

            public int GetCloseCode() => endCode;
            public string GetCloseReason() => endReason;
            public string GetSelectedProtocol() => "";
        }

        sealed class ThreadNet : INetFactory
        {
            public IWebSocketPeer NewWebSocket() => new ThreadWebSocket();
            public IUdpPeer NewUdp() => null;
        }

        static string NodeOnPath()
        {
            string exe = Environment.OSVersion.Platform == PlatformID.Win32NT ? "node.exe" : "node";
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                if (dir.Length == 0)
                    continue;
                string candidate = Path.Combine(dir, exe);
                if (File.Exists(candidate))
                    return candidate;
            }
            return null;
        }

        // the stack on ports the system picks; its wa-api's address
        string StartStack()
        {
            string script = Path.Combine(MatchVectors.Folder, "local_match.mjs");
            string server = Path.GetFullPath(Path.Combine(MatchVectors.Folder, "..", "..", ".."));
            if (!File.Exists(Path.Combine(server, "server", "src", "index.js")) || !File.Exists(Path.Combine(server, "server", "match", "src", "node", "server.js")))
                Assert.Ignore("the server's code (LoneWolfArena/server) is not beside this Unity project (a Unity slot mirrors only the "
                    + "project): Tools/dotnet_test.sh runs the local match stack");
            string node = NodeOnPath();
            if (node == null)
                Assert.Ignore("node is not on the PATH: the local match stack did not run here");
            var start = new ProcessStartInfo(node, "--disable-warning=ExperimentalWarning \"" + script + "\" 0 0")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(script),
            };
            stack = Process.Start(start);
            Task<string> err = stack.StandardError.ReadToEndAsync();
            Task<string> line = stack.StandardOutput.ReadLineAsync();
            Assert.That(line.Wait(TimeSpan.FromSeconds(WaitS)), Is.True, "local_match.mjs listens within " + WaitS + " s");
            System.Text.RegularExpressions.Match m = Regex.Match(line.Result ?? "", "^local_match: api (http://127\\.0\\.0\\.1:[0-9]+) match http://127\\.0\\.0\\.1:[0-9]+$");
            if (!m.Success)
            {
                stack.StandardInput.Close();
                stack.WaitForExit(5000);
                Assert.Fail("local_match.mjs: " + line.Result + "\n" + (err.Wait(1000) ? err.Result : ""));
            }
            err.ContinueWith(t => stackErr = t.Result, TaskScheduler.Default);
            return m.Groups[1].Value;
        }

        [TearDown]
        public void StopStack()
        {
            foreach (MatchClient c in clients)
                c.Close();
            clients.Clear();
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

        static GDict Ask(HttpClient web, string url, string postJson = null)
        {
            HttpResponseMessage r = postJson == null
                ? web.GetAsync(url).GetAwaiter().GetResult()
                : web.PostAsync(url, new StringContent(postJson, new UTF8Encoding(false), "application/json")).GetAwaiter().GetResult();
            string text = r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            var data = GodotJson.ParseString(text) as GDict;
            Assert.That(data, Is.Not.Null, url + ": " + text);
            return data;
        }

        // the frames, every 10 ms of real time, until `done` or WaitS
        void Frames(Stopwatch clock, Func<bool> done, Action eachFrame, string what)
        {
            double until = clock.Elapsed.TotalMilliseconds + WaitS * 1000;
            while (!done())
            {
                Assert.That(clock.Elapsed.TotalMilliseconds, Is.LessThan(until), what + "\n" + stackErr);
                Thread.Sleep(10);
                eachFrame?.Invoke();
                double now = clock.Elapsed.TotalMilliseconds;
                foreach (MatchClient c in clients)
                    c.Frame(now);
            }
        }

        [Test]
        public void TwoClientsPlayAOneVOneOnTheLocalMatchServerAndLeaveWithNoTickEarlyOrTwice()
        {
            string api = StartStack();
            using var web = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(WaitS + 10) };
            var seats = (List<object>)Ask(web, api + "/local/seats", "{\"mode\":1,\"n\":2}").Get("seats");
            Assert.That(seats, Has.Count.EqualTo(2), "two seats\n" + stackErr);
            string room = GV.Str(((GDict)seats[0]).Get("room"));
            var accounts = new List<string>();
            var clock = Stopwatch.StartNew();
            var net = new ThreadNet();
            foreach (object o in seats)
            {
                var seat = (GDict)o;
                Assert.That(GV.Str(seat.Get("room")), Is.EqualTo(room), "one room");
                Assert.That(GV.Str(seat.Get("url")), Does.StartWith("ws://127.0.0.1:"));
                accounts.Add(GV.Str(seat.Get("account")));
                var c = new MatchClient(net) { AllowLocalWs = true };
                Assert.That(c.Begin(GV.Str(seat.Get("url")), GV.Str(seat.Get("ticket")), clock.Elapsed.TotalMilliseconds), Is.EqualTo(MatchConnect.Ok));
                c.Ready(true);
                clients.Add(c);
            }

            // the match starts: both here and READY, then the round
            Frames(clock, () => clients.TrueForAll(c => c.View.HasRound && c.View.Phase != MatchPhase.Lobby && c.Own.Has), null,
                "the match starts (" + string.Join(", ", clients.ConvertAll(c => c.Socket.ToString())) + ")");

            // 3 s of INPUTs, the stick forward
            MatchClient first = clients[0];
            double x0 = first.Own.X, z0 = first.Own.Z;
            double playUntil = clock.Elapsed.TotalMilliseconds + 3000;
            Frames(clock, () => clock.Elapsed.TotalMilliseconds >= playUntil, () =>
            {
                foreach (MatchClient c in clients)
                    c.Input.MoveY = 1.0;
            }, "3 s of INPUTs");
            double moved = Math.Sqrt((first.Own.X - x0) * (first.Own.X - x0) + (first.Own.Z - z0) * (first.Own.Z - z0));
            TestContext.WriteLine("the stick moved the fighter " + moved.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + " m on the room in 3 s; ticks given " + first.Clock.TicksGiven.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ", early rebases " + first.Clock.EarlyRebases.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.That(moved, Is.GreaterThan(1.0), "the room moved the fighter by its INPUTs (YOUR STATE)");
            Assert.That(first.Clock.TicksGiven, Is.GreaterThan(120), "the INPUTs' ticks");

            // LEAVE: the sockets close here at once; the room ends the slots a moment later
            foreach (MatchClient c in clients)
                c.Leave();
            foreach (MatchClient c in clients)
            {
                Assert.That(c.Socket.LeaveSent, Is.True, "LEAVE sent");
                Assert.That(c.Socket.State, Is.EqualTo(MatchSocketState.Closed));
            }
            GDict shown = null;
            double askUntil = clock.Elapsed.TotalMilliseconds + WaitS * 1000;
            while (true)
            {
                shown = Ask(web, api + "/local/room?id=" + Uri.EscapeDataString(room));
                var players = (List<object>)shown.Get("players");
                if (players.Count == 2 && players.TrueForAll(p => GV.Truthy(((GDict)p).Get("left"))))
                    break;
                Assert.That(clock.Elapsed.TotalMilliseconds, Is.LessThan(askUntil), "the room ends both slots after LEAVE: " + GodotJson.Stringify(shown));
                Thread.Sleep(100);
            }
            foreach (object o in (List<object>)shown.Get("players"))
            {
                var p = (GDict)o;
                string who = GV.Str(p.Get("account"));
                Assert.That(accounts, Does.Contain(who));
                var counts = (GDict)p.Get("counts");
                TestContext.WriteLine("the room's counts of slot " + GV.Int(p.Get("slot")).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "'s ticks: " + GodotJson.Stringify(counts));
                Assert.That(GV.Truthy(p.Get("joined")), Is.True);
                Assert.That(GV.Int(counts.Get("early", 0L)), Is.EqualTo(0), "no tick sent early");
                Assert.That(GV.Int(counts.Get("duplicate", 0L)), Is.EqualTo(0), "no tick sent twice");
                Assert.That(GV.Int(counts.Get("impossible", 0L)), Is.EqualTo(0), "no tick the room counts impossible");
                Assert.That(GV.Int(counts.Get("dropped", 0L)), Is.EqualTo(0), "no tick the room dropped");
            }
            GDict report = Ask(web, api + "/local/report");
            Assert.That((List<object>)report.Get("actions"), Is.Empty, "no ban, no kick for cheating: " + GodotJson.Stringify(report));
        }
    }
}
