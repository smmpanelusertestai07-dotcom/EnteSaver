using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// ReleaseMode (the sp-release lane), THE ONE RELEASE SWITCH: what each APK build is stamped with (a test build: the
    /// test app, BuildInfo.UnityVersionCode, live writes off; the release: com.lonewolf.arena, the version build_apk.sh
    /// --release gave, the live-writes define), the builds it refuses, and that every setting is put back after the build.
    /// The settings are the Editor's (the slot's); each test puts them back. The whole fence: Tools/test_release_fence.sh.
    /// THE LIVE-TEST BUILD (plan S28): a test build with its define, its marker and its accounts, never with anything of the
    /// release; its accounts are in the project for that build alone [sp-release].
    /// THE TEST-WORLD BUILD: an app of its own (package, name on the phone) with its define, its marker and its world's
    /// address, which is in the project for that build alone and in no message; never with anything of the release or the
    /// live-test build.
    /// </summary>
    public class ReleaseModeTests
    {
        string identifier, label, versionName;
        int versionCode;
        ReleaseMode.Saved saved;

        [SetUp]
        public void Remember()
        {
            identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            label = PlayerSettings.productName;
            versionName = PlayerSettings.bundleVersion;
            versionCode = PlayerSettings.Android.bundleVersionCode;
            saved = new ReleaseMode.Saved();
        }

        [TearDown]
        public void PutBack()
        {
            ReleaseMode.Restore(saved);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
            PlayerSettings.productName = label;
            PlayerSettings.bundleVersion = versionName;
            PlayerSettings.Android.bundleVersionCode = versionCode;
        }

        static ReleaseMode.Plan Test() => ReleaseMode.Decide(false, false, false, false, null, null);

        // The next release, whichever went out last (BuildInfo.HighestRelease): the code after its, and a name above every release's.
        static readonly BuildInfo.ShippedVersion Last = BuildInfo.HighestRelease();
        static readonly string Code = Text(Last.Code + 1);
        const string Name = "99.0.0";

        static string Text(int code) => code.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // (its two texts are finished, as far as these tests go: TheReleaseNeedsItsTextsAndItsOfficer has the rest)
        const string Officer = "Asha Example";

        static ReleaseMode.Plan Release(string code = null, string name = Name) => ReleaseMode.Decide(true, false, false, false, code ?? Code, name,
            officer: Officer, papersFault: _ => "");

        const string A = "0123456789abcdef0123456789abcdef";
        const string B = "fedcba9876543210fedcba9876543210";

        static ReleaseMode.Plan LiveTest(string accounts = A + "," + B) => ReleaseMode.Decide(false, false, false, false, null, null, accounts);

        // (made up: no such host exists, RFC 2606)
        const string WorldHost = "world.invalid";
        const string Gate = "a1b2c3d4e5f6g7h8i9j0k1l2";
        const string World = "https://" + WorldHost + "/" + Gate;

        static ReleaseMode.Plan TestWorld(string address = World + "\n") => ReleaseMode.Decide(false, false, false, false, null, null, null, address);

        static void Refused(Func<ReleaseMode.Plan> decide, string why)
        {
            var e = Assert.Throws<InvalidOperationException>(() => decide());
            Assert.That(e.Message, Does.Contain(why));
            Assert.That(e.Message, Does.Contain("nothing built"));
            Assert.That(e.Message, Does.Not.Contain(Gate).And.Not.Contain(WorldHost), "never a test world's address");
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
            Assert.That(plan.VersionName, Is.EqualTo(Name));
            Assert.That(plan.VersionCode, Is.EqualTo(Last.Code + 1));
            Assert.That(ReleaseMode.WithDefines(null, plan), Is.EqualTo(new[] { BuildInfo.LiveWritesDefine }));
            Assert.That(ReleaseMode.WithDefines(new[] { ReleaseHardening.Define }, plan),
                Is.EqualTo(new[] { ReleaseHardening.Define, BuildInfo.LiveWritesDefine }));
            Assert.That(ReleaseMode.WithDefines(new[] { BuildInfo.LiveWritesDefine }, plan), Is.EqualTo(new[] { BuildInfo.LiveWritesDefine }), "once");
            Assert.That(plan.ToString(), Does.Contain("live writes on (WA_LIVE_WRITES)"));
            // (these two stay the last Godot game's: a release tells its server the version it was given, BuildInfo.Reported)
            Assert.That(BuildInfo.Version, Is.EqualTo("1.14.1"));
            Assert.That(BuildInfo.VersionCode, Is.EqualTo(32));
            Assert.That(Release("1000", Last.Name).VersionCode, Is.EqualTo(1000), "the top of the release codes, the last release's name");
        }

        [Test]
        public void EverythingElseIsRefusedBeforeABuild()
        {
            Refused(() => ReleaseMode.Decide(false, false, false, false, Code, Name), "only for a release build");
            Refused(() => ReleaseMode.Decide(false, false, false, false, Code, null), "only for a release build");
            Refused(() => ReleaseMode.Decide(false, false, false, false, null, Name), "only for a release build");
            Refused(() => ReleaseMode.Decide(true, true, false, true, Code, Name), "the goldens APK is never a release");
            Refused(() => ReleaseMode.Decide(true, false, true, false, Code, Name), "a fast test APK is never a release");
            Refused(() => ReleaseMode.Decide(true, false, false, true, Code, Name), "never a development build");
            Refused(() => ReleaseMode.Decide(true, false, false, false, null, null), "no release version was given");
            Refused(() => Release(""), "must be the release's Android versionCode");
            Refused(() => Release("0" + Code), "must be the release's Android versionCode");
            Refused(() => Release(Code + " "), "must be the release's Android versionCode");
            Refused(() => Release(Text(Last.Code)), "at or below " + Text(Last.Code) + " (" + Last.Name);
            Refused(() => Release("31"), "at or below " + Text(Last.Code));
            Refused(() => Release("1001"), "test builds'");
            Refused(() => Release(Text(BuildInfo.UnityVersionCode)), "test builds'");
            Refused(() => Release(Code, null), "is not 2 to 4 numbers");
            Refused(() => Release(Code, Name + "-unity.2"), "is not 2 to 4 numbers");
            Refused(() => Release(Code, "1.14.0"), "is lower than " + Last.Name);
            var test = Test();
            Assert.Throws<InvalidOperationException>(() => ReleaseMode.WithDefines(new[] { BuildInfo.LiveWritesDefine }, test),
                "a test build whose defines hold the live-writes define");
        }

        [Test]
        public void TheStampIsForOneBuildAndPutBack()
        {
            int code = Last.Code + 2;
            Assert.That(ReleaseMode.Apply(Release(Text(code), "99.0.1"), saved), Does.Contain("release build com.lonewolf.arena 99.0.1 (versionCode " + Text(code) + ")"));
            Assert.That(saved.IsChanged, Is.True);
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo("com.lonewolf.arena"));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo("99.0.1"));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(code));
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
            // (nor the test-world build's)
            Assert.That(ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android), BuildInfo.TestWorldDefine), Is.False);
            Assert.That(ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android), BuildInfo.TestWorldMoneyDefine), Is.False);
            Assert.That(ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone), BuildInfo.TestWorldDefine), Is.False);
            Assert.That(ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone), BuildInfo.TestWorldMoneyDefine), Is.False);
