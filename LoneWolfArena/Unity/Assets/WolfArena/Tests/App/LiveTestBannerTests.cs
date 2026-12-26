// sp-release, tests only: Assets/WolfArena/Tests/App/LiveTestBannerTests.cs (WolfArena.App.Tests). THE LIVE-TEST BUILD's
// start and banner (App/LiveTestStart.cs, App/LiveTestBanner.cs; plan S28): the one line its start writes to the log, the
// accounts the build carries, the banner over everything that never takes a touch, and its second line for a phone whose
// account is not one of the build's test accounts. This run is no live-test build (ServerConfig.LiveTest is false, so
// LiveTestStart's own hook does nothing here): the tests call LiveTestStart.Run and the banner themselves. Nothing is sent.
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
    public class LiveTestBannerTests
    {
        const string Mine = "0123456789abcdef0123456789abcdef";
        const string Other = "fedcba9876543210fedcba9876543210";
        const string Version = "1.14.1-unity.2-LIVETEST";
        const string Start = "WolfArena: TEST BUILD - NOT FOR PLAYERS (" + Version + "): talks to the live server for ";
        const string Rules = " test account(s) only: custom rooms, no quick match, no money";

        string phone;   // the phone's account id the banner is given ("" none yet)

        [SetUp]
        public void NoBannerYet()
        {
            LiveTestBanner.ResetForTests();
            LiveTestBuild.SetAccounts("");
            phone = "";
        }

        [TearDown]
        public void PutBack()
        {
            LiveTestBanner.ResetForTests();
            LiveTestBuild.SetAccounts("");
        }

        [Test]
        public void NoOtherBuildHasTheBannerOrTheAccounts()
        {
            bool liveTest = ServerConfig.LiveTest;
            Assert.That(liveTest, Is.False, "this run is no live-test build");
            Assert.That(LiveTestBanner.Shown, Is.Null, "nothing put it up: LiveTestStart's hook does nothing in this build");
            Assert.That(Object.FindObjectsByType<LiveTestBanner>(FindObjectsSortMode.None), Is.Empty);
            Assert.That(Resources.Load<TextAsset>(BuildInfo.LiveTestAccountsResource), Is.Null,
                "only the live-test build carries its accounts (the release mode writes them for it)");
        }

        [Test]
        public void TheStartSaysWhatTheBuildIsAndPutsUpTheBanner()
        {
            LogAssert.Expect(LogType.Warning, Start + "2" + Rules);
            Assert.That(LiveTestStart.Run(Mine + "," + Other + "\n", Version), Is.EqualTo(Start + "2" + Rules));
            Assert.That(LiveTestBuild.Accounts, Is.EqualTo(new[] { Mine, Other }));
            Assert.That(LiveTestBanner.Shown, Does.StartWith("TEST BUILD - NOT FOR PLAYERS"), "on the screen from the start");
        }

        [Test]
        public void ABuildThatCarriesNoAccountsSaysSoAndSendsNothing()
        {
            string line = Start + "0" + Rules + ": the build carries no test accounts (LiveTestAccounts), so nothing goes to the server";
            LogAssert.Expect(LogType.Warning, line);
            Assert.That(LiveTestStart.Run(null, Version), Is.EqualTo(line));
            Assert.That(LiveTestBuild.Accounts, Is.Empty);
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/hello", new GDict(), Mine), Is.Not.Empty, "nothing but the status goes");

            line = Start + "0" + Rules + ": not an account id (32 lower-case hex digits): " + Mine.Substring(1) + ", so nothing goes to the server";
            LogAssert.Expect(LogType.Warning, line);
            Assert.That(LiveTestStart.Run(Mine.Substring(1), Version), Is.EqualTo(line));
            Assert.That(LiveTestBuild.Accounts, Is.Empty);
        }

        [Test]
        public void TheBannerIsOverEverythingOnEveryScreenAndNeverTakesATouch()
        {
            LiveTestBanner.Show(() => phone);
            var canvas = LiveTestBanner.BannerCanvas;
            Assert.That(canvas, Is.Not.Null);
            Assert.That(canvas.enabled, Is.True);
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(canvas.sortingOrder, Is.EqualTo((int)short.MaxValue), "the debug overlay's order, the highest a canvas can have");
            Assert.That(canvas.sortingOrder, Is.GreaterThan(UiCompositor.SORTING_ORDER), "over the UI's compositor (every screen's UI)");
            Assert.That(canvas.sortingOrder, Is.GreaterThan(PhoneNotice.SortingOrder), "over the phone's notice");
            Assert.That(canvas.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty, "no raycaster: every touch goes through");
            foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true))
                Assert.That(graphic.raycastTarget, Is.False, graphic.name);
            Assert.That(canvas.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
            var scaler = canvas.GetComponent<CanvasScaler>();
            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1280f, 720f)), "project.godot's viewport");
            Assert.That(canvas.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"), "it stays through every scene");
            var text = canvas.GetComponentInChildren<Text>(true);
            Assert.That(text.font.name, Is.EqualTo("ui_semibold"), "the game's text font");
            Assert.That(text.color, Is.EqualTo(Color.white));
            Assert.That((Color32)canvas.GetComponentInChildren<Image>(true).color, Is.EqualTo(new Color32(0xB1, 0x2F, 0x1A, 230)), "on the deep red, where white reads");
            LiveTestBanner.Show(() => phone);
            Assert.That(Object.FindObjectsByType<LiveTestBanner>(FindObjectsSortMode.None), Has.Length.EqualTo(1), "one banner");
        }

        [Test]
        public void ATestAccountSeesTheBannerAloneAnyOtherThePlainWordsWhy()
        {
            Assert.That(LiveTestBuild.SetAccounts(Mine), Is.EqualTo(""));
            LiveTestBanner.Show(() => phone);
            Assert.That(LiveTestBanner.Shown, Is.EqualTo("TEST BUILD - NOT FOR PLAYERS\nthis test build signs in only its own test accounts: "
                + "this phone has no account yet, so nothing goes to the server"), "until the relay identity is ready");
            Assert.That(LiveTestBanner.PlateSize, Is.EqualTo(new Vector2(LiveTestBanner.WIDE_WIDTH, LiveTestBanner.WIDE_HEIGHT)));

            phone = Mine;
            LogAssert.Expect(LogType.Warning, "WolfArena: TEST BUILD - NOT FOR PLAYERS: this phone's account " + Mine
                + " is one of the build's test accounts");
            Assert.That(LiveTestBanner.Refresh(), Is.EqualTo("TEST BUILD - NOT FOR PLAYERS"));
            Assert.That(LiveTestBanner.Shown, Is.EqualTo("TEST BUILD - NOT FOR PLAYERS"), "a test account: the banner alone");
            Assert.That(LiveTestBanner.PlateSize, Is.EqualTo(new Vector2(LiveTestBanner.WIDTH, LiveTestBanner.HEIGHT)));

            phone = Other;
            LogAssert.Expect(LogType.Warning, "WolfArena: TEST BUILD - NOT FOR PLAYERS: this test build signs in only its own test accounts: "
                + "this phone's account " + Other + " is not one of them, so nothing goes to the server");
            Assert.That(LiveTestBanner.Refresh(), Is.EqualTo("TEST BUILD - NOT FOR PLAYERS\nthis test build signs in only its own test "
                + "accounts: this phone's account " + Other + " is not one of them, so nothing goes to the server"));
            Assert.That(LiveTestBanner.PlateSize, Is.EqualTo(new Vector2(LiveTestBanner.WIDE_WIDTH, LiveTestBanner.WIDE_HEIGHT)));
            Assert.That(LiveTestBuild.Refusal("POST", "/v1/hello", new GDict(), Other), Does.Contain("is not one of them"),
                "what the banner says is what the rules do");
        }
    }
}
