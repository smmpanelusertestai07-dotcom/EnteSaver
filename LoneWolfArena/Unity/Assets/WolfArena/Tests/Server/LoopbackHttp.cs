// sp-release, tests only: Assets/WolfArena/Tests/Server/LoopbackHttp.cs (WolfArena.Server.Tests).
// HTTP/1.1 TO THIS MACHINE ONLY (http://127.0.0.1:port), on an IPv4 socket of its own, for the suites that talk to the
// local match stack (MatchSearchLocalTests: the game's requests through ServerApi, and the stack's POST /local/seats).
// .NET's HttpClient will not do for them: in the Unity Editor (Mono) it opens a dual-stack IPv6 socket for every
// address, 127.0.0.1 too, and a machine without IPv6 (the uwrun machine) refuses it ("An address incompatible with the
// requested protocol was used"). One request a connection (Connection: close); the answer's body as its Content-Length
// or its chunks give it, else to the line's end. A URL that is not http://127.0.0.1:<port> is refused before a byte is
// sent: these suites reach no server but the local one. Net.Protocol's MatchLocalStackTests has a copy
// (Tests/Net.Protocol/Match/LoopbackHttp.cs): test assemblies share no code. Its own test: LoopbackHttpTests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace WolfArena.Server.Tests
{
    internal static class LoopbackHttp
    {
        const string Local = "http://127.0.0.1:";
        static readonly byte[] CrLf = { 13, 10 };
        static readonly byte[] CrLfCrLf = { 13, 10, 13, 10 };

        /// An answer: its status code, its header lines ("Name: value", as they came) and its body's bytes.
        internal sealed class Answer
        {
            public int Code;
            public readonly List<string> Headers = new List<string>();
            public byte[] Body = Array.Empty<byte>();

            public string Text => new UTF8Encoding(false).GetString(Body);
        }

        /// One request to url (http://127.0.0.1:port and its path; anything else throws ArgumentException before a
        /// byte is sent): the request line, Host, the header lines as given ("Name: value"), Content-Length when there
        /// is a body (null: none), Connection: close, the body; the answer read within timeout (TimeoutException past
        /// it; IOException or SocketException when the line is refused or drops). Not for HEAD (no body framing).
        public static Answer Send(string method, string url, IEnumerable<string> headers, byte[] body, TimeSpan timeout)
        {
            int port = PortOf(url, out string target);
            var head = new StringBuilder();
            head.Append(method).Append(' ').Append(target).Append(" HTTP/1.1\r\n");
            head.Append("Host: 127.0.0.1:").Append(port.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            foreach (string line in headers ?? Array.Empty<string>())
            {
                if (line.IndexOf('\r') >= 0 || line.IndexOf('\n') >= 0 || line.IndexOf(':') <= 0)
                    throw new ArgumentException("not one \"Name: value\" header line: " + line, nameof(headers));
                head.Append(line).Append("\r\n");
            }
            if (body != null)
                head.Append("Content-Length: ").Append(body.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            head.Append("Connection: close\r\n\r\n");
            byte[] headBytes = new UTF8Encoding(false).GetBytes(head.ToString());

            var clock = Stopwatch.StartNew();
            using var tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
            tcp.SendTimeout = Millis(timeout);
            tcp.Connect(IPAddress.Loopback, port);
            using NetworkStream stream = tcp.GetStream();
            stream.Write(headBytes, 0, headBytes.Length);
            if (body != null && body.Length > 0)
                stream.Write(body, 0, body.Length);

            var got = new MemoryStream();
            var buffer = new byte[16384];
            while (true)
            {
                TimeSpan left = timeout - clock.Elapsed;
                if (left <= TimeSpan.Zero)
                    throw new TimeoutException(url + ": no whole answer within " + timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " s");
                tcp.ReceiveTimeout = Millis(left);
                int n;
                try
                {
                    n = stream.Read(buffer, 0, buffer.Length);
                }
                catch (IOException e) when (TimedOut(e) || clock.Elapsed >= timeout)
                {
                    throw new TimeoutException(url + ": no whole answer within " + timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture) + " s", e);
                }
                if (n > 0)
                    got.Write(buffer, 0, n);
                Answer answer = Parse(got.GetBuffer(), (int)got.Length, n <= 0, url);
                if (answer != null)
                    return answer;
            }
        }

        /// The port of http://127.0.0.1:port[/path][?query], and the request target (the path and query, "/" for
        /// none); ArgumentException for any other URL.
        internal static int PortOf(string url, out string target)
        {
            if (url == null || !url.StartsWith(Local, StringComparison.Ordinal))
                throw new ArgumentException("not a URL on this machine (" + Local + "<port>): " + url, nameof(url));
            string rest = url.Substring(Local.Length);
            int end = rest.IndexOfAny(new[] { '/', '?' });
            string digits = end < 0 ? rest : rest.Substring(0, end);
            if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port <= 0 || port > 65535)
                throw new ArgumentException("not a port of this machine: " + url, nameof(url));
            target = end < 0 ? "/" : rest[end] == '?' ? "/" + rest.Substring(end) : rest.Substring(end);
            if (target.IndexOf(' ') >= 0 || target.IndexOf('\r') >= 0 || target.IndexOf('\n') >= 0)
                throw new ArgumentException("a path with a space or a line break: " + url, nameof(url));
            return port;
        }

        /// The answer in data[0, length) once it is all there; null while more is to come. ended: the line has ended,
        /// so a body with no length runs to here, and an answer cut short throws IOException.
        internal static Answer Parse(byte[] data, int length, bool ended, string url)
        {
            int headEnd = IndexOf(data, length, 0, CrLfCrLf);
            if (headEnd < 0)
                return More(ended, url);
            string[] lines = Encoding.ASCII.GetString(data, 0, headEnd).Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] status = lines[0].Split(' ');
            if (status.Length < 2 || !status[0].StartsWith("HTTP/1.", StringComparison.Ordinal)
                || !int.TryParse(status[1], NumberStyles.None, CultureInfo.InvariantCulture, out int code))
                throw new IOException(url + ": not an HTTP/1.x answer: " + lines[0]);
            var answer = new Answer { Code = code };
            long contentLength = -1;
            bool chunked = false;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                answer.Headers.Add(line);
                int colon = line.IndexOf(':');
                if (colon <= 0)
                    continue;
                string name = line.Substring(0, colon).Trim(), value = line.Substring(colon + 1).Trim();
                if (string.Equals(name, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase))
                    chunked = value.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0;
                else if (string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase))
                {
                    if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out contentLength))
                        throw new IOException(url + ": a Content-Length that is not a number: " + value);
                }
            }
            int at = headEnd + CrLfCrLf.Length;
            if (chunked)
            {
                var body = new MemoryStream();
                while (true)
                {
                    int lineEnd = IndexOf(data, length, at, CrLf);
                    if (lineEnd < 0)
                        return More(ended, url);
                    string size = Encoding.ASCII.GetString(data, at, lineEnd - at);
                    int semicolon = size.IndexOf(';');
                    if (semicolon >= 0)
                        size = size.Substring(0, semicolon);
                    if (!int.TryParse(size.Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int n) || n < 0)
                        throw new IOException(url + ": a chunk's size that is not hex: " + size);
                    at = lineEnd + CrLf.Length;
                    if (n == 0)
                    {
                        while (true)                 // the trailer: header lines up to an empty one
                        {
                            int end = IndexOf(data, length, at, CrLf);
                            if (end < 0)
                                return More(ended, url);
                            if (end == at)
                            {
                                answer.Body = body.ToArray();
                                return answer;
                            }
                            at = end + CrLf.Length;
                        }
                    }
                    if (length - at < n + CrLf.Length)
                        return More(ended, url);
                    body.Write(data, at, n);
                    at += n + CrLf.Length;
                }
            }
            if (contentLength >= 0)
            {
                if (length - at < contentLength)
                    return More(ended, url);
                answer.Body = Slice(data, at, (int)contentLength);
                return answer;
            }
            if (code == 204 || code == 304 || (code >= 100 && code < 200))
                return answer;
            if (!ended)
                return null;
            answer.Body = Slice(data, at, length - at);
            return answer;
        }

        // a read the socket's receive time ended (TimedOut, or WouldBlock where the runtime maps the timeout so)
        static bool TimedOut(IOException e) => e.InnerException is SocketException s
            && (s.SocketErrorCode == SocketError.TimedOut || s.SocketErrorCode == SocketError.WouldBlock);

        static Answer More(bool ended, string url) =>
            ended ? throw new IOException(url + ": the line ended inside the answer") : (Answer)null;

        static int IndexOf(byte[] data, int length, int from, byte[] pattern)
        {
            for (int i = from; i <= length - pattern.Length; i++)
            {
                int j = 0;
                while (j < pattern.Length && data[i + j] == pattern[j])
                    j++;
                if (j == pattern.Length)
                    return i;
            }
            return -1;
        }

        static byte[] Slice(byte[] data, int at, int count)
        {
            var part = new byte[count];
            Buffer.BlockCopy(data, at, part, 0, count);
            return part;
        }

        static int Millis(TimeSpan span) => (int)Math.Max(1.0, Math.Min(int.MaxValue, Math.Ceiling(span.TotalMilliseconds)));
    }
}
