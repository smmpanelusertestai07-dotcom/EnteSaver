// matchmake lane: Assets/WolfArena/Scripts/UI/Screens/Search/LobbyOnline.cs, assembly WolfArena.UI.
// lobby.gd's search side on the match server (design/MATCH_SERVER.txt): START's online routes (quick, duel, duel_invite,
// team_search) and what the lobby asks of the searches every frame (search_kind, cancel_search, _follow_search's time,
// line and PLAYERS n/N, duel_waiting), with LobbyTeam's group answers (players, is_member, leader_name) and
// in_room_now. The searches are Game/Online/Searches.cs's (QuickSearch: net_match.gd; TeamSearch: cloud.gd
// group_start for a player in no group); a seat loads the match as LobbyFriends._on_net_session did (Searches.Hand, the
// TeamArenaNet scene plays it). ulane/lobby draws the search tab (its SearchTab, Lobby.FollowSearch) from these answers.
// TODO(lobby): at the merge LobbyOnline implements ILobbyOnline (ulane/lobby's LobbyHooks.cs) and App/MatchmakeHooks.cs
// sets LobbyHooks.Online: ILobbyOnline.Start(Lobby, ...) and CodeRow(Lobby, ...) call these with the lobby as an
// ISearchLobby (its Dialogs, StartButton.Disabled, LoadMatch, CloseLayers, UpdateStartGate, OpenFriends).
// STEP 2 (matchmake): a group's START and DUEL, a custom room's START (the tickets of RoomsHooks.TicketStart).
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// What the search side asks of the lobby (lobby.gd's dialogs, start_btn, load_match, update_start_gate and
    /// _open_friends). TODO(lobby): ulane/lobby's Lobby answers it at the merge (LobbyDialogs as IPopupFrame, or
    /// CoinsFrame.For(lobby)).
    public interface ISearchLobby
    {
        /// The lobby's element (its leaving ends a search still running: NetMatch's _exit_tree).
        VisualElement Root { get; }

        /// lobby.dialogs: the lobby's popups (notices, UPDATE NEEDED, the DUO / SQUAD popup).
        IPopupFrame Dialogs { get; }

        /// start_btn.disabled: a match is loading.
        bool StartDisabled { get; }

        /// load_match with Game.team_match set: false the match on this phone (Game.online false), true an online one as
        /// LobbyFriends._on_net_session loads it (every window on the lobby closed first: close_layers; Game.online).
        void LoadMatch(bool online);

        /// update_start_gate: START, or the MATCHING... plate while a search or a DUEL waits.
        void UpdateStartGate();

        /// _open_friends(kind) / social.open("friends") ("social": the social panel's friends).
        void OpenFriends(string kind);
    }

    /// lobby.gd's search side (the file's head). One for the app (App/MatchmakeHooks.cs; its Process in App's Pump), the
    /// lobby it serves the one START came from.
    public sealed class LobbyOnline
    {
        public const string DUEL_TITLE = "DUEL";
        /// duel_waiting's notice.
        public const string DUEL_NOT_TAKEN = "%s did not take the duel: it did not start.";
        /// cloud.gd group_start's and group_duel's refusals.
        public const string ONLY_LEADER = "ONLY THE LEADER CAN START";
        public const string GROUP_NO_1V1 = "A GROUP CANNOT PLAY 1 VS 1: EXIT GROUP OR PICK DUO / SQUAD";
        public const string DUEL_NEEDS_TWO = "A DUEL NEEDS A GROUP OF TWO";
        public const string OFFLINE = "OFFLINE: THE MATCH NEEDS THE INTERNET";
        /// start_group's notice when FILL EMPTY PLACES is off and the team needs players.
        public const string FILL_OFF = "FILL EMPTY PLACES is off: no other players join your team, so only a whole team starts (%d players in %s). Invite more players, or tick FILL EMPTY PLACES in the TEAM box (the team icon on the mode card).";
        /// The match_found sound of the search tab's _on_found (the seat handed over to the match).
        public const double FOUND_DB = -2.0;

        static readonly GDict NoGroup = new GDict();

        readonly Func<MatchSearch> newSearch;
        readonly Func<Cloud> cloudOf;
        readonly EventCallback<DetachFromPanelEvent> onDetach;
        readonly Action<QuickSearch> onQuickFound, onQuickFailed;
        readonly Action<TeamSearch> onTeamFound, onTeamFailed;
        readonly Action<TeamMatchPopup> onPopupFound;
        QuickSearch quick;
        TeamSearch team;
        TeamMatchPopup teamMatch;
        ISearchLobby lobby;
        bool lobbyInPanel;
        string duelWith = "";

        /// `newSearch`: a search through the game's ServerApi (null without one: START says NOT AVAILABLE RIGHT NOW);
        /// `cloud`: the Cloud (Game.cloud: the registered one, null before it is made: no group).
        public LobbyOnline(Func<MatchSearch> newSearch = null, Func<Cloud> cloud = null)
        {
            this.newSearch = newSearch ?? ServerSearch;
            cloudOf = cloud ?? RegisteredCloud;
            onDetach = OnDetach;
            onQuickFound = q => OnFound(q.Search);
            onQuickFailed = q => OnFailed(q.Search, QuickSearch.TITLE);
            onTeamFound = t => OnFound(t.Search);
            onTeamFailed = t => OnFailed(t.Search, TeamTitle(t.Size));
            onPopupFound = p => OnFound(p.Bots.Search);
        }

        static MatchSearch ServerSearch() => Services.TryGet(out ServerApi api) ? new MatchSearch(api) : null;

        static Cloud RegisteredCloud() => Services.TryGet(out Cloud c) ? c : null;

        static GameState Game => Services.TryGet(out GameState g) ? g : null;

        /// The QUICK MATCH search (null before the first START, and after its seat went to the match).
        public QuickSearch Quick => quick;

        /// The DUO / SQUAD search of a player in no group (null before the first).
        public TeamSearch Team => team;

        /// net_team_match.gd's popup (null until OpenTeamMatch).
        public TeamMatchPopup TeamMatch => teamMatch;

        /// The lobby START last came from (null: none, or it went).
        public ISearchLobby CurrentLobby => lobby;

        // ------------------------------------------------------------------------------------- START

        /// START on an online route ("quick" QUICK MATCH, "duel" the group's DUEL, "duel_invite" the friends to invite,
        /// "team_search" DUO / SQUAD with `size` its team size; UPDATE NEEDED already checked by the lobby): "" when
        /// the search or the match goes on (or the route showed its own popup), else the notice's text (the lobby shows
        /// it under its title: DUEL, LONE WOLF SOLO / DUO / SQUAD).
        public string Start(ISearchLobby lobby, string route, int size)
        {
            Attach(lobby);
            switch (route)
            {
                case "quick":
                    return StartQuick();
                case "duel":
                    return StartDuel();
                case "duel_invite":
                    InviteForDuel();
                    return "";
                case "team_search":
                    return StartGroup(size);
                default:
                    return "";
            }
        }

        /// _start's "quick": Game.team_match = {}, NetMatch.open (its own notice under QUICK MATCH when DUEL CHALLENGES
        /// FROM is NOBODY).
        string StartQuick()
        {
            var game = Game;
            if (game != null)
                game.TeamMatch = new GDict();
            if (quick == null)
            {
                MatchSearch s = newSearch();
                if (s == null)
                    return ServerApi.CLOSED_TEXT;
                quick = new QuickSearch(s);
                quick.Found += onQuickFound;
                quick.Failed += onQuickFailed;
            }
            string why = quick.Start(game);
            if (why.Length != 0)
                lobby?.Dialogs?.Notice(QuickSearch.TITLE, why);
            return "";
        }

        /// start_group(size): LONE WOLF DUO / SQUAD of the leader or a solo (FILL EMPTY PLACES off and places to fill:
        /// the notice instead).
        string StartGroup(int size)
        {
            var game = Game;
            if (game != null)
                game.TeamMatch = new GDict();
            Cloud c = cloudOf();
            int n = InGroup(c) ? Members(c).Count : 1;
            if (game != null && !GV.Truthy(game.Settings.Get("team_fill", true)) && FillNeeded(size, n) && !InRoom())
                return GStr.Format(FILL_OFF, NetGroup.PerTeam(size), TypeWord(size));
            return GroupStart(game, c, size);
        }

        /// cloud.gd group_start(size): "" when it goes, else the notice's text. A solo's 1 VS 1 is QUICK MATCH: "" and
        /// nothing started.
        string GroupStart(GameState game, Cloud c, int size)
        {
            if (c != null && c.InRoom())
                return ServerApi.CLOSED_TEXT;           // TODO(matchmake STEP 2): room_start, the custom room's ticket
            if (!IsLeader(c))
                return ONLY_LEADER;
            if (size == 1)
                return InGroup(c) ? GROUP_NO_1V1 : "";
            if (size != 2 && size != 4)
                return TeamSearch.PICK_TEXT;
            bool starting = c != null && (c.InSession || c.SessionMulti);
            if (starting)
                return TeamSearch.STARTING_TEXT;
            if (InGroup(c))
                return ServerApi.CLOSED_TEXT;           // TODO(matchmake STEP 2): the group's own match or search (_group_tick)
            if (team == null)
            {
                MatchSearch s = newSearch();
                if (s == null)
                    return ServerApi.CLOSED_TEXT;
                team = new TeamSearch(s);
                team.Seated += onTeamFound;
                team.Failed += onTeamFailed;
            }
            team.Stop();                                // (_search_begin: a search running starts again)
            return team.Start(game, size, starting);
        }

        /// fill_needed: whether START in DUO / SQUAD with a group of `groupN` needs players from outside the group in its
        /// own team (a DUO group of 4 plays 2 VS 2 among itself).
        public static bool FillNeeded(int size, int groupN) => !(size == 2 && groupN == 4) && groupN < NetGroup.PerTeam(size);

        /// start_duel: the group of two's DUEL (cloud.gd group_duel); the MATCHING... plate while it waits.
        string StartDuel()
        {
            var game = Game;
            if (game != null)
                game.TeamMatch = new GDict();
            Cloud c = cloudOf();
            string why = GroupDuel(c);
            if (why.Length != 0)
                return why;
            duelWith = c != null ? c.WaitingFor() : "";
            lobby?.UpdateStartGate();
            return "";
        }

        /// cloud.gd group_duel's refusals; the duel itself is STEP 2's (a custom room's ticket, code "new").
        string GroupDuel(Cloud c)
        {
            if (c == null || !c.InGroup() || Members(c).Count != 2 || c.InRoom())
                return DUEL_NEEDS_TWO;
            if (!string.Equals(GV.Str(c.Group.Get("leader", "")), c.MyId, StringComparison.Ordinal))
                return ONLY_LEADER;
            if (c.InSession || c.SessionMulti || c.WaitingForId().Length != 0)
                return TeamSearch.STARTING_TEXT;
            if (!string.Equals(c.Status, "online", StringComparison.Ordinal))
                return OFFLINE;
            return ServerApi.CLOSED_TEXT;               // TODO(matchmake STEP 2): the duel's ticket (RoomsHooks.TicketStart)
        }

        /// invite_for_duel: the social panel's friends (online teams on, not in a room; else FRIENDS).
        void InviteForDuel() => lobby?.OpenFriends(GameState.TEAMS_ONLINE && !InRoom() ? "social" : "friends");

        /// duel_waiting: true while the leader's DUEL waits for the member's phone or its match is starting; once it ended
        /// otherwise, false and a notice (unless another popup is up or a match loads).
        public bool DuelWaiting()
        {
            if (duelWith.Length == 0)
                return false;
            Cloud c = cloudOf();
            if (c != null && (c.InSession || c.WaitingForId().Length != 0))
                return true;
            string who = duelWith;
            duelWith = "";
            if (lobby != null && !lobby.StartDisabled && lobby.Dialogs != null && lobby.Dialogs.Modal == null)
                lobby.Dialogs.Notice(DUEL_TITLE, GStr.Format(DUEL_NOT_TAKEN, who));
            return false;
        }

        /// net_team_match.gd TeamMatch.open(lobby, size): the DUO / SQUAD popup whose search fills with bots after
        /// FillS. Not a START route on the Godot game's main (start_group searches real players only: design/GROUPS.txt
        /// 1); kept for the owner's choice.
        public TeamMatchPopup OpenTeamMatch(ISearchLobby lobby, int size)
        {
            Attach(lobby);
            if (teamMatch == null)
            {
                MatchSearch s = newSearch();
                if (s == null)
                {
                    lobby?.Dialogs?.Notice(GStr.Format("%s MATCH", BotFill.Word(size)), ServerApi.CLOSED_TEXT);
                    return null;
                }
                teamMatch = new TeamMatchPopup(s);
                teamMatch.Found += onPopupFound;
            }
            teamMatch.Open(lobby, Game, size);
            return teamMatch;
        }

        // ------------------------------------------------------------------------------------- the search tab's answers

        /// search_kind: "quick" (QUICK MATCH searching), "group" (a DUO / SQUAD search), "" nothing.
        public string SearchKind()
        {
            if (quick != null && quick.Searching)
                return "quick";
            if (team != null && team.Searching)
            {
                Cloud c = cloudOf();
                if (c == null || (!c.InSession && !c.SessionMulti))
                    return "group";
            }
            return "";
        }

        /// cancel_search: the search tab's X and Android back (a member's search is the leader's).
        public void CancelSearch()
        {
            switch (SearchKind())
            {
                case "quick":
                    quick.Cancel();
                    break;
                case "group":
                    if (!IsMember())
                        team.Stop();                    // (friends.cancel_search: Cloud.group_search_stop)
                    break;
            }
        }

        /// The search tab's time: QUICK MATCH's seconds (NetMatch.elapsed); -1 for a group search (the tab counts).
        public double SearchElapsed() => quick != null && quick.Searching ? quick.Elapsed : -1.0;

        /// The search tab's line: NetMatch.status_line for QUICK MATCH, CONNECTING... for a group search before the
        /// match server answers it; "" the tab's own.
        public string SearchStatus()
        {
            switch (SearchKind())
            {
                case "quick":
                    return quick.StatusLine();
                case "group":
                    return Searches.Connecting(team.Search) ? QuickSearch.CONNECTING : "";
                default:
                    return "";
            }
        }

        /// The search tab's PLAYERS n/N (Cloud.search_found / search_needed): 0, 0 but for a group search.
        public void SearchPlayers(out int found, out int needed)
        {
            bool group = string.Equals(SearchKind(), "group", StringComparison.Ordinal);
            found = group ? (int)team.Found : 0;
            needed = group ? (int)team.Needed : 0;
        }

        // ------------------------------------------------------------------------------------- the group (LobbyTeam)

        /// LobbyTeam.group(): Cloud.group ({} in none: not to be changed).
        public GDict Group()
        {
            Cloud c = cloudOf();
            return c != null ? c.Group : NoGroup;
        }

        /// Cloud.set_group_mode(mode, size, duel). TODO(social): the group's mode goes to the members with the social
        /// lane's groups (Cloud.Groups.cs).
        public void SetGroupMode(string mode, int size, bool duel)
        {
        }

        /// LobbyTeam.players(): the group's players (0 in none).
        public int GroupPlayers()
        {
            Cloud c = cloudOf();
            return c != null && c.Group.Get("members") is List<object> m ? m.Count : 0;
        }

        /// LobbyTeam.is_member(): in a group led by another player.
        public bool IsMember()
        {
            Cloud c = cloudOf();
            return InGroup(c) && !IsLeader(c);
        }

        /// LobbyTeam.leader_name(group_members()): the leader's name ("" none).
        public string LeaderName()
        {
            Cloud c = cloudOf();
            if (c == null || c.Group.IsEmpty())
                return "";
            string leader = GV.Str(c.Group.Get("leader", ""));
            foreach (object o in Members(c))
                if (o is GDict m && string.Equals(GV.Str(m.Get("id", "")), leader, StringComparison.Ordinal))
                    return GV.Str(m.Get("name", "PLAYER"));
            return "";
        }

        /// lobby.gd in_room_now: hosting a CUSTOM ROOM or sitting in one.
        public bool InRoom()
        {
            Cloud c = cloudOf();
            return c != null && (c.InRoom() || c.RoomCode.Length != 0);
        }

        /// Cloud.code_open(). TODO(social): the group code (Cloud.GroupCode.cs).
        public bool CodeOpen() => false;

        /// Cloud.set_code_join(on). TODO(social): the group code (Cloud.GroupCode.cs).
        public void SetCodeJoin(bool on)
        {
        }

        /// The TEAM box's code row (LobbyTeam.code_row / code_note). TODO(social): none until the group code.
        public VisualElement CodeRow(ISearchLobby lobby, bool member) => null;

        // ------------------------------------------------------------------------------------- every frame

        /// Every frame (App's Pump): the searches' asks (NetMatch._process: a QUICK MATCH stops when a match started
        /// another way or the player joined a group), the DUO / SQUAD popup; the lobby gone, a search still running
        /// stops. Allocates nothing.
        public void Process(double delta)
        {
            if (lobby != null && lobby.Root != null)
            {
                if (lobby.Root.panel != null)
                    lobbyInPanel = true;
                else if (lobbyInPanel)
                    LobbyGone();
            }
            if (quick != null && quick.Searching)
            {
                Cloud c = cloudOf();
                if (c != null && (c.InSession || c.InGroup()))
                    quick.Stop();
                else
                    quick.Process(delta);
            }
            if (team != null && team.Searching)
                team.Process(delta);
            if (teamMatch != null)
                teamMatch.Process(delta);
        }

        /// The lobby went (NetMatch's and TeamMatch's _exit_tree): a search still running stops; a seat already handed to
        /// the match stays.
        public void LobbyGone()
        {
            quick?.ExitTree();
            if (team != null && team.Searching)
                team.Stop();
            teamMatch?.ExitTree();
            if (lobby?.Root != null)
                lobby.Root.UnregisterCallback(onDetach);
            lobby = null;
            lobbyInPanel = false;
        }

        // ------------------------------------------------------------------------------------- a search's end

        /// LobbyFriends._on_net_session for the match server's seat: a match loading already gives the seat back
        /// ({leave: true}); else the online team match (Searches.SeatMatch), the seat handed to the TeamArenaNet scene,
        /// match_found, every window closed and the match card.
        void OnFound(MatchSearch s)
        {
            ISearchLobby l = lobby;
            if (l == null || l.StartDisabled)
            {
                s.Leave();
                return;
            }
            var game = Game;
            if (game != null)
            {
                game.TeamMatch = Searches.SeatMatch(s.Seat);
                game.RoomRules = new GDict();           // (Game.room_rules: a quick match's are none)
            }
            Searches.Hand(s);
            Forget(s);
            UiKit.Play("match_found", FOUND_DB);
            l.LoadMatch(true);
        }

        /// A search that ended without a seat: an old version UPDATE NEEDED (lobby_coins.gd update_panel), a ban the
        /// notice saying until when, the rest why (new texts: the Godot game had no match server).
        void OnFailed(MatchSearch s, string title)
        {
            ISearchLobby l = lobby;
            if (l == null || l.Dialogs == null || l.StartDisabled)
                return;
            if (string.Equals(s.Err, "version", StringComparison.Ordinal))
            {
                CoinsPage.UpdatePanel(l.Dialogs);
                return;
            }
            l.Dialogs.Notice(title, string.Equals(s.Err, "banned", StringComparison.Ordinal) ? Searches.BannedText(s.BanUntil) : Searches.FailText(s.Err));
        }

        // the search whose seat went to the match is the match's now: the next START makes a new one
        void Forget(MatchSearch s)
        {
            if (quick != null && quick.Search == s)
            {
                quick.Found -= onQuickFound;
                quick.Failed -= onQuickFailed;
                quick = null;
            }
            if (team != null && team.Search == s)
            {
                team.Seated -= onTeamFound;
                team.Failed -= onTeamFailed;
                team = null;
            }
            if (teamMatch != null && teamMatch.Bots.Search == s)
            {
                teamMatch.Found -= onPopupFound;
                teamMatch = null;
            }
        }

        // ------------------------------------------------------------------------------------- helpers

        void Attach(ISearchLobby l)
        {
            if (ReferenceEquals(lobby, l) || l == null)
                return;
            if (lobby?.Root != null)
                lobby.Root.UnregisterCallback(onDetach);
            lobby = l;
            lobbyInPanel = l.Root != null && l.Root.panel != null;
            l.Root?.RegisterCallback(onDetach);
        }

        void OnDetach(DetachFromPanelEvent e)
        {
            if (lobby != null && e.target == lobby.Root)
                LobbyGone();
        }

        /// The notices' title of a DUO / SQUAD search: LONE WOLF DUO / SQUAD.
        public static string TeamTitle(int size) => GStr.Format("LONE WOLF %s", TypeWord(size));

        // LobbyDialogs.type_name(Game.SIZE_TYPES.get(size, "duo"))
        static string TypeWord(int size)
        {
            string t = GameState.SIZE_TYPES.TryGetValue(size, out string s) ? s : "duo";
            return GameState.TEAM_TYPE_NAMES.TryGetValue(t, out string w) ? w : "SOLO";
        }

        static readonly List<object> NoMembers = new List<object>();

        static List<object> Members(Cloud c) => c != null && c.Group.Get("members") is List<object> m ? m : NoMembers;

        static bool InGroup(Cloud c) => c != null && c.InGroup();

        // cloud.gd is_group_leader: the group's leader, or a player in no group (a solo leads itself)
        static bool IsLeader(Cloud c) =>
            c == null || c.Group.IsEmpty() || string.Equals(GV.Str(c.Group.Get("leader", "")), c.MyId, StringComparison.Ordinal);

        /// Tests: the lobby forgotten, the searches' state left as it is.
        public void ResetLobbyForTests()
        {
            lobby = null;
            lobbyInPanel = false;
        }
    }
}
