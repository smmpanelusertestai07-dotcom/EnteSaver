using NUnit.Framework;

namespace WolfArena.Core.Rules.Tests
{
    public class LevelFramesTests
    {
        [TestCase(0, -1)]
        [TestCase(1, -1)]
        [TestCase(2, 0)]
        [TestCase(4, 0)]
        [TestCase(5, 1)]
        [TestCase(10, 2)]
        [TestCase(19, 3)]
        [TestCase(20, 4)]
        [TestCase(49, 6)]
        [TestCase(50, 7)]
        [TestCase(999, 7)]
        [TestCase(-3, -1)]
        public void ALevelShowsTheHighestFrameItHas(long level, int frame) => Assert.That(LevelFrames.Of(level), Is.EqualTo(frame));

        [Test]
        public void EveryFrameHasItsNameAndItsPlaceOnTheSheet()
        {
            Assert.That(LevelFrames.NAMES.Count, Is.EqualTo(LevelFrames.LEVELS.Count));
            Assert.That(LevelFrames.COLUMNS * LevelFrames.ROWS, Is.EqualTo(LevelFrames.LEVELS.Count));
            Assert.That(LevelFrames.NAMES, Is.Unique);
            for (int i = 1; i < LevelFrames.LEVELS.Count; i++)
                Assert.That(LevelFrames.LEVELS[i], Is.GreaterThan(LevelFrames.LEVELS[i - 1]));
        }

        [TestCase(0, 0)]
        [TestCase(1, 0)]
        [TestCase(2, 1)]
        [TestCase(4, 1)]
        [TestCase(5, 2)]
        [TestCase(49, 7)]
        [TestCase(50, -1)]
        [TestCase(99, -1)]
        public void TheNextFrameIsTheFirstAboveTheLevel(long level, int frame) => Assert.That(LevelFrames.Next(level), Is.EqualTo(frame));

        [TestCase(1, 2, "ROPE")]
        [TestCase(2, 3, "")]
        [TestCase(4, 5, "TIN")]
        [TestCase(4, 11, "BRASS")]
        [TestCase(50, 51, "")]
        [TestCase(5, 5, "")]
        public void ANewLevelNamesTheFrameItBrings(long before, long after, string name) =>
            Assert.That(LevelFrames.New(before, after), Is.EqualTo(name));
    }
}
