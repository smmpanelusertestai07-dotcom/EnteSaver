// online lane: Assets/WolfArena/Scripts/Server/MatchSearch.cs, assembly WolfArena.Server (engine-free).
// The phone's search for a seat in an online match on the match server: wa-api's POST /v1/match/ticket
// (server/src/match.js ticket(); design/MATCH_SERVER.txt TICKETS and MATCHMAKING), sent through the game's one signed
// queue (ServerApi.Request: WA1 signed with the phone's key, a 401 "hello" answered by a hello and the call again, a
// 409 "ts" sent again with a newer time, the LiveWrites gate of PLAN 2.6: a dev or test build sends it only to a test
// server). The Godot game has no such search (its online matches were phone to phone): this is the design's phone side.
//
// HOW IT IS USED (the online match's scene, each frame):
//   Quick(mode, proto, numbers)  a quick match (1 SOLO, 2 DUO, 3 SQUAD, 4 BR) for this protocol and numbers
//                                (MatchProtocol.Proto and Numbers: the caller's, as Server never references
//                                Net.Protocol), with a new q; the first ask goes at once
//   Process(delta)               the next ask once its time came
//   State, Seat                  Seated: the room, slot, team, mode, url and ticket wa-api gave (Seated tells it once)
//   Leave()                      the search given up: {leave: true} (out of the queue, a custom room and the seat)
//   Again()                      a fresh ticket for the same seat (the same q: RECONNECT after a ticket's 120 s)
//   Resume(fields, q)            the seat a closed app had: its saved fields and q (MatchResume), a fresh ticket
//
// THE SEARCH (MATCHMAKING): "the phone makes a random q (1 to 64 of A-Z a-z 0-9 _ -) and asks with it every retry_ms
// (2 s) until it gets a seat {room, slot, team, mode}; a player not heard from for 10 s waits no more. A seat is kept
// 45 min: an ask with the same q gets the same seat again; an ask with another q is a new search and gives the seat
// up." So one q a search (Q_LEN characters of the 64, from the system's random numbers), every ask with it; a wait
// answer's retry_ms is when the next goes (RETRY_S when it gives none, kept to RETRY_MIN_S .. RETRY_MAX_S: a broken
// answer never makes the phone ask in a tight loop or stop asking). One ask out at a time.
//
// THE ANSWERS (TICKETS): a seat {room, slot, team, mode, url, ticket}: Seated (one that is not of that form: Failed
// "match_off", as wa-api's own check of the host's answer says it); a wait {wait, retry_ms, waiting | code, owner,
// members}: Waiting (Lobby keeps the answer for the screen); {left}: the answer to Leave. The errors: "net" (no
// answer: ServerApi's word), 503 "full" and "match_off", 429 "slow" are passing: the same q again after a wait that
// doubles from RETRY_S up to RETRY_MAX_S (never past GIVE_UP_S), and a passing error that comes when no answer has moved
// the search on (a seat or a wait) for GIVE_UP_S of the frames' time ends the search with that word (the matchmaker has
// forgotten a phone it has not heard from for 10 s by then; a build whose calls never leave, LiveWrites off and no test
// server, gives up after GIVE_UP_S with "net", having sent nothing); both waits are a search's own to set (AskForS,
// PassingMaxS: a paid room's seat is asked for as long as the match server keeps it). Every other error ends it at
// once (Failed, Err): 403 "banned" (BanUntil: unix s, 0 for good; BanLevel), 409 "version" (another protocol or
// numbers: an update is needed), 400 "bad" / "group", 403 "player" / "owner", 404 "none" / "code", 409 "state" /
// "sides", and ServerApi's own "closed", "blocked" and "server_full" (this phone's account cannot ask).
//
// WHOM IT MAY MEET: every ask says the player's block list and, for a quick match, DUEL CHALLENGES FROM (MatchMeeting.cs).
//
// THE MAP: every ask says which maps this game has (Maps.Ids, MAPS_KEY), so the match server never seats it on one it
// has not got; the seat names the room's map (Seat.Map; the room's WELCOME has the last word). A search for one map names
// that one alone (Quick's `maps`: the big map's, BaySearch), in its own fields, so a way back asks for the same.
//
// THE TICKET is a secret for its 120 s (MatchSocket.cs's head): it is kept in Seat only, for MatchSocket's HELLO (and a
// reconnect), and nothing here logs, prints or writes it (MatchSeat.ToString leaves it out).
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;

