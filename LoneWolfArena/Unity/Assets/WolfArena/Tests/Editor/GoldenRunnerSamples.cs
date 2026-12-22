// Sample suites for GoldenRunnerTests: what the golden runner must report of a suite that passes, fails, skips,
// fails before its tests, has only some tests marked or some left out, or follows the culture. Explicit, in a category of their own
// (GoldenRunnerTests.Samples): only a run that selects that category runs them, and even then every test is
// ignored unless Switch.Armed (GoldenRunnerTests arms them around its own runs): a run of the Editor's tests never
// fails on them.
using System;
using System.Threading;
using NUnit.Framework;
using WolfArena.Goldens;

namespace WolfArena.EditorTools.Tests.GoldenRunnerSamples
{
    public static class Switch
    {
        public static volatile bool Armed;
    }

    public abstract class Sample
    {
        [SetUp]
        public void OnlyWhenArmed()
        {
            if (!Switch.Armed)
                Assert.Ignore("a sample of GoldenRunnerTests: it runs only inside them");
        }
    }

    [TestFixture, Explicit("a sample of GoldenRunnerTests"), Category(GoldenRunnerTests.Samples)]
    public class AllPass : Sample
    {
        [Test]
        public void One()
        {
            Assert.That(1, Is.EqualTo(1));
        }

        [Test]
        public void Two()
        {
            Assert.That("a", Is.EqualTo("a"));
        }

        [TestCase(1, 2, 3)]
        [TestCase(2, 2, 4)]
        public void Adds(int a, int b, int sum)
        {
            Assert.That(a + b, Is.EqualTo(sum));
        }
    }

    [TestFixture, Explicit("a sample of GoldenRunnerTests"), Category(GoldenRunnerTests.Samples)]
    public class OneFails : Sample
    {
        [Test]
        public void First()
        {
            Assert.That(2, Is.EqualTo(2));
        }

        [Test]
        public void Second()
        {
            Assert.That(3, Is.EqualTo(2));
        }
    }

    [TestFixture, Explicit("a sample of GoldenRunnerTests"), Category(GoldenRunnerTests.Samples)]
    public class Skips : Sample
    {
        [Test]
        public void Runs()
        {
        }

        [Test]
        public void IsIgnored()
        {
            Assert.Ignore("not here");
        }
    }

    [TestFixture, Explicit("a sample of GoldenRunnerTests"), Category(GoldenRunnerTests.Samples)]
    public class SetUpThrows
    {
        [OneTimeSetUp]
        public void Up()
        {
            if (!Switch.Armed)
                Assert.Ignore("a sample of GoldenRunnerTests: it runs only inside them");
            throw new InvalidOperationException("no fixture here");
        }

        [Test]
        public void A()
        {
        }

        [Test]
        public void B()
        {
        }
    }

    [TestFixture, Explicit("a sample of GoldenRunnerTests")]
    public class OnlyOneTestMarked : Sample
    {
        [Test, Category(GoldenRunnerTests.Samples)]
        public void Marked()
        {
        }

        [Test]
        public void NotMarked()
        {
            Assert.Fail("a test without the category never runs");
        }
    }

    [TestFixture, Explicit("a sample of GoldenRunnerTests"), Category(GoldenRunnerTests.Samples)]
    public class SomeLeftOut : Sample
    {
        [Test]
        public void Runs()
        {
        }

        [Test, Category(GoldenRun.LeftOut)]
        public void StaysOut()
        {
            Assert.Fail("a test marked NotOnThePhone never runs in the app");
        }

        [TestCase(1)]
        [TestCase(2)]
        [Category(GoldenRun.LeftOut)]
        public void NorDoItsCases(int n)
        {
            Assert.Fail("nor does a case of one");
        }

        [TestCase(1)]
        [TestCase(2, Category = GoldenRun.LeftOut)]
        public void OneCaseStaysOut(int n)
        {
            Assert.That(n, Is.EqualTo(1), "a case marked NotOnThePhone never runs in the app, the others do");
        }
    }

    [TestFixture, Explicit("a sample of GoldenRunnerTests")]
    public class NotMarked : Sample
    {
        [Test]
        public void Never()
        {
            Assert.Fail("a class without the category never runs");
        }
    }

    [TestFixture, Explicit("a sample of GoldenRunnerTests"), Category(GoldenRunnerTests.Samples)]
    public class InGerman : Sample
    {
        // A number's default formatting: the culture mistake the golden runner runs the suites in German to catch.
        [Test]
        public void Number()
        {
            Assert.That(1.5.ToString(), Is.EqualTo("1,5"));
        }

        [Test]
        public void OnAThreadTheTestStarts()
        {
            string text = null;
            var thread = new Thread(() => text = 1.5.ToString());
            thread.Start();
            thread.Join();
            Assert.That(text, Is.EqualTo("1,5"));
        }
    }
}
