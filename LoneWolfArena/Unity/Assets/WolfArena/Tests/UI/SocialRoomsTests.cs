using System;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.UI.Tests
{
    /// <summary>The social lane's room seams (UI/Screens/Social/SocialRooms.cs): RoomOps filled with the Cloud's room
    /// operations, CloudRoomsLink online while the relay is, the host's START asking room_start's checks before the
    /// online lane's ticket client, STARTING... as the room page says it, and the lobby's part of the rooms (LobbyRooms).
    /// The rooms protocol itself, two phones on a relay, is CloudRoomFlowTests' (Tests/Net.Protocol/Social).</summary>
    public sealed class SocialRoomsTests
    {
        FakeClock clock;

        [SetUp]
        public void Fresh()
        {
            Services.Reset();
            RoomsHooks.ResetForTests();
            clock = new FakeClock { Ms = 5000000 };
            Services.Register<IClock>(clock);
        }

        [TearDown]
        public void Forget()
        {
            RoomsHooks.ResetForTests();
            Services.Reset();
        }

        Cloud NewCloud() => new Cloud(null, clock, null, null, null, null);

        [Test]
        public void Ops_FillEveryRoomOperation_TheLinkIsOnlineWhileTheRelayIs()
        {
            Cloud cloud = NewCloud();
            RoomOps ops = SocialRooms.Ops(cloud);
            Assert.That(ops.RefreshRooms, Is.Not.Null);
            Assert.That(ops.ReserveRoomCode, Is.Not.Null);
            Assert.That(ops.OpenRoom, Is.Not.Null);
            Assert.That(ops.JoinRoom, Is.Not.Null);
            Assert.That(ops.LeaveJoin, Is.Not.Null);
            Assert.That(ops.CloseRoom, Is.Not.Null);
            Assert.That(ops.RoomTake, Is.Not.Null);
            Assert.That(ops.KickFromGroup, Is.Not.Null);
            Assert.That(ops.RoomStart, Is.Not.Null);
            Assert.That(ops.RoomStartWhy, Is.Not.Null);
            Assert.That(ops.RoomListed, Is.Not.Null);
            Assert.That(ops.RoomLocked, Is.Not.Null);
            Assert.Throws<ArgumentNullException>(() => SocialRooms.Ops(null));

            CloudRoomsLink link = SocialRooms.Link(cloud);
            cloud.Status = "connecting";
            Assert.That(link.Online, Is.False, "the list says CONNECTING...");
            cloud.Status = "online";
            Assert.That(link.Online, Is.True, "the relay is up: the room operations are there");
            Assert.That(new CloudRoomsLink(cloud, null).Online, Is.False, "(no operations: never online)");

            // The operations are the Cloud's: a room opened through the link is the Cloud's room.
            string code = link.ReserveRoomCode();
            Assert.That(Cloud.IsRoomCode(code), Is.True);
            link.OpenRoom("12", new GDict(), code, 2, true);
            Assert.That(cloud.RoomCode, Is.EqualTo(code));
            Assert.That(link.RoomCode, Is.EqualTo(code));
            Assert.That(link.RoomLocked(), Is.True, "a password");
            Assert.That(link.RoomListed(), Is.EqualTo(1L), "public");
            link.CloseRoom();
            Assert.That(cloud.RoomCode, Is.EqualTo(""));
            link.JoinRoom("123456", "", null);
            Assert.That(cloud.JoinState, Is.EqualTo("asking"));
            Assert.That(link.JoiningCode(), Is.EqualTo("123456"));
            link.LeaveJoin();
            Assert.That(cloud.JoinState, Is.EqualTo(""));
        }

        [Test]
        public void Start_TheChecksFirst_NoTicketForAStartThatCannotGo()
        {
            Cloud cloud = NewCloud();
            int tickets = 0;
            RoomsHooks.TicketStart = () => { tickets++; return ""; };
            CloudRoomsLink link = SocialRooms.Link(cloud);
            Assert.That(link.RoomStart(), Is.EqualTo("ONLY THE HOST CAN START"));
            Assert.That(SocialRooms.Start(cloud, null), Is.EqualTo("ONLY THE HOST CAN START"));
            Assert.That(tickets, Is.EqualTo(0), "room_start's checks come before the ticket");
            Assert.That(SocialRooms.Start(null, null), Is.EqualTo("ONLY THE HOST CAN START"), "no Cloud: room_start's first refusal");
            // R2-2: the same refusals asked alone, before a paid room's fees move: nothing is done
            Assert.That(link.RoomStartWhy(), Is.EqualTo("ONLY THE HOST CAN START"));
            Assert.That(SocialRooms.StartWhy(null), Is.EqualTo("ONLY THE HOST CAN START"));
            Assert.That(new CloudRoomsLink(cloud, null).RoomStartWhy(), Is.EqualTo("THE ROOMS ARE NOT READY IN THIS BUILD"),
                "(no operations: as RoomStart)");
            Assert.That(tickets, Is.EqualTo(0), "no ticket for the checks alone");
        }

        [Test]
        public void Starting_IsTheRoomPagesStarting()
        {
            Cloud cloud = NewCloud();
            CloudRoomsLink link = SocialRooms.Link(cloud);
            Assert.That(link.Starting(), Is.False);
            cloud.Group["status"] = "in_match";
            Assert.That(link.Starting(), Is.True, "the group's in_match");
            cloud.Group["status"] = "idle";
            cloud.SessionMulti = true;
            Assert.That(link.Starting(), Is.True, "a session of more players");
            cloud.SessionMulti = false;
            cloud.InSession = true;
            Assert.That(link.Starting(), Is.True, "a session");
            cloud.InSession = false;
            Assert.That(link.Starting(), Is.False);
        }

        [Test]
        public void LobbyRooms_FollowsThePagesThatShowTheList_AndLetsGoAtTheExit()
        {
            Cloud cloud = NewCloud();
            var lobby = new LobbyRooms();
            int made = 0;
            Func<Cloud> service = () => { made++; return cloud; };
            lobby.Process(0.016, cloud, false, service);
            Assert.That(lobby.RoomsOn, Is.False);
            Assert.That(made, Is.EqualTo(0), "nothing wanted: the Cloud is not even asked for");
            lobby.Process(0.016, null, true, service);
            Assert.That(lobby.RoomsOn, Is.True, "a page with the live list: start_rooms(\"lobby\")");
            Assert.That(made, Is.EqualTo(1), "Game.cloud_service(): listening needs the Cloud");
            lobby.Process(0.016, cloud, true, service);
            Assert.That(made, Is.EqualTo(1), "once");
            lobby.Process(0.016, cloud, false, service);
            Assert.That(lobby.RoomsOn, Is.False, "the page closed: stop_rooms(\"lobby\")");

            // The lobby goes: the live list is let go, the room this phone hosts closes, a join ends.
            lobby.Follow(true, cloud, service);
            string code = cloud.OpenRoom("", new GDict(), "", 1, false);
            Assert.That(cloud.RoomCode, Is.EqualTo(code));
            lobby.Exit(cloud);
            Assert.That(lobby.RoomsOn, Is.False);
            Assert.That(cloud.RoomCode, Is.EqualTo(""));
            // ... but not while a match runs (the room's match: room_keep has it).
            code = cloud.OpenRoom("", new GDict(), "", 1, false);
            cloud.InSession = true;
            lobby.Exit(cloud);
            Assert.That(cloud.RoomCode, Is.EqualTo(code));
            lobby.Exit(null);
        }

        /// <summary>The lobby's social screens run lobby_friends.gd's rooms part when the lobby gives the Cloud
        /// (SocialEnv.GameCloud / CloudService): the live list while the open page has the meta "rooms_live", let go
        /// with the page, and at the lobby's exit the room this phone hosts closes; without them, none of it.</summary>
        [Test]
        public void SocialLobby_RunsTheRoomsPart_WhenTheLobbyGivesTheCloud()
        {
            var kit = new SocialTestKit();
            try
            {
                Cloud cloud = NewCloud();
                var dialogs = new SocialDialogs(new VisualElement { name = "LobbyUi" });
                var bare = new SocialLobby(kit.Game, kit.Link, dialogs, new SocialEnv());
                bare.Ready();
                dialogs.OpenModal("CUSTOM ROOM");
                UiLayout.SetMeta(dialogs.Modal, "rooms_live", true);
                Assert.That(bare.RoomsLive(), Is.True);
                bare.Process(0.016);
                Assert.That(bare.Rooms.RoomsOn, Is.False, "no Cloud given: no rooms part (the screens' own tests)");
                bare.Exit();
                dialogs.CloseModal();

                kit.Env.Env.GameCloud = () => cloud;
                kit.Env.Env.CloudService = () => cloud;
                var social = new SocialLobby(kit.Game, kit.Link, dialogs, kit.Env.Env);
                social.Ready();
                social.Process(0.016);
                Assert.That(social.Rooms.RoomsOn, Is.False, "no page with the live list");
                dialogs.OpenModal("CUSTOM ROOM");
                UiLayout.SetMeta(dialogs.Modal, "rooms_live", true);
                social.Process(0.016);
                Assert.That(social.Rooms.RoomsOn, Is.True, "a page that shows the live list: start_rooms(\"lobby\")");
                dialogs.CloseModal();
                social.Process(0.016);
                Assert.That(social.Rooms.RoomsOn, Is.False, "the page closed: stop_rooms(\"lobby\")");
                string code = cloud.OpenRoom("", new GDict(), "", 1, false);
                Assert.That(cloud.RoomCode, Is.EqualTo(code));
                social.Exit();
                Assert.That(cloud.RoomCode, Is.EqualTo(""), "the lobby's exit closes the room this phone hosts (outside a match)");
            }
            finally
            {
                kit.Dispose();
            }
        }
    }
}
