// EditMode tests of how a mesh command goes to UI Toolkit (hud lane, CanvasMesh): written in one go, it is point for point and
// corner for corner what SetNextVertex and SetNextIndex got one by one (Canvas2D.ToVertex, Canvas2D.PaintTriangle), whatever is
// drawn. No panel and no graphics device needed.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public sealed class CanvasMeshTests
    {
        /// Shapes of every kind, with a hard and a soft edge, in one colour and many, turned, squeezed and mirrored.
        static GeometryCanvas Drawing(System.Random dice, Texture texture)
        {
            var canvas = new GeometryCanvas { HairlineWidth = 0.6f };
            float F(double from, double to) => (float)(from + (to - from) * dice.NextDouble());
            Vector2 P() => new Vector2(F(0, 1280), F(0, 720));
            Color C() => new Color(F(0, 1), F(0, 1), F(0, 1), F(0, 1));
            for (int i = 0; i < 160; i++)
            {
                bool soft = dice.Next(2) == 0, filled = dice.Next(3) > 0;
                float width = dice.Next(4) == 0 ? -1f : F(0.4, 9);
                if (dice.Next(3) == 0)
                    canvas.DrawSetTransform(P(), F(-4, 4), new Vector2(F(-2, 2), F(0.3, 2)));
                else
                    canvas.ResetTransform();
                switch (dice.Next(9))
                {
                    case 0: canvas.DrawRect(new Rect(P(), new Vector2(F(-90, 90), F(-90, 90))), C(), filled, width, soft); break;
                    case 1: canvas.DrawCircle(P(), F(0.2, 90), C(), filled, width, soft); break;
                    case 2: canvas.DrawArc(P(), F(3, 90), F(-7, 7), F(-7, 7), dice.Next(2, 73), C(), width, soft); break;
                    case 3: canvas.DrawLine(P(), P(), C(), width, soft); break;
                    case 4: canvas.DrawPolyline(new[] { P(), P(), P(), P() }, C(), width, soft); break;
                    case 5: canvas.DrawMultiline(new[] { P(), P(), P(), P() }, C(), width, soft); break;
                    case 6:
                        Vector2 at = P();
                        canvas.DrawPolygon(new[] { at, at + new Vector2(40f, 3f), at + new Vector2(30f, 44f) }, new[] { C(), C(), C() });
                        break;
                    case 7: canvas.DrawTextureRect(texture, new Rect(P(), new Vector2(F(-60, 60), F(-60, 60))), C()); break;
                    default: canvas.DrawString("bold", P(), "a text between them", HAlign.Left, -1f, 16, C()); break;
                }
            }
            return canvas;
        }

        [Test]
        public void AMeshInOneGoIsTheOneThatWentPointByPoint()
        {
            var texture = new Texture2D(8, 8);
            try
            {
                var dice = new System.Random(20261223);
                var vertices = new Vertex[70000];
                var indices = new ushort[220000];
                int meshes = 0, points = 0;
                for (int round = 0; round < 12; round++)
                {
                    CanvasGeometry g = Drawing(dice, texture).Geometry;
                    foreach (CanvasCommand c in g.Commands)
                    {
                        if (c.Kind != CanvasCommandKind.Mesh)
                            continue;
                        CanvasMesh.Fill(g, c, vertices, indices);
                        for (int v = 0; v < c.VertexCount; v++)
                        {
                            Vertex one = Canvas2D.ToVertex(g.Positions[c.VertexStart + v], g.Colors[c.VertexStart + v], g.Uvs[c.VertexStart + v]);
                            if (!one.position.Equals(vertices[v].position) || !one.tint.Equals(vertices[v].tint) || !one.uv.Equals(vertices[v].uv))
                                Assert.Fail("point " + v + " of mesh " + meshes);
                        }
                        for (int i = 0; i < c.IndexCount; i += 3)
                        {
                            Canvas2D.PaintTriangle(g, c, c.IndexStart + i, out ushort a, out ushort b, out ushort d);
                            if (indices[i] != a || indices[i + 1] != b || indices[i + 2] != d)
                                Assert.Fail("triangle " + i / 3 + " of mesh " + meshes);
                        }
                        meshes++;
                        points += c.VertexCount;
                    }
                }
                Assert.That(meshes, Is.GreaterThan(100));
                Assert.That(points, Is.GreaterThan(50000));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void ADrawingReadInTheMiddleGoesOnInTheSameMesh()
        {
            var canvas = new GeometryCanvas();
            canvas.DrawRect(new Rect(0f, 0f, 10f, 10f), Color.white);
            CanvasGeometry g = canvas.Geometry;
            Assert.That(g.Commands.Count, Is.EqualTo(1));
            Assert.That(g.Commands[0].VertexCount, Is.EqualTo(4));
            canvas.DrawRect(new Rect(20f, 0f, 10f, 10f), Color.red);
            Assert.That(g.Commands.Count, Is.EqualTo(1));
            Assert.That(g.Commands[0].VertexCount, Is.EqualTo(8));
            Assert.That(g.Commands[0].IndexCount, Is.EqualTo(12));
            Assert.That(g.Indices[6], Is.EqualTo(4), "counted on from the first rect's points");
            canvas.DrawString("bold", Vector2.zero, "x", HAlign.Left, -1f, 12, Color.white);
            canvas.DrawRect(new Rect(40f, 0f, 10f, 10f), Color.white);
            Assert.That(g.Commands.Count, Is.EqualTo(3));
            Assert.That(g.Commands[2].VertexStart, Is.EqualTo(8));
            Assert.That(g.Commands[2].VertexCount, Is.EqualTo(4));
            Assert.That(g.MeshBounds(2), Is.EqualTo(new Rect(40f, 0f, 10f, 10f)));
        }

        // ------------------------------------------------------------------------------------------ round by size

        /// How far inside the circle of `radius` round `center` the polygon through `points` lies at worst (its sides' middles).
        static double Inside(IReadOnlyList<Vector2> points, Vector2 center, double radius)
        {
            double worst = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 middle = (points[i] + points[(i + 1) % points.Count]) * 0.5f - center;
                worst = Math.Max(worst, radius - Math.Sqrt((double)middle.x * middle.x + (double)middle.y * middle.y));
            }
            return worst;
        }

        [Test]
        public void ACircleHasTheStepsItsSizeNeedsAndNoEdgeIsAQuarterOfAPixelOff([Values(1f, 1.5f, 2.25f)] float pixelsPerPoint)
        {
            for (float radius = 0.5f; radius < 420f; radius *= 1.17f)
            {
                var canvas = new GeometryCanvas { RoundBySize = true, HairlineWidth = 1f / pixelsPerPoint };
                var center = new Vector2(300f, 200f);
                canvas.DrawCircle(center, radius, Color.white);
                int steps = canvas.Geometry.VertexCount - 1;
                Assert.That(steps, Is.InRange(12, 64));
                Assert.That(steps % 4, Is.EqualTo(0));
                var rim = new ArraySegment<Vector2>(canvas.Geometry.Positions, 0, steps);
                if (steps < 64)
                    Assert.That(Inside(rim, center, radius) * pixelsPerPoint, Is.LessThanOrEqualTo(0.2505), "radius " + radius);
                foreach (Vector2 p in rim)
                    Assert.That(Vector2.Distance(p, center), Is.EqualTo(radius).Within(1e-4f * Mathf.Max(radius, 10f)));
                // its four outermost points stay where they are
                Assert.That(canvas.Geometry.MeshBounds().width, Is.EqualTo(2f * radius).Within(2e-4f * Mathf.Max(radius, 10f)));
                Assert.That(canvas.Geometry.MeshBounds().height, Is.EqualTo(2f * radius).Within(2e-4f * Mathf.Max(radius, 10f)));
            }
        }

        [Test]
        public void ATransformThatMakesACircleLargerGivesItMoreSteps()
        {
            var small = new GeometryCanvas { RoundBySize = true };
            small.DrawCircle(Vector2.zero, 6f, Color.white);
            var large = new GeometryCanvas { RoundBySize = true };
            large.DrawSetTransform(new Vector2(100f, 100f), 0.4f, new Vector2(1f, 20f));
            large.DrawCircle(Vector2.zero, 6f, Color.white);
            Assert.That(small.Geometry.VertexCount, Is.EqualTo(13));
            Assert.That(large.Geometry.VertexCount, Is.EqualTo(4 * (int)Math.Ceiling(Math.PI * Math.Sqrt(2.0 * 120.0) / 4.0) + 1));
        }

        [Test]
        public void AnArcKeepsItsEndsAndIsNeverMadeOfMoreThanItWasAskedFor()
        {
            var dice = new System.Random(7);
            for (int k = 0; k < 300; k++)
            {
                float radius = 2f + 150f * (float)dice.NextDouble(), start = 6f * (float)dice.NextDouble(), end = start + 8f * ((float)dice.NextDouble() - 0.5f);
                int asked = dice.Next(2, 97);
                List<Vector2> whole = Arc(false), fewer = Arc(true);
                Assert.That(fewer.Count, Is.InRange(2, asked));
                Assert.That(whole.Count, Is.EqualTo(asked));
                Assert.That(Vector2.Distance(fewer[0], whole[0]), Is.LessThan(1e-3f), "its start");
                Assert.That(Vector2.Distance(fewer[fewer.Count - 1], whole[asked - 1]), Is.LessThan(1e-3f), "its end");
                for (int i = 0; fewer.Count < asked && i + 1 < fewer.Count; i++)
                    Assert.That(radius - ((fewer[i] + fewer[i + 1]) * 0.5f).magnitude, Is.LessThanOrEqualTo(0.2505f));

                // the middle of a thin arc's two sides
                List<Vector2> Arc(bool bySize)
                {
                    var canvas = new GeometryCanvas { RoundBySize = bySize };
                    canvas.DrawArc(Vector2.zero, radius, start, end, asked, Color.white);
                    var points = new List<Vector2>();
                    for (int v = 0; v < canvas.Geometry.VertexCount; v += 2)
                        points.Add((canvas.Geometry.Positions[v] + canvas.Geometry.Positions[v + 1]) * 0.5f);
                    return points;
                }
            }
        }
    }
}
