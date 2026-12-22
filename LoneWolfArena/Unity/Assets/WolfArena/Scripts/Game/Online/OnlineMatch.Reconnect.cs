// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineMatch.Reconnect.cs, assembly WolfArena.Game (namespace
// WolfArena.Game.Online). OnlineMatch's other half (the online lane's file only gained `partial`): the way back into a
// match whose line was lost, and who tells the match's end (design/MATCH_SERVER.txt RECONNECT, TICKETS, PERSISTENCE; the
// online lane's "STEP 3c").
// RECONNECT: "A socket that drops (or sends nothing for 10 s: KICK IDLE) keeps its fighter in the match for 30 s ... A new
// socket with the SAME ticket within those 30 s takes the slot back: WELCOME (next_seq continues, D is the same), ROSTER,
// ROUND, a full snapshot. After 30 s the slot counts as left ...; a socket for it then gets KICK LEFT", and "with the same
// ticket, or with a fresh one wa-api gives for the same q". So, while the match is not over (no RESULT read) and the
// player did not leave:
//   - a socket that ended Dropped (the line, another code, the room silent), Restart (1012: the room's host restarts;
//     "come back with the ticket"), Unreachable (never open), Over without a RESULT read (the room closed it: its
//     answer to the next socket says why), Closed here without LEAVE (MatchSession's client closed it: the room holds the
//     slot all the same), or Kicked IDLE / NO_HELLO (the room heard nothing: it holds the slot) is the line lost;
//   - a new socket goes on the same MatchClient (MatchSocket.Connect with the seat's url and ticket: the clock keeps D,
//     the view keeps the match, READY goes again on the new socket in the LOBBY; never MatchSession.Begin, which starts a
//     new match), at once, then REJOIN_RETRY_MS after each one that ended without its WELCOME, until its WELCOME came
//     (back) or REJOIN_WINDOW_MS passed since the line was lost here (the room's 30 s: the slot is out then, and a socket
//     for it gets KICK LEFT, a final end that closes the way back whenever the room's 30 s began);
//   - after the word 'restart' (1012, on the lost line or on a socket of the way back) it stays open REJOIN_RESTART_MS from
//     that word: a room that starts again goes on when it is back within 60 s of its last save (room.js PERSIST.RESUME_MS)
//     and then holds every slot its 30 s, so a phone that gave up after 30 s lost a match that the room still held for it.
//     At most REJOIN_RESTARTS times a lost line, as the room itself goes on;
//   - the match stays Over while the way back's socket is under way, Playing again with that socket's own WELCOME (the
//     view keeps the first socket's, so Joining would read as back at once); StepRejoin reads that socket's end;
//   - a ticket the room refuses on the way back (KICK BAD_TICKET, TICKET_EXPIRED, TICKET_USED) asks wa-api for a fresh
//     one for the same q (MatchSearch.Again: the same seat), once a lost line, and the next socket takes it;
//   - every other end is final: the match is Over, with End and Kick (OnlineEnd says what it was);
//   - the way back given up (GiveUpRejoin) takes the seat's file (OnlineMatch.Resume.cs) with it, as cloud.gd end_session
//     always calls clear_resume, and so does Quit once the match is over for good.
// Rejoining is true from the line lost until back (or the end final): the HUD's own "RECONNECTING..." (hud.gd: while
// Cloud.rejoining()), through OnlineNetView.Rejoining. Under it the seconds left are counted down (RejoinLeft, CountRejoin:
// the HUD's words in the middle of the screen; Unity only, Tools/ported_from/gap_keep.txt), so that a player who waits up
// to a minute and a half knows for how long, and does not close the game. Quit leaves from anywhere, the way back too (Leave does nothing
// while the match is Over on the way back; Quit closes a socket of it under way). OnlineEnd (OnlineEnd.cs) runs
// StepRejoin each frame and says the end.
// (OnlineMatch.cs's head still says the match is Over after a lost line: its "Not yet" is this file's now.)
// WHO TELLS THE END: HoldEnd (OnlineEnd's, once the match's screens are attached) keeps Done from being told when the
// socket ends: a lost line is no end while the way back is open, a RESULT's results keep the scene until the player
// leaves them, and a match called off goes back to the lobby after its words; TellEnd tells Done then (TeamArenaNetEntry
// goes back on it). Without HoldEnd, Done is told as OnlineMatch.cs's head says.
// THE TICKET stays where OnlineMatch.cs's head says: the seat's (MatchSearch.Seat), into MatchSocket.Connect and nowhere
// else; the log has the seat without it.
using System;
using System.Globalization;
using UnityEngine;
using WolfArena.Net.Protocol.Match;
using WolfArena.Server;

