using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// The recovery code's page that opens by itself (not in Godot: Tools/ported_from/gap_doors.txt THE RECOVERY CODE COMES BY ITSELF;
    /// when: ServerApi.CodeDue): coins that were bought are lost with the phone when nobody wrote the code down. The popup (CodePage)
    /// says why in one line (CodeWhy) and shows the code's own plate (CoinsAccount.RecoveryBox: the code, I SAVED IT) and LATER
    /// (CodeLater); to a player with no code on this phone it offers a new one in the plate's place (GET A NEW CODE, as ACCOUNT does),
    /// and I HAVE IT for LATER. LATER, the X and the phone's back are the same: he goes on to where he was going, and it comes again
    /// only with the next purchase and before the first withdrawal.
    /// ENTRY POINTS: AfterPurchase (its own words were read: DONE on the payment's page, and the bare lobby: CoinsPopups.BareLobby) and
    /// BeforeWithdrawal (WITHDRAW's form). Both go on at once when there is nothing to say.
    /// </summary>
    public static class CoinsCode
    {
        const float WIDTH = 680f, TEXT_W = 600f;

        static ServerApi Api => Services.TryGet(out ServerApi api) ? api : null;

        /// <summary>After a purchase, its own words read; then `on`.</summary>
        public static void AfterPurchase(IPopupFrame frame, Action on)
        {
            ServerApi api = Api;
            if (api != null && !api.Closed && !api.CodeDue(false))
                api.CodeAnswered(false);                         // (nothing to say of what was bought by now: the lobby asks no more)
            Show(frame, false, on);
        }

        /// <summary>Before a withdrawal is asked for; then `on`.</summary>
        public static void BeforeWithdrawal(IPopupFrame frame, Action on) => Show(frame, true, on);

        static void Show(IPopupFrame frame, bool withdrawing, Action on)
        {
            ServerApi api = Api;
            if (api == null || !api.CodeDue(withdrawing))
            {
                on();
                return;
            }
            string id = api.Cloud != null ? api.Cloud.MyId ?? "" : "";
            string code = api.KeptRecovery(id, api.RecoveryPath);
            void Again() => Show(frame, withdrawing, on);
            void Answered()
            {
                api.CodeAnswered(withdrawing);
                on();
            }
            UiBox v = frame.OpenModal(code != "" && api.KeptCodeIsNew() ? NewRecoveryCode.SHOWN_TITLE : CoinsTexts.CODE_TITLE, WIDTH);
            v.name = "CodePage";
            frame.OnBack = Answered;
            Label why = UiKit.Label(code != "" ? CoinsTexts.CODE_SAFE : CoinsTexts.CODE_SAFE_YOURS, 20, UiKit.TEXT, "heavy");
            why.name = "CodeWhy";
            why.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(why, new Vector2(TEXT_W, 0f));
            v.AddChild(why);
            if (code != "")
                v.AddChild(CoinsAccount.RecoveryBox(frame, api, code, Answered, Again));
            else
                v.AddChild(CoinsAccount.NewCodeRow(frame, api, Again));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            v.AddChild(row);
            bool has = code == "" && api.NewCodeLine() == NewRecoveryCode.LINE;      // (he wrote it down, as far as this phone knows)
            UiButton later = UiKit.Button(has ? CoinsTexts.CODE_HAVE : CoinsTexts.CODE_LATER, 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            later.name = "CodeLater";
            later.Pressed += frame.Back;
            row.AddChild(later);
            void Follow()
            {
                if (api.KeptRecovery(id, api.RecoveryPath) != code)
                    Again();                                     // (the server: this code is not the newest any more; or the account moved)
            }
            api.AccountChanged += Follow;
            CoinsPage.Until(frame, frame.Modal, () => api.AccountChanged -= Follow);
        }
    }
}
