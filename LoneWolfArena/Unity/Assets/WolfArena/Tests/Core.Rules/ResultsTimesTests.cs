// When what comes in on the page after a match (ResultsTimes): one thing after the other, soft at its end, over in about a second; a
// number that counts up says the right one at its end and changes no more than twenty times a second.
using NUnit.Framework;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class ResultsTimesTests
    {
        [Test]
        public void OneThingAfterTheOtherAndAllOfItInASecond()
        {
            Assert.That(ResultsTimes.TITLE_AT, Is.LessThan(ResultsTimes.MEDAL_AT));
            Assert.That(ResultsTimes.MEDAL_AT, Is.LessThan(ResultsTimes.NUMBERS_AT));
            Assert.That(ResultsTimes.TITLE_AT + ResultsTimes.TITLE_S, Is.LessThan(ResultsTimes.NUMBERS_AT), "the title stands when the numbers come");
            Assert.That(ResultsTimes.LIGHT_AT + ResultsTimes.LIGHT_S, Is.LessThan(ResultsTimes.END));
            Assert.That(ResultsTimes.MEDAL_AT + ResultsTimes.MEDAL_S, Is.LessThan(ResultsTimes.END));
            Assert.That(ResultsTimes.END, Is.LessThan(1.1));
        }

        [Test]
        public void AMoveIsQuickAtFirstAndSoftAtItsEnd()
        {
            Assert.That(ResultsTimes.Out(0.0, 0.1, 0.2), Is.EqualTo(0f));
            Assert.That(ResultsTimes.Out(0.1, 0.1, 0.2), Is.EqualTo(0f));
            Assert.That(ResultsTimes.Out(0.2, 0.1, 0.2), Is.EqualTo(0.875f).Within(0.001f), "half its time: most of its way");
            Assert.That(ResultsTimes.Out(0.3, 0.1, 0.2), Is.EqualTo(1f));
            Assert.That(ResultsTimes.Out(9.0, 0.1, 0.2), Is.EqualTo(1f));
            float last = 0f, way = 1f;
            for (double t = 0.12; t < 0.3; t += 0.02)
            {
                float now = ResultsTimes.Out(t, 0.1, 0.2);
                Assert.That(now, Is.GreaterThan(last));
                Assert.That(now - last, Is.LessThan(way), "slower and slower");
                way = now - last;
                last = now;
            }
        }

        [TestCase(0L)]
        [TestCase(7L)]
        [TestCase(412L)]
        [TestCase(25000L)]
        public void ANumberCountsUpAndEndsAtTheRightOne(long whole)
        {
            Assert.That(ResultsTimes.Counted(whole, 0.0), Is.EqualTo(0L));
            Assert.That(ResultsTimes.Counted(whole, ResultsTimes.NUMBERS_AT), Is.EqualTo(0L));
            long last = 0L;
            int changes = 0;
            for (double t = 0.0; t <= ResultsTimes.END + 0.05; t += 1.0 / 120.0)
            {
                long now = ResultsTimes.Counted(whole, t);
                Assert.That(now, Is.InRange(last, whole), "never back and never too much");
                if (now != last)
                    changes++;
                last = now;
            }
            Assert.That(last, Is.EqualTo(whole));
            Assert.That(changes, Is.LessThanOrEqualTo((int)(ResultsTimes.COUNT_S * ResultsTimes.CHANGES)));
            Assert.That(ResultsTimes.Counted(whole, 60.0), Is.EqualTo(whole));
        }

        [TestCase("412", 0, 3, 412L)]
        [TestCase("+250 XP", 1, 4, 250L)]
        [TestCase("LV 7 OF 9", 3, 4, 7L)]
        public void ALabelsNumberIsTheOneItSays(string text, int from, int to, long number)
        {
            Assert.That(ResultsTimes.NumberIn(text, out int a, out int b, out long n), Is.True);
            Assert.That((a, b, n), Is.EqualTo((from, to, number)));
        }

        [TestCase("")]
        [TestCase("+0 XP")]
        [TestCase("DRAW")]
        [TestCase("99999999999999999999")]
        public void ALabelWithoutANumberAboveZeroDoesNotCount(string text) =>
            Assert.That(ResultsTimes.NumberIn(text, out _, out _, out _), Is.False);
    }
}
