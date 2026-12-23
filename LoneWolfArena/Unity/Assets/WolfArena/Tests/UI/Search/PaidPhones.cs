// Tests only: Assets/WolfArena/Tests/UI/Search/PaidPhones.cs (EditMode, WolfArena.UI.Tests).
// Two or three online phones in one PAID CUSTOM room, for the tests of what a paid room does when a phone's net goes away, an
// answer is lost or a player leaves (PaidSeatTests and its neighbours): each phone is a whole Cloud on the relay in memory
// (Net.Protocol's MemRelay through ChallengePhones), its own game server client (ServerApi over a line of its own) and its own
// lobby search side (LobbyOnline on a fake lobby); one stand-in (PaidDesk) is the game's server and the match server for all of
// them, and answers by the state of its one room as server/src does. One process has one game's services: the ones of the phone
// whose frame runs are put in before it (Use). Nothing here talks to a network.
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The game's server for one paid room (challenges.js: create, join, leave, cancel, kick, start, beat, GET) and the match
    /// server's room of its START (match.js and the matchmaker: a seat for each player of the roster once all of them asked, or
    /// ALL_IN_S after the first with both sides there; called off VOID_S after the START when nobody could play). Each phone's
    /// calls come over its own Line.
    /// </summary>
    sealed class PaidDesk
    {
        public const string TID = "t7";
        public const long FEE = 20;
        public const double VOID_S = 60.0, ALL_IN_S = 20.0, SILENT_S = 10.0;

        public sealed class Player
        {
            public string Who = "", Id = "", Name = "", St = "";
            public long Team = -1, Coins = 100;
            public bool In;                         // it asked the match server for its place, and still does
            public double AskedS;
            public bool Seated;
        }

        public readonly List<Player> Players = new List<Player>();
        /// "" (no room), "open", "started", "finished" or "refunded".
        public string State = "";
        public string Host = "", Code = "", Rules = "";
        public long Size = 1, StartedMs;
        /// The match goes on (its seats are given).
        public bool MatchOn;
        /// Every paid room's call and every ask for a seat, as they arrive: "A start", "B leave", "B ticket", "B unseat".
        public readonly List<string> Said = new List<string>();
        /// What the match server answers to the asks for a seat for now ("" its own answers): "full", "match_off".
        public string TicketErr = "";

        readonly Func<long> unixMs;
        double nowS, startS, bothS = -1.0;
        string roster = "";

        public PaidDesk(Func<long> unixMs) => this.unixMs = unixMs;

        public Player Of(string who) => Players.Find(p => p.Who == who);
        public int Times(string call) => Said.FindAll(s => s == call).Count;

        Player ById(string id) => Players.Find(p => p.Id == id);
        static bool Holds(Player p) => p.St == "paid" || p.St == "in";

        public Line NewLine(string who, string id, string name)
        {
            Players.Add(new Player { Who = who, Id = id, Name = name });
            return new Line(this, who);
        }

        /// The time goes on: a paid room nobody could play is called off, every fee back.
        public void Step(double dt)
        {
            nowS += dt;
            if (State != "started" || MatchOn)
                return;
            foreach (Player p in Players)
                if (p.In && nowS - p.AskedS > SILENT_S)
                    p.In = false;
            bool blue = Players.Exists(p => p.St == "in" && p.In && p.Team == 0), orange = Players.Exists(p => p.St == "in" && p.In && p.Team == 1);
            bothS = blue && orange ? (bothS < 0.0 ? nowS : bothS) : -1.0;
            if (blue && orange && (!Players.Exists(p => p.St == "in" && !p.In) || nowS - bothS >= ALL_IN_S))
                MatchOn = true;
            else if (nowS - startS >= VOID_S)
                Void();
        }

        /// The match, or the room without one, called off: every fee back.
        public void Void()
        {
            State = "refunded";
            MatchOn = false;
            foreach (Player p in Players)
            {
                if (!Holds(p))
                    continue;
                p.St = "refunded";
                p.Coins += FEE;
            }
        }

        KeyValuePair<int, GDict> Answer(string who, string method, string path, GDict body)
        {
            Player me = Of(who);
            int query = path.IndexOf('?');
            if (query >= 0)
                path = path.Substring(0, query);
            if (path == "/v1/match/ticket")
                return Ticket(me, body);
            if (path == "/v1/t/create")
                return Create(me, body);
            if (path.StartsWith("/v1/t/" + TID, StringComparison.Ordinal))
                return State == "" ? Fail(404, "none") : Room(me, method, path.Substring(("/v1/t/" + TID).Length), body);
            if (path.StartsWith("/v1/t/", StringComparison.Ordinal))
                return Fail(404, "none");
            if (path == "/v1/lobby" || path == "/v1/me" || path == "/v1/hello" || path == "/v1/status")
                return Yes(new GDict
                {
                    ["coins"] = me.Coins, ["win_coins"] = 0L, ["active"] = Active(me), ["invites"] = new List<object>(),
                });
            return Fail(404, "none");
        }

        string Active(Player p) => Holds(p) && (State == "open" || State == "started") ? TID : "";

        KeyValuePair<int, GDict> Create(Player me, GDict body)
        {
            Said.Add(me.Who + " create");
            if (Active(me) != "")
                return Fail(409, "busy");
            State = "open";
            Host = me.Who;
            Code = GV.Str(body.Get("code", ""));
            Rules = GV.Str(body.Get("rules", ""));
            Size = GV.Int(body.Get("size", 1L));
            foreach (Player p in Players)
                p.St = "";
            me.St = "paid";
            me.Coins -= FEE;
            return Yes(new GDict { ["tid"] = TID, ["coins"] = me.Coins, ["win_coins"] = 0L });
        }

        KeyValuePair<int, GDict> Room(Player me, string method, string what, GDict body)
        {
            if (method == "GET")
            {
                Said.Add(me.Who + " read");
                return Yes(Page(me));
            }
            what = what.Substring(1);
            Said.Add(me.Who + " " + what);
            switch (what)
            {
                case "join":
                    if (Active(me) != "")
                        return Yes(Coins(me));
                    if (State != "open")
                        return Fail(409, "state");
                    if (me.St == "refunded" && kicked.Contains(me.Who))
                        return Fail(403, "kicked");
                    me.St = "paid";
                    me.Coins -= FEE;
                    return Yes(Coins(me));
                case "leave":
                    if (State == "started")
                        return Fail(409, "state");
                    if (me.Who == Host && State == "open")
                        Void();
                    else if (Holds(me))
                    {
                        me.St = "left";
                        me.Coins += FEE;
                    }
                    return Yes(Coins(me));
                case "cancel":
                    if (me.Who != Host)
                        return Fail(403, "host");
                    if (State == "started")
                        return Fail(409, "state");
                    if (State == "open")
                        Void();
                    return Yes(Coins(me));
                case "kick":
                    return Kick(me, GV.Str(body.Get("id", "")));
                case "start":
                    return Start(me, body.Get("roster") as List<object> ?? new List<object>());
                case "beat":
                    if (State != "started")
                        return Fail(409, "state");
                    return me.Seated ? Yes(new GDict { ["state"] = State }) : Fail(409, "referee");
                case "result":
                    return Fail(409, "referee");
                default:
                    return Fail(404, "none");
            }
        }

        readonly HashSet<string> kicked = new HashSet<string>(StringComparer.Ordinal);

        KeyValuePair<int, GDict> Kick(Player me, string id)
        {
            if (me.Who != Host)
                return Fail(403, "host");
            if (State != "open")
                return Fail(409, "state");
            Player p = ById(id);
            if (p == null || p == me)
                return Fail(400, "bad");
            kicked.Add(p.Who);
            if (Holds(p))
            {
                p.St = "refunded";
                p.Coins += FEE;
            }
            return Yes(new GDict());
        }

        KeyValuePair<int, GDict> Start(Player me, List<object> list)
        {
            if (me.Who != Host)
                return Fail(403, "host");
            string key = ServerRoster(list);
            if (State == "started")
                return key == roster ? Yes(Coins(me)) : Fail(409, "state");
            if (State != "open")
                return Fail(409, "state");
            var ids = new List<object>();
            foreach (object o in list)
                if (!(ById(GV.Str(((GDict)o)["id"])) is Player p) || p.St != "paid")
                    ids.Add(((GDict)o)["id"]);
            if (ids.Count > 0)
            {
                KeyValuePair<int, GDict> no = Fail(409, "unpaid");
                no.Value["ids"] = ids;
                return no;
            }
            foreach (Player p in Players)
            {
                if (p.St != "paid")
                    continue;
                GDict seat = (GDict)list.Find(o => GV.Str(((GDict)o)["id"]) == p.Id);
                p.St = seat != null ? "in" : "refunded";
                if (seat != null)
                    p.Team = GV.Int(seat["team"]);
                else
                    p.Coins += FEE;
            }
            State = "started";
            StartedMs = unixMs();
            startS = nowS;
            roster = key;
            return Yes(Coins(me));
        }

        static string ServerRoster(List<object> list)
        {
            var keys = new List<string>();
            foreach (object o in list)
                keys.Add(GV.Str(((GDict)o)["id"]) + ":" + GV.Str(((GDict)o)["team"]));
            keys.Sort(string.CompareOrdinal);
            return string.Join(",", keys);
        }

        KeyValuePair<int, GDict> Ticket(Player me, GDict body)
        {
            if (GV.Truthy(body.Get("leave", false)))
            {
                Said.Add(me.Who + " unseat");
                me.In = me.Seated = false;
                return Yes(new GDict { ["left"] = true });
            }
            Said.Add(me.Who + " ticket");
            if (TicketErr != "")
                return Fail(503, TicketErr);
            if (GV.Str(body.Get("tid", "")) != TID)
                return Fail(404, "none");
            if (State == "refunded" || State == "finished")
                return Fail(503, "match_off");
            if (State != "started")
                return Fail(409, "state");
            if (me.St != "in")
                return Fail(403, "player");
            me.In = true;
            me.AskedS = nowS;
            if (!MatchOn)
                return Yes(new GDict { ["wait"] = true, ["retry_ms"] = 2000L });
            me.Seated = true;
            return Yes(new GDict
            {
                ["room"] = "t-" + TID + "-1", ["slot"] = me.Team, ["team"] = me.Team, ["mode"] = 1L, ["url"] = TicketDesk.SEAT_URL, ["ticket"] = "payload.mac",
            });
        }

        GDict Page(Player me)
        {
            var list = new List<object>();
            foreach (Player p in Players)
                if (p.St != "")
                    list.Add(new GDict { ["id"] = p.Id, ["name"] = p.Name, ["team"] = p.Team, ["st"] = p.St, ["prize"] = 0L });
            return new GDict
            {
                ["t"] = new GDict
                {
                    ["tid"] = TID, ["host"] = Of(Host).Id, ["code"] = Code, ["fee"] = FEE, ["size"] = Size, ["rules"] = Rules, ["state"] = State,
                    ["started"] = State == "open" ? 0L : StartedMs, ["deadline"] = 0L,
                },
                ["players"] = list,
                ["me"] = me.St == "" ? null : new GDict { ["st"] = me.St, ["team"] = me.Team, ["prize"] = 0L },
            };
        }

        static GDict Coins(Player p) => new GDict { ["coins"] = p.Coins, ["win_coins"] = 0L };

        KeyValuePair<int, GDict> Yes(GDict d)
        {
            d["ok"] = true;
            d["now"] = unixMs();
            return new KeyValuePair<int, GDict>(200, d);
        }

        KeyValuePair<int, GDict> Fail(int code, string err) =>
            new KeyValuePair<int, GDict>(code, new GDict { ["ok"] = false, ["err"] = err, ["now"] = unixMs() });

        /// <summary>One phone's way to the server: an answer a moment later, or none at all.</summary>
        public sealed class Line : IHttp
        {
            const double LAG_S = 0.1, NO_NET_S = 3.0;

            sealed class Call
            {
                public double Left;
                public HttpResp Resp;
                public Action<HttpResp> Done;
            }

            readonly PaidDesk desk;
            readonly string who;
            readonly List<Call> out_ = new List<Call>();
            /// No net: nothing arrives, and each call ends without an answer.
            public bool Away;
            /// The calls arrive, their answers do not.
            public bool AnswersLost;

            public Line(PaidDesk desk, string who)
            {
                this.desk = desk;
                this.who = who;
            }

            public void Send(HttpReq req, Action<HttpResp> done)
            {
                if (Away)
                {
                    out_.Add(new Call { Left = NO_NET_S, Resp = new HttpResp { Result = 2, Code = 0 }, Done = done });
                    return;
                }
                string path = req.Url.Substring(ServerApi.BaseUrl().Length);
                GDict body = string.IsNullOrEmpty(req.Body) ? new GDict() : GodotJson.ParseString(req.Body) as GDict ?? new GDict();
                KeyValuePair<int, GDict> a = desk.Answer(who, req.Method, path, body);
                out_.Add(AnswersLost
                    ? new Call { Left = NO_NET_S, Resp = new HttpResp { Result = 13, Code = 0 }, Done = done }
                    : new Call { Left = LAG_S, Resp = new HttpResp { Result = 0, Code = a.Key, Body = new UTF8Encoding(false).GetBytes(GodotJson.Stringify(a.Value)) }, Done = done });
            }

            public void Step(double dt)
            {
                foreach (Call c in out_)
                    c.Left -= dt;
                foreach (Call c in out_.FindAll(x => x.Left <= 0.0))
                {
                    out_.Remove(c);
                    c.Done(c.Resp);
                }
            }
        }
    }

    /// <summary>The phones of one paid room (the file's head): A hosts, B and C pay and join.</summary>
    sealed class PaidPhones : IDisposable
    {
        const string TestServer = "http://127.0.0.1:47843";

        /// The lobby is on screen (the server client's polls run).
        sealed class LobbyFlow : ISceneFlow
        {
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneNames.Lobby;
        }

        public sealed class Phone
        {
            public MemRelay.Phone P;
            public PaidDesk.Line Line;
            public ServerApi Api;
            public FakeLobby Lobby;
            public LobbyOnline Online;
            public Cloud C => P.C;
            public PaidDesk.Player On;              // the server's side of it
            /// Its net is away: no call arrives, its relay link is cut and none opens. NoRelay: the relay alone is.
            public bool Away, NoRelay;
            /// The room screens over its lobby (null: none).
            public Action<double> Screens;
            /// The scene on its screen: another one each time a lobby shows (ServerApi.CurrentSceneId, as ServerHost gives it).
            public long Scene = 1;
        }

        public readonly MemRelay Relay;
        public readonly PaidDesk Desk;
        public readonly Phone A, B;
        public Phone C;
        public string Id = "";                      // the custom room's ID
        readonly List<Phone> phones = new List<Phone>();
        readonly UiFonts fonts;
        readonly string urlWas;

        public PaidPhones()
        {
            urlWas = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", TestServer);
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            ChallengePhones.Fresh();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ISceneFlow>(new LobbyFlow());
            Services.Register<ILog>(new FakeLog());
            MemRelay.Phone a, b;
            (Relay, a, b) = ChallengePhones.TwoPhones();
            Services.Register<IClock>(Relay.Clock);
            Desk = new PaidDesk(() => Relay.Clock.UnixMs);
            A = New(a, "LEADA");
            B = New(b, "JOINB");
            Relay.Turn = p =>
            {
                if (phones.Find(x => x.P == p) is Phone mine)
                    Use(mine);
            };
            CodeRelay.ResetForTests();
        }

        public void Dispose()
        {
            ChallengePhones.Forget();
            RoomTickets.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts.Dispose();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlWas);
        }

        Phone New(MemRelay.Phone p, string name)
        {
            var ph = new Phone { P = p, Lobby = new FakeLobby() };
            ph.Line = Desk.NewLine(p.Name, p.Id, name);
            ph.On = Desk.Of(p.Name);
            ph.Api = new ServerApi(ph.Line, Relay.Clock, new FakeFiles(), p.Game, new FakeLog()) { Cloud = p.C };
            ph.Api.CurrentSceneId = () => ph.Scene;
            ph.Online = new LobbyOnline(() => new MatchSearch(ph.Api), () => p.C);
            phones.Add(ph);
            Use(ph);
            ph.Online.Attach(ph.Lobby);
            return ph;
        }

        /// This phone's services are the game's now.
        public static void Use(Phone p)
        {
            Services.Register(p.Api);
            Services.Register(p.P.Game);
        }

        /// The net of a phone goes away, or is back.
        public void Net(Phone p, bool there)
        {
            p.Away = !there;
            p.Line.Away = !there;
            if (!there)
                Relay.Cut(p.P);
        }

        public void Frame(double dt = 0.02)
        {
            foreach (Phone p in phones)
                if (!p.Away && !p.NoRelay && p.P.Ws != null && p.P.Ws.State == WsState.Connecting)
                    p.P.Ws.State = WsState.Open;
            Relay.Frame(dt);
            foreach (Phone p in phones)
            {
                if (p.P.Stopped)
                    continue;
                Use(p);
                p.Line.Step(dt);
                p.Api.Process(dt);
                p.Online.Process(dt);
                p.Screens?.Invoke(dt);
            }
            Desk.Step(dt);
        }

        public void Run(double seconds)
        {
            for (double t = 0; t < seconds; t += 0.02)
                Frame();
        }

        public double Until(Func<bool> done, string what, double seconds = 10.0)
        {
            for (double t = 0; t < seconds; t += 0.02)
            {
                Frame();
                if (done())
                    return t;
            }
            Assert.Fail(what + " (the server heard: " + string.Join(", ", Desk.Said) + "; A '" + Notice(A) + "', B '" + Notice(B) + "')");
            return seconds;
        }

        /// What a phone reads now: its lobby's notice, else its room's.
        public static string Notice(Phone p)
        {
            VisualElement m = p.Lobby.Dialogs.Modal;
            return m == null ? p.C.RoomNotice : m.Q<Label>("Title")?.text + ": " + p.Lobby.Find("NoticeText")?.text;
        }

        /// A opens a paid room of `size`, B pays and joins it: the host may START.
        public void Room(long size, GDict rules = null)
        {
            Use(A);
            Id = A.C.ReserveRoomCode();
            rules = rules ?? new GDict();
            A.Api.CreateChallenge(new GDict
            {
                ["code"] = Id, ["name"] = "PAID ROOM", ["size"] = size, ["fee"] = PaidDesk.FEE, ["rules"] = WolfArena.Core.Rules.RoomRules.Text(rules), ["public"] = true, ["pw"] = false,
            }, r =>
            {
                A.C.OpenRoom("", rules, Id, size, true);
                A.C.RoomTid = GV.Str(A.Api.Paid["tid"]);
            });
            Until(() => A.C.RoomTid != "", "A's paid room is open");
            Join(B, 2);
        }

        /// A phone pays the fee and joins A's room (`players` in it then).
        public void Join(Phone p, int players)
        {
            Use(p);
            p.Api.JoinChallenge(Card(), r =>
            {
                Assert.That(r.Ok, Is.True, "the fee: " + r.Err);
                p.C.JoinRoom(Id, "");
            });
            Until(() => p.C.JoinState == "in" && p.C.InRoom() && Members(p) == players && Members(A) == players, p.P.Name + " in A's room", 12.0);
            Until(() => A.C.RoomStartWhy() == "", "START is there");
        }

        public GDict Card() => new GDict
        {
            ["tid"] = PaidDesk.TID, ["fee"] = PaidDesk.FEE, ["code"] = Id, ["host"] = A.P.Id, ["size"] = Desk.Size, ["name"] = "PAID ROOM",
        };

        /// A third phone, THIRDC, online and in no room.
        public Phone AddThird() => C = New(ChallengePhones.Third(Relay, A.P, B.P), "THIRDC");

        /// THIRDC pays and comes in too.
        public void Third() => Join(AddThird(), 3);

        /// Another scene for `seconds` (EDIT HUD) and the lobby again: a new scene, a new lobby.
        public void AwayFromTheLobby(Phone p, double seconds)
        {
            Use(p);
            p.Online.LobbyGone();
            p.Scene++;
            Run(seconds);
            Use(p);
            p.Scene++;
            p.Lobby = new FakeLobby();
            p.Online.Attach(p.Lobby);
        }

        public static int Members(Phone p) => p.C.Group.Get("members") is List<object> m ? m.Count : 0;

        /// The players in A's room now, as its START takes them.
        public List<object> InRoom() => ServerApi.RosterFrom((List<object>)A.C.Group["members"], Desk.Size);

        /// The host's START as the room screens send it (RoomsFlow.Start): the players first (`roster`: those of the tap, when others
        /// came in since), then the match. "" when it goes.
        public string Start(List<object> roster = null)
        {
            string said = null;
            Use(A);
            A.Api.StartChallenge(roster ?? InRoom(), r =>
            {
                said = r.Ok ? A.C.RoomStartWith(() =>
                {
                    A.Api.PaidResult = new RefereeResult();
                    return A.Online.TicketStart();
                }) : r.Err;
            });
            Until(() => said != null, "the server's answer to START");
            return said;
        }
    }
}
