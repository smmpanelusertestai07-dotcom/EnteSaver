// The lan lane: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanAddresses.cs. [Unity only: Tools/ported_from/gap_lan_page.txt,
// THE PHONE'S OWN ADDRESSES] The phone's own addresses for PLAY WITHOUT INTERNET: IP.get_local_addresses(), the system's
// list of its interfaces as lan.gd reads it, put right by what Android itself says of the phone's networks
// (ConnectivityManager: App/Platform/AndroidNetworks.cs). lan.gd takes the first private address of the system's list for
// the local network's; an address of mobile data or of a VPN can be private too (10.x), and only Android's own list tells
// those from a Wi-Fi. A phone's own hotspot is on no list of Android's: its address comes from the system's.
// WHAT IT COSTS: the system's list is read when the Lan asks (once a second at most, as lan.gd). Android (binder calls, a
// few ms) is asked only when that list changed (and twice more in the 8 s after it: a network is registered a moment after
// its address shows), when the player opened the page, tapped HOST or JOIN or came back to the app (Look), while the
// system gives no list at all (every 3 s), and while the open page shows a hint (every 3 s). In a match whose networks stay
// as they are it is never asked.
using System;
using System.Collections.Generic;

namespace WolfArena.Net.Protocol
{
    /// <summary>What carries one of the phone's networks.</summary>
    public enum PhoneCarrier
    {
        /// Something this game knows nothing of: its addresses are neither added nor taken away.
        Other,
        /// Wi-Fi, a cable, Bluetooth or USB: another phone can be on it.
        Local,
        /// Mobile data (a satellite's too): nobody near by is on it.
        Mobile,
        /// A VPN's tunnel (it also names the network it runs on).
        Vpn,
    }

    /// <summary>One of the phone's networks as Android's ConnectivityManager lists it.</summary>
    public sealed class PhoneNetwork
    {
        /// NetworkCapabilities' TRANSPORT_ numbers.
        public const int CELLULAR = 0, WIFI = 1, BLUETOOTH = 2, ETHERNET = 3, VPN = 4, USB = 8, SATELLITE = 10;

        public readonly PhoneCarrier Carrier;
        /// The network this app's connections take (ConnectivityManager.getActiveNetwork: a VPN's only when it carries this app).
        public readonly bool Active;
        /// Its addresses as text (LinkProperties.getLinkAddresses).
        public readonly IReadOnlyList<string> Addresses;

        public PhoneNetwork(PhoneCarrier carrier, bool active, IReadOnlyList<string> addresses)
        {
            Carrier = carrier;
            Active = active;
            Addresses = addresses ?? Array.Empty<string>();
        }

        /// <summary>What carries a network of these transports (NetworkCapabilities.hasTransport). A VPN names its own
        /// network's transport beside VPN, so VPN comes first.</summary>
        public static PhoneCarrier CarrierOf(Func<int, bool> hasTransport) =>
            hasTransport(VPN) ? PhoneCarrier.Vpn
            : hasTransport(WIFI) || hasTransport(ETHERNET) || hasTransport(BLUETOOTH) || hasTransport(USB) ? PhoneCarrier.Local
            : hasTransport(CELLULAR) || hasTransport(SATELLITE) ? PhoneCarrier.Mobile
            : PhoneCarrier.Other;

        /// <summary>The addresses in a list of Android's LinkAddress texts joined by commas ("192.168.1.23/24,fe80::1/64":
        /// LinkAddress.toString's documented form).</summary>
        public static IReadOnlyList<string> AddressesOf(string joined)
        {
            var found = new List<string>();
            foreach (string one in (joined ?? "").Split(','))
            {
                int slash = one.IndexOf('/');
                string a = (slash < 0 ? one : one.Substring(0, slash)).Trim();
                if (a != "")
                    found.Add(a);
            }
            return found;
        }
    }

    /// <summary>This phone's addresses for a Lan: the system's list, put right by Android's own (see the file's head).</summary>
    public sealed class LanAddresses
    {
        /// Android is asked again so long after the system's list changed (ms).
        static readonly long[] AGAIN_MS = { 2000, 8000 };
        /// Android is asked this often while the system gives no list (ms).
        public const long NO_LIST_ASK_MS = 3000;
        /// Android is asked this often while the page shows a hint (ms).
        public const long HINT_ASK_MS = 3000;
        /// Two looks of the player's are at least so far apart (ms).
        public const long LOOK_GAP_MS = 1000;
        /// Hint takes a list read so lately as it is (ms): the page asks for both.
        const long READ_GAP_MS = 500;

        /// Hint's answers: a VPN carries this app's connections; mobile data carries them while a Wi-Fi is joined.
        public const string HINT_VPN = "vpn", HINT_MOBILE = "mobile";

        readonly Func<string[]> system;
        readonly Func<IReadOnlyList<PhoneNetwork>> networks;
        readonly Func<long> nowMs;
        readonly HashSet<string> shown = new HashSet<string>(StringComparer.Ordinal);   // the IPv4 addresses the system's list ever had
        string[] seen;                   // the system's list as read last (null: never)
        string[] list = Array.Empty<string>();
        string hint = "";
        long changedMs, askedMs, readMs;
        int again;                       // (AGAIN_MS's next)
        bool look = true;                // (the first question asks Android)

