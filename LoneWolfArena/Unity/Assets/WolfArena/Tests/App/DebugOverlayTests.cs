using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>PlayMode: the debug overlay on its own, without a scene and without the live server call.</summary>
    public class DebugOverlayTests
    {
        const string TestApp = "com.lonewolf.arena.unity";   // ProjectSetup.AndroidId: every test build

        [SetUp]
        public void NoOverlayYet()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
        }

        [TearDown]
        public void Restore()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = true;
        }

        [Test]
        public void EveryBuildButAReleaseShowsIt()
        {
            Assert.That(DebugOverlay.ShownIn(TestApp), Is.True, "the test app");
            Assert.That(DebugOverlay.ShownIn("com.lonewolf.arena.unity.goldens"), Is.True, "the golden runner");
            Assert.That(DebugOverlay.ShownIn(BuildInfo.ReleasePackage), Is.False, "the real game: a release build");
        }

        [Test]
        public void AReleaseBuildMakesNoOverlay()
        {
            Assert.That(DebugOverlay.Ensure(BuildInfo.ReleasePackage), Is.Null);
            Assert.That(DebugOverlay.Instance, Is.Null);
            Assert.That(GameObject.Find("WolfArena.DebugOverlay"), Is.Null);
        }

        [Test]
        public void TheAppHasOneOverlayForAllItsScenes()
        {
            var overlay = DebugOverlay.Ensure(TestApp);
            Assert.That(overlay, Is.Not.Null);
            Assert.That(DebugOverlay.Instance, Is.SameAs(overlay));
            Assert.That(DebugOverlay.Ensure(TestApp), Is.SameAs(overlay), "Ensure again: the same one");
            Assert.That(DebugOverlay.Ensure(), Is.SameAs(overlay), "Bootstrap's Ensure() (the app's own package): the same one");
            Assert.That(UnityEngine.Object.FindObjectsByType<DebugOverlay>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
            Assert.That(overlay.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"), "it lives as long as the app");
        }

        [Test]
        public void ItDrawsOnTopOfEverythingAndNeverTakesATouch()
        {
            var overlay = DebugOverlay.Ensure(TestApp);
            Assert.That(overlay.Canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(overlay.Canvas.sortingOrder, Is.EqualTo(short.MaxValue), "the highest a canvas can have");
            Assert.That(overlay.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty, "no raycaster: every touch goes through");
            foreach (var graphic in overlay.GetComponentsInChildren<Graphic>(true))
                Assert.That(graphic.raycastTarget, Is.False, graphic.name);
            var scaler = overlay.GetComponent<CanvasScaler>();
            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1280f, 720f)), "project.godot's viewport");
            Assert.That(scaler.screenMatchMode, Is.EqualTo(CanvasScaler.ScreenMatchMode.Expand), "Godot's aspect expand");
            Assert.That(overlay.FpsLabel.font.name, Is.EqualTo("number"), "the game's number font (Teko SemiBold)");
            Assert.That(overlay.ServerLabel.font.name, Is.EqualTo("ui_semibold"), "the game's text font (Rajdhani SemiBold)");
            Assert.That(overlay.FpsLabel.text, Is.EqualTo("-- FPS"), "until the first half second is measured");
            Assert.That(overlay.ServerLabel.text, Is.EqualTo(""), "no server call in tests");
        }

        [Test]
        public void TheFrameRateReadsTheSameInEveryLanguage()
        {
            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");   // a decimal comma
                Assert.That(DebugOverlay.FpsText(59.6, 16.78), Is.EqualTo("60 FPS  16.8 ms"));
                Assert.That(DebugOverlay.FpsText(29.5, 33.9), Is.EqualTo("30 FPS  33.9 ms"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Test]
        public void TheServerIsAskedAgainAtTheGamesOwnCadence()
        {
            // server_api.gd fetch_config: again CFG_REFRESH_S (300) after an answer, CFG_RETRY_S (60) when none came.
            Assert.That(DebugOverlay.SecondsToNextProbe(true), Is.EqualTo(300f));
            Assert.That(DebugOverlay.SecondsToNextProbe(false), Is.EqualTo(60f));
        }

        [Test]
        public void AnAnswerShowsAndPlansTheNextCall()
        {
            var overlay = DebugOverlay.Ensure(TestApp);
            LogAssert.Expect(LogType.Log, "WolfArena: server OK 85 ms");
            overlay.ShowStatus(new StatusResult(true, 200, 85, ""));
            Assert.That(overlay.ServerLabel.text, Is.EqualTo("server OK 85 ms"));
            Assert.That(overlay.ServerLabel.color, Is.EqualTo(Palette.TextDim));
            Assert.That(overlay.NextProbeIn, Is.EqualTo(DebugOverlay.StatusRefreshS));

            LogAssert.Expect(LogType.Log, "WolfArena: server not reachable: Cannot resolve destination host");
            overlay.ShowStatus(new StatusResult(false, 0, 8000, "Cannot resolve destination host"));
            Assert.That(overlay.ServerLabel.text, Is.EqualTo("server not reachable: Cannot resolve destination host"));
            Assert.That(overlay.ServerLabel.color, Is.EqualTo(Palette.Bad));
            Assert.That(overlay.NextProbeIn, Is.EqualTo(DebugOverlay.StatusRetryS));
        }

        [Test]
        public void ThePlateStaysClearOfTheCutout()
        {
            // A 2400 x 1080 phone held landscape with a 100 px camera cutout on the left ...
            DebugOverlay.SafeAnchors(new Rect(100f, 0f, 2300f, 1080f), 2400, 1080, out var min, out var max);
            Assert.That(min.x, Is.EqualTo(100f / 2400f).Within(1e-6));
            Assert.That(min.y, Is.EqualTo(0f));
            Assert.That(max, Is.EqualTo(Vector2.one));
            // ... and turned the other way: the cutout on the right, where the plate sits.
            DebugOverlay.SafeAnchors(new Rect(0f, 0f, 2300f, 1080f), 2400, 1080, out min, out max);
            Assert.That(min, Is.EqualTo(Vector2.zero));
            Assert.That(max.x, Is.EqualTo(2300f / 2400f).Within(1e-6));
            Assert.That(max.y, Is.EqualTo(1f));
            // No screen size yet: the whole screen.
            DebugOverlay.SafeAnchors(new Rect(0f, 0f, 0f, 0f), 0, 0, out min, out max);
            Assert.That(min, Is.EqualTo(Vector2.zero));
            Assert.That(max, Is.EqualTo(Vector2.one));
        }
    }
}
