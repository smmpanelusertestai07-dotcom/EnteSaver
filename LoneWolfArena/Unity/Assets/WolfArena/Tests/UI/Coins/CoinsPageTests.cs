// The coins lane's: the COINS page, BUY COINS and the PAY WITH UPI page (Screens/Coins) built in a bare host with a
// ServerApi whose network never answers (nothing leaves the test): what each shows, with Godot's node names and texts,
// and where each button goes (scripts/lobby_coins.gd, scripts/lobby_buy.gd on main).
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class CoinsPageTests
    {
        const string OID = "WA0123456789ABCDEF01234567";
        /// <summary>tests/server_unit.gd QR_B64: 29 x 29, white, three 7 x 7 finder squares.</summary>
        const string QR_B64 = "PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSIyOSIgaGVpZ2h0PSIyOSIgdmlld0JveD0iMCAwIDI5IDI5Ij48cmVjdCB3aWR0aD0iMjkiIGhlaWdodD0iMjkiIGZpbGw9IiNmZmYiLz48cmVjdCB4PSIyIiB5PSIyIiB3aWR0aD0iNyIgaGVpZ2h0PSI3IiBmaWxsPSIjMDAwIi8+PHJlY3QgeD0iMjAiIHk9IjIiIHdpZHRoPSI3IiBoZWlnaHQ9IjciIGZpbGw9IiMwMDAiLz48cmVjdCB4PSIyIiB5PSIyMCIgd2lkdGg9IjciIGhlaWdodD0iNyIgZmlsbD0iIzAwMCIvPjwvc3ZnPg==";

        /// <summary>The network: every request kept, none answered (but the next one, once, with Next).</summary>
        sealed class SilentHttp : IHttp
        {
            public readonly List<HttpReq> Sent = new List<HttpReq>();
            public GDict Next;

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Sent.Add(req);
                GDict answer = Next;
                Next = null;
                waiting = done;
                if (answer != null)
                    Answer(answer);
            }

            Action<HttpResp> waiting;

            /// <summary>The answer to the request sent last.</summary>
            public void Answer(GDict answer) =>
                waiting(new HttpResp { Result = 0, Code = 200, Body = new System.Text.UTF8Encoding(false).GetBytes(GodotJson.Stringify(answer)) });
        }

        /// <summary>A phone with its key made: its calls wait for the network (which never answers).</summary>
        sealed class KeyedPhone : ICloudLink
        {
            public string MyId => "a0000000000000000000000000000001";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "c2ln";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => new GDict();
        }

        /// <summary>A local test server's address (calls to it are sent, here to SilentHttp: nothing leaves the test).</summary>
        const string TEST_SERVER = "http://127.0.0.1:47841";

        UiFonts fonts;
        ServerApi api;
        SilentHttp http;
        VisualElement host;
        IPopupFrame frame;
        string urlWas;

        [SetUp]
        public void SetUp()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            http = new SilentHttp();
            api = new ServerApi(http, new FakeClock(), new FakeFiles(), null, new FakeLog());
            api.SetCfg(ServerApi.DefaultCfg());         // (the server said its settings: every part on)
            Services.Register(api);
            host = new VisualElement();
            frame = CoinsFrame.For(host);
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = () => true;     // [sp-zones] money on: the page as lobby_coins.gd's (off, W03: MoneySwitchTests)
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
            CoinsPage.SellerUrl = CoinsPage.SellerPage(LegalTexts.DOMAIN);
            CoinsFrame.LobbyFrame = null;
            CoinsTexts.TestMoney = false;
            Services.Reset();
            fonts.Dispose();
        }

        T Find<T>(string name) where T : VisualElement => host.Q<T>(name);

        string Text(string name) => Find<Label>(name)?.text;

        static string Caption(UiButton b) => UiKit.Child(b, "Caption") is Label cap ? cap.text : b.text;

        [Test]
        public void TheCoinsPageShowsBothWalletsAndThePacks()
        {
            CoinsPage.Open(host);
            Assert.That(frame.Modal, Is.Not.Null);
            Assert.That(Text("PageTitle"), Is.EqualTo("COINS"));
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(Find<VisualElement>("CoinsWallet_coins"), Is.Not.Null);
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Not.Null);
            Assert.That(Text("CoinsDepositCount"), Is.EqualTo("--"), "not known until the server said both");
            Assert.That(Text("CoinsWinCount"), Is.EqualTo("--"));
            Assert.That(Text("CoinsTotal"), Is.EqualTo("TOTAL  --"));
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo("FOR ENTRY FEES"));
            Assert.That(Text("CoinsWinSub"), Is.EqualTo("YOU CAN WITHDRAW THESE"));
            Assert.That(Text("CoinsOffline"), Is.EqualTo(CoinsTexts.OfflineNote(api)));
            Assert.That(Caption(Find<UiButton>("CoinsAddGo")), Is.EqualTo("ADD COINS"));
            Assert.That(Caption(Find<UiButton>("CoinsWithdraw")), Is.EqualTo("WITHDRAW"));
            Assert.That(Find<UiButton>("CoinsTx"), Is.Not.Null);
            Assert.That(Find<VisualElement>("CoinsWinHint"), Is.Null, "not opened on the DIAMONDS side");
            Assert.That(Find<VisualElement>("CoinsClosed"), Is.Null);
            var grid = Find<UiGrid>("CoinsPacks");
            List<object> packs = api.Packs();
            Assert.That(grid.childCount, Is.EqualTo(packs.Count));
            Assert.That(grid.Columns, Is.EqualTo(Mathf.Clamp(packs.Count, 1, 4)));
            for (int i = 0; i < packs.Count; i++)
                Assert.That(grid[i].name, Is.EqualTo("CoinsBuy_" + GV.Str(((GDict)packs[i])["id"])));
            Assert.That(Text("CoinsCheckNote"), Is.EqualTo(CoinsTexts.PAY_NOTE));
        }

        /// <summary>A row of packs is as wide as the page, its cards equal (GridContainer's expanding columns).</summary>
        [Test]
        public void ThePacksShareThePagesWidth()
        {
            using var window = new GodotWindow(fonts);
            window.Show(host);
            CoinsPage.Open(host);
            window.LayOut();
            var grid = Find<UiGrid>("CoinsPacks");
            Assert.That(grid.childCount, Is.EqualTo(4), "the built-in packs");
            Assert.That(grid.layout.width, Is.GreaterThan(1200f), "at 1280 x 720 (Godot's 1220)");
            float card = (grid.layout.width - 3f * 12f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                Assert.That(grid[i].layout.x, Is.EqualTo(i * (card + 12f)).Within(1f), grid[i].name);
                Assert.That(grid[i].layout.width, Is.EqualTo(card).Within(1f), grid[i].name);
                Assert.That(grid[i].layout.height, Is.EqualTo(236f), grid[i].name);
            }
        }

        [Test]
        public void TheDiamondsSideShowsHowToWinThem()
        {
            int paid = 0;
            CoinsPage.OpenPaidCustom = () => paid++;
            CoinsPage.PaidCustomShown = () => true;
            CoinsPage.Open(host, "win");
            Assert.That(CoinsPage.PageFocus, Is.EqualTo("win"));
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("CoinsWinHint")), Is.True, "the paid rooms show: the hint too");
            Assert.That(Text("CoinsWinHintText"), Is.EqualTo("WIN DIAMONDS IN PAID CUSTOM ROOMS"));
            Find<UiButton>("CoinsPaidGo").EmitPressed();
            Assert.That(paid, Is.EqualTo(1));
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsWinHint"), Is.Null);
        }

        /// <summary>W03 (the owner's rule: a money part switched off is hidden, not greyed): while the paid rooms are hidden
        /// (CoinsPage.PaidCustomShown false or unset: App/RoomsIntegration.cs sets it), the DIAMONDS side shows no WIN DIAMONDS IN
        /// PAID CUSTOM ROOMS hint and no PAID CUSTOM: they would lead to a tab that is not there.</summary>
        [Test]
        public void TheDiamondsSideHasNoPaidCustomHintWhileThePaidRoomsAreHidden()
        {
            int paid = 0;
            CoinsPage.OpenPaidCustom = () => paid++;
            CoinsPage.PaidCustomShown = () => false;
            CoinsPage.Open(host, "win");
            Assert.That(CoinsPage.PageFocus, Is.EqualTo("win"));
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("CoinsWinHint")), Is.False, "hidden, not greyed");
            Assert.That(CoinsPage.WinHintShown(), Is.False);
            CoinsPage.PaidCustomShown = null;
            Assert.That(CoinsPage.WinHintShown(), Is.False, "no one said the paid rooms show: hidden");
            CoinsPage.PaidCustomShown = () => true;
            CoinsPage.OpenPaidCustom = null;
            Assert.That(CoinsPage.WinHintShown(), Is.False, "PAID CUSTOM that leads nowhere: hidden");
            Assert.That(paid, Is.EqualTo(0));
        }

        [Test]
        public void WhatTheServerClosedSaysWhy()
        {
            ((GDict)api.Cfg["features"])["buy"] = false;
            CoinsPage.Open(host);
            var strip = Find<VisualElement>("CoinsClosed");
            Assert.That(strip, Is.Not.Null);
            Assert.That(strip.Q<Label>("ClosedWhy").text, Is.EqualTo(ServerApi.OFF_TEXT["buy"]));
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo(ServerApi.CLOSED_TEXT));
            var first = (UiButton)Find<UiGrid>("CoinsPacks")[0];
            Assert.That(UiLayout.GetMeta(first, "closed"), Is.EqualTo(true));
            first.EmitPressed();
            Assert.That(Find<VisualElement>("ClosedNotice"), Is.Not.Null, "a tap says why");
            Assert.That(Text("NoticeText"), Is.EqualTo(ServerApi.OFF_TEXT["buy"]));
            Find<UiButton>("NoticeOk").EmitPressed();
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null, "OK goes back to the page");
            // a maintenance: its own text, once
            api.Cfg["maintenance"] = "BACK AT 6 PM";
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsClosed").Q<Label>("ClosedWhy").text, Is.EqualTo("BACK AT 6 PM"));
        }

        /// <summary>
        /// Who sells the coins, and when money comes back: the game's website says it, and a link under the packs opens that page. It
        /// shows only while coins can be bought and the game has a website.
        /// </summary>
        [Test]
        public void TheLinkToTheSellerShowsWhileCoinsAreSold()
        {
            Assert.That(CoinsPage.SellerPage(""), Is.EqualTo(""), "no website yet: no page to open");
            Assert.That(CoinsPage.SellerPage("example.org"), Is.EqualTo("https://example.org/support"));
            Assert.That(CoinsPage.SellerUrl, Is.EqualTo(CoinsPage.SellerPage(LegalTexts.DOMAIN)));
            CoinsPage.SellerUrl = "";
            CoinsPage.Open(host);
            Assert.That(Find<UiButton>("CoinsSeller"), Is.Null, "no website: no dead link");
            CoinsPage.SellerUrl = CoinsPage.SellerPage("example.org");
            var phone = new FakePlatform();
            Services.Register<IPlatform>(phone);
            CoinsPage.Open(host);
            var link = Find<UiButton>("CoinsSeller");
            Assert.That(link, Is.Not.Null);
            Assert.That(link.text, Is.EqualTo("SELLER AND REFUNDS >>"));
            link.EmitPressed();
            Assert.That(phone.Opened, Is.EqualTo(new[] { "https://example.org/support" }));
            ((GDict)api.Cfg["features"])["buy"] = false;
            CoinsPage.Open(host);
            Assert.That(Find<UiGrid>("CoinsPacks"), Is.Not.Null, "(the packs, greyed)");
            Assert.That(Find<UiButton>("CoinsSeller"), Is.Null, "nothing is sold now");
        }

        [Test]
        public void AnOldVersionGetsUpdateNeeded()
        {
            api.Cfg["min_version_code"] = 999999L;
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Null);
            Assert.That(Find<VisualElement>("UpdateNeeded"), Is.Not.Null);
            Assert.That(Text("UpdateText"), Is.EqualTo(ServerApi.UPDATE_TEXT));
            Assert.That(Caption(Find<UiButton>("UpdateLater")), Is.EqualTo("OK"), "no link: OK alone");
            Assert.That(Find<UiButton>("UpdateGo"), Is.Null);
            Find<UiButton>("UpdateLater").EmitPressed();
            Assert.That(frame.Modal, Is.Null);
        }

        /// <summary>The two popups' texts wrap right of their icon, as wide as Godot's, and a closed page's strip wraps the
        /// server's longest text: no line runs out of its plate.</summary>
        [Test]
        public void TheClosedAndUpdateTextsWrapInsideTheirPlates()
        {
            using var window = new GodotWindow(fonts);
            window.Show(host);
            ((GDict)api.Cfg["features"])["buy"] = false;
            CoinsPage.ClosedNotice(frame, "buy");
            window.LayOut();
            Assert.That(Find<Label>("NoticeText").layout.width, Is.EqualTo(554f).Within(1f), "in the 680 px popup");
            CoinsPage.UpdatePanel(frame);
            window.LayOut();
            foreach (string text in new[] { "UpdateText", "UpdateOffline" })
                Assert.That(Find<Label>(text).layout.width, Is.EqualTo(576f).Within(1f), text + " in the 720 px popup");
            api.Cfg["maintenance"] = new System.Text.StringBuilder().Insert(0, "THE SERVER IS BEING MOVED. ", 6).ToString(0, (int)ServerApi.CFG_TEXT_MAX);
            CoinsPage.Open(host);
            window.LayOut();
            var strip = Find<VisualElement>("CoinsClosed");
            var why = strip.Q<Label>("ClosedWhy");
            Assert.That(strip.worldBound.xMax, Is.LessThanOrEqualTo(window.Root.worldBound.xMax));
            Assert.That(why.worldBound.xMax, Is.LessThanOrEqualTo(strip.worldBound.xMax - 13f), "inside the strip");
            Assert.That(why.layout.height, Is.GreaterThan(1.8f * why.resolvedStyle.fontSize), "on two lines");
        }

        [Test]
        public void APacksBuyMakesAnOrder()
        {
            api.Cloud = new KeyedPhone();
            CoinsPage.Open(host);
            var first = (UiButton)Find<UiGrid>("CoinsPacks")[0];
            first.EmitPressed();
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Null);
            Assert.That(Text("BuyWait"), Is.EqualTo("CREATING ORDER..."));
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("Spinner")), Is.True);
            Assert.That(CoinsPage.Back(), Is.True, "back: the COINS page");
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
        }

        [Test]
        public void AnOrderThatCannotBeMadeSaysWhy()
        {
            // no key on this phone yet: the call is answered at once, not sent (err "net")
            CoinsPage.Open(host);
            ((UiButton)Find<UiGrid>("CoinsPacks")[0]).EmitPressed();
            Label wait = Find<Label>("BuyWait");
            Assert.That(wait.text, Is.EqualTo(ServerApi.BuyErrText("net")));
            Assert.That(wait.text, Is.EqualTo("SERVER NOT REACHABLE"));
            Assert.That(wait.style.color.value, Is.EqualTo(UiKit.BAD));
            Assert.That(UiLayout.IsVisible(Find<VisualElement>("Spinner")), Is.False);
        }

        GDict Order(string qr = QR_B64) => ServerApi.CleanOrder(new GDict
        {
            ["oid"] = OID, ["pack"] = GV.Str(((GDict)api.Packs()[0])["id"]), ["coins"] = 100L, ["inr"] = "100.00",
            ["qr_svg"] = qr, ["pay_url"] = "", ["ttl"] = 180L,
        }, UiTime.TicksMs);

        [Test]
        public void ThePayPageShowsTheOrder()
        {
            GDict order = Order();
            Assert.That(order.IsEmpty(), Is.False);
            PayWatch watch = CoinsBuy.OpenPay(frame, order);
            Assert.That(Text("PageTitle"), Is.EqualTo("PAY WITH UPI"));
            var qr = Find<UiTextureRect>("PayQr");
            Assert.That(qr.Texture, Is.Not.Null);
            Assert.That(qr.Texture.width, Is.EqualTo(300));
            Assert.That(qr.Texture.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(Text("PayPrice"), Is.EqualTo("₹100.00 · 100 COINS"));
            Assert.That(Text("PayHow"), Is.EqualTo("Scan with any UPI app (GPay, PhonePe, Paytm...)"));
            Assert.That(Text("PayOrder"), Is.EqualTo("ORDER " + OID));
            Assert.That(Text("PayClock"), Is.EqualTo("03:00"));
            Assert.That(Text("PayNote"), Is.EqualTo("WAITING FOR YOUR PAYMENT..."));
            Assert.That(Find<UiButton>("PayDownload").Disabled, Is.False);
            Assert.That(watch.InTree, Is.True);
            // DOWNLOAD QR with no screen to take: TAKE A SCREENSHOT INSTEAD
            Find<UiButton>("PayDownload").EmitPressed();
            Assert.That(Text("PayNote"), Is.EqualTo("TAKE A SCREENSHOT INSTEAD"));
            // no QR: DOWNLOAD QR off
            CoinsBuy.OpenPay(frame, Order(""));
            Assert.That(Find<UiTextureRect>("PayQr").Texture, Is.Null);
            Assert.That(Find<UiButton>("PayDownload").Disabled, Is.True);
            Assert.That(watch.InTree, Is.False, "the first page went");
        }

        /// <summary>The test-world build with money (TestWorldBuild.MoneyOn): over the packs and beside the QR the pages say that this
        /// test app takes real money, on lines inside the page; no other build has the line.</summary>
        [Test]
        public void ATestAppThatTakesRealMoneySaysSoBeforeThePacksAndBesideTheQr()
        {
            CoinsPage.Open(host);
            Assert.That(Find<Label>("CoinsRealMoney"), Is.Null);
            CoinsBuy.OpenPay(frame, Order());
            Assert.That(Find<Label>("PayRealMoney"), Is.Null);
            CoinsTexts.TestMoney = true;
            using var window = new GodotWindow(fonts);
            window.Show(host);
            foreach (string page in new[] { "Coins", "Pay" })
            {
                if (page == "Coins")
                    CoinsPage.Open(host);
                else
                    CoinsBuy.OpenPay(frame, Order());
                window.LayOut();
                var line = Find<Label>(page + "RealMoney");
                Assert.That(line, Is.Not.Null, page);
                Assert.That(line.text, Is.EqualTo("THIS IS A TEST APP, BUT BUYING TAKES REAL MONEY. 1 RUPEE IS ENOUGH TO TRY."));
                VisualElement next = page == "Coins" ? Find<UiGrid>("CoinsPacks") : (VisualElement)Find<Label>("PayHow");
                Assert.That(line.worldBound.yMax, Is.LessThanOrEqualTo(next.worldBound.y + 1f), page + ": read before what comes next");
                Assert.That(line.worldBound.xMax, Is.LessThanOrEqualTo(window.Root.worldBound.xMax));
                VisualElement last = page == "Coins" ? Find<UiGrid>("CoinsPacks") : (VisualElement)Find<Label>("PayNote");
                Assert.That(last.worldBound.yMax, Is.LessThanOrEqualTo(window.Root.worldBound.yMax), page + ": everything still fits the page");
            }
            Assert.That(Find<Label>("PayRealMoney").layout.width, Is.LessThanOrEqualTo(471f), "the right column is as wide as before");
        }

        /// <summary>.. and nothing on the COINS page there promises a payment: the DIAMONDS card, the hint and the packs' note say that
        /// nothing is paid out, each inside its place, WITHDRAW beside the card's line; every other build says what it said.</summary>
        [Test]
        public void ATestAppsCoinsPagePromisesNoPayment()
        {
            CoinsPage.Open(host, "win");
            Assert.That(Text("CoinsWinSub"), Is.EqualTo("YOU CAN WITHDRAW THESE"));
            Assert.That(Text("CoinsWinHintSub"), Is.EqualTo(CoinsTexts.WIN_HINT_SUB));
            Assert.That(Text("CoinsCheckNote"), Is.EqualTo(CoinsTexts.PAY_NOTE));
            CoinsTexts.TestMoney = true;
            using var window = new GodotWindow(fonts);
            window.Show(host);
            CoinsPage.Open(host, "win");
            window.LayOut();
            Assert.That(Text("CoinsWinSub"), Is.EqualTo("TEST APP: NOTHING IS PAID OUT"));
            Assert.That(Text("CoinsWinHintSub"), Is.EqualTo("The winners of a paid match share its prize pool as diamonds. In this test app nothing is paid out."));
            Assert.That(Text("CoinsCheckNote"), Is.EqualTo("PAY WITH ANY UPI APP. COINS ARE FOR ENTRY FEES. IN THIS TEST APP NOTHING IS PAID OUT."));
            var card = Find<VisualElement>("CoinsWallet_diamonds");
            var sub = Find<Label>("CoinsWinSub");
            var go = Find<UiButton>("CoinsWithdraw");
            Assert.That(sub.worldBound.xMax, Is.LessThanOrEqualTo(go.worldBound.xMin + 0.5f), "left of WITHDRAW");
            Assert.That(go.worldBound.xMax, Is.LessThanOrEqualTo(card.worldBound.xMax + 0.5f), "WITHDRAW in its card");
            Assert.That(sub.worldBound.yMax, Is.LessThanOrEqualTo(card.worldBound.yMax + 0.5f), "the line in its card");
            Assert.That(new PageTexts(host).Faults(), Is.Empty);
        }

        /// <summary>The payment is told under LEAVE PAYMENT? too: the PAY page is gone, its last question brings the coins (+N COINS
        /// ADDED); with the page open again (STAY) that page says it.</summary>
        [Test]
        public void APaymentThatComesUnderLeavePaymentIsTold()
        {
            api.Cloud = new KeyedPhone();
            var added = new List<long>();
            api.CoinsAdded += added.Add;
            var paid = new GDict { ["ok"] = true, ["state"] = "paid", ["coins"] = 1L, ["balance"] = 201L, ["win_coins"] = 0L };
            foreach (bool stay in new[] { true, false })
            {
                GDict order = Order();
                PayWatch watch = CoinsBuy.OpenPay(frame, order);
                watch.Step(0, ServerApi.BUY_POLL_S, out _);
                CoinsBuy.AskLeave(frame, order);
                if (stay)
                    Find<UiButton>("ConfirmCancel").EmitPressed();
                http.Answer(paid);
                Assert.That(added, Is.EqualTo(stay ? new long[0] : new[] { 1L }), stay ? "STAY: the page itself says it" : "LEAVE PAYMENT?");
                http.Answer(new GDict { ["ok"] = true, ["coins"] = 201L, ["win_coins"] = 0L, ["ledger"] = new List<object>() });      // (/v1/me)
            }
        }

        [Test]
        public void TheQrsPictureIsTheRightWayUp()
        {
            Texture2D tex = CoinsBuy.QrTexture(QR_B64);
            Assert.That(tex.height, Is.EqualTo(300));
            // (Unity's rows: the bottom one first) the top left and top right finders, the bottom left one, white
            // bottom right
            Assert.That(tex.GetPixel(40, 299 - 40), Is.EqualTo(Color.black));
            Assert.That(tex.GetPixel(250, 299 - 40), Is.EqualTo(Color.black));
            Assert.That(tex.GetPixel(40, 299 - 250), Is.EqualTo(Color.black));
            Assert.That(tex.GetPixel(250, 299 - 250), Is.EqualTo(Color.white));
            Assert.That(CoinsBuy.QrTexture(""), Is.Null);
            UnityEngine.Object.DestroyImmediate(tex);
        }

        [Test]
        public void BackAndCancelOnlyCloseThePage()
        {
            GDict order = Order();
            CoinsBuy.OpenPay(frame, order);
            Assert.That(CoinsPage.Back(), Is.True);
            Assert.That(Caption(Find<UiButton>("ConfirmCancel")), Is.EqualTo("STAY"));
            Assert.That(Caption(Find<UiButton>("ConfirmOk")), Is.EqualTo("LEAVE"));
            Find<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(Find<VisualElement>("PayPage"), Is.Not.Null, "STAY: the same page again");
            Find<UiButton>("PayCancel").EmitPressed();
            Assert.That(Caption(Find<UiButton>("ConfirmOk")), Is.EqualTo("CANCEL PAYMENT"));
            Find<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null, "the order goes on: the COINS page");
        }

        /// The app start's own check still runs as COINS opens: the page's CHECKING... ends with that check.
        [Test]
        public void ThePagesCheckNoteEndsWithACheckThatRanAlready()
        {
            api.Cloud = new KeyedPhone();
            api.KeepOrder(Order());
            api.CheckOrders();                                // (the first hello's, with nobody to tell)
            Assert.That(http.Sent.Count, Is.EqualTo(1), "on its way");
            CoinsPage.Open(host);
            Assert.That(CoinsPage.CheckNote, Is.EqualTo(CoinsTexts.CheckingNote(1)));
            http.Answer(new GDict { ["ok"] = true, ["state"] = "pending" });
            Assert.That(CoinsPage.CheckNote, Is.EqualTo(CoinsTexts.CheckedNote(0)));
        }

        [Test]
        public void TheOrdersEnd()
        {
            GDict order = Order();
            CoinsBuy.OpenPay(frame, order);
            var page = Find<VisualElement>("PayPage");
            CoinsBuy.ShowEnd(frame, page, order, "expired");
            Assert.That(Text("PayEndText"), Is.EqualTo("QR EXPIRED"));
            Assert.That(page.style.opacity.value, Is.EqualTo(0.35f));
            Assert.That(Find<UiButton>("PayAgain"), Is.Not.Null);
            Assert.That(Text("PayEndSure"), Is.EqualTo(CoinsTexts.LEAVE_TEXT), "above TRY AGAIN: a payment already made still counts");
            CoinsBuy.ShowEnd(frame, page, order, "paid");
            Assert.That(host.Query<VisualElement>("PayEnd").ToList().Count, Is.EqualTo(1), "one end shown");
            Assert.That(Text("PayEndText"), Is.EqualTo("PAYMENT RECEIVED  +100 COINS"));
            Assert.That(Find<Label>("PayEndSure"), Is.Null);
            Assert.That(Text("PayEndSub"), Is.EqualTo("YOU HAVE -- COINS"));
            Assert.That(UiLayout.IsVisible(page), Is.False);
            Assert.That(page.parent.IndexOf(Find<VisualElement>("PayEnd")), Is.EqualTo(0));
            Find<UiButton>("PayDone").EmitPressed();
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            // TRY AGAIN: a new order of the same pack
            api.Cloud = new KeyedPhone();
            CoinsBuy.OpenPay(frame, order);
            CoinsBuy.ShowEnd(frame, Find<VisualElement>("PayPage"), order, "failed");
            Assert.That(Text("PayEndText"), Is.EqualTo("PAYMENT FAILED"));
            Assert.That(Text("PayEndSure"), Is.EqualTo(CoinsTexts.LEAVE_TEXT));
            Find<UiButton>("PayAgain").EmitPressed();
            Assert.That(Text("BuyWait"), Is.EqualTo("CREATING ORDER..."));
        }

        /// <summary>PAYMENT RECEIVED says what the payment brought (the answer's coins), not what the order was for (not as in Godot:
        /// Tools/ported_from/gap_money.txt ASKED TWICE).</summary>
        [Test]
        public void AReceivedPaymentSaysTheCoinsItBrought()
        {
            GDict order = Order();
            PayWatch watch = CoinsBuy.OpenPay(frame, order);
            api.Cloud = new KeyedPhone();
            http.Next = new GDict { ["ok"] = true, ["state"] = "paid", ["coins"] = 120L, ["balance"] = 130L, ["win_coins"] = 0L };
            watch.Step(0, ServerApi.BUY_POLL_S, out _);
            Assert.That(Text("PayEndText"), Is.EqualTo("PAYMENT RECEIVED  +120 COINS"));
        }

        /// <summary>A lobby that closes is let go of with its popups' frame: it stayed in memory, with all that it shows, until the
        /// next lobby opened its COINS page. One that closes when the next one is there already takes nothing from it.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void AClosedLobbyIsNotKeptByItsFrame(bool itsOwnStack)
        {
            using var window = new GodotWindow(fonts);
            VisualElement first = window.Show(new VisualElement { name = "Lobby" }), next = window.Show(new VisualElement { name = "NextLobby" });
            if (itsOwnStack)
            {
                var stacks = new Dictionary<VisualElement, IPopupFrame> { [first] = new CoinsFrame(first), [next] = new CoinsFrame(next) };
                CoinsFrame.LobbyFrame = h => stacks.TryGetValue(h, out var its) ? its : null;
            }
            IPopupFrame opened = CoinsFrame.For(first);
            Assert.That(CoinsFrame.For(first), Is.SameAs(opened), "one frame for a lobby");
            CoinsPage.Open(first);
            Assert.That(CoinsFrame.Current, Is.SameAs(opened));
            first.RemoveFromHierarchy();
            Assert.That(CoinsFrame.Current, Is.Null, "the lobby closed, its page open");
            Assert.That(CoinsPage.Back(), Is.False, "no page to go back in");
            Assert.That(HolderOf(first), Is.Empty);

            window.Show(first);
            CoinsFrame.For(first);
            opened = CoinsFrame.For(next);
            first.RemoveFromHierarchy();
            Assert.That(CoinsFrame.Current, Is.SameAs(opened), "the next lobby's is the one in use");
            CoinsPage.Open(next);
            Assert.That(CoinsPage.Back(), Is.True);
            next.RemoveFromHierarchy();
            Assert.That(HolderOf(first), Is.Empty);
            Assert.That(HolderOf(next), Is.Empty);
        }

        /// <summary>CoinsFrame's static fields that hold `lobby` or a frame of its.</summary>
        static List<string> HolderOf(VisualElement lobby)
        {
            var by = new List<string>();
            foreach (FieldInfo f in typeof(CoinsFrame).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object held = f.GetValue(null);
                if (held == lobby || (held is CoinsFrame frame && frame.Host == lobby))
                    by.Add(f.Name);
            }
            return by;
        }

        // ------------------------------------------------------------------ one popup stack with the lobby

        /// <summary>lobby_dialogs.gd: the lobby and the coins pages share one frame, lobby.dialogs (open_modal closes
        /// the one open, back() goes to the open one). Here the lobby's frame (LobbyDialogs at integration) is a
        /// frame of the same make over a lobby layer of its own, handed over by CoinsFrame.LobbyFrame.</summary>
        [Test]
        public void TheLobbysFrameIsTheOneStack()
        {
            var lobby = new VisualElement { name = "Lobby" };
            var dialogs = new CoinsFrame(lobby);
            CoinsFrame.LobbyFrame = h => h == lobby ? dialogs : null;
            Assert.That(CoinsFrame.For(lobby), Is.SameAs(dialogs));
            Assert.That(CoinsFrame.For(host), Is.Not.SameAs(dialogs), "another host: a frame of its own");
            // a lobby popup open: the COINS page takes its place
            dialogs.OpenModal("SELECT MODE");
            VisualElement lobbyPopup = dialogs.Modal;
            CoinsPage.Open(lobby);
            Assert.That(lobbyPopup.parent, Is.Null, "the lobby's popup went");
            Assert.That(dialogs.Modal.Q("CoinsPage"), Is.Not.Null, "the COINS page is the lobby's open one");
            Assert.That(lobby.Query("Modal").ToList().Count, Is.EqualTo(1), "one at a time");
            Assert.That(host.Q("Modal"), Is.Null, "nothing in a frame of the coins' own");
            // the PAY page open, then a lobby popup: the page goes, and its order's watch with it
            PayWatch watch = CoinsBuy.OpenPay(CoinsFrame.For(lobby), Order());
            Assert.That(lobby.Q("PayPage"), Is.Not.Null);
            dialogs.Notice("MATCH CALLED OFF", "The match could not start.");
            Assert.That(lobby.Q("PayPage"), Is.Null);
            Assert.That(watch.InTree, Is.False, "a late answer shows nothing");
            // a coins popup over a lobby popup: it takes its place, and the lobby's back goes to its own way back
            int backs = 0;
            CoinsPopups.NotEnough(lobby, 50, () => backs++);
            Assert.That(lobby.Q("NoCoins"), Is.Not.Null);
            Assert.That(lobby.Q("NoticeText"), Is.Null, "the lobby's notice went");
            dialogs.Back();
            Assert.That(backs, Is.EqualTo(1));
            // the PAY page's back: the lobby's back asks first (STAY)
            CoinsBuy.OpenPay(CoinsFrame.For(lobby), Order());
            dialogs.Back();
            Assert.That(Caption(lobby.Q<UiButton>("ConfirmCancel")), Is.EqualTo("STAY"));
            Assert.That(lobby.Query("Modal").ToList().Count, Is.EqualTo(1));
        }
    }
}
