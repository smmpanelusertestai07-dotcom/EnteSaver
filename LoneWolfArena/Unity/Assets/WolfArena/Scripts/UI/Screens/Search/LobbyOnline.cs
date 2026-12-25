// matchmake lane: Assets/WolfArena/Scripts/UI/Screens/Search/LobbyOnline.cs, assembly WolfArena.UI.
// lobby.gd's search side on the match server (design/MATCH_SERVER.txt): START's online routes (quick, duel, duel_invite,
// team_search) and what the lobby asks of the searches every frame (search_kind, cancel_search, _follow_search's time,
// line and PLAYERS n/N, duel_waiting), with LobbyTeam's group answers (players, is_member, leader_name) and
// in_room_now. The searches are Game/Online/Searches.cs's (QuickSearch: net_match.gd; TeamSearch: cloud.gd
// group_start for a player in no group); a seat loads the match as LobbyFriends._on_net_session did (Searches.Hand, the
// TeamArenaNet scene plays it). ulane/lobby draws the search tab (its SearchTab, Lobby.FollowSearch) from these answers.
// A group (cloud.gd group_start, _search_begin, group_search_stop): the leader's START searches with the group's accounts
// (each member's phone asks with the same list while the leader's roster says it searches: Cloud.search_needed, as
// _on_groster sets it) or, both teams holding a player, plays the group's own match in a custom room; the group's DUEL
// too (RoomTickets.cs: the rooms, an accepted challenge, a custom room's START). The paid invites over a bare lobby are
// PaidInvitePopup.cs's. What the group hears of it goes as cloud.gd sends it (the social lane's Cloud: SetGroupMode, and
// SendGroupRoster / RaiseGroupChanged where _search_begin, _mm_tick, group_search_stop and _multi_reset send the roster
// and say group_changed); the TEAM box's code row and JOIN BY CODE are the social lane's GROUP CODE (Cloud.GroupCode /
// CodeOpen / SetCodeJoin, SocialHooks.CodeRow / CodeNote).
// LobbyOnline is the lobby's ILobbyOnline (LobbyOnline.Lobby.cs, unity/sp-start: App/MatchmakeHooks.cs sets
// LobbyHooks.Online): ILobbyOnline.Start(Lobby, ...) and CodeRow(Lobby, ...) call these with the lobby as an ISearchLobby
// (SearchLobby: its Dialogs, StartButton.Disabled, LoadMatch, UpdateStartGate, OpenFriends; the paid invites' lobby_bare
// only while the paid rooms show, W03), and each lobby shown is served (Serve: Attach) once its controls are built (a
// member's search, a room's START and a seat need the lobby that loads the match). WARM UP WITH A BOT, the QUICK MATCH
// that goes on behind a practice match, is LobbyOnline.WarmUp.cs's; MONSOON BAY against real players LobbyOnline.Bay.cs's.
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// What the search side asks of the lobby (lobby.gd's dialogs, start_btn, load_match, update_start_gate and
    /// _open_friends). The lobby's own answers are SearchLobby's (LobbyOnline.Lobby.cs).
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

        /// lobby_coins.gd lobby_bare: nothing open over the lobby (no popup or page, panel, window or TEAM box).
        bool Bare { get; }

        /// The same for WARM UP WITH A BOT, which has nothing to do with the paid rooms (Bare is never true while they are hidden).
        bool Uncovered { get; }

        /// The lobby's match card has asked for its scene: nothing more loads on this lobby.
        bool Leaving { get; }

        /// LobbyFriends.join_invite(card): an invite's JOIN (the PAID list, then that room's JOIN: RoomsFlow.JoinInvite).
        void JoinInvite(GDict card);

        /// LobbyNet.toast(lobby, text, caption, noop): a short line over the lobby.
        void Toast(string text, string caption);
    }

    /// lobby.gd's search side (the file's head). One for the app (App/MatchmakeHooks.cs; its Process in App's Pump), the
    /// lobby it serves the one START came from.
    public sealed partial class LobbyOnline
    {
        public const string DUEL_TITLE = "DUEL";
        /// duel_waiting's notice.
        public const string DUEL_NOT_TAKEN = "%s did not take the duel: it did not start.";
        /// cloud.gd group_start's and group_duel's refusals.
        public const string ONLY_LEADER = "Only the leader can start.";
        public const string GROUP_NO_1V1 = "A team cannot play 1 VS 1. Leave it, or pick DUO or SQUAD.";
        public const string DUEL_NEEDS_TWO = "DUEL IS FOR TWO";
        public const string OFFLINE = "You are offline. Turn on the internet and try again.";
        /// start_group's notice when FILL EMPTY PLACES is off and the team needs players.
        public const string FILL_OFF = "Only a whole team starts: %d players in %s. Invite more, or turn on FILL EMPTY PLACES.";
        /// The match_found sound of the search tab's _on_found (the seat handed over to the match).
        public const double FOUND_DB = -2.0;
        /// [sp-e2e] How long a member's phone goes on asking once its leader took the group's seat (the roster's
        /// "in_match"): the matchmaker seats a group whole, so its own seat comes with its next ask (wa-api's retry_ms).
        public const double SEAT_GRACE_S = 10.0;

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
        bool mate;                       // the team search is a member's, following its leader's
        bool mateEnded;                  // a member's search ended by itself (a seat, a refusal): not again this search
        bool teamOfGroup;                // the team search is the lobby group's (a leader's with its accounts, a member's)
        long foundSaid;                  // the leader's PLAYERS n written to Cloud.search_found last
        double seatWaitS;                // [sp-e2e] a member's asking since its leader took the group's seat (SEAT_GRACE_S)
        // what belongs to one lobby (lobby.gd's _duel_with, LobbyFriends' _match_loading): a new lobby starts without them
        string duelWith = "";
        bool matchLoading;               // this lobby is loading an online match: any other seat is given back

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

        /// The search of the last seat handed to a match (Searches.Hand) when that match is the lobby group's own: its
        /// DUO / SQUAD search with the group's accounts, its DUEL or its own match (RoomTickets: "duel", "group"); null
        /// when the last one handed was not (QUICK MATCH, a challenge, a solo's search, a room). PLAY AGAIN TOGETHER
        /// after a match is for the group's (unity/sp-start: App/MatchmakeHooks.cs GroupsMatch, OnlineRematch.Together),
        /// decided where the match came from, not by the group the player is in when the results show.
        public MatchSearch GroupSeat { get; private set; }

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
            newToPeople = Searches.NeverMetPeople(game);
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
            // (Cloud.in_room, not in_room_now: a code join still pending gets the notice)
            if (game != null && !GV.Truthy(game.Settings.Get("team_fill", true)) && FillNeeded(size, n) && !(c != null && c.InRoom()))
                return GStr.Format(FILL_OFF, NetGroup.PerTeam(size), TypeWord(size));
            return GroupStart(game, c, size);
        }

        /// cloud.gd group_start(size): "" when it goes, else the notice's text. A solo's 1 VS 1 is QUICK MATCH: "" and
        /// nothing started. In a room: room_start (the room's own START: RoomsHooks.Link; the lobby's START opens the
        /// room page there instead).
        string GroupStart(GameState game, Cloud c, int size)
        {
            if (c != null && c.InRoom())
                return RoomsHooks.Link != null ? RoomsHooks.Link.RoomStart() : RoomTickets.NOT_READY;
            if (!IsLeader(c))
                return ONLY_LEADER;
            if (size == 1)
                return InGroup(c) ? GROUP_NO_1V1 : "";
            if (size != 2 && size != 4)
                return TeamSearch.PICK_TEXT;
            bool starting = c != null && (c.InSession || c.SessionMulti) || RoomBusy();
            if (starting)
                return TeamSearch.STARTING_TEXT;
            if (!InGroup(c))
                return SearchBegin(game, c, size, null);
            string otherApp = OtherApp(c);              // [sp-e2e] a member of the Godot game never asks (LobbyOnline.Apps.cs)
            if (otherApp.Length != 0)
                return otherApp;
            if (GV.Int(c.Group.Get("size", (long)size)) != size)
                SetGroupMode(GV.Str(c.Group.Get("mode", "")), size, false);
            List<object> members = Members(c);
            string plan = NetGroup.Plan(members, size);
            if (plan == "search")
            {
                if (members.Count > NetGroup.PerTeam(size))
                    return GStr.Format(RoomTickets.TOO_MANY, size == 2 ? "DUO" : "SQUAD");
                return SearchBegin(game, c, size, GroupIds(c));
            }
            if (plan != "match")
                return plan;
            if (!Connected(c))
                return OFFLINE;
            return OwnRoom("group", null, MyTeam(c), members.Count, size, "");     // (_group_launch: the group's own match)
        }

        /// _search_begin: the search for the rest of the match (a solo, or a group whole: its accounts in `ids`), PLAYERS
        /// n/N in Cloud.search_found / search_needed and the group's status "searching", its roster sent at once (the
        /// members' search tabs follow), group_changed.
        string SearchBegin(GameState game, Cloud c, int size, List<string> ids)
        {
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
            string why = team.Start(game, size, false, ids);
            if (why.Length != 0)
                return why;
            teamOfGroup = ids != null && ids.Count > 1;
            if (c == null)
                return why;
            mate = false;
            c.SearchNeeded = team.Needed;
            c.SearchFound = team.Found;
            foundSaid = team.Found;
            if (!c.Group.IsEmpty())
            {
                c.Group["status"] = "searching";
                c.SendGroupRoster();
            }
            c.RaiseGroupChanged();
            return "";
        }

        /// group_search_stop: the search stops (a member's mate search too), PLAYERS n/N gone, the leader's group
        /// "idle" again.
        void StopTeam(Cloud c)
        {
            if (team != null && team.Searching)
                team.Stop();
            TeamEnded(c);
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
            string why = GroupDuel(game, c, out string other);
            if (why.Length != 0)
                return why;
            duelWith = other;
            lobby?.UpdateStartGate();
            return "";
        }

        /// cloud.gd group_duel: its refusals, then the duel in the leader's custom room ("new"; the other member joins
        /// team 1 with the code, which goes in the group's room: LobbyOnline.Codes.cs, Cloud.SendMatchCode).
        string GroupDuel(GameState game, Cloud c, out string otherName)
        {
            otherName = "";
            if (c == null || !c.InGroup() || Members(c).Count != 2 || c.InRoom())
                return DUEL_NEEDS_TWO;
            if (!string.Equals(GV.Str(c.Group.Get("leader", "")), c.MyId, StringComparison.Ordinal))
                return ONLY_LEADER;
            string otherApp = OtherApp(c);              // [sp-e2e] the other member plays the Godot game (LobbyOnline.Apps.cs)
            if (otherApp.Length != 0)
                return otherApp;
            if (c.InSession || c.SessionMulti || c.WaitingForId().Length != 0 || RoomBusy())
                return TeamSearch.STARTING_TEXT;
            if (!Connected(c))
                return OFFLINE;
            GDict other = null;
            foreach (object o in Members(c))
                if (o is GDict m && !string.Equals(m.Get("id") as string, c.MyId, StringComparison.Ordinal))
                    other = m;
            string oid = other != null ? other.Get("id") as string ?? "" : "";
            string name = other != null && other.Get("name") is string n ? n : RoomTickets.OTHER_PLAYER;
            if (game != null && game.IsBlocked(oid))
                return GStr.Format(RoomTickets.CANNOT_REACH, name);
            string why = OwnRoom("duel", null, 0, 2, 1, name);
            if (why.Length == 0)
                otherName = name;
            return why;
        }

        /// invite_for_duel: the social panel's friends (online teams on, not in a room; else FRIENDS).
        void InviteForDuel() => lobby?.OpenFriends(GameState.TEAMS_ONLINE && !InRoom() ? "social" : "friends");

        /// duel_waiting: true while the leader's DUEL waits for the member's phone or its match is starting; once it ended
        /// otherwise, false and a notice (unless another popup is up or a match loads).
        public bool DuelWaiting()
        {
            if (duelWith.Length == 0)
                return false;
            if (RoomBusy() && string.Equals(room.Kind, "duel", StringComparison.Ordinal))
                return true;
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
                teamMatch.UseGroup(cloudOf, size2 => GroupStart(Game, cloudOf(), size2), () => StopTeam(cloudOf()), MatchStarting);
            }
            teamMatch.Open(lobby, Game, size);
            return teamMatch;
        }

        // ------------------------------------------------------------------------------------- the search tab's answers

        /// search_kind: "quick" (QUICK MATCH searching, behind a warm-up too), "bay" (MONSOON BAY's), "group" (a DUO / SQUAD
        /// search: this phone's, or its leader's that the group's roster says runs: Cloud.search_needed), "" nothing.
        public string SearchKind()
        {
            if ((quick != null && quick.Searching) || Behind.Searching)
                return "quick";
            if (BaySearching)
                return "bay";
            Cloud c = cloudOf();
            if (c != null && (c.InSession || c.SessionMulti))
                return "";
            if ((team != null && team.Searching) || (c != null && c.SearchNeeded > 0))
                return "group";
            return "";
        }

        /// cancel_search: the search tab's X and Android back (a member's search is the leader's).
        public void CancelSearch()
        {
            switch (SearchKind())
            {
                case "quick":
                    Behind.Stop();                      // (a lobby that is not served yet: its plate shows already)
                    quick?.Cancel();
                    break;
                case "bay":
                    bay.Cancel();
                    break;
                case "group":
                    if (!IsMember())
                        StopTeam(cloudOf());            // (friends.cancel_search: Cloud.group_search_stop)
                    break;
            }
        }

        /// The search tab's time: QUICK MATCH's seconds (NetMatch.elapsed), MONSOON BAY's; -1 for a group search (the tab counts).
        public double SearchElapsed() =>
            quick != null && quick.Searching ? quick.Elapsed : Behind.Searching ? Behind.Elapsed : BaySearching ? bay.Elapsed : -1.0;

        /// The search tab's line: NetMatch.status_line for QUICK MATCH, CONNECTING... for another search before the
        /// match server answers it, then MONSOON BAY's name for its own; "" the tab's own.
        public string SearchStatus()
        {
            switch (SearchKind())
            {
                case "quick":
                    return quick != null ? quick.StatusLine() : "";
                case "bay":
                    return bay.StatusLine() is string line && line.Length != 0 ? line : BayTitle;
                case "group":
                    return team != null && team.Searching && Searches.Connecting(team.Search) ? QuickSearch.CONNECTING : "";
                default:
                    return "";
            }
        }

        /// The search tab's PLAYERS n/N (Cloud.search_found / search_needed; a search with no Cloud: its own), MONSOON BAY's n OF
        /// 20 once the match server counted: 0, 0 for a QUICK MATCH.
        public void SearchPlayers(out int found, out int needed)
        {
            found = needed = 0;
            string kind = SearchKind();
            if (string.Equals(kind, "bay", StringComparison.Ordinal) && bay.Waiting > 0)
            {
                found = bay.Waiting;
                needed = BayOnline.PLACES;
            }
            if (!string.Equals(kind, "group", StringComparison.Ordinal))
                return;
            Cloud c = cloudOf();
            if (c != null && c.SearchNeeded > 0)
            {
                found = (int)Math.Min(c.SearchFound, c.SearchNeeded);
                needed = (int)c.SearchNeeded;
            }
            else if (team != null)
            {
                found = (int)team.Found;
                needed = (int)team.Needed;
            }
        }

        // ------------------------------------------------------------------------------------- the group (LobbyTeam)

        /// LobbyTeam.group(): Cloud.group ({} in none: not to be changed).
        public GDict Group()
        {
            Cloud c = cloudOf();
            return c != null ? c.Group : NoGroup;
        }

        /// Cloud.set_group_mode(mode, size, duel): the leader's SELECT MODE pick in the group, the members on the size's
        /// default sides when it changes (the leader's own sides kept), the roster sent to the members, group_changed.
        public void SetGroupMode(string mode, int size, bool duel) => cloudOf()?.SetGroupMode(mode, size, duel);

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

        /// Cloud.code_open(): the GROUP CODE this phone shows lets anyone in (a leader's or a solo's own JOIN BY CODE, a
        /// member's from the leader's roster).
        public bool CodeOpen()
        {
            Cloud c = cloudOf();
            return c != null && c.CodeOpen();
        }

        /// Cloud.set_code_join(on): the leader's (or a solo's) JOIN BY CODE; the roster carries it to the members.
        public void SetCodeJoin(bool on) => cloudOf()?.SetCodeJoin(on);

        /// The TEAM box's first row (lobby_dialogs.gd open_size_box): the GROUP CODE with COPY (LobbyTeam.code_row) while
        /// it lets anyone in for this phone (a leader's or a solo's always; a member's only while the leader's JOIN BY CODE
        /// is on), else a member's THE LEADER SHARES THE GROUP CODE (code_note); null for none (no code: in a custom room).
        public VisualElement CodeRow(ISearchLobby lobby, bool member)
        {
            Cloud c = cloudOf();
            string code = c != null ? c.GroupCode() : "";
            if (code.Length != 0 && (!member || c.CodeOpen()))
                return SocialHooks.CodeRow(code, !member);
            return member ? SocialHooks.CodeNote() : null;
        }

        // ------------------------------------------------------------------------------------- every frame

        /// Every frame (App's Pump): the searches' asks (NetMatch._process: a QUICK MATCH stops when a match started
        /// another way or the player joined a group; it waits, as _on_seeker paired nobody then, while a friend's challenge or
        /// invite waits for this player's answer, while a payment's page is open (CoinsBuy.Paying), while its own waits
        /// for theirs and while an accepted one's match is on its way), the leader's PLAYERS n for its roster, a member's phone following its leader's search, the room tickets, the DUO / SQUAD popup, the paid invites; the lobby gone, a search still
        /// running stops. Allocates nothing but for the asks it starts and the roster a new PLAYERS n sends.
        public void Process(double delta)
        {
            if (lobby != null && lobby.Root != null)
            {
                if (lobby.Root.panel != null)
                    lobbyInPanel = true;
                else if (lobbyInPanel)
                    LobbyGone();
            }
            Cloud c = cloudOf();
            ProcessBehind(c, delta);                    // (the search behind a warm-up: LobbyOnline.WarmUp.cs)
            if (quick != null && quick.Searching)
            {
                if ((c != null && (c.InSession || c.InGroup())) || RoomBusy())
                    quick.Stop();
                else
                {
                    quick.AnswerWaiting(AnswerOut(c));
                    quick.Process(delta);
                }
            }
            ProcessBay(c, delta);
            if (team != null && team.Searching)
            {
                team.Process(delta);
                if (c != null && !mate && team.Searching && team.Found != foundSaid)
                {
                    foundSaid = team.Found;
                    c.SearchFound = foundSaid;
                    c.SendGroupRoster();                // (_mm_tick: the members' PLAYERS n at once)
                    c.RaiseGroupChanged();
                }
            }
            SayFailedLater();
            if (c != null)
                FollowLeader(c, delta);
            ProcessRooms(c, delta);
            ProcessCodes(c, delta);                     // (the room's code to its other phones: LobbyOnline.Codes.cs)
            if (teamMatch != null)
                teamMatch.Process(delta);
            SayGroupNotice(c);                          // [sp-e2e] out of a Godot leader's group: why, once (LobbyOnline.Apps.cs)
            if (offer != null)
            {
                bool bots = OffersBots;
                if (bots)
                    offer.Say(BOTS_NOW, OR_WAIT);
                else if (OffersWarmUp)
                    offer.Say(WarmUpOffer.BUTTON_TEXT, WarmUpOffer.GOES_ON_TEXT);
                offer.Follow(bots || OffersWarmUp, delta);         // (WARM UP WITH A BOT, PLAY WITH BOTS NOW on the search plate)
            }
        }

        // what a search of one player waits for: an answer of this player's or for him, or a payment's open page (Process)
        bool AnswerOut(Cloud c) => c != null && (c.AnswerWaiting() || c.WaitingForId().Length != 0 || c.ChallengeRoomName().Length != 0)
            || CoinsBuy.Paying(lobby?.Dialogs?.Modal);

        /// A member's phone in the lobby: the leader's roster says the group searches (Cloud.search_needed, _on_groster):
        /// this phone asks with the group's accounts too (the matchmaker forms a group once every member waits); the
        /// search over, it stops. One that ended by itself (its seat, a refusal) is not asked again until the roster
        /// says the leader's search is over. [sp-e2e] Over with the leader's seat (its roster "in_match"), this phone's
        /// own seat comes with its next ask: it goes on asking (SeatComing) instead of giving that seat up.
        void FollowLeader(Cloud c, double delta)
        {
            if (c.SearchNeeded == 0)
                mateEnded = false;
            bool following = mate && team != null && team.Searching;
            if (!following)
                seatWaitS = 0;                          // [sp-e2e]
            int size = (int)(c.SearchNeeded / 2);
            bool wanted = !mateEnded && lobby != null && c.SearchNeeded > 0 && (size == 2 || size == 4) && InGroup(c) && !IsLeader(c)
                && !c.InSession && !c.SessionMulti && !c.InRoom() && !RoomBusy() && !CoinsBuy.Paying(lobby.Dialogs?.Modal);  // (his QR stays open)
            if (wanted && (!following || team.Size != size))
            {
                if (team == null)
                {
                    MatchSearch s = newSearch();
                    if (s == null)
                        return;
                    team = new TeamSearch(s);
                    team.Seated += onTeamFound;
                    team.Failed += onTeamFailed;
                }
                team.Stop();
                mate = string.IsNullOrEmpty(team.Start(Game, size, false, GroupIds(c)));
                teamOfGroup = mate;
            }
            else if (!wanted && following && !SeatComing(c, delta))     // [sp-e2e]
                StopTeam(c);
        }

        // [sp-e2e] found by the local match stack's two phones (Tests/UI/Search/LobbyTwoPhonesStackTests.cs): the leader's
        // seat came first, its roster ended the search and the member's phone gave its own seat up ({leave: true}: the
        // matchmaker drops it), so the group's DUO played without it. The leader's roster now says "in_match" for the
        // group's seat (cloud.gd _group_launch_with: the group goes into a match, its own or one matchmaking made), and a
        // member's search still running then goes on for SEAT_GRACE_S at most, unless a room's ticket took over.
        bool SeatComing(Cloud c, double delta)
        {
            if (!string.Equals(GV.Str(c.Group.Get("status", "")), "in_match", StringComparison.Ordinal) || c.InRoom() || RoomBusy())
                return false;
            seatWaitS += delta;
            return seatWaitS < SEAT_GRACE_S;
        }

        /// The lobby went (NetMatch's and TeamMatch's _exit_tree): a search still running stops; a seat already handed to
        /// the match stays.
        public void LobbyGone()
        {
            quick?.ExitTree();
            bay?.ExitTree();
            if (team != null && team.Searching)
                StopTeam(cloudOf());
            room?.Stop();
            ForgetRoom();
            teamMatch?.ExitTree();
            if (lobby?.Root != null)
                lobby.Root.UnregisterCallback(onDetach);
            lobby = null;
            offer = null;
            failedLater = null;
            lobbyInPanel = false;
            duelWith = "";                              // (lobby.gd's _duel_with and _match_loading go with their lobby)
            matchLoading = false;
        }

        // ------------------------------------------------------------------------------------- a search's end

        /// LobbyFriends._on_net_session for the match server's seat: a match loading already (_match_loading, START
        /// greyed) gives the seat back ({leave: true}); else the online team match (Searches.SeatMatch), the seat handed
        /// to the TeamArenaNet scene, match_found, every window closed and the match card.
        void OnFound(MatchSearch s)
        {
            bool groups = false;
            ISearchLobby l = lobby;
            bool loads = l != null && !matchLoading && !l.StartDisabled;
            if (team != null && team.Search == s)
            {
                groups = teamOfGroup;
                mateEnded = mate;
                TeamEnded(cloudOf(), loads && groups);  // (the search is over either way: PLAYERS n/N gone) [sp-e2e] the group's seat: "in_match"
            }
            if (!loads)
            {
                s.Leave();
                return;
            }
            ToTheMatch(s, groups);
            Forget(s);
            UiKit.Play("match_found", FOUND_DB);
            matchLoading = true;
            l.LoadMatch(true);
        }

        /// A search that ended without a seat: an old version UPDATE NEEDED (lobby_coins.gd update_panel), a ban the
        /// ban notice (why, until when: BanNotice over the lobby), the rest why (new texts: the Godot game had no match
        /// server).
        void OnFailed(MatchSearch s, string title)
        {
            if (team != null && team.Search == s)
            {
                mateEnded = mate;
                TeamEnded(cloudOf());
            }
            ISearchLobby l = lobby;
            if (l == null || l.Dialogs == null || l.StartDisabled)
                return;
            if (CoinsBuy.Paying(l.Dialogs.Modal))
            {
                failedLater = s;                        // (no notice in a payment's place: SayFailedLater)
                failedTitle = title;
                return;
            }
            SayFailed(l, s, title);
        }

        MatchSearch failedLater;                        // a search that ended without a seat while a payment's page was open, not said yet
        string failedTitle = "";

        // .. said once nothing is open over the lobby (a new search started meanwhile: no word on the old one)
        void SayFailedLater()
        {
            if (failedLater == null)
                return;
            MatchSearch s = failedLater;
            ISearchLobby l = lobby;
            bool again = (quick != null && quick.Searching) || (team != null && team.Searching) || BaySearching;
            if (!again && l != null && l.Dialogs != null && (l.Dialogs.Modal != null || l.StartDisabled))
                return;
            failedLater = null;
            if (!again && l != null && l.Dialogs != null)
                SayFailed(l, s, failedTitle);
        }

        void SayFailed(ISearchLobby l, MatchSearch s, string title)
        {
            if (string.Equals(s.Err, "version", StringComparison.Ordinal))
            {
                CoinsPage.UpdatePanel(l.Dialogs);
                return;
            }
            if (string.Equals(s.Err, "banned", StringComparison.Ordinal))
            {
                BanNotice.ShowOver(l.Root, s.BanUntil, s.BanLevel, s.BanReason);
                return;
            }
            if (bay != null && bay.Search == s)
                SayNoMatch(l);
            else
                l.Dialogs.Notice(title, Searches.FailText(s.Err));
        }

        // a group search ended (a seat, or an error): PLAYERS n/N gone, the leader's group "idle" with its roster sent at
        // once, group_changed when a search was on (group_search_stop; a member's are its leader's: its roster says).
        // [sp-e2e] `inMatch`: the group's own seat taken: "in_match" instead (cloud.gd _group_launch_with), so the members'
        // phones go on asking for theirs (SeatComing); the next lobby served makes it "idle" again (GroupMatchOver).
        void TeamEnded(Cloud c, bool inMatch = false)
        {
            bool wasMate = mate;
            mate = false;
            if (c == null || wasMate)
                return;
            bool was = c.SearchNeeded > 0;
            c.SearchNeeded = 0;
            c.SearchFound = 0;
            if (!c.Group.IsEmpty() && string.Equals(GV.Str(c.Group.Get("leader", "")), c.MyId, StringComparison.Ordinal)
                && string.Equals(GV.Str(c.Group.Get("status", "")), "searching", StringComparison.Ordinal))
            {
                c.Group["status"] = inMatch ? "in_match" : "idle";     // [sp-e2e] (inMatch)
                c.SendGroupRoster();
            }
            if (was)
                c.RaiseGroupChanged();
        }

        // the search whose seat went to the match is the match's now: the next START makes a new one
        void Forget(MatchSearch s)
        {
            if (quick != null && quick.Search == s)
                LetQuick();
            if (bay != null && bay.Search == s)
                LetBay();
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

        // the group's match is starting (cloud.gd in_session or session_multi; here also a room ticket running)
        bool MatchStarting()
        {
            Cloud c = cloudOf();
            return (c != null && (c.InSession || c.SessionMulti)) || RoomBusy();
        }

        /// The lobby this side serves (START's, a room's match, the invites over it): each lobby shown is served once its
        /// controls are built (Serve, from App/MatchmakeHooks.cs). A new lobby (another element: the same lobby handed
        /// again is not one) starts with no DUEL waiting and no match loading, the group's match over (NewLobby).
        public void Attach(ISearchLobby l)
        {
            if (ReferenceEquals(lobby, l) || l == null)
                return;
            bool same = lobby != null && lobby.Root != null && ReferenceEquals(lobby.Root, l.Root);
            if (lobby?.Root != null)
                lobby.Root.UnregisterCallback(onDetach);
            lobby = l;
            lobbyInPanel = l.Root != null && l.Root.panel != null;
            l.Root?.RegisterCallback(onDetach);
            if (!same)
                NewLobby();
        }

        // a lobby shown anew (the first, or back after a match): lobby.gd's _duel_with and LobbyFriends' _match_loading
        // belong to one lobby; a group match that is no longer starting is over (cloud.gd _multi_reset: GroupMatchOver)
        void NewLobby()
        {
            duelWith = "";
            matchLoading = false;
            if (!RoomBusy())
                GroupMatchOver(cloudOf());
            offer = WarmUpOffer.Under(lobby.Root, () => { if (OffersBots) PlayWithBots(); else WarmUp(); });
            TakeBack();                                 // (the search behind a warm-up comes back: LobbyOnline.WarmUp.cs)
        }

        /// cloud.gd _multi_abort / _multi_reset for the group: its match did not start, or it is over: "starting" or
        /// "in_match" (the room's START: the social lane's _group_launch_with and _on_gstart) back to "idle", the roster
        /// sent at once (a leader's), group_changed.
        static void GroupMatchOver(Cloud c)
        {
            if (c == null || c.Group.IsEmpty())
                return;
            string s = GV.Str(c.Group.Get("status", ""));
            if (string.Equals(s, "starting", StringComparison.Ordinal) || string.Equals(s, "in_match", StringComparison.Ordinal))
            {
                c.Group["status"] = "idle";
                c.SendGroupRoster();
                c.RaiseGroupChanged();
            }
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

        // cloud.gd _connected (the relay's CONNACK), as group_start and group_duel test it. Cloud.Connected is internal to
        // its assembly (TODO(core): a public accessor, then this reads it); in a group status "online" holds exactly
        // while it does: CONNACK sets both, every drop of the link in a group sets "offline" in the same call (only
        // stop_lobby's leaves "online", and it needs no group)
        static bool Connected(Cloud c) => c != null && string.Equals(c.Status, "online", StringComparison.Ordinal);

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
