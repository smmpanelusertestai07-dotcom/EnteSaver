// online lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchLocalStackTests.cs (WolfArena.Net.Protocol.Tests).
// MatchClient end to end on THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs, which this test starts and stops: the
// real wa-api and the match server's real Node host, on 127.0.0.1 only; run by local_match_measured.mjs, which also says
// how well the machine ran the room), over real WebSockets (.NET's ClientWebSocket, behind a small IWebSocketPeer of the
// test's own: the game's UnityWebSocketPeer lives in an assembly these tests do not see). The stack's phones take the two
// seats of a 1 v 1 (POST /local/seats: tickets wa-api signed), two MatchClients play them (READY, then 180 ticks of INPUTs
// with the stick forward: the room moves the fighter), and LEAVE. The room then shows both left and counts none of their
// ticks early, twice, impossible or dropped, and the host reported no action (no ban, no kick for cheating). The
// engine-free half of the TeamArenaNet scene's PlayMode test, run by Tools/dotnet_test.sh on its own (that test needs the
// stack started beside the Unity run). And the game's prediction of the player's own fighter (sp-net lane, STEP 2a:
// MatchPrediction on CARGO CAGE's world, as MatchSession gives it) on the real room: the first phone predicted while it
// walks round the middle of its spawn room, turns, jumps and crouches, each snapshot's replay landing where the phone's own
// step had the fighter (within 1 mm: away from the room's walls and corners, where the two ports may part,
// MatchPredictionGoldenTests). And RECONNECT (sp-net lane, the way back OnlineMatch.Reconnect.cs takes): the first phone's
// line torn down in the round, the room holding its slot, a new socket on the same client with the seat's ticket taking it
// back, and the fighter predicted again on the new socket's ticks.
//
// THE MACHINE. Room and phones play by the clock here, so a machine too busy to run them holds them up as nothing holds up
// a match on a phone and a server of its own: the room steps a tick before the phone's INPUT for it came (with the last
// one it has: the fighter is then where no prediction could put it), and after a long stall it skips its own ticks (those
// the phone sent for them come early). What is measured then is the machine. So the tests go by what the room and the
// client themselves count, never by how much time went by:
// - they play until ticks were given or a state is there; a limit in seconds (Frames) only ends a test that hangs;
// - the room is asked for its counts beside the frames (RoomWatch), with how long its process was held up; this process
//   measures its own frames and sends. A stretch in which the room missed a tick of the phone's is not judged, and the
//   measured part goes on a second after it, until as many ticks were judged as it takes (Measured);
// - only a hold-up that was measured excuses a missed or an early tick: with none, the phone's clock is wrong, and the test
//   fails there. An impossible tick and one the room dropped have no excuse at all.
// - a match whose room put a phone out because the machine stood still for 4 s of it is played again (Played).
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
        // Ends a test that hangs, nothing else (it was 20 s: a machine too busy to start node within them failed tests that
        // measure nothing of it). Frames counts a frame's time in it up to MostFrameMs: a process that stood still did not wait.
        const double WaitS = 60.0;
        const double MostFrameMs = 100;
        const double FrameMs = 10;

        Process stack;
        string stackErr = "";
        string measured;                                // local_match_measured.mjs's own address
        readonly List<MatchClient> clients = new List<MatchClient>();
        readonly List<ThreadNet> nets = new List<ThreadNet>();
        RoomWatch watch;
        MatchClient lost;                               // the one whose line a test tears down
        double frameAt = double.NaN;                    // the last frame's time
        double took = FrameMs;                          // and how long after the one before it came, ms

        /// Godot's WebSocketPeer on .NET's ClientWebSocket, polled from the test's frames: a worker connects and reads
        /// every message into a queue; another sends what the frames queued, in order, the close last.
        sealed class ThreadWebSocket : IWebSocketPeer
        {
            readonly ClientWebSocket ws = new ClientWebSocket();
            readonly ConcurrentQueue<byte[]> read = new ConcurrentQueue<byte[]>();
            readonly BlockingCollection<(byte[] Data, long At)> toSend = new BlockingCollection<(byte[], long)>();
            long sendTicks;                             // the longest a message waited to be sent since it was last asked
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
                    foreach ((byte[] data, long at) in toSend.GetConsumingEnumerable())
                    {
                        if (data != null)
                        {
                            ws.SendAsync(new ArraySegment<byte>(data), WebSocketMessageType.Binary, true, CancellationToken.None).GetAwaiter().GetResult();
                            long waited = Stopwatch.GetTimestamp() - at;
                            if (waited > Interlocked.Read(ref sendTicks))
                                Interlocked.Exchange(ref sendTicks, waited);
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

            /// The longest one of its messages waited to be sent since the last call, ms.
            public double SendHeldMs() => Interlocked.Exchange(ref sendTicks, 0) * 1000.0 / Stopwatch.Frequency;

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
                    toSend.Add(((byte[])data.Clone(), Stopwatch.GetTimestamp()));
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
                    toSend.Add((null, 0));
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
            public readonly List<ThreadWebSocket> Made = new List<ThreadWebSocket>();
            /// The newest socket made (the one a test drops).
            public ThreadWebSocket Last => Made[Made.Count - 1];
            public IWebSocketPeer NewWebSocket()
            {
                Made.Add(new ThreadWebSocket());
                return Last;
            }
            public IUdpPeer NewUdp() => null;
        }

        // HELD UP (THE MACHINE). An INPUT has a tick to spare when it reaches the room (MatchClock, WHERE AN INPUT STARTS), and
        // the phone knows the room's clock to half a tick (HALF A TICK): a frame, a send and the room's process late by more
        // than the other half, together, can make a tick come late.
        const double LateMs = 500.0 / MatchProtocol.TickHz;
        // The room makes up for a stall of 6 ticks at once (room.js CATCH_UP) and skips the rest of a longer one: only then can
        // a tick come early that the phone sent when it should, and a few twice as the phone goes back for them (MatchClock,
        // THE LINE AT ITS BEST).
        const double SkipMs = 6000.0 / MatchProtocol.TickHz;
        // For so long a hold-up may be felt: the phone's clock finds its place again by 2 % of its pace, 3 ticks in 2.5 s, and
        // asks the room for its tick every 2 s.
        const double FeltMs = 5000;
        // Stalls of 4 s in all make 240 ticks come early, and the room puts the phone out as one that cheats (room.js BAD_TICKS);
        // the phone gives up a room silent for 5 s (MatchSocket.SilentMs). A tenth less: the measures miss a little.
        const double StoodStillMs = 3600;

        /// The machine stood still for so long that the match ended by it, or did not get on (Played).
        sealed class StoodStill : Exception
        {
            public StoodStill(string how) : base(how)
            {
            }
        }

        /// What the room counts of its players' ticks while a test plays in it, and what held its process or this one up
        /// (THE MACHINE): asked for beside the frames four times a second, a call on their thread would hold them up itself.
        sealed class RoomWatch
        {
            const double EveryMs = 250;
            static readonly string[] EarlyOrTwice = { "early", "duplicate" };
            readonly string url;
            readonly Dictionary<string, GDict> rows = new Dictionary<string, GDict>();
            Task<GDict> asked;
            double askedAt = double.NegativeInfinity;
            double frames, sends;                       // the longest hold-ups of this process since the last answer
            double late = double.NegativeInfinity;      // when a hold-up of LateMs was last seen, and one of SkipMs
            double skip = double.NegativeInfinity;
            double worst, stood;                        // the longest hold-up, and all of SkipMs and more together
            long skipped;

            public RoomWatch(string url) => this.url = url;

            /// How long the machine stood still in this match, ms (hold-ups of SkipMs and more, or the ticks the room skipped).
            public double Stood => Math.Max(stood, skipped * 1000.0 / MatchProtocol.TickHz);

            /// A call goes out now; its answer was read.
            public Action Asking;
            public Action<double> Answered;

            /// When the call went whose answer is the last one read.
            public double SaidAt { get; private set; } = double.NegativeInfinity;

            /// How long this process's frames were held up, all together, ms.
            public double FramesHeld { get; private set; }

            /// The row of `account` in the last answer: {slot, account, joined, left, here, counts}.
            public GDict Row(string account)
            {
                Assert.That(rows.TryGetValue(account, out GDict row), Is.True, "the seat's account has a slot in the room");
                return row;
            }

            static long Count(GDict row, string what) => GV.Int(((GDict)row.Get("counts")).Get(what, 0L));

            /// How many ticks of the phone's the room stepped without it so far.
            public long Missed(string account) => rows.TryGetValue(account, out GDict row)
                ? Count(row, "missing") + Count(row, "late") + Count(row, "early") : 0;

            /// Whether a tick may have come late because the machine held something up.
            public bool LateExcused(double nowMs) => nowMs - late <= FeltMs;

            public override string ToString() => "held up " + Text(worst) + " ms at the longest (this process's frames "
                + Text(FramesHeld) + " ms in all), the room skipped " + Text(skipped) + " of its ticks";

            /// After each frame: how long it and the messages it sent were held up.
            public void Frame(double nowMs, double frameHeld, double sendHeld)
            {
                frames = Math.Max(frames, frameHeld);
                sends = Math.Max(sends, sendHeld);
                if (frameHeld > LateMs)
                    FramesHeld += frameHeld;
                if (asked != null)
                {
                    if (asked.IsCompleted)
                        Read(asked.GetAwaiter().GetResult(), nowMs);
                    return;
                }
                if (nowMs - askedAt < EveryMs)
                    return;
                askedAt = nowMs;
                Asking?.Invoke();
                asked = Task.Run(() => Ask(url));
            }

            /// The room as it is now, asked here and waited for (no frames run any more).
            public void AskNow(double nowMs)
            {
                if (asked != null)
                    Read(asked.GetAwaiter().GetResult(), nowMs);
                askedAt = nowMs;
                Asking?.Invoke();
                Read(Ask(url), nowMs);
            }

            void Read(GDict said, double nowMs)
            {
                asked = null;
                SaidAt = askedAt;
                double held = Math.Max(0, frames) + sends + GV.Float(said.Get("held_ms"));
                frames = sends = 0;
                worst = Math.Max(worst, held);
                long skippedNow = GV.Int(said.Get("skipped"));
                if (held > LateMs)
                    late = nowMs;
                if (held > SkipMs || skippedNow > skipped)
                    skip = nowMs;
                if (held > SkipMs)
                    stood += held;
                skipped = skippedNow;
                foreach (object o in (List<object>)said.Get("players"))
                {
                    var row = (GDict)o;
                    string account = GV.Str(row.Get("account"));
                    string who = "slot " + Text(GV.Int(row.Get("slot"))) + ": " + GodotJson.Stringify(row.Get("counts")) + "; " + this;
                    Assert.That(Count(row, "impossible"), Is.EqualTo(0), "no tick the room counts impossible: " + who);
                    Assert.That(Count(row, "dropped"), Is.EqualTo(0), "no tick the room dropped: " + who);
                    rows.TryGetValue(account, out GDict before);
                    foreach (string what in EarlyOrTwice)
                    {
                        if (Count(row, what) > (before == null ? 0 : Count(before, what)) && nowMs - skip > FeltMs)
                            Assert.Fail("a tick sent " + what + " though nothing held the room or this process up: " + who);
                    }
                    rows[account] = row;
                }
                Answered?.Invoke(nowMs);
            }

            static string Text(double v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

            /// The call under way ends before the stack does.
            public void End()
            {
                try
                {
                    asked?.Wait(2000);
                }
                catch (AggregateException)
                {
                    // the stack went first
                }
            }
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
            string script = Path.Combine(server, "Unity", "Goldens", "Match", "local_match_measured.mjs");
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
            string Said(string pattern)
            {
                Task<string> line = stack.StandardOutput.ReadLineAsync();
                Assert.That(line.Wait(TimeSpan.FromSeconds(WaitS)), Is.True, "local_match_measured.mjs listens");
                System.Text.RegularExpressions.Match m = Regex.Match(line.Result ?? "", pattern);
                if (!m.Success)
                {
                    stack.StandardInput.Close();
                    stack.WaitForExit(5000);
                    Assert.Fail("local_match_measured.mjs: " + line.Result + "\n" + (err.Wait(1000) ? err.Result : ""));
                }
                return m.Groups[1].Value;
            }
            measured = Said("^local_match_measured: (http://127\\.0\\.0\\.1:[0-9]+)$");
            string api = Said("^local_match: api (http://127\\.0\\.0\\.1:[0-9]+) match http://127\\.0\\.0\\.1:[0-9]+$");
            err.ContinueWith(t => stackErr = t.Result, TaskScheduler.Default);
            return api;
        }

        [TearDown]
        public void StopStack()
        {
            foreach (MatchClient c in clients)
                c.Close();
            clients.Clear();
            nets.Clear();
            watch?.End();
            watch = null;
            lost = null;
            frameAt = double.NaN;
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

        // A match that did not go as it should: the machine's doing when it stood still for so long in it, else a fault.
        void NotPlayed(string how)
        {
            if (watch != null && watch.Stood >= StoodStillMs)
                throw new StoodStill(how);
            Assert.Fail(how);
        }

        // A match no one here ended.
        void Ended(MatchClient c, double nowMs)
        {
            watch.AskNow(nowMs);
            NotPlayed("the match ended for a phone that plays it (" + c.Socket + "; " + watch + ")");
        }

        /// Plays `match` on the stack; again, on a new one, when the machine stood still for so long in it that it ended or did
        /// not get on (NotPlayed).
        void Played(Action<string> match)
        {
            for (int left = 4; ; left--)
            {
                try
                {
                    match(StartStack());
                    return;
                }
                catch (StoodStill e)
                {
                    if (left == 0)
                        Assert.Fail("the machine let none of 5 matches be played: " + e.Message);
                    TestContext.WriteLine("played again: " + e.Message);
                    StopStack();
                }
            }
        }

        // the frames, one every FrameMs, until `done` (WaitS ends a test that hangs)
        void Frames(Stopwatch clock, Func<bool> done, Action eachFrame, string what)
        {
            double waited = 0;
            while (!done())
            {
                if (waited >= WaitS * 1000)
                    NotPlayed(what + ": not within " + WaitS + " s (" + watch + ")\n" + stackErr);
                Thread.Sleep((int)FrameMs);
                double now = clock.Elapsed.TotalMilliseconds;
                took = double.IsNaN(frameAt) ? FrameMs : now - frameAt;
                frameAt = now;
                eachFrame?.Invoke();
                foreach (MatchClient c in clients)
                {
                    c.Frame(now);
                    if (c.Socket.End != MatchSocketEnd.None && c != lost)
                        Ended(c, now);
                }
                double sent = 0;
                foreach (ThreadNet net in nets)
                    foreach (ThreadWebSocket s in net.Made)
                        sent = Math.Max(sent, s.SendHeldMs());
                waited += Math.Min(took, MostFrameMs);
                watch?.Frame(now, took - FrameMs, sent);
            }
        }

        /// The stack's two phones in their seats of a 1 v 1, both READY, a RoomWatch on their room, until the match has
        /// started; `predicts`: the first phone predicts its fighter as the game does (MatchSession: CARGO CAGE's world).
        List<GDict> TwoSeatedPhones(string api, Stopwatch clock, bool predicts)
        {
            GDict given = Ask(api + "/local/seats", "{\"mode\":1,\"n\":2}");
            for (int left = 3; left > 0 && GV.Str(given.Get("err")) == "wait"; left--)
                given = Ask(api + "/local/seats", "{\"mode\":1,\"n\":2}");      // (not seated within its 20 s: a busy machine)
            Assert.That(given.Has("seats"), Is.True, "two seats: " + GodotJson.Stringify(given) + "\n" + stackErr);
            List<GDict> seats = ((List<object>)given.Get("seats")).ConvertAll(o => (GDict)o);
            Assert.That(seats, Has.Count.EqualTo(2), "two seats\n" + stackErr);
            string room = GV.Str(seats[0].Get("room"));
            watch = new RoomWatch(measured + "/?room=" + Uri.EscapeDataString(room));
            foreach (GDict seat in seats)
            {
                Assert.That(GV.Str(seat.Get("room")), Is.EqualTo(room), "one room");
                Assert.That(GV.Str(seat.Get("url")), Does.StartWith("ws://127.0.0.1:"));
                var net = new ThreadNet();
                nets.Add(net);
                var c = new MatchClient(net, predicts && clients.Count == 0 ? MatchPrediction.OnMap() : null) { AllowLocalWs = true };
                Assert.That(c.Begin(GV.Str(seat.Get("url")), GV.Str(seat.Get("ticket")), clock.Elapsed.TotalMilliseconds), Is.EqualTo(MatchConnect.Ok));
                c.Ready(true);
                clients.Add(c);
            }
            Frames(clock, () => clients.TrueForAll(c => c.View.HasRound && c.View.Phase != MatchPhase.Lobby && c.Own.Has && c.Clock.Running), null,
                "the match starts (" + string.Join(", ", clients.ConvertAll(c => c.Socket.ToString())) + ")");
            return seats;
        }

        // How many ticks of the phone's a measured part judges (3 s of them), and how many after the start, or after the room
        // missed one, nothing is judged (the switch from YOUR STATE to the prediction is the one move the fighter makes then,
        // and a correction is drawn over SmoothMs), nor after YOUR STATE has another weapon in the hand: nobody picks here, so
        // the room puts a gun there as the fight starts, 15 s after the round, and the fighter runs at the gun's pace from that
        // very tick on; the phone cannot know before. In MostTicks of the room's it must be done: the first round lasts 2
        // minutes, and its zone reaches the spawn rooms after more than one.
        const int JudgedTicks = 180;
        const int SettleTicks = 60;
        const int MostTicks = 60 * MatchProtocol.TickHz;

        // CARGO CAGE's spawn_a, the middle of the first phone's spawn room (its walls 1.6 m away and more), and how far from it
        // the fighter walks round it.
        const double RoomX = -23.0, RoomZ = 0.0;
        const double RoundM = 0.5;

        /// The stick half pushed and the look turning, so that the phone's fighter walks round the middle of its spawn room: it
        /// is steered by where it stands, not by the frames gone by. On a busy machine those took it to the walls (a long
        /// frame gives all its ticks one INPUT, and the room plays the last one on while none comes), and there the two ports
        /// may part: by millimetres, jumping in a corner by up to a quarter metre (MatchPredictionGoldenTests judges that).
        void WalkRound(MatchClient c)
        {
            double turned = c.Clock.TicksGiven / 54.0;
            double yaw = MatchClient.CargoSpawnAYaw + 0.5 * Math.Sin(turned);
            double x = c.Own.Me.X - RoomX, z = c.Own.Me.Z - RoomZ;
            double ahead = Math.Atan2(z, x) + 0.8;                          // the point of the round to walk to
            double toX = RoundM * Math.Cos(ahead) - x, toZ = RoundM * Math.Sin(ahead) - z;
            double push = took > MostFrameMs ? 0.0 : 0.5 / Math.Sqrt(toX * toX + toZ * toZ);    // (never at that point: 0.8 rad on)
            c.Input.Yaw = yaw;
            c.Input.MoveX = push * (Math.Cos(yaw) * toX - Math.Sin(yaw) * toZ);
            c.Input.MoveY = push * (-Math.Sin(yaw) * toX - Math.Cos(yaw) * toZ);
        }

        /// What the frames of a stretch saw of a phone's prediction of its own fighter.
        struct Seen
        {
            public int Frames, Predicted, Ahead, Cuts;
            public long Ticks, Replays;
            public double Worst;                        // the longest correction, m

            public void Add(in Seen s)
            {
                Frames += s.Frames;
                Predicted += s.Predicted;
                Ahead += s.Ahead;
                Cuts += s.Cuts;
                Ticks += s.Ticks;
                Replays += s.Replays;
                Worst = Math.Max(Worst, s.Worst);
            }

            public override string ToString() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} ticks in {1} frames judged: {2} predicted, {3} ahead of YOUR STATE, {4} replays, the worst correction {5:0.######} m, {6} cuts",
                Ticks, Frames, Predicted, Ahead, Replays, Worst, Cuts);
        }

        /// Plays on, `play` each frame, until JudgedTicks of the phone's ticks were judged (THE MACHINE): what its frames see
        /// counts once the room said that it missed none of its ticks up to there.
        Seen Measured(Stopwatch clock, MatchClient c, string account, Action play)
        {
            MatchPrediction p = c.Own.Prediction;
            Seen judged = default, asked = default, open = default;
            int spoiled = 0, corrections = c.Own.Corrections, cuts = c.Own.Cuts;
            long missed = watch.Missed(account), from = c.View.Me.Tick;
            long given = c.Clock.TicksGiven, replays = p.Replays, walls = p.WallSteps, settled = given + SettleTicks;
            MatchKit hand = c.Own.Me.Hand;
            long begun = settled, askedGiven = 0, beforeGiven = 0;  // (the ticks given as a call to the room went, and the one before it)
            watch.Asking = () =>
            {
                asked = open;
                open = default;
                beforeGiven = askedGiven;
                askedGiven = given;
            };
            watch.Answered = now =>
            {
                long more = watch.Missed(account) - missed;
                missed += more;
                if (more == 0)
                {
                    judged.Add(asked);
                    asked = default;
                    return;
                }
                bool judging = asked.Frames + open.Frames > 0;
                if (judging)
                    spoiled++;
                // (after the first second while it settles too: a clock that is late for a while does not wait it out there)
                if ((judging || beforeGiven >= begun) && !watch.LateExcused(now))
                    Assert.Fail("the room missed " + more + " of the phone's ticks though nothing was held up: its clock is late ("
                        + GodotJson.Stringify(watch.Row(account).Get("counts")) + "; " + watch + ")");
                asked = open = default;
                settled = c.Clock.TicksGiven + SettleTicks;
            };
            try
            {
                Frames(clock, () => judged.Ticks >= JudgedTicks, () =>
                {
                    play();
                    if (c.Own.Predicted && p.Seq != p.NewestSeq)
                        Assert.Fail("the prediction is behind the newest tick sent: " + p.Seq + " of " + p.NewestSeq);
                    long ticks = c.Clock.TicksGiven - given, replayed = p.Replays - replays;
                    given += ticks;
                    replays += replayed;
                    bool corrected = c.Own.Corrections != corrections;
                    corrections = c.Own.Corrections;
                    int cut = c.Own.Cuts - cuts;
                    cuts += cut;
                    if (c.View.Me.Tick - from > MostTicks)
                        NotPlayed("no " + JudgedTicks + " of the phone's ticks could be judged in " + MostTicks + " of the room's: " + judged
                            + "; " + spoiled + " stretches spoiled; " + GodotJson.Stringify(watch.Row(account).Get("counts")) + "; " + watch);
                    if (p.WallSteps != walls || c.Own.Me.Hand != hand)
                        settled = given + SettleTicks;              // (a stall took it there: WalkRound; or the fight starts)
                    walls = p.WallSteps;
                    hand = c.Own.Me.Hand;
                    if (given < settled)
                        return;
                    open.Frames++;
                    open.Ticks += ticks;
                    open.Replays += replayed;
                    open.Cuts += cut;
                    if (corrected)
                        open.Worst = Math.Max(open.Worst, c.Own.OffsetNow);
                    if (!c.Own.Predicted)
                        return;
                    open.Predicted++;
                    double dx = c.Own.TruthX - c.Own.Me.X, dz = c.Own.TruthZ - c.Own.Me.Z;
                    if (dx * dx + dz * dz > 1e-6)
                        open.Ahead++;
                }, "the measured part");
            }
            finally
            {
                watch.Asking = null;
                watch.Answered = null;
            }
            TestContext.WriteLine(judged + "; " + spoiled + " stretches spoiled; " + watch + "; the room's counts of the slot "
                + GodotJson.Stringify(watch.Row(account).Get("counts")));
            Assert.That(judged.Predicted, Is.EqualTo(judged.Frames), "predicted in every frame while the round runs");
            Assert.That(judged.Replays, Is.GreaterThan(judged.Ticks / 4), "a replay on each snapshot (every second tick)");
            Assert.That(judged.Ahead, Is.GreaterThan(0), "in front of YOUR STATE while it moves");
            Assert.That(judged.Worst, Is.LessThan(0.001),
                "an honest phone: each snapshot's replay lands where its own step had the fighter");
            Assert.That(judged.Cuts, Is.EqualTo(0), "nor so far off (MatchOwnFighter.CutMetres) that the screen jumps there without a correction");
            return judged;
        }

        [Test]
        public void TwoClientsPlayAOneVOneOnTheLocalMatchServerAndLeaveWithNoTickEarlyOrTwice() => Played(api =>
        {
            var clock = Stopwatch.StartNew();
            List<string> accounts = TwoSeatedPhones(api, clock, false).ConvertAll(seat => GV.Str(seat.Get("account")));

            // 180 ticks of INPUTs (3 s of a phone's), the stick forward, and the room steps them
            MatchClient first = clients[0];
            double x0 = first.Own.X, z0 = first.Own.Z;
            long given = first.Clock.TicksGiven, tick = first.View.Me.Tick;
            double held = watch.FramesHeld;
            void Forward()
            {
                foreach (MatchClient c in clients)
                    c.Input.MoveY = 1.0;
            }
            Frames(clock, () => first.Clock.TicksGiven - given >= 180, Forward, "180 ticks of INPUTs");
            long stepped = first.View.Me.Tick - tick;
            held = (watch.FramesHeld - held) * MatchProtocol.TickHz / 1000;
            uint last = first.Packer.LastSeq;
            Frames(clock, () => first.Own.AckSeq >= last, Forward, "the room steps them");
            double moved = Math.Sqrt((first.Own.X - x0) * (first.Own.X - x0) + (first.Own.Z - z0) * (first.Own.Z - z0));
            TestContext.WriteLine("the stick moved the fighter " + moved.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + " m on the room with 180 ticks, given while the room stepped " + stepped.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "; early rebases " + first.Clock.EarlyRebases.ToString(System.Globalization.CultureInfo.InvariantCulture) + "; " + watch);
            Assert.That(moved, Is.GreaterThan(1.0), "the room moved the fighter by its INPUTs (YOUR STATE)");
            Assert.That(stepped, Is.LessThan(270 + held),
                "the INPUTs' ticks keep the room's pace (two for each three of the room's at the least, but for those this process slept through)");

            // LEAVE: the sockets close here at once; the room ends the slots a moment later
            foreach (MatchClient c in clients)
                c.Leave();
            foreach (MatchClient c in clients)
            {
                Assert.That(c.Socket.LeaveSent, Is.True, "LEAVE sent");
                Assert.That(c.Socket.State, Is.EqualTo(MatchSocketState.Closed));
            }
            double askUntil = clock.Elapsed.TotalMilliseconds + WaitS * 1000;
            while (true)
            {
                watch.AskNow(clock.Elapsed.TotalMilliseconds);
                if (accounts.TrueForAll(a => GV.Truthy(watch.Row(a).Get("left"))))
                    break;
                Assert.That(clock.Elapsed.TotalMilliseconds, Is.LessThan(askUntil), "the room ends both slots after LEAVE: "
                    + string.Join(", ", accounts.ConvertAll(a => GodotJson.Stringify(watch.Row(a)))));
                Thread.Sleep(100);
            }
            foreach (string account in accounts)
            {
                // (no tick early, twice, impossible or dropped: the watch, at each of its answers)
                GDict row = watch.Row(account);
                TestContext.WriteLine("the room's counts of slot " + GV.Int(row.Get("slot")).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "'s ticks: " + GodotJson.Stringify(row.Get("counts")));
                Assert.That(GV.Truthy(row.Get("joined")), Is.True);
            }
            GDict report = Ask(api + "/local/report");
            Assert.That((List<object>)report.Get("actions"), Is.Empty, "no ban, no kick for cheating: " + GodotJson.Stringify(report));
        });

        [Test]
        public void TheGamesPredictionOfItsOwnFighterLandsWhereTheRealRoomPutsIt() => Played(api =>
        {
            var clock = Stopwatch.StartNew();
            string account = GV.Str(TwoSeatedPhones(api, clock, true)[0].Get("account"));
            MatchClient first = clients[0];
            MatchPrediction p = first.Own.Prediction;
            Assert.That(p, Is.Not.Null);
            Frames(clock, () => first.Own.Predicted, null, "predicted in the round");

            // round the middle of the spawn room, the look turning, a jump each 60 ticks, a crouch held for a while in every
            // 90; the other phone still in its own spawn room
            int frames = 0;
            long wallSteps = p.WallSteps, jumps = first.Clock.TicksGiven / 60;
            Measured(clock, first, account, () =>
            {
                frames++;
                long ticks = first.Clock.TicksGiven;
                WalkRound(first);
                first.Input.Stance = (byte)(ticks % 90 > 66 ? MatchStance.Crouch : MatchStance.Stand);
                if (ticks / 60 == jumps)
                    return;
                jumps = ticks / 60;
                first.Press(MatchButtons.Jump);
            });
            TestContext.WriteLine(frames + " frames; " + p.Steps + " steps, " + (p.WallSteps - wallSteps) + " at a wall; corrections "
                + first.Own.Corrections + ", cuts " + first.Own.Cuts + "; the weapon in hand " + first.Own.Me.Gun + " (hand " + (int)first.Own.Me.Hand + ")");
            foreach (MatchClient c in clients)
                c.Leave();
        });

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
        public void ALostLineTakesItsSlotBackInTheRealRoomAndIsPredictedAgainOnTheNewSocketsTicks() => Played(api =>
        {
            // RECONNECT on the real room (sp-net lane; OnlineMatch.Reconnect.cs takes the way back the same way): the first
            // phone's line dies in the round (the connection torn down with no close: a phone gone from Wi-Fi to mobile
            // data), its socket ends Dropped and the room holds the slot (away, not left); a new socket on the same client
            // with the seat's ticket takes it back (WELCOME again, next_seq on, the same match), and the fighter is
            // predicted again on the new socket's ticks, each snapshot's replay where the phone's own step had it
            var clock = Stopwatch.StartNew();
            GDict seat = TwoSeatedPhones(api, clock, true)[0];
            string account = GV.Str(seat.Get("account"));
            MatchClient first = clients[0];
            void Circle() => WalkRound(first);
            Frames(clock, () => first.Own.Predicted, Circle, "predicted in the round");
            long given = first.Clock.TicksGiven;
            Frames(clock, () => first.Clock.TicksGiven - given >= 60, Circle, "60 ticks of INPUTs");
            uint before = first.Packer.LastSeq;
            int welcomes = first.View.Welcomes, connects = first.Socket.Connects, cuts = first.Own.Cuts, resets = first.RoundResets;

            // the line dies: the socket ends Dropped, the fighter stays drawn, the room holds the slot
            double lostAt = clock.Elapsed.TotalMilliseconds;
            lost = first;
            nets[0].Last.Drop();
            Frames(clock, () => first.Socket.End != MatchSocketEnd.None, Circle, "the lost line ends the socket");
            Assert.That(first.Socket.End, Is.EqualTo(MatchSocketEnd.Dropped));
            Assert.That(first.Own.Has, Is.True, "the fighter is still drawn");
            Frames(clock, () => watch.SaidAt > lostAt && !GV.Truthy(watch.Row(account).Get("here")), Circle, "the room sees the slot away");
            Assert.That(GV.Truthy(watch.Row(account).Get("left")), Is.False, "held, not left");

            // the way back: a new socket on the same client with the seat's ticket
            Assert.That(first.Socket.Connect(GV.Str(seat.Get("url")), GV.Str(seat.Get("ticket")), clock.Elapsed.TotalMilliseconds),
                Is.EqualTo(MatchConnect.Ok));
            lost = null;
            Frames(clock, () => first.Socket.Welcomed && first.Own.Predicted, Circle, "back in the match and predicted (" + first.Socket + ")");
            Assert.That(first.View.Welcomes, Is.EqualTo(welcomes + 1), "the room's WELCOME on the new socket");
            Assert.That(first.Socket.Connects, Is.EqualTo(connects + 1), "the same client's next socket");
            Assert.That(first.Own.Cuts, Is.GreaterThan(cuts), "the new socket's first YOUR STATE: a cut");
            Assert.That(first.RoundResets, Is.EqualTo(resets), "and no new round: the look and what is held stay the player's");
            Assert.That(first.View.Phase == MatchPhase.Prep || first.View.Phase == MatchPhase.Fight, Is.True,
                "the same match's round: " + first.View.Phase);

            // on the new socket the prediction is as true as before
            Measured(clock, first, account, Circle);
            watch.AskNow(clock.Elapsed.TotalMilliseconds);
            GDict back = watch.Row(account);
            TestContext.WriteLine("back: WELCOMEs " + first.View.Welcomes + ", seq " + before + " before the loss, " + first.Packer.LastSeq
                + " now; the room's counts of the slot " + GodotJson.Stringify(back.Get("counts")));
            Assert.That(first.Socket.End, Is.EqualTo(MatchSocketEnd.None), "the new socket plays on");
            Assert.That(first.Packer.LastSeq, Is.GreaterThan(before), "the seqs go on from the WELCOME's next_seq");
            Assert.That(GV.Truthy(back.Get("here")), Is.True, "the slot taken back");
            Assert.That(GV.Truthy(back.Get("left")), Is.False, "never counted as left");
            // (no tick early, twice, impossible or dropped: the watch, at each of its answers)
            GDict report = Ask(api + "/local/report");
            Assert.That((List<object>)report.Get("actions"), Is.Empty, "no ban, no kick for cheating: " + GodotJson.Stringify(report));
            foreach (MatchClient c in clients)
                c.Leave();
        });
    }
}