namespace WolfArena.Game.Online
{
    public sealed partial class OnlineMatch
    {
        /// The room holds a dropped slot this long (RECONNECT: 30 s): the way back is open that long after the line was
        /// lost here.
        public const double REJOIN_WINDOW_MS = MatchProtocol.ReconnectMs;
        /// The same after the word 'restart' (1012): the room is back within 60 s of its last save (room.js
        /// PERSIST.RESUME_MS) or never, and holds every slot its 30 s from then.
        public const double REJOIN_RESTART_MS = 60000 + REJOIN_WINDOW_MS;
        /// So many of these words open the way back again in one lost line (room.js PERSIST.RESTARTS: a room goes on after
        /// so many in a match).
        public const int REJOIN_RESTARTS = 3;
        /// The seconds left are counted on the screen from here on: a line that is back sooner says nothing over the fight.
        public const double REJOIN_COUNT_AFTER_MS = 2000;
        /// The words under the count (the fight goes on without the player, the room keeps his place), and after the word
        /// 'restart' (it plays the round again once the server is back).
        public const string REJOIN_WAITS = "YOUR PLACE IN THE MATCH IS KEPT";
        public const string REJOIN_WAITS_RESTART = "THE SERVER IS STARTING AGAIN: THE MATCH WAITS FOR YOU";
        /// A new socket after one that ended without its WELCOME, this long after (the socket's own ConnectWaitMs bounds
        /// one that never opens).
        public const double REJOIN_RETRY_MS = 1000;

        bool endHeld;
        bool rejoining;
        bool freshAsked, freshUsed;     // a fresh ticket asked in this lost line, and a socket made with it
        bool rejoinSocket;              // the socket now is one of the way back's
        bool rejoinClosed;              // the way back was given up: the end is final
        double lostAt, retryAt, rejoinUntil;
        int restartsRead;               // the words 'restart' read in this lost line
        int countShown;                 // the seconds on the screen now (0: none)
        MatchView heard;                // the view whose WELCOME takes them away (TakeCountAway)

        /// The line is lost and the way back is open (a new socket being made, or waiting for the next): the HUD's
        /// RECONNECTING... (see the file's head).
        public bool Rejoining => rejoining;
        /// The whole seconds left for the way back (0: none is open).
        public int RejoinLeft { get; private set; }
        /// Lines lost and sockets made on the way back, fresh tickets asked (MatchSearch.Again), and the times the match
        /// came back (its WELCOME on a new socket).
        public int LinesLost { get; private set; }
        public int RejoinSockets { get; private set; }
        public int FreshTickets { get; private set; }
        public int Rejoined { get; private set; }
        /// Done is held (HoldEnd) and not told yet.
        public bool EndHeld => endHeld;

        /// The match is over for good: Over or Failed with no way back open (the player left, the RESULT is in, an end
        /// that is not a lost line, or the way back given up). OnlineEnd says what it was.
        public bool OverForGood
        {
            get
            {
                if (State != OnlineMatchState.Over && State != OnlineMatchState.Failed)
                    return false;
                if (State == OnlineMatchState.Failed || Left || rejoinClosed)
                    return true;
                if (rejoining)
                    return false;
                MatchClient c = Session != null ? Session.Client : null;
                return c == null || c.View.HasEnded || !(LineLost(End, Kick) || TicketRefused(End, Kick));
            }
        }

        /// Leaving for good from wherever the match is (QUIT MATCH, the results' way out): Leave, and while the way back is
        /// open (the match is Over until a new socket's WELCOME, where Leave does nothing) the way back closed, a socket of
        /// it under way left (LEAVE if it is in) and closed, {leave: true} to wa-api, and nothing more to the room (without
        /// a socket in, it ends the slot after its 30 s). Once only.
        public void Quit()
        {
            if (Left)
                return;
            if (State == OnlineMatchState.Over && !OverForGood)
            {
                Left = true;
                ClearSeat();
                if (rejoinSocket)
                    Session.Leave();        // (the way back's socket under way: LEAVE if it is in, then closed here)
                StopRejoin();
                rejoinClosed = true;
                Search.Leave();
                Debug.Log("WolfArena: online: left while the line was lost");
                return;
            }
            if (OverForGood)
                ClearSeat();                // (cloud.gd end_session: clear_resume, whatever ended the match; Leave does nothing then)
            Leave();
        }

