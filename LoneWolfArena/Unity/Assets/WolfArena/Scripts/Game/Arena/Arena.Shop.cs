// GUN COUNTER in the team arena (Core.Rules/Shop has the rules): the match dictionary's "shop" opens a counter before every
// round, in the place of the pick. This file keeps the counter's clock, puts what was bought on the fighters, lets the bots
// buy, and hands each round's end to the rules. The page itself is UI.Hud's HudShop, which sees an IShopTable: this arena,
// or an online match. The Godot game has no such mode.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Shop;

namespace WolfArena.Game
{
    /// <summary>What the counter's page shows and asks for.</summary>
    public interface IShopTable
    {
        /// <summary>The counter is open now for this phone's player.</summary>
        bool ShopOpen { get; }
        /// <summary>Seconds until it closes.</summary>
        double ShopLeft { get; }
        /// <summary>Who has what (online: this phone's own team); null when the match has no counter.</summary>
        ShopCounter Shop { get; }
        int ShopMe { get; }
        int ShopRound { get; }
        /// <summary>One order of this player (ShopRules' codes).</summary>
        void ShopOrder(int code);
        /// <summary>How many of his orders were taken so far, and how many refused (online: by the room, a moment later).</summary>
        int ShopYes { get; }
        int ShopNo { get; }
        string ShopName(int slot);
    }

    public sealed partial class Arena : IShopTable
    {
        /// <summary>What a match with a counter is called.</summary>
        public const string COUNTER_NAME = "GUN COUNTER";
        /// <summary>Everybody has said READY: the fight begins this long after (s).</summary>
        public const double SHOP_READY_S = 3.0;
        const double SHOP_LIES_S = 1.0;

        ShopCounter shop;
        double[] shopAt = new double[0];            // bot slot -> s until it buys (below 0: it has)
        int[] shopRoll = new int[0];                // ... and its taste this round
        bool[] shopStands = new bool[0];
        double shopLies;                            // this player's gun lies there for a mate (s)
        readonly int[] shopPlan = new int[2];
        readonly List<int> shopList = new List<int>(16);
        readonly List<int> shopPurses = new List<int>(4);

        public ShopCounter Shop => shop;
        public bool ShopOpen => shop != null && shop.Open && Phase == ArenaPhase.Prep;
        public double ShopLeft => ShopOpen ? Math.Max(PrepLeft, 0.0) : 0.0;
        public int ShopYes { get; private set; }
        public int ShopNo => 0;                     // (an order this counter does not take is not asked for: HudShop)
        public int ShopMe => MySlot;
        public int ShopRound => RoundIndex;
        public string ShopName(int slot) => NameOf(SlotFighter(slot));

        // the match has a counter: everybody's place at it (the rounds to win: the room's own, else the mode's)
        void ShopSetup(GDict match)
        {
            shop = null;
            if (!GV.Truthy(match.Get("shop", false)))
                return;
            var teams = new int[teamSlots.Count];
            for (int s = 0; s < teams.Length; s++)
                teams[s] = teamSlots[s] != null ? teamSlots[s].Team : -1;
            shop = new ShopCounter(teams);
            shopAt = new double[teams.Length];
            shopRoll = new int[teams.Length];
            shopStands = new bool[teams.Length];
            ModeName = COUNTER_NAME;
        }

        // the prep of a round with a counter: 12 s, everybody with what he kept, no bags, grenade or med kits
        bool ShopPrep()
        {
            if (shop == null)
                return false;
            PrepLeft = ShopRules.BUY_S;
            PickNote = "SPEND YOUR POINTS";
            ClearPickTimers();
            shop.Begin(RoundIndex, teamScore[0], teamScore[1], RoundsToWin);
            for (int t = 0; t < 2; t++)
            {
                shopPurses.Clear();
                for (int i = 0; i < teamMembers[t].Count; i++)
                    shopPurses.Add(shop.Man(teamMembers[t][i].Slot).Points);
                shopPlan[t] = ShopPlans.TeamPlan(shopPurses, RoundIndex, shop.Full || teamScore[1 - t] == RoundsToWin - 1);
            }
            for (int i = 0; i < teamFighters.Count; i++)
            {
                FighterBase f = teamFighters[i];
                ShopDress(f, true);
                bool bot = f is Bot && RunsHere(f);
                shopAt[f.Slot] = bot ? Rng.RandfRange(1.2, 5.0) : -1.0;
                shopRoll[f.Slot] = bot ? (int)(Rng.Randi() % 1000u) : 0;
            }
            return true;
        }

