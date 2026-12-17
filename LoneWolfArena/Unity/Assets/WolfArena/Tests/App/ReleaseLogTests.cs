using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Server;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// ReleaseLog (the sp-secure lane), the release build's handler on Unity's log, in front of a fake handler on a logger of
    /// its own (never Debug.unityLogger: the Editor's log stays as it is): print lines go to the crash log's ring only,
    /// warnings and errors are scrubbed, an exception with personal data in its message, an inner exception's or a line of
    /// a stack text that is not a frame (Java's own lines at the head of an AndroidJavaException's) is rewritten with the
    /// same frames (checked through Unity's own text of a logged exception, StackTraceUtility, and the crash report's
    /// type), and the names are read on the main thread only. The rules themselves: Tests/Server/LogScrubTests.cs.
    /// </summary>
    public class ReleaseLogTests
    {
        sealed class Seen : ILogHandler
        {
            public readonly List<string> Lines = new List<string>();
            public readonly List<Exception> Exceptions = new List<Exception>();

            public void LogFormat(LogType logType, Object context, string format, params object[] args) =>
                Lines.Add(logType + " " + string.Format(System.Globalization.CultureInfo.InvariantCulture, format, args));

            public void LogException(Exception exception, Object context) => Exceptions.Add(exception);
        }

        Seen seen;
        List<string> ring;
        int namesRead;
        IReadOnlyList<string> names;
        Logger logger;
        ReleaseLog log;

        [SetUp]
        public void MakeLogger()
        {
            seen = new Seen();
            ring = new List<string>();
            namesRead = 0;
            names = DiagReport.Names(new[] { "Ravi Kumar" });
            logger = new Logger(seen);
            log = ReleaseLog.Install(logger, () =>
            {
                namesRead++;
                return names;
            }, ring.Add, Thread.CurrentThread.ManagedThreadId);
        }

        [Test]
        public void ItGoesInFrontOfTheHandlerOnce()
        {
            Assert.That(logger.logHandler, Is.SameAs(log));
            Assert.That(log.Inner, Is.SameAs(seen));
            Assert.That(ReleaseLog.Install(logger, null, null, 0), Is.SameAs(log), "a second install keeps the first");
            Assert.That(log.Inner, Is.SameAs(seen));
        }

        [Test]
        public void APrintLineGoesToTheCrashRingOnlyNeverToTheLog()
        {
            logger.Log("[LoneWolf] login as ravi.k@example.com");
            logger.LogFormat(LogType.Log, "fps {0}", 59.5);
            Assert.That(seen.Lines, Is.Empty, "nothing at the level of Debug.Log in a release build's logcat");
            Assert.That(ring, Is.EqualTo(new[] { "[LoneWolf] login as ravi.k@example.com", "fps 59.5" }),
                "the ring keeps the context of a crash report (DiagLog scrubs a report before it leaves)");
        }

        [Test]
        public void WarningsAndErrorsAreWrittenScrubbed()
        {
            logger.LogWarning("net", "Ravi Kumar at 203.0.113.7 timed out");
            logger.LogError("save", "profile of ravi.k@example.com, account 3f2a9c4b7e1d8a6f");
            logger.Log(LogType.Assert, "recovery ABCD-EFGH-JKLM\nshown");
            logger.LogFormat(LogType.Warning, "{0} {1}", "plain", 1.5);
            Assert.That(seen.Lines, Is.EqualTo(new[]
            {
                "Warning net: <name> at <ip> timed out",
                "Error save: profile of <email>, account <id>",
                "Assert recovery <code>\nshown",
                "Warning plain 1.5",
            }));
            Assert.That(ring, Is.Empty);
        }

        [Test]
        public void AnExceptionKeepsItsTypeAndFramesAndLosesItsPersonalData()
        {
            Exception plain = Thrown(new InvalidOperationException("the queue is empty"));
            logger.LogException(plain);
            Assert.That(seen.Exceptions[0], Is.SameAs(plain), "nothing to take out: as it is");

            Exception personal = Thrown(new KeyNotFoundException("no friend Ravi Kumar (ravi.k@example.com)"));
            logger.LogException(personal);
            var scrubbed = seen.Exceptions[1] as ScrubbedException;
            Assert.That(scrubbed, Is.Not.Null);
            Assert.That(scrubbed.Message, Is.EqualTo("KeyNotFoundException: no friend <name> (<email>)"));
            Assert.That(scrubbed.OriginalType, Is.EqualTo("KeyNotFoundException"));
            Assert.That(scrubbed.StackTrace, Is.EqualTo(personal.StackTrace).And.Contain(nameof(Thrown)));
        }

        [Test]
        public void AnInnerExceptionsPersonalDataIsScrubbedToo()
        {
            Exception cause = Thrown(new InvalidOperationException("connect to 203.0.113.7 failed"));
            Exception outer = Thrown(new AggregateException(cause));
            Assert.That(StackTraceUtility.ExtractStringFromException(outer), Does.Contain("203.0.113.7"),
                "as it is, Unity's text of the exception prints the inner message");

            logger.LogException(outer);
            var scrubbed = seen.Exceptions[0] as ScrubbedException;
            Assert.That(scrubbed, Is.Not.Null, "the outer message is clean, the inner one is not");
            Assert.That(scrubbed.InnerException, Is.Null, "Unity would print an inner exception's message as it is");
            Assert.That(scrubbed.OriginalType, Is.EqualTo("InvalidOperationException"));
            Assert.That(scrubbed.Message, Is.EqualTo("InvalidOperationException: connect to <ip> failed"));

            string unity = StackTraceUtility.ExtractStringFromException(scrubbed);
            Assert.That(unity, Does.Not.Contain("203.0.113.7"));
            string condition = unity.Substring(0, unity.IndexOf('\n'));
            Assert.That(condition, Is.EqualTo(LogScrub.WrapperPrefix + "InvalidOperationException: connect to <ip> failed"));
            Assert.That(DiagReport.TypeOf(condition), Is.EqualTo("InvalidOperationException"),
                "the crash report keeps the original type, as it does for the exception logged as it is");
            Assert.That(DiagReport.TypeOf(condition), Is.EqualTo(DiagReport.TypeOf(StackTraceUtility.ExtractStringFromException(outer))));
            Assert.That(scrubbed.StackTrace, Is.EqualTo(cause.StackTrace + "\nRethrow as AggregateException: " + Scrub(outer.Message)
                                                        + "\n" + outer.StackTrace),
                "the frames as Unity gives them: the innermost first, a Rethrow line before the outer one's");
            Assert.That(scrubbed.StackTrace, Does.Contain(nameof(Thrown)));
        }

        [Test]
        public void EveryMessageOfAChainIsScrubbedInUnitysOrder()
        {
            Exception deepest = Thrown(new KeyNotFoundException("no friend Ravi Kumar"));
            Exception middle = Thrown(new InvalidOperationException("sync for ravi.k@example.com", deepest));
            Exception top = Thrown(new System.Reflection.TargetInvocationException(middle));
            logger.LogException(top);
            var scrubbed = (ScrubbedException)seen.Exceptions[0];
            Assert.That(scrubbed.Message, Is.EqualTo("KeyNotFoundException: no friend <name>"));
            string unity = StackTraceUtility.ExtractStringFromException(scrubbed);
            Assert.That(unity, Does.Not.Contain("Ravi").And.Not.Contain("ravi.k@example.com"));
            int rethrowMiddle = unity.IndexOf("Rethrow as InvalidOperationException: sync for <email>", StringComparison.Ordinal);
            int rethrowTop = unity.IndexOf("Rethrow as TargetInvocationException: ", StringComparison.Ordinal);
            Assert.That(rethrowMiddle, Is.GreaterThan(0));
            Assert.That(rethrowTop, Is.GreaterThan(rethrowMiddle), "the outermost exception last, as Unity writes it");
            Assert.That(DiagReport.TypeOf(unity.Substring(0, unity.IndexOf('\n'))), Is.EqualTo("KeyNotFoundException"));
        }

        [Test]
        public void AChainWithoutPersonalDataGoesAsItIs()
        {
            Exception outer = Thrown(new AggregateException(Thrown(new InvalidOperationException("the queue is empty"))));
            logger.LogException(outer);
            Assert.That(seen.Exceptions[0], Is.SameAs(outer));
            Assert.That(ScrubbedException.Of(outer, names), Is.Null);
            Assert.That(ScrubbedException.Of(null, names), Is.Null);
        }

        [Test]
        public void AChainLongerThanItReadsIsAlwaysRewrittenWithoutItsDeeperExceptions()
        {
            Exception e = new InvalidOperationException("deepest 203.0.113.7");
            for (int i = 0; i < ScrubbedException.ChainMax; i++)
                e = new InvalidOperationException("level " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), e);
            var scrubbed = ScrubbedException.Of(e, names);
            Assert.That(scrubbed, Is.Not.Null, "an unread deeper message could carry anything");
            Assert.That(StackTraceUtility.ExtractStringFromException(scrubbed), Does.Not.Contain("deepest"));
            Assert.That(scrubbed.Message, Is.EqualTo("InvalidOperationException: level 0"));
        }

        [Test]
        public void AMessageThatCannotBeReadIsWithheld()
        {
            var scrubbed = ScrubbedException.Of(new Unreadable(), names);
            Assert.That(scrubbed, Is.Not.Null);
            Assert.That(scrubbed.Message, Is.EqualTo(nameof(Unreadable) + ": " + LogScrub.Withheld));
            Assert.That(scrubbed.OriginalType, Is.EqualTo(nameof(Unreadable)));
        }

        sealed class Unreadable : Exception
        {
            public override string Message => throw new InvalidOperationException("no message");
        }

        /// <summary>An exception shaped as Unity's AndroidJavaException (AndroidJNISafe.CheckException): its message Java's
        /// Throwable.toString(), its stack text Java's own (android.util.Log.getStackTraceString: the Java exception's
        /// "class: message" first, a "Caused by: class: message" line for each cause) before the managed frames.</summary>
        sealed class JavaLike : Exception
        {
            readonly string java;

            public JavaLike(string message, string java) : base(message)
            {
                this.java = java;
            }

            public override string StackTrace => java + base.StackTrace;
        }

        sealed class UnreadableStack : Exception
        {
            public UnreadableStack() : base("the queue is empty")
            {
            }

            public override string StackTrace => throw new InvalidOperationException("no stack");
        }

        [Test]
        public void JavasOwnLinesInAStackTextAreScrubbedToo()
        {
            const string java = "java.io.IOException: connect to 203.0.113.7 failed\n"
                + "\tat com.example.net.Link.open(Link.java:42)\n"
                + "Caused by: java.lang.SecurityException: denied for ravi.k@example.com\n"
                + "\t... 1 more\n";
            Exception top = Thrown(new JavaLike("java.io.IOException: connect to 203.0.113.7 failed", java));
            Assert.That(StackTraceUtility.ExtractStringFromException(top), Does.Contain("ravi.k@example.com"),
                "as it is, Unity's text of the exception prints Java's lines");
            logger.LogException(top);
            var scrubbed = seen.Exceptions[0] as ScrubbedException;
            Assert.That(scrubbed, Is.Not.Null);
            Assert.That(scrubbed.Message, Is.EqualTo("JavaLike: java.io.IOException: connect to <ip> failed"));
            string unity = StackTraceUtility.ExtractStringFromException(scrubbed);
            Assert.That(unity, Does.Not.Contain("203.0.113.7").And.Not.Contain("ravi.k@example.com"));
            Assert.That(unity, Does.Contain("java.io.IOException: connect to <ip> failed"));
            Assert.That(unity, Does.Contain("Caused by: java.lang.SecurityException: denied for <email>"));
            Assert.That(scrubbed.StackTrace, Does.StartWith("java.io.IOException: connect to <ip> failed\n\tat com.example.net.Link.open(Link.java:42)\n"),
                "the frames as they are");
            Assert.That(scrubbed.StackTrace, Does.Contain(nameof(Thrown)), "and the managed frames after them");
            Assert.That(DiagReport.TypeOf(unity.Substring(0, unity.IndexOf('\n'))), Is.EqualTo(nameof(JavaLike)));
            foreach (string frame in DiagReport.FramesOf(StackTraceUtility.ExtractStringFromException(top).Substring(
                         StackTraceUtility.ExtractStringFromException(top).IndexOf('\n') + 1)))
                Assert.That(frame, Does.Not.Contain("203.0.113.7").And.Not.Contain("ravi.k@example.com").And.Not.Contain("Caused by"),
                    "the crash report of the exception as it is takes no Java line for a frame either");

            Exception clean = Thrown(new JavaLike("java.io.IOException: closed",
                "java.io.IOException: closed\n\tat com.example.net.Link.open(Link.java:42)\n"
                + "Caused by: java.lang.SecurityException: denied for ravi.k@example.com\n"));
            logger.LogException(clean);
            var rewritten = seen.Exceptions[1] as ScrubbedException;
            Assert.That(rewritten, Is.Not.Null, "a Java cause is no InnerException: its line alone asks for the rewrite");
            Assert.That(rewritten.Message, Is.EqualTo("JavaLike: java.io.IOException: closed"));
            Assert.That(StackTraceUtility.ExtractStringFromException(rewritten), Does.Not.Contain("ravi.k@example.com"));

            Exception plain = Thrown(new JavaLike("java.io.IOException: closed",
                "java.io.IOException: closed\n\tat com.example.net.Link.open(Link.java:42)\n\t... 3 more\n"));
            logger.LogException(plain);
            Assert.That(seen.Exceptions[2], Is.SameAs(plain), "nothing to take out: as it is");
        }

        [Test]
        public void AStackTextThatCannotBeReadIsLeftOut()
        {
            var scrubbed = ScrubbedException.Of(new UnreadableStack(), names);
            Assert.That(scrubbed, Is.Not.Null, "Unity would fail on it");
            Assert.That(scrubbed.StackTrace, Is.EqualTo(""));
            Assert.That(scrubbed.Message, Is.EqualTo(nameof(UnreadableStack) + ": the queue is empty"));
        }

        string Scrub(string message) => LogScrub.ExceptionMessage(message, names) ?? message;

        static Exception Thrown(Exception e)
        {
            try
            {
                throw e;
            }
            catch (Exception caught)
            {
                return caught;
            }
        }

        [Test]
        public void TheNamesAreReadOnTheMainThreadAtMostEveryTwoSeconds()
        {
            logger.LogWarning("a", "Ravi Kumar 1");
            logger.LogWarning("a", "Ravi Kumar 2");
            Assert.That(namesRead, Is.EqualTo(1), "read again only after ReleaseLog.NamesEveryMs");
            Assert.That(seen.Lines, Is.EqualTo(new[] { "Warning a: <name> 1", "Warning a: <name> 2" }));

            string fromThread = null;
            var other = new Thread(() =>
            {
                logger.LogWarning("b", "Ravi Kumar 3");
                fromThread = "done";
            });
            other.Start();
            Assert.That(other.Join(5000), Is.True);
            Assert.That(fromThread, Is.EqualTo("done"));
            Assert.That(namesRead, Is.EqualTo(1), "another thread never reads GameState");
            Assert.That(seen.Lines[2], Is.EqualTo("Warning b: <name> 3"), "it uses the last names");
        }

        [Test]
        public void ALogCallWhileReadingTheNamesIsScrubbedWithTheLastOnesAndNothingThrows()
        {
            var nested = new Seen();
            var nestedLogger = new Logger(nested);
            var installed = ReleaseLog.Install(nestedLogger, () =>
            {
                namesRead++;
                nestedLogger.LogWarning("names", "reading for ravi.k@example.com");   // (GameState logs while read)
                throw new InvalidOperationException("no game");
            }, null, Thread.CurrentThread.ManagedThreadId);
            Assert.DoesNotThrow(() => nestedLogger.LogError("x", "203.0.113.7"));
            Assert.That(nested.Lines, Is.EqualTo(new[] { "Warning names: reading for <email>", "Error x: <ip>" }));
            Assert.That(installed.Inner, Is.SameAs(nested));
        }
    }
}
