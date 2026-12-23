// speed lane: this phone's own facts (Unity's SystemInfo) for the rules of what a phone can hold (Core.Rules PhoneHolds).
using System;
using UnityEngine;
using WolfArena.Core.Rules;

namespace WolfArena.Game.World
{
    /// What this phone can hold. Asked as a graphics level is set, never in a frame. Tests put a phone of theirs in.
    public static class ThisPhone
    {
        /// A phone or a tablet. A computer (the Editor's too) holds everything.
        public static Func<bool> Mobile;
        /// The memory it reports, in MB (0: not known).
        public static Func<int> MemoryMb;
        /// Its graphics chip's name, as the driver gives it.
        public static Func<string> Gpu;
        /// Its processor's cores.
        public static Func<int> Cores;

        static ThisPhone() => AskTheDevice();

        /// The game's own answers, the device's.
        public static void AskTheDevice()
        {
            Mobile = () => Application.isMobilePlatform;
            MemoryMb = () => SystemInfo.systemMemorySize;
            Gpu = () => SystemInfo.graphicsDeviceName;
            Cores = () => SystemInfo.processorCount;
        }

        /// The highest graphics level it can hold (PhoneHolds.Most).
        public static int Most() => !Mobile() ? ArenaLookRules.LEVELS - 1 : PhoneHolds.Most(MemoryMb(), PerfGovernor.GpuTier(Gpu()));

        /// EXTREME's big sun shadow (PhoneHolds.BigShadow).
        public static bool HoldsTheBigShadow() => !Mobile() || PhoneHolds.BigShadow(MemoryMb(), PerfGovernor.GpuTier(Gpu()));
    }
}
