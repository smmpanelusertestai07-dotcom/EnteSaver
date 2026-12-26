using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// The COINS page: scripts/lobby_coins.gd open_page (on main) with PageFollow, _wallets, closed_words, _wallet_card,
    /// _win_hint, _packs, closed_strip, closed_notice and update_panel. ENTRY POINT for the lobby (the wallet pills'
    /// "+", ADD COINS anywhere): CoinsPage.Open(host, focus) with `host` the lobby's UI layer and `focus` "win" for the
    /// DIAMONDS side; the phone's back while it is open: CoinsPage.Back(). The page: the two wallets big and side by
    /// side (CoinsWallet_coins: DEPOSIT with ADD COINS; CoinsWallet_diamonds: WINNING with WITHDRAW) and their total
    /// (CoinsTotal) with TRANSACTIONS (CoinsTx: CoinsTx's page), ADD COINS: a card per pack (CoinsBuy_&lt;id&gt;:
    /// CoinsBuy's UPI order), what the payments' check said (CoinsCheckNote), the server's state (CoinsOffline,
    /// CoinsClosed) and ACCOUNT (CoinsAccount: the player ID, the recovery code, RESTORE COINS); WITHDRAW opens
    /// CoinsWithdraw's page. An old version gets UPDATE NEEDED instead. Every order made here and not finished is
    /// asked about when it opens (ServerApi.CheckOrders).
    /// </summary>
    public static class CoinsPage
    {
        /// <summary>SCROLL_GAP: the room between the page's scroll bar and the cards.</summary>
        public const float SCROLL_GAP = 10f;

        /// <summary>page_focus: "win" when the page was opened on its DIAMONDS side (the gem's "+").</summary>
        public static string PageFocus = "";

        /// <summary>check_note: what the payments' check said ("" none: PAY_NOTE).</summary>
        public static string CheckNote = "";

        /// <summary>PAID CUSTOM on the DIAMONDS hint: the lobby's CUSTOM ROOM page on its PAID tab (lobby.friends).</summary>
        public static Action OpenPaidCustom;

        /// <summary>W03 (the owner's rule: a money part switched off is hidden, not greyed): whether the paid rooms show
        /// (App/RoomsIntegration.cs: RoomsHooks.PaidShown of the game's server). Unset or false: the DIAMONDS hint is hidden.</summary>
        public static Func<bool> PaidCustomShown;

        /// <summary>The DIAMONDS hint shows: its PAID CUSTOM leads somewhere (OpenPaidCustom) and the paid rooms show (PaidCustomShown).</summary>
        public static bool WinHintShown() => OpenPaidCustom != null && PaidCustomShown != null && PaidCustomShown();

        /// <summary>[sp-zones] W03 (the owner's rule: a money part switched off is hidden, not greyed), each part on its own switch
        /// (CoinsTexts.AddShown): this page's ADD COINS and its packs with their BUY (Follow.Fill, WalletCard). While the paid
        /// rooms show (PaidCustomShown: RoomsHooks.PaidShown of the game's server) all of it is as lobby_coins.gd shows it;
        /// PaidCustomShown unset: no money part shows. Asked when a page is built or followed, never every frame (the switches'
        /// look-up allocates).</summary>
        public static bool AddShown() => MoneySide(out ServerApi api, out bool calls)
            && CoinsTexts.AddShown(PaidCustomShown(), api != null && api.Feature("buy"), calls);

        /// <summary>W03: the DIAMONDS (the lobby's pill: LobbyWallets.Pill; this page's card with its WITHDRAW): with the paid rooms,
        /// and without them for a player who owns some (CoinsTexts.DiamondsShown; while the server has not said his wallets: who owned
        /// some when it last did, ServerApi.OwnsDiamonds). Asked as AddShown.</summary>
        public static bool DiamondsShown() => MoneySide(out ServerApi api, out bool calls)
            && CoinsTexts.DiamondsShown(PaidCustomShown(), api != null && api.OwnsDiamonds(), calls);

        /// <summary>W03: some money part shows (AddShown, DiamondsShown). None: nothing speaks of money (this page's words then:
        /// CoinsTexts.Said, COINS_SAFE).</summary>
        public static bool MoneyShown() => AddShown() || DiamondsShown();

        /// <summary>This game has its money parts set up (PaidCustomShown is App's); its server, and whether this build may make the
        /// money calls to it (RoomTexts.PaidCallsOn).</summary>
        static bool MoneySide(out ServerApi api, out bool calls)
        {
            api = Api;
            calls = api != null && RoomTexts.PaidCallsOn(ServerApi.BaseUrl());
            return PaidCustomShown != null;
        }

        static ServerApi Api => Services.TryGet(out ServerApi api) ? api : null;

        /// <summary>open_page: the COINS page in `host`'s frame (CoinsFrame.For: the lobby's own when it has one).</summary>
        public static void Open(VisualElement host, string focus = "") => Open(CoinsFrame.For(host), focus);

        /// <summary>open_page: the COINS page in `frame` (UPDATE NEEDED instead when this version is too old).</summary>
        public static void Open(IPopupFrame frame, string focus = "")
        {
            ServerApi api = Api;
            if (api == null)
                return;
            if (api.UpdateNeeded())
            {
                UpdatePanel(frame);
                return;
            }
            PageFocus = focus ?? "";
            UiBox body = frame.OpenPage(CoinsTexts.PAGE_TITLE, false);
            var sc = new UiScroll { name = "CoinsScroll" };
            sc.VerticalScrollMode = UiScroll.ScrollMode.Reserve;      // (the bar's lane kept: nothing moves when it shows)
            UiLayout.SetSizeFlagsVertical(sc, UiLayout.SIZE_EXPAND_FILL);
            UiKit.StyleScroll(sc);
            body.AddChild(sc);
            var root = new UiBox(true) { name = "CoinsPage" };
            root.Separation = 12;
            root.style.marginRight = SCROLL_GAP;                      // (scrollbar_h_separation)
            UiLayout.SetSizeFlagsHorizontal(root, UiLayout.SIZE_EXPAND_FILL);
            sc.Add(root);
            var follow = new Follow(frame, root, sc);
            follow.Fill();
            api.AccountChanged += follow.Later;
            api.CoinsChanged += follow.LaterN;
            api.ConfigChanged += follow.Later;
            api.PaidChanged += follow.Later;                        // (RESTORE COINS greyed while in a paid room)
            Until(frame, root, () =>
            {
                api.AccountChanged -= follow.Later;
                api.CoinsChanged -= follow.LaterN;
                api.ConfigChanged -= follow.Later;
                api.PaidChanged -= follow.Later;
                follow.Gone = true;
            });
            api.FetchMe();
            int openN = api.OpenOrders().Count;
            if (openN > 0)
            {
                CheckNote = CoinsTexts.CheckingNote(openN);
                api.CheckOrders(paidN =>
                {
                    CheckNote = CoinsTexts.CheckedNote(paidN, api.OrdersUnheard);
                    Api?.TellAccountChanged();                       // (the page says it)
                });
            }
            else
            {
                CheckNote = "";
            }
        }

        /// <summary>The phone's back while a coins page or popup is open (Lobby.dialogs.back): false when none is. (In
        /// the lobby's own frame the lobby's back does it.)</summary>
        public static bool Back()
        {
            IPopupFrame f = CoinsFrame.Current;
            if (f == null || f.Modal == null)
                return false;
            f.Back();
            return true;
        }

        /// <summary>PageFollow: keeps the page in step with the server's answers and settings (built again, once a
        /// frame at most, its scroll kept); it goes with the page.</summary>
        sealed class Follow
        {
            readonly IPopupFrame frame;
            readonly UiBox col;
            readonly UiScroll scroll;
            bool asked;
            public bool Gone;

            public Follow(IPopupFrame frame, UiBox col, UiScroll scroll)
            {
                this.frame = frame;
                this.col = col;
                this.scroll = scroll;
            }

            public void Later()
            {
                if (asked || Gone)
                    return;
                asked = true;
                Defer(col, Fill);
            }

            public void LaterN(long _) => Later();

            public void Fill()
            {
                asked = false;
                if (Gone)
                    return;
                float at = scroll.ScrollVertical;
                col.Clear();
                bool add = AddShown();              // [sp-zones] W03: the switches asked once a fill (the server's config or coins turning fills again)
                Wallets(frame, col, add, DiamondsShown());
                if (add)
                    Packs(frame, col);              // [sp-zones] W03: no ADD COINS packs (BUY) while they do not show
                CoinsAccount.Fill(frame, col);
                UiKit.DragScroll(scroll, col);      // (a finger that moves on a pack or a wallet scrolls the page, and taps nothing)
                if (at > 0f)
                    col.schedule.Execute(() => scroll.ScrollVertical = at);
            }
        }

        // ------------------------------------------------------------------ the wallets

        /// <summary>_wallets: the two wallets side by side (CoinsTop), the total (CoinsTotal) with TRANSACTIONS
        /// (CoinsTx), the DIAMONDS hint (CoinsWinHint), why the server cannot be used (CoinsOffline) and what it
        /// closed (CoinsClosed). [sp-zones] Not as Godot (W03, hidden not greyed): the COINS card without ADD COINS while it
        /// does not show (`add`: AddShown), no DIAMONDS card while they do not (`diamonds`: DiamondsShown), and CoinsClosed says
        /// no word of a part that does not show (a maintenance's text always). Neither shows: no word of either (no CoinsTotalHow).</summary>
        static void Wallets(IPopupFrame frame, UiBox col, bool add, bool diamonds)
        {
            ServerApi api = Api;
            var row = new UiBox(false) { name = "CoinsTop" };
            row.Separation = 14;
            col.AddChild(row);
            bool money = add || diamonds;
            row.AddChild(WalletCard(frame, col, false, add, money));
            if (diamonds)
                row.AddChild(WalletCard(frame, col, true));             // [sp-zones] W03: no DIAMONDS card (nor WITHDRAW) while they do not show
            var bar = new UiBox(false) { name = "CoinsTotalRow" };
            bar.Separation = 14;
            col.AddChild(bar);
            var tv = new UiBox(true) { Alignment = UiBox.AlignmentMode.Center };
            tv.Separation = -2;
            UiLayout.SetSizeFlagsHorizontal(tv, UiLayout.SIZE_EXPAND_FILL);
            bar.AddChild(tv);
            var total = UiKit.Label(CoinsTexts.TotalText(api), 24, UiKit.TEXT, "heavy");
            total.name = "CoinsTotal";
            tv.AddChild(total);
            if (money)
            {
                var how = UiKit.Label(CoinsTexts.TOTAL_HOW, 15, UiKit.TEXT_DIM, "bold");
                how.name = "CoinsTotalHow";
                how.style.whiteSpace = WhiteSpace.Normal;
                tv.AddChild(how);
            }
            bar.AddChild(TxButton(frame));
            if (PageFocus == "win")
                col.AddChild(WinHint());
            string note = CoinsTexts.OfflineNote(api);
            if (note != "")
            {
                var l = UiKit.Label(note, 15, UiKit.TEXT_DIM, "bold");
                l.name = "CoinsOffline";
                l.style.whiteSpace = WhiteSpace.Normal;
                col.AddChild(l);
            }
            string shut = CoinsTexts.ClosedWords(api, add && diamonds ? new[] { "buy", "withdraw" }      // [sp-zones] W03
                : add ? new[] { "buy" } : diamonds ? new[] { "withdraw" } : new string[0]);
            if (shut != "" && !api.Closed && !api.NoAccount)
                col.AddChild(ClosedStrip(shut, "CoinsClosed"));
        }

        /// <summary>A page's or popup's follower goes with it (Godot: a node of the page, connected to the autoload
        /// Server): `stop` runs once, when the frame closes or replaces it, or when it leaves the screen.</summary>
        internal static void Until(IPopupFrame frame, VisualElement page, Action stop)
        {
            bool done = false;
            Action once = null;
            EventCallback<DetachFromPanelEvent> detached = null;
            once = () =>
            {
                if (done)
                    return;
                done = true;
                frame.ModalClosed -= once;
                page.UnregisterCallback(detached);
                stop();
            };
            detached = _ => once();
            frame.ModalClosed += once;
            page.RegisterCallback(detached);
        }

        /// <summary>call_deferred: `call` at the next frame (the element's scheduler); at once when the element is on no
        /// panel (a page built off screen, as the tests build them: nothing would run it there).</summary>
        internal static void Defer(VisualElement el, Action call)
        {
            if (el.panel == null)
                call();
            else
                el.schedule.Execute(call);
        }

        /// <summary>A button's drawing again (its canvas: DrawnButton's, a chip's), as queue_redraw.</summary>
        internal static void Redraw(VisualElement b)
        {
            b.MarkDirtyRepaint();
            b.Query<Canvas2D>().ForEach(c => c.QueueRedraw());
        }

        /// <summary>A button that draws itself (`draw` with its size and whether it is held), drawn again when it is
        /// pressed or let go: its StyleBoxes empty.</summary>
        internal static UiButton DrawnButton(string name, Vector2 minSize, Action<ICanvas2D, Vector2, UiButton> draw)
        {
            var b = new UiButton { name = name };
            b.focusable = false;
            b.CustomMinimumSize = minSize;
            foreach (string sn in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                b.AddThemeStyleboxOverride(sn, new StyleBoxEmpty());
            var canvas = new Canvas2D();
            canvas.Draw += ci => draw(ci, ci.Size, b);
            b.Add(canvas);
            bool held = false, off = false;
            b.schedule.Execute(() =>
            {
                if (b.IsPressed() != held || b.Disabled != off)
                {
                    held = b.IsPressed();
                    off = b.Disabled;
                    canvas.QueueRedraw();
                }
            }).Every(0);
            return b;
        }

        internal static readonly string[] BR = { "br" };

        /// <summary>CoinsTx: TRANSACTIONS, a receipt drawn beside its words.</summary>
        static UiButton TxButton(IPopupFrame frame)
        {
            string sub = CoinsTexts.Said(Api, CoinsTexts.TX_SUB);
            UiButton tx = DrawnButton("CoinsTx", new Vector2(300f, 64f), (ci, s, b) =>
            {
                var pts = new List<Vector2>(UiKit.ChamferPoints(new Rect(Vector2.zero, s), 12f, BR));
                ci.DrawColoredPolygon(pts, !b.IsPressed() ? new Color(0.2f, 0.19f, 0.21f, 0.95f) : UiColor.WithAlpha(UiKit.ACCENT, 0.3f));
                pts.Add(pts[0]);
                ci.DrawPolyline(pts, !b.IsPressed() ? UiColor.WithAlpha(UiKit.LINE, 0.18f) : UiKit.ACCENT, 1.5f);
                // a receipt: a slip with lines and a torn foot
                var r = new Rect(new Vector2(20f, s.y * 0.5f - 19f), new Vector2(28f, 36f));
                var slip = new List<Vector2> { r.position, new Vector2(r.xMax, r.y), new Vector2(r.xMax, r.yMax) };
                for (int i = 0; i < 4; i++)
                    slip.Add(new Vector2(r.xMax - (i + 0.5f) * r.width / 4f, r.yMax - (i % 2 == 0 ? 5f : 0f)));
                slip.Add(new Vector2(r.x, r.yMax));
                ci.DrawColoredPolygon(slip, UiKit.TEXT);
                for (int i = 0; i < 4; i++)
                    ci.DrawRect(new Rect(r.position + new Vector2(5f, 7f + i * 6f), new Vector2(18f - (i % 2) * 6f, 2.5f)), UiKit.INK);
                HudDraw.Text(ci, CoinsTexts.TX_TITLE, new Vector2(62f, s.y * 0.5f - 9f), 22, UiKit.TEXT, 0, 0, "heavy");
                HudDraw.Text(ci, sub, new Vector2(62f, s.y * 0.5f + 14f), 13, UiKit.TEXT_DIM, 0, 0, "bold");
            });
            tx.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                CoinsTx.Open(frame);
            };
            return tx;
        }

        /// <summary>_wallet_card: COINS (CoinsWallet_coins: our coin, DEPOSIT, CoinsDepositCount, FOR ENTRY FEES,
        /// ADD COINS: CoinsAddGo, to the packs) or DIAMONDS (CoinsWallet_diamonds: our gem, WINNING, CoinsWinCount,
        /// YOU CAN WITHDRAW THESE, WITHDRAW: CoinsWithdraw). A part the server closed keeps its button, which then
        /// says why (closed_notice). [sp-zones] W03: a card whose button does not show (`button` false: the COINS card's ADD
        /// COINS) does not say that its part is closed, and while no money part shows (`money` false) the COINS card says neither
        /// DEPOSIT nor what the coins are for: they are safe (CoinsTexts.COINS_SAFE).</summary>
        static UiPanel WalletCard(IPopupFrame frame, UiBox col, bool gem, bool button = true, bool money = true)
        {
            ServerApi api = Api;
            var p = new UiPanel { name = gem ? "CoinsWallet_diamonds" : "CoinsWallet_coins" };
            UiLayout.SetSizeFlagsHorizontal(p, UiLayout.SIZE_EXPAND_FILL);
            p.style.flexBasis = 0f;             // (Godot shares the row equally, not what the texts leave of it)
            bool lit = gem && PageFocus == "win";
            Color hue = gem ? CoinsDraw.GEM_BLUE : UiKit.COIN;
            StyleBoxFlat st = UiKit.Chamfer(gem ? CoinsDraw.GEM_PLATE : CoinsDraw.COIN_PLATE, 12, lit ? 3 : 2, UiColor.WithAlpha(hue, lit ? 1f : 0.55f), 18f, BR);
            st.ContentMarginTop = 10f;
            st.ContentMarginBottom = 10f;
            p.AddThemeStyleboxOverride("panel", st);
            var h = new UiBox(false);
            h.Separation = 16;
            p.AddChild(h);
            var icon = new VisualElement { name = gem ? "CoinsBigGem" : "CoinsBigCoin" };
            UiLayout.SetCustomMinimumSize(icon, new Vector2(88f, 88f));
            UiLayout.SetSizeFlagsVertical(icon, UiLayout.SIZE_SHRINK_CENTER);
            UiLayout.SetMouseFilter(icon, UiLayout.MOUSE_FILTER_IGNORE);
            float phase = gem ? CoinsDraw.SHINE_S * 0.5f : 0f;
            var canvas = new Canvas2D();
            canvas.Draw += ci =>
            {
                Vector2 c = ci.Size * 0.5f;
                float t = Mathf.Repeat(UiTime.TicksMs / 1000f + phase, CoinsDraw.SHINE_S);
                if (gem)
                {
                    CoinsDraw.DrawGem(ci, c, 38f);
                    if (t < CoinsDraw.SHINE_LEN)
                        CoinsDraw.DrawGlint(ci, CoinsDraw.GemGlintAt(c, 38f), 22f, t / CoinsDraw.SHINE_LEN);
                }
                else
                {
                    CoinsDraw.DrawCoin(ci, c, 36f);
                    if (t < CoinsDraw.SHINE_LEN)
                        CoinsDraw.DrawShine(ci, c, 36f, t / CoinsDraw.SHINE_LEN);
                }
            };
            icon.Add(canvas);
            CoinsDraw.ShineOn(canvas, phase);
            h.AddChild(icon);
            var nv = new UiBox(true) { Alignment = UiBox.AlignmentMode.Center };
            nv.Separation = -6;
            UiLayout.SetSizeFlagsHorizontal(nv, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(nv);
            var top = new UiBox(false);
            top.Separation = 10;
            nv.AddChild(top);
            top.AddChild(UiKit.Label(gem ? "DIAMONDS" : "COINS", 22, hue, "heavy"));
            if (money)
            {
                var tag = new UiPanel();
                UiLayout.SetSizeFlagsVertical(tag, UiLayout.SIZE_SHRINK_CENTER);
                StyleBoxFlat ts = UiKit.Box(UiColor.WithAlpha(hue, 0.16f), 4, 1, UiColor.WithAlpha(hue, 0.5f), 6f);
                ts.ContentMarginTop = 0f;
                ts.ContentMarginBottom = 0f;
                tag.AddThemeStyleboxOverride("panel", ts);
                tag.AddChild(UiKit.Label(gem ? "WINNING" : "DEPOSIT", 13, hue, "heavy"));
                top.AddChild(tag);
            }
            var n = UiKit.Label(gem ? CoinsTexts.WinText(api) : CoinsTexts.DepositText(api), 60, api.WalletsKnown() ? UiKit.TEXT : UiKit.TEXT_DIM, "number");
            n.name = gem ? "CoinsWinCount" : "CoinsDepositCount";
            nv.AddChild(n);
            string what = gem ? "withdraw" : "buy";
            string why = button ? api.ClosedWhy(what) : "";         // [sp-zones] W03
            var sub = UiKit.Label(why == "" ? (gem ? CoinsTexts.WinSub() : money ? "FOR ENTRY FEES" : CoinsTexts.COINS_SAFE) : ServerApi.CLOSED_TEXT, 15,
                why == "" ? UiKit.TEXT_DIM : UiKit.TEXT, "bold");
            sub.name = gem ? "CoinsWinSub" : "CoinsDepositSub";
            if (gem && CoinsTexts.TestMoney)
                sub.style.whiteSpace = WhiteSpace.Normal;           // (its line there is longer: two lines beside WITHDRAW)
            nv.AddChild(sub);
            if (!button)
                return p;                                           // [sp-zones] W03: no ADD COINS while it does not show
            UiButton go = UiKit.Button(gem ? "WITHDRAW" : "ADD COINS", 20, why == "" ? "primary" : "dark", new Vector2(184f, 60f));
            go.name = gem ? "CoinsWithdraw" : "CoinsAddGo";
            UiLayout.SetSizeFlagsVertical(go, UiLayout.SIZE_SHRINK_CENTER);
            go.Disabled = api.Closed || api.NoAccount;
            go.Pressed += () =>
            {
                if (Api.ClosedWhy(what) != "")
                    ClosedNotice(frame, what, () => Open(frame, PageFocus));
                else if (gem)
                    CoinsAdult.Before(frame, what, () => CoinsWithdraw.Open(frame), () => Open(frame, PageFocus));
                else if (Api.AsksAdult())
                    CoinsAdult.Ask(frame, what, () => OpenAtPacks(frame), () => Open(frame, PageFocus));
                else
                    ScrollTo(col, "CoinsAddHead");
            };
            h.AddChild(go);
            return p;
        }

        /// <summary>ADD COINS' tap after the question ARE YOU 18 OR OLDER? (CoinsAdult; not in Godot): the page again, at the packs.</summary>
        static void OpenAtPacks(IPopupFrame frame)
        {
            Open(frame, PageFocus);
            if (frame.Modal?.Q<UiBox>("CoinsPage") is UiBox col)
                ScrollTo(col, "CoinsAddHead");
        }

        /// <summary>ADD COINS' tap: the page scrolls to the packs' head (a 0.25 s tween of scroll_vertical). A page that opened just now
        /// is waited for until it is laid out (OpenAtPacks), and the head is the one the page has now (Follow.Fill makes it new).</summary>
        static void ScrollTo(UiBox col, string nodeName)
        {
            UiScroll sc = col.GetFirstAncestorOfType<UiScroll>();
            if (sc == null || UiKit.Child(col, nodeName) == null)
                return;
            float from = sc.ScrollVertical, to = float.NaN;
            long t0 = 0;
            IVisualElementScheduledItem item = null;
            item = sc.schedule.Execute(() =>
            {
                Rect head = UiKit.Child(col, nodeName)?.layout ?? Rect.zero;
                if (!float.IsNaN(head.height))
                {
                    if (float.IsNaN(to))
                        t0 = UiTime.TicksMs;
                    to = (int)head.y;
                }
                if (float.IsNaN(to))
                    return;
                float k = Mathf.Clamp01((UiTime.TicksMs - t0) / 250f);
                sc.ScrollVertical = Mathf.Lerp(from, to, k);
                if (k >= 1f)
                    item?.Pause();
            }).Every(0);
        }

        /// <summary>_win_hint: under the cards when the page was opened on the DIAMONDS side (CoinsWinHint): our gem,
        /// WIN DIAMONDS IN PAID CUSTOM ROOMS, and PAID CUSTOM (CoinsPaidGo). Not as Godot (W03): hidden while the paid rooms
        /// are (WinHintShown): it would lead to a tab that is not there.</summary>
        internal static UiPanel WinHint()
        {
            var p = new UiPanel { name = "CoinsWinHint" };
            p.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.88f), 8, 1, UiColor.WithAlpha(CoinsDraw.GEM_BLUE, 0.6f), 14f, BR));
            var h = new UiBox(false);
            h.Separation = 14;
            p.AddChild(h);
            h.AddChild(CoinsDraw.GemIcon(40f));
            var v = new UiBox(true);
            v.Separation = 0;
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(v);
            var t = UiKit.Label(CoinsTexts.WIN_HINT, 21, CoinsDraw.GEM_BLUE, "heavy");
            t.name = "CoinsWinHintText";
            v.AddChild(t);
            var s = UiKit.Label(CoinsTexts.WinHintSub(), 15, UiKit.TEXT, "semi");
            s.name = "CoinsWinHintSub";
            s.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(s);
            UiButton go = UiKit.Button("PAID CUSTOM", 20, "light", new Vector2(210f, UiKit.TOUCH_MIN));
            go.name = "CoinsPaidGo";
            UiLayout.SetSizeFlagsVertical(go, UiLayout.SIZE_SHRINK_CENTER);
            go.Pressed += () => OpenPaidCustom?.Invoke();
            h.AddChild(go);
            UiLayout.SetVisible(p, WinHintShown());
            return p;
        }

        // ------------------------------------------------------------------ ADD COINS

        /// <summary>_packs: ADD COINS (CoinsAddHead): a big card per pack the server sells now (CoinsPacks: 4 in a
        /// row, more on a second row): a pile of coins, "100 COINS", the price, BUY; a tap makes a UPI order and its
        /// PAY page (CoinsBuy). Switched off (or a maintenance), each BUY is greyed and says NOT AVAILABLE RIGHT NOW
        /// (a tap: why). Under them what the payments' check said (CoinsCheckNote), and while coins can be bought who sells them
        /// (CoinsSeller; not in Godot).</summary>
        static void Packs(IPopupFrame frame, UiBox col)
        {
            ServerApi api = Api;
            UiBox head = UiKit.Section(CoinsTexts.ADD_HEAD);
            head.name = "CoinsAddHead";
            col.AddChild(head);
            RealMoney(col, "CoinsRealMoney", 18);
            string why = api.ClosedWhy("buy");
            List<object> list = api.Packs();
            var grid = new UiGrid { name = "CoinsPacks" };
            grid.Columns = CoinsTexts.PackColumns(list.Count);
            grid.HSeparation = 12;
            grid.VSeparation = 12;
            col.AddChild(grid);
            for (int k = 0; k < list.Count; k++)
            {
                var pk = (GDict)list[k];
                int pile = CoinsTexts.PileOf(k, list.Count);
                string id = GV.Str(pk.Get("id", ""));
                string coins = CoinsTexts.PackCoins(pk);
                string price = ServerApi.InrText(pk.Get("inr", 0L));
                bool shutNow = why != "";
                UiButton b = DrawnButton("CoinsBuy_" + id, new Vector2(0f, 236f), (ci, s, btn) => DrawPack(ci, s, btn, pile, coins, price, shutNow));
                UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
                b.Disabled = api.Closed || api.NoAccount;
                UiLayout.SetMeta(b, "closed", shutNow);
                grid.Add(b);
                b.Pressed += () =>
                {
                    if (Api.ClosedWhy("buy") != "")
                        ClosedNotice(frame, "buy", () => Open(frame, PageFocus));
                    else
                        CoinsBuy.Start(frame, id);
                };
            }
            var said = UiKit.Label(CheckNote != "" ? CheckNote : CoinsTexts.PayNote(), 15, CheckNote != "" ? UiKit.TEXT : UiKit.TEXT_DIM, "bold");
            said.name = "CoinsCheckNote";
            said.style.whiteSpace = WhiteSpace.Normal;
            col.AddChild(said);
            if (SellerUrl == "" || why != "" || api.Closed || api.NoAccount)
                return;
            UiButton seller = SocialKit.LinkButton(SELLER_LINK, 17);
            seller.name = "CoinsSeller";
            UiLayout.SetSizeFlagsHorizontal(seller, UiLayout.SIZE_SHRINK_BEGIN);
            seller.Pressed += () =>
            {
                if (Services.TryGet(out IPlatform phone))
                    phone.OpenUrl(SellerUrl);
            };
            col.AddChild(seller);
        }

        /// <summary>The test-world build with money alone: this is a test app, but a pack takes real money (CoinsTexts.RealMoneyLine),
        /// before anything is bought; no line in every other build. The PAY page has it too (CoinsBuy).</summary>
        internal static void RealMoney(UiBox col, string name, int size, float width = 0f)
        {
            string line = CoinsTexts.RealMoneyLine();
            if (line == "")
                return;
            var l = UiKit.Label(line, size, UiKit.BAD, "heavy");
            l.name = name;
            l.style.whiteSpace = WhiteSpace.Normal;
            if (width > 0f)
                l.style.width = width;              // (it wraps in a column that would grow to it)
            col.AddChild(l);
        }

        /// Who sells the coins, his address and hours, and when money comes back: the game's website says it (its page /support).
        public const string SELLER_LINK = "SELLER AND REFUNDS";

        /// <summary>That page's address, "" while the game has no website and in a build that opens no page (no link then). A test may
        /// set it.</summary>
        public static string SellerUrl = ServerConfig.MayOpenPage ? SellerPage(LegalTexts.DOMAIN) : "";

        public static string SellerPage(string domain) => domain == "" ? "" : "https://" + domain + "/support";

        static GradientTexture2D packGlow;

        /// <summary>A pack card's drawing: the chamfered plate with a warm glow, its pile, "100 COINS", the price and
        /// BUY (greyed: NOT AVAILABLE RIGHT NOW when the server closed it, BUY when the button is off).</summary>
        static void DrawPack(ICanvas2D ci, Vector2 s, UiButton b, int pile, string coins, string price, bool shut)
        {
            var r = new Rect(Vector2.zero, s);
            var pts = new List<Vector2>(UiKit.ChamferPoints(r, 14f, BR));
            Color top = !b.IsPressed() ? new Color(0.2f, 0.14f, 0.05f, 0.96f) : UiColor.WithAlpha(UiKit.TEXT, 0.98f);
            ci.DrawColoredPolygon(pts, top);
            packGlow ??= UiKit.RadialGlow(new Color(1f, 0.78f, 0.2f, 0.28f));
            ci.DrawTextureRect(packGlow.Texture, new Rect(s.x * 0.5f - 90f, -30f, 180f, 150f), Color.white);
            pts.Add(pts[0]);
            ci.DrawPolyline(pts, b.IsPressed() ? UiKit.TEXT : UiColor.WithAlpha(UiKit.LINE, 0.34f), 1.5f);
            CoinsDraw.DrawPile(ci, new Vector2(s.x * 0.5f, 96f), pile);
            HudDraw.Text(ci, coins, new Vector2(s.x * 0.5f, 124f), 26, UiKit.TEXT, 1, 0, "heavy");
            HudDraw.Text(ci, price, new Vector2(s.x * 0.5f, 158f), 30, UiKit.TEXT, 1, 0, "number");
            var buy = new Rect(12f, s.y - 60f, s.x - 24f, 48f);
            if (shut || b.Disabled)
            {
                ci.DrawRect(buy, UiColor.WithAlpha(UiKit.SLATE_LO, 0.92f));
                if (shut)
                    HudDraw.Text(ci, Fit(ci, ServerApi.CLOSED_TEXT, buy.width - 12f, 16, "heavy"), buy.center, 16, UiKit.TEXT_DIM, 1, 0, "heavy");
                else
                    HudDraw.Text(ci, "BUY", buy.center, 24, UiKit.TEXT_DIM, 1, 0, "heavy");
                return;
            }
            ci.DrawRect(buy, b.IsPressed() ? UiColor.Darkened(UiKit.ACCENT_FILL, 0.15f) : UiKit.ACCENT_FILL);
            ci.DrawRect(new Rect(buy.x, buy.yMax - 3f, buy.width, 3f), UiKit.ACCENT_EDGE);
            HudDraw.Text(ci, "BUY", buy.center, 24, UiKit.ON_ACCENT, 1, 0, "heavy");
        }

        /// <summary>RoomList.fit: `t` cut (with "...") to `w` px.</summary>
        public static string Fit(ICanvas2D ci, string t, float w, int size, string kind)
        {
            if (HudDraw.TextWidth(ci, t, size, kind) <= w)
                return t;
            while (t.Length > 1 && HudDraw.TextWidth(ci, t + "...", size, kind) > w)
                t = t.Substring(0, t.Length - 1);
            return GStr.StripEdges(t) + "...";
        }

        // ------------------------------------------------------------------ closed parts, UPDATE NEEDED

        /// <summary>closed_strip: a plate that says NOT AVAILABLE RIGHT NOW and why (`why`).</summary>
        public static UiPanel ClosedStrip(string why, string nodeName = "ClosedNote")
        {
            var p = new UiPanel { name = nodeName };
            UiLayout.SetMouseFilter(p, UiLayout.MOUSE_FILTER_IGNORE);
            p.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.88f), 8, 2, UiColor.WithAlpha(UiKit.LINE, 0.34f), 14f, BR));
            var h = new UiBox(false);
            h.Separation = 14;
            UiLayout.SetMouseFilter(h, UiLayout.MOUSE_FILTER_IGNORE);
            p.AddChild(h);
            h.AddChild(CoinsDraw.MarkIcon("closed", 40f));
            var v = new UiBox(true);
            v.Separation = 0;
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            v.style.flexBasis = 0f;             // WrapsInItsShare (LobbyWallets)
            UiLayout.SetMouseFilter(v, UiLayout.MOUSE_FILTER_IGNORE);
            h.AddChild(v);
            v.AddChild(UiKit.Label(ServerApi.CLOSED_TEXT, 20, UiKit.TEXT, "heavy"));
            var t = UiKit.Label(why, 16, UiKit.TEXT, "semi");
            t.name = "ClosedWhy";
            t.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(t);
            return p;
        }

        /// <summary>closed_notice: NOT AVAILABLE RIGHT NOW and why in a popup (ClosedNotice); OK, X and back go to
        /// `back` (the page it was on) when given.</summary>
        public static void ClosedNotice(IPopupFrame frame, string what, Action back = null)
        {
            string why = Api?.ClosedWhy(what) ?? "";
            UiBox v = frame.OpenModal(ServerApi.CLOSED_TEXT, 680f);
            v.name = "ClosedNotice";
            if (back != null)
                frame.OnBack = back;
            var h = new UiBox(false);
            h.Separation = 18;
            v.AddChild(h);
            h.AddChild(CoinsDraw.MarkIcon("closed", 56f));
            var t = UiKit.Label(why != "" ? why : ServerApi.MAINTENANCE_TEXT, 21, UiKit.TEXT, "semi");
            t.name = "NoticeText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(540f, 0f));
            UiLayout.SetSizeFlagsHorizontal(t, UiLayout.SIZE_EXPAND_FILL);
            t.style.flexBasis = 0f;             // WrapsInItsShare: the room right of the icon
            h.AddChild(t);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            v.AddChild(row);
            UiButton ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, UiKit.TOUCH_MIN));
            ok.name = "NoticeOk";
            ok.Pressed += frame.Back;
            row.AddChild(ok);
        }

        /// <summary>update_panel: UPDATE NEEDED (UpdateNeeded): what to do, that the coins and diamonds are safe;
        /// UPDATE (UpdateGo) opens the server's link when it sent one, LATER closes.</summary>
        public static void UpdatePanel(IPopupFrame frame)
        {
            ServerApi api = Api;
            UiBox v = frame.OpenModal(ServerApi.UPDATE_TITLE, 720f);
            v.name = "UpdateNeeded";
            var h = new UiBox(false);
            h.Separation = 20;
            v.AddChild(h);
            h.AddChild(CoinsDraw.MarkIcon("update", 72f));
            var tv = new UiBox(true);
            tv.Separation = 8;
            UiLayout.SetSizeFlagsHorizontal(tv, UiLayout.SIZE_EXPAND_FILL);
            tv.style.flexBasis = 0f;            // WrapsInItsShare
            h.AddChild(tv);
            var t = UiKit.Label(ServerApi.UPDATE_TEXT, 20, UiKit.TEXT, "semi");
            t.name = "UpdateText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(560f, 0f));
            tv.AddChild(t);
            string url = api?.UpdateUrl() ?? "";
            var o = UiKit.Label(url != "" ? ServerApi.UPDATE_OFFLINE : LobbyWallets.NEW_VERSION + ServerApi.UPDATE_OFFLINE, 17, UiKit.TEXT_DIM, "bold");
            o.name = "UpdateOffline";
            o.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(o, new Vector2(560f, 0f));
            tv.AddChild(o);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            UiButton later = UiKit.Button(url != "" ? "LATER" : "OK", 20, url != "" ? "light" : "primary", new Vector2(190f, UiKit.TOUCH_MIN));
            later.name = "UpdateLater";
            later.Pressed += frame.CloseModal;
            row.AddChild(later);
            if (url != "")
            {
                UiButton go = UiKit.Button("UPDATE", 22, "primary", new Vector2(230f, UiKit.TOUCH_MIN));
                go.name = "UpdateGo";
                go.Pressed += () =>
                {
                    string link = Api?.UpdateUrl() ?? "";
                    if (link != "")
                        Application.OpenURL(link);
                };
                row.AddChild(go);
            }
        }
    }
}
