// The lan lane, STEP 2: a local network in memory for the Lan's tests (engine-free: no socket is opened, nothing leaves
// the process). FakeNetwork holds the phones' UDP sockets and TCP game ports; FakeLanNet is one phone on it (its own
// address, its multicast lock counted), as the game's ILanNet is (Net's UnityLanNet). The fakes keep the Godot rules
// lan.gd reads: a UDP port bound once per address (a second bind is refused), the system's port for bind(0), a broadcast
// only from a socket with broadcast on, reaching every socket bound to that port on the network (its sender's too); a
// TCP connection is Connecting until a poll() finds the game port (else Error), Connected then, and a closed other end
// shows as Godot's poll() shows it: None once its bytes are read. Error codes are Godot's.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Net.Protocol.Tests.LanPlay
{
    /// The network the fake phones are on.
    internal sealed class FakeNetwork
    {
        internal readonly List<FakeUdp> Udps = new List<FakeUdp>();
        internal readonly List<FakeTcpServer> Servers = new List<FakeTcpServer>();
        internal int NextPort = 40000;            // the ports the system gives (bind(0), a socket that sends unbound)
        /// Every datagram put on the network: "from ip:port -> to ip:port".
        internal readonly List<string> Datagrams = new List<string>();

        internal void Deliver(FakeUdp from, string toIp, int toPort, byte[] data)
        {
            Datagrams.Add(from.Ip + ":" + from.Port + " -> " + toIp + ":" + toPort);
            foreach (FakeUdp u in Udps.ToArray())
            {
                if (u.Port != toPort)
                    continue;
                bool reached = toIp == "255.255.255.255" ? true
                    : toIp.EndsWith(".255", StringComparison.Ordinal) ? u.Ip.StartsWith(toIp.Substring(0, toIp.Length - 3), StringComparison.Ordinal)
                    : toIp == "127.0.0.1" ? u.Ip == from.Ip
                    : u.Ip == toIp;
                if (reached)
                    u.Inbox.Enqueue(new FakeUdp.Packet((byte[])data.Clone(), from.Ip, from.Port));
            }
        }

        internal FakeTcpServer ServerAt(string ip, int port)
        {
            foreach (FakeTcpServer s in Servers)
            {
                if (s.Port == port && (s.Ip == ip || (ip == "127.0.0.1")))
                    return s;
            }
            return null;
        }
    }

    /// One phone on the network: what its Lan makes and asks of it.
    internal sealed class FakeLanNet : ILanNet, ILanPhone
    {
        internal readonly FakeNetwork Net;
        internal readonly string Ip;
        /// IP.get_local_addresses(): the loopback, this phone's address (a test takes it away: Wi-Fi off).
        internal string[] Addresses;
        internal int Locks, Releases;
        /// Another app has every UDP port.
        internal bool NoPorts;
        internal readonly List<FakeUdp> MadeUdp = new List<FakeUdp>();
        internal readonly List<FakeTcp> MadeTcp = new List<FakeTcp>();

        internal FakeLanNet(FakeNetwork net, string ip)
        {
            Net = net;
            Ip = ip;
            Addresses = new[] { "127.0.0.1", ip, "fe80:0:0:0:0:0:0:1" };
        }

        public IUdpPeer NewUdp()
        {
            var u = new FakeUdp(Net, Ip) { NoPorts = NoPorts };
            MadeUdp.Add(u);
            return u;
        }

        public ITcpPeer NewTcp()
        {
            var t = new FakeTcp(Net, Ip);
            MadeTcp.Add(t);
            return t;
        }

        public ITcpServer NewTcpServer() => new FakeTcpServer(Net, Ip);

        public string[] LocalAddresses() => Addresses;

        /// Android's own list of networks (ILanPhone): how often the player's looks came, and the hint it gives.
        internal int Looks;
        internal string Hinted = "";
        public void Look() => Looks++;
        public string Hint() => Hinted;

        public IMulticastLock AcquireMulticastLock()
        {
            Locks++;
            return new FakeLock(this);
        }

        sealed class FakeLock : IMulticastLock
        {
            readonly FakeLanNet owner;
            internal FakeLock(FakeLanNet owner) => this.owner = owner;
            public void Release() => owner.Releases++;
        }
    }

    /// PacketPeerUDP on the fake network.
    internal sealed class FakeUdp : IUdpPeer
    {
        internal readonly struct Packet
        {
            internal readonly byte[] Data;
            internal readonly string Ip;
            internal readonly int Port;

            internal Packet(byte[] data, string ip, int port)
            {
                Data = data;
                Ip = ip;
                Port = port;
            }
        }

        readonly FakeNetwork net;
        internal readonly string Ip;
        internal int Port;
        internal bool Bound;
        internal bool Broadcast;
        /// (FakeLanNet.NoPorts)
        internal bool NoPorts;
        internal readonly Queue<Packet> Inbox = new Queue<Packet>();
        string destIp;
        int destPort;
        string lastIp = "";
        int lastPort;

        internal FakeUdp(FakeNetwork net, string ip)
        {
            this.net = net;
            Ip = ip;
        }

        public int Bind(int port, string bindAddress = "*", int recvBufSize = 65536)
        {
            if (Bound)
                return 22;                           // ERR_ALREADY_IN_USE
            if (NoPorts)
                return 2;
            if (port == 0)
                port = net.NextPort++;
            foreach (FakeUdp u in net.Udps)
            {
                if (u.Ip == Ip && u.Port == port)
                    return 2;                        // ERR_UNAVAILABLE: another socket holds it
            }
            Port = port;
            Bound = true;
            net.Udps.Add(this);
            return 0;
        }

        public bool IsBound() => Bound;

        public void Close()
        {
            net.Udps.Remove(this);
            Bound = false;
            Inbox.Clear();
        }

        public int SetDestAddress(string host, int port)
        {
            destIp = host;
            destPort = port;
            return 0;
        }

        public int PutPacket(byte[] data)
        {
            if (destIp == null)
                return 3;                            // ERR_UNCONFIGURED
            if (!Bound && Bind(0) != 0)
                return 20;
            bool broadcast = destIp == "255.255.255.255" || destIp.EndsWith(".255", StringComparison.Ordinal);
            if (broadcast && !Broadcast)
                return 1;                            // FAILED: no SO_BROADCAST
            net.Deliver(this, destIp, destPort, data);
            return 0;
        }

        public int GetAvailablePacketCount() => Bound ? Inbox.Count : -1;

        public byte[] GetPacket()
        {
            if (Inbox.Count == 0)
                return Array.Empty<byte>();
            Packet p = Inbox.Dequeue();
            lastIp = p.Ip;
            lastPort = p.Port;
            return p.Data;
        }

        public string GetPacketIp() => lastIp;

        public int GetPacketPort() => lastPort;

        public int GetLocalPort() => Bound ? Port : 0;

        public void SetBroadcastEnabled(bool on) => Broadcast = on;

        public int JoinMulticastGroup(string address, string interfaceName) => 0;

        public int LeaveMulticastGroup(string address, string interfaceName) => 0;
    }

    /// TCPServer on the fake network.
    internal sealed class FakeTcpServer : ITcpServer
    {
        readonly FakeNetwork net;
        internal readonly string Ip;
        internal int Port;
        internal bool Listening;
        internal readonly Queue<FakeTcp> Waiting = new Queue<FakeTcp>();

        internal FakeTcpServer(FakeNetwork net, string ip)
        {
            this.net = net;
            Ip = ip;
        }

        public int Listen(int port, string bindAddress = "*")
        {
            if (Listening)
                return 22;
            foreach (FakeTcpServer s in net.Servers)
            {
                if (s.Ip == Ip && s.Port == port)
                    return 22;                       // ERR_ALREADY_IN_USE (Godot's for a port in use)
            }
            Port = port;
            Listening = true;
            net.Servers.Add(this);
            return 0;
        }

        public bool IsConnectionAvailable() => Listening && Waiting.Count > 0;

        public ITcpPeer TakeConnection() => Listening && Waiting.Count > 0 ? Waiting.Dequeue() : null;

        public void Stop()
        {
            net.Servers.Remove(this);
            Listening = false;
            while (Waiting.Count > 0)
                Waiting.Dequeue().DisconnectFromHost();      // (connections never taken are reset)
        }
    }

    /// StreamPeerTCP on the fake network.
    internal sealed class FakeTcp : ITcpPeer
    {
        readonly FakeNetwork net;
        internal readonly string Ip;
        internal TcpStatus Status = TcpStatus.None;
        internal FakeTcp Other;
        internal bool OtherClosed;
        internal bool NoDelay;
        internal readonly List<byte> Inbox = new List<byte>();
        internal readonly List<byte[]> Sent = new List<byte[]>();
        /// The bytes that waited unread when this phone closed the connection (-1: not closed). A real connection closed
        /// with some is reset, and what this phone said last may never arrive.
        internal int UnreadAtClose = -1;
        string toHost = "";
        int toPort;
        string remote = "";

        internal FakeTcp(FakeNetwork net, string ip)
        {
            this.net = net;
            Ip = ip;
        }

        public int ConnectToHost(string host, int port)
        {
            if (Status != TcpStatus.None)
                return 22;
            if (port < 1 || port > 65535)
                return 31;
            toHost = host;
            toPort = port;
            remote = host;
            Status = TcpStatus.Connecting;
            return 0;
        }

        public void SetNoDelay(bool on) => NoDelay = on;

        public int Poll()
        {
            if (Status == TcpStatus.Connecting)
            {
                FakeTcpServer s = net.ServerAt(toHost, toPort);
                if (s == null || !s.Listening)
                {
                    DisconnectFromHost();
                    Status = TcpStatus.Error;
                    return 1;
                }
                var theirs = new FakeTcp(net, s.Ip) { Status = TcpStatus.Connected, remote = Ip, Other = this };
                Other = theirs;
                Status = TcpStatus.Connected;
                s.Waiting.Enqueue(theirs);
                return 0;
            }
            if (Status == TcpStatus.Connected && OtherClosed && Inbox.Count == 0)
                DisconnectFromHost();            // (a FIN and nothing left to read: Godot's poll() disconnects)
            return 0;
        }

        public TcpStatus GetStatus() => Status;

        /// How many more bytes the connection takes (the other phone's buffer; int.MaxValue: as many as come). A phone that
        /// stops reading: 0, and put_partial_data sends nothing more, never waiting.
        internal int Takes = int.MaxValue;

        public int PutPartialData(byte[] data, int offset, out int sent)
        {
            sent = 0;
            if (Status != TcpStatus.Connected)
                return 1;
            int n = Math.Min(data.Length - offset, Takes);
            if (n <= 0)
                return 0;
            var part = new byte[n];
            Buffer.BlockCopy(data, offset, part, 0, n);
            Sent.Add(part);
            if (Takes != int.MaxValue)
                Takes -= n;
            if (Other != null && !OtherClosed)
                Other.Inbox.AddRange(part);
            sent = n;
            return 0;
        }

        /// A test's own bytes on the connection, every one (a raw connection's write).
        internal void Write(byte[] data) => PutPartialData(data, 0, out int _);

        public int GetAvailableBytes() => Status == TcpStatus.Connected || Status == TcpStatus.Connecting ? Inbox.Count : -1;

        public byte[] GetData(int bytes)
        {
            int n = Math.Max(0, Math.Min(bytes, Inbox.Count));
            byte[] got = Inbox.GetRange(0, n).ToArray();
            Inbox.RemoveRange(0, n);
            return got;
        }

        public void DisconnectFromHost()
        {
            if (Status == TcpStatus.Connected)
                UnreadAtClose = Inbox.Count;
            if (Other != null)
                Other.OtherClosed = true;
            Other = null;
            Status = TcpStatus.None;
            Inbox.Clear();
            remote = "";
        }

        public string GetConnectedHost() => remote;
    }
}
