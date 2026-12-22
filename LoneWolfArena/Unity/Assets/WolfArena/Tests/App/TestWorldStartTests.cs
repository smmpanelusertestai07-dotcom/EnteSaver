// The test-world build, tests only: Assets/WolfArena/Tests/App/TestWorldStartTests.cs (WolfArena.App.Tests). THE TEST-WORLD
// BUILD's start (App/TestWorldStart.cs) and its banner (App/LiveTestBanner.cs ShowWords): the one line its start writes to
// the log, the world the build carries, the banner over everything that never takes a touch, on a small plate under all a
// player reads or taps, and the plain words of a build without a good address, on two lines the plate holds. The address
// is never in the log or on the screen. This run is no test-world build (ServerConfig.TestWorld is false, so
// TestWorldStart's own hook does nothing here): the tests call TestWorldStart.Run themselves. Nothing is sent.
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class TestWorldStartTests
    {
        const string Gate = "a1b2c3d4e5f6g7h8i9j0k1l2";
        const string Host = "world.invalid";
        const string Address = "https://" + Host + "/" + Gate;
        const string Version = "1.14.1-unity.2-TESTWORLD";
        const string Start = "WolfArena: TEST WORLD - NOT FOR PLAYERS (" + Version + "): ";

        [SetUp]
        public void NoBannerAndNoWorldYet()
        {
            LiveTestBanner.ResetForTests();
            TestWorldUrl.Take(null);
        }

        [TearDown]
        public void PutBack()
        {
            LiveTestBanner.ResetForTests();
            TestWorldUrl.Take(null);
        }

        /// <summary>How tall a line of the UI's bold font is at `size` px.</summary>
        static float BoldLine(int size)
        {
            Services.Reset();
            using var fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            try
            {
                return UiKit.Ascent("bold", size) + UiKit.Descent("bold", size);
            }
            finally
            {
                Services.Reset();
            }
        }

        [Test]
        public void NoOtherBuildHasTheBannerOrTheAddress()
        {
            bool world = ServerConfig.TestWorld;
            Assert.That(world, Is.False, "this run is no test-world build");
            Assert.That(LiveTestBanner.Shown, Is.Null, "nothing put it up: TestWorldStart's hook does nothing in this build");
            Assert.That(Object.FindObjectsByType<LiveTestBanner>(FindObjectsSortMode.None), Is.Empty);
            Assert.That(Resources.Load<TextAsset>(BuildInfo.TestWorldResource), Is.Null,
                "only the test-world build carries its address (the release mode writes it for it)");
        }

        [Test]
        public void TheStartSaysWhatTheBuildIsTakesItsWorldAndPutsUpTheBanner()
        {
            string line = Start + "talks to the private test world https://<host hidden> only, never to a live server; no money";
            LogAssert.Expect(LogType.Warning, line);
            Assert.That(TestWorldStart.Run(Address + "\n", Version), Is.EqualTo(line));
            Assert.That(TestWorldUrl.Has, Is.True);
            Assert.That(TestWorldUrl.BaseUrl, Is.EqualTo(Address), "the accounts' server");
            Assert.That(LiveTestBanner.Shown, Is.EqualTo("TEST WORLD - NOT FOR PLAYERS"), "on the screen from the start");
            Assert.That(line + LiveTestBanner.Shown, Does.Not.Contain(Gate).And.Not.Contain(Host), "never the address");
        }

        [Test]
        public void TheBannerAloneIsSmallAndUnderAllAPlayerReadsOrTaps()
        {
            LiveTestBanner.ShowWords(TestWorldBuild.Banner);
            Assert.That(LiveTestBanner.PlateSize, Is.EqualTo(new Vector2(LiveTestBanner.SMALL_WIDTH, LiveTestBanner.SMALL_HEIGHT)));
            Assert.That(LiveTestBanner.PlateTop, Is.EqualTo(LiveTestBanner.SMALL_BOTTOM + LiveTestBanner.SMALL_HEIGHT));
            // the lowest text of all screens: the login's consent line (Terms, Privacy), its text in the middle of a row a touch
            // target tall whose foot is 8 px over the edge (Login.BuildGuest: GuestColumn, Consent; LoginTests' guest tour)
            float lowest = 8f + (UiKit.TOUCH_MIN - BoldLine(18)) * 0.5f;
            Assert.That(LiveTestBanner.PlateTop, Is.LessThanOrEqualTo(lowest - 4f), "clear of the login's Terms and Privacy line");
            Assert.That(LiveTestBanner.BOTTOM + LiveTestBanner.HEIGHT, Is.GreaterThan(lowest), "the live-test build's plate would not be");
            var words = LiveTestBanner.BannerCanvas.GetComponentInChildren<Text>(true);
            Vector2 room = words.rectTransform.rect.size;
            TextGenerationSettings whole = words.GetGenerationSettings(room);
            whole.resizeTextForBestFit = false;
            whole.fontSize = LiveTestBanner.SMALL_TEXT_SIZE;
            whole.horizontalOverflow = HorizontalWrapMode.Overflow;
            whole.verticalOverflow = VerticalWrapMode.Overflow;
            var generator = words.cachedTextGeneratorForLayout;
            Assert.That(generator.GetPreferredWidth(words.text, whole) / words.pixelsPerUnit, Is.LessThanOrEqualTo(room.x), "the plate holds the words");
            Assert.That(generator.GetPreferredHeight(words.text, whole) / words.pixelsPerUnit, Is.LessThanOrEqualTo(room.y), "at their full size");

            // the same plate for what a build says that cannot play, and small again after it
            LiveTestBanner.ShowWords(TestWorldBuild.Banner + "\nno online play");
            Assert.That(LiveTestBanner.PlateSize, Is.EqualTo(new Vector2(LiveTestBanner.WIDE_WIDTH, LiveTestBanner.WIDE_HEIGHT)));
            Assert.That(words.fontSize, Is.EqualTo(LiveTestBanner.TEXT_SIZE));
            LiveTestBanner.ShowWords(TestWorldBuild.Banner);
            Assert.That(LiveTestBanner.PlateSize, Is.EqualTo(new Vector2(LiveTestBanner.SMALL_WIDTH, LiveTestBanner.SMALL_HEIGHT)));
            Assert.That(words.fontSize, Is.EqualTo(LiveTestBanner.SMALL_TEXT_SIZE));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("http://" + Host + "/" + Gate)]
        [TestCase("https://" + Host + "/short")]
        [TestCase(Address + "\n" + Address + "\n")]
        [TestCase("https://" + Host + ":8443/" + Gate)]
        public void ABuildWithoutAGoodAddressSaysWhyOnItsFirstScreenAndSendsNothing(string carried)
        {
            string why = TestWorldUrl.Take(carried);
            Assert.That(why, Is.Not.Empty);
            string line = Start + why + ", so nothing is sent";
            LogAssert.Expect(LogType.Warning, line);
            Assert.That(TestWorldStart.Run(carried, Version), Is.EqualTo(line));
            Assert.That(TestWorldUrl.Has, Is.False);
            Assert.That(LiveTestBanner.Shown, Is.EqualTo("TEST WORLD - NOT FOR PLAYERS\nno online play: " + why + ". Build it again with its address"));
            Assert.That(LiveTestBanner.PlateSize, Is.EqualTo(new Vector2(LiveTestBanner.WIDE_WIDTH, LiveTestBanner.WIDE_HEIGHT)));
            Assert.That(line + LiveTestBanner.Shown, Does.Not.Contain(Gate).And.Not.Contain(Host), "never the address");
            var text = LiveTestBanner.BannerCanvas.GetComponentInChildren<Text>(true);
            Vector2 room = text.rectTransform.rect.size;
            TextGenerationSettings whole = text.GetGenerationSettings(room);
            whole.resizeTextForBestFit = false;      // (at the size it may shrink to: all of it must still be there)
            whole.fontSize = LiveTestBanner.TEXT_MIN_SIZE;
            whole.verticalOverflow = VerticalWrapMode.Overflow;
            Assert.That(text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, whole) / text.pixelsPerUnit,
                Is.LessThanOrEqualTo(room.y), "the plate holds every word");
            Assert.That(TestWorldBuild.Refusal("GET", "/v1/status", TestWorldUrl.BaseUrl, null), Is.Not.Empty, "not even the status goes");
        }

        [Test]
        public void TheBannerIsOverEverythingAndNeverTakesATouch()
        {
            LiveTestBanner.ShowWords(TestWorldBuild.Banner);
            Canvas canvas = LiveTestBanner.BannerCanvas;
            Assert.That(canvas, Is.Not.Null);
            Assert.That(canvas.enabled, Is.True);
            Assert.That(canvas.sortingOrder, Is.EqualTo((int)short.MaxValue), "the debug overlay's order, the highest a canvas can have");
            Assert.That(canvas.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty, "no raycaster: every touch goes through");
            foreach (Graphic graphic in canvas.GetComponentsInChildren<Graphic>(true))
                Assert.That(graphic.raycastTarget, Is.False, graphic.name);
            Assert.That(canvas.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            Assert.That(canvas.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"), "it stays through every scene");
            Assert.That(LiveTestBanner.Refresh(), Is.EqualTo("TEST WORLD - NOT FOR PLAYERS"), "the same words every second: no account is asked");
            LiveTestBanner.ShowWords(TestWorldBuild.Banner);
            Assert.That(Object.FindObjectsByType<LiveTestBanner>(FindObjectsSortMode.None), Has.Length.EqualTo(1), "one banner");
        }
    }
}
