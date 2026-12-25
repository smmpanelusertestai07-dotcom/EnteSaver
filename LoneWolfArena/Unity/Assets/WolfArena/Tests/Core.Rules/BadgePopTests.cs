// The badge of the player's own kill (Core.Rules BadgePop).
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class BadgePopTests
    {
        [TestCase(0.0, 1.7)]
        [TestCase(0.09, 1.175)]
        [TestCase(0.18, 1.0)]
        [TestCase(0.22, 1.06)]
        [TestCase(0.26, 1.0)]
        [TestCase(1.5, 1.0)]
        public void ItDropsOntoItsPlaceGivesOnceAndStandsStill(double age, double scale) =>
            Assert.That(BadgePop.Scale(age), Is.EqualTo(scale).Within(1e-9));

        [Test]
        public void ItIsWholeAfterATenthOfASecondAndFadesAtItsEnd()
        {
            Assert.That(BadgePop.Alpha(0.0, 1.6), Is.EqualTo(0.0));
            Assert.That(BadgePop.Alpha(0.05, 1.55), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(BadgePop.Alpha(0.10, 1.5), Is.EqualTo(1.0));
            Assert.That(BadgePop.Alpha(1.425, 0.175), Is.EqualTo(0.5).Within(1e-9));
        }
    }
}
