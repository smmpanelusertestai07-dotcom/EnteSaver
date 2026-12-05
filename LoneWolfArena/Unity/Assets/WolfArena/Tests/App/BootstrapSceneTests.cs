using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.App;
using WolfArena.Core;

namespace WolfArena.App.Tests
{
    /// <summary>PlayMode: the bootstrap scene as the APK starts it (without the live server call).</summary>
    public class BootstrapSceneTests
    {
        [UnitySetUp]
        public IEnumerator LoadTheScene()
        {
            Bootstrap.CheckServer = false;
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator Restore()
        {
            Bootstrap.CheckServer = true;
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShowsTheTitleTheVersionAndTheFrameRate()
        {
            var boot = Object.FindAnyObjectByType<Bootstrap>();
            Assert.That(boot, Is.Not.Null, "the scene has the Bootstrap");
            Assert.That(boot.Title.text, Is.EqualTo("WOLF ARENA"));
            Assert.That(boot.Title.font.name, Is.EqualTo("title"), "the game's title font (Bebas Neue)");
            Assert.That(boot.VersionLabel.text, Is.EqualTo("v" + BuildInfo.UnityVersionName), "the test app's version name");
            Assert.That(Application.targetFrameRate, Is.EqualTo(Bootstrap.TargetFps));
            float until = Time.realtimeSinceStartup + 3f;
            while (!boot.FpsLabel.text.EndsWith(" ms") && Time.realtimeSinceStartup < until)
                yield return null;
            StringAssert.IsMatch(@"^\d+ FPS  \d+\.\d ms$", boot.FpsLabel.text);
            Assert.That(boot.ServerLabel.text, Is.EqualTo(""), "no server call in tests");
        }

        [Test]
        public void FpsTextIsFramesAndMilliseconds()
        {
            Assert.That(Bootstrap.FpsText(59.6, 16.78), Is.EqualTo("60 FPS  16.8 ms"));
        }
    }
}
