// The mobile lane (sp-mobile): Assets/WolfArena/Scripts/App/Mobile/AndroidPhone.cs. The Android services PhoneHost asks
// (ConnectivityManager, PowerManager, AudioManager, ActivityManager, SystemClock, the files folder's free space, the app's
// page in the settings), through Unity's JNI helpers; asked every second or few, never per frame, and for the memory on
// another thread. Every call is guarded: a missing service, an old Android or a refused call answers "nothing to say"
// and is logged once, so no phone and no setting can crash the game through here. Off a phone (the Editor, tests) it
// answers as a phone with nothing to say. Tests: Tests/App/PhoneHostTests.cs gives PhoneHost a stand-in (IPhoneCalls).
using System;
using UnityEngine;
using WolfArena.Core;
#if UNITY_ANDROID && !UNITY_EDITOR
using System.Diagnostics;
using System.Threading;
using UnityEngine.Android;
#endif

namespace WolfArena.App
{
    /// <summary>What PhoneHost asks the phone; AndroidPhone answers on a phone, a test's stand-in elsewhere.</summary>
    public interface IPhoneCalls
    {
        /// <summary>SystemClock.elapsedRealtime(): ms since boot, counting deep sleep; -1 where there is none.</summary>
        long SinceBootMs();

        /// <summary>The network of Unity's reachability `kind`, with what ConnectivityManager says of the active one.</summary>
        NetSample Net(NetKind kind);

        /// <summary>AudioManager.getMode() (PhoneCall's modes); -1 where it cannot tell.</summary>
        int AudioMode();

        /// <summary>PowerManager.getCurrentThermalStatus() (Android 10+); 0 where it cannot tell.</summary>
        int ThermalStatus();

        /// <summary>PowerManager.isPowerSaveMode(): Battery Saver is on.</summary>
        bool PowerSave();

        /// <summary>Opens the game's App info page in the phone's settings; false where it could not.</summary>
        bool OpenAppSettings();

        /// <summary>Activity.shouldShowRequestPermissionRationale(permission) (Android 6+); false elsewhere.</summary>
        bool ShouldExplain(string permission);

        /// <summary>The bytes the game may still write in its files folder (getFilesDir().getUsableSpace()); -1 where it
        /// cannot tell.</summary>
        long FreeBytes();

        /// <summary>Asks for the phone's memory (ActivityManager.getMemoryInfo()): MemoryTold has the answer some frames later. The
        /// question goes to another process, which reads the kernel's own counts for it: more than a frame of a cheap phone
        /// should wait for, so it is asked on another thread. One question at a time.</summary>
        void AskMemory();

        /// <summary>The answer to AskMemory, once; false while there is none (asked every frame: nothing is allocated).</summary>
        bool MemoryTold(out PhoneMemory memory);
    }

    /// <summary>Android's answers through JNI (see the file's head).</summary>
    public sealed class AndroidPhone : IPhoneCalls
    {
        /// <summary>NetworkCapabilities' NET_CAPABILITY_NOT_METERED, _VALIDATED and _CAPTIVE_PORTAL.</summary>
        public const int CAP_NOT_METERED = 11;
        public const int CAP_VALIDATED = 16;
        public const int CAP_CAPTIVE_PORTAL = 17;
        /// <summary>ConnectivityManager.RESTRICT_BACKGROUND_STATUS_ENABLED: Data Saver limits this app.</summary>
        public const int DATA_SAVER_ON = 3;
        /// <summary>Settings.ACTION_APPLICATION_DETAILS_SETTINGS and Intent.FLAG_ACTIVITY_NEW_TASK.</summary>
        public const string APP_DETAILS = "android.settings.APPLICATION_DETAILS_SETTINGS";
        public const int NEW_TASK = 0x10000000;

        /// <summary>Where the first few failed calls are told (as warnings).</summary>
        public ILog Log { get; }

