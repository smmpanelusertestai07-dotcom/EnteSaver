// Lane sp-zones, tests only: Assets/WolfArena/Tests/UI/Coins/MoneySwitchTests.cs (EditMode, WolfArena.UI.Tests).
// The owner's rule W03 (Unity only: a money part switched off is hidden, not greyed) on the lobby's wallet bar and the
// COINS page. While the paid rooms show (CoinsPage.PaidCustomShown, which App/RoomsIntegration.cs sets to
// RoomsHooks.PaidShown of the game's server: its paid switch on and this build allowed to make the paid calls) all of it
// is as scripts/lobby_coins.gd shows it. While they do not, each part follows its own: ADD COINS and the packs with their
// BUY the server's buy switch, the DIAMONDS (the lobby's pill, the page's card with its WITHDRAW) what the player owns:
// who has some always sees them and withdraws them as long as the server's withdraw switch is on. A part that does not
// show leaves no word of being closed. A player build shows no money while ServerConfig.LiveWrites is off; unset: off.
// The server has said its settings here (every part on, SetUp); before it has, and what the pages say then: MoneyDoorsPageTests.
// The page and the pill follow it while they are open. The server here answers only what a test gives it (nothing leaves
// the test).
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>The network: every request kept, none answered but GET /v1/me once a test says what the player owns (Me).</summary>
    sealed class MoneySilentHttp : IHttp
    {
        public readonly List<HttpReq> Sent = new List<HttpReq>();
        public GDict Me;

        public void Send(HttpReq req, Action<HttpResp> done)
        {
            Sent.Add(req);
            if (Me != null && req.Method == "GET" && req.Url.EndsWith("/v1/me", StringComparison.Ordinal))
                done(new HttpResp { Result = 0, Code = 200, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(Me)) });
        }
    }

    /// <summary>A phone with its key made (its calls are signed and sent).</summary>
    sealed class MoneyPhone : ICloudLink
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

    /// <summary>The wallet bar and the COINS page, built in a bare host.</summary>
    public class MoneySwitchTests
    {
        /// <summary>This lane's local test server (calls to it go to MoneySilentHttp: nothing is sent).</summary>
        const string TEST_SERVER = "http://127.0.0.1:47897";

        UiFonts fonts;
        ServerApi api;
        MoneySilentHttp http;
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
            http = new MoneySilentHttp();
            api = new ServerApi(http, new FakeClock(), new FakeFiles(), null, new FakeLog()) { Cloud = new MoneyPhone() };
            api.SetCfg(ServerApi.DefaultCfg());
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

        /// <summary>One of the server's switches (cfg.features: "paid", "buy", "withdraw") as a new settings answer says it.</summary>
        void Switch(string what, bool on)
        {
            GDict c = api.Cfg.Duplicate(true);
            ((GDict)c["features"])[what] = on;
            api.SetCfg(c);
        }

        /// <summary>The player's coins and diamonds as GET /v1/me says them (before the COINS page opens, which asks it too: one call at
        /// a time).</summary>
        void Owns(long coins, long diamonds)
        {
            http.Me = new GDict { ["ok"] = true, ["coins"] = coins + diamonds, ["win_coins"] = diamonds, ["active"] = "", ["ledger"] = new List<object>() };
            api.FetchMe();
            Assert.That(api.WalletsKnown() && api.WinCoins == diamonds, Is.True, "(the wallets as the test sets them)");
        }

        int BuyButtons() => host.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith("CoinsBuy_", StringComparison.Ordinal)).ToList().Count;

        // ------------------------------------------------------------------ the switch

        [Test]
        public void EachMoneyPartFollowsItsOwnSwitch_UnsetIsOff_APlayerBuildShowsNoneWhileLiveWritesIsOff()
        {
            Owns(50, 30);
            Assert.That(CoinsPage.MoneyShown() || CoinsPage.AddShown() || CoinsPage.DiamondsShown(), Is.False, "no one said money shows: off");
            Owns(50, 0);
            // the game's switch (App/RoomsIntegration.cs): the server's paid switch, on a server this build may make the paid calls to
            CoinsPage.PaidCustomShown = () => RoomsHooks.PaidShown(api);
            Assert.That(CoinsPage.MoneyShown() && CoinsPage.AddShown() && CoinsPage.DiamondsShown(), Is.True, "a test server, its switches on (a server that does not say them: on)");
            Switch("buy", false);
            Assert.That(CoinsPage.AddShown() && CoinsPage.DiamondsShown(), Is.True, "while the paid rooms show: all of it, as Godot (a closed part says why)");
            Switch("buy", true);
            Switch("paid", false);
            Assert.That(CoinsPage.AddShown(), Is.True, "the paid rooms off: ADD COINS follows its own switch");
            Assert.That(CoinsPage.MoneyShown(), Is.True, "some of it shows");
            Assert.That(CoinsPage.DiamondsShown(), Is.False, "no diamonds to show");
            Switch("buy", false);
            Assert.That(CoinsPage.MoneyShown() || CoinsPage.AddShown() || CoinsPage.DiamondsShown(), Is.False, "all of it off: nothing");
            Owns(0, 1);
            Assert.That(CoinsPage.DiamondsShown() && CoinsPage.MoneyShown(), Is.True, "whoever owns diamonds always sees them");
            Assert.That(CoinsPage.AddShown(), Is.False);
            Switch("withdraw", false);
            Assert.That(CoinsPage.DiamondsShown(), Is.True, "also while none can be withdrawn: they are there");
            Assert.That(ServerConfig.LiveWrites, Is.False, "this build makes no live calls");
            bool calls = RoomTexts.PaidCallsOn(ServerConfig.BaseUrl), paid = RoomTexts.PaidShown(true, calls);
            Assert.That(CoinsTexts.AddShown(paid, true, calls) || CoinsTexts.DiamondsShown(paid, true, calls), Is.False,
                "a player build's live server while LiveWrites is off: no money, whatever its switches say and the player owns");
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

        /// <summary>The paid rooms are switched off: a player who owns diamonds keeps his pill; it goes with the last of them.</summary>
        [Test]
        public void TheDiamondsPillStaysForWhoOwnsDiamonds()
        {
            CoinsPage.PaidCustomShown = () => false;
            var lobby = new Lobby();
            VisualElement bar = LobbyWallets.Pill(lobby);
            var gems = bar.Q<UiButton>("GemPill");
            Assert.That(UiLayout.IsVisible(gems), Is.False, "the wallets not known yet");
            Owns(50, 30);
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.True, "30 diamonds: shown");
            Assert.That(LobbyWallets.WalletText(true), Is.EqualTo("30"));
            Assert.That(UiLayout.IsVisible(LobbyWallets.Pill(lobby).Q<UiButton>("GemPill")), Is.True, "a lobby built with them");
            var opened = new List<string>();
            LobbyHooks.OpenCoins = (l, focus) => opened.Add(focus);
            gems.EmitPressed();
            Assert.That(opened, Is.EqualTo(new[] { "win" }), "a tap: the COINS page on its DIAMONDS side");
            Owns(80, 0);
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.False, "none left: hidden with the paid rooms");
        }

        // ------------------------------------------------------------------ the COINS page

        /// <summary>The paid rooms are switched off: the DIAMONDS card and its WITHDRAW stay for a player who owns some, and lead to
        /// the WITHDRAW page, which takes the request; nothing leads to the hidden paid rooms.</summary>
        [Test]
        public void WithThePaidRoomsOffWhoOwnsDiamondsSeesAndWithdrawsThem()
        {
            CoinsPage.OpenPaidCustom = () => { };
            CoinsPage.PaidCustomShown = () => RoomsHooks.PaidShown(api);
            Switch("paid", false);
            Switch("buy", false);
            Owns(50, 130);
            CoinsPage.Open(host, "win");
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Not.Null, "the DIAMONDS card");
            Assert.That(Text("CoinsWinCount"), Is.EqualTo("130"));
            Assert.That(Text("CoinsWinSub"), Is.EqualTo("YOU CAN WITHDRAW THESE"));
            Assert.That(Find<UiButton>("CoinsWithdraw").Disabled, Is.False);
            Assert.That(Find<UiButton>("CoinsAddGo"), Is.Null, "(ADD COINS is switched off on its own)");
            Assert.That(BuyButtons(), Is.EqualTo(0));
            Assert.That(Find<VisualElement>("CoinsClosed"), Is.Null, "no word of a hidden part");
            VisualElement hint = Find<VisualElement>("CoinsWinHint");
            Assert.That(hint == null || !UiLayout.IsVisible(hint), Is.True, "nothing leads to the hidden paid rooms");
            Find<UiButton>("CoinsWithdraw").EmitPressed();
            Assert.That(Find<VisualElement>("WithdrawPage"), Is.Not.Null, "its WITHDRAW page");
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.False);
            // withdrawals switched off: the diamonds stay, WITHDRAW says why
            Switch("withdraw", false);
            CoinsPage.Open(host);
            Assert.That(Text("CoinsWinCount"), Is.EqualTo("130"), "the diamonds are still seen");
            Assert.That(Text("CoinsWinSub"), Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(Find<VisualElement>("CoinsClosed").Q<Label>("ClosedWhy").text, Is.EqualTo(ServerApi.OFF_TEXT["withdraw"]), "one part's words, not the hidden one's");
            // the last of them gone: the card goes with the paid rooms
            Owns(180, 0);
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Null);
            Assert.That(Find<VisualElement>("CoinsClosed"), Is.Null);
        }

        /// <summary>The paid rooms are switched off, buying is not: ADD COINS and the packs with their BUY stay.</summary>
        [Test]
        public void WithThePaidRoomsOffAddCoinsFollowsTheBuySwitch()
        {
            CoinsPage.PaidCustomShown = () => RoomsHooks.PaidShown(api);
            Switch("paid", false);
            CoinsPage.Open(host);
            Assert.That(Caption(Find<UiButton>("CoinsAddGo")), Is.EqualTo("ADD COINS"));
            Assert.That(BuyButtons(), Is.EqualTo(api.Packs().Count), "a BUY card per pack");
            Assert.That(Text("CoinsCheckNote"), Is.EqualTo(CoinsTexts.PAY_NOTE));
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Null, "no diamonds owned: no card");
            Switch("withdraw", false);
            Assert.That(Find<VisualElement>("CoinsClosed"), Is.Null, "no word of withdrawing, which does not show");
            Switch("buy", false);
            Assert.That(Find<UiButton>("CoinsAddGo"), Is.Null, "switched off: hidden, not greyed");
            Assert.That(BuyButtons(), Is.EqualTo(0));
            Assert.That(Find<VisualElement>("CoinsClosed"), Is.Null);
        }

        [Test]
        public void WhileMoneyIsOffTheCoinsPageHasNoDiamondsCardNoAddCoinsAndNoBuy()
        {
            CoinsPage.PaidCustomShown = () => false;
            Switch("paid", false);
            Switch("buy", false);
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(Find<VisualElement>("CoinsWallet_coins"), Is.Not.Null, "the COINS card stays");
            Assert.That(Text("CoinsDepositCount"), Is.EqualTo("--"));
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo(CoinsTexts.COINS_SAFE), "no word of entry fees");
            Assert.That(Find<UiButton>("CoinsAddGo"), Is.Null, "no ADD COINS");
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Null, "no DIAMONDS card");
            Assert.That(Find<UiButton>("CoinsWithdraw"), Is.Null, "no WITHDRAW");
            Assert.That(Find<VisualElement>("CoinsAddHead"), Is.Null, "no ADD COINS head");
            Assert.That(Find<UiGrid>("CoinsPacks"), Is.Null, "no packs");
            Assert.That(BuyButtons(), Is.EqualTo(0), "no BUY");
            Assert.That(Find<Label>("CoinsCheckNote"), Is.Null, "no pay note");
            // what stays: the total, TRANSACTIONS and the account
            Assert.That(Text("CoinsTotal"), Is.EqualTo("TOTAL  --"));
            Assert.That(Find<Label>("CoinsTotalHow"), Is.Null, "no word of diamonds under it");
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
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo(CoinsTexts.COINS_SAFE), "not NOT AVAILABLE RIGHT NOW");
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
        public void TheOpenCoinsPageFollowsTheSwitches()
        {
            CoinsPage.PaidCustomShown = () => RoomsHooks.PaidShown(api);
            CoinsPage.Open(host);
            Assert.That(BuyButtons(), Is.GreaterThan(0));
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Not.Null);
            Switch("paid", false);                  // (the page is built again on the server's new settings)
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null, "the page stays open");
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Null, "no diamonds: gone with the paid rooms");
            Assert.That(BuyButtons(), Is.GreaterThan(0), "buying is on");
            Switch("buy", false);
            Assert.That(BuyButtons(), Is.EqualTo(0), "its BUY gone");
            Assert.That(Find<UiButton>("CoinsAddGo"), Is.Null);
            Switch("buy", true);
            Switch("paid", true);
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
