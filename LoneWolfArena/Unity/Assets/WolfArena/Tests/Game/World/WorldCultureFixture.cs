// World lane (PLAN 2.9, the round 2 review): the culture the world lane's tests run under. An NUnit [SetUpFixture] in
// this namespace covers every test of WolfArena.Game.Tests.World: when the environment variable WA_TEST_CULTURE names a
// culture (the integrator's second run: `WA_TEST_CULTURE=de-DE uwrun test <worktree> editmode WolfArena.Game.Tests.World`),
// the tests run under it, current and UI culture, and so does every thread they start; otherwise nothing changes. The
// same rules as Tests/Core/CultureFixture.cs (the foundation lane's, for the engine-free test projects), here for the
// EditMode tests, where the map's code parses its goldens and formats its numbers.
using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;

namespace WolfArena.Game.Tests.World
{
    [SetUpFixture]
    public sealed class WorldCultureFixture
    {
        CultureInfo culture, uiCulture, defaultCulture, defaultUiCulture;
        bool changed;

        [OneTimeSetUp]
        public void UseTheCultureAsked()
        {
            string name = Environment.GetEnvironmentVariable("WA_TEST_CULTURE");
            if (string.IsNullOrEmpty(name))
                return;
            // A culture the runtime does not have fails here, loudly: a run that only seems to be de-DE is worse than none.
            CultureInfo wanted = CultureInfo.GetCultureInfo(name);
            if (wanted.Name != name)
                throw new InvalidOperationException("WA_TEST_CULTURE=" + name + " gave the culture \"" + wanted.Name + "\"");
            culture = Thread.CurrentThread.CurrentCulture;
            uiCulture = Thread.CurrentThread.CurrentUICulture;
            defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
            defaultUiCulture = CultureInfo.DefaultThreadCurrentUICulture;
            changed = true;
            CultureInfo.DefaultThreadCurrentCulture = wanted;
            CultureInfo.DefaultThreadCurrentUICulture = wanted;
            Thread.CurrentThread.CurrentCulture = wanted;
            Thread.CurrentThread.CurrentUICulture = wanted;
            TestContext.Progress.WriteLine("[world] tests under the culture " + wanted.Name);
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
}
