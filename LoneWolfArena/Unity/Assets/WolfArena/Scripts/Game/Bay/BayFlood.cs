// What the water of MONSOON BAY says in a match the server keeps: which place floods next and in how many seconds, the words at the
// moment a place is told and at the moment it breaks, the horn at its gate, and where the nearest ground is that stays dry. The
// words, the times and the sounds are those of the match against bots (BayMatchWater.cs). The server tells a place only when its
// horn sounds, so each word waits until its place is known, and it is left out where this phone comes late or comes back.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.World;

namespace WolfArena.Game.Bay
{
    public sealed class BayFlood
    {
        const double RIVER_SAID = 10.0;             // s before a step of the river
        const double ASHORE_QUIET_S = 5.0;          // s after the start in which no arrow leads away
        const double DRY_S = 30.0;                  // s the ground stays dry that the arrow leads to
        const double LATE_S = 2.5;                  // a word comes at most so long after its moment
        const double TELL_S = 0.4;                  // the word of a break waits so long for the tell of the same moment, still on its way

        readonly BayWorld world;
        readonly BayWater water;
        readonly int[] wayRegion;
        readonly bool[] told = new bool[BayPlaces.FIELDS], broke = new bool[BayPlaces.FIELDS];
        readonly bool[] rose = new bool[BayWater.STEPS.Length];
        double dryIn, saidUntil;

        /// <summary>The screen (null: nobody sees it).</summary>
        public IHud Hud;

        /// <summary>The place whose flood is told, or -1; two at once: the one the player is in, else the first.</summary>
        public int NextPlace { get; private set; } = -1;
        /// <summary>s until the water comes next: a place breaks or the river rises; and whether it is the river.</summary>
        public double NextIn { get; private set; }
        public bool NextIsRiver { get; private set; }
        public bool Rising { get; private set; }
        /// <summary>The place 0..8 the player is in, else -1.</summary>
        public int YourField { get; private set; } = -1;
        /// <summary>Where the nearest dry ground is while the player stands in water over his hips, else null.</summary>
        public Vector3? DryGround { get; private set; }
        public float DryMetres { get; private set; }

        public BayFlood(BayWorld world, BayWater water)
        {
            this.world = world;
            this.water = water;
            wayRegion = new int[world.Map.Ways.Length];
            for (int i = 0; i < wayRegion.Length; i++)
                wayRegion[i] = water.Region(world.Map.Ways[i].x, world.Map.Ways[i].z);
        }

        public string NameOf(int field) => BayPlaces.Of(world.Map, field).Name;

        /// <summary>Words of the water stand on the screen now.</summary>
        public bool Speaks(double clock) => clock <= saidUntil;

        /// <summary>One frame: `clock` s since the match began (the water stands as it does then), the player's feet at `you` (the
        /// map's space), on them or not. `runs`: the match runs (before and after it nothing is said).</summary>
        public void Step(double clock, GVec3 you, bool up, bool runs, double dt)
        {
            YourField = BayPlaces.FieldAt(world.Map, you.x, you.z);
            Next(clock);
            Say(clock, runs);
            dryIn -= dt;
            if (dryIn > 0.0)
                return;
            dryIn = 0.5;
            FindDry(clock, you, up && runs);
        }

        void Next(double clock)
        {
            double breaks = double.MaxValue, rises = double.MaxValue;
            NextPlace = -1;
            for (int i = 0; i < BayWater.BREAKS.Length; i++)
            {
                double left = BayWater.BREAKS[i] - clock;
                int f = water.Order[i];
                if (left <= 0.0 || left > breaks || (left == breaks && (f < 0 || f != YourField)))
                    continue;
                breaks = left;
                NextPlace = f >= 0 && water.Told(f) ? f : -1;
            }
            for (int i = 0; i < BayWater.STEPS.Length && rises == double.MaxValue; i++)
                if (BayWater.STEPS[i] > clock)
                    rises = BayWater.STEPS[i] - clock;
            NextIsRiver = rises < breaks;
            NextIn = Math.Min(Math.Min(rises, breaks), 600.0);
            Rising = BayWater.River(clock + 1.0) > BayWater.River(clock) + 0.001;
        }

        // whether the word of the moment `at` is to be said now: once, and not long after it
        static bool Now(bool[] said, int i, double at, double clock)
        {
            if (said[i] || clock < at)
                return false;
            said[i] = true;
            return clock < at + LATE_S;
        }

