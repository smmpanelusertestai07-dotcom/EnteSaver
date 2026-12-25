// The sp-release lane: Assets/WolfArena/Scripts/Editor/ReleaseMode.cs. THE ONE RELEASE SWITCH (PLAN 2.11; Tools/AGENTS.txt:
// RELEASE BUILD). The project in git always holds the test app: package com.lonewolf.arena.unity (ProjectSetup.AndroidId,
// which ProjectSetup.Check holds), and nothing in it ever turns a build into the real game. BuildTools stamps each APK
// build, after ProjectSetup.Check and for that build only (Restore puts the settings back, as PrepareFast, GoldenBuild and
// ReleaseHardening do), with what Decide says:
//   - a TEST build (every build but the one below): the test app's package, BuildInfo.UnityVersionName and
//     UnityVersionCode (1000 + n: whatever version the stored ProjectSettings hold, so a test build's code is always the
//     current one: two builds never share a code, BuildInfoTests), and never the live-writes define;
//   - a RELEASE build: only when the release keys' file is in the project (BuildKeys.Release.cs, which uwrun writes into
//     its build slot alone, from Tools/build_apk.sh --release's pipe: THE RELEASE FENCE) AND build_apk.sh --release gave
//     the version (WA_RELEASE_VERSION_CODE and WA_RELEASE_VERSION_NAME, which uwrun passes on with the keys alone):
//     package com.lonewolf.arena (BuildInfo.ReleasePackage), that versionCode (above every code the game went out with,
//     at most 1000: BuildInfo.ReleaseCodeProblem) and version name (BuildInfo.ReleaseNameProblem), and the scripting define
//     BuildInfo.LiveWritesDefine (WA_LIVE_WRITES), the only thing that turns ServerConfig.LiveWrites on (PLAN 2.6).
//   A release also needs its PRIVACY POLICY and TERMS OF USE finished (Login.ReleaseFault: its maker's yes to them, the game's
//   name, its website and mail address) and carries the name of the grievance officer (OfficerAsset, written for that build and
//   taken away after): from the website's own server/site/private.json, whose path WA_RELEASE_OFFICER_FILE gives
//   (OfficerVariable). It is a person's name and the repository is public: it is in no line of a log, a message or a plan
//   here, and in no other build.
// Everything else is refused before anything is built: a release version without the keys, the keys without a release
// version (or with one BuildInfo refuses), the keys in the goldens APK, a fast test APK or a development build. The version
// the game REPORTS to the server stays BuildInfo.Version / VersionCode (1.14.1 / 32) in every build, the release too (the
// owner's decision (c) of 17 Dec): the Android versionCode is a separate number.
// THE LIVE-TEST BUILD (plan S28; WolfArena.Server.LiveTestBuild has its rules) is a TEST build in every way but three: only
// when Tools/build_apk.sh --live-test --accounts <ids> asked for it (WA_LIVE_TEST_ACCOUNTS, which uwrun apk passes on for that
// build alone: LiveTestVariable), it gets the scripting define BuildInfo.LiveTestDefine (WA_LIVE_TEST, the only thing that
// turns ServerConfig.LiveTest on), its version name ends in BuildInfo.LiveTestSuffix (the marker wa-dl's pack step refuses),
// and it carries its test accounts (AccountsAsset, written for that build and taken away after). Never with the release keys
// or a release version, never the goldens APK or a fast test APK, never the live-writes define [sp-release].
// THE TEST-WORLD BUILD (WolfArena.Server.TestWorldBuild has its rules): the one test APK whose servers are a private test
// world of ours and nothing else. Only when Tools/build_apk.sh --test-world <file> asked for it (WA_TEST_WORLD_FILE, the
// file with the world's address, which uwrun apk passes on for that build alone: TestWorldVariable) it gets the scripting
// define BuildInfo.TestWorldDefine (WA_TEST_WORLD, the only thing that turns ServerConfig.TestWorld on), is an app of its
// own (BuildInfo.TestWorldPackage, on the phone BuildInfo.TestWorldLabel), its version name ends in
// BuildInfo.TestWorldSuffix, and it carries its world's address (AddressAsset, written for that build and taken away
// after). The address is a secret: it is in no line of a log, a message or a plan here, and the variable names a file
// because Unity and Gradle print environment values when a build fails. Never with anything of the release or the
// live-test build, never the goldens APK, a fast test APK or one without frame pacing.
// ITS SECOND KIND, WITH MONEY: the same build with one define more, BuildInfo.TestWorldMoneyDefine, and BuildInfo.TestWorldMoneyMark
// in its version name: only when Tools/build_apk.sh --test-world <file> --test-money asked for it (TestMoneyVariable), and never
// without a test world: that build's money calls go to its own world's test coins, and there are no others.
// Tests: Tests/Editor/ReleaseModeTests.cs (Unity), Tests/Core/BuildInfoTests.cs and Dotnet/WolfArena.PlayerBuild.Tests,
// Dotnet/WolfArena.ReleaseBuild.Tests (dotnet); Tools/test_build_apk.sh, test_uwrun.sh and test_release_fence.sh (the fence).
using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using WolfArena.Core;
using WolfArena.UI;

