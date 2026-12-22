using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// A finger on a scrolling list (UiScroll, ui.gd drag_scroll), with a phone's own events on a real panel
    /// (PhoneTouch). On a phone every touch comes as a move to its place and then a press, and an element that takes the
    /// pointer (a button, a slider, a field) is the only one that hears its release: the list has to know that the
    /// finger is up all the same, or the next touch's move counts as a drag from the last one's place (the list jumps
    /// and that touch presses nothing).
    /// </summary>
    public partial class ListTouchTests
    {
        UiFonts fonts;
        GameObject host, plain;
        PanelSettings plainPanel;
        VisualElement root;
        PhoneTouch phone;
        readonly List<string> log = new List<string>();

        [SetUp]
        public void APage()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<IClock>(new FakeClock { Ms = 100000 });
            host = new GameObject("TouchPage");
            root = new VisualElement { name = "Page" };
            root.style.position = Position.Absolute;
            root.style.left = 0f;
            root.style.top = 0f;
            root.style.width = 1280f;
            root.style.height = 720f;
            UiRoot.Create(host.transform, fonts).rootVisualElement.Add(root);
            phone = new PhoneTouch(root);
            log.Clear();
        }

        [TearDown]
        public void NoPage()
        {
            phone.Dispose();
            Object.DestroyImmediate(host);
            if (plain != null)
                Object.DestroyImmediate(plain);
            if (plainPanel != null)
                Object.DestroyImmediate(plainPanel);
            Services.Reset();
            fonts.Dispose();
        }

        /// <summary>A list of `rows` at `at`, 400 px high, as the pages make theirs (style_scroll, drag_scroll).</summary>
        UiScroll List(Rect at, params VisualElement[] rows)
        {
            var sc = new UiScroll { name = "List" };
            UiKit.StyleScroll(sc);
            sc.style.position = Position.Absolute;
            sc.style.left = at.x;
            sc.style.top = at.y;
            sc.style.width = at.width;
            sc.style.height = at.height;
            var col = new UiBox(true) { name = "Rows", Separation = 8 };
            UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
            sc.Add(col);
            foreach (var r in rows)
                col.AddChild(r);
            UiKit.DragScroll(sc, col);
            return sc;
        }

        /// <summary>The page laid out, its lists' bars set.</summary>
        void Show(params UiScroll[] lists)
        {
            ScreenTree.LayOut(root);
            foreach (var sc in lists)
                sc.UpdateScrollbars();
            ScreenTree.LayOut(root);
        }

        static readonly Rect PLACE = new Rect(100f, 100f, 500f, 400f);

        /// <summary>Buttons "ROW 0" ... (56 px high, 64 apart), each logging its press.</summary>
        VisualElement[] Buttons(int n, string name = "ROW ")
        {
            var rows = new VisualElement[n];
            for (int i = 0; i < n; i++)
            {
                string called = name + i.ToString(CultureInfo.InvariantCulture);
                var b = UiKit.Button(called, 18, "dark", new Vector2(0f, 56f));
                b.name = called;
                b.Pressed += () => log.Add(called);
                rows[i] = b;
            }
            return rows;
        }

        static void AssertDark(VisualElement[] rows, string when)
        {
            foreach (var r in rows)
                if (r is UiButton b)
                    Assert.That((b.IsPressed(), b.IsHovered(), b.GetDrawMode()),
                        Is.EqualTo((false, false, b.Disabled ? UiButton.DrawMode.Disabled : UiButton.DrawMode.Normal)), b.name + " is not lit " + when);
        }

        // ------------------------------------------------------------------ what a phone sends

        /// <summary>The phone's screen with an empty panel over the app's: none of the app's controls are on it.</summary>
        VisualElement PlainPanel()
        {
            phone.Dispose();
            plainPanel = UiRoot.MakePanelSettings();
            plainPanel.sortingOrder = UiRoot.Settings.sortingOrder + 1f;
            plain = new GameObject("PlainPanel");
            plain.SetActive(false);
            var doc = plain.AddComponent<UIDocument>();
            doc.panelSettings = plainPanel;
            plain.SetActive(true);
            var page = new VisualElement { name = "PlainPage" };
            page.style.position = Position.Absolute;
            page.style.left = 0f;
            page.style.top = 0f;
            page.style.width = 1280f;
            page.style.height = 720f;
            doc.rootVisualElement.Add(page);
            phone = new PhoneTouch(page);
            return page.panel.visualTree;
        }

        /// <summary>Every event of a finger that comes to `panel` (a panel's root), in words.</summary>
        static List<string> Events(VisualElement panel)
        {
            var got = new List<string>();
            string At(Vector3 p) => " (" + Mathf.Round(p.x).ToString(CultureInfo.InvariantCulture) + ", " + Mathf.Round(p.y).ToString(CultureInfo.InvariantCulture) + ")";
            panel.RegisterCallback<PointerMoveEvent>(e => got.Add("move " + e.pointerId + At(e.position) + " buttons " + e.pressedButtons), TrickleDown.TrickleDown);
            panel.RegisterCallback<PointerDownEvent>(e => got.Add("down " + e.pointerId + At(e.position) + " buttons " + e.pressedButtons), TrickleDown.TrickleDown);
            panel.RegisterCallback<PointerUpEvent>(e => got.Add("up " + e.pointerId + At(e.position) + " buttons " + e.pressedButtons), TrickleDown.TrickleDown);
            panel.RegisterCallback<PointerCancelEvent>(e => got.Add("cancel " + e.pointerId), TrickleDown.TrickleDown);
            return got;
        }

        /// <summary>(On a panel without the app's controls: on theirs a finger's second press is taken away before anybody
        /// hears of it, TheAppHearsAFingersPressOnce.)</summary>
        [Test]
        public void WhatAPhoneSendsForATouch()
        {
            var got = Events(PlainPanel());
            phone.Tap(new Vector2(200f, 300f));
            Assert.That(got, Is.EqualTo(new[] { "down 1 (200, 300) buttons 1", "up 1 (200, 300) buttons 0" }), "the first touch after the start");
            got.Clear();
            phone.Tap(new Vector2(220f, 140f));
            Assert.That(got, Is.EqualTo(new[] { "move 1 (220, 140) buttons 0", "down 1 (220, 140) buttons 1", "up 1 (220, 140) buttons 0" }),
                "every later one: a move to its place with no button held, by the same pointer, before the press");
            got.Clear();
            phone.Down(new Vector2(220f, 140f));
            phone.Move(new Vector2(225f, 160f));
            phone.Move(new Vector2(225f, 180f));
            phone.Up();
            Assert.That(got, Is.EqualTo(new[] { "down 1 (220, 140) buttons 1", "move 1 (225, 160) buttons 1", "down 1 (225, 160) buttons 1", "move 1 (225, 180) buttons 1", "up 1 (225, 180) buttons 0" }),
                "a finger that moves: its press comes once more with its first move");
            got.Clear();
            phone.Down(new Vector2(225f, 180f));
            phone.Cancel();
            Assert.That(got, Is.EqualTo(new[] { "down 1 (225, 180) buttons 1", "up 1 (225, 180) buttons 0" }), "a touch the phone takes away comes as a release");
            got.Clear();
            phone.Down(new Vector2(200f, 200f), 0);
            phone.Down(new Vector2(400f, 200f), 1);
            phone.Move(new Vector2(210f, 210f), 0, frame: false);
            phone.Move(new Vector2(410f, 210f), 1);
            phone.Up(0);
            phone.Up(1);
            Assert.That(got, Is.EqualTo(new[]
            {
                "move 1 (200, 200) buttons 0", "down 1 (200, 200) buttons 1", "move 2 (400, 200) buttons 0", "down 2 (400, 200) buttons 1",
                "move 1 (210, 210) buttons 1", "down 1 (210, 210) buttons 1", "move 2 (410, 210) buttons 1", "down 2 (410, 210) buttons 1",
                "up 1 (410, 210) buttons 0", "up 2 (410, 210) buttons 0",
            }), "two fingers: a release has the place of the finger that moved last");
        }

        // ------------------------------------------------------------------ every tap counts

        [Test]
        public void EveryTapPressesTheButtonUnderItAndTheListStaysWhereItIs()
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            foreach (int i in new[] { 0, 5, 1, 4, 2, 5, 0, 3 })
            {
                log.Clear();
                phone.TapOn(rows[i]);
                Assert.That(log, Is.EqualTo(new[] { rows[i].name }), "a tap on " + rows[i].name);
                Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "the list stays where it is (" + rows[i].name + ")");
                Assert.That(sc.Dragging, Is.False, "the list has no finger after it");
            }
            AssertDark(rows, "after the taps");
        }

        /// <summary>What was tapped before: its row, and what the tap does there.</summary>
        static readonly string[] TAPPED = { "a button", "a button that is off", "a slider", "a field", "a line of UiKit.OnTap", "a plate", "the gap between the rows", "the bar's grip", "the bar's groove" };

        [TestCaseSource(nameof(TAPPED))]
        public void TheTapAfterATapOnAnythingElseCounts(string what)
        {
            var rows = new List<VisualElement>(Buttons(14));
            Vector2? at = null;
            VisualElement first = null;
            switch (what)
            {
                case "a button":
                    first = UiKit.Button("FIRST", 18, "dark", new Vector2(0f, 56f));
                    ((UiButton)first).Pressed += () => log.Add("first");
                    break;
                case "a button that is off":
                    first = UiKit.Button("FIRST", 18, "dark", new Vector2(0f, 56f));
                    ((UiButton)first).Disabled = true;
                    break;
                case "a slider":
                    var slider = UiKit.StyledSlider(10.0, 0.0, 100.0);
                    slider.style.height = 56f;
                    slider.ValueChanged += v => log.Add("first");
                    first = slider;
                    break;
                case "a field":
                    first = new UiLineEdit { name = "Field", Text = "typed" };
                    first.style.height = 56f;
                    break;
                case "a line of UiKit.OnTap":
                    first = new UiPanel { name = "Line" };
                    first.style.height = 56f;
                    UiKit.OnTap(first, () => log.Add("first"));
                    break;
                case "a plate":
                    first = new UiPanel { name = "Plate" };
                    first.style.height = 56f;
                    break;
                default:
                    first = UiKit.Button("FIRST", 18, "dark", new Vector2(0f, 56f));
                    break;
            }
            rows.Insert(0, first);
            var sc = List(PLACE, rows.ToArray());
            root.Add(sc);
            Show(sc);
            var bar = sc.GetVScrollBar();
            if (what == "the gap between the rows")
                at = new Vector2(300f, 100f + 56f + 4f);
            else if (what == "the bar's grip")
                at = bar.worldBound.min + new Vector2(4f, 20f);
            else if (what == "the bar's groove")
                at = bar.worldBound.max - new Vector2(4f, 10f);
            // the first touch after the start, then another height
            phone.TapOn(rows[4]);
            log.Clear();
            phone.Tap(at ?? PhoneTouch.On(first));
            if (first != null && what != "a button that is off" && what != "a plate" && what != "a field" && at == null)
                Assert.That(log, Is.EqualTo(new[] { "first" }), "the tap on " + what);
            float place = sc.ScrollVertical;
            if (what != "the bar's groove")
                Assert.That(place, Is.EqualTo(0f), what + " moves nothing");
            log.Clear();
            var next = rows[what == "the bar's groove" ? 9 : 3];
            phone.TapOn(next);
            Assert.That(log, Is.EqualTo(new[] { next.name }), "the tap after one on " + what);
            Assert.That(sc.ScrollVertical, Is.EqualTo(place), "the list stays where it is");
            Assert.That(bar.Dragging, Is.False);
            Assert.That(sc.Dragging, Is.False);
            AssertDark(rows.ToArray(), "after the taps");
        }

        [Test]
        public void ATapThatEndsOutsideTheButtonPressesNothingAndTheNextOneCounts()
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            var edge = new Vector2(300f, rows[2].worldBound.yMax - 3f);
            phone.TapOn(rows[0]);
            log.Clear();
            phone.Down(edge);
            phone.Move(edge + new Vector2(0f, 8f));     // off the button, still inside the dead zone
            Assert.That(((UiButton)rows[2]).GetDrawMode(), Is.Not.EqualTo(UiButton.DrawMode.Pressed), "the finger left it");
            phone.Up();
            Assert.That(log, Is.Empty, "no press outside the button");
            phone.TapOn(rows[4]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 4" }), "the next tap");
            // sideways, out of the list altogether (no drag: a vertical list)
            log.Clear();
            phone.Down(PhoneTouch.On(rows[1]));
            phone.Slide(new Vector2(900f, rows[1].worldBound.center.y), 6);
            phone.Up();
            Assert.That(log, Is.Empty, "no press beside the list");
            phone.TapOn(rows[5]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 5" }), "the tap after it");
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f));
            AssertDark(rows, "after the taps");
        }

        [Test]
        public void ATouchThatEndsBesideTheListAfterNoOneTookItIsOver()
        {
            var rows = Buttons(14);
            var plate = new UiPanel { name = "Plate" };
            plate.style.height = 56f;
            rows[0] = plate;
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(rows[3]);
            log.Clear();
            phone.Down(new Vector2(596f - 12f, 128f));   // on the plate, near the list's right edge
            phone.Slide(new Vector2(700f, 128f), 4);
            phone.Up();
            Assert.That(sc.Dragging, Is.False, "the finger came up beside the list: the list has none");
            phone.TapOn(rows[5]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 5" }));
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f));
        }

        [Test]
        public void TwoFingers()
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(rows[0]);
            log.Clear();
            phone.Down(PhoneTouch.On(rows[1]), 0);
            phone.Down(PhoneTouch.On(rows[4]), 1);
            phone.Up(0);
            phone.Up(1);
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "two fingers put down and lifted: no drag");
            Assert.That(sc.Dragging, Is.False);
            log.Clear();
            phone.TapOn(rows[5]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 5" }), "the tap after two fingers");
            // the second finger stays while the first one comes back
            phone.Down(PhoneTouch.On(rows[1]), 0);
            phone.Down(PhoneTouch.On(rows[4]), 1);
            phone.Up(0);
            phone.Down(PhoneTouch.On(rows[2]), 0);
            phone.Up(1);
            phone.Up(0);
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f));
            log.Clear();
            phone.TapOn(rows[3]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 3" }));
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f));
            AssertDark(rows, "after them");
        }

        [Test]
        public void ASecondFingerDoesNotMoveTheListOfTheFirst()
        {
            var rows = Buttons(14);
            var plate = new UiPanel { name = "Plate" };
            plate.style.height = 56f;
            rows[1] = plate;
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            var at = PhoneTouch.On(plate);
            phone.Down(at, 0);
            phone.Down(new Vector2(900f, 480f), 1);     // beside the list
            // both move a little, in one frame
            phone.Move(at + new Vector2(0f, 3f), 0, frame: false);
            phone.Move(new Vector2(900f, 470f), 1);
            phone.Move(at + new Vector2(0f, 5f), 0);
            phone.Move(new Vector2(900f, 200f), 1);
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "5 px of the list's own finger: no drag");
            Assert.That(sc.Dragging, Is.True, "it is still down");
            phone.Move(at + new Vector2(0f, -20f), 0);
            Assert.That(sc.ScrollVertical, Is.EqualTo(25f).Within(0.01f), "25 px, past the dead zone: the list follows");
            phone.Up(1);
            Assert.That(sc.Dragging, Is.True, "the other finger's end is not the list's");
            phone.Move(at + new Vector2(0f, -30f), 0);
            Assert.That(sc.ScrollVertical, Is.EqualTo(35f).Within(0.01f));
            phone.Up(0);
            Assert.That(sc.Dragging, Is.False, "up, and no physics tick since: no glide");
        }

        [Test]
        public void AButtonThatIsSwitchedOffUnderTheFinger()
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(rows[0]);
            log.Clear();
            phone.Down(PhoneTouch.On(rows[2]));
            ((UiButton)rows[2]).Disabled = true;    // (an answer of the server's, a count that ran out)
            phone.Frame();
            phone.Up();
            Assert.That(log, Is.Empty, "a button that is off presses nothing");
            Assert.That(sc.Dragging, Is.False, "the list knows that the finger is up");
            phone.TapOn(rows[5]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 5" }));
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f));
            AssertDark(rows, "after them");
        }

        [Test]
        public void AFingerThatIsDownWhenTheAppGoesAwayIsGone([Values("a button", "a slider", "a plate", "the grip", "the list")] string held)
        {
            var rows = Buttons(14);
            var slider = UiKit.StyledSlider(10.0, 0.0, 100.0);
            slider.style.height = 56f;
            rows[6] = slider;
            var plate = new UiPanel { name = "Plate" };
            plate.style.height = 56f;
            rows[5] = plate;
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            var bar = sc.GetVScrollBar();
            phone.TapOn(rows[0]);
            log.Clear();
            switch (held)
            {
                case "a button": phone.Down(PhoneTouch.On(rows[4])); break;
                case "a slider": phone.Down(slider.worldBound.min + new Vector2(60f, 10f)); break;
                case "a plate": phone.Down(PhoneTouch.On(plate)); break;
                case "the grip": phone.Down(bar.worldBound.min + new Vector2(4f, 20f)); break;
                case "the list":
                    phone.Down(PhoneTouch.On(plate));
                    phone.Slide(new Vector2(350f, 250f), 5);
                    Assert.That(sc.ScrollVertical, Is.GreaterThan(0f), "the list follows the finger");
                    break;
            }
            float place = sc.ScrollVertical;
            phone.LoseTheFocus();
            Assert.That(sc.Dragging, Is.False, "the list has no finger while the app is away");
            Assert.That(bar.Dragging, Is.False, "nor has its bar");
            Assert.That(slider.Dragging, Is.False, "nor a slider");
            AssertDark(rows, "while the app is away");
            Assert.That(log, Is.Empty, "a finger the app lost is no tap");
            phone.GetTheFocus();
            phone.Frame();
            Assert.That(sc.ScrollVertical, Is.EqualTo(place));
            int first = Mathf.CeilToInt(place / 64f) + 3;   // two buttons in view, wherever the list was dragged to
            var one = rows[first];
            var other = rows[first + 1];
            phone.TapOn(one);
            Assert.That(log, Is.EqualTo(new[] { one.name }), "the first tap after the app is back");
            phone.TapOn(one);
            Assert.That(log, Is.EqualTo(new[] { one.name, one.name }), "and the second");
            phone.TapOn(other);
            Assert.That(log, Is.EqualTo(new[] { one.name, one.name, other.name }));
            Assert.That(sc.ScrollVertical, Is.EqualTo(place), "the list stays where it was");
            AssertDark(rows, "after the taps");
        }

        [Test]
        public void ThePageGoesAwayUnderTheFinger([Values("closed by its button", "taken off", "hidden")] string how)
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.TapOn(rows[0]);
            log.Clear();
            if (how == "closed by its button")
            {
                ((UiButton)rows[1]).Pressed += () => sc.RemoveFromHierarchy();
                phone.TapOn(rows[1]);
                Assert.That(log, Is.EqualTo(new[] { "ROW 1" }));
                Assert.That(sc.panel, Is.Null, "the button closed the page");
            }
            else
            {
                phone.Down(PhoneTouch.On(rows[1]));
                if (how == "taken off")
                    sc.RemoveFromHierarchy();
                else
                    UiLayout.SetVisible(sc, false);
                phone.Frame();
                if (how == "taken off")
                    Assert.That(sc.Dragging, Is.False, "off the page: no finger");
                phone.Move(new Vector2(300f, 330f));
                phone.Up();
                Assert.That(log, Is.Empty, "no press on a page that is gone");
            }
            Assert.That(sc.Dragging, Is.False);
            // the page comes back (a panel keeps its pages)
            if (sc.panel == null)
                root.Add(sc);
            UiLayout.SetVisible(sc, true);
            Show(sc);
            AssertDark(rows, "when the page is back");
            log.Clear();
            phone.TapOn(rows[4]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 4" }), "the first tap on the page that is back");
            phone.TapOn(rows[2]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 4", "ROW 2" }));
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f));
            log.Clear();
            phone.TapOn(rows[1]);
            Assert.That(log, Is.EqualTo(new[] { "ROW 1" }), "the button the finger was on takes a press again");
        }

        [Test]
        public void AListInAPopupOverAnotherList()
        {
            var under = Buttons(14, "UNDER ");
            var below = List(PLACE, under);
            root.Add(below);
            var popup = new UiPanel { name = "Popup" };
            popup.style.position = Position.Absolute;
            popup.style.left = 60f;
            popup.style.top = 60f;
            popup.style.width = 620f;
            popup.style.height = 500f;
            var over = Buttons(14, "OVER ");
            var above = List(new Rect(40f, 40f, 500f, 400f), over);
            popup.Add(above);
            Show(below);
            phone.TapOn(under[0]);
            phone.TapOn(under[4]);
            Assert.That(log, Is.EqualTo(new[] { "UNDER 0", "UNDER 4" }));
            // a button of the list below opens the popup, a button of its list closes it
            ((UiButton)under[3]).Pressed += () => root.Add(popup);
            ((UiButton)over[5]).Pressed += () => popup.RemoveFromHierarchy();
            log.Clear();
            phone.TapOn(under[3]);
            Show(below, above);
            phone.TapOn(over[1]);
            phone.TapOn(over[4]);
            phone.TapOn(over[5]);
            Assert.That(popup.panel, Is.Null, "closed");
            Show(below);
            phone.TapOn(under[1]);
            phone.TapOn(under[5]);
            Assert.That(log, Is.EqualTo(new[] { "UNDER 3", "OVER 1", "OVER 4", "OVER 5", "UNDER 1", "UNDER 5" }), "every tap counted");
            Assert.That((below.ScrollVertical, above.ScrollVertical), Is.EqualTo((0f, 0f)), "no list moved");
            AssertDark(under, "after them");
            AssertDark(over, "after them");
        }

        [Test]
        public void AMouse()
        {
            var rows = Buttons(14);
            var sc = List(PLACE, rows);
            root.Add(sc);
            Show(sc);
            phone.MouseTo(new Vector2(900f, 300f));     // (its first word only tells where it is)
            foreach (int i in new[] { 0, 4, 1, 5 })
            {
                log.Clear();
                phone.MouseTo(PhoneTouch.On(rows[i]));
                Assert.That(((UiButton)rows[i]).IsHovered(), Is.True, "the mouse is over it");
                phone.MouseDown();
                phone.MouseUp();
                Assert.That(log, Is.EqualTo(new[] { rows[i].name }), "a click on " + rows[i].name);
                Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "the list stays where it is");
            }
            // it drags the list with its button held only (project.godot emulates a touch from the mouse)
            phone.MouseTo(new Vector2(300f, 160f));
            Assert.That(sc.ScrollVertical, Is.EqualTo(0f), "a mouse that moves with no button held drags nothing");
            Assert.That(sc.Dragging, Is.False);
        }
    }
}
