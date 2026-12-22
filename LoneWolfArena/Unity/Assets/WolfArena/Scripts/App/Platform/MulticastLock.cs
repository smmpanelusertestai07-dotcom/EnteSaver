// The lan lane, STEP 2: Assets/WolfArena/Scripts/App/Platform/MulticastLock.cs. The Android half of lan.gd's
// _multicast_lock: Android drops broadcast packets to save power unless the app holds a Wi-Fi multicast lock, so PLAY
// WITHOUT INTERNET holds one while HOST or JOIN is open (its beacons and seeks are broadcasts). As lan.gd, by JNI: the
// application context (AndroidRuntime.getApplicationContext()), its "wifi" service, createMulticastLock("lonewolf"),
// setReferenceCounted(false), acquire(); release() when HOST and JOIN close. The manifest asks for
// CHANGE_WIFI_MULTICAST_STATE (Editor/LanManifestSetup.cs, after core's AndroidManifestSetup, as Godot's export preset
// does): without it acquire() throws a SecurityException. A phone that gets no lock goes on without it, as lan.gd does,
// and says so once a run in the game's log (NoLock), so a JOIN list that stays empty on such a phone has its reason in
// logcat. Every other platform has no lock: Acquire gives null at once, with no line (Godot: OS.get_name() != "Android"
// returns). App's LanHooks gives Acquire to the Lan's sockets (Net's UnityLanNet).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace WolfArena.App
{
    /// <summary>Android's Wi-Fi multicast lock for lan.gd's discovery (none on other platforms).</summary>
    public static class MulticastLock
    {
        /// <summary>The lock's tag, lan.gd's.</summary>
        public const string TAG = "lonewolf";

        /// <summary>The start of the line a phone without the lock logs (NoLock), once a run.</summary>
        public const string NO_LOCK = "WolfArena: PLAY WITHOUT INTERNET runs without the Wi-Fi multicast lock (";

        static bool told;

        /// <summary>lan.gd _multicast_lock(true): a new lock, not reference counted, acquired; null where there is none
        /// (not Android; on a phone: no Wi-Fi service, or the system refused it, which NoLock says).</summary>
        public static IMulticastLock Acquire()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidJavaObject made = null;
            try
            {
                using (AndroidJavaObject context = AndroidApplication.currentContext?.Call<AndroidJavaObject>("getApplicationContext"))
                using (AndroidJavaObject wifi = context?.Call<AndroidJavaObject>("getSystemService", "wifi"))
                {
                    if (wifi == null)
                    {
                        NoLock("no Wi-Fi service");
                        return null;
                    }
                    made = wifi.Call<AndroidJavaObject>("createMulticastLock", TAG);
                    if (made == null)
                    {
                        NoLock("no lock made");
                        return null;
                    }
                    made.Call("setReferenceCounted", false);
                    made.Call("acquire");
                    if (NotHeld(made.Call<bool>("isHeld")))
                    {
                        made.Dispose();
                        return null;
                    }
                    return new Held(made);
                }
            }
            catch (Exception e)
            {
                made?.Dispose();
                NoLock(e.GetType().Name + ": " + e.Message);
                return null;
            }
#else
            return null;
#endif
        }

        /// <summary>
        /// A phone got no lock (Acquire's Android branch; `why`: a SecurityException when the manifest does not ask for
        /// CHANGE_WIFI_MULTICAST_STATE): one warning a run in the game's log (Debug's without one). HOST and JOIN go on
        /// without the lock, as lan.gd's do. Public for the tests: off a phone Acquire never comes here.
        /// </summary>
        public static void NoLock(string why)
        {
            if (told)
                return;
            told = true;
            string line = NO_LOCK + why + "): a phone that drops broadcasts to save power may not find the other phone";
            if (Services.TryGet<ILog>(out var log))
                log.Warn(line);
            else
                Debug.LogWarning(line);
        }

        /// <summary>A phone that took acquire() without a word but holds no lock (`isHeld`, MulticastLock.isHeld()): it runs
        /// without one, which NoLock says. Public for the tests, as NoLock.</summary>
        public static bool NotHeld(bool isHeld)
        {
            if (!isHeld)
                NoLock("not held");
            return !isHeld;
        }

        /// <summary>Tests only: NoLock says it again.</summary>
        public static void ResetForTests() => told = false;

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>A lock acquired: Release() is lan.gd's _mlock.call("release").</summary>
        sealed class Held : IMulticastLock
        {
            AndroidJavaObject held;

            internal Held(AndroidJavaObject held) => this.held = held;

            public void Release()
            {
                if (held == null)
                    return;
                try
                {
                    held.Call("release");
                }
                catch (Exception)
                {
                    // (released already, or the Wi-Fi service went away: nothing is held either way)
                }
                held.Dispose();
                held = null;
            }
        }
#endif
    }
}
