// The IL2CPP golden runner (PLAN 3.6; Tests/GoldenRunner, Editor/GoldenBuild.cs). The runner itself runs only in the
// goldens APK, on a phone (`uwrun apk <worktree> <out.apk> goldens`; the integrator runs it: Tools/AGENTS.txt). These
// tests drive its engine (GoldenRun) in the Editor as the runner drives it there, on the sample suites of
// GoldenRunnerSamples.cs and on core's own golden suites, and check what the build packs and what run.txt says.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.EditorTools.Tests.GoldenRunnerSamples;
using WolfArena.Goldens;

namespace WolfArena.EditorTools.Tests
{
    public class GoldenRunnerTests
    {
        /// <summary>The sample suites' category (GoldenRunnerSamples.cs): only these tests' runs select it.</summary>
        public const string Samples = "GoldenRunnerSample";

        const string SamplePrefix = "[LoneWolf] golden WolfArena.EditorTools.Tests.GoldenRunnerSamples.";

        /// <summary>What a sample whose attribute throws while NUnit reads it says (NotInTheAppAttribute).</summary>
        const string NotLoaded = "An exception was thrown while loading the test. System.MissingMethodException: the build left it out";

        CultureInfo culture, uiCulture, defaultCulture, defaultUiCulture;
        string temp;

        [SetUp]
        public void SaveTheCultures()
        {
            culture = Thread.CurrentThread.CurrentCulture;
            uiCulture = Thread.CurrentThread.CurrentUICulture;
            defaultCulture = CultureInfo.DefaultThreadCurrentCulture;
            defaultUiCulture = CultureInfo.DefaultThreadCurrentUICulture;
        }

        [TearDown]
        public void PutThemBack()
        {
            Switch.Armed = false;
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = uiCulture;
            CultureInfo.DefaultThreadCurrentCulture = defaultCulture;
            CultureInfo.DefaultThreadCurrentUICulture = defaultUiCulture;
            if (temp != null && Directory.Exists(temp))
                Directory.Delete(temp, true);
            temp = null;
        }

