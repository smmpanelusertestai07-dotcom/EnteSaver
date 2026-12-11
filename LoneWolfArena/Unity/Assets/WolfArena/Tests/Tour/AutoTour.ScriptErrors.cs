// The qa lane (STEP 1): scripts/autotest.gd (pin f469903) class ScriptErrors, the harness's logger of SCRIPT ERRORs,
// and how the Unity log's messages map onto Godot's Logger._log_error (FromLog). Engine-free: Unity compiles it into
// WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests; AutoTour.cs feeds it the Unity log
// (Application.logMessageReceivedThreaded, any thread).
//
// What a SCRIPT ERROR is in the Unity port (Godot: a GDScript runtime error, the function it is in stops half way):
// - an exception that stops a frame of the game (Unity logs it as LogType.Exception: the method it came out of and
//   the methods under it stopped there), located at the innermost frame of its stack trace that has a file;
// - an error line that starts "SCRIPT ERROR: " (the port's Core.Rules ScriptError, a ported GDScript runtime error,
//   and TourDriver's line for an exception that stopped a coroutine of a tour), located by its "at: " line.
// Debug.LogError / LogWarning (push_error, push_warning), Debug.Assert and plain prints are not.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public sealed partial class AutoTour
    {
        /// <summary>Godot's Logger.ErrorType (the values of ERROR_TYPE_ERROR, _WARNING, _SCRIPT and _SHADER).</summary>
        public enum ErrorType
        {
            Error = 0,
            Warning = 1,
            Script = 2,
            Shader = 3,
        }

        /// <summary>
        /// The GDScript runtime errors (SCRIPT ERROR: the function they happen in stops there) logged while it is
        /// added (OS.add_logger; here AutoTour's log listener), from any thread. Each different one is kept once with
        /// how often it came, up to KEEP of them; the rest are only counted (Unkept): never more than KEEP in memory.
        /// One function can be watched (a test's Run(): Watch), for the line a SCRIPT ERROR stopped it at.
        /// </summary>
        public sealed class ScriptErrors
        {
            public const int KEEP = 20;

            readonly Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.Ordinal);   // "at <file>:<line> in <function>: <message>" -> times
            readonly List<string> order = new List<string>();
            readonly object gate = new object();
            int all;
            int unkept;
            string watchFile = "";
            string watchFunction = "";
            int stoppedAt;                   // the watched function's first SCRIPT ERROR's line (0: none)

            /// <summary>_log_error (Godot's Logger callback, without its editor_notify and backtraces): a SCRIPT ERROR
            /// is counted and kept; any other type is not one.</summary>
            public void LogError(string function, string file, int line, string code, string rationale, ErrorType errorType)
            {
                if (errorType != ErrorType.Script)
                    return;
                function ??= "";
                file ??= "";
                string what = GStr.Format("at %s:%d in %s: %s", file, (long)line, function,
                    !string.IsNullOrEmpty(rationale) ? rationale : code ?? "");
                lock (gate)
                {
                    all += 1;
                    if (seen.TryGetValue(what, out int times))
                    {
                        seen[what] = times + 1;
                    }
                    else if (order.Count < KEEP)
                    {
                        seen[what] = 1;
                        order.Add(what);
                    }
                    else
                    {
                        unkept += 1;
                    }
                    if (stoppedAt == 0 && watchFile.Length > 0 && string.Equals(function, watchFunction, StringComparison.Ordinal)
                        && string.Equals(file, watchFile, StringComparison.Ordinal))
                        stoppedAt = Math.Max(line, 1);
                }
            }

            /// <summary>A message of the Unity log (Application.logMessageReceivedThreaded: its condition, stack trace
            /// and (int)LogType) as Godot's logger would have been told it (FromLog).</summary>
            public void TakeLog(string condition, string stackTrace, int logType)
            {
                if (FromLog(condition, stackTrace, logType, out string function, out string file, out int line,
                        out string code, out ErrorType type))
                    LogError(function, file, line, code, "", type);
            }

            /// <summary>
            /// Watches `function` of the script at `file` (a test's Run(), by its source file as stack traces name it:
            /// SourceFile): a SCRIPT ERROR there stops it, so one logged there from now on means it did not reach its
            /// end (StoppedAt), whatever its await then gives.
            /// </summary>
            public void Watch(string file, string function)
            {
                lock (gate)
                {
                    watchFile = file ?? "";
                    watchFunction = function ?? "";
                    stoppedAt = 0;
                }
            }

            /// <summary>The line a SCRIPT ERROR stopped the watched function at (its first one there), 0 when none came.</summary>
            public int StoppedAt()
            {
                lock (gate)
                    return stoppedAt;
            }

            /// <summary>How many were logged (all of them, also the unkept).</summary>
            public int Count()
            {
                lock (gate)
                    return all;
            }

            /// <summary>How many came after KEEP different ones were kept, each a new one (only counted).</summary>
            public int Unkept()
            {
                lock (gate)
                    return unkept;
            }

            /// <summary>The kept ones in the order they first came, each with " (xN)" when it came N &gt; 1 times.</summary>
            public List<string> Lines()
            {
                lock (gate)
                {
                    var lines = new List<string>(order.Count);
                    foreach (string what in order)
                    {
                        int n = seen[what];
                        lines.Add(n == 1 ? what : GStr.Format("%s (x%d)", what, (long)n));
                    }
                    return lines;
                }
            }
        }

        // ------------------------------------------------------------------ the Unity log as Godot's logger sees it

        /// <summary>UnityEngine.LogType's values (Error 0, Assert 1, Warning 2, Log 3, Exception 4), engine-free.</summary>
        public const int LOG_ERROR = 0, LOG_ASSERT = 1, LOG_WARNING = 2, LOG_LOG = 3, LOG_EXCEPTION = 4;

        /// <summary>The start of a SCRIPT ERROR's line (Godot's words, and the port's Core.Rules ScriptError's).</summary>
        public const string SCRIPT_ERROR = "SCRIPT ERROR: ";

        /// <summary>
        /// A Unity log message as Godot's Logger._log_error would have been called for it; false for a plain print
        /// (Godot's _log_message). LogType.Exception: a SCRIPT ERROR at the innermost frame of `stackTrace` that has a
        /// file (Unity's "(at &lt;file&gt;:&lt;line&gt;)"; none: no file, line 0), its code the message. Error and
        /// Assert: a SCRIPT ERROR when the message starts "SCRIPT ERROR: " (its what up to the line's end, located by
        /// its "at: &lt;function&gt; (&lt;file&gt;:&lt;line&gt;)" line), else an engine error (push_error). Warning:
        /// a warning (push_warning). Functions are named as Godot names them, without class or namespace
        /// (GodotFunction), files as the project names them (ProjectFile).
        /// </summary>
        public static bool FromLog(string condition, string stackTrace, int logType, out string function, out string file,
            out int line, out string code, out ErrorType type)
        {
            function = "";
            file = "";
            line = 0;
            code = condition ?? "";
            type = ErrorType.Error;
            switch (logType)
            {
                case LOG_EXCEPTION:
                    type = ErrorType.Script;
                    code = FirstLine(code);
                    InnermostFrame(stackTrace, out function, out file, out line);
                    return true;
                case LOG_ERROR:
                case LOG_ASSERT:
                    if (code.StartsWith(SCRIPT_ERROR, StringComparison.Ordinal))
                    {
                        type = ErrorType.Script;
                        AtLine(code, out function, out file, out line);
                        code = FirstLine(code.Substring(SCRIPT_ERROR.Length));
                    }
                    return true;
                case LOG_WARNING:
                    type = ErrorType.Warning;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// The text of a SCRIPT ERROR as Godot prints it and the port's Core.Rules ScriptError writes it:
        /// "SCRIPT ERROR: &lt;what&gt;\n          at: &lt;function&gt; (&lt;file&gt;:&lt;line&gt;)".
        /// </summary>
        public static string ScriptErrorText(string what, string function, string file, int line) =>
            SCRIPT_ERROR + (what ?? "") + "\n          at: " + (function ?? "") + " (" + (file ?? "") + ":"
            + GV.Str((long)line) + ")";

        /// <summary>
        /// Godot's name of a C# method as stack traces and reflection write it: the method alone ("Lobby.OpenWardrobe",
        /// "Lobby:OpenWardrobe" give "OpenWardrobe"), and for the compiler's own methods the method they were written in:
        /// an iterator's or an async method's MoveNext ("AutotestFixture+&lt;Run&gt;d__3.MoveNext") and a lambda
        /// ("&lt;&gt;c.&lt;Run&gt;b__3_0") give "Run", a local function ("&lt;Run&gt;g__StopsHalfWay|3_0") its own name.
        /// </summary>
        public static string GodotFunction(string qualified)
        {
            string s = qualified ?? "";
            int open = s.LastIndexOf('<');
            while (open >= 0)
            {
                int close = s.IndexOf('>', open);
                if (close > open + 1)
                {
                    string after = s.Substring(close + 1);
                    if (after.StartsWith("g__", StringComparison.Ordinal))
                    {
                        int bar = after.IndexOf('|');
                        if (bar > 3)
                            return after.Substring(3, bar - 3);
                    }
                    return s.Substring(open + 1, close - open - 1);
                }
                open = open > 0 ? s.LastIndexOf('<', open - 1) : -1;   // "<>c": no name inside, look further left
            }
            int cut = Math.Max(s.LastIndexOf('.'), s.LastIndexOf(':'));
            return cut >= 0 ? s.Substring(cut + 1) : s;
        }

        /// <summary>
        /// A source file as the project names it, whatever folder the compiler saw it in (a worktree, a uwrun slot, the
        /// dotnet build's Dotnet/../Assets): from its "Assets/" on, with "/" (stack traces and pdbs may hold an absolute
        /// path); a Godot path (res://...) as it is; another file keeps only its name; "" stays "".
        /// </summary>
        public static string ProjectFile(string path)
        {
            if (string.IsNullOrEmpty(path))
                return "";
            if (path.Contains("://"))
                return path;
            string p = path.Replace('\\', '/');
            if (p.StartsWith("Assets/", StringComparison.Ordinal))
                return p;
            int at = p.LastIndexOf("/Assets/", StringComparison.Ordinal);
            if (at >= 0)
                return p.Substring(at + 1);
            int slash = p.LastIndexOf('/');
            return slash >= 0 ? p.Substring(slash + 1) : p;
        }

        static string FirstLine(string text)
        {
            int nl = text.IndexOf('\n');
            return (nl >= 0 ? text.Substring(0, nl) : text).TrimEnd('\r');
        }

        /// <summary>The location in a SCRIPT ERROR's "at: &lt;function&gt; (&lt;file&gt;:&lt;line&gt;)" line (its first one).</summary>
        static void AtLine(string text, out string function, out string file, out int line)
        {
            function = "";
            file = "";
            line = 0;
            foreach (string raw in text.Split('\n'))
            {
                string l = raw.Trim();
                if (!l.StartsWith("at: ", StringComparison.Ordinal))
                    continue;
                string rest = l.Substring(4);
                int open = rest.IndexOf(" (", StringComparison.Ordinal);
                if (open < 0 || !rest.EndsWith(")", StringComparison.Ordinal))
                {
                    function = GodotFunction(rest);
                    return;
                }
                function = GodotFunction(rest.Substring(0, open));
                SplitFileLine(rest.Substring(open + 2, rest.Length - open - 3), out file, out line);
                return;
            }
        }

        /// <summary>The innermost frame of a Unity stack trace that has a file: "&lt;method&gt; (&lt;args&gt;) (at
        /// &lt;file&gt;:&lt;line&gt;)" (a frame without symbols reads "(at &lt;hash&gt;:0)" and is passed over).</summary>
        static void InnermostFrame(string stackTrace, out string function, out string file, out int line)
        {
            function = "";
            file = "";
            line = 0;
            if (string.IsNullOrEmpty(stackTrace))
                return;
            foreach (string raw in stackTrace.Split('\n'))
            {
                string l = raw.Trim();
                int at = l.LastIndexOf(" (at ", StringComparison.Ordinal);
                if (at < 0 || !l.EndsWith(")", StringComparison.Ordinal))
                    continue;
                SplitFileLine(l.Substring(at + 5, l.Length - at - 6), out string f, out int n);
                if (f.Length == 0 || f[0] == '<')
                    continue;
                int args = l.IndexOf(" (", StringComparison.Ordinal);
                function = GodotFunction(args > 0 ? l.Substring(0, args) : l.Substring(0, at));
                file = f;
                line = n;
                return;
            }
        }

        /// <summary>"&lt;file&gt;:&lt;line&gt;" (the line after the last colon: a Windows file keeps its drive's).</summary>
        static void SplitFileLine(string fileLine, out string file, out int line)
        {
            int colon = fileLine.LastIndexOf(':');
            line = 0;
            if (colon < 0)
            {
                file = ProjectFile(fileLine);
                return;
            }
            file = ProjectFile(fileLine.Substring(0, colon));
            string digits = fileLine.Substring(colon + 1);
            long n = 0;
            for (int i = 0; i < digits.Length && n < int.MaxValue; i++)
            {
                char c = digits[i];
                if (c < '0' || c > '9')
                    break;
                n = n * 10 + (c - '0');
            }
            line = (int)Math.Min(n, int.MaxValue);
        }
    }
}
