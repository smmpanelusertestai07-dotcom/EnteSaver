// Relay lane, STEP 2e: Assets/WolfArena/Scripts/Net/Transport/UnityUdpPeer.cs. Godot's PacketPeerUDP (core/io/
// packet_peer_udp.cpp, Godot 4.7.2) as IUdpPeer on a non-blocking System.Net.Sockets.Socket: what lan.gd (PLAY WITHOUT
// INTERNET's broadcast and multicast) and net_direct.gd (the direct path's STUN and UDP) call. The direct path is not
// ported (the OWNER CHANGE of 5 Dec 22:40: it goes with online matches to the match server), so INetFactory.NewUdp
// has no caller in the game; the LAN lane's discovery is ported (Net.Protocol's Lan.Discovery makes its peer through
// UnityLanNet.NewUdp; PLAY WITHOUT INTERNET stays hidden: LobbyRules.LAN_SHOWN). Held to Godot's own
// answers: Goldens/Relay/transport.txt (make_transport.gd, its udp.* cases) by UnityUdpPeerTests, on this machine only.
// THE GODOT RULES KEPT: bind checks in Godot's order (ERR_ALREADY_IN_USE while open, ERR_INVALID_PARAMETER for an
// address that is neither "*" nor a whole IP address, or a port outside 0-65535; a port another socket holds:
// ERR_UNAVAILABLE, nothing left open); "*" is a dual-stack IPv6 socket where the system has IPv6 (an IPv4 sender is
// named in its IPv4 form), else IPv4; put_packet needs set_dest_address (ERR_UNCONFIGURED), opens a socket of the
// destination's kind when none is (the system then gives it a port), sends nothing for an empty packet (Godot's
// PacketPeer::_put_packet answers OK at once), ERR_BUSY when the system's buffer is full, FAILED on another error;
// set_dest_address resolves a name (ERR_CANT_RESOLVE); get_available_packet_count is -1 while no socket is open;
// received packets wait in a buffer of recv_buf_size rounded up to a power of two (Godot's RingBuffer, 24 bytes of
// sender and size per packet, one byte of the ring never used: a packet that does not fit is dropped); the last
// packet's sender stays readable after close(); close() keeps the destination (a put_packet after it opens a new
// socket).
// THE C# DIFFERENCES: SO_REUSEADDR, which Unity's runtime sets on every socket it makes, is taken off again (Godot's
// sockets have none); join_multicast_group / leave_multicast_group find the interface by name through
// NetworkInterface (Godot: IP.get_local_interfaces), and an error of the system's is FAILED; LAN's step (deferred)
// proves them on the phone, with Android's MulticastLock.
// PER FRAME: the receive buffer is made once; a packet read is its own byte[] (Godot's get_packet gives a new array).
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using WolfArena.Core;
using WolfArena.Server;

[assembly: InternalsVisibleTo("WolfArena.Net.Tests")]      // (UnityUdpPeerTests: a resolver of their own)

namespace WolfArena.Net
{
    /// <summary>Godot's PacketPeerUDP on a non-blocking UDP socket; the game makes it through NetFactory.</summary>
    public sealed class UnityUdpPeer : IUdpPeer
    {
        /// <summary>Godot's Error codes this class answers.</summary>
        public const int OK = 0, FAILED = 1, ERR_UNAVAILABLE = 2, ERR_UNCONFIGURED = 3, ERR_CANT_CREATE = 20,
            ERR_ALREADY_IN_USE = 22, ERR_CANT_RESOLVE = 26, ERR_INVALID_PARAMETER = 31, ERR_BUSY = 44;

        /// <summary>Godot's RingBuffer cost of one packet besides its bytes: the sender's address (16), port and size.</summary>
        const int PACKET_OVERHEAD = 24;

        Socket sock;
        bool dualStack;
        bool broadcast;
        IPAddress dest;
        int destPort;
        EndPoint destEnd;
        readonly Queue<Received> rx = new Queue<Received>();
        int rxBytes;
        int rxCapacity = Capacity(65536);
        readonly byte[] buffer = new byte[65536];
        readonly Func<string, IPAddress[]> resolve;
        string packetIp = "";
        int packetPort;

        /// <summary>A peer that looks names up with the system's resolver (Godot's IP.resolve_hostname).</summary>
        public UnityUdpPeer() : this(LookUp)
        {
        }

        /// <summary>The system's look-up of a name for the raw sockets (UnityTcpPeer's too); none in a build that looks no
        /// name up (ServerConfig.MayLookUp: a test-world build), where only an address is reached.</summary>
        internal static IPAddress[] LookUp(string host) => ServerConfig.MayLookUp ? Dns.GetHostAddresses(host) : new IPAddress[0];

        /// <summary>A peer that looks names up with `resolve` (tests: no look-up leaves the machine).</summary>
        internal UnityUdpPeer(Func<string, IPAddress[]> resolve) => this.resolve = resolve;

