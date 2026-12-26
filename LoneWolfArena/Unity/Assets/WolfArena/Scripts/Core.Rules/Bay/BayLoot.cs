// What lies on the ground of MONSOON BAY, engine-free: drawn from one seed by each place's share and each spot's worth (ground
// floor, upstairs, the keep), taken by who walks over it and needs it, left where it was put down.
using System;
using System.Collections.Generic;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Bay
{
    public enum BayKind : byte { Gun, Rounds, Medkit, Wall, Grenade, Vest, Helmet }

    public struct BayItem
    {
        public BayKind Kind;
        public byte Level;                   // a vest's or helmet's, 1 or 2
        public string Gun;                   // a gun's id, else null
        public int Ammo, Reserve, Count;     // in a gun, for it; how many of the other things
        public float X, Y, Z;
        public bool There;
    }

    public sealed class BayLoot
    {
        public const int MAX = 640;
        public const int MEDKITS = 3, WALLS = 3, GRENADES = 2;                    // what one man carries
        public const float REACH = 1.35f;                                         // m: walking over it
        public const float LIST = 2.2f;                                           // m: a gun stands in the list at the right
        // guns, rounds, med kits, walls, grenades, vests, helmets: the middle place, one beside it, a corner, all the river's land
        static readonly int[][] SHARE = {
            new[] { 4, 8, 4, 3, 3, 3, 3 }, new[] { 3, 6, 3, 2, 2, 2, 2 }, new[] { 2, 4, 2, 1, 1, 2, 2 }, new[] { 8, 12, 6, 0, 0, 3, 3 },
        };
        static readonly string[] PLAIN = { "smg", "ar", "sg", "m1917", "bizon" };
        static readonly string[] GOOD = { "ak", "ar", "sks", "lever", "pistol", "bizon" };
        static readonly string[] BEST = { "groza", "sniper", "kar98k", "ak" };

        /// <summary>How good the guns of a place 0..8 are: 3 the middle one, 2 one beside it, 1 a corner.</summary>
        public static int Riches(int field) => field == 4 ? 3 : field % 2 == 1 ? 2 : 1;

        public readonly BayItem[] Things = new BayItem[MAX];
        public int Count { get; private set; }
        /// <summary>One up with each change: who draws them looks again.</summary>
        public int Version { get; private set; }

        /// <summary>Nothing lies there yet: the things of a match somebody else keeps (Put, Gone).</summary>
        public BayLoot()
        {
        }

        public BayLoot(BayMap map, BayWater water, ulong seed)
        {
            var rng = new Pcg32 { Seed = seed ^ 0x9E3779B97F4A7C15UL };
            var spots = new List<BaySpot>[BayPlaces.FIELDS + 1];
            for (int i = 0; i < spots.Length; i++)
                spots[i] = new List<BaySpot>();
            foreach (BaySpot s in map.Loot)
            {
                int f = BayPlaces.FieldAt(map, s.X, s.Z);
                spots[f < 0 ? BayPlaces.FIELDS : f].Add(s);
            }
            for (int f = 0; f < spots.Length; f++)
            {
                List<BaySpot> free = spots[f];
                for (int i = free.Count - 1; i > 0; i--)
                {
                    int j = (int)(rng.Randi() % (uint)(i + 1));
                    (free[i], free[j]) = (free[j], free[i]);
                }
                int[] share = SHARE[f == BayPlaces.FIELDS ? 3 : 3 - Riches(f)];
                int keep = free.FindIndex(s => s.Worth == 3);
                if (keep >= 0)                                   // the crate on the keep: a gun of the best, its rounds beside it
                {
                    Lay(free[keep], BayKind.Gun, 3, rng);
                    Lay(free[keep], BayKind.Rounds, 3, rng, 0.7f);
                    free.RemoveAt(keep);
                }
                int next = 0;
                for (int kind = 0; kind < share.Length; kind++)
                    for (int n = 0; n < share[kind] && free.Count > 0; n++)
                    {
                        BaySpot s = free[next++ % free.Count];
                        Lay(s, (BayKind)kind, s.Worth, rng, next > free.Count ? 0.8f : 0f);
                    }
            }
        }

        void Lay(BaySpot s, BayKind kind, int worth, Pcg32 rng, float beside = 0f)
        {
            float a = (float)rng.Randf() * 6.283f;
            var t = new BayItem { Kind = kind, X = s.X + MathF.Cos(a) * beside, Y = s.Y, Z = s.Z + MathF.Sin(a) * beside, There = true, Count = 1 };
            double r = rng.Randf();
            if (kind == BayKind.Gun)
            {
                string[] of = worth >= 3 ? BEST : worth == 2 || r < 0.25 ? GOOD : PLAIN;
                t.Gun = of[(int)(rng.Randi() % (uint)of.Length)];
                WeaponDef d = Weapons.DEFS[t.Gun];
                t.Ammo = d.Mag;
                t.Reserve = d.Mag;
            }
            else if (kind == BayKind.Vest || kind == BayKind.Helmet)
                t.Level = (byte)(worth >= 3 || (worth == 2 && r < 0.6) || r < 0.2 ? 2 : 1);
            Put(t);
        }

        /// <summary>Lays a thing down; its number, or -1 when there is no room for one more.</summary>
        public int Put(BayItem t)
        {
            t.There = true;
            int at = -1;
            for (int i = 0; i < Count && at < 0; i++)
                if (!Things[i].There)
                    at = i;
            if (at < 0)
            {
                if (Count >= MAX)
                    return -1;
                at = Count++;
            }
            Things[at] = t;
            Version++;
            return at;
        }

        public void Gone(int i)
        {
            Things[i].There = false;
            Version++;
        }

        public bool Within(int i, GVec3 feet, float reach)
        {
            float dx = Things[i].X - feet.x, dz = Things[i].Z - feet.z, dy = Things[i].Y - feet.y;
            return Things[i].There && dy > -1.4f && dy < 1.4f && dx * dx + dz * dz < reach * reach;
        }

        /// <summary>How good a gun is to have, 0 (fists) to 3.</summary>
        public static int GunWorth(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "fists")
                return 0;
            return Array.IndexOf(BEST, id) >= 0 ? 3 : Array.IndexOf(GOOD, id) >= 0 ? 2 : 1;
        }

        /// <summary>The share of a hit a vest and a helmet of each level keep off (none, 1, 2: the hall's own).</summary>
        public static readonly double[] VEST = { 0.0, 0.18, Weapons.VEST_REDUCTION }, HELMET = { 0.0, 0.24, Weapons.HELMET_REDUCTION };

        /// <summary>What is left of a hit on a man.</summary>
        public static double Armour(BayMan m, bool head) => 1.0 - (head ? HELMET[m.Helmet] : VEST[m.Vest]);
    }
}
