// The integration's room wiring (unity/sp-rooms): the lobby's CUSTOM ROOM pages are the room screens (UI/Screens/Rooms/RoomsHost.cs)
// instead of the stand-in. LobbyHooks.OpenRooms opens them over the game's server (RoomsHooks.Server: ServerRoomsAdapter over the
// registered ServerApi) and the relay's rooms (RoomsHooks.Link: social's SocialRooms.Link over the game's Cloud, NetHost.CloudService;
// SocialIntegration sets the same one when it comes first). A lobby whose controls are built (LobbyHooks.BackInLobby, then App's Pump)
// goes back to the room its match came from (cloud.gd room_resume: lobby_friends.gd on_lobby_ready) and has RoomsHost.Process run
// every frame while it is on its panel; it leaving its panel lets its screen go. COINS' PAID CUSTOM (CoinsPage.OpenPaidCustom) opens
// the lobby's CUSTOM ROOM list on its PAID CUSTOM tab, and its DIAMONDS hint shows only while the paid rooms do (W03:
// CoinsPage.PaidCustomShown, RoomsHooks.PaidShown). G1 where the paid rooms run: each lobby that gets ready ends the paid match
// and gives the game's server the LAN check and the app's own version (RoomsHooks.BackInLobby with LanHooks.LocalMatch and
// FileStore.InstalledVersionCode). [sp-coins] A PAID CHALLENGE
// INVITE's JOIN (SearchLobby.JoinPaid) is RoomsHost.JoinInvite; the invites show while the paid rooms do (the same switch).
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App
{
    public static class RoomsIntegration
    {
        static Lobby waiting;           // a lobby in its Ready: its rooms part comes once its controls are built
        static Lobby lobby;             // the lobby in view
        static readonly System.Func<bool> LocalMatch = LanHooks.LocalMatch;     // game.gd local_match (one delegate)

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeTheFirstScene() => Install();

        /// <summary>The hooks (a test that reset one sets them again with this).</summary>
        public static void Install()
        {
            LobbyHooks.OpenRooms = Open;
            LobbyHooks.BackInLobby -= OnBackInLobby;
            LobbyHooks.BackInLobby += OnBackInLobby;
            CoinsPage.OpenPaidCustom = OpenPaidCustom;
            CoinsPage.PaidCustomShown = PaidCustomShown;
            SearchLobby.JoinPaid = JoinPaidInvite;      // [sp-coins] a PAID CHALLENGE INVITE's JOIN
            RoomsHost.Hook();
            Pump.Add(Step);
        }

        /// <summary>COINS' PAID CUSTOM (lobby_coins.gd _win_hint: lobby.friends.rooms_paid = true, open("rooms")): the CUSTOM ROOM list
        /// of the lobby in view on its PAID CUSTOM tab (RoomsHost.OpenPaid; the free list while the paid rooms are hidden).</summary>
        static void OpenPaidCustom()
        {
            Lobby l = lobby ?? waiting;
            if (l == null)
                return;
            MakeSides();
            RoomsHost.OpenPaid(l);
        }

        /// <summary>W03 (hidden, not greyed): COINS' DIAMONDS hint and its PAID CUSTOM show only while the paid rooms do
        /// (RoomsHooks.PaidShown of the game's server; none registered: hidden). [sp-coins] The paid challenge invites and
        /// Settings > ONLINE's "Paid challenge invites" read the same switch (CoinsPopups.PaidInvitesShown).</summary>
        static bool PaidCustomShown() => Services.TryGet(out ServerApi api) && RoomsHooks.PaidShown(api);

        /// <summary>[sp-coins] lobby_friends.gd join_invite (SearchLobby.JoinPaid: a PAID CHALLENGE INVITE's JOIN, LobbyCoins.
        /// show_invite): the lobby's CUSTOM ROOM list on its PAID CUSTOM tab, then that host's room as its row's JOIN goes, its
        /// ENTRY FEE asked first (RoomsHost.JoinInvite), the room screens' two sides made first when nobody made them yet.</summary>
        static void JoinPaidInvite(Lobby l, GDict card)
        {
            MakeSides();
            RoomsHost.JoinInvite(l, card);
        }

        /// <summary>LobbyHooks.OpenRooms: the room screens, their two sides made first when nobody made them yet.</summary>
        static void Open(Lobby l, string kind)
        {
            MakeSides();
            RoomsHost.Open(l, kind);
        }

        /// <summary>RoomsHooks.Server (the game's server) and RoomsHooks.Link (the relay's rooms over the game's Cloud: Godot's
        /// Game.cloud_service()) when they are not set.</summary>
        public static void MakeSides()
        {
            Services.TryGet(out ServerApi api);
            if (RoomsHooks.Server == null && api != null)
                RoomsHooks.Server = new ServerRoomsAdapter(api);
            if (RoomsHooks.Link == null)
                RoomsHooks.Link = SocialRooms.Link(NetHost.CloudService(), api);
        }

        static void OnBackInLobby(Lobby l)
        {
            if (Services.TryGet(out ServerApi api))
                RoomsHooks.BackInLobby(api, LocalMatch, FileStore.InstalledVersionCode());   // (G1: the match is over; a LAN match is never the paid one)
            waiting = l;
            Pump.Add(Step);                     // (once: Pump.Add keeps one of each)
        }

        /// <summary>Every frame (App's Pump): a lobby whose controls are built gets its rooms part (Ready); RoomsHost.Process runs
        /// on it while it is on its panel, and its screen goes when it leaves.</summary>
        public static void Step(double delta)
        {
            if (waiting != null && waiting.MainUi != null)
            {
                Lobby l = waiting;
                waiting = null;
                if (lobby != null && !ReferenceEquals(lobby, l))
                    RoomsHost.Leave(lobby);
                lobby = l;
                Ready(l);
            }
            if (lobby == null)
                return;
            if (lobby.panel == null)
            {
                RoomsHost.Leave(lobby);
                lobby = null;
                return;
            }
            RoomsHost.Process(lobby, delta);
        }

        /// <summary>lobby_friends.gd on_lobby_ready's room part: back from a match that a custom room started, the same room again
        /// (cloud.gd room_resume: its host opens it with the same ID, a player asks to be let in again and waits for the host), its
        /// page once nothing is in front of it (RoomsHost.LobbyReady). Game.cloud: no Cloud made yet, no room to come back to; a
        /// match this phone rejoins (try_resume) is in its session, and room_resume says no then.</summary>
        static void Ready(Lobby l)
        {
            Cloud c = NetHost.Cloud;
            bool resumed = c != null && !c.InSession && c.RoomResume();
            if (resumed)
                MakeSides();
            RoomsHost.LobbyReady(l, resumed);
        }

        /// <summary>Tests: the hooks taken back (LobbyHooks.ResetForTests and RoomsHooks.ResetForTests reset the rest).</summary>
        public static void ResetForTests()
        {
            waiting = null;
            lobby = null;
            LobbyHooks.BackInLobby -= OnBackInLobby;
            CoinsPage.OpenPaidCustom = null;
            CoinsPage.PaidCustomShown = null;
            SearchLobby.JoinPaid = null;                // [sp-coins]
            Pump.Remove(Step);
            RoomsHost.ResetForTests();
        }
    }
}
