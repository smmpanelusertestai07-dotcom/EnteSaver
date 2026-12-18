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
    /// The mobile lane: MobileManifestSetup (the configuration changes the game's activity handles itself) after core's
    /// AndroidManifestSetup and the lan lane's LanManifestSetup, in the order a build runs them, on the Gradle project
    /// AndroidManifestSetupTests makes (its generated manifests, read from there so that there is one copy of each).
    /// The APK's merged manifest: Tools/build_apk.sh and the device lab (Tools/devicelab).
    /// </summary>
    public class MobileManifestSetupTests
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string GameActivity = "com.unity3d.player.UnityPlayerGameActivity";

        /// <summary>
        /// The Godot game's activity (its APK, 1.13.0: configChanges 0x5000ffff), by the platform's names: every flag of
        /// 0xffff, fontScale (0x40000000) and fontWeightAdjustment (0x10000000).
        /// </summary>
        static readonly string[] GodotHandles =
        {
            "mcc", "mnc", "locale", "touchscreen", "keyboard", "keyboardHidden", "navigation", "orientation", "screenLayout",
            "uiMode", "screenSize", "smallestScreenSize", "density", "layoutDirection", "colorMode", "grammaticalGender",
            "fontScale", "fontWeightAdjustment",
        };

        string root;

        string LibraryManifest => Path.Combine(root, "unityLibrary", "src", "main", "AndroidManifest.xml");
        string LauncherManifest => Path.Combine(root, "launcher", "src", "main", "AndroidManifest.xml");

        [SetUp]
        public void MakeProject()
        {
            root = Path.Combine(Path.GetTempPath(), "WolfArenaMobileManifest" + Guid.NewGuid().ToString("N"));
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

        /// <summary>A fixture of AndroidManifestSetupTests (the generated manifests).</summary>
        static object CoreFixture(string name)
        {
            FieldInfo field = typeof(AndroidManifestSetupTests).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(field, Is.Not.Null, "AndroidManifestSetupTests keeps its fixture " + name);
            return field.GetValue(null);
        }

        /// <summary>The manifest steps as a build runs them: by callbackOrder, smallest first.</summary>
        void PostGenerate()
        {
            var steps = new List<IPostGenerateGradleAndroidProject>
                { new MobileManifestSetup(), new LanManifestSetup(), new AndroidManifestSetup() };
            foreach (IPostGenerateGradleAndroidProject step in steps.OrderBy(s => s.callbackOrder))
                step.OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));
        }

        XmlElement Activity(string path, string name)
        {
            var doc = new XmlDocument();
            doc.Load(path);
            foreach (XmlNode node in doc.SelectNodes("/manifest/application/activity"))
            {
                if (node is XmlElement e && e.GetAttribute("name", AndroidNs) == name)
                    return e;
            }
            return null;
        }

        string[] Flags(string path, string name)
        {
            XmlElement activity = Activity(path, name);
            Assert.That(activity, Is.Not.Null, path + " declares " + name);
            return activity.GetAttribute("configChanges", AndroidNs).Split('|');
        }

        [Test]
        public void RunsAfterCoresAndTheLanLanesSteps()
        {
            Assert.That(new MobileManifestSetup().callbackOrder, Is.GreaterThan(new AndroidManifestSetup().callbackOrder));
            Assert.That(new MobileManifestSetup().callbackOrder, Is.GreaterThan(new LanManifestSetup().callbackOrder));
        }

        [Test]
        public void TheActivityHandlesEverySettingTheGodotGamesActivityHandles()
        {
            PostGenerate();
            string[] flags = Flags(LibraryManifest, GameActivity);
            Assert.That(flags, Is.SupersetOf(GodotHandles), "no restart on any change the Godot game handles itself");
            Assert.That(flags, Is.SupersetOf(MobileManifestSetup.UnityHandles), "Unity's own list stays");
            Assert.That(flags, Does.Contain("assetsPaths"), "the navigation mode's switch and the wallpaper's colours");
            Assert.That(flags, Is.Unique);
        }

        [Test]
        public void UnitysOwnFlagsStayFirstInTheirOrder()
        {
            string unity = "mcc|mnc|locale|touchscreen|keyboard|keyboardHidden|navigation|orientation|screenLayout|uiMode|"
                + "screenSize|smallestScreenSize|fontScale|layoutDirection|density";
            string text = File.ReadAllText(LibraryManifest).Replace("android:launchMode=\"singleTask\"",
                "android:launchMode=\"singleTask\" android:configChanges=\"" + unity + "\"");
            File.WriteAllText(LibraryManifest, text);
            PostGenerate();
            string merged = string.Join("|", Flags(LibraryManifest, GameActivity));
            Assert.That(merged, Is.EqualTo(unity + "|colorMode|grammaticalGender|fontWeightAdjustment|assetsPaths"));
        }

        [Test]
        public void RunningItAgainChangesNothing()
        {
            PostGenerate();
            string once = File.ReadAllText(LibraryManifest);
            MobileManifestSetup.HandleConfigChanges(LibraryManifest);
            Assert.That(File.ReadAllText(LibraryManifest), Is.EqualTo(once));
        }

        [Test]
        public void OnlyTheActivitysConfigChangesChange()
        {
            XmlElement before = Activity(LibraryManifest, GameActivity);
            var attributes = before.Attributes.Cast<XmlAttribute>().ToDictionary(a => a.Name, a => a.Value);
            PostGenerate();
            XmlElement after = Activity(LibraryManifest, GameActivity);
            foreach (var pair in attributes)
                Assert.That(after.GetAttribute(pair.Key), Is.EqualTo(pair.Value), pair.Key + " stays as Unity wrote it");
            Assert.That(after.Attributes.Count, Is.EqualTo(attributes.Count + 1), "configChanges alone is added");
            Assert.That(Activity(LauncherManifest, GameActivity), Is.Null, "the launcher's manifest declares no activity");
        }

        [Test]
        public void TheClassicActivityGetsTheSameFlags()
        {
            string text = File.ReadAllText(LibraryManifest).Replace(GameActivity, "com.unity3d.player.UnityPlayerActivity");
            File.WriteAllText(LibraryManifest, text);
            MobileManifestSetup.HandleConfigChanges(LibraryManifest);
            Assert.That(Flags(LibraryManifest, "com.unity3d.player.UnityPlayerActivity"), Is.SupersetOf(GodotHandles));
        }

        [Test]
        public void AManifestWithoutUnitysActivityFailsTheBuild()
        {
            string text = File.ReadAllText(LibraryManifest).Replace(GameActivity, "com.example.OtherActivity");
            File.WriteAllText(LibraryManifest, text);
            Assert.Throws<InvalidDataException>(() => MobileManifestSetup.HandleConfigChanges(LibraryManifest));
            Assert.Throws<FileNotFoundException>(() => MobileManifestSetup.HandleConfigChanges(LibraryManifest + ".none"));
        }

        [TestCase(null, ExpectedResult = 19)]
        [TestCase("", ExpectedResult = 19)]
        [TestCase("orientation|orientation| screenSize ", ExpectedResult = 19)]
        [TestCase("orientation|someFutureFlag", ExpectedResult = 20)]
        public int MergedKeepsEachFlagOnce(string configChanges) => MobileManifestSetup.Merged(configChanges).Split('|').Length;
    }
}
