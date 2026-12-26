using System;
using System.Collections.Generic;
using System.Globalization;

namespace WolfArena.Core
{
    /// <summary>
    /// The game's versions. Version and VersionCode are the last Godot game's (project.godot application/config/version and
    /// the Android version code: export_presets.cfg version/code, scripts/server_api.gd VERSION_CODE); Tools/check_project.py
    /// holds them to its files. The Android versionCode and version name an APK of this game carries are separate numbers,
    /// stamped into each build by WolfArena.EditorTools.ReleaseMode: a test build's UnityVersionCode and UnityVersionName, a
    /// release build's the ones Tools/build_apk.sh --release is given (ReleaseCodeProblem and ReleaseNameProblem say which it
    /// takes). What the game tells its server it is goes by those: Reported.
    /// </summary>
    public static class BuildInfo
    {
        public const string Version = "1.14.1";
        public const int VersionCode = 32;

        /// <summary>
        /// The Unity test app (com.lonewolf.arena.unity, a separate app) numbers its own builds: build n has the
        /// Android versionCode TestCodeBase + n, above every code the real game's package can carry
        /// (ReleaseCodeProblem keeps a release at TestCodeBase or below), and the version name
        /// "&lt;Version&gt;-unity.&lt;n&gt;" (PLAN 4, core STEP 2a). Every test build that goes out to a phone takes the next
        /// n: its code then goes into IssuedTestCodes, and a test (BuildInfoTests) holds the next build above them all.
        /// </summary>
        public const int TestCodeBase = 1000;
        public const int UnityBuild = 17;
        public const int UnityVersionCode = TestCodeBase + UnityBuild;
        public const string TestNameMark = "-unity.";
        public const string UnityVersionName = Version + TestNameMark + "17";   // ... + UnityBuild (a test checks)

        /// <summary>
        /// The Android versionCodes test builds of the Unity game already went out with (com.lonewolf.arena.unity):
        /// 31, an early test APK of 1.14.0 (before the 1000 + n numbering), and 1001, UNITY-TEST-1 of 11 Dec
        /// ("1.14.0-unity.1"). No new test build takes one of these again: UnityVersionCode is above them all.
        /// </summary>
        public static readonly int[] IssuedTestCodes = { 31, 1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008, 1009, 1010, 1011, 1012, 1013, 1014, 1015, 1016 };

        /// <summary>
        /// The real game's Android package (the Godot game's, export_presets.cfg package/unique_name). It stands in
        /// LoneWolfArena/tools/release_identity.txt with the release's certificate; the one switch to a new package and
        /// certificate, tools/qa/release_identity.py, writes it there, here and everywhere else it is named. Only a
        /// RELEASE build has it: Tools/build_apk.sh --release builds nothing else, and only for the carry-over
        /// rehearsal and the switch-over (PLAN 2.11). Every test build is com.lonewolf.arena.unity (the golden
        /// runner com.lonewolf.arena.unity.goldens), a development build or not, so at run time the package
        /// (Application.identifier), not Debug.isDebugBuild, tells a release build from a test build. The project
        /// in git always holds the test app's package: the release mode (WolfArena.EditorTools.ReleaseMode) gives a
        /// release build this one for that build only.
        /// </summary>
        public const string ReleasePackage = "com.lonewolf.arena";

        /// <summary>
        /// The scripting define that turns WolfArena.Server.ServerConfig.LiveWrites on (its #if). Only the release
        /// mode sets it (BuildPlayerOptions.extraScriptingDefines of the one release build: ReleaseMode); the Editor,
        /// dotnet, the tests and every other build never have it, and Tools/check_project.py refuses it anywhere else
        /// (the project's scripting define symbols, a .rsp file, an asmdef's versionDefines, a #define, a Dotnet project
        /// but WolfArena.ReleaseBuild.Tests).
        /// </summary>
        public const string LiveWritesDefine = "WA_LIVE_WRITES";

