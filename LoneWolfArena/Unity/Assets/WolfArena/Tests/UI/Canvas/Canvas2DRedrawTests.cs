// EditMode tests of when a Canvas2D is painted again (hud lane). Off (every canvas outside a match): at each QueueRedraw, as
// Godot's queue_redraw. With OnlyWhenChanged (the match's canvases, which ask in every frame): only when the drawing is another
// one than the one on the glass; and whatever else could leave an old picture standing (the drawing changed between the
// question and the painting, a repaint UI Toolkit started by itself, another size, scale, font or picture, a handler that
// faults) ends in a repaint. Outside play mode a canvas is asked at once (RedrawPhase); where the question stands in a frame of
// the game is checked on the player loop itself.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.TextCore.Text;

namespace WolfArena.UI.Tests
{
    public class Canvas2DRedrawTests
    {
        UiFonts fonts;

        [OneTimeSetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [OneTimeTearDown]
        public void FreeFonts() => fonts.Dispose();

        string shown = "30";
        int runs;

        void DrawRounds(ICanvas2D ci)
        {
            runs++;
            HudDraw.Disk(ci, new Vector2(100f, 100f), 40.0, HudDraw.BTN_BG);
            HudDraw.Text(ci, shown, new Vector2(100f, 100f), 20, Color.white, 1, 2, "number");
        }

        Canvas2D Make(bool onlyWhenChanged = true, Action<ICanvas2D> draw = null)
        {
            shown = "30";
            runs = 0;
            var c = new Canvas2D(fonts) { Size = new Vector2(1280f, 720f), OnlyWhenChanged = onlyWhenChanged };
            c.Draw += draw ?? DrawRounds;
            return c;
        }

        /// Asked for a redraw: whether a repaint is due now.
        static bool Asks(Canvas2D c)
        {
            c.QueueRedraw();
            return c.RepaintDue;
        }

        [Test]
        public void OffEveryQueueRedrawIsARepaint()
        {
            Assert.That(new Canvas2D(fonts).OnlyWhenChanged, Is.False, "off unless the owner turns it on");
            Canvas2D c = Make(false);
            for (int i = 1; i <= 3; i++)
            {
                Assert.That(Asks(c), Is.True);
                Assert.That(runs, Is.EqualTo(i - 1), "the handlers run at the repaint alone");
                c.Rebuild();
                Assert.That(c.RepaintDue, Is.False);
                Assert.That(runs, Is.EqualTo(i));
                Assert.That(c.Paints, Is.EqualTo(i));
            }
        }

        [Test]
        public void TheSameDrawingIsNotPaintedAgain()
        {
            Canvas2D c = Make();
            Assert.That(Asks(c), Is.True, "never painted");
            c.Rebuild();
            for (int i = 0; i < 5; i++)
                Assert.That(Asks(c), Is.False, "nothing changed");
            Assert.That(c.Paints, Is.EqualTo(1));
            shown = "29";
            Assert.That(Asks(c), Is.True, "a round fired");
            Assert.That(Asks(c), Is.True, "still due");
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
            shown = "30";
            Assert.That(Asks(c), Is.True, "back to what stood there before");
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
            Assert.That(c.Paints, Is.EqualTo(3));
        }

        [Test]
        public void WhatWasPaintedCountsNotWhatWasAsked()
        {
            Canvas2D c = Make();
            c.Rebuild();
            shown = "29";
            Assert.That(Asks(c), Is.True);
            shown = "28";                       // (a clock that ran on between the question and the painting)
            c.Rebuild();
            Assert.That(Asks(c), Is.False, "28 is on the glass");
            shown = "29";
            Assert.That(Asks(c), Is.True);
        }

        [Test]
        public void ARepaintNobodyAskedForIsKnownToo()
        {
            Canvas2D c = Make();
            c.Rebuild();
            shown = "29";
            c.Rebuild();                        // (UI Toolkit's own: the element's size, its place in the panel, its style)
            Assert.That(Asks(c), Is.False, "29 is on the glass");
        }

        [Test]
        public void AnotherSizeScaleOrFontIsPaintedAgain()
        {
            Canvas2D c = Make();
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
            c.Size = new Vector2(1600f, 720f);
            Assert.That(Asks(c), Is.True, "its size");
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
            c.PixelsPerPoint = 1.5f;
            Assert.That(Asks(c), Is.True, "its scale");
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
            c.Fonts = fonts;
            Assert.That(Asks(c), Is.True, "fonts given again");
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
        }

        [Test]
        public void InAnotherPanelItIsPaintedAgain()
        {
            using (var one = new GodotWindow(fonts))
            using (var other = new GodotWindow(fonts))
            {
                Canvas2D c = Make();
                one.Show(c);
                c.Rebuild();
                Assert.That(Asks(c), Is.False);
                Vector2 size = c.Size;
                other.Show(c);
                Assert.That(Asks(c), Is.True, "nothing of it is on the other one");
                c.Rebuild();
                Assert.That(Asks(c), Is.False);
                Assert.That(c.Size, Is.EqualTo(size), "as big there: only the panel is another one");
            }
        }

        [Test]
        public void APictureThatCameLaterOrChangedIsPaintedAgain()
        {
            Texture2D icon = null;
            Canvas2D c = Make(true, ci => HudDraw.Icon(ci, icon, new Vector2(50f, 50f), new Vector2(20f, 20f), Color.white));
            try
            {
                c.Rebuild();
                Assert.That(Asks(c), Is.False, "none yet, and nothing is drawn");
                icon = new Texture2D(8, 8);
                Assert.That(Asks(c), Is.True, "loaded");
                c.Rebuild();
                Assert.That(Asks(c), Is.False);
                icon.SetPixel(0, 0, Color.red);
                icon.Apply();
                Assert.That(Asks(c), Is.True, "other pixels in it");
                c.Rebuild();
                Assert.That(Asks(c), Is.False);
                UnityEngine.Object.DestroyImmediate(icon);
                Assert.That(Asks(c), Is.True, "gone");
            }
            finally
            {
                if (icon != null)
                    UnityEngine.Object.DestroyImmediate(icon);
            }
        }

        [Test]
        public void RepaintIsMadeWhateverIsOnTheGlass()
        {
            Canvas2D c = Make();
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
            c.Repaint();
            Assert.That(c.RepaintDue, Is.True);
        }

        [Test]
        public void TurnedOnLaterItIsPaintedOnceAndThenKnown()
        {
            Canvas2D c = Make(false);
            c.Rebuild();
            c.OnlyWhenChanged = true;
            Assert.That(Asks(c), Is.True, "what the paint before drew was not added up");
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
            c.OnlyWhenChanged = false;
            Assert.That(Asks(c), Is.True);
            c.Rebuild();
            c.OnlyWhenChanged = true;
            Assert.That(Asks(c), Is.True);
        }

        [Test]
        public void AHandlerThatFaultsIsPaintedWhereTheFaultIsReported()
        {
            bool faults = false;
            Canvas2D c = Make(true, ci =>
            {
                ci.DrawRect(new Rect(0f, 0f, 10f, 10f), Color.red);
                if (faults)
                    throw new InvalidOperationException("a handler of the test");
            });
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
            faults = true;
            Assert.That(() => c.QueueRedraw(), Throws.Nothing, "the question");
            Assert.That(c.RepaintDue, Is.True);
            Assert.That(() => c.Rebuild(), Throws.InvalidOperationException, "the painting, which UI Toolkit runs and reports");
            Assert.That(Asks(c), Is.True, "what is on the glass is not known: asked again in every frame");
            faults = false;
            Assert.That(Asks(c), Is.True);
            c.Rebuild();
            Assert.That(Asks(c), Is.False);
        }

        [Test]
        public void ADrawingThatAsksForItselfAsksForNothing()
        {
            Canvas2D c = null;
            int draws = 0;
            c = Make(true, ci =>
            {
                draws++;
                ci.DrawRect(new Rect(0f, 0f, 10f, 10f), Color.red);
                c.QueueRedraw();
            });
            c.Rebuild();
            Assert.That(draws, Is.EqualTo(1));
            Assert.That(c.RepaintDue, Is.False);
            Assert.That(Asks(c), Is.False);
            Assert.That(draws, Is.EqualTo(2), "asked once, not without end");
        }

        // ------------------------------------------------------------------------- the painting itself is what it was

        sealed class Sink : ICanvasSink
        {
            public readonly List<string> Said = new List<string>();

            static string N(float f) => BitConverter.SingleToInt32Bits(f).ToString("x8", System.Globalization.CultureInfo.InvariantCulture);

            public void Mesh(CanvasGeometry g, in CanvasCommand c)
            {
                Said.Add("mesh of " + (c.Texture != null ? c.Texture.name : "colours"));
                for (int v = c.VertexStart; v < c.VertexStart + c.VertexCount; v++)
                    Said.Add(N(g.Positions[v].x) + N(g.Positions[v].y) + N(g.Colors[v].r) + N(g.Colors[v].g) + N(g.Colors[v].b) + N(g.Colors[v].a)
                        + N(g.Uvs[v].x) + N(g.Uvs[v].y));
                for (int i = c.IndexStart; i < c.IndexStart + c.IndexCount; i++)
                    Said.Add(g.Indices[i].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            public void Text(string text, Vector2 position, float fontSize, Color color, FontAsset font)
                => Said.Add(text + N(position.x) + N(position.y) + N(fontSize) + N(color.r) + N(color.g) + N(color.b) + N(color.a) + font.name);
        }

        static List<string> Painted(Canvas2D c)
        {
            c.Rebuild();
            var sink = new Sink();
            c.Paint(sink);
            return sink.Said;
        }

        [Test]
        public void WhatIsPaintedIsTheSameToTheBit()
        {
            var icon = new Texture2D(8, 8) { name = "icon" };
            try
            {
                void Draw(ICanvas2D ci)
                {
                    HudDraw.Button(ci, new Vector2(100f, 100f), 40.0, icon, 0.8, true, true);
                    HudDraw.ItemArc(ci, new Vector2(100f, 100f), 40.0, 0.8);
                    HudDraw.Text(ci, "READY 30/120", new Vector2(300f, 100f), 20, Color.white, 1, 3);
                    ci.DrawString("bold", new Vector2(400f, 200f), "A NAME TOO LONG FOR ITS PLACE", HAlign.Right, 90f, 20, Color.red);
                    ci.DrawSetTransform(new Vector2(500f, 300f), 0.3f, new Vector2(1.5f, 1.5f));
                    ci.DrawPolyline(new[] { new Vector2(0f, 0f), new Vector2(30f, 0f), new Vector2(30f, 30f) }, Color.white, 3f, true);
                    ci.DrawLine(new Vector2(0f, 0f), new Vector2(50f, 20f), Color.white);
                    ci.ResetTransform();
                    ci.DrawTextureRectRegion(icon, new Rect(0f, 0f, 20f, 20f), new Rect(0f, 0f, 4f, 4f), Color.white);
                    ci.DrawPolygon(new[] { new Vector2(0f, 0f), new Vector2(30f, 0f), new Vector2(30f, 30f) }, new[] { Color.red, Color.green, Color.blue });
                }
                List<string> off = Painted(Make(false, Draw));
                List<string> on = Painted(Make(true, Draw));
                Assert.That(off.Count, Is.GreaterThan(500));
                CollectionAssert.AreEqual(off, on);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(icon);
            }
        }

        // ------------------------------------------------------------------------------------------ the frame's cost

        [Test]
        public void AskingAllocatesNothing()
        {
            Canvas2D c = Make();
            c.Rebuild();
            string[] rounds = { "30", "29" };
            int frame = 0;
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 100; i++)
                    c.QueueRedraw();
            }, "a hundred frames without a change");
            Assert.That(c.Paints, Is.EqualTo(1));
            QuietFrame.AllocatesNothing(() =>
            {
                for (int i = 0; i < 20; i++)
                {
                    shown = rounds[++frame & 1];
                    c.QueueRedraw();
                    c.Rebuild();
                }
            }, "twenty frames with a change each");
        }