namespace WolfArena.EditorTools
{
    /// <summary>The package, version and live-writes define of each APK build: see the file's head.</summary>
    public static class ReleaseMode
    {
        /// <summary>The release's Android versionCode, from Tools/build_apk.sh --release --version-code (through uwrun, with the keys alone).</summary>
        public const string CodeVariable = "WA_RELEASE_VERSION_CODE";

        /// <summary>The release's Android version name, from Tools/build_apk.sh --release --version-name (as CodeVariable).</summary>
        public const string NameVariable = "WA_RELEASE_VERSION_NAME";

        /// <summary>
        /// The live-test build's test accounts, from Tools/build_apk.sh --live-test --accounts (through uwrun apk, for that
        /// build alone): set, the build is the live-test build (the file's head) [sp-release].
        /// </summary>
        public const string LiveTestVariable = "WA_LIVE_TEST_ACCOUNTS";

        /// <summary>
        /// The text the live-test build carries (BuildInfo.LiveTestAccountsResource under a Resources folder): its test
        /// accounts, one line of ids joined by ",". Apply writes it for that build, Restore takes it away, and every other
        /// build is refused while it is there (Tools/check_project.py refuses it in the worktree) [sp-release].
        /// </summary>
        public const string AccountsAsset = "Assets/WolfArena/Resources/" + BuildInfo.LiveTestAccountsResource + ".txt";

        /// <summary>
        /// The file with the test world's address, from Tools/build_apk.sh --test-world (through uwrun apk, for that build
        /// alone): set, the build is the test-world build (the file's head). A path, never the address itself.
        /// </summary>
        public const string TestWorldVariable = "WA_TEST_WORLD_FILE";

        /// <summary>
        /// "1": the test-world build is the kind with money, from Tools/build_apk.sh --test-world with --test-money (through
        /// uwrun apk, for that build alone); not set: without. Refused for every other build.
        /// </summary>
        public const string TestMoneyVariable = "WA_TEST_WORLD_WITH_MONEY";

        /// <summary>
        /// The text the test-world build carries (BuildInfo.TestWorldResource under a Resources folder): its world's
        /// address, one line. As AccountsAsset: written by Apply for that build, taken away by Restore, never in the project.
        /// </summary>
        public const string AddressAsset = "Assets/WolfArena/Resources/" + BuildInfo.TestWorldResource + ".txt";

        /// <summary>A file with an address is no longer than this (bytes).</summary>
        public const long AddressFileMost = 4096;

        /// <summary>
        /// The website's server/site/private.json, which names the grievance officer ("complaints_officer"): whoever makes the
        /// release sets it for Tools/build_apk.sh --release. A path, never the name itself.
        /// </summary>
        public const string OfficerVariable = "WA_RELEASE_OFFICER_FILE";

        /// <summary>
        /// The text the release carries (Login.OFFICER_RESOURCE under a Resources folder): the grievance officer's name, one
        /// line. As AddressAsset: written by Apply for that build, taken away by Restore, never in the project.
        /// </summary>
        public const string OfficerAsset = "Assets/WolfArena/Resources/" + Login.OFFICER_RESOURCE + ".txt";

        /// <summary>What one build is stamped with (Decide).</summary>
        public sealed class Plan
        {
            /// <summary>The real game's release build (the release package and the live-writes define), or a test build.</summary>
            public readonly bool Release;

            /// <summary>The Android package the build is made with (a goldens APK's own comes from GoldenBuild after this).</summary>
            public readonly string Package;

            /// <summary>The APK's Android version name.</summary>
            public readonly string VersionName;

            /// <summary>The APK's Android versionCode.</summary>
            public readonly int VersionCode;

            /// <summary>The live-test build (a test build with the live-test define and its test accounts) [sp-release].</summary>
            public readonly bool LiveTest;

