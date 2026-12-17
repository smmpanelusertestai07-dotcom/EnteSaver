// unity/sp-start, tests only: Assets/WolfArena/Tests/UI/Search/LobbyStartOnlineTests.cs (EditMode, WolfArena.UI.Tests).
// The lobby's START on its online routes with the app's online lane: LobbyOnline as LobbyHooks.Online, the lobby as its
// ISearchLobby (LobbyOnline.Lobby.cs), on a fake ticket desk (TicketDesk: POST /v1/match/ticket answered by the test).
// LONE WOLF SOLO's QUICK MATCH searches with the search tab, no NOT AVAILABLE RIGHT NOW, and its seat loads the online
// match over the lobby as lobby_friends.gd _on_net_session does (every window closed, Game.online, START's LOADING, the
// match card, then the online match's scene); DUO the same with its search; a member's phone on the lobby served follows
// its leader's DUO search and plays the match it finds; the group's DUEL says OFFLINE under DUEL, online it starts the
// leader's room with MATCHING... in START's place; the paid invites stay hidden while the paid rooms are (W03). Nothing
// here talks to a network.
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

        [Test]
        public void ThePaidInvitesStayHiddenOverTheLobby()
        {
            var view = Make();
            var side = new SearchLobby(view);
            Assert.That(view.Bare(), Is.True, "nothing open over the lobby");
            Assert.That(side.Bare, Is.False, "never bare for a paid invite while the paid rooms are hidden (W03: no switch here)");
            CoinsPage.PaidCustomShown = () => true;  // [sp-coins] the paid rooms shown: the invites may show too
            Assert.That(side.Bare, Is.True, "the paid rooms show: bare for an invite");
            var joined = new List<GDict>();
            SearchLobby.JoinPaid = (l, card) => joined.Add(card);
            var invite = new GDict();
            side.JoinInvite(invite);
            Assert.That(joined, Is.EqualTo(new[] { invite }), "an invite's JOIN: join_invite (the PAID list, its ENTRY FEE asked)");
            Assert.That(side.Root, Is.SameAs(view));
            Assert.That(side.Dialogs, Is.SameAs(view.Dialogs));
            Assert.That(side.StartDisabled, Is.False);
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
