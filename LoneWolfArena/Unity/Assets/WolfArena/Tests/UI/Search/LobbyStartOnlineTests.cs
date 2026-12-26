// unity/sp-start, tests only: Assets/WolfArena/Tests/UI/Search/LobbyStartOnlineTests.cs (EditMode, WolfArena.UI.Tests).
// The lobby's START on its online routes with the app's online lane: LobbyOnline as LobbyHooks.Online, the lobby as its
// ISearchLobby (LobbyOnline.Lobby.cs), on a fake ticket desk (TicketDesk: POST /v1/match/ticket answered by the test).
// LONE WOLF SOLO's QUICK MATCH searches with the search tab, no NOT AVAILABLE RIGHT NOW, and its seat loads the online
// match over the lobby as lobby_friends.gd _on_net_session does (every window closed, Game.online, START's LOADING, the
// match card, then the online match's scene); DUO the same with its search; a member's phone on the lobby served follows
// its leader's DUO search and plays the match it finds; the group's DUEL says OFFLINE under DUEL, online it starts the
// leader's room with MATCHING... in START's place; a paid invite shows over the bare lobby only while the paid rooms do
// (W03) and its JOIN is join_invite. Nothing here talks to a network.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyStartOnlineTests
    {
        static readonly Vector2 VIEW = new Vector2(1280f, 720f);

        UiFonts fonts;
        FakeAudio audio;
        FakeLog log;
        FakeClock clock;
        FakeSceneFlow flow;
        GameState game;
        TicketDesk desk;
        Cloud cloud;
        LobbyOnline online;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            CarryOver.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            log = new FakeLog();
            clock = new FakeClock { Ms = 1000 };
            flow = new FakeSceneFlow();
            // a new install's settings and a player who has a name (as LobbyTests')
            game = new GameState(new FakeFiles(), clock, new Guard("0123456789abcdef", "", new List<string>(), clock, log), log);
            game.AfterDeleteMyData();
            foreach (var pair in GameState.DEFAULT_SETTINGS) game.Settings[pair.Key] = pair.Value;
            foreach (var pair in GameState.FIXED_SETTINGS) game.Settings[pair.Key] = pair.Value;
            var profile = GameState.DefaultProfile();
            profile["name"] = "NEO WOLF 7";
            profile["name_set"] = true;
            game.Profile = profile;
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<GameState>(game);
            Services.Register<ISceneFlow>(flow);
            Services.Register<AutoGraphics>(new AutoGraphics(game, null, () => 1) { Autotest = "unit" });     // SETTINGS'
            GameMarks.ResetForTests();
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            Loading.TopicForTest = "rounds";
            desk = new TicketDesk();
            cloud = null;
            online = new LobbyOnline(desk.NewSearch, () => cloud);
            LobbyHooks.Online = online;             // (the app's: App/MatchmakeHooks.cs)
            CoinsPage.PaidCustomShown = null;       // [sp-coins] W03: the paid rooms (and their invites) hidden
            CoinsPopups.ForgetPaidSwitch();
            SearchLobby.JoinPaid = null;
        }

        [TearDown]
        public void DropTheServices()
        {
            CoinsPage.PaidCustomShown = null;       // [sp-coins] W03: the paid rooms (and their invites) hidden
            CoinsPopups.ForgetPaidSwitch();
            SearchLobby.JoinPaid = null;
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            Loading.TopicForTest = "";
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            GameMarks.ResetForTests();
            CarryOver.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Lobby Make()
        {
            var view = new Lobby();
            view.Ready(VIEW);
            return view;
        }

        static string Caption(UiButton b) => ((Label)UiKit.Child(b, "Caption")).text;

        static string NoticeText(Lobby view) => view.Dialogs.Modal?.Q<Label>("NoticeText")?.text;

        static string OpenTitle(Lobby view)
        {
            var m = view.Dialogs.Modal;
            Assert.That(m, Is.Not.Null, "something is open over the lobby");
            var t = m.Q<Label>("PageTitle") ?? m.Q<Label>("Title");
            return t?.text;
        }

        /// A Cloud with nothing online, this phone "a" in a group of `n` (a, b, ...) led by `leader`.
        static Cloud GroupCloud(int n, string leader)
        {
            var c = new Cloud(null, null, null, null, null, null);
            var members = new List<object>();
            for (int i = 0; i < n; i++)
            {
                var m = new GDict();
                m["id"] = ((char)('a' + i)).ToString();
                m["name"] = "PLAYER " + ((char)('A' + i)).ToString();
                members.Add(m);
            }
            var g = new GDict();
            g["gid"] = "g1";
            g["leader"] = leader;
            g["members"] = members;
            c.Group = g;
            c.MyId = "a";
            return c;
        }

        /// The match card's MATCH_MIN_S, then game.gd goto_arena.
        void PlayTheCard(Lobby view)
        {
            for (int f = 0; f < 80 && flow.Calls.Count == 0; f++)
                view.Process(1.0 / 60.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }), "the match card goes on to the match");
        }

        /// <summary>SETTINGS > SENSITIVITY > TRAINING: the Training Ground starts at once, whatever the mode card shows; while this phone
        /// searches for a match it is not offered.</summary>
        [Test]
        public void TheSettingsTrainingButtonStartsTheTrainingGround()
        {
            game.Mode = "lonewolf";
            game.TeamSize = 2;
            var view = Make();
            view.OpenSettings();
            view.FindSettings().ShowTab(1);
            view.FindSettings().Q<UiButton>("TryTraining").EmitPressed();
            Assert.That(view.Match, Is.Not.Null, "the match card over the lobby");
            Assert.That(game.Mode, Is.EqualTo("training"));
            Assert.That(game.Online, Is.False);
            Assert.That(game.TeamMatch.Count, Is.EqualTo(0), "the 1 vs 1 against the bot");
            PlayTheCard(view);

            game.Mode = "lonewolf";
            game.TeamSize = 1;
            view = Make();
            view.StartButton.EmitPressed();
            Assert.That(online.SearchKind(), Is.EqualTo("quick"));
            view.OpenSettings();
            view.FindSettings().ShowTab(1);
            Assert.That(view.FindSettings().Q<UiButton>("TryTraining"), Is.Null, "not while a search runs");
        }

        [Test]
        public void LoneWolfSoloSearchesTheMatchServerAndItsSeatLoadsTheOnlineMatch()
        {
            game.Mode = "lonewolf";
            var view = Make();
            view.StartButton.EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "no NOT AVAILABLE RIGHT NOW: the QUICK MATCH searches");
            Assert.That(online.SearchKind(), Is.EqualTo("quick"));
            Assert.That(desk.Searches, Is.EqualTo(1), "POST /v1/match/ticket");
            Assert.That(online.ServedLobby, Is.SameAs(view), "the lobby START came from is the one served");
            view.Process(0.016);
            view.UpdateStartGate();
            Assert.That(view.Search, Is.Not.Null, "the search tab");
            Assert.That(UiLayout.IsVisible(view.MatchingPlate), Is.True, "MATCHING... in START's place");
            Assert.That(UiLayout.IsVisible(view.StartButton), Is.False);
            // SETTINGS opened while it searches: the seat closes it (close_layers), the match loads in its place
            view.OpenSettings();
            Assert.That(view.FindSettings(), Is.Not.Null);
            MatchSearch searched = online.Quick.Search;
            desk.Seat((int)MatchMode.Solo);
            Assert.That(view.FindSettings(), Is.Null, "every window on the lobby closed");
            Assert.That(game.Online, Is.True, "Game.online");
            Assert.That(game.TeamMatch.Get("online"), Is.EqualTo(true));
            Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(1L), "the 1 vs 1");
            Assert.That(GameScenes.ArenaScene(game.TeamMatch), Is.EqualTo(SceneNames.TeamArenaNet), "the online match's scene");
            Assert.That(view.StartButton.Disabled, Is.True);
            Assert.That(Caption(view.StartButton), Is.EqualTo("LOADING"));
            Assert.That(view.Match, Is.Not.Null, "the match card over the lobby");
            Assert.That(audio.Played, Does.Contain(("match_found", LobbyOnline.FOUND_DB)));
            Assert.That(Searches.TakeSeated(), Is.SameAs(searched), "the TeamArenaNet scene plays this seat");
            PlayTheCard(view);
            Assert.That(desk.Leaves, Is.EqualTo(0), "the seat is kept");
        }

        /// <summary>OPPONENT FOUND: the seat is taken in that frame, once, whatever is tapped while the lobby is still in sight.</summary>
        [Test]
        public void TheSeatIsTakenAtOnceAndOnceWhileTheTabSaysOpponentFound()
        {
            game.Mode = "lonewolf";
            var view = Make();
            view.StartButton.EmitPressed();
            view.Process(0.3);
            MatchSearch searched = online.Quick.Search;
            desk.Seat((int)MatchMode.Solo);
            Assert.That((view.Search.IsFound, view.Search.Line.text, view.Match.Held), Is.EqualTo((true, "OPPONENT FOUND", true)));
            view.Search.Cancel.EmitPressed();
            view.CancelSearch();
            view.GoBack();
            view.StartButton.EmitPressed();
            for (int f = 0; f < 6; f++)
            {
                online.Process(0.05);
                view.Process(0.05);
            }
            Assert.That((desk.Leaves, desk.Searches, desk.Open), Is.EqualTo((0, 1, 0)), "the seat is kept, and nothing searches again");
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(Searches.TakeSeated(), Is.SameAs(searched));
            Assert.That(Searches.TakeSeated(), Is.Null, "one seat");
            PlayTheCard(view);
        }

        [Test]
        public void LoneWolfDuoSearchesWithTheTabAndItsSeatLoadsTheDuoMatch()
        {
            game.Mode = "lonewolf";
            game.SetTeamType("duo");
            var view = Make();
            view.StartButton.EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "no NOT AVAILABLE RIGHT NOW: the DUO search runs");
            Assert.That(online.SearchKind(), Is.EqualTo("group"));
            Assert.That(desk.Searches, Is.EqualTo(1));
            desk.Seat((int)MatchMode.Duo);
            Assert.That(game.Online, Is.True);
            Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(2L));
            Assert.That(game.TeamMatch.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(view.Match, Is.Not.Null);
            Assert.That(online.SearchKind(), Is.EqualTo(""), "the search is over");
            PlayTheCard(view);
        }

        [Test]
        public void TheTrainingGroundStillLoadsOnThisPhone()
        {
            var view = Make();
            game.Online = true;                 // (left over from an online match: load_match sets it again)
            view.StartButton.EmitPressed();
            Assert.That(game.Online, Is.False, "load_match: the match on this phone");
            Assert.That(view.Match, Is.Not.Null);
            Assert.That(desk.Asks, Is.Empty, "nothing asked of the match server");
        }

        [Test]
        public void AMembersPhoneFollowsItsLeadersSearchOnTheLobbyServedAndPlaysItsMatch()
        {
            cloud = GroupCloud(2, "b");
            cloud.SearchNeeded = 4;             // (the leader's roster: its DUO search, 4 players)
            game.Mode = "lonewolf";
            var view = Make();
            online.Process(0.1);
            Assert.That(desk.Asks, Is.Empty, "no lobby served yet: nothing to load a match on");
            online.Serve(view);
            Assert.That(online.ServedLobby, Is.SameAs(view));
            online.Process(0.1);
            Assert.That(desk.Searches, Is.EqualTo(1), "the member's phone asks with the group's accounts too");
            Assert.That(online.SearchKind(), Is.EqualTo("group"));
            online.Serve(view);                 // (the same lobby again: its search goes on)
            Assert.That(online.SearchKind(), Is.EqualTo("group"));
            desk.Seat((int)MatchMode.Duo);
            Assert.That(game.Online, Is.True, "the group's match loads on the member's lobby");
            Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(2L));
            Assert.That(view.Match, Is.Not.Null);
        }

        [Test]
        public void TheGroupsDuelSaysOfflineUnderDuelAndOnlineStartsTheLeadersRoom()
        {
            cloud = GroupCloud(2, "a");
            game.Mode = "lonewolf";
            game.Duel = true;
            var view = Make();
            view.StartButton.EmitPressed();
            Assert.That(OpenTitle(view), Is.EqualTo("DUEL"));
            Assert.That(NoticeText(view), Is.EqualTo(LobbyOnline.OFFLINE));
            view.Dialogs.CloseModal();
            cloud.Status = "online";
            view.StartButton.EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "the duel goes");
            Assert.That(desk.Searches, Is.EqualTo(1), "the leader's room on the match server");
            Assert.That(online.DuelWaiting(), Is.True, "MATCHING... while the other member's phone comes");
            view.UpdateStartGate();
            Assert.That(UiLayout.IsVisible(view.MatchingPlate), Is.True);
        }

        /// <summary>[sp-coins] F12 over the real lobby (lobby_coins.gd process's invites and show_invite, lobby_friends.gd
        /// join_invite). Not as Godot (W03: a money part switched off is hidden, not greyed): an invite shows over a bare lobby
        /// only while the paid rooms do (CoinsPage.PaidCustomShown, which the lobby's every-frame check asks again at most every
        /// CoinsPopups.PAID_RECHECK_MS, at once for another switch) and waits in the list meanwhile; its JOIN closes it and is
        /// join_invite (SearchLobby.JoinPaid: the PAID list, its ENTRY FEE asked first).</summary>
        [Test]
        public void ThePaidInvitesShowOverTheLobbyOnlyWhileThePaidRoomsDo()
        {
            var view = Make();
            var side = new SearchLobby(view);
            Assert.That(side.Root, Is.SameAs(view));
            Assert.That(side.Dialogs, Is.SameAs(view.Dialogs));
            Assert.That(side.StartDisabled, Is.False);
            var api = new ServerApi(null, clock, new FakeFiles(), game, log);
            api.TakeInvites(new List<object> { PaidInvite() });
            Assert.That(view.Bare(), Is.True, "nothing open over the lobby");
            Assert.That(side.Bare, Is.False, "no switch (W03): never bare for a paid invite");
            Assert.That(PaidInvitePopup.Process(side, api, false), Is.False);
            Assert.That(view.Dialogs.Modal, Is.Null, "no PAID CHALLENGE INVITE while the paid rooms are hidden");
            Assert.That(api.Invites.Count, Is.EqualTo(1), "kept for when they show");
            bool shown = true;
            CoinsPage.PaidCustomShown = () => shown;            // another switch: asked at once
            Assert.That(side.Bare, Is.True, "the paid rooms show: bare for an invite");
            shown = false;
            Assert.That(side.Bare, Is.True, "one answer kept for PAID_RECHECK_MS (the check runs every frame)");
            clock.Ms += CoinsPopups.PAID_RECHECK_MS;
            Assert.That(side.Bare, Is.False, "asked again after PAID_RECHECK_MS: hidden again");
            Assert.That(PaidInvitePopup.Process(side, api, false), Is.False, "hidden: no invite");
            shown = true;
            clock.Ms += CoinsPopups.PAID_RECHECK_MS;
            var joined = new List<GDict>();
            SearchLobby.JoinPaid = (l, card) =>
            {
                Assert.That(l, Is.SameAs(view), "the lobby the invite showed over");
                joined.Add(card);
            };
            Assert.That(PaidInvitePopup.Process(side, api, false), Is.True, "the paid rooms show: the invite over the bare lobby");
            VisualElement popup = view.Dialogs.Modal?.Q("PaidInvite");
            Assert.That(popup, Is.Not.Null, "PAID CHALLENGE INVITE");
            Assert.That(popup.Q<Label>("InviteHost").text, Is.EqualTo("NIGHTFOX invites every player online to a paid custom room"));
            Assert.That(side.Bare, Is.False, "its popup is the open one meanwhile");
            Assert.That(api.Invites.Count, Is.EqualTo(0), "one at a time: taken off the list");
            popup.Q<UiButton>("InviteJoin").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null, "closed first");
            Assert.That(joined.Count, Is.EqualTo(1), "JOIN: join_invite with the card");
            Assert.That(joined[0].Get("tid"), Is.EqualTo("t2"));
        }

        /// tests/shots_server.gd's paid invite (PaidInvitePopupTests.Card): NIGHTFOX's FRIDAY BRAWL, DUO, an entry of 20.
        static GDict PaidInvite()
        {
            var c = new GDict();
            c["tid"] = "t2";
            c["host"] = new string('c', 32);
            c["host_name"] = "nightfox";
            c["name"] = "Friday Brawl";
            c["code"] = "424242";
            c["fee"] = 20L;
            c["size"] = 2L;
            c["paid"] = 2L;
            c["total"] = 4L;
            c["pw"] = false;
            c["invited"] = 0L;
            return c;
        }

        [Test]
        public void AnOnlineLoadClosesTheWindowsAndAnOfflineOneDoesNot()
        {
            var view = Make();
            view.OpenSettings();
            view.LoadMatch(true);
            Assert.That(view.FindSettings(), Is.Null, "close_layers");
            Assert.That(game.Online, Is.True);
            Assert.That(Caption(view.StartButton), Is.EqualTo("LOADING"));
            var other = Make();
            other.OpenSettings();
            other.LoadMatch();
            Assert.That(other.FindSettings(), Is.Not.Null, "load_match leaves the windows (START is the lobby's own)");
            Assert.That(game.Online, Is.False);
        }
    }
}