#if WA_LIVE_WRITES
            const bool live = true;
#else
            const bool live = false;
#endif
            Assert.That(live, Is.False, "the Editor that compiled this test has no live-writes define (ServerConfig.LiveWrites: "
                + "the Server tests, ServerQueueTests)");
        }

        /// What each APK of the game is compiled with, as Unity itself lists it for a phone (the project's settings, the
        /// assemblies' own defines) and as its build adds to it: never the define that lets the goldens app, which is no game,
        /// be given another server (ServerConfig.PlayerBuild, EnvUrl).
        [Test]
        public void NoBuildOfTheGameHasTheGoldensAppsDefine()
        {
            Assert.That(GoldenBuild.Defines, Is.EqualTo(new[] { "UNITY_INCLUDE_TESTS", "WA_GOLDENS" }), "the goldens app's");
            var seen = new List<string>();
            foreach (UnityEditor.Compilation.Assembly assembly in CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies))
            {
                if (!assembly.name.StartsWith("WolfArena.", StringComparison.Ordinal))
                    continue;
                seen.Add(assembly.name);
                Assert.That(assembly.defines, Does.Not.Contain(GoldenBuild.Define).And.Not.Contain("UNITY_EDITOR"), assembly.name);
                Assert.That(assembly.defines, Does.Contain("UNITY_5_3_OR_NEWER"), assembly.name + ": a player's build");
            }
            Assert.That(seen, Does.Contain("WolfArena.Server").And.Contain("WolfArena.App"));
            foreach (var plan in new[] { Test(), Release(), LiveTest(), TestWorld() })
                Assert.That(ReleaseMode.WithDefines(null, plan) ?? new string[0], Does.Not.Contain(GoldenBuild.Define), plan.Package + " " + plan.VersionName);
            foreach (NamedBuildTarget target in new[] { NamedBuildTarget.Android, NamedBuildTarget.Standalone })
                Assert.That(ReleaseMode.HoldsDefine(PlayerSettings.GetScriptingDefineSymbols(target), GoldenBuild.Define), Is.False, target.TargetName);
        }

        [Test]
        public void TheLiveTestBuildIsATestBuildWithItsDefineItsMarkerAndItsAccounts()
        {
            var plan = LiveTest();
            Assert.That(plan.Release, Is.False);
            Assert.That(plan.LiveTest, Is.True);
            Assert.That(plan.Package, Is.EqualTo("com.lonewolf.arena.unity"), "the test app's package (and Unity's debug key: BuildTools)");
            Assert.That(plan.VersionName, Is.EqualTo(BuildInfo.UnityVersionName + "-LIVETEST"), "the marker wa-dl's pack step refuses");
            Assert.That(plan.VersionCode, Is.EqualTo(BuildInfo.UnityVersionCode));
            Assert.That(plan.Accounts, Is.EqualTo(A + "," + B));
            Assert.That(ReleaseMode.WithDefines(null, plan), Is.EqualTo(new[] { BuildInfo.LiveTestDefine }));
            Assert.That(ReleaseMode.WithDefines(new[] { ReleaseHardening.Define }, plan),
                Is.EqualTo(new[] { ReleaseHardening.Define, BuildInfo.LiveTestDefine }));
            Assert.That(ReleaseMode.WithDefines(new[] { BuildInfo.LiveTestDefine }, plan), Is.EqualTo(new[] { BuildInfo.LiveTestDefine }), "once");
            Assert.Throws<InvalidOperationException>(() => ReleaseMode.WithDefines(new[] { BuildInfo.LiveWritesDefine }, plan),
                "never the live writes");
            Assert.That(plan.ToString(), Does.Contain("live writes off"));
            Assert.That(plan.ToString(), Does.EndWith("live-test build (WA_LIVE_TEST): TEST BUILD - NOT FOR PLAYERS, 2 test account(s)"));
            Assert.That(ReleaseMode.Decide(false, false, false, true, null, null, A).LiveTest, Is.True, "a development build may be one");
            Assert.That(LiveTest(" " + A + "\n" + A + "\r\n").Accounts, Is.EqualTo(A), "spaces and line breaks; one id twice is one");

            // no other build has the define or the accounts
            foreach (var other in new[] { Test(), Release(), ReleaseMode.Decide(false, true, false, true, null, null) })
            {
                Assert.That(other.LiveTest, Is.False);
                Assert.That(other.Accounts, Is.Null);
                Assert.Throws<InvalidOperationException>(() => ReleaseMode.WithDefines(new[] { BuildInfo.LiveTestDefine }, other),
                    other.ToString());
                Assert.That(other.ToString(), Does.Not.Contain("live-test"));
            }
            Assert.That(ReleaseMode.LiveTestVariable, Is.EqualTo("WA_LIVE_TEST_ACCOUNTS"), "what uwrun apk passes on (Tools/uwrun.sh)");
        }

        [Test]
        public void TheLiveTestBuildIsRefusedWithAnythingOfTheReleaseOrABadList()
        {
            Refused(() => ReleaseMode.Decide(true, false, false, false, null, null, A), "a live-test build is never a release");
            Refused(() => ReleaseMode.Decide(true, false, false, false, Code, Name, A), "a live-test build is never a release");
            Refused(() => ReleaseMode.Decide(false, false, false, false, Code, Name, A), "a live-test build is never a release");
            Refused(() => ReleaseMode.Decide(false, false, false, false, null, Name, A), "a live-test build is never a release");
            Refused(() => ReleaseMode.Decide(false, true, false, true, null, null, A), "the goldens APK, which is never a live-test build");
            Refused(() => ReleaseMode.Decide(false, false, true, false, null, null, A), "a fast test APK, which is never a live-test build");
            Refused(() => LiveTest(""), "WA_LIVE_TEST_ACCOUNTS: a live-test build names 1 to 4 test accounts, not 0");
            Refused(() => LiveTest(" , "), "not 0");
            Refused(() => LiveTest(string.Join(",", A, B, "11111111111111111111111111111111", "22222222222222222222222222222222",
                "33333333333333333333333333333333")), "not 5");
            Refused(() => LiveTest(A + ",0123456789ABCDEF0123456789ABCDEF"), "not an account id (32 lower-case hex digits)");
            Refused(() => LiveTest(A + ";" + B), "not an account id");
        }

        [Test]
        public void TheLiveTestBuildCarriesItsAccountsForThatBuildAlone()
        {
            Assert.That(File.Exists(ReleaseMode.AccountsAsset), Is.False, "never in the project (Tools/check_project.py)");
            Assert.That(ReleaseMode.AccountsAsset, Is.EqualTo("Assets/WolfArena/Resources/LiveTestAccounts.txt"));
            Assert.That(ReleaseMode.Apply(LiveTest(), saved), Does.StartWith("test build com.lonewolf.arena.unity " + BuildInfo.UnityVersionName
                + "-LIVETEST (versionCode " + BuildInfo.UnityVersionCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"));
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo(ProjectSetup.AndroidId));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(BuildInfo.UnityVersionName + "-LIVETEST"));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(BuildInfo.UnityVersionCode));
            Assert.That(File.ReadAllText(ReleaseMode.AccountsAsset), Is.EqualTo(A + "," + B + "\n"));
            var carried = Resources.Load<TextAsset>(BuildInfo.LiveTestAccountsResource);
            Assert.That(carried, Is.Not.Null, "what the build reads at its start (App's LiveTestStart)");
            Assert.That(BuildInfo.LiveTestAccountsProblem(carried.text, out string[] ids), Is.Null);
            Assert.That(ids, Is.EqualTo(new[] { A, B }));
            ReleaseMode.Restore(saved);
            Assert.That(File.Exists(ReleaseMode.AccountsAsset), Is.False, "taken away after the build");
            Assert.That(File.Exists(ReleaseMode.AccountsAsset + ".meta"), Is.False);
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(versionName));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(versionCode));
            ReleaseMode.Restore(saved);   // (twice: harmless)

            // the live-test build, then another build with the same Saved: the accounts go first
            ReleaseMode.Apply(LiveTest(), saved);
            Assert.That(File.Exists(ReleaseMode.AccountsAsset), Is.True);
            Assert.That(ReleaseMode.Apply(Test(), saved), Does.Contain("test build com.lonewolf.arena.unity " + BuildInfo.UnityVersionName + " "));
            Assert.That(File.Exists(ReleaseMode.AccountsAsset), Is.False, "a test build never carries them");
            ReleaseMode.Restore(saved);

            // accounts put in the project some other way: every other build is refused, nothing stamped
            File.WriteAllText(ReleaseMode.AccountsAsset, A + "\n");
            try
            {
                var e = Assert.Throws<InvalidOperationException>(() => ReleaseMode.Apply(Test(), saved));
                Assert.That(e.Message, Does.Contain("only the live-test build carries it"));
                Assert.That(e.Message, Does.Contain("nothing built"));
                Assert.That(saved.IsChanged, Is.False);
                e = Assert.Throws<InvalidOperationException>(() => ReleaseMode.Apply(Release(), saved));
                Assert.That(e.Message, Does.Contain("only the live-test build carries it"));
            }
            finally
            {
                foreach (string path in new[] { ReleaseMode.AccountsAsset, ReleaseMode.AccountsAsset + ".meta" })
                {
                    if (File.Exists(path))
                        File.Delete(path);
                }
            }
        }

        [Test]
        public void TheTestWorldBuildIsAnAppOfItsOwnWithItsDefineAndItsMarker()
        {
            var plan = TestWorld();
            Assert.That(plan.Release, Is.False);
            Assert.That(plan.LiveTest, Is.False);
            Assert.That(plan.TestWorld, Is.True);
            Assert.That(plan.Package, Is.EqualTo("com.lonewolf.arena.world"), "beside the test app and the game (and Unity's debug key: BuildTools)");
            Assert.That(plan.Label, Is.EqualTo("WOLF WORLD TEST"));
            Assert.That(plan.VersionName, Is.EqualTo(BuildInfo.UnityVersionName + "-TESTWORLD"));
            Assert.That(plan.VersionCode, Is.EqualTo(BuildInfo.UnityVersionCode));
            Assert.That(plan.Accounts, Is.Null);
            Assert.That(ReleaseMode.WithDefines(null, plan), Is.EqualTo(new[] { "WA_TEST_WORLD" }));
            Assert.That(ReleaseMode.WithDefines(new[] { ReleaseHardening.Define }, plan), Is.EqualTo(new[] { ReleaseHardening.Define, "WA_TEST_WORLD" }));
            Assert.That(ReleaseMode.WithDefines(new[] { "WA_TEST_WORLD" }, plan), Is.EqualTo(new[] { "WA_TEST_WORLD" }), "once");
            foreach (string never in new[] { BuildInfo.LiveWritesDefine, BuildInfo.LiveTestDefine })
                Assert.Throws<InvalidOperationException>(() => ReleaseMode.WithDefines(new[] { never }, plan), "never " + never);
            Assert.That(plan.ToString(), Does.Contain("live writes off"));
            Assert.That(plan.ToString(), Does.EndWith("test-world build (WA_TEST_WORLD): TEST WORLD - NOT FOR PLAYERS, named WOLF WORLD TEST, "
                + "its only server https://<host hidden>"));
            Assert.That(plan.ToString(), Does.Not.Contain(Gate).And.Not.Contain(WorldHost));
            Assert.That(ReleaseMode.Decide(false, false, false, true, null, null, null, World).TestWorld, Is.True, "a development build may be one");

            // no other build has the define, the name or a world
            foreach (var other in new[] { Test(), Release(), LiveTest(), ReleaseMode.Decide(false, true, false, true, null, null) })
            {
                Assert.That(other.TestWorld, Is.False);
                Assert.That(other.Label, Is.Null);
                Assert.Throws<InvalidOperationException>(() => ReleaseMode.WithDefines(new[] { "WA_TEST_WORLD" }, other), other.ToString());
                Assert.That(other.ToString(), Does.Not.Contain("test-world"));
            }
            Assert.That(ReleaseMode.TestWorldVariable, Is.EqualTo("WA_TEST_WORLD_FILE"), "what uwrun apk passes on (Tools/uwrun.sh): a file, never the address");
        }

        /// THE TEST-WORLD BUILD WITH MONEY (Tools/build_apk.sh --test-world <file> --test-money): the same app with one define and one
        /// mark in its version name more, asked for by "1" alone and never without a test world.
        [Test]
        public void TheTestWorldBuildsKindWithMoneyHasBothDefinesAndNoOtherBuildHasThem()
        {
            ReleaseMode.Plan Asked(string money, string world = World) => ReleaseMode.Decide(false, false, false, false, null, null, null, world, testMoney: money);
            var plan = Asked("1");
            Assert.That(plan.TestWorld && plan.TestMoney, Is.True);
            Assert.That(plan.Release || plan.LiveTest, Is.False);
            Assert.That(plan.Package + " " + plan.Label, Is.EqualTo("com.lonewolf.arena.world WOLF WORLD TEST"), "the same app: it takes the other kind's place on the phone");
            Assert.That(plan.VersionName, Is.EqualTo(BuildInfo.UnityVersionName + "-MONEY-TESTWORLD"));
            Assert.That(plan.VersionCode, Is.EqualTo(BuildInfo.UnityVersionCode));
            Assert.That(ReleaseMode.WithDefines(null, plan), Is.EqualTo(new[] { "WA_TEST_WORLD", "WA_TEST_WORLD_MONEY" }), "never one without the other");
            Assert.That(ReleaseMode.WithDefines(new[] { "WA_TEST_WORLD_MONEY", "WA_TEST_WORLD" }, plan), Is.EqualTo(new[] { "WA_TEST_WORLD_MONEY", "WA_TEST_WORLD" }), "once");
            Assert.That(plan.ToString(), Does.EndWith("test-world build (WA_TEST_WORLD): TEST WORLD: TEST COINS, WITH MONEY (WA_TEST_WORLD_MONEY), named WOLF WORLD TEST, "
                + "its only server https://<host hidden>").And.Contain("live writes off").And.Not.Contain(Gate).And.Not.Contain(WorldHost));
            // without the word the test-world build is what it was, and no other build ever has the define
            Assert.That(Asked(null).ToString(), Is.EqualTo(TestWorld().ToString()));
            foreach (var other in new[] { TestWorld(), Test(), Release(), LiveTest() })
            {
                Assert.That(other.TestMoney, Is.False);
                Assert.That(other.VersionName, Does.Not.Contain("MONEY"));
                Assert.Throws<InvalidOperationException>(() => ReleaseMode.WithDefines(new[] { "WA_TEST_WORLD_MONEY" }, other), other.ToString());
                Assert.That(ReleaseMode.WithDefines(null, other) ?? new string[0], Does.Not.Contain("WA_TEST_WORLD_MONEY"));
            }
            foreach (string value in new[] { "", "0", "true", "11" })
                Refused(() => Asked(value), "is \"1\" or not set");
            Refused(() => Asked("1", null), "without a test world");
            Refused(() => ReleaseMode.Decide(true, false, false, false, Code, Name, testMoney: "1"), "without a test world");
            Refused(() => ReleaseMode.Decide(false, false, false, false, null, null, A, testMoney: "1"), "without a test world");
            Refused(() => ReleaseMode.Decide(true, false, false, false, Code, Name, null, World, testMoney: "1"), "a test-world build is never a release");
            Refused(() => ReleaseMode.Decide(false, true, false, true, null, null, null, World, testMoney: "1"), "the goldens APK, which is never a test-world build");
            Assert.That(ReleaseMode.TestMoneyVariable, Is.EqualTo("WA_TEST_WORLD_WITH_MONEY"), "what uwrun apk passes on (Tools/build_apk.sh)");
        }

        [Test]
        public void TheTestWorldBuildIsRefusedWithAnythingElseOrABadAddress()
        {
            Refused(() => ReleaseMode.Decide(true, false, false, false, null, null, null, World), "a test-world build is never a release");
            Refused(() => ReleaseMode.Decide(true, false, false, false, Code, Name, null, World), "a test-world build is never a release");
            Refused(() => ReleaseMode.Decide(false, false, false, false, Code, null, null, World), "a test-world build is never a release");
            Refused(() => ReleaseMode.Decide(false, false, false, false, null, Name, null, World), "a test-world build is never a release");
            Refused(() => ReleaseMode.Decide(false, false, false, false, null, null, A, World), "a test-world build is never the live-test build");
            Refused(() => ReleaseMode.Decide(false, false, false, false, null, null, "", World), "a test-world build is never the live-test build");
            Refused(() => ReleaseMode.Decide(false, true, false, true, null, null, null, World), "the goldens APK, which is never a test-world build");
            Refused(() => ReleaseMode.Decide(false, false, true, false, null, null, null, World), "a fast test APK, which is never a test-world build");
            // (the rule whole: Tests/Core/TestWorldUrlTests)
            Refused(() => TestWorld(""), "WA_TEST_WORLD_FILE: there is no address");
            Refused(() => TestWorld(World + "\n" + World + "\n"), "more than one line");
            Refused(() => TestWorld("http://" + WorldHost + "/" + Gate), "does not start with https://");
            Refused(() => TestWorld(World + "/v1"), "more than one part after its host");
            Refused(() => TestWorld("https://" + TestWorldUrl.LIVE_HOSTS[0] + "/" + Gate), "a live server's");
        }

        [Test]
        public void TheTestWorldBuildCarriesItsAddressAndItsNameForThatBuildAlone()
        {
            Assert.That(File.Exists(ReleaseMode.AddressAsset), Is.False, "never in the project (Tools/check_project.py)");
            Assert.That(ReleaseMode.AddressAsset, Is.EqualTo("Assets/WolfArena/Resources/TestWorldAddress.txt"));
            string said = ReleaseMode.Apply(TestWorld(), saved);
            Assert.That(said, Does.StartWith("test build com.lonewolf.arena.world " + BuildInfo.UnityVersionName + "-TESTWORLD (versionCode "
                + BuildInfo.UnityVersionCode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"));
            Assert.That(said, Does.Not.Contain(Gate).And.Not.Contain(WorldHost));
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo("com.lonewolf.arena.world"));
            Assert.That(PlayerSettings.productName, Is.EqualTo("WOLF WORLD TEST"));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(BuildInfo.UnityVersionName + "-TESTWORLD"));
            Assert.That(PlayerSettings.Android.bundleVersionCode, Is.EqualTo(BuildInfo.UnityVersionCode));
            Assert.That(File.ReadAllText(ReleaseMode.AddressAsset), Is.EqualTo(World + "\n"));
            var carried = Resources.Load<TextAsset>(BuildInfo.TestWorldResource);
            Assert.That(carried, Is.Not.Null, "what the build reads at its start (App's TestWorldStart)");
            Assert.That(TestWorldUrl.Problem(carried.text, out string host, out string gate), Is.Null);
            Assert.That(host + " " + gate, Is.EqualTo(WorldHost + " " + Gate));
            ReleaseMode.Restore(saved);
            Assert.That(File.Exists(ReleaseMode.AddressAsset), Is.False, "taken away after the build");
            Assert.That(File.Exists(ReleaseMode.AddressAsset + ".meta"), Is.False);
            Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo(identifier));
            Assert.That(PlayerSettings.productName, Is.EqualTo(label));
            Assert.That(PlayerSettings.bundleVersion, Is.EqualTo(versionName));
            ReleaseMode.Restore(saved);   // (twice: harmless)

            // the test-world build, then another one with the same Saved: its address and its name go first
            foreach (var next in new[] { Test(), LiveTest() })
            {
                ReleaseMode.Apply(TestWorld(), saved);
                Assert.That(File.Exists(ReleaseMode.AddressAsset), Is.True);
                ReleaseMode.Apply(next, saved);
                Assert.That(File.Exists(ReleaseMode.AddressAsset), Is.False, next + " never carries it");
                Assert.That(PlayerSettings.productName, Is.EqualTo(label), next.ToString());
                Assert.That(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android), Is.EqualTo(ProjectSetup.AndroidId));
                ReleaseMode.Restore(saved);
                Assert.That(File.Exists(ReleaseMode.AccountsAsset), Is.False);
            }

            // an address put in the project some other way: every other build is refused, nothing stamped
            File.WriteAllText(ReleaseMode.AddressAsset, World + "\n");
            try
            {
                foreach (var other in new[] { Test(), Release(), LiveTest() })
                {
                    var e = Assert.Throws<InvalidOperationException>(() => ReleaseMode.Apply(other, saved), other.ToString());
                    Assert.That(e.Message, Does.Contain("only the test-world build carries it").And.EndWith("nothing built"));
                    Assert.That(e.Message, Does.Not.Contain(Gate).And.Not.Contain(WorldHost));
                    Assert.That(saved.IsChanged, Is.False);
                    Assert.That(PlayerSettings.productName, Is.EqualTo(label));
                }
            }
            finally
            {
                foreach (string path in new[] { ReleaseMode.AddressAsset, ReleaseMode.AddressAsset + ".meta" })
                {
                    if (File.Exists(path))
                        File.Delete(path);
                }
            }
        }

        [Test]
        public void TheReleaseNeedsItsTextsAndItsOfficer()
        {
            ReleaseMode.Plan Asked(string who, Func<string, string> fault) => ReleaseMode.Decide(true, false, false, false, Code, Name, officer: who, papersFault: fault);
            Assert.That(Asked(Officer, _ => "").ToString(), Does.StartWith("release build ").And.Not.Contain("Asha").And.Not.Contain("Example"));
            string given = null;
            Refused(() => Asked(Officer, who => { given = who; return "the texts are still a draft"; }), "a release cannot go out: the texts are still a draft");
            Assert.That(given, Is.EqualTo(Officer));
            // the game's own answer (Login.ReleaseFault; its cases: LegalTextsTests): never without the officer, and it never names him
            var e = Assert.Throws<InvalidOperationException>(() => Asked(null, null));
            Assert.That(e.Message, Does.StartWith("a release cannot go out: the PRIVACY POLICY").And.EndWith("nothing built"));
            // no other build asks for either
            Assert.That(Test().Release || LiveTest().Release || TestWorld().Release, Is.False);
        }

        [Test]
        public void TheReleaseCarriesItsOfficersNameForThatBuildAlone()
        {
            Assert.That(ReleaseMode.OfficerAsset, Is.EqualTo("Assets/WolfArena/Resources/LegalOfficer.txt"));
            Assert.That(File.Exists(ReleaseMode.OfficerAsset), Is.False, "never in the project (Tools/check_project.py)");
            Assert.That(ReleaseMode.Apply(Release(), saved), Does.Not.Contain("Asha"));
            Assert.That(File.ReadAllText(ReleaseMode.OfficerAsset), Is.EqualTo(Officer + "\n"));
            Assert.That(Resources.Load<TextAsset>("LegalOfficer").text.Trim(), Is.EqualTo(Officer), "what its texts name (UI's Login.Officer)");
            ReleaseMode.Restore(saved);
            foreach (string path in new[] { ReleaseMode.OfficerAsset, ReleaseMode.OfficerAsset + ".meta" })
                Assert.That(File.Exists(path), Is.False, "taken away after the build");
            Assert.That(Resources.Load<TextAsset>("LegalOfficer"), Is.Null);

            // a name put in the project some other way: every other build is refused, nothing stamped
            File.WriteAllText(ReleaseMode.OfficerAsset, Officer + "\n");
            try
            {
                foreach (var other in new[] { Test(), LiveTest(), TestWorld() })
                {
                    var e = Assert.Throws<InvalidOperationException>(() => ReleaseMode.Apply(other, saved), other.ToString());
                    Assert.That(e.Message, Does.Contain("only the release build carries it").And.EndWith("nothing built").And.Not.Contain("Asha"));
                    Assert.That(saved.IsChanged, Is.False);
                }
            }
            finally
            {
                foreach (string path in new[] { ReleaseMode.OfficerAsset, ReleaseMode.OfficerAsset + ".meta" })
                {
                    if (File.Exists(path))
                        File.Delete(path);
                }
            }
        }

        [Test]
        public void TheOfficersNameComesFromTheWebsitesPrivateFile()
        {
            string file = Path.GetTempFileName();
            try
            {
                Assert.That(ReleaseMode.OfficerName(null), Is.Null, "not set: every other build");
                File.WriteAllText(file, "{\"complaints_officer\": \" Asha Example \", \"seller\": {\"name\": \"Example Trader\"}}\n");
                Assert.That(ReleaseMode.OfficerName(file), Is.EqualTo(Officer), "the file's other words are the website's");
                foreach (string text in new[] { "", "Asha Example", "{\"complaints_officer\": ", "{\"seller\": {\"name\": \"Asha Trader\"}}", "{\"complaints_officer\": \"\"}",
                             "{\"complaints_officer\": \"Asha\\nExample\"}" })
                {
                    File.WriteAllText(file, text);
                    var e = Assert.Throws<InvalidOperationException>(() => ReleaseMode.OfficerName(file), text);
                    Assert.That(e.Message, Does.StartWith("WA_RELEASE_OFFICER_FILE must name the website's private.json").And.EndWith("nothing built").And.Not.Contain("Asha"));
                }
            }
            finally
            {
                File.Delete(file);
            }
            foreach (string bad in new[] { "", file })
                Assert.That(Assert.Throws<InvalidOperationException>(() => ReleaseMode.OfficerName(bad)).Message, Does.Contain("there is no such file"));
        }

        [Test]
        public void TheWorldsAddressComesFromAFileAndNothingElse()
        {
            string file = Path.GetTempFileName();
            try
            {
                Assert.That(ReleaseMode.TestWorldText(null), Is.Null, "not set: every other build");
                File.WriteAllText(file, World + "\n");
                Assert.That(ReleaseMode.TestWorldText(file), Is.EqualTo(World + "\n"));
                File.WriteAllText(file, "");
                Assert.That(ReleaseMode.TestWorldText(file), Is.EqualTo(""), "asked for, without an address: Decide refuses it");
                File.WriteAllText(file, new string('a', (int)ReleaseMode.AddressFileMost + 1));
                foreach (string bad in new[] { file, "", World, file + ".gone" })
                {
                    var e = Assert.Throws<InvalidOperationException>(() => ReleaseMode.TestWorldText(bad));
                    Assert.That(e.Message, Does.StartWith("WA_TEST_WORLD_FILE names").And.EndWith("nothing built"));
                    Assert.That(e.Message, Does.Not.Contain(Gate).And.Not.Contain(WorldHost));
                }
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
