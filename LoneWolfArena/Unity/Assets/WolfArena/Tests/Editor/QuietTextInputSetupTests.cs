using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// QuietTextInputSetup: the text input library's log lines are taken out of a hardened build (every release) and of no
    /// other, on the launcher module's build.gradle as Unity 6.3 generates it. What Gradle makes of it is checked in the APK's
    /// own code, by Tools/build_apk.sh (check_java_log) and Tools/test_build_apk.sh.
    /// </summary>
    public class QuietTextInputSetupTests
    {
        // (the parts of Unity's file that matter here: the plugin, a block of its own at the end, no line end after it)
        const string Generated = "apply plugin: 'com.android.application'\napply from: 'setupSymbols.gradle'\n\n"
            + "dependencies {\n    implementation project(':unityLibrary')\n}\n\n"
            + "android {\n    namespace \"com.lonewolf.arena.unity\"\n    compileSdk 36\n}";

        string root;
        ManagedStrippingLevel stripping;
        Il2CppCompilerConfiguration compiler;
        Il2CppStacktraceInformation stacktrace;
        ReleaseHardening.Saved saved;

        string Launcher => Path.Combine(root, "launcher", "build.gradle");

        [SetUp]
        public void MakeProject()
        {
            root = Path.Combine(Path.GetTempPath(), "WolfArenaQuietText" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "launcher"));
            Directory.CreateDirectory(Path.Combine(root, "unityLibrary"));
            File.WriteAllText(Launcher, Generated);
            stripping = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android);
            compiler = PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android);
            stacktrace = PlayerSettings.GetIl2CppStacktraceInformation(NamedBuildTarget.Android);
            saved = new ReleaseHardening.Saved();
        }

        [TearDown]
        public void DeleteProject()
        {
            ReleaseHardening.Restore(saved);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, stripping);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, compiler);
            PlayerSettings.SetIl2CppStacktraceInformation(NamedBuildTarget.Android, stacktrace);
            if (root != null && Directory.Exists(root))
                Directory.Delete(root, true);
        }

        static int Count(string text, string part) => text.Split(new[] { part }, StringSplitOptions.None).Length - 1;

        [Test]
        public void AHardenedBuildLeavesOutTheTextInputLibrarysLogLines()
        {
            QuietTextInputSetup.Apply(Launcher, true);
            string text = File.ReadAllText(Launcher);
            Assert.That(text, Does.StartWith(Generated + "\n"), "Unity's own lines stay as they are");
            string added = text.Substring(Generated.Length);
            Assert.That(added, Does.Contain("startsWith('" + QuietTextInputSetup.Library + "')"), "that library's classes and no others");
            Assert.That(added, Does.Contain("owner == 'android/util/Log'").And.Contain("['v', 'd', 'i']"), "the phone's log, no warning or error");
            Assert.That(added, Does.Contain("COPY_FRAMES"), "every class that is not the library's stays as it was made");
            Assert.That(added.Count(c => c == '{'), Is.EqualTo(added.Count(c => c == '}')), "the block is whole");
            foreach (string line in new[] { QuietTextInputSetup.Begin, QuietTextInputSetup.End })
                Assert.That(Count(text, line), Is.EqualTo(1), line);
        }

        [Test]
        public void RunningTheStepAgainChangesNothing()
        {
            QuietTextInputSetup.Apply(Launcher, true);
            string once = File.ReadAllText(Launcher);
            QuietTextInputSetup.Apply(Launcher, true);
            Assert.That(File.ReadAllText(Launcher), Is.EqualTo(once));
        }

        [Test]
        public void ATestBuildHasUnitysOwnFileAlsoAfterAHardenedOne()
        {
            QuietTextInputSetup.Apply(Launcher, false);
            Assert.That(File.ReadAllText(Launcher), Is.EqualTo(Generated));
            QuietTextInputSetup.Apply(Launcher, true);
            QuietTextInputSetup.Apply(Launcher, false);
            Assert.That(File.ReadAllText(Launcher).TrimEnd('\n'), Is.EqualTo(Generated));
        }

        [Test]
        public void TheBuildsOwnSettingsSayWhetherItIsHardened()
        {
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);
            var step = new QuietTextInputSetup();
            step.OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));
            Assert.That(File.ReadAllText(Launcher), Is.EqualTo(Generated), "a test build");
            ReleaseHardening.Prepare(saved, false, false, false);
            step.OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));
            Assert.That(File.ReadAllText(Launcher), Does.Contain(QuietTextInputSetup.Begin), "a hardened build");
            ReleaseHardening.Restore(saved);
            step.OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));
            Assert.That(File.ReadAllText(Launcher), Does.Not.Contain(QuietTextInputSetup.Begin), "the test build after it");
        }

        /// The test-world build with money is no hardened one, but its players type their UPI IDs into it.
        [Test]
        public void TheTestWorldBuildWithMoneyLeavesThemOutToo()
        {
            string was = Environment.GetEnvironmentVariable(ReleaseMode.TestMoneyVariable);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);
            var step = new QuietTextInputSetup();
            try
            {
                Environment.SetEnvironmentVariable(ReleaseMode.TestMoneyVariable, "1");
                step.OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));
                Assert.That(Count(File.ReadAllText(Launcher), QuietTextInputSetup.Begin), Is.EqualTo(1));
                Environment.SetEnvironmentVariable(ReleaseMode.TestMoneyVariable, null);
                step.OnPostGenerateGradleAndroidProject(Path.Combine(root, "unityLibrary"));
                Assert.That(File.ReadAllText(Launcher).TrimEnd('\n'), Is.EqualTo(Generated), "the test build after it");
            }
            finally
            {
                Environment.SetEnvironmentVariable(ReleaseMode.TestMoneyVariable, was);
            }
        }

        [Test]
        public void AFileThatIsNotAsExpectedStopsTheBuild()
        {
            Assert.Throws<FileNotFoundException>(() => QuietTextInputSetup.Apply(Path.Combine(root, "none.gradle"), true));
            File.WriteAllText(Launcher, "apply plugin: 'com.android.library'\n");
            Assert.That(Assert.Throws<InvalidDataException>(() => QuietTextInputSetup.Apply(Launcher, true)).Message,
                Does.Contain("com.android.application"));
            File.WriteAllText(Launcher, Generated + "\n" + QuietTextInputSetup.Begin + "\nhalf a block\n");
            Assert.That(Assert.Throws<InvalidDataException>(() => QuietTextInputSetup.Apply(Launcher, false)).Message,
                Does.Contain(QuietTextInputSetup.End));
        }
    }
}