        /// <summary>A new empty folder in the project's Temp (inside the slot); TearDown deletes it.</summary>
        string Temp()
        {
            temp = Path.GetFullPath(Path.Combine("Temp", "GoldenRunnerTests-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(temp);
            return temp;
        }

        /// <summary>The sample suites run as the runner runs a test assembly, in <paramref name="cultureName"/> (as the
        /// runner sets it); their lines in ordinal order, each one also in <paramref name="heard"/> as it ended.</summary>
        static List<string> RunSamples(string cultureName, List<string> heard, bool armed = true)
        {
            GoldenRun.UseCulture(cultureName);
            Switch.Armed = armed;
            try
            {
                List<SuiteResult> results = GoldenRun.Run(typeof(Switch).Assembly, Samples, r =>
                {
                    lock (heard)
                        heard.Add(r.Line);
                });
                List<string> lines = results.ConvertAll(r => r.Line);
                lines.Sort(StringComparer.Ordinal);
                return lines;
            }
            finally
            {
                Switch.Armed = false;
            }
        }

        [Test]
        public void CoresOwnGoldenSuitePassesThroughTheRunnerInGerman()
        {
            // Core's and the server's golden suites, found by their category as the goldens APK finds them, and run in
            // German: Wa1GoldenTests (the server's signed text against Goldens/Server/wa1.json, what the Godot game itself
            // signs), and the suites whose values are typed by hand, which run on a phone as well (Wa1Tests, BuildInfoTests).
            // A suite that needs more of the machine than Goldens and a temporary folder has no mark and never runs there.
            GoldenRun.UseCulture(GoldenRun.Culture);
            var lines = new List<string>();
            foreach (string name in new[] { "WolfArena.Server.Tests", "WolfArena.Core.Tests" })
            {
                Assembly assembly = GoldenRun.Load(name, out SuiteResult missing);
                Assert.That(missing, Is.Null, name);
                lines.AddRange(GoldenRun.Run(assembly, GoldenRun.Category).ConvertAll(r => r.Line));
            }
            Assert.That(lines, Does.Contain("[LoneWolf] golden WolfArena.Server.Tests.Wa1GoldenTests PASS 5 / FAIL 0"));
            foreach (string there in new[] { "Server.Tests.Wa1Tests", "Core.Tests.BuildInfoTests", "Core.Tests.FrameMeterTests" })
                Assert.That(lines, Has.Some.Contains("." + there + " PASS "), "a suite that needs nothing of the machine runs in the app");
            foreach (string here in new[] { "LicencesTests", "OpenPlacesTests", "ServerCodeTests", "LocalMoneyTests", "LoopbackHttpTests" })
                Assert.That(lines, Has.None.Contains("." + here + " "), "a suite without the category never runs in the app");
        }

        [Test]
        public void EachSuiteIsOneLineAsItEnds()
        {
            var heard = new List<string>();
            List<string> lines = RunSamples(GoldenRun.Culture, heard);
            Assert.That(lines, Is.EqualTo(new[]
            {
                SamplePrefix + "AllPass PASS 4 / FAIL 0",
                SamplePrefix + "DoesNotLoad PASS 0 / FAIL 1 its tests did not load: " + NotLoaded,
                SamplePrefix + "InGerman PASS 2 / FAIL 0",
                SamplePrefix + "OneFails PASS 1 / FAIL 1 Second: Expected: 2 But was: 3",
                SamplePrefix + "OneMarkedTestDoesNotLoad PASS 0 / FAIL 1 its tests did not load: " + NotLoaded,
                SamplePrefix + "OnlyOneTestMarked PASS 1 / FAIL 0",
                SamplePrefix + "SetUpThrows PASS 0 / FAIL 2 A: OneTimeSetUp: System.InvalidOperationException : no fixture here",
                SamplePrefix + "Skips PASS 1 / FAIL 0 / SKIP 1",
                SamplePrefix + "SomeLeftOut PASS 2 / FAIL 0",
            }));
            heard.Sort(StringComparer.Ordinal);
            Assert.That(heard, Is.EqualTo(lines), "each suite heard as it ended");
        }

        [Test]
        public void InEnglishTheGermanSampleFails()
        {
            // What the runner's culture is for: the same suite on a phone in English misses the mistake.
            List<string> lines = RunSamples("en-US", new List<string>());
            string german = lines.Find(l => l.StartsWith(SamplePrefix + "InGerman ", StringComparison.Ordinal));
            Assert.That(german, Does.StartWith(SamplePrefix + "InGerman PASS 0 / FAIL 2 Number: "));
            Assert.That(german, Does.Contain("Expected: \"1,5\" But was: \"1.5\""));
        }

        [Test]
        public void TheSamplesNeverFailARunButTheirOwn()
        {
            // A run that selects their category by hand finds them all ignored; no category, nothing at all.
            List<string> lines = RunSamples(GoldenRun.Culture, new List<string>(), false);
            Assert.That(lines.Count, Is.EqualTo(9));
            Assert.That(lines, Has.All.Contains(" PASS 0 / FAIL 0"));
            Switch.Armed = true;
            Assert.That(GoldenRun.Run(typeof(Switch).Assembly, "NoSuchCategory"), Is.Empty);
        }

        [Test]
        public void TheRunnersOwnChecksAreAGoldenSuiteThatWaitsForTheRunner()
        {
            // RunnerChecks runs first in the APK; anywhere else (Running false) its tests are ignored.
            Assert.That(GoldenRunner.Running, Is.False);
            List<SuiteResult> results = GoldenRun.Run(typeof(GoldenRunner).Assembly, GoldenRun.Category);
            Assert.That(results.ConvertAll(r => r.Line),
                Is.EqualTo(new[] { "[LoneWolf] golden WolfArena.Goldens.RunnerChecks PASS 0 / FAIL 0 / SKIP 4" }));
        }

        [Test]
        public void ASuiteIsOneLineAndTheLastLineAddsThemUp()
        {
            GoldenRun.UseCulture(GoldenRun.Culture);
            var pass = new SuiteResult("A.Suite", 1234, 0, 0, null);
            var skip = new SuiteResult("B.Suite", 2, 0, 1, null);
            var fail = new SuiteResult("C.Suite", 1, 2, 0, "Second: Expected: 2 But was: 3");
            Assert.That(pass.Line, Is.EqualTo("[LoneWolf] golden A.Suite PASS 1234 / FAIL 0"), "numbers as the Godot game writes them, in German too");
            Assert.That(skip.Line, Is.EqualTo("[LoneWolf] golden B.Suite PASS 2 / FAIL 0 / SKIP 1"));
            Assert.That(fail.Line, Is.EqualTo("[LoneWolf] golden C.Suite PASS 1 / FAIL 2 Second: Expected: 2 But was: 3"));
            Assert.That(new SuiteResult("D", 1, 0, 0, "old").Line, Is.EqualTo("[LoneWolf] golden D PASS 1 / FAIL 0"), "a failure only when one failed");
            Assert.That(GoldenRun.AllLine(new[] { pass, skip, fail }, "2 test assemblies, de-DE, IL2CPP, 1.5 s"),
                Is.EqualTo("[LoneWolf] golden ALL PASS 1237 / FAIL 2 / SKIP 1 (3 suites, 2 test assemblies, de-DE, IL2CPP, 1.5 s)"));
            Assert.That(GoldenRun.AllLine(new[] { skip }, "how"), Is.EqualTo("[LoneWolf] golden ALL PASS 2 / FAIL 0 / SKIP 1 (1 suite, how)"));
            Assert.That(GoldenRun.AllLine(new SuiteResult[0], "how"), Is.EqualTo("[LoneWolf] golden ALL PASS 0 / FAIL 1 no golden suite ran (how)"),
                "a build that packed no suite never looks green");
        }

        [Test]
        public void AFailureIsOneLineOfAtMost300Characters()
        {
            Assert.That(GoldenRun.OneLine("  Expected: 2\n  But was:  3\r\n"), Is.EqualTo("Expected: 2 But was: 3"));
            Assert.That(GoldenRun.OneLine(null), Is.EqualTo(""));
            Assert.That(GoldenRun.OneLine(new string('x', 300)), Is.EqualTo(new string('x', 300)));
            Assert.That(GoldenRun.OneLine(new string('x', 400)), Is.EqualTo(new string('x', 297) + "..."));
            // Never half a character: a wolf face (two UTF-16 units) across the cut goes whole.
            Assert.That(GoldenRun.OneLine(new string('x', 296) + "\U0001F43A" + new string('y', 10)), Is.EqualTo(new string('x', 296) + "..."));
            Assert.That(GoldenRun.OneLine(new string('x', 295) + "\U0001F43A" + new string('y', 10)),
                Is.EqualTo(new string('x', 295) + "\U0001F43A" + "..."));
        }

        [Test]
        public void ATestAssemblyTheAppLacksIsAFailedSuite()
        {
            Assert.That(GoldenRun.Load("WolfArena.NoSuch.Tests", out SuiteResult missing), Is.Null);
            Assert.That(missing.Line, Does.StartWith("[LoneWolf] golden WolfArena.NoSuch.Tests PASS 0 / FAIL 1 the test assembly is not in the app: "));
            Assert.That(missing.Line, Does.Not.Contain("\n"));
            Assert.That(GoldenRun.Load("WolfArena.Editor.Tests", out missing), Is.SameAs(typeof(GoldenRunnerTests).Assembly));
            Assert.That(missing, Is.Null);
        }

        [Test]
        public void TheBuildAndTheRunnerAgree()
        {
            Assert.That(GoldenBuild.Package, Is.EqualTo("com.lonewolf.arena.unity.goldens"));
            Assert.That(BuildInfo.IsReleasePackage(GoldenBuild.Package), Is.False);
            Assert.That(Type.GetType(GoldenBuild.RunnerType), Is.EqualTo(typeof(GoldenRunner)));
            Assert.That(typeof(GoldenRunner).Assembly.GetName().Name, Is.EqualTo(GoldenBuild.RunnerAssembly));
            Assert.That(GoldenBuild.StreamingAssets, Is.EqualTo("Assets/StreamingAssets"));
            Assert.That(GoldenBuild.Packed, Is.EqualTo(GoldenBuild.StreamingAssets + "/" + GoldenRunner.Folder));
            Assert.That(GoldenBuild.RunFileName, Is.EqualTo(GoldenRunFile.Name));
            Assert.That(GoldenBuild.RunHead, Is.EqualTo(GoldenRunFile.Head));
            Assert.That(GoldenRun.Category, Is.EqualTo("Golden"));
            Assert.That(GoldenRun.LeftOut, Is.EqualTo("NotOnThePhone"));
            Assert.That(GoldenRun.Culture, Is.EqualTo("de-DE"));
        }

        [Test]
        public void AWorktreeBuildsNoGoldenRunnerForThePhone()
        {
            // In a worktree, and in a slot uwrun mirrored from one, the runner and the engine-free test assemblies are
            // Editor-only: the game's APK never holds them, and BuildGoldensApk refuses a slot uwrun did not prepare,
            // before it changes anything. (These checks come first: Prepare must never run in a prepared slot here.)
            List<string> player = GoldenBuild.PlayerTestAssemblies(Path.Combine(UnityEngine.Application.dataPath, "WolfArena", "Tests"));
            Assert.That(player, Does.Not.Contain(GoldenBuild.RunnerAssembly));
            Assert.That(player, Does.Not.Contain("WolfArena.Core.Tests"));
            Assert.That(player, Does.Not.Contain("WolfArena.Server.Tests"));
            var saved = new GoldenBuild.Saved();
            var e = Assert.Throws<InvalidOperationException>(() => GoldenBuild.Prepare(saved));
            Assert.That(e.Message, Does.Contain("`uwrun apk <worktree> <out.apk> goldens`"));
            Assert.That(saved.Started, Is.False, "nothing changed");
            GoldenBuild.Restore(saved);
        }

        [Test]
        public void ThePhoneGetsTheTestAssembliesBuiltForAndroid()
        {
            string tests = Temp();
            void Asmdef(string area, string name, string include, string exclude)
            {
                Directory.CreateDirectory(Path.Combine(tests, area));
                File.WriteAllText(Path.Combine(tests, area, name + ".asmdef"),
                    "{ \"name\": \"" + name + "\", \"includePlatforms\": " + include + ", \"excludePlatforms\": " + exclude + " }");
            }
            Asmdef("A", "WolfArena.A.Tests", "[]", "[]");
            Asmdef("B", "WolfArena.B.Tests", "[\"Editor\"]", "[]");
            Asmdef("C", "WolfArena.C.Tests", "[\"Android\"]", "[]");
            Asmdef("D", "WolfArena.D.Tests", "[]", "[\"Android\"]");
            Asmdef("E", "Other.E.Tests", "[]", "[]");
            Asmdef("F", "WolfArena.F.Tests", "[\"Editor\", \"Android\"]", "[]");
            Assert.That(GoldenBuild.PlayerTestAssemblies(tests), Is.EqualTo(new[] { "WolfArena.A.Tests", "WolfArena.C.Tests", "WolfArena.F.Tests" }));
            Assert.That(GoldenBuild.PlayerTestAssemblies(Path.Combine(tests, "None")), Is.Empty);
        }

        [Test]
        public void TheBuildPacksWhatTheSuitesReadAndTheRunnerUnpacksIt()
        {
            string root = Temp();
            string goldens = Path.Combine(root, "Goldens");
            void Put(string path, string text)
            {
                string full = Path.Combine(goldens, path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllText(full, text, new UTF8Encoding(false));
            }
            Put("Core/index.json", "{}");
            Put("Core/b.json", "[1,2]");
            Put("Crypto/key1_public.txt", "ÄÖ\n");
            Put("Social/chat/only_bak.chat.json.bak", "{\"a\":1}");   // data, whatever its name says
            Put("Core/make_core.gd", "extends SceneTree");            // the makers: no test reads them
            Put("World/make_map_colliders.py", "print()");
            Put("Core/index.json.meta", "guid");                       // Unity's and code
            Put("Core/Helper.cs", "class Helper {}");
            Put("Match/local_match.mjs", "process.exit()");            // a server for a test on this machine
            Put("Money/seed.sql", "SELECT 1;");
            Put("UI/Screens/Any/any.json", "{}");                      // only suites with the engine read these
            Put("World/fx_frames_90.json", "[]");
            Put(".git/x.json", "{}");                                  // dot folders and files
            Put("Core/.DS_Store", "x");
            string into = Path.Combine(root, "Packed");
            List<(string Path, long Bytes)> files = GoldenBuild.Pack(goldens, into);
            Assert.That(files.ConvertAll(f => f.Path + " " + f.Bytes.ToString(CultureInfo.InvariantCulture)), Is.EqualTo(new[]
            {
                "Core/b.json 5", "Core/index.json 2", "Crypto/key1_public.txt 5", "Social/chat/only_bak.chat.json.bak 7",
            }));
            Assert.That(Directory.GetFiles(into, "*", SearchOption.AllDirectories).Length, Is.EqualTo(4));
            Assert.That(GoldenBuild.Pack(Path.Combine(root, "NoGoldens"), into), Is.Empty);

            // run.txt as the build writes it reads back as written; the runner unpacks each file, byte for byte.
            string text = GoldenBuild.RunText(new[] { "WolfArena.Core.Tests", "WolfArena.Server.Tests" }, files);
            Assert.That(text, Does.StartWith("wolfarena goldens 1\nassembly WolfArena.Core.Tests\nassembly WolfArena.Server.Tests\nfile 5 Core/b.json\n"));
            GoldenRunFile run = GoldenRunFile.Parse(text);
            Assert.That(run.Assemblies, Is.EqualTo(new[] { "WolfArena.Core.Tests", "WolfArena.Server.Tests" }));
            Assert.That(run.Format(), Is.EqualTo(text));
            string work = Path.Combine(root, "Work");
            foreach (GoldenFile file in run.Files)
            {
                string packed = Path.Combine(into, "Goldens", file.Path.Replace('/', Path.DirectorySeparatorChar));
                string to = GoldenRunFile.Unpack(work, file, File.ReadAllBytes(packed));
                Assert.That(to, Is.EqualTo(Path.Combine(work, GoldenRunFile.GoldensFolder, file.Path.Replace('/', Path.DirectorySeparatorChar))));
                Assert.That(File.ReadAllBytes(to), Is.EqualTo(File.ReadAllBytes(Path.Combine(goldens, file.Path.Replace('/', Path.DirectorySeparatorChar)))));
            }
            // A read that came back short is an error, never a smaller golden.
            GoldenFile first = run.Files[0];
            Assert.Throws<IOException>(() => GoldenRunFile.Unpack(work, first, new byte[first.Bytes - 1]));
            Assert.Throws<IOException>(() => GoldenRunFile.Unpack(work, first, null));
        }

        /// <summary>
        /// The golden files the build leaves out for being read by no suite of the app (GoldenBuild.NotRead): each line stands
        /// for a file, and no test of the app's names one. A suite whose file stayed behind would fail on the phone alone,
        /// after an APK build. (A name that a packed file has too says nothing here: Match/motion_vectors.json,
        /// Tour/index.json.)
        /// </summary>
        [Test]
        public void WhatTheBuildLeavesOutNoSuiteOfTheAppReads()
        {
            string goldens = Path.GetFullPath("Goldens");
            var packed = new HashSet<string>(StringComparer.Ordinal);
            var leftOut = new List<string>();
            foreach (string file in Directory.GetFiles(goldens, "*", SearchOption.AllDirectories))
            {
                string path = file.Substring(goldens.Length + 1).Replace('\\', '/');
                if (GoldenBuild.Packs(path))
                    packed.Add(Path.GetFileName(path));
                else if (Array.Exists(GoldenBuild.NotRead, line => GoldenBuild.Fits(path, line)))
                    leftOut.Add(path);
            }
            foreach (string line in GoldenBuild.NotRead)
                Assert.That(leftOut.Exists(path => GoldenBuild.Fits(path, line)), Is.True, "a file of Goldens/ for " + line);
            leftOut.RemoveAll(path => packed.Contains(Path.GetFileName(path)));
            Assert.That(leftOut.Count, Is.GreaterThan(40), "files with a name of their own");

            var readers = new List<string>();
            foreach (string assembly in GoldenWholeAppTests.TestAssembliesOfTheApp())
            {
                string area = assembly.Substring("WolfArena.".Length, assembly.Length - "WolfArena.".Length - ".Tests".Length);
                string tests = Path.Combine(UnityEngine.Application.dataPath, "WolfArena", "Tests", area);
                foreach (string file in Directory.GetFiles(tests, "*.cs", SearchOption.AllDirectories))
                {
                    string code = File.ReadAllText(file);
                    foreach (string path in leftOut)
                    {
                        string end = Path.GetFileName(path) + "\"";
                        if (code.Contains("\"" + end) || code.Contains("/" + end))
                            readers.Add(area + "/" + Path.GetFileName(file) + " names " + path);
                    }
                }
            }
            Assert.That(readers, Is.Empty, "a suite of the app needs it: take its line out of GoldenBuild.NotRead");
        }

        /// <summary>Runs <paramref name="run"/> as the player runs the runner's coroutine: what it yields (a web request, a
        /// coroutine of its own) is waited for, one Editor update at a time.</summary>
        static IEnumerator AsTheRunnerRunsIt(IEnumerator run)
        {
            while (run.MoveNext())
            {
                if (run.Current is IEnumerator inner)
                {
                    IEnumerator part = AsTheRunnerRunsIt(inner);
                    while (part.MoveNext())
                        yield return null;
                }
                else if (run.Current is UnityEngine.AsyncOperation asked)
                {
                    while (!asked.isDone)
                        yield return null;
                }
                else
                {
                    yield return null;
                }
            }
        }

        [UnityTest]
        public IEnumerator AnEmptyFileIsAFileOnThePhoneToo()
        {
            // The packed files come out of the APK through UnityWebRequest, which answers null, not an empty array, for a
            // file of 0 bytes (Goldens/Save/profile/empty.json: a save file that a full disk left empty). A file:// URL
            // goes the same way here.
            string root = Temp();
            string goldens = Path.Combine(root, "Goldens");
            foreach (var (path, text) in new[] { ("Core/a.json", "[1]"), ("Save/profile/empty.json", ""), ("Save/z.json", "{}") })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(goldens, path)));
                File.WriteAllText(Path.Combine(goldens, path), text, new UTF8Encoding(false));
            }
            string packed = Path.Combine(root, "Packed"), work = Path.Combine(root, "Work");
            GoldenRunFile run = GoldenRunFile.Parse(GoldenBuild.RunText(new[] { "WolfArena.Core.Tests" }, GoldenBuild.Pack(goldens, packed)));
            Assert.That(run.Files.ConvertAll(f => f.Path + " " + f.Bytes.ToString(CultureInfo.InvariantCulture)),
                Is.EqualTo(new[] { "Core/a.json 3", "Save/profile/empty.json 0", "Save/z.json 2" }));

            var done = new List<GoldenFile>();
            string failed = null;
            yield return AsTheRunnerRunsIt(GoldenRunner.UnpackAll(new Uri(packed).AbsoluteUri, work, run.Files, GoldenRunner.Read, done, e => failed = e));
            Assert.That(failed, Is.Null);
            Assert.That(done.ConvertAll(f => f.Path), Is.EqualTo(run.Files.ConvertAll(f => f.Path)));
            foreach (GoldenFile file in run.Files)
            {
                string there = Path.Combine(work, GoldenRunFile.GoldensFolder, file.Path);
                Assert.That(File.Exists(there), Is.True, file.Path);
                Assert.That(File.ReadAllBytes(there), Is.EqualTo(File.ReadAllBytes(Path.Combine(goldens, file.Path))), file.Path);
            }
            Assert.That(GoldenRunFile.OnDisk(work), Is.EqualTo("3 golden files (5 bytes)"));

            // The runner's line counts the disk, not the list: with one file gone it says so.
            File.Delete(Path.Combine(work, GoldenRunFile.GoldensFolder, "Save/profile/empty.json"));
            Assert.That(GoldenRunFile.OnDisk(work), Is.EqualTo("2 golden files (5 bytes)"));
        }

