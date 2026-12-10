using System;
using System.Collections;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEngine.Networking;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.Net.Tests
{
    /// <summary>
    /// UnityHttp (IHttp on UnityWebRequest) against a server on this machine (LocalHttpServer; nothing leaves the
    /// machine): a call goes out as scripts/server_api.gd _http sends it (the method, the "Name: value" headers, the
    /// body's UTF-8 bytes, which are what the WA1 signature hashed), any HTTP status is an answer (Godot's
    /// HTTPRequest RESULT_SUCCESS with the code and the body), no answer is Godot's result for why (13 the time
    /// limit, 2 no connection, 3 the name not found, 4 the connection lost, 5 TLS), and the answer reaches `done`
    /// once, on the main thread, only from Process (App's Pump), as request_completed comes in a later frame.
    /// </summary>
    public class UnityHttpTests
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        LocalHttpServer server;
        UnityHttp http;

        [SetUp]
        public void Begin()
        {
            server = new LocalHttpServer();
            http = new UnityHttp();
        }

        [TearDown]
        public void End()
        {
            http.AbortAll();
            server.Dispose();
        }

        /// <summary>
        /// Runs the frame loop as App's Pump does (Process with each frame's real time) until `done` says so or
        /// `limitS` seconds went by.
        /// </summary>
        static IEnumerator Frames(UnityHttp http, Func<bool> done, double limitS)
        {
            var watch = Stopwatch.StartNew();
            double last = 0.0;
            while (!done() && watch.Elapsed.TotalSeconds < limitS)
            {
                double now = watch.Elapsed.TotalSeconds;
                http.Process(now - last);
                last = now;
                if (done())
                    yield break;
                yield return null;
            }
        }

        static string Sha256Hex(byte[] bytes)
        {
            byte[] hash;
            using (var sha = SHA256.Create())
                hash = sha.ComputeHash(bytes);
            var hex = new StringBuilder(64);
            foreach (byte b in hash)
                hex.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return hex.ToString();
        }

        /// <summary>
        /// A signed POST as ServerApi's queue sends one: the method, the path with its query, the four header lines
        /// as given, Content-Length, and the body's UTF-8 bytes; the bytes that arrive hash (SHA-256) to what Wa1
        /// signed, so the server's verifier sees the signed text. No "Expect: 100-continue" (Godot sends none).
        /// </summary>
        [UnityTest]
        public IEnumerator APostGoesOutAsServerApiSendsIt()
        {
            server.Answer(200, "{\"ok\":true,\"now\":1764950400999}");
            string body = "{\"name\":\"WOLF é ✓ 🐺\",\"pk\":\"" + new string('k', 1500) + "\"}";
            string[] headers =
            {
                "X-WA-Id: 0123456789abcdef0123456789abcdef",
                "X-WA-Ts: 1764950400123",
                "X-WA-Sig: c2lnbmF0dXJlL2Jhc2U2NCs9PQ==",
                "Content-Type: application/json",
            };
            HttpResp got = null;
            http.Send(new HttpReq { Method = "POST", Url = server.Url + "/v1/t/ab12/join?x=1&y=%20", Headers = headers, Body = body, TimeoutS = 8.0 }, r => got = r);
            yield return Frames(http, () => got != null, 10.0);
            Assert.That(got, Is.Not.Null, "answered");
            Assert.That(got.Result, Is.EqualTo(UnityHttp.RESULT_SUCCESS));
            Assert.That(got.Code, Is.EqualTo(200));
            Assert.That(Utf8.GetString(got.Body), Is.EqualTo("{\"ok\":true,\"now\":1764950400999}"), "the answer's bytes");
            Assert.That(Array.Exists(got.Headers, h => h.StartsWith("Content-Type: application/json", StringComparison.OrdinalIgnoreCase)), Is.True,
                "the answer's headers as \"Name: value\" lines: " + string.Join(" | ", got.Headers));
            Assert.That(server.Requests.Count, Is.EqualTo(1));
            LocalHttpServer.Seen seen = server.Requests[0];
            Assert.That(seen.Method, Is.EqualTo("POST"));
            Assert.That(seen.Target, Is.EqualTo("/v1/t/ab12/join?x=1&y=%20"), "the path and its query exactly as signed");
            Assert.That(seen.Header("X-WA-Id"), Is.EqualTo("0123456789abcdef0123456789abcdef"));
            Assert.That(seen.Header("X-WA-Ts"), Is.EqualTo("1764950400123"));
            Assert.That(seen.Header("X-WA-Sig"), Is.EqualTo("c2lnbmF0dXJlL2Jhc2U2NCs9PQ=="));
            Assert.That(seen.Header("Content-Type"), Is.EqualTo("application/json"), "the Content-Type as given (none added)");
            byte[] utf8 = Utf8.GetBytes(body);
            Assert.That(seen.Header("Content-Length"), Is.EqualTo(utf8.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            Assert.That(seen.Body, Is.EqualTo(utf8), "the body's UTF-8 bytes");
            Assert.That(Sha256Hex(seen.Body), Is.EqualTo(Wa1.Sha256Hex(body)), "the bytes that arrive are the ones the WA1 signature hashed");
            Assert.That(seen.Header("Expect"), Is.Null, "no Expect: 100-continue");
        }

        /// <summary>
        /// A GET carries no body and no Content-Type; any method but "POST" goes out as a GET (server_api.gd _http:
        /// METHOD_POST if the method is "POST", else METHOD_GET).
        /// </summary>
        [UnityTest]
        public IEnumerator AGetHasNoBodyAndAnyOtherMethodIsAGet()
        {
            server.Answer(200, "{\"ok\":true}");
            HttpResp first = null;
            HttpResp second = null;
            http.Send(new HttpReq { Method = "GET", Url = server.Url + ServerConfig.StatusPath }, r => first = r);
            yield return Frames(http, () => first != null, 10.0);
            http.Send(new HttpReq { Method = "PUT", Url = server.Url + "/v1/me" }, r => second = r);
            yield return Frames(http, () => second != null, 10.0);
            Assert.That(first != null && first.Result == 0 && first.Code == 200, Is.True);
            Assert.That(second != null && second.Result == 0 && second.Code == 200, Is.True);
            Assert.That(server.Requests.Count, Is.EqualTo(2));
            LocalHttpServer.Seen get = server.Requests[0];
            Assert.That(get.Method, Is.EqualTo("GET"));
            Assert.That(get.Target, Is.EqualTo("/v1/status"));
            Assert.That(get.Header("Content-Type"), Is.Null);
            Assert.That(get.Body.Length, Is.EqualTo(0));
            Assert.That(get.Header("X-WA-Id"), Is.Null, "nothing but the headers given");
            Assert.That(server.Requests[1].Method, Is.EqualTo("GET"), "PUT goes out as a GET, as in Godot's _http");
        }

        /// <summary>An error status is an answer: RESULT_SUCCESS with the code and the server's body (Godot's HTTPRequest).</summary>
        [UnityTest]
        public IEnumerator AnErrorStatusIsAnAnswer()
        {
            string[] bodies = { "{\"ok\":false,\"err\":\"maintenance\",\"msg\":\"BACK SOON\",\"now\":5}", "{\"ok\":false,\"err\":\"hello\",\"now\":6}" };
            int[] codes = { 503, 401 };
            for (int i = 0; i < 2; i++)
            {
                server.Answer(codes[i], bodies[i]);
                HttpResp got = null;
                http.Send(new HttpReq { Method = "POST", Url = server.Url + "/v1/me", Headers = new[] { "Content-Type: application/json" }, Body = "{}" }, r => got = r);
                yield return Frames(http, () => got != null, 10.0);
                Assert.That(got, Is.Not.Null);
                Assert.That(got.Result, Is.EqualTo(UnityHttp.RESULT_SUCCESS), codes[i] + " is an answer");
                Assert.That(got.Code, Is.EqualTo(codes[i]));
                Assert.That(Utf8.GetString(got.Body), Is.EqualTo(bodies[i]));
            }
        }

        static void NoAnswer(HttpResp got, int result, string what)
        {
            Assert.That(got, Is.Not.Null, what + ": done came");
            Assert.That(got.Result, Is.EqualTo(result), what);
            Assert.That(got.Code, Is.EqualTo(0), what + ": code 0");
            Assert.That(got.Body.Length, Is.EqualTo(0), what + ": no body");
        }

        /// <summary>Nothing listens on the port: RESULT_CANT_CONNECT (2).</summary>
        [UnityTest]
        public IEnumerator NoServerIsCantConnect()
        {
            HttpResp got = null;
            http.Send(new HttpReq { Url = "http://127.0.0.1:" + LocalHttpServer.ClosedPort() + "/v1/status" }, r => got = r);
            yield return Frames(http, () => got != null, 10.0);
            NoAnswer(got, UnityHttp.RESULT_CANT_CONNECT, "connection refused");
        }

        /// <summary>
        /// A name that never resolves (RFC 6761 .invalid): RESULT_CANT_RESOLVE (3). (https: Unity sends plain http only to
        /// this machine, PlayerSettings' insecure HTTP option being "not allowed": the game's server is https.) Where an
        /// HTTPS proxy carries the call (the environment's https_proxy, as UnityWebRequest's libcurl reads it), the proxy
        /// looks the name up and answers 502, which UnityWebRequest reports as a connection that failed: still no answer
        /// (code 0), but the result says nothing about the name there, so the test is inconclusive with that reason.
        /// </summary>
        [UnityTest]
        public IEnumerator AnUnknownNameIsCantResolve()
        {
            const string host = "wolfarena-test.invalid";
            HttpResp got = null;
            http.Send(new HttpReq { Url = "https://" + host + "/v1/status" }, r => got = r);
            yield return Frames(http, () => got != null, 10.0);
            string proxy = HttpsProxyFor(host);
            if (proxy != null)
            {
                Assert.That(got, Is.Not.Null, "behind a proxy: done came");
                Assert.That(got.Result, Is.Not.EqualTo(UnityHttp.RESULT_SUCCESS), "behind a proxy: no answer");
                Assert.That(got.Code, Is.EqualTo(0), "behind a proxy: code 0");
                Assert.That(got.Body.Length, Is.EqualTo(0), "behind a proxy: no body");
                Assert.Inconclusive("an HTTPS proxy (" + proxy + ") looks the name up on this machine and answers 502 for it, so "
                    + "UnityWebRequest only says it could not get through (result " + got.Result + "); a phone looks the name up "
                    + "itself: RESULT_CANT_RESOLVE. Run without the proxy to see that");
            }
            NoAnswer(got, UnityHttp.RESULT_CANT_RESOLVE, "the name not found");
        }

        /// <summary>
        /// The name of the environment variable whose proxy libcurl (UnityWebRequest on this machine) sends an https://
        /// call to `host` through, null when it goes direct: https_proxy / HTTPS_PROXY, else all_proxy / ALL_PROXY, unless
        /// no_proxy / NO_PROXY names the host, a domain it is in, or "*".
        /// </summary>
        static string HttpsProxyFor(string host)
        {
            string noProxy = Environment.GetEnvironmentVariable("no_proxy") ?? Environment.GetEnvironmentVariable("NO_PROXY") ?? "";
            foreach (string entry in noProxy.Split(','))
            {
                string e = entry.Trim().ToLowerInvariant();
                if (e == "*")
                    return null;
                e = e.TrimStart('*').TrimStart('.');
                if (e.Length > 0 && (host == e || host.EndsWith("." + e, StringComparison.Ordinal)))
                    return null;
            }
            foreach (string name in new[] { "https_proxy", "HTTPS_PROXY", "all_proxy", "ALL_PROXY" })
            {
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)))
                    return name;
            }
            return null;
        }

        /// <summary>A server that speaks no TLS on an https:// URL: RESULT_TLS_HANDSHAKE_ERROR (5).</summary>
        [UnityTest]
        public IEnumerator AFailedHandshakeIsTls()
        {
            HttpResp got = null;
            http.Send(new HttpReq { Url = "https://127.0.0.1:" + server.Port + "/v1/status" }, r => got = r);
            yield return Frames(http, () => got != null, 10.0);
            NoAnswer(got, UnityHttp.RESULT_TLS_HANDSHAKE_ERROR, "TLS handshake");
        }

        /// <summary>The server reads the request and closes the connection: RESULT_CONNECTION_ERROR (4).</summary>
        [UnityTest]
        public IEnumerator AClosedConnectionIsAConnectionError()
        {
            server.Do(LocalHttpServer.Mode.Close);
            HttpResp got = null;
            http.Send(new HttpReq { Url = server.Url + "/v1/status" }, r => got = r);
            yield return Frames(http, () => got != null, 10.0);
            NoAnswer(got, UnityHttp.RESULT_CONNECTION_ERROR, "closed without an answer");
        }

        /// <summary>
        /// The time limit (HttpReq.TimeoutS: server_api.gd HTTP_TIMEOUT_S, 8 s) counts the frames' time Process is
        /// given, as Godot's HTTPRequest timer counts its frames: past it the call is dropped, RESULT_TIMEOUT (13).
        /// </summary>
        [UnityTest]
        public IEnumerator TheTimeLimitCountsTheFramesTime()
        {
            server.Do(LocalHttpServer.Mode.Silent);
            HttpResp got = null;
            int calls = 0;
            http.Send(new HttpReq { Url = server.Url + "/v1/status", TimeoutS = ServerConfig.HttpTimeoutS }, r =>
            {
                got = r;
                calls++;
            });
            var watch = Stopwatch.StartNew();
            while (server.Requests.Count == 0 && watch.Elapsed.TotalSeconds < 10.0)
            {
                http.Process(0.0);
                yield return null;
            }
            Assert.That(server.Requests.Count, Is.EqualTo(1), "the request went out");
            http.Process(7.9);
            Assert.That(got, Is.Null, "7.9 s: still waiting");
            Assert.That(http.Pending, Is.EqualTo(1));
            http.Process(0.2);
            NoAnswer(got, UnityHttp.RESULT_TIMEOUT, "8 s without an answer");
            Assert.That(http.Pending, Is.EqualTo(0), "the call is gone");
            http.Process(1.0);
            Assert.That(calls, Is.EqualTo(1), "done once");
        }

        /// <summary>
        /// Should frames stop coming (Process not called), UnityWebRequest's own time limit ends the call a second
        /// after the call's: also RESULT_TIMEOUT.
        /// </summary>
        [UnityTest]
        public IEnumerator UnitysOwnTimeLimitIsATimeOutToo()
        {
            server.Do(LocalHttpServer.Mode.Silent);
            HttpResp got = null;
            http.Send(new HttpReq { Url = server.Url + "/v1/status", TimeoutS = 0.5 }, r => got = r);
            var watch = Stopwatch.StartNew();
            while (got == null && watch.Elapsed.TotalSeconds < 8.0)
            {
                http.Process(0.0);   // (no frame time: only UnityWebRequest's own limit can end it)
                yield return null;
            }
            NoAnswer(got, UnityHttp.RESULT_TIMEOUT, "UnityWebRequest's time limit");
            Assert.That(watch.Elapsed.TotalSeconds, Is.GreaterThan(1.0), "its limit is a second after the call's");
        }

        /// <summary>
        /// The answer reaches done only from Process, once, on the thread that runs it (the main thread), never from
        /// inside Send: not even a call that cannot start (a URL that is not http:// or https://: Godot's request()
        /// fails and server_api.gd answers with call_deferred), which ends RESULT_CANT_CONNECT at the next Process.
        /// </summary>
        [UnityTest]
        public IEnumerator AnswersComeOnlyFromProcess()
        {
            server.Answer(200, "{\"ok\":true}");
            int calls = 0;
            int thread = -1;
            http.Send(new HttpReq { Url = server.Url + "/v1/status" }, r =>
            {
                calls++;
                thread = Thread.CurrentThread.ManagedThreadId;
            });
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < 1.0)
                yield return null;   // (the answer is in long before: no Process, no done)
            Assert.That(server.Requests.Count, Is.EqualTo(1));
            Assert.That(calls, Is.EqualTo(0), "nothing without Process");
            http.Process(0.0);
            Assert.That(calls, Is.EqualTo(1), "Process hands the answer over");
            Assert.That(thread, Is.EqualTo(Thread.CurrentThread.ManagedThreadId), "on the thread that runs Process");
            http.Process(0.0);
            Assert.That(calls, Is.EqualTo(1), "once");

            foreach (string url in new[] { "ftp://127.0.0.1/v1/status", "file:///etc/hosts", "127.0.0.1/v1/status", "", null })
            {
                HttpResp got = null;
                http.Send(new HttpReq { Url = url }, r => got = r);
                Assert.That(got, Is.Null, "never from inside Send: " + url);
                http.Process(0.0);
                NoAnswer(got, UnityHttp.RESULT_CANT_CONNECT, "a call that cannot start: " + url);
            }
            Assert.That(server.Requests.Count, Is.EqualTo(1), "nothing else went out");
        }

        /// <summary>
        /// A call sent from a done (ServerApi sends the next call from the answer of the last) waits for the next
        /// Process: this one's frame time is not counted against it.
        /// </summary>
        [UnityTest]
        public IEnumerator ACallSentFromADoneWaitsForTheNextProcess()
        {
            server.Answer(200, "{\"ok\":true}");
            HttpResp first = null;
            HttpResp second = null;
            http.Send(new HttpReq { Url = server.Url + "/v1/status" }, r =>
            {
                first = r;
                http.Send(new HttpReq { Url = server.Url + "/v1/lobby", TimeoutS = 0.5 }, r2 => second = r2);
            });
            var watch = Stopwatch.StartNew();
            while (server.Requests.Count == 0 && watch.Elapsed.TotalSeconds < 10.0)
                yield return null;
            watch.Restart();
            while (watch.Elapsed.TotalSeconds < 0.5)
                yield return null;   // (the first answer is in)
            http.Process(1.0);
            Assert.That(first, Is.Not.Null, "the first answer");
            Assert.That(second, Is.Null, "the second call is not timed out by the frame it was sent in");
            Assert.That(http.Pending, Is.EqualTo(1));
            yield return Frames(http, () => second != null, 10.0);
            Assert.That(second != null && second.Result == 0 && second.Code == 200, Is.True, "and it is answered");
        }

        /// <summary>AbortAll drops every call out, with no done (as freeing Godot's HTTPRequest nodes).</summary>
        [UnityTest]
        public IEnumerator AbortAllDropsTheCallsWithoutAnswers()
        {
            server.Do(LocalHttpServer.Mode.Silent);
            int calls = 0;
            http.Send(new HttpReq { Url = server.Url + "/v1/status" }, r => calls++);
            http.Send(new HttpReq { Url = "ftp://x/" }, r => calls++);
            var watch = Stopwatch.StartNew();
            while (server.Requests.Count == 0 && watch.Elapsed.TotalSeconds < 10.0)
                yield return null;
            Assert.That(http.Pending, Is.EqualTo(2));
            http.AbortAll();
            Assert.That(http.Pending, Is.EqualTo(0));
            http.Process(100.0);
            Assert.That(calls, Is.EqualTo(0), "no done");
        }

        /// <summary>UnityWebRequest's result and error text as Godot's HTTPRequest.Result.</summary>
        [Test]
        public void UnitysErrorsAreGodotsResults()
        {
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.Success, null), Is.EqualTo(0));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ProtocolError, "HTTP/1.1 503 Service Unavailable"), Is.EqualTo(0));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Request timeout"), Is.EqualTo(13));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Cannot resolve destination host"), Is.EqualTo(3));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Cannot resolve proxy"), Is.EqualTo(3));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Cannot connect to destination host"), Is.EqualTo(2));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Unable to complete SSL connection"), Is.EqualTo(5));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Destination host has an erroneous SSL certificate"), Is.EqualTo(5));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "SSL CA certificate error"), Is.EqualTo(5));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Redirect limit exceeded"), Is.EqualTo(12));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Received no data in response"), Is.EqualTo(4));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, "Failed to receive data"), Is.EqualTo(4));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.ConnectionError, null), Is.EqualTo(4));
            Assert.That(UnityHttp.ResultOf(UnityWebRequest.Result.DataProcessingError, "Data Processing Error, see Download Handler error"), Is.EqualTo(8));
            Assert.That(UnityHttp.MAX_REDIRECTS, Is.EqualTo(8), "HTTPRequest.max_redirects' default");
        }
    }
}
