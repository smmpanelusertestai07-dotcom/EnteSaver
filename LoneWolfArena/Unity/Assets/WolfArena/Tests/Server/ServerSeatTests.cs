using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// A paid room between its START and its match (ServerApi.Paid.cs, ServerApi.Seat.cs; Tools/ported_from/gap_money.txt THE SEAT
    /// OF A STARTED PAID MATCH): START again goes to the server again (Godot's room_paid_again), the challenge stays this phone's
    /// for the time its seat is asked for whatever its room shows, the match its own ticket brought is the challenge's, a /leave
    /// or /cancel with no answer goes again, and one the server refuses because the match has started brings the challenge back
    /// for its seat. A started challenge without a match is let go (Godot's _forget_unplayed). The server here is a stand-in that
    /// answers as server/src/challenges.js does. Nothing here talks to a network.
    /// </summary>
    [Category("Golden")]
    public class ServerSeatTests
    {
        const string TestServer = "http://127.0.0.1:47842";

        static GDict Dict(params object[] kv)
        {
            var d = new GDict();
            for (int i = 0; i + 1 < kv.Length; i += 2)
                d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static List<object> List(params object[] items) => new List<object>(items);

        /// The server's side of one paid room, as this phone's calls meet it: open, started or over, this account's entry in it.
        sealed class Desk : IHttp
        {
            readonly TestClock clock;
            public Desk(TestClock clock) => this.clock = clock;

            /// No answer to anything (the phone's net is away).
            public bool Away;
            /// The calls are taken, but their answers never come back.
            public bool AnswersLost;
            public string State = "open", MySt = "paid";
            public long Started;
            public long MyTeam = 1;
            public long Coins = 80;
            /// Each call as "POST leave", "GET t9" (the paid rooms' only: hello and the polls are not this test's).
            public readonly List<string> Said = new List<string>();

            public void Start(double agoS = 0)
            {
                State = "started";
                MySt = "in";
                Started = clock.UnixMs - (long)(agoS * 1000);
            }

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string path = FakeHttp.PathOf(req);
                bool room = path.StartsWith("/v1/t/", StringComparison.Ordinal);
                string what = path.Substring(path.LastIndexOf('/') + 1);
                if (room)
                    Said.Add(req.Method + " " + what);
                if (Away)
                {
                    done(new HttpResp { Result = 2, Code = 0 });
                    return;
                }
                KeyValuePair<int, GDict> a = room ? Answer(req.Method, what) : new KeyValuePair<int, GDict>(404, Dict("ok", false, "err", "none"));
                if (AnswersLost)
                {
                    done(new HttpResp { Result = 13, Code = 0 });
                    return;
                }
                a.Value["now"] = clock.UnixMs;
                done(new HttpResp { Result = 0, Code = a.Key, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a.Value)) });
            }

            KeyValuePair<int, GDict> Answer(string method, string what)
            {
                if (method == "GET")
                    return new KeyValuePair<int, GDict>(200, Dict("ok", true,
                        "t", Dict("tid", what, "state", State, "started", State == "started" ? Started : 0L, "rules", "rounds=7"),
                        "players", List(Dict("id", "h", "name", "HOST", "team", 0L, "st", MySt), Dict("id", "me", "name", "ME", "team", MyTeam, "st", MySt)),
                        "me", Dict("st", MySt, "team", MyTeam, "prize", 0L)));
                if (what == "start" || what == "beat")
                    return new KeyValuePair<int, GDict>(200, Dict("ok", true, "state", State));
                if (State != "open")
                    return new KeyValuePair<int, GDict>(409, Dict("ok", false, "err", "state"));
                if (MySt == "paid")
                    Coins += 20;
                MySt = "left";
                return new KeyValuePair<int, GDict>(200, Dict("ok", true, "coins", Coins));
            }
        }

        TestClock clock;
        TestCloud cloud;
        Desk desk;
        ServerApi api;
        ServerUrlEnv env;

        [SetUp]
        public void SetUp()
        {
            env = new ServerUrlEnv(TestServer);
            clock = new TestClock();
            cloud = new TestCloud();
            desk = new Desk(clock);
            api = new ServerApi(desk, clock, new MemoryFiles(), null, new TestLog())
            {
                Cloud = cloud, OrdersChecked = true, CfgT = 1.0e9, ShownForTests = () => true,
            };
        }

        [TearDown]
        public void TearDown() => env.Dispose();

        void Run(double seconds)
        {
            for (int i = (int)Math.Round(seconds * 10.0); i > 0; i--)
            {
                clock.TicksMs += 100;
                clock.UnixMs += 100;
                api.Process(0.1);
            }
        }

        int Times(string call) => desk.Said.FindAll(s => s == call).Count;

        /// The challenge of a player who sits in its room.
        void InTheRoom()
        {
            cloud.JoinCode = "222222";
            cloud.JoinState = "in";
            cloud.Group = Dict("members", List(Dict("id", cloud.MyId, "team", 1L, "slot", 2L), Dict("id", "h", "team", 0L, "slot", 0L)));
            api.Paid = Dict("tid", "t9", "role", "player", "code", "222222", "fee", 20L, "size", 1L, "started", false);
        }

        /// The room is gone for this phone (closed, left, its host silent).
        void RoomGone()
        {
            cloud.JoinCode = "";
            cloud.JoinState = "";
            cloud.StartedCode = "";
            cloud.Group = new GDict();
            cloud.RoomTid = "";
        }

        /// A host whose START the server took, in its room with one player.
        void StartedHost()
        {
            cloud.RoomTid = "t9";
            cloud.Group = Dict("members", List(Dict("id", cloud.MyId, "team", 0L, "slot", 0L), Dict("id", "p2", "team", 1L, "slot", 2L)));
            api.Paid = Dict("tid", "t9", "role", "host", "code", "111111", "fee", 20L, "size", 1L, "started", false);
            api.StartChallenge(ServerApi.RosterFrom((List<object>)cloud.Group["members"], 1));
            desk.Start();
            desk.Said.Clear();
        }

        // ------------------------------------------------------------------ START again (room_paid_again)

        [Test]
        public void AStartedRoomWithoutItsMatchIsStartedAgain()
        {
            cloud.RoomTid = "t9";
            api.Paid = Dict("tid", "t9", "role", "host", "code", "111111", "fee", 20L, "size", 1L, "started", false);
            Assert.That(api.RoomPaidAgain(cloud).IsEmpty(), Is.True, "before the first START: RoomPaid's");
            StartedHost();
            Assert.That(api.RoomPaid(cloud).IsEmpty(), Is.True);
            Assert.That(api.RoomPaidAgain(cloud), Is.SameAs(api.Paid), "its START went, its match is not here: START sends /start again");
            api.PaidBound = true;
            Assert.That(api.RoomPaidAgain(cloud).IsEmpty(), Is.True, "its match is on");
            api.PaidBound = false;
            api.Paid["reported"] = true;
            Assert.That(api.RoomPaidAgain(cloud).IsEmpty(), Is.True, "its match is over");
            api.Paid.Erase("reported");
            cloud.RoomTid = "t10";
            Assert.That(api.RoomPaidAgain(cloud).IsEmpty(), Is.True, "another room");
            cloud.RoomTid = "t9";
            Assert.That(api.RoomPaidAgain(null).IsEmpty(), Is.True);
            InTheRoom();
            api.Paid["started"] = true;
            Assert.That(api.RoomPaidAgain(cloud).IsEmpty(), Is.True, "only the host starts");
        }

        // ------------------------------------------------------------------ a started challenge without a match

        [Test]
        public void AStartedChallengeWithoutItsMatchIsLetGoOnceItsRoomIsGone()
        {
            StartedHost();
            Run(300.0);
            Assert.That(api.Paid.IsEmpty(), Is.False, "its room is open: START may start it again");
            int changed = 0;
            api.PaidChanged += () => changed++;
            RoomGone();
            Run(0.2);
            Assert.That(api.Paid.IsEmpty() && changed == 1, Is.True, "let go: no invite waits for it any more");
            Assert.That(desk.Said, Is.Empty, "the server gives every fee back by itself when nobody played it");
        }

        [Test]
        public void AChallengeWhoseMatchIsOnIsNotLetGo()
        {
            StartedHost();
            api.SeatFound(api.Paid);
            RoomGone();
            Run(100.0);
            Assert.That(api.PaidMatchNow() && !api.Paid.IsEmpty(), Is.True);
        }

        // ------------------------------------------------------------------ the seat

        [Test]
        public void TheChallengeStaysWhileItsSeatIsAskedForWhateverItsRoomShows()
        {
            InTheRoom();
            desk.Start();
            Assert.That(api.SeatLeft(), Is.EqualTo(0.0), "no START yet: no seat");
            cloud.StartedCode = "222222";
            Run(0.2);
            api.SeatAsked();
            Assert.That(api.SeatLeft(), Is.EqualTo(ServerApi.SEAT_S));
            Run(5.0);
            RoomGone();                             // (its host closed it, or fell silent)
            Run(30.0);
            api.SeatAsked();                        // (asked again: the time goes on from the START)
            Run(24.0);
            Assert.That(api.Paid.IsEmpty() || desk.Said.Count > 0, Is.False, "59 s after the START: still this phone's, nothing sent");
            Assert.That(api.SeatLeft(), Is.InRange(0.5, 1.5));
            Run(2.0);
            Assert.That(api.SeatLeft(), Is.EqualTo(0.0));
            Assert.That(api.Paid.IsEmpty(), Is.True, "a minute later it goes the way of a room that is gone");
            Assert.That(desk.Said[0], Is.EqualTo("POST leave"));
        }

        [Test]
        public void ARefusedSeatEndsTheWaitAtOnce()
        {
            StartedHost();
            api.SeatAsked();
            RoomGone();
            Run(10.0);
            Assert.That(api.Paid.IsEmpty(), Is.False, "the host's too");
            api.SeatOver(true);
            Run(0.2);
            Assert.That(api.Paid.IsEmpty(), Is.True);
        }

        [Test]
        public void TheMatchItsTicketBroughtIsTheChallengesAlsoAfterItsRoomWentAway()
        {
            InTheRoom();
            GDict asked = api.Paid.Duplicate();
            cloud.StartedCode = "222222";
            api.SeatAsked();
            RoomGone();
            Run(12.0);
            int changed = 0;
            api.PaidChanged += () => changed++;
            api.SeatFound(asked);
            Assert.That(api.PaidMatchNow() && ServerApi.Flag(api.Paid, "started") && api.ResultDue(), Is.True, "bound: its beats, its result, its banner");
            Assert.That(changed, Is.EqualTo(1));
            Assert.That(api.SeatLeft(), Is.EqualTo(0.0), "its seat is here");
            Assert.That(api.BeatT, Is.EqualTo(0.0), "its first /beat as the arena is up");

            api.Paid = new GDict();                 // (let go a moment before the seat came)
            api.SeatFound(asked);
            Assert.That(api.PaidMatchNow() && GV.Str(api.Paid["tid"]) == "t9" && GV.Int(api.Paid["fee"]) == 20, Is.True, "the ticket brings its challenge back");
            Assert.That(asked.Has("started_ms"), Is.False, "(its own copy)");

            api.Paid = Dict("tid", "t9", "role", "player", "code", "222222", "started", true, "reported", true);
            api.SeatFound(asked);
            Assert.That(api.PaidMatchNow(), Is.False, "one report a match");
            api.Paid = new GDict();
            api.SeatFound(new GDict());
            api.SeatFound(null);
            Assert.That(api.PaidMatchNow() || !api.Paid.IsEmpty(), Is.False);
        }

        /// A lobby shown anew (CONTROLS' EDIT HUD and back) while the seat is asked for: the host's challenge is a started one from
        /// its START on, and is this phone's until its seat came or is over. The match belongs to the lobby it loads from: it is
        /// forgotten when the next one shows, as ever.
        [Test]
        public void ALobbyShownAnewKeepsTheChallengeItsSeatIsAskedFor()
        {
            long scene = 41;
            api.InTree = true;
            api.CurrentSceneId = () => scene;
            StartedHost();
            api.SeatAsked();
            Run(3.0);
            scene = 42;                             // (the HUD editor)
            Run(1.0);
            scene = 43;                             // (and the lobby again)
            Run(5.0);
            Assert.That(GV.Str(api.Paid.Get("tid", "")), Is.EqualTo("t9"), "the fee is in that match: its seat is still asked for");
            Assert.That(api.SeatLeft(), Is.InRange(50.0, 52.0), "from the START on, not anew");
            api.SeatFound(api.Paid.Duplicate());
            Run(2.0);
            Assert.That(api.PaidMatchNow() && GV.Str(api.Paid.Get("tid", "")) == "t9", Is.True, "its match loads from this lobby");
            scene = 44;
            api.ShownForTests = () => false;
            Run(30.0);
            api.ShownForTests = () => true;
            scene = 45;
            api.UnbindPaid();
            Run(0.1);
            Assert.That(api.Paid.IsEmpty(), Is.True, "the lobby after its match");
        }

        /// .. and one whose seat never came is let go by the lobby shown anew once its time is over, as Godot's.
        [Test]
        public void ALobbyShownAnewLetsGoOfAChallengeWithoutASeat()
        {
            long scene = 41;
            api.InTree = true;
            api.CurrentSceneId = () => scene;
            StartedHost();
            api.SeatAsked();
            scene = 43;
            Run(59.0);
            Assert.That(api.Paid.IsEmpty(), Is.False);
            Run(2.0);
            Assert.That(api.Paid.IsEmpty() && desk.Said.Count == 0, Is.True, "nothing of it is sent: the server gives every fee back");
        }

        // ------------------------------------------------------------------ a /leave or /cancel without an answer

        [Test]
        public void ALeaveWithoutAnAnswerGoesAgainUntilItHasOne()
        {
            InTheRoom();
            RoomGone();
            desk.Away = true;
            int done = 0;
            Run(0.1);
            Assert.That(desk.Said, Is.EqualTo(new[] { "POST leave" }));
            Assert.That(api.Paid.IsEmpty(), Is.True);
            Run(11.0);
            Assert.That(Times("POST leave"), Is.EqualTo(3), "every 5 s");
            desk.Away = false;
            Run(5.0);
            Assert.That(desk.Coins, Is.EqualTo(100), "the fee is back");
            Assert.That(api.Coins, Is.EqualTo(100));
            int n = desk.Said.Count;
            Run(60.0);
            Assert.That(desk.Said.Count, Is.EqualTo(n), "answered: not again");
            api.DropPaid(() => done++);
            Assert.That(done == 1 && desk.Said.Count == n, Is.True);
        }

        [Test]
        public void ALostAnswerOfALeaveTakesNothingTwice()
        {
            InTheRoom();
            RoomGone();
            desk.AnswersLost = true;
            Run(0.1);
            desk.AnswersLost = false;
            Run(6.0);
            Assert.That(Times("POST leave"), Is.EqualTo(2));
            Assert.That(api.Coins, Is.EqualTo(100), "the second answer says the coins; the fee came back once");
        }

        [Test]
        public void ALeaveIsNotSentAgainOnceThePlayerJoinsAgain()
        {
            InTheRoom();
            RoomGone();
            desk.Away = true;
            Run(0.1);
            desk.Away = false;
            desk.MySt = "paid";
            api.JoinChallenge(Dict("tid", "t9", "fee", 20L, "code", "222222", "host", "h", "size", 1L, "name", "R"));
            cloud.JoinCode = "222222";
            cloud.JoinState = "asking";
            Run(20.0);
            Assert.That(Times("POST leave"), Is.EqualTo(1), "the leave of before would take the player out of the room joined again");
        }

        [Test]
        public void ALeaveThatNeverGetsAnAnswerStops()
        {
            InTheRoom();
            RoomGone();
            desk.Away = true;
            Run(600.0);
            Assert.That(Times("POST leave"), Is.EqualTo(ServerApi.CALL_OFF_TRIES), "(then the lobby's poll says whether the server still has this account in it)");
        }

        // ------------------------------------------------------------------ the server says: started

        [Test]
        public void AStartThisPhoneNeverHeardOfBringsTheChallengeBackForItsSeat()
        {
            // The net away as the room starts: no START came, its host fell silent and the challenge was called off. The first
            // answer says that it has started: its roster has this player, so its seat is asked for.
            InTheRoom();
            Run(1.0);
            desk.Start();
            desk.Away = true;
            Run(12.0);
            RoomGone();
            Run(13.0);
            Assert.That(api.Paid.IsEmpty(), Is.True);
            desk.Away = false;
            Run(6.0);
            Assert.That(desk.Said, Does.Contain("GET t9"), "the room as the server has it");
            Assert.That(GV.Str(api.Paid.Get("tid")), Is.EqualTo("t9"), "back on this phone");
            Assert.That(ServerApi.Flag(api.Paid, "started") && !api.PaidBound, Is.True, "started, its match still to come");
            Assert.That(GV.Int(api.Paid["team"]), Is.EqualTo(1));
            Assert.That(GV.Int(api.Paid["players"]) == 2 && api.PaidMates == 1, Is.True, "whom its prize is shared with, as the server has it");
            Assert.That(GV.Str(api.Paid["rules"]), Is.EqualTo("rounds=7"), "its rules, which no room says any more");
            Assert.That(api.SeatLeft(), Is.InRange(28.0, 36.0), "a minute from the START, by the server's clock");
            int n = desk.Said.Count;
            Run(40.0);
            Assert.That(api.Paid.IsEmpty(), Is.True, "no seat in that time: let go");
            Assert.That(desk.Said.Count, Is.EqualTo(n), "and nothing more is asked");
        }

        [Test]
        public void AHostWhoClosedTheRoomOfAStartWithoutAnAnswerGetsItsSeatToo()
        {
            cloud.RoomTid = "t9";
            cloud.Group = Dict("members", List(Dict("id", cloud.MyId, "team", 0L, "slot", 0L), Dict("id", "p2", "team", 1L, "slot", 2L)));
            api.Paid = Dict("tid", "t9", "role", "host", "code", "111111", "fee", 20L, "size", 1L, "started", false);
            desk.AnswersLost = true;
            string err = "";
            api.StartChallenge(ServerApi.RosterFrom((List<object>)cloud.Group["members"], 1), r => err = r.Err);
            desk.Start();
            desk.MyTeam = 0;
            desk.AnswersLost = false;
            Assert.That(err == "net" && !ServerApi.Flag(api.Paid, "started"), Is.True);
            RoomGone();
            Run(1.0);
            Assert.That(desk.Said, Is.EqualTo(new[] { "POST start", "POST cancel", "GET t9" }));
            Assert.That(ServerApi.Flag(api.Paid, "started") && GV.Str(api.Paid["role"]) == "host" && api.SeatLeft() > 55.0, Is.True);
        }

        [TestCase("over")]
        [TestCase("not on its roster")]
        [TestCase("long ago")]
        public void NothingComesBackWhenThereIsNoSeatToGet(string why)
        {
            InTheRoom();
            desk.Start(why == "long ago" ? 61.0 : 3.0);
            if (why == "over")
                desk.State = "refunded";
            if (why == "not on its roster")
                desk.MySt = "refunded";
            RoomGone();
            Run(20.0);
            Assert.That(desk.Said, Is.EqualTo(new[] { "POST leave", "GET t9" }), "read once");
            Assert.That(api.Paid.IsEmpty() && api.SeatLeft() == 0.0, Is.True);
        }

        [Test]
        public void ASeatTheServerRefusedIsNotAskedForAgain()
        {
            InTheRoom();
            desk.Start(3.0);
            cloud.StartedCode = "222222";
            api.SeatAsked();
            api.SeatOver(true);
            RoomGone();
            Run(20.0);
            Assert.That(desk.Said, Is.EqualTo(new[] { "POST leave" }), "refused for good: the challenge is not read again");
            Assert.That(api.Paid.IsEmpty(), Is.True);
        }

        /// A player's phone knows of the START from the moment its seat is asked for, also once there is none for it.
        [Test]
        public void TheStartIsKnownFromItsSeatsFirstAskOn()
        {
            Assert.That(api.StartKnown(), Is.False, "in no paid room");
            InTheRoom();
            Assert.That(api.StartKnown(), Is.False, "before the START");
            api.SeatAsked();
            Assert.That(api.StartKnown(), Is.True);
            api.SeatOver(true);
            Assert.That((api.SeatLeft(), api.StartKnown()), Is.EqualTo((0.0, true)), "no seat: its fee is in the match still");
            api.Paid = Dict("tid", "t10", "role", "player", "code", "333333", "fee", 20L, "size", 1L, "started", false);
            Assert.That(api.StartKnown(), Is.False, "the next room");
            api.SeatAsked();
            api.SeatFound(api.Paid);
            Assert.That(api.StartKnown(), Is.True);
            api.Paid = new GDict();
            Assert.That(api.StartKnown(), Is.False, "in none again");
        }

        [Test]
        public void TheRoomIsReadAgainWhileNothingAnswers()
        {
            InTheRoom();
            desk.Start(3.0);
            RoomGone();
            api.FollowPaid();                       // (/leave: started)
            desk.Away = true;
            Run(9.0);
            Assert.That(Times("GET t9"), Is.InRange(2, 4), "a few seconds apart");
            desk.Away = false;
            Run(5.0);
            Assert.That(GV.Str(api.Paid.Get("tid")), Is.EqualTo("t9"));
        }

        /// A paid seat's search goes on through passing errors for its own time, whatever answers came between, and is over once
        /// that time is (every fee is back by then): not GIVE_UP_S after the last "wait".
        [Test]
        public void ASeatsSearchEndsWithItsOwnTime()
        {
            string answer = "wait";
            int asks = 0;
            var search = new MatchSearch((body, done) =>
            {
                asks++;
                done(answer == "wait"
                    ? new ServerReply { Ok = true, Code = 200, Err = "", Data = Dict("wait", true, "retry_ms", 2000L) }
                    : new ServerReply { Ok = false, Code = 503, Err = answer, Data = new GDict() });
            }) { AskForS = ServerApi.SEAT_S, PassingMaxS = 4.0 };
            string failed = null;
            search.Failed += err => failed = err;
            search.Start(Dict("tid", "t1"));
            double t = 0;
            void Run(double until)
            {
                for (; t < until && failed == null; t += 0.1)
                    search.Process(0.1);
            }
            Run(20.0);
            answer = "full";
            Run(50.0);
            Assert.That(failed, Is.Null, "30 s of passing errors: its time is not over");
            answer = "wait";
            Run(59.0);
            answer = "match_off";
            Run(90.0);
            Assert.That(failed, Is.EqualTo("match_off"));
            Assert.That(t, Is.InRange(59.9, 64.5), "over with its time");
            Assert.That(asks, Is.GreaterThan(20));
        }

#if !UNITY_5_3_OR_NEWER
        /// The frames while a seat is waited for, and after a challenge was let go, allocate nothing. (dotnet only: Unity's Mono
        /// counts a thread's allocations otherwise.)
        [Test]
        public void TheFramesBetweenAllocateNothing()
        {
            api.ShownForTests = () => false;
            InTheRoom();
            cloud.StartedCode = "222222";
            api.SeatAsked();
            RoomGone();
            for (int i = 0; i < 20; i++)
                api.Process(0.001);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                api.Process(0.001);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L), "while the seat is due");
            api.Paid = new GDict();
            for (int i = 0; i < 20; i++)
                api.Process(0.001);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                api.Process(0.001);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L), "with no challenge");
        }
#endif
    }
}
