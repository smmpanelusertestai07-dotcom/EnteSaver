// Not in Godot (Tools/ported_from/unity_only.txt, the sp-secure lane): the phone's log (logcat) in a release build. Any app
// with the phone on a cable, and every tool that reads a phone's log, reads logcat; so a release build writes there only
// warnings and errors, each without personal data, and nothing at the level of Debug.Log (the game's print lines):
//   - ReleaseLog takes the place of Unity's log handler (Debug.unityLogger.logHandler) when the first scene loads, in a
//     release build (the release package) and in a test APK built hardened (ReleaseHardening's define, WA_HARDENED), never
//     in the Editor (LogScrub.AppliesTo);
//   - a print line (LogType.Log) goes no further than the crash log's ring in memory (CrashLog.Current: the context of a
//     crash report, which DiagLog scrubs before anything leaves the phone), never to logcat;
//   - a warning, an error and an assert go to Unity's handler scrubbed (LogScrub.Line: DiagReport.Scrub, line by line,
//     with the names of the player, friends and recent opponents, which only the main thread reads from GameState, at
//     most every NamesEveryMs; other threads use the last ones);
//   - an exception goes to Unity's handler as it is (its type and frames for the crash log), unless its message carries
//     something the scrub takes out: then as a ScrubbedException with the scrubbed message and the same frames.
// It never throws, and a log call it makes itself (from GameState, say) is scrubbed with the names it has.
// The engine-free rules: Scripts/Server/Diag/LogScrub.cs. Tests: Tests/App/ReleaseLogTests.cs, Tests/Server/LogScrubTests.cs.
using System;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Threading;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;
using Object = UnityEngine.Object;

namespace WolfArena.App
{
    /// <summary>The log handler of a release build: see the file's head.</summary>
    public sealed class ReleaseLog : ILogHandler
    {
        /// <summary>How often the main thread reads the names to scrub again (ms).</summary>
        public const long NamesEveryMs = 2000;

#if WA_HARDENED
        const bool Hardened = true;
#else
        const bool Hardened = false;
#endif

        readonly ILogHandler inner;
        readonly Func<IReadOnlyList<string>> namesNow;
        readonly Action<string> ring;
        readonly int mainThread;
        volatile IReadOnlyList<string> names;
        long namesAt = long.MinValue;
        bool readingNames;

        /// <summary>A handler in front of `inner`: `namesNow` gives the names to scrub (read on `mainThread` only), `ring`
        /// takes the print lines (null: none).</summary>
        public ReleaseLog(ILogHandler inner, Func<IReadOnlyList<string>> namesNow, Action<string> ring, int mainThread)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
            this.namesNow = namesNow;
            this.ring = ring;
            this.mainThread = mainThread;
        }

        /// <summary>The handler Unity's log had before this one.</summary>
        public ILogHandler Inner => inner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void InstallAtStart()
        {
            if (!LogScrub.AppliesTo(Application.identifier, Hardened, Application.isEditor))
                return;
            Install(Debug.unityLogger, NamesNow, ToCrashRing, Thread.CurrentThread.ManagedThreadId);
        }

        /// <summary>
        /// Puts a ReleaseLog in front of `logger`'s handler (once: a logger that has one keeps it). Returns the one in place.
        /// </summary>
        public static ReleaseLog Install(ILogger logger, Func<IReadOnlyList<string>> namesNow, Action<string> ring, int mainThread)
        {
            if (logger.logHandler is ReleaseLog installed)
                return installed;
            var log = new ReleaseLog(logger.logHandler, namesNow, ring, mainThread);
            logger.logHandler = log;
            return log;
        }

        public void LogFormat(LogType logType, Object context, string format, params object[] args)
        {
            string text = LogScrub.Format(format, args);
            if (logType == LogType.Log)
            {
                try
                {
                    ring?.Invoke(text);
                }
                catch (Exception)
                {
                    // (the ring is the crash log's: a print line is never worth a throw)
                }
                return;
            }
            inner.LogFormat(logType, context, "{0}", LogScrub.Line(text, Names()));
        }

        public void LogException(Exception exception, Object context)
        {
            if (exception != null)
            {
                string scrubbed = LogScrub.ExceptionMessage(MessageOf(exception), Names());
                if (scrubbed != null)
                    exception = new ScrubbedException(exception, scrubbed);
            }
            inner.LogException(exception, context);
        }

        static string MessageOf(Exception exception)
        {
            try
            {
                return exception.Message;
            }
            catch (Exception)
            {
                return LogScrub.Withheld;
            }
        }

        /// <summary>The names to scrub: read again on the main thread at most every NamesEveryMs (never while reading them:
        /// a log call from GameState), the last ones on any other thread.</summary>
        IReadOnlyList<string> Names()
        {
            if (namesNow == null || readingNames || Thread.CurrentThread.ManagedThreadId != mainThread)
                return names;
            long now = Stopwatch.GetTimestamp();
            if (namesAt != long.MinValue && (now - namesAt) * 1000 / Stopwatch.Frequency < NamesEveryMs)
                return names;
            readingNames = true;
            try
            {
                names = namesNow();
            }
            catch (Exception)
            {
                // (the last names stay)
            }
            finally
            {
                readingNames = false;
                namesAt = now;
            }
            return names;
        }

        /// <summary>The names reports and the log must not carry (CrashLog's): null before GameState is registered.</summary>
        static IReadOnlyList<string> NamesNow() => Services.TryGet(out GameState game) ? DiagReport.NamesOf(game) : null;

        /// <summary>A print line into this run's crash log ring (CrashLog.Current; none before it starts).</summary>
        static void ToCrashRing(string text) => CrashLog.Current?.Add(CrashLog.Letter(LogType.Log), text, "", false);
    }

    /// <summary>
    /// An exception whose message carried personal data, for the log: the original's type name and scrubbed message, and
    /// its frames (Unity's log reads Message and StackTrace). Its inner exceptions are left out (their messages too).
    /// </summary>
    public sealed class ScrubbedException : Exception
    {
        readonly string message;
        readonly string stackTrace;

        public ScrubbedException(Exception original, string scrubbedMessage)
        {
            OriginalType = original?.GetType().Name ?? "Exception";
            message = OriginalType + ": " + (scrubbedMessage ?? "");
            try
            {
                stackTrace = original?.StackTrace;
            }
            catch (Exception)
            {
                stackTrace = null;
            }
        }

        /// <summary>The original exception's type name.</summary>
        public string OriginalType { get; }

        public override string Message => message;

        public override string StackTrace => stackTrace;
    }
}
