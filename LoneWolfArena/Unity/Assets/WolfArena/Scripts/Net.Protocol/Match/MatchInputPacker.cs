// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchInputPacker.cs, assembly WolfArena.Net.Protocol
// (engine-free). INPUT 0x02 from the phone's input ticks (design/MATCH_SERVER.txt CLIENT -> ROOM and TIMING,
// lane/matchsrv at c59ec9c; Tools/ported_from/unet.txt): one sample per input tick the clock gives (MatchClock), each
// made a wire tick the room takes as it is (MatchInputLimits.ToTick), input_batch ticks a message (WELCOME: 2 up to 8
// players, 4 above), every tick sent once, every press on exactly one tick.
//
// HOW IT IS USED (the session, STEP 3b), each frame, after the room's messages went to the clock:
//   Press(buttons)        when the player presses JUMP, RELOAD, HEAL, THROW or WALL, or taps FIRE (the UI's events,
//                         any time between frames)
//   n = Begin(now)        the clock's Advance (the same phone time): n input ticks are due now (0 on most frames above
//                         60 FPS); NextSeq is the seq of the first
//   n x Add(sample)       each tick's sample, oldest first: gives the tick as it goes on the wire, for the prediction
//                         (MatchInputLimits.Read: the tick as the room's step reads it)
// An INPUT goes to the sink the moment its last tick is added; the clock then hears of it (NoteSent).
//
// PRESSES, EACH ON EXACTLY ONE TICK. The room steps a press on the tick that carries it (or later, from a tick that came
// late, when it is at most 30 ticks late); on a tick whose input never came it repeats the held buttons, never a press
// (TIMING). So a press waits for the next tick sampled and goes on that one only, at any frame rate: at 120 FPS most
// frames have no tick (it waits), at 30 FPS a frame has two (the first takes it). Two presses of one button before a
// tick go on two ticks in a row, as Godot calls the HUD's function twice (a second HEAL stops the med kit the first
// started); at most 4 of one button wait at once. A FIRE tap is FIRE on one tick (the design: "a tap is FIRE on one
// tick"; player.gd: "a quick tap still fires"): the next tick carries FIRE even when the finger is up again by then;
// taps before one tick are one FIRE. While no input clock runs (no socket yet, a socket before its first PONG, a lost
// one) a press has no tick to go on and is dropped: nothing is held back for a reconnect seconds later.
//
// RUNS (MatchClock.NewRun: the ticks given do not follow the last ones). Of what waits of the run before, the ticks
// before the new run's first seq go now in a shorter INPUT (after a stall or the late jump they are late, but the room
// keeps the presses of a tick at most 30 ticks late), and the ticks at or after it are dropped (the early rebase: those
// seqs are given again), their presses waiting for the next tick so that they still go once. A tick the room drops as
// EARLY loses its presses there (it drops an early tick whole): the clock keeps the room's queue near 2, far from the 12
// that drops. A new socket (a reconnect's WELCOME): what waited for the old one is dropped with its presses (its seqs
// are stepped already or given again, and the reconnect took longer than a press should wait).
//
// Zero allocations per tick: the INPUT is written into one buffer and handed to the sink as a span.
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// Where the packer's INPUTs go: the match socket, one binary frame each.
    public interface IMatchInputSink
    {
        /// An INPUT 0x02, ready to go as it is. The bytes are the packer's buffer, reused for the next INPUT: copy them
        /// to keep them.
        void SendInput(ReadOnlySpan<byte> input);
    }

    /// The phone's INPUT packer for one match (Reset for the next): see the file's head.
    public sealed class MatchInputPacker
    {
        /// Presses of one button that may wait for a tick at once; more are dropped (counted).
        public const int MostWaiting = 4;
        /// The buttons a sample carries (MatchInputSample.Held): the held ones, and ASSIST on its tick.
        public const ushort SampleButtons = MatchButtons.Held | MatchButtons.Assist;
        /// The buttons Press takes: the presses, and FIRE as a tap.
        public const ushort PressButtons = MatchButtons.Presses | MatchButtons.Fire;

        // the presses, one count each (waiting for a tick)
        static readonly ushort[] Kinds = { MatchButtons.Jump, MatchButtons.Reload, MatchButtons.Heal, MatchButtons.Throw, MatchButtons.Wall };

        readonly MatchClock clock;
        readonly IMatchInputSink sink;
        readonly byte[] frame = new byte[MatchProtocol.InputBytes(MatchProtocol.MaxInputTicks)];

        // the ticks waiting for their INPUT: seqs waitSeq .. waitSeq + waiting - 1
        readonly MatchInputTick[] wait = new MatchInputTick[MatchProtocol.MaxInputTicks];
        readonly ushort[] waitTook = new ushort[MatchProtocol.MaxInputTicks];      // the presses (and a FIRE tap) each took
        int waiting;
        uint waitSeq;
        double waitView;
        int batch;
        int welcomes;

        // the ticks due (Begin), and where the run is
        int due;
        bool inRun;
        uint nextSeq;
        double frameMs;

        // the presses waiting for a tick
        readonly int[] pressed = new int[5];
        bool tap;

        public MatchInputPacker(MatchClock clock, IMatchInputSink sink)
        {
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.sink = sink ?? throw new ArgumentNullException(nameof(sink));
            Reset();
        }

        // ------------------------------------------------------------------------------------- readouts

        /// The seq the next Add packs.
        public uint NextSeq => nextSeq;
        /// The seq the last Add packed.
        public uint LastSeq { get; private set; }
        /// Ticks Begin gave that are still to be added.
        public int TicksDue => due;
        /// Ticks packed and waiting for the rest of their INPUT, and the seq of the first.
        public int Waiting => waiting;
        public uint WaitingSeq => waitSeq;
        /// Ticks an INPUT has (the clock's, from the WELCOME: 2 or 4 in v1).
        public int InputBatch => batch;

        /// Presses waiting for a tick: of one button (one of MatchButtons.Presses), and whether a FIRE tap waits.
        public int PressesWaiting(ushort button)
        {
            for (int k = 0; k < Kinds.Length; k++)
                if (Kinds[k] == button) return pressed[k];
            return 0;
        }

        public bool TapWaiting => tap;

        // Counts, for the tests and the report.
        public long TicksPacked { get; private set; }
        public long TicksSent { get; private set; }
        /// Ticks packed but never sent: dropped at a new run that gives their seqs again, or at a new socket.
        public long TicksDropped { get; private set; }
        /// Ticks Begin gave that were never added (the caller's slip: those seqs are never sent).
        public long TicksMissed { get; private set; }
        public int InputsSent { get; private set; }
        /// INPUTs of fewer ticks than input_batch: what waited when a new run started past it.
        public int ShortInputs { get; private set; }
        public int Runs { get; private set; }
        /// Presses (and FIRE taps) asked for; put on ticks that went out; taken back from a dropped tick to wait again;
        /// dropped because no input clock ran (or with a socket's waiting ticks); dropped because 4 of that button were
        /// waiting already; FIRE taps that found one waiting (one FIRE for both). Every press made is sent, waiting
        /// (PressesWaiting, TapWaiting, or on a tick waiting for its INPUT), dropped, an overflow or a merged tap.
        public long PressesMade { get; private set; }
        public long PressesSent { get; private set; }
        public long PressesCarried { get; private set; }
        public long PressesDropped { get; private set; }
        public long PressesOverflow { get; private set; }
        public long TapsMerged { get; private set; }

        /// Presses taken by ticks that wait for the rest of their INPUT.
        public int PressesOnWaitingTicks
        {
            get
            {
                int c = 0;
                for (int i = 0; i < waiting; i++) c += Count(waitTook[i]);
                return c;
            }
        }
        /// Buttons asked for in the wrong place (a press in a sample's Held, a held button or a reserved bit in Press):
        /// not sent.
        public long ForeignButtons { get; private set; }
        /// Ticks MatchInputLimits.ToTick had to change (a stick longer than 1, a pitch past its limits ...).
        public long TicksCleaned { get; private set; }
        /// INPUTs whose first tick had no view time (nobody shown yet): the room's tick now was sent.
        public long ViewsUnknown { get; private set; }

        // ------------------------------------------------------------------------------------- a match

        /// A new match: nothing waits, nothing is due, every count is 0.
        public void Reset()
        {
            waiting = 0;
            waitSeq = 0;
            waitView = 0;
            batch = clock.InputBatch;
            welcomes = clock.Welcomes;
            due = 0;
            inRun = false;
            nextSeq = 0;
            frameMs = 0;
            Array.Clear(pressed, 0, pressed.Length);
            tap = false;
            LastSeq = 0;
            TicksPacked = TicksSent = TicksDropped = TicksMissed = 0;
            InputsSent = ShortInputs = Runs = 0;
            PressesMade = PressesSent = PressesCarried = PressesDropped = PressesOverflow = TapsMerged = 0;
            ForeignButtons = TicksCleaned = ViewsUnknown = 0;
        }

        // ------------------------------------------------------------------------------------- presses

        /// The player pressed these (any of JUMP, RELOAD, HEAL, THROW, WALL, and FIRE as a tap): each goes on the next
        /// input tick sampled, that one only. Other bits are not sent (counted in ForeignButtons).
        public void Press(ushort buttons)
        {
            if ((buttons & ~PressButtons) != 0) ForeignButtons++;
            for (int k = 0; k < Kinds.Length; k++)
                if ((buttons & Kinds[k]) != 0)
                {
                    PressesMade++;
                    Wait(k);
                }
            if ((buttons & MatchButtons.Fire) != 0)
            {
                PressesMade++;
                if (tap) TapsMerged++;     // taps before one tick are one FIRE
                tap = true;
            }
        }

        void Wait(int k)
        {
            if (pressed[k] >= MostWaiting) PressesOverflow++;
            else pressed[k]++;
        }

        /// One of each press waiting, and a FIRE tap: this tick's.
        ushort Take()
        {
            ushort b = 0;
            for (int k = 0; k < Kinds.Length; k++)
                if (pressed[k] > 0)
                {
                    pressed[k]--;
                    b |= Kinds[k];
                }
            if (tap)
            {
                tap = false;
                b |= MatchButtons.Fire;
            }
            return b;
        }

        /// A dropped tick's presses wait again (they never went).
        void Carry(ushort took)
        {
            for (int k = 0; k < Kinds.Length; k++)
                if ((took & Kinds[k]) != 0)
                {
                    PressesCarried++;
                    Wait(k);
                }
            if ((took & MatchButtons.Fire) != 0)
            {
                PressesCarried++;
                if (tap) TapsMerged++;
                tap = true;
            }
        }

        void DropPresses()
        {
            for (int k = 0; k < Kinds.Length; k++)
            {
                PressesDropped += pressed[k];
                pressed[k] = 0;
            }
            if (tap)
            {
                PressesDropped++;
                tap = false;
            }
        }

        // ------------------------------------------------------------------------------------- the frame

        /// The frame's input ticks (MatchClock.Advance at nowMs, the phone time the clock is given everywhere): n are
        /// due now, seqs NextSeq .. NextSeq + n - 1. Add each tick's sample, oldest first.
        public int Begin(double nowMs)
        {
            frameMs = nowMs;
            int n = clock.Advance(nowMs);
            if (!clock.Running)
            {
                // no input clock: no tick to put a press on
                NewSocket();
                DropPresses();
                return 0;
            }
            if (n > 0) Due(clock.FirstSeq, n, clock.NewRun);
            return n;
        }

        /// What Begin does with the clock's answer, for a caller that runs MatchClock.Advance itself: count ticks are due
        /// from firstSeq on; newRun, they do not follow the last tick given (MatchClock.NewRun). The clock must have its
        /// WELCOME (input_batch).
        public void Due(uint firstSeq, int count, bool newRun)
        {
            if (count <= 0) return;
            if (!clock.Welcomed) throw new InvalidOperationException("MatchInputPacker.Due: no WELCOME yet, so not the room's input_batch");
            NewSocket();
            if (due > 0)
            {
                // the ticks given before that were not added: those seqs are never sent (the room steps them held)
                TicksMissed += due;
                due = 0;
            }
            batch = clock.InputBatch;
            if (newRun || !inRun || firstSeq != nextSeq) StartRun(firstSeq);
            inRun = true;
            due = count;
        }

        /// A new socket since the ticks waiting were packed: they are not sent (their seqs are stepped already or come
        /// again), nor are their presses (the reconnect took longer than a press should wait).
        void NewSocket()
        {
            if (clock.Welcomes == welcomes) return;
            welcomes = clock.Welcomes;
            for (int i = 0; i < waiting; i++) PressesDropped += Count(waitTook[i]);
            TicksDropped += waiting;
            waiting = 0;
            inRun = false;
            due = 0;
        }

        /// A new run from seq first: of what waits, the ticks before first go now, the ones at or after it are dropped
        /// (given again) and their presses wait for the next tick.
        void StartRun(uint first)
        {
            Runs++;
            if (waiting > 0)
            {
                long before = (long)first - waitSeq;
                int keep = before <= 0 ? 0 : before >= waiting ? waiting : (int)before;
                // newest first, so that the presses of the oldest dropped tick are the first to go again (they are
                // counts: the order only says which tick carries which, never whether)
                for (int i = waiting - 1; i >= keep; i--) Carry(waitTook[i]);
                TicksDropped += waiting - keep;
                waiting = keep;
                if (waiting > 0) Send();
            }
            nextSeq = first;
        }

        /// The sample of input tick NextSeq (one per tick Begin gave, oldest first): packed, with one of each press
        /// waiting. Gives the tick as it goes on the wire. The INPUT goes to the sink when this was its last tick.
        public MatchInputTick Add(in MatchInputSample s)
        {
            if (due <= 0) throw new InvalidOperationException("MatchInputPacker.Add: no input tick is due (one Add for each tick Begin gives)");
            due--;
            ushort took = Take();
            ushort held = s.Held;
            if ((held & ~SampleButtons) != 0)
            {
                ForeignButtons++;
                held &= SampleButtons;
            }
            if (MatchInputLimits.ToTick(in s, (ushort)(held | took), out MatchInputTick t) != 0) TicksCleaned++;
            if (waiting == 0)
            {
                waitSeq = nextSeq;
                waitView = s.ViewTick;
                if (double.IsNaN(waitView))
                {
                    // nobody shown yet: the room's tick now (a later view only makes a reaction measure longer)
                    ViewsUnknown++;
                    waitView = clock.TickNow(frameMs);
                }
            }
            wait[waiting] = t;
            waitTook[waiting] = took;
            waiting++;
            LastSeq = nextSeq;
            nextSeq = unchecked(nextSeq + 1);
            TicksPacked++;
            if (waiting >= batch) Send();
            return t;
        }

        void Send()
        {
            MatchInputLimits.View(waitView, out uint viewTick, out byte viewFrac);
            int n = MatchCodec.WriteInput(frame, waitSeq, viewTick, viewFrac, new ReadOnlySpan<MatchInputTick>(wait, 0, waiting));
            uint newest = unchecked(waitSeq + (uint)(waiting - 1));
            for (int i = 0; i < waiting; i++) PressesSent += Count(waitTook[i]);
            InputsSent++;
            TicksSent += waiting;
            if (waiting < batch) ShortInputs++;
            waiting = 0;
            sink.SendInput(new ReadOnlySpan<byte>(frame, 0, n));
            clock.NoteSent(newest);
        }

        static int Count(ushort bits)
        {
            int c = 0;
            for (; bits != 0; bits &= (ushort)(bits - 1)) c++;
            return c;
        }
    }
}