namespace WolfArena.Server
{
    /// A seat in a match room as wa-api gave it (POST /v1/match/ticket).
    public sealed class MatchSeat
    {
        /// The room's id (1 to 64 of A-Z a-z 0-9 _ -: q-... for quick rooms, c-... custom, t-... paid).
        public string Room = "";
        /// The player's slot (side 0 the even ones, side 1 the odd ones), its team and the room's mode (1 .. 4).
        public int Slot, Team, Mode;
        /// wss://<host>/v1/match/<room> (ws://127.0.0.1 only from a local wa-api: MatchSocket.AllowLocalWs).
        public string Url = "";
        /// The ticket: HELLO carries it as it is (MatchSocket.Connect). A secret: never logged, printed or written.
        public string Ticket = "";
        /// Whom the match card of a quick 1 vs 1, DUO or SQUAD names, as the server says it, not cleaned: a player of the
        /// other side, and a teammate ("": nobody there has a name, every other room's seat, a server from before it).
        public string Vs = "", With = "";
        /// The map the room plays (Maps' number), as the seat names it: the first arena when it names none.
        public int Map = Maps.First;

        /// The seat without its ticket (for the log).
        public override string ToString()
        {
            return "seat " + Slot.ToString(System.Globalization.CultureInfo.InvariantCulture) + " team "
                + Team.ToString(System.Globalization.CultureInfo.InvariantCulture) + " mode "
                + Mode.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + (Map != Maps.First ? " map " + Map.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") + " in " + Room;
        }
    }

    /// Where a search is (MatchSearch.State).
    public enum MatchSearchState : byte
    {
        Idle = 0,               // no search (none started, given up or left)
        Asking = 1,             // an ask is out
        Waiting = 2,            // the next ask waits for its time (a wait answer, or a passing error)
        Seated = 3,             // a seat came: Seat
        Failed = 4,             // over: Err says why
    }

    /// The phone's search for a seat in an online match (see the file's head).
    public sealed class MatchSearch
    {
        /// wa-api's route (server/src/match.js TICKET_PATH).
        public const string TICKET_PATH = "/v1/match/ticket";
        /// The design's retry_ms (MATCHMAKING: 2 s) when an answer gives none; the first wait after a passing error.
        public const double RETRY_S = 2.0;
        /// A retry_ms is taken within these (and a passing error's doubled wait stops at the longest).
        public const double RETRY_MIN_S = 0.5;
        public const double RETRY_MAX_S = 30.0;
        /// A passing error when no answer moved the search on (a seat or a wait) for this long: Failed.
        public const double GIVE_UP_S = 20.0;
        /// A q's length and its letters (MATCHMAKING: 1 to 64 of A-Z a-z 0-9 _ -; 24 of the 64 is 144 random bits).
        public const int Q_LEN = 24;
        public const string Q_CHARS = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-";
        /// The errors a search goes on after (the file's head).
        public static readonly IReadOnlyList<string> PASSING = new[] { "net", "full", "match_off", "slow" };
        /// The longest room id (the hosts' ROOM_ID) and ticket (HELLO's) a seat may carry.
        public const int ROOM_MAX = 64;
        public const int TICKET_MAX = 1024;
        /// [sp-e2e] KEEPING THE TWO GAMES APART: every ask says it comes from this port ("app": "unity"; the Godot game's
        /// say no "app"), for the match server to seat this port's players only with this port's (a quick room's bucket,
        /// a custom room's code, a paid room's roster) and to refuse another app's room with 409 "other_app" (the
        /// server's half: wa-api's askOfBody reads only the fields it knows, so until it reads this one nothing changes).
        /// The same marker as the relay groups' (Net.Protocol's GroupApps.APP_KEY / GroupApps.APP: Cloud.Apps.cs).
        public const string APP_KEY = "app";
        public const string APP = "unity";
        /// [sp-e2e] The refusal of a room of the other game (the server's half: 409 "other_app").
        public const string OTHER_APP_ERR = "other_app";
        /// THE MAP: the ask's list of the maps this game has, and the seat's map (server/match/src/core/maps.js).
        public const string MAPS_KEY = "maps";
        public const string MAP_KEY = "map";
        // a time is up within this (sums of frame times never land on it exactly)
        const double EPS_S = 1e-6;

        readonly Action<GDict, Action<ServerReply>> post;
        readonly Func<string> newQ;
        GDict ask = new GDict();             // the ask's fields but q
        double waitS;                        // Waiting: the time to the next ask
        double backoffS;                     // the next passing error's wait
        double sinceProgressS;               // the frames' time since the last answer that moved the search on (or its start)
        double sinceStartS;                  // the frames' time since its start (AskForS)
        int search;                          // this search's number: an answer to an earlier one is dropped

