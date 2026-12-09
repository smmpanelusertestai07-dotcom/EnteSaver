// Godot 4.7.2's RandomNumberGenerator and its global random functions (seed, randomize, randi, randf,
// randf_range, randi_range, randfn, rand_from_seed, Array.shuffle, Array.pick_random) in plain C#, bit for bit:
// the same seed gives the same numbers as Godot, which online matches rely on (room_rules.gd forced_gun and
// arena.gd's zone spots draw from Cloud.match_seed on every phone, Godot or Unity alike). Checked against
// Goldens/Core/rng.json (made by Godot itself with Goldens/Core/make_core.gd).
// Ported from Godot's core/math/random_pcg.h / random_pcg.cpp, core/math/random_number_generator.h,
// core/math/math_funcs.h / .cpp (the global generator), core/variant/variant_utility.cpp and
// core/variant/array.cpp, and from the PCG minimal C implementation Godot carries (thirdparty/misc/pcg.cpp:
// pcg32_random_r, pcg32_srandom_r, pcg32_boundedrand_r).
//
// Godot Engine: MIT licence, Copyright (c) 2014-present Godot Engine contributors, (c) 2007-2014 Juan
// Linietsky, Ariel Manzur. PCG Random Number Generation for C: Copyright 2014 Melissa O'Neill
// <oneill@pcg-random.org>, Apache License 2.0.
//
// TWO FLAVOURS, as in Godot. A generator made with new Pcg32() is a RandomNumberGenerator: its float results
// are float32 (real_t) widened to double (randf from two draws, randf_range and randfn in float32 with their
// arguments cut to float32, as Godot's bindings do). Pcg32.Global is the generator behind GDScript's global
// functions (Math::default_rand), and its Randf, RandfRange and Randfn are the global ones: randf() is
// (float)randi() / (float)0xFFFFFFFF from ONE draw (it can give 1.0), randf_range() a double from three draws
// and randfn() a double from six. Randi, RandiRange, Shuffle and PickRandom are the same in both. So a port writes
// rng.randf_range(a, b) as rng.RandfRange(a, b) and the global randf_range(a, b) as
// Pcg32.Global.RandfRange(a, b), and both give Godot's numbers.
//
// INTS. randi_range takes Godot's C++ int: the low 32 bits of each argument (randi_range(0, 4294967300) is
// randi_range(0, 4)); its results stay within int32.
//
// FLOATS. Every float32 step is cast back to float (C# may keep more precision between steps; a cast never
// does). The float and double conversions of the draws are exact or rounded once (the 64-bit significand of
// the double draws is converted here, not by the runtime's ulong -> double, which some runtimes round twice).
// cos, log and sqrt are the C library's, as in Godot (MathF.Cos / MathF.Log for the float32 randfn).
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace WolfArena.Core
{
    /// Godot's RandomNumberGenerator (PCG32), bit-exact: the same seed gives the same numbers as in Godot.
    public sealed class Pcg32
    {
        /// RandomPCG::DEFAULT_SEED: the seed a generator has before it is seeded or randomized.
        public const ulong DEFAULT_SEED = 12047754176567800795UL;
        /// PCG_DEFAULT_INC_64: the stream Godot always uses (RandomPCG::DEFAULT_INC), and randomize()'s addend.
        public const ulong DEFAULT_INC = 1442695040888963407UL;
        const ulong Multiplier = 6364136223846793005UL;

        ulong state;
        ulong inc;                // pcg32_random_t's inc: (DEFAULT_INC << 1) | 1
        ulong currentSeed;
        readonly bool global;

        /// RandomNumberGenerator.new(): seeded with DEFAULT_SEED, then randomized from the clock (randomize()).
        public Pcg32() : this(false)
        {
        }

        /// RandomNumberGenerator.new() with rng.seed = seed: the same generator as new Pcg32() { Seed = seed }
        /// (seeding replaces the whole state), without reading the clock first.
        public Pcg32(ulong seed)
        {
            SeedState(seed);
        }

        Pcg32(bool globalFunctions)
        {
            global = globalFunctions;
            SeedState(DEFAULT_SEED);
            Randomize();
        }

        /// The global randi() / randf() / randi_range() / shuffle() generator (randomized at start, as Godot
        /// randomizes it when the game starts). Its Randf, RandfRange and Randfn are the global functions' (see
        /// the header).
        public static Pcg32 Global { get; } = new Pcg32(true);

        /// rng.seed: setting it restarts the sequence (state and all); reading it gives the last seed set (or
        /// picked by Randomize), not the current state.
        public ulong Seed
        {
            get => currentSeed;
            set => SeedState(value);
        }

        /// rng.state: the generator's position. Setting it moves the generator there and leaves Seed as it was.
        public ulong State
        {
            get => state;
            set => state = value;
        }

        /// rng.randomize(): Seed = (unix time in whole seconds + Time.get_ticks_usec()) * State + DEFAULT_INC,
        /// Godot's formula. The clock is IClock when the app registered one, else the system's (its monotonic
        /// clock in microseconds standing in for the ticks).
        public void Randomize()
        {
            ulong unixSeconds, ticksUsec;
            if (Services.TryGet<IClock>(out var clock))
            {
                unixSeconds = unchecked((ulong)GodotNumbers.TruncToInt64(clock.UnixTime));
                ticksUsec = unchecked((ulong)clock.TicksUs);
            }
            else
            {
                unixSeconds = unchecked((ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                ticksUsec = unchecked((ulong)(Stopwatch.GetTimestamp() / Math.Max(1L, Stopwatch.Frequency / 1000000L)));
            }
            SeedState(unchecked((unixSeconds + ticksUsec) * state + DEFAULT_INC));
        }

        /// rng.randi() and the global randi(): the next 32 random bits.
        public uint Randi() => Next();

        /// rng.randf(): a float32 in [0, 1] (widened). Pcg32.Global: the global randf().
        public double Randf() => global ? GlobalRandf() : RandfFloat();

        /// rng.randf_range(from, to): float32, with from and to cut to float32. Pcg32.Global: the global
        /// randf_range(), in double.
        public double RandfRange(double from, double to)
        {
            if (global) return Randd() * (to - from) + from;
            float from32 = (float)from, to32 = (float)to;
            float r = RandfFloat();
            float span = (float)(to32 - from32);
            float scaled = (float)(r * span);
            return (float)(scaled + from32);
        }

        /// rng.randi_range(from, to) and the global randi_range(): an int from min(from, to) to max(from, to),
        /// both included, from the low 32 bits of each argument (Godot's C++ int).
        public long RandiRange(long from, long to)
        {
            int from32 = unchecked((int)from), to32 = unchecked((int)to);
            if (from32 == to32) return from32;
            long min = Math.Min(from32, to32), max = Math.Max(from32, to32);
            uint diff = unchecked((uint)(max - min));
            // (the whole int32 range: one more than diff does not fit, so a plain draw)
            if (diff == uint.MaxValue) return Next() + min;
            return Bounded(diff + 1u) + min;
        }

        /// rng.randfn(mean, deviation): a normally distributed float32 (Box-Muller), with mean and deviation cut
        /// to float32. Pcg32.Global: the global randfn(), in double.
        public double Randfn(double mean = 0.0, double deviation = 1.0)
        {
            if (global)
            {
                double t = Randd();
                // To prevent an INF from log(0), which would make the result NaN (Godot's comment).
                if (t < CmpEpsilon) t += CmpEpsilon;
                return mean + deviation * (Math.Cos(GMath.TAU * Randd()) * Math.Sqrt(-2.0 * Math.Log(t)));
            }
            float mean32 = (float)mean, deviation32 = (float)deviation;
            float temp = RandfFloat();
            if (temp < CmpEpsilon) temp = (float)(temp + CmpEpsilon);
            float angle = (float)((float)GMath.TAU * RandfFloat());
            double c = MathF.Cos(angle);
            double l = MathF.Log(temp);
            return (float)(mean32 + deviation32 * (c * Math.Sqrt(-2.0 * l)));
        }

        /// rng.rand_weighted(weights): an index picked with the chances the weights give (cut to float32, as
        /// Godot's PackedFloat32Array). Empty (or null) or a negative weight: Godot's error and -1, nothing
        /// drawn. When no index is hit (all zero, NaN or infinite weights), the last positive weight's index,
        /// or -1 when there is none.
        public long RandWeighted(double[] weights)
        {
            if (weights == null || weights.Length == 0)
            {
                GodotLog.Error("Weights array is empty.");
                return -1;
            }
            float sum = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                float w = (float)weights[i];
                if (w < 0)
                {
                    GodotLog.Error(GStr.Format("Weight array contains the negative value %f at index %d.", (double)w, (long)i));
                    return -1;
                }
                sum = (float)(sum + w);
            }
            float remaining = (float)(RandfFloat() * sum);
            for (int i = 0; i < weights.Length; i++)
            {
                remaining = (float)(remaining - (float)weights[i]);
                if (remaining < 0) return i;
            }
            for (int i = weights.Length - 1; i >= 0; i--)
            {
                if ((float)weights[i] > 0) return i;
            }
            return -1;
        }

        /// Array.shuffle() (Godot always draws from the global generator: call it on Pcg32.Global; another
        /// generator shuffles the same way with its own draws). Fisher-Yates from the end, one draw per item but
        /// the first.
        public void Shuffle<TItem>(IList<TItem> list)
        {
            int n = list.Count;
            if (n < 2) return;
            for (int i = n - 1; i >= 1; i--)
            {
                int j = (int)(Next() % (uint)(i + 1));
                TItem tmp = list[j];
                list[j] = list[i];
                list[i] = tmp;
            }
        }

        /// Array.pick_random() (on Pcg32.Global, as Godot): one draw modulo the size. An empty (or null) list
        /// logs Godot's error and gives default (GDScript's null), drawing nothing.
        public TItem PickRandom<TItem>(IList<TItem> list)
        {
            if (list == null || list.Count == 0)
            {
                GodotLog.Error("Can't take value from empty array.");
                return default;
            }
            return list[(int)(Next() % (uint)list.Count)];
        }

        /// rand_from_seed(seed)[0]: the first randi() of a generator seeded with seed. (Godot 4 returns the seed
        /// itself, unchanged, as the second element.)
        public static uint RandFromSeed(ulong seed) => new Pcg32(seed).Next();

        // --- PCG32 and Godot's draws ---------------------------------------------------------------------------

        const double CmpEpsilon = GMath.CMP_EPSILON;

        // pcg32_srandom_r(seed, DEFAULT_INC), as RandomPCG::seed calls it.
        void SeedState(ulong seed)
        {
            currentSeed = seed;
            state = 0;
            inc = (DEFAULT_INC << 1) | 1UL;
            Next();
            state = unchecked(state + seed);
            Next();
        }

        // pcg32_random_r: XSH RR, output from the old state.
        uint Next()
        {
            ulong old = state;
            state = unchecked(old * Multiplier + inc);
            uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
        }

        // pcg32_boundedrand_r: a draw below bound, without bias (draws below 2^32 % bound are thrown away).
        uint Bounded(uint bound)
        {
            uint threshold = unchecked(0u - bound) % bound;
            for (;;)
            {
                uint r = Next();
                if (r >= threshold) return r % bound;
            }
        }

        // RandomPCG::randf(): one draw for the exponent (its leading zeros), one for 32 significand bits with the
        // top and bottom bits set; a first draw of 0 gives 0.
        float RandfFloat()
        {
            uint protoExpOffset = Next();
            if (protoExpOffset == 0) return 0f;
            float significand = (float)(double)(Next() | 0x80000001u);
            return (float)(significand * (float)Pow2(-32 - LeadingZeros(protoExpOffset)));
        }

        // RandomPCG::randd(): the same in double with a 64-bit significand from two draws, the first the high
        // half (the order Godot's build evaluates them in: rng.json "global").
        double Randd()
        {
            uint protoExpOffset = Next();
            if (protoExpOffset == 0) return 0.0;
            ulong high = Next();
            ulong low = Next();
            ulong significand = (high << 32) | low | 0x8000000000000001UL;
            return U64ToDouble(significand) * Pow2(-64 - LeadingZeros(protoExpOffset));
        }

        // Math::randf(): (float)rand() / (float)RANDOM_32BIT_MAX, where (float)0xFFFFFFFF is 2^32.
        double GlobalRandf() => (float)((float)(double)Next() / 4294967296f);

        static int LeadingZeros(uint x)
        {
            if (x == 0) return 32;
            int n = 0;
            while ((x & 0x80000000u) == 0)
            {
                x <<= 1;
                n++;
            }
            return n;
        }

        // 2^e for -1022 <= e <= 0, exactly.
        static double Pow2(int e) => BitConverter.Int64BitsToDouble((long)(1023 + e) << 52);

        // A uint64 rounded to the nearest double once: halved with the lost bit kept (so a value just past a
        // halfway point still rounds up), converted as a signed int64 (rounded once by every runtime), doubled.
        internal static double U64ToDouble(ulong v)
        {
            if ((long)v >= 0) return (long)v;
            return (double)(long)((v >> 1) | (v & 1UL)) * 2.0;
        }
    }
}
