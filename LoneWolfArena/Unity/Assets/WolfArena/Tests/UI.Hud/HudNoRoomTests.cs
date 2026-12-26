// EditMode tests of the HUD's NO ROOM (hud.gd at integ/fix-godot 09a26717, lane sp-body): a stance button the body has
// no room for (player.toggle_crouch / toggle_prone false: Fighter.set_stance refused it), a JUMP from prone or a crouch
// that found no room to stand up (the player's stance_refused) and SPRINT from a crouch or prone without head room each
// show "NO ROOM" for 0.9 s, and the refused SPRINT does not run. Unity only: the word stands over the button that was
// pressed (hud.gd _no_room: in the middle of the screen, font 48), a wall with no place for it says it too, and a MEDKIT
// with nothing to heal says HEALTH IS FULL in the same way. Scripted fingers on a 1280 x 720 canvas with the default
// layout, as HudTouchTests.
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class HudNoRoomTests
    {
        static readonly CanvasSpace Space = new CanvasSpace(1f, 720f);
        static readonly GVec2 Vs = new GVec2(1280f, 720f);
        const float Frame60 = 1f / 60f;

        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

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

        // What stands over a button now ("" = nothing).
        string Said() => hud.Word.T > 0.0 ? hud.Word.Text : "";

        void AssertNoRoom(string id, string why)
        {
            Assert.That(Said(), Is.EqualTo("NO ROOM"), why);
            Assert.That(hud.Word.Id, Is.EqualTo(id), why + ": over its button");
            Assert.That(hud.Word.T, Is.EqualTo(0.9).Within(2.5 * Frame60), "for 0.9 s");
            Assert.That(hud.Center.T, Is.EqualTo(0.0), "the middle stays free");
        }

        [Test]
        public void AStanceButtonWithRoomSaysNothing()
        {
            Tap(CenterOf("crouch"));
            Tap(CenterOf("prone"));
            Assert.That(player.Log, Does.Contain("ToggleCrouch"));
            Assert.That(player.Log, Does.Contain("ToggleProne"));
            Assert.That(Said(), Is.Empty);
        }

        [Test]
        public void AWallWithNoPlaceSaysNoRoom()
        {
            player.RefuseWall();
            AssertNoRoom("wall", "WALL refused");
        }

        [Test]
        public void ACrouchTheBodyHasNoRoomForSaysNoRoom()
        {
            player.RoomForStance = false;
            Tap(CenterOf("crouch"));
            Assert.That(player.Log, Does.Contain("ToggleCrouch"));
            Assert.That(player.StanceNow, Is.EqualTo(0), "still standing");
            AssertNoRoom("crouch", "CROUCH refused (Fighter.set_stance)");
        }

        [Test]
        public void AProneTheBodyHasNoRoomForSaysNoRoom()
        {
            player.RoomForStance = false;
            Tap(CenterOf("prone"));
            Assert.That(player.Log, Does.Contain("ToggleProne"));
            AssertNoRoom("prone", "PRONE refused (Fighter.set_stance)");
        }

        /// UNITY ONLY: MEDKIT with nothing to heal says so in the same short word; a wounded man's, an empty bag's and the
        /// second tap (it stops the heal) say nothing, and what stands in the middle of the screen stays.
        [Test]
        public void AMedkitAtFullHealthSaysThatHealthIsFull()
        {
            player.HpNow = 140f;
            Tap(CenterOf("medkit"));
            Assert.That(Said(), Is.Empty, "wounded: the kit starts");
            player.HealingNow = true;
            player.HpNow = 200f;
            Tap(CenterOf("medkit"));
            Assert.That(Said(), Is.Empty, "a second tap stops it");
            player.HealingNow = false;
            player.MedkitsNow = 0;
            Tap(CenterOf("medkit"));
            Assert.That(Said(), Is.Empty, "no kit left: the button's 0 says it");
            player.MedkitsNow = 2;
            hud.ShowCenter("RAVI LEFT", 2f, Color.white, 40);
            Tap(CenterOf("medkit"));
            Assert.That((Said(), hud.Word.Id), Is.EqualTo(("HEALTH IS FULL", "medkit")));
            Assert.That(hud.Center.Text, Is.EqualTo("RAVI LEFT"), "another message stands in the middle beside it");
            hud.Process(0.5f);
            Tap(CenterOf("medkit"));
            Assert.That(hud.Word.T, Is.EqualTo(0.9).Within(2.5 * Frame60), "and again for each tap");
            hud.Process(1f);
            Assert.That(Said(), Is.Empty);
            Assert.That(player.Log.FindAll(call => call == "UseMedkit").Count, Is.EqualTo(5), "the player is asked each time, as ever");
        }

        sealed class Wader : FakeControls, IHudPlayerView
        {
            public bool Wet;
            public bool InFlood => Wet;
            public IFighterView SpectatingNow() => null;
            public GDict KitAtDeath { get; } = new GDict();
            public double LastShotTime => -99.0;
            public bool CanSee(Vector3 point) => true;
            public Vector3[] GrenadeArc() => System.Array.Empty<Vector3>();
            public Vector3 ArcNormal => Vector3.up;
        }

        /// UNITY ONLY: no med kit is begun in the water (FighterBase.InFlood): the word says why nothing happens. The second tap that
        /// stops one, and one on dry ground, say nothing.
        [Test]
        public void AMedkitInTheWaterSaysWhyNothingHappens()
        {
            var wader = new Wader { HpNow = 90f, Wet = true };
            hud.Bind(wader, arena);
            Tap(CenterOf("medkit"));
            Assert.That((Said(), hud.Word.Id), Is.EqualTo(("NO MED KIT IN THE WATER", "medkit")));
            hud.Process(1f);
            wader.HealingNow = true;
            Tap(CenterOf("medkit"));
            Assert.That(Said(), Is.Empty, "one that goes on is stopped there");
            wader.HealingNow = false;
            wader.MedkitsNow = 0;
            Tap(CenterOf("medkit"));
            Assert.That(Said(), Is.Empty, "no kit left: the button's 0 says it");
            wader.MedkitsNow = 1;
            wader.Wet = false;
            Tap(CenterOf("medkit"));
            Assert.That(Said(), Is.Empty, "on dry ground the kit starts");
            Assert.That(wader.Log.FindAll(call => call == "UseMedkit").Count, Is.EqualTo(4), "the player is asked each time, as ever");
        }

        [Test]
        public void AJumpThatFindsNoRoomToStandUpSaysNoRoom()
        {
            player.StanceNow = 2;
            Tap(CenterOf("jump"));
            Assert.That(player.Log, Does.Contain("DoJump"));
            Assert.That(Said(), Is.Empty, "the jump is the tick's: nothing yet");
            player.RefuseStance();       // the tick: stance_refused.emit(STAND)
            AssertNoRoom("jump", "JUMP from prone without head room (stance_refused)");
        }

        [Test]
        public void SprintFromACrouchWithoutHeadRoomSaysNoRoomAndDoesNotRun()
        {
            player.StanceNow = 1;
            player.RoomForStance = false;
            Tap(CenterOf("sprint"));
            Assert.That(player.Log, Does.Contain("ToggleCrouch"), "SPRINT stands up first");
            Assert.That(hud.AutoSprint, Is.False, "no head room to get up: no sprint");
            AssertNoRoom("sprint", "SPRINT refused");
            Frame();
            Assert.That(player.Move, Is.EqualTo(Vector2.zero), "it does not run on its own");
        }

        /// A player's LEFT, the training's opening: what the match says in the middle stays its time, and the word stands over its button.
        [Test]
        public void TheMessageInTheMiddleAndTheWordOverAButtonStandTogether()
        {
            player.RoomForStance = false;
            foreach (string button in new[] { "crouch", "prone", "sprint", "jump" })
            {
                hud.ShowCenter("RAVI LEFT", 1.6f, Color.cyan, 64);
                player.StanceNow = button == "sprint" ? 1 : button == "jump" ? 2 : 0;
                Tap(CenterOf(button));
                if (button == "jump")
                    player.RefuseStance();
                Assert.That((hud.Center.Text, hud.Center.Size, hud.Center.Col), Is.EqualTo(("RAVI LEFT", 64, Color.cyan)), button);
                Assert.That(hud.Center.T, Is.EqualTo(1.6 - 2.0 * Frame60).Within(1e-3), button + ": its own time runs on");
                Assert.That((Said(), hud.Word.Id), Is.EqualTo(("NO ROOM", button)), "the last one pressed says it");
            }
            while (hud.Word.T > 0.0)
                Frame();
            player.StanceNow = 0;
            Tap(CenterOf("crouch"));
            for (int i = 0; i < 20; i++)
                Frame();
            Tap(CenterOf("crouch"));
            Assert.That(hud.Word.T, Is.EqualTo(0.9).Within(2.5 * Frame60), "the next refusal keeps the word up");
        }

        /// Where it stands: a finger's width over its button (under JUMP: the scope is right over that one), not on another one, on every
        /// shape of screen.
        [Test]
        public void TheWordStandsOverItsButton([Values("wall", "crouch", "prone", "jump", "sprint", "medkit")] string id, [Values(1280f, 1600f, 1680f)] float wide)
        {
            hud.Size = new Vector2(wide, 720f);
            var vs = new GVec2(wide, 720f);
            hud.NoRoom(id);
            hud.DrawOn(new RecordingCanvas(new HalfEm()) { Size = hud.Size });
            Rect plate = hud.Word.Plate;
            GVec2 c = HudLayout.Center((GDict)hud.Layout[id], vs);
            float r = (float)HudLayout.Radius((GDict)hud.Layout[id], vs), gap = 720f * 12f / 960f;
            Assert.That(plate.height, Is.InRange(18f, 40f));
            Assert.That(plate.xMin, Is.GreaterThanOrEqualTo(0f));
            Assert.That(plate.xMax, Is.LessThanOrEqualTo(wide));
            Assert.That(id == "jump" ? plate.yMin - c.y - r : c.y - r - plate.yMax, Is.EqualTo(gap).Within(1f), "12 of 960 from the button: " + plate);
            Assert.That(plate.xMin < c.x && c.x < plate.xMax, "over it, not beside it");
            foreach (string other in new[] { "wall", "crouch", "prone", "jump", "sprint", "medkit", "grenade", "fire_r", "scope", "reload", "swap" })
            {
                GVec2 o = HudLayout.Center((GDict)hud.Layout[other], vs);
                double ro = HudLayout.Radius((GDict)hud.Layout[other], vs), dx = o.x - Mathf.Clamp(o.x, plate.xMin, plate.xMax), dy = o.y - Mathf.Clamp(o.y, plate.yMin, plate.yMax);
                Assert.That(dx * dx + dy * dy, Is.GreaterThanOrEqualTo(ro * ro), "it lies on " + other);
            }
        }

        [Test]
        public void AfterTheHudLetsThePlayerGoItsRefusalsAreNotItsOwn()
        {
            hud.Bind(null, arena);
            player.RefuseStance();
            Assert.That(Said(), Is.Empty, "unbound: the old player's signal is disconnected");
        }
    }
}
