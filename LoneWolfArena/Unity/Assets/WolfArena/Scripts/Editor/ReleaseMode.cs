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
// Tests: Tests/Editor/ReleaseModeTests.cs (Unity), Tests/Core/BuildInfoTests.cs and Dotnet/WolfArena.PlayerBuild.Tests,
// Dotnet/WolfArena.ReleaseBuild.Tests (dotnet); Tools/test_build_apk.sh, test_uwrun.sh and test_release_fence.sh (the fence).
using System;
using System.Globalization;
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

            internal Plan(bool release, string package, string versionName, int versionCode)
            {
                Release = release;
                Package = package;
                VersionName = versionName;
                VersionCode = versionCode;
            }

            /// <summary>One line for the build's summary.</summary>
            public override string ToString()
            {
                return (Release ? "release build " : "test build ") + Package + " " + VersionName + " (versionCode "
                    + VersionCode.ToString(CultureInfo.InvariantCulture) + ")"
                    + (Release ? ", live writes on (" + BuildInfo.LiveWritesDefine + ")" : ", live writes off");
            }
        }

        /// <summary>
        /// The plan of one build: `keysInProject` the release keys' file is in the project (the slot), `goldens` the goldens
        /// APK, `fast` a fast test APK, `development` a development build, `codeText` and `name` the values of CodeVariable
        /// and NameVariable (null or "" when not set). Throws, with what to do, for every build the file's head refuses.
        /// </summary>
        public static Plan Decide(bool keysInProject, bool goldens, bool fast, bool development, string codeText, string name)
        {
            bool asked = !string.IsNullOrEmpty(codeText) || !string.IsNullOrEmpty(name);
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

        /// <summary>What Apply changed, for Restore.</summary>
        public sealed class Saved
        {
            internal string Identifier;
            internal string VersionName;
            internal int VersionCode;
            internal bool Changed;

            /// <summary>Whether Apply changed the settings (and Restore has not put them back yet).</summary>
            public bool IsChanged => Changed;
        }

        /// <summary>Stamps the build's package, version name and versionCode (Restore puts them back); says what it set.</summary>
        public static string Apply(Plan plan, Saved saved)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            if (saved == null)
                throw new ArgumentNullException(nameof(saved));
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
            return plan.ToString();
        }

        /// <summary>Puts back what Apply changed (the slot's settings are the worktree's again). Twice is harmless.</summary>
        public static void Restore(Saved saved)
        {
            if (saved == null || !saved.Changed)
                return;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, saved.Identifier);
            PlayerSettings.bundleVersion = saved.VersionName;
            PlayerSettings.Android.bundleVersionCode = saved.VersionCode;
            saved.Changed = false;
        }

        /// <summary>
        /// The build's scripting defines (`defines` may be null) with the live-writes define added for a release (once), and
        /// as they are for a test build; a test build whose defines already hold it is refused (no other code adds it).
        /// </summary>
        public static string[] WithDefines(string[] defines, Plan plan)
        {
            if (plan == null)
                throw new ArgumentNullException(nameof(plan));
            bool has = defines != null && Array.IndexOf(defines, BuildInfo.LiveWritesDefine) >= 0;
            if (!plan.Release)
            {
                if (has)
                    throw new InvalidOperationException("a test build's scripting defines hold " + BuildInfo.LiveWritesDefine + " (only a release has it): nothing built");
                return defines;
            }
            if (has)
                return defines;
            if (defines == null || defines.Length == 0)
                return new[] { BuildInfo.LiveWritesDefine };
            var all = new string[defines.Length + 1];
            Array.Copy(defines, all, defines.Length);
            all[defines.Length] = BuildInfo.LiveWritesDefine;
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
