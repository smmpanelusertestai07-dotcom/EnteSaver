// RecordingCanvas (hud lane): an ICanvas2D that draws nothing and records every call, with Godot's method and
// parameter names (the names Goldens/Hud/make_hud.gd's recorder writes into hud_draw_calls.json), so a test can
// compare a ported _draw() with what the Godot code drew. Point and colour lists are copied (callers reuse theirs).
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace WolfArena.UI
{
    /// One recorded call: Godot's method name (Op) and its arguments by Godot's parameter names, in Godot's order.
    public sealed class CanvasCall
    {
        public readonly string Op;
        public readonly string[] Names;
        public readonly object[] Values;

        public CanvasCall(string op, string[] names, object[] values)
        {
            Op = op;
            Names = names;
            Values = values;
        }

        public bool Has(string name) => IndexOf(name) >= 0;

        /// The argument named `name` (KeyNotFoundException when the call has none).
        public object this[string name]
        {
            get
            {
                int i = IndexOf(name);
                if (i < 0)
                    throw new KeyNotFoundException(Op + " has no argument " + name);
                return Values[i];
            }
        }

        int IndexOf(string name)
        {
            for (int i = 0; i < Names.Length; i++)
                if (string.Equals(Names[i], name, System.StringComparison.Ordinal))
                    return i;
            return -1;
        }

        public override string ToString()
        {
            var sb = new StringBuilder(Op).Append('(');
            for (int i = 0; i < Names.Length; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                sb.Append(Names[i]).Append('=');
                Append(sb, Values[i]);
            }
            return sb.Append(')').ToString();
        }

        static void Append(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case float f: sb.Append(f.ToString("R", CultureInfo.InvariantCulture)); break;
                case int n: sb.Append(n.ToString(CultureInfo.InvariantCulture)); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case string s: sb.Append('"').Append(s).Append('"'); break;
                case Vector2 p: sb.Append('(').Append(p.x.ToString("R", CultureInfo.InvariantCulture)).Append(", ")
                    .Append(p.y.ToString("R", CultureInfo.InvariantCulture)).Append(')'); break;
                case Color c: sb.Append("Color(").Append(c.r.ToString("R", CultureInfo.InvariantCulture)).Append(", ")
                    .Append(c.g.ToString("R", CultureInfo.InvariantCulture)).Append(", ").Append(c.b.ToString("R", CultureInfo.InvariantCulture))
                    .Append(", ").Append(c.a.ToString("R", CultureInfo.InvariantCulture)).Append(')'); break;
                case Rect r: sb.Append("Rect2(").Append(r.x.ToString("R", CultureInfo.InvariantCulture)).Append(", ")
                    .Append(r.y.ToString("R", CultureInfo.InvariantCulture)).Append(", ").Append(r.width.ToString("R", CultureInfo.InvariantCulture))
                    .Append(", ").Append(r.height.ToString("R", CultureInfo.InvariantCulture)).Append(')'); break;
                case Vector2[] ps:
                    sb.Append('[');
                    for (int i = 0; i < ps.Length; i++)
                    {
                        if (i > 0)
                            sb.Append(", ");
                        Append(sb, ps[i]);
                    }
                    sb.Append(']');
                    break;
                case Color[] cs:
                    sb.Append('[');
                    for (int i = 0; i < cs.Length; i++)
                    {
                        if (i > 0)
                            sb.Append(", ");
                        Append(sb, cs[i]);
                    }
                    sb.Append(']');
                    break;
                case Texture t: sb.Append("Texture(").Append(t.name).Append(')'); break;
                default: sb.Append(v); break;
            }
        }
    }

    public sealed class RecordingCanvas : ICanvas2D
    {
        public readonly List<CanvasCall> Calls = new List<CanvasCall>();
        public Vector2 Size { get; set; } = new Vector2(1280f, 720f);
        /// Answers StringWidth, FontAscent and FontDescent (0 without it).
        public ITextMetrics Metrics { get; set; }

        public RecordingCanvas(ITextMetrics metrics = null)
        {
            Metrics = metrics;
        }

        public void Clear() => Calls.Clear();

        void Add(string op, string[] names, params object[] values) => Calls.Add(new CanvasCall(op, names, values));

        static readonly string[] RectArgs = { "rect", "color", "filled", "width", "antialiased" };
        static readonly string[] CircleArgs = { "position", "radius", "color", "filled", "width", "antialiased" };
        static readonly string[] ArcArgs = { "center", "radius", "start_angle", "end_angle", "point_count", "color", "width", "antialiased" };
        static readonly string[] LineArgs = { "from", "to", "color", "width", "antialiased" };
        static readonly string[] PolylineArgs = { "points", "color", "width", "antialiased" };
        static readonly string[] ColoredPolygonArgs = { "points", "color", "uvs", "texture" };
        static readonly string[] PolygonArgs = { "points", "colors", "uvs", "texture" };
        static readonly string[] StringArgs = { "font", "pos", "text", "alignment", "width", "font_size", "modulate" };
        static readonly string[] OutlineArgs = { "font", "pos", "text", "alignment", "width", "font_size", "size", "modulate" };
        static readonly string[] TextureRectArgs = { "texture", "rect", "tile", "modulate", "transpose" };
        static readonly string[] TextureRegionArgs = { "texture", "rect", "src_rect", "modulate", "transpose", "clip_uv" };
        static readonly string[] TransformArgs = { "position", "rotation", "scale" };
        static readonly string[] MatrixArgs = { "xform" };
        static readonly string[] NoArgs = { };
        static readonly Vector2[] NoPoints = { };

        public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false)
            => Add("draw_rect", RectArgs, rect, color, filled, width, antialiased);

        public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false)
            => Add("draw_circle", CircleArgs, center, radius, color, filled, width, antialiased);

        public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false)
            => Add("draw_arc", ArcArgs, center, radius, startAngle, endAngle, pointCount, color, width, antialiased);

        public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false)
            => Add("draw_line", LineArgs, from, to, color, width, antialiased);

        public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
            => Add("draw_polyline", PolylineArgs, Copy(points), color, width, antialiased);

        public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
            => Add("draw_multiline", PolylineArgs, Copy(points), color, width, antialiased);

        /// Godot's draw_colored_polygon(points, color, uvs, texture): ICanvas2D's polygons are never textured.
        public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color)
            => Add("draw_colored_polygon", ColoredPolygonArgs, Copy(points), color, NoPoints, null);

        /// Godot's draw_polygon(points, colors, uvs, texture): ICanvas2D's polygons are never textured.
        public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors)
            => Add("draw_polygon", PolygonArgs, Copy(points), Copy(colors), NoPoints, null);

        /// "font" is the font kind (make_hud.gd's {"font": kind}); "alignment" Godot's HORIZONTAL_ALIGNMENT_* number.
        public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color)
            => Add("draw_string", StringArgs, fontKind, pos, text, (int)align, width, fontSize, color);

        public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color)
            => Add("draw_string_outline", OutlineArgs, fontKind, pos, text, (int)align, width, fontSize, outlineSize, color);

        public float StringWidth(string fontKind, string text, int fontSize)
            => Metrics != null && !string.IsNullOrEmpty(text) ? Metrics.StringWidth(fontKind, text, fontSize) : 0f;

        public float FontAscent(string fontKind, int fontSize) => Metrics != null ? Metrics.Ascent(fontKind, fontSize) : 0f;

        public float FontDescent(string fontKind, int fontSize) => Metrics != null ? Metrics.Descent(fontKind, fontSize) : 0f;

        /// Godot's draw_texture_rect(texture, rect, tile, modulate, transpose): ICanvas2D never tiles or transposes.
        public void DrawTextureRect(Texture texture, Rect rect, Color modulate)
            => Add("draw_texture_rect", TextureRectArgs, texture, rect, false, modulate, false);

        /// Godot's draw_texture_rect_region(texture, rect, src_rect, modulate, transpose, clip_uv): never transposed,
        /// always clipped to the region.
        public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate)
            => Add("draw_texture_rect_region", TextureRegionArgs, texture, rect, srcRect, modulate, false, true);

        public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale)
            => Add("draw_set_transform", TransformArgs, position, rotation, scale);

        public void DrawSetTransform(Vector2 position, float rotation = 0f)
            => Add("draw_set_transform", TransformArgs, position, rotation, Vector2.one);

        public void DrawSetTransformMatrix(Transform2D transform)
            => Add("draw_set_transform_matrix", MatrixArgs, transform);

        /// Not a Godot call (Godot code writes draw_set_transform(Vector2.ZERO): port it as DrawSetTransform).
        public void ResetTransform() => Add("reset_transform", NoArgs);

        static Vector2[] Copy(IReadOnlyList<Vector2> list)
        {
            if (list == null)
                return null;
            var a = new Vector2[list.Count];
            for (int i = 0; i < a.Length; i++)
                a[i] = list[i];
            return a;
        }

        static Color[] Copy(IReadOnlyList<Color> list)
        {
            if (list == null)
                return null;
            var a = new Color[list.Count];
            for (int i = 0; i < a.Length; i++)
                a[i] = list[i];
            return a;
        }
    }
}
