// tests only: Assets/WolfArena/Tests/App/FirstMomentTests.cs (WolfArena.App.Tests).
using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using WolfArena.UI.Hud;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: a page that comes after a tap on the page before it takes no press that starts, leaves or sends something
    /// before it has been to be seen for a moment (App/Scenes/FirstMoment.cs), on the real scenes: the lobby after the
    /// results, a room's page after its match, the login after the boot, the HUD editor, a round's gun page after the loading,
    /// the results after a match. A thumb taps 50, 130, 200, 400 and 700 ms after the tap that brought the page (and at 950),
    /// once with the page's first picture 20 ms after that tap and once 500 ms after it, as on the test phone, whose taps
    /// meanwhile wait and come at once.
    /// </summary>
    public class FirstMomentTests
    {
        static readonly int[] TAPS = { 50, 130, 200, 400, 700, 950 };     // ms after the first tap

        /// <summary>
        /// The phone: when its frames begin (FirstMoment.Clock), and a thumb. The first frame with the page (Open makes it, or
        /// the scene that comes) is a long one: it ends with the page's first picture, `Picture` s after the first tap. The
        /// presses that came before a frame took in the phone's input go to the panel in that frame, after its layout and
        /// before LateUpdate, where UI Toolkit hands them out; the HUD takes its fingers at the next frame's start.
        /// </summary>
        [DefaultExecutionOrder(-1000)]
        sealed class Phone : MonoBehaviour
        {
            const double FRAME = 1.0 / 60.0;

            public double Picture;
            public Action Open;                 // makes the page (null: a scene brings it)
            public Func<bool> There;            // it is there, laid out
            public ScriptedTouchSource Hud;     // the HUD's fingers (null: the page is UI Toolkit's)
            public Func<int, Vector2> At;       // where the thumb taps (its tap's number)
            public Action<int> Tapped;          // after each tap was taken in
            public int Done;                    // the taps so far
            bool there;
            double now;
            int frames, down, taken;

            public static Phone Make(int pictureMs)
            {
                var phone = new GameObject("phone").AddComponent<Phone>();
                DontDestroyOnLoad(phone.gameObject);
                phone.Picture = pictureMs / 1000.0;
                phone.now = phone.Picture * 0.2;
                FirstMoment.Clock = () => phone.now;
                return phone;
            }

            void Update()
            {
                if (there)
                    now = Picture + frames++ * FRAME;
                Open?.Invoke();
                Open = null;
            }

            void LateUpdate()
            {
                double upTo = now;
                if (!there)
                {
                    if (!There())
                        return;
                    there = true;
                    upTo = Picture * 0.4;
                }
                if (Hud != null)
                {
                    for (; taken < down; taken++)
                    {
                        Hud.Up(taken);
                        Tapped(taken);
                    }
                    Done = taken;
                    for (; down < TAPS.Length && TAPS[down] / 1000.0 <= Picture + frames * FRAME; down++)
                        Hud.Down(down, CanvasSpace.OfScreen(Screen.width, Screen.height).ToScreen(At(down)));
                    return;
                }
                for (; Done < TAPS.Length && TAPS[Done] / 1000.0 <= upTo; Done++)
                {
                    Tap(At(Done));
                    Tapped(Done);
                }
            }
        }

        Phone phone;
        SceneFlow flow;
        UiFonts fonts;                          // the HUD's
        Func<double> clockWas;
        Func<IHeroView> heroWas;
        Func<Transform, ICharacterModel> lobbyHeroWas;
        IRoomsLink linkWas;
        IRoomsServer serverWas;
        NetRooms.ILink roomsLinkWas;

        [SetUp]
        public void OnlyTheTestsServices()
        {
            // (no server, no saved game: START and the results' buttons only count here)
            Reset();
            UiServices.Register();
            flow = new SceneFlow();
            Services.Register<ISceneFlow>(flow);
            fonts = new UiFonts();
            clockWas = FirstMoment.Clock;
            heroWas = ResultsScreen.HeroFactory;
            ResultsScreen.HeroFactory = () => null;
            lobbyHeroWas = LobbyStage.NewHero;
            LobbyStage.NewHero = null;
            linkWas = RoomsHooks.Link;
            serverWas = RoomsHooks.Server;
            roomsLinkWas = NetRooms.Link;
        }

        static void Reset()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            GameScenes.PendingNotice = null;
            GameScenes.SceneIn = null;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            Game.World.GraphicsLevels.Scale3D = 1f;
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            FirstMoment.Clock = clockWas;
            ResultsScreen.HeroFactory = heroWas;
            ArenaEntry.NewHud = ArenaEntry.MatchHud;
            if (phone != null)
                Object.Destroy(phone.gameObject);
            yield return OwnScene.Only("FirstMomentTests.Empty");
            LobbyStage.NewHero = lobbyHeroWas;
            if (RoomsHost.Owner != null)
                RoomsHost.Leave(RoomsHost.Owner);
            RoomsHooks.Link = linkWas;
            RoomsHooks.Server = serverWas;
            NetRooms.Link = roomsLinkWas;
            fonts.Dispose();
            Reset();
        }

        // ------------------------------------------------------------------ a thumb on the panel

        static EventBase Finger(Vector2 at, TouchPhase phase, int finger)
        {
            // UI Toolkit takes a touch's height from the screen's bottom: the touch gets the height that comes out as `at`
            EventBase e = Touch(at, phase, finger);
            float y = ((IPointerEvent)e).position.y;
            if (Mathf.Approximately(y, at.y))
                return e;
            e.Dispose();
            return Touch(new Vector2(at.x, y), phase, finger);
        }

        static EventBase Touch(Vector2 at, TouchPhase phase, int finger)
        {
            var t = new Touch
            {
                fingerId = finger, position = at, rawPosition = at, phase = phase, tapCount = 1, pressure = 1f,
                maximumPossiblePressure = 1f, type = TouchType.Direct,
            };
            return phase == TouchPhase.Began ? (EventBase)PointerDownEvent.GetPooled(t, EventModifiers.None)
                : PointerUpEvent.GetPooled(t, EventModifiers.None);
        }

        static void Send(Vector2 at, TouchPhase phase, int finger = 0)
        {
            IPanel panel = Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
                .Select(d => d.rootVisualElement?.panel).First(p => p != null);     // (the app has one)
            using (EventBase e = Finger(at, phase, finger))
                panel.visualTree.SendEvent(e);
        }

        static void Tap(Vector2 at)
        {
            Send(at, TouchPhase.Began);
            Send(at, TouchPhase.Ended);
        }

        /// <summary>The middle of `e`, where nothing else lies over it.</summary>
        static Vector2 On(VisualElement e)
        {
            Vector2 at = e.worldBound.center;
            VisualElement picked = e.panel.Pick(at);
            Assert.That(picked == e || e.Contains(picked), Is.True, e.name + ": a tap at " + at + " lands on it (" + (picked?.name ?? "nothing") + ")");
            return at;
        }

        static bool LaidOut(VisualElement e) => e?.panel != null && e.worldBound.width > 0f;

        IEnumerator AllTheTaps()
        {
            float until = Time.realtimeSinceStartup + 40f;
            while (phone.Done < TAPS.Length)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the page comes and is tapped " + TAPS.Length + " times");
                yield return null;
            }
        }

        /// <summary>The page `load` brings, tapped where its button `find` is: that one is pressed by the taps 0.4 s and more
        /// after the page's first picture, and by none before.</summary>
        IEnumerator TheTapsOn(string what, int picture, Func<UiButton> find, IEnumerator load)
        {
            var took = new bool[TAPS.Length];
            int presses = 0;
            UiButton button = null;
            Vector2 at = default;
            phone = Phone.Make(picture);
            phone.There = () =>
            {
                button = find();
                if (!LaidOut(button))
                    return false;
                Assert.That(button.Disabled, Is.False, what + " is live");
                button.Pressed += () => presses++;
                return true;
            };
            phone.At = _ => at = presses == 0 ? On(button) : at;        // (a press may take the button away)
            phone.Tapped = i => took[i] = presses > 0;
            yield return load;
            yield return AllTheTaps();
            Assert.That(took, Is.EqualTo(Counted(picture)), Told(what, picture));
        }

        static bool[] Counted(int pictureMs) => TAPS.Select(ms => ms >= pictureMs + 400).ToArray();

        static string Told(string what, int pictureMs) =>
            what + ": taps " + string.Join(", ", TAPS) + " ms after the first one, the page's first picture at " + pictureMs;

        // ------------------------------------------------------------------ the pages

        static GDict Result() => new GDict
        {
            { "won", true }, { "draw", false }, { "invalid", false }, { "kills", 3L }, { "damage", 412L }, { "headshots", 1L },
            { "accuracy", 41.6 }, { "time", 187.0 }, { "xp", 250L }, { "enemy", "Viper" }, { "mode", "TRAINING GROUND" },
            { "mode_id", "training" }, { "map", "CARGO CAGE" }, { "weapon", "M4" }, { "score_player", 3L }, { "score_bot", 1L },
            { "hp_left", 120L }, { "difficulty", "NORMAL" }, { "taken", 140L }, { "deaths", 1L }, { "assists", 0L },
            { "enemy_id", "" }, { "local", false }, { "opponent_left", false },
        };

        sealed class Holder : MonoBehaviour
        {
        }

        static GameState TheSavedGame()
        {
            var game = new GameState(new NetarenaHooksTests.MemoryStore(), new NetarenaHooksTests.StillClock(), null, new NetarenaHooksTests.LinesLog());
            game.LoadAll();
            game.Profile["name"] = "TESTER";
            game.Profile["name_set"] = true;
            Services.Register<GameState>(game);
            return game;
        }

        /// <summary>The game's server with no way to it, and a phone that is online on the relay (no socket is made).</summary>
        static ServerApi AServerOutOfReach(GameState game)
        {
            var clock = new NetarenaHooksTests.StillClock();
            var api = new ServerApi(null, clock, new NetarenaHooksTests.MemoryStore(), game, new NetarenaHooksTests.LinesLog());
            api.Cloud = new Cloud(null, clock, null, null, null, null)
            {
                MyId = "a", Status = "online", Restore = new RoomsIntegrationTests.LookupRunning(),
            };
            Services.Register(api);
            return api;
        }

        /// <summary>The results over an empty scene, on page 2, and LOBBY tapped once: the scene flow's lobby is on its way.</summary>
        static IEnumerator LobbyTappedInTheResults()
        {
            yield return OwnScene.Only("FirstMomentTests.Results");
            var screens = new MatchScreens(new GameObject("match").AddComponent<Holder>());
            screens.ShowResults(Result(), null);
            screens.ResultsView.ShowPage(2);
            yield return null;
            Tap(On(screens.ResultsView.LobbyButton));
        }

        static IEnumerator TheScene(string name)
        {
            yield return OwnScene.Only("FirstMomentTests.Before");
            SceneManager.LoadScene(name, LoadSceneMode.Single);
        }

        static T Entry<T>() where T : Component => Object.FindAnyObjectByType<T>();

        [UnityTest]
        public IEnumerator TheLobbyAfterTheResultsStartsNothingUnseen([Values(20, 500)] int picture) =>
            TheTapsOn("START", picture, () => Entry<LobbyEntry>()?.View?.StartButton, LobbyTappedInTheResults());

        [UnityTest]
        public IEnumerator TheLoginAfterTheBootStartsNothingUnseen([Values(20, 500)] int picture)
        {
            TheSavedGame();                 // (PLAY AS GUEST goes on to the player's name, which reads it)
            return TheTapsOn("PLAY AS GUEST", picture, () => Entry<LoginEntry>()?.View?.GuestButton, TheScene(SceneNames.Login));
        }

        [UnityTest]
        public IEnumerator TheHudEditorSavesNothingUnseen([Values(20, 500)] int picture)
        {
            TheSavedGame();
            return TheTapsOn("SAVE", picture, () => Entry<HudEditorEntry>()?.View?.SaveButton, TheScene(SceneNames.HudEditor));
        }

        /// <summary>The host's phone back from a room's match, the other player as well: the room's page comes over the lobby by
        /// itself, its START where the results' BACK TO ROOM was.</summary>
        [UnityTest]
        public IEnumerator ARoomsPageAfterItsMatchStartsNothingUnseen([Values(20, 500)] int picture)
        {
            GameState game = TheSavedGame();
            ServerApi api = AServerOutOfReach(game);
            var cloud = (Cloud)api.Cloud;
            NetRooms.Link = new SocialLinks(game, () => cloud);
            RoomsHooks.Link = SocialRooms.Link(cloud, api);
            RoomsHooks.Server = new ServerRoomsAdapter(api);
            cloud.OpenRoom("", new GDict());
            cloud.RoomGuest = new GDict { { "id", "b" } };
            return TheTapsOn("the room's START", picture, () =>
            {
                Lobby lobby = Entry<LobbyEntry>()?.View;
                if (lobby?.MainUi != null && RoomsHost.Screen == null)
                {
                    RoomsHost.LobbyReady(lobby, true);
                    RoomsHost.Process(lobby, 0.0);
                }
                return RoomsHost.Screen?.Q<UiButton>("RoomStart");
            }, TheScene(SceneNames.Lobby));
        }

        [UnityTest]
        public IEnumerator TheResultsAfterAMatchLeaveAndStartNothingUnseen([Values(SceneNames.Arena, SceneNames.TeamArena)] string scene,
            [Values(20, 500)] int picture)
        {
            yield return TheMatch(scene, new ScriptedTouchSource(), _ => { });
            MatchScreens screens = Entry<ArenaEntry>()?.Screens ?? Entry<TeamArenaEntry>()?.Screens;
            int matches = 0;
            yield return ContinueThen(picture, screens, () => screens.ResultsView, "PLAY AGAIN", r => r.PlayAgainButton,
                r => r.StartMatch = () => matches++, () => matches);
        }

        [UnityTest]
        public IEnumerator TheResultsAfterAnOnlineMatchLeaveNothingUnseen([Values(20, 500)] int picture)
        {
            AServerOutOfReach(TheSavedGame());
            Services.Register<INetFactory>(new NetarenaHooksTests.ConnectingNet());
            Services.Register<ISceneFlow>(new NetarenaHooksTests.ArenaFlow());      // (its search ends soon: the scene stays)
            yield return TheMatch(SceneNames.TeamArenaNet, new ScriptedTouchSource(), _ => { });
            var screens = Entry<OnlineScreens>();
            int leaves = 0;
            yield return ContinueThen(picture, screens, () => screens.ResultsView, "LOBBY", r => r.LobbyButton,
                r => r.GoLobby = () => leaves++, () => leaves);
        }

        /// <summary>The results `screens` shows, tapped on CONTINUE and, once that turned to page 2, on its button `second`.</summary>
        IEnumerator ContinueThen(int picture, IMatchScreens screens, Func<ResultsScreen> results, string what, Func<ResultsScreen, UiButton> second,
            Action<ResultsScreen> count, Func<int> counted)
        {
            var page2 = new bool[TAPS.Length];
            var took = new bool[TAPS.Length];
            phone = Phone.Make(picture);
            phone.Open = () =>
            {
                screens.ShowResults(Result(), null);
                count(results());
            };
            phone.There = () => LaidOut(results()?.ContinueButton);
            phone.At = _ =>
            {
                if (results().Page == 1)
                    Tap(On(results().ContinueButton));
                UiButton b = results().Page == 2 ? second(results()) : results().ContinueButton;
                return LaidOut(b) ? b.worldBound.center : results().ContinueButton.worldBound.center;       // (LOBBY lies where CONTINUE was)
            };
            phone.Tapped = i =>
            {
                page2[i] = results().Page == 2;
                took[i] = counted() > 0;
            };
            yield return AllTheTaps();
            Assert.That(page2, Is.EqualTo(Counted(picture)), Told("CONTINUE", picture));
            Assert.That(took, Is.EqualTo(Counted(picture)), Told(what, picture));
        }

        [UnityTest]
        public IEnumerator TheGunPageAfterTheLoadingSendsNothingUnseen([Values(20, 500)] int picture)
        {
            var took = new bool[TAPS.Length];
            HUD hud = null;
            var fingers = new ScriptedTouchSource();
            phone = Phone.Make(picture);
            phone.Hud = fingers;
            phone.There = () => hud != null && hud.PickOpen;
            Vector2 at = default;
            phone.At = _ => at = hud.PickOpen ? hud.Panels.SelectRect().center : at;
            phone.Tapped = i => took[i] = !hud.PickOpen;
            yield return TheMatch(SceneNames.Arena, fingers, h => hud = h);
            yield return AllTheTaps();
            Assert.That(took, Is.EqualTo(Counted(picture)), Told("SELECT", picture));
        }

        /// <summary>The match of `scene` with the game's HUD on it, tapped by `fingers`.</summary>
        IEnumerator TheMatch(string scene, ScriptedTouchSource fingers, Action<HUD> made)
        {
            bool there = false;
            ArenaEntry.NewHud = parent =>
            {
                HUD hud = HUD.Create(parent, fingers, true, fonts);
                made(hud);
                there = true;
                return hud;
            };
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 20f;
            while (!there)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the scene's entry makes the match");
                yield return null;
            }
        }

        // ------------------------------------------------------------------ every other tap

        [UnityTest]
        public IEnumerator EveryOtherTapCountsAtOnce()
        {
            // the lobby's mode card opens its page in the very frame the lobby comes
            Lobby lobby = null;
            int starts = 0, modes = 0;
            phone = Phone.Make(500);
            phone.There = () =>
            {
                lobby = Entry<LobbyEntry>()?.View;
                if (!LaidOut(lobby?.ModeCard))
                    return false;
                lobby.StartButton.Pressed += () => starts++;
                lobby.ModeCard.Pressed += () => modes++;
                Tap(On(lobby.StartButton));
                Tap(On(lobby.ModeCard));
                return true;
            };
            phone.At = _ => new Vector2(-100f, -100f);
            phone.Tapped = _ => { };
            yield return TheScene(SceneNames.Lobby);
            yield return AllTheTaps();
            Assert.That((starts, modes), Is.EqualTo((0, 1)));
        }

        [UnityTest]
        public IEnumerator AGunsCardCountsAtOnce()
        {
            HUD hud = null;
            string before = "", after = "";
            var fingers = new ScriptedTouchSource();
            phone = Phone.Make(20);
            phone.Hud = fingers;
            phone.There = () => hud != null && hud.PickOpen;
            phone.At = i =>
            {
                if (i == 0)
                    before = hud.PickChoice;
                int other = hud.Panels.PickOptions.ToList().FindIndex(id => id != before);
                return hud.Panels.CardRect(other).center;
            };
            phone.Tapped = i => after = i == 0 ? hud.PickChoice : after;
            yield return TheMatch(SceneNames.Arena, fingers, h => hud = h);
            yield return AllTheTaps();
            Assert.That(after, Is.Not.EqualTo(before), "50 ms after the first tap");
            Assert.That(hud.PickOpen, Is.True, "a card sends nothing");
        }

        /// <summary>A finger that is still down from the page before, and moves on the new one long after: the Input System
        /// reports its press once more then.</summary>
        [UnityTest]
        public IEnumerator AFingerHeldSinceThePageBeforePressesNothing()
        {
            const int HELD = 3;             // (the phone's taps are finger 0's)
            yield return OwnScene.Only("FirstMomentTests.Before");
            UIDocument document = UiRoot.Create(new GameObject("before").AddComponent<Holder>());
            var button = new UiButton { text = "BEFORE" };
            UiKit.FullRect(button);
            document.rootVisualElement.Add(button);
            yield return null;
            Send(On(button), TouchPhase.Began, HELD);
            Lobby lobby = null;
            int starts = 0;
            phone = Phone.Make(20);
            phone.There = () =>
            {
                lobby = Entry<LobbyEntry>()?.View;
                if (!LaidOut(lobby?.StartButton))
                    return false;
                lobby.StartButton.Pressed += () => starts++;
                return true;
            };
            phone.At = _ => new Vector2(-100f, -100f);
            phone.Tapped = _ => { };
            SceneManager.LoadScene(SceneNames.Lobby, LoadSceneMode.Single);
            yield return AllTheTaps();
            Vector2 at = On(lobby.StartButton);
            Send(at, TouchPhase.Began, HELD);
            Send(at, TouchPhase.Ended, HELD);
            Assert.That(starts, Is.EqualTo(0), "the finger went down on the page before");
            Tap(at);
            Assert.That(starts, Is.EqualTo(1), "the next one counts");
        }

        [UnityTest]
        public IEnumerator ItsFrameAllocatesNothing([Values(SceneNames.Lobby, SceneNames.Arena)] string scene)
        {
            if (scene == SceneNames.Arena)
                yield return TheMatch(scene, new ScriptedTouchSource(), _ => { });
            else
                yield return TheScene(scene);
            FirstMoment moment = null;
            float until = Time.realtimeSinceStartup + 20f;
            while ((moment = Entry<FirstMoment>()) == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), scene + "'s entry has the rule");
                yield return null;
            }
            var frame = (Action)Delegate.CreateDelegate(typeof(Action), moment, "Update");
            for (int i = 0; i < 3; i++)
                frame();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
                frame();
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
        }
    }
}
