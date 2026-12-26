// matchmake lane: Assets/WolfArena/Scripts/UI/Screens/Search/RoomTickets.cs, assembly WolfArena.UI.
// The matches a phone does not search for but makes with known players, on the match server's custom and paid rooms
// (design/MATCH_SERVER.txt TICKETS: {code: "new" | 6 digits, team, rules, start} and {tid}):
//   a CUSTOM ROOM's START   cloud.gd room_start: RoomsHooks.TicketStart (App/MatchmakeHooks.cs sets it; the room screens'
//                           START reaches it through social's SocialRooms and RoomsHooks.StartMatch): a free room's
//                           ticket ("new" with the room's rules, then its code with the host's team, then start), a paid
//                           room's {tid} (the server seats the challenge's roster: never a free room in its place)
//   the group's own match   cloud.gd group_start with both teams holding a player (_group_launch): the leader's room
//   the group's DUEL        cloud.gd group_duel: the leader's room, the other member on team 1
//   an accepted challenge   the challenger's room, the player who accepted on team 1 (RoomTickets.Challenge)
//   a room's players        RoomTickets.Join(kind, code, team): the code the owner's phone sent them
//   a paid room's players   the room's START reached this phone (Cloud.RoomStartedCode): the challenge's {tid}
// THE OWNER'S TICKET (RoomTicket.Own): "new" (the owner on team 0, the room's rules sent once), then every ask with the
// code and the owner's team (an owner asking "new" again would drop the room); its START once every player expected is in
// with both sides holding one, or after JOIN_S (Cloud.JOIN_TIMEOUT_MS: an all-human match's host starts with those who
// joined) with both sides holding one; else it gives up ("nobody"). A player who left its custom room meanwhile is not
// waited for (RoomTicket.Await), and with a side empty then it gives up at once. A player's ticket asks with the code and
// its team until the owner's START seats it (the matchmaker answers the seat to its next ask).
// THE CODE TO THE PLAYERS: an accepted challenge's, the group's DUEL's, the group's own match's and a free custom room's go
// from the owner's phone in the Cloud's messages (Net.Protocol Cloud.MatchCodes.cs, UI LobbyOnline.Codes.cs), and the
// players' phones call Join with it; a paid room's players ask with the challenge's tid (FollowPaidStart).
// A PAID ROOM'S SEAT (Tools/ported_from/gap_money.txt): its fees are in the match once it has started, so its seat is asked for
// during ServerApi.SEAT_S after the START whatever the room shows, a few seconds after a passing error again, also by a lobby
// that shows anew and for a start this phone only heard of from the game's server (ServerApi.SeatLeft); the match its ticket
// brings is the challenge's (ServerApi.SeatFound).
// THE ROOM'S END WHILE ITS MATCH STARTS (FollowRoomEnd): the host closes its room as its seat comes, so a player reads THE
// HOST CLOSED ROOM only when no match came (Cloud.HeldRoomNotice); a player who left the room or was KICKed, and a host who
// closed it while the match server still waited for its players, are out of that match too.
// The room screens hear Ended (UI/Screens/Rooms/RoomsHost.cs TicketEnded: a START that did not go after all gives its
// START button back; the notice is shown over the lobby). Lobby() (the players the match server has in the room) is the
// match server's own list: the room page shows the room's players as the Godot game's does (the room's group).
// A room's seat keeps the room for after its match (Cloud.RoomKeep, as lobby_friends.gd _on_net_session's room_keep):
// back in the lobby, Cloud.RoomResume opens it again and the room screens show it (RoomsHost.LobbyReady).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// One custom or paid room's ticket on the match server (the file's head).
    public sealed partial class RoomTicket
    {
        /// An owner waits this long after the room's code for its players (Cloud.JOIN_TIMEOUT_MS).
        public const double JOIN_S = Cloud.JOIN_TIMEOUT_MS / 1000.0;
        /// The owner's room had nobody on a side when it had to start (a new err: no wa-api answer says it).
        public const string NOBODY = "nobody";
        const double EPS_S = 1e-6;
        // a player who left the room is out of the match server's too by an ask sent this long after (it gives its place up
        // at once; an owner's asks are 2 s apart): the answers until then may still count it
        const double LEFT_S = 3.0;
        /// A paid room's next ask comes this long after a passing error at the latest.
        public const double PAID_RETRY_S = 4.0;

        double sureT;                        // Waited from which Present is without the one who left
        GDict seen;                          // the wait answer counted last
        GDict rules = new GDict();
        string outfit = "", err = "";

        public RoomTicket(MatchSearch search)
        {
            Search = search ?? throw new ArgumentNullException(nameof(search));
            Search.Seated += OnSeated;
            Search.Failed += OnFailed;
        }

        public MatchSearch Search { get; }
        /// "room" a free room, "paid" a paid room, "group" the group's own match, "duel" the group's DUEL, "challenge"
        /// an accepted challenge.
        public string Kind { get; private set; } = "";
        /// This phone made the room ("new"), or asks for its paid room's match as its host.
        public bool Owner { get; private set; }
        /// The room's code ("" until the match server made it), the paid challenge's tid.
        public string Code { get; private set; } = "";
        public string Tid { get; private set; } = "";
        /// The paid challenge as it was when its seat was asked for (ServerApi.Paid's copy; {} another kind of room).
        public GDict Challenge { get; private set; } = new GDict();
        /// This phone's team in the room, the team size (1 SOLO, 2 DUO, 4 SQUAD) and the players the owner waits for.
        public int Team { get; private set; }
        public int Size { get; private set; } = 1;
        public int Expected { get; private set; }
        /// The other player's name (a duel, a challenge, a SOLO room's guest: its notices).
        public string Other { get; private set; } = "";
        /// The players in the room as the match server said last, and on each side.
        public int Present { get; private set; }
        public int Blue { get; private set; }
        public int Orange { get; private set; }
        /// The seconds since the code came (the owner's wait for its players).
        public double Waited { get; private set; }
        /// From the ask to the seat or the end.
        public bool Running { get; private set; }
        /// The owner's START went.
        public bool Starting { get; private set; }
        /// Why it ended (NOBODY, else the search's err).
        public string Err => err.Length != 0 ? err : Search.Err;
        /// The rules the owner's "new" sent (the room's on the match server; {} none); a paid room's as this phone knew them when
        /// it asked.
        public GDict Rules => rules;

        /// The last player of this room that plays another version ("" none: OtherVersion).
        public string OtherVersionName { get; private set; } = "";
        string[] others = Array.Empty<string>();

        /// The owner's room has its code (sent to its players by LobbyOnline.Codes.cs).
        public event Action<RoomTicket> CodeReady;
        /// A seat came: the lobby loads the match.
        public event Action<RoomTicket> Found;
        /// It ended without a seat (Err).
        public event Action<RoomTicket> Failed;

        /// A room this phone makes: `team` its own (the owner joins team 0 at "new", its later asks carry it), `expected`
        /// the players (itself too) the START waits for, `roomRules` the free room's rules (none: {}).
        public void Own(string kind, GDict roomRules, int team, int expected, int size, string outfitId, string other)
        {
            Begin(kind, true, team, size, outfitId, other);
            rules = roomRules != null ? roomRules.Duplicate() : new GDict();
            Expected = Math.Max(2, expected);
            Search.Start(NewBody(rules, outfit));
        }

        /// The room whose code the owner's phone sent: `team` 0 or 1 (another number: the side with fewer players).
        public void Join(string kind, string code, int team, int size, string outfitId, string other)
        {
            Begin(kind, false, team, size, outfitId, other);
            Code = code ?? "";
            Search.Start(CodeBody(Code, team, false, outfit));
        }

        /// A paid room's match: its `challenge` (ServerApi.Paid; the host's or a player's: the server seats its roster), asked for
        /// during `leftS` seconds (ServerApi.SeatLeft), PAID_RETRY_S after a passing error at the latest; `roomRules`: its room's.
        public void Paid(GDict challenge, double leftS, GDict roomRules, string outfitId, bool host)
        {
            GDict asked = challenge != null ? challenge.Duplicate() : new GDict();
            Begin("paid", host, 0, (int)Math.Max(1L, WholeOf(asked.Get("size"))), outfitId, "");
            Challenge = asked;
            Tid = asked.Get("tid") as string ?? "";
            rules = roomRules != null ? roomRules.Duplicate() : new GDict();
            Search.AskForS = Math.Max(leftS, MatchSearch.RETRY_S);
            Search.PassingMaxS = PAID_RETRY_S;
            Search.Start(PaidBody(Tid, outfit));
        }

        void Begin(string kind, bool owner, int team, int size, string outfitId, string other)
        {
            Kind = kind ?? "";
            Owner = owner;
            Team = team;
            Size = size;
            outfit = outfitId ?? "";
            Other = other ?? "";
            Code = "";
            Tid = "";
            Challenge = new GDict();
            err = "";
            rules = new GDict();
            Present = Blue = Orange = 0;
            others = Array.Empty<string>();
            OtherVersionName = "";
            Waited = 0;
            sureT = 0;
            Starting = false;
            Running = true;
            seen = null;
        }

        /// The player `id` (`name`) plays another version of the game (CodeRelay.OtherVersion): it does not come, the owner's
        /// START waits for one player fewer (cloud.gd _numbers_member: LEFT from the start). True when nobody else is to
        /// come: no match.
        public bool OtherVersion(string id, string name)
        {
            if (!Running || !Owner || Starting || Array.IndexOf(others, id) >= 0)
                return false;
            Array.Resize(ref others, others.Length + 1);
            others[others.Length - 1] = id;
            OtherVersionName = name;
            Expected = Math.Max(1, Expected - 1);
            return Expected < 2;
        }

        /// Whether OtherVersion said that the player `id` does not come.
        public bool IsOther(string id) => Array.IndexOf(others, id) >= 0;

        /// The players who may still play, on each side of the owner's custom room (those with another version not counted):
        /// one who left after the START is not waited for (cloud.gd _multi_member_left: the others start once they are in,
        /// "no wait for one that will not come"); with a side empty nobody can play, and it is over at once (NOBODY).
        public void Await(int blue, int orange)
        {
            if (!Running || !Owner || Starting)
                return;
            if (blue == 0 || orange == 0)
            {
                GiveUp();
                return;
            }
            if (blue + orange >= Expected)
                return;
            Expected = blue + orange;
            sureT = Waited + LEFT_S;
        }

        /// Given up: out of the room ({leave: true}; an owner's room goes with it). A paid room's place stays (its fee is in the
        /// match: the next lobby asks for it again, ServerApi.SeatLeft), and a cup's (Cups/CupsMatch.cs).
        public void Stop()
        {
            if (!Running)
                return;
            Running = false;
            if (Fixed)
                Search.Stop();
            else
                Search.Leave();
        }

        /// Each frame: the last answer counted, the owner's START when its time came, the next ask. Allocates nothing but
        /// for the asks it starts.
        public void Process(double delta)
        {
            if (!Running)
                return;
            if (!ReferenceEquals(Search.Lobby, seen))
            {
                seen = Search.Lobby;
                Heard(seen);
                if (!Running)
                    return;
            }
            if (Owner && Code.Length != 0 && !Starting)
            {
                Waited += delta;
                bool sides = Blue > 0 && Orange > 0;
                if (sides && ((Present >= Expected && Waited >= sureT - EPS_S) || Waited >= JOIN_S - EPS_S))
                    StartNow();
                else if (Waited >= JOIN_S - EPS_S)
                {
                    GiveUp();
                    return;
                }
            }
            Search.Process(delta);
        }

        // a wait answer: who is in; the owner's first one has the room's code
        void Heard(GDict lobby)
        {
            if (lobby.Get("members") is List<object> members)
            {
                int blue = 0, orange = 0;
                foreach (object o in members)
                {
                    if (!(o is GDict m))
                        continue;
                    if (WholeOf(m.Get("team")) >= 1)
                        orange++;
                    else
                        blue++;
                }
                Blue = blue;
                Orange = orange;
                Present = blue + orange;
            }
            if (!Owner || Code.Length != 0 || Kind == "paid")
                return;
            string code = lobby.Get("code") as string;
            if (!IsCode(code))
                return;
            Code = code;
            Waited = 0;
            Search.Start(CodeBody(code, Team, false, outfit));
            seen = Search.Lobby;
            CodeReady?.Invoke(this);
        }

        void StartNow()
        {
            Starting = true;
            Search.Start(CodeBody(Code, Team, true, outfit));
        }

        void GiveUp()
        {
            Running = false;
            err = NOBODY;
            Search.Leave();
            Failed?.Invoke(this);
        }

        void OnSeated(MatchSeat seat)
        {
            if (!Running)
                return;
            Running = false;
            Search.AskForS = 0;                  // (the match's own reconnects: as every other match's)
            Search.PassingMaxS = MatchSearch.RETRY_MAX_S;
            Found?.Invoke(this);
        }

        void OnFailed(string why)
        {
            if (!Running)
                return;
            Running = false;
            Search.Leave();                      // (an owner's room goes at once: its players hear "code" on their next ask)
            Failed?.Invoke(this);
        }

        // ------------------------------------------------------------------------------------- the bodies (TICKETS)

        /// The owner's first ask: {code: "new", proto, numbers, rules?, outfit?} (rules: RoomRules.Text, the server's
        /// RULES_TEXT_MAX at most; none for a room without rules).
        public static GDict NewBody(GDict rules, string outfit)
        {
            GDict b = BaseBody(outfit);
            b["code"] = "new";
            if (rules != null && !rules.IsEmpty())
                b["rules"] = RoomRules.Text(rules);
            return b;
        }

        /// The asks with the room's code: {code, team, proto, numbers, start?, outfit?} (`team` not 0 or 1: none, the
        /// server takes the side with fewer players; start only the owner's).
        public static GDict CodeBody(string code, int team, bool start, string outfit)
        {
            GDict b = BaseBody(outfit);
            b["code"] = code ?? "";
            if (team == 0 || team == 1)
                b["team"] = (long)team;
            if (start)
                b["start"] = true;
            return b;
        }

        /// A paid room's ask: {tid, proto, numbers, outfit?}.
        public static GDict PaidBody(string tid, string outfit)
        {
            GDict b = BaseBody(outfit);
            b["tid"] = tid ?? "";
            return b;
        }

        static GDict BaseBody(string outfit)
        {
            var b = new GDict();
            b["proto"] = (long)MatchProtocol.Proto;
            b["numbers"] = (long)MatchProtocol.Numbers;
            if (!string.IsNullOrEmpty(outfit))
                b["outfit"] = outfit;
            return b;
        }

        /// A JSON number as a whole number (GodotJson: a long, or a double), 0 for anything else.
        public static long WholeOf(object v) => v is long n ? n : v is double d && !double.IsNaN(d) ? (long)Math.Max(Math.Min(d, 1e9), -1e9) : 0L;

        /// A room's code: 6 digits.
        public static bool IsCode(string s)
        {
            if (s == null || s.Length != 6)
                return false;
            foreach (char ch in s)
                if (ch < '0' || ch > '9')
                    return false;
            return true;
        }
    }

    /// The room tickets' entry points for the other lanes, and their texts (the Godot game's, from cloud.gd room_start,
    /// group_start and group_duel and lobby_friends.gd's duel notices).
    public static class RoomTickets
    {
        /// The room screens' title over a START that did not go (RoomsFlow), and a room player's.
        public const string CANNOT_START = "CANNOT START";
        /// room_start: only the room's host starts it.
        public const string ONLY_HOST = "ONLY THE HOST CAN START";
        public const string CUSTOM_ROOM = "CUSTOM ROOM";
        public const string BOTH_TEAMS = "BOTH TEAMS NEED A PLAYER";
        public const string TOO_MANY = "TOO MANY PLAYERS FOR ONE %s TEAM";
        public const string CANNOT_REACH = "%s CANNOT BE REACHED RIGHT NOW";
        public const string OTHER_PLAYER = "THE OTHER PLAYER";
        /// _on_net_invite_failed: a duel this phone took, an accepted challenge or a SOLO room's 1 vs 1 that never got going.
        public const string DUEL_CANCELLED = "DUEL CANCELLED";
        public const string NOT_REACHED = "%s could not be reached: the duel did not start.";
        /// RoomsHooks.StartMatch's words when nothing can start an online match here.
        public const string NOT_READY = "THE ONLINE MATCH IS NOT READY IN THIS BUILD";

        /// The app's lobby search side (App/MatchmakeHooks.cs).
        public static LobbyOnline Online;

        /// The room this phone made has its code (kind, code): LobbyOnline.Codes.cs sends it to its players.
        public static event Action<string, string> CodeReady;

        /// A room ticket ended without a seat (kind, the notice's text; "" when nothing is said): the room page gives its
        /// START back (RoomsHost.TicketEnded, as room_page.gd follow_status does once the room's status is ok again).
        public static event Action<string, string> Ended;

        /// The owner's phone sent this room's code (an accepted challenge's, a DUEL's, a group's, a custom room's:
        /// CodeRelay.CodeHeard, LobbyOnline.CodeHeard): this phone asks for its place, `team` 0 or 1 (-1: its place in the
        /// room or group; a duel's and a challenge's other side is 1), `other` the owner's name for the notices. "" when it
        /// asks, else why not.
        public static string Join(string kind, string code, int team = -1, string other = "") =>
            Online != null ? Online.JoinRoom(kind, code, team, other) : NOT_READY;

        /// The player this phone challenged accepted (the Cloud's "acc": CodeRelay.ChallengeTaken,
        /// LobbyOnline.ChallengeTaken): the challenger's room, the other player on team 1. "" when it goes, else why not.
        public static string Challenge(string other) => Online != null ? Online.StartChallenge(other) : NOT_READY;

        /// The players the match server has in the running room ({code, owner, members: [{name, team, owner}]}; {}
        /// before its first answer or with no room ticket).
        public static GDict Lobby() => Online != null ? Online.RoomLobby() : new GDict();

        internal static void TellCode(string kind, string code) => CodeReady?.Invoke(kind, code);

        internal static void TellEnded(string kind, string why) => Ended?.Invoke(kind, why);

        /// Tests: nothing hooked.
        public static void ResetForTests()
        {
            Online = null;
            CodeReady = null;
            Ended = null;
        }
    }

    /// LobbyOnline's room tickets (the file's head).
    public sealed partial class LobbyOnline
    {
        const double PAID_POLL_S = 0.5;      // a paid room's START is looked for this often (Cloud.RoomStartedCode allocates)
        const double ROOM_END_S = 1.0;       // THE HOST CLOSED ROOM after its START is said this long after no ticket of it runs (over PAID_POLL_S)
        RoomTicket room;
        double paidT;
        string paidAsked = "";
        string ticketRoom = "";              // the custom room (its ID) whose match the "room" or "paid" ticket is for
        bool askedAtClose;                   // its host closed it and this phone asked for its seat at once
        double roomEndT;

        /// The room ticket (null before the first, and after its seat went to the match).
        public RoomTicket Room => room;

        /// Whether a room ticket runs (a match is starting).
        public bool RoomBusy() => room != null && room.Running;

        /// RoomsHooks.TicketStart (cloud.gd room_start's match, after social's checks): a paid room's {tid}, else the free
        /// room's ticket with its rules and the host's team. "" when it goes, else why not.
        public string TicketStart()
        {
            Cloud c = cloudOf();
            if (c == null || lobby == null)
                return RoomTickets.NOT_READY;            // (TODO(lobby): the lobby attaches itself when it shows)
            if (c.Group.IsEmpty() || !InRoom() || !string.Equals(c.Group.Get("leader") as string, c.MyId, StringComparison.Ordinal))
                return RoomTickets.ONLY_HOST;            // (room_start: in a room, and its host; a host's room has its code)
            string otherApp = OtherApp(c);              // [sp-e2e] a player of the Godot game never asks (LobbyOnline.Apps.cs)
            if (otherApp.Length != 0)
                return otherApp;
            if (RoomBusy() || c.InSession || c.SessionMulti)
                return TeamSearch.STARTING_TEXT;
            long size = GV.Int(c.Group.Get("size", 1L));
            if (c.RoomTid.Length != 0)
            {
                RoomTicket p = NewRoomTicket();
                if (p == null)
                    return ServerApi.CLOSED_TEXT;
                ticketRoom = c.RoomCode;
                var paid = new GDict { ["tid"] = c.RoomTid, ["role"] = "host", ["code"] = c.RoomCode, ["size"] = size };
                double left = 0;
                if (Services.TryGet(out ServerApi api) && string.Equals(api.Paid.Get("tid") as string, c.RoomTid, StringComparison.Ordinal))
                {
                    api.SeatAsked();
                    left = api.SeatLeft();
                    paid = api.Paid;
                }
                p.Paid(paid, left > 0 ? left : ServerApi.SEAT_S, RoomRulesNow(c, ticketRoom), Searches.Outfit(Game), true);
                return "";
            }
            bool solo = size <= 1;
            int expected = solo ? 2 : Members(c).Count;
            string other = OnlyOther(c, out int others);     // (it may leave the room for the match first)
            if (others == 0)
                other = GV.Str(c.RoomGuest.Get("name", ""));  // (a SOLO room's player on its way in)
            return OwnRoom("room", c.RoomRules, solo ? 0 : MyTeam(c), expected, (int)size, other);
        }

        /// RoomTickets.Join: a room player's ticket (a running one for another code gives way, but not a paid challenge's, whose
        /// fees are in that match, nor a cup's; the searches stop: NewRoomTicket).
        public string JoinRoom(string kind, string code, int team, string other)
        {
            if (!RoomTicket.IsCode(code))
                return ServerApi.ErrText("code");
            if (RoomBusy())
            {
                if (string.Equals(room.Code, code, StringComparison.Ordinal))
                    return "";
                if (room.Kind == "paid" || room.Kind == RoomTicket.CUP)
                    return TeamSearch.STARTING_TEXT;
                room.Stop();
            }
            Cloud c = cloudOf();
            long size = c != null ? GV.Int(c.Group.Get("size", 1L)) : 1;
            if (team != 0 && team != 1)
                team = kind == "duel" || kind == "challenge" || (c != null && c.InRoom() && size <= 1) ? 1 : MyTeam(c);
            RoomTicket t = NewRoomTicket();
            if (t == null)
                return ServerApi.CLOSED_TEXT;
            ticketRoom = c != null && c.InRoom() ? GV.Str(c.Group.Get("room", "")) : "";
            t.Join(kind, code, team, (int)size, Searches.Outfit(Game), other);
            return "";
        }

        /// RoomTickets.Challenge: an accepted challenge's room (the challenger's).
        public string StartChallenge(string other)
        {
            Cloud c = cloudOf();
            if (RoomBusy() || (c != null && (c.InSession || c.SessionMulti)))
                return TeamSearch.STARTING_TEXT;
            return OwnRoom("challenge", null, 0, 2, 1, other);
        }

        /// The running room's last wait answer (RoomTickets.Lobby).
        public GDict RoomLobby() => room != null && room.Running ? room.Search.Lobby : new GDict();

        // this phone's room: "" when its ticket goes
        string OwnRoom(string kind, GDict rules, int team, int expected, int size, string other)
        {
            if (RoomBusy())
                return TeamSearch.STARTING_TEXT;
            RoomTicket t = NewRoomTicket();
            if (t == null)
                return ServerApi.CLOSED_TEXT;
            Cloud c = cloudOf();
            ticketRoom = c != null && c.InRoom() ? GV.Str(c.Group.Get("room", "")) : "";
            t.Own(kind, rules, team, expected, size, Searches.Outfit(Game), other);
            return "";
        }

        // a new room ticket: the QUICK MATCH and DUO / SQUAD searches stop first (_group_launch_with's and _on_gstart's
        // _mm_stop, search_needed 0: one ticket at a time on the match server; the {leave: true} goes out before the
        // room's first ask, ServerApi sending one call at a time)
        RoomTicket NewRoomTicket()
        {
            MatchSearch s = newSearch();
            if (s == null)
                return null;
            quick?.Stop();
            StopTeam(cloudOf());
            ForgetRoom();
            ticketRoom = "";
            askedAtClose = false;
            room = new RoomTicket(s);
            room.CodeReady += OnRoomCode;
            room.Found += OnRoomFound;
            room.Failed += OnRoomFailed;
            return room;
        }

        void ForgetRoom()
        {
            if (room == null)
                return;
            room.CodeReady -= OnRoomCode;
            room.Found -= OnRoomFound;
            room.Failed -= OnRoomFailed;
            room = null;
        }

        void OnRoomCode(RoomTicket t) => RoomTickets.TellCode(t.Kind, t.Code);

        /// LobbyFriends._on_net_session for a room's seat: busy while this lobby loads a match already (_match_loading),
        /// and for a 1 vs 1 while START is greyed (a team match's, session_multi, is taken then: a member's START is
        /// greyed); the match's rules (Game.room_rules: the room's, none for a duel or a group), the paid challenge marked
        /// as this match's (Server.match_starting), the room kept for after the match (room_keep: on_lobby_ready's
        /// room_resume opens it again) and then left (close_room, leave_join), the seat handed to the match scene.
        void OnRoomFound(RoomTicket t)
        {
            ISearchLobby l = lobby;
            bool multi = t.Kind == "group" || t.Kind == "paid" || t.Kind == RoomTicket.CUP || (t.Kind == "room" && t.Size > 1);   // (a paid seat is never given back: its fee is in the match)
            if (l == null || matchLoading || (l.StartDisabled && !multi))
            {
                t.Search.Leave();
                ForgetRoom();
                return;
            }
            Cloud c = cloudOf();
            var game = Game;
            if (game != null)
            {
                game.TeamMatch = Searches.SeatMatch(t.Search.Seat, OtherPlayer(t, c));
                game.RoomRules = t.Owner && t.Kind == "room" ? t.Rules.Duplicate()
                    : t.Kind == "room" ? RoomRulesNow(c, ticketRoom) : t.Kind == "paid" ? PaidRules(t, c) : new GDict();
            }
            if (t.Kind == "paid" && Services.TryGet(out ServerApi api))
                api.SeatFound(t.Challenge);      // (the challenge's own ticket alone: a friend's 1 vs 1 taken in its room is not its match)
            if (c != null)
            {
                c.SayRoomNotice(false);          // (the host closed the room for this match: nothing to say)
                c.RoomKeep();                    // (a room's match: the same room again after it, on_lobby_ready)
                c.CloseRoom();
                c.LeaveJoin();
            }
            if (t.Kind == "duel")
                duelWith = "";                           // (taken: no DUEL_NOT_TAKEN after its match)
            GroupSeat = t.Kind == "group" || t.Kind == "duel" ? t.Search : null;   // (unity/sp-start: PLAY AGAIN TOGETHER's)
            Searches.Hand(t.Search);
            ForgetRoom();
            UiKit.Play("match_found", FOUND_DB);
            matchLoading = true;
            l.LoadMatch(true);
        }

        /// A room ticket that ended without a seat: the group's match over (_multi_abort: its status back to idle), the
        /// paid result back to the phones' votes (RoomsHooks.EndMatch), and the notice the Godot game gave (a duel's in
        /// DuelWaiting; a room player's or group member's end is silent, as _multi_abort's).
        void OnRoomFailed(RoomTicket t)
        {
            ForgetRoom();
            GroupMatchOver(cloudOf());
            if (heldRoom.Length != 0 && t.Kind == "challenge" && t.Err == "version")
            {
                cloudOf()?.RefuseChallengeRoom();     // (this phone's game is the older one: the other phone hears that, ANOTHER VERSION)
                heldRoom = "";
            }
            if (t.Kind == "paid" && Services.TryGet(out ServerApi api))
            {
                api.SeatOver(true);
                RoomsHooks.EndMatch(api);
            }
            string err = t.Err;
            string title = RoomTitle(t);
            string why = string.Equals(err, "banned", StringComparison.Ordinal) ? Searches.BannedText(t.Search.BanUntil) : RoomWhy(t, err);
            bool otherVersion = t.OtherVersionName.Length != 0 && NobodyCame(err);
            if (otherVersion)
            {
                why = OtherVersionText(t.OtherVersionName);     // (_multi_abort: numbers_clash was the reason)
                duelWith = "";
            }
            RoomTickets.TellEnded(t.Kind, why);
            if (otherVersion)
            {
                SayOtherVersion(t.OtherVersionName, why, false);
                return;
            }
            ISearchLobby l = lobby;
            if (l == null || l.Dialogs == null || l.StartDisabled)
                return;
            if (string.Equals(err, "version", StringComparison.Ordinal))
            {
                CoinsPage.UpdatePanel(l.Dialogs);
                return;
            }
            if (string.Equals(err, "banned", StringComparison.Ordinal))
            {
                BanNotice.ShowOver(l.Root, t.Search.BanUntil, t.Search.BanLevel, t.Search.BanReason);   // why, until when
                return;
            }
            if (!TellCup(t, why) && why.Length != 0)
                NoticeOverRooms(l.Dialogs, title, why);          // (room_page.gd tell: a room's page comes back after it)
        }

        static bool NobodyCame(string err) => err == RoomTicket.NOBODY || err == "sides" || err == "code";

        static string RoomTitle(RoomTicket t)
        {
            switch (t.Kind)
            {
                case "duel":
                    return t.Owner ? DUEL_TITLE : RoomTickets.DUEL_CANCELLED;
                case "challenge":
                    return RoomTickets.DUEL_CANCELLED;
                case "group":
                    return TeamTitle(t.Size);
                default:
                    if (SoloRoom(t) && NobodyCame(t.Err))
                        return RoomTickets.DUEL_CANCELLED;   // (start_room_match's invite that never got there)
                    return t.Owner ? RoomTickets.CANNOT_START : RoomTickets.CUSTOM_ROOM;
            }
        }

        // the host of a SOLO room (start_room_match: its guest invited to a 1 vs 1)
        static bool SoloRoom(RoomTicket t) => t.Kind == "room" && t.Owner && t.Size <= 1;

        // the notice's text ("" none: the duel's own notice, a player's silent end)
        static string RoomWhy(RoomTicket t, string err)
        {
            if (!NobodyCame(err))
                return t.Kind == "paid" ? RoomTexts.NoSeatText(Searches.FailText(err), err == "player") : Searches.FailText(err);
            switch (t.Kind)
            {
                case "duel":
                    return t.Owner ? "" : GStr.Format(RoomTickets.NOT_REACHED, OtherName(t));
                case "challenge":
                    return GStr.Format(RoomTickets.NOT_REACHED, OtherName(t));
                default:
                    if (SoloRoom(t))
                        return GStr.Format(RoomTickets.NOT_REACHED, OtherName(t));
                    return t.Owner ? RoomTickets.BOTH_TEAMS : "";
            }
        }

        // the other player of a 1 vs 1's match card (Searches.SeatMatch takes it for a seat of one a side alone), where this
        // phone knows its name: the ticket's; else the only other one in the room or group; else the host's, once it closed
        // the room for its match (a paid room's ticket has none); "" not known
        string OtherPlayer(RoomTicket t, Cloud c)
        {
            if (t.Other.Length != 0 && !string.Equals(t.Other, RoomTickets.OTHER_PLAYER, StringComparison.Ordinal))
                return t.Other;
            if (c == null)
                return "";
            string name = OnlyOther(c, out int others);
            return others == 0 ? GV.Str(c.RoomClosedForMatch(ticketRoom).Get("host", "")) : name;
        }

        // the name of the only other player in the room or group ("": none, or more than one), and how many others there are
        static string OnlyOther(Cloud c, out int others)
        {
            string name = "";
            others = 0;
            foreach (object o in Members(c))
            {
                if (!(o is GDict m) || string.Equals(m.Get("id") as string, c.MyId, StringComparison.Ordinal))
                    continue;
                others++;
                name = GV.Str(m.Get("name", ""));
            }
            return others == 1 ? name : "";
        }

        static string OtherName(RoomTicket t) => t.Other.Length != 0 ? t.Other : "PLAYER";

        // ------------------------------------------------------------------------------------- every frame

        // the room ticket, a paid room's START reaching this phone (every PAID_POLL_S), the invites over a bare lobby
        void ProcessRooms(Cloud c, double delta)
        {
            if (c != null)
                FollowRoomEnd(c, delta);
            if (room != null && room.Running)
                room.Process(delta);
            paidT += delta;
            if (paidT >= PAID_POLL_S)
            {
                paidT = 0;
                if (c != null)
                    FollowPaidStart(c);
            }
            if (lobby != null && lobbyInPanel && Services.TryGet(out ServerApi api) && api.Invites.Count > 0)
                PaidInvitePopup.Process(lobby, api, BusyForInvites(c, api));
        }

        /// The custom room and its match on the way. Out of the room of a free match's ticket: a player whose host closed it
        /// goes on asking (the host closes its room as its own seat comes; this phone's comes with its next ask, which goes at
        /// once then, or "code" when there was none), any other way out (LEAVE, a KICK; the host's own CLOSE ROOM, whose
        /// players' tickets then end) ends the ticket too, quietly: nobody is taken into a match of a room it left. The host's
        /// waits for the players still in the room (AwaitPlayers). A paid room's ticket goes on (its fees are in the match: the
        /// server seats the roster). THE HOST CLOSED ROOM after the START (Cloud.HeldRoomNotice) is dropped with a match
        /// loading here, and said once no ticket has run for ROOM_END_S. Allocates nothing.
        void FollowRoomEnd(Cloud c, double delta)
        {
            RoomTicket t = room;
            bool held = c.HeldRoomNotice().Length != 0;
            bool free = t != null && t.Running && ticketRoom.Length != 0 && string.Equals(t.Kind, CodeRelay.ROOM, StringComparison.Ordinal);
            bool inIt = free && c.InRoom() && string.Equals(GV.Str(c.Group.Get("room", "")), ticketRoom, StringComparison.Ordinal);
            if (free && !inIt && (t.Owner || !held))
            {
                t.Stop();
                ForgetRoom();
                RoomTickets.TellEnded(CodeRelay.ROOM, "");
            }
            else if (inIt && t.Owner)
                AwaitPlayers(c, t);
            else if (held && !askedAtClose && t != null && t.Running && !t.Owner && t.Search.State == MatchSearchState.Waiting)
            {
                askedAtClose = true;
                t.Search.Again();
            }
            if (!held || lobby == null || RoomBusy())
            {
                roomEndT = 0;
                return;
            }
            roomEndT += delta;
            if (!matchLoading && roomEndT < ROOM_END_S)
                return;
            roomEndT = 0;
            c.SayRoomNotice(!matchLoading);
        }

        // the players in the host's room now, on their sides, for its ticket's wait (RoomTicket.Await; until its START went
        // nobody new comes in and no place changes: Cloud's RoomStarted). SOLO: the host and its player, in the room or on its
        // way in (Cloud.RoomGuest). Allocates nothing.
        static void AwaitPlayers(Cloud c, RoomTicket t)
        {
            int blue = 0, orange = 0;
            foreach (object o in Members(c))
            {
                if (!(o is GDict m) || t.IsOther(m.Get("id") as string))
                    continue;
                if (RoomTicket.WholeOf(m.Get("team")) >= 1)
                    orange++;
                else
                    blue++;
            }
            if (t.Size <= 1)
            {
                orange = blue + orange > 1 || !c.RoomGuest.IsEmpty() ? 1 : 0;
                blue = 1;
            }
            t.Await(blue, orange);
        }

        /// A paid room's player: its room's START came (Cloud.RoomStartedCode is the challenge's room): the challenge's
        /// {tid}, settled by the match server (RefereeResult, as RoomsHooks.StartMatch sets it for the host). Once a
        /// START: a refused one is not asked again until the host's lobby said that START is over (its roster "idle") and
        /// START came again. And a seat still to be had with no ticket on its way (ServerApi.SeatLeft: this lobby shows anew,
        /// or the game's server said that the room has started: the host's too), whatever the room shows.
        void FollowPaidStart(Cloud c)
        {
            if (RoomBusy() || matchLoading || lobby == null || !Services.TryGet(out ServerApi api))
                return;
            string code = c.RoomStartedCode();
            if (code.Length == 0)
                paidAsked = "";
            GDict p = api.Paid;
            string tid = p.Get("tid") as string ?? "";
            if (tid.Length == 0 || api.PaidBound || c.InSession || c.SessionMulti)
                return;
            bool host = string.Equals(p.Get("role") as string, "host", StringComparison.Ordinal);
            string room = p.Get("code") as string ?? "";
            if (!host && room.Length != 0 && string.Equals(c.RoomCode, room, StringComparison.Ordinal))
                return;                              // (a player's challenge is never the room this phone hosts)
            bool start = !host && code.Length != 0 && string.Equals(code, room, StringComparison.Ordinal)
                && !string.Equals(tid, paidAsked, StringComparison.Ordinal);
            if (!start && api.SeatLeft() <= 0.0)
                return;
            RoomTicket t = NewRoomTicket();
            if (t == null)
                return;
            if (start)
            {
                paidAsked = tid;
                api.SeatAsked();
            }
            ticketRoom = room;
            api.PaidResult = new RefereeResult();
            GDict rules = RoomRulesNow(c, room);
            if (rules.IsEmpty() && p.Get("rules") is string said)
                rules = RoomRules.Parse(said);       // (the server's: this phone's room is gone)
            t.Paid(p, api.SeatLeft(), rules, Searches.Outfit(Game), host);
        }

        /// lobby_coins.gd busy_for_invites: this phone is not free for an invite (no Cloud, a room hosted or joined, a
        /// group, a match or a search, a paid challenge, a match loading).
        bool BusyForInvites(Cloud c, ServerApi api)
        {
            if (c == null)
                return true;
            return c.RoomCode.Length != 0 || c.JoinState.Length != 0 || c.InRoom() || c.InGroup() || c.InSession || c.SessionMulti
                || SearchKind().Length != 0 || RoomBusy() || !api.Paid.IsEmpty() || (lobby != null && lobby.StartDisabled);
        }

        // ------------------------------------------------------------------------------------- helpers

        // a paid match's rules: its room's, else (the room gone, its host silent) those this phone had when it asked
        GDict PaidRules(RoomTicket t, Cloud c)
        {
            GDict now = RoomRulesNow(c, ticketRoom);
            return now.IsEmpty() ? t.Rules.Duplicate() : now;
        }

        /// cloud.gd room_rules_now: the room's rules (the host's own, a player's from the host's roster), those of the room
        /// `code` its host closed for this match too; {} out of that room.
        static GDict RoomRulesNow(Cloud c, string code)
        {
            if (c == null)
                return new GDict();
            if (!c.InRoom() || (code.Length != 0 && !string.Equals(GV.Str(c.Group.Get("room", "")), code, StringComparison.Ordinal)))
                return (c.RoomClosedForMatch(code).Get("rules") as GDict ?? new GDict()).Duplicate();
            bool host = string.Equals(GV.Str(c.Group.Get("leader", "")), c.MyId, StringComparison.Ordinal);
            return (host ? c.RoomRules : c.JoinedRules).Duplicate();
        }

        // this phone's team in its group or room (0 BLUE when not known)
        static int MyTeam(Cloud c)
        {
            if (c == null)
                return 0;
            foreach (object o in Members(c))
                if (o is GDict m && string.Equals(m.Get("id") as string, c.MyId, StringComparison.Ordinal))
                    return RoomTicket.WholeOf(m.Get("team")) >= 1 ? 1 : 0;
            return 0;
        }

        // the group's accounts (its members' ids: the relay id is the account's)
        static List<string> GroupIds(Cloud c)
        {
            var ids = new List<string>();
            foreach (object o in Members(c))
                if (o is GDict m && m.Get("id") is string id && id.Length != 0)
                    ids.Add(id);
            return ids;
        }
    }
}
