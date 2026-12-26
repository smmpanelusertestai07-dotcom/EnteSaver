// last-parts lane, tests only: Assets/WolfArena/Tests/UI/Search/LobbyOtherVersionTests.cs (EditMode, WolfArena.UI.Tests).
// ANOTHER VERSION over what is open in the lobby (LobbyOnline.OtherVersion: lobby_friends.gd _on_net_invite_failed and
// _on_net_answered, then _other_version), on the real lobby with its room screens and its social screens:
//   over a custom room's page or the list of rooms   the notice, whose OK and back lead to that page again
//   over any other page or popup                     no notice (it stays as it is); the FRIENDS window's line says it
//   over the popup of the challenge accepted here    it said CONNECTING: it gives way to the notice
//   of this phone's own challenge                    a no (the TEAM's popup: DECLINED), nobody else's popup touched
//   over the bare lobby                              the notice, whose OK and back close it
// and so does what a custom room's START that did not go says (room_page.gd tell: OK and back lead to the room's page).
// Nothing here talks to a network.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyOtherVersionTests
    {
        const string LINE = "PLAYER A PLAYS ANOTHER VERSION";

        SocialTestKit kit;
        FakeRoomsLink link;
        TicketDesk desk;
        Cloud cloud;
        LobbyOnline online;
        Lobby view;
        SocialLobby social;

        [SetUp]
        public void SetUp()
        {
            kit = new SocialTestKit();
            LobbyHooks.ResetForTests();
            RoomsHooks.ResetForTests();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            RoomsHost.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            foreach (var pair in GameState.FIXED_SETTINGS)
                kit.Game.Settings[pair.Key] = pair.Value;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(kit.Game, null, () => 1) { Autotest = "unit" });
            link = new FakeRoomsLink();
            RoomsHooks.Link = link;
            RoomsHooks.Server = new FakeRoomsServer();
            LobbyHooks.OpenRooms = RoomsHost.Open;              // (App/RoomsIntegration.cs's and SocialIntegration.cs's Install)
            LobbyHooks.OpenFriends = SocialOnLobby.OpenFriends;
            RoomsHost.Hook();
            view = new Lobby();
            view.Ready(new Vector2(1280f, 720f));
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            desk = new TicketDesk();
            cloud = new Cloud(null, null, null, null, null, null) { MyId = "b", Status = "online" };
            online = new LobbyOnline(desk.NewSearch, () => cloud);
            RoomTickets.Online = online;                        // (App/MatchmakeHooks.cs's)
            RoomsHooks.TicketStart = online.TicketStart;
            online.Serve(view);
        }

        [TearDown]
        public void TearDown()
        {
            SocialOnLobby.Leave(social);
            RoomsHost.ResetForTests();
            RoomTickets.ResetForTests();
            RoomsHooks.ResetForTests();
            Searches.ResetForTests();
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            kit.Dispose();
        }

        static string Text(string name) =>
            name + " plays another version of the game: the match did not start. Both players need the latest update.";

        /// The notice ANOTHER VERSION about `name` is open.
        bool Said(string name = "PLAYER A")
        {
            VisualElement m = view.Dialogs.Modal;
            if (m?.Q<Label>("NoticeText")?.text != Text(name))
                return false;
            var titles = new List<string>();
            m.Query<Label>().ForEach(l => titles.Add(l.text));
            Assert.That(titles, Does.Contain("ANOTHER VERSION"));
            return true;
        }

        /// The custom room page open over the lobby ("rooms": the list, "room": the room's; "" none).
        string RoomsPage() => view.Dialogs.Modal?.Q<RoomsScreen>("RoomsScreen")?.Page ?? "";

        void Leave(string way)
        {
            if (way == "ok")
                view.Dialogs.Modal.Q<UiButton>("NoticeOk").EmitPressed();
            else
                view.GoBack();
        }

        [TestCase("room", "ok")]
        [TestCase("room", "back")]
        [TestCase("rooms", "ok")]
        [TestCase("rooms", "back")]
        public void OverACustomRoomsPage_OkAndBackLeadToThatPageAgain(string page, string way)
        {
            if (page == "room")
            {
                link.JoinState = "in";                          // (a player of the room: its START did not go for this phone)
                link.Joining = "123456";
                link.InRoomNow = true;
            }
            view.OpenFriends(page);
            Assert.That(RoomsPage(), Is.EqualTo(page));
            Assert.That(online.OtherVersion(cloud, "room", "555555", "a", "PLAYER A"), Is.EqualTo(Text("PLAYER A")));
            Assert.That(Said(), Is.True);
            Assert.That(UiLayout.HasMeta(view.Dialogs.Modal, "rooms_live"), Is.True, "the live list goes on under it");
            Leave(way);
            Assert.That(RoomsPage(), Is.EqualTo(page), "that page again, not the bare lobby");
        }

        /// The host's own phone: the only other player of its DUO room plays another version.
        [Test]
        public void TheHostsStartThatWentToNobody_LeadsBackToTheRoom_WithStartGivenBack()
        {
            cloud.MyId = "a";
            cloud.RoomCode = link.RoomCode = "123456";
            cloud.Group = new GDict
            {
                ["gid"] = "g1", ["leader"] = "a", ["size"] = 2L, ["members"] = new List<object>
                {
                    new GDict { ["id"] = "a", ["name"] = "NEO WOLF 7", ["team"] = 0L, ["slot"] = 0L },
                    new GDict { ["id"] = "b", ["name"] = "PLAYER B", ["team"] = 1L, ["slot"] = 2L },
                },
            };
            link.InRoomNow = link.Leader = true;
            view.OpenFriends("room");
            view.Dialogs.Modal.Q<UiButton>("RoomStart").EmitPressed();
            Assert.That(RoomsHooks.StartMatch(null, false), Is.EqualTo(""));    // (the Cloud's room_start: the ticket's hook)
            Assert.That(online.RoomBusy(), Is.True, "START: the room's ticket");
            Assert.That(online.OtherVersion(cloud, "", "", "b", "PLAYER B"), Is.EqualTo(Text("PLAYER B")));
            Assert.That(online.RoomBusy(), Is.False);
            Assert.That(Said("PLAYER B"), Is.True);
            Leave("ok");
            Assert.That(RoomsPage(), Is.EqualTo("room"));
            Assert.That(view.Dialogs.Modal.Q<UiButton>("RoomStart").Disabled, Is.False, "START again");
        }

        /// The host's DUO room of three: ORANGE's only player plays another version, so nobody comes to play against and the
        /// room's ticket ends by itself after JOIN_S (cloud.gd _multi_abort: numbers_clash was the reason).
        [TestCase("ok")]
        [TestCase("back")]
        public void TheRoomsTicketWithNobodyToPlayAgainst_SaysItOverTheRoomsPage(string way)
        {
            StartedRoom();
            Assert.That(online.OtherVersion(cloud, "", "", "b", "PLAYER B"), Is.EqualTo(""), "(PLAYER C is still to come)");
            for (double t = 0.0; t <= RoomTicket.JOIN_S && online.RoomBusy(); t += 0.5)
            {
                online.Process(0.5);
                if (desk.Open > 0)
                    RoomWaits(0, 0);                            // (PLAYER C came: on the host's own side)
            }
            Assert.That(online.RoomBusy(), Is.False, "nobody to play against");
            Assert.That(Said("PLAYER B"), Is.True);
            Leave(way);
            Assert.That(RoomsPage(), Is.EqualTo("room"));
            Assert.That(view.Dialogs.Modal.Q<UiButton>("RoomStart").Disabled, Is.False, "START again");
        }

        [TestCase("ok")]
        [TestCase("back")]
        public void ARoomsStartThatDidNotGo_LeadsBackToTheRoomsPage(string way)
        {
            StartedRoom();
            desk.Fail("code");
            Assert.That(online.RoomBusy(), Is.False);
            Assert.That(view.Dialogs.Modal.Q<Label>("NoticeText").text, Is.EqualTo(RoomTickets.BOTH_TEAMS));
            Assert.That(UiLayout.HasMeta(view.Dialogs.Modal, "rooms_live"), Is.True, "the live list goes on under it");
            Leave(way);
            Assert.That(RoomsPage(), Is.EqualTo("room"));
        }

        /// The host's room of three (PLAYER B on ORANGE, PLAYER C on the host's BLUE), its page open, START pressed: its ticket's
        /// first answer in.
        void StartedRoom()
        {
            cloud.MyId = "a";
            cloud.RoomCode = link.RoomCode = "123456";
            cloud.Group = new GDict
            {
                ["gid"] = "g1", ["leader"] = "a", ["size"] = 2L, ["members"] = new List<object>
                {
                    new GDict { ["id"] = "a", ["name"] = "NEO WOLF 7", ["team"] = 0L, ["slot"] = 0L },
                    new GDict { ["id"] = "b", ["name"] = "PLAYER B", ["team"] = 1L, ["slot"] = 2L },
                    new GDict { ["id"] = "c", ["name"] = "PLAYER C", ["team"] = 0L, ["slot"] = 1L },
                },
            };
            link.InRoomNow = link.Leader = true;
            view.OpenFriends("room");
            view.Dialogs.Modal.Q<UiButton>("RoomStart").EmitPressed();
            Assert.That(RoomsHooks.StartMatch(null, false), Is.EqualTo(""));    // (the Cloud's room_start: the ticket's hook)
            RoomWaits(0);
            online.Process(0.0);
            Assert.That(online.RoomBusy(), Is.True);
        }

        /// The match server's answer to the room's ticket: who is in, the host first, each with a side.
        void RoomWaits(params long[] teams)
        {
            var members = new List<object>();
            for (int i = 0; i < teams.Length; i++)
                members.Add(new GDict { ["name"] = i == 0 ? "NEO WOLF 7" : "PLAYER C", ["team"] = teams[i], ["owner"] = i == 0 });
            desk.Answer(new ServerReply
            {
                Ok = true,
                Data = new GDict { ["wait"] = true, ["retry_ms"] = 500L, ["code"] = "654321", ["owner"] = true, ["members"] = members },
            });
        }

        [Test]
        public void OverTheFriendsPage_NothingPopsUp_AndItsLineSaysIt()
        {
            view.OpenFriends("rooms");                          // (CUSTOM ROOM before it: _net_kind is FRIENDS' now)
            view.GoBack();
            view.OpenFriends("friends");
            VisualElement page = view.Dialogs.Modal;
            Assert.That(online.OtherVersion(cloud, "challenge", "555555", "a", "PLAYER A"), Is.EqualTo(Text("PLAYER A")));
            Assert.That(view.Dialogs.Modal, Is.SameAs(page), "the page stays");
            Assert.That(page.Q<Label>("NetStatus").text, Is.EqualTo(LINE));
            Assert.That(UiLayout.IsVisible(page.Q<Label>("NetStatus")), Is.True);
        }

        [Test]
        public void OverAnotherPopup_ItStaysAsItIs()
        {
            int yes = 0;
            view.Dialogs.Confirm("LEAVE GROUP", "Leave your group?", "LEAVE", () => yes++);
            VisualElement asked = view.Dialogs.Modal;
            Assert.That(online.OtherVersion(cloud, "group", "555555", "a", "PLAYER A"), Is.EqualTo(Text("PLAYER A")));
            Assert.That(view.Dialogs.Modal, Is.SameAs(asked), "the question is still asked");
            asked.Q<UiButton>("ConfirmOk").EmitPressed();
            Assert.That(yes, Is.EqualTo(1));
            Assert.That(view.Dialogs.Modal, Is.Null, "and nothing after it");
        }

        [Test]
        public void TheAcceptedChallengesPopup_GivesWayToIt()
        {
            view.OpenFriends("online");                         // (the FRIENDS window's challenge popup, its ACCEPT pressed)
            Challenge("PLAYER A");
            view.Q<UiButton>("LobbyToast").EmitPressed();       // (a challenge over an open window is a notice first)
            view.Dialogs.Modal.Q<UiButton>("AcceptButton").EmitPressed();
            Assert.That(online.OtherVersion(cloud, "challenge", "555555", "a", "PLAYER A"), Is.EqualTo(Text("PLAYER A")));
            Assert.That(Said(), Is.True, "CONNECTING gave way");
            Leave("ok");
            Assert.That(view.Dialogs.Modal, Is.Null, "the lobby");
        }

        /// _on_net_answered: this phone's own challenge ends as a no, which leaves another player's challenge to be answered.
        [Test]
        public void ThisPhonesOwnChallenge_ComesAsANo_AndAnotherPlayersPopupStays()
        {
            Assert.That(online.ChallengeTaken(cloud, "a", "PLAYER A"), Is.EqualTo(""));
            Assert.That(online.RoomBusy(), Is.True, "(accepted: its room's ticket)");
            Challenge("PLAYER C");
            VisualElement popup = view.Dialogs.Modal;
            Assert.That(popup.Q<UiButton>("AcceptButton"), Is.Not.Null);
            Assert.That(online.OtherVersion(cloud, "challenge", "", "a", "PLAYER A"), Is.EqualTo(Text("PLAYER A")));
            Assert.That(online.RoomBusy(), Is.False);
            Assert.That(kit.Env.Calls, Does.Contain("declined PLAYER A"), "lobby.team.on_answered: the TEAM's popup reads DECLINED");
            Assert.That(view.Dialogs.Modal, Is.SameAs(popup), "PLAYER C's challenge");
        }

        [TestCase("ok")]
        [TestCase("back")]
        public void OverTheBareLobby_ItIsANoticeThatCloses(string way)
        {
            Assert.That(online.OtherVersion(cloud, "duel", "555555", "a", "PLAYER A"), Is.EqualTo(Text("PLAYER A")));
            Assert.That(Said(), Is.True);
            Leave(way);
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(online.OtherVersion(cloud, "duel", "555555", "a", "PLAYER A"), Is.EqualTo(""), "once a code");
            Assert.That(view.Dialogs.Modal, Is.Null);
        }

        /// A challenge of `who` came: lobby_friends.gd's popup with BLOCK, DECLINE and ACCEPT.
        void Challenge(string who)
        {
            kit.Link.Incoming = new GDict { ["id"] = "a", ["name"] = who };
            kit.Link.FireInvited(who);
        }
    }
}
