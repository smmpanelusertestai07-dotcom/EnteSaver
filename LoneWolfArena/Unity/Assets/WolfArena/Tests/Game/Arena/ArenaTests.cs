using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The TRAINING GROUND's start (Arena, unity/arena STEP 1b; arena.gd _ready's map.build(self) and _spawn_fighters):
    /// the greybox built under the arena, the player's standing capsule at spawn A facing spawn A's yaw, and the camera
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
        public void ThePlayerIsDrawnAsTheStandingCapsule()
        {
            var map = new GreyboxMap();
            var arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera);
            var body = arena.Player.Body;
            Assert.That(body.parent, Is.SameAs(arena.Player.transform));
            Assert.That(body.gameObject.layer, Is.EqualTo(Layers.Actors));
            Assert.That(body.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(Greybox.PrimitiveMesh(PrimitiveType.Capsule)));
            var renderer = body.GetComponent<MeshRenderer>();
            Assert.That(renderer.sharedMaterial.shader, Is.SameAs(Greybox.Shader));
            Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), "the body casts the sun's shadow");
            // fighter.gd's standing capsule: radius 0.36 (0.72 m wide), STAND_HEIGHT 1.8 tall, standing on the floor
            Golden.Near(renderer.bounds.size, new Vector3(0.72f, 1.8f, 0.72f), 1e-4f, "the capsule's size");
            Golden.Near(renderer.bounds.center, map.SpawnA + new Vector3(0f, 0.9f, 0f), 1e-4f, "the capsule's centre");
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
