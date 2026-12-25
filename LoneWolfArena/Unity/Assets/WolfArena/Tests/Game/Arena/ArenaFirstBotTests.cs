// Small lane, tests only: which bots a new player meets (Core.Rules/BotLadder.cs in the arena): the first bot until he has won three
// rounds against bots, in a match or a warm-up, then EASY until his first match won, then his setting; in DUO / SQUAD the other
// side's are the first ones, his mates are EASY; the target dummy counts nothing.
using System;
using System.Collections.Generic;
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
    public class ArenaFirstBotTests
    {
        GameObject parent;
        Camera camera;
        GameState game;
        float scale3D;
        readonly List<Arena> arenas = new List<Arena>();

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
            parent = new GameObject("ArenaFirstBotTests");
            camera = new GameObject("ArenaFirstBotTests camera", typeof(Camera)).GetComponent<Camera>();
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

        Arena NewArena(bool warmUp = false, bool practice = false)
        {
            var a = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, new MatchHud(), practice, warmUp);
            arenas.Add(a);
            return a;
        }

        Arena NewTeam(int size)
        {
            GDict match = TeamRules.OfflineMatch(size, "training", (int)GV.Int(game.Settings["difficulty"]), "ROOKIE", "default");
            Arena a = Arena.CreateTeam(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, match, new MatchHud());
            arenas.Add(a);
            return a;
        }

        static void ToTheFight(Arena a)
        {
            a.PrepLeft = 0.5 * FighterMotion.Dt;
            a.Tick(FighterMotion.Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
        }

        /// One round won (or lost) by the time-out, then on to the next one's start.
        static void Round(Arena a, bool win)
        {
            ToTheFight(a);
            a.Timeout(win ? 150.0 : 50.0, 100.0);
            for (int f = 0; f < 2000 && a.Phase == ArenaPhase.Break; f++)
                a.Tick(FighterMotion.Dt);
        }

        [Test]
        public void ThreeRoundsWonAndTheFirstBotStepsAside([Values(false, true)] bool warmUp)
        {
            Arena a = NewArena(warmUp);
            Assert.That(a.Bot.Level, Is.SameAs(BotRules.FIRST), "a new player meets the first bot");
            Assert.That(a.Bot.Difficulty, Is.EqualTo(0L), "which is an EASY one everywhere else");
            Round(a, false);
            Assert.That(a.Bot.Level, Is.SameAs(BotRules.FIRST), "a round lost counts nothing");
            Round(a, true);
            Round(a, true);
            Assert.That(a.Bot.Level, Is.SameAs(BotRules.FIRST), "two won");
            Round(a, true);
            Assert.That(a.Bot.Level, Is.SameAs(BotRules.DIFF[0]), "three won: EASY from the next round on");
            Assert.That(NewArena(warmUp).Bot.Level, Is.SameAs(BotRules.DIFF[0]), "and in the next match");
        }

        [Test]
        public void TheFirstMatchWonBringsTheLevelOfTheSetting()
        {
            game.CountMatch("training");
            game.RecordMatch(new GDict { { "won", true }, { "mode_id", "training" } });
            Assert.That(NewArena().Bot.Level, Is.SameAs(BotRules.DIFF[1]), "NORMAL");
        }

        [Test]
        public void ALevelHePickedIsTheOneHeGets([Values(0, 1, 2)] int level)
        {
            game.PickBotLevel(level);
            Assert.That(NewArena().Bot.Level, Is.SameAs(BotRules.DIFF[level]));
        }

        [Test]
        public void TheDummyCountsNothing()
        {
            Arena a = NewArena(practice: true);
            ToTheFight(a);
            a.EndRound(a.Player);
            Assert.That(game.Profile.Has("bot_rounds"), Is.False);
        }

        [Test]
        public void InATeamTheOtherSidesBotsAreTheFirstOnes([Values(2, 4)] int size)
        {
            Arena a = NewTeam(size);
            int foes = 0, mates = 0;
            foreach (Bot b in parent.GetComponentsInChildren<Bot>())
            {
                if (b.Team == a.MyTeam)
                    mates++;
                else
                    foes++;
                Assert.That(b.Level, Is.SameAs(b.Team == a.MyTeam ? BotRules.DIFF[0] : BotRules.FIRST), b.DisplayName);
            }
            Assert.That(mates == size - 1 && foes == size, Is.True, "his mates are EASY, the others the first bot");
            game.PickBotLevel(1);
            foreach (Bot b in NewTeam(size).GetComponentsInChildren<Bot>())
                Assert.That(b.Level, Is.SameAs(BotRules.DIFF[1]), "NORMAL once he picks it: " + b.DisplayName);
        }
    }
}
