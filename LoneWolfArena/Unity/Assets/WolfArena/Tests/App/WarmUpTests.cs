// search lane, tests only: Assets/WolfArena/Tests/App/WarmUpTests.cs (PlayMode, WolfArena.App.Tests).
// WARM UP WITH A BOT in the game's own scenes, as the app runs them: the Lobby, Arena and TeamArenaNet scenes through SceneFlow, App's
// Pump before every scene script, the search side of MatchmakeHooks. The match server's ticket desk is the test's (nothing leaves the
// machine) and so are the sockets of the real match (NetarenaEndTests.ScriptedNet). What each part shows and decides by itself, and every
// moment a seat can come at, is in Tests/UI/Search (SearchBehindTests, LobbyWarmUpTests, WarmUpSceneTests); here is the way through
// the scenes:
// - the offer, the warm-up with the game's HUD, the seat while the player fires: OPPONENT FOUND, 3 s, the real match's card and its
//   scene on that seat, with nothing of the warm-up's scene left as it is built and nothing counted;
// - QUIT MATCH and the lobby again: the same search in the same place of the queue with its clock, and the X that ends it;
// - its results and the next warm-up by itself;
// - the seat under the warm-up's card (the real match from the lobby, no warm-up scene at all) and as its scene is on its way.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Net;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public partial class WarmUpTests
    {
        const float WaitS = 40f;            // (a scene's build on a busy machine)
        const string SeatUrl = "ws://127.0.0.1:47861/v1/match/q-warm-up-test";
        const string SeatTicket = "TEST-TICKET-ONLY.eyJyIjoid2FybSJ9.c2ln";

        /// The game's server that never answers.
        sealed class SilentHttp : IHttp
        {
            public void Send(HttpReq req, Action<HttpResp> done) { }
        }

        /// A phone with no key yet: nothing is signed, so nothing is asked.
        sealed class NoKey : ICloudLink
        {
            public string MyId => "";
            public bool HasIdentity() => false;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        string folder, urlBefore;
        bool installed;
        Func<Transform, IHud> hudBefore;
        GameState game;
        NetarenaEndTests.ScriptedNet net;
        NetarenaHooksTests.MatchHud matchHud;
        MatchSearch mine;                                           // the search the lobby's START began
        int qs;
        readonly List<GDict> asks = new List<GDict>();
        readonly List<float> searchedAt = new List<float>();        // when each ask that searched came, s
        readonly List<Action<ServerReply>> open = new List<Action<ServerReply>>();
        Func<GDict> reply;                                          // the desk's answer to each ask, in the frame after it (null: the test's)
        readonly List<string> scenes = new List<string>();          // the scenes loaded, in order
        readonly List<string> leftOver = new List<string>();        // what of a warm-up's scene was still there as the next one came

        static void ResetServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [SetUp]
        public void TheAppOnTheTestsDesk()
        {
            installed = LobbyHooks.Online != null && ReferenceEquals(LobbyHooks.Online, MatchmakeHooks.Online);
            hudBefore = ArenaEntry.NewHud;
            ArenaEntry.NewHud = null;           // (no HUD but where the test wants it: the temporary touch driver)
            urlBefore = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable("LW_SERVER_URL", "http://127.0.0.1:1");     // (a test server: the seat's socket may be this machine's)
            ResetServices();
            NetHost.ResetForTests();
            SocialIntegration.ResetForTests();
            NetarenaRejoin.ResetForTests();
            NetarenaRejoin.Install();
            NetarenaAgain.Forget();
            Searches.ResetForTests();
            GameScenes.PendingNotice = null;
            OnlineEnd.MatchNotice = new List<object>();
            UiServices.Register();
            folder = PlatformTestKit.NewFolder();
            var log = new Log();
            var clock = new Clock();
            var files = new FileStore(folder, log);
            game = new GameState(files, clock, null, log);
            game.LoadAll();
            game.Profile["name"] = "TESTER";
            game.Profile["name_set"] = true;
            game.Profile["lesson_done"] = true;    // (and the led first round behind him: START does what the mode card says)
            game.Mode = "lonewolf";             // (LONE WOLF SOLO on the mode card: START's QUICK MATCH)
            game.TeamSize = 1;
            game.Duel = false;
            net = new NetarenaEndTests.ScriptedNet();
            Services.Register(game);
            Services.Register<IFileStore>(files);
            Services.Register(new ServerApi(new SilentHttp(), clock, files, game, log) { Cloud = new NoKey() });
            Services.Register<INetFactory>(net);
            Services.Register<ISceneFlow>(new SceneFlow());
            matchHud = new NetarenaHooksTests.MatchHud();
            NetarenaHooks.NewHud = _ => matchHud;
            qs = 0;
            mine = null;
            asks.Clear();
            searchedAt.Clear();
            open.Clear();
            reply = Nobody;
            scenes.Clear();
            leftOver.Clear();
            SceneManager.sceneLoaded += OnSceneLoaded;
            Pump.Ensure();
            Pump.Add(Desk);
            MatchmakeHooks.Install(() => new MatchSearch(Post, () => "q" + (++qs).ToString(CultureInfo.InvariantCulture)));
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            Time.timeScale = 1f;
            Loading.DelayForTest = 0.0;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            foreach (TeamArenaNetEntry e in Object.FindObjectsByType<TeamArenaNetEntry>(FindObjectsSortMode.None))
                if (e.Match != null)
                    e.Match.Quit();
            yield return null;
            Scene was = SceneManager.GetActiveScene();
            if (was.IsValid() && was.isLoaded && Array.IndexOf(SceneNames.All, was.name) >= 0)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("WarmUpTests.Empty " + Time.frameCount.ToString(CultureInfo.InvariantCulture)));
                yield return SceneManager.UnloadSceneAsync(was);
            }
            NavMesh.RemoveAllNavMeshData();
            NetarenaHooks.NewHud = null;
            ArenaEntry.NewHud = hudBefore;
            OnlineEnd.MatchNotice = new List<object>();
            NetarenaAgain.Forget();
            MatchmakeHooks.ResetForTests();
            if (installed)
                MatchmakeHooks.Install();       // (the app's hooks as the run had them)
            NetarenaRejoin.ResetForTests();
            NetarenaRejoin.Install();
            SocialIntegration.Install();
            Searches.ResetForTests();
            NetHost.ResetForTests();
            ResetServices();
            Environment.SetEnvironmentVariable("LW_SERVER_URL", urlBefore);
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        // Unity's sceneLoaded comes before the new scene's Start, where the entries build their matches
        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            scenes.Add(scene.name);
            if (scene.name == SceneNames.Arena)
                return;
            foreach (ArenaEntry e in Object.FindObjectsByType<ArenaEntry>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                leftOver.Add(scene.name + ": " + e.name);
            foreach (Arena a in Object.FindObjectsByType<Arena>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                leftOver.Add(scene.name + ": " + a.name);
            foreach (UIDocument d in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (d.name == "WarmUp")
                    leftOver.Add(scene.name + ": the warm-up's own document");
        }

        // ------------------------------------------------------------------------------------- the desk, the ways

        void Post(GDict body, Action<ServerReply> done)
        {
            asks.Add(body);
            if (GV.Truthy(body.Get("leave", false)))
                return;
            searchedAt.Add(Time.realtimeSinceStartup);
            open.Add(done);
        }

        void Desk(double delta)
        {
            while (reply != null && open.Count > 0)
                Answer(reply());
        }

        List<GDict> Searched() => asks.FindAll(a => !GV.Truthy(a.Get("leave", false)));

        void Answer(GDict data)
        {
            Assert.That(open, Is.Not.Empty, "an ask waits for its answer");
            Action<ServerReply> done = open[0];
            open.RemoveAt(0);
            done(new ServerReply { Ok = true, Data = data });
        }

        static GDict Nobody() => new GDict { { "wait", true }, { "retry_ms", 2000L }, { "waiting", 1L } };

        static GDict Seat() => new GDict
        {
            { "room", "q-warm-up-test" }, { "slot", 0L }, { "team", 0L }, { "mode", (long)MatchMode.Solo }, { "url", SeatUrl }, { "ticket", SeatTicket },
            { "vs", "RIVAL" },
        };

        static IEnumerator Until(Func<bool> done, string what, float seconds = WaitS)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what);
                yield return null;
            }
        }

        static IEnumerator TheLobby(Lobby before, Action<Lobby> found)
        {
            LobbyEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<LobbyEntry>()) != null && entry.View != null
                && !ReferenceEquals(entry.View, before) && ReferenceEquals(MatchmakeHooks.Served, entry.View), "the lobby, served by the search side");
            found(entry.View);
        }

        static UiButton Offer(Lobby l) => l.Q<UiButton>("WarmUpWithABot");

        static bool Seen(VisualElement e)
        {
            for (VisualElement at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None)
                    return false;
            return e != null;
        }

        /// START in the lobby, nobody there yet, and WARM UP WITH A BOT tapped: its match card is up.
        IEnumerator WarmUp(Action<Lobby> on)
        {
            Services.Get<ISceneFlow>().GotoLobby();
            Lobby lobby = null;
            yield return TheLobby(null, l => lobby = l);
            lobby.StartButton.EmitPressed();
            Assert.That(Lobby.SearchKind(), Is.EqualTo("quick"));
            mine = MatchmakeHooks.Online.Quick.Search;
            yield return Until(() => Offer(lobby) != null && Seen(Offer(lobby)), "a new player is offered the warm-up at once", 5f);
            Offer(lobby).EmitPressed();
            Assert.That(lobby.Match, Is.Not.Null, "the warm-up's match card");
            Assert.That(MatchmakeHooks.Online.Behind.Searching, Is.True);
            Assert.That(MatchmakeHooks.Online.Quick, Is.Null, "one owner");
            on(lobby);
        }

        /// The Arena scene's match, a warm-up.
        IEnumerator InTheArena(ArenaEntry before, Action<ArenaEntry> found)
        {
            ArenaEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<ArenaEntry>()) != null && entry.Arena != null && !ReferenceEquals(entry, before),
                "the match card goes on to the Arena scene");
            Assert.That(entry.Arena.WarmUp, Is.True, "a warm-up");
            Assert.That(entry.WarmUp, Is.Not.Null);
            Assert.That(entry.Arena.Practice, Is.False, "against the bot");
            found(entry);
        }

        static IEnumerator ToTheFight(Arena a)
        {
            yield return Until(() => a.NavReady, "the map's navigation");
            a.PrepLeft = 0.5 * FighterMotion.Dt;
            yield return Until(() => a.Phase == ArenaPhase.Fight, "the fight", 10f);
        }

        /// The real match's scene, on the seat that came.
        IEnumerator TheRealMatch(Action<TeamArenaNetEntry> found)
        {
            TeamArenaNetEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<TeamArenaNetEntry>()) != null && entry.Match != null, "the real match's scene");
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.TeamArenaNet));
            Assert.That(entry.Match.Search, Is.SameAs(mine), "the seat that came, no search of its own");
            Assert.That(entry.Match.Mode, Is.EqualTo((int)MatchMode.Solo));
            yield return Until(() => net.Peers.Count > 0, "its socket", 10f);
            Assert.That(net.Last.Url, Is.EqualTo(SeatUrl));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(leftOver, Is.Empty, "the warm-up's scene was gone before this one was built");
            Assert.That(Object.FindAnyObjectByType<ArenaEntry>(), Is.Null);
            Assert.That(MatchmakeHooks.Online.Behind.On, Is.False);
            Assert.That(Lobby.SearchKind(), Is.EqualTo(""));
            found(entry);
        }

        void NothingCounted()
        {
            Assert.That(GV.Int(game.Profile.Get("matches", 0L)), Is.EqualTo(0L), "no match played");
            Assert.That(GV.Int(game.Profile.Get("xp", 0L)), Is.EqualTo(0L), "no XP");
            Assert.That(((IList)game.Profile.Get("history")).Count, Is.EqualTo(0), "nothing in HISTORY");
            Assert.That(game.LastResult == null || game.LastResult.IsEmpty(), Is.True, "no last result");
        }

        // ------------------------------------------------------------------------------------- the ways

        [UnityTest, Timeout(300000)]
        public IEnumerator TheSeatEndsTheWarmUpAndTheRealMatchPlaysInItsOwnScene()
        {
            ArenaEntry.NewHud = ArenaEntry.MatchHud;            // (the game's own HUD)
            yield return WarmUp(_ => { });
            ArenaEntry entry = null;
            yield return InTheArena(null, e => entry = e);
            Arena a = entry.Arena;
            Assert.That(a.Bot.DisplayName, Does.StartWith("BOT "));
            Assert.That(a.Bot.Difficulty, Is.LessThanOrEqualTo(1L), "EASY or NORMAL");
            yield return ToTheFight(a);
            yield return Until(() => entry.WarmUp.Line != null && entry.WarmUp.Line.Words.text.StartsWith("SEARCHING 0:", StringComparison.Ordinal), "the line", 5f);
            Assert.That(Seen(entry.WarmUp.Line.Words), Is.True);
            Rect line = entry.WarmUp.Line.Words.worldBound;
            Vector2 vs = UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height));
            Assert.That(line.Overlaps(WarmUpLine.Strip(vs)), Is.False, "clear of the score strip");

            a.Player.Invulnerable = true;
            int n = searchedAt.Count;
            yield return Until(() => searchedAt.Count >= n + 3, "it goes on asking", 20f);
            Assert.That(searchedAt[n + 2] - searchedAt[n], Is.GreaterThan(6f).And.LessThan(14f), "behind the match about every 4 s");
            foreach (GDict ask in Searched())
                Assert.That(ask.Get("q"), Is.EqualTo("q1"), "in the same place of the queue");

            // the player fires as the seat comes
            a.Player.SetFiring(true);
            yield return Until(() => a.Player.IsFiringRecently(), "he fires", 5f);
            reply = Seat;
            yield return Until(() => entry.WarmUp.Found != null, "OPPONENT FOUND", 10f);
            float found = Time.realtimeSinceStartup;
            Assert.That(a.Paused, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(0f), "the match stands still");
            Assert.That(a.Player.Frozen, Is.True);
            Assert.That(entry.WarmUp.Found.Q<Label>("FoundTitle").text, Is.EqualTo("OPPONENT FOUND"));
            Assert.That(entry.WarmUp.Found.Q<Label>("FoundVs").text, Is.EqualTo("VS RIVAL"));
            Assert.That(entry.WarmUp.Number.text, Is.EqualTo("3"));
            yield return Until(() => entry.WarmUp.Card != null, "the real match's card", 8f);
            Assert.That(Time.realtimeSinceStartup - found, Is.GreaterThan(2.8f), "after 3, 2, 1");
            Assert.That(entry.WarmUp.Card.Query<Label>().ToList().Exists(l => l.text.Contains("RIVAL")), Is.True, "VS RIVAL on it");
            Assert.That(scenes, Is.EqualTo(new[] { SceneNames.Lobby, SceneNames.Arena }));
            entry = null;
            a = null;
            yield return TheRealMatch(_ => { });
            Assert.That(scenes, Is.EqualTo(new[] { SceneNames.Lobby, SceneNames.Arena, SceneNames.TeamArenaNet }));
            NothingCounted();
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator QuitGoesBackToALobbyThatStillSearchesAndItsXEndsIt()
        {
            Lobby first = null;
            yield return WarmUp(l => first = l);
            ArenaEntry entry = null;
            yield return InTheArena(null, e => entry = e);
            yield return ToTheFight(entry.Arena);
            double before = MatchmakeHooks.Online.Behind.Elapsed;
            Assert.That(before, Is.GreaterThan(1.0));
            entry.Arena.GoBack();                               // (Android's BACK)
            Assert.That(entry.Screens.PauseOpen, Is.True, "the pause page");
            yield return null;
            Assert.That(entry.WarmUp.Stop, Is.Not.Null, "with STOP SEARCHING");
            entry.Screens.Menu.Quit.EmitPressed();              // (one tap: nothing is lost)
            Lobby back = null;
            yield return TheLobby(first, l => back = l);
            Assert.That(leftOver, Is.Empty);
            LobbyOnline online = MatchmakeHooks.Online;
            Assert.That(online.Behind.On, Is.False);
            Assert.That(online.Quick, Is.Not.Null, "the lobby's own search again");
            Assert.That(online.Quick.Search, Is.SameAs(mine), "the very same one");
            Assert.That(online.SearchElapsed(), Is.GreaterThan(before), "with its clock");
            Assert.That(Lobby.SearchKind(), Is.EqualTo("quick"));
            yield return null;
            yield return null;
            Assert.That(back.Search.IsShown, Is.True, "the search plate");
            Assert.That(back.Search.Timer.text, Is.EqualTo(Searches.ClockText((long)online.SearchElapsed())).Or.EqualTo(
                Searches.ClockText((long)online.SearchElapsed() - 1)));
            Assert.That(UiLayout.IsVisible(back.MatchingPlate), Is.True, "MATCHING... in START's place");
            Assert.That(back.Dialogs.Modal, Is.Null, "nothing was lost: no notice");
            yield return Until(() => Offer(back) != null && Seen(Offer(back)), "and the warm-up is offered again", 5f);
            foreach (GDict ask in Searched())
                Assert.That(ask.Get("q"), Is.EqualTo("q1"));
            back.Search.Cancel.EmitPressed();
            Assert.That(Lobby.SearchKind(), Is.EqualTo(""), "the X ends it");
            GDict last = asks[asks.Count - 1];
            Assert.That(GV.Truthy(last.Get("leave", false)), Is.True, "out of the queue");
            NothingCounted();
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator AfterItsResultsTheNextWarmUpLoadsByItself()
        {
            yield return WarmUp(_ => { });
            ArenaEntry entry = null;
            yield return InTheArena(null, e => entry = e);
            Arena a = entry.Arena;
            yield return ToTheFight(a);
            while (a.Phase != ArenaPhase.End)
            {
                if (a.Phase == ArenaPhase.Prep)
                    a.PrepLeft = 0.5 * FighterMotion.Dt;
                else if (a.Phase == ArenaPhase.Fight)
                    a.Timeout(150.0, 100.0);
                yield return null;
            }
            yield return Until(() => entry.Screens.ResultsView != null, "its own result card", 15f);
            Assert.That(entry.Screens.ResultsView.Q<Label>("Title").text, Is.EqualTo("VICTORY"));
            NothingCounted();
            yield return Until(() => entry.WarmUp.Line.Words.text.Contains("NEXT WARM-UP IN "), "the line says that the next one comes", 5f);
            ArenaEntry next = null;
            yield return InTheArena(entry, e => next = e);
            Assert.That(MatchmakeHooks.Online.Behind.Searching, Is.True, "the search still goes on");
            foreach (GDict ask in Searched())
                Assert.That(ask.Get("q"), Is.EqualTo("q1"), "the same one");
            Assert.That(scenes, Is.EqualTo(new[] { SceneNames.Lobby, SceneNames.Arena, SceneNames.Arena }));
            NothingCounted();
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ASeatUnderTheWarmUpsCardLoadsTheRealMatchFromTheLobby()
        {
            Loading.DelayForTest = 5.0;                         // (a card that stays until the next ask)
            Lobby lobby = null;
            yield return WarmUp(l => lobby = l);
            Loading warm = lobby.Match;
            reply = Seat;
            yield return Until(() => lobby.Match != warm, "the real match's card in its place", 5f);
            Loading.DelayForTest = 0.0;
            Assert.That(lobby.Match, Is.Not.Null);
            Assert.That(warm.panel, Is.Null, "one card");
            yield return TheRealMatch(_ => { });
            Assert.That(scenes, Is.EqualTo(new[] { SceneNames.Lobby, SceneNames.TeamArenaNet }), "no warm-up was built");
            NothingCounted();
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ASeatThatComesWithTheSceneOnItsWayIsShownInItAtOnce()
        {
            Loading.DelayForTest = 5.0;
            Lobby lobby = null;
            yield return WarmUp(l => lobby = l);
            reply = null;
            yield return Until(() => open.Count > 0, "an ask is out", 5f);
            Loading.DelayForTest = 0.0;
            Loading card = lobby.Match;
            yield return Until(() => card.Leaving, "the card asks for its scene", 10f);
            Assert.That(((SceneFlow)Services.Get<ISceneFlow>()).OnItsWay, Is.True);
            Answer(Seat());
            Assert.That(lobby.Match, Is.SameAs(card), "nothing else loads now");
            ArenaEntry entry = null;
            yield return InTheArena(null, e => entry = e);
            yield return Until(() => entry.WarmUp.Found != null, "OPPONENT FOUND in the new scene", 3f);
            Assert.That(entry.Arena.Phase, Is.EqualTo(ArenaPhase.Prep), "before its first round");
            yield return TheRealMatch(_ => { });
            NothingCounted();
        }
    }
}
