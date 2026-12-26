using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The player moving (unity/arena STEP 1c): Player.Tick steps fighter.gd's movement (FighterMotion, whose every
    /// tick dotnet checks against Godot's own runs) through the greybox's boxes as data and stands the body where the
    /// step leaves it; a run from spawn A moves tick by tick as Goldens/Arena/motion_vectors.json's run with spawn A's
    /// yaw (within 1 mm) and the jump rises as high on the greybox's floor; the alcove's back wall stops the body at its face; the drawn place lies between the last tick's
    /// start and end (player.gd drawn_position()); the stance's blend in the character model (chars lane) and the eye
    /// height; the look (player.gd add_look without the assist, sens_gain against Goldens/Arena/camera.json).
    /// </summary>
    public class PlayerMotionTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        GDict motionGolden;
        GDict cameraGolden;
        GameObject parent;
        Camera camera;
        GreyboxMap map;
        Arena arena;

        [OneTimeSetUp]
        public void LoadTheGoldens()
        {
            motionGolden = Golden.Load("motion_vectors.json");
            cameraGolden = Golden.Load("camera.json");
        }

        [SetUp]
        public void MakeTheScene()
        {
            parent = new GameObject("PlayerMotionTests");
            camera = new GameObject("PlayerMotionTests camera", typeof(Camera)).GetComponent<Camera>();
            map = new GreyboxMap();
            arena = Arena.Create(parent.transform, map, GreyboxMap.NewMotionWorld(), camera);
            arena.OnWeaponPicked(Core.Rules.Combat.Weapons.DEFAULT_PICK);   // the prep's pick landed: the M4A1's run speed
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
        public void TheGreyboxsBoxesAreTheMotionWorld()
        {
            var world = GreyboxMap.NewMotionWorld();
            Assert.That(world.Count, Is.EqualTo(GreyboxMap.Boxes().Count));
            Assert.That(world.Count, Is.EqualTo(19));
            Assert.That(arena.World, Is.Not.Null);
            Assert.That(arena.Player.World, Is.SameAs(arena.World));
        }

        [Test]
        public void ThePlayerStandsOnTheFloorAtSpawnA()
        {
            var player = arena.Player;
            for (int i = 0; i < 10; i++)
                player.Tick();
            Golden.Near(player.transform.position, map.SpawnA, 1e-5f, "still at spawn A");
            Assert.That(player.Motion.OnFloor, Is.True, "on the floor box's top (y = 0)");
            Assert.That(player.Stance, Is.EqualTo((int)Stance.Stand));
            Golden.Near(player.transform.forward, Vector3.right, 1e-6f, "facing spawn A's yaw");
        }

        [Test]
        public void ARunFromSpawnAMovesAsGodotsTickByTick()
        {
            // make_motion.gd's run_spawn_a_yaw: the stick pushed forward from tick 0, facing as spawn A does, on a flat
            // floor as the greybox's hall is: every tick the body has moved from its start as Godot's had (x and z go
            // toward the run speed separately, so a run's distance depends on its heading: the same yaw, the same run)
            var run = Golden.Named(motionGolden["runs"], "run_spawn_a_yaw");
            Assert.That(Golden.F(run["yaw"]), Is.EqualTo(map.SpawnAYaw).Within(1e-6f), "the run faces as spawn A does");
            var player = arena.Player;
            player.SetLoadout("ak");                               // (Godot's run is one without a gun: an AK47 makes nobody faster or slower)
            Assert.That(Core.Rules.Combat.Weapons.Def("ak").Move, Is.EqualTo(1.0));
            Settle(player);
            var expected = player.Motion;
            player.MoveDir = new Vector2(0f, 1f);
            expected.MoveDir = new GVec2(0f, 1f);
            GVec3 start = GodotSpace.ToGodot(player.transform.localPosition);
            var first = Golden.List(run["first"]);
            var ticks = Golden.List(run["ticks"]);
            Assert.That(ticks.Count, Is.EqualTo(60));
            for (int t = 0; t < ticks.Count; t++)
            {
                player.Tick();
                expected = FighterMotion.Step(expected, arena.World);
                GVec3 at = GodotSpace.ToGodot(player.transform.localPosition);
                Assert.That(at.x == expected.Position.x && at.y == expected.Position.y && at.z == expected.Position.z,
                    Is.True, "tick " + t + ": the body stands where the step leaves it");
                var row = Golden.List(ticks[t]);
                Assert.That(at.x - start.x, Is.EqualTo(Golden.F(row[0]) - Golden.F(first[0])).Within(0.001f), "tick " + t + ": x moved (m)");
                Assert.That(at.y - start.y, Is.EqualTo(Golden.F(row[1]) - Golden.F(first[1])).Within(0.001f), "tick " + t + ": y moved (m)");
                Assert.That(at.z - start.z, Is.EqualTo(Golden.F(row[2]) - Golden.F(first[2])).Within(0.001f), "tick " + t + ": z moved (m)");
            }
            Vector3 moved = player.transform.localPosition - GodotSpace.ToUnity(start);
            Golden.Near(moved.normalized, Vector3.right, 1e-4f, "along the aim (east from spawn A)");
            Assert.That(player.Motion.OnFloor, Is.True);
            Assert.That(player.Sprinting, Is.False);
        }

        [Test]
        public void AJumpRisesAsHighAsGodotsAndLands()
        {
            var jump = Golden.Named(motionGolden["runs"], "jump");
            var player = arena.Player;
            Settle(player);
            float godotPeak = 0f;
            foreach (var row in Golden.List(jump["ticks"]))
                godotPeak = Mathf.Max(godotPeak, Golden.F(Golden.List(row)[1]));
            Assert.That(godotPeak, Is.GreaterThan(1.2f), "the golden's jump (apex about 1.3 m)");
            player.DoJump();
            float peak = 0f;
            bool left = false;
            for (int t = 0; t < 60; t++)
            {
                player.Tick();
                peak = Mathf.Max(peak, player.transform.position.y);
                left |= !player.Motion.OnFloor;
            }
            Assert.That(left, Is.True, "it left the floor");
            Assert.That(peak, Is.EqualTo(godotPeak).Within(0.01f), "the jump's apex (m)");
            Assert.That(player.Motion.OnFloor, Is.True, "landed within 60 ticks");
            Assert.That(player.transform.position.y, Is.EqualTo(0f).Within(0.002f));
        }

        [Test]
        public void AJumpPressedJustBeforeTheLandingTakesOffWithTheTickAfterIt([Values] bool oldJump)
        {
            Feel.OldJump = oldJump;
            var player = arena.Player;
            Settle(player);
            player.DoJump();
            int landing = 0;                                    // the jump's tick that ends on the floor
            do
            {
                player.Tick();
                landing++;
            }
            while (!player.Motion.OnFloor && landing < 90);
            Assert.That(landing, Is.InRange(30, 89), "one jump's ticks");

            // JUMP again so many ticks before the landing's end: 0.1 s before it goes, 0.133 s before it is lost
            foreach ((int early, bool goes) in new[] { (0, true), (1, !oldJump), (6, !oldJump), (8, false) })
            {
                string what = early + " ticks early";
                player.ResetForRound(map.SpawnA, map.SpawnAYaw);
                Settle(player);
                player.DoJump();
                for (int t = 1; t <= landing; t++)
                {
                    if (t == landing - early + 1)
                        player.DoJump();
                    player.Tick();
                }
                Assert.That(player.Motion.OnFloor, Is.True, what + ": down");
                if (early == 0)
                    player.DoJump();
                player.Tick();
                Assert.That(player.Motion.OnFloor, Is.EqualTo(!goes), what);
                int more = 0;
                for (int t = 0; t < 2 * landing; t++)
                {
                    bool floor = player.Motion.OnFloor;
                    player.Tick();
                    if (floor && !player.Motion.OnFloor)
                        more++;
                }
                Assert.That(more, Is.Zero, what + ": once");
            }

            // a new round: it is forgotten
            player.DoJump();
            for (int t = 1; t < landing - 3; t++)
                player.Tick();
            player.DoJump();
            player.ResetForRound(map.SpawnA, map.SpawnAYaw);
            for (int t = 0; t < 10; t++)
            {
                player.Tick();
                Assert.That(player.transform.position.y, Is.LessThan(0.01f), "tick " + t + " of the new round: still on the floor");
            }
        }

        [Test]
        public void TheAlcovesBackWallStopsTheBodyAtItsFace()
        {
            var player = arena.Player;
            player.ResetForRound(map.SpawnA, Math.PI * 0.5);       // facing -X: the alcove's back
            Settle(player);
            player.MoveDir = new Vector2(0f, 1f);
            for (int t = 0; t < 120; t++)
                player.Tick();
            // _wall_run's collider: the inner face 0.08 m in front of the alcove's back line (x = -27), the capsule 0.36
            float face = -GreyboxMap.HX - GreyboxMap.AL_D + 0.08f;
            Assert.That(player.transform.position.x, Is.EqualTo(face + 0.36f).Within(0.01f), "stopped at the wall");
            Assert.That(player.Motion.Velocity.x, Is.EqualTo(0f).Within(1e-3f), "not pushing into it");
            Assert.That(player.Motion.OnFloor, Is.True);
        }

        [Test]
        public void TheDrawnPlaceLiesBetweenTheLastTicksStartAndEnd()
        {
            var a = new Vector3(1f, 0f, 2f);
            var b = new Vector3(2f, 0.5f, 4f);
            Assert.That(Player.DrawnPosition(false, a, b, b, 0.5f), Is.EqualTo(b), "no tick since it was placed");
            Assert.That(Player.DrawnPosition(true, a, b, b, 0.5f), Is.EqualTo(new Vector3(1.5f, 0.25f, 3f)));
            Assert.That(Player.DrawnPosition(true, a, b, b, 0f), Is.EqualTo(a));
            Assert.That(Player.DrawnPosition(true, a, b, b, 1.5f), Is.EqualTo(b), "the fraction is clamped");
            var moved = new Vector3(9f, 0f, 9f);
            Assert.That(Player.DrawnPosition(true, a, b, moved, 0.5f), Is.EqualTo(moved), "moved outside a tick");

            var player = arena.Player;
            Settle(player);
            player.MoveDir = new Vector2(0f, 1f);
            for (int t = 0; t < 20; t++)
                player.Tick();
            Vector3 from = player.transform.position;
            player.Tick();
            Vector3 to = player.transform.position;
            player.Draw(0.25f, 1f / 60f);
            Assert.That(player.Model, Is.Not.Null, "the character model draws the player");
            Golden.Near(player.Body.position, Vector3.Lerp(from, to, 0.25f), 1e-5f,
                "the model's origin (its feet) a quarter of the way through the last tick");
        }

        [Test]
        public void TheStanceShowsInTheModelAndTheEyeHeightFollowsIt()
        {
            var player = arena.Player;
            Settle(player);
            CharacterAnimTree tree = player.Model.Locomotion.Tree;
            Assert.That(tree.CrouchBlend, Is.EqualTo(0.0), "standing");
            player.ToggleCrouch();
            Assert.That(player.Stance, Is.EqualTo((int)Stance.Crouch));
            for (int t = 0; t < 15; t++)
                player.Tick();
            player.Draw(0f, 10f);
            // character_model.gd: crouch_blend follows the stance at 5 a second, prone_blend at 2.6
            Assert.That(tree.CrouchBlend, Is.EqualTo(1.0).Within(1e-9), "the crouch's cycles");
            Golden.Near(player.Body.position, player.transform.position, 1e-5f, "the model's origin at the feet");
            Assert.That(player.Rig.CamY, Is.EqualTo(1.14f).Within(1e-4f), "CROUCH_EYE + 0.02");
            player.ToggleProne();
            for (int t = 0; t < 30; t++)
                player.Tick();
            player.Draw(0f, 10f);
            Assert.That(tree.ProneBlend, Is.EqualTo(1.0).Within(1e-9), "the prone cycles");
            Assert.That(player.Rig.CamY, Is.EqualTo(0.42f).Within(1e-4f), "PRONE_EYE + 0.02");
            Assert.That(player.Rig.SpringLength, Is.EqualTo(PlayerCamera.CAM_DIST * 0.9f).Within(1e-4f));
            player.DoJump();
            player.Tick();
            Assert.That(player.Stance, Is.EqualTo((int)Stance.Stand), "a jump from prone stands up first");
        }

        [Test]
        public void ThePictureStandsStillWhileTheTimeDoes()
        {
            // The pause menu stops the time (Arena.Paused: Time.timeScale 0) while the frames go on. Godot's tree is paused:
            // player.gd's _process, which shakes the camera anew in each frame, does not run, and the picture stays as the
            // last frame before the menu left it.
            var player = arena.Player;
            Settle(player);
            player.AddShake(1.0);
            player.Draw(0.5f, 1f / 60f);
            Vector3 at = camera.transform.position, look = camera.transform.forward;
            double shake = player.Recoil.Shake;
            Assert.That(shake, Is.GreaterThan(0.9), "a blast close by has just gone off");
            for (int i = 0; i < 20; i++)
            {
                player.Draw(0.5f, 0f);
                Golden.Near(camera.transform.position, at, 1e-5f, "paused frame " + i + ": the camera's place");
                Golden.Near(camera.transform.forward, look, 1e-5f, "paused frame " + i + ": where it looks");
            }
            Assert.That(player.Recoil.Shake, Is.EqualTo(shake), "the shake waits with the time");
            float most = 0f;
            for (int i = 0; i < 5; i++)
            {
                player.Draw(0.5f, 1f / 60f);
                most = Mathf.Max(most, (camera.transform.forward - look).magnitude);
            }
            Assert.That(most, Is.GreaterThan(5e-4f), "the menu closed: it shakes on");
        }

        [Test]
        public void TheLookTurnsAtLooksRateAndKeepsThePitchInItsLimits()
        {
            var look = Golden.Obj(cameraGolden["LOOK"]);
            Assert.That(Player.LOOK_YAW, Is.EqualTo((double)look["yaw"]));
            Assert.That(Player.LOOK_PER_100, Is.EqualTo((double)look["per_100"]));
            Assert.That(Player.LOOK_PITCH, Is.EqualTo((double)look["pitch"]));
            foreach (var sample in Golden.List(cameraGolden["sens_gain"]))
            {
                var pair = Golden.List(sample);
                Assert.That(Player.SensGain((double)pair[0]), Is.EqualTo((double)pair[1]).Within(1e-12), "sens_gain");
            }
            // a screen 720 px high at sensitivity 65: 136 x 1.325 degrees per screen height
            double degPerPx = Player.LookDegPerPx(720.0, Player.SENS_GENERAL_DEFAULT);
            Assert.That(degPerPx * 720.0, Is.EqualTo(180.2).Within(1e-9));
            double yaw = 0.0, pitch = 0.0;
            Player.Look(ref yaw, ref pitch, new Vector2(72f, 0f), degPerPx, 1.0);
            Assert.That(yaw, Is.EqualTo(-18.02 * Math.PI / 180.0).Within(1e-12), "a drag right turns right");
            Assert.That(pitch, Is.Zero);
            Player.Look(ref yaw, ref pitch, new Vector2(0f, -72f), degPerPx, 1.0);
            Assert.That(pitch, Is.EqualTo(18.02 * 0.72 * Math.PI / 180.0).Within(1e-12), "a drag up looks up");
            Player.Look(ref yaw, ref pitch, new Vector2(0f, -7200f), degPerPx, 1.0);
            Assert.That(pitch, Is.EqualTo(PlayerCamera.PITCH_MAX * Math.PI / 180.0).Within(1e-12), "PITCH_MAX");
            Player.Look(ref yaw, ref pitch, new Vector2(0f, 7200f), degPerPx, 1.0);
            Assert.That(pitch, Is.EqualTo(PlayerCamera.PITCH_MIN * Math.PI / 180.0).Within(1e-12), "PITCH_MIN");
        }

        [Test]
        public void TheControlsReachTheMovement()
        {
            var player = arena.Player;
            IPlayerControls controls = player;
            controls.MoveDir = new Vector2(0.3f, 0.8f);
            Assert.That(player.Motion.MoveDir.x, Is.EqualTo(0.3f));
            Assert.That(player.Motion.MoveDir.y, Is.EqualTo(0.8f));
            controls.SetSprint(true);
            Assert.That(controls.Sprinting, Is.True);
            controls.LookBegin();
            Assert.That(player.LookHeld, Is.True);
            controls.LookEnd();
            Assert.That(player.LookHeld, Is.False);
            Assert.That(controls.Camera, Is.SameAs(camera));
            Assert.That(controls.Alive, Is.True);
            Assert.That(controls.Hp, Is.EqualTo(200f), "fighter.gd MAX_HP");
            controls.SetFiring(true);
            Assert.That(controls.Firing, Is.True, "FIRE held");
            Assert.That(controls.Sprinting, Is.False, "firing stops the sprint");
            controls.CancelInput();
            Assert.That(controls.Firing, Is.False, "cancel_input() lets go of it");
        }

        // make_motion.gd's SETTLE: 10 idle ticks before a run's inputs
        static void Settle(Player player)
        {
            for (int i = 0; i < 10; i++)
                player.Tick();
        }
    }
}
