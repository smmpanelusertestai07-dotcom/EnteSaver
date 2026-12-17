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
//   - an exception goes to Unity's handler as it is (its type and frames for the crash log), unless the message of it or of
//     an inner exception carries something the scrub takes out (Unity's log prints every message of the InnerException
//     chain: the innermost's as the condition, the others in "Rethrow as" lines): then as a ScrubbedException, the
//     chain's text as Unity makes it (StackTraceUtility.ExtractStringFromExceptionInternal) with every message scrubbed
//     and the same frames; the crash report skips the wrapper's name and keeps the original's type (DiagReport.TypeOf).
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
            inner.LogException(ScrubbedException.Of(exception, Names()) ?? exception, context);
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
    /// An exception whose messages carried personal data, for the log, in the shape Unity's log gives a logged exception
    /// (StackTraceUtility.ExtractStringFromExceptionInternal: the condition is the innermost exception's "Type: Message",
    /// the stack text is every exception's frames, innermost first, with a "Rethrow as Type: Message" line before each
    /// outer exception's), every message scrubbed. It has no inner exception (Unity would print the originals' messages),
    /// so Unity's condition is "ScrubbedException: KeyNotFoundException: ...", which the crash report reads as the original
    /// type (LogScrub.WrapperPrefix, DiagReport.TypeOf).
    /// </summary>
    public sealed class ScrubbedException : Exception
    {
        /// <summary>How many exceptions of an InnerException chain Of reads: a longer chain is always rewritten, without
        /// its deeper exceptions.</summary>
        public const int ChainMax = 16;

        readonly string message;
        readonly string stackTrace;

        ScrubbedException(string originalType, string message, string stackTrace)
        {
            OriginalType = originalType;
            this.message = message;
            this.stackTrace = stackTrace;
        }

        /// <summary>The innermost original exception's type name (the one Unity's condition names).</summary>
        public string OriginalType { get; }

        public override string Message => message;

        public override string StackTrace => stackTrace;

        /// <summary>
        /// `exception` rewritten for the log (see the class) when the message of it or of an exception of its InnerException
        /// chain carries something the scrub takes out (LogScrub.ExceptionMessage with `names`), a message cannot be read
        /// (LogScrub.Withheld in its place) or the chain is longer than ChainMax; else null: it goes to the log as it is.
        /// Never throws.
        /// </summary>
        public static ScrubbedException Of(Exception exception, IReadOnlyList<string> names)
        {
            if (exception == null)
                return null;
            var chain = new List<Exception>(4);
            bool rewrite = false;
            for (Exception e = exception; e != null; e = e.InnerException)
            {
                if (chain.Count == ChainMax)
                {
                    rewrite = true;
                    break;
                }
                chain.Add(e);
            }
            var messages = new string[chain.Count];
            for (int i = 0; i < chain.Count; i++)
            {
                string raw;
                try
                {
                    raw = chain[i].Message ?? "";
                }
                catch (Exception)
                {
                    messages[i] = LogScrub.Withheld;
                    rewrite = true;
                    continue;
                }
                string scrubbed = LogScrub.ExceptionMessage(raw, names);
                if (scrubbed != null)
                    rewrite = true;
                messages[i] = scrubbed ?? raw;
            }
            if (!rewrite)
                return null;
            // (StackTraceUtility.ExtractStringFromExceptionInternal's loop, with the scrubbed messages)
            string trace = "";
            string condition = "";
            for (int i = 0; i < chain.Count; i++)
            {
                string frames = FramesOf(chain[i]);
                trace = trace.Length == 0 ? frames : frames + "\n" + trace;
                condition = chain[i].GetType().Name;
                if (messages[i].Trim().Length != 0)
                    condition += ": " + messages[i];
                if (i + 1 < chain.Count)
                    trace = "Rethrow as " + condition + "\n" + trace;
            }
            return new ScrubbedException(chain[chain.Count - 1].GetType().Name, condition, trace);
        }

        static string FramesOf(Exception exception)
        {
            try
            {
                return exception.StackTrace ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }
    }
}
