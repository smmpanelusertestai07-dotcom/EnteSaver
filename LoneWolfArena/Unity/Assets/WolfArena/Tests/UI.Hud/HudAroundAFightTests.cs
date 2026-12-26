// EditMode tests of the match's HUD on canvases that are painted only when their drawing changed (hud lane), away from the
// running fight (that one: HudRedrawTests): the game left for another app and back, a control dragged in the layout editor, a
// HUD bound a second time, every button there is under a finger. Each of them once painted the whole HUD by itself, because
// every picture did.
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public sealed class HudAroundAFightTests
    {
        UiFonts fonts;

        [OneTimeSetUp]
        public void MakeFonts() => fonts = new UiFonts();

        [OneTimeTearDown]
        public void FreeFonts() => fonts.Dispose();

        /// A frame of the HUD, `seconds` after the one before: the names of the canvases it has painted again.
        static string[] Painted(HUD hud, float seconds = 0f)
        {
            hud.Process(seconds);
            return HudRedrawTests.PaintWhatIsDue(hud).Select(c => c.name).ToArray();
        }

        [Test]
        public void BackFromAnotherAppEverythingIsPaintedOnceAndNothingWhenTheGameIsLeft()
        {
            // (Unity calls it by this name: true as the game goes to the background, false as it comes back)
            MethodInfo pause = typeof(HUD).GetMethod("OnApplicationPause", BindingFlags.Instance | BindingFlags.NonPublic);
            using (var fight = new HudFight(fonts, true, 1))
            {
                HUD hud = fight.Sides[0].Hud;
                Painted(hud);
                List<Canvas2D> all = HudRedrawTests.Canvases(hud);
                Assert.That(Painted(hud), Is.Empty, "nothing changed");
                pause.Invoke(hud, new object[] { true });
                Assert.That(all.Any(c => c.RepaintDue), Is.False, "left");
                pause.Invoke(hud, new object[] { false });
                Assert.That(all.All(c => c.RepaintDue), Is.True, "back");
                Assert.That(Painted(hud), Is.EqualTo(all.Select(c => c.name)));
                Assert.That(Painted(hud), Is.Empty);
            }
        }

        [Test]
        public void AControlDraggedInTheLayoutEditorMovesInTheSamePicture()
        {
            using (var fight = new HudFight(fonts, true, 1))
            {
                HUD hud = fight.Sides[0].Hud;
                hud.EditorMode = true;
                Painted(hud);
                Assert.That(Painted(hud), Is.Empty, "nothing changed");
                var fire = (GDict)hud.Layout["fire_r"];
                for (int i = 1; i <= 3; i++)
                {
                    fire["x"] = GV.Float(fire["x"]) - 0.01;         // (the editor writes into the layout itself)
                    Assert.That(Painted(hud), Is.EqualTo(new[] { "Hud" }), "it moves");
                }
                hud.SelectedId = "jump";
                Assert.That(Painted(hud), Is.EqualTo(new[] { "Hud" }), "another one is chosen");
                Assert.That(Painted(hud), Is.Empty);
            }
        }

        [Test]
        public void EveryButtonIsPaintedAsAFingerPressesItAndAsItFadesAgain()
        {
            using (var fight = new HudFight(fonts, false, 1))
            {
                FightSide s = fight.Sides[0];
                while (fight.Picture < 460)                     // (after 15.3 s: nobody moves, no finger is down)
                    fight.Next();
                s.Game.Settings["left_fire"] = 0L;              // (always there, not only while aiming)
                s.Game.Settings["freelook_button"] = true;      // (off until the player turns it on)
                s.Arena.PracticeNow = true;                     // (CHANGE GUN is there at the target dummy only)
                Painted(s.Hud);
                Assert.That(Painted(s.Hud), Is.Empty, "nothing changed");
                foreach (string id in HUD.BUTTONS)
                {
                    GVec2 at = HudLayout.Center((GDict)s.Hud.Layout[id], new GVec2(s.Hud.Size.x, s.Hud.Size.y));
                    s.Fingers.Down(3, fight.Space.ToScreen(new Vector2(at.x, at.y)));
                    s.Hud.PollTouches(fight.Space);
                    Assert.That(Painted(s.Hud, 0.05f), Does.Contain("Hud " + id), id + ": pressed (it lights up; FIRE grows)");
                    s.Fingers.Up(3);
                    s.Hud.PollTouches(fight.Space);
                    Assert.That(Painted(s.Hud, 1f), Does.Contain("Hud " + id), id + ": let go");
                }
            }
        }

        /// What each canvas of the HUD draws now, in their order.
        static string[] Drawn(HUD hud) => HudRedrawTests.Canvases(hud).Select(c =>
        {
            var rec = new RecordingCanvas(c.Metrics) { Size = hud.Size };
            c.DrawTo(rec);
            return c.name + ": " + string.Join("; ", rec.Calls);
        }).ToArray();

        [Test]
        public void BoundAgainItDrawsEverythingOnceAndNothingOfBeforeIsLeft([Values(false, true)] bool squad)
        {
            using (var fight = new HudFight(fonts, squad, 1))
            {
                FightSide s = fight.Sides[0];
                Painted(s.Hud);
                List<Canvas2D> before = HudRedrawTests.Canvases(s.Hud);
                string[] drawn = Drawn(s.Hud);
                s.Hud.Bind(s.Player, s.Arena);
                string[] painted = Painted(s.Hud);
                Assert.That(Drawn(s.Hud), Is.EqualTo(drawn), "the same canvases in the same order");
                Assert.That(painted, Is.EqualTo(HudRedrawTests.Canvases(s.Hud).Except(before).Select(c => c.name)), "the new layers: the rest shows the same");
                Assert.That(painted, Is.Not.Empty);
                Assert.That(Painted(s.Hud), Is.Empty);
            }
        }
    }
}
