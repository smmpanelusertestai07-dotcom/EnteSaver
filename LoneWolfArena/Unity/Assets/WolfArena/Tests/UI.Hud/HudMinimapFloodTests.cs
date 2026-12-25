// The flood on the small map (HudMinimap; Tools/ported_from/flood_ring.txt): muddy brown over the hall outside the zone's circle, a
// few little waves on it, one thin cream line as its edge, and nothing of it while the circle holds the whole hall. It costs
// a frame nothing new: no allocation, and a new picture no more often than the circle's edge moves by a pixel's part.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class HudMinimapFloodTests
    {
        const float SIDE = 220f;

        static readonly Rect HALL = new Rect(-27.6f, -15.6f, 55.2f, 31.2f);

        UiFonts fonts;
        HUD hud;
        HudMinimap map;
        FakeTeamArena arena;
        FakeKitControls player;

        sealed class PlainFont : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        [OneTimeSetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [OneTimeTearDown]
        public void FreeFonts() => fonts.Dispose();

        [SetUp]
        public void SetUp()
        {
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, 720f);
            hud.Game = new GameState(new NoFiles(), null, null, null);
            hud.ReloadLayout();
            arena = new FakeTeamArena { TeamSizeNow = 1, MapRectNow = HALL, ObstaclesNow = new[] { new Rect(-6.7f, -6.1f, 2.44f, 12.2f), new Rect(4.25f, -6.1f, 2.44f, 12.2f) } };
            var me = new FakeTeamFighter { Name = "P1", TeamNow = 0, Me = true };
            arena.Blue.Add(me);
            player = new FakeKitControls { FighterNow = me };
            hud.Bind(player, arena);
            map = new HudMinimap();
            map.Bind(hud, arena);
            map.Place(new Rect(1000f, 20f, SIDE, SIDE), 0.9);
        }

        [TearDown]
        public void TearDown()
        {
            map.Dispose();
            Object.DestroyImmediate(hud.gameObject);
        }

        static bool Painted(CanvasCall c, string op, Color col) => c.Op == op && Same((Color)c["color"], col);

        /// Twelve teal dashes round the place that stays dry, from ten seconds before the water moves until it is closed.
        [Test]
        public void TheLastDryPlaceIsRingedFromTenSecondsBeforeTheWaterMoves()
        {
            arena.GoalNow = new Vector3(6f, 0f, 3f);             // (Unity space: Godot's z is -3)
            arena.PhaseNow = 1;
            arena.ZoneNextNow = 12f;
            List<CanvasCall> Dashes() => Picture(0f, 0f, 20f).Where(c => Painted(c, "draw_arc", UiKit.ACCENT_LINE)).ToList();
            Assert.That(Dashes(), Is.Empty, "not yet");
            arena.ZoneNextNow = 9.9f;
            List<CanvasCall> ring = Dashes();
            Assert.That(ring.Count, Is.EqualTo(12));
            Transform2D xf = HudMinimap.ViewXform(Vector2.zero, hud.Player.AimYaw, SIDE, HALL, true);
            Assert.That(Vector2.Distance((Vector2)ring[0]["center"], xf.Xform(new Vector2(6f, -3f))), Is.LessThan(0.01f));
            Assert.That((float)ring[0]["radius"], Is.GreaterThanOrEqualTo(10.5f), "never smaller than an eye finds");
            arena.StageNow = 2;
            arena.ZoneStateNow = "shrinking";
            Assert.That(Dashes().Count, Is.EqualTo(12), "while it comes");
            arena.ZoneStateNow = "closed";
            Assert.That(Dashes(), Is.Empty, "the dry circle is it");
            arena.ZoneStateNow = "stationary";
            arena.StageNow = 1;
            arena.GoalNow = null;
            Assert.That(Dashes(), Is.Empty, "not known");
        }

        /// On a map of 400 m the window shows 120 m, and a mate outside it stands on its edge toward him, a little smaller.
        [Test]
        public void AMateOutsideTheWindowOfABigMapStandsOnItsEdge()
        {
            arena.MapRectNow = new Rect(-200f, -200f, 400f, 400f);
            var near = new FakeTeamFighter { Name = "P2", TeamNow = 0, At = new Vector3(20f, 0f, 0f) };
            var far = new FakeTeamFighter { Name = "P3", TeamNow = 0, At = new Vector3(0f, 0f, 150f) };
            arena.Blue.Add(near);
            arena.Blue.Add(far);
            arena.TeamSizeNow = 4;
            hud.Bind(player, arena);
            List<CanvasCall> calls = Picture(0f, 0f, 999f);
            CanvasCall Disc(int n) => calls.Last(c => Painted(c, "draw_circle", new Color(HudTeam.SlotColor(n).r, HudTeam.SlotColor(n).g, HudTeam.SlotColor(n).b)));
            Transform2D xf = HudMinimap.ViewXform(Vector2.zero, hud.Player.AimYaw, SIDE, arena.MapRectNow, true);
            Assert.That(Vector2.Distance((Vector2)Disc(2)["position"], xf.Xform(new Vector2(20f, 0f))), Is.LessThan(0.01f));
            Assert.That((float)Disc(2)["radius"], Is.EqualTo(9f));
            var edge = (Vector2)Disc(3)["position"];
            Vector2 off = edge - new Vector2(SIDE, SIDE) * 0.5f, way = xf.Xform(new Vector2(0f, -150f)) - new Vector2(SIDE, SIDE) * 0.5f;
            Assert.That(Mathf.Max(Mathf.Abs(off.x), Mathf.Abs(off.y)), Is.EqualTo(SIDE * 0.5f - 14f).Within(0.01f));
            Assert.That(Vector2.Angle(off, way), Is.LessThan(0.1f), "toward him");
            Assert.That((float)Disc(3)["radius"], Is.EqualTo(7.2f).Within(1e-3f));
            far.KnockedNow = true;
            calls = Picture(0f, 0f, 999f);
            Assert.That(calls.Exists(c => Painted(c, "draw_circle", UiKit.GOLD)), Is.True, "down: a cross on marigold");
        }

        List<CanvasCall> Picture(float x, float z, float radius)
        {
            arena.ZoneCenterNow = new Vector3(x, 0f, -z);         // (Godot's x and z)
            arena.ZoneRadiusNow = radius;
            var ci = new RecordingCanvas(new PlainFont());
            map.DrawOn(ci);
            return ci.Calls;
        }

        static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.01f;

        static List<IReadOnlyList<Vector2>> Water(List<CanvasCall> calls) => calls.Where(c => c.Op == "draw_colored_polygon" && Same((Color)c["color"], HudMinimap.MUD))
            .Select(c => (IReadOnlyList<Vector2>)c["points"]).ToList();

        static List<IReadOnlyList<Vector2>> Waves(List<CanvasCall> calls) => calls.Where(c => c.Op == "draw_polyline" && Same((Color)c["color"], HudMinimap.WAVE))
            .Select(c => (IReadOnlyList<Vector2>)c["points"]).ToList();

        static float Area(IReadOnlyList<Vector2> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++)
                a += p[i].x * p[(i + 1) % p.Count].y - p[(i + 1) % p.Count].x * p[i].y;
            return Mathf.Abs(a) * 0.5f;
        }

        // m2 of the hall outside the circle, counted in squares of 10 cm
        static float Outside(Vector2 middle, float radius)
        {
            int n = 0;
            for (float x = HALL.xMin + 0.05f; x < HALL.xMax; x += 0.1f)
                for (float z = HALL.yMin + 0.05f; z < HALL.yMax; z += 0.1f)
                    if ((new Vector2(x, z) - middle).sqrMagnitude > radius * radius)
                        n++;
            return n * 0.01f;
        }

        [Test]
        public void TheHallOutsideTheCircleIsMud_ToItsWallsAndNoFarther()
        {
            foreach ((float x, float z, float radius) in new[] { (0f, 0f, 24f), (3f, -4f, 14f), (-20f, 11f, 9f), (6f, 5f, 0.5f) })
            {
                var middle = new Vector2(x, z);
                List<IReadOnlyList<Vector2>> water = Water(Picture(x, z, radius));
                Assert.That(water.Sum(Area), Is.EqualTo(Outside(middle, radius)).Within(8f), "m2 outside a circle of " + radius + " m");
                foreach (Vector2 p in water.SelectMany(p => p))
                {
                    Assert.That(p.x > HALL.xMin - 0.01f && p.x < HALL.xMax + 0.01f && p.y > HALL.yMin - 0.01f && p.y < HALL.yMax + 0.01f, Is.True, p + ": in the hall");
                    Assert.That((p - middle).magnitude, Is.GreaterThan(radius - 0.12f), p + ": outside the circle");
                }
            }
        }

        [Test]
        public void ItsEdgeIsOneThinCreamLine()
        {
            List<CanvasCall> calls = Picture(3f, -4f, 14f);
            List<CanvasCall> arcs = calls.FindAll(c => c.Op == "draw_arc");
            Assert.That(arcs.Count, Is.EqualTo(1), "no second circle round it");
            var line = (Color)arcs[0]["color"];
            Assert.That(Same(line, HudMinimap.EDGE), Is.True);
            Assert.That(line.r > line.g && line.g > line.b, Is.True, "cream, not white and not blue");
            Assert.That((float)arcs[0]["width"], Is.LessThan(2f));
            Assert.That((float)arcs[0]["radius"], Is.EqualTo(14f * SIDE / HudMinimap.ViewM(HALL)).Within(0.3f), "the rule's circle");
            Color mud = HudMinimap.MUD;
            Assert.That(mud.r > mud.g && mud.g > mud.b * 1.3f, Is.True, "muddy, as the water in the hall");
        }

        [Test]
        public void AFewWavesLieOnTheWaterAndNoneOnABoxOrInTheCircle()
        {
            Transform2D xf = HudMinimap.ViewXform(Vector2.zero, hud.Player.AimYaw, SIDE, HALL, true), back = xf.AffineInverse();
            List<IReadOnlyList<Vector2>> waves = Waves(Picture(3f, -4f, 8f));
            Assert.That(waves.Count, Is.InRange(5, 12), "a few");
            foreach (IReadOnlyList<Vector2> wave in waves)
            {
                Assert.That(wave[wave.Count - 1].y, Is.EqualTo(wave[0].y).Within(0.01f), "level on the glass, however the map turns");
                foreach (Vector2 p in wave.Select(p => back.Xform(p)))
                {
                    Assert.That((p - new Vector2(3f, -4f)).magnitude, Is.GreaterThan(8f), "on the water");
                    Assert.That(HALL.Contains(p), Is.True, "in the hall: " + p);
                }
                foreach (Rect box in arena.ObstaclesNow)
                    Assert.That(box.Contains(back.Xform(wave[wave.Count / 2])), Is.False, "none stands on a box");
            }
            Assert.That(Waves(Picture(3f, -4f, 20f)).Count, Is.LessThan(waves.Count), "fewer while more of the hall is dry");
        }

        [Test]
        public void ADryHallHasNoneAndTheDummyNeitherLineNorWater()
        {
            List<CanvasCall> calls = Picture(0f, 0f, 36.8f);
            Assert.That(Water(calls).Count + Waves(calls).Count + calls.Count(c => c.Op == "draw_arc"), Is.Zero, "the first circle holds the whole hall");
            Assert.That(Picture(0f, 0f, 31.5f).Count(c => c.Op == "draw_arc"), Is.EqualTo(1), "its line, once a corner lies outside it");
            calls = Picture(0f, 0f, 999f);
            Assert.That(Water(calls).Count + Waves(calls).Count + calls.Count(c => c.Op == "draw_arc"), Is.Zero);
        }

        [Test]
        public void ACircleThatHardlyMovedGivesTheSamePicture()
        {
            string Shape(float radius) => string.Join(" ", Water(Picture(3f, -4f, radius)).SelectMany(p => p).Select(p => p.ToString("F4")));
            string was = Shape(14.01f);
            Assert.That(Shape(14.03f), Is.EqualTo(was), "2 cm: less than a tenth of a pixel, nothing to paint anew");
            Assert.That(Shape(14.3f), Is.Not.EqualTo(was));
        }

        /// What a new picture of it costs, in triangles: no more than the two circles did that stood here before it.
        [Test]
        public void ItIsNoMoreToPaintThanTheTwoCirclesItReplaces()
        {
            var glass = new GeometryCanvas(new FontMetrics(HudFonts.Of(fonts)));
            int Triangles(System.Action<ICanvas2D> picture)
            {
                glass.Clear();
                glass.Size = new Vector2(SIDE, SIDE);
                picture(glass);
                return glass.Geometry.IndexCount / 3;
            }
            arena.ZoneRadiusNow = 999f;
            int dry = Triangles(map.DrawOn), most = 0;
            for (float radius = 30f; radius > 0.5f; radius -= 1f)
            {
                arena.ZoneRadiusNow = radius;
                most = Mathf.Max(most, Triangles(map.DrawOn) - dry);
            }
            int circles = Triangles(ci =>
            {
                ci.DrawArc(Vector2.zero, 50f, 0f, Mathf.PI * 2f, 72, Color.white, 4f, true);
                ci.DrawArc(Vector2.zero, 50f, 0f, Mathf.PI * 2f, 72, Color.white, 1.6f, true);
            });
            TestContext.WriteLine("the flood on the small map: " + most + " triangles at the most, the two circles " + circles);
            Assert.That(most, Is.InRange(1, circles));
        }

        [Test]
        public void AFrameOfTheFloodThatClosesInAllocatesNothing()
        {
            var quiet = new CanvasSum(new FontMetrics(HudFonts.Of(fonts)));
            float radius = 20f;
            void Frame()
            {
                arena.ZoneRadiusNow = radius -= 0.05f;
                quiet.Begin(new Vector2(SIDE, SIDE), 1f, 0);
                map.DrawOn(quiet);
            }
            for (int i = 0; i < 4; i++)
                Frame();
            QuietFrame.AllocatesNothing(Frame, "the small map while the flood closes in");
        }
    }
}
