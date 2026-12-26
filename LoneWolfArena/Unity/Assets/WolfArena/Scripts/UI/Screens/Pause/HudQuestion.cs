// scripts/hud_question.gd (main b2353d6; the file's last commit e648997), all of it, and ui.gd's draw_dialog_band: the
// in-match yes / no question (smallui lane), in the game's own colours and with its wave line (Tools/ported_from/look.txt).
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// hud_question.gd, class HudQuestion: a yes / no question in a match: a full-width dark BAND across the middle of the
    /// screen (UI.draw_dialog_band: ink, a short wave line, an accent line along its foot, a soft shadow above and below)
    /// over the dimmed match, the title in cream caps with a short teal bar under it at about 3/8 of the width, the question
    /// under it and two buttons at the band's lower right: the cream CANCEL and the teal yes. Every in-match question is this
    /// one component: SettingsPanel.ask / _ask builds it whenever the panel is in a match (QUIT MATCH, RESET &lt;tab&gt;,
    /// ...), the popup box elsewhere.
    /// Node names: this layer "Confirm" ("ConfirmClosed" once answered), the buttons "ConfirmCancel" and "ConfirmOk";
    /// Column holds the title, its bar and the question "Question" (a caller may add a line under them: PauseMenu's
    /// QuitWarning). Back (Android): the owner (SettingsPanel) closes the question first; a question with no such owner
    /// closes itself on back (GoBack: CANCEL), nothing else.
    /// </summary>
    public sealed class HudQuestion : VisualElement
    {
        /// <summary>The band's share of the screen height.</summary>
        public const float BAND_TOP = 0.29f;
        public const float BAND_BOTTOM = 0.70f;
        /// <summary>The title's left edge, a share of the width.</summary>
        public const float TEXT_X = 0.375f;
        public static readonly Vector2 BUTTON = new Vector2(166f, 50f);
        /// <summary>_draw_band's soft shadow above and below the band (px).</summary>
        public const float FADE = 26f;

        Canvas2D band;
        bool done;

        /// <summary>signal answered(yes): the answer (CANCEL, back and Dismiss() are a no).</summary>
        public event Action<bool> Answered;

        /// <summary>hud_question.gd `column`: the title, its bar, the question (and a caller's line under them).</summary>
        public UiBox Column { get; private set; }

        /// <summary>The band ("Band": a Control that draws _draw_band; the column and the buttons' row are in it).</summary>
        public Canvas2D Band => band;

        /// <summary>Answered already (hud_question.gd _done).</summary>
        public bool Done => done;

        /// <summary>hud_question.gd create: "A question ready to be added over what it asks about (added last: it covers
        /// it and takes the taps); `answered` tells the answer (CANCEL, back and dismiss() are a no)."</summary>
        public static HudQuestion Create(string title, string text, string okText)
        {
            var q = new HudQuestion();
            q.Build(title, text, okText);
            return q;
        }

        /// <summary>hud_question.gd dismiss: "Closes the question as CANCEL does (its owner closing it: back, a page
        /// change)."</summary>
        public void Dismiss() => Answer(false);

        /// <summary>hud_question.gd _notification(NOTIFICATION_WM_GO_BACK_REQUEST): "back answers the question with
        /// CANCEL, and only that" while it is shown and not answered. True when it answered.</summary>
        public bool GoBack()
        {
            if (done || hierarchy.parent == null || !UiLayout.IsVisible(this))
                return false;               // (is_inside_tree() and visible and not _done)
            Answer(false);
            return true;
        }

        // hud_question.gd _build
        void Build(string title, string text, string okText)
        {
            name = "Confirm";
            UiKit.FullRect(this);
            UiLayout.SetMouseFilter(this, UiLayout.MOUSE_FILTER_STOP);
            var shade = new UiColorRect { Color = new Color(0f, 0f, 0f, 0.55f) };
            UiKit.FullRect(shade);
            UiLayout.SetMouseFilter(shade, UiLayout.MOUSE_FILTER_IGNORE);
            Add(shade);
            band = new Canvas2D { name = "Band" };
            UiLayout.SetMouseFilter(band, UiLayout.MOUSE_FILTER_IGNORE);
            UiKit.Anchor(band, 0f, BAND_TOP, 1f, BAND_BOTTOM);
            band.Draw += ci => DrawBand(ci, band.Size);
            Add(band);
            var column = new UiBox(true) { name = "Column" };
            column.Separation = 10;
            UiKit.Anchor(column, TEXT_X, 0.14f, 0.94f, 0.7f);
            UiLayout.SetMouseFilter(column, UiLayout.MOUSE_FILTER_IGNORE);
            band.Add(column);
            Column = column;
            var t = UiKit.Label(title, 30, UiKit.TEXT, "heavy");
            t.name = "Title";
            column.AddChild(t);
            var bar = new UiColorRect { Color = UiColor.WithAlpha(UiKit.LINE, 0.34f) };
            UiLayout.SetCustomMinimumSize(bar, new Vector2(42f, 4f));
            UiLayout.SetSizeFlagsHorizontal(bar, UiLayout.SIZE_SHRINK_BEGIN);
            UiLayout.SetMouseFilter(bar, UiLayout.MOUSE_FILTER_IGNORE);
            column.AddChild(bar);
            var l = UiKit.Label(text, 19, UiKit.TEXT, "semi");
            l.name = "Question";
            l.style.whiteSpace = WhiteSpace.Normal;                  // autowrap_mode WORD_SMART
            UiLayout.SetCustomMinimumSize(l, new Vector2(380f, 0f)); // (the column's width: it fills it, as in Godot)
            column.AddChild(l);
            var row = new UiBox(false) { name = "Buttons", Alignment = UiBox.AlignmentMode.End };
            row.Separation = 34;
            UiKit.Anchor(row, 0.4f, 1f, 0.94f, 1f, 0f, -BUTTON.y - 56f, 0f, -56f);
            band.Add(row);
            var no = UiKit.Button("CANCEL", 18, "light", BUTTON);
            no.name = "ConfirmCancel";
            no.Pressed += () => Answer(false);
            row.AddChild(no);
            var yes = UiKit.Button(okText, 18, "primary", BUTTON);
            yes.name = "ConfirmOk";
            yes.Pressed += () => Answer(true);
            row.AddChild(yes);
        }

        /// <summary>hud_question.gd _draw_band: "The band: UI's dialog band with a soft shadow above and below it (it
        /// lifts off the dimmed match)." `s` is the band's size.</summary>
        public static void DrawBand(ICanvas2D ci, Vector2 s)
        {
            float fade = FADE;
            HudDraw.Vband(ci, new Rect(0f, -fade, s.x, fade), new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0.5f));
            HudDraw.Vband(ci, new Rect(0f, s.y, s.x, fade), new Color(0f, 0f, 0f, 0.5f), new Color(0f, 0f, 0f, 0f));
            DrawDialogBand(ci, s);
        }

        // hud_question.gd _answer
        void Answer(bool yes)
        {
            if (done)
                return;
            done = true;
            name = "ConfirmClosed";           // (a question asked right after takes the name "Confirm")
            UiLayout.SetVisible(this, false);
            RemoveFromHierarchy();            // (queue_free)
            Answered?.Invoke(yes);
        }

        // ------------------------------------------------------------------ ui.gd draw_dialog_band, draw_hazard

        /// <summary>ui.gd draw_dialog_band: the system dialogs' band (pause menu, quit dialog): full width, ink, a lighter
        /// wash on the left, a short wave line top-left and a thin accent line along the bottom. `line`: UI.ACCENT when not
        /// given.</summary>
        public static void DrawDialogBand(ICanvas2D ci, Vector2 s, Color? line = null)
        {
            Color l = line ?? UiColor.WithAlpha(UiKit.LINE, 0.34f);
            ci.DrawRect(new Rect(Vector2.zero, s), UiColor.WithAlpha(UiKit.PAGE_TOP, 0.95f));
            ci.DrawRect(new Rect(0f, 0f, (float)(s.x * 0.45), s.y), UiColor.WithAlpha(UiKit.LINE, 0.022f));
            DrawHazard(ci, new Rect(0f, 0f, 150f, 7f), 7f);
            ci.DrawRect(new Rect(0f, 7f, s.x, 1f), UiColor.WithAlpha(UiKit.LINE, 0.07f));
            DrawHazard(ci, new Rect(0f, (float)(s.y - 9.0), s.x, 5f), 6f, UiColor.WithAlpha(UiKit.LINE, 0.05f), Color.clear);
            ci.DrawRect(new Rect(0f, (float)(s.y - 3.0), s.x, 3f), UiColor.WithAlpha(l, 0.8f));
        }

        /// <summary>The house's wave line on a HUD canvas, where ui.gd drew draw_hazard's stripes (UiKit.DrawHazard).</summary>
        public static void DrawHazard(ICanvas2D ci, Rect r, float stripe = 8f, Color? col = null, Color? bg = null)
            => UiKit.DrawHazard(ci, r, stripe, col, bg);
    }
}