            /// <summary>The live-test build's test accounts, joined by "," (null for every other build) [sp-release].</summary>
            public readonly string Accounts;

            /// <summary>The test-world build (an app of its own with the test-world define and its world's address).</summary>
            public readonly bool TestWorld;

            /// <summary>The test-world build's second kind, with money (false for every other build).</summary>
            public readonly bool TestMoney;

            /// <summary>The test-world build's address, one line (null for every other build). A secret: in no text of the plan.</summary>
            internal readonly string Address;

            /// <summary>The release's grievance officer (null for every other build). A person's name: in no text of the plan.</summary>
            internal readonly string Officer;

            /// <summary>The app's name on the phone: the test-world build's own, null for the project's (every other build).</summary>
            public string Label => TestWorld ? BuildInfo.TestWorldLabel : null;

            internal Plan(bool release, string package, string versionName, int versionCode, bool liveTest = false, string accounts = null,
                string address = null, string officer = null, bool testMoney = false)
            {
                Release = release;
                Package = package;
                VersionName = versionName;
                VersionCode = versionCode;
                LiveTest = liveTest;
                Accounts = accounts;
                TestWorld = address != null;
                TestMoney = TestWorld && testMoney;
                Address = address;
                Officer = officer;
            }

            /// <summary>One line for the build's summary.</summary>
            public override string ToString()
            {
                return (Release ? "release build " : "test build ") + Package + " " + VersionName + " (versionCode "
                    + VersionCode.ToString(CultureInfo.InvariantCulture) + ")"
                    + (Release ? ", live writes on (" + BuildInfo.LiveWritesDefine + ")" : ", live writes off")
                    + (LiveTest ? ", live-test build (" + BuildInfo.LiveTestDefine + "): " + BuildInfo.LiveTestBanner + ", "
                        + Accounts.Split(',').Length.ToString(CultureInfo.InvariantCulture) + " test account(s)" : "")
                    + (TestWorld ? ", test-world build (" + BuildInfo.TestWorldDefine + "): " + (TestMoney ? BuildInfo.TestWorldMoneyBanner + ", WITH MONEY ("
                        + BuildInfo.TestWorldMoneyDefine + ")" : BuildInfo.TestWorldBanner) + ", named "
                        + Label + ", its only server https://<host hidden>" : "");
            }
        }

        /// <summary>
        /// The plan of one build: `keysInProject` the release keys' file is in the project (the slot), `goldens` the goldens
        /// APK, `fast` a fast test APK, `development` a development build, `codeText` and `name` the values of CodeVariable
        /// and NameVariable (null or "" when not set), `liveTestAccounts` LiveTestVariable's (null when not set: set, even
        /// empty, it asks for the live-test build), `testWorld` the text of TestWorldVariable's file (TestWorldText: null when
        /// not set, else it asks for the test-world build), `officer` the name OfficerVariable's file gives (OfficerName; only a
        /// release asks for it), `papersFault` what still stops a release because of its two texts (null: Login.ReleaseFault;
        /// tests give their own), `testMoney` TestMoneyVariable's (null when not set, "1" for the test-world build's kind with
        /// money). Throws, with what to do, for every build the file's head refuses.
        /// </summary>
        public static Plan Decide(bool keysInProject, bool goldens, bool fast, bool development, string codeText, string name,
            string liveTestAccounts = null, string testWorld = null, string officer = null, Func<string, string> papersFault = null,
            string testMoney = null)
        {
            if (testMoney != null && testMoney != "1")
                throw new InvalidOperationException(TestMoneyVariable + " is \"1\" or not set (only Tools/build_apk.sh --test-world <file> --test-money sets it): nothing built");
            if (testMoney != null && testWorld == null)
            {
                throw new InvalidOperationException(TestMoneyVariable + " without a test world (" + TestWorldVariable + "): only a test-world "
                    + "build has a kind with money: nothing built");
            }
            bool asked = !string.IsNullOrEmpty(codeText) || !string.IsNullOrEmpty(name);
            if (testWorld != null)
                return TestWorldPlan(keysInProject, goldens, fast, asked, liveTestAccounts != null, testWorld, testMoney != null);
            if (liveTestAccounts != null)
                return LiveTestPlan(keysInProject, goldens, fast, asked, liveTestAccounts);
            if (!keysInProject)
            {
                if (asked)
                {
                    throw new InvalidOperationException("a release version (" + CodeVariable + ", " + NameVariable + ") is only for a "
                        + "release build, which Tools/build_apk.sh --release makes (it gives the version with the release keys): "
                        + "nothing built");
                }
                return new Plan(false, ProjectSetup.AndroidId, BuildInfo.UnityVersionName, BuildInfo.UnityVersionCode);
            }
            if (goldens)
                throw new InvalidOperationException("the release keys are in the project, and the goldens APK is never a release: nothing built");
            if (fast)
                throw new InvalidOperationException("the release keys are in the project, and a fast test APK is never a release: nothing built");
            if (development)
                throw new InvalidOperationException("the release keys are in the project, and a release is never a development build: nothing built");
            if (!asked)
            {
                throw new InvalidOperationException("the release keys are in the project but no release version was given (" + CodeVariable
                    + ", " + NameVariable + "): only Tools/build_apk.sh --release --version-code <n> --version-name <x.y.z> makes a "
                    + "release: nothing built");
            }
            if (!BuildInfo.TryParseVersionCode(codeText, out int code))
            {
                throw new InvalidOperationException(CodeVariable + " must be the release's Android versionCode (digits only), not '"
                    + (codeText ?? "") + "': nothing built");
            }
            string why = BuildInfo.ReleaseCodeProblem(code) ?? BuildInfo.ReleaseNameProblem(name);
            if (why != null)
                throw new InvalidOperationException(why + ": nothing built");
            why = (papersFault ?? Login.ReleaseFault)(officer);
            if (!string.IsNullOrEmpty(why))
                throw new InvalidOperationException("a release cannot go out: " + why + ": nothing built");
            return new Plan(true, BuildInfo.ReleasePackage, name, code, officer: officer.Trim());
        }

