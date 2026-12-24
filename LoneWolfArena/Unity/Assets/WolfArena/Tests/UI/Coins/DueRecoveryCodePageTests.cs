// Tests only: Assets/WolfArena/Tests/UI/Coins/DueRecoveryCodePageTests.cs (EditMode, WolfArena.UI.Tests).
// The recovery code's page that opens by itself as a player meets it (UI/Screens/Coins/CoinsCode.cs; Tools/ported_from/gap_doors.txt
// THE RECOVERY CODE COMES BY ITSELF): once the words of a purchase were read, over the bare lobby, before the first withdrawal; LATER
// with its X and the phone's back, I SAVED IT, and GET A NEW CODE in the code's place. When it is due and what the phone keeps:
// Tests/Server/CodeDueTests.cs. The server is a stand-in: nothing leaves the test.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class DueRecoveryCodePageTests
    {
        const string TEST_SERVER = "http://127.0.0.1:47850";
        const string CODE = "ABCD-EFGH-JKLM", NEW_CODE = "WXYZ-ABCD-EFGH";
        const string HELLO = "/v1/hello", ME = "/v1/me", NEW = "/v1/recovery/new", SAVED = "/v1/recovery/saved", WITHDRAW = "/v1/withdraw";
        const string WHY = "COINS ARE SAFE ONLY WITH THIS CODE. WRITE IT DOWN.";

        SmalluiServices services;
        PathHttp http;
        ServerApi api;
        VisualElement host;
        IPopupFrame frame;
        string urlWas;

        [SetUp]
        public void SetUp()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            services = new SmalluiServices();
            LobbyHooks.ResetForTests();
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            http = new PathHttp();
            host = new VisualElement();
            frame = CoinsFrame.For(host);
            CoinsWithdraw.Amount = 0;
            CoinsPopups.FullTold = false;
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = () => true;
            CoinsFrame.LobbyFrame = null;
        }

        [TearDown]
        public void TearDown()
        {
            CoinsWithdraw.Amount = 0;
            CoinsPage.PaidCustomShown = null;
            CoinsFrame.LobbyFrame = null;
            LobbyHooks.ResetForTests();
            services.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        /// <summary>A start of the app: the server knows the account, which bought `bought` rupees of coins in all; `code`: its hello
        /// brings this recovery code (a new account's).</summary>
        void Start(long bought, string code = CODE)
        {
            frame.CloseModal();
            api = new ServerApi(http, services.Clock, services.Files, null, services.Log) { Cloud = new MoneyPhone() };
            Services.Register(api);
            api.SetCfg(ServerApi.DefaultCfg());                  // (the server said its settings: every part on)
            http.Answer(HELLO, 200, new GDict
            {
                ["ok"] = true, ["coins"] = 540L, ["win_coins"] = 500L, ["bought"] = bought, ["fresh"] = false, ["recovery"] = code,
            });
            api.Hello();
            Assert.That(api.HelloOk && api.WalletsKnown(), Is.True);
        }

        static GDict Order() => ServerApi.CleanOrder(new GDict
        {
            ["oid"] = "WA0123456789ABCDEF01234567", ["pack"] = "p100", ["coins"] = 100L, ["inr"] = "100.00", ["qr_svg"] = "", ["pay_url"] = "", ["ttl"] = 180L,
        }, UiTime.TicksMs);

        /// <summary>The payment's page once the server said that it is paid (`bought`: what the account bought in all now).</summary>
        void PaymentReceived(long bought)
        {
            GDict order = Order();
            CoinsBuy.OpenPay(frame, order);
            http.Answer("/v1/buy/WA0123456789ABCDEF01234567", 200, new GDict
            {
                ["ok"] = true, ["state"] = "paid", ["coins"] = 100L, ["balance"] = 640L, ["win_coins"] = 500L, ["bought"] = bought,
            });
            string state = "";
            api.BuyState(GV.Str(order["oid"]), (ok, s, err) => state = s);
            Assert.That(state, Is.EqualTo("paid"));
            CoinsBuy.ShowEnd(frame, frame.Modal.Q("PayPage"), order, "paid");
            Assert.That(Text("PayEndText"), Is.EqualTo("PAYMENT RECEIVED  +100 COINS"));
        }

        /// <summary>A frame of the lobby with nothing open over it.</summary>
        void LobbyFrame(bool busy = false) => CoinsPopups.BareLobby(host, busy);

        void AWhile() => services.Clock.Ms += ServerApi.CODE_AFTER_MS;

        T Find<T>(string name) where T : VisualElement => frame.Modal?.Q<T>(name);

        string Text(string name) => Find<Label>(name)?.text;

        static string Caption(UiButton b) => UiKit.Child(b, "Caption") is Label cap ? cap.text : b.text;

        void Tap(string name)
        {
            var b = Find<UiButton>(name);
            Assert.That(b, Is.Not.Null, name);
            Assert.That(b.Disabled, Is.False, name + " can be tapped");
            b.EmitPressed();
        }

        bool Shown => Find<VisualElement>("CodePage") != null;

        void Leave(string how)
        {
            if (how == "LATER")
                Tap("CodeLater");
            else if (how == "X")
                Tap("Close");
            else
                Assert.That(CoinsPage.Back(), Is.True);
        }

        void ShowsTheCode(string code = CODE)
        {
            Assert.That(Shown, Is.True);
            Assert.That(Text("CodeWhy"), Is.EqualTo(WHY));
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo(code));
            Assert.That(Caption(Find<UiButton>("CoinsSaved")), Is.EqualTo("I SAVED IT"));
            Assert.That(Caption(Find<UiButton>("CodeLater")), Is.EqualTo("LATER"));
            Assert.That(Find<UiButton>("CodeLater").Disabled, Is.False, "it blocks nobody");
        }

        // ------------------------------------------------------------------ after a purchase

        [Test]
        public void OnceThePaymentsWordsWereReadTheCodeStandsThereAndLaterGoesOn([Values("LATER", "X", "back")] string how)
        {
            Start(0L);
            PaymentReceived(100L);
            Assert.That(Shown, Is.False, "the payment's own words first");
            Tap("PayDone");
            ShowsTheCode();
            Assert.That(Text("Title"), Is.EqualTo("YOUR RECOVERY CODE"));
            Leave(how);
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null, "where DONE leads");
            Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo(CODE), "it is still kept there");
            AWhile();
            frame.CloseModal();
            LobbyFrame();
            Assert.That(frame.Modal, Is.Null, "not again");
            Start(100L, "");
            AWhile();
            LobbyFrame();
            Assert.That(frame.Modal, Is.Null, "nor at the next start");
            PaymentReceived(300L);
            Assert.That(CoinsPage.Back(), Is.True, "the phone's back reads them too");
            ShowsTheCode();
        }

        [Test]
        public void ISavedItAsksFirstAndEndsIt()
        {
            Start(0L);
            PaymentReceived(100L);
            Tap("PayDone");
            Tap("CoinsSaved");
            Assert.That(Text("Title"), Is.EqualTo("SAVED YOUR CODE?"));
            Tap("ConfirmCancel");
            ShowsTheCode();
            Tap("CoinsSaved");
            Tap("ConfirmOk");
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null, "he goes on");
            Assert.That(Find<VisualElement>("CoinsRecovery"), Is.Null, "the code left the phone");
            PaymentReceived(300L);
            Tap("PayDone");
            Assert.That(Shown, Is.False, "nothing more to say");
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            frame.CloseModal();
            AWhile();
            LobbyFrame();
            Assert.That(frame.Modal, Is.Null);
        }

        [Test]
        public void APurchaseSeenInTheLobbyBringsItOnceTheLobbyIsFree()
        {
            Start(100L);
            LobbyFrame();
            Assert.That(frame.Modal, Is.Null, "\"+N COINS ADDED\" may stand there");
            AWhile();
            LobbyFrame(busy: true);
            Assert.That(frame.Modal, Is.Null, "never in a room, a search or a match");
            CoinsPage.Open(host);
            VisualElement page = frame.Modal;
            LobbyFrame();
            Assert.That(frame.Modal, Is.SameAs(page), "never over another page");
            frame.CloseModal();
            LobbyFrame();
            ShowsTheCode();
            VisualElement shown = frame.Modal;
            LobbyFrame();
            Assert.That(frame.Modal, Is.SameAs(shown));
            Leave("LATER");
            Assert.That(frame.Modal, Is.Null, "back in the lobby");
            LobbyFrame();
            Assert.That(frame.Modal, Is.Null);
        }

        [Test]
        public void LeftWithoutAnAnswerItComesAgain()
        {
            Start(100L);
            AWhile();
            LobbyFrame();
            Assert.That(Shown, Is.True);
            frame.CloseModal();                                  // (a match that starts, another popup: nobody answered it)
            LobbyFrame();
            Assert.That(Shown, Is.True);
        }

        [Test]
        public void SavedInTheLobbyLeavesTheLobby()
        {
            Start(100L);
            AWhile();
            LobbyFrame();
            Tap("CoinsSaved");
            Tap("ConfirmOk");
            Assert.That(frame.Modal, Is.Null);
            Assert.That(api.KeptRecovery(api.Cloud.MyId), Is.EqualTo(""));
            LobbyFrame();
            Assert.That(frame.Modal, Is.Null, "and nobody asks him whether he lost it");
        }

        [Test]
        public void TheWelcomeBonusIsSaidBeforeIt()
        {
            Start(100L);
            var ledger = new List<object> { new GDict { ["at"] = 1700000000000L, ["d"] = 10L, ["w"] = 0L, ["kind"] = "bonus", ["reason"] = "welcome bonus" } };
            http.Answer(ME, 200, new GDict { ["ok"] = true, ["coins"] = 540L, ["win_coins"] = 500L, ["bought"] = 100L, ["ledger"] = ledger, ["active"] = "" });
            api.FetchMe();
            AWhile();
            LobbyFrame();
            Assert.That(Find<VisualElement>("WelcomeBonus"), Is.Not.Null);
            Tap("BonusOk");
            LobbyFrame();
            ShowsTheCode();
        }

        // ------------------------------------------------------------------ no code on this phone

        /// <summary>A player who tapped I SAVED IT before he had bought anything.</summary>
        void SavedLongAgo()
        {
            Start(0L);
            api.CodeWrittenDown();
            Assert.That(api.KeptRecovery(api.Cloud.MyId), Is.EqualTo(""));
        }

        void OffersANewOne()
        {
            Assert.That(Shown, Is.True);
            Assert.That(Find<VisualElement>("CoinsRecovery"), Is.Null);
            Assert.That(Text("CodeWhy"), Is.EqualTo("COINS ARE SAFE ONLY WITH YOUR RECOVERY CODE."));
            Assert.That(Text("CoinsNewCodeLine"), Is.EqualTo("Recovery code lost, or never written down? Get a new one here."));
            Assert.That(Caption(Find<UiButton>("CodeLater")), Is.EqualTo("I HAVE IT"));
        }

        [Test]
        public void WhoHasNoCodeHereIsOfferedANewOneInItsPlaceOnce()
        {
            SavedLongAgo();
            PaymentReceived(100L);
            Tap("PayDone");
            OffersANewOne();
            Tap("CoinsNewCode");
            Assert.That(Text("NewCodeText"), Is.EqualTo(NewRecoveryCode.TEXT), "the question first");
            Tap("ConfirmCancel");
            OffersANewOne();
            Tap("CodeLater");
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(http.Times(NEW), Is.EqualTo(0));
            PaymentReceived(300L);
            Tap("PayDone");
            Assert.That(Shown, Is.False, "he has it, he said");
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
        }

        [Test]
        public void TheNewCodeStandsInTheSamePlace([Values("LATER", "I SAVED IT")] string how)
        {
            SavedLongAgo();
            PaymentReceived(100L);
            Tap("PayDone");
            Tap("CoinsNewCode");
            http.Answer(NEW, 429, new GDict { ["ok"] = false, ["err"] = "slow" });
            Tap("NewCodeGo");
            Assert.That(Text("NewCodeNote"), Does.StartWith("TOO MANY REQUESTS"));
            Assert.That(CoinsPage.Back(), Is.True);
            OffersANewOne();
            Tap("CoinsNewCode");
            http.Answer(NEW, 200, new GDict { ["ok"] = true, ["recovery"] = NEW_CODE });
            Tap("NewCodeGo");
            ShowsTheCode(NEW_CODE);
            Assert.That(Text("Title"), Is.EqualTo("YOUR NEW CODE"));
            http.Answer(SAVED, 200, new GDict { ["ok"] = true, ["saved"] = true });
            api.Process(0.0);
            Assert.That(http.Times(SAVED), Is.EqualTo(1), "it is on the screen: its word goes, and the old one stops working");
            ShowsTheCode(NEW_CODE);
            if (how == "LATER")
            {
                Tap("CodeLater");
                Assert.That(Text("CoinsRecoveryCode"), Is.EqualTo(NEW_CODE), "kept, on the COINS page");
            }
            else
            {
                Tap("CoinsSaved");
                Tap("ConfirmOk");
                Assert.That(Find<VisualElement>("CoinsRecovery"), Is.Null);
            }
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            frame.CloseModal();
            AWhile();
            LobbyFrame();
            Assert.That(frame.Modal, Is.Null);
        }

        [Test]
        public void ACodeThatIsNotTheNewestAnyMoreGoesAndANewOneIsOffered()
        {
            SavedLongAgo();
            PaymentReceived(100L);
            Tap("PayDone");
            Tap("CoinsNewCode");
            http.Answer(NEW, 200, new GDict { ["ok"] = true, ["recovery"] = NEW_CODE });
            Tap("NewCodeGo");
            http.Answer(SAVED, 404, new GDict { ["ok"] = false, ["err"] = "code" });
            api.Process(0.0);
            Assert.That(Shown, Is.True);
            Assert.That(Find<VisualElement>("CoinsRecovery"), Is.Null, "nobody writes that one down");
            Assert.That(Text("CoinsNewCodeLine"), Is.EqualTo(NewRecoveryCode.LINE_OLD));
            Assert.That(Caption(Find<UiButton>("CodeLater")), Is.EqualTo("LATER"), "he has none that is good");
            Tap("CodeLater");
            PaymentReceived(300L);
            Tap("PayDone");
            Assert.That(Text("CoinsNewCodeLine"), Is.EqualTo(NewRecoveryCode.LINE_OLD), "so the next purchase says it again");
        }

        // ------------------------------------------------------------------ before the first withdrawal

        void AskFor(string upi)
        {
            CoinsWithdraw.Open(frame, upi);
            Tap("WithdrawGo");
        }

        [Test]
        public void BeforeTheFirstWithdrawalItStandsOnceAndTheQuestionFollows([Values("LATER", "X", "back", "I SAVED IT")] string how)
        {
            Start(0L);
            AskFor("name");
            Assert.That(Shown, Is.False, "a UPI ID that is none");
            Assert.That(Text("WithdrawNote"), Is.EqualTo("CHECK UPI ID"));
            AskFor("name@bank");
            ShowsTheCode();
            if (how == "I SAVED IT")
            {
                Tap("CoinsSaved");
                Tap("ConfirmOk");
            }
            else
            {
                Leave(how);
            }
            Assert.That(Text("Title"), Is.EqualTo("WITHDRAW 100 DIAMONDS?"));
            Assert.That(http.Times(WITHDRAW), Is.EqualTo(0), "nothing is sent before he says so");
            Tap("ConfirmCancel");
            Assert.That(Find<UiLineEdit>("WithdrawUpi").Text, Is.EqualTo("name@bank"));
            Tap("WithdrawGo");
            Assert.That(Text("Title"), Is.EqualTo("WITHDRAW 100 DIAMONDS?"), "once");
            Start(0L, "");
            AskFor("name@bank");
            Assert.That(Text("Title"), Is.EqualTo("WITHDRAW 100 DIAMONDS?"), "nor at the next start");
        }

        [Test]
        public void LaterAtThePurchaseLeavesTheWithdrawalsTurn()
        {
            Start(0L);
            PaymentReceived(100L);
            Tap("PayDone");
            Tap("CodeLater");
            AskFor("name@bank");
            ShowsTheCode();
            Tap("CodeLater");
            Assert.That(Text("Title"), Is.EqualTo("WITHDRAW 100 DIAMONDS?"));
        }

        // ------------------------------------------------------------------ its words

        [Test]
        public void ItSpeaksOfTheCoinsAlone()
        {
            Start(100L);
            GDict off = ServerApi.DefaultCfg();
            foreach (string part in ServerApi.MONEY_PARTS)
                ((GDict)off["features"])[part] = false;
            api.SetCfg(off);
            http.Answer(ME, 200, new GDict { ["ok"] = true, ["coins"] = 40L, ["win_coins"] = 0L, ["bought"] = 100L, ["ledger"] = new List<object>(), ["active"] = "" });
            api.FetchMe();
            Assert.That(api.MoneyShown(), Is.False);
            AWhile();
            LobbyFrame();
            ShowsTheCode();
            foreach (Label l in frame.Modal.Query<Label>().ToList())
                Assert.That(GStr.ToUpper(l.text), Does.Not.Contain("DIAMOND"), l.name);
        }

        static readonly string[] SCREENS = { "1280x720", "1280x960", "1600x720", "1680x720" };

        /// Its two faces over the lobby on a 16:9, a 4:3, a 20:9 and a 21:9 screen: each text is whole and stands on no other one, both
        /// answers are high enough for a finger, and it stands in the middle.
        [Test]
        public void EachOfItsFacesIsReadable([ValueSource(nameof(SCREENS))] string screen)
        {
            string[] size = screen.Split('x');
            int w = int.Parse(size[0], CultureInfo.InvariantCulture), h = int.Parse(size[1], CultureInfo.InvariantCulture);
            using var window = new GodotWindow(services.Fonts, w, h);
            Start(100L);
            var lobby = new Lobby();
            lobby.Ready(new Vector2(w, h));
            window.Show(lobby);
            frame = lobby.Dialogs;
            VisualElement Read(params string[] texts)
            {
                VisualElement root = frame.Modal;
                EveryPage.Settle(root);
                var read = new PageTexts(root);
                foreach (string text in texts)
                    Assert.That(read.Find(text), Is.Not.Null, screen + ": \"" + text + "\" is there once");
                Assert.That(read.Faults(), Is.Empty, screen + ": " + texts[0]);
                Assert.That(root.Q("Frame").worldBound.center.y, Is.EqualTo(root.worldBound.center.y).Within(1f), screen + ": in the middle");
                return root;
            }
            CoinsCode.AfterPurchase(frame, frame.CloseModal);
            VisualElement page = Read("YOUR RECOVERY CODE", WHY, CODE, CoinsTexts.RECOVERY_WHY, "I SAVED IT", "LATER");
            Rect saved = page.Q("CoinsSaved").worldBound, later = page.Q("CodeLater").worldBound;
            Assert.That(Mathf.Min(saved.height, later.height), Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), "high enough for a finger");
            Assert.That(later.yMin - saved.yMax, Is.GreaterThanOrEqualTo(12f), "a finger on one is not on the other");
            Tap("CodeLater");
            Assert.That(frame.Modal, Is.Null);
            services.Files.Files.Clear();                        // (an account with no code on this phone)
            Start(200L, "");
            CoinsCode.AfterPurchase(frame, frame.CloseModal);
            page = Read("YOUR RECOVERY CODE", CoinsTexts.CODE_SAFE_YOURS, NewRecoveryCode.LINE, "GET A NEW CODE", "I HAVE IT");
            Assert.That(page.Q("CodeLater").worldBound.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN));
        }
    }
}
