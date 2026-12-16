// The qa lane (STEP 2): scripts/autotest.gd (pin f469903) _run_perf, its engine-free half: the run's numbers, the worst
// frame of a round's views, a round's report and the PERF lines it logs, byte for byte (GDScript's % is GStr.Format,
// JSON.stringify is GodotJson.Stringify: sorted keys, Godot's number spelling). What it measures, the engine's half:
// PerfTour.cs (ProfilerRecorder). Engine-free: Unity compiles it into WolfArena.Tour.Tests, dotnet into
// Dotnet/WolfArena.Tour.Tests (RunRulesTests).
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class PerfRules
    {
        /// <summary>Two back-to-back matches (the leak check), each seen from 8 yaws, 0.4 s apart, once its fight is on
        /// (the fight waited for 300 times 0.1 s at most).</summary>
        public const int ROUNDS = 2;
        public const int VIEWS = 8;
        public const double VIEW_WAIT_S = 0.4;
        public const int FIGHT_TRIES = 300;

        /// <summary>The player's aim_yaw for view `k` (an eighth of a turn each, Godot radians).</summary>
        public static double ViewYaw(int k) => k * GMath.TAU / 8.0;

        /// <summary>A round's worst frame so far: {"draw_calls": 0, "primitives": 0, "objects": 0} (ints).</summary>
        public static GDict Worst() => new GDict { { "draw_calls", 0L }, { "primitives", 0L }, { "objects", 0L } };

        /// <summary>A view's frame into the round's worst: each count's maximum (maxi).</summary>
        public static void TakeView(GDict worst, long drawCalls, long primitives, long objects)
        {
            worst["draw_calls"] = GMath.Maxi(GV.Int(worst["draw_calls"]), drawCalls);
            worst["primitives"] = GMath.Maxi(GV.Int(worst["primitives"]), primitives);
            worst["objects"] = GMath.Maxi(GV.Int(worst["objects"]), objects);
        }

        /// <summary>The report's key of round `round` ("round_0", "round_1").</summary>
        public static string RoundKey(int round) => GStr.Format("round_%d", (long)round);

        /// <summary>
        /// A round's report: its worst frame and the counts after it (Performance.get_monitor gives floats: nodes,
        /// objects, orphans; the static memory in MB snapped to 0.1).
        /// </summary>
        public static GDict Round(GDict worst, double nodes, double objects, double orphans, double staticBytes) => new GDict
        {
            { "worst", worst },
            { "nodes", nodes },
            { "objects", objects },
            { "orphans", orphans },
            { "static_mem_mb", GMath.Snapped(staticBytes / 1048576.0, 0.1) },
        };

        /// <summary>"PERF round %d %s" with the round's report as JSON.stringify writes it (sorted keys).</summary>
        public static string RoundLine(int round, GDict report) => GStr.Format("PERF round %d %s", (long)round, GodotJson.Stringify(report));

        /// <summary>The lobby's counts after the matches (floats, as %d: cut to ints).</summary>
        public static string LobbyLine(double nodes, double orphans) => GStr.Format("PERF lobby nodes=%d orphans=%d", nodes, orphans);
    }
}
