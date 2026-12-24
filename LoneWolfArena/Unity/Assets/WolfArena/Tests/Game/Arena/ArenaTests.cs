using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The TRAINING GROUND's start (Arena, unity/arena STEP 1b; arena.gd _ready's map.build(self) and _spawn_fighters):
    /// the greybox built under the arena, the player drawn as the character model (chars lane) at spawn A facing spawn
    /// A's yaw, and the camera
    /// behind its right shoulder at Goldens/Arena/camera.json's offset (its stand_level pose looks as spawn A does:
    /// the same yaw, level).
    /// </summary>
    public class ArenaTests
    {
        GDict cameraGolden;
        GameObject parent;
        Camera camera;

        [OneTimeSetUp]
        public void LoadTheGolden()
        {
            cameraGolden = Golden.Load("camera.json");
        }

        [SetUp]
        public void MakeTheScene()
        {
            parent = new GameObject("ArenaTests");
            camera = new GameObject("ArenaTests camera", typeof(Camera)).GetComponent<Camera>();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            Feel.All(false);
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
        }

        [Test]
        public void TheArenaBuildsTheMapAndPutsThePlayerAtSpawnA()
        {
            var map = new GreyboxMap();
            var arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera);
            Assert.That(arena.transform.parent, Is.SameAs(parent.transform));
            Assert.That(arena.Map, Is.SameAs(map));
            Assert.That(map.Root.transform.parent, Is.SameAs(arena.transform), "map.build(self)");
            var player = arena.Player;
            Assert.That(player.name, Is.EqualTo("Player"));
            Assert.That(player.transform.parent, Is.SameAs(arena.transform));
            Assert.That(player.gameObject.layer, Is.EqualTo(Layers.Body));
            Golden.Near(player.transform.position, map.SpawnA, 1e-6f, "the player at spawn A");
            Golden.Near(player.transform.position, new Vector3(-23f, 0f, 0f), 1e-6f, "spawn A: the west alcove's mouth");
            Assert.That(player.AimYaw, Is.EqualTo(map.SpawnAYaw));
            Assert.That(player.AimPitch, Is.Zero);
            Golden.Near(player.transform.forward, Vector3.right, 1e-6f, "spawn A's yaw faces the middle (east)");
        }

        [Test]
        public void TheCameraIsBehindTheRightShoulderAtTheGoldensOffset()
        {
            var pose = Golden.Named(cameraGolden["poses"], "stand_level");
            var map = new GreyboxMap();
            Assert.That(Golden.F(pose["yaw"]), Is.EqualTo(map.SpawnAYaw).Within(1e-6f), "stand_level looks as spawn A does");
            Assert.That(Golden.F(pose["pitch"]), Is.Zero);
            Feel.OldView = true;                // (the golden's view is 68 degrees high)
            var arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera);
            var offset = Golden.U(pose["camera"]) - Golden.U(pose["feet"]);
            var t = camera.transform;
            Golden.Near(t.position - arena.Player.transform.position, offset, 1e-4f, "the camera's offset from the feet");
            // 3.25 m behind (west), 1.82 m up (CAM_HEIGHT + CAM_RAISE), 0.55 m to the right (Godot +Z: Unity -Z)
            Golden.Near(t.position, new Vector3(-26.25f, 1.82f, -0.55f), 1e-4f, "the camera at spawn A");
            Golden.Near(t.forward, Golden.U(pose["forward"]), 1e-5f, "the camera looks along the aim");
            Golden.Near(t.up, Golden.U(pose["up"]), 1e-5f, "the camera's up");
            Assert.That(camera.fieldOfView, Is.EqualTo(Golden.F(pose["fov"])));
            Assert.That(camera.nearClipPlane, Is.EqualTo(PlayerCamera.NEAR));
            Assert.That(camera.farClipPlane, Is.EqualTo(PlayerCamera.FAR));
            Assert.That(arena.Player.Rig.Camera, Is.SameAs(camera));
        }

        [Test]
        public void ThePlayerIsDrawnAsTheCharacterModel()
        {
            var map = new GreyboxMap();
            var arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera);
            var model = arena.Player.Model;
            Assert.That(model, Is.Not.Null, "character.glb is in Resources/Art/character");
            var body = arena.Player.Body;
            Assert.That(body, Is.SameAs(model.transform), "fighter.gd's model");
            Assert.That(body.name, Is.EqualTo("Model"));
            Assert.That(body.parent, Is.SameAs(arena.Player.transform));
            Assert.That(body.gameObject.layer, Is.EqualTo(Layers.Actors));
            Golden.Near(body.position, map.SpawnA, 1e-5f, "the model's origin at the feet, at spawn A");
            Assert.That(model.Bundle, Is.EqualTo("default"), "a new install's outfit: ROOKIE");
            Assert.That(model.Shows("Outfit_default_Top") && model.Shows("Body_Head") && model.Shows("Hair_Default"), Is.True);
            Assert.That(model.Shows("Body_Feet"), Is.False, "ROOKIE's shoes enclose the feet");
            Assert.That(model.Shows("Outfit_wolf_Hood"), Is.False, "another bundle's piece");
            // one renderer draws what the model wears: the outfit's pieces in one mesh on the rig
            Assert.That(model.Renderers, Has.Count.EqualTo(1), "one renderer");
            Assert.That(model.GetComponentsInChildren<SkinnedMeshRenderer>(true), Has.Length.EqualTo(1), "one skinned mesh");
            SkinnedMeshRenderer r = model.BodyRenderer;
            Assert.That(r, Is.SameAs(model.Renderers[0]));
            Assert.That(r.transform.parent, Is.SameAs(model.RootScene), "on the rig");
            Assert.That(r.gameObject.layer, Is.EqualTo(Layers.Actors), r.name);
            Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), r.name + " casts the sun's shadow");
            Assert.That(r.enabled, Is.True, "shown");
            Shader surface = MapMaterials.LoadShader(CharacterModel.SurfaceShader);
            foreach (Material m in r.sharedMaterials)
                Assert.That(m.shader, Is.SameAs(surface), m.name + ": the character's shader (_fix_materials)");
            Assert.That(model.Worn, Has.Count.EqualTo(14), "ROOKIE: 7 body parts, 3 of the face, the hair, 3 pieces");
            // the bind pose stands on the floor, 1.78 m tall (manifest.json height_m 1.783)
            Assert.That(model.Bone("head").position.y, Is.InRange(1.5f, 1.75f), "the head bone");
            Assert.That(model.Bone("foot_l").position.y, Is.InRange(0.02f, 0.15f), "the ankle");
            Assert.That(body.GetComponentsInChildren<Collider>(), Is.Empty, "the body is drawn only: FighterMotion moves it through the boxes as data");
        }

        [Test]
        public void AnArenaNeedsAMapItsBoxesAndACamera()
        {
            Assert.Throws<ArgumentNullException>(() => Arena.Create(parent.transform, null, GreyboxMap.NewMotionWorld(), camera));
            Assert.Throws<ArgumentNullException>(() => Arena.Create(parent.transform, new GreyboxMap(), null, camera));
            Assert.Throws<ArgumentNullException>(() => Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), null));
            Assert.That(parent.transform.childCount, Is.Zero, "nothing is built");
        }
    }
}
