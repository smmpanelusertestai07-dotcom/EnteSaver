using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.UI;

namespace WolfArena.UI.Tests
{
    /// <summary>The UI root against Goldens/UI/ui_screen.json "stretch" (Godot's stretch for window sizes,
    /// project.godot: 1280 x 720, canvas_items, expand).</summary>
    public class UiRootTests
    {
        static Dictionary<string, object> StretchCase(int w, int h)
        {
            foreach (var c in Golden.List(Golden.Load("ui_screen.json")["stretch"]))
            {
                var window = Golden.List(Golden.Obj(c)["window"]);
                if (Golden.I(window[0]) == w && Golden.I(window[1]) == h) return Golden.Obj(c);
            }
            Assert.Fail("ui_screen.json has no stretch case for " + w + " x " + h);
            return null;
        }

        /// <summary>The scale Unity's PanelSettings resolves for a screen (internal ResolveScale: canvas pixels
        /// per screen pixel; the panel is the screen times it).</summary>
        static float UnityResolvedScale(PanelSettings ps, float w, float h)
        {
            var resolve = typeof(PanelSettings).GetMethod("ResolveScale", BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(Rect), typeof(float) }, null);
            Assert.That(resolve, Is.Not.Null, "Unity's internal PanelSettings.ResolveScale(Rect, float) is gone: "
                + "check again how this Unity sizes a panel");
            return (float)resolve.Invoke(ps, new object[] { new Rect(0f, 0f, w, h), 96f });
        }

        PanelSettings made;

        [TearDown]
        public void DropTheMadePanel()
        {
            if (made != null) Object.DestroyImmediate(made);
            made = null;
        }

        [Test]
        public void ThePanelIsGodotsCanvas()
        {
            made = UiRoot.MakePanelSettings();
            Assert.That(made.scaleMode, Is.EqualTo(PanelScaleMode.ScaleWithScreenSize));
            Assert.That(made.referenceResolution, Is.EqualTo(new Vector2Int(1280, 720)), "project.godot viewport 1280 x 720");
            Assert.That(made.screenMatchMode, Is.EqualTo(PanelScreenMatchMode.Expand), "aspect expand");
            Assert.That(made.scale, Is.EqualTo(1f));
            Assert.That(made.themeStyleSheet, Is.SameAs(UiTheme.StyleSheet), "the theme made in code");
            Assert.That(made.clearColor, Is.False, "drawn over the camera");
            Assert.That(UiRoot.Settings, Is.SameAs(UiRoot.Settings), "one panel for the app");
        }

        [Test]
        public void MakingThePanelWritesNoAsset()
        {
            // In the Editor a new PanelSettings asks the Editor for a theme (PanelSettings.Reset), and the Editor
            // answers by writing Unity's default runtime theme into the project: an Editor-made asset, which this
            // project never has (PLAN 2.3; the panel's theme is UiTheme's, made in code).
            const string theme = "Assets/UI Toolkit/UnityThemes/UnityDefaultRuntimeTheme.tss";
            made = UiRoot.MakePanelSettings();
            Assert.That(made.themeStyleSheet, Is.SameAs(UiTheme.StyleSheet));
            Assert.That(File.Exists(theme), Is.False, "making a panel wrote " + theme);
        }

        [TestCase(1280, 720)]
        [TestCase(2400, 1080)]
        [TestCase(1600, 720)]
        public void TheScaleIsGodotsStretch(int w, int h)
        {
            var godot = StretchCase(w, h);
            var scale = Golden.List(godot["scale"]);
            var canvas = Golden.List(godot["canvas"]);
            made = UiRoot.MakePanelSettings();
            float resolved = UnityResolvedScale(made, w, h);
            Assert.That(1f / resolved, Is.EqualTo(Golden.F(scale[0])).Within(1e-5f), "screen px per canvas px, x");
            Assert.That(1f / resolved, Is.EqualTo(Golden.F(scale[1])).Within(1e-5f), "screen px per canvas px, y");
            Assert.That(w * resolved, Is.EqualTo(Golden.F(canvas[0])).Within(1e-3f), "canvas width");
            Assert.That(h * resolved, Is.EqualTo(Golden.F(canvas[1])).Within(1e-3f), "canvas height");
            Assert.That(UiRoot.Scale(new Vector2(w, h)), Is.EqualTo(Golden.F(scale[1])).Within(1e-5f));
            Assert.That(UiRoot.CanvasSize(new Vector2(w, h)).x, Is.EqualTo(Golden.F(canvas[0])).Within(1e-3f));
            Assert.That(UiRoot.CanvasSize(new Vector2(w, h)).y, Is.EqualTo(Golden.F(canvas[1])).Within(1e-3f));
        }

