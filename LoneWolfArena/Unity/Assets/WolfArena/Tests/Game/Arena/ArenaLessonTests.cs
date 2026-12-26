// EditMode tests of the led first round (Arena.Lesson.cs): every step is ended by doing it and by nothing else, nothing of the round
// is counted or kept, a round lost comes again with an easier bot, the clock and the flood stand still, leaving it at any step and
// winning it both mean that it does not come by itself again, and the phone's own interruptions change nothing.
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class ArenaLessonTests
    {
        GameObject parent;
        Camera camera;
        GameState game;
        MatchHud hud;
        Pages pages;
        float scale3D;
        readonly List<Arena> arenas = new List<Arena>();

        /// The match's pages: the pause page as the real one opens and closes, and whether results were ever asked for.
        sealed class Pages : IMatchScreens
        {
            public int Results;
            Action closed;
            public bool PauseOpen { get; private set; }

            public void ShowResults(GDict result, Arena arena) => Results++;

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

            public void Back() => ClosePause();
            public void AppPaused() { }
        }

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            LessonStart.Take();
            LessonStart.TakeNext();
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            game.LoadAll();
            Services.Register<IAudio>(new MatchAudio());
            Services.Register(game);
            hud = new MatchHud();
            pages = new Pages();
            parent = new GameObject("ArenaLessonTests");
            camera = new GameObject("ArenaLessonTests camera", typeof(Camera)).GetComponent<Camera>();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void RemoveTheScene()
        {
            Time.timeScale = 1f;
            LessonStart.Take();
            LessonStart.TakeNext();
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

        Arena NewArena(bool lesson = true, bool practice = false, bool warmUp = false)
        {
            var a = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, practice, warmUp, lesson);
            a.Screens = pages;
            arenas.Add(a);
            return a;
        }

        static void Run(Arena a, double seconds)
        {
            for (double t = 0.0; t < seconds; t += FighterMotion.Dt)
            {
                a.Tick(FighterMotion.Dt);
                a.Player.Tick();
                a.Bot.Tick();
            }
        }

        // ---- what a player does to end each step

        static void WalkToTheMark(Arena a) =>
            a.Player.ResetForRound(a.transform.InverseTransformPoint(a.LessonGoal), a.Player.AimYaw);

        static double YawTo(Arena a)
        {
            GVec3 d = GodotSpace.ToGodot(a.transform.InverseTransformPoint(a.LessonGoal)) - GodotSpace.ToGodot(a.Player.transform.localPosition);
            return Math.Atan2(-d.x, -d.z);
        }

        static void LookAtTheDummy(Arena a) => a.Player.AimYaw = YawTo(a);

        static void ShootItDown(Arena a) => a.Bot.Die(a.Player);

        static void PutUpTheWall(Arena a) => a.Player.SetShields(a.Player.Shields - 1);

        /// The round led to the step `to`, each step before it done as a player does it.
        Arena At(LessonStep to)
        {
            Arena a = NewArena();
            Run(a, 0.1);
            for (int i = 0; i < 6 && a.LessonStep != to; i++)
                Do(a);
            Assert.That(a.LessonStep, Is.EqualTo(to));
            return a;
        }

        static void Do(Arena a)
        {
            switch (a.LessonStep)
            {
                case LessonStep.Move: WalkToTheMark(a); break;
                case LessonStep.Look: LookAtTheDummy(a); break;
                case LessonStep.Fire: ShootItDown(a); break;
                case LessonStep.Wall: PutUpTheWall(a); break;
                case LessonStep.Fight: ShootItDown(a); break;
            }
            Run(a, a.LessonStep == LessonStep.Fire || a.LessonStep == LessonStep.Wall ? Arena.LESSON_NEXT_S + 0.1 : 0.05);
        }

        string Everything() => GodotJson.Stringify(game.Profile) + "\n" + (game.LastResult == null ? "none" : GodotJson.Stringify(game.LastResult));

        // ------------------------------------------------------------------ the five steps

        [Test]
        public void TheStepsComeInTheirOrderAndEndInAWin()
        {
            Arena a = NewArena();
            var seen = new List<LessonStep> { a.LessonStep };
            Run(a, 0.1);
            for (int i = 0; i < 10 && a.LessonStep != LessonStep.Won; i++)
            {
                Do(a);
                if (a.LessonStep != seen.Last())
                    seen.Add(a.LessonStep);
            }
            Assert.That(seen, Is.EqualTo(new[] { LessonStep.Move, LessonStep.Look, LessonStep.Fire, LessonStep.Wall, LessonStep.Fight, LessonStep.Won }));
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.End));
            Assert.That(a.Winner, Is.SameAs(a.Player));
            Assert.That(a.EndTime, Is.LessThan(1.0));
            Run(a, 1.0);
            Assert.That(a.EndTime, Is.GreaterThan(0.9), "the last page counts from here");
        }

        [Test]
        public void ItBeginsAtOnceWithFreeHandsAndNoGunPage()
        {
            Arena a = NewArena();
            Assert.That(a.Lesson, Is.True);
            Assert.That(a.Practice, Is.False);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "no countdown");
            Assert.That(a.Player.AwaitingPick, Is.False, "no gun page");
            Assert.That(a.Player.Frozen, Is.False);
            Assert.That(a.Player.HoldFire, Is.False);
            Assert.That(a.PickedWeapon, Is.EqualTo(Weapons.DEFAULT_PICK));
            Assert.That(a.Bot.Frozen, Is.True, "nobody shoots at him while he learns");
            Assert.That(a.Bot.HoldFire, Is.True);
            float far = (a.LessonGoal - a.Player.transform.position).magnitude;
            Assert.That(far, Is.InRange(3.5f, 8f), "the mark lies a few steps ahead");
            Vector3 way = a.LessonGoal - a.Player.transform.position;
            Assert.That(Vector3.Angle(new Vector3(way.x, 0f, way.z), GodotSpace.ToUnity(new GVec3(-Mathf.Sin((float)a.Player.AimYaw), 0f, -Mathf.Cos((float)a.Player.AimYaw)))),
                Is.LessThan(45f), "in front of him");
        }

        [Test]
        public void NothingEndsAStepButDoingIt([Values(LessonStep.Move, LessonStep.Look, LessonStep.Fire, LessonStep.Wall)] LessonStep step)
        {
            Arena a = At(step);
            Run(a, 30.0);
            Assert.That(a.LessonStep, Is.EqualTo(step), "half a minute of nothing");
            Assert.That(a.LessonWait, Is.GreaterThan(29.0));
            Assert.That(a.Player.Alive, Is.True);
        }

        [Test]
        public void ComingNearerBeginsTheWaitAgain()
        {
            Arena a = At(LessonStep.Move);
            Run(a, 5.0);
            Assert.That(a.LessonWait, Is.GreaterThan(4.5));
            Vector3 here = a.Player.transform.localPosition;
            a.Player.ResetForRound(Vector3.Lerp(here, a.transform.InverseTransformPoint(a.LessonGoal), 0.4f), a.Player.AimYaw);
            Run(a, 0.05);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Move));
            Assert.That(a.LessonWait, Is.LessThan(0.2), "he is on his way: no hand shows him what he does");
        }

        [Test]
        public void TheDummyStandsBesideHisViewAndTheSideSaysWhere()
        {
            Arena a = At(LessonStep.Look);
            double off = Math.IEEERemainder(YawTo(a) - a.Player.AimYaw, 2.0 * Math.PI);
            Assert.That(Math.Abs(off), Is.GreaterThan(20.0 * Math.PI / 180.0), "he has to turn");
            Assert.That(a.LessonSide, Is.EqualTo(off > 0.0 ? -1 : 1), "a yaw to the left is positive");
            Assert.That(a.Bot.DisplayName, Is.EqualTo(Arena.DUMMY_NAME));
            Assert.That((a.Bot.transform.position - a.LessonGoal).magnitude, Is.LessThan(0.2f));
        }

        [Test]
        public void TheDummyThatFallsEarlyIsAStepDone()
        {
            Arena a = At(LessonStep.Look);
            ShootItDown(a);
            Run(a, Arena.LESSON_NEXT_S + 0.1);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Wall), "he found it and fired: he knows both");
        }

        [Test]
        public void ThereIsAlwaysAWallToPutUpAndAmmunitionToFire()
        {
            Arena a = NewArena();
            Run(a, 0.1);
            a.Player.SetShields(0);
            WalkToTheMark(a);
            Run(a, 0.05);
            LookAtTheDummy(a);
            Run(a, 0.05);
            ShootItDown(a);
            Run(a, Arena.LESSON_NEXT_S + 0.1);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Wall));
            Assert.That(a.Player.Shields, Is.GreaterThan(0), "he used them all before: one more");
            PutUpTheWall(a);
            Run(a, 0.05);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Wall), "a moment to see it stand");
            Run(a, Arena.LESSON_NEXT_S);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Fight));
        }

        // ------------------------------------------------------------------ the fight

        [Test]
        public void TheBotComesFromAfarAtItsFullHealthAndMayFire()
        {
            Arena a = At(LessonStep.Fight);
            Assert.That(a.Bot.Alive, Is.True);
            Assert.That(a.Bot.Frozen, Is.False);
            Assert.That(a.Bot.HoldFire, Is.False);
            Assert.That(a.Bot.Hp, Is.EqualTo(FighterRules.MAX_HP).Within(0.01));
            Assert.That(a.Player.Hp, Is.EqualTo(FighterRules.MAX_HP).Within(0.01));
            Assert.That(a.Bot.DisplayName, Is.Not.EqualTo(Arena.DUMMY_NAME));
            Assert.That((a.Bot.transform.position - a.Player.transform.position).magnitude, Is.GreaterThan(8f));
        }

        /// Its page says 1 EASY BOT: who plays it again with HARD bots set meets the first bot too.
        [Test]
        public void TheBotIsTheFirstOneWhateverHeHasSet([Values(0, 2)] int set)
        {
            game.PickBotLevel(set);
            Assert.That(At(LessonStep.Fight).Bot.Level, Is.SameAs(BotRules.FIRST));
        }

        [Test]
        public void ALostFightComesAgainWithAnEasierBot()
        {
            Arena a = At(LessonStep.Fight);
            var hp = new List<double> { a.Bot.Hp };
            for (int i = 0; i < 5; i++)
            {
                a.Player.Die(a.Bot);
                Assert.That(a.LessonAgain, Is.True);
                Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "no defeat page");
                Run(a, 0.2);
                Assert.That(a.Bot.HoldFire, Is.True, "nobody shoots at who is down");
                a.Tick(Arena.LESSON_AGAIN_S);
                Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Fight));
                Assert.That(a.LessonAgain, Is.False);
                Assert.That(a.Player.Alive, Is.True);
                Assert.That(a.Player.Hp, Is.EqualTo(FighterRules.MAX_HP).Within(0.01));
                Assert.That((a.Player.transform.localPosition - a.Map.SpawnA).magnitude, Is.LessThan(0.1f));
                hp.Add(a.Bot.Hp);
            }
            for (int i = 1; i < hp.Count; i++)
                Assert.That(hp[i], Is.LessThanOrEqualTo(hp[i - 1]));
            Assert.That(hp[1], Is.EqualTo(FighterRules.MAX_HP * Arena.LESSON_EASIER).Within(0.01));
            Assert.That(hp.Last(), Is.EqualTo(FighterRules.MAX_HP * Arena.LESSON_LEAST).Within(0.01), "and not less than that");
            Assert.That(pages.Results, Is.Zero);
        }

        [Test]
        public void HisOwnGrenadeBeforeTheFightOnlyBeginsTheStepAgain([Values(LessonStep.Look, LessonStep.Fire, LessonStep.Wall)] LessonStep step)
        {
            Arena a = At(step);
            a.Player.Die(null);
            Assert.That(a.LessonAgain, Is.True);
            a.Tick(Arena.LESSON_AGAIN_S + 0.01);
            Assert.That(a.LessonStep, Is.EqualTo(step));
            Assert.That(a.Player.Alive, Is.True);
            Assert.That(a.LessonAgain, Is.False);
        }

        [Test]
        public void TheClockAndTheFloodStandStill()
        {
            Arena a = NewArena();
            double left = a.TimeLeft;
            Run(a, 40.0);
            Assert.That(a.TimeLeft, Is.EqualTo(left));
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "no time-out");
            Assert.That(a.ZoneWall.Visible, Is.False);
            Assert.That(a.Player.Hp, Is.EqualTo(FighterRules.MAX_HP).Within(0.01), "nothing takes his health");
        }

        // ------------------------------------------------------------------ nothing of it counts, and it does not come again by itself

        [Test]
        public void ThePlayedRoundLeavesNoMatchNoRecordAndNoPoints()
        {
            string before = Everything();
            Arena a = At(LessonStep.Fight);
            a.Player.Die(a.Bot);
            a.Tick(Arena.LESSON_AGAIN_S + 0.01);
            ShootItDown(a);
            Run(a, 8.0);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Won));
            Assert.That(pages.Results, Is.Zero, "its own last page, not a match's results");
            Assert.That(a.Counted, Is.False);
            Assert.That(game.Profile["lesson_done"], Is.EqualTo(true));
            game.Profile.Erase("lesson_done");
            Assert.That(Everything(), Is.EqualTo(before), "the rest of the profile and the last result are what they were");
        }

        [Test]
        public void LeavingAtAnyStepMeansItIsDone([Values(LessonStep.Move, LessonStep.Look, LessonStep.Fire, LessonStep.Wall, LessonStep.Fight)] LessonStep step)
        {
            Assert.That(game.LessonDue(), Is.True, "a new player");
            Arena a = At(step);
            Assert.That(game.LessonDue(), Is.True, "not before he leaves it");
            int asked = 0;
            a.LessonBack = () => asked++;
            a.GoBack();
            Assert.That(asked, Is.EqualTo(1), "Android back goes where SKIP goes");
            a.StandStill();
            a.LessonIsOver();
            Assert.That(game.LessonDue(), Is.False);
            Run(a, 0.5);
        }

        [Test]
        public void QuitMatchOnThePausePageMeansItToo()
        {
            Arena a = At(LessonStep.Fire);
            a.OpenPause();
            Assert.That(pages.PauseOpen, Is.True);
            int asked = 0;
            a.LessonBack = () => asked++;
            a.GoBack();
            Assert.That(asked, Is.Zero, "the open page takes it first");
            Assert.That(pages.PauseOpen, Is.False);
            a.RecordLeft();                     // (what QUIT MATCH does, then the hold until the lobby stands)
            a.HoldForLeave();
            Assert.That(game.LessonDue(), Is.False);
            Assert.That(GV.Int(game.Profile.Get("matches")), Is.Zero, "no defeat for it");
        }

        [Test]
        public void TheAppInTheBackgroundAndBackGoesOnWhereItWas()
        {
            Arena a = At(LessonStep.Fire);
            a.AppPaused();
            a.ClosePause();
            Run(a, 0.2);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Fire));
            Assert.That(a.Player.Frozen, Is.False);
            Assert.That(game.LessonDue(), Is.True, "he did not leave it");
            ShootItDown(a);
            Run(a, Arena.LESSON_NEXT_S + 0.1);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Wall));
        }

        [Test]
        public void EveryOtherMatchIsNone()
        {
            Arena a = NewArena(lesson: false);
            Assert.That(a.Lesson, Is.False);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.None));
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            Arena dummy = NewArena(lesson: true, practice: true);
            Assert.That(dummy.Lesson, Is.False, "TRAINING's dummy stays what it is");
            a.LessonIsOver();
            Assert.That(game.LessonDue(), Is.True, "and no other match ends it");
        }

        [Test]
        public void AnAskIsTakenOnce()
        {
            Assert.That(LessonStart.Take(), Is.False);
            LessonStart.Ask(true);
            Assert.That(LessonStart.Asked, Is.True);
            Assert.That(LessonStart.Take(), Is.True);
            Assert.That(LessonStart.Take(), Is.False);
            Assert.That(LessonStart.ByPlay, Is.True, "SKIP still knows who sent him");
            LessonStart.Ask(false);
            Assert.That(LessonStart.ByPlay, Is.False);
            LessonStart.Take();
            LessonStart.Next(LessonAfter.RealPlayer);
            Assert.That(LessonStart.TakeNext(), Is.EqualTo(LessonAfter.RealPlayer));
            Assert.That(LessonStart.TakeNext(), Is.EqualTo(LessonAfter.Nothing));
        }

        [Test]
        public void ATickAllocatesNothing()
        {
            Arena a = At(LessonStep.Move);
            Run(a, 0.5);
            QuietFrame.AllocatesNothing(() => { for (int i = 0; i < 60; i++) a.Tick(FighterMotion.Dt); }, "a second of the way to the mark");
            WalkToTheMark(a);
            Run(a, 0.5);
            Assert.That(a.LessonStep, Is.EqualTo(LessonStep.Look));
            QuietFrame.AllocatesNothing(() => { for (int i = 0; i < 60; i++) a.Tick(FighterMotion.Dt); }, "a second of looking for the dummy");
        }
    }
}
