// What a match on MONSOON BAY is worth: the place, the men put out and the damage; nothing for a minute not stayed; and no more a
// minute than a match in the hall.
using NUnit.Framework;
using WolfArena.Core.Rules.Bay;

namespace WolfArena.Core.Rules.Bay.Tests
{
    public class BayXpTests
    {
        [TestCase(1, 0, 0.0, 420.0, 40 + 114 + 120)]
        [TestCase(2, 0, 0.0, 420.0, 40 + 108)]
        [TestCase(4, 2, 300.0, 200.0, 40 + 96 + 60 + 75)]
        [TestCase(20, 0, 0.0, 12.0, 0)]
        [TestCase(20, 1, 180.0, 59.0, 30 + 45)]
        [TestCase(1, 19, 9000.0, 480.0, 40 + 114 + 120 + 270 + 250)]
        public void APlaceTheMenAndTheDamage(int place, int kills, double damage, double seconds, int xp) =>
            Assert.AreEqual(xp, BayXp.Of(place, BayTown.MEN, kills, damage, seconds));

        [Test]
        public void NoNumberLeavesItsRoom()
        {
            Assert.AreEqual(0, BayXp.Of(99, 20, -3, -10.0, 0.0));
            Assert.AreEqual(40 + 114 + 120, BayXp.Of(0, 20, 0, double.NaN, 60.0));
            Assert.AreEqual(40, BayXp.Of(1, 1, 0, 0.0, 60.0), "alone nobody is first");
        }

        // a hall match won 5 to 2 with five men, 1,100 of damage and five headshots: 600 in about 7 minutes; a win here with six men and
        // 1,200 of damage takes about 7 and a half, the eighth place with two men about 5
        [Test]
        public void AMinuteHereGivesAboutWhatAMinuteInTheHallGives()
        {
            double hall = (40 + 120 + 5 * 30 + 250 + 5 * 8) / 7.0;
            Assert.LessOrEqual(BayXp.Of(1, 20, 6, 1200.0, 450.0) / 7.5, 1.2 * hall);
            Assert.LessOrEqual(BayXp.Of(8, 20, 2, 400.0, 300.0) / 5.0, 1.2 * hall);
            Assert.GreaterOrEqual(BayXp.Of(8, 20, 2, 400.0, 300.0) / 5.0, 0.5 * hall);
        }
    }
}
