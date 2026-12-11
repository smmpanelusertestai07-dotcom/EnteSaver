using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the Lobby scene (scenes/lobby.tscn, whose root is lobby.gd) as LOADING and the login open it: its
    /// entry is registered and the scene flow goes there, and LobbyEntry builds the stage (the dusk sky, the podium,
    /// the hero: the capsule stand-in until the chars lane's model) and the screen (WolfArena.UI Lobby) in the scene's
    /// UIDocument, and runs it each frame. The app's own services are NOT in: while the Lobby shows, ServerApi asks the
    /// live server, so each test starts from the tests' reset (as BootstrapHandOffTests ends) with the fonts and a
    /// recording scene flow only, and leaves an empty scene active when it ends.
    /// </summary>
    public class LobbySceneTests
    {
        LobbyEntry entry;
        RecordingFlow flow;

        sealed class RecordingFlow : ISceneFlow
        {
            public readonly List<string> Calls = new List<string>();
            public void GotoLogin() => Calls.Add("goto_login");
            public void GotoLobby() => Calls.Add("goto_lobby");
            public void GotoArena() => Calls.Add("goto_arena");
            public void GotoHudEditor() => Calls.Add("goto_hud_editor");
            public string Current => SceneManager.GetActiveScene().name;
        }

        static void ResetTheServices()
        {
            // Services has no single Unregister: the tests' reset (PLAN 2.2); the next AppRoot.Start registers again.
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            LobbyStage.NewHero = null;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
        }

        [SetUp]
        public void OnlyTheTestsServices()
        {
            ResetTheServices();
            UiServices.Register();
            flow = new RecordingFlow();
            Services.Register<ISceneFlow>(flow);
            entry = null;
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            // the Lobby goes before the app's services can come back (a later AppRoot.Start), so nothing asks the server
            var lobby = SceneManager.GetSceneByName(SceneNames.Lobby);
            if (lobby.IsValid() && lobby.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("LobbySceneTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(lobby);
            }
            ResetTheServices();
        }

        IEnumerator LoadTheLobby()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
            // LobbyEntry builds the stage and the screen in its Start, before the scene's first frame is drawn
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<LobbyEntry>();
                if (entry != null && entry.View != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "LobbyEntry builds the lobby");
                yield return null;
            }
        }

        [Test]
        public void TheLobbyHasItsEntryAndTheSceneFlowGoesThere()
        {
            Assert.That(SceneEntry.EntryFor(SceneNames.Lobby), Is.EqualTo(typeof(LobbyEntry)), "registered before the first scene load");
            Predicate<string> hasEntry = s => SceneEntry.EntryFor(s) != null;
            Assert.That(GameScenes.WayOnFromLoading(true, false, hasEntry), Is.EqualTo(SceneNames.Lobby),
                "LOADING goes on to the lobby once the player has passed the login (goto_login)");
            Assert.That(GameScenes.WayOn(SceneNames.Login), Is.EqualTo(SceneNames.Lobby), "the login goes on to the lobby");
            if (hasEntry(SceneNames.Login))
                Assert.That(GameScenes.WayOnFromLoading(false, false, hasEntry), Is.EqualTo(SceneNames.Login), "a new player: the login first");
            Assert.That(GameScenes.WayOnFromLoading(true, true, hasEntry), Is.EqualTo(SceneNames.Arena), "SceneFlow.TrainingOnly");
        }

        [UnityTest]
        public IEnumerator TheLobbySceneBuildsItsStageAndItsScreen()
        {
            yield return LoadTheLobby();
            Assert.That(entry.gameObject.scene.name, Is.EqualTo(SceneNames.Lobby));
            var stage = entry.Stage;
            Assert.That(stage, Is.Not.Null);
            Assert.That(stage.Root.scene.name, Is.EqualTo(SceneNames.Lobby), "the stage goes with the scene");
            Assert.That(stage.Camera, Is.EqualTo(Camera.main), "the scene's Main Camera, where _main_view puts it");
            Assert.That(stage.Camera.fieldOfView, Is.EqualTo(LobbyStage.CAM_FOV));
            Assert.That(stage.Camera.clearFlags, Is.EqualTo(CameraClearFlags.Skybox));
            Assert.That(RenderSettings.skybox, Is.SameAs(stage.Sky), "the dusk sky");
            Assert.That(stage.Sun, Is.Not.Null);
            Assert.That(stage.Sun.type, Is.EqualTo(LightType.Directional));
            Assert.That(stage.Hero, Is.InstanceOf<CapsuleHero>(), "the stand-in until the chars lane's model (LobbyStage.NewHero)");
            var hero = (CapsuleHero)stage.Hero;
            Assert.That(hero.LobbyPlays, Is.EqualTo(1), "play_lobby once it is set up");
            Assert.That(hero.Bundle, Is.EqualTo(""), "no profile: no outfit");

            Assert.That(entry.Document, Is.Not.Null);
            Assert.That(entry.View.parent, Is.SameAs(entry.Document.rootVisualElement), "the screen fills the scene's UI");
            Assert.That(entry.View.panel, Is.Not.Null);
            Assert.That(entry.View.StartButton, Is.Not.Null);
            Assert.That(entry.View.ModeCard, Is.Not.Null);
            Assert.That(entry.View.ModeName.text, Is.EqualTo(GameState.MODE_NAMES[GameState.DEFAULT_MODE]), "no profile: the default mode");

            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That(entry.View.BeforeFirstFrame, Is.False, "the entry runs the screen each frame");
            Assert.That(flow.Calls, Is.Empty, "the lobby stays until START");

            // a drag turns the hero (lobby.gd _input: LobbyRules.TurnYaw)
            stage.TurnHero(1.25f);
            Assert.That(LobbyStage.HeroYaw, Is.EqualTo(1.25f), "kept while the game runs (static var hero_yaw)");

            // Android back asks before quitting
            Assert.That(entry.View.ModalOpen(), Is.False);
            entry.View.GoBack();
            Assert.That(entry.View.ModalOpen(), Is.True, "the quit question");
            entry.View.GoBack();
            Assert.That(entry.View.ModalOpen(), Is.False, "back again closes it");
            yield return null;
        }
    }
}
