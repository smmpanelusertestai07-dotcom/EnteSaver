// online lane, tests only: Assets/WolfArena/Tests/App/TeamArenaNetSceneTests.cs (PlayMode, WolfArena.App.Tests).
// An online DUO end to end, from the app's scene flow to the match server and back out, on THE LOCAL MATCH STACK
// (Goldens/Match/local_match.mjs: the real wa-api and the real match host on this machine): game.gd's team_match
// online (size 2) sends the scene flow to the TeamArenaNet scene; its entry (TeamArenaNetEntry) builds the map and the
// OnlineMatch, whose search asks wa-api for a seat through the game's own ServerApi and UnityHttp (WA1 signed with a
// phone key made for the run; the account made by ServerApi's own hello), and plays it with MatchSession on the game's
// own sockets (NetFactory: UnityWebSocketPeer). Three more phones of the stack (POST /local/seats) take the room's other
// seats and play it with the engine-free MatchClient on the game's sockets too. The match starts (all four here and
// READY), the player's stick moves its fighter on the room (YOUR STATE), its teammate is drawn (the room always sends
// teammates), then the player leaves (LEAVE, then the socket closes here: MatchSocket.Leave; the room ends the slot,
// its report says left), the others too, and the room counted none of the player's ticks impossible, twice, early or
// dropped, and the host reported no action (no ban, no kick for cheating).
// A Unity slot mirrors only the project, not the server's code beside it, so the stack runs beside the test run, on the
// api port this test looks for (the match host on a port the system picks: wa-api's seats name it), from the worktree's
// LoneWolfArena/Unity folder (it stops when its stdin closes):
//   node Goldens/Match/local_match.mjs 47850 0
// Ignored when nothing listens on 127.0.0.1:47850. Nothing here talks to anything but 127.0.0.1 (LW_SERVER_URL, set for
// the test only, points ServerApi there: a test server, ServerConfig.MaySend). A run whose own LW_SERVER_URL names a stack
// on this machine (http://127.0.0.1:<port>) looks for that port instead (LocalMatchStack, sp-net: a lane's own port).
//
// THE MACHINE. The match runs by the clock, in this process's frames and in the stack's process. One of them held up for more
// than 6 ticks makes the room skip ticks of its own (room.js CATCH_UP): those the phone sent for them come early, and some
// twice as the phone goes back for them, though the phone did nothing wrong. So the test measures how long the match was held
// up (Watch), and no more of the player's ticks may be early, or twice, than the hold-ups lasted: none at all on a machine that
// keeps up. A tick counted impossible and one dropped have no such excuse. The limits count a frame as 0.1 s at the most
// (Time.time), so they only end a test that hangs, and the stick is held until the room moved the fighter.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Game.Online;
using WolfArena.Net;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class TeamArenaNetSceneTests
    {
        static int ApiPort => LocalMatchStack.Port;
        static string Api => LocalMatchStack.Api;
        const float WaitS = 30f;

        /// The room makes up for this much of a hold-up at once and skips the rest of it (6 ticks: room.js CATCH_UP).
        const double SkipMs = 6000.0 / MatchProtocol.TickHz;
        /// The room's answer takes three frames at the most when nothing is held up: asked in one, read in the second after it.
        const double AnswerMs = 3000.0 / 60;

        string urlBefore;
        int frameRateBefore;
        int collidersBefore;
        string folder;
        readonly List<MatchClient> others = new List<MatchClient>();
        string watched;                 // the room, while the match is watched (THE MACHINE)
        Call watching;                  // the call to it that is out,
        double askedAt, heldMs;         // since when, and how long the match was held up so far

        /// A phone's key made for the run (cloud.gd's identity: an RSA-2048 key, the id the first 32 hex of the SHA-256
        /// of its public PEM), signing as Cloud.sign_text does.
        sealed class RunKey : ICloudLink
        {
            readonly CryptoKey key;
            readonly string pem;

            public RunKey()
            {
                key = GCrypto.GenerateRsa(2048);
                pem = key.SaveToString(true);
                MyId = GStr.Left(GStr.Sha256Text(pem), 32);
            }

            public string MyId { get; }
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => pem;
            public string SignText(string text) => GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(text), key));
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        [SetUp]
        public void Remember()
        {
            urlBefore = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            frameRateBefore = Application.targetFrameRate;
            collidersBefore = Colliders();
            watched = null;
            watching = null;
            heldMs = 0;
        }

        static int Colliders() => Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;

        /// The match's scene goes with the test (its entry, the map it built and every collider of the map), before the
        /// services do, so that nothing in it asks for them afterwards. The classes after this one in the same Editor find
        /// an empty scene, not a map their own rays and fighters meet.
        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            foreach (MatchClient c in others)
                c.Close();
            others.Clear();
            foreach (TeamArenaNetEntry e in Object.FindObjectsByType<TeamArenaNetEntry>(FindObjectsSortMode.None))
            {
                if (e.Match != null)
                    e.Match.Quit();
            }
            yield return null;
            Scene was = SceneManager.GetActiveScene();
            if (was.IsValid() && was.isLoaded && was.name == SceneNames.TeamArenaNet)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("TeamArenaNetSceneTests.Empty "
                    + Time.frameCount.ToString(CultureInfo.InvariantCulture)));
                yield return SceneManager.UnloadSceneAsync(was);
            }
            Services.Reset();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlBefore);
            Application.targetFrameRate = frameRateBefore;
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
            Assert.That(Object.FindAnyObjectByType<TeamArenaNetEntry>(), Is.Null, "the match's entry is gone with its scene");
            Assert.That(Colliders(), Is.LessThanOrEqualTo(collidersBefore), "no collider of the match's map is left for the next class");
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

        static double NowMs() => Time.realtimeSinceStartupAsDouble * 1000.0;

        /// A call to the stack (through the game's UnityHttp, pumped with the frames: Pump), and its answer once it came.
        sealed class Call
        {
            public bool Done;
            public HttpResp Resp;
            public string Text => Resp != null && Resp.Body != null ? Encoding.UTF8.GetString(Resp.Body) : "";
        }

        static Call Ask(UnityHttp http, string method, string path, string json = "")
        {
            var call = new Call();
            var req = new HttpReq { Method = method, Url = Api + path, Body = json, TimeoutS = WaitS };
            if (method == "POST")
                req.Headers = new[] { "Content-Type: application/json" };
            http.Send(req, resp =>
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
            var data = GodotJson.ParseString(call.Text) as GDict;
            Assert.That(data, Is.Not.Null, what + ": " + call.Text);
            return data;
        }

        // the frame's work the app's Pump does (ServerApi's Process, then UnityHttp's), and the other phones' frames
        void Pump(ServerApi api, UnityHttp http)
        {
            api.Process(Time.unscaledDeltaTime);
            http.Process(Time.unscaledDeltaTime);
            double now = NowMs();
            foreach (MatchClient c in others)
                c.Frame(now);
            Watch(http);
        }

        /// The room is asked again as soon as its answer is there: a hold-up of the stack's process (the loop that answers is
        /// the one that runs the room) and one of this process's frames both make the answer that is out come late.
        void Watch(UnityHttp http)
        {
            if (watched == null || (watching != null && !watching.Done))
                return;
            double now = NowMs();
            if (watching != null && now - askedAt > SkipMs)
                heldMs += now - askedAt + AnswerMs;         // (and until the phone has heard of it)
            watching = Ask(http, "GET", "/local/room?id=" + watched);
            askedAt = now;
        }

        [UnityTest]
        public IEnumerator AnOnlineDuoFromTheSceneFlowJoinsPlaysAndLeavesOnTheLocalMatchServer()
        {
            if (!Listening(ApiPort))
                Assert.Ignore("nothing listens on 127.0.0.1:" + ApiPort + ": start the local match stack beside the run "
                    + "(node Goldens/Match/local_match.mjs " + ApiPort.ToString(CultureInfo.InvariantCulture) + " 0)");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", Api);
            Assert.That(ServerConfig.IsTestServer(ServerApi.BaseUrl()), Is.True);
            Application.targetFrameRate = 60;

            // the app's services as RegisterPlatform, RegisterData, RegisterServer and RegisterNet make them; the phone's
            // key made for the run
            folder = PlatformTestKit.NewFolder();
            var log = new Log();
            var http = new UnityHttp();
            var key = new RunKey();
            var api = new ServerApi(http, new Clock(), new FileStore(folder, log), null, log) { Cloud = key };
            var net = new NetFactory();
            Services.Reset();
            Services.Register<IHttp>(http);
            Services.Register(api);
            Services.Register<IServerLink>(api);
            Services.Register<INetFactory>(net);
            // (its settings and profile loaded: the PREP's end saves the gun picked, and without them it threw there)
            var game = new GameState(new FileStore(folder, log), new Clock(), null, log);
            game.LoadAll();
            Services.Register(game);

            Assert.That(SceneEntry.EntryFor(SceneNames.TeamArenaNet), Is.EqualTo(typeof(TeamArenaNetEntry)), "the scene's entry");
            // the lobby's way in: team_match online for teams of 2, then the app's scene flow (no ISceneFlow registered:
            // the scene stays once the match is over)
            OnlineMatch.Open(game, new SceneFlow(), 2);
            Assert.That(GameScenes.ArenaScene(game.TeamMatch), Is.EqualTo(SceneNames.TeamArenaNet), "game.gd arena_scene: an online team match");
            TeamArenaNetEntry entry = null;
            float until = Time.time + WaitS;
            while (entry == null || entry.Match == null)
            {
                entry = Object.FindAnyObjectByType<TeamArenaNetEntry>();
                Assert.That(Time.time, Is.LessThan(until), "TeamArenaNetEntry begins the online match");
                yield return null;
            }
            OnlineMatch match = entry.Match;
            Assert.That(match.Mode, Is.EqualTo((int)MatchMode.Duo), "team_match size 2: a DUO");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Searching));
            // the cover (OnlineCurtain; without the app's fonts nothing is drawn of it here), each of its changes from now on: the
            // player's own join may be over before the other phones have their seats
            var curtain = match.GetComponent<OnlineCurtain>();
            Assert.That(curtain, Is.Not.Null, "the cover over the join");
            Assert.That(curtain.Now, Is.EqualTo(OnlineCover.Search), "the scene's own search is covered: MATCHING...");
            var bodies = match.GetComponent<OnlineFighters>();
            var covers = new List<OnlineCover>();
            bool standing = false;
            Action<OnlineCover> draw = curtain.Show;
            curtain.Show = cover =>
            {
                covers.Add(cover);
                standing = match.Session.Client.Own.Has && bodies.OwnReady;
                draw?.Invoke(cover);
            };

            // the seats: the player's through its search; once it waits in the queue, the stack's three phones ask for
            // the room's other seats (wa-api's matchmaker makes the DUO room of the four)
            until = Time.time + WaitS;
            while (match.State == OnlineMatchState.Searching && match.Search.Lobby.IsEmpty())
            {
                Pump(api, http);
                Assert.That(match.State, Is.Not.EqualTo(OnlineMatchState.Failed), "the search: " + match.Err);
                Assert.That(Time.time, Is.LessThan(until), "the search's first answer (" + match.Search.State + ", "
                    + match.Search.Asks + " asks, err '" + match.Search.Err + "')");
                yield return null;
            }
            Call seatsAsked = Ask(http, "POST", "/local/seats", "{\"mode\":2,\"n\":3}");
            until = Time.time + WaitS;
            while (!seatsAsked.Done || match.State == OnlineMatchState.Searching)
            {
                Pump(api, http);
                Assert.That(match.State, Is.Not.EqualTo(OnlineMatchState.Failed), "the search: " + match.Err);
                Assert.That(!seatsAsked.Done || seatsAsked.Text.Contains("\"seats\""), Is.True, "/local/seats: " + seatsAsked.Text);
                Assert.That(Time.time, Is.LessThan(until), "a seat within " + WaitS + " s (search " + match.Search.State + ", "
                    + match.Search.Asks + " asks, err '" + match.Search.Err + "'; the stack's phones: "
                    + (seatsAsked.Done ? seatsAsked.Text : "asking") + ")");
                yield return null;
            }
            GDict seatsAnswer = Parse(seatsAsked, "/local/seats");
            var seats = (List<object>)seatsAnswer.Get("seats");
            Assert.That(seats, Has.Count.EqualTo(3), GodotJson.Stringify(seatsAnswer));
            MatchSeat mine = match.Search.Seat;
            Assert.That(mine, Is.Not.Null);
            Assert.That(mine.Url, Does.StartWith("ws://127.0.0.1:"), "the local host's seat (MatchSocket.AllowLocalWs: a local test server's)");
            Assert.That(match.Session.AllowLocalWs, Is.True);
            Assert.That(match.Search.Asks, Is.GreaterThanOrEqualTo(1));
            watched = mine.Room;
            foreach (object o in seats)
            {
                var s = (GDict)o;
                Assert.That(GV.Str(s.Get("room")), Is.EqualTo(mine.Room), "the four in one room");
                var c = new MatchClient(net) { AllowLocalWs = true };
                Assert.That(c.Begin(GV.Str(s.Get("url")), GV.Str(s.Get("ticket")), NowMs()), Is.EqualTo(MatchConnect.Ok));
                c.Ready(true);
                others.Add(c);
            }

            // the match starts: everyone here and READY, then the round (PREP: the barriers up, moving allowed)
            MatchClient me = match.Session.Client;
            until = Time.time + WaitS;
            while (!(me.View.HasRound && me.View.Phase != MatchPhase.Lobby && me.Own.Has))
            {
                Pump(api, http);
                Assert.That(match.State, Is.Not.EqualTo(OnlineMatchState.Over), "the socket ended: " + match.End + " " + match.Kick);
                Assert.That(Time.time, Is.LessThan(until), "the match starts (phase " + me.View.Phase + ", WELCOME "
                    + me.View.HasWelcome + ", READY sent " + me.ReadySentOnSocket + ")");
                yield return null;
            }
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));
            Assert.That(me.View.Slot, Is.EqualTo(mine.Slot), "WELCOME's slot: the seat's");
            Assert.That(me.View.Team, Is.EqualTo(mine.Team));
            // the join was covered until the player could be seen
            until = Time.time + WaitS;
            while (!curtain.Gone)
            {
                Pump(api, http);
                Assert.That(Time.time, Is.LessThan(until), "the cover goes by itself (the player's body " + bodies.OwnReady + ")");
                yield return null;
            }
            Assert.That(covers, Is.EqualTo(new[] { OnlineCover.Loading, OnlineCover.None }), "the search's cover, the join's without a gap, then the match");
            Assert.That(standing, Is.True, "as it went the player's own body stood there, in the outfit the room says");

            // the player's stick: forward for 2 s, and on until the room moved the fighter (the controls off: the test's
            // hand on Wish)
            entry.Controls.enabled = false;
            double x0 = me.Own.X, z0 = me.Own.Z;
            double Moved() => Math.Sqrt((me.Own.X - x0) * (me.Own.X - x0) + (me.Own.Z - z0) * (me.Own.Z - z0));
            match.Session.Wish.MoveY = 1.0;
            float began = Time.time;
            until = began + WaitS;
            while (Time.time < began + 2f || (Moved() <= 1.0 && Time.time < until))
            {
                Pump(api, http);
                yield return null;
            }
            match.Session.Wish.MoveY = 0.0;
            double moved = Moved();
            Debug.Log("WolfArena test: online: the stick moved the fighter " + moved.ToString("0.00", CultureInfo.InvariantCulture)
                + " m on the room in " + (Time.time - began).ToString("0.0", CultureInfo.InvariantCulture) + " s (phase " + me.View.Phase + ")");
            Assert.That(moved, Is.GreaterThan(1.0), "the room moved the player's fighter by its INPUTs (YOUR STATE)");
            Assert.That(match.Session.Me, Is.Not.Null);
            Assert.That(match.Session.Me.gameObject.activeSelf, Is.True, "the player's capsule");

            // the teammate: always sent, drawn as a capsule
            int mate = -1;
            for (int i = 0; i < me.View.RosterCount; i++)
            {
                int slot = me.View.Player(i).Slot;
                if (me.View.IsMate(slot))
                    mate = slot;
            }
            Assert.That(mate, Is.GreaterThanOrEqualTo(0), "a teammate in the roster");
            Assert.That(me.Others.TryGet(mate, out _), Is.True, "the teammate drawn (the room sends teammates)");
            Transform mateBody = match.Session.OtherOf(mate);
            Assert.That(mateBody != null && mateBody.gameObject.activeSelf, Is.True, "the teammate's capsule");

            // the player leaves: LEAVE, then the socket closes here (MatchSocket.Leave: End Closed; the room ends the slot on
            // its side, its report below says left); then the others
            match.Leave();
            until = Time.time + WaitS;
            while (match.State != OnlineMatchState.Over)
            {
                Pump(api, http);
                Assert.That(Time.time, Is.LessThan(until), "the match is over after LEAVE");
                yield return null;
            }
            Assert.That(match.Left, Is.True);
            Assert.That(me.Socket.LeaveSent, Is.True, "LEAVE sent");
            Assert.That(match.End, Is.EqualTo(MatchSocketEnd.Closed), "the socket closed here after LEAVE");
            foreach (MatchClient c in others)
                c.Leave();
            until = Time.time + WaitS;
            while (others.Exists(c => c.Socket.State != MatchSocketState.Closed))
            {
                Pump(api, http);
                Assert.That(Time.time, Is.LessThan(until), "the others leave too");
                yield return null;
            }

            // the room's counts of the player's ticks, once the room has ended every slot (the sockets closed here at once:
            // the room hears each close a moment later, so the room is asked again until it shows all four left), and the
            // host's report
            GDict mineThere = null;
            string roomText = "";
            until = Time.time + WaitS;
            while (true)
            {
                Call roomAsked = Ask(http, "GET", "/local/room?id=" + mine.Room);
                while (!roomAsked.Done)
                {
                    Pump(api, http);
                    Assert.That(Time.time, Is.LessThan(until), "the stack answers");
                    yield return null;
                }
                GDict room = Parse(roomAsked, "/local/room");
                roomText = GodotJson.Stringify(room);
                mineThere = null;
                bool allLeft = true;
                foreach (object o in (List<object>)room.Get("players"))
                {
                    var p = (GDict)o;
                    if (GV.Str(p.Get("account")) == key.MyId)
                        mineThere = p;
                    if (!GV.Truthy(p.Get("left")))
                        allLeft = false;
                }
                Assert.That(mineThere, Is.Not.Null, "the player's account in the room: " + roomText);
                if (allLeft)
                    break;
                Assert.That(Time.time, Is.LessThan(until), "the room ends every slot after LEAVE: " + roomText);
                float askAgain = Time.time + 0.2f;
                while (Time.time < askAgain)
                {
                    Pump(api, http);
                    yield return null;
                }
            }
            Call reportAsked = Ask(http, "GET", "/local/report");
            while (!reportAsked.Done)
            {
                Pump(api, http);
                Assert.That(Time.time, Is.LessThan(until), "the stack answers");
                yield return null;
            }
            watched = null;
            while (!watching.Done)
            {
                Pump(api, http);
                Assert.That(Time.time, Is.LessThan(until), "the stack answers");
                yield return null;
            }
            long heldTicks = (long)Math.Ceiling(heldMs * MatchProtocol.TickHz / 1000.0);
            string said = GodotJson.Stringify(mineThere.Get("counts")) + ", the match held up for " + heldTicks.ToString(CultureInfo.InvariantCulture)
                + " ticks";
            Debug.Log("WolfArena test: online: the room's counts of the player's ticks: " + said);
            Assert.That(GV.Truthy(mineThere.Get("joined")), Is.True);
            Assert.That(GV.Truthy(mineThere.Get("left")), Is.True, "left");
            var counts = (GDict)mineThere.Get("counts");
            Assert.That(GV.Int(counts.Get("impossible", 0L)), Is.EqualTo(0), "no tick the room counts impossible: " + said);
            Assert.That(GV.Int(counts.Get("dropped", 0L)), Is.EqualTo(0), "no tick the room dropped: " + said);
            Assert.That(GV.Int(counts.Get("duplicate", 0L)), Is.LessThanOrEqualTo(heldTicks), "no tick sent twice (THE MACHINE): " + said);
            Assert.That(GV.Int(counts.Get("early", 0L)), Is.LessThanOrEqualTo(heldTicks), "no tick sent early (THE MACHINE): " + said);
            GDict report = Parse(reportAsked, "/local/report");
            Assert.That((List<object>)report.Get("actions"), Is.Empty, "no ban, no kick for cheating: " + GodotJson.Stringify(report));
        }
    }
    /// <summary>
    /// sp-net: the local match stack's wa-api port the stack tests (TeamArenaNetSceneTests, TeamArenaNetEndTests) look
    /// for: DefaultPort, or the port of the run's own LW_SERVER_URL when it names a stack on this machine
    /// (http://127.0.0.1:port; uwrun passes a caller's local LW_SERVER_URL on to the Editor and gives it its dead
    /// http://127.0.0.1:9 otherwise), so that a lane runs them beside its own stack, on its own port:
    ///   node Goldens/Match/local_match.mjs 47863 0
    ///   LW_SERVER_URL=http://127.0.0.1:47863 uwrun test &lt;worktree&gt; playmode WolfArena.App.Tests.TeamArenaNetEndTests
    /// Read once, before a test sets LW_SERVER_URL to the stack itself.
    /// </summary>
    internal static class LocalMatchStack
    {
        public const int DefaultPort = 47850;
        const int DeadPort = 9;             // uwrun's dead server: this machine's discard port
        const string Local = "http://127.0.0.1:";

        public static readonly int Port = PortOf(Environment.GetEnvironmentVariable("LW_SERVER_URL"));

        public static string Api => Local + Port.ToString(CultureInfo.InvariantCulture);

        /// The stack's port a run's LW_SERVER_URL names: http://127.0.0.1:port (a path or none), else DefaultPort.
        public static int PortOf(string url)
        {
            if (string.IsNullOrEmpty(url) || !url.StartsWith(Local, StringComparison.Ordinal))
                return DefaultPort;
            string rest = url.Substring(Local.Length);
            int slash = rest.IndexOf('/');
            if (slash >= 0)
                rest = rest.Substring(0, slash);
            return int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port > 0 &&
                port < 65536 && port != DeadPort ? port : DefaultPort;
        }
    }
}
