// search lane, tests only: Assets/WolfArena/Tests/UI/Search/WarmUpSceneTests.cs (EditMode, WolfArena.UI.Tests).
// UI/Screens/Search/WarmUpScene.cs over a real match on the test yard (Arena, GreyboxMap) with the app's own pause page and results
// (MatchScreens), the search behind it as in the app (LobbyOnline on a fake ticket desk), played frame by frame in the scene's
// order: the search (App/Pump.cs), the match, the warm-up, the match's pages (App/Scenes/ArenaEntry.cs). The seat comes in
// every moment of a match: before the first fight, fighting, down, between two rounds, after the last one, in the pause page, on
// one of its other pages, in its layout editor, in the results' two pages, under their next match's card, in the same frame as
// BACK, and with the way to the lobby already taken. Then: the count, the real match's card, the line's words, STOP
// SEARCHING, a search that fails, the next warm-up after the results, QUIT, and what a frame costs.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using Object = UnityEngine.Object;

namespace WolfArena.UI.Tests
{
    public class WarmUpSceneTests
    {
        const double FRAME = 0.05;

        sealed class SceneEntryStandIn : MonoBehaviour { }

        SmalluiServices services;
        FakeSceneFlow flow;
        TicketDesk desk;
        LobbyOnline online;
        bool sceneOnItsWay;

        GameObject scene;
        Camera camera;
        HudEditorTests.EditorHud hud;
        bool hudShown;
        Arena arena;
        MatchScreens screens;
        WarmUpScene warmUp;

        float scale3D;
        Func<IHud, bool> shownWas;
        Action<IHud, bool> showWas;

        [SetUp]
        public void OpenTheApp()
        {
            services = new SmalluiServices();
            flow = new FakeSceneFlow();
            Services.Register<ISceneFlow>(flow);
            LobbyHooks.ResetForTests();
            Searches.ResetForTests();
            BanNotice.ResetForTests();
            ResultsScreen.HeroFactory = () => null;
            Loading.TopicForTest = "rounds";
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            Time.timeScale = 1f;
            desk = new TicketDesk();
            sceneOnItsWay = false;
            online = new LobbyOnline(desk.NewSearch, () => null) { SceneOnItsWay = () => sceneOnItsWay };
            LobbyHooks.Online = online;
            hud = new HudEditorTests.EditorHud();
            hudShown = true;
            shownWas = PauseMenu.HudShown;
            showWas = PauseMenu.ShowHud;
            PauseMenu.HudShown = _ => hudShown;
            PauseMenu.ShowHud = (_, on) => hudShown = on;
        }

        [TearDown]
        public void CloseTheApp()
        {
            DropTheScene();
            PauseMenu.HudShown = shownWas;
            PauseMenu.ShowHud = showWas;
            Time.timeScale = 1f;
            GraphicsLevels.Scale3D = scale3D;
            NavMesh.RemoveAllNavMeshData();
            ResultsScreen.HeroFactory = () => new ModelHeroView();
            Loading.TopicForTest = "";
            BanNotice.ResetForTests();
            Searches.ResetForTests();
            LobbyHooks.ResetForTests();
            services.Dispose();
        }

        void DropTheScene()
        {
            if (scene == null)
                return;
            if (arena.Map is IDisposable map)
                map.Dispose();
            arena.ZoneWall?.Dispose();
            foreach (Renderer r in scene.GetComponentsInChildren<Renderer>(true))
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(scene);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            scene = null;
        }

        /// ArenaEntry's Start: a match's scene, as the match card opens it.
        void OpenTheScene()
        {
            scene = new GameObject("WarmUpSceneTests");
            camera = new GameObject("WarmUpSceneTests camera", typeof(Camera)).GetComponent<Camera>();
            bool warm = WarmUpScene.Begins();
            arena = Arena.Create(scene.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false, warm);
            var entry = scene.AddComponent<SceneEntryStandIn>();
            screens = new MatchScreens(entry);
            arena.Screens = screens;
            warmUp = WarmUpScene.Over(entry, arena, screens);
        }

