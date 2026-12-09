using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Tests
{
    /// <summary>A golden suite (the Godot game's version and package): the goldens APK runs it on a phone, under
    /// IL2CPP and in German (PLAN 3.6).</summary>
    [Category("Golden")]
    public class BuildInfoTests
    {
        [Test]
        public void VersionIsTheGodotGamesVersion()
        {
            // project.godot application/config/version and export_presets.cfg version/code (1.14.0, 31).
            Assert.That(BuildInfo.Version, Is.EqualTo("1.14.0"));
            Assert.That(BuildInfo.VersionCode, Is.EqualTo(31));
        }

        [Test]
        public void VersionIsThreeNumbers()
        {
            Assert.That(Regex.IsMatch(BuildInfo.Version, @"^\d+\.\d+\.\d+$"), Is.True, BuildInfo.Version);
        }

        [Test]
        public void TheUnityTestAppNumbersItsOwnBuilds()
        {
            // Build n: version code 1000 + n (above every Godot version code), name "<Version>-unity.<n>".
            Assert.That(BuildInfo.UnityBuild, Is.EqualTo(1));
            Assert.That(BuildInfo.UnityVersionCode, Is.EqualTo(1001));
            Assert.That(BuildInfo.UnityVersionCode, Is.EqualTo(1000 + BuildInfo.UnityBuild));
            Assert.That(BuildInfo.UnityVersionCode, Is.GreaterThan(BuildInfo.VersionCode));
            Assert.That(BuildInfo.UnityVersionName, Is.EqualTo("1.14.0-unity.1"));
            Assert.That(BuildInfo.UnityVersionName,
                Is.EqualTo(BuildInfo.Version + "-unity." + BuildInfo.UnityBuild.ToString(CultureInfo.InvariantCulture)));
        }

        [Test]
        public void OnlyTheRealGamesPackageIsARelease()
        {
            // export_presets.cfg package/unique_name: the Godot game's package, the Unity game's after the switch-over.
            Assert.That(BuildInfo.ReleasePackage, Is.EqualTo("com.lonewolf.arena"));
            Assert.That(BuildInfo.IsReleasePackage("com.lonewolf.arena"), Is.True);
            Assert.That(BuildInfo.IsReleasePackage("com.lonewolf.arena.unity"), Is.False, "the test app");
            Assert.That(BuildInfo.IsReleasePackage("com.lonewolf.arena.unity.goldens"), Is.False, "the golden runner");
            Assert.That(BuildInfo.IsReleasePackage("COM.LONEWOLF.ARENA"), Is.False, "package names are compared exactly");
            Assert.That(BuildInfo.IsReleasePackage("com.lonewolf.arena "), Is.False);
            Assert.That(BuildInfo.IsReleasePackage(""), Is.False);
            Assert.That(BuildInfo.IsReleasePackage(null), Is.False);
        }
    }
}
