// speed lane: what a phone can hold, by the memory it reports and the class of its graphics chip, without an engine.
// Unity's own: the Godot game asks a phone for AUTO's first guess only (Tools/ported_from/world.txt has the reasons).
using System;

namespace WolfArena.Core.Rules
{
    /// <summary>
    /// What a phone can hold. Memory is what the phone reports in MB, always less than what it is sold with: one with 3 GB
    /// says 2,700 to 2,900, with 4 GB 3,500 to 3,900, with 6 GB about 5,600. `chip` is the class of its graphics chip
    /// (PerfGovernor.GpuTier): 1 strong, 0 middle or not known, -1 weak.
    /// </summary>
    public static class PhoneHolds
    {
        /// <summary>3 GB: a phone that reports less was sold with 3 GB or less.</summary>
        public const int SMALL_MB = 3072;

        /// <summary>4.2 GB: a phone that reports no more was sold with 4 GB or less.</summary>
        public const int MIDDLE_MB = 4300;

        /// <summary>5.5 GB: a phone with this much has memory to spare.</summary>
        public const int LARGE_MB = 5632;

        /// <summary>The highest graphics level (0 LOW .. 3 EXTREME) the phone can hold: LOW with a weak chip or under 3 GB,
        /// MEDIUM up to 4.2 GB, EXTREME only with memory to spare and a strong chip, else HIGH. AUTO picks none above it, and
        /// the settings say so of one picked by hand. Memory that is not known (0) limits nothing but EXTREME.</summary>
        public static int Most(int memoryMb, int chip)
        {
            if (chip < 0 || (memoryMb > 0 && memoryMb < SMALL_MB))
                return 0;
            if (memoryMb > 0 && memoryMb <= MIDDLE_MB)
                return 1;
            return BigShadow(memoryMb, chip) ? 3 : 2;
        }

        /// <summary>EXTREME's big sun shadow (ArenaLookRules.SunShadowMap): four times the texels to fill and to keep. A phone
        /// that does not say how much memory it has does not get it.</summary>
        public static bool BigShadow(int memoryMb, int chip) => memoryMb >= LARGE_MB && chip > 0;

        /// <summary>The level that is drawn for `level` on a phone whose highest one is `most` (Most): EXTREME only where it is held,
        /// on every other phone it is HIGH in everything.</summary>
        public static int Draws(int level, int most) => most >= 3 ? level : Math.Min(level, 2);

        /// <summary>The samples a pixel of a match's 3D picture at `level` (1: no smooth edges): a phone that does not hold HIGH draws it
        /// without them, a fifth of its graphics chip's work.</summary>
        public static int Samples(int level, int most) => most >= 2 ? ArenaLookRules.Msaa(level) : 1;
    }
}
