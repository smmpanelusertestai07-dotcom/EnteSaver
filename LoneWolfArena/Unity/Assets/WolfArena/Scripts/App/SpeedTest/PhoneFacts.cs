using System;
using UnityEngine;
using UnityEngine.Profiling;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;

namespace WolfArena.App
{
    /// <summary>
    /// What the speed test's page says of the phone (SpeedPhone): its model, Android, chips, screen, memory and heat, asked
    /// once, when the steps are over (the questions to Android take longer than a picture). No permission is needed for any of
    /// them, and none names the phone's owner. What cannot be told stays unknown ("-").
    /// </summary>
    public static class PhoneFacts
    {
        /// <summary>The facts now; `heatBefore` what Heat() said when the test began, `limit` the pictures a second the test
        /// asked for.</summary>
        public static SpeedPhone Ask(int heatBefore, int limit)
        {
            double hz = ScreenHz();
            var p = new SpeedPhone
            {
                Model = SystemInfo.deviceModel,
                Android = SystemInfo.operatingSystem,
                Chip = SystemInfo.processorType,
                Cores = SystemInfo.processorCount,
                GraphicsChip = SystemInfo.graphicsDeviceName,
                Interface = SystemInfo.graphicsDeviceType.ToString(),
                MemoryMb = SystemInfo.systemMemorySize,
                EngineMb = Mb(Profiler.GetTotalAllocatedMemoryLong()),
                DriverMb = Known(Mb(Profiler.GetAllocatedMemoryForGraphicsDriver())),
                Width = Screen.width,
                Height = Screen.height,
                Hz = hz,
                LimitFps = Limit(limit, hz),
                HeatBefore = heatBefore,
                HeatAfter = Heat(),
                Build = BuildInfo.UnityVersionName + " (" + GStr.Format("%d", BuildInfo.UnityVersionCode) + ")",
            };
            AskAndroid(p);
            return p;
        }

        /// <summary>The most pictures a second there can be: what the game asks for, or the screen's rate where that is less.</summary>
        public static double Limit(int asked, double hz) => asked > 0 && (hz <= 1.0 || asked < hz) ? asked : hz;

        /// <summary>The screen's rate now: the phone's own word, else the engine's.</summary>
        public static double ScreenHz() => Math.Round(PerfGovernor.ScreenRate(PerfGovernor.PhoneRate(), Screen.currentResolution.refreshRateRatio.value), 1);

        /// <summary>Android's word for the phone's heat, 0 .. 6; -1 where there is none to ask.</summary>
        public static int Heat() => PhoneHost.Current != null && PhoneHost.Current.Calls != null ? PhoneHost.Current.Calls.ThermalStatus() : -1;

        static double Mb(long bytes) => bytes / 1048576.0;
        static double Known(double mb) => mb > 0.0 ? mb : -1.0;

#if UNITY_ANDROID && !UNITY_EDITOR
        static void AskAndroid(SpeedPhone p)
        {
            Try(() =>
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                using (var build = new AndroidJavaClass("android.os.Build"))
                {
                    p.Android = version.GetStatic<string>("RELEASE");
                    p.Model = build.GetStatic<string>("MANUFACTURER") + " " + build.GetStatic<string>("MODEL");
                    // (the chip's own name from Android 12 on; before it the board's)
                    p.Chip = version.GetStatic<int>("SDK_INT") >= 31
                        ? build.GetStatic<string>("SOC_MANUFACTURER") + " " + build.GetStatic<string>("SOC_MODEL")
                        : build.GetStatic<string>("HARDWARE") + " " + build.GetStatic<string>("BOARD");
                }
            });
            Try(() =>
            {
                using (var debug = new AndroidJavaClass("android.os.Debug"))
                    p.AppMb = debug.CallStatic<long>("getPss") / 1024.0;      // (KB)
            });
            Try(() =>
            {
                var activity = UnityEngine.Android.AndroidApplication.currentContext;      // Unity's own: not disposed here
                using (var manager = activity.Call<AndroidJavaObject>("getSystemService", "activity"))
                using (var info = new AndroidJavaObject("android.app.ActivityManager$MemoryInfo"))
                {
                    manager.Call("getMemoryInfo", info);
                    p.MemoryMb = Mb(info.Get<long>("totalMem"));
                    p.FreeMb = Mb(info.Get<long>("availMem"));
                    p.MemoryLow = info.Get<bool>("lowMemory");
                }
            });
        }

        static void Try(Action ask)
        {
            try
            {
                ask();
            }
            catch (Exception e)
            {
                Debug.LogWarning("WolfArena: speed test: the phone did not tell a fact (" + e.GetType().Name + ")");
            }
        }
#else
        static void AskAndroid(SpeedPhone p)
        {
        }
#endif
    }
}
