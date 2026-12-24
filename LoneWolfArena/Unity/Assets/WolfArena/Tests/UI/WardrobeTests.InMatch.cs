// WARDROBE's line "IN A MATCH" in the info strip, this game's own: what the others see of a look's light, with an eye that shows
// it: he turns round once in a darker hall.
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Character;

namespace WolfArena.UI.Tests
{
    public partial class WardrobeTests
    {
        static bool Seen(VisualElement e) => e != null && e.style.display != DisplayStyle.None;

        [Test]
        public void ALookWithALightInAMatchSaysWhatTheOthersSeeOfIt()
        {
            var (_, w) = Open();
            var row = w.Layer.Q<UiButton>("InMatchEye");
            Assert.That(row, Is.Not.Null);
            Assert.That(Seen(row), Is.False, "ROOKIE: nothing to say, no line");
            Item(w, "Bundle_wolf").EmitPressed();
            Assert.That(Seen(row), Is.True);
            Assert.That(row.Q<Label>("InMatchLine").text, Is.EqualTo(WardrobeRules.InMatch("wolf")));
            Assert.That(row.CustomMinimumSize.y, Is.GreaterThanOrEqualTo(36f), "a thumb finds it");
            Item(w, "Bundle_blaze").EmitPressed();
            Assert.That(Seen(row), Is.False);
            Item(w, "Bundle_wolf").EmitPressed();
            w.ShowKind("lobby");
            Assert.That(Seen(row), Is.False, "a pose has none");
            w.ShowKind("outfit");
            Assert.That(Seen(row), Is.True, "the shown outfit's again");
        }

        [Test]
        public void EveryLookWithALightOfItsOwnHasItsLineAndNoOtherLookHasOne()
        {
            var (_, w) = Open();
            var row = w.Layer.Q<UiButton>("InMatchEye");
            int lines = 0;
            foreach (LookInfo look in Looks.All)
            {
                Item(w, "Bundle_" + look.Id).EmitPressed();
                Assert.That(Seen(row), Is.EqualTo(look.InMatch.Length != 0), look.Id);
                Assert.That(WardrobeRules.InMatch(look.Id), Is.EqualTo(look.InMatch), look.Id);
                if (look.InMatch.Length == 0)
                    continue;
                lines++;
                Assert.That(row.Q<Label>("InMatchLine").text, Is.EqualTo(look.InMatch), look.Id);
            }
            Assert.That(lines, Is.GreaterThanOrEqualTo(5), "NIGHT ALPHA and the four people of the flooded town");
            Assert.That(WardrobeRules.InMatch(null), Is.Empty);
            Assert.That(WardrobeRules.InMatch("no such look"), Is.Empty);
        }

        [Test]
        public void TheEyeTurnsHimRoundInADarkerHallAndATouchEndsIt()
        {
            var (view, w) = Open();
            Item(w, "Bundle_wolf").EmitPressed();
            Frames(w, 1.5);
            stage.Calls.Clear();
            w.Touched();                                            // (the finger that comes down on the eye)
            var row = w.Layer.Q<UiButton>("InMatchEye");
            row.EmitPressed();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "inmatch:on" }));
            Assert.That(Frames(w, 5.9), Is.Empty, "he does nothing of his own meanwhile, nor in the 3 s after it");
            Assert.That(Frames(w, 0.2).Length, Is.EqualTo(1), "then his small acts again");
            Assert.That(stage.Calls, Is.EqualTo(new[] { "inmatch:on" }), "the stage ends it by itself");
            // a touch meanwhile
            w.Touched();
            row.EmitPressed();
            stage.Calls.Clear();
            Frames(w, 1.0);
            Assert.That(new HeroDrag().Down(view, 1, At(0.8f, 0.4f), VIEW), Is.True);
            Assert.That(stage.Calls, Is.EqualTo(new[] { "inmatch:off" }));
            w.Touched();
            Assert.That(stage.Calls, Is.EqualTo(new[] { "inmatch:off" }), "once");
            // the way back while it is on
            row.EmitPressed();
            stage.Calls.Clear();
            w.Leave();
            Assert.That(stage.Calls[0], Is.EqualTo("inmatch:off"));
            Assert.That(stage.Calls, Has.Member("camera:main"));
        }
    }
}
