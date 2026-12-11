// online lane, tests only: Assets/WolfArena/Tests/Game.Online/OnlineControlsTests.cs, assembly WolfArena.Game.Online.Tests
// (PlayMode). OnlineControls, the player's controls in an online match until the HUD drives them, on a session with no
// room (MatchSession's Step and Draw do nothing without one): its fingers in Godot's places (pixels from the top left, a
// drag's y down) on a 2400 x 1080 screen with no inset, its frames on the test's clock (the component's own Update is
// off: no real finger or key gets in). A finger going down in hud.gd's stick zone (the left 40 % below the top 34 %) is
// the floating stick, any other a look stroke; the stick's push into Wish's stick (x right, y forward), nothing under its
// dead zone, SPRINT held once pushed forward past the ring for 0.12 s and let go under 0.85 of it, all of it gone when
// the finger lifts; a look stroke turning Wish's yaw and pitch as player.gd add_look does at a new install's General
// sensitivity (LOOK.curve's travel, the same however the drag is cut), the pitch kept to PITCH_MIN .. PITCH_MAX, a new
// stroke starting the curve over; the stick and a look stroke at once, each its own finger; a frame allocating nothing.
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using WolfArena.Core;
using WolfArena.Net.Protocol.Match;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.Game.Online.Tests
{
    public class OnlineControlsTests
    {
        const double DegToRad = System.Math.PI / 180.0;
        const float Frame = 1f / 60f;
        static readonly Vector2 Vs = new Vector2(2400f, 1080f);
        static readonly Vector2 StickPlace = new Vector2(300f, 800f);     // in the stick's zone, its ring inside it
        static readonly Vector2 LookPlace = new Vector2(1800f, 500f);

        MatchSession session;
        OnlineControls controls;
        float radius;

        [SetUp]
        public void TheControlsOnASessionWithNoRoom()
        {
            Services.Reset();      // no GameState: a new install's settings
            var go = new GameObject("Online controls (test)");
            session = go.AddComponent<MatchSession>();
            controls = go.AddComponent<OnlineControls>();
            controls.enabled = false;
            controls.Session = session;
            radius = TempTouchDriver.StickRadius(Vs, Vector2.zero);
        }

        [TearDown]
        public void NothingLeft()
        {
            if (session != null) Object.DestroyImmediate(session.gameObject);
            Services.Reset();
        }

        void Down(int id, Vector2 pos) => controls.Finger(id, TouchPhase.Began, pos, Vector2.zero, Vs, Vector2.zero);

        void Move(int id, Vector2 pos, Vector2 rel) => controls.Finger(id, TouchPhase.Moved, pos, rel, Vs, Vector2.zero);

        void Up(int id, Vector2 pos) => controls.Finger(id, TouchPhase.Ended, pos, Vector2.zero, Vs, Vector2.zero);

        // the stick's finger `push` ring radii right (x) and down (y) of its base
        void Push(Vector2 push) => Move(1, StickPlace + push * radius, Vector2.zero);

        bool Sprinting => (session.Wish.Held & MatchButtons.Sprint) != 0;

        // the yaw (radians) a look stroke of `d` screen heights to the right turns at a new install's General sensitivity:
        // add_look's degrees per pixel at LOOK.curve's rate along the way, LOOK_YAW per screen height at the full rate
        static double YawOf(double d) =>
            -Player.LOOK_YAW * Player.SensGain(Player.Setting("sens_general", Player.SENS_GENERAL_DEFAULT)) * Player.LookTravel(d) * DegToRad;

        [Test]
        public void AFingerDownInTheSticksZoneIsTheStickAnyOtherALookStroke()
        {
            Down(1, StickPlace);
            Assert.That(controls.MoveStick.Held, Is.True, "the left 40 %, below the top 34 %");
            Assert.That(controls.MoveStick.Center.x, Is.EqualTo(StickPlace.x).Within(1e-3), "the base where the finger went down");
            Assert.That(controls.MoveStick.Center.y, Is.EqualTo(StickPlace.y).Within(1e-3));
            Assert.That(controls.LookHeld, Is.False);
            Up(1, StickPlace);
            Assert.That(controls.MoveStick.Held, Is.False);

            Down(2, new Vector2(300f, 300f));
            Assert.That(controls.LookHeld, Is.True, "above the top 34 %: a look stroke");
            Assert.That(controls.MoveStick.Held, Is.False);
            Up(2, new Vector2(300f, 300f));
            Assert.That(controls.LookHeld, Is.False);

            Down(3, new Vector2(1500f, 800f));
            Assert.That(controls.LookHeld, Is.True, "right of the left 40 %: a look stroke");
            Assert.That(controls.MoveStick.Held, Is.False);
        }

        [Test]
        public void TheStickPushesWishsStickAndSprintsPushedForwardPastTheRingFor012s()
        {
            Down(1, StickPlace);
            Push(new Vector2(0f, -0.5f));
            controls.Step(Frame);
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.0).Within(1e-4));
            Assert.That(session.Wish.MoveY, Is.EqualTo(0.5).Within(1e-4), "forward half the ring");
            Assert.That(Sprinting, Is.False);
            Push(new Vector2(0.5f, 0.25f));
            controls.Step(Frame);
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.5).Within(1e-4), "right");
            Assert.That(session.Wish.MoveY, Is.EqualTo(-0.25).Within(1e-4), "back");
            Push(new Vector2(0.1f, 0f));
            controls.Step(Frame);
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.0), "under 0.12 of the ring: standing still");
            Assert.That(session.Wish.MoveY, Is.EqualTo(0.0));

            Push(new Vector2(0f, -1.3f));
            controls.Step(0.05f);
            Assert.That(session.Wish.MoveY, Is.EqualTo(1.0).Within(1e-4), "past the ring: a full push");
            Assert.That(Sprinting, Is.False);
            controls.Step(0.05f);
            Assert.That(Sprinting, Is.False, "0.10 s past the ring");
            controls.Step(0.05f);
            Assert.That(Sprinting, Is.True, "0.15 s past the ring forward: SPRINT");
            Push(new Vector2(0f, -0.9f));
            controls.Step(Frame);
            Assert.That(Sprinting, Is.True, "the lock holds down to 0.85 of the ring");
            Assert.That(session.Wish.MoveY, Is.EqualTo(0.9).Within(1e-4));
            Push(new Vector2(0f, -0.6f));
            controls.Step(Frame);
            Assert.That(Sprinting, Is.False, "under 0.85 of the ring: let go");
            Assert.That(session.Wish.MoveY, Is.EqualTo(0.6).Within(1e-4));

            Push(new Vector2(0f, -1.3f));
            for (int i = 0; i < 10; i++) controls.Step(Frame);
            Assert.That(Sprinting, Is.True);
            Up(1, StickPlace);
            controls.Step(Frame);
            Assert.That(session.Wish.MoveX, Is.EqualTo(0.0), "the finger lifted: nothing");
            Assert.That(session.Wish.MoveY, Is.EqualTo(0.0));
            Assert.That(Sprinting, Is.False);
        }

        [Test]
        public void ALookStrokeTurnsWishAsPlayerGdsAddLookDoes()
        {
            float h = Vs.y;
            Down(2, LookPlace);
            Move(2, LookPlace + new Vector2(0.05f * h, 0f), new Vector2(0.05f * h, 0f));
            Move(2, LookPlace + new Vector2(0.1f * h, 0f), new Vector2(0.05f * h, 0f));
            Assert.That(session.Wish.Yaw, Is.EqualTo(YawOf(0.1)).Within(1e-6), "a tenth of the height right, in two moves");
            Assert.That(session.Wish.Pitch, Is.EqualTo(0.0));
            Move(2, LookPlace + new Vector2(0.2f * h, 0f), new Vector2(0.1f * h, 0f));
            Assert.That(session.Wish.Yaw, Is.EqualTo(YawOf(0.2)).Within(1e-6), "the stroke goes on along LOOK.curve");
            Up(2, LookPlace + new Vector2(0.2f * h, 0f));

            Down(2, LookPlace);
            Move(2, LookPlace + new Vector2(0.1f * h, 0f), new Vector2(0.1f * h, 0f));
            Assert.That(session.Wish.Yaw, Is.EqualTo(YawOf(0.2) + YawOf(0.1)).Within(1e-6), "a new stroke starts the curve over");
            Up(2, LookPlace);

            double yaw = session.Wish.Yaw;
            Down(4, LookPlace);
            Move(4, LookPlace + new Vector2(0f, -0.02f * h), new Vector2(0f, -0.02f * h));
            Assert.That(session.Wish.Pitch, Is.EqualTo(-YawOf(0.02) * Player.LOOK_PITCH).Within(1e-6), "up: LOOK.pitch of the yaw's rate");
            Assert.That(session.Wish.Yaw, Is.EqualTo(yaw));
            Move(4, LookPlace + new Vector2(0f, -2f * h), new Vector2(0f, -2f * h));
            Assert.That(session.Wish.Pitch, Is.EqualTo(PlayerCamera.PITCH_MAX * DegToRad).Within(1e-9), "kept to PITCH_MAX");
            Move(4, LookPlace + new Vector2(0f, 4f * h), new Vector2(0f, 6f * h));
            Assert.That(session.Wish.Pitch, Is.EqualTo(PlayerCamera.PITCH_MIN * DegToRad).Within(1e-9), "kept to PITCH_MIN");
        }

        [Test]
        public void TheStickAndALookStrokeAtOnceEachItsOwnFinger()
        {
            float h = Vs.y;
            Down(1, StickPlace);
            Down(2, LookPlace);
            Assert.That(controls.MoveStick.Held && controls.LookHeld, Is.True);
            Push(new Vector2(0f, -0.5f));
            Move(2, LookPlace + new Vector2(0.05f * h, 0f), new Vector2(0.05f * h, 0f));
            controls.Step(Frame);
            Assert.That(session.Wish.MoveY, Is.EqualTo(0.5).Within(1e-4));
            Assert.That(session.Wish.Yaw, Is.EqualTo(YawOf(0.05)).Within(1e-6));
            Up(2, LookPlace);
            controls.Step(Frame);
            Assert.That(controls.LookHeld, Is.False);
            Assert.That(session.Wish.MoveY, Is.EqualTo(0.5).Within(1e-4), "the stick's finger still down");
            Up(1, StickPlace);
            controls.Step(Frame);
            Assert.That(session.Wish.MoveY, Is.EqualTo(0.0));
            Assert.That(session.Wish.Yaw, Is.EqualTo(YawOf(0.05)).Within(1e-6), "the look stays where the stroke left it");
        }

        [Test]
        public void AFrameAllocatesNothing()
        {
            Down(1, StickPlace);
            Down(2, LookPlace);
            var forward = StickPlace + new Vector2(0f, -1.3f) * radius;
            var rel = new Vector2(3f, -2f);
            controls.Finger(2, TouchPhase.Moved, LookPlace, rel, Vs, Vector2.zero);      // the settings read once before
            controls.Step(Frame);
            Assert.That(() =>
            {
                for (int i = 0; i < 1000; i++)
                {
                    controls.Finger(1, TouchPhase.Moved, forward, Vector2.zero, Vs, Vector2.zero);
                    controls.Finger(2, TouchPhase.Moved, LookPlace, rel, Vs, Vector2.zero);
                    controls.Step(Frame);
                }
            }, Is.Not.AllocatingGCMemory(), "1000 frames of the stick and a look stroke");
        }
    }
}