        /// A search through the game's ServerApi (its signed queue).
        public MatchSearch(ServerApi api) : this((body, done) => api.AskTicket(body, done)) { }

        /// A search whose asks go through `post` (the body, then done(reply) once, as ServerApi.Request answers); `newQ`
        /// makes each search's q (null: NewQ, the system's random numbers).
        public MatchSearch(Action<GDict, Action<ServerReply>> post, Func<string> newQ = null)
        {
            this.post = post ?? throw new ArgumentNullException(nameof(post));
            this.newQ = newQ ?? NewQ;
        }

        // ------------------------------------------------------------------------------------- what it says

        public MatchSearchState State { get; private set; }
        /// The seat (Seated), else null.
        public MatchSeat Seat { get; private set; }
        /// This search's q ("" before the first).
        public string Q { get; private set; } = "";
        /// Why the search failed (Failed), else the last passing error ("" none): wa-api's err, or ServerApi's "net".
        public string Err { get; private set; } = "";
        /// 403 "banned": until when (unix s; 0 for good) and its level (Err "banned").
        public long BanUntil { get; private set; }
        public long BanLevel { get; private set; }
        /// 403 "banned": why, the server's reason code (aim, tamper, or the owner's: cheat, abuse_chat, ...; "" when it
        /// sent none or not a code): BanWords.Why says it.
        public string BanReason { get; private set; } = "";
        /// The last wait answer as it came (waiting, or a custom room's code, owner and members), for the screen.
        public GDict Lobby { get; private set; } = new GDict();
        /// How long this search asks on through passing errors, seconds from its start, whatever answers came between (set before
        /// its first ask; a paid room's: RoomTicket.Paid). 0: GIVE_UP_S from the last answer that moved it on, as every other's.
        public double AskForS { get; set; }
        /// RETRY_MAX_S as this search takes it for its waits after a passing error.
        public double PassingMaxS { get; set; } = RETRY_MAX_S;
        /// Asks sent in this search.
        public int Asks { get; private set; }
        /// The time to the next ask while Waiting (seconds).
        public double WaitS => waitS;

        /// A seat came (once a search; Again's seat too).
        public event Action<MatchSeat> Seated;
        /// The search failed (Err).
        public event Action<string> Failed;

        // ------------------------------------------------------------------------------------- the search

        /// A new quick match search: {q, mode, proto, numbers, group?, outfit?} (TICKETS), the first ask at once.
        /// `group`: the accounts of the player's group, itself in it (null: none); `outfit`: its outfit id ("" none);
        /// `maps`: the only maps it is for (null: all this game has).
        public void Quick(int mode, int proto, int numbers, IList<string> group = null, string outfit = "", IReadOnlyList<int> maps = null)
        {
            var body = new GDict();
            body["mode"] = (long)mode;
            body["proto"] = (long)proto;
            body["numbers"] = (long)numbers;
            if (group != null && group.Count > 0)
            {
                var list = new List<object>();
                foreach (string id in group)
                    list.Add(id);
                body["group"] = list;
            }
            if (!string.IsNullOrEmpty(outfit))
                body["outfit"] = outfit;
            if (maps != null)
                body[MAPS_KEY] = MapIds(maps);
            Start(body);
        }

        /// A new search with these fields besides q (a quick match's, a custom room's {code, team?, rules?, start?}, a
        /// paid room's {tid}: TICKETS), the first ask at once.
        public void Start(GDict fields) => StartWith(fields, newQ());

        /// The search for the seat an app that was closed had (MatchResume: RECONNECT's way back after a restart): the
        /// saved fields with the saved q, which wa-api answers with the same seat and a fresh ticket while it keeps it
        /// (45 min); the first ask at once. A q that is not one: Failed "bad".
        public void Resume(GDict fields, string q)
        {
            if (!IsQ(q))
            {
                search++;
                Seat = null;
                Err = "bad";
                State = MatchSearchState.Failed;
                Failed?.Invoke(Err);
                return;
            }
            StartWith(fields, q);
        }

        /// The search's fields besides q (a copy: MatchResume keeps them with the seat).
        public GDict Fields => ask.Duplicate(true);

        void StartWith(GDict fields, string q)
        {
            search++;
            ask = fields != null ? fields.Duplicate() : new GDict();
            ask.Erase("q");
            Q = q;
            Seat = null;
            Err = "";
            BanUntil = 0;
            BanLevel = 0;
            BanReason = "";
            Lobby = new GDict();
            Asks = 0;
            backoffS = RETRY_S;
            sinceProgressS = 0;
            sinceStartS = 0;
            Ask();
        }

