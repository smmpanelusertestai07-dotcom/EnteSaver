// speed lane, tests only: when a match that is too slow for its graphics level takes it down, and how far (Core.Rules SlowPictures).
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class SlowPicturesTests
    {
        const double T60 = 1.0 / 60.0, T30 = 1.0 / 30.0;

        // A break of the round as a phone at 60 pictures a second plays it: when the line comes and when the level goes down (s
        // into the break; -1: not at all).
        static (double say, double lower) Break(SlowPictures slow, double length = RoundRules.BREAK_S)
        {
            double say = -1.0, lower = -1.0;
            for (int i = 1; i * T60 <= length; i++)
            {
                switch (slow.InTheBreak(i * T60))
                {
                    case SlowPictures.Act.Say:
                        Assert.That(say, Is.EqualTo(-1.0), "said once");
                        say = i * T60;
                        break;
                    case SlowPictures.Act.Lower:
                        Assert.That(lower, Is.EqualTo(-1.0), "one step");
                        lower = i * T60;
                        break;
                }
            }
            return (say, lower);
        }

        static SlowPictures After(double slowSeconds)
        {
            var slow = new SlowPictures();
            for (double t = 0.0; t < slowSeconds - 1e-9; t += 2.0)          // (PerfGovernor's window)
                slow.Fought(2.0, true);
            return slow;
        }

        /// <summary>An even 30 pictures a second are enough for a level: what a screen of 60 Hz shows where the phone does not reach
        /// 60. LOW has nothing under it.</summary>
        [TestCase(3, 1.0 / 25.0, T60, true)]
        [TestCase(2, 1.0 / 30.0, T60, false)]          // the player picked HIGH and it runs at 30 of 60: his to keep
        [TestCase(2, 1.0 / 28.0, T60, true)]           // (some of them late)
        [TestCase(2, 1.0 / 40.0, T60, false)]
        [TestCase(1, 1.0 / 30.0, T60, false)]
        [TestCase(1, 1.0 / 20.0, T60, true)]           // every third
        [TestCase(1, 1.0 / 45.0, 1.0 / 90.0, false)]
        [TestCase(1, 1.0 / 60.0, 1.0 / 120.0, false)]
        [TestCase(1, 1.0 / 30.0, T30, false)]          // 30 asked for, 30 shown
        [TestCase(1, 1.0 / 25.0, T30, true)]
        [TestCase(0, 1.0 / 10.0, T60, false)]
        public void PicturesAreTooSlowUnderWhatTheLevelIsWorth(int level, double average, double target, bool tooSlow) =>
            Assert.That(SlowPictures.TooSlow(level, average, target), Is.EqualTo(tooSlow));

        /// <summary>A processor that alone needs too long for a picture is no fault of the level: it works as long at every level.
        /// Where both are late, or the driver does not tell, the level goes down as ever.</summary>
        [TestCase(45.0, 20.0, T60, true)]
        [TestCase(45.0, 41.0, T60, false)]             // both are late
        [TestCase(45.0, 45.0, T60, false)]             // the longer one is the graphics chip's own
        [TestCase(15.0, 8.0, T60, false)]              // neither is: something else holds the pictures
        [TestCase(30.0, 12.0, T30, false)]
        [TestCase(36.0, 12.0, T30, true)]
        [TestCase(45.0, 0.0, T60, false)]
        [TestCase(0.0, 0.0, T60, false)]
        public void AProcessorThatIsTheSlowPartIsNoFaultOfTheLevel(double busyMs, double chipMs, double target, bool processor) =>
            Assert.That(SlowPictures.TheProcessorIsSlow(busyMs, chipMs, target), Is.EqualTo(processor));

        /// <summary>Down to the next level that draws less on this phone, and at once to what the phone can hold.</summary>
        [TestCase(3, 3, 1080, true, 2)]                // a strong phone: HIGH, without the big shadow
        [TestCase(3, 3, 720, true, 2)]
        [TestCase(3, 2, 1080, false, 2)]               // a middle chip: HIGH draws 900 lines of the 1080
        [TestCase(3, 2, 720, false, 1)]                // ... but EXTREME's own picture on a screen of 720
        [TestCase(3, 1, 720, false, 1)]                // sold with 4 GB
        [TestCase(3, 1, 1080, false, 1)]
        [TestCase(2, 1, 720, false, 1)]
        [TestCase(2, 0, 1080, false, 0)]               // a weak chip
        [TestCase(1, 1, 720, false, 0)]
        [TestCase(1, 3, 1080, true, 0)]
        [TestCase(0, 0, 720, false, 0)]                // nothing under LOW
        public void ALevelGoesDownToTheNextThatDrawsLessAndThatThePhoneCanHold(int level, int most, int shortSide, bool big, int under) =>
            Assert.That(SlowPictures.Under(level, most, shortSide, big), Is.EqualTo(under));

        [Test]
        public void TenSlowSecondsOfAFightSayItAndTakeTheLevelDownInTheBreak()
        {
            Assert.That(Break(After(8.0)), Is.EqualTo((-1.0, -1.0)), "8 s: not yet");
            (double say, double lower) = Break(After(10.0));
            Assert.That(say, Is.EqualTo(0.2).Within(T60 + 1e-9), "the line comes right after the round is decided");
            Assert.That(SlowPictures.SAY_S, Is.GreaterThanOrEqualTo(2.0), "time to read its two lines");
            Assert.That(lower, Is.EqualTo(2.6).Within(T60 + 1e-9), "the level goes behind the dark screen with the scores");
            Assert.That(say + SlowPictures.SAY_S, Is.LessThanOrEqualTo(RoundRules.BREAK_SCORE_AT + T60 + 1e-9), "the line is gone by then");
            Assert.That(lower, Is.LessThan(RoundRules.BREAK_BAND_AT), "well before the next round");
        }

        [Test]
        public void AFightThatRunsWellAgainForgetsItsSlowSeconds()
        {
            SlowPictures slow = After(10.0);
            for (int i = 0; i < 90; i++)
                slow.Fought(T60, false);                 // 1.5 s well
            Assert.That(Break(slow), Is.EqualTo((-1.0, -1.0)));
            slow.Fought(2.0, true);
            Assert.That(Break(slow).lower, Is.GreaterThan(0.0), "slow again");
            slow = After(4.0);
            for (int i = 0; i < 60 * 60; i++)
                slow.Fought(T60, false);
            slow.Fought(2.0, true);
            Assert.That(Break(slow), Is.EqualTo((-1.0, -1.0)), "a good minute is no credit either way");
        }

        /// <summary>Against the target dummy there is no break: the step is made while the pause menu is open, once, and only after ten
        /// slow seconds.</summary>
        [Test]
        public void APauseTakesTheLevelDownWhereThereIsNoBreak()
        {
            Assert.That(After(8.0).WhilePaused(), Is.False, "8 s: not yet");
            SlowPictures slow = After(10.0);
            Assert.That(slow.WhilePaused(), Is.True);
            slow.AnotherLevel();
            for (int i = 0; i < 20; i++)
                slow.Fought(2.0, true);
            Assert.That(slow.WhilePaused(), Is.False, "once a match");
            Assert.That(Break(slow), Is.EqualTo((-1.0, -1.0)));
        }

        [Test]
        public void OneStepAMatchHoweverSlowItStays()
        {
            SlowPictures slow = After(40.0);
            Assert.That(Break(slow).lower, Is.GreaterThan(0.0));
            slow.AnotherLevel();                          // (the match sets its new level)
            for (int round = 0; round < 3; round++)
            {
                for (int i = 0; i < 20; i++)
                    slow.Fought(2.0, true);
                Assert.That(Break(slow), Is.EqualTo((-1.0, -1.0)), "round " + round);
                Assert.That(slow.BeforeTheRound(), Is.EqualTo(SlowPictures.Act.Nothing));
            }
        }

        /// <summary>A break that ends early (the other phone starts the round): what was said is done before the round, and what was
        /// not said waits for the next break.</summary>
        [Test]
        public void ABreakCutShortKeepsWordAndStep()
        {
            SlowPictures slow = After(10.0);
            Assert.That(Break(slow, SlowPictures.SAY_AT * 0.5), Is.EqualTo((-1.0, -1.0)));
            Assert.That(slow.BeforeTheRound(), Is.EqualTo(SlowPictures.Act.Nothing), "nothing was said");
            Assert.That(Break(slow, 2.0), Is.EqualTo((SlowPictures.SAY_AT, -1.0)).Using<(double, double)>(
                (a, b) => System.Math.Abs(a.Item1 - b.Item1) < T60 + 1e-9 && a.Item2 == b.Item2 ? 0 : 1));
            Assert.That(slow.BeforeTheRound(), Is.EqualTo(SlowPictures.Act.Lower));
            Assert.That(slow.BeforeTheRound(), Is.EqualTo(SlowPictures.Act.Nothing), "once");
        }

        [Test]
        public void ALevelPickedMeanwhileIsCountedAnew()
        {
            SlowPictures slow = After(10.0);
            slow.AnotherLevel();
            Assert.That(Break(slow), Is.EqualTo((-1.0, -1.0)), "the slow seconds were another level's");
            for (int i = 0; i < 5; i++)
                slow.Fought(2.0, true);
            Assert.That(slow.InTheBreak(1.0), Is.EqualTo(SlowPictures.Act.Say));
            slow.AnotherLevel();                          // picked in the pause menu, right after the line
            Assert.That(slow.InTheBreak(SlowPictures.LOWER_AT), Is.EqualTo(SlowPictures.Act.Nothing));
        }
    }
}
