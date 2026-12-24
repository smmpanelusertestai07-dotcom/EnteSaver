// speed lane: this phone's own facts (Unity's SystemInfo) for the rules of what a phone can hold (Core.Rules PhoneHolds).
using System;
using UnityEngine;
using WolfArena.Core.Rules;

namespace WolfArena.Game.World
{
    /// What this phone can hold. Tests put a phone of theirs in.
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
        /// Its processor's name ("" where the device tells none): one name of a graphics chip stands for different numbers of cores
        /// (PerfGovernor.GpuTier).
        public static Func<string> Chip;

        // the device's own answers
        static readonly Func<bool> itsKind = () => Application.isMobilePlatform;
        static readonly Func<int> itsMemory = () => SystemInfo.systemMemorySize, itsCores = () => SystemInfo.processorCount;
        static readonly Func<string> itsGpu = () => SystemInfo.graphicsDeviceName, itsChip = () => chip ?? (chip = AskForTheChip());

        static string chip;              // asked once: a question to Android takes longer than one to the engine
        static int most = -1;            // the same: a chip's name is a new text each time, and the lobby asks for the level in every picture

        static ThisPhone() => AskTheDevice();

        /// The game's own answers, the device's.
        public static void AskTheDevice() => (Mobile, MemoryMb, Gpu, Cores, Chip) = (itsKind, itsMemory, itsGpu, itsCores, itsChip);

        /// The highest graphics level it can hold (PhoneHolds.Most).
        public static int Most()
        {
            bool device = ReferenceEquals(Mobile, itsKind) && ReferenceEquals(MemoryMb, itsMemory) && ReferenceEquals(Gpu, itsGpu)
                && ReferenceEquals(Chip, itsChip);
            if (device && most >= 0)
                return most;
            int now = !Mobile() ? ArenaLookRules.LEVELS - 1 : PhoneHolds.Most(MemoryMb(), Tier());
            if (device)
                most = now;
            return now;
        }

        /// EXTREME's big sun shadow (PhoneHolds.BigShadow).
        public static bool HoldsTheBigShadow() => !Mobile() || PhoneHolds.BigShadow(MemoryMb(), Tier());

        /// The level that is drawn for one picked (PhoneHolds.Draws: EXTREME as HIGH on a phone that does not hold it; the match, the
        /// lobby, the governor and the making of the programs all ask here), and its samples a pixel (PhoneHolds.Samples).
        public static int Draws(int level) => PhoneHolds.Draws(level, Most());
        public static int Samples(int level) => PhoneHolds.Samples(level, Most());

        static int Tier() => PerfGovernor.GpuTier(Gpu(), Chip());

#if UNITY_ANDROID && !UNITY_EDITOR
        // the processor's own name from Android 12 on; before it, or where the maker left it out, the board's
        static string AskForTheChip()
        {
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                using (var build = new AndroidJavaClass("android.os.Build"))
                {
                    if (version.GetStatic<int>("SDK_INT") >= 31)
                    {
                        string model = build.GetStatic<string>("SOC_MODEL");
                        if (!string.IsNullOrEmpty(model) && model != "unknown")      // (Build.UNKNOWN)
                            return build.GetStatic<string>("SOC_MANUFACTURER") + " " + model;
                    }
                    return build.GetStatic<string>("HARDWARE") + " " + build.GetStatic<string>("BOARD");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("WolfArena: the phone did not tell its processor's name (" + e.GetType().Name + ")");
                return "";
            }
        }
#else
        static string AskForTheChip() => "";
#endif
    }
}
