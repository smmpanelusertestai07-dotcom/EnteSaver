// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchOwnFighter.cs, assembly WolfArena.Net.Protocol (engine-free).
// The phone's own fighter as its screen shows it (design/MATCH_SERVER.txt PREDICTION AND RECONCILIATION, lane/matchsrv at
// 82a7b5c, whose words for it are c59ec9c's; Tools/ported_from/unet.txt): where the room's YOUR STATE says it is, and a
// difference between what the screen showed and that smoothed out over 100 ms, or cut when it is over 2 m or the room
// moved the fighter itself (YOUR STATE +71 bit 0, a new round's spawn).
//
// THE TRUTH. What the screen goes toward is the newest YOUR STATE as it is (OnSnapshot): the room's own numbers. STEP 2a
// puts the prediction in front of it: the truth then is that YOUR STATE stepped again through every input tick sent after
// its ack_seq with FighterMotion (the room's own step), and moves on every input tick the phone samples. Until then the
// fighter shown is where the room had it when the snapshot left, half a round trip and the room's queue in the past, and
// each snapshot's step forward is a small difference this smooths over 100 ms: the fighter moves on smoothly, a little
// behind the player's stick.
//
// THE SMOOTHING (the design: "a small difference is smoothed out on screen over 100 ms; a large one (over 2 m, or 'moved
// by the room') is a cut"). A new truth keeps the screen where it was: the difference (what was shown less the new
// truth) is kept as an offset that shrinks evenly to nothing over SmoothMs, so the drawing never jumps and settles on the
// truth 100 ms after the last correction. A correction in the middle of one starts its 100 ms from what the screen shows
// then. A YOUR STATE that leaves the truth where it was (to the bit: a fighter standing still, whose every snapshot says
// the same) is no correction: the smoothing under way runs on to its end (were each snapshot a new 100 ms, the drawing
// would only creep up on a fighter that stopped, a third less behind on each snapshot, and never get there). The first
// YOUR STATE of a socket, one over CutMetres away and one the room moved are cuts: the screen goes to the truth at once.
//
// Zero allocations: numbers only.
using System;

namespace WolfArena.Net.Protocol.Match
{
    /// The phone's own fighter on its screen (see the file's head).
    public sealed class MatchOwnFighter
    {
        /// A small difference is smoothed out on screen over this (the design's 100 ms).
        public const double SmoothMs = 100;
        /// A difference over this is a cut, not a slide (the design's 2 m).
        public const double CutMetres = 2;

        MatchSelf me;
        bool has;
        double tx, ty, tz;          // the truth
        double ox, oy, oz;          // the offset smoothed out (shown less truth, when the correction came)
        double offsetAt;            // when it came (the phone's ms)
        bool offsetOn;

        public MatchOwnFighter() => Reset();

        /// The room's newest YOUR STATE (Has: one came on this socket).
        public bool Has => has;
        public ref readonly MatchSelf Me => ref me;

        /// Where the fighter is shown now (Advance), its feet in Godot's space, metres.
        public double X { get; private set; }
        public double Y { get; private set; }
        public double Z { get; private set; }

        /// The truth the screen goes toward (see the file's head).
        public double TruthX => tx;
        public double TruthY => ty;
        public double TruthZ => tz;

        /// What the screen shows now differs from the truth by this (0 once the smoothing is done).
        public double OffsetNow { get; private set; }

        // ------------------------------------------------------------------------------------- counts

        /// Snapshots whose YOUR STATE moved the truth by a small difference (smoothed), and the cuts (the first of a
        /// socket, over CutMetres, moved by the room); the room's moves among the cuts.
        public int Corrections { get; private set; }
        public int Cuts { get; private set; }
        public int MovedByRoom { get; private set; }
        /// The largest difference smoothed, metres.
        public double LargestSmoothed { get; private set; }

        // ------------------------------------------------------------------------------------- a match

        /// A new match: nothing shown, every count 0.
        public void Reset()
        {
            me = default;
            has = false;
            tx = ty = tz = 0;
            ox = oy = oz = 0;
            offsetAt = 0;
            offsetOn = false;
            X = Y = Z = 0;
            OffsetNow = 0;
            Corrections = Cuts = MovedByRoom = 0;
            LargestSmoothed = 0;
        }

        /// A new socket (a reconnect's WELCOME): its first YOUR STATE is a cut (the room played the ticks the phone
        /// missed with its last input: the design's "starts again from the next YOUR STATE").
        public void OnWelcome() => has = false;

        /// YOUR STATE of a snapshot (MatchView.Me after OnMessage), at the phone's nowMs. A snapshot the view did not take
        /// (older than the newest) must not come here.
        public void OnSnapshot(in MatchSelf s, double nowMs)
        {
            bool first = !has;
            if (!first && !s.MovedByRoom && s.X == tx && s.Y == ty && s.Z == tz)
            {
                // the truth where it was (a fighter standing still): no difference, no correction; a smoothing under way
                // runs on to its end (the file's head)
                me = s;
                Advance(nowMs);
                return;
            }
            // what the screen shows at this moment, before the truth moves
            double sx = X, sy = Y, sz = Z;
            if (has && offsetOn) Shown(nowMs, out sx, out sy, out sz);
            me = s;
            has = true;
            tx = s.X;
            ty = s.Y;
            tz = s.Z;
            double dx = sx - tx, dy = sy - ty, dz = sz - tz;
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (first || s.MovedByRoom || !(d <= CutMetres))
            {
                if (s.MovedByRoom) MovedByRoom++;
                Cuts++;
                ox = oy = oz = 0;
                offsetOn = false;
            }
            else if (d > 0)
            {
                Corrections++;
                if (d > LargestSmoothed) LargestSmoothed = d;
                ox = dx;
                oy = dy;
                oz = dz;
                offsetAt = nowMs;
                offsetOn = true;
            }
            Advance(nowMs);
        }

        /// The fighter as the screen shows it at nowMs (each frame).
        public void Advance(double nowMs)
        {
            if (!has)
            {
                OffsetNow = 0;
                return;
            }
            Shown(nowMs, out double x, out double y, out double z);
            X = x;
            Y = y;
            Z = z;
            double dx = x - tx, dy = y - ty, dz = z - tz;
            OffsetNow = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        void Shown(double nowMs, out double x, out double y, out double z)
        {
            double k = 0;
            if (offsetOn)
            {
                k = 1 - (nowMs - offsetAt) / SmoothMs;
                if (!(k > 0))
                {
                    k = 0;
                    offsetOn = false;
                }
                else if (k > 1) k = 1;
            }
            x = tx + ox * k;
            y = ty + oy * k;
            z = tz + oz * k;
        }
    }
}
