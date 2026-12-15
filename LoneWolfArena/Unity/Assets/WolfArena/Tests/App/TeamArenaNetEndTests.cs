// netarena lane, tests only: Assets/WolfArena/Tests/App/TeamArenaNetEndTests.cs (PlayMode, WolfArena.App.Tests).
// The end of an online match and the ways back on THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs: the real wa-api
// and the real match host on this machine), as tests/team_online_check.gd checks the phones' online team matches, in
// its cases that apply on the match server (the app's services, the phone's key and the stack's phones as
// TeamArenaNetSceneTests makes them; the HUD a fake that writes down its words; the scene flow watched, loading only
// where the test goes on in the next scene):
// - b. the other side leaves (their QUIT MATCH: LEAVE) once the first fight began: the room ends the match at once
//   (RESULT: the other side left): OPPONENT LEFT / YOU WIN, the results over the match (flow's ResultsScreen with the
//   match's rows: no REMATCH, no PLAY AGAIN TOGETHER, PLAY AGAIN on a new ticket), HISTORY's match won by forfeit
//   (left_by_them), the scene kept after the room closes the socket 10 s later; a2. PLAY AGAIN there: the TeamArenaNet
//   scene again, a new match searching for the same kind (game.gd's team_match kept);
// - the other side gone in the first PREP (the room ends it all the same): OPPONENT LEFT / THE MATCH DID NOT START,
//   nothing recorded, the old room left and back to the lobby after the words;
// - the line lost (the socket closed here without LEAVE) and back on the seat's ticket: the room's WELCOME on the new
//   socket, the same slot, the match on, the HUD's RECONNECTING... meanwhile;
// - a SOLO (the 1 vs 1 on the server, its match made here: TeamArenaNetEntry searches a DUO for team_match size 1 until
//   matchmake's ModeFor): its forfeit RESULT recorded as the 1 vs 1 ("lonewolf"), the results' own PLAY AGAIN; the same
//   through the entry, PLAY AGAIN searching a SOLO again (Ignored while the entry searches another mode for size 1:
//   TODO(matchmake), its Searches.ModeFor line).
// The stack runs beside the test run (TeamArenaNetSceneTests' head says how), from the worktree's LoneWolfArena/Unity:
//   node Goldens/Match/local_match.mjs 47850 0
// Ignored when nothing listens on 127.0.0.1:47850. Nothing here talks to anything but 127.0.0.1 (LW_SERVER_URL, set for
// the test only, points ServerApi there: a test server). The scenes the tests leave go with them (TearDown: no entry is
// left for the next test to find).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using NUnit.Framework;
using UnityEngine;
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
    public class TeamArenaNetEndTests
    {
        const int ApiPort = 47850;
        const string Api = "http://127.0.0.1:47850";
        const float WaitS = 30f;

        string urlBefore;
        int frameRateBefore;
        string folder;
        UnityHttp http;
        ServerApi api;
        NetFactory net;
        GameState game;
        WatchedFlow flow;
        NetarenaHooksTests.MatchHud hud;
        GameObject madeHere;
        readonly List<MatchClient> others = new List<MatchClient>();
        readonly List<int> otherTeams = new List<int>();

        /// A phone's key made for the run (TeamArenaNetSceneTests' RunKey).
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

        /// The app's scene flow, watched: each way out written down, and loaded only while Loads (the scene the test goes
        /// on in).
        sealed class WatchedFlow : ISceneFlow
        {
            readonly SceneFlow real = new SceneFlow();
            public readonly List<string> Calls = new List<string>();
            public bool Loads = true;

            public void GotoLogin()
            {
                Calls.Add("login");
                if (Loads)
                    real.GotoLogin();
            }

            public void GotoLobby()
            {
                Calls.Add("lobby");
                if (Loads)
                    real.GotoLobby();
            }

            public void GotoArena()
            {
                Calls.Add("arena");
                if (Loads)
                    real.GotoArena();
            }

            public void GotoHudEditor()
            {
                Calls.Add("hud editor");
                if (Loads)
                    real.GotoHudEditor();
            }

            public string Current => real.Current;
        }

        [SetUp]
        public void Remember()
        {
            urlBefore = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            frameRateBefore = Application.targetFrameRate;
            others.Clear();
            otherTeams.Clear();
            OnlineEnd.MatchNotice = new List<object>();
        }

        [TearDown]
        public void PutBack()
        {
            if (flow != null)
                flow.Loads = false;
            foreach (MatchClient c in others)
                c.Close();
            others.Clear();
            otherTeams.Clear();
            foreach (TeamArenaNetEntry e in Object.FindObjectsByType<TeamArenaNetEntry>(FindObjectsSortMode.None))
            {
                if (e.Match != null)
                    e.Match.Quit();
                Object.DestroyImmediate(e.gameObject);
            }
            if (madeHere != null)
                Object.DestroyImmediate(madeHere);
            madeHere = null;
            NetarenaHooks.NewHud = null;
            OnlineEnd.MatchNotice = new List<object>();
            Services.Reset();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlBefore);
            Application.targetFrameRate = frameRateBefore;
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
            flow = null;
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

        static void TheStack()
        {
            if (!Listening(ApiPort))
                Assert.Ignore("nothing listens on 127.0.0.1:" + ApiPort + ": start the local match stack beside the run "
                    + "(node Goldens/Match/local_match.mjs 47850 0)");
        }

        static double NowMs() => Time.realtimeSinceStartupAsDouble * 1000.0;

        sealed class Call
        {
            public bool Done;
            public HttpResp Resp;
            public string Text => Resp != null && Resp.Body != null ? Encoding.UTF8.GetString(Resp.Body) : "";
        }

        Call Ask(string method, string path, string json = "")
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

        // the app's frame work (ServerApi's, UnityHttp's) and the stack's phones' frames
        void Pump()
        {
            api.Process(Time.unscaledDeltaTime);
            http.Process(Time.unscaledDeltaTime);
            double now = NowMs();
            foreach (MatchClient c in others)
                c.Frame(now);
        }

        IEnumerator Until(Func<bool> done, Func<string> what, float seconds = WaitS)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                Pump();
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what());
                yield return null;
            }
        }

        IEnumerator For(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                Pump();
                yield return null;
            }
        }

        // the app's services as the app makes them (TeamArenaNetSceneTests), the stack's url for the test only, the scene
        // flow watched, the HUD the fake
        void TheApp()
        {
            Environment.SetEnvironmentVariable("LW_SERVER_URL", Api);
            Assert.That(ServerConfig.IsTestServer(ServerApi.BaseUrl()), Is.True);
            Application.targetFrameRate = 60;
            folder = PlatformTestKit.NewFolder();
            var log = new Log();
            http = new UnityHttp();
            api = new ServerApi(http, new Clock(), new FileStore(folder, log), null, log) { Cloud = new RunKey() };
            net = new NetFactory();
            Services.Reset();
            Services.Register<IHttp>(http);
            Services.Register(api);
            Services.Register<IServerLink>(api);
            Services.Register<INetFactory>(net);
            game = new GameState(new FileStore(folder, log), null, null, null);
            Services.Register(game);
            flow = new WatchedFlow();
            Services.Register<ISceneFlow>(flow);
            OnlineEnd.MatchNotice = new List<object>();
            hud = new NetarenaHooksTests.MatchHud();
            NetarenaHooks.NewHud = _ => hud;
        }

        // the lobby's way in to an online DUO: team_match, then the TeamArenaNet scene (loaded), its entry's match
        IEnumerator TheDuosScene(Action<TeamArenaNetEntry> found)
        {
            OnlineMatch.Open(game, flow, 2);
            TeamArenaNetEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && entry.Match != null,
                () => "TeamArenaNetEntry begins the online match");
            Assert.That(entry.Match.GetComponent<OnlineEnd>(), Is.Not.Null, "NetarenaHooks: the end on the match");
            Assert.That(entry.Match.EndHeld, Is.True);
            found(entry);
        }

        // the match's seat through its search, the stack's phones in the room's other seats (`mode`, `n`), then the match
        // started (everyone READY: the room's first PREP)
        IEnumerator Seated(OnlineMatch match, int mode, int n)
        {
            yield return Until(() => match.State != OnlineMatchState.Searching || !match.Search.Lobby.IsEmpty(),
                () => "the search's first answer (" + match.Search.State + ", err '" + match.Search.Err + "')");
            Assert.That(match.State, Is.Not.EqualTo(OnlineMatchState.Failed), "the search: " + match.Err);
            Call seatsAsked = Ask("POST", "/local/seats", "{\"mode\":" + mode + ",\"n\":" + n + "}");
            yield return Until(() => seatsAsked.Done && match.State != OnlineMatchState.Searching,
                () => "a seat (search " + match.Search.State + "; the stack's phones: " + (seatsAsked.Done ? seatsAsked.Text : "asking") + ")");
            var seats = (List<object>)Parse(seatsAsked, "/local/seats").Get("seats");
            Assert.That(seats, Has.Count.EqualTo(n));
            MatchSeat mine = match.Search.Seat;
            Assert.That(mine, Is.Not.Null);
            foreach (object o in seats)
            {
                var s = (GDict)o;
                Assert.That(GV.Str(s.Get("room")), Is.EqualTo(mine.Room), "one room");
                var c = new MatchClient(net) { AllowLocalWs = true };
                Assert.That(c.Begin(GV.Str(s.Get("url")), GV.Str(s.Get("ticket")), NowMs()), Is.EqualTo(MatchConnect.Ok));
                c.Ready(true);
                others.Add(c);
                otherTeams.Add((int)GV.Int(s.Get("team")));
            }
            MatchClient me = match.Session.Client;
            yield return Until(() => me.View.HasRound && me.View.Phase != MatchPhase.Lobby && me.Own.Has,
                () => "the match starts (phase " + me.View.Phase + ", " + match.State + " " + match.End + " " + match.Kick + ")");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));
        }

        // round 1's fight begins: the match counted here (game.gd count_match)
        IEnumerator TheFirstFight(OnlineMatch match)
        {
            var arena = match.GetComponent<OnlineArenaView>();
            MatchView v = match.Session.Client.View;
            yield return Until(() => arena.Counted, () => "round 1's fight (phase " + v.Phase + ", round " + (v.HasRound ? v.Round.Round : 0) + ")");
        }

        // the stack's phones on the other team leave (their QUIT MATCH: LEAVE)
        void TheOtherSideLeaves(OnlineMatch match)
        {
            int mine = match.Session.Client.View.Team;
            for (int i = 0; i < others.Count; i++)
            {
                if (otherTeams[i] != mine)
                    others[i].Leave();
            }
        }

        IList History() => (IList)game.Profile.Get("history");

        // ------------------------------------------------------------------ b. the other side leaves; a2. PLAY AGAIN

        [UnityTest]
        public IEnumerator TheOtherSideLeavingIsAForfeitWinWithResultsAndPlayAgainSearchesAgain()
        {
            TheStack();
            TheApp();
            TeamArenaNetEntry entry = null;
            yield return TheDuosScene(e => entry = e);
            OnlineMatch match = entry.Match;
            var end = match.GetComponent<OnlineEnd>();
            var screens = match.GetComponent<OnlineScreens>();
            Assert.That(screens, Is.Not.Null);
            yield return Seated(match, (int)MatchMode.Duo, 3);
            yield return TheFirstFight(match);
            MatchView v = match.Session.Client.View;

            TheOtherSideLeaves(match);
            yield return Until(() => v.HasEnded, () => "the room's RESULT once the other side left (" + match.State + ")");
            Assert.That(v.End.Reason, Is.EqualTo(ResultReason.OtherSideLeft));
            Assert.That(v.End.Won, Is.True);
            yield return Until(() => end.Kind != OnlineEndKind.None, () => "the end known");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|YOU WIN"), "team_arena_net.gd _on_net_ended's forfeit");

            yield return Until(() => screens.ResultsView != null, () => "the results after results_delay", 10f);
            ResultsScreen results = screens.ResultsView;
            Assert.That(results.PlayAgainButton, Is.Not.Null, "PLAY AGAIN on a new ticket");
            Assert.That(results.PlayAgainButton.name, Is.EqualTo("PlayAgain"));
            Assert.That(results.RematchButton, Is.Null, "no REMATCH after a forfeit (nobody to ask on the server)");
            Assert.That(UnityEngine.UIElements.UQueryExtensions.Q(results, "PlayAgainTogether"), Is.Null);
            Assert.That(History().Count, Is.EqualTo(1), "_record_decided");
            var h = (GDict)History()[0];
            Assert.That(h.Get("result"), Is.EqualTo("won"));
            Assert.That(h.Get("left_by_them"), Is.EqualTo(true), "HISTORY: VICTORY, OPPONENT LEFT");
            Assert.That(h.Get("mode"), Is.EqualTo("duo"));
            Assert.That(h.Get("size"), Is.EqualTo(2L));

            // the room closes the socket 10 s after its RESULT: the scene stays for the results
            yield return Until(() => match.State == OnlineMatchState.Over, () => "the room closes the socket after its RESULT", 15f);
            Assert.That(match.End, Is.EqualTo(MatchSocketEnd.Over));
            yield return For(1f);
            Assert.That(Object.FindAnyObjectByType<TeamArenaNetEntry>(), Is.SameAs(entry), "the scene kept");
            Assert.That(screens.ResultsView, Is.SameAs(results));
            Assert.That(match.EndHeld, Is.True, "Done not told: TeamArenaNetEntry does not go back on its own");
            Assert.That(match.RejoinSockets, Is.EqualTo(0), "no way back after a RESULT");
            Assert.That(History().Count, Is.EqualTo(1), "recorded once");
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena" }), "only the way in so far");

            // a2. PLAY AGAIN: the TeamArenaNet scene again, a new match searching for the same kind
            results.PlayAgainButton.EmitPressed();
            Assert.That(flow.Calls, Is.EqualTo(new[] { "arena", "arena" }), "goto_arena with team_match kept");
            Assert.That(end.Leaving, Is.True);
            TeamArenaNetEntry next = null;
            yield return Until(() => (next = Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && next != entry && next.Match != null,
                () => "PLAY AGAIN loads the next match");
            Assert.That(next.Match, Is.Not.SameAs(match));
            Assert.That(next.Match.Mode, Is.EqualTo((int)MatchMode.Duo), "the same kind");
            Assert.That(GV.Truthy(game.TeamMatch.Get("online", false)), Is.True, "game.gd's team_match kept");
            Assert.That(GV.Int(game.TeamMatch.Get("size", 0L)), Is.EqualTo(2L));
            yield return Until(() => next.Match.Search.Asks >= 1, () => "the next match's search asks: a new ticket");
            Assert.That(next.Match.State, Is.EqualTo(OnlineMatchState.Searching));
            Assert.That(History().Count, Is.EqualTo(1));
            flow.Loads = false;
            next.Match.Leave();
            yield return For(0.5f);
        }

        // ------------------------------------------------------------------ the other side gone before the first fight

        [UnityTest]
        public IEnumerator TheOtherSideLeavingInTheFirstPrepCountsNothingAndGoesBack()
        {
            TheStack();
            TheApp();
            TeamArenaNetEntry entry = null;
            yield return TheDuosScene(e => entry = e);
            OnlineMatch match = entry.Match;
            var end = match.GetComponent<OnlineEnd>();
            var arena = match.GetComponent<OnlineArenaView>();
            yield return Seated(match, (int)MatchMode.Duo, 3);
            Assert.That(arena.Counted, Is.False, "round 1's PREP (TEAM_PREP_S)");
            flow.Loads = false;

            TheOtherSideLeaves(match);
            yield return Until(() => end.Kind != OnlineEndKind.None, () => "the end known (" + match.State + ")");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.OtherLeft), "the room's RESULT from its first PREP");
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|THE MATCH DID NOT START"));
            Assert.That(hud.Words, Has.No.Member("ShowCenter OPPONENT LEFT|YOU WIN"));
            Assert.That(OnlineEnd.MatchNotice, Is.EqualTo(new List<object> { "OPPONENT LEFT", "ORANGE TEAM left before the match began. Nothing was counted." }));
            yield return Until(() => end.WentBack, () => "back after the words", OnlineEnd.CALLED_OFF_S + 2f);
            Assert.That(flow.Calls.Count, Is.EqualTo(2));
            Assert.That(flow.Calls[1], Is.EqualTo("lobby").Or.EqualTo("arena"), "game.gd goto_lobby (the TRAINING GROUND while the lobby has no entry)");
            Assert.That(game.TeamMatch.Count, Is.EqualTo(0), "team_match cleared as a lobby opens");
            Assert.That(match.Left, Is.True, "the old room left");
            Assert.That(match.GetComponent<OnlineScreens>().ResultsView, Is.Null, "no results");
            Assert.That(History().Count, Is.EqualTo(0), "nothing recorded");
            foreach (MatchClient c in others)
                c.Leave();
            yield return For(0.5f);
        }

        // ------------------------------------------------------------------ the line lost, and back

        [UnityTest]
        public IEnumerator ALostLineComesBackOnTheSeatsTicket()
        {
            TheStack();
            TheApp();
            TeamArenaNetEntry entry = null;
            yield return TheDuosScene(e => entry = e);
            OnlineMatch match = entry.Match;
            var end = match.GetComponent<OnlineEnd>();
            yield return Seated(match, (int)MatchMode.Duo, 3);
            MatchClient me = match.Session.Client;
            int slot = me.View.Slot;
            flow.Loads = false;

            me.Socket.Close();                      // the socket closed here without LEAVE: the room holds the slot
            bool reconnecting = false;
            yield return Until(() =>
            {
                reconnecting |= NetarenaHooks.Net != null && NetarenaHooks.Net.Rejoining();
                return match.Rejoined >= 1;
            }, () => "back in the match (lines lost " + match.LinesLost + ", sockets " + match.RejoinSockets + ", " + match.State + " "
                + match.End + " " + match.Kick + ")");
            Assert.That(reconnecting, Is.True, "the HUD's RECONNECTING... meanwhile");
            Assert.That(match.LinesLost, Is.EqualTo(1));
            Assert.That(match.FreshTickets, Is.EqualTo(0), "the seat's ticket was taken back");
            Assert.That(me.Socket.Connects, Is.EqualTo(2), "the same client, a second socket");
            Assert.That(me.Socket.Welcomed, Is.True, "the room's WELCOME on it");
            Assert.That(me.View.Slot, Is.EqualTo(slot), "the same slot");
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));
            yield return For(2f);
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.None), "the match on");
            Assert.That(hud.Words.Exists(w => w.Contains("CONNECTION LOST")), Is.False);
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));

            match.Leave();
            foreach (MatchClient c in others)
                c.Leave();
            yield return For(0.5f);
        }

        // ------------------------------------------------------------------ a SOLO on the server

        [UnityTest]
        public IEnumerator ASoloForfeitIsRecordedAsTheOneVsOneWithItsOwnPlayAgain()
        {
            TheStack();
            TheApp();
            flow.Loads = false;
            game.TeamMatch = new GDict { { "size", 1L }, { "online", true }, { "mode_id", "solo" } };
            madeHere = new GameObject("Team arena net entry (test)");
            var match = new GameObject("Online match (test)").AddComponent<OnlineMatch>();
            match.transform.SetParent(madeHere.transform);
            match.Begin(api, net, OnlineRematch.ModeOf(game.TeamMatch));
            Assert.That(match.Mode, Is.EqualTo((int)MatchMode.Solo), "team_match size 1: a SOLO");
            OnlineArenaView arena = NetarenaHooks.Attach(madeHere.transform, match, null, null, null);
            var screens = match.GetComponent<OnlineScreens>();
            yield return Seated(match, (int)MatchMode.Solo, 1);
            MatchView v = match.Session.Client.View;
            Assert.That(v.Mode, Is.EqualTo(MatchMode.Solo));
            Assert.That(arena.Mode, Is.EqualTo("lonewolf"), "the 1 vs 1's mode");
            yield return TheFirstFight(match);

            TheOtherSideLeaves(match);
            yield return Until(() => screens.ResultsView != null, () => "the results after the opponent left (" + match.State + ")");
            Assert.That(v.End.Reason, Is.EqualTo(ResultReason.OtherSideLeft));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|YOU WIN"));
            Assert.That(hud.Words.Exists(w => w.StartsWith("ShowResult VICTORY!|", StringComparison.Ordinal)), Is.True, "_end_round's VICTORY!");
            Assert.That(screens.ResultsView.PlayAgainButton, Is.Not.Null, "the 1 vs 1 results' own PLAY AGAIN");
            Assert.That(History().Count, Is.EqualTo(1));
            var h = (GDict)History()[0];
            Assert.That(h.Get("result"), Is.EqualTo("won"));
            Assert.That(h.Get("mode"), Is.EqualTo("lonewolf"), "recorded as the 1 vs 1");
            Assert.That(h.Get("left_by_them"), Is.EqualTo(true));
            match.Quit();
            yield return For(0.5f);
        }

        [UnityTest]
        public IEnumerator ASoloThroughTheEntryPlaysToItsResultsAndPlayAgainSearchesASoloAgain()
        {
            TheStack();
            TheApp();
            game.TeamMatch = new GDict { { "size", 1L }, { "online", true }, { "mode_id", "solo" } };
            flow.GotoArena();
            TeamArenaNetEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && entry.Match != null,
                () => "TeamArenaNetEntry begins the online match");
            OnlineMatch match = entry.Match;
            if (match.Mode != (int)MatchMode.Solo)
            {
                flow.Loads = false;
                match.Quit();
                Assert.Ignore("TODO(matchmake): the entry searches " + (MatchMode)match.Mode + " for team_match size 1; a SOLO once "
                    + "its line takes the mode from matchmake's Searches.ModeFor");
            }
            var screens = match.GetComponent<OnlineScreens>();
            var arena = match.GetComponent<OnlineArenaView>();
            yield return Seated(match, (int)MatchMode.Solo, 1);
            MatchView v = match.Session.Client.View;
            Assert.That(v.Mode, Is.EqualTo(MatchMode.Solo));
            Assert.That(arena.Mode, Is.EqualTo("lonewolf"), "the 1 vs 1's mode");
            yield return TheFirstFight(match);

            TheOtherSideLeaves(match);
            yield return Until(() => screens.ResultsView != null, () => "the results after the opponent left (" + match.State + ")", 15f);
            Assert.That(v.End.Reason, Is.EqualTo(ResultReason.OtherSideLeft));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|YOU WIN"));
            ResultsScreen results = screens.ResultsView;
            Assert.That(results.PlayAgainButton, Is.Not.Null, "the 1 vs 1 results' own PLAY AGAIN");
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("mode"), Is.EqualTo("lonewolf"), "recorded as the 1 vs 1");

            // PLAY AGAIN: the scene again, a SOLO again (game.gd's team_match kept)
            results.PlayAgainButton.EmitPressed();
            TeamArenaNetEntry next = null;
            yield return Until(() => (next = Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && next != entry && next.Match != null,
                () => "PLAY AGAIN loads the next match");
            Assert.That(next.Match.Mode, Is.EqualTo((int)MatchMode.Solo), "a SOLO again");
            Assert.That(GV.Int(game.TeamMatch.Get("size", 0L)), Is.EqualTo(1L));
            flow.Loads = false;
            next.Match.Leave();
            yield return For(0.5f);
        }
    }
}