        // what the counter's book says of him, on the fighter: the gun (none: the WREN 9 in its place), the armour, the things
        void ShopDress(FighterBase f, bool gunToo)
        {
            ShopMan m = shop.Man(f.Slot);
            string gun = m.Gun == ShopRules.NO_GUN ? Weapons.SIDEARM : Weapons.PICKABLE[m.Gun];
            if (gunToo || f.Gun().Id != gun)
                f.SetLoadout(gun);
            f.SetArmor(ShopRules.VestStops(m.Vest), ShopRules.HelmetStops(m.Helmet));
            f.SetShields(m.Bags ? FighterRules.START_SHIELDS : 0);
            f.SetGrenades(m.Frag ? FighterRules.START_GRENADES : 0);
            f.SetMedkits(m.Kits ? FighterRules.START_MEDKITS : 0);
        }

        /// <summary>One order of this phone's player at the counter.</summary>
        public void ShopOrder(int code)
        {
            if (ShopOpen && ShopOrderOf(Player, code))
                ShopYes++;
        }

        bool ShopOrderOf(FighterBase f, int code)
        {
            if (!shop.Order(f.Slot, code))
                return false;
            ShopDress(f, false);
            if (code >= ShopRules.TAKE && code < ShopRules.READY)       // a mate's gun: he stands without it, a bot buys again
            {
                FighterBase from = SlotFighter(code - ShopRules.TAKE);
                ShopDress(from, false);
                if (from is Bot)
                    ShopBuys(from);
            }
            if (shop.AllReady())
                PrepLeft = Math.Min(PrepLeft, SHOP_READY_S);
            return true;
        }

        // the bots at the counter, each at its own moment
        void ShopTick(double delta)
        {
            if (shop == null || !shop.Open)
                return;
            for (int s = 0; s < shopAt.Length; s++)
            {
                if (shopAt[s] < 0.0)
                    continue;
                shopAt[s] -= delta;
                if (shopAt[s] < 0.0)
                    ShopBuys(SlotFighter(s));
            }
            // this player's gun lies there for a mate: a second later the bot with the least in its hands takes it
            shopLies = shop.Man(MySlot).Laid ? shopLies + delta : 0.0;
            if (shopLies < SHOP_LIES_S)
                return;
            shopLies = 0.0;
            int least = -1, worth = ShopRules.GunPrice(shop.Man(MySlot).Gun);
            for (int i = 0; i < teamMembers[MyTeam].Count; i++)
            {
                FighterBase f = teamMembers[MyTeam][i];
                int g = shop.Man(f.Slot).Gun, p = g == ShopRules.NO_GUN ? 0 : ShopRules.GunPrice(g);
                if (f is Bot && !Referee.Left.Contains(f.Slot) && p < worth)
                {
                    worth = p;
                    least = f.Slot;
                }
            }
            if (least < 0)
                return;
            ShopOrderOf(SlotFighter(least), ShopRules.TAKE + MySlot);
        }

        // a bot buys as its team's plan says; one with much left lays its gun down for a man of its team who has none
        void ShopBuys(FighterBase f)
        {
            shopAt[f.Slot] = -1.0;
            ShopMan m = shop.Man(f.Slot);
            ShopPlans.Shopping(m, shopPlan[f.Team], shopRoll[f.Slot], shopList);
            for (int i = 0; i < shopList.Count; i++)
                shop.Order(f.Slot, shopList[i]);
            ShopDress(f, false);
            if (f.Team == MyTeam && m.Gun != ShopRules.NO_GUN && m.Points >= ShopRules.GunPrice(m.Gun)
                && shop.Man(MySlot).Gun == ShopRules.NO_GUN)
                shop.Order(f.Slot, ShopRules.LAY);
            ShopOrderOf(f, ShopRules.READY);
        }

        // the counter closes and the fight begins: who has not bought buys now (bots), and every gun of this round is known
        void ShopClose()
        {
            if (shop == null)
                return;
            for (int s = 0; s < shopAt.Length; s++)
                if (shopAt[s] >= 0.0)
                    ShopBuys(SlotFighter(s));
            shop.Close();
            for (int i = 0; i < teamFighters.Count; i++)
            {
                FighterBase f = teamFighters[i];
                ShopDress(f, false);
                teamPicked[f.Slot] = f.Gun().Id;
            }
            PickedWeapon = Player.Gun().Id;
        }

        // the round's end: the points of both teams; who is out has lost his gun, vest and helmet
        void ShopRoundOver(int winTeam)
        {
            if (shop == null)
                return;
            for (int s = 0; s < shopStands.Length; s++)
                shopStands[s] = teamSlots[s] != null && Referee.Status.TryGetValue(s, out long st) && st != TeamReferee.OUT;
            shop.Over(winTeam, shopStands);
        }
    }
}
