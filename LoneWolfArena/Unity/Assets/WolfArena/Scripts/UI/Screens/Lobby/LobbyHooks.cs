using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>
    /// The online lane's side of the lobby (scripts/lobby.gd's NetMatch, Cloud and LobbyTeam calls): what START does on
    /// an online route and what the lobby reads of the search and the group. Given to LobbyHooks.Online by the online
    /// lane; without one (this build) the lobby is a solo's, offline: no search, no group, no room, and an online
    /// START says so in a notice.
    /// </summary>
    public interface ILobbyOnline
    {
        /// <summary>
        /// START on an online route (LobbyRules.ONLINE_ROUTES: "quick" the QUICK MATCH search (NetMatch.open), "duel"
        /// the group's DUEL (start_duel: Cloud.group_duel), "duel_invite" the friends to invite (invite_for_duel),
        /// "team_search" the group's DUO / SQUAD (start_group: Cloud.group_start) with `size` its team size), after the
        /// lobby has checked UPDATE NEEDED and FILL EMPTY PLACES. The one hook the match tickets start from. Returns a
        /// notice's text when the server or the group said no ("" none: the search or the match goes on).
        /// </summary>
        string Start(Lobby lobby, string route, int size);

        /// <summary>lobby.gd search_kind: "quick" (the QUICK MATCH searching), "group" (a DUO / SQUAD search), "" none.</summary>
        string SearchKind();

        /// <summary>lobby.gd cancel_search: the search tab's X and Android back stop the search (a member's search is
        /// the leader's: no X on a member's tab).</summary>
        void CancelSearch();

        /// <summary>The search tab's time (lobby.gd _follow_search): the seconds searched (NetMatch.elapsed for the
        /// QUICK MATCH), or below 0 to let the tab count its frames from when the search began (a DUO / SQUAD search:
        /// search_tab.elapsed += delta).</summary>
        double SearchElapsed();

        /// <summary>The search tab's small line (SearchTab.set_status): NetMatch.status_line() for the QUICK MATCH,
        /// "CONNECTING..." for a group search while the Cloud is not online; "" the tab's own (LobbyRules.SEARCHING).</summary>
        string SearchStatus();

        /// <summary>The search tab's PLAYERS n/N (SearchTab.set_players): Cloud.search_found and search_needed for a DUO /
        /// SQUAD search; needed 0 (the QUICK MATCH) hides it.</summary>
        void SearchPlayers(out int found, out int needed);

        /// <summary>LobbyTeam.group(): Cloud.group ({} in none): "gid", "mode", "size", "duel" (the leader's choice the
        /// members follow: Lobby.OnGroupChanged).</summary>
        GDict Group();

        /// <summary>Cloud.set_group_mode(mode, size, duel): the leader's (or a new group's) mode and team type, so the
        /// members' mode cards follow (lobby_dialogs.gd _pick and the DUEL tick in a group, Lobby.OnGroupChanged). The
        /// online lane calls Lobby.OnGroupChanged when the group changed (Cloud.group_changed) and once when the lobby
        /// is up (lobby_friends.gd: a group from before this lobby).</summary>
        void SetGroupMode(string mode, int size, bool duel);

        /// <summary>LobbyTeam.players(): the group's players (0 or 1 for a solo).</summary>
        int GroupPlayers();

        /// <summary>LobbyTeam.is_member(): in a group led by another player (the leader's START, the leader's mode).</summary>
        bool IsMember();

        /// <summary>LobbyTeam.leader_name: the group's leader's name ("" none).</summary>
        string LeaderName();

        /// <summary>lobby.gd in_room_now: this phone hosts a CUSTOM ROOM or sits in one.</summary>
        bool InRoom();

        /// <summary>lobby.gd duel_waiting: the leader's DUEL challenge waits for the member's answer (MATCHING).</summary>
        bool DuelWaiting();

        /// <summary>Cloud.code_open(): the group's JOIN BY CODE is on (the TEAM box's GroupCodeSwitch).</summary>
        bool CodeOpen();

        /// <summary>Cloud.set_code_join(on): the leader's (or a solo's) JOIN BY CODE tick.</summary>
        void SetCodeJoin(bool on);

        /// <summary>The TEAM box's first row (LobbyTeam.code_row / code_note): the group code and COPY, a member's
        /// THE LEADER SHARES THE GROUP CODE, or null for none.</summary>
        VisualElement CodeRow(Lobby lobby, bool member);
    }

    /// <summary>
    /// The lobby's ways out to the pages other lanes build (the lobby lane keeps the lobby and its buttons): each hook
    /// null opens a small stand-in page (LobbyHooks.StubPage) so every button leads somewhere. The coins lane sets
    /// OpenCoins (lobby_coins.gd open_page), the online lane Online and OpenFriends (lobby_friends.gd open: FRIENDS,
    /// the CUSTOM ROOM list and a room's page, PLAY WITHOUT INTERNET), the profile and wardrobe lanes theirs.
    /// SETTINGS is the ui lane's SettingsPanel, opened by the lobby itself.
    /// </summary>
    public static class LobbyHooks
    {
        /// <summary>lobby_coins.gd open_page(lobby, focus): the COINS page ("win": its DIAMONDS side).</summary>
        public static Action<Lobby, string> OpenCoins;

        /// <summary>lobby_friends.gd open(kind): "friends" / "online" the ONLINE window, "rooms" the CUSTOM ROOM list,
        /// "room" the room's own page, "local" PLAY WITHOUT INTERNET; "social" the social panel's FRIENDS (lobby.gd
        /// invite_for_duel: social.open("friends"), whose "+" invites a friend into a group of two).</summary>
        public static Action<Lobby, string> OpenFriends;

        /// <summary>The CUSTOM ROOM pages ("rooms" the list, "room" the room's own page: the rooms screens, which the
        /// lobby can show as its page with LobbyDialogs.Host); before OpenFriends for those two kinds.</summary>
        public static Action<Lobby, string> OpenRooms;

        /// <summary>Back in the lobby (Lobby.Ready, where the team match left over is cleared): a match is over, e.g.
        /// the rooms' paid match's way of voting goes back to the phones' (RoomsHooks.EndMatch).</summary>
        public static Action<Lobby> BackInLobby;

        /// <summary>The next lobby opens with SETTINGS over it (Lobby.Ready, which takes it): the button editor's BACK leads to the page
        /// it was opened from, IN-MATCH's HUD, which SETTINGS opens on.</summary>
        public static bool SettingsNext;

        /// <summary>lobby_wardrobe.gd open: WARDROBE.</summary>
        public static Action<Lobby> OpenWardrobe;

        /// <summary>lobby_profile.gd open: PROFILE.</summary>
        public static Action<Lobby> OpenProfile;

        /// <summary>lobby.gd's `profile_ui.layer`: whether PROFILE is open over the lobby (Android back closes it before
        /// the wardrobe and the quit question: Lobby.GoBack). Set with CloseProfile by the social screens' integration.</summary>
        public static Func<Lobby, bool> ProfileOpen;

        /// <summary>lobby.gd's `profile_ui.close()` for Android back: PROFILE closes, the lobby comes back.</summary>
        public static Action<Lobby> CloseProfile;

        /// <summary>The help's content (how_to_play.gd HowToPlay.page() for "", mode_help.gd ModeHelp.new(m) for a
        /// mode), which the lobby puts in its HOW TO PLAY page or its mode's help popup.</summary>
        public static Func<string, VisualElement> HelpContent;

        /// <summary>PLAY's first match is the led first round for who has not played yet (Lobby.StartLesson, GameState.LessonDue): the
        /// app says so; the UI's own tests press PLAY without it.</summary>
        public static bool FirstLesson;

        /// <summary>The TODAY card stands under the player card (LobbyToday; Save/DayBoard.cs counts from then on): the app says so.</summary>
        public static bool Today;

        /// <summary>CUPS and ROOMS stand in one card under it (LobbyDoors): the app says so.</summary>
        public static bool Doors;

        /// <summary>A level's frame stands round a player's picture (LevelFrame): the app says so.</summary>
        public static bool LevelFrames;

        /// <summary>The online lane's lobby (null: offline, a solo with no group).</summary>
        public static ILobbyOnline Online;

        /// <summary>Whether MONSOON BAY looks for real players now (LobbyOnline.Bay.cs).</summary>
        public static bool BayOpen => Online is IBayOnline { BayOpen: true };

        /// <summary>lobby_coins.gd process (LobbyFriends.process, every frame): called every frame while the lobby is
        /// bare (Lobby.Bare: nothing open over it) with whether this phone is busy for an invite (Lobby.BusyForInvites).
        /// The coins lane says COINS RESTORED and the WELCOME BONUS from it: CoinsPopups.BareLobby(lobby, busy).</summary>
        public static Action<Lobby, bool> BareLobby;

        /// <summary>PillFx._on_full (deferred at the lobby's start, then on Server.full_changed): called on the lobby's
        /// first frame and when the server turned full (ServerApi.Full, followed with START's gate), only if the lobby
        /// is bare then (not later). The coins lane says SERVER IS FULL from it, once a run:
        /// CoinsPopups.FullNotice(lobby).</summary>
        public static Action<Lobby> ServerFull;

        /// <summary>lobby.gd _dress_stage at the lobby's start (Lobby.Ready, after the hero's play_lobby on the stage):
        /// the lobby's stage dresses for the outfit its hero wears (an outfit with an aura, lobby_aura.gd: the aura
        /// behind him and the podium's cyan). The wardrobe lane sets it (WardrobeHooks.Dress); null: the stage stays as
        /// it was built.</summary>
        public static Action<Lobby> WearAura;

        /// <summary>lobby_friends.gd open("local"): the page PLAY WITHOUT INTERNET over the lobby (the lan lane's page;
        /// App's LanHooks sets it). The social screens' SocialEnv.OpenOther("local") calls it; null: the stand-in page.</summary>
        public static Action<Lobby> OpenLocal;

        /// <summary>The page INBOX and SUPPORT (new in Unity, OWNER CHANGE 23 Dec) at one of its two tabs ("" the one with
        /// something unread): the envelope of the top bar and SETTINGS > ACCOUNT open it. App sets it (InboxPage.Open).</summary>
        public static Action<Lobby, string> OpenInbox;

        /// <summary>Tests: every hook back to none.</summary>
        public static void ResetForTests()
        {
            OpenCoins = null;
            OpenFriends = null;
            OpenRooms = null;
            BackInLobby = null;
            SettingsNext = false;
            OpenWardrobe = null;
            OpenProfile = null;
            ProfileOpen = null;
            CloseProfile = null;
            HelpContent = null;
            FirstLesson = false;
            Today = Doors = false;
            LobbyDoors.ResetForTests();
            LevelFrames = false;
            Online = null;
            BareLobby = null;
            ServerFull = null;
            WearAura = null;
            OpenLocal = null;
            OpenInbox = null;
            Lobby.ownPick = null;
            GunsPage.Tried = "";
        }

        /// <summary>The words of a stand-in page: what is not in this build yet.</summary>
        public const string STUB_TEXT = "NOT IN THIS BUILD YET";

        /// <summary>
        /// A stand-in for a page another lane builds: the lobby's full page (LobbyDialogs.OpenPage: the X box, the
        /// title, Android back closes it) with one line saying it is not in this build yet (node "StubNote"). Returns
        /// the page's modal.
        /// </summary>
        public static VisualElement StubPage(Lobby lobby, string title)
        {
            var page = lobby.Dialogs.OpenPage(title, false);
            page.body.Add(StubNote());
            return lobby.Dialogs.Modal;
        }

        /// <summary>The stand-in's line (node "StubNote").</summary>
        public static Label StubNote()
        {
            var note = UiKit.Label(STUB_TEXT, 24, UiKit.TEXT_DIM, "heavy");
            note.name = "StubNote";
            note.style.unityTextAlign = TextAnchor.MiddleCenter;
            note.style.flexGrow = 1f;
            return note;
        }
    }
}
