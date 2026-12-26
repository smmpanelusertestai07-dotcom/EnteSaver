// EditMode tests of the HUD's touch controls (hud lane; hud.gd main: _on_down, _widget_at, _press, _on_drag, _on_up,
// the floating stick and its sprint, the auto sprint, release_all) through the TouchRouter, with scripted fingers on a
// 1280 x 720 canvas and the default layout (HudLayout.resolve({})) unless a test saves another: what each control asks
// of the player (a FakeControls that logs it), as Godot's HUD asks it. Also the checks of run_tests.gd
// _test_hud_close_up / _test_hud_look and shots_hud.gd that are the HUD's (FIRE's growth, the magazine bar, CHANGE GUN,
// a tap on PRONE). The HUD here has no canvas (nothing drawn but on a RecordingCanvas, no fonts) and no input phase:
// each frame is PollTouches then Process, as the frame's input phase and Update run them.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class HudTouchTests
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

        // ------------------------------------------------------------------ helpers

        void Frame(float delta = Frame60)
        {
            hud.PollTouches(Space);
            hud.Process(delta);
        }

        void Down(int finger, Vector2 at) => source.Down(finger, Space.ToScreen(at));
        void Move(int finger, Vector2 to) => source.Move(finger, Space.ToScreen(to));

        /// A finger goes down at `at`, a frame, it lifts, a frame.
        void Tap(Vector2 at, int finger = 0)
        {
            Down(finger, at);
            Frame();
            source.Up(finger);
            Frame();
        }

        Vector2 CenterOf(string id)
        {
            GVec2 c = HudLayout.Center((GDict)hud.Layout[id], Vs);
            return new Vector2(c.x, c.y);
        }

        double TouchRadiusOf(string id) => HudLayout.TouchRadius((GDict)hud.Layout[id], Vs);

        Vector2 SlotCenter(int i)
        {
            GRect2 r = HudLayout.WeaponSlot((GDict)hud.Layout["weapons"], Vs, i);
            return new Vector2(r.position.x + r.size.x * 0.5f, r.position.y + r.size.y * 0.5f);
        }

        List<string> Calls(string prefix)
        {
            var found = new List<string>();
            foreach (string c in player.Log)
                if (c.StartsWith(prefix, System.StringComparison.Ordinal))
                    found.Add(c);
            return found;
        }

        // ------------------------------------------------------------------ the stick and the look

        [Test]
        public void AFingerInTheLeftZoneIsTheFloatingStickAndPushingPastItsRingLocksTheSprint()
        {
            // the default joystick: 0.23 of the 720 px unit across (r 82.8), the dynamic stick of a new install
            double r = HudLayout.Radius((GDict)hud.Layout["joystick"], Vs);
            Assert.That(r, Is.EqualTo(82.8).Within(0.001));
            Down(0, new Vector2(200f, 560f));                   // (pushed up from here the thumb stays below RUN's sign)
            Frame();
            Assert.That(hud.StickHeld, Is.True, "a finger in the left 40 % below the top 34 % holds the stick");
            Assert.That(hud.StickCenter, Is.EqualTo(new Vector2(200f, 560f)), "its base where the finger went down");
            Assert.That(player.Move, Is.EqualTo(Vector2.zero), "still under 0.12 of the ring");
            Move(0, new Vector2(200f, 560f - (float)r * 0.5f));
            Frame();
            Assert.That(player.Move.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(player.Move.y, Is.EqualTo(0.5f).Within(1e-4f), "half a ring forward walks at half the push");
            Assert.That(Calls("SetSprint"), Is.Empty);
            Move(0, new Vector2(200f, 560f - (float)r * 1.3f));
            Frame(0.05f);
            Frame(0.05f);
            Assert.That(hud.SprintLocked, Is.False, "past the ring for 0.10 s: not yet");
            Frame(0.05f);
            Assert.That(hud.SprintLocked, Is.True, "past the ring for 0.12 s (SPRINT_HOLD) locks the sprint");
            Assert.That(player.Move, Is.EqualTo(new Vector2(0f, 1f)));
            Assert.That(player.Log[player.Log.Count - 1], Is.EqualTo("SetSprint True"));
            source.Up(0);
            Frame();
            Assert.That(hud.StickHeld, Is.False);
            Assert.That(player.Move, Is.EqualTo(Vector2.zero), "the stick let go stands still");
            Assert.That(player.Log[player.Log.Count - 1], Is.EqualTo("SetSprint False"), "and the sprint stops once");
            Frame();
            Assert.That(Calls("SetSprint False").Count, Is.EqualTo(1));
        }

        /// The thumb lets go on RUN's sign, or far above where it came down: he runs on by himself. Lower, or when the system takes the
        /// touch away, he stops as before.
        [Test]
        public void AThumbLetGoOnTheRunSignKeepsHimRunning()
        {
            float r = (float)HudLayout.Radius((GDict)hud.Layout["joystick"], Vs);
            Vector2 run = CenterOf("sprint");
            void Push(Vector2 from, Vector2 to, bool stays, string why)
            {
                Down(0, from);
                Frame();
                Move(0, to);
                for (int i = 0; i < 4; i++)
                    Frame(0.05f);
                Assert.That(hud.SprintLocked, Is.True, why);
                Assert.That(hud.RunKept, Is.EqualTo(stays), why);
            }

            Vector2 below = run + new Vector2(0f, r * 1.2f + 60f);
            Push(below, below - new Vector2(0f, r * 1.1f), false, "60 below the sign");
            source.Up(0);
            Frame();
            Assert.That(hud.AutoSprint, Is.False, "he stops");
            Assert.That(player.Move, Is.EqualTo(Vector2.zero));

            Push(below, run + new Vector2(20f, 20f), true, "on the sign");
            source.Cancel(0);
            Frame();
            Assert.That(hud.AutoSprint, Is.False, "taken away by the system: he stops");

            Push(below, run + new Vector2(20f, 20f), true, "on the sign again");
            source.Up(0);
            Frame();
            Assert.That(hud.AutoSprint, Is.True);
            Assert.That(player.Move, Is.EqualTo(new Vector2(0f, 1f)), "he runs on by himself");
            Assert.That(hud.RunKept, Is.False);
            Tap(run);
            Assert.That(hud.AutoSprint, Is.False, "a tap on RUN ends it");

            game.Settings["run_mode"] = 1L;             // (DRAG: no sign to let go on)
            var low = new Vector2(240f, 640f);
            Push(low, low - new Vector2(0f, 170f), false, "170 of 172.5 above");
            Move(0, low - new Vector2(0f, 175f));
            Frame();
            Assert.That(hud.RunKept, Is.True, "far above where it came down");
            source.Up(0);
            Frame();
            Assert.That(hud.AutoSprint, Is.True);
        }

        /// Each of these acts when the finger comes down, as always. A thumb that then slides off turns the view with what it moves
        /// from there on; a tap that trembles does not.
        [TestCase("jump")]
        [TestCase("crouch")]
        [TestCase("prone")]
        [TestCase("scope")]
        [TestCase("reload")]
        [TestCase("swap")]
        public void AThumbThatSlidesOffAButtonTurnsTheView(string id)
        {
            Vector2 at = CenterOf(id);
            Down(0, at);
            Frame();
            int acts = player.Log.Count;
            Assert.That(acts, Is.EqualTo(1), "at once");
            Move(0, at + new Vector2(7.5f, 0f));
            Frame();
            source.Up(0);
            Frame();
            Assert.That(player.Log.Count, Is.EqualTo(acts), "10 pixels: a tap");
            player.Log.Clear();
            Down(0, at);
            Frame();
            player.Log.Clear();
            Move(0, at + new Vector2(-40f, 0f));
            Frame();
            Move(0, at + new Vector2(-75f, 4f));
            Frame();
            source.Up(0);
            Frame();
            Assert.That(player.Log, Is.EqualTo(new[] { "LookBegin", "AddLook -35 4", "LookEnd" }), "100 pixels: it turns, and acts once");
        }

        /// While another finger turns the view (or holds FIRE), and on what is used up by a press, a sliding thumb does nothing more.
        [Test]
        public void ASlidingThumbLeavesTheViewToTheFingerThatHasIt()
        {
            Down(1, new Vector2(640f, 330f));
            Frame();
            Vector2 at = CenterOf("jump");
            Down(0, at);
            Frame();
            player.Log.Clear();
            Move(0, at + new Vector2(-60f, 0f));
            Frame();
            Assert.That(player.Log, Is.Empty);
            source.Up(1);
            source.Up(0);
            Frame();
            foreach (string id in new[] { "medkit", "wall", "grenade" })
            {
                Down(0, CenterOf(id));
                Frame();
                player.Log.Clear();
                Move(0, CenterOf(id) + new Vector2(-60f, -10f));
                Frame();
                Assert.That(player.Log, Is.Empty, id);
                source.Up(0);
                Frame();
            }
        }

        /// Pushed past the ring in a crouch the stick keeps the run ready, but he only walks: RUN is lit and the arc is at the stick once he
        /// stands. Without RUN's button (run mode DRAG) the same goes for the sign above the stick.
        [Test]
        public void NothingSaysThatHeRunsWhileHeCrouchesOrLies([Values(HudPlayer.CROUCH, HudPlayer.PRONE)] int stance)
        {
            double r = HudLayout.Radius((GDict)hud.Layout["joystick"], Vs);
            // (the arcs round the stick's middle, and those round the sign's 1.32 of its radius above it)
            int Arcs(double radius, double above)
            {
                var canvas = new RecordingCanvas();
                hud.DrawOn(canvas);
                Vector2 c = hud.StickCenter - new Vector2(0f, (float)(above * r));
                return canvas.Calls.Count(x => x.Op == "draw_arc" && (Vector2.Distance((Vector2)x["center"], c) < 0.1f)
                    && Mathf.Abs((float)x["radius"] - (float)(radius * r)) < 0.1f);
            }

            foreach (long mode in new[] { 2L, 1L })
            {
                game.Settings["run_mode"] = mode;
                player.StanceNow = stance;
                Down(0, new Vector2(200f, 500f));
                Frame();
                Move(0, new Vector2(200f, 500f - (float)r * 1.3f));
                for (int i = 0; i < 4; i++)
                    Frame(0.05f);
                Assert.That(hud.SprintLocked, Is.True, "ready");
                Assert.That((Arcs(HUD.STICK_RUN, 0.0), Arcs(0.24, 1.32)), Is.EqualTo((0, 0)), "run mode " + mode + ": he only walks");
                player.StanceNow = HudPlayer.STAND;
                Frame(0.05f);
                Assert.That((Arcs(HUD.STICK_RUN, 0.0), Arcs(0.24, 1.32)), Is.EqualTo((1, mode == 1L ? 1 : 0)), "run mode " + mode + ": he stands and runs");
                source.Up(0);
                Frame();
            }
        }

        /// (the glyph of RUN's own button)
        [Test]
        public void RunIsNotLitWhileHeCrouches()
        {
            var sprint = (GDict)hud.Layout["sprint"];
            GVec2 at = HudLayout.Center(sprint, Vs);
            Color Glyph()
            {
                var canvas = new RecordingCanvas();
                hud.DrawOn(canvas);
                CanvasCall icon = canvas.Calls.Find(c => c.Op == "draw_texture_rect" && ((Rect)c["rect"]).Contains(new Vector2(at.x, at.y))
                    && ((Rect)c["rect"]).width < 2.0 * HudLayout.Radius(sprint, Vs));
                return (Color)icon["modulate"];
            }

            Color rest = Glyph();
            double r = HudLayout.Radius((GDict)hud.Layout["joystick"], Vs);
            player.StanceNow = HudPlayer.CROUCH;
            Down(0, new Vector2(200f, 500f));
            Frame();
            Move(0, new Vector2(200f, 500f - (float)r * 1.3f));
            for (int i = 0; i < 4; i++)
                Frame(0.05f);
            Assert.That(hud.SprintLocked, Is.True, "ready");
            Assert.That(Glyph(), Is.EqualTo(rest), "a crouched man does not run");
            player.StanceNow = HudPlayer.STAND;
            Frame(0.05f);
            Assert.That(Glyph(), Is.Not.EqualTo(rest), "he stands: lit");
        }

        [Test]
        public void TheStickKeepsItsBaseInItsZoneAndFollowsAFingerFarPastTheRing()
        {
            double r = HudLayout.Radius((GDict)hud.Layout["joystick"], Vs);
            Down(0, new Vector2(20f, 700f));
            Frame();
            // _start_joystick: x within r + 6 .. 0.4 of the width, y within 0.34 of the height + 0.4 r .. the height - r - 6
            Assert.That(hud.StickCenter.x, Is.EqualTo((float)(r + 6.0)).Within(1e-3f));
            Assert.That(hud.StickCenter.y, Is.EqualTo((float)(720.0 - r - 6.0)).Within(1e-3f));
            Move(0, new Vector2(500f, 720f - (float)r - 6f));
            Frame();
            // past 1.6 radii the base follows: it stays 1.6 radii behind the finger
            Assert.That(hud.StickVec.magnitude, Is.EqualTo(1.6f).Within(1e-3f));
            Assert.That(hud.StickCenter.x, Is.EqualTo(500f - (float)r * 1.6f).Within(1e-2f));
        }

        [Test]
        public void AFingerOutsideTheControlsTurnsTheViewByItsDragsUntilItLifts()
        {
            var at = new Vector2(640f, 360f);
            Assert.That(hud.WidgetAt(at), Is.EqualTo(""));
            Down(1, at);
            Frame();
            Assert.That(player.Log, Is.EqualTo(new[] { "LookBegin" }));
            Move(1, at + new Vector2(10f, -5f));
            Frame();
            Frame();                // (a finger that holds still sends no drag)
            Move(1, at + new Vector2(13f, -1f));
            Frame();
            source.Up(1);
            Frame();
            Assert.That(player.Log, Is.EqualTo(new[] { "LookBegin", "AddLook 10 -5", "AddLook 3 4", "LookEnd" }));
        }

        /// The canvas is 720 units high on every phone, its screen is not (a 1080 high phone: 1.5 pixels a unit). The player's
        /// look holds a drag against Screen.height (IPlayerControls.AddLook: screen pixels), so what the HUD hands over must
        /// be the same share of the screen's height as the finger's way on the glass: the look area, FIRE and the eye button.
        [TestCase(1280f, 720f)]
        [TestCase(1600f, 720f)]
        [TestCase(2142f, 960f)]
        [TestCase(2400f, 1080f)]
        [TestCase(3120f, 1440f)]
        public void ALookDragIsTheSameShareOfTheScreenOnEveryPhone(float width, float height)
        {
            CanvasSpace phone = CanvasSpace.OfScreen(width, height);
            hud.Size = new Vector2(width / phone.Scale, height / phone.Scale);
            game.Settings["freelook_button"] = true;
            hud.ReloadLayout();
            var size = new GVec2(hud.Size.x, hud.Size.y);
            GVec2 fire = HudLayout.Center((GDict)hud.Layout["fire_r"], size);
            GVec2 eye = HudLayout.Center((GDict)hud.Layout["freelook"], size);
            var way = new Vector2(36f, -18f);            // canvas units: 5 % and 2.5 % of the 720 high canvas
            foreach (Vector2 from in new[] { new Vector2(hud.Size.x * 0.5f, 360f), new Vector2(fire.x, fire.y), new Vector2(eye.x, eye.y) })
            {
                player.Log.Clear();
                player.Drags.Clear();
                source.Down(3, phone.ToScreen(from));
                hud.PollTouches(phone);
                hud.Process(Frame60);
                source.Move(3, phone.ToScreen(from + way));
                hud.PollTouches(phone);
                hud.Process(Frame60);
                source.Up(3);
                hud.PollTouches(phone);
                hud.Process(Frame60);
                Assert.That(player.Drags.Count, Is.EqualTo(1), "from " + from + ": " + string.Join(" | ", player.Log));
                Assert.That(player.Drags[0].x / height, Is.EqualTo(way.x / 720f).Within(1e-4f), "from " + from + ", sideways");
                Assert.That(player.Drags[0].y / height, Is.EqualTo(way.y / 720f).Within(1e-4f), "from " + from + ", up");
            }
        }

        // ------------------------------------------------------------------ FIRE

        [Test]
        public void FireShootsWhileHeldAimsWithItsDragAndLetsGoWhenItLifts()
        {
            Vector2 fc = CenterOf("fire_r");
            Down(2, fc);
            Frame();
            Move(2, fc + new Vector2(6f, 2f));
            Frame();
            source.Up(2);
            Frame();
            Assert.That(player.Log, Is.EqualTo(new[] { "SetFiring True", "AddLook 6 2 fire", "SetFiring False" }));
        }

        [Test]
        public void AFireTheSystemTookAwayLetsGoWithoutTheReleaseShooting()
        {
            Down(2, CenterOf("fire_r"));
            Frame();
            source.Cancel(2);
            Frame();
            Assert.That(player.Log, Is.EqualTo(new[] { "SetFiring True", "CancelInput" }));
        }

        [Test]
        public void WithTwoFireButtonsHeldTheShootingStopsWithTheLastOne()
        {
            game.Settings["left_fire"] = 0L;     // the left fire button always shown
            Down(0, CenterOf("fire_r"));
            Down(1, CenterOf("fire_l"));
            Frame();
            source.Up(0);
            Frame();
            Assert.That(Calls("SetFiring"), Is.EqualTo(new[] { "SetFiring True", "SetFiring True" }));
            source.Up(1);
            Frame();
            Assert.That(Calls("SetFiring"), Is.EqualTo(new[] { "SetFiring True", "SetFiring True", "SetFiring False" }));
        }

        [Test]
        public void FireGrowsWhileHeldEasedInAndBackItsTouchAreaUnchanged()
        {
            // run_tests.gd _test_hud_close_up
            Vector2 fc = CenterOf("fire_r");
            float edge = (float)(TouchRadiusOf("fire_r") * 1.1);
            Down(0, fc);
            hud.PollTouches(Space);
            hud.Process(0.04f);
            float half = hud.FireScale();
            hud.Process(0.06f);
            float grown = hud.FireScale();
            bool touchHeld = hud.WidgetAt(fc + new Vector2(edge, 0f)) == "fire_r" && hud.WidgetAt(fc + new Vector2(0f, edge)) == "fire_r";
            source.Up(0);
            hud.PollTouches(Space);
            hud.Process(0.1f);
            Assert.That(half, Is.GreaterThan(1.02f).And.LessThan((float)HUD.FIRE_GROW - 0.02f));
            Assert.That(grown, Is.EqualTo((float)HUD.FIRE_GROW).Within(1e-5f));
            Assert.That(hud.FireScale(), Is.EqualTo(1f).Within(1e-5f));
            Assert.That(touchHeld && hud.WidgetAt(fc + new Vector2(edge, 0f)) == "fire_r", Is.True,
                "FIRE grows x1.22 while held, its touch area unchanged");
        }

        [Test]
        public void TheLeftFireButtonShowsAsItsSettingSays()
        {
            Vector2 at = CenterOf("fire_l");
            Assert.That(hud.WidgetAt(at), Is.Not.EqualTo("fire_l"), "a new install: only while aiming down a sight");
            player.AdsNow = true;
            Assert.That(hud.WidgetAt(at), Is.EqualTo("fire_l"));
            game.Settings["left_fire"] = 2L;
            Assert.That(hud.WidgetAt(at), Is.Not.EqualTo("fire_l"), "off");
            Assert.That(HUD.ButtonEnabled("fire_l", game), Is.False);
            game.Settings["left_fire"] = 0L;
            player.AdsNow = false;
            Assert.That(hud.WidgetAt(at), Is.EqualTo("fire_l"), "always");
        }

        // ------------------------------------------------------------------ an item in hand

        /// A wall or a grenade in hand brings no button of its own: RUN stays where it is, FIRE throws once, when it is let go, and a tap on
        /// the gun's panel puts the item back.
        [Test]
        public void AnItemInHandIsThrownWithFireAndPutBackAtTheGun()
        {
            GDict run = (GDict)hud.Layout["sprint"];
            foreach (string item in new[] { "grenade", "wall" })
            {
                player.ReadyItemNow = item;
                Assert.That(hud.WidgetAt(CenterOf("sprint")), Is.EqualTo("sprint"), item);
                Assert.That(hud.WidgetAt(CenterOf("sprint") + new Vector2((float)HudLayout.TouchRadius(run, Vs) * 1.6f, 0f)), Is.EqualTo(""), "nothing beside it");
                player.Log.Clear();
                Down(0, CenterOf("fire_r"));
                Frame();
                Frame();
                Assert.That(player.Log, Is.EqualTo(new[] { "SetFiring True" }));
                source.Up(0);
                Frame();
                Assert.That(player.Log, Is.EqualTo(new[] { "SetFiring True", "SetFiring False" }), "thrown once");

                player.ReadyItemNow = item;
                player.Log.Clear();
                GRect2 gun = HudLayout.WeaponMain((GDict)hud.Layout["weapons"], Vs);
                Down(1, new Vector2(gun.position.x + gun.size.x * 0.5f, gun.position.y + gun.size.y * 0.5f));
                Frame();
                source.Up(1);
                Frame();
                Assert.That(player.Log, Is.EqualTo(new[] { "PutAwayItem" }), "no reload with it");
                Assert.That(player.ReadyItemNow, Is.EqualTo(""));
            }
        }

        /// FIRE's left one held while the pause opens: every finger is let go, so it is drawn as before the press.
        [Test]
        public void EveryFingerLetGoTheLeftFireIsNotDrawnPressed()
        {
            hud.Game.Settings["left_fire"] = 0L;
            string Sign()
            {
                var ci = new RecordingCanvas();
                hud.DrawOn(ci);
                return string.Join("\n", ci.Calls.Where(c => c.Op == "draw_texture_rect" && (((Rect)c["rect"]).center - CenterOf("fire_l")).magnitude < 0.5f)
                    .Select(c => c.ToString()));
            }
            Frame();
            string idle = Sign();
            Assert.That(idle, Is.Not.Empty);
            Down(0, CenterOf("fire_l"));
            for (int i = 0; i < 30; i++)                    // (past the flash of the press itself)
                Frame();
            Assert.That(Sign(), Is.Not.EqualTo(idle), "held");
            hud.ReleaseAll();
            Frame();
            Assert.That(Sign(), Is.EqualTo(idle), "let go");
        }

        /// SCOPE goes while there is nothing to look through, the fists out or an item in hand, and is back in the same frame.
        [Test]
        public void ScopeGoesWithTheFistsOutAndWithAnItemInHand()
        {
            Vector2 at = CenterOf("scope");
            Assert.That(hud.WidgetAt(at), Is.EqualTo("scope"));
            player.ReadyItemNow = "wall";
            Assert.That(hud.WidgetAt(at), Is.EqualTo(""), "a wall in hand");
            player.ReadyItemNow = "";
            Assert.That(hud.WidgetAt(at), Is.EqualTo("scope"));
            player.CurrentNow = HudKit.FISTS;
            Assert.That(hud.WidgetAt(at), Is.EqualTo(""), "the fists");
        }

        // ------------------------------------------------------------------ the buttons

        [Test]
        public void EachButtonAsksThePlayerWhatHudGdAsks()
        {
            var expect = new (string id, string call)[]
            {
                ("scope", "ToggleAds"), ("jump", "DoJump"), ("crouch", "ToggleCrouch"), ("prone", "ToggleProne"),
                ("medkit", "UseMedkit"), ("wall", "UseShield"), ("grenade", "UseGrenade"), ("reload", "DoReload"),
                ("swap", "SelectWeapon 2"),
            };
            foreach (var (id, call) in expect)
            {
                player.Log.Clear();
                Assert.That(hud.WidgetAt(CenterOf(id)), Is.EqualTo(id), "a tap on " + id + " is " + id + "'s");
                Tap(CenterOf(id));
                Assert.That(player.Log, Is.EqualTo(new[] { call }), id);
            }
        }

        [Test]
        public void TheWeaponPanelReloadsTheGunInHandAndItsSlotsTakeTheirWeapon()
        {
            Tap(SlotCenter(0));
            Tap(SlotCenter(1));
            Tap(SlotCenter(2));
            Assert.That(player.Log, Is.EqualTo(new[] { "SelectWeapon 0", "SelectWeapon 2", "SelectWeapon 1" }),
                "the small slots in SWITCH's order: the gun, the sidearm, the fists");
            player.Log.Clear();
            GRect2 main = HudLayout.WeaponMain((GDict)hud.Layout["weapons"], Vs);
            var mc = new Vector2(main.position.x + main.size.x * 0.3f, main.position.y + main.size.y * 0.5f);
            Assert.That(hud.WidgetAt(mc), Is.EqualTo(HUD.WEAPONS_MAIN));
            Tap(mc);
            player.CurrentNow = 1;     // the fists in hand
            Tap(mc);
            Tap(CenterOf("reload"));
            Assert.That(player.Log, Is.EqualTo(new[] { "DoReload", "SelectWeapon 0" }),
                "the main slot reloads the gun in hand, takes the gun with the fists out; RELOAD with the fists: nothing");
        }

        [Test]
        public void SwitchChangesTheTwoGuns_NeverIntoTheFists()
        {
            Vector2 sw = CenterOf("swap");
            Tap(sw);                   // the gun -> the sidearm
            player.CurrentNow = 2;
            Tap(sw);                   // the sidearm -> the gun: twice in a fright is the gun again
            player.CurrentNow = 1;
            Tap(sw);                   // the fists (their own card) -> the gun
            Assert.That(Calls("SelectWeapon"), Is.EqualTo(new[] { "SelectWeapon 2", "SelectWeapon 0", "SelectWeapon 0" }));
        }

        [Test]
        public void SwitchPassesAnEmptyGunBy_AndTheFistsComeWhenBothAreEmpty()
        {
            var kit = new FakeKitControls();
            hud.Bind(kit, arena);
            string Next(int inHand, int gun, int gunsRest, int side, int sidesRest)
            {
                kit.CurrentNow = inHand;
                (kit.AmmoIn[HudKit.GUN], kit.ReserveIn[HudKit.GUN]) = (gun, gunsRest);
                (kit.AmmoIn[HudKit.SIDE], kit.ReserveIn[HudKit.SIDE]) = (side, sidesRest);
                kit.Log.Clear();
                Tap(CenterOf("swap"));
                return kit.Log.Single(l => l.StartsWith("SelectWeapon", System.StringComparison.Ordinal));
            }
            Assert.That(Next(HudKit.GUN, 0, 0, 17, 34), Is.EqualTo("SelectWeapon 2"), "the gun is empty: the sidearm");
            Assert.That(Next(HudKit.SIDE, 0, 0, 17, 34), Is.EqualTo("SelectWeapon 2"), "and it stays in hand, not the empty gun");
            Assert.That(Next(HudKit.SIDE, 0, 5, 17, 34), Is.EqualTo("SelectWeapon 0"), "rounds left to load");
            Assert.That(Next(HudKit.GUN, 30, 60, 0, 0), Is.EqualTo("SelectWeapon 0"), "the sidearm is empty: the gun stays");
            Assert.That(Next(HudKit.FISTS, 0, 0, 3, 0), Is.EqualTo("SelectWeapon 2"));
            Assert.That(Next(HudKit.GUN, 0, 0, 0, 0), Is.EqualTo("SelectWeapon 1"), "nothing left: the fists");
            Assert.That(Next(HudKit.SIDE, 0, 0, 0, 0), Is.EqualTo("SelectWeapon 1"));
            Assert.That(Next(HudKit.FISTS, 0, 0, 0, 0), Is.EqualTo("SelectWeapon 1"));
        }

        [Test]
        public void BeforeThePickSwitchStaysOnTheFists()
        {
            var kit = new FakeKitControls { Picking = true, CurrentNow = 1 };
            hud.Bind(kit, arena);
            Tap(CenterOf("swap"));
            Assert.That(kit.Log, Is.EqualTo(new[] { "SelectWeapon 1" }), "fighter.gd can_draw: only the fists before the pick");
            Assert.That(hud.WeaponPicking(), Is.EqualTo("picking"));
        }

        sealed class Body : IFighterView, IHudFighterView
        {
            public string DisplayName => "P1";
            public bool IsPlayer => true;
            public bool Alive => true;
            public float Hp => 40f;
            public int Team => 0;
            public string PlayerId => "";
            public Vector3 Position => Vector3.zero;
            public float DrawnYawGodot => 0f;
            public float HpMax => 50f;
            public bool Healing => true;
            public float HealLeft => 1.5f;
            public Vector3 HeadPosition => Vector3.up * 1.6f;
            public Vector3 ChestPosition => Vector3.up * 1.3f;
            public float AimYawGodot => 0f;
            public Vector3 Velocity => Vector3.zero;
        }

        /// Online the HUD is bound before the room has given the player a body: his full health and the medkit's seconds are his
        /// own once he has one.
        [Test]
        public void ABodyThatComesAfterTheHudIsHisOwn()
        {
            var controls = new FakeControls { FighterNow = null };
            hud.Bind(controls, arena);
            Assert.That(hud.Player.HpMax, Is.EqualTo(200f), "no body yet");
            Assert.That(hud.Player.HealLeft, Is.EqualTo(0f));
            controls.FighterNow = new Body();
            Assert.That(hud.Player.HpMax, Is.EqualTo(50f));
            Assert.That(hud.Player.HealLeft, Is.EqualTo(1.5f));
        }

        [Test]
        public void FreeLookTurnsTheCameraAloneWhileHeld()
        {
            game.Settings["freelook_button"] = true;
            Vector2 at = CenterOf("freelook");
            Down(0, at);
            Frame();
            Move(0, at + new Vector2(-4f, 3f));
            Frame();
            source.Up(0);
            Frame();
            Assert.That(player.Log, Is.EqualTo(new[] { "StartFreeLook", "AddFreeLook -4 3", "EndFreeLook" }));
            // A panel opens while the eye is held: the lift no longer comes, so the look goes back with the other fingers.
            Down(0, at);
            Frame();
            player.Log.Clear();
            hud.ReleaseAll();
            Assert.That(player.Log, Does.Contain("EndFreeLook").And.Contain("LookEnd"));
            source.Up(0);
            Frame();
            game.Settings["freelook_button"] = false;
            Assert.That(hud.WidgetAt(at), Is.Not.EqualTo("freelook"), "off in the settings: no button");
        }

        [Test]
        public void TheSprintButtonRunsForwardUntilItIsTappedAgain()
        {
            player.StanceNow = 1;      // crouched: SPRINT stands up first
            Tap(CenterOf("sprint"));
            Assert.That(hud.AutoSprint, Is.True);
            Assert.That(player.Log, Does.Contain("ToggleCrouch"));
            Frame();
            Assert.That(player.Move, Is.EqualTo(new Vector2(0f, 1f)), "runs forward on its own");
            Assert.That(player.Log[player.Log.Count - 1], Is.EqualTo("SetSprint True"));
            Tap(CenterOf("sprint"));
            Assert.That(hud.AutoSprint, Is.False);
            Assert.That(player.Move, Is.EqualTo(Vector2.zero));
            Assert.That(Calls("SetSprint False").Count, Is.EqualTo(1));
            game.Settings["run_mode"] = 1L;    // DRAG: no sprint button
            Assert.That(hud.WidgetAt(CenterOf("sprint")), Is.Not.EqualTo("sprint"));
        }

        [Test]
        public void TheGearLetsGoOfEveryFingerAndAsksForThePause()
        {
            int pauses = 0;
            hud.PausePressed += () => pauses++;
            Down(0, new Vector2(200f, 500f));
            Down(1, CenterOf("fire_r"));
            Frame();
            Move(0, new Vector2(200f, 440f));
            Frame();
            Tap(CenterOf("settings"), 2);
            Assert.That(pauses, Is.EqualTo(1));
            Assert.That(hud.StickHeld, Is.False);
            Assert.That(player.Move, Is.EqualTo(Vector2.zero));
            Assert.That(player.Log, Does.Contain("CancelInput"), "FIRE let go without a shot");
            player.Log.Clear();
            Move(1, CenterOf("fire_r") + new Vector2(20f, 0f));
            Move(0, new Vector2(200f, 400f));
            Frame();
            source.Up(0);
            source.Up(1);
            Frame();
            Assert.That(player.Log, Is.Empty, "the fingers held through it are nobody's now");
            Assert.That(hud.Router.ClaimCount, Is.EqualTo(0));
        }

        [Test]
        public void ChangeGunIsTheTargetDummysFullTouchTargetThatReopensThePick()
        {
            // run_tests.gd _test_hud_look, shots_hud.gd, anim_check.gd
            Assert.That(HUD.BUTTONS, Does.Contain("repick"));
            Assert.That(HUD.ButtonEnabled("repick", game), Is.False, "no part of a match's HUD");
            Vector2 rc = CenterOf("repick");
            Assert.That(hud.WidgetAt(rc), Is.Not.EqualTo("repick"), "not in a counted match");
            arena.PracticeNow = true;
            float edge = 56f * 0.5f - 1f;     // UI.TOUCH_MIN * 0.5 - 1
            Assert.That(hud.WidgetAt(rc), Is.EqualTo("repick"));
            foreach (var d in new[] { new Vector2(edge, 0f), new Vector2(-edge, 0f), new Vector2(0f, edge), new Vector2(0f, -edge) })
                Assert.That(hud.WidgetAt(rc + d), Is.EqualTo("repick"), "a full touch target");
            Assert.That(hud.WidgetAt(SlotCenter(1)), Is.EqualTo("weapons:1"));
            Down(5, CenterOf("fire_r"));
            Frame();
            Tap(rc);
            Assert.That(arena.Log, Is.EqualTo(new[] { "Repick" }));
            Assert.That(player.Log, Does.Contain("CancelInput"), "it lets go of everything first");
        }

        [Test]
        public void ATapOnProneGoesToProne()
        {
            // shots_hud.gd: on any screen width no other control takes it
            foreach (var w in new[] { 1280f, 1560f, 1760f })
            {
                hud.Size = new Vector2(w, 720f);
                GVec2 c = HudLayout.Center((GDict)hud.Layout["prone"], new GVec2(w, 720f));
                Assert.That(hud.WidgetAt(new Vector2(c.x, c.y)), Is.EqualTo("prone"), w + " x 720");
            }
        }

        [Test]
        public void ThePlayersSavedLayoutPlacesTheControls()
        {
            var saved = new GDict
            {
                ["_v"] = HudLayout.VERSION,
                ["jump"] = new GDict { ["x"] = 0.5, ["y"] = 0.5, ["s"] = 0.115, ["o"] = 0.85, ["a"] = "c" },
            };
            game.HudLayout = saved;
            hud.ReloadLayout();
            Assert.That(GV.Float(((GDict)hud.Layout["jump"])["x"]), Is.EqualTo(0.5));
            Tap(new Vector2(640f, 360f));
            Assert.That(player.Log, Is.EqualTo(new[] { "DoJump" }), "JUMP where the player put it");
        }

        [Test]
        public void ButtonDistanceIsInTheNearestButtonsTouchRadii()
        {
            Vector2 c = CenterOf("jump");
            Assert.That(hud.ButtonDistance(c), Is.EqualTo(0f).Within(1e-6f));
            float r = (float)TouchRadiusOf("jump");
            Assert.That(hud.ButtonDistance(c + new Vector2(0f, r * 0.5f)), Is.EqualTo(0.5f).Within(1e-3f));
            Assert.That(float.IsPositiveInfinity(hud.ButtonDistance(new Vector2(640f, 360f))), Is.True);
            hud.MatchOver = true;
            Assert.That(float.IsPositiveInfinity(hud.ButtonDistance(c)), Is.True, "the controls hidden");
        }

        // ------------------------------------------------------------------ when the HUD takes no control

        [Test]
        public void AHiddenUnboundOrEditingHudTakesNoFinger()
        {
            hud.Visible = false;
            Tap(CenterOf("jump"));
            hud.Visible = true;
            hud.EditorMode = true;
            Tap(CenterOf("jump"));
            hud.EditorMode = false;
            Assert.That(player.Log, Is.Empty);
            var unbound = HUD.Create(null, new ScriptedTouchSource(), false);
            try
            {
                Assert.That(unbound.Router.ClaimCount, Is.EqualTo(0));
                Assert.That(float.IsPositiveInfinity(unbound.ButtonDistance(CenterOf("jump"))), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(unbound.gameObject);
            }
            Tap(CenterOf("jump"));
            Assert.That(player.Log, Is.EqualTo(new[] { "DoJump" }));
        }

        [Test]
        public void AtTheMatchsEndATapIsTakenAndDoesNothing()
        {
            hud.MatchOver = true;
            Down(0, CenterOf("fire_r"));
            Frame();
            Assert.That(hud.Router.ClaimCount, Is.EqualTo(1));
            Assert.That(hud.Router.ClaimAt(0).Kind, Is.EqualTo(HUD.KIND_UI));
            source.Up(0);
            Frame();
            Assert.That(player.Log, Is.Empty);
            Assert.That(hud.ControlsShown(), Is.False);
        }

        [Test]
        public void ATapOnTheScoreBarOpensAndClosesTheScoreboard()
        {
            Rect sr = hud.ScoreRect();
            Assert.That(sr.width, Is.EqualTo(0.66f * 720f).Within(1e-3f));
            Tap(sr.center);
            Assert.That(hud.BoardOpen, Is.True);
            Tap(sr.center);
            Assert.That(hud.BoardOpen, Is.False);
            Assert.That(player.Log, Is.Empty);
        }

        /// <summary>SETTINGS > INFORMATION > Scoreboard HOLD: it stands while the score is held.</summary>
        [Test]
        public void WithHoldTheScoreboardStandsWhileTheScoreIsHeld()
        {
            game.Settings["scoreboard_hold"] = true;
            Down(0, hud.ScoreRect().center);
            Frame();
            Assert.That(hud.BoardOpen, Is.True, "a finger on the score");
            Frame();
            Assert.That(hud.BoardOpen, Is.True);
            source.Up(0);
            Frame();
            Assert.That(hud.BoardOpen, Is.False, "lifted");
            Tap(hud.ScoreRect().center);
            Assert.That(hud.BoardOpen, Is.False, "a tap leaves nothing open");
        }

        // ------------------------------------------------------------------ the player's members still to come

        [Test]
        public void ThePlayersMembersStillToComeAreLeftOutAndTheRestStillWorks()
        {
            player.NotYet = true;
            Tap(CenterOf("fire_r"));
            Tap(CenterOf("swap"));
            Tap(CenterOf("reload"));
            Assert.That(hud.Player.Lacks("SetFiring"), Is.True);
            Assert.That(hud.Player.Lacks("SelectWeapon"), Is.True);
            Down(0, new Vector2(200f, 500f));
            Frame();
            Move(0, new Vector2(200f, 440f));
            Frame();
            Assert.That(player.Move.y, Is.GreaterThan(0.5f), "the stick still walks");
            Tap(CenterOf("jump"), 1);
            Assert.That(player.Log, Does.Contain("DoJump"));
            var canvas = new RecordingCanvas();
            Assert.DoesNotThrow(() => hud.DrawOn(canvas));
            Assert.That(canvas.Calls.Count, Is.GreaterThan(40), "the controls and the weapon panel are drawn");
        }

        [Test]
        public void TheControlsAndTheWeaponPanelAreDrawn()
        {
            var kit = new FakeKitControls();
            hud.Bind(kit, arena);
            var canvas = new RecordingCanvas();
            hud.DrawOn(canvas);
            int textures = 0;
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_texture_rect")
                    textures++;
            // the gear, FIRE, SCOPE, JUMP, CROUCH, PRONE, SPRINT, the three items, RELOAD, SWITCH (a new install: no left
            // FIRE, no free look, no CHANGE GUN), the joystick's sprint cue only while held; the panel's gun and two tiles
            Assert.That(textures, Is.GreaterThanOrEqualTo(12));
            hud.EditorMode = true;
            canvas.Clear();
            hud.DrawOn(canvas);
            Assert.That(canvas.Calls, Is.Not.Empty, "the HUD editor's preview (hud.gd _draw_editor): the controls and their labels");
        }

        // ------------------------------------------------------------------ the rest of hud.gd's API the arena calls

        [Test]
        public void TheMagazinesTicksAreTheRoundsLeftLowInItsLastQuarter()
        {
            // (run_tests.gd _test_hud_close_up has one bar here, orange from half a magazine down)
            Assert.That(HUD.Ticks(30, 30), Is.EqualTo((30, 30, false)), "one for each round");
            Assert.That(HUD.Ticks(5, 5), Is.EqualTo((5, 5, false)));
            Assert.That(HUD.Ticks(8, 30), Is.EqualTo((30, 8, false)));
            Assert.That(HUD.Ticks(7, 30), Is.EqualTo((30, 7, true)), "the last quarter");
            Assert.That(HUD.Ticks(1, 5), Is.EqualTo((5, 1, true)));
            Assert.That(HUD.Ticks(0, 30), Is.EqualTo((30, 0, true)));
            Assert.That(HUD.Ticks(42, 42), Is.EqualTo((21, 21, false)), "over thirty: one for every two");
            Assert.That(HUD.Ticks(41, 42), Is.EqualTo((21, 21, false)));
            Assert.That(HUD.Ticks(1, 42), Is.EqualTo((21, 1, true)), "the last round has its tick");
            Assert.That(HUD.Ticks(100, 100), Is.EqualTo((50, 50, false)));
            Assert.That(HUD.Ticks(31, 30), Is.EqualTo((30, 30, false)), "never more than there are");
            Assert.That(HUD.Ticks(3, 0), Is.EqualTo((0, 0, false)), "no magazine");
        }

        [Test]
        public void TheWeaponPickEndsWithTheChoiceWhenItsTimeIsUp()
        {
            var picked = new List<string>();
            hud.OpenWeaponPick(new[] { "ar", "sg", "sniper" }, "sg", 1f, picked.Add, new Dictionary<string, int> { ["sniper"] = 1 });
            Assert.That(hud.PickOpen && hud.PickChoice == "sg", Is.True);
            hud.Process(0.5f);
            Assert.That(picked, Is.Empty);
            hud.Process(0.6f);
            Assert.That(picked, Is.EqualTo(new[] { "sg" }));
            hud.Process(1f);
            Assert.That(picked.Count, Is.EqualTo(1), "on_pick once");
            hud.OpenWeaponPick(new[] { "sniper", "ak" }, "sniper", 1f, picked.Add, new Dictionary<string, int> { ["sniper"] = 1 });
            Assert.That(hud.PickChoice, Is.EqualTo("ak"), "a gun on cooldown is not preselected");
            hud.CloseWeaponPick();
            hud.Process(2f);
            Assert.That(picked.Count, Is.EqualTo(1), "closed: no callback");
        }

        [Test]
        public void TheArenasWordsBreakAndResultAreKeptAsHudGdKeepsThem()
        {
            arena.PhaseNow = 0;
            hud.ShowCenter("FIGHT!", 1f);
            Assert.That(hud.Center.T, Is.EqualTo(0.0), "the prep draws its own block");
            arena.PhaseNow = 1;
            hud.ShowCenter("FIGHT!", 1f);
            Assert.That(hud.Center.Text, Is.EqualTo("FIGHT!"));
            hud.ShowRoundBanner(2, "DOCKS");
            Assert.That(hud.RoundBanner.T, Is.EqualTo(HUD.ROUND_BANNER_TIME));
            hud.SkipRoundBanner();
            Assert.That(hud.RoundBanner.T, Is.EqualTo(0.0));
            arena.PhaseNow = 3;
            hud.ShowBreak("VICTORY", 2, 1, 1, 4, "DOCKS");
            hud.MatchOver = true;
            Assert.That(hud.BreakStep(), Is.EqualTo("beat"));
            Assert.That(hud.BreakScore(true), Is.EqualTo(1), "the old score until the tick");
            Assert.That(hud.ControlsShown(), Is.True, "a player still standing keeps the controls in the break");
            hud.ShowResult("VICTORY", "3 - 1");
            Assert.That(hud.ResultTitle(), Is.EqualTo(""), "from BREAK_RESULT_AT on");
            hud.Process(2.6f);
            Assert.That(hud.ResultTitle(), Is.EqualTo("VICTORY"));
            Assert.That(hud.ResultWon() && !hud.ControlsShown(), Is.True);
            hud.KillBanner("BOT", true);
            Assert.That(hud.BannerKind(), Is.EqualTo("kill"));
            Assert.That(hud.Badge.Word, Is.EqualTo("HEADSHOT"));
            hud.OutBanner("BOT", "zone");
            Assert.That(hud.BannerKind(), Is.EqualTo("zone"));
            hud.FeedLines = 2;
            for (int i = 0; i < 3; i++)
                hud.AddKillFeed("A", "B" + i, "AR", "weapon_ar", false, true);
            Assert.That(hud.KillFeed.Count, Is.EqualTo(2));
            Assert.That(hud.KillFeed[0].Victim, Is.EqualTo("B2"), "newest first");
        }
    }
}