        [Test]
        public void AFileThatCouldNotBeReadFailsTheRunWithItsName()
        {
            var files = new List<GoldenFile> { new GoldenFile("Core/a.json", 3), new GoldenFile("Save/b.json", 2), new GoldenFile("Save/c.json", 1) };
            // How the read of the second file ends, and what the run says of it.
            foreach (var (how, end, says) in new (string, Action<Action<byte[]>, Action<string>>, string)[]
            {
                ("the APK does not have it", (got, failed) => failed("404 Not Found"), "404 Not Found"),
                ("an error without a text", (got, failed) => failed(null), "nothing read, the build packed 2"),
                ("no bytes", (got, failed) => got(null), "nothing read, the build packed 2"),
                ("no answer at all", (got, failed) => { }, "nothing read, the build packed 2"),
                ("an empty answer for a file that is not empty", (got, failed) => got(new byte[0]), "0 bytes read, the build packed 2"),
                ("half of it", (got, failed) => got(new byte[1]), "1 bytes read, the build packed 2"),
            })
            {
                string work = Path.Combine(Temp(), "Work");
                IEnumerator Read(string path, Action<byte[]> got, Action<string> failed)
                {
                    if (path == "packed/Goldens/Save/b.json")
                        end(got, failed);
                    else
                        got(new byte[path == "packed/Goldens/Core/a.json" ? 3 : 1]);
                    yield break;
                }
                var done = new List<GoldenFile>();
                var heard = new List<string>();
                IEnumerator run = AsTheRunnerRunsIt(GoldenRunner.UnpackAll("packed", work, files, Read, done, heard.Add));
                while (run.MoveNext())
                {
                }
                Assert.That(heard.Count, Is.EqualTo(1), how);
                Assert.That(heard[0], Does.StartWith("cannot unpack Goldens/Save/b.json: "), how);
                Assert.That(heard[0], Does.Contain(says), how);
                Assert.That(done.ConvertAll(f => f.Path), Is.EqualTo(new[] { "Core/a.json" }), how + ": neither it nor what comes after it counts");
                Assert.That(GoldenRunFile.OnDisk(work), Is.EqualTo("1 golden file (3 bytes)"), how);
                Directory.Delete(temp, true);
            }
        }

