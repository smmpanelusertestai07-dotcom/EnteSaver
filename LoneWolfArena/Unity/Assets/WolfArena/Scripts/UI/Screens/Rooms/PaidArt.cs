// The PAID CUSTOM drawings, ported from scripts/prize_banner.gd (draw_trophy, draw_paid_icon, draw_burst) and the parts of
// scripts/lobby_coins.gd they use (draw_coin, draw_gem, draw_mini_gem), on the hud lane's ICanvas2D. Static drawings: the
// prize banner, the room page's ENTRY chip, the PAID CUSTOM tab and cards and the results screen's trophy line them.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Server;

namespace WolfArena.UI
{
    public static class PaidArt
    {
        public static readonly Color GOLD_HI = new Color(1.0f, 0.86f, 0.36f);
        public static readonly Color GOLD_LO = new Color(0.78f, 0.5f, 0.05f);
        public static readonly Color COIN_DARK = new Color(0.45f, 0.28f, 0.0f);          // LobbyCoins.COIN_DARK
        public static readonly Color GEM_BLUE = new Color(0.45f, 0.82f, 1.0f);           // LobbyCoins.GEM_BLUE: the DIAMONDS' words and numbers
        const float GEM_BIG_FILL = 0.70f * 0.94f;
        const float GEM_SMALL_FILL = 0.94f * 0.94f;
        static readonly Color MINI_BODY_COL = new Color(0.11f, 0.57f, 0.85f);
        static readonly Color MINI_CROWN_COL = new Color(0.62f, 0.9f, 1.0f);
        static readonly Color MINI_MID_COL = new Color(0.42f, 0.8f, 0.98f);
        // (static buffers: the drawings run every frame of a paid match and allocate nothing)
        static readonly Vector2[] Fang = new Vector2[3];
        static readonly Vector2[] Cup = new Vector2[8];
        static readonly Vector2[] CupHi = new Vector2[6];
        static readonly Vector2[] Base = new Vector2[4];
        static Texture2D gemBig, gemSmall;
        static bool gemLoaded;
        static readonly Color WHITE_LINE = new Color(1f, 1f, 1f, 0.55f);
        static readonly Vector2[] MiniGem = { new Vector2(-1, -0.3f), new Vector2(-0.5f, -0.8f), new Vector2(0.5f, -0.8f), new Vector2(1, -0.3f), new Vector2(0, 1) };
        static readonly Vector2[] MiniCrown = { new Vector2(-1, -0.3f), new Vector2(-0.5f, -0.8f), new Vector2(0.5f, -0.8f), new Vector2(1, -0.3f) };
        static readonly Vector2[] MiniMid = { new Vector2(-0.38f, -0.3f), new Vector2(0.38f, -0.3f), new Vector2(0, 1) };

        /// <summary>LobbyCoins.draw_coin: our coin, a gold disc with a darker rim and an inner ring around a small fang mark, `r` its radius, centred on `c`.</summary>
        public static void DrawCoin(ICanvas2D ci, Vector2 c, float r)
        {
            HudDraw.Disk(ci, c + new Vector2(0f, r * 0.14f), r, COIN_DARK);          // (its edge, seen under it)
            HudDraw.Disk(ci, c, r, UiKit.ACCENT_EDGE);
            HudDraw.Disk(ci, c, r * 0.84, UiKit.ACCENT);
            HudDraw.Ring(ci, c, r * 0.6, UiKit.ACCENT_EDGE, Math.Max(1.5f, r * 0.1f));
            float k = r * 0.3f;
            Fang[0] = c + new Vector2(-k, -k * 0.75f);
            Fang[1] = c + new Vector2(k, -k * 0.75f);
            Fang[2] = c + new Vector2(0f, k * 1.15f);
            ci.DrawColoredPolygon(Fang, UiKit.ACCENT_EDGE);
        }

        /// <summary>LobbyCoins.draw_gem: our gem (a DIAMOND) centred on `c`, 2.2 r across and 1.9 r high (its picture, drawn nothing when the art is missing).</summary>
        public static void DrawGem(ICanvas2D ci, Vector2 c, float r, float alpha = 1f)
        {
            bool big = r >= 20f;
            float fill = big ? GEM_BIG_FILL : GEM_SMALL_FILL;
            float side = 2.2f * r / fill;
            float dy = side * 0.07f * (big ? 0.70f : 0.94f);       // (the gem sits a little low in its picture)
            if (!gemLoaded || (gemBig == null && gemSmall == null))
            {
                gemLoaded = true;
                gemBig = UiKit.IconTexture("gem");
                gemSmall = UiKit.IconTexture("gem_small");
            }
            Texture2D tex = big ? gemBig : gemSmall;
            if (tex != null)
                ci.DrawTextureRect(tex, new Rect(c - new Vector2(side * 0.5f, side * 0.5f + dy), new Vector2(side, side)), new Color(1f, 1f, 1f, alpha));
        }

