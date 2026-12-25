// MONSOON BAY's water by the clock, engine-free: the river's level by time, the nine places that break one after the other (told
// 45 s before), how fast they fill, what goes with them (gate, banks, bridges, loose crates), and what the water does to a
// man: slower from the knee on, and who stays in deep water loses HP. One seed gives one order; only what is told is known.
using System;

namespace WolfArena.Core.Rules.Bay
{
    public sealed class BayWater
    {
        public const double KNEE = 0.45, HIP = 0.9, CHEST = 1.4;                 // m deep
        public const double WARN = 45.0, FILL = 0.17, FILL_LAST = 0.10;          // s before a break; m a second
        public const double BANK1 = 20.0, BANK2 = 40.0, LOOSE = 8.5;             // s after a break; m of the river
        public const double WET_FREE = 3.0;                                      // s in deep water that cost nothing
        public const double SWIM = 1.3;                                          // m of him under the water when he floats
        public const double ENDS = 600.0;                                         // s: from here on it rises until nothing is left
        public const float FLOOR = 2f, CANAL = 5f, DRY = -100f;
        public static readonly double[] BREAKS = { 180, 180, 255, 255, 315, 315, 375, 420, 465 };
        static readonly double[] T = { 0, 105, 135, 180, 210, 255, 280, 360, 390, 545, 565 };
        static readonly double[] Y = { 0.75, 0.75, 3.5, 3.5, 5.9, 5.9, 7.4, 7.4, 9.9, 9.9, 14 };
        public static readonly double[] STEPS = { 105, 180, 255, 360 };          // the river begins to rise

        readonly BayMap map;
        readonly GVec2[] outline;
        readonly double[] breakAt = new double[BayPlaces.FIELDS];
        readonly float[] level = new float[BayPlaces.FIELDS + 2];
        readonly double[] goneAt;

        /// <summary>The places in the order they break.</summary>
        public readonly int[] Order = new int[BayPlaces.FIELDS];
        public double Time { get; private set; }

        public BayWater(BayMap map, ulong seed)
        {
            this.map = map;
            outline = BayPlaces.Outline(map);
            var rng = new Pcg32 { Seed = seed };
            int line = (int)(rng.Randi() % 6), at = (int)(rng.Randi() % 3);      // the last three: a row or a column
            int Of(int i) => line < 3 ? line * 3 + i : i * 3 + line - 3;
            int second = at == 1 ? (rng.Randi() % 2 == 0 ? 0 : 2) : 1;           // the last two are neighbours
            Order[8] = Of(at);
            Order[7] = Of(second);
            Order[6] = Of(3 - at - second);
            int n = 0;
            for (int f = 0; f < BayPlaces.FIELDS; f++)
                if (f != Order[6] && f != Order[7] && f != Order[8])
                    Order[n++] = f;
            for (int i = 5; i > 0; i--)
            {
                int j = (int)(rng.Randi() % (uint)(i + 1));
                (Order[i], Order[j]) = (Order[j], Order[i]);
            }
            goneAt = new double[map.Groups.Length];
            Know();
        }

        /// <summary>The same draw, but where the last three lie at an edge those farthest from them go first: so every place that is
        /// still dry has a dry way to the last ones, and nobody sits on an island whose turn comes.</summary>
        public static BayWater Fair(BayMap map, ulong seed)
        {
            int[] was = new BayWater(map, seed).Order, order = (int[])was.Clone();
            bool row = was[6] / 3 == was[7] / 3;
            int line = row ? was[8] / 3 : was[8] % 3, k = 0;
            for (int pass = 0; line != 1 && pass < 2; pass++)
                for (int i = 0; i < 6; i++)
                    if (((row ? was[i] / 3 : was[i] % 3) == 2 - line) == (pass == 0))
                        order[k++] = was[i];
            return new BayWater(map, order);
        }

        /// <summary>The water of a match somebody else keeps: `order` as far as it is told, -1 for a place not told yet.</summary>
        public BayWater(BayMap map, int[] order)
        {
            this.map = map;
            outline = BayPlaces.Outline(map);
            goneAt = new double[map.Groups.Length];
            Tell(order);
        }

        /// <summary>More of the order is known now (-1: not told yet: that place is dry and nothing of it goes).</summary>
        public void Tell(int[] order)
        {
            for (int i = 0; i < Order.Length; i++)
                Order[i] = i < order.Length ? order[i] : -1;
            Know();
            Set(Time);
        }

