// A foot that stands on the floor stays where it stands (not in the Godot game: Tools/ported_from/body.txt), whatever the
// clips blend to and however the body turns over it: until the clip lifts it, or, standing, until the body has turned or
// gone too far from it; then it takes a step to where the clip has it, a little ahead of the turn, one foot after the other.
// Engine-free: where the clips put each foot comes in (world, on the floor plane), how far the drawn one is off it goes out.
using System;

namespace WolfArena.Core.Rules.Character
{
    /// Where the clips have a foot: its ball on the floor plane (m), the way it points (rad, + = to the right, 0 = along z)
    /// and its height over the floor (m).
    public struct FootInClip
    {
        public double X, Z, Yaw, Height;
    }

    public sealed class FeetOnFloor
    {
        public const double DOWN = 0.030;           // m over the floor: below it a foot stands,
        public const double UP = 0.055;             // over it it has left the floor
        public const double LANDED = 1.2;           // m/s: it is held whole once the clip has it slower than this over the floor,
        public const double LANDING = 0.05;         // s: and more and more from its touchdown to this long after it
        public const double STANDS = 1.0;           // m/s: slower than this he stands, and steps by himself
        public const double FAR_RUN = 0.34;         // m a foot may stay behind the clip's place at a run,
        public const double FAR_LOW = 0.18;         // walking low in a crouch (the knee of a leg left behind him would be in the floor),
        public const double FAR_STAND = 0.16;       // and standing before it takes a step
        public const double TURN_STAND = 0.70;      // rad (40 degrees) the body may turn over a standing foot
        public const double TURN_RUN = 1.1;
        public const double STEP_TIME = 0.20;       // s a step takes
        public const double STEP_FAST = 0.13;       // when he turns fast
        public const double STEP_RUN = 0.12;        // of a foot that came to lie too far off at a run: up and to the clip's
        public const double STEP_LOW = 0.16;        // low in a crouch
        public const double STEP_LIFT = 0.055;      // m it lifts the foot,
        public const double RUN_LIFT = 0.10;        // at a run
        public const double LOW_LIFT = 0.06;        // low in a crouch (the leg is folded as it is)
        public const double AHEAD = 0.11;           // s of the turn a step reaches ahead
        public const double AHEAD_MAX = 0.45;       // rad
        public const double SETTLE = 0.45;          // s after the last turn he puts the feet right
        public const double FADE = 0.06;            // s in which a lifted foot is back on the clip's way
        const double RUNS = 9.0;                    // m/s, and
        const double PUT_ON = 0.15;                 // m more in one picture is no run: he was put there, his feet with him
        const double JUMP = 1.2;                    // m in one picture: he is somewhere else

        struct Foot
        {
            public bool Down, Landing, Quick;       // (Quick: its step is one at a run)
            public double Low;                      // s since its touchdown
            public double WentX, WentZ, WentYaw;    // the clip's way since the last picture
            public double X, Z, Yaw;                // where it stands
            public double OffX, OffZ, OffYaw;       // the drawn foot off the clip's
            public double Step;                     // 0: none, else how far the step is (0..1)
            public double Goes, High;               // a step at a run: from where in it (0..1) the foot goes along, how high
            public double FromX, FromZ, FromYaw, AheadX, AheadZ, AheadYaw;
            public double Lift, LastX, LastZ, LastYaw;
        }

        Foot left, right;
        double farRun = FAR_RUN, stepRun = STEP_RUN, runLift = RUN_LIFT;     // (between a run's and those low in a crouch)
        bool have;
        double calm;                                // s since the body turned
        double lastX, lastZ;                        // the body's middle at the last picture

        /// How far the drawn foot is off the clip's: on the floor plane (m), its turn (rad), its height (m).
        public double OffX(int side) => side == 0 ? left.OffX : right.OffX;
        public double OffZ(int side) => side == 0 ? left.OffZ : right.OffZ;
        public double OffYaw(int side) => side == 0 ? left.OffYaw : right.OffYaw;
        public double Lift(int side) => side == 0 ? left.Lift : right.Lift;

        /// It stands (held where it is; not in the picture or two of its touchdown); it is in a step of its own.
        public bool Stands(int side) => side == 0 ? left.Down && !left.Landing : right.Down && !right.Landing;
        public bool Steps(int side) => (side == 0 ? left.Step : right.Step) > 0.0;

