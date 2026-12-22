// The lan lane, STEP 2: Assets/WolfArena/Scripts/Net/Transport/UnityLanNet.cs. What lan.gd reaches of the engine and
// the phone, as the Lan's ILanNet (Net.Protocol/Lan/LanSockets.cs) on Unity: PacketPeerUDP.new() (UnityUdpPeer, the
// relay lane's: broadcast and the bind rules lan.gd's discovery needs), StreamPeerTCP.new() (UnityTcpPeer),
// TCPServer.new() (UnityTcpServer), IP.get_local_addresses() and the Wi-Fi multicast lock (lan.gd _multicast_lock: the
// function it is made with, App/Platform/MulticastLock.cs's Acquire, Android's WifiManager by JNI; none elsewhere).
// App's LanHooks makes the game's. Unity only (Tools/ported_from/gap_lan_page.txt, THE PHONE'S OWN ADDRESSES): the
// addresses are put right by Android's own list of the phone's networks (Net.Protocol's LanAddresses over App/Platform/
// AndroidNetworks.cs's List, given as the lock is), which also tells of a VPN or of mobile data in the way (ILanPhone).
// IP.get_local_addresses() AS GODOT GIVES IT (core/io/ip.cpp, drivers/unix/ip_unix.cpp): every address of every
// interface, up or down, IPv4 and IPv6, as Godot writes an address (a.b.c.d; IPv6 as eight groups of lower-case hex
// without leading zeros, "fe80:0:0:0:0:0:0:1", no scope); the interfaces in the reverse of the system's order (Godot
// puts each in front of the list), each one's addresses in the system's order. lan.gd's local_address() takes the first
// private IPv4 address of that list.
// PER FRAME: LocalAddresses() makes a new list each call (Godot's too): lan.gd asks for it once a second in a match
// (_dropped_out), when HOST or JOIN opens and when a beacon goes out (broadcast_addresses), never every frame.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using WolfArena.Core;
using WolfArena.Net.Protocol;

namespace WolfArena.Net
{
    /// <summary>The game's sockets and phone for a Lan (lan.gd's PacketPeerUDP, StreamPeerTCP, TCPServer, IP and
    /// Android's multicast lock).</summary>
    public sealed class UnityLanNet : ILanNet, ILanPhone
    {
        readonly Func<IMulticastLock> multicastLock;
        readonly LanAddresses addresses;

        /// <summary>`multicastLock` acquires the Wi-Fi multicast lock (null: none, as on every platform but Android);
        /// `networks` is Android's list of the phone's networks and `clock` the game's (null: none, the system's list of
        /// addresses alone).</summary>
        public UnityLanNet(Func<IMulticastLock> multicastLock = null, Func<IReadOnlyList<PhoneNetwork>> networks = null, IClock clock = null)
        {
            this.multicastLock = multicastLock;
            addresses = new LanAddresses(GodotIp.LocalAddresses, clock != null ? networks : null, () => clock?.TicksMs ?? 0);
        }

        public IUdpPeer NewUdp() => new UnityUdpPeer();

        public ITcpPeer NewTcp() => new UnityTcpPeer();

        public ITcpServer NewTcpServer() => new UnityTcpServer();

        public string[] LocalAddresses() => addresses.List();

        public void Look() => addresses.Look();

        public string Hint() => addresses.Hint();

        public IMulticastLock AcquireMulticastLock()
        {
            try
            {
                return multicastLock?.Invoke();
            }
            catch (Exception)
            {
                return null;                 // (Godot: no lock when the Wi-Fi service or its lock is not there)
            }
        }
    }

    /// <summary>Godot's IPAddress as text and IP.get_local_addresses().</summary>
    public static class GodotIp
    {
        /// <summary>String(IPAddress): an IPv4 address (an IPv4-mapped IPv6 one too) as a.b.c.d, an IPv6 address as eight
        /// groups of lower-case hex without leading zeros; "" for none.</summary>
        public static string Text(IPAddress ip)
        {
            if (ip == null)
                return "";
            if (ip.AddressFamily == AddressFamily.InterNetworkV6 && ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();
            byte[] b = ip.GetAddressBytes();
            if (b.Length == 4)
            {
                return b[0].ToString(CultureInfo.InvariantCulture) + "." + b[1].ToString(CultureInfo.InvariantCulture) + "."
                       + b[2].ToString(CultureInfo.InvariantCulture) + "." + b[3].ToString(CultureInfo.InvariantCulture);
            }
            if (b.Length != 16)
                return "";
            var text = new StringBuilder(39);
            for (int i = 0; i < 8; i++)
            {
                if (i > 0)
                    text.Append(':');
                text.Append((b[2 * i] << 8 | b[2 * i + 1]).ToString("x", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        /// <summary>IP.get_local_addresses(): this phone's addresses as Godot lists them (above); empty when the system
        /// gives no list.</summary>
        public static string[] LocalAddresses()
        {
            var interfaces = new List<List<IPAddress>>();
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    var mine = new List<IPAddress>();
                    try
                    {
                        foreach (UnicastIPAddressInformation a in nic.GetIPProperties().UnicastAddresses)
                            mine.Add(a.Address);
                    }
                    catch (Exception)
                    {
                        // (an interface whose addresses cannot be read lists none)
                    }
                    interfaces.Add(mine);
                }
            }
            catch (Exception)
            {
                return Array.Empty<string>();
            }
            return Listed(interfaces);
        }

        /// <summary>Godot's order for these interfaces' addresses (each interface's in the system's order): the last
        /// interface first; IPv4 and IPv6 only, each as Godot writes it.</summary>
        public static string[] Listed(IReadOnlyList<IReadOnlyList<IPAddress>> interfaces)
        {
            var found = new List<string>();
            for (int i = interfaces.Count - 1; i >= 0; i--)
            {
                foreach (IPAddress ip in interfaces[i])
                {
                    if (ip != null && (ip.AddressFamily == AddressFamily.InterNetwork || ip.AddressFamily == AddressFamily.InterNetworkV6))
                        found.Add(Text(ip));
                }
            }
            return found.ToArray();
        }
    }
}
