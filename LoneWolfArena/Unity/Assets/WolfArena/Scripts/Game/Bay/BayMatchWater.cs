// The water in the match: its clock each tick, who wades and floats in it, what is said on the screen and heard at the gate.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.World;

namespace WolfArena.Game.Bay
{
    public sealed partial class BayMatch
    {
        const double RIVER_SAID = 10.0;             // s before a step of the river
        const double ASHORE_QUIET_S = 5.0;          // s after the boats in which no arrow leads away
        double told = -1.0, saidUntil;

        /// <summary>The place whose flood is told, or -1; two at once: the one the player is in, else the first.</summary>
        public int NextPlace { get; private set; } = -1;
        /// <summary>s until the water comes next: a place breaks or the river rises.</summary>
        public double NextIn { get; private set; }
        /// <summary>The next water is the river's.</summary>
        public bool NextIsRiver { get; private set; }
        public bool Rising { get; private set; }
        /// <summary>Where the nearest dry ground is while the player stands in water over his hips, else null (nor right after the boats).</summary>
        public Vector3? DryGround { get; private set; }
        public float DryMetres { get; private set; }
        double dryIn;
        /// <summary>The place 0..8 the player is in, else -1.</summary>
        public int YourField { get; private set; } = -1;

        void WaterTick(double dt)
        {
            WaterView.TakeAway();
            for (int i = 0; i < fighters.Length && Ended != BayEnd.Won; i++)
                if (fighters[i] is FighterBase f && f.IsAlive && f.enabled)
                {
                    GVec3 feet = GodotSpace.ToGodot(f.transform.localPosition);
                    float level = Water.Level(Water.Region(feet.x, feet.z));
                    f.BayWade(Math.Max(0.0, level - feet.y), level, dt);
                }
            Next();
            Say(told, Clock);
            told = Clock;
            dryIn -= dt;
            if (dryIn <= 0.0)
            {
                dryIn = 0.5;
                FindDry();
            }
        }

        void Next()
        {
            double breaks = double.MaxValue, rises = double.MaxValue;
            NextPlace = -1;
            GVec3 you = GodotSpace.ToGodot(You.transform.localPosition);
            int mine = YourField = BayPlaces.FieldAt(World.Map, you.x, you.z);
            for (int i = 0; i < Water.Order.Length; i++)
            {
                int f = Water.Order[i];
                double left = Water.BreakAt(f) - Clock;
                if (left <= 0.0)
                    continue;
                if (left < breaks || (left == breaks && f == mine))
                {
                    breaks = left;
                    NextPlace = Water.Told(f) ? f : -1;
                }
            }
            foreach (double at in BayWater.STEPS)
                if (at > Clock)
                {
                    rises = at - Clock;
                    break;
                }
            NextIsRiver = rises < breaks;
            NextIn = Math.Min(Math.Min(rises, breaks), 600.0);
            Rising = BayWater.River(Clock + 1.0) > BayWater.River(Clock) + 0.001;
        }

        // what the water says, at the moment it happens: one line at a time
        void Say(double from, double to)
        {
            bool At(double t) => from < t && t <= to;
            GVec3 you = GodotSpace.ToGodot(You.transform.localPosition);
            int mine = BayPlaces.FieldAt(World.Map, you.x, you.z);
            int tells = -1, breaks = -1, tellsToo = -1;
            for (int i = 0; i < Water.Order.Length; i++)
            {
                int f = Water.Order[i];
                if (At(Water.BreakAt(f) - BayWater.WARN))
                {
                    HornAt(f);
                    if (tells >= 0)
                        tellsToo = f;
                    else
                        tells = f;
                }
                if (At(Water.BreakAt(f)) && (breaks < 0 || f == mine))
                    breaks = f;
            }
            if (tells >= 0)
            {
                bool here = mine >= 0 && (mine == tells || mine == tellsToo);
                string names = tellsToo < 0 ? NameOf(tells) : NameOf(tells) + " AND " + NameOf(tellsToo);
                Words(names, here ? "FLOODS IN 45 S: LEAVE NOW" : tellsToo < 0 ? "FLOODS IN 45 S" : "FLOOD IN 45 S", here ? Marigold : Teal, 3.4f);
            }
            else if (breaks >= 0)
            {
                bool last = Water.DryFields == 1;
                Words(last ? "THE LAST DRY PLACE: " + NameOf(Water.Order[8]) : "THE WATER IS IN " + NameOf(breaks),
                    mine == breaks ? "GET OUT" : "", mine == breaks ? Marigold : Teal, 2.6f);
            }
            else
                foreach (double at in BayWater.STEPS)
                    if (At(at - RIVER_SAID))
                    {
                        Play(WaterSounds.HORN, WaterSounds.HORN_DB - 4.0);
                        Words("THE RIVER RISES", "THE SHORE GOES UNDER", Teal, 2.6f);
                    }
        }

        void Words(string text, string sub, Color colour, float seconds)
        {
            saidUntil = Clock + seconds;
            Hud?.ShowCenter(text, seconds, colour, 56, sub);
        }

        public string NameOf(int field) => BayPlaces.Of(World.Map, field).Name;

        void HornAt(int field)
        {
            GVec2 g = BayPlaces.Gate(World.Map, field);
            if (Services.TryGet<IAudio>(out var audio))
            {
                audio.Play(WaterSounds.HORN, WaterSounds.HORN_DB - 8.0);
                audio.PlayAt(WaterSounds.HORN, new GVec3(g.x, 9f, g.y), 6.0);
            }
        }

        static void Play(string sound, double db)
        {
            if (Services.TryGet<IAudio>(out var audio))
                audio.Play(sound, db);
        }

        // the nearest point of the ways that is dry and stays so for the next half minute, as far as one knows
        void FindDry()
        {
            DryGround = null;
            GVec3 you = GodotSpace.ToGodot(You.transform.localPosition);
            if (!You.IsAlive || Clock < BayTown.BOATS_S + ASHORE_QUIET_S || Water.Depth(you) < BayWater.HIP)
                return;
            GVec3[] ways = World.Map.Ways;
            float best = float.MaxValue;
            int at = -1;
            for (int i = 0; i < ways.Length; i++)
            {
                float dx = ways[i].x - you.x, dz = ways[i].z - you.z, dy = ways[i].y - you.y, d = dx * dx + dz * dz + 4f * dy * dy;
                if (d >= best || Water.KnownDry(wayRegion[i], ways[i].y, Clock) < 30.0)
                    continue;
                best = d;
                at = i;
            }
            if (at < 0)
                return;
            DryGround = new Vector3(ways[at].x, ways[at].y, -ways[at].z);
            DryMetres = Mathf.Sqrt((ways[at].x - you.x) * (ways[at].x - you.x) + (ways[at].z - you.z) * (ways[at].z - you.z));
        }

        int[] wayRegion;

        void KnowWays()
        {
            wayRegion = new int[World.Map.Ways.Length];
            for (int i = 0; i < wayRegion.Length; i++)
                wayRegion[i] = Water.Region(World.Map.Ways[i].x, World.Map.Ways[i].z);
        }

        /// <summary>A test's: the clock stands at t, and all that was to go before is gone.</summary>
        public void ClockTo(double t)
        {
            Choosing = false;
            if (InBoats && t >= BayTown.BOATS_S)
            {
                Town.ClockTo(BayTown.BOATS_S - 0.001);
                Boats();                                         // (everybody lands first)
            }
            Town.ClockTo(t);
            told = t;
            WaterView.TakeAway();
        }
    }
}
