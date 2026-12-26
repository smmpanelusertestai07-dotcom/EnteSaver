using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (hud lane): the hud lane's HUD (UI.Hud, hud.gd) in the Arena scene, made by ArenaEntry.NewHud with
    /// scripted fingers in place of the screen's and fonts of its own (the scene loads without the app, whose
    /// RegisterUi registers them). The entry binds it to the player and the arena instead of the
    /// temporary touch driver; its canvas draws the controls frame after frame (an exception logged fails the test);
    /// its controls drive the real player through the frame's input phase (hud.gd _input, then _process): CROUCH
    /// crouches, PRONE lies down, JUMP stands up from it on the next tick on the floor, the stick walks the player and
    /// the player stands still once it lifts.
    /// </summary>
    public class ArenaHudSceneTests
    {
        ArenaEntry entry;
        HUD hud;
        ScriptedTouchSource fingers;
        UiFonts fonts;

        [UnityTearDown]
        public IEnumerator Restore()
        {
            ArenaEntry.NewHud = ArenaEntry.MatchHud;
            // the arena and the HUD's canvas leave before the fonts they draw with
            if (entry != null)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("ArenaHudSceneTests"));
                yield return SceneManager.UnloadSceneAsync(entry.gameObject.scene);
            }
            fonts?.Dispose();
            fonts = null;
            entry = null;
            hud = null;
        }

        IEnumerator LoadTheArenaSceneWithTheHud()
        {
            fingers = new ScriptedTouchSource();
            fonts = new UiFonts();
            hud = null;
            ArenaEntry.NewHud = parent => hud = HUD.Create(parent, fingers, true, fonts);
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the TRAINING GROUND");
                yield return null;
            }
        }

        /// The screen pixel (y up, as a finger reports it) of a canvas point.
        static Vector2 ScreenAt(Vector2 canvas) => CanvasSpace.OfScreen(Screen.width, Screen.height).ToScreen(canvas);

        /// A widget's centre on the HUD's canvas, as hud.gd draws it.
        Vector2 CenterOf(string id)
        {
            GVec2 c = HudLayout.Center((GDict)hud.Layout[id], new GVec2(hud.Size.x, hud.Size.y));
            return new Vector2(c.x, c.y);
        }

        /// A finger goes down on the widget, a frame, it lifts, a frame.
        IEnumerator Tap(string id)
        {
            fingers.Down(0, ScreenAt(CenterOf(id)));
            yield return null;
            fingers.Up(0);
            yield return null;
        }

        /// The gun page of this player has the screen: the small map, which its edge would cut, is away until the page closes. Who waits
        /// for the other's pick keeps it.
        [UnityTest]
        public IEnumerator TheSmallMapIsAwayUnderTheGunPage()
        {
            yield return LoadTheArenaSceneWithTheHud();
            yield return null;
            bool Shown() => hud.Minimap.Element.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Visible;
            hud.CloseWeaponPick();
            yield return null;
            yield return null;
            Assert.That(Shown(), Is.True);
            hud.OpenWeaponPick(HudKit.PICKABLE, "ar", 10f, null);
            yield return null;
            yield return null;
            Assert.That(hud.Panels.PickRect().y, Is.LessThan(hud.Minimap.Element.layout.yMax), "the page's edge would cut it");
            Assert.That(Shown(), Is.False);
            hud.CloseWeaponPick();
            yield return null;
            yield return null;
            Assert.That(Shown(), Is.True, "back with the page's end");
            hud.WatchWeaponPick(HudKit.PICKABLE, 10f, "Rex");
            yield return null;
            yield return null;
            Assert.That(Shown(), Is.True, "the strip hides nothing");
        }

        [UnityTest]
        public IEnumerator TheHudBindsThePlayerAndItsControlsDriveIt()
        {
            yield return LoadTheArenaSceneWithTheHud();
            Assert.That(hud, Is.Not.Null, "the entry makes the HUD");
            Assert.That(hud.transform.parent, Is.SameAs(entry.transform), "under the entry");
            Assert.That(entry.Hud, Is.SameAs(hud));
            Assert.That(entry.Arena.Hud, Is.SameAs(hud));
            Assert.That(entry.Driver, Is.Null, "the HUD drives the player: no temporary touch driver");
            Assert.That(hud.Player, Is.Not.Null, "hud.bind(player, self)");
            Assert.That(hud.Size.x, Is.GreaterThanOrEqualTo(CanvasSpace.BASE_WIDTH - 0.01f), "the canvas: 1280 x 720 or wider");
            Assert.That(hud.Size.y, Is.GreaterThanOrEqualTo(CanvasSpace.BASE_HEIGHT - 0.01f));

            var player = entry.Arena.Player;
            float until = Time.realtimeSinceStartup + 10f;
            while (!player.Motion.OnFloor)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "the player lands at spawn A");
                yield return null;
            }
            for (int i = 0; i < 5; i++)
                yield return null;
            Assert.That(hud.ControlsShown(), Is.True, "the controls are shown in the prep");

            // the floating stick: a finger in the left 40 % below the top 34 % and below the guns' window, which is open in the
            // prep, pushed 60 px forward (inside the ring)
            var stick = new Vector2(hud.Size.x * 0.2f, Mathf.Max(hud.Size.y * 0.75f, hud.Panels.PickRect().yMax + 20f));
            fingers.Down(1, ScreenAt(stick));
            yield return null;
            Assert.That(hud.StickHeld, Is.True, "the stick holds the finger");
            fingers.Move(1, ScreenAt(stick + new Vector2(0f, -60f)));
            yield return null;
            Assert.That(player.MoveDir.y, Is.GreaterThan(0.5f), "forward");
            Assert.That(Mathf.Abs(player.MoveDir.x), Is.LessThan(1e-3f));
            Vector3 from = player.transform.position;
            float walk = Time.time + 0.5f;
            while (Time.time < walk)
                yield return null;
            Vector3 moved = player.transform.position - from;
            moved.y = 0f;
            Assert.That(moved.magnitude, Is.GreaterThan(0.1f), "the player walks while the stick is pushed");
            fingers.Up(1);
            yield return null;
            Assert.That(hud.StickHeld, Is.False);
            Assert.That(player.MoveDir, Is.EqualTo(Vector2.zero), "the stick let go stands still");

            // the page has the screen: the fight's buttons are there once the gun is chosen
            Assert.That(hud.Panels.PageOpen, Is.True, "this player picks for the first rounds");
            Assert.That(hud.WidgetAt(CenterOf("crouch")), Is.Empty);
            fingers.Down(0, ScreenAt(hud.Panels.SelectRect().center));
            yield return null;
            fingers.Up(0);
            yield return null;
            Assert.That(hud.Panels.PageOpen, Is.False, "SELECT");
            Assert.That(player.Stance, Is.EqualTo(0), "standing");
            yield return Tap("crouch");
            Assert.That(player.Stance, Is.EqualTo(1), "CROUCH crouches");
            yield return Tap("prone");
            Assert.That(player.Stance, Is.EqualTo(2), "PRONE lies down");
            yield return Tap("jump");
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(player.Stance, Is.EqualTo(0), "JUMP stands up from prone");
        }
    }
}
