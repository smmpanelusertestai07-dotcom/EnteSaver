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
    /// warnings and errors are scrubbed, an exception with personal data in its message is rewritten with the same frames,
    /// and the names are read on the main thread only. The rules themselves: Tests/Server/LogScrubTests.cs.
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
