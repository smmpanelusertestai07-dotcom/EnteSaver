using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using NUnit.Framework;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.Net.Tests
{
    /// <summary>
    /// The live server, read only (PLAN 2.6: GET /v1/status is the one live call a dev build makes; it is unsigned and
    /// changes nothing there): UnityHttp brings its answer, and ServerApi.FetchConfig reads it as server_api.gd
    /// fetch_config does (the runtime settings cleaned by clean_cfg).
    /// ONLY WITH LW_LIVE_STATUS=1 (the integrator's D1 of 10 Dec, the owner's rule: local tests never touch the live
    /// server). Without it the [SetUp] skips every test here ("live status check: set LW_LIVE_STATUS=1 to run it")
    /// before it makes a transport or changes anything, and the transport sends nothing either (Watched checks it
    /// again): LiveStatusGateTests proves both. No gate, script or agent sets it; a person who wants this check sets
    /// it for one run of these tests, where the internet is.
    /// Every request these tests make goes through Watched, which fails the test on anything but GET /v1/status. A
    /// machine that cannot reach the server (no network) makes them inconclusive, with the reason; an answer that does
    /// not read is a failure.
    /// </summary>
    public class LiveStatusTests
    {
        /// <summary>The environment variable that lets these tests reach the live server: "1", and nothing else.</summary>
        public const string LIVE_ENV = "LW_LIVE_STATUS";

        /// <summary>Why each test here is skipped without it (the [SetUp]'s Assert.Ignore).</summary>
        public const string SKIP_LINE = "live status check: set LW_LIVE_STATUS=1 to run it";

        /// <summary>Whether a value of LW_LIVE_STATUS lets these tests reach the live server: "1" exactly.</summary>
        public static bool Opens(string value) => value == "1";

        /// <summary>The guard: skips the running test (Assert.Ignore with SKIP_LINE) unless LW_LIVE_STATUS is "1".</summary>
        public static void Gate()
        {
            if (!Opens(Environment.GetEnvironmentVariable(LIVE_ENV)))
                Assert.Ignore(SKIP_LINE);
        }

        /// <summary>
        /// The transport these tests send through: `inner` (UnityHttp; LiveStatusGateTests gives one that sends nothing),
        /// refusing anything but GET /v1/status, and anything at all without LW_LIVE_STATUS=1 (the guard a second time,
        /// where a request would leave).
        /// </summary>
        internal sealed class Watched : IHttp
        {
            readonly IHttp inner;
            public readonly List<HttpReq> Sent = new List<HttpReq>();

            public Watched(IHttp inner) => this.inner = inner;

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                Gate();
                Sent.Add(req);
                Assert.That(req.Method == "GET" && req.Url == ServerConfig.BaseUrl + ServerConfig.StatusPath, Is.True,
                    "only GET /v1/status may go to the live server: " + req.Method + " " + req.Url);
                inner.Send(req, done);
            }

            public void Process(double delta) => (inner as UnityHttp)?.Process(delta);

            public void AbortAll() => (inner as UnityHttp)?.AbortAll();
        }

        /// <summary>
        /// Makes the transport under Watched: UnityHttp, the network. LiveStatusGateTests puts one here that keeps what it
        /// is given and sends nothing, to run these tests as the runner does without the variable.
        /// </summary>
        internal Func<IHttp> Network = () => new UnityHttp();

        sealed class Clock : IClock
        {
            readonly Stopwatch watch = Stopwatch.StartNew();
            public long TicksMs => watch.ElapsedMilliseconds;
            public long TicksUs => watch.ElapsedTicks * 1000000L / Stopwatch.Frequency;
            public double UnixTime => UnixMs / 1000.0;
            public long UnixMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        sealed class Lines : ILog
        {
            public readonly List<string> All = new List<string>();
            public void Print(string line) => All.Add(line);
            public void Warn(string line) => All.Add("WARNING: " + line);
            public void Error(string line) => All.Add("ERROR: " + line);
        }

        Watched http;
        string wasUrl;

        [SetUp]
        public void Begin()
        {
            Gate();                         // (first: without LW_LIVE_STATUS=1 nothing below runs, nor any test here)
            http = new Watched(Network());
            wasUrl = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            // (the live server, named, whatever this machine sets: without LW_SERVER_URL the Editor's is
            // ServerConfig.DeadUrl)
            Environment.SetEnvironmentVariable("LW_SERVER_URL", ServerConfig.BaseUrl);
        }

        [TearDown]
        public void End()
        {
            if (http == null)
                return;                     // (skipped by the [SetUp]: nothing was made or changed)
            http.AbortAll();
            http = null;
            Environment.SetEnvironmentVariable("LW_SERVER_URL", wasUrl);
        }

        static IEnumerator Frames(Watched http, Func<bool> done, double limitS)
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

        /// <summary>Nothing answered (no network here): inconclusive, with why; an answer must be a 200.</summary>
        static void Reached(bool answered, int code, string why)
        {
            if (!answered)
                Assert.Inconclusive("the live server could not be reached from this machine (" + why
                    + "): nothing to check here; run it where the internet is");
            Assert.That(code, Is.EqualTo(200), "GET /v1/status answers 200");
        }

        /// <summary>
        /// GET /v1/status over UnityWebRequest, as the phone sends it (no header, no body, HTTP_TIMEOUT_S): 200 and the
        /// server's JSON (accounts.js status: ok, v, test_mode, fees, cfg; http.js: every answer's "now").
        /// </summary>
        [UnityTest]
        public IEnumerator TheLiveStatusComesOverUnityHttp()
        {
            HttpResp got = null;
            http.Send(new HttpReq { Method = "GET", Url = ServerConfig.BaseUrl + ServerConfig.StatusPath, TimeoutS = ServerConfig.HttpTimeoutS }, r => got = r);
            yield return Frames(http, () => got != null, ServerConfig.HttpTimeoutS + 4.0);
            Assert.That(got, Is.Not.Null, "an answer or a result within the time limit");
            Reached(got.Result == UnityHttp.RESULT_SUCCESS, got.Code, "HTTPRequest result " + got.Result);
            string text = new UTF8Encoding(false).GetString(got.Body);
            StringAssert.StartsWith("{", text, "JSON");
            foreach (string part in new[] { "\"ok\":true", "\"cfg\":{", "\"fees\":[", "\"test_mode\":", "\"now\":" })
                StringAssert.Contains(part, text, "the status answer has " + part);
            Assert.That(http.Sent.Count, Is.EqualTo(1));
        }

        /// <summary>
        /// ServerApi.FetchConfig over UnityHttp, as fetch_config runs in the lobby: the answer is ok, its "cfg" is
        /// cleaned (clean_cfg) into Cfg with every setting there, the time of the answer is kept (CfgMs), the server's
        /// clock is taken (ServerOffset), nothing but the one unsigned GET went out.
        /// </summary>
        [UnityTest]
        public IEnumerator TheLiveStatusIsReadAsFetchConfigReadsIt()
        {
            NeedMath();
            var clock = new Clock();
            var log = new Lines();
            var api = new ServerApi(http, clock, null, null, log);
            Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerConfig.BaseUrl), "the live server");
            ServerReply reply = null;
            int changed = 0;
            api.ConfigChanged += () => changed++;
            api.FetchConfig(r => reply = r);
            yield return Frames(http, () => reply != null, ServerConfig.HttpTimeoutS + 4.0);
            Assert.That(reply, Is.Not.Null, "fetch_config's done came");
            Reached(reply.Code != 0, reply.Code, "fetch_config: \"" + reply.Err + "\"");
            Assert.That(reply.Ok, Is.True, "ok: " + reply.Err);
            Assert.That(api.CfgMs, Is.Not.EqualTo(-1L), "the answer's time kept");
            Assert.That(reply.Data.Get("cfg"), Is.InstanceOf<GDict>(), "the answer has cfg");
            GDict cleaned = ServerApi.CleanCfg(reply.Data.Get("cfg"));
            Assert.That(GV.Equal(api.Cfg, cleaned), Is.True, "Cfg is the answer's cfg as clean_cfg cleans it");
            foreach (string key in ServerApi.DefaultCfg().Keys())
                Assert.That(api.Cfg.Has(key), Is.True, "every setting there: " + key);
            Assert.That(api.Fees().Count > 0 && api.Packs().Count > 0, Is.True, "fees and packs to show");
            Assert.That(api.TestMode == GV.Truthy(reply.Data.Get("test_mode", false)), Is.True, "test_mode as the server says");
            Assert.That(changed <= 1, Is.True, "config_changed at most once");
            Assert.That(http.Sent.Count, Is.EqualTo(1), "one call");
            Assert.That(http.Sent[0].Headers.Length, Is.EqualTo(0), "unsigned: no X-WA-* headers");
            Assert.That(log.All.Count, Is.EqualTo(0), "nothing to log: " + string.Join(" | ", log.All));
        }

        /// <summary>
        /// The tests whose code reaches GMath (fetch_config's clean_cfg: Godot's floorf in clean_int, snappedf in
        /// clean_packs), the foundation lane's (merged), as Tests/Server's Golden.NeedMath: one that gives a probe a value
        /// Godot does not give fails here, naming it, and so does a GMath body that is a stub again (NotImplementedException:
        /// its skip while the lane was not merged is gone, as Golden.NeedMath's).
        /// </summary>
        static void NeedMath()
        {
            double floorf, snapped;
            try
            {
                floorf = GMath.Floorf(1.5);
                snapped = GMath.Snapped(1.004, 0.01);
            }
            catch (NotImplementedException)
            {
                Assert.Fail("the foundation lane's GMath (floorf, snappedf: clean_cfg), which is merged, is a stub again");
                return;
            }
            Assert.That(floorf, Is.EqualTo(1.0), "GMath.Floorf(1.5) as Godot's floorf");
            Assert.That(snapped, Is.EqualTo(1.0), "GMath.Snapped(1.004, 0.01) as Godot's snappedf");
        }
    }
}
