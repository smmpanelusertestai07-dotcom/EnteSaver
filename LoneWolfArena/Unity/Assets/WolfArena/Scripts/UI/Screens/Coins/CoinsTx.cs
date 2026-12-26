using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// TRANSACTIONS (TxPage): scripts/lobby_coins.gd open_tx, chip, TxFollow, tx_row, _tx_amount (on main). The chips
    /// ALL / ADDED (coins bought, bonuses) / MATCHES (entry fees, prizes, refunds) / WITHDRAWALS (TxFilter_&lt;key&gt;),
    /// both wallets at the right (TxBalance: coins, TxGems: diamonds) and the list (TxList: TxRow_&lt;n&gt;, newest
    /// first): each a big +/- amount per wallet it moved with that wallet's icon (green in, red out; grey for a payment
    /// that brought nothing), the server's reason, the day and time in IST, a payment's ORDER ID, UTR, the rupees and
    /// its status pill (PAID, PENDING, FAILED, EXPIRED), a withdrawal's state chip (REQUESTED, PAID, REJECTED) and its
    /// note. From GET /v1/tx (ServerApi.FetchTx) and the orders made on this phone; no answer: SERVER NOT REACHABLE
    /// (TxError). Back: the COINS page. Not as Godot (W03): while no money part shows (CoinsPage.MoneyShown), neither
    /// WITHDRAWALS nor the diamonds' count does; both come while the page is open once one shows.
    /// </summary>
    public static class CoinsTx
    {
        /// <summary>tx_filter: the chip picked ("all", "added", "matches", "withdrawals"), kept while the game runs.</summary>
        public static string Filter = "all";

        static readonly Color ROW = UiColor.WithAlpha(UiKit.LINE, 0.04f);
        static readonly Color CHIP_OFF = UiColor.WithAlpha(UiKit.LINE, 0.08f);
        static readonly Color CHIP_EDGE = UiColor.WithAlpha(UiKit.LINE, 0.2f);
        /// <summary>The ellipsis Godot's text server ends a cut line with.</summary>
        public const string ELLIPSIS = "…";

        static ServerApi Api => Services.TryGet(out ServerApi api) ? api : null;

        /// <summary>open_tx: the TRANSACTIONS page in the coins' frame (back: the COINS page).</summary>
        public static void Open(IPopupFrame frame)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            UiBox body = frame.OpenPage(CoinsTexts.TX_TITLE, false);
            frame.OnBack = () => CoinsPage.Open(frame);
            var root = new UiBox(true) { name = "TxPage" };
            root.Separation = 10;
            UiLayout.SetSizeFlagsVertical(root, UiLayout.SIZE_EXPAND_FILL);
            body.AddChild(root);
            var chips = new UiBox(false) { name = "TxChips" };
            chips.Separation = 10;
            root.AddChild(chips);
            Follow follow = null;
            foreach (string[] c in CoinsTexts.TX_CHIPS)
            {
                string key = c[0];
                UiButton b = Chip(c[1], Filter == key);
                b.name = CHIP + key;
                b.Pressed += () =>
                {
                    Filter = key;
                    follow.Fill();
                };
                chips.AddChild(b);
            }
            var gap = new VisualElement();
            UiLayout.SetSizeFlagsHorizontal(gap, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetMouseFilter(gap, UiLayout.MOUSE_FILTER_IGNORE);
            chips.AddChild(gap);
            UiBox bal = CoinsDraw.CoinLine(CoinsTexts.DepositText(api), 22, UiKit.TEXT, "TxBalance");
            chips.AddChild(bal);
            UiBox gems = CoinsDraw.GemLine(CoinsTexts.WinText(api), 22, CoinsDraw.GEM_BLUE, "TxGems");
            chips.AddChild(gems);
            var sc = new UiScroll { name = "TxScroll" };
            sc.VerticalScrollMode = UiScroll.ScrollMode.Reserve;      // (the bar's lane kept, shown or not: nothing moves when it shows)
            UiLayout.SetSizeFlagsVertical(sc, UiLayout.SIZE_EXPAND_FILL);
            UiKit.StyleScroll(sc);
            root.AddChild(sc);
            var list = new UiBox(true) { name = "TxList" };
            UiLayout.SetSizeFlagsHorizontal(list, UiLayout.SIZE_EXPAND_FILL);
            list.Separation = 6;
            list.style.marginRight = CoinsPage.SCROLL_GAP;            // (scrollbar_h_separation)
            sc.Add(list);
            follow = new Follow(list, sc, chips, bal, gems);
            follow.Fill();
            api.AccountChanged += follow.Later;
            api.CoinsChanged += follow.LaterN;
            api.ConfigChanged += follow.Later;
            CoinsPage.Until(frame, root, () =>
            {
                api.AccountChanged -= follow.Later;
                api.CoinsChanged -= follow.LaterN;
                api.ConfigChanged -= follow.Later;
                follow.Gone = true;
            });
            follow.Read();
        }

        /// <summary>The rows are read again this long after the last time at the earliest (not in Godot, which reads them once a page).</summary>
        internal const long READ_GAP_MS = 3000;

        const string CHIP = "TxFilter_", WITHDRAWALS = "withdrawals";

        /// <summary>chip: a filter chip, a rounded tag, yellow when picked (meta "on").</summary>
        static UiButton Chip(string text, bool on)
        {
            var b = new UiButton();
            b.focusable = false;
            b.CustomMinimumSize = new Vector2(Mathf.Max(UiKit.StringWidth("heavy", text, 20) + 48f, 120f), UiKit.TOUCH_MIN);
            UiLayout.SetMeta(b, "on", on);
            foreach (string sn in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(sn, new StyleBoxEmpty());
            StyleBoxFlat lit = UiKit.Box(UiKit.ACCENT, 0, 0, CHIP_EDGE, 0f);
            StyleBoxFlat dim = UiKit.Box(CHIP_OFF, 0, 1, CHIP_EDGE, 0f);
            var mesh = new UiMesh();
            b.generateVisualContent += mgc =>
            {
                Vector2 s = b.layout.size;
                if (!(s.x > 0f) || !(s.y > 12f))
                    return;
                var r = new Rect(0f, 6f, s.x, s.y - 12f);
                StyleBoxFlat sb = On(b) ? lit : dim;
                sb.SetCornerRadiusAll((int)(r.height * 0.5f));
                sb.Draw(mesh, r);
                mesh.Paint(mgc);
            };
            var canvas = new Canvas2D();
            canvas.Draw += ci => HudDraw.Text(ci, text, ci.Size * 0.5f, 20, On(b) ? UiKit.TEXT : UiKit.TEXT, 1, 0, "heavy");
            b.Add(canvas);
            b.Pressed += () => UiKit.Play("ui_select", -6.0);
            return b;
        }

        static bool On(VisualElement b) => UiLayout.GetMeta(b, "on", false) is bool on && on;

        /// <summary>TxFollow: keeps the list in step with GET /v1/tx and the filter (built again, once a frame at most);
        /// it goes with the page. Not as Godot: the wallets changed while the page is open (a withdrawal came back, a prize, a gift):
        /// the rows are read again, one question at a time, so that a row never says REQUESTED over diamonds that are back.</summary>
        sealed class Follow
        {
            readonly UiBox list, chips, balance, gems;
            readonly UiScroll scroll;
            bool asked;
            bool reading, again, waiting;              // GET /v1/tx is on its way; the wallets changed since; it waits for READ_GAP_MS
            long readCoins, readWins, readMs;          // the wallets as the rows were last asked for, and when
            public bool Gone;

            public Follow(UiBox list, UiScroll scroll, UiBox chips, UiBox balance, UiBox gems)
            {
                this.list = list;
                this.scroll = scroll;
                this.chips = chips;
                this.balance = balance;
                this.gems = gems;
            }

            /// <summary>The chips and the diamonds' count as the money parts show now; the filter the list follows (WITHDRAWALS picked
            /// before it went: ALL).</summary>
            string Filters()
            {
                bool money = CoinsPage.MoneyShown();
                string filter = !money && Filter == WITHDRAWALS ? "all" : Filter;
                UiLayout.SetVisible(gems, money);
                for (int i = 0; i < chips.childCount; i++)
                {
                    if (!(chips[i] is UiButton o))
                        continue;
                    if (o.name == CHIP + WITHDRAWALS)
                        UiLayout.SetVisible(o, money);
                    bool on = o.name == CHIP + filter;
                    if (On(o) == on)
                        continue;
                    UiLayout.SetMeta(o, "on", on);
                    CoinsPage.Redraw(o);
                }
                return filter;
            }

            public void Later()
            {
                if (asked || Gone)
                    return;
                asked = true;
                CoinsPage.Defer(list, Fill);
            }

            public void LaterN(long _)
            {
                Later();
                ServerApi api = Api;
                if (Gone || api == null || (api.Coins == readCoins && api.WinCoins == readWins))
                    return;
                again = true;
                ReadAgain();
            }

            /// <summary>GET /v1/tx (its answer fills the list: AccountChanged).</summary>
            public void Read()
            {
                ServerApi api = Api;
                if (Gone || api == null)
                    return;
                reading = true;
                again = false;
                readCoins = api.Coins;
                readWins = api.WinCoins;
                readMs = UiTime.TicksMs;
                api.FetchTx((_, __) =>
                {
                    reading = false;
                    ReadAgain();
                });
            }

            void ReadAgain()
            {
                if (!again || reading || waiting || Gone)
                    return;
                long wait = readMs + READ_GAP_MS - UiTime.TicksMs;
                if (wait <= 0 || list.panel == null)   // (no panel: a test's)
                {
                    Read();
                    return;
                }
                waiting = true;
                list.schedule.Execute(() =>
                {
                    waiting = false;
                    if (again && !reading)
                        Read();
                }).StartingIn(wait);
            }

            public void Fill()
            {
                asked = false;
                ServerApi api = Api;
                if (Gone || api == null)
                    return;
                if (UiKit.Child(balance, "Text") is Label bl)
                    bl.text = CoinsTexts.DepositText(api);
                if (UiKit.Child(gems, "Text") is Label gl)
                    gl.text = CoinsTexts.WinText(api);
                string filter = Filters();
                list.Clear();
                if (api.TxErr != "")
                {
                    UiBox e = CoinsDraw.EmptyState(ServerApi.ErrText(api.TxErr));
                    e.name = "TxError";
                    UiLayout.SetCustomMinimumSize(e, new Vector2(0f, api.Tx.Count > 0 ? 180f : 320f));
                    list.AddChild(e);
                }
                List<object> items = ServerApi.TxFilter(api.Tx, filter);
                if (items.Count == 0 && api.TxErr == "")
                {
                    UiBox e = CoinsDraw.EmptyState(CoinsTexts.TxEmptyText(api.TxMs));
                    e.name = "TxEmpty";
                    UiLayout.SetCustomMinimumSize(e, new Vector2(0f, 320f));
                    list.AddChild(e);
                }
                for (int i = 0; i < items.Count; i++)
                    list.AddChild(Row((GDict)items[i], i));
                UiKit.DragScroll(scroll, list);
            }
        }

        /// <summary>tx_row: one row (TxRow_&lt;n&gt;, meta "tx": the item): the amount per wallet it moved (TxAmount: the
        /// coins', with our coin; TxGemAmount: the diamonds', with our gem; both on two lines when an entry fee took
        /// some of each), the reason (TxReason), the time (TxWhen), a payment's order line (TxOrder) and status pill
        /// (TxStatus), a withdrawal's note (TxNote) and state chip (TxState).</summary>
        public static UiPanel Row(GDict e, int i)
        {
            var p = new UiPanel { name = GStr.Format("TxRow_%d", i) };
            UiLayout.SetMeta(p, "tx", e);
            StyleBoxFlat st = UiKit.Chamfer(ROW, 8, 0, Color.clear, 16f, CoinsPage.BR);
            st.ContentMarginTop = 8f;
            st.ContentMarginBottom = 8f;
            p.AddThemeStyleboxOverride("panel", st);
            var h = new UiBox(false);
            h.Separation = 16;
            p.AddChild(h);
            bool credited = CoinsTexts.TxCredited(e);
            List<object> parts = ServerApi.TxParts(e);
            long coinsN = GV.Int(parts[0]);
            long gemsN = GV.Int(parts[1]);
            var amt = new UiBox(true) { Alignment = UiBox.AlignmentMode.Center };
            amt.Separation = -2;
            UiLayout.SetCustomMinimumSize(amt, new Vector2(190f, 0f));
            h.AddChild(amt);
            bool both = coinsN != 0 && gemsN != 0;
            if (coinsN != 0 || gemsN == 0)
                amt.AddChild(Amount(coinsN, false, credited, both ? 26 : 34, "TxAmount"));
            if (gemsN != 0)
                amt.AddChild(Amount(gemsN, true, credited, both ? 26 : 34, "TxGemAmount"));
            var v = new UiBox(true);
            v.Separation = 0;
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            v.style.flexBasis = 0f;             // WrapsInItsShare (LobbyWallets): a long note leaves the pill its place
            h.AddChild(v);
            Label what = UiKit.Label(ServerApi.TxReason(e), 20, UiKit.TEXT, "heavy");
            what.name = "TxReason";
            WrapLines(what, CoinsTexts.TX_REASON_LINES, "heavy", 20);   // (a long UPI ID goes on a second line, whole)
            v.AddChild(what);
            Label when = UiKit.Label(ServerApi.IstText(GV.Int(e.Get("at", 0L))), 15, UiKit.TEXT_DIM, "bold");
            when.name = "TxWhen";
            v.AddChild(when);
            string order = CoinsTexts.TxOrderLine(e);
            if (order != "")
            {
                Label ol = UiKit.Label(order, 14, UiKit.TEXT, "semi");
                ol.name = "TxOrder";
                UiKit.Ellipsis(ol);
                v.AddChild(ol);
            }
            string note = CoinsTexts.TxNote(e);
            if (note != "")
            {
                Label nl = UiKit.Label(note, 15, CoinsTexts.TxRejected(e) ? UiColor.Lightened(UiKit.BAD, 0.35f) : UiKit.TEXT, "semi");
                nl.name = "TxNote";
                nl.style.whiteSpace = WhiteSpace.Normal;
                v.AddChild(nl);
            }
            string pill = CoinsTexts.TxPill(e, out string node);
            if (pill != "")
            {
                VisualElement c = CoinsDraw.StatusPill(pill);
                c.name = node;
                h.AddChild(c);
            }
            return p;
        }

        /// <summary>_tx_amount: a row's amount of one wallet, "+80" / "-20" and the wallet's icon, right-aligned.</summary>
        static UiBox Amount(long n, bool gem, bool credited, int font, string nodeName)
        {
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 8;
            Color col = n > 0 ? CoinsDraw.GREEN : (n < 0 ? UiColor.Lightened(UiKit.BAD, 0.15f) : UiKit.TEXT_DIM);
            if (!credited)
                col = UiKit.TEXT_DIM;
            Label al = UiKit.Label(CoinsTexts.TxAmount(n), font, col, "number");
            al.name = nodeName;
            al.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsVertical(al, UiLayout.SIZE_FILL);
            row.AddChild(al);
            row.AddChild(gem ? CoinsDraw.GemIcon(font - 4f) : CoinsDraw.CoinIcon(font - 4f));
            return row;
        }

        /// <summary>A label's autowrap (WORD_SMART) with max_lines_visible `lines` and OVERRUN_TRIM_WORD_ELLIPSIS: its
        /// words wrap on `lines` lines at most, the last one cut at a word and ended with "…" when more would follow
        /// (TrimLines at the label's width, measured in its font `kind` at `size`, each time its size changes).</summary>
        public static void WrapLines(Label l, int lines, string kind, int size)
        {
            string full = l.text;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                float w = l.contentRect.width;
                if (!(w > 0f))
                    return;
                string t = TrimLines(full, w, lines, s => UiKit.StringWidth(kind, s, size));
                if (t != l.text)
                    l.text = t;
            });
        }

        /// <summary>`text` wrapped at spaces to lines of at most `w` px (`width` measures a line; a word wider than a line
        /// is broken where it reaches the edge, as WORD_SMART does), then kept to `lines` lines: when more would follow,
        /// the last one kept loses words (a single word: letters) from its end until it fits with "…" after it. The text
        /// as it is when it fits.</summary>
        public static string TrimLines(string text, float w, int lines, Func<string, float> width)
        {
            if (string.IsNullOrEmpty(text) || lines <= 0)
                return text ?? "";
            string[] words = text.Split(' ');
            var rows = new List<string>();
            string cur = "";
            foreach (string word in words)
            {
                string longer = cur == "" ? word : cur + " " + word;
                if (width(longer) <= w)
                {
                    cur = longer;
                    continue;
                }
                if (cur != "")
                    rows.Add(cur);
                cur = word;
                while (cur.Length > 1 && width(cur) > w)      // (a word wider than a line: broken at the edge)
                {
                    int n = cur.Length - 1;
                    while (n > 1 && width(cur.Substring(0, n)) > w)
                        n--;
                    rows.Add(cur.Substring(0, n));
                    cur = cur.Substring(n);
                }
            }
            rows.Add(cur);
            if (rows.Count <= lines)
                return text;
            string last = rows[lines - 1];
            while (width(last + ELLIPSIS) > w)
            {
                int cut = last.LastIndexOf(' ');
                if (cut > 0)
                    last = last.Substring(0, cut);
                else if (last.Length > 1)
                    last = last.Substring(0, last.Length - 1);
                else
                    break;
            }
            rows[lines - 1] = last.TrimEnd(' ') + ELLIPSIS;
            return string.Join("\n", rows.GetRange(0, lines));
        }
    }
}
