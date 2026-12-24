// Social lane: the room screens' seams over the game's Cloud (Net.Protocol/Cloud/Cloud.Rooms.cs: cloud.gd's custom
// rooms). SocialRooms fills RoomOps with the Cloud's room operations and builds the IRoomsLink on them
// (CloudRoomsLink: Online once the relay is up); its START asks cloud.gd room_start's checks (RoomStartWhy), then the
// online lane's ticket client (RoomsHooks.StartMatch: the one ticket hook), then room_start itself, which tells the
// room's players; a PAID room's START asks StartWhy before its fees move (RoomsFlow.Start: IRoomsLink.RoomStartWhy,
// [sp-e2e] R2-2). LobbyRooms is the rooms' part of the lobby's frame and exit (lobby_friends.gd process,
// _follow_rooms, on_lobby_exit's room lines). The lobby that hosts the room screens sets RoomsHooks.Link to Link(...)
// and calls LobbyRooms where Godot's lobby does; on_lobby_ready's room_resume and a room match's room_keep are the
// Cloud's RoomResume and RoomKeep. Held to that by SocialRoomsTests (EditMode).
using System;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The custom rooms' relay operations for the room screens (RoomOps, IRoomsLink) over the game's Cloud.</summary>
    public static class SocialRooms
    {
        /// <summary>
        /// RoomOps over `cloud`: cloud.gd's refresh_rooms, reserve_room_code, open_room, join_room, leave_join,
        /// close_room, room_take, kick_from_group, room_listed and room_locked as the room screens call them; START is
        /// Start(cloud, api).
        /// </summary>
        public static RoomOps Ops(Cloud cloud, ServerApi api = null)
        {
            if (cloud == null)
                throw new ArgumentNullException(nameof(cloud));
            cloud.AskFeePaid(code => api != null && code != "" && GV.Str(api.Paid.Get("code", "")) == code);     // (such a room keeps its own waits)
            return new RoomOps
            {
                RefreshRooms = cloud.RefreshRooms,
                ReserveRoomCode = cloud.ReserveRoomCode,
                OpenRoom = (pin, rules, code, size, isPublic) => cloud.OpenRoom(pin, rules, code, size, isPublic),
                JoinRoom = (code, pin, card) => cloud.JoinRoom(code, pin, card),
                LeaveJoin = cloud.LeaveJoin,
                CloseRoom = cloud.CloseRoom,
                RoomTake = cloud.RoomTake,
                KickFromGroup = cloud.KickFromGroup,
                RoomStart = () => Start(cloud, api),
                RoomStartWhy = () => StartWhy(cloud),
                RoomListed = cloud.RoomListed,
                RoomLocked = cloud.RoomLocked,
            };
        }

        /// <summary>The room screens' IRoomsLink over the game's Cloud (the lobby sets RoomsHooks.Link to it): Online
        /// while the relay is up (cloud.status "online").</summary>
        public static CloudRoomsLink Link(Cloud cloud, ServerApi api = null) => new CloudRoomsLink(cloud, Ops(cloud, api));

        /// <summary>
        /// The host's START: "" when the match starts, else why not (the room page's notice). room_start's checks first
        /// (Cloud.RoomStartWhy: nothing is done when one fails), then the online lane's ticket client
        /// (RoomsHooks.StartMatch; a PAID room's result is the match server's), then room_start itself: the room's
        /// players hear the START (SOLO: the room's challenge; DUO / SQUAD: "gstart").
        /// </summary>
        public static string Start(Cloud cloud, ServerApi api)
        {
            if (cloud == null)
                return "ONLY THE HOST CAN START";   // (Godot's Game.cloud_service() is never null: no Cloud, no room hosted)
            return cloud.RoomStartWith(() => RoomsHooks.StartMatch(api, cloud.RoomTid != ""));
        }

        /// <summary>
        /// [sp-e2e] R2-2: what Start refuses before anything is done, asked before a PAID room's fees move (RoomsFlow.Start):
        /// room_start's checks (Cloud.RoomStartWhy), then a player of the Godot game (LobbyOnline.OtherApp, which the
        /// ticket's start refuses with too: RoomTickets.TicketStart). "" when START may go on.
        /// </summary>
        public static string StartWhy(Cloud cloud)
        {
            if (cloud == null)
                return "ONLY THE HOST CAN START";   // (as Start)
            string why = cloud.RoomStartWhy();
            return why != "" ? why : LobbyOnline.OtherApp(cloud);
        }
    }

    /// <summary>
    /// lobby_friends.gd's part of the rooms, one per lobby: every frame a PUBLIC room this phone hosts keeps its card
    /// on the relay (NetRooms.Process) and the live room list is listened to while a page that shows it is open
    /// (_follow_rooms: Godot's modal with the meta "rooms_live"); the lobby's exit lets them go.
    /// </summary>
    public sealed class LobbyRooms
    {
        bool roomsOn;

        /// <summary>lobby_friends.gd _rooms_on: this lobby listens to the live room list.</summary>
        public bool RoomsOn => roomsOn;

        /// <summary>
        /// lobby_friends.gd process, its rooms: NetRooms.hub().process(delta, Game.cloud), then _follow_rooms.
        /// cloud: Game.cloud (null before anything asked for it); roomsLive: a page that shows the live list is open;
        /// cloudService: Game.cloud_service() (makes the Cloud: listening needs one).
        /// </summary>
        public void Process(double delta, Cloud cloud, bool roomsLive, Func<Cloud> cloudService)
        {
            NetRooms.Hub().Process(delta, cloud);
            Follow(roomsLive, cloud, cloudService);
        }

        /// <summary>lobby_friends.gd _follow_rooms: start_rooms("lobby") when the live list is wanted, stop_rooms("lobby")
        /// when it is not any more.</summary>
        public void Follow(bool want, Cloud cloud, Func<Cloud> cloudService)
        {
            if (want == roomsOn)
                return;
            roomsOn = want;
            if (want)
                (cloudService?.Invoke() ?? cloud)?.StartRooms("lobby");
            else
                cloud?.StopRooms("lobby");
        }

        /// <summary>
        /// lobby_friends.gd on_lobby_exit, its room lines: a public room's card leaves the list with the lobby
        /// (NetRooms.hub().stop), the live list is let go, and outside a match the room this phone hosts closes and a
        /// join it waits on ends. cloud: Game.cloud (null: nothing to do).
        /// </summary>
        public void Exit(Cloud cloud)
        {
            if (cloud == null)
                return;
            NetRooms.Hub().Stop(cloud);
            if (roomsOn)
            {
                roomsOn = false;
                cloud.StopRooms("lobby");
            }
            if (!cloud.InSession)
            {
                cloud.CloseRoom();
                cloud.LeaveJoin();
            }
        }
    }
}
