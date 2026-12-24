// Tests only: Assets/WolfArena/Tests/UI/Coins/AdultCoinsPagesTests.cs (EditMode, WolfArena.UI.Tests).
// ARE YOU 18 OR OLDER? as a player sees it (UI/Screens/Coins/CoinsAdult.cs; Tools/ported_from/gap_doors.txt ARE YOU 18 OR OLDER): the
// ways to it on the coins pages (a pack, ADD COINS, WITHDRAW, TRY AGAIN after a payment that failed), YES, and NO with its X and the
// phone's back, the answer that does not come, the server's own no, and the popup itself: its words and its two buttons on three
// screens. What is sent and what the phone keeps: Tests/Server/AdultTests.cs; the ways into a paid room: AdultRoomsTests, and in the
// lobby RoomsHostTests. The server is a stand-in: nothing leaves the test.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The network: each path's answers in their order, none left: no answer. The calls to `Hold` wait for Release.</summary>
    sealed class PathHttp : IHttp
    {
        public readonly List<KeyValuePair<string, string>> Sent = new List<KeyValuePair<string, string>>();
        readonly Dictionary<string, Queue<KeyValuePair<int, GDict>>> answers = new Dictionary<string, Queue<KeyValuePair<int, GDict>>>(StringComparer.Ordinal);
        readonly List<Action<HttpResp>> held = new List<Action<HttpResp>>();
        public string Hold = "";

        public void Answer(string path, int code, GDict body)
        {
            if (!answers.TryGetValue(path, out Queue<KeyValuePair<int, GDict>> q))
                answers[path] = q = new Queue<KeyValuePair<int, GDict>>();
            q.Enqueue(new KeyValuePair<int, GDict>(code, body));
        }

        public void Send(HttpReq req, Action<HttpResp> done)
        {
            string path = req.Url.Substring(ServerApi.BaseUrl().Length).Split('?')[0];
            Sent.Add(new KeyValuePair<string, string>(path, req.Body));
            if (path == Hold)
                held.Add(done);
            else
                done(Next(path));
        }

        public void Release()
        {
            string path = Hold;
            Hold = "";
            var list = new List<Action<HttpResp>>(held);
            held.Clear();
            foreach (Action<HttpResp> done in list)
                done(Next(path));
        }

        HttpResp Next(string path)
        {
            if (!answers.TryGetValue(path, out Queue<KeyValuePair<int, GDict>> q) || q.Count == 0)
                return new HttpResp { Result = 2 };
            KeyValuePair<int, GDict> a = q.Dequeue();
            return new HttpResp { Code = a.Key, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a.Value)) };
        }

        public int Times(string path) => Sent.FindAll(s => s.Key == path).Count;
        public string Body(string path, int n) => Sent.FindAll(s => s.Key == path)[n].Value;
    }

    public class AdultCoinsPagesTests
    {
        const string TEST_SERVER = "http://127.0.0.1:47849";
        const string YES = "/v1/adult", BUY = "/v1/buy", WITHDRAW = "/v1/withdraw";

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
            api = new ServerApi(http, services.Clock, services.Files, null, services.Log) { Cloud = new MoneyPhone() };
            Services.Register(api);
            Asked(true);
            http.Answer("/v1/me", 200, new GDict { ["ok"] = true, ["coins"] = 540L, ["win_coins"] = 500L, ["ledger"] = new List<object>(), ["active"] = "" });
            api.FetchMe();
            Assert.That(api.WalletsKnown() && api.WinCoins == 500, Is.True);
            host = new VisualElement();
            frame = CoinsFrame.For(host);
            CoinsWithdraw.Amount = 0;
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = () => true;     // (the paid rooms show, and with them ADD COINS and WITHDRAW)
        }

        [TearDown]
        public void TearDown()
        {
            CoinsPage.PaidCustomShown = null;
            CoinsWithdraw.Amount = 0;
            CoinsFrame.LobbyFrame = null;
            LobbyHooks.ResetForTests();
            services.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        /// <summary>The server's settings: every part on, and whether the question is to be asked.</summary>
        void Asked(bool adultOnly) => api.SetCfg(ServerApi.CleanCfg(new GDict { ["adult_only"] = adultOnly }));

        static GDict Yes() => new GDict { ["ok"] = true, ["adult"] = 1766500000000L };
        static GDict No() => new GDict { ["ok"] = false, ["err"] = "adult", ["what"] = "buy", ["msg"] = "Paid rooms, buying and withdrawing are for players 18 or older." };

        static GDict Order() => new GDict
        {
            ["ok"] = true, ["oid"] = "WA0123456789ABCDEF01234567", ["pack"] = "p100", ["coins"] = 100L, ["inr"] = "100.00", ["qr_svg"] = "", ["pay_url"] = "", ["ttl"] = 180L,
        };

        T Find<T>(string name) where T : VisualElement => frame.Modal?.Q<T>(name);

        void Tap(string name)
        {
            var b = Find<UiButton>(name);
            Assert.That(b, Is.Not.Null, name);
            Assert.That(b.Disabled, Is.False, name + " can be tapped");
            b.EmitPressed();
        }

        bool Asking => Find<UiBox>("AdultAsk") != null;

        string Note => Find<Label>("AdultNote").text;

        // ------------------------------------------------------------------ the ways to it

        static readonly string[] WAYS = { "a pack", "ADD COINS", "WITHDRAW", "TRY AGAIN" };

        string FirstPack => GV.Str(((GDict)api.Packs()[0])["id"]);

        void Go(string way)
        {
            switch (way)
            {
                case "TRY AGAIN":
                    GDict order = ServerApi.CleanOrder(Order(), UiTime.TicksMs);
                    order["pack"] = FirstPack;
                    CoinsBuy.OpenPay(frame, order);
                    CoinsBuy.ShowEnd(frame, frame.Modal.Q("PayPage"), order, "failed");
                    Tap("PayAgain");
                    return;
                case "WITHDRAW":
                    CoinsPage.Open(frame, "win");
                    Tap("CoinsWithdraw");
                    return;
                case "ADD COINS":
                    CoinsPage.Open(frame);
                    Tap("CoinsAddGo");
                    return;
                default:
                    CoinsPage.Open(frame);
                    Tap("CoinsBuy_" + FirstPack);
                    return;
            }
        }

        static bool Buys(string way) => way == "a pack" || way == "TRY AGAIN";

        /// <summary>The player is where that way leads, and a pack's order was made `orders` times so far.</summary>
        void Arrived(string way, int orders)
        {
            Assert.That(Asking, Is.False, way);
            Assert.That(http.Times(BUY), Is.EqualTo(Buys(way) ? orders : 0), way);
            string page = Buys(way) ? "PayPage" : way == "WITHDRAW" ? "WithdrawPage" : "CoinsPage";
            Assert.That(frame.Modal?.Q(page), Is.Not.Null, way + " leads to " + page);
            if (page == "CoinsPage")
                Assert.That(Find<UiBox>("CoinsAddHead"), Is.Not.Null, "ADD COINS with its packs");
        }

        [Test]
        public void EveryWayAsksOnceAndYesGoesOnWithNoSecondTap([ValueSource(nameof(WAYS))] string way)
        {
            Go(way);
            Assert.That(Asking, Is.True, way);
            Assert.That(Find<Label>("Title").text, Is.EqualTo("ARE YOU 18 OR OLDER?"));
            Assert.That(http.Times(YES) + http.Times(BUY), Is.EqualTo(0), "nothing is sent before he answers");
            http.Answer(YES, 200, Yes());
            http.Answer(BUY, 200, Order());
            Tap("AdultYes");
            Arrived(way, 1);
            Assert.That(http.Body(YES, 0), Is.EqualTo("{\"adult\":true}"));
            http.Answer(BUY, 200, Order());
            Go(way);
            Arrived(way, 2);
            Assert.That(http.Times(YES), Is.EqualTo(1), "asked once for this account");
        }

        [Test]
        public void NoAndTheXAndBackGoBackSendNothingAndItIsAskedAgain([ValueSource(nameof(WAYS))] string way, [Values("NO", "X", "back")] string how)
        {
            Go(way);
            if (how == "NO")
                Tap("AdultNo");
            else if (how == "X")
                Tap("Close");
            else
                frame.Back();
            Assert.That(frame.Modal?.Q("CoinsPage"), Is.Not.Null, "back on the COINS page");
            Assert.That(Asking, Is.False);
            Assert.That(http.Times(YES) + http.Times(BUY) + http.Times(WITHDRAW), Is.EqualTo(0), "nothing is sent");
            Assert.That(api.AsksAdult(), Is.True, "and nothing is kept");
            Go(way);
            Assert.That(Asking, Is.True, "the next time it is asked again");
        }

        [Test]
        public void WithTheSettingOffEveryWayIsAsItWas([ValueSource(nameof(WAYS))] string way)
        {
            Asked(false);
            http.Answer(BUY, 200, Order());
            Go(way);
            Arrived(way, 1);
            Assert.That(http.Times(YES), Is.EqualTo(0));
        }

        [Test]
        public void APartThatIsClosedSaysSoFirst()
        {
            api.SetCfg(ServerApi.CleanCfg(new GDict { ["adult_only"] = true, ["maintenance"] = "BACK AT 6 PM" }));
            foreach (string way in new[] { "a pack", "ADD COINS", "WITHDRAW" })
            {
                Go(way);
                Assert.That(Asking, Is.False, way);
                Assert.That(frame.Modal.Q("ClosedNotice"), Is.Not.Null, way + ": NOT AVAILABLE RIGHT NOW and why");
            }
        }

        // ------------------------------------------------------------------ the server's answer

        [Test]
        public void WithoutTheServersAnswerItSaysSoAndYesCanBeTappedAgain()
        {
            Go("WITHDRAW");
            http.Hold = YES;
            Tap("AdultYes");
            Assert.That(Note, Is.EqualTo("SENDING..."));
            Assert.That(Find<UiButton>("AdultYes").Disabled && Find<UiButton>("AdultNo").Disabled, Is.True, "one answer at a time");
            http.Release();
            Assert.That(Note, Is.EqualTo("SERVER NOT REACHABLE: YOUR ANSWER IS NOT KEPT. TRY AGAIN, OR LATER."));
            Assert.That(api.AsksAdult(), Is.True);
            http.Answer(YES, 429, new GDict { ["ok"] = false, ["err"] = "rate" });
            Tap("AdultYes");
            Assert.That(Note, Is.EqualTo(ServerApi.ErrText("rate", new GDict())), "the server's own reason");
            Assert.That(Asking && api.AsksAdult(), Is.True);
            http.Answer(YES, 200, Yes());
            Tap("AdultYes");                       // (the first may have reached the server: said again it does no harm)
            Arrived("WITHDRAW", 0);
            Assert.That(http.Times(YES), Is.EqualTo(3));
        }

        [Test]
        public void NoCanStillBeSaidAfterALostAnswer()
        {
            Go("a pack");
            Tap("AdultYes");
            Assert.That(Note, Is.Not.Empty);
            Tap("AdultNo");
            Assert.That(frame.Modal?.Q("CoinsPage"), Is.Not.Null);
            Assert.That(http.Times(BUY), Is.EqualTo(0));
            Assert.That(api.AsksAdult(), Is.True);
        }

        [Test]
        public void BackWhileTheAnswerIsOnItsWayOpensNothingLater()
        {
            Go("a pack");
            http.Answer(YES, 200, Yes());
            http.Hold = YES;
            Tap("AdultYes");
            frame.Back();
            VisualElement page = frame.Modal;
            Assert.That(page?.Q("CoinsPage"), Is.Not.Null);
            http.Release();
            Assert.That(frame.Modal, Is.SameAs(page), "he went back: no order is made");
            Assert.That(http.Times(BUY), Is.EqualTo(0));
            Assert.That(api.AsksAdult(), Is.False, "but his YES reached the server");
            http.Answer(BUY, 200, Order());
            Tap("CoinsBuy_" + FirstPack);
            Arrived("a pack", 1);
        }

        [Test]
        public void AnOrderTheServerRefusesForItIsMadeAfterYes()
        {
            Asked(false);                          // (the settings on this phone are older than the owner's switch)
            http.Answer(BUY, 403, No());
            Go("a pack");
            Assert.That(Asking, Is.True, "the server's no brings the question");
            http.Answer(YES, 200, Yes());
            http.Answer(BUY, 200, Order());
            Tap("AdultYes");
            Arrived("a pack", 2);
        }

        [Test]
        public void NoToTheServersOwnQuestionGoesBackToo()
        {
            Asked(false);
            http.Answer(BUY, 403, No());
            Go("a pack");
            Tap("AdultNo");
            Assert.That(frame.Modal?.Q("CoinsPage"), Is.Not.Null);
            Assert.That(http.Times(YES) + " " + http.Times(BUY), Is.EqualTo("0 1"));
        }

        [Test]
        public void AWithdrawalTheServerRefusesForItIsSentAgainAfterYes()
        {
            Asked(false);
            void Ask()
            {
                Find<UiLineEdit>("WithdrawUpi").Text = "name@bank";
                Tap("WithdrawGo");
                http.Answer(WITHDRAW, 403, No());
                Tap("ConfirmOk");
                Assert.That(Asking, Is.True);
            }
            CoinsWithdraw.Open(frame);
            Ask();
            Tap("AdultNo");
            Assert.That(Find<UiLineEdit>("WithdrawUpi").Text, Is.EqualTo("name@bank"), "NO: the form again, as it was");
            Ask();
            http.Answer(YES, 200, Yes());
            http.Answer(WITHDRAW, 200, new GDict { ["ok"] = true, ["wid"] = "w0123456789abcdef", ["amount"] = 100L, ["win_coins"] = 400L });
            Tap("AdultYes");
            Assert.That(frame.Modal.Q("WithdrawDone"), Is.Not.Null, "REQUEST SENT, with no second WITHDRAW");
            Assert.That(http.Times(WITHDRAW), Is.EqualTo(3));
            Assert.That(http.Body(WITHDRAW, 2), Is.EqualTo(http.Body(WITHDRAW, 1)), "the same request: it can only count once");
        }

        // ------------------------------------------------------------------ the popup

        static readonly string[] SCREENS = { "1280x720", "1600x720", "1680x720", "1280x960" };

        [Test]
        public void ItsWordsAreWholeAndTheTwoAnswersAreEqual([ValueSource(nameof(SCREENS))] string screen)
        {
            string[] size = screen.Split('x');
            int w = int.Parse(size[0], CultureInfo.InvariantCulture), h = int.Parse(size[1], CultureInfo.InvariantCulture);
            using var window = new GodotWindow(services.Fonts, w, h);
            var lobby = new Lobby();
            lobby.Ready(new Vector2(w, h));
            window.Show(lobby);
            frame = lobby.Dialogs;
            foreach (string what in new[] { "buy", "withdraw", "paid" })
            {
                int no = 0;
                CoinsAdult.Ask(frame, what, () => { }, () => no++);
                foreach (bool lost in new[] { false, true })
                {
                    if (lost)
                        Tap("AdultYes");           // (no answer)
                    string at = screen + " " + what + (lost ? ", no answer" : "");
                    EveryPage.Settle(frame.Modal);
                    var read = new PageTexts(frame.Modal);
                    foreach (string text in new[] { CoinsTexts.ADULT_ASK, CoinsTexts.AdultWhy(what), "NO", "YES", lost ? CoinsTexts.ADULT_NOT_SENT : "YES" })
                        Assert.That(read.Find(text), Is.Not.Null, at + ": \"" + text + "\" is there once");
                    Assert.That(read.Faults(), Is.Empty, at);
                    UiButton nay = Find<UiButton>("AdultNo"), yea = Find<UiButton>("AdultYes");
                    Rect a = nay.worldBound, b = yea.worldBound;
                    Assert.That(new Vector3(a.width, a.height, a.y), Is.EqualTo(new Vector3(b.width, b.height, b.y)), at + ": as large, side by side");
                    Assert.That(a.height, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), at + ": high enough for a finger");
                    Assert.That(b.xMin - a.xMax, Is.GreaterThanOrEqualTo(16f), at + ": no finger takes both");
                    Assert.That(((StyleBoxFlat)nay.DrawnStyleBox(nay.GetDrawMode())).BgColor, Is.EqualTo(((StyleBoxFlat)yea.DrawnStyleBox(yea.GetDrawMode())).BgColor), at + ": neither stands out");
                    Assert.That(nay.resolvedStyle.fontSize, Is.EqualTo(yea.resolvedStyle.fontSize));
                    Assert.That(nay.resolvedStyle.color, Is.EqualTo(yea.resolvedStyle.color));
                }
                Press.TapOn(Find<UiButton>("AdultNo"), true);
                Assert.That(no, Is.EqualTo(1), screen + " " + what + ": a finger on NO");
            }
        }
    }
}
