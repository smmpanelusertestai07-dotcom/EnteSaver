// GeometryCanvas (hud lane): an ICanvas2D that turns Godot's CanvasItem draw calls into CanvasGeometry (triangles,
// vertex colours, text runs), drawing what Godot 4.7.2's canvas draws (scene/main/canvas_item.cpp,
// servers/rendering/renderer_canvas_cull.cpp, core/math/triangulate.cpp): the same points, corners, ends and
// antialiasing feathers. Lines, polylines, rects and polygons are built vertex for vertex as RendererCanvasCull
// builds them and split into triangles as its GLES3 renderer splits them; a disc has Godot's rim and feather points
// (its last rim point, Godot's 65th at a full turn, is the first again) with each feather quad split corner to
// corner. Godot does not expose its vertices, so the port is checked against what Godot makes
// (Goldens/Hud/make_canvas.gd: the box of every vertex Godot made for each case, Godot's triangulations, and the
// pixels of a frame of the game's gl_compatibility renderer).
// Per frame: Clear(), the draw calls, then the backend reads Geometry. Nothing here allocates once the buffers
// have grown to a frame's size.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI
{
    /// Text measuring for the canvas: Godot's Font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x,
    /// get_ascent(size) and get_descent(size) of the font kind (HudDraw.Face's kinds; the font layer implements it).
    public interface ITextMetrics
    {
        float StringWidth(string fontKind, string text, int fontSize);
        float Ascent(string fontKind, int fontSize);
        float Descent(string fontKind, int fontSize);
    }

    public sealed class GeometryCanvas : ICanvas2D
    {
        /// draw_circle's points (RendererCanvasCull::canvas_item_add_circle).
        public const int CIRCLE_SEGMENTS = 64;
        /// With RoundBySize: the fewest steps of a whole turn, and how far the edge of a round shape may lie inside the true
        /// circle (screen pixels).
        public const int MIN_SEGMENTS = 12;
        public const float ROUND_ERROR = 0.25f;
        /// An antialiased edge fades from opaque to clear over FEATHER px (Godot's FEATHER_SIZE)...
        public const float FEATHER = 1.25f;
        /// ...starting FEATHER_INSET (FEATHER_SIZE / 4) inside the edge of a disc or a filled rect.
        public const float FEATHER_INSET = 0.3125f;
        /// A polyline's corner reaches at most MITER_LIMIT half-widths out along its bisector.
        public const float MITER_LIMIT = 3f;

        const float CMP_EPSILON = 0.00001f;
        /// The points of a circle of radius 1 in 4, 8, 12 ... CIRCLE_SEGMENTS steps (by steps / 4), made when first drawn.
        static readonly Vector2[][] Rounds = new Vector2[CIRCLE_SEGMENTS / 4 + 1][];

        public CanvasGeometry Geometry { get; } = new CanvasGeometry();
        public Vector2 Size { get; set; }
        /// The width of Godot's thin lines (width < 0, which Godot draws one screen pixel wide at any scale), in
        /// canvas units: the backend sets 1 / its canvas-to-screen scale.
        public float HairlineWidth { get; set; } = 1f;
        public ITextMetrics Metrics { get; set; }
        /// Off: every circle has Godot's 64 steps and every arc as many as it is asked for, a dot as a ring across the screen (what
        /// the goldens hold). On: as many as its size on the screen needs (RoundSteps), never more.
        public bool RoundBySize { get; set; }
        public Transform2D Transform => xform;
        /// Calls Godot refuses (a polygon it cannot triangulate, wrong colour counts, an odd multiline): they draw
        /// nothing; the first of each kind is logged.
        public int Errors { get; private set; }

        Transform2D xform = Transform2D.Identity;
        bool transformed;
        int next;                                   // the open mesh command's next vertex number
        readonly List<Vector2> points = new List<Vector2>(128);
        Vector2[] offsets = new Vector2[128];
        int[] earV = new int[32];
        int[] tris = new int[96];
        bool loggedPolygon, loggedColors, loggedMultiline, loggedSize;

        public GeometryCanvas(ITextMetrics metrics = null)
        {
            Metrics = metrics;
        }

        /// Starts a frame: no geometry, the identity transform.
        public void Clear()
        {
            Geometry.Clear();
            ResetTransform();
        }

        // ------------------------------------------------------------------------------------ rects and discs

        public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false)
        {
            // CanvasItem::draw_rect on Rect2.abs(): filled, or wider than the rect (a filled rect grown by half the
            // width), or a closed polyline through its corners.
            var r = new Rect(rect.x + Mathf.Min(rect.width, 0f), rect.y + Mathf.Min(rect.height, 0f), Mathf.Abs(rect.width), Mathf.Abs(rect.height));
            if (filled)
            {
                FillRect(r, color, antialiased);
                return;
            }
            if (width >= r.width || width >= r.height)
            {
                float g = 0.5f * width;
                FillRect(new Rect(r.x - g, r.y - g, r.width + 2f * g, r.height + 2f * g), color, antialiased);
                return;
            }
            points.Clear();
            points.Add(r.position);
            points.Add(new Vector2(r.xMax, r.y));
            points.Add(new Vector2(r.xMax, r.yMax));
            points.Add(new Vector2(r.x, r.yMax));
            points.Add(r.position);
            Polyline(points, color, width, antialiased);
        }

        void FillRect(Rect r, Color color, bool antialiased)
        {
            if (!antialiased)
            {
                Begin(null, 4, 6);
                int a = V(r.position, color);
                V(new Vector2(r.xMax, r.y), color);
                V(new Vector2(r.xMax, r.yMax), color);
                V(new Vector2(r.x, r.yMax), color);
                Quad(a, a + 1, a + 2, a + 3);
                return;
            }
            // RendererCanvasCull::canvas_item_add_rect, vertex for vertex: the rect shrunk by FEATHER_INSET each side
            // (Rect2.grow(-FEATHER_SIZE * 0.25); under 0.625 px its size goes negative, and GLES3 draws it from its
            // other corner: the same quad), then a feather FEATHER wide (FEATHER x the smaller side when that is
            // under 1 px) along each side and a quad at each corner, four-point primitives all. Godot's names, kept:
            // begin_left is the top-left corner, begin_right the bottom-left, end_left the top-right.
            float x = r.x + FEATHER_INSET, y = r.y + FEATHER_INSET;
            float w = r.width - 2f * FEATHER_INSET, h = r.height - 2f * FEATHER_INSET;
            float borderSize = FEATHER;
            float size = Mathf.Min(w, h);
            if (0f <= size && size < 1f)
                borderSize *= size;
            var beginLeft = new Vector2(x, y);
            var beginRight = beginLeft + new Vector2(0f, h);
            var endLeft = beginLeft + new Vector2(w, 0f);
            var endRight = beginLeft + new Vector2(w, h);
            var border = new Vector2(0f, -1f) * borderSize;
            var border2 = new Vector2(-1f, 0f) * borderSize;
            var clear = Clear(color);
            Begin(null, 36, 54);
            Prim(beginLeft, endLeft, endRight, beginRight, color, color, color, color);
            Prim(beginLeft, beginLeft + border, endLeft + border, endLeft, color, clear, clear, color);
            Prim(beginRight, beginRight - border, endRight - border, endRight, color, clear, clear, color);
            Prim(beginLeft, beginLeft + border2, beginRight + border2, beginRight, color, clear, clear, color);
            Prim(endLeft, endLeft - border2, endRight - border2, endRight, color, clear, clear, color);
            Prim(beginLeft, beginLeft + border2, beginLeft + border + border2, beginLeft + border, color, clear, clear, clear);
            Prim(beginRight, beginRight + border2, beginRight - border + border2, beginRight - border, color, clear, clear, clear);
            Prim(endLeft, endLeft - border2, endLeft + border - border2, endLeft + border, color, clear, clear, clear);
            Prim(endRight, endRight - border2, endRight - border - border2, endRight - border, color, clear, clear, clear);
        }

        public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false)
        {
            // CanvasItem::draw_circle: filled; an outline at least as wide as the circle is a filled circle out to
            // its outer edge; else a closed polyline through the 64 points.
            if (filled)
            {
                Disc(center, radius, color, antialiased);
                return;
            }
            if (width >= 2f * radius)
            {
                Disc(center, radius + 0.5f * width, color, antialiased);
                return;
            }
            points.Clear();
            Vector2[] round = Round(CircleSteps(radius + 0.5f * Mathf.Max(width, 0f)));
            for (int i = 0; i < round.Length; i++)
                points.Add(CirclePoint(center, radius, round, i));
            points.Add(points[0]);
            Polyline(points, color, width, antialiased);
        }

        /// Point i of Godot's 64-point circle: the angle i x TAU / 64 in floats, as Godot's real_t.
        public static Vector2 CirclePoint(Vector2 center, float radius, int i) => CirclePoint(center, radius, Round(CIRCLE_SEGMENTS), i);

        static Vector2 CirclePoint(Vector2 center, float radius, Vector2[] round, int i)
            => new Vector2(round[i].x * radius + center.x, round[i].y * radius + center.y);

        static Vector2[] Round(int steps)
        {
            Vector2[] round = Rounds[steps / 4];
            if (round != null)
                return round;
            round = new Vector2[steps];
            float step = (float)(Math.PI * 2.0 / steps);
            for (int i = 0; i < steps; i++)
            {
                float a = i * step;
                round[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }
            return Rounds[steps / 4] = round;
        }

        /// The steps a whole turn at `radius` canvas units needs so that the straight edge between two points is at no place more
        /// than ROUND_ERROR screen pixels inside the circle: radius x (1 - cos(half a step)) <= the error, and 1 - cos x <= x^2 / 2.
        public static double RoundSteps(double radiusPx) => Math.PI * Math.Sqrt(Math.Max(radiusPx, 0.0) / (2.0 * ROUND_ERROR));

        /// A radius in canvas units, on the screen.
        double OnScreen(float radius)
        {
            double r = radius / Math.Max(HairlineWidth, 1e-6f);
            return transformed ? r * Math.Max(Length(xform.X), Length(xform.Y)) : r;
        }

        /// A circle's steps: a multiple of 4, so that it stands on the same four points as Godot's.
        int CircleSteps(float radius)
        {
            if (!RoundBySize)
                return CIRCLE_SEGMENTS;
            int n = 4 * (int)Math.Ceiling(Math.Min(RoundSteps(OnScreen(radius)), CIRCLE_SEGMENTS) / 4.0);
            return Math.Max(n, MIN_SEGMENTS);
        }

        /// An arc's points: `asked`, or fewer when its size needs fewer steps.
        int ArcSteps(float radius, float angle, int asked)
        {
            if (!RoundBySize)
                return asked;
            double turn = Math.Min(Math.Abs((double)angle) / (Math.PI * 2.0), 1.0);
            return Math.Min(asked, 1 + Math.Max((int)Math.Ceiling(Math.Max(RoundSteps(OnScreen(radius)), MIN_SEGMENTS) * turn), 1));
        }

        void Disc(Vector2 c, float r, Color color, bool antialiased)
        {
            Vector2[] round = Round(CircleSteps(antialiased ? r + FEATHER : r));
            int n = round.Length;
            if (!antialiased)
            {
                Begin(null, n + 1, 3 * n);
                int a = next;
                for (int i = 0; i < n; i++)
                    V(CirclePoint(c, r, round, i), color);
                V(c, color);
                for (int i = 0; i < n; i++)
                    Geometry.AddTriangle(a + n, a + i, a + (i + 1) % n);
                return;
            }
            // RendererCanvasCull::canvas_item_add_ellipse: opaque out to FEATHER_INSET inside the radius, then clear
            // over FEATHER; when the opaque disc is under 1 px across, over FEATHER x its radius instead (one of
            // FEATHER_INSET or less draws nothing).
            float inner = r - FEATHER_INSET;
            if (!(inner > 0f))
                return;
            float outer = inner + (2f * inner >= 1f ? FEATHER : FEATHER * inner);
            var clear = Clear(color);
            Begin(null, 2 * n + 1, 9 * n);
            int b = next;
            for (int i = 0; i < n; i++)
                V(CirclePoint(c, inner, round, i), color);
            V(c, color);
            for (int i = 0; i < n; i++)
                V(CirclePoint(c, outer, round, i), clear);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Geometry.AddTriangle(b + n, b + i, b + j);
                Quad(b + i, b + n + 1 + i, b + n + 1 + j, b + j);
            }
        }

        // ----------------------------------------------------------------------------------- arcs and lines

        public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false)
        {
            if (pointCount < 2)
                return;
            pointCount = ArcSteps(radius + 0.5f * Mathf.Max(width, 0f), endAngle - startAngle, pointCount);
            ArcPoints(center, radius, startAngle, endAngle, pointCount, points);
            Polyline(points, color, width, antialiased);
        }

        /// The points of CanvasItem::draw_arc: point i at the angle start + i / (n - 1) x (end - start, clamped to
        /// one turn either way), center + (cos, sin) x radius, in floats as Godot's real_t (y down: a positive
        /// angle turns clockwise on screen).
        public static void ArcPoints(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, List<Vector2> into)
        {
            into.Clear();
            const double TAU = Math.PI * 2.0;
            float diff = endAngle - startAngle;
            float delta = diff < -TAU ? (float)-TAU : diff > TAU ? (float)TAU : diff;
            float steps = pointCount - 1f;
            for (int i = 0; i < pointCount; i++)
            {
                float t = i / steps;
                float theta = t * delta;
                theta += startAngle;
                into.Add(new Vector2(Mathf.Cos(theta) * radius + center.x, Mathf.Sin(theta) * radius + center.y));
            }
        }

        public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false)
        {
            Line(from, to, color, width, antialiased);
        }

        public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
        {
            Polyline(points, color, width, antialiased);
        }

        public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false)
        {
            // RendererCanvasCull::canvas_item_add_multiline: an even number of points, a line for each pair; thin
            // lines (width < 0) are never antialiased.
            if (points == null || points.Count < 2 || (points.Count & 1) != 0)
            {
                Refuse(ref loggedMultiline, "draw_multiline needs an even number of points, got " + Count(points));
                return;
            }
            for (int i = 0; i < points.Count; i += 2)
                Line(points[i], points[i + 1], color, width, width >= 0f && antialiased);
        }

        /// RendererCanvasCull::canvas_item_get_compensated_antialiasing_width: the width an antialiased line is drawn
        /// with before its feather goes on: half of it up to 2 x FEATHER, from 4 x FEATHER the width less half a
        /// FEATHER, in between moving linearly from the one to the other; a thin width (< 0) stays.
        public static float CompensatedWidth(float width)
        {
            if (width > 0f)
            {
                if (width <= FEATHER * 2f + CMP_EPSILON)
                    return width * 0.5f;
                if (width <= FEATHER * 4f + CMP_EPSILON)
                {
                    // Math::remap(width, 2 F, 4 F, width / 2, width - F / 2)
                    float from = width * 0.5f, to = width - FEATHER * 0.5f;
                    return from + (to - from) * ((width - FEATHER * 2f) / (FEATHER * 4f - FEATHER * 2f));
                }
                return width - FEATHER * 0.5f;
            }
            return width;
        }

        /// RendererCanvasCull::canvas_item_add_line, vertex for vertex: a quad of the width (thin, width < 0: Godot's
        /// GL line, here a quad HairlineWidth wide); antialiased, the width compensated first, then a feather
        /// FEATHER wide (FEATHER x the width when that is under 1 px) along each side and past each end and a quad
        /// at each corner. Godot's names, kept: the left side is `from` + the turned direction.
        void Line(Vector2 from, Vector2 to, Color color, float width, bool antialiased)
        {
            var diff = from - to;
            var dir = Normalized(Orthogonal(diff));
            if (antialiased)
                width = CompensatedWidth(width);
            Vector2 beginLeft = from, beginRight = from, endLeft = to, endRight = to;
            if (!Begin(null, antialiased ? 36 : 4, antialiased ? 54 : 6))
                return;
            if (width >= 0f)
            {
                var t = dir * width * 0.5f;
                beginLeft = from + t;
                beginRight = from - t;
                endLeft = to + t;
                endRight = to - t;
                Prim(beginLeft, beginRight, endRight, endLeft, color, color, color, color);
            }
            else
            {
                var h = dir * (0.5f * HairlineWidth);
                Prim(from + h, from - h, to - h, to + h, color, color, color, color);
            }
            if (!antialiased)
                return;
            float borderSize = FEATHER;
            if (0f <= width && width < 1f)
                borderSize *= width;
            var dir2 = Normalized(diff);
            var border = dir * borderSize;
            var border2 = dir2 * borderSize;
            var clear = Clear(color);
            Prim(beginLeft, beginLeft + border, endLeft + border, endLeft, color, clear, clear, color);
            Prim(beginRight, beginRight - border, endRight - border, endRight, color, clear, clear, color);
            Prim(beginLeft, beginLeft + border2, beginRight + border2, beginRight, color, clear, clear, color);
            Prim(endLeft, endLeft - border2, endRight - border2, endRight, color, clear, clear, color);
            Prim(beginLeft, beginLeft + border2, beginLeft + border + border2, beginLeft + border, color, clear, clear, clear);
            Prim(beginRight, beginRight + border2, beginRight - border + border2, beginRight - border, color, clear, clear, clear);
            Prim(endLeft, endLeft - border2, endLeft + border - border2, endLeft + border, color, clear, clear, clear);
            Prim(endRight, endRight - border2, endRight - border - border2, endRight - border, color, clear, clear, clear);
        }

        /// RendererCanvasCull::canvas_item_add_polyline (one colour), vertex for vertex: a triangle strip through
        /// each point +- its edge offset times half the width; antialiased (the width compensated first), a feather
        /// strip FEATHER wide (FEATHER x the width under 1 px) along each side and, unless the polyline is a loop
        /// (its last point is_equal_approx its first), a feather past each open end. A thin polyline (width < 0)
        /// is Godot's GL line strip (never antialiased), here a strip HairlineWidth wide.
        void Polyline(IReadOnlyList<Vector2> pts, Color color, float width, bool antialiased)
        {
            int n = pts?.Count ?? 0;
            if (n < 2)
                return;
            if (antialiased)
                width = CompensatedWidth(width);
            if (width < 0f)
            {
                width = HairlineWidth;
                antialiased = false;
            }
            bool loop = EdgeOffsets(pts, out var beginDir, out var endDir);
            float half = width * 0.5f;
            if (!antialiased)
            {
                if (!Begin(null, 2 * n, 3 * (2 * n - 2)))
                    return;
                int a = next;
                for (int i = 0; i < n; i++)
                {
                    var edge = offsets[i] * half;
                    V(pts[i] + edge, color);
                    V(pts[i] - edge, color);
                }
                StripTriangles(a, 2 * n);
                return;
            }
            float borderSize = FEATHER;
            if (width < 1f)
                borderSize *= width;
            var clear = Clear(color);
            int middle = loop ? 2 * n : 2 * n + 4, side = loop ? 2 * n : 2 * n + 5;     // each strip's vertices
            if (!Begin(null, middle + 2 * side, 3 * (middle - 2 + 2 * (side - 2))))
                return;
            var beginBorder = -beginDir * borderSize;
            var endBorder = endDir * borderSize;
            Vector2 first = pts[0], last = pts[n - 1];
            Vector2 firstEdge = offsets[0] * half, lastEdge = offsets[n - 1] * half;
            int m = next;
            if (!loop)
            {
                V(first + firstEdge + beginBorder, clear);
                V(first - firstEdge + beginBorder, clear);
            }
            for (int i = 0; i < n; i++)
            {
                var edge = offsets[i] * half;
                V(pts[i] + edge, color);
                V(pts[i] - edge, color);
            }
            if (!loop)
            {
                V(last + lastEdge + endBorder, clear);
                V(last - lastEdge + endBorder, clear);
            }
            StripTriangles(m, next - m);
            // the left feather (+ the edge offset), then the right one (-): the same strip with the signs turned
            for (int k = 0; k < 2; k++)
            {
                float sign = k == 0 ? 1f : -1f;
                int s = next;
                if (!loop)
                {
                    V(first + sign * firstEdge + beginBorder, clear);
                    V(first + sign * firstEdge + beginBorder + sign * (offsets[0] * borderSize), clear);
                }
                for (int i = 0; i < n; i++)
                {
                    var edge = sign * (offsets[i] * half);
                    V(pts[i] + edge, color);
                    V(pts[i] + edge + sign * (offsets[i] * borderSize), clear);
                }
                if (!loop)
                {
                    // Godot goes back to the edge's corner first (a triangle of no area), so the seam in the end
                    // corner's quad runs from that corner
                    var edge = sign * lastEdge;
                    V(last + edge, color);
                    V(last + edge + endBorder + sign * (offsets[n - 1] * borderSize), clear);
                    V(last + edge + endBorder, clear);
                }
                StripTriangles(s, next - s);
            }
        }

        /// Each point's edge offset as canvas_item_add_polyline computes it (offsets[i]: an open end's is its
        /// segment's normal, a corner's compute_polyline_edge_offset_clamped), the direction of the first segment
        /// (the begin feather runs back along it; zero when the first two points are one) and of the segment into
        /// the last point (the end feather runs on along it). Returns whether the polyline is a loop.
        bool EdgeOffsets(IReadOnlyList<Vector2> pts, out Vector2 beginDir, out Vector2 endDir)
        {
            int n = pts.Count;
            if (offsets.Length < n)
                offsets = new Vector2[Math.Max(n, 2 * offsets.Length)];
            bool loop = IsEqualApprox(pts[0], pts[n - 1]);
            // the first and the last segment directions that are not zero
            var firstDir = Vector2.zero;
            for (int i = 1; i < n; i++)
            {
                firstDir = Normalized(pts[i] - pts[i - 1]);
                if (!IsZeroApprox(firstDir))
                    break;
            }
            var lastDir = Vector2.zero;
            for (int i = n - 1; i >= 1; i--)
            {
                lastDir = Normalized(pts[i] - pts[i - 1]);
                if (!IsZeroApprox(lastDir))
                    break;
            }
            beginDir = endDir = Vector2.zero;
            var prev = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                bool isFirst = i == 0, isLast = i == n - 1;
                // compute_polyline_segment_dir: a zero-length segment takes the direction before it
                Vector2 dir;
                if (isLast)
                    dir = prev;
                else
                {
                    dir = Normalized(pts[i + 1] - pts[i]);
                    if (IsZeroApprox(dir))
                        dir = prev;
                }
                if (isFirst && loop)
                    prev = lastDir;
                else if (isLast && loop)
                    prev = firstDir;
                if (isFirst && !loop)
                    offsets[i] = Orthogonal(firstDir);
                else if (isLast && !loop)
                    offsets[i] = Orthogonal(lastDir);
                else
                    offsets[i] = EdgeOffsetClamped(dir, prev);
                if (isFirst)
                    beginDir = dir;
                if (isLast)
                    endDir = prev;
                prev = dir;
            }
            return loop;
        }

        /// compute_polyline_edge_offset_clamped: at a corner, along the bisector of the two directions, 1 / sin of
        /// the angle between it and the way in (as far as keeps both sides parallel to their segments), clamped to
        /// MITER_LIMIT either way; where the polyline runs straight on or turns straight back, the normal of the
        /// way out, length 1.
        static Vector2 EdgeOffsetClamped(Vector2 dir, Vector2 prev)
        {
            float length = 1f;
            var bisector = Normalized(prev * Length(dir) - dir * Length(prev));
            float angle = Mathf.Atan2(bisector.x * prev.y - bisector.y * prev.x, bisector.x * prev.x + bisector.y * prev.y);
            float sin = Mathf.Sin(angle);
            if (!(Math.Abs(sin) < CMP_EPSILON) && !IsEqualApprox(dir, prev))
            {
                length = 1f / sin;
                length = length < -MITER_LIMIT ? -MITER_LIMIT : length > MITER_LIMIT ? MITER_LIMIT : length;
            }
            else
                bisector = Orthogonal(dir);
            if (IsZeroApprox(bisector))
                bisector = Orthogonal(dir);
            return bisector * length;
        }

        /// The triangles of a triangle strip of `count` vertices from vertex `start`: k, k + 1, k + 2 for each k
        /// (every other one turned round, as the GPU draws a strip, so all face the same way).
        void StripTriangles(int start, int count)
        {
            for (int k = 0; k + 2 < count; k++)
            {
                if ((k & 1) == 0)
                    Geometry.AddTriangle(start + k, start + k + 1, start + k + 2);
                else
                    Geometry.AddTriangle(start + k + 1, start + k, start + k + 2);
            }
        }

        // ------------------------------------------------------------------------------------------ polygons

        public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color)
        {
            Polygon(points, null, color);
        }

        public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors)
        {
            Polygon(points, colors, Color.white);
        }

        /// RendererCanvasCull::canvas_item_add_polygon: one colour, or one per point (none: white), triangulated as
        /// Godot does; a polygon Godot cannot triangulate draws nothing.
        void Polygon(IReadOnlyList<Vector2> pts, IReadOnlyList<Color> colors, Color one)
        {
            int n = pts?.Count ?? 0;
            int nc = colors?.Count ?? 0;
            if (nc != 0 && nc != 1 && nc != n)
            {
                Refuse(ref loggedColors, "draw_polygon needs 1 colour or one per point, got " + Num(nc) + " for " + Num(n));
                return;
            }
            int t = Triangulate(pts);
            if (t < 0)
            {
                Refuse(ref loggedPolygon, "Invalid polygon data, triangulation failed (" + Num(n) + " points).");
                return;
            }
            if (!Begin(null, n, 3 * t))
                return;
            int a = next;
            for (int i = 0; i < n; i++)
                V(pts[i], nc == 0 ? one : nc == 1 ? colors[0] : colors[i]);
            for (int i = 0; i < t; i++)
                Geometry.AddTriangle(a + tris[3 * i], a + tris[3 * i + 1], a + tris[3 * i + 2]);
        }

        /// core/math/triangulate.cpp (Triangulate::triangulate, ear clipping): fills `tris` with the triangles'
        /// point numbers and returns how many there are, -1 when Godot gives up (fewer than 3 points, or a polygon
        /// that crosses itself).
        int Triangulate(IReadOnlyList<Vector2> c)
        {
            int n = c?.Count ?? 0;
            if (n < 3)
                return -1;
            if (earV.Length < n)
                earV = new int[Math.Max(n, 2 * earV.Length)];
            if (tris.Length < 3 * (n - 2))
                tris = new int[Math.Max(3 * (n - 2), 2 * tris.Length)];
            // we want a counter-clockwise polygon in V
            if (0f < Area(c))
                for (int v = 0; v < n; v++)
                    earV[v] = v;
            else
                for (int v = 0; v < n; v++)
                    earV[v] = n - 1 - v;
            bool relaxed = false;
            int nv = n;
            int count = 2 * nv;     // error detection
            int t = 0;
            for (int v = nv - 1; nv > 2;)
            {
                // if we loop, it is probably a non-simple polygon
                if (0 >= count--)
                {
                    if (relaxed)
                        return -1;
                    // aligned vertices the strict checks refuse: one last round with flat triangles allowed
                    count = 2 * nv;
                    relaxed = true;
                }
                // three consecutive vertices in current polygon, <u,v,w>
                int u = v;
                if (nv <= u)
                    u = 0;
                v = u + 1;
                if (nv <= v)
                    v = 0;
                int w = v + 1;
                if (nv <= w)
                    w = 0;
                if (Snip(c, u, v, w, nv, relaxed))
                {
                    tris[3 * t] = earV[u];
                    tris[3 * t + 1] = earV[v];
                    tris[3 * t + 2] = earV[w];
                    t++;
                    // remove v from the remaining polygon
                    for (int s = v, q = v + 1; q < nv; s++, q++)
                        earV[s] = earV[q];
                    nv--;
                    count = 2 * nv;
                }
            }
            return t;
        }

        static float Area(IReadOnlyList<Vector2> c)
        {
            int n = c.Count;
            float a = 0f;
            for (int p = n - 1, q = 0; q < n; p = q++)
                a += c[p].x * c[q].y - c[p].y * c[q].x;
            return a * 0.5f;
        }

        bool Snip(IReadOnlyList<Vector2> c, int u, int v, int w, int n, bool relaxed)
        {
            Vector2 A = c[earV[u]], B = c[earV[v]], C = c[earV[w]];
            // it can happen that the triangle is 1D (line) or 0D (point) => cross product is 0
            float cross = (B.x - A.x) * (C.y - A.y) - (B.y - A.y) * (C.x - A.x);
            float threshold = relaxed ? -CMP_EPSILON : CMP_EPSILON;
            if (threshold > cross)
                return false;
            for (int p = 0; p < n; p++)
            {
                if (p == u || p == v || p == w)
                    continue;
                if (IsInsideTriangle(A, B, C, c[earV[p]], relaxed))
                    return false;
            }
            return true;
        }

        /// Triangulate::is_inside_triangle (its `include_edges` is the relaxed round's flag, and there it is the
        /// strict test: Godot's naming).
        static bool IsInsideTriangle(Vector2 A, Vector2 B, Vector2 C, Vector2 P, bool includeEdges)
        {
            float ax = C.x - B.x, ay = C.y - B.y;
            float bx = A.x - C.x, by = A.y - C.y;
            float cx = B.x - A.x, cy = B.y - A.y;
            float apx = P.x - A.x, apy = P.y - A.y;
            float bpx = P.x - B.x, bpy = P.y - B.y;
            float cpx = P.x - C.x, cpy = P.y - C.y;
            float aCROSSbp = ax * bpy - ay * bpx;
            float cCROSSap = cx * apy - cy * apx;
            float bCROSScp = bx * cpy - by * cpx;
            if (includeEdges)
                return aCROSSbp > 0f && bCROSScp > 0f && cCROSSap > 0f;
            return aCROSSbp >= 0f && bCROSScp >= 0f && cCROSSap >= 0f;
        }

        // ---------------------------------------------------------------------------------------------- text

        public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color)
        {
            Text(fontKind, pos, text, align, width, fontSize, 0, color);
        }

        public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color)
        {
            if (outlineSize > 0)
                Text(fontKind, pos, text, align, width, fontSize, outlineSize, color);
        }

        public float StringWidth(string fontKind, string text, int fontSize)
        {
            return Metrics != null && !string.IsNullOrEmpty(text) ? Metrics.StringWidth(fontKind, text, fontSize) : 0f;
        }

        public float FontAscent(string fontKind, int fontSize) => Metrics != null ? Metrics.Ascent(fontKind, fontSize) : 0f;

        public float FontDescent(string fontKind, int fontSize) => Metrics != null ? Metrics.Descent(fontKind, fontSize) : 0f;

        /// Font::draw_string / TextLine::draw: `pos` is the left end of the baseline; with a width above 0 a centred
        /// text moves right by floor((width - its width) / 2) and a right-aligned one by width - its width, when it
        /// fits (a text that does not fit is trimmed to the width, which the font layer does: its run keeps Width
        /// and Align).
        void Text(string kind, Vector2 pos, string text, HAlign align, float width, int size, int outline, Color color)
        {
            if (string.IsNullOrEmpty(text))
                return;
            float x = pos.x;
            if (width > 0f && align != HAlign.Left)
            {
                float len = StringWidth(kind, text, size);
                if (len <= width)
                    x += align == HAlign.Center ? (float)Math.Floor((width - len) / 2.0) : width - len;
            }
            Geometry.AddText(new TextRun
            {
                Text = text, FontKind = kind, FontSize = size, OutlineSize = outline, Color = color,
                Position = new Vector2(x, pos.y), Transform = xform, Width = width > 0f ? width : -1f, Align = align,
            });
        }

        // ------------------------------------------------------------------------------------------ textures

        public void DrawTextureRect(Texture texture, Rect rect, Color modulate)
        {
            if (texture != null)
                TexQuad(texture, rect, 0f, 0f, 1f, 1f, false, false, modulate);
        }

        /// srcRect in the texture's pixels from its top-left corner, as in Godot; a negative source width or height
        /// takes the region from srcRect's position on with the absolute size and mirrors it that way (Godot:
        /// canvas_item_add_texture_rect_region, CANVAS_RECT_FLIP_H / _V toggled).
        public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate)
        {
            if (texture == null || texture.width <= 0 || texture.height <= 0)
                return;
            float w = texture.width, h = texture.height;
            TexQuad(texture, rect, srcRect.x / w, srcRect.y / h, Mathf.Abs(srcRect.width) / w, Mathf.Abs(srcRect.height) / h,
                srcRect.width < 0f, srcRect.height < 0f, modulate);
        }

        /// A textured quad of the region (u, v from the texture's top-left corner, Godot's way, and its size) as
        /// canvas_item_add_texture_rect draws it: the rect keeps its position and takes its absolute size, and a
        /// negative width or height mirrors the picture that way (CANVAS_RECT_FLIP_H / _V; a mirrored region
        /// mirrored again is upright): a rect of size (-50, 50) at x 100 covers x 100..150, its picture mirrored.
        void TexQuad(Texture texture, Rect r, float u, float v, float uw, float vh, bool flipH, bool flipV, Color modulate)
        {
            if (r.width < 0f)
            {
                r.width = -r.width;
                flipH = !flipH;
            }
            if (r.height < 0f)
            {
                r.height = -r.height;
                flipV = !flipV;
            }
            // Unity's v runs up from the texture's bottom
            float uLeft = u, uRight = u + uw, vTop = 1f - v, vBottom = 1f - (v + vh);
            if (flipH)
                (uLeft, uRight) = (uRight, uLeft);
            if (flipV)
                (vTop, vBottom) = (vBottom, vTop);
            Begin(texture, 4, 6);
            int a = V(r.position, modulate, new Vector2(uLeft, vTop));
            V(new Vector2(r.xMax, r.y), modulate, new Vector2(uRight, vTop));
            V(new Vector2(r.xMax, r.yMax), modulate, new Vector2(uRight, vBottom));
            V(new Vector2(r.x, r.yMax), modulate, new Vector2(uLeft, vBottom));
            Quad(a, a + 1, a + 2, a + 3);
        }

        // ---------------------------------------------------------------------------------------- transforms

        public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale)
        {
            SetTransform(new Transform2D(rotation, scale, 0f, position));
        }

        public void DrawSetTransform(Vector2 position, float rotation = 0f)
        {
            SetTransform(new Transform2D(rotation, Vector2.one, 0f, position));
        }

        public void DrawSetTransformMatrix(Transform2D transform)
        {
            SetTransform(transform);
        }

        public void ResetTransform()
        {
            SetTransform(Transform2D.Identity);
        }

        void SetTransform(Transform2D t)
        {
            xform = t;
            transformed = !t.IsIdentity;
        }

        // ------------------------------------------------------------------------------------------- helpers

        bool Begin(Texture texture, int vertices, int indices)
        {
            if (vertices > CanvasGeometry.MaxMeshVertices)
            {
                Refuse(ref loggedSize, "a shape of " + Num(vertices) + " vertices, over one mesh's " + Num(CanvasGeometry.MaxMeshVertices));
                return false;
            }
            next = Geometry.BeginMesh(texture, vertices, indices);
            return true;
        }

        int V(Vector2 p, Color c)
        {
            Geometry.AddVertex(transformed ? xform.Xform(p) : p, c, Vector2.zero);
            return next++;
        }

        int V(Vector2 p, Color c, Vector2 uv)
        {
            Geometry.AddVertex(transformed ? xform.Xform(p) : p, c, uv);
            return next++;
        }

        void Quad(int a, int b, int c, int d)
        {
            Geometry.AddTriangle(a, b, c);
            Geometry.AddTriangle(a, c, d);
        }

        /// One of Godot's four-point primitives (CommandPrimitive) as its GLES3 renderer draws it: triangles 0 1 2
        /// and 0 2 3.
        void Prim(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color c0, Color c1, Color c2, Color c3)
        {
            int a = V(p0, c0);
            V(p1, c1);
            V(p2, c2);
            V(p3, c3);
            Geometry.AddTriangle(a, a + 1, a + 2);
            Geometry.AddTriangle(a, a + 2, a + 3);
        }

        void Refuse(ref bool logged, string what)
        {
            Errors++;
            if (logged)
                return;
            logged = true;
            Debug.LogError("[LoneWolf] canvas: " + what + " (drawn as nothing, as Godot does; logged once)");
        }

        static Color Clear(Color c) => new Color(c.r, c.g, c.b, 0f);

        /// Godot's Vector2::orthogonal(): (y, -x).
        static Vector2 Orthogonal(Vector2 v) => new Vector2(v.y, -v.x);

        /// Godot's Vector2::length().
        static float Length(Vector2 v) => Mathf.Sqrt(v.x * v.x + v.y * v.y);

        /// Godot's Vector2::normalized() (zero stays zero).
        static Vector2 Normalized(Vector2 v)
        {
            float l = v.x * v.x + v.y * v.y;
            if (l == 0f)
                return Vector2.zero;
            l = Mathf.Sqrt(l);
            return new Vector2(v.x / l, v.y / l);
        }

        static bool IsZeroApprox(Vector2 v) => Math.Abs(v.x) < CMP_EPSILON && Math.Abs(v.y) < CMP_EPSILON;

        static bool IsEqualApprox(Vector2 a, Vector2 b) => IsEqualApprox(a.x, b.x) && IsEqualApprox(a.y, b.y);

        /// Godot's Math::is_equal_approx(float, float).
        static bool IsEqualApprox(float a, float b)
        {
            if (a == b)
                return true;
            float tolerance = CMP_EPSILON * Math.Abs(a);
            if (tolerance < CMP_EPSILON)
                tolerance = CMP_EPSILON;
            return Math.Abs(a - b) < tolerance;
        }

        static string Count(IReadOnlyList<Vector2> pts) => Num(pts?.Count ?? 0);

        static string Num(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
