// What a fighter does with his gun besides holding it, engine-free: he puts it on his back (a handgun at his hip) for a heal
// or for his fists and takes it from there again, changes it for another the same way, and keeps it in his left hand while the
// right one throws. The gun is never let go and never jumps: CharacterModel.Moves.cs draws it on its way and bends the arms to
// it. Not from the Godot game, whose gun hung from one hand through the thigh in a heal, was hidden in a throw and became
// another one in the middle of the swap clip (Tools/ported_from/body.txt).
using System;

namespace WolfArena.Core.Rules.Character
{
    public sealed class GunWork
    {
        /// From the hands to the back, and from there into the hands (s); back into the hands when a shot asks for it.
        public const double STOW_TIME = 0.26, DRAW_TIME = 0.30, DRAW_FAST = 0.12;

        /// A gun change is drawn in the new weapon's own equip time, but never quicker or slower than this (s). The old gun is
        /// on the back at CHANGE_AT of it, and the new one leaves it at DRAW_AT; from the fists the hand has it at TAKE_AT.
        public const double CHANGE_MIN = 0.30, CHANGE_MAX = 0.8, CHANGE_AT = 0.44, DRAW_AT = 0.52, TAKE_AT = 0.3;

        /// Into the left hand for a throw, and back into both (s).
        public const double THROW_IN = 0.10, THROW_OUT = 0.18;

        /// The firing hand from the gun on the back to what it does next, and back to it (s).
        public const double HAND_OFF = 0.20, HAND_ON = 0.20;

        /// The gun on its way to where it is carried: 0 in the hands, 1 on the back (a handgun: at the hip).
        public double Stow { get; private set; }

        /// The gun in the left hand alone, before the chest: 0 not, 1 there.
        public double Throwing { get; private set; }

        /// How far the firing hand is on the grip: off it while it throws, and once the gun hangs on the back for longer.
        public double FiringHand => (1.0 - Smooth(Throwing)) * Smooth(hand);

        /// The gun is where the locomotion has it, both hands on it.
        public bool InHands => Stow <= 0.0 && Throwing <= 0.0;

        /// The gun is away from the shoulder for something else, and no shot asks for it.
        public bool Away => Stow > 0.0 && !asked;

        bool changing;                          // a gun change is under way: the firing hand stays with the guns
        bool fromBack;                          // the next gun put in the hands comes from the back
        bool asked;                             // a shot asked for the gun since it went there
        bool none;                              // no gun in the hands: the one on the back stays there
        double hand = 1.0;
        double outRate = 1.0 / STOW_TIME, inRate = 1.0 / DRAW_TIME, drawFrom, throwUntil;

        /// How long a gun change is drawn for a weapon that is ready after `seconds`.
        public static double ChangeTime(double seconds) => Math.Min(Math.Max(seconds, CHANGE_MIN), CHANGE_MAX);

        /// A gun change begins: the gun in the hands goes to the back, there in the s this gives; the next one follows it.
        public double Leave(double seconds, double now)
        {
            double t = ChangeTime(seconds);
            changing = true;
            asked = false;
            outRate = 1.0 / (t * CHANGE_AT);
            Draw(now + t * DRAW_AT, t * (1.0 - DRAW_AT));
            return t * CHANGE_AT;
        }

        /// The old gun is on the back: the next one put in the hands (Equip) comes from there.
        public void Left() => fromBack = true;

        /// A gun change from the fists: the gun put in the hands now (Equip) comes from the back.
        public void Take(double seconds, double now)
        {
            double t = ChangeTime(seconds);
            fromBack = true;
            asked = false;
            Draw(now + t * TAKE_AT, t * (1.0 - TAKE_AT));
        }

        void Draw(double from, double seconds)
        {
            drawFrom = from;
            inRate = 1.0 / seconds;
        }

        /// A gun is put in the hands: at once (a loadout), or from the back (a gun change); `gun` false: none, the hand comes
        /// back from there alone.
        public void Equip(bool gun)
        {
            Stow = fromBack ? 1.0 : 0.0;
            changing = gun && fromBack;
            none = !gun;
            fromBack = false;
            hand = 1.0;
        }

