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
            Game.World.GraphicsLevels.Scale3D = 1f;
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

            // lobby.gd _apply_quality: the level's quality and 3D scale, and a PerfGovernor that only measures (AUTO)
            int g = Mathf.Clamp((int)GV.Int(Game.Arena.Setting("graphics")), 0, 3);
            Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(g));
            Assert.That(Game.World.GraphicsLevels.Scale3D, Is.EqualTo(LobbyEntry.STAGE_SCALE_3D[g]));
            Assert.That(LobbyEntry.STAGE_SCALE_3D, Is.EqualTo(new[] { 0.85f, 1f, 1f, 1f }), "STAGE_QUALITY's scales");
            var governor = entry.transform.Find("PerfGovernor");
            Assert.That(governor, Is.Not.Null, "PerfGovernor.attach(self, scale, false)");
            Assert.That(governor.GetComponent<Game.World.PerfGovernor>().Dynamic, Is.False, "no dynamic resolution in the lobby");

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

        static Transform Child(Transform parent, string name)
        {
            var t = parent.Find(name);
            Assert.That(t, Is.Not.Null, name);
            return t;
        }

        [UnityTest]
        public IEnumerator TheStageHasTheYardTheHerosLightsAndTheMotes()
        {
            yield return LoadTheLobby();
            var stage = entry.Stage;
            var root = stage.Root.transform;
            Assert.That(RenderSettings.ambientMode, Is.EqualTo(UnityEngine.Rendering.AmbientMode.Flat), "ambient_light_source COLOR");
            Assert.That(RenderSettings.ambientLight.linear.r, Is.EqualTo(LobbyStage.AmbientLinear.r).Within(1e-3f));

            // the floor, the podium's plate and its pool: textured as Godot's
            var floor = Child(root, "Floor").GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(floor.GetTexture("_BaseMap"), Is.Not.Null, "floor_concrete.png");
            Assert.That(floor.GetTextureScale("_BaseMap"), Is.EqualTo(new Vector2(LobbyStage.FLOOR_UV, LobbyStage.FLOOR_UV)));
            var hex = Child(root, "HexPodium");
            Assert.That(Child(hex, "Podium").GetComponent<MeshRenderer>().sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null,
                "diamond_plate.png");
            Assert.That(Child(hex, "PodiumEdge"), Is.Not.Null);
            Assert.That(Child(hex, "PodiumPool").GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_DstBlend"),
                Is.EqualTo((float)UnityEngine.Rendering.BlendMode.One), "added to the floor");

            // the yard: the seven stacks of the container GLBs, their paint in the stack's colour
            var yard = stage.Backdrop.transform;
            for (int i = 0; i < LobbyStage.STACKS.Length; i++)
            {
                var s = LobbyStage.STACKS[i];
                var stack = Child(yard, "Stack_" + i);
                Assert.That(stack.localPosition, Is.EqualTo(Game.GodotSpace.ToUnity(new GVec3(s.position.x, s.position.y, s.position.z))));
                var r = stack.GetComponentInChildren<MeshRenderer>();
                Assert.That(r.GetComponent<MeshFilter>().sharedMesh.subMeshCount, Is.EqualTo(3), "Metal, Rubber, Paint");
                int painted = 0;
                foreach (var m in r.sharedMaterials)
                {
                    Assert.That(m, Is.Not.Null, "Stack_" + i + ": every surface has its material");
                    if (!m.name.StartsWith("StackPaint_", StringComparison.Ordinal))
                        continue;
                    painted++;
                    Assert.That(m.GetVector("_BaseColor"), Is.EqualTo((Vector4)s.color), "Stack_" + i + ": its colour");
                }
                Assert.That(painted, Is.EqualTo(1), "Stack_" + i + ": the Paint surface repainted");
            }
            Assert.That(Child(yard, "YardEmblem").GetComponent<MeshRenderer>().sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null,
                "emblem.png on the long one");
            var skyline = Child(yard, "Skyline");
            var size = skyline.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            Assert.That(size.x, Is.EqualTo(LobbyStage.SKYLINE_W).Within(1e-3f), "the card, not its plain blocks");
            Assert.That(size.y, Is.EqualTo(LobbyStage.SKYLINE_W * 384f / 2048f).Within(1e-3f), "as tall as the texture's shape");
            Assert.That(skyline.localPosition.y, Is.EqualTo(size.y * 0.42f).Within(1e-3f), "its lower 8 % under the floor");
            int masts = 0, heads = 0;
            foreach (Transform t in yard)
            {
                if (t.name == "Mast")
                    masts++;
                else if (t.name == "LampHead")
                    heads++;
            }
            Assert.That(masts, Is.EqualTo(2), "a floodlight mast either side");
            Assert.That(heads, Is.EqualTo(4), "two lamp heads on each");

            // the hero's lights: Godot's half-angle cones, aimed at him
            string[] names = { "KeyLight", "RimLight", "RimLight2", "FillLight", "FaceLight" };
            Assert.That(stage.Lights.Length, Is.EqualTo(names.Length));
            for (int i = 0; i < names.Length; i++)
            {
                Assert.That(stage.Lights[i].name, Is.EqualTo(names[i]));
                Assert.That(stage.Lights[i].type, Is.EqualTo(names[i] == "FillLight" ? LightType.Point : LightType.Spot), names[i]);
            }
            var key = stage.Lights[0];
            Assert.That(key.spotAngle, Is.EqualTo(2f * LobbyStage.KEY_ANGLE));
            Assert.That(key.range, Is.EqualTo(LobbyStage.KEY_RANGE));
            Vector3 aim = Game.World.GodotVec.ToUnity(LobbyStage.KEY_AT) - Game.World.GodotVec.ToUnity(LobbyStage.KEY_POS);
            Assert.That(Vector3.Angle(key.transform.forward, aim), Is.LessThan(0.01f), "look_at(Vector3(0, 1, 0))");
            Assert.That(key.intensity, Is.EqualTo(LobbyStage.UrpIntensity(LobbyStage.KEY_ENERGY, LobbyStage.KEY_ATTENUATION,
                aim.magnitude)).Within(1e-4f));
            Assert.That(LobbyStage.UrpIntensity(2f, 1f, 3f), Is.EqualTo(6f).Within(1e-5f), "energy x distance at attenuation 1");
            Assert.That(LobbyStage.UrpIntensity(2f, 2f, 3f), Is.EqualTo(2f).Within(1e-5f), "inverse square: the same energy");

            // the motes: on at the default graphics level (MEDIUM) with VISUAL EFFECTS, off on LOW or without effects
            var motes = stage.Motes;
            Assert.That(motes.main.maxParticles, Is.EqualTo(LobbyStage.MOTES));
            Assert.That(motes.gameObject.activeSelf, Is.True);
            yield return null;
            Assert.That(motes.particleCount, Is.GreaterThan(0), "prewarmed: the yard is never still");
            stage.SetQuality(0, true);
            Assert.That(motes.gameObject.activeSelf, Is.False, "LOW drops them");
            stage.SetQuality(2, false);
            Assert.That(motes.gameObject.activeSelf, Is.False, "VISUAL EFFECTS off drops them");
            stage.SetQuality(1, true);
            Assert.That(motes.gameObject.activeSelf, Is.True);
        }
    }
}
