// sp-release, tests only: Assets/WolfArena/Tests/Server/LoopbackHttpTests.cs (WolfArena.Server.Tests).
// LoopbackHttp (the local match stack's HTTP on an IPv4 socket of its own) against a listener of the test's own on
// 127.0.0.1 (a port the system picks, in this process): the request as it was given, and the answer whole whatever its
// framing (a Content-Length, chunks, to the line's end); every URL but http://127.0.0.1:<port> refused before a socket
// is opened; an answer cut short or not in time is an error, never a short body. Net.Protocol's copy of the helper
// (Tests/Net.Protocol/Match/LoopbackHttp.cs) is the same text in its own namespace: CopiesAreTheSame.
using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    public class LoopbackHttpTests
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

        /// A listener on 127.0.0.1 that takes one connection, reads its request (the head and a Content-Length's
        /// body) into `request`, writes `answer` and closes the line (or keeps it open, saying nothing: hold).
        sealed class OneAnswer : IDisposable
        {
            readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            public readonly Task<string> Request;
            public string Url => "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);

            public OneAnswer(string answer, bool hold = false)
            {
                listener.Start();
                Request = Task.Run(() =>
                {
                    var got = new MemoryStream();
                    try
                    {
                        using TcpClient line = listener.AcceptTcpClient();
                        line.ReceiveTimeout = 10000;
                        NetworkStream stream = line.GetStream();
                        var buffer = new byte[4096];
                        while (true)
                        {
                            string text = Encoding.ASCII.GetString(got.ToArray());
                            int head = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (head >= 0)
                            {
                                int length = 0;
                                foreach (string l in text.Substring(0, head).Split(new[] { "\r\n" }, StringSplitOptions.None))
                                    if (l.StartsWith("Content-Length: ", StringComparison.Ordinal))
                                        length = int.Parse(l.Substring(16), CultureInfo.InvariantCulture);
                                if (got.Length >= head + 4 + length)
                                    break;
                            }
                            int n = stream.Read(buffer, 0, buffer.Length);
                            if (n <= 0)
                                break;
                            got.Write(buffer, 0, n);
                        }
                        if (hold)
                            stream.Read(buffer, 0, buffer.Length);    // until the client gives up and closes its end
                        else
                        {
                            byte[] bytes = Utf8.GetBytes(answer);
                            stream.Write(bytes, 0, bytes.Length);
                        }
                    }
                    catch (Exception e) when (e is IOException || e is SocketException || e is ObjectDisposedException || e is InvalidOperationException)
                    {
                        // the client gave up, or the test ended first: the request as far as it came
                    }
                    return Utf8.GetString(got.ToArray());
                });
            }

            public void Dispose() => listener.Stop();
        }

        [Test]
        public void TheRequestGoesAsGivenAndItsAnswerComesBackWhole()
        {
            using var server = new OneAnswer("HTTP/1.1 201 Created\r\nContent-Type: application/json\r\nContent-Length: 17\r\n\r\n{\"ok\":true,\"n\":1}");
            byte[] body = Utf8.GetBytes("{\"name\":\"\u0100rya \u20b910 \ud83d\udc3a\"}");
            LoopbackHttp.Answer answer = LoopbackHttp.Send("POST", server.Url + "/v1/t/create?x=1",
                new[] { "Content-Type: application/json", "X-WA-Id: abc" }, body, Wait);
            Assert.That(answer.Code, Is.EqualTo(201));
            Assert.That(answer.Text, Is.EqualTo("{\"ok\":true,\"n\":1}"));
            Assert.That(answer.Headers, Does.Contain("Content-Type: application/json"));
            Assert.That(server.Request.Wait(Wait), Is.True);
            string port = server.Url.Substring("http://127.0.0.1:".Length);
            Assert.That(server.Request.Result, Is.EqualTo("POST /v1/t/create?x=1 HTTP/1.1\r\nHost: 127.0.0.1:" + port
                + "\r\nContent-Type: application/json\r\nX-WA-Id: abc\r\nContent-Length: " + body.Length.ToString(CultureInfo.InvariantCulture)
                + "\r\nConnection: close\r\n\r\n" + Utf8.GetString(body)));
        }

        [Test]
        public void AGetHasNoBodyAndAPortAloneAsksForTheRoot()
        {
            using var server = new OneAnswer("HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nhi");
            LoopbackHttp.Answer answer = LoopbackHttp.Send("GET", server.Url, null, null, Wait);
            Assert.That((answer.Code, answer.Text), Is.EqualTo((200, "hi")));
            Assert.That(server.Request.Wait(Wait), Is.True);
            StringAssert.StartsWith("GET / HTTP/1.1\r\n", server.Request.Result);
            StringAssert.DoesNotContain("Content-Length", server.Request.Result);
        }

        [Test]
        public void AChunkedAnswerIsJoined()
        {
            using var server = new OneAnswer("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n"
                + "5\r\n{\"a\":\r\nA;note=x\r\n\"0123456\"}\r\n0\r\nX-Trailer: 1\r\n\r\n");
            LoopbackHttp.Answer answer = LoopbackHttp.Send("GET", server.Url + "/local/report", null, null, Wait);
            Assert.That((answer.Code, answer.Text), Is.EqualTo((200, "{\"a\":\"0123456\"}")));
        }

        [Test]
        public void AnAnswerWithNoLengthRunsToTheLinesEnd()
        {
            using var server = new OneAnswer("HTTP/1.1 404 Not Found\r\nContent-Type: text/plain\r\n\r\nno such room");
            LoopbackHttp.Answer answer = LoopbackHttp.Send("GET", server.Url + "/local/room?id=x", null, null, Wait);
            Assert.That((answer.Code, answer.Text), Is.EqualTo((404, "no such room")));
        }

        [Test]
        public void AnAnswerCutShortIsAnErrorNotAShortBody()
        {
            using var server = new OneAnswer("HTTP/1.1 200 OK\r\nContent-Length: 50\r\n\r\n{\"seats\":");
            Assert.Throws<IOException>(() => LoopbackHttp.Send("GET", server.Url + "/local/seats", null, null, Wait));
            byte[] chunks = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n5\r\nabc");
            Assert.That(LoopbackHttp.Parse(chunks, chunks.Length, false, "x"), Is.Null, "more to come");
            Assert.Throws<IOException>(() => LoopbackHttp.Parse(chunks, chunks.Length, true, "x"));
            byte[] notHttp = Encoding.ASCII.GetBytes("SSH-2.0-x\r\n\r\n");
            Assert.Throws<IOException>(() => LoopbackHttp.Parse(notHttp, notHttp.Length, false, "x"));
        }

        [Test]
        public void NoAnswerInTimeIsATimeout()
        {
            using var server = new OneAnswer(null, hold: true);
            Assert.Throws<TimeoutException>(() => LoopbackHttp.Send("GET", server.Url + "/v1/me", null, null, TimeSpan.FromMilliseconds(300)));
        }

        [TestCase("https://127.0.0.1:47891/v1/status")]
        [TestCase("http://localhost:47891/v1/status")]
        [TestCase("http://127.0.0.10:47891/v1/status")]
        [TestCase("http://10.0.0.1:47891/v1/status")]
        [TestCase("http://127.0.0.1/v1/status")]
        [TestCase("http://127.0.0.1:0/v1/status")]
        [TestCase("http://127.0.0.1:65536/v1/status")]
        [TestCase("http://127.0.0.1:+80/v1/status")]
        [TestCase("http://127.0.0.1:47891/v1/a b")]
        [TestCase("")]
        public void EveryURLButThisMachinesIsRefusedBeforeASocketIsOpened(string url)
        {
            Assert.Throws<ArgumentException>(() => LoopbackHttp.Send("GET", url, null, null, Wait));
        }

        [Test]
        public void AHeaderLineThatIsNotOneLineIsRefused()
        {
            Assert.Throws<ArgumentException>(() => LoopbackHttp.Send("GET", "http://127.0.0.1:47891/", new[] { "X-A: 1\r\nX-B: 2" }, null, Wait));
            Assert.Throws<ArgumentException>(() => LoopbackHttp.Send("GET", "http://127.0.0.1:47891/", new[] { "no colon" }, null, Wait));
        }

        [Test]
        public void TheTargetIsThePathAndQuery()
        {
            Assert.That(LoopbackHttp.PortOf("http://127.0.0.1:47891", out string a), Is.EqualTo(47891));
            Assert.That(a, Is.EqualTo("/"));
            LoopbackHttp.PortOf("http://127.0.0.1:47891?id=1", out string b);
            Assert.That(b, Is.EqualTo("/?id=1"));
            LoopbackHttp.PortOf("http://127.0.0.1:47891/local/room?id=q-1", out string c);
            Assert.That(c, Is.EqualTo("/local/room?id=q-1"));
        }

        /// The two copies (test assemblies share no code) are the same text but for the namespace and their file's head.
        [Test]
        public void CopiesAreTheSame()
        {
            string tests = Path.GetFullPath(Path.Combine(Golden.Root(), "..", "Assets", "WolfArena", "Tests"));
            string mine = Path.Combine(tests, "Server", "LoopbackHttp.cs");
            string theirs = Path.Combine(tests, "Net.Protocol", "Match", "LoopbackHttp.cs");
            if (!File.Exists(mine) || !File.Exists(theirs))
                Assert.Ignore("the test sources are not beside this run's Goldens");
            Assert.That(Body(theirs).Replace("WolfArena.Net.Protocol.Tests.Match", "WolfArena.Server.Tests"), Is.EqualTo(Body(mine)));
        }

        // the text from its first using line on
        static string Body(string path)
        {
            string text = File.ReadAllText(path);
            return text.Substring(text.IndexOf("using System;", StringComparison.Ordinal));
        }
    }
}