        /// PLAY, WARM UP WITH A BOT, and its match's scene (the lobby gone).
        void StartTheWarmUp()
        {
            Assert.That(online.Start(new FakeLobby(), "quick", 1), Is.EqualTo(""));
            desk.Wait(1, 2000);
            online.WarmUp();
            Assert.That(online.Behind.Searching, Is.True);
            online.LobbyGone();
            OpenTheScene();
            Assert.That(arena.WarmUp, Is.True);
            Assert.That(warmUp, Is.Not.Null);
        }

        void ToTheFight()
        {
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
        }

        void InTheFight()
        {
            StartTheWarmUp();
            ToTheFight();
        }

        /// One frame of the app. `ask`: an ask of the search is answered "wait".
        void Frame(double delta = FRAME, bool answer = true)
        {
            online.Process(delta);
            if (answer && desk.Open > 0)
                desk.Wait(1, 2000);
            if (Time.timeScale > 0f)
                arena.Tick(FighterMotion.Dt);
            Pages(delta);
        }

        // ArenaEntry's Update
        void Pages(double delta)
        {
            warmUp.Process(delta);
            if (!warmUp.Holds)
                screens.Process(delta);
        }

        void Run(double seconds)
        {
            for (double t = 0.0; t < seconds - 1e-9; t += FRAME)
                Frame();
        }

        /// A seat comes with the next ask's answer (nothing else moves meanwhile).
        void SeatComes()
        {
            for (int i = 0; i < 200 && desk.Open == 0; i++)
                online.Process(0.1);
            Assert.That(desk.Open, Is.EqualTo(1), "an ask is out");
            desk.Seat((int)MatchMode.Solo);
        }

        /// The match over: its last round decided, the results on the screen.
        void ToTheResults()
        {
            WinTheMatch();
            for (int i = 0; i < 2000 && screens.ResultsView == null; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(screens.ResultsView, Is.Not.Null);
        }

        void WinTheMatch()
        {
            for (int i = 0; i < 20 && arena.Phase != ArenaPhase.End; i++)
            {
                if (arena.Phase != ArenaPhase.Fight)
                    ToTheFight();
                arena.Timeout(150.0, 100.0);
                for (int f = 0; f < 2000 && arena.Phase == ArenaPhase.Break; f++)
                    arena.Tick(FighterMotion.Dt);
            }
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.End));
        }

        string Said => warmUp.Line == null || !UiLayout.IsVisible(warmUp.Line) ? "" : warmUp.Line.Words.text;

        int Heard(string sound) => services.Audio.Played.Count(p => p.name == sound);

        /// OPPONENT FOUND stands over everything, the match under it stands still, and nothing of it is recorded.
        void AssertFound(string when)
        {
            Assert.That(warmUp.Found, Is.Not.Null, when);
            Assert.That(warmUp.Holds, Is.True, when);
            Assert.That(((Label)warmUp.Found.Q("FoundTitle")).text, Is.EqualTo("OPPONENT FOUND"), when);
            Assert.That(warmUp.Number.text, Is.EqualTo("3"), when);
            Assert.That(warmUp.Found.pickingMode, Is.EqualTo(PickingMode.Position), when + ": every finger ends on it");
            Assert.That(Heard("match_found"), Is.EqualTo(1), when + ": the sound of a found match");
            Assert.That(Said, Is.EqualTo(""), when + ": the line is gone");
            Assert.That(screens.PauseOpen, Is.False, when + ": no pause page under it");
            Assert.That(arena.Paused, Is.True, when);
            Assert.That(Time.timeScale, Is.EqualTo(0f), when + ": the match stands still");
            Assert.That(hudShown, Is.False, when + ": the match's buttons are gone");
            Assert.That(hud.Releases, Is.GreaterThan(0), when + ": the controls let go");
            Assert.That(services.Game.Profile.Get("history") as System.Collections.IList, Is.Null.Or.Empty, when + ": nothing recorded");
        }

