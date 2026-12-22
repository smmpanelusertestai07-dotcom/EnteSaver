// scripts/server_api.gd at the pin 19eeff1: PAID CUSTOM's rooms, part 2: the paid challenge this phone is in, from its
// CREATE or JOIN to its match (create_challenge, join_challenge, paid_alive, follow_paid, _start_came, team_of,
// drop_paid, leave_then, match_starting, _mark_started, _forget_played, room_paid, invite_all, roster_from,
// unpaid_names, start_challenge, _beat, beat_ends) and the invites (take_invites, invite_shows, next_invite). Its
// result (result_due, win_team, outcome_line, report_result, _read_prize, page_line, _read_outcome) is PaidResult.cs's,
// behind IPaidResult; the beats' lines here end with "// REFEREE" as that path's do (only the phones' votes need them).
// get_tree().create_timer is CreateTimer (ServerApi.Queue.cs). Not as in Godot (Tools/ported_from/server.txt: "Godot
// bug, not ported"): a value Godot stops on with a script error (String() of a value that is not a text, int() of
// null, a list or a dictionary, bool() of one that is not a number, == of a non-bool with true, `as Array` of a
// non-list) is read as its default here, or its item is left out, and the log says so once; follow_paid writes paid's
// team and players only when they change, and room_paid and next_invite give one empty dictionary for "none", so that
// the code the frame runs allocates nothing (PLAN 2.9).
// Not at the pin: G1, the paid guard (lane GPG's Godot fix: server_api.gd bind_match, paid_match_now; the lobby's
// notice): a paid challenge's beats, result and prize banner belong only to the match of its own room. MatchStarting
// binds that match (and only it, also for a challenge already started); _beat, ResultDue and ReportResult (PaidResult.cs:
// one choke point) do nothing unless PaidMatchNow(); a TRAINING or bot match while the challenge is started but unbound
// gets the lobby's notice first (TakePaidNotice). Godot keeps result_due() as the pin has it and asks paid_match_now() at
// its callers; here ResultDue() asks it itself.
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// (_beat_t) The next /beat, s: counts down while the paid match runs (BEAT_S from its start: _mark_started).
        internal double BeatT;

        /// get_tree().current_scene.get_instance_id(): an id of the scene on screen now, a new one each time a scene is
        /// shown again (ServerHost: the active scene's handle). A played challenge is forgotten once a lobby shows whose
        /// id is not the one its match started from (_forget_played). Null: 0 (Godot's tests' client, in no tree).
        public Func<long> CurrentSceneId { get; set; }

        static readonly List<object> NoMembers = new List<object>();
        GDict none = new GDict();                    // room_paid's and next_invite's {} (None())
        bool createOddSaid;                          // the log said once that create_challenge's info had a value it does not read
        bool joinOddSaid;                            // .. join_challenge's card
        bool membersOddSaid;                         // .. the room's members were not a list
        bool inviteOddSaid;                          // .. /v1/lobby's invites had a card left out

        // ------------------------------------------------------------------ the paid challenge

        /// [sp-coins] Not in Godot (Tools/ported_from/unity_only.txt, the paid rooms across apps): the kind of app that asks,
        /// sent as "app" with every paid room's create and join (a request without it comes from the Godot game). A
        /// server that keeps a paid room to the app that made it (its check behind a switch, off for now) refuses a
        /// join from the other one with 409 "other_app" (OTHER_APP: ErrText says it, RoomsFlow.PaidError in a popup).
        public const string APP = "unity";
        public const string OTHER_APP = "other_app";

        /// [sp-coins] A paid room of the other app refused (409 "other_app"): the server's code comes under "err" as each
        /// refusal of http.js fail() does, or under "error" as the paid rooms' contract writes it; either is Err OTHER_APP
        /// here (else the reply as it came: "error" alone reads "net", no answer).
        internal static ServerReply OtherAppRead(ServerReply r)
        {
            if (r == null || r.Ok || r.Err == OTHER_APP || r.Code != 409)
                return r;
            if (!(r.Data?.Get("error") is string e) || e != OTHER_APP)
                return r;
            return new ServerReply { Ok = false, Data = r.Data, Err = OTHER_APP, Code = r.Code };
        }

        /// POST /v1/t/create (the host's CREATE ROOM with a fee): {code, name, size, fee, rules, public, pw}, and the app
        /// ("app": APP, [sp-coins]). On ok the challenge is this phone's (Paid, role host; its fee is paid), then
        /// done(reply); an ok without the challenge's tid is done as no answer (Ok false, "net"). A value of `info` Godot
        /// stops on reads as its default (said once).
        public void CreateChallenge(GDict info, Action<ServerReply> done = null)
        {
            info = info ?? new GDict();
            var odd = new List<string>();
            string roomName = GStr.Left(GStr.StripEdges(RoomRules.CleanName(TextOr(info, "name", odd))), (int)RoomRules.NAME_MAX);
            string rules = TextOr(info, "rules", odd);
            string code = TextOr(info, "code", odd);
            long size = IntOr(info, "size", 1, odd);
            long fee = IntOr(info, "fee", 0, odd);
            bool isPublic = TrueOr(info, "public", true, odd);
            bool pw = TrueOr(info, "pw", false, odd);
            SayOdd(ref createOddSaid, "create_challenge: the room's ", odd);
            string name = roomName != "" ? roomName : "ROOM";
            var body = new GDict
            {
                ["code"] = code, ["name"] = name, ["size"] = size, ["fee"] = fee, ["rules"] = GStr.Length(rules) <= RULES_MAX ? rules : "",
                ["public"] = isPublic, ["pw"] = pw, ["app"] = APP,   // [sp-coins] the paid rooms across apps
            };
            PaidAsked();
            Request("POST", "/v1/t/create", body, r =>
            {
                r = OtherAppRead(r);                // [sp-coins]
                PaidAnswered(r);
                if (r.Ok && r.Data.Get("tid") is string tid && tid != "")
                {
                    ICloudLink cloud = Cloud;
                    Paid = new GDict
                    {
                        ["tid"] = tid, ["fee"] = fee, ["code"] = code, ["host"] = cloud != null ? cloud.MyId : "", ["role"] = "host",
                        ["size"] = size, ["name"] = name, ["public"] = isPublic, ["started"] = false,
                    };
                    TakeCoins(r.Data);
                    PaidChanged?.Invoke();
                }
                else if (r.Ok)
                    r = new ServerReply { Ok = false, Data = r.Data, Err = "net", Code = r.Code };   // (no challenge made)
                done?.Invoke(r);
            });
        }

        /// POST /v1/t/<tid>/join (a player's JOIN on a paid room, after the fee was confirmed) with the app (APP, [sp-coins];
        /// Godot's body is {}; a room of the other app: Err OTHER_APP and nothing kept): on ok the challenge is
        /// this phone's (Paid, role player), then done(reply); the Cloud join comes after it. A value of `card` Godot
        /// stops on reads as its default (said once).
        public void JoinChallenge(GDict card, Action<ServerReply> done = null)
        {
            card = card ?? new GDict();
            var odd = new List<string>();
            string tid = TextOr(card, "tid", odd);
            SayOdd(ref joinOddSaid, "join_challenge: the card's ", odd);
            KeepIn(tid);
            PaidAsked();
            Request("POST", "/v1/t/" + tid + "/join", new GDict { ["app"] = APP }, r =>   // [sp-coins] the app
            {
                r = OtherAppRead(r);                // [sp-coins]
                PaidAnswered(r);
                if (r.Ok)
                {
                    odd.Clear();
                    Paid = new GDict
                    {
                        ["tid"] = tid, ["fee"] = IntOr(card, "fee", 0, odd), ["code"] = TextOr(card, "code", odd), ["host"] = TextOr(card, "host", odd),
                        ["role"] = "player", ["size"] = IntOr(card, "size", 1, odd), ["name"] = TextOr(card, "name", odd), ["public"] = true,
                        ["started"] = false,
                    };
                    SayOdd(ref joinOddSaid, "join_challenge: the card's ", odd);
                    TakeCoins(r.Data);
                    PaidChanged?.Invoke();
                }
                done?.Invoke(r);
            });
        }

        /// Whether the paid challenge `p` still belongs to the room this phone is in (before its START): the host's room
        /// carries its tid (Cloud.room_tid); a player's join of its room ID goes on (JOINING or IN). A role, tid or code
        /// that is not a text is no match.
        public static bool PaidAlive(GDict p, string roomTid, string joinCode, string joinState)
        {
            if (p == null || p.IsEmpty())
                return false;
            string role = TextAt(p, "role");
            if (role == "host")
                return !string.IsNullOrEmpty(roomTid) && roomTid == TextAt(p, "tid");
            return role != null && !string.IsNullOrEmpty(joinCode) && joinCode == TextAt(p, "code") && (joinState == "asking" || joinState == "in");
        }

        /// Every frame (Process): before its match starts, the paid challenge follows its room. A room this phone no
        /// longer hosts (closed, the lobby left, another one opened) is called off; a join that ended (left, refused, the
        /// room gone) gets its fee back (DropPaid). A match starting is the lobby's to mark (MatchStarting); a started
        /// one is forgotten once a lobby shows again after its match (_forget_played), or once its room is gone without one
        /// (ForgetUnplayed). Not in Godot: while its seat on the match server is asked for (SeatLeft) the challenge stays,
        /// whatever its room shows. Allocates nothing once paid's
        /// team and players are written: they are written when they change. Room members that are not a list (Godot's
        /// `as Array` stops there): none seated, said once.
        public void FollowPaid()
        {
            if (Paid.IsEmpty() || Flag(Paid, "started"))
            {
                ForgetPlayed();
                ForgetUnplayed();
                return;
            }
            ICloudLink cloud = Cloud;
            if (cloud == null || cloud.InSession() || cloud.SessionMulti || StartCame(cloud) || SeatLeft() > 0.0)
                return;
            if (!PaidAlive(Paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState))
            {
                DropPaid();
                return;
            }
            List<object> members = Members(cloud.Group);
            long team = TeamOf(members, cloud.MyId);
            if (team >= 0)
                SetPaidInt("team", team);            // (the side /result names: this player's at the room's START)
            long seated = SeatedCount(members, IntAt(Paid, "size", 1));
            if (seated >= 2)
                SetPaidInt("players", seated);       // (the prize banner's pot: the fee of each player seated)
        }

        /// (_start_came) Whether the START of the paid challenge's room reached this phone (a player's:
        /// Cloud.room_started_code) and its match is on its way: the room may close under it meanwhile.
        bool StartCame(ICloudLink cloud)
        {
            string code = cloud.RoomStartedCode();
            return !string.IsNullOrEmpty(code) && TextAt(Paid, "role") == "player" && code == TextAt(Paid, "code");
        }

        /// This player's team (0 BLUE, 1 ORANGE) among a room's members, -1 when not seated there. A member whose id or
        /// side cannot be read (Godot stops there) is passed over.
        public static long TeamOf(List<object> members, string id)
        {
            if (members == null || string.IsNullOrEmpty(id))
                return -1;
            foreach (object m in members)
            {
                if (!(m is GDict d) || TextAt(d, "id") != id || !IntAt(d, "team", -1, out long t))
                    continue;
                return t == 0 || t == 1 ? t : -1;
            }
            return -1;
        }

        /// Calls the paid challenge off before its START: /cancel from its host (every fee back), /leave from a player
        /// (its own), ahead of the calls waiting; done() when it is answered (at once with no challenge, or a started one).
        /// Godot sends it once; here one without an answer goes again (CallOff: ServerApi.Seat.cs).
        public void DropPaid(Action done = null)
        {
            if (Paid.IsEmpty() || Flag(Paid, "started"))
            {
                done?.Invoke();
                return;
            }
            GDict was = Paid;
            Paid = new GDict();
            PaidChanged?.Invoke();
            CallOff(was, done);
        }

        /// The lobby's QUIT: a paid challenge not started yet is called off first (DropPaid), then `quit` runs once: when
        /// that is answered, at the latest QUIT_WAIT_S later (CreateTimer).
        public void LeaveThen(Action quit)
        {
            if (Paid.IsEmpty() || Flag(Paid, "started"))
            {
                quit?.Invoke();
                return;
            }
            bool once = false;
            void Go()
            {
                if (once)
                    return;
                once = true;
                quit?.Invoke();
            }
            DropPaid(Go);
            CreateTimer(QUIT_WAIT_S, Go);
        }

        /// A match starts on this phone (LobbyFriends._on_net_session, before the room closes for it): when the paid
        /// challenge still belongs to the room, it is this match's (started: no more /cancel or /leave; /beat until its
        /// result). G1 (not at the pin: bind_match): that match, and only it, is bound to the challenge (PaidMatchNow),
        /// also when the challenge is started already (the host's /start marks it started before any match exists:
        /// StartChallenge; a START tapped again after a room start that failed). A training, bot or LAN match, or a
        /// relay match of another room, is never bound.
        public void MatchStarting(ICloudLink cloud)
        {
            if (Paid.IsEmpty() || cloud == null)
                return;
            if (!(PaidAlive(Paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState) || StartCame(cloud)))
                return;
            paidBound = true;
            if (!Flag(Paid, "started"))
                MarkStarted();
        }

        /// (_mark_started) The lobby the match started from: the scene on screen (CurrentSceneId; 0 in no tree).
        void MarkStarted()
        {
            Paid["started"] = true;
            Paid["started_ms"] = clock.TicksMs;
            Paid["lobby"] = InTree ? SceneId() : 0L;
            BeatT = BEAT_S;
            PaidChanged?.Invoke();
        }

        /// (_forget_played) A played challenge is forgotten when a lobby opens again after its match (BACK TO ROOM,
        /// LOBBY): one whose scene is not the one the match started from.
        void ForgetPlayed()
        {
            if (Paid.IsEmpty() || !Flag(Paid, "started") || !LobbyShown())
                return;
            if (SceneId() != IntAt(Paid, "lobby", 0))
            {
                Paid = new GDict();
                PaidChanged?.Invoke();
            }
        }

        // ------------------------------------------------------------------ G1: the paid match guard (not at the pin)

        bool paidBound;                              // MatchStarting bound the match on now to Paid
        string startRoster;                          // the roster the host's /start took (RosterKey); null before
        string noticeTid;                            // the challenge whose notice the lobby showed (TakePaidNotice)

        /// G1 (bind_match): the match on now is the paid challenge's own (MatchStarting bound it, for its room's match
        /// only); false again once Paid is another one or none, its result is reported (ReportResult), its match is
        /// over or never came (RoomsHooks.EndMatch) or a lobby shows again (Lobby.Ready): UnbindPaid. Set: tests only.
        public bool PaidBound { get => paidBound; internal set => paidBound = value; }

        /// Game.local_match(): whether the match on now is PLAY WITHOUT INTERNET's (a LAN session), which is never a
        /// paid challenge's (PaidMatchNow). Null: this build has none. Set at each lobby by App's RoomsIntegration
        /// (RoomsHooks.BackInLobby with LanHooks.LocalMatch).
        public Func<bool> LocalMatch { get; set; }

        /// (paid_match_now) G1: whether the match on now is the paid challenge's own: bound to it (MatchStarting) and
        /// not a LAN match. Not Cloud.InSession(): the referee's paid match runs over the match server's socket, with no
        /// relay session (the ticket client binds it, then leaves the room). Allocates nothing (asked every frame).
        public bool PaidMatchNow() => paidBound && !(LocalMatch != null && LocalMatch());

        /// G1: the match bound to the paid challenge is over, or never came: a room ticket that ended without its match
        /// (RoomsHooks.EndMatch), a lobby shown again (Lobby.Ready).
        public void UnbindPaid() => paidBound = false;

        /// G1: the paid challenge is started (its /start answered, or its room's START came) and its result not reported,
        /// but no match is bound to it: a TRAINING or bot match now is not that match (the lobby says so first:
        /// TakePaidNotice). With no roster player in its match the server voids it and gives every fee back.
        public bool PaidStartedUnbound() => !Paid.IsEmpty() && Flag(Paid, "started") && !Flag(Paid, "reported") && !paidBound;

        /// G1: the lobby's notice before a TRAINING or bot match while PaidStartedUnbound(), once a challenge: the
        /// host's text while its room still seats the players its START sent (only the host can START, and the server
        /// starts it again only for that roster: StartAgainNow), everyone else's otherwise (RoomTexts). "" when none is
        /// due: no such challenge, or this one's was shown. Taking it marks it shown.
        public string TakePaidNotice()
        {
            if (!PaidStartedUnbound())
                return "";
            string tid = PaidTid();
            if (noticeTid == tid)
                return "";
            noticeTid = tid;
            return StartAgainNow() ? RoomTexts.PAID_NOT_STARTED_HOST : RoomTexts.PAID_NOT_STARTED;
        }

        /// G1: whether this phone can START the paid challenge's match again now: the host, in the challenge's room,
        /// whose seated players and sides (RosterFrom) are still the roster its /start took (the server's sameRoster).
        public bool StartAgainNow()
        {
            ICloudLink cloud = Cloud;
            if (cloud == null || startRoster == null || Paid.IsEmpty() || TextAt(Paid, "role") != "host"
                || !PaidAlive(Paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState))
                return false;
            return RosterKey(RosterFrom(Members(cloud.Group), IntAt(Paid, "size", 1))) == startRoster;
        }

        /// A roster's players and their sides as one text, whatever their order ("id:team", sorted): two rosters with
        /// the same key seat exactly the same players on the same sides. An item without an id or a side is left out.
        internal static string RosterKey(List<object> roster)
        {
            var seats = new List<string>();
            if (roster != null)
            {
                foreach (object p in roster)
                {
                    if (p is GDict d && TextAt(d, "id") is string id && id.Length != 0 && IntAt(d, "team", -1, out long team))
                        seats.Add(id + ":" + team.ToString(CultureInfo.InvariantCulture));
                }
            }
            seats.Sort(string.CompareOrdinal);
            return string.Join(",", seats);
        }

        /// The paid challenge of the room this phone is in now, before its START: Paid itself, or an empty dictionary (a
        /// free room). The empty one is the same each time while nobody writes into it (the lobby asks every frame).
        public GDict RoomPaid(ICloudLink cloud)
        {
            if (Paid.IsEmpty() || Flag(Paid, "started") || cloud == null)
                return None();
            return PaidAlive(Paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState) ? Paid : None();
        }

        /// POST /v1/t/<tid>/invite (the host's INVITE ALL ONLINE, once): done(reply); "invited" (already done) counts as
        /// done. Nothing without a paid challenge (no done either).
        public void InviteAll(Action<ServerReply> done = null)
        {
            if (Paid.IsEmpty())
                return;
            string tid = PaidTid();
            Request("POST", "/v1/t/" + tid + "/invite", new GDict(), r =>
            {
                if ((r.Ok || r.Err == "invited") && TextAt(Paid, "tid") == tid)
                    Paid["invited"] = true;
                done?.Invoke(r);
            });
        }

        /// The roster START sends: the room's seated players [{id, team}] (team 0 BLUE, 1 ORANGE), in their places'
        /// order, at most `size` a team. A member whose id, side or place cannot be read (Godot stops there) is not
        /// seated.
        public static List<object> RosterFrom(List<object> members, long size)
        {
            var seated = new List<object>();
            if (members != null)
            {
                foreach (object m in members)
                {
                    if (Seat(m, out _, out _, out _))
                        seated.Add(m);
                }
            }
            GV.SortCustom(seated, (a, b) => IntAt((GDict)a, "slot", 0) < IntAt((GDict)b, "slot", 0));
            var roster = new List<object>();
            long blue = 0, orange = 0;
            foreach (object m in seated)
            {
                Seat(m, out string id, out long team, out _);
                if ((team == 0 ? blue : orange) >= size)
                    continue;
                if (team == 0)
                    blue++;
                else
                    orange++;
                roster.Add(new GDict { ["id"] = id, ["team"] = team });
            }
            return roster;
        }

        /// The names of the players "unpaid" names (`ids`), from the room's members ("PLAYER" for one not there, or with
        /// no name; the last member with that id names it). An id that is not a text is left out, a name that is not one
        /// is not read (Godot stops there).
        public static string UnpaidNames(object ids, List<object> members)
        {
            if (!(ids is List<object> list))
                return "";
            var names = new List<string>();
            foreach (object id in list)
            {
                if (!(id is string want))
                    continue;
                string who = "PLAYER";
                if (members != null)
                {
                    foreach (object m in members)
                    {
                        if (!(m is GDict d) || TextAt(d, "id") != want)
                            continue;
                        if (!d.TryGetValue("name", out object name))
                            who = "PLAYER";
                        else if (name is string text)
                            who = text;
                    }
                }
                names.Add(who);
            }
            return string.Join(", ", names);
        }

        /// POST /v1/t/<tid>/start (the host's START in a paid room) with the roster: on ok the challenge is started (its
        /// pot held) and done(reply) starts the match; "unpaid": reply.Data's ids. Nothing without a paid challenge. G1:
        /// started is not bound: its match is, once it starts (MatchStarting); the roster taken is kept for the lobby's
        /// notice (TakePaidNotice: the host may START again while the same players are seated).
        public void StartChallenge(List<object> roster, Action<ServerReply> done = null)
        {
            if (Paid.IsEmpty())
                return;
            roster = roster ?? new List<object>();
            string tid = PaidTid();
            Request("POST", "/v1/t/" + tid + "/start", new GDict { ["roster"] = roster }, r =>
            {
                if (r.Ok)
                    TakeCoins(r.Data);           // (the host's own fee is taken now, at START)
                if (r.Ok && TextAt(Paid, "tid") == tid && !Flag(Paid, "started"))
                {
                    Paid["players"] = (long)roster.Count;
                    MarkStarted();
                    startRoster = RosterKey(roster);
                }
                done?.Invoke(r);
            });
        }

        /// (_beat) Every frame (Process): POST /v1/t/<tid>/beat every BEAT_S while this phone's paid match runs (started,
        /// not reported, off the lobby, no more than MATCH_MAX_MS), until an answer ends the beats (BeatEnds). The server
        /// counts a player who has not voted as still in the match by them (server/src/settle.js): only the phones' votes
        /// need them (REFEREE). G1: only while the match on now is the challenge's own (PaidMatchNow): a training, bot or
        /// LAN match beats for nothing. Allocates nothing between two beats.
        internal void Beat(double delta)
        {
            if (Paid.IsEmpty() || !Flag(Paid, "started") || Flag(Paid, "reported") || LobbyShown() || !PaidMatchNow())   // REFEREE
                return;                                                                                 // REFEREE
            if (Flag(Paid, "beat_over"))                                                                // REFEREE
                return;                                                                                 // REFEREE
            if (clock.TicksMs - IntAt(Paid, "started_ms", 0) > MATCH_MAX_MS)                            // REFEREE
                return;                                                                                 // REFEREE
            BeatT -= delta;                                                                             // REFEREE
            if (BeatT > 0.0)                                                                            // REFEREE
                return;                                                                                 // REFEREE
            BeatT = BEAT_S;                                                                             // REFEREE
            SendBeat(PaidTid());                                                                        // REFEREE
        }

        /// _beat's POST /v1/t/<tid>/beat, and its answer (BeatEnds: Paid's beat_over). A method of its own: the answer's
        /// closure (it keeps `tid`) is made where the method starts, so only when a beat goes, never in the frames
        /// between.
        void SendBeat(string tid)                                                                       // REFEREE
        {
            Request("POST", "/v1/t/" + tid + "/beat", new GDict(), r =>                                 // REFEREE
            {
                if (BeatEnds(r.Ok, r.Data, r.Err) && TextAt(Paid, "tid") == tid)                        // REFEREE
                    Paid["beat_over"] = true;                                                           // REFEREE
            });                                                                                         // REFEREE
        }

        /// Whether a /beat answer ends the beats: the challenge no longer "started" (decided, refunded), or this phone not
        /// one of its roster's (403 "player"), or the challenge gone (404 "none"). A state that is not a text reads as
        /// "started".
        public static bool BeatEnds(bool ok, GDict data, string err)                                    // REFEREE
        {
            if (ok)                                                                                     // REFEREE
                return data != null && data.TryGetValue("state", out object state) && state is string s && s != "started";   // REFEREE
            return err == "state" || err == "player" || err == "none" || err == "closed";               // REFEREE
        }

        // ------------------------------------------------------------------ the invites

        /// Takes /v1/lobby's invites (CleanCard's well-formed cards): new ones (never one shown before) go first in
        /// Invites, newest INVITE ALL first (InvitesChanged). A card Godot stops on is left out (not marked shown), said
        /// once in the log.
        public void TakeInvites(object list)
        {
            if (!(list is List<object> cards))
                return;
            bool added = false;
            int odd = 0;
            foreach (object c in cards)
            {
                GDict card = CleanCard(c, out bool bad);
                if (bad)
                    odd++;
                if (card.IsEmpty() || seen.Has((string)card["tid"]))
                    continue;
                seen[(string)card["tid"]] = true;
                Invites.Insert(0, card);
                added = true;
            }
            if (odd > 0 && !inviteOddSaid)
            {
                inviteOddSaid = true;
                log?.Print("[LoneWolf] server: /v1/lobby listed " + GV.Str((long)odd)
                    + " invite(s) with a value of a type the game does not read: left out (CleanCard)");
            }
            if (added)
            {
                GV.SortCustom(Invites, (a, b) => GV.Int(((GDict)a)["invited"]) > GV.Int(((GDict)b)["invited"]));
                InvitesChanged?.Invoke();
            }
        }

        /// Whether an invite may show now: somebody else's challenge (never this phone's own, never a blocked host's),
        /// PAID CHALLENGE INVITES on, this phone free (not in a room, a group, a search or a match: `busy`), and its INVITE
        /// ALL less than INVITE_TTL_MS ago (`nowMs`: the server's clock). A host or time that cannot be read: never.
        public static bool InviteShows(GDict card, string me, bool blocked, bool on, bool busy, long nowMs)
        {
            if (!on || busy || blocked || card == null || card.IsEmpty())
                return false;
            string host = TextAt(card, "host");
            if (string.IsNullOrEmpty(host) || host == me)
                return false;
            if (!IntAt(card, "invited", 0, out long at))
                return false;
            return at <= 0 || nowMs - at <= INVITE_TTL_MS;
        }

        /// The invite to show now (an empty dictionary: none): the first of Invites that may show (InviteShows), taken off
        /// the list; invites that can never show any more (too old, muted, blocked, this phone's own) go too
        /// (InvitesChanged when the list changed). `busy`: as InviteShows'. Reads Game.settings' paid_invites and
        /// Game.is_blocked (the GameState). Allocates nothing while the list stays as it is (the lobby asks every frame),
        /// but for what GameState.IsBlocked does.
        public GDict NextInvite(bool busy)
        {
            if (Invites.Count == 0)
                return None();
            GameState g = game ?? throw new InvalidOperationException("ServerApi has no GameState: next_invite reads Game.settings and Game.is_blocked");
            ICloudLink cloud = Cloud;
            string me = cloud != null ? cloud.MyId : "";
            bool on = InvitesOn(g.Settings);
            long nowMs = clock.UnixMs + ServerOffset;
            List<object> keep = null;                // (made once a card goes: until then every card stays)
            GDict found = null;
            for (int i = 0; i < Invites.Count; i++)
            {
                object o = Invites[i];
                var card = o as GDict;
                string host = card != null ? TextAt(card, "host") ?? "" : "";
                bool blocked = card != null && g.IsBlocked(host);
                bool goes;
                if (card == null || !on || blocked || host == me || !InviteShows(card, me, false, true, false, nowMs))
                    goes = true;                     // (never: dropped)
                else if (found == null && InviteShows(card, me, blocked, on, busy, nowMs))
                {
                    found = card;
                    goes = true;
                }
                else
                    goes = false;
                if (goes)
                    keep = keep ?? Invites.GetRange(0, i);
                else
                    keep?.Add(o);
            }
            if (keep != null)
            {
                Invites = keep;
                InvitesChanged?.Invoke();
            }
            return found ?? None();
        }

        /// bool(Game.settings.get("paid_invites", true)): PAID CHALLENGE INVITES (a value that is not a bool or a number,
        /// which Game's settings never keep, reads as its default: on).
        static bool InvitesOn(GDict settings)
        {
            if (settings == null || !settings.TryGetValue("paid_invites", out object v))
                return true;
            return v is bool b ? b : !IsNum(v) || GV.Truthy(v);
        }

        // ------------------------------------------------------------------ helpers (not in Godot)

        /// The paid challenge's tid (String(paid.tid); "" when it has none).
        string PaidTid() => TextAt(Paid, "tid") ?? "";

        /// The scene on screen now (CurrentSceneId; 0 without it).
        long SceneId() => CurrentSceneId?.Invoke() ?? 0;

        /// room_paid's and next_invite's {}: one empty dictionary, made again once a caller wrote into it.
        GDict None()
        {
            if (!none.IsEmpty())
                none = new GDict();
            return none;
        }

        /// paid[key] = n, written only when it changes (follow_paid runs every frame: no boxed number each time).
        void SetPaidInt(string key, long n)
        {
            if (Paid.TryGetValue(key, out object v) && v is long now && now == n)
                return;
            Paid[key] = n;
        }

        /// cloud.group.get("members", []) as Array: the room's members (none when the group lists none). Members that
        /// are not a list (null too: Godot's `as Array` stops there) are none, said once.
        List<object> Members(GDict group)
        {
            if (group == null || !group.TryGetValue("members", out object v))
                return NoMembers;
            if (v is List<object> list)
                return list;
            if (!membersOddSaid)
            {
                membersOddSaid = true;
                log?.Print("[LoneWolf] server: follow_paid: the room's members are not a list: none seated");
            }
            return NoMembers;
        }

        /// roster_from's filter: a member seated on a side (a dictionary with an id, its side 0 BLUE or 1 ORANGE), its
        /// id, side and place (slot: 0 when it has none). One whose id, side or place Godot stops on (String() of an id
        /// that is not a text, int() of a side or place it cannot take) is not seated here.
        static bool Seat(object m, out string id, out long team, out long slot)
        {
            id = null;
            team = -1;
            slot = 0;
            if (!(m is GDict d))
                return false;
            id = TextAt(d, "id");
            if (string.IsNullOrEmpty(id) || !IntAt(d, "team", -1, out team) || !(team == 0 || team == 1))
                return false;
            return IntAt(d, "slot", 0, out slot);
        }

        /// roster_from(members, size).size() without making the roster (follow_paid runs every frame).
        static long SeatedCount(List<object> members, long size)
        {
            long blue = 0, orange = 0;
            foreach (object m in members)
            {
                if (!Seat(m, out _, out long team, out _))
                    continue;
                if (team == 0)
                    blue++;
                else
                    orange++;
            }
            long most = Math.Max(size, 0);
            return Math.Min(blue, most) + Math.Min(orange, most);
        }

        /// String(d.get(key, "")): "" when the key is not there; null when its value is not a text (Godot's String()
        /// stops there, null included).
        internal static string TextAt(GDict d, string key)
        {
            if (d == null || !d.TryGetValue(key, out object v))
                return "";
            return v as string;
        }

        /// int(d.get(key, def)): `def` when the key is not there; false (and `def`) when int() cannot take its value
        /// (null, a list, a dictionary: Godot stops there).
        internal static bool IntAt(GDict d, string key, long def, out long n)
        {
            n = def;
            if (d == null || !d.TryGetValue(key, out object v))
                return true;
            if (!IntOk(v))
                return false;
            n = GV.Int(v);
            return true;
        }

        /// int(d.get(key, def)), `def` for a value int() cannot take.
        internal static long IntAt(GDict d, string key, long def)
        {
            IntAt(d, key, def, out long n);
            return n;
        }

        /// bool(d.get(key, false)) of a flag the game writes itself (started, reported, beat_over...): a bool, or a number
        /// that is not 0; anything else false.
        internal static bool Flag(GDict d, string key) => d != null && d.TryGetValue(key, out object v) && (v is bool b ? b : IsNum(v) && GV.Truthy(v));

        /// String(d.get(key, "")) of a page's or a card's value; "" too, and `key` noted in `odd`, for one that is not a
        /// text.
        static string TextOr(GDict d, string key, List<string> odd)
        {
            string s = TextAt(d, key);
            if (s != null)
                return s;
            odd.Add(key);
            return "";
        }

        /// int(d.get(key, def)); `def` too, and `key` noted in `odd`, for a value int() cannot take.
        static long IntOr(GDict d, string key, long def, List<string> odd)
        {
            if (IntAt(d, key, def, out long n))
                return n;
            odd.Add(key);
            return def;
        }

        /// d.get(key, def) == true: `def` when the key is not there, a bool itself, false for null; a value Godot's ==
        /// cannot set against a bool (a number, a text, a list...: it stops there) reads as `def`, `key` noted in `odd`.
        static bool TrueOr(GDict d, string key, bool def, List<string> odd)
        {
            if (!d.TryGetValue(key, out object v))
                return def;
            if (v == null || v is bool)
                return v is bool b && b;
            odd.Add(key);
            return def;
        }

        /// The log line, once (`said`), of the values in `keys` that were read as their defaults.
        void SayOdd(ref bool said, string what, List<string> keys)
        {
            if (keys.Count == 0 || said)
                return;
            said = true;
            log?.Print("[LoneWolf] server: " + what + string.Join(", ", keys) + " had a value of a type the game does not read: its default taken");
        }

        /// A line in the game's log (PhoneVotes': the result's).
        internal void Say(string line) => log?.Print(line);
    }
}
