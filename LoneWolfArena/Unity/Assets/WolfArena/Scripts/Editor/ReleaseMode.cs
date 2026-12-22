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
// Tests: Tests/Editor/ReleaseModeTests.cs (Unity), Tests/Core/BuildInfoTests.cs and Dotnet/WolfArena.PlayerBuild.Tests,
// Dotnet/WolfArena.ReleaseBuild.Tests (dotnet); Tools/test_build_apk.sh, test_uwrun.sh and test_release_fence.sh (the fence).
using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using WolfArena.Core;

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

            internal Plan(bool release, string package, string versionName, int versionCode, bool liveTest = false, string accounts = null)
            {
                Release = release;
                Package = package;
                VersionName = versionName;
                VersionCode = versionCode;
                LiveTest = liveTest;
                Accounts = accounts;
            }

            /// <summary>One line for the build's summary.</summary>
            public override string ToString()
            {
                return (Release ? "release build " : "test build ") + Package + " " + VersionName + " (versionCode "
                    + VersionCode.ToString(CultureInfo.InvariantCulture) + ")"
                    + (Release ? ", live writes on (" + BuildInfo.LiveWritesDefine + ")" : ", live writes off")
                    + (LiveTest ? ", live-test build (" + BuildInfo.LiveTestDefine + "): " + BuildInfo.LiveTestBanner + ", "
                        + Accounts.Split(',').Length.ToString(CultureInfo.InvariantCulture) + " test account(s)" : "");
            }
        }

        /// <summary>
        /// The plan of one build: `keysInProject` the release keys' file is in the project (the slot), `goldens` the goldens
        /// APK, `fast` a fast test APK, `development` a development build, `codeText` and `name` the values of CodeVariable
        /// and NameVariable (null or "" when not set), `liveTestAccounts` LiveTestVariable's (null when not set: set, even
        /// empty, it asks for the live-test build). Throws, with what to do, for every build the file's head refuses.
        /// </summary>
        public static Plan Decide(bool keysInProject, bool goldens, bool fast, bool development, string codeText, string name,
            string liveTestAccounts = null)
        {
            bool asked = !string.IsNullOrEmpty(codeText) || !string.IsNullOrEmpty(name);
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
            return new Plan(true, BuildInfo.ReleasePackage, name, code);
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

        /// <summary>What Apply changed, for Restore.</summary>
        public sealed class Saved
        {
            internal string Identifier;
            internal string VersionName;
            internal int VersionCode;
            internal bool Changed;
            internal bool AccountsWritten;   // the live-test build's AccountsAsset [sp-release]

            /// <summary>Whether Apply changed the settings (and Restore has not put them back yet).</summary>
            public bool IsChanged => Changed;
        }

        /// <summary>
        /// Stamps the build's package, version name and versionCode, and for the live-test build writes its accounts
        /// (AccountsAsset); Restore puts it all back. Says what it set. Any other build is refused while AccountsAsset is there.
        /// </summary>
        public static string Apply(Plan plan, Saved saved)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            if (saved == null)
                throw new ArgumentNullException(nameof(saved));
            if (!plan.LiveTest)
            {
                TakeAccountsAway(saved);   // (an earlier Apply of the live-test build with this Saved)
                if (File.Exists(AccountsAsset))
                {
                    throw new InvalidOperationException(AccountsAsset + " is in the project, and only the live-test build carries it "
                        + "(the release mode writes it for that build and takes it away after): nothing built");
                }
            }
            if (!saved.Changed)
            {
                saved.Identifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
                saved.VersionName = PlayerSettings.bundleVersion;
                saved.VersionCode = PlayerSettings.Android.bundleVersionCode;
                saved.Changed = true;
            }
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, plan.Package);
            PlayerSettings.bundleVersion = plan.VersionName;
            PlayerSettings.Android.bundleVersionCode = plan.VersionCode;
            if (plan.LiveTest)
            {
                // (one line, no BOM: what the build reads at its start, BuildInfo.LiveTestAccountsResource)
                saved.AccountsWritten = true;
                Directory.CreateDirectory(Path.GetDirectoryName(AccountsAsset));
                File.WriteAllText(AccountsAsset, plan.Accounts + "\n", new UTF8Encoding(false));
                AssetDatabase.ImportAsset(AccountsAsset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }
            return plan.ToString();
        }

        /// <summary>Puts back what Apply changed (the slot's settings are the worktree's again). Twice is harmless.</summary>
        public static void Restore(Saved saved)
        {
            if (saved == null)
                return;
            TakeAccountsAway(saved);
            if (!saved.Changed)
                return;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, saved.Identifier);
            PlayerSettings.bundleVersion = saved.VersionName;
            PlayerSettings.Android.bundleVersionCode = saved.VersionCode;
            saved.Changed = false;
        }

        // the live-test build's accounts go with it (AccountsAsset, when Apply wrote it): no later build of the slot finds them
        static void TakeAccountsAway(Saved saved)
        {
            if (!saved.AccountsWritten)
                return;
            saved.AccountsWritten = false;
            if (AssetDatabase.DeleteAsset(AccountsAsset))
                return;
            foreach (string path in new[] { AccountsAsset, AccountsAsset + ".meta" })
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }

        /// <summary>
        /// The build's scripting defines (`defines` may be null) with the live-writes define added for a release (once), the
        /// live-test define for the live-test build (once), and as they are for any other test build. A test build whose
        /// defines already hold the live-writes define, or a build but the live-test build whose defines hold the live-test
        /// define, is refused (no other code adds them).
        /// </summary>
        public static string[] WithDefines(string[] defines, Plan plan)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            bool has = defines != null && Array.IndexOf(defines, BuildInfo.LiveWritesDefine) >= 0;
            bool hasTest = defines != null && Array.IndexOf(defines, BuildInfo.LiveTestDefine) >= 0;
            if (hasTest && !plan.LiveTest)
                throw new InvalidOperationException("the build's scripting defines hold " + BuildInfo.LiveTestDefine + " (only the live-test build has it): nothing built");
            if (!plan.Release)
            {
                if (has)
                    throw new InvalidOperationException("a test build's scripting defines hold " + BuildInfo.LiveWritesDefine + " (only a release has it): nothing built");
                return plan.LiveTest && !hasTest ? Added(defines, BuildInfo.LiveTestDefine) : defines;
            }
            return has ? defines : Added(defines, BuildInfo.LiveWritesDefine);
        }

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
        /// asks it for the live-writes and the live-test defines, which no project holds.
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
