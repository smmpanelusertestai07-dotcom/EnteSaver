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

        int Gets(string tid)
        {
            int n = 0;
            foreach (HttpReq r in http.Sent)
            {
                if (r.Method == "GET" && PathOf(r).EndsWith("/v1/t/" + tid, StringComparison.Ordinal))
                    n++;
            }
            return n;
        }

        /// The seat comes first (the ticket is asked for), then the beats; and the match that seat brings is the match server's to
        /// decide, whatever its room looked like when its ticket went: the phone reads what was settled and never votes.
        [Test]
        public void AMatchOfTheMatchServerBeatsOnceSeatedAndIsNeverVotedOn()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            api.PaidResult = new PhoneVotes();                   // (its ticket went with its room gone: RoomsHooks.StartMatch left the votes)
            api.Paid = RefereePaid("t5");
            GDict asked = api.Paid;
            api.SeatAsked();
            for (int i = 0; i < 5; i++)
                api.Process(ServerApi.BEAT_S);
            Assert.That(Posts("t5", "beat"), Is.EqualTo(0), "no beat while its seat is asked for: nobody plays it yet");
            api.SeatFound(asked);
            Assert.That(api.PaidMatchNow() && api.ResultDue(), Is.True, "seated: the match on is the challenge's");
            http.Answer(409, Dict("ok", false, "err", "referee"));
            api.Process(0.1);
            Assert.That(Posts("t5", "beat"), Is.EqualTo(1), "the first beat as the match begins");
            http.Answer(409, Dict("ok", false, "err", "referee"));
            api.Process(ServerApi.BEAT_S + 0.1);
            Assert.That(Posts("t5", "beat"), Is.EqualTo(2), "\"the match server decides\" is no end of the beats");
            http.Answer(200, Dict("ok", true, "state", "started"));
            api.Process(ServerApi.BEAT_S + 0.1);
            Assert.That(Posts("t5", "beat"), Is.EqualTo(3));
            var lines = new List<string>();
            http.Answer(200, Dict("ok", true, "t", Dict("state", "refunded", "outcome", Dict("win_team", -1L)), "me", Dict("st", "refunded", "prize", 0L)));
            api.ReportResult(0, false, x => lines.Add(x));
            Assert.That(Gets("t5") == 1 && Posts("t5", "result") == 0, Is.True, "one read, no vote");
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | ENTRY FEE 20 REFUNDED"), "a match called off: the fee is back, nothing lost");
        }

        /// A match of the match server that ended with no results screen (called off, the other side gone): the lobby reads what was
        /// settled of it, once.
        [Test]
        public void APaidMatchWithoutAResultsScreenIsReadOnceForTheLobby()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            var lines = new List<string>();
            Assert.That(api.ReadPaidEnd(x => lines.Add(x)), Is.False, "no paid match was on");
            api.PaidResult = new RefereeResult();
            RefereeMatchStarts(api, "t5");
            api.UnbindPaid();                                    // (back in the lobby)
            api.PaidResult = new PhoneVotes();
            api.UnbindPaid();
            api.Paid = new GDict();                              // (its room is gone: the challenge is let go)
            http.Clear();
            http.Answer(200, Dict("ok", true, "t", Dict("state", "refunded", "outcome", Dict("win_team", -1L)), "me", Dict("st", "refunded", "prize", 0L)));
            Assert.That(api.ReadPaidEnd(x => lines.Add(x)), Is.True);
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | ENTRY FEE 20 REFUNDED"));
            Assert.That(http.Sent.Count == 1 && Gets("t5") == 1, Is.True, "one read, no vote");
            Assert.That(api.ReadPaidEnd(x => lines.Add(x)), Is.False, "once a match");
            Assert.That(http.Sent.Count, Is.EqualTo(1));
            // the winner of a match the other side left
            api.PaidResult = new RefereeResult();
            RefereeMatchStarts(api, "t6");
            api.UnbindPaid();
            lines.Clear();
            http.Answer(200, Dict("ok", true, "t", Dict("state", "done", "outcome", Dict("win_team", 1L, "prize_each", 38L, "winners", List(cloud.MyId))),
                "me", Dict("st", "won", "prize", 38L)));
            Assert.That(api.ReadPaidEnd(x => lines.Add(x)), Is.True);
            Assert.That(Lines(lines), Is.EqualTo(ServerApi.WAITING_LINE + " | +38 DIAMONDS WON"));
        }

        [Test]
        public void OnlyAMatchOfTheMatchServerWithNoResultYetIsReadForTheLobby()
        {
            using var env = new ServerUrlEnv(TestServer);
            ServerApi api = Api();
            var lines = new List<string>();
            void Nothing(string why)
            {
                http.Clear();
                Assert.That(api.ReadPaidEnd(x => lines.Add(x)), Is.False, why);
                Assert.That(lines.Count == 0 && http.Sent.Count == 0, Is.True, why + ": nothing asked or said");
            }
            api.PaidResult = new RefereeResult();
            RefereeMatchStarts(api, "t5");
            http.Answer(200, Dict("ok", true, "t", Dict("state", "done", "outcome", Dict("win_team", 1L)), "me", Dict("st", "won", "prize", 38L)));
            api.ReportResult(0, false, null);
            api.UnbindPaid();
            Nothing("its results screen read it");
            RefereeMatchStarts(api, "t6");
            api.UnbindPaid();
            Assert.That(api.ReadPaidEnd(null), Is.False, "the player left it himself: nothing to tell");
            Nothing("let go");
            api.Paid = RefereePaid("t7");
            api.UnbindPaid();
            Nothing("started, no match of it was on");
            api.PaidResult = new PhoneVotes();
            RefereeMatchStarts(api, "t8");
            api.UnbindPaid();
            Nothing("the phones' own match");
        }
    }
}
