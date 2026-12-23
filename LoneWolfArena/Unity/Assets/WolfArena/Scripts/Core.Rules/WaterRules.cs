// The flood lane: Assets/WolfArena/Scripts/Core.Rules/WaterRules.cs, assembly WolfArena.Core.Rules (engine-free).
// New in Unity, no Godot source (Tools/ported_from/water.txt): THE WATER RISES, a hall's safe place that is no circle.
// The match server has the same rule (server/match/src/core/water.js) and tells nobody the level: it and every phone
// work it out from the round's clock, the same to the last bit, so it is kept in whole numbers, ticks of the fight and
// millionths of a metre. Goldens/Match/water_rules.json, the server's own numbers, holds this file to that one
// (Tests/Core.Rules/WaterRulesTests.cs). Change one, change both, and write the numbers again.
using System;

namespace WolfArena.Core.Rules
{
    /// What the water does to somebody (WaterRules.State): nothing, wet feet, loud splashing steps, harm.
    public enum WaterState { Dry, Wet, Loud, Hurt }

    /// The water of one hall for one round's clock: how high muddy water stands over the hall's floor (y 0) at which
    /// second of a fight, from what depth it hurts, and the level at which it stays, where only dry feet are safe.
    public sealed class WaterPlan
    {
        internal const double UM = 1e6;      // millionths of a metre in a metre

        internal readonly long[] ticks, um;
        internal readonly double[] dps;

        /// `steps`: second of the fight, metres over the floor, rising; between two of them the water rises evenly,
        /// after the last one it stands. `dps`: HP a second in the first 10 s in it, the next 10, then. `safe`: a round
        /// place in the middle of what stays dry (Godot x, z, radius).
        internal WaterPlan(double wet, double loud, double hurt, double dry, double[] dps, double[] safe, params (double s, double m)[] steps)
        {
            Wet = wet;
            Loud = loud;
            Hurt = hurt;
            Dry = dry;
            SafeX = safe[0];
            SafeZ = safe[1];
            SafeR = safe[2];
            this.dps = dps;
            ticks = new long[steps.Length];
            um = new long[steps.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                ticks[i] = (long)Math.Round(steps[i].s * WaterRules.HZ);
                um[i] = (long)Math.Round(steps[i].m * UM);
            }
            Full = ticks[ticks.Length - 1];
            Top = um[um.Length - 1] / UM;
            while (WaterRules.State(this, Hurts, 0.0) != WaterState.Hurt)
                Hurts++;
        }

        /// m of water over the feet: from there on they are wet, their steps splash loud, HP go.
        public double Wet { get; }
        public double Loud { get; }
        public double Hurt { get; }

        /// m: at the final level this deep already costs HP.
        public double Dry { get; }

        /// The final level (m over the floor) and the tick of the fight it is reached at.
        public double Top { get; }
        public long Full { get; }

        /// The tick from which it hurts whoever stands on the hall's floor.
        public long Hurts { get; }

        /// The round place in the middle of what stays dry: Godot x and z, its radius (m).
        public double SafeX { get; }
        public double SafeZ { get; }
        public double SafeR { get; }

        /// How many steps the plan has, and each one's tick and level.
        public int Steps => ticks.Length;
        public long TickOf(int step) => ticks[step];
        public double LevelOf(int step) => um[step] / UM;
    }

    /// The halls' water, and what it does at a tick counted from the fight's start. Pure: a plan, a tick and somebody's
    /// feet go in, nothing else, so neither who is left nor how many moves the water. Nothing here allocates.
    public static class WaterRules
    {
        /// The match server's ticks a second (rules.js TICK_HZ), whole ones; training counts the same.
        public const double HZ = 60.0;

        /// s before it hurts that everyone is called to the dry place.
        public const double CALL_S = 10.0;

        // COACH SHED (the map's number 2). Its platform and its two coaches stand 1.2 m high, one piece in the middle of the
        // hall that nobody has farther than 4 s to: the water stops 5 cm under it, over the wheel frames of 1.0 m.
        const int SHED = 2;
        static readonly double[] DPS = { 5.0, 10.0, 20.0 };
        static readonly double[] MIDDLE = { 0.0, 0.0, 5.0 };
        static readonly WaterPlan ShedShort = new WaterPlan(0.02, 0.45, 0.9, 0.05, DPS, MIDDLE, (20.0, 0.0), (50.0, 0.45), (80.0, 0.9), (96.5, 1.15));
        static readonly WaterPlan ShedLong = new WaterPlan(0.02, 0.45, 0.9, 0.05, DPS, MIDDLE, (20.0, 0.0), (60.0, 0.45), (100.0, 0.9), (122.0, 1.15));

        /// The water of map `map` (WELCOME's map byte) for rounds with this stage 2 (s): 90 s, or 120 s (4 vs 4); null: a hall
        /// whose zone is the circle.
        public static WaterPlan Of(int map, double stage2) => map == SHED ? (stage2 > 90.0 ? ShedLong : ShedShort) : null;

        /// The tick of the fight `elapsed` s after its start (a clock that adds up frames may be a hair behind).
        public static long TickAt(double elapsed) => (long)Math.Floor(elapsed * HZ + 1e-5);

        /// m over the hall's floor at this tick.
        public static double Level(WaterPlan w, long tick)
        {
            if (tick >= w.Full)
                return w.Top;
            int i = 0;
            while (tick >= w.ticks[i])
                i++;
            if (i == 0)
                return w.um[0] / WaterPlan.UM;
            long t = w.ticks[i - 1], m = w.um[i - 1];
            return (m + (w.um[i] - m) * (tick - t) / (w.ticks[i] - t)) / WaterPlan.UM;
        }

        /// m of water over feet at height `feet` (0 when they are over it).
        public static double Depth(double level, double feet) => Math.Max(level - feet, 0.0);

        /// What it does at this tick to somebody whose feet are at height `feet`.
        public static WaterState State(WaterPlan w, long tick, double feet)
        {
            double deep = Depth(Level(w, tick), feet);
            if (deep >= (tick >= w.Full ? w.Dry : w.Hurt))
                return WaterState.Hurt;
            return deep >= w.Loud ? WaterState.Loud : deep >= w.Wet ? WaterState.Wet : WaterState.Dry;
        }

        /// HP a second for somebody in his `n`-th tick in water that hurts, this round.
        public static double Dps(WaterPlan w, long n) => w.dps[n < 10 * HZ ? 0 : n < 20 * HZ ? 1 : 2];

        /// The HP that tick costs him.
        public static double Damage(WaterPlan w, long n) => Dps(w, n) * (1.0 / HZ);

        /// The step the water has not reached yet at this tick (0 .. Steps - 1); -1: it is full.
        public static int Next(WaterPlan w, long tick)
        {
            for (int i = 0; i < w.ticks.Length; i++)
                if (tick < w.ticks[i])
                    return i;
            return -1;
        }

        /// Ticks until then (0: it is full).
        public static long Wait(WaterPlan w, long tick)
        {
            int next = Next(w, tick);
            return next < 0 ? 0 : w.ticks[next] - tick;
        }

        /// Whether feet at height `feet` are safe at the final level.
        public static bool DryAtTheEnd(WaterPlan w, double feet) => Depth(w.Top, feet) < w.Dry;

        /// Whether everyone is called to the dry place by now: from CALL_S before it hurts to the round's end.
        public static bool Called(WaterPlan w, long tick) => tick >= w.Hurts - (long)(CALL_S * HZ);
    }
}
