// The culture every test of a test assembly runs under (PLAN 2.9). Outside any namespace, an NUnit
// [SetUpFixture] covers its whole assembly: when the environment variable WA_TEST_CULTURE names a culture
// (Tools/dotnet_test.sh sets de-DE on its second run), the tests run under it, current and UI culture, and so
// does every thread they start; otherwise nothing changes. Each engine-free test project compiles this same
// file (Dotnet/*.Tests: Compile Include ... Link="CultureFixture.cs"), so every lane's tests get the de-DE run.
// Owned by the foundation lane (Tests/Core).
using System;
using System.Globalization;
using System.Threading;
using NUnit.Framework;

[SetUpFixture]
public sealed class CultureFixture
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
