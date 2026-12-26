// The small map's window (Core.Rules MapWindow).
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class MapWindowTests
    {
        [TestCase(55.0, 57.75)]
        [TestCase(76.0, 79.8)]
        [TestCase(80.0, 120.0)]
        [TestCase(400.0, 120.0)]
        public void AHallIsShownWholeABiggerMapThroughAWindow(double longest, double metres) =>
            Assert.That(MapWindow.Rest(longest), Is.EqualTo(metres).Within(1e-9));

        [Test]
        public void TheWindowOpensWhileTheFloodsEdgeIsOutOfSight()
        {
            var w = new MapWindow();
            w.Step(400.0, -1.0, 0.016);
            Assert.That(w.View, Is.EqualTo(120.0), "no flood");
            w.Step(400.0, 200.0, 0.2);
            Assert.That(w.View, Is.EqualTo(140.0).Within(1e-9), "half way");
            w.Step(400.0, 200.0, 0.3);
            Assert.That(w.View, Is.EqualTo(160.0));
            w.Step(400.0, 58.0, 1.0);
            Assert.That(w.View, Is.EqualTo(160.0), "just inside: it does not go to and fro");
            w.Step(400.0, 40.0, 1.0);
            Assert.That(w.View, Is.EqualTo(120.0));
            w.Step(55.0, 40.0, 0.01);
            Assert.That(w.View, Is.EqualTo(57.75).Within(1e-9), "a hall at once");
        }

        [Test]
        public void WhoIsOutsideStandsOnTheEdgeInHisDirection()
        {
            double x = 100.0, y = 60.0;
            Assert.That(MapWindow.Clamp(ref x, ref y, 200.0, 10.0), Is.False);
            Assert.That((x, y), Is.EqualTo((100.0, 60.0)));
            (x, y) = (500.0, 100.0);
            Assert.That(MapWindow.Clamp(ref x, ref y, 200.0, 10.0), Is.True);
            Assert.That((x, y), Is.EqualTo((190.0, 100.0)));
            (x, y) = (-300.0, -100.0);
            Assert.That(MapWindow.Clamp(ref x, ref y, 200.0, 10.0), Is.True);
            Assert.That(x, Is.EqualTo(10.0).Within(1e-9));
            Assert.That(y, Is.EqualTo(55.0).Within(1e-9));
        }

        [TestCase(1, 1, "stationary", 20.0, false)]
        [TestCase(1, 1, "stationary", 10.0, true)]
        [TestCase(1, 2, "shrinking", 40.0, true)]
        [TestCase(1, 2, "closed", 0.0, false)]
        [TestCase(1, 2, "stationary", 0.0, false)]      // (a room without the flood)
        [TestCase(0, 1, "stationary", 5.0, false)]
        [TestCase(3, 2, "shrinking", 40.0, false)]
        public void TheLastDryPlaceIsShownFromTenSecondsBeforeTheWaterMoves(int phase, int stage, string zone, double next, bool shown) =>
            Assert.That(MapWindow.GoalShown(phase, stage, zone, next), Is.EqualTo(shown));
    }
}