        // --------------------------------------------------------------------------------------- when it is asked

        [Test]
        public void TheQuestionComesAfterEveryLateUpdateAndBeforeThePanelsArePainted()
        {
            PlayerLoopSystem loop = RedrawPhase.With(PlayerLoop.GetDefaultPlayerLoop());
            string[] order = Steps(loop).ToArray();
            int at = Array.IndexOf(order, nameof(RedrawPhase.Step));
            Assert.That(at, Is.GreaterThan(0));
            Assert.That(order.Count(s => s == nameof(RedrawPhase.Step)), Is.EqualTo(1));
            Assert.That(at, Is.GreaterThan(Array.IndexOf(order, nameof(PreLateUpdate.ScriptRunBehaviourLateUpdate))), "the camera and the bodies stand");
            int painted = Array.IndexOf(order, "UIElementsRepaintPanels");
            Assert.That(painted, Is.GreaterThanOrEqualTo(0), "UI Toolkit's own step, by its name in the player loop: where did it go?");
            Assert.That(at, Is.LessThan(painted));
            // every other step is where it was
            CollectionAssert.AreEqual(Steps(PlayerLoop.GetDefaultPlayerLoop()).ToArray(), order.Where(s => s != nameof(RedrawPhase.Step)).ToArray());
            // once is enough, and a loop without the phase stays as it is
            CollectionAssert.AreEqual(order, Steps(RedrawPhase.With(loop)).ToArray());
            var bare = new PlayerLoopSystem { subSystemList = new[] { new PlayerLoopSystem { type = typeof(Update) } } };
            Assert.That(Steps(RedrawPhase.With(bare)).ToArray(), Is.EqualTo(new[] { nameof(Update) }));
        }

