// sp-net lane: Assets/WolfArena/Scripts/Game/Online/OnlineMatch.Resume.cs, assembly WolfArena.Game (namespace
// WolfArena.Game.Online). The way back to a match after the app itself was closed (design/MATCH_SERVER.txt RECONNECT;
// scripts/cloud.gd _save_resume, try_resume, clear_resume as the relay's session kept it): the seat goes on disk as it
// comes (Server/MatchResume.cs: the room, url, q and the search's fields; never the ticket), its time is kept while the
// match is on (every TOUCH_S, and as the app goes to the background: Android may close a paused app), and the file goes
// once the match is over for good (its RESULT, the player left or quit, an end that is not a lost line, the way back
// given up). At the next start the lobby offers REJOIN for MatchResume.Offer's seat (its window: the room holds a
// dropped slot 30 s) and BeginResume plays it again: the search asks with the saved fields and q, which wa-api answers
// with the same seat and a fresh ticket; a seat in another room means the old one is gone (Failed "rejoin_gone", the
// new seat given up).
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

        /// Where the seat is kept (null: the game's IFileStore when one is registered; none: nothing is kept). Tests give
        /// their own.
        public IFileStore SeatFiles;
        /// The file's clock, unix ms (null: the system's).
        public Func<long> UnixMs;

        MatchResumeSeat resumeSeat;     // BeginResume's seat (null: a new search)
        double touchS;

        /// The seat this match was begun again from (null: a new search).
        public MatchResumeSeat Resumed => resumeSeat;

        IFileStore Files => SeatFiles ?? (Services.TryGet<IFileStore>(out IFileStore f) ? f : null);

        long NowMs => UnixMs != null ? UnixMs() : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// The lobby's REJOIN for `seat` (MatchResume.Offer's): game.gd's team_match for the seat's mode with "resume", then
        /// goto_arena, as Open goes in; the TeamArenaNet scene plays it again (ResumeOf, BeginResume).
        public static void OpenResume(GameState game, ISceneFlow flow, MatchResumeSeat seat)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            if (flow == null) throw new ArgumentNullException(nameof(flow));
            if (seat == null) throw new ArgumentNullException(nameof(seat));
            bool squad = seat.Mode == (int)MatchMode.Squad;
            var teamMatch = new GDict();
            teamMatch["size"] = squad ? 4L : 2L;
            teamMatch["online"] = true;
            teamMatch["mode_id"] = squad ? "squad" : "duo";
            teamMatch["resume"] = true;
            game.TeamMatch = teamMatch;
            flow.GotoArena();
        }

        /// The scene's way in: the seat to play again when team_match asks for it (OpenResume) and it is still in time
        /// (MatchResume.Offer); null: none (a new search then).
        public static MatchResumeSeat ResumeOf(GDict teamMatch, IFileStore files, long nowMs) =>
            teamMatch != null && GV.Truthy(teamMatch.Get("resume", false)) ? MatchResume.Offer(files, nowMs) : null;

        /// The match again from the seat a closed app had (MatchResume.Offer's, the lobby's REJOIN), through the game's
        /// ServerApi; ws:// to 127.0.0.1 only from a local test server's seat.
        public void BeginResume(ServerApi api, INetFactory net, MatchResumeSeat seat)
        {
            if (api == null) throw new ArgumentNullException(nameof(api));
            BeginResume(new MatchSearch(api), net, seat, ServerConfig.IsTestServer(ServerApi.BaseUrl()));
        }

        /// BeginResume with its asks through `search`.
        public void BeginResume(MatchSearch search, INetFactory net, MatchResumeSeat seat, bool allowLocalWs)
        {
            resumeSeat = seat ?? throw new ArgumentNullException(nameof(seat));
            Begin(search, net, seat.Mode, allowLocalWs);
        }

        // OnSeated's check: a resumed search's seat is its room's, else the old seat is gone
        bool ResumedSeat(MatchSeat seat)
        {
            if (resumeSeat == null || seat.Room == resumeSeat.Room)
                return true;
            Debug.LogWarning("WolfArena: online: the seat to rejoin is gone");
            Err = "rejoin_gone";
            ClearSeat();
            Search.Leave();
            Finish(OnlineMatchState.Failed);
            return false;
        }

        void SaveSeat(MatchSeat seat)
        {
            touchS = 0.0;
            MatchResume.Save(Files, seat, Search.Q, Search.Fields, NowMs);
        }

        // Step's part while the socket is up: the file's time every TOUCH_S; RESULT: the file goes
        void KeepSeat(MatchClient client, double delta)
        {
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

        void ClearSeat() => MatchResume.Clear(Files);

        // the app goes to the background (Android may close it there): the file's time now
        void OnApplicationPause(bool paused)
        {
            if (paused && (State == OnlineMatchState.Joining || State == OnlineMatchState.Playing))
                MatchResume.Touch(Files, NowMs);
        }
    }
}
