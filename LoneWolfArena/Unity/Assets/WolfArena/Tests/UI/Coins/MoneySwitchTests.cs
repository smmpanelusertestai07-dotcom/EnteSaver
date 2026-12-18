// Lane sp-zones, tests only: Assets/WolfArena/Tests/UI/Coins/MoneySwitchTests.cs (EditMode, WolfArena.UI.Tests).
// The owner's rule W03 (Unity only: a money part switched off is hidden, not greyed) on the lobby's wallet bar and the
// COINS page. Money shows on one switch, the one the paid rooms read (CoinsPage.MoneyShown: CoinsPage.PaidCustomShown,
// which App/RoomsIntegration.cs sets to RoomsHooks.PaidShown of the game's server: its paid switch on and this build
// allowed to make the paid calls, so a player build shows no money while ServerConfig.LiveWrites is off; unset: off).
// Off: no DIAMONDS pill (GemPill), and on the COINS page no DIAMONDS card with its WITHDRAW, no ADD COINS, no packs with
// their BUY, no word of buying or withdrawing being closed. On: all of it as scripts/lobby_coins.gd shows it. The page
// and the pill follow the switch while they are open. The server here never answers (nothing leaves the test).
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The network: every request kept, none answered.</summary>
    sealed class MoneySilentHttp : IHttp
    {
        public readonly List<HttpReq> Sent = new List<HttpReq>();

        public void Send(HttpReq req, Action<HttpResp> done) => Sent.Add(req);
    }

    /// <summary>The wallet bar and the COINS page, built in a bare host.</summary>
    public class MoneySwitchTests
    {
        /// <summary>This lane's local test server (calls to it go to MoneySilentHttp: nothing is sent).</summary>
        const string TEST_SERVER = "http://127.0.0.1:47897";

        UiFonts fonts;
        ServerApi api;
        VisualElement host;
        string urlWas;

        [SetUp]
        public void SetUp()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            Services.Reset();
            LobbyHooks.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<IClock>(new FakeClock { Ms = 1000 });
            api = new ServerApi(new MoneySilentHttp(), new FakeClock(), new FakeFiles(), null, new FakeLog());
            Services.Register(api);
            host = new VisualElement();
            CoinsFrame.For(host);
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
        }

        [TearDown]
        public void TearDown()
        {
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
            CoinsFrame.LobbyFrame = null;
            LobbyHooks.ResetForTests();
            Services.Reset();
            fonts.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        T Find<T>(string name) where T : VisualElement => host.Q<T>(name);

        string Text(string name) => Find<Label>(name)?.text;

        static string Caption(UiButton b) => UiKit.Child(b, "Caption") is Label cap ? cap.text : b.text;

        /// <summary>The server's paid switch (cfg.features.paid) as a new settings answer says it.</summary>
        void PaidSwitch(bool on)
        {
            GDict c = api.Cfg.Duplicate(true);
            ((GDict)c["features"])["paid"] = on;
            api.SetCfg(c);
        }

        int BuyButtons() => host.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith("CoinsBuy_", StringComparison.Ordinal)).ToList().Count;

        // ------------------------------------------------------------------ the switch

        [Test]
        public void MoneyShowsOnThePaidRoomsSwitch_UnsetIsOff_APlayerBuildShowsNoneWhileLiveWritesIsOff()
        {
            Assert.That(CoinsPage.MoneyShown(), Is.False, "no one said money shows: off");
            CoinsPage.PaidCustomShown = () => false;
            Assert.That(CoinsPage.MoneyShown(), Is.False);
            CoinsPage.PaidCustomShown = () => true;
            Assert.That(CoinsPage.MoneyShown(), Is.True);
            // the game's switch (App/RoomsIntegration.cs): the server's paid switch, on a server this build may make the paid calls to
            CoinsPage.PaidCustomShown = () => RoomsHooks.PaidShown(api);
            Assert.That(CoinsPage.MoneyShown(), Is.True, "a test server, its paid switch on (a server that does not say it: on)");
            PaidSwitch(false);
            Assert.That(CoinsPage.MoneyShown(), Is.False, "the server switched the paid rooms off");
            PaidSwitch(true);
            Assert.That(CoinsPage.MoneyShown(), Is.True);
            Assert.That(ServerConfig.LiveWrites, Is.False, "this build makes no live calls");
            Assert.That(RoomTexts.PaidShown(true, RoomTexts.PaidCallsOn(ServerConfig.BaseUrl)), Is.False,
                "a player build's live server while LiveWrites is off: no money, whatever its switch says");
        }

        // ------------------------------------------------------------------ the lobby's DIAMONDS pill

        [Test]
        public void WhileMoneyIsOffTheDiamondsPillIsHiddenNotGreyed_TheCoinsPillKeepsItsPlace()
        {
            CoinsPage.PaidCustomShown = () => false;
            var lobby = new Lobby();
            VisualElement bar = LobbyWallets.Pill(lobby);
            var coins = bar.Q<UiButton>("CoinPill");
            var gems = bar.Q<UiButton>("GemPill");
            Assert.That(UiLayout.IsVisible(coins), Is.True, "the COINS pill");
            Assert.That(coins.style.left.value.value, Is.EqualTo(0f), "at the bar's left, as ever");
            Assert.That(gems, Is.Not.Null);
            Assert.That(UiLayout.IsVisible(gems), Is.False, "the DIAMONDS pill hidden");
            Assert.That(gems.Disabled, Is.False, "hidden, not greyed");
            CoinsPage.PaidCustomShown = null;
            Assert.That(UiLayout.IsVisible(LobbyWallets.Pill(lobby).Q<UiButton>("GemPill")), Is.False, "unset: off");
        }

        [Test]
        public void WhileMoneyIsOnTheDiamondsPillShowsAsGodotsAndOpensTheDiamondsSide()
        {
            CoinsPage.PaidCustomShown = () => true;
            var lobby = new Lobby();
            VisualElement bar = LobbyWallets.Pill(lobby);
            var gems = bar.Q<UiButton>("GemPill");
            Assert.That(UiLayout.IsVisible(gems), Is.True);
            Assert.That(gems.style.left.value.value, Is.EqualTo(LobbyRules.PILL_W + LobbyRules.PILL_GAP), "right of the COINS pill");
            Assert.That(gems.tooltip, Is.EqualTo("DIAMONDS"));
            var opened = new List<string>();
            LobbyHooks.OpenCoins = (l, focus) => opened.Add(focus);
            gems.EmitPressed();
            Assert.That(opened, Is.EqualTo(new[] { "win" }), "the COINS page on its DIAMONDS side");
        }

        [Test]
        public void TheDiamondsPillFollowsTheSwitch()
        {
            bool money = true;
            CoinsPage.PaidCustomShown = () => money;
            var lobby = new Lobby();
            VisualElement bar = LobbyWallets.Pill(lobby);
            var gems = bar.Q<UiButton>("GemPill");
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.True);
            money = false;
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.False, "switched off: gone");
            money = true;
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.True, "switched on: back");
            LobbyWallets.FollowMoney(null);         // (a lobby whose bar is not built yet)
        }

        // ------------------------------------------------------------------ the COINS page

        [Test]
        public void WhileMoneyIsOffTheCoinsPageHasNoDiamondsCardNoAddCoinsAndNoBuy()
        {
            CoinsPage.PaidCustomShown = () => false;
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(Find<VisualElement>("CoinsWallet_coins"), Is.Not.Null, "the COINS card stays");
            Assert.That(Text("CoinsDepositCount"), Is.EqualTo("--"));
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo("FOR ENTRY FEES"));
            Assert.That(Find<UiButton>("CoinsAddGo"), Is.Null, "no ADD COINS");
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Null, "no DIAMONDS card");
            Assert.That(Find<UiButton>("CoinsWithdraw"), Is.Null, "no WITHDRAW");
            Assert.That(Find<VisualElement>("CoinsAddHead"), Is.Null, "no ADD COINS head");
            Assert.That(Find<UiGrid>("CoinsPacks"), Is.Null, "no packs");
            Assert.That(BuyButtons(), Is.EqualTo(0), "no BUY");
            Assert.That(Find<Label>("CoinsCheckNote"), Is.Null, "no pay note");
            // what stays: the total, TRANSACTIONS and the account
            Assert.That(Text("CoinsTotal"), Is.EqualTo("TOTAL  --"));
            Assert.That(Find<UiButton>("CoinsTx"), Is.Not.Null);
            Assert.That(Find<VisualElement>("CoinsAccount") ?? Find<VisualElement>("CoinsPlayerId"), Is.Not.Null, "ACCOUNT");
            Assert.That(Find<UiButton>("CoinsRestore"), Is.Not.Null, "RESTORE COINS");
            Assert.That(Find<VisualElement>("CoinsClosed"), Is.Null);
            // opened on the DIAMONDS side (an old tap): nothing of it
            CoinsPage.Open(host, "win");
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Null);
            Assert.That(Find<VisualElement>("CoinsWinHint") == null || !UiLayout.IsVisible(Find<VisualElement>("CoinsWinHint")), Is.True);
            // unset: off too
            CoinsPage.PaidCustomShown = null;
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Null);
            Assert.That(BuyButtons(), Is.EqualTo(0));
        }

        [Test]
        public void WhileMoneyIsOffNothingSaysBuyingOrWithdrawingIsClosed_AMaintenanceStillSaysItsText()
        {
            CoinsPage.PaidCustomShown = () => false;
            ((GDict)api.Cfg["features"])["buy"] = false;
            ((GDict)api.Cfg["features"])["withdraw"] = false;
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsClosed"), Is.Null, "no word of a hidden part");
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo("FOR ENTRY FEES"), "not NOT AVAILABLE RIGHT NOW");
            api.Cfg["maintenance"] = "BACK AT 6 PM";
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsClosed").Q<Label>("ClosedWhy").text, Is.EqualTo("BACK AT 6 PM"), "the server's own text");
            Assert.That(BuyButtons(), Is.EqualTo(0));
        }

        [Test]
        public void WhileMoneyIsOnTheCoinsPageIsGodots_ASwitchedOffBuyIsGreyedAsThere()
        {
            CoinsPage.PaidCustomShown = () => true;
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsWallet_coins"), Is.Not.Null);
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Not.Null);
            Assert.That(Caption(Find<UiButton>("CoinsAddGo")), Is.EqualTo("ADD COINS"));
            Assert.That(Caption(Find<UiButton>("CoinsWithdraw")), Is.EqualTo("WITHDRAW"));
            Assert.That(Text("CoinsWinSub"), Is.EqualTo("YOU CAN WITHDRAW THESE"));
            Assert.That(Find<VisualElement>("CoinsAddHead"), Is.Not.Null);
            Assert.That(BuyButtons(), Is.EqualTo(api.Packs().Count), "a BUY card per pack");
            Assert.That(Text("CoinsCheckNote"), Is.EqualTo(CoinsTexts.PAY_NOTE));
            // the server's own buy switch off while money shows: lobby_coins.gd's greyed BUY and its why
            ((GDict)api.Cfg["features"])["buy"] = false;
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsClosed").Q<Label>("ClosedWhy").text, Is.EqualTo(ServerApi.OFF_TEXT["buy"]));
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo(ServerApi.CLOSED_TEXT));
            var first = (UiButton)Find<UiGrid>("CoinsPacks")[0];
            Assert.That(UiLayout.GetMeta(first, "closed"), Is.EqualTo(true), "greyed, as Godot");
        }

        [Test]
        public void TheOpenCoinsPageFollowsTheSwitch()
        {
            CoinsPage.PaidCustomShown = () => RoomsHooks.PaidShown(api);
            CoinsPage.Open(host);
            Assert.That(BuyButtons(), Is.GreaterThan(0));
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Not.Null);
            PaidSwitch(false);                      // (the page is built again on the server's new settings)
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null, "the page stays open");
            Assert.That(BuyButtons(), Is.EqualTo(0), "its BUY gone");
            Assert.That(Find<UiButton>("CoinsAddGo"), Is.Null);
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Null);
            PaidSwitch(true);
            Assert.That(BuyButtons(), Is.EqualTo(api.Packs().Count), "back");
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Not.Null);
            Assert.That(Find<UiButton>("CoinsAddGo"), Is.Not.Null);
        }
    }

    /// <summary>The whole lobby: its wallet bar follows the switch as the lobby follows its server (4 times a second).</summary>
    public class MoneySwitchLobbyTests
    {
        const string TEST_SERVER = "http://127.0.0.1:47897";
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeClock clock;
        FakeLog log;
        ServerApi api;
        string urlWas;

        [SetUp]
        public void SetUp()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            Services.Reset();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            clock = new FakeClock { Ms = 1000 };
            log = new FakeLog();
            var files = new FakeFiles();
            // a new install's settings and a player who has a name (LobbyTests' lobby)
            var game = new GameState(files, clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });
            api = new ServerApi(new MoneySilentHttp(), clock, new FakeFiles(), null, log);
            Services.Register(api);
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
            CoinsPage.PaidCustomShown = () => RoomsHooks.PaidShown(api);       // App/RoomsIntegration.cs's switch
        }

        [TearDown]
        public void TearDown()
        {
            CoinsPage.PaidCustomShown = null;
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        void PaidSwitch(bool on)
        {
            GDict c = api.Cfg.Duplicate(true);
            ((GDict)c["features"])["paid"] = on;
            api.SetCfg(c);
        }

        [Test]
        public void TheLobbysDiamondsPillGoesAndComesWithTheServersPaidSwitch()
        {
            PaidSwitch(false);
            var view = new Lobby();
            view.Ready(VIEW);
            var gems = view.WalletBar.Q<UiButton>("GemPill");
            Assert.That(UiLayout.IsVisible(view.WalletBar.Q<UiButton>("CoinPill")), Is.True);
            Assert.That(UiLayout.IsVisible(gems), Is.False, "built while money is off: hidden");
            PaidSwitch(true);
            view.Process(Lobby.GATE_S + 0.01);
            Assert.That(UiLayout.IsVisible(gems), Is.True, "followed: the switch on");
            PaidSwitch(false);
            view.Process(0.01);
            Assert.That(UiLayout.IsVisible(gems), Is.True, "asked again only at the lobby's next look (4 times a second)");
            view.Process(Lobby.GATE_S);
            Assert.That(UiLayout.IsVisible(gems), Is.False, "the switch off: hidden again");
        }
    }
}
