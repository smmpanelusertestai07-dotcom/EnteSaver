// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the crash reports' sender (ServerApi.Diag.cs and
// ServerConfig.DiagUrl, DiagTarget, MayDiag): where a report goes in which run, the POST itself (the report's JSON as
// it is, its Content-Type only: no X-WA-* header, nothing of the account's), the answers DiagQueue reads (the code,
// retry_h), and LiveWrites' gate: nothing reaches the live wa-diag from this build, and nothing at all leaves the
// Editor or dotnet without LW_DIAG_URL.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class ServerApiDiagTests
    {
        const string TEST_DIAG = "http://127.0.0.1:47851";

        /// LW_DIAG_URL set for a block, as it was again after it. A player's build never reads it (on a phone the test is
        /// ignored: ServerUrlEnv).
        sealed class DiagUrlEnv : IDisposable
        {
            readonly string was;

            public DiagUrlEnv(string url)
            {
                if (ServerConfig.PlayerBuild && ServerConfig.DiagTargetFrom(url, false) != ServerConfig.DiagTarget())
                    Assert.Ignore("a player's build has no other crash server than the live one: this test needs \"" + url + "\"");
                was = Environment.GetEnvironmentVariable("LW_DIAG_URL");
                Environment.SetEnvironmentVariable("LW_DIAG_URL", string.IsNullOrEmpty(url) ? null : url);
            }

            public void Dispose() => Environment.SetEnvironmentVariable("LW_DIAG_URL", was);
        }

        static ServerApi Api(FakeHttp http, TestLog log) =>
            new ServerApi(http, new TestClock(), null, null, log) { Cloud = new TestCloud(), ShownForTests = () => false };

        /// done's answers as "code/retry_h".
        static Action<long, long> Into(List<string> got) =>
            (code, h) => got.Add(code.ToString(CultureInfo.InvariantCulture) + "/" + h.ToString(CultureInfo.InvariantCulture));

        static DiagReport Report(long atMs) => DiagReport.ForException("NullReferenceException: Object reference not set",
            "WolfArena.Game.Arena.NextRound () (at Assets/WolfArena/Scripts/Game/Arena.cs:10)", new[] { "+1.0s I round 2" },
            new DiagDevice { Ver = "1.15.0", Code = 33, Os = "Android 13", Api = 33, Model = "SM-A145F", Gfx = "Vulkan", Mem = 3800, Scene = "Arena" },
            atMs, null);

        /// The Unity Editor and dotnet send crash reports only to LW_DIAG_URL; without it nowhere: DiagTarget is "",
        /// DiagReady false, and a SendDiag sends nothing and is answered 0 (as no network) at the next Process; the log
        /// says why once.
        [Test]
        public void WithoutLwDiagUrlTheEditorAndDotnetSendNothing()
        {
            using (new DiagUrlEnv(null))
            {
                Assert.That(ServerConfig.DiagTarget(), Is.EqualTo(""), "no LW_DIAG_URL: no crash server, never the live one");
                var http = new FakeHttp();
                var log = new TestLog();
                ServerApi api = Api(http, log);
                Assert.That(api.DiagReady, Is.False);
                var got = new List<string>();
                api.SendDiag("{\"v\":1}", Into(got));
                api.SendDiag("{\"v\":1}", Into(got));
                Assert.That(got, Is.Empty, "answered later, as a request that could not start");
                api.Process(0.0);
                Assert.That(http.Sent, Is.Empty, "nothing sent");
                Assert.That(got, Is.EqualTo(new[] { "0/0", "0/0" }));
                Assert.That(log.Lines.Count, Is.EqualTo(1), string.Join(" | ", log.Lines));
                Assert.That(log.Lines[0], Does.StartWith("[LoneWolf] crash reports: "));
            }
        }

        /// While ServerConfig.LiveWrites is false (every build until the switch-over's release) nothing goes to the live
        /// wa-diag, not even when LW_DIAG_URL names it; a player build's target is DiagUrl whatever the environment says.
        [Test]
        public void TheLiveCrashServerGetsNothingWhileLiveWritesIsOff()
        {
            Assert.That(ServerConfig.LiveWrites, Is.False, "dev builds: ServerConfig.LiveWrites stays false (PLAN 2.6)");
            Assert.That(ServerConfig.DiagUrl, Is.EqualTo("https://wa-diag.wolfarena.workers.dev"));
            Assert.That(ServerConfig.DiagPath, Is.EqualTo("/v1/diag"));
            Assert.That(ServerConfig.DiagTargetFrom("", true), Is.EqualTo(ServerConfig.DiagUrl), "a player build: the live wa-diag");
            Assert.That(ServerConfig.DiagTargetFrom(TEST_DIAG, true), Is.EqualTo(ServerConfig.DiagUrl), "a player build never reads LW_DIAG_URL");
            Assert.That(ServerConfig.DiagTargetFrom("", false), Is.EqualTo(""), "the Editor or dotnet without LW_DIAG_URL: nowhere");
            Assert.That(ServerConfig.DiagTargetFrom(null, false), Is.EqualTo(""));
            Assert.That(ServerConfig.DiagTargetFrom(TEST_DIAG + "/", false), Is.EqualTo(TEST_DIAG), "one trailing / dropped");
            Assert.That(ServerConfig.MayDiag(ServerConfig.DiagUrl), Is.False, "the live wa-diag: not while LiveWrites is off");
            Assert.That(ServerConfig.MayDiag(ServerConfig.DiagUrl + "/"), Is.False);
            Assert.That(ServerConfig.MayDiag(""), Is.False);
            Assert.That(ServerConfig.MayDiag(null), Is.False);
            Assert.That(ServerConfig.MayDiag(TEST_DIAG), Is.True, "a test server gets reports always");
            Assert.That(ServerConfig.MayDiag("https://diag.test"), Is.True);
            foreach (string url in new[] { ServerConfig.DiagUrl, "http://wa-diag.wolfarena.workers.dev", "https://wa-diag.example.com" })
            {
                using (new DiagUrlEnv(url))
                {
                    var http = new FakeHttp();
                    ServerApi api = Api(http, new TestLog());
                    Assert.That(api.DiagReady, Is.False, url);
                    var got = new List<string>();
                    api.SendDiag("{\"v\":1}", Into(got));
                    api.Process(0.0);
                    Assert.That(http.Sent, Is.Empty, "nothing sent to " + url);
                    Assert.That(got, Is.EqualTo(new[] { "0/0" }));
                }
            }
        }

        /// A test server (LW_DIAG_URL) gets the report: one POST to its /v1/diag, the JSON exactly as given, the
        /// Content-Type alone (unsigned: no X-WA-Id, X-WA-Ts or X-WA-Sig), the calls' time limit.
        [Test]
        public void ATestServerGetsTheReportUnsigned()
        {
            using (new DiagUrlEnv(TEST_DIAG + "/"))
            {
                Assert.That(ServerConfig.DiagTarget(), Is.EqualTo(TEST_DIAG));
                var http = new FakeHttp();
                http.Answer(200, new GDict { ["ok"] = true, ["kept"] = true });
                ServerApi api = Api(http, new TestLog());
                Assert.That(api.DiagReady, Is.True);
                string json = Report(1765778400000).ToJson();
                var got = new List<string>();
                api.SendDiag(json, Into(got));
                Assert.That(http.Sent.Count, Is.EqualTo(1));
                HttpReq req = http.Sent[0];
                Assert.That(req.Method, Is.EqualTo("POST"));
                Assert.That(req.Url, Is.EqualTo(TEST_DIAG + "/v1/diag"));
                Assert.That(req.Body, Is.EqualTo(json), "the report as it is");
                Assert.That(req.Headers, Is.EqualTo(new[] { "Content-Type: application/json" }), "no X-WA-* header: unsigned");
                Assert.That(req.TimeoutS, Is.EqualTo(ServerApi.HTTP_TIMEOUT_S));
                Assert.That(got, Is.EqualTo(new[] { "200/0" }));
            }
        }

        /// The answers as DiagQueue reads them: the HTTP code (0 when nothing answered) and retry_h, a whole number of
        /// hours from 1 to 1000 (wa-diag's 503s and 500s say 24), else 0.
        [Test]
        public void TheAnswersCodeAndRetryH()
        {
            using (new DiagUrlEnv(TEST_DIAG))
            {
                var http = new FakeHttp();
                http.Answer(400, new GDict { ["ok"] = false, ["err"] = "bad" });
                http.Answer(413, new GDict { ["ok"] = false, ["err"] = "big" });
                http.Answer(503, new GDict { ["ok"] = false, ["err"] = "busy", ["retry_h"] = 24 });
                http.Answer(500, new GDict { ["ok"] = false, ["err"] = "server", ["retry_h"] = 24 });
                http.Answer(404, "not found");
                http.Answer(503, new GDict { ["ok"] = false, ["retry_h"] = "24" });
                http.Answer(503, new GDict { ["ok"] = false, ["retry_h"] = 1.5 });
                http.Answer(503, new GDict { ["ok"] = false, ["retry_h"] = -3 });
                http.Answer(503, new GDict { ["ok"] = false, ["retry_h"] = 100000 });
                http.Answer(503, "{\"retry_h\":");
                ServerApi api = Api(http, new TestLog());
                var got = new List<string>();
                for (int i = 0; i < 11; i++)
                    api.SendDiag("{}", Into(got));
                Assert.That(got, Is.EqualTo(new[] { "400/0", "413/0", "503/24", "500/24", "404/0", "503/0", "503/0", "503/0", "503/0",
                    "503/0", "0/0" }), "the last: no answer (no network)");
            }
            Assert.That(ServerApi.DiagRetryH("{\"retry_h\":1}"), Is.EqualTo(1));
            Assert.That(ServerApi.DiagRetryH("{\"retry_h\":1000}"), Is.EqualTo(1000));
            Assert.That(ServerApi.DiagRetryH("[24]"), Is.EqualTo(0));
            Assert.That(ServerApi.DiagRetryH(""), Is.EqualTo(0));
            Assert.That(ServerApi.DiagRetryH(null), Is.EqualTo(0));
        }

        /// A report does not go through the account's queue: it leaves while a call of the queue waits for its answer,
        /// and its answer touches nothing of the account's (a "now" in it does not move ServerOffset).
        [Test]
        public void AReportIsNotOneOfTheQueuesCalls()
        {
            using (new ServerUrlEnv("http://127.0.0.1:47841"))
            using (new DiagUrlEnv(TEST_DIAG))
            {
                var http = new FakeHttp { Hold = true };
                ServerApi api = Api(http, new TestLog());
                api.Request("POST", "/v1/buy", new GDict());
                Assert.That(api.Busy, Is.True, "a call of the queue waits for its answer");
                long offset = api.ServerOffset;
                var got = new List<string>();
                api.SendDiag("{}", Into(got));
                Assert.That(http.Sent.Count, Is.EqualTo(2), "the report left at once");
                Assert.That(http.Sent[1].Url, Is.EqualTo(TEST_DIAG + "/v1/diag"));
                http.Hold = false;
                var held = new List<Action<HttpResp>>(http.Held);
                http.Held.Clear();
                held[1](new HttpResp { Result = 0, Code = 200, Body = GStr.Utf8("{\"ok\":true,\"now\":1,\"retry_h\":5}") });
                Assert.That(got, Is.EqualTo(new[] { "200/5" }));
                Assert.That(api.ServerOffset, Is.EqualTo(offset), "the crash server's answer is not the game server's clock");
                Assert.That(api.Busy, Is.True, "the queue's call still waits");
            }
        }

        /// The whole way: CrashLog's queue flushed through ServerApi to a test server: the queued file is the POST's
        /// body, and a 200 deletes it.
        [Test]
        public void AQueuedReportReachesATestServerAndIsDeletedAfterA200()
        {
            using (new DiagUrlEnv(TEST_DIAG))
            {
                var files = new MemoryFiles();
                long now = 1765778400000;
                var queue = new DiagQueue(files, () => now);
                DiagReport r = Report(now);
                Assert.That(queue.Add(r), Is.EqualTo(DiagQueue.QUEUED));
                string file = queue.Files()[0];
                string text = files.Text(file);
                var http = new FakeHttp();
                http.Answer(200, new GDict { ["ok"] = true, ["kept"] = true });
                ServerApi api = Api(http, new TestLog());
                Assert.That(queue.Flush(api), Is.True);
                Assert.That(http.Sent.Count, Is.EqualTo(1));
                Assert.That(http.Sent[0].Body, Is.EqualTo(text));
                Assert.That(queue.Files(), Is.Empty, "200: the file deleted");
                Assert.That(queue.Sending, Is.False);
            }
        }
    }
}
