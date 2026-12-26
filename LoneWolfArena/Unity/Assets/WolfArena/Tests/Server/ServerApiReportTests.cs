// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): REPORT A PLAYER's two calls through the game's
// ServerApi on FakeHttp (Server/ServerApi.Report.cs, new in Unity: OWNER CHANGE 15 Dec): the request as sent, byte
// for byte and signed with the phone's key; the words of every answer; no request for yourself or without a reason;
// nothing to the live server while ServerConfig.LiveWrites is off; MY REPORTS read back.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class ServerApiReportTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string THEM = "0123456789abcdef0123456789abcdef";

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static ServerApi Api(FakeHttp http, TestCloud cloud, TestClock clock)
        {
            var api = new ServerApi(http, clock, new MemoryFiles(), null, new TestLog())
            {
                Cloud = cloud, RecoveryPath = "user://report_recovery.json", BonusPath = "user://report_bonus.json",
            };
            api.ShownForTests = () => false;
            api.CfgT = 1.0e9;
            api.OrdersChecked = true;
            api.InTree = false;
            return api;
        }

        static ReportTarget Target(string ctx = ReportRules.CTX_MATCH, string ctxId = "", long ctxT = 0, params string[] lines) =>
            new ReportTarget { Id = THEM, Name = "Wolf", Ctx = ctx, CtxId = ctxId, CtxT = ctxT, Lines = new List<string>(lines) };

        /// One report sent and its answer (the one answer FakeHttp gives; none: no answer).
        static ReportAnswer Send(ServerApi api, ReportTarget t, string reason, string words)
        {
            ReportAnswer got = null;
            api.SendReport(t, reason, words, a => got = a);
            Assert.That(got, Is.Not.Null, "answered");
            return got;
        }

        [Test]
        public void A_Report_Is_A_Signed_Post_Of_Exactly_Its_Body()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            var cloud = new TestCloud();
            var clock = new TestClock();
            ServerApi api = Api(http, cloud, clock);
            http.Answer(200, Dict("ok", true, "again", false, "id", 12L, "now", clock.UnixMs));
            ReportAnswer a = Send(api, Target(ReportRules.CTX_MATCH, "room-7f3a", clock.UnixMs - 60000), "cheat", " aimbot\n");

            Assert.That(http.Sent.Count, Is.EqualTo(1));
            HttpReq r = http.Sent[0];
            Assert.That(r.Method, Is.EqualTo("POST"));
            Assert.That(r.Url, Is.EqualTo(TestServer + "/v1/reports/send"));
            Assert.That(r.Body, Is.EqualTo("{\"ctx\":\"match\",\"ctx_id\":\"room-7f3a\",\"ctx_t\":1764950340000,\"reason\":\"cheat\","
                + "\"target\":\"" + THEM + "\",\"words\":\"aimbot\"}"));
            Dictionary<string, string> h = FakeHttp.Headers(r);
            Assert.That(h["X-WA-Id"], Is.EqualTo(cloud.MyId));
            Assert.That(h["Content-Type"], Is.EqualTo("application/json"));
            string signed = Wa1.SignedText("POST", ServerApi.REPORTS_SEND_PATH, FakeHttp.LongHeader(r, "X-WA-Ts"), r.Body);
            Assert.That(cloud.Verify(signed, h["X-WA-Sig"]), Is.True, "WA1: the phone's key signed this very request");

            Assert.That(a.Ok, Is.True);
            Assert.That(a.Again, Is.False);
            Assert.That(a.Id, Is.EqualTo(12));
            Assert.That(a.Text, Is.EqualTo("THANKS. WE GOT YOUR REPORT. MY REPORTS SHOWS WHAT HAPPENS."));
        }

        [Test]
        public void When_It_Happened_Goes_On_The_Servers_Clock()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            var clock = new TestClock();
            ServerApi api = Api(http, new TestCloud(), clock);
            http.Answer(200, Dict("ok", true, "again", false, "id", 1L, "now", clock.UnixMs + 5000));
            http.Answer(200, Dict("ok", true, "again", false, "id", 2L, "now", clock.UnixMs + 5000));
            Send(api, Target(ReportRules.CTX_ROOM, "0123456789abcdef", clock.UnixMs - 60000), "leaving", "");
            Send(api, Target(ReportRules.CTX_ROOM, "0123456789abcdef", clock.UnixMs - 60000), "name", "");
            var first = (GDict)GodotJson.ParseString(http.Sent[0].Body);
            var second = (GDict)GodotJson.ParseString(http.Sent[1].Body);
            Assert.That(first.Get("ctx_t"), Is.EqualTo((double)(clock.UnixMs - 60000)), "no answer yet: the phone's clock");
            Assert.That(second.Get("ctx_t"), Is.EqualTo((double)(clock.UnixMs - 60000 + 5000)), "after one: the server's (5 s ahead)");
            Send(api, Target(ReportRules.CTX_CARD, "", 0), "other", "");
            Assert.That(((GDict)GodotJson.ParseString(http.Sent[2].Body)).Get("ctx_t"), Is.EqualTo(0.0), "not known: now");
        }

        [Test]
        public void A_Chat_Report_Sends_The_Lines_And_No_Other_Does()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestCloud(), new TestClock());
            http.Answer(200, Dict("ok", true, "again", false, "id", 3L));
            http.Answer(200, Dict("ok", true, "again", false, "id", 4L));
            Send(api, Target(ReportRules.CTX_CHAT, "", 0, "l1", "l2", "l3", "l4", "l5", "l6"), "abuse_chat", "");
            Send(api, Target(ReportRules.CTX_CARD, "", 0, "l1", "l2"), "abuse_chat", "");
            Assert.That(http.Sent[0].Body, Is.EqualTo("{\"ctx\":\"chat\",\"ctx_id\":\"\",\"ctx_t\":0,\"lines\":[\"l2\",\"l3\",\"l4\",\"l5\",\"l6\"],"
                + "\"reason\":\"abuse_chat\",\"target\":\"" + THEM + "\",\"words\":\"\"}"));
            Assert.That(http.Sent[1].Body, Does.Not.Contain("lines"));
        }

        [Test]
        public void Each_Answer_Says_Its_Words()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestCloud(), new TestClock());
            var answers = new List<KeyValuePair<int, GDict>>
            {
                new KeyValuePair<int, GDict>(200, Dict("ok", true, "again", true)),
                new KeyValuePair<int, GDict>(429, Dict("ok", false, "err", "reports")),
                new KeyValuePair<int, GDict>(404, Dict("ok", false, "err", "player")),
                new KeyValuePair<int, GDict>(503, Dict("ok", false, "err", "busy")),
                new KeyValuePair<int, GDict>(400, Dict("ok", false, "err", "bad")),
            };
            var said = new List<string>();
            foreach (KeyValuePair<int, GDict> e in answers)
            {
                http.Answer(e.Key, e.Value);
                said.Add(Send(api, Target(), "cheat", "").Text);
            }
            said.Add(Send(api, Target(), "cheat", "").Text);      // (FakeHttp has no answer left: no network)
            using (new PhoneWithANetwork())
                said.Add(Send(api, Target(), "cheat", "").Text);
            Assert.That(said, Is.EqualTo(new[]
            {
                "YOU ALREADY REPORTED THIS PLAYER FOR THIS.", "YOU SENT TOO MANY REPORTS TODAY. TRY AGAIN TOMORROW.",
                "THIS PLAYER NO LONGER EXISTS.", "REPORTS ARE PAUSED. TRY AGAIN LATER.", "YOUR REPORT WAS NOT SENT. TRY AGAIN LATER.",
                "NO INTERNET: YOUR REPORT WAS NOT SENT.", "SERVER NOT REACHABLE: YOUR REPORT WAS NOT SENT.",
            }));
            Assert.That(http.Sent.Count, Is.EqualTo(7));
        }

        [Test]
        public void Nothing_Goes_Out_For_Yourself_Or_Without_A_Reason()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            var cloud = new TestCloud();
            ServerApi api = Api(http, cloud, new TestClock());
            ReportTarget me = Target();
            me.Id = cloud.MyId;
            Assert.That(Send(api, me, "cheat", "").Err, Is.EqualTo("bad"));
            Assert.That(Send(api, Target(), "", "").Err, Is.EqualTo("bad"));
            Assert.That(Send(api, Target(), "speed", "").Err, Is.EqualTo("bad"));
            Assert.That(Send(api, Target("lobby"), "cheat", "").Err, Is.EqualTo("bad"));
            ReportTarget bot = Target();
            bot.Id = "bot_2";
            Assert.That(Send(api, bot, "cheat", "").Text, Is.EqualTo("YOUR REPORT WAS NOT SENT. TRY AGAIN LATER."));
            Assert.That(http.Sent, Is.Empty);
        }

        /// The live server, as a player build has it (only a player build talks to it by itself; this run, which
        /// would talk to ServerConfig.DeadUrl, names it in LW_SERVER_URL on purpose, as ServerQueueTests'
        /// NoPostLeavesWhileLiveWritesIsOff does: FakeHttp sends nothing anywhere), while ServerConfig.LiveWrites is
        /// off: neither call leaves (ServerConfig.MaySend), the report is answered as with no internet at once.
        [Test]
        public void A_Build_With_Live_Writes_Off_Never_Sends_A_Report()
        {
            Assert.That(ServerConfig.LiveWrites, Is.False, "every dev and test build");
            using var env = new ServerUrlEnv(ServerApi.BASE_URL);
            Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerApi.BASE_URL), "the live server, as a player build has it");
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestCloud(), new TestClock());
            http.Answer(200, Dict("ok", true, "again", false, "id", 1L));
            ReportAnswer a = Send(api, Target(), "cheat", "");
            Assert.That(http.Sent, Is.Empty, "nothing to the live server");
            Assert.That(a.Err, Is.EqualTo("net"));
            Assert.That(a.Text, Is.EqualTo("NO INTERNET: YOUR REPORT WAS NOT SENT."));
            List<ReportRow> rows = new List<ReportRow>();
            api.MyReports(got => rows = got);
            Assert.That(rows, Is.Null, "MY REPORTS: not asked");
            Assert.That(http.Sent, Is.Empty);
        }

        /// Without LW_SERVER_URL this run (not a player build) talks to ServerConfig.DeadUrl, the discard port of
        /// this machine where nothing listens (FakeHttp without an answer: CANT_CONNECT): the report goes there and
        /// never to the live server, and ends as with no internet; MY REPORTS reads nothing.
        [Test]
        public void Without_A_Server_Url_A_Report_Goes_Only_To_The_Dead_Port()
        {
            using var env = new ServerUrlEnv("");
            Assert.That(ServerApi.BaseUrl(), Is.EqualTo(ServerConfig.DeadUrl));
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestCloud(), new TestClock());
            ReportAnswer a = Send(api, Target(), "cheat", "");
            List<ReportRow> rows = new List<ReportRow>();
            api.MyReports(got => rows = got);
            Assert.That(http.Sent.ConvertAll(r => r.Method + " " + r.Url), Is.EqualTo(new[]
            {
                "POST " + ServerConfig.DeadUrl + ServerApi.REPORTS_SEND_PATH, "GET " + ServerConfig.DeadUrl + ServerApi.REPORTS_PATH,
            }), "the dead port only");
            Assert.That(a.Err, Is.EqualTo("net"));
            Assert.That(a.Text, Is.EqualTo("NO INTERNET: YOUR REPORT WAS NOT SENT."));
            Assert.That(rows, Is.Null, "MY REPORTS: nothing read");
        }

        [Test]
        public void My_Reports_Is_A_Signed_Get_Read_Back_The_Newest_First()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            var cloud = new TestCloud();
            ServerApi api = Api(http, cloud, new TestClock());
            http.Answer(200, Dict("ok", true, "reports", new List<object>
            {
                Dict("id", 8L, "name", "", "reason", "cheat", "at", 1764950000000L, "state", "action"),
                Dict("id", 9L, "name", "Wolf", "reason", "abuse_chat", "at", 1764950300000L, "state", "received"),
                Dict("id", 2L, "name", "Ace", "reason", "leaving", "at", 1764000000000L, "state", "no_violation"),
                Dict("id", 1L, "name", "Old", "reason", "other", "at", 1763000000000L, "state", "closed"),
            }));
            List<ReportRow> rows = null;
            api.MyReports(got => rows = got);
            HttpReq r = http.Sent[0];
            Assert.That(r.Method, Is.EqualTo("GET"));
            Assert.That(r.Url, Is.EqualTo(TestServer + "/v1/reports"));
            string signed = Wa1.SignedText("GET", ServerApi.REPORTS_PATH, FakeHttp.LongHeader(r, "X-WA-Ts"), r.Body ?? "");
            Assert.That(cloud.Verify(signed, FakeHttp.Headers(r)["X-WA-Sig"]), Is.True);
            Assert.That(rows.ConvertAll(x => x.Id), Is.EqualTo(new long[] { 9, 8, 2, 1 }));
            Assert.That(rows.ConvertAll(x => ReportRules.StateWord(x.State)),
                Is.EqualTo(new[] { "RECEIVED", "ACTION TAKEN", "NO VIOLATION FOUND", "CLOSED" }));
            Assert.That(ReportRules.RowName(rows[1]), Is.EqualTo("A PLAYER"));

            http.Answer(503, Dict("ok", false, "err", "maintenance"));
            api.MyReports(got => rows = got);
            Assert.That(rows, Is.Null, "refused: not read");
        }
    }
}
