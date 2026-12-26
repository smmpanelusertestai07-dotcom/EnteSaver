using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/ui.gd (pin 19eeff1) side_tab, style_side_tab, draw_tab_selected, radial_glow and draw_page_bg: the
    /// boxed side tabs of a full page (SETTINGS' column; FRIENDS and PROFILE later) and a full page's backdrop.
    /// </summary>
    public static partial class UiKit
    {
        /// <summary>draw_page_bg's glow up right: a low sun behind the clouds (cream, faint: the words on it stay readable).</summary>
        public static readonly Color PAGE_GLOW = UiColor.WithAlpha(Palette.White, 0.04f);

        /// <summary>How wide the teal bar at a chosen row's left edge is.</summary>
        public const float TAB_BAR = 4f;

        /// <summary>radial_glow's size in pixels (a 128 x 128 GradientTexture2D).</summary>
        public const int GLOW_SIZE = 128;

        static readonly Dictionary<string, GradientTexture2D> glows = new Dictionary<string, GradientTexture2D>(StringComparer.Ordinal);
        static readonly Vector2[] pageQuad = new Vector2[4];
        static readonly Color[] pageColors = new Color[4];
        static readonly Vector2[] tabBar = new Vector2[4];

        /// <summary>
        /// ui.gd side_tab: a boxed side tab of a full page (FRIENDS, PROFILE, SETTINGS): a quiet dark box and a quiet
        /// word; the open one a teal plate with a word in ink: one look tells where you are. Its letters are the ones of the
        /// page's title (TAB_FONT). Call it
        /// again with `on` to restyle (style_side_tab). The caption from the left (alignment LEFT), wrapped between
        /// words; a tap plays "ui_select".
        /// </summary>
        public static UiButton SideTab(string text, bool on, int size = 22, Vector2? minSize = null)
        {
            var b = new UiButton();
            b.text = text;
            b.focusable = false;
            b.style.unityTextAlign = TextAnchor.MiddleLeft;   // alignment HORIZONTAL_ALIGNMENT_LEFT
            b.CustomMinimumSize = minSize ?? new Vector2(200f, 64f);
            b.style.whiteSpace = WhiteSpace.Normal;           // autowrap_mode WORD_SMART
            b.AddThemeFontOverride(TAB_FONT);
            b.AddThemeFontSizeOverride(size);
            StyleSideTab(b, on);
            b.Pressed += () => Play("ui_select", -6.0);
            return b;
        }

        /// <summary>The one letter of a page's title and of its side tabs, and the title's size.</summary>
        public const string TAB_FONT = "bold";
        public const int PAGE_TITLE = 28;

        /// <summary>How strong a closed tab's box and its word are, and its box under the finger.</summary>
        public const float TAB_OFF = 0.55f, TAB_WORD = 0.8f, TAB_HELD = 0.85f;

        /// <summary>ui.gd style_side_tab: the tab open (a teal plate on its darker foot, the word in ink, as the main button) or
        /// not (a quiet box and word, a card under the finger); meta "on" says which.</summary>
        public static void StyleSideTab(UiButton b, bool on)
        {
            UiLayout.SetMeta(b, "on", on);
            var st = Chamfer(on ? ACCENT : UiColor.WithAlpha(TAB_DARK, TAB_OFF), 10, 0, Color.clear, 0f);
            st.ContentMarginLeft = 22f;
            st.ContentMarginRight = 10f;
            if (on)
            {
                st.BorderWidthBottom = 3;
                st.BorderColor = ACCENT_EDGE;
            }
            var hover = (StyleBoxFlat)st.Duplicate();
            hover.BgColor = on ? UiColor.Lightened(ACCENT, 0.08f) : UiColor.WithAlpha(CARD, 0.88f);
            var held = (StyleBoxFlat)st.Duplicate();
            held.BgColor = on ? UiColor.Darkened(ACCENT, TEAL_PRESSED) : UiColor.WithAlpha(CARD, TAB_HELD);
            foreach (var state in new[] { "normal", "disabled" })
                b.AddThemeStyleboxOverride(state, st);
            foreach (var state in new[] { "pressed", "hover_pressed" })
                b.AddThemeStyleboxOverride(state, held);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            var fg = on ? Palette.White : UiColor.WithAlpha(TEXT, TAB_WORD);
            foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(c, fg);
            b.MarkDirtyRepaint();
        }

        /// <summary>ui.gd draw_tab_selected: the mark of the chosen row in the mode page's list, a teal bar down its left edge (its
        /// top follows the plate's cut), for a row of `s`. (PLAY stands on that page: a whole teal row would be a second one.)</summary>
        public static void DrawTabSelected(ICanvas2D ci, Vector2 s)
        {
            tabBar[0] = new Vector2(0f, 10f);
            tabBar[1] = new Vector2(TAB_BAR, 10f - TAB_BAR);
            tabBar[2] = new Vector2(TAB_BAR, s.y);
            tabBar[3] = new Vector2(0f, s.y);
            ci.DrawColoredPolygon(tabBar, ACCENT);
        }

        /// <summary>ui.gd radial_glow: "Soft radial glow (cached per colour): `col` in the middle fading out at the
        /// edge of the rect it is drawn into, so it never spills outside a card": a 128 x 128 GradientTexture2D,
        /// FILL_RADIAL from the middle to the right edge, its alpha 1, 0.55, 0.16 and 0 of col's at 0, 0.35, 0.7, 1.
        /// Cached by col.to_html() (8-bit channels).</summary>
        public static GradientTexture2D RadialGlow(Color col)
        {
            string key = ToHtml(col);
            if (glows.TryGetValue(key, out var cached)) return cached;
            var g = new GradientTexture2D(
                new[] { 0f, 0.35f, 0.7f, 1f },
                new[] { col, UiColor.WithAlpha(col, col.a * 0.55f), UiColor.WithAlpha(col, col.a * 0.16f), UiColor.WithAlpha(col, 0f) },
                GLOW_SIZE, GLOW_SIZE, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), radial: true);
            glows[key] = g;
            return g;
        }

        /// <summary>ui.gd draw_page_bg: a full page's backdrop: the ink ramp with a soft light glow up right, over `s`
        /// (PAGE_TOP top-left to PAGE_BOTTOM bottom-right, the other corners between), the glow (RadialGlow(PAGE_GLOW))
        /// over (0.45, -0.35) of s, 0.7 x 0.9 of it.</summary>
        public static void DrawPageBg(PolyCanvas ci, Vector2 s)
        {
            pageQuad[0] = Vector2.zero;
            pageQuad[1] = new Vector2(s.x, 0f);
            pageQuad[2] = s;
            pageQuad[3] = new Vector2(0f, s.y);
            pageColors[0] = PAGE_TOP;
            pageColors[1] = UiColor.Lerp(PAGE_TOP, Palette.Deep, 0.4f);
            pageColors[2] = Palette.Deep;
            pageColors[3] = UiColor.Lerp(PAGE_TOP, Palette.Deep, 0.6f);
            ci.DrawPolygon(pageQuad, pageColors);
            ci.DrawTextureRectRegion(RadialGlow(PAGE_GLOW).Texture, new Rect(s.x * 0.45f, -s.y * 0.35f, s.x * 0.7f, s.y * 0.9f),
                new Rect(0f, 0f, 1f, 1f), Color.white);
        }
    }
}
