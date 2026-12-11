// settings_panel.gd _ask's in-match branch (main b2353d6) (smallui lane): in a match the panel's question is the
// in-match band, HudQuestion, not the popup box.
using System;

namespace WolfArena.UI
{
    public sealed partial class SettingsPanel
    {
        /// <summary>settings_panel.gd _ask, `if in_match:`: "In a match the question is the in-match band (HudQuestion:
        /// CANCEL light grey, the yes yellow)" (the yes is never red there). The answer clears the open question if it
        /// is still this one; the yes runs `onOk`. Ask returns the band's column (a caller's line goes under the
        /// question: the band's buttons are not in it).</summary>
        void AskBand(string title, string text, string okText, Action onOk)
        {
            var q = HudQuestion.Create(title, text, okText);
            q.Answered += agreed =>
            {
                if (askLayer == q)
                    askLayer = null;
                if (agreed)
                    onOk?.Invoke();
            };
            Add(q);
            askLayer = q;
            askCol = q.Column;
        }
    }
}
