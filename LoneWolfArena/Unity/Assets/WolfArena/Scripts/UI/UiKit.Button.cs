using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>scripts/ui.gd (pin 19eeff1) button, hero_button and chamfer_points; the big button's plate and the wave line
    /// that is the house sign (the game's own: Tools/ported_from/look.txt).</summary>
    public static partial class UiKit
    {
        /// <summary>The font colours button() gives the text in every draw mode but disabled.</summary>
        static readonly string[] FONT_COLOR_STATES = { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" };

        /// <summary>
        /// ui.gd button: Buttons. style: "primary" (teal, heavy ink text), "light" (cream enamel, ink text),
        /// "dark" (a dark card, cream text), "ghost" (outline only), "danger" (deep vermilion); any other style is
        /// "dark". A straight plate (its upper left corner cut by 16 % of the height, 6 .. 11 px) that lightens
        /// when hovered and darkens when pressed; disabled, every style is the same quiet plate (OFF) with quiet words that
        /// can still be read; a tap plays "ui_click".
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
            var borderCol = UiColor.WithAlpha(Palette.Line, 0.16f);
            switch (style)
            {
                case "primary":
                    bas = Palette.AccentFill;
                    fg = Palette.White;
                    break;
                case "light":
                    bas = LIGHT;
                    fg = Palette.White;
                    break;
                case "danger":
                    bas = DANGER_FILL;
                    break;
                case "ghost":
                    bas = UiColor.WithAlpha(Palette.Line, 0.04f);
                    border = 1;
                    borderCol = UiColor.WithAlpha(Palette.Line, 0.2f);
                    break;
                default:
                    bas = UiColor.WithAlpha(CARD, 0.92f);
                    border = 1;
                    borderCol = UiColor.WithAlpha(Palette.Line, 0.16f);
                    break;
            }
            foreach (var st in FONT_COLOR_STATES) b.AddThemeColorOverride(st, fg);
            b.AddThemeColorOverride("font_disabled_color", TEXT_DIM);
            b.AddThemeColorOverride("icon_disabled_color", TEXT_DIM);
            int cut = Mathf.Clamp((int)(ms.y * 0.16), 6, 11);
            var normal = Chamfer(bas, cut, border, borderCol, 12f);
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
            pressed.BgColor = UiColor.Darkened(bas, style == "primary" ? TEAL_PRESSED : 0.16f);
            b.AddThemeStyleboxOverride("pressed", pressed);
            b.AddThemeStyleboxOverride("hover_pressed", pressed);
            b.AddThemeStyleboxOverride("disabled", Chamfer(OFF, cut, 1, UiColor.WithAlpha(TEXT, OFF_EDGE), 12f));
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.Pressed += () => Play("ui_click", -4.0);
            return b;
        }

        /// <summary>How strong the thin cream edge of a button is that cannot be pressed.</summary>
        public const float OFF_EDGE = 0.18f;

        /// <summary>How much darker a teal plate gets while it is held: not more, ink would no longer read on it.</summary>
        public const float TEAL_PRESSED = 0.08f;

        static readonly PolyCanvas heroCanvas = new PolyCanvas();

        /// <summary>
        /// ui.gd hero_button: the big call-to-action button (PLAY, PLAY AGAIN, EQUIP): one straight teal plate with the
        /// house cut and water at its foot (DrawHero). The caption is a child Label named "Caption". A tap plays
        /// "ui_select". The water moves when the button is drawn again (the screens repaint it every frame, as Godot's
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
            var cap = Label(text, size, HeroWord(style, false), "heavy");
            cap.name = "Caption";
            cap.style.unityTextAlign = TextAnchor.MiddleCenter;   // horizontal and vertical alignment centre
            FullRect(cap);
            cap.style.bottom = (float)(ms.y * HERO_WATER * 0.5);  // in the middle of the plate above its water
            b.Add(cap);
            b.Draw += mgc =>
            {
                DrawHero(b, heroCanvas, b.Size);
                heroCanvas.Paint(mgc);
            };
            b.Pressed += () => Play("ui_select", -2.0);
            return b;
        }

        /// <summary>The big button's caption in the colour that reads on its plate: ink on teal and on cream, cream on a dark plate
        /// and on the darker teal of a disabled one, a quiet teal on the plate that waits (UiButton.Disabled calls it; no big button,
        /// nothing happens).</summary>
        internal static void HeroCaptionColor(UiButton b)
        {
            if (b.HeroStyle != null && Child(b, "Caption") is Label cap)
                cap.style.color = HeroWord(b.HeroStyle, b.Disabled);
        }

        /// <summary>HeroCaptionColor's rule.</summary>
        internal static Color HeroWord(string style, bool disabled) =>
            style == "waiting" ? Palette.WaitText : style == "dark" || (disabled && style != "light") ? TEXT : Palette.OnAccent;

        /// <summary>The big button's style that only PLAY has (PlayPlate): a brighter teal than every other button's.</summary>
        public const string HERO_PLAY = "play";

        /// <summary>How much of the big button's height its water takes, and how long the water needs for one wave to pass (s).</summary>
        public const double HERO_WATER = 0.2, HERO_WAVE_S = 6.0;

        /// <summary>A wave line has this many points a wave, and never more than so many waves.</summary>
        const int WAVE_STEPS = 8, WAVES_MAX = 24;

        // DrawHero's scratch: the lobby draws them every frame and allocates nothing.
        static readonly Vector2[] heroPts = new Vector2[5];
        static readonly Color[] heroCols = new Color[5];
        static readonly Vector2[] heroOutline = new Vector2[6];
        static readonly List<Vector2> wave = new List<Vector2>(WAVE_STEPS * WAVES_MAX + 1), heroWater = new List<Vector2>(WAVE_STEPS * WAVES_MAX + 3);

        /// <summary>
        /// The big button's plate for a button of `size`, into `ci`: the plate in one colour (the teal one is lit from above:
        /// ACCENT_TOP at its upper edge, ACCENT where the water stands; PLAY's, HERO_PLAY, in its own brighter teal), the water at its foot (the
        /// plate's darker tone under a wave that wanders slowly to the right), the thin light line of the wave, the outline.
        /// Pressed it is darker, disabled darker still and its water stands. "waiting" (PLAY while a match is looked for) is the same plate
        /// asleep: deep teal, its water standing.
        /// </summary>
        public static void DrawHero(UiButton b, PolyCanvas ci, Vector2 size)
        {
            string style = b.HeroStyle ?? "primary";
            if (style == "worn")
            {
                DrawWorn(ci, size);
                return;
            }
            // (a PLAY that cannot be pressed is as quiet as any other: the cream word on it reads; one that waits has its own quiet colours)
            bool waits = style == "waiting", play = style == HERO_PLAY && !b.Disabled, lit = style == HERO_PLAY || style == "primary" || waits;
            Color plate = style == "light" ? LIGHT : style == "dark" ? UiColor.WithAlpha(CARD, 0.88f) : waits ? Palette.Wait : play ? Palette.Play : ACCENT;
            Color water = style == "light" ? UiColor.Darkened(LIGHT, 0.16f) : style == "dark" ? UiColor.WithAlpha(INK, 0.95f)
                : waits ? UiColor.Darkened(Palette.Wait, 0.25f) : play ? Palette.PlayFoot : ACCENT_EDGE;
            Color line = style == "light" ? UiColor.WithAlpha(Palette.Glass, 0.46f) : waits ? UiColor.WithAlpha(ACCENT_LINE, 0.25f) : play ? Palette.PlayLine : ACCENT_LINE;
            Color top = waits ? Palette.WaitTop : play ? Palette.PlayTop : lit ? ACCENT_TOP : plate;
            if (waits)
            {
                // (its colours say already that nothing can be pressed)
            }
            else if (b.Disabled)
            {
                plate = UiColor.Darkened(plate, 0.35f);
                top = UiColor.Darkened(top, 0.35f);
                water = UiColor.Darkened(water, 0.35f);
                line = UiColor.WithAlpha(line, line.a * 0.35f);
            }
            else if (b.ButtonPressed || b.LooksHeld)
            {
                plate = UiColor.Darkened(plate, lit ? TEAL_PRESSED : 0.12f);
                top = UiColor.Darkened(top, TEAL_PRESSED);
                water = UiColor.Darkened(water, 0.12f);
            }
            var r = new Rect(Vector2.zero, size);
            HeroPoints(r, HeroCut(size.y), heroPts);
            if (lit)
            {
                // (one slope over the whole plate that has the plate's colour at the water's height: the same in every triangle of it)
                float level = size.y * (float)(1.0 - HERO_WATER);
                for (int i = 0; i < 5; i++) heroCols[i] = Color.LerpUnclamped(top, plate, heroPts[i].y / level);
                ci.DrawPolygon(heroPts, heroCols);
            }
            else
            {
                ci.DrawColoredPolygon(heroPts, plate);
            }
            double t = b.Disabled || waits ? 0.0 : (UiTime.TicksMs / 1000.0 - b.T0) / HERO_WAVE_S;
            WavePoints(wave, 0.0, size.x, size.y * (1.0 - HERO_WATER), size.y * 0.035, size.y * 1.6, t);
            heroWater.Clear();
            heroWater.AddRange(wave);
            heroWater.Add(r.max);
            heroWater.Add(new Vector2(0f, r.yMax));
            ci.DrawColoredPolygon(heroWater, water);
            ci.DrawPolyline(wave, line, 2f, true);
            for (int i = 0; i < 5; i++) heroOutline[i] = heroPts[i];
            heroOutline[5] = heroPts[0];
            ci.DrawPolyline(heroOutline, style != "dark" ? UiColor.WithAlpha(Palette.Glass, 0.46f) : UiColor.WithAlpha(Palette.Line, 0.16f), 1.5f, true);
        }

        // "worn": a plate that only says how things are (WARDROBE's EQUIPPED): the dark card alone, no water moves on it
        static void DrawWorn(PolyCanvas ci, Vector2 size)
        {
            HeroPoints(new Rect(Vector2.zero, size), HeroCut(size.y), heroPts);
            ci.DrawColoredPolygon(heroPts, UiColor.WithAlpha(CARD, 0.88f));
            for (int i = 0; i < 5; i++) heroOutline[i] = heroPts[i];
            heroOutline[5] = heroPts[0];
            ci.DrawPolyline(heroOutline, UiColor.WithAlpha(Palette.Line, 0.18f), 1.5f, true);
        }

        /// <summary>The big button's cut for its height.</summary>
        public static float HeroCut(float height) => Mathf.Min(height * 0.2f, 18f);

        /// <summary>The big button's outline: a straight plate, its upper left corner cut (5 points, clockwise from the cut's
        /// lower end).</summary>
        public static Vector2[] HeroPoints(Rect r, float cut)
        {
            var p = new Vector2[5];
            HeroPoints(r, cut, p);
            return p;
        }

        /// <summary>HeroPoints into `into` (5 points): nothing allocated (a drawing made every frame).</summary>
        internal static void HeroPoints(Rect r, float cut, Vector2[] into)
        {
            into[0] = new Vector2(r.x, r.y + cut);
            into[1] = new Vector2(r.x + cut, r.y);
            into[2] = new Vector2(r.xMax, r.y);
            into[3] = r.max;
            into[4] = new Vector2(r.x, r.yMax);
        }

        /// <summary>
        /// The house sign, a water line from (x0, y) to (x1, y), into `into` (emptied first): points at equal steps on a wave
        /// `amplitude` px high and about `length` px long (whole waves: both ends stand on y while it stands), moved to the
        /// right by `turns` of its length.
        /// </summary>
        public static void WavePoints(List<Vector2> into, double x0, double x1, double y, double amplitude, double length, double turns = 0.0)
        {
            double waves = System.Math.Min(WAVES_MAX, System.Math.Max(1.0, System.Math.Round((x1 - x0) / System.Math.Max(length, 1.0))));
            int n = (int)waves * WAVE_STEPS;
            into.Clear();
            for (int i = 0; i <= n; i++)
            {
                double along = (double)i / n;
                into.Add(new Vector2((float)(x0 + (x1 - x0) * along), (float)(y - amplitude * System.Math.Sin((along * waves - turns) * System.Math.PI * 2.0))));
            }
        }

        /// <summary>ui.gd chamfer_points: the corner points of a plate cut as Cut gives it for `corners` (clockwise from the
        /// top-left).</summary>
        public static Vector2[] ChamferPoints(Rect r, float cut, string[] corners = null)
        {
            corners = Cut(corners);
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
