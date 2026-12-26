// lane growth: Assets/WolfArena/Tests/UI.Hud/BayEndBarTests.cs, assembly WolfArena.UI.Hud.Tests: the level's bar on MONSOON BAY's end page
// (UI.Hud/BayEndPage.cs): it begins where the match found it, fills in once and goes over into the next level.
using NUnit.Framework;
using WolfArena.UI.Hud;

namespace WolfArena.UI.Hud.Tests
{
    public class BayEndBarTests
    {
        [Test]
        public void TheBarBeginsWhereItWasAndStopsWhereTheMatchBroughtIt()
        {
            Assert.That(BayEndPage.BarAt(3, 0.25f, 0.75f, -0.35f), Is.EqualTo((3, 0.25f)), "it waits first");
            Assert.That(BayEndPage.BarAt(3, 0.25f, 0.75f, 0f), Is.EqualTo((3, 0.25f)));
            (int level, float part) = BayEndPage.BarAt(3, 0.25f, 0.75f, BayEndPage.FILL_S * 0.5f);
            Assert.That(level, Is.EqualTo(3));
            Assert.That(part, Is.EqualTo(0.5f).Within(1e-4f), "half of the time, half of the way");
            Assert.That(BayEndPage.BarAt(3, 0.25f, 0.75f, BayEndPage.FILL_S), Is.EqualTo((3, 0.75f)));
            Assert.That(BayEndPage.BarAt(3, 0.25f, 0.75f, 60f), Is.EqualTo((3, 0.75f)), "and it stays there");
        }

        [Test]
        public void ANewLevelBeginsAnEmptyBar()
        {
            (int level, float part) = BayEndPage.BarAt(3, 0.8f, 1.3f, BayEndPage.FILL_S);
            Assert.That(level, Is.EqualTo(4));
            Assert.That(part, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(BayEndPage.BarAt(3, 0.8f, 1.3f, 0f).Level, Is.EqualTo(3), "not before the bar is full");
            Assert.That(BayEndPage.BarAt(1, 0f, 1f, BayEndPage.FILL_S), Is.EqualTo((2, 0f)), "exactly full: the next one is empty");
        }
    }
}
