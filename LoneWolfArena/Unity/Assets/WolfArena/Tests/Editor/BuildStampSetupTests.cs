using System;
using System.IO;
using System.Reflection;
using System.Xml;
using NUnit.Framework;
using UnityEditor;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// BuildStampSetup: the line that names the commit and the build number, and the launcher module that writes it into the
    /// phone's log when the app starts, on the manifest Unity generates (AndroidManifestSetupTests' fixture). Where the commit
    /// comes from: Tools/test_uwrun.sh; the line in a built APK: Tools/build_apk.sh and Tools/test_build_apk.sh.
    /// </summary>
    public class BuildStampSetupTests
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string Sample = "WolfArena: built from 1a2b3c4d, build 1002 (1.14.1-unity.2)";

        string root, commit;

        string Launcher => Path.Combine(root, "launcher");
        string Manifest => Path.Combine(Launcher, "src", "main", "AndroidManifest.xml");
        string Source => Path.Combine(Launcher, "src", "main", "java", "com", "lonewolf", "arena", "build", "StampedApplication.java");

        [SetUp]
        public void MakeProject()
        {
            root = Path.Combine(Path.GetTempPath(), "WolfArenaBuildStamp" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.GetDirectoryName(Manifest));
            Directory.CreateDirectory(Path.Combine(root, "unityLibrary"));
            FieldInfo generated = typeof(AndroidManifestSetupTests).GetField("GeneratedLauncher", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(generated, Is.Not.Null, "AndroidManifestSetupTests keeps its fixture GeneratedLauncher");
            File.WriteAllText(Manifest, (string)generated.GetValue(null));
            commit = Environment.GetEnvironmentVariable(BuildStampSetup.CommitVariable);
        }

        [TearDown]
        public void DeleteProject()
        {
            Environment.SetEnvironmentVariable(BuildStampSetup.CommitVariable, commit);
            if (root != null && Directory.Exists(root))
                Directory.Delete(root, true);
        }

        XmlElement Application()
        {
            var doc = new XmlDocument();
            doc.Load(Manifest);
            return (XmlElement)doc.SelectSingleNode("/manifest/application");
        }

        [Test]
        public void TheLineNamesTheCommitAndTheBuildNumber()
        {
            Assert.That(BuildStampSetup.Line("1a2b3c4d", 1002, "1.14.1-unity.2"), Is.EqualTo(Sample));
            Assert.That(BuildStampSetup.Line("1a2b3c4d+changes", 1002, "1.14.1-unity.2"),
                Is.EqualTo("WolfArena: built from 1a2b3c4d and changes that are in no commit, build 1002 (1.14.1-unity.2)"));
            foreach (string none in new[] { null, "" })
                Assert.That(BuildStampSetup.Line(none, 33, "1.15.0"), Is.EqualTo("WolfArena: built from a commit nobody named, build 33 (1.15.0)"));
        }

        [Test]
        public void ACommitOrANameOfAnotherFormStopsTheBuild()
        {
            foreach (string wrong in new[] { "main", "1a2b3c", "1A2B3C4D", " 1a2b3c4d", "1a2b3c4d\n", "1a2b3c4d+", "1a2b3c4d+changes+changes",
                "1a2b3c4d1a2b3c4d1a2b3c4d", "1a2b3c4d\\u0022" })
                Assert.Throws<ArgumentException>(() => BuildStampSetup.Line(wrong, 1002, "1.14.1"), wrong);
            foreach (string wrong in new[] { null, "", "1.14.1 (2)", "1.14.1\"", "1.14.1\n" })
                Assert.Throws<ArgumentException>(() => BuildStampSetup.Line("1a2b3c4d", 1002, wrong), wrong ?? "null");
        }

        [Test]
        public void TheAppWritesTheLineWhenItStarts()
        {
            string before = File.ReadAllText(Manifest);
            BuildStampSetup.Apply(Launcher, Sample);
            string source = File.ReadAllText(Source);
            Assert.That(source, Does.Contain("package com.lonewolf.arena.build;").And.Contain("class StampedApplication extends Application"));
            Assert.That(source, Does.Contain("Log.i(\"Unity\", \"" + Sample + "\");"));
            XmlElement application = Application();
            Assert.That(application.GetAttribute("name", AndroidNs), Is.EqualTo("com.lonewolf.arena.build.StampedApplication"));
            // (nothing else in the manifest changes: without the new attribute it is the one it was)
            string after = File.ReadAllText(Manifest);
            Assert.That(after.Replace(" android:name=\"com.lonewolf.arena.build.StampedApplication\"", "").Trim('\uFEFF'),
                Is.EqualTo(before.Trim('\uFEFF')));
            BuildStampSetup.Apply(Launcher, Sample);
            Assert.That(File.ReadAllText(Manifest), Is.EqualTo(after), "running it again changes nothing");
            string next = Sample.Replace("1a2b3c4d", "5e6f7a8b");
            BuildStampSetup.Apply(Launcher, next);
            Assert.That(File.ReadAllText(Source), Does.Contain(next).And.Not.Contain("1a2b3c4d"), "the next build's line");
        }

        [Test]
        public void TheStepTakesTheCommitOfTheBuildToolAndTheBuildsOwnNumber()
        {
            var step = new BuildStampSetup();
            foreach (string given in new[] { "1a2b3c4d+changes", null })
            {
                Environment.SetEnvironmentVariable(BuildStampSetup.CommitVariable, given);
                step.OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));
                Assert.That(File.ReadAllText(Source), Does.Contain("\""
                    + BuildStampSetup.Line(given, PlayerSettings.Android.bundleVersionCode, PlayerSettings.bundleVersion) + "\""));
            }
        }

        [Test]
        public void AManifestWithoutAPlaceForItStopsTheBuild()
        {
            string manifest = File.ReadAllText(Manifest);
            File.WriteAllText(Manifest, manifest.Replace("<application ", "<application android:name=\"com.example.Other\" "));
            Assert.That(Assert.Throws<InvalidDataException>(() => BuildStampSetup.Apply(Launcher, Sample)).Message, Does.Contain("com.example.Other"));
            Assert.That(File.Exists(Source), Is.False, "nothing written");
            File.WriteAllText(Manifest, "<manifest />");
            Assert.Throws<InvalidDataException>(() => BuildStampSetup.Apply(Launcher, Sample));
            File.Delete(Manifest);
            Assert.Throws<FileNotFoundException>(() => BuildStampSetup.Apply(Launcher, Sample));
        }
    }
}
