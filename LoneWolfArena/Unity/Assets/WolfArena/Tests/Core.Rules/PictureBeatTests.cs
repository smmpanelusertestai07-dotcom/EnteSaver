// speed lane, tests only: what the picture's size can do about slow pictures (Core.Rules PictureBeat).
using System;
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class PictureBeatTests
    {
        /// <summary>The engine tells the main thread's time without its wait for the screen: the two add up to the whole picture.
        /// The wait is taken off only where a phone counts it inside, and the two together are longer than the picture.</summary>
        [TestCase(33.3, 19.5, 13.8, 19.5)]             // a phone held by its screen: 19.5 ms of work, then the wait
        [TestCase(125.0, 96.4, 28.3, 96.4)]            // a picture that took long
        [TestCase(33.3, 33.3, 13.8, 19.5)]             // a phone that counts the wait inside
        [TestCase(16.7, 16.6, 0.2, 16.6)]              // hardly any wait
        [TestCase(33.3, 9.0, 24.3, 9.0)]
        [TestCase(0.0, 12.1, 21.0, 12.1)]              // the whole is not told
        [TestCase(33.3, 5.0, 40.0, 5.0)]               // (more wait than work is never taken off)
        public void TheMainThreadsWorkIsWithoutItsWaitForTheScreen(double total, double main, double wait, double work) =>
            Assert.That(PictureBeat.MainWork(total, main, wait), Is.EqualTo(work).Within(1e-9));

        /// <summary>The fastest beat the least size can hold, then the biggest size that holds it. `hz` is the screen's rate, `asked` the
        /// frame rate setting's; the chip's time is that of the full size, sizes go down to 0.6.</summary>
        // MEDIUM on a screen of 60 Hz, a quick processor
        [TestCase(1, 60, 60, 10.0, 14.0, 60, 1.00)]
        [TestCase(1, 60, 60, 10.0, 17.0, 60, 0.85)]
        [TestCase(1, 60, 60, 10.0, 20.0, 60, 0.70)]
        [TestCase(1, 60, 60, 10.0, 22.0, 60, 0.60)]
        [TestCase(1, 60, 60, 10.0, 27.0, 30, 1.00)]    // 60 is out of reach: no reason to blur the 30
        [TestCase(1, 60, 60, 10.0, 36.0, 30, 0.80)]
        [TestCase(1, 60, 60, 10.0, 43.0, 30, 0.60)]
        [TestCase(1, 60, 60, 10.0, 48.0, 20, 0.90)]
        // the processor alone needs two refreshes: the chip has as long
        [TestCase(1, 60, 60, 24.0, 14.0, 30, 1.00)]
        [TestCase(1, 60, 60, 24.0, 27.0, 30, 1.00)]
        [TestCase(1, 60, 60, 24.0, 39.0, 30, 0.70)]
        [TestCase(1, 60, 60, 16.1, 14.0, 30, 1.00)]    // (nothing to spare is too much)
        // 90 Hz: 60 asked for are 45
        [TestCase(1, 90, 60, 10.0, 20.0, 45, 1.00)]
        [TestCase(1, 90, 60, 10.0, 27.0, 45, 0.65)]
        [TestCase(1, 90, 90, 9.0, 9.5, 90, 1.00)]
        [TestCase(1, 90, 90, 9.0, 14.0, 90, 0.65)]
        [TestCase(1, 90, 90, 12.0, 14.0, 45, 1.00)]
        // 120 Hz: 120, 60, 40, 30
        [TestCase(1, 120, 60, 10.0, 14.0, 60, 1.00)]
        [TestCase(1, 120, 120, 7.0, 7.0, 120, 1.00)]
        [TestCase(1, 120, 120, 7.0, 11.5, 60, 1.00)]
        [TestCase(1, 120, 60, 10.0, 27.0, 40, 0.80)]
        // 30 asked for
        [TestCase(1, 60, 30, 10.0, 14.0, 30, 1.00)]
        [TestCase(1, 60, 30, 10.0, 36.0, 30, 0.80)]
        // the other levels: a smaller 3D picture saves more on HIGH and less on LOW
        [TestCase(2, 60, 60, 10.0, 20.0, 60, 0.75)]
        [TestCase(2, 60, 60, 10.0, 36.0, 30, 0.80)]
        [TestCase(2, 60, 60, 10.0, 48.0, 30, 0.60)]
        [TestCase(3, 60, 60, 10.0, 27.0, 60, 0.60)]
        [TestCase(0, 60, 60, 10.0, 20.0, 60, 0.60)]
        [TestCase(0, 60, 60, 10.0, 22.0, 30, 1.00)]
        public void ThePlanIsTheFastestBeatInReachAtTheBiggestSizeThatHoldsIt(int level, int hz, int asked, double main, double chip, int shown,
            double size)
        {
            double tick = 1000.0 / hz;
            (int beats, double s) = PictureBeat.Plan(tick, 1000.0 / Math.Min(hz, asked), main, chip, 1.0, 0.6, PictureBeat.Stays(level));
            Assert.That(hz / beats, Is.EqualTo(shown), "pictures a second");
            Assert.That(s, Is.EqualTo(size).Within(1e-9));
        }

        /// <summary>Asked again at the smaller size, with what the chip needs there, the plan is the same: nothing moves up and down.</summary>
        [Test]
        public void ThePlanStaysWhenItIsCarriedOut()
        {
            for (int level = 0; level < 4; level++)
                foreach (double hz in new[] { 60.0, 90.0, 120.0 })
                    for (double chip = 5.0; chip < 90.0; chip += 0.5)
                    {
                        double tick = 1000.0 / hz, stays = PictureBeat.Stays(level);
                        (int beats, double size) = PictureBeat.Plan(tick, 1000.0 / 60.0, 10.0, chip, 1.0, 0.6, stays);
                        double there = PictureBeat.ChipAt(chip, 1.0, size, stays);
                        Assert.That(PictureBeat.Plan(tick, 1000.0 / 60.0, 10.0, there, size, 0.6, stays), Is.EqualTo((beats, size)),
                            "level " + level + ", " + hz + " Hz, chip " + chip);
                        Assert.That(there, Is.LessThanOrEqualTo(beats * tick * PictureBeat.CHIP_ROOM + 1e-6));
                    }
        }

        /// <summary>A beat that was tried and did not come is left out; and a level that may not get much smaller (the least lines of a
        /// picture) ends there.</summary>
        [Test]
        public void ABeatThatDidNotComeIsLeftOutAndNoSizeIsUnderTheLeast()
        {
            const double t60 = 1000.0 / 60.0;
            Assert.That(PictureBeat.Plan(t60, t60, 10.0, 20.0, 1.0, 0.6, 0.5, 2), Is.EqualTo((2, 1.0)));
            Assert.That(PictureBeat.Plan(t60, t60, 10.0, 17.0, 1.0, 0.85, 0.5), Is.EqualTo((1, 0.85)));
            Assert.That(PictureBeat.Plan(t60, t60, 10.0, 20.0, 1.0, 0.85, 0.5), Is.EqualTo((2, 1.0)), "0.85 does not reach 60: 30 at full size");
            Assert.That(PictureBeat.Plan(t60, t60, 10.0, 200.0, 1.0, 1.0, 0.5), Is.EqualTo((14, 1.0)), "a level that cannot get smaller");
        }

        [TestCase(16.67, 60, 1)]
        [TestCase(17.4, 60, 1)]                        // a twentieth of them late
        [TestCase(17.6, 60, 2)]
        [TestCase(33.3, 60, 2)]
        [TestCase(36.0, 60, 3)]
        [TestCase(22.2, 90, 2)]
        [TestCase(25.0, 120, 3)]
        public void PicturesTakeWholeRefreshesOfTheScreen(double average, int hz, int beats) =>
            Assert.That(PictureBeat.Shown(average, 1000.0 / hz), Is.EqualTo(beats));
    }
}
