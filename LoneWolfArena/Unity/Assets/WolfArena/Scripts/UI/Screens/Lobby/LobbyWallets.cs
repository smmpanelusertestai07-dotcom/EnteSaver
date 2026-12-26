using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// The lobby's half of scripts/lobby_coins.gd (main): the wallet bar right of the player card (pill, wallet_pill:
    /// COINS and DIAMONDS from the game's server, a tap opens the COINS page through LobbyHooks.OpenCoins), the one
    /// quiet notice line under it (notice_line, notice_now, notice_tap: UPDATE NEEDED, the maintenance, the owner's
    /// notice), the UPDATE NEEDED panel (update_panel), NOT AVAILABLE RIGHT NOW (closed_strip, closed_notice) and their
    /// round marks (mark_icon, draw_mark), our coin and gem (draw_coin, draw_gem). The COINS page itself is the coins
    /// lane's. The pills' shine and bursts are PillFx (the wardrobe lane's, over each pill: WalletPill). Not here: the
    /// recovery code's dot (waiting_code).
    /// The server is read when the lobby asks (Follow, 4 times a second), not through its signals: nothing is left
    /// connected to it when the lobby goes.
    /// [sp-zones] Not as Godot (the owner's rule W03: a money part switched off is hidden, not greyed): the DIAMONDS pill
    /// shows while the paid rooms do, and always for a player who owns diamonds (CoinsPage.DiamondsShown), followed with the
    /// wallets.
    /// </summary>
    public static class LobbyWallets
    {
        public static readonly Color COIN_DARK = new Color(0.45f, 0.28f, 0f);
        public const float GEM_BIG_FILL = 0.70f * 0.94f;
        public const float GEM_SMALL_FILL = 0.94f * 0.94f;
        public static readonly Color GEM_BLUE = new Color(0.45f, 0.82f, 1f);        // the DIAMONDS' words and numbers
        public static readonly Color GEM_EDGE = new Color(0.06f, 0.33f, 0.62f);     // the gem "+" square's lower edge

        static ServerApi Server => Services.TryGet<ServerApi>(out var s) ? s : null;

        // ---------------------------------------------------------------- our coin and gem

        static readonly Vector2[] fang = new Vector2[3];

        /// <summary>draw_coin: "Our coin: a gold disc with a darker rim and an inner ring around a small fang mark, `r`
        /// its radius, centred on `c`."</summary>
        public static void DrawCoin(ICanvas2D ci, Vector2 c, float r)
        {
            HudDraw.Disk(ci, c + new Vector2(0f, r * 0.14f), r, COIN_DARK);     // (its edge, seen under it)
            HudDraw.Disk(ci, c, r, UiKit.GOLD_EDGE);
            HudDraw.Disk(ci, c, r * 0.84f, UiKit.GOLD);
            HudDraw.Ring(ci, c, r * 0.6f, UiKit.GOLD_EDGE, Math.Max(1.5f, r * 0.1f));
            float k = r * 0.3f;
            fang[0] = c + new Vector2(-k, -k * 0.75f);
            fang[1] = c + new Vector2(k, -k * 0.75f);
            fang[2] = c + new Vector2(0f, k * 1.15f);
            ci.DrawColoredPolygon(fang, UiKit.GOLD_EDGE);
        }

        /// <summary>draw_gem: "Our gem (a DIAMOND: the WINNING wallet) centred on `c`, `r` as draw_coin's: 2.2 r across
        /// [...], 1.9 r high" (icons/gem.png from 20 px up, else gem_small.png).</summary>
        public static void DrawGem(ICanvas2D ci, Vector2 c, float r, float alpha = 1f)
        {
            bool big = r >= 20f;
            float fill = big ? GEM_BIG_FILL : GEM_SMALL_FILL;
            float side = 2.2f * r / fill;
            float dy = side * 0.07f * (big ? 0.70f : 0.94f);       // (the gem sits a little low in its picture)
            var tex = UiKit.IconTexture(big ? "gem" : "gem_small");
            if (tex != null)
                ci.DrawTextureRect(tex, new Rect(c - new Vector2(side * 0.5f, side * 0.5f + dy), new Vector2(side, side)), new Color(1f, 1f, 1f, alpha));
        }

        // ---------------------------------------------------------------- the wallet bar

        /// <summary>pill: "The top bar's two wallets (WalletBar, BAR_W wide, placed by the lobby at BAR_X): COINS
        /// (CoinPill: the DEPOSIT wallet) and DIAMONDS (GemPill: the WINNING wallet) side by side." [sp-zones] W03: the
        /// DIAMONDS pill hidden (not greyed) while they do not show (FollowMoney); the COINS pill keeps its place.</summary>
        public static VisualElement Pill(Lobby lobby)
        {
            var bar = new VisualElement { name = "WalletBar", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(bar, new Vector2(LobbyRules.BAR_W, UiKit.TOUCH_MIN));
            var coins = WalletPill(lobby, false);
            Lobby.Place(coins, 0f, 0f, LobbyRules.PILL_W, UiKit.TOUCH_MIN);
            bar.Add(coins);
            var gems = WalletPill(lobby, true);
            Lobby.Place(gems, LobbyRules.PILL_W + LobbyRules.PILL_GAP, 0f, LobbyRules.PILL_W, UiKit.TOUCH_MIN);
            bar.Add(gems);
            UiLayout.SetVisible(gems, CoinsPage.DiamondsShown());    // [sp-zones] W03
            return bar;
        }

        /// <summary>[sp-zones] W03: the DIAMONDS pill (GemPill) of the wallet bar `bar` shown while the diamonds are
        /// (CoinsPage.DiamondsShown), else hidden, and drawn again when it comes back (FollowWallets asks 4 times a second).</summary>
        public static void FollowMoney(VisualElement bar)
        {
            if (bar == null || !(UiKit.Child(bar, "GemPill") is UiButton gems))
                return;
            bool on = CoinsPage.DiamondsShown();
            if (UiLayout.IsVisible(gems) == on)
                return;
            UiLayout.SetVisible(gems, on);
            if (on)
                CoinsPage.Redraw(gems);
        }

        static readonly System.Collections.Generic.List<Vector2> pillFrame = new System.Collections.Generic.List<Vector2>(8);

        /// <summary>wallet_pill: "One wallet's pill: its icon, its count from the server, live [...], and a "+" at its
        /// right end. A tap opens the COINS page (the diamonds' on its DIAMONDS side)." FULL while the server is
        /// full; the count dim until the server said both wallets.</summary>
        public static UiButton WalletPill(Lobby lobby, bool gem)
        {
            var b = lobby.DrawnButton(gem ? "GemPill" : "CoinPill", (ci, btn) =>
            {
                var s = ci.Size;
                var plate = new Rect(0f, 8f, s.x, s.y - 16f);
                var pts = UiKit.ChamferPoints(plate, 8f, new[] { "br" });
                ci.DrawColoredPolygon(pts, new Color(0f, 0f, 0f, btn.IsPressed() ? 0.82f : 0.62f));
                pillFrame.Clear();
                pillFrame.AddRange(pts);
                pillFrame.Add(pts[0]);
                var lit = gem ? GEM_BLUE : UiKit.ACCENT;
                ci.DrawPolyline(pillFrame, btn.IsPressed() ? UiColor.WithAlpha(lit, 0.9f) : new Color(1f, 1f, 1f, 0.2f), 1f);
                var ic = new Vector2(21f, s.y * 0.5f - 1f);
                if (gem)
                    DrawGem(ci, ic, 11.5f);
                else
                    DrawCoin(ci, ic, 12f);
                string t = WalletText(gem);
                float room = s.x - 72f;
                int fs = HudDraw.TextWidth(ci, t, 22, "number") <= room ? 22 : 17;
                var server = Server;
                HudDraw.Text(ci, Fit(ci, t, room, fs, "number"), new Vector2(38f, s.y * 0.5f), fs,
                    server != null && server.WalletsKnown() ? UiKit.TEXT : UiKit.TEXT_DIM, 0, 0, "number");
                // the "+"
                var sq = new Rect(s.x - 30f, s.y * 0.5f - 11f, 22f, 22f);
                ci.DrawRect(sq, lit);
                ci.DrawRect(new Rect(sq.position + new Vector2(0f, 19f), new Vector2(22f, 3f)), gem ? GEM_EDGE : UiKit.ACCENT_EDGE);
                ci.DrawRect(new Rect(sq.center + new Vector2(-6f, -2f), new Vector2(12f, 4f)), UiKit.INK);
                ci.DrawRect(new Rect(sq.center + new Vector2(-2f, -6f), new Vector2(4f, 12f)), UiKit.INK);
                if (!gem && WaitingCode())
                    HudDraw.Disk(ci, new Vector2(s.x - 7f, 12f), 5f, UiKit.ACCENT);
            });
            b.tooltip = gem ? "DIAMONDS" : "COINS";
            b.CustomMinimumSize = new Vector2(LobbyRules.PILL_W, UiKit.TOUCH_MIN);
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                lobby.OpenCoins(gem ? "win" : "");
            };
            b.Add(new PillFx(lobby, gem));      // its shine and bursts, over its drawing (PillFx: the wardrobe lane's)
            return b;
        }

        /// <summary>waiting_code: "Whether a recovery code waits on this phone to be written down (the pill's dot, the
        /// page's box)."</summary>
        public static bool WaitingCode()
        {
            var server = Server;
            return server != null && Services.TryGet<Cloud>(out var cloud) && cloud != null && cloud.MyId.Length != 0
                && server.KeptRecovery(cloud.MyId).Length != 0;
        }

        /// <summary>What a pill shows: "FULL" while the server is full, else its wallet (deposit_text / win_text:
        /// "--" until the server said both).</summary>
        public static string WalletText(bool gem)
        {
            var server = Server;
            if (server == null)
                return "--";
            if (server.Full)
                return "FULL";
            return server.WalletText(gem ? server.WinCoins : server.DepositCoins);
        }

        /// <summary>RoomList.fit: `t` cut to `room` px at `size` with "…" when it is wider.</summary>
        public static string Fit(ICanvas2D ci, string t, float room, int size, string kind)
        {
            if (string.IsNullOrEmpty(t) || HudDraw.TextWidth(ci, t, size, kind) <= room)
                return t ?? "";
            for (int n = t.Length - 1; n > 0; n--)
            {
                string cut = t.Substring(0, n) + "…";
                if (HudDraw.TextWidth(ci, cut, size, kind) <= room)
                    return cut;
            }
            return "…";
        }

        // ---------------------------------------------------------------- the notice line

        /// UPDATE NEEDED without the server's address of the update: where the new version is (this game's website once it has one).
        public const string NEW_VERSION = LegalTexts.DOMAIN == "" ? "GET THE NEW VERSION WHERE YOU GOT THE GAME. " : "GET THE NEW VERSION FROM " + LegalTexts.DOMAIN + ". ";

        /// Not in Godot: this phone's recovery code was used on another phone (ServerApi.Closed). Its player must not have to find
        /// that out by himself: the page COINS says what to do (CoinsTexts.MOVED_TEXT).
        public const string MOVED_LINE = "COINS MOVED TO ANOTHER PHONE. NOT YOU? OPEN COINS";

        /// <summary>notice_now of the app's server ("" none without one); not in Godot: a moved account's line ("moved"), which only
        /// UPDATE NEEDED comes before.</summary>
        public static (string kind, string text) NoticeNow()
        {
            var server = Server;
            if (server == null)
                return ("", "");
            if (server.Closed && !server.AccountBlocked && !server.UpdateNeeded())
                return ("moved", MOVED_LINE);
            return LobbyRules.NoticeNow(server.UpdateNeeded(), server.Maintenance(), server.Notice());
        }

        /// <summary>
        /// notice_line: "The lobby's one quiet line under the wallet bar (LobbyNotice, notice_w wide; hidden when it has
        /// nothing to say): UPDATE NEEDED (a tap: the panel), else the maintenance (the paid parts closed: the server's
        /// text), else the owner's notice (cfg.notice). [...] a tap shows the whole text."
        /// </summary>
        public static UiButton NoticeLine(Lobby lobby)
        {
            var b = lobby.DrawnButton("LobbyNotice", (ci, btn) =>
            {
                var said = NoticeNow();
                if (said.text.Length == 0)
                    return;
                var s = ci.Size;
                var strip = new Rect(0f, LobbyRules.NOTICE_STRIP_Y, s.x, LobbyRules.NOTICE_STRIP_H);
                var pts = UiKit.ChamferPoints(strip, 7f, new[] { "br" });
                ci.DrawColoredPolygon(pts, new Color(0f, 0f, 0f, btn.IsPressed() ? 0.72f : 0.5f));
                bool notice = said.kind == "notice";
                ci.DrawRect(new Rect(strip.position, new Vector2(3f, strip.height)), notice ? UiKit.TEXT : UiKit.ACCENT);
                DrawMark(ci, new Vector2(19f, strip.center.y), 9f, notice ? "notice" : said.kind == "update" ? "update" : "closed");
                HudDraw.Text(ci, Fit(ci, said.text, strip.width - 42f, 15, "bold"), new Vector2(34f, strip.center.y), 15,
                    notice ? UiKit.TEXT : UiKit.ACCENT, 0, 0, "bold");
            });
            b.CustomMinimumSize = new Vector2(LobbyRules.BAR_W, UiKit.TOUCH_MIN);
            b.Pressed += () => NoticeTap(lobby);
            UiLayout.SetVisible(b, NoticeNow().text.Length != 0);
            return b;
        }

        /// <summary>NoticeFollow.follow: the line shows only while it has something to say, and is drawn again with
        /// what it says now (the lobby calls it 4 times a second).</summary>
        public static void Follow(Lobby lobby, ref string kind, ref string text)
        {
            var said = NoticeNow();
            if (string.Equals(said.kind, kind, StringComparison.Ordinal) && string.Equals(said.text, text, StringComparison.Ordinal))
                return;
            kind = said.kind;
            text = said.text;
            UiLayout.SetVisible(lobby.NoticeLine, said.text.Length != 0);
            lobby.RedrawOf(lobby.NoticeLine);
        }

        static ServerApi followed;      // the server whose AccountChanged the pills follow
        static int accountTurns;        // how many times it said so

        static void OnAccount() => accountTurns++;

        /// <summary>How many times `server` said its account changed (ServerApi.AccountChanged: the ledger, the
        /// recovery code), followed from the first call on.</summary>
        static int AccountTurns(ServerApi server)
        {
            if (server != followed)
            {
                if (followed != null)
                    followed.AccountChanged -= OnAccount;
                followed = server;
                if (server != null)
                    server.AccountChanged += OnAccount;
            }
            return accountTurns;
        }

        /// <summary>The pills follow the server (Server.coins_changed, account_changed, full_changed): drawn again when
        /// what they show changed (`seen`: what they showed last; `account` the account's changes, which bring or take
        /// the recovery code's dot).</summary>
        public static void FollowWallets(Lobby lobby, ref (long deposit, long win, bool known, bool full, int account) seen)
        {
            FollowMoney(lobby.WalletBar);                                // [sp-zones] W03: the DIAMONDS pill follows the money switch
            var server = Server;
            var now = server == null ? (-1L, -1L, false, false, AccountTurns(null))
                : (server.DepositCoins, server.WinCoins, server.WalletsKnown(), server.Full, AccountTurns(server));
            if (now == seen)
                return;
            seen = now;
            if (lobby.WalletBar == null)
                return;
            for (int i = 0; i < lobby.WalletBar.childCount; i++)
                if (lobby.WalletBar[i] is UiButton pill)
                    lobby.RedrawOf(pill);
        }

        /// <summary>notice_tap: "A tap on the lobby's line: the UPDATE NEEDED panel, the maintenance's notice, or the
        /// whole notice." A moved account's: the COINS page.</summary>
        public static void NoticeTap(Lobby lobby)
        {
            UiKit.Play("ui_click", -4.0);
            var said = NoticeNow();
            if (said.kind == "update")
                UpdatePanel(lobby);
            else if (said.kind == "maintenance")
                ClosedNotice(lobby, "");
            else if (said.kind == "notice")
                lobby.Dialogs.Notice("NOTICE", Server?.Notice() ?? "");
            else if (said.kind == "moved")
                lobby.OpenCoins();
        }

        // ---------------------------------------------------------------- NOT AVAILABLE, UPDATE NEEDED

        // WrapsInItsShare: an EXPAND child that holds wrapping text starts from no width (flex-basis 0) and takes the
        // room left, as Godot gives an EXPAND child its minimum size plus a share of the room (an autowrapped label's
        // minimum is its custom_minimum_size, not its text's one-line width); from its text's one-line width (flex
        // basis auto) the words would run out of the panel instead of wrapping in it.

        /// <summary>closed_strip: "A part the server closed (Server.closed_why: a maintenance, or the part switched off):
        /// a plate that says NOT AVAILABLE RIGHT NOW and why (`why`, the server's own text when it sent one)."</summary>
        public static UiPanel ClosedStrip(string why, string nodeName = "ClosedNote")
        {
            var p = new UiPanel { name = nodeName, pickingMode = PickingMode.Ignore };
            p.AddThemeStyleboxOverride("panel", UiKit.Chamfer(new Color(0.15f, 0.1f, 0.02f, 0.95f), 8, 2,
                UiColor.WithAlpha(UiKit.ACCENT, 0.85f), 14f, new[] { "br" }));
            var h = new UiBox(false) { pickingMode = PickingMode.Ignore };
            h.Separation = 14;
            p.Add(h);
            h.AddChild(MarkIcon("closed", 40f));
            var v = new UiBox(true) { pickingMode = PickingMode.Ignore };
            v.Separation = 0;
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            v.style.flexBasis = 0f;     // WrapsInItsShare
            h.AddChild(v);
            v.AddChild(UiKit.Label(ServerApi.CLOSED_TEXT, 20, UiKit.ACCENT, "heavy"));
            var t = UiKit.Label(why, 17, UiKit.TEXT, "semi");
            t.name = "ClosedWhy";
            t.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(t);
            return p;
        }

        /// <summary>closed_notice: "A tap on a part the server closed: NOT AVAILABLE RIGHT NOW and why in a popup
        /// (ClosedNotice); OK, X and back go to `back` (the page it was on) when given."</summary>
        public static void ClosedNotice(Lobby lobby, string what, Action back = null)
        {
            string why = Server?.ClosedWhy(what ?? "") ?? "";
            var v = lobby.Dialogs.OpenModal(ServerApi.CLOSED_TEXT, 680f);
            v.name = "ClosedNotice";
            if (back != null)
                lobby.Dialogs.OnBack = back;
            var h = new UiBox(false);
            h.Separation = 18;
            v.AddChild(h);
            h.AddChild(MarkIcon("closed", 56f));
            var t = UiKit.Label(why.Length != 0 ? why : ServerApi.MAINTENANCE_TEXT, 21, UiKit.TEXT, "semi");
            t.name = "NoticeText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(540f, 0f));
            UiLayout.SetSizeFlagsHorizontal(t, UiLayout.SIZE_EXPAND_FILL);
            t.style.flexBasis = 0f;     // WrapsInItsShare
            h.AddChild(t);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            v.AddChild(row);
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(190f, UiKit.TOUCH_MIN));
            ok.name = "NoticeOk";
            ok.Pressed += lobby.Dialogs.Back;
            row.AddChild(ok);
        }

        /// <summary>
        /// update_panel: "UPDATE NEEDED (UpdateNeeded) over an online part (COINS, the CUSTOM ROOM page, online START)
        /// when the server asks for a newer version (Server.update_needed): what to do, that the coins and diamonds are
        /// safe, that PRACTICE and PLAY WITHOUT INTERNET still work; UPDATE (UpdateGo) opens the server's link when it
        /// sent one (an https address [...]), LATER closes." Not as Godot (OWNER CHANGE 15 Dec): the line that still works
        /// says TRAINING (ServerApi.UPDATE_OFFLINE), as PLAY WITHOUT INTERNET is hidden.
        /// </summary>
        public static void UpdatePanel(Lobby lobby)
        {
            var v = lobby.Dialogs.OpenModal(ServerApi.UPDATE_TITLE, 720f);
            v.name = "UpdateNeeded";
            var h = new UiBox(false);
            h.Separation = 20;
            v.AddChild(h);
            h.AddChild(MarkIcon("update", 72f));
            var tv = new UiBox(true);
            tv.Separation = 8;
            UiLayout.SetSizeFlagsHorizontal(tv, UiLayout.SIZE_EXPAND_FILL);
            tv.style.flexBasis = 0f;    // WrapsInItsShare
            h.AddChild(tv);
            var t = UiKit.Label(ServerApi.UPDATE_TEXT, 20, UiKit.TEXT, "semi");
            t.name = "UpdateText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(560f, 0f));
            tv.AddChild(t);
            string url = Server?.UpdateUrl() ?? "";
            var o = UiKit.Label(url.Length != 0 ? ServerApi.UPDATE_OFFLINE : NEW_VERSION + ServerApi.UPDATE_OFFLINE,
                17, UiKit.TEXT_DIM, "bold");
            o.name = "UpdateOffline";
            o.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(o, new Vector2(560f, 0f));
            tv.AddChild(o);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            var later = UiKit.Button(url.Length != 0 ? "LATER" : "OK", 20, url.Length != 0 ? "light" : "primary", new Vector2(190f, UiKit.TOUCH_MIN));
            later.name = "UpdateLater";
            later.Pressed += lobby.Dialogs.CloseModal;
            row.AddChild(later);
            if (url.Length != 0)
            {
                var go = UiKit.Button("UPDATE", 22, "primary", new Vector2(230f, UiKit.TOUCH_MIN));
                go.name = "UpdateGo";
                go.Pressed += () =>
                {
                    string link = Server?.UpdateUrl() ?? "";
                    if (link.StartsWith("https://", StringComparison.Ordinal))
                        Application.OpenURL(link);
                };
                row.AddChild(go);
            }
        }

        /// <summary>mark_icon: "A round mark: "closed" (a "!" on yellow), "update" (an arrow down into a tray, on
        /// yellow), "notice" (an "i" on white), `px` square."</summary>
        public static VisualElement MarkIcon(string kind, float px)
        {
            var holder = new VisualElement { name = "Mark_" + kind, pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(holder, new Vector2(px, px));
            UiLayout.SetSizeFlagsVertical(holder, UiLayout.SIZE_SHRINK_CENTER);
            var c = new Canvas2D();
            c.Draw += ci => DrawMark(ci, ci.Size * 0.5f, px * 0.46f, kind);
            holder.Add(c);
            return holder;
        }

        static readonly Vector2[] arrow = new Vector2[3];

        /// <summary>draw_mark: the round mark of `kind` centred on `c`, `r` its radius.</summary>
        public static void DrawMark(ICanvas2D ci, Vector2 c, float r, string kind)
        {
            var col = kind == "notice" ? UiKit.TEXT : UiKit.ACCENT;
            HudDraw.Disk(ci, c, r, col);
            HudDraw.Ring(ci, c, r * 0.86f, UiColor.WithAlpha(UiKit.INK, 0.25f), Math.Max(1f, r * 0.06f));
            float u = r / 10f;
            switch (kind)
            {
                case "update":
                    ci.DrawRect(new Rect(c + new Vector2(-1.4f, -6.5f) * u, new Vector2(2.8f, 7.5f) * u), UiKit.INK);
                    arrow[0] = c + new Vector2(-4.4f, 0f) * u;
                    arrow[1] = c + new Vector2(4.4f, 0f) * u;
                    arrow[2] = c + new Vector2(0f, 4.6f) * u;
                    ci.DrawColoredPolygon(arrow, UiKit.INK);
                    ci.DrawRect(new Rect(c + new Vector2(-5.5f, 5.4f) * u, new Vector2(11f, 1.8f) * u), UiKit.INK);
                    break;
                case "notice":
                    ci.DrawCircle(c + new Vector2(0f, -4.6f) * u, 1.5f * u, UiKit.INK);
                    ci.DrawRect(new Rect(c + new Vector2(-1.3f, -1.8f) * u, new Vector2(2.6f, 7.6f) * u), UiKit.INK);
                    break;
                default:
                    ci.DrawRect(new Rect(c + new Vector2(-1.4f, -6.2f) * u, new Vector2(2.8f, 8f) * u), UiKit.INK);
                    ci.DrawCircle(c + new Vector2(0f, 4.6f) * u, 1.6f * u, UiKit.INK);
                    break;
            }
        }
    }
}
