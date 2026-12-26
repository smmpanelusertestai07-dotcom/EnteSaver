using System;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// Where the player's drawn body faces (unity/arena STEP 2a) against Goldens/Arena/facing.json, Godot's own player.gd
    /// at the pin driven frame by frame by make_facing.gd: facing_mode() as each frame finds it, then
    /// _update_body_turn(delta)'s body_turn and drawn_yaw(), through holds past half a turn, runs to the stick's sides,
    /// the sight and FACE_RUN_DELAY after it, the stick's dead zone, long frames and face_aim(). Then the drawn capsule:
    /// a frame (Draw) turns the body to the aim and the capsule by body_turn under it, so a standing body keeps its facing
    /// while the look turns the camera round it and a running one faces where it runs; and the player as a fighter's
    /// view (IFighterView).
    /// </summary>
    public class PlayerFacingTests
    {
        // (recorded at the speeds of that day: these runs are played at them; the game's own: FighterSpeedsTests)
        IDisposable speeds;

        [OneTimeSetUp]
        public void AtTheSpeedsOfTheRecording() => speeds = FighterMotion.Speeds(4.6, 5.5, 1.6, 0.7, 0.7);

        [OneTimeTearDown]
        public void BackToTheGamesSpeeds() => speeds.Dispose();

        const float Dt = 1f / 60f;

        GDict golden;
        GameObject parent;
        Camera camera;
        Player player;

        [OneTimeSetUp]
        public void LoadTheGolden()
        {
            golden = Golden.Load("facing.json");
        }

        [SetUp]
        public void MakeThePlayer()
        {
            Services.Reset();
            parent = new GameObject("PlayerFacingTests");
            camera = new GameObject("PlayerFacingTests camera", typeof(Camera)).GetComponent<Camera>();
            var world = new MotionWorld();
            world.AddBox(new GVec3(0f, -0.5f, 0f), new GVec3(40f, 0.5f, 40f), 0f);     // a floor, its top at y = 0
            player = Player.Create(parent.transform, camera, world);
        }

        [TearDown]
        public void RemoveThePlayer()
        {
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Services.Reset();
        }

        [Test]
        public void TheConstantsArePlayerGds()
        {
            var c = Golden.Obj(golden["constants"]);
            Assert.That(Player.BODY_TURN_RATE, Is.EqualTo(Golden.D(c["BODY_TURN_RATE"])));
            Assert.That(Player.BODY_TURN_MAX, Is.EqualTo(Golden.D(c["BODY_TURN_MAX"])));
            Assert.That(Player.FACE_RUN_DELAY, Is.EqualTo(Golden.D(c["FACE_RUN_DELAY"])));
            // (move_dir.length(), single precision, against the constant: the same answer for every stick as 0.12f's)
            Assert.That(Player.MOVE_FACE_MIN, Is.EqualTo(Golden.F(c["MOVE_FACE_MIN"])));
        }

        [Test]
        public void TheBodyTurnsAsGodotsFrameByFrame()
        {
            int frame = 0, holds = 0, runs = 0, aims = 0;
            double worst = 0.0;
            foreach (object b in Golden.List(golden["blocks"]))
            {
                var block = Golden.Obj(b);
                double delta = Golden.D(block["delta"]);
                double turn = 0.0;
                string inputs = "";
                foreach (object i in Golden.List(block["inputs"]))
                {
                    var input = Golden.List(i);
                    string kind = Golden.S(input[0]);
                    inputs += kind + " ";
                    switch (kind)
                    {
                        case "reset":
                            player.ResetForRound(Vector3.zero, Golden.D(input[1]));
                            break;
                        case "move":
                            player.MoveDir = new Vector2(Golden.F(input[1]), Golden.F(input[2]));
                            break;
                        case "ads":
                            player.Ads = Golden.D(input[1]) != 0.0;
                            break;
                        case "turn":
                            turn = Golden.D(input[1]);
                            break;
                        case "face":
                            player.FaceAim();
                            break;
                        default:
                            Assert.Fail("an input the test does not know: " + kind);
                            break;
                    }
                }
                foreach (object r in Golden.List(block["rows"]))
                {
                    var row = Golden.List(r);
                    string at = "frame " + frame.ToString(CultureInfo.InvariantCulture) + " (" + inputs.Trim() + ", delta "
                        + delta.ToString("R", CultureInfo.InvariantCulture) + ")";
                    player.AimYaw += turn;
                    string mode = player.FacingMode();
                    Assert.That(mode, Is.EqualTo(Golden.S(row[0])), at + ": facing_mode()");
                    Assert.That(player.BodyHolds(), Is.EqualTo(mode == "hold"), at + ": body_holds()");
                    player.UpdateBodyTurn(delta);
                    // GDScript's doubles: the same sums, exp() from the platform's maths library; the golden's numbers
                    // as GodotJson reads them (Godot's own strtod: a 17-digit decimal can land an ulp or so off the
                    // double it names), hence 1e-12 and not the bits
                    Assert.That(player.AimYaw, Is.EqualTo(Golden.D(row[1])).Within(1e-12), at + ": aim_yaw");
                    Assert.That(player.BodyTurn, Is.EqualTo(Golden.D(row[2])).Within(1e-12), at + ": body_turn");
                    Assert.That(player.DrawnYaw(), Is.EqualTo(Golden.D(row[3])).Within(1e-12), at + ": drawn_yaw()");
                    Assert.That(((IFighterView)player).DrawnYawGodot, Is.EqualTo((float)Golden.D(row[3])).Within(1e-6f), at);
                    worst = Math.Max(worst, Math.Abs(player.BodyTurn - Golden.D(row[2])));
                    holds += mode == "hold" ? 1 : 0;
                    runs += mode == "run" ? 1 : 0;
                    aims += mode == "aim" ? 1 : 0;
                    frame++;
                }
            }
            Assert.That(frame, Is.GreaterThan(200));
            Assert.That(holds > 0 && runs > 0 && aims > 0, Is.True, "the golden shows every facing");
            Debug.Log("WolfArena test: facing.json, " + frame.ToString(CultureInfo.InvariantCulture)
                + " frames, body_turn at most " + worst.ToString("G3", CultureInfo.InvariantCulture) + " rad off Godot's");
        }

        [Test]
        public void RunTurnPointsWhereTheStickPoints()
        {
            player.ResetForRound(Vector3.zero, 0.0);
            player.MoveDir = new Vector2(0f, 1f);
            Assert.That(player.RunTurn(), Is.EqualTo(0.0), "stick up: away from the camera");
            player.MoveDir = new Vector2(-1f, 0f);
            Assert.That(player.RunTurn(), Is.EqualTo(Math.PI / 2.0), "left");
            player.MoveDir = new Vector2(1f, 0f);
            Assert.That(player.RunTurn(), Is.EqualTo(-Math.PI / 2.0), "right");
            player.MoveDir = new Vector2(0f, -1f);
            Assert.That(player.RunTurn(), Is.EqualTo(-Math.PI), "straight down: atan2(-0.0, -1), as Godot's");
            player.MoveDir = new Vector2(0.1f, 0.05f);
            Assert.That(player.FacingMode(), Is.EqualTo("hold"), "inside the stick's dead zone the body stands");
        }

        [Test]
        public void AFrameTurnsTheCapsuleByBodyTurnUnderTheBodyFacingTheAim()
        {
            player.ResetForRound(Vector3.zero, 0.3);
            Assert.That(player.Body.localRotation, Is.EqualTo(Quaternion.identity), "a new round: the body on the aim");
            Vector3 stood = player.Body.forward;
            Near(stood, Ahead(0.3), "facing the round's yaw");
            // standing, the look turns the camera and the aim round the body, which keeps its facing
            for (int i = 0; i < 20; i++)
            {
                player.AimYaw += 0.1;
                player.Draw(1f, Dt);
            }
            Assert.That(player.FacingMode(), Is.EqualTo("hold"));
            Near(player.transform.forward, Ahead(0.3 + 2.0), "the body's node faces the aim (rotation.y = aim_yaw)");
            Near(player.Body.forward, stood, "the drawn capsule still faces where it stood");
            Assert.That(player.BodyTurn, Is.EqualTo(-2.0).Within(1e-9), "body_turn took the look's turn");
            // running to the left, the drawn body turns to where it runs (the short way, round through its back), quickly
            // but not at once
            player.MoveDir = new Vector2(-1f, 0f);
            player.Draw(1f, Dt);
            Assert.That(player.FacingMode(), Is.EqualTo("run"));
            Assert.That(player.BodyTurn, Is.EqualTo(-2.0 - Player.BODY_TURN_MAX * Dt).Within(1e-6), "at most BODY_TURN_MAX");
            for (int i = 0; i < 60; i++)
                player.Draw(1f, Dt);
            Assert.That(player.BodyTurn, Is.EqualTo(Math.PI / 2.0), "left of the aim, snapped once within 0.003");
            Near(player.Body.forward, Ahead(player.AimYaw + Math.PI / 2.0), "the capsule faces where it runs: drawn_yaw()");
            Assert.That(((IFighterView)player).DrawnYawGodot, Is.EqualTo((float)(player.AimYaw + Math.PI / 2.0)));
            // aiming down the sight turns it back to the crosshair
            player.Ads = true;
            for (int i = 0; i < 60; i++)
                player.Draw(1f, Dt);
            Assert.That(player.FacingMode(), Is.EqualTo("aim"));
            Assert.That(player.BodyTurn, Is.Zero);
            Near(player.Body.forward, player.transform.forward, "on the aim");
        }

        [Test]
        public void FaceAimTurnsTheBodyToTheAimAtOnce()
        {
            player.ResetForRound(Vector3.zero, -1.2);
            player.MoveDir = new Vector2(0f, -1f);
            for (int i = 0; i < 60; i++)
                player.Draw(1f, Dt);
            Assert.That(player.BodyTurn, Is.EqualTo(-Math.PI), "running toward the camera");
            player.AimYaw = 0.4;            // the aim set since the last tick
            player.FaceAim();
            Assert.That(player.BodyTurn, Is.Zero);
            Assert.That(player.Body.localRotation, Is.EqualTo(Quaternion.identity), "model.rotation.y = 0");
            Near(player.transform.forward, Ahead(0.4), "rotation.y = aim_yaw now, not at the next tick");
            Assert.That(((IFighterView)player).DrawnYawGodot, Is.EqualTo(0.4f));
        }

        [Test]
        public void ThePlayerIsAFightersView()
        {
            IPlayerControls controls = player;
            IFighterView view = controls.Fighter;
            Assert.That(view, Is.SameAs(player));
            Assert.That(view.DisplayName, Is.EqualTo("PLAYER"), "fighter.gd's until the arena names it");
            player.DisplayName = "SNOW WOLF";
            Assert.That(view.DisplayName, Is.EqualTo("SNOW WOLF"));
            Assert.That(view.IsPlayer, Is.True);
            Assert.That(view.Team, Is.EqualTo(-1));
            Assert.That(view.PlayerId, Is.EqualTo(""));
            player.ResetForRound(new Vector3(2f, 0f, -3f), 0.7);
            Assert.That(view.Alive, Is.True);
            Assert.That(view.Position, Is.EqualTo(player.transform.position));
            Near(view.Position, new Vector3(2f, 0f, -3f), "global_position: the feet");
            Assert.That(view.DrawnYawGodot, Is.EqualTo(0.7f));
            Assert.That(view.Hp, Is.EqualTo(200f), "fighter.gd MAX_HP");
            // cancel_input() lets go of FIRE and nothing is in hand
            controls.SetFiring(true);
            Assert.That(controls.Firing, Is.True);
            Assert.DoesNotThrow(controls.CancelInput);
            Assert.That(controls.Firing, Is.False);
            Assert.That(controls.ReadyItem, Is.EqualTo(""));
            Assert.That(player.ActsAlongAim(), Is.False);
            player.Ads = true;
            Assert.That(player.ActsAlongAim(), Is.True, "the sight faces the crosshair");
        }

        // The way a Godot yaw looks (Godot's -Z turned by it), in Unity space.
        static Vector3 Ahead(double yaw) => GodotSpace.ToUnity(new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw)));

        static void Near(Vector3 actual, Vector3 expected, string what) => Golden.Near(actual, expected, 1e-5f, what);
    }
}
