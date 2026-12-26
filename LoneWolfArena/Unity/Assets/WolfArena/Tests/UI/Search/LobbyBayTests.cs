// MONSOON BAY against real players in the lobby (UI/Screens/Search/LobbyOnline.Bay.cs, Game/Online/BaySearch.cs), on the fake
// ticket desk: closed it is the match against bots at once; open it asks for a seat on the big map, counts who waits, offers
// the match against bots after a while, and offers it whenever the search ended without a match: nobody stands before a
// closed door. A seat loads the online match; a seat in another match goes back.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Bay;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyBayTests
    {
        TicketDesk desk;
        FakeLobby lobby;
        FakeSceneFlow flow;
        GameState game;
        ServerApi api;
        Cloud cloud;
        UiFonts fonts;
        LobbyOnline online;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            BanNotice.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            flow = new FakeSceneFlow();
            Services.Register<ISceneFlow>(flow);
            game = SearchGame.Make();
            foreach (var pair in GameState.DEFAULT_SETTINGS)        // (a mode that is chosen is saved with all of them)
                game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS)
                game.Settings[pair.Key] = pair.Value;
            game.Profile["name_set"] = true;
            Services.Register(game);
            api = new ServerApi(null, new FakeClock(), new FakeFiles(), null, new FakeLog());
            Services.Register(api);
            Open(true);
            desk = new TicketDesk();
            lobby = new FakeLobby();
            cloud = null;
            online = new LobbyOnline(desk.NewSearch, () => cloud);
            LobbyHooks.Online = online;
            BayStart.Wanted = false;
        }

        [TearDown]
        public void TearDown()
        {
            BayStart.Wanted = false;
            BanNotice.ResetForTests();
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        void Open(bool open)
        {
            GDict cfg = ServerApi.DefaultCfg();
            if (open)
                cfg["bay_open"] = true;
            api.SetCfg(cfg);
        }

        /// `seconds` of frames, each ask answered "wait" with `waiting` people at once.
        void Run(double seconds, long waiting)
        {
            for (double t = 0.0; t < seconds - 1e-9; t += 0.1)
            {
                online.Process(0.1);
                if (desk.Open > 0)
                    desk.Wait(waiting, 2000);
            }
        }

        void UntilAsked()
        {
            for (int i = 0; i < 200 && desk.Open == 0; i++)
                online.Process(0.1);
            Assert.That(desk.Open, Is.EqualTo(1), "an ask is out");
        }

        void Search(long waiting = 1)
        {
            online.StartBay(lobby);
            desk.Wait(waiting, 2000);
        }

        void SeatIn(int mode, int map) => desk.Answer(new ServerReply
        {
            Ok = true,
            Data = new GDict
            {
                ["room"] = "q-bay", ["slot"] = 7L, ["team"] = 7L, ["mode"] = (long)mode, ["map"] = (long)map, ["url"] = TicketDesk.SEAT_URL, ["ticket"] = "payload.mac",
            },
        });

        UiButton Ok => lobby.Root.Q<UiButton>("ConfirmOk");

        /// The way on is there and leads to the match against bots.
        void BotsAreOffered(string what)
        {
            Assert.That(Ok, Is.Not.Null, what);
            Assert.That(lobby.Dialogs.Modal.Query<Label>().ToList().ConvertAll(l => l.text), Does.Contain("MONSOON BAY"), what);
            Assert.That(BayStart.Wanted, Is.False, "nothing starts by itself");
            Ok.EmitPressed();
            Assert.That(BayStart.Wanted, Is.True, what + ": the match against bots");
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false }), what + ": the page of a match on this phone comes up");
            Assert.That(online.SearchKind(), Is.EqualTo(""));
        }

        /// The lobby with its mode page open and MONSOON BAY picked there.
        static Lobby Picked()
        {
            var view = new Lobby();
            view.Ready(new Vector2(1280f, 720f));
            view.Dialogs.SelectMode();
            view.Dialogs.Modal.Q<UiButton>("Mode_bay").EmitPressed();
            return view;
        }

        static string PageWords(Lobby view)
        {
            VisualElement page = view.Dialogs.Modal;
            return page.Q<UiButton>("Mode_bay").Q<Label>("ModeHint").text + " | " + page.Q<Label>("ModeFacts").text + " | levels " + (page.Q("LevelTiles") != null);
        }

        // ------------------------------------------------------------------------------------- open or closed

        [Test]
        public void ClosedItIsTheMatchAgainstBotsAtOnce()
        {
            Open(false);
            Assert.That((((IBayOnline)online).BayOpen, LobbyHooks.BayOpen), Is.EqualTo((false, false)));
            Lobby view = Picked();
            Assert.That(PageWords(view), Is.EqualTo("20 players, 9 minutes, bots | 20 PLAYERS  ·  BOTS  ·  9 MINUTES | levels True"));
            Assert.That(view.ModeFormat.text, Is.EqualTo("20 players  ·  Bot: Easy"));
            view.Dialogs.Modes.Play.EmitPressed();
            Assert.That(BayStart.Wanted, Is.True);
            Assert.That(desk.Asks, Is.Empty, "the match server is asked nothing");
        }

        [Test]
        public void OpenItsRowSearchesForRealPlayersAndTheTabCountsWhoWaits()
        {
            Lobby view = Picked();
            Assert.That(PageWords(view), Is.EqualTo("Up to 20 real players, 9 minutes | UP TO 20 PLAYERS  ·  ONLINE  ·  9 MINUTES | levels False"), "no bots, no level of theirs");
            Assert.That(view.ModeFormat.text, Is.EqualTo("Up to 20 players  ·  Online"));
            Assert.That(desk.Searches, Is.EqualTo(0), "a tap only picks");
            view.Dialogs.Modes.Play.EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "the page goes: the search tab hangs over the lobby");
            Assert.That(BayStart.Wanted, Is.False);
            Assert.That(desk.Searches, Is.EqualTo(1));
            Assert.That((desk.Last.Get("mode"), desk.Last.Has("group")), Is.EqualTo(((object)4L, false)), "everybody on his own");
            Assert.That(desk.Last.Get("maps"), Is.EqualTo(new List<object> { 3L }), "on the big map alone");
            Assert.That(online.SearchKind(), Is.EqualTo("bay"));
            view.Process(0.016);
            view.UpdateStartGate();
            Assert.That((view.Search.Line.text, UiLayout.IsVisible(view.Search.Players)), Is.EqualTo(("CONNECTING...", false)), "nobody counted yet");
            Assert.That(UiLayout.IsVisible(view.MatchingPlate), Is.True, "MATCHING... in PLAY's place");
            desk.Wait(3, 2000);
            online.Process(1.5);
            view.Process(0.016);
            Assert.That((view.Search.Line.text, view.Search.Timer.text, view.Search.Players.text), Is.EqualTo(("MONSOON BAY", "0:01", "3 OF 20 PLAYERS")));
            Assert.That(UiLayout.IsVisible(view.Search.Players), Is.True);
            view.StartBay();
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo("CANCEL THE SEARCH FIRST"), "one search at a time");
            view.Dialogs.CloseModal();
            view.Search.Cancel.EmitPressed();
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(desk.Leaves, Is.EqualTo(1), "out of the line");
            view.UpdateStartGate();
            Assert.That(UiLayout.IsVisible(view.StartButton), Is.True);
        }

        /// The lobby's card follows the server's word while it stands there.
        [Test]
        public void TheCardSaysWhoPlaysThereAsSoonAsTheServerOpensIt()
        {
            Open(false);
            Lobby view = Picked();
            view.Dialogs.CloseModal();
            Assert.That(view.ModeFormat.text, Is.EqualTo("20 players  ·  Bot: Easy"));
            Open(true);
            view.UpdateStartGate();
            Assert.That(view.ModeFormat.text, Is.EqualTo("Up to 20 players  ·  Online"));
            Open(false);
            view.UpdateStartGate();
            Assert.That(view.ModeFormat.text, Is.EqualTo("20 players  ·  Bot: Easy"));
        }

        [Test]
        public void AGameTheServerTakesNoMorePlaysThereAgainstBots()
        {
            GDict cfg = ServerApi.DefaultCfg();
            cfg["bay_open"] = true;
            cfg["min_version_code"] = api.InstalledCode + 1;
            api.SetCfg(cfg);
            Assert.That(((IBayOnline)online).BayOpen, Is.False);
        }

        // ------------------------------------------------------------------------------------- the wait

        [Test]
        public void TheMatchAgainstBotsIsOfferedAfterTwentySecondsAndTheSearchGoesOnUntilItIsTaken()
        {
            Search(2);
            Run(19.8, 2);
            Assert.That(online.OffersBots, Is.False, "not yet");
            Run(0.4, 5);
            Assert.That(online.OffersBots, Is.True);
            Assert.That(online.OffersWarmUp, Is.False, "the hall's warm-up is the quick match's");
            lobby.Covered = true;
            Assert.That(online.OffersBots, Is.False, "not over a page");
            lobby.Covered = false;
            Run(30.0, 5);
            online.SearchPlayers(out int found, out int needed);
            Assert.That((online.SearchKind(), found, needed), Is.EqualTo(("bay", 5, 20)), "nothing stops by itself");
            Assert.That(BayStart.Wanted, Is.False);
            online.PlayWithBots();
            Assert.That(BayStart.Wanted, Is.True);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false }), "its page comes up");
            Assert.That((desk.Leaves, online.SearchKind()), Is.EqualTo((1, "")), "nobody waits for this phone");
        }

        [Test]
        public void WithoutAnAnswerOfTheServerTheBotsAreOfferedSooner()
        {
            online.StartBay(lobby);
            for (double t = 0.0; t < BaySearch.OFFER_ALONE_S - 0.2; t += 0.1)
                online.Process(0.1);
            Assert.That(online.OffersBots, Is.False);
            for (int i = 0; i < 4; i++)
                online.Process(0.1);
            Assert.That(online.OffersBots, Is.True, "no line: nobody has to wait for it");
        }

        static string Words(WarmUpOffer plate) => ((Label)UiKit.Child(plate.Button, "Caption")).text;

        [Test]
        public void ThePlateUnderTheTabSaysWhatIsOffered()
        {
            var tab = new SearchTab();
            lobby.Root.Add(tab);
            Search(2);
            Run(BaySearch.OFFER_S + 0.2, 2);
            var plate = tab.Q<WarmUpOffer>();
            Assert.That(UiLayout.IsVisible(plate), Is.True);
            Assert.That((Words(plate), plate.GoesOn.text), Is.EqualTo(("PLAY WITH BOTS NOW", "OR WAIT FOR REAL PLAYERS")));
            plate.Button.EmitPressed();
            Assert.That(BayStart.Wanted, Is.True);
            online.Process(0.1);
            Assert.That(UiLayout.IsVisible(plate), Is.False);
            // the quick match's own plate says its own words again (back from that match)
            BayStart.Wanted = lobby.StartDisabled = false;
            Assert.That(online.Start(lobby, "quick", 1), Is.EqualTo(""));
            desk.Wait(1, 2000);
            online.Process(0.1);
            Assert.That((UiLayout.IsVisible(plate), Words(plate), plate.GoesOn.text), Is.EqualTo((true, "WARM UP WITH A BOT", "THE SEARCH GOES ON")));
        }

        // ------------------------------------------------------------------------------------- the end of a search

        [Test]
        public void TooFewPeopleIsNoDeadEnd()
        {
            Search(2);
            UntilAsked();
            desk.Fail("few");
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(lobby.Texts(), Does.Contain("There are not enough real players right now. Do you want to play against bots?"));
            lobby.Root.Q<UiButton>("ConfirmCancel").EmitPressed();
            Assert.That(lobby.Dialogs.Modal, Is.Null);
            Assert.That(BayStart.Wanted, Is.False);
            int before = desk.Searches;
            online.StartBay(lobby);
            Assert.That((desk.Searches, online.SearchKind()), Is.EqualTo((before + 1, "bay")), "or he looks once more");
            desk.Fail("few");
            BotsAreOffered("few");
        }

        [TestCase("full")]
        [TestCase("match_off")]
        [TestCase("net")]
        public void AServerThatCannotGiveAMatchIsNoDeadEnd(string err)
        {
            online.StartBay(lobby);
            for (int i = 0; i < 400 && online.SearchKind().Length != 0; i++)
            {
                if (desk.Open > 0)
                    desk.Fail(err);
                online.Process(0.1);
            }
            Assert.That(lobby.Texts(), Does.Contain(Searches.FailText(err)));
            BotsAreOffered(err);
        }

        [TestCase("closed")]
        [TestCase("nobody")]
        [TestCase("group")]
        public void ARefusalIsNoDeadEnd(string err)
        {
            online.StartBay(lobby);
            desk.Fail(err);
            BotsAreOffered(err);
        }

        [Test]
        public void AnOldGameIsToldToUpdateAndABanSaysHowLong()
        {
            online.StartBay(lobby);
            desk.Fail("version");
            Assert.That(Ok, Is.Null);
            Assert.That(string.Join("|", lobby.Texts()), Does.Contain("UPDATE"));
            lobby.Dialogs.CloseModal();
            online.StartBay(lobby);
            desk.Fail("banned", new GDict { ["until"] = 0L, ["level"] = 1L });
            Assert.That(Ok, Is.Null);
            Assert.That(lobby.Root.Q("BanNotice"), Is.Not.Null);
        }

        // ------------------------------------------------------------------------------------- the seat

        [Test]
        public void ASeatLoadsTheMatchOnTheBigMap()
        {
            Search(12);
            UntilAsked();
            SeatIn(4, 3);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the online match");
            GDict tm = game.TeamMatch;
            Assert.That((tm.Get("size"), tm.Get("online"), tm.Get("mode_id"), tm.Get("map")), Is.EqualTo(((object)1L, (object)true, (object)"bay", (object)3L)));
            Assert.That(GameScenes.ArenaScene(tm), Is.EqualTo(SceneNames.TeamArenaNet));
            MatchSearch handed = Searches.TakeSeated();
            Assert.That((handed.Seat.Slot, handed.Seat.Mode, handed.Seat.Map), Is.EqualTo((7, 4, 3)));
            Assert.That(online.Bay, Is.Null, "the search is the match's now");
            Assert.That(desk.Leaves, Is.EqualTo(0));
        }

        /// A match server without the big map seats the ask in the hall: that seat goes back.
        [TestCase(4, 1)]
        [TestCase(1, 1)]
        [TestCase(1, 3)]
        public void ASeatInAnotherMatchGoesBack(int mode, int map)
        {
            Search(2);
            UntilAsked();
            SeatIn(mode, map);
            Assert.That(lobby.Loads, Is.Empty);
            Assert.That(desk.Leaves, Is.EqualTo(1), "given back at once");
            Assert.That(lobby.Texts(), Does.Contain("There are not enough real players right now. Do you want to play against bots?"));
            BotsAreOffered("another match");
        }

        // ------------------------------------------------------------------------------------- the others

        static Cloud Group(int n, string leader)
        {
            var c = new Cloud(null, null, null, null, null, null);
            var members = new List<object>();
            for (int i = 0; i < n; i++)
                members.Add(new GDict { ["id"] = ((char)('a' + i)).ToString(), ["name"] = "PLAYER " + i });
            c.Group = new GDict { ["gid"] = "g1", ["leader"] = leader, ["members"] = members };
            c.MyId = "a";
            return c;
        }

        [Test]
        public void ATeamsLeaderIsToldThatEverybodyPlaysAloneThere()
        {
            cloud = Group(2, "a");
            online.StartBay(lobby);
            Assert.That(desk.Asks, Is.Empty, "asked first");
            Assert.That(lobby.Texts(), Does.Contain("Everybody plays alone in MONSOON BAY. Your team stays in the lobby."));
            Ok.EmitPressed();
            Assert.That(desk.Searches, Is.EqualTo(1));
            Assert.That(desk.Last.Has("group"), Is.False);
            desk.Wait(2);
            online.Process(0.1);
            Assert.That(online.SearchKind(), Is.EqualTo("bay"), "his team does not stop it");
            cloud = Group(2, "b");
            online.Process(0.1);
            Assert.That((online.SearchKind(), desk.Leaves), Is.EqualTo(("", 1)), "a member of another's team now: its leader picks what they play");
        }

        [Test]
        public void TheLobbyGoneTheSearchStops()
        {
            Search();
            online.LobbyGone();
            Assert.That((online.SearchKind(), desk.Leaves), Is.EqualTo(("", 1)));
        }

        [Test]
        public void AFrameOfTheSearchAllocatesNothing()
        {
            Search(3);
            online.Process(0.01);
            QuietFrame.AllocatesNothing(() =>
            {
                online.Process(0.0001);
                online.SearchKind();
                online.SearchStatus();
                online.SearchPlayers(out int found, out int needed);
            }, "a frame of the search");
        }
    }
}