        public AndroidPhone(ILog log = null)
        {
            Log = log;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        int sdk = -1;
        AndroidJavaObject connectivity;      // the services, found once and kept for the app's life
        AndroidJavaObject power;
        AndroidJavaObject audio;
        AndroidJavaClass systemClock;
        bool connectivityLooked, powerLooked, audioLooked;
        int failures;                        // calls that failed (the first few are logged)

        static AndroidJavaObject Context() => AndroidApplication.currentContext;

        int Sdk()
        {
            if (sdk < 0)
            {
                try
                {
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                        sdk = version.GetStatic<int>("SDK_INT");
                }
                catch (Exception e)
                {
                    sdk = 0;
                    Failed("Build.VERSION", e);
                }
            }
            return sdk;
        }

        AndroidJavaObject Service(string name, ref AndroidJavaObject kept, ref bool looked)
        {
            if (looked)
                return kept;
            looked = true;
            try
            {
                kept = Context()?.Call<AndroidJavaObject>("getSystemService", name);
            }
            catch (Exception e)
            {
                kept = null;
                Failed("getSystemService " + name, e);
            }
            return kept;
        }

        void Failed(string what, Exception e)
        {
            failures++;
            if (failures <= 5)
                Log?.Warn("[Phone] " + what + " failed: " + e.GetType().Name);
        }

        public long SinceBootMs()
        {
            try
            {
                systemClock ??= new AndroidJavaClass("android.os.SystemClock");
                return systemClock.CallStatic<long>("elapsedRealtime");
            }
            catch (Exception e)
            {
                Failed("elapsedRealtime", e);
                return -1;
            }
        }

        public NetSample Net(NetKind kind)
        {
            if (kind == NetKind.None)
                return NetSample.Offline;
            NetSample s = NetSample.Up(kind);
            AndroidJavaObject cm = Service("connectivity", ref connectivity, ref connectivityLooked);
            if (cm == null || Sdk() < 23)
                return s;
            try
            {
                using (AndroidJavaObject network = cm.Call<AndroidJavaObject>("getActiveNetwork"))
                {
                    if (network != null)
                    {
                        using (AndroidJavaObject caps = cm.Call<AndroidJavaObject>("getNetworkCapabilities", network))
                        {
                            if (caps != null)
                            {
                                s.Validated = caps.Call<bool>("hasCapability", CAP_VALIDATED);
                                s.CaptivePortal = caps.Call<bool>("hasCapability", CAP_CAPTIVE_PORTAL);
                                s.Metered = !caps.Call<bool>("hasCapability", CAP_NOT_METERED);
                            }
                        }
                    }
                }
                if (Sdk() >= 24)
                    s.DataSaver = cm.Call<int>("getRestrictBackgroundStatus") == DATA_SAVER_ON;
            }
            catch (Exception e)
            {
                Failed("ConnectivityManager", e);
            }
            return s;
        }

        public int AudioMode()
        {
            AndroidJavaObject am = Service("audio", ref audio, ref audioLooked);
            if (am == null)
                return -1;
            try
            {
                return am.Call<int>("getMode");
            }
            catch (Exception e)
            {
                Failed("AudioManager.getMode", e);
                return -1;
            }
        }

        public int ThermalStatus()
        {
            AndroidJavaObject pm = Service("power", ref power, ref powerLooked);
            if (pm == null || Sdk() < 29)
                return 0;
            try
            {
                return pm.Call<int>("getCurrentThermalStatus");
            }
            catch (Exception e)
            {
                Failed("PowerManager.getCurrentThermalStatus", e);
                return 0;
            }
        }

        public bool PowerSave()
        {
            AndroidJavaObject pm = Service("power", ref power, ref powerLooked);
            if (pm == null)
                return false;
            try
            {
                return pm.Call<bool>("isPowerSaveMode");
            }
            catch (Exception e)
            {
                Failed("PowerManager.isPowerSaveMode", e);
                return false;
            }
        }

        public bool OpenAppSettings()
        {
            try
            {
                AndroidJavaObject activity = AndroidApplication.currentActivity;   // Unity's own: never disposed here
                if (activity == null)
                    return false;
                string package = activity.Call<string>("getPackageName");
                using (var uris = new AndroidJavaClass("android.net.Uri"))
                using (AndroidJavaObject uri = uris.CallStatic<AndroidJavaObject>("parse", "package:" + package))
                using (var intent = new AndroidJavaObject("android.content.Intent", APP_DETAILS, uri))
                {
                    using (intent.Call<AndroidJavaObject>("addFlags", NEW_TASK)) { }
                    activity.Call("startActivity", intent);
                }
                return true;
            }
            catch (Exception e)
            {
                Failed("open the app's settings", e);
                return false;
            }
        }

        public bool ShouldExplain(string permission)
        {
            if (string.IsNullOrEmpty(permission) || Sdk() < 23)
                return false;
            try
            {
                AndroidJavaObject activity = AndroidApplication.currentActivity;   // Unity's own: never disposed here
                return activity != null && activity.Call<bool>("shouldShowRequestPermissionRationale", permission);
            }
            catch (Exception e)
            {
                Failed("shouldShowRequestPermissionRationale", e);
                return false;
            }
        }

        public long FreeBytes()
        {
            try
            {
                AndroidJavaObject context = Context();
                if (context == null)
                    return -1;
                using (AndroidJavaObject dir = context.Call<AndroidJavaObject>("getFilesDir"))
                    return dir != null ? dir.Call<long>("getUsableSpace") : -1;
            }
            catch (Exception e)
            {
                Failed("getUsableSpace", e);
                return -1;
            }
        }

        // The question about the memory. What it needs of Java is found once, on the main thread: Java's objects are held for the
        // app's life, and with its methods and fields they are good on every thread. The other thread only calls and reads.
        const int NOT_ASKED = 0, ASKED = 1, TOLD = 2, REFUSED = 3, NEVER = 4;
        volatile int memoryStep;              // (written last there, read first here: it hands memoryNow over)
        PhoneMemory memoryNow;
        AndroidJavaObject activities, memoryInfo;      // ActivityManager, and the MemoryInfo that it fills in
        bool activitiesLooked;
        IntPtr getMemoryInfo, availMem, threshold, lowMemory;
        jvalue[] memoryArgs;
        WaitCallback askMemory;

        public void AskMemory()
        {
            if (memoryStep == ASKED || memoryStep == NEVER || (askMemory == null && !FindMemory()))
                return;
            memoryStep = ASKED;
            ThreadPool.QueueUserWorkItem(askMemory);
        }

        bool FindMemory()
        {
            try
            {
                AndroidJavaObject am = Service("activity", ref activities, ref activitiesLooked);
                if (am != null)
                {
                    memoryInfo = new AndroidJavaObject("android.app.ActivityManager$MemoryInfo");
                    getMemoryInfo = AndroidJNI.GetMethodID(am.GetRawClass(), "getMemoryInfo", "(Landroid/app/ActivityManager$MemoryInfo;)V");
                    availMem = AndroidJNI.GetFieldID(memoryInfo.GetRawClass(), "availMem", "J");
                    threshold = AndroidJNI.GetFieldID(memoryInfo.GetRawClass(), "threshold", "J");
                    lowMemory = AndroidJNI.GetFieldID(memoryInfo.GetRawClass(), "lowMemory", "Z");
                    if (!JavaThrew() && getMemoryInfo != IntPtr.Zero && availMem != IntPtr.Zero && threshold != IntPtr.Zero && lowMemory != IntPtr.Zero)
                    {
                        memoryArgs = new[] { new jvalue { l = memoryInfo.GetRawObject() } };
                        Action read = ReadMemory;
                        askMemory = _ => AndroidJNI.InvokeAttached(read);      // (Java wants to know a thread that calls it)
                        return true;
                    }
                    Failed("ActivityManager.MemoryInfo", new MissingMemberException());
                }
            }
            catch (Exception e)
            {
                Failed("ActivityManager.getMemoryInfo", e);
            }
            memoryStep = NEVER;
            return false;
        }

        void ReadMemory()       // (the other thread)
        {
            int step = REFUSED;
            try
            {
                long before = Stopwatch.GetTimestamp();
                AndroidJNI.CallVoidMethod(activities.GetRawObject(), getMemoryInfo, memoryArgs);
                if (!JavaThrew())
                {
                    IntPtr info = memoryArgs[0].l;
                    long free = AndroidJNI.GetLongField(info, availMem), limit = AndroidJNI.GetLongField(info, threshold);
                    bool low = AndroidJNI.GetBooleanField(info, lowMemory);
                    memoryNow = new PhoneMemory(free, limit, low, (Stopwatch.GetTimestamp() - before) * 1000.0 / Stopwatch.Frequency);
                    step = TOLD;
                }
            }
            catch (Exception)
            {
                step = REFUSED;                // (MemoryTold says it, on the main thread)
            }
            memoryStep = step;
        }

        /// <summary>The last call of AndroidJNI ended in one of Java's exceptions (it is cleared: the thread can go on).</summary>
        static bool JavaThrew()
        {
            IntPtr thrown = AndroidJNI.ExceptionOccurred();
            if (thrown == IntPtr.Zero)
                return false;
            AndroidJNI.ExceptionClear();
            AndroidJNI.DeleteLocalRef(thrown);
            return true;
        }

        public bool MemoryTold(out PhoneMemory memory)
        {
            int step = memoryStep;
            if (step == TOLD)
            {
                memory = memoryNow;
                memoryStep = NOT_ASKED;
                return true;
            }
            memory = default;
            if (step == REFUSED)
            {
                memoryStep = NEVER;           // (a phone that refuses once is not asked again)
                Failed("ActivityManager.getMemoryInfo", new InvalidOperationException());
            }
            return false;
        }
#else
        // ---------------------------------------------------------------- not on a phone: nothing to say

        public long SinceBootMs() => -1;
        public NetSample Net(NetKind kind) => kind == NetKind.None ? NetSample.Offline : NetSample.Up(kind);
        public int AudioMode() => -1;
        public int ThermalStatus() => 0;
        public bool PowerSave() => false;
        public bool OpenAppSettings() => false;
        public bool ShouldExplain(string permission) => false;
        public long FreeBytes() => -1;
        public void AskMemory() { }

        public bool MemoryTold(out PhoneMemory memory)
        {
            memory = default;
            return false;
        }
#endif
    }
}
