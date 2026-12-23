// The IL2CPP golden runner's engine (PLAN 3.6; core). The goldens APK (`uwrun apk <worktree> <out.apk> goldens`)
// runs the golden suites of the engine-free test assemblies on a phone, under IL2CPP and in German (de-DE), and says
// in logcat how each suite did; GoldenRunner (the APK's one scene) drives it, this file runs the tests. It runs them
// through NUnit's own framework API, with Unity's build of NUnit 3.5 (com.unity.ext.nunit, the one the Unity Test
// Framework runs on phones): the tests run as NUnit runs them in the Editor and under dotnet ([SetUp], [TearDown],
// [OneTimeSetUp], [SetUpFixture], [TestCase], [TestCaseSource], Assert.That).
// A SUITE is a test class (an NUnit fixture) marked [Category("Golden")], or with tests so marked. The mark says WHERE
// it runs: on a phone too, in the code the game's players have. Its tests need nothing of the machine but the Goldens
// folder (what the Godot game or another tool wrote), which the runner unpacks into its current directory (the tests
// find it by walking up from there, as they do in the Editor and under dotnet), and a temporary folder: no server, no
// process, no socket to another program, no other file of the repository, nothing only a run outside a phone build has.
// The single test of such a class that does need one of those is marked [Category("NotOnThePhone")] and stays out, and
// so does a long one whose code the app's other tests run too: the whole app stays under 3 minutes (GoldenWholeAppTests).
// The app is no player's build (the define WA_GOLDENS: GoldenBuild.cs, ServerConfig.PlayerBuild): a server suite names its
// own stand-in in LW_SERVER_URL as in the Editor, and without a name the server is the dead port, never the live one.
// No UnityEngine here: plain C# over NUnit.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
using NUnit.Framework;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Filters;

namespace WolfArena.Goldens
{
    /// <summary>How one suite did: its tests that passed, failed (an exception is a failure too) and did not run
    /// (ignored or inconclusive), and its first failure.</summary>
    public sealed class SuiteResult
    {
        /// <summary>The test class's full name (a whole test assembly's name when the failure is outside its classes).</summary>
        public readonly string Suite;
        public readonly int Pass;
        public readonly int Fail;
        public readonly int Skip;

        /// <summary>"&lt;test&gt;: &lt;message&gt;" of the first test that failed, on one line (null when none did).</summary>
        public readonly string FirstFailure;

        public SuiteResult(string suite, int pass, int fail, int skip, string firstFailure)
        {
            Suite = suite;
            Pass = pass;
            Fail = fail;
            Skip = skip;
            FirstFailure = firstFailure;
        }

        /// <summary>Its logcat line: "[LoneWolf] golden &lt;suite&gt; PASS n / FAIL n &lt;first failure&gt;".</summary>
        public string Line => GoldenRun.Line(this);
    }

    /// <summary>Runs the golden suites of a test assembly and writes their lines.</summary>
    public static class GoldenRun
    {
        /// <summary>The NUnit category that marks a golden suite: [Category("Golden")] on the test class (or on tests).</summary>
        public const string Category = "Golden";

        /// <summary>The NUnit category that keeps a single test of a golden suite, or a single case of one, out of the app
        /// ([Category("NotOnThePhone")] on the test, Category = "NotOnThePhone" in its [TestCase]). Either what it checks is
        /// only there on a developer's machine (how many bytes a thread allocated, which IL2CPP does not count; a source
        /// file of the repository; the relay's switch, which no phone build reads), or it repeats: it takes long, and it
        /// runs no method of the game that the app's other tests do not run.</summary>
        public const string LeftOut = "NotOnThePhone";

        /// <summary>The culture the goldens app runs in (the app's own: the phone's settings are never changed).</summary>
        public const string Culture = "de-DE";

        /// <summary>Every line of the runner starts so, as the Godot game's log lines start with "[LoneWolf] ".</summary>
        public const string Prefix = "[LoneWolf] golden ";

        /// <summary>A failure's text is cut to this many characters: one logcat line.</summary>
        public const int FailureChars = 300;

        /// <summary>The runtime this code runs on: IL2CPP in the APK, Mono in the Editor.</summary>
        public static string Runtime
        {
            get
            {
#if ENABLE_IL2CPP
                return "IL2CPP";
#else
                return "Mono";
#endif
            }
        }

        /// <summary>"[LoneWolf] golden &lt;suite&gt; PASS n / FAIL n", then " / SKIP n" when tests did not run, then the
        /// first failure when one failed.</summary>
        public static string Line(SuiteResult result)
        {
            var line = new StringBuilder(Prefix).Append(result.Suite)
                .Append(" PASS ").Append(Number(result.Pass))
                .Append(" / FAIL ").Append(Number(result.Fail));
            if (result.Skip > 0)
                line.Append(" / SKIP ").Append(Number(result.Skip));
            if (result.Fail > 0 && !string.IsNullOrEmpty(result.FirstFailure))
                line.Append(' ').Append(result.FirstFailure);
            return line.ToString();
        }

