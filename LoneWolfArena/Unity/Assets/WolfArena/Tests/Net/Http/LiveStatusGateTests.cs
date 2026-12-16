using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.Net.Tests
{
    /// <summary>
    /// LiveStatusTests' guard (the integrator's D1 of 10 Dec, the owner's rule: local tests never touch the live server):
    /// without LW_LIVE_STATUS=1 each of its tests is skipped with "live status check: set LW_LIVE_STATUS=1 to run it" and
    /// no request is made. Here each of its tests runs as Unity's Test Framework runs it (its [SetUp]; the test only when
    /// the [SetUp] went through; its [TearDown] either way) over a transport that keeps what it is given and sends
    /// nothing: a broken guard shows here as the request it let through, and still nothing leaves this machine. The
    /// variable is cleared for each test here and put back as it was after; nothing here sets it.
    /// </summary>
    public class LiveStatusGateTests
    {
        /// <summary>A transport that keeps what it is given and sends nothing: no answer ever comes.</summary>
        sealed class Kept : IHttp
        {
            readonly List<HttpReq> sent;

            public Kept(List<HttpReq> sent) => this.sent = sent;

            public void Send(HttpReq req, Action<HttpResp> done) => sent.Add(req);
        }

        /// <summary>One test of LiveStatusTests run here.</summary>
        sealed class Run
        {
            public int Made;                                            // transports its LiveStatusTests made
            public readonly List<HttpReq> Sent = new List<HttpReq>();   // what reached them
            public IgnoreException Skipped;                             // the [SetUp]'s skip (null: it went through)
            public Exception Ended;                                     // how the test itself ended, when it ran
        }

        /// <summary>A [UnityTest]'s steps taken here at most (a broken guard's test waits for an answer that never comes).</summary>
        const int STEPS = 20;

        /// <summary>LW_SERVER_URL while these tests run: a port of this machine where nothing listens (never used here).</summary>
        const string MARK_URL = "http://127.0.0.1:9";

        string wasLive;
        string wasUrl;

        [SetUp]
        public void Begin()
        {
            wasLive = Environment.GetEnvironmentVariable(LiveStatusTests.LIVE_ENV);
            wasUrl = Environment.GetEnvironmentVariable("LW_SERVER_URL");
            Environment.SetEnvironmentVariable(LiveStatusTests.LIVE_ENV, null);   // (a person's live run may have it: put back after)
            Environment.SetEnvironmentVariable("LW_SERVER_URL", MARK_URL);
        }

        [TearDown]
        public void End()
        {
            Environment.SetEnvironmentVariable(LiveStatusTests.LIVE_ENV, wasLive);
            Environment.SetEnvironmentVariable("LW_SERVER_URL", wasUrl);
        }

        /// <summary>
        /// Without the variable each test of LiveStatusTests (every method with an attribute that makes a test: one added
        /// later is checked too) is skipped by its [SetUp] with the line, before a transport is made, so nothing is sent;
        /// and that skip changes nothing (LW_SERVER_URL is as it was after the [SetUp] and the [TearDown]). Nothing of the
        /// class runs before that [SetUp]: no [OneTimeSetUp], no [UnitySetUp], and Begin is its one [SetUp]. Every test is
        /// run before the verdict, which names each one that went wrong and how.
        /// </summary>
        [Test]
        public void WithoutTheVariableEveryLiveTestIsSkippedAndSendsNothing()
        {
            Assert.That(Environment.GetEnvironmentVariable(LiveStatusTests.LIVE_ENV), Is.Null, "cleared for this test");
            List<MethodInfo> tests = TestsOf(typeof(LiveStatusTests));
            Assert.That(tests.Count, Is.GreaterThanOrEqualTo(2), "LiveStatusTests' tests found");
            var wrong = new List<string>();
            foreach (MethodInfo test in tests)
            {
                Run run = AsTheRunner(test);
                if (run.Sent.Count > 0)
                    wrong.Add(test.Name + " sent " + Lines(run.Sent));
                if (run.Skipped == null)
                    wrong.Add(test.Name + " was not skipped by the [SetUp]: it ran"
                        + (run.Ended != null ? " and ended " + run.Ended.GetType().Name + ": " + FirstLine(run.Ended.Message) : ""));
                else if (run.Skipped.Message != LiveStatusTests.SKIP_LINE)
                    wrong.Add(test.Name + " was skipped with \"" + run.Skipped.Message + "\"");
                if (run.Made > 0)
                    wrong.Add(test.Name + " made " + run.Made + " transport(s)");
                string url = Environment.GetEnvironmentVariable("LW_SERVER_URL");
                if (url != MARK_URL)
                    wrong.Add(test.Name + " left LW_SERVER_URL " + (url ?? "(not set)"));
                Environment.SetEnvironmentVariable("LW_SERVER_URL", MARK_URL);   // (as it was, for the next one)
            }
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            foreach (MethodInfo m in typeof(LiveStatusTests).GetMethods(all))
            {
                if (m.IsDefined(typeof(OneTimeSetUpAttribute), true) || m.IsDefined(typeof(UnitySetUpAttribute), true))
                    wrong.Add(m.Name + " is a set-up that runs before or beside the guard's");
                if (m.IsDefined(typeof(SetUpAttribute), true) && m.Name != nameof(LiveStatusTests.Begin))
                    wrong.Add(m.Name + " is a [SetUp] beside the guard's (Begin)");
            }
            Assert.That(wrong, Is.Empty, string.Join("; ", wrong));
        }

        /// <summary>
        /// The guard a second time, where a request would leave: without the variable LiveStatusTests' transport (Watched)
        /// takes nothing, not even GET /v1/status: the test is skipped with the line and nothing reaches the network under
        /// it.
        /// </summary>
        [Test]
        public void WithoutTheVariableItsTransportTakesNothing()
        {
            var sent = new List<HttpReq>();
            var watched = new LiveStatusTests.Watched(new Kept(sent));
            var status = new HttpReq { Method = "GET", Url = ServerConfig.BaseUrl + ServerConfig.StatusPath, TimeoutS = ServerConfig.HttpTimeoutS };
            bool answered = false;
            IgnoreException skipped = null;
            try
            {
                watched.Send(status, r => answered = true);
            }
            catch (IgnoreException e)
            {
                skipped = e;
            }
            Assert.That(sent.Count, Is.EqualTo(0), "nothing reached the network, but " + Lines(sent));
            Assert.That(watched.Sent.Count, Is.EqualTo(0), "nothing taken");
            Assert.That(skipped, Is.Not.Null, "the test that sends is skipped");
            Assert.That(skipped.Message, Is.EqualTo(LiveStatusTests.SKIP_LINE));
            Assert.That(answered, Is.False);
        }

        /// <summary>"1" lets the live tests run, and nothing else: no other spelling of yes, no space, no other digit.</summary>
        [Test]
        public void OnlyOneOpensIt()
        {
            Assert.That(LiveStatusTests.Opens("1"), Is.True, LiveStatusTests.LIVE_ENV + "=1");
            foreach (string value in new[] { null, "", "0", "2", "01", "1.0", " 1", "1 ", "1\n", "true", "True", "yes", "on", "１" })
                Assert.That(LiveStatusTests.Opens(value), Is.False, LiveStatusTests.LIVE_ENV + "=" + (value ?? "(not set)"));
        }

        /// <summary>The methods of `type` with an attribute that makes a test ([Test], [UnityTest], [TestCase] ...).</summary>
        static List<MethodInfo> TestsOf(Type type)
        {
            var tests = new List<MethodInfo>();
            foreach (MethodInfo m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                foreach (object a in m.GetCustomAttributes(true))
                {
                    if (a is ISimpleTestBuilder || a is ITestBuilder)
                    {
                        tests.Add(m);
                        break;
                    }
                }
            }
            return tests;
        }

        /// <summary>
        /// `test` of a new LiveStatusTests over Kept, as Unity's Test Framework runs it: the [SetUp] (Begin); the test
        /// only when the [SetUp] went through (a [UnityTest]'s steps taken at once, STEPS at most); the [TearDown] (End)
        /// either way.
        /// </summary>
        static Run AsTheRunner(MethodInfo test)
        {
            var run = new Run();
            var live = new LiveStatusTests();
            live.Network = () =>
            {
                run.Made++;
                return new Kept(run.Sent);
            };
            try
            {
                live.Begin();
            }
            catch (IgnoreException e)
            {
                run.Skipped = e;
            }
            if (run.Skipped == null)
            {
                try
                {
                    object result = test.Invoke(live, null);
                    if (result is IEnumerator steps)
                    {
                        for (int i = 0; i < STEPS && steps.MoveNext(); i++)
                        {
                        }
                    }
                }
                catch (TargetInvocationException e)
                {
                    run.Ended = e.InnerException;
                }
                catch (Exception e)
                {
                    run.Ended = e;
                }
            }
            live.End();
            return run;
        }

        /// <summary>The first line of a message that has text (an assertion's message runs on with Expected / But was).</summary>
        static string FirstLine(string message)
        {
            foreach (string line in (message ?? "").Split('\n'))
            {
                if (line.Trim().Length > 0)
                    return line.Trim();
            }
            return "";
        }

        static string Lines(List<HttpReq> sent)
        {
            var lines = new List<string>();
            foreach (HttpReq req in sent)
                lines.Add(req.Method + " " + req.Url);
            return sent.Count + " request(s): " + string.Join(" | ", lines);
        }
    }
}