        /// A throw of `seconds`.
        public void Throw(double seconds, double now) => throwUntil = now + seconds;

        /// A shot asks for the gun: from the back into the hands at once.
        public void Ask() => asked = true;

        /// The gun in both hands (a round's start, a death).
        public void Reset()
        {
            changing = fromBack = asked = false;
            Stow = Throwing = throwUntil = drawFrom = 0.0;
            hand = 1.0;
            inRate = 1.0 / DRAW_TIME;
        }

        /// One tick. `leaving`: a gun change's first half; `away`: the hands are needed for something else (a heal).
        public void Step(bool leaving, bool away, double delta, double now)
        {
            if (leaving)
            {
                Stow = Math.Min(Stow + delta * outRate, 1.0);
            }
            else if (away)
            {
                changing = asked = false;
                Draw(now, DRAW_TIME);
                Stow = Math.Min(Stow + delta / STOW_TIME, 1.0);
            }
            else if (Stow > 0.0 && !none && (asked || (now >= drawFrom && hand >= 0.7)))
            {
                Stow = Math.Max(Stow - delta * (asked ? Math.Max(inRate, 1.0 / DRAW_FAST) : inRate), 0.0);
                changing &= Stow > 0.0;
            }
            // (it goes on to the kit as the gun comes to rest on the back, and is back at the grip before the gun leaves it)
            bool off = away && !changing && Stow > 0.9;
            hand = off ? Math.Max(hand - delta / HAND_OFF, 0.0) : Math.Min(hand + delta / (asked ? DRAW_FAST : HAND_ON), 1.0);
            Throwing = now < throwUntil ? Math.Min(Throwing + delta / THROW_IN, 1.0) : Math.Max(Throwing - delta / THROW_OUT, 0.0);
        }

        /// 0 to 1 with a soft start and a soft end.
        public static double Smooth(double x)
        {
            x = Math.Min(Math.Max(x, 0.0), 1.0);
            return x * x * (3.0 - 2.0 * x);
        }

        /// 0 to 1 at a steadier pace: a gun that is swung to the back and from there, fast, but no picture of it much faster
        /// than the others.
        public static double Swing(double x) => (Math.Min(Math.Max(x, 0.0), 1.0) + Smooth(x)) * 0.5;
    }

    /// <summary>
    /// A short flinch away from a shot that hits him: the trunk gives FLINCH at once and is back within a third of a second
    /// (radians of lean, forward and to his right). Both hands stay on the gun.
    /// </summary>
    public sealed class Flinch
    {
        /// The trunk's turn at its most (rad), of one hit and of many; when it is there (s).
        public const double ONE = 0.122, MOST = 0.14, PEAK = 0.055;

        public double Forward { get; private set; }
        public double Right { get; private set; }

        double rateF, rateR;

        /// Hit by a shot that flies `ahead` and to his `right` (its way over the floor as he faces; none known: into his front).
        public void Hit(double ahead, double right)
        {
            double l = Math.Sqrt(ahead * ahead + right * right);
            if (l < 1e-6)
            {
                ahead = -1.0;
                l = 1.0;
            }
            double push = ONE * Math.E / PEAK;                          // (a critically damped spring: ONE at PEAK s)
            rateF += push * ahead / l;
            rateR += push * right / l;
            double most = MOST * Math.E / PEAK, r = Math.Sqrt(rateF * rateF + rateR * rateR);
            if (r > most)
            {
                rateF *= most / r;
                rateR *= most / r;
            }
        }

        public void Reset() => Forward = Right = rateF = rateR = 0.0;

        public void Step(double delta)
        {
            Forward = Spring(Forward, ref rateF, delta);
            Right = Spring(Right, ref rateR, delta);
        }

        static double Spring(double x, ref double rate, double delta)
        {
            const double w = 1.0 / PEAK;
            double e = Math.Exp(-w * delta), k = (rate + w * x) * delta;
            double to = (x + k) * e;
            rate = (rate - w * k) * e;
            if (Math.Abs(to) < 1e-4 && Math.Abs(rate) < 1e-3)
                to = rate = 0.0;
            return to;
        }
    }
}
