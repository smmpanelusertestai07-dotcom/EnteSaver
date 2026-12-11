using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/lobby_coins.gd's drawings (on main): our coin (draw_coin: the DEPOSIT wallet's COINS), our gem
    /// (draw_gem: the WINNING wallet's DIAMONDS, assets/ui/icons/gem*.png), the coin's shine and the gem's glint, a
    /// pack's pile of coins (draw_pile), the round marks (draw_mark: closed, update, notice), the small controls
    /// that draw them (coin_icon, gem_icon, mark_icon), an amount beside its wallet's icon (coin_line, gem_line),
    /// the status pills (status_pill) and ui.gd's empty_state.
    /// </summary>
    public static class CoinsDraw
    {
        public static readonly Color COIN_DARK = new Color(0.45f, 0.28f, 0f);
        public const float GEM_BIG_FILL = 0.70f * 0.94f;
        public const float GEM_SMALL_FILL = 0.94f * 0.94f;
        public static readonly Color GEM_BLUE = new Color(0.45f, 0.82f, 1f);
        public static readonly Color GEM_EDGE = new Color(0.06f, 0.33f, 0.62f);
        public static readonly Color GEM_PLATE = new Color(0.03f, 0.08f, 0.16f, 0.94f);
        public static readonly Color COIN_PLATE = new Color(0.1f, 0.075f, 0.03f, 0.92f);
        /// <summary>GREEN: what came in (a TRANSACTIONS row's +80, the PAID pills).</summary>
        public static readonly Color GREEN = new Color(0.38f, 0.86f, 0.44f);
        /// <summary>A big icon catches a shine this often (s) ..</summary>
        public const float SHINE_S = 4.5f;
        /// <summary>.. for this long.</summary>
        public const float SHINE_LEN = 0.6f;

        static Texture2D gemTex, gemSmallTex;

        // The drawings' points, filled again at each call (a coin's shine is drawn every frame while it runs: nothing
        // is allocated there). The UI draws on the main thread only.
        static readonly Vector2[] fang = new Vector2[3];
        static readonly List<Vector2> band = new List<Vector2>(4), disc = new List<Vector2>(16);
        static readonly List<Vector2> clipA = new List<Vector2>(24), clipB = new List<Vector2>(24);
        static readonly Vector2[] Round16 = MakeRound16();

        static Vector2[] MakeRound16()
        {
            var pts = new Vector2[16];
            for (int i = 0; i < 16; i++)
            {
                float ang = Mathf.PI * 2f * i / 16f;
                pts[i] = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            }
            return pts;
        }

        /// <summary>draw_coin: a gold disc with a darker rim and an inner ring around a small fang mark, `r` its
        /// radius, centred on `c`.</summary>
        public static void DrawCoin(ICanvas2D ci, Vector2 c, float r)
        {
            HudDraw.Disk(ci, c + new Vector2(0f, r * 0.14f), r, COIN_DARK);      // (its edge, seen under it)
            HudDraw.Disk(ci, c, r, UiKit.ACCENT_EDGE);
            HudDraw.Disk(ci, c, r * 0.84f, UiKit.ACCENT);
            HudDraw.Ring(ci, c, r * 0.6f, UiKit.ACCENT_EDGE, Mathf.Max(1.5f, r * 0.1f));
            float k = r * 0.3f;
            fang[0] = c + new Vector2(-k, -k * 0.75f);
            fang[1] = c + new Vector2(k, -k * 0.75f);
            fang[2] = c + new Vector2(0f, k * 1.15f);
            ci.DrawColoredPolygon(fang, UiKit.ACCENT_EDGE);
        }

        /// <summary>draw_gem: our gem centred on `c` (2.2 r across, 1.9 r high): gem.png from a 20 px radius up,
        /// gem_small.png below.</summary>
        public static void DrawGem(ICanvas2D ci, Vector2 c, float r, float alpha = 1f)
        {
            bool big = r >= 20f;
            float fill = big ? GEM_BIG_FILL : GEM_SMALL_FILL;
            float side = 2.2f * r / fill;
            float dy = side * 0.07f * (big ? 0.70f : 0.94f);      // (the gem sits a little low in its picture)
            Texture2D tex = big ? (gemTex ??= UiKit.IconTexture("gem")) : (gemSmallTex ??= UiKit.IconTexture("gem_small"));
            if (tex != null)
                ci.DrawTextureRect(tex, new Rect(c - new Vector2(side * 0.5f, side * 0.5f + dy), new Vector2(side, side)), new Color(1f, 1f, 1f, alpha));
        }

        /// <summary>gem_glint_at: where the gem of DrawGem(c, r) catches the light (its table's top left corner).</summary>
        public static Vector2 GemGlintAt(Vector2 c, float r) => c + new Vector2(-0.23f, -0.36f) * (2.2f * r / 0.94f);

        /// <summary>draw_shine: a bright slanted band sweeping over our coin (radius r at c), k 0..1: the band clipped
        /// to the coin's face (Geometry2D.intersect_polygons of two convex polygons).</summary>
        public static void DrawShine(ICanvas2D ci, Vector2 c, float r, float k)
        {
            float x = Mathf.Lerp(-r * 1.6f, r * 1.6f, k);
            float a = Mathf.Sin(k * Mathf.PI) * 0.75f;
            band.Clear();
            band.Add(c + new Vector2(x - r * 0.25f, -r));
            band.Add(c + new Vector2(x + r * 0.2f, -r));
            band.Add(c + new Vector2(x - r * 0.2f, r));
            band.Add(c + new Vector2(x - r * 0.65f, r));
            disc.Clear();
            for (int i = 0; i < 16; i++)
                disc.Add(c + Round16[i] * r * 0.86f);
            List<Vector2> poly = ClipConvex(band, disc);
            if (poly.Count >= 3)
                ci.DrawColoredPolygon(poly, new Color(1f, 1f, 0.92f, a));
        }

        /// <summary>`subject` clipped to the convex polygon `clip` (Sutherland-Hodgman), in one of the two buffers
        /// clipA and clipB (good until the next call).</summary>
        static List<Vector2> ClipConvex(List<Vector2> subject, List<Vector2> clip)
        {
            List<Vector2> output = clipA, input = clipB;
            output.Clear();
            for (int i = 0; i < subject.Count; i++)
                output.Add(subject[i]);
            float turn = Cross(clip[1] - clip[0], clip[2] - clip[1]) >= 0f ? 1f : -1f;
            for (int i = 0; i < clip.Count && output.Count > 0; i++)
            {
                Vector2 a = clip[i], b = clip[(i + 1) % clip.Count];
                List<Vector2> was = input;
                input = output;
                output = was;
                output.Clear();
                for (int j = 0; j < input.Count; j++)
                {
                    Vector2 p = input[j], q = input[(j + 1) % input.Count];
                    bool pIn = turn * Cross(b - a, p - a) >= 0f, qIn = turn * Cross(b - a, q - a) >= 0f;
                    if (pIn)
                        output.Add(p);
                    if (pIn != qIn)
                    {
                        float dp = Cross(b - a, p - a), dq = Cross(b - a, q - a);
                        output.Add(p + (q - p) * (dp / (dp - dq)));
                    }
                }
            }
            return output;
        }

        static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        static readonly Vector2[] GlintArm = { new Vector2(0f, -1f), new Vector2(0.16f, 0f), new Vector2(0f, 1f), new Vector2(-0.16f, 0f) };

        /// <summary>draw_glint: a four-point glint on our gem at `p`, arms up to `r` long, k 0..1 (it grows and fades).</summary>
        public static void DrawGlint(ICanvas2D ci, Vector2 p, float r, float k)
        {
            float a = Mathf.Sin(Mathf.Clamp01(k) * Mathf.PI);
            if (a <= 0.02f)
                return;
            var col = new Color(1f, 1f, 1f, 0.95f * a);
            ci.DrawSetTransform(p, 0f, new Vector2(r * a, r * a));
            ci.DrawColoredPolygon(GlintArm, col);
            ci.DrawSetTransform(p, Mathf.PI * 0.5f, new Vector2(r * a, r * a));
            ci.DrawColoredPolygon(GlintArm, col);
            ci.DrawSetTransform(Vector2.zero, 0f, Vector2.one);
            ci.DrawCircle(p, Mathf.Max(1f, r * 0.14f * a), col);
        }

        static readonly int[][] Stacks = { new[] { 2 }, new[] { 3, 4 }, new[] { 3, 5, 4 }, new[] { 4, 6, 7, 5 } };

        /// <summary>draw_pile: a pile of our coins for pack `k` (0 the smallest .. 3), its foot centred on `c`: stacks
        /// that grow with the pack, a few coins lying in front.</summary>
        public static void DrawPile(ICanvas2D ci, Vector2 c, int k, float r = 15f)
        {
            int[] stacks = Stacks[Mathf.Clamp(k, 0, 3)];
            float w = r * 1.7f;
            float x0 = c.x - (stacks.Length - 1) * w * 0.5f;
            for (int i = 0; i < stacks.Length; i++)
            {
                float x = x0 + i * w;
                for (int j = 0; j < stacks[i]; j++)
                {
                    float y = c.y - r * 0.5f - j * r * 0.42f;
                    ci.DrawSetTransform(new Vector2(x, y), 0f, new Vector2(1f, 0.42f));
                    ci.DrawCircle(new Vector2(0f, r * 0.32f / 0.42f), r, COIN_DARK);
                    ci.DrawCircle(Vector2.zero, r, UiKit.ACCENT_EDGE);
                    ci.DrawCircle(Vector2.zero, r * 0.82f, UiKit.ACCENT);
                    ci.DrawArc(Vector2.zero, r * 0.58f, 0f, Mathf.PI * 2f, 20, UiKit.ACCENT_EDGE, 1.2f);
                    ci.DrawSetTransform(Vector2.zero, 0f, Vector2.one);
                }
            }
            if (k >= 1)
                DrawCoin(ci, new Vector2(c.x + stacks.Length * w * 0.5f + r * 0.2f, c.y - r * 0.9f), r * 0.8f);
            if (k >= 2)
                DrawCoin(ci, new Vector2(c.x - stacks.Length * w * 0.5f - r * 0.1f, c.y - r * 0.75f), r * 0.7f);
        }

        /// <summary>draw_mark: a round mark: "closed" (a "!" on yellow), "update" (an arrow down into a tray, on
        /// yellow), "notice" (an "i" on white).</summary>
        public static void DrawMark(ICanvas2D ci, Vector2 c, float r, string kind)
        {
            Color col = kind == "notice" ? UiKit.TEXT : UiKit.ACCENT;
            HudDraw.Disk(ci, c, r, col);
            HudDraw.Ring(ci, c, r * 0.86f, UiColor.WithAlpha(UiKit.INK, 0.25f), Mathf.Max(1f, r * 0.06f));
            float u = r / 10f;
            switch (kind)
            {
                case "update":
                    ci.DrawRect(new Rect(c + new Vector2(-1.4f, -6.5f) * u, new Vector2(2.8f, 7.5f) * u), UiKit.INK);
                    ci.DrawColoredPolygon(new[] { c + new Vector2(-4.4f, 0f) * u, c + new Vector2(4.4f, 0f) * u, c + new Vector2(0f, 4.6f) * u }, UiKit.INK);
                    ci.DrawRect(new Rect(c + new Vector2(-5.5f, 5.4f) * u, new Vector2(11f, 1.8f) * u), UiKit.INK);
                    break;
                case "notice":
                    ci.DrawCircle(c + new Vector2(0f, -4.6f) * u, 1.5f * u, UiKit.INK);
                    ci.DrawRect(new Rect(c + new Vector2(-1.3f, -1.8f) * u, new Vector2(2.6f, 7.6f) * u), UiKit.INK);
                    break;
                default:
                    ci.DrawRect(new Rect(c + new Vector2(-1.4f, -6.2f) * u, new Vector2(2.8f, 8f) * u), UiKit.INK);
                    ci.DrawCircle(c + new Vector2(0f, 4.6f) * u, 1.6f * u, UiKit.INK);
                    break;
            }
        }

        /// <summary>A control `px` square (SHRINK_CENTER, touches pass) that draws with `draw` (its size).</summary>
        public static VisualElement Drawn(float px, Action<ICanvas2D, Vector2> draw, string name = "")
        {
            var holder = new VisualElement { name = name };
            UiLayout.SetCustomMinimumSize(holder, new Vector2(px, px));
            UiLayout.SetSizeFlagsVertical(holder, UiLayout.SIZE_SHRINK_CENTER);
            UiLayout.SetMouseFilter(holder, UiLayout.MOUSE_FILTER_IGNORE);
            var canvas = new Canvas2D();
            canvas.Draw += ci => draw(ci, ci.Size);
            holder.Add(canvas);
            return holder;
        }

        /// <summary>mark_icon: a round mark `px` square.</summary>
        public static VisualElement MarkIcon(string kind, float px) => Drawn(px, (ci, s) => DrawMark(ci, s * 0.5f, px * 0.46f, kind));

        /// <summary>coin_icon: our coin, `px` square.</summary>
        public static VisualElement CoinIcon(float px = 26f) => Drawn(px, (ci, s) => DrawCoin(ci, s * 0.5f - new Vector2(0f, px * 0.05f), px * 0.42f));

        /// <summary>gem_icon: our gem, `px` square.</summary>
        public static VisualElement GemIcon(float px = 26f) => Drawn(px, (ci, s) => DrawGem(ci, s * 0.5f, px * 0.42f));

        /// <summary>coin_line: a row of our coin and `text` (an amount: ENTRY FEE 20 COINS, 100 COINS).</summary>
        public static UiBox CoinLine(string text, int size = 20, Color? col = null, string nodeName = "") =>
            WalletLine(text, size, col ?? UiKit.TEXT, nodeName, false);

        /// <summary>gem_line: a row of our gem and `text` (an amount of diamonds: PRIZE POOL UP TO 80 DIAMONDS).</summary>
        public static UiBox GemLine(string text, int size = 20, Color? col = null, string nodeName = "") =>
            WalletLine(text, size, col ?? UiKit.TEXT, nodeName, true);

        /// <summary>wallet_line: the icon (`size` + 6 px) and the words ("Text", heavy, centred on the icon).</summary>
        public static UiBox WalletLine(string text, int size, Color col, string nodeName, bool gem)
        {
            var h = new UiBox(false);
            h.Separation = 8;
            UiLayout.SetMouseFilter(h, UiLayout.MOUSE_FILTER_IGNORE);
            if (nodeName != "")
                h.name = nodeName;
            h.AddChild(gem ? GemIcon(size + 6f) : CoinIcon(size + 6f));
            Label l = UiKit.Label(text, size, col, "heavy");
            l.name = "Text";
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            h.AddChild(l);
            return h;
        }

        /// <summary>status_pill's colour: a payment's PAID green, PENDING yellow, FAILED / EXPIRED red; a withdrawal's
        /// REQUESTED yellow, PAID green, REJECTED red.</summary>
        public static Color PillColor(string text)
        {
            switch (CoinsTexts.PillTone(text))
            {
                case "green":
                    return GREEN;
                case "accent":
                    return UiKit.ACCENT;
            }
            return UiKit.BAD;
        }

        /// <summary>status_pill (TxStatus, meta "text"): `text` in a rounded pill of its colour, 136 x 36 at least.</summary>
        public static VisualElement StatusPill(string text)
        {
            var c = new VisualElement { name = "TxStatus" };
            UiLayout.SetCustomMinimumSize(c, new Vector2(136f, 36f));
            UiLayout.SetSizeFlagsVertical(c, UiLayout.SIZE_SHRINK_CENTER);
            UiLayout.SetMouseFilter(c, UiLayout.MOUSE_FILTER_IGNORE);
            UiLayout.SetMeta(c, "text", text);
            Color col = PillColor(text);
            var box = UiKit.FullRect(new UiPanelBox { Panel = UiKit.Box(UiColor.WithAlpha(col, 0.18f), 18, 2, col, 0f) });
            box.pickingMode = PickingMode.Ignore;
            c.Add(box);
            var canvas = new Canvas2D();
            Color ink = UiColor.Lightened(col, 0.2f);
            canvas.Draw += ci => HudDraw.Text(ci, text, ci.Size * 0.5f, 16, ink, 1, 0, "heavy");
            c.Add(canvas);
            return c;
        }

        static readonly Color EMPTY_STRIPE = new Color(1f, 1f, 1f, 0.16f);
        static readonly Color EMPTY_BG = new Color(1f, 1f, 1f, 0.05f);
        static readonly Color EMPTY_EDGE = new Color(1f, 1f, 1f, 0.22f);

        /// <summary>ui.gd empty_state (EmptyState): a small hazard-striped plate and `text` (EmptyText) under it, centred:
        /// what a list says when it has nothing to show.</summary>
        public static UiBox EmptyState(string text)
        {
            var v = new UiBox(true) { name = "EmptyState", Alignment = UiBox.AlignmentMode.Center };
            v.Separation = 10;
            var mark = new VisualElement();
            UiLayout.SetCustomMinimumSize(mark, new Vector2(0f, 54f));
            UiLayout.SetMouseFilter(mark, UiLayout.MOUSE_FILTER_IGNORE);
            var pc = new PolyCanvas();
            mark.generateVisualContent += mgc =>
            {
                Vector2 s = mark.layout.size;
                if (!(s.x > 0f) || !(s.y > 0f))
                    return;
                pc.Clear();
                var r = new Rect(s.x * 0.5f - 34f, 4f, 68f, 46f);
                UiKit.DrawHazard(pc, r, 6f, EMPTY_STRIPE, EMPTY_BG);
                pc.DrawRect(r, EMPTY_EDGE, false, 1.5f);
                pc.Paint(mgc);
            };
            v.AddChild(mark);
            Label l = UiKit.Label(text, 20, UiKit.TEXT_DIM, "bold");
            l.name = "EmptyText";
            l.style.unityTextAlign = TextAnchor.UpperCenter;
            l.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(l);
            return v;
        }

        /// <summary>PrizeBanner.glint_on: `canvas` drawn again every frame while its shine runs (`phase` into a
        /// `cycle` of seconds, the shine SHINE_LEN long), and once more after it.</summary>
        public static void ShineOn(Canvas2D canvas, float phase, float cycle = SHINE_S)
        {
            bool was = false;
            canvas.schedule.Execute(() =>
            {
                float t = Mathf.Repeat(UiTime.TicksMs / 1000f + phase, cycle);
                bool now = t < SHINE_LEN;
                if (now || was)
                    canvas.QueueRedraw();
                was = now;
            }).Every(0);
        }
    }
}
