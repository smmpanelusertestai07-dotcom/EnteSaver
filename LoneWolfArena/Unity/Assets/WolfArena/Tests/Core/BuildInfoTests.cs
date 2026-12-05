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
    }
}
