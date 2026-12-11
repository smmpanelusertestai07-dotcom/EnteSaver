using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>scripts/ui.gd (pin 19eeff1) button, hero_button, _draw_hero, hero_points and chamfer_points.</summary>
    public static partial class UiKit
    {
        /// <summary>The font colours button() gives the text in every draw mode but disabled.</summary>
        static readonly string[] FONT_COLOR_STATES = { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" };

        /// <summary>
        /// ui.gd button: Buttons. style: "primary" (yellow, black heavy text), "light" (light grey, dark text),
        /// "dark" (near-black translucent, white text), "ghost" (outline only), "danger" (red); any other style is
        /// "dark". A chamfered box (its bottom-right corner cut by 16 % of the height, 6 .. 11 px) that lightens
        /// when hovered, darkens when pressed and fades when disabled; a tap plays "ui_click".
        /// </summary>
        public static UiButton Button(string text, int size = 22, string style = "dark", Vector2? minSize = null)
        {
            var ms = minSize ?? new Vector2(0f, 54f);
            var b = new UiButton();
            b.text = text;
            b.CustomMinimumSize = ms;
            b.focusable = false;   // focus_mode = FOCUS_NONE
            bool heavy = style == "primary" || style == "light";
            b.AddThemeFontOverride(heavy ? "heavy" : "bold");
            b.AddThemeFontSizeOverride(size + (heavy ? 4 : 0));
            Color bas;
            Color fg = TEXT;
            int border = 0;
            var borderCol = new Color(1f, 1f, 1f, 0.14f);
            switch (style)
            {
                case "primary":
                    bas = ACCENT;
                    fg = INK;
                    break;
                case "light":
                    bas = LIGHT;
                    fg = INK;
                    break;
                case "danger":
                    bas = new Color(0.80f, 0.22f, 0.17f);
                    break;
                case "ghost":
                    bas = new Color(1f, 1f, 1f, 0.05f);
                    border = 1;
                    borderCol = new Color(1f, 1f, 1f, 0.3f);
                    break;
                default:
                    bas = new Color(0.067f, 0.059f, 0.071f, 0.88f);
                    border = 1;
                    borderCol = new Color(1f, 1f, 1f, 0.2f);
                    break;
            }
            foreach (var st in FONT_COLOR_STATES) b.AddThemeColorOverride(st, fg);
            b.AddThemeColorOverride("font_disabled_color", UiColor.WithAlpha(fg, 0.45f));
            int cut = Mathf.Clamp((int)(ms.y * 0.16), 6, 11);
            var normal = Chamfer(bas, cut, border, borderCol, 12f, new[] { "br" });
            if (heavy)
            {
                normal.BorderWidthBottom = 3;
                normal.BorderColor = style == "primary" ? ACCENT_EDGE : UiColor.Darkened(bas, 0.3f);
            }
            b.AddThemeStyleboxOverride("normal", normal);
            var hover = (StyleBoxFlat)normal.Duplicate();
            hover.BgColor = UiColor.Lightened(bas, 0.08f);
            b.AddThemeStyleboxOverride("hover", hover);
            var pressed = (StyleBoxFlat)normal.Duplicate();
            pressed.BgColor = UiColor.Darkened(bas, 0.16f);
            b.AddThemeStyleboxOverride("pressed", pressed);
            b.AddThemeStyleboxOverride("hover_pressed", pressed);
            var disabled = (StyleBoxFlat)normal.Duplicate();
            disabled.BgColor = UiColor.WithAlpha(UiColor.Darkened(bas, 0.35f), (float)(bas.a * 0.6));
            b.AddThemeStyleboxOverride("disabled", disabled);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.Pressed += () => Play("ui_click", -4.0);
            return b;
        }

        static readonly PolyCanvas heroCanvas = new PolyCanvas();

        /// <summary>
        /// ui.gd hero_button: the big call-to-action button (START, PLAY AGAIN, EQUIP): chamfered yellow slab with a
        /// vertical gradient, a glossy diagonal highlight, dark chevrons on the right and a light sweep that
        /// crosses it every few seconds. The caption is a child Label named "Caption". A tap plays "ui_select".
        /// The sweep moves when the button is drawn again (the screens repaint it every frame, as Godot's
        /// queue_redraw: MarkDirtyRepaint).
        /// </summary>
        public static UiButton HeroButton(string text, int size = 44, Vector2? minSize = null, string style = "primary")
        {
            var ms = minSize ?? new Vector2(300f, 80f);
            var b = new UiButton();
            b.CustomMinimumSize = ms;
            b.focusable = false;   // focus_mode = FOCUS_NONE
            foreach (var st in UiButton.STYLE_NAMES) b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            b.HeroStyle = style;
            b.T0 = UiTime.TicksMs / 1000.0;
            var cap = Label(text, size, style != "dark" ? INK : TEXT, "heavy");
            cap.name = "Caption";
            cap.style.unityTextAlign = TextAnchor.MiddleCenter;   // horizontal and vertical alignment centre
            FullRect(cap);
            cap.style.right = (float)(ms.y * 0.25);              // offset_right = -min_size.y * 0.25
            b.Add(cap);
            b.Draw += mgc =>
            {
                DrawHero(b, heroCanvas, b.Size);
                heroCanvas.Paint(mgc);
            };
            b.Pressed += () => Play("ui_select", -2.0);
            return b;
        }

        // _draw_hero's scratch: it runs every frame on the lobby and allocates nothing.
        static readonly Vector2[] heroPts = new Vector2[5];
        static readonly Color[] heroCols = new Color[5];
        static readonly Vector2[] heroQuad = new Vector2[4];
        static readonly Vector2[] heroChev = new Vector2[6];
        static readonly Vector2[] heroOutline = new Vector2[6];
        static readonly List<Vector2> heroClipped = new List<Vector2>(8), heroClipScratch = new List<Vector2>(8);

        /// <summary>ui.gd _draw_hero: the hero button's slab for a button of `size`, into `ci` (Godot's draw calls
        /// in Godot's order).</summary>
        public static void DrawHero(UiButton b, PolyCanvas ci, Vector2 size)
        {
            var r = new Rect(Vector2.zero, size);
            string style = b.HeroStyle ?? "primary";
            float cut = Mathf.Min(r.height * 0.24f, 22f);
            var top = new Color(1f, 0.88f, 0.30f);
            var bottom = new Color(1f, 0.72f, 0f);
            if (style == "light")
            {
                top = new Color(0.93f, 0.93f, 0.92f);
                bottom = UiColor.Darkened(LIGHT, 0.06f);
            }
            else if (style == "dark")
            {
                top = new Color(0.2f, 0.19f, 0.18f, 0.95f);
                bottom = new Color(0.1f, 0.095f, 0.09f, 0.95f);
            }
            if (b.Disabled)
            {
                top = UiColor.Darkened(top, 0.35f);
                bottom = UiColor.Darkened(bottom, 0.35f);
            }
            else if (b.ButtonPressed || b.IsPressed())
            {
                top = UiColor.Darkened(top, 0.12f);
                bottom = UiColor.Darkened(bottom, 0.12f);
            }
            HeroPoints(r, cut, heroPts);
            for (int i = 0; i < heroPts.Length; i++)
                heroCols[i] = UiColor.Lerp(top, bottom, heroPts[i].y / Mathf.Max(r.height, 1f));
            ci.DrawPolygon(heroPts, heroCols);
            // darker lower lip
            heroQuad[0] = new Vector2(0f, r.yMax);
            heroQuad[1] = new Vector2((float)(r.height * 0.016), r.yMax - 4f);
            heroQuad[2] = new Vector2(r.width - cut + 4f, r.yMax - 4f);
            heroQuad[3] = new Vector2(r.width - cut, r.yMax);
            ci.DrawColoredPolygon(heroQuad, style != "primary" ? new Color(0f, 0f, 0f, 0.14f) : UiColor.WithAlpha(ACCENT_EDGE, 0.55f));
            // glossy diagonal highlight across the upper-left
            double k = r.height * 0.2;
            heroQuad[0] = new Vector2((float)k, 0f);
            heroQuad[1] = new Vector2((float)(r.width * 0.52), 0f);
            heroQuad[2] = new Vector2((float)(r.width * 0.40), (float)(r.height * 0.48));
            heroQuad[3] = new Vector2((float)(k * 0.52), (float)(r.height * 0.48));
            ci.DrawColoredPolygon(heroQuad, new Color(1f, 1f, 1f, style != "dark" ? 0.16f : 0.05f));
            // chevrons on the right
            var ink = style != "dark" ? new Color(0f, 0f, 0f, 0.16f) : new Color(1f, 1f, 1f, 0.12f);
            double h = r.height;
            for (int i = 0; i < 3; i++)
            {
                double x0 = r.width - h * 0.95 + i * h * 0.2;
                heroChev[0] = new Vector2((float)x0, (float)(h * 0.24));
                heroChev[1] = new Vector2((float)(x0 + h * 0.1), (float)(h * 0.24));
                heroChev[2] = new Vector2((float)(x0 + h * 0.3), (float)(h * 0.5));
                heroChev[3] = new Vector2((float)(x0 + h * 0.1), (float)(h * 0.76));
                heroChev[4] = new Vector2((float)x0, (float)(h * 0.76));
                heroChev[5] = new Vector2((float)(x0 + h * 0.2), (float)(h * 0.5));
                ci.DrawColoredPolygon(heroChev, ink);
            }
            // a light sweep every 3.2 s (only while enabled)
            if (!b.Disabled && style != "dark")
            {
                double t = (UiTime.TicksMs / 1000.0 - b.T0) % 3.2 / 1.1;   // fmod
                if (t < 1.0)
                {
                    double x = -h + (r.width + h - -h) * t;                  // lerpf(-h, r.size.x + h, t)
                    heroQuad[0] = new Vector2((float)x, 0f);
                    heroQuad[1] = new Vector2((float)(x + h * 0.35), 0f);
                    heroQuad[2] = new Vector2((float)(x + h * 0.05), (float)h);
                    heroQuad[3] = new Vector2((float)(x - h * 0.3), (float)h);
                    // Geometry2D.intersect_polygons(sweep, pts): both are convex
                    UiMesh.ClipConvex(heroQuad, heroPts, heroClipped, heroClipScratch);
                    if (heroClipped.Count >= 3) ci.DrawColoredPolygon(heroClipped, new Color(1f, 1f, 1f, 0.28f));
                }
            }
            // outline
            for (int i = 0; i < 5; i++) heroOutline[i] = heroPts[i];
            heroOutline[5] = heroPts[0];
            ci.DrawPolyline(heroOutline, style != "dark" ? new Color(0f, 0f, 0f, 0.35f) : new Color(1f, 1f, 1f, 0.25f), 1.5f, true);
        }

        /// <summary>ui.gd hero_points: the big CTA's outline: the left edge slanted (its foot a fifth of the height
        /// in), the bottom-right corner cut.</summary>
        public static Vector2[] HeroPoints(Rect r, float cut)
        {
            var p = new Vector2[5];
            HeroPoints(r, cut, p);
            return p;
        }

        /// <summary>HeroPoints into `into` (5 points): nothing allocated (a drawing made every frame).</summary>
        internal static void HeroPoints(Rect r, float cut, Vector2[] into)
        {
            double k = r.height * 0.2;
            into[0] = new Vector2((float)(r.x + k), r.y);
            into[1] = new Vector2(r.xMax, r.y);
            into[2] = new Vector2(r.xMax, r.yMax - cut);
            into[3] = new Vector2(r.xMax - cut, r.yMax);
            into[4] = new Vector2(r.x, r.yMax);
        }

        /// <summary>ui.gd chamfer_points: corner points of a chamfered rectangle (clockwise from the top-left).</summary>
        public static Vector2[] ChamferPoints(Rect r, float cut, string[] corners = null)
        {
            corners ??= DEFAULT_CORNERS;
            var p = new List<Vector2>(8);
            Vector2 a = r.position, e = r.max;
            if (System.Array.IndexOf(corners, "tl") >= 0)
            {
                p.Add(new Vector2(a.x, a.y + cut));
                p.Add(new Vector2(a.x + cut, a.y));
            }
            else p.Add(a);
            if (System.Array.IndexOf(corners, "tr") >= 0)
            {
                p.Add(new Vector2(e.x - cut, a.y));
                p.Add(new Vector2(e.x, a.y + cut));
            }
            else p.Add(new Vector2(e.x, a.y));
            if (System.Array.IndexOf(corners, "br") >= 0)
            {
                p.Add(new Vector2(e.x, e.y - cut));
                p.Add(new Vector2(e.x - cut, e.y));
            }
            else p.Add(e);
            if (System.Array.IndexOf(corners, "bl") >= 0)
            {
                p.Add(new Vector2(a.x + cut, e.y));
                p.Add(new Vector2(a.x, e.y - cut));
            }
            else p.Add(new Vector2(a.x, e.y));
            return p.ToArray();
        }
    }

    /// <summary>
    /// The CanvasItem draw calls ui.gd's own drawing makes (draw_polygon, draw_colored_polygon, draw_polyline,
    /// draw_line, draw_rect, and login.gd's draw_texture_rect_region), recorded in order (what tests compare with
    /// Godot's), then painted into an element: polygons and filled rects as triangles (UiMesh: not anti-aliased, as
    /// Godot's), lines and polylines with Painter2D, textures as quads (UiMesh.PaintTexture). Cleared by Paint;
    /// reused, so a repaint allocates nothing once its lists have grown. (The hud lane's ICanvas2D takes over the
    /// rest of ui.gd's drawing in STEP 2.)
    /// </summary>
    public sealed class PolyCanvas
    {
        public enum OpKind { Polygon, ColoredPolygon, Polyline, Line, Rect, Texture }

        public struct Op
        {
            public OpKind Kind;
            public int Start, Count;     // its points in Points (and PointColors for a Polygon)
            public Color Color;          // ColoredPolygon, Polyline
            public float Width;          // Polyline
            public bool Antialiased;     // Polyline
            public Texture Texture;      // Texture: drawn over Rect (its part Part: 0..1, v up), tinted Color
            public Rect Rect, Part;
        }

        public readonly List<Op> Ops = new List<Op>();
        public readonly List<Vector2> Points = new List<Vector2>();
        public readonly List<Color> PointColors = new List<Color>();
        readonly UiMesh mesh = new UiMesh();
        readonly List<Vector2> scratch = new List<Vector2>();
        readonly List<Color> scratchColors = new List<Color>();

        public void Clear()
        {
            Ops.Clear();
            Points.Clear();
            PointColors.Clear();
        }

        public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors)
        {
            int start = Points.Count;
            for (int i = 0; i < points.Count; i++)
            {
                Points.Add(points[i]);
                PointColors.Add(colors.Count == 1 ? colors[0] : colors[i]);
            }
            Ops.Add(new Op { Kind = OpKind.Polygon, Start = start, Count = points.Count });
        }

        public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color)
        {
            Ops.Add(new Op { Kind = OpKind.ColoredPolygon, Start = Add(points), Count = points.Count, Color = color });
        }

        public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
        {
            Ops.Add(new Op { Kind = OpKind.Polyline, Start = Add(points), Count = points.Count, Color = color, Width = width, Antialiased = antialiased });
        }

        /// <summary>CanvasItem.draw_line: a segment `width` px wide (-1: a thin line), butt ends.</summary>
        public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false)
        {
            int start = Points.Count;
            Points.Add(from);
            Points.Add(to);
            PointColors.Add(Color.clear);
            PointColors.Add(Color.clear);
            Ops.Add(new Op { Kind = OpKind.Line, Start = start, Count = 2, Color = color, Width = width, Antialiased = antialiased });
        }

        /// <summary>CanvasItem.draw_rect: filled, a rect; else its outline as Godot 4 draws it, a polyline round the
        /// corners (`width` centred on the edges), or a grown rect when the width is not smaller than a side.</summary>
        public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f)
        {
            // Rect2.abs()
            var r = Rect.MinMaxRect(Mathf.Min(rect.xMin, rect.xMax), Mathf.Min(rect.yMin, rect.yMax), Mathf.Max(rect.xMin, rect.xMax), Mathf.Max(rect.yMin, rect.yMax));
            if (!filled && (width >= r.width || width >= r.height))
            {
                float g = 0.5f * width;
                r = Rect.MinMaxRect(r.xMin - g, r.yMin - g, r.xMax + g, r.yMax + g);
                filled = true;
            }
            int start = Points.Count;
            Points.Add(r.position);
            Points.Add(new Vector2(r.xMax, r.yMin));
            Points.Add(r.max);
            Points.Add(new Vector2(r.xMin, r.yMax));
            for (int i = 0; i < 4; i++) PointColors.Add(Color.clear);
            if (filled)
            {
                Ops.Add(new Op { Kind = OpKind.Rect, Start = start, Count = 4, Color = color });
                return;
            }
            Points.Add(r.position);
            PointColors.Add(Color.clear);
            Ops.Add(new Op { Kind = OpKind.Polyline, Start = start, Count = 5, Color = color, Width = width });
        }

        /// <summary>CanvasItem.draw_texture_rect_region: the part `part` of `texture` (0..1 of it, v up, as
        /// UiMesh.PaintTexture takes it) stretched over `rect`, every texel times `modulate`.</summary>
        public void DrawTextureRectRegion(Texture texture, Rect rect, Rect part, Color modulate)
        {
            Ops.Add(new Op { Kind = OpKind.Texture, Start = Points.Count, Count = 0, Color = modulate, Texture = texture, Rect = rect, Part = part });
        }

        int Add(IReadOnlyList<Vector2> points)
        {
            int start = Points.Count;
            for (int i = 0; i < points.Count; i++)
            {
                Points.Add(points[i]);
                PointColors.Add(Color.clear);
            }
            return start;
        }

        /// <summary>Paints the recorded calls into an element's content, in order, then clears.</summary>
        public void Paint(MeshGenerationContext mgc)
        {
            foreach (var op in Ops)
            {
                scratch.Clear();
                for (int i = 0; i < op.Count; i++) scratch.Add(Points[op.Start + i]);
                switch (op.Kind)
                {
                    case OpKind.Polygon:
                        scratchColors.Clear();
                        for (int i = 0; i < op.Count; i++) scratchColors.Add(PointColors[op.Start + i]);
                        mesh.AddPolygon(scratch, scratchColors);
                        break;
                    case OpKind.ColoredPolygon:
                    case OpKind.Rect:
                        mesh.AddColoredPolygon(scratch, op.Color);
                        break;
                    case OpKind.Texture:
                        mesh.Paint(mgc);   // what came before lies under the texture
                        UiMesh.PaintTexture(mgc, op.Texture, op.Rect, op.Color, op.Part);
                        break;
                    default:   // Polyline, Line
                        mesh.Paint(mgc);   // what came before lies under the line
                        if (op.Count < 2) break;
                        var p = mgc.painter2D;
                        p.lineWidth = op.Width > 0f ? op.Width : 1f;   // width -1: Godot's 1 px line
                        p.strokeColor = op.Color;
                        p.lineJoin = LineJoin.Miter;
                        p.lineCap = LineCap.Butt;
                        p.BeginPath();
                        p.MoveTo(scratch[0]);
                        for (int i = 1; i < scratch.Count; i++) p.LineTo(scratch[i]);
                        p.Stroke();
                        break;
                }
            }
            mesh.Paint(mgc);
            Clear();
        }
    }
}
