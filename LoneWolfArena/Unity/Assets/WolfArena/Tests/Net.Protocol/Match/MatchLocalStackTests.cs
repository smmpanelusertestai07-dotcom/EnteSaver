// online lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchLocalStackTests.cs (WolfArena.Net.Protocol.Tests).
// MatchClient end to end on THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs, which this test starts and stops: the
// real wa-api and the match server's real Node host, on 127.0.0.1 only), over real WebSockets (.NET's ClientWebSocket,
// behind a small IWebSocketPeer of the test's own: the game's UnityWebSocketPeer lives in an assembly these tests do not
// see). The stack's phones take the two seats of a 1 v 1 (POST /local/seats: tickets wa-api signed), two MatchClients
// play them (READY, then 3 s of INPUTs with the stick forward: the room moves the fighter), and LEAVE. The room then shows
// both left and counts none of their ticks early, twice, impossible or dropped, and the host reported no action (no ban,
// no kick for cheating). The engine-free half of the TeamArenaNet scene's PlayMode test, run by Tools/dotnet_test.sh on
// its own (that test needs the stack started beside the Unity run). And the game's prediction of the player's own
// fighter (sp-net lane, STEP 2a: MatchPrediction on CARGO CAGE's world, as MatchSession gives it) on the real room: the
// first phone predicted while it circles about its spawn, turns, jumps and crouches, each snapshot's replay landing
// where the phone's own step had the fighter (within 1 mm: away from the spawn room's corners, where the two ports may
// part, MatchPredictionGoldenTests). And RECONNECT (sp-net lane, the way back OnlineMatch.Reconnect.cs takes): the first
// phone's line torn down in the round, the room holding its slot, a new socket on the same client with the seat's ticket
// taking it back, and the fighter predicted again on the new socket's ticks.
// Ignored where node is not on the PATH, or where the server's code is neither beside this Unity project nor named by
// LW_SERVER_CODE (a Unity slot mirrors only the project: `uwrun test` names the worktree's; ServerCode) [sp-release].
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

            /// The line torn down here with no close either way (a phone gone from Wi-Fi to mobile data): the reader
            /// ends with no code (Godot's -1).
            public void Drop() => ws.Abort();
        }

        sealed class ThreadNet : INetFactory
        {
            /// The newest socket made (the one a test drops).
            public ThreadWebSocket Last { get; private set; }
            public IWebSocketPeer NewWebSocket() => Last = new ThreadWebSocket();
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
            // (the worktree's own script in a Unity slot: its imports by relative path reach the server's code) [sp-release]
            string server = ServerCode.Tree();
            if (server == null || !File.Exists(Path.Combine(server, "server", "match", "src", "node", "server.js")))
                Assert.Ignore("the server's code (LoneWolfArena/server) is neither beside this Unity project nor named by "
                    + ServerCode.EnvName + " (a Unity slot mirrors only the project): Tools/dotnet_test.sh runs the local match stack");
            string script = Path.Combine(server, "Unity", "Goldens", "Match", "local_match.mjs");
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

        // a call to the stack (on the tests' own LoopbackHttp: .NET's HttpClient reaches no 127.0.0.1 from the Unity
        // Editor on a machine without IPv6) [sp-release]
        static GDict Ask(string url, string postJson = null)
        {
            LoopbackHttp.Answer r = postJson == null
                ? LoopbackHttp.Send("GET", url, null, null, TimeSpan.FromSeconds(WaitS + 10))
                : LoopbackHttp.Send("POST", url, new[] { "Content-Type: application/json" }, new UTF8Encoding(false).GetBytes(postJson),
                    TimeSpan.FromSeconds(WaitS + 10));
            string text = r.Text;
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

        // the row of `account` in the room as GET /local/room shows it
        static GDict RowOf(GDict shown, string account)
        {
            foreach (object o in (List<object>)shown.Get("players"))
            {
                var p = (GDict)o;
                if (GV.Str(p.Get("account")) == account)
                    return p;
            }
            Assert.Fail("the seat's account has no slot in the room: " + GodotJson.Stringify(shown));
            return null;
        }

        // the frames until the row of `account` (the room asked every fifth frame) is `ok`; the room as it was then
        GDict FramesUntilRow(Stopwatch clock, string api, string room, string account, Func<GDict, bool> ok,
            Action eachFrame, string what)
        {
            GDict shown = null;
            int asked = 0;
            Frames(clock, () =>
            {
                if (asked++ % 5 != 0)
                    return false;
                shown = Ask(api + "/local/room?id=" + Uri.EscapeDataString(room));
                return ok(RowOf(shown, account));
            }, eachFrame, what);
            return shown;
        }

        [Test]
        public void TwoClientsPlayAOneVOneOnTheLocalMatchServerAndLeaveWithNoTickEarlyOrTwice()
        {
            string api = StartStack();
            var seats = (List<object>)Ask(api + "/local/seats", "{\"mode\":1,\"n\":2}").Get("seats");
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
                shown = Ask(api + "/local/room?id=" + Uri.EscapeDataString(room));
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
            GDict report = Ask(api + "/local/report");
            Assert.That((List<object>)report.Get("actions"), Is.Empty, "no ban, no kick for cheating: " + GodotJson.Stringify(report));
        }

        [Test]
        public void TheGamesPredictionOfItsOwnFighterLandsWhereTheRealRoomPutsIt()
        {
            string api = StartStack();
            var seats = (List<object>)Ask(api + "/local/seats", "{\"mode\":1,\"n\":2}").Get("seats");
            Assert.That(seats, Has.Count.EqualTo(2), "two seats\n" + stackErr);
            var clock = Stopwatch.StartNew();
            var net = new ThreadNet();
            for (int i = 0; i < seats.Count; i++)
            {
                var seat = (GDict)seats[i];
                // the first phone predicts its fighter as the game does (MatchSession: CARGO CAGE's world)
                var c = new MatchClient(net, i == 0 ? MatchPrediction.OnMap() : null) { AllowLocalWs = true };
                Assert.That(c.Begin(GV.Str(seat.Get("url")), GV.Str(seat.Get("ticket")), clock.Elapsed.TotalMilliseconds), Is.EqualTo(MatchConnect.Ok));
                c.Ready(true);
                clients.Add(c);
            }
            Frames(clock, () => clients.TrueForAll(c => c.View.HasRound && c.View.Phase != MatchPhase.Lobby && c.Own.Has), null,
                "the match starts (" + string.Join(", ", clients.ConvertAll(c => c.Socket.ToString())) + ")");
            MatchClient first = clients[0];
            MatchPrediction p = first.Own.Prediction;
            Assert.That(p, Is.Not.Null);

            // 4 s about the spawn: the stick circling half pushed (a circle of under a metre), the look turning, a jump each
            // 100 frames, a crouch held for a while in every 150; the other phone still in its own spawn room
            int frames = 0, predicted = 0, ahead = 0, corrections = 0, wallSteps = -1;
            double worst = 0;
            double playUntil = clock.Elapsed.TotalMilliseconds + 4000;
            Frames(clock, () => clock.Elapsed.TotalMilliseconds >= playUntil, () =>
            {
                frames++;
                first.Input.MoveX = 0.5 * Math.Sin(frames / 20.0);
                first.Input.MoveY = 0.5 * Math.Cos(frames / 20.0);
                first.Input.Yaw = MatchClient.CargoSpawnAYaw + 0.5 * Math.Sin(frames / 90.0);
                first.Input.Stance = (byte)(frames % 150 > 110 ? MatchStance.Crouch : MatchStance.Stand);
                if (frames % 100 == 50)
                    first.Press(MatchButtons.Jump);
                if (!first.Own.Predicted)
                    return;
                predicted++;
                if (p.Seq != p.NewestSeq)
                    Assert.Fail("the prediction is behind the newest tick sent: " + p.Seq + " of " + p.NewestSeq);
                double dx = first.Own.TruthX - first.Own.Me.X, dz = first.Own.TruthZ - first.Own.Me.Z;
                if (dx * dx + dz * dz > 1e-6) ahead++;
                // after the first second predicted (the switch from YOUR STATE to the prediction is the one move the
                // fighter makes then), each correction is a snapshot's replay landing off the phone's own step
                if (predicted == 60)
                {
                    corrections = first.Own.Corrections;
                    wallSteps = (int)p.WallSteps;
                }
                else if (predicted > 60 && first.Own.Corrections != corrections)
                {
                    corrections = first.Own.Corrections;
                    worst = Math.Max(worst, first.Own.OffsetNow);
                }
            }, "4 s of INPUTs");
            string I(double v) => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
            TestContext.WriteLine(frames + " frames: " + predicted + " predicted (" + ahead + " ahead of YOUR STATE); " + p.Replays
                + " replays, " + p.Steps + " steps, " + (p.WallSteps - wallSteps) + " at a wall after the first second; "
                + "corrections " + first.Own.Corrections + " (the worst after the first second " + I(worst) + " m), cuts " + first.Own.Cuts
                + "; the weapon in hand " + first.Own.Me.Gun + " (hand " + (int)first.Own.Me.Hand + ")");
            Assert.That(predicted, Is.GreaterThan(frames / 2), "predicted while the round runs");
            Assert.That(p.Replays, Is.GreaterThan(30), "a replay on each snapshot");
            Assert.That(ahead, Is.GreaterThan(0), "in front of YOUR STATE while it moves");
            Assert.That(worst, Is.LessThan(0.001),
                "an honest phone: each snapshot's replay lands where its own step had the fighter");
            foreach (MatchClient c in clients)
                c.Leave();
        }

        [Test]
        public void ThePickedGunIsInBothFightersHandsOnTheRealRoomFromThePickOn()
        {
            // the 1 v 1's first round: the fists till the pick, then the room puts the gun in the hand itself. The phones' hand
            // and stance follow YOUR STATE, as the game's controls keep them while the player asks for nothing (MatchControls),
            // so the inputs on their way at the pick are from when it had the fists
            string api = StartStack();
            var seats = (List<object>)Ask(api + "/local/seats", "{\"mode\":1,\"n\":2}").Get("seats");
            Assert.That(seats, Has.Count.EqualTo(2), "two seats\n" + stackErr);
            var clock = Stopwatch.StartNew();
            var net = new ThreadNet();
            foreach (object o in seats)
            {
                var seat = (GDict)o;
                var c = new MatchClient(net) { AllowLocalWs = true };
                Assert.That(c.Begin(GV.Str(seat.Get("url")), GV.Str(seat.Get("ticket")), clock.Elapsed.TotalMilliseconds), Is.EqualTo(MatchConnect.Ok));
                c.Ready(true);
                clients.Add(c);
            }
            int frames = 0, others = 0;
            void Follow()
            {
                frames++;
                foreach (MatchClient c in clients)
                {
                    if (!c.View.HasMe || !c.View.Me.Alive)
                        continue;
                    if (c.View.Me.Hand != MatchKit.Gun)
                        others++;
                    c.Input.Hand = (byte)c.View.Me.Hand;
                    c.Input.Stance = (byte)c.View.Me.Stance;
                }
            }
            Frames(clock, () => clients.TrueForAll(c => c.View.HasMe && c.View.Me.AwaitingPick && c.Clock.Running), Follow,
                "the first round's pick (" + string.Join(", ", clients.ConvertAll(c => c.Socket.ToString())) + ")");
            double until = clock.Elapsed.TotalMilliseconds + 500;
            Frames(clock, () => clock.Elapsed.TotalMilliseconds >= until, Follow, "half a second with the fists");
            Assert.That(clients.TrueForAll(c => c.View.Me.Hand == MatchKit.Fists), Is.True, "the fists till the pick");

            MatchClient picker = clients.Find(c => c.View.Round.Picker == c.View.Slot);
            Assert.That(picker, Is.Not.Null, "one of the two picks");
            Assert.That(picker.Socket.SendPick(0), Is.True);
            Frames(clock, () => clients.TrueForAll(c => !c.View.Me.AwaitingPick), Follow, "the pick taken");
            Assert.That(clients.TrueForAll(c => c.View.Me.Hand == MatchKit.Gun), Is.True, "the gun in both hands");
            frames = others = 0;
            until = clock.Elapsed.TotalMilliseconds + 1500;
            Frames(clock, () => clock.Elapsed.TotalMilliseconds >= until, Follow, "1.5 s with the gun");
            TestContext.WriteLine(frames + " frames after the pick, " + others + " fighters' frames without the gun in hand");
            Assert.That(others, Is.EqualTo(0), "and it stays there: no input from before the pick takes it away");
            foreach (MatchClient c in clients)
                c.Leave();
        }

        /// The protocol's way back (design RECONNECT) on the real room, the client's socket taken down and opened again by
        /// hand here: the game's own way back (OnlineMatch.StepRejoin, the HUD's RECONNECTING...) on the same stack is
        /// TeamArenaNetEndTests.ALostLineComesBackOnTheSeatsTicket (PlayMode).
        [Test]
        public void ALostLineTakesItsSlotBackInTheRealRoomAndIsPredictedAgainOnTheNewSocketsTicks()
        {
            // RECONNECT on the real room (sp-net lane; OnlineMatch.Reconnect.cs takes the way back the same way): the first
            // phone's line dies in the round (the connection torn down with no close: a phone gone from Wi-Fi to mobile
            // data), its socket ends Dropped and the room holds the slot (away, not left); a new socket on the same client
            // with the seat's ticket takes it back (WELCOME again, next_seq on, the same match), and the fighter is
            // predicted again on the new socket's ticks, each snapshot's replay where the phone's own step had it
            string api = StartStack();
            var seats = (List<object>)Ask(api + "/local/seats", "{\"mode\":1,\"n\":2}").Get("seats");
            Assert.That(seats, Has.Count.EqualTo(2), "two seats\n" + stackErr);
            var seat0 = (GDict)seats[0];
            string room = GV.Str(seat0.Get("room")), account = GV.Str(seat0.Get("account"));
            var clock = Stopwatch.StartNew();
            var nets = new ThreadNet[seats.Count];
            for (int i = 0; i < seats.Count; i++)
            {
                var seat = (GDict)seats[i];
                nets[i] = new ThreadNet();
                var c = new MatchClient(nets[i], i == 0 ? MatchPrediction.OnMap() : null) { AllowLocalWs = true };
                Assert.That(c.Begin(GV.Str(seat.Get("url")), GV.Str(seat.Get("ticket")), clock.Elapsed.TotalMilliseconds), Is.EqualTo(MatchConnect.Ok));
                c.Ready(true);
                clients.Add(c);
            }
            Frames(clock, () => clients.TrueForAll(c => c.View.HasRound && c.View.Phase != MatchPhase.Lobby && c.Own.Has), null,
                "the match starts (" + string.Join(", ", clients.ConvertAll(c => c.Socket.ToString())) + ")");
            MatchClient first = clients[0];
            MatchPrediction p = first.Own.Prediction;
            int frames = 0;
            // the stick circling half pushed about the spawn, the look turning
            void Circle()
            {
                frames++;
                first.Input.MoveX = 0.5 * Math.Sin(frames / 20.0);
                first.Input.MoveY = 0.5 * Math.Cos(frames / 20.0);
                first.Input.Yaw = MatchClient.CargoSpawnAYaw + 0.5 * Math.Sin(frames / 90.0);
            }
            double playUntil = clock.Elapsed.TotalMilliseconds + 1500;
            Frames(clock, () => clock.Elapsed.TotalMilliseconds >= playUntil, Circle, "1.5 s of INPUTs");
            Assert.That(first.Own.Predicted, Is.True, "predicted in the round");
            uint before = first.Packer.LastSeq;
            int welcomes = first.View.Welcomes, connects = first.Socket.Connects, cuts = first.Own.Cuts, resets = first.RoundResets;

            // the line dies: the socket ends Dropped, the fighter stays drawn, the room holds the slot
            nets[0].Last.Drop();
            Frames(clock, () => first.Socket.End != MatchSocketEnd.None, Circle, "the lost line ends the socket");
            Assert.That(first.Socket.End, Is.EqualTo(MatchSocketEnd.Dropped));
            Assert.That(first.Own.Has, Is.True, "the fighter is still drawn");
            GDict away = FramesUntilRow(clock, api, room, account, row => !GV.Truthy(row.Get("here")), Circle,
                "the room sees the slot away");
            Assert.That(GV.Truthy(RowOf(away, account).Get("left")), Is.False, "held, not left");

            // the way back: a new socket on the same client with the seat's ticket
            Assert.That(first.Socket.Connect(GV.Str(seat0.Get("url")), GV.Str(seat0.Get("ticket")), clock.Elapsed.TotalMilliseconds),
                Is.EqualTo(MatchConnect.Ok));
            Frames(clock, () => first.Socket.Welcomed && first.Own.Predicted, Circle, "back in the match and predicted (" + first.Socket + ")");
            Assert.That(first.View.Welcomes, Is.EqualTo(welcomes + 1), "the room's WELCOME on the new socket");
            Assert.That(first.Socket.Connects, Is.EqualTo(connects + 1), "the same client's next socket");
            Assert.That(first.Own.Cuts, Is.GreaterThan(cuts), "the new socket's first YOUR STATE: a cut");
            Assert.That(first.RoundResets, Is.EqualTo(resets), "and no new round: the look and what is held stay the player's");
            Assert.That(first.View.Phase == MatchPhase.Prep || first.View.Phase == MatchPhase.Fight, Is.True,
                "the same match's round: " + first.View.Phase);

            // 3 s more on the new socket, the corrections measured after its first second predicted
            int predicted = 0, corrections = 0;
            double worst = 0;
            playUntil = clock.Elapsed.TotalMilliseconds + 3000;
            Frames(clock, () => clock.Elapsed.TotalMilliseconds >= playUntil, () =>
            {
                Circle();
                if (!first.Own.Predicted)
                    return;
                predicted++;
                if (p.Seq != p.NewestSeq)
                    Assert.Fail("the prediction is behind the newest tick sent: " + p.Seq + " of " + p.NewestSeq);
                if (predicted == 60)
                    corrections = first.Own.Corrections;
                else if (predicted > 60 && first.Own.Corrections != corrections)
                {
                    corrections = first.Own.Corrections;
                    worst = Math.Max(worst, first.Own.OffsetNow);
                }
            }, "3 s of INPUTs on the way back");
            GDict shown = Ask(api + "/local/room?id=" + Uri.EscapeDataString(room));
            GDict back = RowOf(shown, account);
            var counts = (GDict)back.Get("counts");
            string I(double v) => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
            TestContext.WriteLine("back: WELCOMEs " + first.View.Welcomes + ", seq " + before + " before the loss, " + first.Packer.LastSeq
                + " now; " + predicted + " frames predicted on the new socket, the worst correction after its first second "
                + I(worst) + " m; the room's counts of the slot " + GodotJson.Stringify(counts));
            Assert.That(first.Socket.End, Is.EqualTo(MatchSocketEnd.None), "the new socket plays on");
            Assert.That(first.Packer.LastSeq, Is.GreaterThan(before), "the seqs go on from the WELCOME's next_seq");
            Assert.That(predicted, Is.GreaterThan(120), "predicted on the new socket");
            Assert.That(worst, Is.LessThan(0.001), "each snapshot's replay lands where the phone's own step had the fighter");
            Assert.That(GV.Truthy(back.Get("here")), Is.True, "the slot taken back");
            Assert.That(GV.Truthy(back.Get("left")), Is.False, "never counted as left");
            Assert.That(GV.Int(counts.Get("early", 0L)), Is.EqualTo(0), "no tick sent early");
            Assert.That(GV.Int(counts.Get("duplicate", 0L)), Is.EqualTo(0), "no tick sent twice");
            Assert.That(GV.Int(counts.Get("impossible", 0L)), Is.EqualTo(0), "no tick the room counts impossible");
            Assert.That(GV.Int(counts.Get("dropped", 0L)), Is.EqualTo(0), "no tick the room dropped");
            GDict report = Ask(api + "/local/report");
            Assert.That((List<object>)report.Get("actions"), Is.Empty, "no ban, no kick for cheating: " + GodotJson.Stringify(report));
            foreach (MatchClient c in clients)
                c.Leave();
        }
    }
}
