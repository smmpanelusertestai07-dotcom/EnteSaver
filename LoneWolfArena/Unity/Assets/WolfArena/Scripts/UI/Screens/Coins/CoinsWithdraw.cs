using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// WITHDRAW (WithdrawPage): scripts/lobby_coins.gd coin_field, open_withdraw, withdraw_fill, WithdrawFollow,
    /// amount_chip, fit_px, _send_withdraw and withdraw_done (on main): diamonds to a UPI ID, which the game's operator
    /// checks and pays by hand. Left the form (WITHDRAW_FORM_W wide whatever the server offers): the UPI ID
    /// (WithdrawUpi, checked like name@bank), the amounts the server takes now (WithdrawAmounts: up to AMOUNT_ROW 200 px
    /// chips in a row, more in rows of AMOUNT_COLS that share the form's width; WithdrawAmount_&lt;n&gt;: the diamonds
    /// and their rupees; one the diamonds cannot cover is greyed and says how many more it needs), YOU NEED n DIAMONDS
    /// TO WITHDRAW (WithdrawNeed) when none is covered, else the coins that must be bought first when they are not (not in
    /// Godot: gap_money.txt THE MINIMUM BEFORE A WITHDRAWAL), the note (WithdrawNote: why not), WITHDRAW (WithdrawGo: a
    /// confirm, then POST /v1/withdraw) and, short of diamonds, WIN DIAMONDS IN PAID CUSTOM ROOMS (CoinsWinHint). Right
    /// the DIAMONDS the player has (WithdrawHave), the rate (WithdrawRate) and how it works (WithdrawHow). Switched off
    /// (or a maintenance): NOT AVAILABLE RIGHT NOW and why on top (WithdrawClosed), WITHDRAW greyed. All of it but the
    /// UPI ID and the note follows the wallets and the settings while the page is open. Done: the request's panel
    /// (WithdrawDone). In the test-world build with money: TEST APP: NOTHING IS PAID OUT. on top (WithdrawTest).
    /// </summary>
    public static class CoinsWithdraw
    {
        /// <summary>withdraw_amount: the amount picked (one not offered now: the first one covered).</summary>
        public static long Amount;

        static readonly Color FIELD_BG = new Color(0f, 0f, 0f, 0.72f);
        static readonly Color FIELD_EDGE = UiColor.WithAlpha(UiKit.LINE, 0.2f);
        static readonly Color CHIP = UiColor.WithAlpha(UiKit.GLASS, 0.84f);
        static readonly Color CHIP_OFF = UiColor.WithAlpha(UiKit.GLASS, 0.92f);
        static readonly Color CHIP_OFF_EDGE = UiColor.WithAlpha(UiKit.LINE, 0.16f);

        static ServerApi Api => Services.TryGet(out ServerApi api) ? api : null;

        /// <summary>coin_field: a text box of the COINS pages (the UPI ID), typed on a phone through KeyboardLift's bar.</summary>
        public static UiLineEdit CoinField(string placeholder, int maxLen)
        {
            var le = new UiLineEdit();
            le.PlaceholderText = placeholder;
            le.MaxLength = maxLen;
            UiLayout.SetCustomMinimumSize(le, new Vector2(0f, UiKit.TOUCH_MIN));
            UiLayout.SetSizeFlagsHorizontal(le, UiLayout.SIZE_EXPAND_FILL);
            le.AddThemeFontOverride("bold");
            le.AddThemeFontSizeOverride(22);
            le.AddThemeStyleboxOverride("normal", UiKit.Chamfer(FIELD_BG, 8, 1, FIELD_EDGE, 14f, CoinsPage.BR));
            le.AddThemeStyleboxOverride("focus", UiKit.Chamfer(FIELD_BG, 8, 2, UiKit.TEXT, 14f, CoinsPage.BR));
            le.AddThemeColorOverride("caret_color", UiKit.TEXT);
            return le;
        }

        /// <summary>open_withdraw: the WITHDRAW page (`upi`: the UPI ID typed before; back: the COINS page on its DIAMONDS
        /// side).</summary>
        public static void Open(IPopupFrame frame, string upi = "")
        {
            ServerApi api = Api;
            if (api == null)
                return;
            UiBox body = frame.OpenPage(CoinsTexts.WITHDRAW_TITLE, false);
            frame.OnBack = () => CoinsPage.Open(frame, "win");
            var root = new UiBox(true) { name = "WithdrawPage" };
            root.Separation = 12;
            UiLayout.SetSizeFlagsVertical(root, UiLayout.SIZE_EXPAND_FILL);
            body.AddChild(root);
            var top = new UiBox(true) { name = "WithdrawTop" };      // (WithdrawClosed when it is closed: Fill)
            root.AddChild(top);
            var cols = new UiBox(false);
            cols.Separation = 22;
            UiLayout.SetSizeFlagsVertical(cols, UiLayout.SIZE_EXPAND_FILL);
            root.AddChild(cols);
            var form = new UiBox(true) { name = "WithdrawForm" };
            form.Separation = 10;
            UiLayout.SetCustomMinimumSize(form, new Vector2(CoinsTexts.WITHDRAW_FORM_W, 0f));
            form.style.width = CoinsTexts.WITHDRAW_FORM_W;       // (a long UPI ID in its field does not widen it, as in Godot)
            cols.AddChild(form);
            var side = new UiBox(true) { name = "WithdrawSide" };
            side.Separation = 12;
            UiLayout.SetSizeFlagsHorizontal(side, UiLayout.SIZE_EXPAND_FILL);
            side.style.flexBasis = 0f;          // WrapsInItsShare (LobbyWallets): the room right of the form
            cols.AddChild(side);
            // the form
            form.AddChild(UiKit.Section("UPI ID"));
            UiLineEdit le = CoinField(CoinsTexts.UPI_HINT, CoinsTexts.UPI_MAX);
            le.name = "WithdrawUpi";
            le.Text = upi ?? "";
            UiLayout.SetMeta(le, "kb_action", "OK");
            form.AddChild(le);
            form.AddChild(UiKit.Section("AMOUNT"));
            var chips = new UiGrid { name = "WithdrawAmounts" };
            chips.HSeparation = 12;
            chips.VSeparation = 12;
            form.AddChild(chips);
            Label need = UiKit.Label("", 20, UiKit.TEXT, "heavy");
            need.name = "WithdrawNeed";
            need.style.whiteSpace = WhiteSpace.Normal;
            form.AddChild(need);
            Label note = UiKit.Label("", 18, UiColor.Lightened(UiKit.BAD, 0.2f), "bold");
            note.name = "WithdrawNote";
            note.style.whiteSpace = WhiteSpace.Normal;
            form.AddChild(note);
            UiButton go = UiKit.Button("WITHDRAW", 24, "primary", new Vector2(300f, 64f));
            go.name = "WithdrawGo";
            form.AddChild(go);
            var hint = new UiBox(true) { name = "WithdrawHint" };    // (short of diamonds: where they are won)
            form.AddChild(hint);
            go.Pressed += () =>
            {
                string id = ServerApi.CleanUpi(le.Text);
                if (id == "")
                {
                    note.text = ServerApi.UPI_ERR_TEXT;
                    return;
                }
                long amount = Amount;
                ServerApi a = Api;
                if (a.WalletsKnown() && a.WinCoins < amount)
                {
                    note.text = CoinsTexts.NeedText(amount);
                    return;
                }
                // (not in Godot: the first time the recovery code's own page stands before the question)
                CoinsCode.BeforeWithdrawal(frame, () => frame.Confirm(CoinsTexts.WithdrawAsk(amount), CoinsTexts.WithdrawAskText(amount, id),
                    "WITHDRAW", () => Send(frame, id, amount), () => Open(frame, id)));
            };
            // the side: the diamonds, the rate, how it works
            var card = new UiPanel { name = "WithdrawCard" };
            card.AddThemeStyleboxOverride("panel", UiKit.Chamfer(CoinsDraw.GEM_PLATE, 12, 2, UiColor.WithAlpha(CoinsDraw.GEM_BLUE, 0.6f), 18f, CoinsPage.BR));
            side.AddChild(card);
            var ch = new UiBox(false);
            ch.Separation = 14;
            card.AddChild(ch);
            ch.AddChild(CoinsDraw.GemIcon(72f));
            var cv = new UiBox(true);
            cv.Separation = -6;
            UiLayout.SetSizeFlagsHorizontal(cv, UiLayout.SIZE_EXPAND_FILL);
            ch.AddChild(cv);
            cv.AddChild(UiKit.Label("YOUR DIAMONDS", 18, CoinsDraw.GEM_BLUE, "heavy"));
            Label hv = UiKit.Label("", 52, UiKit.TEXT, "number");
            hv.name = "WithdrawHave";
            cv.AddChild(hv);
            Label rate = UiKit.Label("", 22, UiKit.TEXT, "heavy");
            rate.name = "WithdrawRate";
            side.AddChild(rate);
            Label how = UiKit.Label("", 16, UiKit.TEXT_DIM, "semi");          // (Fill)
            how.name = "WithdrawHow";
            how.style.whiteSpace = WhiteSpace.Normal;
            side.AddChild(how);
            Fill(root);
            var follow = new Follow(root);
            api.CoinsChanged += follow.LaterN;
            api.ConfigChanged += follow.Later;
            CoinsPage.Until(frame, root, () =>
            {
                api.CoinsChanged -= follow.LaterN;
                api.ConfigChanged -= follow.Later;
                follow.Gone = true;
            });
        }

        /// <summary>withdraw_fill: WITHDRAW's parts that follow the wallets and the settings: why it is closed
        /// (WithdrawClosed), the amounts offered now (the one picked kept when it still can be), YOU NEED n DIAMONDS TO
        /// WITHDRAW or the coins to buy first, WITHDRAW's state (greyed while a request is sending too), the hint short of
        /// diamonds, the diamonds, the rate (no rupees while a coin sells for less than a diamond pays out) and how it works
        /// (with the server's minimum bought). The UPI ID typed and the note stay.</summary>
        static void Fill(VisualElement root)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            string why = api.ClosedWhy("withdraw");
            var top = root.Q<UiBox>("WithdrawTop");
            top.Clear();
            string test = CoinsTexts.NothingPaidLine();
            if (test != "")                                          // (the test-world build with money alone)
            {
                Label nothing = UiKit.Label(test, 22, UiKit.BAD, "heavy");
                nothing.name = "WithdrawTest";
                top.AddChild(nothing);
            }
            if (why != "")
                top.AddChild(CoinsPage.ClosedStrip(why, "WithdrawClosed"));
            long have = api.WalletsKnown() ? api.WinCoins : -1;
            List<object> amounts = api.WithdrawAmounts();
            bool priced = api.WithdrawPriced();
            Amount = CoinsTexts.PickAmount(amounts, Amount, have);
            var chips = root.Q<UiGrid>("WithdrawAmounts");
            chips.Clear();
            chips.Columns = CoinsTexts.AmountCols(amounts.Count);
            foreach (object o in amounts)
            {
                long n = GV.Int(o);
                UiButton b = AmountChip(n, have, amounts.Count > CoinsTexts.AMOUNT_ROW, priced);
                chips.Add(b);
                b.Pressed += () =>
                {
                    Amount = n;
                    string mine = GStr.Format("WithdrawAmount_%d", n);
                    for (int i = 0; i < chips.childCount; i++)
                    {
                        UiLayout.SetMeta(chips[i], "on", chips[i].name == mine);
                        CoinsPage.Redraw(chips[i]);
                    }
                };
            }
            var need = root.Q<Label>("WithdrawNeed");
            string short_ = CoinsTexts.NeedLine(amounts, have);
            need.text = short_ != "" ? short_ : CoinsTexts.BuyFirstLine(api.WithdrawMinBought(), api.Bought);
            UiLayout.SetVisible(need, need.text != "");
            var go = root.Q<UiButton>("WithdrawGo");
            go.Disabled = why != "" || need.text != "" || amounts.Count == 0 || api.Closed || api.NoAccount
                || UiLayout.GetMeta(go, "sending", false) is bool sending && sending;
            var hint = root.Q<UiBox>("WithdrawHint");
            bool hintOn = short_ != "" && CoinsPage.WinHintShown();        // (W03: no PAID CUSTOM hint while the paid rooms are hidden)
            if (hintOn && hint.childCount == 0)
                hint.AddChild(CoinsPage.WinHint());
            UiLayout.SetVisible(hint, hintOn);
            var hv = root.Q<Label>("WithdrawHave");
            hv.text = CoinsTexts.WinText(api);
            hv.style.color = api.WalletsKnown() ? UiKit.TEXT : UiKit.TEXT_DIM;
            long low = amounts.Count > 0 ? GV.Int(amounts[0]) : 0;
            var rate = root.Q<Label>("WithdrawRate");
            rate.text = CoinsTexts.WithdrawRate(low);
            UiLayout.SetVisible(rate, priced && low > 0);            // (no rupee rate while a coin sells for less)
            root.Q<Label>("WithdrawHow").text = CoinsTexts.WithdrawHow(api.WithdrawMinBought());
        }

        /// <summary>WithdrawFollow: keeps WITHDRAW in step with the wallets and the settings (Fill, once a frame at
        /// most); it goes with the page.</summary>
        sealed class Follow
        {
            readonly VisualElement root;
            bool asked;
            public bool Gone;

            public Follow(VisualElement root) => this.root = root;

            public void Later()
            {
                if (asked || Gone)
                    return;
                asked = true;
                CoinsPage.Defer(root, () =>
                {
                    asked = false;
                    if (!Gone)
                        Fill(root);
                });
            }

            public void LaterN(long _) => Later();
        }

        /// <summary>amount_chip: an amount of WITHDRAW (WithdrawAmount_&lt;n&gt;, meta "on" when picked): our gem and the
        /// number, under it the rupees (none when not `priced`), or NEED n MORE greyed (disabled) when the diamonds
        /// cannot cover it. 200 px wide, or (`share`: more amounts than one row holds) a share of the form's width, its
        /// words made smaller to fit it.</summary>
        static UiButton AmountChip(long n, long have, bool share, bool priced)
        {
            string t = GStr.Format("%d", n);
            string under = CoinsTexts.AmountLine(n, have, priced);
            UiButton b = CoinsPage.DrawnButton(GStr.Format("WithdrawAmount_%d", n), new Vector2(share ? 0f : 200f, 80f), (ci, s, btn) =>
            {
                var r = new Rect(Vector2.zero, s);
                bool lit = UiLayout.GetMeta(btn, "on", false) is bool on && on;
                var pts = new List<Vector2>(UiKit.ChamferPoints(r, 12f, CoinsPage.BR));
                ci.DrawColoredPolygon(pts, !btn.Disabled ? CHIP : CHIP_OFF);
                pts.Add(pts[0]);
                ci.DrawPolyline(pts, lit ? UiKit.ACCENT : (!btn.Disabled ? UiColor.WithAlpha(CoinsDraw.GEM_BLUE, 0.55f) : CHIP_OFF_EDGE), lit ? 3f : 1.5f);
                int fs = FitPx(ci, t, 30, 18, r.width - 50f, "number");
                float tw = (float)HudDraw.TextWidth(ci, t, fs, "number");
                float x = r.center.x - (tw + 34f) * 0.5f;
                CoinsDraw.DrawGem(ci, new Vector2(x + 13f, 30f), 12f, !btn.Disabled ? 1f : 0.4f);
                HudDraw.Text(ci, t, new Vector2(x + 34f, 30f), fs, !btn.Disabled ? UiKit.TEXT : UiKit.TEXT_DIM, 0, 0, "number");
                HudDraw.Text(ci, under, new Vector2(r.center.x, 62f), FitPx(ci, under, 16, 11, r.width - 14f, "heavy"),
                    !btn.Disabled ? (lit ? UiKit.TEXT : UiKit.TEXT_DIM) : UiColor.Lightened(UiKit.BAD, 0.25f), 1, 0, "heavy");
            });
            if (share)
                UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
            b.Disabled = have >= 0 && have < n;
            UiLayout.SetMeta(b, "on", Amount == n && !b.Disabled);
            UiLayout.SetMeta(b, "under", under);
            b.Pressed += () => UiKit.Play("ui_select", -6.0);
            return b;
        }

        /// <summary>fit_px: the largest font size from `size` down to `smallest` at which `t` is at most `w` px wide
        /// (drawn with HudDraw on `ci`).</summary>
        public static int FitPx(ICanvas2D ci, string t, int size, int smallest, float w, string kind)
        {
            int fs = size;
            while (fs > smallest && HudDraw.TextWidth(ci, t, fs, kind) > w)
                fs -= 1;
            return fs;
        }

        /// <summary>_send_withdraw: the page again (the UPI ID kept), SENDING... and WITHDRAW greyed until the answer;
        /// then the request's panel, or why not (a maintenance or WITHDRAW switched off: the page says it now).</summary>
        static void Send(IPopupFrame frame, string upi, long amount)
        {
            Open(frame, upi);
            VisualElement m = frame.Modal;
            if (m == null)
                return;
            var note = m.Q<Label>("WithdrawNote");
            var go = m.Q<UiButton>("WithdrawGo");
            note.text = CoinsTexts.SENDING;
            note.style.color = UiKit.TEXT;
            UiLayout.SetMeta(go, "sending", true);                     // (greyed until the answer, whatever changes meanwhile)
            go.Disabled = true;
            Api.Withdraw(upi, amount, r =>
            {
                if (frame.Modal != m)
                    return;                                             // (the page went meanwhile)
                UiLayout.SetMeta(go, "sending", false);
                go.Disabled = false;
                if (!r.Ok)
                {
                    if (r.Err == ServerApi.ADULT_ERR)                   // (not in Godot: CoinsAdult; the request was confirmed already)
                    {
                        CoinsAdult.Ask(frame, "withdraw", () => Send(frame, upi, amount), () => Open(frame, upi));
                        return;
                    }
                    if (ServerApi.SaysClosed(r.Err, r.Data))
                    {
                        Open(frame, upi);                               // (the page says why now: NOT AVAILABLE RIGHT NOW)
                        return;
                    }
                    note.text = ServerApi.WithdrawErr(r.Err, r.Data);   // (402 "buy": how much to buy first; after RESTORE COINS: until when)
                    note.style.color = UiColor.Lightened(UiKit.BAD, 0.2f);
                    return;
                }
                Done(frame, GV.Str(r.Data.Get("wid", "")), GV.Int(r.Data.Get("amount", amount)), upi, r.Data);
            });
        }

        /// <summary>withdraw_done: the request went (WithdrawDone): REQUEST SENT, its ID (WithdrawId), the UPI ID
        /// (WithdrawTo), the diamonds and their rupees (WithdrawCoins), its state REQUESTED (WithdrawState), what happens
        /// now; TRANSACTIONS (WithdrawTx: its WITHDRAWALS) and DONE (WithdrawOk: the COINS page). `answer`: the server's; one
        /// confirmed again after a lost answer is said as it is by now, PAID or REJECTED too (CoinsTexts.WithdrawNext).</summary>
        public static void Done(IPopupFrame frame, string wid, long amount, string upi, GDict answer = null)
        {
            GDict wd = ServerApi.CleanWithdrawal(answer ?? new GDict());
            UiBox body = frame.OpenPage(CoinsTexts.WITHDRAW_TITLE, false);
            frame.OnBack = () => CoinsPage.Open(frame, "win");
            var p = new UiPanel { name = "WithdrawDone" };
            UiLayout.SetSizeFlagsHorizontal(p, UiLayout.SIZE_SHRINK_CENTER);
            // (Godot's SIZE_EXPAND | SIZE_SHRINK_CENTER of the page's one child: as high as it is, in the middle of the page)
            UiLayout.SetSizeFlagsVertical(p, UiLayout.SIZE_SHRINK_CENTER);
            body.Alignment = UiBox.AlignmentMode.Center;
            p.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiKit.PANEL, 14, 2, CoinsDraw.GEM_BLUE, 28f, new[] { "tl", "br" }));
            body.AddChild(p);
            var v = new UiBox(true);
            v.Separation = 12;
            p.AddChild(v);
            var head = new UiBox(false);
            head.Separation = 14;
            v.AddChild(head);
            head.AddChild(CoinsDraw.GemIcon(48f));
            Label title = UiKit.Label("REQUEST SENT", 32, CoinsDraw.GEM_BLUE, "heavy");
            title.name = "WithdrawSent";
            title.style.unityTextAlign = TextAnchor.MiddleLeft;
            head.AddChild(title);
            var grid = new UiGrid();
            grid.Columns = 2;
            grid.HSeparation = 28;
            grid.VSeparation = 8;
            v.AddChild(grid);
            foreach (string[] row in new[] { new[] { "REQUEST ID", wid != "" ? wid : "-", "WithdrawId" }, new[] { "UPI ID", upi, "WithdrawTo" } })
            {
                grid.Add(UiKit.Label(row[0], 17, UiKit.TEXT_DIM, "bold"));
                Label val = UiKit.Label(row[1], 21, UiKit.TEXT, row[2] == "WithdrawId" ? "number" : "heavy");
                val.name = row[2];
                grid.Add(val);
            }
            grid.Add(UiKit.Label("AMOUNT", 17, UiKit.TEXT_DIM, "bold"));
            grid.Add(CoinsDraw.GemLine(CoinsTexts.WithdrawAmountText(amount), 21, UiKit.TEXT, "WithdrawCoins"));
            grid.Add(UiKit.Label("STATE", 17, UiKit.TEXT_DIM, "bold"));
            VisualElement stp = CoinsDraw.StatusPill(ServerApi.WdStateText(GV.Str(wd["state"])));
            stp.name = "WithdrawState";
            grid.Add(stp);
            Label t = UiKit.Label(CoinsTexts.WithdrawNext(wd), 17, UiKit.TEXT, "semi");
            t.name = "WithdrawNext";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(560f, 0f));
            t.style.maxWidth = 560f;                                    // (UI Toolkit would make the panel as wide as the text on one line)
            v.AddChild(t);
            var buttons = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            buttons.Separation = 12;
            v.AddChild(buttons);
            UiButton txb = UiKit.Button(CoinsTexts.TX_TITLE, 20, "light", new Vector2(240f, UiKit.TOUCH_MIN));
            txb.name = "WithdrawTx";
            txb.Pressed += () =>
            {
                CoinsTx.Filter = "withdrawals";
                CoinsTx.Open(frame);
            };
            buttons.AddChild(txb);
            UiButton done = UiKit.Button(CoinsTexts.DONE, 22, "primary", new Vector2(200f, UiKit.TOUCH_MIN));
            done.name = "WithdrawOk";
            done.Pressed += () => CoinsPage.Open(frame, "win");
            buttons.AddChild(done);
        }
    }
}
