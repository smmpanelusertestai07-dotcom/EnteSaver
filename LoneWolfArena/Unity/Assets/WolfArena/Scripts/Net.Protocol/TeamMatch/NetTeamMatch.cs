// Social lane: Assets/WolfArena/Scripts/Net.Protocol/TeamMatch/NetTeamMatch.cs, assembly WolfArena.Net.Protocol
// (engine-free). Ported from the Godot game at the pin 19eeff1: scripts/net_team_match.gd (DUO / SQUAD QUICK MATCH,
// class_name TeamMatch; Tools/ported_from/social.txt), as far as the match server leaves it (the owner, 5 Dec
// 22:40 IST: online matches run on a server referee whose matchmaker forms them; its contract is the matchsrv lane's
// design/MATCH_SERVER.txt).
// PORTED: FILL_S and fill_s(), how long a DUO / SQUAD search waits for players before this player's team plays
// against bots on this phone (TeamArena.offline_match: an offline match, which stays on the phone).
// NOT PORTED, and why:
//  - the phone-to-phone pairing: SEEK_S, SEEN_MS, SNUB_MS, the search's state and its loop (open, start's
//    Cloud.team_seek_start, cancel, stop, _exit_tree, _process with Cloud.send_seek, _saw, _on_seeker's quick team
//    challenge, _on_answered, _on_failed): the match server's matchmaker forms the match instead (the owner's list of
//    what it replaces).
//  - the popup (_build, _word, _end, _on_modal_closed, the timer and BOTS IN lines), the fall-back to bots
//    (_fill_with_bots) and a group's START (_group_tick over Cloud.group_start): UI and the search's state, which
//    come with the social lane's seam to the match server (STEP 3) and the lobby screens (STEP 4).
using System;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// scripts/net_team_match.gd (class_name TeamMatch): the DUO / SQUAD search's wait for players.
    public static class NetTeamMatch
    {
        public const double FILL_S = 25.0;          // LW_FILL_S overrides it in test runs

        /// How long the search waits for another player before the match against bots: FILL_S, or
        /// LW_FILL_S in test runs of the editor binary (never an exported game).
        public static double FillS() => FillSFrom(EnvFillS());

        /// fill_s() with LW_FILL_S's value `env` ("": not set): maxf(float(env), 1.0), Godot's float() of a text
        /// (to_float: "abc" is 0) and maxf (a > b ? a : b), else FILL_S.
        internal static double FillSFrom(string env)
        {
            if (string.IsNullOrEmpty(env))
                return FILL_S;
            double v = GV.Float(env);
            return v > 1.0 ? v : 1.0;
        }

        /// The environment's LW_FILL_S, read only where Godot reads it (`not OS.has_feature("template")`: the
        /// editor binary the tests run): in the Unity Editor and under dotnet, never in a player build.
        internal static string EnvFillS()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            return Environment.GetEnvironmentVariable("LW_FILL_S") ?? "";
#else
            return "";
#endif
        }
    }
}