        void Know()
        {
            for (int f = 0; f < breakAt.Length; f++)
                breakAt[f] = double.MaxValue;
            for (int i = 0; i < Order.Length; i++)
                if (Order[i] >= 0)
                    breakAt[Order[i]] = BREAKS[i];
            for (int g = 0; g < goneAt.Length; g++)
            {
                BayGroup b = map.Groups[g];
                double first = Math.Min(b.A >= 0 ? breakAt[b.A] : double.MaxValue, b.B >= 0 ? breakAt[b.B] : double.MaxValue);
                goneAt[g] = first == double.MaxValue && b.Kind != "loose" ? double.MaxValue : b.Kind == "gate" ? first : b.Kind == "bank1" ? first + BANK1 : b.Kind == "bank2" || b.Kind == "bridge" ? first + BANK2
                    : b.Kind == "loose" ? LooseAt() : double.MaxValue;
            }
            Set(0.0);
        }

        static double LooseAt()
        {
            for (int i = 1; i < T.Length; i++)
                if (Y[i] > LOOSE)
                    return T[i - 1] + (LOOSE - Y[i - 1]) / (Y[i] - Y[i - 1]) * (T[i] - T[i - 1]);
            return double.MaxValue;
        }

        public static double River(double t)
        {
            for (int i = 1; i < T.Length; i++)
                if (t < T[i])
                    return Y[i - 1] + (Y[i] - Y[i - 1]) * Math.Max(0.0, t - T[i - 1]) / (T[i] - T[i - 1]);
            return Y[Y.Length - 1] + Math.Max(0.0, t - ENDS) * 0.3;               // (the last roof goes too)
        }

        public double BreakAt(int field) => breakAt[field];
        /// <summary>When what stands in a group of the map goes; double.MaxValue: never.</summary>
        public double GoneAt(int group) => goneAt[group];
        public bool Gone(int group) => Time >= goneAt[group];
        public bool Broken(int field) => Time >= breakAt[field];
        /// <summary>Its break has been told and has not come yet.</summary>
        public bool Told(int field) => Time >= breakAt[field] - WARN && Time < breakAt[field];
        public int DryFields { get; private set; }

        public void Set(double t)
        {
            Time = t;
            DryFields = 0;
            for (int f = 0; f < BayPlaces.FIELDS; f++)
            {
                level[f] = LevelOf(f, t);
                if (t < breakAt[f])
                    DryFields++;
            }
            level[BayPlaces.CANALS] = LevelOf(BayPlaces.CANALS, t);
            level[BayPlaces.RIVER] = LevelOf(BayPlaces.RIVER, t);
        }

        public float LevelOf(int region, double t)
        {
            double river = River(t);
            if (region == BayPlaces.RIVER)
                return (float)river;
            if (region == BayPlaces.CANALS)
                return (float)Math.Max(CANAL, river);
            double since = t - breakAt[region];
            return since < 0.0 ? DRY : (float)Math.Min(river, FLOOR + since * (region == Order[8] ? FILL_LAST : FILL));
        }

        public int Region(float x, float z)
        {
            int f = BayPlaces.FieldAt(map, x, z);
            return f >= 0 ? f : BayPlaces.Inside(outline, x, z) ? BayPlaces.CANALS : BayPlaces.RIVER;
        }

        /// <summary>The level now in a region; DRY where there is none.</summary>
        public float Level(int region) => level[region];
        /// <summary>How deep the water is now over a man's feet, m; 0 on dry ground.</summary>
        public double Depth(GVec3 feet) => Math.Max(0.0, level[Region(feet.x, feet.z)] - feet.y);

        /// <summary>How long from t on a height stays dry (the water no higher than the knee), as far as anybody can know: the
        /// river's steps, what has broken and what has been told. 999: as long as one can see.</summary>
        public double KnownDry(int region, float y, double t)
        {
            bool field = region < BayPlaces.FIELDS;
            if (field && t < breakAt[region] - WARN)
                return 999.0;
            for (double s = 0.0; s < 120.0; s += 5.0)
                if (LevelOf(region, t + s) > y + KNEE)
                    return s;
            return field ? 120.0 : 999.0;
        }

        // ------------------------------------------------------------------ what it does to a man

        /// <summary>His speed in water this deep, and whether he may sprint.</summary>
        public static double Wade(double depth, out bool sprint)
        {
            sprint = depth <= HIP;
            return depth <= KNEE ? 1.0 : depth <= HIP ? 0.85 : depth <= CHEST ? 0.7 : 0.4;
        }

        /// <summary>HP a second after so long in deep water; out of it the count falls twice as fast as it rose.</summary>
        public static double Cost(ref double wet, double depth, double dt)
        {
            if (depth <= HIP)
            {
                wet = Math.Max(0.0, wet - 2.0 * dt);
                return 0.0;
            }
            wet += dt;
            return wet <= WET_FREE ? 0.0 : wet <= WET_FREE + 5.0 ? 5.0 : wet <= WET_FREE + 10.0 ? 10.0 : 20.0;
        }
    }
}
