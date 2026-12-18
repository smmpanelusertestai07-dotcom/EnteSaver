using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using NUnit.Framework;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// LauncherAliasSetup (the sp-release lane): the Godot game's launcher entry, com.godot.game.GodotAppLauncher, over
    /// Unity's activity, so the home-screen icons of the Godot game keep opening the game after the Unity release updates
    /// it; on the two manifests of a Gradle project as Unity 6.3 generates them for this game (in a temporary folder), alone
    /// and with the other manifest steps in Unity's order. The APK's launcher entry: Tools/build_apk.sh (the integrator's).
    /// </summary>
    public class LauncherAliasSetupTests
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string UnityActivity = "com.unity3d.player.UnityPlayerGameActivity";

        // The unityLibrary manifest as Unity 6.3 writes it for the game (SecurityManifestSetupTests' sample: the APK built
        // from main, aapt2 dump xmltree).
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

        [SetUp]
        public void MakeProject()
        {
            root = Path.Combine(Path.GetTempPath(), "WolfArenaLauncherAlias" + Guid.NewGuid().ToString("N"));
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

        static XmlDocument Load(string path)
        {
            var doc = new XmlDocument();
            doc.Load(path);
            return doc;
        }

        static IEnumerable<XmlElement> Components(XmlDocument doc)
        {
            var application = doc.SelectSingleNode("/manifest/application");
            return application == null ? Enumerable.Empty<XmlElement>() : application.ChildNodes.OfType<XmlElement>();
        }

        static string Name(XmlElement e) => e.GetAttribute("name", AndroidNs);

        static string[] Filter(XmlElement component, string elementName)
        {
            return component.SelectNodes("intent-filter/" + elementName).OfType<XmlElement>().Select(Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        }

        void Apply() => LauncherAliasSetup.Apply(LibraryManifest, LauncherManifest);

        [Test]
        public void TheGodotGamesLauncherEntryOpensUnitysActivity()
        {
            Apply();
            var components = Components(Load(LibraryManifest)).ToList();
            var alias = components.Single(c => c.Name == "activity-alias");
            Assert.That(Name(alias), Is.EqualTo("com.godot.game.GodotAppLauncher"), "the component of the Godot game's home-screen icons");
            Assert.That(alias.GetAttribute("targetActivity", AndroidNs), Is.EqualTo(UnityActivity));
            Assert.That(alias.GetAttribute("exported", AndroidNs), Is.EqualTo("true"), "the launcher starts it");
            Assert.That(Filter(alias, "action"), Is.EqualTo(new[] { "android.intent.action.MAIN" }));
            Assert.That(Filter(alias, "category"), Is.EqualTo(new[] { "android.intent.category.DEFAULT", "android.intent.category.LAUNCHER" }),
                "the Godot alias's categories");
            int activity = components.FindIndex(c => c.Name == "activity" && Name(c) == UnityActivity);
            Assert.That(components.IndexOf(alias), Is.EqualTo(activity + 1), "declared right after its target activity, as Android wants");
        }

        [Test]
        public void TheGameKeepsOneIconAndUnitysActivityIsReachedThroughTheAliasAlone()
        {
            Apply();
            var all = Components(Load(LibraryManifest)).Concat(Components(Load(LauncherManifest))).ToList();
            var launchers = all.Where(c => LauncherAliasSetup.LauncherFilter(c) != null).Select(Name).ToArray();
            Assert.That(launchers, Is.EqualTo(new[] { LauncherAliasSetup.GodotLauncher }), "one launcher entry: one icon");
            var activity = all.Single(c => c.Name == "activity" && Name(c) == UnityActivity);
            Assert.That(activity.SelectSingleNode("intent-filter"), Is.Null);
            Assert.That(activity.GetAttribute("exported", AndroidNs), Is.EqualTo("false"), "as the Godot game's GodotApp");
            Assert.That(activity.GetAttribute("launchMode", AndroidNs), Is.EqualTo("singleTask"), "its other attributes stay");
            Assert.That(activity.SelectNodes("meta-data").Count, Is.EqualTo(2), "and its meta-data");
        }

        [Test]
        public void RunningItAgainChangesNothing()
        {
            Apply();
            string once = File.ReadAllText(LibraryManifest);
            string launcher = File.ReadAllText(LauncherManifest);
            Apply();
            Assert.That(File.ReadAllText(LibraryManifest), Is.EqualTo(once));
            Assert.That(File.ReadAllText(LauncherManifest), Is.EqualTo(launcher));
            Assert.That(launcher, Is.EqualTo(GeneratedLauncher), "the launcher module's manifest is not touched");
        }

        [Test]
        public void ItRunsAfterTheFirstManifestStepAndBeforeTheSecurityStep()
        {
            Assert.That(new LauncherAliasSetup().callbackOrder, Is.GreaterThan(new AndroidManifestSetup().callbackOrder));
            Assert.That(new LauncherAliasSetup().callbackOrder, Is.LessThan(new SecurityManifestSetup().callbackOrder),
                "the security step checks what it leaves: only the launcher exported");
        }

        [Test]
        public void TheWholeChainKeepsTheAliasAsTheOneExportedComponent()
        {
            // (Unity's order: callbackOrder 0, 1, 1, 2; the two of order 1 write different manifests)
            new AndroidManifestSetup().OnPostGenerateGradleAndroidProject(Library);
            new LauncherAliasSetup().OnPostGenerateGradleAndroidProject(Library);
            new LanManifestSetup().OnPostGenerateGradleAndroidProject(Library);
            Assert.DoesNotThrow(() => new SecurityManifestSetup().OnPostGenerateGradleAndroidProject(Library));
            var exported = Components(Load(LibraryManifest)).Concat(Components(Load(LauncherManifest)))
                .Where(c => c.GetAttribute("exported", AndroidNs) == "true").Select(Name).ToArray();
            Assert.That(exported, Is.EqualTo(new[] { LauncherAliasSetup.GodotLauncher }));
        }

        [Test]
        public void ManifestsWithoutOneLauncherActivityStopTheBuild()
        {
            File.WriteAllText(LibraryManifest, GeneratedLibrary.Replace("android.intent.category.LAUNCHER", "android.intent.category.DEFAULT"));
            var none = Assert.Throws<InvalidDataException>(Apply);
            Assert.That(none.Message, Does.Contain("0 launcher activities"));
            File.WriteAllText(LibraryManifest, GeneratedLibrary);
            File.WriteAllText(LauncherManifest, GeneratedLauncher.Replace("<application android:label=\"@string/app_name\" android:icon=\"@mipmap/app_icon\" />",
                "<application android:label=\"@string/app_name\"><activity android:name=\"com.example.Other\" android:exported=\"true\">"
                + "<intent-filter><action android:name=\"android.intent.action.MAIN\" /><category android:name=\"android.intent.category.LAUNCHER\" />"
                + "</intent-filter></activity></application>"));
            var two = Assert.Throws<InvalidDataException>(Apply);
            Assert.That(two.Message, Does.Contain("2 launcher activities"));
            Assert.That(File.ReadAllText(LibraryManifest), Is.EqualTo(GeneratedLibrary), "nothing written");
        }

        [Test]
        public void TheAliasNameTakenByAnotherComponentStopsTheBuild()
        {
            File.WriteAllText(LibraryManifest, GeneratedLibrary.Replace("<provider android:name=\"androidx.startup.InitializationProvider\"",
                "<activity android:name=\"com.godot.game.GodotAppLauncher\" android:exported=\"false\" />\n    <provider android:name=\"androidx.startup.InitializationProvider\""));
            var e = Assert.Throws<InvalidDataException>(Apply);
            Assert.That(e.Message, Does.Contain("declares <activity android:name=\"com.godot.game.GodotAppLauncher\">:"));
        }

        [Test]
        public void AnotherFilterOfUnitysActivityKeepsItsExportedValue()
        {
            File.WriteAllText(LibraryManifest, GeneratedLibrary.Replace("      <meta-data android:name=\"unityplayer.UnityActivity\"",
                "      <intent-filter>\n        <action android:name=\"android.intent.action.VIEW\" />\n      </intent-filter>\n"
                + "      <meta-data android:name=\"unityplayer.UnityActivity\""));
            Apply();
            var activity = Components(Load(LibraryManifest)).Single(c => c.Name == "activity");
            Assert.That(Filter(activity, "action"), Is.EqualTo(new[] { "android.intent.action.VIEW" }));
            Assert.That(activity.GetAttribute("exported", AndroidNs), Is.EqualTo("true"), "a filter of its own still needs it");
            Assert.That(LauncherAliasSetup.LauncherFilter(activity), Is.Null);
        }
    }
}
