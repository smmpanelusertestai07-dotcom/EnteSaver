using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The over-the-shoulder camera (PlayerCamera, unity/arena STEP 1b, in full with STEP 1e) against
    /// Goldens/Arena/camera.json, which Godot 4.7.2 wrote by running player.gd at the pin: player.gd's constants and its
    /// camera's near and far; the poses with nothing near the camera (its place, forward and up after 2.5 s still, so
    /// the rig's lerps have settled), standing, crouching, prone, the pitch clamped at both ends and aiming down the
    /// sight (ADS_DIST, ADS_PIVOT, the gun's ads_fov); the spring arm's stop on the floor at cast_motion's step
    /// (SafeFraction); the own model hidden in the scope alone (Thinning says the rest); the physics tick turning the
    /// spring arm to the aim of that moment before it sweeps (player.gd _sync_aim_rig), and the player's frame sweeping
    /// it once more when no sweep went along the view it draws (a frame without a tick, a turn after the tick). The
    /// pull-in against walls and the floor in the engine's own frame loop: WolfArena.App.Tests ArenaCameraTests.
    /// The view is narrower than Godot's and goes sooner to a stance and a sight (lane aim): what the golden says of the
    /// view's angle and of those two eases is held with Feel.OldView, and the new numbers beside it.
    /// </summary>
    public class PlayerCameraTests
    {
        const float Dt = 1f / 60f;
        // camera.json's poses whose camera touches nothing (no collider stands near Godot's CAM_AT in this scene either)
        static readonly string[] OpenPoses = { "stand_level", "stand_up", "crouch_down", "prone", "pitch_past_min", "ads" };

        GDict golden;
        GameObject cameraObject;

        [OneTimeSetUp]
        public void LoadTheGolden()
        {
            golden = Golden.Load("camera.json");
        }

        [TearDown]
        public void RemoveTheCamera()
        {
            Feel.All(false);
            if (cameraObject != null)
                Object.DestroyImmediate(cameraObject);
        }

        PlayerCamera NewRig()
        {
            cameraObject = new GameObject("PlayerCameraTests", typeof(Camera));
            return new PlayerCamera(cameraObject.GetComponent<Camera>());
        }

        static GVec3 Godot(Vector3 v) => new GVec3(v.x, v.y, v.z);

        [Test]
        public void TheConstantsArePlayerGds()
        {
            var c = Golden.Obj(golden["constants"]);
            Assert.That(PlayerCamera.CAM_HEIGHT, Is.EqualTo(Golden.F(c["CAM_HEIGHT"])));
            // (where the view hangs now: TheViewStandsAtHisHeadsHeightThreeMetresBehindHim)
            Assert.That(PlayerCamera.CAM_SHOULDER_OLD, Is.EqualTo(Golden.F(c["CAM_SHOULDER"])));
            Assert.That(PlayerCamera.CAM_RAISE_OLD, Is.EqualTo(Golden.F(c["CAM_RAISE"])));
            Assert.That(PlayerCamera.CAM_DIST_OLD, Is.EqualTo(Golden.F(c["CAM_DIST"])));
            Assert.That(PlayerCamera.CAM_RADIUS, Is.EqualTo(Golden.F(c["CAM_RADIUS"])));
            // (nearer than Godot's 0.45: down to there he is a drawing one looks through, CameraAtWallsTests)
            Assert.That(Golden.F(c["HEAD_CLEAR"]), Is.EqualTo(0.45f), "(ours: Thinning, never gone but for what is at the lens)");
            Assert.That(PlayerCamera.ADS_DIST, Is.EqualTo(Golden.F(c["ADS_DIST"])));
            Assert.That(PlayerCamera.FOV_HIP_OLD, Is.EqualTo(Golden.F(c["FOV_HIP"])));
            Assert.That(PlayerCamera.PITCH_MIN, Is.EqualTo(Golden.F(c["PITCH_MIN"])));
            Assert.That(PlayerCamera.PITCH_MAX, Is.EqualTo(Golden.F(c["PITCH_MAX"])));
            Assert.That(Player.AIR_LOOK_RETURN, Is.EqualTo(Golden.F(c["AIR_LOOK_RETURN"])));
            Assert.That(Player.MOVE_FACE_MIN, Is.EqualTo(Golden.F(c["MOVE_FACE_MIN"])));
            var rig = Golden.Obj(golden["rig"]);
            Assert.That(PlayerCamera.NEAR, Is.EqualTo(Golden.F(rig["camera_near"])));
            Assert.That(PlayerCamera.FAR, Is.EqualTo(Golden.F(rig["camera_far"])));
            Assert.That(Golden.F(rig["sphere_radius"]), Is.EqualTo(PlayerCamera.CAM_RADIUS), "the spring arm's sphere");
            // CAM_MASK: Godot's LAYER_WORLD | LAYER_SHIELD for both sweeps, Unity's World | Shield (Layers.CamMask)
            Assert.That((long)(double)c["CAM_MASK"], Is.EqualTo(MotionWorld.LayerWorld | MotionWorld.LayerShield));
            Assert.That(rig["spring_collision_mask"], Is.EqualTo(c["CAM_MASK"]), "the spring arm sweeps against CAM_MASK");
            Assert.That(Layers.CamMask, Is.EqualTo((1 << Layers.World) | (1 << Layers.Shield)));
        }

        [Test]
        public void TheCameraTakesPlayerGdsLens()
        {
            Feel.OldView = true;
            var camera = NewRig().Camera;
            Assert.That(camera.fieldOfView, Is.EqualTo(PlayerCamera.FOV_HIP_OLD), "Godot's fov is vertical, as Unity's");
            Assert.That(camera.nearClipPlane, Is.EqualTo(PlayerCamera.NEAR));
            Assert.That(camera.farClipPlane, Is.EqualTo(PlayerCamera.FAR));
        }

        [TestCaseSource(nameof(OpenPoses))]
        public void TheCameraStandsWherePlayerGdsDoes(string name)
        {
            var pose = Golden.Named(golden["poses"], name);
            bool ads = (bool)pose["ads"];
            bool prone = Golden.S(pose["stance"]) == "PRONE";
            var feet = Golden.U(pose["feet"]);
            var head = Golden.U(pose["head"]);
            float yaw = Golden.F(pose["yaw"]);
            float pitch = Golden.F(pose["pitch"]);
            // the spring arm: it starts at the pivot and is this long (ADS_PIVOT and ADS_DIST aiming down the sight)
            Feel.OldView = true;
            Golden.Near(Godot(PlayerCamera.PivotFor(ads, false)), Golden.G(pose["pivot"]), 1e-6f, name + " pivot");
            Assert.That(PlayerCamera.SpringFor(prone, ads, false), Is.EqualTo(Golden.F(pose["spring_length"])).Within(1e-5f),
                name);

            // 2.5 s still at 60 frames a second from a standing start at the hip, as Godot made the pose: each frame
            // a physics tick (the spring arm's sweep), then the frame's camera
            var rig = NewRig();
            if (ads)
                rig.AdsFov = Golden.F(pose["ads_fov"]);
            for (int frame = 0; frame < 150; frame++)
            {
                rig.ProcessSpring();
                rig.Follow(feet, head.y - feet.y, yaw, pitch, prone ? Stance.Prone : Stance.Stand, ads, Dt);
            }
            Assert.That(rig.CamY, Is.EqualTo(head.y - feet.y).Within(1e-5f), name + ": the eye height + 0.02");
            Assert.That(rig.SpringLength, Is.EqualTo(Golden.F(pose["spring_length"])).Within(1e-5f), name);
            Assert.That(rig.HitLength, Is.EqualTo(Golden.F(pose["hit_length"])).Within(1e-5f), name + ": nothing behind");
            Golden.Near(Godot(rig.Pivot), Golden.G(pose["pivot"]), 1e-5f, name + ": the pivot eased to");
            var t = rig.Camera.transform;
            Golden.Near(t.position, Golden.U(pose["camera"]), 1e-4f, name + " camera");
            Golden.Near(t.forward, Golden.U(pose["forward"]), 1e-5f, name + " forward");
            Golden.Near(t.up, Golden.U(pose["up"]), 1e-5f, name + " up");
            Assert.That(rig.Camera.fieldOfView, Is.EqualTo(Golden.F(pose["fov"])).Within(1e-4f), name + ": the field of view");
            Assert.That(rig.Camera.fieldOfView, Is.EqualTo((float)rig.Fov), "the camera takes _fov");
        }

        [Test]
        public void ThePitchStopsAtPlayerGdsLimits()
        {
            // spring_on_floor looks up past PITCH_MAX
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
        public void TheSpringArmStopsAtCastMotionsLastClearStep()
        {
            // spring_on_floor: looking up past PITCH_MAX the spring arm sweeps the camera's sphere down behind into the
            // floor, whose top is at the feet (y = 0). From the golden's own numbers: the arm starts hit_length ahead
            // of the camera along the view, and its sphere touches the floor this share of the way back.
            var pose = Golden.Named(golden["poses"], "spring_on_floor");
            GVec3 camera = Golden.G(pose["camera"]);
            GVec3 forward = Golden.G(pose["forward"]);
            double hit = (double)pose["hit_length"];
            double length = (double)pose["spring_length"];
            Assert.That(hit, Is.LessThan(length * 0.6), "the floor pulls the camera in");
            double startY = camera.y + hit * forward.y;
            double contact = (startY - PlayerCamera.CAM_RADIUS) / (length * forward.y);
            Assert.That(contact, Is.EqualTo(0.5345).Within(1e-3), "the sphere touches the floor a little past half way");
            // Godot's camera stops at the last clear step of cast_motion's 8-step search, short of the contact: 17/32
            Assert.That(PlayerCamera.SafeFraction(contact), Is.EqualTo(0.53125f));
            Assert.That(PlayerCamera.SafeFraction(contact) * length, Is.EqualTo(hit).Within(1e-5));
            // nothing within the arm: all the way
            Assert.That(PlayerCamera.SafeFraction(1.0), Is.EqualTo(1f));
            Assert.That(PlayerCamera.SafeFraction(double.PositiveInfinity), Is.EqualTo(1f));
            // the search stops short of the contact and close to it, and never earlier for a later contact (so the
            // nearest collider's contact gives the sweep's answer, as Godot's smallest safe fraction over them all)
            float before = 0f;
            for (double c = 0.001; c < 1.0; c += 0.0137)
            {
                float safe = PlayerCamera.SafeFraction(c);
                Assert.That(safe, Is.LessThanOrEqualTo(c), "short of the contact at " + c);
                Assert.That(c - safe, Is.LessThan(1.0 / 128.0), "close to the contact at " + c);
                Assert.That(safe, Is.GreaterThanOrEqualTo(before), "no earlier than for a nearer contact, at " + c);
                before = safe;
            }
        }

        [Test]
        public void TheOwnModelIsHiddenInTheScopeAlone()
        {
            var rig = NewRig();
            var cam = rig.Camera.transform;
            var head = new Vector3(2f, 1.6f, -3f);
            foreach (float d in new[] { 0.05f, 0.34f, 0.41f, 2f })
            {
                cam.position = head + new Vector3(0f, 0f, d);
                Assert.That(rig.UpdateFade(head), Is.False, d + " m from his head: what is near of him is left out, not he");
            }
            rig.Scoped = true;
            cam.position = head + new Vector3(0f, 0f, -2f);
            Assert.That(rig.UpdateFade(head), Is.True, "in the scope (first person): hidden");
        }

        /// Through a 2x sight the picture is taken at the gun, with its first frame, and the man is not in it; the line of the aim and its
        /// length are the same as through every other sight, and after it the camera swings out again.
        [Test]
        public void ATwoTimesSightMovesThePictureAndNotTheAim()
        {
            var rig = NewRig();
            Vector3 feet = new Vector3(3f, 0f, 4f), head = feet + Vector3.up * 1.62f;
            for (int i = 0; i < 60; i++)
                rig.Follow(feet, 1.82, 0.7, -0.2, Stance.Stand, true, Dt);
            rig.CameraRay(out Vector3 from, out Vector3 along);
            float length = rig.HitLength;
            Assert.That(rig.DrawnLength, Is.EqualTo(length).Within(1e-3f));
            Assert.That(rig.UpdateFade(head), Is.False);
            rig.Sighted = true;
            rig.Follow(feet, 1.82, 0.7, -0.2, Stance.Stand, true, Dt);
            rig.CameraRay(out Vector3 from2, out Vector3 along2);
            Assert.That(rig.DrawnLength, Is.EqualTo(PlayerCamera.SCOPE_DIST).Within(1e-3f), "with the first picture");
            Assert.That(rig.UpdateFade(head), Is.True, "one's own man is not in it");
            Assert.That(rig.UpdateFade(head + Vector3.back * 5f), Is.True);
            Assert.That(rig.HitLength, Is.EqualTo(length).Within(1e-3f), "the aim's arm");
            Assert.That(Vector3.Distance(from2, from), Is.LessThan(1e-3f), "the line of a shot begins where it began");
            Assert.That(Vector3.Distance(along2, along), Is.LessThan(1e-5f));
            Vector3 eye = rig.Camera.transform.position;
            Assert.That(Vector3.Cross(eye - from, along).magnitude, Is.LessThan(1e-3f), "and the picture is taken on it");
            rig.Sighted = false;
            rig.Follow(feet, 1.82, 0.7, -0.2, Stance.Stand, true, Dt);
            Assert.That(rig.DrawnLength, Is.InRange(0.06f, 0.5f), "out again softly");
            for (int i = 0; i < 30; i++)
                rig.Follow(feet, 1.82, 0.7, -0.2, Stance.Stand, true, Dt);
            Assert.That(rig.DrawnLength, Is.EqualTo(length).Within(0.02f));
        }

        // A wall 2 m to the left of the origin (its face at x = -2, Unity space), on the world's layer: looking along +Z
        // (Godot's yaw 0) it stands beside the camera; turned to +X (Godot's yaw -PI/2) the spring arm reaches into it.
        static GameObject LeftWall()
        {
            var wall = new GameObject("PlayerCameraTests wall") { layer = Layers.World };
            wall.transform.position = new Vector3(-2.5f, 3f, 0f);
            wall.AddComponent<BoxCollider>().size = new Vector3(1f, 6f, 20f);
            Physics.SyncTransforms();
            return wall;
        }

        const double TowardTheWall = -Math.PI * 0.5;

        [Test]
        public void TheTickTurnsTheSpringArmToTheAimBeforeItSweeps()
        {
            var wall = LeftWall();
            try
            {
                var rig = NewRig();
                rig.Follow(Vector3.zero, PlayerCamera.CAM_HEIGHT, 0.0, 0.0, Stance.Stand, false, 0f);
                Assert.That(rig.NeedsSweep(0.0, 0.0), Is.True, "placed, not yet swept");
                rig.ProcessSpring();
                Assert.That(rig.HitLength, Is.EqualTo(PlayerCamera.CAM_DIST), "the wall beside: nothing behind");
                Assert.That(rig.NeedsSweep(0.0, 0.0), Is.False, "swept along the view");
                Assert.That(rig.NeedsSweep(TowardTheWall, 0.0), Is.True, "another yaw: not swept along it");
                Assert.That(rig.NeedsSweep(0.0, 0.1), Is.True, "another pitch");
                // a sweep along the last frame's view, then the camera drawn along the new one: the aim's arm ends inside the
                // wall; the picture's own ray keeps the camera out of it
                rig.ProcessSpring();
                rig.Follow(Vector3.zero, PlayerCamera.CAM_HEIGHT, TowardTheWall, 0.0, Stance.Stand, false, 0f);
                rig.CameraRay(out Vector3 end, out _);
                Assert.That(end.x, Is.LessThan(-2f), "the old view's sweep: past the wall's face");
                Assert.That(rig.Camera.transform.position.x, Is.GreaterThan(-2f + PlayerCamera.CAM_RADIUS - 1e-3f), "the picture: not");
                Assert.That(rig.NeedsSweep(TowardTheWall, 0.0), Is.True, "drawn along a view no sweep went along");
                // the tick's order: the arm turned to the aim of this moment (SyncAim), then the sweep
                rig.SyncAim(TowardTheWall, 0.0);
                rig.ProcessSpring();
                Assert.That(rig.HitLength, Is.LessThan(2f - PlayerCamera.CAM_RADIUS), "the wall pulls the camera in");
                Assert.That(rig.HitLength, Is.GreaterThan(2f - PlayerCamera.CAM_RADIUS - PlayerCamera.CAM_DIST / 64f),
                    "at cast_motion's last clear step");
                rig.Follow(Vector3.zero, PlayerCamera.CAM_HEIGHT, TowardTheWall, 0.0, Stance.Stand, false, 0f);
                Assert.That(rig.Camera.transform.position.x, Is.GreaterThan(-2f + PlayerCamera.CAM_RADIUS - 1e-5f),
                    "the camera's sphere short of the wall's face");
            }
            finally
            {
                Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void ThePlayerDrawsTheCameraAlongAViewItsSpringArmSwept()
        {
            var wall = LeftWall();
            var parent = new GameObject("PlayerCameraTests player");
            cameraObject = new GameObject("PlayerCameraTests", typeof(Camera));
            try
            {
                var world = new MotionWorld();
                world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(40f, 0.5f, 40f), 0f);     // a floor, its top at y = 0
                var player = Player.Create(parent.transform, cameraObject.GetComponent<Camera>(), world);
                player.ResetForRound(Vector3.zero, 0.0);
                for (int frame = 0; frame < 30; frame++)
                {
                    player.Tick();
                    player.SpringTick();
                    player.Draw(1f, Dt);
                }
                float face = -2f + PlayerCamera.CAM_RADIUS;
                Assert.That(player.Camera.transform.position.x, Is.GreaterThan(0f), "behind the shoulder, the wall beside");
                // the input phase's turn, then the frame's tick: the tick turns the arm to it before it sweeps
                player.AimYaw = TowardTheWall;
                player.Tick();
                player.SpringTick();
                player.Draw(1f, Dt);
                Assert.That(player.Camera.transform.position.x, Is.GreaterThan(face), "turned at the tick: short of the wall");
                // a turn after the tick (outside the input phase): the frame sweeps along it before drawing
                player.AimYaw = 0.0;
                player.Tick();
                player.SpringTick();
                player.AimYaw = TowardTheWall;
                player.Draw(1f, Dt);
                Assert.That(player.Camera.transform.position.x, Is.GreaterThan(face), "turned after the tick: short of it");
                // a frame without a tick: the frame sweeps along this moment's view
                player.AimYaw = 0.0;
                player.Draw(1f, Dt);
                player.AimYaw = TowardTheWall;
                player.Draw(1f, Dt);
                Assert.That(player.Camera.transform.position.x, Is.GreaterThan(face), "no tick: short of it");
                Assert.That(player.Rig.NeedsSweep(player.AimYaw, player.AimPitch), Is.True, "drawn: the next frame sweeps again");
            }
            finally
            {
                foreach (var r in parent.GetComponentsInChildren<Renderer>())
                    Object.DestroyImmediate(r.sharedMaterial);
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void TheRigEasesAtPlayerGdsRates()
        {
            // player.gd _process: _cam_y = lerpf(_cam_y, target_y, 1.0 - exp(-10.0 * delta)),
            // spring_length = lerpf(spring_length, dist, 1.0 - exp(-12.0 * delta)) (dist 0.9 * CAM_DIST prone) and
            // _fov = lerpf(_fov, ads_fov, 1.0 - exp(-14.0 * delta)) aiming down the sight
            Feel.OldView = true;
            var rig = NewRig();
            Assert.That(rig.CamY, Is.EqualTo(PlayerCamera.CAM_HEIGHT), "the rig starts at the standing height");
            Assert.That(rig.SpringLength, Is.EqualTo(PlayerCamera.CAM_DIST_OLD));
            Assert.That(rig.HitLength, Is.EqualTo(PlayerCamera.CAM_DIST_OLD));
            rig.Follow(Vector3.zero, 0.42f, 0f, 0f, Stance.Prone, false, Dt);
            Assert.That(rig.CamY, Is.EqualTo(1.62 + (0.42 - 1.62) * (1.0 - Math.Exp(-10.0 / 60.0))).Within(1e-5));
            Assert.That(rig.SpringLength, Is.EqualTo(3.25 + (2.925 - 3.25) * (1.0 - Math.Exp(-12.0 / 60.0))).Within(1e-5));
            double camY = rig.CamY;
            float spring = rig.SpringLength;
            rig.Follow(Vector3.zero, 0.42f, 0f, 0f, Stance.Prone, false, 0f);
            Assert.That(rig.CamY, Is.EqualTo(camY), "no time, no easing");
            Assert.That(rig.SpringLength, Is.EqualTo(spring));
            Assert.That(rig.HitLength, Is.EqualTo(PlayerCamera.CAM_DIST_OLD), "the camera's length changes at the physics tick");
            rig.ProcessSpring();
            Assert.That(rig.HitLength, Is.EqualTo(spring), "the tick's sweep: nothing behind, the whole spring");
            // the camera follows the drawn feet at once (the rig's height, the spring and the pivot ease)
            var feet = new Vector3(4f, 1f, -2f);
            rig.Follow(feet, 0.42f, 0f, 0f, Stance.Prone, false, 0f);
            var expected = PlayerCamera.CameraPosition(feet + Vector3.up * (float)camY, PlayerCamera.ViewRotation(0f, 0f), PlayerCamera.HIP_PIVOT_OLD, spring);
            Golden.Near(rig.Camera.transform.position, expected, 1e-5f, "the camera over the drawn feet");
            // aiming down the sight: the field of view and the pivot ease in
            rig.AdsFov = 50f;
            rig.Follow(feet, 0.42f, 0f, 0f, Stance.Stand, true, Dt);
            float k = (float)(1.0 - Math.Exp(-12.0 / 60.0));
            Assert.That(rig.Fov, Is.EqualTo(68.0 + (50.0 - 68.0) * (1.0 - Math.Exp(-14.0 / 60.0))).Within(1e-6));
            Assert.That(rig.Camera.fieldOfView, Is.EqualTo((float)rig.Fov));
            Golden.Near(rig.Pivot, Vector3.LerpUnclamped(PlayerCamera.HIP_PIVOT_OLD, PlayerCamera.ADS_PIVOT_OLD, k), 1e-6f,
                "the pivot eases to ADS_PIVOT");
        }

        // ------------------------------------------------------------------ the view as it is now

        [Test]
        public void TheViewFromTheHipIsSixtyDegreesHighSoAFighterStandsASixthTaller()
        {
            Assert.That(PlayerCamera.HipFov, Is.EqualTo(60.0));
            var rig = NewRig();
            Assert.That(rig.Camera.fieldOfView, Is.EqualTo(60f), "from the first picture");
            Assert.That(rig.Fov, Is.EqualTo(60.0));
            rig.Follow(Vector3.zero, PlayerCamera.CAM_HEIGHT, 0f, 0f, Stance.Stand, false, Dt);
            Assert.That(rig.Camera.fieldOfView, Is.EqualTo(60f), "and in every one from the hip");
            // how much of the picture's height a fighter 10 m from the camera fills, against the old view
            double tall = Math.Tan(34.0 * Math.PI / 180.0) / Math.Tan(30.0 * Math.PI / 180.0);
            Assert.That(tall, Is.EqualTo(1.169).Within(0.001));
        }

        // a sight's table (Weapons, OnlineGuns) in degrees, and the view through it
        [TestCase(68.0, 60.0)]
        [TestCase(58.0, 50.77)]
        [TestCase(56.0, 48.94)]
        [TestCase(50.0, 43.52)]
        [TestCase(37.27, 32.20)]
        [TestCase(14.0, 12.00)]
        public void ASightZoomsAsMuchAgainstTheHipAsItsTableSays(double table, double view)
        {
            Assert.That(PlayerCamera.SightFov(table), Is.EqualTo(view).Within(0.01), "the view through the sight");
            // its zoom against the hip and against every other sight: the same as in the view the tables were made for
            Assert.That(Half(PlayerCamera.SightFov(table)) / Half(PlayerCamera.HipFov), Is.EqualTo(Half(table) / Half(68.0)).Within(1e-12));
            foreach (double other in new[] { 68.0, 58.0, 56.0, 50.0, 37.27, 14.0 })
                Assert.That(Half(PlayerCamera.SightFov(table)) / Half(PlayerCamera.SightFov(other)),
                    Is.EqualTo(Half(table) / Half(other)).Within(1e-9), table + " against " + other);
            Feel.OldView = true;
            Assert.That(PlayerCamera.SightFov(table), Is.EqualTo(table), "the old view: the table itself");
        }

        static double Half(double degrees) => Math.Tan(degrees * Math.PI / 360.0);

        [Test]
        public void TheViewIsSoonAtANewStanceAndAtASight()
        {
            // both ease at 22 a second (90 % of the way in a tenth of a second); the arm and the pivot as before (12)
            var rig = NewRig();
            rig.Follow(Vector3.zero, 0.42f, 0f, 0f, Stance.Prone, false, Dt);
            Assert.That(rig.CamY, Is.EqualTo(1.62 + (0.42 - 1.62) * (1.0 - Math.Exp(-22.0 / 60.0))).Within(1e-5), "the rig's height");
            Assert.That(rig.SpringLength, Is.EqualTo(3.0 + (2.7 - 3.0) * (1.0 - Math.Exp(-12.0 / 60.0))).Within(1e-5), "the arm");
            Assert.That(rig.Pivot.y, Is.EqualTo(PlayerCamera.Raise(rig.CamY - 0.02)).Within(1e-5), "the pivot's height goes with his eyes', at once");
            rig.AdsFov = (float)PlayerCamera.SightFov(50.0);
            rig.Follow(Vector3.zero, 0.42f, 0f, 0f, Stance.Stand, true, Dt);
            Assert.That(rig.Fov, Is.EqualTo(60.0 + (43.52 - 60.0) * (1.0 - Math.Exp(-22.0 / 60.0))).Within(0.01), "the zoom");
            Assert.That(rig.Camera.fieldOfView, Is.EqualTo((float)rig.Fov));
            Golden.Near(rig.Pivot, Vector3.LerpUnclamped(PlayerCamera.HIP_PIVOT, PlayerCamera.ADS_PIVOT, (float)(1.0 - Math.Exp(-12.0 / 60.0)))
                + new Vector3(0f, (float)PlayerCamera.Raise(rig.CamY - 0.02), 0f), 1e-6f, "the pivot");
        }

        // the height of the view over the ground and how far behind his shoulder it hangs, by the stance
        [TestCase(Stance.Stand, FighterMotion.EYE_HEIGHT, 1.62f, 3f)]
        [TestCase(Stance.Crouch, FighterMotion.CROUCH_EYE, 1.36f, 2.45f)]
        [TestCase(Stance.Prone, FighterMotion.PRONE_EYE, 0.51f, 1.8f)]
        public void TheViewStandsAtHisHeadsHeightThreeMetresBehindHim(Stance stance, double eye, float height, float behind)
        {
            var rig = NewRig();
            for (int frame = 0; frame < 120; frame++)
            {
                rig.Follow(Vector3.zero, eye + 0.02, 0.0, 0.0, stance, false, Dt);
                rig.SweepNow();
            }
            Golden.Near(rig.Camera.transform.position, new Vector3(0.48f, height, -behind), 1e-3f, stance + ": 0.48 m right of him");
            // level, the crosshair's line passes beside his head while he stands and over it while he is low
            Assert.That(rig.Pivot.x, Is.EqualTo(PlayerCamera.CAM_SHOULDER).Within(1e-4f));
        }

        [Test]
        public void TheViewGoesDownWithHisEyesInOneMove()
        {
            Assert.That(PlayerCamera.Raise(FighterMotion.EYE_HEIGHT), Is.Zero);
            Assert.That(PlayerCamera.Raise(FighterMotion.CROUCH_EYE), Is.EqualTo(PlayerCamera.RAISE_CROUCH).Within(1e-9));
            Assert.That(PlayerCamera.Raise(FighterMotion.PRONE_EYE), Is.EqualTo(PlayerCamera.RAISE_PRONE).Within(1e-9));
            double last = double.MaxValue;
            for (double eye = 1.7; eye > 0.3; eye -= 0.01)
            {
                double height = eye + PlayerCamera.Raise(eye);
                Assert.That(height, Is.LessThan(last), "his eyes " + eye + " up: the view only goes down on the way down");
                Assert.That(last == double.MaxValue || last - height < 0.0125, "and in even steps");
                last = height;
            }
        }

        [Test]
        public void TheEasesTakeTheSameTimeAtEveryRateOfPictures()
        {
            // a tenth of a second at 20, 30, 60 and 120 pictures a second
            foreach (int rate in new[] { 20, 30, 60, 120 })
            {
                var rig = NewRig();
                rig.AdsFov = (float)PlayerCamera.SightFov(50.0);
                for (int i = 0; i < rate / 10; i++)
                    rig.Follow(Vector3.zero, 0.42f, 0f, 0f, Stance.Prone, true, 1f / rate);
                double k = 1.0 - Math.Exp(-2.2);
                Assert.That(rig.CamY, Is.EqualTo(1.62 + (0.42 - 1.62) * k).Within(1e-4), rate + " pictures a second: the rig's height");
                Assert.That(rig.Fov, Is.EqualTo(60.0 + (PlayerCamera.SightFov(50.0) - 60.0) * k).Within(1e-3), rate + " pictures a second: the zoom");
                Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
