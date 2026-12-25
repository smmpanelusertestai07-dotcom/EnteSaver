// search lane, tests only: Assets/WolfArena/Tests/Game/Arena/ArenaWarmUpTests.cs (EditMode, WolfArena.Game.Tests).
// A warm-up's match (Arena.WarmUp): the match against the bot as ever, its rounds, its clock and its results, but it counts for
// nothing: no match played, no win, no XP, nothing in HISTORY, no last result, whether it is won, lost, quit in its middle or
// ended with the app going to the background; its bot is NORMAL at the most; and the match that stands still for the real one
// (StandStill): nobody moves, no round, no results, no pause page any more.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public class ArenaWarmUpTests
    {
        GameObject parent;
        Camera camera;
        GameState game;
        MatchHud hud;
        Screens screens;
        float scale3D;
        readonly List<Arena> arenas = new List<Arena>();

        sealed class Screens : IMatchScreens
        {
            public GDict Shown;
            public int Results;
            Action closed;
            public bool PauseOpen { get; private set; }

            public void ShowResults(GDict result, Arena arena)
            {
                Shown = result;
                Results++;
            }

            public void OpenPause(Arena arena, Action whenClosed)
            {
                PauseOpen = true;
                closed = whenClosed;
            }

            public void ClosePause()
            {
                if (!PauseOpen)
                    return;
                PauseOpen = false;
                closed?.Invoke();
            }

            public void Back() { }
            public void AppPaused() { }
        }

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            game.LoadAll();
            Services.Register<IAudio>(new MatchAudio());
            Services.Register(game);
            hud = new MatchHud();
            screens = new Screens();
            parent = new GameObject("ArenaWarmUpTests");
            camera = new GameObject("ArenaWarmUpTests camera", typeof(Camera)).GetComponent<Camera>();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void RemoveTheScene()
        {
            Time.timeScale = 1f;
            foreach (Arena a in arenas)
            {
                if (a.Map is IDisposable map)
                    map.Dispose();
                a.ZoneWall?.Dispose();
            }
            arenas.Clear();
            foreach (var r in parent.GetComponentsInChildren<Renderer>(true))
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
        }

        Arena NewArena(bool warmUp = true, bool practice = false)
        {
            var a = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, practice, warmUp);
            a.Screens = screens;
            arenas.Add(a);
            return a;
        }

        static void ToTheFight(Arena a)
        {
            a.PrepLeft = 0.5 * FighterMotion.Dt;
            a.Tick(FighterMotion.Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
        }

        /// The match played to its results, every round won (or lost) by the time-out.
        void PlayToTheResults(Arena a, bool win)
        {
            for (int i = 0; i < 20 && a.Phase != ArenaPhase.End; i++)
            {
                if (a.Phase != ArenaPhase.Fight)
                    ToTheFight(a);
                a.Timeout(win ? 150.0 : 50.0, 100.0);
                for (int f = 0; f < 2000 && a.Phase == ArenaPhase.Break; f++)
                    a.Tick(FighterMotion.Dt);
            }
            for (int i = 0; i < 2000 && screens.Results == 0; i++)
                a.Tick(FighterMotion.Dt);
            Assert.That(screens.Results, Is.EqualTo(1));
        }

        /// The player's profile and the last result, as text.
        string Everything() => GodotJson.Stringify(game.Profile) + "\n" + (game.LastResult == null ? "none" : GodotJson.Stringify(game.LastResult));

        [Test]
        public void AWarmUpCountsForNothing([Values(true, false)] bool win)
        {
            game.PickBotLevel(1);           // (past his first steps: those count a round won, ArenaFirstBotTests)
            string before = Everything();
            Arena a = NewArena();
            Assert.That(a.WarmUp, Is.True);
            Assert.That(a.Practice, Is.False, "against the bot, not the target dummy");
            PlayToTheResults(a, win);
            Assert.That(a.Counted, Is.False);
            Assert.That(screens.Shown["won"], Is.EqualTo(win), "its own result card says who won");
            Assert.That(screens.Shown["xp"], Is.EqualTo(0L));
            Assert.That(screens.Shown["score_player"], Is.EqualTo(win ? (long)a.RoundsToWin : 0L), "first to the same rounds as ever");
            Assert.That(Everything(), Is.EqualTo(before), "no match played, no win, no XP, no HISTORY, no last result");
        }

        [Test]
        public void ThePracticeMatchAgainstTheBotStillCounts()
        {
            Arena a = NewArena(warmUp: false);
            Assert.That(a.WarmUp, Is.False);
            PlayToTheResults(a, true);
            Assert.That(a.Counted, Is.True);
            Assert.That(game.Profile["matches"], Is.EqualTo(1L));
            Assert.That(game.Profile["wins"], Is.EqualTo(1L));
            Assert.That(GV.Int(screens.Shown["xp"]), Is.GreaterThan(0L));
        }

        [Test]
        public void QuittingAWarmUpIsNotADefeat()
        {
            string before = Everything();
            Arena a = NewArena();
            ToTheFight(a);
            a.OnFighterDied(a.Player, a.Bot, false);
            a.RecordLeft();                                           // (the pause page's QUIT MATCH)
            Assert.That(Everything(), Is.EqualTo(before));
        }

        [Test]
        public void AWarmUpDecidedAsTheAppGoesToTheBackgroundIsNotRecordedEither()
        {
            game.PickBotLevel(1);
            string before = Everything();
            Arena a = NewArena();
            for (int i = 0; i < 20 && a.Phase != ArenaPhase.End; i++)
            {
                if (a.Phase != ArenaPhase.Fight)
                    ToTheFight(a);
                a.Timeout(150.0, 100.0);
                for (int f = 0; f < 2000 && a.Phase == ArenaPhase.Break; f++)
                    a.Tick(FighterMotion.Dt);
            }
            a.AppPaused();
            Assert.That(a.Result.IsEmpty(), Is.False, "decided");
            Assert.That(Everything(), Is.EqualTo(before));
        }

        [Test]
        public void ItsBotIsNormalAtTheMost([Values(0, 1, 2)] int setting)
        {
            game.PickBotLevel(setting);
            Arena a = NewArena();
            Assert.That(a.Bot.Difficulty, Is.EqualTo((long)Math.Min(setting, 1)));
            ToTheFight(a);
            PlayToTheResults(a, true);
            Assert.That(screens.Shown["difficulty"], Is.EqualTo(GameState.DIFFICULTY_NAMES[Math.Min(setting, 1)]), "and its results name that level");
            Assert.That(game.Settings["difficulty"], Is.EqualTo((long)setting), "the player's own setting stays");
            Arena counted = NewArena(warmUp: false);
            Assert.That(counted.Bot.Difficulty, Is.EqualTo((long)setting), "a practice match: as he set it");
        }

        [Test]
        public void ItsBotSaysThatItIsOne()
        {
            Assert.That(NewArena().Bot.DisplayName, Does.StartWith("BOT "));
        }

        [Test]
        public void TheTargetDummyIsNoWarmUp()
        {
            Arena a = NewArena(practice: true);
            Assert.That(a.Practice, Is.True);
            Assert.That(a.WarmUp, Is.False);
        }

        // ------------------------------------------------------------------------------------- the real match is there

        [Test]
        public void StandStillStopsTheFightWhereItIs()
        {
            Arena a = NewArena();
            ToTheFight(a);
            a.Player.SetFiring(true);
            a.Player.MoveDir = Vector2.up;
            for (int i = 0; i < 30; i++)
                a.Tick(FighterMotion.Dt);
            hud.Calls.Clear();
            a.StandStill();
            Assert.That(hud.Calls, Does.Contain("ReleaseAll"), "the controls let go");
            Assert.That(a.Player.Frozen && a.Bot.Frozen, Is.True);
            Assert.That(a.Paused, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            Vector3 me = a.Player.transform.position, bot = a.Bot.transform.position;
            double left = a.TimeLeft;
            for (int i = 0; i < 6000; i++)
                a.Tick(FighterMotion.Dt);
            Assert.That(a.TimeLeft, Is.EqualTo(left), "the clock stands");
            Assert.That(a.Player.transform.position, Is.EqualTo(me));
            Assert.That(a.Bot.transform.position, Is.EqualTo(bot));
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "no round ends any more");
            a.GoBack();
            a.AppPaused();
            a.OpenPause();
            Assert.That(screens.PauseOpen, Is.False, "no page of this match opens any more");
            hud.Calls.Clear();
            a.StandStill();
            Assert.That(hud.Calls, Is.Empty, "once");
        }

        [Test]
        public void StandStillClosesThePausePageAndTheMatchStaysStill()
        {
            Arena a = NewArena();
            ToTheFight(a);
            a.OpenPause();
            Assert.That(screens.PauseOpen, Is.True);
            a.StandStill();
            Assert.That(screens.PauseOpen, Is.False);
            Assert.That(a.Paused, Is.True, "closing the page does not start the match again");
            Assert.That(Time.timeScale, Is.EqualTo(0f));
        }

        [Test]
        public void StandStillAfterTheLastRoundOpensNoResults()
        {
            Arena a = NewArena();
            for (int i = 0; i < 20 && a.Phase != ArenaPhase.End; i++)
            {
                if (a.Phase != ArenaPhase.Fight)
                    ToTheFight(a);
                a.Timeout(150.0, 100.0);
                for (int f = 0; f < 2000 && a.Phase == ArenaPhase.Break; f++)
                    a.Tick(FighterMotion.Dt);
            }
            a.StandStill();
            for (int i = 0; i < 3000; i++)
                a.Tick(FighterMotion.Dt);
            Assert.That(screens.Results, Is.EqualTo(0));
        }
    }
}
