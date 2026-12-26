// The plan of a hall on the small map (HudMinimap.Adjust): over the hall's render, veiled, its covers in old cream with an edge of ink,
// the low small things darker; it reads at a glance, and lies where the covers stand. It is drawn into the picture once.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class HudMinimapPlanTests
    {
        const int K = 10;                                       // px a metre
        static readonly Rect HALL = new Rect(-20f, -10f, 40f, 20f);
        static readonly Color32 Ink = new Color32(0x0E, 0x23, 0x29, 255), Cover = new Color32(0xCF, 0xC4, 0xAB, 255), Small = new Color32(0x8F, 0x80, 0x69, 255);

        /// The picture of a hall with a floor of one grey, made ready with `boxes`; its pixel at x, z of the hall.
        static System.Func<float, float, Color32> Hall(TextureFormat format, params Rect[] boxes)
        {
            var picture = new Texture2D(40 * K, 20 * K, format, false);
            picture.SetPixels32(Enumerable.Repeat(new Color32(120, 115, 105, 255), 800 * K * K).ToArray());
            HudMinimap.Adjust(picture, HALL, boxes);
            Color32[] px = picture.GetPixels32();
            Object.DestroyImmediate(picture);
            return (x, z) => px[Mathf.FloorToInt((HALL.yMax - z) * K) * 40 * K + Mathf.FloorToInt((x - HALL.xMin) * K)];      // (row 0 is the south)
        }

        static float Light(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        [Test]
        public void TheCoversStandOnTheHallsPictureAsAPlan([Values(TextureFormat.RGBA32, TextureFormat.RGB24)] TextureFormat format)
        {
            var container = new Rect(-18f, -8f, 6f, 2.4f);      // in the north-west
            var barrel = new Rect(10f, 5f, 0.6f, 0.6f);         // in the south-east
            System.Func<float, float, Color32> at = Hall(format, container, barrel), bare = Hall(format);
            Color32 floor = at(0f, 0f);
            Assert.That(floor, Is.EqualTo(bare(0f, 0f)));
            Assert.That(at(-15f, -6.8f), Is.EqualTo(HudMinimap.Over(Ink, Cover, 0.9f)), "the container");
            Assert.That(at(10.3f, 5.3f), Is.EqualTo(HudMinimap.Over(Ink, Small, 0.9f)), "the barrel is darker");
            Assert.That(at(-18.15f, -6.8f), Is.EqualTo(Ink), "its edge");
            Assert.That(at(-15f, -5.45f), Is.EqualTo(Ink));
            Assert.That(at(-18.6f, -6.8f), Is.EqualTo(floor), "and no wider than that");
            Assert.That(at(-15f, 6.8f), Is.EqualTo(floor), "north is not south");
            Assert.That(at(15f, -6.8f), Is.EqualTo(floor), "west is not east");
            Assert.That(Light(at(-15f, -6.8f)) - Light(floor), Is.GreaterThan(60f), "a cover is seen on the floor at a glance");
            Assert.That(Light(floor) - Light(Ink), Is.GreaterThan(50f));
        }

        [Test]
        public void CoversSideBySideAreOneShapeAndOneAtTheWallStaysInThePicture()
        {
            System.Func<float, float, Color32> at = Hall(TextureFormat.RGBA32, new Rect(-4f, -2f, 2.4f, 4f), new Rect(-1.6f, -2f, 2.4f, 4f), new Rect(17f, -12f, 5f, 4f));
            for (float x = -3.95f; x < 0.75f; x += 0.1f)
                Assert.That(Light(at(x, 0f)), Is.GreaterThan(150f), "no line between them, at " + x);
            Assert.That(at(19.9f, -9.9f), Is.EqualTo(HudMinimap.Over(Ink, Cover, 0.9f)));
        }

        [Test]
        public void AHallHasAGroundOfInkAndWallsInCreamAndABigMapKeepsItsOwn()
        {
            HUD hud = HUD.Create(null, new ScriptedTouchSource(), false);
            var map = new HudMinimap();
            try
            {
                hud.Size = new Vector2(1280f, 720f);
                hud.Game = new GameState(new NoFiles(), null, null, null);
                hud.ReloadLayout();
                var arena = new FakeArena { MapRectNow = HALL, ZoneRadiusNow = 999f, ObstaclesNow = new[] { new Rect(0f, 0f, 4f, 4f), new Rect(5f, 5f, 0.6f, 0.6f) } };
                hud.Bind(new FakeKitControls(), arena);
                map.Bind(hud, arena);
                map.Place(new Rect(0f, 0f, 200f, 200f), 1.0);
                List<CanvasCall> calls = Picture(map);
                Assert.That(Near((Color)calls[0]["color"], new Color(14f / 255f, 35f / 255f, 41f / 255f, 0.92f)), Is.True, "the ground");
                CanvasCall walls = calls.First(c => c.Op == "draw_polyline" && ((IReadOnlyList<Vector2>)c["points"]).Count == 5);
                Assert.That((float)walls["width"], Is.EqualTo(2.5f));
                Assert.That(Near((Color)walls["color"], new Color32(0xF3, 0xEB, 0xD8, 255)), Is.True);
                Assert.That(calls.Count(c => c.Op == "draw_rect" && Near((Color)c["color"], new Color(0xCF / 255f, 0xC4 / 255f, 0xAB / 255f, 0.9f))), Is.EqualTo(1), "before its picture is there the plan alone");
                arena.MapRectNow = new Rect(-200f, -200f, 400f, 400f);
                calls = Picture(map);
                walls = calls.First(c => c.Op == "draw_polyline" && ((IReadOnlyList<Vector2>)c["points"]).Count == 5);
                Assert.That((float)walls["width"], Is.EqualTo(1.6f));
                Assert.That(((Color)calls[0]["color"]).a, Is.EqualTo(0.76f).Within(1e-3f));
            }
            finally
            {
                map.Dispose();
                Object.DestroyImmediate(hud.gameObject);
            }
        }

        static bool Near(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a) < 0.01f;

        static List<CanvasCall> Picture(HudMinimap map)
        {
            var ci = new RecordingCanvas(new PlainFont());
            map.DrawOn(ci);
            return ci.Calls;
        }

        sealed class PlainFont : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }
    }
}
