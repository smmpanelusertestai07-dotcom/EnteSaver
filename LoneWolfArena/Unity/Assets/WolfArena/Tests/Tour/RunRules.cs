// The qa lane (STEP 2): scripts/autotest.gd (pin f469903), the engine-free half of the harness's own runs _run_screens,
// _run_sim, _run_death and _run_victory: their numbers, the lines they log (byte for byte: GDScript's % is GStr.Format,
// an int as a long, a float as a double, a bool as a bool), who won a simulated match and the sim's exit code, the
// scripted player's walk along a navigation path, and the line of a walkthrough screen that is not in this build yet
// (the port's own: Godot has every screen). The runs themselves are the engine's half: ScreensTour.cs, SimTour.cs,
// DeathTour.cs, VictoryTour.cs. Engine-free: Unity compiles it into WolfArena.Tour.Tests, dotnet into
// Dotnet/WolfArena.Tour.Tests (RunRulesTests).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    /// <summary>A fighter's shot counters as the runs read them (fighter.gd stats: shots, hits, headshots, damage).</summary>
    public readonly struct ShotCount
    {
        public readonly long Shots;
        public readonly long Hits;
        public readonly long Headshots;

        /// <summary>stats.damage: a float (the hits' damage summed).</summary>
        public readonly double Damage;

        public ShotCount(long shots, long hits, long headshots, double damage)
        {
            Shots = shots;
            Hits = hits;
            Headshots = headshots;
            Damage = damage;
        }
    }

    public static class RunRules
    {
        /// <summary>arena.gd Phase: PREP 0, FIGHT 1, END 2 (BREAK 3).</summary>
        public const int PHASE_PREP = 0;
        public const int PHASE_FIGHT = 1;
        public const int PHASE_END = 2;

        /// <summary>_run_screens: the bot is brought this far in front of the player for the fight's pictures (m).</summary>
        public const double SCREENS_BOT_AHEAD = 13.0;

        /// <summary>_run_screens: FIRE's finger (touch index) and its first presses' steps (0.05 s each).</summary>
        public const int SCREENS_FINGER = 5;
        public const int SCREENS_FIRE_STEPS = 30;

        /// <summary>_run_screens: the step of the first presses whose frame is 08_firing.</summary>
        public const int SCREENS_FIRING_SHOT = 12;

        /// <summary>_run_screens: how long the scripted fight goes on after the first presses (s, 0.05 a step).</summary>
        public const double SCREENS_FIGHT_S = 12.0;

        /// <summary>_run_screens: the wait for the results (ms of real time: the end delay runs on game time, which lags
        /// far behind real time at a few FPS).</summary>
        public const long SCREENS_RESULTS_MS = 90000;

        /// <summary>_run_sim: the simulated match's limit (ms of real time), at this time scale.</summary>
        public const long SIM_LIMIT_MS = 240000;
        public const double SIM_TIME_SCALE = 3.0;

        /// <summary>_run_sim: the scripted player fights a bot it sees within this distance (m), else walks to it.</summary>
        public const double SIM_FIGHT_RANGE = 40.0;

        /// <summary>_run_sim: a new path to the bot every this many seconds of physics ticks.</summary>
        public const double SIM_PATH_EVERY = 0.5;

        /// <summary>_run_sim: the scripted player heals under this HP, with a medkit, at this chance a tick.</summary>
        public const double SIM_HEAL_BELOW = 90.0;
        public const double SIM_HEAL_CHANCE = 0.01;

        /// <summary>_run_victory: the fight's range (m), its limit (s, 0.05 a step), its path's period and FIRE's finger.</summary>
        public const double VICTORY_FIGHT_RANGE = 45.0;
        public const double VICTORY_LIMIT_S = 90.0;
        public const double VICTORY_PATH_EVERY = 0.6;
        public const int VICTORY_FINGER = 6;

        /// <summary>_run_victory: the wait for the results (s, 0.5 a step).</summary>
        public const double VICTORY_RESULTS_S = 30.0;

        /// <summary>The scripted player's walk: a path's corner counts as reached this close across (m).</summary>
        public const double PATH_REACHED = 0.8;

        /// <summary>_run_death: its lines (one each 0.5 s).</summary>
        public const int DEATH_LINES = 10;

        /// <summary>_run_screens: "screens done: player_hp=%d bot_hp=%d" (roundi of each HP).</summary>
        public static string ScreensDone(double playerHp, double botHp) =>
            GStr.Format("screens done: player_hp=%d bot_hp=%d", GMath.Roundi(playerHp), GMath.Roundi(botHp));

        /// <summary>A screen of the walkthrough this build does not have yet (the port's own line: no picture, so
        /// tools/qa/compare.py, which compares the PNGs both folders hold, leaves it out).</summary>
        public static string Skipped(string shot, string what) =>
            GStr.Format("screens: %s skipped: %s is not in this build yet", shot, what);

        /// <summary>_run_sim's first result line.</summary>
        public static string SimResult(int phase, double elapsed, double playerHp, double botHp) =>
            GStr.Format("SIM RESULT phase=%d elapsed=%.1fs player_hp=%d bot_hp=%d", (long)phase, elapsed,
                GMath.Roundi(playerHp), GMath.Roundi(botHp));

        /// <summary>_run_sim's shot counters line (the damage, a float, as %d: cut to an int).</summary>
        public static string SimShots(ShotCount player, ShotCount bot) =>
            GStr.Format("player shots=%d hits=%d heads=%d dmg=%d | bot shots=%d hits=%d heads=%d dmg=%d",
                player.Shots, player.Hits, player.Headshots, player.Damage, bot.Shots, bot.Hits, bot.Headshots, bot.Damage);

        /// <summary>_run_sim: "player" when only the player is alive, "bot" when only the bot is, else "timeout".</summary>
        public static string Winner(bool playerAlive, bool botAlive) =>
            playerAlive && !botAlive ? "player" : (botAlive && !playerAlive ? "bot" : "timeout");

        public static string WinnerLine(bool playerAlive, bool botAlive) => GStr.Format("winner=%s", Winner(playerAlive, botAlive));

        /// <summary>_run_sim's last line, 3.5 s after the match: the results shown, the profile's matches.</summary>
        public static string ResultsShown(bool shown, long matches) => GStr.Format("results_shown=%s matches=%d", shown, matches);

        /// <summary>_run_sim's exit code: 0 once the match reached its END, else 1.</summary>
        public static int SimExitCode(int phase) => phase == PHASE_END ? 0 : 1;

        /// <summary>_run_death's line `i` (0..9), 0.5 s apart after the player is killed.</summary>
        public static string DeathLine(int i, int phase, double endT, bool shown, double timeScale) =>
            GStr.Format("t=%.1f phase=%d end_t=%.2f shown=%s ts=%.2f", 0.5 * (i + 1), (long)phase, endT, shown, timeScale);

        /// <summary>_run_victory's line once somebody won (or the time ran out).</summary>
        public static string VictoryLine(double playerHp, double botHp, double t) =>
            GStr.Format("victory run: player_hp=%d bot_hp=%d t=%.1f", GMath.Roundi(playerHp), GMath.Roundi(botHp), t);

        /// <summary>
        /// The scripted player's walk along a navigation path (_run_sim, _run_victory; Godot space): the corner `idx` of
        /// `path` counts as reached within PATH_REACHED across (the height left out: to.y = 0) and the next one becomes the
        /// goal; else the player turns to it, level, and runs at it. True when it turns and runs (aim_yaw =
        /// atan2(-dir.x, -dir.z) in `aimYaw`, aim_pitch 0, move_dir forward), false when it only moved on to the next
        /// corner or the path is walked to its end. Godot's Vector3 maths (float32: GVec3).
        /// </summary>
        public static bool PathStep(IReadOnlyList<GVec3> path, ref int idx, GVec3 pos, out double aimYaw)
        {
            aimYaw = 0.0;
            if (path == null || idx >= path.Count)
                return false;
            GVec3 to = path[idx] - pos;
            to.y = 0f;
            if (to.Length() < PATH_REACHED)
            {
                idx += 1;
                return false;
            }
            GVec3 dir = to.Normalized();
            aimYaw = Math.Atan2(-dir.x, -dir.z);
            return true;
        }
    }
}
