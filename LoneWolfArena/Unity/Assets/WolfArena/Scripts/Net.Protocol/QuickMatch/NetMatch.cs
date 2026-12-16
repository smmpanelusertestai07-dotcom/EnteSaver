// Social lane: Assets/WolfArena/Scripts/Net.Protocol/QuickMatch/NetMatch.cs, assembly WolfArena.Net.Protocol (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/net_match.gd (QUICK MATCH, class_name NetMatch;
// Tools/ported_from/social.txt), as far as the match server leaves it (the owner, 5 Dec 22:40 IST: online matches run
// on a server referee whose matchmaker pairs the players; its contract is the matchsrv lane's
// design/MATCH_SERVER.txt).
// PORTED: allowed(), the DUEL CHALLENGES FROM rule. It is the lobby's as much as QUICK MATCH's: Cloud shows a team
// invite and a group invite, and takes a GROUP CODE join, only from a player it allows (cloud.gd 2110, 5538, 5886:
// the social lane's Cloud.Teams, Cloud.Groups and Cloud.GroupCode; its 2108, a quick team challenge, is the search's).
// A duel challenge has the same rule in Cloud's own challenge_allowed (cloud.gd 2327). Cloud asks it over its own
// GameState (Allowed(game, id, mine), STEP 2d); Allowed(id, mine) reads NetMatch.Link, which the App sets (STEP 3's
// seam to the match server: the matchmaker's own allowed list).
// NOT PORTED, and why:
//  - the phone-to-phone pairing: the search's numbers (SEEK_S, SEEK_ALONE_S, SEEN_MS, SNUB_MS, SILENT_MS,
//    SILENT_AGAIN_MS, SNUBBED_MAX), its state and its loop (open, start's Cloud.seek_start, cancel, stop, _exit_tree,
//    _process with Cloud.send_seek, _saw, _on_seeker's quick duel challenge, _on_answered, skip_ms, _on_failed): the
//    match server's matchmaker pairs the players instead ("do not spend time on them": the owner's list of what the
//    match server replaces).
//  - the lobby side of START in LONE WOLF (DUEL CHALLENGES FROM NOBODY's notice, the search tab's time, CANCEL and
//    status_line): it drives the search, so it comes with the social lane's seam to the match server (STEP 3) and
//    the lobby screens (STEP 4).
using System;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    /// scripts/net_match.gd (class_name NetMatch): its rule of who may be paired with or challenge this phone.
    public static class NetMatch
    {
        /// What net_match.gd reads of the Game autoload: game.gd's friends, blocks and settings. The App gives
        /// NetMatch one that calls them (NetMatch.Link), the tests their own. GameState.IsFriend and IsBlocked are
        /// in now: Cloud calls Allowed(game, id, mine) over its own GameState, and this link stays for what has no
        /// Cloud at hand (CATCH-UP social STEP 3: the seam to the match server decides whether it goes).
        public interface ILink
        {
            /// Game.is_friend(id) (game.gd; data: GameState.IsFriend).
            bool IsFriend(string id);
            /// Game.is_blocked(id) (data: GameState.IsBlocked).
            bool IsBlocked(string id);
            /// Game.settings (data: GameState.Settings): what the player chose (challenges_from here).
            GDict Settings { get; }
        }

        /// The ILink NetMatch reads (Godot's Game is one for the whole app, as this is). Set by the App once
        /// GameState exists, by each test for its own run; null: a call that needs it throws.
        public static ILink Link { get; set; }

        static ILink L => Link ?? throw new InvalidOperationException("NetMatch.Link is not set: the App sets it once GameState exists");

        /// May a quick match pair this phone with `id`? DUEL CHALLENGES FROM decides (everyone, friends
        /// only, nobody); blocked players and this phone itself never.
        public static bool Allowed(string id, string mine)
        {
            if (string.IsNullOrEmpty(id) || id == mine || L.IsBlocked(id))
                return false;
            long whoMay = GV.Int(L.Settings.Get("challenges_from", GameState.CHALLENGES_EVERYONE));
            return whoMay == GameState.CHALLENGES_EVERYONE || (whoMay == GameState.CHALLENGES_FRIENDS && L.IsFriend(id));
        }

        /// [C#] allowed() over a GameState: the same rule, read from `game` (its friends and blocks, DUEL
        /// CHALLENGES FROM in its settings), not from NetMatch.Link. What Cloud asks (its own GameState: a team
        /// invite, cloud.gd 2108 and 2110); false without one (a Cloud of the relay lane's rigs takes no challenge).
        public static bool Allowed(GameState game, string id, string mine)
        {
            if (game == null || string.IsNullOrEmpty(id) || id == mine || game.IsBlocked(id))
                return false;
            long whoMay = GV.Int(game.Settings.Get("challenges_from", GameState.CHALLENGES_EVERYONE));
            return whoMay == GameState.CHALLENGES_EVERYONE || (whoMay == GameState.CHALLENGES_FRIENDS && game.IsFriend(id));
        }
    }
}
