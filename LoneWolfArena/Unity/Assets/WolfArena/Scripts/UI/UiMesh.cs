// Ported from the Godot Engine 4.7.2 (Triangulate::triangulate: core/math/triangulate.cpp), MIT: Copyright (c)
// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The
// notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// Triangles with a colour per vertex, in an element's local pixels (Godot's canvas_item_add_triangle_array,
    /// which StyleBoxFlat.draw, draw_polygon and draw_colored_polygon end in), painted into a UI Toolkit element by
    /// Paint (MeshGenerationContext.Allocate: no anti-aliasing of its own, as Godot's polygons; StyleBoxFlat
    /// brings its own 1 px fringe). Reused between repaints: nothing is allocated once the lists have grown.
    /// Triangulate ports the engine's ear clipping (core/math/triangulate.cpp) from the Godot Engine (MIT): its
    /// notice ships as Licences.txt's Godot Engine entry.
    /// </summary>
    public sealed class UiMesh
    {
        public readonly List<Vector2> Points = new List<Vector2>();
        public readonly List<Color> Colors = new List<Color>();
        public readonly List<int> Indices = new List<int>();

        public void Clear()
        {
            Points.Clear();
            Colors.Clear();
            Indices.Clear();
        }

        public int AddVertex(Vector2 p, Color c)
        {
            Points.Add(p);
            Colors.Add(c);
            return Points.Count - 1;
        }

        public void AddTriangle(int a, int b, int c)
        {
            Indices.Add(a);
            Indices.Add(b);
            Indices.Add(c);
        }

        static readonly List<int> earScratch = new List<int>();

        /// <summary>CanvasItem.draw_polygon: a simple polygon (convex or not, either winding) with a colour per
        /// point, triangulated as Geometry2D.triangulate_polygon does (ear clipping). A polygon that cannot be
        /// triangulated draws nothing, as in Godot.</summary>
        public void AddPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors)
        {
            int n = points.Count;
            if (n < 3 || colors.Count < 1) return;
            int start = Points.Count;
            for (int i = 0; i < n; i++) AddVertex(points[i], colors.Count == 1 ? colors[0] : colors[i]);
            Triangulate(points, start);
        }

        /// <summary>CanvasItem.draw_colored_polygon: one colour.</summary>
        public void AddColoredPolygon(IReadOnlyList<Vector2> points, Color color)
        {
            int n = points.Count;
            if (n < 3) return;
            int start = Points.Count;
            for (int i = 0; i < n; i++) AddVertex(points[i], color);
            Triangulate(points, start);
        }

        /// <summary>core/math/triangulate.cpp (John Ratcliff's ear clipping, as Godot has it): cuts off a convex
        /// corner with no other point inside it until one triangle is left; when no corner is an ear, one last
        /// round allows flat triangles; a polygon that still has none is not simple and draws nothing.</summary>
        void Triangulate(IReadOnlyList<Vector2> contour, int start)
        {
            int n = contour.Count;
            var V = earScratch;
            V.Clear();
            // we want a counter-clockwise polygon in V
            bool positive = 0f < Area(contour);
            for (int i = 0; i < n; i++) V.Add(positive ? i : n - 1 - i);
            int first = Indices.Count;
            bool relaxed = false;
            int nv = n;
            // remove nv-2 vertices, creating 1 triangle every time
            int count = 2 * nv;   // error detection
            for (int v = nv - 1; nv > 2;)
            {
                // if we loop, it is probably a non-simple polygon
                if (0 >= count--)
                {
                    if (relaxed)
                    {
                        Indices.RemoveRange(first, Indices.Count - first);   // Godot draws none of it
                        return;
                    }
                    // aligned vertices may need flat triangles: one last round with relaxed checks
                    count = 2 * nv;
                    relaxed = true;
                }
                // three consecutive vertices in current polygon, <u,v,w>
                int u = v;
                if (nv <= u) u = 0;
                v = u + 1;
                if (nv <= v) v = 0;
                int w = v + 1;
                if (nv <= w) w = 0;
                if (Snip(contour, u, v, w, nv, V, relaxed))
                {
                    AddTriangle(start + V[u], start + V[v], start + V[w]);
                    V.RemoveAt(v);
                    nv--;
                    count = 2 * nv;
                }
            }
        }

        static float Area(IReadOnlyList<Vector2> p)
        {
            float a = 0f;
            for (int i = p.Count - 1, q = 0; q < p.Count; i = q++) a += p[i].x * p[q].y - p[q].x * p[i].y;
            return a * 0.5f;
        }

        const float CMP_EPSILON = 0.00001f;

        static bool Snip(IReadOnlyList<Vector2> contour, int u, int v, int w, int n, List<int> V, bool relaxed)
        {
            Vector2 a = contour[V[u]], b = contour[V[v]], c = contour[V[w]];
            float threshold = relaxed ? -CMP_EPSILON : CMP_EPSILON;
            if (threshold > (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x)) return false;
            for (int p = 0; p < n; p++)
            {
                if (p == u || p == v || p == w) continue;
                if (IsInsideTriangle(a, b, c, contour[V[p]], relaxed)) return false;
            }
            return true;
        }

        static bool IsInsideTriangle(Vector2 a, Vector2 b, Vector2 c, Vector2 p, bool includeEdges)
        {
            float aCrossBp = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
            float cCrossAp = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
            float bCrossCp = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
            return includeEdges
                ? aCrossBp > 0f && bCrossCp > 0f && cCrossAp > 0f
                : aCrossBp >= 0f && bCrossCp >= 0f && cCrossAp >= 0f;
        }

        /// <summary>
        /// Geometry2D.intersect_polygons for a CONVEX clip polygon (Sutherland-Hodgman): the part of `subject` inside
        /// `clip`, into `into` (cleared first; empty when they do not meet). `scratch` is a second buffer. The
        /// points come out in the subject's order (Godot's Clipper may start the same polygon at another point); a
        /// point on a clip edge is kept once (Clipper's polygons have no repeated point).
        /// </summary>
        public static void ClipConvex(IReadOnlyList<Vector2> subject, IReadOnlyList<Vector2> clip, List<Vector2> into, List<Vector2> scratch)
        {
            into.Clear();
            for (int i = 0; i < subject.Count; i++) into.Add(subject[i]);
            if (clip.Count < 3) { into.Clear(); return; }
            float orient = Area(clip) >= 0f ? 1f : -1f;
            for (int e = 0; e < clip.Count && into.Count > 0; e++)
            {
                Vector2 a = clip[e], b = clip[(e + 1) % clip.Count];
                scratch.Clear();
                scratch.AddRange(into);
                into.Clear();
                for (int i = 0; i < scratch.Count; i++)
                {
                    Vector2 cur = scratch[i], prev = scratch[(i + scratch.Count - 1) % scratch.Count];
                    float dc = orient * Cross(a, b, cur), dp = orient * Cross(a, b, prev);
                    if (dc >= 0f)
                    {
                        if (dp < 0f && dc > 0f) into.Add(Cut(prev, cur, dp, dc));   // (cur on the edge: it is the cut)
                        into.Add(cur);
                    }
                    else if (dp > 0f)
                    {
                        into.Add(Cut(prev, cur, dp, dc));   // (prev on the edge: it is the cut, already in)
                    }
                }
            }
            if (into.Count < 3) into.Clear();
        }

        static float Cross(Vector2 a, Vector2 b, Vector2 p) => (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);

        static Vector2 Cut(Vector2 p, Vector2 q, float dp, float dq) => p + (q - p) * (dp / (dp - dq));

        /// <summary>Draws the triangles into an element's content (its generateVisualContent), then clears. UI Toolkit
        /// culls a triangle that turns counter-clockwise on the screen, while Godot's canvas draws either winding
        /// (StyleBoxFlat's fills and rings turn that way): TurnClockwise turns each one round first.</summary>
        public void Paint(MeshGenerationContext mgc)
        {
            int nv = Points.Count, ni = Indices.Count;
            if (nv == 0 || ni == 0 || nv > ushort.MaxValue)
            {
                Clear();
                return;
            }
            TurnClockwise(Points, Indices);
            var md = mgc.Allocate(nv, ni);
            for (int i = 0; i < nv; i++)
            {
                var p = Points[i];
                md.SetNextVertex(new Vertex { position = new Vector3(p.x, p.y, Vertex.nearZ), tint = Colors[i] });
            }
            for (int i = 0; i < ni; i++) md.SetNextIndex((ushort)Indices[i]);
            Clear();
        }

        /// <summary>Whether the triangle a, b, c turns clockwise on the screen (y down), or is flat: the winding UI
        /// Toolkit draws.</summary>
        public static bool Clockwise(Vector2 a, Vector2 b, Vector2 c) => Cross(a, b, c) >= 0f;

        /// <summary>The triangle that starts at `i` of `indices` (its corners in `points`) as UI Toolkit gets it: turned
        /// round in place (its second and third corners swapped) when it turns counter-clockwise on the screen, its
        /// first corner first.</summary>
        public static void TurnTriangle(List<Vector2> points, List<int> indices, int i)
        {
            int b = indices[i + 1], c = indices[i + 2];
            if (Clockwise(points[indices[i]], points[b], points[c]))
                return;
            indices[i + 1] = c;
            indices[i + 2] = b;
        }

        /// <summary>Paint's first step: every whole triangle of `indices` clockwise on the screen (TurnTriangle), in
        /// place. Allocates nothing.</summary>
        public static void TurnClockwise(List<Vector2> points, List<int> indices)
        {
            for (int i = 0; i + 2 < indices.Count; i += 3)
                TurnTriangle(points, indices, i);
        }

        /// <summary>The indices Paint hands UI Toolkit for the triangles of `indices` over `points` (TurnClockwise on a
        /// copy; tests).</summary>
        public static int[] PaintOrder(IReadOnlyList<Vector2> points, IReadOnlyList<int> indices)
        {
            var p = new List<Vector2>(points);
            var o = new List<int>(indices);
            o.RemoveRange(o.Count - o.Count % 3, o.Count % 3);
            TurnClockwise(p, o);
            return o.ToArray();
        }

        /// <summary>CanvasItem.draw_texture_rect (no tiling): `texture` stretched over `rect` (an element's local
        /// pixels), every texel multiplied by `tint` (Godot's modulate). The texture's own 0..1 coordinates: the
        /// renderer moves them into UI Toolkit's atlas when it put the texture in one.</summary>
        public static void PaintTexture(MeshGenerationContext mgc, Texture texture, Rect rect, Color tint)
        {
            PaintTexture(mgc, texture, rect, tint, new Rect(0f, 0f, 1f, 1f));
        }

        /// <summary>The same with only the part `part` of the texture (0..1, v up; a negative height turns it
        /// upside down) stretched over `rect`.</summary>
        public static void PaintTexture(MeshGenerationContext mgc, Texture texture, Rect rect, Color tint, Rect part)
        {
            if (texture == null || !(rect.width > 0f) || !(rect.height > 0f)) return;
            var md = mgc.Allocate(4, 6, texture);
            var uv = part;
            // UI Toolkit's y goes down, a texture's v up: the rect's top row shows the texture's top (uv yMax)
            md.SetNextVertex(new Vertex { position = new Vector3(rect.xMin, rect.yMax, Vertex.nearZ), tint = tint, uv = new Vector2(uv.xMin, uv.yMin) });
            md.SetNextVertex(new Vertex { position = new Vector3(rect.xMin, rect.yMin, Vertex.nearZ), tint = tint, uv = new Vector2(uv.xMin, uv.yMax) });
            md.SetNextVertex(new Vertex { position = new Vector3(rect.xMax, rect.yMin, Vertex.nearZ), tint = tint, uv = new Vector2(uv.xMax, uv.yMax) });
            md.SetNextVertex(new Vertex { position = new Vector3(rect.xMax, rect.yMax, Vertex.nearZ), tint = tint, uv = new Vector2(uv.xMax, uv.yMin) });
            md.SetNextIndex(0);
            md.SetNextIndex(1);
            md.SetNextIndex(2);
            md.SetNextIndex(2);
            md.SetNextIndex(3);
            md.SetNextIndex(0);
        }
    }
}