        // THE LIVE-TEST BUILD [sp-release]: the test app's package and code, the version name with the marker, its accounts
        static Plan LiveTestPlan(bool keysInProject, bool goldens, bool fast, bool releaseAsked, string accounts)
        {
            if (keysInProject)
                throw new InvalidOperationException("the release keys are in the project, and a live-test build is never a release: nothing built");
            if (releaseAsked)
            {
                throw new InvalidOperationException("a release version (" + CodeVariable + ", " + NameVariable + ") with test accounts ("
                    + LiveTestVariable + "): a live-test build is never a release: nothing built");
            }
            if (goldens)
                throw new InvalidOperationException("test accounts (" + LiveTestVariable + ") for the goldens APK, which is never a live-test build: nothing built");
            if (fast)
                throw new InvalidOperationException("test accounts (" + LiveTestVariable + ") for a fast test APK, which is never a live-test build: nothing built");
            string why = BuildInfo.LiveTestAccountsProblem(accounts, out string[] ids);
            if (why != null)
            {
                throw new InvalidOperationException(LiveTestVariable + ": " + why + " (only Tools/build_apk.sh --live-test --accounts "
                    + "<id>,<id> makes a live-test build): nothing built");
            }
            return new Plan(false, ProjectSetup.AndroidId, BuildInfo.UnityVersionName + BuildInfo.LiveTestSuffix, BuildInfo.UnityVersionCode,
                true, string.Join(",", ids));
        }

        // THE TEST-WORLD BUILD: an app of its own, the test builds' code, the version name with its marker, its world's address
        static Plan TestWorldPlan(bool keysInProject, bool goldens, bool fast, bool releaseAsked, bool liveTestAsked, string address, bool money)
        {
            string world = "a test world (" + TestWorldVariable + ")";
            if (keysInProject)
                throw new InvalidOperationException("the release keys are in the project, and a test-world build is never a release: nothing built");
            if (releaseAsked)
            {
                throw new InvalidOperationException("a release version (" + CodeVariable + ", " + NameVariable + ") with " + world
                    + ": a test-world build is never a release: nothing built");
            }
            if (liveTestAsked)
            {
                throw new InvalidOperationException("test accounts (" + LiveTestVariable + ") with " + world
                    + ": a test-world build is never the live-test build: nothing built");
            }
            if (goldens)
                throw new InvalidOperationException(world + " for the goldens APK, which is never a test-world build: nothing built");
            if (fast)
                throw new InvalidOperationException(world + " for a fast test APK, which is never a test-world build: nothing built");
            string why = TestWorldUrl.Problem(address, out string host, out string gate);   // (never with the address in it)
            if (why != null)
            {
                throw new InvalidOperationException(TestWorldVariable + ": " + why + " (only Tools/build_apk.sh --test-world <file> "
                    + "makes a test-world build): nothing built");
            }
            return new Plan(false, BuildInfo.TestWorldPackage, BuildInfo.UnityVersionName + (money ? BuildInfo.TestWorldMoneyMark : "") + BuildInfo.TestWorldSuffix,
                BuildInfo.UnityVersionCode, address: "https://" + host + "/" + gate, testMoney: money);
        }