        readonly struct Received
        {
            internal readonly byte[] Data;
            internal readonly IPAddress From;
            internal readonly int Port;

            internal Received(byte[] data, IPAddress from, int port)
            {
                Data = data;
                From = from;
                Port = port;
            }
        }

        public int Bind(int port, string bindAddress = "*", int recvBufSize = 65536)
        {
            if (sock != null)
                return ERR_ALREADY_IN_USE;
            bool wildcard = bindAddress == "*";
            IPAddress at = null;
            if (!wildcard && !TryParseIp(bindAddress, out at))
                return ERR_INVALID_PARAMETER;
            if (port < 0 || port > 65535)
                return ERR_INVALID_PARAMETER;
            if (wildcard)
                at = Socket.OSSupportsIPv6 ? IPAddress.IPv6Any : IPAddress.Any;
            if (Open(at.AddressFamily, wildcard) != OK)
                return ERR_CANT_CREATE;
            try
            {
                sock.Bind(new IPEndPoint(at, port));
            }
            catch (Exception)
            {
                CloseSocket();
                return ERR_UNAVAILABLE;
            }
            rxCapacity = Capacity(recvBufSize);
            return OK;
        }

        public bool IsBound() => sock != null;

        public void Close()
        {
            CloseSocket();
            rx.Clear();
            rxBytes = 0;
        }

        public int SetDestAddress(string host, int port)
        {
            IPAddress ip;
            if (!TryParseIp(host, out ip))
            {
                try
                {
                    IPAddress[] found = resolve(host ?? "");
                    ip = found != null && found.Length > 0 ? found[0] : null;
                }
                catch (Exception)
                {
                    ip = null;
                }
                if (ip == null)
                    return ERR_CANT_RESOLVE;
            }
            dest = ip;
            destPort = port;
            destEnd = null;
            return OK;
        }

        public int PutPacket(byte[] data)
        {
            if (data == null || data.Length == 0)
                return OK;                   // (PacketPeer::_put_packet: nothing to send is done)
            if (dest == null)
                return ERR_UNCONFIGURED;
            if (sock == null && Open(dest.AddressFamily, false) != OK)
                return ERR_CANT_CREATE;
            if (destEnd == null)
            {
                IPAddress to = dest;
                if (dualStack && to.AddressFamily == AddressFamily.InterNetwork)
                    to = to.MapToIPv6();
                destEnd = new IPEndPoint(to, destPort);
            }
            try
            {
                sock.SendTo(data, destEnd);
                return OK;
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock || e.SocketErrorCode == SocketError.NoBufferSpaceAvailable)
            {
                return ERR_BUSY;
            }
            catch (Exception)
            {
                return FAILED;
            }
        }

        public int GetAvailablePacketCount()
        {
            if (sock == null || Drain() != OK)
                return -1;
            return rx.Count;
        }

        public byte[] GetPacket()
        {
            if (sock == null || Drain() != OK || rx.Count == 0)
                return Array.Empty<byte>();  // (Godot: FAILED, or ERR_UNAVAILABLE, and an empty array)
            Received p = rx.Dequeue();
            rxBytes -= p.Data.Length + PACKET_OVERHEAD;
            packetIp = IpText(p.From);
            packetPort = p.Port;
            return p.Data;
        }

        public string GetPacketIp() => packetIp;

        public int GetPacketPort() => packetPort;

