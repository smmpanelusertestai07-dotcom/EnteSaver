using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: the Lobby scene (scenes/lobby.tscn, whose root is lobby.gd) as LOADING and the login open it: its
    /// entry is registered and the scene flow goes there, and LobbyEntry builds the stage (the dusk sky, the podium,
    /// the hero: the capsule stand-in, or with the integration's hook the chars lane's model) and the screen
    /// (WolfArena.UI Lobby) in the scene's UIDocument, and runs it each frame. The app's own services are NOT in: while
    /// the Lobby shows, ServerApi asks the live server, so each test starts from the tests' reset (as
    /// BootstrapHandOffTests ends) with the fonts and a recording scene flow only, and leaves an empty scene active when
    /// it ends.
    /// </summary>
    public class LobbySceneTests
    {
        LobbyEntry entry;
        RecordingFlow flow;
        Func<Transform, ICharacterModel> heroWas;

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
            Game.World.GraphicsLevels.ShortSide = Game.World.GraphicsLevels.TheScreensShortSide;
        }

        // The app's hero hook as the class found it (IntegrationHooks sets it before the first scene loads; each test here
        // starts from none), put back once the class is done, for the scenes later tests load.
        [OneTimeSetUp]
        public void KeepTheHeroHook() => heroWas = LobbyStage.NewHero;

        [OneTimeTearDown]
        public void PutBackTheHeroHook() => LobbyStage.NewHero = heroWas;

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
            Game.World.GraphicsLevels.ShortSide = () => 1080;       // (a phone's, not the Editor's window)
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
            Assert.That(Game.World.GraphicsLevels.Scale3D, Is.EqualTo(Core.Rules.LobbyLookRules.Scale3D(g, 1080)),
                "the level's share of the screen, and no more than its lines");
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

        // A number of the URP asset that draws now (this assembly has no URP reference: its property by name).
        static int Drawn(string property)
        {
            object asset = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            return (int)asset.GetType().GetProperty(property).GetValue(asset);
        }

        static int DrawnMsaa() => Drawn("msaaSampleCount");

        /// <summary>lobby.gd STAGE_QUALITY's MSAA at each level, not the arena's (MEDIUM, what AUTO picks on most phones: 2x
        /// here, none in a match), and the levels' own again once the lobby has gone (_exit_tree). A GPU without 2x (many
        /// Mali: Vulkan promises 1 and 4 only) draws 4x where 2x is asked, never none.</summary>
        [UnityTest]
        public IEnumerator TheStageHasItsOwnAntiAliasingAndAMatchHasTheLevelsOwnAfterIt([Values] bool gpuHasTwo)
        {
            int[] match = { 1, 1, 2, 2 }, lobby = { 1, 2, 2, 4 };
            int two = gpuHasTwo ? 2 : 4;
            int before = QualitySettings.GetQualityLevel();
            Func<RenderTextureDescriptor, int> gpu = Game.World.GraphicsLevels.GpuSamples;
            Game.World.GraphicsLevels.GpuSamples = target => target.msaaSamples == 2 && !gpuHasTwo ? 1 : target.msaaSamples;
            try
            {
                var game = new GameState(new NetarenaHooksTests.MemoryStore(), null, null, null);
                game.ResetSettings();
                Services.Register(game);
                yield return LoadTheLobby();
                Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(1), "a new install: MEDIUM");
                Assert.That(DrawnMsaa(), Is.EqualTo(two), "MEDIUM: smooth edges in the lobby");
                foreach (int g in new[] { 3, 0, 2, 1 })
                {
                    game.Settings["graphics"] = (long)g;
                    game.EmitSettingsChanged();
                    Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(g));
                    Assert.That(DrawnMsaa(), Is.EqualTo(lobby[g] == 2 ? two : lobby[g]), "the lobby at level " + g);
                    Assert.That(Drawn("maxAdditionalLightsCount"), Is.EqualTo(5), "the hero in all his lights at level " + g);
                    yield return null;
                }
                Game.World.ThisPhone.Mobile = () => true;
                Game.World.ThisPhone.MemoryMb = () => 3700;
                Game.World.ThisPhone.Gpu = () => "Mali-G57 MC2";
                game.Settings["graphics"] = 3L;
                game.EmitSettingsChanged();
                Assert.That(QualitySettings.GetQualityLevel(), Is.EqualTo(2), "EXTREME on a phone that does not hold it is HIGH here too");
                Assert.That(DrawnMsaa(), Is.EqualTo(two), "with HIGH's edges");
                Game.World.ThisPhone.AskTheDevice();
                game.Settings["graphics"] = 1L;                                 // (a level that draws has its samples at once: HIGH's own 2 would be 4 below)
                game.EmitSettingsChanged();
                SceneManager.SetActiveScene(SceneManager.CreateScene("LobbySceneTests.AMatch"));
                yield return SceneManager.UnloadSceneAsync(SceneNames.Lobby);
                for (int g = 0; g < match.Length; g++)
                {
                    QualitySettings.SetQualityLevel(g, true);
                    Assert.That(DrawnMsaa(), Is.EqualTo(match[g]), "level " + g + "'s own again");
                    Assert.That(Drawn("maxAdditionalLightsCount"), Is.EqualTo(Core.Rules.ArenaLookRules.Lamps(g)), "a match's lamps at level " + g);
                    Game.World.GraphicsLevels.Scale3D = Core.Rules.ArenaLookRules.Scale3D(g);     // (ArenaSetup.Apply)
                    Assert.That(DrawnMsaa(), Is.EqualTo(match[g] == 2 ? two : match[g]), "a match at level " + g);
                }
            }
            finally
            {
                Game.World.ThisPhone.AskTheDevice();
                Game.World.GraphicsLevels.GpuSamples = gpu;
                Game.World.GraphicsLevels.Msaa = 0;
                QualitySettings.SetQualityLevel(before, true);
            }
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
            Assert.That(floor.GetFloat("_Roughness"), Is.EqualTo(LobbyStage.FLOOR_ROUGHNESS).And.LessThan(0.4f), "wet: it gives the sky back");
            var hex = Child(root, "HexPodium");
            Assert.That(Child(hex, "Podium").GetComponent<MeshRenderer>().sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null,
                "diamond_plate.png");
            Assert.That(Child(hex, "PodiumEdge"), Is.Not.Null);
            Assert.That(Child(hex, "PodiumPool").GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_DstBlend"),
                Is.EqualTo((float)UnityEngine.Rendering.BlendMode.One), "added to the floor");

            // the yard: the stacks of the container GLBs, their paint in the stack's colour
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
            Assert.That(yard.Find("YardEmblem"), Is.Null, "the long one is plain: an emblem there lay behind his hand");
            var skyline = Child(yard, "Skyline");
            var size = skyline.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            Assert.That(size.x, Is.EqualTo(LobbyStage.SKYLINE_W).Within(1e-3f), "the card, not its plain blocks");
            Assert.That(size.y, Is.EqualTo(LobbyStage.SKYLINE_W * 384f / 2048f).Within(1e-3f), "as tall as the texture's shape");
            Assert.That(skyline.localPosition.y, Is.EqualTo(size.y * 0.42f).Within(1e-3f), "its lower 8 % under the floor");
            int heads = 0;
            foreach (Transform t in yard.GetComponentsInChildren<Transform>(true))
                if (t.name == "LampHead")
                    heads++;
            Assert.That(heads, Is.EqualTo(1), "one lamp");
            foreach (string part in new[] { "Post", "Arm", "LampHead", "LampGlow", "LampStreak" })
                Assert.That(Child(Child(yard, "Lamp"), part).GetComponent<MeshRenderer>().enabled, Is.True, part);
            Assert.That(Child(yard, "StackShadows").GetComponent<MeshRenderer>().enabled, Is.True, "the stacks stand on their shadows");

            // the hero's lights: Godot's half-angle cones, aimed at him
            string[] names = { "KeyLight", "RimLight", "RimLight2", "FillLight", "FaceLight" };
            Assert.That(stage.Lights.Length, Is.EqualTo(names.Length));
            Assert.That(Core.Rules.LobbyLookRules.LAMPS, Is.EqualTo(names.Length), "and an object takes them all");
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
            float[] energies = { LobbyStage.KEY_ENERGY, LobbyStage.RIM_ENERGY, LobbyStage.RIM2_ENERGY, LobbyStage.FILL_ENERGY,
                LobbyStage.FACE_LIGHT_ENERGY };
            for (int i = 0; i < names.Length; i++)
            {
                Assert.That(stage.Lights[i].intensity, Is.EqualTo(energies[i]), names[i] + ": light_energy (WorldStage.hlsl)");
                if (stage.Lights[i].type == LightType.Spot)
                    Assert.That(stage.Lights[i].innerSpotAngle, Is.EqualTo(0f), names[i] + ": it fades from its middle on");
            }
            Game.World.StageLight.Follow();         // (as every camera does before it draws: none may have drawn this scene yet)
            Assert.That(Shader.IsKeywordEnabled(Game.World.StageLight.KEYWORD), Is.True, "the stage's own light");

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

        static IEnumerator Until(Func<bool> so, string what)
        {
            float until = Time.realtimeSinceStartup + 20f;
            while (!so())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what);
                yield return null;
            }
        }

        static IEnumerator Seconds(float s)
        {
            for (float t = 0f; t < s; t += Time.unscaledDeltaTime)
                yield return null;
        }

        /// <summary>The app's settings and profile, in memory alone (SETTINGS and PROFILE show them).</summary>
        static GameState NewGame()
        {
            var game = new GameState(new NetarenaHooksTests.MemoryStore(), null, null, null);
            game.ResetSettings();
            Services.Register(game);
            return game;
        }

        /// <summary>PROFILE stands on a blurred picture of the lobby: here it gets one where no renderer takes it.</summary>
        static void GiveItsPicture(UiBlurShade shade)
        {
            if (shade.Blurred == null)
                typeof(UiBlurShade).GetMethod("CaptureDone", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(shade, new object[] { RenderTexture.GetTemporary(8, 8) });
        }

        /// <summary>The page CoinsPage.Open opens (its own way needs the game's server).</summary>
        static void OpenCoins(Lobby view) => ((IPopupFrame)view.Dialogs).OpenPage("COINS", false);

        /// <summary>A page that fills the screen: once its fade is over the camera draws nothing of the stage behind it, and
        /// everything again in the frame that closes it. It stays on: the interface is laid over its picture.</summary>
        [UnityTest]
        public IEnumerator BehindAPageThatFillsTheScreenTheStageIsNotDrawn()
        {
            NewGame();
            yield return LoadTheLobby();
            Lobby view = entry.View;
            Camera camera = entry.Stage.Camera;
            int all = camera.cullingMask;
            Assert.That(all, Is.Not.Zero);
            var pages = new List<(string name, Action open)>
            {
                ("SETTINGS", view.OpenSettings), ("PROFILE", view.OpenProfile), ("COINS", () => OpenCoins(view)),
                ("ROOMS", () => view.Dialogs.Host(new VisualElement())), ("FRIENDS", () => view.Dialogs.OpenPage("FRIENDS")),
                ("SELECT MODE", view.Dialogs.SelectMode), ("HOW TO PLAY", view.Dialogs.HowToPlay),
            };
            foreach (var (name, open) in pages)
            {
                open();
                yield return null;
                Assert.That((entry.StageCovered, camera.cullingMask), Is.EqualTo((false, all)), name + " fades in over the stage");
                if (view.Q("Profile") is VisualElement profile)
                    GiveItsPicture((UiBlurShade)profile[0]);
                yield return Until(() => entry.StageCovered, name + " covers the stage");
                Assert.That((camera.cullingMask, camera.clearFlags, camera.backgroundColor, camera.enabled),
                    Is.EqualTo((0, CameraClearFlags.SolidColor, Color.black, true)), name);
                for (int i = 0; i < 3 && view.ModalOpen(); i++)
                    view.GoBack();                              // (HOW TO PLAY's back is SELECT MODE)
                Assert.That(view.Bare(), Is.True, name + " closes");
                yield return null;
                Assert.That((entry.StageCovered, camera.cullingMask, camera.clearFlags), Is.EqualTo((false, all, CameraClearFlags.Skybox)),
                    name + " closed: the whole stage, in that frame");
            }
        }

        /// <summary>The way back from a page that filled the screen: the page fades (it is closed at once, and what fades takes the
        /// touches), the camera starts a little further back and settles on the hero. A popup's way back moves nothing.</summary>
        [UnityTest]
        public IEnumerator AfterAPageTheLobbyComesBackSoftly()
        {
            NewGame();
            yield return LoadTheLobby();
            Lobby view = entry.View;
            LobbyStage stage = entry.Stage;
            Transform camera = stage.Camera.transform;
            Vector3 home = camera.position, look = stage.CameraToLook;
            Quaternion way = camera.rotation;
            view.Dialogs.Notice("A POPUP", "the lobby is seen round it");
            yield return Seconds(2f * LobbyEntry.COVERED_AFTER_S);
            view.GoBack();
            yield return null;
            Assert.That((stage.CameraMoving, view.Dialogs.Going), Is.EqualTo((false, (VisualElement)null)), "a popup is gone at once");
            foreach (var (name, open) in new (string, Action)[] { ("FRIENDS", () => view.Dialogs.OpenPage("FRIENDS")), ("SETTINGS", view.OpenSettings) })
            {
                open();
                yield return Until(() => entry.StageCovered, name + " covers the stage");
                Assert.That(camera.position, Is.EqualTo(home), name);
                view.GoBack();
                Assert.That(view.Bare(), Is.True, name + " is closed at once");
                Assert.That(view.Dialogs.Going, Is.Not.Null, name + " fades");
                yield return null;
                Assert.That(entry.StageCovered, Is.False, name + ": the stage is drawn under the fade");
                Assert.That(stage.CameraMoving, Is.True, name);
                float far = Vector3.Distance(camera.position, look) / Vector3.Distance(home, look);
                Assert.That(far, Is.InRange(1f, 1f + LobbyStage.CAM_HOME + 1e-4f), name + ": the camera is a little further back");
                Assert.That(Quaternion.Angle(camera.rotation, way), Is.LessThan(0.05f), name + ": and looks the same way");
                if (view.Dialogs.Going != null)
                    Assert.That(((VisualElement)view.panel.Pick(view.StartButton.worldBound.center)).name, Is.EqualTo("PageGoesOver"),
                        name + ": no touch goes through it");
                yield return Until(() => !stage.CameraMoving, name + ": the camera settles");
                Assert.That(Vector3.Distance(camera.position, home), Is.LessThan(1e-4f), name);
                Assert.That(Quaternion.Angle(camera.rotation, way), Is.LessThan(0.05f), name);
                Assert.That(view.Dialogs.Going, Is.Null, name + " is gone");
                Assert.That(view.Q("PageGoesOver"), Is.Null);
            }
        }

        /// <summary>Alone in the lobby two empty places stand behind the hero, and a tap on one does what ADD does. None under
        /// WARDROBE, none with a friend beside him, and none can be tapped while the TEAM box is open.</summary>
        [UnityTest]
        public IEnumerator AloneTwoEmptyPlacesStandBehindHim_ATapOnOneIsAdd()
        {
            NewGame();
            yield return LoadTheLobby();
            Lobby view = entry.View;
            LobbyStage stage = entry.Stage;
            var opened = new List<string>();
            var was = LobbyHooks.OpenFriends;
            LobbyHooks.OpenFriends = (_, kind) => opened.Add(kind);
            try
            {
                view.Dialogs.CloseModal();          // (a first start: CHOOSE YOUR NAME lies over the lobby)
                yield return null;
                yield return null;
                void Stand(bool there, bool taps, string when)
                {
                    Assert.That(stage.Places.activeInHierarchy, Is.EqualTo(there), when);
                    foreach (UiButton b in view.EmptyPlaces)
                        Assert.That(UiLayout.IsVisible(b), Is.EqualTo(taps), when + ": " + b.name);
                }
                Stand(true, true, "alone");
                Assert.That(stage.Places.GetComponentsInChildren<Renderer>().Length, Is.EqualTo(3), "one draw a part for the two places");
                Rect screen = view.worldBound;
                for (int i = 0; i < 2; i++)
                {
                    UiButton b = view.EmptyPlaces[i];
                    Rect at = b.worldBound;
                    Assert.That(Mathf.Min(at.width, at.height), Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN), b.name + ": a finger's size: " + at);
                    Assert.That(screen.Contains(at.min) && screen.Contains(at.max), Is.True, b.name + " is on the screen: " + at);
                    Assert.That(at.center.x < screen.center.x, Is.EqualTo(i == 0), b.name);
                    var over = view.panel.Pick(at.center) as VisualElement;
                    Assert.That(over == b || b.Contains(over), Is.True, b.name + ": " + over?.name + " lies over it");
                    b.EmitPressed();
                }
                view.AddButton.EmitPressed();
                Assert.That(opened, Is.EqualTo(new[] { "online", "online", "online" }), "each as ADD");
                void Frame()
                {
                    stage.StepCamera(0.016f);
                    stage.StepYard(0.016f);
                    view.ProcessLineup(0.016);
                }
                for (int i = 0; i < 3; i++)
                    Frame();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 10; i++)
                    Frame();
                Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero, "bytes allocated by 10 frames of the yard and its places");

                view.Dialogs.OpenSizeBox(false);
                yield return null;
                yield return null;
                Stand(true, false, "the TEAM box over ADD's place");
                view.Dialogs.CloseSizeBox();
                view.OpenWardrobe();
                yield return null;
                yield return null;
                Stand(false, false, "WARDROBE");
                Wardrobe.Find(view).Close();
                yield return null;
                yield return null;
                Stand(true, true, "back from WARDROBE");
                stage.ShowMembers(new List<(string id, int slot, string bundle)> { ("b", 0, "") });
                yield return null;
                yield return null;
                Stand(false, false, "a friend beside him");
                stage.ShowMembers(new List<(string id, int slot, string bundle)>());
                yield return null;
                yield return null;
                Stand(true, true, "alone again");
            }
            finally
            {
                LobbyHooks.OpenFriends = was;
            }
        }

        /// <summary>The thumb on the hero: his head turns to its side at once and an act of his follows; a tap beside him is
        /// none on him.</summary>
        [UnityTest]
        public IEnumerator ATapOnTheHeroIsAnswered()
        {
            LobbyStage.NewHero = IntegrationHooks.NewLobbyHero;
            NewGame();
            yield return LoadTheLobby();
            LobbyStage stage = entry.Stage;
            var hero = (CharacterModel)stage.Hero;
            yield return null;
            Vector2 At(float right, float up) => stage.Camera.WorldToScreenPoint(new Vector3(right, LobbyStage.PODIUM_TOP + up, 0f));
            foreach (var (right, up) in new[] { (0f, 1f), (0f, 1.75f), (0.3f, 1.2f), (-0.3f, 0.1f) })
                Assert.That(stage.OnHero(At(right, up)), Is.True, "on him: " + right + " m right, " + up + " m up");
            foreach (var (right, up) in new[] { (0.6f, 1f), (-0.6f, 1f), (0f, 2.1f), (0f, -0.2f) })
                Assert.That(stage.OnHero(At(right, up)), Is.False, "beside him: " + right + " m right, " + up + " m up");
            Assert.That(stage.TouchHero(At(0.7f, 1f)), Is.False);
            Assert.That(hero.Playback.Acting, Is.False);
            foreach (float right in new[] { -0.3f, 0.3f })
            {
                yield return Until(() => !hero.Playback.Acting && Mathf.Abs((float)hero.Playback.Look) < 0.01f, "he stands");
                Transform head = hero.Bone("head") ?? hero.Bone("Head");
                Vector3 nose = Quaternion.Inverse(head.rotation) * hero.transform.forward;       // (where he looks, in the bone's frame)
                Assert.That(stage.TouchHero(At(right, 1.2f)), Is.True);
                yield return Until(() => hero.Playback.Acting, "his act");
                yield return null;
                float turned = Vector3.SignedAngle(hero.transform.forward, Vector3.ProjectOnPlane(head.rotation * nose, Vector3.up), Vector3.up);
                // (he faces the camera: what is right on the screen is at his left)
                Assert.That(turned * right, Is.LessThan(0f), "his head turned to the thumb's side: " + turned + " degrees");
                Assert.That(Mathf.Abs(turned), Is.InRange(5f, 60f));
            }
        }

        /// <summary>The friends' side panel, the chat and the TEAM panel stand at one edge of the screen: the yard goes on beside
        /// each of them, however long it is open. So it does under PROFILE, where the player's own figure stands in it.</summary>
        [UnityTest]
        public IEnumerator BesideAPanelAtTheScreensEdgeTheYardIsStillDrawn()
        {
            const string ME = "a", RAVI = "b";
            var clock = new NetarenaHooksTests.StillClock();
            var files = new NetarenaHooksTests.MemoryStore();
            var log = new TestLines();
            var game = new GameState(files, clock, null, log);
            game.LoadAll();
            Services.Register(game);
            Services.Register<IClock>(clock);
            Services.Register<IFileStore>(files);
            Services.Register<ILog>(log);
            game.Profile["friends"] = new GDict { [RAVI] = new GDict { ["name"] = "RAVI" } };
            yield return LoadTheLobby();
            Lobby view = entry.View;
            Camera camera = entry.Stage.Camera;
            int all = camera.cullingMask;
            // (online, and its key lookup never ends: it opens no socket)
            var cloud = new Net.Protocol.Cloud(null, clock, null, game, null, null)
            {
                MyId = ME, Status = "online", Restore = new RoomsIntegrationTests.LookupRunning(),
                Group = new GDict
                {
                    ["gid"] = "g1", ["leader"] = ME,
                    ["members"] = new List<object> { new GDict { ["id"] = ME, ["name"] = "NEO" }, new GDict { ["id"] = RAVI, ["name"] = "RAVI" } },
                },
            };
            var chatWas = Net.Protocol.NetChat.Link;
            Net.Protocol.NetChat.Link = new Net.Protocol.SocialLinks(game, () => cloud);
            SocialLobby social = SocialOnLobby.Build(view, game, new CloudSocialLink(cloud));
            try
            {
                var panels = new List<(string name, string layer, Action open)>
                {
                    ("the friends' side panel", "SocialPanel", () => social.Panel.Open("friends")),
                    ("the chat with a friend", "ChatWindow", () => social.Chat.Open(RAVI, "RAVI", "")),
                    ("the TEAM chat", "ChatWindow", () => social.Chat.OpenGroup()),
                    ("the TEAM panel", "TeamPanel", () => social.Team.OpenPanel()),
                };
                foreach (var (name, layer, open) in panels)
                {
                    open();
                    Assert.That(view.Dialogs.Modal?.Q(layer), Is.Not.Null, name + " is open");
                    for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
                    {
                        yield return null;
                        Assert.That((entry.StageCovered, camera.cullingMask, camera.clearFlags), Is.EqualTo((false, all, CameraClearFlags.Skybox)),
                            name + ", open for " + t.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s");
                    }
                    view.GoBack();
                    Assert.That(view.Bare(), Is.True, name + " closes");
                }
                Vector3 before = camera.transform.position;
                view.OpenProfile();
                Assert.That(view.ProfileOpen(), Is.True);
                for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime)
                {
                    social.Profile.Process(Time.unscaledDeltaTime);         // (the app: SocialIntegration.Step)
                    yield return null;
                }
                Assert.That((entry.StageCovered, camera.cullingMask), Is.EqualTo((false, all)), "PROFILE: the player's own figure stands on it");
                Assert.That(entry.Stage.CameraMoving, Is.False);
                Vector3 there = camera.transform.position;
                Assert.That(Vector3.Distance(there, before), Is.GreaterThan(0.3f), "PROFILE's view of him");
                view.GoBack();
                Assert.That(view.ProfileOpen(), Is.False);
                yield return Until(() => !entry.Stage.CameraMoving && Vector3.Distance(camera.transform.position, there) > 0.3f, "the lobby's own view again");
                social.Friends.Open("online");
                yield return Until(() => entry.StageCovered, "the page FRIENDS fills the screen: the yard rests behind it");
            }
            finally
            {
                SocialOnLobby.Leave(social);
                Net.Protocol.NetChat.Link = chatWas;
            }
        }

        /// <summary>What lets the stage through covers nothing: a popup, WARDROBE and what opens over it, a page whose ground is a
        /// shade alone; nor does a page while AUTO measures how fast this phone draws the stage.</summary>
        [UnityTest]
        public IEnumerator TheStageIsDrawnWhileAnythingOfItIsSeen()
        {
            var auto = new Game.World.AutoGraphics(NewGame(), () => { }) { Autotest = "unit" };
            Services.Register(auto);
            yield return LoadTheLobby();
            Lobby view = entry.View;
            view.Dialogs.Notice("A POPUP", "the lobby is seen round it");
            yield return Seconds(2f * LobbyEntry.COVERED_AFTER_S);
            Assert.That(entry.StageCovered, Is.False, "a popup");
            view.Dialogs.CloseModal();

            var wardrobe = Wardrobe.Of(view);
            wardrobe.Open();
            OpenCoins(view);
            yield return Seconds(2f * LobbyEntry.COVERED_AFTER_S);
            Assert.That(entry.StageCovered, Is.False, "a page over WARDROBE");
            view.Dialogs.CloseModal();
            wardrobe.Close();

            var profile = new VisualElement { name = "Profile" };
            UiKit.FullRect(profile);
            var shade = new UiBlurShade(0.44f);
            profile.Add(shade);
            view.Add(profile);
            yield return Seconds(2f * LobbyEntry.COVERED_AFTER_S);
            if (shade.Blurred == null)                          // (no renderer: no picture)
            {
                Assert.That(entry.StageCovered, Is.False, "the stage shines through the shade");
                GiveItsPicture(shade);
            }
            yield return Until(() => entry.StageCovered, "on its blurred picture nothing of the stage is seen");
            profile.RemoveFromHierarchy();

            view.OpenSettings();
            yield return Until(() => entry.StageCovered, "SETTINGS");
            auto.AutoGraphicsPending = true;                    // (AUTO picked there: it measures at once)
            yield return Seconds(2f * LobbyEntry.RESTS_AFTER_S);
            Assert.That((entry.StageCovered, OnDemandRendering.renderFrameInterval), Is.EqualTo((false, 1)), "AUTO measures the stage");
            auto.AutoGraphicsPending = false;
            yield return Until(() => entry.StageCovered && OnDemandRendering.renderFrameInterval == 2, "measured");
        }

        /// <summary>A lobby nobody touches is drawn every second frame; a finger, a key, anything that opens by itself and the way
        /// out of the lobby bring every frame back at once.</summary>
        [UnityTest]
        public IEnumerator ALobbyNobodyTouchesIsDrawnEverySecondFrame()
        {
            NewGame();
            yield return LoadTheLobby();
            Lobby view = entry.View;
            Func<bool> rests = () => OnDemandRendering.renderFrameInterval == 2;
            yield return Seconds(LobbyEntry.RESTS_AFTER_S * 0.5f);
            Assert.That(rests(), Is.False, "just opened");
            yield return Until(rests, "nobody touches it");

            using (var finger = PointerDownEvent.GetPooled(new Touch { phase = TouchPhase.Began }, EventModifiers.None))
            {
                finger.target = view;
                view.SendEvent(finger);
            }
            Assert.That(rests(), Is.False, "a finger, in the same frame");
            yield return Until(rests, "still again");

            using (var key = KeyDownEvent.GetPooled('a', KeyCode.A, EventModifiers.None))
            {
                key.target = view;
                view.SendEvent(key);
            }
            Assert.That(rests(), Is.False, "a key");
            yield return Until(rests, "still again");

            view.Dialogs.Notice("A NOTICE", "opens by itself");
            yield return null;
            Assert.That(rests(), Is.False, "a notice");
            yield return Until(rests, "under a popup too");

            view.Dialogs.CloseModal();
            view.OpenSettings();
            yield return null;
            Assert.That(rests(), Is.False, "a page");
            yield return Until(rests, "and under a page");

            SceneManager.SetActiveScene(SceneManager.CreateScene("LobbySceneTests.AMatch"));
            yield return SceneManager.UnloadSceneAsync(SceneNames.Lobby);
            Assert.That(rests(), Is.False, "a match is drawn in every frame");
        }

        /// <summary>The start's shader warm-up builds its hall while the yard is on the screen (StartWatch). What that changes for everybody
        /// (the look of the world's shaders, the sky, the air) is the yard's again before the next picture, and stays so when the hall
        /// goes. (Nothing is drawn here: the warm-up's own pictures are ShaderWarmupTests'.)</summary>
        [UnityTest]
        public IEnumerator TheYardTakesItsLookBackFromTheWarmUpsHall()
        {
            yield return LoadTheLobby();
            yield return null;
            Scene lobby = SceneManager.GetActiveScene();
            string yard = TheLook(), hall = "", after = "";
            Func<bool> gpuWas = ShaderWarmup.HasAGpu;
            Action<Camera, RenderTexture> renderWas = ShaderWarmup.Render;
            Action<Action> warmWas = StartWatch.WarmUp;
            var keptWas = new List<Material>(ShaderWarmup.Kept);
            var lines = new TestLines();
            Services.Register<ILog>(lines);
            GameMarks.ResetForTests();
            Scene boot = SceneManager.CreateScene("LobbySceneTests.Boot");
            try
            {
                ShaderWarmup.HasAGpu = () => true;                  // as on a phone
                ShaderWarmup.Render = (camera, target) => { };
                ShaderWarmup.NothingIsMade();
                StartWatch.WarmUp = back => warmWas(() =>
                {
                    hall = TheLook();
                    back();
                    after = TheLook();
                });
                SceneManager.SetActiveScene(boot);
                StartWatch.Begin();
                SceneManager.SetActiveScene(lobby);
                Assert.That(TheLook(), Is.EqualTo(yard));
                for (int i = 0; i < 600 && (after == "" || ShaderWarmup.Running != null); i++)
                {
                    yield return null;
                    Assert.That(TheLook(), Is.EqualTo(yard), "frame " + i);
                }
                Assert.That(hall, Is.Not.Empty.And.Not.EqualTo(yard), "the hall's look came on");
                Assert.That(after, Is.EqualTo(yard), "and went at once");
                Assert.That(ShaderWarmup.IsPrepared(), Is.True, "the next match finds its programs");
                Assert.That(entry.Stage.Hero, Is.Not.Null, "the lobby went on meanwhile");
                string line = lines.Lines.Find(l => l.StartsWith("print: [LoneWolf] start: files in at ", StringComparison.Ordinal));
                Assert.That(line, Does.Match(@", lobby built at \d+\.\d s \(yard \d+\.\d\d s, page \d+\.\d\d s\), seen at \d+\.\d s$"), "the start's line");
                Assert.That(entry.Took.yard > 0.0 && entry.Took.page > 0.0, Is.True);
            }
            finally
            {
                if (ShaderWarmup.Running != null)
                    ShaderWarmup.Running.Finish();
                ShaderWarmup.Kept.Clear();
                ShaderWarmup.Kept.AddRange(keptWas);
                ShaderWarmup.NothingIsMade();
                ShaderWarmup.HasAGpu = gpuWas;
                ShaderWarmup.Render = renderWas;
                StartWatch.WarmUp = warmWas;
                SceneManager.UnloadSceneAsync(boot);
            }
        }

        // everything a picture of the world hangs on that is set once for all
        static string TheLook()
        {
            var words = new List<string> { RenderSettings.skybox != null ? RenderSettings.skybox.name + RenderSettings.skybox.GetInstanceID() : "no sky",
                RenderSettings.fog.ToString(), RenderSettings.ambientMode.ToString(), RenderSettings.ambientLight.ToString(),
                RenderSettings.sun != null ? RenderSettings.sun.name : "no sun", "level " + QualitySettings.GetQualityLevel(), LobbyLook.IsOn.ToString() };
            foreach (int id in new[] { MapLook.FogColorId, MapLook.FogParamsId, MapLook.ToneId, MapLook.AdjustId, MapLook.PassesId, LobbyLook.OwnLightId,
                MapLook.AmbientHorizonId, MapLook.AmbientBelowId, MapLook.AmbientBelow2Id, MapLook.AmbientAboveId, MapLook.AmbientAbove2Id })
                words.Add(Shader.GetGlobalVector(id).ToString("F5"));
            foreach (int id in new[] { MapLook.LookOnId, MapLook.LowId, MapLook.FillSpecularId })
                words.Add(Shader.GetGlobalFloat(id).ToString("F5"));
            return string.Join(" | ", words);
        }

        /// <summary>A match begins in the yard: the door behind the hero rolls up and light falls on his back, then the match card is
        /// seen. The card is there from the first picture on (it takes the touches, its time runs): the start takes no longer. With
        /// calm motion on the card comes at once.</summary>
        [UnityTest]
        public IEnumerator AMatchBeginsWithTheYardsDoor([Values(false, true)] bool calm)
        {
            NewGame();
            bool? forced = CalmMotion.Forced;
            CalmMotion.Forced = calm;
            Loading.DelayForTest = 60.0;                                    // (no way on to the arena here)
            try
            {
                yield return LoadTheLobby();
                Lobby view = entry.View;
                LobbyStage stage = entry.Stage;
                view.Dialogs.CloseModal();
                yield return null;
                Assert.That((stage.Door.activeSelf, stage.DoorUp), Is.EqualTo((false, 0f)), "nothing of it is drawn in the lobby");
                float cool = stage.Lights[1].intensity, warm = stage.Lights[2].intensity;
                view.LoadMatch();
                yield return null;
                yield return null;
                if (calm)
                {
                    Assert.That((view.Match.resolvedStyle.opacity, stage.Door.activeSelf), Is.EqualTo((1f, false)));
                    yield break;
                }
                Assert.That(view.Match.resolvedStyle.opacity, Is.Zero, "the yard first");
                var over = (VisualElement)view.panel.Pick(view.StartButton.worldBound.center);
                Assert.That(view.Match == over || view.Match.Contains(over), Is.True, "the card takes the touches: " + over?.name);
                yield return Until(() => stage.DoorUp > 0f, "the door moves");
                Assert.That((entry.StageCovered, view.Match.resolvedStyle.opacity), Is.EqualTo((false, 0f)));
                yield return Until(() => stage.DoorUp >= 1f, "it is up");
                yield return null;
                Assert.That(view.Match.resolvedStyle.opacity, Is.EqualTo(1f), "then the card");
                Assert.That(stage.Lights[1].intensity, Is.EqualTo(cool * LobbyStage.DOOR_RIMS).Within(1e-3f), "light on his back");
                Assert.That(stage.Lights[2].intensity, Is.EqualTo(warm * LobbyStage.DOOR_RIMS).Within(1e-3f));
                Assert.That(view.Match.Progress, Is.GreaterThan(0.2), "the card's time ran meanwhile");
                yield return Until(() => entry.StageCovered, "and the yard is not drawn under it");
                Loading was = view.Match;
                view.LoadMatch(true);                                       // (a seat under a warm-up's card: SearchLobby.LoadMatch)
                was.RemoveFromHierarchy();
                yield return null;
                yield return null;
                Assert.That(view.Match, Is.Not.SameAs(was));
                Assert.That(view.Match.resolvedStyle.opacity, Is.EqualTo(1f), "the next card at once, not the yard once more");
            }
            finally
            {
                Loading.DelayForTest = 0.0;
                CalmMotion.Forced = forced;
            }
        }

        /// <summary>A graphics level picked in SETTINGS: its GPU programs are made as soon as the page closes, behind a plate over
        /// the whole lobby and not in the first fight, each level's once. A match that comes meanwhile takes the plate away (its
        /// card waits for them by itself).</summary>
        [UnityTest]
        public IEnumerator ANewGraphicsLevelIsSetUpBehindAPlateOnce()
        {
            Func<bool> gpu = Game.World.ShaderWarmup.HasAGpu;
            Action<Camera, RenderTexture> render = Game.World.ShaderWarmup.Render;
            bool automated = IntroSting.AutomatedRun;
            GameState game = NewGame();
            int drawn = 0, level = QualitySettings.GetQualityLevel();
            try
            {
                IntroSting.AutomatedRun = false;
                Loading.DelayForTest = 60.0;                                    // (no way on to the arena here)
                Game.World.ShaderWarmup.HasAGpu = () => true;                   // as on a phone (this run draws nothing)
                Game.World.ShaderWarmup.Render = (camera, picture) => drawn++;
                Game.World.ShaderWarmup.NothingIsMade();
                Game.World.ShaderWarmup.Made(1);                                // the app's start: MEDIUM is saved
                yield return LoadTheLobby();
                Lobby view = entry.View;
                VisualElement root = entry.Document.rootVisualElement;

                yield return Pick(game, 1);
                Assert.That(entry.Plate, Is.Null, "the level it had");
                yield return Pick(game, 2);
                Assert.That(entry.Plate, Is.Not.Null, "HIGH: never drawn by this run of the app");
                Assert.That(root[root.childCount - 1], Is.SameAs(entry.Plate), "over everything");
                Assert.That(entry.Plate.Q<Label>().text, Is.EqualTo("SETTING GRAPHICS..."));
                Assert.That(entry.Plate.resolvedStyle.backgroundColor.a, Is.EqualTo(1f), "nothing of the lobby is seen through it");
                Assert.That(drawn, Is.Zero, "its picture first");
                yield return null;
                Assert.That(entry.Plate.worldBound, Is.EqualTo(root.worldBound), "all of the screen: it takes every tap");
                yield return Until(() => entry.Plate == null, "the plate goes");
                Assert.That(drawn, Is.EqualTo(3 * Game.World.ShaderWarmup.FRAMES), "HIGH's programs were made");
                Assert.That(Game.World.ShaderWarmup.IsPrepared(), Is.True, "the match finds them");
                Assert.That((Game.World.MapLook.IsOn, Game.World.LobbyLook.IsOn), Is.EqualTo((false, true)), "the lobby has its own look again");
                Assert.That(RenderSettings.skybox, Is.SameAs(entry.Stage.Sky), "and its sky");
                foreach (int again in new[] { 1, 2 })
                {
                    yield return Pick(game, again);
                    Assert.That(entry.Plate, Is.Null, "level " + again + ": made before");
                }

                yield return Pick(game, 3);
                Assert.That(entry.Plate, Is.Not.Null, "EXTREME");
                view.LoadMatch();                                               // (the group's leader starts)
                yield return null;
                yield return null;
                yield return null;
                Assert.That(entry.Plate, Is.Null, "the match card is seen");
            }
            finally
            {
                if (Game.World.ShaderWarmup.Running != null)
                    Object.Destroy(Game.World.ShaderWarmup.Running.gameObject);
                Game.World.ShaderWarmup.HasAGpu = gpu;
                Game.World.ShaderWarmup.Render = render;
                Game.World.ShaderWarmup.NothingIsMade();
                Loading.DelayForTest = 0.0;
                IntroSting.AutomatedRun = automated;
                QualitySettings.SetQualityLevel(level, true);
            }
        }

        // SETTINGS opened, a level picked there, SETTINGS closed again; then the frame that sees it
        IEnumerator Pick(GameState game, int level)
        {
            entry.View.OpenSettings();
            yield return null;
            game.Settings["graphics"] = (long)level;
            game.EmitSettingsChanged();
            entry.View.FindSettings().ClosePanel();
            yield return null;
        }

        /// <summary>
        /// The integration (unity/integrate): with the app's hook (IntegrationHooks, set before the first scene loads)
        /// the hero is the chars lane's CharacterModel as lobby.gd makes it: the profile's outfit (a new install's here),
        /// no gun, pose_choice = Game.lobby_pose_clip(profile.lobby_pose) ("" = STAND TALL), play_lobby(true); the
        /// stage's quality lights its outfit's glow from MEDIUM up (_apply_quality: set_glow(g >= 1)).
        /// </summary>
        [UnityTest]
        public IEnumerator WithTheIntegrationsHookTheHeroIsTheCharacterModel()
        {
            Assert.That(heroWas, Is.EqualTo((Func<Transform, ICharacterModel>)IntegrationHooks.NewLobbyHero),
                "IntegrationHooks set it before the first scene loaded (as the scenes' entries register)");
            IntegrationHooks.InstallHero();
            yield return LoadTheLobby();
            var stage = entry.Stage;
            var model = stage.Hero as CharacterModel;
            Assert.That(model, Is.Not.Null, "LobbyStage.NewHero: lobby.gd's CharacterModel.new()");
            Assert.That(model.transform.parent.name, Is.EqualTo("Hero"), "on the podium, turned with hero_yaw");
            Assert.That(stage.Root.transform.Find("Hero/HeroStandIn"), Is.Null, "no capsule stand-in");
            Assert.That(model.Bundle, Is.EqualTo(CharacterModel.BundleId("")), "no profile: a new install's outfit");
            Assert.That(model.Locomotion.ShowWeapon, Is.False, "setup(bundle, false): no gun");
            Assert.That(model.PoseChoice, Is.EqualTo(CharacterClips.EASY), "lobby_pose \"\": the game's own, at ease");
            Assert.That(model.Playback.InLobby, Is.True, "play_lobby(true)");
            Assert.That(model.Playback.Current, Is.EqualTo(CharacterClips.LobbyEasy), "the lobby's loop: he stands at ease");
            Assert.That(IntegrationHooks.LobbyPoseClip("random"), Is.EqualTo(""), "a random gesture now and then");
            Assert.That(IntegrationHooks.LobbyPoseClip("lobby_hip"), Is.EqualTo("lobby_hip"));
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That(model.WeaponShown || model.HolsterShown, Is.False, "no gun in the lobby, none on the back");
            Assert.That(model.Animating, Is.True);
            FarFightersSceneTests.AssertOwnShaders("the lobby");
            // the containers' steel and seals (container.glb's own materials, as Godot imports them)
            Material[] stack = stage.Backdrop.transform.Find("Stack_0").GetComponentInChildren<MeshRenderer>().sharedMaterials;
            Material steel = Array.Find(stack, m => m.name == "Own_Metal"), seal = Array.Find(stack, m => m.name == "Own_Rubber");
            Assert.That((steel.GetFloat("_Metallic"), steel.GetFloat("_Roughness")), Is.EqualTo((0.8f, 0.45f)));
            Assert.That((seal.GetFloat("_Metallic"), seal.GetFloat("_Roughness")), Is.EqualTo((0f, 0.9f)));
            Assert.That(steel.GetVector("_BaseColor").x, Is.EqualTo(0.3725f).Within(1e-3), "0.1144 linear, as sRGB");
            stage.SetQuality(0, true);
            Assert.That(model.Glowing, Is.False, "LOW: no outfit glow");
            stage.SetQuality(1, true);
            Assert.That(model.Glowing, Is.True, "MEDIUM and up: set_glow(true)");
        }

        /// <summary>
        /// The integration (unity/integrate): with the app's hooks the coins lane's pages and popups share the lobby's
        /// own popup stack (CoinsFrame.LobbyFrame: the scene's LobbyDialogs), the COINS pill opens the coins lane's page
        /// (no stand-in page), and the bare lobby's seams go to the coins lane's notices (nothing to say here: no
        /// server).
        /// </summary>
        [UnityTest]
        public IEnumerator WithTheIntegrationsHooksTheCoinsShareTheLobbysPopupStack()
        {
            var keep = (LobbyHooks.OpenCoins, LobbyHooks.BareLobby, LobbyHooks.ServerFull, CoinsFrame.LobbyFrame);
            IntegrationHooks.InstallPopups();
            try
            {
                yield return LoadTheLobby();
                Lobby view = entry.View;
                Assert.That(CoinsFrame.For(view), Is.SameAs(view.Dialogs), "one popup stack: lobby.dialogs");
                Assert.That(LobbyHooks.BareLobby, Is.Not.Null, "COINS RESTORED and the WELCOME BONUS: CoinsPopups.BareLobby");
                Assert.That(LobbyHooks.ServerFull, Is.Not.Null, "SERVER IS FULL: CoinsPopups.FullNotice");
                view.WalletBar.Q<UiButton>("CoinPill").EmitPressed();
                Assert.That(view.Dialogs.Modal, Is.Null, "the coins lane's page (no server: none), not the stand-in");
                for (int i = 0; i < 5; i++)
                    yield return null;
                Assert.That(view.Dialogs.Modal, Is.Null, "a bare lobby with nothing to say");
                IPopupFrame frame = view.Dialogs;
                UiBox body = frame.OpenPage("COINS", false);
                Assert.That(view.Dialogs.Modal, Is.Not.Null);
                Assert.That(body.name, Is.EqualTo("PageBody"));
                frame.Back();
                Assert.That(view.Dialogs.Modal, Is.Null, "back closes it");
            }
            finally
            {
                (LobbyHooks.OpenCoins, LobbyHooks.BareLobby, LobbyHooks.ServerFull, CoinsFrame.LobbyFrame) = keep;
            }
        }
    }
}
