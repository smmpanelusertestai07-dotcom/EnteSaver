// The lan lane, STEP 2: Assets/WolfArena/Scripts/Net/Transport/UnityTcpPeer.cs. Godot's StreamPeerTCP (core/io/
// stream_peer_tcp.cpp and drivers/unix/net_socket_unix.cpp, Godot 4.7) as the Lan's ITcpPeer (Net.Protocol/Lan/
// LanSockets.cs) on a non-blocking System.Net.Sockets.Socket: the connection between the two phones of PLAY WITHOUT
// INTERNET (the pairing, then the match), which lan.gd polls every frame. UnityLanNet makes it (StreamPeerTCP.new()),
// UnityTcpServer makes the host's side of each connection (TCPServer.take_connection()).
// THE GODOT RULES KEPT:
//   - connect_to_host(host, port): an IP address as it is, else the system's look-up (ERR_CANT_RESOLVE); ERR_ALREADY_IN_USE
//     unless the status is None; a port outside 1-65535 is ERR_INVALID_PARAMETER; a socket of the address's kind (an
//     IPv4-mapped IPv6 address is IPv4), non-blocking; the connect started is Connecting (Connected when the system was
//     done at once), any other answer of the system closes it again: FAILED. The status changes only in poll().
//   - poll() while Connecting: connected, still trying, or refused (Error, ERR_CONNECTION_ERROR); network/limits/tcp/
//     connect_timeout_seconds (30, the game's project leaves it) gives up as an Error. While Connected: a FIN (readable,
//     nothing to read) disconnects (None), an error of the socket is an Error.
//   - put_data writes every byte (waiting while the system's buffer is full, as Godot's blocking write), FAILED unless
//     Connected; an error disconnects (None). get_data(n) reads n bytes (waiting for those not there yet, as Godot's
//     blocking read: lan.gd asks only for what get_available_bytes said is there); the other end gone disconnects.
//   - get_available_bytes is -1 without a socket (never connected, or disconnected); get_connected_host is the other
//     end's address as Godot writes it (a.b.c.d; an IPv6 address as eight groups), "" when not connected.
//   - disconnect_from_host closes the socket at once (bytes not read make the system reset the connection, which is why
//     lan.gd reads them before it closes a refused one), timeout 0, status None, no peer.
// THE C# DIFFERENCES: Godot asks connect() again to see a connect through; here the socket's state is read instead
// (an error of the socket first, then writable), the same three answers. Unity's runtime sets SO_REUSEADDR on every
// socket it makes: harmless for a connection. The clock of the connect timeout is a Stopwatch (Godot's OS ticks; tests
// give their own).
// PER FRAME: poll() asks the socket once while connected (SO_ERROR only when it shows a change), up to three times
// while connecting; get_available_bytes one ioctl; nothing is allocated until bytes come (get_data makes their array,
// as Godot's).
using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using WolfArena.Net.Protocol;

namespace WolfArena.Net
{
    /// <summary>Godot's StreamPeerTCP on a non-blocking TCP socket (lan.gd's connection between the two phones).</summary>
    public sealed class UnityTcpPeer : ITcpPeer
    {
        /// <summary>Godot's Error codes this class answers.</summary>
        public const int OK = 0, FAILED = 1, ERR_UNAVAILABLE = 2, ERR_ALREADY_IN_USE = 22, ERR_CANT_RESOLVE = 26,
            ERR_CONNECTION_ERROR = 27, ERR_INVALID_PARAMETER = 31;

        /// <summary>network/limits/tcp/connect_timeout_seconds (Godot's 30; the game's project.godot leaves it).</summary>
        public const long CONNECT_TIMEOUT_MS = 30000;

        Socket sock;
        TcpStatus status = TcpStatus.None;
        IPAddress peerHost;                 // (peer_host: none until a connect starts or a connection is taken)
        int peerPort;
        long timeoutMs;                     // (timeout: when Connecting gives up, on the ticks clock)
        readonly Func<string, IPAddress[]> resolve;
        readonly Func<long> ticksMs;
        readonly byte[] soError = new byte[4];

