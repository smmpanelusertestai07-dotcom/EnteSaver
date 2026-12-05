// GeometryCanvas (hud lane): an ICanvas2D that turns Godot's CanvasItem draw calls into CanvasGeometry (triangles,
// vertex colours, text runs), drawing what Godot 4.7.2's canvas draws (scene/main/canvas_item.cpp,
// servers/rendering/renderer_canvas_cull.cpp, core/math/triangulate.cpp): the same points, corners, ends and
// antialiasing feathers. Godot does not expose its vertices, so the rules below were measured on Godot itself and
// are checked against it (Goldens/Hud/make_canvas.gd: the box of every vertex Godot made for each case, and the
// pixels of a frame of the game's gl_compatibility renderer).
// Per frame: Clear(), the draw calls, then the backend reads Geometry. Nothing here allocates once the buffers
// have grown to a frame's size.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace WolfArena.UI
{
    /// Text measuring for the canvas: Godot's Font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x
    /// of the UI.font kind (the font layer implements it).
    public interface ITextMetrics
    {
        float StringWidth(string fontKind, string text, int fontSize);
    }

    public sealed class GeometryCanvas : ICanvas2D
    {
        /// draw_circle's points (RendererCanvasCull::canvas_item_add_circle).
        public const int CIRCLE_SEGMENTS = 64;
        /// An antialiased edge fades from opaque to clear over FEATHER px...
        public const float FEATHER = 1.25f;
        /// ...starting FEATHER_INSET inside the edge of a disc, a filled rect or a line 5 px or wider.
        public const float FEATHER_INSET = 0.3125f;
        /// A polyline's corner reaches at most MITER_LIMIT half-widths out along its bisector.
        public const float MITER_LIMIT = 3f;

        const float CMP_EPSILON = 0.00001f;
        static readonly float CircleStep = (float)(Math.PI * 2.0 / CIRCLE_SEGMENTS);

        public CanvasGeometry Geometry { get; } = new CanvasGeometry();
        public Vector2 Size { get; set; }
        /// The width of Godot's thin lines (width < 0, which Godot draws one screen pixel wide at any scale), in
        /// canvas units: the backend sets 1 / its canvas-to-screen scale.
        public float HairlineWidth { get; set; } = 1f;
        public ITextMetrics Metrics { get; set; }
        public Transform2D Transform => xform;
        /// Calls Godot refuses (a polygon it cannot triangulate, wrong colour counts, an odd multiline): they draw
        /// nothing; the first of each kind is logged.
        public int Errors { get; private set; }

        Transform2D xform = Transform2D.Identity;
        bool transformed;
        int next;                                   // the open mesh command's next vertex number
        readonly List<Vector2> points = new List<Vector2>(128);
        readonly List<Vector2> pair = new List<Vector2>(2);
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
            // opaque to FEATHER_INSET inside the edge, clear FEATHER - FEATHER_INSET outside it
            float ix = Mathf.Min(FEATHER_INSET, 0.5f * r.width), iy = Mathf.Min(FEATHER_INSET, 0.5f * r.height);
            float o = FEATHER - FEATHER_INSET;
            var clear = Clear(color);
            Begin(null, 8, 30);
            int i0 = V(new Vector2(r.x + ix, r.y + iy), color);
            V(new Vector2(r.xMax - ix, r.y + iy), color);
            V(new Vector2(r.xMax - ix, r.yMax - iy), color);
            V(new Vector2(r.x + ix, r.yMax - iy), color);
            V(new Vector2(r.x - o, r.y - o), clear);
            V(new Vector2(r.xMax + o, r.y - o), clear);
            V(new Vector2(r.xMax + o, r.yMax + o), clear);
            V(new Vector2(r.x - o, r.yMax + o), clear);
            Quad(i0, i0 + 1, i0 + 2, i0 + 3);
            for (int k = 0; k < 4; k++)
                Quad(i0 + 4 + k, i0 + 4 + (k + 1) % 4, i0 + (k + 1) % 4, i0 + k);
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
            for (int i = 0; i < CIRCLE_SEGMENTS; i++)
                points.Add(CirclePoint(center, radius, i));
            points.Add(points[0]);
            Polyline(points, color, width, antialiased);
        }

        /// Point i of Godot's 64-point circle: the angle i x TAU / 64 in floats, as Godot's real_t.
        public static Vector2 CirclePoint(Vector2 center, float radius, int i)
        {
            float a = i * CircleStep;
            return new Vector2(Mathf.Cos(a) * radius + center.x, Mathf.Sin(a) * radius + center.y);
        }

        void Disc(Vector2 c, float r, Color color, bool antialiased)
        {
            const int n = CIRCLE_SEGMENTS;
            if (!antialiased)
            {
                Begin(null, n + 1, 3 * n);
                int a = next;
                for (int i = 0; i < n; i++)
                    V(CirclePoint(c, r, i), color);
                V(c, color);
                for (int i = 0; i < n; i++)
                    Geometry.AddTriangle(a + n, a + i, a + (i + 1) % n);
                return;
            }
            // Godot 4.7: opaque out to FEATHER_INSET inside the radius, then clear over FEATHER (a disc under 1 px
            // fades over 1.25 x its opaque radius instead; one of FEATHER_INSET or less draws nothing).
            float inner = r - FEATHER_INSET;
            if (!(inner > 0f))
                return;
            float outer = inner + (r >= 1f ? FEATHER : FEATHER * inner);
            var clear = Clear(color);
            Begin(null, 2 * n + 1, 9 * n);
            int b = next;
            for (int i = 0; i < n; i++)
                V(CirclePoint(c, inner, i), color);
            V(c, color);
            for (int i = 0; i < n; i++)
                V(CirclePoint(c, outer, i), clear);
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
            pair.Clear();
            pair.Add(from);
            pair.Add(to);
            if (width < 0f && antialiased)
            {
                // Godot 4.7: a thin antialiased line is the thin line with a feather from it, FEATHER each side
                // and past each end
                Strip(pair, color, 0.5f * HairlineWidth, 0f, false);
                Strip(pair, color, 0f, FEATHER, true);
                return;
            }
            Polyline(pair, color, width, antialiased);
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
            {
                pair.Clear();
                pair.Add(points[i]);
                pair.Add(points[i + 1]);
                Polyline(pair, color, width, width >= 0f && antialiased);
            }
        }

        /// Godot 4.7's antialiased line of width w (w >= 0): opaque out to AaCore(w) from its middle, then fading to
        /// clear over AaFeather(w), which also runs on past each open end. Up to 2.5 px the middle half of the width
        /// stays opaque and the feather is 0.625 w (at most FEATHER); from 5 px the opaque part ends FEATHER_INSET
        /// inside the edge; in between it moves linearly from the one to the other (measured on Godot's pixels).
        public static float AaFeather(float w) => w >= 2f ? FEATHER : FEATHER * 0.5f * w;

        public static float AaCore(float w)
        {
            float thin = 0.25f * w;
            if (w <= 2.5f)
                return thin;
            float wide = 0.5f * w - FEATHER_INSET;
            if (w >= 5f)
                return wide;
            return thin + (wide - thin) * ((w - 2.5f) / 2.5f);
        }

        void Polyline(IReadOnlyList<Vector2> pts, Color color, float width, bool antialiased)
        {
            if (pts == null || pts.Count < 2)
                return;
            if (width < 0f)
                Strip(pts, color, 0.5f * HairlineWidth, 0f, false);     // thin: Godot warns and draws it plain
            else if (!antialiased)
                Strip(pts, color, 0.5f * width, 0f, false);
            else
                Strip(pts, color, AaCore(width), AaFeather(width), true);
        }

        /// RendererCanvasCull::canvas_item_add_polyline: a strip `half` each side of the points (with a feather of
        /// `feather` beyond that when antialiased), mitred at every corner and, when the last point is the first
        /// (a loop), at that one too; an open polyline's ends are square (the feather runs on past them).
        void Strip(IReadOnlyList<Vector2> pts, Color color, float half, float feather, bool antialiased)
        {
            int n = pts.Count;
            bool loop = Offsets(pts, out var firstDir, out var lastDir);
            if (!antialiased)
            {
                if (!Begin(null, 2 * n, 6 * (n - 1)))
                    return;
                int a = next;
                for (int i = 0; i < n; i++)
                {
                    V(pts[i] + offsets[i] * half, color);
                    V(pts[i] - offsets[i] * half, color);
                }
                for (int i = 0; i + 1 < n; i++)
                    Quad(a + 2 * i, a + 2 * i + 2, a + 2 * i + 3, a + 2 * i + 1);
                return;
            }
            var clear = Clear(color);
            float outer = half + feather;
            if (!Begin(null, 4 * n + (loop ? 0 : 8), 18 * (n - 1) + (loop ? 0 : 36)))
                return;
            int b = next;
            for (int i = 0; i < n; i++)
            {
                V(pts[i] + offsets[i] * outer, clear);
                V(pts[i] + offsets[i] * half, color);
                V(pts[i] - offsets[i] * half, color);
                V(pts[i] - offsets[i] * outer, clear);
            }
            for (int i = 0; i + 1 < n; i++)
                for (int k = 0; k < 3; k++)
                    Quad(b + 4 * i + k, b + 4 * i + 4 + k, b + 4 * i + 5 + k, b + 4 * i + 1 + k);
            if (loop)
                return;
            Cap(b, pts[0], offsets[0], -firstDir * feather, half, outer, clear);
            Cap(b + 4 * (n - 1), pts[n - 1], offsets[n - 1], lastDir * feather, half, outer, clear);
        }

        /// An open end's feather: the end's four vertices (from vertex `end` on) carried `ext` further, clear.
        void Cap(int end, Vector2 p, Vector2 o, Vector2 ext, float half, float outer, Color clear)
        {
            var q = p + ext;
            int c = V(q + o * outer, clear);
            V(q + o * half, clear);
            V(q - o * half, clear);
            V(q - o * outer, clear);
            for (int k = 0; k < 3; k++)
                Quad(end + k, c + k, c + k + 1, end + k + 1);
        }

        /// Godot's polyline directions: every point's offset (its unit normal, at a corner the bisector of the two
        /// normals times the miter factor, at most MITER_LIMIT); zero-length segments take the direction before
        /// them. Returns whether the polyline is a loop (Godot: its last point is_equal_approx its first).
        bool Offsets(IReadOnlyList<Vector2> pts, out Vector2 firstDir, out Vector2 lastDir)
        {
            int n = pts.Count;
            if (offsets.Length < n)
                offsets = new Vector2[Math.Max(n, 2 * offsets.Length)];
            bool loop = IsEqualApprox(pts[0], pts[n - 1]);
            firstDir = Vector2.zero;
            for (int i = 1; i < n; i++)
            {
                firstDir = Normalized(pts[i] - pts[0]);
                if (!IsZeroApprox(firstDir))
                    break;
            }
            lastDir = Vector2.zero;
            for (int i = n - 1; i >= 1; i--)
            {
                lastDir = Normalized(pts[n - 1] - pts[i - 1]);
                if (!IsZeroApprox(lastDir))
                    break;
            }
            var prev = Vector2.zero;
            for (int i = 0; i < n; i++)
            {
                bool first = i == 0, last = i == n - 1;
                Vector2 dir;
                if (last)
                    dir = lastDir;
                else
                {
                    dir = Normalized(pts[i + 1] - pts[i]);
                    if (IsZeroApprox(dir))
                        dir = prev;
                }
                if (first && !loop)
                    offsets[i] = Orthogonal(firstDir);
                else if (last && !loop)
                    offsets[i] = Orthogonal(lastDir);
                else if (first || last)
                    offsets[i] = Miter(Orthogonal(lastDir), Orthogonal(firstDir));
                else
                    offsets[i] = Miter(Orthogonal(prev), Orthogonal(dir));
                prev = dir;
            }
            return loop;
        }

        /// A corner's offset between the normals of the segment into it and out of it: along their bisector, as far
        /// as keeps both sides parallel to their segments (1 / cos of half the turn), at most MITER_LIMIT; nothing
        /// where the polyline turns right back.
        static Vector2 Miter(Vector2 normalIn, Vector2 normalOut)
        {
            var bisector = Normalized(normalIn + normalOut);
            float d = bisector.x * normalOut.x + bisector.y * normalOut.y;
            if (!(d > 0f))
                return Vector2.zero;
            float k = 1f / d;
            return bisector * (k < MITER_LIMIT ? k : MITER_LIMIT);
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
            if (relaxed ? cross < 0f : cross <= 0f)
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
                TexQuad(texture, rect, 0f, 1f, 1f, 0f, modulate);
        }

        /// srcRect in the texture's pixels from its top-left corner, as in Godot.
        public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate)
        {
            if (texture == null || texture.width <= 0 || texture.height <= 0)
                return;
            float w = texture.width, h = texture.height;
            TexQuad(texture, rect, srcRect.x / w, 1f - srcRect.y / h, srcRect.xMax / w, 1f - srcRect.yMax / h, modulate);
        }

        /// A textured quad: the rect's top-left corner samples (u0, vTop) and its bottom-right (u1, vBottom) (Unity's
        /// v, up), so a negative size mirrors the picture as Godot does.
        void TexQuad(Texture texture, Rect r, float u0, float vTop, float u1, float vBottom, Color modulate)
        {
            Begin(texture, 4, 6);
            int a = V(r.position, modulate, new Vector2(u0, vTop));
            V(new Vector2(r.xMax, r.y), modulate, new Vector2(u1, vTop));
            V(new Vector2(r.xMax, r.yMax), modulate, new Vector2(u1, vBottom));
            V(new Vector2(r.x, r.yMax), modulate, new Vector2(u0, vBottom));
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
