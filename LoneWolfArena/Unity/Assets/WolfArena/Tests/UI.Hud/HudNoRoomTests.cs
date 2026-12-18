// EditMode tests of the HUD's NO ROOM (hud.gd at integ/fix-godot 09a26717, lane sp-body): a stance button the body has
// no room for (player.toggle_crouch / toggle_prone false: Fighter.set_stance refused it), a JUMP from prone or a crouch
// that found no room to stand up (the player's stance_refused) and SPRINT from a crouch or prone without head room each
// show "NO ROOM" in the middle of the screen (hud.gd _no_room: show_center("NO ROOM", 0.9, Color(1.0, 0.82, 0.22), 48)),
// and the refused SPRINT does not run. Scripted fingers on a 1280 x 720 canvas with the default layout, as HudTouchTests.
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class HudNoRoomTests
    {
        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);
        static readonly GVec2 Vs = new GVec2(1280f, 720f);
        const float Frame60 = 1f / 60f;

        ScriptedTouchSource source;
        HUD hud;
        GameState game;
        FakeControls player;
        FakeArena arena;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            source = new ScriptedTouchSource();
            hud = HUD.Create(null, source, false);
            hud.Size = new Vector2(1280f, 720f);
            game = new GameState(new NoFiles(), null, null, null);
            hud.Game = game;
            hud.ReloadLayout();
            player = new FakeControls();
            arena = new FakeArena();
            hud.Bind(player, arena);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(hud.gameObject);
            HudLayout.Inset = GVec2.ZERO;
        }

        void Frame(float delta = Frame60)
        {
            hud.PollTouches(Space);
            hud.Process(delta);
        }

        void Tap(Vector2 at, int finger = 0)
        {
            source.Down(finger, Space.ToScreen(at));
            Frame();
            source.Up(finger);
            Frame();
        }

        Vector2 CenterOf(string id)
        {
            GVec2 c = HudLayout.Center((GDict)hud.Layout[id], Vs);
            return new Vector2(c.x, c.y);
        }

        void AssertNoRoom(string why)
        {
            HUD.CenterText c = hud.Center;
            Assert.That(c.Text, Is.EqualTo("NO ROOM"), why);
            Assert.That(c.Size, Is.EqualTo(48), "a short word: font 48");
            Assert.That(c.Dur, Is.EqualTo(0.9).Within(1e-6), "for 0.9 s");
            Assert.That(c.Col, Is.EqualTo(new Color(1f, 0.82f, 0.22f)), "in hud.gd's amber");
        }

        [Test]
        public void AStanceButtonWithRoomSaysNothing()
        {
            Tap(CenterOf("crouch"));
            Tap(CenterOf("prone"));
            Assert.That(player.Log, Does.Contain("ToggleCrouch"));
            Assert.That(player.Log, Does.Contain("ToggleProne"));
            Assert.That(hud.Center.Text, Is.Not.EqualTo("NO ROOM"));
        }

        [Test]
        public void ACrouchTheBodyHasNoRoomForSaysNoRoom()
        {
            player.RoomForStance = false;
            Tap(CenterOf("crouch"));
            Assert.That(player.Log, Does.Contain("ToggleCrouch"));
            Assert.That(player.StanceNow, Is.EqualTo(0), "still standing");
            AssertNoRoom("CROUCH refused (Fighter.set_stance)");
        }

        [Test]
        public void AProneTheBodyHasNoRoomForSaysNoRoom()
        {
            player.RoomForStance = false;
            Tap(CenterOf("prone"));
            Assert.That(player.Log, Does.Contain("ToggleProne"));
            AssertNoRoom("PRONE refused (Fighter.set_stance)");
        }

        [Test]
        public void AJumpThatFindsNoRoomToStandUpSaysNoRoom()
        {
            player.StanceNow = 2;
            Tap(CenterOf("jump"));
            Assert.That(player.Log, Does.Contain("DoJump"));
            Assert.That(hud.Center.Text, Is.Not.EqualTo("NO ROOM"), "the jump is the tick's: nothing yet");
            player.RefuseStance();       // the tick: stance_refused.emit(STAND)
            AssertNoRoom("JUMP from prone without head room (stance_refused)");
        }

        [Test]
        public void SprintFromACrouchWithoutHeadRoomSaysNoRoomAndDoesNotRun()
        {
            player.StanceNow = 1;
            player.RoomForStance = false;
            Tap(CenterOf("sprint"));
            Assert.That(player.Log, Does.Contain("ToggleCrouch"), "SPRINT stands up first");
            Assert.That(hud.AutoSprint, Is.False, "no head room to get up: no sprint");
            AssertNoRoom("SPRINT refused");
            Frame();
            Assert.That(player.Move, Is.EqualTo(Vector2.zero), "it does not run on its own");
        }

        [Test]
        public void AfterTheHudLetsThePlayerGoItsRefusalsAreNotItsOwn()
        {
            hud.Bind(null, arena);
            player.RefuseStance();
            Assert.That(hud.Center.Text, Is.Not.EqualTo("NO ROOM"), "unbound: the old player's signal is disconnected");
        }
    }
}
