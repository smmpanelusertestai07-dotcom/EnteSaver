// Guns lane (new in Unity): what a player asks of a gun, worked out from the fight's own rules (Weapons.DamageAt, ZoneMult,
// PenMult, FighterRules.HitPoints, WeaponState's burst): how many hits and how long until the other one is down, from where on
// it gets weaker, how steady a burst stays, how long the reload is. Nothing here is a number of its own that a fight reads, and
// no page shows it (a gun is learnt with it in hand). Tests: Tests/Core.Rules/Combat/GunFactsTests.cs, and with real fighters
// Tests/Game/Fighters/GunFactsFightTests.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Core.Rules.Combat
{
    /// <summary>One gun's answers; For(id) keeps them once worked out.</summary>
    public sealed class GunFacts
    {
        /// <summary>The distances of the page's three columns (m); every other answer is for the first.</summary>
        public static readonly IReadOnlyList<double> DISTANCES = new[] { 10.0, 25.0, 40.0 };

        /// <summary>The five bars, in their order.</summary>
        public const int HITS = 0, TIME = 1, REACH = 2, STEADY = 3, RELOAD = 4;
        public static readonly IReadOnlyList<string> BARS = new[] { "HITS TO DOWN", "TIME TO DOWN", "REACH", "STEADY", "RELOAD" };

        /// <summary>A gun is weak at a distance where it needs this many times the hits of the first one.</summary>
        public const double WEAK = 1.5;

        /// <summary>STEADY: of so many shots of one held burst with the sight up, how many meet the chest at this distance (m).</summary>
        public const int STEADY_SHOTS = 10;
        public const double STEADY_AT = 25.0;

        /// <summary>From this kick on (degrees a shot) it is a strong one.</summary>
        public const double STRONG_KICK = 1.5;

        /// <summary>The damage line runs to here (m).</summary>
        public const double LINE_TO = 60.0;

        // where each bar is empty, and full: hits, seconds, metres, shots of STEADY_SHOTS, seconds
        static readonly double[] EMPTY = { 17.0, 2.4, 0.0, 0.0, 3.6 };
        static readonly double[] FULL = { 1.0, 0.0, 60.0, STEADY_SHOTS, 0.6 };
        const double SHORTEST = 0.04;

        public readonly WeaponDef Def;

        /// <summary>One pull of the trigger into a body behind the vest, all its pellets, at each of DISTANCES; how many of them bring a
        /// fighter down, and how long after the first of them (s).</summary>
        public readonly double[] Damage = new double[3];
        public readonly int[] Hits = new int[3];
        public readonly double[] Seconds = new double[3];

        /// <summary>The same into the head behind the helmet, at the first distance.</summary>
        public readonly double HeadDamage;
        public readonly int HeadHits;

        /// <summary>How many of STEADY_SHOTS meet the chest.</summary>
        public readonly double Steady;

        /// <summary>The bullets of a held burst that go where the first one went.</summary>
        public readonly int Straight;

        readonly string[] values = new string[5];
        readonly float[] fills = new float[5];

        static readonly Dictionary<string, GunFacts> known = new Dictionary<string, GunFacts>(StringComparer.Ordinal);

        /// <summary>The facts of gun `id` (an unknown one's are the default pick's), worked out at the first call.</summary>
        public static GunFacts For(string id)
        {
            WeaponDef d = Weapons.DefOrDefault(id);
            if (!known.TryGetValue(d.Id, out GunFacts f))
                known[d.Id] = f = new GunFacts(d);
            return f;
        }

        GunFacts(WeaponDef def)
        {
            Def = def;
            for (int i = 0; i < DISTANCES.Count; i++)
            {
                Damage[i] = DamageAt(def, "body", DISTANCES[i]);
                Hits[i] = HitsToDown(def, "body", DISTANCES[i]);
                Seconds[i] = Math.Max(Hits[i] - 1, 0) * def.Interval;
            }
            HeadDamage = DamageAt(def, "head", DISTANCES[0]);
            HeadHits = HitsToDown(def, "head", DISTANCES[0]);
            (Steady, Straight) = HeldBurst(def);
            Say(HITS, Hits[0], Int(Hits[0]));
            Say(TIME, Seconds[0], Fixed(Seconds[0], 2) + " s");
            Say(REACH, def.FalloffStart, Int((long)Math.Floor(def.FalloffStart)) + " m");
            Say(STEADY, Steady, Int((long)Math.Round(Steady, MidpointRounding.AwayFromZero)) + " / " + Int(STEADY_SHOTS));
            Say(RELOAD, def.Reload, Seconds1(def.Reload));
        }

        /// <summary>What one pull of the trigger takes from a fighter in armour, each pellet in whole points as in a fight.</summary>
        public static double DamageAt(WeaponDef d, string zone, double metres) =>
            d.Pellets * FighterRules.HitPoints(Weapons.DamageAt(d, d.Damage, metres) * Weapons.ZoneMult(d, zone, metres) * Weapons.PenMult(d, zone), zone);

        /// <summary>How many of them bring a fighter with full health down.</summary>
        public static int HitsToDown(WeaponDef d, string zone, double metres) =>
            (int)Math.Ceiling(FighterRules.MAX_HP / Math.Max(DamageAt(d, zone, metres), 1.0));

        /// <summary>Whether it is weak at DISTANCES[i].</summary>
        public bool WeakAt(int i) => Hits[i] >= WEAK * Hits[0];

        /// <summary>Whether all its pellets must hit for these numbers.</summary>
        public bool Scatters => Def.Pellets > 1;

        /// <summary>The bar's length, 0 to 1: the better the gun, the longer (fewer hits, less time, a shorter reload too).</summary>
        public float Fill(int bar) => fills[bar];

        /// <summary>The bar's own number with its unit.</summary>
        public string Value(int bar) => values[bar];

        /// <summary>The page's last line: how many bullets of a burst go straight, or for a gun that fires one by one how it kicks.</summary>
        public string LastFact => Def.Auto ? "STRAIGHT BULLETS" : "KICK";
        public string LastFactValue => Def.Auto ? Int(Straight) : Def.RecoilV >= STRONG_KICK ? "STRONG" : Def.RecoilV > 0.0 ? "LIGHT" : "NONE";

        // A burst with the trigger held for STEADY_SHOTS shots (the magazine never empty), standing still with the sight up: the
        // chance of each to meet a chest STEADY_AT away (the cone is even over its disc), and how many go out before it opens.
        static (double steady, int straight) HeldBurst(WeaponDef d)
        {
            double chest = Math.Atan(ChestRadius() / STEADY_AT) * 180.0 / Math.PI;
            var w = new WeaponState(d.Id);
            double met = 0.0;
            int straight = 0;
            for (int shot = 0; shot < STEADY_SHOTS;)
            {
                if (!w.CanFire())
                {
                    w.Tick(FighterMotion.Dt);
                    continue;
                }
                double cone = FighterRules.CurrentSpread(d, w.Bloom, true, 0.0, true, Stance.Stand);
                met += cone <= chest ? 1.0 : chest * chest / (cone * cone);
                if (w.Bloom <= 0.0 && straight == shot)
                    straight++;
                w.Ammo = d.Mag;
                w.OnFire();
                shot++;
            }
            return (met, straight);
        }

        static double ChestRadius()
        {
            foreach (HitboxDef h in FighterRules.HITBOX_DEFS)
                if (h.Key == "chest")
                    return h.Radius;
            throw new InvalidOperationException("WolfArena: no chest in FighterRules.HITBOX_DEFS");
        }

        void Say(int bar, double value, string text)
        {
            double k = (value - EMPTY[bar]) / (FULL[bar] - EMPTY[bar]);
            fills[bar] = (float)GMath.Clampf(k, SHORTEST, 1.0);
            values[bar] = text;
        }

        /// <summary>Seconds with one digit: "1.6 s".</summary>
        public static string Seconds1(double s) => Fixed(s, 1) + " s";

        static string Int(long v) => v.ToString(CultureInfo.InvariantCulture);

        /// <summary>`v` with `digits` after the point, whatever the phone's language.</summary>
        public static string Fixed(double v, int digits) => v.ToString(digits == 2 ? "0.00" : "0.0", CultureInfo.InvariantCulture);
    }
}
