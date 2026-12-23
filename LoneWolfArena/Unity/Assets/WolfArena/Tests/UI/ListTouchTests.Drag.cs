using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// A drag of a finger that went down on something in the list. Godot's list hears of the finger wherever it went
    /// down (every control on the way passes it on, ui.gd drag_scroll): once it has moved more than the dead zone the
    /// list follows it and the button under it drops its press (NOTIFICATION_SCROLL_BEGIN). A slider keeps the finger
    /// as well (slider.cpp knows no SCROLL_BEGIN), and a text field keeps it to itself (line_edit.cpp accepts the
    /// press: "Don't pass event further when clicked on text field").
    /// </summary>
    public partial class ListTouchTests
    {
        const float TICK = 1f / UiScroll.PHYSICS_TICKS;

        /// <summary>Row 3 of a list of buttons, and where the finger goes down on it.</summary>
        VisualElement StartRow(string what, out VisualElement start)
        {
            VisualElement row;
            switch (what)
            {
                case "a button":
                    row = Buttons(1, "START ")[0];
                    start = row;
                    return row;
                case "a button that is off":
                    row = Buttons(1, "START ")[0];
                    ((UiButton)row).Disabled = true;
                    start = row;
                    return row;
                case "a line of UiKit.OnTap":
                    row = new UiPanel { name = "Line" };
                    UiKit.OnTap(row, () => log.Add("line"));
                    start = row;
                    break;
                case "a button in a line of UiKit.OnTap":
                    row = new UiPanel { name = "Line" };
                    UiKit.OnTap(row, () => log.Add("line"));
                    start = Buttons(1, "START ")[0];
                    start.style.width = 200f;
                    row.Add(start);
                    break;
                case "a slider":
                    var slider = UiKit.StyledSlider(50.0, 0.0, 100.0);
                    row = slider;
                    start = slider;
                    break;
                case "a field":
                    row = new UiLineEdit { name = "Field", Text = "typed" };
                    UiLayout.SetCustomMinimumSize(row, new Vector2(0f, 56f));     // (in a column its height is its minimum)
                    start = row;
                    break;
                default:
                    row = new UiPanel { name = "Plate" };
                    start = row;
                    break;
            }
            row.style.height = 56f;
            return row;
        }

        /// <summary>The list with that row, each of its buttons named and logging.</summary>
        UiScroll ListWith(string what, out VisualElement[] rows, out VisualElement start)
        {
            rows = Buttons(16);
            rows[3] = StartRow(what, out start);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            return sc;
        }

        void AssertDarkAll(string when)
        {
            var all = new List<VisualElement>();
            root.Query<UiButton>().ForEach(b => all.Add(b));
            AssertDark(all.ToArray(), when);
        }

        static readonly string[] STARTS =
        {
            "a button", "a button that is off", "a line of UiKit.OnTap", "a button in a line of UiKit.OnTap", "a plate", "the gap between the rows",
        };

        [TestCaseSource(nameof(STARTS))]
        public void ADragScrollsTheListAndPressesNothing(string from)
        {
            var sc = ListWith(from, out var rows, out var start);
            phone.TapOn(rows[0]);                       // (the phone's finger has been somewhere before)
            log.Clear();
            Vector2 at = from == "the gap between the rows" ? new Vector2(300f, 100f + 3f * 64f - 4f) : PhoneTouch.On(start);
            phone.Down(at);
            if (from == "a button")
                Assert.That(((UiButton)start).GetDrawMode(), Is.EqualTo(UiButton.DrawMode.Pressed), "pressed until the finger drags");
            phone.Move(at - new Vector2(0f, 6f));
            phone.Move(at - new Vector2(0f, UiKit.SCROLL_DEADZONE));
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "a wobble inside the dead zone moves nothing");
            phone.Move(at - new Vector2(0f, 20f));
            Assert.That(sc.ScrollVertical, Is.EqualTo(8f).Within(0.01f), "past the dead zone the list follows from there");
            Assert.That(sc.Dragging, Is.True);
            root.Query<UiButton>().ForEach(b => Assert.That(b.IsPressed() || b.GetDrawMode() == UiButton.DrawMode.Pressed, Is.False, b.name + " is not pressed while the list scrolls"));
            phone.Move(at - new Vector2(0f, 30f));
            phone.Move(at - new Vector2(0f, 170f));
            Assert.That(sc.ScrollVertical, Is.EqualTo(158f).Within(0.01f), "wherever the finger goes");
            phone.Move(at - new Vector2(0f, 100f));
            Assert.That(sc.ScrollVertical, Is.EqualTo(88f).Within(0.01f), "and back");
            phone.Up();
            phone.Frame();
            Assert.That(sc.ScrollVertical, Is.EqualTo(88f).Within(0.01f), "it stays there");
            Assert.That(sc.Dragging, Is.False, "the finger is up");
            Assert.That(log, Is.Empty, "a drag presses nothing");
            AssertDarkAll("after the drag");
            var next = rows[5];
            phone.TapOn(next);
            Assert.That(log, Is.EqualTo(new[] { next.name }), "the tap after it");
            Assert.That(sc.ScrollVertical, Is.EqualTo(88f).Within(0.01f));
            AssertDarkAll("after the tap");
        }

        /// <summary>A flick from a row: the list glides on as Godot's does (the speed of the finger, 1000 px/s less each
        /// second), and the next touch stops it there. That touch is a tap too: the button under it is pressed.</summary>
        [TestCase("a button")]
        [TestCase("a line of UiKit.OnTap")]
        [TestCase("a plate")]
        public void TheListGlidesOnAfterAFlickAndATapStopsIt(string from)
        {
            var sc = ListWith(from, out var rows, out var start);
            phone.EveryFrame = () => sc.PhysicsStep(TICK);
            phone.TapOn(rows[0]);
            log.Clear();
            var at = PhoneTouch.On(start);
            phone.Down(at);
            for (int i = 1; i <= 6; i++)
                phone.Move(at - new Vector2(0f, 10f * i));      // 10 px a frame: 600 px/s
            float y = sc.ScrollVertical;
            Assert.That(y, Is.EqualTo(50f).Within(0.01f));
            float speed = 600f;
            phone.Up();                                         // (the frame of the release glides already)
            for (int i = 0; i < 12; i++)
            {
                y += speed * TICK;
                speed -= UiScroll.DECELERATION * TICK;
                Assert.That(sc.ScrollVertical, Is.EqualTo(y).Within(0.05f), "tick " + i + " of the glide");
                Assert.That(sc.Dragging, Is.True, "it glides");
                phone.Frame();
            }
            Assert.That(log, Is.Empty, "the flick pressed nothing");
            AssertDarkAll("while it glides");
            // a touch on a button in view: the list stands still from the press on
            UiButton under = null;
            foreach (var r in rows)
                if (r is UiButton b && r.worldBound.yMin > 200f && r.worldBound.yMax < 400f) under = under ?? b;
            var stop = PhoneTouch.On(under);
            phone.Down(stop);
            float place = sc.ScrollVertical;
            phone.Frames(3);
            Assert.That(sc.ScrollVertical, Is.EqualTo(place), "the touch stops the glide");
            phone.Up();
            phone.Frames(3);
            Assert.That(sc.ScrollVertical, Is.EqualTo(place), "and it stays stopped");
            Assert.That(sc.Dragging, Is.False);
            Assert.That(log, Is.EqualTo(new[] { under.name }), "the tap that stops it is a tap");
            AssertDarkAll("after it");
        }

        [Test]
        public void ASliderKeepsTheFingerAndTheListGoesAlong()
        {
            var sc = ListWith("a slider", out var rows, out var start);
            var slider = (UiSlider)start;
            phone.TapOn(rows[0]);
            log.Clear();
            var at = PhoneTouch.On(slider);
            phone.Down(at);
            Assert.That(slider.Dragging, Is.True);
            double value = slider.Value;
            Assert.That(value, Is.EqualTo(50.0).Within(2.0));
            phone.Move(at + new Vector2(60f, 0f));
            phone.Move(at + new Vector2(120f, 5f));
            Assert.That(slider.Value, Is.GreaterThan(value + 15.0), "the slider follows the finger");
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "a drag along the slider moves no list");
            value = slider.Value;
            phone.Move(at + new Vector2(120f, -20f));
            phone.Move(at + new Vector2(120f, -40f));
            Assert.That(slider.Dragging, Is.True, "a drag off the slider leaves it the finger (slider.cpp)");
            Assert.That(slider.Value, Is.EqualTo(value), "its value goes by the finger's place along it");
            Assert.That(sc.ScrollVertical, Is.EqualTo(45f).Within(0.01f), "and the list goes along, as Godot's does");
            phone.Move(at + new Vector2(-100f, -40f));
            Assert.That(slider.Value, Is.LessThan(40.0), "the slider still follows");
            phone.Up();
            phone.Frame();
            Assert.That(slider.Dragging, Is.False);
            Assert.That(sc.Dragging, Is.False);
            Assert.That(sc.ScrollVertical, Is.EqualTo(45f).Within(0.01f));
            value = slider.Value;
            phone.TapOn(rows[5]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 5" }), "the tap after it");
            Assert.That(slider.Value, Is.EqualTo(value));
            Assert.That(sc.ScrollVertical, Is.EqualTo(45f).Within(0.01f));
            AssertDarkAll("after them");
        }

        [Test]
        public void ATextFieldKeepsTheFingerToItself()
        {
            var sc = ListWith("a field", out var rows, out var start);
            var field = (UiLineEdit)start;
            phone.TapOn(rows[0]);
            log.Clear();
            var at = PhoneTouch.On(field);
            phone.Down(at);
            Assert.That(field.HasFocus, Is.True, "the field is being typed in");
            for (int i = 1; i <= 5; i++)
                phone.Move(at - new Vector2(0f, 10f * i));
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "line_edit.cpp accepts the press: the list gets none");
            Assert.That(sc.Dragging, Is.False);
            phone.Up();
            phone.TapOn(rows[5]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 5" }), "the tap after it");
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f));
            // nor does it stop a glide
            phone.EveryFrame = () => sc.PhysicsStep(TICK);
            var plate = PhoneTouch.On(rows[2]);
            phone.Down(plate);
            for (int i = 1; i <= 3; i++)
                phone.Move(plate - new Vector2(0f, 10f * i));
            phone.Up();
            Assert.That(sc.Dragging, Is.True, "it glides");
            phone.Down(PhoneTouch.On(field));
            float y = sc.ScrollVertical;
            phone.Frame();
            Assert.That(sc.ScrollVertical, Is.GreaterThan(y), "a touch on a field leaves the glide alone");
            phone.Up();
            AssertDarkAll("after them");
        }

        /// <summary>The Input System reports a touch as pressed once more when it begins to move: on what the finger has
        /// come to lie on by then, which it never pressed. A field there would take the focus and open the keyboard.</summary>
        [TestCase("a button")]
        [TestCase("a field")]
        public void AQuickFlickPressesNothingItComesToLieOn(string what)
        {
            var sc = ListWith(what, out var rows, out var target);
            var plate = new UiPanel { name = "Plate" };
            plate.style.height = 56f;
            ((UiBox)rows[4].parent).Insert(5, plate);
            UiKit.DragScroll(sc, sc[0]);
            Show(sc);
            phone.TapOn(rows[0]);
            log.Clear();
            Vector2 from = PhoneTouch.On(plate), to = PhoneTouch.On(target);
            float way = from.y - to.y;                  // two rows up
            Assert.That(way, Is.GreaterThan(80f));
            phone.Down(from);
            phone.Move(to);                             // in one frame
            Assert.That(sc.ScrollVertical, Is.EqualTo(way).Within(0.01f), "the list took the finger");
            phone.Up();
            Assert.That(log, Is.Empty);
            if (target is UiLineEdit field)
                Assert.That(field.HasFocus, Is.False);
            AssertDarkAll("after the flick");
        }
    }
}
