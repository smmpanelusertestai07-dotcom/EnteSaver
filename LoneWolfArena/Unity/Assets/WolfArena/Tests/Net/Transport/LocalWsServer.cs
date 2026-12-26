// Relay lane, tests only: a WebSocket server of the tests' own (RFC 6455, the few frames the transport tests need) on
// 127.0.0.1 at a port the system picks, standing where make_transport.gd puts Godot's own server (TCPServer +
// WebSocketPeer.accept_stream). It reads every frame the client sends (masked, as RFC 6455 wants of a client), the
// control frames too (the heartbeat's), answers a close with a close of the same code (EchoClose) and sends what a
// test tells it, or cuts the TCP link without a word (Drop). It keeps each request as it came (Requests), and answers
// with something else than a link when it is told to (Refusal, Answer). And a server that speaks TLS with a certificate nobody
// vouches for (LocalTlsServer), for what a wss:// link asks of the other end. Nothing here leaves the machine.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace WolfArena.Net.Tests
{
    /// <summary>One frame a client sent: its opcode (1 text, 2 binary, 8 close, 9 ping, 10 pong), payload, mask bit.</summary>
    internal sealed class WsFrame
    {
        internal int Op;
        internal byte[] Payload;
        internal bool Masked;

        /// <summary>A close frame's code (1005 when it carries none).</summary>
        internal int CloseCode => Payload.Length >= 2 ? (Payload[0] << 8) | Payload[1] : 1005;

        public override string ToString() => "op " + Op + " (" + Payload.Length + " bytes)";
    }

    /// <summary>The server: Accept gives each client's connection once its handshake is answered.</summary>
    internal sealed class LocalWsServer : IDisposable
    {
        readonly TcpListener listener;
        readonly string protocol;
        readonly BlockingCollection<WsConn> accepted = new BlockingCollection<WsConn>();
        readonly List<WsConn> all = new List<WsConn>();
        readonly Thread thread;
        volatile bool stopping;

        /// <summary>Every request that came for a link, its head as it was written.</summary>
        internal readonly ConcurrentQueue<string> Requests = new ConcurrentQueue<string>();

        /// <summary>What a request is answered with instead of a link: "403 Forbidden", or "" to close without a word; null: a link.</summary>
        internal volatile string Refusal;

        /// <summary>The bytes a request is answered with instead of the usual link's, made with its key's answer (what
        /// Sec-WebSocket-Accept has to say); null: the usual ones.</summary>
        internal volatile Func<string, byte[]> Answer;

        /// <summary>protocol: the subprotocol the server picks when the client asks for it (null: it picks none).</summary>
        internal LocalWsServer(string protocol = "mqtt")
        {
            this.protocol = protocol;
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            thread = new Thread(AcceptLoop) { IsBackground = true, Name = "LocalWsServer" };
            thread.Start();
        }

        internal int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        internal string Url(string path = "/mqtt") => "ws://127.0.0.1:" + Port.ToString(System.Globalization.CultureInfo.InvariantCulture) + path;

        /// <summary>The next client whose handshake was answered (the test fails after `ms`).</summary>
        internal WsConn Accept(int ms = 5000)
        {
            if (!accepted.TryTake(out WsConn c, ms))
                throw new TimeoutException("no WebSocket client came in " + ms + " ms");
            return c;
        }

        void AcceptLoop()
        {
            while (!stopping)
            {
                TcpClient client;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    return;
                }
                try
                {
                    var conn = new WsConn(client, protocol);
                    lock (all)
                        all.Add(conn);
                    string refusal = Refusal;
                    bool asked = conn.ReadHead();
                    if (asked)
                        Requests.Enqueue(conn.Head);     // (before the answer: whoever has that finds the request here)
                    if (asked && conn.Handshake(refusal, Answer))
                    {
                        conn.Start();
                        accepted.Add(conn);
                    }
                    else if (refusal != null)
                        client.Close();
                }
                catch (Exception)
                {
                    client.Close();
                }
            }
        }

        public void Dispose()
        {
            stopping = true;
            listener.Stop();
            lock (all)
            {
                foreach (WsConn c in all)
                    c.Drop();
            }
        }
    }

    /// <summary>One client's connection on the server's side.</summary>
    internal sealed class WsConn
    {
        const string Guid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

        readonly TcpClient client;
        readonly NetworkStream stream;
        readonly string protocol;
        readonly object sendLock = new object();
        readonly BlockingCollection<WsFrame> frames = new BlockingCollection<WsFrame>();

        /// <summary>Whether the server answers the client's close with a close of the same code (RFC 6455).</summary>
        internal volatile bool EchoClose = true;

        /// <summary>Whether the server answers a ping with a pong (RFC 6455; off: a link that died without a sound).</summary>
        internal volatile bool AnswerPing = true;

        /// <summary>The server sent a close of its own (the client's close is then its answer: not answered again).</summary>
        volatile bool closeSent;

        /// <summary>The request's Sec-WebSocket-Protocol (null when the client asked for none), its path and its whole head.</summary>
        internal string AskedProtocol;
        internal string Path;
        internal string Head;

        /// <summary>The client's own port: its end of this connection.</summary>
        internal readonly int ClientPort;

        internal WsConn(TcpClient client, string protocol)
        {
            this.client = client;
            this.protocol = protocol;
            client.NoDelay = true;
            ClientPort = ((IPEndPoint)client.Client.RemoteEndPoint).Port;
            stream = client.GetStream();
        }

        /// <summary>Reads the request (Head); false when the client hung up first.</summary>
        internal bool ReadHead()
        {
            var head = new StringBuilder();
            while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                int b = stream.ReadByte();
                if (b < 0)
                    return false;
                head.Append((char)b);
            }
            Head = head.ToString();
            return true;
        }

        /// <summary>Answers the request: with a link, with `instead` (LocalWsServer.Answer) in its place, or with `refusal`
        /// (LocalWsServer.Refusal); whether it is a link for this side.</summary>
        internal bool Handshake(string refusal, Func<string, byte[]> instead)
        {
            if (refusal != null)
            {
                byte[] no = Encoding.ASCII.GetBytes(refusal.Length > 0 ? "HTTP/1.1 " + refusal + "\r\nContent-Length: 2\r\n\r\nno" : "");
                stream.Write(no, 0, no.Length);
                return false;
            }
            string key = null;
            string[] lines = Head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            Path = lines[0].Split(' ')[1];
            foreach (string line in lines)
            {
                int colon = line.IndexOf(':');
                if (colon < 0)
                    continue;
                string name = line.Substring(0, colon).Trim().ToLowerInvariant();
                string value = line.Substring(colon + 1).Trim();
                if (name == "sec-websocket-key")
                    key = value;
                else if (name == "sec-websocket-protocol")
                    AskedProtocol = value;
            }
            if (key == null)
                return false;
            string accept;
            using (var sha1 = SHA1.Create())
                accept = Convert.ToBase64String(sha1.ComputeHash(Encoding.ASCII.GetBytes(key + Guid)));
            var answer = new StringBuilder("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n");
            answer.Append("Sec-WebSocket-Accept: ").Append(accept).Append("\r\n");
            if (protocol != null && AskedProtocol != null && Array.IndexOf(AskedProtocol.Split(','), protocol) >= 0)
                answer.Append("Sec-WebSocket-Protocol: ").Append(protocol).Append("\r\n");
            answer.Append("\r\n");
            byte[] bytes = instead != null ? instead(accept) : Encoding.ASCII.GetBytes(answer.ToString());
            stream.Write(bytes, 0, bytes.Length);
            return true;
        }

        internal void Start() => new Thread(ReadLoop) { IsBackground = true, Name = "WsConn" }.Start();

        /// <summary>The next frame the client sent (null after `ms`).</summary>
        internal WsFrame NextFrame(int ms = 5000) => frames.TryTake(out WsFrame f, ms) ? f : null;

        /// <summary>The next frame that is not a ping or pong (the heartbeat's), null after `ms`.</summary>
        internal WsFrame NextDataOrClose(int ms = 5000)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (true)
            {
                int left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                WsFrame f = NextFrame(Math.Max(left, 0));
                if (f == null || (f.Op != 9 && f.Op != 10))
                    return f;
            }
        }

        void ReadLoop()
        {
            try
            {
                while (true)
                {
                    int b0 = stream.ReadByte();
                    int b1 = stream.ReadByte();
                    if (b0 < 0 || b1 < 0)
                        return;
                    long len = b1 & 0x7F;
                    if (len == 126)
                    {
                        byte[] l2 = ReadExactly(2);
                        len = (l2[0] << 8) | l2[1];
                    }
                    else if (len == 127)
                    {
                        byte[] l8 = ReadExactly(8);
                        len = 0;
                        for (int i = 0; i < 8; i++)
                            len = (len << 8) | l8[i];
                    }
                    bool masked = (b1 & 0x80) != 0;
                    byte[] mask = masked ? ReadExactly(4) : null;
                    byte[] payload = ReadExactly((int)len);
                    if (masked)
                    {
                        for (int i = 0; i < payload.Length; i++)
                            payload[i] ^= mask[i % 4];
                    }
                    var f = new WsFrame { Op = b0 & 0x0F, Payload = payload, Masked = masked };
                    frames.Add(f);
                    if (f.Op == 8)
                    {
                        if (EchoClose && !closeSent)
                            SendFrame(8, f.Payload.Length >= 2 ? new[] { f.Payload[0], f.Payload[1] } : new byte[0]);
                        Thread.Sleep(50);
                        Drop();
                        return;
                    }
                    if (f.Op == 9 && AnswerPing)
                        SendFrame(10, f.Payload);
                }
            }
            catch (Exception)
            {
            }
        }

        byte[] ReadExactly(int n)
        {
            var data = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = stream.Read(data, got, n - got);
                if (r <= 0)
                    throw new EndOfStreamException();
                got += r;
            }
            return data;
        }

        internal void SendBinary(byte[] data) => SendFrame(2, data);

        internal void SendText(string text) => SendFrame(1, Encoding.UTF8.GetBytes(text));

        /// <summary>A close frame with this code and reason (the server's close(code, reason)).</summary>
        internal void SendClose(int code, string reason)
        {
            byte[] r = Encoding.UTF8.GetBytes(reason ?? "");
            var p = new byte[2 + r.Length];
            p[0] = (byte)(code >> 8);
            p[1] = (byte)code;
            Buffer.BlockCopy(r, 0, p, 2, r.Length);
            SendFrame(8, p);
        }

        /// <summary>Several frames in one write (they reach the client together, as Godot's server's do in one poll).</summary>
        internal void SendTogether(params byte[][] frames)
        {
            var all = new MemoryStream();
            foreach (byte[] f in frames)
            {
                if ((f[0] & 0x0F) == 8)
                    closeSent = true;
                all.Write(f, 0, f.Length);
            }
            Write(all.ToArray());
        }

        internal static byte[] Frame(int op, byte[] payload)
        {
            var f = new MemoryStream();
            f.WriteByte((byte)(0x80 | op));
            if (payload.Length < 126)
                f.WriteByte((byte)payload.Length);
            else if (payload.Length < 65536)
            {
                f.WriteByte(126);
                f.WriteByte((byte)(payload.Length >> 8));
                f.WriteByte((byte)payload.Length);
            }
            else
            {
                f.WriteByte(127);
                for (int i = 7; i >= 0; i--)
                    f.WriteByte((byte)((long)payload.Length >> (8 * i)));
            }
            f.Write(payload, 0, payload.Length);
            return f.ToArray();
        }

        internal static byte[] CloseFrame(int code, string reason)
        {
            byte[] r = Encoding.UTF8.GetBytes(reason ?? "");
            var p = new byte[2 + r.Length];
            p[0] = (byte)(code >> 8);
            p[1] = (byte)code;
            Buffer.BlockCopy(r, 0, p, 2, r.Length);
            return Frame(8, p);
        }

        void SendFrame(int op, byte[] payload)
        {
            if (op == 8)
                closeSent = true;
            Write(Frame(op, payload));
        }

        void Write(byte[] bytes)
        {
            lock (sendLock)
            {
                try
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                }
                catch (Exception)
                {
                }
            }
        }

        /// <summary>Cuts the TCP link without a close frame (the network gone, a host that died).</summary>
        internal void Drop()
        {
            try
            {
                client.Client.LingerState = new LingerOption(true, 0);
                client.Close();
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>
    /// A server that speaks TLS on 127.0.0.1 with a certificate nobody vouches for, made as the server starts (its key is made in the
    /// run and stays in this process' memory). It keeps the host each client asks for as TLS begins (Names: the one the client holds
    /// the certificate to) and what a client says once TLS is up (Heard: nothing from one that refused the certificate).
    /// </summary>
    internal sealed class LocalTlsServer : IDisposable
    {
        static readonly Lazy<RSA> key = new Lazy<RSA>(() => RSA.Create(2048));     // (one for a run: it takes a second to make)

        readonly TcpListener listener;
        readonly X509Certificate2 certificate;
        readonly Thread thread;
        int ended;

        internal readonly ConcurrentQueue<string> Names = new ConcurrentQueue<string>();
        internal readonly ConcurrentQueue<string> Heard = new ConcurrentQueue<string>();

        /// <summary>Waits until this many connections are over (10 s at the most).</summary>
        internal void WaitForEnds(int connections)
        {
            DateTime until = DateTime.UtcNow.AddSeconds(10);
            while (Volatile.Read(ref ended) < connections && DateTime.UtcNow < until)
                Thread.Sleep(5);
        }

        internal int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        /// <summary>host: whose certificate it shows.</summary>
        internal LocalTlsServer(string host)
        {
            certificate = SelfSigned(host);
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            thread = new Thread(Loop) { IsBackground = true, Name = "LocalTlsServer" };
            thread.Start();
        }

        public void Dispose()
        {
            listener.Stop();
            thread.Join(5000);
        }

        void Loop()
        {
            while (true)
            {
                TcpClient c;
                try
                {
                    c = listener.AcceptTcpClient();
                }
                catch (Exception)
                {
                    return;                             // (Dispose)
                }
                using (c)
                {
                    try
                    {
                        c.ReceiveTimeout = 5000;
                        Names.Enqueue(HostIn(Hello(c.Client)));
                        using (var tls = new SslStream(c.GetStream()))
                        {
                            tls.AuthenticateAsServer(certificate, false, SslProtocols.Tls12, false);
                            var b = new byte[4096];
                            for (int n = tls.Read(b, 0, b.Length); n > 0; n = tls.Read(b, 0, b.Length))
                                Heard.Enqueue(Encoding.ASCII.GetString(b, 0, n));
                        }
                    }
                    catch (Exception)
                    {
                        // (the client went: it refused the certificate, or it is done)
                    }
                }
                Interlocked.Increment(ref ended);
            }
        }

        // a client's first TLS record, its ClientHello, looked at and left for the TLS call
        static byte[] Hello(Socket s)
        {
            var b = new byte[5 + 16384];
            for (int tries = 0; tries < 1000; tries++)
            {
                int n = s.Receive(b, 0, b.Length, SocketFlags.Peek);
                if (n == 0)
                    break;
                if (n >= 5 && n >= 5 + Two(b, 3))
                    return b;
                Thread.Sleep(5);
            }
            throw new IOException("no ClientHello");
        }

        // the host a ClientHello asks for (its server_name; "": none)
        static string HostIn(byte[] b)
        {
            int at = 5 + 4 + 2 + 32;                    // (the record's head, the message's, the version, the random)
            at += 1 + b[at];                            // (the session)
            at += 2 + Two(b, at);                       // (the ciphers)
            at += 1 + b[at];                            // (the compressions)
            int end = at + 2 + Two(b, at);
            for (at += 2; at + 4 <= end; at += 4 + Two(b, at + 2))
            {
                if (Two(b, at) == 0)                    // (server_name: the list's length, a host's kind 0, its length, the host)
                    return Encoding.ASCII.GetString(b, at + 4 + 5, Two(b, at + 4 + 3));
            }
            return "";
        }

        static int Two(byte[] b, int at) => (b[at] << 8) | b[at + 1];

        // an X.509 certificate for `host` signed with its own key (Unity's class library has no CertificateRequest)
        static X509Certificate2 SelfSigned(string host)
        {
            RSAParameters open = key.Value.ExportParameters(false);
            byte[] none = Der(0x05), name = Encoding.ASCII.GetBytes(host);
            byte[] signed = Der(0x30, Oid(0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x0b), none);       // (sha256WithRSAEncryption)
            byte[] who = Der(0x30, Der(0x31, Der(0x30, Oid(0x55, 0x04, 0x03), Der(0x0c, name))));              // (its CN)
            byte[] when = Der(0x30, Time(-1), Time(30));
            byte[] numbers = Der(0x30, Whole(open.Modulus), Whole(open.Exponent));
            byte[] rsa = Der(0x30, Oid(0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x01), none);           // (rsaEncryption)
            byte[] whose = Der(0x30, rsa, Der(0x03, new byte[1], numbers));
            byte[] hosts = Der(0x30, Oid(0x55, 0x1d, 0x11), Der(0x04, Der(0x30, Der(0x82, name))));            // (its subjectAltName)
            byte[] third = Der(0xa0, Whole(new byte[] { 2 })), number = Whole(new byte[] { 1 });               // (version 3, its number)
            byte[] body = Der(0x30, third, number, signed, who, when, who, whose, Der(0xa3, Der(0x30, hosts)));
            byte[] seal = key.Value.SignData(body, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return new X509Certificate2(Der(0x30, body, signed, Der(0x03, new byte[1], seal))).CopyWithPrivateKey(key.Value);
        }

        static byte[] Oid(params byte[] id) => Der(0x06, id);

        static byte[] Time(int days) =>
            Der(0x17, Encoding.ASCII.GetBytes(DateTime.UtcNow.AddDays(days).ToString("yyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + "Z"));

        // (never negative: a 0 before a first bit that is set)
        static byte[] Whole(byte[] n) => n[0] < 0x80 ? Der(0x02, n) : Der(0x02, new byte[1], n);

        static byte[] Der(byte kind, params byte[][] parts)
        {
            var all = new List<byte>();
            foreach (byte[] part in parts)
                all.AddRange(part);
            int n = all.Count;
            var head = new List<byte> { kind };
            if (n >= 0x100)
                head.AddRange(new byte[] { 0x82, (byte)(n >> 8), (byte)n });
            else if (n >= 0x80)
                head.AddRange(new byte[] { 0x81, (byte)n });
            else
                head.Add((byte)n);
            head.AddRange(all);
            return head.ToArray();
        }
    }
}
