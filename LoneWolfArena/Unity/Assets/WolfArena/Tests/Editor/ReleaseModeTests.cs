using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using WolfArena.Core;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// ReleaseMode (the sp-release lane), THE ONE RELEASE SWITCH: what each APK build is stamped with (a test build: the
    /// test app, BuildInfo.UnityVersionCode, live writes off; the release: com.lonewolf.arena, the version build_apk.sh
    /// --release gave, the live-writes define), the builds it refuses, and that every setting is put back after the build.
    /// The settings are the Editor's (the slot's); each test puts them back. The whole fence: Tools/test_release_fence.sh.
    /// </summary>
    public class ReleaseModeTests
    {
        string identifier, versionName;
        int versionCode;
        ReleaseMode.Saved saved;

        [SetUp]
        public void Remember()
        {
            identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            versionName = PlayerSettings.bundleVersion;
            versionCode = PlayerSettings.Android.bundleVersionCode;
            saved = new ReleaseMode.Saved();
        }

        [TearDown]
        public void PutBack()
        {
            ReleaseMode.Restore(saved);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
            PlayerSettings.bundleVersion = versionName;
            PlayerSettings.Android.bundleVersionCode = versionCode;
        }

        static ReleaseMode.Plan Test() => ReleaseMode.Decide(false, false, false, false, null, null);

        static ReleaseMode.Plan Release(string code = "33", string name = "1.15.0") => ReleaseMode.Decide(true, false, false, false, code, name);

        static void Refused(Func<ReleaseMode.Plan> decide, string why)
        {
            var e = Assert.Throws<InvalidOperationException>(() => decide());
            Assert.That(e.Message, Does.Contain(why));
            Assert.That(e.Message, Does.Contain("nothing built"));
        }

        [Test]
        public void EveryBuildButTheReleaseIsTheTestAppWithTheCurrentTestCode()
        {
            foreach (var plan in new[] { Test(), ReleaseMode.Decide(false, true, false, true, null, null),
                         ReleaseMode.Decide(false, false, true, false, "", ""), ReleaseMode.Decide(false, false, false, true, null, null) })
            {
                Assert.That(plan.Release, Is.False);
                Assert.That(plan.Package, Is.EqualTo(ProjectSetup.AndroidId));
                Assert.That(plan.Package, Is.EqualTo("com.lonewolf.arena.unity"));
                Assert.That(plan.VersionName, Is.EqualTo(BuildInfo.UnityVersionName));
                Assert.That(plan.VersionCode, Is.EqualTo(BuildInfo.UnityVersionCode));
                Assert.That(ReleaseMode.WithDefines(null, plan), Is.Null, "no define for a test build");
                Assert.That(ReleaseMode.WithDefines(new[] { "UNITY_INCLUDE_TESTS", ReleaseHardening.Define }, plan),
                    Is.EqualTo(new[] { "UNITY_INCLUDE_TESTS", ReleaseHardening.Define }), "a hardened test APK too: no live writes");
                Assert.That(plan.ToString(), Does.Contain("live writes off"));
            }
        }

        [Test]
        public void OnlyTheKeysWithAReleaseVersionMakeTheRealGameWithLiveWrites()
        {
            var plan = Release();
            Assert.That(plan.Release, Is.True);
            Assert.That(plan.Package, Is.EqualTo(BuildInfo.ReleasePackage));
            Assert.That(plan.VersionName, Is.EqualTo("1.15.0"));
            Assert.That(plan.VersionCode, Is.EqualTo(33));
            Assert.That(ReleaseMode.WithDefines(null, plan), Is.EqualTo(new[] { BuildInfo.LiveWritesDefine }));
            Assert.That(ReleaseMode.WithDefines(new[] { ReleaseHardening.Define }, plan),
                Is.EqualTo(new[] { ReleaseHardening.Define, BuildInfo.LiveWritesDefine }));
            Assert.That(ReleaseMode.WithDefines(new[] { BuildInfo.LiveWritesDefine }, plan), Is.EqualTo(new[] { BuildInfo.LiveWritesDefine }), "once");
            Assert.That(plan.ToString(), Does.Contain("live writes on (WA_LIVE_WRITES)"));
            // (the version the game reports to the server does not move: decision (c))
            Assert.That(BuildInfo.Version, Is.EqualTo("1.14.1"));
            Assert.That(BuildInfo.VersionCode, Is.EqualTo(32));
            Assert.That(Release("1000", "1.14.1").VersionCode, Is.EqualTo(1000), "the top of the release codes, the last Godot name");
        }

        [Test]
        public void EverythingElseIsRefusedBeforeABuild()
        {
            Refused(() => ReleaseMode.Decide(false, false, false, false, "33", "1.15.0"), "only for a release build");
            Refused(() => ReleaseMode.Decide(false, false, false, false, "33", null), "only for a release build");
            Refused(() => ReleaseMode.Decide(false, false, false, false, null, "1.15.0"), "only for a release build");
            Refused(() => ReleaseMode.Decide(true, true, false, true, "33", "1.15.0"), "the goldens APK is never a release");
            Refused(() => ReleaseMode.Decide(true, false, true, false, "33", "1.15.0"), "a fast test APK is never a release");
            Refused(() => ReleaseMode.Decide(true, false, false, true, "33", "1.15.0"), "never a development build");
            Refused(() => ReleaseMode.Decide(true, false, false, false, null, null), "no release version was given");
            Refused(() => Release("", "1.15.0"), "must be the release's Android versionCode");
            Refused(() => Release("033"), "must be the release's Android versionCode");
            Refused(() => Release("33 "), "must be the release's Android versionCode");
            Refused(() => Release("32"), "at or below 32 (1.14.1");
            Refused(() => Release("31"), "at or below 32");
            Refused(() => Release("1001"), "test builds'");
            Refused(() => Release(BuildInfo.UnityVersionCode.ToString(System.Globalization.CultureInfo.InvariantCulture)), "test builds'");
            Refused(() => Release("33", null), "is not 2 to 4 numbers");
            Refused(() => Release("33", "1.15.0-unity.2"), "is not 2 to 4 numbers");
            Refused(() => Release("33", "1.14.0"), "is lower than 1.14.1");
            var test = Test();
            Assert.Throws<InvalidOperationException>(() => ReleaseMode.WithDefines(new[] { BuildInfo.LiveWritesDefine }, test),
                "a test build whose defines hold the live-writes define");
        }

        [Test]
        public void TheStampIsForOneBuildAndPutBack()
        {
            Assert.That(ReleaseMode.Apply(Release("34", "1.15.1"), saved), Does.Contain("release build com.lonewolf.arena 1.15.1 (versionCode 34)"));
            Assert.That(saved.IsChanged, Is.True);
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo("com.lonewolf.arena"));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo("1.15.1"));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(34));
            ReleaseMode.Restore(saved);
            Assert.That(saved.IsChanged, Is.False);
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo(identifier));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(versionName));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(versionCode));
            ReleaseMode.Restore(saved);   // (twice: harmless)
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo(identifier));

            Assert.That(ReleaseMode.Apply(Test(), saved), Does.Contain("test build com.lonewolf.arena.unity"));
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo(ProjectSetup.AndroidId));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(BuildInfo.UnityVersionName));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(BuildInfo.UnityVersionCode));
            ReleaseMode.Restore(saved);
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(versionName));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(versionCode));
        }

        [Test]
        public void TheProjectsOwnDefinesNeverHoldLiveWrites()
        {
            // (ProjectSetup.Check refuses them; Tools/check_project.py refuses the define in ProjectSettings too)
            Assert.That(ReleaseMode.HoldsLiveWrites(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android)), Is.False);
            Assert.That(ReleaseMode.HoldsLiveWrites(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone)), Is.False);
            Assert.That(ReleaseMode.HoldsLiveWrites("A;WA_LIVE_WRITES;B"), Is.True);
            Assert.That(ReleaseMode.HoldsLiveWrites(" WA_LIVE_WRITES "), Is.True);
            Assert.That(ReleaseMode.HoldsLiveWrites("WA_LIVE_WRITES_NOT;XWA_LIVE_WRITES"), Is.False);
            Assert.That(ReleaseMode.HoldsLiveWrites(""), Is.False);
            Assert.That(ReleaseMode.HoldsLiveWrites(null), Is.False);
            // (the live-test build's define: no project holds it either) [sp-release]
            Assert.That(ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android), BuildInfo.LiveTestDefine), Is.False);
            Assert.That(ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone), BuildInfo.LiveTestDefine), Is.False);
            Assert.That(ReleaseMode.HoldsDefine("A;WA_LIVE_TEST", BuildInfo.LiveTestDefine), Is.True);
            Assert.That(ReleaseMode.HoldsDefine("WA_LIVE_TESTS;WA_LIVE_WRITES", BuildInfo.LiveTestDefine), Is.False);
            Assert.That(ReleaseMode.HoldsDefine("WA_LIVE_TEST", null), Is.False);
#if WA_LIVE_WRITES
            const bool live = true;
#else
            const bool live = false;
#endif
            Assert.That(live, Is.False, "the Editor that compiled this test has no live-writes define (ServerConfig.LiveWrites: "
                + "the Server tests, ServerQueueTests)");
        }
    }
}
