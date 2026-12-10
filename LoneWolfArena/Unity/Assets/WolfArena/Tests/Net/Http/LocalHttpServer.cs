using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace WolfArena.Net.Tests
{
    /// <summary>
    /// A small HTTP/1.1 server on 127.0.0.1, on a port the system picks (so it never meets another lane's mock or
    /// another run's server), for UnityHttp's tests: it keeps every request it reads (the method, the target, the
    /// header lines in order and the body's bytes) and does what the test asked for the next ones: answers with a
    /// status and a body (Answer), reads the request and never answers (Silent: the time limit), or reads it and
    /// closes the connection (Close). A TLS ClientHello gets plain text back and the connection closed (a TLS
    /// handshake that fails). One connection at a time, on a thread of its own; Dispose stops it.
    /// </summary>
    public sealed class LocalHttpServer : IDisposable
    {
        public enum Mode { Answer, Silent, Close }

        /// <summary>One request as it came in.</summary>
        public sealed class Seen
        {
            public string Method = "";
            public string Target = "";
            public readonly List<KeyValuePair<string, string>> Headers = new List<KeyValuePair<string, string>>();
            public byte[] Body = new byte[0];

            /// <summary>A header's value by name (any case, as HTTP names are), null when it was not sent.</summary>
            public string Header(string name)
            {
                foreach (KeyValuePair<string, string> h in Headers)
                {
                    if (string.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase))
                        return h.Value;
                }
                return null;
            }
        }

        readonly TcpListener listener;
        readonly Thread thread;
        readonly object gate = new object();
        readonly List<Seen> seen = new List<Seen>();
        readonly List<TcpClient> held = new List<TcpClient>();
        volatile bool stopping;
        Mode mode = Mode.Answer;
        int code = 200;
        string body = "{\"ok\":true}";

        public LocalHttpServer()
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            thread = new Thread(Serve) { IsBackground = true, Name = "LocalHttpServer" };
            thread.Start();
        }

        public int Port { get; }

        /// <summary>"http://127.0.0.1:port", no "/" at the end (a base URL as ServerApi's).</summary>
        public string Url => "http://127.0.0.1:" + Port.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The answer to the next requests: an HTTP status and a body (JSON, as the server's).</summary>
        public void Answer(int status, string text)
        {
            lock (gate)
            {
                mode = Mode.Answer;
                code = status;
                body = text;
            }
        }

        /// <summary>What the next requests get: Silent (no answer, the connection kept open) or Close.</summary>
        public void Do(Mode next)
        {
            lock (gate)
                mode = next;
        }

        /// <summary>The requests read so far, in order.</summary>
        public List<Seen> Requests
        {
            get
            {
                lock (gate)
                    return new List<Seen>(seen);
            }
        }

        /// <summary>A port of 127.0.0.1 that nothing listens on (connection refused).</summary>
        public static int ClosedPort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        public void Dispose()
        {
            stopping = true;
            try
            {
                listener.Stop();
            }
            catch (SocketException)
            {
            }
            lock (gate)
            {
                foreach (TcpClient c in held)
                    c.Close();
                held.Clear();
            }
            thread.Join(2000);
        }

        void Serve()
        {
            while (!stopping)
            {
                TcpClient client;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    return;   // (stopped)
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                try
                {
                    Handle(client);
                }
                catch (Exception)
                {
                    client.Close();   // (the client went away: the next connection)
                }
            }
        }

        void Handle(TcpClient client)
        {
            client.ReceiveTimeout = 5000;
            NetworkStream stream = client.GetStream();
            var head = new List<byte>();
            int first = stream.ReadByte();
            if (first < 0)
            {
                client.Close();
                return;
            }
            if (first == 0x16)
            {
                // A TLS ClientHello on a plain HTTP port: plain text back, then closed (the handshake fails).
                byte[] text = Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\n\r\n");
                stream.Write(text, 0, text.Length);
                client.Close();
                return;
            }
            head.Add((byte)first);
            while (!EndsWithBlankLine(head))
            {
                int b = stream.ReadByte();
                if (b < 0)
                {
                    client.Close();
                    return;
                }
                head.Add((byte)b);
            }
            var req = new Seen();
            string[] lines = Encoding.UTF8.GetString(head.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] start = lines[0].Split(' ');
            req.Method = start.Length > 0 ? start[0] : "";
            req.Target = start.Length > 1 ? start[1] : "";
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0)
                    continue;
                int colon = lines[i].IndexOf(':');
                if (colon > 0)
                    req.Headers.Add(new KeyValuePair<string, string>(lines[i].Substring(0, colon), lines[i].Substring(colon + 1).Trim()));
            }
            string length = req.Header("Content-Length");
            int n = length != null ? int.Parse(length, System.Globalization.CultureInfo.InvariantCulture) : 0;
            var data = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = stream.Read(data, got, n - got);
                if (r <= 0)
                    break;
                got += r;
            }
            req.Body = data;
            Mode now;
            int status;
            string text2;
            lock (gate)
            {
                seen.Add(req);
                now = mode;
                status = code;
                text2 = body;
                if (now == Mode.Silent)
                    held.Add(client);
            }
            if (now == Mode.Silent)
                return;   // (kept open, never answered, until Dispose)
            if (now == Mode.Close)
            {
                client.Close();
                return;
            }
            byte[] payload = new UTF8Encoding(false).GetBytes(text2);
            string answer = "HTTP/1.1 " + status.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + Reason(status) + "\r\n"
                + "Content-Type: application/json; charset=utf-8\r\n"
                + "Content-Length: " + payload.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\r\n"
                + "Connection: close\r\n\r\n";
            byte[] top = Encoding.ASCII.GetBytes(answer);
            stream.Write(top, 0, top.Length);
            stream.Write(payload, 0, payload.Length);
            stream.Flush();
            client.Close();
        }

        static bool EndsWithBlankLine(List<byte> b)
        {
            int n = b.Count;
            return n >= 4 && b[n - 4] == '\r' && b[n - 3] == '\n' && b[n - 2] == '\r' && b[n - 1] == '\n';
        }

        static string Reason(int status)
        {
            switch (status)
            {
                case 200: return "OK";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 403: return "Forbidden";
                case 409: return "Conflict";
                case 503: return "Service Unavailable";
                default: return "Status";
            }
        }
    }
}
