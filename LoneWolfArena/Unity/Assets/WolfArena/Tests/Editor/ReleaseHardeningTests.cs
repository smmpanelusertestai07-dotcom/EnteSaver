using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using WolfArena.Core;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// ReleaseHardening (the sp-secure lane): which builds are hardened, the settings a hardened build is made with, the
    /// builds it refuses, and that every setting is put back after the build. The settings are the Editor's (the slot's);
    /// each test puts them back. The APK itself (stripping High on a phone): the integrator's hardened test APK.
    /// </summary>
    public class ReleaseHardeningTests
    {
        ManagedStrippingLevel stripping;
        Il2CppCompilerConfiguration compiler;
        Il2CppStacktraceInformation stacktrace;
        bool allowDebugging, connectProfiler, deepProfiling, waitForDebugger;
        ReleaseHardening.Saved saved;

        [SetUp]
        public void Remember()
        {
            stripping = PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android);
            compiler = PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android);
            stacktrace = PlayerSettings.GetIl2CppStacktraceInformation(NamedBuildTarget.Android);
            allowDebugging = EditorUserBuildSettings.allowDebugging;
            connectProfiler = EditorUserBuildSettings.connectProfiler;
            deepProfiling = EditorUserBuildSettings.buildWithDeepProfilingSupport;
            waitForDebugger = EditorUserBuildSettings.waitForManagedDebugger;
            saved = new ReleaseHardening.Saved();
        }

        [TearDown]
        public void PutBack()
        {
            ReleaseHardening.Restore(saved);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, stripping);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, compiler);
            PlayerSettings.SetIl2CppStacktraceInformation(NamedBuildTarget.Android, stacktrace);
            EditorUserBuildSettings.allowDebugging = allowDebugging;
            EditorUserBuildSettings.connectProfiler = connectProfiler;
            EditorUserBuildSettings.buildWithDeepProfilingSupport = deepProfiling;
            EditorUserBuildSettings.waitForManagedDebugger = waitForDebugger;
        }

        [Test]
        public void EveryReleaseBuildIsHardenedAndATestApkOnlyWhenAsked()
        {
            Assert.That(ReleaseHardening.IsRelease(BuildInfo.ReleasePackage, false), Is.True, "the release package");
            Assert.That(ReleaseHardening.IsRelease(ProjectSetup.AndroidId, true), Is.True, "the release keys in the project");
            Assert.That(ReleaseHardening.IsRelease(ProjectSetup.AndroidId, false), Is.False, "the test app");
            foreach (string ask in new[] { null, "", "0", "1" })
                Assert.That(ReleaseHardening.Wanted(true, ask), Is.True, "a release, " + (ask ?? "null"));
            Assert.That(ReleaseHardening.Wanted(false, null), Is.False);
            Assert.That(ReleaseHardening.Wanted(false, ""), Is.False);
            Assert.That(ReleaseHardening.Wanted(false, "0"), Is.False);
            Assert.That(ReleaseHardening.Wanted(false, "1"), Is.True, "WA_HARDEN=1");
            foreach (string typo in new[] { "yes", "true", " 1", "2" })
            {
                Assert.Throws<ArgumentException>(() => ReleaseHardening.Wanted(false, typo), typo);
                Assert.Throws<ArgumentException>(() => ReleaseHardening.Wanted(true, typo), typo);
            }
        }

        [Test]
        public void AHardenedBuildIsMadeWithStrippingHighMasterAndNoDebugging()
        {
            EditorUserBuildSettings.allowDebugging = true;
            EditorUserBuildSettings.connectProfiler = true;
            EditorUserBuildSettings.buildWithDeepProfilingSupport = true;
            EditorUserBuildSettings.waitForManagedDebugger = true;
            Assert.That(ReleaseHardening.InForce, Is.False, "the project's own settings");
            string what = ReleaseHardening.Prepare(saved, false, false, false);
            Assert.That(saved.IsChanged, Is.True);
            Assert.That(ReleaseHardening.InForce, Is.True, "the steps inside the build see a hardened one");
            Assert.That(PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android), Is.EqualTo(ManagedStrippingLevel.High));
            Assert.That(PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android), Is.EqualTo(Il2CppCompilerConfiguration.Master));
            Assert.That(PlayerSettings.GetIl2CppStacktraceInformation(NamedBuildTarget.Android), Is.EqualTo(Il2CppStacktraceInformation.MethodOnly),
                "no source file names or line numbers in the APK");
            Assert.That(EditorUserBuildSettings.allowDebugging, Is.False);
            Assert.That(EditorUserBuildSettings.connectProfiler, Is.False);
            Assert.That(EditorUserBuildSettings.buildWithDeepProfilingSupport, Is.False);
            Assert.That(EditorUserBuildSettings.waitForManagedDebugger, Is.False);
            // (what every APK has, which Prepare checks: ProjectSetup's)
            Assert.That(PlayerSettings.stripEngineCode, Is.True);
            Assert.That(PlayerSettings.insecureHttpOption, Is.EqualTo(InsecureHttpOption.NotAllowed));
            Assert.That(what, Does.Contain("High").And.Contain("Master").And.Contain(ReleaseHardening.Define));
        }

        [Test]
        public void RestorePutsBackEverySettingAsItWas()
        {
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Release);
            PlayerSettings.SetIl2CppStacktraceInformation(NamedBuildTarget.Android, Il2CppStacktraceInformation.MethodFileLineNumber);
            EditorUserBuildSettings.allowDebugging = true;
            EditorUserBuildSettings.connectProfiler = false;
            EditorUserBuildSettings.buildWithDeepProfilingSupport = true;
            EditorUserBuildSettings.waitForManagedDebugger = false;
            ReleaseHardening.Prepare(saved, false, false, false);
            ReleaseHardening.Restore(saved);
            Assert.That(saved.IsChanged, Is.False);
            Assert.That(ReleaseHardening.InForce, Is.False);
            Assert.That(PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android), Is.EqualTo(ManagedStrippingLevel.Minimal));
            Assert.That(PlayerSettings.GetIl2CppCompilerConfiguration(NamedBuildTarget.Android), Is.EqualTo(Il2CppCompilerConfiguration.Release));
            Assert.That(PlayerSettings.GetIl2CppStacktraceInformation(NamedBuildTarget.Android), Is.EqualTo(Il2CppStacktraceInformation.MethodFileLineNumber));
            Assert.That(EditorUserBuildSettings.allowDebugging, Is.True);
            Assert.That(EditorUserBuildSettings.connectProfiler, Is.False);
            Assert.That(EditorUserBuildSettings.buildWithDeepProfilingSupport, Is.True);
            Assert.That(EditorUserBuildSettings.waitForManagedDebugger, Is.False);
            ReleaseHardening.Restore(saved);   // (twice: nothing more)
            Assert.That(PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android), Is.EqualTo(ManagedStrippingLevel.Minimal));
        }

        [Test]
        public void ADevelopmentBuildAFastApkAndTheGoldensApkAreRefusedBeforeAnythingChanges()
        {
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);
            Assert.That(Assert.Throws<InvalidOperationException>(() => ReleaseHardening.Prepare(saved, true, false, false)).Message,
                Does.Contain("development build"));
            Assert.That(Assert.Throws<InvalidOperationException>(() => ReleaseHardening.Prepare(saved, false, true, false)).Message,
                Does.Contain("fast test APK"));
            Assert.That(Assert.Throws<InvalidOperationException>(() => ReleaseHardening.Prepare(saved, false, false, true)).Message,
                Does.Contain("goldens APK"));
            Assert.That(saved.IsChanged, Is.False);
            Assert.That(PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android), Is.EqualTo(ManagedStrippingLevel.Minimal));
        }

        [Test]
        public void TheDefineIsAddedOnceToTheBuildsDefines()
        {
            Assert.That(ReleaseHardening.WithDefine(null), Is.EqualTo(new[] { ReleaseHardening.Define }));
            Assert.That(ReleaseHardening.WithDefine(new string[0]), Is.EqualTo(new[] { ReleaseHardening.Define }));
            Assert.That(ReleaseHardening.WithDefine(new[] { "A" }), Is.EqualTo(new[] { "A", ReleaseHardening.Define }));
            Assert.That(ReleaseHardening.WithDefine(new[] { ReleaseHardening.Define, "A" }), Is.EqualTo(new[] { ReleaseHardening.Define, "A" }));
        }
    }
}
