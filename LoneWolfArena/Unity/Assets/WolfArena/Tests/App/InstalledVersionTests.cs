// relfix, tests only: Assets/WolfArena/Tests/App/InstalledVersionTests.cs (PlayMode, WolfArena.App.Tests).
// The running app knows the version it is installed with before its first scene (UI/Screens/Rooms/RoomsHooks.cs, on
// BeforeSceneLoad), so its first hello already tells the server the right one. What a release and a test build say by that:
// Tests/Core/BuildInfoTests.cs and Tests/Server/ServerVersionRulesTests.cs. Nothing is sent here.
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.App.Tests
{
    public class InstalledVersionTests
    {
        [Test]
        public void TheAppKnowsTheVersionItTellsItsServerBeforeTheFirstScene()
        {
            Assert.That(Application.version, Does.StartWith(BuildInfo.Version + BuildInfo.TestNameMark),
                "the Editor (the project's stored name) and every test player are test builds");
            Assert.That(BuildInfo.IsReleasePackage(Application.identifier), Is.False);
            Assert.That(BuildInfo.Reported, Is.EqualTo(Application.version), "the installed name, as RoomsHooks gave it");
            Assert.That(BuildInfo.Reported, Is.Not.EqualTo(BuildInfo.Version), "no longer the last Godot game's");
            Assert.That(ServerApi.HelloBodyFor(null, "WOLF")["ver"], Is.EqualTo(Application.version), "hello says it");
        }
    }
}