        public int GetLocalPort()
        {
            try
            {
                return sock?.LocalEndPoint is IPEndPoint at ? at.Port : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        public void SetBroadcastEnabled(bool on)
        {
            broadcast = on;
            if (sock == null)
                return;
            try
            {
                sock.EnableBroadcast = on;
            }
            catch (Exception)
            {
                // (an IPv6 socket has no broadcast; Godot's setsockopt fails the same way and goes on)
            }
        }

        public int JoinMulticastGroup(string address, string interfaceName) => Membership(address, interfaceName, true);

        public int LeaveMulticastGroup(string address, string interfaceName)
        {
            if (sock == null)
                return ERR_UNCONFIGURED;
            return Membership(address, interfaceName, false);
        }

        // ------------------------------------------------------------------ the socket

        int Open(AddressFamily family, bool wildcard)
        {
            try
            {
                sock = new Socket(family, SocketType.Dgram, ProtocolType.Udp);
                try
                {
                    // (Unity's runtime sets SO_REUSEADDR on every socket it makes, so a second bind to a port in use
                    // would be taken: Godot's sockets have none, and transport.txt's udp.bind.port_in_use is refused)
                    sock.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);
                }
                catch (SocketException)
                {
                }
                dualStack = wildcard && family == AddressFamily.InterNetworkV6;
                if (dualStack)
                    sock.DualMode = true;
                sock.Blocking = false;
                if (broadcast)
                    SetBroadcastEnabled(true);
                destEnd = null;
                return OK;
            }
            catch (Exception)
            {
                CloseSocket();
                return FAILED;
            }
        }

        void CloseSocket()
        {
            try
            {
                sock?.Close();
            }
            catch (Exception)
            {
            }
            sock = null;
            dualStack = false;
            destEnd = null;
        }

        /// <summary>Godot's _poll: every packet waiting in the system into the buffer (FAILED on a socket error).</summary>
        int Drain()
        {
            while (true)
            {
                int n;
                EndPoint from;
                try
                {
                    if (sock.Available <= 0 && !sock.Poll(0, SelectMode.SelectRead))
                        return OK;           // (nothing waits: no allocation in a frame without packets)
                    from = dualStack ? new IPEndPoint(IPAddress.IPv6Any, 0) : new IPEndPoint(IPAddress.Any, 0);
                    n = sock.ReceiveFrom(buffer, ref from);
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock)
                {
                    return OK;
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset
                                                || e.SocketErrorCode == SocketError.ConnectionRefused
                                                || e.SocketErrorCode == SocketError.MessageSize)
                {
                    continue;                // (an ICMP answer to an earlier packet, or one too long: not a packet)
                }
                catch (Exception)
                {
                    return FAILED;
                }
                if (rxBytes + n + PACKET_OVERHEAD > rxCapacity - 1)
                    continue;                // (Godot: "Buffer full, dropping packets!"; its ring never fills its last byte)
                var data = new byte[n];
                Buffer.BlockCopy(buffer, 0, data, 0, n);
                var at = (IPEndPoint)from;
                rx.Enqueue(new Received(data, at.Address, at.Port));
                rxBytes += n + PACKET_OVERHEAD;
            }
        }

        int Membership(string address, string interfaceName, bool join)
        {
            if (!TryParseIp(address, out IPAddress group))
                return ERR_INVALID_PARAMETER;
            if (sock == null && Open(group.AddressFamily, false) != OK)
                return ERR_CANT_CREATE;
            bool v4 = group.AddressFamily == AddressFamily.InterNetwork;
            IPAddress ifIp = null;
            int ifIndex = 0;
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.Name != interfaceName)
                        continue;
                    IPInterfaceProperties props = nic.GetIPProperties();
                    if (v4)
                    {
                        foreach (UnicastIPAddressInformation a in props.UnicastAddresses)
                        {
                            if (a.Address.AddressFamily == AddressFamily.InterNetwork)
                            {
                                ifIp = a.Address;
                                break;
                            }
                        }
                    }
                    else
                    {
                        IPv6InterfaceProperties v6 = props.GetIPv6Properties();
                        ifIndex = v6 != null ? v6.Index : 0;
                    }
                    break;
                }
            }
            catch (Exception)
            {
                // (no list of interfaces: an IPv4 group then has none, as Godot's when the name is not found)
            }
            if (v4 && ifIp == null)
                return ERR_INVALID_PARAMETER;
            try
            {
                SocketOptionName what = join ? SocketOptionName.AddMembership : SocketOptionName.DropMembership;
                if (v4)
                    sock.SetSocketOption(SocketOptionLevel.IP, what, new MulticastOption(group, ifIp));
                else
                    sock.SetSocketOption(SocketOptionLevel.IPv6, what, new IPv6MulticastOption(group, ifIndex));
                return OK;
            }
            catch (Exception)
            {
                return FAILED;
            }
        }

        // ------------------------------------------------------------------ Godot's IPAddress text

        /// <summary>
        /// Godot's IPAddress(String): an IPv6 address when the text has a ":", else exactly four decimal parts of 0-255
        /// ("127.1" is not one, though .NET's parser would take it). No name is resolved here.
        /// </summary>
        public static bool TryParseIp(string text, out IPAddress ip)
        {
            ip = null;
            if (string.IsNullOrEmpty(text))
                return false;
            if (text.IndexOf(':') >= 0)
            {
                if (!IPAddress.TryParse(text, out IPAddress v6) || v6.AddressFamily != AddressFamily.InterNetworkV6)
                    return false;
                ip = v6;
                return true;
            }
            string[] parts = text.Split('.');
            if (parts.Length != 4)
                return false;
            var b = new byte[4];
            for (int i = 0; i < 4; i++)
            {
                string p = parts[i];
                if (p.Length == 0 || p.Length > 3)
                    return false;
                int v = 0;
                foreach (char c in p)
                {
                    if (c < '0' || c > '9')
                        return false;
                    v = v * 10 + (c - '0');
                }
                if (v > 255)
                    return false;
                b[i] = (byte)v;
            }
            ip = new IPAddress(b);
            return true;
        }

        /// <summary>Godot's String(IPAddress): an IPv4 address (an IPv4-mapped IPv6 one too) as a.b.c.d.</summary>
        static string IpText(IPAddress ip)
        {
            if (ip == null)
                return "";
            if (ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();
            return ip.ToString();
        }

        /// <summary>Godot's RingBuffer size for recv_buf_size: the power of two above its highest bit (nearest_shift).</summary>
        static int Capacity(int size)
        {
            for (int i = 30; i >= 0; i--)
            {
                if ((size & (1 << i)) != 0)
                    return 1 << Math.Min(i + 1, 30);
            }
            return 1;
        }
    }
}
