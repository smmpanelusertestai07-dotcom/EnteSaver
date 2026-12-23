using System;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The temporary touch driver (unity/arena STEP 1c) with hud.gd's and hud_layout.gd's numbers at the pin: the floating
    /// stick's move_dir (still under 0.12 of the ring, at most 1, the base following a finger past 1.6 radii), the sprint
    /// of run mode MIXED (past the ring and forward for 0.12 s locks it, under 0.85 or off forward lets it go; set_sprint
    /// every frame it is wanted, set_sprint(false) once after), and the JUMP and CROUCH buttons at HudLayout's default
    /// places on a 20:9 screen; hud.gd's zone of the dynamic stick (the left 40 % below the top 34 %) and
    /// _start_joystick's base kept inside it; _on_down's order (a button, the stick's zone, else a look stroke); the
    /// input phase (InputPhase) in the player loop right after the input manager, before the physics steps.
    /// </summary>
    public class TempTouchDriverTests
    {
        const float R = 100f;   // the ring's radius in pixels
        static readonly Vector2 Vs = new Vector2(2400f, 1080f);     // a 20:9 screen

        static Vector2 Move(ref TempTouchDriver.Stick stick, float delta, out bool on, out bool off) =>
            stick.Update(delta, true, out on, out off);

        [Test]
        public void TheStickMovesFromWhereTheFingerWentDown()
        {
            var stick = new TempTouchDriver.Stick();
            stick.Start(new Vector2(300f, 600f), Vs, R);
            stick.Drag(new Vector2(300f, 600f - 0.1f * R), R);
            Assert.That(Move(ref stick, 0.016f, out _, out _), Is.EqualTo(Vector2.zero), "under 0.12 of the ring: still");
            stick.Drag(new Vector2(300f + 0.3f * R, 600f - 0.4f * R), R);
            var m = Move(ref stick, 0.016f, out _, out _);
            Assert.That(m.x, Is.EqualTo(0.3f).Within(1e-5f), "right");
            Assert.That(m.y, Is.EqualTo(0.4f).Within(1e-5f), "up the screen is forward");
            stick.Drag(new Vector2(300f + 1.2f * R, 600f), R);
            m = Move(ref stick, 0.016f, out _, out _);
            Assert.That(m.magnitude, Is.EqualTo(1f).Within(1e-5f), "at most a full push");
            stick.Drag(new Vector2(300f + 3f * R, 600f), R);
            Assert.That(stick.Center.x, Is.EqualTo(300f + 1.4f * R).Within(1e-3f), "the base follows past 1.6 radii");
            Assert.That(stick.Vec.x, Is.EqualTo(1.6f).Within(1e-5f));
            stick.Release();
            Assert.That(Move(ref stick, 0.016f, out _, out _), Is.EqualTo(Vector2.zero), "let go: still");
            Assert.That(stick.Held, Is.False);
        }

        [Test]
        public void PushingPastTheRingForwardLocksTheSprint()
        {
            var stick = new TempTouchDriver.Stick();
            stick.Start(new Vector2(300f, 600f), Vs, R);
            stick.Drag(new Vector2(300f, 600f - 1.2f * R), R);
            Move(ref stick, 0.1f, out bool on, out bool off);
            Assert.That(on || off || stick.SprintLock, Is.False, "0.1 s past the ring: not yet");
            Move(ref stick, 0.05f, out on, out off);
            Assert.That(stick.SprintLock, Is.True, "0.15 s past the ring and forward: locked");
            Assert.That(on, Is.True, "set_sprint(true)");
            stick.Drag(new Vector2(300f, 600f - 0.9f * R), R);
            Move(ref stick, 0.016f, out on, out off);
            Assert.That(on, Is.True, "back inside the ring but over 0.85: still sprinting (asked every frame)");
            stick.Drag(new Vector2(300f, 600f - 0.8f * R), R);
            Move(ref stick, 0.016f, out on, out off);
            Assert.That(stick.SprintLock, Is.False, "under 0.85: the lock lets go");
            Assert.That(on, Is.False);
            Assert.That(off, Is.True, "set_sprint(false) once");
            Move(ref stick, 0.016f, out on, out off);
            Assert.That(on || off, Is.False, "and nothing after");
        }

        [Test]
        public void ASidewaysPushPastTheRingDoesNotSprint()
        {
            var stick = new TempTouchDriver.Stick();
            stick.Start(new Vector2(300f, 600f), Vs, R);
            stick.Drag(new Vector2(300f + 1.2f * R, 600f - 0.3f * R), R);
            for (int i = 0; i < 20; i++)
                Move(ref stick, 0.05f, out _, out _);
            Assert.That(stick.SprintLock, Is.False, "not forward (-y > 0.6 x the push)");
        }

        [Test]
        public void NotAliveTheStickStandsStill()
        {
            var stick = new TempTouchDriver.Stick();
            stick.Start(new Vector2(300f, 600f), Vs, R);
            stick.Drag(new Vector2(300f, 600f - 1.2f * R), R);
            Move(ref stick, 0.2f, out bool on, out _);
            Assert.That(on, Is.True);
            var m = stick.Update(0.016f, false, out on, out bool off);
            Assert.That(m, Is.EqualTo(Vector2.zero));
            Assert.That(on, Is.False);
            Assert.That(off, Is.True, "the sprint is let go");
        }

        [Test]
        public void TheButtonsSitAtHudLayoutsDefaultPlaces()
        {
            var vs = new Vector2(2400f, 1080f);
            var inset = Vector2.zero;
            Assert.That(TempTouchDriver.Unit(vs, inset), Is.EqualTo(1080f), "a 20:9 screen: the height");
            Assert.That(TempTouchDriver.StickRadius(vs, inset), Is.EqualTo(124.2f).Within(1e-3f), "0.23 / 2 of the unit");
            var jump = TempTouchDriver.ButtonCenter(TempTouchDriver.JumpWidget, vs, inset);
            Assert.That(jump.x, Is.EqualTo(2400f - 0.036f * 2400f).Within(1e-2f));
            Assert.That(jump.y, Is.EqualTo(756f).Within(1e-3f));
            var crouch = TempTouchDriver.ButtonCenter(TempTouchDriver.CrouchWidget, vs, inset);
            Assert.That(crouch.x, Is.EqualTo(jump.x).Within(1e-3f));
            Assert.That(crouch.y, Is.EqualTo(972f).Within(1e-3f));
            float reach = 0.115f * 1080f * 0.5f * 1.15f;
            Assert.That(TempTouchDriver.Pressed(TempTouchDriver.JumpWidget, jump + new Vector2(reach - 0.5f, 0f), vs, inset), Is.True);
            Assert.That(TempTouchDriver.Pressed(TempTouchDriver.JumpWidget, jump + new Vector2(reach + 0.5f, 0f), vs, inset), Is.False);
            Assert.That(TempTouchDriver.Pressed(TempTouchDriver.CrouchWidget, jump, vs, inset), Is.False);
            // a notch's inset moves the right-anchored buttons in by its width
            var notched = TempTouchDriver.ButtonCenter(TempTouchDriver.JumpWidget, vs, new Vector2(0f, 80f));
            Assert.That(notched.x, Is.LessThan(jump.x));
        }

        [Test]
        public void TheStickStartsInHudGdsZoneWithItsBaseInside()
        {
            // _in_joy_zone (dynamic): the left 40 % of the screen below its top 34 %
            Assert.That(TempTouchDriver.InJoyZone(new Vector2(500f, 380f), Vs), Is.True);
            Assert.That(TempTouchDriver.InJoyZone(new Vector2(500f, 360f), Vs), Is.False, "the top third looks");
            Assert.That(TempTouchDriver.InJoyZone(new Vector2(959f, 900f), Vs), Is.True);
            Assert.That(TempTouchDriver.InJoyZone(new Vector2(961f, 900f), Vs), Is.False, "past 40 % of the width: a look");
            // _start_joystick: x in r + 6 .. 0.4 w, y in 0.34 h + 0.4 r .. h - r - 6, the finger's push from there
            float r = TempTouchDriver.StickRadius(Vs, Vector2.zero);
            Assert.That(TempTouchDriver.StickBase(new Vector2(500f, 700f), Vs, r), Is.EqualTo(new Vector2(500f, 700f)),
                "inside: the base where the finger went down");
            Vector2 corner = TempTouchDriver.StickBase(new Vector2(10f, 1075f), Vs, r);
            Assert.That(corner.x, Is.EqualTo(r + 6f).Within(1e-4f), "the ring 6 px inside the left edge");
            Assert.That(corner.y, Is.EqualTo(1080f - r - 6f).Within(1e-4f), "and the bottom");
            Vector2 high = TempTouchDriver.StickBase(new Vector2(700f, 380f), Vs, r);
            Assert.That(high.y, Is.EqualTo(1080f * 0.34f + r * 0.4f).Within(1e-3f), "0.4 r below the zone's top");
            var stick = new TempTouchDriver.Stick();
            stick.Start(new Vector2(10f, 1075f), Vs, r);
            Assert.That(stick.Center, Is.EqualTo(corner));
            Assert.That(stick.Vec.x, Is.EqualTo((10f - corner.x) / r).Within(1e-5f), "a finger past the base's limit pushes");
            Assert.That(stick.Vec.y, Is.EqualTo((1075f - corner.y) / r).Within(1e-5f));
        }

        [Test]
        public void AFingerTakesAButtonTheStickOrTheLook()
        {
            var parent = new GameObject("TempTouchDriverTests");
            var camera = new GameObject("TempTouchDriverTests camera", typeof(Camera)).GetComponent<Camera>();
            try
            {
                var arena = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera);
                var player = arena.Player;
                var driver = TempTouchDriver.Attach(parent, player);
                var inset = Vector2.zero;
                // JUMP under the finger: do_jump at once (the input phase hands it over before the frame's tick)
                Vector2 jump = TempTouchDriver.ButtonCenter(TempTouchDriver.JumpWidget, Vs, inset);
                driver.Finger(1, TouchPhase.Began, jump, Vector2.zero, Vs, inset);
                Assert.That(player.Motion.WantJump, Is.True, "JUMP: do_jump()");
                driver.Finger(1, TouchPhase.Ended, jump, Vector2.zero, Vs, inset);
                // CROUCH
                Vector2 crouch = TempTouchDriver.ButtonCenter(TempTouchDriver.CrouchWidget, Vs, inset);
                driver.Finger(2, TouchPhase.Began, crouch, Vector2.zero, Vs, inset);
                Assert.That(player.Stance, Is.EqualTo(1), "CROUCH: toggle_crouch()");
                driver.Finger(2, TouchPhase.Ended, crouch, Vector2.zero, Vs, inset);
                // the left top third: a look stroke, not the stick
                driver.Finger(3, TouchPhase.Began, new Vector2(300f, 200f), Vector2.zero, Vs, inset);
                Assert.That(driver.MoveStick.Held, Is.False, "above the stick's zone");
                Assert.That(player.LookHeld, Is.True, "look_begin()");
                double yaw = player.AimYaw;
                driver.Finger(3, TouchPhase.Moved, new Vector2(340f, 200f), new Vector2(40f, 0f), Vs, inset);
                Assert.That(player.AimYaw, Is.LessThan(yaw), "a drag right turns the aim right");
                driver.Finger(3, TouchPhase.Ended, new Vector2(340f, 200f), Vector2.zero, Vs, inset);
                Assert.That(player.LookHeld, Is.False, "look_end()");
                // right of 40 % of the width: a look stroke
                driver.Finger(4, TouchPhase.Began, new Vector2(1080f, 800f), Vector2.zero, Vs, inset);
                Assert.That(driver.MoveStick.Held, Is.False, "past the stick's zone");
                Assert.That(player.LookHeld, Is.True);
                driver.Finger(4, TouchPhase.Canceled, new Vector2(1080f, 800f), Vector2.zero, Vs, inset);
                Assert.That(player.LookHeld, Is.False);
                // the stick's zone: the stick, its base kept inside the zone
                driver.Finger(5, TouchPhase.Began, new Vector2(20f, 1070f), Vector2.zero, Vs, inset);
                Assert.That(driver.MoveStick.Held, Is.True, "the stick");
                float r = TempTouchDriver.StickRadius(Vs, inset);
                Assert.That(driver.MoveStick.Center, Is.EqualTo(TempTouchDriver.StickBase(new Vector2(20f, 1070f), Vs, r)));
                Assert.That(player.LookHeld, Is.False);
                // a second finger in the zone while the stick is held: a look stroke
                driver.Finger(6, TouchPhase.Began, new Vector2(400f, 700f), Vector2.zero, Vs, inset);
                Assert.That(player.LookHeld, Is.True, "one stick: the next finger looks");
                driver.Finger(6, TouchPhase.Ended, new Vector2(400f, 700f), Vector2.zero, Vs, inset);
                driver.Finger(5, TouchPhase.Ended, new Vector2(20f, 1070f), Vector2.zero, Vs, inset);
                Assert.That(driver.MoveStick.Held, Is.False, "let go");
            }
            finally
            {
                foreach (var r in parent.GetComponentsInChildren<Renderer>())
                    Object.DestroyImmediate(r.sharedMaterial);
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        // (Unity's touches: y up from the bottom)
        static Touch Now(int id, TouchPhase phase, Vector2 at) =>
            new Touch { fingerId = id, phase = phase, position = new Vector2(at.x, Vs.y - at.y) };

        /// <summary>A touch that is gone without a lift (the app in the background, the screen off, a call) is up, as in the match's
        /// controls (TouchRouter): the player ran on and the look was held, and no finger took them over.</summary>
        [Test]
        public void AFingerThatIsGoneWithoutALiftIsUp()
        {
            var parent = new GameObject("TempTouchDriverTests");
            var camera = new GameObject("TempTouchDriverTests camera", typeof(Camera)).GetComponent<Camera>();
            try
            {
                var arena = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera);
                var player = arena.Player;
                var driver = TempTouchDriver.Attach(parent, player);
                Vector2 left = new Vector2(400f, 700f), right = new Vector2(1500f, 600f);
                void Frame(params Touch[] now) => driver.Touches(now, now.Length, Vs, Vector2.zero);
                Frame(Now(0, TouchPhase.Began, left), Now(1, TouchPhase.Began, right));
                Frame(Now(0, TouchPhase.Moved, left - new Vector2(0f, 90f)), Now(1, TouchPhase.Stationary, right));
                Assert.That((driver.MoveStick.Held, player.LookHeld), Is.EqualTo((true, true)), "one runs, one looks");
                Frame(Now(1, TouchPhase.Stationary, right));
                Assert.That((driver.MoveStick.Held, player.LookHeld), Is.EqualTo((false, true)), "the stick's finger is gone: he stands");
                Assert.That(driver.MoveStick.Vec, Is.EqualTo(Vector2.zero));
                Frame(Now(1, TouchPhase.Stationary, right), Now(2, TouchPhase.Began, left));
                Assert.That(driver.MoveStick.Held, Is.True, "the next finger has the stick");
                Frame();
                Assert.That((driver.MoveStick.Held, player.LookHeld), Is.EqualTo((false, false)), "the app went away under both");
                // (the Editor's mouse is no touch: Finger alone tells of it)
                driver.Finger(int.MinValue, TouchPhase.Began, right, Vector2.zero, Vs, Vector2.zero);
                Frame();
                Assert.That(player.LookHeld, Is.True);
                driver.Finger(int.MinValue, TouchPhase.Ended, right, Vector2.zero, Vs, Vector2.zero);
            }
            finally
            {
                foreach (var r in parent.GetComponentsInChildren<Renderer>())
                    Object.DestroyImmediate(r.sharedMaterial);
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        [Test]
        public void TheInputPhaseRunsRightAfterTheInputManagerBeforeThePhysics()
        {
            PlayerLoopSystem before = PlayerLoop.GetCurrentPlayerLoop();
            int calls = 0;
            Action handler = () => calls++;
            try
            {
                InputPhase.Add(handler);
                InputPhase.Add(handler);
                PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();
                Assert.That(InputPhase.Find(loop, out int phase, out int step), Is.True, "in the player loop");
                Assert.That(InputPhase.Installed, Is.True);
                PlayerLoopSystem[] phases = loop.subSystemList;
                Assert.That(phases[phase].type, Is.EqualTo(typeof(EarlyUpdate)), "in EarlyUpdate");
                Assert.That(phases[phase].subSystemList[step - 1].type, Is.EqualTo(typeof(EarlyUpdate.UpdateInputManager)),
                    "right after the input manager reads the frame's touches");
                int fixedPhase = Array.FindIndex(phases, p => p.type == typeof(FixedUpdate));
                Assert.That(phase, Is.LessThan(fixedPhase), "before the frame's physics steps");
                int steps = 0;
                foreach (PlayerLoopSystem p in phases)
                    foreach (PlayerLoopSystem s in p.subSystemList ?? Array.Empty<PlayerLoopSystem>())
                        steps += s.type == typeof(InputPhase.Step) ? 1 : 0;
                Assert.That(steps, Is.EqualTo(1), "once, however many handlers");
                phases[phase].subSystemList[step].updateDelegate();
                Assert.That(calls, Is.EqualTo(2), "each handler added runs");
                InputPhase.Remove(handler);
                InputPhase.Remove(handler);
                phases[phase].subSystemList[step].updateDelegate();
                Assert.That(calls, Is.EqualTo(2), "removed, it runs no more");
                Assert.Throws<ArgumentNullException>(() => InputPhase.Add(null));
            }
            finally
            {
                InputPhase.Remove(handler);
                InputPhase.Remove(handler);
                PlayerLoop.SetPlayerLoop(before);
            }
        }

        [Test]
        public void TheDriverDrivesThePlayersControls()
        {
            var parent = new GameObject("TempTouchDriverTests");
            var camera = new GameObject("TempTouchDriverTests camera", typeof(Camera)).GetComponent<Camera>();
            try
            {
                var arena = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera);
                var driver = TempTouchDriver.Attach(parent, arena.Player);
                Assert.That(driver.Player, Is.SameAs(arena.Player));
                Assert.That(driver.useGUILayout, Is.False, "no IMGUI layout pass");
                Assert.Throws<ArgumentNullException>(() => TempTouchDriver.Attach(null, arena.Player));
                Assert.Throws<ArgumentNullException>(() => TempTouchDriver.Attach(parent, null));
            }
            finally
            {
                foreach (var r in parent.GetComponentsInChildren<Renderer>())
                    Object.DestroyImmediate(r.sharedMaterial);
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(camera.gameObject);
            }
        }
    }
}
