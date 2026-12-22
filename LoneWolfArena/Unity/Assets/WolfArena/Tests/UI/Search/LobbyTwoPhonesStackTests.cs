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
//   FREE ROOM a free CUSTOM ROOM (SOLO, then DUO) as the room screens drive it: A opens it with a password, B joins it by
//             its ID, A's START (SocialRooms.Start); the match server's code of the room reaches B in the room's own
//             group message, B's lobby asks for its place with it: both seated in one match on the two sides, and no
//             notice on either phone, not when the room closes for the match either; the match is played by the room's
//             rounds, and the player's phone knows them and its side after its host closed the room. With a third phone in the
//             DUO room that leaves it after the START: the two who stayed are seated without it, before the host's JOIN_S is over
//   PAID SOLO the same with a PAID CUSTOM ROOM of one player a side: its players ask with the challenge's tid
//   PAID      a PAID CUSTOM ROOM with coins nobody paid for (POST /local/coins: a coin order's balance and ledger row), as
//             the room screens drive it (RoomsFlow: CREATE with a fee, JOIN's ENTRY FEE, START), never shown (money stays
//             off and hidden in the game; only this test drives it): A's challenge made with the room's ID, the room
//             opened with its tid; B's fee paid (POST /v1/t/<tid>/join), then the room joined; A's START sends the roster
//             (the host's fee, the pot) and the room's START (SocialRooms.Start: the paid ticket, the referee's result);
//             B's ticket once the room's START reached it; both seated in the challenge's referee room; the match (the
//             game's MatchClient on each seat) to its first fight; B leaves; the host's report settles it: the pot to A,
//             as the game reads it (GET /v1/me, the results' line through RefereeResult, TRANSACTIONS: GET /v1/tx)
// Ignored when nothing listens on the stack's port (the stack runs beside the run, never inside it; a new one for each run:
// the phones' accounts are the same each time, and PAID counts the coins from an account that never won):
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
using WolfArena.Save;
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
            /// The coins its account had before GiveCoins: the stack runs wa-api in TEST_MODE, whose new accounts get
            /// START_COINS (a 'start' ledger row).
            public long Start;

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
        Side sideC;                      // a third phone's (null: none)
        UiFonts fonts;
        UnityHttp stackHttp;
        string api = "";
        readonly Stopwatch frames = Stopwatch.StartNew();
        double lastS;
        bool apiPerPhone;                // each phone's frame runs with its own ServerApi as the game's (PAID)
        NetFactory net;
        MatchClient clientA, clientB;    // the phones' matches on their seats (PAID)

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
            clientA?.Close();
            clientB?.Close();
            clientA = clientB = null;
            net = null;
            apiPerPhone = false;
            RoomsHooks.ResetForTests();
            foreach (Side s in new[] { sideA, sideB, sideC })
            {
                if (s == null)
                    continue;
                foreach (MatchSearch m in s.Made)
                    m.Stop();
                s.Http.AbortAll();
            }
            stackHttp?.AbortAll();
            sideA = sideB = sideC = null;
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
                sideC?.Online.CodeHeard(c, kind, code, from);
            };
            CodeRelay.ChallengeLeft += (c, matchRoom, name) =>
            {
                sideA.Online.ChallengeLeft(c, matchRoom, name);
                sideB.Online.ChallengeLeft(c, matchRoom, name);
            };
        }

        // one frame as the app runs it, on the machine's time: the relay and the phones' Clouds, each phone's ServerApi
        // and UnityHttp, then each lobby's search side (MatchmakeHooks.Step); the phones' matches; the test's own calls.
        // PAID: each phone's frame with its own ServerApi as the game's (the paid room's code asks Services for it: one
        // process, two phones)
        void Frame()
        {
            double now = frames.Elapsed.TotalSeconds;
            double dt = Math.Min(Math.Max(now - lastS, 0.001), 0.1);
            lastS = now;
            relay.Frame(dt);
            foreach (Side s in new[] { sideA, sideB, sideC })
            {
                if (s == null || s.P.Stopped)       // (Stopped: the app is away)
                    continue;
                if (apiPerPhone)
                    Services.Register(s.Api);
                s.Api.Process(dt);
                s.Http.Process(dt);
                s.Online.Process(dt);
            }
            clientA?.Frame(now * 1000.0);
            clientB?.Frame(now * 1000.0);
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

        // ------------------------------------------------------------------------------------- FREE ROOM

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator AFreeSoloRoomsStartSeatsBothPhonesInOneMatchAndNobodyReadsANotice() => FreeRoom(1);

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator AFreeDuoRoomsStartSeatsBothPhonesInOneMatchAndNobodyReadsANotice() => FreeRoom(2);

        // A's room of `size` with a password, B in it by its ID, A's START: both seated in one match, no notice
        IEnumerator FreeRoom(long size)
        {
            apiPerPhone = true;
            RoomsHooks.TicketStart = sideA.Online.TicketStart;     // (App/MatchmakeHooks.cs: THE ONE TICKET HOOK)
            string code = a.C.OpenRoom("4321", new GDict { { "rounds", 3L } }, "", size, false);
            yield return For(0.3);
            b.C.JoinRoom(code, "4321");
            yield return InTheRoom();
            Assert.That(SocialRooms.Start(a.C, sideA.Api), Is.EqualTo(""), "the host's START");
            yield return SeatedWithoutANotice();
            Assert.That(sideA.Seat.Mode, Is.EqualTo((int)MatchMode.Solo), "one player a side: a 1 VS 1");
            Dictionary<string, long> players = null;
            yield return RoomPlayers(sideA.Seat.Room, p => players = p);
            Assert.That(players.Keys, Is.EquivalentTo(new[] { a.Id, b.Id }), "the host's room holds the two accounts");
            Assert.That(players[a.Id], Is.Not.EqualTo(players[b.Id]));

            // the room's own rules, on the match card of the phone seated last (the player's: its host closes the room with its
            // own seat) and in the match itself; the player's side as the room's page had it
            Assert.That(GV.Int(Services.Get<GameState>().RoomRules.Get("rounds", 0L)), Is.EqualTo(3), "FIRST TO 3");
            Assert.That(GV.Int(b.C.RoomAgain.Get("team", -1L)), Is.EqualTo((long)sideB.Seat.Team));
            net = new NetFactory();
            clientA = Connect(sideA.Seat);
            clientB = Connect(sideB.Seat);
            yield return Until(() => clientA.View.HasRound && clientB.View.HasRound, () => "the match's first round", 60.0);
            Assert.That(clientA.View.Welcome.Rounds, Is.EqualTo(3));
            Assert.That(clientB.View.Welcome.Rounds, Is.EqualTo(3));
            clientB.Leave();
            clientA.Leave();
            sideA.Seated().Leave();
            sideB.Seated().Leave();
            yield return For(0.5);
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator OneOfThreeLeavesTheRoomAfterItsStart_TheOthersAreSeatedWithoutIt()
        {
            apiPerPhone = true;
            RoomsHooks.TicketStart = sideA.Online.TicketStart;     // (App/MatchmakeHooks.cs: THE ONE TICKET HOOK)
            MemRelay.Phone c = ChallengePhones.Third(relay, a, b);
            sideC = NewSide(c);
            string code = a.C.OpenRoom("4321", new GDict(), "", 2, false);
            yield return For(0.3);
            b.C.JoinRoom(code, "4321");
            yield return InTheRoom();
            c.C.JoinRoom(code, "4321");
            yield return Until(() => c.C.InRoom() && Members(a.C) == 3 && Members(b.C) == 3 && Members(c.C) == 3,
                () => "C in A's room too (members " + Members(a.C) + " / " + Members(b.C) + " / " + Members(c.C) + ")");
            b.Stopped = true;                                      // (away for a moment: the match waits for it)
            Assert.That(SocialRooms.Start(a.C, sideA.Api), Is.EqualTo(""), "the host's START");
            RoomTicket start = sideA.Online.Room;
            yield return Until(() => start.Present == 2, () => "C in the match server's room (" + Searching() + ")", RoomTicket.JOIN_S);
            c.C.LeaveJoin();
            yield return For(0.5);
            Assert.That(sideC.Online.RoomBusy(), Is.False, "C asks for its place no more");
            b.Stopped = false;
            yield return SeatedWithoutANotice();
            Assert.That(start.Waited, Is.LessThan(RoomTicket.JOIN_S - 1.0), "not the whole wait, for one who left");
            Dictionary<string, long> players = null;
            yield return RoomPlayers(sideA.Seat.Room, p => players = p);
            Assert.That(players.Keys, Is.EquivalentTo(new[] { a.Id, b.Id }), "the match server's room holds the two who stayed");
            Assert.That(sideC.Lobby.Loads, Is.Empty);
            Assert.That((sideC.Lobby.Find("NoticeText")?.text ?? "") + c.C.RoomNotice, Is.EqualTo(""), "C left by itself: nothing to say");
            sideA.Seated().Leave();
            sideB.Seated().Leave();
            yield return For(0.5);
        }

        IEnumerator InTheRoom()
        {
            yield return Until(() => b.C.JoinState == "in" && b.C.InRoom() && Members(a.C) == 2 && Members(b.C) == 2 && a.C.RoomStartWhy() == "",
                () => "B in A's room (B " + b.C.JoinState + ", members " + Members(a.C) + " / " + Members(b.C) + ")");
        }

        // after a room's START: both lobbies load the online match, one room, the two sides; neither phone ever says why a
        // match did not start or that the room is gone (its host closes it for the match: heard for some seconds after)
        IEnumerator SeatedWithoutANotice()
        {
            string said = "";
            void Listen(string phone, Side s)
            {
                string text = s.Lobby.Find("NoticeText")?.text ?? "";
                if (text.Length == 0)
                    text = s.P.C.RoomNotice ?? "";
                if (text.Length != 0 && said.Length == 0)
                    said = phone + ": " + text;
            }
            double until = frames.Elapsed.TotalSeconds + WaitS;
            while (sideA.Lobby.Loads.Count == 0 || sideB.Lobby.Loads.Count == 0)
            {
                Assert.That(frames.Elapsed.TotalSeconds, Is.LessThan(until), "both lobbies load the room's match (" + Searching() + ")");
                Assert.That(said, Is.EqualTo(""), "no notice while the match loads (" + Searching() + ")");
                yield return null;
                Frame();
                Listen("A", sideA);
                Listen("B", sideB);
            }
            double more = frames.Elapsed.TotalSeconds + 3.0;
            while (frames.Elapsed.TotalSeconds < more)
            {
                yield return null;
                Frame();
                Listen("A", sideA);
                Listen("B", sideB);
            }
            Assert.That(said, Is.EqualTo(""), "no notice once the room closed for its match");
            Assert.That(sideA.Lobby.Loads, Is.EqualTo(new[] { true }), "A loads one online match");
            Assert.That(sideB.Lobby.Loads, Is.EqualTo(new[] { true }), "and B");
            MatchSeat seatA = sideA.Seat, seatB = sideB.Seat;
            Assert.That(seatA, Is.Not.Null, "A's seat");
            Assert.That(seatB, Is.Not.Null, "B's seat");
            Assert.That(seatB.Room, Is.EqualTo(seatA.Room), "one room");
            Assert.That(new[] { seatA.Team, seatB.Team }, Is.EquivalentTo(new[] { 0, 1 }), "the two sides");
            Assert.That(a.C.InRoom() || b.C.InRoom(), Is.False, "the room is closed for its match (room_keep brings it back after)");
        }

        // ------------------------------------------------------------------------------------- PAID SOLO

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator APaidSoloRoomsStartSeatsBothPhonesInOneMatchAndNobodyReadsANotice()
        {
            yield return PaidRoomStarts(1);
            string tid = a.C.RoomTid;
            yield return SeatedWithoutANotice();
            Assert.That(sideA.Seat.Room, Does.StartWith("t-" + tid + "-"), "the challenge's referee room");
            yield return FoughtUntilBLeaves(sideA.Seat, sideB.Seat);    // (settled: neither account stays in a challenge)
        }

        // ------------------------------------------------------------------------------------- PAID

        /// The paid room's entry fee (one of wa-api's FEES) and the coins each phone is given first (on top of its
        /// account's start coins: Side.Start).
        const long Fee = 10;
        const long Given = 100;

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator APaidRoomTakesTheFeesAtJoinAndStart_AndTheRefereesResultPaysThePotToTheWinner()
        {
            yield return PaidRoomStarts(2);
            string tid = a.C.RoomTid;

            // B's ticket once the room's START reached it (FollowPaidStart); both seated in the challenge's referee room
            yield return SeatedWithoutANotice();
            MatchSeat seatA = sideA.Seat, seatB = sideB.Seat;
            Assert.That(seatA.Room, Does.StartWith("t-" + tid + "-"), "the challenge's referee room");
            Assert.That(seatB.Room, Is.EqualTo(seatA.Room));
            Assert.That(seatA.Mode, Is.EqualTo((int)MatchMode.Solo), "one player a side: a 1 VS 1");
            Assert.That(seatA.Team, Is.Not.EqualTo(seatB.Team));
            Assert.That(sideB.Api.PaidResult, Is.InstanceOf<RefereeResult>());
            Assert.That(sideA.Api.PaidMatchNow(), Is.True, "A's match is its challenge's (G1)");
            Assert.That(sideB.Api.PaidMatchNow(), Is.True, "and B's");

            yield return FoughtUntilBLeaves(seatA, seatB);
            yield return Me(sideA);
            yield return Me(sideB);
            Assert.That(sideA.Api.Coins, Is.EqualTo(sideA.Start + Given - Fee + 2 * Fee), "the winner: its fee and the other's");
            Assert.That(sideA.Api.WinCoins, Is.EqualTo(2 * Fee), "the prize is WINNING coins");
            Assert.That(sideB.Api.Coins, Is.EqualTo(sideB.Start + Given - Fee), "the loser: its fee gone");
            Assert.That(sideA.Api.Coins + sideB.Api.Coins, Is.EqualTo(sideA.Start + sideB.Start + 2 * Given), "no coin made or lost");

            // the results' line (RefereeResult: what the server settled, GET /v1/t/<tid>)
            var linesA = new List<string>();
            var linesB = new List<string>();
            sideA.Api.ReportResult(seatA.Team, false, linesA.Add);
            sideB.Api.ReportResult(seatA.Team, false, linesB.Add);
            yield return Until(() => linesA.Count > 1 && linesB.Count > 1,
                () => "the results' lines (A " + string.Join(" | ", linesA) + "; B " + string.Join(" | ", linesB) + ")");
            Assert.That(linesA[0], Is.EqualTo(ServerApi.WAITING_LINE));
            Assert.That(linesA[linesA.Count - 1], Is.EqualTo(GStr.Format(ServerApi.WON_FMT, 2 * Fee)), "A's prize");
            Assert.That(linesB[linesB.Count - 1], Is.EqualTo("ENTRY LOST"), "B's fee");

            // TRANSACTIONS (GET /v1/tx): the coins given, the fee, the prize; each balance its moves' sum
            bool txA = false, txB = false;
            sideA.Api.FetchTx((ok, _) => txA = ok);
            sideB.Api.FetchTx((ok, _) => txB = ok);
            yield return Until(() => txA && txB, () => "GET /v1/tx answers");
            Assert.That(Moves(sideA.Api.Tx, out long sumA), Is.EquivalentTo(Rows(sideA, "buy " + N(Given), "fee " + N(-Fee), "prize " + N(2 * Fee))));
            Assert.That(Moves(sideB.Api.Tx, out long sumB), Is.EquivalentTo(Rows(sideB, "buy " + N(Given), "fee " + N(-Fee))));
            Assert.That(sumA, Is.EqualTo(sideA.Api.Coins));
            Assert.That(sumB, Is.EqualTo(sideB.Api.Coins));
        }

        // the paid match: both READY, its first fight, then B leaves: A's win by forfeit, which the host's report settles
        IEnumerator FoughtUntilBLeaves(MatchSeat seatA, MatchSeat seatB)
        {
            clientA = Connect(seatA);
            clientB = Connect(seatB);
            yield return Until(() => clientA.View.HasRound && clientA.View.Phase == MatchPhase.Fight,
                () => "the first fight (A " + clientA.View.Phase + ", B " + clientB.View.Phase + ")", 60.0);
            clientB.Leave();
            yield return Until(() => clientA.View.HasEnded, () => "the room's RESULT once B left");
            Assert.That(clientA.View.End.Reason, Is.EqualTo(ResultReason.OtherSideLeft));
            Assert.That(clientA.View.End.Won, Is.True);

            // the host's report settles the challenge at once: the pot to the winner (wa-api's HOUSE_CUT 0)
            GDict row = null;
            double reportBy = frames.Elapsed.TotalSeconds + WaitS;
            while (row == null)
            {
                Assert.That(frames.Elapsed.TotalSeconds, Is.LessThan(reportBy), "the host reports the room to wa-api");
                Call rep = Ask("GET", "/local/report");
                yield return Until(() => rep.Done, () => "GET /local/report answers");
                row = ReportOf(Parse(rep, "/local/report"), seatA.Room);
                if (row == null)
                    yield return For(0.5);
            }
            Assert.That(GV.Int(row.Get("reason", -1L)), Is.EqualTo((long)ResultReason.OtherSideLeft), "RESULT_REASON.LEFT");
            Assert.That(GV.Int(row.Get("winner", -1L)), Is.EqualTo((long)seatA.Team), "A's side won");
        }

        // a PAID CUSTOM ROOM of `size` made by A, B in it with its fee paid, and A's START, as the room screens drive them
        IEnumerator PaidRoomStarts(long size)
        {
            apiPerPhone = true;
            net = new NetFactory();
            RoomsHooks.TicketStart = sideA.Online.TicketStart;     // (App/MatchmakeHooks.cs: THE ONE TICKET HOOK)
            yield return GiveCoins(sideA, Given);
            yield return GiveCoins(sideB, Given);

            // A's CREATE ROOM with a fee (RoomsFlow.CreatePaid): the room's ID drawn, the challenge made with it, then the
            // room opened with that ID carrying the challenge's tid
            string code = a.C.ReserveRoomCode();
            ServerReply made = null;
            sideA.Api.CreateChallenge(new GDict
            {
                { "code", code }, { "name", "E2E PAID" }, { "size", size }, { "fee", Fee }, { "rules", "" }, { "public", true }, { "pw", false },
            }, r =>
            {
                made = r;
                if (!r.Ok)
                    return;
                a.C.OpenRoom("", new GDict(), code, size, true);
                a.C.RoomTid = GV.Str(sideA.Api.Paid.Get("tid", ""));
            });
            yield return Until(() => made != null, () => "POST /v1/t/create answers");
            Assert.That(made.Ok, Is.True, "the paid room made: " + made.Err);
            string tid = a.C.RoomTid;
            Assert.That(tid, Is.Not.Empty, "the room carries the challenge's tid");
            Assert.That(sideA.Api.Coins, Is.EqualTo(sideA.Start + Given), "the host's fee is taken at START, not at CREATE");

            // B's JOIN: the ENTRY FEE first (RoomsFlow.PayEntry: POST /v1/t/<tid>/join), then the room joined by its ID
            ServerReply paid = null;
            sideB.Api.JoinChallenge(new GDict
            {
                { "tid", tid }, { "fee", Fee }, { "code", code }, { "host", a.Id }, { "size", size }, { "name", "E2E PAID" },
            }, r =>
            {
                paid = r;
                if (r.Ok)
                    b.C.JoinRoom(code, "");
            });
            yield return Until(() => paid != null, () => "POST /v1/t/<tid>/join answers");
            Assert.That(paid.Ok, Is.True, "B's entry fee: " + paid.Err);
            Assert.That(sideB.Api.Coins, Is.EqualTo(sideB.Start + Given - Fee), "B's fee is taken at JOIN");
            yield return Until(() => b.C.JoinState == "in" && b.C.InRoom() && Members(a.C) == 2 && Members(b.C) == 2,
                () => "B in A's room (B " + b.C.JoinState + ", members " + Members(a.C) + " / " + Members(b.C) + ")");
            Assert.That(TeamOf(a.C, b.Id), Is.EqualTo(1L), "B on the other side");

            // A's START (RoomsFlow.Start): the seated players to the server first (start_challenge: the host's fee, the pot),
            // then the room's START (SocialRooms.Start: the paid room's ticket, RoomsHooks.StartMatch's referee, "gstart")
            List<object> roster = ServerApi.RosterFrom((List<object>)a.C.Group["members"], size);
            ServerReply started = null;
            sideA.Api.StartChallenge(roster, r => started = r);
            yield return Until(() => started != null, () => "POST /v1/t/<tid>/start answers");
            Assert.That(started.Ok, Is.True, "the server took the roster: " + started.Err);
            Assert.That(GV.Int(started.Data.Get("pot", 0L)), Is.EqualTo(2 * Fee), "the pot");
            Assert.That(sideA.Api.Coins, Is.EqualTo(sideA.Start + Given - Fee), "the host's fee is taken at START");
            Assert.That(SocialRooms.Start(a.C, sideA.Api), Is.EqualTo(""), "the room's START");
            Assert.That(sideA.Api.PaidResult, Is.InstanceOf<RefereeResult>(), "the match server decides: no phone votes");
        }

        static int Members(Cloud c) => c.Group.Get("members") is List<object> m ? m.Count : 0;

        static long TeamOf(Cloud c, string id)
        {
            if (c.Group.Get("members") is List<object> m)
            {
                foreach (object o in m)
                {
                    if (o is GDict d && GV.Str(d.Get("id", "")) == id)
                        return GV.Int(d.Get("team", -1L));
                }
            }
            return -1;
        }

        // the phone's account (its first signed ask: the hello), given `coins` as a paid coin order leaves them (POST
        // /local/coins), read back as the game reads it (GET /v1/me)
        IEnumerator GiveCoins(Side s, long coins)
        {
            yield return Me(s);
            s.Start = s.Api.Coins;
            Assert.That(s.Start, Is.GreaterThanOrEqualTo(0), "a new account's coins");
            Call c = Ask("POST", "/local/coins", GodotJson.Stringify(new GDict { { "account", s.P.Id }, { "coins", coins } }));
            yield return Until(() => c.Done, () => "POST /local/coins answers");
            Parse(c, "/local/coins");
            yield return Me(s);
            Assert.That(s.Api.Coins, Is.EqualTo(s.Start + coins), "the coins as the game reads them");
        }

        // a side's ledger rows as Moves gives them: its start coins' row (when its account got any), then `rows`
        static List<string> Rows(Side s, params string[] rows)
        {
            var all = new List<string>();
            if (s.Start > 0)
                all.Add("start " + N(s.Start));
            all.AddRange(rows);
            return all;
        }

        IEnumerator Me(Side s)
        {
            ServerReply me = null;
            s.Api.FetchMe(r => me = r);
            yield return Until(() => me != null, () => "GET /v1/me answers");
            Assert.That(me.Ok, Is.True, "GET /v1/me: " + me.Err);
        }

        // the game's MatchClient on a seat, READY at once
        MatchClient Connect(MatchSeat seat)
        {
            var c = new MatchClient(net) { AllowLocalWs = true };
            Assert.That(c.Begin(seat.Url, seat.Ticket, frames.Elapsed.TotalMilliseconds), Is.EqualTo(MatchConnect.Ok), "the seat's socket");
            c.Ready(true);
            return c;
        }

        // GET /local/report's row of `room` (null: not reported yet)
        static GDict ReportOf(GDict report, string room)
        {
            if (report.Get("results") is List<object> rows)
            {
                foreach (object o in rows)
                {
                    if (o is GDict r && GV.Str(r.Get("room", "")) == room)
                        return r;
                }
            }
            return null;
        }

        // TRANSACTIONS' ledger rows as "kind d", and their sum
        static List<string> Moves(List<object> tx, out long sum)
        {
            var moves = new List<string>();
            sum = 0;
            foreach (object o in tx)
            {
                if (!(o is GDict r))
                    continue;
                long d = GV.Int(r.Get("d", 0L));
                moves.Add(GV.Str(r.Get("kind", "")) + " " + N(d));
                sum += d;
            }
            return moves;
        }

        static string N(long n) => n.ToString(CultureInfo.InvariantCulture);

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
