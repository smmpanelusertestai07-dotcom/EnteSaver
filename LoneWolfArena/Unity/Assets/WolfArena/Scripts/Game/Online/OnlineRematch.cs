// netarena lane: Assets/WolfArena/Scripts/Game/Online/OnlineRematch.cs, assembly WolfArena.Game (namespace WolfArena.Game.Online).
// The results' IMatchRematch (MatchSeams.cs) after a match on the match server. The Godot game's REMATCH asked the other
// phone of a match between two phones; on the server there is no other phone to ask: PLAY AGAIN is the next match of the
// same kind on a NEW ticket (a new search: game.gd's team_match kept, the TeamArenaNet scene again, whose OnlineMatch
// asks wa-api for a seat as the first one did), and the old room is left first (LeaveSession: OnlineMatch.Quit, LEAVE if
// its socket is still open in the 10 s after RESULT, {leave: true} to wa-api).
//   Hosted()            true: no phone hosts a room match (the results swap no sides for it)
//   AskRematch(takes)   false: nobody to tell (the session of a server match is the room's, gone with its RESULT)
//   RematchAsked        never: nobody asks
//   RematchWanted       false; RematchTheyTake true
//   Together            PLAY AGAIN TOGETHER: the match was the lobby group's own (its DUO / SQUAD search, its DUEL or
//                       its own match; not a custom room's) and the group still holds the player: it goes back to its
//                       lobby, where the leader's START goes again and the members follow it (unity/sp-start,
//                       App/MatchmakeHooks.cs: results_screen.gd team_again_offered, "after an all-human match (a
//                       GROUP's) only LOBBY: the group stays together in the lobby and its leader starts again from
//                       there"). Unset, GroupMatch says it for this match (the app's: where its seat came from; none:
//                       false, PLAY AGAIN alone), so a grouped player's 1 vs 1 with someone else is PLAY AGAIN alone.
//   ModeOf(team_match)  the mode PLAY AGAIN searches: a 1 vs 1 (team_match size 1) SOLO, else OnlineMatch.ModeFor (DUO,
//                       SQUAD). OnlineMatch.ModeFor itself is the online lane's (its file only gained `partial` here):
//                       TODO(matchmake): its entry line (Searches.ModeFor) asks SOLO for size 1 the same way; until it is
//                       in, TeamArenaNetEntry searches a DUO for it.
// The results screen takes it with ResultsScreen.TakeServerRematch (the app's OnlineScreens): PLAY AGAIN in the place
// the screen keeps for it.
using System;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.Online
{
    /// PLAY AGAIN after a match on the match server (see the file's head).
    public sealed class OnlineRematch : IMatchRematch
    {
        readonly OnlineMatch match;

        public OnlineRematch(OnlineMatch match)
        {
            this.match = match;
        }

        /// Whether `match` was the lobby group's own match and the group still holds this phone (App/MatchmakeHooks.cs
        /// GroupsMatch; null: never). Together's when it is not set.
        public static Func<OnlineMatch, bool> GroupMatch;

        bool? together;

        /// PLAY AGAIN TOGETHER (a group's): see the file's head.
        public bool Together
        {
            get => together ?? (GroupMatch != null && GroupMatch(match));
            set => together = value;
        }

        /// LeaveSession was called (the old room left).
        public bool SessionLeft { get; private set; }

        public bool Hosted() => true;

        public bool AskRematch(bool takes) => false;

        /// Out of the old room before the next match's search (OnlineMatch.Quit), once.
        public void LeaveSession()
        {
            if (SessionLeft)
                return;
            SessionLeft = true;
            if (match != null)
                match.Quit();
        }

        public event Action RematchAsked
        {
            add { }
            remove { }
        }

        public bool RematchWanted => false;

        public bool RematchTheyTake => true;

        /// The mode the next match of game.gd's `teamMatch` searches (see the file's head).
        public static int ModeOf(GDict teamMatch)
        {
            long size = teamMatch != null ? GV.Int(teamMatch.Get("size", 2L)) : 2L;
            return size == 1 ? (int)MatchMode.Solo : OnlineMatch.ModeFor(teamMatch);
        }
    }
}
