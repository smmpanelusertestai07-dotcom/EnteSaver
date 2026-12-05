using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Tests
{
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
    }
}
