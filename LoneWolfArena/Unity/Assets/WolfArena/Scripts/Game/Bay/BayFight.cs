// What MONSOON BAY changes on a fighter's own body: he wades, he floats where he cannot stand, and deep water costs him HP.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public abstract partial class FighterBase
    {
        const double WET_PAY_S = 0.5;               // the water takes HP twice a second, not in every tick
        double wet, owed, payIn;

        /// <summary>How long he has been in deep water, s (BayWater.Cost).</summary>
        public double Wet => wet;

        /// <summary>The bay before each of his ticks: `depth` m of water over his feet, `level` its height.</summary>
        internal void BayWade(double depth, float level, double dt)
        {
            InFlood = depth > BayWater.HIP;                      // (no med kit where the water bites, and its bite stops one)
            motion.RuleSpeed = BayWater.Wade(depth, out bool sprint);
            if (!sprint)
                motion.Sprinting = false;
            if (depth > BayWater.KNEE && motion.Stance != MotionStance.Stand && (depth > BayWater.HIP || motion.Stance == MotionStance.Prone))
                FighterMotion.SetStance(ref motion, depth > BayWater.HIP ? MotionStance.Stand : MotionStance.Crouch, world);
            if (depth > BayWater.SWIM)
                Float(level, dt);
            double cost = BayWater.Cost(ref wet, depth, dt);
            owed += cost * dt;
            payIn -= dt;
            if (owed <= 0.0 || payIn > 0.0)
                return;
            payIn = WET_PAY_S;
            double pay = owed;
            owed = 0.0;
            TakeDamage(pay, "zone", null, transform.position, "zone");
        }

        const float RISES = 2.4f, LEAPS = 3f;       // m/s: how fast the water lifts him; faster than this up he jumps out of it

        // deeper than he can stand in: the water carries him, his head above it (a roof over him holds him down)
        void Float(float level, double dt)
        {
            motion.PeakY = motion.Position.y;                    // (who falls into water falls softly)
            if (motion.Velocity.y > LEAPS)
                return;
            if (motion.Velocity.y < -2f)
            {
                motion.Velocity.y *= 0.8f;
                return;
            }
            float up = level - (float)BayWater.SWIM - motion.Position.y;
            motion.Velocity.y = up > 0.02f ? Math.Min(RISES, up / (float)dt) : 0.001f;     // (never 0: a floor just under him would pull him down)
            motion.OnFloor = true;                               // (its tick lets him push himself on, and jump for a bank)
        }

        internal void BayDry()
        {
            wet = owed = payIn = 0.0;
            InFlood = false;
            motion.RuleSpeed = 1.0;
        }
    }
}