        [Test]
        public void ARunFileThatCouldLeaveItsFolderIsRefused()
        {
            string head = GoldenRunFile.Head + "\n";
            foreach (string bad in new[]
            {
                "", "wolfarena goldens 2\n", head + "something else\n",
                head + "assembly\n", head + "assembly Bad Name\n", head + "assembly ../x\n",
                head + "file 12\n", head + "file 12 \n", head + "file x Core/a.json\n", head + "file -1 Core/a.json\n",
                head + "file 12 ../a.json\n", head + "file 12 Core/../../a.json\n", head + "file 12 /etc/passwd\n",
                head + "file 12 Core//a.json\n", head + "file 12 Core/./a.json\n", head + "file 12 Core\\a.json\n",
                head + "file 12 C:a.json\n", head + "file 12 a\u0007b.json\n",
            })
            {
                Assert.Throws<FormatException>(() => GoldenRunFile.Parse(bad), bad);
            }
            var negative = new GoldenRunFile();
            negative.Files.Add(new GoldenFile("Core/a.json", -1));
            Assert.Throws<FormatException>(() => negative.Format());

            // Windows line ends and blank lines are read; a path keeps its blanks.
            GoldenRunFile run = GoldenRunFile.Parse(GoldenRunFile.Head + "\r\n\r\nassembly WolfArena.Core.Tests\r\nfile 3 Core/a b.json\r\n");
            Assert.That(run.Assemblies, Is.EqualTo(new[] { "WolfArena.Core.Tests" }));
            Assert.That(run.Files.Count, Is.EqualTo(1));
            Assert.That(run.Files[0].Path, Is.EqualTo("Core/a b.json"));
            Assert.That(run.Files[0].Bytes, Is.EqualTo(3));
        }
    }
}
