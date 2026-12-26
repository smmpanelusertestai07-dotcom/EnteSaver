using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Server.Tests
{
    /// <summary>
    /// THE RULES THAT COMPARE VERSIONS (BuildInfo.Reported lists them), each with what a release, a test build and the Editor
    /// give it. PAID ROOMS NEED VERSION (paid_min_version) is compared by the server with the name of the account's last hello:
    /// here by the server's own code, server/src/settings.js, which node runs (as Wa1NodeCheckTests: under dotnet the worktree's
    /// server, in a Unity slot the one LW_SERVER_CODE names, else skipped with the reason). MINIMUM GAME VERSION
    /// (min_version_code) is compared by the game with the versionCode it is installed with (ServerApi.UpdateNeeded). And the
    /// lists of the versions that went out, this game's (BuildInfo.UnityReleases) and the servers', are the same.
    /// </summary>
    public class ServerVersionRulesTests
    {
        const string TestApp = "com.lonewolf.arena.unity";
        static readonly string LiveTest = BuildInfo.UnityVersionName + BuildInfo.LiveTestSuffix;
        static readonly string TestWorld = BuildInfo.UnityVersionName + BuildInfo.TestWorldSuffix;

        [SetUp]
        [TearDown]
        public void TheAppIsNotKnown() => BuildInfo.ResetForTests();

        /// What the first hello of an app installed as `package` `name` says it is, as the server reads it.
        static string HelloOf(string package, string name)
        {
            BuildInfo.SetInstalled(package, name);
            var http = new FakeHttp();
            var api = new ServerApi(http, new TestClock(), null, null, new TestLog()) { Cloud = new GoldenCloud() };
            api.Hello();
            Assert.That(http.Sent, Has.Count.EqualTo(1));
            Assert.That(FakeHttp.PathOf(http.Sent[0]), Is.EqualTo("/v1/hello"));
            Assert.That(GodotJson.TryParse(http.Sent[0].Body, out object body, out _, out _), Is.True);
            return (string)((GDict)body)["ver"];
        }

        [Test]
        public void HelloSaysTheReleasesOwnVersionName()
        {
            foreach (string name in new[] { "1.15.0", "1.16", "2.0.0", "9999.9999.9999.9999" })
                Assert.That(HelloOf(BuildInfo.ReleasePackage, name), Is.EqualTo(name));
        }

        [Test]
        public void HelloSaysThatATestBuildOrTheEditorIsOne()
        {
            foreach ((string package, string name) in new[] { (TestApp, BuildInfo.UnityVersionName), (TestApp, LiveTest), (BuildInfo.TestWorldPackage, TestWorld) })
            {
                string said = GStr.Left(name, (int)ServerApi.VER_MAX);
                Assert.That(said, Does.StartWith(BuildInfo.UnityVersionName + "-").Or.EqualTo(BuildInfo.UnityVersionName),
                    "the server hears the build's number whole, and where its kind begins: " + name);
                Assert.That(HelloOf(package, name), Is.EqualTo(said));
            }
            Assert.That(HelloOf(TestApp, "1.15.0"), Is.EqualTo(BuildInfo.UnityVersionName), "a plain name without the release's package");
        }

        /// PAID ROOMS NEED VERSION: '' takes every game; a minimum takes the releases from it on (number by number), the last
        /// Godot game only up to its own version, and no test build. The owner can ask for exactly the version of any release.
        [Test]
        public void PaidRoomsNeedVersionTakesTheReleasesFromTheMinimumOn()
        {
            var asked = new List<(string Ver, string Min, bool Takes)>
            {
                ("1.15.0", "", true), ("1.15.0", "1.14.1", true), ("1.15.0", "1.15", true), ("1.15.0", "1.15.0", true),
                ("1.15.0", "1.15.1", false), ("1.15.0", "2.0", false), ("1.16", "1.15.9", true), ("2.0.0", "1.99.99", true),
                (BuildInfo.Version, "", true), (BuildInfo.Version, "1.14.1", true), (BuildInfo.Version, "1.15.0", false),
            };
            var cases = new List<object>();
            foreach ((string ver, string min, bool _) in asked)
                cases.Add(new List<object> { ver == BuildInfo.Version ? ver : HelloOf(BuildInfo.ReleasePackage, ver), min });
            foreach (string name in new[] { BuildInfo.UnityVersionName, LiveTest, TestWorld })
            {
                foreach (string min in new[] { "", "1.0", "1.14.1", "1.15.0" })
                {
                    asked.Add((name, min, min == ""));
                    cases.Add(new List<object> { HelloOf(TestApp, name), min });
                }
            }
            string[] names = { "1.15.0", "1.16", "2.0.0", "1.14.1.1", "9999.9999.9999.9999" };
            var answer = (GDict)RunSettings("({ takes: cases.map(([ver, min]) => S.verAtLeast(ver, min)), "
                + "minimum: names.map((n) => S.checkSetting('paid_min_version', n).ok) })", cases, new List<object>(names));
            var takes = (List<object>)answer["takes"];
            Assert.That(takes, Has.Count.EqualTo(asked.Count));
            for (int i = 0; i < asked.Count; i++)
                Assert.That(takes[i], Is.EqualTo(asked[i].Takes), "the game " + asked[i].Ver + ", the minimum '" + asked[i].Min + "'");
            Assert.That((List<object>)answer["minimum"], Is.EqualTo(new List<object> { true, true, true, true, true }), "a minimum the panel takes");
        }

        /// MINIMUM GAME VERSION: the release with the code n plays while the minimum is at most n.
        [Test]
        public void TheMinimumGameVersionIsComparedWithTheReleasesOwnCode()
        {
            int next = BuildInfo.HighestRelease().Code + 1;
            var api = new ServerApi(null, new TestClock(), null, null, null);
            foreach (int code in new[] { next, next + 1, BuildInfo.TestCodeBase })
            {
                Assert.That(BuildInfo.ReleaseCodeProblem(code), Is.Null, "a release's code: " + code);
                api.InstalledCode = code;
                foreach ((long min, bool update) in new[] { (0L, false), (code - 1L, false), ((long)code, false), (code + 1L, true) })
                {
                    var c = new GDict { ["min_version_code"] = min };
                    api.SetCfg(ServerApi.CleanCfg(c));
                    Assert.That(api.UpdateNeeded(), Is.EqualTo(update), "installed " + code + ", the minimum " + min);
                }
            }
        }

        /// A test build stands for the newest release it knows (BuildInfo.HighestRelease: the last Godot game until a release of
        /// this game is in the table): the owner's minimum for that release never stops it, one above it does.
        [Test]
        public void ATestBuildStandsForTheNewestReleaseItKnows()
        {
            var api = new ServerApi(null, new TestClock(), null, null, null);
            int newest = BuildInfo.HighestRelease().Code;
            foreach (int code in new[] { BuildInfo.UnityVersionCode, BuildInfo.TestCodeBase + 1, 0, -1 })
            {
                api.InstalledCode = code;
                Assert.That(api.InstalledCode, Is.EqualTo(newest), "installed " + code);
                foreach ((long min, bool update) in new[] { ((long)newest, false), (newest + 1L, true) })
                {
                    var c = new GDict { ["min_version_code"] = min };
                    api.SetCfg(ServerApi.CleanCfg(c));
                    Assert.That(api.UpdateNeeded(), Is.EqualTo(update), "installed " + code + ", the minimum " + min);
                }
            }
        }

        /// BuildInfo's releases, tools/version_codes.txt and the crash server's newest code say the same: when one of them is
        /// behind, the one check of the three (LoneWolfArena/tools/qa/release_codes.py) says which, and the command that ends it.
        [Test]
        public void TheListsOfTheVersionsThatWentOutAreTheSame()
        {
            string output = RepositorySays("release_codes.py", "the three lists of the versions that went out");
            Assert.That(output, Does.Contain("the next free code is " + (BuildInfo.HighestRelease().Code + 1)), "the check reads this very table");
        }

        // ... and so do the places that name the release's package and its certificate (the download page, its publishing, the build)
        [Test]
        public void EveryPlaceNamesTheSameReleasePackageAndCertificate()
        {
            string output = RepositorySays("release_identity.py", "the release's package and certificate");
            Assert.That(output, Does.Contain(": package " + BuildInfo.ReleasePackage + ", certificate "), "the check reads this very package");
        }

        // What a check of LoneWolfArena/tools/qa says of this very repository, which it must find in order.
        static string RepositorySays(string script, string what)
        {
            string tree = ServerCode.Tree();
            string check = tree == null ? null : Path.Combine(tree, "tools", "qa", script);
            if (check == null || !File.Exists(check))
                Assert.Ignore("the check of " + what + " (LoneWolfArena/tools/qa/" + script + ") is neither beside this Unity project nor "
                    + "with the server's code that " + ServerCode.EnvName + " names: Tools/dotnet_test.sh runs it");
            string python = Wa1NodeCheckTests.OnPath("python3");
            if (python == null)
                Assert.Ignore("python3 is not on the PATH: the check of " + what + " did not run here");
            string output = Run(python, "-I -B \"" + check + "\"", "", out int exit);
            Assert.That(exit, Is.EqualTo(0), output);
            return output;
        }

        /// What `expression` gives with the server's settings.js as S, `cases` and `names` as they are here: run by node.
        static object RunSettings(string expression, List<object> cases, List<object> names)
        {
            string tree = ServerCode.Tree();
            string settings = tree == null ? null : Path.Combine(tree, "server", "src", "settings.js");
            if (settings == null || !File.Exists(settings))
                Assert.Ignore("the server's code (LoneWolfArena/server/src/settings.js) is neither beside this Unity project nor named by "
                    + ServerCode.EnvName + ": Tools/dotnet_test.sh runs this check");
            string node = Wa1NodeCheckTests.NodeOnPath();
            if (node == null)
                Assert.Ignore("node is not on the PATH: the server's own version rule did not run here");
            string script = "import * as S from " + GodotJson.Stringify(new Uri(settings).AbsoluteUri) + ";\nconst cases = " + GodotJson.Stringify(cases)
                + ", names = " + GodotJson.Stringify(names) + ";\nconsole.log(JSON.stringify(" + expression + "));\n";
            string output = Run(node, "--input-type=module -", script, out int exit);
            Assert.That(exit, Is.EqualTo(0), output);
            Assert.That(GodotJson.TryParse(output.Trim(), out object data, out _, out _), Is.True, output);
            return data;
        }

        /// A program's output (what it says of a fault behind it) and its exit code, with `input` on its standard input: 60 s at most.
        static string Run(string program, string arguments, string input, out int exit)
        {
            var start = new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using (Process p = Process.Start(start))
            {
                var stdout = p.StandardOutput.ReadToEndAsync();
                var stderr = p.StandardError.ReadToEndAsync();
                p.StandardInput.Write(input);
                p.StandardInput.Close();
                if (!p.WaitForExit(60000))
                {
                    p.Kill();
                    Assert.Fail(Path.GetFileName(program) + " did not finish within 60 s");
                }
                p.WaitForExit();
                exit = p.ExitCode;
                return stdout.Result + stderr.Result;
            }
        }
    }
}
