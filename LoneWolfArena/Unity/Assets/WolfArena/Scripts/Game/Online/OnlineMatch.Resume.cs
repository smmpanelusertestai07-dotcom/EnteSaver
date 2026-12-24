// sp-net lane: Assets/WolfArena/Scripts/Game/Online/OnlineMatch.Resume.cs, assembly WolfArena.Game (namespace
// WolfArena.Game.Online). The way back to a match after the app itself was closed (design/MATCH_SERVER.txt RECONNECT;
// scripts/cloud.gd _save_resume, note_match, try_resume, clear_resume, match_recorded as the relay's session kept it):
// the seat goes on disk as it comes (Server/MatchResume.cs: the room, url, q and the search's fields, this build's gun
// numbers and the match's note; never the ticket), its time is kept while the match is on (every TOUCH_S, beside the
// picture: Server/FileJobs.cs; and as the app goes to the background, written before it is paused: Android may close a
// paused app), the match's view notes the match into it (NoteSeat: counted, the score, the opponent: cloud.gd
// note_match), and the file goes once the match is over for good (its RESULT, the player left or quit, an end that is
// not a lost line, the way back given up: cloud.gd end_session's clear_resume) or its result is in the profile
// (MatchRecorded: arena.gd record_left and _record_decided through the match's view, as cloud.gd match_recorded), and is
// never written again for this match.
// At the next start the lobby goes back at once (App's NetarenaRejoin over Server's MatchRejoin: cloud.gd try_resume and
// lobby_friends.gd _show_rejoin, REJOINING MATCH... with LEAVE MATCH): the search asks again with the saved fields and q,
// which wa-api answers with the same seat and a fresh ticket; that search is handed to the scene with the saved seat
// (OpenResume: game.gd's team_match of the seat's mode with "resume", as Searches.Hand and SeatMatch hand the lobby's
// seats), and the scene plays it (BeginResumed: BeginSeated, the saved note for the match's view). The scene never
// searches anew for a rejoin: without the seat handed (ResumeLost) the match is lost (CONNECTION LOST, a counted one
// LEFT, back to the lobby), as cloud.gd's rejoin ends when its session ends before its arena.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.Game.Online
{
    public sealed partial class OnlineMatch
    {
        /// Seconds between the file's times while the match is on.
        public const double TOUCH_S = 5.0;
        /// game.gd team_match's key for a rejoin (OpenResume): the scene plays the handed seat, never a new search.
        public const string RESUME_KEY = "resume";

        /// Where the seat is kept (null: the game's IFileStore when one is registered; none: nothing is kept). Tests give
        /// their own.
        public IFileStore SeatFiles;
        /// The file's clock, unix ms (null: the system's).
        public Func<long> UnixMs;

        static MatchResumeSeat handedSeat;  // OpenResume's seat for the scene (TakeResume: once)

        MatchResumeSeat resumeSeat;     // the seat this match was begun again from (null: a new one)
        bool rejoinLost;                // the rejoin ended before its seat (ResumeLost, a seat in another room)
        bool finishPending;             // ResumeLost's Done: told at the first Step (after the scene's HoldEnd)
        bool seatCleared;               // the file is gone for this match (ClearSeat: once)
        double touchS;

        /// The seat this match was begun again from (its note: counted, the score; null: a new match).
        public MatchResumeSeat Resumed => resumeSeat;

        /// The rejoin of a closed app's match ended before its seat (ResumeLost; Err "rejoin_late" or "rejoin_gone"):
        /// OnlineEnd's CONNECTION LOST.
        public bool RejoinLost => rejoinLost;

        IFileStore Files => SeatFiles ?? (Services.TryGet<IFileStore>(out IFileStore f) ? f : null);

        long NowMs => UnixMs != null ? UnixMs() : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// The lobby's way back (NetarenaRejoin, once MatchRejoin is Seated): game.gd's team_match for the seat's mode
        /// (Searches.SeatMatch: SOLO {size 1, "solo"}, DUO {2, "duo"}, SQUAD {4, "squad"}) with "resume", the search
        /// handed to the scene (Searches.Hand) with the saved seat (TakeResume), then goto_arena.
        public static void OpenResume(GameState game, ISceneFlow flow, MatchSearch seated, MatchResumeSeat seat)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (flow == null) throw new ArgumentNullException(nameof(flow));
            if (seated == null) throw new ArgumentNullException(nameof(seated));
            if (seat == null) throw new ArgumentNullException(nameof(seat));
            GDict teamMatch = Searches.SeatMatch(seated.Seat);
            teamMatch[RESUME_KEY] = true;
            game.TeamMatch = teamMatch;
            Searches.Hand(seated);
            handedSeat = seat;
            flow.GotoArena();
        }

        /// Whether game.gd's team_match is a rejoin's (OpenResume): the scene then plays the handed seat or nothing.
        public static bool ResumeAsked(GDict teamMatch) => teamMatch != null && GV.Truthy(teamMatch.Get(RESUME_KEY, false));

        /// OpenResume's seat, once (null: none handed).
        public static MatchResumeSeat TakeResume()
        {
            MatchResumeSeat s = handedSeat;
            handedSeat = null;
            return s;
        }

        /// Tests: no seat handed.
        public static void ResetResumeForTests() => handedSeat = null;

        /// The rejoined match: the seat the lobby's search found again (`seated`, with its fresh ticket) played as
        /// BeginSeated plays one, with the saved `seat` (its note: the match's view counts it as it was). False, and
        /// nothing done, without a seated search or a saved seat.
        public bool BeginResumed(MatchSearch seated, INetFactory net, MatchResumeSeat seat, bool allowLocalWs)
        {
            if (seated == null || seated.State != MatchSearchState.Seated || seated.Seat == null || seat == null)
                return false;
            resumeSeat = seat;
            return BeginSeated(seated, net, allowLocalWs);
        }

        /// BeginResumed with the game's local socket rule.
        public bool BeginResumed(MatchSearch seated, INetFactory net, MatchResumeSeat seat) =>
            BeginResumed(seated, net, seat, ServerConfig.IsTestServer(ServerApi.BaseUrl()));

        /// A rejoin whose seat did not come to the scene (`err`: "rejoin_late"): never a new search. The match is Failed
        /// with `err` and the saved `seat` (null: none; its note says whether it was counted), the file gone; Done is
        /// told at the first Step, after the scene's HoldEnd, so OnlineEnd says it (CONNECTION LOST, a counted one LEFT).
        public void ResumeLost(string err, MatchResumeSeat seat)
        {
            if (State != OnlineMatchState.Idle) throw new InvalidOperationException("WolfArena: an OnlineMatch plays one match");
            resumeSeat = seat;
            rejoinLost = true;
            Err = string.IsNullOrEmpty(err) ? "rejoin_late" : err;
            Session = GetComponent<MatchSession>();
            if (Session == null)
                Session = gameObject.AddComponent<MatchSession>();
            Debug.LogWarning("WolfArena: online: the match to rejoin is lost: " + Err);
            ClearSeat();
            State = OnlineMatchState.Failed;
            finishPending = true;
        }

        // Step's first part: ResumeLost's Done, once
        bool FinishPending()
        {
            if (!finishPending)
                return false;
            finishPending = false;
            Finish(State);
            return true;
        }

        // OnSeated's check: a resumed search's seat is its room's, else the old seat is gone
        bool ResumedSeat(MatchSeat seat)
        {
            if (resumeSeat == null || seat.Room == resumeSeat.Room)
                return true;
            Debug.LogWarning("WolfArena: online: the seat to rejoin is gone");
            Err = "rejoin_gone";
            rejoinLost = true;
            ClearSeat();
            Search.Leave();
            Finish(OnlineMatchState.Failed);
            return false;
        }

        void SaveSeat(MatchSeat seat)
        {
            touchS = 0.0;
            seatCleared = false;
            MatchResume.Save(Files, seat, Search.Q, Search.Fields, NowMs, MatchProtocol.Numbers, resumeSeat?.Note);
        }

        /// cloud.gd note_match (the match's view: its fights' starts, each round's end): the note kept with the seat (a
        /// resumed match's saved seat too), until the file goes.
        public void NoteSeat(GDict note)
        {
            if (note == null || seatCleared)
                return;
            if (resumeSeat != null)
                resumeSeat.Note = note.Duplicate(true);
            MatchResume.Note(Files, note);
        }

        // Step's part while the socket is up: the file's time every TOUCH_S; RESULT: the file goes, once
        void KeepSeat(MatchClient client, double delta)
        {
            if (seatCleared)
                return;
            if (client.View.HasEnded)
            {
                ClearSeat();
                return;
            }
            touchS += delta;
            if (touchS < TOUCH_S)
                return;
            touchS = 0.0;
            MatchResume.Touch(Files, NowMs);
        }

        /// cloud.gd match_recorded (arena.gd record_left and _record_decided: the match's view, OnlineArenaView.MatchRecorded,
        /// NetarenaHooks): the match's result is in the profile, so the seat's file goes and is not written again for this
        /// match: closing the app on the results records nothing more later (no LEFT on top of the result), and opening it
        /// again never rejoins a match that is over.
        public void MatchRecorded() => ClearSeat();

        // cloud.gd clear_resume / match_recorded: the file goes, once a match (SaveSeat writes it again for a new seat)
        void ClearSeat()
        {
            if (seatCleared)
                return;
            seatCleared = true;
            MatchResume.Clear(Files);
        }

        // the app goes to the background (Android may close it there): the file's time now, written when this ends
        void OnApplicationPause(bool paused)
        {
            if (paused && !seatCleared && (State == OnlineMatchState.Joining || State == OnlineMatchState.Playing))
            {
                MatchResume.Touch(Files, NowMs);
                FileJobs.Wait();
            }
        }
    }
}