        /// <summary>
        /// The scripting define that turns WolfArena.Server.ServerConfig.LiveTest on (its #if): THE LIVE-TEST BUILD
        /// (plan S28; WolfArena.Server.LiveTestBuild), one marked test APK that may talk to the live server within that
        /// class's rules. Only the release mode sets it, for the one build Tools/build_apk.sh --live-test asks for, never
        /// with the release keys; Tools/check_project.py refuses it anywhere else (as LiveWritesDefine: the project's
        /// defines, a .rsp file, an asmdef, a #define, a Dotnet project but WolfArena.LiveTestBuild.Tests) [sp-release].
        /// </summary>
        public const string LiveTestDefine = "WA_LIVE_TEST";

        /// <summary>The end of a live-test build's version name (its marker on the APK and in the log) [sp-release].</summary>
        public const string LiveTestSuffix = "-LIVETEST";

        /// <summary>
        /// What a banner on every screen of a live-test build says, and the start of the line its start writes to the log
        /// (WolfArena.Server.LiveTestBuild.Banner) [sp-release].
        /// </summary>
        public const string LiveTestBanner = "TEST BUILD - NOT FOR PLAYERS";

        /// <summary>The most test accounts one live-test build names (the test is two phones with one account each) [sp-release].</summary>
        public const int LiveTestMaxAccounts = 4;

        /// <summary>
        /// The Resources name of the text a live-test build carries: its test accounts, as Tools/build_apk.sh --live-test
        /// --accounts gave them. The release mode (WolfArena.EditorTools.ReleaseMode) writes it for that one build and takes it
        /// away after; no other build has it, and the live-test build reads it at its start (App's LiveTestStart) [sp-release].
        /// </summary>
        public const string LiveTestAccountsResource = "LiveTestAccounts";

        /// <summary>
        /// The scripting define that turns WolfArena.Server.ServerConfig.TestWorld on (its #if, and RelayConfig's for the
        /// relay): THE TEST-WORLD BUILD (WolfArena.Server.TestWorldBuild), one marked test APK whose servers are the private
        /// test world its build names (TestWorldUrl) and nothing else, never a live server. Only the release mode sets it,
        /// for the one build Tools/build_apk.sh --test-world asks for, never with the release keys, the live-writes or the
        /// live-test define; Tools/check_project.py refuses it anywhere else (as LiveTestDefine: the project's defines, a
        /// .rsp file, an asmdef, a #define, a Dotnet project but WolfArena.TestWorldBuild.Tests and the money kind's).
        /// </summary>
        public const string TestWorldDefine = "WA_TEST_WORLD";

        /// <summary>The end of a test-world build's version name (its marker on the APK and in the log).</summary>
        public const string TestWorldSuffix = "-TESTWORLD";

        /// <summary>
        /// What a banner on every screen of a test-world build says, and the start of the line its start writes to the log
        /// (WolfArena.Server.TestWorldBuild.Banner).
        /// </summary>
        public const string TestWorldBanner = "TEST WORLD - NOT FOR PLAYERS";

        /// <summary>
        /// The scripting define that turns WolfArena.Server.ServerConfig.TestWorldMoney on (its #if): THE TEST-WORLD BUILD WITH
        /// MONEY, the second kind of that build, which makes the game's money calls to its own world too (that world's own test
        /// coins; TestWorldBuild has the list). Only the release mode sets it, beside TestWorldDefine and never without it, for the
        /// one build Tools/build_apk.sh --test-world with --test-money asks for; Tools/check_project.py refuses it anywhere else.
        /// </summary>
        public const string TestWorldMoneyDefine = "WA_TEST_WORLD_MONEY";

        /// <summary>What stands before TestWorldSuffix in the version name of a test-world build with money.</summary>
        public const string TestWorldMoneyMark = "-MONEY";

