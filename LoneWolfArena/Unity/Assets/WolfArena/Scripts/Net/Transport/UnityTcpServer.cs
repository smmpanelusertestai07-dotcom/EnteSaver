// The lan lane, STEP 2: Assets/WolfArena/Scripts/Net/Transport/UnityTcpServer.cs. Godot's TCPServer (core/io/
// tcp_server.cpp, Godot 4.7) as the Lan's ITcpServer (Net.Protocol/Lan/LanSockets.cs): the HOST's game port of PLAY
// WITHOUT INTERNET (lan.gd host() listens on GAME_PORT or one of the five after it, _poll_server takes the connections
// that come). UnityLanNet makes it (TCPServer.new()).
// THE GODOT RULES KEPT: listen(port, bind_address = "*"): ERR_ALREADY_IN_USE while listening; a bind address that is
// neither "*" nor a whole IP address is ERR_INVALID_PARAMETER; "*" is a dual-stack IPv6 socket where the system has IPv6
// (else IPv4), an address a socket of its kind; non-blocking; SO_REUSEADDR on (a host that comes back gets its port
// while the old connections wait out TIME_WAIT); a bind the system refuses (the port in use) closes it again:
// ERR_ALREADY_IN_USE; listen(8) refused: FAILED. is_connection_available asks the socket without waiting;
// take_connection gives the next connection as a Connected, non-blocking UnityTcpPeer with the other end's address
// (null when there is none); stop() closes the socket (the connections taken stay open).
// THE C# DIFFERENCES: SO_REUSEADDR is not set here: Unity's runtime sets it on every socket it makes (IL2CPP's socket
// creation on Android and the other POSIX systems, Mono's in the Editor: Godot's set_reuse_address_enabled(true), which
// Godot leaves out on Windows), and asking for it again sets SO_REUSEPORT too on some runtimes (.NET's on Linux), which
// lets a second server listen on the same port: the host's "first free of six" game ports would not be. The port is
// Godot's uint16_t (a port above 65535 wraps, as a GDScript int given to it does); get_local_port() is here for the
// tests (an ephemeral port: listen(0)), as Godot's own TCPServer has it.
// PER FRAME: is_connection_available is one poll of the socket; nothing is allocated until a connection comes.
using System;
using System.Net;
using System.Net.Sockets;
using WolfArena.Net.Protocol;

namespace WolfArena.Net
{
    /// <summary>Godot's TCPServer on a non-blocking listening socket (lan.gd's HOST game port).</summary>
    public sealed class UnityTcpServer : ITcpServer
    {
        /// <summary>Godot's Error codes this class answers.</summary>
        public const int OK = 0, FAILED = 1, ERR_CANT_CREATE = 20, ERR_ALREADY_IN_USE = 22, ERR_INVALID_PARAMETER = 31;

        /// <summary>TCPServer's MAX_PENDING_CONNECTIONS: the system's backlog of connections not taken yet.</summary>
        public const int MAX_PENDING_CONNECTIONS = 8;

        Socket sock;
        readonly Func<long> ticksMs;

        /// <summary>A server whose connections time their (Godot: unused) connect timeout with a Stopwatch.</summary>
        public UnityTcpServer()
        {
        }

        /// <summary>Tests: the clock the connections taken are given.</summary>
        internal UnityTcpServer(Func<long> ticksMs) => this.ticksMs = ticksMs;

        public int Listen(int port, string bindAddress = "*")
        {
            if (sock != null)
                return ERR_ALREADY_IN_USE;
            bool wildcard = bindAddress == "*";
            IPAddress at = null;
            if (!wildcard && !UnityUdpPeer.TryParseIp(bindAddress, out at))
                return ERR_INVALID_PARAMETER;
            if (wildcard)
                at = Socket.OSSupportsIPv6 ? IPAddress.IPv6Any : IPAddress.Any;
            else if (at.IsIPv4MappedToIPv6)
                at = at.MapToIPv4();
            try
            {
                sock = new Socket(at.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                if (wildcard && at.AddressFamily == AddressFamily.InterNetworkV6)
                    sock.DualMode = true;
                sock.Blocking = false;         // (SO_REUSEADDR: the runtime's, above)
            }
            catch (Exception)
            {
                Stop();
                return ERR_CANT_CREATE;
            }
            try
            {
                sock.Bind(new IPEndPoint(at, port & 0xFFFF));
            }
            catch (Exception)
            {
                Stop();
                return ERR_ALREADY_IN_USE;
            }
            try
            {
                sock.Listen(MAX_PENDING_CONNECTIONS);
            }
            catch (Exception)
            {
                Stop();
                return FAILED;
            }
            return OK;
        }

        public bool IsConnectionAvailable()
        {
            if (sock == null)
                return false;
            try
            {
                return sock.Poll(0, SelectMode.SelectRead);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public ITcpPeer TakeConnection()
        {
            if (!IsConnectionAvailable())
                return null;
            Socket s;
            try
            {
                s = sock.Accept();
            }
            catch (Exception)
            {
                return null;                 // (Godot: "Error when accepting socket connection.")
            }
            return UnityTcpPeer.Accepted(s, ticksMs);
        }

        public void Stop()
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

        /// <summary>is_listening()</summary>
        public bool IsListening() => sock != null;

        /// <summary>get_local_port(): the port listened on (the system's for listen(0)), 0 when not listening.</summary>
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
    }
}
