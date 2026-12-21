// unet lane, tests only: Assets/WolfArena/Tests/Net.Protocol/Match/MatchRoomSim.cs. A room, a network and a phone in
// simulated time, for MatchClock's, MatchInputPacker's, MatchOthers' and MatchView's tests (MatchClockSimTests,
// MatchInputSimTests, MatchOthersSimTests, MatchViewSimTests): the room's side of TIMING as the referee's room.js does it
// (lane/matchsrv at 6991dec; design/MATCH_SERVER.txt TIMING at c59ec9c says the same in words), a WebSocket's two ways
// (TCP: every message arrives, in order, late when a segment is lost or the line freezes), and a phone that runs
// MatchClock, MatchView (its MatchOthers) and MatchInputPacker in its frame loop, as the session will, and sends what
// they say. Every message is real bytes through MatchCodec both ways, so the codec is in the loop too.
//
// The room (one player, slot 0; the others change nothing in TIMING):
// - its loop aims a timer at each tick's due time t0 + n x 1000/60 ms (a little late, as timers are), steps every
//   tick that is due, at most 6 a wake, and skips the rest of a longer stall by moving t0 on (room.js _wake: its
//   clock then runs that many ticks behind);
// - each tick takes the player's seq next_seq: on time from the queue, else missing (the room uses the last input:
//   its held buttons, no presses; away, none); next_seq goes up whether the input came or not, also while the player
//   is away (SEQ AND TICK MOVE TOGETHER); a late tick's presses go on the next step (room.js _take);
// - an INPUT's ticks: a seq that came before is a duplicate (a ring of the last 64), one below next_seq is late
//   (bit 5; its presses kept when at most 30 late and newer than the last kept), one 12 or more past next_seq or
//   with 12 queued is early (bit 6), the rest queue (room.js _inputs);
// - a SNAPSHOT every snap_every ticks: ack_seq = next_seq - 1, byte 9 = min(queue, 31) | the bits since the last;
// - WELCOME on a HELLO (tick = the last stepped, next_seq; 0 on a first join, D = tick + 1 - next_seq), then a
//   snapshot; PONG at once with the room's tick; a socket that goes takes its queue with it (room.js _away);
// - more than 240 early or duplicate ticks within 10 s is KICK IMPOSSIBLE (ANTI-CHEAT b): an honest phone never;
//   neither does it send a tick with an impossible value (LIMITS, as room.js _clean reads a queued tick: counted);
// - with a crowd (SimCrowd, MatchOthersSimTests at lane/matchsrv 3fd816a): its snapshots carry the others INTEREST
//   sends and the frags; with RoomPings it PINGs the phone every second and measures the round trip (room.js _pong),
//   and each on-time tick's view (LAG COMPENSATION: the INPUT's view_tick + view_frac, + i for its tick i) is kept
//   beside the room's measure of how far back it believes one (room.js rewindOf). (No crowd and no PINGs, the default:
//   the clock's and the input's tests see the room they always did.)
// - with the crowd's events on (SimCrowd.Events, MatchViewSimTests at lane/matchsrv 5678864): a ROSTER after each
//   WELCOME, and each snapshot of the cadence carries the EVENTS the ticks since the socket's last snapshot routed to
//   the phone (room.js _route, _snapHead: a join's snapshot carries none, and a socket that went missed its ticks').
// Where every press of every INPUT that came went is counted (stepped, merged, lost, and how), and so is every press
// the phone made, so that a test can account for each.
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

    /// A socket: its two ways, open until it drops (then nothing on it arrives any more). The room closes its end when it
    /// kicks (what it sent before still arrives); the phone cuts its end when the room falls silent (the room hears of
    /// that when the cut reaches it up the line).
    sealed class SimSocket
    {
        public readonly SimWay Up = new SimWay();
        public readonly SimWay Down = new SimWay();
        public bool Open = true;
        public bool RoomClosed;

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
        ushort presses;                             // a late tick's presses, for the next step
        ushort lastButtons;                         // the last on-time tick's buttons (room.js p.last)
        byte qflags;
        public SimSocket Conn;
        readonly int[] badBySecond = new int[10];
        long badSecond = -1;

        // a socket that sends nothing this long is closed (room.js LIMITS.IDLE_MS: KICK IDLE; the player is away, and a
        // new socket with the ticket takes the slot back: RECONNECT)
        public const double IdleMs = 10000;
        double lastRx;                              // the room's time of the last message on Conn

        // what happened, for the tests
        public long Stepped, OnTime, Missing, Away, Late, Early, Duplicate, LatePresses, Kicks, Welcomes, IdleKicks;
        public int MostBadIn10s;
        public readonly List<double> SnapAt = new List<double>();       // when each snapshot left (sim ms)
        public readonly List<int> SnapQueue = new List<int>();          // its count bits
        public readonly List<int> SnapBits = new List<int>();           // its late and early bits
        public readonly List<long> StepSeq = new List<long>();          // per stepped tick: the seq ...
        public readonly List<bool> StepOnTime = new List<bool>();       // ... and whether its input was there
        public readonly List<double> StepAt = new List<double>();
        public readonly List<ushort> StepButtons = new List<ushort>();  // ... the buttons it stepped
        public readonly List<MatchInputTick> StepTick = new List<MatchInputTick>();     // ... and its tick (on time)
        public readonly List<long> WelcomeD = new List<long>();
        public readonly List<long> WelcomeNextSeq = new List<long>();
        public long Impossible;                     // queued ticks with a value past the LIMITS (room.js counts them)

        // the others (MatchOthersSimTests)
        public const double RewindMax = 20;         // room.js LIMITS.REWIND: ticks a shot is traced back at most
        public SimCrowd Crowd;                      // the others and frags the snapshots carry (none: no crowd)
        long eventsFrom;                            // the tick of the socket's last snapshot (its events go up to it)
        public bool RoomPings;                      // PING the phone every second (room.js PING_MS), from its join
        double pingAt;
        public double Rtt = -1;                     // ms, smoothed by 1/8 (room.js _pong); -1 before the first PONG
        public double QueueAvg;                     // the queue after each take, smoothed by 1/30 (room.js p.queueAvg)
        public int RoomPongs;
        readonly Dictionary<long, double> views = new Dictionary<long, double>();      // seq -> its view, while queued
        readonly HashSet<long> viewLed = new HashSet<long>();          // the queued seqs that led their INPUT
        public readonly List<long> ViewSeq = new List<long>();          // per on-time stepped tick: its seq ...
        public readonly List<long> ViewStepTick = new List<long>();     // ... the tick ...
        public readonly List<double> ViewStepAt = new List<double>();   // ... when (sim ms) ...
        public readonly List<double> ViewOf = new List<double>();       // ... the view its INPUT gave ...
        public readonly List<bool> ViewLed = new List<bool>();          // ... whether it led that INPUT (its own view) ...
        public readonly List<double> ViewMeasure = new List<double>();  // ... and how far back the room measured a view then

        /// room.js rewindOf without its cap: the phone's round trip, the interpolation (INTERP_SNAPS x snap_every:
        /// MatchProtocol.InterpTicks), its queue and 2 ticks. The room believes a view at most min(this, RewindMax) back
        /// from the tick before the step (_clampView).
        public double MeasureOf() => (Rtt > 0 ? Rtt * 60 / 1000 : 0) + MatchProtocol.InterpTicks(SnapEvery) + QueueAvg + 2;

        // The presses (MatchButtons.Presses bits) of the INPUTs that came, each in one place: stepped on its own tick
        // (Own) or on the step after its late tick came (FromLate); merged into the same press already there (a late
        // tick's presses are OR'ed in); lost: on a late tick more than 30 late or not newer than the last kept
        // (LateLost), on an early or a duplicate tick, queued when the socket went (Gone); still queued or pending.
        // PressesClosed: of INPUTs that never reached a step's queue, the socket closed on their way.
        public long PressesIn, PressesOwn, PressesFromLate, PressesMerged, PressesLateLost, PressesEarly, PressesDuplicate,
            PressesGone, PressesClosed;
        readonly long[] pressesStepped = new long[16];

        /// The steps a press was on (one bit of MatchButtons.Presses).
        public long PressesStepped(ushort button) => pressesStepped[BitOf(button)];

        public long PressesQueued
        {
            get
            {
                long n = 0;
                foreach (MatchInputTick t in queue.Values) n += Bits(t.Buttons & MatchButtons.Presses);
                return n;
            }
        }

        public int PressesPending => Bits(presses);

        public static int Bits(int v)
        {
            int c = 0;
            for (; v != 0; v &= v - 1) c++;
            return c;
        }

        public static int BitOf(ushort button)
        {
            for (int b = 0; b < 16; b++)
                if (button == 1 << b) return b;
            throw new ArgumentException("not one button: " + button);
        }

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
            if (Conn != null && now - lastRx >= IdleMs) KickIdle();      // (room.js _timeouts)
            if (RoomPings && Conn != null && now - pingAt >= 1000)
            {
                pingAt = now;
                rm.Clear();
                rm.Type = RoomMsg.Ping;
                rm.Time = (uint)Math.Floor(now);
                Down(MatchCodec.EncodeRoom(rm));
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
                bool there = queue.TryGetValue(seq, out MatchInputTick t);
                ushort buttons;
                QueueAvg += ((there ? queue.Count - 1 : queue.Count) - QueueAvg) / 30;
                if (there)
                {
                    queue.Remove(seq);
                    OnTime++;
                    if (views.TryGetValue(seq, out double view))
                    {
                        views.Remove(seq);
                        bool led = viewLed.Remove(seq);
                        if (Conn != null)
                        {
                            ViewSeq.Add(seq);
                            ViewStepTick.Add(n);
                            ViewStepAt.Add(loop.Now);
                            ViewOf.Add(view);
                            ViewLed.Add(led);
                            ViewMeasure.Add(MeasureOf());
                        }
                    }
                    // room.js _take: the tick's buttons as _clean left them, the last input's from now on
                    buttons = MatchInputLimits.Read(t).Buttons;
                    lastButtons = buttons;
                    PressesOwn += Bits(buttons & MatchButtons.Presses);
                }
                else
                {
                    // missing: the last input's held buttons, no presses; away: no buttons
                    if (Conn != null) Missing++;
                    else Away++;
                    buttons = Conn != null ? (ushort)(lastButtons & MatchButtons.Held) : (ushort)0;
                }
                if (presses != 0)
                {
                    PressesMerged += Bits(presses & buttons);
                    PressesFromLate += Bits(presses & ~buttons);
                    buttons |= presses;
                    presses = 0;
                }
                for (int b = 0; b < 16; b++)
                    if ((buttons & MatchButtons.Presses & (1 << b)) != 0) pressesStepped[b]++;
                if (Conn != null)
                {
                    StepSeq.Add(seq);
                    StepOnTime.Add(there);
                    StepAt.Add(loop.Now);
                    StepButtons.Add(buttons);
                    StepTick.Add(there ? t : default);
                }
            }
            if (n % SnapEvery == 0 && Conn != null) SendSnapshot(n, false);
        }

        /// The snapshot of tick n: of the room's cadence, or fresh (a join's, at the tick now: its others' flags are
        /// those since the cadence's last snapshot tick, which room.js does not reset for it).
        void SendSnapshot(long n, bool fresh)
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
            Crowd?.Fill(rm.Snapshot, n, fresh ? n - n % SnapEvery : n - SnapEvery);
            if (Crowd != null && Crowd.Events)
            {
                // the events routed to the phone since the socket's last snapshot (room.js: cleared at a join)
                if (!fresh) Crowd.EventsOf(rm.Snapshot, Math.Max(eventsFrom, n - SnapEvery), n);
                eventsFrom = n;
            }
            Down(MatchCodec.EncodeRoom(rm));
        }

        void Down(byte[] bytes)
        {
            SimSocket s = Conn;
            if (s == null || !s.Open || s.RoomClosed) return;
            double at = s.Down.ArrivalFor(loop.Now, rnd);
            loop.At(at, () =>
            {
                if (s.Open) Phone.Receive(s, bytes);
            });
        }

        /// Nothing came on the socket for IdleMs: KICK IDLE, and the room closes its end (room.js _kick: the player is
        /// away until a new socket with its ticket comes).
        void KickIdle()
        {
            IdleKicks++;
            rm.Clear();
            rm.Type = RoomMsg.Kick;
            rm.Reason = (byte)MatchKick.Idle;
            Down(MatchCodec.EncodeRoom(rm));
            Conn.RoomClosed = true;
            Gone();
        }

        /// The phone's cut of socket s reaches the room (up its line, after everything sent on it before).
        public void CutArrives(SimSocket s)
        {
            When(loop.Now, () =>
            {
                s.Open = false;
                if (Conn == s) Gone();
            });
        }

        /// A message from the phone arrives (sent on socket s).
        public void Receive(SimSocket s, byte[] bytes)
        {
            When(loop.Now, () =>
            {
                MatchDecodeError err = MatchCodec.DecodeClient(bytes, cm);
                if (err != MatchDecodeError.None) throw new InvalidOperationException("the phone sent bytes that do not decode: " + err);
                if (s == Conn && s.Open && !s.RoomClosed) lastRx = loop.Now;
                if (!s.Open || s.RoomClosed || (cm.Type == ClientMsg.Input && s != Conn))
                {
                    // the socket went while this was on its way: it never comes
                    if (cm.Type == ClientMsg.Input)
                        for (int i = 0; i < cm.Count; i++) PressesClosed += Bits(cm.Ticks[i].Buttons & MatchButtons.Presses);
                    return;
                }
                switch (cm.Type)
                {
                    case ClientMsg.Hello:
                        Hello(s);
                        break;
                    case ClientMsg.Input:
                        Inputs();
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
                    case ClientMsg.Pong:
                        if (s == Conn)
                        {
                            // room.js _pong: the round trip of its own PING, smoothed by 1/8
                            double rtt = Math.Floor(loop.Now) - cm.Time;
                            if (rtt < 0 || rtt > 30000) break;
                            RoomPongs++;
                            Rtt = Rtt < 0 ? rtt : Rtt + (rtt - Rtt) / 8;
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
            lastRx = loop.Now;
            qflags = 0;
            pingAt = loop.Now - 1000;              // (room.js: a PING with the first wake, a quick round trip)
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
            if (Crowd != null && Crowd.Events)
            {
                // ROSTER (RECONNECT: WELCOME, ROSTER, ROUND, a full snapshot; this room sends no ROUND)
                rm.Clear();
                rm.Type = RoomMsg.Roster;
                for (int slot = 0; slot < Crowd.Players; slot++)
                    rm.Roster.Players[rm.Roster.Count++] = new MatchRosterPlayer {
                        Slot = (byte)slot, Team = (byte)Crowd.TeamOf(slot), Flags = RosterFlags.Connected | RosterFlags.Ready,
                        Name = "PLAYER " + slot.ToString(System.Globalization.CultureInfo.InvariantCulture), Outfit = "default" };
                Down(MatchCodec.EncodeRoom(rm));
            }
            SendSnapshot(Tick, true);
        }

        /// The socket went (room.js _away): its queued ticks were never stepped, so a new socket may send them again.
        public void Gone()
        {
            foreach (KeyValuePair<long, MatchInputTick> kv in queue)
            {
                recv[kv.Key % 64] = -1;
                PressesGone += Bits(kv.Value.Buttons & MatchButtons.Presses);
            }
            queue.Clear();
            views.Clear();
            viewLed.Clear();
            Conn = null;
        }

        void Inputs()
        {
            double view0 = cm.ViewTick + cm.ViewFrac / 256.0;
            for (int i = 0; i < cm.Count; i++)
            {
                long s = (long)cm.Seq + i;
                int k = (int)(s % 64);
                ushort pressed = (ushort)(cm.Ticks[i].Buttons & MatchButtons.Presses);
                PressesIn += Bits(pressed);
                if (recv[k] == s)
                {
                    Duplicate++;
                    PressesDuplicate += Bits(pressed);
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
                        if (pressed != 0) LatePresses++;
                        PressesMerged += Bits(presses & pressed);
                        presses |= pressed;
                        lateKept = s;
                    }
                    else PressesLateLost += Bits(pressed);
                    continue;
                }
                if (rel >= MatchProtocol.EarlyTicks || queue.Count >= MatchProtocol.EarlyTicks)
                {
                    Early++;
                    PressesEarly += Bits(pressed);
                    qflags |= QueueFlags.Early;
                    Bad();
                    continue;
                }
                recv[k] = s;
                if (MatchInputLimits.Read(cm.Ticks[i]).Impossible) Impossible++;
                queue[s] = cm.Ticks[i];
                views[s] = view0 + i;
                if (i == 0) viewLed.Add(s);
                else viewLed.Remove(s);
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

    /// The phone: MatchClock, MatchView (its MatchOthers) and MatchInputPacker in its frame loop as the session runs them
    /// (STEP 3b), PINGs as the clock asks (and a PONG for each of the room's), a player who presses buttons now and then,
    /// and a socket it can lose and open again.
    sealed class SimPhone
    {
        /// The presses the player makes (PressEveryMs), in turn at random.
        public static readonly ushort[] PressKinds = { MatchButtons.Jump, MatchButtons.Reload, MatchButtons.Heal, MatchButtons.Throw, MatchButtons.Wall };

        readonly SimLoop loop;
        readonly SimRandom rnd;
        readonly SimRandom pressRnd;                // (its own: the line's numbers are the same with presses or not)
        readonly SimRoom room;
        public readonly MatchClock Clock = new MatchClock();
        public readonly MatchView View = new MatchView();
        public readonly MatchInputPacker Packer;
        /// The view's others and frags (MatchOthersSimTests).
        public MatchOthers Others => View.Others;
        /// Each frame, once the others are placed for it and the events their drawing passed are told (MatchOthersSimTests
        /// and MatchViewSimTests look then).
        public Action<SimPhone> AfterOthers;
        /// Each room message as the frame reads it, before the phone takes it (MatchViewSimTests: what the room sent).
        public Action<SimPhone, MatchRoomMessage> Read;
        /// True while the frame reads the room's messages (the view tells what is told as it arrives), false while it draws.
        public bool Reading;
        public double FrameMs = 1000.0 / 60;
        public double FrameJitterMs = 2;
        public double ClockBase;                    // the phone's clock: ClockBase + sim time x (1 + Drift)
        public double Drift = 0;
        public double PauseFrom = -1, PauseUntil = -1;  // the app stands still: no frame, nothing read or sent
        public double BaseUpMs = 40, BaseDownMs = 40, JitterMs = 5, Loss;
        public double PressEveryMs;                 // the player presses about this often (0: never) ...
        public double PressFrom = 2000, PressUntil = double.PositiveInfinity;  // ... from, until (sim ms)
        /// The phone's line holds what each way carries from .. until (sim ms; Freeze), whatever socket is on it.
        public double UpFreezeFrom = -1, UpFreezeUntil = -1, DownFreezeFrom = -1, DownFreezeUntil = -1;
        SimSocket sock;
        // the socket as MatchSocket watches it (its ConnectWaitMs, FirstWordWaitMs and SilentMs; sim ms)
        double connectAt, openAt, heardAt, helloAt;
        bool opened, firstWord;
        readonly Queue<byte[]> inbox = new Queue<byte[]>();
        readonly MatchRoomMessage msg = new MatchRoomMessage();
        readonly MatchClientMessage sent = new MatchClientMessage();
        readonly byte[] buf = new byte[MatchProtocol.MaxHelloBytes];   // (HELLO is the longest)

        // what happened, for the tests
        public int Inputs, Pings, Welcomes, Pongs, Snapshots, Frames;
        /// Sockets the phone cut (the room silent, never open, or no first word in time) and KICKs it read; each made a
        /// new socket at once with the same ticket, as the session does (RECONNECT).
        public int Cuts, KicksRead;
        public long TicksSent, PressesSent;
        public readonly long[] PressesMade = new long[16];             // by bit
        public readonly List<double> PressAt = new List<double>();      // when each was made (sim ms)
        public readonly Dictionary<long, MatchInputTick> Packed = new Dictionary<long, MatchInputTick>();  // the newest for each seq
        public readonly Dictionary<long, MatchInputSample> Sampled = new Dictionary<long, MatchInputSample>();
        public long PackedAgain;                    // seqs packed again (a new run that gives them again)
        public readonly List<double> TickErrors = new List<double>();   // tick_now - the room's own, each frame
        public readonly List<double> TickErrorAt = new List<double>();
        public readonly List<long> SentFirst = new List<long>();
        public readonly List<int> SentCount = new List<int>();
        public readonly List<double> SentAt = new List<double>();
        public readonly List<double> PingAt = new List<double>();
        public readonly List<double> RateAt = new List<double>();
        public readonly List<double> Rates = new List<double>();
        public int RoomPings;                                           // the room's PINGs answered
        public readonly List<uint> KeptTicks = new List<uint>();        // the snapshots Others kept, in order: the tick ...
        public readonly List<ulong[]> KeptSlots = new List<ulong[]>();  // ... the slots of the others it carried ...
        public readonly List<ulong[]> KeptFrags = new List<ulong[]>();  // ... the ids of its frags ...
        public readonly List<int> KeptFired = new List<int>();          // ... and how many others it said fired

        /// Bit i of a 256-bit set.
        public static bool Has(ulong[] set, int i) => (set[i >> 6] & (1UL << (i & 63))) != 0;

        public SimPhone(SimLoop loop, SimRandom rnd, SimRoom room, ulong pressSeed = 1)
        {
            this.loop = loop;
            this.rnd = rnd;
            this.room = room;
            pressRnd = new SimRandom(pressSeed);
            room.Phone = this;
            Packer = new MatchInputPacker(Clock, new Sink(this));
        }

        public double Local(double simT) => ClockBase + simT * (1 + Drift);

        public SimSocket Socket => sock;

        public long PressesMadeInAll
        {
            get
            {
                long n = 0;
                foreach (long c in PressesMade) n += c;
                return n;
            }
        }

        /// The player's input for tick seq: running forward, the look swinging 6 turns either way and back (aim_yaw is
        /// never wrapped: the wire wraps it), the pitch past both its limits at the ends of its swing (the packer keeps
        /// it there), ADS held, FIRE held in bursts, SPRINT between; the others seen at MatchOthers' render time (NaN
        /// before the first snapshot: the packer sends the room's tick then).
        public MatchInputSample SampleFor(long seq, double now) => new MatchInputSample {
            MoveX = 0.6 * Math.Sin(seq * 0.004), MoveY = 0.8,
            Yaw = 40 * Math.Sin(seq * 0.003),
            Pitch = 1.3 * Math.Sin(seq * 0.011),
            Held = (ushort)(MatchButtons.Ads | ((seq / 40) % 3 == 0 ? MatchButtons.Fire : MatchButtons.Sprint)),
            Hand = 0, Stance = 0,
            ViewTick = Others.RenderTick,
        };

        sealed class Sink : IMatchInputSink
        {
            readonly SimPhone phone;

            public Sink(SimPhone phone) => this.phone = phone;

            public void SendInput(ReadOnlySpan<byte> input) => phone.SendInput(input);
        }

        /// An INPUT from the packer: on the socket now.
        void SendInput(ReadOnlySpan<byte> input)
        {
            if (sock == null) throw new InvalidOperationException("an INPUT with no socket: the packer has no input clock then");
            input.CopyTo(buf);
            if (MatchCodec.DecodeClient(new ReadOnlySpan<byte>(buf, 0, input.Length), sent) != MatchDecodeError.None)
                throw new InvalidOperationException("the packer's INPUT does not decode");
            Inputs++;
            TicksSent += sent.Count;
            for (int i = 0; i < sent.Count; i++) PressesSent += SimRoom.Bits(sent.Ticks[i].Buttons & MatchButtons.Presses);
            SentFirst.Add(sent.Seq);
            SentCount.Add(sent.Count);
            SentAt.Add(loop.Now);
            Up(sock, buf, input.Length);
        }

        /// A new socket: the connection takes a round trip and a half (TCP and TLS), then HELLO goes. It needs both ways
        /// of the line: one that holds while it is being made holds it until the line lets through again.
        public void Connect(double at)
        {
            loop.At(at, () =>
            {
                var s = new SimSocket(BaseUpMs, BaseDownMs, JitterMs, Loss);
                FreezeWays(s);
                sock = s;
                inbox.Clear();
                connectAt = loop.Now;
                opened = firstWord = false;
                double make = 1.5 * (BaseUpMs + BaseDownMs), ready = loop.Now + make;
                foreach ((double from, double until) in new[] { (UpFreezeFrom, UpFreezeUntil), (DownFreezeFrom, DownFreezeUntil) })
                    if (from < ready && until > loop.Now) ready = Math.Max(ready, until + make);
                loop.At(ready, () =>
                {
                    if (!s.Open || s != sock) return;
                    opened = true;
                    openAt = heardAt = loop.Now;
                    helloAt = Local(loop.Now);
                    int n = MatchCodec.WriteHello(buf, SimRoom.Ticket);
                    Up(s, buf, n);
                });
            });
        }

        /// The line holds what the chosen ways carry from `from` until `until` (sim ms), then lets it all through at once:
        /// the socket on it now and any made while it holds.
        public void Freeze(bool up, bool down, double from, double until)
        {
            if (up)
            {
                UpFreezeFrom = from;
                UpFreezeUntil = until;
            }
            if (down)
            {
                DownFreezeFrom = from;
                DownFreezeUntil = until;
            }
            if (sock != null) FreezeWays(sock);
        }

        void FreezeWays(SimSocket s)
        {
            if (UpFreezeUntil > UpFreezeFrom)
            {
                s.Up.FreezeFrom = UpFreezeFrom;
                s.Up.FreezeUntil = UpFreezeUntil;
            }
            if (DownFreezeUntil > DownFreezeFrom)
            {
                s.Down.FreezeFrom = DownFreezeFrom;
                s.Down.FreezeUntil = DownFreezeUntil;
            }
        }

        /// The phone gives up on its socket (MatchSocket's cut: no close handshake; the room hears of it when the cut
        /// reaches it up the line) and opens a new one at once with the same ticket.
        void Cut()
        {
            SimSocket s = sock;
            Cuts++;
            sock = null;
            inbox.Clear();
            double at = s.Up.ArrivalFor(loop.Now, rnd);
            loop.At(at, () => room.CutArrives(s));
            Clock.OnClosed(Local(loop.Now));
            Connect(loop.Now);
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
                Connect(loop.Now + after);
            });
        }

        public void StartFrames(double at) => loop.At(at, Frame);

        void Kept(MatchSnapshot s)
        {
            var slots = new ulong[4];
            var frags = new ulong[4];
            int fired = 0;
            for (int i = 0; i < s.OtherCount; i++)
            {
                slots[s.Others[i].Slot >> 6] |= 1UL << (s.Others[i].Slot & 63);
                if ((s.Others[i].Flags & OtherFlags.Fired) != 0) fired++;
            }
            for (int i = 0; i < s.FragCount; i++) frags[s.Frags[i].Id >> 6] |= 1UL << (s.Frags[i].Id & 63);
            KeptTicks.Add(s.Tick);
            KeptSlots.Add(slots);
            KeptFrags.Add(frags);
            KeptFired.Add(fired);
        }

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
            // (the room hears of a socket that went on its way: SimRoom.PressesClosed)
            loop.At(at, () => room.Receive(s, bytes));
        }

        /// MatchSocket.Poll's cuts, first in each frame: no open within ConnectWaitMs, no first word (WELCOME or KICK)
        /// within FirstWordWaitMs of the open, then nothing heard for SilentMs (a message waiting to be read is heard).
        void Watch()
        {
            if (sock == null) return;
            double t = loop.Now;
            if (!opened)
            {
                if (t - connectAt >= MatchSocket.ConnectWaitMs) Cut();
                return;
            }
            if (inbox.Count > 0) heardAt = t;
            if (!firstWord && t - openAt >= MatchSocket.FirstWordWaitMs) Cut();
            else if (firstWord && t - heardAt >= MatchSocket.SilentMs) Cut();
        }

        /// The room's KICK was read (IDLE: it heard nothing on the socket for SimRoom.IdleMs; no ban): the room closes
        /// the socket after it, and the phone opens a new one at once with the same ticket (RECONNECT).
        void KickRead()
        {
            SimSocket s = sock;
            KicksRead++;
            s.Open = false;
            sock = null;
            inbox.Clear();
            Clock.OnClosed(Local(loop.Now));
            Connect(loop.Now);
        }

        void Frame()
        {
            Frames++;
            double now = Local(loop.Now);
            Watch();
            Reading = true;
            while (inbox.Count > 0)
            {
                byte[] b = inbox.Dequeue();
                MatchDecodeError err = MatchCodec.DecodeRoom(b, msg);
                if (err != MatchDecodeError.None) throw new InvalidOperationException("the room sent bytes that do not decode: " + err);
                Read?.Invoke(this, msg);
                switch (msg.Type)
                {
                    case RoomMsg.Welcome:
                        Welcomes++;
                        firstWord = true;
                        if (!Clock.OnWelcome(msg.Welcome, now, helloAt)) throw new InvalidOperationException("a WELCOME the clock refused");
                        if (!View.OnMessage(msg, now)) throw new InvalidOperationException("a WELCOME the view refused");
                        break;
                    case RoomMsg.Kick:
                        if ((MatchKick)msg.Reason != MatchKick.Idle) throw new InvalidOperationException("a KICK this room never sends");
                        View.OnMessage(msg, now);
                        KickRead();
                        break;
                    case RoomMsg.Pong:
                        Pongs++;
                        Clock.OnPong(msg.Time, msg.Tick, now);
                        break;
                    case RoomMsg.Ping:
                        RoomPings++;
                        Up(sock, buf, MatchCodec.WritePong(buf, msg.Time));
                        break;
                    case RoomMsg.Snapshot:
                        Snapshots++;
                        Clock.OnSnapshot(msg.Snapshot, now);
                        int kept = Others.Snapshots;
                        View.OnMessage(msg, now);
                        if (Others.Snapshots != kept) Kept(msg.Snapshot);
                        break;
                    default:
                        View.OnMessage(msg, now);      // ROSTER (and ROUND, ERROR, RESULT: this room sends none)
                        break;
                }
            }
            Reading = false;
            if (sock != null && Clock.TryPing(now, out uint pt))
            {
                Pings++;
                PingAt.Add(now);
                int n = MatchCodec.WritePing(buf, pt);
                Up(sock, buf, n);
            }
            // the others for this frame (and the events their drawing passed), before the input's sample takes their time
            View.Advance(now);
            AfterOthers?.Invoke(this);
            // the player's presses since the last frame (the UI's events), then this frame's input ticks
            if (PressEveryMs > 0 && loop.Now >= PressFrom && loop.Now < PressUntil && pressRnd.Next() < FrameMs / PressEveryMs)
            {
                ushort b = PressKinds[(int)(pressRnd.NextU64() % (ulong)PressKinds.Length)];
                PressesMade[SimRoom.BitOf(b)]++;
                PressAt.Add(loop.Now);
                Packer.Press(b);
            }
            int due = Packer.Begin(now);
            for (int i = 0; i < due; i++)
            {
                long seq = Packer.NextSeq;
                MatchInputSample sample = SampleFor(seq, now);
                MatchInputTick t = Packer.Add(in sample);
                if (Packed.ContainsKey(seq)) PackedAgain++;
                Packed[seq] = t;
                Sampled[seq] = sample;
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
            Phone = new SimPhone(Loop, Rnd, Room, seed ^ 0x5DEECE66DUL) { BaseUpMs = upMs, BaseDownMs = downMs, JitterMs = jitterMs, Loss = loss, ClockBase = clockBase };
            Room.Start(0);
            Phone.StartFrames(3.3);
            Phone.Connect(500);
        }

        public void RunUntil(double ms) => Loop.RunUntil(ms);
    }

    /// The other fighters and the frags of a match as the room has them: the same at every tick on every runtime, with
    /// no random numbers (the line's stay the clock tests'), and what INTEREST sends the phone in slot 0 (team 0): its
    /// teammates (slots 1 .. Mates) always, an enemy while it is in sight, out of sight 2.5 s in every 7.5 s, each at its
    /// own time. Each fighter runs an 8 m circle at 6 m/s round its round's spawn, its look turning with it, and jumps
    /// 0.8 m high for 0.8 s every 2 s; every 20 s a new round moves everyone to a new spawn (MovedByRoom); each fires
    /// every 0.75 s (Fired). Both flags say "since the room's last snapshot tick of its cadence" (room.js resets them
    /// there, and not for a join's snapshot between two, which says them again). A frag goes up every second from a
    /// fighter and flies 3 s (8 m/s, a 4 m arc); ids (k + 1) & 0xff; every frag in the air is sent. The paths are
    /// smooth, so that between two snapshots a straight line misses them by millimetres (the quantum is 1/64 m).
    /// With Events (MatchViewSimTests), the EVENTS each tick routes to the phone (EventsOf, INTEREST): an other's shot as
    /// a SHOT while the phone sees it, else a NOISE; the phone's own SHOT every 20 ticks, its HIT every 50 (every 4th on
    /// a shield wall), its HURT every 70; a DOWN every 150 ticks round the room, the phone among them (a knock every 3rd,
    /// else out), a REVIVED 60 ticks after each; a FRAG as each frag leaves a hand (thrower 255 when it is hidden) and
    /// its BOOM as it ends; a shield wall up every 240 ticks, hit 60 later and down 120 after that (every 4th: never).
    /// Teams: the phone's (0) is slots 0 .. Mates, the others in fours.
    sealed class SimCrowd
    {
        public const long RoundTicks = 1200, SightCycle = 450, HiddenTicks = 150, ShotEvery = 45;
        public const long FragFirst = 30, FragEvery = 60, FragLife = 180;
        public const long DownEvery = 150, RevivedAfter = 60, WallEvery = 240;
        const double Speed = 6, Radius = 8, JumpTicks = 48, JumpEvery = 120, JumpHigh = 0.8;

        public readonly int Players, Mates;
        /// The snapshots of the cadence carry EVENTS, and a ROSTER follows each WELCOME (off: neither, as before).
        public bool Events;

        public SimCrowd(int players, int mates = 3)
        {
            Players = players;
            Mates = Math.Min(mates, players - 1);
        }

        static double Mod(double a, double m)
        {
            double r = a % m;
            return r < 0 ? r + m : r;
        }

        static long FloorDiv(long a, long m) => a >= 0 ? a / m : -((-a + m - 1) / m);

        /// Fighter `slot` at tick t (its fraction too): its feet (metres), its yaw and pitch (radians).
        public void Fighter(int slot, double t, out double x, out double y, out double z, out double yaw, out double pitch)
        {
            long round = (long)Math.Floor(t / RoundTicks);
            double cx = Mod(slot * 37 + round * 11, 60) - 30, cz = Mod(slot * 53 + round * 23, 60) - 30;
            double a = t * (Speed / Radius / 60) + slot;
            x = cx + Radius * Math.Sin(a);
            z = cz + Radius * Math.Cos(a);
            double u = Mod(t + slot * 13, JumpEvery) / JumpTicks;
            double up = Math.Sin(Math.PI * u);
            y = u < 1 ? JumpHigh * up * up : 0;
            yaw = Mod(a + Math.PI / 2, 2 * Math.PI);
            pitch = 0.3 * Math.Sin(2 * a);
        }

        /// Whether the room sends slot to the phone in its snapshot of tick n (INTEREST).
        public bool Sent(int slot, long n) => slot >= 1 && slot < Players && (slot <= Mates || Mod(n + slot * 97, SightCycle) >= HiddenTicks);

        static bool Between(long prev, long n, long every, long offset) => FloorDiv(n + offset, every) > FloorDiv(prev + offset, every);

        /// slot fired on a tick in (prev, n].
        public bool Fired(int slot, long prev, long n) => Between(prev, n, ShotEvery, slot * 7);

        /// A new round began on a tick in (prev, n]: everyone was moved.
        public static bool Moved(long prev, long n) => Between(prev, n, RoundTicks, 0);

        public static long FragThrown(long k) => FragFirst + k * FragEvery;
        public static byte FragId(long k) => (byte)((k + 1) & 0xff);

        /// The frags in the air at tick n: k = first .. last (none when last < first).
        public static void FragsAt(long n, out long first, out long last)
        {
            last = FloorDiv(n - FragFirst, FragEvery);
            first = Math.Max(0, FloorDiv(n - FragFirst - FragLife, FragEvery) + 1);
        }

        /// Frag k at tick t (between its throw and its end).
        public void Frag(long k, double t, out double x, out double y, out double z)
        {
            long thrown = FragThrown(k);
            int thrower = 1 + (int)(k % (Players - 1));
            Fighter(thrower, thrown, out double x0, out double y0, out double z0, out _, out _);
            double d = 8 * (t - thrown) / 60, dir = k * 1.3;
            x = x0 + d * Math.Sin(dir);
            z = z0 + d * Math.Cos(dir);
            y = y0 + 1.5 + 4 * Math.Sin(Math.PI * (t - thrown) / FragLife);
        }

        /// A slot's team: the phone's (0) is slots 0 .. Mates, the others in fours.
        public int TeamOf(int slot) => slot <= Mates ? 0 : 1 + (slot - Mates - 1) / 4;

        /// The slot of the DOWN of tick t (t % DownEvery == DownEvery / 2) and who did it: round the room, an enemy.
        public void DownOf(long t, out int victim, out int by)
        {
            long j = t / DownEvery;
            victim = (int)(j % Players);
            by = (victim + Mates + 1) % Players;
        }

        static long Rounded2(double metres) => (long)Math.Round(metres / 2) * 2;

        /// The events ticks (from, n] routed to the phone in slot 0, in the room's order, into snapshot n's EVENTS.
        public void EventsOf(MatchSnapshot s, long from, long n)
        {
            s.EventCount = 0;
            int enemies = Math.Max(1, Players - Mates - 1);
            for (long t = from + 1; t <= n; t++)
            {
                // the others' shots: a SHOT to a phone that sees the shooter, else a NOISE where it was (2 m)
                for (int slot = 1; slot < Players; slot++)
                {
                    if (!Between(t - 1, t, ShotEvery, slot * 7)) continue;
                    Fighter(slot, t, out double x, out double y, out double z, out double yaw, out _);
                    if (Sent(slot, n))
                        Add(s, new MatchEvent {
                            Kind = (byte)MatchEventKind.Shot, Shooter = (byte)slot, Weapon = (byte)(slot % 5),
                            X = MatchQuant.Pos16(x + 20 * Math.Sin(yaw)), Y = MatchQuant.Pos16(y + 1.4), Z = MatchQuant.Pos16(z + 20 * Math.Cos(yaw)),
                            What = (byte)ShotWhat.Map });
                    else
                        Add(s, new MatchEvent {
                            Kind = (byte)MatchEventKind.Noise, What = (byte)NoiseWhat.Gunshot,
                            X = MatchQuant.Pos16(Rounded2(x)), Y = MatchQuant.Pos16(Rounded2(y)), Z = MatchQuant.Pos16(Rounded2(z)) });
                }
                // the phone's own: its SHOT, its HIT, its HURT
                if (t % 20 == 0)
                    Add(s, new MatchEvent {
                        Kind = (byte)MatchEventKind.Shot, Shooter = 0, Weapon = 1,
                        X = MatchQuant.Pos16(t % 40), Y = MatchQuant.Pos16(1.25), Z = MatchQuant.Pos16(-(t % 30)), What = (byte)ShotWhat.Fighter });
                if (t % 50 == 7)
                {
                    bool wall = t % 200 == 7;
                    Add(s, new MatchEvent {
                        Kind = (byte)MatchEventKind.Hit, Victim = (byte)(wall ? 1 : Mates + 1 + t / 50 % enemies), Zone = (byte)(wall ? 1 : t % 3),
                        Damage = (ushort)(100 + t % 300), Flags = wall ? HitFlags.Wall : (t % 150 == 7 ? HitFlags.Killed : (byte)0) });
                }
                if (t % 70 == 11)
                {
                    int source = Mates + 1 + (int)(t / 70 % enemies);
                    Add(s, new MatchEvent {
                        Kind = (byte)MatchEventKind.Hurt, Cause = (byte)HurtCause.Gun, Dir = (byte)(t & 0xff), Damage = (ushort)(50 + t % 100),
                        Zone = (byte)HitZone.Body, From = Sent(source, n) ? (byte)source : MatchProtocol.None });
                }
                // the kill feed: a DOWN round the room, a REVIVED after it
                if (t % DownEvery == DownEvery / 2)
                {
                    DownOf(t, out int victim, out int by);
                    long j = t / DownEvery;
                    Add(s, new MatchEvent {
                        Kind = (byte)MatchEventKind.Down, Victim = (byte)victim, By = (byte)by, Weapon = (byte)(by % 5),
                        Flags = j % 3 == 0 ? DownFlags.Knocked : (byte)(DownFlags.Out | (j % 4 == 1 ? DownFlags.Headshot : 0)) });
                }
                if (t % DownEvery == (DownEvery / 2 + RevivedAfter) % DownEvery)
                {
                    DownOf(t, out int slot, out _);
                    Add(s, new MatchEvent { Kind = (byte)MatchEventKind.Revived, Slot = (byte)slot, By = (byte)((slot + 1) % Players) });
                }
                // frags: FRAG as one leaves a hand, BOOM as it ends
                if (t >= FragFirst && (t - FragFirst) % FragEvery == 0)
                {
                    long k = (t - FragFirst) / FragEvery;
                    int thrower = 1 + (int)(k % (Players - 1));
                    Frag(k, t, out double x, out double y, out double z);
                    double dir = k * 1.3;
                    Add(s, new MatchEvent {
                        Kind = (byte)MatchEventKind.Frag, Id = FragId(k), Thrower = Sent(thrower, n) ? (byte)thrower : MatchProtocol.None,
                        X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z),
                        Vx = MatchQuant.Vel16(8 * Math.Sin(dir)), Vy = MatchQuant.Vel16(4 * Math.PI / 3), Vz = MatchQuant.Vel16(8 * Math.Cos(dir)) });
                }
                if (t >= FragFirst + FragLife && (t - FragFirst - FragLife) % FragEvery == 0)
                {
                    long k = (t - FragFirst - FragLife) / FragEvery;
                    Frag(k, t, out double x, out double y, out double z);
                    Add(s, new MatchEvent {
                        Kind = (byte)MatchEventKind.Boom, Id = FragId(k), X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z) });
                }
                // the shield walls: up, hit, down (every 4th stands on)
                long w = t / WallEvery, at = t % WallEvery;
                byte id = (byte)((w + 1) & 0xff);
                if (at == 20)
                    Add(s, new MatchEvent {
                        Kind = (byte)MatchEventKind.Wall, Id = id, Team = (byte)(w % 2), X = MatchQuant.Pos16(w % 20 - 10), Z = MatchQuant.Pos16(5 - w % 10),
                        Yaw = (ushort)(w * 5000), Hp = 600 });
                if (at == 80) Add(s, new MatchEvent { Kind = (byte)MatchEventKind.WallHp, Id = id, Hp = (ushort)(600 - 50 - w % 100) });
                if (at == 200 && w % 4 != 3) Add(s, new MatchEvent { Kind = (byte)MatchEventKind.WallGone, Id = id });
            }
        }

        static void Add(MatchSnapshot s, MatchEvent e)
        {
            if (s.EventCount >= MatchProtocol.MaxItems) throw new InvalidOperationException("more events than a snapshot carries");
            s.Events[s.EventCount++] = e;
        }

        /// The others and frags of the phone's snapshot of tick n, its flags since tick prev (room.js _snapshotBytes:
        /// the fighters in slot order).
        public void Fill(MatchSnapshot s, long n, long prev)
        {
            bool moved = Moved(prev, n);
            s.OtherCount = 0;
            for (int slot = 1; slot < Players; slot++)
            {
                if (!Sent(slot, n)) continue;
                Fighter(slot, n, out double x, out double y, out double z, out double yaw, out double pitch);
                ref MatchOther o = ref s.Others[s.OtherCount++];
                o.Slot = (byte)slot;
                o.X = MatchQuant.Pos16(x);
                o.Y = MatchQuant.Pos16(y);
                o.Z = MatchQuant.Pos16(z);
                o.Yaw = MatchQuant.Yaw16(yaw);
                o.Pitch = MatchQuant.Pitch8(pitch);
                o.Flags = (ushort)(OtherFlags.Seen | (y <= 0 ? OtherFlags.OnFloor : 0) | (Fired(slot, prev, n) ? OtherFlags.Fired : 0)
                    | (moved ? OtherFlags.MovedByRoom : 0));
                o.Weapon = (byte)(slot % 5);
                o.Hp = 200;
            }
            FragsAt(n, out long first, out long last);
            s.FragCount = 0;
            for (long k = first; k <= last; k++)
            {
                Frag(k, n, out double x, out double y, out double z);
                s.Frags[s.FragCount++] = new MatchFrag { Id = FragId(k), X = MatchQuant.Pos16(x), Y = MatchQuant.Pos16(y), Z = MatchQuant.Pos16(z) };
            }
        }
    }
}
