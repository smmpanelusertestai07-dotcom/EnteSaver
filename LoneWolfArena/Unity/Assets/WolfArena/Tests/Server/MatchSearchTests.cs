// online lane, tests only: Assets/WolfArena/Tests/Server/MatchSearchTests.cs, assembly WolfArena.Server.Tests.
// MatchSearch (Scripts/Server/MatchSearch.cs): the phone's search for a seat, call by call against answers of wa-api's
// POST /v1/match/ticket as server/src/match.js gives them (design/MATCH_SERVER.txt TICKETS and MATCHMAKING), and through
// the game's ServerApi on FakeHttp: a signed POST to the ticket path that the phone's own key signed, and nothing to the
// live server while ServerConfig.LiveWrites is off.
// sp-net: the seat on disk (MatchResume: its q, fields, gun numbers and note, never its ticket; offered only in the
// room's 30 s and with these numbers; a counted seat too late counts as LEFT once) and the lobby's way back
// (MatchRejoin: the saved q asked at once, the same room's seat taken; another room, a new search, a refusal or the
// window passing lose it with cloud.gd's rejoin notice; LEAVE MATCH gives it up without one). The seat's time while the
// match is on is written beside the picture (FileJobs), and whoever uses the file after it finds it written.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Save;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public class MatchSearchTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string Ticket = "eyJyIjoicS0xIn0.c2lnbmF0dXJlLW9mLXRoZS10aWNrZXQ";

        // the asks a search made (their bodies) and the answers still to give (in order)
        readonly List<GDict> asked = new List<GDict>();
        readonly List<Action<ServerReply>> pending = new List<Action<ServerReply>>();
        int qs;

        [SetUp]
        public void TheSeatsTimeAtOnce() => FileJobs.AtOnce = true;    // (the tests of the worker take it back)

        [TearDown]
        public void NoFileOnItsWay()
        {
            FileJobs.Wait();
            FileJobs.AtOnce = false;
        }

        MatchSearch NewSearch()
        {
            asked.Clear();
            pending.Clear();
            qs = 0;
            return new MatchSearch((body, done) =>
            {
                asked.Add(body);
                pending.Add(done);
            }, () => "q" + (++qs).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        // wa-api's answers as ServerApi hands them over (its numbers are doubles: GodotJson's parse)
        static ServerReply Ok(GDict data)
        {
            data["ok"] = true;
            return new ServerReply { Ok = true, Data = data, Err = "", Code = 200 };
        }

        static ServerReply No(string err, int code, GDict data = null)
        {
            data = data ?? new GDict();
            data["ok"] = false;
            if (err != "net")
                data["err"] = err;
            return new ServerReply { Ok = false, Data = data, Err = err, Code = err == "net" ? 0 : code };
        }

        static GDict SeatAnswer(string room = "q-0123456789abcdef01234567", double slot = 2, double team = 0, double mode = 2,
            string url = "wss://wa-match.example/v1/match/q-0123456789abcdef01234567", string ticket = Ticket)
        {
            return Dict("room", room, "slot", slot, "team", team, "mode", mode, "url", url, "ticket", ticket);
        }

        static GDict WaitAnswer(double retryMs) => Dict("wait", true, "retry_ms", retryMs, "waiting", 3.0);

        // the oldest answer still to give
        void Give(ServerReply reply)
        {
            Assert.That(pending.Count, Is.GreaterThan(0), "an ask is out");
            Action<ServerReply> done = pending[0];
            pending.RemoveAt(0);
            done(reply);
        }

        // whole frames of 1/60 s (as the game's frames: their sum is never exactly the seconds)
        static void Frames(MatchSearch s, double seconds, double frame = 1.0 / 60)
        {
            long n = (long)Math.Round(seconds / frame);
            for (long i = 0; i < n; i++)
                s.Process(frame);
        }

        [Test]
        public void AQuickMatchAsksAtOnceWithItsFieldsAndANewQ()
        {
            MatchSearch s = NewSearch();
            s.Quick(2, 1, 2, new[] { "a1", "b2" }, "wolf_01");
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Asking));
            Assert.That(asked.Count, Is.EqualTo(1));
            GDict body = asked[0];
            Assert.That(body.Get("q"), Is.EqualTo("q1"));
            Assert.That(body.Get("mode"), Is.EqualTo(2L));
            Assert.That(body.Get("proto"), Is.EqualTo(1L));
            Assert.That(body.Get("numbers"), Is.EqualTo(2L));
            Assert.That(body.Get("group"), Is.EqualTo(new List<object> { "a1", "b2" }));
            Assert.That(body.Get("outfit"), Is.EqualTo("wolf_01"));
            Assert.That(GodotJson.Stringify(body), Does.Contain("\"mode\":2").And.Contain("\"proto\":1").And.Contain("\"numbers\":2"),
                "whole numbers, as wa-api's isInt takes them");

            s.Quick(1, 1, 2);
            Assert.That(asked[1].Get("q"), Is.EqualTo("q2"), "a new search: a new q (it gives the old seat up)");
            Assert.That(asked[1].Has("group"), Is.False);
            Assert.That(asked[1].Has("outfit"), Is.False);
        }

        [Test]
        public void AWaitAsksAgainWithTheSameQAfterItsRetryMs()
        {
            MatchSearch s = NewSearch();
            s.Quick(3, 1, 2);
            Give(Ok(WaitAnswer(1500)));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Waiting));
            Assert.That(s.Lobby.Get("waiting"), Is.EqualTo(3.0), "the wait answer kept for the screen");
            Frames(s, 1.4);
            Assert.That(asked.Count, Is.EqualTo(1), "not before retry_ms");
            Frames(s, 0.2);
            Assert.That(asked.Count, Is.EqualTo(2));
            Assert.That(asked[1].Get("q"), Is.EqualTo(asked[0].Get("q")), "the same q: the same place in the queue");
            Assert.That(asked[1].Get("mode"), Is.EqualTo(3L));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Asking));
            Frames(s, 10);
            Assert.That(asked.Count, Is.EqualTo(2), "one ask out at a time");
        }

        [Test]
        public void ASeatIsToldOnceWithItsFieldsAndItsTextNeverShowsTheTicket()
        {
            MatchSearch s = NewSearch();
            var seats = new List<MatchSeat>();
            s.Seated += seats.Add;
            s.Quick(2, 1, 2);
            Give(Ok(WaitAnswer(2000)));
            Frames(s, 2.0);
            Give(Ok(SeatAnswer()));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
            Assert.That(seats.Count, Is.EqualTo(1));
            MatchSeat seat = s.Seat;
            Assert.That(seats[0], Is.SameAs(seat));
            Assert.That(seat.Room, Is.EqualTo("q-0123456789abcdef01234567"));
            Assert.That((seat.Slot, seat.Team, seat.Mode), Is.EqualTo((2, 0, 2)));
            Assert.That(seat.Url, Is.EqualTo("wss://wa-match.example/v1/match/q-0123456789abcdef01234567"));
            Assert.That(seat.Ticket, Is.EqualTo(Ticket));
            Assert.That(seat.ToString(), Is.EqualTo("seat 2 team 0 mode 2 in q-0123456789abcdef01234567"));
            Assert.That(seat.ToString(), Does.Not.Contain(Ticket));
            Frames(s, 30);
            Assert.That(asked.Count, Is.EqualTo(2), "seated: nothing more is asked");
        }

        [Test]
        public void AQuickMatchsSeatNamesAnOpponentAndATeammate()
        {
            foreach ((object vs, string want) in new (object, string)[] { ("WOLF7", "WOLF7"), (null, ""), (7.0, ""), ("", "") })
            {
                MatchSearch s = NewSearch();
                s.Quick(1, 1, 2);
                GDict answer = SeatAnswer(mode: 1);
                if (vs != null)
                    answer["vs"] = vs;
                Give(Ok(answer));
                Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
                Assert.That(s.Seat.Vs, Is.EqualTo(want));
                Assert.That(s.Seat.With, Is.EqualTo(""), "a 1 vs 1 has no teammate");
                Assert.That(s.Seat.ToString(), Does.Not.Contain("WOLF7"), "no name in the log");
                MatchSearch team = NewSearch();
                team.Quick(2, 1, 2);
                answer = SeatAnswer(mode: 2);
                answer["vs"] = "KABIR";
                if (vs != null)
                    answer["with"] = vs;
                Give(Ok(answer));
                Assert.That(team.State, Is.EqualTo(MatchSearchState.Seated));
                Assert.That((team.Seat.With, team.Seat.Vs), Is.EqualTo((want, "KABIR")));
                Assert.That(team.Seat.ToString(), Does.Not.Contain("WOLF7").And.Not.Contain("KABIR"));
            }
        }

        [Test]
        public void EveryAskSaysWhichMapsThisGameHasAndTheSeatNamesItsRoomsMap()
        {
            MatchSearch s = NewSearch();
            s.Quick(2, 1, 2);
            var here = new List<object>();
            foreach (int id in Maps.Ids)
                here.Add((long)id);
            Assert.That(asked[0].Get("maps"), Is.EqualTo(here), "every map of this game");
            Assert.That(GodotJson.Stringify(asked[0]), Does.Contain("\"maps\":[1"), "whole numbers, the first arena's first");
            Assert.That(s.Fields.Has("maps"), Is.False, "never in the search's own fields (a saved seat asks with this game's maps)");
            Give(Ok(WaitAnswer(1000)));
            Frames(s, 1.1);
            Assert.That(asked[1].Get("maps"), Is.EqualTo(here), "the next ask too");
            Give(Ok(SeatAnswer()));
            Assert.That(s.Seat.Map, Is.EqualTo(Maps.First), "a seat that names none: the first arena");

            foreach ((object said, int want) in new (object, int)[] { (7.0, 7), (1.0, 1), (0.0, 1), (256.0, 1), (1.5, 1), ("7", 1) })
            {
                GDict answer = SeatAnswer();
                answer["map"] = said;
                MatchSeat seat = MatchSearch.SeatOf(answer);
                Assert.That(seat, Is.Not.Null);
                Assert.That(seat.Map, Is.EqualTo(want), GodotJson.Stringify(answer));
                Assert.That(seat.ToString(), want == 1 ? Does.Not.Contain("map") : Does.Contain(" map 7 in "));
            }
        }

        [Test]
        public void ASeatNotOfASeatsFormEndsTheSearch()
        {
            GDict[] broken =
            {
                SeatAnswer(room: ""), SeatAnswer(room: "q-1/../x"), SeatAnswer(room: new string('a', 65)),
                SeatAnswer(slot: 255), SeatAnswer(slot: 1.5), SeatAnswer(team: -1), SeatAnswer(mode: 0), SeatAnswer(mode: 5),
                SeatAnswer(url: ""), SeatAnswer(ticket: ""), SeatAnswer(ticket: new string('t', 1025)),
                Dict("room", "q-1", "slot", "2", "team", 0.0, "mode", 2.0, "url", "wss://x/v1/match/q-1", "ticket", Ticket),
            };
            foreach (GDict answer in broken)
            {
                MatchSearch s = NewSearch();
                var failed = new List<string>();
                s.Failed += failed.Add;
                s.Quick(2, 1, 2);
                Give(Ok(answer));
                Assert.That(s.State, Is.EqualTo(MatchSearchState.Failed), GodotJson.Stringify(answer));
                Assert.That(failed, Is.EqualTo(new[] { "match_off" }));
                Assert.That(s.Seat, Is.Null);
            }
            Assert.That(MatchSearch.SeatOf(SeatAnswer(slot: 254, team: 254, mode: 4, ticket: new string('t', 1024))), Is.Not.Null, "the limits themselves");
        }

        [Test]
        public void PassingErrorsAskAgainLaterAndAfterTwentySecondsWithoutProgressTheSearchFails()
        {
            // no answer at all (ServerApi's "net" at once): 2, 4, 8 s, then what is left of the 20 s
            MatchSearch s = NewSearch();
            var failed = new List<string>();
            s.Failed += failed.Add;
            s.Quick(2, 1, 2);
            var asksAt = new List<double>();
            double t = 0;
            const double frame = 1.0 / 60;
            int seen = 0;
            while (s.State != MatchSearchState.Failed && t < 60)
            {
                while (pending.Count > 0)
                    Give(No("net", 0));
                if (asked.Count > seen)
                {
                    asksAt.Add(Math.Round(t, 1));
                    seen = asked.Count;
                }
                s.Process(frame);
                t += frame;
            }
            Assert.That(asksAt, Is.EqualTo(new[] { 0.0, 2.0, 6.0, 14.0, 20.0 }));
            Assert.That(failed, Is.EqualTo(new[] { "net" }));
            Assert.That(s.Err, Is.EqualTo("net"));
            foreach (GDict body in asked)
                Assert.That(body.Get("q"), Is.EqualTo("q1"));

            // a wait or a seat moves it on: the clock starts again
            foreach (string err in new[] { "full", "match_off", "slow" })
            {
                s = NewSearch();
                s.Quick(2, 1, 2);
                Give(No(err, err == "slow" ? 429 : 503));
                Assert.That(s.State, Is.EqualTo(MatchSearchState.Waiting), err);
                Assert.That(s.Err, Is.EqualTo(err));
                Assert.That(s.WaitS, Is.EqualTo(MatchSearch.RETRY_S));
                Frames(s, 2.0);
                Give(Ok(WaitAnswer(2000)));
                Assert.That(s.Err, Is.EqualTo(""), "a wait clears it");
                Frames(s, 2.0);
                Give(No(err, 503));
                Assert.That(s.WaitS, Is.EqualTo(MatchSearch.RETRY_S), "the wait starts from 2 s again");
            }
        }

        [Test]
        public void CloudflaresDailyCapEndsTheSearchAtOnce()
        {
            // ServerApi.DAY_CAP_ERR (Cloudflare's Error 1027 page until 05:30 IST): asking again does not help, so the
            // search ends with the servers-busy words and asks nothing more (no internet, "net", still asks again)
            MatchSearch s = NewSearch();
            var failed = new List<string>();
            s.Failed += failed.Add;
            s.Quick(2, 1, 2);
            Give(new ServerReply { Ok = false, Data = new GDict(), Err = ServerApi.DAY_CAP_ERR, Code = 429 });
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Failed));
            Assert.That(failed, Is.EqualTo(new[] { ServerApi.DAY_CAP_ERR }));
            Frames(s, 60);
            Assert.That(asked.Count, Is.EqualTo(1), "nothing asked after it");
        }

        [Test]
        public void ABanEndsTheSearchWithItsEndAndLevel()
        {
            MatchSearch s = NewSearch();
            s.Quick(2, 1, 2);
            Give(No("banned", 403, Dict("until", 1767225600.0, "level", 2.0)));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Failed));
            Assert.That(s.Err, Is.EqualTo("banned"));
            Assert.That(s.BanUntil, Is.EqualTo(1767225600L));
            Assert.That(s.BanLevel, Is.EqualTo(2L));
            Frames(s, 60);
            Assert.That(asked.Count, Is.EqualTo(1), "nothing asked after it");

            s = NewSearch();
            s.Quick(2, 1, 2);
            Give(No("banned", 403, Dict("until", 0.0, "level", 4.0)));
            Assert.That((s.BanUntil, s.BanLevel), Is.EqualTo((0L, 4L)), "for good");
        }

        [Test]
        public void EveryOtherRefusalEndsTheSearchAtOnce()
        {
            foreach (string err in new[] { "version", "bad", "group", "player", "owner", "none", "code", "state", "sides", "closed", "blocked", "server_full" })
            {
                MatchSearch s = NewSearch();
                var failed = new List<string>();
                s.Failed += failed.Add;
                s.Quick(2, 1, 2);
                Give(No(err, 409));
                Assert.That(s.State, Is.EqualTo(MatchSearchState.Failed), err);
                Assert.That(failed, Is.EqualTo(new[] { err }));
                Frames(s, 60);
                Assert.That(asked.Count, Is.EqualTo(1), err + ": nothing asked after it");
            }
        }

        [Test]
        public void LeaveSendsLeaveAndTheAnswerStillOutIsDropped()
        {
            MatchSearch s = NewSearch();
            var seats = new List<MatchSeat>();
            s.Seated += seats.Add;
            s.Quick(2, 1, 2);
            s.Leave();
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Idle));
            Assert.That(asked.Count, Is.EqualTo(2));
            Assert.That(GodotJson.Stringify(asked[1]), Is.EqualTo("{\"leave\":true}"), "{leave: true} alone (TICKETS)");
            Give(Ok(SeatAnswer()));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Idle), "the seat that came after: dropped");
            Assert.That(seats, Is.Empty);
            Give(Ok(Dict("left", true)));
            Frames(s, 60);
            Assert.That(asked.Count, Is.EqualTo(2));

            s = NewSearch();
            s.Leave();
            Assert.That(asked, Is.Empty, "nothing asked, nothing to leave");
        }

        [Test]
        public void AnAnswerToAnEarlierSearchIsDropped()
        {
            MatchSearch s = NewSearch();
            s.Quick(2, 1, 2);
            s.Quick(3, 1, 2);
            Give(Ok(SeatAnswer(mode: 2)));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Asking), "the first search's answer");
            Give(Ok(SeatAnswer(mode: 3)));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Seated));
            Assert.That(s.Seat.Mode, Is.EqualTo(3));
        }

        [Test]
        public void AgainAsksTheSameQForAFreshTicket()
        {
            MatchSearch s = NewSearch();
            var seats = new List<MatchSeat>();
            s.Seated += seats.Add;
            s.Quick(2, 1, 2);
            Give(Ok(SeatAnswer()));
            s.Again();
            Assert.That(asked.Count, Is.EqualTo(2));
            Assert.That(asked[1].Get("q"), Is.EqualTo(asked[0].Get("q")));
            Assert.That(asked[1].Get("mode"), Is.EqualTo(2L));
            Assert.That(s.State, Is.EqualTo(MatchSearchState.Asking));
            Give(Ok(SeatAnswer(ticket: Ticket + "x")));
            Assert.That(seats.Count, Is.EqualTo(2));
            Assert.That(s.Seat.Ticket, Is.EqualTo(Ticket + "x"));

            s = NewSearch();
            s.Again();
            Assert.That(asked, Is.Empty, "no search: nothing to ask again");
        }

        [Test]
        public void RetryMsIsKeptWithinItsBounds()
        {
            Assert.That(MatchSearch.RetryS(null), Is.EqualTo(2.0));
            Assert.That(MatchSearch.RetryS("1500"), Is.EqualTo(2.0), "not a number");
            Assert.That(MatchSearch.RetryS(double.NaN), Is.EqualTo(2.0));
            Assert.That(MatchSearch.RetryS(1500.0), Is.EqualTo(1.5));
            Assert.That(MatchSearch.RetryS(1500L), Is.EqualTo(1.5));
            Assert.That(MatchSearch.RetryS(0.0), Is.EqualTo(0.5));
            Assert.That(MatchSearch.RetryS(-5.0), Is.EqualTo(0.5));
            Assert.That(MatchSearch.RetryS(1e12), Is.EqualTo(30.0));
            Assert.That(MatchSearch.RetryS(double.PositiveInfinity), Is.EqualTo(30.0));
        }

        [Test]
        public void AQIsTwentyFourOfTheSixtyFourLettersAndNewEachTime()
        {
            Assert.That(MatchSearch.Q_CHARS.Length, Is.EqualTo(64));
            var seen = new HashSet<string>();
            for (int i = 0; i < 200; i++)
            {
                string q = MatchSearch.NewQ();
                Assert.That(Regex.IsMatch(q, "^[A-Za-z0-9_-]{24}$"), Is.True, q);
                Assert.That(seen.Add(q), Is.True, "a new q each time");
            }
        }

        // ------------------------------------------------------------------------------------- through ServerApi

        ServerApi Api(FakeHttp http, TestCloud cloud)
        {
            var api = new ServerApi(http, new TestClock(), new MemoryFiles(), null, new TestLog())
            {
                Cloud = cloud, RecoveryPath = "user://match_search_recovery.json", BonusPath = "user://match_search_bonus.json",
            };
            api.ShownForTests = () => false;
            api.CfgT = 1.0e9;
            api.OrdersChecked = true;
            api.InTree = false;
            return api;
        }

        [Test]
        public void ThroughServerApiAnAskIsAPostToTheTicketPathSignedWithThePhonesKey()
        {
            using var env = new ServerUrlEnv(TestServer);
            var http = new FakeHttp();
            var cloud = new TestCloud();
            ServerApi api = Api(http, cloud);
            var search = new MatchSearch(api);
            http.Answer(200, Dict("ok", true, "wait", true, "retry_ms", 2000L, "waiting", 1L, "now", 1764950400000L));
            http.Answer(200, Dict("ok", true, "room", "q-abc", "slot", 1L, "team", 1L, "mode", 1L,
                "url", "wss://wa-match.example/v1/match/q-abc", "ticket", Ticket, "now", 1764950401000L));
            search.Quick(1, 1, 2);
            Assert.That(search.State, Is.EqualTo(MatchSearchState.Waiting));
            Frames(search, 2.0);
            Assert.That(search.State, Is.EqualTo(MatchSearchState.Seated));
            Assert.That(search.Seat.Url, Is.EqualTo("wss://wa-match.example/v1/match/q-abc"));

            Assert.That(http.Sent.Count, Is.EqualTo(2));
            foreach (HttpReq r in http.Sent)
            {
                Assert.That(r.Method, Is.EqualTo("POST"));
                Assert.That(r.Url, Is.EqualTo(TestServer + MatchSearch.TICKET_PATH));
                Dictionary<string, string> h = FakeHttp.Headers(r);
                Assert.That(h["X-WA-Id"], Is.EqualTo(cloud.MyId));
                Assert.That(h["Content-Type"], Is.EqualTo("application/json"));
                string signed = Wa1.SignedText("POST", MatchSearch.TICKET_PATH, FakeHttp.LongHeader(r, "X-WA-Ts"), r.Body);
                Assert.That(cloud.Verify(signed, h["X-WA-Sig"]), Is.True, "WA1: the phone's key signed this very request");
                var body = (GDict)GodotJson.ParseString(r.Body);
                Assert.That(body.Get("q"), Is.EqualTo(search.Q));
                Assert.That(body.Get("mode"), Is.EqualTo(1.0));
                Assert.That(body.Get("proto"), Is.EqualTo(1.0));
                Assert.That(body.Get("numbers"), Is.EqualTo(2.0));
            }
            Assert.That(FakeHttp.LongHeader(http.Sent[1], "X-WA-Ts"), Is.GreaterThan(FakeHttp.LongHeader(http.Sent[0], "X-WA-Ts")));
        }

        [Test]
        public void ABuildWithLiveWritesOffNeverAsksTheLiveServerAndGivesUpWithNet()
        {
            Assert.That(ServerConfig.LiveWrites, Is.False, "every dev and test build");
            using var env = new ServerUrlEnv(ServerApi.BASE_URL);   // (a player build's server, named on purpose: FakeHttp sends nothing)
            var http = new FakeHttp();
            ServerApi api = Api(http, new TestCloud());
            var search = new MatchSearch(api);
            var failed = new List<string>();
            search.Failed += failed.Add;
            search.Quick(2, 1, 2);
            Assert.That(search.State, Is.EqualTo(MatchSearchState.Waiting));
            Assert.That(search.Err, Is.EqualTo("net"));
            Frames(search, 25);
            Assert.That(http.Sent, Is.Empty, "nothing to the live server");
            Assert.That(failed, Is.EqualTo(new[] { "net" }));
        }

        // ------------------------------------------------------------------------------------- the ban's reason (REPORT A PLAYER)

        [Test]
        public void ABanSaysWhyAndANewSearchForgetsIt()
        {
            MatchSearch s = NewSearch();
            s.Quick(2, 1, 2);
            Give(No("banned", 403, Dict("until", 1767225600.0, "level", 1.0, "reason", "aim")));
            Assert.That((s.Err, s.BanUntil, s.BanLevel, s.BanReason), Is.EqualTo(("banned", 1767225600L, 1L, "aim")));
            Assert.That(BanWords.Why(s.BanReason), Is.EqualTo("AIM HELP WAS FOUND IN YOUR MATCHES."));
            s.Quick(2, 1, 2);
            Assert.That((s.BanUntil, s.BanLevel, s.BanReason), Is.EqualTo((0L, 0L, "")), "a new search starts with no ban");
            Give(No("banned", 403, Dict("until", 0.0, "level", 3.0, "reason", "abuse_chat")));
            Assert.That((s.BanUntil, s.BanReason), Is.EqualTo((0L, "abuse_chat")));
            Assert.That(BanWords.Until(s.BanUntil), Is.EqualTo("FOR GOOD"));
        }

        [Test]
        public void ABanWithNoReasonOrAnOddOneSaysTheRulesLine()
        {
            foreach (object odd in new object[] { null, 5.0, true, "", "AIM", "aim help", "aim-2", "x123456789x123456789x12345" })
            {
                MatchSearch s = NewSearch();
                s.Quick(2, 1, 2);
                GDict data = Dict("until", 1767225600.0, "level", 1.0);
                if (odd != null)
                    data["reason"] = odd;
                Give(No("banned", 403, data));
                Assert.That(s.BanReason, Is.EqualTo(""), "" + odd);
                Assert.That(BanWords.Why(s.BanReason), Is.EqualTo("BREAKING THE GAME'S RULES."));
            }
            MatchSearch other = NewSearch();
            other.Quick(2, 1, 2);
            Give(No("version", 426, Dict("reason", "aim")));
            Assert.That(other.BanReason, Is.EqualTo(""), "only a ban has a reason");
        }

        // ------------------------------------------------------------------ the seat on disk (MatchResume)

        sealed class Files : IFileStore
        {
            public readonly Dictionary<string, string> Text = new Dictionary<string, string>(StringComparer.Ordinal);
            public string Root => "memory";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => Text.ContainsKey(userPath);
            public string ReadText(string userPath) => Text.TryGetValue(userPath, out string t) ? t : null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text)
            {
                if (text == null) return false;
                Text[userPath] = text;
                return true;
            }
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath)
            {
                if (!Text.TryGetValue(fromUserPath, out string t)) return false;
                Text.Remove(fromUserPath);
                Text[toUserPath] = t;
                return true;
            }
            public bool Remove(string userPath) => Text.Remove(userPath);
            public string[] List(string userDirPath) => new string[0];
        }

        const string Room = "q-0123456789abcdef01234567";

        // a seat on disk as OnlineMatch keeps it: a DUO's (mode 2) found with q1 at `t`, played with gun numbers 2,
        // with `note` (null: none yet)
        MatchSearch SavedSeat(IFileStore files, long t, GDict note = null, double mode = 2)
        {
            MatchSearch s = NewSearch();
            s.Quick((int)mode, 1, 2);
            Give(Ok(SeatAnswer(mode: mode)));
            Assert.That(MatchResume.Save(files, s.Seat, s.Q, s.Fields, t, 2, note), Is.True);
            return s;
        }

        // cloud.gd note_match's note of a counted DUO at 2 rounds to 1, against RIVAL
        static GDict CountedNote() =>
            MatchResume.NoteOf(true, 2, 1, "LONE WOLF · DUO", "duo", 4, "RIVAL", "0123456789abcdef0123456789abcdef");

        static GameState NewGame() => new GameState(new MemoryFiles(), new TestClock(), null, new TestLog());

        static GDict LastHistory(GameState game)
        {
            var history = (System.Collections.IList)game.Profile.Get("history");
            Assert.That(history, Is.Not.Null.And.Not.Empty, "a HISTORY entry");
            return (GDict)history[0];
        }

        static int HistoryCount(GameState game) => ((System.Collections.IList)game.Profile.Get("history")).Count;

        [Test]
        public void TheSeatGoesOnDiskWithItsQFieldsNumbersAndNoteButNeverItsTicket()
        {
            var files = new Files();
            MatchSearch s = SavedSeat(files, 1000000L);
            Assert.That(files.Exists(MatchResume.PATH), Is.True);
            Assert.That(files.Exists(MatchResume.PATH + ".tmp"), Is.False, "written whole, then renamed");
            Assert.That(files.ReadText(MatchResume.PATH), Does.Not.Contain(Ticket), "the ticket is a secret: never written");
            MatchResumeSeat seat = MatchResume.Load(files);
            Assert.That(seat.Room, Is.EqualTo(Room));
            Assert.That(seat.Url, Is.EqualTo("wss://wa-match.example/v1/match/q-0123456789abcdef01234567"));
            Assert.That(seat.Q, Is.EqualTo("q1"));
            Assert.That((seat.Slot, seat.Team, seat.Mode, seat.T, seat.Numbers), Is.EqualTo((2, 0, 2, 1000000L, 2)));
            Assert.That(GV.Int(seat.Ask.Get("mode")), Is.EqualTo(2));
            Assert.That(seat.Ask.Has("q"), Is.False);
            Assert.That(seat.Note.Count, Is.EqualTo(0), "no note before the match's view wrote one");
            Assert.That(seat.Counted, Is.False);
            Assert.That(seat.Enemy, Is.EqualTo("PLAYER"), "cloud.gd's opponent without a name");
            Assert.That(MatchResume.Touch(files, 1004000L), Is.True);
            Assert.That(MatchResume.Load(files).T, Is.EqualTo(1004000L), "the phone was in the match then");

            // cloud.gd note_match: the note goes with the seat, and a seat played again keeps the note it had
            Assert.That(MatchResume.Note(files, CountedNote()), Is.True);
            seat = MatchResume.Load(files);
            Assert.That(seat.Counted, Is.True);
            Assert.That(seat.Enemy, Is.EqualTo("RIVAL"));
            Assert.That(GV.Int(seat.Note.Get(MatchResume.NOTE_MINE)), Is.EqualTo(2));
            Assert.That(GV.Int(seat.Note.Get(MatchResume.NOTE_ROUND)), Is.EqualTo(4));
            Assert.That(MatchResume.Save(files, s.Seat, s.Q, s.Fields, 1010000L, 2, seat.Note), Is.True);
            Assert.That(MatchResume.Load(files).Counted, Is.True, "the note kept with the seat found again");
            MatchResume.Clear(files);
            Assert.That(MatchResume.Note(files, CountedNote()), Is.False, "no seat: no note");
            Assert.That(MatchResume.Touch(files, 1011000L), Is.False);
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
        }

        /// The match plays on while a slow phone writes the seat's time (the worker's: FileJobs), and the file is whole after.
        [Test]
        public void TheSeatsTimeIsWrittenBesideThePicture()
        {
            var files = new SlowFiles();
            SavedSeat(files, 1000000L, CountedNote());
            FileJobs.AtOnce = false;
            int before = files.Written;
            files.Hold();
            Assert.That(MatchResume.Touch(files, 1005000L), Is.True, "given");
            Assert.That(MatchResume.Touch(files, 1010000L), Is.True, "and the next one, the first still being written");
            Assert.That(files.Written, Is.EqualTo(before), "back before the phone has written anything");
            files.LetGo();
            FileJobs.Wait();
            Assert.That(files.Written, Is.EqualTo(before + 2));
            Assert.That(files.List("user://"), Is.EqualTo(new[] { "match_seat.json" }), "written whole, then renamed");
            MatchResumeSeat seat = MatchResume.Load(files);
            Assert.That(seat, Is.Not.Null);
            Assert.That((seat.Room, seat.Q, seat.T, seat.Counted), Is.EqualTo((Room, "q1", 1010000L, true)), "the last time, the rest as it was");
            Assert.That(files.Most, Is.EqualTo(1));
            Assert.That(MatchResume.Touch(null, 1015000L), Is.False, "nothing is kept without a store");
        }

        /// Everything else that is done with the seat's file comes after a time still on its way: it is read with it, a note
        /// and the time never undo each other, a new seat's file stays its own, and a file that is gone does not come back.
        [Test]
        public void WhoeverUsesTheSeatAfterItsTimeFindsItWritten()
        {
            var files = new SlowFiles();
            GameState game = NewGame();
            MatchSearch s = SavedSeat(files, 1000000L);
            FileJobs.AtOnce = false;
            files.WriteMs = 40;
            // (the time is written beside the seat's file, step 1, and then takes its place, step 2)
            void OnItsWay(int step, long t) => files.During(step, () => MatchResume.Touch(files, t));

            OnItsWay(1, 1005000L);
            Assert.That(MatchResume.Load(files)?.T, Is.EqualTo(1005000L), "Load");

            OnItsWay(2, 1020000L);
            Assert.That(MatchResume.Offer(files, 1020000L + 28000L, 2, game)?.T, Is.EqualTo(1020000L), "Offer: 28 s after it, still offered");

            OnItsWay(1, 1025000L);
            Assert.That(MatchResume.Note(files, CountedNote()), Is.True);
            FileJobs.Wait();
            MatchResumeSeat seat = MatchResume.Load(files);
            Assert.That((seat.T, seat.Counted), Is.EqualTo((1025000L, true)), "Note: both are in the file");

            OnItsWay(1, 1030000L);
            Assert.That(MatchResume.Save(files, s.Seat, "q9", s.Fields, 1031000L, 2), Is.True);
            FileJobs.Wait();
            seat = MatchResume.Load(files);
            Assert.That((seat.Q, seat.T, seat.Counted), Is.EqualTo(("q9", 1031000L, false)), "Save: the file is the new seat's");

            OnItsWay(1, 1035000L);
            MatchResume.Clear(files);
            FileJobs.Wait();
            Assert.That(files.List("user://"), Is.Empty, "Clear: over for good, and the time on its way brings nothing back");
            MatchResume.Touch(files, 1040000L);
            FileJobs.Wait();
            Assert.That(files.List("user://"), Is.Empty, "nor does a later one");
            Assert.That(HistoryCount(game), Is.EqualTo(0));
            Assert.That(files.Most, Is.EqualTo(1), "never two at the file at once");
        }

        [Test]
        public void RejoinIsOfferedOnlyWhileTheRoomHoldsTheSlotWithTheseNumbersAndAnyOtherFileGoes()
        {
            var files = new Files();
            GameState game = NewGame();
            SavedSeat(files, 1000000L);
            Assert.That(MatchResume.Offer(files, 1000000L + 20000L, 2, game), Is.Not.Null, "20 s after: the room still holds it");
            Assert.That(MatchResume.LeftMs(MatchResume.Load(files), 1020000L), Is.EqualTo(10000L));
            Assert.That(MatchResume.Offer(files, 1000000L + MatchResume.WINDOW_MS - 1L, 2, game), Is.Not.Null, "1 ms left");
            Assert.That(MatchResume.Offer(files, 1000000L + MatchResume.WINDOW_MS, 2, game), Is.Null,
                "cloud.gd try_resume: no time left, no rejoin");
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "a seat too late goes");

            SavedSeat(files, 1000000L);
            Assert.That(MatchResume.Offer(files, 1000000L, 3, game), Is.Null, "another build's gun numbers (an update installed)");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            SavedSeat(files, 1000000L + MatchResume.WINDOW_MS + 5000L);
            Assert.That(MatchResume.Offer(files, 1000000L, 2, game), Is.Null, "a time ahead of the clock (it went back)");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);

            files.WriteText(MatchResume.PATH, "{not json");
            Assert.That(MatchResume.Offer(files, 1000000L, 2, game), Is.Null);
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "a broken file goes");
            files.WriteText(MatchResume.PATH, "{\"v\": 1, \"room\": \"" + Room + "\"}");
            Assert.That(MatchResume.Offer(files, 1000000L, 2, game), Is.Null);
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "another version's file goes");
            SavedSeat(files, 1000000L);
            MatchResume.Clear(files);
            Assert.That(MatchResume.Offer(files, 1000001L, 2, game), Is.Null, "over for good: no seat");
            Assert.That(MatchResume.Offer(null, 1000001L, 2, game), Is.Null);
            Assert.That(HistoryCount(game), Is.EqualTo(0), "none of them was counted: nothing recorded");
        }

        [Test]
        public void ACountedSeatTooLateCountsAsLeftOnceWithItsNotesScoreAndOpponent()
        {
            var files = new Files();
            GameState game = NewGame();
            SavedSeat(files, 1000000L, CountedNote());
            Assert.That(MatchResume.Offer(files, 1000000L + MatchResume.WINDOW_MS + 1L, 2, game), Is.Null);
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            // cloud.gd _record_resume_left: LEFT (a defeat), the note's score, mode and opponent, no kills, no XP
            GDict r = game.LastResult;
            Assert.That(GV.Truthy(r.Get("left")), Is.True);
            Assert.That(GV.Truthy(r.Get("won")) || GV.Truthy(r.Get("draw")) || GV.Truthy(r.Get("ended")), Is.False);
            Assert.That(r.Get("enemy"), Is.EqualTo("RIVAL"));
            Assert.That(r.Get("enemy_id"), Is.EqualTo("0123456789abcdef0123456789abcdef"));
            Assert.That(r.Get("mode"), Is.EqualTo("LONE WOLF · DUO"));
            Assert.That(r.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(r.Get("difficulty"), Is.EqualTo("ONLINE"));
            Assert.That((GV.Int(r.Get("score_player")), GV.Int(r.Get("score_bot"))), Is.EqualTo((2L, 1L)));
            Assert.That((GV.Int(r.Get("kills")), GV.Int(r.Get("xp"))), Is.EqualTo((0L, 0L)));
            GDict h = LastHistory(game);
            Assert.That(h.Get("result"), Is.EqualTo("left"), "HISTORY says LEFT");
            Assert.That(HistoryCount(game), Is.EqualTo(1));

            // once: a seat no longer counted records nothing; a note without its mode_id is LONE WOLF's
            var seat = new MatchResumeSeat { Room = Room, Q = "q1", Slot = 0, Mode = 1, T = 1L, Note = CountedNote() };
            Assert.That(MatchResume.RecordLeft(game, seat), Is.True);
            Assert.That(seat.Counted, Is.False, "the note is no longer counted");
            Assert.That(MatchResume.RecordLeft(game, seat), Is.False);
            Assert.That(HistoryCount(game), Is.EqualTo(2));
            seat.Note = MatchResume.NoteOf(true, 0, 0, "", "", 1, "", "");
            Assert.That(MatchResume.LeftResult(seat).Get("mode_id"), Is.EqualTo("lonewolf"));
            Assert.That(MatchResume.LeftResult(seat).Get("enemy"), Is.EqualTo("PLAYER"));
            Assert.That(MatchResume.LeftResult(null), Is.Null);
            Assert.That(MatchResume.RecordLeft(null, seat), Is.False, "no profile to record into");
        }

        [Test]
        public void TheWayBackAsksWithTheSavedQAndFieldsAndGetsAFreshTicket()
        {
            MatchSearch s = NewSearch();
            var seats = new List<MatchSeat>();
            s.Seated += seats.Add;
            GDict fields = Dict("mode", 3L, "proto", 1L, "numbers", 2L, "q", "ignored");
            s.Resume(fields, "savedQ_1");
            Assert.That(asked.Count, Is.EqualTo(1), "the first ask at once");
            Assert.That(asked[0].Get("q"), Is.EqualTo("savedQ_1"), "the same q: wa-api's same seat");
            Assert.That(GV.Int(asked[0].Get("mode")), Is.EqualTo(3));
            Assert.That(s.Q, Is.EqualTo("savedQ_1"));
            Give(Ok(SeatAnswer(ticket: "fresh.ticket")));
            Assert.That(seats.Count, Is.EqualTo(1));
            Assert.That(s.Seat.Ticket, Is.EqualTo("fresh.ticket"));
            var errs = new List<string>();
            MatchSearch bad = NewSearch();
            bad.Failed += errs.Add;
            bad.Resume(fields, "not a q!");
            Assert.That(bad.State, Is.EqualTo(MatchSearchState.Failed));
            Assert.That(errs, Is.EqualTo(new[] { "bad" }));
            Assert.That(asked, Is.Empty, "nothing asked with a broken q");
        }

        // ------------------------------------------------------------------ the lobby's way back (MatchRejoin)

        // the lobby's rejoin of a seat saved at 1000000 (`note`: null, none), begun `afterMs` later with numbers 2
        MatchRejoin BeginRejoin(Files files, GameState game, long afterMs, GDict note = null, double mode = 2)
        {
            SavedSeat(files, 1000000L, note, mode);
            MatchSearch rejoinSearch = NewSearch();
            return MatchRejoin.Begin(files, game, rejoinSearch, 1000000L + afterMs, 2);
        }

        [Test]
        public void TheLobbysRejoinAsksTheSavedQAtOnceAndTakesTheSameRoomsSeat()
        {
            var files = new Files();
            GameState game = NewGame();
            MatchRejoin r = BeginRejoin(files, game, 12000L, CountedNote());
            Assert.That(r, Is.Not.Null, "cloud.gd try_resume: in time");
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Asking));
            Assert.That(asked.Count, Is.EqualTo(1), "the first ask at once");
            Assert.That(asked[0].Get("q"), Is.EqualTo("q1"), "the saved q: wa-api's same seat, a fresh ticket");
            Assert.That(GV.Int(asked[0].Get("mode")), Is.EqualTo(2), "the saved fields");
            Assert.That(r.Line, Is.EqualTo(MatchRejoin.TEAM_LINE), "_show_rejoin's line for a team match");
            Assert.That(r.Seat.Counted, Is.True);
            r.Step(1.0 / 60, 1013000L);
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Asking), "no answer yet: still asking");

            Give(Ok(SeatAnswer(ticket: "fresh.ticket")));
            r.Step(1.0 / 60, 1013500L);
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Seated));
            Assert.That(r.Search.Seat.Ticket, Is.EqualTo("fresh.ticket"));
            Assert.That(r.Notice, Is.Null);
            Assert.That(files.Exists(MatchResume.PATH), Is.True, "the scene plays it: the seat stays on disk");
            Assert.That(HistoryCount(game), Is.EqualTo(0), "nothing recorded");
            r.Leave();
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Seated), "LEAVE MATCH does nothing once the seat was handed on");
            Assert.That(asked.Count, Is.EqualTo(1));

            // the 1 vs 1's line names the opponent (cloud.gd's opponent: PLAYER without a name)
            MatchRejoin solo = BeginRejoin(new Files(), NewGame(), 1000L, CountedNote(), mode: 1);
            Assert.That(solo.Line, Is.EqualTo("Your match against RIVAL is still on. Taking you back to it."));
            MatchRejoin unnamed = BeginRejoin(new Files(), NewGame(), 1000L, null, mode: 1);
            Assert.That(unnamed.Line, Is.EqualTo("Your match against PLAYER is still on. Taking you back to it."));
        }

        [Test]
        public void ASeatInAnotherRoomOrANewSearchLosesTheRejoinWithItsNotice()
        {
            // another room's seat: the old one is gone; the new one given up, a counted match LEFT, CONNECTION LOST
            var files = new Files();
            GameState game = NewGame();
            MatchRejoin r = BeginRejoin(files, game, 5000L, CountedNote());
            Give(Ok(SeatAnswer(room: "q-fedcba9876543210fedcba98", url: "wss://wa-match.example/v1/match/q-fedcba9876543210fedcba98")));
            r.Step(1.0 / 60, 1005100L);
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Lost));
            Assert.That(r.Why, Is.EqualTo("rejoin_gone"));
            Assert.That(asked.Count, Is.EqualTo(2));
            Assert.That(GV.Truthy(asked[1].Get("leave")), Is.True, "{leave: true}: the other room's seat given up");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(LastHistory(game).Get("result"), Is.EqualTo("left"), "a counted match counts as LEFT");
            Assert.That(r.Notice, Is.EqualTo(new[] { "CONNECTION LOST", "The match could not be rejoined in time: it counts as LEFT (a defeat)." }));

            // wa-api no longer keeps the seat (a new search queued: "wait"): lost, nothing counted, nothing recorded
            files = new Files();
            game = NewGame();
            r = BeginRejoin(files, game, 5000L);
            Give(Ok(WaitAnswer(2000)));
            r.Step(1.0 / 60, 1005100L);
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Lost));
            Assert.That(r.Why, Is.EqualTo("rejoin_gone"));
            Assert.That(GV.Truthy(asked[1].Get("leave")), Is.True, "out of the queue");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(HistoryCount(game), Is.EqualTo(0));
            Assert.That(r.Notice, Is.EqualTo(new[] { "CONNECTION LOST", "The match could not be rejoined in time. Nothing was counted." }));
            r.Leave();
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Lost), "nothing more once lost");
        }

        [Test]
        public void ARefusalOrTheRoomsWindowPassingLosesTheRejoin()
        {
            // a refusal that ends the search (another version): lost with its word
            var files = new Files();
            MatchRejoin r = BeginRejoin(files, NewGame(), 3000L);
            Give(No("version", 426));
            r.Step(1.0 / 60, 1003100L);
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Lost));
            Assert.That(r.Why, Is.EqualTo("version"));
            Assert.That(files.Exists(MatchResume.PATH), Is.False);

            // no answer that gets through (the phone's net): it asks again until the room's 30 s since the seat's t
            files = new Files();
            GameState game = NewGame();
            r = BeginRejoin(files, game, 25000L, CountedNote());
            Give(No("net", 0));
            long now = 1025000L;
            for (int i = 0; i < 60 * 10 && r.State == MatchRejoinState.Asking; i++)
            {
                now += 16L;
                r.Step(1.0 / 60, now);
                if (pending.Count > 0)
                    Give(No("net", 0));
            }
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Lost));
            Assert.That(r.Why, Is.EqualTo("rejoin_late"));
            Assert.That(now, Is.GreaterThanOrEqualTo(1000000L + MatchResume.WINDOW_MS), "lost as the window passed");
            Assert.That(now, Is.LessThan(1000000L + MatchResume.WINDOW_MS + 100L));
            Assert.That(asked.Count, Is.GreaterThan(1), "asked again meanwhile");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(LastHistory(game).Get("result"), Is.EqualTo("left"));
            Assert.That(r.Notice[1], Does.Contain("counts as LEFT"));
        }

        [Test]
        public void LeaveMatchGivesTheRejoinUpCountsACountedMatchAsLeftAndSaysNothing()
        {
            var files = new Files();
            GameState game = NewGame();
            MatchRejoin r = BeginRejoin(files, game, 2000L, CountedNote());
            r.Leave();
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Left));
            Assert.That(GV.Truthy(asked[1].Get("leave")), Is.True, "{leave: true}: out of the seat on wa-api");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(LastHistory(game).Get("result"), Is.EqualTo("left"), "as QUIT MATCH: the other side wins");
            Assert.That(r.Notice, Is.Null, "no notice after LEAVE MATCH");
            Give(Ok(SeatAnswer()));
            r.Step(1.0 / 60, 1002100L);
            Assert.That(r.State, Is.EqualTo(MatchRejoinState.Left), "an answer still out changes nothing");
            r.Leave();
            Assert.That(asked.Count, Is.EqualTo(2), "once");
            Assert.That(HistoryCount(game), Is.EqualTo(1));
        }

        [Test]
        public void NoRejoinWithoutASeatInTimeAndATooLateCountedOneIsLeftWithoutAnAsk()
        {
            var files = new Files();
            GameState game = NewGame();
            asked.Clear();
            Assert.That(MatchRejoin.Begin(files, game, NewSearch(), 1000000L, 2), Is.Null, "no seat on disk");
            Assert.That(asked, Is.Empty);
            MatchRejoin late = BeginRejoin(files, game, MatchResume.WINDOW_MS, CountedNote());
            Assert.That(late, Is.Null, "cloud.gd try_resume: too late, no popup");
            Assert.That(asked, Is.Empty, "nothing asked");
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            Assert.That(LastHistory(game).Get("result"), Is.EqualTo("left"), "_record_resume_left");
            Assert.That(() => MatchRejoin.Begin(files, game, null, 1000000L, 2), Throws.ArgumentNullException);
        }
    }
}
