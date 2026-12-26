// EditMode tests of what the big map's match shows in the HUD's own blocks: hands with nothing in them are NO GUN and no pick that
// is waited for, a tile without a gun is "--" and no number, and the helmet and the vest are the ones he wears.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class BayHandsTests
    {
        sealed class HalfEm : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }

        HUD hud;
        FakeKitControls hands;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            hud = HUD.Create(null, new ScriptedTouchSource(), false);
            hud.Size = new Vector2(1280f, 720f);
            hud.ReloadLayout();
            hands = new FakeKitControls { Kit = new[] { "fists", "fists", "fists" }, AmmoIn = new[] { -1, -1, -1 }, ReserveIn = new[] { -1, -1, -1 }, CurrentNow = 1, Picking = true };
            hud.Bind(hands, new FakeArena());
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(hud.gameObject);

        List<CanvasCall> Drawn()
        {
            var canvas = new RecordingCanvas(new HalfEm());
            hud.DrawOn(canvas);
            return canvas.Calls;
        }

        // what is written in the guns' panel
        List<string> Panel(List<CanvasCall> calls)
        {
            GRect2 b = HudLayout.HitRect("weapons", (GDict)HudLayout.DEFAULTS["weapons"], new GVec2(1280f, 720f));
            var panel = new Rect(b.position.x - 4f, b.position.y - 4f, b.size.x + 8f, b.size.y + 8f);
            return calls.Where(c => c.Op == "draw_string" && panel.Contains((Vector2)c["pos"])).Select(c => (string)c["text"]).ToList();
        }

        static Color Sign(List<CanvasCall> calls, string icon) =>
            (Color)calls.Find(c => c.Op == "draw_texture_rect" && c["texture"] is Texture t && t != null && t.name == icon)["modulate"];

        [Test]
        public void EmptyHandsAreNoGunAndNoPickThatIsWaitedFor()
        {
            hud.Wears = piece => 0;
            List<CanvasCall> calls = Drawn();
            List<string> panel = Panel(calls);
            Assert.That(panel, Has.Member("NO GUN"), string.Join(" | ", panel));
            Assert.That(panel.Exists(t => t.StartsWith("Picking")), Is.False, "nobody picks here");
            Assert.That(panel.Count(t => t == "--"), Is.EqualTo(3), "no rounds, and two hands for guns, both empty: " + string.Join(" | ", panel));
            Assert.That(Sign(calls, "v_helmet").a, Is.LessThan(0.5f), "no helmet: only its shadow");
            Assert.That(Sign(calls, "v_vest").a, Is.LessThan(0.5f), "no vest");
        }

        [Test]
        public void OneGunLeavesTheOtherTileEmptyAndTheVestIsTheOneHeWears()
        {
            hands.Kit = new[] { "ar", "fists", "fists" };
            hands.AmmoIn = new[] { 30, -1, -1 };
            hands.ReserveIn = new[] { 60, -1, -1 };
            hands.CurrentNow = 0;
            hands.Picking = false;
            hud.Wears = piece => piece == 1 ? 2 : 0;
            List<CanvasCall> calls = Drawn();
            List<string> panel = Panel(calls);
            Assert.That(panel.Count(t => t == "--"), Is.EqualTo(1), string.Join(" | ", panel));
            Assert.That(panel.Exists(t => t.StartsWith("-") && t != "--"), Is.False, "rounds of a hand without a gun: " + string.Join(" | ", panel));
            Assert.That(Sign(calls, "v_vest"), Is.EqualTo(UiKit.TEXT));
            Assert.That(Sign(calls, "v_helmet").a, Is.LessThan(0.5f));
        }

        [Test]
        public void InTheHallNothingOfItIsSeen()
        {
            List<CanvasCall> calls = Drawn();
            Assert.That(Panel(calls).Exists(t => t == "NO GUN"), Is.False, "the hall's gun is picked");
            Assert.That(Sign(calls, "v_helmet"), Is.EqualTo(UiKit.TEXT), "everybody has the whole armour there");
            Assert.That(Sign(calls, "v_vest"), Is.EqualTo(UiKit.TEXT));
        }
    }
}
