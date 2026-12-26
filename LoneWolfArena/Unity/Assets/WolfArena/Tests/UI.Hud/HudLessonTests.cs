// EditMode tests of the led first round on the glass (HUD.Lesson.cs): each step says its one line under the score and rings the
// control that does it, after a while without progress a hand shows the move, a round lost says so, and no other match draws any of
// it; on every shape of a phone's screen the line stands clear of the score and of every button.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudLessonTests
    {
        static readonly Vector2[] Shapes = { new Vector2(960f, 720f), new Vector2(1280f, 720f), new Vector2(1600f, 720f), new Vector2(1607f, 720f) };
        static readonly LessonStep[] Steps = { LessonStep.Move, LessonStep.Look, LessonStep.Fire, LessonStep.Wall, LessonStep.Fight };

        /// A led round as the HUD reads it.
        sealed class LedArena : FakeArena, ILessonView
        {
            public LessonStep LessonStep { get; set; }
            public double LessonWait { get; set; }
            public int LessonSide { get; set; } = -1;
            public bool LessonAgain { get; set; }
        }

        /// A canvas that keeps nothing: what a frame of the drawing itself costs (a RecordingCanvas allocates its records).
        sealed class NullCanvas : ICanvas2D
        {
            public Vector2 Size { get; set; } = new Vector2(1280f, 720f);
            public void DrawRect(Rect rect, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawCircle(Vector2 center, float radius, Color color, bool filled = true, float width = -1f, bool antialiased = false) { }
            public void DrawArc(Vector2 center, float radius, float startAngle, float endAngle, int pointCount, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawLine(Vector2 from, Vector2 to, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawPolyline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawMultiline(IReadOnlyList<Vector2> points, Color color, float width = -1f, bool antialiased = false) { }
            public void DrawColoredPolygon(IReadOnlyList<Vector2> points, Color color) { }
            public void DrawPolygon(IReadOnlyList<Vector2> points, IReadOnlyList<Color> colors) { }
            public void DrawString(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, Color color) { }
            public void DrawStringOutline(string fontKind, Vector2 pos, string text, HAlign align, float width, int fontSize, int outlineSize, Color color) { }
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * (text?.Length ?? 0);
            public float FontAscent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float FontDescent(string fontKind, int fontSize) => 0.25f * fontSize;
            public void DrawTextureRect(Texture texture, Rect rect, Color modulate) { }
            public void DrawTextureRectRegion(Texture texture, Rect rect, Rect srcRect, Color modulate) { }
            public void DrawSetTransform(Vector2 position, float rotation, Vector2 scale) { }
            public void DrawSetTransform(Vector2 position, float rotation = 0f) { }
            public void DrawSetTransformMatrix(Transform2D transform) { }
            public void ResetTransform() { }
        }

        UiFonts fonts;
        HudFight fight;
        FightSide side;
        LedArena led;

        HUD Hud => side.Hud;

        [OneTimeSetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [OneTimeTearDown]
        public void FreeFonts() => fonts.Dispose();

        [TearDown]
        public void EndTheMatch()
        {
            fight?.Dispose();
            fight = null;
        }

        void Begin(LessonStep step = LessonStep.Move)
        {
            fight = new HudFight(fonts, false, 1);
            side = fight.Sides[0];
            led = new LedArena { LessonStep = step, BotNow = side.Enemy };
            led.FightersNow.AddRange(side.All);
            Hud.Bind(side.Player, led);
            Hud.Size = Shapes[1];
        }

        RecordingCanvas Picture()
        {
            var ci = new RecordingCanvas(HudRedrawTests.Canvases(Hud).Find(c => c.name == "Hud Over").Metrics) { Size = Hud.Size };
            Hud.DrawOn(ci);
            return ci;
        }

        static List<string> Words(RecordingCanvas ci) => ci.Calls.Where(c => c.Op == "draw_string").Select(c => (string)c["text"]).ToList();

        List<string> Lines() => Words(Picture()).Where(t => t == HUD.LESSON_AGAIN || t != "" && HUD.LESSON_LINES.Contains(t)).ToList();

        static bool Gold(object colour)
        {
            var c = (Color)colour;
            return Mathf.Abs(c.r - UiKit.GOLD.r) < 0.01f && Mathf.Abs(c.g - UiKit.GOLD.g) < 0.01f && Mathf.Abs(c.b - UiKit.GOLD.b) < 0.01f;
        }

        // The marigold ring round a control now, or null.
        Vector2? Ring()
        {
            var arcs = Picture().Calls.Where(c => c.Op == "draw_arc" && Gold(c["color"])).ToList();
            Assert.That(arcs.Count, Is.LessThanOrEqualTo(1), "one ring at most");
            return arcs.Count == 0 ? (Vector2?)null : (Vector2)arcs[0]["center"];
        }

        // Whether the hand is on the glass: its fingertip, a filled disc in cream of its size.
        bool Hand() => Picture().Calls.Any(c => c.Op == "draw_circle" && (bool)c["filled"] && Cream((Color)c["color"])
            && Mathf.Abs(Convert.ToSingle(c["radius"]) - 0.021f * 720f) < 0.5f);

        static bool Cream(Color c) => c.a > 0.05f && Mathf.Abs(c.r - 0xF3 / 255f) < 0.01f && Mathf.Abs(c.g - 0xEB / 255f) < 0.01f && Mathf.Abs(c.b - 0xD8 / 255f) < 0.01f;

        Vector2 CenterOf(string id)
        {
            GVec2 c = HudLayout.Center((GDict)Hud.Layout[id], new GVec2(Hud.Size.x, Hud.Size.y));
            return new Vector2(c.x, c.y);
        }

        // ------------------------------------------------------------------ the line

        [Test]
        public void EachStepSaysOneLineOfAtMostFourWords()
        {
            Begin();
            foreach (LessonStep step in Steps)
            {
                led.LessonStep = step;
                Assert.That(Lines(), Is.EqualTo(new[] { HUD.LESSON_LINES[(int)step] }), step.ToString());
                Assert.That(HUD.LESSON_LINES[(int)step].Split(' ').Length, Is.LessThanOrEqualTo(4));
            }
        }

        [Test]
        public void TheLineStandsInTheMiddleUnderTheScoreClearOfEveryButton([ValueSource(nameof(Shapes))] Vector2 shape)
        {
            Begin();
            Hud.Size = shape;
            foreach (LessonStep step in Steps)
            {
                led.LessonStep = step;
                Picture();
                Rect plate = Hud.LessonPlate;
                Assert.That(plate.width, Is.GreaterThan(100f), step.ToString());
                Assert.That(plate.center.x, Is.EqualTo(shape.x * 0.5f).Within(1f));
                Assert.That(plate.yMin, Is.GreaterThan(Hud.ScoreRect().yMax), "under the score");
                Assert.That(plate.yMax, Is.LessThan(shape.y * 0.32f), "over the crosshair");
                foreach (string id in HudLayout.ORDER)
                {
                    if (HudLayout.Kind(id) != "button" || !HUD.ButtonEnabled(id, side.Game))
                        continue;
                    Vector2 c = CenterOf(id);
                    float r = (float)HudLayout.Radius((GDict)Hud.Layout[id], new GVec2(shape.x, shape.y));
                    Assert.That(plate.Overlaps(new Rect(c.x - r, c.y - r, 2f * r, 2f * r)), Is.False, step + " over " + id);
                }
            }
        }

        [Test]
        public void TheFightsLineLeavesTheGlassToTheFight()
        {
            Begin(LessonStep.Fight);
            Assert.That(Lines(), Is.EqualTo(new[] { "BEAT THE BOT" }));
            led.LessonWait = HUD.LESSON_FIGHT_S + 0.1;
            Assert.That(Lines(), Is.Empty);
            Assert.That(Ring(), Is.Null);
            Assert.That(Hand(), Is.False, "nobody shows him how to fight");
        }

        [Test]
        public void WhoIsDownReadsThatItComesAgain()
        {
            Begin(LessonStep.Fight);
            led.LessonWait = 60.0;
            led.LessonAgain = true;
            Assert.That(Lines(), Is.EqualTo(new[] { HUD.LESSON_AGAIN }));
            Assert.That(Ring(), Is.Null);
        }

        // ------------------------------------------------------------------ the ring and the hand

        [Test]
        public void TheRingStandsRoundTheControlOfTheStep([ValueSource(nameof(Shapes))] Vector2 shape)
        {
            Begin();
            Hud.Size = shape;
            Assert.That((Ring().Value - CenterOf("joystick")).magnitude, Is.LessThan(1f));
            led.LessonStep = LessonStep.Fire;
            Assert.That((Ring().Value - CenterOf("fire_r")).magnitude, Is.LessThan(1f));
            led.LessonStep = LessonStep.Wall;
            Assert.That((Ring().Value - CenterOf("wall")).magnitude, Is.LessThan(1f));
            led.LessonStep = LessonStep.Look;
            Vector2 look = Ring().Value;
            Assert.That(look.x, Is.GreaterThan(shape.x * 0.5f), "one looks with the right thumb");
            foreach (string id in HudLayout.ORDER)
            {
                if (HudLayout.Kind(id) != "button" || !HUD.ButtonEnabled(id, side.Game))
                    continue;
                float r = (float)HudLayout.Radius((GDict)Hud.Layout[id], new GVec2(shape.x, shape.y));
                Assert.That((look - CenterOf(id)).magnitude, Is.GreaterThan(r + 0.055f * 720f), "the free glass, not " + id);
            }
        }

        [Test]
        public void AMovedButtonIsRingedWhereItIs()
        {
            Begin(LessonStep.Fire);
            var saved = new GDict { ["_v"] = (long)HudLayout.VERSION };
            foreach (var pair in Hud.Layout)
                if (pair.Value is GDict w)
                    saved[pair.Key] = w.Duplicate(true);
            var there = new Vector2(Hud.Size.x * 0.62f, Hud.Size.y * 0.45f);
            HudLayout.Place((GDict)saved["fire_r"], new GVec2(there.x, there.y), new GVec2(Hud.Size.x, Hud.Size.y));
            side.Game.HudLayout = saved;
            Hud.ReloadLayout();
            Vector2 now = CenterOf("fire_r");
            Assert.That((now - there).magnitude, Is.LessThan(2f));
            Assert.That((Ring().Value - now).magnitude, Is.LessThan(1f));
        }

        [Test]
        public void TheHandComesOnlyWhenNothingHasHappenedForAWhile()
        {
            Begin();
            foreach (LessonStep step in new[] { LessonStep.Move, LessonStep.Look, LessonStep.Fire, LessonStep.Wall })
            {
                led.LessonStep = step;
                led.LessonWait = HUD.LESSON_SLOW_S - 0.1;
                Assert.That(Hand(), Is.False, step + ": he is given time");
                led.LessonWait = HUD.LESSON_SLOW_S + HUD.LESSON_ROUND_S * 0.4;
                Assert.That(Hand(), Is.True, step.ToString());
                Assert.That(Lines(), Is.EqualTo(new[] { HUD.LESSON_LINES[(int)step] }), "the line stays");
                led.LessonWait = 0.2;
                Assert.That(Hand(), Is.False, step + ": he does it");
            }
        }

        // ------------------------------------------------------------------ everywhere else

        [Test]
        public void NoOtherMatchDrawsAnyOfIt()
        {
            Begin(LessonStep.None);
            Assert.That(Lines(), Is.Empty);
            Assert.That(Hud.LessonPlate.width, Is.Zero);
            Hud.Bind(side.Player, side.Arena);
            Assert.That(Lines(), Is.Empty);
            Assert.That(Ring(), Is.Null);
        }

        [Test]
        public void TheWonRoundLeavesTheGlassToItsLastPage()
        {
            Begin(LessonStep.Won);
            Assert.That(Lines(), Is.Empty);
            Assert.That(Ring(), Is.Null);
            Assert.That(Hand(), Is.False);
        }

        [Test]
        public void TheHintsOfOtherMatchesStayAway()
        {
            Begin();
            Hud.TipsTime = 0f;
            for (int i = 0; i < 10; i++)
                Hud.Process(0.05f);
            Hud.Size = Shapes[1];
            var hints = HUD.TIPS.SelectMany(t => new[] { t.Line, t.Line2 }).Where(t => t != "" && t != HUD.LESSON_LINES[(int)LessonStep.Fire]);
            Assert.That(Words(Picture()).Intersect(hints), Is.Empty);
        }

        [Test]
        public void DrawingItAllocatesNothing()
        {
            Begin(LessonStep.Look);
            led.LessonWait = HUD.LESSON_SLOW_S + 1.0;
            var canvas = new NullCanvas();
            void Frames(int n)
            {
                for (int i = 0; i < n; i++)
                {
                    Hud.Process(1f / 60f);
                    Hud.DrawOn(canvas);
                }
            }
            Frames(10);                 // (the first frames make each text once)
            Quiet(() => Frames(60));
        }

        // Measured as Tests/Game/QuietFrame.cs does it: another thread's allocation spoils a window now and then, never all of them.
        static void Quiet(TestDelegate frames)
        {
            var none = ((IResolveConstraint)Is.Not.AllocatingGCMemory()).Resolve();
            for (int i = 0; i < 10; i++)
                if (none.ApplyTo(frames).IsSuccess)
                    return;
            Assert.Fail("a frame of the led round's HUD allocates");
        }
    }
}
