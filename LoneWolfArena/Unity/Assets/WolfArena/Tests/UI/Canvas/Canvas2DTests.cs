// EditMode tests of Canvas2D (hud lane), the UI Toolkit backend of ICanvas2D, without a panel or a frame: the element as
// built and sized; a drawing (Rebuild: the Draw event, Godot's _draw) and what it hands to UI Toolkit (Paint into a
// recording sink, as MeshGenerationContext would get it): the meshes in Godot's order as UI Toolkit vertices, thin
// lines one device pixel wide, text on Godot's baseline at the panel's scale, aligned by the width it is drawn with,
// trimmed, moved by the canvas transform, outlined, shown as written; text sizes next to Godot's (Goldens/Hud
// hud_draw_helpers.json); and a frame that allocates nothing. Fonts: the ui lane's UiFonts (Resources/Fonts), which the
// canvas draws with HudDraw's faces (HudFonts: ui.gd's kinds and hud_draw.gd's "light").
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    public class Canvas2DTests
    {
        UiFonts fonts;

        [OneTimeSetUp]
        public void MakeFonts()
        {
            fonts = new UiFonts();
        }

        [OneTimeTearDown]
        public void FreeFonts()
        {
            fonts.Dispose();
        }

        /// What Canvas2D hands to UI Toolkit, in order.
        sealed class Sink : ICanvasSink
        {
            public readonly List<string> Order = new List<string>(64);
            public readonly List<(Texture texture, int start, int count, int indexStart, int indexCount)> Meshes =
                new List<(Texture, int, int, int, int)>(64);
            public readonly List<(string text, Vector2 position, float size, Color color, FontAsset font)> Texts =
                new List<(string, Vector2, float, Color, FontAsset)>(64);

            public void Mesh(CanvasGeometry geometry, in CanvasCommand command)
            {
                Order.Add("mesh");
                Meshes.Add((command.Texture, command.VertexStart, command.VertexCount, command.IndexStart, command.IndexCount));
            }

            public void Text(string text, Vector2 position, float fontSize, Color color, FontAsset font)
            {
                Order.Add("text");
                Texts.Add((text, position, fontSize, color, font));
            }

            public void Clear()
            {
                Order.Clear();
                Meshes.Clear();
                Texts.Clear();
            }
        }

        Canvas2D Make(Action<ICanvas2D> draw, float pixelsPerPoint = 1f)
        {
            var c = new Canvas2D(fonts) { Size = new Vector2(1280f, 720f), PixelsPerPoint = pixelsPerPoint };
            c.Draw += draw;
            return c;
        }

        static Sink Paint(Canvas2D c)
        {
            c.Rebuild();
            var sink = new Sink();
            c.Paint(sink);
            return sink;
        }

        float Ascent(string kind, float size, float pixelsPerPoint = 1f)
        {
            var font = fonts.FontAsset(kind);
            float effective = Mathf.Round(size * pixelsPerPoint) / pixelsPerPoint;
            return font.faceInfo.ascentLine * effective / font.faceInfo.pointSize * font.faceInfo.scale;
        }

        static string N(float f) => f.ToString("R", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------------------------ the element

        [Test]
        public void IsBuiltToFillItsParentWithoutTakingTouches()
        {
            var c = new Canvas2D(fonts);
            Assert.That(c.pickingMode, Is.EqualTo(PickingMode.Ignore));
            Assert.That(c.style.position.value, Is.EqualTo(Position.Absolute));
            Assert.That(c.style.left.value.value, Is.EqualTo(0f));
            Assert.That(c.style.top.value.value, Is.EqualTo(0f));
            Assert.That(c.style.right.value.value, Is.EqualTo(0f));
            Assert.That(c.style.bottom.value.value, Is.EqualTo(0f));
            Assert.That(c.generateVisualContent, Is.Not.Null);
            Assert.That(c.Fonts, Is.SameAs(fonts));
            Assert.That(c.PixelsPerPoint, Is.EqualTo(1f));
            var root = new VisualElement();
            root.Add(c);
            Assert.That(c.parent, Is.SameAs(root));
            Assert.That(c.childCount, Is.EqualTo(0));
        }

        [Test]
        public void DrawRunsAtEachRebuildOnAFreshCanvasOfItsSize()
        {
            int draws = 0;
            var seen = Vector2.zero;
            var c = Make(ci =>
            {
                draws++;
                seen = ci.Size;
                ci.DrawRect(new Rect(0f, 0f, ci.Size.x, 10f), Color.red);
                ci.DrawSetTransform(new Vector2(5f, 5f));     // left set: the next drawing starts without it
            });
            c.Size = new Vector2(1600f, 720f);
            c.Rebuild();
            Assert.That(draws, Is.EqualTo(1));
            Assert.That(seen, Is.EqualTo(new Vector2(1600f, 720f)));
            Assert.That(c.Geometry.VertexCount, Is.EqualTo(4));
            Assert.That(c.Geometry.MeshBounds(), Is.EqualTo(new Rect(0f, 0f, 1600f, 10f)));
            c.Size = new Vector2(1280f, 720f);
            c.Rebuild();
            Assert.That(draws, Is.EqualTo(2));
            Assert.That(seen, Is.EqualTo(new Vector2(1280f, 720f)));
            Assert.That(c.Geometry.VertexCount, Is.EqualTo(4));
            Assert.That(c.Geometry.MeshBounds(), Is.EqualTo(new Rect(0f, 0f, 1280f, 10f)));
        }

        [Test]
        public void PaintHandsTheDrawingToUiToolkitInGodotsOrder()
        {
            var tex = new Texture2D(4, 4);
            try
            {
                var c = Make(ci =>
                {
                    ci.DrawRect(new Rect(10f, 10f, 100f, 50f), Color.red);
                    ci.DrawCircle(new Vector2(200f, 200f), 30f, Color.green);
                    ci.DrawString("bold", new Vector2(10f, 300f), "FIRE", HAlign.Left, -1f, 20, Color.white);
                    ci.DrawTextureRect(tex, new Rect(300f, 300f, 64f, 64f), Color.white);
                    ci.DrawCircle(new Vector2(400f, 400f), 10f, Color.blue);
                });
                var sink = Paint(c);
                Assert.That(sink.Order, Is.EqualTo(new[] { "mesh", "text", "mesh", "mesh" }));
                // the rect (4 vertices, 2 triangles) and the disc (64 points and its centre) share one mesh
                Assert.That(sink.Meshes[0], Is.EqualTo(((Texture)null, 0, 4 + 65, 0, 6 + 192)));
                Assert.That(sink.Meshes[1], Is.EqualTo(((Texture)tex, 69, 4, 198, 6)));
                Assert.That(sink.Meshes[2], Is.EqualTo(((Texture)null, 73, 65, 204, 192)));
                Assert.That(sink.Texts[0].text, Is.EqualTo("FIRE"));
                Assert.That(sink.Texts[0].font, Is.SameAs(fonts.FontAsset("bold")));
                // a refused call (a polygon Godot cannot triangulate) hands nothing over
                LogAssert.Expect(LogType.Error, new Regex("triangulation failed"));
                var bad = Make(ci => ci.DrawColoredPolygon(new[] { Vector2.zero, Vector2.one }, Color.white));
                Assert.That(Paint(bad).Order, Is.Empty);
                Assert.That(bad.Errors, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void VerticesAreFlatUiToolkitVerticesTintedWithTheirColour()
        {
            var v = Canvas2D.ToVertex(new Vector2(1.5f, -2f), new Color(1f, 0.5f, 0.25f, 0.2f), new Vector2(0.25f, 1f));
            Assert.That(v.position, Is.EqualTo(new Vector3(1.5f, -2f, Vertex.nearZ)));
            Assert.That(v.tint, Is.EqualTo(new Color32(255, 128, 64, 51)));
            Assert.That(v.uv, Is.EqualTo(new Vector2(0.25f, 1f)));
        }

        [Test]
        public void ThinLinesAreOneDevicePixelWide()
        {
            foreach (float ppp in new[] { 1f, 2f, 2.625f })
            {
                var c = Make(ci => ci.DrawLine(new Vector2(0f, 10f), new Vector2(100f, 10f), Color.white), ppp);
                c.Rebuild();
                Assert.That(c.Geometry.MeshBounds().height, Is.EqualTo(1f / ppp).Within(1e-6f), "scale " + N(ppp));
            }
        }

        // ------------------------------------------------------------------------------------------- text

        [Test]
        public void TextSitsOnGodotsBaselineAtThePanelsScale()
        {
            var font = fonts.FontAsset("bold");
            foreach (float ppp in new[] { 1f, 1.5f, 1.75f, 2.625f })
            {
                var sink = Paint(Make(ci => ci.DrawString("bold", new Vector2(100f, 200f), "FIRE", HAlign.Left, -1f, 13, Color.white), ppp));
                Assert.That(sink.Texts.Count, Is.EqualTo(1));
                var t = sink.Texts[0];
                // DrawText draws at whole device pixels and scales back by the panel's scale
                Assert.That(t.size, Is.EqualTo(Mathf.Round(13f * ppp)), "scale " + N(ppp));
                Assert.That(t.font, Is.SameAs(font));
                Assert.That(t.color, Is.EqualTo(Color.white));
                // its top is the font's ascent above Godot's baseline
                Assert.That(t.position.x, Is.EqualTo(100f));
                Assert.That(t.position.y, Is.EqualTo(200f - Ascent("bold", 13f, ppp)).Within(1e-4f), "scale " + N(ppp));
                Assert.That(200f - t.position.y, Is.InRange(13f * 0.8f, 13f * 1.2f), "scale " + N(ppp));
            }
        }

        [Test]
        public void AlignedTextIsPlacedByItsWidthInWholePixels()
        {
            var c = Make(ci =>
            {
                ci.DrawString("bold", new Vector2(100f, 50f), "WOLF", HAlign.Center, 300f, 20, Color.white);
                ci.DrawString("bold", new Vector2(100f, 90f), "WOLF", HAlign.Right, 300f, 20, Color.white);
                ci.DrawString("bold", new Vector2(100f, 130f), "WOLF", HAlign.Left, 300f, 20, Color.white);
            });
            float w = c.Metrics.StringWidth("bold", "WOLF", 20);
            Assert.That(w, Is.InRange(30f, 70f));
            Assert.That(c.StringWidth("bold", "WOLF", 20), Is.EqualTo(w));
            var sink = Paint(c);
            Assert.That(sink.Texts[0].position.x, Is.EqualTo(100f + Mathf.Floor((300f - w) / 2f)));
            Assert.That(sink.Texts[1].position.x, Is.EqualTo(100f + 300f - w).Within(1e-4f));
            Assert.That(sink.Texts[2].position.x, Is.EqualTo(100f));
        }

        [Test]
        public void TooWideTextEndsInAnEllipsisInsideItsWidth()
        {
            const string name = "AVERYLONGPLAYERNAME";
            var c = Make(ci =>
            {
                ci.DrawString("bold", new Vector2(10f, 40f), name, HAlign.Left, 60f, 16, Color.white);
                ci.DrawString("bold", new Vector2(10f, 80f), name, HAlign.Center, 60f, 16, Color.white);
                ci.DrawString("bold", new Vector2(10f, 120f), name, HAlign.Right, 60f, 16, Color.white);
            });
            var sink = Paint(c);
            Assert.That(sink.Texts.Count, Is.EqualTo(3));
            string shown = sink.Texts[0].text;
            string ellipsis = shown.EndsWith(Canvas2D.ELLIPSIS, StringComparison.Ordinal) ? Canvas2D.ELLIPSIS : "...";
            Assert.That(shown, Does.EndWith(ellipsis));
            string kept = shown.Substring(0, shown.Length - ellipsis.Length);
            Assert.That(kept.Length, Is.InRange(1, name.Length - 1));
            Assert.That(name, Does.StartWith(kept));
            float w = c.Metrics.StringWidth("bold", shown, 16);
            Assert.That(w, Is.LessThanOrEqualTo(60f + 1e-3f));
            Assert.That(c.Metrics.StringWidth("bold", name.Substring(0, kept.Length + 1) + ellipsis, 16), Is.GreaterThan(60f));
            Assert.That(sink.Texts[1].text, Is.EqualTo(shown));
            Assert.That(sink.Texts[0].position.x, Is.EqualTo(10f));
            Assert.That(sink.Texts[1].position.x, Is.EqualTo(10f + Mathf.Floor((60f - w) / 2f)).Within(1e-3f));
            Assert.That(sink.Texts[2].position.x, Is.EqualTo(10f + 60f - w).Within(1e-3f));
        }

        [Test]
        public void TheCanvasTransformMovesAndScalesText()
        {
            var slant = new Transform2D(0f, Vector2.one, -0.22f, new Vector2(300f, 100f));     // hud_hits.gd's damage number
            var sink = Paint(Make(ci =>
            {
                ci.DrawSetTransform(new Vector2(10f, 20f), 0f, new Vector2(2f, 2f));
                ci.DrawString("bold", new Vector2(5f, 5f), "A", HAlign.Left, -1f, 10, Color.white);
                ci.DrawSetTransformMatrix(slant);
                ci.DrawString("number", new Vector2(-4f, 6f), "57", HAlign.Left, -1f, 30, Color.white);
                ci.ResetTransform();
                ci.DrawString("bold", new Vector2(5f, 5f), "B", HAlign.Left, -1f, 10, Color.white);
            }));
            Assert.That(sink.Texts.Count, Is.EqualTo(3));
            // a translation and a uniform scale: exact ((5, 5) -> (20, 30), size 10 -> 20)
            Assert.That(sink.Texts[0].size, Is.EqualTo(20f));
            Assert.That(sink.Texts[0].position.x, Is.EqualTo(20f));
            Assert.That(sink.Texts[0].position.y, Is.EqualTo(30f - Ascent("bold", 20f)).Within(1e-4f));
            // a skew: upright, the baseline's start through the transform, the size by its vertical scale (1 here)
            var p = slant.Xform(new Vector2(-4f, 6f));
            Assert.That(sink.Texts[1].size, Is.EqualTo(30f));
            Assert.That(sink.Texts[1].position.x, Is.EqualTo(p.x).Within(1e-4f));
            Assert.That(sink.Texts[1].position.y, Is.EqualTo(p.y - Ascent("number", 30f)).Within(1e-4f));
            Assert.That(sink.Texts[2].size, Is.EqualTo(10f));
            Assert.That(sink.Texts[2].position.x, Is.EqualTo(5f));
            Assert.That(sink.Texts[2].position.y, Is.EqualTo(5f - Ascent("bold", 10f)).Within(1e-4f));
        }

        [Test]
        public void AnOutlineIsTheTextCopiedAroundItself()
        {
            var edge = new Color(0f, 0f, 0f, 0.8f);
            var sink = Paint(Make(ci =>
            {
                // HudDraw.text's order: the outline, then the text over it
                ci.DrawStringOutline("bold", new Vector2(50f, 60f), "KILL", HAlign.Left, -1f, 24, 6, edge);
                ci.DrawString("bold", new Vector2(50f, 60f), "KILL", HAlign.Left, -1f, 24, Color.white);
                ci.DrawStringOutline("bold", new Vector2(50f, 90f), "NONE", HAlign.Left, -1f, 24, 0, edge);
            }));
            Assert.That(sink.Texts.Count, Is.EqualTo(Canvas2D.OUTLINE_STEPS + 1));
            var top = new Vector2(50f, 60f - Ascent("bold", 24f));
            var sum = Vector2.zero;
            for (int i = 0; i < Canvas2D.OUTLINE_STEPS; i++)
            {
                var t = sink.Texts[i];
                Assert.That(t.text, Is.EqualTo("KILL"));
                Assert.That(t.color, Is.EqualTo(edge));
                Assert.That(t.size, Is.EqualTo(24f));
                Assert.That(Vector2.Distance(t.position, top), Is.EqualTo(6f * Canvas2D.OUTLINE_RADIUS).Within(1e-4f));
                sum += t.position - top;
            }
            Assert.That(sum.magnitude, Is.LessThan(1e-4f));
            var fill = sink.Texts[Canvas2D.OUTLINE_STEPS];
            Assert.That(fill.color, Is.EqualTo(Color.white));
            Assert.That(Vector2.Distance(fill.position, top), Is.LessThan(1e-4f));
        }

        [Test]
        public void TheOutlineOfSmallLettersIsFourCopiesAsStrongAsTheEight([Values(false, true)] bool inFour)
        {
            var edge = new Color(0.1f, 0f, 0f, 0.7f);
            int[] sizes = { 10, 19, 20, 34 };
            var c = Make(ci =>
            {
                for (int i = 0; i < sizes.Length; i++)
                    ci.DrawStringOutline("bold", new Vector2(50f, 60f + 40f * i), "KILL", HAlign.Left, -1f, sizes[i], 3, edge);
                // (what counts is their size on the canvas)
                ci.DrawSetTransform(Vector2.zero, 0f, new Vector2(2f, 2f));
                ci.DrawStringOutline("bold", new Vector2(50f, 200f), "LARGE", HAlign.Left, -1f, 12, 3, edge);
            });
            Assert.That(c.SmallOutlinesInFour, Is.False, "off: the outline Godot's goldens were compared with");
            c.SmallOutlinesInFour = inFour;
            Sink sink = Paint(c);
            int at = 0;
            foreach (float size in new[] { 10f, 19f, 20f, 34f, 24f })
            {
                bool four = inFour && size < Canvas2D.SMALL_LETTERS;
                int copies = four ? 4 : Canvas2D.OUTLINE_STEPS;
                var middle = Vector2.zero;
                for (int i = 0; i < copies; i++)
                    middle += sink.Texts[at + i].position / copies;
                float reach = 3f * Canvas2D.OUTLINE_RADIUS * (size == 24f ? 2f : 1f) * (four ? Canvas2D.SMALL_OUTLINE_REACH : 1f);
                // (two copies of `edge` one over the other let this much through)
                float alpha = four ? 1f - (1f - edge.a) * (1f - edge.a) : edge.a;
                for (int i = 0; i < copies; i++)
                {
                    var t = sink.Texts[at + i];
                    Vector2 way = t.position - middle;
                    Assert.That(way.magnitude, Is.EqualTo(reach).Within(2e-4f));
                    if (four)
                        Assert.That(Mathf.Abs(way.x), Is.EqualTo(Mathf.Abs(way.y)).Within(2e-4f), "a corner");
                    Assert.That(t.color.a, Is.EqualTo(alpha).Within(1e-6f));
                    Assert.That(t.color.r, Is.EqualTo(edge.r));
                    Assert.That(t.size, Is.EqualTo(size));
                }
                at += copies;
            }
            Assert.That(sink.Texts.Count, Is.EqualTo(at));
        }

        [Test]
        public void ACanvasOfTheMatchHasAllThatMakesItsDrawingCheap()
        {
            int draws = 0;
            Canvas2D c = Canvas2D.ForMatch(fonts, "Gun", _ => draws++);
            Assert.That(c.name, Is.EqualTo("Gun"));
            Assert.That(c.Fonts, Is.SameAs(fonts));
            Assert.That(c.OnlyWhenChanged && c.RoundBySize && c.SmallOutlinesInFour, Is.True);
            c.Rebuild();
            Assert.That(draws, Is.EqualTo(1));
            var other = new Canvas2D(fonts);
            Assert.That(other.OnlyWhenChanged || other.RoundBySize || other.SmallOutlinesInFour, Is.False, "every other one as ever");
        }

        [Test]
        public void TextIsShownAsWritten()
        {
            const string plain = "Wolf_99 [x2]";
            Assert.That(Canvas2D.Escape(plain), Is.SameAs(plain));
            Assert.That(Canvas2D.Escape("<b>Wolf</b>"), Is.EqualTo("<noparse><</noparse>b>Wolf<noparse><</noparse>/b>"));
            Assert.That(Canvas2D.Escape("a\\nb\\"), Is.EqualTo("a\\\u200Bnb\\\u200B"));
            var sink = Paint(Make(ci => ci.DrawString("bold", new Vector2(0f, 40f), "<i>x", HAlign.Left, -1f, 16, Color.white)));
            Assert.That(sink.Texts[0].text, Is.EqualTo("<noparse><</noparse>i>x"));
        }

        [Test]
        public void WithoutFontsTextIsNotDrawnAndThatIsLoggedOnce()
        {
            var c = new Canvas2D(new NoFonts()) { Size = new Vector2(1280f, 720f) };
            c.Draw += ci =>
            {
                ci.DrawString("bold", new Vector2(0f, 40f), "A", HAlign.Center, 100f, 16, Color.white);
                ci.DrawString("bold", new Vector2(0f, 80f), "B", HAlign.Left, -1f, 16, Color.white);
            };
            LogAssert.Expect(LogType.Error, new Regex(@"canvas: no font for ""bold"": text is not drawn \(logged once\)"));
            var sink = Paint(c);
            Assert.That(sink.Texts, Is.Empty);
            Assert.That(c.StringWidth("bold", "A", 16), Is.EqualTo(0f));
            sink.Clear();
            c.Paint(sink);
            LogAssert.NoUnexpectedReceived();
        }

        sealed class NoFonts : IUiFonts
        {
            public Font Font(string kind = "bold") => null;
            public FontAsset FontAsset(string kind = "bold") => null;
            public FontStyle Style(string kind = "bold") => FontStyle.Normal;
        }

        /// The canvas draws HudDraw's faces: ui.gd's kinds from the fonts it was given, and hud_draw.gd's "light" (the
        /// number face's light cut, HudFonts) measured, centred and drawn from its own file.
        [Test]
        public void LightTextIsMeasuredAndDrawnInTheLightFace()
        {
            var light = new HudFonts(fonts).FontAsset(HudFonts.LIGHT);
            Assert.That(light.name, Is.EqualTo(HudFonts.LIGHT_FILE));
            var c = Make(ci => ci.DrawString(HudFonts.LIGHT, new Vector2(0f, 40f), "12:34", HAlign.Left, -1f, 30, Color.white), 2f);
            var sink = Paint(c);
            Assert.That(sink.Texts.Count, Is.EqualTo(1));
            Assert.That(sink.Texts[0].font, Is.SameAs(light));
            // measured as Godot measures: the drawn sizes up to whole pixels
            Assert.That(c.StringWidth(HudFonts.LIGHT, "12:34", 30), Is.EqualTo(FontMetrics.Whole(c.Metrics.Width(light, "12:34", 30))));
            Assert.That(c.FontAscent(HudFonts.LIGHT, 30), Is.EqualTo(FontMetrics.Whole(c.Metrics.Ascent(light, 30))));
            Assert.That(c.FontDescent(HudFonts.LIGHT, 30), Is.EqualTo(FontMetrics.Whole(c.Metrics.Descent(light, 30))));
            Assert.That(c.FontAscent(HudFonts.LIGHT, 30), Is.GreaterThan(0f));
            Assert.That(c.FontDescent(HudFonts.LIGHT, 30), Is.GreaterThan(0f));
            var number = fonts.FontAsset("number");
            Assert.That(c.FontAscent("number", 30), Is.EqualTo(FontMetrics.Whole(c.Metrics.Ascent(number, 30))));
            Assert.That(c.FontDescent("number", 30), Is.EqualTo(FontMetrics.Whole(c.Metrics.Descent(number, 30))));
            Assert.That(c.Metrics.Font(HudFonts.LIGHT), Is.SameAs(light));
            Assert.That(c.Metrics.Width(light, "12:34", 30), Is.Not.EqualTo(c.Metrics.Width(number, "12:34", 30)), "a face of its own");
            Assert.That(FontMetrics.Whole(12.0004f), Is.EqualTo(12f), "a float's error over a whole number");
            Assert.That(FontMetrics.Whole(12.01f), Is.EqualTo(13f));
            Assert.That(FontMetrics.Whole(0f), Is.EqualTo(0f));
            Assert.That(c.Fonts, Is.SameAs(fonts), "the fonts as given");
            Assert.That(new FontMetrics().Ascent("bold", 16), Is.EqualTo(0f), "no fonts: 0");
            Assert.That(new FontMetrics().Descent("bold", 16), Is.EqualTo(0f), "no fonts: 0");
        }

        // ----------------------------------------------------------------------------------- next to Godot

        /// The sizes HudDraw lays text out with (ITextMetrics: the fonts' own advances and ascent and descent lines,
        /// as TextCore lays text out, up to whole pixels) next to Godot's (FreeType's grid-fitted metrics, a shaped
        /// line's size rounded up), for ui.gd's four font files and hud_draw.gd's light face (HudFonts) at Godot's 16
        /// sizes: ascents and descents Godot's to the pixel; widths whole pixels within 1 px of Godot's, but for the
        /// title face's kerned pairs (Godot's HarfBuzz applies its "kern" pairs, the sums leave them out): its
        /// "Eliminated" comes out up to 3 px wider, at 6 of the sizes.
        [Test]
        public void TextSizesAreGodotsToThePixel()
        {
            var golden = (Dictionary<string, object>)CanvasGolden.Load("Hud", "hud_draw_helpers.json");
            var byKind = (Dictionary<string, object>)golden["font_metrics"];
            var metrics = new FontMetrics(new HudFonts(fonts));
            int widths = 0, sizes = 0, overOne = 0;
            float worstWidth = 0f;
            string worstAt = "";
            foreach (var kind in new[] { "bold", "semi", "title", "number", "light" })
            {
                foreach (var sizeEntry in (Dictionary<string, object>)byKind[kind])
                {
                    int size = int.Parse(sizeEntry.Key, NumberStyles.Integer, CultureInfo.InvariantCulture);
                    var m = (Dictionary<string, object>)sizeEntry.Value;
                    string at = kind + " " + sizeEntry.Key;
                    Assert.That(metrics.Ascent(kind, size), Is.EqualTo(CanvasGolden.F(m["ascent"])), at + " ascent");
                    Assert.That(metrics.Descent(kind, size), Is.EqualTo(CanvasGolden.F(m["descent"])), at + " descent");
                    sizes++;
                    foreach (var w in (Dictionary<string, object>)m["widths"])
                    {
                        float godot = CanvasGolden.F(w.Value);
                        float ours = metrics.StringWidth(kind, w.Key, size);
                        string what = at + " \"" + w.Key + "\": " + N(ours) + " (Godot " + N(godot) + ")";
                        Assert.That(ours, Is.EqualTo(Mathf.Round(ours)), what + ": a whole pixel");
                        float off = Mathf.Abs(ours - godot);
                        bool kerned = kind == "title" && w.Key == "Eliminated";
                        Assert.That(off, Is.LessThanOrEqualTo(kerned ? 3f : 1f), what);
                        if (off > 1f)
                            overOne++;
                        if (off > worstWidth)
                        {
                            worstWidth = off;
                            worstAt = what;
                        }
                        widths++;
                    }
                }
            }
            Assert.That(widths, Is.EqualTo(5 * 16 * 17));
            Assert.That(sizes, Is.EqualTo(5 * 16));
            Assert.That(overOne, Is.LessThanOrEqualTo(6), "widths more than 1 px off Godot's");
            TestContext.Out.WriteLine("text sizes next to Godot's: " + widths.ToString(CultureInfo.InvariantCulture) + " widths, "
                + overOne.ToString(CultureInfo.InvariantCulture) + " more than 1 px off, worst " + N(worstWidth) + " px (" + worstAt + "); "
                + sizes.ToString(CultureInfo.InvariantCulture) + " ascents and descents, Godot's");
        }

        // ------------------------------------------------------------------------------------------ speed

        [Test]
        public void AFrameAllocatesNothing([Values(false, true)] bool ofTheMatch)
        {
            var tex = new Texture2D(2, 2);
            try
            {
                var pts = new[] { new Vector2(0f, 0f), new Vector2(40f, 0f), new Vector2(20f, 30f) };
                var c = Make(ci =>
                {
                    for (int i = 0; i < 12; i++)
                    {
                        var at = new Vector2(80f + 90f * i, 600f);
                        ci.DrawCircle(at, 36f, new Color(0f, 0f, 0f, 0.4f), true, -1f, true);
                        ci.DrawArc(at, 40f, 0f, Mathf.PI * 2f, 72, Color.white, 3f, true);
                        ci.DrawTextureRect(tex, new Rect(at.x - 16f, at.y - 16f, 32f, 32f), Color.white);
                    }
                    ci.DrawColoredPolygon(pts, Color.red);
                    for (int i = 0; i < 30; i++)
                    {
                        ci.DrawStringOutline("bold", new Vector2(20f, 20f + 20f * i), "KILLS 12", HAlign.Left, -1f, 16, 3, Color.black);
                        ci.DrawString("bold", new Vector2(20f, 20f + 20f * i), "KILLS 12", HAlign.Center, 200f, 16, Color.white);
                    }
                }, 2.625f);
                c.OnlyWhenChanged = c.RoundBySize = c.SmallOutlinesInFour = ofTheMatch;
                var sink = new Sink();
                c.Rebuild();
                c.Paint(sink);
                int texts = sink.Texts.Count, meshes = sink.Meshes.Count;
                Assert.That(texts, Is.EqualTo(30 * ((ofTheMatch ? 4 : Canvas2D.OUTLINE_STEPS) + 1)));
                QuietFrame.AllocatesNothing(() =>
                {
                    sink.Clear();
                    c.Rebuild();
                    c.Paint(sink);
                }, "a frame drawn and painted");
                Assert.That(sink.Texts.Count, Is.EqualTo(texts));
                Assert.That(sink.Meshes.Count, Is.EqualTo(meshes));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }
    }
}
