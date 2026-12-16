using System;
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>RefereeResult (the match server decides who won; the phone sends no vote and reads what the server settled).</summary>
    public partial class ServerUnitTests
    {
        static GDict RefereePaid(string tid) => Dict("tid", tid, "fee", 20L, "role", "player", "code", "1", "started", true, "team", 1L);

        /// G1, the paid guard: the referee's match of the challenge's own room starts on this phone (the room's START came:
        /// MatchStarting binds it), then the ticket client leaves the room (no relay session: Cloud.InSession() false).
        void RefereeMatchStarts(ServerApi api, string tid)
        {
            api.Paid = RefereePaid(tid);
            cloud.StartedCode = "1";
            api.MatchStarting(cloud);
            cloud.StartedCode = "";
            cloud.Session = false;
        }

        [Test]
        public void RefereeResult_ReadsTheSettlementAndSendsNoVote()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.PaidResult = new RefereeResult();
            string me = cloud.MyId;
            RefereeMatchStarts(api, "t5");
            Assert.That(api.ResultDue(), Is.True, "referee: due as the votes' is: started, not reported");
            var lines = new List<string>();
            http.Answer(200, Dict("ok", true, "t", Dict("state", "done", "outcome", Dict("win_team", 1L, "prize_each", 40L, "winners", List(me))),
                "me", Dict("st", "won", "prize", 41L)));
            api.ReportResult(0, true, x => lines.Add(x));
            Assert.That(http.Sent.Count, Is.EqualTo(1), "referee: one read");
            Assert.That(http.Sent[0].Method, Is.EqualTo("GET"));
            Assert.That(PathOf(http.Sent[0]).EndsWith("/v1/t/t5", StringComparison.Ordinal), Is.True, "referee: GET /v1/t/<tid>, never /result");
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | +41 DIAMONDS WON"), "referee: WAITING at once, then this player's own prize");
            Assert.That(api.ResultDue(), Is.False, "referee: one report a match");
            api.ReportResult(0, false, x => lines.Add(x));
            Assert.That(http.Sent.Count, Is.EqualTo(1), "referee: no second read");
        }

        [Test]
        public void RefereeResult_RefundAndLostLines()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.PaidResult = new RefereeResult();
            RefereeMatchStarts(api, "t6");
            var lines = new List<string>();
            http.Answer(200, Dict("ok", true, "t", Dict("state", "refunded", "outcome", Dict("win_team", -1L)), "me", Dict("st", "refunded", "prize", 0L)));
            api.ReportResult(1, false, x => lines.Add(x));
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | ENTRY FEE 20 REFUNDED"), "referee: the fee back, as the server says");
            lines.Clear();
            http.Clear();
            RefereeMatchStarts(api, "t7");
            http.Answer(200, Dict("ok", true, "t", Dict("state", "done", "outcome", Dict("win_team", 0L, "prize_each", 40L, "winners", List("q"))),
                "me", Dict("st", "lost", "prize", 0L)));
            api.ReportResult(1, false, x => lines.Add(x));
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | ENTRY LOST"));
        }

        [Test]
        public void RefereeResult_ReadsAgainWhileNotDecided()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.InTree = true;
            api.PaidResult = new RefereeResult();
            RefereeMatchStarts(api, "t8");
            GDict open = Dict("ok", true, "t", Dict("state", "started"), "me", Dict("st", "in", "prize", 0L));
            http.Answer(200, open);
            http.Answer(200, Dict("ok", true, "t", Dict("state", "done", "outcome", Dict("win_team", 0L, "prize_each", 40L, "winners", List("q"))),
                "me", Dict("st", "lost", "prize", 0L)));
            var lines = new List<string>();
            api.ReportResult(0, false, x => lines.Add(x));
            Assert.That(http.Sent.Count, Is.EqualTo(1), "referee: the first read at once");
            for (int i = 0; i < 100; i++)
                api.Process(1.0);
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | ENTRY LOST"), "referee: read again RESULT_GAP_S later");
            Assert.That(http.Sent.Count, Is.EqualTo(2));
        }

        [Test]
        public void RefereeResult_ExhaustedReadsSayLater()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.PaidResult = new RefereeResult();
            RefereeMatchStarts(api, "t9");
            http.Answer(200, Dict("ok", true, "t", Dict("state", "started"), "me", Dict("st", "in", "prize", 0L)));
            var lines = new List<string>();
            api.ReportResult(0, false, x => lines.Add(x));        // (no tree: the line says LATER at once, as Godot's tests' client)
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | " + ServerApi.LATER_LINE));
        }
    }
}
