// The lan lane, STEP 1: Assets/WolfArena/Scripts/Net.Protocol/Lan/LanSockets.cs. What scripts/lan.gd (main b2353d6)
// reaches of the engine and the phone, as the engine-free Lan sees it: Godot's StreamPeerTCP (ITcpPeer) and TCPServer
// (ITcpServer), and ILanNet for PacketPeerUDP.new() (Core's IUdpPeer), StreamPeerTCP.new(), TCPServer.new(),
// IP.get_local_addresses() and the Wi-Fi multicast lock (lan.gd _multicast_lock). The game's are STEP 2's (Net's
// UnityTcpPeer and UnityTcpServer, App/Platform/MulticastLock.cs, given by App/LanHooks.cs); the tests give fakes on
// loopback and ephemeral ports. Error codes are Godot's (0 OK).
using System;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    /// Godot's StreamPeerTCP.Status.
    public enum TcpStatus { None = 0, Connecting = 1, Connected = 2, Error = 3 }

    /// Godot's StreamPeerTCP as lan.gd uses it: the connection between the two phones (pairing, then the match),
    /// polled from the frame loop.
    public interface ITcpPeer
    {
        /// connect_to_host(host, port): starts connecting (Connecting until a poll says otherwise); an Error.
        int ConnectToHost(string host, int port);
        void SetNoDelay(bool on);
        /// poll(): what came and went since the last one; an Error.
        int Poll();
        TcpStatus GetStatus();
        /// put_data(data): every byte, or an Error.
        int PutData(byte[] data);
        int GetAvailableBytes();
        /// get_data(bytes)[1]: up to `bytes` bytes that have come (an empty array on an error).
        byte[] GetData(int bytes);
        void DisconnectFromHost();
        /// get_connected_host(): the other end's address ("" when not connected).
        string GetConnectedHost();
    }

    /// Godot's TCPServer as lan.gd uses it: the HOST's game port.
    public interface ITcpServer
    {
        /// listen(port, bind_address): an Error (the port taken: not OK).
        int Listen(int port, string bindAddress = "*");
        bool IsConnectionAvailable();
        /// take_connection(): the next connection, or null.
        ITcpPeer TakeConnection();
        void Stop();
    }

    /// The Wi-Fi multicast lock lan.gd holds while HOST or JOIN is open (Android drops broadcast packets to save power
    /// without one).
    public interface IMulticastLock
    {
        void Release();
    }

    /// What a Lan makes and asks of the phone.
    public interface ILanNet
    {
        /// PacketPeerUDP.new()
        IUdpPeer NewUdp();
        /// StreamPeerTCP.new()
        ITcpPeer NewTcp();
        /// TCPServer.new()
        ITcpServer NewTcpServer();
        /// IP.get_local_addresses(): this phone's addresses, IPv4 and IPv6, as text.
        string[] LocalAddresses();
        /// WifiManager.createMulticastLock("lonewolf"), not reference counted, acquired (lan.gd _multicast_lock(true));
        /// null where there is none (not Android: OS.get_name() != "Android", or no Wi-Fi service).
        IMulticastLock AcquireMulticastLock();
    }

    /// One connection the HOST took that has not paired yet (lan.gd _pending's {"tcp", "rx", "t"}).
    internal sealed class LanPending
    {
        internal ITcpPeer Tcp;
        internal byte[] Rx = Array.Empty<byte>();
        internal long T;
    }
}
