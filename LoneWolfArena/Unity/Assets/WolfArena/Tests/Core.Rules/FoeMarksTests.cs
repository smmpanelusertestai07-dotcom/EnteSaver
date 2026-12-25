// The team's marks on enemies (Core.Rules FoeMarks).
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class FoeMarksTests
    {
        [TestCase(10.0, 10.4)]
        [TestCase(10.4, 10.0)]
        public void MarkAndPhraseWithinASecondAreAnEnemysMark(double mark, double phrase)
        {
            var m = new FoeMarks();
            for (double t = 9.0; t < 12.0; t += 0.1)
            {
                if (t >= mark && t < mark + 0.1)
                    m.Stands("a", 3.0, 0.0, 4.0, mark);
                if (t >= phrase && t < phrase + 0.1)
                    m.Said("a", phrase);
            }
            Assert.That(m.Solid("a", mark + 5.0), Is.EqualTo(1.0).Within(1e-9));
            Assert.That(m.Solid("a", mark + 6.5), Is.EqualTo(0.5).Within(1e-9));
            Assert.That(m.Solid("a", mark + 8.0), Is.EqualTo(0.0).Within(1e-9));
            Assert.That(m.Solid("a", mark + 12.0), Is.EqualTo(0.0));
        }

        [Test]
        public void OneWithoutTheOtherStaysWhatItWas()
        {
            var m = new FoeMarks();
            m.Stands("a", 3.0, 0.0, 4.0, 10.0);
            Assert.That(m.Solid("a", 10.0), Is.EqualTo(-1.0), "the phrase was lost: the mark of a place");
            m.Said("b", 10.0);
            Assert.That(m.Solid("a", 10.1), Is.EqualTo(-1.0), "another player's phrase");
            m.Said("a", 11.5);
            m.Stands("a", 3.0, 0.0, 4.0, 11.5);
            Assert.That(m.Solid("a", 11.5), Is.EqualTo(-1.0), "said later about something else");
        }

        [Test]
        public void ItStaysAnEnemysUntilHisNextMark()
        {
            var m = new FoeMarks();
            m.Said("a", 10.0);
            m.Stands("a", 3.0, 0.0, 4.0, 10.2);
            m.Said("a", 13.0);
            m.Stands("a", 3.0, 0.0, 4.0, 13.0);
            Assert.That(m.Solid("a", 13.0), Is.EqualTo(1.0), "said again");
            m.Stands("a", 9.0, 0.0, 4.0, 16.0);
            Assert.That(m.Solid("a", 16.0), Is.EqualTo(-1.0), "a new mark, of a place");
        }

        /// Who marks one that lies still a second time marks the same place, a little higher (HudNet.MarkFoe): that is a new mark.
        [Test]
        public void OneWhoHasNotMovedIsMarkedAgain()
        {
            var m = new FoeMarks();
            m.Stands("a", 3.0, 0.0, 4.0, 10.0);
            m.Said("a", 10.0);
            Assert.That(m.Solid("a", 19.0), Is.EqualTo(0.0), "long gone");
            m.Said("a", 19.0);
            Assert.That(m.Solid("a", 19.0), Is.EqualTo(0.0), "the phrase alone brings no old mark back");
            m.Stands("a", 3.0, 0.02, 4.0, 19.2);
            Assert.That(m.Solid("a", 19.2), Is.EqualTo(1.0));
        }
    }
}
