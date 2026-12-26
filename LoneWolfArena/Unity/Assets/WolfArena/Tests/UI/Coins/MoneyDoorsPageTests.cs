// Tests only: Assets/WolfArena/Tests/UI/Coins/MoneyDoorsPageTests.cs (EditMode, WolfArena.UI.Tests).
// The money parts on the pages while the server has not said its settings yet, when its answer comes while a page is open, with
// each of its switches off alone, and with all of them off (gap_doors.txt THE MONEY PARTS UNTIL THE SERVER HAS SPOKEN; the same
// rule without pages: Tests/Server/MoneyDoorsTests.cs; the pages once the settings are known: MoneySwitchTests). The switch the
// pages ask is the game's own (App/RoomsIntegration.cs: RoomsHooks.PaidShown of the registered server). Nothing leaves the test.
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class MoneyDoorsPageTests
    {
        const string TEST_SERVER = "http://127.0.0.1:47897";
        static readonly string[] MONEY = { "buy", "paid", "withdraw", "gift" };

        /// <summary>The network: GET /v1/status is answered when the test says so (Say, Fail), GET /v1/me with what the player owns once a
        /// test gave it (Me) or with the refusal it named (Refuses); every other call gets no answer at once (the game sends one call at a
        /// time: one that waited would hold up the next question for the settings).</summary>
        sealed class DoorsHttp : IHttp
        {
            public Action<HttpResp> Asked;
            public GDict Me;
            public string Refuses;

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                if (req.Url.EndsWith(ServerApi.STATUS_PATH, StringComparison.Ordinal))
                    Asked = done;
                else if (Refuses != null)
                    done(new HttpResp { Code = 403, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(new GDict { ["ok"] = false, ["err"] = Refuses })) });
                else if (Me != null && req.Url.EndsWith("/v1/me", StringComparison.Ordinal))
                    done(Answer(Me));
                else
                    done(new HttpResp { Result = 2 });
            }

            static HttpResp Answer(GDict body) => new HttpResp { Code = 200, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(body)) };

            /// <summary>The settings come: the parts in `off` switched off, every other one on.</summary>
            public void Say(params string[] off) => SayAlso(new GDict(), off);

            /// <summary>The same with more settings in it (`cfg`: a maintenance's text, the owner's notice, ...).</summary>
            public void SayAlso(GDict cfg, params string[] off)
            {
                var features = new GDict();
                foreach (string part in MONEY)
                    features[part] = Array.IndexOf(off, part) < 0;
                cfg["features"] = features;
                Done(Answer(new GDict { ["ok"] = true, ["v"] = 2L, ["cfg"] = cfg }));
            }

            /// <summary>The question gets no answer.</summary>
            public void Fail() => Done(new HttpResp { Result = 2 });

            void Done(HttpResp said)
            {
                Action<HttpResp> done = Asked;
                Assert.That(done, Is.Not.Null, "the settings were asked for");
                Asked = null;
                done(said);
            }
        }

        SmalluiServices services;
        DoorsHttp http;
        ServerApi api;
        VisualElement host;
        string urlWas;

        [SetUp]
        public void SetUp()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TEST_SERVER);
            services = new SmalluiServices();
            LobbyHooks.ResetForTests();
            http = new DoorsHttp();
            Start();
            host = new VisualElement();
            CoinsTx.Filter = "all";
            CoinsWithdraw.Amount = 0;
            CoinsPage.OpenPaidCustom = () => { };
            CoinsPage.PaidCustomShown = () => Services.TryGet(out ServerApi now) && RoomsHooks.PaidShown(now);
        }

        [TearDown]
        public void TearDown()
        {
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
            CoinsFrame.LobbyFrame = null;
            CoinsTx.Filter = "all";
            CoinsWithdraw.Amount = 0;
            LobbyHooks.ResetForTests();
            services.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        /// <summary>A start of the app on this phone: its settings are asked for, and nothing is answered yet.</summary>
        void Start(GameState game = null)
        {
            api = new ServerApi(http, services.Clock, services.Files, game, services.Log) { Cloud = new MoneyPhone() };
            Services.Register(api);
            api.FetchConfig();
            Assert.That(api.SettingsKnown, Is.False);
        }

        void Owns(long coins, long diamonds)
        {
            http.Me = new GDict { ["ok"] = true, ["coins"] = coins + diamonds, ["win_coins"] = diamonds, ["active"] = "", ["ledger"] = new List<object>() };
            api.FetchMe();
            Assert.That(api.WalletsKnown() && api.WinCoins == diamonds, Is.True, "(the wallets as the test sets them)");
        }

        T Find<T>(string name) where T : VisualElement => host.Q<T>(name);

        string Text(string name) => Find<Label>(name)?.text;

        bool Shows(string name) => Find<VisualElement>(name) is VisualElement e && UiLayout.IsVisible(e);

        int BuyButtons() => host.Query<VisualElement>().Where(e => e.name != null && e.name.StartsWith("CoinsBuy_", StringComparison.Ordinal)).ToList().Count;

        RoomsScreen Rooms()
        {
            var screen = new RoomsScreen(new FakeRoomsLink(), new ServerRoomsAdapter(api), new RoomsEnv { Ticks = () => 1000 });
            screen.Open("rooms");
            return screen;
        }

        // ------------------------------------------------------------------ the answer comes while a page is open

        [Test]
        public void TheLobbysDiamondsPillComesWithTheAnswerAndStaysWhenALaterQuestionFails()
        {
            VisualElement bar = LobbyWallets.Pill(new Lobby());
            var gems = bar.Q<UiButton>("GemPill");
            Assert.That(UiLayout.IsVisible(bar.Q<UiButton>("CoinPill")), Is.True, "the COINS pill, as ever");
            Assert.That(UiLayout.IsVisible(gems), Is.False, "nobody knows yet whether the owner has them on");
            http.Say();
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.True, "the server has them on");
            api.FetchConfig();
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.True, "asked again: nothing flickers meanwhile");
            http.Fail();
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.True, "no answer: the last one stands");
            api.FetchConfig();
            http.Say("paid");
            LobbyWallets.FollowMoney(bar);
            Assert.That(UiLayout.IsVisible(gems), Is.False, "switched off: gone");
        }

        [Test]
        public void TheOpenCoinsPageGetsItsMoneyPartsWhenTheAnswerComes()
        {
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsPage"), Is.Not.Null);
            Assert.That(BuyButtons(), Is.EqualTo(0));
            foreach (string part in new[] { "CoinsAddGo", "CoinsAddHead", "CoinsWallet_diamonds", "CoinsWithdraw", "CoinsClosed", "CoinsTotalHow" })
                Assert.That(Find<VisualElement>(part), Is.Null, part);
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo(CoinsTexts.COINS_SAFE));
            http.Say();
            Assert.That(BuyButtons(), Is.EqualTo(api.Packs().Count), "ADD COINS and its packs, without opening the page again");
            foreach (string part in new[] { "CoinsAddGo", "CoinsAddHead", "CoinsWallet_diamonds", "CoinsWithdraw", "CoinsTotalHow" })
                Assert.That(Find<VisualElement>(part), Is.Not.Null, part);
            Assert.That(Find<UiButton>("CoinsWithdraw").Disabled, Is.False);
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo("FOR ENTRY FEES"));
        }

        [Test]
        public void TheOpenTransactionsPageGetsItsWithdrawalsWhenTheAnswerComes()
        {
            CoinsTx.Filter = "withdrawals";
            CoinsTx.Open(CoinsFrame.For(host));
            Assert.That(Shows("TxFilter_all") && Shows("TxFilter_added") && Shows("TxFilter_matches") && Shows("TxBalance"), Is.True);
            Assert.That(Shows("TxFilter_withdrawals") || Shows("TxGems"), Is.False);
            Assert.That(UiLayout.GetMeta(Find<UiButton>("TxFilter_all"), "on"), Is.EqualTo(true), "WITHDRAWALS was picked before: ALL while it does not show");
            http.Say();
            Assert.That(Shows("TxFilter_withdrawals") && Shows("TxGems"), Is.True);
            Assert.That(UiLayout.GetMeta(Find<UiButton>("TxFilter_withdrawals"), "on"), Is.EqualTo(true), "what was picked is picked again");
            Assert.That(UiLayout.GetMeta(Find<UiButton>("TxFilter_all"), "on"), Is.EqualTo(false));
        }

        [Test]
        public void TheOpenRoomsPageGetsItsPaidTabWhenTheAnswerComes()
        {
            RoomsScreen screen = Rooms();
            Assert.That(screen.Q("RoomsKind_free"), Is.Not.Null);
            Assert.That(screen.Q("RoomsKind_paid"), Is.Null);
            http.Say();
            Assert.That(screen.Q("RoomsKind_paid"), Is.Not.Null, "PAID CUSTOM, without opening the page again");
            api.FetchConfig();
            http.Fail();
            Assert.That(screen.Q("RoomsKind_paid"), Is.Not.Null, "a later question without an answer: it stays");
            screen.Drop();
        }

        /// <summary>SETTINGS, ONLINE is open: its row comes at its place with the answer and goes when the paid rooms are switched
        /// off; a page that is not there any more is left alone.</summary>
        [Test]
        public void TheOpenSettingsPageGetsItsPaidInvitesRowWhenTheAnswerComes()
        {
            var p = new SettingsPanel { EditHud = () => { } };
            p.Ready(new Vector2(1280f, 720f), false);
            p.ShowTab(4);
            Assert.That(p.Q("Toggle_paid_invites"), Is.Null);
            int rows = p.Body.childCount;
            http.Say();
            VisualElement toggle = p.Q("Toggle_paid_invites");
            Assert.That(toggle, Is.Not.Null, "without opening the page again");
            Assert.That(p.Body.childCount, Is.EqualTo(rows + 1));
            VisualElement row = toggle;
            while (row.parent != p.Body)
                row = row.parent;
            int at = p.Body.IndexOf(row);
            Assert.That(p.Body[at - 1].Q("Toggle_friend_requests"), Is.Not.Null, "right under Friend requests");
            Assert.That(p.Body[at + 1].Q("Toggle_vibration"), Is.Not.Null);
            Assert.That(UiLayout.GetMouseFilter(row), Is.Not.EqualTo(UiLayout.MOUSE_FILTER_STOP), "a finger drag that starts on it scrolls the page");
            api.FetchConfig();
            http.Say("paid");
            Assert.That(p.Q("Toggle_paid_invites"), Is.Null, "switched off while the page is open");
            Assert.That(p.Body.childCount, Is.EqualTo(rows));
            p.ShowTab(0);
            rows = p.Body.childCount;
            api.FetchConfig();
            http.Say();
            Assert.That(p.Body.childCount, Is.EqualTo(rows), "another page is open");
            Assert.That(p.Q("Toggle_paid_invites"), Is.Null);
        }

        /// <summary>An invitation to a paid room that reached the phone before the settings waits for them, and shows over the lobby once
        /// the server has said that the paid rooms are on.</summary>
        [Test]
        public void AnInvitationThatCameFirstWaitsForTheAnswer()
        {
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            CoinsPopups.ForgetPaidSwitch();
            Start(services.Game);
            api.TakeInvites(new List<object>
            {
                new GDict
                {
                    ["tid"] = "t2", ["host"] = new string('c', 32), ["host_name"] = "nightfox", ["name"] = "Friday Brawl", ["code"] = "424242",
                    ["fee"] = 20L, ["size"] = 2L, ["paid"] = 2L, ["total"] = 4L, ["pw"] = false, ["invited"] = 0L,
                },
            });
            var lobby = new Lobby();
            lobby.Ready(new Vector2(1280f, 720f));
            var side = new SearchLobby(lobby);
            bool Invited()
            {
                services.Clock.Ms += CoinsPopups.PAID_RECHECK_MS;     // (the lobby asks the switch once in this time)
                return PaidInvitePopup.Process(side, api, false);
            }
            Assert.That(Invited(), Is.False, "nobody knows yet whether the owner has the paid rooms on");
            http.Say("paid");
            Assert.That(Invited(), Is.False, "they are off");
            Assert.That(lobby.Dialogs.Modal, Is.Null);
            Assert.That(api.Invites.Count, Is.EqualTo(1), "it waits");
            api.FetchConfig();
            http.Say();
            Assert.That(Invited(), Is.True, "they are on");
            Assert.That(lobby.Dialogs.Modal?.Q("PaidInvite"), Is.Not.Null, "PAID CHALLENGE INVITE");
        }

        // ------------------------------------------------------------------ an account whose coins moved to another phone

        /// <summary>
        /// This phone's recovery code was used on another phone: the lobby's line says so by itself, before a maintenance and the
        /// owner's notice (UPDATE NEEDED alone comes first), and a tap opens COINS, whose page says what to do. A blocked account has
        /// its own words, so that line stays out of it.
        /// </summary>
        [Test]
        public void APhoneWhoseCoinsMovedSaysSoInTheLobbyAndLeadsToCoins()
        {
            string opened = null;
            LobbyHooks.OpenCoins = (at, focus) => opened = focus;
            http.SayAlso(new GDict { ["notice"] = "HELLO" });
            Assert.That(LobbyWallets.NoticeNow(), Is.EqualTo(("notice", "HELLO")), "nothing moved: the owner's notice");
            http.Refuses = "closed";
            api.FetchMe();
            Assert.That((api.Closed, api.AccountBlocked), Is.EqualTo((true, false)));
            Assert.That(LobbyWallets.NoticeNow(), Is.EqualTo(("moved", "COINS MOVED TO ANOTHER PHONE. NOT YOU? OPEN COINS")));
            Assert.That(UiKit.StringWidth("semi", LobbyWallets.MOVED_LINE, 17), Is.LessThan(1.8f * (LobbyPlaces.MODE_W - 54f)), "whole in its two lines");
            UiButton line = LobbyWallets.NoticeLine(new Lobby());
            Assert.That(UiLayout.IsVisible(line), Is.True);
            line.EmitPressed();
            Assert.That(opened, Is.EqualTo(""), "a tap opens COINS");
            Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(CoinsTexts.MOVED_TEXT), "which says what to do");
            Assert.That(SupportRules.MOVED, Is.EqualTo(CoinsTexts.MOVED_TEXT), "SUPPORT and INBOX say the same");
            api.FetchConfig();
            http.SayAlso(new GDict { ["maintenance"] = "BACK AT 5" });
            Assert.That(LobbyWallets.NoticeNow().kind, Is.EqualTo("moved"), "before a maintenance");
            api.FetchConfig();
            http.SayAlso(new GDict { ["min_version_code"] = (long)api.InstalledCode + 1L });
            Assert.That(LobbyWallets.NoticeNow().kind, Is.EqualTo("update"), "after UPDATE NEEDED");

            Start();
            http.SayAlso(new GDict { ["notice"] = "HELLO" });
            http.Refuses = "blocked";
            api.FetchMe();
            Assert.That((api.Closed, api.AccountBlocked), Is.EqualTo((true, true)));
            Assert.That(LobbyWallets.NoticeNow().kind, Is.EqualTo("notice"), "blocked: nothing moved");
        }

        // ------------------------------------------------------------------ who owns diamonds

        /// <summary>A player who owned diamonds when the server last said so sees them and can withdraw them at the next start, also
        /// while nothing is answered; the server decides on the request.</summary>
        [Test]
        public void WhoOwnsDiamondsSeesAndWithdrawsThemBeforeTheFirstAnswer()
        {
            http.Say();
            Owns(50, 130);
            Start();
            VisualElement bar = LobbyWallets.Pill(new Lobby());
            Assert.That(UiLayout.IsVisible(bar.Q<UiButton>("GemPill")), Is.True, "his pill");
            Assert.That(LobbyWallets.WalletText(true), Is.EqualTo("--"), "how many: the server says it");
            http.Me = null;
            CoinsPage.Open(host, "win");
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds"), Is.Not.Null, "his card");
            Assert.That(Find<UiButton>("CoinsAddGo"), Is.Null, "ADD COINS waits for the answer");
            Assert.That(BuyButtons(), Is.EqualTo(0));
            var go = Find<UiButton>("CoinsWithdraw");
            Assert.That(go.Disabled, Is.False);
            go.EmitPressed();
            Assert.That(Find<VisualElement>("WithdrawPage"), Is.Not.Null);
            Assert.That(Find<VisualElement>("WithdrawClosed"), Is.Null, "nothing is called switched off that nobody switched off");
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.False);
            http.Say("withdraw");
            Assert.That(Find<VisualElement>("WithdrawClosed"), Is.Not.Null, "the open page says it as soon as the server does");
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.True);
            api.FetchConfig();
            http.Say();
            Assert.That(Find<VisualElement>("WithdrawClosed"), Is.Null);
            Assert.That(Find<UiButton>("WithdrawGo").Disabled, Is.False);
        }

        // ------------------------------------------------------------------ one switch off, all of them off

        [Test]
        public void EachSwitchOffAloneTakesItsOwnPartAway([Values("buy", "paid", "withdraw", "gift")] string off)
        {
            http.Say(off);
            bool paid = off != "paid";
            VisualElement bar = LobbyWallets.Pill(new Lobby());
            Assert.That(UiLayout.IsVisible(bar.Q<UiButton>("GemPill")), Is.EqualTo(paid), "the DIAMONDS pill (no diamonds owned)");
            RoomsScreen rooms = Rooms();
            Assert.That(rooms.Q("RoomsKind_paid") != null, Is.EqualTo(paid), "PAID CUSTOM");
            rooms.Drop();
            CoinsPage.Open(host);
            Assert.That(Find<VisualElement>("CoinsWallet_diamonds") != null, Is.EqualTo(paid), "the DIAMONDS card");
            Assert.That(BuyButtons(), Is.EqualTo(api.Packs().Count), "ADD COINS (while the paid rooms show, a switched off one says so, as before)");
            Assert.That(Find<UiButton>("CoinsAddGo").Disabled, Is.False);
            Assert.That(Text("CoinsDepositSub"), Is.EqualTo(off == "buy" ? ServerApi.CLOSED_TEXT : "FOR ENTRY FEES"));
            string why = off == "buy" || off == "withdraw" ? ServerApi.OFF_TEXT[off] : null;
            Assert.That(Find<VisualElement>("CoinsClosed")?.Q<Label>("ClosedWhy").text, Is.EqualTo(why), "the page names the part that is off, and no other");
            if (paid)
                Assert.That(Text("CoinsWinSub"), Is.EqualTo(off == "withdraw" ? ServerApi.CLOSED_TEXT : "YOU CAN WITHDRAW THESE"));
        }

        /// <summary>The words that speak of money. "ENTRY" by itself is a fee's (ENTRY 20).</summary>
        static readonly Regex SPEAKS = new Regex(@"\b(diamonds?|entry|withdraw\w*|add coins|buy|bought|paid|pay|payments?|prizes?|upi|rupees?|deposit|winnings?|purchases?)\b|₹|\bRs\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Who may say them with every part off, and why.</summary>
        static readonly (string page, string text, string why)[] MAY =
        {
            ("LOGIN TERMS OF USE", null, "the paper says what holds once a part is on; its words are the owner's"),
            ("LOGIN PRIVACY POLICY", null, "the paper says what is kept once a part is on; its words are the owner's"),
            ("SETTINGS help, LICENCES", null, "the texts of other people's licences"),
            ("SETTINGS delete", SettingsAccount.DELETE_TEXT, "what stays on the servers when the data is deleted, whatever is on; its words are the owner's"),
            ("TRANSACTIONS with rows", null, "the player's own past: what he paid and got while it was on"),
        };

        static bool May(string page, string text)
        {
            foreach (var m in MAY)
                if (page.StartsWith(m.page, StringComparison.Ordinal) && (m.text == null || m.text == text))
                    return true;
            return false;
        }

        /// <summary>With every money part switched off and no diamonds owned, no page, popup or help line of the app says a word of
        /// money: the tests' own tour through all of them (EveryPage), each text a player can read there and behind a "?".</summary>
        [Test]
        public void WithEverySwitchOffNoPagePopupOrHelpLineSaysAWordOfMoney()
        {
            var found = new List<string>();
            int pages = 0, texts = 0;
            void Look(string page, VisualElement root)
            {
                pages++;
                var said = new List<string>();
                foreach (PageTexts.Shown t in new PageTexts(root).All)
                    said.Add(t.Text);
                root.Query<UiButton>().ForEach(b =>
                {
                    if (UiLayout.GetMeta(b, "help", null) is string help)
                        said.Add(help);
                });
                texts += said.Count;
                foreach (string text in said)
                    if (SPEAKS.IsMatch(text) && !May(page, text))
                        found.Add(page + ": " + text);
            }
            EveryPage.MoneyOff = true;
            try
            {
                foreach (Action<int, int, EveryPage.Look> group in new Action<int, int, EveryPage.Look>[]
                    { EveryPage.LoginAndWardrobe, EveryPage.LobbyAndCoins, EveryPage.Settings, EveryPage.Social, EveryPage.MatchScreens, EveryPage.Rooms })
                    group(1280, 720, Look);
            }
            finally
            {
                EveryPage.MoneyOff = false;
            }
            Assert.That(found, Is.Empty);
            Assert.That(pages, Is.GreaterThan(100), "the whole tour");
            Assert.That(texts, Is.GreaterThan(1000));
        }
    }
}
