// EditMode tests of CoinsDraw (coins lane) = scripts/lobby_coins.gd's draw_coin, draw_shine and draw_glint (on main):
// the shine is its slanted band clipped to the coin's face, and the big wallet icons, drawn every frame while they
// shine, allocate nothing.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    public class CoinsDrawTests
    {
        /// An ICanvas2D that draws and keeps nothing (what a frame allocates is then the drawing code's own).
        sealed class QuietCanvas : ICanvas2D
        {
            public int Polygons;
            public Vector2 Size => new Vector2(88f, 88f);
            public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color) => Polygons++;
            public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors) { }
            public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color) { }
            public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color) { }
            public float StringWidth(string fontKind, string text, int fontSize) => 0f;
            public float FontAscent(string fontKind, int fontSize) => 0f;
            public float FontDescent(string fontKind, int fontSize) => 0f;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
        }

        [Test]
        public void TheShineIsTheBandOnTheCoinsFace()
        {
            var rec = new RecordingCanvas();
            var c = new Vector2(44f, 44f);
            const float r = 36f;
            CoinsDraw.DrawShine(rec, c, r, 0f);
            CoinsDraw.DrawShine(rec, c, r, 1f);
            Assert.That(rec.Calls, Is.Empty, "k 0 and 1: the band is beside the coin");
            CoinsDraw.DrawShine(rec, c, r, 0.5f);
            Assert.That(rec.Calls.Count, Is.EqualTo(1));
            CanvasCall call = rec.Calls[0];
            Assert.That(call.Op, Is.EqualTo("draw_colored_polygon"));
            Assert.That(((Color)call["color"]).a, Is.EqualTo(0.75f).Within(1e-5f), "sin(k PI) * 0.75");
            var pts = (Vector2[])call["points"];
            Assert.That(pts.Length, Is.GreaterThanOrEqualTo(4));
            float minX = float.MaxValue, maxX = float.MinValue;
            foreach (Vector2 q in pts)
            {
                Vector2 p = q - c;
                Assert.That(p.magnitude, Is.LessThanOrEqualTo(r * 0.86f + 1e-3f), "on the coin's face");
                // k 0.5: the band runs from (-0.25 r, -r) and (0.2 r, -r) at the top to (-0.65 r, r) and (-0.2 r, r)
                Assert.That(p.x, Is.GreaterThanOrEqualTo(-0.45f * r - 0.2f * p.y - 1e-3f), "right of the band's left edge");
                Assert.That(p.x, Is.LessThanOrEqualTo(-0.2f * p.y + 1e-3f), "left of its right edge");
                minX = Mathf.Min(minX, p.x);
                maxX = Mathf.Max(maxX, p.x);
            }
            Assert.That(maxX - minX, Is.GreaterThan(r * 0.6f), "(the band crosses the whole face)");
            // the same again: its buffers are reused, not grown
            rec.Clear();
            CoinsDraw.DrawShine(rec, c, r, 0.5f);
            Assert.That((Vector2[])rec.Calls[0]["points"], Is.EqualTo(pts));
        }

        [Test]
        public void TheShiningIconsAllocateNothing()
        {
            var ci = new QuietCanvas();
            var c = new Vector2(44f, 44f);
            Action frames = () =>
            {
                for (int i = 0; i <= 60; i++)
                {
                    float k = i / 60f;
                    CoinsDraw.DrawCoin(ci, c, 36f);
                    CoinsDraw.DrawShine(ci, c, 36f, k);
                    CoinsDraw.DrawGlint(ci, CoinsDraw.GemGlintAt(c, 38f), 22f, k);
                }
            };
            frames();
            int polygons = ci.Polygons;
            Assert.That(polygons, Is.GreaterThan(61 + 30), "the fangs, most of the shines, the glints' arms");
            Assert.That(() => frames(), Is.Not.AllocatingGCMemory(), "61 frames of the coin's shine and the gem's glint");
            Assert.That(ci.Polygons, Is.EqualTo(2 * polygons));
        }
    }
}
