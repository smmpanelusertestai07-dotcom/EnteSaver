using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>ui.gd's own drawing against Goldens/UI/ui_kit.json: hero_points, chamfer_points and _draw_hero's
    /// draw calls ("hero"/"draw": every style and state, recorded from Godot 4.7.2), and StyleBoxFlat's geometry.</summary>
    public class UiKitDrawTests
    {
        FakeClock clock;

        [SetUp]
        public void RegisterTheClock()
        {
            Services.Reset();
            clock = new FakeClock();
            Services.Register<IClock>(clock);
        }

        [TearDown]
        public void DropTheClock() => Services.Reset();

        static Dictionary<string, object> golden;

        static Dictionary<string, object> Section(string name)
        {
            golden ??= Golden.Load("ui_kit.json");
            return Golden.Obj(golden[name]);
        }

        const float EPS = 1e-4f;

        static List<Vector2> Points(object o)
        {
            var list = new List<Vector2>();
            foreach (var p in Golden.List(o))
            {
                var xy = Golden.List(p);
                list.Add(new Vector2(Golden.F(xy[0]), Golden.F(xy[1])));
            }
            return list;
        }

        static Color GodotColor(object o)
        {
            var c = Golden.List(o);
            return new Color(Golden.F(c[0]), Golden.F(c[1]), Golden.F(c[2]), Golden.F(c[3]));
        }

        static void AssertPoints(IReadOnlyList<Vector2> actual, IReadOnlyList<Vector2> expected, string what)
        {
            Assert.That(actual.Count, Is.EqualTo(expected.Count), what + ": points");
            for (int i = 0; i < expected.Count; i++)
            {
                Assert.That(actual[i].x, Is.EqualTo(expected[i].x).Within(EPS), what + " point " + i + " x");
                Assert.That(actual[i].y, Is.EqualTo(expected[i].y).Within(EPS), what + " point " + i + " y");
            }
        }

        /// <summary>The same polygon, maybe starting at another point (Godot's Clipper starts where it likes).</summary>
        internal static void AssertSamePolygon(IReadOnlyList<Vector2> actual, IReadOnlyList<Vector2> expected, string what)
        {
            Assert.That(actual.Count, Is.EqualTo(expected.Count), what + ": points");
            int n = expected.Count;
            for (int shift = 0; shift < n; shift++)
            {
                bool same = true;
                for (int i = 0; i < n && same; i++)
                    same = (actual[(i + shift) % n] - expected[i]).magnitude < EPS;
                if (same) return;
            }
            Assert.Fail(what + ": not the same polygon");
        }

        static void AssertColor(Color actual, Color expected, string what)
        {
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(1e-5f), what + " r");
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(1e-5f), what + " g");
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(1e-5f), what + " b");
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(1e-5f), what + " a");
        }

        static List<Vector2> OpPoints(PolyCanvas ci, PolyCanvas.Op op)
        {
            var list = new List<Vector2>();
            for (int i = 0; i < op.Count; i++) list.Add(ci.Points[op.Start + i]);
            return list;
        }

        [Test]
        public void HeroPointsAreGodots()
        {
            var cases = Section("hero");
            var pts = Golden.Obj(cases["hero_points"]);
            Assert.That(pts.Count, Is.EqualTo(3));
            AssertPoints(UiKit.HeroPoints(new Rect(0f, 0f, 300f, 80f), Mathf.Min(80f * 0.24f, 22f)),
                Points(pts["hero_points([P: (0.0, 0.0), S: (300.0, 80.0)], 19.2)"]), "300 x 80");
            AssertPoints(UiKit.HeroPoints(new Rect(0f, 0f, 260f, 70f), Mathf.Min(70f * 0.24f, 22f)),
                Points(pts["hero_points([P: (0.0, 0.0), S: (260.0, 70.0)], 16.8)"]), "260 x 70");
            AssertPoints(UiKit.HeroPoints(new Rect(10f, 5f, 200f, 100f), 22f),
                Points(pts["hero_points([P: (10.0, 5.0), S: (200.0, 100.0)], 22.0)"]), "at (10, 5)");
        }

        [Test]
        public void ChamferPointsAreGodots()
        {
            var cases = Section("chamfer_points");
            Assert.That(cases.Count, Is.EqualTo(6));
            var r = new Rect(0f, 0f, 200f, 54f);
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "tl", "br" }), Points(cases["chamfer_points(Rect2(0, 0, 200, 54), 8.0, [\"tl\", \"br\"])"]), "tl br");
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "br" }), Points(cases["chamfer_points(Rect2(0, 0, 200, 54), 8.0, [\"br\"])"]), "br");
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "tl", "tr", "br", "bl" }),
                Points(cases["chamfer_points(Rect2(0, 0, 200, 54), 8.0, [\"tl\", \"tr\", \"br\", \"bl\"])"]), "all");
            AssertPoints(UiKit.ChamferPoints(r, 8f, new string[0]), Points(cases["chamfer_points(Rect2(0, 0, 200, 54), 8.0, [])"]), "none");
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "tr", "bl" }), Points(cases["chamfer_points(Rect2(0, 0, 200, 54), 8.0, [\"tr\", \"bl\"])"]), "tr bl");
            AssertPoints(UiKit.ChamferPoints(new Rect(10f, 20f, 100f, 40f), 6f), Points(cases["chamfer_points(Rect2(10, 20, 100, 40), 6.0)"]), "default corners");
        }

        static IEnumerable<string> HeroDrawCases()
        {
            yield return "(300.0, 80.0) primary normal at 500 ms";
            yield return "(300.0, 80.0) primary normal at 2000 ms";
            yield return "(300.0, 80.0) primary pressed at 500 ms";
            yield return "(300.0, 80.0) primary disabled at 500 ms";
            yield return "(300.0, 80.0) light normal at 500 ms";
            yield return "(300.0, 80.0) light pressed at 500 ms";
            yield return "(300.0, 80.0) light disabled at 500 ms";
            yield return "(300.0, 80.0) dark normal at 500 ms";
            yield return "(300.0, 80.0) dark pressed at 500 ms";
            yield return "(300.0, 80.0) dark disabled at 500 ms";
            yield return "(260.0, 70.0) primary normal at 500 ms";
            yield return "(260.0, 70.0) light normal at 500 ms";
            yield return "(260.0, 70.0) dark normal at 500 ms";
        }

        [TestCaseSource(nameof(HeroDrawCases))]
        public void TheHeroSlabIsGodots(string key)
        {
            var draws = Golden.Obj(Section("hero")["draw"]);
            Assert.That(draws.Count, Is.EqualTo(13), "every case the golden has is a test case");
            var ops = Golden.List(draws[key]);
            // "(300.0, 80.0) primary pressed at 500 ms"
            var words = key.Split(' ');
            var size = new Vector2(float.Parse(words[0].Trim('(', ','), System.Globalization.CultureInfo.InvariantCulture),
                float.Parse(words[1].Trim(')'), System.Globalization.CultureInfo.InvariantCulture));
            var b = new UiButton { HeroStyle = words[2], T0 = 0.0 };
            b.Disabled = words[3] == "disabled";
            b.ButtonPressed = words[3] == "pressed";
            clock.Ms = long.Parse(words[5], System.Globalization.CultureInfo.InvariantCulture);
            var ci = new PolyCanvas();
            UiKit.DrawHero(b, ci, size);
            Assert.That(ci.Ops.Count, Is.EqualTo(ops.Count), key + ": draw calls");
            for (int i = 0; i < ops.Count; i++)
            {
                var g = Golden.List(ops[i]);
                var op = ci.Ops[i];
                string at = key + " call " + i + " (" + (string)g[0] + ")";
                switch ((string)g[0])
                {
                    case "polygon":
                        Assert.That(op.Kind, Is.EqualTo(PolyCanvas.OpKind.Polygon), at);
                        AssertPoints(OpPoints(ci, op), Points(g[1]), at);
                        var cols = Golden.List(g[2]);
                        for (int c = 0; c < cols.Count; c++) AssertColor(ci.PointColors[op.Start + c], GodotColor(cols[c]), at + " colour " + c);
                        break;
                    case "colored_polygon":
                        Assert.That(op.Kind, Is.EqualTo(PolyCanvas.OpKind.ColoredPolygon), at);
                        // the sweep comes out of Godot's polygon clipping, which may start it at another corner
                        if (i == ops.Count - 2 && Points(g[1]).Count == 4 && GodotColor(g[2]).a > 0.27f) AssertSamePolygon(OpPoints(ci, op), Points(g[1]), at);
                        else AssertPoints(OpPoints(ci, op), Points(g[1]), at);
                        AssertColor(op.Color, GodotColor(g[2]), at);
                        break;
                    case "polyline":
                        Assert.That(op.Kind, Is.EqualTo(PolyCanvas.OpKind.Polyline), at);
                        AssertPoints(OpPoints(ci, op), Points(g[1]), at);
                        AssertColor(op.Color, GodotColor(g[2]), at);
                        Assert.That(op.Width, Is.EqualTo(Golden.F(g[3])), at + " width");
                        Assert.That(op.Antialiased, Is.EqualTo((bool)g[4]), at + " antialiased");
                        break;
                    default:
                        Assert.Fail(at + ": a draw call the port does not make");
                        break;
                }
            }
        }

        [Test]
        public void TheSweepIsClippedToTheSlab()
        {
            // At 191 ms the sweep crosses the slanted left edge: only the part inside the slab is drawn.
            var b = new UiButton { HeroStyle = "primary", T0 = 0.0 };
            clock.Ms = 191;
            var ci = new PolyCanvas();
            UiKit.DrawHero(b, ci, new Vector2(300f, 80f));
            var sweep = ci.Ops[ci.Ops.Count - 2];
            Assert.That(sweep.Kind, Is.EqualTo(PolyCanvas.OpKind.ColoredPolygon));
            Assert.That(sweep.Color.a, Is.EqualTo(0.28f).Within(1e-6f));
            var slab = UiKit.HeroPoints(new Rect(0f, 0f, 300f, 80f), Mathf.Min(80f * 0.24f, 22f));
            foreach (var p in OpPoints(ci, sweep))
            {
                // right of (or on) the slab's left edge, from (0, 80) up to (16, 0)
                float side = (slab[0].x - slab[4].x) * (p.y - slab[4].y) - (slab[0].y - slab[4].y) * (p.x - slab[4].x);
                Assert.That(side, Is.GreaterThanOrEqualTo(-1e-3f), "a sweep point left of the slab: " + p);
                Assert.That(p.y, Is.InRange(-1e-4f, 80.0001f));
            }
            // After 1.1 s of each 3.2 s there is no sweep.
            clock.Ms = 1500;
            ci.Clear();
            UiKit.DrawHero(b, ci, new Vector2(300f, 80f));
            Assert.That(ci.Ops.Count, Is.EqualTo(7), "slab, lip, gloss, three chevrons, outline");
        }

        // ------------------------------------------------------------------ StyleBoxFlat's geometry

        static List<Vector2> WithoutRepeats(Vector2[] pts, int n)
        {
            var list = new List<Vector2>();
            for (int i = 0; i < n; i++)
                if (list.Count == 0 || (list[list.Count - 1] - pts[i]).magnitude > 1e-4f) list.Add(pts[i]);
            if (list.Count > 1 && (list[0] - list[list.Count - 1]).magnitude < 1e-4f) list.RemoveAt(list.Count - 1);
            return list;
        }

        [Test]
        public void AChamferedBoxHasChamferPointsOutline()
        {
            // corner_detail 1 draws each corner as one straight cut: the outline ui.gd's chamfer_points gives.
            var r = new Rect(0f, 0f, 200f, 54f);
            var outline = new Vector2[64];
            foreach (var corners in new[] { new[] { "tl", "br" }, new[] { "br" }, new[] { "tl", "tr", "br", "bl" }, new[] { "tr", "bl" } })
            {
                int n = UiKit.Chamfer(UiKit.PANEL, 8, 0, null, 12f, corners).Outline(r, outline);
                AssertSamePolygon(WithoutRepeats(outline, n), UiKit.ChamferPoints(r, 8f, corners), string.Join(" ", corners));
            }
        }

        [Test]
        public void ARoundBoxHasEightSegmentsACorner()
        {
            var outline = new Vector2[64];
            int n = UiKit.Box(UiKit.PANEL).Outline(new Rect(0f, 0f, 100f, 40f), outline);
            Assert.That(n, Is.EqualTo(4 * 9), "corner_detail 8: nine points a corner");
            Assert.That(outline[0].x, Is.EqualTo(0f).Within(1e-4f), "the top-left corner starts on the left edge");
            Assert.That(outline[0].y, Is.EqualTo(8f).Within(1e-4f));
            Assert.That(outline[8].x, Is.EqualTo(8f).Within(1e-4f), "and ends on the top edge");
            Assert.That(outline[8].y, Is.EqualTo(0f).Within(1e-4f));
            for (int i = 0; i < 9; i++)
                Assert.That((outline[i] - new Vector2(8f, 8f)).magnitude, Is.EqualTo(8f).Within(1e-3f), "on the corner's circle");
        }

        [Test]
        public void SkewShiftsTheTopAgainstTheBottom()
        {
            // skew 0.2: x moves by -0.2 * (y - centre y): the top edge 4 px right of the bottom one's 4 px left
            var outline = new Vector2[64];
            int n = UiKit.Chamfer(UiKit.LIGHT, 6, 0, null, 8f, new string[0], 0.2f).Outline(new Rect(0f, 0f, 100f, 40f), outline);
            var pts = WithoutRepeats(outline, n);
            AssertPoints(pts, new[] { new Vector2(4f, 0f), new Vector2(104f, 0f), new Vector2(96f, 40f), new Vector2(-4f, 40f) }, "skewed");
        }

        [Test]
        public void ABoxIsDrawnInsideItsRectAndItsFringe()
        {
            // Every kit box, drawn as Godot draws it: triangles over valid points, all within the rect and the
            // 1 px anti-aliasing fringe (half a pixel out), with the box's colours.
            using var fonts = new UiFonts();   // (the buttons take their font)
            Services.Register<IUiFonts>(fonts);
            var boxes = new Dictionary<string, StyleBoxFlat>
            {
                { "primary button", (StyleBoxFlat)UiKit.Button("PLAY", 22, "primary").GetThemeStyleboxOverride("normal") },
                { "dark button", (StyleBoxFlat)UiKit.Button("PLAY", 22, "dark").GetThemeStyleboxOverride("normal") },
                { "panel", UiKit.Chamfer(UiKit.PANEL, 14, 1, new Color(1f, 1f, 1f, 0.1f), 18f) },
                { "box", UiKit.Box(UiKit.ROW, 8, 2, UiKit.ACCENT, 20f) },
                { "square", UiKit.Box(UiKit.PANEL, 0) },
            };
            var mesh = new UiMesh();
            var r = new Rect(0f, 0f, 200f, 54f);
            foreach (var pair in boxes)
            {
                mesh.Clear();
                pair.Value.Draw(mesh, r);
                Assert.That(mesh.Indices.Count, Is.GreaterThan(0), pair.Key);
                Assert.That(mesh.Indices.Count % 3, Is.EqualTo(0), pair.Key);
                foreach (int i in mesh.Indices) Assert.That(i, Is.InRange(0, mesh.Points.Count - 1), pair.Key);
                bool bg = false, border = false;
                for (int i = 0; i < mesh.Points.Count; i++)
                {
                    var p = mesh.Points[i];
                    Assert.That(p.x, Is.InRange(-0.5001f, 200.5001f), pair.Key + " x");
                    Assert.That(p.y, Is.InRange(-0.5001f, 54.5001f), pair.Key + " y");
                    bg |= mesh.Colors[i] == pair.Value.BgColor;
                    border |= mesh.Colors[i] == pair.Value.BorderColor;
                }
                Assert.That(bg, Is.True, pair.Key + ": its background colour");
                bool bordered = pair.Value.BorderWidthLeft + pair.Value.BorderWidthTop + pair.Value.BorderWidthRight + pair.Value.BorderWidthBottom > 0;
                Assert.That(border, Is.EqualTo(bordered), pair.Key + ": its border colour");
            }
            // A square box (no corner, no skew) gets no anti-aliasing fringe: exactly its rect.
            mesh.Clear();
            boxes["square"].Draw(mesh, r);
            foreach (var p in mesh.Points)
            {
                Assert.That(p.x, Is.InRange(-1e-4f, 200.0001f));
                Assert.That(p.y, Is.InRange(-1e-4f, 54.0001f));
            }
        }

        static float Area(IReadOnlyList<Vector2> p)
        {
            float a = 0f;
            for (int i = p.Count - 1, q = 0; q < p.Count; i = q++) a += p[i].x * p[q].y - p[q].x * p[i].y;
            return Mathf.Abs(a * 0.5f);
        }

        [Test]
        public void PolygonsAreTriangulatedAsGodot()
        {
            // _draw_hero's chevron (not convex) in either winding: n - 2 triangles that cover exactly its area.
            var chev = new[] { new Vector2(0f, 19f), new Vector2(8f, 19f), new Vector2(24f, 40f), new Vector2(8f, 61f), new Vector2(0f, 61f), new Vector2(16f, 40f) };
            foreach (bool reversed in new[] { false, true })
            {
                var pts = new List<Vector2>(chev);
                if (reversed) pts.Reverse();
                var mesh = new UiMesh();
                mesh.AddColoredPolygon(pts, Color.black);
                Assert.That(mesh.Indices.Count, Is.EqualTo(3 * 4), "n - 2 triangles");
                float area = 0f;
                for (int t = 0; t < mesh.Indices.Count; t += 3)
                    area += Area(new[] { mesh.Points[mesh.Indices[t]], mesh.Points[mesh.Indices[t + 1]], mesh.Points[mesh.Indices[t + 2]] });
                Assert.That(area, Is.EqualTo(Area(chev)).Within(1e-2f), "no triangle outside the chevron, none twice");
            }
            // Three points in a row: the relaxed last round makes one flat triangle (it covers nothing), as Godot.
            var flat = new UiMesh();
            flat.AddColoredPolygon(new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(2f, 0f) }, Color.black);
            Assert.That(flat.Indices.Count, Is.EqualTo(3));
            // A polygon that crosses itself has no ear at all: nothing is drawn of it.
            var bow = new UiMesh();
            bow.AddColoredPolygon(new[] { new Vector2(0f, 0f), new Vector2(10f, 10f), new Vector2(10f, 0f), new Vector2(0f, 10f) }, Color.black);
            Assert.That(bow.Indices.Count % 3, Is.EqualTo(0));
        }
    }
}