        /// Nothing to hold: the feet are the clips'.
        public bool Still => !have;

        /// The feet are the clips' (lying, dead, in a clip outside the tree, far away).
        public void Let()
        {
            left = right = default;
            have = false;
            calm = 0.0;
        }

        /// One picture: where the clips have the feet, the body's middle on the floor, how fast he goes (m/s), how fast he
        /// turns (rad/s, + = to the right), on the floor or in the air, and how much of it is a walk low in a crouch (0..1).
        public void Move(in FootInClip l, in FootInClip r, double x, double z, double speed, double turn, bool onFloor, double delta, double low = 0.0)
        {
            farRun = FAR_RUN + (FAR_LOW - FAR_RUN) * low;
            stepRun = STEP_RUN + (STEP_LOW - STEP_RUN) * low;
            runLift = RUN_LIFT + (LOW_LIFT - RUN_LIFT) * low;
            if (!have || Math.Abs(l.X - left.LastX) + Math.Abs(l.Z - left.LastZ) > JUMP + speed * delta * 2.0)
            {
                Let();
                have = true;
                Put(ref left, l);
                Put(ref right, r);
                lastX = x;
                lastZ = z;
            }
            double wentX = x - lastX, wentZ = z - lastZ, most = PUT_ON + RUNS * delta;
            lastX = x;
            lastZ = z;
            if (wentX * wentX + wentZ * wentZ > most * most)
            {
                PutOn(ref left, wentX, wentZ);
                PutOn(ref right, wentX, wentZ);
            }
            Went(ref left, l);
            Went(ref right, r);
            if (delta <= 0.0)
                return;
            calm = Math.Abs(turn) > 0.15 || speed > STANDS ? 0.0 : calm + delta;
            bool stands = speed < STANDS;
            // the foot that is farther off goes first
            if (Off(left) >= Off(right))
            {
                One(ref left, right, l, x, z, stands, turn, onFloor, delta);
                One(ref right, left, r, x, z, stands, turn, onFloor, delta);
            }
            else
            {
                One(ref right, left, r, x, z, stands, turn, onFloor, delta);
                One(ref left, right, l, x, z, stands, turn, onFloor, delta);
            }
        }

        static void Put(ref Foot f, in FootInClip c)
        {
            f.LastX = c.X;
            f.LastZ = c.Z;
            f.LastYaw = c.Yaw;
        }

        // (where another phone's man is shown goes on in one picture when his room's word came late)
        static void PutOn(ref Foot f, double x, double z)
        {
            f.X += x;
            f.Z += z;
            f.LastX += x;
            f.LastZ += z;
        }

        static void Went(ref Foot f, in FootInClip c)
        {
            f.WentX = c.X - f.LastX;
            f.WentZ = c.Z - f.LastZ;
            f.WentYaw = Wrap(c.Yaw - f.LastYaw);
            Put(ref f, c);
        }

        // how far a foot is off, as a share of what it may be
        static double Off(in Foot f) => Math.Max(Math.Sqrt(f.OffX * f.OffX + f.OffZ * f.OffZ) / FAR_STAND, Math.Abs(f.OffYaw) / TURN_STAND);

