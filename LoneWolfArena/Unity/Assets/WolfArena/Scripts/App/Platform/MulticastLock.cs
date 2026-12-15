// The lan lane, STEP 2: Assets/WolfArena/Scripts/App/Platform/MulticastLock.cs. The Android half of lan.gd's
// _multicast_lock: Android drops broadcast packets to save power unless the app holds a Wi-Fi multicast lock, so PLAY
// WITHOUT INTERNET holds one while HOST or JOIN is open (its beacons and seeks are broadcasts). As lan.gd, by JNI: the
// application context (AndroidRuntime.getApplicationContext()), its "wifi" service, createMulticastLock("lonewolf"),
// setReferenceCounted(false), acquire(); release() when HOST and JOIN close. The manifest asks for
// CHANGE_WIFI_MULTICAST_STATE (Editor/AndroidManifestSetup.cs, as Godot's export preset does). Every other platform has
// no lock: Acquire gives null at once (Godot: OS.get_name() != "Android" returns). App's LanHooks gives Acquire to the
// Lan's sockets (Net's UnityLanNet).
using System;
using UnityEngine;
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

        /// <summary>lan.gd _multicast_lock(true): a new lock, not reference counted, acquired; null where there is none
        /// (not Android, no Wi-Fi service, or the system refused it).</summary>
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
                        return null;
                    made = wifi.Call<AndroidJavaObject>("createMulticastLock", TAG);
                    if (made == null)
                        return null;
                    made.Call("setReferenceCounted", false);
                    made.Call("acquire");
                    return new Held(made);
                }
            }
            catch (Exception)
            {
                made?.Dispose();
                return null;
            }
#else
            return null;
#endif
        }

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
