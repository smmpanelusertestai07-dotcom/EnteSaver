// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchOthers.cs, assembly WolfArena.Net.Protocol
// (engine-free). The other players as the phone draws them (design/MATCH_SERVER.txt SNAPSHOT's others and frags,
// INTEREST and LAG COMPENSATION on lane/matchsrv at 3fd816a, which says the same of them as c59ec9c, with interp_ticks
// and the rewind's cap as d921725d made them; Tools/ported_from/unet.txt): the room's snapshots kept in a buffer, a
// render clock that runs interp_ticks behind the newest snapshot, every other fighter and every frag in the air drawn
// between the two snapshots around that time, the last movement carried on a little when the line is late, and nothing
// at all for an enemy the room does not send.
//
// THE CONTRACT. Every snap_every ticks (2 up to 8 players, 3 above) a SNAPSHOT carries, at the end of its tick, every
// TEAMMATE and every ENEMY the phone may see (INTEREST: a clear line now or within the last 0.5 s), in full each time,
// and every frag in the air. "Others are sent a little in the past on purpose: draw them interp_ticks = 3 x snap_every
// behind the newest snapshot, between the two around that time (6 ticks, 100 ms, up to 8 players; 9 ticks, 150 ms,
// above)." A shot is traced where its shooter saw the others: the INPUT's view_tick + view_frac is the time the phone
// showed them at (RenderTick here), and the room believes it no further back than its own measure of the phone's delay
// (round trip + 3 x snap_every + its queue + 2 ticks, at most 20: room.js rewindOf, INTERP_SNAPS and LIMITS.REWIND). The
// phone decides nothing here: it shows what the room sent, a little in the past. (Its view is within that measure, by a
// tick or two; but past a round trip of about 200 ms in a squad, and of about 100 ms at 20 snapshots a second, whose
// interpolation is 9 ticks and whose queue is near 3, the measure passes the cap of 20 and the room traces the shot later
// than the phone drew the others: MatchOthersSimTests' numbers, as the room's own lag_allowance.test has them.)
//
// THE RENDER CLOCK. The design's "behind the newest snapshot", taken where it can be measured: when a snapshot of tick T
// arrives, the drawing should be at T - interp_ticks. The clock runs with the phone's own clock and is steered by the
// gap between where it is when a snapshot arrives and where that snapshot says it should be (the drift): one sample a
// frame, the frame's newest snapshot (a burst that TCP held up and lets through at once is one sample, its newest, which
// left the room last and is on time), each clamped to one snapshot interval and smoothed by 1/8 (as MatchClock smooths),
// and the clock runs up to 5 % faster or slower in proportion, all of it at one snapshot interval of drift (MaxTrim). On
// average the drawing is then interp_ticks behind the newest snapshot as it arrives, and a snapshot may come up to two
// intervals later than its fellows before the drawing reaches the one before it (the design's margin: "a snapshot may
// come up to two intervals late on a busy mobile line before the drawing runs out of snapshots"). A drift over
// interp_ticks + one interval on two frames in a row is no jitter (a room that stood still and skipped ticks, so that
// its clock now runs behind; a line that changed its route; the first snapshots after a long gap): the clock cuts to the
// newest snapshot's place at once instead (Cuts). Nothing new to steer by (the drawing past the newest snapshot by more
// than the limit): it runs at the phone's own rate. Its time is RenderTick, in the room's ticks with their fraction:
// what the INPUT's view_tick carries (MatchInputSample.ViewTick).
//
// THE LIMIT (a reading of ours: the design names no limit for drawing past the newest snapshot). When the line is late
// and the drawing passes the newest snapshot, a fighter's last movement (from its two newest snapshots) goes on for at
// most interp_ticks past it (as far past the newest snapshot as the drawing is meant to stay behind it: 100 ms at 30
// snapshots a second, 150 ms at 20), then it stops there until the room speaks again (Stopped). As the Godot game's own
// smoother of other phones did (net_smoother.gd, not ported: the referee replaced its phone-to-phone matches; it carried
// on 150 ms past a delay of 100 ms), the carried-on speed is capped at 15 m/s, faster than any fighter runs, so a
// pos16 step or a fall cannot fling it, and the height never goes below the lower of the last two (a fall is not drawn
// into the floor). The look is held. A frag carries on the same way, capped at 40 m/s (a throw is 17 m/s along the aim,
// 4 up and half the thrower's run; a fall of its 3 s fuse adds less than 30). The same carry-on draws a fighter between
// two snapshots that cannot be interpolated (below), so that what was drawn past a snapshot never jumps back to it when
// the next one comes and says why there is nothing to draw between them.
//
// NEVER GUESSED (INTEREST: nothing about a hidden enemy). A fighter is drawn only from snapshots that carry it: at a time
// between two snapshots it is drawn when the one at or before that time carries it (interpolated only if both do), and
// past the newest snapshot only if the newest carries it. An enemy the room stops sending is drawn as past the last
// snapshot that carried it (its movement carried on, within the limit) until the drawing reaches the first one that does
// not, then it is gone; one the room sends again appears at the time and place of the snapshot that carries it again,
// never slid there from where it was last seen. Nothing here reads a NOISE or a SHOT to place anyone (EVENTS, STEP 2c).
//
// A CUT, NOT A SLIDE. "Moved by the room (do not smooth)" (others' flags bit 13, a new round's spawn): until the drawing
// reaches the snapshot that moved it the fighter is drawn as past the snapshot before, then it is where it was moved to;
// nothing is carried on from across the move. The same for two snapshots further apart than interp_ticks: on one socket
// the room sends one every snap_every ticks, so a longer gap is a line that dropped (a reconnect) and nothing between is
// known.
//
// FIRED (others' flags bit 11, "fired since the last snapshot"): MatchShownFighter.Fired is true on the one frame whose
// drawing passed that snapshot, so a muzzle flash is drawn once, when the fighter is drawn where it fired. (room.js
// resets the flag after each snapshot tick of its cadence and not after a join's snapshot, at the tick then: a shot
// just before a join or a reconnect is said twice, a flash a tick or two after the first, once a join.)
//
// HOW IT IS USED (the session, STEP 3b), with the phone time MatchClock is given (the time a message arrived, else the
// frame's):
//   OnWelcome(w, now)       every WELCOME (the snapshot interval; a WELCOME whose tick is behind the newest snapshot is a
//                           restarted room's timeline: the buffer starts again)
//   OnSnapshot(snap, now)   every SNAPSHOT 0x82, in the order they came
//   Advance(now)            each frame, after the messages and before the input's sample: the drawing now
//   Count, this[i], TryGet(slot, out f), FragCount, Frag(i)    what to draw
//   RenderTick              MatchInputSample.ViewTick (NaN before the first snapshot: the packer sends the room's tick)
// Everything else in a snapshot (YOUR STATE, the events) is for the prediction (STEP 2a) and the match view (STEP 2c).
//
// Zero allocations per snapshot and per frame: the buffer, the lists and the indexes are made once.
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// How a drawn fighter's or frag's place was found this frame.
    public enum MatchShownHow : byte
    {
        None = 0,
        /// Between the two snapshots around the render time.
        Interpolated = 1,
        /// A snapshot's own place: before the buffer's oldest snapshot, or past a snapshot with no movement known to carry
        /// on (the snapshot before does not carry it, it was moved by the room, the two are a gap apart).
        Held = 2,
        /// Past a snapshot with nothing to interpolate toward (the line is late; or the next snapshot moves it, does not
        /// carry it, or is a gap away): its last movement carried on, within the limit.
        Extrapolated = 3,
        /// Like Extrapolated, but more than the limit past that snapshot: where the limit left it.
        Stopped = 4,
    }

    /// Another fighter as the phone draws it now: Godot's space, metres and radians (the design's GENERAL).
    public struct MatchShownFighter
    {
        public byte Slot;
        /// The feet.
        public double X, Y, Z;
        /// 0 .. 2 pi, about +Y (0 faces -Z).
        public double Yaw;
        public double Pitch;
        /// OtherFlags, the weapon in hand (weapon index) and the HP (whole points; the knock HP while knocked) of the
        /// snapshot at or before the render time (the newest past it).
        public ushort Flags;
        public byte Weapon;
        public byte Hp;
        public MatchShownHow How;
        /// The drawing passed a snapshot that says this fighter fired since the one before it: one muzzle flash, now.
        public bool Fired;

        public MatchStance Stance => (MatchStance)(Flags & OtherFlags.StanceMask);
        /// A teammate in sight (teammates are sent behind cover too); every enemy sent has it.
        public bool Seen => (Flags & OtherFlags.Seen) != 0;
        public bool Knocked => (Flags & OtherFlags.Knocked) != 0;
        public bool Dead => (Flags & OtherFlags.Dead) != 0;
    }

    /// A frag in the air as the phone draws it now (every frag is sent, seen or not).
    public struct MatchShownFrag
    {
        public byte Id;
        public double X, Y, Z;
        public MatchShownHow How;
    }

    /// The other fighters and the frags in the air of one match, drawn a little in the past (see the file's head).
    public sealed class MatchOthers
    {
        // ------------------------------------------------------------------------------------- numbers

        /// Snapshots kept: a second of them at 30 a second (the drawing needs the two around its time and the one before
        /// for a carry-on; a burst after a frozen line brings many at once).
        public const int Kept = 32;
        /// The render clock runs up to this much faster or slower than the phone's clock to stay interp_ticks behind the
        /// newest snapshot (all of it at a drift of one snapshot interval).
        public const double MaxTrim = 0.05;
        /// The drift is smoothed by 1/8 a frame that has a new snapshot.
        public const int Smoothing = 8;
        /// The carry-on past the newest snapshot moves a fighter at most this fast (m/s), a frag at most FragMaxSpeed.
        public const double MaxSpeed = 15;
        public const double FragMaxSpeed = 40;

        const int Ids = 256;                    // a slot or a frag id is one byte

        // ------------------------------------------------------------------------------------- a kept snapshot

        sealed class Frame
        {
            public uint Tick;
            public double At;                   // the phone's time it arrived
            public bool Passed;                 // the drawing reached it (its Fired bits are told)
            public int Count;
            public readonly MatchOther[] Others = new MatchOther[MatchProtocol.MaxItems];
            public readonly short[] Index = new short[Ids];         // slot -> its place in Others, -1 not carried
            public int FragCount;
            public readonly MatchFrag[] Frags = new MatchFrag[MatchProtocol.MaxItems];
            public readonly short[] FragIndex = new short[Ids];     // id -> its place in Frags, -1 none

            public Frame()
            {
                for (int i = 0; i < Ids; i++) Index[i] = FragIndex[i] = -1;
            }

            public void Clear()
            {
                for (int i = 0; i < Count; i++) Index[Others[i].Slot] = -1;
                for (int i = 0; i < FragCount; i++) FragIndex[Frags[i].Id] = -1;
                Count = FragCount = 0;
                Tick = 0;
                At = 0;
                Passed = false;
            }
        }

        readonly Frame[] frames = new Frame[Kept];
        int newest = -1;                        // the ring's newest frame
        int kept;                               // frames kept, newest back

        // WELCOME
        bool welcomed;
        int snapEvery = 2;
        double interp = MatchProtocol.InterpTicks(2);
        double perMs = MatchProtocol.TickHz / 1000.0;
        int you = -1;

        // the render clock
        bool started;
        double r;                               // the render time (the room's ticks) at the phone's time rAt
        double rAt;
        double rate = 1;
        double drift;                           // smoothed, ticks: + the drawing is behind where it should be
        bool pending;                           // a new snapshot came since the last frame ...
        double pendingDrift;                    // ... and its drift
        int beyond;                             // the side (+1, -1) of the last frame's drift if it passed CutTicks, else 0

        // what is drawn now
        readonly MatchShownFighter[] shown = new MatchShownFighter[MatchProtocol.MaxItems];
        readonly short[] shownIndex = new short[Ids];
        int shownCount;
        readonly MatchShownFrag[] shownFrags = new MatchShownFrag[MatchProtocol.MaxItems];
        int shownFragCount;
        readonly bool[] firedMark = new bool[Ids];
        readonly byte[] firedList = new byte[Ids];
        int firedCount;

        public MatchOthers()
        {
            for (int i = 0; i < Kept; i++) frames[i] = new Frame();
            for (int i = 0; i < Ids; i++) shownIndex[i] = -1;
            Reset();
        }

        // ------------------------------------------------------------------------------------- readouts

        /// A WELCOME came: the snapshot interval is the room's.
        public bool Welcomed => welcomed;
        /// WELCOME's snap_every, and interp_ticks = 3 x snap_every (MatchProtocol.InterpTicks): how far behind the newest
        /// snapshot the others are drawn, how far past it their movement is carried on at most, and the gap between two
        /// snapshots past which nothing is drawn between them.
        public int SnapEvery => snapEvery;
        public double InterpTicks => interp;
        public double LimitTicks => interp;
        public double GapTicks => interp;
        /// A drift past this (interp_ticks and one interval) on two frames in a row makes the clock cut.
        public double CutTicks => interp + snapEvery;

        /// The time the others are drawn at, in the room's ticks with their fraction (the INPUT's view_tick and view_frac:
        /// MatchInputSample.ViewTick), as the last Advance left it; NaN before the first snapshot.
        public double RenderTick => started ? r : double.NaN;
        /// The render clock's speed against the phone's clock: 0.95 .. 1.05.
        public double Rate => rate;
        /// The smoothed drift in ticks (+: the drawing is behind where the design puts it); 0 after a cut.
        public double Drift => drift;
        /// Snapshots kept, and the newest one's tick (0 with none).
        public int KeptCount => kept;
        public uint NewestTick => kept > 0 ? frames[newest].Tick : 0u;
        /// How far the drawing is behind the newest snapshot, in ticks (negative past it); NaN before the first.
        public double Lag => started ? frames[newest].Tick - r : double.NaN;

        /// The fighters drawn now (in the order the snapshot at or before the render time has them: the room's slot
        /// order), and the frags.
        public int Count => shownCount;
        public ref readonly MatchShownFighter this[int i]
        {
            get
            {
                if ((uint)i >= (uint)shownCount) throw new ArgumentOutOfRangeException(nameof(i));
                return ref shown[i];
            }
        }

        /// The fighter in `slot` if it is drawn now.
        public bool TryGet(int slot, out MatchShownFighter f)
        {
            int i = (uint)slot < Ids ? shownIndex[slot] : -1;
            f = i >= 0 ? shown[i] : default;
            return i >= 0;
        }

        public int FragCount => shownFragCount;
        public ref readonly MatchShownFrag Frag(int i)
        {
            if ((uint)i >= (uint)shownFragCount) throw new ArgumentOutOfRangeException(nameof(i));
            return ref shownFrags[i];
        }

        // Counts, for the tests and the report.
        public int Snapshots { get; private set; }
        /// Snapshots no newer than the newest kept (a reconnect's first may repeat the old socket's tick): dropped.
        public int Stale { get; private set; }
        /// Snapshots before any WELCOME: dropped (the interval is not known).
        public int Refused { get; private set; }
        /// Others the room listed twice in one snapshot, or in your own slot: dropped (the room never does).
        public int Dropped { get; private set; }
        public int Cuts { get; private set; }
        /// A WELCOME whose tick is behind the newest snapshot (a restarted room): the buffer started again.
        public int Restarts { get; private set; }
        public long Frames { get; private set; }
        /// Frames whose drawing was past the newest snapshot, and past it by more than the limit.
        public long FramesPastNewest { get; private set; }
        public long FramesPastLimit { get; private set; }
        /// Fighters drawn, a frame each, by how (MatchShownHow).
        public long ShownInterpolated { get; private set; }
        public long ShownHeld { get; private set; }
        public long ShownExtrapolated { get; private set; }
        public long ShownStopped { get; private set; }

        // ------------------------------------------------------------------------------------- a match

        /// A new match: nothing kept, nothing drawn, every count 0.
        public void Reset()
        {
            Forget();
            welcomed = false;
            snapEvery = 2;
            interp = MatchProtocol.InterpTicks(2);
            perMs = MatchProtocol.TickHz / 1000.0;
            you = -1;
            Snapshots = Stale = Refused = Dropped = Cuts = Restarts = 0;
            Frames = FramesPastNewest = FramesPastLimit = 0;
            ShownInterpolated = ShownHeld = ShownExtrapolated = ShownStopped = 0;
        }

        // The buffer and the render clock start again.
        void Forget()
        {
            for (int i = 0; i < Kept; i++) frames[i].Clear();
            newest = -1;
            kept = 0;
            started = false;
            r = rAt = 0;
            rate = 1;
            drift = 0;
            pending = false;
            pendingDrift = 0;
            beyond = 0;
            ClearShown();
        }

        /// Every WELCOME (the first, and a reconnect's): the snapshot interval and your slot. A WELCOME whose tick is
        /// behind the newest snapshot kept comes from a room that restarted from its save (PERSISTENCE: its tick goes on
        /// from the save's): what was kept is another timeline, and the buffer starts again. False for a WELCOME no
        /// drawing can run on (no tick rate, no snapshot interval).
        public bool OnWelcome(in MatchWelcome w, double nowMs)
        {
            if (w.TickHz == 0 || w.SnapEvery == 0) return false;
            if (kept > 0 && w.Tick < frames[newest].Tick)
            {
                Restarts++;
                Forget();
            }
            if (welcomed && w.SnapEvery != snapEvery && kept > 0) Forget();
            welcomed = true;
            snapEvery = w.SnapEvery;
            interp = MatchProtocol.InterpTicks(snapEvery);
            perMs = w.TickHz / 1000.0;
            you = w.You;
            return true;
        }

        /// A SNAPSHOT 0x82, as it arrived at nowMs: its others and frags are kept (a copy: the message is reused), and the
        /// render clock hears where it should be. False for one that is not kept (before a WELCOME, or no newer than the
        /// newest kept).
        public bool OnSnapshot(MatchSnapshot s, double nowMs)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            if (!welcomed)
            {
                Refused++;
                return false;
            }
            if (kept > 0 && s.Tick <= frames[newest].Tick)
            {
                Stale++;
                return false;
            }
            newest = (newest + 1) % Kept;
            if (kept < Kept) kept++;
            Frame f = frames[newest];
            f.Clear();
            f.Tick = s.Tick;
            f.At = nowMs;
            int count = Math.Min(s.OtherCount, MatchProtocol.MaxItems);
            for (int i = 0; i < count; i++)
            {
                ref readonly MatchOther o = ref s.Others[i];
                if (o.Slot == you || f.Index[o.Slot] >= 0)
                {
                    Dropped++;
                    continue;
                }
                f.Index[o.Slot] = (short)f.Count;
                f.Others[f.Count++] = o;
            }
            int frags = Math.Min(s.FragCount, MatchProtocol.MaxItems);
            for (int i = 0; i < frags; i++)
            {
                ref readonly MatchFrag g = ref s.Frags[i];
                if (f.FragIndex[g.Id] >= 0) continue;
                f.FragIndex[g.Id] = (short)f.FragCount;
                f.Frags[f.FragCount++] = g;
            }
            Snapshots++;
            double target = s.Tick - interp;
            if (!started)
            {
                started = true;
                r = target;
                rAt = nowMs;
                rate = 1;
                drift = 0;
                pending = false;
                beyond = 0;
            }
            else
            {
                pending = true;
                pendingDrift = target - RenderAt(nowMs);
            }
            return true;
        }

        // The render time at the phone's time t (never back: an earlier t is the time it already has).
        double RenderAt(double t) => t > rAt ? r + (t - rAt) * perMs * rate : r;

        // ------------------------------------------------------------------------------------- a frame

        /// The frame at nowMs: the render clock moves on (and hears the frame's newest snapshot), and every fighter and
        /// frag is placed for the render time. Nothing is drawn before the first snapshot.
        public void Advance(double nowMs)
        {
            ClearShown();
            if (!started) return;
            if (nowMs > rAt)
            {
                r += (nowMs - rAt) * perMs * rate;
                rAt = nowMs;
            }
            Frame top = frames[newest];
            if (pending)
            {
                pending = false;
                Steer(top, nowMs);
            }
            double past = r - top.Tick;
            if (past > LimitTicks) rate = 1;    // nothing new to steer by
            Frames++;
            if (past > 0) FramesPastNewest++;
            if (past > LimitTicks) FramesPastLimit++;
            Place();
        }

        void Steer(Frame top, double nowMs)
        {
            double d = pendingDrift;
            double cut = CutTicks;
            int side = d > cut ? 1 : d < -cut ? -1 : 0;
            if (side != 0 && side == beyond)
            {
                // two frames in a row this far off: no jitter, a timeline that moved: the drawing goes where the newest
                // snapshot puts it now
                r = top.Tick - interp + (nowMs > top.At ? (nowMs - top.At) * perMs : 0);
                rAt = nowMs;
                rate = 1;
                drift = 0;
                beyond = 0;
                Cuts++;
                return;
            }
            beyond = side;
            double c = d > snapEvery ? snapEvery : d < -snapEvery ? -snapEvery : d;
            drift += (c - drift) / Smoothing;
            double k = drift / snapEvery;
            rate = 1 + MaxTrim * (k > 1 ? 1 : k < -1 ? -1 : k);
        }

        void ClearShown()
        {
            for (int i = 0; i < shownCount; i++) shownIndex[shown[i].Slot] = -1;
            shownCount = 0;
            shownFragCount = 0;
        }

        Frame Back(int back) => frames[(newest - back + Kept) % Kept];

        // Every fighter and frag for the render time r.
        void Place()
        {
            MarkFired();
            // a: the newest snapshot at or before r; b: the one after it (none past the newest)
            int back = 0;
            while (back < kept && Back(back).Tick > r) back++;
            if (back == kept)
            {
                // before the oldest kept (the first snapshot, until the drawing reaches it): its own places
                Frame oldest = Back(kept - 1);
                for (int i = 0; i < oldest.Count; i++) Show(in oldest.Others[i], MatchShownHow.Held);
                for (int i = 0; i < oldest.FragCount; i++) ShowFrag(in oldest.Frags[i], MatchShownHow.Held);
            }
            else if (back > 0) Between(Back(back), Back(back - 1), back + 1 < kept ? Back(back + 1) : null);
            else PastNewest(Back(0), kept > 1 ? Back(1) : null);
            ClearFired();
        }

        void Between(Frame a, Frame b, Frame p)
        {
            double span = (double)b.Tick - a.Tick;
            double k = (r - a.Tick) / span;
            bool near = span <= GapTicks;
            for (int i = 0; i < a.Count; i++)
            {
                ref readonly MatchOther o = ref a.Others[i];
                int j = near ? b.Index[o.Slot] : -1;
                if (j >= 0 && (b.Others[j].Flags & OtherFlags.MovedByRoom) == 0)
                {
                    ref readonly MatchOther n = ref b.Others[j];
                    ref MatchShownFighter f = ref Show(in o, MatchShownHow.Interpolated);
                    f.X = Lerp(MatchQuant.PosOf16(o.X), MatchQuant.PosOf16(n.X), k);
                    f.Y = Lerp(MatchQuant.PosOf16(o.Y), MatchQuant.PosOf16(n.Y), k);
                    f.Z = Lerp(MatchQuant.PosOf16(o.Z), MatchQuant.PosOf16(n.Z), k);
                    f.Yaw = YawBetween(o.Yaw, n.Yaw, k);
                    f.Pitch = Lerp(MatchQuant.PitchOf8(o.Pitch), MatchQuant.PitchOf8(n.Pitch), k);
                }
                else Past(a, p, in o);          // a cut at b, or not in b: drawn as past a until b
            }
            for (int i = 0; i < a.FragCount; i++)
            {
                ref readonly MatchFrag g = ref a.Frags[i];
                int j = near ? b.FragIndex[g.Id] : -1;
                if (j >= 0)
                {
                    ref readonly MatchFrag n = ref b.Frags[j];
                    ref MatchShownFrag s = ref ShowFrag(in g, MatchShownHow.Interpolated);
                    s.X = Lerp(MatchQuant.PosOf16(g.X), MatchQuant.PosOf16(n.X), k);
                    s.Y = Lerp(MatchQuant.PosOf16(g.Y), MatchQuant.PosOf16(n.Y), k);
                    s.Z = Lerp(MatchQuant.PosOf16(g.Z), MatchQuant.PosOf16(n.Z), k);
                }
                else PastFrag(a, p, in g);
            }
        }

        void PastNewest(Frame a, Frame p)
        {
            for (int i = 0; i < a.Count; i++) Past(a, p, in a.Others[i]);
            for (int i = 0; i < a.FragCount; i++) PastFrag(a, p, in a.Frags[i]);
        }

        // Fighter o of snapshot a drawn past a (the render time is after a, and nothing after a carries it on): its
        // movement from p (the snapshot before a) to a carried on for at most the limit, then stopped; held where a put
        // it when that movement is not known (p does not carry it, a moved it, p and a are a gap apart).
        void Past(Frame a, Frame p, in MatchOther o)
        {
            double past = r - a.Tick;
            bool stopped = past > LimitTicks;
            double span = p != null ? (double)a.Tick - p.Tick : 0;
            int j = p != null && span <= GapTicks && (o.Flags & OtherFlags.MovedByRoom) == 0 ? p.Index[o.Slot] : -1;
            if (j < 0 || past <= 0)
            {
                Show(in o, stopped ? MatchShownHow.Stopped : MatchShownHow.Held);
                return;
            }
            ref readonly MatchOther q = ref p.Others[j];
            ref MatchShownFighter f = ref Show(in o, stopped ? MatchShownHow.Stopped : MatchShownHow.Extrapolated);
            CarryOn(q.X, q.Y, q.Z, o.X, o.Y, o.Z, span, stopped ? LimitTicks : past, MaxSpeed, out f.X, out f.Y, out f.Z);
        }

        void PastFrag(Frame a, Frame p, in MatchFrag g)
        {
            double past = r - a.Tick;
            bool stopped = past > LimitTicks;
            double span = p != null ? (double)a.Tick - p.Tick : 0;
            int j = p != null && span <= GapTicks ? p.FragIndex[g.Id] : -1;
            if (j < 0 || past <= 0)
            {
                ShowFrag(in g, stopped ? MatchShownHow.Stopped : MatchShownHow.Held);
                return;
            }
            ref readonly MatchFrag q = ref p.Frags[j];
            ref MatchShownFrag s = ref ShowFrag(in g, stopped ? MatchShownHow.Stopped : MatchShownHow.Extrapolated);
            CarryOn(q.X, q.Y, q.Z, g.X, g.Y, g.Z, span, stopped ? LimitTicks : past, FragMaxSpeed, out s.X, out s.Y, out s.Z);
        }

        // The movement from (px, py, pz) to (ax, ay, az) over span ticks, carried on e ticks past a: at most maxSpeed m/s,
        // and never below the lower of the two heights.
        void CarryOn(short px, short py, short pz, short ax, short ay, short az, double span, double e, double maxSpeed,
            out double x, out double y, out double z)
        {
            double x0 = MatchQuant.PosOf16(ax), y0 = MatchQuant.PosOf16(ay), z0 = MatchQuant.PosOf16(az);
            double vx = (x0 - MatchQuant.PosOf16(px)) / span;
            double vy = (y0 - MatchQuant.PosOf16(py)) / span;
            double vz = (z0 - MatchQuant.PosOf16(pz)) / span;
            double most = maxSpeed / (perMs * 1000);        // metres a tick
            double len = Math.Sqrt(vx * vx + vy * vy + vz * vz);
            if (len > most)
            {
                double s = most / len;
                vx *= s;
                vy *= s;
                vz *= s;
            }
            x = x0 + vx * e;
            y = y0 + vy * e;
            z = z0 + vz * e;
            double floor = Math.Min(y0, MatchQuant.PosOf16(py));
            if (y < floor) y = floor;
        }

        ref MatchShownFighter Show(in MatchOther o, MatchShownHow how)
        {
            int i = shownCount++;
            shownIndex[o.Slot] = (short)i;
            ref MatchShownFighter f = ref shown[i];
            f.Slot = o.Slot;
            f.X = MatchQuant.PosOf16(o.X);
            f.Y = MatchQuant.PosOf16(o.Y);
            f.Z = MatchQuant.PosOf16(o.Z);
            f.Yaw = MatchQuant.YawOf16(o.Yaw);
            f.Pitch = MatchQuant.PitchOf8(o.Pitch);
            f.Flags = o.Flags;
            f.Weapon = o.Weapon;
            f.Hp = o.Hp;
            f.How = how;
            f.Fired = firedMark[o.Slot];
            switch (how)
            {
                case MatchShownHow.Interpolated: ShownInterpolated++; break;
                case MatchShownHow.Held: ShownHeld++; break;
                case MatchShownHow.Extrapolated: ShownExtrapolated++; break;
                case MatchShownHow.Stopped: ShownStopped++; break;
            }
            return ref f;
        }

        ref MatchShownFrag ShowFrag(in MatchFrag g, MatchShownHow how)
        {
            ref MatchShownFrag s = ref shownFrags[shownFragCount++];
            s.Id = g.Id;
            s.X = MatchQuant.PosOf16(g.X);
            s.Y = MatchQuant.PosOf16(g.Y);
            s.Z = MatchQuant.PosOf16(g.Z);
            s.How = how;
            return ref s;
        }

        // Every snapshot the drawing reached since the last frame tells its fighters that fired (once).
        void MarkFired()
        {
            for (int back = 0; back < kept; back++)
            {
                Frame f = Back(back);
                if (f.Tick > r) continue;
                if (f.Passed) break;           // (older ones were passed before it)
                f.Passed = true;
                for (int i = 0; i < f.Count; i++)
                {
                    byte slot = f.Others[i].Slot;
                    if ((f.Others[i].Flags & OtherFlags.Fired) == 0 || firedMark[slot]) continue;
                    firedMark[slot] = true;
                    firedList[firedCount++] = slot;
                }
            }
        }

        void ClearFired()
        {
            for (int i = 0; i < firedCount; i++) firedMark[firedList[i]] = false;
            firedCount = 0;
        }

        static double Lerp(double a, double b, double k) => a + (b - a) * k;

        // yaw16 a to b the short way round, k of the way: radians in [0, 2 pi).
        static double YawBetween(ushort a, ushort b, double k)
        {
            int d = (short)(ushort)(b - a);                 // -32768 .. 32767: the shorter turn
            double v = a + d * k;
            if (v < 0) v += 65536;
            else if (v >= 65536) v -= 65536;
            double rad = v * (Math.PI * 2) / 65536;
            return rad < Math.PI * 2 ? rad : 0;
        }
    }
}
