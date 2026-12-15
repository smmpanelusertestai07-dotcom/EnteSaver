// The qa lane (STEP 4): tests/flow_soak.gd (pin 6882252), the engine-free half of the FLOW SOAK: lobby -> match ->
// results -> lobby, N times in one process, the object, node and memory counts watched for leaks. Its rounds, the way
// each match ends (round i % 3: the bot killed, the player killed, a time-out), its limits and the lines it logs byte for
// byte (GDScript's % is GStr.Format). The run and Godot's monitors in Unity: FlowSoak.cs, Monitors.cs. Engine-free:
// Unity compiles it into WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests (FlowSoakRulesTests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class FlowSoakRules
    {
        /// <summary>Over a limit at the end: measured again every 0.5 s for up to this long before it counts.</summary>
        public const double SETTLE_S = 8.0;

        public const double SETTLE_STEP_S = 0.5;
        public const long DEFAULT_ROUNDS = 6;

        /// <summary>How each round's match ends (round i: KINDS[i % 3]).</summary>
        public static readonly ReadOnlyCollection<string> KINDS = Array.AsReadOnly(new[] { "bot killed", "player killed", "time-out" });

        /// <summary>The damage that kills at once (9999 on the bot's head, the player's body).</summary>
        public const double KILL_DAMAGE = 9999.0;

        /// <summary>A round's result waited for this long at most (s, 0.5 s a step), at 4 times the game's speed.</summary>
        public const double RESULT_WAIT_S = 200.0;

        public const double RESULT_STEP_S = 0.5;
        public const double TIME_SCALE = 4.0;

        /// <summary>The hall's floor is at 0: a corpse must stay on it (no lower than this).</summary>
        public const double SANK_BELOW = -0.1;

        /// <summary>The round whose counts are the base (round 0 warms caches: shared clips, weapon scenes, textures).</summary>
        public const long BASE_ROUND = 1;

        /// <summary>The growth checked once there are this many rounds.</summary>
        public const long GROWTH_FROM = 4;

        // The growth's limits, Godot's: Unity's counts are other numbers (Monitors: the Editor's own objects in the
        // object count, the managed heap in the memory). TODO(integration): calibrate them in the first Unity soak run
        // (rounds 1 to 3 of a healthy build) and note the values here and in Tools/ported_from/qa.txt.
        public const long NODE_SLACK = 5;
        public const long OBJECT_SLACK = 400;
        public const long MEM_SLACK = 24 * 1048576;

        /// <summary>LW_ROUNDS (at least 1; its edges not stripped, as Godot reads it), 6 when unset.</summary>
        public static long Rounds(Func<string, string> env)
        {
            string v = env("LW_ROUNDS") ?? "";
            return v != "" ? GMath.Maxi(GStr.ToInt(v), 1) : DEFAULT_ROUNDS;
        }

        public static string KindOf(long round) => KINDS[(int)(round % 3)];

        public static string NeverFightWhat(long round) => GStr.Format("round %d: never reached FIGHT", round);

        public static string NoResultsWhat(long round) => GStr.Format("round %d: results never shown", round);

        public static string SankWhat(long round, double lowest) => GStr.Format("round %d: the dead fighter sank to y=%.2f", round, lowest);

        public static string OrphansWhat(long round, long orphans) => GStr.Format("round %d: %d orphan nodes", round, orphans);

        /// <summary>A round's counts back in the lobby (`mem`: the static memory, bytes).</summary>
        public static string RoundLine(long round, long nodes, long objects, long resources, long orphans, long mem) =>
            GStr.Format("round %d (%s): nodes=%d objects=%d resources=%d orphans=%d static_mem=%.1f MB", round, KindOf(round), nodes,
                objects, resources, orphans, mem / 1048576.0);

        /// <summary>Over a limit (the memory or the objects): measured again before it counts.</summary>
        public static bool Over(long mem, long objects, long baseMem, long baseObjects) =>
            mem > baseMem + MEM_SLACK || objects > baseObjects + OBJECT_SLACK;

        public static string MeasuredAgainLine(double waited, long nodes, long objects, long resources, long mem) =>
            GStr.Format("measured again %.1f s later: nodes=%d objects=%d resources=%d static_mem=%.1f MB", waited, nodes, objects,
                resources, mem / 1048576.0);

        /// <summary>What grew across the rounds (the nodes, the objects, the static memory), each a failure.</summary>
        public static List<string> Growth(long baseNodes, long nodes, long baseObjects, long objects, long baseMem, long mem)
        {
            var fails = new List<string>();
            if (nodes > baseNodes + NODE_SLACK)
                fails.Add(GStr.Format("node count grew from %d to %d across rounds", baseNodes, nodes));
            if (objects > baseObjects + OBJECT_SLACK)
                fails.Add(GStr.Format("object count grew from %d to %d across rounds", baseObjects, objects));
            if (mem > baseMem + MEM_SLACK)
                fails.Add(GStr.Format("static memory grew %.1f MB across rounds", (mem - baseMem) / 1048576.0));
            return fails;
        }

        public static string FailLine(string what) => "FAIL " + what;

        public static string DoneLine(long bad) => GStr.Format("FLOW SOAK DONE bad=%d", bad);
    }
}
