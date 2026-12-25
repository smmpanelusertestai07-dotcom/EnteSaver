// GUN COUNTER's page over the match: four columns of big cards (the guns, then what one wears and throws), what I
// have, my POINTS large, my mates below, READY. One tap buys, a second one gives back, until the time is over. It shows an
// IShopTable (the offline arena, an online match) and only asks: every order is decided there. The page is drawn again when
// something on it changed, its clock alone every tenth of a second; nothing is allocated for either.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Shop;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed class HudShop : ITouchHandler
    {
        struct Card
        {
            public Rect Box;
            public int Code;
            public string Icon, Name, Note, Short;      // Short: a gun's note on a narrow card
            public bool Gun;
        }

        const float H = 720f;                       // the page is laid out for a screen this high
        const float SIDE = 40f, TOP = 100f, FOOT = 104f, GAP = 12f, HEAD = 26f, CUT = 12f;
        const float WIDER = 1.25f;                  // the fourth column (two cards side by side) against a column of guns
        static readonly int[] GunOrder = MakeGunOrder();
        static readonly int Rows = (GunOrder.Length + 2) / 3;       // of guns, in three columns
        static readonly string[] Heads = { "PISTOLS, SMGS", "SHOTGUNS, RIFLES", "RIFLES, SNIPERS", "ARMOUR AND THINGS" };
        static readonly string[] Numbers = new string[ShopRules.MOST / 100 + 1];
        static readonly string[] Seconds = new string[61];

        readonly HUD hud;
        readonly IShopTable table;
        readonly Canvas2D page, clock, small;
        readonly Card[] cards;
        readonly Vector2[] plate = new Vector2[5], edge = new Vector2[6];
        readonly Rect[] mates = new Rect[4];
        readonly int[] mateSlot = new int[4];
        readonly string[] mateName = new string[4];
        Rect ready, lay, hide;
        Vector2 laidFor;                            // the size the cards stand for,
        GVec2 laidIn;                               // and the screen's camera cutout they stand clear of
        float left;                                 // where the page's writing begins
        int shown = -1, hot = -1, roundOf = -1;
        float poorUntil;                            // the points blink: too dear
        float hints;                                // the time of the match's hints under the page (HUD.TipsTime)
        int yes, no, asked;                         // the counter's answers heard so far; what the last order was: 0 none, 1 a thing, 2 READY
        float boughtAt = -1f;
        bool down;                                  // the player put the page down to look around
        string roundText = "", gotText = "", fullText = "";

        public VisualElement Page => page;
        public bool Open => page.style.display == DisplayStyle.Flex;

        HudShop(HUD hud, IShopTable table, VisualElement over)
        {
            this.hud = hud;
            this.table = table;
            cards = new Card[GunOrder.Length + 6];
            for (int i = 0; i < GunOrder.Length; i++)
            {
                string id = Weapons.PICKABLE[GunOrder[i]];
                WeaponDef d = Weapons.Def(id);
                string word = ClassWord(d.Class);
                cards[i] = new Card { Code = GunOrder[i], Gun = true, Icon = d.Icon, Name = d.Name, Note = word + GStr.Format("  %d SHOTS", (long)d.Mag), Short = word };
            }
            int n = GunOrder.Length;
            cards[n] = new Card { Code = ShopRules.VEST, Icon = "v_vest", Name = "LIGHT VEST", Note = "STOPS 20%" };
            cards[n + 1] = new Card { Code = ShopRules.VEST_FULL, Icon = "v_vest", Name = "FULL VEST", Note = "STOPS 35%" };
            cards[n + 2] = new Card { Code = ShopRules.HELMET, Icon = "v_helmet", Name = "HELMET", Note = "STOPS 45%" };
            cards[n + 3] = new Card { Code = ShopRules.KITS, Icon = "v_medkit", Name = "MED KITS", Note = "2 FOR THIS ROUND" };
            cards[n + 4] = new Card { Code = ShopRules.FRAG, Icon = "item_grenade", Name = "GRENADE", Note = "1 FOR THIS ROUND" };
            cards[n + 5] = new Card { Code = ShopRules.BAGS, Icon = "v_wall", Name = "SAND BAGS", Note = "2 FOR THIS ROUND" };
            page = Layer("HudShop", DrawPage);
            page.RegisterCallback<PointerDownEvent>(OnDown);
            page.RegisterCallback<PointerUpEvent>(e => Hot(-1));
            page.RegisterCallback<PointerCancelEvent>(e => Hot(-1));
            clock = Layer("HudShopClock", DrawClock);
            clock.pickingMode = PickingMode.Ignore;
            page.Add(clock);
            small = Layer("HudShopTab", DrawTab);
            small.style.right = small.style.bottom = StyleKeyword.Auto;
            small.style.left = Length.Percent(41f);
            small.style.width = Length.Percent(18f);
            small.style.top = Length.Percent(80.5f);          // (over the health bar: the names and the countdown are above)
            small.style.height = Length.Percent(8.5f);
            small.RegisterCallback<PointerDownEvent>(e => PutDown(false));
            over.Add(page);
            over.Add(small);
            Show(false);
            Tab(false);
            page.schedule.Execute(Look).Every(50);
            clock.schedule.Execute(() => { if (Open) clock.QueueRedraw(); else if (Shown(small)) small.QueueRedraw(); }).Every(100);
        }

        /// <summary>The page over `hud` for this match's counter; null when the match has none.</summary>
        public static HudShop Attach(HUD hud, IShopTable table)
        {
            VisualElement over = hud?.Minimap?.Element?.parent;
            return over == null || table == null || table.Shop == null ? null : new HudShop(hud, table, over);
        }

        /// <summary>The page over any element (a test's, a picture's).</summary>
        public static HudShop AttachTo(VisualElement over, IShopTable table, HUD hud = null) => new HudShop(hud, table, over);

        static Canvas2D Layer(string name, Action<ICanvas2D> draw)
        {
            Canvas2D c = Canvas2D.ForMatch(null, name, draw);       // (as large as what it lies on)
            c.pickingMode = PickingMode.Position;
            return c;
        }

        // the guns as they stand in the columns: the small ones, shotguns and rifles, the long ones; each from cheap to dear
        static int[] MakeGunOrder()
        {
            var a = new int[Weapons.PICKABLE.Count];
            for (int i = 0; i < a.Length; i++)
                a[i] = i;
            Array.Sort(a, (x, y) => Rank(x) != Rank(y) ? Rank(x) - Rank(y) : x - y);
            return a;
        }

        static int Rank(int gun)
        {
            string c = Weapons.Def(Weapons.PICKABLE[gun]).Class;
            return (c == "PISTOL" || c == "SMG" ? 0 : c == "SG" || c == "AR" ? 1 : 2) * 100000 + ShopRules.GunPrice(gun);
        }

        static string ClassWord(string c)
        {
            switch (c)
            {
                case "AR": return "RIFLE";
                case "SG": return "SHOTGUN";
                case "DMR": return "MARKSMAN";
                default: return c;
            }
        }

        static bool Shown(VisualElement e) => e.style.display == DisplayStyle.Flex;

        void Show(bool on)
        {
            page.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (!on)
                return;
            hud?.ReleaseAll();
            hud?.Router?.Remove(this);
            hud?.Router?.AddFirst(this);
            page.BringToFront();
            shown = -1;
        }

        void Tab(bool on)
        {
            small.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (on)
                small.BringToFront();
        }

        void PutDown(bool on)
        {
            down = on;
            Look();
        }

        /// <summary>Opens and closes with the counter's time, and draws the page again when something on it changed.</summary>
        public void Look()
        {
            bool on = table.ShopOpen;
            if (on && roundOf != table.ShopRound)
                NewRound();
            if (!on)
                roundOf = -1;
            if (Open != (on && !down))
                Show(on && !down);
            if (Shown(small) != (on && down))
                Tab(on && down);
            HoldTheHints();
            Answers();
            if (!Open)
                return;
            int now = Stamp();
            if (now == shown)
                return;
            shown = now;
            page.QueueRedraw();
        }

        // the hints of a player's first matches stand at the buttons under the page: their time begins when he can read them
        void HoldTheHints()
        {
            if (hud == null)
                return;
            hints = Open ? Mathf.Max(hints, hud.TipsTime) : 0f;
            if (hints > 0f)
                hud.TipsTime = hints;
        }

        // The counter's word on an order is heard: taken, cloth and metal (READY: a tick), or refused. Online the room says it a
        // moment after the page shows the order, so an order it refuses never sounds bought.
        void Answers()
        {
            bool taken = yes != table.ShopYes, refused = no != table.ShopNo;
            yes = table.ShopYes;
            no = table.ShopNo;
            if (!table.ShopOpen)
            {
                asked = 0;
                return;
            }
            if (refused)
                UiKit.Play("shop_no", -6.0);
            if (!taken || asked == 0)
                return;
            if (asked == 2)
            {
                UiKit.Play("ui_select", -6.0);
            }
            else if (Time.unscaledTime - boughtAt >= 0.12f)
            {
                boughtAt = Time.unscaledTime;
                UiKit.Play("shop_buy", -4.0);
            }
            asked = 0;
        }

        void NewRound()
        {
            roundOf = table.ShopRound;
            down = false;
            roundText = GStr.Format("ROUND %d", (long)roundOf);
            ShopMan m = table.Shop.Man(table.ShopMe);
            fullText = table.Shop.Full ? "LAST ROUND: 9,000 FOR EVERYBODY" : "";
            gotText = m == null || m.GotRound == 0 ? "ONE TAP BUYS, A SECOND TAP GIVES BACK"
                : (m.GotRound == ShopRules.WIN ? "WON +" : "LOST +") + Number(m.GotRound)
                    + (m.GotKills > 0 ? "     KILLS +" + Number(m.GotKills) : "");
            int n = 0;
            for (int s = 0; s < table.Shop.Slots && n < mates.Length; s++)
            {
                ShopMan x = table.Shop.Man(s);
                if (x == null || m == null || x.Team != m.Team || s == table.ShopMe)
                    continue;
                mateSlot[n] = s;
                mateName[n++] = table.ShopName(s);
            }
            for (; n < mates.Length; n++)
                mateSlot[n] = -1;
            shown = -1;
        }

        // everything the page shows in one number
        int Stamp()
        {
            int h = hot + 7 + (Time.unscaledTime < poorUntil ? 1 : 0) * 31;
            for (int s = 0; s < table.Shop.Slots; s++)
            {
                ShopMan m = table.Shop.Man(s);
                if (m == null)
                    continue;
                unchecked
                {
                    h = h * 31 + m.Points;
                    h = h * 31 + m.Gun + m.GunPaid * 7 + m.GunOld * 3;
                    h = h * 31 + m.Vest * 4 + m.VestPaid + (m.Helmet ? 2 : 0) + m.HelmetPaid;
                    h = h * 31 + (m.Bags ? 1 : 0) + (m.Frag ? 2 : 0) + (m.Kits ? 4 : 0) + (m.Laid ? 8 : 0) + (m.Ready ? 16 : 0) + (m.Left ? 32 : 0);
                }
            }
            return h == -1 ? 0 : h;
        }

        // ---------------------------------------------------------------- the fingers

        void OnDown(PointerDownEvent e)
        {
            Tap(e.localPosition);
            e.StopPropagation();
        }

        // The match's own buttons get their fingers past the page (TouchRouter), so it stands first there: every finger that goes
        // down while it is open (or on its tab while it is put down) is the page's until it lifts, and presses nothing under it.
        bool ITouchHandler.TouchDown(int index, Vector2 position, ref TouchClaim claim)
        {
            if (!Open && !(Shown(small) && small.layout.Contains(position)))
                return false;
            claim.Kind = "shop";
            claim.Id = "";
            return true;
        }

        void ITouchHandler.TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
        {
        }

        void ITouchHandler.TouchUp(int index, bool canceled, TouchClaim claim)
        {
        }

        /// <summary>A finger went down at `at` (the page's own measure).</summary>
        public void Tap(Vector2 at)
        {
            Place(page.layout.width > 0f ? page.layout.size : laidFor);
            ShopMan m = table.Shop?.Man(table.ShopMe);
            if (m == null || !table.ShopOpen)
                return;
            if (hide.Contains(at))
            {
                PutDown(true);
                return;
            }
            if (ready.Contains(at))
            {
                Order(m.Ready ? ShopRules.READY + ShopRules.BACK : ShopRules.READY, 100);
                return;
            }
            if (lay.Contains(at) && m.Gun != ShopRules.NO_GUN)
            {
                Order(m.Laid ? ShopRules.LAY + ShopRules.BACK : ShopRules.LAY, 101);
                return;
            }
            for (int i = 0; i < mates.Length; i++)
                if (mateSlot[i] >= 0 && mates[i].Contains(at))
                {
                    ShopMan x = table.Shop.Man(mateSlot[i]);
                    if (x != null && x.Laid)
                        Order(ShopRules.TAKE + mateSlot[i], 102 + i);
                    return;
                }
            for (int i = 0; i < cards.Length; i++)
            {
                if (!cards[i].Box.Contains(at))
                    continue;
                int code = cards[i].Code;
                if (Has(m, code))
                {
                    if (CanGoBack(m, code))
                        Order(code + ShopRules.BACK, i);
                }
                else if (Price(m, code) <= Purse(m, code))
                {
                    Order(code, i);
                }
                else
                {
                    poorUntil = Time.unscaledTime + 0.35f;
                    UiKit.Play("shop_no", -6.0);
                    Hot(i);
                }
                return;
            }
        }

        void Order(int code, int at)
        {
            asked = (code & ~ShopRules.BACK) == ShopRules.READY ? 2 : 1;
            table.ShopOrder(code);
            Hot(at);
        }

        void Hot(int at)
        {
            hot = at;
            Look();
        }

        /// <summary>Lays the page out for a screen of this size (it does so itself when it is drawn); where a card stands
        /// (ShopRules' code, READY and LAY too).</summary>
        public void LayOut(Vector2 size) => Place(size);

        public Rect BoxOf(int code)
        {
            if (code == ShopRules.READY || code == ShopRules.LAY)
                return code == ShopRules.READY ? ready : lay;
            for (int i = 0; i < mates.Length; i++)
                if (mateSlot[i] >= 0 && code == ShopRules.TAKE + mateSlot[i])
                    return mates[i];
            for (int i = 0; i < cards.Length; i++)
                if (cards[i].Code == code)
                    return cards[i].Box;
            return default;
        }

        // ---------------------------------------------------------------- what a card says

        static bool Has(ShopMan m, int code)
        {
            if (code < ShopRules.VEST)
                return m.Gun == code;
            switch (code)
            {
                case ShopRules.VEST: return m.Vest == 1;
                case ShopRules.VEST_FULL: return m.Vest == 2;
                case ShopRules.HELMET: return m.Helmet;
                case ShopRules.BAGS: return m.Bags;
                case ShopRules.FRAG: return m.Frag;
                default: return m.Kits;
            }
        }

        static bool CanGoBack(ShopMan m, int code) => code < ShopRules.VEST ? m.GunPaid > 0
            : code <= ShopRules.VEST_FULL ? m.VestPaid > 0 : code != ShopRules.HELMET || m.HelmetPaid > 0;

        // what the card costs now: the gun he came with nothing, the full vest over a light one what is between them
        static int Price(ShopMan m, int code)
        {
            if (code < ShopRules.VEST)
                return m.GunPaid > 0 && m.GunOld == code ? 0 : ShopRules.GunPrice(code);
            if (code == ShopRules.VEST || code == ShopRules.VEST_FULL)
                return Math.Max(ShopRules.ItemPrice(code) - ShopRules.VestPrice(m.VestOld), 0);
            return ShopRules.ItemPrice(code);
        }

        // what he can spend on it: what he paid for the one it takes the place of comes back
        static int Purse(ShopMan m, int code) => m.Points + (code < ShopRules.VEST ? m.GunPaid : code <= ShopRules.VEST_FULL ? m.VestPaid : 0);

        static string Number(int points)
        {
            int i = Math.Min(Math.Max(points / 100, 0), Numbers.Length - 1);
            return Numbers[i] ?? (Numbers[i] = i >= 10 ? GStr.Format("%d,%d00", (long)(i / 10), (long)(i % 10)) : GStr.Format("%d", i * 100L));
        }

        // ---------------------------------------------------------------- the drawing

        void Place(Vector2 s)
        {
            GVec2 cut = HudLayout.Inset;
            if (s == laidFor && cut == laidIn || s.y <= 0f)
                return;
            laidFor = s;
            laidIn = cut;
            float k = s.y / H, gap = GAP * k;
            left = Mathf.Max(SIDE * k, cut.x + gap);
            float right = s.x - Mathf.Max(SIDE * k, cut.y + gap);
            float w = (right - left - 3f * 1.5f * gap) / (3f + WIDER), top = (TOP + HEAD) * k, high = s.y - top - FOOT * k - gap;
            float ch = (high - (Rows - 1) * gap) / Rows;
            for (int i = 0; i < GunOrder.Length; i++)
                cards[i].Box = new Rect(left + i / Rows * (w + 1.5f * gap), top + i % Rows * (ch + gap), w, ch);
            float x = left + 3f * (w + 1.5f * gap), hw = (w * WIDER - gap) * 0.5f, hh = (high - 2f * gap) / 3f;
            for (int i = 0; i < 6; i++)
                cards[GunOrder.Length + i].Box = new Rect(x + i % 2 * (hw + gap), top + i / 2 * (hh + gap), hw, hh);
            float fy = s.y - FOOT * k + gap * 0.5f, fh = FOOT * k - gap * 1.6f;
            ready = new Rect(right - hw * 1.25f, fy, hw * 1.25f, fh);
            lay = new Rect(ready.x - gap - hw * 1.1f, fy, hw * 1.1f, fh);
            float mw = (lay.x - gap - left - 2f * gap) / 3f;
            for (int i = 0; i < mates.Length; i++)
                mates[i] = i < 3 ? new Rect(left + i * (mw + gap), fy, mw, fh) : default;
            hide = new Rect(right - 92f * k, 20f * k, 92f * k, 60f * k);
        }

        void DrawPage(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            Place(s);
            ShopMan m = table.Shop?.Man(table.ShopMe);
            if (m == null)
                return;
            float k = s.y / H;
            ci.DrawRect(new Rect(Vector2.zero, s), UiKit.PAGE_BOTTOM);         // (nothing of the match's screen between the cards)
            Say(ci, "GUN COUNTER", left, 36f * k, 34, k, UiKit.TEXT, 0, "heavy");
            Say(ci, roundText, left, 72f * k, 20, k, UiKit.GOLD, 0, "heavy");
            Say(ci, fullText.Length > 0 ? fullText : gotText, left + 118f * k, 72f * k, 18, k, UiKit.TEXT, 0, "semi");
            bool poor = Time.unscaledTime < poorUntil;
            float px = hide.x - 26f * k;
            Say(ci, Number(m.Points), px, 48f * k, 58, k, poor ? UiKit.DANGER : UiKit.GOLD, 2, "heavy");
            Say(ci, "POINTS", px - (float)HudDraw.TextWidth(ci, Number(m.Points), Mathf.RoundToInt(58 * k), "heavy") - 16f * k, 58f * k, 20, k, UiKit.TEXT_DIM, 2, "semi");
            Plate(ci, hide, k, UiKit.CARD);
            Say(ci, "LOOK", hide.center.x, hide.center.y, 20, k, UiKit.TEXT, 1, "heavy");
            for (int c = 0; c < 4; c++)
                Say(ci, Heads[c], cards[c < 3 ? Math.Min(c * Rows, GunOrder.Length) : GunOrder.Length].Box.x, (TOP + HEAD * 0.42f) * k, 17, k, UiKit.TEXT_DIM, 0, "semi");
            for (int i = 0; i < cards.Length; i++)
                DrawCard(ci, m, cards[i], i, k);
            for (int i = 0; i < 3; i++)
                DrawMate(ci, i, k);
            bool gun = m.Gun != ShopRules.NO_GUN;
            Plate(ci, lay, k, !gun ? UiKit.TAB_DARK : m.Laid ? UiKit.GOLD : UiKit.CARD);
            Say(ci, m.Laid ? "TAKE BACK" : "FOR A MATE", lay.center.x, lay.center.y - 13f * k, 23, k, !gun ? UiKit.TEXT_DIM : m.Laid ? UiKit.INK : UiKit.TEXT, 1, "heavy");
            Say(ci, m.Laid ? "ON THE COUNTER" : "LAY MY GUN DOWN", lay.center.x, lay.center.y + 15f * k, 15, k, !gun ? UiKit.TEXT_DIM : m.Laid ? UiKit.INK : UiKit.TEXT_DIM, 1, "semi");
            Plate(ci, ready, k, m.Ready ? UiKit.CARD : UiKit.ACCENT);
            Say(ci, "READY", ready.center.x, ready.center.y - (m.Ready ? 12f * k : 0f), 32, k, m.Ready ? UiKit.ACCENT_LINE : UiKit.INK, 1, "heavy");
            if (m.Ready)
                Say(ci, "WAITING FOR OTHERS", ready.center.x, ready.center.y + 18f * k, 14, k, UiKit.TEXT_DIM, 1, "semi");
        }

        void DrawCard(ICanvas2D ci, ShopMan m, in Card c, int at, float k)
        {
            Rect r = c.Box;
            bool has = Has(m, c.Code), back = has && CanGoBack(m, c.Code);
            int price = Price(m, c.Code);
            bool worse = c.Code == ShopRules.VEST && m.VestOld == 2;                // (the full one is on him)
            bool can = has || (!worse && price <= Purse(m, c.Code));
            Plate(ci, r, k, has ? UiColor.Lerp(UiKit.CARD, UiKit.ACCENT, 0.42f) : can ? (hot == at ? UiColor.Lightened(UiKit.CARD, 0.08f) : UiKit.CARD) : UiKit.TAB_DARK);
            if (has)
                Edge(ci, r, k, back ? UiKit.GOLD : UiKit.ACCENT_LINE);
            Color ink = can ? UiKit.TEXT : UiColor.WithAlpha(UiKit.TEXT, 0.45f);
            Texture2D t = HudDraw.Tex(c.Icon, "weapon_ar");
            string right = has ? (back ? "GIVE BACK" : "YOURS") : worse ? "YOU HAVE FULL" : price == 0 ? "YOURS" : Number(price);
            Color rightInk = has ? (back ? UiKit.GOLD : UiKit.ACCENT_LINE) : can ? UiKit.GOLD : UiKit.TEXT_DIM;
            if (c.Gun)
            {
                bool narrow = r.width < 2.2f * r.height;        // (a square screen: less beside the price, and the picture between the lines)
                Say(ci, c.Name, r.x + 16f * k, r.y + 22f * k, 22, k, ink, 0, "heavy");
                Say(ci, narrow ? c.Short : c.Note, r.x + 16f * k, r.yMax - 18f * k, 15, k, UiColor.WithAlpha(UiKit.TEXT_DIM, can ? 1f : 0.6f), 0, "semi");
                HudDraw.Icon(ci, t, new Vector2(r.x + r.width * 0.52f, r.y + r.height * 0.49f), new Vector2(r.width * 0.44f, r.height * (narrow ? 0.38f : 0.52f)), ink);
                Say(ci, right, r.xMax - 14f * k, r.yMax - 22f * k, has ? 19 : 27, k, rightInk, 2, "heavy");
                return;
            }
            Say(ci, c.Name, r.center.x, r.y + 20f * k, 19, k, ink, 1, "heavy");
            HudDraw.Icon(ci, t, new Vector2(r.center.x, r.y + r.height * 0.45f), new Vector2(r.width * 0.5f, r.height * 0.34f), ink);
            Say(ci, right, r.center.x, r.yMax - 42f * k, has || worse ? 18 : 25, k, rightInk, 1, "heavy");
            Say(ci, c.Note, r.center.x, r.yMax - 16f * k, 13, k, UiColor.WithAlpha(UiKit.TEXT_DIM, can ? 1f : 0.6f), 1, "semi");
        }

        // a mate: his name (smaller when it is long), his points, the gun he has; TAKE when it lies on the counter
        void DrawMate(ICanvas2D ci, int i, float k)
        {
            if (mateSlot[i] < 0)
                return;
            ShopMan x = table.Shop.Man(mateSlot[i]);
            Rect r = mates[i];
            Plate(ci, r, k, x.Laid ? UiColor.Lerp(UiKit.CARD, UiKit.GOLD, 0.35f) : UiKit.TAB_DARK);
            if (x.Laid)
                Edge(ci, r, k, UiKit.GOLD);
            Color ink = x.Left ? UiKit.TEXT_DIM : UiKit.TEXT;
            float room = r.width - 44f * k, wide = (float)HudDraw.TextWidth(ci, mateName[i], Mathf.RoundToInt(18 * k), "semi");
            Say(ci, mateName[i], r.x + 14f * k, r.y + 21f * k, wide > room ? Mathf.Max(10, (int)(18f * room / wide)) : 18, k, ink, 0, "semi");
            Say(ci, x.Left ? "LEFT" : Number(x.Points), r.x + 14f * k, r.yMax - 22f * k, 22, k, x.Left ? UiKit.TEXT_DIM : UiKit.GOLD, 0, "heavy");
            string icon = x.Gun == ShopRules.NO_GUN ? "weapon_sidearm" : Weapons.Def(Weapons.PICKABLE[x.Gun]).Icon;
            HudDraw.Icon(ci, HudDraw.Tex(icon, "weapon_ar"), new Vector2(r.x + r.width * (x.Laid ? 0.5f : 0.68f), r.y + r.height * 0.66f),
                new Vector2(r.width * (x.Laid ? 0.34f : 0.42f), r.height * 0.46f), ink);
            if (x.Laid)
                Say(ci, "TAKE", r.xMax - 14f * k, r.yMax - 22f * k, 24, k, UiKit.GOLD, 2, "heavy");
            else if (x.Ready)
                HudDraw.Icon(ci, HudDraw.Tex("v_tick"), new Vector2(r.xMax - 18f * k, r.y + 18f * k), new Vector2(18f * k, 18f * k), UiKit.ACCENT_LINE);
        }

        // the clock: the seconds and what is left of them as a line, over the page
        void DrawClock(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            float k = s.y / H, time = (float)table.ShopLeft, w = 220f * k, x = s.x * 0.5f - w * 0.5f, y = 82f * k;
            Color c = time <= 3f ? UiKit.DANGER : UiKit.TEXT;
            Say(ci, Second(time), s.x * 0.5f, 44f * k, 52, k, c, 1, "heavy");
            ci.DrawRect(new Rect(x, y, w, 5f * k), UiColor.WithAlpha(UiKit.TEXT, 0.18f));
            ci.DrawRect(new Rect(x, y, w * Mathf.Clamp01(time / (float)ShopRules.BUY_S), 5f * k), c);
        }

        static string Second(float left)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(left), 0, Seconds.Length - 1);
            return Seconds[n] ?? (Seconds[n] = GStr.Format("%d", (long)n));
        }

        // the page put down: a tab with the seconds that brings it back
        void DrawTab(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            float k = s.y / 61f;
            Plate(ci, new Rect(Vector2.zero, s), k, UiKit.PAGE_BOTTOM);
            Edge(ci, new Rect(Vector2.zero, s), k, UiKit.ACCENT_LINE);
            Say(ci, "GUN COUNTER", 16f * k, s.y * 0.5f, 24, k, UiKit.TEXT, 0, "heavy");
            Say(ci, Second((float)table.ShopLeft), s.x - 16f * k, s.y * 0.5f, 30, k, UiKit.GOLD, 2, "heavy");
        }

        static void Say(ICanvas2D ci, string t, float x, float y, int size, float k, Color c, int align, string kind) =>
            HudDraw.Text(ci, t, new Vector2(x, y), Mathf.RoundToInt(size * k), c, align, 0, kind);

        // the house's plate: one corner cut
        void Plate(ICanvas2D ci, Rect r, float k, Color c)
        {
            Corners(r, CUT * k);
            ci.DrawColoredPolygon(plate, c);
        }

        void Edge(ICanvas2D ci, Rect r, float k, Color c)
        {
            float w = 2.5f * k;
            Corners(new Rect(r.x + w * 0.5f, r.y + w * 0.5f, r.width - w, r.height - w), CUT * k);
            for (int i = 0; i < 5; i++)
                edge[i] = plate[i];
            edge[5] = plate[0];
            ci.DrawPolyline(edge, c, w, true);
        }

        void Corners(Rect r, float cut)
        {
            plate[0] = new Vector2(r.x + cut, r.y);
            plate[1] = new Vector2(r.xMax, r.y);
            plate[2] = new Vector2(r.xMax, r.yMax);
            plate[3] = new Vector2(r.x, r.yMax);
            plate[4] = new Vector2(r.x, r.y + cut);
        }
    }
}
