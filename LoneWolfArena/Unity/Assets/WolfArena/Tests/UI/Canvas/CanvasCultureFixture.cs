// The culture every test of WolfArena.UI.Tests runs under (PLAN 2.9): Tests/Core/CultureFixture.cs (the foundation
// lane's) as it is, under a name of its own: a Unity assembly compiles only the files in its own folder, so each
// EditMode test assembly carries its own copy. Outside any namespace, an NUnit [SetUpFixture] covers its whole
// assembly: when the environment variable WA_TEST_CULTURE names a culture (`WA_TEST_CULTURE=de-DE uwrun test ...`:
// the Editor gets uwrun's environment), the tests run under it, current and UI culture, and so does every thread
// they start; otherwise nothing changes (TheCultureAskedIsInForce, below, fails a run where the fixture is not in
// force). Owned by the hud lane (Tests/UI/Canvas).
using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;

[SetUpFixture]
public sealed class CanvasCultureFixture
{
    CultureInfo culture, uiCulture, defaultCulture, defaultUiCulture;
    bool changed;

    [OneTimeSetUp]
    public void UseTheCultureAsked()
    {
        string name = Environment.GetEnvironmentVariable("WA_TEST_CULTURE");
        if (string.IsNullOrEmpty(name)) return;
        // A culture the runtime does not have fails here, loudly: a run that only seems to be de-DE is worse
        // than none.
        CultureInfo wanted = CultureInfo.GetCultureInfo(name);
        if (wanted.Name != name) throw new InvalidOperationException("WA_TEST_CULTURE=" + name + " gave the culture \"" + wanted.Name + "\"");
        culture = Thread.CurrentThread.CurrentCulture;
        uiCulture = Thread.CurrentThread.CurrentUICulture;
        defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
        defaultUiCulture = CultureInfo.DefaultThreadCurrentUICulture;
        changed = true;
        CultureInfo.DefaultThreadCurrentCulture = wanted;
        CultureInfo.DefaultThreadCurrentUICulture = wanted;
        Thread.CurrentThread.CurrentCulture = wanted;
        Thread.CurrentThread.CurrentUICulture = wanted;
    }

    [OneTimeTearDown]
    public void PutTheCultureBack()
    {
        if (!changed) return;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = uiCulture;
        CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
        CultureInfo.DefaultThreadCurrentUICulture = defaultUiCulture;
        changed = false;
    }
}

namespace WolfArena.UI.Tests
{
    public class CanvasCultureTests
    {
        /// A run with WA_TEST_CULTURE set really runs under that culture (the fixture above is in force), so a de-DE
        /// run of the goldens cannot pass by running under the machine's culture.
        [Test]
        public void TheCultureAskedIsInForce()
        {
            string name = Environment.GetEnvironmentVariable("WA_TEST_CULTURE");
            if (string.IsNullOrEmpty(name))
                Assert.Pass("no culture asked: the machine's");
            Assert.That(CultureInfo.CurrentCulture.Name, Is.EqualTo(name));
            Assert.That(CultureInfo.CurrentUICulture.Name, Is.EqualTo(name));
        }
    }
}
