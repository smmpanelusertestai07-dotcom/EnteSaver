// speed lane, tests only: what a phone can hold by its memory and its graphics chip (Core.Rules PhoneHolds).
using NUnit.Framework;
using WolfArena.Core.Rules;

namespace WolfArena.Core.Rules.Tests
{
    [Category("Golden")]
    public sealed class PhoneHoldsTests
    {
        [TestCase(5632, 1, true)]
        [TestCase(11500, 1, true)]
        [TestCase(5631, 1, false)]                     // memory just short of it
        [TestCase(3700, 1, false)]                     // a strong chip in a phone sold with 4 GB
        [TestCase(11500, 0, false)]                    // memory to spare, but a middle chip (or one not known)
        [TestCase(11500, -1, false)]
        [TestCase(0, 1, false)]                        // the phone does not say how much it has
        public void TheBigShadowNeedsBothMemoryAndAStrongChip(int memoryMb, int chip, bool holds) =>
            Assert.That(PhoneHolds.BigShadow(memoryMb, chip), Is.EqualTo(holds));

        [TestCase(2800, 1, 0)]                         // sold with 3 GB: LOW, whatever the chip
        [TestCase(3071, 0, 0)]
        [TestCase(3500, 0, 1)]                         // sold with 4 GB: MEDIUM at most
        [TestCase(3900, 1, 1)]
        [TestCase(4300, 1, 1)]
        [TestCase(3900, -1, 0)]                        // a weak chip: LOW, whatever the memory
        [TestCase(7400, -1, 0)]
        [TestCase(5600, 0, 2)]                         // sold with 6 GB: HIGH
        [TestCase(11500, 0, 2)]
        [TestCase(5600, 1, 2)]
        [TestCase(5632, 1, 3)]                         // memory to spare and a strong chip: EXTREME
        [TestCase(0, 0, 2)]                            // not known: no limit but EXTREME's
        [TestCase(0, 1, 2)]
        [TestCase(0, -1, 0)]
        public void TheHighestLevelAPhoneHolds(int memoryMb, int chip, int level) =>
            Assert.That(PhoneHolds.Most(memoryMb, chip), Is.EqualTo(level));

        /// Which level is drawn for each of the four picked, and with how many samples a pixel, by the highest one the phone holds.
        [TestCase(0, new[] { 0, 1, 2, 2 }, new[] { 1, 1, 1, 1 })]
        [TestCase(1, new[] { 0, 1, 2, 2 }, new[] { 1, 1, 1, 1 })]          // sold with 4 GB: HIGH without its smooth edges
        [TestCase(2, new[] { 0, 1, 2, 2 }, new[] { 1, 1, 2, 2 })]          // HIGH is held: whole; EXTREME is drawn as HIGH
        [TestCase(3, new[] { 0, 1, 2, 3 }, new[] { 1, 1, 2, 2 })]
        public void WhatIsDrawnForALevel(int most, int[] draws, int[] samples)
        {
            for (int level = 0; level < 4; level++)
                Assert.That((PhoneHolds.Draws(level, most), PhoneHolds.Samples(level, most)), Is.EqualTo((draws[level], samples[level])), "level " + level);
        }
    }
}
