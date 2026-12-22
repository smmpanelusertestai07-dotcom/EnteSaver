// sp-e2e lane, tests only: Assets/WolfArena/Tests/UI/Search/LobbyOnlineAppsTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/LobbyOnline.Apps.cs, the lobby's half of MIXED APPS IN ONE GROUP (Net.Protocol/Cloud/Cloud.Apps.cs),
// on RoomTicketsTests' fake ticket desk and lobby: a leader's START while a member was heard without the "app" marker (a
// phone of the Godot game) is refused with a line that names that member, and nothing is asked of the match server (the
// group's DUO / SQUAD search, its own match, its DUEL, a custom room's START); once that member is heard as this port's
// the START goes on as ever; a member that left a leader of the Godot game hears why once, in the lobby, under ANOTHER
// VERSION, never over another popup or a loading match. Nothing here talks to a network.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public class LobbyOnlineAppsTests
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

        /// A group (or room) of team size `size` led by "a" (this phone), the members a, b, c ... one for each of `teams`
        /// (RoomTicketsTests.Group's), online.
        static Cloud GroupCloud(long size, params long[] teams)
        {
            var c = new Cloud(null, null, null, null, null, null);
            var members = new List<object>();
            for (int i = 0; i < teams.Length; i++)
            {
                members.Add(new GDict
                {
                    { "id", ((char)('a' + i)).ToString() }, { "name", "PLAYER " + ((char)('A' + i)).ToString() }, { "bundle", "default" },
                    { "team", teams[i] }, { "slot", (long)i },
                });
            }
            c.Group = new GDict { { "gid", "g1" }, { "leader", "a" }, { "size", size }, { "members", members } };
            c.MyId = "a";
            c.Status = "online";
            return c;
        }

        static string Refusal(string name) => GStr.Format(GroupApps.OTHER_APP_MEMBER, name);

        string Notice() => lobby.Find("NoticeText")?.text;

        [Test]
        public void ADuoGroupWithAMemberOfTheGodotGame_StartNamesItAndAsksNothing_ThenGoesOnOnceItIsThisPorts()
        {
            cloud = GroupCloud(2, 0, 0, 0);
            cloud.HeardApp("b", true);
            cloud.HeardApp("c", false);                     // (C's messages came without the marker: the Godot game)
            string why = online.Start(lobby, "team_search", 4);
            Assert.That(why, Is.EqualTo(Refusal("PLAYER C")), "START names the member of the other app");
            Assert.That(why, Does.Contain("install the latest update"), "and asks for the update");
            Assert.That(desk.Asks, Is.Empty, "nothing asked of the match server: its phone would never ask");
            Assert.That(cloud.Group.Get("status", "idle"), Is.Not.EqualTo("searching"), "the group does not search");
            Assert.That(cloud.SearchNeeded, Is.EqualTo(0));
            Assert.That(online.SearchKind(), Is.EqualTo(""));

            cloud.HeardApp("c", true);                      // (C updated and joined again: this port's)
            Assert.That(online.Start(lobby, "team_search", 4), Is.EqualTo(""), "every member this port's: the search goes");
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
            Assert.That(desk.Asks[0]["group"], Is.EqualTo(new List<object> { "a", "b", "c" }), "the group's accounts");
            online.CancelSearch();
        }

        [Test]
        public void AMemberNeverHeard_IsNotRefused()
        {
            cloud = GroupCloud(2, 0, 0);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(""), "(the leader lets a member in on its gjoin: heard)");
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
            online.CancelSearch();
        }

        [Test]
        public void AGroupOfFourPlayingItsOwnMatch_StartNamesTheMemberOfTheGodotGame()
        {
            cloud = GroupCloud(2, 0, 0, 1, 1);             // (a DUO group of four: its own 2 VS 2)
            cloud.HeardApp("b", true);
            cloud.HeardApp("c", true);
            cloud.HeardApp("d", false);
            Assert.That(online.Start(lobby, "team_search", 2), Is.EqualTo(Refusal("PLAYER D")));
            Assert.That(desk.Asks, Is.Empty, "no room made for the group's own match");
            Assert.That(online.RoomBusy(), Is.False);
        }

        [Test]
        public void TheGroupsDuelWithAMemberOfTheGodotGame_IsRefusedNamingIt()
        {
            cloud = GroupCloud(1, 0, 0);
            cloud.HeardApp("b", false);
            Assert.That(online.Start(lobby, "duel", 1), Is.EqualTo(Refusal("PLAYER B")));
            Assert.That(desk.Asks, Is.Empty, "no duel room");
            Assert.That(online.DuelWaiting(), Is.False, "no MATCHING... for a duel that never went");
        }

        [Test]
        public void ARoomsStartWithAPlayerOfTheGodotGame_IsRefusedNamingIt()
        {
            cloud = GroupCloud(2, 1, 0, 0);
            cloud.RoomCode = "777777";
            online.Attach(lobby);
            cloud.HeardApp("b", true);
            cloud.HeardApp("c", false);
            RoomsHooks.TicketStart = online.TicketStart;
            Assert.That(RoomsHooks.StartMatch(null, false), Is.EqualTo(Refusal("PLAYER C")), "THE ONE TICKET HOOK says it");
            Assert.That(desk.Asks, Is.Empty, "no room on the match server");
            cloud.HeardApp("c", true);
            Assert.That(online.TicketStart(), Is.EqualTo(""), "every player this port's: the room's START goes");
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
        }

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(false, true)]
        public void ASoloRoomsPlayerNotInItYet_StartWaitsForItsFirstWordInTheRoom(bool unity, bool wasInIt)
        {
            // The host's YES lets a SOLO room's player in (Cloud.RoomGuest); which game it plays comes with its first word in the
            // room, a moment later. A START in that moment went for a player of the Godot game too, who never asks for its place.
            cloud = GroupCloud(1, 0);
            cloud.RoomCode = "777777";
            cloud.RoomGuest = new GDict { { "id", "b" }, { "name", "PLAYER B" } };
            if (wasInIt)
                cloud.HeardApp("b", unity);                 // (it left the room and comes back)
            online.Attach(lobby);
            Assert.That(online.TicketStart(), Is.EqualTo("WAITING FOR A PLAYER"), "room_start's words for a room without its player");
            Assert.That(desk.Asks, Is.Empty, "nothing asked of the match server");
            ((List<object>)cloud.Group["members"]).Add(new GDict
            {
                { "id", "b" }, { "name", "PLAYER B" }, { "bundle", "default" }, { "team", 1L }, { "slot", 2L },
            });
            cloud.HeardApp("b", unity);
            Assert.That(online.TicketStart(), Is.EqualTo(unity ? "" : Refusal("PLAYER B")));
            Assert.That(desk.Asks.Count, Is.EqualTo(unity ? 1 : 0));
        }

        [Test]
        public void ASoloRoomWhoseFirstPlayerNeverCame_StartsForTheOneWhoDid()
        {
            // (the place kept for the first goes to the next one after INVITE_TIMEOUT_MS; Cloud.RoomGuest is the first one still)
            cloud = GroupCloud(1, 0, 1);
            cloud.RoomCode = "777777";
            cloud.RoomGuest = new GDict { { "id", "x" }, { "name", "PLAYER X" } };
            cloud.HeardApp("b", true);
            online.Attach(lobby);
            Assert.That(online.TicketStart(), Is.EqualTo(""));
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
        }

        [Test]
        public void AMemberThatLeftAGodotLeader_HearsWhyOnceInTheLobby()
        {
            cloud = new Cloud(null, null, null, null, null, null) { MyId = "a", Status = "online" };
            online.Attach(lobby);
            string why = GStr.Format(GroupApps.OTHER_APP_LEADER, "LEADA");
            GroupNoticeFor.Set(cloud, why);
            lobby.Dialogs.Notice("NOTICE", "another popup first");
            online.Process(0.016);
            Assert.That(Notice(), Is.EqualTo("another popup first"), "never over another popup");
            Assert.That(GroupNoticeFor.Of(cloud), Is.EqualTo(why), "kept for later");
            lobby.Dialogs.CloseModal();
            lobby.StartDisabled = true;                     // (a match loads)
            online.Process(0.016);
            Assert.That(lobby.Dialogs.Modal, Is.Null, "never over a loading match");
            lobby.StartDisabled = false;
            online.Process(0.016);
            Assert.That(Notice(), Is.EqualTo(why), "said in the lobby");
            Assert.That(string.Join(" | ", lobby.Texts()), Does.Contain(GroupApps.OTHER_APP_TITLE), "under ANOTHER VERSION");
            Assert.That(GroupNoticeFor.Of(cloud), Is.EqualTo(""), "said once");
            lobby.Dialogs.CloseModal();
            online.Process(0.016);
            Assert.That(lobby.Dialogs.Modal, Is.Null, "not again");
        }

        [Test]
        public void ASearchTheMatchServerRefusedAsTheOtherGamesRoom_SaysEveryoneNeedsTheUpdate()
        {
            // KEEPING THE TWO GAMES APART, the match server's half (MatchSearch.OTHER_APP_ERR): the server's 409
            // "other_app" ends the search with its own line, not the server's raw word
            online.Start(lobby, "team_search", 2);
            Assert.That(desk.Asks.Count, Is.EqualTo(1));
            Assert.That(desk.Asks[0].Get(MatchSearchAppKey), Is.EqualTo("unity"), "(the ask says this port's app: MatchSearch.Ask)");
            desk.Fail("other_app");
            Assert.That(Notice(), Is.EqualTo(Searches.OTHER_APP_TEXT));
            Assert.That(Notice(), Does.Contain("latest update"));
            Assert.That(lobby.Texts(), Does.Contain("LONE WOLF DUO"));
            Assert.That(online.SearchKind(), Is.EqualTo(""), "the search ended");
            Assert.That(Searches.FailText(WolfArena.Server.MatchSearch.OTHER_APP_ERR), Is.EqualTo(Searches.OTHER_APP_TEXT));
        }

        const string MatchSearchAppKey = WolfArena.Server.MatchSearch.APP_KEY;
    }
}
