using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// The COINS page's ACCOUNT and RESTORE COINS: scripts/lobby_coins.gd _plate, _account, restore_popup,
    /// RestoreFollow, stay, show_restored (on main). ACCOUNT: the player ID (CoinsPlayerId), the recovery code while it
    /// is kept on this phone (CoinsRecovery: CoinsRecoveryCode, I SAVED IT: CoinsSaved), RESTORE COINS (CoinsRestore):
    /// greyed while this account is in a paid room (the server would refuse it, 409 "busy" {mine: true}), why under it
    /// (CoinsRestoreWait). RESTORE COINS's popup takes the old phone's recovery code (RestoreCode, RestoreGo,
    /// RestoreNote, ConfirmCancel), then /v1/recover: COINS RESTORED, or why not. ShowRestored is also the bare lobby's
    /// (Godot's LobbyCoins.process: a restore whose popup was gone before its answer came).
    /// Not in Godot (Tools/ported_from/gap_keep.txt): once no recovery code is kept here, ACCOUNT offers a new one
    /// (CoinsNewCodeRow: CoinsNewCodeLine, GET A NEW CODE: CoinsNewCode). It asks first (NewCodePopup), and the new code shows
    /// at once with I SAVED IT (ShowNewCode), then in ACCOUNT like the first one. The code's page that opens by itself (CoinsCode)
    /// shows the same plate and the same row.
    /// </summary>
    public static class CoinsAccount
    {
        static readonly Color RECOVERY_PLATE = UiColor.WithAlpha(UiKit.GLASS, 0.88f);
        static readonly Color CODE_BG = new Color(0f, 0f, 0f, 0.55f);

        static ServerApi Api => Services.TryGet(out ServerApi api) ? api : null;

        /// <summary>_plate: a row's plate on the COINS page.</summary>
        internal static UiPanel Plate()
        {
            var p = new UiPanel();
            StyleBoxFlat st = UiKit.Chamfer(UiKit.ROW, 8, 0, Color.clear, 16f, CoinsPage.BR);
            st.ContentMarginTop = 10f;
            st.ContentMarginBottom = 10f;
            p.AddThemeStyleboxOverride("panel", st);
            return p;
        }

        /// <summary>_account: ACCOUNT under the packs (the COINS page's column `col`).</summary>
        public static void Fill(IPopupFrame frame, UiBox col)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            col.AddChild(UiKit.Section(CoinsTexts.ACCOUNT_HEAD));
            ICloudLink cloud = api.Cloud;
            string id = cloud != null ? cloud.MyId ?? "" : "";
            UiPanel idrow = Plate();
            col.AddChild(idrow);
            var h = new UiBox(false);
            h.Separation = 14;
            idrow.AddChild(h);
            Label k = UiKit.Label("PLAYER ID", 18, UiKit.TEXT_DIM, "bold");
            k.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(k, UiLayout.SIZE_EXPAND_FILL);
            h.AddChild(k);
            Label v = UiKit.Label(id != "" ? Cloud.FriendCode(id) : CoinsTexts.NO_ID, 24, UiKit.TEXT, "number");
            v.name = "CoinsPlayerId";
            h.AddChild(v);
            string code = api.KeptRecovery(id, api.RecoveryPath);
            if (code != "")
                col.AddChild(RecoveryBox(frame, api, code, () => CoinsPage.Open(frame), () => CoinsPage.Open(frame)));
            else if (api.OffersNewCode())
                col.AddChild(NewCodeRow(frame, api));
            UiBox rrow = LineRow(CoinsTexts.RESTORE_LINE, UiKit.TEXT_DIM, out _);
            col.AddChild(rrow);
            UiButton restore = UiKit.Button(CoinsTexts.RESTORE_TITLE, 18, "light", new Vector2(220f, UiKit.TOUCH_MIN));
            restore.name = "CoinsRestore";
            restore.Disabled = api.InPaidRoom();
            restore.Pressed += () => RestorePopup(frame);
            rrow.AddChild(restore);
            if (restore.Disabled)
            {
                Label wait = UiKit.Label(CoinsTexts.RestoreWaitText(api), 15, UiKit.TEXT, "bold");
                wait.name = "CoinsRestoreWait";
                wait.style.whiteSpace = WhiteSpace.Normal;
                col.AddChild(wait);
            }
        }

        /// <summary>A line of ACCOUNT with room for its button at the right.</summary>
        static UiBox LineRow(string text, Color color, out Label line)
        {
            var row = new UiBox(false);
            row.Separation = 14;
            line = UiKit.Label(text, 15, color, "semi");
            line.style.whiteSpace = WhiteSpace.Normal;
            line.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(line, UiLayout.SIZE_EXPAND_FILL);
            row.AddChild(line);
            return row;
        }

        /// <summary>_account's plate with the recovery code (CoinsRecovery: CoinsRecoveryCode) and I SAVED IT (CoinsSaved: it
        /// asks first; `saved` after its yes, `not` for its CANCEL). The server's client is told that the code is on the screen
        /// (CodeShown: a new one's word goes then).</summary>
        internal static UiPanel RecoveryBox(IPopupFrame frame, ServerApi api, string code, Action saved, Action not)
        {
            var box = new UiPanel { name = "CoinsRecovery" };
            box.AddThemeStyleboxOverride("panel", UiKit.Chamfer(RECOVERY_PLATE, 8, 2, UiColor.WithAlpha(UiKit.LINE, 0.34f), 14f, CoinsPage.BR));
            var bv = new UiBox(true);
            bv.Separation = 6;
            box.AddChild(bv);
            var top = new UiBox(false);
            top.Separation = 14;
            bv.AddChild(top);
            var cv = new UiBox(true);
            cv.Separation = 0;
            UiLayout.SetSizeFlagsHorizontal(cv, UiLayout.SIZE_EXPAND_FILL);
            top.AddChild(cv);
            cv.AddChild(UiKit.Label("RECOVERY CODE", 15, UiKit.TEXT, "heavy"));
            Label cl = UiKit.Label(code, 30, UiKit.TEXT, "number");
            cl.name = "CoinsRecoveryCode";
            cv.AddChild(cl);
            UiButton done = UiKit.Button(CoinsTexts.SAVED_OK, 18, "primary", new Vector2(170f, UiKit.TOUCH_MIN));
            done.name = "CoinsSaved";
            UiLayout.SetSizeFlagsVertical(done, UiLayout.SIZE_SHRINK_CENTER);
            done.Pressed += () => frame.Confirm(CoinsTexts.SAVED_TITLE, CoinsTexts.Said(api, CoinsTexts.SAVED_TEXT), CoinsTexts.SAVED_OK, () =>
            {
                Api?.CodeWrittenDown();
                saved();
            }, not);
            top.AddChild(done);
            Label why = UiKit.Label(CoinsTexts.Said(api, api.KeptCodeIsNew() ? NewRecoveryCode.WHY : CoinsTexts.RECOVERY_WHY), 14, UiKit.TEXT, "semi");
            why.name = "CoinsRecoveryWhy";
            why.style.whiteSpace = WhiteSpace.Normal;
            bv.AddChild(why);
            api.CodeShown();
            return box;
        }

        // ------------------------------------------------------------------ GET A NEW CODE (not in Godot)

        /// <summary>No recovery code is kept on this phone: the line and GET A NEW CODE, or, on a server that has no such call,
        /// the line alone (TRY AGAIN LATER). What the player must know (an answer that never came, a code that is not the
        /// newest) stands out. `back`: NewCodePopup's.</summary>
        internal static UiBox NewCodeRow(IPopupFrame frame, ServerApi api, Action back = null)
        {
            string text = api.NewCodeLine();
            UiBox row = LineRow(text, text == NewRecoveryCode.LINE ? UiKit.TEXT_DIM : UiKit.TEXT, out Label line);
            row.name = "CoinsNewCodeRow";
            line.name = "CoinsNewCodeLine";
            if (api.NewCodeOff)
                return row;
            UiButton ask = UiKit.Button(NewRecoveryCode.TITLE, 18, "light", new Vector2(220f, UiKit.TOUCH_MIN));
            ask.name = "CoinsNewCode";
            ask.Pressed += () => NewCodePopup(frame, back);
            row.AddChild(ask);
            return row;
        }

        /// <summary>GET A NEW CODE's question (the code the player has then stops working), then POST /v1/recovery/new: the new
        /// code in the popup's place (ShowNewCode), or why not (NewCodeNote) and the popup usable again. Back: the COINS
        /// page. `back`: the page that asked instead, which shows the new code itself (CoinsCode).</summary>
        public static void NewCodePopup(IPopupFrame frame, Action back = null)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            UiBox v = frame.OpenModal(NewRecoveryCode.TITLE, 680f);
            VisualElement modal = frame.Modal;
            frame.OnBack = back ?? (() => CoinsPage.Open(frame));
            Label t = UiKit.Label(CoinsTexts.Said(api, NewRecoveryCode.TEXT), 18, UiKit.TEXT, "semi");
            t.name = "NewCodeText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(600f, 0f));
            v.AddChild(t);
            Label note = UiKit.Label("", 17, UiKit.TEXT, "bold");
            note.name = "NewCodeNote";
            note.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(note);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            UiButton cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            cancel.name = "ConfirmCancel";
            cancel.Pressed += frame.Back;
            row.AddChild(cancel);
            UiButton go = UiKit.Button(NewRecoveryCode.GO, 22, "primary", new Vector2(210f, UiKit.TOUCH_MIN));
            go.name = "NewCodeGo";
            row.AddChild(go);
            var follow = new NewCodeFollow(frame, modal, note, new[] { go, cancel }, modal.Q<UiButton>("Close"), back ?? (() => ShowNewCode(frame, api)));
            CoinsPage.Until(frame, modal, () => follow.Gone = true);
            go.Pressed += follow.Send;
        }

        /// <summary>The new code at once, over the page (ACCOUNT stands far down it): the same plate, with I SAVED IT. The X and
        /// back go to the page, which shows it until then; so does the server's word that it is not the newest.</summary>
        static void ShowNewCode(IPopupFrame frame, ServerApi api)
        {
            string id = api.Cloud != null ? api.Cloud.MyId ?? "" : "";
            string code = api.KeptRecovery(id, api.RecoveryPath);
            if (code == "")
            {
                CoinsPage.Open(frame);
                return;
            }
            UiBox v = frame.OpenModal(NewRecoveryCode.SHOWN_TITLE, 680f);
            frame.OnBack = () => CoinsPage.Open(frame);
            void Follow()
            {
                if (api.KeptRecovery(id, api.RecoveryPath) != code)
                    CoinsPage.Open(frame);
            }
            v.AddChild(RecoveryBox(frame, api, code, () => CoinsPage.Open(frame), () => CoinsPage.Open(frame)));
            api.AccountChanged += Follow;
            CoinsPage.Until(frame, frame.Modal, () => api.AccountChanged -= Follow);
        }

        /// <summary>GET A NEW CODE's call (`show`: the new code on the screen).</summary>
        sealed class NewCodeFollow : CallPopup
        {
            readonly Action show;

            public NewCodeFollow(IPopupFrame frame, VisualElement modal, Label note, UiButton[] locks, UiButton closeX, Action show)
                : base(frame, modal, note, locks, closeX)
            {
                this.show = show;
            }

            public void Send()
            {
                ServerApi api = Api;
                if (sent || api == null)
                    return;
                Lock(true);
                note.text = NewRecoveryCode.ASKING;
                api.NewRecovery(r =>
                {
                    Lock(false);
                    if (!IsOpen())
                        return;                                   // (the page shows it: AccountChanged)
                    if (r.Ok)
                        show();
                    else
                        note.text = api.NewCodeWhy(r.Err);
                });
            }
        }

        // ------------------------------------------------------------------ RESTORE COINS

        /// <summary>restore_popup: RESTORE COINS, the old phone's recovery code (ABCD-EFGH-JKLM), then /v1/recover: its
        /// coins and diamonds move onto this account (the old one closes; a code works once). It stays until the
        /// answer (RESTORING...: the server moves the coins whatever the phone does meanwhile), then COINS RESTORED
        /// (ShowRestored) or why not (CoinsTexts.RestoreError). Back: the COINS page.</summary>
        public static void RestorePopup(IPopupFrame frame)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            UiBox v = frame.OpenModal(CoinsTexts.RESTORE_TITLE, 680f, true);
            VisualElement modal = frame.Modal;
            frame.OnBack = () => CoinsPage.Open(frame);
            Label t = UiKit.Label(CoinsTexts.RestoreText(api), 18, UiKit.TEXT, "semi");
            t.name = "RestoreText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(600f, 0f));
            v.AddChild(t);
            var le = new UiLineEdit { name = "RestoreCode" };
            le.PlaceholderText = CoinsTexts.CODE_HINT;
            le.MaxLength = CoinsTexts.CODE_MAX;
            UiLayout.SetCustomMinimumSize(le, new Vector2(0f, UiKit.TOUCH_MIN));
            le.AddThemeFontOverride("number");
            le.AddThemeFontSizeOverride(24);
            le.AddThemeStyleboxOverride("normal", UiKit.Box(CODE_BG, 0, 0, Color.clear, 12f));
            StyleBoxFlat fs = UiKit.Box(CODE_BG, 0, 0, Color.clear, 12f);
            fs.BorderWidthBottom = 2;
            fs.BorderColor = UiKit.TEXT;
            le.AddThemeStyleboxOverride("focus", fs);
            le.AddThemeStyleboxOverride("read_only", UiKit.Box(CODE_BG, 0, 0, Color.clear, 12f));   // (RESTORING...: the same box, the code greyed)
            v.AddChild(le);
            Label note = UiKit.Label("", 17, UiKit.TEXT, "bold");
            note.name = "RestoreNote";
            note.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(note);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            UiButton cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            cancel.name = "ConfirmCancel";
            cancel.Pressed += frame.Back;
            row.AddChild(cancel);
            UiButton go = UiKit.Button("RESTORE", 22, "primary", new Vector2(210f, UiKit.TOUCH_MIN));
            go.name = "RestoreGo";
            row.AddChild(go);
            var follow = new RestoreFollow(frame, modal, le, note, new[] { go, cancel }, modal.Q<UiButton>("Close"));
            api.RestoredReady += follow.OnRestored;
            CoinsPage.Until(frame, modal, () =>
            {
                api.RestoredReady -= follow.OnRestored;
                follow.Gone = true;
            });
            go.Pressed += follow.Send;
            le.TextSubmitted += _ => follow.Send();
        }

        /// <summary>A popup with a call: while it is out the popup stays as it is, its buttons and the X greyed, and back does
        /// nothing (Stay).</summary>
        abstract class CallPopup
        {
            protected readonly IPopupFrame frame;
            protected readonly Label note;
            readonly VisualElement modal;
            readonly UiButton[] locks;
            readonly UiButton closeX;
            readonly Action back;                                // (the popup's own way back, while no call is out)
            protected bool sent;
            public bool Gone;

            protected CallPopup(IPopupFrame frame, VisualElement modal, Label note, UiButton[] locks, UiButton closeX)
            {
                this.frame = frame;
                this.modal = modal;
                this.note = note;
                this.locks = locks;
                this.closeX = closeX;
                back = frame.OnBack;
            }

            protected bool IsOpen() => !Gone && frame.Modal == modal;

            protected virtual void Lock(bool on)
            {
                sent = on;
                foreach (UiButton b in locks)
                    b.Disabled = on;
                if (closeX != null)
                {
                    closeX.Disabled = on;
                    closeX.style.opacity = on ? 0.35f : 1f;      // (it draws its own X: no greyed look of its own)
                }
                if (frame.Modal == modal)
                    frame.OnBack = on ? Stay : back;
            }
        }

        /// <summary>RestoreFollow: RESTORE COINS's /v1/recover. While the call is out (RESTORING...) the popup stays as it
        /// is: RESTORE, CANCEL and the X greyed, the code not editable, back does nothing (Stay): the server moves the
        /// coins whatever the phone does meanwhile, so the player is never left on a page whose coins change with no
        /// word. The answer: COINS RESTORED in the popup's place (ShowRestored: ServerApi keeps it for the bare lobby when
        /// the popup is gone by then), else why not and the popup usable again. A restore whose answer never came but
        /// that the ledger shows later (RestoredReady) says COINS RESTORED here too while the popup is open.</summary>
        sealed class RestoreFollow : CallPopup
        {
            readonly UiLineEdit field;

            public RestoreFollow(IPopupFrame frame, VisualElement modal, UiLineEdit field, Label note, UiButton[] locks, UiButton closeX)
                : base(frame, modal, note, locks, closeX) => this.field = field;

            public void Send()
            {
                if (sent)
                    return;                                   // (ENTER again while RESTORING...)
                string code = ServerApi.CleanCode(field.Text);
                if (code == "")
                {
                    note.text = CoinsTexts.CODE_SHORT;
                    return;
                }
                Lock(true);
                note.text = CoinsTexts.RESTORING;
                Api?.Recover(code, Answered);
            }

            void Answered(ServerReply r)
            {
                Lock(false);
                ServerApi api = Api;
                if (!IsOpen() || api == null)
                    return;
                if (!api.Restored.IsEmpty())
                    ShowRestored(frame);                      // (this restore's, or one before it whose answer never came)
                else if (!r.Ok)
                    note.text = CoinsTexts.RestoreError(api, r.Err, r.Data);
            }

            public void OnRestored()
            {
                if (IsOpen() && !sent)
                    ShowRestored(frame);
            }

            protected override void Lock(bool on)
            {
                base.Lock(on);
                field.Editable = !on;
            }
        }

        /// <summary>stay: a popup's back that does nothing (RESTORE COINS and GET A NEW CODE while their call is out).</summary>
        static void Stay()
        {
        }

        /// <summary>show_restored: COINS RESTORED (ServerApi.TakeRestored: said once): the coins and diamonds on this
        /// phone now and, when this phone's welcome bonus went back with them, a line that says so. Nothing when there
        /// is nothing to say.</summary>
        public static void ShowRestored(IPopupFrame frame)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            GDict r = api.TakeRestored();
            if (r.IsEmpty())
                return;
            frame.Notice(CoinsTexts.RESTORED_TITLE, CoinsTexts.Said(api, CoinsTexts.RestoredText(GV.Int(r.Get("coins", 0L)), GV.Int(r.Get("bonus_back", 0L)))));
        }

        /// <summary>The bare lobby's COINS RESTORED (LobbyCoins.process): in the coins' frame of `host` (the lobby's UI
        /// layer).</summary>
        public static void ShowRestored(VisualElement host) => ShowRestored(CoinsFrame.For(host));
    }
}
