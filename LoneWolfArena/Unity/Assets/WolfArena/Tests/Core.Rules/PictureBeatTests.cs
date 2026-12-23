// speed lane, tests only: what the picture's size can do about slow pictures (Core.Rules PictureBeat).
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
    }
}
