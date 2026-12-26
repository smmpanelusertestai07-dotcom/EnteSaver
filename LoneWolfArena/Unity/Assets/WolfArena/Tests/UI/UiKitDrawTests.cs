using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>The kit's own drawing: the plates with the house cut (chamfer_points against Goldens/UI/ui_kit.json where a page
    /// asks for its corners by name), the big button with its water, and StyleBoxFlat's geometry as Godot has it.</summary>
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

        // ------------------------------------------------------------------ the house plate and the big button (the game's own)

        [Test]
        public void ThePlateIsStraightWithTheUpperLeftCornerCut()
        {
            AssertPoints(UiKit.HeroPoints(new Rect(0f, 0f, 300f, 80f), UiKit.HeroCut(80f)),
                new[] { new Vector2(0f, 16f), new Vector2(16f, 0f), new Vector2(300f, 0f), new Vector2(300f, 80f), new Vector2(0f, 80f) }, "300 x 80");
            AssertPoints(UiKit.HeroPoints(new Rect(10f, 5f, 200f, 120f), UiKit.HeroCut(120f)),
                new[] { new Vector2(10f, 23f), new Vector2(28f, 5f), new Vector2(210f, 5f), new Vector2(210f, 125f), new Vector2(10f, 125f) }, "a tall one's cut stops at 18 px");
        }

        [Test]
        public void EveryPlateIsCutAtItsUpperLeftUnlessAPageAsksForMore()
        {
            var cases = Section("chamfer_points");
            Assert.That(cases.Count, Is.EqualTo(6));
            var r = new Rect(0f, 0f, 200f, 54f);
            // the first game cut the lower right corner, or it and the upper left; the default was both: one house cut now
            var house = new[] { new Vector2(0f, 8f), new Vector2(8f, 0f), new Vector2(200f, 0f), new Vector2(200f, 54f), new Vector2(0f, 54f) };
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "tl", "br" }), house, "tl br");
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "br" }), house, "br");
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "tl" }), house, "tl");
            AssertPoints(UiKit.ChamferPoints(r, 8f), house, "default corners");
            // corners asked for by name stay
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "tl", "tr", "br", "bl" }),
                Points(cases["chamfer_points(Rect2(0, 0, 200, 54), 8.0, [\"tl\", \"tr\", \"br\", \"bl\"])"]), "all");
            AssertPoints(UiKit.ChamferPoints(r, 8f, new string[0]), Points(cases["chamfer_points(Rect2(0, 0, 200, 54), 8.0, [])"]), "none");
            AssertPoints(UiKit.ChamferPoints(r, 8f, new[] { "tr", "bl" }), Points(cases["chamfer_points(Rect2(0, 0, 200, 54), 8.0, [\"tr\", \"bl\"])"]), "tr bl");
        }

        [TestCase(300f, 80f, "primary", "normal")]
        [TestCase(300f, 80f, "primary", "pressed")]
        [TestCase(300f, 80f, "primary", "disabled")]
        [TestCase(300f, 80f, "light", "normal")]
        [TestCase(300f, 80f, "light", "pressed")]
        [TestCase(300f, 80f, "light", "disabled")]
        [TestCase(300f, 80f, "dark", "normal")]
        [TestCase(300f, 80f, "dark", "pressed")]
        [TestCase(300f, 80f, "dark", "disabled")]
        [TestCase(260f, 70f, "primary", "normal")]
        [TestCase(300f, 80f, "waiting", "normal")]
        [TestCase(300f, 80f, "waiting", "disabled")]
        [TestCase(330f, 78f, UiKit.HERO_PLAY, "normal")]
        [TestCase(330f, 78f, UiKit.HERO_PLAY, "pressed")]
        [TestCase(330f, 78f, UiKit.HERO_PLAY, "disabled")]
        public void TheBigButtonIsOnePlateWithWaterAtItsFoot(float w, float h, string style, string state)
        {
            var b = new UiButton { HeroStyle = style, T0 = 0.0 };
            b.Disabled = state == "disabled";
            b.ButtonPressed = state == "pressed";
            clock.Ms = 500;
            var ci = new PolyCanvas();
            UiKit.DrawHero(b, ci, new Vector2(w, h));
            Assert.That(ci.Ops.Count, Is.EqualTo(4), "the plate, its water, the wave line, the outline: no gloss, no arrows");
            var plate = ci.Ops[0];
            bool waits = style == "waiting", play = style == UiKit.HERO_PLAY, lit = style == "primary" || play || waits;
            Assert.That(plate.Kind, Is.EqualTo(lit ? PolyCanvas.OpKind.Polygon : PolyCanvas.OpKind.ColoredPolygon));
            bool teal = style == "primary" || play;
            play &= state != "disabled";            // (a PLAY that cannot be pressed is any teal button's)
            AssertPoints(OpPoints(ci, plate), UiKit.HeroPoints(new Rect(0f, 0f, w, h), UiKit.HeroCut(h)), "the plate");
            var tone = style == "light" ? UiKit.LIGHT : style == "dark" ? UiColor.WithAlpha(UiKit.CARD, 0.95f) : waits ? Palette.Wait : play ? Palette.Play : UiKit.ACCENT;
            float darker = waits ? 0f : state == "pressed" ? teal ? UiKit.TEAL_PRESSED : 0.12f : state == "disabled" ? 0.35f : 0f;
            if (!lit)
                AssertColor(plate.Color, UiColor.Darkened(tone, darker), "the plate, one colour");
            else
            {
                // lit from above: the light teal at its upper edge, the main teal where the water stands, one slope
                Color top = UiColor.Darkened(waits ? Palette.WaitTop : play ? Palette.PlayTop : UiKit.ACCENT_TOP, darker), low = UiColor.Darkened(tone, darker), foot = ci.PointColors[plate.Start + 3];
                AssertColor(ci.PointColors[plate.Start + 1], top, "its upper edge");
                AssertColor(ci.PointColors[plate.Start + 2], top, "its upper edge");
                AssertColor(ci.PointColors[plate.Start + 4], foot, "its foot");
                AssertColor(Color.Lerp(top, foot, 1f - (float)UiKit.HERO_WATER), low, "where the water stands");
                AssertColor(ci.PointColors[plate.Start], Color.Lerp(top, foot, UiKit.HeroCut(h) / h), "under its cut");
            }
            var water = OpPoints(ci, ci.Ops[1]);
            Assert.That(ci.Ops[1].Kind, Is.EqualTo(PolyCanvas.OpKind.ColoredPolygon));
            if (play)
            {
                AssertColor(ci.Ops[1].Color, UiColor.Darkened(Palette.PlayFoot, state == "pressed" ? 0.12f : 0f), "its water");
                AssertColor(ci.Ops[2].Color, Palette.PlayLine, "the wave's line");
            }
            Assert.That(water[water.Count - 2], Is.EqualTo(new Vector2(w, h)), "down to the plate's foot");
            Assert.That(water[water.Count - 1], Is.EqualTo(new Vector2(0f, h)));
            var line = OpPoints(ci, ci.Ops[2]);
            Assert.That(ci.Ops[2].Kind, Is.EqualTo(PolyCanvas.OpKind.Polyline));
            Assert.That(ci.Ops[2].Width, Is.EqualTo(2f));
            Assert.That(line.Count, Is.EqualTo(water.Count - 2), "the line lies on the water's edge");
            Assert.That(line[0].x, Is.EqualTo(0f));
            Assert.That(line[line.Count - 1].x, Is.EqualTo(w).Within(1e-3f));
            float level = h * (1f - (float)UiKit.HERO_WATER);
            for (int i = 0; i < line.Count; i++)
            {
                Assert.That(line[i], Is.EqualTo(water[i]));
                Assert.That(line[i].y, Is.InRange(level - h * 0.036f, level + h * 0.036f), "about a fifth of the height from the foot");
            }
            var outline = OpPoints(ci, ci.Ops[3]);
            Assert.That(outline.Count, Is.EqualTo(6), "round the plate, closed");
            Assert.That(outline[5], Is.EqualTo(outline[0]));
        }

        [Test]
        public void TheWaterWandersAndStandsStillOnADisabledButton()
        {
            var b = new UiButton { HeroStyle = "primary", T0 = 0.0 };
            var ci = new PolyCanvas();
            List<Vector2> At(long ms)
            {
                clock.Ms = ms;
                ci.Clear();
                UiKit.DrawHero(b, ci, new Vector2(330f, 78f));
                return OpPoints(ci, ci.Ops[2]);
            }
            var first = At(0);
            Assert.That(At(1500), Is.Not.EqualTo(first), "a quarter of a wave further");
            AssertPoints(At((long)(UiKit.HERO_WAVE_S * 1000.0)), first, "one wave further it looks the same");
            b.Disabled = true;
            first = At(0);
            AssertPoints(At(1500), first, "disabled: it stands");
            b.Disabled = false;
            b.HeroStyle = "waiting";
            first = At(0);
            AssertPoints(At(1500), first, "PLAY asleep: it stands");
        }

        [Test]
        public void DrawingTheBigButtonAllocatesNothing()
        {
            var b = new UiButton { HeroStyle = "primary", T0 = 0.0 };
            var ci = new PolyCanvas();
            QuietFrame.AllocatesNothing(() =>
            {
                ci.Clear();
                UiKit.DrawHero(b, ci, new Vector2(330f, 78f));
            }, "START, drawn every frame");
        }

        /// <summary>A big button's caption reads on its plate in every state: ink on teal and cream, cream on a dark plate and on
        /// the darker teal of a disabled button.</summary>
        [Test]
        public void TheBigButtonsCaptionFollowsItsPlate()
        {
            using var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Color Caption(UiButton b) => ((UnityEngine.UIElements.Label)UiKit.Child(b, "Caption")).style.color.value;
            var teal = UiKit.HeroButton("PLAY");
            AssertColor(Caption(teal), UiKit.INK, "teal");
            teal.Disabled = true;
            AssertColor(Caption(teal), UiKit.TEXT, "teal, disabled");
            Assert.That(PaletteTests.Contrast(UiKit.TEXT, UiColor.Darkened(UiKit.ACCENT, 0.35f)), Is.GreaterThanOrEqualTo(4.5));
            teal.Disabled = false;
            AssertColor(Caption(teal), UiKit.INK, "teal again");
            var cream = UiKit.HeroButton("PLAY AGAIN", 36, new Vector2(260f, 70f), "light");
            cream.Disabled = true;
            AssertColor(Caption(cream), UiKit.INK, "cream, disabled");
            Assert.That(PaletteTests.Contrast(UiKit.INK, UiColor.Darkened(UiKit.LIGHT, 0.35f)), Is.GreaterThanOrEqualTo(4.5));
            AssertColor(Caption(UiKit.HeroButton("CANCEL", 30, new Vector2(220f, 64f), "dark")), UiKit.TEXT, "dark");
            var asleep = UiKit.HeroButton("MATCHING", 36, new Vector2(180f, 88f), "waiting");
            AssertColor(Caption(asleep), Palette.WaitText, "asleep");
            asleep.Disabled = true;
            AssertColor(Caption(asleep), Palette.WaitText, "asleep, disabled");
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
