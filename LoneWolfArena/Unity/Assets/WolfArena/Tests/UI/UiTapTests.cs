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

        [Test]
        public void OnTapListensOnTheControl()
        {
            // the press/release wiring needs a live panel (the screens' tests); here: it wires without one
            var row = new VisualElement();
            int taps = 0;
            Assert.DoesNotThrow(() => UiKit.OnTap(row, () => taps++));
            Assert.That(taps, Is.EqualTo(0));
        }
    }
}
