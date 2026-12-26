using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// ServerApi's request machine beyond tests/server_unit.gd's own functions (those are ServerUnitTests'):
    /// ServerConfig.LiveWrites (PLAN 2.6: no dev build makes an account or moves a coin on the live server),
    /// request_signed and drop_queued (DeviceRestore's: restore_unit.gd tests them through it), the transport's
    /// result codes, 403 "server_full" (ui3_unit.gd's _server_full) and a request the machine sends against Godot's
    /// own (Goldens/Server/signing.json).
    /// </summary>
    [Category("Golden")]
    public class ServerQueueTests
    {
        static List<string> Said(List<ServerReply> replies)
        {
            var list = new List<string>();
            foreach (ServerReply r in replies)
                list.Add((r.Ok ? "ok " : "no ") + r.Err);
            return list;
        }

        /// While ServerConfig.LiveWrites is false (every dev and test build) nothing but GET /v1/status reaches the
        /// live server: hello (it would make an account), every other POST, the restore look-up (unsigned), a call
        /// signed beforehand (request_signed) and the signed GETs are answered "net" at once, never sent. (Only a
        /// player build talks to the live server by itself; this run, which would talk to ServerConfig.DeadUrl, names
        /// it in LW_SERVER_URL on purpose: FakeHttp sends nothing anywhere.)
        [Test]
        public void NoPostLeavesWhileLiveWritesIsOff()
        {
            Assert.That(ServerConfig.LiveWrites, Is.False, "dev builds: ServerConfig.LiveWrites stays false (PLAN 2.6)");
            using (new ServerUrlEnv(ServerApi.BASE_URL))
            {
                Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerApi.BASE_URL), "the live server, as a player build has it");
                var http = new FakeHttp { Hold = true };
                var log = new TestLog();
                var api = new ServerApi(http, new TestClock(), null, null, log) { Cloud = new TestCloud() };
                var got = new List<ServerReply>();
                api.Request("POST", ServerApi.HELLO_PATH, null, got.Add);
                api.Request("POST", "/v1/buy", new GDict(), got.Add);
                api.Request("POST", "/v1/withdraw", null, got.Add, true);
                api.Request("POST", ServerApi.RESTORE_FIND_PATH, null, got.Add);
                api.RequestSigned("/v1/restore/forget", new[] { "X-WA-Id: a", "X-WA-Ts: 1", "X-WA-Sig: b" }, got.Add);
                api.Request("GET", "/v1/me", null, got.Add);
                api.Request("GET", "/v1/lobby?since=0", null, got.Add);
                Assert.That(http.Sent, Is.Empty, "no call but GET /v1/status leaves for the live server");
                Assert.That(Said(got), Is.EqualTo(new[] { "no net", "no net", "no net", "no net", "no net", "no net", "no net" }),
                    "each answered \"net\" at once (as with no network: the game plays on without the server)");
                Assert.That(log.Lines.Count, Is.EqualTo(1), "one log line says why (" + string.Join(" | ", log.Lines) + ")");
                Assert.That(log.Lines[0], Does.StartWith("[LoneWolf] server: "));
                api.Request("GET", ServerApi.STATUS_PATH, null, got.Add);
                Assert.That(http.Sent.Count, Is.EqualTo(1), "GET /v1/status still goes (the runtime settings: read only)");
                Assert.That(http.Sent[0].Method == "GET" && http.Sent[0].Url == ServerApi.BASE_URL + ServerApi.STATUS_PATH
                    && http.Sent[0].Headers.Length == 0 && http.Sent[0].Body == "", Is.True, "GET /v1/status: unsigned, no body");
            }
        }

        /// Cloudflare's daily request cap (the free plan's 100,000 a day for every Worker together) answers with its own
        /// Error 1027 page until 00:00 UTC, never the server's JSON. Godot reads it as no answer ("net"); this game
        /// answers the call DAY_CAP_ERR, so its screens say the servers are busy until 05:30 IST and not that the
        /// phone has no internet. Any other page that is not the server's JSON is still "net", and the next answer of
        /// the server's own ends DayCapped.
        [Test]
        public void CloudflaresDailyCapPageIsServersBusyNotNoInternet()
        {
            using (new ServerUrlEnv("http://127.0.0.1:47868"))
            {
                var http = new FakeHttp();
                var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
                api.SetCfg(ServerApi.DefaultCfg());                // (its settings came earlier this run: the money parts show)
                var got = new List<ServerReply>();
                http.Answer(429, "error code: 1027");
                api.Request("GET", ServerApi.STATUS_PATH, null, got.Add);
                http.Answer(429, "<!DOCTYPE html><html><head><title>Error 1027</title></head><body><h1>"
                    + "<span class=\"cf-error-type\">Error</span> <span class=\"cf-error-code\">1027</span></h1></body></html>");
                api.Request("GET", "/v1/me", null, got.Add);
                Assert.That(api.DayCapped, Is.True);
                Assert.That(api.NoAnswerText(), Is.EqualTo("SERVERS BUSY UNTIL 05:30 IST"));
                Assert.That(CoinsTexts.OfflineNote(api), Is.EqualTo(
                    "SERVERS BUSY UNTIL 05:30 IST: YOUR COINS AND DIAMONDS ARE KEPT ON THE GAME'S SERVER AND SHOW AGAIN ONCE IT ANSWERS"));
                http.Answer(502, "<html><body>Bad gateway</body></html>");
                api.Request("GET", ServerApi.STATUS_PATH, null, got.Add);
                Assert.That(api.DayCapped, Is.False, "another page: no answer, as Godot reads it");
                Assert.That(api.NoAnswerText(), Is.EqualTo(ServerApi.NO_ANSWER));
                http.Answer(429, "error code: 1027");
                api.RequestSigned("/v1/restore/forget", new[] { "X-WA-Id: a", "X-WA-Ts: 1", "X-WA-Sig: b" }, got.Add);
                http.Answer(200, new GDict { ["ok"] = true, ["now"] = 5L });
                api.Request("GET", ServerApi.STATUS_PATH, null, got.Add);
                Assert.That(Said(got), Is.EqualTo(new[] { "no daycap", "no daycap", "no net", "no daycap", "ok " }));
                Assert.That(got[0].Code, Is.EqualTo(429), "the page's own status stays the reply's");
                Assert.That(api.DayCapped, Is.False, "the server answers again");
            }
            Assert.That(ServerApi.ErrText(ServerApi.DAY_CAP_ERR), Is.EqualTo("SERVERS BUSY UNTIL 05:30 IST"));
            Assert.That(ServerApi.ErrText("net"), Is.EqualTo("SERVER NOT REACHABLE"));
            Assert.That(ServerApi.BuyErrText(ServerApi.DAY_CAP_ERR), Is.EqualTo("SERVERS BUSY UNTIL 05:30 IST"));
            foreach (string page in new[] { "error code: 1027", "Error 1027", "ERROR CODE:1027", "<span class=\"cf-error-code\">1027</span>" })
                Assert.That(ServerApi.IsDayCapPage(page), Is.True, page);
            foreach (string page in new[] { "", null, "error code: 1015", "error code: 10270", "1027", "{\"err\":\"1027\"}x" })
                Assert.That(ServerApi.IsDayCapPage(page), Is.False, page ?? "null");
        }

        /// A test server (LW_SERVER_URL: the mock or wrangler dev --local on this machine, a reserved test name) gets
        /// every call, the POSTs too; the live server's own URL never counts as one.
        [Test]
        public void ATestServerGetsEveryCall()
        {
            foreach (string url in new[] { "http://127.0.0.1:47841", "http://localhost:8787/", "https://x.test/api/", "http://[::1]:8787" })
            {
                using (new ServerUrlEnv(url))
                {
                    var http = new FakeHttp { Hold = true };
                    var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
                    api.Request("POST", "/v1/buy", null);
                    Assert.That(http.Sent.Count == 1 && http.Sent[0].Method == "POST" && http.Sent[0].Url == ServerApi.BaseUrl() + "/v1/buy", Is.True,
                        "a POST reaches the test server " + url);
                }
            }
            Assert.That(ServerConfig.IsTestServer(ServerApi.BASE_URL), Is.False, "the live server is never a test server");
            foreach (string url in new[] { "https://wa-api.wolfarena.workers.dev/", "http://wa-api.wolfarena.workers.dev", "https://LOCALHOST",
                "https://127.0.0.1.example.com", "https://localhost@wa-api.wolfarena.workers.dev", "https://x.test.wolfarena.workers.dev",
                "https://wa-api.wolfarena.workers.dev\\.test", "https://wa-api.wolfarena.workers.dev%2f.test", "https://x.Test",
                "ftp://127.0.0.1", "127.0.0.1:8787", "https://127.0.0.1:80a", "https://[::1", "https://[::1]x", "", null })
                Assert.That(ServerConfig.IsTestServer(url), Is.False, "not a test server: " + (url ?? "null"));
            Assert.That(ServerConfig.MaySend("GET", ServerApi.STATUS_PATH, ServerApi.BASE_URL) && !ServerConfig.MaySend("POST", ServerApi.STATUS_PATH, ServerApi.BASE_URL)
                && !ServerConfig.MaySend("GET", ServerApi.STATUS_PATH + "?x=1", ServerApi.BASE_URL) && ServerConfig.MaySend("POST", "/v1/hello", "http://127.0.0.1:47841"),
                Is.True, "the live server: GET /v1/status only");
        }

        // ------------------------------------------------------------------ the dead port (the owner's rule: local
        // tests never touch the live servers)

        /// (a) This run is not a player build (dotnet; the Unity Editor and the goldens app alike): without LW_SERVER_URL its
        /// server is ServerConfig.DeadUrl, the discard port of this machine, never BASE_URL. The port counts as a test server, so
        /// every call goes there and, with nothing listening (FakeHttp without an answer: CANT_CONNECT), ends as with no
        /// internet ("net"); none goes to the live server.
        [Test]
        public void WithoutLwServerUrlTheCallsGoToTheDeadPortNeverTheLiveServer()
        {
            Assert.That(ServerConfig.PlayerBuild, Is.False, "dotnet, as the Unity Editor and the goldens app, is no player build");
            Assert.That(ServerConfig.DeadUrl, Is.EqualTo("http://127.0.0.1:9"), "the discard port of this machine");
            Assert.That(ServerConfig.BaseUrlFrom("", false) == ServerConfig.DeadUrl && ServerConfig.BaseUrlFrom(null, false) == ServerConfig.DeadUrl,
                Is.True, "the seam: no variable outside a player build");
            using (new ServerUrlEnv(null))
            {
                Assert.That(ServerConfig.EnvUrl(), Is.EqualTo(""), "no LW_SERVER_URL");
                Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerConfig.DeadUrl));
                Assert.That(ServerConfig.IsTestServer(ServerApi.BaseUrl()), Is.True, "this machine: every call may go there");
                var http = new FakeHttp();
                var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
                var got = new List<ServerReply>();
                api.Request("POST", ServerApi.HELLO_PATH, null, got.Add);
                api.Request("POST", "/v1/buy", new GDict(), got.Add);
                api.Request("GET", "/v1/me", null, got.Add);
                api.Request("GET", ServerApi.STATUS_PATH, null, got.Add);
                Assert.That(http.Sent.ConvertAll(r => r.Method + " " + r.Url), Is.EqualTo(new[]
                {
                    "POST " + ServerConfig.DeadUrl + ServerApi.HELLO_PATH, "POST " + ServerConfig.DeadUrl + "/v1/buy",
                    "GET " + ServerConfig.DeadUrl + "/v1/me", "GET " + ServerConfig.DeadUrl + ServerApi.STATUS_PATH,
                }), "each call to the dead port");
                Assert.That(http.Sent.TrueForAll(r => !r.Url.StartsWith(ServerApi.BASE_URL, StringComparison.Ordinal)), Is.True, "none to the live server");
                Assert.That(Said(got), Is.EqualTo(new[] { "no net", "no net", "no net", "no net" }), "nothing listens: as with no internet");
            }
        }

        /// (b) LW_SERVER_URL wins outside a player build: a test server on this machine, a reserved test name, or any
        /// server a run names on purpose (the live one too: a person's choice, never a default), without one trailing
        /// "/".
        [Test]
        public void AnLwServerUrlWinsOverTheDeadPort()
        {
            foreach (string[] c in new[]
                     {
                         new[] { "http://127.0.0.1:47841", "http://127.0.0.1:47841" }, new[] { "http://localhost:8787/", "http://localhost:8787" },
                         new[] { "https://x.test/api/", "https://x.test/api" }, new[] { ServerApi.BASE_URL, ServerApi.BASE_URL },
                     })
            {
                Assert.That(ServerConfig.BaseUrlFrom(c[0], false), Is.EqualTo(c[1]), "the seam: LW_SERVER_URL " + c[0]);
                using (new ServerUrlEnv(c[0]))
                {
                    Assert.That(ServerApi.BaseUrl(), Is.EqualTo(c[1]), "LW_SERVER_URL " + c[0]);
                    var http = new FakeHttp { Hold = true };
                    var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
                    api.Request("GET", ServerApi.STATUS_PATH, null);
                    Assert.That(http.Sent.Count == 1 && http.Sent[0].Url == c[1] + ServerApi.STATUS_PATH, Is.True, "asked there: " + c[0]);
                }
            }
        }

        /// (c) A player build (an APK: ServerConfig.PlayerBuild true) talks to BASE_URL whatever the environment says:
        /// it never reads LW_SERVER_URL (EnvUrl), and the seam gives BASE_URL for any value, none, or the dead port's.
        [Test]
        public void APlayerBuildTalksToBaseUrlWhateverTheEnvironmentSays()
        {
            foreach (string env in new[] { "", null, "http://127.0.0.1:47841", "https://x.test/api/", ServerConfig.DeadUrl })
                Assert.That(ServerConfig.BaseUrlFrom(env, true), Is.EqualTo(ServerApi.BASE_URL), "a player build with " + (env ?? "null"));
            Assert.That(ServerConfig.BasePath(ServerConfig.BaseUrlFrom("", true)), Is.EqualTo(""), "its signed paths start at /v1");
        }

        /// (d) The goldens app holds these tests and no game, so it is no player build either and they all run on a phone: its
        /// own build has the define that says so, and it alone. Held to the scripts: ServerConfig reads the define in its two
        /// answers, GoldenBuild gives it a name, and BuildTools hands it to the goldens build. So a phone with the game can be
        /// sent to no other server (Dotnet/WolfArena.PlayerBuild.Tests: the code it runs; ReleaseModeTests: its defines).
        [Test, Category("NotOnThePhone")]   // (it reads the game's own scripts)
        public void OnAPhoneTheGoldensAppAloneMayBeGivenAnotherServer()
        {
            const string define = "WA_GOLDENS";
            var named = new List<string>();
            foreach (var file in ScriptSources.All)
            {
                if (file.Value.Contains(define))
                    named.Add(file.Key);
            }
            Assert.That(named, Is.EqualTo(new[] { "Server/ServerConfig.cs" }), "the game's scripts that name it");
            var asked = new List<string>();
            foreach (Match line in Regex.Matches(ScriptSources.All["Server/ServerConfig.cs"], "#if [^\n]*" + define + "[^\n]*\n[^\n]*"))
                asked.Add(Regex.Replace(line.Value.Trim(), "\\s+", " "));
            Assert.That(asked, Is.EqualTo(new[]
            {
                "#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER || WA_GOLDENS return false;",
                "#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER || WA_GOLDENS return Environment.GetEnvironmentVariable(\"LW_SERVER_URL\") ?? \"\";",
            }), "PlayerBuild and EnvUrl");

            string editor = Path.Combine(Path.GetDirectoryName(Golden.Root()) ?? "", "Assets", "WolfArena", "Scripts", "Editor");
            foreach (string path in Directory.GetFiles(editor, "*.cs", SearchOption.AllDirectories))
            {
                string file = Path.GetFileName(path), code = ScriptSources.Code(File.ReadAllText(path));
                Assert.That(code.Contains(define), Is.EqualTo(file == "GoldenBuild.cs"), file + " names it");
                Assert.That(code.Contains("GoldenBuild.Define"), Is.EqualTo(file == "BuildTools.cs"), file + " uses it");
            }
            string build = ScriptSources.Code(File.ReadAllText(Path.Combine(editor, "BuildTools.cs")));
            Assert.That(Regex.Matches(build, "GoldenBuild\\.Define").Count, Is.EqualTo(1), "one build is given it");
            Assert.That(Regex.IsMatch(build, "if \\(goldens\\)\\s*\\{[^{}]*\\{[^{}]*\\}[^{}]*= GoldenBuild\\.Defines;[^{}]*\\}"), Is.True, "the goldens build");
        }

        /// request_signed and drop_queued (DeviceRestore's DELETE MY DATA): the restore calls waiting are answered
        /// "net" and never sent; a call signed beforehand goes ahead of the calls waiting, with its own headers and
        /// "{}", never signed again; its answer goes to its caller only (a "closed" is the deleted account's).
        [Test]
        public void SignedBeforehandGoesFirstAndRestoreCallsAreDropped()
        {
            using (new ServerUrlEnv("http://127.0.0.1:47841"))
            {
                var http = new FakeHttp { Hold = true };
                var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
                var got = new List<string>();
                Action<ServerReply> said(string what) => r => got.Add(what + " " + (r.Ok ? "ok" : r.Err));
                api.Request("GET", "/v1/me", null, said("me"));                            // (out: its answer comes later)
                api.Request("POST", "/v1/restore/save", new GDict(), said("save"));
                api.Request("POST", ServerApi.RESTORE_FIND_PATH, new GDict(), said("find"));
                api.Request("GET", "/v1/lobby?since=0", null, said("lobby"));
                long signedLast = api.LastTs();
                string[] pre = { "X-WA-Id: 0123456789abcdef0123456789abcdef", "X-WA-Ts: 99", "X-WA-Sig: c2ln" };
                api.RequestSigned("/v1/restore/forget", pre, said("forget"));
                api.DropQueued(new[] { "/v1/restore/find", "/v1/restore/save" });
                Assert.That(got, Is.EqualTo(new[] { "save net", "find net" }), "the restore calls waiting: answered \"net\", never sent");
                Assert.That(http.Sent.Count, Is.EqualTo(1));
                http.Answer(200, Dict("ok", true));
                http.Answer(403, Dict("ok", false, "err", "closed"));
                http.Answer(200, Dict("ok", true, "coins", 3L));
                http.Release();
                Assert.That(got, Is.EqualTo(new[] { "save net", "find net", "me ok", "forget closed", "lobby ok" }), "the forget first, then the calls waiting");
                Assert.That(FakeHttp.PathOf(http.Sent[1]) == "/v1/restore/forget" && http.Sent[1].Method == "POST" && http.Sent[1].Body == "{}", Is.True);
                Assert.That(http.Sent[1].Headers, Is.EqualTo(pre), "sent as it was signed");
                Assert.That(!api.Closed && FakeHttp.PathOf(http.Sent[2]) == "/v1/lobby?since=0" && api.LastTs() == signedLast + 1, Is.True,
                    "its answer changes nothing here; the next call signed after the last one signed here");
            }
        }

        /// The transport's failures (Godot's HTTPRequest results: no network, the name not found, no connection,
        /// TLS, no response, the time out) are no answer: "net". An answer that is not JSON, or whose "ok" is not
        /// true, is not ok (a non-bool "ok" too, and the calls after it go on, as in the players' release-built
        /// Godot; a debug build stops _on_reply there with a script error: ServerApi.OnReply says more); the
        /// server's own error word is said; every answer's "now" sets ServerOffset.
        [Test]
        public void NoAnswerIsNet()
        {
            using (new ServerUrlEnv("http://127.0.0.1:47841"))
            {
                var http = new FakeHttp();
                var clock = new TestClock();
                var api = new ServerApi(http, clock, null, null, new TestLog()) { Cloud = new TestCloud() };
                var got = new List<ServerReply>();
                foreach (int result in new[] { 2, 3, 4, 5, 6, 13 })
                {
                    http.NoAnswerResult = result;
                    api.Request("GET", "/v1/me", null, got.Add);
                }
                Assert.That(got.TrueForAll(r => !r.Ok && r.Err == "net" && r.Code == 0) && got.Count == 6, Is.True, "no answer: \"net\"");
                Assert.That(http.Sent.TrueForAll(r => r.TimeoutS == ServerApi.HTTP_TIMEOUT_S && r.TimeoutS == 8.0), Is.True, "each call: HTTP_TIMEOUT_S");
                got.Clear();
                http.Answer(200, "<html>busy</html>");
                http.Answer(200, Dict("ok", 1L, "now", clock.UnixMs + 5000));
                http.Answer(500, Dict("ok", false, "err", "x"));
                http.Answer(200, Dict("ok", true, "now", clock.UnixMs - 250));
                for (int i = 0; i < 4; i++)
                    api.Request("GET", "/v1/me", null, got.Add);
                Assert.That(!got[0].Ok && got[0].Err == "net" && got[0].Code == 200 && !got[1].Ok && got[1].Err == "net" && got[2].Err == "x" && got[2].Code == 500
                    && got[3].Ok && got[3].Err == "" && api.ServerOffset == -250, Is.True, "not JSON or not ok: not ok; the server's word; its clock");
            }
        }

        /// ui3_unit.gd _server_full, its ServerApi part (its LobbyCoins note: STEP 4): a first hello refused with 403
        /// "server_full" sends nothing signed after it and no hello again this run; DELETE MY DATA (a new key) asks
        /// again.
        [Test]
        public void ServerFull()
        {
            using (new ServerUrlEnv("http://127.0.0.1:47841"))
            {
                var http = new FakeHttp();
                var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new TestCloud() };
                int told = 0;
                api.FullChanged += () => told++;
                http.Answer(403, Dict("ok", false, "err", "server_full"));
                api.Hello();
                Assert.That(api.Full && !api.HelloOk && told == 1 && http.Sent.Count == 1, Is.True, "server full: the first hello refused (403 server_full)");
                var got = new List<ServerReply>();
                api.Request("GET", "/v1/me", null, got.Add);
                api.Hello();
                Assert.That(http.Sent.Count == 1 && got.Count == 1 && !got[0].Ok && got[0].Err == "server_full" && !api.HelloWait, Is.True,
                    "server full: nothing signed sent after it, no hello again");
                api.Request("GET", ServerApi.STATUS_PATH, null);
                Assert.That(http.Sent.Count, Is.EqualTo(2), "the settings still come (unsigned)");
                api.Forget();
                Assert.That(api.Full, Is.False, "server full: a new key asks again");
                http.Answer(200, Dict("ok", true, "coins", 100L, "fresh", false, "recovery", "", "daily", 0L));
                api.Hello();
                Assert.That(http.Sent.Count == 3 && api.HelloOk && !api.Full, Is.True, "server full: ... and its hello is sent");
            }
        }

        /// The request machine sends what Godot's sends: hello on a test server with a path of its own
        /// (Goldens/Server/signing.json, made by Godot's ServerApi: the URL, the body, the headers in their order).
        [Test]
        public void HelloIsSentAsGodotSendsIt()
        {
            Dictionary<string, object> want = null;
            foreach (object c in Golden.List("signing.json", "signed"))
            {
                var e = Golden.Obj(c);
                if (Golden.Str(e["env"]) == "https://x.test/api/" && Golden.Str(e["path"]) == ServerApi.HELLO_PATH)
                    want = e;
            }
            Assert.That(want, Is.Not.Null, "signing.json has hello on https://x.test/api/");
            using (new ServerUrlEnv(Golden.Str(want["env"])))
            {
                var http = new FakeHttp { Hold = true };
                var cloud = new GoldenCloud();
                var api = new ServerApi(http, new TestClock { UnixMs = Golden.Long(want["ts"]) }, null, null, null) { Cloud = cloud };
                api.Request("POST", ServerApi.HELLO_PATH, ServerApi.HelloBodyFor(cloud, "WOLF"));
                var headers = new List<string>();
                foreach (object h in (List<object>)want["headers"])
                    headers.Add(Golden.Str(h));
                Assert.That(http.Sent.Count, Is.EqualTo(1));
                Assert.That(http.Sent[0].Url, Is.EqualTo(Golden.Str(want["base_url"]) + ServerApi.HELLO_PATH));
                Assert.That(http.Sent[0].Body, Is.EqualTo(Golden.Str(want["body"])));
                Assert.That(http.Sent[0].Headers, Is.EqualTo(headers));
            }
        }

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }
    }
}
