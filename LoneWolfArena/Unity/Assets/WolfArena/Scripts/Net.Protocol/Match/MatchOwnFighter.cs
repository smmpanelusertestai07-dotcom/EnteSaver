// unet lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchOwnFighter.cs, assembly WolfArena.Net.Protocol (engine-free).
// The phone's own fighter as its screen shows it (design/MATCH_SERVER.txt PREDICTION AND RECONCILIATION, lane/matchsrv at
// 82a7b5c, whose words for it are c59ec9c's; Tools/ported_from/unet.txt): where the room's YOUR STATE says it is, and a
// difference between what the screen showed and that smoothed out over 100 ms, or cut when it is over 2 m or the room
// moved the fighter itself (YOUR STATE +71 bit 0, a new round's spawn).
//
// THE TRUTH. What the screen goes toward is the newest YOUR STATE as it is (OnSnapshot without an ack): the room's own
// numbers. STEP 2a (sp-net lane) puts the prediction in front of it (MatchPrediction, given to the constructor: the game's
// MatchSession gives one on the match's map): the truth is then that YOUR STATE stepped again through every input tick
// sent after its ack_seq with the room's own step (OnSnapshot with the ack and the phase), and it moves on every input
// tick the phone sends (Sent): the fighter goes where the player's stick takes it at once, and a snapshot of an honest
// phone leaves the truth where it was (no correction), but where the room's body rules pushed it or the two steps parted
// at a wall's edge (MatchPrediction's head). Where the prediction does not run (dead, the lobby, no tick of the ack kept)
// the truth is YOUR STATE as it is, half a round trip and the room's queue in the past, each snapshot's step forward a
// small difference this smooths over 100 ms: the fighter moves on smoothly, a little behind the player's stick.
//
// THE SMOOTHING (the design: "a small difference is smoothed out on screen over 100 ms; a large one (over 2 m, or 'moved
// by the room') is a cut"). A new truth keeps the screen where it was: the difference (what was shown less the new
// truth) is kept as an offset that shrinks evenly to nothing over SmoothMs, so the drawing never jumps and settles on the
// truth 100 ms after the last correction. A correction in the middle of one starts its 100 ms from what the screen shows
// then. A YOUR STATE that leaves the truth where it was (to the bit: a fighter standing still, whose every snapshot says
// the same) is no correction: the smoothing under way runs on to its end (were each snapshot a new 100 ms, the drawing
// would only creep up on a fighter that stopped, a third less behind on each snapshot, and never get there). The first
// YOUR STATE of a socket, one over CutMetres away and one the room moved are cuts: the screen goes to the truth at once.
// The prediction's step on an input tick moves the truth and not the difference under way: it is the fighter's own move.
//
// BETWEEN TWO TICKS. The prediction moves in whole input ticks (1/60 s), and a phone draws at 90 or 120 Hz, or at 60 with
// frames of uneven length: drawn as it is, the fighter stands still in one frame and jumps two ticks in another, and the
// picture trembles. Advance with a fraction (MatchClock.Fraction: how far the clock is from the last tick but one to the
// last) shows it that far between its places before and after the newest tick, as player.gd's drawn_position does between
// two physics ticks: a blend, up to one tick behind the truth and never past it (a fraction under 0, the picture's time
// a little before the tick's: between the two places before). Without a fraction (1) it is the truth.
//
// A NUDGE FOR ROOM. Lying down, crouching or standing up right beside cover, the body rules move the fighter up to 9 cm to
// where it fits, on that very tick. The drawing (body and camera: X, Y, Z) starts from where it was and eases there over
// EaseMs, as fighter.gd's _ease_off and player.gd's drawn_position do; the places between two ticks move with the nudge
// (player.gd _nudged), and a snapshot's replay of the same tick starts no second one.
//
// Zero allocations: numbers only (the prediction's too).
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Net.Protocol.Match
{
    /// The phone's own fighter on its screen (see the file's head).
    public sealed class MatchOwnFighter
    {
        /// A small difference is smoothed out on screen over this (the design's 100 ms).
        public const double SmoothMs = 100;
        /// The recoil's (RecoilPitchDeg): half as long, for the shots of a burst go along it.
        public const double RecoilSmoothMs = 50;
        /// What a nudge for room left between the drawing and the fighter eases out over this (fighter.gd EASE_S), smoothly.
        public const double EaseMs = 250;
        /// A difference over this is a cut, not a slide (the design's 2 m).
        public const double CutMetres = 2;

        MatchSelf me;
        bool has;
        double tx, ty, tz;          // the truth
        double fx, fy, fz;          // the truth before the newest input tick (itself without one: BETWEEN TWO TICKS)
        double gx, gy, gz;          // and a tick earlier still
        double fraction = 1;        // how far from there to the truth the screen shows it
        double ox, oy, oz;          // the offset smoothed out (shown less truth, when the correction came)
        double offsetAt;            // when it came (the phone's ms)
        bool offsetOn;
        double ex, ez, easeAt;      // what the last nudge left (drawn less where it fits), and when (_ease_from, _ease_t)
        uint easeSeq;               // the input tick it was on
        double easeX, easeZ;        // what is left of it in X and Z (_ease_off)
        // the recoil the room adds to the aim, degrees: after the newest tick, before it, and its own offset
        double rp, ry, rpBefore, ryBefore, rpOff, ryOff, recoilAt;
        // how high it looks and shoots from: after the newest tick, before it, and its own offset
        double eye, eyeBefore, eyeOff, eyeAt;
        readonly MatchPrediction prediction;

        /// The room's YOUR STATE as the truth (no prediction).
        public MatchOwnFighter() : this(null)
        {
        }

        /// With `prediction` (null: none): the truth is YOUR STATE stepped through the ticks sent after its ack (the
        /// file's head).
        public MatchOwnFighter(MatchPrediction prediction)
        {
            this.prediction = prediction;
            Reset();
        }

        /// The prediction (null: none), and whether the truth now is its fighter (else YOUR STATE as it is).
        public MatchPrediction Prediction => prediction;
        public bool Predicted { get; private set; }

        /// The room's newest YOUR STATE (Has: one came on this socket).
        public bool Has => has;
        public ref readonly MatchSelf Me => ref me;
        /// The newest of this phone's input ticks that YOUR STATE has in it (MatchProtocol.NoSeq: none yet).
        public uint AckSeq { get; private set; }

        /// Where the fighter is shown now (Advance), its feet in Godot's space, metres.
        public double X { get; private set; }
        public double Y { get; private set; }
        public double Z { get; private set; }

        /// The part of the recoil the room adds to the aim, as the screen shows it now (Advance), degrees up and to the left:
        /// a shot goes along the aim turned by it. The prediction's (this phone's own shots kick with their input tick) or
        /// YOUR STATE's, between two ticks as the place, a correction (the kick to the side, which the room alone knows)
        /// smoothed over RecoilSmoothMs.
        public double RecoilPitchDeg { get; private set; }
        public double RecoilYawDeg { get; private set; }

        /// How high over its feet it looks and shoots from, as the screen shows it now (Advance): the camera's height is this
        /// + 0.02 m, eased already (FighterMotion.EaseEye). Between two ticks as the recoil; a correction (a stance the room
        /// refused) smoothed over SmoothMs.
        public double Eye { get; private set; }

        /// The room's part of the recoil when the gun's next shot can go, degrees (up; `yaw` to the left): the truth's now,
        /// settled over the shot's cooldown (MatchPrediction.RecoilLeftAtNextShot). Between two shots it stands still.
        public double NextShotRecoil(out double yaw)
        {
            if (!Predicted)
            {
                yaw = me.RecoilYawDeg;
                return me.RecoilPitchDeg;
            }
            double left = prediction.RecoilLeftAtNextShot;
            yaw = prediction.RecoilYawDeg * left;
            return prediction.RecoilPitchDeg * left;
        }

        /// The truth the screen goes toward (see the file's head).
        public double TruthX => tx;
        public double TruthY => ty;
        public double TruthZ => tz;

        /// What the screen shows now differs from where it goes toward by this (0 once the smoothing is done), a nudge's
        /// ease aside.
        public double OffsetNow { get; private set; }

        /// The fighter's stance, floor, velocity (m/s, Godot's space), run and sight as the screen draws them: the
        /// prediction's while the truth is its fighter (Predicted: a crouch or a jump shows at once, with the place), else
        /// YOUR STATE's.
        public MatchStance Stance => Predicted ? (MatchStance)(int)prediction.State.Stance : me.Stance;
        public bool OnFloor => Predicted ? prediction.State.OnFloor : me.OnFloor;
        public double Vx => Predicted ? prediction.State.Velocity.x : me.Vx;
        public double Vy => Predicted ? prediction.State.Velocity.y : me.Vy;
        public double Vz => Predicted ? prediction.State.Velocity.z : me.Vz;
        public bool Sprinting => Predicted ? prediction.State.Sprinting : me.Sprinting;
        public bool Ads => Predicted ? prediction.State.Ads : me.Ads;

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
            AckSeq = MatchProtocol.NoSeq;
            tx = ty = tz = 0;
            fx = fy = fz = 0;
            gx = gy = gz = 0;
            fraction = 1;
            ox = oy = oz = 0;
            offsetAt = 0;
            offsetOn = false;
            ex = ez = easeAt = easeX = easeZ = 0;
            easeSeq = MatchProtocol.NoSeq;
            X = Y = Z = 0;
            OffsetNow = 0;
            Corrections = Cuts = MovedByRoom = 0;
            LargestSmoothed = 0;
            rp = ry = rpBefore = ryBefore = rpOff = ryOff = recoilAt = 0;
            RecoilPitchDeg = RecoilYawDeg = 0;
            eye = eyeBefore = Eye = Core.Rules.Motion.FighterMotion.EYE_HEIGHT;
            eyeOff = eyeAt = 0;
            Predicted = false;
            prediction?.Reset();
        }

        /// A new socket (a reconnect's WELCOME): its first YOUR STATE is a cut (the room played the ticks the phone
        /// missed with its last input: the design's "starts again from the next YOUR STATE").
        public void OnWelcome()
        {
            has = false;
            Predicted = false;
            AckSeq = MatchProtocol.NoSeq;
            easeSeq = MatchProtocol.NoSeq;
        }

        /// A new socket's WELCOME (OnWelcome), which also gives the prediction the room's rules.
        public void OnWelcome(in MatchWelcome w)
        {
            prediction?.OnWelcome(in w);
            OnWelcome();
        }

        /// YOUR STATE of a snapshot (MatchView.Me after OnMessage), at the phone's nowMs: the truth as it is (no
        /// prediction). A snapshot the view did not take (older than the newest) must not come here.
        public void OnSnapshot(in MatchSelf s, double nowMs)
        {
            Predicted = false;
            TakeRecoil(in s, s.RecoilPitchDeg, s.RecoilYawDeg, s.RecoilPitchDeg, s.RecoilYawDeg, nowMs);
            TakeEye(in s, s.EyeUp, s.EyeUp, nowMs);
            Take(in s, s.X, s.Y, s.Z, nowMs);
        }

        /// YOUR STATE of a snapshot with its ack_seq and phase: the truth is the prediction from it when one runs
        /// (Predicted), else YOUR STATE as it is.
        public void OnSnapshot(in MatchSelf s, uint ackSeq, MatchPhase phase, double nowMs)
        {
            AckSeq = ackSeq;
            if (prediction == null || !prediction.OnSnapshot(in s, ackSeq, phase))
            {
                OnSnapshot(in s, nowMs);
                return;
            }
            Predicted = true;
            ref readonly FighterMotionState p = ref prediction.State;
            TakeRecoil(in s, prediction.RecoilPitchDeg, prediction.RecoilYawDeg, prediction.RecoilPitchBeforeDeg,
                prediction.RecoilYawBeforeDeg, nowMs);
            TakeEye(in s, prediction.Eye, prediction.EyeBefore, nowMs);
            Take(in s, p.Position.x, p.Position.y, p.Position.z, nowMs);
        }

        /// The input tick `seq` went to the room as `t` (MatchInputPacker.Add's answer), at nowMs: the prediction steps
        /// on through it, and the truth with it (the fighter's own move: no correction).
        public void Sent(uint seq, in MatchInputTick t, double nowMs)
        {
            if (prediction == null) return;
            prediction.Sent(seq, in t);
            if (!has) return;
            if (!prediction.Predicting)
            {
                // the prediction stopped (its replay found no tick to start from): the truth is YOUR STATE again
                if (Predicted) OnSnapshot(in me, nowMs);
                return;
            }
            Predicted = true;
            ref readonly FighterMotionState p = ref prediction.State;
            tx = p.Position.x;
            ty = p.Position.y;
            tz = p.Position.z;
            Befores();
            double nx = prediction.NudgedX, nz = prediction.NudgedZ;
            if ((nx != 0 || nz != 0) && seq != easeSeq)     // (the same tick given again: eased already)
            {
                // fighter.gd set_stance: _ease_from = _ease_off + here - to
                double left = EaseLeft(nowMs);
                ex = ex * left - nx;
                ez = ez * left - nz;
                easeAt = nowMs;
                easeSeq = seq;
            }
            rp = prediction.RecoilPitchDeg;
            ry = prediction.RecoilYawDeg;
            rpBefore = prediction.RecoilPitchBeforeDeg;
            ryBefore = prediction.RecoilYawBeforeDeg;
            eye = prediction.Eye;
            eyeBefore = prediction.EyeBefore;
            Advance(nowMs);
        }

        // the recoil's truth is (p, y) now, (pb, yb) before its newest input tick: what the screen shows of it goes on from
        // where it is, and there within RecoilSmoothMs
        void TakeRecoil(in MatchSelf s, double p, double y, double pb, double yb, double nowMs)
        {
            double k = RecoilKept(nowMs);
            double wasP = rp - (rp - rpBefore) * RecoilBack, wasY = ry - (ry - ryBefore) * RecoilBack;
            rp = p;
            ry = y;
            rpBefore = pb;
            ryBefore = yb;
            if (!has || s.MovedByRoom)
            {
                rpOff = ryOff = 0;
                return;
            }
            double dp = wasP - (rp - (rp - rpBefore) * RecoilBack), dy = wasY - (ry - (ry - ryBefore) * RecoilBack);
            // (the same truth but for YOUR STATE's hundredths of a degree: a smoothing under way runs on)
            if (Math.Abs(dp) <= RecoilSame && Math.Abs(dy) <= RecoilSame) return;
            rpOff = rpOff * k + dp;
            ryOff = ryOff * k + dy;
            recoilAt = nowMs;
        }

        // the eye's truth is `to` now, `from` before its newest input tick: what the screen shows goes on from where it is
        void TakeEye(in MatchSelf s, double to, double from, double nowMs)
        {
            double was = EyeNow + eyeOff * EyeKept(nowMs);
            eye = to;
            eyeBefore = from;
            double d = has && !s.MovedByRoom ? was - EyeNow : 0;
            eyeOff = Math.Abs(d) <= EyeSame ? 0 : d;
            eyeAt = nowMs;
        }

        const double EyeSame = 0.0005;      // m (YOUR STATE's is in whole mm)

        double EyeNow => eye - (eye - eyeBefore) * RecoilBack;

        double EyeKept(double nowMs)
        {
            double k = 1 - (nowMs - eyeAt) / SmoothMs;
            return k > 0 ? Math.Min(k, 1) : 0;
        }

        const double RecoilSame = 0.011;

        double RecoilKept(double nowMs)
        {
            double k = 1 - (nowMs - recoilAt) / RecoilSmoothMs;
            return k > 0 ? Math.Min(k, 1) : 0;
        }

        // the places before the newest tick (the truth itself where nothing is predicted)
        void Befores()
        {
            if (!Predicted)
            {
                fx = gx = tx;
                fy = gy = ty;
                fz = gz = tz;
                return;
            }
            ref readonly GVec3 b = ref prediction.Before;
            ref readonly GVec3 g = ref prediction.BeforeThat;
            fx = b.x;
            fy = b.y;
            fz = b.z;
            gx = g.x;
            gy = g.y;
            gz = g.z;
        }

        // the truth is (nx, ny, nz) now
        void Take(in MatchSelf s, double nx, double ny, double nz, double nowMs)
        {
            bool first = !has;
            if (!first && !s.MovedByRoom && nx == tx && ny == ty && nz == tz)
            {
                // the truth where it was (a fighter standing still): no difference, no correction; a smoothing under way
                // runs on to its end (the file's head)
                me = s;
                Befores();
                Advance(nowMs);
                return;
            }
            // what the screen shows at this moment, before the truth moves
            double sx = X - easeX, sy = Y, sz = Z - easeZ;
            if (has && offsetOn) Shown(nowMs, out sx, out sy, out sz);
            me = s;
            has = true;
            tx = nx;
            ty = ny;
            tz = nz;
            Befores();
            // (against the same moment between the ticks as the screen last showed)
            Base(out double bx, out double by, out double bz);
            double dx = sx - bx, dy = sy - by, dz = sz - bz;
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (first || s.MovedByRoom || !(d <= CutMetres))
            {
                if (s.MovedByRoom) MovedByRoom++;
                Cuts++;
                ox = oy = oz = 0;
                offsetOn = false;
                ex = ez = 0;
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

        /// The fighter as the screen shows it at nowMs, `between` (-1..1, MatchClock.Fraction) of the way from its place
        /// before the newest input tick to the one after it (each frame; kept until the next call: BETWEEN TWO TICKS).
        public void Advance(double nowMs, double between)
        {
            fraction = between > -1 ? Math.Min(between, 1) : -1;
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
            double left = EaseLeft(nowMs);
            easeX = ex * left;
            easeZ = ez * left;
            X = x + easeX;
            Y = y;
            Z = z + easeZ;
            double kept = RecoilKept(nowMs);
            RecoilPitchDeg = rp - (rp - rpBefore) * RecoilBack + rpOff * kept;
            RecoilYawDeg = ry - (ry - ryBefore) * RecoilBack + ryOff * kept;
            Eye = EyeNow + eyeOff * EyeKept(nowMs);
            Base(out double bx, out double by, out double bz);
            double dx = x - bx, dy = y - by, dz = z - bz;
            OffsetNow = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        // the share of a nudge's offset the drawing still has (fighter.gd _draw_offsets: 1 - smoothstep)
        double EaseLeft(double nowMs)
        {
            double t = (nowMs - easeAt) / EaseMs;
            return t >= 1 ? 0 : t > 0 ? 1 - t * t * (3 - 2 * t) : 1;
        }

        double RecoilBack => Math.Min(1 - fraction, 1);

        // where the screen goes toward: `fraction` of the way through the newest tick (1: the truth to the bit)
        void Base(out double x, out double y, out double z)
        {
            double back = 1 - fraction;
            if (back > 1)
            {
                x = fx - (fx - gx) * (back - 1);
                y = fy - (fy - gy) * (back - 1);
                z = fz - (fz - gz) * (back - 1);
                return;
            }
            x = tx - (tx - fx) * back;
            y = ty - (ty - fy) * back;
            z = tz - (tz - fz) * back;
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
            Base(out x, out y, out z);
            x += ox * k;
            y += oy * k;
            z += oz * k;
        }
    }
}
