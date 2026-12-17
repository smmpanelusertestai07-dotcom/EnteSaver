// The sp-secure lane: Assets/WolfArena/Scripts/Server/Diag/LogScrub.cs. The engine-free half of App's ReleaseLog, the
// phone's log (logcat) in a release build: which players filter and scrub it, the text of a log call as Unity's log handler
// makes it (in the invariant culture, PLAN 2.9), and that text without personal data: DiagReport.Scrub, the crash reports'
// scrub (wa-diag's scrub.js: e-mail and UPI ids, IP addresses, URL queries, the app's folders, recovery codes, ids,
// tokens and long numbers, and the names of the player, friends and recent opponents), line by line so a line break
// stays one. Nothing here throws: a line it cannot scrub is written as Withheld, never as it was.
// Tests: Tests/Server/LogScrubTests.cs (dotnet and the Editor).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using WolfArena.Core;

namespace WolfArena.Server
{
    /// <summary>The phone's log in a release build, its engine-free rules: see the file's head.</summary>
    public static class LogScrub
    {
        /// <summary>What a log line is written as when its text cannot be scrubbed (it is never written as it was).</summary>
        public const string Withheld = "(a log line withheld: it could not be scrubbed)";

        /// <summary>
        /// How Unity's condition text starts for an exception App's ReleaseLog rewrote (its ScrubbedException, whose message
        /// is the original innermost exception's "Type: Message", scrubbed): "ScrubbedException: KeyNotFoundException: ...".
        /// The crash report skips it (Unwrapped, DiagReport.TypeOf), so it keeps the original's type.
        /// </summary>
        public const string WrapperPrefix = "ScrubbedException: ";

        static readonly object[] NoArgs = new object[0];

        /// <summary>
        /// Whether a player filters and scrubs its log: a release build (the release package) or a hardened test build
        /// (ReleaseHardening's define, WA_HARDENED); never the Editor (its tests read their own log lines as they are).
        /// </summary>
        public static bool AppliesTo(string packageId, bool hardened, bool editor)
        {
            return !editor && (hardened || BuildInfo.IsReleasePackage(packageId));
        }

        /// <summary>
        /// The text of a log call, as Unity's log handler makes it (string.Format of the format and its arguments) but in
        /// the invariant culture: "{0}" with one string (every Debug.Log, LogWarning and LogError) is that string; a
        /// format its arguments do not fit is the format itself; no format is "". Never throws.
        /// </summary>
        public static string Format(string format, object[] args)
        {
            if (format == null)
                return "";
            if (format == "{0}" && args != null && args.Length == 1 && args[0] is string only)
                return only;
            try
            {
                return string.Format(CultureInfo.InvariantCulture, format, args ?? NoArgs);
            }
            catch (Exception)
            {
                // (arguments that do not fit the format, or an argument whose ToString throws)
                return format;
            }
        }

        /// <summary>
        /// The text without personal data: DiagReport.Scrub of each of its lines (a line break stays one; a character that
        /// does not print becomes a space), `names` (DiagReport.NamesOf; null: none known yet) as &lt;name&gt;. Withheld when
        /// the scrub fails. Never throws.
        /// </summary>
        public static string Line(string text, IReadOnlyList<string> names)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            try
            {
                if (text.IndexOf('\n') < 0)
                    return DiagReport.Scrub(text.TrimEnd('\r'), names);
                var sb = new StringBuilder(text.Length + 16);
                string[] lines = text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (i > 0)
                        sb.Append('\n');
                    sb.Append(DiagReport.Scrub(lines[i].TrimEnd('\r'), names));
                }
                return sb.ToString();
            }
            catch (Exception)
            {
                return Withheld;
            }
        }

        /// <summary>
        /// Unity's condition text of a logged exception without ReleaseLog's wrapper (WrapperPrefix): the original's
        /// "Type: Message". Any other text as it is; null is "".
        /// </summary>
        public static string Unwrapped(string condition)
        {
            if (condition == null)
                return "";
            return condition.StartsWith(WrapperPrefix, StringComparison.Ordinal) ? condition.Substring(WrapperPrefix.Length) : condition;
        }

        /// <summary>
        /// An exception's message for the log: the scrubbed message (Line) when it carries something the scrub takes out,
        /// else null (the exception goes to the log as it is). `message` null or empty: null.
        /// </summary>
        public static string ExceptionMessage(string message, IReadOnlyList<string> names)
        {
            if (string.IsNullOrEmpty(message))
                return null;
            string scrubbed = Line(message, names);
            return string.Equals(scrubbed, message, StringComparison.Ordinal) ? null : scrubbed;
        }

        /// <summary>
        /// An exception's stack text (its StackTrace, which Unity's log prints) for the log: every line that is not a frame
        /// scrubbed as Line scrubs a line, keeping its indent; the frames as they are. A frame is a line that starts, once
        /// its indent is off, with "at " (.NET's frames and Java's) or "---" (.NET's separators). Every other line can carry
        /// a message: an AndroidJavaException's stack text begins with Java's own (android.util.Log.getStackTraceString),
        /// whose first line is the Java exception's "class: message", with a "Caused by: class: message" line for each
        /// cause (a Java cause is no InnerException) and a "Suppressed: ..." line for each suppressed one. Null when
        /// nothing changed (`trace` null or empty: null); Withheld when the scrub fails. Never throws.
        /// </summary>
        public static string StackText(string trace, IReadOnlyList<string> names)
        {
            if (string.IsNullOrEmpty(trace))
                return null;
            try
            {
                string[] lines = trace.Split('\n');
                bool changed = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string body = lines[i].TrimStart();
                    if (body.Length == 0 || IsFrame(body))
                        continue;
                    string indent = lines[i].Substring(0, lines[i].Length - body.Length);
                    string text = body.TrimEnd('\r');
                    string scrubbed = DiagReport.Scrub(text, names);
                    if (string.Equals(scrubbed, text, StringComparison.Ordinal))
                        continue;
                    lines[i] = indent + scrubbed;
                    changed = true;
                }
                return changed ? string.Join("\n", lines) : null;
            }
            catch (Exception)
            {
                return Withheld;
            }
        }

        /// <summary>Whether a stack text's line, its indent off, is a frame: "at ..." (.NET's and Java's) or "---"
        /// (.NET's separators), which carry the code's names only.</summary>
        static bool IsFrame(string body) => body.StartsWith("at ", StringComparison.Ordinal) || body.StartsWith("---", StringComparison.Ordinal);
    }
}