        [Test]
        public void EveryGodotWindowIsWithinAPixel()
        {
            // Godot rounds the grown side of the canvas down to whole pixels (2408 x 1080: 1605, not 1605.33).
            made = UiRoot.MakePanelSettings();
            var cases = Golden.List(Golden.Load("ui_screen.json")["stretch"]);
            Assert.That(cases.Count, Is.EqualTo(11));
            foreach (var o in cases)
            {
                var c = Golden.Obj(o);
                var window = Golden.List(c["window"]);
                float w = Golden.F(window[0]), h = Golden.F(window[1]);
                var canvas = Golden.List(c["canvas"]);
                var scale = Golden.List(c["scale"]);
                string at = w + " x " + h;
                float resolved = UnityResolvedScale(made, w, h);
                Assert.That(1f / resolved, Is.EqualTo(Golden.F(scale[1])).Within(1e-5f), at + ": scale");
                Assert.That(w * resolved - Golden.F(canvas[0]), Is.InRange(0f, 0.999f), at + ": canvas width");
                Assert.That(h * resolved - Golden.F(canvas[1]), Is.InRange(0f, 0.999f), at + ": canvas height");
                var ours = UiRoot.CanvasSize(new Vector2(w, h));
                Assert.That(ours.x, Is.EqualTo(w * resolved).Within(1e-3f), at + ": CanvasSize is the panel");
                Assert.That(ours.y, Is.EqualTo(h * resolved).Within(1e-3f), at + ": CanvasSize is the panel");
            }
        }

        [Test]
        public void NoScreenHasNoCanvas()
        {
            Assert.That(UiRoot.CanvasSize(Vector2.zero), Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void ASceneGetsOneDocumentWithTheThemeAtItsRoot()
        {
            var host = new GameObject("SceneEntry");
            var fonts = new UiFonts();
            try
            {
                var doc = UiRoot.Create(host.transform, fonts);
                Assert.That(doc.gameObject.name, Is.EqualTo("UI"));
                Assert.That(doc.transform.parent, Is.SameAs(host.transform));
                Assert.That(doc.panelSettings, Is.SameAs(UiRoot.Settings));
                Assert.That(host.GetComponentsInChildren<UIDocument>().Length, Is.EqualTo(1));
                var root = doc.rootVisualElement;
                Assert.That(root, Is.Not.Null);
                var s = root.style;
                Assert.That(s.position.value, Is.EqualTo(Position.Absolute), "the whole canvas");
                Assert.That(s.left.value.value, Is.EqualTo(0f));
                Assert.That(s.top.value.value, Is.EqualTo(0f));
                Assert.That(s.right.value.value, Is.EqualTo(0f));
                Assert.That(s.bottom.value.value, Is.EqualTo(0f));
                Assert.That(s.unityFontDefinition.value.fontAsset, Is.SameAs(fonts.FontAsset("bold")), "ui.gd's default kind");
                Assert.That(s.unityFontStyleAndWeight.value, Is.EqualTo(FontStyle.Normal));
                Assert.That(s.fontSize.value.value, Is.EqualTo(16f), "Godot's default_font_size");
                Assert.That(s.color.value, Is.EqualTo(Color.white), "Godot's Label font_color");
                Assert.That(s.unityTextAlign.value, Is.EqualTo(TextAnchor.UpperLeft));
                Assert.That(s.whiteSpace.value, Is.EqualTo(WhiteSpace.NoWrap), "a Label does not wrap by default");
            }
            finally
            {
                Object.DestroyImmediate(host);
                fonts.Dispose();
            }
        }
    }
}