        /// <summary>
        /// The last line, all suites together: "[LoneWolf] golden ALL PASS n / FAIL n (k suites, &lt;how&gt;)". No suite at
        /// all is a failure ("FAIL 1 no golden suite ran"): a build that packed no suite must never look green.
        /// </summary>
        public static string AllLine(ICollection<SuiteResult> results, string how)
        {
            int pass = 0, fail = 0, skip = 0;
            foreach (SuiteResult r in results)
            {
                pass += r.Pass;
                fail += r.Fail;
                skip += r.Skip;
            }
            var line = new StringBuilder(Prefix).Append("ALL PASS ").Append(Number(pass)).Append(" / FAIL ");
            if (results.Count == 0)
                return line.Append("1 no golden suite ran (").Append(how).Append(')').ToString();
            line.Append(Number(fail));
            if (skip > 0)
                line.Append(" / SKIP ").Append(Number(skip));
            return line.Append(" (").Append(Number(results.Count)).Append(results.Count == 1 ? " suite, " : " suites, ")
                .Append(how).Append(')').ToString();
        }

        /// <summary>
        /// Makes <paramref name="name"/> the culture of this thread and of every thread started from now on (NUnit runs
        /// the tests on a thread of its own, and tests may start more), the UI culture too. A culture the runtime does
        /// not have fails here, loudly: a run that only seems to be in German is worse than none.
        /// </summary>
        public static CultureInfo UseCulture(string name)
        {
            CultureInfo culture = CultureInfo.GetCultureInfo(name);
            if (culture.Name != name)
                throw new InvalidOperationException("the culture " + name + " is not in this runtime (it gave \"" + culture.Name + "\")");
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Thread.CurrentThread.CurrentCulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
            return culture;
        }

        /// <summary>
        /// The test assembly named <paramref name="name"/>; null, with the failed suite that says so in
        /// <paramref name="missing"/>, when the app does not have it (the build left it out).
        /// </summary>
        public static Assembly Load(string name, out SuiteResult missing)
        {
            missing = null;
            try
            {
                return Assembly.Load(new AssemblyName(name));
            }
            catch (Exception e)
            {
                missing = new SuiteResult(name, 0, 1, 0, "the test assembly is not in the app: " + OneLine(e.GetType().Name + ": " + e.Message));
                return null;
            }
        }

        /// <summary>
        /// Runs the tests of <paramref name="assembly"/> in <paramref name="category"/> (and nothing else; not those
        /// marked <see cref="LeftOut"/>) through NUnit, in the culture of the calling thread, and returns how each suite
        /// did, in the order they finished; <paramref name="finished"/> hears each one as it ends (on NUnit's thread).
        /// What failed outside every suite (the tests did not load, a [SetUpFixture] failed) is one more failed result,
        /// named after the assembly; a suite whose own tests did not load is a failed one too. An assembly with no test in
        /// the category gives none.
        /// </summary>
        public static List<SuiteResult> Run(Assembly assembly, string category, Action<SuiteResult> finished = null)
        {
            var listener = new SuiteListener(finished);
            string name = assembly.GetName().Name;
            var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
            var filter = new SuiteFilter(category);
            // Unity's NUnit lets a host take over how test classes are made and test methods called (the Test
            // Framework does, for its own run on the Editor's main thread). This run is NUnit's own, on a thread of
            // its own, as on the phone: plain construction and calls; the host's hooks are put back after it.
            Func<Type, object[], object> constructorHook = Reflect.ConstructorCallWrapper;
            Func<Func<object>, object> methodHook = Reflect.MethodCallWrapper;
            Reflect.ConstructorCallWrapper = null;
            Reflect.MethodCallWrapper = null;
            ITest tree;
            ITestResult all;
            try
            {
                try
                {
                    tree = runner.Load(assembly, new Dictionary<string, object>());
                }
                catch (Exception e)
                {
                    listener.Add(new SuiteResult(name, 0, 1, 0, "its tests did not load: " + OneLine(e.GetType().Name + ": " + e.Message)));
                    return listener.Results;
                }
                if (tree.RunState == RunState.NotRunnable)
                {
                    listener.Add(new SuiteResult(name, 0, 1, 0, "its tests did not load: " + OneLine(tree.Properties.Get(PropertyNames.SkipReason) as string)));
                    return listener.Results;
                }
                all = runner.Run(listener, filter);
            }
            finally
            {
                Reflect.ConstructorCallWrapper = constructorHook;
                Reflect.MethodCallWrapper = methodHook;
            }
            int counted = listener.Failures;
            if (all != null && (all.FailCount > counted || (counted == 0 && all.ResultState.Status == TestStatus.Failed)))
            {
                int fail = Math.Max(1, all.FailCount - counted);
                listener.Add(new SuiteResult(name, 0, fail, 0, OneLine(all.Message)));
            }
            foreach (ITest lost in NotLoaded(tree, filter))
            {
                if (Marked(lost.TypeInfo.Type, category))
                    listener.Add(new SuiteResult(lost.FullName, 0, 1, 0, "its tests did not load: " + WhyNotLoaded(lost)));
            }
            return listener.Results;
        }

