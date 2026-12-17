// The qa lane (STEP 4): tests/bench_lobby.gd (pin d979e41), the engine-free half of the lobby's frame-time bench (a
// measure, no check; it needs a renderer: tools/qa/capture.sh runs it): its options (LW_BENCH_*) and its one line, byte for
// byte: the frame times kept as Godot keeps them (a PackedFloat32Array: float32 milliseconds), their median, 90th
// percentile and mean, the renderer's CPU time a frame and the last frame's draw calls, primitives and objects. The run:
// BenchLobby.cs. Engine-free: Unity compiles it into WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests
// (BenchLobbyRulesTests).
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class BenchLobbyRules
    {
        /// <summary>CharacterModel.LEGENDARY_ID: NIGHT ALPHA, the aura's outfit (the bench's default). TODO(chars): the
        /// chars lane's CharacterModel.LEGENDARY_ID.</summary>
        public const string DEFAULT_BUNDLE = "wolf";

        /// <summary>The lobby is looked for this long (s) after the run starts.</summary>
        public const double FIRST_WAIT_S = 1.5;

        public const string NO_LOBBY_LINE = "BENCH no lobby";

        /// <summary>The bench's options (environment, as Godot reads them: not stripped).</summary>
        public sealed class Options
        {
            public string Bundle;
            public long Graphics;
            public double Warm;
            public long Frames;
        }

        public static Options Read(Func<string, string> env)
        {
            string bundle = env("LW_BENCH_BUNDLE") ?? "";
            string graphics = env("LW_BENCH_GRAPHICS") ?? "";
            string warm = env("LW_BENCH_WARM") ?? "";
            string frames = env("LW_BENCH_FRAMES") ?? "";
            return new Options
            {
                Bundle = bundle != "" ? bundle : DEFAULT_BUNDLE,
                Graphics = graphics != "" ? GStr.ToInt(graphics) : 0,
                Warm = warm != "" ? GStr.ToFloat(warm) : 3.0,
                Frames = frames != "" ? GStr.ToInt(frames) : 400,
            };
        }

        /// <summary>A frame's time as Godot keeps it: (now - last) / 1000.0 ms from microsecond ticks, in a float32.</summary>
        public static float FrameMs(long nowUsec, long lastUsec) => (float)((nowUsec - lastUsec) / 1000.0);

        /// <summary>
        /// The bench's line. `times`: the frames' times (ms, float32, in their order); `cpu`: the renderer's CPU time summed
        /// over them (ms); `drawCalls`, `primitives`, `objects`: the last frame's. The median is sorted[n / 2], the 90th
        /// percentile sorted[int(n * 0.9)], the mean the float32 times summed in order over maxf(n, 1).
        /// </summary>
        public static string Line(Options o, IReadOnlyList<float> times, double cpu, long drawCalls, long primitives, long objects)
        {
            long n = o.Frames;
            var sorted = new List<float>(times);
            sorted.Sort();
            double mean = 0.0;
            foreach (float t in times)
                mean += t;
            mean /= GMath.Maxf(n, 1);
            return GStr.Format("BENCH lobby graphics=%d bundle=%s frames=%d median_ms=%.2f p90_ms=%.2f mean_ms=%.2f cpu_ms=%.2f " +
                               "draw_calls=%d primitives=%d objects=%d", o.Graphics, o.Bundle, n, (double)sorted[(int)(n / 2)],
                (double)sorted[(int)(long)(n * 0.9)], mean, cpu / GMath.Maxf(n, 1), drawCalls, primitives, objects);
        }
    }
}
