using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The other things that keep a finger (a slider, the scroll bar's grip, a button, a line that can be tapped, a text
    /// field), with a phone's own events: a press is one press, of the finger that made it, and it is over when that
    /// finger is gone, however it went.
    /// </summary>
    public partial class ListTouchTests
    {
        T Placed<T>(T e, float x, float y, float width, float height) where T : VisualElement
        {
            e.style.position = Position.Absolute;
            e.style.left = x;
            e.style.top = y;
            e.style.width = width;
            e.style.height = height;
            root.Add(e);
            return e;
        }

        // ------------------------------------------------------------------ one press is one press
        // (the Input System reports a touch as pressed once more when it begins to move, and no finger is quite still)

        [Test]
        public void TheAppHearsAFingersPressOnce()
        {
            Placed(Buttons(1)[0], 100f, 100f, 400f, 80f);
            ScreenTree.LayOut(root);
            phone.Tap(new Vector2(200f, 300f));
            var got = Events(root.panel.visualTree);
            phone.Down(new Vector2(220f, 340f));
            phone.Move(new Vector2(225f, 360f));
            phone.Move(new Vector2(225f, 380f));
            phone.Up();
            Assert.That(got, Is.EqualTo(new[] { "move 1 (220, 340) buttons 0", "down 1 (220, 340) buttons 1", "move 1 (225, 360) buttons 1", "move 1 (225, 380) buttons 1", "up 1 (225, 380) buttons 0" }),
                "what WhatAPhoneSendsForATouch has, less the press that comes once more");
            got.Clear();
            phone.Down(new Vector2(200f, 200f), 0);
            phone.Down(new Vector2(400f, 400f), 1);
            phone.Move(new Vector2(210f, 210f), 0, frame: false);
            phone.Move(new Vector2(410f, 410f), 1);
            phone.Up(0);
            phone.Down(new Vector2(200f, 200f), 0);
            phone.Up(1);
            phone.Up(0);
            got.RemoveAll(line => !line.StartsWith("down", System.StringComparison.Ordinal));
            Assert.That(got, Is.EqualTo(new[] { "down 1 (200, 200) buttons 1", "down 2 (400, 400) buttons 1", "down 1 (200, 200) buttons 1" }), "each finger's own press, and the next touch's");
        }

        [Test]
        public void ATapThatClosesAPopupDoesNotPressWhatLiesUnderIt()
        {
            var rows = Buttons(6);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(rows[0]);
            log.Clear();
            var under = PhoneTouch.On(rows[3]);
            var tip = UiKit.ShowTooltip(rows[0], "WHAT THE ROW IS FOR");       // a "?": a tap anywhere closes it
            ScreenTree.LayOut(root);
            phone.Down(under);
            Assert.That(tip.panel, Is.Null, "the press closes it");
            phone.Move(under + new Vector2(2f, 1f));
            phone.Up();
            Assert.That(log, Is.Empty, "and presses nothing under it");
            Assert.That(sc.Dragging, Is.False, "nor is it a finger on the list");
            AssertDark(rows, "after it");
            phone.TapOn(rows[3]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 3" }), "the next tap does");
        }

        /// <summary>A pop-up that goes at the press beside it (the lobby's TEAM box) leaves its finger to nobody, and the page
        /// hears of the finger's end. UI Toolkit keeps the release for what the press came upon, though that is gone, when no
        /// move came before the press (a tap on the very spot of the last one): the page heard nothing, and the next tap
        /// there was taken for the same press once more.</summary>
        [Test]
        public void TheTapAfterOneThatClosedAPopupCounts(
            [Values("a pop-up", "a part of a pop-up", "a button")] string on,
            [Values("it comes up", "it moves and comes up", "the phone takes it away", "the app loses the focus")] string end)
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(rows[2]);                // (the next press there comes without a move)
            log.Clear();
            var at = PhoneTouch.On(rows[2]);
            var popup = Placed(on == "a button" ? Buttons(1, "OVER ")[0] : new VisualElement { name = "Popup" }, 0f, 0f, 1280f, 720f);
            var pressed = popup;
            if (on == "a part of a pop-up")
            {
                pressed = new VisualElement { name = "Part" };
                pressed.style.height = 720f;
                popup.Add(pressed);
            }
            // (a button lets nobody after it hear of its press)
            popup.RegisterCallback<PointerDownEvent>(_ => popup.RemoveFromHierarchy(), on == "a button" ? TrickleDown.TrickleDown : TrickleDown.NoTrickleDown);
            ScreenTree.LayOut(root);
            Assert.That(root.panel.Pick(at), Is.EqualTo(pressed));
            phone.Down(at);
            Assert.That(popup.panel, Is.Null, "the press closes it");
            switch (end)
            {
                case "it comes up":
                    phone.Up();
                    break;
                case "it moves and comes up":
                    phone.Slide(at - new Vector2(0f, 120f), 4);
                    phone.Up();
                    break;
                case "the phone takes it away":
                    phone.Cancel();
                    break;
                default:
                    phone.LoseTheFocus();
                    phone.GetTheFocus();
                    break;
            }
            Assert.That(OpenWatches(), Is.Empty, "the finger is gone");
            Assert.That(root.panel.GetCapturingElement(PointerId.touchPointerIdBase), Is.Null, "and nobody has it");
            Assert.That(log, Is.Empty, "it pressed nothing");
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "and dragged nothing");
            // (back in the app, a touch on the very pixel of the last one comes to the panel's corner: the Input System's own)
            phone.Tap(end == "the app loses the focus" ? at + new Vector2(8f, 4f) : at);
            Assert.That(log, Is.EqualTo(new[] { "ROW 2" }), "the next tap");
            AssertDark(rows, "after it");
        }

        /// <summary>A row whose text is made anew under the finger keeps the finger.</summary>
        [Test]
        public void WhatHasTheFingerKeepsItWhenOnlyAPartOfItGoes(
            [Values("a button", "a line of UiKit.OnTap")] string on, [Values("at the press", "while it rests")] string when)
        {
            VisualElement target = on == "a button" ? Buttons(1)[0] : new UiPanel { name = "Line" };
            if (on != "a button")
                UiKit.OnTap(target, () => log.Add("ROW 0"), 0);
            Placed(target, 100f, 100f, 400f, 80f);
            var part = new VisualElement { name = "Part" };
            part.style.position = Position.Absolute;
            part.style.width = 400f;
            part.style.height = 80f;
            target.Add(part);
            if (when == "at the press")
                part.RegisterCallback<PointerDownEvent>(_ => part.RemoveFromHierarchy());
            ScreenTree.LayOut(root);
            var at = PhoneTouch.On(target);
            Assert.That(root.panel.Pick(at), Is.EqualTo(part));
            phone.Down(at);
            phone.Frame();
            part.RemoveFromHierarchy();
            phone.Frame();
            phone.Up();
            Assert.That(log, Is.EqualTo(new[] { "ROW 0" }), "the tap counts all the same");
            phone.Tap(at);
            Assert.That(log.Count, Is.EqualTo(2), "and so does the next one");
            AssertDarkAll("after them");
        }

        [Test]
        public void APressOnTheBarsGroovePagesOnce()
        {
            var sc = ListWith("a plate", out var rows, out _);
            var bar = sc.GetVScrollBar();
            Assert.That(bar.MaxValue - bar.Page, Is.EqualTo(616.0), "16 rows in 400 px");
            phone.TapOn(rows[0]);
            var at = bar.worldBound.max - new Vector2(4f, 10f);
            phone.Down(at);
            Assert.That(sc.ScrollVertical, Is.EqualTo(400f), "a page");
            phone.Move(at + new Vector2(0f, 1f));
            phone.Move(at + new Vector2(0f, 2f));
            phone.Up();
            Assert.That(sc.ScrollVertical, Is.EqualTo(400f), "one press, one page");
        }

        [Test]
        public void ATapInAFieldMarksNoWord()
        {
            var field = Placed(new UiLineEdit { name = "Field", Text = "NEO WOLF SEVEN" }, 100f, 100f, 400f, 56f);
            ScreenTree.LayOut(root);
            var at = new Vector2(field.worldBound.xMin + 60f, field.worldBound.center.y);
            phone.Down(at);
            Assert.That(field.HasFocus, Is.True);
            phone.Move(at + new Vector2(2f, 0f));
            phone.Up();
            Assert.That(field.HasFocus, Is.True);
            Assert.That(field.textSelection.HasSelection(), Is.False, "a tap puts the caret there: what is typed next replaces no word");
        }

        [Test]
        public void ATapOnAButtonLeavesTheFieldItsFocus()
        {
            // SEND beside the chat's field: the phone's keyboard stays open
            var field = Placed(new UiLineEdit { name = "Field", Text = "typed" }, 100f, 100f, 400f, 56f);
            var send = Placed(Buttons(1, "SEND ")[0], 520f, 100f, 120f, 56f);
            ScreenTree.LayOut(root);
            phone.TapOn(field);
            Assert.That(field.HasFocus, Is.True);
            var at = PhoneTouch.On(send);
            phone.Down(at);
            Assert.That(field.HasFocus, Is.True, "a press on a button takes no focus");
            phone.Move(at + new Vector2(2f, 1f));
            Assert.That(field.HasFocus, Is.True, "nor does the finger's first move");
            phone.Up();
            Assert.That(field.HasFocus, Is.True);
            Assert.That(log, Is.EqualTo(new[] { "SEND 0" }));
        }

        // ------------------------------------------------------------------ whose finger

        [Test]
        public void OneFingerPressesAButton()
        {
            var b = (UiButton)Placed(Buttons(1)[0], 100f, 100f, 400f, 200f);
            ScreenTree.LayOut(root);
            Vector2 first = new Vector2(200f, 200f), second = new Vector2(400f, 200f);
            phone.Down(first, 0);
            phone.Down(second, 1);
            phone.Up(1);
            Assert.That(log, Is.Empty, "a second finger's end is no press (BaseButton's touch_index)");
            Assert.That(b.IsPressed(), Is.True, "the first one is still on it");
            phone.Up(0);
            Assert.That(log, Is.EqualTo(new[] { "ROW 0" }), "that one's is");
            log.Clear();
            phone.Down(first, 0);
            phone.Down(second, 1);
            phone.Up(0);
            Assert.That(log, Is.EqualTo(new[] { "ROW 0" }));
            phone.Up(1);
            Assert.That(log, Is.EqualTo(new[] { "ROW 0" }), "once");
            AssertDarkAll("after them");
            phone.TapOn(b);
            Assert.That(log.Count, Is.EqualTo(2), "the next tap");
        }

        /// <summary>A list that begins to scroll tells everything in it (NOTIFICATION_SCROLL_BEGIN), and every button there drops
        /// its press, whichever finger has it: a hand that scrolls with one finger presses nothing with another.</summary>
        [TestCase("in the list")]
        [TestCase("beside it")]
        public void AScrollDropsTheOtherFingersPressInItsList(string where)
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            var beside = Placed(Buttons(1, "BESIDE ")[0], 700f, 100f, 300f, 80f);
            Show(sc);
            phone.TapOn(rows[0]);
            log.Clear();
            bool counts = where == "beside it";
            var other = (UiButton)(counts ? beside : rows[1]);
            var from = PhoneTouch.On(rows[5]);
            phone.Down(from, 0);
            phone.Down(PhoneTouch.On(other), 1);
            phone.Move(from + new Vector2(0f, -8f), 0);
            Assert.That(other.IsPressed(), Is.True, "8 px are no scroll");
            phone.Move(from + new Vector2(0f, -30f), 0);
            Assert.That(sc.ScrollVertical, Is.GreaterThan(0f), "the list follows the first finger");
            Assert.That(other.IsPressed(), Is.EqualTo(counts), "a press " + where);
            phone.Up(1);
            phone.Up(0);
            Assert.That(log, Is.EqualTo(counts ? new[] { "BESIDE 0" } : new string[0]));
            AssertDarkAll("after them");
            log.Clear();
            float place = sc.ScrollVertical;
            phone.TapOn(rows[3]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 3" }), "the next tap");
            Assert.That(sc.ScrollVertical, Is.EqualTo(place));
        }

        [TestCase("the grip")]
        [TestCase("the groove")]
        public void OneFingerDragsTheBar(string second)
        {
            var sc = ListWith("a plate", out _, out _);
            var bar = sc.GetVScrollBar();
            var at = bar.worldBound.min + new Vector2(4f, 20f);
            phone.Down(at, 0);
            phone.Move(at + new Vector2(0f, 20f), 0);
            float y = sc.ScrollVertical;
            Assert.That(y, Is.GreaterThan(20f), "the grip follows its finger");
            phone.Down(second == "the grip" ? at + new Vector2(0f, 60f) : bar.worldBound.max - new Vector2(4f, 6f), 1);
            Assert.That(sc.ScrollVertical, Is.EqualTo(y), "a second one moves nothing");
            phone.Up(1);
            Assert.That(bar.Dragging, Is.True, "nor is its end the first one's");
            phone.Move(at + new Vector2(0f, 40f), 0);
            Assert.That(sc.ScrollVertical, Is.EqualTo(2f * y).Within(0.5f), "the grip follows its finger on");
            phone.Up(0);
            Assert.That(bar.Dragging, Is.False);
        }

        /// <summary>A release has the place of the finger that moved last (WhatAPhoneSendsForATouch): a thumb that rests on
        /// the screen, or steers there, takes no other finger's tap away.</summary>
        [TestCase("a button")]
        [TestCase("a line of UiKit.OnTap")]
        public void ATapCountsWhileAnotherFingerMoves(string on)
        {
            VisualElement target;
            if (on == "a button")
            {
                target = Buttons(1)[0];
            }
            else
            {
                target = new UiPanel { name = "Line" };
                UiKit.OnTap(target, () => log.Add("ROW 0"), 0);
            }
            Placed(target, 100f, 100f, 400f, 80f);
            ScreenTree.LayOut(root);
            var thumb = new Vector2(900f, 600f);
            var at = PhoneTouch.On(target);
            phone.Down(thumb, 0);
            phone.Move(thumb + new Vector2(3f, 0f), 0);
            phone.Down(at, 1);
            phone.Move(thumb + new Vector2(0f, 9f), 0);
            phone.Up(1);
            Assert.That(log, Is.EqualTo(new[] { "ROW 0" }), "the tap counts");
            log.Clear();
            // the other way round: a finger that slid off presses nothing, though the thumb lies there by then
            phone.Down(at, 1);
            phone.Move(at + new Vector2(0f, 300f), 1);
            phone.Move(at, 0);
            phone.Up(1);
            Assert.That(log, Is.Empty, "a finger that left it is no tap");
            phone.Up(0);
            Assert.That(log, Is.Empty, "nor is one that only came to lie on it");
            AssertDarkAll("after them");
        }

        // ------------------------------------------------------------------ a finger's end that nobody tells of

        [TestCase("a slider")]
        [TestCase("the bar's grip")]
        public void AControlThatLeavesItsPageUnderTheFingerIsLetGo(string what)
        {
            var sc = ListWith("a slider", out var rows, out var start);
            var slider = (UiSlider)start;
            var bar = sc.GetVScrollBar();
            phone.TapOn(rows[0]);
            var at = what == "a slider" ? PhoneTouch.On(slider) : bar.worldBound.min + new Vector2(4f, 20f);
            phone.Down(at);
            phone.Move(at + new Vector2(6f, 3f));
            Assert.That(slider.Dragging || bar.Dragging, Is.True, what + " has the finger");
            sc.RemoveFromHierarchy();            // its page closes: the phone's back, a message that came
            phone.Frame();
            phone.Up();
            root.Add(sc);
            Show(sc);
            Assert.That(slider.Dragging, Is.False);
            Assert.That(slider.Highlighted, Is.False);
            Assert.That(bar.Dragging, Is.False);
            Assert.That(bar.GrabberStyleName, Is.EqualTo("grabber"), "not lit");
            double value = slider.Value;
            float y = sc.ScrollVertical;
            at = what == "a slider" ? PhoneTouch.On(slider) : bar.worldBound.min + new Vector2(4f, 20f);
            phone.Down(at);
            phone.Move(at + new Vector2(80f, 30f));
            if (what == "a slider")
                Assert.That(slider.Value, Is.GreaterThan(value + 5.0), "it takes the next finger");
            else
                Assert.That(sc.ScrollVertical, Is.GreaterThan(y + 20f), "it takes the next finger");
            phone.Up();
            Assert.That(slider.Dragging || bar.Dragging, Is.False);
        }

        [Test]
        public void ATapOnASliderIsATapOnItsLineAsWell()
        {
            // settings_panel.gd _prow: the row is selected by a tap on it, its control's included (the control passes it on)
            var rows = Buttons(16);
            var line = new UiPanel { name = "Line" };
            line.style.height = 56f;
            var slider = UiKit.StyledSlider(50.0, 0.0, 100.0);
            slider.style.width = 300f;
            slider.style.height = 56f;
            line.Add(slider);
            UiKit.OnTap(line, () => log.Add("line"), 0);
            rows[3] = line;
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(slider);
            Assert.That(log, Is.EqualTo(new[] { "line" }));
            log.Clear();
            var at = PhoneTouch.On(slider);
            phone.Down(at);
            phone.Move(at + new Vector2(30f, 0f));
            phone.Move(at + new Vector2(60f, 0f));
            phone.Up();
            Assert.That(log, Is.Empty, "a drag of its grip is no tap");
            phone.Tap(new Vector2(line.worldBound.xMax - 20f, line.worldBound.center.y));
            Assert.That(log, Is.EqualTo(new[] { "line" }), "beside the slider");
        }

        [Test]
        public void ALineForgetsAFingerThatIsGone()
        {
            var line = Placed(new UiPanel { name = "Line" }, 100f, 100f, 400f, 80f);
            UiKit.OnTap(line, () => log.Add("line"), 0);
            ScreenTree.LayOut(root);
            var at = PhoneTouch.On(line);
            phone.Down(at);
            line.RemoveFromHierarchy();
            phone.Up();
            root.Add(line);
            ScreenTree.LayOut(root);
            // a finger that comes from elsewhere and lifts where the lost one was
            phone.Down(at + new Vector2(0f, 200f));
            phone.Slide(at + new Vector2(2f, 0f), 4);
            phone.Up();
            Assert.That(log, Is.Empty, "it never went down on the line");
            phone.TapOn(line);
            Assert.That(log, Is.EqualTo(new[] { "line" }));
        }

        /// <summary>A page that hides under a finger at rest (an answer of the server's, a clock that ran out): UI Toolkit
        /// leaves the finger with the hidden button and tells it nothing.</summary>
        [TestCase("the button")]
        [TestCase("its page")]
        public void AButtonHiddenUnderAFingerAtRestPressesNothing(string hides)
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(rows[0]);
            log.Clear();
            phone.Down(PhoneTouch.On(rows[2]));
            var gone = hides == "the button" ? rows[2] : sc;
            UiLayout.SetVisible(gone, false);
            phone.Frames(2);
            phone.Up();
            Assert.That(log, Is.Empty, "nobody sees it: no press (BaseButton's NOTIFICATION_VISIBILITY_CHANGED)");
            UiLayout.SetVisible(gone, true);
            Show(sc);
            AssertDark(rows, "when it is back");
            phone.TapOn(rows[2]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 2" }), "and it takes the next tap");
        }

        /// <summary>WhatAPhoneSendsForATouch: it comes to the UI as a release. In Godot it is none (InputEvent.is_released is
        /// false for it), and a button presses nothing.</summary>
        [Test]
        public void ATouchThePhoneTakesAwayPressesNoButton()
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(rows[0]);
            log.Clear();
            phone.Down(PhoneTouch.On(rows[2]));
            phone.Cancel();
            Assert.That(log, Is.Empty, "the phone's own swipe began on it");
            Assert.That(sc.Dragging, Is.False, "the list has no finger");
            AssertDark(rows, "after it");
            phone.TapOn(rows[2]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 2" }), "the next tap");
            log.Clear();
            phone.Down(PhoneTouch.On(rows[1]), 0);
            phone.Down(PhoneTouch.On(rows[4]), 1);
            phone.Cancel(0, frame: false);
            phone.Cancel(1);
            Assert.That(log, Is.Empty, "two fingers of a gesture with three");
            AssertDark(rows, "after them");
            phone.TapOn(rows[4]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 4" }));
        }

        /// <summary>UI Toolkit's click wants no key held: a mouse press with Shift is nobody's, so its end beside the button is
        /// not told to the button. The button's next click counts all the same.</summary>
        [Test]
        public void APressWhoseEndTheButtonNeverHeardDoesNotCostTheNextClick()
        {
            var b = (UiButton)Placed(Buttons(1)[0], 100f, 100f, 400f, 80f);
            ScreenTree.LayOut(root);
            var on = PhoneTouch.On(b);
            Mouse(EventType.MouseDown, on, EventModifiers.Shift);
            Mouse(EventType.MouseUp, new Vector2(900f, 500f), EventModifiers.Shift);
            Assert.That(log, Is.Empty, "with Shift");
            Mouse(EventType.MouseDown, on, EventModifiers.None);
            Mouse(EventType.MouseUp, on, EventModifiers.None);
            Assert.That(log, Is.EqualTo(new[] { "ROW 0" }), "the next click");
            Assert.That(b.IsPressed(), Is.False);
        }

        void Mouse(EventType type, Vector2 at, EventModifiers keys)
        {
            var ev = new Event { type = type, button = 0, mousePosition = at, modifiers = keys };
            using (EventBase e = type == EventType.MouseDown ? (EventBase)PointerDownEvent.GetPooled(ev) : PointerUpEvent.GetPooled(ev))
                root.panel.visualTree.SendEvent(e);
        }

        [Test]
        public void AButtonThatHidesItselfIsNotLitWhenItComesBack()
        {
            var b = (UiButton)Placed(Buttons(1)[0], 100f, 100f, 400f, 80f);
            b.Pressed += () => UiLayout.SetVisible(b, false);
            ScreenTree.LayOut(root);
            phone.TapOn(b);
            Assert.That(log, Is.EqualTo(new[] { "ROW 0" }));
            UiLayout.SetVisible(b, true);
            ScreenTree.LayOut(root);
            AssertDarkAll("when it is back");
            phone.TapOn(b);
            Assert.That(log.Count, Is.EqualTo(2), "and it takes the next tap");
        }
    }
}
