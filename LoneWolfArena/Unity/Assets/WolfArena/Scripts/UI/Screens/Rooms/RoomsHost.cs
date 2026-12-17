// The lobby's CUSTOM ROOM pages: the real room screens (RoomsScreen) behind CUSTOM ROOM, the room tab and SELECT MODE, ported from
// scripts/lobby_friends.gd's open (its "rooms" and "room" part), process (the open page followed, _update_rooms_badge), on_lobby_ready's
// room part (_back_to_room, _back_to_room_now) and join_invite. One RoomsScreen per lobby (its filters, the create form's draft and
// the page it is on kept while the lobby lives, as LobbyFriends keeps them), shown as the lobby's page (LobbyDialogs.Host: its X and
// Android back are the screen's own) over RoomsHooks.Link (the relay's rooms: social's SocialRooms.Link over the game's Cloud) and
// RoomsHooks.Server (the game's server: ServerRoomsAdapter). App/RoomsIntegration.cs makes the two, sets LobbyHooks.OpenRooms to
// Open and runs Process on the lobby in view every frame. Without the two the stand-in page stays (LobbyHooks.StubPage).
using System;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    public static class RoomsHost
    {
        /// <summary>lobby_friends.gd process: _net_refresh_t, the open page followed this often.</summary>
        public const double REFRESH_S = 0.4;

        /// <summary>lobby_friends.gd process: _badge_t, SELECT MODE's CUSTOM ROOM count followed this often.</summary>
        public const double BADGE_S = 0.5;

        static Lobby owner;             // the lobby the screen is made for
        static RoomsScreen screen;
        static IRoomsLink screenLink;
        static IRoomsServer screenServer;
        static double refreshT, badgeT;
        static bool backDue;            // _back_to_room's modal_closed came: the room's page on the next frame (CONNECT_DEFERRED)
        static Lobby backWaits;         // _back_to_room: the lobby whose popup in front of the room's page has not closed yet

        /// <summary>The lobby's room screens (null before CUSTOM ROOM first opened on this lobby).</summary>
        public static RoomsScreen Screen => screen;

        /// <summary>The lobby the room screens belong to.</summary>
        public static Lobby Owner => owner;

        /// <summary>Whether the room screens can open: the relay's rooms and the game's server are both there.</summary>
        public static bool Ready => RoomsHooks.Link != null && RoomsHooks.Server != null;

        /// <summary>The room screens hear a room's match that did not start after all (RoomTickets.Ended: their START back).</summary>
        public static void Hook()
        {
            RoomTickets.Ended -= TicketEnded;
            RoomTickets.Ended += TicketEnded;
        }

        // ------------------------------------------------------------------------------------------------ open

        /// <summary>
        /// lobby_friends.gd open(kind), its CUSTOM ROOM part (LobbyHooks.OpenRooms; kind "rooms" the list, "room" the create form or
        /// the room this phone is in): a version the server no longer takes gets UPDATE NEEDED instead of the list (no online rooms
        /// until the update); in a room, or on the way into one, CUSTOM ROOM is that room; a join that ended (WRONG PASSWORD, FULL,
        /// NOT FOUND) is let go, so the list starts clean. The relay's lobby is asked for (Cloud.start_lobby: the list page asks it
        /// itself), the page shows as the lobby's page with the live room list wanted while it is open (its meta "rooms_live":
        /// LobbyRooms follows it), and a player's room page reads the PAID rooms again (its ENTRY chip).
        /// </summary>
        public static void Open(Lobby l, string kind)
        {
            if (l == null)
                return;
            IRoomsLink link = RoomsHooks.Link;
            IRoomsServer server = RoomsHooks.Server;
            if (link == null || server == null)
            {
                LobbyHooks.StubPage(l, Lobby.FriendsTitle(kind));
                return;
            }
            bool list = !string.Equals(kind, "room", StringComparison.Ordinal);
            string join = link.JoinState ?? "";
            if (list && server.UpdateNeeded() && link.RoomCode.Length == 0 && join.Length == 0)
            {
                LobbyWallets.UpdatePanel(l);
                return;
            }
            if (list && (link.RoomCode.Length != 0 || IsJoining(join)))
                list = false;                   // (in a room, or on the way into one: CUSTOM ROOM is that room)
            else if (list && join.Length != 0)
                link.LeaveJoin();               // (a join that ended: the list starts clean)
            RoomsScreen s = ScreenFor(l, link, server);
            if (!list)
            {
                link.StartLobby();
                if (Inside(link) && link.RoomCode.Length == 0)
                    server.FetchOpen(false);    // (a player's room page: its ENTRY chip, from the PAID rooms)
            }
            VisualElement m = l.Dialogs.Host(s, s.Back);
            UiLayout.SetMeta(m, "rooms_live", true);
            refreshT = REFRESH_S;
            s.Open(list ? "rooms" : "room");
        }

        /// <summary>lobby_friends.gd join_invite: a PAID CUSTOM invite's JOIN (PaidInvitePopup): the PAID list, then that room's JOIN
        /// (its ENTRY FEE asked first: RoomsFlow.JoinInvite).</summary>
        public static void JoinInvite(Lobby l, GDict card)
        {
            if (l == null || card == null || !Ready)
                return;
            Open(l, "rooms");
            if (screen != null && ReferenceEquals(owner, l) && string.Equals(screen.Page, "rooms", StringComparison.Ordinal))
                screen.Flow.JoinInvite(card);
        }

        /// <summary>COINS' PAID CUSTOM (CoinsPage.OpenPaidCustom): the CUSTOM ROOM list on its PAID CUSTOM tab (W03: while the paid
        /// rooms are hidden the page has no such tab and builds the free list: RoomsScreen.BuildList).</summary>
        public static void OpenPaid(Lobby l)
        {
            if (l == null || !Ready)
                return;
            ScreenFor(l, RoomsHooks.Link, RoomsHooks.Server).Flow.RoomsPaid = true;
            Open(l, "rooms");
        }

        static bool IsJoining(string join) => string.Equals(join, "asking", StringComparison.Ordinal) || string.Equals(join, "in", StringComparison.Ordinal);

        /// <summary>lobby_friends.gd room_inside: this phone hosts the room, sits in it or is on its way in.</summary>
        static bool Inside(IRoomsLink link) => link.RoomCode.Length != 0 || IsJoining(link.JoinState ?? "") || link.InRoom();

        // the lobby's screen: made once per lobby (and again for another link or server)
        static RoomsScreen ScreenFor(Lobby l, IRoomsLink link, IRoomsServer server)
        {
            if (screen != null && ReferenceEquals(owner, l) && ReferenceEquals(screenLink, link) && ReferenceEquals(screenServer, server))
                return screen;
            screen?.Drop();
            owner = l;
            screenLink = link;
            screenServer = server;
            screen = new RoomsScreen(link, server, EnvFor(l));
            return screen;
        }

        /// <summary>The page's surroundings on a lobby: its X closes the page, ADD COINS opens COINS, UPDATE NEEDED over the lobby,
        /// the player's name (Game.profile.name) and the phone's clipboard.</summary>
        public static RoomsEnv EnvFor(Lobby l)
        {
            var env = new RoomsEnv
            {
                OpenCoins = () => l.OpenCoins(""),
                Close = () =>
                {
                    if (screen != null && l.Dialogs.Modal != null && screen.parent == l.Dialogs.Modal)
                        l.Dialogs.CloseModal();
                },
                ShowUpdateNeeded = () => LobbyWallets.UpdatePanel(l),
                PlayerName = () => Services.TryGet(out GameState g) ? GV.Str(g.Profile.Get("name", "PLAYER")) : "PLAYER",
            };
            if (Services.TryGet(out IPlatform platform))
            {
                env.ClipboardGet = () => platform.ClipboardGet() ?? "";
                env.ClipboardSet = text => platform.ClipboardSet(text);
            }
            return env;
        }

        // ------------------------------------------------------------------------------------------------ every frame

        /// <summary>
        /// lobby_friends.gd process, its CUSTOM ROOM part, on the lobby in view (App's Pump): SELECT MODE wants the live room list
        /// while it is open (select_mode's meta "rooms_live") and shows the rooms open now on its first frame and every BADGE_S
        /// (_update_rooms_badge); the room page or list open is followed every REFRESH_S; the room this phone came back to after its
        /// match opens once the popup in front of it closed (_back_to_room_now).
        /// </summary>
        public static void Process(Lobby l, double delta)
        {
            if (l == null)
                return;
            VisualElement m = l.Dialogs.Modal;
            if (m != null && UiLayout.HasMeta(m, "mode_page"))
            {
                if (!UiLayout.HasMeta(m, "rooms_live"))
                    UiLayout.SetMeta(m, "rooms_live", true);
                if (!UiLayout.HasMeta(m, "rooms_open"))
                    UpdateRoomsBadge(l);
            }
            badgeT -= delta;
            if (badgeT <= 0.0)
            {
                badgeT = BADGE_S;
                UpdateRoomsBadge(l);
            }
            if (screen != null && m != null && ReferenceEquals(owner, l) && screen.parent == m)
            {
                refreshT -= delta;
                if (refreshT <= 0.0)
                {
                    refreshT = REFRESH_S;
                    screen.Tick();
                }
            }
            if (backDue)
            {
                backDue = false;
                BackToRoomNow(l);
            }
        }

        /// <summary>
        /// lobby_friends.gd _update_rooms_badge: SELECT MODE's CUSTOM ROOM button (ModeWay_rooms) shows the number of rooms with a
        /// free place (NetRooms.hub().count().open, 0 while the relay is not up), kept on that page (its meta "rooms_open"): a page
        /// built again gets its tag even when the number is the same.
        /// </summary>
        public static void UpdateRoomsBadge(Lobby l)
        {
            VisualElement m = l?.Dialogs.Modal;
            if (m == null || !UiLayout.HasMeta(m, "mode_page"))
                return;
            IRoomsLink link = RoomsHooks.Link;
            int n = link != null && link.Online ? link.Rooms(UiTime.TicksMs, 0, true).Count : 0;
            if (GV.Int(UiLayout.GetMeta(m, "rooms_open", -1L)) == n)
                return;
            UiLayout.SetMeta(m, "rooms_open", (long)n);
            LobbyDialogs.SetRoomsCount(m, n);
        }

        // ------------------------------------------------------------------------------------------------ back from a match

        /// <summary>lobby_friends.gd on_lobby_ready's room part: back from a match that a custom room started (`resumed`:
        /// cloud.room_resume() brought the room back: its host opens it with the same ID, a player asks to be let in again and waits
        /// for the host), the same room's page (_back_to_room).</summary>
        public static void LobbyReady(Lobby l, bool resumed)
        {
            if (l != null && resumed)
                BackToRoom(l);
        }

        /// <summary>lobby_friends.gd _back_to_room: the room this phone came back to after its match: its page now (deferred), or
        /// once the popup in front of it (a notice about the match, the name editor of a first start) closes.</summary>
        static void BackToRoom(Lobby l)
        {
            if (l.Dialogs.Modal == null)
            {
                backDue = true;                 // (call_deferred: after the lobby's own first steps)
                return;
            }
            if (backWaits != null)
                backWaits.Dialogs.ModalClosed -= OnModalClosed;
            backWaits = l;
            l.Dialogs.ModalClosed += OnModalClosed;     // (CONNECT_ONE_SHOT | CONNECT_DEFERRED)
        }

        static void OnModalClosed()
        {
            if (backWaits != null)
                backWaits.Dialogs.ModalClosed -= OnModalClosed;
            backWaits = null;
            backDue = true;
        }

        /// <summary>lobby_friends.gd _back_to_room_now: the room's page when nothing is open over the lobby, the room is still there
        /// (hosted, or its join under way) and no match loads.</summary>
        static void BackToRoomNow(Lobby l)
        {
            IRoomsLink link = RoomsHooks.Link;
            if (link == null || l.Dialogs.Modal != null || l.Match != null)
                return;
            if (link.RoomCode.Length != 0 || (link.JoinState ?? "").Length != 0)
                Open(l, "room");
        }

        // ------------------------------------------------------------------------------------------------ the ticket, the lobby's exit

        /// <summary>RoomTickets.Ended (kind, the notice's text): the lobby's room screens, shown or not, give their START back.</summary>
        public static void TicketEnded(string kind, string why) => screen?.TicketEnded(kind);

        /// <summary>lobby_friends.gd on_lobby_exit, the screens' part: the lobby `l` left (its scene unloaded): its screen is let go.</summary>
        public static void Leave(Lobby l)
        {
            if (l != null && !ReferenceEquals(l, owner) && !ReferenceEquals(l, backWaits))
                return;
            if (backWaits != null)
                backWaits.Dialogs.ModalClosed -= OnModalClosed;
            backWaits = null;
            backDue = false;
            screen?.Drop();
            screen = null;
            screenLink = null;
            screenServer = null;
            owner = null;
        }

        /// <summary>Tests: no screen, nothing heard.</summary>
        public static void ResetForTests()
        {
            Leave(null);
            RoomTickets.Ended -= TicketEnded;
            refreshT = badgeT = 0.0;
        }
    }
}