        /// <summary>LobbyCoins.draw_mini_gem: one small gem of the bursts at `p`, `r` its half width, turned by `spin` (0..1 squashes it).</summary>
        public static void DrawMiniGem(ICanvas2D ci, Vector2 p, float r, float spin, float a)
        {
            ci.DrawSetTransform(p, 0f, new Vector2(r * spin, r));
            ci.DrawColoredPolygon(MiniGem, UiColor.WithAlpha(MINI_BODY_COL, a));
            ci.DrawColoredPolygon(MiniCrown, UiColor.WithAlpha(MINI_CROWN_COL, a));
            ci.DrawColoredPolygon(MiniMid, UiColor.WithAlpha(MINI_MID_COL, a));
            ci.DrawSetTransform(Vector2.zero, 0f, Vector2.one);
        }

        /// <summary>
        /// PrizeBanner.draw_trophy: a gold trophy of height `h` centred at `c`: cup, handles, stem and base. glint: seconds into its
        /// GLINT_S cycle (its first 0.6 s: a pulse and a four-point glint; -1: none).
        /// </summary>
        public static void DrawTrophy(ICanvas2D ci, Vector2 c, float h, float glint = -1f)
        {
            float pulse = 1f;
            if (glint >= 0f && glint < 0.6f)
                pulse = 1f + 0.12f * Mathf.Sin(glint / 0.6f * Mathf.PI);
            float s = h / 32f * pulse;
            Vector2 o = c + new Vector2(0f, -2f * s);
            Cup[0] = o + new Vector2(-9, -12) * s; Cup[1] = o + new Vector2(9, -12) * s; Cup[2] = o + new Vector2(8, -4) * s;
            Cup[3] = o + new Vector2(5, 2) * s; Cup[4] = o + new Vector2(2, 4) * s; Cup[5] = o + new Vector2(-2, 4) * s;
            Cup[6] = o + new Vector2(-5, 2) * s; Cup[7] = o + new Vector2(-8, -4) * s;
            ci.DrawArc(o + new Vector2(-9f, -6.5f) * s, 4.2f * s, Mathf.PI * 0.5f, Mathf.PI * 1.5f, 10, GOLD_LO, 2.2f * s, true);
            ci.DrawArc(o + new Vector2(9f, -6.5f) * s, 4.2f * s, -Mathf.PI * 0.5f, Mathf.PI * 0.5f, 10, GOLD_LO, 2.2f * s, true);
            ci.DrawColoredPolygon(Cup, GOLD_LO);
            CupHi[0] = o + new Vector2(-9, -12) * s; CupHi[1] = o + new Vector2(1, -12) * s; CupHi[2] = o + new Vector2(0, 4) * s;
            CupHi[3] = o + new Vector2(-2, 4) * s; CupHi[4] = o + new Vector2(-5, 2) * s; CupHi[5] = o + new Vector2(-8, -4) * s;
            ci.DrawColoredPolygon(CupHi, GOLD_HI);
            ci.DrawRect(new Rect(o + new Vector2(-1.6f, 4f) * s, new Vector2(3.2f, 6f) * s), GOLD_LO);
            Base[0] = o + new Vector2(-7, 14) * s; Base[1] = o + new Vector2(7, 14) * s; Base[2] = o + new Vector2(5, 10) * s; Base[3] = o + new Vector2(-5, 10) * s;
            ci.DrawColoredPolygon(Base, GOLD_HI);
            ci.DrawRect(new Rect(o + new Vector2(-8, 14) * s, new Vector2(16f, 2.6f) * s), GOLD_LO);
            ci.DrawLine(o + new Vector2(-6f, -9.5f) * s, o + new Vector2(-4.5f, -3f) * s, WHITE_LINE, 1.4f * s, true);
            if (glint >= 0f && glint < 0.6f)
            {
                float k = Mathf.Sin(glint / 0.6f * Mathf.PI);
                Vector2 g = o + new Vector2(5f, -9f) * s;
                var a = new Color(1f, 1f, 0.92f, 0.95f * k);
                ci.DrawLine(g + new Vector2(-6f, 0f) * s * k, g + new Vector2(6f, 0f) * s * k, a, 1.6f, true);
                ci.DrawLine(g + new Vector2(0f, -6f) * s * k, g + new Vector2(0f, 6f) * s * k, a, 1.6f, true);
                ci.DrawCircle(g, 1.6f * s * k, a);
            }
        }

