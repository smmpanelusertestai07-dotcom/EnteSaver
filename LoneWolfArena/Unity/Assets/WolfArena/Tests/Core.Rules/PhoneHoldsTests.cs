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
    }
}
