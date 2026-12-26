// Small lane: which bot a player meets in his first matches (Core.Rules/BotLadder.cs, BotRules.FIRST).
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class BotLadderTests
    {
        const long EASY = 0, NORMAL = 1, HARD = 2;

        [Test]
        public void ANewPlayerClimbsFromTheFirstBotOverEasyToHisSetting()
        {
            long rounds = 0;
            for (int won = 0; won < 3; won++)
            {
                Assert.That(BotLadder.First(NORMAL, rounds, 0), Is.True, won + " rounds won: the first bot");
                Assert.That(BotLadder.Level(NORMAL, rounds, 0), Is.EqualTo(EASY), "the pages and the results call it EASY");
                rounds = BotLadder.Won(rounds);
            }
            Assert.That(rounds, Is.EqualTo(BotLadder.FIRST_ROUNDS));
            Assert.That(BotLadder.First(NORMAL, rounds, 0), Is.False, "three rounds won: the first bot steps aside");
            Assert.That(BotLadder.Level(NORMAL, rounds, 0), Is.EqualTo(EASY), "for EASY");
            Assert.That(BotLadder.Won(rounds), Is.EqualTo(rounds), "it counts no further");
            Assert.That(BotLadder.Level(NORMAL, rounds, 1), Is.EqualTo(NORMAL), "the first match won: his setting");
            Assert.That(BotLadder.First(NORMAL, 0, 1), Is.False, "who has won a match never meets the first bot");
        }

        [Test]
        public void ALevelThePlayerPickedAlwaysCounts()
        {
            foreach (long level in new[] { EASY, NORMAL, HARD })
            {
                Assert.That(BotLadder.Level(level, BotLadder.PICKED, 0), Is.EqualTo(level));
                Assert.That(BotLadder.First(level, BotLadder.PICKED, 0), Is.False);
            }
            Assert.That(BotLadder.Won(BotLadder.PICKED), Is.EqualTo(BotLadder.PICKED), "and stays picked");
            // a setting that is not the one everybody starts with was picked by him, whatever the counter says
            Assert.That(BotLadder.Level(HARD, 0, 0), Is.EqualTo(HARD));
            Assert.That(BotLadder.First(EASY, 0, 0), Is.False);
        }

        [Test]
        public void ACounterFromASaveIsHeldInItsRange()
        {
            Assert.That(BotLadder.Clean(-3), Is.EqualTo(0));
            Assert.That(BotLadder.Clean(long.MaxValue), Is.EqualTo(BotLadder.PICKED));
            Assert.That(BotLadder.Won(-3), Is.EqualTo(1));
            Assert.That(BotLadder.Level(9, 0, 5), Is.EqualTo(HARD), "a setting past HARD is HARD");
        }

        [Test]
        public void TheFirstBotIsWeakerThanEasyInEveryNumber()
        {
            var lowerIsHarder = new[] { "reaction", "error", "pause" };
            BotLevel easy = BotRules.Level(EASY), first = BotRules.FIRST;
            var stronger = new List<string>();
            foreach (string k in BotLevel.KEYS)
            {
                double f = Convert.ToDouble(first.Get(k)), e = Convert.ToDouble(easy.Get(k));
                if ((Array.IndexOf(lowerIsHarder, k) >= 0 ? e - f : f - e) > 0.0)
                    stronger.Add(k);
            }
            Assert.That(stronger, Is.Empty, "no number of the first bot is stronger than EASY's");
            Assert.That(first.Reaction > easy.Reaction && first.Error > easy.Error && first.Pause > easy.Pause
                && first.BurstMax < easy.BurstMax && first.Turn < easy.Turn && first.Strafe < easy.Strafe
                && first.Hear < easy.Hear, Is.True, "and these are weaker");
            Assert.That(first.Head == 0.0 && first.Shield == 0.0 && first.Crouch == 0.0 && first.Jump == 0.0
                && first.Grenade == 0.0, Is.True, "no head shots, no wall, no tricks, no grenade");
        }

        [Test]
        public void OnlyAnEasyBotCanBeTheFirst()
        {
            Assert.That(BotRules.Level(EASY, true), Is.SameAs(BotRules.FIRST));
            Assert.That(BotRules.Level(EASY, false), Is.SameAs(BotRules.DIFF[0]));
            Assert.That(BotRules.Level(NORMAL, true), Is.SameAs(BotRules.DIFF[1]));
            Assert.That(BotRules.Level(HARD, true), Is.SameAs(BotRules.DIFF[2]));
        }

        [Test]
        public void EasyIsEasy()
        {
            // An assault rifle's EASY bot takes about 12 s to bring a moving man down at 8 m (NORMAL about 6, HARD 3).
            BotLevel easy = BotRules.Level(EASY);
            Assert.That(easy.Reaction, Is.EqualTo(1.0));
            Assert.That(easy.Error, Is.EqualTo(11.0));
            Assert.That(easy.BurstMin == 2 && easy.BurstMax == 4, Is.True, "two to four shots at a time");
            Assert.That(easy.Pause, Is.EqualTo(1.0));
        }
    }
}
