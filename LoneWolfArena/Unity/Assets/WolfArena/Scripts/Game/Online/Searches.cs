// matchmake lane: Assets/WolfArena/Scripts/Game/Online/Searches.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// Every way into an online match asks the match server (design/MATCH_SERVER.txt TICKETS, MATCHMAKING): a ticket search
// (MatchSearch: wa-api's POST /v1/match/ticket through the game's signed ServerApi) whose seat the lobby hands to the
// TeamArenaNet scene (Searches.Hand; TeamArenaNetEntry plays it: OnlineMatch.BeginSeated), as game.gd's team_match for
// an online match (SeatMatch). The Godot game paired its phones through the Cloud relay instead; those phone-to-phone
// loops stay unported (the owner, 5 Dec): what the player sees of them is ported here (the searches' state and texts)
// and in Scripts/UI/Screens/Search (the lobby's search side, whose answers ulane/lobby's search tab shows; the DUO /
// SQUAD popup).
//   QuickSearch   QUICK MATCH 1 vs 1: scripts/net_match.gd's visible half (start, cancel, stop, _exit_tree, _process,
//                 status_line) over MatchSearch.Quick(SOLO). BaySearch.cs: the same for MONSOON BAY, the big map
//   TeamSearch    LONE WOLF DUO / SQUAD of a unit: lobby.gd start_group, cloud.gd group_start's search, _search_begin
//                 and group_search_stop (a solo, or a group whole with its accounts: each member's phone asks with the
//                 same list; real players only: PLAYERS n/N, no bots: design/GROUPS.txt 1)
//   BotFill       scripts/net_team_match.gd's search (open, start, cancel, stop, _exit_tree, _process, _word and when
//                 _fill_with_bots comes): this player's team against bots on the phone once FillS passed
// The custom and paid rooms' tickets (a room's START, the group's own match and DUEL) are UI/Screens/Search/RoomTickets.cs's.
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Map;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Game.Online
{
    /// The searches' shared rules: the modes, the seat handed to the match scene, the texts of a search that ended.
    public static class Searches
    {
        /// A ticket's outfit at most (wa-api's check of the ask: a longer one is a bad ask).
        public const int OUTFIT_MAX = 64;

        /// What the lobby says when a search ends on these (new texts, the Godot game has no match server: listed for
        /// the owner). 403 "banned": until when (BannedText); every other error: FailText.
        public const string BANNED_UNTIL = "YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES UNTIL %s.";
        public const string BANNED_FOR_GOOD = "YOUR ACCOUNT CANNOT PLAY ONLINE MATCHES ANY MORE.";

        static MatchSearch handed;

        /// The match server's mode for a team size (game.gd's team_size: 1 SOLO, 2 DUO, 4 SQUAD).
        public static int ModeOf(int size) => size >= 4 ? (int)MatchMode.Squad : size >= 2 ? (int)MatchMode.Duo : (int)MatchMode.Solo;

        /// The team size of a match server mode (SOLO 1, DUO 2, SQUAD 4; BR 1: every player on its own).
        public static int SizeOf(int mode) => mode == (int)MatchMode.Squad ? 4 : mode == (int)MatchMode.Duo ? 2 : 1;

        /// The mode the TeamArenaNet scene searches itself when no seat was handed to it (TakeSeated: once), from
        /// game.gd's team_match: the 1 vs 1 seat's {size 1} SOLO, which OnlineMatch.ModeFor (teams only) would make a DUO
        /// search; DUO / SQUAD as OnlineMatch.ModeFor. (A results screen's PLAY AGAIN searches in the lobby: NetarenaAgain.)
        public static int ModeFor(GDict teamMatch) =>
            teamMatch != null && GV.Int(teamMatch.Get("size", 2L)) == 1 ? (int)MatchMode.Solo : OnlineMatch.ModeFor(teamMatch);

        /// DUEL CHALLENGES FROM (game.gd settings challenges_from): EVERYONE without a GameState.
        public static long ChallengesFrom(GameState game) =>
            game == null ? GameState.CHALLENGES_EVERYONE : GV.Int(game.Settings.Get("challenges_from", GameState.CHALLENGES_EVERYONE));

        /// The outfit a ticket asks with: the player's bundle as the profile may leave the phone (GameState's THE RULE:
        /// ProfileToShare), "" without one or when it is longer than OUTFIT_MAX.
        public static string Outfit(GameState game)
        {
            string b = game != null ? GV.Str(game.ProfileToShare().Get("bundle", "")) : "";
            return b.Length <= OUTFIT_MAX ? b : "";
        }

        /// Whether this player never finished a match against people: the counted LONE WOLF matches (a match counts as its first
        /// fight begins) but those HISTORY shows as LEFT. A new player is offered the warm-up at once (SearchBehind.OFFER_S).
        public static bool NeverMetPeople(GameState game)
        {
            if (game == null)
                return false;
            long played = 0;
            if (game.Profile.Get("modes") is GDict modes)
                foreach (KeyValuePair<string, object> m in modes)
                    if (WithPeople(m.Key) && m.Value is GDict counts)
                        played += Whole(counts.Get("matches"));
            if (played > 0 && game.Profile.Get("history") is List<object> history)
                foreach (object o in history)
                    if (o is GDict e && WithPeople(e.Get("mode") as string)
                        && string.Equals(e.Get("result") as string, "left", StringComparison.Ordinal))
                        played--;
            return played <= 0;
        }

        // (TRAINING GROUND is against bots, and so is the big map until it is played online)
        static bool WithPeople(string mode) =>
            !string.Equals(mode, GameState.DEFAULT_MODE, StringComparison.Ordinal) && !string.Equals(mode, GameState.BAY_MODE, StringComparison.Ordinal);

        /// The search's CONNECTING...: no wait answer yet from the match server in this search, or its last ask failed
        /// on a passing error (Cloud.status != "online" in the Godot game: the relay not reached).
        public static bool Connecting(MatchSearch search) => search.Lobby.IsEmpty() || search.Err.Length != 0;

        /// The count-up clock m:ss (net_team_match.gd's timer, lobby_search.gd timer_text: maxi(int(s), 0)).
        public static string ClockText(double seconds)
        {
            long s = Math.Max((long)seconds, 0L);
            return GStr.Format("%d:%02d", s / 60, s % 60);
        }

        // ------------------------------------------------------------------------------------- the seat

        /// The lobby's search that has its seat, for the match scene (TakeSeated). One at a time: a later one replaces it.
        public static void Hand(MatchSearch search) => handed = search;

        /// The seat found in the lobby, once (null: none, or its search no longer seated): the TeamArenaNet scene plays it
        /// (OnlineMatch.BeginSeated) instead of its own search.
        public static MatchSearch TakeSeated()
        {
            MatchSearch s = handed;
            handed = null;
            return s != null && s.State == MatchSearchState.Seated && s.Seat != null ? s : null;
        }

        /// game.gd team_match for a seat (the online match the lobby loads, LobbyFriends._on_net_session): {size, online,
        /// mode_id}, so the scene flow opens the TeamArenaNet scene (GameScenes.ArenaScene), the 1 vs 1 too (the match
        /// server's room plays it there; the Godot game played its phone-to-phone 1 vs 1 in the arena). "map" is the map the
        /// room plays (MatchSeat.Map), which that scene builds (Maps.OfMatch). And "vs", whom the
        /// match card names (Loading), where this phone knows anybody: a 1 vs 1's `other` player's name (a challenge's, a
        /// DUEL's, a SOLO room's, a quick match's from its seat: MatchSeat.Vs), a DUO's or SQUAD's {"with", "vs"} from its
        /// quick match's seat (MatchSeat.With, Vs), else of the group or room it sits in (PlayersOf). The big map's: BayOnline.
        public static GDict SeatMatch(MatchSeat seat, string other = "")
        {
            int size = SizeOf(seat != null ? seat.Mode : (int)MatchMode.Solo);
            var tm = new GDict();
            tm["size"] = (long)size;
            tm["online"] = true;
            tm["mode_id"] = seat?.Map == BayOnline.MAP ? BayOnline.MODE_ID : size >= 4 ? "squad" : size == 2 ? "duo" : "solo";
            tm[Maps.MATCH_KEY] = (long)(seat?.Map ?? Maps.First);
            if (size > 1)
            {
                GDict known = GroupPlayers();
                Name(known, "with", seat.With);
                Name(known, "vs", seat.Vs);
                if (!known.IsEmpty())
                    tm["vs"] = known;
            }
            else if (!string.IsNullOrEmpty(other))
                tm["vs"] = other;
            return tm;
        }

        /// Whom the card of the online team match `tm` names: {"with": a teammate, "vs": a player of the other side}, each only
        /// where this phone knows one before the match's own ROSTER; {} nobody (a player alone in the quick
        /// search). loading.gd team_info went through the session's roster by slot and named the last one of each
        /// side. Here they come from the group or room this phone sat in as its seat came (SeatMatch), else from the match
        /// server's own list of a room's players, the last wait answer of the search handed to the scene (a room's host closes
        /// it as its own seat comes, mostly before the other players have theirs).
        public static GDict PlayersOf(GDict tm) => tm?.Get("vs") as GDict ?? RoomPlayers(handed);

        static void Name(GDict known, string whom, string said)
        {
            string name = Services.TryGet(out GameState game) ? game.CleanName(said) : said;
            if (name.Length != 0)
                known[whom] = name;
        }

        static GDict GroupPlayers()
        {
            if (Services.TryGet(out Cloud c) && c.Group.Get("members") is List<object> members)
                foreach (object o in members)
                    if (o is GDict m && string.Equals(m.Get("id") as string, c.MyId, StringComparison.Ordinal))
                        return Named(members, m);
            return new GDict();
        }

        // the list has no ids: this phone's player is the one with its name on its side, else the one in its place there (the
        // match server gives the two sides slots in turns, each side's in the order its players came: matchmaker.js seatsOf)
        static GDict RoomPlayers(MatchSearch s)
        {
            if (s == null || s.State != MatchSearchState.Seated || s.Seat == null || !(s.Lobby.Get("members") is List<object> members))
                return new GDict();
            string name = Services.TryGet(out GameState game) ? GV.Str(game.Profile.Get("name", "")) : "";
            GDict me = null, placed = null;
            int place = s.Seat.Slot / 2;
            foreach (object o in members)
            {
                if (!(o is GDict m) || Whole(m.Get("team")) != s.Seat.Team)
                    continue;
                if (me == null && string.Equals(m.Get("name") as string, name, StringComparison.Ordinal))
                    me = m;
                if (place-- == 0)
                    placed = m;
            }
            me = me ?? placed;
            return me != null ? Named(members, me) : new GDict();
        }

        // the last player with a name on each side by slot (a list without slots: in its order), not `me`
        static GDict Named(List<object> members, GDict me)
        {
            Services.TryGet(out GameState game);
            var known = new GDict();
            long with = 0, vs = 0;
            foreach (object o in members)
            {
                if (!(o is GDict m) || ReferenceEquals(m, me))
                    continue;
                string name = m.Get("name") as string ?? "";
                if (game != null)
                    name = game.CleanName(name);
                if (name.Length == 0)
                    continue;
                long slot = Whole(m.Get("slot"));
                bool mate = Whole(m.Get("team")) == Whole(me.Get("team"));
                if (slot < (mate ? with : vs))
                    continue;
                if (mate)
                    with = slot;
                else
                    vs = slot;
                known[mate ? "with" : "vs"] = name;
            }
            return known;
        }

        static long Whole(object v) => GV.IsNum(v) ? GV.Int(v) : 0L;

        // ------------------------------------------------------------------------------------- the texts

        /// [sp-e2e] A room of the other game (the match server's 409 "other_app", MatchSearch.APP_KEY): its players play
        /// another version of the game.
        public const string OTHER_APP_TEXT = "The players of this match play another version of the game: it cannot start. Everyone needs the latest update.";

        /// What a search that ended on `err` says (not "version": UPDATE NEEDED; not "banned": BannedText): no answer
        /// SERVER NOT REACHABLE, no match host NOT AVAILABLE RIGHT NOW, the matchmaker full SERVER IS FULL, a room of the
        /// other game OTHER_APP_TEXT, "nobody" (403: DUEL CHALLENGES FROM is NOBODY, as MatchMeeting said it) QUICK MATCH's own
        /// words for it, the rest as the server's errors read (ServerApi.ErrText).
        public static string FailText(string err)
        {
            switch (err)
            {
                case MatchSearch.OTHER_APP_ERR:                 // [sp-e2e]
                    return OTHER_APP_TEXT;
                case "net":
                    return ServerApi.NO_ANSWER;
                case "match_off":
                    return ServerApi.CLOSED_TEXT;
                case "full":
                    return ServerApi.ERR_TEXT["server_full"];
                case "nobody":
                    return QuickSearch.NOBODY_TEXT;
                default:
                    return ServerApi.ErrText(err);
            }
        }

        /// 403 "banned": until when (unix s, India's clock as the coins pages show times), or for good (0).
        public static string BannedText(long untilS) =>
            untilS <= 0 ? BANNED_FOR_GOOD : GStr.Format(BANNED_UNTIL, ServerApi.IstText(untilS * 1000));

        /// team_arena.gd offline_match: "A team match on this phone only, as Game.team_match: TRAINING GROUND DUO /
        /// SQUAD, or a player whose DUO / SQUAD search found nobody (TeamMatch). The player in slot 0, bots in every
        /// other slot (team 0 = slots 0..n-1), each bot at level `diff`; a bot's empty name and outfit are picked by the
        /// arena." TODO(lobby): ulane/lobby's LobbyRules.OfflineMatch is the same rule; one goes at the merge.
        public static GDict OfflineMatch(int playersATeam, string modeId, int diff, string myName, string myBundle)
        {
            var roster = new System.Collections.Generic.List<object>();
            for (int i = 0; i < playersATeam * 2; i++)
            {
                bool me = i == 0;
                var e = new GDict();
                e["slot"] = (long)i;
                e["id"] = "";
                e["name"] = me ? myName ?? "" : "";
                e["bundle"] = me ? myBundle ?? "" : "";
                e["team"] = i < playersATeam ? 0L : 1L;
                e["bot"] = !me;
                e["diff"] = (long)Math.Max(0, Math.Min(2, diff));
                roster.Add(e);
            }
            var tm = new GDict();
            tm["size"] = (long)playersATeam;
            tm["online"] = false;
            tm["coop"] = false;
            tm["mode_id"] = modeId;
            tm["my_slot"] = 0L;
            tm["host"] = true;
            tm["roster"] = roster;
            return tm;
        }

        /// Tests: no seat handed.
        public static void ResetForTests() => handed = null;
    }

    /// QUICK MATCH 1 vs 1 (scripts/net_match.gd, the half the player sees) on the match server: START in LONE WOLF SOLO
    /// searches until a seat comes (Found: the lobby loads the match) or CANCEL. The Godot search never gave up by
    /// itself; the match server's ends on a hard error (Failed: the lobby says why; MatchSearch's GIVE_UP_S for no
    /// answer at all). No opponent is known before the seat (the room's ROSTER names him), so status_line's OPPONENT
    /// FOUND has no moment here: the seat loads the match at once.
    public class QuickSearch
    {
        /// net_match.gd start's notice when DUEL CHALLENGES FROM is NOBODY.
        public const string TITLE = "QUICK MATCH";
        public const string NOBODY_TEXT = "Duels are off. Turn them on in Settings, Online.";
        public const string CONNECTING = "CONNECTING...";
        /// A longer frame is no frame: the app did not run in it (Process).
        public const double AWAY_S = 2.0;

        readonly MatchMode mode;
        readonly IReadOnlyList<int> maps;

        public QuickSearch(MatchSearch search) : this(search, MatchMode.Solo, null)
        {
        }

        /// The same search for another mode of one player, on these maps alone (null: every map of this game).
        protected QuickSearch(MatchSearch search, MatchMode mode, IReadOnlyList<int> maps)
        {
            this.mode = mode;
            this.maps = maps;
            Search = search ?? throw new ArgumentNullException(nameof(search));
            Search.Seated += OnSeated;
            Search.Failed += OnFailed;
        }

        public MatchSearch Search { get; }
        /// searching: true from START to the seat, CANCEL or the end.
        public bool Searching { get; private set; }
        /// elapsed: the seconds searched (the search tab shows them).
        public double Elapsed { get; private set; }
        /// The search waits for this player's answer to a friend's challenge or invite (AnswerWaiting).
        public bool Held { get; private set; }

        /// A seat came: the lobby loads the match (the seat is kept: nothing is left on the server).
        public event Action<QuickSearch> Found;
        /// The search ended without a seat (Search.Err says why).
        public event Action<QuickSearch> Failed;

        /// start: "" when the search runs (a new one, or the one running goes on), else NOBODY_TEXT (DUEL CHALLENGES FROM
        /// is NOBODY: no 1 vs 1, a running search stopped).
        public string Start(GameState game)
        {
            if (mode == MatchMode.Solo && Searches.ChallengesFrom(game) == GameState.CHALLENGES_NOBODY)
            {
                Stop();
                return NOBODY_TEXT;
            }
            if (Searching)
                return "";
            Searching = true;
            Held = false;
            Elapsed = 0.0;
            Search.Quick((int)mode, MatchProtocol.Proto, MatchProtocol.Numbers, null, Searches.Outfit(game), maps);
            return "";
        }

        /// cancel: the search tab's X, back: the search stops.
        public void Cancel() => Stop();

        /// stop: out of the match server's queue ({leave: true}).
        public void Stop()
        {
            if (Searching && !Held)
                Search.Leave();
            Searching = false;
            Held = false;
        }

        /// _on_seeker's "cloud.waiting_for() != "" or cloud.answer_waiting()": while a friend's challenge or a group invite
        /// waits for an answer nobody is paired with this phone. The match server pairs here, so the search leaves its queue
        /// meanwhile and asks again (a new q) once the answer is given or the invite is gone; the search tab and its time go
        /// on, CANCEL ends it as ever.
        public void AnswerWaiting(bool waiting)
        {
            if (!Searching || waiting == Held)
                return;
            Held = waiting;
            if (waiting)
                Search.Leave();
            else
                Search.Start(Search.Fields);
        }

        /// _exit_tree: the lobby went, a search still running stops.
        public void ExitTree()
        {
            if (Searching)
                Stop();
        }

        /// _process: the time searched, the search's next ask.
        public void Process(double delta) => Process(delta, delta);

        /// The time searched (`clock`) and the time its search is told (`told`: SearchBehind asks less often than a lobby).
        /// A frame longer than AWAY_S is time the app did not run (a call, the home button, a scene that loaded): the next ask
        /// goes at once, with the same q, and the rest of that time is not told: MatchSearch would take it for the server's
        /// silence and end the search on the first ask that finds no network yet.
        public void Process(double clock, double told)
        {
            if (!Searching)
                return;
            Elapsed += clock;
            if (clock > AWAY_S)
                told = Math.Min(told, Math.Max(Search.WaitS, 0.0));
            Search.Process(told);
        }

        /// status_line: CONNECTING... while the match server has not answered the search, else "" (the tab's estimate
        /// / STILL SEARCHING...). Its OPPONENT FOUND: <NAME> stood there while the other phone answered the quick challenge:
        /// here the seat loads the match at once, whose card says VS <NAME>.
        public string StatusLine() => Searching && !Held && Searches.Connecting(Search) ? CONNECTING : "";

        /// Whether the seat is one this search is for; else it goes back and the search ended without one.
        protected virtual bool Takes(MatchSeat seat) => true;

        void OnSeated(MatchSeat seat)
        {
            if (!Searching)
                return;
            Searching = false;
            if (Takes(seat))
            {
                Found?.Invoke(this);
                return;
            }
            Search.Leave();
            Failed?.Invoke(this);
        }

        void OnFailed(string err)
        {
            if (!Searching)
                return;
            Searching = false;
            Failed?.Invoke(this);
        }
    }

    /// LONE WOLF DUO / SQUAD of a unit (lobby.gd start_group, cloud.gd group_start's search: a solo, or a group whose
    /// members all sit in one team, its accounts in every member's ask): the search for real players, PLAYERS n/N in the
    /// search tab (no popup, no timer of its own, no bots: design/GROUPS.txt 1), until a seat (Found) or CANCEL
    /// (group_search_stop). Needed is the match's humans (2 x size); Found the players the match server counts waiting
    /// for the mode (MATCHMAKING's "waiting"), this unit at least, Needed at most (cloud.gd counted the searching units
    /// heard).
    public sealed class TeamSearch
    {
        /// group_start's refusals a player in no group can meet.
        public const string PICK_TEXT = "PICK DUO OR SQUAD";
        public const string STARTING_TEXT = "A MATCH IS ALREADY STARTING";

        public TeamSearch(MatchSearch search)
        {
            Search = search ?? throw new ArgumentNullException(nameof(search));
            Search.Seated += OnSeated;
            Search.Failed += OnFailed;
        }

        public MatchSearch Search { get; }
        /// The team size searched for (2 DUO, 4 SQUAD).
        public int Size { get; private set; }
        /// search_found / search_needed (needed 0: no search).
        public long Found { get; private set; }
        public long Needed { get; private set; }
        public bool Searching => Needed > 0;
        /// The unit's players (the group's members, 1 for a solo).
        public long Unit { get; private set; } = 1;

        public event Action<TeamSearch> Seated;
        public event Action<TeamSearch> Failed;

        /// group_start(size) for a unit: "" when the search began (a running one starts again, as _search_begin does),
        /// else the notice's text. `matchStarting`: Cloud's in_session or session_multi; `group`: the group's accounts
        /// (null: a solo; MatchSearch.Quick's group, the same list on every member's phone).
        public string Start(GameState game, int size, bool matchStarting, IList<string> group = null)
        {
            if (size == 1)
                return "";
            if (size != 2 && size != 4)
                return PICK_TEXT;
            if (matchStarting)
                return STARTING_TEXT;
            Size = size;
            Needed = 2L * size;
            Unit = group != null && group.Count > 1 ? Math.Min(group.Count, Needed) : 1;
            Found = Unit;
            Search.Quick(Searches.ModeOf(size), MatchProtocol.Proto, MatchProtocol.Numbers, Unit > 1 ? group : null, Searches.Outfit(game));
            return "";
        }

        /// group_search_stop: CANCEL of the search (out of the queue).
        public void Stop()
        {
            if (Needed > 0)
                Search.Leave();
            Needed = 0;
            Found = 0;
        }

        /// The search's next ask and its count (Cloud._process's part).
        public void Process(double delta)
        {
            if (Needed == 0)
                return;
            Search.Process(delta);
            object w = Search.Lobby.Get("waiting");
            if (w is long || w is double)
                Found = Math.Min(Math.Max(WholeOf(w), Unit), Needed);
        }

        // a JSON number as a whole count (GodotJson: a long for an integer literal, a double else)
        static long WholeOf(object v)
        {
            if (v is long n)
                return n;
            double d = (double)v;
            return double.IsNaN(d) ? 0L : (long)Math.Max(Math.Min(d, 1e9), -1e9);
        }

        void OnSeated(MatchSeat seat)
        {
            if (Needed == 0)
                return;
            Needed = 0;
            Found = 0;
            Seated?.Invoke(this);
        }

        void OnFailed(string err)
        {
            if (Needed == 0)
                return;
            Needed = 0;
            Found = 0;
            Failed?.Invoke(this);
        }
    }

    /// scripts/net_team_match.gd's search (class_name TeamMatch) on the match server: DUO / SQUAD searching another
    /// player for FillS (NetTeamMatch: 25 s, LW_FILL_S in test runs); nobody in that time, this player's team plays
    /// against bots on the phone (Fill: the popup loads TeamArena's offline match, its loading card saying NO PLAYER
    /// FOUND: YOUR TEAM VS BOTS). A seat in time: Found (the lobby loads the online match). Its popup is
    /// UI/Screens/Search/TeamMatchPopup.cs. On the Godot game's main the lobby's START no longer opens it (start_group:
    /// the search for real players, TeamSearch); kept as net_team_match.gd has it.
    public sealed class BotFill
    {
        public BotFill(MatchSearch search)
        {
            Search = search ?? throw new ArgumentNullException(nameof(search));
            Search.Seated += OnSeated;
            Search.Failed += OnFailed;
        }

        public MatchSearch Search { get; }
        public int Size { get; private set; } = 2;
        public bool Searching { get; private set; }
        public double Elapsed { get; private set; }
        /// fill_s() as the search began (the environment is read once a search, never each frame).
        public double FillS { get; private set; } = NetTeamMatch.FILL_S;
        /// The seconds left before the bots: maxf(fill_s() - elapsed, 0).
        public double Left => Math.Max(FillS - Elapsed, 0.0);

        public event Action<BotFill> Found;
        public event Action<BotFill> Fill;
        public event Action<BotFill> Failed;

        /// _word: DUO for 2, SQUAD else.
        public static string Word(int size) => size == 2 ? "DUO" : "SQUAD";

        /// start's _end text when DUEL CHALLENGES FROM is NOBODY.
        public static string NobodyText(int size) => GStr.Format(
            "Duels are off. Turn them on in Settings, Online. TRAINING GROUND has %s against bots.", Word(size));

        /// open and start: a search of another size stops first; "" when the search runs (or goes on), else why not
        /// (NobodyText: the popup ends with it).
        public string Start(GameState game, int size)
        {
            if (Searching && Size != size)
                Stop();
            Size = size;
            if (Searches.ChallengesFrom(game) == GameState.CHALLENGES_NOBODY)
            {
                Stop();
                return NobodyText(size);
            }
            if (Searching)
                return "";
            Searching = true;
            Elapsed = 0.0;
            FillS = NetTeamMatch.FillS();
            Search.Quick(Searches.ModeOf(size), MatchProtocol.Proto, MatchProtocol.Numbers, null, Searches.Outfit(game));
            return "";
        }

        /// stop: out of the queue.
        public void Stop()
        {
            if (Searching)
                Search.Leave();
            Searching = false;
        }

        /// _exit_tree.
        public void ExitTree()
        {
            if (Searching)
                Stop();
        }

        /// _process: the time, the next ask; nobody in time (and no ask out that may bring a seat: "a pairing under way
        /// is let finish"), the search stops and Fill (_fill_with_bots).
        public void Process(double delta)
        {
            if (!Searching)
                return;
            Elapsed += delta;
            Search.Process(delta);
            if (Searching && Left <= 0.0 && Search.State != MatchSearchState.Asking)
            {
                Stop();
                Fill?.Invoke(this);
            }
        }

        /// The popup's TeamStatus line: CONNECTING... or SEARCHING... (PLAYER FOUND has no moment: a seat loads the match).
        public string StatusText() => Searches.Connecting(Search) ? QuickSearch.CONNECTING : "SEARCHING...";

        /// TeamFill: "BOTS IN m:ss" of the seconds left, rounded up.
        public static string FillText(double left)
        {
            long s = (long)Math.Ceiling(Math.Max(left, 0.0));
            return GStr.Format("BOTS IN %d:%02d", s / 60, s % 60);
        }

        void OnSeated(MatchSeat seat)
        {
            if (!Searching)
                return;
            Searching = false;
            Found?.Invoke(this);
        }

        void OnFailed(string err)
        {
            if (!Searching)
                return;
            Searching = false;
            Failed?.Invoke(this);
        }
    }
}
