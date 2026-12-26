// sp-e2e lane, tests only: Assets/WolfArena/Tests/App/LobbyOnlineE2eTests.cs (PlayMode, WolfArena.App.Tests).
// F31, the first whole online run from the lobby and back, on THE LOCAL MATCH STACK (Goldens/Match/local_match.mjs: the
// real wa-api and the real match host on this machine), through the game's own screens, two phones in one run:
// - THIS PHONE is the app: the Lobby scene (game.gd goto_lobby through the app's SceneFlow) with LONE WOLF SOLO on its mode
//   card; START (lobby.gd _start's "quick": the lobby's online lane LobbyOnline, App/MatchmakeHooks.cs, its QUICK MATCH on
//   MatchSearch through the game's signed ServerApi); MATCHING... in START's place while it searches; the seat's match card
//   (lobby_friends.gd _on_net_session: Lobby.LoadMatch(true)), then the TeamArenaNet scene playing the seat the lobby handed
//   (TeamArenaNetEntry: OnlineMatch.BeginSeated) on the game's sockets; the room's match to its first fight; the room's
//   RESULT; the results over the match (CONTINUE, then LOBBY: NetarenaHooks' way out) and the Lobby scene again.
// - THE OTHER PHONE is the game's engine-free half beside it (E2ePhone: a key and account of its own, its own QUICK MATCH
//   search, the game's MatchClient on its seat); once the first fight began it leaves (its QUIT MATCH: LEAVE), so the
//   room's RESULT is this phone's win by forfeit.
// Checked on the way: both searches seated in one room on the two sides; the match counted as its first fight begins;
// OPPONENT LEFT / YOU WIN; the results' CONTINUE and LOBBY; HISTORY's match won by forfeit; the host's report to wa-api
// (the room's result: the winner this phone's side, the reason LEFT) and no action against anybody; and back in the
// lobby: a new lobby served by the search side, START back (no LOADING, no MATCHING...), no popup over it (no REJOINING
// MATCH...: the seat's file went with the record), no seat left to hand, and its START searching again.
// The app's frame loop is App's Pump with the steps the app gives it (ServerApi's and UnityHttp's, as RegisterServer adds
// them; the lobby's hooks add theirs as each lobby shows: the search side, the rejoin, the rooms) but the social screens
// (SocialIntegration: they make the game's Cloud, whose key signs in the app; here a phone key made for the run signs, as
// in the other stack tests). The stack runs beside the run (E2eKit.cs's head):
//   node Goldens/Match/local_match.mjs 47896 0
//   LW_SERVER_URL=http://127.0.0.1:47896 uwrun test <worktree> playmode WolfArena.App.Tests.LobbyOnlineE2eTests
// Ignored when nothing listens there. Nothing here talks to anything but 127.0.0.1.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.Online;
using WolfArena.Net;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public partial class LobbyOnlineE2eTests
    {
        const float WaitS = E2e.WaitS;

        string urlBefore;
        int frameRateBefore;
        bool matchmakeInstalled;
        string folder, otherFolder;
        GameState game;
        FileStore files;
        UnityHttp http;
        ServerApi api;
        NetFactory net;
        E2eFlow flow;
        UiFonts fonts;
        NetarenaHooksTests.MatchHud hud;
        E2ePhone other;
        readonly List<E2ePhone> phones = new List<E2ePhone>();     // (more phones: the DUO's and SQUAD's, LobbyOnlineE2eTests.Team.cs)
        readonly List<string> phoneFolders = new List<string>();

        // Services has no single Unregister: the tests' reset (PLAN 2.2), as ArenaStartFlowTests'.
        static void ResetServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [SetUp]
        public void TheAppOnTheStack()
        {
            urlBefore = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            frameRateBefore = Application.targetFrameRate;
            matchmakeInstalled = LobbyHooks.Online != null && ReferenceEquals(LobbyHooks.Online, MatchmakeHooks.Online);
            other = null;
            flow = null;
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            if (flow != null)
                flow.Loads = false;
            other?.Close();
            other = null;
            foreach (E2ePhone p in phones)
                p.Close();
            phones.Clear();
            foreach (TeamArenaNetEntry e in Object.FindObjectsByType<TeamArenaNetEntry>(FindObjectsSortMode.None))
            {
                if (e.Match != null)
                    e.Match.Quit();
            }
            MatchmakeHooks.Online?.CancelSearch();
            yield return null;
            // the game's scene (Lobby or TeamArenaNet) goes before the services do, so nothing in it asks for them afterwards
            Scene was = SceneManager.GetActiveScene();
            if (was.IsValid() && was.isLoaded && Array.IndexOf(SceneNames.All, was.name) >= 0)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("LobbyOnlineE2eTests.Empty "
                    + Time.frameCount.ToString(CultureInfo.InvariantCulture)));
                yield return SceneManager.UnloadSceneAsync(was);
            }
            NetarenaHooks.NewHud = null;
            OnlineEnd.MatchNotice = new List<object>();
            NetarenaAgain.Forget();
            MatchmakeHooks.ResetForTests();
            if (matchmakeInstalled)
                MatchmakeHooks.Install();       // (the app's hooks as the run had them)
            NetarenaRejoin.ResetForTests();
            NetarenaRejoin.Install();
            SocialIntegration.Install();        // (the hook as the app's start leaves it; its frame step goes with the Pump's reset)
            Searches.ResetForTests();
            http?.AbortAll();
            NetHost.ResetForTests();
            ResetServices();
            fonts?.Dispose();
            fonts = null;
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlBefore);
            Application.targetFrameRate = frameRateBefore;
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            if (otherFolder != null)
                PlatformTestKit.RemoveFolder(otherFolder);
            foreach (string f in phoneFolders)
                PlatformTestKit.RemoveFolder(f);
            phoneFolders.Clear();
            folder = otherFolder = null;
            flow = null;
        }

        // the app's services as AppRoot's steps make them, on this test's own folder, ServerApi on the stack (a test server:
        // ServerConfig.MaySend) and signed with a phone key made for the run; App's Pump with ServerApi's and UnityHttp's
        // frames; the lobby's hooks as the app installs them (no social screens: see the file's head); the HUD a fake that
        // writes down its words; the other phone made
        void TheApp()
        {
            Environment.SetEnvironmentVariable("LW_SERVER_URL", E2e.Api);
            Assert.That(ServerConfig.IsTestServer(ServerApi.BaseUrl()), Is.True, "the stack is a test server");
            Application.targetFrameRate = 60;
            ResetServices();
            NetHost.ResetForTests();            // (no Cloud from another test: the rooms' lobby step reads NetHost.Cloud)
            SocialIntegration.ResetForTests();
            NetarenaRejoin.ResetForTests();
            NetarenaRejoin.Install();
            Searches.ResetForTests();
            folder = PlatformTestKit.NewFolder();
            otherFolder = PlatformTestKit.NewFolder();
            var log = new Log();
            var clock = new Clock();
            files = new FileStore(folder, log);
            Services.Register<ILog>(log);
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(files);
            game = new GameState(files, clock, null, log);
            game.LoadAll();
            game.Profile["name"] = "TESTER";
            game.Profile["name_set"] = true;    // (a player who set a name: no name dialog over the lobby)
            game.Profile["lesson_done"] = true;    // (and the led first round behind him: START does what the mode card says)
            Services.Register(game);
            http = new UnityHttp();
            Services.Register<IHttp>(http);
            api = new ServerApi(http, clock, files, game, log) { Cloud = new E2eKey() };
            Services.Register(api);
            Services.Register<IServerLink>(api);
            net = new NetFactory();
            Services.Register<INetFactory>(net);
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            flow = new E2eFlow();
            Services.Register<ISceneFlow>(flow);
            Pump.Ensure();
            Pump.Add(api.Process);              // (ServerHost: ServerApi's Process first, then UnityHttp's)
            Pump.Add(http.Process);
            MatchmakeHooks.Install();           // (START's online routes: the search side, its step in the Pump at each load)
            OnlineEnd.MatchNotice = new List<object>();
            hud = new NetarenaHooksTests.MatchHud();
            NetarenaHooks.NewHud = _ => hud;
            other = new E2ePhone(otherFolder, net);
        }

        // the other phone's frame with each of the app's
        IEnumerator Until(Func<bool> done, Func<string> what, float seconds = WaitS)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what());
                yield return null;
                Phones();
            }
        }

        // the other phones' frames with the app's
        void Phones()
        {
            double now = E2e.NowMs();
            other?.Frame(Time.unscaledDeltaTime, now);
            for (int i = 0; i < phones.Count; i++)
                phones[i].Frame(Time.unscaledDeltaTime, now);
        }

        IEnumerator For(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                Phones();
            }
        }

        // game.gd goto_lobby, then the Lobby scene's screen (not `before`: the lobby the test was on)
        IEnumerator TheLobby(Lobby before, Action<Lobby> found)
        {
            LobbyEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<LobbyEntry>()) != null && entry.View != null
                && !ReferenceEquals(entry.View, before) && entry.View.MainUi != null, () => "the Lobby scene's screen");
            Lobby view = entry.View;
            yield return Until(() => ReferenceEquals(MatchmakeHooks.Served, view), () => "the lobby shown is served by the search side");
            found(view);
        }

        static string Caption(UiButton b) => ((Label)UiKit.Child(b, "Caption")).text;

        IList History() => (IList)game.Profile.Get("history");

        [UnityTest]
        public IEnumerator QuickMatchFromTheLobbyPlaysTheOtherPhoneAndItsResultsGoBackToTheLobby()
        {
            E2e.TheStack();
            TheApp();
            game.Mode = "lonewolf";             // (LONE WOLF SOLO on the mode card: START's QUICK MATCH)
            game.TeamSize = 1;
            game.Duel = false;
            flow.GotoLobby();
            Lobby lobby = null;
            yield return TheLobby(null, l => lobby = l);
            Assert.That(LobbyHooks.Online, Is.SameAs(MatchmakeHooks.Online), "START's online routes go to the search side");
            Assert.That(MatchmakeHooks.Online.ServedLobby, Is.SameAs(lobby));
            Assert.That(lobby.Dialogs.Modal, Is.Null, "nothing over the lobby");
            Assert.That(lobby.StartButton.Disabled, Is.False);

            // START: the QUICK MATCH searches the match server, MATCHING... in START's place
            lobby.StartButton.EmitPressed();
            Assert.That(lobby.Dialogs.Modal, Is.Null, "no NOT AVAILABLE RIGHT NOW: the search runs");
            Assert.That(Lobby.SearchKind(), Is.EqualTo("quick"));
            QuickSearch quick = MatchmakeHooks.Online.Quick;
            Assert.That(quick, Is.Not.Null);
            MatchSearch mine = quick.Search;
            yield return Until(() => mine.Asks >= 1 && !mine.Lobby.IsEmpty(),
                () => "the match server's first wait answer (" + mine.State + ", err '" + mine.Err + "')");
            Assert.That(mine.State, Is.EqualTo(MatchSearchState.Waiting), "no other player yet: the search waits");
            yield return For(0.5f);
            Assert.That(UiLayout.IsVisible(lobby.MatchingPlate), Is.True, "MATCHING... in START's place");
            Assert.That(UiLayout.IsVisible(lobby.StartButton), Is.False);

            // the other phone's QUICK MATCH: both seated in one room, the seat's match card over the lobby
            other.QuickMatch();
            yield return Until(() => lobby.Match != null && other.Seat != null,
                () => "both seated (this phone's search " + mine.State + " '" + mine.Err + "'; the other's " + other.Search.State
                    + " '" + other.Search.Err + "')");
            MatchSeat seat = mine.Seat;
            Assert.That(seat, Is.Not.Null, "this phone's seat");
            Assert.That(other.Seat.Room, Is.EqualTo(seat.Room), "one room");
            Assert.That(other.Seat.Team, Is.Not.EqualTo(seat.Team), "the two sides");
            Assert.That(seat.Mode, Is.EqualTo((int)MatchMode.Solo));
            Assert.That(game.Online, Is.True, "Game.online");
            Assert.That(GV.Truthy(game.TeamMatch.Get("online", false)), Is.True);
            Assert.That(GV.Int(game.TeamMatch.Get("size", 0L)), Is.EqualTo(1L), "the 1 vs 1");
            Assert.That(lobby.StartButton.Disabled, Is.True);
            Assert.That(Caption(lobby.StartButton), Is.EqualTo("LOADING"));
            Assert.That(Lobby.SearchKind(), Is.EqualTo(""), "the search is over: its seat went to the match");

            // the match card goes on to the TeamArenaNet scene, which plays the seat the lobby found
            TeamArenaNetEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && entry.Match != null,
                () => "the match card goes on to the online match's scene (" + string.Join(", ", flow.Calls) + ")");
            Assert.That(flow.Calls, Is.EqualTo(new[] { "lobby", "arena" }));
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.TeamArenaNet));
            OnlineMatch match = entry.Match;
            Assert.That(match.Search, Is.SameAs(mine), "the seat the lobby's search found (no search of its own)");
            Assert.That(match.Mode, Is.EqualTo((int)MatchMode.Solo));
            var end = match.GetComponent<OnlineEnd>();
            var arena = match.GetComponent<OnlineArenaView>();
            var screens = match.GetComponent<OnlineScreens>();
            Assert.That(end, Is.Not.Null, "NetarenaHooks: the end on the match");
            Assert.That(screens, Is.Not.Null);

            // the room's match: both READY, then the first fight
            yield return Until(() => match.Session.Client != null && match.Session.Client.View.HasRound
                    && match.Session.Client.View.Phase != MatchPhase.Lobby && match.Session.Client.Own.Has,
                () => "the match starts (" + match.State + " " + match.End + " " + match.Kick + ")");
            MatchClient me = match.Session.Client;
            Assert.That(match.State, Is.EqualTo(OnlineMatchState.Playing));
            Assert.That(me.View.Slot, Is.EqualTo(seat.Slot), "the seat's slot");
            Assert.That(me.View.Team, Is.EqualTo(seat.Team));
            Assert.That(arena.Mode, Is.EqualTo("lonewolf"), "the 1 vs 1's mode");
            yield return Until(() => arena.Counted, () => "round 1's fight (phase " + me.View.Phase + ")");

            // the other phone leaves: the room's RESULT is this phone's win by forfeit, then the results over the match
            other.LeaveMatch();
            yield return Until(() => me.View.HasEnded, () => "the room's RESULT once the other side left (" + match.State + ")");
            Assert.That(me.View.End.Reason, Is.EqualTo(ResultReason.OtherSideLeft));
            Assert.That(me.View.End.Won, Is.True);
            yield return Until(() => end.Kind != OnlineEndKind.None, () => "the end known");
            Assert.That(end.Kind, Is.EqualTo(OnlineEndKind.Result));
            Assert.That(hud.Words, Has.Member("ShowCenter OPPONENT LEFT|YOU WIN"), "team_arena_net.gd _on_net_ended's forfeit");
            yield return Until(() => screens.ResultsView != null, () => "the results after results_delay");
            ResultsScreen results = screens.ResultsView;
            Assert.That(History().Count, Is.EqualTo(1), "_record_decided");
            var h = (GDict)History()[0];
            Assert.That(h.Get("result"), Is.EqualTo("won"));
            Assert.That(h.Get("mode"), Is.EqualTo("lonewolf"), "recorded as the 1 vs 1");
            Assert.That(h.Get("left_by_them"), Is.EqualTo(true), "HISTORY: VICTORY, OPPONENT LEFT");

            // CONTINUE, then LOBBY: out of the room and back to the lobby (team_match cleared as a lobby opens)
            Assert.That(results.ContinueButton, Is.Not.Null);
            results.ContinueButton.EmitPressed();
            Assert.That(results.Page, Is.EqualTo(2), "the second page");
            results.LobbyButton.EmitPressed();
            Assert.That(flow.Calls, Is.EqualTo(new[] { "lobby", "arena", "lobby" }), "game.gd goto_lobby");
            Lobby back = null;
            yield return TheLobby(lobby, l => back = l);
            Assert.That(match == null || match.Left, Is.True, "the room left");
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Lobby));
            Assert.That(game.TeamMatch.Count, Is.EqualTo(0), "team_match cleared");
            yield return For(1f);                // (the lobby's hooks: the rejoin looks for a seat file once its controls are built)
            Assert.That(NetarenaRejoin.Current, Is.Null, "no way back to a match that is over");
            Assert.That(NetarenaRejoin.Popup, Is.Null, "no REJOINING MATCH...");
            Assert.That(back.Dialogs.Modal, Is.Null, "no popup over the lobby after a match won by forfeit");
            Assert.That(files.Exists(MatchResume.PATH), Is.False, "the seat's file went with the record");
            Assert.That(Searches.TakeSeated(), Is.Null, "no seat left to hand to a match");
            Assert.That(back.StartButton.Disabled, Is.False, "START back");
            Assert.That(Caption(back.StartButton), Is.Not.EqualTo("LOADING"));
            Assert.That(Lobby.SearchKind(), Is.EqualTo(""));
            Assert.That(UiLayout.IsVisible(back.MatchingPlate), Is.False);
            Assert.That(History().Count, Is.EqualTo(1), "recorded once");

            // the host's report to wa-api: the room's result, this phone's side the winner, the reason LEFT; no action
            GDict row = null;
            GDict report = null;
            float reportBy = Time.realtimeSinceStartup + WaitS;
            while (true)
            {
                E2e.Call asked = E2e.Ask(http, "GET", "/local/report");
                yield return Until(() => asked.Done, () => "GET /local/report answers");
                report = E2e.Parse(asked, "/local/report");
                if ((row = E2e.ReportOf(report, seat.Room)) != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(reportBy), "the host reports the room's result: "
                    + GodotJson.Stringify(report));
                yield return For(0.5f);
            }
            Assert.That(GV.Int(row.Get("winner", -1L)), Is.EqualTo(seat.Team), "this phone's side won");
            Assert.That(GV.Int(row.Get("reason", -1L)), Is.EqualTo((long)ResultReason.OtherSideLeft), "RESULT_REASON.LEFT");
            Assert.That((List<object>)report.Get("actions"), Is.Empty, "no ban, no kick for cheating: " + GodotJson.Stringify(report));

            // the lobby's START searches again (a new search: the old one is the match's)
            back.StartButton.EmitPressed();
            Assert.That(Lobby.SearchKind(), Is.EqualTo("quick"), "START's QUICK MATCH again");
            Assert.That(MatchmakeHooks.Online.Quick.Search, Is.Not.SameAs(mine));
            yield return Until(() => MatchmakeHooks.Online.Quick.Search.Asks >= 1, () => "the new search asks");
            back.CancelSearch();
            Assert.That(Lobby.SearchKind(), Is.EqualTo(""), "the search tab's X");
        }
    }
}