        /// <param name="system">IP.get_local_addresses() (GodotIp.LocalAddresses).</param>
        /// <param name="networks">Android's list of the phone's networks, null from it when it gave none (null: not on
        /// Android, the system's list alone).</param>
        /// <param name="nowMs">Time.get_ticks_msec().</param>
        public LanAddresses(Func<string[]> system, Func<IReadOnlyList<PhoneNetwork>> networks, Func<long> nowMs)
        {
            this.system = system ?? throw new ArgumentNullException(nameof(system));
            this.networks = networks;
            this.nowMs = nowMs ?? throw new ArgumentNullException(nameof(nowMs));
        }

        /// <summary>The player looks at the page, taps HOST or JOIN, or came back to the app: the next question asks Android
        /// too.</summary>
        public void Look() => look = true;

        /// <summary>This phone's addresses now. Without 127.0.0.1, which every phone has: the system gave no list, so these
        /// are only the ones Android tells (none: nobody tells; a hotspot's own is not among them).</summary>
        public string[] List()
        {
            string[] now = system() ?? Array.Empty<string>();
            if (networks == null)
                return now;
            long t = nowMs();
            readMs = t;
            bool first = seen == null;
            bool ask = first || (look && t - askedMs >= LOOK_GAP_MS);
            look = false;
            if (first || !Same(now, seen))
            {
                seen = now;
                foreach (string a in now)
                {
                    if (IsIpv4(a))
                        shown.Add(a);
                }
                changedMs = t;
                again = 0;
                ask = true;
            }
            else if (again < AGAIN_MS.Length && t - changedMs >= AGAIN_MS[again])
            {
                while (again < AGAIN_MS.Length && t - changedMs >= AGAIN_MS[again])
                    again++;
                ask = true;
            }
            else if (now.Length == 0 && t - askedMs >= NO_LIST_ASK_MS)
                ask = true;
            if (ask)
                Ask(t);
            return list;
        }

        /// <summary>Why this phone may not reach the other one: HINT_VPN, HINT_MOBILE, or "" (nothing that Android tells).</summary>
        public string Hint()
        {
            if (networks == null)
                return "";
            long t = nowMs();
            if (seen == null || look || t - readMs >= READ_GAP_MS)
                List();
            if (hint != "" && t - askedMs >= HINT_ASK_MS)
                Ask(t);
            return hint;
        }

        void Ask(long t)
        {
            askedMs = t;
            IReadOnlyList<PhoneNetwork> known = networks();
            list = Merged(seen, known, shown);
            hint = HintOf(known);
        }

        /// <summary>
        /// The system's list as Android's networks put it right: without the addresses of mobile data and of a VPN, with a
        /// Wi-Fi's (or a cable's) that the system does not list. One the system's list had before (`shown`) and has no more is
        /// gone: Android keeps a lost network a moment longer. No list of the system's: Android's local addresses alone. No
        /// answer of Android's (null): the system's list.
        /// </summary>
        public static string[] Merged(string[] system, IReadOnlyList<PhoneNetwork> networks, ICollection<string> shown = null)
        {
            if (networks == null)
                return system;
            var local = new List<string>();
            var away = new List<string>();
            foreach (PhoneNetwork n in networks)
            {
                List<string> to = n.Carrier == PhoneCarrier.Local ? local
                    : n.Carrier == PhoneCarrier.Mobile || n.Carrier == PhoneCarrier.Vpn ? away : null;
                if (to == null)
                    continue;
                foreach (string a in n.Addresses)
                {
                    if (IsIpv4(a))
                        to.Add(a);
                }
            }
            var all = new List<string>(system.Length + local.Count);
            foreach (string a in system)
            {
                if (!away.Contains(a) || local.Contains(a))
                    all.Add(a);
            }
            foreach (string a in local)
            {
                if (!all.Contains(a) && (system.Length == 0 || shown == null || !shown.Contains(a)))
                    all.Add(a);
            }
            return all.ToArray();
        }

        /// <summary>Hint for these networks: the VPN this app's connections take, or the mobile data they take although a
        /// Wi-Fi is joined (a hotspot without internet: Android keeps mobile data for the apps, and nothing sent there reaches
        /// a phone on the Wi-Fi).</summary>
        public static string HintOf(IReadOnlyList<PhoneNetwork> networks)
        {
            if (networks == null)
                return "";
            bool mobile = false, local = false;
            foreach (PhoneNetwork n in networks)
            {
                if (n.Active && n.Carrier == PhoneCarrier.Vpn)
                    return HINT_VPN;
                mobile |= n.Active && n.Carrier == PhoneCarrier.Mobile;
                local |= n.Carrier == PhoneCarrier.Local && n.Addresses.Count > 0;
            }
            return mobile && local ? HINT_MOBILE : "";
        }

        /// a.b.c.d (the local network's play has no other).
        static bool IsIpv4(string a) => !string.IsNullOrEmpty(a) && a.IndexOf(':') < 0 && a.IndexOf('.') > 0;

        static bool Same(string[] a, string[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal))
                    return false;
            }
            return true;
        }
    }
}
