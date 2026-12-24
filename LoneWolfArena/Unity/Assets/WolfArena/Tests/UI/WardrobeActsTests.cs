// What the fighter does by himself in WARDROBE > OUTFIT (WardrobeActs), second by second: this game's own rule.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;

namespace WolfArena.UI.Tests
{
    public class WardrobeActsTests
    {
        const double FRAME = 1.0 / 60.0;

        /// <summary>`seconds` of frames: what he was told and when ("1.2 look", "2.4 stand").</summary>
        static List<string> Told(WardrobeActs acts, double seconds, double frame = FRAME)
        {
            var told = new List<string>();
            for (int i = 1; i * frame <= seconds + 1e-9; i++)
            {
                WardrobeActs.Cue cue = acts.Step(frame);
                if (cue != WardrobeActs.Cue.None)
                    told.Add((i * frame).ToString("0.0", CultureInfo.InvariantCulture) + " " + (cue == WardrobeActs.Cue.Look ? "look" : "stand"));
            }
            return told;
        }

        [TestCase(1.0 / 60.0)]
        [TestCase(1.0 / 30.0)]
        [TestCase(1.0 / 15.0)]
        public void AnOutfitJustPutOnIsShown(double frame)
        {
            var acts = new WardrobeActs();
            acts.Show();
            Assert.That(Told(acts, 2.5, frame), Is.EqualTo(new[] { "1.2 look", "2.4 stand" }), "he stands in it, looks at himself, stands again");
        }

        [Test]
        public void AnotherOutfitBeginsTheShowAnewAndATouchEndsIt()
        {
            var acts = new WardrobeActs();
            acts.Show();
            Assert.That(Told(acts, 1.0), Is.Empty);
            acts.Show();
            Assert.That(Told(acts, 1.1), Is.Empty, "from its start");
            Assert.That(acts.Touch(), Is.False, "he stands: nothing to cut");
            Assert.That(Told(acts, 2.5), Is.Empty, "a touch: no look any more");
            acts.Show();
            Assert.That(Told(acts, 1.5), Is.EqualTo(new[] { "1.2 look" }));
            Assert.That(acts.Busy, Is.True);
            Assert.That(acts.Touch(), Is.True, "his look is cut");
            Assert.That(acts.Busy, Is.False);
            Assert.That(acts.Touch(), Is.False, "once");
            Assert.That(Told(acts, 2.5), Is.Empty);
        }
    }
}
