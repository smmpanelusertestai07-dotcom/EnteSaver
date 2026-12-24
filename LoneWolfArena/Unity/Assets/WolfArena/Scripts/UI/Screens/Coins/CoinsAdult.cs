using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// ARE YOU 18 OR OLDER? (not in Godot: Tools/ported_from/gap_doors.txt): the one question before adding coins, a room with an entry
    /// fee and withdrawing, where the owner has it asked (ServerApi.AsksAdult: his setting adult_only is on and this account has not
    /// said YES on this phone), and whenever the server refuses a call for want of it (403 "adult").
    /// ENTRY POINTS: Before (the way goes on at once when nothing is to be asked) and Ask (after the server's no). The popup
    /// (AdultAsk): why it is asked (AdultWhy), NO and YES side by side (AdultNo, AdultYes), one as large and as plain as the other. YES
    /// is told to the server (ServerApi.SayAdult) and then the player is where he wanted to go, with no second tap; without its answer
    /// AdultNote says so, nothing is kept and both can be tapped again. NO, the X and the phone's back go back: nothing is sent, nothing
    /// is kept, and the next time it is asked again. CoinsBuy, CoinsPage and CoinsWithdraw ask it, and the rooms (RoomsFlow, through
    /// RoomsEnv.AskAdult).
    /// </summary>
    public static class CoinsAdult
    {
        const float WIDTH = 640f, TEXT_W = 560f;
        static readonly Vector2 BUTTON = new Vector2(230f, UiKit.TOUCH_MIN);

        static ServerApi Api => Services.TryGet(out ServerApi api) ? api : null;

        /// <summary>`go`, after the question when it is due (`what`: the server's name of the part, "buy", "withdraw" or "paid");
        /// NO: `no`.</summary>
        public static void Before(IPopupFrame frame, string what, Action go, Action no)
        {
            ServerApi api = Api;
            if (api != null && api.AsksAdult())
                Ask(frame, what, go, no);
            else
                go();
        }

        /// <summary>The question; `yes` once the server has the answer, `no` for NO, X and back. A popup that went meanwhile (back while
        /// the answer was on its way) takes nobody anywhere.</summary>
        public static void Ask(IPopupFrame frame, string what, Action yes, Action no)
        {
            ServerApi api = Api;
            if (api == null)
                return;
            UiBox v = frame.OpenModal(CoinsTexts.ADULT_ASK, WIDTH);
            v.name = "AdultAsk";
            frame.OnBack = no;
            VisualElement modal = frame.Modal;
            v.AddChild(Wrapped("AdultWhy", CoinsTexts.AdultWhy(what), 20, UiKit.TEXT));
            Label note = Wrapped("AdultNote", "", 17, UiKit.ACCENT);
            v.AddChild(note);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.Center };
            row.Separation = 24;
            v.AddChild(row);
            UiButton nay = Answer(row, "AdultNo", CoinsTexts.ADULT_NO);
            UiButton yea = Answer(row, "AdultYes", CoinsTexts.ADULT_YES);
            nay.Pressed += frame.Back;
            yea.Pressed += () =>
            {
                nay.Disabled = yea.Disabled = true;
                note.style.color = UiKit.ACCENT;
                note.text = CoinsTexts.SENDING;
                api.SayAdult(r =>
                {
                    if (frame.Modal != modal)
                        return;
                    if (r.Ok)
                    {
                        frame.CloseModal();
                        yes();
                        return;
                    }
                    nay.Disabled = yea.Disabled = false;
                    note.style.color = UiColor.Lightened(UiKit.BAD, 0.2f);
                    note.text = CoinsTexts.AdultNoAnswer(r.Err, r.Data);
                });
            };
        }

        static UiButton Answer(UiBox row, string name, string caption)
        {
            UiButton b = UiKit.Button(caption, 24, "light", BUTTON);
            b.name = name;
            row.AddChild(b);
            return b;
        }

        static Label Wrapped(string name, string text, int size, Color color)
        {
            Label l = UiKit.Label(text, size, color, "semi");
            l.name = name;
            l.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(l, new Vector2(TEXT_W, 0f));
            return l;
        }
    }
}
