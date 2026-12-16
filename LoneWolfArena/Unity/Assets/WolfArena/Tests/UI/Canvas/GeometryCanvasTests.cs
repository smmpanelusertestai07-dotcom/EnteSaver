// EditMode tests of the geometry layer (hud lane): GeometryCanvas against what Godot 4.7.2 drew (Goldens/Hud: the
// points of draw_arc, the box of every vertex Godot's canvas made for each case, and the pixels of a frame of the
// game's renderer, which a small rasterizer here redraws from our triangles), the vertices of each shape, text
// anchors, the order and size of the mesh commands, transforms, refused calls, and a frame that allocates nothing.
// No graphics device needed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    public class GeometryCanvasTests
    {
        static readonly Color White = Color.white;

        static string N(int i) => i.ToString(CultureInfo.InvariantCulture);

        static string N(float f) => f.ToString("R", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------------------ Godot's own numbers

        [Test]
        public void ArcPointsAreGodots()
        {
            var points = new List<Vector2>();
            var cases = CanvasGolden.Cases(CanvasGolden.Load("Hud", "draw_arc_points.json"));
            Assert.That(cases.Count, Is.EqualTo(14));
            for (int k = 0; k < cases.Count; k++)
            {
                var c = cases[k];
                var center = CanvasGolden.V(c["center"]);
                float radius = CanvasGolden.F(c["radius"]), start = CanvasGolden.F(c["start_angle"]), end = CanvasGolden.F(c["end_angle"]);
                int count = CanvasGolden.I(c["point_count"]);
                GeometryCanvas.ArcPoints(center, radius, start, end, count, points);
                var want = CanvasGolden.Vs(c["points"]);
                Assert.That(points.Count, Is.EqualTo(want.Count), "arc " + N(k));
                for (int i = 0; i < want.Count; i++)
                    Assert.That(Vector2.Distance(points[i], want[i]), Is.LessThanOrEqualTo(2.5e-4f), "arc " + N(k) + " point " + N(i));
                // drawn thin, its vertices are its points (Godot's thin line is a GL line through them)
                var canvas = new GeometryCanvas { HairlineWidth = 0f };
                canvas.DrawArc(center, radius, start, end, count, White);
                AssertRect(canvas.Geometry.MeshBounds(), CanvasGolden.R(c["godot_bounds"]), 1e-3f, "arc " + N(k));
            }
        }

        [Test]
        public void BoxesAreGodots()
        {
            var golden = (Dictionary<string, object>)CanvasGolden.Load("Hud", "canvas_bounds.json");
            var cases = CanvasGolden.Cases(golden);
            Assert.That(cases.Count, Is.EqualTo(94));
            var textures = new Dictionary<string, Texture>(StringComparer.Ordinal);
            try
            {
                foreach (var t in (Dictionary<string, object>)golden["textures"])
                {
                    var size = (List<object>)t.Value;
                    textures[t.Key] = new Texture2D(CanvasGolden.I(size[0]), CanvasGolden.I(size[1]));
                }
                foreach (var c in cases)
                {
                    string name = (string)c["name"];
                    bool refused = string.Equals(name, "poly_bad", StringComparison.Ordinal);
                    if (refused)
                        LogAssert.Expect(LogType.Error, new Regex("triangulation failed"));
                    // Godot's thin lines are GL lines: the vertices are the points themselves
                    var canvas = new GeometryCanvas { HairlineWidth = 0f };
                    foreach (var d in CanvasGolden.Calls(c))
                        CanvasGolden.Apply(canvas, d, k => textures[k]);
                    AssertRect(canvas.Geometry.MeshBounds(), CanvasGolden.R(c["godot_bounds"]), 1e-3f, name);
                    Assert.That(canvas.Errors, Is.EqualTo(refused ? 1 : 0), name);
                }
            }
            finally
            {
                foreach (var t in textures.Values)
                    UnityEngine.Object.DestroyImmediate(t);
            }
        }

        /// canvas_item_add_polygon's triangles are Geometry2D.triangulate_polygon's: the very same, in order.
        [Test]
        public void TriangulationsAreGodots()
        {
            var golden = (Dictionary<string, object>)CanvasGolden.Load("Hud", "canvas_bounds.json");
            var polygons = (List<object>)golden["triangulations"];
            Assert.That(polygons.Count, Is.EqualTo(5));
            foreach (Dictionary<string, object> p in polygons)
            {
                var points = CanvasGolden.Vs(p["points"]);
                var want = new List<int>();
                foreach (var i in (List<object>)p["indices"])
                    want.Add(CanvasGolden.I(i));
                var canvas = new GeometryCanvas();
                canvas.DrawColoredPolygon(points, White);
                var g = canvas.Geometry;
                var ours = new List<int>();
                for (int i = 0; i < g.IndexCount; i++)
                    ours.Add(g.Indices[i]);
                Assert.That(ours, Is.EqualTo(want), "the polygon of " + N(points.Count) + " points from (" + N(points[1].x) + ", " + N(points[1].y) + ")");
            }
        }

        [Test]
        public void PixelsAreGodots()
        {
            var cases = CanvasGolden.Cases(CanvasGolden.Load("Hud", "canvas_pixels.json"));
            Assert.That(cases.Count, Is.EqualTo(20));
            int samples = 0;
            foreach (var c in cases)
            {
                string name = (string)c["name"];
                var canvas = new GeometryCanvas();          // canvas scale 1: a thin line is one pixel wide
                foreach (var d in CanvasGolden.Calls(c))
                    CanvasGolden.Apply(canvas, d);
                foreach (var s in (List<object>)c["samples"])
                {
                    var a = (List<object>)s;
                    int px = CanvasGolden.I(a[0]), py = CanvasGolden.I(a[1]), godot = CanvasGolden.I(a[2]);
                    int ours = Red(canvas.Geometry, px, py);
                    Assert.That(Math.Abs(ours - godot), Is.LessThanOrEqualTo(2),
                        name + " pixel (" + N(px) + ", " + N(py) + "): Godot " + N(godot) + ", ours " + N(ours));
                    samples++;
                }
            }
            Assert.That(samples, Is.GreaterThan(1000));
        }

        /// The red value (0..255) the GPU leaves at pixel (px, py) of a black frame once the geometry's meshes are
        /// drawn: every triangle that covers the pixel's centre (a centre on an edge two triangles share counts for
        /// one of them), its vertex colours interpolated there and blended over what is there by their alpha, eight
        /// bits a channel.
        static int Red(CanvasGeometry g, int px, int py)
        {
            double x = px + 0.5, y = py + 0.5;
            int red = 0;
            foreach (var cmd in g.Commands)
            {
                if (cmd.Kind != CanvasCommandKind.Mesh)
                    continue;
                for (int i = cmd.IndexStart; i < cmd.IndexStart + cmd.IndexCount; i += 3)
                {
                    int ia = cmd.VertexStart + g.Indices[i], ib = cmd.VertexStart + g.Indices[i + 1], ic = cmd.VertexStart + g.Indices[i + 2];
                    Vector2 a = g.Positions[ia], b = g.Positions[ib], c = g.Positions[ic];
                    Color ca = g.Colors[ia], cb = g.Colors[ib], cc = g.Colors[ic];
                    double area = Cross(a, b, c.x, c.y);
                    if (area == 0.0)
                        continue;
                    if (area < 0.0)
                    {
                        (b, c) = (c, b);
                        (cb, cc) = (cc, cb);
                        area = -area;
                    }
                    double eA = Cross(b, c, x, y), eB = Cross(c, a, x, y), eC = Cross(a, b, x, y);
                    if (!Covers(b, c, eA) || !Covers(c, a, eB) || !Covers(a, b, eC))
                        continue;
                    double wa = eA / area, wb = eB / area, wc = eC / area;
                    double alpha = wa * ca.a + wb * cb.a + wc * cc.a;
                    double r = wa * ca.r + wb * cb.r + wc * cc.r;
                    red = (int)Math.Round(255.0 * r * alpha + red * (1.0 - alpha), MidpointRounding.AwayFromZero);
                }
            }
            return red;
        }

        static double Cross(Vector2 a, Vector2 b, double x, double y) => ((double)b.x - a.x) * (y - a.y) - ((double)b.y - a.y) * (x - a.x);

        /// A centre exactly on edge a-b: of the two triangles that share it (it runs opposite ways in them), the
        /// one where it runs down, or left, takes it.
        static bool Covers(Vector2 a, Vector2 b, double e) => e > 0.0 || (e == 0.0 && (b.y > a.y || (b.y == a.y && b.x < a.x)));

        static void AssertRect(Rect ours, Rect godot, float tolerance, string what)
        {
            Assert.That(Math.Abs(ours.x - godot.x) <= tolerance && Math.Abs(ours.y - godot.y) <= tolerance
                && Math.Abs(ours.width - godot.width) <= tolerance && Math.Abs(ours.height - godot.height) <= tolerance, Is.True,
                what + ": ours (" + N(ours.x) + ", " + N(ours.y) + ", " + N(ours.width) + ", " + N(ours.height) + "), Godot's ("
                + N(godot.x) + ", " + N(godot.y) + ", " + N(godot.width) + ", " + N(godot.height) + ")");
        }

        // ------------------------------------------------------------------------------------ vertex counts

        static void Counts(Action<GeometryCanvas> draw, int vertices, int indices, string what)
        {
            var canvas = new GeometryCanvas();
            draw(canvas);
            Assert.That(canvas.Geometry.VertexCount, Is.EqualTo(vertices), what + ": vertices");
            Assert.That(canvas.Geometry.IndexCount, Is.EqualTo(indices), what + ": indices");
        }

        [Test]
        public void EachShapeHasItsVertices()
        {
            var rect = new Rect(10f, 20f, 100f, 50f);
            var to = new Vector2(100f, 0f);
            Counts(c => c.DrawRect(rect, White), 4, 6, "rect");
            Counts(c => c.DrawRect(rect, White, true, -1f, true), 36, 54, "antialiased rect: the rect, 4 feathers and 4 corners, 4 points each");
            Counts(c => c.DrawRect(rect, White, false, 8f), 10, 24, "outline: a polyline of 5 points round the corners");
            Counts(c => c.DrawRect(rect, White, false, 8f, true), 30, 72, "antialiased outline: a loop, 3 strips of 2 a point, no ends");
            Counts(c => c.DrawRect(new Rect(10f, 20f, 100f, 6f), White, false, 8f), 4, 6, "outline wider than the rect: a filled rect");
            Counts(c => c.DrawCircle(Vector2.zero, 10f, White), 65, 192, "disc: 64 rim points and the centre");
            Counts(c => c.DrawCircle(Vector2.zero, 10f, White, true, -1f, true), 129, 576, "antialiased disc: and 64 feather points");
            Counts(c => c.DrawCircle(Vector2.zero, 0.3f, White, true, -1f, true), 0, 0, "antialiased disc under FEATHER_INSET: nothing");
            Counts(c => c.DrawCircle(Vector2.zero, 10f, White, false, 2f), 130, 384, "circle outline: a polyline of 65 points");
            Counts(c => c.DrawLine(Vector2.zero, to, White, 3f), 4, 6, "line");
            Counts(c => c.DrawLine(Vector2.zero, to, White, 3f, true), 36, 54, "antialiased line: the line, 4 feathers and 4 corners, 4 points each");
            Counts(c => c.DrawLine(Vector2.zero, to, White, -1f, true), 36, 54, "thin antialiased line: the same round the thin line");
            Counts(c => c.DrawArc(Vector2.zero, 50f, 0f, 1f, 72, White, 10f), 144, 426, "arc of 72 points");
            Counts(c => c.DrawArc(Vector2.zero, 50f, 0f, 1f, 72, White, 10f, true), 446, 1320,
                "antialiased arc of 72 points: 3 strips of 2 a point, the ends' 4 + 5 + 5");
            Counts(c => c.DrawPolyline(new[] { Vector2.zero, to }, White, -1f, true), 4, 6, "thin antialiased polyline: Godot's thin line strip");
            Counts(c => c.DrawArc(Vector2.zero, 50f, 0f, 1f, 1, White, 10f), 0, 0, "arc of one point: nothing");
            var pairs = new[] { Vector2.zero, to, new Vector2(0f, 50f), new Vector2(100f, 50f), new Vector2(0f, 100f), new Vector2(100f, 100f) };
            Counts(c => c.DrawMultiline(pairs, White, 2f), 12, 18, "multiline: a line for each pair");
            var concave = new[] { Vector2.zero, to, new Vector2(50f, 40f), new Vector2(100f, 80f), new Vector2(0f, 80f) };
            Counts(c => c.DrawColoredPolygon(concave, White), 5, 9, "polygon: its points, n - 2 triangles");
            Counts(c => c.DrawString("number", Vector2.zero, "7", HAlign.Left, -1f, 16, White), 0, 0, "text: a text run, no vertices");
        }

        [Test]
        public void PolygonsTakeOneColourOrOneForEachPoint()
        {
            var square = new[] { Vector2.zero, new Vector2(100f, 0f), new Vector2(100f, 50f), new Vector2(0f, 50f) };
            var colors = new[] { Color.red, Color.green, Color.blue, new Color(1f, 1f, 1f, 0.5f) };
            var canvas = new GeometryCanvas();
            canvas.DrawPolygon(square, colors);
            canvas.DrawPolygon(square, new[] { Color.red });
            canvas.DrawPolygon(square, new Color[0]);
            canvas.DrawColoredPolygon(square, Color.blue);
            var g = canvas.Geometry;
            for (int i = 0; i < 4; i++)
            {
                Assert.That(g.Colors[i], Is.EqualTo(colors[i]));
                Assert.That(g.Colors[4 + i], Is.EqualTo(Color.red));
                Assert.That(g.Colors[8 + i], Is.EqualTo(White));
                Assert.That(g.Colors[12 + i], Is.EqualTo(Color.blue));
            }
            Assert.That(g.IndexCount, Is.EqualTo(4 * 6));
        }

        // ---------------------------------------------------------------------------------------------- text

        /// Every character half the font size wide.
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        [Test]
        public void TextStartsAtTheLeftEndOfItsBaselineAndAlignsInItsWidth()
        {
            var canvas = new GeometryCanvas(new HalfEm());
            var pos = new Vector2(100f, 50f);
            // "FIRE" at 20 px is 40 px wide
            canvas.DrawString("number", pos, "FIRE", HAlign.Left, 81f, 20, White);
            canvas.DrawString("number", pos, "FIRE", HAlign.Center, 81f, 20, White);      // + floor((81 - 40) / 2)
            canvas.DrawString("number", pos, "FIRE", HAlign.Right, 81f, 20, White);       // + 81 - 40
            canvas.DrawString("number", pos, "FIRE", HAlign.Center, -1f, 20, White);      // no width: no alignment
            canvas.DrawString("number", pos, "FIRE", HAlign.Right, 30f, 20, White);       // wider than its width: the font layer trims it
            canvas.DrawSetTransform(new Vector2(5f, 7f), 0.5f);
            canvas.DrawStringOutline("title", pos, "FIRE", HAlign.Center, 81f, 20, 3, Color.black);
            canvas.DrawStringOutline("title", pos, "FIRE", HAlign.Center, 81f, 20, 0, Color.black);   // no outline: nothing
            canvas.DrawString("number", pos, "", HAlign.Left, -1f, 20, White);                         // nothing
            var runs = canvas.Geometry.Texts;
            Assert.That(runs.Count, Is.EqualTo(6));
            Assert.That(runs[0].Position, Is.EqualTo(new Vector2(100f, 50f)));
            Assert.That(runs[1].Position, Is.EqualTo(new Vector2(120f, 50f)));
            Assert.That(runs[2].Position, Is.EqualTo(new Vector2(141f, 50f)));
            Assert.That(runs[3].Position, Is.EqualTo(new Vector2(100f, 50f)));
            Assert.That(runs[3].Width, Is.EqualTo(-1f));
            Assert.That(runs[4].Position, Is.EqualTo(new Vector2(100f, 50f)));
            Assert.That(runs[4].Width, Is.EqualTo(30f));
            Assert.That(runs[4].Align, Is.EqualTo(HAlign.Right));
            var outline = runs[5];
            Assert.That(outline.Position, Is.EqualTo(new Vector2(120f, 50f)));
            Assert.That(outline.OutlineSize, Is.EqualTo(3));
            Assert.That(outline.FontKind, Is.EqualTo("title"));
            Assert.That(outline.FontSize, Is.EqualTo(20));
            Assert.That(outline.Color, Is.EqualTo(Color.black));
            Assert.That(outline.Transform, Is.EqualTo(new Transform2D(0.5f, Vector2.one, 0f, new Vector2(5f, 7f))));
            Assert.That(runs[0].OutlineSize, Is.EqualTo(0));
            Assert.That(runs[0].Transform, Is.EqualTo(Transform2D.Identity));
            Assert.That(canvas.StringWidth("number", "FIRE", 20), Is.EqualTo(40f));
            Assert.That(new GeometryCanvas().StringWidth("number", "FIRE", 20), Is.EqualTo(0f), "no metrics: 0");
            Assert.That(canvas.FontAscent("number", 20), Is.EqualTo(15f), "the metrics' ascent");
            Assert.That(canvas.FontDescent("number", 20), Is.EqualTo(5f), "the metrics' descent");
            Assert.That(new GeometryCanvas().FontAscent("number", 20), Is.EqualTo(0f), "no metrics: 0");
            Assert.That(new GeometryCanvas().FontDescent("number", 20), Is.EqualTo(0f), "no metrics: 0");
        }

        // ------------------------------------------------------------------------------- commands and batching

        [Test]
        public void CommandsKeepTheDrawingOrder()
        {
            var canvas = new GeometryCanvas(new HalfEm());
            canvas.DrawRect(new Rect(0f, 0f, 10f, 10f), White);
            canvas.DrawCircle(new Vector2(50f, 50f), 5f, White);                                // joins the rect's mesh
            canvas.DrawString("number", new Vector2(0f, 20f), "1", HAlign.Left, -1f, 16, White);
            canvas.DrawRect(new Rect(0f, 30f, 10f, 10f), White);                                // after the text: a mesh of its own
            var g = canvas.Geometry;
            Assert.That(g.Commands.Count, Is.EqualTo(3));
            var first = g.Commands[0];
            Assert.That(first.Kind, Is.EqualTo(CanvasCommandKind.Mesh));
            Assert.That(first.Texture, Is.Null);
            Assert.That(first.VertexStart, Is.EqualTo(0));
            Assert.That(first.VertexCount, Is.EqualTo(4 + 65));
            Assert.That(first.IndexCount, Is.EqualTo(6 + 192));
            // the disc's numbers count from the mesh's first vertex: its centre is vertex 4 + 64
            Assert.That(g.Indices[first.IndexStart + 6], Is.EqualTo(4 + 64));
            Assert.That(g.Commands[1].Kind, Is.EqualTo(CanvasCommandKind.Text));
            Assert.That(g.Commands[1].Text, Is.EqualTo(0));
            var last = g.Commands[2];
            Assert.That(last.Kind, Is.EqualTo(CanvasCommandKind.Mesh));
            Assert.That(last.VertexStart, Is.EqualTo(69));
            Assert.That(last.IndexStart, Is.EqualTo(198));
            Assert.That(g.Indices[last.IndexStart], Is.EqualTo(0), "counted from its own first vertex");
            canvas.Clear();
            Assert.That(g.Commands.Count + g.Texts.Count + g.VertexCount + g.IndexCount, Is.EqualTo(0));
        }

        [Test]
        public void AMeshNeverHoldsMoreVerticesThanUShortIndices()
        {
            var canvas = new GeometryCanvas();
            for (int i = 0; i < 1100; i++)          // 1100 discs of 65 vertices: more than one mesh holds
                canvas.DrawCircle(new Vector2(i, 0f), 5f, White);
            var g = canvas.Geometry;
            Assert.That(g.VertexCount, Is.EqualTo(1100 * 65));
            Assert.That(g.Commands.Count, Is.EqualTo(2));
            Assert.That(g.Commands[0].VertexCount, Is.EqualTo(1008 * 65));      // 1009 x 65 = 65585 > 65535
            Assert.That(g.Commands[1].VertexCount, Is.EqualTo(92 * 65));
            Assert.That(g.Commands[1].VertexStart, Is.EqualTo(1008 * 65));
            foreach (var c in g.Commands)
            {
                int highest = 0;
                for (int k = c.IndexStart; k < c.IndexStart + c.IndexCount; k++)
                    highest = Math.Max(highest, g.Indices[k]);
                Assert.That(highest, Is.EqualTo(c.VertexCount - 1));
                Assert.That(c.IndexCount, Is.EqualTo(c.VertexCount / 65 * 192));
            }
        }

        [Test]
        public void TexturedRectsSampleTheirRegion()
        {
            var texture = new Texture2D(4, 2);
            try
            {
                var canvas = new GeometryCanvas();
                canvas.DrawTextureRect(texture, new Rect(10f, 20f, 30f, 40f), White);
                canvas.DrawTextureRectRegion(texture, new Rect(0f, 0f, 8f, 8f), new Rect(1f, 0f, 2f, 1f), new Color(1f, 1f, 1f, 0.5f));
                canvas.DrawRect(new Rect(0f, 0f, 1f, 1f), White);
                var g = canvas.Geometry;
                Assert.That(g.Commands.Count, Is.EqualTo(2), "one mesh for the texture, one for plain colours");
                Assert.That(g.Commands[0].Texture, Is.SameAs(texture));
                Assert.That(g.Commands[0].VertexCount, Is.EqualTo(8));
                Assert.That(g.Commands[1].Texture, Is.Null);
                // the rect's top-left corner samples the texture's top-left one (Unity's v is 1 at the top)
                Assert.That(g.Positions[0], Is.EqualTo(new Vector2(10f, 20f)));
                Assert.That(g.Uvs[0], Is.EqualTo(new Vector2(0f, 1f)));
                Assert.That(g.Positions[2], Is.EqualTo(new Vector2(40f, 60f)));
                Assert.That(g.Uvs[2], Is.EqualTo(new Vector2(1f, 0f)));
                // the region: pixels 1..3 across, 0..1 down of a 4 x 2 texture
                Assert.That(g.Uvs[4], Is.EqualTo(new Vector2(0.25f, 1f)));
                Assert.That(g.Uvs[6], Is.EqualTo(new Vector2(0.75f, 0.5f)));
                Assert.That(g.Colors[4], Is.EqualTo(new Color(1f, 1f, 1f, 0.5f)));
                Assert.That(g.Uvs[8], Is.EqualTo(Vector2.zero));
                canvas.DrawTextureRect(null, new Rect(0f, 0f, 1f, 1f), White);
                Assert.That(g.VertexCount, Is.EqualTo(12), "no texture: nothing");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        // ------------------------------------------------------------------------------------------ transforms

        [Test]
        public void TransformsAreGodots()
        {
            // Godot's Transform2D(0, Vector2.ONE, -0.22, Vector2(50, 60)), as make_canvas.gd recorded it
            Transform2D godot = default;
            foreach (var c in CanvasGolden.Cases(CanvasGolden.Load("Hud", "canvas_bounds.json")))
                if (string.Equals((string)c["name"], "transform_skew_matrix", StringComparison.Ordinal))
                    godot = CanvasGolden.T(CanvasGolden.Calls(c)[0]["xform"]);
            var ours = new Transform2D(0f, Vector2.one, -0.22f, new Vector2(50f, 60f));
            Assert.That(Vector2.Distance(ours.X, godot.X) + Vector2.Distance(ours.Y, godot.Y) + Vector2.Distance(ours.Origin, godot.Origin),
                Is.LessThan(1e-6f), ours + " vs Godot's " + godot);

            // draw_set_transform(position, rotation, scale) scales along the shape's own axes, then turns it
            var canvas = new GeometryCanvas();
            canvas.DrawSetTransform(new Vector2(100f, 50f), Mathf.PI / 2f, new Vector2(0.5f, 1f));
            canvas.DrawRect(new Rect(0f, 0f, 100f, 10f), White);
            var g = canvas.Geometry;
            Assert.That(Vector2.Distance(g.Positions[1], new Vector2(100f, 100f)), Is.LessThan(1e-4f), "(100, 0): x halved, then turned down");
            Assert.That(Vector2.Distance(g.Positions[3], new Vector2(90f, 50f)), Is.LessThan(1e-4f), "(0, 10): turned to the left");
            canvas.ResetTransform();
            Assert.That(canvas.Transform, Is.EqualTo(Transform2D.Identity));
            canvas.DrawRect(new Rect(1f, 2f, 3f, 4f), White);
            Assert.That(g.Positions[4], Is.EqualTo(new Vector2(1f, 2f)));
            canvas.DrawSetTransform(new Vector2(5f, 7f));
            Assert.That(canvas.Transform, Is.EqualTo(new Transform2D(new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(5f, 7f))));
            canvas.DrawSetTransformMatrix(ours);
            Assert.That(canvas.Transform, Is.EqualTo(ours));
            Assert.That(canvas.Transform.Xform(new Vector2(0f, 10f)), Is.EqualTo(ours.Origin + ours.Y * 10f));
            Assert.That(canvas.Transform.BasisXform(new Vector2(1f, 0f)), Is.EqualTo(ours.X));
            canvas.Clear();
            Assert.That(canvas.Transform, Is.EqualTo(Transform2D.Identity), "a frame starts untransformed");
        }

        [Test]
        public void Transform2DEqualityIsExact()
        {
            var a = new Transform2D(new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(5f, 7f));
            var b = new Transform2D(new Vector2(1f, 0f), new Vector2(-0f, 1f), new Vector2(5f, 7.000001f));
            Assert.That(a == b, Is.False, "Unity's Vector2 == would call these equal");
            var c = new Transform2D(new Vector2(1f, 0f), new Vector2(-0f, 1f), new Vector2(5f, 7f));
            Assert.That(a == c, Is.True);
            Assert.That(a.GetHashCode(), Is.EqualTo(c.GetHashCode()), "-0 and 0 hash alike");
            Assert.That(Transform2D.Identity.IsIdentity, Is.True);
            Assert.That(a.IsIdentity, Is.False);
        }

        // ------------------------------------------------------------------------------------ refused calls

        [Test]
        public void CallsGodotRefusesDrawNothingAndAreLoggedOnce()
        {
            var canvas = new GeometryCanvas();
            var bow = new[] { Vector2.zero, new Vector2(100f, 100f), new Vector2(100f, 0f), new Vector2(0f, 100f) };   // crosses itself
            var three = new[] { Vector2.zero, new Vector2(100f, 0f), new Vector2(0f, 100f) };
            LogAssert.Expect(LogType.Error, new Regex("triangulation failed"));
            canvas.DrawColoredPolygon(bow, White);
            canvas.DrawColoredPolygon(bow, White);
            LogAssert.Expect(LogType.Error, new Regex("1 colour or one per point"));
            canvas.DrawPolygon(three, new[] { White, White });
            LogAssert.Expect(LogType.Error, new Regex("even number of points"));
            canvas.DrawMultiline(three, White, 2f);
            canvas.DrawColoredPolygon(new[] { Vector2.zero, Vector2.one }, White);       // under 3 points: refused as well
            Assert.That(canvas.Errors, Is.EqualTo(5));
            Assert.That(canvas.Geometry.VertexCount + canvas.Geometry.Commands.Count, Is.EqualTo(0));
            LogAssert.NoUnexpectedReceived();
        }

        // ------------------------------------------------------------------------------------------ per frame

        /// A frame of every kind of call, its lists made once.
        sealed class Frame
        {
            readonly List<Vector2> poly = new List<Vector2> { Vector2.zero, new Vector2(100f, 0f), new Vector2(50f, 40f), new Vector2(100f, 80f), new Vector2(0f, 80f) };
            readonly List<Color> colors = new List<Color> { Color.red, Color.green, Color.blue, Color.white, Color.black };
            readonly List<Vector2> pairs = new List<Vector2> { Vector2.zero, new Vector2(10f, 0f), new Vector2(0f, 10f), new Vector2(10f, 10f) };
            readonly Texture texture;

            public Frame(Texture texture)
            {
                this.texture = texture;
            }

            public void Draw(ICanvas2D c)
            {
                c.DrawRect(new Rect(10f, 10f, 100f, 40f), new Color(0f, 0f, 0f, 0.5f));
                c.DrawRect(new Rect(10f, 10f, 100f, 40f), White, false, 2f, true);
                c.DrawCircle(new Vector2(640f, 360f), 49.5f, White, true, -1f, true);
                c.DrawArc(new Vector2(640f, 360f), 49.5f, -Mathf.PI * 0.5f, Mathf.PI * 1.5f, 72, White, 1.2f, true);
                c.DrawLine(Vector2.zero, new Vector2(50f, 50f), White, 3f, true);
                c.DrawLine(Vector2.zero, new Vector2(50f, 50f), White, -1f, true);
                c.DrawMultiline(pairs, White, 1.6f, true);
                c.DrawPolyline(poly, White, 2f, true);
                c.DrawColoredPolygon(poly, Color.red);
                c.DrawPolygon(poly, colors);
                c.DrawTextureRect(texture, new Rect(600f, 300f, 50f, 50f), White);
                c.DrawSetTransform(new Vector2(100f, 100f), 0.3f, new Vector2(2f, 2f));
                c.DrawString("number", new Vector2(0f, 20f), "FIRE", HAlign.Center, 80f, 20, White);
                c.DrawStringOutline("number", new Vector2(0f, 20f), "FIRE", HAlign.Center, 80f, 20, 2, Color.black);
                c.ResetTransform();
            }
        }

        [Test]
        public void AFrameAllocatesNothingOnceTheBuffersHaveGrown()
        {
            var texture = new Texture2D(2, 2);
            try
            {
                var canvas = new GeometryCanvas(new HalfEm());
                var frame = new Frame(texture);
                frame.Draw(canvas);
                int vertices = canvas.Geometry.VertexCount;
                Assert.That(() =>
                {
                    canvas.Clear();
                    frame.Draw(canvas);
                }, Is.Not.AllocatingGCMemory());
                Assert.That(canvas.Geometry.VertexCount, Is.EqualTo(vertices));
                Assert.That(canvas.Errors, Is.EqualTo(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}
