using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using NUnit.Framework;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// SecurityManifestSetup (the sp-secure lane), Unity's post-generate step after AndroidManifestSetup and
    /// LanManifestSetup, on the two manifests of a Gradle project as Unity 6.3 generates them for this game (in a
    /// temporary folder): the rule files that keep every file out of a backup and a transfer to another phone, the network
    /// security config without cleartext, the launcher's application attributes, the exported components and debuggable.
    /// The merged manifest of the APK: Tools/build_apk.sh, with LoneWolfArena/tools/qa/check_manifest.py.
    /// </summary>
    public class SecurityManifestSetupTests
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ToolsNs = "http://schemas.android.com/tools";

        // The unityLibrary manifest's application as in the APK built from main (aapt2 dump xmltree), with the androidx
        // provider Gradle merges in later written here as a library would declare it.
        const string GeneratedLibrary =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" xmlns:tools=\"http://schemas.android.com/tools\">\n" +
            "  <application android:extractNativeLibs=\"true\" android:appCategory=\"game\" android:enableOnBackInvokedCallback=\"true\">\n" +
            "    <meta-data android:name=\"unity.splash-mode\" android:value=\"0\" />\n" +
            "    <activity android:name=\"com.unity3d.player.UnityPlayerGameActivity\" android:theme=\"@style/BaseUnityGameActivityTheme\" android:screenOrientation=\"sensorLandscape\" android:launchMode=\"singleTask\" android:exported=\"true\">\n" +
            "      <intent-filter>\n" +
            "        <category android:name=\"android.intent.category.LAUNCHER\" />\n" +
            "        <action android:name=\"android.intent.action.MAIN\" />\n" +
            "      </intent-filter>\n" +
            "      <meta-data android:name=\"unityplayer.UnityActivity\" android:value=\"true\" />\n" +
            "      <meta-data android:name=\"android.app.lib_name\" android:value=\"game\" />\n" +
            "    </activity>\n" +
            "    <provider android:name=\"androidx.startup.InitializationProvider\" android:authorities=\"${applicationId}.androidx-startup\" />\n" +
            "  </application>\n" +
            "  <uses-permission android:name=\"android.permission.INTERNET\" />\n" +
            "  <uses-permission android:name=\"android.permission.RECORD_AUDIO\" />\n" +
            "  <uses-permission android:name=\"android.permission.MODIFY_AUDIO_SETTINGS\" />\n" +
            "  <uses-permission android:name=\"android.permission.BLUETOOTH\" />\n" +
            "</manifest>\n";

        const string GeneratedLauncher =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" xmlns:tools=\"http://schemas.android.com/tools\" android:installLocation=\"auto\">\n" +
            "  <supports-screens android:smallScreens=\"true\" android:normalScreens=\"true\" android:largeScreens=\"true\" android:xlargeScreens=\"true\" android:anyDensity=\"true\" />\n" +
            "  <application android:label=\"@string/app_name\" android:icon=\"@mipmap/app_icon\" />\n" +
            "</manifest>\n";

        string root;

        string Library => Path.Combine(root, "unityLibrary");
        string LibraryManifest => Path.Combine(Library, "src", "main", "AndroidManifest.xml");
        string LauncherManifest => Path.Combine(root, "launcher", "src", "main", "AndroidManifest.xml");
        string ResXml => Path.Combine(root, "launcher", "src", "main", "res", "xml");

        [SetUp]
        public void MakeProject()
        {
            root = Path.Combine(Path.GetTempPath(), "WolfArenaSecureManifest" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.GetDirectoryName(LibraryManifest));
            Directory.CreateDirectory(Path.GetDirectoryName(LauncherManifest));
            File.WriteAllText(LibraryManifest, GeneratedLibrary);
            File.WriteAllText(LauncherManifest, GeneratedLauncher);
        }

        [TearDown]
        public void DeleteProject()
        {
            if (root != null && Directory.Exists(root))
                Directory.Delete(root, true);
        }

        /// <summary>The three manifest steps in Unity's order (callbackOrder 0, 1, 2), as a build runs them.</summary>
        void PostGenerate()
        {
            new AndroidManifestSetup().OnPostGenerateGradleAndroidProject(Library);
            new LanManifestSetup().OnPostGenerateGradleAndroidProject(Library);
            new SecurityManifestSetup().OnPostGenerateGradleAndroidProject(Library);
        }

        void Apply(bool development = false) => SecurityManifestSetup.Apply(LauncherManifest, LibraryManifest, ResXml, development);

        [Test]
        public void ItRunsAfterTheOtherManifestSteps()
        {
            Assert.That(new SecurityManifestSetup().callbackOrder, Is.GreaterThan(new AndroidManifestSetup().callbackOrder));
            Assert.That(new SecurityManifestSetup().callbackOrder, Is.GreaterThan(new LanManifestSetup().callbackOrder));
        }

        [Test]
        public void NoFileOfTheGameGoesIntoABackupOnAndroid6To11()
        {
            PostGenerate();
            var rules = Load(Path.Combine(ResXml, SecurityManifestSetup.BackupRules + ".xml")).DocumentElement;
            Assert.That(rules.Name, Is.EqualTo("full-backup-content"));
            Assert.That(Excluded(rules), Is.EqualTo(SecurityManifestSetup.Domains));
            Assert.That(rules.ChildNodes.OfType<XmlElement>().Select(e => e.Name).Distinct(), Is.EqualTo(new[] { "exclude" }),
                "an <include> would back up what it names");
        }

        [Test]
        public void NoFileOfTheGameGoesIntoACloudBackupOrADeviceTransferOnAndroid12AndUp()
        {
            PostGenerate();
            var rules = Load(Path.Combine(ResXml, SecurityManifestSetup.ExtractionRules + ".xml")).DocumentElement;
            Assert.That(rules.Name, Is.EqualTo("data-extraction-rules"));
            var sections = rules.ChildNodes.OfType<XmlElement>().ToList();
            Assert.That(sections.Select(e => e.Name), Is.EqualTo(new[] { "cloud-backup", "device-transfer", "cross-platform-transfer" }));
            foreach (var section in sections)
            {
                Assert.That(Excluded(section), Is.EqualTo(SecurityManifestSetup.Domains), section.Name);
                Assert.That(section.ChildNodes.OfType<XmlElement>().Select(e => e.Name).Distinct(), Is.EqualTo(new[] { "exclude" }), section.Name);
            }
            // The transfer to another platform's phone (Android 16 QPR2) names the platform; it has no platform-specific-params
            // (above: excludes alone), which would make the game part of such a transfer.
            Assert.That(sections.Select(e => e.GetAttribute("platform")), Is.EqualTo(new[] { "", "", "ios" }));
            // every domain Android's two formats know, internal, external and device-protected
            Assert.That(SecurityManifestSetup.Domains, Is.EquivalentTo(new[]
            {
                "root", "file", "database", "sharedpref", "external",
                "device_root", "device_file", "device_database", "device_sharedpref",
            }));
        }

        [Test]
        public void TheNetworkConfigPermitsNoCleartextAndTrustsTheSystemsAuthoritiesOnly()
        {
            PostGenerate();
            var config = Load(Path.Combine(ResXml, SecurityManifestSetup.NetworkConfig + ".xml")).DocumentElement;
            Assert.That(config.Name, Is.EqualTo("network-security-config"));
            var children = config.ChildNodes.OfType<XmlElement>().ToList();
            Assert.That(children.Select(e => e.Name), Is.EqualTo(new[] { "base-config" }), "no domain-config, pin-set or debug-overrides");
            Assert.That(children[0].GetAttribute("cleartextTrafficPermitted"), Is.EqualTo("false"));
            var anchors = children[0].SelectNodes("trust-anchors/certificates").OfType<XmlElement>().ToList();
            Assert.That(anchors.Select(e => e.GetAttribute("src")), Is.EqualTo(new[] { "system" }), "never a CA a user installed");
        }

        [Test]
        public void TheLauncherNamesTheRulesAndTurnsCleartextOffOverEveryLibrary()
        {
            PostGenerate();
            var application = (XmlElement)Load(LauncherManifest).SelectSingleNode("/manifest/application");
            Assert.That(application.GetAttribute("fullBackupContent", AndroidNs), Is.EqualTo("@xml/wa_backup_rules"));
            Assert.That(application.GetAttribute("dataExtractionRules", AndroidNs), Is.EqualTo("@xml/wa_data_extraction_rules"));
            Assert.That(application.GetAttribute("networkSecurityConfig", AndroidNs), Is.EqualTo("@xml/wa_network_security_config"));
            Assert.That(application.GetAttribute("usesCleartextTraffic", AndroidNs), Is.EqualTo("false"));
            Assert.That(application.GetAttribute("allowBackup", AndroidNs), Is.EqualTo("false"), "core's step stays");
            Assert.That(application.GetAttribute("replace", ToolsNs).Split(','), Is.EquivalentTo(new[]
            {
                "android:fullBackupContent", "android:dataExtractionRules", "android:networkSecurityConfig", "android:usesCleartextTraffic",
            }));
            // each @xml/ name is a file the step wrote
            foreach (var attribute in SecurityManifestSetup.ApplicationAttributes.Where(a => a.Value.StartsWith("@xml/", StringComparison.Ordinal)))
                FileAssert.Exists(Path.Combine(ResXml, attribute.Value.Substring(5) + ".xml"));
        }

        [Test]
        public void AToolsReplaceTheLauncherHadIsKept()
        {
            // (the merger wants a value beside each name tools:replace lists: the launcher's own theme here)
            File.WriteAllText(LauncherManifest, GeneratedLauncher.Replace("<application ",
                "<application android:theme=\"@style/UnityThemeSelector\" tools:replace=\"android:theme, android:usesCleartextTraffic\" "));
            PostGenerate();
            var application = (XmlElement)Load(LauncherManifest).SelectSingleNode("/manifest/application");
            Assert.That(application.GetAttribute("replace", ToolsNs), Is.EqualTo(
                "android:theme,android:usesCleartextTraffic,android:fullBackupContent,android:dataExtractionRules,android:networkSecurityConfig"));
        }

        [Test]
        public void ALauncherWithoutTheToolsNamespaceGetsIt()
        {
            File.WriteAllText(LauncherManifest, GeneratedLauncher.Replace(" xmlns:tools=\"http://schemas.android.com/tools\"", ""));
            Apply();
            var launcher = Load(LauncherManifest);
            Assert.That(launcher.DocumentElement.GetAttribute("xmlns:tools"), Is.EqualTo(ToolsNs));
            Assert.That(((XmlElement)launcher.SelectSingleNode("/manifest/application")).GetAttribute("replace", ToolsNs), Does.Contain("android:usesCleartextTraffic"));
        }

        [Test]
        public void AComponentWithoutAnIntentFilterIsNotExportedAndTheLauncherStays()
        {
            PostGenerate();
            var library = Load(LibraryManifest);
            var provider = Component(library, "provider", "androidx.startup.InitializationProvider");
            Assert.That(provider.GetAttribute("exported", AndroidNs), Is.EqualTo("false"));
            var activity = Component(library, "activity", "com.unity3d.player.UnityPlayerGameActivity");
            Assert.That(activity.GetAttribute("exported", AndroidNs), Is.EqualTo("true"));
            Assert.That(SecurityManifestSetup.IsLauncher(activity), Is.True);
        }

        [Test]
        public void AnExportedComponentThatIsNotTheLauncherStopsTheBuild()
        {
            string exported = GeneratedLibrary.Replace("  </application>",
                "    <receiver android:name=\"com.example.Spy\" android:exported=\"true\" />\n  </application>");
            File.WriteAllText(LibraryManifest, exported);
            var error = Assert.Throws<InvalidDataException>(() => Apply());
            Assert.That(error.Message, Does.Contain("receiver com.example.Spy"));
            Assert.That(File.ReadAllText(LibraryManifest), Is.EqualTo(exported), "the file is left as it was");

            // guarded by a permission (androidx's profile installer asks for DUMP), or another launcher (an alias): allowed
            File.WriteAllText(LibraryManifest, GeneratedLibrary.Replace("  </application>",
                "    <receiver android:name=\"androidx.profileinstaller.ProfileInstallReceiver\" android:exported=\"true\" android:permission=\"android.permission.DUMP\" />\n" +
                "    <activity-alias android:name=\"com.godot.game.GodotApp\" android:targetActivity=\"com.unity3d.player.UnityPlayerGameActivity\" android:exported=\"true\">\n" +
                "      <intent-filter>\n" +
                "        <action android:name=\"android.intent.action.MAIN\" />\n" +
                "        <category android:name=\"android.intent.category.LAUNCHER\" />\n" +
                "      </intent-filter>\n" +
                "    </activity-alias>\n" +
                "  </application>"));
            Assert.DoesNotThrow(() => Apply());

            // an intent filter that is not a launcher's does not make a component one
            File.WriteAllText(LibraryManifest, GeneratedLibrary.Replace("  </application>",
                "    <activity android:name=\"com.example.Share\" android:exported=\"true\">\n" +
                "      <intent-filter><action android:name=\"android.intent.action.SEND\" /></intent-filter>\n" +
                "    </activity>\n  </application>"));
            Assert.That(Assert.Throws<InvalidDataException>(() => Apply()).Message, Does.Contain("activity com.example.Share"));
        }

        [Test]
        public void ADebuggableManifestStopsEveryBuildButADevelopmentBuild()
        {
            string debuggable = GeneratedLauncher.Replace("<application ", "<application android:debuggable=\"true\" ");
            File.WriteAllText(LauncherManifest, debuggable);
            Assert.That(Assert.Throws<InvalidDataException>(() => Apply()).Message, Does.Contain("debuggable"));
            Assert.That(File.ReadAllText(LauncherManifest), Is.EqualTo(debuggable), "the file is left as it was");
            File.WriteAllText(LauncherManifest, debuggable);
            Assert.DoesNotThrow(() => Apply(development: true));
            File.WriteAllText(LauncherManifest, GeneratedLauncher);
            File.WriteAllText(LibraryManifest, GeneratedLibrary.Replace("<application ", "<application android:debuggable=\"true\" "));
            Assert.Throws<InvalidDataException>(() => Apply());
        }

        [Test]
        public void RunningItAgainChangesNothing()
        {
            PostGenerate();
            var before = Snapshot();
            PostGenerate();
            Assert.That(Snapshot(), Is.EqualTo(before));
        }

        [Test]
        public void AProjectWithoutItsLauncherManifestFailsTheBuild()
        {
            File.Delete(LauncherManifest);
            Assert.Throws<FileNotFoundException>(() => Apply());
            File.WriteAllText(LauncherManifest,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" />\n");
            Assert.Throws<InvalidDataException>(() => Apply(), "a launcher without its application");
        }

        static List<string> Excluded(XmlElement parent)
        {
            var domains = new List<string>();
            foreach (var exclude in parent.ChildNodes.OfType<XmlElement>().Where(e => e.Name == "exclude"))
            {
                Assert.That(exclude.GetAttribute("path"), Is.EqualTo("."), "the whole domain");
                domains.Add(exclude.GetAttribute("domain"));
            }
            return domains;
        }

        static XmlElement Component(XmlDocument doc, string kind, string name) =>
            doc.SelectNodes("/manifest/application/" + kind).OfType<XmlElement>().Single(e => e.GetAttribute("name", AndroidNs) == name);

        Dictionary<string, string> Snapshot()
        {
            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                files[path] = File.ReadAllText(path);
            return files;
        }

        static XmlDocument Load(string path)
        {
            var doc = new XmlDocument();
            doc.Load(path);
            return doc;
        }
    }
}
