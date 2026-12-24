using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The look (unity/arena STEP 1e) against Goldens/Arena/camera.json, Godot's own player.gd at the pin: LOOK.curve
    /// and look_travel() (the old look's, Feel.OldLook); the sensitivity settings (game.gd's a new install has, which Godot's
    /// run used; the sight's own while aiming, through its zoom); look strokes through add_look, the look area's and FIRE's: the
    /// game's own (LookTurn), and Godot's with the old look, the aim after every move on a view 1280 px high (the headless
    /// window's); the free look (the eye button) turning the camera, not the
    /// aim, and easing back once let go; a jump's free look in run mode TAP or DRAG; a registered GameState's
    /// sensitivities turning the look (a saved Sensitivity).
    /// </summary>
    public class PlayerLookTests
    {
        const float Dt = 1f / 60f;
        static readonly string[] Strokes = { "creep", "swipe", "out_and_back", "mixed", "pitch_floor", "fire_drag" };

        GDict golden;
        float viewHeight;
        GameObject parent;
        Camera camera;
        Player player;

        [OneTimeSetUp]
        public void LoadTheGolden()
        {
            golden = Golden.Load("camera.json");
            viewHeight = Golden.F(golden["viewport_height"]);
        }

        [SetUp]
        public void MakeThePlayer()
        {
            Services.Reset();      // no GameState: a new install's settings
            parent = new GameObject("PlayerLookTests");
            camera = new GameObject("PlayerLookTests camera", typeof(Camera)).GetComponent<Camera>();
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
            Feel.All(false);
        }

        [Test]
        public void LooksCurveAndItsTravelArePlayerGds()
        {
            var curve = Golden.List(Golden.Obj(golden["LOOK"])["curve"]);
            Assert.That(LookTurn.CurveOldPoints, Is.EqualTo(curve.Count));
            for (int i = 0; i < curve.Count; i++)
            {
                var point = Golden.List(curve[i]);
                Assert.That(LookTurn.CurveOldDistance(i), Is.EqualTo((double)point[0]), "LOOK.curve point " + i);
                Assert.That(LookTurn.CurveOldRate(i), Is.EqualTo((double)point[1]), "LOOK.curve point " + i);
            }
            foreach (var sample in Golden.List(golden["look_travel"]))
            {
                var pair = Golden.List(sample);
                Assert.That(Player.LookTravel((double)pair[0]), Is.EqualTo((double)pair[1]).Within(1e-12),
                    "look_travel(" + pair[0] + ")");
            }
        }

        [Test]
        public void TheSensitivitiesAreTheSettings()
        {
            // until AppRoot registers the GameState: a new install's settings, which Godot's run had
            foreach (var setting in Golden.Obj(golden["settings"]))
                Assert.That(Player.Setting(setting.Key, -1.0), Is.EqualTo(GV.Float(setting.Value)), setting.Key);
            // then the game's own
            var game = new GameState(new NoFiles(), null, null, null);
            game.Settings["sens_general"] = 120L;
            Services.Register(game);
            Assert.That(Player.Setting("sens_general", 65.0), Is.EqualTo(120.0));
            Assert.That(Player.Setting("sens_freelook", 65.0), Is.EqualTo(65.0), "one it lacks: the default given");
            // which one turns the view (sens_key): General from the hip, the sight's own while aiming
            Assert.That(Player.SensKey("sniper", false), Is.EqualTo("sens_general"));
            Assert.That(Player.SensKey("sniper", true), Is.EqualTo("sens_sniper"));
            Assert.That(Player.SensKey("2x", true), Is.EqualTo("sens_2x"));
            Assert.That(Player.SensKey("reddot", true), Is.EqualTo("sens_reddot"));
            Assert.That(Player.SensKey("none", true), Is.EqualTo("sens_reddot"), "iron sights take Red Dot's");
        }

        [Test]
        public void TheGamesOwnSensitivitiesTurnTheLook()
        {
            // once AppRoot registers the data lane's GameState, its settings (a saved sensitivity) turn the view
            double perScreen = Player.LOOK_YAW / viewHeight;
            Assert.That(player.LookDegPerPx(viewHeight), Is.EqualTo(perScreen * Player.SensGain(65.0)).Within(1e-12),
                "no GameState: a new install's General (65)");
            var game = new GameState(new NoFiles(), null, null, null);
            game.Settings["sens_general"] = 150L;
            game.Settings["sens_fire"] = 50L;
            Services.Register(game);
            double degPerPx = perScreen * Player.SensGain(150.0);
            Assert.That(player.LookDegPerPx(viewHeight), Is.EqualTo(degPerPx).Within(1e-12), "the game's General (150)");
            // a plain look stroke of 100 px turns the aim 100 px at that rate
            player.ResetForRound(Vector3.zero, 0.0);
            player.LookBegin(false, true);
            player.AddLook(new Vector2(100f, 0f), false, viewHeight);
            Assert.That(player.AimYaw, Is.EqualTo(-100.0 * degPerPx * Math.PI / 180.0).Within(1e-12), "the look stroke");
            player.LookEnd();
            // FIRE's drag at the game's Fire Button Drag (50 % of the view's own)
            player.ResetForRound(Vector3.zero, 0.0);
            player.LookBegin(true, true);
            player.AddLook(new Vector2(100f, 0f), true, viewHeight);
            Assert.That(player.AimYaw, Is.EqualTo(-100.0 * degPerPx * 0.5 * Math.PI / 180.0).Within(1e-12), "FIRE's drag");
        }

        [Test]
        public void AimingTurnsAtTheSightsSensitivityThroughItsZoom()
        {
            player.ResetForRound(Vector3.zero, 0f);
            double perScreen = Player.LOOK_YAW / viewHeight;
            Assert.That(player.LookDegPerPx(viewHeight), Is.EqualTo(perScreen * Player.SensGain(65.0)).Within(1e-12),
                "from the hip: General (65)");
            player.Ads = true;
            player.Rig.AdsFov = 50f;
            for (int frame = 0; frame < 150; frame++)
                player.Draw(1f, Dt);
            Assert.That(player.Rig.Fov, Is.EqualTo(50f).Within(1e-4f), "the view zoomed to the gun's ads_fov");
            double zoom = Math.Tan(player.Rig.Fov * Math.PI / 360.0) / Math.Tan(PlayerCamera.HipFov * Math.PI / 360.0);
            Assert.That(player.LookDegPerPx(viewHeight), Is.EqualTo(perScreen * Player.SensGain(85.0) * zoom).Within(1e-9),
                "iron sights: Red Dot's (85), slowed by the zoom");
            player.Sight = "sniper";
            Assert.That(player.LookDegPerPx(viewHeight), Is.EqualTo(perScreen * Player.SensGain(75.0) * zoom).Within(1e-9),
                "through the sniper scope: Sniper's (75)");
            player.Sight = "2x";
            double gain = Player.SensGain(Player.Setting("sens_2x", 0.0));
            Assert.That(player.LookDegPerPx(viewHeight), Is.EqualTo(perScreen * gain * zoom * LookTurn.SIGHT_2X).Within(1e-9),
                "through the 2x: finer than its zoom alone");
            Feel.OldLook = true;
            Assert.That(player.LookDegPerPx(viewHeight), Is.EqualTo(perScreen * gain * zoom).Within(1e-9), "the old look: the zoom alone");
        }

        [Test]
        public void ADragTurnsByWhereTheFingerIsFromWhereItWentDown()
        {
            double full = Player.LookDegPerPx(viewHeight, Player.SENS_GENERAL_DEFAULT) * viewHeight * Math.PI / 180.0;
            foreach (bool fire in new[] { false, true })
            {
                // in one piece, in twenty, and out and back
                player.ResetForRound(Vector3.zero, 0f);
                player.LookBegin(fire, false);
                player.AddLook(new Vector2(0.2f * viewHeight, -0.1f * viewHeight), fire, viewHeight);
                Assert.That(player.AimYaw, Is.EqualTo(-LookTurn.Side(0.2) * full).Within(1e-6));
                Assert.That(player.AimPitch, Is.EqualTo(LookTurn.Height(0.1) * full).Within(1e-6));
                for (int i = 0; i < 20; i++)
                    player.AddLook(new Vector2(0.01f * viewHeight, 0f), fire, viewHeight);
                Assert.That(player.AimYaw, Is.EqualTo(-LookTurn.Side(0.4) * full).Within(1e-5));
                player.AddLook(new Vector2(-0.4f * viewHeight, 0.1f * viewHeight), fire, viewHeight);
                Assert.That(player.AimYaw, Is.EqualTo(0.0).Within(1e-5), "back where the finger went down");
                Assert.That(player.AimPitch, Is.EqualTo(0.0).Within(1e-6));
                // a thumb that settles turns nothing; the next finger starts afresh
                player.LookBegin(fire, false);
                player.AddLook(new Vector2(0.01f * viewHeight, 0.01f * viewHeight), fire, viewHeight);
                Assert.That(player.AimYaw, Is.EqualTo(0.0).Within(1e-5));
            }
        }

        [TestCaseSource(nameof(Strokes))]
        public void EachStrokeTurnsTheAimAsGodotsDid(string name)
        {
            Feel.OldLook = true;
            var stroke = Golden.Named(golden["look_strokes"], name);
            bool fire = (bool)stroke["from_fire"];
            player.ResetForRound(Vector3.zero, Golden.D(stroke["yaw"]));
            player.AimPitch = Golden.D(stroke["pitch"]);
            player.LookBegin(fire, false);
            var moves = Golden.List(stroke["moves"]);
            var aims = Golden.List(stroke["aims"]);
            Assert.That(aims.Count, Is.EqualTo(moves.Count));
            for (int i = 0; i < moves.Count; i++)
            {
                var move = Golden.List(moves[i]);
                player.AddLook(new Vector2(Golden.F(move[0]), Golden.F(move[1])), fire, viewHeight);
                var aim = Golden.List(aims[i]);
                // the aim is a double, as Godot's: no float's rounding piles up over the moves (a float aim is 3e-8
                // off after a move); the Editor's Mono works the stroke's float distances out wider, which across a
                // step of LOOK.curve turns the aim 2e-9 rad another way
                Assert.That(player.AimYaw, Is.EqualTo((double)aim[0]).Within(1e-8), name + " move " + i + ": the yaw");
                Assert.That(player.AimPitch, Is.EqualTo((double)aim[1]).Within(1e-8), name + " move " + i + ": the pitch");
            }
            Assert.That(player.FreeOffset, Is.EqualTo(Vector2.zero), "the look turns the aim, not only the camera");
            if (!fire)
                player.LookEnd();
            Assert.That(player.LookHeld, Is.False);
        }

        [Test]
        public void TheFreeLookTurnsTheCameraNotTheAimAndEasesBack()
        {
            var look = Golden.Obj(golden["free_look"]);
            player.ResetForRound(Vector3.zero, Golden.D(look["yaw"]));
            player.AimPitch = Golden.D(look["pitch"]);
            player.AddFreeLook(new Vector2(100f, 0f), viewHeight);
            Assert.That(player.FreeOffset, Is.EqualTo(Vector2.zero), "only while the eye button is down");
            player.StartFreeLook();
            var drags = Golden.List(look["drags"]);
            var after = Golden.List(look["free_after_each"]);
            for (int i = 0; i < drags.Count; i++)
            {
                var drag = Golden.List(drags[i]);
                player.AddFreeLook(new Vector2(Golden.F(drag[0]), Golden.F(drag[1])), viewHeight);
                var free = Golden.List(after[i]);
                Assert.That(player.FreeOffset.x, Is.EqualTo((double)free[0]).Within(1e-6), "drag " + i + ": the yaw off the aim");
                Assert.That(player.FreeOffset.y, Is.EqualTo((double)free[1]).Within(1e-6),
                    "drag " + i + ": the pitch off the aim (35 degrees up at most)");
            }
            Assert.That(player.AimYaw, Is.EqualTo(Golden.D(look["aim_yaw"])), "the aim stays");
            Assert.That(player.AimPitch, Is.EqualTo(Golden.D(look["aim_pitch"])));
            Assert.That(player.IsFreeLooking(), Is.True);

            // held: the camera stays round (nothing near: the spring arm's whole length, as Godot's)
            Vector2 held = player.FreeOffset;
            for (int frame = 0; frame < 150; frame++)
                player.Draw(1f, Dt);
            Assert.That(player.FreeOffset, Is.EqualTo(held), "held, the offset stays");
            ComparePose("held", Golden.Obj(look["held"]));

            // let go: back behind the shoulder at 12/s
            player.EndFreeLook();
            Assert.That(player.IsFreeLooking(), Is.True, "until the camera is back");
            player.Draw(1f, Dt);
            float k = (float)(1.0 - Math.Exp(-12.0 * Dt));
            Assert.That((player.FreeOffset - held * (1f - k)).magnitude, Is.LessThan(1e-6f), "one frame of the way back");
            for (int frame = 1; frame < 150; frame++)
                player.Draw(1f, Dt);
            Assert.That(player.FreeOffset.magnitude, Is.LessThan(1e-6f), "back");
            ComparePose("let go", Golden.Obj(look["released"]));
        }

        [Test]
        public void AJumpsLookTurnsOnlyTheCameraInRunModeTapOrDrag()
        {
            var game = new GameState(new NoFiles(), null, null, null);
            game.Settings["run_mode"] = 0L;        // TAP: the sprint button
            Services.Register(game);
            Jump();
            Assert.That(player.AirLookAllowed(), Is.True);
            player.LookBegin();
            player.AddLook(new Vector2(100f, -40f), false, viewHeight);
            double full = Player.LookDegPerPx(viewHeight, Player.SENS_GENERAL_DEFAULT) * viewHeight * Math.PI / 180.0;
            Assert.That(player.AimYaw, Is.EqualTo(0.0), "the run keeps its way");
            Assert.That(player.AimPitch, Is.EqualTo(0.0));
            Assert.That(player.FreeOffset.x, Is.EqualTo(-LookTurn.Side(100.0 / viewHeight) * full).Within(1e-6));
            Assert.That(player.FreeOffset.y, Is.EqualTo(LookTurn.Height(40.0 / viewHeight) * full).Within(1e-6));
            Assert.That(player.IsFreeLooking(), Is.True);
            // the stroke turns the camera until the finger is up, landed or not
            for (int tick = 0; tick < 120 && !player.Motion.OnFloor; tick++)
                player.Tick();
            Assert.That(player.Motion.OnFloor, Is.True, "landed");
            Vector2 landed = player.FreeOffset;
            player.AddLook(new Vector2(10f, 0f), false, viewHeight);
            Assert.That(player.FreeOffset.x, Is.LessThan(landed.x), "still the camera");
            Assert.That(player.AimYaw, Is.EqualTo(0.0));
            // let go: back behind the run at AIR_LOOK_RETURN, and at last exactly behind it
            player.LookEnd();
            Vector2 free = player.FreeOffset;
            player.Draw(1f, Dt);
            float k = (float)(1.0 - Math.Exp(-Player.AIR_LOOK_RETURN * Dt));
            Assert.That((player.FreeOffset - free * (1f - k)).magnitude, Is.LessThan(1e-6f), "one frame of the way back");
            for (int frame = 0; frame < 60; frame++)
                player.Draw(1f, Dt);
            Assert.That(player.FreeOffset, Is.EqualTo(Vector2.zero));
            Assert.That(player.IsFreeLooking(), Is.False);
        }

        [Test]
        public void ASprintsLookTurnsOnlyTheCameraUntilTheSprintEnds()
        {
            var game = new GameState(new NoFiles(), null, null, null);
            game.Settings["run_mode"] = 0L;        // TAP: the sprint button
            Services.Register(game);
            player.ResetForRound(Vector3.zero, 0f);
            for (int tick = 0; tick < 10; tick++)
                player.Tick();
            IPlayerControls controls = player;
            controls.MoveDir = new Vector2(0f, 1f);
            Assert.That(player.Motion.OnFloor, Is.True, "on the floor");
            Assert.That(player.AirLookAllowed(), Is.False, "a run at the stick's own pace turns with the look");
            controls.SetSprint(true);
            Assert.That(player.AirLookAllowed(), Is.True, "player.gd: sprinting or in the air");
            player.LookBegin();
            player.AddLook(new Vector2(100f, -40f), false, viewHeight);
            Assert.That(player.AimYaw, Is.EqualTo(0.0), "the sprint keeps its way");
            Assert.That(player.AimPitch, Is.EqualTo(0.0));
            Assert.That(player.FreeOffset.x, Is.LessThan(0f), "the camera goes round");
            Assert.That(player.IsFreeLooking(), Is.True);
            // held: the camera stays round while the sprint goes on
            Vector2 round = player.FreeOffset;
            player.Draw(1f, Dt);
            Assert.That(player.FreeOffset, Is.EqualTo(round));
            // the sprint over with the finger still down: back behind the run, and the finger turns the aim again
            controls.SetSprint(false);
            player.Draw(1f, Dt);
            float k = (float)(1.0 - Math.Exp(-Player.AIR_LOOK_RETURN * Dt));
            Assert.That((player.FreeOffset - round * (1f - k)).magnitude, Is.LessThan(1e-6f), "one frame of the way back");
            player.AddLook(new Vector2(10f, 0f), false, viewHeight);
            Assert.That(player.AimYaw, Is.LessThan(0.0), "the stroke's rest turns the aim");
            player.LookEnd();
            for (int frame = 0; frame < 60; frame++)
                player.Draw(1f, Dt);
            Assert.That(player.FreeOffset, Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void InRunModeMixedAJumpsLookTurnsTheAim()
        {
            // MIXED (2), a new install's and Godot's run: the look in the air turns the aim as on the floor
            Jump();
            Assert.That(player.AirLookAllowed(), Is.False);
            player.LookBegin();
            player.AddLook(new Vector2(100f, -40f), false, viewHeight);
            Assert.That(player.AimYaw, Is.LessThan(0.0), "a drag right turns the aim right");
            Assert.That(player.AimPitch, Is.GreaterThan(0.0), "a drag up looks up");
            Assert.That(player.FreeOffset, Is.EqualTo(Vector2.zero));
            Assert.That(player.IsFreeLooking(), Is.False);
        }

        // standing on the floor facing yaw 0, then running forward and jumping: one tick into the air
        void Jump()
        {
            player.ResetForRound(Vector3.zero, 0f);
            for (int tick = 0; tick < 10; tick++)
                player.Tick();
            Assert.That(player.Motion.OnFloor, Is.True, "on the floor");
            IPlayerControls controls = player;
            controls.MoveDir = new Vector2(0f, 1f);
            controls.DoJump();
            player.Tick();
            Assert.That(player.Motion.OnFloor, Is.False, "in the air");
            Assert.That(player.StickMoves(), Is.True, "running");
        }

        // The camera against Godot's free look pose (no collider near here, none near Godot's camera): its place from
        // the feet, its forward and up.
        void ComparePose(string what, GDict pose)
        {
            var t = player.Camera.transform;
            Vector3 offset = GodotSpace.ToUnity(Golden.G(pose["camera"]) - Golden.G(pose["feet"]));
            Golden.Near(t.position - player.transform.position, offset, 1e-4f, what + ": the camera's place from the feet");
            Golden.Near(t.forward, Golden.U(pose["forward"]), 1e-5f, what + ": forward");
            Golden.Near(t.up, Golden.U(pose["up"]), 1e-5f, what + ": up");
            Assert.That(player.IsFreeLooking(), Is.EqualTo(pose["free_looking"]), what + ": is_free_looking()");
        }

        // A user folder with nothing in it (the GameState here only holds settings).
        sealed class NoFiles : IFileStore
        {
            public string Root => "";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => Array.Empty<string>();
        }
    }
}
