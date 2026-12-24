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
        public static readonly Color PAGE_GLOW = UiColor.WithAlpha(Palette.Text, 0.04f);

        /// <summary>How wide the teal bar at a chosen tab's left edge is.</summary>
        public const float TAB_BAR = 4f;

        /// <summary>radial_glow's size in pixels (a 128 x 128 GradientTexture2D).</summary>
        public const int GLOW_SIZE = 128;

        static readonly PolyCanvas tabCanvas = new PolyCanvas();   // side tabs' draw signal scratch (one thread)
        static readonly Dictionary<string, GradientTexture2D> glows = new Dictionary<string, GradientTexture2D>(StringComparer.Ordinal);
        static readonly Vector2[] pageQuad = new Vector2[4];
        static readonly Color[] pageColors = new Color[4];
        static readonly Vector2[] tabBar = new Vector2[4];

        /// <summary>
        /// ui.gd side_tab: a boxed side tab of a full page (FRIENDS, PROFILE, SETTINGS): a dark box with a light lower
        /// edge and a dimmed word; the open one a dark card with a cream word and a teal bar at its left edge. Call it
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
            b.AddThemeFontOverride("heavy");
            b.AddThemeFontSizeOverride(size);
            b.Draw += mgc =>
            {
                if (!(UiLayout.GetMeta(b, "on") is bool isOn) || !isOn) return;
                DrawTabSelected(tabCanvas, b.Size);
                tabCanvas.Paint(mgc);
            };
            StyleSideTab(b, on);
            b.Pressed += () => Play("ui_select", -6.0);
            return b;
        }

        /// <summary>ui.gd style_side_tab: the tab open (CARD, cream caption, the bar of draw_tab_selected) or not
        /// (TAB_DARK with a light lower edge and a dimmed caption, a lighter box under the finger); meta "on" says
        /// which.</summary>
        public static void StyleSideTab(UiButton b, bool on)
        {
            UiLayout.SetMeta(b, "on", on);
            var tone = on ? CARD : TAB_DARK;
            var st = Chamfer(tone, 10, 0, Color.clear, 0f);
            st.ContentMarginLeft = 22f;
            st.ContentMarginRight = 10f;
            if (!on)
            {
                st.BorderWidthBottom = 2;
                st.BorderColor = new Color(1f, 1f, 1f, 0.16f);
            }
            var hover = (StyleBoxFlat)st.Duplicate();
            hover.BgColor = on ? UiColor.Lightened(tone, 0.08f) : UiColor.WithAlpha(CARD, 0.7f);
            foreach (var state in new[] { "normal", "pressed", "hover_pressed", "disabled" })
                b.AddThemeStyleboxOverride(state, st);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            var fg = on ? TEXT : TEXT_DIM;
            foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(c, fg);
            b.MarkDirtyRepaint();
        }

        /// <summary>ui.gd draw_tab_selected: the mark of the open tab, a teal bar down its left edge (its top follows the
        /// plate's cut), for a tab of `s`.</summary>
        public static void DrawTabSelected(PolyCanvas ci, Vector2 s)
        {
            TabBarPoints(s);
            ci.DrawColoredPolygon(tabBar, ACCENT);
        }

        /// <summary>The same on a drawn button's canvas (the mode page's list).</summary>
        public static void DrawTabSelected(ICanvas2D ci, Vector2 s)
        {
            TabBarPoints(s);
            ci.DrawColoredPolygon(tabBar, ACCENT);
        }

        static void TabBarPoints(Vector2 s)
        {
            tabBar[0] = new Vector2(0f, 10f);
            tabBar[1] = new Vector2(TAB_BAR, 10f - TAB_BAR);
            tabBar[2] = new Vector2(TAB_BAR, s.y);
            tabBar[3] = new Vector2(0f, s.y);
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
            pageColors[1] = UiColor.Lerp(PAGE_TOP, PAGE_BOTTOM, 0.4f);
            pageColors[2] = PAGE_BOTTOM;
            pageColors[3] = UiColor.Lerp(PAGE_TOP, PAGE_BOTTOM, 0.6f);
            ci.DrawPolygon(pageQuad, pageColors);
            ci.DrawTextureRectRegion(RadialGlow(PAGE_GLOW).Texture, new Rect(s.x * 0.45f, -s.y * 0.35f, s.x * 0.7f, s.y * 0.9f),
                new Rect(0f, 0f, 1f, 1f), Color.white);
        }
    }
}
