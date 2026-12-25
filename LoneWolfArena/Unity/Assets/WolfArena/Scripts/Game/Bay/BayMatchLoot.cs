// Picking things up on MONSOON BAY: walking over a thing takes what the man needs (rounds, armour, kits); bots take their guns
// the same way, the player chooses his from a short list of what lies within his reach; what he puts down lies there.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Game.Bay
{
    public sealed partial class BayMatch
    {
        BayLootView lootView;
        readonly int[] list = new int[3];
        double pickIn;

        /// <summary>The guns within the player's reach, the nearest first (indices into Town.Loot.Things).</summary>
        public int ListCount { get; private set; }
        public BayItem Listed(int i) => Town.Loot.Things[list[i]];
        /// <summary>What the player took last and when: for the small line on the screen.</summary>
        public string Took { get; private set; } = "";
        public double TookAt { get; private set; } = -99.0;
        /// <summary>Where the nearest gun lies while the player has only his fists and none before him (not on HARD), else null.</summary>
        public Vector3? NearestGun { get; private set; }
        public float GunMetres { get; private set; }
        double gunIn;

        /// <summary>What the one on the screen wears: the level of his helmet (0) or of his vest (1), 0 for none.</summary>
        public int Wears(int piece)
        {
            BayMan m = Watched.Man ?? Me;
            return piece == 0 ? m.Helmet : m.Vest;
        }

        void FindGun()
        {
            NearestGun = null;
            if (!Many || Me.Level > 1 || !You.IsAlive || Over || Me.GunA != "" || Me.GunB != "" || ListCount > 0)
                return;
            GVec3 feet = GodotSpace.ToGodot(You.transform.localPosition);
            BayLoot loot = Town.Loot;
            float best = float.MaxValue;
            for (int i = 0; i < loot.Count; i++)
            {
                ref BayItem t = ref loot.Things[i];
                if (!t.There || t.Kind != BayKind.Gun || t.Ammo + t.Reserve <= 0)
                    continue;
                float d = Off(i, feet) + 4f * (t.Y - feet.y) * (t.Y - feet.y);
                if (d >= best || Water.KnownDry(Water.Region(t.X, t.Z), t.Y, Clock) < 30.0)
                    continue;
                best = d;
                NearestGun = new Vector3(t.X, t.Y, -t.Z);
                GunMetres = Mathf.Sqrt(Off(i, feet));
            }
        }

        void LootTick(double dt)
        {
            gunIn -= dt;
            if (gunIn <= 0.0)
            {
                gunIn = 0.4;
                FindGun();
            }
            pickIn -= dt;
            if (pickIn > 0.0 || !Many || InBoats)
                return;
            pickIn = 0.1;
            int n = 0;
            if (!You.IsAlive)
            {
                ListCount = 0;
                return;
            }
            GVec3 feet = GodotSpace.ToGodot(You.transform.localPosition);
            Me.At = feet;
            Town.Pick(Me);
            BayLoot loot = Town.Loot;
            for (int i = 0; i < loot.Count; i++)
            {
                if (loot.Things[i].Kind != BayKind.Gun || !loot.Within(i, feet, BayLoot.LIST))
                    continue;
                int k = n < list.Length ? n++ : list.Length;     // (behind those that are in it already)
                for (; k > 0 && Off(list[k - 1], feet) > Off(i, feet); k--)
                    if (k < list.Length)
                        list[k] = list[k - 1];
                if (k < list.Length)
                    list[k] = i;
            }
            ListCount = n;
        }

        float Off(int thing, GVec3 feet)
        {
            ref BayItem t = ref Town.Loot.Things[thing];
            return (t.X - feet.x) * (t.X - feet.x) + (t.Z - feet.z) * (t.Z - feet.z);
        }

        /// <summary>The player takes the gun `i` of his list: into an empty hand, else in place of the one he holds.</summary>
        public void TakeListed(int i)
        {
            if (i < 0 || i >= ListCount || !You.IsAlive || Over || !Town.Loot.Things[list[i]].There)
                return;
            Take(bodies[0], list[i]);
            pickIn = gunIn = 0.0;
        }

        void Take(Body b, int thing)
        {
            BayItem t = Town.Loot.Things[thing];
            if (!t.There)
                return;
            BayMan m = b.Man;
            FighterBase f = b.F;
            Town.Loot.Gone(thing);
            string what = "";
            switch (t.Kind)
            {
                case BayKind.Gun:
                {
                    int slot = SlotFor(b, t.Gun);
                    WeaponState was = f.BaySlot(slot);
                    if (BayLoot.GunWorth(was.Id) > 0)
                        Leave(m, new BayItem { Kind = BayKind.Gun, Gun = was.Id, Ammo = was.Ammo, Reserve = was.Reserve, Count = 1 });
                    f.BayGun(slot, t.Gun, t.Ammo, t.Reserve);
                    what = Weapons.DEFS[t.Gun].Name;
                    break;
                }
                case BayKind.Rounds:
                    Fill(f.BaySlot(Weapons.GUN));
                    Fill(f.BaySlot(Weapons.SIDE));
                    what = "ROUNDS";
                    break;
                case BayKind.Medkit:
                {
                    int more = Math.Min(t.Count, BayLoot.MEDKITS - f.Medkits);
                    f.BayKit(f.Medkits + more, f.Shields, f.Grenades);
                    Rest(t, more);
                    what = "MED KIT";
                    break;
                }
                case BayKind.Wall:
                {
                    int more = Math.Min(t.Count, BayLoot.WALLS - f.Shields);
                    f.BayKit(f.Medkits, f.Shields + more, f.Grenades);
                    Rest(t, more);
                    what = "SAND-BAG WALL";
                    break;
                }
                case BayKind.Grenade:
                {
                    int more = Math.Min(t.Count, BayLoot.GRENADES - f.Grenades);
                    f.BayKit(f.Medkits, f.Shields, f.Grenades + more);
                    Rest(t, more);
                    what = "GRENADE";
                    break;
                }
                case BayKind.Vest:
                    if (m.Vest > 0)
                        Leave(m, new BayItem { Kind = BayKind.Vest, Level = (byte)m.Vest, Count = 1 });
                    m.Vest = t.Level;
                    what = t.Level > 1 ? "VEST 2" : "VEST 1";
                    break;
                default:
                    if (m.Helmet > 0)
                        Leave(m, new BayItem { Kind = BayKind.Helmet, Level = (byte)m.Helmet, Count = 1 });
                    m.Helmet = t.Level;
                    what = t.Level > 1 ? "HELMET 2" : "HELMET 1";
                    break;
            }
            b.Read(m);
            if (!m.You)
                return;
            Took = what;
            TookAt = Clock;
            Play(t.Kind == BayKind.Gun ? "weapon_draw" : "ui_click", -6.0);
        }

        // two magazines more for a gun, up to what it carries
        static void Fill(WeaponState w)
        {
            if (BayLoot.GunWorth(w.Id) > 0)
                w.Reserve = Math.Min(Math.Max(w.Def.Reserve, w.Reserve), w.Reserve + 2 * w.Def.Mag);
        }

        // what he could not carry stays
        void Rest(BayItem t, int taken)
        {
            if (t.Count <= taken)
                return;
            t.Count -= taken;
            Town.Loot.Put(t);
        }

        void Leave(BayMan m, BayItem t)
        {
            GVec3 feet = GodotSpace.ToGodot(bodies[m.Index].F.transform.localPosition);
            double a = m.Yaw + Math.PI * 0.75;                   // (behind him: he does not stand on it at once)
            t.X = feet.x - (float)Math.Sin(a) * 1.1f;
            t.Y = feet.y;
            t.Z = feet.z - (float)Math.Cos(a) * 1.1f;
            Town.Loot.Put(t);
        }

        // an empty hand, the gun without a round, for a bot the worse of the two, for the player the one he holds
        static int SlotFor(Body b, string gun)
        {
            FighterBase f = b.F;
            WeaponState one = f.BaySlot(Weapons.GUN), two = f.BaySlot(Weapons.SIDE);
            int a = BayLoot.GunWorth(one.Id), c = BayLoot.GunWorth(two.Id);
            if (a == 0)
                return Weapons.GUN;
            if (c == 0)
                return Weapons.SIDE;
            if (b.Bot == null)
                return f.Current == Weapons.SIDE ? Weapons.SIDE : Weapons.GUN;
            bool dryOne = one.Ammo + one.Reserve <= 0, dryTwo = two.Ammo + two.Reserve <= 0;
            return dryOne != dryTwo ? dryOne ? Weapons.GUN : Weapons.SIDE : a <= c ? Weapons.GUN : Weapons.SIDE;
        }
    }
}
