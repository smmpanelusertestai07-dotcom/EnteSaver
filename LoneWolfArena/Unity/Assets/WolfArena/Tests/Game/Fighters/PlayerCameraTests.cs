using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The over-the-shoulder camera (PlayerCamera, unity/arena STEP 1b) against Goldens/Arena/camera.json, which Godot
    /// 4.7.2 wrote by running player.gd at the pin: player.gd's constants and its camera's near and far, and the hip
    /// poses (the camera's place, forward and up after 2.5 s still, so the rig's lerps have settled) of the standing,
    /// crouching and prone bodies, the pitch clamped at both ends. The spring's pull-in (spring_on_floor's place) and
    /// ADS come with STEP 1e.
    /// </summary>
    public class PlayerCameraTests
    {
        const float Dt = 1f / 60f;
        static readonly string[] HipPoses = { "stand_level", "stand_up", "crouch_down", "prone", "pitch_past_min" };

        Dictionary<string, object> golden;
        GameObject cameraObject;

        [OneTimeSetUp]
        public void LoadTheGolden()
        {
            golden = Golden.Load("camera.json");
        }

        [TearDown]
        public void RemoveTheCamera()
        {
            if (cameraObject != null)
                Object.DestroyImmediate(cameraObject);
        }

        PlayerCamera NewRig()
        {
            cameraObject = new GameObject("PlayerCameraTests", typeof(Camera));
            return new PlayerCamera(cameraObject.GetComponent<Camera>());
        }

        [Test]
        public void TheConstantsArePlayerGds()
        {
            var c = Golden.Obj(golden["constants"]);
            Assert.That(PlayerCamera.CAM_HEIGHT, Is.EqualTo(Golden.F(c["CAM_HEIGHT"])));
            Assert.That(PlayerCamera.CAM_SHOULDER, Is.EqualTo(Golden.F(c["CAM_SHOULDER"])));
            Assert.That(PlayerCamera.CAM_RAISE, Is.EqualTo(Golden.F(c["CAM_RAISE"])));
            Assert.That(PlayerCamera.CAM_DIST, Is.EqualTo(Golden.F(c["CAM_DIST"])));
            Assert.That(PlayerCamera.FOV_HIP, Is.EqualTo(Golden.F(c["FOV_HIP"])));
            Assert.That(PlayerCamera.PITCH_MIN, Is.EqualTo(Golden.F(c["PITCH_MIN"])));
            Assert.That(PlayerCamera.PITCH_MAX, Is.EqualTo(Golden.F(c["PITCH_MAX"])));
            var rig = Golden.Obj(golden["rig"]);
            Assert.That(PlayerCamera.NEAR, Is.EqualTo(Golden.F(rig["camera_near"])));
            Assert.That(PlayerCamera.FAR, Is.EqualTo(Golden.F(rig["camera_far"])));
        }

        [Test]
        public void TheCameraTakesPlayerGdsLens()
        {
            var camera = NewRig().Camera;
            Assert.That(camera.fieldOfView, Is.EqualTo(PlayerCamera.FOV_HIP), "Godot's fov is vertical, as Unity's");
            Assert.That(camera.nearClipPlane, Is.EqualTo(PlayerCamera.NEAR));
            Assert.That(camera.farClipPlane, Is.EqualTo(PlayerCamera.FAR));
        }

        [TestCaseSource(nameof(HipPoses))]
        public void TheCameraStandsWherePlayerGdsDoes(string name)
        {
            var pose = Golden.Named(golden["poses"], name);
            Assert.That(pose["ads"], Is.EqualTo(false), name + " is a hip pose");
            bool prone = Golden.S(pose["stance"]) == "PRONE";
            var feet = Golden.U(pose["feet"]);
            var head = Golden.U(pose["head"]);
            float yaw = Golden.F(pose["yaw"]);
            float pitch = Golden.F(pose["pitch"]);
            // the spring arm: it starts at the pivot and is this long
            Golden.Near(new GVec3(PlayerCamera.CAM_SHOULDER, PlayerCamera.CAM_RAISE, 0f), Golden.G(pose["pivot"]), 1e-6f,
                name + " pivot");
            Assert.That(PlayerCamera.SpringFor(prone), Is.EqualTo(Golden.F(pose["spring_length"])).Within(1e-5f), name);

            // 2.5 s still at 60 frames a second from a standing start, as Godot made the pose
            var rig = NewRig();
            for (int frame = 0; frame < 150; frame++)
                rig.Follow(feet, head.y - feet.y, yaw, pitch, prone, Dt);
            Assert.That(rig.CamY, Is.EqualTo(head.y - feet.y).Within(1e-5f), name + ": the eye height + 0.02");
            Assert.That(rig.SpringLength, Is.EqualTo(Golden.F(pose["spring_length"])).Within(1e-5f), name);
            var t = rig.Camera.transform;
            Golden.Near(t.position, Golden.U(pose["camera"]), 1e-4f, name + " camera");
            Golden.Near(t.forward, Golden.U(pose["forward"]), 1e-5f, name + " forward");
            Golden.Near(t.up, Golden.U(pose["up"]), 1e-5f, name + " up");
            Assert.That(rig.Camera.fieldOfView, Is.EqualTo(Golden.F(pose["fov"])), name);
        }

        [Test]
        public void ThePitchStopsAtPlayerGdsLimits()
        {
            // spring_on_floor looks up past PITCH_MAX (its place waits for the spring's pull-in, STEP 1e; its turn does not)
            var up = Golden.Named(golden["poses"], "spring_on_floor");
            var view = PlayerCamera.ViewRotation(Golden.F(up["yaw"]), Golden.F(up["pitch"]));
            Golden.Near(view * Vector3.forward, Golden.U(up["forward"]), 1e-5f, "spring_on_floor forward");
            Golden.Near(view * Vector3.up, Golden.U(up["up"]), 1e-5f, "spring_on_floor up");
            // pitch_past_min looks down past PITCH_MIN
            var down = Golden.Named(golden["poses"], "pitch_past_min");
            view = PlayerCamera.ViewRotation(Golden.F(down["yaw"]), Golden.F(down["pitch"]));
            Golden.Near(view * Vector3.forward, Golden.U(down["forward"]), 1e-5f, "pitch_past_min forward");
            float pitchDeg = Mathf.Asin((view * Vector3.forward).y) * Mathf.Rad2Deg;
            Assert.That(pitchDeg, Is.EqualTo(PlayerCamera.PITCH_MIN).Within(1e-3f));
        }

        [Test]
        public void TheRigEasesAtPlayerGdsRates()
        {
            // player.gd _process: _cam_y = lerpf(_cam_y, target_y, 1.0 - exp(-10.0 * delta)) and
            // spring_length = lerpf(spring_length, dist, 1.0 - exp(-12.0 * delta)), dist 0.9 * CAM_DIST prone
            var rig = NewRig();
            Assert.That(rig.CamY, Is.EqualTo(PlayerCamera.CAM_HEIGHT), "the rig starts at the standing height");
            Assert.That(rig.SpringLength, Is.EqualTo(PlayerCamera.CAM_DIST));
            rig.Follow(Vector3.zero, 0.42f, 0f, 0f, true, Dt);
            Assert.That(rig.CamY, Is.EqualTo(1.62 + (0.42 - 1.62) * (1.0 - Math.Exp(-10.0 / 60.0))).Within(1e-5));
            Assert.That(rig.SpringLength, Is.EqualTo(3.25 + (2.925 - 3.25) * (1.0 - Math.Exp(-12.0 / 60.0))).Within(1e-5));
            float camY = rig.CamY;
            float spring = rig.SpringLength;
            rig.Follow(Vector3.zero, 0.42f, 0f, 0f, true, 0f);
            Assert.That(rig.CamY, Is.EqualTo(camY), "no time, no easing");
            Assert.That(rig.SpringLength, Is.EqualTo(spring));
            // the camera follows the drawn feet at once (only the rig's height and the spring ease)
            var feet = new Vector3(4f, 1f, -2f);
            rig.Follow(feet, 0.42f, 0f, 0f, true, 0f);
            var expected = PlayerCamera.CameraPosition(feet + Vector3.up * camY, PlayerCamera.ViewRotation(0f, 0f), spring);
            Golden.Near(rig.Camera.transform.position, expected, 1e-5f, "the camera over the drawn feet");
        }
    }
}