        /// <summary>A connection that looks names up with the system's resolver and times its connect with a Stopwatch.</summary>
        public UnityTcpPeer() : this(Dns.GetHostAddresses, StopwatchMs)
        {
        }

        /// <summary>Tests: their own look-up (none leaves the machine) and clock.</summary>
        internal UnityTcpPeer(Func<string, IPAddress[]> resolve, Func<long> ticksMs)
        {
            this.resolve = resolve;
            this.ticksMs = ticksMs;
        }

        /// <summary>TCPServer.take_connection(): the host's side of a connection the system accepted (StreamPeerTCP::
        /// accept_socket: non-blocking, Connected, the other end's address and port).</summary>
        internal static UnityTcpPeer Accepted(Socket s, Func<long> ticksMs = null)
        {
            var peer = new UnityTcpPeer(Dns.GetHostAddresses, ticksMs ?? StopwatchMs);
            peer.sock = s;
            try
            {
                s.Blocking = false;
                if (s.RemoteEndPoint is IPEndPoint from)
                {
                    peer.peerHost = from.Address;
                    peer.peerPort = from.Port;
                }
            }
            catch (Exception)
            {
                // (an accepted socket that is already gone: the next poll() says so)
            }
            peer.timeoutMs = peer.ticksMs() + CONNECT_TIMEOUT_MS;
            peer.status = TcpStatus.Connected;
            return peer;
        }

        static long StopwatchMs() => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;

        public int ConnectToHost(string host, int port)
        {
            // (StreamPeerTCP::_connect: a valid IP address as it is, else IP.resolve_hostname)
            if (!UnityUdpPeer.TryParseIp(host, out IPAddress ip))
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
            if (status != TcpStatus.None)
                return ERR_ALREADY_IN_USE;
            if (port < 1 || port > 65535)
                return ERR_INVALID_PARAMETER;
            if (ip.IsIPv4MappedToIPv6)
                ip = ip.MapToIPv4();         // (Godot: is_ipv4() opens an IPv4 socket)
            if (sock == null)
            {
                try
                {
                    sock = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { Blocking = false };
                }
                catch (Exception)
                {
                    CloseSocket();
                    return FAILED;
                }
            }
            timeoutMs = ticksMs() + CONNECT_TIMEOUT_MS;
            try
            {
                sock.Connect(new IPEndPoint(ip, port));
                status = TcpStatus.Connected;
            }
            catch (SocketException e) when (Pending(e.SocketErrorCode))
            {
                status = TcpStatus.Connecting;
            }
            catch (Exception)
            {
                DisconnectFromHost();        // (Godot: "Connection to remote host failed!")
                return FAILED;
            }
            peerHost = ip;
            peerPort = port;
            return OK;
        }

        public void SetNoDelay(bool on)
        {
            if (sock == null)
                return;                      // (Godot: an error printed, nothing set)
            try
            {
                sock.NoDelay = on;
            }
            catch (Exception)
            {
            }
        }

        public int Poll()
        {
            if (status == TcpStatus.Connected)
            {
                try
                {
                    // (Godot: readable with nothing to read is the other end's FIN; an error of the socket is an Error)
                    if (sock.Poll(0, SelectMode.SelectRead) && sock.Available == 0)
                    {
                        if (SoError() != 0)
                            return Failed(FAILED);
                        DisconnectFromHost();
                    }
                    return OK;
                }
                catch (Exception)
                {
                    return Failed(FAILED);
                }
            }
            if (status != TcpStatus.Connecting)
                return OK;
            try
            {
                // (the socket's error is asked before it is asked whether it is writable: Unity's Socket.Poll(SelectWrite)
                // reads SO_ERROR itself while the socket is not connected yet, which clears it)
                if (sock.Poll(0, SelectMode.SelectError))
                    return Failed(ERR_CONNECTION_ERROR);     // (refused, unreachable, reset)
                if (sock.Poll(0, SelectMode.SelectWrite))
                {
                    if (sock.Poll(0, SelectMode.SelectError))
                        return Failed(ERR_CONNECTION_ERROR); // (an error that came between the two)
                    status = TcpStatus.Connected;
                    return OK;
                }
            }
            catch (Exception)
            {
                return Failed(ERR_CONNECTION_ERROR);
            }
            if (ticksMs() > timeoutMs)
                return Failed(ERR_CONNECTION_ERROR);         // (connect_timeout_seconds)
            return OK;
        }

