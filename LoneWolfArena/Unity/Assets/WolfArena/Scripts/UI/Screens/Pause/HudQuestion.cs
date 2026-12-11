// scripts/hud_question.gd (main b2353d6; the file's last commit e648997), all of it, and ui.gd's draw_dialog_band
// (with draw_hazard on the canvas the band draws on): the in-match yes / no question (smallui lane).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// hud_question.gd, class HudQuestion: "A yes / no question in a match, in the reference's convention for a question
    /// there: a full-width dark BAND across the middle of the screen (UI.draw_dialog_band: near-black, a hazard tab, an
    /// accent line along its foot, a soft shadow above and below) over the dimmed match, the title in white caps with a
    /// short yellow bar under it at about 3/8 of the width, the question under it and two buttons at the band's lower
    /// right: the light grey CANCEL and the yellow yes. Every in-match question is this one component: SettingsPanel.ask /
    /// _ask builds it whenever the panel is in a match (QUIT MATCH, RESET &lt;tab&gt;, ...), the popup box elsewhere."
    /// Node names: this layer "Confirm" ("ConfirmClosed" once answered), the buttons "ConfirmCancel" and "ConfirmOk";
    /// Column holds the title, its bar and the question "Question" (a caller may add a line under them: PauseMenu's
    /// QuitWarning). Back (Android): the owner (SettingsPanel) closes the question first; a question with no such owner
    /// closes itself on back (GoBack: CANCEL), nothing else.
    /// </summary>
    public sealed class HudQuestion : VisualElement
    {
        /// <summary>The band's share of the screen height (the reference's 0.29-0.70).</summary>
        public const float BAND_TOP = 0.29f;
        public const float BAND_BOTTOM = 0.70f;
        /// <summary>The title's left edge, a share of the width (the reference's).</summary>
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
            var bar = new UiColorRect { Color = UiKit.ACCENT };
            UiLayout.SetCustomMinimumSize(bar, new Vector2(42f, 4f));
            UiLayout.SetSizeFlagsHorizontal(bar, UiLayout.SIZE_SHRINK_BEGIN);
            UiLayout.SetMouseFilter(bar, UiLayout.MOUSE_FILTER_IGNORE);
            column.AddChild(bar);
            var l = UiKit.Label(text, 19, new Color(0.9f, 0.9f, 0.9f), "semi");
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

        /// <summary>ui.gd draw_dialog_band: "The system-dialog band (reference information dialog, pause menu, quit
        /// dialog): full width, near-black warm brown, a lighter wash on the left, faint diagonal streaks on the right,
        /// a hazard tab top-left and a thin accent line along the bottom." `line`: UI.ACCENT when not given.</summary>
        public static void DrawDialogBand(ICanvas2D ci, Vector2 s, Color? line = null)
        {
            Color l = line ?? UiKit.ACCENT;
            ci.DrawRect(new Rect(Vector2.zero, s), new Color(0.114f, 0.10f, 0.075f, 0.95f));
            ci.DrawRect(new Rect(0f, 0f, (float)(s.x * 0.45), s.y), new Color(1f, 1f, 1f, 0.022f));
            for (int i = 0; i < 7; i++)
            {
                double x = s.x * (0.72 + i * 0.035);
                ci.DrawLine(new Vector2((float)(x + s.y * 0.35), (float)(s.y * 0.08)), new Vector2((float)x, (float)(s.y * 0.6)),
                    new Color(1f, 1f, 1f, 0.035f), 1f, true);
            }
            DrawHazard(ci, new Rect(0f, 0f, 150f, 7f), 7f);
            ci.DrawRect(new Rect(0f, 7f, s.x, 1f), new Color(1f, 1f, 1f, 0.07f));
            DrawHazard(ci, new Rect(0f, (float)(s.y - 9.0), s.x, 5f), 6f, new Color(1f, 1f, 1f, 0.05f), Color.clear);
            ci.DrawRect(new Rect(0f, (float)(s.y - 3.0), s.x, 3f), UiColor.WithAlpha(l, 0.8f));
        }

        static readonly Vector2[] hazardRect = new Vector2[4], hazardStripe = new Vector2[4];
        static readonly List<Vector2> hazardClipped = new List<Vector2>(8), hazardScratch = new List<Vector2>(8);

        /// <summary>ui.gd draw_hazard on a canvas (UiKit.DrawHazard draws on the kit's PolyCanvas): "Hazard stripes
        /// filling `r`, slanted like the rest of the kit: `col` stripes over `bg` (dark by default; Color.TRANSPARENT
        /// stripes straight onto what is below)", each stripe cut to the rect (Geometry2D.intersect_polygons: the
        /// stripe and the rect are convex, so one polygon or none). col: UI.ACCENT, bg: (0.05, 0.05, 0.05, 0.9) when
        /// not given. Allocates nothing.</summary>
        public static void DrawHazard(ICanvas2D ci, Rect r, float stripe = 8f, Color? col = null, Color? bg = null)
        {
            Color c = col ?? UiKit.ACCENT;
            Color b = bg ?? new Color(0.05f, 0.05f, 0.05f, 0.9f);
            if (b.a > 0f)
                ci.DrawRect(r, b);
            hazardRect[0] = r.position;
            hazardRect[1] = new Vector2(r.xMax, r.y);
            hazardRect[2] = r.max;
            hazardRect[3] = new Vector2(r.x, r.yMax);
            double x = r.x - (double)r.height;
            while (x < r.xMax)
            {
                hazardStripe[0] = new Vector2((float)x, r.yMax);
                hazardStripe[1] = new Vector2((float)(x + r.height), r.y);
                hazardStripe[2] = new Vector2((float)(x + r.height + stripe), r.y);
                hazardStripe[3] = new Vector2((float)(x + stripe), r.yMax);
                UiMesh.ClipConvex(hazardStripe, hazardRect, hazardClipped, hazardScratch);
                if (hazardClipped.Count >= 3)
                    ci.DrawColoredPolygon(hazardClipped, c);
                x += stripe * 2.0;
            }
        }
    }
}
