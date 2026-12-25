// GUN COUNTER: how a bot buys (server/match/src/core/shop.js has the same for the scripted teams of its tests; both are held
// by Goldens/Rules/gun_counter.json). A team does one thing together: SAVE a round, buy HALF, or buy it FULL.
using System;
using System.Collections.Generic;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Shop
{
    public static class ShopPlans
    {
        public const int SAVE = 0, HALF = 1, FULL = 2;
        /// The team's middle purse for a rifle, the light vest and the helmet; for an SMG or a shotgun, the light vest and
        /// more (below it one round is saved).
        public const int FULL_AT = 2900, HALF_AT = 2300;

        static readonly string[] HalfGuns = { "smg", "bizon", "lever", "sg" };
        static readonly string[] FullGuns = { "ak", "groza", "ar", "sks", "sniper", "kar98k" };
        static readonly string[] LastGuns = { "m1917", "pistol" };

        /// What a team does this round: its men's points, the round, whether a loss now ends the match.
        public static int TeamPlan(IReadOnlyList<int> points, int r, bool mustWin)
        {
            if (mustWin)
                return FULL;
            if (r <= 1)
                return HALF;
            int sum = 0;
            for (int i = 0; i < points.Count; i++)
                sum += points[i];
            int mid = sum / Math.Max(points.Count, 1);
            return mid >= FULL_AT ? FULL : mid >= HALF_AT ? HALF : SAVE;
        }

        /// Fills `list` with the orders of one man under `plan`, in their order; roll 0..999: his own taste.
        public static void Shopping(ShopMan m, int plan, int roll, List<int> list)
        {
            list.Clear();
            int left = m.Points, gun = m.Gun;
            int worth = gun == ShopRules.NO_GUN ? 0 : ShopRules.GunPrice(gun);

            bool Buy(int code, int p)
            {
                if (left < p)
                    return false;
                left -= p;
                list.Add(code);
                return true;
            }

            bool PickGun(string[] ids, int keep, int taste)
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    int g = Number(ids[(taste + i) % ids.Length]);
                    int p = ShopRules.GunPrice(g);
                    if (p > worth && left - keep >= p)
                    {
                        Buy(g, p);
                        gun = g;
                        return true;
                    }
                }
                return false;
            }

            if (plan == SAVE)
            {
                if (gun == ShopRules.NO_GUN && left >= 1000)
                    Buy(Number("pistol"), 500);
                return;
            }
            if (plan == HALF)
            {
                if (left <= ShopRules.START)            // the first round: a better pistol, a helmet, or things to throw
                {
                    int k = roll % 4;
                    if (k == 0)
                        Buy(Number("pistol"), 500);
                    else if (k == 1)
                    {
                        if (!m.Helmet)
                            Buy(ShopRules.HELMET, 500);
                    }
                    else if (k == 2)
                        Buy(ShopRules.FRAG, 400);
                    else
                    {
                        Buy(ShopRules.BAGS, 300);
                        Buy(ShopRules.KITS, 200);
                    }
                    return;
                }
                if (worth < 1100 && !PickGun(HalfGuns, m.Vest > 0 ? 0 : 600, roll))
                    PickGun(HalfGuns, 0, roll);
                if (m.Vest == 0)
                    Buy(ShopRules.VEST, 600);
                if (left >= 700)
                    Buy(ShopRules.KITS, 200);
                return;
            }
            if (worth < 1800 && !PickGun(FullGuns, 1100, roll) && !PickGun(FullGuns, 0, roll)
                && !(worth < 1100 && PickGun(HalfGuns, 0, roll)) && gun == ShopRules.NO_GUN)
                PickGun(LastGuns, 0, roll);
            if (m.Vest < 2)
            {
                int have = ShopRules.VestPrice(m.Vest);
                if (left >= 1200 - have + (m.Helmet ? 0 : 500))
                    Buy(ShopRules.VEST_FULL, 1200 - have);
                else if (m.Vest == 0)
                    Buy(ShopRules.VEST, 600);
            }
            if (!m.Helmet)
                Buy(ShopRules.HELMET, 500);
            Buy(ShopRules.KITS, 200);
            if (roll % 2 == 0)
            {
                Buy(ShopRules.FRAG, 400);
                Buy(ShopRules.BAGS, 300);
            }
            else
            {
                Buy(ShopRules.BAGS, 300);
                Buy(ShopRules.FRAG, 400);
            }
        }

        /// A gun's number (its place in Weapons.PICKABLE), -1: none.
        public static int Number(string id)
        {
            for (int i = 0; i < Weapons.PICKABLE.Count; i++)
                if (string.Equals(Weapons.PICKABLE[i], id, StringComparison.Ordinal))
                    return i;
            return -1;
        }
    }
}
