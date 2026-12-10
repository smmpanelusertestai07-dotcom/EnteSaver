using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>ui.gd on_tap (pin 19eeff1): tests/run_tests.gd _test_row_tap, and the rules it rests on.</summary>
    public class UiTapTests
    {
        FakeClock clock;

        [SetUp]
        public void RegisterTheClock()
        {
            Services.Reset();
            clock = new FakeClock { Ms = 10000 };
            Services.Register<IClock>(clock);
        }

        [TearDown]
        public void DropTheClock() => Services.Reset();

        [Test]
        public void ARowTapIsGodots()
        {
            // run_tests.gd _test_row_tap, event for event (a touch and the mouse press the engine doubles it with)
            int taps = 0;
            var tap = new UiKit.Tap(() => taps++);
            tap.Press("touch", new Vector2(40f, 30f));
            Assert.That(taps, Is.EqualTo(0), "a finger put down on a list row does nothing yet (a drag would scroll the list)");
            tap.Release("touch", new Vector2(40f, 30f + UiKit.SCROLL_DEADZONE + 30f));
            Assert.That(taps, Is.EqualTo(0), "a finger that moved off as a scroll is no tap");
            tap.Press("touch", new Vector2(40f, 30f));
            tap.Press("mouse", new Vector2(40f, 30f));   // (the engine's doubled press)
            tap.Release("touch", new Vector2(43f, 31f));
            tap.Release("mouse", new Vector2(43f, 31f));
            Assert.That(taps, Is.EqualTo(1), "a tap on a list row runs its action once, on the release (" + taps + ")");
            tap.Release("touch", new Vector2(40f, 30f));
            Assert.That(taps, Is.EqualTo(1), "a release with no press before it is no tap");
        }

        [Test]
        public void TheDeadZoneIsTwelvePixels()
        {
            Assert.That(UiKit.SCROLL_DEADZONE, Is.EqualTo(12), "ui.gd SCROLL_DEADZONE");
            int taps = 0;
            var tap = new UiKit.Tap(() => taps++);
            tap.Press("touch", new Vector2(100f, 100f));
            tap.Release("touch", new Vector2(100f, 112f));
            Assert.That(taps, Is.EqualTo(0), "moved exactly SCROLL_DEADZONE: a scroll (moved < 12 taps)");
            tap.Press("touch", new Vector2(100f, 100f));
            tap.Release("touch", new Vector2(107f, 109f));   // 11.40 px
            Assert.That(taps, Is.EqualTo(1), "a wobble under SCROLL_DEADZONE is still a tap");
        }

        [Test]
        public void TapsCloserThan250MsAreOneTap()
        {
            int taps = 0;
            var tap = new UiKit.Tap(() => taps++);
            void TapAt(long ms)
            {
                clock.Ms = ms;
                tap.Press("touch", new Vector2(10f, 10f));
                tap.Release("touch", new Vector2(10f, 10f));
            }
            TapAt(10000);
            Assert.That(taps, Is.EqualTo(1));
            TapAt(10000 + UiKit.TAP_REPEAT_MS);
            Assert.That(taps, Is.EqualTo(1), "250 ms after a tap: the same tap reported again (now - last > 250)");
            TapAt(10000 + UiKit.TAP_REPEAT_MS + 1);
            Assert.That(taps, Is.EqualTo(2), "251 ms after the tap that ran: a new tap");
        }

        [Test]
        public void TheFirstTapRunsRightAfterTheStart()
        {
            // last starts at -1000: a tap in the app's first 250 ms still runs
            clock.Ms = 0;
            int taps = 0;
            var tap = new UiKit.Tap(() => taps++);
            tap.Press("mouse", new Vector2(5f, 5f));
            tap.Release("mouse", new Vector2(5f, 5f));
            Assert.That(taps, Is.EqualTo(1));
        }

        [Test]
        public void APressTakenByAScrollIsNoTap()
        {
            int taps = 0;
            var tap = new UiKit.Tap(() => taps++);
            tap.Press("touch", new Vector2(40f, 30f));
            tap.Forget("touch");   // the list took the pointer over: it scrolls
            tap.Release("touch", new Vector2(40f, 30f));
            Assert.That(taps, Is.EqualTo(0));
            tap.Press("touch", new Vector2(40f, 30f));
            tap.Forget("mouse");   // another kind's press: this one still taps
            tap.Release("touch", new Vector2(40f, 30f));
            Assert.That(taps, Is.EqualTo(1));
        }

        [Test]
        public void OnlyTheLeftButtonAndTouchesTap()
        {
            // on_tap's kinds: InputEventScreenTouch -> "touch", InputEventMouseButton MOUSE_BUTTON_LEFT -> "mouse"
            Assert.That(UiKit.KindOf(PointerType.touch, 0), Is.EqualTo("touch"));
            Assert.That(UiKit.KindOf(PointerType.mouse, 0), Is.EqualTo("mouse"));
            Assert.That(UiKit.KindOf(PointerType.pen, 0), Is.EqualTo("mouse"), "a pen is Godot's emulated mouse");
            Assert.That(UiKit.KindOf(PointerType.mouse, 1), Is.Null, "the right button");
            Assert.That(UiKit.KindOf(PointerType.mouse, 2), Is.Null, "the middle button");
            Assert.That(UiKit.KindOf("tracked-device", 0), Is.Null);
        }

        // ------------------------------------------------------------------ on_tap on a live panel (the wiring)

        /// <summary>A list row with on_tap on a live panel (the scene's document), the taps it ran, and the events
        /// a finger and the engine's doubled mouse press send it.</summary>
        sealed class Row : System.IDisposable
        {
            readonly GameObject host = new GameObject("SceneEntry");
            readonly UiFonts fonts = new UiFonts();
            public readonly VisualElement Element = new VisualElement { name = "Row" };
            public int Taps;

            public Row()
            {
                var root = UiRoot.Create(host.transform, fonts).rootVisualElement;
                Element.style.width = 400f;
                Element.style.height = 80f;
                root.Add(Element);
                UiKit.OnTap(Element, () => Taps++);
                Assert.That(Element.panel, Is.Not.Null, "the row is on the document's panel");
            }

            static Touch Finger(Vector2 at, TouchPhase phase) => new Touch { fingerId = 0, position = at, phase = phase, tapCount = 1, pressure = 1f, maximumPossiblePressure = 1f };

            void Send(EventBase e)
            {
                using (e)
                {
                    e.target = Element;
                    Element.SendEvent(e);
                }
            }

            public void TouchDown(Vector2 at) => Send(PointerDownEvent.GetPooled(Finger(at, TouchPhase.Began), EventModifiers.None));
            public void TouchUp(Vector2 at) => Send(PointerUpEvent.GetPooled(Finger(at, TouchPhase.Ended), EventModifiers.None));
            public void TouchCancel(Vector2 at) => Send(PointerCancelEvent.GetPooled(Finger(at, TouchPhase.Canceled), EventModifiers.None));
            public void MouseDown(Vector2 at, int button = 0) => Send(PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = button, mousePosition = at }));
            public void MouseUp(Vector2 at, int button = 0) => Send(PointerUpEvent.GetPooled(new Event { type = EventType.MouseUp, button = button, mousePosition = at }));
            public void CaptureOut(int pointerId) => Send(PointerCaptureOutEvent.GetPooled(Element, null, pointerId));

            public static int TouchPointer => PointerId.touchPointerIdBase;

            public void Dispose()
            {
                Object.DestroyImmediate(host);
                fonts.Dispose();
            }
        }

        [Test]
        public void ATapOnALiveRowRunsItsActionOnTheRelease()
        {
            using (var row = new Row())
            {
                row.TouchDown(new Vector2(40f, 30f));
                Assert.That(row.Taps, Is.EqualTo(0), "the finger down does nothing yet (a drag would scroll the list)");
                Assert.That(row.Element.HasPointerCapture(Row.TouchPointer), Is.True, "the row takes the finger (no one held it)");
                row.TouchUp(new Vector2(43f, 31f));
                Assert.That(row.Taps, Is.EqualTo(1), "a release 3 px off: one tap");
                Assert.That(row.Element.HasPointerCapture(Row.TouchPointer), Is.False, "the row lets the finger go");
            }
        }

        [Test]
        public void AReleaseTwelvePixelsAwayIsAScroll()
        {
            using (var row = new Row())
            {
                row.TouchDown(new Vector2(100f, 100f));
                row.TouchUp(new Vector2(100f, 100f + UiKit.SCROLL_DEADZONE));
                Assert.That(row.Taps, Is.EqualTo(0), "moved SCROLL_DEADZONE: a scroll, no tap");
                clock.Ms += 1000;
                row.TouchDown(new Vector2(100f, 100f));
                row.TouchUp(new Vector2(107f, 109f));   // 11.40 px
                Assert.That(row.Taps, Is.EqualTo(1), "under SCROLL_DEADZONE: a tap");
            }
        }

        [Test]
        public void APressTheRowLostIsNoTap()
        {
            using (var row = new Row())
            {
                // a scrolling list took the finger over (the row gets PointerCaptureOut): this press is no tap
                row.TouchDown(new Vector2(40f, 30f));
                row.CaptureOut(Row.TouchPointer);
                row.TouchUp(new Vector2(40f, 30f));
                Assert.That(row.Taps, Is.EqualTo(0), "after PointerCaptureOut");
                // the system cancelled the touch (PointerCancel): no tap either
                clock.Ms += 1000;
                row.TouchDown(new Vector2(40f, 30f));
                row.TouchCancel(new Vector2(40f, 30f));
                row.TouchUp(new Vector2(40f, 30f));
                Assert.That(row.Taps, Is.EqualTo(0), "after PointerCancel");
                // the per-pointer kinds: the mouse's lost press does not forget the touch's
                clock.Ms += 1000;
                row.TouchDown(new Vector2(40f, 30f));
                row.CaptureOut(PointerId.mousePointerId);
                row.TouchUp(new Vector2(40f, 30f));
                Assert.That(row.Taps, Is.EqualTo(1), "another pointer's capture loss leaves the touch's press");
            }
        }

        [Test]
        public void ATouchAndItsDoubledMousePressAreOneTap()
        {
            using (var row = new Row())
            {
                // run_tests.gd _test_row_tap's events: the touch, and the mouse press the engine doubles it with
                row.TouchDown(new Vector2(40f, 30f));
                row.MouseDown(new Vector2(40f, 30f));
                row.TouchUp(new Vector2(43f, 31f));
                row.MouseUp(new Vector2(43f, 31f));
                Assert.That(row.Taps, Is.EqualTo(1), "one tap for the pair (" + row.Taps + ")");
                // the right button is no tap
                clock.Ms += 1000;
                row.MouseDown(new Vector2(40f, 30f), 1);
                row.MouseUp(new Vector2(40f, 30f), 1);
                Assert.That(row.Taps, Is.EqualTo(1), "the right button");
                row.MouseDown(new Vector2(40f, 30f));
                row.MouseUp(new Vector2(41f, 30f));
                Assert.That(row.Taps, Is.EqualTo(2), "a mouse click of its own");
            }
        }
    }
}
