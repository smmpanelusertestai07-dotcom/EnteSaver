// Canvas2D (hud lane): ICanvas2D on UI Toolkit, the backend that shows the geometry layer. A VisualElement that draws
// like a Godot CanvasItem: its owner draws in the Draw event (Godot's "draw" signal, where _draw() runs),
// QueueRedraw() is queue_redraw(), and each repaint hands the drawing to UI Toolkit in Godot's order:
//   - each mesh command of GeometryCanvas (Godot's own points, corners and antialiasing feathers, measured against
//     Godot 4.7.2) as one MeshGenerationContext.Allocate: vertex colours as tints, a texture (icons) sampled by the
//     command's UVs. Painter2D is not used: its tessellation and antialiasing are not Godot's.
//   - each text run as MeshGenerationContext.DrawText with IUiFonts' FontAsset, its baseline where Godot's is, in the
//     colour that comes out as the one asked for (TextTint).
// The design space is the panel's (PanelSettings: reference 1280 x 720, Expand, as Godot's canvas_items stretch with
// aspect expand), so one canvas unit is one panel point: the element fills its parent and its local space IS the
// Godot canvas of a full-screen Control. Per frame nothing is allocated once the buffers have grown (text that
// needs escaping or trimming, rare, builds its string).
// A canvas that is asked for a redraw in every frame, as the match's are, need not be painted in every frame: with
// OnlyWhenChanged its draw calls are added up first (CanvasSum) and it is painted only when they are not the ones on the glass.
using System;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// What Canvas2D hands to UI Toolkit, in drawing order: MeshGenerationContext in the game; a recorder in tests,
    /// which need no panel and no frame.
    public interface ICanvasSink
    {
        /// One mesh command of `geometry` (its triangles number its vertices from the command's first).
        void Mesh(CanvasGeometry geometry, in CanvasCommand command);

        /// One line of text, as MeshGenerationContext.DrawText takes it: `position` is the top of the font's ascent
        /// above the baseline, `fontSize` in device pixels (DrawText draws at that size and scales the glyphs back by
        /// the panel's scaledPixelsPerPoint).
        void Text(string text, Vector2 position, float fontSize, Color color, FontAsset font);
    }

    public sealed class Canvas2D : VisualElement, ICanvas2D
    {
        /// draw_string_outline's outline as copies of the text around it, OUTLINE_STEPS of them OUTLINE_RADIUS x the
        /// outline size away (DrawText has no outline of its own; the screenshot pairs check the look). Godot 4.7.2's
        /// outline reaches a quarter of outline_size beyond the glyphs (FreeType's stroker at outline_size x 16 / 64
        /// px): measured on its pixels, outline 16 / 8 / 4 -> 4 / 2 / 1 px at font sizes 20, 32 and 64.
        public const int OUTLINE_STEPS = 8;
        public const float OUTLINE_RADIUS = 0.25f;
        /// With SmallOutlinesInFour: letters smaller than this (canvas units) have only the outline's four corner copies, each as
        /// strong as two of the eight and a little further out. On the glass it is the same outline, for half of the letters.
        public const float SMALL_LETTERS = 20f;
        public const float SMALL_OUTLINE_REACH = 1.08f;
        /// TextLine's default overrun (Godot: OVERRUN_TRIM_ELLIPSIS) ends a trimmed text in this, or "..." when the
        /// font has no such glyph.
        public const string ELLIPSIS = "\u2026";

        /// Godot's CanvasItem "draw" signal: the owner's _draw(), run at each repaint (after QueueRedraw, or when
        /// the size changes), drawing on this canvas. As in Godot, the draw calls belong inside it.
        public event Action<ICanvas2D> Draw;

        readonly GeometryCanvas canvas = new GeometryCanvas();
        readonly FontMetrics metrics = new FontMetrics();
        readonly CanvasSum sum;
        readonly ContextSink contextSink = new ContextSink();
        static readonly Vector2[] OutlineDirs = MakeOutlineDirs();
        IUiFonts fonts;
        int fontsGiven;                 // how often Fonts was set
        bool loggedFonts;

        ulong painted;                  // the number of the drawing on the glass (CanvasSum)...
        IPanel paintedIn;               // ...the panel it was painted in...
        bool known;                     // ...and whether both are true: painted, whole, with OnlyWhenChanged on
        bool drawing;                   // the Draw handlers run (for the number alone, or for a repaint)
        bool adding;                    // ...for a repaint whose calls are added up as they come

        /// RedrawPhase has this canvas on its list.
        internal bool Asked;

        /// `fonts` null: the registered IUiFonts (the ui lane's, made by AppRoot.RegisterUi), if any.
        public Canvas2D(IUiFonts fonts = null)
        {
            Fonts = fonts ?? (Services.TryGet<IUiFonts>(out var registered) ? registered : null);
            canvas.Metrics = metrics;
            sum = new CanvasSum(metrics);
            // the touches are the TouchRouter's (hud.gd routes them per finger), never the canvas's
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            style.right = 0f;
            style.bottom = 0f;
            generateVisualContent += Generate;
        }

        /// The fonts the text is drawn and measured with (UI.font(kind) of ui.gd). The canvas draws them with
        /// HudDraw's faces (HudFonts): their kinds and hud_draw.gd's "light".
        public IUiFonts Fonts
        {
            get => fonts;
            set
            {
                fonts = value;
                metrics.Fonts = HudFonts.Of(value);
                fontsGiven++;
            }
        }

        /// Godot's Control.size: the element's size in canvas units, from the layout at each repaint (set by hand
        /// outside a panel, as tests do).
        public Vector2 Size { get; set; }

        /// The panel's scaledPixelsPerPoint (device pixels per canvas unit), from the panel at each repaint: thin
        /// lines are one device pixel wide and text is drawn at its device size, as in Godot.
        public float PixelsPerPoint { get; set; } = 1f;

        /// The last drawing, as the geometry layer made it.
        public CanvasGeometry Geometry => canvas.Geometry;

        /// The text sizes the canvas measures and draws with.
        public FontMetrics Metrics => metrics;

        /// Calls the geometry layer refused (Godot draws nothing for them).
        public int Errors => canvas.Errors;

        /// Off, as in Godot: every QueueRedraw() is a repaint. On: QueueRedraw() asks at the end of the frame (RedrawPhase)
        /// whether the drawing changed: the Draw handlers run once on a canvas that only adds their calls up (CanvasSum), and
        /// the element is painted again when that is not the drawing on the glass, or when it was never painted. So a handler
        /// runs up to twice in a frame and must draw the same both times: what it counts or moves on belongs into its owner's
        /// frame. A repaint UI Toolkit starts by itself (its size, its panel, its style) is made as ever.
        public bool OnlyWhenChanged { get; set; }

        /// Round shapes get as many steps as their size on the screen needs (GeometryCanvas.RoundBySize), not Godot's 64.
        public bool RoundBySize
        {
            get => canvas.RoundBySize;
            set => canvas.RoundBySize = value;
        }

        /// The outline of small letters is made of four copies instead of eight (SMALL_LETTERS).
        public bool SmallOutlinesInFour { get; set; }

        /// A canvas of the match, where every point and letter counts: painted only when its drawing changed, round shapes and small
        /// outlines with what their size needs.
        public static Canvas2D ForMatch(IUiFonts fonts, string name, Action<ICanvas2D> draw)
        {
            var c = new Canvas2D(fonts) { name = name, OnlyWhenChanged = true, RoundBySize = true, SmallOutlinesInFour = true };
            c.Draw += draw;
            return c;
        }

        /// How often the canvas was drawn for a repaint (Rebuild).
        public int Paints { get; private set; }

        /// A repaint was asked for (with OnlyWhenChanged: and found to be another drawing) and is not made yet.
        public bool RepaintDue { get; private set; }

        /// queue_redraw(): the element is drawn again before the next frame shows (with OnlyWhenChanged: if its drawing changed).
        public void QueueRedraw()
        {
            if (!OnlyWhenChanged)
                Repaint();
            else if (!drawing)              // (from inside its own drawing it asks for nothing, as in Godot)
                RedrawPhase.Ask(this);
        }

        /// The element is painted again before the next frame shows, changed or not.
        public void Repaint()
        {
            RepaintDue = true;
            MarkDirtyRepaint();
        }

        /// What the canvas would show now, drawn on `other` (OnlyWhenChanged's question asks a CanvasSum; the tests record it).
        public void DrawTo(ICanvas2D other)
        {
            drawing = true;
            try
            {
                Draw?.Invoke(other);
            }
            finally
            {
                drawing = false;
            }
        }

        /// OnlyWhenChanged's question, asked and answered now.
        internal void PaintIfChanged()
        {
            if (panel == null && Application.isPlaying)
                return;                     // taken off the screen since it asked: painted anew when it is put back
            if (!known || !ReferenceEquals(panel, paintedIn) || Changed())
                Repaint();
        }

        bool Changed()
        {
            ReadPanel();
            sum.Begin(Size, metrics.PixelsPerPoint, fontsGiven);
            try
            {
                DrawTo(sum);
            }
            catch (Exception)
            {
                return true;                // the repaint runs into the same fault, where UI Toolkit reports it
            }
            return sum.Value != painted;
        }

        /// The size and the scale a repaint in the panel has (outside one they stay as they were set).
        void ReadPanel()
        {
            if (panel != null)
            {
                var r = contentRect;
                if (!float.IsNaN(r.width) && !float.IsNaN(r.height))
                    Size = r.size;
                if (scaledPixelsPerPoint > 0f)
                    PixelsPerPoint = scaledPixelsPerPoint;
            }
            metrics.PixelsPerPoint = PixelsPerPoint > 0f ? PixelsPerPoint : 1f;
        }

        /// What a repaint does first: a new drawing, from Clear() through the Draw event.
        public void Rebuild()
        {
            float ppp = PixelsPerPoint > 0f ? PixelsPerPoint : 1f;
            metrics.PixelsPerPoint = ppp;
            canvas.Size = Size;
            canvas.HairlineWidth = 1f / ppp;
            canvas.Clear();
            known = false;
            RepaintDue = false;
            Paints++;
            adding = OnlyWhenChanged;
            if (adding)
                sum.Begin(Size, ppp, fontsGiven);
            drawing = true;
            try
            {
                Draw?.Invoke(this);
            }
            finally
            {
                drawing = false;
                adding = false;
            }
            canvas.ResetTransform();
            if (OnlyWhenChanged)
            {
                painted = sum.Value;
                paintedIn = panel;
                known = true;
            }
        }

        /// What a repaint does next: hands the drawing to `sink` in drawing order.
        public void Paint(ICanvasSink sink)
        {
            var g = canvas.Geometry;
            for (int i = 0; i < g.Commands.Count; i++)
            {
                var c = g.Commands[i];
                if (c.Kind == CanvasCommandKind.Mesh)
                {
                    if (c.IndexCount > 0)
                        sink.Mesh(g, c);
                }
                else
                    PaintText(sink, g.Texts[c.Text]);
            }
        }

        void Generate(MeshGenerationContext mgc)
        {
            ReadPanel();
            Rebuild();
            contextSink.Context = mgc;
            contextSink.Whole = true;
            try
            {
                Paint(contextSink);
            }
            finally
            {
                contextSink.Context = null;
                known &= contextSink.Whole;
            }
        }

        // ---------------------------------------------------------------------------------------------- text

        /// A text run as DrawText draws it. Exact under a translation and a uniform scale; under a rotation or a skew
        /// (hud_hits.gd's slanted damage numbers are the one case) the text stays upright: its baseline's start moves
        /// through the transform and its size follows the transform's vertical scale.
        void PaintText(ICanvasSink sink, in TextRun run)
        {
            var font = metrics.Font(run.FontKind);
            if (font == null)
            {
                if (!loggedFonts)
                {
                    loggedFonts = true;
                    Debug.LogError("[LoneWolf] canvas: no font for \"" + run.FontKind + "\": text is not drawn (logged once)");
                }
                return;
            }
            string text = run.Text;
            float x = run.Position.x;
            if (run.Width > 0f && metrics.Width(font, text, run.FontSize) > run.Width)
            {
                // GeometryCanvas placed only a text that fits: a trimmed one is placed here, by its trimmed width
                // (a whole pixel, as Godot's TextLine aligns it)
                text = Trim(font, text, run.FontSize, run.Width, out float trimmed);
                trimmed = FontMetrics.Whole(trimmed);
                if (run.Align == HAlign.Center)
                    x += (float)Math.Floor((run.Width - trimmed) / 2.0);
                else if (run.Align == HAlign.Right)
                    x += run.Width - trimmed;
            }
            if (text.Length == 0)
                return;
            var at = run.Transform.Xform(new Vector2(x, run.Position.y));
            float size = run.FontSize * run.Transform.Y.magnitude;
            float drawSize = metrics.DrawSize(size);
            if (!(drawSize > 0f))
                return;
            var top = new Vector2(at.x, at.y - metrics.Ascent(font, size));
            string shown = Escape(text);
            if (run.OutlineSize <= 0)
            {
                sink.Text(shown, top, drawSize, run.Color, font);
                return;
            }
            float radius = run.OutlineSize * OUTLINE_RADIUS * run.Transform.Y.magnitude;
            Color color = run.Color;
            int first = 0, step = 1;
            if (SmallOutlinesInFour && size < SMALL_LETTERS)
            {
                (first, step) = (1, 2);         // (the corners)
                radius *= SMALL_OUTLINE_REACH;
                color.a = 1f - (1f - color.a) * (1f - color.a);
            }
            for (int i = first; i < OutlineDirs.Length; i += step)
                sink.Text(shown, top + OutlineDirs[i] * radius, drawSize, color, font);
        }

        /// Godot draws a string as it is written; DrawText reads rich-text tags ("<b>") and escapes ("\n" as two
        /// characters) in it. A '<' is wrapped in noparse and a zero-width space follows each backslash, so a
        /// player's name shows as typed.
        public static string Escape(string text)
        {
            if (text.IndexOf('<') < 0 && text.IndexOf('\\') < 0)
                return text;
            var sb = new System.Text.StringBuilder(text.Length + 24);
            foreach (char ch in text)
            {
                if (ch == '<')
                    sb.Append("<noparse><</noparse>");
                else if (ch == '\\')
                    sb.Append('\\').Append('\u200B');
                else
                    sb.Append(ch);
            }
            return sb.ToString();
        }

        /// TextLine's default overrun (OVERRUN_TRIM_ELLIPSIS): the longest start of the text that leaves room for the
        /// ellipsis, then the ellipsis; `trimmed` is the result's width.
        string Trim(FontAsset font, string text, float size, float width, out float trimmed)
        {
            string ellipsis = metrics.HasGlyph(font, ELLIPSIS[0]) ? ELLIPSIS : "...";
            float room = width - metrics.Width(font, ellipsis, size);
            if (room < 0f)
            {
                trimmed = 0f;
                return "";
            }
            int n = 0;
            float used = 0f;
            while (n < text.Length)
            {
                int step = char.IsHighSurrogate(text[n]) && n + 1 < text.Length ? 2 : 1;
                float w = metrics.Width(font, text, n, step, size);
                if (used + w > room)
                    break;
                used += w;
                n += step;
            }
            trimmed = used + (width - room);
            return text.Substring(0, n) + ellipsis;
        }

        static Vector2[] MakeOutlineDirs()
        {
            var dirs = new Vector2[OUTLINE_STEPS];
            for (int i = 0; i < OUTLINE_STEPS; i++)
            {
                double a = i * Math.PI * 2.0 / OUTLINE_STEPS;
                dirs[i] = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
            }
            return dirs;
        }

        // ------------------------------------------------------------------------------------- UI Toolkit

        /// TextTint's channels: for each level the one that TextCore turns into it.
        static readonly byte[] BeforeLinear = MakeBeforeLinear();

        /// The colour MeshGenerationContext.DrawText has to get for a text that shall be seen in `color`. UI Toolkit hands its
        /// own labels to TextCore with colours that stay as they are, but not a DrawText: there TextCore takes red, green and
        /// blue from sRGB to linear light (TextGenerationSettings.shouldConvertToLinearSpace, on unless it is told), and what
        /// draws the panel takes the result for sRGB as every other colour. White and black come through, the yellow
        /// (255, 213, 54) was an orange, (255, 169, 9). So the way there is gone back first: within 1 of 255 a channel; the
        /// alpha is not touched on either way.
        public static Color TextTint(Color color)
        {
            Color32 c = color;
            return new Color32(BeforeLinear[c.r], BeforeLinear[c.g], BeforeLinear[c.b], c.a);
        }

        /// MeshGenerationContext.DrawText in the colour that is asked for: every text that is not a label's goes through here.
        public static void DrawText(MeshGenerationContext context, string text, Vector2 top, float size, Color color, FontAsset font)
            => context.DrawText(text, top, size, TextTint(color), font);

        /// TextGeneratorUtilities.GammaToLinear, a level of 255 (cut to a whole one, not rounded), turned round: the levels
        /// rise with each other, so the one that comes nearest to each is found in one go.
        static byte[] MakeBeforeLinear()
        {
            static int Linear(int level)
            {
                double v = level / 255.0;
                return level == 255 ? 255 : (int)((v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)) * 255.0);
            }
            var before = new byte[256];
            for (int wanted = 1, from = 0; wanted < 256; wanted++)
            {
                while (from < 255 && Math.Abs(Linear(from + 1) - wanted) <= Math.Abs(Linear(from) - wanted))
                    from++;
                before[wanted] = (byte)from;
            }
            return before;
        }

        /// A geometry-layer vertex as UI Toolkit takes it: flat (Vertex.nearZ), the colour as its tint.
        public static Vertex ToVertex(Vector2 position, Color color, Vector2 uv)
        {
            return new Vertex { position = new Vector3(position.x, position.y, Vertex.nearZ), tint = color, uv = uv };
        }

        /// The triangle that starts at index `i` of mesh command `c` as UI Toolkit gets it: clockwise on the screen
        /// (y down), its first corner first. UI Toolkit culls a triangle that turns the other way, while Godot's
        /// canvas draws either winding: a strip (StripTriangles: every polyline, line, arc and outlined rect) turns
        /// counter-clockwise when it runs to the right.
        public static void PaintTriangle(CanvasGeometry g, in CanvasCommand c, int i, out ushort a, out ushort b, out ushort d)
        {
            a = g.Indices[i];
            b = g.Indices[i + 1];
            d = g.Indices[i + 2];
            Vector2 p = g.Positions[c.VertexStart + a], q = g.Positions[c.VertexStart + b], r = g.Positions[c.VertexStart + d];
            if ((q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x) < 0f)
            {
                var t = b;
                b = d;
                d = t;
            }
        }

        sealed class ContextSink : ICanvasSink
        {
            public MeshGenerationContext Context;
            /// Everything handed over so far was taken.
            public bool Whole;

            public void Mesh(CanvasGeometry g, in CanvasCommand c)
            {
                if (!CanvasMesh.Draw(Context, g, c))
                    Whole = false;      // UI Toolkit ran out of memory for it (its own words)
            }

            public void Text(string text, Vector2 position, float fontSize, Color color, FontAsset font)
            {
                DrawText(Context, text, position, fontSize, color, font);
            }
        }

        // --------------------------------------------- ICanvas2D: the geometry layer (and the number of what is painted)

        public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false)
        {
            if (adding)
                sum.DrawRect(rect, color, filled, width, antialiased);
            canvas.DrawRect(rect, color, filled, width, antialiased);
        }

        public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false)
        {
            if (adding)
                sum.DrawCircle(center, radius, color, filled, width, antialiased);
            canvas.DrawCircle(center, radius, color, filled, width, antialiased);
        }

        public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false)
        {
            if (adding)
                sum.DrawArc(center, radius, startAngle, endAngle, pointCount, color, width, antialiased);
            canvas.DrawArc(center, radius, startAngle, endAngle, pointCount, color, width, antialiased);
        }

        public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false)
        {
            if (adding)
                sum.DrawLine(from, to, color, width, antialiased);
            canvas.DrawLine(from, to, color, width, antialiased);
        }

        public void DrawPolyline(System.Collections.Generic.IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
        {
            if (adding)
                sum.DrawPolyline(points, color, width, antialiased);
            canvas.DrawPolyline(points, color, width, antialiased);
        }

        public void DrawMultiline(System.Collections.Generic.IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
        {
            if (adding)
                sum.DrawMultiline(points, color, width, antialiased);
            canvas.DrawMultiline(points, color, width, antialiased);
        }

        public void DrawColoredPolygon(System.Collections.Generic.IReadOnlyList<Vector2> points, Color color)
        {
            if (adding)
                sum.DrawColoredPolygon(points, color);
            canvas.DrawColoredPolygon(points, color);
        }

        public void DrawPolygon(System.Collections.Generic.IReadOnlyList<Vector2> points, System.Collections.Generic.IReadOnlyList<Color> colors)
        {
            if (adding)
                sum.DrawPolygon(points, colors);
            canvas.DrawPolygon(points, colors);
        }

        public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color)
        {
            if (adding)
                sum.DrawString(fontKind, pos, text, align, width, fontSize, color);
            canvas.DrawString(fontKind, pos, text, align, width, fontSize, color);
        }

        public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color)
        {
            if (adding)
                sum.DrawStringOutline(fontKind, pos, text, align, width, fontSize, outlineSize, color);
            canvas.DrawStringOutline(fontKind, pos, text, align, width, fontSize, outlineSize, color);
        }

        public float StringWidth(string fontKind, string text, int fontSize) => canvas.StringWidth(fontKind, text, fontSize);

        public float FontAscent(string fontKind, int fontSize) => canvas.FontAscent(fontKind, fontSize);

        public float FontDescent(string fontKind, int fontSize) => canvas.FontDescent(fontKind, fontSize);

        public void DrawTextureRect(Texture texture, Rect rect, Color modulate)
        {
            if (adding)
                sum.DrawTextureRect(texture, rect, modulate);
            canvas.DrawTextureRect(texture, rect, modulate);
        }

        public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate)
        {
            if (adding)
                sum.DrawTextureRectRegion(texture, rect, srcRect, modulate);
            canvas.DrawTextureRectRegion(texture, rect, srcRect, modulate);
        }

        public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale)
        {
            if (adding)
                sum.DrawSetTransform(position, rotation, scale);
            canvas.DrawSetTransform(position, rotation, scale);
        }

        public void DrawSetTransform(Vector2 position, float rotation = 0f)
        {
            if (adding)
                sum.DrawSetTransform(position, rotation);
            canvas.DrawSetTransform(position, rotation);
        }

        public void DrawSetTransformMatrix(Transform2D transform)
        {
            if (adding)
                sum.DrawSetTransformMatrix(transform);
            canvas.DrawSetTransformMatrix(transform);
        }

        public void ResetTransform()
        {
            if (adding)
                sum.ResetTransform();
            canvas.ResetTransform();
        }
    }
}
