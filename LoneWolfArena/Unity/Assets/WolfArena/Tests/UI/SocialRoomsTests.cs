using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;

namespace WolfArena.UI.Tests
{
    /// <summary>The social lane's room seams (UI/Screens/Social/SocialRooms.cs): RoomOps filled with the Cloud's room
    /// operations, CloudRoomsLink online while the relay is, the host's START asking room_start's checks before the
    /// online lane's ticket client, a PAID room's START refused before its fees move (R2-2: StartWhy), STARTING... as the
    /// room page says it, and the lobby's part of the rooms (LobbyRooms).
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
            Assert.That(link.OfflineLine, Is.EqualTo("CONNECTING..."), "... (Cloud's offline line)");
            cloud.Status = "offline";
            Assert.That(link.OfflineLine, Is.EqualTo("NO INTERNET: RETRYING... TRAINING STILL WORKS"), "then why it cannot");
            Assert.That(link.OfflineLine, Is.EqualTo(new CloudSocialLink(cloud).OfflineLine()), "the ONLINE window's own line");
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
        public void StartWhy_APlayerOfTheGodotGame_APaidStartOnTheLinkMovesNoFee()
        {
            // [sp-e2e] R2-2 on the real link (SocialRooms.Ops, CloudRoomsLink, RoomsFlow.Start's paid branch): two phones on
            // the relay in memory (ChallengePhones, as LobbyChallengeHeldTests plays them); A hosts a DUO room and B sits on
            // the other side, so room_start's checks pass and only the other app can refuse
            ChallengePhones.Fresh();
            try
            {
                (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = ChallengePhones.TwoPhones();
                string code = a.C.OpenRoom("4321", new GDict(), "", 2, false);
                r.Run(0.2);
                b.C.JoinRoom(code, "4321");
                r.Until(() => b.C.JoinState == "in" && b.C.InRoom() && Members(a.C) == 2 && Members(b.C) == 2, 0.016, 600);
                Assert.That(a.C.RoomStartWhy(), Is.EqualTo(""), "a player on each side: room_start's checks pass");
                CloudRoomsLink link = SocialRooms.Link(a.C);
                Assert.That(link.RoomStartWhy(), Is.EqualTo(""), "B's messages say the marker: nothing to refuse");

                a.C.HeardApp(b.Id, false);                      // (B's messages came without the marker: the Godot game)
                string refusal = GStr.Format(GroupApps.OTHER_APP_MEMBER, "JOINB");
                Assert.That(SocialRooms.StartWhy(a.C), Is.EqualTo(refusal), "room_start's checks, then LobbyOnline.OtherApp");
                Assert.That(link.RoomStartWhy(), Is.EqualTo(refusal));
                int tickets = 0;
                RoomsHooks.TicketStart = () => { tickets++; return ""; };
                var server = new FakeRoomsServer
                {
                    RoomPaidNow = new GDict { ["fee"] = 20L, ["size"] = 2L, ["role"] = "host" },
                    PaidNow = new GDict { ["fee"] = 20L },
                };
                var view = new RecordingView();
                var flow = new RoomsFlow(link, server, new RoomsEnv { Ticks = () => 1000000, PlayerName = () => "LEADA" }, view);
                var states = new List<bool>();
                flow.Start(states.Add);
                Assert.That(server.Calls, Is.Empty, "no /start: no fee moves");
                Assert.That(tickets, Is.EqualTo(0), "no ticket");
                Assert.That(states, Is.EqualTo(new[] { false }));
                Assert.That(view.Log, Does.Contain("notice:CANNOT START:" + refusal));

                a.C.HeardApp(b.Id, true);                       // (B updated: this port's)
                states.Clear();
                flow.Start(states.Add);
                Assert.That(server.Calls, Is.EqualTo(new[] { "start_challenge:2" }), "nothing refused: the roster goes first");
                Assert.That(tickets, Is.EqualTo(1), "then the room's START: its ticket");
                Assert.That(states, Is.EqualTo(new[] { true, true }));
            }
            finally
            {
                ChallengePhones.Forget();
            }
        }

        [Test]
        public void StartWhy_ASoloRoomsPlayerCountsOnceItIsInTheRoom_APaidStartMovesNoFeeBefore()
        {
            // the host's YES lets the player in (room_guest: room_start's checks pass); its first word in the room, which says
            // the game it plays, comes a moment later
            ChallengePhones.Fresh();
            try
            {
                (MemRelay r, MemRelay.Phone a, MemRelay.Phone b) = ChallengePhones.TwoPhones();
                string code = a.C.OpenRoom("4321", new GDict(), "", 1, false);
                r.Run(0.2);
                b.C.JoinRoom(code, "4321");
                r.Until(() => !a.C.RoomGuest.IsEmpty(), 0.016, 600);
                Assert.That(Members(a.C), Is.EqualTo(1), "let in, not in the room yet");
                Assert.That(a.C.RoomStartWhy(), Is.EqualTo(""));
                CloudRoomsLink link = SocialRooms.Link(a.C);
                Assert.That(link.RoomStartWhy(), Is.EqualTo("WAITING FOR A PLAYER"));
                r.Until(() => Members(a.C) == 2, 0.016, 600);
                Assert.That(link.RoomStartWhy(), Is.EqualTo(""), "in the room, its game this port's");
            }
            finally
            {
                ChallengePhones.Forget();
            }
        }

        static int Members(Cloud c) => c.Group.Get("members") is List<object> m ? m.Count : 0;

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
