using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using NUnit.Framework;
using UnityEditor.Android;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// The lan lane: LanManifestSetup (PLAY WITHOUT INTERNET's permissions) after core's AndroidManifestSetup, in the
    /// order a build runs them (callbackOrder), on the Gradle project AndroidManifestSetupTests makes (its two generated
    /// manifests and the Godot game's list, read from there so that there is one copy of each): the merged manifest asks
    /// for exactly what the Godot game asks for (export_presets.cfg permissions/*), the multicast lock's
    /// CHANGE_WIFI_MULTICAST_STATE among them, and requires no Wi-Fi hardware. The merged manifest of the APK:
    /// Tools/build_apk.sh.
    /// </summary>
    public class LanManifestSetupTests
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ToolsNs = "http://schemas.android.com/tools";
        const string Multicast = "android.permission.CHANGE_WIFI_MULTICAST_STATE";

        string root;

        string LibraryManifest => Path.Combine(root, "unityLibrary", "src", "main", "AndroidManifest.xml");
        string LauncherManifest => Path.Combine(root, "launcher", "src", "main", "AndroidManifest.xml");

        [SetUp]
        public void MakeProject()
        {
            root = Path.Combine(Path.GetTempPath(), "WolfArenaLanManifest" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.GetDirectoryName(LibraryManifest));
            Directory.CreateDirectory(Path.GetDirectoryName(LauncherManifest));
            File.WriteAllText(LibraryManifest, (string)CoreFixture("GeneratedLibrary"));
            File.WriteAllText(LauncherManifest, (string)CoreFixture("GeneratedLauncher"));
        }

        [TearDown]
        public void DeleteProject()
        {
            if (root != null && Directory.Exists(root))
                Directory.Delete(root, true);
        }

        /// <summary>A fixture of AndroidManifestSetupTests (the generated manifests, GodotAsks).</summary>
        static object CoreFixture(string name)
        {
            FieldInfo field = typeof(AndroidManifestSetupTests).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(field, Is.Not.Null, "AndroidManifestSetupTests keeps its fixture " + name);
            return field.GetValue(null);
        }

        static string[] GodotAsks => (string[])CoreFixture("GodotAsks");

        /// <summary>The manifest steps as a build runs them: by callbackOrder, smallest first.</summary>
        static List<IPostGenerateGradleAndroidProject> Steps()
            => new List<IPostGenerateGradleAndroidProject> { new LanManifestSetup(), new AndroidManifestSetup() }
                .OrderBy(s => s.callbackOrder).ToList();

        void PostGenerate()
        {
            foreach (IPostGenerateGradleAndroidProject step in Steps())
                step.OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));
        }

        [Test]
        public void TheAppAsksForExactlyWhatTheGodotGameAsksFor()
        {
            PostGenerate();
            // Gradle's manifest merger: what the launcher (the app's main manifest) and the unityLibrary declare, less
            // what the launcher marks tools:node="remove".
            var removed = Permissions(LauncherManifest, true);
            var asked = Permissions(LauncherManifest, false).Union(Permissions(LibraryManifest, false))
                .Except(removed).OrderBy(p => p, StringComparer.Ordinal).ToList();
            Assert.That(asked, Is.EquivalentTo(GodotAsks), "every permission of the Godot game's export preset, nothing more");
            Assert.That(asked, Does.Contain(Multicast), "the Wi-Fi multicast lock of HOST and JOIN (lan.gd _multicast_lock)");
            Assert.That(removed, Is.EquivalentTo(AndroidManifestSetup.NotAsked), "core's step still removes what Godot does not ask for");
        }

        [Test]
        public void ItRunsAfterCoresStepAndAsksForThePresetsThree()
        {
            Assert.That(new LanManifestSetup().callbackOrder, Is.GreaterThan(new AndroidManifestSetup().callbackOrder));
            Assert.That(Steps().Select(s => s.GetType()), Is.EqualTo(new[] { typeof(AndroidManifestSetup), typeof(LanManifestSetup) }));
            Assert.That(LanManifestSetup.Asked, Is.EqualTo(new[]
            {
                "android.permission.ACCESS_NETWORK_STATE", "android.permission.ACCESS_WIFI_STATE", Multicast,
            }), "export_presets.cfg permissions/access_network_state, access_wifi_state, change_wifi_multicast_state");
            Assert.That(LanManifestSetup.Asked, Is.SubsetOf(GodotAsks));
        }

        [Test]
        public void EachOneIsOnItsOwnLineBeforeTheApplication()
        {
            PostGenerate();
            Assert.That(File.ReadAllText(LauncherManifest), Does.Contain(
                "\n  <uses-permission android:name=\"android.permission.MODIFY_AUDIO_SETTINGS\" tools:node=\"remove\" />" +
                "\n  <uses-permission android:name=\"android.permission.ACCESS_NETWORK_STATE\" />" +
                "\n  <uses-permission android:name=\"android.permission.ACCESS_WIFI_STATE\" />" +
                "\n  <uses-permission android:name=\"android.permission.CHANGE_WIFI_MULTICAST_STATE\" />" +
                "\n  <uses-feature android:name=\"android.hardware.wifi\" android:required=\"false\" />" +
                "\n  <application "));
            var launcher = Load(LauncherManifest);
            Assert.That(launcher.DocumentElement.GetAttribute("installLocation", AndroidNs), Is.EqualTo("auto"));
            var application = (XmlElement)launcher.SelectSingleNode("/manifest/application");
            Assert.That(application.GetAttribute("allowBackup", AndroidNs), Is.EqualTo("false"), "core's no backup kept");
            foreach (string permission in LanManifestSetup.Asked)
                Assert.That(Permissions(LibraryManifest, false), Has.No.Member(permission),
                    "the unityLibrary's manifest is left as core's step leaves it");
        }

        [Test]
        public void AStoreOffersTheGameToAPhoneWithoutWifi()
        {
            // The two Wi-Fi permissions imply a required android.hardware.wifi (aapt's badging) unless the manifest says it
            // is optional, as the Godot build does (LoneWolfArena/tools/build_apk.sh).
            PostGenerate();
            Assert.That(Features(LauncherManifest), Is.EqualTo(new[] { "android.hardware.wifi false" }));

            const string required =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\">\n" +
                "  <uses-feature android:name=\"android.hardware.wifi\"{0} />\n" +
                "  <uses-feature android:name=\"android.hardware.camera\" />\n" +
                "  <application android:label=\"@string/app_name\" />\n" +
                "</manifest>\n";
            foreach (string said in new[] { "", " android:required=\"true\"", " android:required=\"false\"" })
            {
                File.WriteAllText(LauncherManifest, string.Format(required, said));
                LanManifestSetup.AskFor(LauncherManifest);
                Assert.That(Features(LauncherManifest), Is.EqualTo(new[] { "android.hardware.wifi false", "android.hardware.camera " }),
                    "its own is made optional, another one is left alone:" + said);
            }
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
        public void ALauncherThatAsksForOneAlreadyKeepsItsOwn()
        {
            File.WriteAllText(LauncherManifest,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" android:installLocation=\"auto\">\n" +
                "  <uses-permission android:name=\"android.permission.ACCESS_WIFI_STATE\" />\n" +
                "  <application android:label=\"@string/app_name\" android:icon=\"@mipmap/app_icon\" />\n" +
                "</manifest>\n");
            LanManifestSetup.AskFor(LauncherManifest);
            Assert.That(Permissions(LauncherManifest, false), Is.EqualTo(new[]
            {
                "android.permission.ACCESS_WIFI_STATE", "android.permission.ACCESS_NETWORK_STATE", Multicast,
            }), "one of each, its own first");
        }

        [Test]
        public void ALauncherThatRemovesOneFailsTheBuild()
        {
            const string removing =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<manifest xmlns:android=\"http://schemas.android.com/apk/res/android\" xmlns:tools=\"http://schemas.android.com/tools\">\n" +
                "  <uses-permission android:name=\"android.permission.CHANGE_WIFI_MULTICAST_STATE\" tools:node=\"remove\" />\n" +
                "  <application android:label=\"@string/app_name\" />\n" +
                "</manifest>\n";
            File.WriteAllText(LauncherManifest, removing);
            var e = Assert.Throws<InvalidDataException>(() => LanManifestSetup.AskFor(LauncherManifest));
            Assert.That(e.Message, Does.Contain(Multicast));
            Assert.That(File.ReadAllText(LauncherManifest), Is.EqualTo(removing), "the file is left as it was");
        }

        [Test]
        public void WithoutItsManifestTheBuildFails()
        {
            File.Delete(LauncherManifest);
            Assert.Throws<FileNotFoundException>(() => new LanManifestSetup().OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary")));
            const string notAManifest =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<application xmlns:android=\"http://schemas.android.com/apk/res/android\" android:label=\"@string/app_name\" />\n";
            File.WriteAllText(LauncherManifest, notAManifest);
            Assert.Throws<InvalidDataException>(() => LanManifestSetup.AskFor(LauncherManifest));
            Assert.That(File.ReadAllText(LauncherManifest), Is.EqualTo(notAManifest), "the file is left as it was");
        }

        static XmlDocument Load(string path)
        {
            var doc = new XmlDocument();
            doc.Load(path);
            return doc;
        }

        /// <summary>The hardware features a manifest declares, in its order, each with what it says of android:required.</summary>
        static List<string> Features(string path)
            => Load(path).SelectNodes("/manifest/uses-feature").OfType<XmlElement>()
                .Select(e => e.GetAttribute("name", AndroidNs) + " " + e.GetAttribute("required", AndroidNs)).ToList();

        /// <summary>The permissions a manifest declares (marked false) or marks tools:node="remove" (marked true), in its
        /// order.</summary>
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