        /// <summary>
        /// PrizeBanner.draw_paid_icon: the PAID CUSTOM mark: the gold trophy with our coin leaning on its foot at the right, `h` high,
        /// centred on `c`; glint as DrawTrophy's (the coin catches it a moment later).
        /// </summary>
        public static void DrawPaidIcon(ICanvas2D ci, Vector2 c, float h, float glint = -1f)
        {
            float s = h / 32f;
            DrawTrophy(ci, c + new Vector2(-4f, -1f) * s, h * 0.9f, glint);
            Vector2 cc = c + new Vector2(8.5f, 8f) * s;
            DrawCoin(ci, cc, 7.2f * s);
            float g = glint - 0.25f;
            if (g >= 0f && g < 0.5f)
            {
                float k = Mathf.Sin(g / 0.5f * Mathf.PI);
                ci.DrawCircle(cc + new Vector2(-2.6f, -2.6f) * s, 1.8f * s * k, new Color(1f, 1f, 0.9f, 0.9f * k));
            }
        }

        /// <summary>
        /// PrizeBanner.draw_burst: the results screen's burst (a win): coins, or (gems) diamonds - a paid match's prize - flying out of
        /// `c` and falling, over `t` seconds (0 .. BURST_S); nothing after.
        /// </summary>
        public static void DrawBurst(ICanvas2D ci, Vector2 c, float t, bool gems = false)
        {
            if (t < 0f || t > (float)PrizeBannerRules.BURST_S)
                return;
            float k = t / (float)PrizeBannerRules.BURST_S;
            int n = PrizeBannerRules.BURST_N;
            for (int i = 0; i < n; i++)
            {
                float ang = -Mathf.PI * 0.5f + ((float)i / (n - 1) - 0.5f) * Mathf.PI * 1.3f;
                float speed = 150f + 60f * (float)PrizeBannerRules.Fmod(i * 0.618, 1.0);
                Vector2 p = c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * speed * t + new Vector2(0f, 260f * t * t);
                float r = 7f * (1f - 0.4f * k);
                float a = 1f - k * k;
                float spin = Mathf.Abs(Mathf.Cos(t * 9f + i)) * 0.8f + 0.2f;
                if (gems)
                {
                    DrawMiniGem(ci, p, r * 1.05f, spin, a);
                    continue;
                }
                ci.DrawSetTransform(p, 0f, new Vector2(spin, 1f));
                ci.DrawCircle(Vector2.zero, r, UiColor.WithAlpha(UiKit.ACCENT_EDGE, a));
                ci.DrawCircle(new Vector2(-0.8f, -0.8f), r * 0.72f, UiColor.WithAlpha(UiKit.ACCENT, a));
            }
            ci.DrawSetTransform(Vector2.zero, 0f, Vector2.one);
        }

        /// <summary>Geometry2D.intersect_polygons for two convex polygons (Sutherland-Hodgman): `subject` cut to `clip` (clockwise or not); empty when they do not meet.</summary>
        public static List<Vector2> ClipConvex(IReadOnlyList<Vector2> subject, IReadOnlyList<Vector2> clip)
        {
            var o = new List<Vector2>();
            ClipConvex(subject, clip, o, new List<Vector2>());
            return o;
        }

        /// <summary>The same without allocating: the result is `output` (cleared), `scratch` is the working list (both the caller's).</summary>
        public static void ClipConvex(IReadOnlyList<Vector2> subject, IReadOnlyList<Vector2> clip, List<Vector2> output, List<Vector2> scratch)
        {
            List<Vector2> a1 = output, b1 = scratch;
            a1.Clear();
            for (int i = 0; i < subject.Count; i++)
                a1.Add(subject[i]);
            float area = 0f;
            for (int i = 0; i < clip.Count; i++)
            {
                Vector2 a = clip[i], b = clip[(i + 1) % clip.Count];
                area += a.x * b.y - b.x * a.y;
            }
            float sign = area >= 0f ? 1f : -1f;
            for (int i = 0; i < clip.Count && a1.Count > 0; i++)
            {
                Vector2 a = clip[i], b = clip[(i + 1) % clip.Count];
                List<Vector2> input = a1;
                List<Vector2> o = b1;
                o.Clear();
                for (int j = 0; j < input.Count; j++)
                {
                    Vector2 p = input[j], q = input[(j + 1) % input.Count];
                    float sp = sign * Cross(b - a, p - a), sq = sign * Cross(b - a, q - a);
                    if (sp >= 0f)
                    {
                        o.Add(p);
                        if (sq < 0f)
                            o.Add(p + (q - p) * (sp / (sp - sq)));
                    }
                    else if (sq >= 0f)
                        o.Add(p + (q - p) * (sp / (sp - sq)));
                }
                a1 = o;
                b1 = input;
            }
            if (!ReferenceEquals(a1, output))
            {
                output.Clear();
                for (int i = 0; i < a1.Count; i++)
                    output.Add(a1[i]);
            }
        }

        static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
    }
}
