using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// A paid room the server counts this account in while this phone has none (ServerApi.Stray.cs; Tools/ported_from/gap_money.txt
    /// A PAID ROOM THIS PHONE DOES NOT KNOW): the answer to its CREATE or JOIN was lost, or the app was ended before its /leave
    /// went. The next lobby leaves it, so the fee comes back and the other paid rooms are open again; a room this phone is in, one
    /// on its way and one that has started are left alone. The server here is a stand-in that answers as server/src does (one
    /// account, one fee at a time). Nothing here talks to a network.
    /// </summary>
    [Category("Golden")]
    public class ServerStrayTests
    {
        const string TestServer = "http://127.0.0.1:47844";
        const long FEE = 20;

        sealed class Desk : IHttp
        {
            readonly TestClock clock;
            public Desk(TestClock clock) => this.clock = clock;

            public long Coins = 100;
            /// The paid room this account's fee is in ("" none), and whether its match has started.
            public string Active = "";
            public bool Started;
            /// The calls whose path ends so are taken, but no answer comes back; or they never arrive.
            public string AnswerLost = "-", Lost = "-";
            public bool Hold;
            public readonly List<string> Said = new List<string>();
            readonly List<Action> held = new List<Action>();

            public int Times(string call) => Said.FindAll(s => s == call).Count;

            public void Release()
            {
                Hold = false;
                List<Action> now = new List<Action>(held);
                held.Clear();
                foreach (Action a in now)
                    a();
            }

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                if (Hold)
                {
                    held.Add(() => Send(req, done));
                    return;
                }
                string path = FakeHttp.PathOf(req);
                int q = path.IndexOf('?');
                if (q >= 0)
                    path = path.Substring(0, q);
                if (path.EndsWith(Lost, StringComparison.Ordinal))
                {
                    done(new HttpResp { Result = 2, Code = 0 });
                    return;
                }
                KeyValuePair<int, GDict> a = Answer(path);
                if (path.EndsWith(AnswerLost, StringComparison.Ordinal))
                {
                    done(new HttpResp { Result = 13, Code = 0 });
                    return;
                }
                a.Value["ok"] = a.Key == 200;
                a.Value["now"] = clock.UnixMs;
                done(new HttpResp { Result = 0, Code = a.Key, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a.Value)) });
            }

            KeyValuePair<int, GDict> Answer(string path)
            {
                if (path == "/v1/hello" || path == "/v1/lobby" || path == "/v1/me")
                {
                    if (path == "/v1/lobby")
                        Said.Add("lobby");
                    return Yes(new GDict { ["active"] = Active, ["invites"] = new List<object>() });
                }
                if (path == MatchSearch.TICKET_PATH)
                    return Yes(new GDict { ["wait"] = true, ["retry_ms"] = 2000L });
                if (!path.StartsWith("/v1/t/", StringComparison.Ordinal))
                    return No(404, "none");
                string[] at = path.Substring("/v1/t/".Length).Split('/');
                string tid = at[0] == "create" ? "new1" : at[0], what = at[0] == "create" ? "create" : at[1];
                Said.Add(what + " " + tid);
                if (what == "create" || what == "join")
                {
                    if (what == "join" && Active == tid)
                        return Yes(new GDict());
                    if (Active != "")
                        return No(409, "busy");
                    Active = tid;
                    Coins -= FEE;
                    return Yes(new GDict { ["tid"] = tid });
                }
                if (what != "leave" && what != "cancel")
                    return No(404, "none");
                if (Active != tid)
                    return Yes(new GDict());                 // (out of it already: the same answer)
                if (Started)
                    return No(409, "state");
                Active = "";
                Coins += FEE;
                return Yes(new GDict());
            }

            KeyValuePair<int, GDict> Yes(GDict d)
            {
                d["coins"] = Coins;
                d["win_coins"] = 0L;
                return new KeyValuePair<int, GDict>(200, d);
            }

            static KeyValuePair<int, GDict> No(int code, string err) => new KeyValuePair<int, GDict>(code, new GDict { ["err"] = err });
        }

        TestClock clock;
        TestCloud cloud;
        Desk desk;
        ServerApi api;
        ServerUrlEnv env;
        bool shown;

        [SetUp]
        public void SetUp()
        {
            env = new ServerUrlEnv(TestServer);
            clock = new TestClock();
            cloud = new TestCloud();
            desk = new Desk(clock);
            shown = true;
            api = new ServerApi(desk, clock, new MemoryFiles(), null, new TestLog())
            {
                Cloud = cloud, OrdersChecked = true, CfgT = 1.0e9, ShownForTests = () => shown,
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

        /// The app is up: hello answered, the lobby polled a moment ago.
        void InTheLobby()
        {
            Run(5.0);
            Assert.That(desk.Times("lobby"), Is.GreaterThan(0), "the lobby polls");
        }

        static GDict Card(string tid) => new GDict { ["tid"] = tid, ["fee"] = FEE, ["code"] = "123456", ["host"] = "h", ["size"] = 1L, ["name"] = "ROOM" };

        string Err(Action<Action<ServerReply>> call)
        {
            string err = null;
            call(r => err = r.Ok ? "" : r.Err);
            return err;
        }

        void FreeAgain(string what)
        {
            Assert.That(desk.Active, Is.EqualTo(""), what + ": this account is in no paid room");
            Assert.That(desk.Coins, Is.EqualTo(100), what + ": the fee is back");
            Assert.That(api.Coins, Is.EqualTo(100), what + ": the lobby shows it");
            Assert.That(api.InPaidRoom(), Is.False, what + ": RESTORE COINS and the paid rooms are open again");
        }

        [Test]
        public void AJoinWhoseAnswerWasLost_TheNextLobbyGivesTheFeeBack()
        {
            InTheLobby();
            desk.AnswerLost = "/join";
            Assert.That(Err(d => api.JoinChallenge(Card("t9"), d)), Is.EqualTo("net"));
            Assert.That(desk.Coins, Is.EqualTo(80), "the server took the fee");
            Assert.That(api.Paid.IsEmpty(), Is.True, "this phone is in no room");
            Run(ServerApi.POLL_S + 1.0);
            FreeAgain("one poll later");
            Assert.That(desk.Times("leave t9"), Is.EqualTo(1));
            Run(60.0);
            Assert.That(desk.Times("leave t9"), Is.EqualTo(1), "once");
        }

        [Test]
        public void ACreateWhoseAnswerWasLost_IsCalledOff()
        {
            InTheLobby();
            desk.AnswerLost = "/create";
            Assert.That(Err(d => api.CreateChallenge(new GDict { ["code"] = "123456", ["name"] = "ROOM", ["size"] = 1L, ["fee"] = FEE }, d)), Is.EqualTo("net"));
            Assert.That(desk.Coins, Is.EqualTo(80));
            Run(ServerApi.POLL_S + 1.0);
            FreeAgain("one poll later");
            Assert.That(desk.Times("leave new1"), Is.EqualTo(1), "(its host's leave is a cancel)");
        }

        [Test]
        public void ARoomFromBeforeTheAppWasEnded_IsLeftAsTheLobbyIsReady()
        {
            desk.Active = "old";
            desk.Coins = 80;
            Run(5.0);
            FreeAgain("the app's first lobby");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AfterBusyTheLobbyIsAskedAtOnce_AndTheNextTapGoes(bool create)
        {
            InTheLobby();
            desk.Active = "old";
            desk.Coins = 80;
            void Tap(Action<ServerReply> d)
            {
                if (create)
                    api.CreateChallenge(new GDict { ["code"] = "123456", ["name"] = "ROOM", ["size"] = 1L, ["fee"] = FEE }, d);
                else
                    api.JoinChallenge(Card("t9"), d);
            }
            Assert.That(Err(Tap), Is.EqualTo("busy"));
            Run(1.0);
            FreeAgain("a second later, not a whole poll");
            Assert.That(Err(Tap), Is.EqualTo(""));
            Assert.That(desk.Active, Is.EqualTo(create ? "new1" : "t9"));
        }

        [Test]
        public void AStartedRoomIsAskedOnce_AndItsMatchLeftAlone()
        {
            desk.Active = "old";
            desk.Started = true;
            desk.Coins = 80;
            Run(100.0);
            Assert.That(desk.Times("leave old"), Is.EqualTo(1), "the server says that it goes on: never asked again");
            Assert.That(api.InPaidRoom(), Is.True);
            desk.Active = "";
            desk.Coins = 100;                    // (nobody played it: the fee came back by itself)
            Run(ServerApi.POLL_S + 1.0);
            FreeAgain("its match over");
            desk.Active = "next";
            desk.Started = false;
            desk.Coins = 80;
            Run(ServerApi.POLL_S + 1.0);
            FreeAgain("another room is another question");
        }

        [Test]
        public void ARoomThisPhoneIsInIsNotLeft()
        {
            InTheLobby();
            Assert.That(Err(d => api.JoinChallenge(Card("t9"), d)), Is.EqualTo(""));
            cloud.JoinCode = "123456";
            cloud.JoinState = "asking";
            Run(30.0);
            cloud.JoinState = "in";
            Run(30.0);
            Assert.That(desk.Said, Does.Not.Contain("leave t9"));
            Assert.That(desk.Active, Is.EqualTo("t9"));

            cloud.JoinCode = cloud.JoinState = "";      // (he leaves it: Godot's one /leave, and none of this file's)
            Run(60.0);
            Assert.That(desk.Times("leave t9"), Is.EqualTo(1));
            FreeAgain("left");
        }

        [Test]
        public void ARoomOfThisPhonesCloud_ASearch_AndAMatchHoldItBack()
        {
            InTheLobby();
            cloud.RoomTid = "old";                     // (its room is open here, whatever this client knows of it)
            desk.Active = "old";
            desk.Coins = 80;
            Run(45.0);
            Assert.That(desk.Times("leave old"), Is.EqualTo(0), "its own room is open");
            cloud.RoomTid = "";
            cloud.Session = true;
            Run(25.0);
            Assert.That(desk.Times("leave old"), Is.EqualTo(0), "a match goes on");
            cloud.Session = false;
            shown = false;
            Run(25.0);
            Assert.That(desk.Times("leave old"), Is.EqualTo(0), "no lobby is on screen");
            shown = true;
            var search = new MatchSearch(api);
            search.Start(new GDict { ["size"] = 1L });
            for (int i = 0; i < 40; i++)
            {
                search.Process(0.5);
                Run(0.5);
            }
            Assert.That(desk.Times("leave old"), Is.EqualTo(0), "a search for a match is on");
            search.Leave();
            Run(ServerApi.POLL_S + 1.0);
            FreeAgain("nothing is on any more");
        }

        [Test]
        public void WhileAJoinIsOnItsWay_TheRoomItIsForIsNotLeft()
        {
            InTheLobby();
            desk.AnswerLost = "/join";
            Err(d => api.JoinChallenge(Card("t9"), d));
            desk.AnswerLost = "-";
            api.PollLobby();                            // (the server's word is here, and this frame's tap goes first)
            Assert.That(api.ActiveTid, Is.EqualTo("t9"));
            desk.Hold = true;
            string err = null;
            api.JoinChallenge(Card("t9"), r => err = r.Ok ? "" : r.Err);
            Run(5.0);
            cloud.JoinCode = "123456";
            cloud.JoinState = "asking";
            desk.Release();
            Assert.That(err, Is.EqualTo(""), "the second JOIN of the same room is in");
            Run(45.0);
            Assert.That(desk.Said, Does.Not.Contain("leave t9"));
            Assert.That(desk.Coins, Is.EqualTo(80), "one fee, for the room he sits in");
        }

        [Test]
        public void ALeaveWithoutAnAnswerIsAskedAgainWithTheNextPoll()
        {
            desk.Active = "old";
            desk.Coins = 80;
            desk.Lost = "/leave";
            Run(5.0);
            Assert.That(desk.Active, Is.EqualTo("old"));
            desk.Lost = "-";
            Run(ServerApi.POLL_S + 1.0);
            FreeAgain("asked again");
        }
    }
}