        /// <summary>TestWorldBanner's words in a test-world build with money.</summary>
        public const string TestWorldMoneyBanner = "TEST WORLD: TEST COINS";

        /// <summary>
        /// The test-world build's own Android package and its name on the phone: an app of its own beside the test app and
        /// the game, so neither can read the other's saves, keys or accounts.
        /// </summary>
        public const string TestWorldPackage = "com.lonewolf.arena.world";
        public const string TestWorldLabel = "WOLF WORLD TEST";

        /// <summary>
        /// The Resources name of the text a test-world build carries: its world's address (TestWorldUrl), as the file
        /// Tools/build_apk.sh --test-world was given holds it. The release mode (WolfArena.EditorTools.ReleaseMode) writes
        /// it for that one build and takes it away after; no other build has it, and the test-world build reads it at its
        /// start (App's TestWorldStart). It is a secret: never in the project, a log or a report.
        /// </summary>
        public const string TestWorldResource = "TestWorldAddress";

        /// <summary>Whether `id` is an account id: 32 lower-case hex digits (the server's ID_RE, /^[0-9a-f]{32}$/) [sp-release].</summary>
        public static bool IsAccountId(string id)
        {
            if (id == null || id.Length != 32)
                return false;
            foreach (char c in id)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Why `text` cannot be a live-test build's test accounts, or null when it can: account ids (IsAccountId) separated by
        /// commas, spaces or line breaks, 1 to LiveTestMaxAccounts of them (an id named twice counts once). `ids` gets them in
        /// their order, or none with a problem. The release mode asks it before such a build, the build at its start
        /// (WolfArena.Server.LiveTestBuild.SetAccounts) [sp-release].
        /// </summary>
        public static string LiveTestAccountsProblem(string text, out string[] ids)
        {
            ids = Array.Empty<string>();
            var found = new List<string>();
            foreach (string part in (text ?? "").Split(new[] { ',', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!IsAccountId(part))
                    return "not an account id (32 lower-case hex digits): " + part;
                if (!found.Contains(part))
                    found.Add(part);
            }
            if (found.Count == 0 || found.Count > LiveTestMaxAccounts)
            {
                return "a live-test build names 1 to " + LiveTestMaxAccounts.ToString(CultureInfo.InvariantCulture) + " test accounts, not "
                    + found.Count.ToString(CultureInfo.InvariantCulture);
            }
            ids = found.ToArray();
            return null;
        }

        /// <summary>True only for the real game's package, compared exactly (ordinal): a release build.</summary>
        public static bool IsReleasePackage(string packageId)
        {
            return string.Equals(packageId, ReleasePackage, StringComparison.Ordinal);
        }

        /// <summary>
        /// The version the game tells its server it has: hello's "ver" (WolfArena.Server.ServerApi.HelloBodyFor), which the server
        /// keeps with the account. The installed app's own (SetInstalled): a release's version name, a test build's or the Editor's
        /// name with its "-unity." mark. Version until the app is known: what the Godot game says (its goldens).
        ///
        /// THE RULES THAT COMPARE VERSIONS (Tests/Server/ServerVersionRulesTests.cs):
        ///   by this name   PAID ROOMS NEED VERSION (the server's paid_min_version, server/src/settings.js verAtLeast): number by
        ///                  number ("1.15" is "1.15.0"); a name with a mark is older than every minimum, and none set takes every game.
        ///                  BUY COINS without its QR (server/src/pay.js PAGE_GAME): the Godot game 1.12 alone, no name a release can have
        ///   by the code    MINIMUM GAME VERSION (the server's min_version_code): the app says UPDATE NEEDED below it
        ///                  (ServerApi.UpdateNeeded with InstalledCode); crash reports (server/diag/src/diag.js: code_max, the code a
        ///                  crash is FIXED in); a message to everybody from or up to a version (server/src/notify.js: "v=" of the call);
        ///                  the next build on the download site (server/dl/tools/pack.sh); Android's own update
        /// The numbers of the online matches (Cloud, MatchSearch) and of PLAY WITHOUT INTERNET (Lan) are protocol numbers, no
        /// version's.
        /// </summary>
        public static string Reported { get; private set; } = Version;

        /// <summary>
        /// The app this code runs in, by its package and version name (Application.identifier and Application.version), given
        /// before the first scene (WolfArena.UI.RoomsHooks), so before the first hello.
        /// </summary>
        public static void SetInstalled(string packageId, string versionName) => Reported = ReportedVersion(packageId, versionName);

        /// <summary>
        /// What an app installed as `packageId` `versionName` tells its server it is: a release (the release package with a plain
        /// version name: what Tools/build_apk.sh --version-name was given) its own version name; every other app its name with the
        /// test builds' mark ("1.14.1-unity.2", "...-LIVETEST", "...-TESTWORLD"), or UnityVersionName when it has none, so nothing
        /// but a release ever passes for one.
        /// </summary>
        public static string ReportedVersion(string packageId, string versionName)
        {
            if (IsReleasePackage(packageId) && TryVersionNumbers(versionName, out _))
                return versionName;
            return versionName != null && versionName.StartsWith(Version + TestNameMark, StringComparison.Ordinal) ? versionName : UnityVersionName;
        }

        /// <summary>Reported as it is before the app is known (tests: the value outlives a play mode in the same Editor).</summary>
        public static void ResetForTests() => Reported = Version;

        /// <summary>One version the real game's package went out with: its version name and Android versionCode.</summary>
        public readonly struct ShippedVersion
        {
            public readonly string Name;
            public readonly int Code;

            public ShippedVersion(string name, int code)
            {
                Name = name;
                Code = code;
            }
        }

        /// <summary>
        /// The Godot game's releases of com.lonewolf.arena so far: export_presets.cfg version/name and version/code in
        /// git (one code more with each release). Codes 2 to 20 were the releases between 1.0.0 and 1.8.0, before the
        /// history this repository keeps. Tools/check_project.py holds the last line to the Godot game's export presets:
        /// a new Godot release fails it until its line is here. A release of the Unity game must carry a higher code
        /// (ReleaseCodeProblem): Android installs an update only over a lower one.
        /// </summary>
        public static readonly ShippedVersion[] GodotReleases =
        {
            new ShippedVersion("1.0.0", 1),
            new ShippedVersion("1.8.0", 21),
            new ShippedVersion("1.9.0", 22),
            new ShippedVersion("1.9.1", 23),
            new ShippedVersion("1.10.0", 24),
            new ShippedVersion("1.10.1", 25),
            new ShippedVersion("1.10.2", 26),
            new ShippedVersion("1.11.0", 27),
            new ShippedVersion("1.11.1", 28),
            new ShippedVersion("1.12.0", 29),
            new ShippedVersion("1.13.0", 30),
            new ShippedVersion("1.14.0", 31),
            new ShippedVersion("1.14.1", 32),
        };

        /// <summary>
        /// The Unity game's releases of com.lonewolf.arena, from the oldest to the newest, so the next release must carry a
        /// higher code again. LoneWolfArena/tools/qa/release_codes.py add writes each one here before it goes out, and into the
        /// two other lists of the versions that went out (tools/version_codes.txt; the crash server's NEWEST); without "add" it
        /// says which list is behind (ServerVersionRulesTests asks it).
        /// </summary>
        public static readonly ShippedVersion[] UnityReleases = { };

        /// <summary>The highest versionCode the real game's package went out with (GodotReleases and UnityReleases).</summary>
        public static ShippedVersion HighestRelease()
        {
            var best = GodotReleases[0];
            foreach (var shipped in GodotReleases)
            {
                if (shipped.Code > best.Code)
                    best = shipped;
            }
            foreach (var shipped in UnityReleases)
            {
                if (shipped.Code > best.Code)
                    best = shipped;
            }
            return best;
        }

        /// <summary>
        /// Why `code` cannot be a release build's Android versionCode, or null when it can: it must be above every code
        /// the real game's package went out with (HighestRelease: the last Godot game's, 32, until a release of this game is
        /// in UnityReleases), or Android refuses the update over the installed game; and at most TestCodeBase, below every
        /// test build's code (1000 + n), so no two builds of the game ever share a code.
        /// </summary>
        public static string ReleaseCodeProblem(int code)
        {
            var highest = HighestRelease();
            if (code <= highest.Code)
            {
                return "the release's version code " + code.ToString(CultureInfo.InvariantCulture) + " is at or below "
                    + highest.Code.ToString(CultureInfo.InvariantCulture) + " (" + highest.Name + ", the highest code the game "
                    + "went out with: BuildInfo.GodotReleases and UnityReleases): Android installs an update only over a lower code";
            }
            if (code > TestCodeBase)
            {
                return "the release's version code " + code.ToString(CultureInfo.InvariantCulture) + " is above "
                    + TestCodeBase.ToString(CultureInfo.InvariantCulture) + ": codes from "
                    + (TestCodeBase + 1).ToString(CultureInfo.InvariantCulture) + " up are the test builds' (1000 + n), and no two "
                    + "builds of the game share a code";
            }
            return null;
        }

        /// <summary>
        /// Why `name` cannot be a release build's Android version name, or null when it can: 2 to 4 numbers of 1 to 4
        /// digits (0-9, no leading zero) joined by ".", as the Godot game's ("1.14.1"; no "-unity" test suffix, no space),
        /// and not lower than the name of the highest release (HighestRelease), so players never see the version go back.
        /// </summary>
        public static string ReleaseNameProblem(string name)
        {
            if (!TryVersionNumbers(name, out int[] numbers))
            {
                return "the release's version name '" + (name ?? "") + "' is not 2 to 4 numbers joined by \".\" (digits 0-9, no "
                    + "leading zero, no suffix), as the Godot game's (\"" + Version + "\")";
            }
            var highest = HighestRelease();
            TryVersionNumbers(highest.Name, out int[] floor);
            if (CompareNumbers(numbers, floor) < 0)
            {
                return "the release's version name " + name + " is lower than " + highest.Name + " (the highest release's): "
                    + "players would see the version go back";
            }
            return null;
        }

        /// <summary>
        /// A release's version code as Tools/build_apk.sh gives it (text: digits 0-9 only, no sign, space or leading zero,
        /// at most 7 of them): true and the number, or false.
        /// </summary>
        public static bool TryParseVersionCode(string text, out int code)
        {
            code = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 7 || text[0] == '0')
                return false;
            foreach (char c in text)
            {
                if (c < '0' || c > '9')
                    return false;
            }
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out code);
        }

        /// <summary>A version name's numbers: 2 to 4 of 1 to 4 digits (0-9, no leading zero) joined by ".".</summary>
        static bool TryVersionNumbers(string name, out int[] numbers)
        {
            numbers = null;
            if (string.IsNullOrEmpty(name))
                return false;
            string[] parts = name.Split('.');
            if (parts.Length < 2 || parts.Length > 4)
                return false;
            var values = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length == 0 || part.Length > 4 || (part.Length > 1 && part[0] == '0'))
                    return false;
                int value = 0;
                foreach (char c in part)
                {
                    if (c < '0' || c > '9')
                        return false;
                    value = value * 10 + (c - '0');
                }
                values[i] = value;
            }
            numbers = values;
            return true;
        }

        /// <summary>Compares two versions number by number (a missing number counts as 0: "1.15" is "1.15.0").</summary>
        static int CompareNumbers(int[] a, int[] b)
        {
            int n = Math.Max(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x != y)
                    return x < y ? -1 : 1;
            }
            return 0;
        }
    }
}
