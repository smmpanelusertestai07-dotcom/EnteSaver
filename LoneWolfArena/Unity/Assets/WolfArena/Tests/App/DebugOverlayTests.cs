using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    /// <summary>PlayMode: the debug overlay on its own, without a scene and without the live server call.</summary>
    public class DebugOverlayTests
    {
        const string TestApp = "com.lonewolf.arena.unity";   // ProjectSetup.AndroidId: every test build

        Func<Action<StatusResult>, IEnumerator> probe;
        int probes;
        Scene before;                                   // the active scene before a test made its own
        readonly List<Scene> made = new List<Scene>();  // the scenes a test made (unloaded after it)

        [SetUp]
        public void NoOverlayYet()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.CheckServer = false;
            probe = DebugOverlay.Probe;
            probes = 0;
        }

        [TearDown]
        public void Restore()
        {
            DebugOverlay.ResetForTests();
            DebugOverlay.Probe = probe;
            DebugOverlay.CheckServer = true;
        }

        [UnityTearDown]
        public IEnumerator UnloadTheScenesMade()
        {
            if (made.Count > 0 && before.IsValid() && before.isLoaded)
                SceneManager.SetActiveScene(before);
            foreach (var scene in made)
                if (scene.IsValid() && scene.isLoaded)
                    yield return SceneManager.UnloadSceneAsync(scene);
            made.Clear();
        }

        /// <summary>A new empty scene by that name, made the active scene (as a scene load would).</summary>
        Scene Enter(string name)
        {
            if (made.Count == 0)
                before = SceneManager.GetActiveScene();
            var scene = SceneManager.CreateScene(name);
            made.Add(scene);
            SceneManager.SetActiveScene(scene);
            return scene;
        }

        /// <summary>The stand-in for the live GET /v1/status: counted, and answered OK at once.</summary>
        IEnumerator AnswerAtOnce(Action<StatusResult> done)
        {
            probes++;
            done(new StatusResult(true, 200, 5, ""));
            yield break;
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
            Assert.That(overlay.PlateShown, Is.True, "drawn unless the launch says wa_overlay false");
        }

        [UnityTest]
        public IEnumerator APlateNotDrawnStillMeasures()
        {
            // For side-by-side screenshots against the Godot game (the launch extra wa_overlay false): nothing
            // is drawn over the screens, and the overlay goes on measuring (and logging).
            Assert.That(DebugOverlay.LaunchExtra, Is.EqualTo("wa_overlay"));
            var overlay = DebugOverlay.Ensure(TestApp);
            overlay.PlateShown = false;
            Assert.That(overlay.Canvas.enabled, Is.False, "the canvas is not drawn");
            float until = Time.realtimeSinceStartup + 3f;
            while (!overlay.FpsLabel.text.EndsWith(" ms") && Time.realtimeSinceStartup < until)
                yield return null;
            StringAssert.IsMatch(@"^\d+ FPS  \d+\.\d ms$", overlay.FpsLabel.text);
            overlay.PlateShown = true;
            Assert.That(overlay.Canvas.enabled, Is.True);
        }

        /// <summary>The log's FPS line is of every frame in its five seconds (it was the last half second's, one frame in
        /// ten): a hitch in the first second is in it, as the worst, and the next line starts afresh.</summary>
        [Test]
        public void TheLogsLineCountsEveryFrameOfItsFiveSeconds()
        {
            var overlay = DebugOverlay.Ensure(TestApp);      // (no frame of the app's own comes in between: one synchronous test)
            string Next(int hitchAt, double hitch, out int frames)
            {
                string line = null;
                for (frames = 0; line == null && frames < 1000; frames++)
                    line = overlay.Measure(frames == hitchAt ? hitch : 1.0 / 60.0);
                return line;
            }

            Assert.That(Next(30, 0.25, out int n), Is.EqualTo("WolfArena: 57 FPS  17.5 ms (worst 250.0 ms)"));
            Assert.That(n, Is.InRange(286, 287), "4.75 s of 60 FPS and one frame of 0.25 s");
            Assert.That(overlay.FpsLabel.text, Is.EqualTo("60 FPS  16.7 ms"), "the plate: the last half second");
            Assert.That(Next(-1, 0.0, out n), Is.EqualTo("WolfArena: 60 FPS  16.7 ms (worst 16.7 ms)"));
            Assert.That(n, Is.InRange(300, 301), "the next five seconds");
        }

        [UnityTest]
        public IEnumerator TheLogGetsTheLineOnceFiveSecondsAreFull()
        {
            var overlay = DebugOverlay.Ensure(TestApp);
            Assert.That(overlay.Measure(DebugOverlay.LogEveryS - 0.0001), Is.Null, "one long frame, a moment short of the five seconds");
            LogAssert.Expect(LogType.Log, new Regex("^WolfArena: \\d+ FPS  \\d+\\.\\d ms \\(worst (4999|5000)\\.\\d ms\\)$"));
            yield return null;
            yield return null;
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

        // ------------------------------------------------------------------ the frame's parts and the level

        [Test]
        public void ThePlateSaysHowLongTheProcessorAndTheChipWorkAndTheLevel()
        {
            Assert.That(DebugOverlay.PartsText(11.2, 24.4, "MEDIUM"), Is.EqualTo("CPU 11  GPU 24  MEDIUM"));
            Assert.That(DebugOverlay.PartsText(11.2, 0.0, "LOW"), Is.EqualTo("CPU 11  GPU -  LOW"), "a phone that does not tell its chip's");
            Assert.That(DebugOverlay.PartsText(0.0, 0.0, "HIGH"), Is.EqualTo("CPU -  GPU -  HIGH"));
            Assert.That(DebugOverlay.PartsText(11.2, 24.4, ""), Is.EqualTo("CPU 11  GPU 24"), "before the app has its settings");
            Assert.That(DebugOverlay.PartsText(0.0, 0.0, ""), Is.EqualTo(""), "nothing known: nothing said");
        }

        [Test]
        public void ThePartsAreTheHalfSecondsMean()
        {
            var overlay = DebugOverlay.Ensure(TestApp);
            var one = new FrameTimes.Parts { Total = 30.0, Main = 10.0, Draw = 6.0, Gpu = 20.0 };
            var two = new FrameTimes.Parts { Total = 30.0, Main = 5.0, Draw = 14.0, Gpu = 0.0 };
            overlay.TakeParts(in one);
            overlay.TakeParts(in two);
            overlay.Measure(0.3);
            string before = overlay.PartsLabel.text;
            overlay.Measure(0.3);
            Assert.That(before, Is.EqualTo(""), "not before the half second is full");
            Assert.That(overlay.PartsLabel.text, Does.StartWith("CPU 12  GPU 20"), "the longer of the processor's parts; the chip's where it is told");
            Assert.That(overlay.PartsLabel.gameObject.activeSelf, Is.True);
        }

        /// <summary>Every text the plate can have at once is more than its strip holds: the server's answer goes then (the log
        /// has it), in an online match the frame's parts, and the plate never reaches the banner of a marked build.</summary>
        [Test]
        public void ThePlateNeverLeavesItsStrip()
        {
            var overlay = DebugOverlay.Ensure(TestApp);
            var plate = (RectTransform)overlay.FpsLabel.transform.parent;
            const float banner = (1280f + LiveTestBanner.WIDTH) / 2f;
            foreach (float k in new[] { 1f, 1.5f, 2f })
            {
                overlay.Canvas.scaleFactor = k;
                foreach (string answer in new[] { "server OK 85 ms", "server error: HTTP 503  writes off" })
                {
                    foreach (string net in new[] { "", "ping 238 ms  tick 123456 60/s\nsnap 30/s  lost 100  late 100" })
                    {
                        overlay.FpsLabel.text = "120 FPS  1000.0 ms";
                        overlay.PartsLabel.text = DebugOverlay.PartsText(1000.0, 1000.0, "EXTREME");
                        overlay.ServerLabel.text = answer;
                        overlay.NetLabel.text = net;
                        overlay.Fit(DebugOverlay.Room(1280f));
                        LayoutRebuilder.ForceRebuildLayoutImmediate(plate);
                        Rect at = InTheSafeArea(plate);
                        string what = "at " + k + " pixels a unit: " + answer + " / " + net + " (" + at.width + " wide)";
                        Assert.That(1280f + at.xMin, Is.GreaterThan(banner), what);
                        Assert.That(at.xMax, Is.LessThanOrEqualTo(-60f), what);
                        Assert.That(at.yMax, Is.LessThanOrEqualTo(net.Length > 0 ? 28f : 10f), what);
                        Assert.That(overlay.FpsLabel.gameObject.activeSelf, Is.True, what);
                        Assert.That(overlay.PartsLabel.gameObject.activeSelf || net.Length > 0, Is.True, what);
                    }
                }
            }
            overlay.NetLabel.text = "";
            overlay.FpsLabel.text = "60 FPS  16.7 ms";
            overlay.PartsLabel.text = "";
            overlay.Fit(DebugOverlay.Room(1280f));
            Assert.That(overlay.ServerLabel.gameObject.activeSelf, Is.True, "room for it: the answer is there again");
        }

        [Test]
        public void TheServerIsAskedAgainAfterServerApisWaits()
        {
            // server_api.gd's waits for its settings: CFG_REFRESH_S (300) after an answer, CFG_RETRY_S (60) when none came.
            Assert.That(DebugOverlay.SecondsToNextProbe(true), Is.EqualTo(300f));
            Assert.That(DebugOverlay.SecondsToNextProbe(false), Is.EqualTo(60f));
        }

        [Test]
        public void TheServerIsNotAskedInAMatchOrWithoutTheFocus()
        {
            // server_api.gd: nothing in the background; in a match only the paid challenge's calls.
            Assert.That(DebugOverlay.CountsDown(true, false), Is.True, "the app has the focus, no match");
            Assert.That(DebugOverlay.CountsDown(false, false), Is.False, "the app without the focus");
            Assert.That(DebugOverlay.CountsDown(true, true), Is.False, "a match is on");
            foreach (var scene in SceneNames.All)
            {
                bool match = scene == SceneNames.Arena || scene == SceneNames.TeamArena || scene == SceneNames.TeamArenaNet;
                Assert.That(DebugOverlay.IsMatchScene(scene), Is.EqualTo(match), scene);
            }
        }

        [UnityTest]
        public IEnumerator TheWaitStopsWithoutTheFocusAndWhileAMatchSceneIsOn()
        {
            var calm = Enter("DebugOverlayTestsLobby");   // not a match, whatever an earlier test left on
            DebugOverlay.Probe = AnswerAtOnce;
            DebugOverlay.CheckServer = true;
            var overlay = DebugOverlay.Ensure(TestApp);
            overlay.SendMessage("OnApplicationFocus", true);   // whatever the Editor's own window says
            LogAssert.Expect(LogType.Log, "WolfArena: server OK 5 ms");
            yield return null;
            yield return null;
            Assert.That(probes, Is.EqualTo(1), "asked once at start");
            Assert.That(overlay.ServerLabel.text, Is.EqualTo("server OK 5 ms  writes off"));
            float left = overlay.NextProbeIn;
            yield return null;
            Assert.That(overlay.NextProbeIn, Is.LessThan(left), "counting down: the focus, no match");

            overlay.SendMessage("OnApplicationFocus", false);
            left = overlay.NextProbeIn;
            yield return null;
            yield return null;
            Assert.That(overlay.NextProbeIn, Is.EqualTo(left), "no focus: the wait stands still");
            overlay.SendMessage("OnApplicationFocus", true);
            yield return null;
            Assert.That(overlay.NextProbeIn, Is.LessThan(left), "the focus back: counting again");

            var match = Enter(SceneNames.TeamArenaNet);
            yield return null;
            left = overlay.NextProbeIn;
            yield return null;
            yield return null;
            Assert.That(overlay.NextProbeIn, Is.EqualTo(left), "a match scene is on: the wait stands still");
            SceneManager.SetActiveScene(calm);
            yield return SceneManager.UnloadSceneAsync(match);
            left = overlay.NextProbeIn;
            yield return null;
            Assert.That(overlay.NextProbeIn, Is.LessThan(left), "the match is over: counting again");
            Assert.That(probes, Is.EqualTo(1), "no second call within the wait");
        }

        [Test]
        public void AnAnswerShowsShortAndPlansTheNextCall()
        {
            var overlay = DebugOverlay.Ensure(TestApp);
            LogAssert.Expect(LogType.Log, "WolfArena: server OK 85 ms");
            overlay.ShowStatus(new StatusResult(true, 200, 85, ""));
            Assert.That(overlay.ServerLabel.text, Is.EqualTo("server OK 85 ms  writes off"));
            Assert.That(overlay.ServerLabel.color, Is.EqualTo(Palette.TextDim));
            Assert.That(overlay.NextProbeIn, Is.EqualTo(DebugOverlay.StatusRefreshS));

            // The plate keeps it short (it is one line); the log has the reason.
            LogAssert.Expect(LogType.Log, "WolfArena: server not reachable: Cannot resolve destination host");
            overlay.ShowStatus(new StatusResult(false, 0, 8000, "Cannot resolve destination host"));
            Assert.That(overlay.ServerLabel.text, Is.EqualTo("server not reachable  writes off"));
            Assert.That(overlay.ServerLabel.color, Is.EqualTo(Palette.Bad));
            Assert.That(overlay.NextProbeIn, Is.EqualTo(DebugOverlay.StatusRetryS));

            LogAssert.Expect(LogType.Log, "WolfArena: server error: HTTP 503 maintenance");
            overlay.ShowStatus(new StatusResult(false, 503, 120, "maintenance"));
            Assert.That(overlay.ServerLabel.text, Is.EqualTo("server error: HTTP 503  writes off"));
            Assert.That(overlay.ServerLabel.color, Is.EqualTo(Palette.Bad));
            Assert.That(overlay.NextProbeIn, Is.EqualTo(DebugOverlay.StatusRetryS));
        }

        /// <summary>A test build's calls but this one never leave it (ServerConfig.LiveWrites): the coins page says SERVER
        /// NOT REACHABLE beside "server OK", and the plate says why. A build whose calls leave says nothing of it.</summary>
        [Test]
        public void ThePlateSaysWritesOffInABuildThatSendsTheLiveServerNone()
        {
            Assert.That(ServerConfig.LiveWrites, Is.False, "every test build");
            Assert.That(DebugOverlay.WritesOff, Is.True);
            var ok = new StatusResult(true, 200, 85, "");
            Assert.That(DebugOverlay.PlateLine(ok, true), Is.EqualTo("server OK 85 ms  writes off"));
            Assert.That(DebugOverlay.PlateLine(ok, false), Is.EqualTo("server OK 85 ms"));
            Assert.That(DebugOverlay.PlateLine(new StatusResult(false, 0, 8000, "no answer"), false), Is.EqualTo("server not reachable"));

            var overlay = DebugOverlay.Ensure(TestApp);
            overlay.ShowStatus(ok);
            float both = overlay.ServerLabel.preferredHeight, wide = overlay.ServerLabel.preferredWidth;
            overlay.ServerLabel.text = DebugOverlay.PlateLine(ok, false);
            Assert.That(both, Is.EqualTo(overlay.ServerLabel.preferredHeight), "on the answer's own line ...");
            Assert.That(wide, Is.GreaterThan(overlay.ServerLabel.preferredWidth), "... after it");
        }

        /// <summary>The plate is one low line at the bottom right: the lowest things a screen of the game has there end 10
        /// units over its bottom edge (walked over in Tests/Tour/TestPlateTests.cs). Its ends stay clear of a screen's round
        /// corner and of the live-test build's banner in the bottom middle, on the narrowest canvas (1280) too. An online
        /// match's two lines, in the server's place, grow up from the same edge.</summary>
        [Test]
        public void ThePlateIsOneLowLineAtTheBottomRight()
        {
            var overlay = DebugOverlay.Ensure(TestApp);
            overlay.ShowStatus(new StatusResult(false, 503, 8000, "maintenance"));      // the longest answer
            overlay.FpsLabel.text = "120 FPS  1000.0 ms";                               // (a first frame of a second)
            string one = overlay.ServerLabel.text;
            var plate = (RectTransform)overlay.FpsLabel.transform.parent;
            const float roundCorner = 60f, banner = (1280f + LiveTestBanner.WIDTH) / 2f;    // (from the safe area's right edge, from its left)
            foreach (float k in new[] { 1f, 1.5f, 2f })     // phones of 720, 1080 and 1440 lines: a text is measured in whole pixels
            {
                overlay.Canvas.scaleFactor = k;
                overlay.ServerLabel.text = one;
                LayoutRebuilder.ForceRebuildLayoutImmediate(plate);
                Rect at = InTheSafeArea(plate);
                Assert.That(at.yMin, Is.EqualTo(0f).Within(0.01f), "at the very bottom");
                Assert.That(at.yMax, Is.LessThanOrEqualTo(10f), "under everything there, at " + k + " pixels a unit");
                Assert.That(at.xMax, Is.LessThanOrEqualTo(-roundCorner), "clear of a round corner");
                Assert.That(1280f + at.xMin, Is.GreaterThan(banner), "right of the banner");
                Rect fps = InTheSafeArea(overlay.FpsLabel.rectTransform), server = InTheSafeArea(overlay.ServerLabel.rectTransform);
                Assert.That(fps.xMax, Is.LessThan(server.xMin), "one after the other");
                overlay.ServerLabel.text = "ping 38 ms  tick 12345 60/s\nsnap 30/s  lost 0  late 0";
                LayoutRebuilder.ForceRebuildLayoutImmediate(plate);
                at = InTheSafeArea(plate);
                Assert.That(at.yMin, Is.EqualTo(0f).Within(0.01f));
                Assert.That(at.yMax, Is.InRange(20f, 28f), "two lines, under a match's lowest buttons");
                Assert.That(1280f + at.xMin, Is.GreaterThan(banner));
            }
        }

        /// <summary>A rectangle of the plate in canvas units from the safe area's bottom right corner.</summary>
        static Rect InTheSafeArea(RectTransform r)
        {
            var area = (RectTransform)r.GetComponentInParent<Image>().transform.parent;
            var corners = new Vector3[4];
            r.GetWorldCorners(corners);
            Vector2 min = area.InverseTransformPoint(corners[0]), max = area.InverseTransformPoint(corners[2]);
            return new Rect(min - new Vector2(area.rect.xMax, area.rect.yMin), max - min);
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
