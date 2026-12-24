// Relay lane, STEP 2e: Assets/WolfArena/Scripts/Net/Transport/UnityWebSocketPeer.cs. Godot's WebSocketPeer, the client
// half scripts/cloud.gd uses (_connect, _process, _wire, stop_lobby at the pin 19eeff1), as IWebSocketPeer on
// System.Net.WebSockets.WebSocket. Held to Godot 4.7.2's own answers: Goldens/Relay/transport.txt
// (make_transport.gd: the defaults, every call out of turn, the states a link goes through when either side closes
// it, what is left to read then), by UnityWebSocketPeerTests against a WebSocket server of the tests' own on
// 127.0.0.1, and to the game's relay protocol end to end by RelayEndToEndTests (tests/mqtt_mock.gd).
// HOW IT RUNS: everything the network does happens on a worker task per link (connect, a receive loop, a send loop
// that keeps the order of Send and Close); the main thread only calls this class (Cloud.Process, every frame), and
// Poll() moves what the worker put in the link's concurrent queue (the link opened, a whole message, the link
// closed) into the state and the packets Godot's poll() would have, so a state change and a packet are seen only in
// Poll, on the main thread, as in Godot. Nothing here waits on the main thread, and no await needs it (every await
// is ConfigureAwait(false) on a task the thread pool runs).
// SMALL MESSAGES LEAVE AT ONCE (pmatch lane, 23 Dec), as Godot's do (its WebSocketPeer sets TCP_NODELAY as it connects): TCP's
// own default keeps a small packet back until the one before it has been acknowledged. For a match's INPUTs, 30 a second,
// that was up to a whole round trip of the line more: over a line of 60 ms this class brought them after 66 ms (nine of ten
// within 89), two at a time; now after 30 ms (31), one by one. Unity's ClientWebSocket never turns it off and lets nobody at
// its socket, so a link is opened by hand (OpenAsync): the same steps, one by one, with the same calls of the class library,
// on a TCP socket that sends at once (NewSocket); from the answer on it is the same WebSocket, made of the stream
// (WebSocket.CreateFromStream). Where a step of that is missing on a phone (not a failure of the network or of the server),
// ClientWebSocket opens the link as it did before (OldWayAsync): a slower line is better than none.
// THE GODOT RULES KEPT (transport.txt): connect_to_url's URL rules (String.parse_url: ws:// or wss://, none means
// ws://, a host, a port 1-65535) and ERR_ALREADY_IN_USE while a link is under way; send FAILED unless OPEN, and
// ERR_OUT_OF_MEMORY over outbound_buffer_size or max_queued_packets; a packet is read only while OPEN; a close from
// the other side goes from OPEN straight to CLOSED with its code and reason, and what came with it (or before it,
// unread) is gone ("the WebSocket keeps nothing of what came with a close": cloud.gd closed_as_refused); close()
// from OPEN is CLOSING until the other side answers, from CONNECTING CLOSED at once, close(-1) CLOSED at once; a
// link that breaks without a close frame is CLOSED with code -1; a message longer than inbound_buffer_size closes
// the link with 1009; a requested subprotocol the server does not pick fails the link; unread messages stop the
// reading at inbound_buffer_size bytes or max_queued_packets messages (the network then waits, as Godot's buffer).
// THE C# DIFFERENCES:
//   heartbeat_interval -> the WebSocket's keepAliveInterval (read at connect, as the buffer sizes; Godot's
//     buffers are also made at connect): Unity's WebSocket sends a PING every interval, as Godot's does (the
//     relay's host answers it without billing it), so an idle link stays open through phone networks. But it waits
//     for no PONG, and its API shows none to this class: Godot's rule "no answer by the next ping and the WebSocket
//     closes" (cloud.gd HEARTBEAT_S) is not kept (UnityWebSocketPeerTests holds the difference: PINGs unanswered,
//     the link still OPEN). A link that dies without a sound is found by cloud.gd's own checks (ECHO_WAIT_MS on its
//     own messages, STALL_MS, AWAY_MS in a match) or by the TCP stack's error; an idle one only so (relay lane
//     report: an own RFC 6455 client over TcpClient and SslStream would keep Godot's rule; no third-party code).
//   A local close() that the other side never answers ends after CLOSE_WAIT_MS (CLOSED, code -1); Godot's stays
//     CLOSING (cloud.gd drops the socket at once in every case, Godot's destructor then cuts the TCP link: here
//     nothing is left running after that time).
//   Text frames (the relay sends none) are read as their UTF-8 bytes, as get_packet() gives them.
//   Godot's TLS options are not in IWebSocketPeer (cloud.gd sets none): wss:// checks the server's certificate against
//     the system's roots (Unity's TLS), as Godot's default TLSOptions.client().
//   handshake_headers -> lines of the request (read at connect; cloud.gd sets none, the port's Cloud its sign-in), after
//     Sec-WebSocket-Key, where the phones' own System.dll (Unity's unityaot class library) writes them too. They go to
//     connect_to_url's address and no other (no redirect is followed), and nothing here writes them, or an exception
//     that could hold one, to a log.
//   GetHandshakeStatus (the port's own; Godot prints the status and gives close code -1): which status refused a request
//     that brought such lines: the first line of its answer. 0: a link that failed without one (nobody there, no TLS, a
//     line cut), an answer that is no HTTP, or a link the old way opened (Unity's ClientWebSocket does not say it).
// PER FRAME: Poll, GetReadyState, GetAvailablePacketCount and Send allocate nothing while nothing comes (a message
// that came is its own byte[], as Godot's get_packet gives a new PackedByteArray; Send copies the bytes it is given,
// as Godot's queue does).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.Net
{
    /// <summary>Godot's WebSocketPeer (client) on .NET's WebSocket; the game makes it through NetFactory.</summary>
    public sealed class UnityWebSocketPeer : IWebSocketPeer
    {
        /// <summary>Godot's Error codes this class answers.</summary>
        public const int OK = 0, FAILED = 1, ERR_OUT_OF_MEMORY = 6, ERR_ALREADY_IN_USE = 22, ERR_INVALID_PARAMETER = 31;

        /// <summary>Godot's ERR_UNAUTHORIZED: what a test-world build's socket answers for an address that is not its own
        /// world's (ServerConfig.MayOpen; the port's own: the relay's and the match's links both go through here).</summary>
        public const int ERR_UNAUTHORIZED = 4;

        /// <summary>RFC 6455's "message too big": the close a message longer than InboundBufferSize gets.</summary>
        public const int CLOSE_MESSAGE_TOO_BIG = 1009;

        /// <summary>How long a local close waits for the other side's answer before the link is cut (the port's own).</summary>
        public const int CLOSE_WAIT_MS = 5000;

        /// <summary>The longest answer to the request for a link, in bytes: more is no server of ours.</summary>
        public const int MOST_ANSWER = 16 * 1024;

        // Godot's defaults (transport.txt ws.default.*).
        public string[] SupportedProtocols { get; set; } = new string[0];
        public string[] HandshakeHeaders { get; set; } = new string[0];
        public double HeartbeatInterval { get; set; }
        public int InboundBufferSize { get; set; } = 65535;
        public int OutboundBufferSize { get; set; } = 65535;
        public int MaxQueuedPackets { get; set; } = 4096;

        WsState state = WsState.Closed;
        int closeCode = -1, handshakeStatus;
        string closeReason = "";
        string selectedProtocol = "";
        readonly Queue<byte[]> packets = new Queue<byte[]>();
        readonly Func<IPAddress, Socket> newSocket;
        Link link;

        public UnityWebSocketPeer() : this(NewSocket)
        {
        }

        /// <summary>A peer whose links get their TCP sockets from `newSocket` (tests).</summary>
        public UnityWebSocketPeer(Func<IPAddress, Socket> newSocket)
        {
            this.newSocket = newSocket;
        }

        /// <summary>The TCP socket of a link to `at`: it sends a small packet at once (the file's head).</summary>
        static Socket NewSocket(IPAddress at)
        {
            var s = new Socket(at.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                s.NoDelay = true;
            }
            catch (Exception)
            {
                // (a system without that setting: a link as it was)
            }
            return s;
        }

        public int ConnectToUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
                return ERR_INVALID_PARAMETER;
            if (!ServerConfig.MayOpen(url))
                return ERR_UNAUTHORIZED;
            if (state != WsState.Closed && state != WsState.Closing)
                return ERR_ALREADY_IN_USE;
            if (ParseUrl(url, out string scheme, out string host, out int port, out string path) != OK)
                return ERR_INVALID_PARAMETER;
            if (scheme == "")
                scheme = "ws://";
            if (scheme != "ws://" && scheme != "wss://")
                return ERR_INVALID_PARAMETER;
            if (port == 0)
                port = scheme == "wss://" ? 443 : 80;
            if (path == "")
                path = "/";
            Uri uri;
            try
            {
                string h = host.IndexOf(':') >= 0 ? "[" + host + "]" : host;
                uri = new Uri(scheme + h + ":" + port.ToString(System.Globalization.CultureInfo.InvariantCulture) + path);
            }
            catch (UriFormatException)
            {
                return ERR_INVALID_PARAMETER;
            }
            FrameMarks.Set(FrameMarks.Server);
            Drop(false);                             // (a link still closing: Godot's _clear() drops it)
            closeCode = -1;
            closeReason = "";
            handshakeStatus = 0;
            selectedProtocol = "";
            packets.Clear();
            string[] protocols = SupportedProtocols ?? new string[0], headers = HandshakeHeaders ?? new string[0];
            link = new Link(uri, newSocket, (string[])protocols.Clone(), (string[])headers.Clone(), HeartbeatInterval, Math.Max(InboundBufferSize, 1),
                Math.Max(OutboundBufferSize, 0), Math.Max(MaxQueuedPackets, 1));
            state = WsState.Connecting;
            link.Start();
            return OK;
        }

        public void Poll()
        {
            Link l = link;
            if (l == null)
                return;
            while (l.Events.TryDequeue(out Event e))
            {
                switch (e.Kind)
                {
                    case EventKind.Opened:
                        if (state == WsState.Connecting)
                        {
                            state = WsState.Open;
                            selectedProtocol = e.Text;
                        }
                        break;
                    case EventKind.Message:
                        if (state == WsState.Open)
                            packets.Enqueue(e.Data);
                        else
                            l.Taken(e.Data.Length);     // (CLOSING: nothing is read any more)
                        break;
                    case EventKind.Closed:
                        handshakeStatus = e.Status;
                        Finish(e.Code, e.Text);
                        return;
                }
            }
        }

        public WsState GetReadyState() => state;

        public int GetAvailablePacketCount() => state == WsState.Open ? packets.Count : 0;

        public byte[] GetPacket()
        {
            if (state != WsState.Open || packets.Count == 0)
                return Array.Empty<byte>();          // (Godot: FAILED, or ERR_UNAVAILABLE, and an empty array)
            byte[] p = packets.Dequeue();
            link?.Taken(p.Length);
            return p;
        }

        public int Send(byte[] data)
        {
            Link l = link;
            if (state != WsState.Open || l == null)
                return FAILED;
            data ??= Array.Empty<byte>();
            if (l.OutCount >= l.MaxQueued || l.OutBytes + data.Length > l.Outbound)
                return ERR_OUT_OF_MEMORY;
            l.Queue(new Outgoing((byte[])data.Clone(), 0, null));
            return OK;
        }

        public int GetCurrentOutboundBufferedAmount() => state == WsState.Open || state == WsState.Closing ? (int)(link?.OutBytes ?? 0) : 0;

        public void Close(int code = 1000, string reason = "")
        {
            if (code < 0)
            {
                Finish(-1, "", keepCode: true, now: true);     // (close(-1): at once; the code stays what it was)
                return;
            }
            if (state == WsState.Open && link != null)
            {
                link.Queue(new Outgoing(null, code, reason ?? ""));
                state = WsState.Closing;
            }
            else if (state == WsState.Connecting)
            {
                Finish(-1, "", keepCode: true, now: true);
            }
        }

        public int GetCloseCode() => closeCode;

        public string GetCloseReason() => closeReason;

        public string GetSelectedProtocol() => selectedProtocol;

        public int GetHandshakeStatus() => handshakeStatus;

        /// <summary>CLOSED: what was left to read is gone, the link (if any) is cut.</summary>
        void Finish(int code, string reason, bool keepCode = false, bool now = false)
        {
            if (!keepCode)
            {
                closeCode = code;
                closeReason = reason ?? "";
            }
            state = WsState.Closed;
            packets.Clear();
            Drop(now);
        }

        /// <summary>Lets the current link go: its worker ends it, now or (now false) once a close being said is answered.</summary>
        void Drop(bool now)
        {
            Link l = link;
            link = null;
            l?.Let(now);
        }

        // ------------------------------------------------------------------ String.parse_url (Godot core/string/ustring.cpp)

        /// <summary>
        /// Godot's String.parse_url as WSLPeer.connect_to_url uses it: the scheme (lower case, with "://"; "" when
        /// there is none), the host (lower case; an IPv6 literal without its brackets), the port (0 when none) and the
        /// path (from the first "/" on, "" when none); a fragment and credentials are dropped. ERR_INVALID_PARAMETER
        /// for no host, an unclosed "[", more than one ":" outside brackets, or a port that is not 1-65535.
        /// </summary>
        public static int ParseUrl(string url, out string scheme, out string host, out int port, out string path)
        {
            scheme = "";
            host = "";
            port = 0;
            path = "";
            string b = url ?? "";
            int pos = b.IndexOf("://", StringComparison.Ordinal);
            if (pos != -1)
            {
                bool valid = true;
                for (int i = 0; i < pos; i++)
                {
                    char c = b[i];
                    if (!(c < 128 && (char.IsLetterOrDigit(c) || c == '+' || c == '-' || c == '.')))
                    {
                        valid = false;
                        break;
                    }
                }
                if (valid)
                {
                    scheme = GStr.ToLower(b.Substring(0, pos + 3));
                    b = b.Substring(pos + 3);
                }
            }
            pos = b.IndexOf('#');
            if (pos != -1)
                b = b.Substring(0, pos);
            pos = b.IndexOf('/');
            if (pos != -1)
            {
                path = b.Substring(pos);
                b = b.Substring(0, pos);
            }
            pos = b.IndexOf('@');
            if (pos != -1)
                b = b.Substring(pos + 1);
            if (b.StartsWith("[", StringComparison.Ordinal))
            {
                pos = b.LastIndexOf(']');
                if (pos == -1)
                    return ERR_INVALID_PARAMETER;
                host = b.Substring(1, pos - 1);
                b = b.Substring(pos + 1);
            }
            else
            {
                int colons = 0;
                foreach (char c in b)
                {
                    if (c == ':')
                        colons++;
                }
                if (colons > 1)
                    return ERR_INVALID_PARAMETER;
                pos = b.LastIndexOf(':');
                if (pos == -1)
                {
                    host = b;
                    b = "";
                }
                else
                {
                    host = b.Substring(0, pos);
                    b = b.Substring(pos);
                }
            }
            if (host.Length == 0)
                return ERR_INVALID_PARAMETER;
            host = GStr.ToLower(host);
            if (b.StartsWith(":", StringComparison.Ordinal))
            {
                b = b.Substring(1);
                if (!GStr.IsValidInt(b))
                    return ERR_INVALID_PARAMETER;
                long p = GStr.ToInt(b);
                if (p < 1 || p > 65535)
                    return ERR_INVALID_PARAMETER;
                port = (int)p;
            }
            return OK;
        }

        // ------------------------------------------------------------------ the worker's side

        enum EventKind { Opened, Message, Closed }

        /// <summary>What the worker tells Poll: the link opened (Text: the subprotocol), a whole message, or the end (Status:
        /// GetHandshakeStatus's).</summary>
        readonly struct Event
        {
            internal readonly EventKind Kind;
            internal readonly byte[] Data;
            internal readonly int Code, Status;
            internal readonly string Text;

            internal Event(EventKind kind, byte[] data, int code, string text, int status = 0)
            {
                Kind = kind;
                Data = data;
                Code = code;
                Text = text;
                Status = status;
            }
        }

        /// <summary>A message to send (Data), or the close (Data null: Code and Reason).</summary>
        readonly struct Outgoing
        {
            internal readonly byte[] Data;
            internal readonly int Code;
            internal readonly string Reason;

            internal Outgoing(byte[] data, int code, string reason)
            {
                Data = data;
                Code = code;
                Reason = reason;
            }
        }

        /// <summary>
        /// One connection: its WebSocket and the worker that runs it. The main thread only queues (Queue), takes
        /// (Taken) and lets go (Let); the worker posts Events. A link is never reused: a new connect_to_url makes a new
        /// one, so a worker that ends late never speaks to the next link.
        /// </summary>
        sealed class Link
        {
            internal readonly ConcurrentQueue<Event> Events = new ConcurrentQueue<Event>();
            internal readonly int Inbound, Outbound, MaxQueued;
            readonly Uri uri;
            readonly Func<IPAddress, Socket> newSocket;
            readonly string[] protocols, headers;
            readonly double heartbeat;
            readonly ConcurrentQueue<Outgoing> outgoing = new ConcurrentQueue<Outgoing>();
            readonly SemaphoreSlim outSignal = new SemaphoreSlim(0);
            readonly CancellationTokenSource cut = new CancellationTokenSource();
            long outBytes, inBytes;
            int outCount, inCount, ended, let;
            volatile bool closeQueued;
            int answered, refused;                   // (the worker's: the answer's bytes read; the status of one that is no link)

            internal Link(Uri uri, Func<IPAddress, Socket> newSocket, string[] protocols, string[] headers, double heartbeat, int inbound, int outbound,
                int maxQueued)
            {
                this.uri = uri;
                this.newSocket = newSocket;
                this.protocols = protocols;
                this.headers = headers;
                this.heartbeat = heartbeat;
                Inbound = inbound;
                Outbound = outbound;
                MaxQueued = maxQueued;
            }

            internal long OutBytes => Interlocked.Read(ref outBytes);
            internal int OutCount => Volatile.Read(ref outCount);

            internal void Start() => Task.Run(RunAsync);

            /// <summary>A message to send, or (Data null) this side's close, after everything queued before it.</summary>
            internal void Queue(Outgoing o)
            {
                if (o.Data != null)
                {
                    Interlocked.Add(ref outBytes, o.Data.Length);
                    Interlocked.Increment(ref outCount);
                }
                else
                {
                    closeQueued = true;
                }
                outgoing.Enqueue(o);
                outSignal.Release();
            }

            /// <summary>A message of `bytes` bytes was read (or dropped): room for the next ones.</summary>
            internal void Taken(int bytes)
            {
                Interlocked.Add(ref inBytes, -bytes);
                Interlocked.Decrement(ref inCount);
            }

            /// <summary>The peer let this link go: cut now, or (now false) once a close already queued has been said
            /// and answered (CLOSE_WAIT_MS at most).</summary>
            internal void Let(bool now)
            {
                Interlocked.Exchange(ref let, 1);
                outSignal.Release();
                if (now || !closeQueued)
                    Cut();
            }

            void Cut()
            {
                try
                {
                    cut.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            void Post(Event e) => Events.Enqueue(e);

            /// <summary>The link is over (the first word counts): Poll makes the peer CLOSED with this code.</summary>
            void End(int code, string reason, int status = 0)
            {
                if (Interlocked.Exchange(ref ended, 1) == 0)
                    Post(new Event(EventKind.Closed, null, code, reason ?? "", status));
            }

            async Task RunAsync()
            {
                WebSocket ws = null;
                try
                {
                    try
                    {
                        ws = await OpenAsync().ConfigureAwait(false);
                    }
                    catch (Exception e) when (!OfTheLine(e) && !cut.IsCancellationRequested)
                    {
                        ws = await OldWayAsync().ConfigureAwait(false);
                    }
                    string chosen = ws.SubProtocol ?? "";
                    if (protocols.Length > 0 && Array.IndexOf(protocols, chosen) < 0)
                    {
                        End(-1, "");                 // (Godot: "Requested sub-protocol(s) but received none.")
                        return;
                    }
                    Post(new Event(EventKind.Opened, null, 0, chosen));
                    Task sending = SendLoopAsync(ws);
                    await ReceiveLoopAsync(ws).ConfigureAwait(false);
                    outSignal.Release();
                    await Task.WhenAny(sending, Task.Delay(CLOSE_WAIT_MS)).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // (no server, no TLS, no 101, the link broke: Godot's close(-1); the status only for a request with lines of its own)
                    End(-1, "", headers.Length > 0 ? refused : 0);
                }
                finally
                {
                    End(-1, "");
                    Cut();
                    try
                    {
                        ws?.Abort();
                        ws?.Dispose();
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            /// <summary>Whether a link failed for what a line or its other end does (then it failed, as Godot's), and not for a step that
            /// is missing here.</summary>
            static bool OfTheLine(Exception e) => e is SocketException || e is IOException || e is AuthenticationException || e is WebSocketException
                || e is OperationCanceledException || e is ObjectDisposedException;

            /// <summary>
            /// The link, opened by hand as Unity's ClientWebSocket opens it (its WebSocketHandle.ConnectAsyncCore, the same in the Editor's
            /// class library and in the phones'): the host's addresses in turn, for wss:// the same TLS call (the server's certificate
            /// checked against the system's roots, for this host's name), the same request, the same checks of the answer, the same
            /// WebSocket of the stream. What is its own: a socket that sends at once (newSocket), and the status of a refusal.
            /// </summary>
            async Task<WebSocket> OpenAsync()
            {
                string key = Convert.ToBase64String(Guid.NewGuid().ToByteArray());
                byte[] ask = Encoding.ASCII.GetBytes(Request(key));
                Stream s = await ConnectAsync().ConfigureAwait(false);
                try
                {
                    using (cut.Token.Register(s.Dispose))        // (let go meanwhile: the TLS call takes no token)
                    {
                        if (uri.Scheme == "wss")
                        {
                            var tls = new SslStream(s);
                            await tls.AuthenticateAsClientAsync(uri.Host, new X509CertificateCollection(), SslProtocols.None, false).ConfigureAwait(false);
                            s = tls;
                        }
                        await s.WriteAsync(ask, 0, ask.Length, cut.Token).ConfigureAwait(false);
                        string picked = await AnswerAsync(s, key).ConfigureAwait(false);
                        return WebSocket.CreateFromStream(s, false, picked, heartbeat > 0.0 ? TimeSpan.FromSeconds(heartbeat) : TimeSpan.Zero);
                    }
                }
                catch (Exception)
                {
                    s.Dispose();
                    throw;
                }
            }

            /// <summary>The TCP connection, to the first of the host's addresses that takes it.</summary>
            async Task<Stream> ConnectAsync()
            {
                Exception last = null;
                foreach (IPAddress at in await Dns.GetHostAddressesAsync(uri.DnsSafeHost).ConfigureAwait(false))
                {
                    Socket socket = null;
                    try
                    {
                        socket = newSocket(at);
                        using (cut.Token.Register(socket.Dispose))
                            await socket.ConnectAsync(at, uri.Port).ConfigureAwait(false);
                        return new NetworkStream(socket, true);
                    }
                    catch (Exception e) when (!cut.IsCancellationRequested)
                    {
                        socket?.Dispose();
                        last = e;                        // (a phone without IPv6: the next address)
                    }
                }
                throw last ?? new SocketException((int)SocketError.HostNotFound);
            }

            /// <summary>The request for the link, line for line ClientWebSocket's.</summary>
            string Request(string key)
            {
                var ask = new StringBuilder("GET ").Append(uri.PathAndQuery).Append(" HTTP/1.1\r\nHost: ").Append(uri.IdnHost).Append(':').Append(uri.Port)
                    .Append("\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Version: 13\r\nSec-WebSocket-Key: ").Append(key).Append("\r\n");
                foreach (string line in headers)
                {
                    int colon = line.IndexOf(':');
                    ask.Append(Plain(line.Substring(0, colon))).Append(": ").Append(Plain(line.Substring(colon + 1))).Append("\r\n");
                }
                if (protocols.Length > 0)
                    ask.Append("Sec-WebSocket-Protocol: ").Append(Plain(string.Join(", ", protocols))).Append("\r\n");
                return ask.Append("\r\n").ToString();
            }

            /// <summary>A part of the request without the blanks around it; one that would not stay in its line is no part of any.</summary>
            static string Plain(string part)
            {
                part = part.Trim();
                foreach (char c in part)
                {
                    if (c < ' ' || c > '~')
                        throw new WebSocketException("a line that cannot be sent");
                }
                return part;
            }

            /// <summary>
            /// Reads the answer to the request, up to its empty line and not a byte further (what follows is the link's first message),
            /// and gives the subprotocol the server picked (null: none). No link: refused has the status, and a WebSocketException; as
            /// ClientWebSocket has it, a link is 101 with Connection, Upgrade and the key's answer once each, and no subprotocol that was
            /// not asked for.
            /// </summary>
            async Task<string> AnswerAsync(Stream s, string key)
            {
                string line = await LineAsync(s).ConfigureAwait(false);
                int status = StatusOf(line);
                if (status != 101 || !line.StartsWith("HTTP/1.1 ", StringComparison.Ordinal))
                {
                    refused = status == 101 ? 0 : status;
                    throw new WebSocketException("refused");
                }
                string accept, picked = null;
                using (SHA1 sha1 = SHA1.Create())
                    accept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                int connection = 0, upgrade = 0, accepted = 0;
                while ((line = await LineAsync(s).ConfigureAwait(false)).Length > 0)
                {
                    int colon = line.IndexOf(':');
                    string name = colon < 0 ? "" : line.Substring(0, colon).Trim(), value = line.Substring(colon + 1).Trim();
                    bool right = colon >= 0;
                    if (Same(name, "Connection"))
                        right = ++connection == 1 && Same(value, "Upgrade");
                    else if (Same(name, "Upgrade"))
                        right = ++upgrade == 1 && Same(value, "websocket");
                    else if (Same(name, "Sec-WebSocket-Accept"))
                        right = ++accepted == 1 && string.Equals(value, accept, StringComparison.Ordinal);
                    else if (Same(name, "Sec-WebSocket-Protocol") && value.Length > 0)
                        right = picked == null && (picked = Array.Find(protocols, p => Same(p, value))) != null;
                    if (!right)
                        throw new WebSocketException("no link");
                }
                if (connection == 0 || upgrade == 0 || accepted == 0)
                    throw new WebSocketException("no link");
                return picked;
            }

            static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

            /// <summary>The status in an answer's first line, "HTTP/1.1 403 Forbidden"; 0: it is none.</summary>
            static int StatusOf(string line) => line.StartsWith("HTTP/1.", StringComparison.Ordinal) && line.Length >= 12 && (line.Length == 12 || line[12] == ' ')
                && int.TryParse(line.Substring(9, 3), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                    out int status) ? status : 0;

            /// <summary>The answer's next line without its end, byte by byte (the stream is the WebSocket's from the empty line on).</summary>
            async Task<string> LineAsync(Stream s)
            {
                var line = new StringBuilder();
                var one = new byte[1];
                while (true)
                {
                    if (await s.ReadAsync(one, 0, 1, cut.Token).ConfigureAwait(false) <= 0)
                        throw new EndOfStreamException();
                    if (++answered > MOST_ANSWER)
                        throw new WebSocketException("an answer without an end");
                    char c = (char)one[0];
                    if (c == '\n' && line.Length > 0 && line[line.Length - 1] == '\r')
                        return line.ToString(0, line.Length - 1);
                    line.Append(c);
                }
            }

            /// <summary>The link as ClientWebSocket opens it (until 23 Dec every link's way): where a step by hand is missing.</summary>
            async Task<WebSocket> OldWayAsync()
            {
                var ws = new ClientWebSocket();
                try
                {
                    foreach (string p in protocols)
                        ws.Options.AddSubProtocol(p);
                    foreach (string line in headers)
                    {
                        int colon = line.IndexOf(':');
                        ws.Options.SetRequestHeader(line.Substring(0, colon).Trim(), line.Substring(colon + 1).Trim());
                    }
                    ws.Options.KeepAliveInterval = heartbeat > 0.0 ? TimeSpan.FromSeconds(heartbeat) : TimeSpan.Zero;
                    await ws.ConnectAsync(uri, cut.Token).ConfigureAwait(false);
                    return ws;
                }
                catch (Exception)
                {
                    ws.Dispose();
                    throw;
                }
            }

            /// <summary>Reads whole messages until the link closes; waits while the unread ones fill the buffer.</summary>
            async Task ReceiveLoopAsync(WebSocket ws)
            {
                var chunk = new byte[16 * 1024];
                var message = new MemoryStream();
                while (true)
                {
                    while (Interlocked.Read(ref inBytes) >= Inbound || Volatile.Read(ref inCount) >= MaxQueued)
                        await Task.Delay(5, cut.Token).ConfigureAwait(false);
                    WebSocketReceiveResult r = await ws.ReceiveAsync(new ArraySegment<byte>(chunk), cut.Token).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close)
                    {
                        int code = r.CloseStatus.HasValue ? (int)r.CloseStatus.Value : 1005;
                        if (!closeQueued)
                            QueueEcho(code, r.CloseStatusDescription);   // (the answer to the other side's close, first)
                        End(code, r.CloseStatusDescription);
                        return;
                    }
                    if (message.Length + r.Count > Inbound)
                    {
                        QueueEcho(CLOSE_MESSAGE_TOO_BIG, "");
                        End(CLOSE_MESSAGE_TOO_BIG, "");
                        return;
                    }
                    message.Write(chunk, 0, r.Count);
                    if (r.EndOfMessage)
                    {
                        byte[] whole = message.ToArray();
                        message.SetLength(0);
                        Interlocked.Add(ref inBytes, whole.Length);
                        Interlocked.Increment(ref inCount);
                        Post(new Event(EventKind.Message, whole, 0, null));
                    }
                }
            }

            void QueueEcho(int code, string reason)
            {
                closeQueued = true;
                outgoing.Enqueue(new Outgoing(null, code, reason ?? ""));
                outSignal.Release();
            }

            /// <summary>Sends what was queued, in order, the close last; ends after the close, when let go without one,
            /// or when the link is cut (never faults: a send that fails cuts the link, which the receive loop ends).</summary>
            async Task SendLoopAsync(WebSocket ws)
            {
                try
                {
                    while (true)
                    {
                        await outSignal.WaitAsync(cut.Token).ConfigureAwait(false);
                        while (outgoing.TryDequeue(out Outgoing o))
                        {
                            if (o.Data != null)
                            {
                                try
                                {
                                    await ws.SendAsync(new ArraySegment<byte>(o.Data), WebSocketMessageType.Binary, true, cut.Token)
                                        .ConfigureAwait(false);
                                }
                                finally
                                {
                                    Interlocked.Add(ref outBytes, -o.Data.Length);
                                    Interlocked.Decrement(ref outCount);
                                }
                                continue;
                            }
                            if (Volatile.Read(ref ended) == 0)
                                cut.CancelAfter(CLOSE_WAIT_MS);  // (this side closed first: the answer ends the link, or the wait)
                            if (ws.State == WebSocketState.Open || ws.State == WebSocketState.CloseReceived)
                                await ws.CloseOutputAsync((WebSocketCloseStatus)o.Code, o.Reason, cut.Token).ConfigureAwait(false);
                            return;
                        }
                        if (Volatile.Read(ref let) == 1 && !closeQueued)
                            return;
                    }
                }
                catch (Exception)
                {
                    // (cut, a code or reason a close frame cannot carry (wslay refuses those too), or the link broke)
                    End(-1, "");
                    Cut();
                }
            }
        }
    }
}
