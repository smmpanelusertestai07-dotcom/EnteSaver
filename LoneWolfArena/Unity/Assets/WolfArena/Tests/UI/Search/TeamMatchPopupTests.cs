// matchmake lane, tests only: Assets/WolfArena/Tests/UI/Search/TeamMatchPopupTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/TeamMatchPopup.cs (scripts/net_team_match.gd's popup and bot fill) on a fake lobby and a fake
// ticket desk, LW_FILL_S=3 as tools/qa/run_checks.sh runs the Godot checks: the popup's nodes and texts (TeamStatus,
// TeamTimer, TeamFill BOTS IN 0:03, TeamNote, TeamCancel), nobody in time playing this player's team against bots on
// this phone (TeamArena.offline_match, the match loaded offline), CANCEL and another popup ending the search, DUEL
// CHALLENGES FROM NOBODY's NO MATCH, a seat in time loading the online match (LobbyOnline.OpenTeamMatch), the size of the
// last open (the group's search stopped by another size).
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class TeamMatchPopupTests
    {
        TicketDesk desk;
        FakeLobby lobby;
        GameState game;
        UiFonts fonts;
        FillSeconds fill;

        [SetUp]
        public void SetUp()
        {
            fill = new FillSeconds("3");
            Services.Reset();
            Searches.ResetForTests();
            BanNotice.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            game = SearchGame.Make();
            Services.Register(game);
            desk = new TicketDesk();
            lobby = new FakeLobby();
        }

        [TearDown]
        public void TearDown()
        {
            BanNotice.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
            fill.Dispose();
        }

        string Text(string name) => lobby.Find(name)?.text;

        static string Caption(UiButton b) => UiKit.Child(b, "Caption") is Label cap ? cap.text : b.text;

        UiButton CancelButton => lobby.Root.Q<UiButton>("TeamCancel");

        [Test]
        public void ThePopupSaysWhatTheSearchDoes()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            Assert.That(lobby.Dialogs.Modal, Is.SameAs(p.Modal));
            Assert.That(lobby.Texts(), Does.Contain("DUO MATCH"));
            Assert.That(Text("TeamStatus"), Is.EqualTo("SEARCHING..."));
            Assert.That(Text("TeamTimer"), Is.EqualTo("0:00"));
            Assert.That(Text("TeamFill"), Is.EqualTo("BOTS IN 0:03"));
            Assert.That(Text("TeamNote"), Is.EqualTo(
                "A random player who pressed START in LONE WOLF DUO too: each of you leads a bot. Nobody found in time: your team plays against bots."));
            Assert.That(Caption(CancelButton), Is.EqualTo("CANCEL"));
            Assert.That(p.Searching, Is.True);
            Assert.That(desk.Last.Get("mode"), Is.EqualTo((long)MatchMode.Duo));
            p.Process(0.1);
            Assert.That(Text("TeamStatus"), Is.EqualTo("CONNECTING..."), "the match server has not answered yet");
            desk.Wait(1, 10000);
            p.Process(1.0);
            Assert.That(Text("TeamStatus"), Is.EqualTo("SEARCHING..."));
            Assert.That(Text("TeamTimer"), Is.EqualTo("0:01"));
            Assert.That(Text("TeamFill"), Is.EqualTo("BOTS IN 0:02"));
            Assert.That(TeamMatchPopup.NoteText(4), Does.Contain("each of you leads 3 bots"));
        }

        [Test]
        public void NobodyInTimePlaysThisTeamAgainstBotsHere()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            desk.Wait(1, 10000);
            for (int i = 0; i < 5; i++)
                p.Process(0.5);
            Assert.That(lobby.Loads, Is.Empty, "2.5 s of 3");
            p.Process(0.5);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { false }), "the match on this phone");
            Assert.That(lobby.Dialogs.Modal, Is.Null, "the popup closed");
            Assert.That(p.Searching, Is.False);
            Assert.That(desk.Leaves, Is.EqualTo(1));
            GDict tm = game.TeamMatch;
            Assert.That(tm.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(tm.Get("online"), Is.EqualTo(false));
            Assert.That(((List<object>)tm.Get("roster")).Count, Is.EqualTo(4));
            Assert.That(((GDict)((List<object>)tm.Get("roster"))[0]).Get("name"), Is.EqualTo("TESTER"));
        }

        [Test]
        public void NoFillWhileAMatchLoads()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 4);
            desk.Wait(1, 10000);
            lobby.StartDisabled = true;
            p.Process(3.0);
            Assert.That(lobby.Loads, Is.Empty);
            Assert.That(game.TeamMatch.IsEmpty(), Is.True);
            Assert.That(p.Searching, Is.False);
        }

        [Test]
        public void CancelStopsTheSearchAndClosesThePopup()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            CancelButton.EmitPressed();
            Assert.That(p.Searching, Is.False);
            Assert.That(lobby.Dialogs.Modal, Is.Null);
            Assert.That(desk.Leaves, Is.EqualTo(1));
        }

        [Test]
        public void BackIsCancel()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            lobby.Dialogs.Back();
            Assert.That(p.Searching, Is.False);
            Assert.That(lobby.Dialogs.Modal, Is.Null);
        }

        [Test]
        public void AnotherPopupInItsPlaceEndsTheSearch()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            lobby.Dialogs.Notice("SOMETHING", "ELSE");
            Assert.That(p.Searching, Is.False);
            Assert.That(desk.Leaves, Is.EqualTo(1));
        }

        [Test]
        public void OpenAgainBringsBackTheSearchRunning()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            VisualElement first = p.Modal;
            p.Open(lobby, game, 2);
            Assert.That(p.Modal, Is.SameAs(first));
            Assert.That(desk.Searches, Is.EqualTo(1));
            p.Open(lobby, game, 4);
            Assert.That(desk.Leaves, Is.EqualTo(1), "another size: the search before stops");
            Assert.That(desk.Last.Get("mode"), Is.EqualTo((long)MatchMode.Squad));
        }

        [Test]
        public void TheSizeIsTheLastOpensAndAnotherSizeStopsTheGroupsSearchToo()
        {
            // (net_team_match.gd open: a search of another size stops first, then m.size = team_size)
            var p = new TeamMatchPopup(desk.NewSearch());
            Assert.That(p.Size, Is.EqualTo(0), "before any open");
            var cloud = new Cloud(null, null, null, null, null, null);
            var g = new GDict();
            g["gid"] = "g1";
            g["leader"] = "a";
            g["members"] = new List<object> { new GDict { { "id", "a" } }, new GDict { { "id", "b" } } };
            cloud.Group = g;
            cloud.MyId = "a";
            var starts = new List<int>();
            int stops = 0;
            p.UseGroup(() => cloud, size =>
            {
                starts.Add(size);
                cloud.SearchNeeded = 2 * size;
                return "";
            }, () =>
            {
                stops++;
                cloud.SearchNeeded = 0;
            }, () => false);
            p.Open(lobby, game, 2);
            Assert.That(p.GroupPath && p.Searching, Is.True);
            Assert.That(p.Size, Is.EqualTo(2));
            p.Open(lobby, game, 2);
            Assert.That(stops, Is.EqualTo(0), "the same size: the search goes on");
            p.Open(lobby, game, 4);
            Assert.That(stops, Is.EqualTo(1), "another size: the group's search stops first");
            Assert.That(starts, Is.EqualTo(new[] { 2, 4 }));
            Assert.That(p.Size, Is.EqualTo(4));
            Assert.That(desk.Asks, Is.Empty, "the group's search is its leader's START: no bot fill");
            game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            p.Open(lobby, game, 2);
            Assert.That(p.Size, Is.EqualTo(2), "NO MATCH: the DUO popup's");
            Assert.That(p.Searching, Is.False);
        }

        [Test]
        public void ChallengesFromNobodyEndsItAtOnce()
        {
            game.Settings["challenges_from"] = GameState.CHALLENGES_NOBODY;
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            Assert.That(Text("TeamStatus"), Is.EqualTo("NO MATCH"));
            Assert.That(Text("TeamFill"), Is.EqualTo(""));
            Assert.That(Text("TeamNote"), Is.EqualTo(BotFill.NobodyText(2)));
            Assert.That(Caption(CancelButton), Is.EqualTo("OK"));
            Assert.That(desk.Asks, Is.Empty);
            CancelButton.EmitPressed();
            Assert.That(lobby.Dialogs.Modal, Is.Null);
        }

        [Test]
        public void AnErrorEndsItWithWhy()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            desk.Fail("bad");
            Assert.That(Text("TeamStatus"), Is.EqualTo("NO MATCH"));
            Assert.That(Text("TeamNote"), Is.EqualTo(ServerApi.ErrText("bad")));
            Assert.That(Caption(CancelButton), Is.EqualTo("OK"));
            Assert.That(BanNotice.Current, Is.Null, "no ban notice for another error");
        }

        [Test]
        public void ABanEndsItAndTheBanNoticeSaysWhy()
        {
            var p = new TeamMatchPopup(desk.NewSearch());
            p.Open(lobby, game, 2);
            var d = new GDict();
            d["until"] = 1796000000L;
            d["level"] = 2L;
            d["reason"] = "leaving";
            desk.Fail("banned", d);
            Assert.That(Text("TeamStatus"), Is.EqualTo("NO MATCH"));
            Assert.That(Text("TeamNote"), Is.EqualTo(Searches.BannedText(1796000000L)), "the popup's short line");
            BanNotice n = BanNotice.Current;
            Assert.That(n, Is.Not.Null);
            Assert.That((n.UntilS, n.Level, n.Reason), Is.EqualTo((1796000000L, 2L, "leaving")));
            Assert.That(n.Why.text, Is.EqualTo(BanWords.Why("leaving")));
            Assert.That(lobby.Root[lobby.Root.childCount - 1], Is.SameAs(n), "over the popup");
        }

        [Test]
        public void ASeatInTimeLoadsTheOnlineMatch()
        {
            var online = new LobbyOnline(desk.NewSearch, () => null);
            TeamMatchPopup p = online.OpenTeamMatch(lobby, 2);
            Assert.That(p, Is.Not.Null);
            Assert.That(online.TeamMatch, Is.SameAs(p));
            desk.Seat((int)MatchMode.Duo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            Assert.That(game.TeamMatch.Get("online"), Is.EqualTo(true));
            Assert.That(lobby.Dialogs.Modal, Is.Null, "the windows closed for the match");
            Assert.That(desk.Leaves, Is.EqualTo(0));
            Assert.That(Searches.TakeSeated(), Is.SameAs(p.Bots.Search));
            Assert.That(online.TeamMatch, Is.Null, "the next one searches anew");
        }
    }
}
