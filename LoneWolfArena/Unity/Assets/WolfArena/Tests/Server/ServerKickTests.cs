using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// KICK in a paid room (ServerApi.Kick.cs; Tools/ported_from/gap_money.txt KICK IN A PAID ROOM): the host's KICK goes to the
    /// game's server too, again until an answer comes; who paid for the room this phone hosts, by id and name; and a phone the
    /// server counts in its paid room no more reads why (removed by the host, the room closed) and that its fee is back. The
    /// server here is a stand-in that answers as server/src/challenges.js does. Nothing here talks to a network.
    /// </summary>
    [Category("Golden")]
    public class ServerKickTests
    {
        const string TestServer = "http://127.0.0.1:47845";
        const long FEE = 20;

        /// One paid room "t9" as the server keeps it: its players by id ("me" is this phone's account) with their state.
        sealed class Desk : IHttp
        {
            readonly TestClock clock;
            readonly string me;

            public Desk(TestClock clock, string me)
            {
                this.clock = clock;
                this.me = me;
            }

            public string State = "open", Host = "h";
            public readonly List<string> Ids = new List<string>();
            public readonly Dictionary<string, string> St = new Dictionary<string, string>(StringComparer.Ordinal), Names = new Dictionary<string, string>(StringComparer.Ordinal);
            /// The next calls whose path ends so get no answer (they never arrive), as many times.
            public string Lost = "-";
            public int LostTimes;
            public int Busy;                             // the next so many /kick calls answer 429
            public long Coins = 80;
            public bool Hold;                            // the answers wait for Release (what they answer has happened)
            Action held;
            public readonly List<string> Said = new List<string>();

            public void Release()
            {
                Hold = false;
                Action now = held;
                held = null;
                now?.Invoke();
            }

            public int Times(string call) => Said.FindAll(s => s == call).Count;

            public void Put(string id, string name, string st)
            {
                if (!Ids.Contains(id))
                    Ids.Add(id);
                Names[id] = name;
                St[id] = st;
            }

            /// Another phone's KICK, or the room's end.
            public void Refund(string id)
            {
                St[id] = "refunded";
                if (id == me)
                    Coins += FEE;
            }

            bool Holds(string id) => St.TryGetValue(id, out string st) && (st == "paid" || st == "in");

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                string path = FakeHttp.PathOf(req);
                int q = path.IndexOf('?');
                path = q >= 0 ? path.Substring(0, q) : path;
                GDict body = string.IsNullOrEmpty(req.Body) ? new GDict() : GodotJson.ParseString(req.Body) as GDict ?? new GDict();
                if (LostTimes > 0 && path.EndsWith(Lost, StringComparison.Ordinal))
                {
                    LostTimes--;
                    Said.Add("lost " + path.Substring(path.LastIndexOf('/') + 1));
                    done(new HttpResp { Result = 2, Code = 0 });
                    return;
                }
                KeyValuePair<int, GDict> a = Answer(req.Method, path, body);
                a.Value["ok"] = a.Key == 200;
                a.Value["now"] = clock.UnixMs;
                var resp = new HttpResp { Result = 0, Code = a.Key, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a.Value)) };
                if (Hold)
                    held = () => done(resp);
                else
                    done(resp);
            }

            KeyValuePair<int, GDict> Answer(string method, string path, GDict body)
            {
                if (path == "/v1/hello" || path == "/v1/lobby" || path == "/v1/me")
                    return Yes(new GDict { ["active"] = Holds(me) && (State == "open" || State == "started") ? "t9" : "", ["invites"] = new List<object>() });
                if (path == "/v1/t/create")
                {
                    Host = me;
                    Put(me, "ME", "paid");
                    return Yes(new GDict { ["tid"] = "t9" });
                }
                if (!path.StartsWith("/v1/t/t9", StringComparison.Ordinal))
                    return No(404, "none");
                string what = path.Substring("/v1/t/t9".Length).TrimStart('/');
                if (what == "")
                {
                    Said.Add("read");
                    var players = new List<object>();
                    foreach (string id in Ids)
                        players.Add(new GDict { ["id"] = id, ["name"] = Names[id], ["team"] = -1L, ["st"] = St[id], ["prize"] = 0L });
                    return Yes(new GDict
                    {
                        ["t"] = new GDict { ["tid"] = "t9", ["host"] = Host, ["state"] = State, ["deadline"] = 0L, ["started"] = 0L },
                        ["players"] = players,
                        ["me"] = St.TryGetValue(me, out string mine) ? new GDict { ["st"] = mine, ["team"] = -1L, ["prize"] = 0L } : null,
                    });
                }
                if (what == "kick")
                {
                    string id = GV.Str(body.Get("id", ""));
                    Said.Add("kick " + id);
                    if (Busy > 0)
                    {
                        Busy--;
                        return No(429, "slow");
                    }
                    if (id == me || id == "")
                        return No(400, "bad");
                    if (Host != me)
                        return No(403, "host");
                    if (!St.ContainsKey(id))
                        return No(404, "none");
                    if (State != "open")
                        return No(409, "state");
                    if (Holds(id))
                        St[id] = "refunded";
                    return Yes(new GDict());
                }
                Said.Add(what);
                if (what == "join")
                {
                    Put(me, "ME", "paid");
                    return Yes(new GDict());
                }
                if (what == "start" && State == "open")
                {
                    State = "started";
                    return Yes(new GDict());
                }
                if ((what == "leave" || what == "cancel") && State == "open" && Holds(me))
                {
                    St[me] = "left";
                    Coins += FEE;
                }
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
        readonly List<string> said = new List<string>();

        [SetUp]
        public void SetUp()
        {
            env = new ServerUrlEnv(TestServer);
            clock = new TestClock();
            cloud = new TestCloud();
            desk = new Desk(clock, cloud.MyId);
            said.Clear();
            var game = new WolfArena.Save.GameState(new MemoryFiles(), clock, null, new TestLog());
            api = new ServerApi(desk, clock, new MemoryFiles(), game, new TestLog())
            {
                Cloud = cloud, OrdersChecked = true, CfgT = 1.0e9, ShownForTests = () => true,
            };
            api.PutOut += (code, why) => said.Add(code + ": " + why);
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

        /// This phone hosts the paid room t9, two players paid for it.
        void Host()
        {
            Run(3.0);
            desk.Put("p1", "ONE", "paid");
            desk.Put("p2", "TWO", "paid");
            bool ok = false;
            api.CreateChallenge(new GDict { ["code"] = "123456", ["name"] = "ROOM", ["size"] = 2L, ["fee"] = FEE }, r => ok = r.Ok);
            Assert.That(ok, Is.True);
            cloud.RoomTid = "t9";
            Run(1.0);
        }

        /// This phone's player paid for the room t9 of another host and sits in it.
        void InARoom()
        {
            Run(3.0);
            desk.Put("h", "HOST", "paid");
            bool ok = false;
            api.JoinChallenge(new GDict { ["tid"] = "t9", ["fee"] = FEE, ["code"] = "123456", ["host"] = "h", ["size"] = 1L, ["name"] = "ROOM" }, r => ok = r.Ok);
            Assert.That(ok, Is.True);
            cloud.JoinCode = "123456";
            cloud.JoinState = "in";
            Run(1.0);
        }

        [Test]
        public void TheHostsKickTakesThePlayerOutOfTheServersRoom()
        {
            Host();
            api.KickPaid("p1");
            Assert.That(desk.St["p1"], Is.EqualTo("refunded"), "its fee is back");
            Assert.That(desk.St["p2"], Is.EqualTo("paid"));
            Run(30.0);
            Assert.That(desk.Times("kick p1"), Is.EqualTo(1), "answered: once");
        }

        [Test]
        public void AKickWithoutAnAnswerIsSentUntilOneComes()
        {
            Host();
            desk.Lost = "/kick";
            desk.LostTimes = 4;
            desk.Busy = 1;                                  // (then "too many requests": no answer about the player either)
            api.KickPaid("p1");
            api.KickPaid("p2");
            Assert.That(api.KickOn("p1") && api.KickOn("p2"), Is.True);
            Run(1.0);
            Assert.That(desk.St["p1"], Is.EqualTo("paid"));
            Run(4.0 * ServerApi.KICK_GAP_S);
            Assert.That(desk.St["p1"], Is.EqualTo("refunded"));
            Assert.That(desk.St["p2"], Is.EqualTo("refunded"));
            Assert.That(api.KickOn("p1") || api.KickOn("p2"), Is.False);
            int asked = desk.Said.FindAll(s => s.StartsWith("kick", StringComparison.Ordinal)).Count;
            Run(30.0);
            Assert.That(desk.Said.FindAll(s => s.StartsWith("kick", StringComparison.Ordinal)).Count, Is.EqualTo(asked), "answered: no more");
        }

        [Test]
        public void ATapOnKickTwiceIsOneCall()
        {
            Host();
            desk.Lost = "/kick";
            desk.LostTimes = 1;
            api.KickPaid("p1");
            api.KickPaid("p1");
            Run(20.0);
            Assert.That(desk.Times("lost kick") + desk.Times("kick p1"), Is.EqualTo(2), "the lost one and the one that went");
        }

        [TestCase("nobody")]      // 404: never in it
        [TestCase("host")]        // 403
        public void AnAnswerThatWillNotChangeEndsIt(string why)
        {
            Host();
            if (why == "host")
                desk.Host = "h";
            api.KickPaid(why == "host" ? "p1" : "stranger");
            Run(30.0);
            Assert.That(desk.Said.FindAll(s => s.StartsWith("kick", StringComparison.Ordinal)).Count, Is.EqualTo(1));
        }

        [TestCase("start")]
        [TestCase("close")]
        public void ItEndsWithTheRoomsStartOrItsClose(string what)
        {
            Host();
            desk.Lost = "/kick";
            desk.LostTimes = int.MaxValue;
            api.KickPaid("p1");
            Run(5.0);
            int lost = desk.Times("lost kick");
            Assert.That(lost, Is.GreaterThan(0));
            if (what == "start")
                api.StartChallenge(new List<object> { new GDict { ["id"] = cloud.MyId, ["team"] = 0L }, new GDict { ["id"] = "p2", ["team"] = 1L } });
            else
                cloud.RoomTid = "";                          // (its host closed it: /cancel gives every fee back)
            Run(30.0);
            Assert.That(desk.Times("lost kick"), Is.LessThanOrEqualTo(lost + 1), "the START leaves him out, a closed room pays everybody back");
        }

        [Test]
        public void OnlyTheHostOfAnOpenPaidRoomKicks()
        {
            api.KickPaid("p1");
            InARoom();
            api.KickPaid("h");
            Run(10.0);
            Assert.That(desk.Said, Has.None.StartsWith("kick"));
        }

        [Test]
        public void WhoPaidForTheHostsRoomIsReadByIdAndName()
        {
            Host();
            desk.Put("p3", "", "refunded");
            desk.Put("p4", "", "paid");
            List<GDict> got = null;
            bool? ok = null;
            api.FetchRoll((o, l) =>
            {
                ok = o;
                got = l;
            });
            Assert.That(ok, Is.True);
            Assert.That(got.ConvertAll(p => GV.Str(p["id"]) + "=" + GV.Str(p["name"])), Is.EqualTo(new[] { "p1=ONE", "p2=TWO", "p4=PLAYER" }), "the paid ones, but not this phone's own");
            desk.Lost = "/t9";
            desk.LostTimes = 1;
            api.FetchRoll((o, l) => ok = o);
            Assert.That(ok, Is.False, "no answer");
            cloud.RoomTid = "";
            Run(1.0);
            ok = null;
            api.FetchRoll((o, l) => ok = o);
            Assert.That(ok, Is.False, "no room of its own any more");
        }

        [Test]
        public void ARemovedPlayerReadsThatTheHostRemovedHimAndThatHisFeeIsBack()
        {
            InARoom();
            Assert.That(api.Coins, Is.EqualTo(80));
            desk.Coins = 80;
            desk.Refund(cloud.MyId);                          // (the host's KICK: the room's own message never came)
            Run(ServerApi.POLL_S + 1.0);
            Assert.That(said, Is.EqualTo(new[] { "123456: THE HOST REMOVED YOU FROM ROOM 123456. YOUR ENTRY FEE IS BACK." }));
            Assert.That(api.Paid.IsEmpty(), Is.True);
            Assert.That(api.Coins, Is.EqualTo(100));
            Assert.That(desk.Said, Does.Not.Contain("leave"), "there is nothing left to leave");
            Run(60.0);
            Assert.That(said.Count, Is.EqualTo(1), "once");
        }

        [Test]
        public void APlayerOfARoomTheServerClosedReadsThatToo()
        {
            InARoom();
            desk.State = "refunded";                          // (its time was over, or its host called it off)
            desk.Refund(cloud.MyId);
            Run(ServerApi.POLL_S + 1.0);
            Assert.That(said, Is.EqualTo(new[] { "123456: ROOM 123456 IS CLOSED. YOUR ENTRY FEE IS BACK." }));
            Assert.That(api.Paid.IsEmpty() && api.Coins == 100, Is.True);
        }

        /// A host's own fee is taken at his START only: nothing of his comes back when the room closes before it.
        [Test]
        public void AHostWhoseRoomTheServerClosedReadsThatEveryFeeIsBack()
        {
            Host();
            long had = api.Coins;
            desk.State = "refunded";                          // (its time was over before its START)
            foreach (string id in desk.Ids)
                desk.St[id] = "refunded";
            Run(ServerApi.POLL_S + 1.0);
            Assert.That(said, Is.EqualTo(new[] { "123456: ROOM 123456 IS CLOSED. EVERY ENTRY FEE IS BACK." }));
            Assert.That(api.Paid.IsEmpty() && api.Coins == had, Is.True);
        }

        [Test]
        public void ThePlayerWhoLeftBeforeTheRoomAnsweredIsToldNothing()
        {
            InARoom();
            desk.Refund(cloud.MyId);
            desk.Hold = true;
            api.SetActive("");
            Run(0.5);
            Assert.That(desk.Times("read"), Is.EqualTo(1), "the room is asked, its answer is on its way");
            api.DropPaid();                                   // (his own LEAVE)
            Assert.That(api.Paid.IsEmpty(), Is.True);
            desk.Release();
            Run(5.0);
            Assert.That(desk.Times("leave"), Is.EqualTo(1));
            Assert.That(said, Is.Empty, "an answer about a room he has left");
        }

#if !UNITY_5_3_OR_NEWER
        /// The lobby's frames in an open paid room, its host's and a player's, allocate nothing between two calls. (dotnet only:
        /// Unity's Mono counts a thread's allocations otherwise.)
        [TestCase(true)]
        [TestCase(false)]
        public void TheLobbysFramesInAPaidRoomAllocateNothing(bool host)
        {
            if (host)
                Host();
            else
                InARoom();
            for (int i = 0; i < 20; i++)
                api.Process(0.001);
            int calls = desk.Said.Count;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                api.Process(0.001);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0L));
            Assert.That(desk.Said.Count, Is.EqualTo(calls), "no call went in these frames");
        }
#endif

        [Test]
        public void ALobbyAnswerAloneEndsNothing()
        {
            // the lobby names no room (an older answer), the room itself still counts him in; and a room that has started
            InARoom();
            string st = desk.St[cloud.MyId];
            api.SetActive("");
            Run(1.0);
            Assert.That(desk.Times("read"), Is.EqualTo(1), "the room itself is asked");
            Assert.That(said, Is.Empty);
            Assert.That(api.Paid.IsEmpty(), Is.False);
            Assert.That(desk.St[cloud.MyId], Is.EqualTo(st));
            cloud.StartedCode = "123456";
            api.MatchStarting(cloud);
            api.SetActive("");
            Run(1.0);
            Assert.That(desk.Times("read"), Is.EqualTo(1), "a started one is its match's");
            Assert.That(said, Is.Empty);
        }
    }
}
