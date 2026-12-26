// GUN COUNTER in an online match: the counter's page (UI.Hud's HudShop) sees this view as its IShopTable. The room decides
// every order and tells each team its own counter (SHOP 0x8c); an order is shown at once by the same rules the room has
// (Core.Rules/Shop), and the room's next word, or its refusal, puts it right. The Godot game has no such mode.
using System;
using WolfArena.Core.Rules.Shop;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    public sealed partial class OnlineArenaView : IShopTable
    {
        ShopCounter shop;                       // this phone's own team; null: no word of a counter yet
        int shopMine;                           // this player's line as the room told it last, in one number
        Action onShop;

        /// The room's first word of a counter: the app hangs its page over the HUD (NetarenaHooks).
        public Action CounterCame { get; set; }

        /// The room has a counter before every round (WELCOME's gun mode).
        bool HasCounter
        {
            get
            {
                MatchView v = View;
                return v != null && v.HasWelcome && v.Welcome.GunMode == (byte)GunMode.Counter;
            }
        }

        public ShopCounter Shop => shop;
        public bool ShopOpen => shop != null && shop.Open && phase == MatchPhase.Prep && !covered && HasCounter;
        public double ShopLeft => View != null ? Math.Max(View.PhaseLeftS(RoomTick()), 0.0) : 0.0;
        public int ShopYes { get; private set; }
        public int ShopNo { get; private set; }
        public int ShopMe => View != null ? View.Slot : -1;
        public int ShopRound => round;
        public string ShopName(int slot) => View != null ? View.NameOf(slot) : "";

        public void ShopOrder(int code)
        {
            MatchClient c = Client;
            if (c != null && ShopOpen && c.Socket.SendPick((byte)code))
                shop.Order(ShopMe, code);
        }

        // the counter as the room has it now
        void TellShop()
        {
            MatchView v = View;
            if (v == null || v.Shop.Count == 0)
                return;
            bool first = shop == null;
            shop ??= CounterOf(v);
            shop.Told((v.Shop.Flags & 1) != 0);
            for (int i = 0; i < v.Shop.Count; i++)
            {
                ref readonly MatchShopMan t = ref v.Shop.Men[i];
                ShopMan m = shop.Man(t.Slot);
                if (m == null)
                    continue;
                m.Points = t.Points;
                m.Gun = t.Gun;
                m.GunOld = t.GunOld;
                m.GunPaid = t.GunPaid;
                m.Vest = t.Vest & 3;
                m.VestOld = t.Vest >> 2;
                m.VestPaid = t.VestPaid;
                m.Helmet = (t.Flags & ShopFlags.Helmet) != 0;
                m.HelmetPaid = (t.Flags & ShopFlags.HelmetPaid) != 0 ? ShopRules.ItemPrice(ShopRules.HELMET) : 0;
                m.Bags = (t.Flags & ShopFlags.Bags) != 0;
                m.Frag = (t.Flags & ShopFlags.Frag) != 0;
                m.Kits = (t.Flags & ShopFlags.Kits) != 0;
                m.Laid = (t.Flags & ShopFlags.Laid) != 0;
                m.Ready = (t.Flags & ShopFlags.Ready) != 0;
                m.Left = (t.Flags & ShopFlags.Left) != 0;
                if (t.Slot != v.Slot)
                    continue;
                int mine = HashCode.Combine(t.Points, t.Gun, t.GunPaid, t.Vest, t.VestPaid, t.Flags);
                if (mine != shopMine)
                {
                    shopMine = mine;
                    ShopYes++;                  // (another line than before: what he asked for is his)
                }
                m.GotRound = v.Shop.GotRound;
                m.GotKills = v.Shop.GotKills;
            }
            if (first)
                CounterCame?.Invoke();
        }

        static ShopCounter CounterOf(MatchView v)
        {
            int slots = 0;
            for (int i = 0; i < v.Shop.Count; i++)
                slots = Math.Max(slots, v.Shop.Men[i].Slot + 1);
            var teams = new int[slots];
            for (int s = 0; s < slots; s++)
                teams[s] = -1;
            for (int i = 0; i < v.Shop.Count; i++)
                teams[v.Shop.Men[i].Slot] = v.Welcome.Team;
            return new ShopCounter(teams);
        }

        // an order the room did not take: the counter is as it last told it
        bool ShopRefused()
        {
            if (!HasCounter)
                return false;
            ShopNo++;
            TellShop();
            return true;
        }
    }
}
