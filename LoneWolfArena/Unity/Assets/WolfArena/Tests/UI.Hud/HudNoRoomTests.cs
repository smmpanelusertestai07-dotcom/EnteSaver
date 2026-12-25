// EditMode tests of the HUD's NO ROOM (hud.gd at integ/fix-godot 09a26717, lane sp-body): a stance button the body has
// no room for (player.toggle_crouch / toggle_prone false: Fighter.set_stance refused it), a JUMP from prone or a crouch
// that found no room to stand up (the player's stance_refused) and SPRINT from a crouch or prone without head room each
// show "NO ROOM" in the middle of the screen (hud.gd _no_room: show_center("NO ROOM", 0.9, Color(1.0, 0.82, 0.22), 48)),
// and the refused SPRINT does not run; Unity only: never in the place of another message there, and a MEDKIT with nothing
// to heal says HEALTH IS FULL in the same way. Scripted fingers on a 1280 x 720 canvas with the default layout, as
// HudTouchTests.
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
        public void AWallWithNoPlaceSaysNoRoom()
        {
            player.RefuseWall();
            AssertNoRoom("WALL refused");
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

        /// UNITY ONLY: MEDKIT with nothing to heal says so in the same short word; a wounded man's, an empty bag's and the
        /// second tap (it stops the heal) say nothing, and no other message is taken off the screen.
        [Test]
        public void AMedkitAtFullHealthSaysThatHealthIsFull()
        {
            player.HpNow = 140f;
            Tap(CenterOf("medkit"));
            Assert.That(hud.Center.Text, Is.Not.EqualTo("HEALTH IS FULL"), "wounded: the kit starts");
            player.HealingNow = true;
            player.HpNow = 200f;
            Tap(CenterOf("medkit"));
            Assert.That(hud.Center.Text, Is.Not.EqualTo("HEALTH IS FULL"), "a second tap stops it");
            player.HealingNow = false;
            player.MedkitsNow = 0;
            Tap(CenterOf("medkit"));
            Assert.That(hud.Center.Text, Is.Not.EqualTo("HEALTH IS FULL"), "no kit left: the button's 0 says it");
            player.MedkitsNow = 2;
            hud.ShowCenter("RAVI LEFT", 2f, Color.white, 40);
            Tap(CenterOf("medkit"));
            Assert.That(hud.Center.Text, Is.EqualTo("RAVI LEFT"), "another message stands");
            hud.Process(2.5f);
            Tap(CenterOf("medkit"));
            HUD.CenterText c = hud.Center;
            Assert.That(c.Text, Is.EqualTo("HEALTH IS FULL"));
            Assert.That(c.Size, Is.EqualTo(48));
            Assert.That(c.Dur, Is.EqualTo(0.9).Within(1e-6));
            Assert.That(player.Log.FindAll(call => call == "UseMedkit").Count, Is.EqualTo(5), "the player is asked each time, as ever");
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

        /// THE FLOOD IS COMING, a player's LEFT, the training's opening: what the match says in the middle stays its time.
        [Test]
        public void AnotherMessageInTheMiddleStaysAndNoRoomWaits()
        {
            player.RoomForStance = false;
            foreach (string button in new[] { "crouch", "prone", "sprint", "jump" })
            {
                hud.ShowCenter("THE FLOOD IS COMING", 1.6f, Color.cyan, 64);
                player.StanceNow = button == "sprint" ? 1 : button == "jump" ? 2 : 0;
                Tap(CenterOf(button));
                if (button == "jump")
                    player.RefuseStance();
                Assert.That(hud.Center.Text, Is.EqualTo("THE FLOOD IS COMING"), button);
                Assert.That((hud.Center.Size, hud.Center.Col), Is.EqualTo((64, Color.cyan)), button);
                Assert.That(hud.Center.T, Is.EqualTo(1.6 - 2.0 * Frame60).Within(1e-3), button + ": its own time runs on");
            }
            while (hud.Center.T > 0.0)
                Frame();
            player.StanceNow = 0;
            Tap(CenterOf("crouch"));
            AssertNoRoom("the message over, a refusal is told again");
            for (int i = 0; i < 20; i++)
                Frame();
            Tap(CenterOf("crouch"));
            Assert.That(hud.Center.T, Is.EqualTo(0.9).Within(2.5 * Frame60), "and the next one keeps the word up");
            hud.ShowCenter("WOLF LEFT", 2f, Color.white, 64);
            Assert.That(hud.Center.Text, Is.EqualTo("WOLF LEFT"), "the match's own word still takes its place");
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
