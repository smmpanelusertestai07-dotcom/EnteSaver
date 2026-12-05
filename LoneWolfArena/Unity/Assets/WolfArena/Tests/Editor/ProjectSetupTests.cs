using NUnit.Framework;
using UnityEditor;
using UnityEditor.PackageManager;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// The settings every build depends on (ProjectSetup.Check runs before each APK too) and the package
    /// rules, with packages that must be refused.
    /// </summary>
    public class ProjectSetupTests
    {
        [Test]
        public void TheProjectSettingsCheckOut()
        {
            Assert.That(ProjectSetup.Check(), Is.Empty);
        }

        [Test]
        public void SavesStayInInternalStorage()
        {
            // As the Godot game's user://: never Android/data/<package>/files, which other apps can read
            // on Android 7.1 to 9.
            Assert.That(PlayerSettings.Android.preferredDataLocation, Is.EqualTo(AndroidPreferredDataLocation.ForceInternal));
            Assert.That(PlayerSettings.Android.forceSDCardPermission, Is.False, "write access must stay internal");
        }

        [Test]
        public void UnityNeverHoldsASigningKey()
        {
            // Unity would write them in plain text into the build slot and Gradle's caches.
            Assert.That(PlayerSettings.Android.useCustomKeystore, Is.False);
            Assert.That(PlayerSettings.Android.keystoreName, Is.Empty);
            Assert.That(PlayerSettings.Android.keyaliasName, Is.Empty);
            Assert.That(PlayerSettings.Android.keystorePass, Is.Empty);
            Assert.That(PlayerSettings.Android.keyaliasPass, Is.Empty);
        }

        [TestCase("com.unity.services.core")]
        [TestCase("com.unity.services.analytics")]
        [TestCase("com.unity.analytics")]
        [TestCase("com.unity.modules.unityanalytics")]
        [TestCase("com.unity.remote-config-runtime")]
        [TestCase("com.unity.purchasing.udp")]
        [TestCase("com.unity.ads")]
        [TestCase("com.unity.collab-proxy")]
        [TestCase("com.unity.cloud.diagnostics")]
        [TestCase("com.unity.ai")]
        [TestCase("com.unity.ai.assistant")]
        [TestCase("com.unity.ai.generators")]
        [TestCase("com.unity.muse.chat")]
        [TestCase("com.unity.multiplayer.center")]
        public void ServicesCloudAndAiPackagesAreRefused(string name)
        {
            Assert.That(ProjectSetup.IsForbiddenPackage(name), Is.True, name);
            Assert.That(ProjectSetup.PackageProblem(name, PackageSource.Registry, ProjectSetup.UnityRegistry), Is.Not.Null, name);
        }

        [TestCase("com.unity.ai.navigation")]
        [TestCase("com.unity.cloud.gltfast")]
        [TestCase("com.unity.render-pipelines.universal")]
        [TestCase("com.unity.addressables")]
        [TestCase("com.unity.animation.rigging")]
        public void OrdinaryPackagesPass(string name)
        {
            Assert.That(ProjectSetup.IsForbiddenPackage(name), Is.False, name);
            Assert.That(ProjectSetup.PackageProblem(name, PackageSource.Registry, ProjectSetup.UnityRegistry), Is.Null, name);
            Assert.That(ProjectSetup.PackageProblem(name, PackageSource.BuiltIn, null), Is.Null, name);
        }

        [Test]
        public void PackagesComeOnlyFromUnity()
        {
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.Git, null), Is.Not.Null);
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.Local, null), Is.Not.Null);
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.LocalTarball, null), Is.Not.Null);
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.Embedded, null), Is.Not.Null);
            Assert.That(ProjectSetup.PackageProblem("com.example.tool", PackageSource.Registry, "https://package.openupm.com"), Is.Not.Null);
        }

        [Test]
        public void TheManifestTakesOnlyRegistryVersions()
        {
            Assert.That(ProjectSetup.ManifestProblems("{\"dependencies\": {\"com.unity.ugui\": \"2.0.0\", \"com.unity.ai.navigation\": \"2.0.9\"}}"), Is.Empty);
            Assert.That(ProjectSetup.ManifestProblems("{\"dependencies\": {\"com.example.a\": \"https://github.com/example/a.git\"}}"), Has.Count.EqualTo(1));
            Assert.That(ProjectSetup.ManifestProblems("{\"dependencies\": {\"com.example.b\": \"file:../b\"}}"), Has.Count.EqualTo(1));
            Assert.That(ProjectSetup.ManifestProblems("{\"dependencies\": {\"com.unity.muse.chat\": \"1.0.0\"}}"), Has.Count.EqualTo(1));
            Assert.That(ProjectSetup.ManifestProblems("{\"scopedRegistries\": [{\"url\": \"https://package.openupm.com\"}], \"dependencies\": {}}"), Has.Count.EqualTo(1));
        }
    }
}
