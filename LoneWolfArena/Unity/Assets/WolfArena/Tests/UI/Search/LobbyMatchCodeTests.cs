// unity/sp-start, tests only: Assets/WolfArena/Tests/UI/Search/LobbyMatchCodeTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/LobbyOnline.Codes.cs on a fake ticket desk (TicketDesk) and lobby (FakeLobby): the challenge this
// phone sent, accepted, starts the challenger's room on the match server (RoomTickets.Challenge: "new", the other
// player named for the notices), or is called off with DUEL CANCELLED when it cannot start here; a match's code heard
// asks for this phone's place once (a challenge's and a DUEL's other side on team 1, a group member on its own team)
// and its seat loads the online match; one that cannot be asked for is a notice; a code for another Cloud, kind or a
// phone with no lobby asks nothing. The player who accepted unable to take the code (ChallengeLeft): the challenge's
// room stops with arena.gd's OPPONENT LEFT notice. Only the lobby group's own seats (its DUO / SQUAD search, its DUEL,
// its own match) are the group's match (GroupSeat: PLAY AGAIN TOGETHER), never a grouped player's 1 vs 1 with someone
// else. The Cloud's side (the code on the wire, the challenge held, taken, refused) is Net.Protocol's
// CloudMatchCodeTests. Nothing here talks to a network.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyMatchCodeTests
    {
        TicketDesk desk;
        FakeLobby lobby;
        FakeAudio audio;
        GameState game;
        Cloud cloud;
        UiFonts fonts;
        LobbyOnline online;
        readonly List<string> codes = new List<string>();

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            audio = new FakeAudio();
            Services.Register<IAudio>(audio);
            game = SearchGame.Make();
            Services.Register(game);
            desk = new TicketDesk();
            lobby = new FakeLobby();
            cloud = new Cloud(null, null, null, null, null, null);
            cloud.MyId = "a";
            cloud.Status = "online";
            online = new LobbyOnline(desk.NewSearch, () => cloud);
            RoomTickets.Online = online;
            codes.Clear();
            RoomTickets.CodeReady += (kind, code) => codes.Add(kind + " " + code);
        }

        [TearDown]
        public void TearDown()
        {
            RoomTickets.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        /// This phone "a" in a group of `size` led by `leader`, a member on each of `teams`.
        static void Group(Cloud c, string leader, long size, params long[] teams)
        {
            var members = new List<object>();
            for (int i = 0; i < teams.Length; i++)
            {
                var m = new GDict();
                m["id"] = ((char)('a' + i)).ToString();
                m["name"] = "PLAYER " + ((char)('A' + i)).ToString();
                m["bundle"] = "default";
                m["team"] = teams[i];
                m["slot"] = (long)i;
                members.Add(m);
            }
            var g = new GDict();
            g["gid"] = "g1";
            g["leader"] = leader;
            g["size"] = size;
            g["members"] = members;
            c.Group = g;
        }

        /// The owner's room answer: {wait, retry_ms, code, owner, members} (the owner alone on team 0).
        void RoomAnswer(string code)
        {
            var me = new GDict();
            me["name"] = "P0";
            me["team"] = 0L;
            me["owner"] = true;
            var d = new GDict();
            d["wait"] = true;
            d["retry_ms"] = 500L;
            d["code"] = code;
            d["owner"] = true;
            d["members"] = new List<object> { me };
            desk.Answer(new ServerReply { Ok = true, Data = d });
        }

        string Notice() => lobby.Find("NoticeText")?.text;

        // ------------------------------------------------------------------------------------- an accepted challenge

        [Test]
        public void AnAcceptedChallengeStartsTheChallengersRoom()
        {
            online.Attach(lobby);
            Assert.That(online.ChallengeTaken(new Cloud(null, null, null, null, null, null), "b", "NIGHTFOX"), Is.EqualTo(""));
            Assert.That(desk.Asks, Is.Empty, "another Cloud's challenge is nothing of this lobby's");
            Assert.That(online.ChallengeTaken(cloud, "b", "NIGHTFOX"), Is.EqualTo(""));
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
            Assert.That(desk.Asks[0]["code"], Is.EqualTo("new"), "the challenger's room");
            Assert.That(online.Room.Kind, Is.EqualTo("challenge"));
            Assert.That(online.Room.Owner, Is.True);
            Assert.That(online.Room.Expected, Is.EqualTo(2));
            Assert.That(online.Room.Other, Is.EqualTo("NIGHTFOX"), "its notices name the other player");
            RoomAnswer("333333");
            online.Process(0.016);
            Assert.That(codes, Is.EqualTo(new[] { "challenge 333333" }), "the room's code, for the other phone");
            online.Process(1.5);                // (the code again, offline here: nothing breaks)
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no notice while it waits");
            Assert.That(online.ChallengeTaken(cloud, "c", "OTHER"), Is.EqualTo(TeamSearch.STARTING_TEXT), "one match at a time");
            Assert.That(Notice(), Is.EqualTo(TeamSearch.STARTING_TEXT));
            Assert.That(lobby.Texts(), Does.Contain(RoomTickets.DUEL_CANCELLED));
        }

        [Test]
        public void AChallengeTakenWithNoLobbyHereIsCalledOff()
        {
            Assert.That(online.ChallengeTaken(cloud, "b", "NIGHTFOX"), Is.EqualTo(RoomTickets.NOT_READY));
            Assert.That(desk.Asks, Is.Empty);
            Assert.That(cloud.WaitingForId(), Is.EqualTo(""), "nothing waits for it");
            online.Attach(lobby);
            lobby.StartDisabled = true;         // (a match loading here: _on_net_session took no 1 vs 1 then)
            Assert.That(online.ChallengeTaken(cloud, "b", "NIGHTFOX"), Is.EqualTo(RoomTickets.NOT_READY));
            Assert.That(desk.Asks, Is.Empty);
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no notice over a loading lobby");
            lobby.StartDisabled = false;
            Assert.That(online.ChallengeTaken(cloud, "b", ""), Is.EqualTo(""));
            Assert.That(online.Room.Other, Is.EqualTo(RoomTickets.OTHER_PLAYER), "a name not known: THE OTHER PLAYER");
        }

        [Test]
        public void TheOtherPhoneUnableToTakeTheCodeStopsTheChallengesRoomWithANotice()
        {
            online.Attach(lobby);
            Assert.That(online.ChallengeTaken(cloud, "b", "NIGHTFOX"), Is.EqualTo(""));
            RoomAnswer("333333");
            online.Process(0.016);
            Assert.That(online.RoomBusy(), Is.True, "the challenge's room waits for the other phone");
            string room = cloud.ChallengeRoomName();        // (the challenge's match room: none on a Cloud offline)
            Assert.That(online.ChallengeLeft(new Cloud(null, null, null, null, null, null), room, "NIGHTFOX"), Is.EqualTo(""),
                "another Cloud's is nothing of this lobby's");
            Assert.That(online.ChallengeLeft(cloud, room + "x", "NIGHTFOX"), Is.EqualTo(""), "another challenge's room");
            Assert.That(online.RoomBusy(), Is.True);
            Assert.That(desk.Leaves, Is.EqualTo(0));
            Assert.That(online.ChallengeLeft(cloud, room, "NIGHTFOX"), Is.EqualTo(LobbyOnline.LEFT_BEFORE));
            Assert.That(online.RoomBusy(), Is.False, "its room ticket stops");
            Assert.That(desk.Leaves, Is.EqualTo(1), "out of the match server's room ({leave: true})");
            Assert.That(lobby.Texts(), Does.Contain(OnlineEnd.OPPONENT_LEFT), "arena.gd's words for a 1 vs 1 that never began");
            Assert.That(Notice(), Is.EqualTo("The other player left before the match began. Nothing was counted."));
            online.Process(1.5);
            Assert.That(desk.Searches, Is.EqualTo(2), "nothing asked again (the room's \"new\" and one ask with its code)");
            Assert.That(lobby.Loads, Is.Empty);
        }

        // ------------------------------------------------------------------------------------- a code heard

        [Test]
        public void ACodeHeardAsksForTheOtherSideOnceAndItsSeatLoadsTheOnlineMatch()
        {
            online.Attach(lobby);
            Assert.That(online.CodeHeard(cloud, "challenge", "444444", "LEADA"), Is.EqualTo(""));
            Assert.That(desk.Searches, Is.EqualTo(1));
            Assert.That(desk.Last["code"], Is.EqualTo("444444"));
            Assert.That(desk.Last["team"], Is.EqualTo(1L), "the challenge's other side: team 1");
            Assert.That(online.Room.Kind, Is.EqualTo("challenge"));
            Assert.That(online.Room.Owner, Is.False);
            Assert.That(online.Room.Other, Is.EqualTo("LEADA"));
            Assert.That(online.CodeHeard(cloud, "challenge", "444444", "LEADA"), Is.EqualTo(""), "the same code again");
            Assert.That(desk.Searches, Is.EqualTo(1), "asked once");
            desk.Seat((int)MatchMode.Solo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the online match loads over the lobby");
            Assert.That(game.TeamMatch.Get("online"), Is.EqualTo(true));
            Assert.That(audio.Played, Does.Contain(("match_found", LobbyOnline.FOUND_DB)));
        }

        [Test]
        public void TheGroupsDuelIsTeamOneAndItsOwnMatchTheMembersTeam()
        {
            Group(cloud, "b", 1, 0, 1);
            online.Attach(lobby);
            Assert.That(online.CodeHeard(cloud, "duel", "555555", "PLAYER B"), Is.EqualTo(""));
            Assert.That(desk.Last["team"], Is.EqualTo(1L), "the DUEL's other side");
            Assert.That(online.Room.Kind, Is.EqualTo("duel"));

            Group(cloud, "b", 2, 1, 0, 0, 1);  // (this phone "a" on team 1 of a 2 VS 2 among the group)
            Assert.That(online.CodeHeard(cloud, "group", "666666", "PLAYER B"), Is.EqualTo(""));
            Assert.That(desk.Last["code"], Is.EqualTo("666666"));
            Assert.That(desk.Last["team"], Is.EqualTo(1L), "its own team in the group");
            Assert.That(online.Room.Kind, Is.EqualTo("group"));
            Assert.That(desk.Leaves, Is.EqualTo(1), "the DUEL's ticket gave way to the group's");
        }

        // ------------------------------------------------------------------------------------- the group's own match

        [Test]
        public void AGroupedPlayersChallengeIsNotTheGroupsMatch_ItsDuelOwnMatchAndSearchAre()
        {
            // This phone leads a lobby group of two and plays a DUEL 1 VS 1 challenge with a friend outside it.
            Group(cloud, "a", 2, 0, 0);
            online.Attach(lobby);
            Assert.That(online.ChallengeTaken(cloud, "f", "FRIEND"), Is.EqualTo(""));
            RoomAnswer("333333");
            online.Process(0.016);
            desk.Seat((int)MatchMode.Solo);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }));
            MatchSearch played = Searches.TakeSeated();
            Assert.That(played, Is.Not.Null, "the challenge's seat, handed to the match");
            Assert.That(online.GroupSeat, Is.Null, "a 1 vs 1 with someone else: PLAY AGAIN alone after it");

            // The group's DUEL (this phone the member): the group's.
            var next = new FakeLobby();
            online.Attach(next);
            Group(cloud, "b", 1, 0, 1);
            Assert.That(online.CodeHeard(cloud, "duel", "555555", "PLAYER B"), Is.EqualTo(""));
            desk.Seat((int)MatchMode.Solo);
            Assert.That(next.Loads, Is.EqualTo(new[] { true }));
            played = Searches.TakeSeated();
            Assert.That(played, Is.Not.Null);
            Assert.That(online.GroupSeat, Is.SameAs(played), "the group's DUEL: PLAY AGAIN TOGETHER after it");

            // The group's own match (2 VS 2 among the group): the group's.
            next = new FakeLobby();
            online.Attach(next);
            Group(cloud, "b", 2, 1, 0, 0, 1);
            Assert.That(online.CodeHeard(cloud, "group", "666666", "PLAYER B"), Is.EqualTo(""));
            desk.Seat((int)MatchMode.Duo);
            played = Searches.TakeSeated();
            Assert.That(played, Is.Not.Null);
            Assert.That(online.GroupSeat, Is.SameAs(played));

            // The leader's DUO search with the group's accounts: the group's.
            next = new FakeLobby();
            online.Attach(next);
            Group(cloud, "a", 2, 0, 0);
            Assert.That(online.Start(next, "team_search", 2), Is.EqualTo(""));
            Assert.That(desk.Last["group"], Is.Not.Null, "the search asks with the group's accounts");
            desk.Seat((int)MatchMode.Duo);
            played = Searches.TakeSeated();
            Assert.That(played, Is.Not.Null);
            Assert.That(online.GroupSeat, Is.SameAs(played));

            // A solo's DUO search: not a group's.
            next = new FakeLobby();
            online.Attach(next);
            cloud.Group = new GDict();
            Assert.That(online.Start(next, "team_search", 2), Is.EqualTo(""));
            desk.Seat((int)MatchMode.Duo);
            Assert.That(Searches.TakeSeated(), Is.Not.Null);
            Assert.That(online.GroupSeat, Is.Null, "no group: PLAY AGAIN alone");
        }

        [Test]
        public void ACodeThatCannotBeAskedForIsANotice()
        {
            online = new LobbyOnline(() => null, () => cloud);      // (the match server's client not there)
            online.Attach(lobby);
            Assert.That(online.CodeHeard(cloud, "challenge", "444444", "LEADA"), Is.EqualTo(ServerApi.CLOSED_TEXT));
            Assert.That(lobby.Texts(), Does.Contain(RoomTickets.DUEL_CANCELLED));
            Assert.That(Notice(), Is.EqualTo(ServerApi.CLOSED_TEXT));
            lobby.Dialogs.CloseModal();
            Assert.That(online.CodeHeard(cloud, "challenge", "444444", "LEADA"), Is.EqualTo(""), "the same code: once");
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no second notice for it");
        }

        [Test]
        public void NoLobbyAnotherCloudOrKindAsksNothing()
        {
            Assert.That(online.CodeHeard(cloud, "challenge", "444444", "LEADA"), Is.EqualTo(RoomTickets.NOT_READY));
            online.Attach(lobby);
            lobby.StartDisabled = true;
            Assert.That(online.CodeHeard(cloud, "challenge", "444444", "LEADA"), Is.EqualTo(RoomTickets.NOT_READY), "START greyed: no 1 vs 1");
            lobby.StartDisabled = false;
            Assert.That(online.CodeHeard(new Cloud(null, null, null, null, null, null), "challenge", "444444", "LEADA"), Is.EqualTo(""));
            Assert.That(online.CodeHeard(cloud, "room", "444444", "LEADA"), Is.EqualTo(""), "a custom room's is the rooms lane's");
            Assert.That(desk.Asks, Is.Empty);
            Assert.That(online.CodeHeard(cloud, "challenge", "444444", "LEADA"), Is.EqualTo(""), "the lobby here now: it asks");
            Assert.That(desk.Searches, Is.EqualTo(1));
        }
    }
}
