// speed lane: what a phone can hold, by the memory it reports and the class of its graphics chip, without an engine.
// Unity's own: the Godot game asks a phone for AUTO's first guess only (Tools/ported_from/world.txt has the reasons).

namespace WolfArena.Core.Rules
{
    /// <summary>
    /// What a phone can hold. Memory is what the phone reports in MB, always less than what it is sold with: one with 3 GB
    /// says 2,700 to 2,900, with 4 GB 3,500 to 3,900, with 6 GB about 5,600. `chip` is the class of its graphics chip
    /// (PerfGovernor.GpuTier): 1 strong, 0 middle or not known, -1 weak.
    /// </summary>
    public static class PhoneHolds
    {
        /// <summary>5.5 GB: a phone with this much has memory to spare.</summary>
        public const int LARGE_MB = 5632;

        /// <summary>EXTREME's big sun shadow (ArenaLookRules.SunShadowMap): four times the texels to fill and to keep. A phone
        /// that does not say how much memory it has does not get it.</summary>
        public static bool BigShadow(int memoryMb, int chip) => memoryMb >= LARGE_MB && chip > 0;
    }
}