        /// What the player loop, as it is now, runs of RedrawPhase at the end of a frame's scripts; null without its step.
        static PlayerLoopSystem.UpdateFunction EndOfTheScripts()
            => PlayerLoop.GetCurrentPlayerLoop().subSystemList.SelectMany(phase => phase.subSystemList ?? Array.Empty<PlayerLoopSystem>())
                .FirstOrDefault(step => step.type == typeof(RedrawPhase.Step)).updateDelegate;

        [Test]
        public void InTheGameACanvasIsAnsweredOnceAtTheEndOfEachFrameAndNoneStandsStillWhenTheStepGetsLost()
        {
            PlayerLoopSystem before = PlayerLoop.GetCurrentPlayerLoop();
            Canvas2D c = Make();
            int frame = 1000;
            bool DueAfterAFrame()
            {
                frame++;
                RedrawPhase.Ask(c, frame);
                EndOfTheScripts()?.Invoke();
                return c.RepaintDue;
            }
            try
            {
                c.Rebuild();
                DueAfterAFrame();                   // (whatever ran before this test: from its second frame on the step is there)
                Assert.That(DueAfterAFrame(), Is.False, "nothing changed");
                Assert.That(RedrawPhase.Installed, Is.True);

                shown = "29";
                runs = 0;
                frame++;
                RedrawPhase.Ask(c, frame);
                RedrawPhase.Ask(c, frame);
                Assert.That(c.RepaintDue, Is.False, "the cameras and the bodies still move");
                shown = "28";
                EndOfTheScripts()();
                Assert.That(c.RepaintDue, Is.True);
                Assert.That(runs, Is.EqualTo(1), "asked twice, answered once");
                c.Rebuild();
                Assert.That(DueAfterAFrame(), Is.False, "28 is on the glass");

                PlayerLoop.SetPlayerLoop(PlayerLoop.GetDefaultPlayerLoop());        // (somebody's own loop, without the step)
                shown = "27";
                Assert.That(DueAfterAFrame(), Is.False, "nobody answers");
                Assert.That(DueAfterAFrame(), Is.True, "but the next frame does");
                Assert.That(RedrawPhase.Installed, Is.True, "and puts the step back");
                c.Rebuild();
                Assert.That(DueAfterAFrame(), Is.False);
                shown = "26";
                Assert.That(DueAfterAFrame(), Is.True, "in its own frame again");
                c.Rebuild();

                PlayerLoopSystem.UpdateFunction step = EndOfTheScripts();
                QuietFrame.AllocatesNothing(() =>
                {
                    for (int i = 0; i < 100; i++)
                    {
                        RedrawPhase.Ask(c, ++frame);
                        step();
                    }
                }, "a hundred frames of the game without a change");
            }
            finally
            {
                PlayerLoop.SetPlayerLoop(before);
            }
        }

        static IEnumerable<string> Steps(PlayerLoopSystem loop)
        {
            foreach (PlayerLoopSystem phase in loop.subSystemList)
            {
                yield return phase.type.Name;
                foreach (PlayerLoopSystem step in phase.subSystemList ?? Array.Empty<PlayerLoopSystem>())
                    yield return step.type.Name;
            }
        }
    }
}
