using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using NUnit.Framework;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// AndroidManifestSetup, Unity's post-generate step, on the two manifests of a Gradle project as Unity 6.3
    /// generates them for this game (in a temporary folder): the unityLibrary's, with what the build adds for the
    /// Microphone class (RECORD_AUDIO, MODIFY_AUDIO_SETTINGS, BLUETOOTH, an optional microphone), and the
    /// launcher's (Unity's LauncherManifest.xml). The merged manifest of the APK: Tools/build_apk.sh.
    /// </summary>
    public class AndroidManifestSetupTests
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ToolsNs = "http://schemas.android.com/tools";

        // What the Godot game asks for (export_presets.cfg permissions/*, Tools/build_apk.sh PERMS_OK).
        static readonly string[] GodotAsks =
        {
            "android.permission.VIBRATE", "android.permission.INTERNET", "android.permission.ACCESS_NETWORK_STATE",
            "android.permission.RECORD_AUDIO", "android.permission.ACCESS_WIFI_STATE",
            "android.permission.CHANGE_WIFI_MULTICAST_STATE",
        };

        // The unityLibrary manifest's elements and their order as in the APK built from main (aapt2 dump xmltree).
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
            "  </application>\n" +
            "  <uses-permission android:name=\"android.permission.INTERNET\" />\n" +
            "  <uses-permission android:name=\"android.permission.VIBRATE\" />\n" +
            "  <uses-permission android:name=\"android.permission.RECORD_AUDIO\" />\n" +
            "  <uses-permission android:name=\"android.permission.MODIFY_AUDIO_SETTINGS\" />\n" +
            "  <uses-permission android:name=\"android.permission.BLUETOOTH\" />\n" +
            "  <uses-feature android:glEsVersion=\"0x00030000\" />\n" +
            "  <uses-feature android:name=\"android.hardware.vulkan.version\" android:required=\"false\" />\n" +
            "  <uses-feature android:name=\"android.hardware.microphone\" android:required=\"false\" />\n" +
            "  <uses-feature android:name=\"android.hardware.touchscreen\" android:required=\"false\" />\n" +
            "  <uses-feature android:name=\"android.hardware.touchscreen.multitouch\" android:required=\"false\" />\n" +
            "  <uses-feature android:name=\"android.hardware.touchscreen.multitouch.distinct\" android:required=\"false\" />\n" +
            "</manifest>\n";

        const string GeneratedLauncher =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" xmlns:tools=\"http://schemas.android.com/tools\" android:installLocation=\"auto\">\n" +
            "  <supports-screens android:smallScreens=\"true\" android:normalScreens=\"true\" android:largeScreens=\"true\" android:xlargeScreens=\"true\" android:anyDensity=\"true\" />\n" +
            "  <application android:label=\"@string/app_name\" android:icon=\"@mipmap/app_icon\" />\n" +
            "</manifest>\n";

        string root;

        string LibraryManifest => Path.Combine(root, "unityLibrary", "src", "main", "AndroidManifest.xml");
        string LauncherManifest => Path.Combine(root, "launcher", "src", "main", "AndroidManifest.xml");

        [SetUp]
        public void MakeProject()
        {
            root = Path.Combine(Path.GetTempPath(), "WolfArenaManifest" + Guid.NewGuid().ToString("N"));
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

        void PostGenerate() => new AndroidManifestSetup().OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));

        [Test]
        public void TheAppAsksOnlyForWhatTheGodotGameAsksFor()
        {
            PostGenerate();
            // Gradle's manifest merger: what the launcher (the app's main manifest) and the unityLibrary declare,
            // less what the launcher marks tools:node="remove".
            var removed = Permissions(LauncherManifest, true);
            var asked = Permissions(LauncherManifest, false).Union(Permissions(LibraryManifest, false))
                .Except(removed).OrderBy(p => p, StringComparer.Ordinal).ToList();
            Assert.That(asked, Is.EqualTo(new[]
                { "android.permission.INTERNET", "android.permission.RECORD_AUDIO", "android.permission.VIBRATE" }));
            Assert.That(asked, Is.SubsetOf(GodotAsks));
            Assert.That(removed, Is.EquivalentTo(AndroidManifestSetup.NotAsked));
            Assert.That(AndroidManifestSetup.NotAsked, Is.EquivalentTo(new[]
                { "android.permission.BLUETOOTH", "android.permission.MODIFY_AUDIO_SETTINGS" }));
            // (no BLUETOOTH: no implied android.hardware.bluetooth); the microphone stays optional, the backup off.
            var library = Load(LibraryManifest);
            var microphone = (XmlElement)library.SelectSingleNode("/manifest/uses-feature[@android:name='android.hardware.microphone']", Ns(library));
            Assert.That(microphone?.GetAttribute("required", AndroidNs), Is.EqualTo("false"));
            foreach (string path in new[] { LibraryManifest, LauncherManifest })
            {
                var application = (XmlElement)Load(path).SelectSingleNode("/manifest/application");
                Assert.That(application.GetAttribute("allowBackup", AndroidNs), Is.EqualTo("false"), path);
            }
        }

        [Test]
        public void TheLauncherMarksEachOneToRemoveBeforeItsApplication()
        {
            PostGenerate();
            var launcher = Load(LauncherManifest);
            var children = launcher.DocumentElement.ChildNodes.OfType<XmlElement>().ToList();
            Assert.That(children.Select(e => e.Name), Is.EqualTo(new[]
                { "supports-screens", "uses-permission", "uses-permission", "application" }));
            Assert.That(children[1].GetAttribute("name", AndroidNs), Is.EqualTo("android.permission.BLUETOOTH"));
            Assert.That(children[2].GetAttribute("name", AndroidNs), Is.EqualTo("android.permission.MODIFY_AUDIO_SETTINGS"));
            foreach (var marker in children.Skip(1).Take(2))
            {
                Assert.That(marker.Attributes.Count, Is.EqualTo(2));
                Assert.That(marker.GetAttribute("node", ToolsNs), Is.EqualTo("remove"));
            }
            Assert.That(launcher.DocumentElement.GetAttribute("installLocation", AndroidNs), Is.EqualTo("auto"));
            // each on its own line, as the elements around it
            Assert.That(File.ReadAllText(LauncherManifest), Does.Contain(
                "\n  <uses-permission android:name=\"android.permission.BLUETOOTH\" tools:node=\"remove\" />" +
                "\n  <uses-permission android:name=\"android.permission.MODIFY_AUDIO_SETTINGS\" tools:node=\"remove\" />" +
                "\n  <application "));
        }

        [Test]
        public void ALauncherThatDeclaresOneGetsOneMarkerAndTheToolsNamespace()
        {
            File.WriteAllText(LauncherManifest,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" android:installLocation=\"auto\">\n" +
                "  <uses-permission android:name=\"android.permission.BLUETOOTH\" />\n" +
                "  <uses-permission android:name=\"android.permission.VIBRATE\" />\n" +
                "  <uses-permission android:name=\"android.permission.BLUETOOTH\" />\n" +
                "  <application android:label=\"@string/app_name\" android:icon=\"@mipmap/app_icon\" />\n" +
                "</manifest>\n");
            PostGenerate();
            Assert.That(Permissions(LauncherManifest, false), Is.EqualTo(new[] { "android.permission.VIBRATE" }));
            Assert.That(Permissions(LauncherManifest, true), Is.EquivalentTo(AndroidManifestSetup.NotAsked));
            Assert.That(Load(LauncherManifest).DocumentElement.GetAttribute("xmlns:tools"), Is.EqualTo(ToolsNs));
        }

        [Test]
        public void RunningItAgainChangesNothing()
        {
            PostGenerate();
            string library = File.ReadAllText(LibraryManifest), launcher = File.ReadAllText(LauncherManifest);
            PostGenerate();
            Assert.That(File.ReadAllText(LibraryManifest), Is.EqualTo(library));
            Assert.That(File.ReadAllText(LauncherManifest), Is.EqualTo(launcher));
        }

        [Test]
        public void AProjectWithoutItsLauncherManifestFailsTheBuild()
        {
            File.Delete(LauncherManifest);
            Assert.Throws<FileNotFoundException>(PostGenerate);
        }

        [Test]
        public void RemovingThemFailsTheBuildWithoutAManifest()
        {
            File.Delete(LauncherManifest);
            Assert.Throws<FileNotFoundException>(() => AndroidManifestSetup.RemoveNotAsked(LauncherManifest));
            const string notAManifest =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<application xmlns:android=\"http://schemas.android.com/apk/res/android\" android:label=\"@string/app_name\" />\n";
            File.WriteAllText(LauncherManifest, notAManifest);
            Assert.Throws<InvalidDataException>(() => AndroidManifestSetup.RemoveNotAsked(LauncherManifest));
            Assert.That(File.ReadAllText(LauncherManifest), Is.EqualTo(notAManifest), "the file is left as it was");
        }

        static XmlDocument Load(string path)
        {
            var doc = new XmlDocument();
            doc.Load(path);
            return doc;
        }

        static XmlNamespaceManager Ns(XmlDocument doc)
        {
            var ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("android", AndroidNs);
            return ns;
        }

        /// <summary>The permissions a manifest declares (marked false) or marks tools:node="remove" (marked true).</summary>
        static List<string> Permissions(string path, bool marked)
        {
            var list = new List<string>();
            foreach (XmlElement element in Load(path).SelectNodes("/manifest/uses-permission"))
            {
                if ((element.GetAttribute("node", ToolsNs) == "remove") == marked)
                    list.Add(element.GetAttribute("name", AndroidNs));
            }
            return list;
        }
    }
}
