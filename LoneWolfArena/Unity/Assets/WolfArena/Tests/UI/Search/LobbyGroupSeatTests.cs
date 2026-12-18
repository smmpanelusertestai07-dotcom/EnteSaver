// sp-e2e lane, tests only: Assets/WolfArena/Tests/UI/Search/LobbyGroupSeatTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/LobbyOnline.cs's group seat (found by LobbyTwoPhonesStackTests on the local match stack: the leader's
// seat came first, its roster said the search was over and the member's phone gave its own seat up, so the group's DUO
// played without it), on RoomTicketsTests' fake ticket desk and lobby: the leader's seat in the group's match makes the
// group "in_match" (cloud.gd _group_launch_with), not "idle", and the next lobby served makes it "idle" again; a seat given
// back leaves it "idle"; a member's search still running when its leader's roster says "in_match" goes on asking until
// its own seat (and loads that match), for LobbyOnline.SEAT_GRACE_S at most; a leader's CANCEL still stops it at once.
// Nothing here talks to a network.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class LobbyGroupSeatTests
    {
        TicketDesk desk;
        FakeLobby lobby;
        GameState game;
        Cloud cloud;
        UiFonts fonts;
        LobbyOnline online;

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            game = SearchGame.Make();
            Services.Register(game);
            desk = new TicketDesk();
            lobby = new FakeLobby();
            cloud = null;
            online = new LobbyOnline(desk.NewSearch, () => cloud);
            RoomTickets.Online = online;
        }

        [TearDown]
        public void TearDown()
        {
            RoomTickets.ResetForTests();
            RoomsHooks.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        /// A DUO group of two, a and b, led by `leader`, this phone "a", online (RoomTicketsTests.Group's).
        static Cloud DuoOfTwo(string leader)
        {
            var c = new Cloud(null, null, null, null, null, null);
            var members = new List<object>
            {
                new GDict { { "id", "a" }, { "name", "PLAYER A" }, { "bundle", "default" }, { "team", 0L }, { "slot", 0L } },
                new GDict { { "id", "b" }, { "name", "PLAYER B" }, { "bundle", "default" }, { "team", 0L }, { "slot", 1L } },
            };
            c.Group = new GDict { { "gid", "g1" }, { "leader", leader }, { "size", 2L }, { "members", members } };
            c.MyId = "a";
            c.Status = "online";
            return c;
        }

        string Status() => GV.Str(cloud.Group.Get("status", ""));

        // a member's phone following its leader's DUO search (the roster: "searching", PLAYERS n/4)
        void Following()
        {
            cloud = DuoOfTwo("b");
            cloud.Group["status"] = "searching";
            cloud.SearchNeeded = 4;
            online.Attach(lobby);
            online.Process(0.1);
            Assert.That(desk.Searches, Is.EqualTo(1), "the member's phone asks with the group's accounts");
            Assert.That(desk.Last["group"], Is.EqualTo(new List<object> { "a", "b" }));
            desk.Wait(3);
        }

        // frames until this phone's next ask is out (wa-api's retry_ms after a wait)
        void UntilAsked()
        {
            for (int i = 0; i < 40 && desk.Open == 0; i++)
                online.Process(0.25);
            Assert.That(desk.Open, Is.GreaterThan(0), "the search asks again");
        }

        // the leader's next roster
        void Roster(string status)
        {
            cloud.Group["status"] = status;
            cloud.SearchNeeded = status == "searching" ? 4 : 0;
        }

        [Test]
        public void TheLeadersSeatInTheGroupsMatch_SaysInMatch_AndTheNextLobbyMakesItIdle()
        {
            cloud = DuoOfTwo("a");
            online.Attach(lobby);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""));
            Assert.That(Status(), Is.EqualTo("searching"));
            desk.Seat((int)MatchMode.Duo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the group's match loads");
            Assert.That(Status(), Is.EqualTo("in_match"), "the roster says the group went into its match (_group_launch_with), "
                + "not that its search stopped: the members' phones go on asking for their seats");
            Assert.That(cloud.SearchNeeded, Is.EqualTo(0), "PLAYERS n/N gone");
            Assert.That(online.GroupSeat, Is.Not.Null, "the group's own seat");
            Assert.That(desk.Leaves, Is.EqualTo(0));

            online.Attach(new FakeLobby());             // (back in a lobby after the match: _multi_reset)
            Assert.That(Status(), Is.EqualTo("idle"));
        }

        [Test]
        public void TheLeadersSeatGivenBackWhileAMatchLoads_LeavesTheGroupIdle()
        {
            cloud = DuoOfTwo("a");
            online.Attach(lobby);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""));
            lobby.StartDisabled = true;                 // (a match loading already: LobbyFriends' _match_loading)
            desk.Seat((int)MatchMode.Duo);
            Assert.That(desk.Leaves, Is.EqualTo(1), "the seat given back");
            Assert.That(lobby.Loads, Is.Empty);
            Assert.That(Status(), Is.EqualTo("idle"), "no match of the group's: its search is just over");
        }

        [Test]
        public void ASoloDuoSeatChangesNoGroup()
        {
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""));
            desk.Seat((int)MatchMode.Duo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            Assert.That(online.GroupSeat, Is.Null, "a solo's search is not a group's");
        }

        [Test]
        public void AMembersSearch_GoesOnWhenItsLeaderTookTheGroupsSeat_AndLoadsItsOwn()
        {
            Following();
            Roster("in_match");
            for (int i = 0; i < 20; i++)
                online.Process(0.25);                   // (5 s: its next asks)
            Assert.That(desk.Leaves, Is.EqualTo(0), "this phone's seat is not given up: the matchmaker seats a group whole");
            Assert.That(desk.Searches, Is.GreaterThan(1), "it asks again");
            UntilAsked();
            desk.Seat((int)MatchMode.Duo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the member's lobby loads the group's match");
            Assert.That(online.GroupSeat, Is.Not.Null, "the group's own seat (PLAY AGAIN TOGETHER's)");
            Assert.That(desk.Leaves, Is.EqualTo(0));
            Assert.That(Status(), Is.EqualTo("in_match"), "a member changes nothing of the group");
        }

        [Test]
        public void AMembersSearch_WithNoSeatAfterTheGrace_StopsAsBefore()
        {
            Following();
            Roster("in_match");
            double s = 0;
            while (s < LobbyOnline.SEAT_GRACE_S - 1.0)
            {
                online.Process(0.5);
                s += 0.5;
                while (desk.Open > 0)
                    desk.Wait(3);
            }
            Assert.That(desk.Leaves, Is.EqualTo(0), "still asking within the grace");
            for (int i = 0; i < 4; i++)
                online.Process(0.5);
            Assert.That(desk.Leaves, Is.EqualTo(1), "no seat came: the search is given up");
            Assert.That(online.SearchKind(), Is.EqualTo(""));
            Assert.That(lobby.Loads, Is.Empty);
        }

        [Test]
        public void AMembersSearch_StopsAtOnceWhenItsLeaderCancels()
        {
            Following();
            Roster("idle");
            online.Process(0.1);
            Assert.That(desk.Leaves, Is.EqualTo(1), "the leader's CANCEL (group_search_stop): this phone stops too");
            Assert.That(online.SearchKind(), Is.EqualTo(""));
        }

        [Test]
        public void AMembersSearch_FollowsItsLeadersNextSearchAfterTheGroupsMatch()
        {
            Following();
            Roster("in_match");
            UntilAsked();
            desk.Seat((int)MatchMode.Duo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            int asked = desk.Searches;
            var next = new FakeLobby();
            online.Attach(next);                        // (back in a lobby after the match)
            Roster("idle");
            online.Process(0.1);
            Roster("searching");                        // (PLAY AGAIN TOGETHER: the leader's START again)
            online.Process(0.1);
            Assert.That(desk.Searches, Is.EqualTo(asked + 1), "this phone follows the next search");
            Assert.That(desk.Leaves, Is.EqualTo(0));
        }
    }
}