        /// From now on the socket's end does not tell Done: TellEnd does (see the file's head). Nothing once Done was told.
        public void HoldEnd()
        {
            if (told)
                return;
            told = true;
            endHeld = true;
        }

        /// Done, held by HoldEnd, is told now if the match is over (Over or Failed); else it is told as the socket ends.
        public void TellEnd()
        {
            if (!endHeld)
                return;
            endHeld = false;
            told = false;
            if (State == OnlineMatchState.Over || State == OnlineMatchState.Failed)
                Finish(State);
        }

        /// Whether a socket that ended this way leaves the way back open (see the file's head); `kick` is the room's KICK
        /// when it was one.
        public static bool LineLost(MatchSocketEnd end, MatchKick kick)
        {
            switch (end)
            {
                case MatchSocketEnd.Dropped:
                case MatchSocketEnd.Restart:
                case MatchSocketEnd.Unreachable:
                case MatchSocketEnd.Over:
                case MatchSocketEnd.Closed:
                    return true;
                case MatchSocketEnd.Kicked:
                    return kick == MatchKick.Idle || kick == MatchKick.NoHello;
                default:
                    return false;
            }
        }

        /// A ticket the room refused (BAD_TICKET, TICKET_EXPIRED, TICKET_USED): a fresh one may take the seat.
        public static bool TicketRefused(MatchSocketEnd end, MatchKick kick) =>
            end == MatchSocketEnd.Kicked && (kick == MatchKick.BadTicket || kick == MatchKick.TicketExpired || kick == MatchKick.TicketUsed);

        /// One frame of the way back, `delta` seconds of real time at the session's clock `nowMs` (OnlineEnd's, each frame;
        /// with Step in any order): a lost line noticed, the next socket made, a fresh ticket asked and taken, back once the
        /// new socket's WELCOME came, or the end final (Rejoining false, State Over); and the seconds left on the screen.
        public void StepRejoin(double delta, double nowMs)
        {
            StepWayBack(delta, nowMs);
            RejoinLeft = rejoining ? Math.Max((int)Math.Ceiling((rejoinUntil - nowMs) / 1000.0), 0) : 0;
            CountRejoin(rejoining && nowMs - lostAt >= REJOIN_COUNT_AFTER_MS ? RejoinLeft : 0);
        }

