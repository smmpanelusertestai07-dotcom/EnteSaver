// sp-rooms lane, tests only: Assets/WolfArena/Tests/UI/RoomsStartTests.cs (EditMode, WolfArena.UI.Tests).
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// A CUSTOM ROOM's START on the host's phone, from the room the Cloud opened to the match and back, over the ticket
    /// desk the search tests use (the local match stack's answers): THE ONE TICKET HOOK answers a real ticket, the room's
    /// RULES ride it (RoomRules.Text in "new"), its seat plays the online arena (TeamArenaNet) by the room's rules, the room
    /// is kept for after its match (lobby_friends.gd _on_net_session: room_keep, then close_room and leave_join) and the
    /// lobby opens it again with the same ID, password, rules and size (on_lobby_ready: room_resume); a START the match
    /// server turned down leaves the room as it was. Nothing here talks to a relay or a server.
    /// </summary>
    public sealed class RoomsStartTests
    {
        const string SERVER_CODE = "123456";    // the match server's room (not the custom room's ID)
        const string PIN = "2468";

        TicketDesk desk;
        FakeLobby lobby;
        GameState game;
        Cloud cloud;
        LobbyOnline online;
        readonly List<string> ended = new List<string>();

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            RoomsHooks.ResetForTests();
            Services.Register<IUiFonts>(new UiFonts());
            Services.Register<IAudio>(new FakeAudio());
            var clock = new FakeClock { Ms = 5000000 };
            Services.Register<IClock>(clock);
            game = SearchGame.Make();
            Services.Register(game);
            desk = new TicketDesk();
            lobby = new FakeLobby();
            cloud = new Cloud(null, clock, null, null, null, null) { MyId = "a", Status = "online" };
            online = new LobbyOnline(desk.NewSearch, () => cloud);
            RoomTickets.Online = online;               // (App/MatchmakeHooks.cs)
            RoomsHooks.TicketStart = online.TicketStart;
            online.Attach(lobby);                      // (the lobby served once it shows)
            ended.Clear();
            RoomTickets.Ended += (kind, why) => ended.Add(kind + " | " + why);
        }

        [TearDown]
        public void TearDown()
        {
            RoomsHooks.ResetForTests();
            RoomTickets.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
        }

        /// The rules the host set on the room's create page (not today's: they must reach the match as they are).
        static GDict Rules()
        {
            GDict r = RoomRules.Classic(2, "FRIDAY BRAWL");
            r["rounds"] = 7L;
            r["hp"] = 100L;
            r["speed"] = 125L;
            r["gun"] = "random";
            return r;
        }

        /// The host's DUO room, listed, with a password: the host on BLUE, two players on ORANGE. Its ID.
        string OpenRoom()
        {
            string id = cloud.ReserveRoomCode();
            cloud.OpenRoom(PIN, Rules(), id, 2, true);
            Assert.That(cloud.RoomCode, Is.EqualTo(id), "(the room is open)");
            Assert.That(cloud.InRoom(), Is.True, "(a room is its own group, this phone its host)");
            var members = (List<object>)cloud.Group["members"];
            members.Add(new GDict { ["id"] = "b", ["name"] = "PLAYER B", ["bundle"] = "default", ["team"] = 1L, ["slot"] = 2L });
            members.Add(new GDict { ["id"] = "c", ["name"] = "PLAYER C", ["bundle"] = "default", ["team"] = 1L, ["slot"] = 3L });
            return id;
        }

        /// The match server's wait answer for the room: {wait, retry_ms, code, owner, members: [{name, team, owner}]}.
        void RoomAnswer(params long[] teams)
        {
            var members = new List<object>();
            for (int i = 0; i < teams.Length; i++)
                members.Add(new GDict { ["name"] = "P" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), ["team"] = teams[i], ["owner"] = i == 0 });
            var d = new GDict { ["wait"] = true, ["retry_ms"] = 500L, ["code"] = SERVER_CODE, ["owner"] = true, ["members"] = members };
            desk.Answer(new ServerReply { Ok = true, Data = d });
        }

        bool StartAsked()
        {
            foreach (GDict a in desk.Asks)
                if (GV.Truthy(a.Get("start", false)))
                    return true;
            return false;
        }

        /// The room's START through the one ticket hook, its players in, the seat given.
        void StartAndSeat()
        {
            Assert.That(RoomsHooks.StartMatch(null, false), Is.EqualTo(""), "THE ONE TICKET HOOK: a real ticket, not NOT READY");
            RoomAnswer(0);
            online.Process(0.1);
            Assert.That(desk.Last["code"], Is.EqualTo(SERVER_CODE), "then the match server's room, with the host's team");
            Assert.That(desk.Last["team"], Is.EqualTo(0L));
            RoomAnswer(0, 1, 1);
            online.Process(0.1);
            Assert.That(StartAsked(), Is.True, "every player in, both sides: START");
            desk.Seat(2);
        }

        [Test]
        public void TheRoomsRulesRideItsTicketAndItsSeatPlaysTheOnlineArenaByThem()
        {
            OpenRoom();
            string rules = RoomRules.Text(cloud.RoomRules);
            Assert.That(rules, Is.EqualTo(RoomRules.Text(Rules())), "(the room's rules are the host's)");
            StartAndSeat();
            GDict first = desk.Asks[0];
            Assert.That(first["code"], Is.EqualTo("new"), "a new room on the match server");
            Assert.That(first["rules"], Is.EqualTo(rules), "the room's RULES ride the ticket (RoomRules.Text)");
            Assert.That(GStr.Length(rules), Is.LessThanOrEqualTo(400), "(wa-api's RULES_TEXT_MAX)");
            Assert.That(RoomRules.Parse(first["rules"])["hp"], Is.EqualTo(100L), "the host's rules, not today's");
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the online match loads over the lobby");
            Assert.That(GameScenes.ArenaScene(game.TeamMatch), Is.EqualTo(SceneNames.TeamArenaNet), "in the online arena");
            Assert.That(game.TeamMatch.Get("size"), Is.EqualTo(2L), "DUO");
            Assert.That(RoomRules.Text(game.RoomRules), Is.EqualTo(rules), "Game.room_rules: the room's, for the arena");
            Assert.That(Searches.TakeSeated(), Is.Not.Null, "the seat goes to the match scene");
            Assert.That(ended, Is.Empty);
        }

        [Test]
        public void TheRoomsMatchKeepsTheRoomAndTheLobbyOpensItAgainAfter()
        {
            string id = OpenRoom();
            StartAndSeat();
            Assert.That(cloud.RoomCode, Is.EqualTo(""), "close_room: the room closes for its match");
            Assert.That(cloud.InRoom(), Is.False, "(its group too: its players play the match)");
            Assert.That(cloud.AwayCode(), Is.EqualTo(id), "room_keep: kept, its host away still answers the room's asks");
            Assert.That(cloud.RoomAgain["code"], Is.EqualTo(id));
            Assert.That(cloud.RoomAgain["size"], Is.EqualTo(2L));
            // back in the lobby after the match (on_lobby_ready: room_resume, then the room's page: RoomsHost.LobbyReady)
            Assert.That(cloud.RoomResume(), Is.True, "the same room again");
            Assert.That(cloud.RoomCode, Is.EqualTo(id), "its ID");
            Assert.That(cloud.RoomPin, Is.EqualTo(PIN), "its password");
            Assert.That(cloud.RoomPublic, Is.True, "listed as before");
            Assert.That(RoomRules.Text(cloud.RoomRules), Is.EqualTo(RoomRules.Text(Rules())), "its rules");
            Assert.That(cloud.Group.Get("size"), Is.EqualTo(2L), "DUO");
            Assert.That(cloud.InRoom(), Is.True, "hosted again");
            Assert.That(cloud.AwayCode(), Is.EqualTo(""), "(no longer away)");
            Assert.That(cloud.RoomResume(), Is.False, "once");
        }

        [Test]
        public void AStartTheMatchServerTurnedDownLeavesTheRoomAsItWas()
        {
            string id = OpenRoom();
            Assert.That(RoomsHooks.StartMatch(null, false), Is.EqualTo(""));
            desk.Answer(new ServerReply { Ok = false, Err = "sides" });
            Assert.That(ended, Is.EqualTo(new[] { "room | " + RoomTickets.BOTH_TEAMS }), "the room screens hear it (RoomsHost: START back)");
            Assert.That(lobby.Loads, Is.Empty, "no match");
            Assert.That(cloud.RoomCode, Is.EqualTo(id), "the room stays open");
            Assert.That(cloud.InRoom(), Is.True);
            Assert.That(cloud.AwayCode(), Is.EqualTo(""), "nothing kept: no match");
            Assert.That(cloud.RoomAgain.IsEmpty(), Is.True);
            Assert.That(online.RoomBusy(), Is.False, "START can be tried again");
        }

        [Test]
        public void AMatchNoRoomStartedLeavesNoRoomToComeBackTo()
        {
            Assert.That(RoomTickets.Challenge("NIGHTFOX"), Is.EqualTo(""), "an accepted challenge: the challenger's room");
            Assert.That(desk.Asks[0].Has("rules"), Is.False, "a challenge has no room rules");
            var d = new GDict { ["wait"] = true, ["retry_ms"] = 500L, ["code"] = SERVER_CODE, ["owner"] = true, ["members"] = new List<object>() };
            desk.Answer(new ServerReply { Ok = true, Data = d });
            online.Process(0.1);
            desk.Seat(1);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), "the challenge's match loads");
            Assert.That(game.RoomRules.IsEmpty(), Is.True, "Game.room_rules: none");
            Assert.That(cloud.RoomAgain.IsEmpty(), Is.True, "room_keep keeps nothing: no room");
            Assert.That(cloud.RoomResume(), Is.False, "back in the lobby: no room page");
        }
    }
}