        /// A fresh ticket for the seat this search has (the same q: wa-api answers the same seat again), the ask at once.
        /// Nothing without a search (Idle, Failed).
        public void Again()
        {
            if (State == MatchSearchState.Idle || State == MatchSearchState.Failed || State == MatchSearchState.Asking)
                return;
            search++;
            Seat = null;
            sinceProgressS = 0;
            backoffS = RETRY_S;
            Ask();
        }

        /// Each frame: the time since the search last moved on, and the next ask once its time came.
        public void Process(double delta)
        {
            if (State != MatchSearchState.Asking && State != MatchSearchState.Waiting)
                return;
            sinceProgressS += delta;
            sinceStartS += delta;
            if (State != MatchSearchState.Waiting)
                return;
            waitS -= delta;
            if (waitS <= EPS_S)
                Ask();
        }

        /// The search given up: {leave: true} goes (out of the queue, a custom room and the seat, on every host; its
        /// answer changes nothing here) unless nothing was ever asked, and the search is Idle. An answer still out is
        /// dropped.
        public void Leave()
        {
            bool asked = State != MatchSearchState.Idle && Asks > 0;
            Stop();
            if (!asked)
                return;
            var body = new GDict();
            body["leave"] = true;
            post(body, _ => { });
        }

        /// The search forgotten here (nothing sent): Idle, an answer still out dropped.
        public void Stop()
        {
            search++;
            State = MatchSearchState.Idle;
            waitS = 0;
        }

        // ------------------------------------------------------------------------------------- the asks

        void Ask()
        {
            GDict body = ask.Duplicate();
            body["q"] = Q;
            body[APP_KEY] = APP;                // [sp-e2e] this port's players apart from the Godot game's (APP_KEY)
            if (!body.Has(MAPS_KEY))
                body[MAPS_KEY] = MapIds(Maps.Ids);
            // whom this player may meet: its BLOCKED list, DUEL CHALLENGES FROM and, for FRIENDS, its friends, as they are now
            // (MatchMeeting.cs); never in the search's own fields (MatchResume saves those)
            MatchMeeting.Add(body, Services.TryGet(out WolfArena.Save.GameState game) ? game : null);
            // sp-secure: a release build's integrity signals with each ticket ask, for the server to weigh for this match
            // without keeping them, once their switch is on (IntegrityReport.SEND_SIGNALS: off until the owner approves
            // the Privacy Policy's words for them); none in the Editor, the tests and test builds (Diag/IntegritySignals.cs).
            // wa-api's askOfBody reads only the fields it knows.
            IntegrityReport.AddTo(body);
            int mine = search;
            State = MatchSearchState.Asking;
            Asks++;
            post(body, reply =>
            {
                if (mine == search && State == MatchSearchState.Asking)
                    Answer(reply);
            });
        }

        // the maps an ask names (THE MAP)
        static List<object> MapIds(IReadOnlyList<int> maps)
        {
            var ids = new List<object>(maps.Count);
            for (int i = 0; i < maps.Count; i++)
                ids.Add((long)maps[i]);
            return ids;
        }

        void Answer(ServerReply reply)
        {
            GDict data = reply.Data ?? new GDict();
            if (reply.Ok)
            {
                if (GV.Truthy(data.Get("wait", false)))
                {
                    Lobby = data;
                    Err = "";
                    sinceProgressS = 0;
                    backoffS = RETRY_S;
                    Wait(RetryS(data.Get("retry_ms")));
                    return;
                }
                MatchSeat seat = SeatOf(data);
                if (seat == null)
                {
                    Fail("match_off");               // (not a seat's form: as wa-api's own check of the host's answer)
                    return;
                }
                Err = "";
                Seat = seat;
                State = MatchSearchState.Seated;
                Seated?.Invoke(seat);
                return;
            }
            string err = string.IsNullOrEmpty(reply.Err) ? "net" : reply.Err;
            if (err == "banned")
            {
                BanUntil = NumOf(data.Get("until"));
                BanLevel = NumOf(data.Get("level"));
                BanReason = ReasonOf(data.Get("reason"));
            }
            if (!IsPassing(err))
            {
                Fail(err);
                return;
            }
            Err = err;
            double leftS = AskForS > 0 ? AskForS - sinceStartS : GIVE_UP_S - sinceProgressS;
            if (leftS <= EPS_S)
            {
                Fail(err);
                return;
            }
            double wait = Math.Min(backoffS, Math.Max(leftS, RETRY_MIN_S));
            backoffS = Math.Min(backoffS * 2.0, PassingMaxS);
            Wait(wait);
        }

