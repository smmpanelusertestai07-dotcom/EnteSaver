using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// How fast WARDROBE stands there, on the Lobby scene with the app's own hero: the page at once, the camera at its view
    /// CAM_MOVE_S after the tap, by the app's own clock (what LobbyEntry gives StepCamera and Lobby.Process each frame), the first
    /// time and the second, with each of the looks worn. The work of the opening itself is in the log (ms on this machine), for
    /// a comparison by hand: a time on a busy machine is no test.
    /// </summary>
    public class WardrobeOpeningTests
    {
        const double FRAME = 1.0 / 60.0;

        /// <summary>Files that are not there, and nothing is written.</summary>
        sealed class NoFiles : IFileStore
        {
            public string Root => "";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => Array.Empty<string>();
        }

        Func<Transform, Game.ICharacterModel> heroWas;

        [SetUp]
        public void SetUp()
        {
            heroWas = LobbyStage.NewHero;
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            UiServices.Register();
            Services.Register(new GameState(new NoFiles(), null, null, null));
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            LobbyStage.NewHero = IntegrationHooks.NewLobbyHero;
            WardrobeHooks.Install();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var lobby = SceneManager.GetSceneByName(SceneNames.Lobby);
            if (lobby.IsValid() && lobby.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("WardrobeOpeningTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(lobby);
            }
            LobbyStage.NewHero = heroWas;
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            Game.World.GraphicsLevels.Scale3D = 1f;
        }

        [UnityTest]
        public IEnumerator ThePageIsThereAtOnceAndTheCameraAfterItsWay()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
            yield return null;
            var entry = Object.FindAnyObjectByType<LobbyEntry>();
            Assert.That(entry != null && entry.View != null, Is.True, "the lobby stands");
            entry.enabled = false;                      // (the frames below are the test's: the app's clock, not this machine's)
            LobbyStage stage = entry.Stage;
            Assert.That(stage.Hero, Is.InstanceOf<Game.CharacterModel>(), "the app's own hero");
            var game = Services.TryGet<GameState>(out var g) ? g : null;
            var first = new List<double>();
            var second = new List<double>();
            foreach (LookInfo look in Looks.All)
            {
                game.Profile["bundle"] = look.Id;
                stage.Hero.ApplyBundle(look.Id);
                stage.DressStage();
                for (int time = 0; time < 2; time++)
                {
                    var work = Stopwatch.StartNew();
                    entry.View.OpenWardrobe();
                    work.Stop();
                    (time == 0 ? first : second).Add(work.Elapsed.TotalMilliseconds);
                    Wardrobe w = Wardrobe.Find(entry.View);
                    Assert.That(w.IsOpen && w.Items.Count == Looks.All.Count, Is.True, look.Id + ": the page with every look at once");
                    int frames = 0;
                    while (stage.CameraMoving)
                    {
                        stage.StepCamera(FRAME);
                        entry.View.Process(FRAME);
                        Assert.That(++frames, Is.LessThan(60), look.Id);
                    }
                    Assert.That(frames * FRAME, Is.LessThanOrEqualTo(LobbyStage.CAM_MOVE_S + FRAME), look.Id + ": there after its way");
                    yield return null;                  // (a real frame: the page is laid out and drawn)
                    w.Leave();
                    while (stage.CameraMoving)
                        stage.StepCamera(FRAME);
                }
            }
            UnityEngine.Debug.Log(FormattableString.Invariant(
                $"WARDROBE opens, the work of the opening alone: the first time {first[0]:0.0} ms, with the other looks {Mean(first, 1):0.0}; a second time {Mean(second, 0):0.0} ms"));
        }

        /// <summary>The lobby's own hero stands tall and still in the pose of a new profile; in WARDROBE he moves by himself, whoever he
        /// is.</summary>
        [UnityTest]
        public IEnumerator LeftAloneInWardrobeHeMovesByHimselfWhoeverHeIs()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
            yield return null;
            var entry = Object.FindAnyObjectByType<LobbyEntry>();
            entry.enabled = false;
            LobbyStage stage = entry.Stage;
            var hero = (Game.CharacterModel)stage.Hero;
            var game = Services.TryGet<GameState>(out var g) ? g : null;
            foreach (string id in new[] { "default", "w_jugnu", "w_koel", "m_garaj", "m_cheel" })
            {
                game.Profile["bundle"] = id;
                hero.ApplyBundle(id);
                stage.DressStage();
                stage.Hero.PlayLobby(true);
                entry.View.OpenWardrobe();
                Wardrobe w = Wardrobe.Find(entry.View);
                var seen = new List<string>();
                int was = hero.Playback.Current;
                for (double t = 0.0; t < 16.0; t += FRAME)
                {
                    w.Step(FRAME);
                    hero.Animate((float)FRAME);
                    if (hero.Playback.Current != was)
                        seen.Add(FormattableString.Invariant($"{t:0} {CharacterClips.ClipNames[was = hero.Playback.Current]}"));
                }
                Assert.That(seen, Is.EqualTo(new[] { "3 lobby_hip", "6 lobby_stance", "8 lobby_shift", "11 lobby_stance", "13 lobby_look", "16 lobby_stance" }), id);
                w.Leave();
                Assert.That(hero.Playback.InLobby, Is.True, id + ": the lobby's idle again");
                yield return null;
            }
        }

        static double Mean(List<double> of, int from)
        {
            double sum = 0.0;
            for (int i = from; i < of.Count; i++)
                sum += of[i];
            return sum / (of.Count - from);
        }
    }
}
