using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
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
        public IEnumerator ShowsTheTitleAndTheVersion()
        {
            var boot = Object.FindAnyObjectByType<Bootstrap>();
            Assert.That(boot, Is.Not.Null, "the scene has the Bootstrap");
            Assert.That(boot.Title.text, Is.EqualTo("WOLF ARENA"));
            Assert.That(boot.Title.font.name, Is.EqualTo("title"), "the game's title font (Bebas Neue)");
            Assert.That(boot.VersionLabel.text, Is.EqualTo("v" + BuildInfo.UnityVersionName), "the test app's version name");
            Assert.That(Application.targetFrameRate, Is.EqualTo(Bootstrap.TargetFps));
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
