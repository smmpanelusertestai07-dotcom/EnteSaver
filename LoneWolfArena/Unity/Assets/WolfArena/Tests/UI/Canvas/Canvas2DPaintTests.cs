// EditMode tests of how Canvas2D hands a mesh command's triangles to UI Toolkit (PaintTriangle, what its
// MeshGenerationContext sink writes): each one clockwise on the screen (y down), its first corner first. UI Toolkit
// culls a triangle that turns the other way, while Godot's canvas draws either winding: GeometryCanvas keeps Godot's
// triangles (its goldens check them), and a strip of them (StripTriangles: every polyline, arc and outlined rect)
// turns counter-clockwise. So the SELECT MODE popup's frames (the current card's, the "?" box's, the DUEL tick's) and
// the ping chip's arcs were missing on the screen while the filled rects showed.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace WolfArena.UI.Tests
{
    public class Canvas2DPaintTests
    {
        static float Cross(Vector2 p, Vector2 q, Vector2 r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);

        /// The triangles of every mesh command that turn counter-clockwise as the geometry layer made them.
        static int CounterClockwise(CanvasGeometry g)
        {
            int n = 0;
            foreach (var c in g.Commands)
            {
                if (c.Kind != CanvasCommandKind.Mesh)
                    continue;
                for (int i = c.IndexStart; i + 2 < c.IndexStart + c.IndexCount; i += 3)
                    if (Cross(g.Positions[c.VertexStart + g.Indices[i]], g.Positions[c.VertexStart + g.Indices[i + 1]],
                            g.Positions[c.VertexStart + g.Indices[i + 2]]) < 0f)
                        n++;
            }
            return n;
        }

        static void AssertPaintedClockwise(CanvasGeometry g, string what)
        {
            int triangles = 0;
            foreach (var c in g.Commands)
            {
                if (c.Kind != CanvasCommandKind.Mesh)
                    continue;
                Assert.That(c.IndexCount % 3, Is.EqualTo(0), what);
                for (int i = c.IndexStart; i + 2 < c.IndexStart + c.IndexCount; i += 3, triangles++)
                {
                    Canvas2D.PaintTriangle(g, c, i, out ushort a, out ushort b, out ushort d);
                    Vector2 p = g.Positions[c.VertexStart + a], q = g.Positions[c.VertexStart + b], r = g.Positions[c.VertexStart + d];
                    Assert.That(Cross(p, q, r), Is.GreaterThanOrEqualTo(0f), what + ": triangle " + triangles + " clockwise");
                    Assert.That(a, Is.EqualTo(g.Indices[i]), what + ": its first corner first");
                    CollectionAssert.AreEquivalent(new[] { g.Indices[i], g.Indices[i + 1], g.Indices[i + 2] }, new[] { a, b, d },
                        what + ": the same corners");
                }
            }
            Assert.That(triangles, Is.GreaterThan(0), what);
        }

        [Test]
        public void TheStripsOfOutlinesArcsAndPolylinesAreHandedOverClockwise()
        {
            var canvas = new GeometryCanvas { Size = new Vector2(1280f, 720f) };
            // LobbyDialogs' SELECT MODE: the current card's 3 px frame, the plain cards' 1 px ones
            canvas.DrawRect(new Rect(40f, 120f, 280f, 300f), UiKit.ACCENT, false, 3f);
            canvas.DrawRect(new Rect(340f, 120f, 280f, 300f), new Color(1f, 1f, 1f, 0.16f), false, 1f);
            Assert.That(CounterClockwise(canvas.Geometry), Is.GreaterThan(0), "Godot's strips: UI Toolkit would cull these");
            AssertPaintedClockwise(canvas.Geometry, "the outlined rects");

            // the ping chip's arcs (draw_arc), a thin polyline and an antialiased one, either way round
            canvas.Clear();
            canvas.DrawArc(new Vector2(600f, 300f), 12f, -2.36f, -0.79f, 12, Color.white, 2.5f, true);
            canvas.DrawArc(new Vector2(600f, 300f), 18f, -0.79f, -2.36f, 12, Color.white, 2.5f);
            canvas.DrawPolyline(new List<Vector2> { new Vector2(10f, 10f), new Vector2(90f, 10f), new Vector2(50f, 60f) }, Color.white);
            canvas.DrawPolyline(new List<Vector2> { new Vector2(10f, 90f), new Vector2(50f, 140f), new Vector2(90f, 90f) }, Color.white, 3f, true);
            Assert.That(CounterClockwise(canvas.Geometry), Is.GreaterThan(0));
            AssertPaintedClockwise(canvas.Geometry, "the arcs and polylines");
        }

        [Test]
        public void ShapesAlreadyClockwiseKeepTheirOrder()
        {
            var canvas = new GeometryCanvas { Size = new Vector2(1280f, 720f) };
            canvas.DrawRect(new Rect(10f, 10f, 100f, 40f), Color.white);
            canvas.DrawLine(new Vector2(10f, 80f), new Vector2(200f, 80f), Color.white, 2f);
            canvas.DrawCircle(new Vector2(300f, 300f), 20f, Color.white);
            Assert.That(CounterClockwise(canvas.Geometry), Is.EqualTo(0), "fills, lines and discs turn clockwise already");
            var g = canvas.Geometry;
            foreach (var c in g.Commands)
            {
                if (c.Kind != CanvasCommandKind.Mesh)
                    continue;
                for (int i = c.IndexStart; i + 2 < c.IndexStart + c.IndexCount; i += 3)
                {
                    Canvas2D.PaintTriangle(g, c, i, out ushort a, out ushort b, out ushort d);
                    Assert.That(new[] { a, b, d }, Is.EqualTo(new[] { g.Indices[i], g.Indices[i + 1], g.Indices[i + 2] }), "nothing to turn");
                }
            }
        }
    }
}
