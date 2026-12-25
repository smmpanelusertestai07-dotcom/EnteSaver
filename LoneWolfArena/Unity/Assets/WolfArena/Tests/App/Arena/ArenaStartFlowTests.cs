using System;
using System.Collections;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/sp-start; the audit's "solo offline 1 v 1 against the bot"): the lobby's way into the Arena scene
    /// through the app's own scene flow, as a player takes it: game.gd goto_lobby (SceneFlow), lobby.gd _start or
    /// start_practice, the match card (loading.gd start_match), game.gd goto_arena, then arena.gd _ready's practice =
    /// Game.practice and not online (ArenaEntry.PracticeToPlay). START on TRAINING GROUND SOLO plays the 1 v 1 against
    /// the bot, counted as its first fight begins, with the zone's wall up, even when a TRAINING match before it left
    /// GameState.Practice on (the lobby clears it as it opens); the mode page's TRAINING button plays the target dummy,
    /// never counted. The scene loaded on its own (no GameState: the arena's scene tests) still plays the dummy.
    /// </summary>
    public class ArenaStartFlowTests
    {
        const float SceneWaitS = 20f;       // (the match card is up MATCH_MIN_S, MATCH_MAX_S at the latest)
        const float NavWaitS = 30f;

        string folder;
        GameState game;
        ArenaEntry entry;
        Func<Transform, IHud> hudBefore;

        // Services has no single Unregister: the tests' reset (PLAN 2.2), as TeamOfflineCheckTests'; the next AppRoot.Start
        // registers again.
        static void ResetServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [SetUp]
        public void OnlyTheTestsServices()
        {
            hudBefore = ArenaEntry.NewHud;
            ArenaEntry.NewHud = null;       // (no HUD: the temporary touch driver; what the arena plays is what this checks)
            entry = null;
            ResetServices();
            UiServices.Register();          // (the lobby's and the match card's fonts, as the Bootstrap's services have them)
            folder = PlatformTestKit.NewFolder();
            game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();                 // (a running game's settings and profile, on this test's own folder)
            game.Profile["name"] = "TESTER";
            game.Profile["name_set"] = true;      // (a player who set a name: no name dialog over the lobby)
            game.Profile["lesson_done"] = true;    // (and the led first round behind him: START does what the mode card says)
            Services.Register(game);
            Services.Register<ISceneFlow>(new SceneFlow());
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            Time.timeScale = 1f;
            if (entry != null)
                Object.Destroy(entry.gameObject);       // the match goes with its scene's entry (nothing plays on)
            entry = null;
            yield return null;
            // the match's scene (the game's own: Lobby, Loading or Arena) goes before the services do, so nothing in it
            // asks for them afterwards; a test that opened none leaves the scene it found
            Scene was = SceneManager.GetActiveScene();
            if (was.IsValid() && was.isLoaded && Array.IndexOf(SceneNames.All, was.name) >= 0)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("ArenaStartFlowTests.Empty "
                    + Time.frameCount.ToString(CultureInfo.InvariantCulture)));
                yield return SceneManager.UnloadSceneAsync(was);
            }
            NavMesh.RemoveAllNavMeshData();
            ArenaEntry.NewHud = hudBefore;
            ResetServices();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        /// <summary>game.gd goto_lobby (SceneFlow.GotoLobby: the Lobby scene in place of this one), then its screen.</summary>
        static IEnumerator OpenTheLobby(Action<Lobby> found)
        {
            Services.Get<ISceneFlow>().GotoLobby();
            float until = Time.realtimeSinceStartup + SceneWaitS;
            LobbyEntry lobby;
            while ((lobby = Object.FindAnyObjectByType<LobbyEntry>()) == null || lobby.View == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "SceneFlow.GotoLobby opens the lobby");
                yield return null;
            }
            found(lobby.View);
        }

        /// <summary>The match card done (SceneFlow.GotoArena): the Arena scene's entry and its match.</summary>
        IEnumerator WaitForTheArena()
        {
            float until = Time.realtimeSinceStartup + SceneWaitS;
            while ((entry = Object.FindAnyObjectByType<ArenaEntry>()) == null || entry.Arena == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the match card goes on to the Arena scene");
                yield return null;
            }
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Arena), "the 1 vs 1's scene (no team match)");
        }

        /// <summary>The map's navigation baked, the prep shortened (a test may: as ArenaPracticeSceneTests), then round
        /// 1's fight.</summary>
        static IEnumerator ToTheFight(Arena arena)
        {
            float until = Time.realtimeSinceStartup + NavWaitS;
            while (!arena.NavReady && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(arena.NavReady, Is.True, "the map's navigation baked within 30 s");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            for (int i = 0; i < 30 && arena.Phase != ArenaPhase.Fight; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "round 1's fight");
            Assert.That(arena.RoundIndex, Is.EqualTo(1));
        }

        static long Matches(GameState g) => GV.Int(g.Profile.Get("matches", 0L));

        [UnityTest]
        public IEnumerator StartOnTrainingGroundSoloPlaysTheCountedMatchAgainstTheBot()
        {
            game.Practice = true;           // (a TRAINING match before this one left it on)
            Lobby lobby = null;
            yield return OpenTheLobby(l => lobby = l);
            Assert.That(game.Practice, Is.False, "the lobby clears the TRAINING button's choice as it opens (lobby.gd _ready)");
            Assert.That(game.Mode, Is.EqualTo("training"), "TRAINING GROUND on the mode card (a new player's)");
            Assert.That(game.TeamSize, Is.EqualTo(1), "SOLO");
            Assert.That(lobby.StartButton.Disabled, Is.False);
            lobby.PressStart();
            Assert.That(lobby.Match, Is.Not.Null, "the match card over the lobby (load_match)");
            yield return WaitForTheArena();

            Arena arena = entry.Arena;
            Assert.That(arena.Practice, Is.False, "START plays the TRAINING GROUND against the bot, not the target dummy");
            Assert.That(arena.Online, Is.False);
            Assert.That(arena.Mode, Is.EqualTo("training"));
            Assert.That(arena.Bot.DisplayName, Is.Not.EqualTo(Arena.DUMMY_NAME), "a bot with a name of its own");
            Assert.That(arena.Counted, Is.False, "not counted before its first fight");
            Assert.That(Matches(game), Is.EqualTo(0));

            yield return ToTheFight(arena);
            Assert.That(arena.Counted, Is.True, "counted as round 1's fight begins (Game.count_match)");
            Assert.That(Matches(game), Is.EqualTo(1), "the profile counts the match");
            Assert.That(arena.ZoneWall.Visible, Is.True, "the zone's wall in a counted fight");
            Assert.That(arena.TimeLeft, Is.GreaterThan(0.0).And.LessThanOrEqualTo(arena.RoundTime()), "the round's clock counts down");
        }

        [UnityTest]
        public IEnumerator TheTrainingButtonPlaysTheTargetDummyNeverCounted()
        {
            Lobby lobby = null;
            yield return OpenTheLobby(l => lobby = l);
            lobby.StartPractice();
            Assert.That(game.Practice, Is.True, "the TRAINING button's match (start_practice)");
            yield return WaitForTheArena();

            Arena arena = entry.Arena;
            Assert.That(arena.Practice, Is.True, "TRAINING plays the target dummy");
            Assert.That(arena.Bot.DisplayName, Is.EqualTo(Arena.DUMMY_NAME));
            yield return ToTheFight(arena);
            Assert.That(arena.Counted, Is.False, "never counted");
            Assert.That(Matches(game), Is.EqualTo(0));
            Assert.That(arena.ZoneWall.Visible, Is.False, "no zone against the dummy");
        }

        [UnityTest]
        public IEnumerator TryItPlaysTheTargetDummyWithThatGunAndComesBackToIt()
        {
            game.Settings["last_pick"] = "smg";
            Lobby lobby = null;
            yield return OpenTheLobby(l => lobby = l);
            GunsPage.Open(lobby, "sniper").TryIt();
            yield return WaitForTheArena();
            Arena arena = entry.Arena;
            Assert.That(arena.Practice, Is.True);
            Assert.That(arena.Player.Gun().Def.Id, Is.EqualTo("sniper"), "in hand from the first moment");
            Assert.That(arena.PickedWeapon, Is.EqualTo("sniper"), "no gun pick");
            Assert.That(game.TryGun, Is.Empty, "taken");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("smg"), "the own pick stays");
            Object.Destroy(entry.gameObject);
            entry = null;
            yield return OpenTheLobby(l => lobby = l);
            Assert.That(GunsPage.Of(lobby)?.Gun, Is.EqualTo("sniper"), "back at the same gun");
            Object.Destroy(Object.FindAnyObjectByType<LobbyEntry>().gameObject);
            yield return null;                          // (this lobby is gone: the next one is found)
            yield return OpenTheLobby(l => lobby = l);
            Assert.That(GunsPage.Of(lobby), Is.Null, "once");
        }

        [Test]
        public void TheArenaPlaysWhatTheGameChoseAndTheSceneAloneTheDummy()
        {
            game.Practice = false;
            Assert.That(ArenaEntry.PracticeToPlay(), Is.False, "Game.practice off: the bot");
            game.Practice = true;
            Assert.That(ArenaEntry.PracticeToPlay(), Is.True, "Game.practice on: the target dummy");
            ResetServices();
            Assert.That(ArenaEntry.PracticeToPlay(), Is.True, "no GameState (the scene loaded on its own): the target dummy");
        }
    }
}
