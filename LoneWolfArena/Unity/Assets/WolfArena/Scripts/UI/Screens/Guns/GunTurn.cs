// Guns lane: how the gun on the page GUNS stands. Numbers only (GunView makes the picture).
using System;
using UnityEngine;

namespace WolfArena.UI
{
    /// <summary>
    /// The gun's turn: slowly round by itself (a little slower past its sides, where there is most to see), with the finger while
    /// one is on it, then at rest for a while; and closer at a tap, at the place that was tapped. Allocates nothing.
    /// </summary>
    public sealed class GunTurn
    {
        /// <summary>Degrees a second, over a whole turn.</summary>
        public const double SPEED = 20.0;
        /// <summary>How much slower past the sides and quicker past the ends (the whole turn takes 360 / SPEED s all the same).</summary>
        public const double LINGER = 0.45;
        /// <summary>It rests this long after a finger let go (s).</summary>
        public const double REST_S = 3.0;
        /// <summary>The closer look, and how long the way there takes (s).</summary>
        public const double CLOSER = 1.6, CLOSER_S = 0.25;
        /// <summary>Where a gun begins: a little before its side (0: the muzzle to the right, its right side to the eye; above 0 the
        /// muzzle comes nearer).</summary>
        public const double FIRST = -26.0;
        /// <summary>The most a finger tips it up or down (degrees).</summary>
        public const double TIP_MOST = 32.0;

        double rest, closer, closerTo;
        Vector2 at;

        /// <summary>Degrees round its upright axis, 0 to 360.</summary>
        public double Yaw { get; private set; } = Wrap(FIRST);

        /// <summary>Degrees tipped toward the eye.</summary>
        public double Tip { get; private set; }

        /// <summary>1 to CLOSER.</summary>
        public double Zoom => 1.0 + (CLOSER - 1.0) * Ease(closer);

        /// <summary>Where the window looks: 0, or on the way to the tapped place (a share of the window from its middle).</summary>
        public Vector2 Look => at * (float)Ease(closer);

        public bool Held { get; private set; }

        public bool Close => closerTo > 0.5;

        /// <summary>Another gun: from the beginning.</summary>
        public void Start()
        {
            Yaw = Wrap(FIRST);
            Tip = 0.0;
            rest = 0.0;
            closer = closerTo = 0.0;
            Held = false;
        }

        public void Press() => Held = true;

        /// <summary>The finger moved: `yaw` and `tip` degrees with it.</summary>
        public void Drag(double yaw, double tip)
        {
            if (!Held)
                return;
            Yaw = Wrap(Yaw + yaw);
            Tip = Math.Max(-TIP_MOST, Math.Min(TIP_MOST, Tip + tip));
        }

        public void Release()
        {
            if (Held)
                rest = REST_S;
            Held = false;
        }

        /// <summary>Closer to `place` (a share of the window from its middle), or back.</summary>
        public void Tap(Vector2 place)
        {
            if (!Close)
                at = place * (float)(1.0 - 1.0 / CLOSER);       // (the tapped place stays under the finger)
            closerTo = Close ? 0.0 : 1.0;
        }

        public void Step(double delta)
        {
            closer = closer < closerTo ? Math.Min(closerTo, closer + delta / CLOSER_S) : Math.Max(closerTo, closer - delta / CLOSER_S);
            if (Held)
                return;
            if (rest > 0.0)
            {
                rest -= delta;
                return;
            }
            Yaw = Wrap(Yaw + SpeedAt(Yaw) * delta);
            Tip *= Math.Exp(-1.5 * delta);              // (upright again, slowly)
        }

        /// <summary>Degrees a second at `yaw`.</summary>
        public static double SpeedAt(double yaw) =>
            SPEED * (1.0 - LINGER * Math.Cos(2.0 * yaw * Math.PI / 180.0)) / Math.Sqrt(1.0 - LINGER * LINGER);

        static double Ease(double k) => k * k * (3.0 - 2.0 * k);

        static double Wrap(double a)
        {
            a %= 360.0;
            return a < 0.0 ? a + 360.0 : a;
        }
    }
}
