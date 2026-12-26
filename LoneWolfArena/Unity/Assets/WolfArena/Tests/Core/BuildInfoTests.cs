using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Tests
{
    [Category("Golden")]
    public class BuildInfoTests
    {
        [Test]
        public void VersionIsTheGodotGamesVersion()
        {
            // project.godot application/config/version and export_presets.cfg version/code (1.14.1, 32): the last Godot
            // game's. A release of this game has its own, above them (AReleaseTellsTheServerItsOwnVersionName).
            Assert.That(BuildInfo.Version, Is.EqualTo("1.14.1"));
            Assert.That(BuildInfo.VersionCode, Is.EqualTo(32));
        }

        // WHAT THE GAME TELLS ITS SERVER IT IS (BuildInfo.Reported: hello's "ver"), by what the app is installed as

        [TearDown]
        public void TheAppIsNotKnownAgain() => BuildInfo.ResetForTests();

        // The names the next release may have, whichever release is the highest today: its own again (with a higher code), each
        // of its numbers one up, one number more, and the highest name there is.
        static List<string> NextNames()
        {
            string highest = BuildInfo.HighestRelease().Name;
            string[] n = highest.Split('.');
            var names = new List<string> { highest, "9999.9999.9999.9999" };
            for (int i = 0; i < n.Length; i++)
            {
                var up = (string[])n.Clone();
                up[i] = (int.Parse(up[i], CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture);
                for (int later = i + 1; later < n.Length; later++)
                    up[later] = "0";
                names.Add(string.Join(".", up));
                if (i == 1)
                    names.Add(up[0] + "." + up[1]);   // ("1.15" is "1.15.0")
            }
            if (n.Length < 4)
                names.Add(highest + ".1");
            return names;
        }

        [Test]
        public void AReleaseTellsTheServerItsOwnVersionName()
        {
            // (every name Tools/build_apk.sh --version-name takes: ReleaseNameProblem)
            foreach (string name in NextNames())
            {
                Assert.That(BuildInfo.ReleaseNameProblem(name), Is.Null, name);
                Assert.That(BuildInfo.ReportedVersion(BuildInfo.ReleasePackage, name), Is.EqualTo(name));
                BuildInfo.SetInstalled(BuildInfo.ReleasePackage, name);
                Assert.That(BuildInfo.Reported, Is.EqualTo(name));
            }
        }

        [Test]
        public void TheEditorAndATestBuildNeverTellTheServerTheyAreARelease()
        {
            // Their own names ("1.14.1-unity.2": the Editor and the test app; its -LIVETEST and -TESTWORLD builds): no plain
            // version name, so the server's list of players tells them from every release.
            string live = BuildInfo.UnityVersionName + BuildInfo.LiveTestSuffix, world = BuildInfo.UnityVersionName + BuildInfo.TestWorldSuffix;
            Assert.That(BuildInfo.ReportedVersion("com.lonewolf.arena.unity", BuildInfo.UnityVersionName), Is.EqualTo(BuildInfo.UnityVersionName));
            Assert.That(BuildInfo.ReportedVersion("com.lonewolf.arena.unity", live), Is.EqualTo(live));
            Assert.That(BuildInfo.ReportedVersion(BuildInfo.TestWorldPackage, world), Is.EqualTo(world));
            // a plain name without the release's package, the release's package without a plain name, or nothing known: a test build
            foreach (string package in new[] { "com.lonewolf.arena.unity", BuildInfo.TestWorldPackage, "com.lonewolf.arena ", "", null })
            {
                foreach (string name in new[] { "1.15.0", "1.14.1", "2.0", "", null })
                    Assert.That(BuildInfo.ReportedVersion(package, name), Is.EqualTo(BuildInfo.UnityVersionName), (package ?? "(null)") + " " + (name ?? "(null)"));
            }
            foreach (string name in new[] { "1.15.0-rc1", "1", "v1.15.0", " 1.15.0", "1.15.0\n", "", null })
                Assert.That(BuildInfo.ReportedVersion(BuildInfo.ReleasePackage, name), Is.EqualTo(BuildInfo.UnityVersionName), name ?? "(null)");
        }

        [Test]
        public void ItIsTheGodotGamesVersionUntilTheAppIsKnown()
        {
            // (the goldens' hello is the Godot game's: Tests/Server/ServerSigningTests.cs)
            Assert.That(BuildInfo.Reported, Is.EqualTo(BuildInfo.Version));
            BuildInfo.SetInstalled(BuildInfo.ReleasePackage, "1.15.0");
            Assert.That(BuildInfo.Reported, Is.EqualTo("1.15.0"));
            BuildInfo.SetInstalled("com.lonewolf.arena.unity", BuildInfo.UnityVersionName);
            Assert.That(BuildInfo.Reported, Is.EqualTo(BuildInfo.UnityVersionName));
            BuildInfo.ResetForTests();
            Assert.That(BuildInfo.Reported, Is.EqualTo(BuildInfo.Version));
        }

        [Test]
        public void VersionIsThreeNumbers()
        {
            Assert.That(Regex.IsMatch(BuildInfo.Version, @"^[0-9]+\.[0-9]+\.[0-9]+$"), Is.True, BuildInfo.Version);
        }

        [Test]
        public void TheUnityTestAppNumbersItsOwnBuilds()
        {
            // Build n: version code 1000 + n (above every code a release may carry), name "<Version>-unity.<n>".
            // UNITY-TEST-1 went out as 1001; this is the seventeenth test app.
            Assert.That(BuildInfo.UnityBuild, Is.EqualTo(17));
            Assert.That(BuildInfo.UnityVersionCode, Is.EqualTo(1017));
            Assert.That(BuildInfo.UnityVersionCode, Is.EqualTo(BuildInfo.TestCodeBase + BuildInfo.UnityBuild));
            Assert.That(BuildInfo.UnityVersionCode, Is.GreaterThan(BuildInfo.VersionCode));
            Assert.That(BuildInfo.UnityVersionName, Is.EqualTo("1.14.1-unity.17"));
            Assert.That(BuildInfo.UnityVersionName,
                Is.EqualTo(BuildInfo.Version + "-unity." + BuildInfo.UnityBuild.ToString(CultureInfo.InvariantCulture)));
        }

        [Test]
        public void TheNextTestBuildIsAboveEveryCodeATestBuildWentOutWith()
        {
            // 31 (an early test APK of 1.14.0) and 1001 (UNITY-TEST-1, "1.14.0-unity.1"); a build that goes out adds its
            // code there, and this test then wants UnityBuild one higher.
            Assert.That(BuildInfo.IssuedTestCodes, Does.Contain(1001));
            Assert.That(BuildInfo.IssuedTestCodes, Does.Contain(1002));
            Assert.That(BuildInfo.IssuedTestCodes, Does.Contain(1016));
            Assert.That(BuildInfo.IssuedTestCodes, Does.Contain(31));
            foreach (int issued in BuildInfo.IssuedTestCodes)
                Assert.That(BuildInfo.UnityVersionCode, Is.GreaterThan(issued), "a test code that went out: " + issued);
        }

        [Test]
        public void TheGodotGamesReleasesAreInTheTable()
        {
            // export_presets.cfg in git: one code more with each release, 1.14.1 = 32 the last (the export presets' today:
            // Tools/check_project.py holds the last line to them).
            var codes = new HashSet<int>();
            int last = 0;
            foreach (var shipped in BuildInfo.GodotReleases)
            {
                Assert.That(shipped.Code, Is.GreaterThan(last), "the codes go up: " + shipped.Name);
                Assert.That(codes.Add(shipped.Code), Is.True, "one line a code: " + shipped.Code);
                Assert.That(Regex.IsMatch(shipped.Name, @"^[0-9]+(\.[0-9]+){1,3}$"), Is.True, "a plain version: " + shipped.Name);
                last = shipped.Code;
            }
            Assert.That(BuildInfo.GodotReleases[0].Name, Is.EqualTo("1.0.0"));
            Assert.That(BuildInfo.GodotReleases[0].Code, Is.EqualTo(1));
            var lastLine = BuildInfo.GodotReleases[BuildInfo.GodotReleases.Length - 1];
            Assert.That(lastLine.Name, Is.EqualTo("1.14.1"));
            Assert.That(lastLine.Code, Is.EqualTo(32));
            Assert.That(lastLine.Code, Is.EqualTo(BuildInfo.VersionCode), "the Godot game's version code today");
            Assert.That(lastLine.Name, Is.EqualTo(BuildInfo.Version), "the Godot game's version today");
            Assert.That(Find("1.13.0"), Is.EqualTo(30), "the players' version on 4 Dec");
            Assert.That(Find("1.8.0"), Is.EqualTo(21));
        }

        /// This game's own releases (tools/qa/release_codes.py add writes each one into the table before it goes out) go up from
        /// the last Godot game, in their codes and their names, and the last of them is the one the next build goes above.
        [Test]
        public void TheReleasesOfThisGameGoUpFromTheLastGodotGame()
        {
            var last = BuildInfo.GodotReleases[BuildInfo.GodotReleases.Length - 1];
            foreach (var shipped in BuildInfo.UnityReleases)
            {
                Assert.That(shipped.Code, Is.InRange(last.Code + 1, BuildInfo.TestCodeBase), shipped.Name);
                Assert.That(shipped.Name, Does.Match(@"^(0|[1-9][0-9]{0,2})(\.(0|[1-9][0-9]{0,2})){1,3}$"), "a plain version the crash server takes");
                Assert.That(Compare(shipped.Name, last.Name), Is.GreaterThanOrEqualTo(0), shipped.Name + " after " + last.Name);
                last = shipped;
            }
            Assert.That(BuildInfo.HighestRelease().Code, Is.EqualTo(last.Code));
            Assert.That(BuildInfo.HighestRelease().Name, Is.EqualTo(last.Name));
        }

        static int Compare(string a, string b) => System.Version.Parse(Full(a)).CompareTo(System.Version.Parse(Full(b)));

        // (four numbers, a missing one 0: "1.15" is "1.15.0.0")
        static string Full(string name)
        {
            for (int n = name.Split('.').Length; n < 4; n++)
                name += ".0";
            return name;
        }

        static int Find(string name)
        {
            foreach (var shipped in BuildInfo.GodotReleases)
            {
                if (shipped.Name == name)
                    return shipped.Code;
            }
            return -1;
        }

        [Test]
        public void AReleaseCodeIsAboveEveryReleasesCodeAndBelowTheTestBuilds()
        {
            var highest = BuildInfo.HighestRelease();
            Assert.That(BuildInfo.ReleaseCodeProblem(highest.Code + 1), Is.Null, "the first code above the highest release's");
            Assert.That(BuildInfo.ReleaseCodeProblem((highest.Code + 1 + BuildInfo.TestCodeBase) / 2), Is.Null);
            Assert.That(BuildInfo.ReleaseCodeProblem(BuildInfo.TestCodeBase), Is.Null, "1000, the last a release may take");
            string below = "at or below " + highest.Code.ToString(CultureInfo.InvariantCulture) + " (" + highest.Name;
            foreach (int code in new[] { highest.Code, 32, 31, 30, 1, 0, -1, -33, int.MinValue })
            {
                string why = BuildInfo.ReleaseCodeProblem(code);
                Assert.That(why, Is.Not.Null, "refused: " + code);
                Assert.That(why, Does.Contain(below), code.ToString(CultureInfo.InvariantCulture));
            }
            foreach (int code in new[] { 1001, 1002, BuildInfo.UnityVersionCode, 2100000000, int.MaxValue })
            {
                string why = BuildInfo.ReleaseCodeProblem(code);
                Assert.That(why, Is.Not.Null, "refused: " + code);
                Assert.That(why, Does.Contain("test builds'"), code.ToString(CultureInfo.InvariantCulture));
            }
        }

        [Test]
        public void NoTwoBuildsOfTheGameShareACode()
        {
            // The codes that went out (the Godot game's, 1 to 32, then this game's), the ones the next release may take (up to
            // 1000) and the test builds' (1001 up) never meet: every code a release may take is free of every code a release or
            // a test build went out with, and the next test build's code is no release's.
            var releases = new HashSet<int>();
            foreach (var shipped in BuildInfo.GodotReleases)
                releases.Add(shipped.Code);
            foreach (var shipped in BuildInfo.UnityReleases)
                Assert.That(releases.Add(shipped.Code), Is.True, "two releases with the code " + shipped.Code);
            for (int code = -5; code <= BuildInfo.TestCodeBase + 50; code++)
            {
                if (BuildInfo.ReleaseCodeProblem(code) != null)
                    continue;
                Assert.That(releases.Contains(code), Is.False, "a release code that a release had: " + code);
                Assert.That(System.Array.IndexOf(BuildInfo.IssuedTestCodes, code), Is.EqualTo(-1), "a test build's code: " + code);
                Assert.That(code, Is.Not.EqualTo(BuildInfo.UnityVersionCode));
                Assert.That(code, Is.InRange(BuildInfo.HighestRelease().Code + 1, BuildInfo.TestCodeBase));
            }
            Assert.That(BuildInfo.ReleaseCodeProblem(BuildInfo.UnityVersionCode), Is.Not.Null, "the next test build's code is no release's");
            Assert.That(System.Array.IndexOf(BuildInfo.IssuedTestCodes, BuildInfo.UnityVersionCode), Is.EqualTo(-1),
                "the next test build's code went out with no build before");
            Assert.That(releases.Contains(BuildInfo.UnityVersionCode), Is.False);
        }

        [Test]
        public void AReleaseNameIsAPlainVersionNotBelowTheLastRelease()
        {
            foreach (string name in NextNames())
                Assert.That(BuildInfo.ReleaseNameProblem(name), Is.Null, name);
            foreach (string name in new[] { "1.14.0", "1.13.0", "1.0.0", "0.99", "1.14" })
                Assert.That(BuildInfo.ReleaseNameProblem(name), Does.Contain("is lower than " + BuildInfo.HighestRelease().Name), name);
            foreach (string name in new[] { null, "", "1", "1.15.0-unity.2", BuildInfo.UnityVersionName, " 1.15.0", "1.15.0 ",
                         "1..15", "1.15.", ".1.15", "1.15.0.0.0", "01.15.0", "1.015.0", "1.15.00", "1.15.a", "v1.15.0",
                         "1,15,0", "1.15.0\n", "1.\u0661\u0665.0", "1.15.10000" })
                Assert.That(BuildInfo.ReleaseNameProblem(name), Does.Contain("is not 2 to 4 numbers"), name ?? "(null)");
        }

        [Test]
        public void AReleaseCodeIsReadAsPlainDigits()
        {
            Assert.That(BuildInfo.TryParseVersionCode("33", out int code), Is.True);
            Assert.That(code, Is.EqualTo(33));
            Assert.That(BuildInfo.TryParseVersionCode("1000", out code), Is.True);
            Assert.That(code, Is.EqualTo(1000));
            Assert.That(BuildInfo.TryParseVersionCode("9999999", out code), Is.True);
            Assert.That(code, Is.EqualTo(9999999));
            // (no sign, space, leading zero, other digits, exponent or separator; at most 7 digits)
            foreach (string text in new[] { null, "", "0", "033", "+33", "-33", " 33", "33 ", "3 3", "3e1", "33.0", "1,000",
                         "1.000", "\u0663\u0663", "\uff13\uff13", "10000000", "0x21" })
            {
                Assert.That(BuildInfo.TryParseVersionCode(text, out code), Is.False, text ?? "(null)");
                Assert.That(code, Is.EqualTo(0));
            }
        }

        [Test]
        public void OnlyTheRealGamesPackageIsARelease()
        {
            // (which package that is: LoneWolfArena/tools/release_identity.txt, with every other place that names it:
            // ServerVersionRulesTests)
            Assert.That(BuildInfo.IsReleasePackage(BuildInfo.ReleasePackage), Is.True);
            Assert.That(BuildInfo.IsReleasePackage("com.lonewolf.arena.unity"), Is.False, "the test app");
            Assert.That(BuildInfo.IsReleasePackage("com.lonewolf.arena.unity.goldens"), Is.False, "the golden runner");
            Assert.That(BuildInfo.IsReleasePackage(BuildInfo.TestWorldPackage), Is.False, "the test world's app");
            Assert.That(BuildInfo.IsReleasePackage(BuildInfo.ReleasePackage + ".unity"), Is.False);
            Assert.That(BuildInfo.IsReleasePackage(BuildInfo.ReleasePackage.ToUpperInvariant()), Is.False, "package names are compared exactly");
            Assert.That(BuildInfo.IsReleasePackage(BuildInfo.ReleasePackage + " "), Is.False);
            Assert.That(BuildInfo.IsReleasePackage(""), Is.False);
            Assert.That(BuildInfo.IsReleasePackage(null), Is.False);
        }

        [Test]
        public void TheLiveWritesSwitchIsOneDefine()
        {
            // ServerConfig's #if (Tools/check_project.py holds the two to the same name, and refuses it anywhere but the
            // release mode's build): the Server tests check that no run of theirs has it.
            Assert.That(BuildInfo.LiveWritesDefine, Is.EqualTo("WA_LIVE_WRITES"));
        }

        // THE LIVE-TEST BUILD (sp-release): its define, its marker, and the test accounts it may carry

        const string A = "0123456789abcdef0123456789abcdef";
        const string B = "fedcba9876543210fedcba9876543210";
        const string C = "00000000000000000000000000000000";
        const string D = "ffffffffffffffffffffffffffffffff";

        [Test]
        public void TheLiveTestBuildIsOneDefineAndAMarker()
        {
            Assert.That(BuildInfo.LiveTestDefine, Is.EqualTo("WA_LIVE_TEST"));
            Assert.That(BuildInfo.LiveTestDefine, Is.Not.EqualTo(BuildInfo.LiveWritesDefine));
            Assert.That(BuildInfo.LiveTestSuffix, Is.EqualTo("-LIVETEST"), "what wa-dl's pack step looks for, and Tools/build_apk.sh");
            Assert.That(BuildInfo.LiveTestBanner, Is.EqualTo("TEST BUILD - NOT FOR PLAYERS"));
            Assert.That(BuildInfo.LiveTestAccountsResource, Is.EqualTo("LiveTestAccounts"), "Tools/check_project.py's LIVE_TEST_ACCOUNTS");
            Assert.That(BuildInfo.LiveTestMaxAccounts, Is.EqualTo(4));
        }

        [Test]
        public void AnAccountIdIs32LowerCaseHexDigits()
        {
            foreach (string id in new[] { A, B, C, D })
                Assert.That(BuildInfo.IsAccountId(id), Is.True, id);
            foreach (string id in new[] { null, "", A.Substring(1), A + "0", "0123456789ABCDEF0123456789abcdef", "0123456789abcdef0123456789abcdeg",
                         " " + A.Substring(1), "0123456789abcdef-123456789abcdef", "\u0660123456789abcdef0123456789abcdef" })
                Assert.That(BuildInfo.IsAccountId(id), Is.False, id ?? "null");
        }

        [Test]
        public void ALiveTestBuildNamesOneToFourTestAccounts()
        {
            Assert.That(BuildInfo.LiveTestAccountsProblem(A, out string[] ids), Is.Null);
            Assert.That(ids, Is.EqualTo(new[] { A }));
            Assert.That(BuildInfo.LiveTestAccountsProblem(A + "," + B, out ids), Is.Null);
            Assert.That(ids, Is.EqualTo(new[] { A, B }));
            Assert.That(BuildInfo.LiveTestAccountsProblem(" " + B + "\r\n" + A + "\t,\n", out ids), Is.Null, "commas, spaces, tabs, line breaks");
            Assert.That(ids, Is.EqualTo(new[] { B, A }), "in their order");
            Assert.That(BuildInfo.LiveTestAccountsProblem(A + "," + A + "," + B, out ids), Is.Null);
            Assert.That(ids, Is.EqualTo(new[] { A, B }), "one named twice counts once");
            Assert.That(BuildInfo.LiveTestAccountsProblem(string.Join(",", A, B, C, D), out ids), Is.Null);
            Assert.That(ids, Has.Length.EqualTo(4));

            Assert.That(BuildInfo.LiveTestAccountsProblem(string.Join(",", A, B, C, D, "1111111111111111111111111111111a"), out ids),
                Is.EqualTo("a live-test build names 1 to 4 test accounts, not 5"));
            Assert.That(ids, Is.Empty);
            foreach (string none in new[] { null, "", " ", ",,", "\n" })
            {
                Assert.That(BuildInfo.LiveTestAccountsProblem(none, out ids), Is.EqualTo("a live-test build names 1 to 4 test accounts, not 0"));
                Assert.That(ids, Is.Empty);
            }
            Assert.That(BuildInfo.LiveTestAccountsProblem(A + ",0123456789ABCDEF0123456789abcdef", out ids),
                Is.EqualTo("not an account id (32 lower-case hex digits): 0123456789ABCDEF0123456789abcdef"));
            Assert.That(ids, Is.Empty, "one bad id: none");
            Assert.That(BuildInfo.LiveTestAccountsProblem(A + ";" + B, out ids), Does.StartWith("not an account id"), "a semicolon is no separator");
        }
    }
}
