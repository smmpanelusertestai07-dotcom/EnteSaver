// The big map's places on the small map (UI.Hud/BayMiniPlaces.cs): a dry one is not drawn, a told one is framed and goes bright and
// dim at the end, a flooded one is green water with a pale edge, one outside the window is a drop at the frame, and from one's own
// told place a dashed line leads to the nearest dry one. The small map of a hall shows none of it.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class BayMiniPlacesTests
    {
        const float SIDE = 200f;
        static readonly Rect BIG = new Rect(-200f, -200f, 400f, 400f), HALL = new Rect(-27.6f, -15.6f, 55.2f, 31.2f);

        HUD hud;
        HudMinimap map;
        FakeArena arena;
        Nine places;

        /// Nine places of 84 m in rows of three, 100 m apart: 0 in the north-west, 4 round the player.
        sealed class Nine : IMapPlaces
        {
            public readonly double[] Comes = Enumerable.Repeat(-1.0, 9).ToArray();
            public readonly bool[] Wet = new bool[9];
            public Vector2? Mark => null;
            public int Count => 9;
            public int Yours { get; set; } = 4;
            public double Told(int i) => Comes[i];
            public bool Broken(int i) => Wet[i];
            public static Vector2 Middle(int i) => new Vector2(i % 3 - 1, i / 3 - 1) * 100f;
            public void Corners(int i, Vector2[] four)
            {
                for (int c = 0; c < 4; c++)
                    four[c] = Middle(i) + new Vector2(c == 0 || c == 3 ? -42f : 42f, c < 2 ? -42f : 42f);
            }
        }

        sealed class PlainFont : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        [SetUp]
        public void SetUp()
        {
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, 720f);
            hud.Game = new GameState(new NoFiles(), null, null, null);
            hud.ReloadLayout();
            arena = new FakeArena { MapRectNow = BIG, ZoneRadiusNow = 999f };
            hud.Bind(new FakeKitControls { FighterNow = new FakeTeamFighter { Name = "P1", Me = true } }, arena);
            map = new HudMinimap();
            map.Bind(hud, arena);
            map.Place(new Rect(0f, 0f, SIDE, SIDE), 1.0);
            map.Places = places = new Nine();
        }

        [TearDown]
        public void TearDown()
        {
            map.Dispose();
            Object.DestroyImmediate(hud.gameObject);
        }

        List<CanvasCall> Picture()
        {
            var ci = new RecordingCanvas(new PlainFont());
            map.DrawOn(ci);
            return ci.Calls;
        }

        static bool Tone(CanvasCall c, Color col) => c["color"] is Color was && Mathf.Abs(was.r - col.r) + Mathf.Abs(was.g - col.g) + Mathf.Abs(was.b - col.b) < 0.01f;
        static List<CanvasCall> Of(List<CanvasCall> calls, string op, Color col) => calls.Where(c => c.Op == op && Tone(c, col)).ToList();
        static readonly Color Marigold = new Color32(0xF0, 0xA2, 0x1C, 255), Cream = new Color32(0xF3, 0xEB, 0xD8, 255);

        [Test]
        public void AMapThatIsDryShowsNoPlace()
        {
            map.Places = null;
            int without = Picture().Count;
            map.Places = places;
            Assert.That(Picture().Count, Is.EqualTo(without));
        }

        [Test]
        public void AToldPlaceIsFramedAndItsFrameGoesBrightAndDimInItsLastTenSeconds()
        {
            places.Comes[4] = 30.0;
            List<CanvasCall> calls = Picture();
            List<CanvasCall> frame = Of(calls, "draw_polyline", Marigold), ground = Of(calls, "draw_colored_polygon", Marigold);
            Assert.That((frame.Count, ground.Count), Is.EqualTo((1, 1)));
            Assert.That((float)frame[0]["width"], Is.EqualTo(3f));
            Assert.That(((Color)frame[0]["color"]).a, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(((Color)ground[0]["color"]).a, Is.EqualTo(0.16f).Within(1e-3f));
            Transform2D xf = HudMinimap.ViewXform(Vector2.zero, hud.Player.AimYaw, SIDE, BIG, true);
            var line = (IReadOnlyList<Vector2>)frame[0]["points"];
            Assert.That(line.Count, Is.EqualTo(5));
            Assert.That(Vector2.Distance(line[0], xf.Xform(new Vector2(-42f, -42f))), Is.LessThan(0.01f), "it lies where the place lies");
            var seen = new List<float>();
            for (int i = 0; i < 16; i++)
            {
                places.Comes[4] = 9.99 - i * 0.125;
                seen.Add(((Color)Of(Picture(), "draw_polyline", Marigold)[0]["color"]).a);
            }
            Assert.That(seen.Count(a => a > 0.99f), Is.EqualTo(8), "half of the time bright");
            Assert.That(seen.Count(a => Mathf.Abs(a - 0.45f) < 0.01f), Is.EqualTo(8), "and half dim");
            Assert.That(Enumerable.Range(1, seen.Count - 1).Count(i => seen[i] != seen[i - 1]), Is.InRange(7, 8), "twice a second");
        }

        [Test]
        public void AFloodedPlaceIsWaterWithAPaleEdge()
        {
            places.Wet[4] = true;
            List<CanvasCall> calls = Picture();
            CanvasCall water = Of(calls, "draw_colored_polygon", new Color32(0x3C, 0x5A, 0x5E, 255)).Single();
            Assert.That(((Color)water["color"]).a, Is.EqualTo(0.84f).Within(0.01f));
            Assert.That((float)Of(calls, "draw_polyline", Cream).Single()["width"], Is.EqualTo(2f));
            Assert.That(Of(calls, "draw_line", Cream), Is.Empty, "no way out of a place that has gone");
            Assert.That(Of(calls, "draw_polyline", Marigold), Is.Empty);
        }

        [Test]
        public void AToldPlaceOutsideTheWindowIsADropAtTheFrameTowardIt()
        {
            places.Comes[0] = 30.0;                          // (its near corner is 58 m off: just inside the window's 60 m, but not 14 px inside)
            List<CanvasCall> calls = Picture();
            Assert.That(Of(calls, "draw_polyline", Marigold), Is.Empty);
            CanvasCall drop = Of(calls, "draw_colored_polygon", Marigold).Single();
            var shape = (IReadOnlyList<Vector2>)drop["points"];
            var at = new Vector2(shape.Average(p => p.x), shape.Average(p => p.y));
            float high = shape.Max(p => p.y) - shape.Min(p => p.y);
            Assert.That(high, Is.InRange(8.5f, 12.5f), "about ten high");
            Transform2D xf = HudMinimap.ViewXform(Vector2.zero, hud.Player.AimYaw, SIDE, BIG, true);
            Vector2 mid = new Vector2(SIDE, SIDE) * 0.5f, way = xf.Xform(Nine.Middle(0)) - mid, off = at - mid;
            Assert.That(Vector2.Angle(way, off), Is.LessThan(3f), "toward the place");
            Assert.That(Mathf.Max(Mathf.Abs(off.x), Mathf.Abs(off.y)), Is.EqualTo(SIDE * 0.5f - 14f).Within(3f), "just inside the frame");
            places.Comes[0] = -1.0;
            places.Wet[0] = true;
            Assert.That(Of(Picture(), "draw_colored_polygon", Marigold), Is.Empty, "once it has gone nobody needs the drop");
        }

        [Test]
        public void FromOnesOwnToldPlaceADashedLineLeadsToTheNearestDryOne()
        {
            places.Comes[4] = 40.0;
            places.Wet[1] = places.Wet[3] = places.Wet[5] = true;      // (north, west and east have gone: the south is the nearest)
            List<CanvasCall> dashes = Of(Picture(), "draw_line", Cream);
            Assert.That(dashes.Count, Is.InRange(8, 40));
            Transform2D xf = HudMinimap.ViewXform(Vector2.zero, hud.Player.AimYaw, SIDE, BIG, true);
            Vector2 you = xf.Xform(Vector2.zero), way = xf.Xform(Nine.Middle(7)) - you;
            foreach (CanvasCall c in dashes)
            {
                Assert.That((float)c["width"], Is.EqualTo(2f));
                Assert.That(Vector2.Angle((Vector2)c["to"] - you, way), Is.LessThan(0.5f), "straight toward it");
            }
            places.Yours = 7;
            Assert.That(Of(Picture(), "draw_line", Cream), Is.Empty, "his own place is quiet");
            places.Yours = 4;
            for (int i = 0; i < 9; i++)
                places.Wet[i] = i != 4;
            Assert.That(Of(Picture(), "draw_line", Cream), Is.Empty, "no dry place is left");
        }

        [Test]
        public void AHallsSmallMapStaysAsItIs()
        {
            arena.MapRectNow = HALL;
            map.Places = null;
            int without = Picture().Count;
            map.Places = places;
            places.Comes[4] = 5.0;
            places.Wet[0] = true;
            Assert.That(Picture().Count, Is.EqualTo(without));
        }

        [Test]
        public void AFrameOfItAllocatesNothing()
        {
            var fonts = new UiFonts();
            var quiet = new CanvasSum(new FontMetrics(HudFonts.Of(fonts)));
            places.Comes[4] = 20.0;
            places.Comes[0] = 20.0;
            places.Wet[1] = places.Wet[3] = true;
            void Frame()
            {
                places.Comes[4] -= 1.0 / 60.0;
                quiet.Begin(new Vector2(SIDE, SIDE), 1f, 0);
                map.DrawOn(quiet);
            }
            for (int i = 0; i < 4; i++)
                Frame();
            QuietFrame.AllocatesNothing(Frame, "the small map with places that flood");
            fonts.Dispose();
        }
    }
}