        /// The count, the real match's card, and its way to the match's scene.
        void AssertTheRealMatchLoads(string when)
        {
            var numbers = new List<string> { warmUp.Number.text };
            double shown = 0.0;
            for (int i = 0; i < 100 && warmUp.Card == null; i++)
            {
                Frame();
                shown += FRAME;
                if (numbers[numbers.Count - 1] != warmUp.Number.text)
                    numbers.Add(warmUp.Number.text);
            }
            Assert.That(numbers, Is.EqualTo(new[] { "3", "2", "1" }), when);
            Assert.That(shown, Is.EqualTo(3.0).Within(0.11), when);
            Assert.That(Heard("countdown_beep"), Is.EqualTo(2), when + ": a beep at 2 and at 1");
            Assert.That(warmUp.Card, Is.Not.Null, when);
            Assert.That(services.Game.Online, Is.True, when + ": the match card opens the online match's scene");
            Assert.That(services.Game.TeamMatch.Get("online"), Is.EqualTo(true), when);
            Assert.That(online.Behind.On, Is.False, when + ": the warm-up is over");
            MatchSearch s = Searches.TakeSeated();
            Assert.That(s, Is.Not.Null, when + ": the match's scene has the seat");
            Assert.That(s.Seat.Url, Is.EqualTo(TicketDesk.SEAT_URL), when);
            Assert.That(flow.Calls, Is.Empty, when + ": not before the card has been seen");
            for (int i = 0; i < 100 && flow.Calls.Count == 0; i++)
                Frame();
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }), when);
            Assert.That(desk.Leaves, Is.EqualTo(0), when + ": the seat is kept");
            Assert.That(Time.timeScale, Is.EqualTo(0f), when + ": the warm-up stands still until its scene goes");
        }

        // ------------------------------------------------------------------------------------- the line

        [Test]
        public void TheLineCountsOnFromTheLobbysClock()
        {
            Assert.That(online.Start(new FakeLobby(), "quick", 1), Is.EqualTo(""));
            desk.Wait(1, 2000);
            for (int i = 0; i < 121; i++)
            {
                online.Process(0.1);
                if (desk.Open > 0)
                    desk.Wait(1, 2000);
            }
            online.WarmUp();
            online.LobbyGone();
            OpenTheScene();
            Frame(0.0);
            Assert.That(Said, Is.EqualTo("SEARCHING 0:12"));
            Run(3.1);
            Assert.That(Said, Is.EqualTo("SEARCHING 0:15"), "before the first fight as in it");
            ToTheFight();
            Run(30.0);
            Assert.That(Said, Is.EqualTo("SEARCHING 0:45"));
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight).Or.EqualTo(ArenaPhase.Break));
            Assert.That(warmUp.Line.panel, Is.Not.SameAs(null), "in a document of the match's scene");
            Assert.That(warmUp.Line.GetFirstAncestorOfType<PauseMenu>(), Is.Null);
        }

        [Test]
        public void ItStandsAtTheTopOverAPageAndNotOverTheLayoutEditor()
        {
            InTheFight();
            Frame();
            float inMatch = warmUp.Line.style.top.value.value;
            arena.OpenPause();
            Frame();
            Assert.That(Said, Does.StartWith("SEARCHING"), "the pause page says it too");
            Assert.That(warmUp.Line.style.top.value.value, Is.EqualTo(WarmUpLine.PAGE_TOP).Within(0.01f), "in the page's head");
            screens.Menu.Settings.EditHud();
            Assert.That(screens.Menu.Editor, Is.Not.Null);
            Frame();
            Assert.That(Said, Is.EqualTo(""), "the layout editor has the whole screen");
            screens.Menu.Editor.GoBack();
            Frame();
            Assert.That(Said, Does.StartWith("SEARCHING"));
            arena.ClosePause();
            Frame();
            Assert.That(warmUp.Line.style.top.value.value, Is.EqualTo(inMatch), "its place in the match again");
        }

        [Test]
        public void AnOrdinaryPracticeMatchHasNoneOfIt()
        {
            OpenTheScene();
            Assert.That(arena.WarmUp, Is.False);
            Assert.That(warmUp, Is.Null);
        }

        // ------------------------------------------------------------------------------------- the seat, in every moment

        [Test]
        public void ASeatWhileFightingEndsTheWarmUpAndLoadsTheRealMatch()
        {
            InTheFight();
            Run(2.0);
            arena.Player.SetFiring(true);
            arena.Player.MoveDir = Vector2.up;
            Frame();
            Assert.That(arena.Player.Alive, Is.True);
            int releases = hud.Releases;
            SeatComes();
            Assert.That(warmUp.Found, Is.Null, "not before the scene's own frame");
            Frame();
            AssertFound("alive and shooting");
            Assert.That(hud.Releases, Is.GreaterThan(releases), "FIRE and the stick let go");
            Vector3 at = arena.Player.transform.position;
            double clock = arena.TimeLeft;
            for (int i = 0; i < 20; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Player.transform.position, Is.EqualTo(at), "nobody moves any more");
            Assert.That(arena.TimeLeft, Is.EqualTo(clock));
            AssertTheRealMatchLoads("alive and shooting");
        }

        [Test]
        public void ASeatBeforeTheFirstFight()
        {
            StartTheWarmUp();
            Frame();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            SeatComes();
            Frame();
            AssertFound("choosing a gun");
            for (int i = 0; i < 400; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep), "no fight begins under it");
            AssertTheRealMatchLoads("choosing a gun");
        }

        [Test]
        public void ASeatAsTheSceneOpens()
        {
            var lobby = new FakeLobby();
            Assert.That(online.Start(lobby, "quick", 1), Is.EqualTo(""));
            desk.Wait(1, 2000);
            online.WarmUp();
            lobby.Leaving = true;                                     // (its card asked for the scene, which is on its way)
            SeatComes();
            Assert.That(online.Behind.State, Is.EqualTo(BehindState.Found));
            online.LobbyGone();
            OpenTheScene();
            Frame();
            AssertFound("its first frame");
            AssertTheRealMatchLoads("its first frame");
        }

        [Test]
        public void ASeatWhileDown()
        {
            InTheFight();
            Run(1.0);
            arena.OnFighterDied(arena.Player, arena.Bot, true);        // (1 against 1: nobody is knocked first)
            Frame();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Break));
            Assert.That(arena.Player.Knocked, Is.False);
            int round = arena.RoundIndex;
            SeatComes();
            Frame();
            AssertFound("down");
            for (int i = 0; i < 2000; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(arena.RoundIndex, Is.EqualTo(round), "no next round under it");
            AssertTheRealMatchLoads("down");
        }

        [Test]
        public void ASeatAfterTheLastRoundBeforeTheResults()
        {
            InTheFight();
            WinTheMatch();
            Frame();
            Assert.That(screens.ResultsView, Is.Null);
            SeatComes();
            Frame();
            AssertFound("VICTORY on the screen");
            for (int i = 0; i < 2000; i++)
                arena.Tick(FighterMotion.Dt);
            Assert.That(screens.ResultsView, Is.Null, "no results under it");
            AssertTheRealMatchLoads("VICTORY on the screen");
        }

        [Test]
        public void ASeatInThePausePage([Values("opened", "another page", "its layout editor", "a question")] string where)
        {
            InTheFight();
            Run(1.0);
            arena.OpenPause();
            Frame();
            Assert.That(screens.PauseOpen, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            switch (where)
            {
                case "another page":
                    foreach (KeyValuePair<int, UiButton> page in screens.Menu.Settings.MenuButtons)
                        page.Value.EmitPressed();
                    break;
                case "its layout editor":
                    screens.Menu.Settings.EditHud();
                    Assert.That(screens.Menu.Editor, Is.Not.Null);
                    break;
                case "a question":
                    screens.Menu.Settings.Ask("RESET", "Everything on this page as it was?", "RESET", () => { });
                    Assert.That(screens.Menu.Settings.Question, Is.Not.Null);
                    break;
            }
            Frame();
            SeatComes();
            Frame();
            AssertFound(where);
            AssertTheRealMatchLoads(where);
        }

        [Test]
        public void ASeatInTheResults([Values(1, 2)] int page)
        {
            InTheFight();
            ToTheResults();
            Frame();
            screens.ResultsView.ShowPage(page);
            Frame();
            SeatComes();
            Frame();
            AssertFound("the results, page " + page);
            AssertTheRealMatchLoads("the results, page " + page);
        }

        [Test]
        public void ASeatUnderTheNextWarmUpsCard()
        {
            InTheFight();
            ToTheResults();
            Frame();
            screens.ResultsView.PlayAgainButton.EmitPressed();
            Frame();
            Assert.That(screens.ResultsView.Find("MatchLoading"), Is.Not.Null, "PLAY AGAIN's card");
            SeatComes();
            Frame();
            AssertFound("PLAY AGAIN's card");
            for (int i = 0; i < 20; i++)
                Frame();
            Assert.That(flow.Calls, Is.Empty, "that card loads nothing any more");
            AssertAfterACardTheRealMatchLoads();
        }

        // (as AssertTheRealMatchLoads, a second of the count already gone)
        void AssertAfterACardTheRealMatchLoads()
        {
            for (int i = 0; i < 200 && flow.Calls.Count == 0; i++)
                Frame();
            Assert.That(warmUp.Card, Is.Not.Null);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }));
            Assert.That(services.Game.Online, Is.True);
            Assert.That(Searches.TakeSeated(), Is.Not.Null);
        }

        [Test]
        public void ASeatInTheSameFrameAsBack()
        {
            InTheFight();
            Run(1.0);
            for (int i = 0; i < 200 && desk.Open == 0; i++)
                online.Process(0.1);
            desk.Seat((int)MatchMode.Solo);                            // (App/Pump.cs runs first)
            arena.GoBack();                                            // (then the arena's own Update: Escape)
            Assert.That(screens.PauseOpen, Is.True);
            Pages(FRAME);
            AssertFound("BACK in a fight");
            AssertTheRealMatchLoads("BACK in a fight");
        }

        [Test]
        public void ASeatInTheSameFrameAsBackOutOfThePausePage()
        {
            InTheFight();
            arena.OpenPause();
            Frame();
            SeatComes();
            arena.GoBack();
            Assert.That(screens.PauseOpen, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Pages(FRAME);
            AssertFound("BACK in the pause page");
            AssertTheRealMatchLoads("BACK in the pause page");
        }

        [Test]
        public void WithTheWayToTheLobbyTakenTheSeatWaitsForTheLobby([Values("QUIT", "LOBBY", "BACK")] string by)
        {
            InTheFight();
            if (by == "QUIT")
            {
                arena.OpenPause();
                Frame();
                screens.Menu.Quit.EmitPressed();
                Assert.That(screens.Menu.Settings.Question, Is.Null, "a warm-up asks nothing");
            }
            else
            {
                ToTheResults();
                Frame();
                if (by == "BACK")
                    arena.GoBack();
                else
                    screens.ResultsView.LobbyButton.EmitPressed();
            }
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), by);
            sceneOnItsWay = true;
            SeatComes();
            for (int i = 0; i < 100; i++)
                Frame();
            Assert.That(warmUp.Found, Is.Null, by + ": the lobby is on its way");
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), by);
            DropTheScene();
            sceneOnItsWay = false;
            var lobby = new FakeLobby();
            online.Attach(lobby);
            Assert.That(lobby.Loads, Is.EqualTo(new[] { true }), by + ": it plays the seat");
            Assert.That(desk.Leaves, Is.EqualTo(0), by);
        }

        [Test]
        public void ASeatThatIsGoneByTheCountsEndGoesToTheLobby()
        {
            InTheFight();
            SeatComes();
            Frame();
            Assert.That(warmUp.Holds, Is.True);
            online.Behind.End();
            for (int i = 0; i < 100; i++)
                Frame();
            Assert.That(warmUp.Card, Is.Null);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }), "once");
        }

        // ------------------------------------------------------------------------------------- STOP SEARCHING, and a search that ends

        [Test]
        public void ThePausePageStopsTheSearchAndTheMatchGoesOn()
        {
            InTheFight();
            Run(2.0);
            arena.OpenPause();
            Frame();
            UiButton stop = warmUp.Stop;
            Assert.That(stop, Is.Not.Null);
            Assert.That(stop.text, Is.EqualTo("STOP SEARCHING"));
            Assert.That(stop.parent, Is.SameAs(screens.Menu.Settings));
            stop.EmitPressed();
            Assert.That(desk.Leaves, Is.EqualTo(1), "out of the match server's queue");
            Frame();
            Assert.That(UiLayout.IsVisible(stop), Is.False, "nothing left to stop");
            Assert.That(Said, Is.EqualTo("SEARCH STOPPED"));
            arena.ClosePause();
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Run(7.0);
            Assert.That(Said, Is.EqualTo(""), "said once, then gone");
            Assert.That(warmUp.Holds, Is.False);
            Assert.That(arena.Paused, Is.False);
            arena.OpenPause();
            Frame();
            Assert.That(warmUp.Stop, Is.Null, "no such row without a search");
            Assert.That(Said, Is.EqualTo(""));
        }

        [TestCase("version")]
        [TestCase("banned")]
        [TestCase("maintenance")]
        public void ASearchThatFailsIsSaidOnceAndDisturbsNothing(string err)
        {
            InTheFight();
            Run(1.0);
            for (int i = 0; i < 200 && desk.Open == 0; i++)
                online.Process(0.1);
            desk.Fail(err, new GDict { ["until"] = 0L, ["level"] = 1L, ["reason"] = "aim" });
            Frame();
            Assert.That(Said, Is.EqualTo("SEARCH STOPPED"));
            Assert.That(warmUp.Holds, Is.False);
            Assert.That(screens.PauseOpen, Is.False);
            Assert.That(BanNotice.Current, Is.Null, "why is the lobby's to say");
            Assert.That(Time.timeScale, Is.GreaterThan(0f));
            Assert.That(services.Audio.Played.Any(p => p.name == "match_found"), Is.False);
            Run(5.8);
            Assert.That(Said, Is.EqualTo("SEARCH STOPPED"));
            Run(0.4);
            Assert.That(Said, Is.EqualTo(""));
            Run(30.0);
            Assert.That(Said, Is.EqualTo(""), "once");
            Assert.That(flow.Calls, Is.Empty);
        }

        // ------------------------------------------------------------------------------------- the next warm-up

        [Test]
        public void AfterItsResultsTheNextWarmUpBeginsByItself()
        {
            InTheFight();
            ToTheResults();
            Frame();
            Assert.That(Said, Does.Match("^SEARCHING 0:\\d\\d   NEXT WARM-UP IN 8$"));
            Run(4.0);
            Assert.That(Said, Does.EndWith("NEXT WARM-UP IN 4"));
            screens.ResultsView.ShowPage(2);                          // (CONTINUE: he reads on)
            Frame();
            Assert.That(Said, Does.EndWith("NEXT WARM-UP IN 8"));
            Assert.That(screens.ResultsView.PlayAgainButton.Disabled, Is.False);
            Run(8.1);
            Assert.That(screens.ResultsView.PlayAgainButton.Disabled, Is.True, "as PLAY AGAIN's tap");
            Assert.That(screens.ResultsView.Find("MatchLoading"), Is.Not.Null);
            Assert.That(flow.Calls, Is.Empty);
            Run(3.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }));
            Assert.That(services.Game.Online, Is.False, "a match on this phone");
            Assert.That(online.Behind.Searching, Is.True, "and the search goes on");
            DropTheScene();
            flow.Calls.Clear();
            hudShown = true;
            OpenTheScene();
            Assert.That(arena.WarmUp, Is.True, "a warm-up again");
            Frame();
            Assert.That(Said, Does.Match("^SEARCHING 0:\\d\\d$"));
            SeatComes();
            Frame();
            Assert.That(warmUp.Holds, Is.True);
        }

        [Test]
        public void ACallOrALongFrameTakesNothingOfTheResultsTime()
        {
            InTheFight();
            ToTheResults();
            Frame();
            Run(2.0);
            online.Process(60.0);                                     // (one frame as long as the time away)
            Pages(60.0);
            Assert.That(screens.ResultsView.PlayAgainButton.Disabled, Is.False, "he has not read them yet");
            Assert.That(Said, Does.EndWith("NEXT WARM-UP IN 6"));
            Run(5.5);
            Assert.That(screens.ResultsView.PlayAgainButton.Disabled, Is.False);
            Run(0.5);
            Assert.That(screens.ResultsView.PlayAgainButton.Disabled, Is.True);
        }

        [Test]
        public void WithoutASearchTheResultsAreAnyPracticeMatchs()
        {
            InTheFight();
            online.Behind.Stop();
            ToTheResults();
            Run(20.0);
            Assert.That(screens.ResultsView.PlayAgainButton.Disabled, Is.False, "nothing begins by itself");
            Assert.That(flow.Calls, Is.Empty);
            screens.ResultsView.PlayAgainButton.EmitPressed();
            Run(3.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_arena" }));
            DropTheScene();
            hudShown = true;
            OpenTheScene();
            Assert.That(arena.WarmUp, Is.False, "PLAY AGAIN after SEARCH STOPPED is a practice match that counts");
            Assert.That(warmUp, Is.Null);
        }

        [Test]
        public void ThePlayersOwnWayOutOfTheResultsStays()
        {
            InTheFight();
            ToTheResults();
            Run(7.5);
            screens.ResultsView.LobbyButton.EmitPressed();
            sceneOnItsWay = true;
            Run(2.0);
            Assert.That(flow.Calls, Is.EqualTo(new[] { "goto_lobby" }));
            Assert.That(screens.ResultsView.Find("MatchLoading"), Is.Null, "no next warm-up on the way to the lobby");
        }

        // ------------------------------------------------------------------------------------- in the background

        [TestCase(10.0)]
        [TestCase(60.0)]
        public void AfterACallTheSearchGoesOnAndSaysSo(double away)
        {
            InTheFight();
            Run(5.0);
            string q = desk.Last.Get("q") as string;
            arena.AppPaused();                                        // (the app goes: the pause page opens as in every match)
            Assert.That(screens.PauseOpen, Is.True);
            int before = desk.Searches;
            // back: one frame as long as the time away
            online.Process(away);
            Pages(away);
            Assert.That(Said, Does.StartWith("SEARCHING"));
            Assert.That(online.Behind.Searching, Is.True);
            for (int i = 0; i < 40 && desk.Searches == before; i++)
            {
                online.Process(FRAME);
                Pages(FRAME);
            }
            Assert.That(desk.Searches, Is.GreaterThan(before), "it asks within two seconds");
            Assert.That(desk.Last.Get("q"), Is.EqualTo(q), "the same search");
            desk.Seat((int)MatchMode.Solo);
            Frame();
            AssertFound("back from the call");
        }

        [Test]
        public void AServerThatIsGoneAfterTheCallIsSaid()
        {
            InTheFight();
            Run(5.0);
            arena.AppPaused();
            online.Process(60.0);
            Pages(60.0);
            for (int i = 0; i < 2000 && online.Behind.Searching; i++)
            {
                online.Process(FRAME);
                Pages(FRAME);
                if (desk.Open > 0)
                    desk.Fail("net");
            }
            Frame();
            Assert.That(Said, Is.EqualTo("SEARCH STOPPED"), "never a dead line");
        }

        // ------------------------------------------------------------------------------------- every frame

        [Test]
        public void AFrameOfTheWarmUpAllocatesNothing()
        {
            InTheFight();
            Run(1.0);
            QuietFrame.AllocatesNothing(() => warmUp.Process(0.0), "the warm-up's frame in a fight");
            arena.OpenPause();
            Frame();
            QuietFrame.AllocatesNothing(() => warmUp.Process(0.0), "the warm-up's frame in the pause page");
            arena.ClosePause();
            ToTheResults();
            Frame();
            QuietFrame.AllocatesNothing(() => warmUp.Process(0.0), "the warm-up's frame in the results");
        }
    }
}
