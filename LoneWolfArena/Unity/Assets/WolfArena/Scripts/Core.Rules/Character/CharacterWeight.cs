// The weight of a man who moves (not in the Godot game: Tools/ported_from/body.txt): from the numbers every fighter has
// each tick (his velocity, the way he faces, his stance, whether his gun is up) how far his trunk leans and to which side,
// how far the whole body tilts into a start, a stop, a change of side or a curve, how deep his hips sink with it, how he
// throws himself into a run out of a stand, and which way hips and chest turn while he runs to the side: every value comes in
// on a critically damped spring, none jumps. And for each picture how his trunk swings with his stride. Only what is drawn:
// where a fighter is, how fast he goes and where he can be hit come from the rules. The feet: FeetOnFloor.
using System;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Character
{
    public sealed class CharacterWeight
    {
        public const double RUN_LEAN = 0.14;        // rad the trunk leans forward from the hips at RUN_SPEED, over the clip's own
        public const double SPRINT_LEAN = 0.13;     // and at a sprint (its clip leans far already)
        public const double AIM_LEAN = 0.6;         // the share of it left with the gun at the shoulder
        public const double CROUCH_LEAN = 0.04;     // walking in a crouch
        public const double SIDE_LEAN = 0.03;       // rad toward the side he runs to
        public const double PUSH_LAG = 0.12;        // s: what his speed was this long ago is what his body still has
        public const double PUSH_LEAN = 0.08;       // rad for each m/s between the two: a start, a stop, a change of side, a curve
        public const double PUSH_MAX = 0.22;        // 13 degrees: the most they tilt him
        public const double PUSH_BACK = 0.75;       // the share of it when he stops (a short lean back)
        public const double SINK_MAX = 0.045;       // m the hips give when he starts, stops or changes side
        public const double SINK_AT = 3.0;          // m/s of push at which they give all of it
        public const double DIVE = 0.29;            // rad his trunk goes for as he runs ahead out of a stand, the gun low (it gets
        public const double DIVE_HOLDS = 0.15;      // to 0.26: it comes up again this many s after his first step, and is up at 0.35),
        public const double DIVE_STOOD = 0.3;       // when he stood for so many s before it,
        public const double DIVE_STANDS = 0.3;      // slower than this (m/s),
        public const double DIVE_WAITS = 0.12;      // and goes the way he faces within this many s of that step;
        public const double DIVE_LOW = 0.03;        // m his hips go down with it (his legs take them 9 lower as they start),
        public const double DIVE_BACK = 0.15;       // and stay behind: his head is no farther before its hit zone than in a sprint
        public const double STARTS = 0.5;           // s after that step in which his place follows his hit zones faster
        public const double SWING_LEAN = 0.05;      // rad his trunk goes forward and back with each foot that lands, running ahead with
        public const double SWING_CHEST = 0.10;     // the gun low; his chest turns to each side against the leading leg,
        public const double SWING_SPRINT = 0.12;    // and that at a sprint (his clip has 0.05 of its own)
        public const double HEAD_GOES = 0.45;       // m his head goes forward with each rad of his trunk's lean,
        public const double CHEST_GOES = 0.15;      // and his chest
        public const double RUN_RISE = 0.06;       // m the hips are higher at a run ahead than in its clip (the knees less bent)
        public const double SPRINT_RISE = 0.075;    // and at a sprint (its clip runs so low that the head was under its hit zone)
        public const double CROUCH_LOW = FighterMotion.CROUCH_LOW;     // m they are lower in a crouch, as his hit zones are (StandInSkeleton)
        public const double CROUCH_DIP = 0.03;      // and so much more walking in one (hardly higher than crouching still)
        public const double STEP_AHEAD = 0.23;      // m his feet are before him as he walks so low, the way he goes: behind him the
        public const double STEP_BACK = 0.15;       // knee would be in the floor (walking backward: so much before him),
        public const double STEP_WIDE = 0.05;       // each so much farther out from the other,
        public const double STEP_LIFT = 0.8;        // and lifted only this share of what the clip lifts it
        public const double STAND_WIDE = 0.045;     // m each foot stands farther out than in the clip while he stands
        public const double HIPS_LOW = 0.96;        // rad the hips turn toward the way he runs at most: the gun low,
        public const double HIPS_AIMED = 0.80;      // the gun up,
        public const double HIPS_CROUCH = 1.25;     // in a crouch (which has only its forward steps)
        public const double CHEST_SHARE = 0.3;      // the chest goes this share of the hips' turn along, the gun low
        public const double CHEST_SQUARE = 0.24;    // rad the shoulders turn square to the run with the gun low
        public const double CHEST_STANDS = 0.12;    // rad his chest is turned farther to his right as he stands with the gun low
        public const double HEAD_AHEAD = 0.6;       // of the shift that keeps him in his hit zones the head's part (the rest: the chest's),
        public const double HEAD_ASIDE = 0.35;      // forward and to the side
        public const double SHIFT_MAX = 0.16;       // m
        public const double TAP_DIP = 0.07;         // m the hips give in the picture of a jump's tap: the rules lift him at once
        public const double TAP_TIME = 0.20;        // s until they are up again
        public const double TAKE_OFF = 0.28;        // so much of the jump's clip is there in that picture (half of it threw a foot 27 cm)
        public const double LAND_FADE = 10.0;       // 1 / s: the jump's legs are gone in a tenth of a second as he lands (6 while he jumps)
        public const double DRAWN_UP = 0.32;        // s of the jump's clip at which his legs are drawn up: sooner than in the clip,
        public const double DRAWS_UP = 1.7;         // so many times its speed until then,
        public const double HOLDS_UP = 0.64;        // and so much of it from there to its fall (CharacterGait.JUMP_FALL)
        const double Lean = 16.0, Hips = 13.0, Up = 7.0, Steps = 20.0, Shift = 0.15, ShiftStarts = 0.04;
        const double NEVER = 1e3, Dives = 50.0, DiveUp = 22.0, DiveEnds = 60.0;         // (down; up; at once, for a shot, a jump, a crouch)

        double tap = TAP_TIME;
        double lagE, lagN, leanF, leanFRate, leanR, leanRRate, tiltF, tiltFRate, tiltR, tiltRRate, sink, sinkRate, rise, riseRate, hips, hipsRate, wide, square;
        double stoop, stoopRate, stepE, stepERate, stepN, stepNRate;       // (the steps east and north: they stay as he turns)
        double stood, stepped = NEVER, dived = NEVER, dive, diveRate;      // (s: how long he stood, since his first step, since the dive began)
        double arms = 1.0;                          // (0 the gun low, 1 up: for the swing)
        double upright = 1.0;                       // (1 on his feet, 0 lying: as he goes down all of it goes with it, to nothing)
        bool started, backward;

        /// None of it, and no hold on the feet: the clips alone, as the Godot game drew them (a test against its poses).
        public bool Off;

        /// The trunk's lean from the hips up (rad): forward and to his right.
        public double LeanForward => leanF * upright;
        public double LeanRight => leanR * upright;

        /// What his trunk has besides as he throws himself into a run out of a stand (rad, forward), and how far his hips stay behind (m).
        public double Dive => dive * upright;
        public double DiveBack => dive / DIVE * DIVE_BACK * upright;

        /// This tick is his first step out of a stand, whichever way it goes.
        public bool StepsOff { get; private set; }

        /// What the stride adds in this picture (Swing): the trunk's lean, forward, and the chest's turn, to his right (rad).
        public double SwingLean { get; private set; }
        public double SwingChest { get; private set; }

        /// How far forward (m) the dive and the stride take his hips: with the stride they go back as his trunk goes forward, so
        /// that his head stays where it is.
        public double HipsForward => -DiveBack - HEAD_GOES * SwingLean;

        /// The whole body's tilt (rad) with a start, a stop, a change of side, a curve: forward and to his right.
        public double TiltForward => tiltF * upright;
        public double TiltRight => tiltR * upright;

        /// How far the hips are higher (+) or lower than in the clips (m), and what of it is the crouch's own.
        public double Rise { get; private set; }
        public double Low { get; private set; }

        /// How far out each foot stands (m) while he stands.
        public double Wide => wide * STAND_WIDE;

        /// Walking low in a crouch: how much of it is there (0..1), how far the feet are off the clip's way (m, forward and to
        /// his right), how far out each is besides, by the hips' own sides, and the share of its lift it has.
        public double Stoop => stoop * upright;
        public double StepForward { get; private set; }
        public double StepRight { get; private set; }
        public double StepWide => stoop * upright * STEP_WIDE;
        public double StepLift => 1.0 - stoop * upright * (1.0 - STEP_LIFT);

        /// The hips' and the chest's turn toward the way he runs (rad, + = to his right).
        public double HipsYaw => hips * upright;
        public double ChestYaw { get; private set; }

        /// He runs backward: the legs' cycles play the other way round and the hips turn from behind.
        public bool Backward => backward;

        /// Where the whole body goes so that head and chest stay in the hit zones (m, forward and to his right): Centre.
        public double ShiftForward { get; private set; }
        public double ShiftRight { get; private set; }

        /// The way (rad, + = to his right) the legs' cycles go in the hips' own frame, for the direction `v` he moves.
        public GVec2 InHips(GVec2 v)
        {
            double c = Math.Cos(HipsYaw), s = Math.Sin(HipsYaw);
            return new GVec2((float)(v.x * c - v.y * s), (float)(v.x * s + v.y * c));
        }

        /// He takes off with this tick.
        public void Jumped() => tap = 0.0;

        /// How much of the jump's clip is there with the tap.
        public double TakeOff => Off ? 0.5 : TAKE_OFF;

        /// How fast the jump's legs give way to the knees' give as he touches down (1 / s).
        public double LandFade => Off ? 6.0 : LAND_FADE;

        /// How fast the jump's clip goes at this time of it.
        public double JumpScale(double clip) => Off || clip >= CharacterGait.JUMP_FALL ? 1.0 : clip < DRAWN_UP ? DRAWS_UP : HOLDS_UP;

        /// One physics tick: v his velocity in his own frame (m/s, x right, y forward), yaw the way he faces (Godot's rad),
        /// the stances' amounts, how far the gun is up and how far he sprints (0..1); `busy`: how far a shot, a punch or the sight has
        /// his arms (0..1: the gun's way up, or his fists').
        public void Step(GVec2 v, double yaw, bool onFloor, double crouch, double prone, double raised, double sprint, double delta, double busy)
        {
            if (Off)
            {
                Reset();
                backward = v.y < -0.3 * v.Length();
                return;
            }
            double speed = v.Length();
            upright = 1.0 - prone;
            arms = busy;
            // the push: his velocity on the floor (east, north) against what it was a moment ago, in his own frame
            double sin = Math.Sin(yaw), cos = Math.Cos(yaw);
            double e = v.x * cos - v.y * sin, n = v.x * sin + v.y * cos;
            if (!started)
            {
                started = true;
                lagE = e;
                lagN = n;
            }
            double k = 1.0 - Math.Exp(-delta / PUSH_LAG);
            lagE += (e - lagE) * k;
            lagN += (n - lagN) * k;
            double de = e - lagE, dn = n - lagN;
            double pushR = de * cos + dn * sin, pushF = dn * cos - de * sin;
            double push = Math.Sqrt(pushR * pushR + pushF * pushF);
            double tilt = push < 1e-6 ? 0.0 : Math.Min(push * PUSH_LEAN, PUSH_MAX) / push * upright * (1.0 - 0.5 * crouch) * (onFloor ? 1.0 : 0.3);
            Spring(ref tiltF, ref tiltFRate, pushF * tilt * (pushF < 0.0 ? PUSH_BACK : 1.0), Lean, delta);
            Spring(ref tiltR, ref tiltRRate, pushR * tilt, Lean, delta);
            // the steady lean (a walk has less of it than its speed's share)
            double run = GMath.Clampf(speed / FighterMotion.RUN_SPEED, 0.0, 1.0) * upright;
            double forward = GMath.Lerp(GMath.Lerp(RUN_LEAN, SPRINT_LEAN, sprint) * GMath.Lerp(1.0, AIM_LEAN, raised), CROUCH_LEAN, crouch);
            double air = onFloor ? 1.0 : 0.5;
            Spring(ref leanF, ref leanFRate, forward * run * (0.6 + 0.4 * run) * air, Lean, delta);
            Spring(ref leanR, ref leanRRate, speed < 1e-3 ? 0.0 : SIDE_LEAN * (v.x / speed) * run * air, Lean, delta);
            // out of a stand, ahead, the arms free: he throws himself into the run (a walk has hardly any of it)
            bool free = onFloor && crouch <= 0.0 && prone <= 0.0 && busy < 0.05, there = v.y > 0.7 * speed;
            if (speed < DIVE_STANDS)
            {
                stood = onFloor && crouch <= 0.0 && prone <= 0.0 ? stood + delta : 0.0;
                stepped = dived = NEVER;
                StepsOff = false;
            }
            else
            {
                StepsOff = stood >= DIVE_STOOD;
                stepped = StepsOff ? 0.0 : stepped + delta;
                stood = 0.0;
                dived = dived >= NEVER && stepped < DIVE_WAITS && free && there ? 0.0 : dived + delta;
            }
            bool dives = free && there && dived < DIVE_HOLDS;
            Spring(ref dive, ref diveRate, dives ? DIVE * run * run : 0.0, dives ? Dives : free ? DiveUp : DiveEnds, delta);
            // (low in a crouch they have nothing left to give)
            Spring(ref sink, ref sinkRate, onFloor ? SINK_MAX * Math.Min(push / SINK_AT, 1.0) * upright * (1.0 - crouch) : 0.0, Lean, delta);
            // the hips, toward the way he runs; from behind when he backs up (with a margin, so that it does not flicker)
            if (speed > 0.15)
                backward = v.y < (backward ? -0.1 : -0.3) * speed;
            double most = GMath.Lerp(GMath.Lerp(HIPS_LOW, HIPS_AIMED, raised), HIPS_CROUCH, crouch), turn = 0.0;
            if (speed > 0.3)
            {
                turn = Math.Atan2(v.x, v.y);
                if (backward)
                    turn = GMath.Wrapf(turn - Math.PI, -Math.PI, Math.PI);
                turn = GMath.Clampf(turn, -most, most) * GMath.Clampf((speed - 0.3) / 0.9, 0.0, 1.0) * upright;
            }
            Spring(ref hips, ref hipsRate, turn, Hips, delta);
            // (the clips to the side and backward stretch the legs already)
            double ahead = speed < 1e-3 ? 0.0 : Math.Max(InHips(v).y / speed, 0.0);
            Spring(ref rise, ref riseRate, GMath.Lerp(GMath.Lerp(RUN_RISE, SPRINT_RISE, sprint) * run * ahead * air,
                -CROUCH_DIP * GMath.Clampf(speed / FighterMotion.CROUCH_SPEED, 0.0, 1.0) * upright, crouch), Up, delta);
            double low = GMath.Clampf(speed / FighterMotion.CROUCH_SPEED, 0.0, 1.0) * crouch, step = speed < 1e-3 ? 0.0 : low * (backward ? -STEP_BACK : STEP_AHEAD) / speed;
            Spring(ref stoop, ref stoopRate, low, Steps, delta);
            Spring(ref stepE, ref stepERate, e * step, Steps, delta);
            Spring(ref stepN, ref stepNRate, n * step, Steps, delta);
            StepRight = (stepE * cos + stepN * sin) * upright;
            StepForward = (stepN * cos - stepE * sin) * upright;
            tap = Math.Min(tap + delta, TAP_TIME);
            // (most of it at both ends of the way, where the clip is slow: the two together take him down, and up, at one pace)
            double half = crouch - 0.5;
            Low = CROUCH_LOW * (0.5 + 4.0 * half * half * half) * upright;
            Rise = (rise - sink - DIVE_LOW * dive / DIVE - TAP_DIP * Math.Sin(Math.PI * Math.Sqrt(tap / TAP_TIME))) * upright - Low;
            double still = onFloor ? GMath.Clampf(1.0 - speed / 0.8, 0.0, 1.0) * (1.0 - crouch) * upright : 0.0;
            wide = GMath.MoveToward(wide, still, delta * 5.0);
            // (bladed, his left shoulder leads: it squares up as he runs ahead; the chest goes along to his right)
            square = GMath.MoveToward(square, speed < 1e-3 ? 0.0 : CHEST_SQUARE * run * Math.Max(v.y / speed, 0.0) * (1.0 - crouch) * (1.0 - sprint), delta * 1.2);
            ChestYaw = (Math.Max(hips, 0.0) * CHEST_SHARE - square + CHEST_STANDS * wide) * (1.0 - raised) * upright;
        }

        /// One picture: how much of the run's and of the sprint's legs is in it (0..1), and where in its cycle each is (0..1: his
        /// left foot lands at 0, his right one at a half). His trunk is the farthest forward as he is the lowest, an eighth of the
        /// cycle after a foot has landed.
        public void Swing(double run, double runAt, double sprint, double sprintAt)
        {
            double free = Off ? 0.0 : 1.0 - arms;
            if (free <= 0.0 || (run <= 0.0 && sprint <= 0.0))
            {
                SwingLean = SwingChest = 0.0;
                return;
            }
            SwingLean = SWING_LEAN * free * (run * Math.Sin(4.0 * Math.PI * runAt) + sprint * Math.Sin(4.0 * Math.PI * sprintAt));
            SwingChest = -free * (SWING_CHEST * run * Math.Cos(2.0 * Math.PI * runAt) + SWING_SPRINT * sprint * Math.Cos(2.0 * Math.PI * sprintAt));
        }

        /// How far the drawn head and chest are off the hit zones (m, forward and to his right; without the shift): the whole
        /// body goes the other way, slowly, so that a shot at what is seen meets what can be hit.
        public void Centre(double headForward, double headRight, double chestForward, double chestRight, double delta)
        {
            double k = 1.0 - Math.Exp(-delta / (stepped < STARTS ? ShiftStarts : Shift));
            ShiftForward += (Goal(headForward, chestForward, HEAD_AHEAD) - ShiftForward) * k;
            ShiftRight += (Goal(headRight, chestRight, HEAD_ASIDE) - ShiftRight) * k;
        }

        static double Goal(double head, double chest, double share) =>
            GMath.Clampf(-(head * share + chest * (1.0 - share)), -SHIFT_MAX, SHIFT_MAX);

        /// He stands anew (a round's start, a place far away): nothing of the movement before is left.
        public void Reset()
        {
            started = false;
            backward = false;
            tap = TAP_TIME;
            upright = 1.0;
            leanF = leanFRate = leanR = leanRRate = tiltF = tiltFRate = tiltR = tiltRRate = sink = sinkRate = rise = riseRate = hips = hipsRate = wide = square = 0.0;
            stoop = stoopRate = stepE = stepERate = stepN = stepNRate = stood = dive = diveRate = 0.0;
            stepped = dived = NEVER;
            StepsOff = false;
            StepForward = StepRight = Rise = Low = ChestYaw = ShiftForward = ShiftRight = SwingLean = SwingChest = 0.0;
        }

        /// Where the head (its zone's middle) and the chest are for the hit zones: forward and to his right of his feet (m), as
        /// he is drawn: `turn` is how far he is drawn turned off the way his zones face (rad, + = to his left).
        public static void Zones(double crouch, double turn, out double headForward, out double headRight, out double chestForward,
            out double chestRight)
        {
            Turned(GMath.Lerp(-StandHead.z, -CrouchHead.z, crouch), GMath.Lerp(StandHead.x, CrouchHead.x, crouch), turn, out headForward,
                out headRight);
            Turned(GMath.Lerp(-StandChest.z, -CrouchChest.z, crouch), GMath.Lerp(StandChest.x, CrouchChest.x, crouch), turn, out chestForward,
                out chestRight);
        }

        static void Turned(double forward, double right, double turn, out double ahead, out double aside)
        {
            double c = Math.Cos(turn), s = Math.Sin(turn);
            ahead = forward * c - right * s;
            aside = right * c + forward * s;
        }

        static readonly GVec3 StandHead = Zone(Stance.Stand, 0), CrouchHead = Zone(Stance.Crouch, 0), StandChest = Zone(Stance.Stand, 2),
            CrouchChest = Zone(Stance.Crouch, 2);

        static GVec3 Zone(Stance stance, int i)
        {
            StandInSkeleton.Zone(stance, i, out GVec3 centre, out _, out _, out _);
            return centre;
        }

        // toward `goal` on a critically damped spring (no jump in the value nor in its speed)
        static void Spring(ref double x, ref double rate, double goal, double speed, double delta)
        {
            double d = x - goal, e = Math.Exp(-speed * delta), k = (rate + speed * d) * delta;
            x = goal + (d + k) * e;
            rate = (rate - speed * k) * e;
        }
    }
}