        // the place that breaks now goes under as the next one is told (the last two do): one line for both, the tell's
        bool Waits(int i, double clock)
        {
            if (broke[i] || clock < BayWater.BREAKS[i] || clock >= BayWater.BREAKS[i] + TELL_S)
                return false;
            for (int j = i + 1; j < BayWater.BREAKS.Length; j++)
                if (BayWater.BREAKS[j] - BayWater.WARN == BayWater.BREAKS[i] && water.Order[j] < 0)
                    return true;
            return false;
        }

        // what the water says, at the moment it happens: one line at a time
        void Say(double clock, bool runs)
        {
            int tells = -1, tellsToo = -1, breaks = -1;
            for (int i = 0; i < BayWater.BREAKS.Length; i++)
            {
                int f = water.Order[i];
                if (f < 0)
                    continue;                                    // (not told yet)
                if (Now(told, i, BayWater.BREAKS[i] - BayWater.WARN, clock) && runs)
                {
                    HornAt(f);
                    if (tells >= 0)
                        tellsToo = f;
                    else
                        tells = f;
                }
                if (Waits(i, clock))
                    continue;
                if (Now(broke, i, BayWater.BREAKS[i], clock) && runs && (breaks < 0 || f == YourField))
                    breaks = f;
            }
            int step = -1;
            for (int i = 0; i < rose.Length; i++)
                if (Now(rose, i, BayWater.STEPS[i] - RIVER_SAID, clock) && runs)
                    step = i;
            if (tells >= 0)
            {
                bool here = YourField >= 0 && (YourField == tells || YourField == tellsToo);
                string names = tellsToo < 0 ? NameOf(tells) : NameOf(tells) + " AND " + NameOf(tellsToo);
                Words(clock, names, here ? "FLOODS IN 45 S: LEAVE NOW" : tellsToo < 0 ? "FLOODS IN 45 S" : "FLOOD IN 45 S", here, 3.4f);
            }
            else if (breaks >= 0)
            {
                bool last = water.DryFields == 1 && water.Order[BayPlaces.FIELDS - 1] >= 0;
                Words(clock, last ? "THE LAST DRY PLACE: " + NameOf(water.Order[BayPlaces.FIELDS - 1]) : "THE WATER IS IN " + NameOf(breaks),
                    YourField == breaks ? "GET OUT" : "", YourField == breaks, 2.6f);
            }
            else if (step >= 0)
            {
                Play(WaterSounds.HORN, WaterSounds.HORN_DB - 4.0);
                Words(clock, "THE RIVER RISES", "THE SHORE GOES UNDER", false, 2.6f);
            }
        }

        void Words(double clock, string text, string sub, bool own, float seconds)
        {
            saidUntil = clock + seconds;
            Hud?.ShowFlood(text, sub, own, seconds);
        }

        void HornAt(int field)
        {
            GVec2 g = BayPlaces.Gate(world.Map, field);
            if (!Services.TryGet<IAudio>(out var audio))
                return;
            audio.Play(WaterSounds.HORN, WaterSounds.HORN_DB - 8.0);
            audio.PlayAt(WaterSounds.HORN, new GVec3(g.x, 9f, g.y), 6.0);
        }

        static void Play(string sound, double db)
        {
            if (Services.TryGet<IAudio>(out var audio))
                audio.Play(sound, db);
        }

        // the nearest point of the ways that is dry and stays so for the next half minute, as far as one knows
        void FindDry(double clock, GVec3 you, bool looks)
        {
            DryGround = null;
            if (!looks || clock < ASHORE_QUIET_S || water.Depth(you) < BayWater.HIP)
                return;
            GVec3[] ways = world.Map.Ways;
            float best = float.MaxValue;
            int at = -1;
            for (int i = 0; i < ways.Length; i++)
            {
                float dx = ways[i].x - you.x, dz = ways[i].z - you.z, dy = ways[i].y - you.y, d = dx * dx + dz * dz + 4f * dy * dy;
                if (d >= best || water.KnownDry(wayRegion[i], ways[i].y, clock) < DRY_S)
                    continue;
                best = d;
                at = i;
            }
            if (at < 0)
                return;
            DryGround = new Vector3(ways[at].x, ways[at].y, -ways[at].z);
            DryMetres = Mathf.Sqrt((ways[at].x - you.x) * (ways[at].x - you.x) + (ways[at].z - you.z) * (ways[at].z - you.z));
        }
    }
}
