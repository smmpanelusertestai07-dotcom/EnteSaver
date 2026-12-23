// EditMode tests of EnhancedTouchSource (hud lane): the Input System's EnhancedTouch as the TouchRouter's fingers, on a
// Touchscreen of the Input System's test fixture (InputTestFixture: a fresh input system for each test, the machine's
// own devices untouched). And THE SAME EVENTS EITHER WAY: the same fingers through EnhancedTouch and through
// ScriptedTouchSource (which reports the way UnityEngine.Input does) give the router the same downs, drags and lifts.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using InputTouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace WolfArena.UI.Hud.Tests
{
    public class EnhancedTouchSourceTests : InputTestFixture
    {
        /// Takes every finger and logs what it gets.
        sealed class Recorder : ITouchHandler
        {
            public readonly List<string> Log = new List<string>();

            public bool TouchDown(int index, Vector2 position, ref TouchClaim claim)
            {
                Log.Add("down " + Num(index) + " " + V(position));
                return true;
            }

            public void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
            {
                Log.Add("drag " + Num(index) + " " + V(position) + " " + V(relative));
            }

            public void TouchUp(int index, bool canceled, TouchClaim claim)
            {
                Log.Add("up " + Num(index) + (canceled ? " canceled" : ""));
            }
        }

        /// Takes every finger and counts, logging nothing (the allocation test).
        sealed class Counter : ITouchHandler
        {
            public int Downs, Drags, Ups;

            public bool TouchDown(int index, Vector2 position, ref TouchClaim claim)
            {
                Downs++;
                claim.Kind = "look";
                return true;
            }

            public void TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
            {
                Drags++;
            }

            public void TouchUp(int index, bool canceled, TouchClaim claim)
            {
                Ups++;
            }
        }

        static string Num(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        static string V(Vector2 v) => "(" + Num(v.x) + ", " + Num(v.y) + ")";

        static List<FingerSample> Poll(ITouchSource source)
        {
            var into = new List<FingerSample>();
            source.Poll(into);
            return into;
        }

        static FingerSample F(int id, FingerPhase phase, float x, float y) => new FingerSample(id, phase, new Vector2(x, y));

        [Test]
        public void ReportsTheInputSystemsTouchesAsFingers()
        {
            InputSystem.AddDevice<Touchscreen>();
            using (var source = new EnhancedTouchSource())
            {
                BeginTouch(1, new Vector2(100f, 200f));
                Assert.That(Poll(source), Is.EqualTo(new[] { F(0, FingerPhase.Began, 100f, 200f) }));
                MoveTouch(1, new Vector2(110f, 190f));
                Assert.That(Poll(source), Is.EqualTo(new[] { F(0, FingerPhase.Moved, 110f, 190f) }));
                InputSystem.Update();
                Assert.That(Poll(source), Is.EqualTo(new[] { F(0, FingerPhase.Stationary, 110f, 190f) }),
                    "a touch that held still is still reported");
                BeginTouch(2, new Vector2(900f, 400f));
                Assert.That(Poll(source), Is.EqualTo(new[] { F(0, FingerPhase.Stationary, 110f, 190f), F(1, FingerPhase.Began, 900f, 400f) }),
                    "the second touch takes the next slot: finger 1");
                EndTouch(1, new Vector2(110f, 190f));
                Assert.That(Poll(source), Is.EqualTo(new[] { F(0, FingerPhase.Ended, 110f, 190f), F(1, FingerPhase.Stationary, 900f, 400f) }));
                CancelTouch(2, new Vector2(905f, 400f));
                Assert.That(Poll(source), Is.EqualTo(new[] { F(1, FingerPhase.Canceled, 905f, 400f) }));
                InputSystem.Update();
                Assert.That(Poll(source), Is.Empty);
                BeginTouch(3, new Vector2(500f, 500f));
                Assert.That(Poll(source), Is.EqualTo(new[] { F(0, FingerPhase.Began, 500f, 500f) }),
                    "a new touch takes the lowest free slot again, as Android's pointer ids do");
            }
        }

        [Test]
        public void TheRouterGetsTheSameEventsAsFromUnityEngineInput()
        {
            var space = new CanvasSpace(1f, 720f);
            var expected = new[]
            {
                "down 0 (100, 120)",
                "drag 0 (120, 130) (20, 10)", "down 1 (900, 320)",
                "drag 0 (140, 140) (20, 10)", "drag 1 (880, 300) (-20, -20)", "down 2 (1100, 520)",
                "up 1", "drag 2 (1090, 510) (-10, -10)",
                "up 0 canceled", "drag 2 (1080, 500) (-10, -10)",
                "up 2",
                "down 0 (500, 220)",
                "drag 0 (520, 240) (20, 20)",
                "up 0",
            };

            // UnityEngine.Input's way: ScriptedTouchSource. Fingers are named by their slot.
            var scripted = new ScriptedTouchSource();
            var viaInput = new Recorder();
            using (var router = new TouchRouter(scripted))
            {
                router.Add(viaInput);
                Script((slot, touch, at) => scripted.Down(slot, at), (slot, touch, at) => scripted.Move(slot, at),
                    (slot, touch, at) => scripted.Up(slot), (slot, touch, at) => scripted.Cancel(slot),
                    () => router.Update(space));
            }
            Assert.That(viaInput.Log, Is.EqualTo(expected), "UnityEngine.Input's way:\n  " + string.Join("\n  ", viaInput.Log));

            // The Input System's way: touches on a Touchscreen, one input update per frame.
            InputSystem.AddDevice<Touchscreen>();
            var viaEnhanced = new Recorder();
            using (var router = new TouchRouter(new EnhancedTouchSource()))
            {
                router.Add(viaEnhanced);
                Script((slot, touch, at) => BeginTouch(touch, at, queueEventOnly: true),
                    (slot, touch, at) => MoveTouch(touch, at, queueEventOnly: true),
                    (slot, touch, at) => EndTouch(touch, at, queueEventOnly: true),
                    (slot, touch, at) => CancelTouch(touch, at, queueEventOnly: true),
                    () =>
                    {
                        InputSystem.Update();
                        router.Update(space);
                    });
            }
            Assert.That(viaEnhanced.Log, Is.EqualTo(expected), "EnhancedTouch:\n  " + string.Join("\n  ", viaEnhanced.Log));
            Assert.That(EnhancedTouchSupport.enabled, Is.False, "the router's Dispose let the source go");
        }

        /// Three fingers at once (the stick, the look area, FIRE: a lift, a held frame, a cancel), then a fourth touch that
        /// takes the lowest free slot again. Each action names the slot (UnityEngine.Input's fingerId) and the Input
        /// System's touch id; positions are screen pixels (y up).
        static void Script(System.Action<int, int, Vector2> begin, System.Action<int, int, Vector2> move,
            System.Action<int, int, Vector2> end, System.Action<int, int, Vector2> cancel, System.Action frame)
        {
            begin(0, 1, new Vector2(100f, 600f));
            frame();
            move(0, 1, new Vector2(120f, 590f));
            begin(1, 2, new Vector2(900f, 400f));
            frame();
            move(0, 1, new Vector2(140f, 580f));
            move(1, 2, new Vector2(880f, 420f));
            begin(2, 3, new Vector2(1100f, 200f));
            frame();
            end(1, 2, new Vector2(880f, 420f));
            move(2, 3, new Vector2(1090f, 210f));
            frame();
            frame();                                      // every finger holds still
            cancel(0, 1, new Vector2(140f, 580f));
            move(2, 3, new Vector2(1080f, 220f));
            frame();
            end(2, 3, new Vector2(1080f, 220f));
            frame();
            begin(0, 4, new Vector2(500f, 500f));
            frame();
            move(0, 4, new Vector2(520f, 480f));
            frame();
            end(0, 4, new Vector2(520f, 480f));
            frame();
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            // The phone's frame through the Input System: the stick, the look area and FIRE all moving, read from
            // EnhancedTouch and routed without a GC allocation (once the tables have grown).
            InputSystem.AddDevice<Touchscreen>();
            var space = new CanvasSpace(1f, 720f);
            var counter = new Counter();
            using (var router = new TouchRouter(new EnhancedTouchSource()))
            {
                router.Add(counter);
                BeginTouch(1, new Vector2(100f, 600f), queueEventOnly: true);
                BeginTouch(2, new Vector2(900f, 400f), queueEventOnly: true);
                BeginTouch(3, new Vector2(1100f, 200f), queueEventOnly: true);
                InputSystem.Update();
                router.Update(space);
                int moves = 0;
                void Move()
                {
                    moves++;
                    MoveTouch(1, new Vector2(100f + moves, 600f), queueEventOnly: true);
                    MoveTouch(2, new Vector2(900f, 400f - moves), queueEventOnly: true);
                    MoveTouch(3, new Vector2(1100f - moves, 200f), queueEventOnly: true);
                    InputSystem.Update();
                }
                for (int i = 0; i < 3; i++)
                {
                    Move();
                    router.Update(space);
                }
                QuietFrame.AllocatesNothing(() => router.Update(space), "a frame of three moving fingers", Move);
                Assert.That(counter.Downs, Is.EqualTo(3));
                Assert.That(counter.Drags, Is.EqualTo(3 * moves), "each finger, each frame");
                Assert.That(counter.Ups, Is.EqualTo(0));
            }
        }

        [Test]
        public void DisposeTurnsEnhancedTouchOffAgain()
        {
            Assert.That(EnhancedTouchSupport.enabled, Is.False);
            var a = new EnhancedTouchSource();
            var b = new EnhancedTouchSource();
            Assert.That(EnhancedTouchSupport.enabled, Is.True);
            a.Dispose();
            a.Dispose();                                  // once is once
            Assert.That(EnhancedTouchSupport.enabled, Is.True, "the other source still has it on");
            b.Dispose();
            Assert.That(EnhancedTouchSupport.enabled, Is.False);
            Assert.That(Poll(b), Is.Empty, "a disposed source reports nothing");
        }

        [Test]
        public void TheInputSystemsPhasesMap()
        {
            Assert.That(EnhancedTouchSource.PhaseOf(InputTouchPhase.Began, out var p) && p == FingerPhase.Began);
            Assert.That(EnhancedTouchSource.PhaseOf(InputTouchPhase.Moved, out p) && p == FingerPhase.Moved);
            Assert.That(EnhancedTouchSource.PhaseOf(InputTouchPhase.Stationary, out p) && p == FingerPhase.Stationary);
            Assert.That(EnhancedTouchSource.PhaseOf(InputTouchPhase.Ended, out p) && p == FingerPhase.Ended);
            Assert.That(EnhancedTouchSource.PhaseOf(InputTouchPhase.Canceled, out p) && p == FingerPhase.Canceled);
            Assert.That(EnhancedTouchSource.PhaseOf(InputTouchPhase.None, out _), Is.False, "no touch");
        }
    }
}