        void One(ref Foot f, in Foot other, in FootInClip c, double x, double z, bool stands, double turn, bool onFloor, double delta)
        {
            if (f.Step > 0.0 && !onFloor)
            {
                // (he jumps or lies down in the middle of a step: from where the foot is back on the clip's way)
                f.Step = 0.0;
                f.Down = f.Quick = false;
            }
            if (f.Step > 0.0)
            {
                if (!f.Quick && !stands)
                {
                    // (he runs off in the middle of a step on the spot: from where the foot is on, to the clip's)
                    double high = Math.Max(f.Lift, STEP_LIFT);
                    Pick(ref f, Math.Asin(f.Lift / high) / Math.PI, high);
                }
                f.Step += delta / (f.Quick ? stepRun : Math.Abs(turn) > 3.0 ? STEP_FAST : STEP_TIME);
                double k = Math.Min(f.Step, 1.0), way = f.Quick ? Math.Min(Math.Max((k - f.Goes) / (0.9 - f.Goes), 0.0), 1.0) : k;
                way = way * way * (3.0 - 2.0 * way);
                f.OffX = f.FromX + (f.AheadX - f.FromX) * way;
                f.OffZ = f.FromZ + (f.AheadZ - f.FromZ) * way;
                f.OffYaw = f.FromYaw + (f.AheadYaw - f.FromYaw) * way;
                f.Lift = (f.Quick ? f.High : STEP_LIFT) * Math.Sin(Math.PI * k);
                if (k < 1.0)
                    return;
                f.Step = 0.0;
                f.Down = f.Quick = false;
            }
            f.Lift *= Math.Exp(-delta / FADE);          // (0 but after a step he broke off)
            if (f.Lift < 1e-4)
                f.Lift = 0.0;
            if (!onFloor || c.Height > (f.Down ? UP : DOWN))
            {
                f.Down = f.Landing = false;
                double fade = Math.Exp(-delta / FADE);
                f.OffX *= fade;
                f.OffZ *= fade;
                f.OffYaw *= fade;
                return;
            }
            if (!f.Down)
            {
                f.Down = true;
                f.Landing = !stands;
                f.Low = 0.0;
                f.X = c.X + f.OffX;
                f.Z = c.Z + f.OffZ;
                f.Yaw = c.Yaw + f.OffYaw;
            }
            else if (f.Landing)
            {
                // (the clips' feet are still on their way for a picture or two at their touchdown)
                f.Low += delta;
                double along = 1.0 - f.Low / LANDING;
                if (along <= 0.0 || f.WentX * f.WentX + f.WentZ * f.WentZ < LANDED * LANDED * delta * delta)
                {
                    f.Landing = false;
                }
                else
                {
                    f.X += f.WentX * along;
                    f.Z += f.WentZ * along;
                    f.Yaw += f.WentYaw * along;
                }
            }
            f.OffX = f.X - c.X;
            f.OffZ = f.Z - c.Z;
            f.OffYaw = Wrap(f.Yaw - c.Yaw);
            double far = Math.Sqrt(f.OffX * f.OffX + f.OffZ * f.OffZ), turned = Math.Abs(f.OffYaw);
            if (stands)
            {
                bool step = far > FAR_STAND || turned > TURN_STAND || (calm > SETTLE && (far > 0.035 || turned > 0.12));
                bool must = far > FAR_STAND * 1.7 || turned > TURN_STAND * 1.7;
                if (step && (must || other.Step <= 0.0 || other.Step > 0.65))
                {
                    f.Step = 1e-6;
                    f.Down = false;
                    f.FromX = f.OffX;
                    f.FromZ = f.OffZ;
                    f.FromYaw = f.OffYaw;
                    // where the clip's foot will be once the body has turned on a little
                    double a = Math.Min(Math.Max(turn * AHEAD, -AHEAD_MAX), AHEAD_MAX), sin = Math.Sin(a), cos = Math.Cos(a);
                    double dx = c.X - x, dz = c.Z - z;
                    f.AheadX = dx * cos + dz * sin - dx;
                    f.AheadZ = dz * cos - dx * sin - dz;
                    f.AheadYaw = a;
                }
            }
            if (!stands && (far > farRun || turned > TURN_RUN))
            {
                // (he turns back or round at a run: it is not dragged along, he picks it up; off the floor before it goes)
                Pick(ref f, 0.0, runLift);
                f.Goes = 0.12;
                return;
            }
            double most = FAR_STAND * 2.2, mostTurn = TURN_STAND * 2.0;
            if (stands && far > most)
            {
                f.OffX *= most / far;
                f.OffZ *= most / far;
                f.X = c.X + f.OffX;
                f.Z = c.Z + f.OffZ;
            }
            if (stands && turned > mostTurn)
            {
                f.OffYaw = Math.Sign(f.OffYaw) * mostTurn;
                f.Yaw = c.Yaw + f.OffYaw;
            }
        }

        // a quick step to the clip's place, so high, from `at` (0..1) of it on
        static void Pick(ref Foot f, double at, double high)
        {
            f.Step = f.Goes = Math.Max(at, 1e-6);
            f.High = high;
            f.Down = f.Landing = false;
            f.Quick = true;
            f.FromX = f.OffX;
            f.FromZ = f.OffZ;
            f.FromYaw = f.OffYaw;
            f.AheadX = f.AheadZ = f.AheadYaw = 0.0;
        }

        static double Wrap(double a)
        {
            a %= 2.0 * Math.PI;
            return a > Math.PI ? a - 2.0 * Math.PI : a < -Math.PI ? a + 2.0 * Math.PI : a;
        }
    }
}
