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
        /// <summary>draw_page_bg's warm glow up right: radial_glow of this colour.</summary>
        public static readonly Color PAGE_GLOW = new Color(0.85f, 0.45f, 0.25f, 0.14f);

        /// <summary>radial_glow's size in pixels (a 128 x 128 GradientTexture2D).</summary>
        public const int GLOW_SIZE = 128;

        static readonly PolyCanvas tabCanvas = new PolyCanvas();   // side tabs' draw signal scratch (one thread)
        static readonly Dictionary<string, GradientTexture2D> glows = new Dictionary<string, GradientTexture2D>(StringComparer.Ordinal);
        static readonly Vector2[] pageQuad = new Vector2[4];
        static readonly Color[] pageColors = new Color[4];
        static readonly Vector2[] notch = new Vector2[3];

        /// <summary>
        /// ui.gd side_tab: "A boxed side tab of a full page (FRIENDS, PROFILE): a dark box with a light lower edge;
        /// the open one solid yellow with dark text, black hazard stripes down its left edge and a cut corner. Call
        /// it again with `on` to restyle (style_side_tab)." The caption from the left (alignment LEFT), wrapped
        /// between words; a tap plays "ui_select".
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

        /// <summary>ui.gd style_side_tab: the tab open (yellow, dark caption, the marks of draw_tab_selected) or not
        /// (TAB_DARK with a light lower edge, a lighter box under the finger); meta "on" says which.</summary>
        public static void StyleSideTab(UiButton b, bool on)
        {
            UiLayout.SetMeta(b, "on", on);
            var tone = on ? ACCENT : TAB_DARK;
            var st = Chamfer(tone, 10, 0, Color.clear, 0f, new[] { "br" });
            st.ContentMarginLeft = 22f;
            st.ContentMarginRight = 10f;
            if (!on)
            {
                st.BorderWidthBottom = 2;
                st.BorderColor = new Color(1f, 1f, 1f, 0.16f);
            }
            var hover = (StyleBoxFlat)st.Duplicate();
            hover.BgColor = on ? UiColor.Lightened(tone, 0.08f) : new Color(0.16f, 0.13f, 0.17f, 0.95f);
            foreach (var state in new[] { "normal", "pressed", "hover_pressed", "disabled" })
                b.AddThemeStyleboxOverride(state, st);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            var fg = on ? INK : TEXT;
            foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                b.AddThemeColorOverride(c, fg);
            b.MarkDirtyRepaint();
        }

        /// <summary>ui.gd draw_tab_selected: "Marks of a selected (yellow) tab, like the reference vault tabs: black
        /// hazard stripes down the left edge, a thin cut line across the top-left corner and a dark notch
        /// bottom-right", for a tab of `s`.</summary>
        public static void DrawTabSelected(PolyCanvas ci, Vector2 s)
        {
            DrawHazard(ci, new Rect(0f, 0f, 9f, s.y), 4f, UiColor.WithAlpha(INK, 0.85f), Color.clear);
            ci.DrawLine(new Vector2(9f, 15f), new Vector2(24f, 0f), UiColor.WithAlpha(INK, 0.55f), 1.5f, true);
            const float n = 13f;
            notch[0] = new Vector2(s.x - n - 4f, s.y);
            notch[1] = new Vector2(s.x - 4f, s.y - n);
            notch[2] = new Vector2(s.x - 4f, s.y);
            ci.DrawColoredPolygon(notch, UiColor.WithAlpha(INK, 0.5f));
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

        /// <summary>ui.gd draw_page_bg: "A full page's backdrop: the dark purple-brown ramp with a soft warm glow up
        /// right", over `s` (PAGE_TOP top-left to PAGE_BOTTOM bottom-right, the other corners between), the glow
        /// (RadialGlow(PAGE_GLOW)) over (0.45, -0.35) of s, 0.7 x 0.9 of it.</summary>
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
