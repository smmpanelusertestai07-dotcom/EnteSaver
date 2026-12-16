using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// Godot's focus on a press (UiFocus): Godot 4.7.2, measured headless with a LineEdit holding the focus and real
    /// presses pushed through its viewport, keeps the field's focus on a press on a FOCUS_NONE button (and still runs
    /// the button), on a Panel (MOUSE_FILTER_STOP), on a PASS child of a FOCUS_NONE button and on nothing, and moves it
    /// to a focusable Button (Godot's Button.new(), FOCUS_ALL) and to a focusable container through its PASS child.
    /// Here the same presses, as a finger and as the mouse send them, through the app's panel by position.
    /// </summary>
    public class UiFocusTests
    {
        UiFonts fonts;
        FakeAudio audio;
        FakeClock clock;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            fonts = new UiFonts();
            audio = new FakeAudio();
            clock = new FakeClock { Ms = 1000 };
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<IClock>(clock);
        }

        [TearDown]
        public void DropTheServices()
        {
            Services.Reset();
            fonts.Dispose();
        }

        /// <summary>A scene's UI on the app's panel (UiRoot.Create) with the probe's controls: a field typing, a
        /// FOCUS_NONE button (ui.gd's buttons) with a PASS part, a Panel, a focusable Button, a second field; the
        /// canvas around them is empty.</summary>
        sealed class Scene : IDisposable
        {
            readonly GameObject host = new GameObject("FocusHost");
            public readonly VisualElement Root;
            public readonly UiLineEdit Field = new UiLineEdit { name = "Field" };
            public readonly UiLineEdit Other = new UiLineEdit { name = "OtherField" };
            public readonly UiButton NoFocus;
            public readonly VisualElement Part = new VisualElement { name = "Part" };
            public readonly UiPanelBox Plate = new UiPanelBox { name = "Plate" };
            public readonly UiButton Focusable = new UiButton { name = "Focusable", text = "FOCUSABLE" };
            public int NoFocusPresses;

            public Scene(UiFonts fonts)
            {
                Root = UiRoot.Create(host.transform, fonts).rootVisualElement;
                NoFocus = UiKit.Button("OK", 22, "primary", new Vector2(160f, 56f));
                NoFocus.name = "NoFocus";
                NoFocus.Pressed += () => NoFocusPresses++;
                UiLayout.SetMouseFilter(Part, UiLayout.MOUSE_FILTER_PASS);
                NoFocus.Add(Part);
                Place(Field, 100f, 100f, 300f, 50f);
                Place(NoFocus, 500f, 100f, 160f, 56f);
                Place(Part, 0f, 0f, 40f, 56f);
                Place(Plate, 100f, 300f, 300f, 100f);
                Place(Focusable, 500f, 300f, 160f, 56f);
                Place(Other, 100f, 500f, 300f, 50f);
                foreach (var e in new VisualElement[] { Field, NoFocus, Plate, Focusable, Other })
                    Root.Add(e);
                ScreenTree.LayOut(Root);
            }

            static void Place(VisualElement e, float x, float y, float w, float h)
            {
                e.style.position = Position.Absolute;
                e.style.left = x;
                e.style.top = y;
                e.style.width = w;
                e.style.height = h;
            }

            public VisualElement Focused => Root.panel.focusController.focusedElement as VisualElement;

            public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
        }

        [Test]
        public void TheAppsPanelKeepsGodotsFocus()
        {
            using var s = new Scene(fonts);
            Assert.That(UiFocus.Watches(s.Root.panel), Is.True, "UiRoot.Create: the scene's panel keeps Godot's focus");
            var kb = KeyboardLift.Ensure(fonts);
            try
            {
                Assert.That(kb.panel, Is.SameAs(s.Root.panel), "the typing bar's layer is on the same panel");
                Assert.That(UiFocus.Watches(kb.panel), Is.True);
            }
            finally
            {
                KeyboardLift.ResetForTests();
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void APressWhereNoControlTakesTheFocusLeavesTheFieldTyping(bool touch)
        {
            using var s = new Scene(fonts);
            var cases = new (string what, Vector2 at, VisualElement lands)[]
            {
                ("a FOCUS_NONE button", s.NoFocus.worldBound.center, s.NoFocus),
                ("a PASS part of a FOCUS_NONE button", s.Part.worldBound.center, s.Part),
                ("a Panel (MOUSE_FILTER_STOP)", s.Plate.worldBound.center, s.Plate),
                ("nothing", new Vector2(1000f, 650f), null),
            };
            foreach (var c in cases)
            {
                s.Field.Focus();
                Assert.That(s.Field.HasFocus, Is.True, c.what + ": the field types");
                var picked = Press.Picked(s.Root, c.at);
                if (c.lands != null)
                    Assert.That(picked, Is.SameAs(c.lands), c.what + ": the press lands on it");
                else
                    Assert.That(picked == null || picked == s.Root || !(picked is UiButton || picked is UiLineEdit || picked is UiPanelBox), Is.True,
                        "nothing there (" + picked?.name + ")");
                int before = s.NoFocusPresses;
                Press.Tap(s.Root, c.at, touch);
                Assert.That(s.Field.HasFocus, Is.True, c.what + ": the field keeps the focus, as in Godot");
                if (c.lands == s.NoFocus)
                    Assert.That(s.NoFocusPresses, Is.EqualTo(before + 1), "the FOCUS_NONE button still runs");
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void APressOnAControlThatTakesTheFocusMovesIt(bool touch)
        {
            using var s = new Scene(fonts);
            Press.TapOn(s.Field, touch);
            Assert.That(s.Field.HasFocus, Is.True, "a tap on a field gives it the focus (from none)");
            Press.TapOn(s.Other, touch);
            Assert.That(s.Other.HasFocus && !s.Field.HasFocus, Is.True, "a tap on another field moves the typing there");
            Press.TapOn(s.Focusable, touch);
            Assert.That(s.Focused, Is.SameAs(s.Focusable), "a focusable Button (Godot's Button.new()) takes it");
            Assert.That(s.Other.HasFocus, Is.False);
        }

        [Test]
        public void TheWalkIsGodots()
        {
            Assert.That(UiFocus.KeepsFocus(null), Is.True, "a press on nothing");
            var none = UiKit.Button("OK", 22, "primary", new Vector2(160f, 56f));
            Assert.That(none.focusable, Is.False, "ui.gd's button: focus_mode FOCUS_NONE");
            Assert.That(UiFocus.KeepsFocus(none), Is.True, "a FOCUS_NONE button, which stops the mouse");
            var all = new UiButton();
            Assert.That(all.focusable, Is.True, "Button.new(): FOCUS_ALL");
            Assert.That(UiFocus.KeepsFocus(all), Is.False, "a focusable button takes it");
            var pass = new UiBox(true);
            all.Add(pass);
            Assert.That(UiLayout.GetMouseFilter(pass), Is.EqualTo(UiLayout.MOUSE_FILTER_PASS));
            Assert.That(UiFocus.KeepsFocus(pass), Is.False, "the walk goes on through a PASS control to the one that takes it");
            var stop = new UiPanelBox();
            all.Add(stop);
            Assert.That(UiFocus.KeepsFocus(stop), Is.True, "a control that stops the mouse ends the walk");
            var field = new UiLineEdit();
            Assert.That(UiFocus.KeepsFocus(field), Is.False, "a field takes it");
            var inner = field.Q<TextElement>();
            Assert.That(inner, Is.Not.Null, "the field's own text part");
            Assert.That(UiFocus.KeepsFocus(inner), Is.False, "whichever part of the field is pressed");
        }
    }
}
