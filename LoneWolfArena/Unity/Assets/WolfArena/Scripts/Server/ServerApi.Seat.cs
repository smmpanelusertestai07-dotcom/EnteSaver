// A paid room between its START and its match. Godot's part of it (scripts/server_api.gd on main, newer than the pin of
// ServerApi.Paid.cs): room_paid_again (RoomPaidAgain: START sends /start again) and _forget_unplayed (a started challenge
// without a match is let go once its room is gone). The rest is this game's own (Tools/ported_from/gap_money.txt THE SEAT OF A
// STARTED PAID MATCH): in Godot a paid match is phone to phone, so it starts where the room's START is heard or not at all; here
// the match server keeps a seat for every player of the START's roster for a minute, and a phone whose net was away for a part
// of it still gets its own:
//   SeatAsked      its START is here (the host's /start went, a player's START came): SEAT_S for its seat, and in that time the
//                  challenge stays this phone's whatever its room shows (closed, its host silent, left)
//   SeatLeft       the seconds left of it (0: no seat to ask for): the lobby's ticket (UI's RoomTickets.cs) asks as long
//   SeatFound      its ticket brought the match: that match is the challenge's, whatever the room shows by then
//   SeatOver       no seat came; `refused`: the match server said that there is none for this phone
//   StartKnown     its START came to this phone, whatever became of the seat: the fee is in the match
//   a /leave or /cancel no answer came to goes again every CALL_OFF_GAP_S (it changes nothing when it was heard already); one
//                  the server refuses with "state" says that the match has started without this phone hearing of it: the
//                  challenge is read (GET /v1/t/<tid>), and with this player on its roster and its START less than SEAT_S ago
//                  it is this phone's again (TakeBack), its seat to be asked for.
// Never a challenge this run was not in itself, never a second one at a time. The frames between allocate nothing.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public sealed partial class ServerApi
    {
        /// How long after its START a paid match's seat is asked for, seconds: the match server ends a paid room nobody could play
        /// a minute after it was made (every fee goes back then).
        public const double SEAT_S = 60.0;
        /// A /leave or /cancel no answer came to goes again after this long, this many times in all.
        public const double CALL_OFF_GAP_S = 5.0;
        public const int CALL_OFF_TRIES = 12;
        /// Godot's words (server_api.gd) for a second START the server refuses: another line-up than the first START's, or over.
        public const string PAID_AGAIN_TEXT = "ONLY THE PLAYERS OF THE FIRST START CAN PLAY THIS PAID MATCH, AND ITS TIME MAY BE OVER: LEAVE THE ROOM. IF NOBODY PLAYED IT, EVERY ENTRY FEE COMES BACK BY ITSELF.";

        /// Godot's words (server_api.gd, local_match_why) for a match against bots that does not start now, and their title: in a
        /// paid room before its START, or its START went and its match is not over.
        public const string PAID_MATCH_TITLE = "PAID MATCH";
        public const string PAID_ROOM_TEXT = "YOU ARE IN A PAID ROOM: LEAVE IT FIRST.";
        public const string PAID_WAIT_TEXT = "YOUR PAID MATCH HAS NOT STARTED: TAP START IN THE ROOM AGAIN, OR LEAVE THE ROOM. IF NOBODY PLAYS IT, EVERY ENTRY FEE COMES BACK BY ITSELF.";

        const double READ_GAP_S = 3.0;               // the challenge read again after no answer, seconds

        const long NO_SEAT = long.MinValue;
        long seatMs = NO_SEAT;                       // the ticks of the START whose seat is asked for (one before this run: below 0)
        string seatNo = "";                          // the challenge whose seat the match server refused ("" none)
        GDict off;                                   // the challenge called off here whose answer is not in (null: none)
        bool offOut;                                 // .. its call is under way
        bool offStarted;                             // .. the server said that it has started: it is read now
        double offT;                                 // .. until the next call, seconds
        int offCalls;                                // .. the calls so far

        // ------------------------------------------------------------------ Godot's: START again, a match that never came

        /// (room_paid_again) G1: the paid challenge of the room this phone hosts whose START went to the server while its match did
        /// not start here (the room's start refused, no seat): START sends /start again first (the server answers the same roster's
        /// START again and takes nothing twice; another roster: 409 "state"), then the match. An empty dictionary otherwise.
        public GDict RoomPaidAgain(ICloudLink cloud)
        {
            if (Paid.IsEmpty() || cloud == null || paidBound || TextAt(Paid, "role") != "host" || !Flag(Paid, "started") || Flag(Paid, "reported"))
                return None();
            return PaidAlive(Paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState) ? Paid : None();
        }

        /// (_forget_unplayed) G1: a challenge started here whose match never began is forgotten once its room is gone (closed,
        /// left) and no seat is to come: nothing of it is sent, and the server gives every fee back by itself when nobody played
        /// it. While its room is open START may still start it (RoomPaidAgain).
        void ForgetUnplayed()
        {
            if (Paid.IsEmpty() || !Flag(Paid, "started") || paidBound || Flag(Paid, "reported") || SeatLeft() > 0.0)
                return;
            ICloudLink cloud = Cloud;
            if (cloud == null || cloud.InSession() || cloud.SessionMulti || StartCame(cloud))
                return;
            if (PaidAlive(Paid, cloud.RoomTid, cloud.JoiningCode(), cloud.JoinState))
                return;
            Paid = new GDict();
            PaidChanged?.Invoke();
        }

        // ------------------------------------------------------------------ the seat

        /// Its START is here: the paid challenge's seat is asked for from now on (UI's RoomTickets.cs). A START whose time runs
        /// already goes on with it; a later START (its time was over) has its own.
        public void SeatAsked()
        {
            if (Paid.IsEmpty() || paidBound || Flag(Paid, "reported"))
                return;
            if (SeatLeft() <= 0.0)
                seatMs = clock.TicksMs;
            if (seatNo == PaidTid())
                seatNo = "";
        }

        /// The seconds left to ask for the paid challenge's seat; 0: none is due (no START, its match is here, its time is over).
        public double SeatLeft()
        {
            if (seatMs == NO_SEAT || Paid.IsEmpty() || paidBound || Flag(Paid, "reported"))
                return 0.0;
            return Math.Max(SEAT_S - (clock.TicksMs - seatMs) / 1000.0, 0.0);
        }

        /// No seat came: the challenge follows its room again (FollowPaid, ForgetUnplayed). `refused`: there is none for this phone
        /// (its answer said so, or its time is over): the same challenge is not brought back for it (TakeBack).
        public void SeatOver(bool refused)
        {
            seatMs = NO_SEAT;
            if (refused)
                seatNo = PaidTid();
        }

        /// Whether the paid challenge's START came to this phone (a player's "started" comes with his seat only): its fee is in the
        /// match, and leaving the room does not bring it back.
        public bool StartKnown() =>
            !Paid.IsEmpty() && (Flag(Paid, "started") || SeatLeft() > 0.0 || (seatNo != "" && seatNo == PaidTid()));

        /// The ticket asked for with the challenge `asked` (Paid as it was then) brought its match: that match is the challenge's
        /// (PaidMatchNow: its beats, its result, its prize), whatever its room shows by now. A challenge let go a moment before is
        /// this phone's again; one reported already is over. Its first /beat goes as the match begins (Godot's bind_match). A match
        /// on the match server is decided there, whoever asked for its seat: this phone never votes on it.
        public void SeatFound(GDict asked)
        {
            string tid = TextAt(asked, "tid") ?? "";
            if (tid == "" || Flag(asked, "reported"))
                return;
            if (PaidTid() != tid)
                Paid = asked.Duplicate();
            if (Flag(Paid, "reported"))
                return;
            seatMs = NO_SEAT;
            paidBound = true;
            paidResult = new RefereeResult();                                                           // REFEREE
            if (Flag(Paid, "started"))
            {
                Paid["lobby"] = LobbyId();       // (its match loads from this lobby, which may not be its START's)
                PaidChanged?.Invoke();
            }
            else
                MarkStarted();
            BeatT = 0.0;
            if (off != null && TextAt(off, "tid") == tid)
                off = null;
        }

        // ------------------------------------------------------------------ a call-off without its answer

        /// Whether a /cancel or /leave of this phone's paid challenge has no answer yet (it goes out, or goes again).
        public bool CallingOff => off != null;

        /// Sends the /cancel (its host's: every fee back) or /leave (a player's: its own) of the challenge `was`, ahead of the calls
        /// waiting; done() with its first answer. A challenge called off before and still without an answer is left to the lobby's
        /// poll (the server says whether this account is still in it).
        void CallOff(GDict was, Action done)
        {
            off = was;
            offCalls = 0;
            offStarted = false;
            SendCallOff(was, done);
        }

        void SendCallOff(GDict was, Action done)
        {
            offOut = true;
            offCalls++;
            string tid = TextAt(was, "tid") ?? "";
            string what = TextAt(was, "role") == "host" ? "cancel" : "leave";
            Request("POST", "/v1/t/" + tid + "/" + what, new GDict(), r =>
            {
                if (r.Ok)
                {
                    TakeCoins(r.Data);
                    if (ActiveTid == tid)
                        SetActive("");               // (out of it: RESTORE COINS at once, not a poll later)
                }
                if (ReferenceEquals(off, was))
                    CallOffSaid(r, tid);
                done?.Invoke();
            }, true);
        }

        void CallOffSaid(ServerReply r, string tid)
        {
            offOut = false;
            if (!r.Ok && r.Err == "state" && tid != seatNo)
            {
                offStarted = true;                   // (it started, or is over: read in the next frame)
                offCalls = 0;
                offT = 0.0;
            }
            else if (!r.Ok && Unheard(r) && offCalls < CALL_OFF_TRIES)
                offT = CALL_OFF_GAP_S;
            else
                off = null;
        }

        /// An answer that says nothing about the call: none came ("net"), the server's own failure (5xx), too many requests.
        static bool Unheard(ServerReply r) => r.Code == 0 || r.Code == 429 || r.Code >= 500 || r.Err == "net";

        /// Each frame (Process): a call-off without its answer again when its time came, and one the server calls started read.
        void FollowCallOff(double delta)
        {
            if (off == null || offOut)
                return;
            offT -= delta;
            if (offT > 0.0)
                return;
            if (offStarted)
                ReadStarted(off);
            else
                SendCallOff(off, null);
        }

        /// This phone joins the challenge `tid` again: a /leave of before without its answer goes no more.
        void KeepIn(string tid)
        {
            if (off != null && TextAt(off, "tid") == tid)
                off = null;
        }

        void ReadStarted(GDict was)
        {
            offOut = true;
            offCalls++;
            string tid = TextAt(was, "tid") ?? "";
            Request("GET", "/v1/t/" + GStr.UriEncode(tid), null, r =>
            {
                if (!ReferenceEquals(off, was))
                    return;
                offOut = false;
                if (!r.Ok && Unheard(r) && offCalls < CALL_OFF_TRIES)
                {
                    offT = READ_GAP_S;
                    return;
                }
                off = null;
                if (r.Ok)
                    TakeBack(was, r.Data);
            });
        }

        /// The challenge `was`, called off here while it had started (`page`: GET /v1/t/<tid>), is this phone's again, its seat
        /// to be asked for: with this account on its roster, its START less than SEAT_S ago by the server's own clock, and
        /// nothing else begun here meanwhile.
        void TakeBack(GDict was, GDict page)
        {
            ICloudLink cloud = Cloud;
            if (!Paid.IsEmpty() || cloud == null || cloud.InSession() || cloud.SessionMulti || !LobbyShown())
                return;
            if (!(page.Get("t") is GDict t) || !(page.Get("me") is GDict me) || TextAt(t, "state") != "started" || TextAt(me, "st") != "in")
                return;
            if (!IntAt(t, "started", 0, out long at) || at <= 0)
                return;
            object now = page.Get("now");
            long agoMs = Math.Max((IsNum(now) ? GV.Int(now) : clock.UnixMs + ServerOffset) - at, 0);
            if (agoMs >= (long)(SEAT_S * 1000.0))
                return;
            Paid = was.Duplicate();
            if (IntAt(me, "team", -1, out long team) && (team == 0 || team == 1))
                Paid["team"] = team;
            var seated = new List<object>();
            if (page.Get("players") is List<object> players)
                seated = players.FindAll(o => o is GDict p && TextAt(p, "st") == "in");
            if (seated.Count >= 2)
            {
                Paid["players"] = (long)seated.Count;
                PaidMates = SideCount(seated, IntAt(Paid, "team", -1));
            }
            Paid["rules"] = TextAt(t, "rules") ?? "";    // (its room, which said them, is gone)
            seatMs = clock.TicksMs - agoMs;
            MarkStarted();
        }
    }
}
