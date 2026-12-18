// sp-e2e lane, tests only: Assets/WolfArena/Tests/UI/Search/LobbyTwoPhonesStackTests.cs (EditMode, WolfArena.UI.Tests).
// Two phones' lobbies in one process on THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs: the real wa-api and the
// real match host on this machine, started beside the run on the port of the run's LW_SERVER_URL; this lane's 47896):
// each phone a whole Cloud on the relay in memory (Net.Protocol's MemRelay through ChallengePhones, as
// LobbyChallengeHeldTests plays them) with its own lobby search side (LobbyOnline on a fake lobby) whose searches ask
// the real wa-api through the game's ServerApi and UnityHttp, signed with that phone's own key (its Cloud's: the account
// its first ask's hello makes), the Cloud's CodeRelay events handed to both sides as App/MatchmakeHooks.cs hands them to
// the app's one:
//   DUEL      A challenges B (DUEL 1 VS 1) and B accepts: A's lobby opens the challenge's room on the match server
//             ("new"), the room's code goes to B over the challenge's room, B's lobby joins it on the other side, A's
//             START once both sides hold a player: both lobbies load the online match, seated in one room of the host
//             on the two sides (GET /local/room: the two accounts)
//   GROUP     A leads a group of two with B: LONE WOLF DUO's START asks with the group's accounts, B's lobby follows the
//             leader's search, two more players search DUO alone (POST /local/seats): both lobbies load the match, A and
//             B on one side of one room, the two others on the other; the seat is the group's own (LobbyOnline.GroupSeat:
//             what PLAY AGAIN TOGETHER asks, MatchmakeHooks.GroupsMatch)
//   TOGETHER  after that match, PLAY AGAIN TOGETHER as the app does it (MatchmakeHooks.AgainTogether: the old room left,
//             the group back in its lobbies, the leader's START pressed again): the group searches again with its
//             accounts, B follows, and both are seated together in a new room
// Ignored when nothing listens on the stack's port (the stack runs beside the run, never inside it):
//   node Goldens/Match/local_match.mjs 47896 0
//   LW_SERVER_URL=http://127.0.0.1:47896 uwrun test <worktree> editmode WolfArena.UI.Tests.LobbyTwoPhonesStackTests
// Nothing here talks to anything but 127.0.0.1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class LobbyTwoPhonesStackTests
    {
        /// The longest wait of one step (a search's seat, the code over the relay, the stack's own seats).
        const double WaitS = 40.0;
        const string Local = "http://127.0.0.1:";

        /// One phone's half beside its Cloud: its ServerApi on its own UnityHttp, its lobby search side on a fake lobby,
        /// and every search that side made (newest last).
        sealed class Side
        {
            public MemRelay.Phone P;
            public UnityHttp Http;
            public ServerApi Api;
            public FakeLobby Lobby;
            public LobbyOnline Online;
            public readonly List<MatchSearch> Made = new List<MatchSearch>();

            /// The newest search of this side that holds a seat (null: none).
            public MatchSearch Seated()
            {
                for (int i = Made.Count - 1; i >= 0; i--)
                {
                    if (Made[i].State == MatchSearchState.Seated && Made[i].Seat != null)
                        return Made[i];
                }
                return null;
            }

            public MatchSeat Seat => Seated()?.Seat;
        }

        /// The machine's clock (wa-api checks a call's time against its own).
        sealed class RealClock : IClock
        {
            readonly Stopwatch since = Stopwatch.StartNew();
            public long TicksMs => since.ElapsedMilliseconds;
            public long TicksUs => since.ElapsedTicks * 1000000L / Stopwatch.Frequency;
            public double UnixTime => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            public long UnixMs => (long)(UnixTime * 1000.0);
        }

        /// A call of the test's own to the stack (/local/...), and its answer once it came.
        sealed class Call
        {
            public bool Done;
            public HttpResp Resp;
            public string Text => Resp != null && Resp.Body != null ? Encoding.UTF8.GetString(Resp.Body) : "";
        }

        MemRelay relay;
        MemRelay.Phone a, b;
        Side sideA, sideB;
        UiFonts fonts;
        UnityHttp stackHttp;
        string api = "";
        readonly Stopwatch frames = Stopwatch.StartNew();
        double lastS;

        static int StackPort()
        {
            string url = Environment.GetEnvironmentVariable("LW_SERVER_URL") ?? "";
            if (!url.StartsWith(Local, StringComparison.Ordinal))
                return 0;
            string rest = url.Substring(Local.Length);
            int slash = rest.IndexOf('/');
            if (slash >= 0)
                rest = rest.Substring(0, slash);
            return int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port > 0 && port < 65536 ? port : 0;
        }

        static bool Listening(int port)
        {
            try
            {
                using (var tcp = new TcpClient())
                    return tcp.ConnectAsync("127.0.0.1", port).Wait(500) && tcp.Connected;
            }
            catch (Exception)
            {
                return false;
            }
        }

        [SetUp]
        public void SetUp()
        {
            int port = StackPort();
            if (port == 0 || port == 9 || !Listening(port))
                Assert.Ignore("no local match stack: start it beside the run (node Goldens/Match/local_match.mjs 47896 0) and give "
                    + "the run LW_SERVER_URL=http://127.0.0.1:47896");
            api = Local + port.ToString(CultureInfo.InvariantCulture);
            Assert.That(ServerConfig.IsTestServer(ServerApi.BaseUrl()), Is.True, "the stack is a test server");
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            ChallengePhones.Fresh();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register(SearchGame.Make("default"));
            (relay, a, b) = ChallengePhones.TwoPhones();
            sideA = NewSide(a);
            sideB = NewSide(b);
            stackHttp = new UnityHttp();
            Hear();
            lastS = frames.Elapsed.TotalSeconds;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Side s in new[] { sideA, sideB })
            {
                if (s == null)
                    continue;
                foreach (MatchSearch m in s.Made)
                    m.Stop();
                s.Http.AbortAll();
            }
            stackHttp?.AbortAll();
            sideA = sideB = null;
            ChallengePhones.Forget();
            RoomTickets.ResetForTests();
            Searches.ResetForTests();
            Services.Reset();
            fonts?.Dispose();
            fonts = null;
        }

        Side NewSide(MemRelay.Phone p)
        {
            var s = new Side { P = p, Http = new UnityHttp(), Lobby = new FakeLobby() };
            s.Api = new ServerApi(s.Http, new RealClock(), p.Files, null, p.Log) { Cloud = p.C };
            s.Online = new LobbyOnline(() =>
            {
                var m = new MatchSearch(s.Api);
                s.Made.Add(m);
                return m;
            }, () => p.C);
            s.Online.Attach(s.Lobby);
            return s;
        }

        // the Cloud's CodeRelay events to both phones' search sides (App/MatchmakeHooks.cs: the app's one side; each side
        // takes only its own Cloud's)
        void Hear()
        {
            CodeRelay.ResetForTests();
            CodeRelay.ChallengeTaken += (c, id, name) =>
            {
                sideA.Online.ChallengeTaken(c, id, name);
                sideB.Online.ChallengeTaken(c, id, name);
            };
            CodeRelay.CodeHeard += (c, kind, code, from) =>
            {
                sideA.Online.CodeHeard(c, kind, code, from);
                sideB.Online.CodeHeard(c, kind, code, from);
            };
            CodeRelay.ChallengeLeft += (c, matchRoom, name) =>
            {
                sideA.Online.ChallengeLeft(c, matchRoom, name);
                sideB.Online.ChallengeLeft(c, matchRoom, name);
            };
        }

        // one frame as the app runs it, on the machine's time: the relay and the phones' Clouds, each phone's ServerApi
        // and UnityHttp, then each lobby's search side (MatchmakeHooks.Step); the test's own calls
        void Frame()
        {
            double now = frames.Elapsed.TotalSeconds;
            double dt = Math.Min(Math.Max(now - lastS, 0.001), 0.1);
            lastS = now;
            relay.Frame(dt);
            foreach (Side s in new[] { sideA, sideB })
            {
                s.Api.Process(dt);
                s.Http.Process(dt);
                s.Online.Process(dt);
            }
            stackHttp.Process(dt);
        }

        IEnumerator Until(Func<bool> done, Func<string> what, double seconds = WaitS)
        {
            double until = frames.Elapsed.TotalSeconds + seconds;
            while (!done())
            {
                Assert.That(frames.Elapsed.TotalSeconds, Is.LessThan(until), what());
                yield return null;
                Frame();
            }
        }

        IEnumerator For(double seconds)
        {
            double until = frames.Elapsed.TotalSeconds + seconds;
            while (frames.Elapsed.TotalSeconds < until)
            {
                yield return null;
                Frame();
            }
        }

        Call Ask(string method, string path, string json = "")
        {
            var call = new Call();
            var req = new HttpReq { Method = method, Url = api + path, Body = json, TimeoutS = WaitS };
            if (method == "POST")
                req.Headers = new[] { "Content-Type: application/json" };
            stackHttp.Send(req, resp =>
            {
                call.Resp = resp;
                call.Done = true;
            });
            return call;
        }

        static GDict Parse(Call call, string what)
        {
            Assert.That(call.Done, Is.True, what);
            Assert.That(call.Resp.Result, Is.EqualTo(UnityHttp.RESULT_SUCCESS), what + ": no answer");
            Assert.That(call.Resp.Code, Is.EqualTo(200), what + ": " + call.Text);
            var data = GodotJson.ParseString(call.Text) as GDict;
            Assert.That(data, Is.Not.Null, what + ": " + call.Text);
            return data;
        }

        // POST /local/seats {mode, n}: `n` of the stack's own accounts search a quick match of `mode` until seated
        Call StackSeats(MatchMode mode, int n) =>
            Ask("POST", "/local/seats", GodotJson.Stringify(new GDict { { "mode", (long)mode }, { "n", (long)n } }));

        // GET /local/room's players of `room`: account -> team
        IEnumerator RoomPlayers(string room, Action<Dictionary<string, long>> got)
        {
            Call c = Ask("GET", "/local/room?id=" + room);
            yield return Until(() => c.Done, () => "GET /local/room answers");
            GDict data = Parse(c, "/local/room");
            var players = new Dictionary<string, long>(StringComparer.Ordinal);
            Assert.That(data.Get("players"), Is.InstanceOf<List<object>>(), "the room's players: " + c.Text);
            foreach (object o in (List<object>)data.Get("players"))
            {
                if (o is GDict p)
                    players[GV.Str(p.Get("account", ""))] = GV.Int(p.Get("team", -1L));
            }
            got(players);
        }

        // A and B friends; A's GROUP INVITE taken by B: a group of two that A leads (CloudMatchCodeTests.GroupOfTwo's way)
        void GroupOfTwo()
        {
            a.Game.AddFriend(b.Id, "JOINB");
            b.Game.AddFriend(a.Id, "LEADA");
            string invitedBy = "";
            b.C.GroupInvited += who => invitedBy = who;
            Assert.That(a.C.GroupInvite(b.Id), Is.True, "the GROUP INVITE goes out");
            relay.Until(() => invitedBy != "", 0.016, 200);
            b.C.AnswerGroupInvite(true);
            relay.Until(() => b.C.InGroup() && GV.Str(b.C.Group.Get("leader", "")) == a.Id
                && a.C.Group.Get("members") is List<object> m && m.Count == 2
                && b.C.Group.Get("members") is List<object> n && n.Count == 2, 0.016, 400);
            relay.Run(0.5);                             // (B's join settled: its first roster heard)
        }

        string Searching() =>
            "A " + (sideA.Made.Count > 0 ? sideA.Made[sideA.Made.Count - 1].State + " '" + sideA.Made[sideA.Made.Count - 1].Err + "'" : "none")
            + ", B " + (sideB.Made.Count > 0 ? sideB.Made[sideB.Made.Count - 1].State + " '" + sideB.Made[sideB.Made.Count - 1].Err + "'" : "none")
            + "; A's notice '" + (sideA.Lobby.Find("NoticeText")?.text ?? "") + "', B's '" + (sideB.Lobby.Find("NoticeText")?.text ?? "") + "'";

        // ------------------------------------------------------------------------------------- DUEL

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator ADuelChallengeTakenSeatsBothPhonesInOneRoomOnTheTwoSides()
        {
            ChallengePhones.Challenge(relay, a, b);
            yield return For(0.5);
            b.C.Answer(true);
            string room = ChallengePhones.RoomOf(b.C);
            Assert.That(room, Is.Not.Empty, "B waits in the challenge's match room");

            yield return Until(() => sideA.Made.Count > 0, () => "A's lobby hears the acc and opens the challenge's room");
            yield return Until(() => sideB.Made.Count > 0, () => "the room's code reaches B, whose lobby asks with it (" + Searching() + ")");
            Assert.That(sideB.Online.Room, Is.Not.Null);
            Assert.That(sideB.Online.Room.Kind, Is.EqualTo("challenge"), "B joins the challenge's room");
            yield return Until(() => sideA.Lobby.Loads.Count > 0 && sideB.Lobby.Loads.Count > 0,
                () => "both lobbies load the online match (" + Searching() + ")");
            Assert.That(sideA.Lobby.Loads, Is.EqualTo(new[] { true }));
            Assert.That(sideB.Lobby.Loads, Is.EqualTo(new[] { true }));

            MatchSeat seatA = sideA.Seat, seatB = sideB.Seat;
            Assert.That(seatA, Is.Not.Null, "A's seat");
            Assert.That(seatB, Is.Not.Null, "B's seat");
            Assert.That(seatB.Room, Is.EqualTo(seatA.Room), "one room");
            Assert.That(seatA.Mode, Is.EqualTo((int)MatchMode.Solo), "a 1 VS 1");
            Assert.That(new[] { seatA.Team, seatB.Team }, Is.EquivalentTo(new[] { 0, 1 }), "the two sides");
            Assert.That(seatA.Url, Does.StartWith("ws://127.0.0.1:"), "the local host");
            Dictionary<string, long> players = null;
            yield return RoomPlayers(seatA.Room, p => players = p);
            Assert.That(players.Keys, Is.EquivalentTo(new[] { a.Id, b.Id }), "the host's room holds the two accounts");
            Assert.That(players[a.Id], Is.Not.EqualTo(players[b.Id]));

            sideA.Seated().Leave();
            sideB.Seated().Leave();
            yield return For(0.5);
        }

        // ------------------------------------------------------------------------------------- GROUP and TOGETHER

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator AGroupsDuoStartSeatsItTogetherAndPlayAgainTogetherSeatsItTogetherAgain()
        {
            GroupOfTwo();
            yield return For(0.5);
            Assert.That(sideA.Online.Start(sideA.Lobby, "team_search", 2), Is.EqualTo(""), "the leader's START: the group's search");
            Assert.That(sideA.Made, Has.Count.EqualTo(1));
            Call others = StackSeats(MatchMode.Duo, 2);
            yield return Until(() => sideB.Made.Count > 0, () => "B's lobby follows its leader's search");
            yield return Until(() => sideA.Lobby.Loads.Count > 0 && sideB.Lobby.Loads.Count > 0 && others.Done,
                () => "both lobbies load the group's match (" + Searching() + "; the stack's seats " + (others.Done ? others.Text : "asking") + ")");
            string first = Together(sideA, sideB, others, "the group's START");
            Assert.That(sideA.Online.GroupSeat, Is.SameAs(sideA.Seated()), "the leader's seat is the group's own (PLAY AGAIN TOGETHER's)");
            Assert.That(sideB.Online.GroupSeat, Is.SameAs(sideB.Seated()), "and the member's");
            Dictionary<string, long> players = null;
            yield return RoomPlayers(first, p => players = p);
            Assert.That(players, Has.Count.EqualTo(4), "a DUO room of four");
            Assert.That(players[a.Id], Is.EqualTo(players[b.Id]), "A and B on one side on the host");

            // PLAY AGAIN TOGETHER (NetarenaHooks' PlayAgain with OnlineRematch.Together, MatchmakeHooks.AgainTogether): the
            // old room left, the group back in its lobbies, the leader's START pressed in the first lobby served
            MatchSearch oldA = sideA.Seated(), oldB = sideB.Seated();
            oldA.Leave();
            oldB.Leave();
            sideA.Lobby = new FakeLobby();
            sideB.Lobby = new FakeLobby();
            sideA.Online.Attach(sideA.Lobby);
            sideB.Online.Attach(sideB.Lobby);
            yield return For(1.0);
            Assert.That(GV.Str(a.C.Group.Get("status", "")), Is.Not.EqualTo("searching"), "the group's last search is over");
            Assert.That(sideA.Online.Start(sideA.Lobby, "team_search", 2), Is.EqualTo(""), "PLAY AGAIN TOGETHER: the leader's START again");
            Assert.That(sideA.Made, Has.Count.EqualTo(2));
            others = StackSeats(MatchMode.Duo, 2);
            yield return Until(() => sideB.Made.Count > 1, () => "B's lobby follows the leader's new search");
            yield return Until(() => sideA.Lobby.Loads.Count > 0 && sideB.Lobby.Loads.Count > 0 && others.Done,
                () => "both lobbies load the next match (" + Searching() + "; the stack's seats " + (others.Done ? others.Text : "asking") + ")");
            string again = Together(sideA, sideB, others, "PLAY AGAIN TOGETHER");
            Assert.That(again, Is.Not.EqualTo(first), "a new room");
            Assert.That(sideA.Seated(), Is.Not.SameAs(oldA), "a new search");
            Assert.That(sideA.Online.GroupSeat, Is.SameAs(sideA.Seated()), "the group's own again");
            yield return RoomPlayers(again, p => players = p);
            Assert.That(players[a.Id], Is.EqualTo(players[b.Id]), "together again on the host");

            sideA.Seated().Leave();
            sideB.Seated().Leave();
            yield return For(0.5);
        }

        // both lobbies loaded the match of one room, A and B on one side, the stack's two seats on the other: that room
        static string Together(Side l, Side m, Call others, string what)
        {
            Assert.That(l.Lobby.Loads, Is.EqualTo(new[] { true }), what + ": the leader's lobby loads the online match");
            Assert.That(m.Lobby.Loads, Is.EqualTo(new[] { true }), what + ": the member's too");
            MatchSeat seatL = l.Seat, seatM = m.Seat;
            Assert.That(seatL, Is.Not.Null, what + ": the leader's seat");
            Assert.That(seatM, Is.Not.Null, what + ": the member's seat");
            Assert.That(seatM.Room, Is.EqualTo(seatL.Room), what + ": one room");
            Assert.That(seatM.Team, Is.EqualTo(seatL.Team), what + ": one side");
            Assert.That(seatL.Mode, Is.EqualTo((int)MatchMode.Duo), what + ": a DUO");
            Assert.That(seatL.Slot, Is.Not.EqualTo(seatM.Slot), what + ": a seat each");
            GDict data = Parse(others, "/local/seats");
            Assert.That(data.Get("seats"), Is.InstanceOf<List<object>>(), what + ": the stack's seats");
            var seats = (List<object>)data.Get("seats");
            Assert.That(seats, Has.Count.EqualTo(2));
            foreach (object o in seats)
            {
                var s = (GDict)o;
                Assert.That(GV.Str(s.Get("room", "")), Is.EqualTo(seatL.Room), what + ": the two others in the same room");
                Assert.That(GV.Int(s.Get("team", -1L)), Is.Not.EqualTo((long)seatL.Team), what + ": on the other side");
            }
            return seatL.Room;
        }
    }
}
