// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchRoomSim.cs. A room, a network and a phone in
// simulated time, for MatchClock's tests (MatchClockSimTests): the room's side of TIMING as the referee's room.js does
// it (lane/matchsrv at 6991dec; design/MATCH_SERVER.txt TIMING at c59ec9c says the same in words), a WebSocket's two
// ways (TCP: every message arrives, in order, late when a segment is lost or the line freezes), and a phone that runs
// MatchClock in its frame loop and sends what it says. Every message is real bytes through MatchCodec both ways, so the
// codec is in the loop too.
//
// The room (one player, slot 0; the others change nothing in TIMING):
// - its loop aims a timer at each tick's due time t0 + n x 1000/60 ms (a little late, as timers are), steps every
//   tick that is due, at most 6 a wake, and skips the rest of a longer stall by moving t0 on (room.js _wake: its
//   clock then runs that many ticks behind);
// - each tick takes the player's seq next_seq: on time from the queue, else missing (the room uses the last input);
//   next_seq goes up whether the input came or not, also while the player is away (SEQ AND TICK MOVE TOGETHER);
// - an INPUT's ticks: a seq that came before is a duplicate (a ring of the last 64), one below next_seq is late
//   (bit 5; its presses kept when at most 30 late and newer than the last kept), one 12 or more past next_seq or
//   with 12 queued is early (bit 6), the rest queue (room.js _inputs);
// - a SNAPSHOT every snap_every ticks: ack_seq = next_seq - 1, byte 9 = min(queue, 31) | the bits since the last;
// - WELCOME on a HELLO (tick = the last stepped, next_seq; 0 on a first join, D = tick + 1 - next_seq), then a
//   snapshot; PONG at once with the room's tick; a socket that goes takes its queue with it (room.js _away);
// - more than 240 early or duplicate ticks within 10 s is KICK IMPOSSIBLE (ANTI-CHEAT b): an honest phone never.
using System;
using System.Collections.Generic;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Net.Protocol.Tests.Match
{
    /// splitmix64: the same numbers on every runtime (System.Random's are not promised to stay the same).
    sealed class SimRandom
    {
        ulong s;

        public SimRandom(ulong seed) => s = seed;

        public ulong NextU64()
        {
            unchecked
            {
                ulong z = s += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// [0, 1)
        public double Next() => (NextU64() >> 11) * (1.0 / (1UL << 53));
    }

    /// Events in simulated time (ms); two at the same time run in the order they were set.
    sealed class SimLoop
    {
        struct Ev
        {
            public double At;
            public long Order;
            public Action Do;
        }

        readonly List<Ev> heap = new List<Ev>();
        long order;

        public double Now { get; private set; }

        public void At(double t, Action a)
        {
            if (t < Now) t = Now;
            heap.Add(new Ev { At = t, Order = order++, Do = a });
            int i = heap.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (!Less(heap[i], heap[p])) break;
                (heap[i], heap[p]) = (heap[p], heap[i]);
                i = p;
            }
        }

        static bool Less(Ev a, Ev b) => a.At < b.At || (a.At == b.At && a.Order < b.Order);

        public void RunUntil(double t)
        {
            while (heap.Count > 0 && heap[0].At <= t)
            {
                Ev e = heap[0];
                int last = heap.Count - 1;
                heap[0] = heap[last];
                heap.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < heap.Count && Less(heap[l], heap[m])) m = l;
                    if (r < heap.Count && Less(heap[r], heap[m])) m = r;
                    if (m == i) break;
                    (heap[i], heap[m]) = (heap[m], heap[i]);
                    i = m;
                }
                Now = e.At;
                e.Do();
            }
            if (t > Now) Now = t;
        }
    }

    /// One way of a WebSocket over TCP: a message arrives BaseMs + up to JitterMs after it was sent, never before the
    /// one sent before it (TCP keeps the order: a slow one holds up the rest). A lost segment comes again after RtoMs
    /// (and holds up the rest). A freeze holds everything until it ends, then lets it all through at once.
    sealed class SimWay
    {
        public double BaseMs;
        public double JitterMs;
        public double LossRate;
        public double RtoMs = 220;
        public double FreezeFrom = -1, FreezeUntil = -1;
        double last = double.NegativeInfinity;

        public double ArrivalFor(double sent, SimRandom r)
        {
            double t = sent + BaseMs + r.Next() * JitterMs;
            if (LossRate > 0 && r.Next() < LossRate) t += RtoMs;
            if (t >= FreezeFrom && t < FreezeUntil) t = FreezeUntil + r.Next();
            if (t < last) t = last;
            last = t;
            return t;
        }
    }

    /// A socket: its two ways, open until it drops (then nothing on it arrives any more).
    sealed class SimSocket
    {
        public readonly SimWay Up = new SimWay();
        public readonly SimWay Down = new SimWay();
        public bool Open = true;

        public SimSocket(double baseUpMs, double baseDownMs, double jitterMs, double loss)
        {
            Up.BaseMs = baseUpMs;
            Down.BaseMs = baseDownMs;
            Up.JitterMs = Down.JitterMs = jitterMs;
            Up.LossRate = Down.LossRate = loss;
        }
    }

    /// The room's side of TIMING for one player (see the file's head).
    sealed class SimRoom
    {
        public const string Ticket = "TEST TICKET ONLY";
        const double TickMs = 1000.0 / 60;

        readonly SimLoop loop;
        readonly SimRandom rnd;
        public readonly int SnapEvery, InputBatch, MaxPlayers;
        public double T0;
        public long Tick;
        public long SkippedTicks;                   // the room loop's: ticks a stall skipped (room.js lateTicks)
        public double TimerLateMs = 2;              // its timer fires up to this late
        public double StallFrom = -1, StallUntil = -1;   // the room stands still (a garbage collection, an eviction)
        public SimPhone Phone;

        // the player
        public bool Joined;
        public long NextSeq;
        readonly Dictionary<long, MatchInputTick> queue = new Dictionary<long, MatchInputTick>();
        readonly long[] recv = new long[64];
        long lateKept = -1;
        ushort presses;
        byte qflags;
        public SimSocket Conn;
        readonly int[] badBySecond = new int[10];
        long badSecond = -1;

        // what happened, for the tests
        public long Stepped, OnTime, Missing, Away, Late, Early, Duplicate, LatePresses, Kicks, Welcomes;
        public int MostBadIn10s;
        public readonly List<double> SnapAt = new List<double>();       // when each snapshot left (sim ms)
        public readonly List<int> SnapQueue = new List<int>();          // its count bits
        public readonly List<int> SnapBits = new List<int>();           // its late and early bits
        public readonly List<long> StepSeq = new List<long>();          // per stepped tick: the seq ...
        public readonly List<bool> StepOnTime = new List<bool>();       // ... and whether its input was there
        public readonly List<double> StepAt = new List<double>();
        public readonly List<long> WelcomeD = new List<long>();
        public readonly List<long> WelcomeNextSeq = new List<long>();

        readonly MatchClientMessage cm = new MatchClientMessage();
        readonly MatchRoomMessage rm = new MatchRoomMessage();

        /// inputBatch: the ticks an INPUT its WELCOME asks for (0: the design's for maxPlayers, 2 or 4).
        public SimRoom(SimLoop loop, SimRandom rnd, int maxPlayers, int inputBatch = 0)
        {
            this.loop = loop;
            this.rnd = rnd;
            MaxPlayers = maxPlayers;
            SnapEvery = MatchProtocol.SnapEvery(maxPlayers);
            InputBatch = inputBatch > 0 ? inputBatch : MatchProtocol.InputBatch(maxPlayers);
            for (int i = 0; i < recv.Length; i++) recv[i] = -1;
        }

        /// The room's tick now with its fraction, as its clock has it (t0 moved on by every skipped stall).
        public double IdealTick(double t) => (t - T0) / TickMs;

        public void Start(double at)
        {
            loop.At(at, () =>
            {
                T0 = loop.Now;
                Schedule();
            });
        }

        /// Something that happens in the room at t: held while the room stands still.
        void When(double t, Action a)
        {
            if (t >= StallFrom && t < StallUntil) t = StallUntil;
            loop.At(t, () =>
            {
                if (loop.Now >= StallFrom && loop.Now < StallUntil) When(StallUntil, a);   // (a stall set later)
                else a();
            });
        }

        void Schedule()
        {
            double due = T0 + (Tick + 1) * TickMs;
            When(Math.Max(due, loop.Now) + rnd.Next() * TimerLateMs, Wake);
        }

        void Wake()
        {
            double now = loop.Now;
            long due = (long)Math.Floor((now - T0) * 60 / 1000 + 1e-6);
            int n = 0;
            while (Tick < due && n < 6)
            {
                Step(Tick + 1);
                n++;
            }
            if (Tick < due)
            {
                long skipped = due - Tick;
                SkippedTicks += skipped;
                T0 += skipped * TickMs;
            }
            Schedule();
        }

        void Step(long n)
        {
            Tick = n;
            if (Joined)
            {
                long seq = NextSeq++;
                Stepped++;
                bool there = queue.Remove(seq);
                if (there) OnTime++;
                else if (Conn != null) Missing++;
                else Away++;
                if (Conn != null)
                {
                    StepSeq.Add(seq);
                    StepOnTime.Add(there);
                    StepAt.Add(loop.Now);
                }
                presses = 0;
            }
            if (n % SnapEvery == 0 && Conn != null) SendSnapshot(n);
        }

        void SendSnapshot(long n)
        {
            int count = Math.Min(queue.Count, 31);
            byte q = (byte)(count | qflags);
            SnapAt.Add(loop.Now);
            SnapQueue.Add(count);
            SnapBits.Add(qflags);
            qflags = 0;
            rm.Clear();
            rm.Type = RoomMsg.Snapshot;
            rm.Snapshot.Tick = (uint)n;
            rm.Snapshot.AckSeq = Joined && NextSeq > 0 ? (uint)(NextSeq - 1) : MatchProtocol.NoSeq;
            rm.Snapshot.Queue = q;
            rm.Snapshot.Phase = (byte)MatchPhase.Fight;
            Down(MatchCodec.EncodeRoom(rm));
        }

        void Down(byte[] bytes)
        {
            SimSocket s = Conn;
            if (s == null || !s.Open) return;
            double at = s.Down.ArrivalFor(loop.Now, rnd);
            loop.At(at, () =>
            {
                if (s.Open) Phone.Receive(s, bytes);
            });
        }

        /// A message from the phone arrives (sent on socket s).
        public void Receive(SimSocket s, byte[] bytes)
        {
            When(loop.Now, () =>
            {
                if (!s.Open) return;
                MatchDecodeError err = MatchCodec.DecodeClient(bytes, cm);
                if (err != MatchDecodeError.None) throw new InvalidOperationException("the phone sent bytes that do not decode: " + err);
                switch (cm.Type)
                {
                    case ClientMsg.Hello:
                        Hello(s);
                        break;
                    case ClientMsg.Input:
                        if (s == Conn) Inputs();
                        break;
                    case ClientMsg.Ping:
                        if (s == Conn)
                        {
                            rm.Clear();
                            rm.Type = RoomMsg.Pong;
                            rm.Time = cm.Time;
                            rm.Tick = (uint)Tick;
                            Down(MatchCodec.EncodeRoom(rm));
                        }
                        break;
                }
            });
        }

        void Hello(SimSocket s)
        {
            if (cm.Ticket != Ticket) throw new InvalidOperationException("not the test's ticket");
            if (Conn != null && Conn != s) Gone();
            Conn = s;
            qflags = 0;
            if (!Joined)
            {
                Joined = true;
                NextSeq = 0;
            }
            Welcomes++;
            WelcomeD.Add(Tick + 1 - NextSeq);
            WelcomeNextSeq.Add(NextSeq);
            rm.Clear();
            rm.Type = RoomMsg.Welcome;
            rm.Welcome = new MatchWelcome {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0,
                Mode = (byte)(MaxPlayers <= 2 ? MatchMode.Solo : MaxPlayers <= 4 ? MatchMode.Duo : MaxPlayers <= 8 ? MatchMode.Squad : MatchMode.Br),
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = (byte)SnapEvery,
                InputBatch = (byte)InputBatch, MaxPlayers = (byte)MaxPlayers, Tick = (uint)Tick, NextSeq = (uint)NextSeq,
                Rounds = 5, Hp = 200, Speed = 100, Jump = 100, Gun = MatchProtocol.None,
            };
            Down(MatchCodec.EncodeRoom(rm));
            SendSnapshot(Tick);
        }

        /// The socket went (room.js _away): its queued ticks were never stepped, so a new socket may send them again.
        public void Gone()
        {
            foreach (long s in queue.Keys) recv[s % 64] = -1;
            queue.Clear();
            Conn = null;
        }

        void Inputs()
        {
            for (int i = 0; i < cm.Count; i++)
            {
                long s = (long)cm.Seq + i;
                int k = (int)(s % 64);
                if (recv[k] == s)
                {
                    Duplicate++;
                    Bad();
                    continue;
                }
                long rel = s - NextSeq;
                if (rel < 0)
                {
                    recv[k] = s;
                    Late++;
                    qflags |= QueueFlags.Late;
                    if (-rel <= MatchProtocol.LatePressTicks && s > lateKept)
                    {
                        if ((cm.Ticks[i].Buttons & MatchButtons.Presses) != 0) LatePresses++;
                        presses |= (ushort)(cm.Ticks[i].Buttons & MatchButtons.Presses);
                        lateKept = s;
                    }
                    continue;
                }
                if (rel >= MatchProtocol.EarlyTicks || queue.Count >= MatchProtocol.EarlyTicks)
                {
                    Early++;
                    qflags |= QueueFlags.Early;
                    Bad();
                    continue;
                }
                recv[k] = s;
                queue[s] = cm.Ticks[i];
            }
        }

        /// An early or duplicate tick: more than 240 within 10 s is KICK IMPOSSIBLE (counted here, never done:
        /// the tests say it never comes to that).
        void Bad()
        {
            long sec = (long)Math.Floor(loop.Now / 1000);
            if (badSecond < 0 || sec - badSecond >= 10) Array.Clear(badBySecond, 0, 10);
            else
                for (long t = badSecond + 1; t <= sec; t++) badBySecond[t % 10] = 0;
            if (sec > badSecond) badSecond = sec;
            badBySecond[sec % 10]++;
            int sum = 0;
            foreach (int b in badBySecond) sum += b;
            if (sum > MostBadIn10s) MostBadIn10s = sum;
            if (sum > 240) Kicks++;
        }
    }

    /// The phone: MatchClock in its frame loop, a packer that sends input_batch ticks an INPUT (the test's own:
    /// STEP 1e's comes later), PINGs as the clock asks, and a socket it can lose and open again.
    sealed class SimPhone
    {
        readonly SimLoop loop;
        readonly SimRandom rnd;
        readonly SimRoom room;
        public readonly MatchClock Clock = new MatchClock();
        public double FrameMs = 1000.0 / 60;
        public double FrameJitterMs = 2;
        public double ClockBase;                    // the phone's clock: ClockBase + sim time x (1 + Drift)
        public double Drift = 0;
        public double PauseFrom = -1, PauseUntil = -1;  // the app stands still: no frame, nothing read or sent
        public double BaseUpMs = 40, BaseDownMs = 40, JitterMs = 5, Loss;
        SimSocket sock;
        readonly Queue<byte[]> inbox = new Queue<byte[]>();
        readonly MatchRoomMessage msg = new MatchRoomMessage();
        readonly byte[] buf = new byte[MatchProtocol.InputBytes(MatchProtocol.MaxInputTicks)];
        readonly MatchInputTick[] pending = new MatchInputTick[MatchProtocol.MaxInputTicks];
        int pendingCount;
        long pendingFirst;

        // what happened, for the tests
        public int Inputs, Pings, Welcomes, Pongs, Snapshots, Frames;
        public long TicksSent, Dropped;
        public readonly List<double> TickErrors = new List<double>();   // tick_now - the room's own, each frame
        public readonly List<double> TickErrorAt = new List<double>();
        public readonly List<long> SentFirst = new List<long>();
        public readonly List<int> SentCount = new List<int>();
        public readonly List<double> SentAt = new List<double>();
        public readonly List<double> PingAt = new List<double>();
        public readonly List<double> RateAt = new List<double>();
        public readonly List<double> Rates = new List<double>();

        public SimPhone(SimLoop loop, SimRandom rnd, SimRoom room)
        {
            this.loop = loop;
            this.rnd = rnd;
            this.room = room;
            room.Phone = this;
        }

        public double Local(double simT) => ClockBase + simT * (1 + Drift);

        public SimSocket Socket => sock;

        /// A new socket: the connection takes a round trip and a half (TCP and TLS), then HELLO goes.
        public void Connect(double at)
        {
            loop.At(at, () =>
            {
                var s = new SimSocket(BaseUpMs, BaseDownMs, JitterMs, Loss);
                sock = s;
                inbox.Clear();
                loop.At(loop.Now + 1.5 * (BaseUpMs + BaseDownMs), () =>
                {
                    if (!s.Open) return;
                    int n = MatchCodec.WriteHello(buf, SimRoom.Ticket);
                    Up(s, buf, n);
                });
            });
        }

        /// The line drops at `at` (both ends hear of it at once); the phone opens a new socket `after` ms later.
        public void Drop(double at, double after)
        {
            loop.At(at, () =>
            {
                SimSocket s = sock;
                if (s != null) s.Open = false;
                sock = null;
                inbox.Clear();
                if (room.Conn == s) room.Gone();
                Clock.OnClosed(Local(loop.Now));
                pendingCount = 0;
                Connect(loop.Now + after);
            });
        }

        public void StartFrames(double at) => loop.At(at, Frame);

        /// The room's bytes arrive on socket s.
        public void Receive(SimSocket s, byte[] bytes)
        {
            if (s == sock) inbox.Enqueue(bytes);
        }

        void Up(SimSocket s, byte[] src, int n)
        {
            var bytes = new byte[n];
            Array.Copy(src, bytes, n);
            double at = s.Up.ArrivalFor(loop.Now, rnd);
            loop.At(at, () =>
            {
                if (s.Open) room.Receive(s, bytes);
            });
        }

        void Frame()
        {
            Frames++;
            double now = Local(loop.Now);
            while (inbox.Count > 0)
            {
                byte[] b = inbox.Dequeue();
                MatchDecodeError err = MatchCodec.DecodeRoom(b, msg);
                if (err != MatchDecodeError.None) throw new InvalidOperationException("the room sent bytes that do not decode: " + err);
                switch (msg.Type)
                {
                    case RoomMsg.Welcome:
                        Welcomes++;
                        if (!Clock.OnWelcome(msg.Welcome, now)) throw new InvalidOperationException("a WELCOME the clock refused");
                        pendingCount = 0;
                        break;
                    case RoomMsg.Pong:
                        Pongs++;
                        Clock.OnPong(msg.Time, msg.Tick, now);
                        break;
                    case RoomMsg.Snapshot:
                        Snapshots++;
                        Clock.OnSnapshot(msg.Snapshot, now);
                        break;
                }
            }
            if (sock != null && Clock.TryPing(now, out uint pt))
            {
                Pings++;
                PingAt.Add(now);
                int n = MatchCodec.WritePing(buf, pt);
                Up(sock, buf, n);
            }
            int due = Clock.Advance(now);
            if (due > 0 && sock != null)
            {
                if (Clock.NewRun && pendingCount > 0)
                {
                    // what waits of the run before: sent when the new run starts past it, dropped when it does not
                    // (the early rebase: those seqs come again)
                    if (Clock.FirstSeq > pendingFirst + pendingCount - 1) Flush();
                    else
                    {
                        Dropped += pendingCount;
                        pendingCount = 0;
                    }
                }
                for (int i = 0; i < due; i++) Add(Clock.FirstSeq + i);
            }
            if (Clock.TickKnown && Clock.Pongs > 0)
            {
                TickErrors.Add(Clock.TickNow(now) - room.IdealTick(loop.Now));
                TickErrorAt.Add(loop.Now);
            }
            if (Clock.Running)
            {
                RateAt.Add(loop.Now);
                Rates.Add(Clock.Rate);
            }
            double nextAt = loop.Now + FrameMs + (rnd.Next() - 0.5) * FrameJitterMs;
            if (nextAt >= PauseFrom && nextAt < PauseUntil) nextAt = PauseUntil;
            loop.At(nextAt, Frame);
        }

        void Add(long seq)
        {
            if (pendingCount == 0) pendingFirst = seq;
            pending[pendingCount++] = new MatchInputTick { MoveY = 127, Yaw = (ushort)seq, Hand = 0, Stance = 0 };
            if (pendingCount >= Clock.InputBatch) Flush();
        }

        void Flush()
        {
            if (pendingCount == 0 || sock == null) return;
            int n = MatchCodec.WriteInput(buf, (uint)pendingFirst, 0, 0, new ReadOnlySpan<MatchInputTick>(pending, 0, pendingCount));
            Up(sock, buf, n);
            Clock.NoteSent((uint)(pendingFirst + pendingCount - 1));
            Inputs++;
            TicksSent += pendingCount;
            SentFirst.Add(pendingFirst);
            SentCount.Add(pendingCount);
            SentAt.Add(loop.Now);
            pendingCount = 0;
        }
    }

    /// A room and a phone on one line, ready to run: Run(ms) plays that long.
    sealed class SimMatch
    {
        public readonly SimLoop Loop = new SimLoop();
        public readonly SimRandom Rnd;
        public readonly SimRoom Room;
        public readonly SimPhone Phone;

        public SimMatch(ulong seed, int maxPlayers, double upMs, double downMs, double jitterMs, double loss = 0,
            double clockBase = 123456.75, int inputBatch = 0)
        {
            Rnd = new SimRandom(seed);
            Room = new SimRoom(Loop, Rnd, maxPlayers, inputBatch);
            Phone = new SimPhone(Loop, Rnd, Room) { BaseUpMs = upMs, BaseDownMs = downMs, JitterMs = jitterMs, Loss = loss, ClockBase = clockBase };
            Room.Start(0);
            Phone.StartFrames(3.3);
            Phone.Connect(500);
        }

        public void RunUntil(double ms) => Loop.RunUntil(ms);
    }
}