        /// <summary>
        /// The test classes under <paramref name="test"/> that NUnit could not load: an attribute of the class or of one of
        /// its tests threw, as one does whose code the build left out of the app. NUnit keeps neither its tests nor its
        /// categories then, so <paramref name="filter"/> does not find such a class any more: it would be gone from a run
        /// that looks green.
        /// </summary>
        static IEnumerable<ITest> NotLoaded(ITest test, ITestFilter filter)
        {
            if (test is TestFixture)
            {
                if (test.RunState == RunState.NotRunnable && !filter.Pass(test))
                    yield return test;
                yield break;
            }
            foreach (ITest child in test.Tests)
            {
                foreach (ITest lost in NotLoaded(child, filter))
                    yield return lost;
            }
        }

        /// <summary>Is the class, or a test of it, in the category? (Its own attributes say it, not NUnit; when they cannot be
        /// read either, it is: better one failure too many than a suite nobody misses.)</summary>
        static bool Marked(Type suite, string category)
        {
            try
            {
                if (Has(suite, category))
                    return true;
                foreach (MethodInfo test in suite.GetMethods())
                {
                    if (Has(test, category))
                        return true;
                }
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        static bool Has(MemberInfo member, string category)
        {
            foreach (CategoryAttribute mark in member.GetCustomAttributes(typeof(CategoryAttribute), true))
            {
                if (mark.Name == category)
                    return true;
            }
            return false;
        }

        /// <summary>NUnit's reason, without the calls under it: they would fill the line.</summary>
        static string WhyNotLoaded(ITest suite)
        {
            string why = suite.Properties.Get(PropertyNames.SkipReason) as string ?? "";
            int calls = why.IndexOf("\n  at ", StringComparison.Ordinal);
            return OneLine(calls < 0 ? why : why.Substring(0, calls));
        }

        /// <summary>"&lt;test&gt;: &lt;message&gt;" of the first test under <paramref name="result"/> that failed, or the
        /// suite's own message when it failed before its tests ran; null when nothing failed.</summary>
        public static string FirstFailure(ITestResult result)
        {
            ITestResult first = FirstFailedTest(result);
            if (first != null)
                return Cut(first.Test.Name + ": " + OneLine(first.Message));
            return result.ResultState.Status == TestStatus.Failed ? OneLine(result.Message) : null;
        }

        static ITestResult FirstFailedTest(ITestResult result)
        {
            if (!result.Test.IsSuite)
                return result.ResultState.Status == TestStatus.Failed ? result : null;
            if (!result.HasChildren)
                return null;
            foreach (ITestResult child in result.Children)
            {
                ITestResult found = FirstFailedTest(child);
                if (found != null)
                    return found;
            }
            return null;
        }

        /// <summary>A message on one line (every run of white space one blank), at most FailureChars long.</summary>
        public static string OneLine(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            var line = new StringBuilder(text.Length);
            bool blank = false;
            foreach (char c in text)
            {
                if (char.IsWhiteSpace(c))
                {
                    blank = line.Length > 0;
                    continue;
                }
                if (blank)
                    line.Append(' ');
                blank = false;
                line.Append(c);
            }
            return Cut(line.ToString());
        }

        static string Cut(string text)
        {
            if (text.Length <= FailureChars)
                return text;
            int keep = FailureChars - 3;
            if (char.IsHighSurrogate(text[keep - 1]))
                keep--;
            return text.Substring(0, keep) + "...";
        }

        static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>The tests of a category but those marked <see cref="LeftOut"/> (on the test, or on what holds it).</summary>
        sealed class SuiteFilter : CategoryFilter
        {
            readonly CategoryFilter leftOut = new CategoryFilter(LeftOut);

            internal SuiteFilter(string category) : base(category)
            {
            }

            public override bool Pass(ITest test) => !leftOut.Match(test) && !leftOut.MatchParent(test) && base.Pass(test);
        }

        /// <summary>Hears NUnit's run: each test class that ends is a suite.</summary>
        sealed class SuiteListener : ITestListener
        {
            readonly Action<SuiteResult> finished;
            internal readonly List<SuiteResult> Results = new List<SuiteResult>();
            internal int Failures;

            internal SuiteListener(Action<SuiteResult> finished)
            {
                this.finished = finished;
            }

            public void TestStarted(ITest test)
            {
            }

            public void TestOutput(TestOutput output)
            {
            }

            public void TestFinished(ITestResult result)
            {
                // A test class; not a [SetUpFixture], a namespace or the assembly, which hold classes.
                if (!(result.Test is TestFixture))
                    return;
                int fail = result.FailCount;
                if (fail == 0 && result.ResultState.Status == TestStatus.Failed)
                    fail = 1;
                Add(new SuiteResult(result.Test.FullName, result.PassCount, fail, result.SkipCount + result.InconclusiveCount,
                    fail > 0 ? FirstFailure(result) : null));
            }

            internal void Add(SuiteResult result)
            {
                lock (Results)
                {
                    Results.Add(result);
                    Failures += result.Fail;
                }
                finished?.Invoke(result);
            }
        }
    }
}
