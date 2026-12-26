// rooms-search lane: Assets/WolfArena/Scripts/Server/MatchMeeting.cs, assembly WolfArena.Server (engine-free).
// Whom this phone's player may meet in an online match, said with each ask for a seat (POST /v1/match/ticket:
// server/src/match.js meetingOf, design/MATCH_SERVER.txt TICKETS). In the Godot game each phone kept its own player away
// from a blocked one (net_match.gd _on_seeker and cloud.gd: a blocked player's seek, challenge and join are not answered;
// DUEL CHALLENGES FROM: challenge_allowed): here the match server pairs the players, so it must hear it:
//   blocked           the ids of this player's BLOCKED list (BLOCKED_MAX at most, the last blocked ones): a quick match and
//                     a free custom room never seat this player with one of them. Not said when the list is empty.
//   challenges_from   the setting DUEL CHALLENGES FROM, when it is not EVERYONE, for a quick match only (a custom room is
//                     joined on purpose: the setting never counted there)
//   friends           the ids of this player's friends (FRIENDS_MAX at most), only for a quick match and only with DUEL
//                     CHALLENGES FROM = FRIENDS: the only accounts it may meet then (none: nobody)
// A paid room's ask ({tid}: its roster is paid) and {leave: true} say none of it. Ids only, never a name; nothing here is
// logged or kept, and MatchResume's saved fields never hold them (MatchSearch.Fields). The server keeps them for this
// search alone and uses the last two only while its setting match_friends_only is on; a server older than these fields
// reads only the fields it knows.
using System.Collections;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Server
{
    public static class MatchMeeting
    {
        /// The server's MM.BLOCKED_MAX and MM.FRIENDS_MAX: one id more, or one that is no account's, and the ask is "bad".
        /// Everyone the player blocked (GameState.MAX_BLOCKED) and every friend (MAX_FRIENDS).
        public const int BLOCKED_MAX = 200;
        public const int FRIENDS_MAX = 50;

        /// Adds what `game` says (null: nothing) to an ask's body.
        public static void Add(GDict body, GameState game)
        {
            if (game == null || body.Has("tid") || GV.Truthy(body.Get("leave", false)))
                return;
            var blocked = new List<object>();
            if (game.Profile.Get("blocked") is IList list)
            {
                for (int i = list.Count - 1; i >= 0 && blocked.Count < BLOCKED_MAX; i--)
                {
                    object id = list[i] is GDict d ? d.Get("id") : list[i];
                    if (SaveTables.IsIdText(id as string) && !blocked.Contains(id))
                        blocked.Add(id);
                }
            }
            if (blocked.Count > 0)
                body["blocked"] = blocked;
            long from = GV.Int(game.Settings.Get("challenges_from", GameState.CHALLENGES_EVERYONE));
            if (body.Has("code") || (from != GameState.CHALLENGES_FRIENDS && from != GameState.CHALLENGES_NOBODY))
                return;
            body["challenges_from"] = from;
            if (from != GameState.CHALLENGES_FRIENDS)
                return;
            var friends = new List<object>();
            if (game.Profile.Get("friends") is GDict all)
            {
                foreach (KeyValuePair<string, object> f in all)
                {
                    if (friends.Count < FRIENDS_MAX && SaveTables.IsIdText(f.Key))
                        friends.Add(f.Key);
                }
            }
            body["friends"] = friends;
        }
    }
}
