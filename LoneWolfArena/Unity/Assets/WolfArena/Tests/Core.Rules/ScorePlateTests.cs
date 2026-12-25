// The score plate's rules (Core.Rules ScorePlate): the word under the clock, its red, each side's men, the last man, the match point.
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    public sealed class ScorePlateTests
    {
        [TestCase(0, 1, "stationary", "PREPARE")]
        [TestCase(1, 1, "stationary", "RUN IN")]
        [TestCase(1, 2, "shrinking", "FLOOD RISING")]
        [TestCase(1, 2, "closed", "FLOOD FULL")]
        [TestCase(1, 2, "stationary", "TIME LEFT")]          // (a room without the flood)
        [TestCase(3, 2, "shrinking", "FIRST TO 5")]
        [TestCase(2, 2, "closed", "FIRST TO 5")]
        public void TheWordSaysWhatTheClockCounts(int phase, int stage, string zone, string word)
        {
            Assert.That(ScorePlate.Word(phase, stage, zone, 5), Is.EqualTo(word));
            Assert.That(ScorePlate.Word(phase, stage, zone, 5), Is.SameAs(ScorePlate.Word(phase, stage, zone, 5)), "made once");
        }

        [Test]
        public void TheClockIsRedOnlyWhenItIsUrgent()
        {
            Assert.That(ScorePlate.Red(0, 5.0) && ScorePlate.Red(0, 0.4), "the last five seconds before a round");
            Assert.That(ScorePlate.Red(0, 5.1) || ScorePlate.Red(0, 15.0), Is.False, "the gun is still being picked");
            Assert.That(ScorePlate.Red(0, 0.0), Is.False, "an online match waits for its players");
            Assert.That(ScorePlate.Red(1, 10.0) && ScorePlate.Red(1, 0.0), "the last ten seconds of a stage");
            Assert.That(ScorePlate.Red(1, 10.1), Is.False);
            Assert.That(ScorePlate.Red(3, 2.0) || ScorePlate.Red(2, 2.0), Is.False, "a break has time, and what is over too");
        }

        [Test]
        public void WhoStandsComesFirstThenWhoIsDownThenWhoIsOut()
        {
            var men = new SidePieces();
            men.Take(2, 1, 4, 0.016);
            Assert.That(new[] { men.Of(0), men.Of(1), men.Of(2), men.Of(3) }, Is.EqualTo(new[] { SidePieces.UP, SidePieces.UP, SidePieces.DOWN, SidePieces.OUT }));
            Assert.That(men.Lit(2) || men.Lit(3), Is.False, "the first look at a side is no fall");
        }

        [Test]
        public void APieceThatFallsIsLitForAMomentAndOneThatRisesIsNot()
        {
            var men = new SidePieces();
            men.Take(4, 0, 4, 0.0);
            men.Take(3, 1, 4, 0.016);
            Assert.That(men.Lit(3) && !men.Lit(2), "the fourth man went down");
            double lit = 0.0;
            while (men.Lit(3) && lit < 1.0)
            {
                men.Take(3, 1, 4, 0.01);
                lit += 0.01;
            }
            Assert.That(lit, Is.EqualTo(SidePieces.FLASH_S).Within(0.021));
            men.Take(4, 0, 4, 0.016);
            Assert.That(men.Lit(3), Is.False, "helped up");
            men.Take(3, 1, 4, 0.016);
            men.Take(3, 0, 4, 0.016);
            Assert.That(men.Lit(3), "out");
            men.Take(4, 0, 4, 0.016);
            Assert.That(men.Lit(3), Is.False, "the next round");
            men.Take(1, 0, 2, 0.016);
            Assert.That(men.Lit(1), Is.False, "another room's side");
        }

        [Test]
        public void TheLastManIsNamedOnceARoundForEachSide()
        {
            var last = new LastMan();
            Assert.That(last.Look(1, true, 4, 4, 4, 4), Is.EqualTo(LastMan.Say.Nothing));
            Assert.That(last.Look(1, true, 1, 4, 3, 4), Is.EqualTo(LastMan.Say.Alone));
            Assert.That(last.Look(1, true, 1, 4, 3, 4), Is.EqualTo(LastMan.Say.Nothing), "said");
            Assert.That(last.Look(1, true, 2, 4, 3, 4), Is.EqualTo(LastMan.Say.Nothing));
            Assert.That(last.Look(1, true, 1, 4, 2, 4), Is.EqualTo(LastMan.Say.Nothing), "once a round");
            Assert.That(last.Look(1, true, 1, 4, 1, 4), Is.EqualTo(LastMan.Say.OneLeft), "their last man");
            Assert.That(last.Look(2, false, 1, 4, 1, 4), Is.EqualTo(LastMan.Say.Nothing), "no fight yet");
            Assert.That(last.Look(2, true, 1, 2, 2, 2), Is.EqualTo(LastMan.Say.Alone), "the next round");
            Assert.That(new LastMan().Look(1, true, 1, 1, 1, 1), Is.EqualTo(LastMan.Say.Nothing), "one against one is no such moment");
            Assert.That(new LastMan().Look(1, true, 0, 4, 1, 4), Is.EqualTo(LastMan.Say.Nothing), "nobody of ours stands");
            Assert.That(ScorePlate.AgainstText(3), Is.EqualTo("1 AGAINST 3"));
        }

        [TestCase(4, 2, 5, ScorePlate.Point.Ours)]
        [TestCase(1, 4, 5, ScorePlate.Point.Theirs)]
        [TestCase(4, 4, 5, ScorePlate.Point.Both)]
        [TestCase(3, 3, 5, ScorePlate.Point.None)]
        [TestCase(5, 4, 5, ScorePlate.Point.Theirs)]
        [TestCase(0, 0, 1, ScorePlate.Point.None)]           // (a match of one round)
        public void TheMatchPointBelongsToWhoNeedsOneRound(int ours, int theirs, int goal, ScorePlate.Point whose)
        {
            Assert.That(ScorePlate.MatchPoint(ours, theirs, goal), Is.EqualTo(whose));
        }
    }
}
