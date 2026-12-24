// Tests only: Assets/WolfArena/Tests/UI/Coins/NoAccountCoinsPagesTests.cs (EditMode, WolfArena.UI.Tests).
// What the pages say on a new phone the game's server makes no account for today, many new players having come from its network (429
// "accounts"; gap_doors.txt NO ACCOUNT FOR THIS PHONE): the lobby, COINS, PAID CUSTOM and the free rooms, and what each shows once the
// account is made after all. When it is asked again: Tests/Server/NoAccountTests.cs; the line of the friends' and the rooms' page:
// CloudConnectionTests; SERVER IS FULL: CoinsPagesTests, PaidListTests. Nothing leaves the test.
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class NoAccountCoinsPagesTests
    {
        const string TEST_SERVER = "http://127.0.0.1:47897";
        const string MANY = "MANY NEW PLAYERS ON THIS NETWORK TODAY: TRY AGAIN TOMORROW, OR WITH ANOTHER NETWORK";

        /// <summary>The network: a hello is answered with `Hello`, once a test lets it (null: held), and everything else as an account is
        /// once there is one (else no answer).</summary>
        sealed class HelloHttp : IHttp
        {
            public HttpResp Hello;
            public int Hellos;
            Action<HttpResp> held;

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                if (!req.Url.EndsWith(ServerApi.HELLO_PATH, StringComparison.Ordinal))
                {
                    done(Hello != null && Hello.Code == 200 ? Hello : new HttpResp { Result = 2 });
                    return;
                }
                Hellos++;
                if (Hello == null)
                    held = done;
                else
                    done(Hello);
            }

            public void Say(int code, GDict body)
            {
                Hello = new HttpResp { Code = code, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(body)) };
                Action<HttpResp> done = held;
                held = null;
                done?.Invoke(Hello);
            }
        }

        /// <summary>The lobby is the scene on the screen (there the hello goes by itself).</summary>
        sealed class InLobby : ISceneFlow
        {
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneNames.Lobby;
        }

        static readonly GDict TOO_MANY = new GDict { ["ok"] = false, ["err"] = "accounts" };
        static GDict Account() => new GDict { ["ok"] = true, ["coins"] = 7L, ["win_coins"] = 0L, ["fresh"] = false, ["recovery"] = "", ["daily"] = 0L, ["ledger"] = new List<object>(), ["active"] = "" };

        SmalluiServices services;
        HelloHttp http;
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
            Services.Register<ISceneFlow>(new InLobby());
            http = new HelloHttp();
            api = new ServerApi(http, services.Clock, services.Files, null, services.Log) { Cloud = new MoneyPhone() };
            Services.Register(api);
            api.SetCfg(ServerApi.DefaultCfg());          // (the server said its settings: every part on)
            host = new VisualElement();
            frame = CoinsFrame.For(host);
            CoinsPopups.FullTold = false;
            CoinsPage.OpenPaidCustom = () => { };
            CoinsPage.PaidCustomShown = () => RoomsHooks.PaidShown(api);
        }

        [TearDown]
        public void TearDown()
        {
            CoinsPopups.FullTold = false;
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
            CoinsFrame.LobbyFrame = null;
            services.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        /// <summary>`seconds` of the app's frames, one a second.</summary>
        void Run(double seconds)
        {
            for (double t = 0.0; t < seconds; t += 1.0)
            {
                services.Clock.Ms += 1000;
                api.Process(1.0);
            }
        }

        /// <summary>The first hello of this phone, refused.</summary>
        void Refused()
        {
            http.Say(429, TOO_MANY);
            Run(1);
            Assert.That(api.Crowded && !api.HelloOk, Is.True);
        }

        /// <summary>The next one makes the account.</summary>
        void AccountMade()
        {
            http.Say(200, Account());
            Run(ServerApi.CROWDED_RETRY_S + 2.0);
            Assert.That(!api.NoAccount && api.HelloOk && api.WalletsKnown(), Is.True);
        }

        T Find<T>(string name) where T : VisualElement => host.Q<T>(name);

        string Text(string name) => Find<Label>(name)?.text;

        RoomsScreen Rooms(FakeRoomsLink link, bool paid)
        {
            var screen = new RoomsScreen(link, new ServerRoomsAdapter(api), new RoomsEnv { Ticks = () => 1000 });
            screen.Flow.RoomsPaid = paid;
            screen.Open("rooms");
            return screen;
        }

        /// <summary>Once a run, with the lobby bare and the player doing nothing else; never over a page.</summary>
        [Test]
        public void TheLobbySaysWhyOnceAndNeverOverAPage()
        {
            CoinsPopups.BareLobby(host, false);
            Assert.That(frame.Modal, Is.Null, "nothing refused yet");
            Refused();
            CoinsPopups.BareLobby(host, true);
            Assert.That(frame.Modal, Is.Null, "not in a search, a group or a room");
            CoinsPage.Open(host);
            VisualElement page = frame.Modal;
            CoinsPopups.BareLobby(host, false);
            Assert.That(frame.Modal, Is.SameAs(page), "not over COINS, which says it itself");
            frame.CloseModal();
            CoinsPopups.BareLobby(host, false);
            Assert.That(Text("NoticeText"), Is.EqualTo("Many new players joined on this network today, so this phone cannot play online yet. "
                + "Try again tomorrow, or with another network: mobile data, or another Wi-Fi. The game also asks again by itself.\n\nTRAINING still works."));
            Assert.That(host.Query<Label>().ToList().ConvertAll(l => l.text), Does.Contain("MANY NEW PLAYERS TODAY"), "its head");
            Find<UiButton>("NoticeOk").EmitPressed();
            Assert.That(frame.Modal, Is.Null);
            CoinsPopups.BareLobby(host, false);
            Assert.That(frame.Modal, Is.Null, "said once");
        }

        /// <summary>COINS is open while the answer comes, and again when the account is made half an hour later.</summary>
        [Test]
        public void TheCoinsPageSaysItWhileItIsOpenAndOpensOnceTheAccountIsMade()
        {
            CoinsPage.Open(host);
            Assert.That(Text("CoinsOffline"), Does.StartWith(ServerApi.NO_ANSWER), "no answer yet");
            Refused();
            Assert.That(Text("CoinsOffline"), Is.EqualTo(MANY));
            Assert.That(Find<UiButton>("CoinsAddGo").Disabled, Is.True, "ADD COINS needs an account");
            Assert.That(Text("CoinsDepositCount"), Is.EqualTo("--"));
            AccountMade();
            Assert.That(Find<Label>("CoinsOffline"), Is.Null);
            Assert.That(Find<UiButton>("CoinsAddGo").Disabled, Is.False);
            Assert.That(Text("CoinsDepositCount"), Is.EqualTo("7"));
        }

        /// <summary>PAID CUSTOM says the reason in the list's place, with no room to make; the free rooms' list says what the phone's connection
        /// says (Cloud.OfflineLine), whole on the page.</summary>
        [Test]
        public void TheRoomsPageSaysItOnBothTabs()
        {
            Refused();
            RoomsScreen paid = Rooms(new FakeRoomsLink { Online = false, OfflineLine = MANY }, true);
            VisualElement empty = paid.Q("PaidEmpty");
            Assert.That(empty, Is.Not.Null);
            Assert.That((empty.Q<Label>("EmptyText").text, empty.Q<Label>("PaidEmptySub").text), Is.EqualTo(("NO PAID ROOMS ON THIS PHONE YET", MANY)));
            Assert.That(empty.Q("PaidEmptyCreate"), Is.Null);
            using (var window = new GodotWindow(services.Fonts))
            {
                RoomsScreen free = Rooms(new FakeRoomsLink { Online = false, OfflineLine = MANY }, false);
                window.Show(free);
                Label l = free.Q("RoomsEmpty").Q<Label>("EmptyText");
                Assert.That(l.text, Is.EqualTo(MANY));
                Rect on = l.worldBound;
                Assert.That(on.xMin >= 0f && on.xMax <= UiRoot.VIEWPORT_WIDTH && on.height > 0f, Is.True, "on the page: " + on);
                free.Drop();
            }
            paid.Drop();
        }

        /// <summary>START and a paid room made all the same are answered at once, and their pages say the reason.</summary>
        [Test]
        public void ARefusedMatchOrPaidRoomSaysTheReasonToo()
        {
            Refused();
            var search = new MatchSearch(api);
            search.Quick(1, 1, 1);
            Assert.That((search.State, Searches.FailText(search.Err)), Is.EqualTo((MatchSearchState.Failed, MANY)));
            ServerReply said = null;
            api.CreateChallenge(new GDict { ["fee"] = 10L, ["size"] = 1L, ["code"] = "123456", ["name"] = "ROOM" }, r => said = r);
            Assert.That(said != null && !said.Ok, Is.True, "answered at once");
            Assert.That(ServerApi.ErrText(said.Err, said.Data), Is.EqualTo(MANY));
        }
    }
}
