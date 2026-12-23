// The lan lane: Assets/WolfArena/Scripts/App/Platform/AndroidNetworks.cs. [Unity only: Tools/ported_from/gap_lan_page.txt, THE
// PHONE'S OWN ADDRESSES] Android's own list of the phone's networks for PLAY WITHOUT INTERNET, by JNI: the application
// context's "connectivity" service (ConnectivityManager), getAllNetworks(), and of each what carries it
// (getNetworkCapabilities, hasTransport), its addresses (getLinkProperties, getLinkAddresses: joined by TextUtils.join, one
// call for the list) and whether this app's connections take it (getActiveNetwork). It only reads: nothing is opened,
// asked for or bound. The manifest has the one permission it needs, ACCESS_NETWORK_STATE (Editor/LanManifestSetup.cs).
// The phone's own hotspot is on no such list. A phone that gives none goes on with the system's list alone, as lan.gd
// does, and says so once a run in the game's log (NoList). Every other platform has none: List gives null at once. App's
// LanHooks gives List to the Lan's sockets (Net's UnityLanNet), whose LanAddresses asks only when something changed; what
// is made of it is there too, and tested there.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Net.Protocol;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace WolfArena.App
{
    /// <summary>ConnectivityManager's networks for the Lan's addresses (none on other platforms).</summary>
    public static class AndroidNetworks
    {
        /// <summary>The start of the line a phone without the list logs (NoList), once a run.</summary>
        public const string NO_LIST = "WolfArena: PLAY WITHOUT INTERNET runs without Android's list of networks (";

        static bool told;

        /// <summary>The phone's networks now; null where there is no such list (not Android; on a phone: no such service, or
        /// the system refused it, which NoList says).</summary>
        public static IReadOnlyList<PhoneNetwork> List()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (AndroidJavaObject context = AndroidApplication.currentContext?.Call<AndroidJavaObject>("getApplicationContext"))
                using (AndroidJavaObject connectivity = context?.Call<AndroidJavaObject>("getSystemService", "connectivity"))
                {
                    if (connectivity == null)
                    {
                        NoList("no connectivity service");
                        return null;
                    }
                    var found = new List<PhoneNetwork>();
                    AndroidJavaObject[] all = connectivity.Call<AndroidJavaObject[]>("getAllNetworks");
                    long active;
                    using (AndroidJavaObject used = connectivity.Call<AndroidJavaObject>("getActiveNetwork"))
                        active = used != null ? used.Call<long>("getNetworkHandle") : NONE;
                    foreach (AndroidJavaObject network in all ?? Array.Empty<AndroidJavaObject>())
                    {
                        using (network)
                        {
                            PhoneNetwork one = network != null ? Read(connectivity, network, active) : null;
                            if (one != null)
                                found.Add(one);
                        }
                    }
                    return found;
                }
            }
            catch (Exception e)
            {
                NoList(e.GetType().Name + ": " + e.Message);
                return null;
            }
#else
            return null;
#endif
        }

        /// <summary>
        /// A phone gave no list (List's Android branch; `why`: a SecurityException when the manifest does not ask for
        /// ACCESS_NETWORK_STATE): one warning a run in the game's log (Debug's without one). Public for the tests: off a phone
        /// List never comes here.
        /// </summary>
        public static void NoList(string why)
        {
            if (told)
                return;
            told = true;
            string line = NO_LIST + why + "): it cannot tell a Wi-Fi's address from one of mobile data or a VPN";
            if (Services.TryGet<ILog>(out var log))
                log.Warn(line);
            else
                Debug.LogWarning(line);
        }

        /// <summary>Tests only: NoList says it again.</summary>
        public static void ResetForTests() => told = false;

#if UNITY_ANDROID && !UNITY_EDITOR
        /// (no network's getNetworkHandle)
        const long NONE = -1;

        /// <summary>One network of the list (`active`: the handle of the one this app's connections take); null when it went
        /// away meanwhile.</summary>
        static PhoneNetwork Read(AndroidJavaObject connectivity, AndroidJavaObject network, long active)
        {
            using (AndroidJavaObject can = connectivity.Call<AndroidJavaObject>("getNetworkCapabilities", network))
            using (AndroidJavaObject link = connectivity.Call<AndroidJavaObject>("getLinkProperties", network))
            {
                if (can == null || link == null)
                    return null;
                string addresses = "";
                using (AndroidJavaObject its = link.Call<AndroidJavaObject>("getLinkAddresses"))
                using (var text = new AndroidJavaClass("android.text.TextUtils"))
                {
                    if (its != null)
                        addresses = text.CallStatic<string>("join", ",", its);
                }
                return new PhoneNetwork(PhoneNetwork.CarrierOf(t => can.Call<bool>("hasTransport", t)),
                    active != NONE && network.Call<long>("getNetworkHandle") == active, PhoneNetwork.AddressesOf(addresses));
            }
        }
#endif
    }
}
