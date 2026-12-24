using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// The coins' popups other screens open: NOT ENOUGH COINS (scripts/lobby_coins.gd not_enough), the ENTRY FEE
    /// question of a paid room (confirm_fee, fee_fill, FeeFollow), SERVER IS FULL (PillFx._on_full, full_told) and what
    /// the bare lobby says (process: COINS RESTORED, the WELCOME BONUS: show_bonus).
    /// ENTRY POINTS for the lobby and the rooms (namespace WolfArena.UI; `host` the lobby's UI layer, as
    /// CoinsPage.Open's): CoinsPopups.NotEnough(host, need, back), CoinsPopups.ConfirmFee(host, card, onOk, back),
    /// CoinsPopups.FullNotice(host), CoinsPopups.BareLobby(host, busy) (every frame while nothing is open over the
    /// lobby: lobby_bare; `busy`: busy_for_invites); CoinsTexts.ShortOf / FeeText / FeeSplitText say the same words
    /// without a popup.
    /// </summary>
    public static class CoinsPopups
    {
        /// <summary>full_told: the SERVER IS FULL notice was shown this run.</summary>
        public static bool FullTold;

        /// <summary>PaidInvitesNow: how long one answer of the paid rooms' switch is kept for the lobby's every-frame check
        /// (the switch's look-up allocates: never every frame).</summary>
        public const long PAID_RECHECK_MS = 1000;

        static long paidAskedAt;
        static bool paidAsked, paidWas;
        static Func<bool> paidAskedOf;                  // the switch PaidInvitesNow asked last (another one: asked at once)

        static ServerApi Api => Services.TryGet(out ServerApi api) ? api : null;

        /// <summary>
        /// Not as Godot (the owner's rule W03, Unity only: a money part that is switched off is HIDDEN, not greyed; Godot shows
        /// them always): the paid challenge invites (lobby_coins.gd process's invites and show_invite: PaidInvitePopup) and
        /// Settings > ONLINE's "Paid challenge invites" row show only while the paid rooms do: CoinsPage.PaidCustomShown,
        /// which App/RoomsIntegration.cs sets to RoomsHooks.PaidShown of the game's server (its paid switch on and this
        /// build may make the paid calls: a player build's live server gets none while ServerConfig.LiveWrites is off).
        /// Unset: hidden. Asked when a page is built (and RowWhilePaid follows it); every frame through PaidInvitesNow.
        /// </summary>
        public static bool PaidInvitesShown() => CoinsPage.PaidCustomShown != null && CoinsPage.PaidCustomShown();

        /// <summary>A row of an open settings page that shows only while the paid rooms do (PaidInvitesShown): `build` makes it, right
        /// under the row `above`, now or as soon as the server's settings switch them on; switched off, it goes. It is followed
        /// while `above` is on the page.</summary>
        public static void RowWhilePaid(VisualElement above, Func<VisualElement> build)
        {
            VisualElement row = null;
            void Look()
            {
                VisualElement page = above.parent;
                bool on = page != null && PaidInvitesShown();
                if (on == (row != null))
                    return;
                if (!on)
                {
                    row.RemoveFromHierarchy();
                    row = null;
                    return;
                }
                row = build();
                page.Insert(page.IndexOf(above) + 1, row);
                (page as UiBox)?.Sort();
                if (above.GetFirstAncestorOfType<UiScroll>() is UiScroll scroll)
                    UiKit.DragScroll(scroll, page);             // (a finger drag that starts on it scrolls the page, as on every row)
            }
            Look();
            ServerApi api = Api;
            if (api == null)
                return;
            api.ConfigChanged += Look;
            above.RegisterCallback<DetachFromPanelEvent>(_ => api.ConfigChanged -= Look);
            above.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                api.ConfigChanged -= Look;
                api.ConfigChanged += Look;
                Look();
            });
        }

        /// <summary>PaidInvitesShown for a check made every frame (the lobby's invites: SearchLobby.Bare): the switch is
        /// asked again at most every PAID_RECHECK_MS of UiTime (a clock that went back, or another switch set in
        /// CoinsPage.PaidCustomShown, asks at once), so the check allocates nothing in between.</summary>
        public static bool PaidInvitesNow()
        {
            long now = UiTime.TicksMs;
            Func<bool> sw = CoinsPage.PaidCustomShown;
            if (!paidAsked || !ReferenceEquals(sw, paidAskedOf) || now - paidAskedAt >= PAID_RECHECK_MS || now < paidAskedAt)
            {
                paidAsked = true;
                paidAskedAt = now;
                paidAskedOf = sw;
                paidWas = sw != null && sw();
            }
            return paidWas;
        }

        /// <summary>Tests: PaidInvitesNow asks the switch again at its next call.</summary>
        public static void ForgetPaidSwitch()
        {
            paidAsked = false;
            paidAskedOf = null;
        }

        /// <summary>not_enough: NOT ENOUGH COINS (NoCoins) in the coins' frame of `host`.</summary>
        public static void NotEnough(VisualElement host, long need = 0, Action back = null) => NotEnough(CoinsFrame.For(host), need, back);

        /// <summary>not_enough: NOT ENOUGH COINS (NoCoins): what this player has in both wallets (NoCoinsHave) and what
        /// the room asks (`need`: 0 when not known), CANCEL (also X, back: `back`) and ADD COINS (NoCoinsAdd: the COINS
        /// page).</summary>
        public static void NotEnough(IPopupFrame frame, long need = 0, Action back = null)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            UiBox v = frame.OpenModal(CoinsTexts.NO_COINS_TITLE, 660f);
            v.name = "NoCoins";
            if (back != null)
                frame.OnBack = back;
            var have = new UiBox(false) { name = "NoCoinsHave" };
            have.Separation = 26;
            v.AddChild(have);
            have.AddChild(UiKit.Label("YOU HAVE", 20, UiKit.TEXT_DIM, "heavy"));
            have.AddChild(CoinsDraw.CoinLine(CoinsTexts.DepositText(api) + " COINS", 24, UiKit.TEXT, "NoCoinsHaveCoins"));
            have.AddChild(CoinsDraw.GemLine(CoinsTexts.WinText(api) + " DIAMONDS", 24, CoinsDraw.GEM_BLUE, "NoCoinsHaveGems"));
            Label t = UiKit.Label(CoinsTexts.NotEnoughText(need), 19, UiKit.TEXT, "semi");
            t.name = "NoCoinsText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(580f, 0f));
            v.AddChild(t);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            UiButton cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            cancel.name = "ConfirmCancel";
            cancel.Pressed += frame.Back;
            row.AddChild(cancel);
            UiButton add = UiKit.Button("ADD COINS", 22, "primary", new Vector2(230f, UiKit.TOUCH_MIN));
            add.name = "NoCoinsAdd";
            add.Pressed += () => CoinsPage.Open(frame);
            row.AddChild(add);
        }

        /// <summary>confirm_fee in the coins' frame of `host`.</summary>
        public static void ConfirmFee(VisualElement host, GDict card, Action onOk, Action back = null) => ConfirmFee(CoinsFrame.For(host), card, onOk, back);

        /// <summary>confirm_fee: before a paid room is joined (`card`: its fee, size and name): its fee in coins
        /// (FeeHead), the prize pool in diamonds (FeePool), what happens to the fees and, when the coins do not cover the
        /// fee, what the diamonds pay (FeeText), the room and this player's wallets (FeeLine); CANCEL (also X, back:
        /// `back`) or JOIN FOR n (ConfirmOk: `onOk` after it closes). The wallets followed while it is open (FeeFollow):
        /// FeeFill, or NOT ENOUGH COINS once they no longer cover the fee. NOT ENOUGH COINS at once when they do not.
        /// The popup's meta "rooms_live": the list behind it stays live.</summary>
        public static void ConfirmFee(IPopupFrame frame, GDict card, Action onOk, Action back = null)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            long fee = GV.Int(card.Get("fee", 0L));
            if (CoinsTexts.ShortOf(api, fee))
            {
                NotEnough(frame, fee, back);
                return;
            }
            UiBox v = frame.OpenModal(CoinsTexts.FEE_TITLE, 720f);
            if (back != null)
                frame.OnBack = back;
            UiLayout.SetMeta(frame.Modal, "rooms_live", true);      // (the list behind it stays live)
            var top = new UiBox(false);
            top.Separation = 30;
            v.AddChild(top);
            top.AddChild(CoinsDraw.CoinLine(CoinsTexts.FeeHead(fee), 26, UiKit.ACCENT, "FeeHead"));
            top.AddChild(CoinsDraw.GemLine(CoinsTexts.FeePool(fee, GV.Int(card.Get("size", 1L))), 22, CoinsDraw.GEM_BLUE, "FeePool"));
            Label t = UiKit.Label("", 19, UiKit.TEXT, "semi");
            t.name = "FeeText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(640f, 0f));
            v.AddChild(t);
            Label l = UiKit.Label("", 16, UiKit.TEXT_DIM, "bold");
            l.name = "FeeLine";
            l.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(l, new Vector2(640f, 0f));
            v.AddChild(l);
            FeeFill(v, card);
            var follow = new FeeFollow(frame, v, card, back);
            api.CoinsChanged += follow.LaterN;
            CoinsPage.Until(frame, frame.Modal, () =>
            {
                api.CoinsChanged -= follow.LaterN;
                follow.Gone = true;
            });
            v.AddChild(UiKit.Spacer(2f));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            UiButton cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            cancel.name = "ConfirmCancel";
            cancel.Pressed += frame.Back;
            row.AddChild(cancel);
            UiButton ok = UiKit.Button(CoinsTexts.JoinFor(fee), 22, "primary", new Vector2(230f, UiKit.TOUCH_MIN));
            ok.name = "ConfirmOk";
            ok.Pressed += () =>
            {
                frame.CloseModal();
                onOk?.Invoke();
            };
            row.AddChild(ok);
        }

        /// <summary>fee_fill: the fee question's parts that follow the wallets: what happens to the fees and what the
        /// diamonds pay of it (FeeText: the fee itself is on the line above, not said twice), the room and the wallets
        /// (FeeLine).</summary>
        static void FeeFill(VisualElement box, GDict card)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            box.Q<Label>("FeeText").text = CoinsTexts.FeeQuestion(api, GV.Int(card.Get("fee", 0L)));
            box.Q<Label>("FeeLine").text = CoinsTexts.FeeLine(api, card);
        }

        /// <summary>FeeFollow: keeps the fee question in step with the wallets (once a frame at most): FeeFill, or NOT
        /// ENOUGH COINS in its place once they no longer cover the fee (as when it opens). It goes with the
        /// question.</summary>
        sealed class FeeFollow
        {
            readonly IPopupFrame frame;
            readonly VisualElement box;
            readonly GDict card;
            readonly Action back;
            bool asked;
            public bool Gone;

            public FeeFollow(IPopupFrame frame, VisualElement box, GDict card, Action back)
            {
                this.frame = frame;
                this.box = box;
                this.card = card;
                this.back = back;
            }

            public void LaterN(long _)
            {
                if (asked || Gone)
                    return;
                asked = true;
                CoinsPage.Defer(box, Fill);
            }

            void Fill()
            {
                asked = false;
                ServerApi api = Api;
                if (Gone || api == null)
                    return;
                long fee = GV.Int(card.Get("fee", 0L));
                if (CoinsTexts.ShortOf(api, fee))
                    NotEnough(frame, fee, back);
                else
                    FeeFill(box, card);
            }
        }

        /// <summary>LobbyCoins.process up to the paid invites (those are PaidInvitePopup.Process's, over the lobby the
        /// search side serves, shown only while PaidInvitesShown: W03): what the bare lobby (nothing
        /// open over it: lobby_bare) says, one at a time, with this phone free (`busy`: busy_for_invites, in a room, a
        /// group, a search or a match): COINS RESTORED that its popup could not say (gone before the answer came, or a
        /// restore whose answer never came: the ledger showed it), then the WELCOME BONUS (once; never while a
        /// restore's outcome is not known: it may give that bonus back); before them, once a run, why no account is made for this
        /// phone on this network (ServerApi.Crowded: FullNotice), and after them the recovery code once coins were bought (CodeWaits:
        /// CoinsCode; neither in Godot). The lobby calls it every frame while it is
        /// bare; nothing while the coins' frame has a page or popup open (lobby_bare: the lobby's frame's modal), so
        /// neither replaces an open COINS, PAY WITH UPI or WITHDRAW page. It allocates nothing when there is nothing
        /// to say.</summary>
        public static void BareLobby(VisualElement host, bool busy)
        {
            ServerApi api = Api;
            bool refused = api != null && api.Crowded && !FullTold;
            if (api == null || (!refused && api.Restored.IsEmpty() && api.BonusDue.IsEmpty() && !api.CodeWaits()))
                return;
            IPopupFrame frame = CoinsFrame.For(host);
            if (frame.Modal != null)
                return;                              // (not bare: later, once it closed)
            if (refused)
            {
                if (!busy)
                    FullNotice(host);
                return;
            }
            if (!api.Restored.IsEmpty())
            {
                if (!busy)
                    CoinsAccount.ShowRestored(frame);
                return;
            }
            if (api.RestorePending() || busy)
                return;
            if (!api.BonusDue.IsEmpty())
                ShowBonus(frame);
            else
                CoinsCode.AfterPurchase(frame, frame.CloseModal);
        }

        static GradientTexture2D bonusGlow;
        static readonly Color BONUS_GLOW = new Color(1f, 0.78f, 0.2f, 0.35f);

        /// <summary>show_bonus: the WELCOME BONUS (WelcomeBonus): a pile of coins (BonusArt), "+10 COINS" (BonusAmount:
        /// the ledger row's amount), what they are for (BonusText), one per player (BonusRule), OK (BonusOk). Shown once:
        /// ServerApi.BonusShown keeps it as seen.</summary>
        public static void ShowBonus(IPopupFrame frame)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            long n = GV.Int(api.BonusDue.Get("d", 0L));
            api.BonusShown();
            if (n <= 0)
                return;
            UiKit.Play("ui_select", 0.0);
            UiBox v = frame.OpenModal(CoinsTexts.BONUS_TITLE, 600f);
            v.name = "WelcomeBonus";
            var art = new VisualElement { name = "BonusArt" };
            UiLayout.SetCustomMinimumSize(art, new Vector2(0f, 118f));
            UiLayout.SetMouseFilter(art, UiLayout.MOUSE_FILTER_IGNORE);
            var canvas = new Canvas2D();
            canvas.Draw += ci =>
            {
                var c = new Vector2(ci.Size.x * 0.5f, 104f);
                bonusGlow ??= UiKit.RadialGlow(BONUS_GLOW);
                ci.DrawTextureRect(bonusGlow.Texture, new Rect(c.x - 130f, -10f, 260f, 140f), Color.white);
                CoinsDraw.DrawPile(ci, c, 2, 20f);
            };
            art.Add(canvas);
            v.AddChild(art);
            Label amt = UiKit.Label(CoinsTexts.BonusAmount(n), 46, UiKit.ACCENT, "heavy");
            amt.name = "BonusAmount";
            amt.style.unityTextAlign = TextAnchor.UpperCenter;
            v.AddChild(amt);
            Label t = UiKit.Label(CoinsTexts.BonusText(RoomsHooks.PaidShown(api)), 19, UiKit.TEXT, "semi");
            t.name = "BonusText";
            t.style.unityTextAlign = TextAnchor.UpperCenter;
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(540f, 0f));
            v.AddChild(t);
            Label rule = UiKit.Label(CoinsTexts.BONUS_RULE, 16, UiKit.TEXT_DIM, "semi");
            rule.name = "BonusRule";
            rule.style.unityTextAlign = TextAnchor.UpperCenter;
            rule.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(rule, new Vector2(540f, 0f));
            v.AddChild(rule);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.Center };
            v.AddChild(row);
            UiButton ok = UiKit.Button("OK", 22, "primary", new Vector2(220f, UiKit.TOUCH_MIN));
            ok.name = "BonusOk";
            ok.Pressed += frame.CloseModal;
            row.AddChild(ok);
        }

        /// <summary>PillFx._on_full: SERVER IS FULL (CoinsTexts.NoAccountTitle, NoAccountNote), once a run, when the server
        /// made no account for this phone (ServerApi.NoAccount), over the bare lobby only: not while the coins' frame has a
        /// page or popup open (lobby_bare; then not counted as said). The lobby calls it while it is bare (nothing open
        /// over it), at its start and on ServerApi.FullChanged. Whether it was shown.</summary>
        public static bool FullNotice(VisualElement host)
        {
            ServerApi api = Api;
            if (api == null || !api.NoAccount || FullTold)
                return false;
            IPopupFrame frame = CoinsFrame.For(host);
            if (frame.Modal != null)
                return false;
            FullTold = true;
            frame.Notice(CoinsTexts.NoAccountTitle(api), CoinsTexts.NoAccountNote(api));
            return true;
        }
    }
}
