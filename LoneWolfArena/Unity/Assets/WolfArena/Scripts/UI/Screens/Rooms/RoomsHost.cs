// The lobby's CUSTOM ROOM pages: the real room screens (RoomsScreen) behind CUSTOM ROOM, the room tab and SELECT MODE, ported from
// scripts/lobby_friends.gd's open (its "rooms" and "room" part), process (the open page followed, _update_rooms_badge), on_lobby_ready's
// room part (_back_to_room, _back_to_room_now), join_invite and _on_room_changed's notice (a room this phone was put out of, said over
// the lobby: _connect_net's room_changed, heard for the lobby's life). One RoomsScreen per lobby (its filters, the create form's draft
// and the page it is on kept while the lobby lives, as LobbyFriends keeps them), shown as the lobby's page (LobbyDialogs.Host: its X
// and Android back are the screen's own) over RoomsHooks.Link (the relay's rooms: social's SocialRooms.Link over the game's Cloud) and
// RoomsHooks.Server (the game's server: ServerRoomsAdapter). App/RoomsIntegration.cs makes the two, sets LobbyHooks.OpenRooms to
// Open and runs Process on the lobby in view every frame. Without the two the stand-in page stays (LobbyHooks.StubPage).
using System;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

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
        static Lobby heardBy;           // _connect_net: the lobby that hears this phone's room (room_changed) while it lives
        static Lobby roomsKindOn;       // lobby_friends.gd _net_kind in ["room", "rooms"]: the lobby whose last LobbyFriends page was CUSTOM ROOM's
        static Lobby modesBehind;       // the lobby whose CUSTOM ROOM was opened from SELECT MODE: its X and back lead there again
        static Lobby seenOnPanel;       // the lobby Process last saw on its panel (lobby.is_inside_tree(): LobbyUp)
        static IRoomsLink heard;        // ... on this relay side (RoomsHooks.Link: one made later is heard from then on)
        static IRoomsServer heardServer;    // ... and the game's server (RoomsHooks.Server): out of a paid room (IRoomsServer.PutOut)
        static readonly Action RoomChangedOnLobby = OnRoomChanged;
        static readonly Action<string, string> PutOutOnLobby = OnPutOut;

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
            VisualElement from = l?.Dialogs.Modal;
            modesBehind = from != null && UiLayout.HasMeta(from, "mode_page") ? l : null;
            OpenAgain(l, kind);
        }

        /// <summary>Open for a page that comes again after a question or a notice in its place: where its X leads stays as it was.</summary>
        public static void OpenAgain(Lobby l, string kind)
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
            Listen(l);                          // (the lobby hears the room before its screen does: the notice is the lobby's)
            bool list = !string.Equals(kind, "room", StringComparison.Ordinal);
            string join = link.JoinState ?? "";
            if (list && server.UpdateNeeded() && link.RoomCode.Length == 0 && join.Length == 0)
            {
                LobbyWallets.UpdatePanel(l);
                return;
            }
            roomsKindOn = l;                    // (_net_kind = kind: "rooms" or "room")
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
            if (!list && link.RoomWasPaid() && Inside(link))
            {
                link.RoomWasPaidSaid();         // (not in Godot: BACK TO ROOM after a paid match, once, on each phone: the room is free now)
                s.Notice(RoomTexts.PAID_OVER_TITLE, RoomTexts.PAID_OVER_TEXT);
            }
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

        /// <summary>The page's surroundings on a lobby: its X closes the page; the ENTRY FEE question, ARE YOU 18 OR OLDER?, NOT ENOUGH
        /// COINS and NOT AVAILABLE RIGHT NOW are the coins lane's, in the lobby's own frame (LobbyDialogs: one popup stack, Godot's lobby.dialogs)
        /// in the page's place, and their way back opens the page again as lobby_friends.gd open does (Shown, Reopen: Open); UPDATE
        /// NEEDED over the lobby, the player's name (Game.profile.name) and the phone's clipboard.</summary>
        public static RoomsEnv EnvFor(Lobby l)
        {
            var env = new RoomsEnv
            {
                Close = () =>
                {
                    if (screen != null && l.Dialogs.Modal != null && screen.parent == l.Dialogs.Modal)
                        l.Dialogs.CloseModal();
                },
                GoBack = () =>
                {
                    if (screen == null || l.Dialogs.Modal == null || screen.parent != l.Dialogs.Modal)
                        return;
                    if (ReferenceEquals(modesBehind, l))
                        l.Dialogs.BackToModes();
                    else
                        l.Dialogs.CloseModal();
                },
                Shown = () => screen != null && ReferenceEquals(owner, l) && l.Dialogs.Modal != null && screen.parent == l.Dialogs.Modal,
                Reopen = which => OpenAgain(l, which),
                Alive = () => LobbyUp(l),
                ConfirmFee = (pc, ok, cancel) => CoinsPopups.ConfirmFee(l.Dialogs, pc, ok, cancel),
                NotEnough = (need, back) => CoinsPopups.NotEnough(l.Dialogs, need, back),
                ClosedNotice = back => CoinsPage.ClosedNotice(l.Dialogs, "paid", back),
                AskAdult = (yes, no) =>
                {
                    CoinsAdult.Ask(l.Dialogs, "paid", yes, no);
                    if (l.Dialogs.Modal != null)
                        UiLayout.SetMeta(l.Dialogs.Modal, "rooms_live", true);      // (the list behind it stays live, as behind the ENTRY FEE)
                },
                Notice = (title, text) => l.Dialogs.Notice(title, text),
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

        /// <summary>lobby_friends.gd's is_instance_valid(lobby) and lobby.is_inside_tree() for the screens of the lobby `l`
        /// (RoomsEnv.Alive): they are still that lobby's (Leave: on_lobby_exit, which App's step runs the frame after the lobby
        /// left its panel) and the lobby has not left the panel Process saw it on.</summary>
        public static bool LobbyUp(Lobby l) => l != null && ReferenceEquals(owner, l) && !(ReferenceEquals(seenOnPanel, l) && l.panel == null);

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
            Listen(l);
            if (l.panel != null && !ReferenceEquals(seenOnPanel, l))
                seenOnPanel = l;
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
            if (l == null)
                return;
            Listen(l);                          // (_connect_net: the room heard while this lobby lives)
            if (resumed)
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

        // ------------------------------------------------------------------------------------------------ out of a room

        /// <summary>lobby_friends.gd open(kind) for a page that is not CUSTOM ROOM's (FRIENDS, PLAYERS, PLAY WITHOUT INTERNET: Lobby.
        /// OpenFriends): _net_kind is that page's now, so a room's notice there no longer leads to the rooms list (OnRoomChanged).</summary>
        public static void OtherPage(Lobby l)
        {
            if (l != null && ReferenceEquals(roomsKindOn, l))
                roomsKindOn = null;
        }

        /// <summary>Whether lobby_friends.gd's _net_kind is "rooms" or "room" on the lobby `l` (tests).</summary>
        public static bool RoomsKindOn(Lobby l) => l != null && ReferenceEquals(roomsKindOn, l);

        /// <summary>lobby_friends.gd _connect_net's room_changed for the lobby `l` (its LobbyReady, CUSTOM ROOM, then every frame):
        /// the relay side heard is RoomsHooks.Link of now (one made later, when CUSTOM ROOM first opens, is heard from then on).
        /// Allocates nothing while the lobby and the link stay the same.</summary>
        static void Listen(Lobby l)
        {
            IRoomsLink link = RoomsHooks.Link;
            IRoomsServer server = RoomsHooks.Server;
            if (ReferenceEquals(heardBy, l) && ReferenceEquals(heard, link) && ReferenceEquals(heardServer, server))
                return;
            Unlisten();
            heardBy = l;
            heard = link;
            heardServer = server;
            if (link != null)
                link.RoomChanged += RoomChangedOnLobby;
            if (server != null)
                server.PutOut += PutOutOnLobby;
        }

        /// <summary>_disconnect_net: nothing heard any more (the lobby left).</summary>
        static void Unlisten()
        {
            if (heard != null)
                heard.RoomChanged -= RoomChangedOnLobby;
            if (heardServer != null)
                heardServer.PutOut -= PutOutOnLobby;
            heard = null;
            heardServer = null;
            heardBy = null;
        }

        /// <summary>The lobby that hears the room now (tests).</summary>
        public static Lobby HeardBy => heardBy;

        /// <summary>
        /// lobby_friends.gd _on_room_changed, its notice: out of a room (KICK, its host closed it, its host gone: Cloud.room_notice)
        /// the lobby says why once, in a notice titled CUSTOM ROOM over whatever is open (Cloud.room_notice cleared), unless a
        /// match loads (_match_loading: the notice waits for the next room_changed, as in Godot); on_rooms (the lobby's last
        /// LobbyFriends page was CUSTOM ROOM's: _net_kind in ["room", "rooms"], and what is open over the lobby carries the meta
        /// rooms_live: the room screens, the ENTRY FEE question in their place, SELECT MODE), the notice's OK and back lead to
        /// the list of rooms. The page's own part (the room's page built again or followed, the list refreshed) is the screens'
        /// (RoomsScreen.OnRoomChanged), which leave the notice here.
        /// </summary>
        static void OnRoomChanged()
        {
            Lobby l = heardBy;
            IRoomsLink link = heard;
            if (l == null || link == null)
                return;
            string why = link.RoomNotice ?? "";
            if (why.Length == 0 || l.Match != null)
                return;
            link.RoomNotice = "";
            why = OutOfPaid(why);
            VisualElement m = l.Dialogs.Modal;
            bool onRooms = ReferenceEquals(roomsKindOn, l) && m != null && UiLayout.HasMeta(m, "rooms_live");
            l.Dialogs.Notice("CUSTOM ROOM", why);
            if (!onRooms)
                return;
            // (out of the room while its page was open: OK and back lead to the list of rooms)
            VisualElement n = l.Dialogs.Modal;
            UiLayout.SetMeta(n, "rooms_live", true);
            l.Dialogs.OnBack = () => OpenAgain(l, "rooms");
            if (n.Q<UiButton>("NoticeOk") is UiButton ok)
                ok.Pressed += () => OpenAgain(l, "rooms");
        }

        /// <summary>The notice of a way out of the room this phone's player paid for: after a KICK the fee is back too (the host's KICK and
        /// this phone's own /leave both give it back), and out of a room that closed, or whose host is gone, it comes back by itself
        /// (this phone's /leave). Not once its START came, which put the fee in the match. Every other notice as it is.</summary>
        static string OutOfPaid(string why)
        {
            string code = heardServer != null && !heardServer.PaidStartKnown() ? GV.Str(heardServer.Paid.Get("code", "")) : "";
            if (code == "" || why.IndexOf(code, StringComparison.Ordinal) < 0)
                return why;
            if (Cloud.SaysKicked(why, code))
                return GStr.Format(ServerApi.REMOVED_FMT, code);
            return GV.Str(heardServer.Paid.Get("role", "")) == "host" ? why : why + ". " + RoomTexts.FEE_BACK;
        }

        /// <summary>IRoomsServer.PutOut: the game's server has this phone's account out of its paid room (KICKed, or the room closed)
        /// and the relay's room does not know yet: this phone leaves that room, and the lobby says why as for any other way out
        /// (OnRoomChanged).</summary>
        static void OnPutOut(string code, string why)
        {
            IRoomsLink link = heard;
            if (link == null || heardBy == null)
                return;
            link.RoomNotice = why;
            if (link.RoomCode != "")
                link.CloseRoom();
            else if (link.JoiningCode() == code || link.GroupRoom() == code)
                link.LeaveJoin();
            OnRoomChanged();
        }

        // ------------------------------------------------------------------------------------------------ the ticket, the lobby's exit

        /// <summary>RoomTickets.Ended (kind, the notice's text): the lobby's room screens, shown or not, give their START back.</summary>
        public static void TicketEnded(string kind, string why) => screen?.TicketEnded(kind);

        /// <summary>lobby_friends.gd on_lobby_exit, the screens' part: the lobby `l` left (its scene unloaded): its screen is let go,
        /// and the room is no longer heard for it (_disconnect_net).</summary>
        public static void Leave(Lobby l)
        {
            if (l == null || ReferenceEquals(l, heardBy))
                Unlisten();
            if (l == null || ReferenceEquals(l, roomsKindOn))
                roomsKindOn = null;
            if (l == null || ReferenceEquals(l, modesBehind))
                modesBehind = null;
            if (l == null || ReferenceEquals(l, seenOnPanel))
                seenOnPanel = null;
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