        void Wait(double s)
        {
            State = MatchSearchState.Waiting;
            waitS = s;
        }

        void Fail(string err)
        {
            search++;
            Err = err;
            State = MatchSearchState.Failed;
            Failed?.Invoke(err);
        }

        // ------------------------------------------------------------------------------------- the rules

        /// Whether the search goes on after this error (the file's head).
        public static bool IsPassing(string err)
        {
            foreach (string e in PASSING)
                if (e == err)
                    return true;
            return false;
        }

        /// A wait answer's retry_ms as the next ask's wait in seconds: RETRY_S without a number, else within
        /// RETRY_MIN_S .. RETRY_MAX_S.
        public static double RetryS(object retryMs)
        {
            if (!(retryMs is long || retryMs is double || retryMs is int))
                return RETRY_S;
            double s = GV.Float(retryMs) / 1000.0;
            if (double.IsNaN(s))
                return RETRY_S;
            return Math.Max(RETRY_MIN_S, Math.Min(RETRY_MAX_S, s));
        }

        /// A seat answer's fields, or null when it is not a seat (wa-api's own check: the room 1 to 64 of A-Z a-z 0-9 _ -,
        /// slot and team 0 .. 254, mode 1 .. 4; the url and the ticket texts, the ticket 1 to 1024 characters).
        public static MatchSeat SeatOf(GDict data)
        {
            if (data == null)
                return null;
            string room = data.Get("room") as string;
            string url = data.Get("url") as string;
            string ticket = data.Get("ticket") as string;
            if (!IsRoomId(room) || string.IsNullOrEmpty(url) || string.IsNullOrEmpty(ticket) || ticket.Length > TICKET_MAX)
                return null;
            if (!IsInt(data.Get("slot"), 0, 254, out long slot) || !IsInt(data.Get("team"), 0, 254, out long team)
                || !IsInt(data.Get("mode"), 1, 4, out long mode))
                return null;
            return new MatchSeat
            {
                Room = room, Slot = (int)slot, Team = (int)team, Mode = (int)mode, Url = url, Ticket = ticket, Vs = data.Get("vs") as string ?? "",
                With = data.Get("with") as string ?? "", Map = IsInt(data.Get(MAP_KEY), 1, 255, out long map) ? (int)map : Maps.First,
            };
        }

        /// A q: 1 to 64 of A-Z a-z 0-9 _ - (MATCHMAKING).
        public static bool IsQ(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 64)
                return false;
            foreach (char c in s)
            {
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-'))
                    return false;
            }
            return true;
        }

        /// A room id: 1 to ROOM_MAX of A-Z a-z 0-9 _ - (the hosts' ROOM_ID).
        public static bool IsRoomId(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > ROOM_MAX)
                return false;
            foreach (char c in s)
            {
                if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-'))
                    return false;
            }
            return true;
        }

        /// A new q: Q_LEN of Q_CHARS from the system's random numbers (64 letters: each byte's low 6 bits, even).
        public static string NewQ()
        {
            var bytes = new byte[Q_LEN];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(bytes);
            var chars = new char[Q_LEN];
            for (int i = 0; i < Q_LEN; i++)
                chars[i] = Q_CHARS[bytes[i] & 63];
            return new string(chars);
        }

        // a whole JSON number within lo .. hi (GodotJson gives a long for an integer literal, a double else)
        static bool IsInt(object v, long lo, long hi, out long n)
        {
            n = 0;
            if (v is long l)
                n = l;
            else if (v is double d && d == Math.Floor(d) && !double.IsInfinity(d))
                n = (long)d;
            else
                return false;
            return n >= lo && n <= hi;
        }

        /// A ban's reason code as the server writes them: 1 to 24 of a-z and "_", else "".
        static string ReasonOf(object v)
        {
            if (!(v is string s) || s.Length == 0 || s.Length > 24)
                return "";
            foreach (char c in s)
            {
                if (!((c >= 'a' && c <= 'z') || c == '_'))
                    return "";
            }
            return s;
        }

        static long NumOf(object v)
        {
            if (v is long l)
                return l;
            if (v is double d && !double.IsNaN(d) && !double.IsInfinity(d))
                return (long)d;
            return 0;
        }
    }
}
