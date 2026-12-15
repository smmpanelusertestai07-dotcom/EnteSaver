using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// Wardrobe lane, PlayMode: WARDROBE on the Lobby scene (lobby.gd on main, 63d87e2: _open_wardrobe, _ward_view,
    /// _move_camera, _process's camera move, _close_wardrobe) through LobbyHooks.OpenWardrobe as App/WardrobeHooks.cs
    /// sets it: the wardrobe's screen on the scene's stage (LobbyWardrobeStage), the lobby's own frame (LobbyEntry, from
    /// the lobby's start) moving the camera over 0.45 s to the view that puts the hero at WARD_X of the screen's width,
    /// a card dressing the hero (the capsule stand-in here: no chars hook), and BACK putting the saved outfit back and
    /// the camera on the main view. As LobbySceneTests: the tests' services only, an empty scene active when each test
    /// ends.
    /// </summary>
    public class WardrobeSceneTests
    {
        LobbyEntry entry;
        Func<Transform, ICharacterModel> heroWas;
        Action<Lobby> openWas;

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
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            LobbyStage.NewHero = null;
            LobbyStage.HeroYaw = LobbyStage.MODEL_YAW;
            Game.World.GraphicsLevels.Scale3D = 1f;
        }

        // The app's hooks as the class found them, put back once it is done (for the scenes later tests load).
        [OneTimeSetUp]
        public void KeepTheHooks()
        {
            heroWas = LobbyStage.NewHero;
            openWas = LobbyHooks.OpenWardrobe;
        }

        [OneTimeTearDown]
        public void PutBackTheHooks()
        {
            LobbyStage.NewHero = heroWas;
            LobbyHooks.OpenWardrobe = openWas;
        }

        [SetUp]
        public void OnlyTheTestsServices()
        {
            ResetTheServices();
            UiServices.Register();
            Services.Register<ISceneFlow>(new RecordingFlow());
            WardrobeHooks.Install();
            entry = null;
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            var lobby = SceneManager.GetSceneByName(SceneNames.Lobby);
            if (lobby.IsValid() && lobby.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("WardrobeSceneTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(lobby);
            }
            ResetTheServices();
        }

        IEnumerator LoadTheLobby()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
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

        static IEnumerator UntilTheCameraIsThere(LobbyStage stage)
        {
            float until = Time.realtimeSinceStartup + 5f;
            while (stage.CameraMoving)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the camera gets there (0.45 s)");
                yield return null;
            }
        }

        static UiButton Item(Wardrobe w, string name)
        {
            foreach (var b in w.Items)
                if (string.Equals(b.name, name, StringComparison.Ordinal))
                    return b;
            Assert.Fail("no item " + name);
            return null;
        }

        [Test]
        public void TheViewsPutTheHeroWhereLobbyGdPutsHim()
        {
            // _cam_x: the hero (x = 0) at `frac` of the screen's width, whatever its aspect
            Assert.That(LobbyStage.CamX(0.5, LobbyStage.CAM_DIST, 16.0 / 9.0), Is.EqualTo(0.0).Within(1e-12), "HERO_X: the middle");
            double x = LobbyStage.CamX(WardrobeRules.WARD_X, LobbyStage.CAM_WARD_DIST, 16.0 / 9.0);
            Assert.That(x, Is.EqualTo(-0.28 * 2.0 * Math.Tan(19.0 * Math.PI / 180.0) * (16.0 / 9.0) * 3.75).Within(1e-6),
                "-(frac - 0.5) * 2 * tan(fov / 2) * aspect * dist");
            Assert.That(x, Is.EqualTo(-1.2855).Within(1e-4), "about 1.29 m left of the hero on a 16:9 screen");
            Assert.That(LobbyStage.CamX(WardrobeRules.WARD_X, LobbyStage.CAM_WARD_DIST, 2.0), Is.LessThan(x), "a wider screen: further left");
            var (pos, look) = LobbyStage.WardView(16.0 / 9.0);
            Assert.That((pos.y, pos.z, look.y, look.z), Is.EqualTo((1f, 3.75f, 1.13f, 0f)), "CAM_WARD_Y, CAM_WARD_DIST, CAM_WARD_LOOK_Y");
            Assert.That(look.x, Is.EqualTo(pos.x), "straight ahead");
            Assert.That(pos.x, Is.EqualTo((float)x));
            var (mpos, mlook) = LobbyStage.MainView(16.0 / 9.0);
            Assert.That((mpos.x, mpos.y, mpos.z), Is.EqualTo((0f, LobbyStage.CAM_Y, LobbyStage.CAM_DIST)), "the hero alone in the middle");
            Assert.That((mlook.x, mlook.y, mlook.z), Is.EqualTo((0f, LobbyStage.CAM_LOOK_Y, 0f)));
            Assert.That(LobbyStage.CAM_MOVE_S, Is.EqualTo(0.45));
        }

        [Test]
        public void APaymentsToastIsTheSocialLanesOnceItsHooksAreIn()
        {
            // lobby_coins.gd PillFx._on_added: "+N COINS ADDED" through LobbyNet.toast, which the social lane's hooks set
            // before the first scene (PillFx.Toast). TODO(social): not on this base; the integration drops this Ignore
            // with the social lane's merge, so a hook left unset fails here.
            if (PillFx.Toast == null)
                Assert.Ignore("TODO(social): PillFx.Toast waits for the social lane's LobbyNet.toast (lobby_net.gd)");
            Assert.That(PillFx.Toast, Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator TheLobbysFrameMovesTheCameraFromItsStart()
        {
            // lobby.gd _process moves the camera whoever asked (_move_camera): LobbyEntry runs it from the lobby's start,
            // before WARDROBE ever opened
            yield return LoadTheLobby();
            var stage = entry.Stage;
            var cam = stage.Camera;
            yield return null;
            Assert.That(Wardrobe.Find(entry.View), Is.Null, "WARDROBE never opened");
            stage.MoveCamera(true);
            Assert.That(stage.CameraMoving, Is.True);
            yield return UntilTheCameraIsThere(stage);
            var (pos, _) = LobbyStage.WardView(stage.Aspect());
            Assert.That(Vector3.Distance(cam.transform.position, GodotSpace.ToUnity(pos)), Is.LessThan(1e-3f), "_ward_view");
            stage.MoveCamera(false);
            yield return UntilTheCameraIsThere(stage);
            var (mpos, _) = LobbyStage.MainView(stage.Aspect());
            Assert.That(Vector3.Distance(cam.transform.position, GodotSpace.ToUnity(mpos)), Is.LessThan(1e-3f), "_main_view");
        }

        [UnityTest]
        public IEnumerator WardrobeTakesTheCameraToTheHeroOnTheRightAndBackBringsItBack()
        {
            Assert.That(LobbyHooks.OpenWardrobe, Is.EqualTo((Action<Lobby>)WardrobeHooks.Open), "WardrobeHooks.Install");
            yield return LoadTheLobby();
            var stage = entry.Stage;
            var cam = stage.Camera;
            Lobby view = entry.View;
            var hero = (CapsuleHero)stage.Hero;
            yield return null;
            Assert.That(stage.CameraOnWardrobe, Is.False);
            Assert.That(stage.CameraMoving, Is.False, "at rest on the main view");
            int plays = hero.LobbyPlays;

            view.BottomBar.Q<UiButton>("BundlesButton").EmitPressed();
            var w = Wardrobe.Find(view);
            Assert.That(w, Is.Not.Null, "lobby.wardrobe_ui");
            Assert.That(w.IsOpen, Is.True);
            Assert.That(w.Stage, Is.InstanceOf<LobbyWardrobeStage>());
            Assert.That(((LobbyWardrobeStage)w.Stage).Stage, Is.SameAs(stage), "the scene's stage");
            Assert.That(w.Stage.Worn, Is.EqualTo(""), "the capsule, no profile: no outfit");
            Assert.That(w.Layer.parent, Is.SameAs(view), "a layer of the lobby's own");
            Assert.That(view.ModalOpen(), Is.False, "_modal_open does not count the wardrobe");
            Assert.That(w.DragAllowed(), Is.True, "the wardrobe's drag right of the items");
            var vs = new Vector2(Screen.width, Screen.height);
            Assert.That(HeroDrag.InZone(view, new Vector2(0.9f * vs.x, 0.3f * vs.y), vs), Is.True, "the drag's zone: WARDROBE's");
            Assert.That(HeroDrag.InZone(view, new Vector2(0.4f * vs.x, 0.5f * vs.y), vs), Is.False, "not over the items");
            Assert.That(stage.CameraOnWardrobe, Is.True);
            Assert.That(stage.CameraMoving, Is.True, "on its way");
            var (pos, look) = LobbyStage.WardView(stage.Aspect());
            Assert.That(stage.CameraToPos, Is.EqualTo(GodotSpace.ToUnity(pos)));
            Assert.That(stage.CameraToLook, Is.EqualTo(GodotSpace.ToUnity(look)));
            yield return UntilTheCameraIsThere(stage);
            Assert.That(Vector3.Distance(cam.transform.position, GodotSpace.ToUnity(pos)), Is.LessThan(1e-3f), "_ward_view");
            var heroAt = cam.WorldToViewportPoint(GodotSpace.ToUnity(new GVec3(0f, LobbyStage.CAM_WARD_LOOK_Y, 0f)));
            Assert.That(heroAt.x, Is.EqualTo(WardrobeRules.WARD_X).Within(0.005f), "the hero at WARD_X of the screen's width");
            Assert.That(heroAt.y, Is.EqualTo(0.5f).Within(0.005f));

            // a card dresses the hero at once; the screen's size followed
            Item(w, "Bundle_blaze").EmitPressed();
            Assert.That(hero.Bundle, Is.EqualTo("blaze"), "lobby.wear(id)");
            stage.FollowViewport();
            Assert.That(Vector3.Distance(cam.transform.position, GodotSpace.ToUnity(pos)), Is.LessThan(1e-3f), "at rest: there at once");
            for (int i = 0; i < 3; i++)
                yield return null;

            // BACK: the saved outfit back (none), the lobby's loop again, the camera back on the main view
            w.Layer.Q<UiButton>("BackButton").EmitPressed();
            Assert.That(w.IsOpen, Is.False);
            Assert.That(hero.Bundle, Is.EqualTo(""), "the saved outfit (none without a profile)");
            Assert.That(hero.LobbyPlays, Is.EqualTo(plays + 1), "play_lobby(true)");
            Assert.That(stage.CameraOnWardrobe, Is.False);
            Assert.That(view.ModalOpen(), Is.False);
            var (mpos, mlook) = LobbyStage.MainView(stage.Aspect());
            yield return UntilTheCameraIsThere(stage);
            Assert.That(Vector3.Distance(cam.transform.position, GodotSpace.ToUnity(mpos)), Is.LessThan(1e-3f), "_main_view");
            Assert.That(Vector3.Angle(cam.transform.forward, GodotSpace.ToUnity(mlook) - cam.transform.position), Is.LessThan(0.05f),
                "looking at the hero again");
            var back = cam.WorldToViewportPoint(GodotSpace.ToUnity(new GVec3(0f, LobbyStage.CAM_LOOK_Y, 0f)));
            Assert.That(back.x, Is.EqualTo(0.5f).Within(0.005f), "the hero in the middle");

            // the hook again: the same screen on the same stage
            view.OpenWardrobe();
            Assert.That(Wardrobe.Find(view), Is.SameAs(w));
            Assert.That(w.IsOpen, Is.True);
            Assert.That(stage.CameraOnWardrobe, Is.True);
            view.GoBack();
            Assert.That(w.IsOpen, Is.False, "Android back");
            yield return null;
        }
    }
}
