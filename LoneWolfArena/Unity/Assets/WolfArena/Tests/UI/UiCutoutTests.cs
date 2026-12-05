using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.UI;

namespace WolfArena.UI.Tests
{
    /// <summary>ui.gd safe_margins, keep_clear_of_cutout and pad_clear_of_cutout against
    /// Goldens/UI/ui_screen.json "safe_margins" (13 camera cutouts on phone screens, as Godot 4.7.2 computes them
    /// in a phone build).</summary>
    public class UiCutoutTests
    {
        GameObject host;
        UiFonts fonts;
        VisualElement root;

        [SetUp]
        public void MakeAScreen()
        {
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            host = new GameObject("SceneEntry");
            fonts = new UiFonts();
            root = UiRoot.Create(host.transform, fonts).rootVisualElement;
        }

        [TearDown]
        public void DropTheScreen()
        {
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Object.DestroyImmediate(host);
            fonts.Dispose();
        }

        static List<object> Cases()
        {
            var cases = Golden.List(Golden.Load("ui_screen.json")["safe_margins"]);
            Assert.That(cases.Count, Is.EqualTo(13));
            return cases;
        }

        static Vector2 V2(object o) => new Vector2(Golden.F(Golden.List(o)[0]), Golden.F(Golden.List(o)[1]));
        static Vector2Int V2I(object o) => new Vector2Int(Golden.I(Golden.List(o)[0]), Golden.I(Golden.List(o)[1]));

        [Test]
        public void TheMarginsAreGodots()
        {
            foreach (var o in Cases())
            {
                var c = Golden.Obj(o);
                var safe = Golden.List(c["safe_area"]);   // Rect2i: x, y, width, height (screen pixels)
                var area = new RectInt(Golden.I(safe[0]), Golden.I(safe[1]), Golden.I(safe[2]), Golden.I(safe[3]));
                var got = UiKit.SafeMargins(V2(c["canvas"]).x, area, V2I(c["window_position"]), V2I(c["window"]));
                var want = V2(c["margins"]);
                Assert.That(got.x, Is.EqualTo(want.x).Within(1e-4f), (string)c["what"] + ": left");
                Assert.That(got.y, Is.EqualTo(want.y).Within(1e-4f), (string)c["what"] + ": right");
            }
        }

        [Test]
        public void TheCanvasOfEachPhoneIsThePanels()
        {
            // The live margins use the panel's width for Godot's canvas_w: within a pixel of Godot's (it floors).
            foreach (var o in Cases())
            {
                var c = Golden.Obj(o);
                var window = V2I(c["window"]);
                float panel = UiRoot.CanvasSize(window).x;
                Assert.That(panel - V2(c["canvas"]).x, Is.InRange(0f, 0.999f), (string)c["what"]);
            }
        }

        [Test]
        public void KeepClearFollowsTheMargins()
        {
            foreach (var o in Cases())
            {
                var c = Golden.Obj(o);
                UiKit.MarginsForTest = V2(c["margins"]);
                var page = new VisualElement();
                root.Add(page);
                UiKit.KeepClearOfCutout(page);
                var offsets = V2(c["keep_clear_of_cutout"]);   // Godot: offset_left, offset_right
                Assert.That(page.style.left.value.value, Is.EqualTo(offsets.x).Within(1e-4f), (string)c["what"] + ": left");
                Assert.That(page.style.right.value.value, Is.EqualTo(-offsets.y).Within(1e-4f), (string)c["what"] + ": right");
                page.RemoveFromHierarchy();
            }
        }

        [Test]
        public void PadClearPadsTheSidesItTouches()
        {
            var sides = new[] { (true, false), (true, true), (false, true) };   // make_ui.gd's order
            foreach (var o in Cases())
            {
                var c = Golden.Obj(o);
                UiKit.MarginsForTest = V2(c["margins"]);
                var pads = Golden.List(c["pad_clear_of_cutout"]);
                for (int i = 0; i < sides.Length; i++)
                {
                    var box = new VisualElement();
                    root.Add(box);
                    UiKit.PadClearOfCutout(box, sides[i].Item1, sides[i].Item2);
                    var want = V2I(pads[i]);   // Godot: margin_left, margin_right
                    string at = (string)c["what"] + ", sides " + sides[i];
                    Assert.That(box.style.paddingLeft.value.value, Is.EqualTo(want.x), at + ": left");
                    Assert.That(box.style.paddingRight.value.value, Is.EqualTo(want.y), at + ": right");
                    box.RemoveFromHierarchy();
                }
            }
        }

        [Test]
        public void AnElementShownLaterIsKeptClearWhenShown()
        {
            UiKit.MarginsForTest = new Vector2(73.333336f, 0f);
            var page = new VisualElement();
            UiKit.KeepClearOfCutout(page);
            Assert.That(page.style.left.value.value, Is.Not.EqualTo(73.333336f).Within(1e-4f), "not shown: nothing to keep clear of yet");
            root.Add(page);
            Assert.That(page.style.left.value.value, Is.EqualTo(73.333336f).Within(1e-4f), "kept clear once shown");
            Assert.That(page.style.right.value.value, Is.EqualTo(0f));
        }

        [Test]
        public void OffAPhoneThereIsNoCutout()
        {
            // Godot: a desktop build has no margins (Goldens: desktop_safe_margins); without a stand-in the
            // Editor is not a phone either.
            Assert.That(V2(Golden.Load("ui_screen.json")["desktop_safe_margins"]), Is.EqualTo(Vector2.zero));
            Assert.That(UiKit.SafeMargins(root), Is.EqualTo(Vector2.zero));
            Assert.That(UiKit.SafeMargins((VisualElement)null), Is.EqualTo(Vector2.zero));
            UiKit.MarginsForTest = new Vector2(30f, 12f);
            Assert.That(UiKit.SafeMargins(root), Is.EqualTo(new Vector2(30f, 12f)), "the stand-in, in the Editor");
        }
    }
}