        /// <summary>
        /// The text of the file `path` (TestWorldVariable's value) names; null when it is null (not set: every build but the
        /// test-world build). Throws when there is no such file or it is no address's (longer than AddressFileMost).
        /// </summary>
        public static string TestWorldText(string path)
        {
            if (path == null)
                return null;
            if (path.Length == 0 || !File.Exists(path))
                throw new InvalidOperationException(TestWorldVariable + " names no file (only Tools/build_apk.sh --test-world <file> sets it): nothing built");
            if (new FileInfo(path).Length > AddressFileMost)
                throw new InvalidOperationException(TestWorldVariable + " names a file that is longer than an address: nothing built");
            return File.ReadAllText(path);
        }

        [Serializable]
        sealed class PrivateFile
        {
            public string complaints_officer = "";
        }

        /// <summary>
        /// The grievance officer's name out of the file `path` (OfficerVariable's value) names, the website's private.json; null
        /// when it is null (not set). Throws, with none of its words, when there is no such file or it is not that file.
        /// </summary>
        public static string OfficerName(string path)
        {
            if (path == null)
                return null;
            const string must = OfficerVariable + " must name the website's private.json (server/SITE.txt, section 3)";
            if (path.Length == 0 || !File.Exists(path))
                throw new InvalidOperationException(must + ", and there is no such file: nothing built");
            PrivateFile file = null;
            try
            {
                file = JsonUtility.FromJson<PrivateFile>(File.ReadAllText(path));
            }
            catch (ArgumentException)
            {
                // (not JSON: said below, without a word of the file)
            }
            string name = file?.complaints_officer?.Trim();
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(new[] { '\n', '\r', '{', '}' }) >= 0)
                throw new InvalidOperationException(must + ", with the name in \"complaints_officer\": nothing built");
            return name;
        }

        /// <summary>What Apply changed, for Restore.</summary>
        public sealed class Saved
        {
            internal string Identifier;
            internal string Label;
            internal string VersionName;
            internal int VersionCode;
            internal bool Changed;
            internal string Carried;   // the text the build carries, when Apply wrote it: AccountsAsset, AddressAsset or OfficerAsset (null: none)

            /// <summary>Whether Apply changed the settings (and Restore has not put them back yet).</summary>
            public bool IsChanged => Changed;
        }

