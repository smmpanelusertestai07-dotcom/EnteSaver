// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchClock.cs, assembly WolfArena.Net.Protocol
// (engine-free). The phone's side of TIMING in design/MATCH_SERVER.txt (lane/matchsrv at c59ec9c,
// Tools/ported_from/unet.txt): which seq the phone samples when, so that each input reaches the room just before
// the room steps it, and the room's tick now.
//
// THE CONTRACT. The room steps seq s on tick s + D, D = WELCOME.tick + 1 - WELCOME.next_seq, fixed for the match (a
// reconnect's WELCOME gives the same D), whether the input came or not: a tick that comes after its step is late (its
// stick and look are dropped), one that comes 12 or more seqs ahead is early (dropped). So the phone keeps tick_now =
// the room's tick (PONG 0x85's tick + half the round trip, smoothed; HALF A TICK), sends seq tick_now + lead - D with
// lead = half the round trip + 2 ticks, and keeps the room's queue of its ticks near 2 (SNAPSHOT byte 9) by running its
// 60 Hz input clock up to 2 % faster when the queue is under 1 and up to 2 % slower when it is over 3 (THE QUEUE'S
// BAND). Byte 9's bit 5 (late) with ack_seq at or past the newest seq sent: the phone is behind and jumps to ack_seq +
// 1 + the round trip in ticks + 2. Bit 6 (early): it is ahead and goes on from ack_seq + queue + 1 at the room's pace
// (THE EARLY REBASE: once the room's clock reaches it). After a stall (the app paused, a long frame, a reconnect) it
// never sends the ticks it missed (the room played them with the last input): it goes on with the seq for the room's
// tick now plus its lead. PING 4 times in the first second of a socket (a quick start), then every 2 s.
//
// THE QUEUE'S BAND. The design names its ends: under 1 the clock runs the whole 2 % faster, over 3 the whole 2 %
// slower. Between them it steers toward 2 in proportion (1 % faster at 1.5, 60 Hz at 2, 1 % slower at 2.5): a clock
// that left the band alone rested in the simulated room (MatchRoomSim) wherever its run had started (1 to 3), and on
// a phone whose clock runs 500 ppm slow at 1, the edge, with late ticks. And the band's numbers are for 2 ticks an
// INPUT (up to 8 players): the queue drops by one a tick and rises by a whole INPUT at once, so a longer INPUT
// swings it further, and the band steers byte 9 less (input_batch - 2) / 2: near 3 for 4 ticks an INPUT, near 5 for
// 8 (QueueTarget). Held near 2, 4 ticks an INPUT left each INPUT's first tick half a tick to spare where the lead
// means 2: in the simulated 50-player room 3.4 % of the ticks came late on a line whose delay varies by up to 40 ms
// each way, against 0.1 % near 3 (8 ticks an INPUT, which the newer design weighs for big rooms: 23 % late near 2,
// under 0.1 % near 5). The room sees only a queue nearer what the lead means; with 2 ticks an INPUT nothing changes.
//
// HALF A TICK. PONG's tick is the last tick the room stepped: when it answered, the room's clock was already in the
// tick after it, half a tick in on average. tick_now adds that half (the design's "that tick + half the round trip"
// taken literally runs half a tick behind the room), so that lead = half the round trip + 2 really leaves the 2 ticks
// the room's queue is meant to hold when a run starts (the first PONG, a stall, a reconnect). In the simulated room
// (MatchClockSimTests) the literal formula had tick_now 0.9 of a tick behind the room (0.4 with the half: the rest is
// the phone's frame, which reads an answer a little after it came) and its runs started at a queue near 1.
//
// THE FRAME'S SWING. The phone samples its input once a frame, so the ticks a frame gives leave together and the next
// ones wait for the next frame: a 60 FPS phone loses up to one tick of the lead's 2 that way (an INPUT's first tick
// leaves 1 to 2 ticks before its step), a 10 FPS phone up to six, and the design's numbers (a queue near 2, a stall
// after 100 ms, which is the room's own loop's rule) are a 60 FPS phone's. Taken as they are, a phone whose frames are
// more than 100 ms apart had a "stall" every frame: every PONG counted stale (its PING went out before the last
// stall), so the input clock never started and the room stepped the player standing still; and a phone that slowed
// to 9 FPS in a match started a new run every frame, each INPUT's first tick waiting a frame for its second and coming
// late (MatchClockSimTests: 0 % on time below 10 FPS, where Godot still plays: project.godot's
// max_physics_steps_per_frame 6 steps 6 of the 6.7 ticks a 9 FPS frame owes). So the clock learns the phone's frames
// (Advance's gaps up to 400 ms: their mean and mean deviation), and:
// - a stall is a gap of more than 3 of the phone's long frames (mean + 2 deviations), and never one of 100 ms or less
//   (6 ticks, as before): a slow frame is no stall. Its ticks all come (a frame gives at most StallTicks +
//   input_batch + the ahead; any more are the oldest, which would come late anyway, and are skipped).
// - the clock samples ahead by its long frame less one tick (Ahead: its mean frame, and two mean deviations past a
//   quarter of a tick; 0 at a steady 60 FPS), so that every INPUT leaves at least one tick before its step at any
//   frame rate, as at 60 FPS, and the queue it steers byte 9 to moves up with it (QueueTarget: 2.5 at a steady 30 FPS,
//   near 5 at 10). The ahead stops where the newest tick of a frame would reach the room more than 10 ticks before
//   its step (the room drops a tick 12 or more ahead as EARLY, and many early ticks are KICK IMPOSSIBLE): 10 -
//   (input_batch + 1) - the line's jitter (half the smoothed round trip over the lowest of the last 8 PONGs; 0 to 6
//   ticks). Below about 8 FPS a frame then has more ticks than that window, and the oldest of a frame come late: as
//   the room's own rules make them, never early (5 FPS: 81 % on time).
// - every new run samples its ahead past where it starts, the early rebase's too.
//
// THE EARLY REBASE. Bit 6: the room dropped ticks as early and holds the phone's up to ack_seq + queue. The phone goes
// on from the next seq at the room's pace, its first INPUT leaving when the room's clock as the snapshot shows it
// (ack_seq + 1 + the round trip in ticks + 2: where a late jump goes) reaches that seq, so that the queue the room
// holds runs down to what the lead keeps first. Sent at once, the room's queue stayed near where the early mark had
// left it (12 less a round trip) for the seconds the band takes at 2 % (MatchClockSimTests, the room standing still
// 400 ms: a queue of 3.35 in the next 5 s at 60 FPS, 2.35 now), and a slow phone's run that left out its ahead (to
// stay clear of the early mark) came late: 83 % on time at 10 FPS, 73 % at 8 (99 % and 100 % now).
//
// WHAT THE CLOCK DECIDES NOTHING ABOUT. It never says what an input holds or what the room did with it: the room
// steps and decides everything (the design's WHY AND WHAT). It only paces the phone's sampling.
//
// HOW IT IS USED (the session, STEP 3b). Every call takes the phone's own clock in ms, the same for every call (the
// tests drive it with a simulated one): a monotonic one that goes on counting while the app is in the background, so
// that a pause is seen as the stall it is. For a message, the time it arrived if the transport stamps it, else the
// frame's (tick_now then runs up to half a frame behind; the band makes up for it).
//   OnWelcome(w, now)          every WELCOME (the first, and a reconnect's on its new socket)
//   TryPing(now, out t)        each frame: true when a PING 0x03 with phone_time t is due (send it at once)
//   OnPong(t, tick, now)       PONG 0x85 (the first after a WELCOME starts the input clock)
//   OnSnapshot(snap, now)      every SNAPSHOT 0x82 (its tick, ack_seq and byte 9)
//   Advance(now)               each frame: n input ticks are due now, seqs FirstSeq .. FirstSeq + n - 1: sample the
//                              input once per tick, oldest first, and pack them (STEP 1e)
//   NoteSent(seq)              after every INPUT sent: the newest seq in it
//   OnClosed(now)              the socket closed: nothing is due until the next WELCOME
// NewRun says that FirstSeq does not follow the last tick given: a new INPUT run starts there. Send what is waiting
// of the run before when FirstSeq is past it (late, but the room keeps the presses of a tick at most 30 ticks late),
// drop it when FirstSeq is not (those seqs come again). A forward run skips seqs that are never sent: the room steps
// them with the last input's held values and no presses.
//
// Where the INPUT's seq sits. "It sends seq tick_now + lead - D": an INPUT's seq is its FIRST tick (INPUT: "the
// sequence number of the first tick here"), so the clock samples input_batch - 1 ticks ahead of it, the newest tick
// of a message being sampled as it leaves. With 4 ticks per INPUT (above 8 players) a clock that sampled at
// tick_now + lead - D would send every message's first tick 3 ticks late, past the 2 ticks the lead keeps. A new
// run (the start, a stall, a jump) therefore has input_batch - 1 ticks due at once (input_batch when its target is a
// whole seq), and its first INPUT leaves as tick_now + lead - D reaches that INPUT's seq.
//
// Zero allocations per tick: everything is in fields, the arrays are made once.
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// The phone's input clock and its estimate of the room's clock (TIMING). One per match; Reset() for the next.
    public sealed class MatchClock
    {
        // ------------------------------------------------------------------------------------- the design's numbers

        /// The lead past half the round trip: the input for seq s reaches the room 2 ticks before tick s + D.
        public const double LeadMarginTicks = 2;
        /// The input clock runs up to 2 % faster or slower than 60 Hz ...
        public const double MaxTrim = 0.02;
        /// ... all of it faster when the room's queue of the phone's ticks is under 1, all of it slower when it is
        /// over 3, and 60 Hz at 2 (keep it near 2), for INPUTs of 2 ticks (THE QUEUE'S BAND).
        public const double QueueLow = 1;
        public const double QueueHigh = 3;
        /// PING 4 times in a socket's first second (a quick start: every 250 ms), then every 2 s.
        public const int QuickPings = 4;
        public const double QuickPingMs = 250;
        public const double PingMs = 2000;
        /// More ticks than this due at once is a stall, unless the phone's own frames are that long (THE FRAME'S
        /// SWING): the ticks missed are not sent. The room's own loop steps at most 6 ticks a wake and skips the rest
        /// (TIMING: "a stall longer than 100 ms").
        public const int StallTicks = 6;
        /// A stall is also a gap of more than this many of the phone's long frames (THE FRAME'S SWING).
        public const double StallFrames = 3;
        /// A gap between two frames longer than this is no frame (a pause, a load): the frame estimate leaves it out.
        public const double FrameCeilingMs = 400;
        /// The ahead stops where the newest tick of a frame would reach the room more than this many ticks before its
        /// step, the line's jitter counted (the room drops a tick 12 or more ahead as EARLY).
        public const double AheadQueueMost = 10;
        /// A smoothed value follows its samples by 1/8: the round trip and the room's clock (their first 8 samples
        /// averaged; room.js smooths its own round trip by 1/8 too) and the queue (from its first reading).
        public const int Smoothing = 8;
        /// A PONG later than this is not an answer to a PING of this socket (room.js ignores its own the same way).
        public const double MaxRttMs = 30000;
        /// The room's clock is believed to have moved when two PONGs in a row lie this many ticks beyond what their
        /// own round trip allows (their tick is a whole tick: the room's timer may be a little late).
        public const double ClockSlackTicks = 1;

        /// The room's clock is this far into the tick after the one a PONG or a WELCOME names, on average (HALF A
        /// TICK).
        public const double HalfTick = 0.5;

        const int PingRing = 8;                         // PINGs waiting for their PONG at once (16 s of them)
        const int RttRing = 8;                          // the last round trips measured, for the lowest (16 s of them)
        const double Whole = 1e-6;                      // a target this close to a whole seq is that seq

        // ------------------------------------------------------------------------------------- state

        // WELCOME
        bool welcomed;
        long d;                                         // seq s is stepped on tick s + D
        int tickHz = MatchProtocol.TickHz;
        double perMs = MatchProtocol.TickHz / 1000.0;   // ticks a millisecond
        int snapEvery = 2;
        int batch = 2;
        long floorSeq;                                  // this socket's WELCOME.next_seq (all before it are stepped)

        // the round trip and the room's clock
        int rttSamples;
        double srtt;                                    // ms, smoothed
        readonly double[] rttLast = new double[RttRing];    // this socket's last round trips (the lowest: the jitter)
        int rttLastCount;
        int rttLastNext;
        bool tickKnown;
        bool tickGuessed;                               // only WELCOME's tick so far (no round trip yet)
        double offset;                                  // tick_now(t) = offset + t x perMs
        int offsetSamples;
        bool suspect;                                   // the last PONG lay outside what the estimate allows
        double suspectOffset;
        bool socketFirstPong;                           // the first PONG on a socket is taken as it is

        // the PINGs
        readonly uint[] pingTime = new uint[PingRing];
        readonly double[] pingAt = new double[PingRing];
        readonly bool[] pingWaiting = new bool[PingRing];
        int pingNext;
        bool pinging;
        int quickSent;
        double pingDue;

        // the input clock
        bool syncing;                                   // a WELCOME came: waiting for its socket's first PONG
        bool running;
        double pos;                                     // the sampling position: seqs up to floor(pos) are due
        double posAt;                                   // the phone's time of pos
        long next;                                      // the next seq to give
        long lastGiven = -1;                            // the last seq given (-1: none on this socket)
        long runStart;
        long newestSent;
        double rate = 1;
        double queueAvg;
        bool queueKnown;
        double lastSeen;                                // the phone's time of the last call (stalls)
        bool seen;
        double stallAt = double.NegativeInfinity;

        // the phone's frames (Advance's gaps; THE FRAME'S SWING), ms
        bool framed;
        double frameAt;
        int frameSamples;
        double frameMean;
        double frameDev;

        // Advance's answer
        uint firstSeq;
        bool newRun;

        // ------------------------------------------------------------------------------------- readouts

        /// A WELCOME came (D and the rates are the room's).
        public bool Welcomed => welcomed;
        /// D: seq s is stepped on tick s + D. Fixed for the match.
        public long D => d;
        /// WELCOME's tick_hz, snap_every and input_batch (60, 2 or 3, 2 or 4 in v1).
        public int TickHz => tickHz;
        public int SnapEvery => snapEvery;
        public int InputBatch => batch;
        /// Between a WELCOME and its socket's first PONG: no input tick is due yet (the lead needs the round trip).
        public bool Syncing => syncing;
        /// The input clock runs: Advance gives ticks.
        public bool Running => running;
        /// The round trip in ms, smoothed over this socket's PONGs (the last socket's until its first; 0 before any).
        public double RttMs => srtt;
        /// The lead in ticks: half the round trip plus 2.
        public double LeadTicks => srtt * perMs / 2 + LeadMarginTicks;
        /// The room's clock is known (from a WELCOME, then the PONGs).
        public bool TickKnown => tickKnown;
        /// The input clock's speed against 60 Hz: 0.98 .. 1.02.
        public double Rate => rate;
        /// The room's queue of this phone's ticks, smoothed (SNAPSHOT byte 9); NaN before the run's first reading.
        public double QueueAverage => queueKnown ? queueAvg : double.NaN;
        /// The queue the clock steers byte 9 to: 2 for INPUTs of 2 ticks from a 60 FPS phone, 1 more for each 2
        /// ticks more an INPUT (THE QUEUE'S BAND: 3 for 4 ticks an INPUT, 5 for 8), and the ahead less half of what
        /// the phone's frames add to one tick (THE FRAME'S SWING: 2.5 at 30 FPS, near 5 at 10).
        public double QueueTarget => (QueueLow + QueueHigh) / 2 + BatchSwing + Ahead - (FrameTicksMean - 1) / 2;

        // How much further than an INPUT of 2 ticks one of input_batch swings the room's queue, on average.
        double BatchSwing => (batch - 2) / 2.0;

        /// The phone's frames, from Advance's gaps (those up to FrameCeilingMs): their smoothed mean and mean
        /// deviation in ms (THE FRAME'S SWING). 1000 / tick_hz and 0 before the first.
        public double FrameMs => frameMean;
        public double FrameDeviationMs => frameDev;

        // A frame in ticks, at least one (a phone faster than 60 FPS samples each tick on its own frame anyway), less a
        // twentieth of a tick, so that a steady 60 FPS phone's frames (a little over or under 1000/60 ms each) are the
        // design's phone exactly.
        double FrameTicksMean => Math.Max(1, frameMean * perMs - 0.05);

        /// The ticks the clock samples ahead of its position (THE FRAME'S SWING): the phone's mean frame less one tick,
        /// and two mean deviations of its frames past the first quarter of a tick (a frame's ordinary wobble moves
        /// nothing), so that the ticks due before the next frame leave in this one; 0 at a steady 60 FPS; never more
        /// than AheadMost.
        public double Ahead
        {
            get
            {
                double a = FrameTicksMean - 1;
                double wobble = 2 * frameDev * perMs - DevSlackTicks;
                if (wobble > 0) a += wobble;
                double most = AheadMost;
                return a > most ? most : a;
            }
        }

        // Two mean deviations of the phone's frames up to this much (4 ms at 60 ticks a second) add no ahead.
        const double DevSlackTicks = 0.25;

        /// The most the clock samples ahead: where the newest tick of a frame reaches the room AheadQueueMost ticks
        /// before its step, the line's jitter counted (THE FRAME'S SWING).
        public double AheadMost => Math.Max(0, AheadQueueMost - (batch + 1) - JitterTicks);

        /// How much sooner than the smoothed round trip says an INPUT may reach the room, in ticks: half the smoothed
        /// round trip over the lowest of this socket's last 8 (0 before the second).
        public double JitterTicks
        {
            get
            {
                if (rttLastCount < 2) return 0;
                double low = double.PositiveInfinity;
                for (int i = 0; i < rttLastCount; i++)
                    if (rttLast[i] < low) low = rttLast[i];
                double j = (srtt - low) / 2 * perMs;
                return j > 0 ? j : 0;
            }
        }

        /// A gap between two calls longer than this is a stall: StallTicks, or StallFrames of the phone's long frames.
        public double StallMs => Math.Max(StallTicks / perMs, StallFrames * (frameMean + 2 * frameDev));
        /// The next seq the clock will give, and the first seq of the run it is in.
        public long NextSeq => next;
        public long RunStart => runStart;
        /// The newest seq of an INPUT sent in this run (NoteSent), RunStart - 1 before the first.
        public long NewestSent => newestSent;

        /// The first seq of the ticks the last Advance gave.
        public uint FirstSeq => firstSeq;
        /// The last Advance's ticks do not follow the tick before: a new INPUT run starts at FirstSeq.
        public bool NewRun => newRun;

        // Counts, for the tests and the report (none of them is a ban: an honest phone's network makes them all).
        public int Welcomes { get; private set; }
        /// A reconnect's WELCOME that gave another D (the design says it never does): the room's is taken.
        public int DChanges { get; private set; }
        /// A SNAPSHOT whose ack_seq is not its tick - D.
        public int DMismatches { get; private set; }
        public int PingsSent { get; private set; }
        public int Pongs { get; private set; }
        /// PONGs that answer no PING of this socket (or after 30 s).
        public int PongsRefused { get; private set; }
        /// PONGs whose round trip has a stall of the phone in it: not a measure of the line.
        public int PongsStale { get; private set; }
        /// Times the room's clock was found to have moved (a stall it skipped, a restart).
        public int ClockResets { get; private set; }
        public int Stalls { get; private set; }
        /// Seqs never sent: the start, a stall or a jump went past them, or a frame longer than the most a frame
        /// gives (the room stepped them with the last input).
        public long SkippedTicks { get; private set; }
        /// Frames that owed more ticks than a frame gives (their oldest skipped) without being a stall.
        public int LongFrames { get; private set; }
        public int LateJumps { get; private set; }
        public int EarlyRebases { get; private set; }
        /// SNAPSHOTs made before the run's first INPUT reached the room: their byte 9 is about the run before.
        public int StaleSnapshots { get; private set; }
        public int Runs { get; private set; }
        public long TicksGiven { get; private set; }

        /// The room's tick now, with its fraction: PONG's tick + half a tick + half the round trip, smoothed, run on
        /// with the phone's clock. Before the first PONG, WELCOME's (its way here not counted). NaN before any WELCOME.
        public double TickNow(double nowMs) => tickKnown ? offset + nowMs * perMs : double.NaN;

        /// The INPUT seq the design names for the phone's time now: tick_now + lead - D.
        public double TargetSeq(double nowMs) => TickNow(nowMs) + LeadTicks - d;

        // ------------------------------------------------------------------------------------- a match

        public MatchClock() => Reset();

        /// A new match: everything forgotten.
        public void Reset()
        {
            welcomed = false;
            d = 0;
            tickHz = MatchProtocol.TickHz;
            perMs = tickHz / 1000.0;
            snapEvery = 2;
            batch = 2;
            floorSeq = 0;
            rttSamples = 0;
            srtt = 0;
            rttLastCount = 0;
            rttLastNext = 0;
            tickKnown = false;
            tickGuessed = false;
            offset = 0;
            offsetSamples = 0;
            suspect = false;
            suspectOffset = 0;
            socketFirstPong = false;
            Array.Clear(pingWaiting, 0, PingRing);
            pingNext = 0;
            pinging = false;
            quickSent = 0;
            pingDue = 0;
            syncing = false;
            running = false;
            pos = 0;
            posAt = 0;
            next = 0;
            lastGiven = -1;
            runStart = 0;
            newestSent = -1;
            rate = 1;
            queueAvg = 0;
            queueKnown = false;
            seen = false;
            lastSeen = 0;
            stallAt = double.NegativeInfinity;
            framed = false;
            frameAt = 0;
            frameSamples = 0;
            frameMean = 1000.0 / tickHz;
            frameDev = 0;
            firstSeq = 0;
            newRun = false;
            Welcomes = DChanges = DMismatches = PingsSent = Pongs = PongsRefused = PongsStale = ClockResets = 0;
            Stalls = LateJumps = EarlyRebases = StaleSnapshots = Runs = LongFrames = 0;
            SkippedTicks = TicksGiven = 0;
        }

        /// A WELCOME 0x81 on a new socket. False for one this clock cannot run (a tick_hz, snap_every or input_batch of
        /// 0, or more than 8 ticks an INPUT): the room's codec makes none, so the session treats it as a broken room.
        public bool OnWelcome(in MatchWelcome w, double nowMs)
        {
            if (w.TickHz == 0 || w.SnapEvery == 0 || w.InputBatch == 0 || w.InputBatch > MatchProtocol.MaxInputTicks)
                return false;
            long dNow = (long)w.Tick + 1 - w.NextSeq;
            if (welcomed && dNow != d) DChanges++;      // the room's word decides when it steps a seq
            d = dNow;
            if (w.TickHz != tickHz) tickKnown = false;  // another tick rate: the estimate of the room's clock is void
            welcomed = true;
            Welcomes++;
            tickHz = w.TickHz;
            perMs = tickHz / 1000.0;
            snapEvery = w.SnapEvery;
            batch = w.InputBatch;
            // Everything before next_seq is stepped; everything the old socket sent past it the room forgot (its
            // queue goes when a socket goes), so this socket may send those seqs again.
            floorSeq = w.NextSeq;
            next = w.NextSeq;
            lastGiven = -1;
            if (!tickKnown || tickGuessed)
            {
                // Before any round trip: the tick WELCOME gives, as if it took no time on the way (the first PONG
                // replaces it; a later WELCOME's is a better guess). Something to show the lobby's clock with.
                offset = w.Tick + HalfTick - nowMs * perMs;
                tickKnown = true;
                tickGuessed = true;
                offsetSamples = 0;
            }
            suspect = false;
            socketFirstPong = true;
            // The input clock waits for this socket's first PONG: the lead is half ITS round trip (a reconnect may
            // come over another network), averaged afresh from it.
            rttSamples = 0;
            rttLastCount = 0;
            rttLastNext = 0;
            running = false;
            syncing = true;
            newRun = false;
            rate = 1;
            queueKnown = false;
            Array.Clear(pingWaiting, 0, PingRing);
            pinging = true;
            quickSent = 0;
            pingDue = nowMs;
            seen = true;
            lastSeen = nowMs;
            return true;
        }

        /// The socket closed (dropped, kicked, or left): nothing is due and no PING is sent until the next WELCOME.
        /// D, the round trip and the room's clock are kept for a reconnect.
        public void OnClosed(double nowMs)
        {
            Seen(nowMs);
            running = false;
            syncing = false;
            pinging = false;
            Array.Clear(pingWaiting, 0, PingRing);
        }

        // ------------------------------------------------------------------------------------- PING and PONG

        /// True when a PING 0x03 is due now: send it at once with phoneTime (the phone's clock in whole ms, kept to
        /// 32 bits: MatchCodec.WritePing). 4 in the first second of a socket, then every 2 s.
        public bool TryPing(double nowMs, out uint phoneTime)
        {
            phoneTime = 0;
            if (!pinging) return false;
            Seen(nowMs);
            if (nowMs < pingDue) return false;
            phoneTime = PhoneTime(nowMs);
            pingTime[pingNext] = phoneTime;
            pingAt[pingNext] = nowMs;
            pingWaiting[pingNext] = true;
            pingNext = (pingNext + 1) % PingRing;
            double every = quickSent < QuickPings - 1 ? QuickPingMs : PingMs;
            if (quickSent < QuickPings) quickSent++;
            // On the schedule (a late frame does not push the next PING later), but never two at once after a stall.
            pingDue += every;
            if (pingDue <= nowMs) pingDue = nowMs + every;
            PingsSent++;
            return true;
        }

        /// The phone_time a PING sent at nowMs carries: the phone's clock in whole ms, kept to 32 bits (it wraps
        /// after 49.7 days: the round trip is taken from the time the PING was sent, never from this number).
        public static uint PhoneTime(double nowMs) => unchecked((uint)(long)Math.Floor(nowMs));

        /// PONG 0x85: the phone_time of a PING of this socket and the room's tick when it answered. False when it
        /// answers no PING of this socket (or came after 30 s). The first one after a WELCOME starts the input clock.
        public bool OnPong(uint phoneTime, uint roomTick, double nowMs)
        {
            Seen(nowMs);
            int i = WaitingPing(phoneTime);
            if (i < 0)
            {
                PongsRefused++;
                return false;
            }
            pingWaiting[i] = false;
            double rtt = nowMs - pingAt[i];
            if (rtt < 0 || rtt > MaxRttMs)
            {
                PongsRefused++;
                return false;
            }
            if (pingAt[i] < stallAt)
            {
                // The phone itself stood still while this PING was out (or before it read the answer): the time is
                // not the line's. A start waits for the next one. (A PING sent by the call that found the stall left
                // after it.)
                PongsStale++;
                return true;
            }
            Pongs++;
            // A slow answer (more than twice the round trip so far: a queue on one way) says little about which
            // way was slow: it moves the round trip, and the room's clock only as far as it is sure of: not at all.
            bool slow = rttSamples > 0 && rtt > 2 * srtt;
            rttSamples++;
            srtt = rttSamples == 1 ? rtt : srtt + (rtt - srtt) / Math.Min(rttSamples, Smoothing);
            rttLast[rttLastNext] = rtt;
            rttLastNext = (rttLastNext + 1) % RttRing;
            if (rttLastCount < RttRing) rttLastCount++;
            double half = rtt * perMs / 2;
            TakeClock(roomTick + HalfTick + half - nowMs * perMs, half, slow);
            if (syncing) Start(nowMs);
            return true;
        }

        int WaitingPing(uint phoneTime)
        {
            for (int i = 0; i < PingRing; i++)
                if (pingWaiting[i] && pingTime[i] == phoneTime) return i;
            return -1;
        }

        /// One PONG's estimate of the room's clock: tick_now = its tick + half a tick + half the round trip, which
        /// is right to within that half (the way there and the way back need not be equal) and half a tick (the
        /// room's tick is a whole one). Smoothed; a sample outside what the estimate allows is a sign that the room's
        /// clock moved (its loop skipped a stall, or it restarted), believed when the next PONG agrees with it.
        void TakeClock(double o, double half, bool slow)
        {
            bool fits = Math.Abs(o - offset) <= half + 1 + ClockSlackTicks;
            if (tickGuessed || (socketFirstPong && !fits))
            {
                if (!tickGuessed) ClockResets++;
                SetClock(o);
            }
            else if (!fits)
            {
                if (suspect && Math.Abs(o - suspectOffset) <= half + 1 + ClockSlackTicks)
                {
                    ClockResets++;
                    SetClock(o);
                }
                else
                {
                    suspect = true;
                    suspectOffset = o;
                }
            }
            else
            {
                suspect = false;
                if (!slow)
                {
                    offsetSamples++;
                    offset += (o - offset) / Math.Min(offsetSamples, Smoothing);
                }
            }
            socketFirstPong = false;
        }

        void SetClock(double o)
        {
            offset = o;
            offsetSamples = 1;
            tickKnown = true;
            tickGuessed = false;
            suspect = false;
        }

        // ------------------------------------------------------------------------------------- SNAPSHOT byte 9

        /// SNAPSHOT 0x82's tick, ack_seq and queue byte (QueueFlags).
        public void OnSnapshot(MatchSnapshot s, double nowMs) => OnSnapshot(s.Tick, s.AckSeq, s.Queue, nowMs);

        /// SNAPSHOT 0x82's tick, ack_seq and queue byte (QueueFlags).
        public void OnSnapshot(uint tick, uint ackSeq, byte queue, double nowMs)
        {
            Seen(nowMs);
            if (ackSeq == MatchProtocol.NoSeq) return;
            long ack = ackSeq;
            // ack_seq is the seq the room stepped on the snapshot's tick: tick - D (SEQ AND TICK MOVE TOGETHER).
            if (welcomed && (long)tick - ack != d) DMismatches++;
            if (!running) return;
            if (ack < runStart)
            {
                // Made before the run's first INPUT reached the room: byte 9 tells of the run before (a stall, a
                // jump). Acting on it again would undo what the jump just did.
                StaleSnapshots++;
                return;
            }
            int q = queue & QueueFlags.CountMask;
            if ((queue & QueueFlags.Late) != 0 && ack >= newestSent)
            {
                // Behind: the room has stepped every seq the phone sent. The next seq it steps is ack + 1; an INPUT
                // sent now reaches it a round trip after the snapshot left (the snapshot's way here, the INPUT's way
                // there), and 2 ticks of lead on top.
                LateJumps++;
                Run(nowMs, ack + 1 + srtt * perMs + LeadMarginTicks, false);
                return;
            }
            if ((queue & QueueFlags.Early) != 0)
            {
                // Ahead: the room dropped ticks as early. It holds the ones up to ack + queue: go on from the next,
                // when the room's clock as this snapshot shows it reaches it (where a late jump goes): an INPUT sent
                // then reaches the room as the queue it holds runs down to what the lead keeps.
                EarlyRebases++;
                Run(nowMs, ack + 1 + srtt * perMs + LeadMarginTicks, true, ack + q + 1);
                return;
            }
            queueAvg = queueKnown ? queueAvg + (q - queueAvg) / Smoothing : q;
            queueKnown = true;
            rate = RateFor(queueAvg - (QueueTarget - 2));
        }

        /// The input clock's speed for a smoothed queue of INPUTs of 2 ticks from a 60 FPS phone (THE QUEUE'S BAND:
        /// a longer INPUT's and a slower phone's come here less what QueueTarget adds to 2): 2 % faster at 1 and
        /// under, 60 Hz at 2, 2 % slower at 3 and over, in proportion between.
        public static double RateFor(double queue)
        {
            double mid = (QueueLow + QueueHigh) / 2;
            double e = (mid - queue) / (mid - QueueLow);
            if (e > 1) e = 1;
            else if (e < -1) e = -1;
            return 1 + MaxTrim * e;
        }

        // ------------------------------------------------------------------------------------- the input clock

        /// The input ticks due now: seqs FirstSeq .. FirstSeq + n - 1 (NewRun when FirstSeq does not follow the last
        /// tick given). Sample the input once for each, oldest first. 0 before the first PONG after a WELCOME. Call it
        /// once a frame, also before the WELCOME: its gaps are the phone's frames (THE FRAME'S SWING).
        public int Advance(double nowMs)
        {
            newRun = false;
            Seen(nowMs);
            Frame(nowMs);
            if (!running) return 0;
            double dt = nowMs - posAt;
            if (dt > 0)
            {
                pos += dt * perMs * rate;
                posAt = nowMs;
            }
            double ahead = Ahead;
            long last = (long)Math.Floor(pos + ahead + Whole);
            if (last < next) return 0;
            // A frame gives at most a stall's ticks, one INPUT and the ahead (never a flood: a stall started a new run
            // already, and a run starts with at most input_batch ticks and the ahead due). A longer frame that is no
            // stall skips its oldest ticks: they would come late, and the room steps a tick that never came with the
            // last input's held values, as it does a late one.
            long most = StallTicks + batch + (long)Math.Ceiling(ahead);
            if (last - next + 1 > most)
            {
                LongFrames++;
                SkippedTicks += last - most + 1 - next;
                next = last - most + 1;
            }
            firstSeq = (uint)next;
            newRun = lastGiven < 0 || next != lastGiven + 1;
            int n = (int)(last - next + 1);
            next = last + 1;
            lastGiven = last;
            TicksGiven += n;
            return n;
        }

        /// One more frame (Advance's call): its gap goes into the frame estimate unless it is no frame
        /// (FrameCeilingMs). The first 8 are averaged, then each moves the estimate 1/8 of the way, as the round trip's
        /// do.
        void Frame(double nowMs)
        {
            if (framed && nowMs > frameAt)
            {
                double gap = nowMs - frameAt;
                if (gap <= FrameCeilingMs)
                {
                    frameSamples++;
                    if (frameSamples == 1)
                    {
                        frameMean = gap;
                        frameDev = 0;
                    }
                    else
                    {
                        int k = Math.Min(frameSamples, Smoothing);
                        frameDev += (Math.Abs(gap - frameMean) - frameDev) / k;
                        frameMean += (gap - frameMean) / k;
                    }
                }
            }
            if (!framed || nowMs > frameAt) frameAt = nowMs;
            framed = true;
        }

        /// An INPUT went: newestSeq is its newest tick's seq (its seq + count - 1).
        public void NoteSent(uint newestSeq)
        {
            if (newestSeq > newestSent) newestSent = newestSeq;
        }

        /// Every call says the phone runs. A gap of more than StallMs is a stall: the phone stood still (the app
        /// paused, a frame far longer than its others; a slow phone's every frame is none: THE FRAME'S SWING). The
        /// ticks it missed are not sent: the input clock starts again at the seq for the room's tick now plus its lead,
        /// unless it is ahead of that already.
        void Seen(double nowMs)
        {
            if (seen && nowMs - lastSeen > StallMs)
            {
                Stalls++;
                stallAt = nowMs;
                if (running)
                {
                    double target = TargetSeq(nowMs);
                    if (Math.Ceiling(target - Whole) > next) Run(nowMs, target, false);
                    else posAt = nowMs;     // ahead of the target even so: the stalled time is not made up
                }
            }
            if (!seen || nowMs > lastSeen) lastSeen = nowMs;
            seen = true;
        }

        /// The first PONG after a WELCOME: the run starts at the seq the design names, tick_now + lead - D.
        void Start(double nowMs)
        {
            syncing = false;
            Run(nowMs, TargetSeq(nowMs), false);
        }

        /// A new run whose first INPUT has the seq x names (the next whole seq at or after it) and leaves when x
        /// reaches it: the clock is input_batch - 1 ticks past x (and Advance samples the ahead past that). Never
        /// before this socket's WELCOME.next_seq; never back over seqs this socket sent (it goes on from the next at
        /// once), but for an early rebase (back: the room dropped them): that one goes on from `from`, the seq after
        /// what the room holds, its first INPUT leaving when x reaches it (THE EARLY REBASE).
        void Run(double nowMs, double x, bool back, long from = 0)
        {
            long lo = back ? Math.Max(floorSeq, from) : Math.Max(floorSeq, next);
            if (!double.IsFinite(x)) x = lo;            // (never: a run needs a round trip; but never a cast of NaN)
            long k0 = back ? lo : (long)Math.Ceiling(x - Whole);
            if (k0 < lo)
            {
                k0 = lo;
                x = lo;
            }
            if (k0 > next) SkippedTicks += k0 - next;
            Runs++;
            running = true;
            syncing = false;
            pos = x + batch - 1;
            posAt = nowMs;
            next = k0;
            runStart = k0;
            newestSent = k0 - 1;
            // at the room's pace again: the queue the clock steered by was the run before's
            rate = 1;
            queueKnown = false;
        }
    }
}
