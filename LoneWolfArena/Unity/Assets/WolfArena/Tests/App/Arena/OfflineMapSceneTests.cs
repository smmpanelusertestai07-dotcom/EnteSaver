// Tests only: Assets/WolfArena/Tests/App/Arena/OfflineMapSceneTests.cs (PlayMode, WolfArena.App.Tests). WHICH HALL a match on this
// phone alone is played in (GameMaps.ToPlay): TRAINING GROUND in the one picked for it (GameState.TrainingMap), every other in
// the first. And that the scene which opens stands on it: the map, the boxes its fighters move through, the player at that
// map's start.
using System;
using System.Collections;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class OfflineMapSceneTests
    {
        string folder;
        GameState game;
        Func<Transform, IHud> hudBefore;

        static void ResetServices()
        {
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [SetUp]
        public void SetUp()
        {
            hudBefore = ArenaEntry.NewHud;
            ArenaEntry.NewHud = null;
            ResetServices();
            UiServices.Register();
            folder = PlatformTestKit.NewFolder();
            game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();
            Services.Register(game);
        }

        [UnityTearDown]
        public IEnumerator PutBack()
        {
            Scene was = SceneManager.GetActiveScene();
            if (was.name == SceneNames.Arena || was.name == SceneNames.TeamArena)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("OfflineMapSceneTests.Empty " + Time.frameCount.ToString(CultureInfo.InvariantCulture)));
                yield return SceneManager.UnloadSceneAsync(was);
            }
            NavMesh.RemoveAllNavMeshData();
            GameMaps.Create(Maps.First).Dispose();          // (the first hall's row of the look again)
            ArenaEntry.NewHud = hudBefore;
            ResetServices();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        static IEnumerator Open(string scene, Func<Arena> arenaOf, Action<Arena> found)
        {
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 30f;
            Arena arena;
            while ((arena = arenaOf()) == null)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), scene + " builds its arena");
                yield return null;
            }
            found(arena);
        }

        static Arena Solo() => Object.FindAnyObjectByType<ArenaEntry>()?.Arena;

        static Arena Team() => Object.FindAnyObjectByType<TeamArenaEntry>()?.Arena;

        // the arena stands on map `id`: what it is called, its own boxes to move through, its start rooms
        static void StandsOn(Arena arena, int id)
        {
            MapData data = Maps.Of(id);
            Assert.That(arena.MapName, Is.EqualTo(data.Name));
            Assert.That(((IGameMap)arena.Map).Data, Is.SameAs(data));
            Assert.That(arena.World.Map, Is.EqualTo(id), "the boxes its fighters move through");
            Vector3 start = arena.Map.SpawnA, at = arena.Player.transform.localPosition;
            Assert.That(new Vector2(at.x - start.x, at.z - start.z).magnitude, Is.LessThan(3f), "the player in that map's start room");
        }

        [UnityTest]
        public IEnumerator TrainingAloneIsPlayedInTheHallThatWasPicked()
        {
            Arena arena = null;
            yield return Open(SceneNames.Arena, Solo, a => arena = a);
            StandsOn(arena, Maps.First);
            game.TrainingMap = Maps.CoachShed;
            yield return Open(SceneNames.Arena, Solo, a => arena = a);
            StandsOn(arena, Maps.CoachShed);
        }

        [UnityTest]
        public IEnumerator TrainingWithATeamOfBotsToo()
        {
            Arena arena = null;
            game.TrainingMap = Maps.CoachShed;
            game.TeamMatch = TeamRules.OfflineMatch(4, "training", 0, "ME", "default");
            yield return Open(SceneNames.TeamArena, Team, a => arena = a);
            StandsOn(arena, Maps.CoachShed);
            Assert.That(arena.Fighters.Count, Is.EqualTo(8), "four on four");
        }

        [Test]
        public void EveryOtherMatchKeepsItsOwnHall()
        {
            GDict training = TeamRules.OfflineMatch(2, "training", 0, "ME", "default"), duo = TeamRules.OfflineMatch(2, "duo", 0, "ME", "default");
            Assert.That(new[] { GameMaps.ToPlay(game, null), GameMaps.ToPlay(game, training) }, Is.All.EqualTo(Maps.First), "nothing picked");
            game.TrainingMap = Maps.CoachShed;
            Assert.That(new[] { GameMaps.ToPlay(game, null), GameMaps.ToPlay(game, training) }, Is.All.EqualTo(Maps.CoachShed), "picked");
            Assert.That(GameMaps.ToPlay(game, duo), Is.EqualTo(Maps.First), "a search that found nobody");
            Assert.That(GameMaps.ToPlay(null, null), Is.EqualTo(Maps.First), "a scene of its own");
            var seat = new GDict { ["size"] = 1L, ["online"] = true, ["mode_id"] = "training", [Maps.MATCH_KEY] = 1L };
            Assert.That(GameMaps.ToPlay(game, seat), Is.EqualTo(Maps.First), "with others: the match server's word");
            seat[Maps.MATCH_KEY] = (long)Maps.CoachShed;
            game.TrainingMap = 0;
            Assert.That(GameMaps.ToPlay(game, seat), Is.EqualTo(Maps.CoachShed));
            game.TrainingMap = Maps.CoachShed;
            game.Online = true;             // (PLAY WITHOUT INTERNET: the other phone may be of an older version)
            Assert.That(GameMaps.ToPlay(game, null), Is.EqualTo(Maps.First));
            game.Online = false;
            game.TrainingMap = 77;
            Assert.That(GameMaps.ToPlay(game, null), Is.EqualTo(Maps.First), "one this game has not got");
        }
    }
}