        /// <summary>
        /// Stamps the build's package, version name and versionCode, for the live-test build writes its accounts
        /// (AccountsAsset), for the release the grievance officer's name (OfficerAsset), and gives the test-world build its name
        /// on the phone and its world's address (AddressAsset); Restore puts it all back. Says what it set. Any other build is
        /// refused while one of the three is there.
        /// </summary>
        public static string Apply(Plan plan, Saved saved)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            if (saved == null)
                throw new ArgumentNullException(nameof(saved));
            TakeAway(saved);   // (an earlier Apply with this Saved)
            if (!plan.LiveTest)
                RefuseCarried(AccountsAsset, "live-test");
            if (!plan.TestWorld)
                RefuseCarried(AddressAsset, "test-world");
            if (!plan.Release)
                RefuseCarried(OfficerAsset, "release");
            if (!saved.Changed)
            {
                saved.Identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
                saved.Label = PlayerSettings.productName;
                saved.VersionName = PlayerSettings.bundleVersion;
                saved.VersionCode = PlayerSettings.Android.bundleVersionCode;
                saved.Changed = true;
            }
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, plan.Package);
            PlayerSettings.productName = plan.Label ?? saved.Label;   // (Android's name of the app)
            PlayerSettings.bundleVersion = plan.VersionName;
            PlayerSettings.Android.bundleVersionCode = plan.VersionCode;
            if (plan.LiveTest)
                Carry(AccountsAsset, plan.Accounts, saved);
            if (plan.TestWorld)
                Carry(AddressAsset, plan.Address, saved);
            if (plan.Release)
                Carry(OfficerAsset, plan.Officer, saved);
            return plan.ToString();
        }

        // the text the build carries (one line, no BOM: what it reads at its start, BuildInfo's two Resources names, Login's one)
        static void Carry(string asset, string text, Saved saved)
        {
            saved.Carried = asset;
            Directory.CreateDirectory(Path.GetDirectoryName(asset));
            File.WriteAllText(asset, text + "\n", new UTF8Encoding(false));
            AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        // a text that came into the project some other way: every build but its own is refused
        static void RefuseCarried(string asset, string build)
        {
            if (File.Exists(asset))
            {
                throw new InvalidOperationException(asset + " is in the project, and only the " + build + " build carries it "
                    + "(the release mode writes it for that build and takes it away after): nothing built");
            }
        }

        /// <summary>Puts back what Apply changed (the slot's settings are the worktree's again). Twice is harmless.</summary>
        public static void Restore(Saved saved)
        {
            if (saved == null)
                return;
            TakeAway(saved);
            if (!saved.Changed)
                return;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, saved.Identifier);
            PlayerSettings.productName = saved.Label;
            PlayerSettings.bundleVersion = saved.VersionName;
            PlayerSettings.Android.bundleVersionCode = saved.VersionCode;
            saved.Changed = false;
        }

        // the text a build carried goes with it (when Apply wrote it): no later build of the slot finds it
        static void TakeAway(Saved saved)
        {
            string asset = saved.Carried;
            if (asset == null)
                return;
            saved.Carried = null;
            if (AssetDatabase.DeleteAsset(asset))
                return;
            foreach (string path in new[] { asset, asset + ".meta" })
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        /// <summary>
        /// The build's scripting defines (`defines` may be null) with the live-writes define added for a release (once), the
        /// live-test define for the live-test build, the test-world define for the test-world build (once; its kind with
        /// money: that kind's define after it), and as they are
        /// for any other test build. A test build whose defines already hold the live-writes define, or a build whose defines
        /// hold the live-test or the test-world define of another, is refused (no other code adds them).
        /// </summary>
        public static string[] WithDefines(string[] defines, Plan plan)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            bool has = Has(defines, BuildInfo.LiveWritesDefine);
            if (Has(defines, BuildInfo.LiveTestDefine) && !plan.LiveTest)
                throw new InvalidOperationException("the build's scripting defines hold " + BuildInfo.LiveTestDefine + " (only the live-test build has it): nothing built");
            if (Has(defines, BuildInfo.TestWorldDefine) && !plan.TestWorld)
                throw new InvalidOperationException("the build's scripting defines hold " + BuildInfo.TestWorldDefine + " (only the test-world build has it): nothing built");
            if (Has(defines, BuildInfo.TestWorldMoneyDefine) && !plan.TestMoney)
                throw new InvalidOperationException("the build's scripting defines hold " + BuildInfo.TestWorldMoneyDefine + " (only the test-world build with money has it): nothing built");
            if (!plan.Release)
            {
                if (has)
                    throw new InvalidOperationException("a test build's scripting defines hold " + BuildInfo.LiveWritesDefine + " (only a release has it): nothing built");
                string own = plan.LiveTest ? BuildInfo.LiveTestDefine : plan.TestWorld ? BuildInfo.TestWorldDefine : null;
                if (own != null && !Has(defines, own))
                    defines = Added(defines, own);
                return plan.TestMoney && !Has(defines, BuildInfo.TestWorldMoneyDefine) ? Added(defines, BuildInfo.TestWorldMoneyDefine) : defines;
            }
            return has ? defines : Added(defines, BuildInfo.LiveWritesDefine);
        }

        static bool Has(string[] defines, string define) => defines != null && Array.IndexOf(defines, define) >= 0;

        /// <summary>The build's scripting defines (`defines` may be null) with `define` after them.</summary>
        internal static string[] Added(string[] defines, string define)
        {
            if (defines == null || defines.Length == 0)
                return new[] { define };
            var all = new string[defines.Length + 1];
            Array.Copy(defines, all, defines.Length);
            all[defines.Length] = define;
            return all;
        }

        /// <summary>Whether a project's scripting define symbols (";"-separated, as PlayerSettings gives them) hold the live-writes define.</summary>
        public static bool HoldsLiveWrites(string symbols) => HoldsDefine(symbols, BuildInfo.LiveWritesDefine);

        /// <summary>
        /// Whether a project's scripting define symbols hold `define` (exactly: ordinal, whole names); ProjectSetup.Check
        /// asks it for the live-writes, the live-test and the two test-world defines, which no project holds.
        /// </summary>
        public static bool HoldsDefine(string symbols, string define)
        {
            if (string.IsNullOrEmpty(symbols) || string.IsNullOrEmpty(define))
                return false;
            foreach (string symbol in symbols.Split(';', ',', ' '))
            {
                if (string.Equals(symbol.Trim(), define, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }
    }
}
