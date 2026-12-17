// The qa lane (STEP 1): scripts/autotest.gd (pin f469903), the harness's verdict on a script test: its exit codes,
// script_exit_code, script_fail_lines and script_summary, and _run_script's guard. Static members of AutoTour (the
// harness: AutoTour.cs), so tests read them as Godot's tests read Autotest.script_exit_code. Engine-free: Unity
// compiles it into WolfArena.Tour.Tests, dotnet into Dotnet/WolfArena.Tour.Tests (Tools/dotnet_test.sh).
//
// A script test's exit code is what its Run() gives, the number of its checks that failed (0: all passed;
// ScriptExitCode). The run fails as well, each time with its own FAIL line, when
// - Run() did not reach its end (exit EXIT_STOPPED): a SCRIPT ERROR in Run() itself stopped it there (in C#: an
//   exception out of Run's own code; TourDriver), and its await then gave the default of its return type, the 0 of
//   `-> int` that reads as "every check passed" (ScriptResult); or Run() gave no number at all;
// - a SCRIPT ERROR (in C#: an exception that stops a coroutine or a frame of the game, or the port's own
//   "SCRIPT ERROR:" line of a GDScript runtime error) is logged while the script runs, in the test's own code or in
//   the game's: a helper of Run() or a game function stopped, Run() went on and its count cannot be trusted
//   (ScriptErrors; exit at least 1).
// Engine errors and push_error() (Debug.LogError) are not SCRIPT ERRORs and do not fail a run.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public sealed partial class AutoTour
    {
        /// <summary>BOOT_SCENE (res://scenes/loading.tscn, the Godot game's main scene): a run starts once the app is
        /// past it. The Unity app starts on Bootstrap, which hands over to it; the run waits past both.</summary>
        public const string BOOT_SCENE = SceneNames.Loading;

        /// <summary>The exit code of a script whose Run() did not reach its end (above any count of failed checks).</summary>
        public const int EXIT_STOPPED = 101;

        /// <summary>A count of failed checks exits as at most this (the shell keeps 8 bits: 256 would read as 0).</summary>
        public const int EXIT_MAX_FAILS = 100;

        /// <summary>The exit code of a run the harness refuses or cannot start (get_tree().quit(2)).</summary>
        public const int EXIT_CANNOT_RUN = 2;

        /// <summary>The exit code of a run past its time limit (AutoTour.TimeLimitS): timeout(1)'s, as it ends a Godot
        /// run (tools/qa/aim_lab.sh runs each gun under `timeout "${LW_LAB_TIMEOUT:-3600}"`).</summary>
        public const int EXIT_TIMED_OUT = 124;

        /// <summary>Where the project's own test scripts are: only those run (_run_script).</summary>
        public const string TESTS_DIR = "res://tests/";

        /// <summary>The mode's prefix of a script test: --autotest=script:res://tests/&lt;name&gt;.gd.</summary>
        public const string SCRIPT_PREFIX = "script:";

        /// <summary>
        /// _run_script's guard: only the project's own test scripts run (never a file from elsewhere on the device).
        /// The refusal's log line for `path`, or null when it may run.
        /// </summary>
        public static string ScriptRefusal(string path)
        {
            string p = path ?? "";
            if (!p.StartsWith(TESTS_DIR, StringComparison.Ordinal) || p.Contains(".."))
                return "refusing script outside res://tests/: " + p;
            return null;
        }

        /// <summary>
        /// script_summary: the harness's last line for a script test (logged "[autotest] &lt;it&gt;"): the exit code,
        /// what Run() gave and how many SCRIPT ERRORs came, in lower case: tools/qa/run_checks.sh fails a run for any
        /// step log holding the words in capitals, and this line is in every script step's log.
        /// </summary>
        public static string ScriptSummary(string path, int code, object result, int scriptErrors, int stoppedAt = 0)
        {
            string stop = stoppedAt > 0 ? GStr.Format(" when a script error stopped it at line %d", (long)stoppedAt) : "";
            string errors = scriptErrors == 0
                ? "no script error"
                : GStr.Format("%d script error%s", (long)scriptErrors, scriptErrors == 1 ? "" : "s");
            return GStr.Format("%s: exit %d (run() gave %s%s, %s)", path ?? "", (long)code, GV.Str(result), stop, errors);
        }

        /// <summary>
        /// script_exit_code: a script test's exit code from what its Run() gave, how many SCRIPT ERRORs were logged
        /// while it ran and the line of Run() one of them stopped it at (0: none): its count of failed checks (at most
        /// EXIT_MAX_FAILS; a negative one counts as 1), at least 1 with a SCRIPT ERROR, EXIT_STOPPED when Run() did
        /// not reach its end (stopped, or it gave no number: Godot's typeof(result) != TYPE_INT, so null, a string, a
        /// float or a bool).
        /// </summary>
        public static int ScriptExitCode(object result, int scriptErrors, int stoppedAt = 0)
        {
            if (stoppedAt > 0 || GV.TypeOf(result) != GV.T.Int)
                return EXIT_STOPPED;
            long n = GV.Int(result);
            long code = n == 0 ? 0 : GMath.Clampi(n, 1, EXIT_MAX_FAILS);
            return (int)(scriptErrors > 0 ? GMath.Maxi(code, 1) : code);
        }

        /// <summary>
        /// script_fail_lines: the harness's own FAIL lines for a script test (as the tests' "FAIL  &lt;what&gt;"): one
        /// when Run() did not reach its end (a SCRIPT ERROR stopped it at line `stoppedAt`, or it gave no number), one
        /// for each SCRIPT ERROR kept (`errors`: ScriptErrors.Lines) and one for those past them (`unkept`).
        /// </summary>
        public static List<string> ScriptFailLines(string path, object result, IList<string> errors, int unkept = 0,
            int stoppedAt = 0)
        {
            var lines = new List<string>();
            if (stoppedAt > 0)
                lines.Add(GStr.Format("FAIL  %s ran to its end (a SCRIPT ERROR stopped its run() at line %d)", path ?? "", (long)stoppedAt));
            else if (GV.TypeOf(result) != GV.T.Int)
                lines.Add(GStr.Format("FAIL  %s ran to its end (its run() gave %s, no count of failed checks)", path ?? "", GV.Str(result)));
            if (errors != null)
            {
                foreach (string e in errors)
                    lines.Add("FAIL  SCRIPT ERROR " + e);
            }
            if (unkept > 0)
                lines.Add(GStr.Format("FAIL  %d more SCRIPT ERROR%s", (long)unkept, unkept == 1 ? "" : "S"));
            return lines;
        }

        /// <summary>
        /// What _run_script's `await runner.call("run", self)` gave: what Run() gave (`given`); when a SCRIPT ERROR
        /// stopped Run() (`stoppedAt` &gt; 0) before it gave a value, the default of its return type, the 0 of `-&gt; int`
        /// (every test's run() is `-&gt; int`): "run() gave 0 when a script error stopped it at line N". Null for a run
        /// that ran off its end without a value (a C# tour can; a `-&gt; int` GDScript function cannot).
        /// </summary>
        public static object ScriptResult(object given, int stoppedAt)
        {
            return given ?? (stoppedAt > 0 ? (object)0L : null);
        }

        /// <summary>
        /// get_tree().quit(): the process ends at the end of the frame the run's first quit came in (`quitFrame`; the
        /// last quit of that frame gives the code). True once `frame` is a later one: a tour runs on up to its first
        /// wait that a later frame ends, and stops there; one that quits and reaches its end in the same frame still
        /// gets _run_script's lines and code. `exitCode`: -1 while nothing quit.
        /// </summary>
        public static bool ProcessEnded(int exitCode, int quitFrame, int frame)
        {
            return exitCode >= 0 && frame > quitFrame;
        }
    }
}
