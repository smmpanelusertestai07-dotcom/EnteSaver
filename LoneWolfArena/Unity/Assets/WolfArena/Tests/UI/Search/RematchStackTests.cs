// rematch lane, tests only: Assets/WolfArena/Tests/UI/Search/RematchStackTests.cs (EditMode, WolfArena.UI.Tests).
// THE REMATCH on THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs: the real wa-api and the real match host on this
// machine): two phones in one process, each a whole Cloud on the relay in memory with its own key (its account on the
// stack), its own searches through the game's ServerApi and UnityHttp and its own match (OnlineMatch on the seat, the
// game's sockets), its results as RematchPhone wires them:
//   the first match   A challenges B from the lobby, both are seated in one room and play it to its end: five rounds, the
//                     other side put down in each (POST /local/hurt), the room's own RESULT
//   REMATCH           A asks, B reads "LEADA WANTS A REMATCH" and taps too: the old room left (LEAVE, {leave: true}), one
//                     challenge goes out, the other phone takes it by itself, both ask wa-api for the challenge's room
//   later             the results read for longer than the match server keeps the room (it closes both sockets 10 s after
//                     its RESULT): REMATCH as before, here asked for by B
//   the same two      seated in one NEW room of the host on the two sides, its match begins with both, and they hear each other
//                     in its own talk room
// Ignored when nothing listens on the stack's port (the stack runs beside the run, never inside it):
//   LW_MOCK_S=1800 node Goldens/Match/local_match.mjs 47897 0
//   LW_SERVER_URL=http://127.0.0.1:47897 uwrun test <worktree> editmode WolfArena.UI.Tests.RematchStackTests
// Nothing here talks to anything but 127.0.0.1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Match;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Tests
{
    public class RematchStackTests
    {
        /// The longest wait of one step (a seat, the code over the relay, a round's PREP and BREAK).
        const double WaitS = 40.0;
        const string Local = "http://127.0.0.1:";

        /// One phone: its results and search side (RematchPhone), its ServerApi on its own UnityHttp, the lobby it began in and
        /// every search it made (newest last).
        sealed class Side
        {
            public RematchPhone Phone;
            public UnityHttp Http;
            public ServerApi Api;
            public LobbyOnline Online;
            public readonly FakeLobby Lobby = new FakeLobby();
            public readonly List<MatchSearch> Made = new List<MatchSearch>();
            public GameObject Scene;

            public MatchSeat Seat => Phone.Match.Search.Seat;
            public MatchClient Client => Phone.Match != null && Phone.Match.Session != null ? Phone.Match.Session.Client : null;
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

        MemRelay relay;
        MemRelay.Phone pa, pb;
        Side a, b;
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
                Assert.Ignore("no local match stack: start it beside the run (node Goldens/Match/local_match.mjs 47897 0) and give "
                    + "the run LW_SERVER_URL=http://127.0.0.1:47897");
            api = Local + port.ToString(CultureInfo.InvariantCulture);
            Assert.That(ServerConfig.IsTestServer(ServerApi.BaseUrl()), Is.True, "the stack is a test server");
            Services.Reset();
            Searches.ResetForTests();
            RoomTickets.ResetForTests();
            RematchRelay.ResetForTests();
            ChallengePhones.Fresh();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<ILog>(new FakeLog());
            Services.Register<IPlatform>(new FakePlatform { RefreshRate = 60f });
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            ResultsScreen.HeroFactory = () => null;
            (relay, pa, pb) = ChallengePhones.TwoPhones();
            Services.Register<IClock>(relay.Clock);
            a = NewSide(pa, 0);
            b = NewSide(pb, 1);
            relay.Turn = p => (p == pa ? a : b).Phone.Use();
            stackHttp = new UnityHttp();
            Hear();
            lastS = frames.Elapsed.TotalSeconds;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Side s in new[] { a, b })
            {
                if (s == null)
                    continue;
                s.Client?.Close();
                foreach (MatchSearch m in s.Made)
                    m.Stop();
                s.Http.AbortAll();
                if (s.Scene != null)
                    Object.DestroyImmediate(s.Scene);
                s.Phone.Dispose();
            }
            stackHttp?.AbortAll();
            a = b = null;
            RematchRelay.ResetForTests();
            ChallengePhones.Forget();
            RoomTickets.ResetForTests();
            Searches.ResetForTests();
            ResultsScreen.HeroFactory = () => new CapsuleHeroView();
            Services.Reset();
            fonts?.Dispose();
            fonts = null;
        }

        // `slot`: the seat it gets (the challenger's side is team 0)
        Side NewSide(MemRelay.Phone p, int slot)
        {
            var s = new Side { Http = new UnityHttp() };
            s.Api = new ServerApi(s.Http, new RealClock(), p.Files, null, p.Log) { Cloud = p.C };
            s.Online = new LobbyOnline(() =>
            {
                var m = new MatchSearch(s.Api);
                s.Made.Add(m);
                return m;
            }, () => p.C);
            s.Online.Attach(s.Lobby);
            s.Phone = new RematchPhone(p, s.Online, slot, fonts);
            return s;
        }

        // the Cloud's CodeRelay events to both phones' search sides (App/MatchmakeHooks.cs: the app's one side)
        void Hear()
        {
            CodeRelay.ChallengeTaken += (c, id, name) =>
            {
                a.Online.ChallengeTaken(c, id, name);
                b.Online.ChallengeTaken(c, id, name);
            };
            CodeRelay.CodeHeard += (c, kind, code, from) =>
            {
                a.Online.CodeHeard(c, kind, code, from);
                b.Online.CodeHeard(c, kind, code, from);
            };
            CodeRelay.ChallengeLeft += (c, matchRoom, name) =>
            {
                a.Online.ChallengeLeft(c, matchRoom, name);
                b.Online.ChallengeLeft(c, matchRoom, name);
            };
        }

        // one frame as the app runs it, on the machine's time: the relay and the phones' Clouds, then each phone's calls, its
        // match and its results; the test's own calls
        void Frame()
        {
            double now = frames.Elapsed.TotalSeconds;
            double dt = Math.Min(Math.Max(now - lastS, 0.001), 0.1);
            lastS = now;
            relay.Frame(dt);
            foreach (Side s in new[] { a, b })
            {
                s.Phone.Use();
                s.Api.Process(dt);
                s.Http.Process(dt);
                s.Client?.Frame(now * 1000.0);
                if (s.Phone.Match != null)
                    s.Phone.Match.Step(dt);
                s.Phone.Frame(dt);
            }
            stackHttp.Process(dt);
        }

        IEnumerator Until(Func<bool> done, Func<string> what, double seconds = WaitS)
        {
            double until = frames.Elapsed.TotalSeconds + seconds;
            while (!done())
            {
                Assert.That(frames.Elapsed.TotalSeconds, Is.LessThan(until), what() + " (" + How() + ")");
                yield return null;
                Frame();
            }
        }

        string How() => "A " + How(a) + "; B " + How(b);

        static string How(Side s)
        {
            MatchSearch m = s.Made.Count > 0 ? s.Made[s.Made.Count - 1] : null;
            ResultsScreen r = s.Phone.Screen;
            return (m != null ? "search " + m.State + " '" + m.Err + "'" : "no search") + (s.Phone.Match != null ? ", match " + s.Phone.Match.State : "")
                + (r != null ? ", '" + s.Phone.Caption + "' '" + s.Phone.Status + "'" : "");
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

        // a call of the test's own to the stack (/local/...): its answer
        IEnumerator Ask(string method, string path, string json, Action<GDict> told)
        {
            HttpResp got = null;
            var req = new HttpReq { Method = method, Url = api + path, Body = json, TimeoutS = WaitS };
            if (method == "POST")
                req.Headers = new[] { "Content-Type: application/json" };
            stackHttp.Send(req, resp => got = resp);
            yield return Until(() => got != null, () => method + " " + path + " answers");
            string text = got.Body != null ? Encoding.UTF8.GetString(got.Body) : "";
            Assert.That(got.Code, Is.EqualTo(200), path + ": " + text);
            var data = GodotJson.ParseString(text) as GDict;
            Assert.That(data, Is.Not.Null, path + ": " + text);
            told(data);
        }

        // GET /local/room's players of `room`: account -> {team, left}
        IEnumerator RoomPlayers(string room, Action<Dictionary<string, GDict>> got)
        {
            GDict data = null;
            yield return Ask("GET", "/local/room?id=" + room, "", d => data = d);
            var players = new Dictionary<string, GDict>(StringComparer.Ordinal);
            Assert.That(data.Get("players"), Is.InstanceOf<List<object>>());
            foreach (object o in (List<object>)data.Get("players"))
            {
                if (o is GDict p)
                    players[GV.Str(p.Get("account", ""))] = p;
            }
            got(players);
        }

        // the match scene on the seat `search` found (TeamArenaNetEntry: OnlineMatch.BeginSeated, READY), its session on the
        // test's clock
        void Play(Side s, MatchSearch search, INetFactory net)
        {
            s.Phone.Use();
            if (s.Scene != null)
                Object.DestroyImmediate(s.Scene);
            s.Scene = new GameObject("The match of a phone (test)");
            s.Scene.AddComponent<MatchSession>().Clock = () => frames.Elapsed.TotalMilliseconds;
            s.Phone.Match = s.Scene.AddComponent<OnlineMatch>();
            Assert.That(s.Phone.Match.BeginSeated(search, net, true), Is.True, "the seat played");
            s.Phone.View = s.Client.View;
        }

        // both in the match's room, its first round on, and each heard by the other on its seat in the match's talk room
        IEnumerator BothIn(string room)
        {
            yield return Until(() => a.Phone.View.HasRound && b.Phone.View.HasRound && a.Phone.View.RosterCount == 2 && b.Phone.View.RosterCount == 2,
                () => "the room's match begins with both");
            a.Phone.EnterTalk(room);
            b.Phone.EnterTalk(room);
            yield return Until(() => pa.C.MatchTalkIdOf(b.Phone.View.Slot) == pb.Id && pb.C.MatchTalkIdOf(a.Phone.View.Slot) == pa.Id,
                () => "each hears the other on its seat");
        }

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator TwoPhonesPlayAMatch_BothWantTheRematch_AndTheSameTwoMeetInANewRoom([Values(false, true)] bool later)
        {
            var net = new NetFactory();
            // the first match: A's challenge from the lobby, taken by B (LobbyTwoPhonesStackTests' DUEL)
            ChallengePhones.Challenge(relay, pa, pb);
            yield return For(0.5);
            b.Phone.Use();
            pb.C.Answer(true);
            yield return Until(() => a.Lobby.Loads.Count > 0 && b.Lobby.Loads.Count > 0, () => "both lobbies load the online match");
            MatchSearch firstA = a.Made[a.Made.Count - 1], firstB = b.Made[b.Made.Count - 1];
            string room = firstA.Seat.Room;
            Assert.That(firstB.Seat.Room, Is.EqualTo(room), "one room");
            Assert.That(firstA.Seat.Team, Is.EqualTo(0), "the challenger's side");
            a.Online.LobbyGone();                          // (the lobby's scene goes)
            b.Online.LobbyGone();
            Play(a, firstA, net);
            Play(b, firstB, net);
            yield return BothIn(room);

            // its five rounds: B put down in each
            for (int round = 1; round <= 5; round++)
            {
                int now = round;
                yield return Until(() => a.Phone.View.Phase == MatchPhase.Fight && a.Phone.View.Round.Round == now, () => "round " + now + "'s fight");
                GDict hurt = null;
                yield return Ask("POST", "/local/hurt", GodotJson.Stringify(new GDict
                {
                    { "room", room }, { "slot", (long)b.Phone.View.Slot }, { "damage", 1000L }, { "by", (long)a.Phone.View.Slot },
                }), d => hurt = d);
                Assert.That(hurt.Get("alive"), Is.EqualTo(false));
            }
            yield return Until(() => a.Phone.View.HasEnded && b.Phone.View.HasEnded, () => "the room's RESULT");
            Assert.That(a.Phone.View.End.Reason, Is.EqualTo(ResultReason.RoundsWon));
            Assert.That(a.Phone.View.End.Won, Is.True);
            Assert.That(b.Phone.View.End.Won, Is.False);

            // the results: REMATCH in PLAY AGAIN's place on both
            a.Phone.ShowResults("JOINB");
            b.Phone.ShowResults("LEADA");
            Assert.That(a.Phone.Button, Is.Not.Null, "REMATCH");
            Assert.That(b.Phone.Button, Is.Not.Null);
            Assert.That(a.Phone.Screen.PlayAgainButton, Is.Null);
            yield return For(1.0);
            Side first = later ? b : a, second = later ? a : b;
            if (later)
                yield return Until(() => a.Phone.Match.State == OnlineMatchState.Over && b.Phone.Match.State == OnlineMatchState.Over,
                    () => "the match server closes the room");
            first.Phone.Use();
            first.Phone.Button.EmitPressed();
            yield return Until(() => second.Phone.Status == first.Phone.Name + " WANTS A REMATCH", () => "the other one reads it");
            Assert.That(second.Phone.Caption, Is.EqualTo("REMATCH"), "(ACCEPT is a challenge's that came already)");
            Assert.That(first.Phone.Status, Is.EqualTo("REMATCH ASKED: WAITING FOR " + second.Phone.Name));
            Assert.That(a.Made.Count + b.Made.Count, Is.EqualTo(2), "nothing asked of the match server before both want it");
            second.Phone.Use();
            second.Phone.Button.EmitPressed();
            yield return Until(() => a.Phone.Starts > 0 && b.Phone.Starts > 0, () => "both load the rematch's match");
            Assert.That(a.Phone.Starts, Is.EqualTo(1));
            Assert.That(b.Phone.Starts, Is.EqualTo(1));
            Assert.That(a.Made, Has.Count.EqualTo(2), "one new ticket each");
            Assert.That(b.Made, Has.Count.EqualTo(2));
            Assert.That(a.Phone.Rematch.SessionLeft && b.Phone.Rematch.SessionLeft, Is.True, "the old room left for good on both");

            // the same two again, in a new room, on the two sides
            MatchSearch againA = a.Phone.Took, againB = b.Phone.Took;
            Assert.That(againA, Is.SameAs(a.Made[1]), "the seat its match scene plays");
            Assert.That(againB, Is.SameAs(b.Made[1]));
            Assert.That(againA.Seat.Room, Is.Not.EqualTo(room), "a new room");
            Assert.That(againB.Seat.Room, Is.EqualTo(againA.Seat.Room), "one room");
            Assert.That(againA.Seat.Mode, Is.EqualTo((int)MatchMode.Solo), "a 1 VS 1");
            Assert.That(new[] { againA.Seat.Team, againB.Seat.Team }, Is.EquivalentTo(new[] { 0, 1 }), "the two sides");
            Dictionary<string, GDict> players = null;
            yield return RoomPlayers(againA.Seat.Room, p => players = p);
            Assert.That(players.Keys, Is.EquivalentTo(new[] { pa.Id, pb.Id }), "the host's room holds the two accounts");
            Play(a, againA, net);
            Play(b, againB, net);
            yield return BothIn(againA.Seat.Room);
            Assert.That(a.Phone.View.HasEnded, Is.False);
            Assert.That(pa.C.InSession && pb.C.InSession, Is.True, "the new match's talk");

            a.Phone.Match.Leave();
            b.Phone.Match.Leave();
            yield return For(0.5);
        }
    }
}
