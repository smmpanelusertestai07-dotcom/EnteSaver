// UI lane (PLAN 2.9, the review of 10 Dec): the culture the UI lane's tests run under. An NUnit [SetUpFixture] in this
// namespace covers every test of WolfArena.UI.Tests (Canvas/ too): when the environment variable WA_TEST_CULTURE names a
// culture (the integrator's second run: `WA_TEST_CULTURE=de-DE uwrun test <worktree> editmode WolfArena.UI.Tests`), the
// tests run under it, current and UI culture, and so does every thread they start; otherwise nothing changes. A copy of
// the world lane's Tests/Game/World/WorldCultureFixture.cs (the same rules as Tests/Core/CultureFixture.cs, the
// foundation lane's, for the engine-free test projects), here for the screens, which format numbers into their texts and
// parse their goldens.
using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;

namespace WolfArena.UI.Tests
{
    [SetUpFixture]
    public sealed class UiCultureFixture
    {
        /// <summary>The environment variable naming the culture (none: the machine's).</summary>
        public const string VARIABLE = "WA_TEST_CULTURE";

        CultureInfo culture, uiCulture, defaultCulture, defaultUiCulture;
        bool changed;

        [OneTimeSetUp]
        public void UseTheCultureAsked()
        {
            string name = Environment.GetEnvironmentVariable(VARIABLE);
            if (string.IsNullOrEmpty(name))
                return;
            // A culture the runtime does not have fails here, loudly: a run that only seems to be de-DE is worse than none.
            CultureInfo wanted = CultureInfo.GetCultureInfo(name);
            if (wanted.Name != name)
                throw new InvalidOperationException(VARIABLE + "=" + name + " gave the culture \"" + wanted.Name + "\"");
            culture = Thread.CurrentThread.CurrentCulture;
            uiCulture = Thread.CurrentThread.CurrentUICulture;
            defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
            defaultUiCulture = CultureInfo.DefaultThreadCurrentUICulture;
            changed = true;
            CultureInfo.DefaultThreadCurrentCulture = wanted;
            CultureInfo.DefaultThreadCurrentUICulture = wanted;
            Thread.CurrentThread.CurrentCulture = wanted;
            Thread.CurrentThread.CurrentUICulture = wanted;
            TestContext.Progress.WriteLine("[ui] tests under the culture " + wanted.Name);
        }

        [OneTimeTearDown]
        public void PutTheCultureBack()
        {
            if (!changed)
                return;
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = uiCulture;
            CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultUiCulture;
            changed = false;
        }
    }

    /// <summary>The fixture's run: under WA_TEST_CULTURE a UI test runs in that culture, current and UI, and so does a
    /// thread it starts (a run that only seems to be de-DE proves nothing); without it, nothing to check.</summary>
    public sealed class UiCultureFixtureTests
    {
        [Test]
        public void TheTestsRunUnderTheCultureAsked()
        {
            string name = Environment.GetEnvironmentVariable(UiCultureFixture.VARIABLE);
            if (string.IsNullOrEmpty(name))
                Assert.Pass("no " + UiCultureFixture.VARIABLE + ": the machine's culture, " + CultureInfo.CurrentCulture.Name);
            Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo(name), "current culture");
            Assert.That(CultureInfo.CurrentUICulture.Name, Is.EqualTo(name), "UI culture");
            string onThread = null;
            var t = new Thread(() => onThread = CultureInfo.CurrentCulture.Name);
            t.Start();
            t.Join();
            Assert.That(onThread, Is.EqualTo(name), "a thread the test starts");
        }
    }
}