        void StepWayBack(double delta, double nowMs)
        {
            MatchClient c = Session != null ? Session.Client : null;
            if (c == null || Search == null)
                return;
            if (heard != c.View)            // (once a match)
            {
                heard = c.View;
                heard.Welcomed += TakeCountAway;
            }
            MatchSocket s = c.Socket;
            bool ended = false;             // a socket's end is read in this frame
            if (rejoinSocket)
            {
                // the way back's socket: the match stays Over until this socket's own WELCOME (the view still has the
                // first socket's, so Step's Joining would read as Playing at once), and its end is read here (Step reads
                // only a Joining or Playing match's)
                if (s.State == MatchSocketState.Open && s.Welcomed)
                {
                    StopRejoin();
                    Rejoined++;
                    State = OnlineMatchState.Playing;
                    Debug.Log("WolfArena: online: back in the match (round " + (c.View.HasRound ? c.View.Round.Round : 0) + ", phase "
                        + (c.View.HasRound ? c.View.Phase.ToString() : "-") + ")");
                    return;
                }
                if (s.State != MatchSocketState.Closed)
                    return;                 // (under way: its HELLO, the room's answer)
                rejoinSocket = false;
                ended = true;
                End = s.End;
                Kick = s.Kick;
                Debug.Log("WolfArena: online: the way back's socket ended: " + End + (End == MatchSocketEnd.Kicked ? " (" + Kick + ")" : ""));
            }
            if (Left || c.View.HasEnded)
            {
                StopRejoin();               // (the player left, or the RESULT is in: nothing to come back to)
                return;
            }
            if (State != OnlineMatchState.Over || !endHeld || rejoinClosed)
                return;                     // (the match on: Step's; or the way back given up)
            bool lost = LineLost(End, Kick);
            bool refused = TicketRefused(End, Kick);
            if (!rejoining)
            {
                if (!lost && !refused)
                    return;                 // (a final end)
                rejoining = true;
                freshAsked = false;
                freshUsed = false;
                lostAt = nowMs;
                retryAt = nowMs;
                rejoinUntil = nowMs + REJOIN_WINDOW_MS;
                restartsRead = 0;
                ended = true;
                LinesLost++;
                Debug.Log("WolfArena: online: the line to the match is lost (" + End + (End == MatchSocketEnd.Kicked ? " " + Kick : "")
                    + "): coming back with the seat's ticket");
            }
            if (ended && End == MatchSocketEnd.Restart && restartsRead < REJOIN_RESTARTS)
            {
                restartsRead++;
                rejoinUntil = nowMs + REJOIN_RESTART_MS;
            }
            if (refused)
            {
                if (!freshAsked)
                {
                    freshAsked = true;
                    FreshTickets++;
                    Search.Again();         // (a fresh ticket for the same q: the same seat)
                    Debug.Log("WolfArena: online: the room refused the ticket (" + Kick + "): asking for a fresh one");
                }
                else if (freshUsed)
                {
                    GiveUpRejoin("the fresh ticket was refused too (" + Kick + ")");
                    return;
                }
            }
            else if (!lost)
            {
                GiveUpRejoin("the room's answer: " + End + (End == MatchSocketEnd.Kicked ? " " + Kick : ""));
                return;
            }
            if (Search.State == MatchSearchState.Asking || Search.State == MatchSearchState.Waiting)
            {
                Search.Process(delta);      // (the fresh ticket's ask; Step processes the search only while Searching)
                if (nowMs >= rejoinUntil)
                    GiveUpRejoin("no fresh ticket in time");
                return;
            }
            if (Search.State != MatchSearchState.Seated || Search.Seat == null)
            {
                GiveUpRejoin("no seat to come back to (" + Search.State + (Search.Err.Length > 0 ? ": " + Search.Err : "") + ")");
                return;
            }
            if (nowMs >= rejoinUntil)
            {
                GiveUpRejoin("not back within " + ((rejoinUntil - lostAt) / 1000.0).ToString("0", CultureInfo.InvariantCulture) + " s");
                return;
            }
            if (nowMs < retryAt)
                return;
            MatchSeat seat = Search.Seat;
            MatchConnect made = s.Connect(seat.Url, seat.Ticket, nowMs);
            if (made != MatchConnect.Ok)
            {
                GiveUpRejoin("the socket was not made: " + made);
                return;
            }
            RejoinSockets++;
            rejoinSocket = true;            // (the match stays Over: Playing again with this socket's WELCOME, above)
            freshUsed = freshAsked;
            retryAt = nowMs + REJOIN_RETRY_MS;
        }

        void StopRejoin()
        {
            rejoining = false;
            rejoinSocket = false;
        }

        // back in: the count goes with the WELCOME itself, not at the frame's end. What the room says right after it, read in
        // the same frame (who left meanwhile; the RESULT: OPPONENT LEFT, YOU WIN), has the same place on the screen and stays.
        void TakeCountAway(in MatchWelcomed w) => CountRejoin(0);

        // the seconds left in the middle of the screen, told once a second to the HUD of the match's view (OnlineEnd has
        // both; no HUD: nobody to tell); 0 takes them away (the end's own words, if it is one, come after it)
        void CountRejoin(int left)
        {
            if (left == countShown)
                return;
            countShown = left;
            OnlineEnd end = GetComponent<OnlineEnd>();
            IHud hud = end != null && end.Arena != null ? end.Arena.Hud : null;
            if (left > 0)
                hud?.ShowCenter(left.ToString(CultureInfo.InvariantCulture), 1.3f, null, 96, restartsRead > 0 ? REJOIN_WAITS_RESTART : REJOIN_WAITS);
            else
                hud?.ShowCenter("", 0f);
        }

        // the way back is closed: the match stays Over (End and Kick as the last socket ended), for OnlineEnd to say; the
        // seat's file goes with it (cloud.gd end_session's clear_resume: nothing to rejoin after a restart either, and the
        // next lobby never records this match's LEFT a second time from the file)
        void GiveUpRejoin(string why)
        {
            StopRejoin();
            rejoinClosed = true;
            ClearSeat();
            Debug.Log("WolfArena: online: the match could not be rejoined: " + why);
        }
    }
}
