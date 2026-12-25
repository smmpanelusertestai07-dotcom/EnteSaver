using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>A button answers under the thumb (UiButton's dip): held it is drawn a little smaller at once and comes back when the
    /// finger is gone; the shortest tap still shows; the place a finger can be on does not get smaller. With a phone's own touches
    /// (PhoneTouch) and a clock the test moves.</summary>
    public class ButtonPressTests
    {
        UiFonts fonts;
        GameObject host;
        VisualElement root;
        PhoneTouch phone;
        FakeClock clock;

        [SetUp]
        public void APage()
        {
            Services.Reset();
            fonts = new UiFonts();
            clock = new FakeClock { Ms = 100000 };
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<IClock>(clock);
            host = new GameObject("PressPage");
            root = new VisualElement { name = "Page" };
            Place(root, new Rect(0f, 0f, 1280f, 720f));
            UiRoot.Create(host.transform, fonts).rootVisualElement.Add(root);
            phone = new PhoneTouch(root);
        }

        [TearDown]
        public void NoPage()
        {
            phone.Dispose();
            Object.DestroyImmediate(host);
            Services.Reset();
            fonts.Dispose();
        }

        static void Place(VisualElement e, Rect at)
        {
            e.style.position = Position.Absolute;
            e.style.left = at.x;
            e.style.top = at.y;
            e.style.width = at.width;
            e.style.height = at.height;
        }

        UiButton Button(float width, string style = "primary")
        {
            var b = UiKit.Button("PLAY", 22, style, new Vector2(width, 60f));
            Place(b, new Rect(100f, 100f, width, 60f));
            root.Add(b);
            ScreenTree.LayOut(root);
            return b;
        }

        /// <summary>`ms` go by, a frame of the button's every 10.</summary>
        void Wait(UiButton b, long ms)
        {
            for (long at = 0; at < ms; at += 10)
            {
                clock.Ms += 10;
                b.StepDip();
            }
        }

        static float Shown(UiButton b) => b.style.scale.keyword == StyleKeyword.Null ? 1f : b.style.scale.value.value.x;

        static bool DrawnHeld(UiButton b) => ((StyleBoxFlat)b.GetThemeStyleboxOverride("pressed")).BgColor != ((StyleBoxFlat)b.GetThemeStyleboxOverride("normal")).BgColor
            && b.LooksHeld;

        [Test]
        public void AHeldButtonGoesInAtOnceAndComesBack()
        {
            var b = Button(200f);
            Assert.That(Shown(b), Is.EqualTo(1f));
            phone.Down(new Vector2(200f, 130f));
            Wait(b, 10);
            Assert.That(Shown(b), Is.LessThan(1f).And.GreaterThan(UiButton.PRESS_SCALE), "on its way after the first frame");
            Wait(b, 40);
            Assert.That(Shown(b), Is.EqualTo(0.96f).Within(1e-4f), "all the way in after 0.05 s");
            Wait(b, 500);
            Assert.That(Shown(b), Is.EqualTo(0.96f).Within(1e-4f), "as long as it is held");
            Assert.That(b.LooksHeld, Is.True);
            phone.Up();
            Assert.That(b.LooksHeld, Is.False, "a long press needs no more time");
            Wait(b, 60);
            Assert.That(Shown(b), Is.LessThan(1f), "on its way back");
            Wait(b, 60);
            Assert.That(Shown(b), Is.EqualTo(1f), "back after 0.12 s");
            Assert.That(b.style.scale.keyword, Is.EqualTo(StyleKeyword.Null), "and nothing is left of it");
        }

        [TestCase(280f, 0.96f)]
        [TestCase(320f, 0.98f)]
        [TestCase(700f, 1f)]
        public void AWideButtonMovesLessAndARowNotAtAll(float width, float held)
        {
            var b = Button(width);
            phone.Down(new Vector2(200f, 130f));
            Wait(b, 60);
            Assert.That(Shown(b), Is.EqualTo(held).Within(1e-4f));
            phone.Up();
            b.PressScale = 1f;
            phone.Down(new Vector2(200f, 130f));
            Wait(b, 60);
            Assert.That(Shown(b), Is.EqualTo(1f), "a page can keep one still");
            phone.Up();
        }

        [Test]
        public void TheShortestTapIsSeen()
        {
            var b = Button(200f);
            int pressed = 0;
            b.Pressed += () => pressed++;
            phone.Down(new Vector2(200f, 130f));
            Wait(b, 10);
            phone.Up();
            Assert.That(pressed, Is.EqualTo(1), "the tap counts at once");
            Assert.That(b.IsPressed(), Is.False);
            Assert.That(DrawnHeld(b), Is.True, "but it still shows");
            Wait(b, 60);
            Assert.That(b.LooksHeld, Is.True, "0.07 s after the finger came");
            Assert.That(Shown(b), Is.EqualTo(0.96f).Within(1e-4f));
            Wait(b, 10);
            Assert.That(b.LooksHeld, Is.False, "0.08 s");
            Wait(b, 120);
            Assert.That(Shown(b), Is.EqualTo(1f));
        }

        [Test]
        public void TheFingerHasTheWholeButtonAlsoWhileItIsDrawnSmaller()
        {
            var b = Button(200f);
            phone.Down(new Vector2(101f, 130f));        // on its very edge: 3 px outside of what is drawn then
            Wait(b, 60);
            for (int i = 0; i < 4; i++)
            {
                phone.Move(new Vector2(101f + 0.4f * (i % 2), 130f));
                Wait(b, 10);
                Assert.That(b.LooksHeld, Is.True, "a thumb that rests on the edge holds it (" + i + ")");
            }
            phone.Move(new Vector2(98f, 130f));
            Wait(b, 60);
            Assert.That(b.LooksHeld, Is.False, "off it");
            Assert.That(Shown(b), Is.LessThan(1f), "coming back");
            phone.Up();
        }

        [Test]
        public void AListThatScrollsMovesNoButton()
        {
            var b = UiKit.Button("ROW", 18, "dark", new Vector2(0f, 56f));
            var more = UiKit.Button("LOW", 18, "dark", new Vector2(0f, 60f));
            var rest = UiKit.Button("REST", 18, "dark", new Vector2(0f, 900f));
            var list = new UiScroll { name = "List" };
            UiKit.StyleScroll(list);
            Place(list, new Rect(100f, 100f, 280f, 400f));
            var col = new UiBox(true) { Separation = 8 };
            UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
            list.Add(col);
            col.AddChild(b);
            col.AddChild(more);
            col.AddChild(rest);
            UiKit.DragScroll(list, col);
            root.Add(list);
            ScreenTree.LayOut(root);
            list.UpdateScrollbars();
            ScreenTree.LayOut(root);
            var at = new Vector2(200f, 130f);
            phone.Down(at);
            Wait(b, 30);
            phone.Slide(at - new Vector2(0f, 30f), 3);
            Wait(b, 60);
            Assert.That(b.IsPressed(), Is.False, "the list has the finger");
            Assert.That(Shown(b), Is.EqualTo(1f), "and the row never moved");
            phone.Up();
            Wait(b, 200);
            Assert.That(Shown(b), Is.EqualTo(1f));
            // a tap on it does move it
            phone.Down(PhoneTouch.On(more));
            Wait(more, 30);
            phone.Up();
            Wait(more, 50);
            Assert.That(Shown(more), Is.LessThan(1f), "a tap in a list shows as well");
            Wait(more, 300);
            Assert.That(Shown(more), Is.EqualTo(1f));
        }

        [Test]
        public void AButtonThatLeavesItsPageComesBackWhole()
        {
            var b = Button(200f);
            phone.Down(new Vector2(200f, 130f));
            Wait(b, 60);
            root.Remove(b);
            Assert.That(b.LooksHeld, Is.False);
            Assert.That(Shown(b), Is.EqualTo(1f));
            phone.Up();
        }

        /// <summary>A small button that stands in a big one: both hear the finger, only the small one goes in.</summary>
        [Test]
        public void AButtonInAButtonMovesAlone()
        {
            var big = Button(280f, "dark");
            var small = UiKit.Button("X", 18, "light", new Vector2(60f, 40f));
            Place(small, new Rect(200f, 10f, 60f, 40f));
            big.Add(small);
            ScreenTree.LayOut(root);
            phone.Down(PhoneTouch.On(small));
            Wait(big, 60);
            clock.Ms -= 60;
            Wait(small, 60);
            Assert.That(Shown(big), Is.EqualTo(1f));
            Assert.That(Shown(small), Is.EqualTo(0.96f).Within(1e-4f));
            phone.Up();
        }

        [Test]
        public void AFrameOfTheDipAllocatesNothing()
        {
            var b = Button(200f);
            phone.Down(new Vector2(200f, 130f));
            QuietFrame.AllocatesNothing(() =>
            {
                clock.Ms += 10;
                b.StepDip();
            }, "a held button's frame");
            phone.Up();
            QuietFrame.AllocatesNothing(() =>
            {
                clock.Ms += 1;
                b.StepDip();
            }, "a frame of its way back");
        }
    }
}