        public TcpStatus GetStatus() => status;

        public int PutData(byte[] data)
        {
            if (status != TcpStatus.Connected)
                return FAILED;
            if (data == null)
                return OK;
            int sent = 0;
            while (sent < data.Length)
            {
                try
                {
                    sent += sock.Send(data, sent, data.Length - sent, SocketFlags.None);
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock
                                                || e.SocketErrorCode == SocketError.NoBufferSpaceAvailable)
                {
                    // (Godot's blocking write: wait until the system takes more)
                    if (!WaitFor(SelectMode.SelectWrite))
                    {
                        DisconnectFromHost();
                        return FAILED;
                    }
                }
                catch (Exception)
                {
                    DisconnectFromHost();
                    return FAILED;
                }
            }
            return OK;
        }

        public int GetAvailableBytes()
        {
            if (sock == null)
                return -1;
            try
            {
                return sock.Available;
            }
            catch (Exception)
            {
                return -1;                   // (Godot: "Error when checking available bytes on socket.")
            }
        }

        public byte[] GetData(int bytes)
        {
            if (bytes <= 0 || status != TcpStatus.Connected)
                return Array.Empty<byte>();
            var buf = new byte[bytes];
            int got = 0;
            while (got < bytes)
            {
                int n;
                try
                {
                    n = sock.Receive(buf, got, bytes - got, SocketFlags.None);
                }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.WouldBlock)
                {
                    // (Godot's blocking read: wait for the rest)
                    if (WaitFor(SelectMode.SelectRead))
                        continue;
                    DisconnectFromHost();
                    return Trimmed(buf, got);
                }
                catch (Exception)
                {
                    DisconnectFromHost();
                    return Trimmed(buf, got);
                }
                if (n == 0)
                {
                    DisconnectFromHost();    // (ERR_FILE_EOF: the other end closed)
                    return Trimmed(buf, got);
                }
                got += n;
            }
            return buf;
        }

        public void DisconnectFromHost()
        {
            CloseSocket();
            timeoutMs = 0;
            status = TcpStatus.None;
            peerHost = null;
            peerPort = 0;
        }

        public string GetConnectedHost() => peerHost == null ? "" : GodotIp.Text(peerHost);

        /// <summary>get_connected_port(): the other end's port (0 when not connected).</summary>
        public int GetConnectedPort() => peerPort;

        // ------------------------------------------------------------------ the socket

        static bool Pending(SocketError e) =>
            e == SocketError.WouldBlock || e == SocketError.InProgress || e == SocketError.AlreadyInProgress;

        /// <summary>disconnect_from_host() and the Error status (Godot's poll() on an error).</summary>
        int Failed(int error)
        {
            DisconnectFromHost();
            status = TcpStatus.Error;
            return error;
        }

        /// <summary>The socket's pending error (SO_ERROR, read into a buffer made once): 0 when there is none.</summary>
        int SoError()
        {
            try
            {
                sock.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error, soError);
                return soError[0] | soError[1] << 8 | soError[2] << 16 | soError[3] << 24;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        /// <summary>Waits for the socket (Godot's poll(type, -1)): false on an error.</summary>
        bool WaitFor(SelectMode mode)
        {
            try
            {
                return sock.Poll(-1, mode);
            }
            catch (Exception)
            {
                return false;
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
        }

        static byte[] Trimmed(byte[] buf, int got)
        {
            if (got == buf.Length)
                return buf;
            var part = new byte[got];
            Buffer.BlockCopy(buf, 0, part, 0, got);
            return part;
        }
    }
}
