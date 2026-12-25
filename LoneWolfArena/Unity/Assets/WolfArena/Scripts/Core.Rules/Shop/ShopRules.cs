// GUN COUNTER: four against four with a counter before every round. The same rules stand in the match server's
// server/match/src/core/shop.js; both are held by Goldens/Rules/gun_counter.json (server/match/test/make_shop_golden.mjs).
// The Godot game has no such mode. The rules in five lines:
//  1 round 1: everybody has the pistol WREN 9 and 500 POINTS;
//  2 a won round gives 2,000, a lost one 1,900 and 300 more for each loss in a row (2,800 at most), a kill 200; nobody has
//    more than 9,000 (server/match/load/shop_tune.mjs plays how these carry a match);
//  3 the counter is open for the first 12 s of a round, at the start place; what one bought in this round can be given back
//    until it closes;
//  4 who is still in the round when it ends keeps his gun, vest and helmet; bags, grenade and med kits are of one round;
//  5 in the last round everybody has 9,000.
// POINTS are of this match alone: nothing brings them in, nothing takes them out.
using System;
using System.Collections.Generic;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.Core.Rules.Shop
{
    /// The amounts, the prices and the orders (a gun is its number in Weapons.PICKABLE, as on the wire).
    public static class ShopRules
    {
        public const int START = 500, WIN = 2000, LOSS = 1900, LOSS_STEP = 300, LOSS_MOST = 2800, KILL = 200, MOST = 9000;
        /// The counter's time (s): the prep of a round of this mode.
        public const double BUY_S = 12.0;
        /// First to this many rounds.
        public const int ROUNDS = 4;
        /// The share of a hit the light vest stops (the full one: Weapons.VEST_REDUCTION, as in every other mode).
        public const double VEST_LIGHT = 0.2;
        /// No gun but the WREN 9.
        public const int NO_GUN = 255;

        // an order: below 64 a gun's number, then the rest; + BACK: give it back
        public const int VEST = 64, VEST_FULL = 65, HELMET = 66, BAGS = 67, FRAG = 68, KITS = 69, LAY = 96, TAKE = 100,
            READY = 120, BACK = 128;

        /// What gun `g` costs; 0: it is not on the counter. A gun without a line of its own costs what its class does.
        public static int GunPrice(int g)
        {
            if (g < 0 || g >= Weapons.PICKABLE.Count)
                return 0;
            switch (Weapons.PICKABLE[g])
            {
                case "pistol": return 500;
                case "m1917": return 700;
                case "smg": return 1100;
                case "bizon": return 1400;
                case "lever": case "sg": return 1300;
                case "ar": return 1800;
                case "ak": return 2000;
                case "groza": return 2300;
                case "sks": return 2200;
                case "kar98k": return 2400;
                case "sniper": return 2600;
            }
            switch (Weapons.Def(Weapons.PICKABLE[g]).Class)
            {
                case "PISTOL": return 500;
                case "SMG": case "SG": return 1300;
                case "DMR": return 2200;
                case "SNIPER": return 2600;
                case "LMG": case "MG": return 2500;
            }
            return 2000;
        }

        /// What an item costs (VEST .. KITS); 0: no such item.
        public static int ItemPrice(int code)
        {
            switch (code)
            {
                case VEST: return 600;
                case VEST_FULL: return 1200;
                case HELMET: return 500;
                case BAGS: return 300;
                case FRAG: return 400;
                case KITS: return 200;
            }
            return 0;
        }

        public static int VestPrice(int level) => level >= 2 ? 1200 : level == 1 ? 600 : 0;

        /// The share of a hit a vest of this level stops (0 none, 1 light, 2 full), and a helmet.
        public static double VestStops(int level) => level >= 2 ? Weapons.VEST_REDUCTION : level == 1 ? VEST_LIGHT : 0.0;
        public static double HelmetStops(bool on) => on ? Weapons.HELMET_REDUCTION : 0.0;

        /// Weapons.PenMult for one whose vest and helmet stop these shares (level 2's: the same number, bit for bit).
        public static double PenMult(WeaponDef def, string zone, double vest, double helmet)
        {
            bool head = string.Equals(zone, "head", StringComparison.Ordinal);
            if (head ? helmet == Weapons.HELMET_REDUCTION : vest == Weapons.VEST_REDUCTION)
                return Weapons.PenMult(def, zone);
            double pen = GMath.Clampf(def.Pen, 0.0, 1.0);
            if (pen <= 0.0 || zone == "zone" || zone == "fall")
                return 1.0;
            double r = head ? helmet : vest;
            return (1.0 - r * (1.0 - pen)) / GMath.Maxf(1.0 - r, 0.01);
        }

        /// What a blast (GrenadeRules.BlastAt: worked out for the level 2 vest) takes more or less from one with this vest.
        public static double BlastMult(double vest) => vest == Weapons.VEST_REDUCTION ? 1.0
            : (1.0 - Weapons.VEST_EXPLOSION * vest / Weapons.VEST_REDUCTION) / (1.0 - vest) / Weapons.BlastMult();

        /// What the k-th loss in a row gives (1: the first).
        public static int LossPoints(int k) => Math.Min(LOSS + LOSS_STEP * Math.Max(k - 1, 0), LOSS_MOST);

        /// Round r is the last one there can be: both sides one short of `goal`, or no round after it.
        public static bool LastRound(int r, int score0, int score1, int goal) =>
            r > 1 && (r >= 2 * goal - 1 || (score0 == goal - 1 && score1 == goal - 1));

        public static int Cut(int n) => Math.Min(Math.Max(n, 0), MOST);
    }

    /// One man at the counter.
    public sealed class ShopMan
    {
        public int Slot, Team;
        public int Points = ShopRules.START;
        public int Gun = ShopRules.NO_GUN, GunOld = ShopRules.NO_GUN, GunPaid;
        public int Vest, VestOld, VestPaid;
        public bool Helmet;
        public int HelmetPaid;
        public bool Bags, Frag, Kits;
        /// His gun lies on the counter for a mate; he has said READY; he left the match.
        public bool Laid, Ready, Left;
        public int Kills;
        /// What the round before brought him: the round itself, and his kills.
        public int GotRound, GotKills;

        /// The gun in his hand can still be given back.
        public bool GunIsNew => GunPaid > 0;
    }

    /// The counter of one match: who has what, and every order. Nothing here is allocated after the match began.
    public sealed class ShopCounter
    {
        readonly ShopMan[] men;             // by slot (null: nobody)
        readonly int[] lost;                // losses in a row, by team

        public bool Open { get; private set; }
        /// This round everybody has the most.
        public bool Full { get; private set; }

        /// `teams`: each slot's team (-1: nobody has it).
        public ShopCounter(IReadOnlyList<int> teams)
        {
            men = new ShopMan[teams.Count];
            lost = new int[2];
            for (int s = 0; s < men.Length; s++)
                if (teams[s] >= 0)
                    men[s] = new ShopMan { Slot = s, Team = teams[s] };
        }

        public int Slots => men.Length;
        public ShopMan Man(int slot) => slot >= 0 && slot < men.Length ? men[slot] : null;
        public int LostInARow(int team) => lost[team];

        /// The counter opens for round r (its score so far, the rounds to win).
        public void Begin(int r, int score0, int score1, int goal)
        {
            Open = true;
            Full = ShopRules.LastRound(r, score0, score1, goal);
            foreach (ShopMan m in men)
            {
                if (m == null)
                    continue;
                Settle(m);
                m.Bags = m.Frag = m.Kits = false;
                m.Ready = false;
                m.Kills = 0;
                if (Full)
                    m.Points = ShopRules.MOST;
            }
        }

        /// An online match's counter: the room has told how it stands (the men's numbers are the room's, set by who read them).
        public void Told(bool full)
        {
            Open = true;
            Full = full;
        }

        /// The fight begins: nothing is bought or given back any more.
        public void Close()
        {
            Open = false;
            foreach (ShopMan m in men)
                if (m != null)
                    Settle(m);
        }

        // what was bought is his; a gun that lay there for a mate and that nobody took is his again
        static void Settle(ShopMan m)
        {
            m.GunOld = m.Gun;
            m.GunPaid = 0;
            m.VestOld = m.Vest;
            m.VestPaid = 0;
            m.HelmetPaid = 0;
            m.Laid = false;
        }

        /// One order of `slot` (ShopRules' codes). True: done, or it was so already.
        public bool Order(int slot, int code)
        {
            ShopMan m = Man(slot);
            if (m == null || m.Left || !Open)
                return false;
            bool back = code >= ShopRules.BACK;
            int c = back ? code - ShopRules.BACK : code;
            if (c == ShopRules.READY)
            {
                m.Ready = !back;
                return true;
            }
            if (c == ShopRules.LAY)
            {
                if (!back && m.Gun == ShopRules.NO_GUN)
                    return false;
                m.Laid = !back;
                return true;
            }
            if (c >= ShopRules.TAKE && c < ShopRules.READY)
                return !back && Take(m, Man(c - ShopRules.TAKE));
            if (c < ShopRules.VEST)
                return back ? GunBack(m, c) : BuyGun(m, c);
            if (c == ShopRules.VEST || c == ShopRules.VEST_FULL)
                return back ? VestBack(m, c - ShopRules.VEST + 1) : BuyVest(m, c - ShopRules.VEST + 1);
            int p = ShopRules.ItemPrice(c);
            if (p == 0)
                return false;
            if (c == ShopRules.HELMET)
                return back ? HelmetBack(m, p) : BuyHelmet(m, p);
            bool has = c == ShopRules.BAGS ? m.Bags : c == ShopRules.FRAG ? m.Frag : m.Kits;
            if (has == !back)
                return true;
            if (!back && m.Points < p)
                return false;
            m.Points = ShopRules.Cut(m.Points + (back ? p : -p));
            if (c == ShopRules.BAGS)
                m.Bags = !back;
            else if (c == ShopRules.FRAG)
                m.Frag = !back;
            else
                m.Kits = !back;
            return true;
        }

        static bool BuyHelmet(ShopMan m, int p)
        {
            if (m.Helmet)
                return true;
            if (m.Points < p)
                return false;
            m.Points -= p;
            m.Helmet = true;
            m.HelmetPaid = p;
            return true;
        }

        static bool HelmetBack(ShopMan m, int p)
        {
            if (m.HelmetPaid > 0)
            {
                m.Points = ShopRules.Cut(m.Points + p);
                m.Helmet = false;
                m.HelmetPaid = 0;
            }
            return true;
        }

        // another gun for the one bought just now: that one goes back first
        static bool BuyGun(ShopMan m, int g)
        {
            int p = ShopRules.GunPrice(g);
            if (p == 0)
                return false;
            if (m.Gun == g)
                return true;
            if (g == m.GunOld && m.GunPaid > 0)
                return GunBack(m, m.Gun);               // (the gun he came with)
            if (m.Points + m.GunPaid < p)
                return false;
            m.Points += m.GunPaid - p;
            m.Gun = g;
            m.GunPaid = p;
            m.Laid = false;
            return true;
        }

        static bool GunBack(ShopMan m, int g)
        {
            if (m.Gun != g || m.GunPaid == 0)
                return m.Gun != g;
            m.Points = ShopRules.Cut(m.Points + m.GunPaid);
            m.Gun = m.GunOld;
            m.GunPaid = 0;
            m.Laid = false;
            return true;
        }

        // the full vest over the light one costs what is between them
        static bool BuyVest(ShopMan m, int level)
        {
            if (m.Vest == level)
                return true;
            if (m.VestOld >= level)
                return m.VestPaid > 0 && VestBack(m, m.Vest);
            int p = ShopRules.VestPrice(level) - ShopRules.VestPrice(m.VestOld);
            if (m.Points + m.VestPaid < p)
                return false;
            m.Points += m.VestPaid - p;
            m.Vest = level;
            m.VestPaid = p;
            return true;
        }

        static bool VestBack(ShopMan m, int level)
        {
            if (m.Vest != level || m.VestPaid == 0)
                return m.Vest != level;
            m.Points = ShopRules.Cut(m.Points + m.VestPaid);
            m.Vest = m.VestOld;
            m.VestPaid = 0;
            return true;
        }

        // a mate's gun that lies on the counter: it is mine, and he has what he had before it, else what I had
        static bool Take(ShopMan m, ShopMan from)
        {
            if (from == null || from == m || from.Team != m.Team || from.Left || !from.Laid || from.Gun == ShopRules.NO_GUN)
                return false;
            if (m.GunPaid > 0)
            {
                m.Points = ShopRules.Cut(m.Points + m.GunPaid);
                m.Gun = m.GunOld;
                m.GunPaid = 0;
            }
            int mine = m.Gun;
            m.Gun = m.GunOld = from.Gun;
            m.Laid = false;
            from.Gun = from.GunPaid > 0 && from.GunOld != ShopRules.NO_GUN ? from.GunOld : mine;
            from.GunOld = from.Gun;
            from.GunPaid = 0;
            from.Laid = false;
            return true;
        }

        public void Kill(int slot)
        {
            ShopMan m = Man(slot);
            if (m != null)
                m.Kills++;
        }

        public void Leave(int slot)
        {
            ShopMan m = Man(slot);
            if (m == null)
                return;
            m.Left = true;
            m.Laid = false;
        }

        /// Everybody who is still here has said READY.
        public bool AllReady()
        {
            foreach (ShopMan m in men)
                if (m != null && !m.Left && !m.Ready)
                    return false;
            return true;
        }

        /// The round is over: `won` the team that won it (-1: nobody), standing[slot]: still in it at its end.
        public void Over(int won, IReadOnlyList<bool> standing)
        {
            if (won >= 0)
                for (int t = 0; t < lost.Length; t++)
                    lost[t] = t == won ? 0 : lost[t] + 1;
            foreach (ShopMan m in men)
            {
                if (m == null)
                    continue;
                m.GotRound = m.Team == won ? ShopRules.WIN : won < 0 ? ShopRules.LOSS : ShopRules.LossPoints(lost[m.Team]);
                m.GotKills = m.Kills * ShopRules.KILL;
                m.Points = ShopRules.Cut(m.Points + m.GotRound + m.GotKills);
                if (standing[m.Slot])
                    continue;
                m.Gun = ShopRules.NO_GUN;
                m.Vest = 0;
                m.Helmet = false;
            }
        }
    }
}
