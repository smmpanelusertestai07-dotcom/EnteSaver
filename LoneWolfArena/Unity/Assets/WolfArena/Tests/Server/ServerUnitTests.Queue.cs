using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// tests/server_unit.gd's functions of the request machine (STEP 1c): _signing (its request half), _retries,
    /// _closed, _blocked, _polling, _cfg_fetch, _cfg_closed, _cfg_bad. The fixture is the Godot file's: a fake
    /// transport answering each request at once from its answers (none left: no answer) and keeping what was
    /// sent (FakeHttp), this phone's identity (TestCloud; a Cloud with no key: HasKey false), the lobby on screen
    /// or not (ShownServer: ShownForTests), and the user:// folder (MemoryFiles: the recovery code, the welcome
    /// bonus and the orders in files of the tests' own). The client talks to a test server (LW_SERVER_URL), as
    /// nothing but GET /v1/status leaves for the live one while ServerConfig.LiveWrites is off (ServerQueueTests).
    /// A check that needs a function of a later step comes with that step (Tools/ported_from/server.txt): there,
    /// a call it makes is the same call made with Request.
    /// </summary>
    public partial class ServerUnitTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string RECOVERY_TEST = "user://server_unit_recovery.json";
        const string CODE = "ABCD-EFGH-JKLM";
        const string ORDER_TEST = "user://server_unit_order.json";
        const string OID = "WA0123456789ABCDEF01234567";
        const string BONUS_TEST = "user://server_unit_bonus.json";

        FakeHttp http;
        TestCloud cloud;
        TestClock clock;
        MemoryFiles files;
        TestLog log;
        bool shown;

        /// _api(shown, cfg): a fresh client on the fake transport, signing with `cloud`, its files of the tests' own
        /// (recovery_path, bonus_path) in a user:// folder of its own. The runtime settings are held still (no
        /// GET /v1/status from Process) unless `cfg`. Its deferred check of kept orders (hello's check_orders) never
        /// runs here, as in Godot, whose tests free the client before it would; and it is not in the app's frame loop
        /// (InTree false: Godot's tests' client is in no tree), so check_orders asks its orders one right after the
        /// other. `game`: the GameState it cleans players' names with (Game.clean_name: STEP 2c's CARDs and pages; none
        /// otherwise: HelloBody's name is then "PLAYER").
        ServerApi Api(bool shownServer = false, bool cfg = false, GameState game = null)
        {
            http = new FakeHttp();
            cloud = new TestCloud();
            clock = new TestClock();
            files = new MemoryFiles();
            log = new TestLog();
            shown = true;
            var api = new ServerApi(http, clock, files, game, log) { Cloud = cloud, RecoveryPath = RECOVERY_TEST, BonusPath = BONUS_TEST };
            api.ShownForTests = shownServer ? (System.Func<bool>)(() => shown) : () => false;
            if (!cfg)
            {
                api.SetCfg(ServerApi.DefaultCfg());      // (the built-in ones, as the server said them: gap_doors.txt)
                api.CfgT = 1.0e9;
            }
            api.OrdersChecked = true;
            api.InTree = false;
            return api;
        }

        /// A request's path from /v1 on (its URL without the base URL).
        static string PathOf(HttpReq r) => FakeHttp.PathOf(r);

        static string H(Dictionary<string, string> h, string name) => h.TryGetValue(name, out string v) ? v : "";

        static System.Action<ServerReply> Into(List<string> got) => r => got.Add((r.Ok ? "ok " : "no ") + r.Err);

        /// _signing, its request half (its static checks: Wa1Tests): what a POST, a GET and GET /v1/status carry.
        [Test]
        public void Signing()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            http.Answer(200, Dict("ok", true, "coins", 5L));
            http.Answer(200, Dict("ok", true, "coins", 5L));
            http.Answer(200, Dict("ok", true, "v", 1L));
            api.Request("POST", "/v1/t/abc/join", Dict("b", 1L, "a", "é"));
            api.Request("GET", "/v1/me", null);
            api.Request("GET", ServerApi.STATUS_PATH, null);
            Assert.That(http.Sent.Count, Is.EqualTo(3));
            HttpReq post = http.Sent[0];
            HttpReq get = http.Sent[1];
            var h = FakeHttp.Headers(post);
            var h2 = FakeHttp.Headers(get);
            long ts = FakeHttp.LongHeader(post, "X-WA-Ts");
            string signed = ServerApi.SignedText("POST", ServerApi.BasePath() + "/v1/t/abc/join", ts, post.Body);
            Assert.That(post.Method == "POST" && H(h, "X-WA-Id") == cloud.MyId && ts > 0 && cloud.Verify(signed, H(h, "X-WA-Sig")), Is.True,
                "server: a POST carries the id, the time and a signature Cloud.verify_signed takes over the signed text");
            Assert.That(!cloud.Verify(signed.Replace("/join", "/leave"), H(h, "X-WA-Sig")), Is.True, "server: the signature covers the path (another path does not verify)");
            Assert.That(H(h, "Content-Type") == "application/json" && !h2.ContainsKey("Content-Type") && get.Body == ""
                && cloud.Verify(ServerApi.SignedText("GET", ServerApi.BasePath() + "/v1/me", FakeHttp.LongHeader(get, "X-WA-Ts"), ""), H(h2, "X-WA-Sig")), Is.True,
                "server: a GET has no body (the hash of \"\") and no Content-Type");
            Assert.That(FakeHttp.LongHeader(get, "X-WA-Ts") > ts, Is.True, "server: the next request's time is newer, even in the same millisecond");
            Assert.That(!FakeHttp.Headers(http.Sent[2]).ContainsKey("X-WA-Sig") && !FakeHttp.Headers(http.Sent[2]).ContainsKey("X-WA-Id"), Is.True,
                "server: GET /v1/status is not signed");
            Assert.That(post.Url, Is.EqualTo(ServerApi.BaseUrl() + "/v1/t/abc/join"), "server: the URL is the base URL and the path");
            api.Cloud = new TestCloud { HasKey = false };
            http.Sent.Clear();
            var said = new List<string>();
            api.Request("GET", "/v1/me", null, Into(said));
            Assert.That(http.Sent.Count == 0 && said.Count == 1 && said[0] == "no net", Is.True, "server: without a key nothing is sent (answered as no answer)");
        }

        /// _retries: 401 "hello" -> hello, then the call once more (never twice); a first hello's new account (fresh):
        /// its ledger read, its recovery code kept; 409 "ts" -> a newer time, once more; no answer is "net".
        [Test]
        public void Retries()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.DropRecovery(RECOVERY_TEST);
            var got = new List<string>();
            GDict helloOk = Dict("ok", true, "id", cloud.MyId, "coins", 200L, "fresh", true, "recovery", CODE, "daily", 50L, "now", 1L);
            http.Answer(401, Dict("ok", false, "err", "hello"));
            http.Answer(200, helloOk);
            http.Answer(200, Dict("ok", true, "coins", 200L, "ledger", List(), "now", 2L));
            http.Answer(200, Dict("ok", true, "coins", 200L, "ledger", List(), "now", 3L));
            api.FetchMe(Into(got));
            var paths = http.Sent.ConvertAll(PathOf);
            Assert.That(paths.Count >= 3 && paths[0] == "/v1/me" && paths[1] == ServerApi.HELLO_PATH && paths[2] == "/v1/me" && got.Count == 1 && got[0] == "ok ", Is.True,
                "server: 401 hello -> hello, then the call once more (" + string.Join(", ", paths) + ")");
            Assert.That(paths.Count == 4 && paths[3] == "/v1/me", Is.True, "server: a new account (fresh): its ledger read too (the welcome bonus)");
            var hb = http.Sent.Count > 1 ? GodotJson.ParseString(http.Sent[1].Body) as GDict : null;
            Assert.That(hb != null && GV.Str(hb.Get("pk", "")) == cloud.PublicKeyPem() && hb.Has("name") && hb.Has("ver"), Is.True,
                "server: hello carries the public key, the name and the version");
            Assert.That(api.HelloOk && api.Fresh && api.Coins == 200 && api.Daily == 50, Is.True, "server: hello's coins, fresh and daily coins are kept");
            Assert.That(api.KeptRecovery(cloud.MyId, RECOVERY_TEST), Is.EqualTo(CODE), "server: the first hello's recovery code is kept on this phone");
            got.Clear();
            http.Sent.Clear();
            GDict helloAgain = helloOk.Duplicate();
            helloAgain["fresh"] = false;
            http.Answer(401, Dict("ok", false, "err", "hello"));
            http.Answer(200, helloAgain);
            http.Answer(401, Dict("ok", false, "err", "hello"));
            http.Answer(200, Dict("ok", true));
            api.FetchMe(Into(got));
            Assert.That(http.Sent.Count == 3 && got.Count == 1 && got[0] == "no hello", Is.True, "server: a second 401 is an answer, not another hello");
            got.Clear();
            http.Clear();
            http.Answer(409, Dict("ok", false, "err", "ts", "now", 5000000000000L, "last", 5000000000005L));
            http.Answer(200, Dict("ok", true));
            api.Request("GET", "/v1/lobby?since=0", null, Into(got));
            long t0 = FakeHttp.LongHeader(http.Sent[0], "X-WA-Ts");
            long t1 = http.Sent.Count > 1 ? FakeHttp.LongHeader(http.Sent[1], "X-WA-Ts") : 0;
            Assert.That(http.Sent.Count == 2 && t1 > 5000000000005 && t1 > t0 && got.Count == 1 && got[0] == "ok ", Is.True,
                "server: 409 ts -> a newer time (above the server's last), once more");
            got.Clear();
            http.Clear();
            http.Answer(409, Dict("ok", false, "err", "ts"));
            http.Answer(409, Dict("ok", false, "err", "ts"));
            http.Answer(200, Dict("ok", true));
            api.Request("GET", "/v1/me", null, Into(got));
            Assert.That(http.Sent.Count == 2 && got.Count == 1 && got[0] == "no ts", Is.True, "server: a second 409 is an answer");
            got.Clear();
            http.Clear();
            api.Request("GET", "/v1/me", null, Into(got));
            Assert.That(got.Count == 1 && got[0] == "no net" && ServerApi.ErrText("net") == ServerApi.NO_ANSWER, Is.True,
                "server: no answer is \"net\": SERVER NOT REACHABLE");
        }

        /// _closed: 403 "closed": the account closed, the calls waiting answered "closed", nothing sent any more until
        /// DELETE MY DATA (a new key): then hello again.
        [Test]
        public void Closed()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api(true);
            api.HelloOk = true;
            var got = new List<string>();
            http.Answer(403, Dict("ok", false, "err", "closed"));
            api.Busy = true;                         // (two calls queued behind one in flight)
            api.Request("GET", "/v1/me", null, Into(got));
            api.Request("GET", "/v1/t/open", null, Into(got));
            api.Busy = false;
            api.Pump();
            Assert.That(api.Closed && http.Sent.Count == 1 && got.Count == 2 && got[0] == "no closed" && got[1] == "no closed" && api.Coins == -1, Is.True,
                "server: 403 closed: this account is closed, the calls waiting answered \"closed\"");
            api.Process(100.0);
            api.Hello();
            api.Request("GET", "/v1/me", null, Into(got));
            Assert.That(http.Sent.Count == 1 && got.Count == 3 && got[2] == "no closed" && !api.Reachable(), Is.True, "server: closed: nothing is sent any more");
            api.Forget();
            http.Answer(200, Dict("ok", true, "coins", 0L, "fresh", true, "recovery", "", "daily", 0L));
            api.Process(1.5);
            Assert.That(!api.Closed && http.Sent.Count == 3 && PathOf(http.Sent[1]) == ServerApi.HELLO_PATH && PathOf(http.Sent[2]) == "/v1/me", Is.True,
                "server: DELETE MY DATA (a new key): hello again (a new account: its ledger read)");
        }

        /// _blocked: 403 "blocked" (the admin panel's BLOCK; UNBLOCK opens the account again): closed as for
        /// "closed", but one hello every BLOCKED_RETRY_S while the lobby shows, whose answer lets the phone back in
        /// once it is unblocked.
        [Test]
        public void Blocked()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api(true);
            api.HelloOk = true;
            var got = new List<string>();
            http.Answer(403, Dict("ok", false, "err", "blocked"));
            api.Busy = true;                         // (two calls queued behind one in flight)
            api.Request("GET", "/v1/me", null, Into(got));
            api.Request("GET", "/v1/t/open", null, Into(got));
            api.Busy = false;
            api.Pump();
            Assert.That(api.Closed && api.AccountBlocked && http.Sent.Count == 1 && got.Count == 2 && got[0] == "no blocked" && got[1] == "no blocked"
                && api.Coins == -1 && ServerApi.ErrText("blocked") == "ACCOUNT BLOCKED", Is.True,
                "server: 403 blocked: closed, the calls waiting answered \"blocked\" (ACCOUNT BLOCKED)");
            for (int k = 0; k < 60; k++)
                api.Process(1.0);                    // (a minute of the lobby: polls and hellos would be due)
            api.Hello();
            api.Request("GET", "/v1/me", null, Into(got));
            Assert.That(http.Sent.Count == 1 && got.Count == 3 && got[2] == "no blocked" && !api.Reachable(), Is.True,
                "server: blocked: nothing is sent meanwhile (" + http.Sent.Count + ")");
            http.Answer(403, Dict("ok", false, "err", "blocked"));
            int waited = 60;
            while (http.Sent.Count == 1 && waited < 2 * (int)ServerApi.BLOCKED_RETRY_S)
            {
                api.Process(10.0);
                waited += 10;
            }
            Assert.That(http.Sent.Count == 2 && System.Math.Abs(waited - (int)ServerApi.BLOCKED_RETRY_S) <= 10 && PathOf(http.Sent[1]) == ServerApi.HELLO_PATH
                && api.Closed && api.AccountBlocked, Is.True,
                "server: blocked: one hello BLOCKED_RETRY_S later (" + http.Sent.Count + " sent after " + waited + " s), still blocked");
            for (int k = 0; k < 30; k++)
                api.Process(10.0);                   // (5 minutes more: nothing)
            http.Answer(200, Dict("ok", true, "coins", 7L, "fresh", false, "recovery", "", "daily", 0L));
            int before = http.Sent.Count;
            while (http.Sent.Count == 2 && waited < 4 * (int)ServerApi.BLOCKED_RETRY_S)
            {
                api.Process(10.0);
                waited += 10;
            }
            Assert.That(before == 2 && http.Sent.Count == 3 && !api.Closed && !api.AccountBlocked && api.HelloOk && api.Coins == 7, Is.True,
                "server: UNBLOCK: the next hello's answer lets the phone back in (" + http.Sent.Count + " sent, " + api.Coins + " coins)");
        }

        /// _polling: the lobby's poll only while the lobby shows, the app has the focus and the key exists; hello
        /// first, then GET /v1/lobby every POLL_S since the server's last time; no answer: the coins read "--".
        [Test]
        public void Polling()
        {
            Assert.That(ServerApi.ShouldPoll(true, true, true) && !ServerApi.ShouldPoll(false, true, true) && !ServerApi.ShouldPoll(true, false, true)
                && !ServerApi.ShouldPoll(true, true, false), Is.True, "server: the lobby's poll needs the lobby shown, the focus and the key");
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api(true);
            GDict lobbyOk = Dict("ok", true, "coins", 120L, "active", "", "invites", List(), "now", 1000L);
            http.Answer(200, Dict("ok", true, "coins", 120L, "fresh", false, "recovery", "", "daily", 0L, "now", 1L));
            http.Answer(200, lobbyOk);
            api.Process(0.1);
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]) == ServerApi.HELLO_PATH && api.HelloOk, Is.True, "server: the lobby on screen: hello first");
            api.Process(0.1);
            Assert.That(http.Sent.Count == 2 && PathOf(http.Sent[1]) == "/v1/lobby?since=0&v=32" && api.Coins == 120, Is.True, "server: then GET /v1/lobby soon (Unity: with the game's version)");
            http.Answer(200, lobbyOk);
            http.Answer(200, lobbyOk);
            api.Process(ServerApi.POLL_S - 1.0);
            int n = http.Sent.Count;
            api.Process(1.5);
            Assert.That(n == 2 && http.Sent.Count == 3 && PathOf(http.Sent[2]) == "/v1/lobby?since=1000&v=32", Is.True, "server: every POLL_S, since the server's last time");
            shown = false;
            api.Process(100.0);
            Assert.That(http.Sent.Count, Is.EqualTo(3), "server: no poll while the lobby is not on screen");
            shown = true;
            api.FocusChanged(false);
            api.Process(100.0);
            Assert.That(http.Sent.Count, Is.EqualTo(3), "server: no poll without the focus");
            api.FocusChanged(true);
            api.Process(0.5);
            int soon = http.Sent.Count;
            api.Process(0.6);
            Assert.That(soon == 3 && http.Sent.Count == 4, Is.True, "server: back in focus, the poll comes within a second");
            http.Answers.Clear();
            api.Process(ServerApi.POLL_S + 1.0);
            Assert.That(api.Coins == -1 && ServerApi.CoinsText(api.Coins) == "--", Is.True, "server: no answer, the coins read \"--\"");
            api.Cloud = new TestCloud { HasKey = false };
            http.Sent.Clear();
            api.Process(100.0);
            Assert.That(http.Sent, Is.Empty, "server: no key yet, no poll");
        }

        /// _cfg_fetch: GET /v1/status when the lobby shows and every CFG_REFRESH_S while it does (CFG_MAINT_S in a
        /// maintenance, CFG_RETRY_S after no answer); the settings taken (config_changed only when they changed).
        [Test]
        public void CfgFetch()
        {
            Golden.NeedMath();
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api(true, true);
            api.Cloud = new TestCloud { HasKey = false };    // (no key: no hello, no poll; the settings are unsigned)
            int changed = 0;
            api.ConfigChanged += () => changed++;
            GDict status = Dict("ok", true, "v", 2L, "test_mode", false, "fees", List(5L, 10L), "now", 1L,
                "cfg", Dict("fees", List(5L, 10L), "notice", "Server update at 10 PM", "withdraw_amounts", List(100L)));
            http.Answer(200, status);
            api.Process(0.1);
            Assert.That(http.Sent.Count == 1 && PathOf(http.Sent[0]) == ServerApi.STATUS_PATH && !FakeHttp.Headers(http.Sent[0]).ContainsKey("X-WA-Sig"), Is.True,
                "cfg: the lobby shows: GET /v1/status at once (unsigned: before the account too)");
            Assert.That(Same(api.Fees(), List(5L, 10L)) && api.Notice() == "Server update at 10 PM" && Same(api.WithdrawAmounts(), List(100L)) && api.CfgMs >= 0
                && changed == 1, Is.True, "cfg: the settings taken (config_changed)");
            api.Process(ServerApi.CFG_REFRESH_S - 5.0);
            Assert.That(http.Sent.Count, Is.EqualTo(1), "cfg: not again before CFG_REFRESH_S");
            http.Answer(200, status);
            api.Process(6.0);
            Assert.That(http.Sent.Count == 2 && changed == 1, Is.True, "cfg: again every CFG_REFRESH_S while the lobby shows; the same settings: no config_changed");
            shown = false;
            api.Process(ServerApi.CFG_REFRESH_S * 3.0);
            Assert.That(http.Sent.Count, Is.EqualTo(2), "cfg: not while the lobby is not on screen");
            api.CfgMs = clock.TicksMs - (long)(ServerApi.CFG_REFRESH_S * 1000.0) - 10;
            shown = true;
            GDict maint = Dict("ok", true, "v", 2L, "test_mode", false, "fees", List(5L, 10L), "now", 1L,
                "cfg", Dict("maintenance", "Coins are being counted", "features", Dict("buy", false)));
            http.Answer(200, maint);
            api.Process(0.5);
            int early = http.Sent.Count;
            api.Process(0.6);
            Assert.That(early == 2 && http.Sent.Count == 3, Is.True, "cfg: the lobby again after a long while: the settings within a second");
            Assert.That(api.Maintenance() == "Coins are being counted" && !api.Feature("buy") && api.Feature("paid") && Same(api.Fees(), ServerApi.DefaultCfg()["fees"])
                && changed == 2 && api.ClosedWhy("paid") == "Coins are being counted" && api.Notice() == "", Is.True,
                "cfg: a maintenance: its text for every paid part; a key the server left out: the default");
            api.Process(ServerApi.CFG_MAINT_S - 1.0);
            int maintN = http.Sent.Count;
            http.Answer(200, status);
            api.Process(1.5);
            Assert.That(maintN == 3 && http.Sent.Count == 4 && api.Maintenance() == "" && api.Feature("buy") && api.ClosedWhy("buy") == "", Is.True,
                "cfg: in a maintenance asked every CFG_MAINT_S: open again soon after it ends");
            http.Answers.Clear();
            api.Process(ServerApi.CFG_REFRESH_S + 1.0);
            int failedN = http.Sent.Count;
            string kept = api.Notice();
            api.Process(ServerApi.CFG_RETRY_S - 1.0);
            int still = http.Sent.Count;
            http.Answer(200, Dict("ok", true, "v", 1L, "test_mode", true, "fees", List(5L)));
            api.Process(1.5);
            Assert.That(failedN == 5 && kept == "Server update at 10 PM" && still == 5 && http.Sent.Count == 6, Is.True,
                "cfg: no answer: the settings kept, asked again CFG_RETRY_S later");
            Assert.That(Same(api.Cfg, ServerApi.DefaultCfg()) && api.TestMode, Is.True, "cfg: an old server (no cfg): the built-in defaults");
        }

        /// _cfg_closed: a call answered 503 "maintenance" or 403 "off": taken at once, the settings asked again soon
        /// (at most once every CFG_SOON_S).
        [Test]
        public void CfgClosed()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api(true, true);
            api.CfgT = 1.0e9;
            api.HelloOk = true;
            var got = new List<string>();
            http.Answer(503, Dict("ok", false, "err", "maintenance", "msg", "Back at 6 PM\n"));
            api.Request("POST", "/v1/buy", Dict("pack", "p10"), Into(got));
            Assert.That(got.Count == 1 && got[0] == "no maintenance" && api.Maintenance() == "Back at 6 PM" && api.ClosedWhy("withdraw") == "Back at 6 PM"
                && ServerApi.ErrText("maintenance") == ServerApi.CLOSED_TEXT && ServerApi.CLOSED_TEXT == "NOT AVAILABLE RIGHT NOW", Is.True,
                "cfg: 503 maintenance: taken at once; the page says NOT AVAILABLE RIGHT NOW with the server's text");
            Assert.That(api.ErrWhy("maintenance", "paid") == "NOT AVAILABLE RIGHT NOW: Back at 6 PM" && api.RefusedWhy("maintenance", "buy") == "Back at 6 PM"
                && api.ErrWhy("coins", "paid") == ServerApi.ErrText("coins") && api.RefusedWhy("coins", "paid") == "" && api.ErrWhy("") == "", Is.True,
                "cfg: a call refused in a maintenance (START, INVITE ALL ONLINE, BUY, RESTORE COINS): NOT AVAILABLE RIGHT NOW and the server's text");
            var nokey = new TestCloud { HasKey = false };
            api.Cloud = nokey;
            http.Answer(200, Dict("ok", true, "v", 2L, "cfg", new GDict()));
            api.Process(ServerApi.CFG_NOW_S + 0.1);
            Assert.That(http.Sent.Count == 2 && PathOf(http.Sent[1]) == ServerApi.STATUS_PATH && api.Maintenance() == "", Is.True,
                "cfg: then the settings asked again soon (here: open again)");
            api.Cloud = cloud;
            http.Answer(403, Dict("ok", false, "err", "off", "what", "withdraw"));
            api.Withdraw("name@bank", 100, Into(got));
            Assert.That(got.Count == 2 && got[1] == "no off" && !api.Feature("withdraw") && api.Feature("buy") && api.ClosedWhy("withdraw") == ServerApi.OFF_TEXT["withdraw"]
                && api.ClosedWhy("buy") == "" && ServerApi.WithdrawErr("off") == ServerApi.CLOSED_TEXT && api.Maintenance() == "", Is.True,
                "cfg: 403 off: that part switched off at once, with its own sentence");
            Assert.That(api.ErrWhy("off", "withdraw") == "NOT AVAILABLE RIGHT NOW: " + ServerApi.OFF_TEXT["withdraw"]
                && api.RefusedWhy("off", "paid") == ServerApi.OFF_TEXT["paid"] && api.ErrWhy("off") == ServerApi.CLOSED_TEXT, Is.True,
                "cfg: a call refused with its part switched off: NOT AVAILABLE RIGHT NOW and the part's sentence (its own when the settings have not caught up)");
            api.Cloud = nokey;
            api.Process(ServerApi.CFG_NOW_S + 0.1);
            Assert.That(http.Sent.Count, Is.EqualTo(3), "cfg: at most one quick refresh every CFG_SOON_S");
            api.CfgSoonMs -= (long)(ServerApi.CFG_SOON_S * 1000.0) + 1;
            api.Cloud = cloud;
            http.Answer(403, Dict("ok", false, "err", "off", "what", "zzz"));
            http.Answer(403, Dict("ok", false, "err", "off"));
            api.Request("POST", "/v1/x", new GDict());
            api.Request("POST", "/v1/x", new GDict());
            Assert.That(api.Maintenance() == "" && api.Feature("buy") && api.Feature("paid"), Is.True,
                "cfg: 403 off for a part this build does not know: nothing switched off");
            api.Cloud = nokey;
            http.Answer(200, Dict("ok", true, "v", 2L, "cfg", Dict("features", Dict("withdraw", true))));
            api.Process(ServerApi.CFG_NOW_S + 0.1);
            Assert.That(http.Sent.Count == 6 && PathOf(http.Sent[5]) == ServerApi.STATUS_PATH && api.Feature("withdraw"), Is.True,
                "cfg: later, the settings asked again soon");
        }

        /// _cfg_bad: a 400 "bad" from a call that sends an entry fee, a pack or a withdraw amount the settings offer
        /// (the owner may have taken it away): said in plain words, the settings asked again soon; from any other call:
        /// no refresh.
        [Test]
        public void CfgBad()
        {
            Golden.NeedMath();
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api(true, true);
            api.CfgT = 1.0e9;
            api.HelloOk = true;
            var got = new List<string>();
            http.Answer(400, Dict("ok", false, "err", "bad"));
            api.Request("POST", "/v1/t/0123456789abcdef/join", new GDict(), Into(got));
            Assert.That(got.Count == 1 && got[0] == "no bad" && api.CfgT > 1000.0, Is.True, "cfg: 400 bad from a call that sends nothing the settings offer: no refresh");
            foreach (string path in new[] { "/v1/t/create", "/v1/buy", "/v1/withdraw" })
            {
                api.CfgT = 1.0e9;
                api.CfgSoonMs = -1;
                http.Answer(400, Dict("ok", false, "err", "bad"));
                api.Request("POST", path, new GDict(), Into(got));
                Assert.That(got[got.Count - 1] == "no bad" && api.CfgT <= ServerApi.CFG_NOW_S, Is.True, "cfg: 400 bad from " + path + ": the settings asked again soon");
            }
            api.Cloud = new TestCloud { HasKey = false };
            http.Answer(200, Dict("ok", true, "v", 2L, "cfg", Dict("fees", List(25L, 50L), "packs", List(Dict("id", "p25", "coins", 25L, "inr", 25L)))));
            int n = http.Sent.Count;
            api.Process(ServerApi.CFG_NOW_S + 0.1);
            Assert.That(http.Sent.Count == n + 1 && PathOf(http.Sent[n]) == ServerApi.STATUS_PATH && Same(api.Fees(), List(25L, 50L)) && api.PickFee(10) == 50
                && api.PackOf("p10").IsEmpty() && GV.Int(api.PackOf("p25").Get("coins", 0L)) == 25, Is.True,
                "cfg: ... the new fees and packs taken (a create page's fee 10 is picked again: 50; the pack p10 gone, p25 sold)");
            Assert.That(ServerApi.BuyErrText("bad") == "THIS PACK IS NOT SOLD RIGHT NOW: PICK ANOTHER ONE"
                && ServerApi.FEE_GONE_TEXT == "THIS ENTRY FEE IS NOT OFFERED RIGHT NOW: PICK ONE AGAIN" && ServerApi.WithdrawErr("bad").Contains("AMOUNT")
                && !ServerApi.BuyErrText("bad").Contains(ServerApi.NO_ANSWER), Is.True, "cfg: a pack or a fee taken away said in plain words, not SERVER NOT REACHABLE");
        }
    }
}
