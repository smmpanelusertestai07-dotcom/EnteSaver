using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using WolfArena.App;
using WolfArena.Core;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the bootstrap scene as the APK starts it, held on its own screen (no hand-off) and without
    /// the live server call.
    /// </summary>
    public class BootstrapSceneTests
    {
        [UnitySetUp]
        public IEnumerator LoadTheScene()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
            Bootstrap.HandOff = false;
            yield return SceneManager.LoadSceneAsync(SceneNames.Bootstrap, LoadSceneMode.Single);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Bootstrap.HandOff = true;
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = true;
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShowsTheGodotBootSplash()
        {
            // project.godot application/boot_splash: assets/ui/boot_splash.png at its own pixel size (stretch_mode 0,
            // Disabled), centred, on bg_color (0.05, 0.05, 0.07), and nothing else (no title, no version).
            var boot = Object.FindAnyObjectByType<Bootstrap>();
            Assert.That(boot, Is.Not.Null, "the scene has the Bootstrap");
            var splash = boot.Splash;
            Assert.That(splash, Is.Not.Null, "the boot splash (Resources/Boot/boot_splash.png)");
            Assert.That(splash.texture.name, Is.EqualTo("boot_splash"));
            Assert.That(splash.texture.width, Is.EqualTo(512), "the Godot game's 512 x 512 image");
            Assert.That(splash.texture.height, Is.EqualTo(512));
            Assert.That(splash.texture.mipmapCount, Is.EqualTo(1), "imported as Godot draws it: no mipmaps");
            Assert.That(splash.color, Is.EqualTo(Color.white), "drawn as it is");
            Assert.That(splash.canvas.GetComponent<CanvasScaler>().uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ConstantPixelSize));
            Assert.That(splash.canvas.scaleFactor, Is.EqualTo(1f), "one canvas unit is one screen pixel");
            Assert.That(splash.rectTransform.rect.size, Is.EqualTo(new Vector2(512f, 512f)), "its own pixel size");
            Assert.That(splash.rectTransform.anchorMin, Is.EqualTo(new Vector2(0.5f, 0.5f)), "centred");
            Assert.That(splash.rectTransform.anchorMax, Is.EqualTo(new Vector2(0.5f, 0.5f)));
            Assert.That(splash.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
            Assert.That(boot.GetComponentsInChildren<Text>(true), Is.Empty, "no text: the version goes to the log");
            var camera = Camera.main;
            Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
            Assert.That(camera.backgroundColor == new Color(14f / 255f, 35f / 255f, 41f / 255f, 1f), Is.True, "the pages' own ground: " + camera.backgroundColor);
            for (int i = 0; i < Bootstrap.HandOffFrames + 3; i++)
                yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Bootstrap), "no hand-off while a test holds it");
        }

        [UnityTest]
        public IEnumerator TheDebugOverlayShowsTheFrameRateAboveIt()
        {
            var overlay = DebugOverlay.Instance;
            Assert.That(overlay, Is.Not.Null, "Bootstrap made the overlay (the Editor is not a release build)");
            Assert.That(overlay.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"), "it outlives the scene");
            var bootCanvas = Object.FindAnyObjectByType<Bootstrap>().GetComponentInChildren<Canvas>();
            Assert.That(overlay.Canvas.sortingOrder, Is.GreaterThan(bootCanvas.sortingOrder), "drawn above the scene's own canvas");
            float until = Time.realtimeSinceStartup + 3f;
            while (!overlay.FpsLabel.text.EndsWith(" ms") && Time.realtimeSinceStartup < until)
                yield return null;
            StringAssert.IsMatch(@"^\d+ FPS  \d+\.\d ms$", overlay.FpsLabel.text);
            Assert.That(overlay.ServerLabel.text, Is.EqualTo(""), "no server call in tests");
        }
    }
}
