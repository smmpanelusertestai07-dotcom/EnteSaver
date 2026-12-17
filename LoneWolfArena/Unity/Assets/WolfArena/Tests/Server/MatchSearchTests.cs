// online lane, tests only: Assets/WolfArena/Tests/Server/MatchSearchTests.cs, assembly WolfArena.Server.Tests.
// MatchSearch (Scripts/Server/MatchSearch.cs): the phone's search for a seat, call by call against answers of wa-api's
// POST /v1/match/ticket as server/src/match.js gives them (design/MATCH_SERVER.txt TICKETS and MATCHMAKING), and through
// the game's ServerApi on FakeHttp: a signed POST to the ticket path that the phone's own key signed, and nothing to the
// live server while ServerConfig.LiveWrites is off.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    public class MatchSearchTests
    {
        const string TestServer = "http://127.0.0.1:47841";
        const string Ticket = "eyJyIjoicS0xIn0.c2lnbmF0dXJlLW9mLXRoZS10aWNrZXQ";

        // the asks a search made (their bodies) and the answers still to give (in order)
        readonly List<GDict> asked = new List<GDict>();
        readonly List<Action<ServerReply>> pending = new List<Action<ServerReply>>();
        int qs;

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

        [Test]
        public void TheSeatGoesOnDiskWithItsQAndFieldsButNeverItsTicket()
        {
            MatchSearch s = NewSearch();
            s.Quick(2, 1, 2);
            Give(Ok(SeatAnswer()));
            var files = new Files();
            Assert.That(MatchResume.Save(files, s.Seat, s.Q, s.Fields, 1000000L), Is.True);
            Assert.That(files.Exists(MatchResume.PATH), Is.True);
            Assert.That(files.Exists(MatchResume.PATH + ".tmp"), Is.False, "written whole, then renamed");
            Assert.That(files.ReadText(MatchResume.PATH), Does.Not.Contain(Ticket), "the ticket is a secret: never written");
            MatchResumeSeat seat = MatchResume.Load(files);
            Assert.That(seat.Room, Is.EqualTo("q-0123456789abcdef01234567"));
            Assert.That(seat.Url, Is.EqualTo("wss://wa-match.example/v1/match/q-0123456789abcdef01234567"));
            Assert.That(seat.Q, Is.EqualTo("q1"));
            Assert.That((seat.Slot, seat.Team, seat.Mode, seat.T), Is.EqualTo((2, 0, 2, 1000000L)));
            Assert.That(GV.Int(seat.Ask.Get("mode")), Is.EqualTo(2));
            Assert.That(seat.Ask.Has("q"), Is.False);
            Assert.That(MatchResume.Touch(files, 1004000L), Is.True);
            Assert.That(MatchResume.Load(files).T, Is.EqualTo(1004000L), "the phone was in the match then");
        }

        [Test]
        public void RejoinIsOfferedOnlyWhileTheRoomHoldsTheSlotAndALateOrBrokenFileGoes()
        {
            MatchSearch s = NewSearch();
            s.Quick(2, 1, 2);
            Give(Ok(SeatAnswer()));
            var files = new Files();
            MatchResume.Save(files, s.Seat, s.Q, s.Fields, 1000000L);
            Assert.That(MatchResume.Offer(files, 1000000L + 20000L), Is.Not.Null, "20 s after: the room still holds it");
            Assert.That(MatchResume.LeftMs(MatchResume.Load(files), 1020000L), Is.EqualTo(10000L));
            Assert.That(MatchResume.Offer(files, 1000000L + MatchResume.WINDOW_MS - 1000L), Is.Null, "too late to reach the room");
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "a seat too late goes (cloud.gd try_resume)");
            files.WriteText(MatchResume.PATH, "{not json");
            Assert.That(MatchResume.Offer(files, 1000000L), Is.Null);
            Assert.That(files.Exists(MatchResume.PATH), Is.False);
            MatchResume.Save(files, s.Seat, s.Q, s.Fields, 1000000L);
            MatchResume.Clear(files);
            Assert.That(MatchResume.Offer(files, 1000001L), Is.Null, "over for good: no seat");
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
    }
}
