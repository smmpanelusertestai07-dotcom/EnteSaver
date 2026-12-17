// The qa lane (STEP 1): tests/autotest_unit.gd (pin 5263ab4), the unit tests of the harness's verdict on a script
// test (AutoTour.Verdict.cs: the exit code from what Run() gave and the SCRIPT ERRORs logged while it ran, the
// harness's own FAIL lines, its last line) and of what its logger keeps (AutoTour.ScriptErrors.cs: SCRIPT ERRORs only,
// each once with how often it came, at most KEEP of them, from any thread; the line the watched Run() stopped at);
// then the port's own parts: the Unity log as Godot's logger sees it (FromLog), the driver of a tour's coroutines
// (TourDriver: GDScript's await and SCRIPT ERROR stops) and the tours' lookup by their Godot path (ScriptTour.Load).
// Engine-free: dotnet runs them (Dotnet/WolfArena.Tour.Tests, twice: also under de-DE), Unity too (WolfArena.Tour.Tests).
// End to end on real failing scripts: AutoTourHarnessTests (tools/qa/run_checks.sh step "harness").
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using NUnit.Framework;

namespace WolfArena.Tour.Tests
{
    public class AutoTourUnitTests
    {
        const string Path = "res://tests/shots_lobby.gd";
        const string Err = "at res://tests/shots_lobby.gd:268 in run: Invalid access to property or key 'text' on a base object of type 'null instance'.";

        // ------------------------------------------------------------------ autotest_unit.gd _exit_codes

        [Test]
        public void ARunWhoseChecksAllPassedExits0()
        {
            Assert.That(AutoTour.ScriptExitCode(0, 0), Is.EqualTo(0));
        }

        [Test]
        public void ARunExitsWithItsCountOfFailedChecks()
        {
            Assert.That(AutoTour.ScriptExitCode(3, 0), Is.EqualTo(3));
            Assert.That(AutoTour.ScriptExitCode(3L, 0), Is.EqualTo(3), "a C# long is a GDScript int too");
        }

        [Test]
        public void ACountPastWhatTheShellKeepsExitsAsExitMaxFails()
        {
            // (256 never reads as 0)
            Assert.That(AutoTour.ScriptExitCode(256, 0), Is.EqualTo(AutoTour.EXIT_MAX_FAILS));
            Assert.That(AutoTour.ScriptExitCode(1000, 0), Is.EqualTo(AutoTour.EXIT_MAX_FAILS));
        }

        [Test]
        public void ANegativeCountIsAFailure()
        {
            Assert.That(AutoTour.ScriptExitCode(-2, 0), Is.EqualTo(1));
        }

        [Test]
        public void ARunThatGivesNoIntDidNotReachItsEnd()
        {
            Assert.That(AutoTour.ScriptExitCode(null, 0), Is.EqualTo(AutoTour.EXIT_STOPPED));
            Assert.That(AutoTour.ScriptExitCode("0", 0), Is.EqualTo(AutoTour.EXIT_STOPPED));
            Assert.That(AutoTour.ScriptExitCode(0.0, 0), Is.EqualTo(AutoTour.EXIT_STOPPED));
            Assert.That(AutoTour.ScriptExitCode(false, 0), Is.EqualTo(AutoTour.EXIT_STOPPED), "a bool is no int in Godot");
            Assert.That(AutoTour.ScriptExitCode(null, 1), Is.EqualTo(AutoTour.EXIT_STOPPED), "also with its SCRIPT ERROR");
        }

        [Test]
        public void ARunAScriptErrorStoppedDidNotReachItsEndWhateverItsAwaitGave()
        {
            // (the 0 of `-> int`)
            Assert.That(AutoTour.ScriptExitCode(0, 1, 18), Is.EqualTo(AutoTour.EXIT_STOPPED));
            Assert.That(AutoTour.ScriptExitCode(2, 1, 18), Is.EqualTo(AutoTour.EXIT_STOPPED));
        }

        [Test]
        public void AScriptErrorFailsARunWhoseChecksPassedACountStaysAsItIs()
        {
            Assert.That(AutoTour.ScriptExitCode(0, 1), Is.EqualTo(1));
            Assert.That(AutoTour.ScriptExitCode(4, 2), Is.EqualTo(4));
        }

        [Test]
        public void ExitStoppedIsNoCountOfFailedChecksAndNoCodeTheShellKeepsForItself()
        {
            Assert.That(AutoTour.EXIT_STOPPED, Is.GreaterThan(AutoTour.EXIT_MAX_FAILS));
            Assert.That(AutoTour.EXIT_STOPPED, Is.LessThan(126));
        }

        // ------------------------------------------------------------------ autotest_unit.gd _fail_lines

        [Test]
        public void AStoppedRunPrintsItsOwnFailLineAndItsScriptErrors()
        {
            List<string> stopped = AutoTour.ScriptFailLines(Path, 0, new[] { Err }, 0, 268);
            Assert.That(stopped, Is.EqualTo(new[]
            {
                "FAIL  res://tests/shots_lobby.gd ran to its end (a SCRIPT ERROR stopped its run() at line 268)",
                "FAIL  SCRIPT ERROR " + Err,
            }));
        }

        [Test]
        public void ARunThatGaveNoNumberHasItsOwnFailLine()
        {
            Assert.That(AutoTour.ScriptFailLines(Path, null, new string[0]), Is.EqualTo(new[]
            {
                "FAIL  res://tests/shots_lobby.gd ran to its end (its run() gave <null>, no count of failed checks)",
            }));
        }

        [Test]
        public void ARunThatReachedItsEndWithNoScriptErrorAddsNoLine()
        {
            // (its own FAIL lines say the rest)
            Assert.That(AutoTour.ScriptFailLines(Path, 0, new string[0]), Is.Empty);
            Assert.That(AutoTour.ScriptFailLines(Path, 2, new string[0]), Is.Empty);
        }

        [Test]
        public void TheLastLineSaysTheExitAndTheScriptErrorsWithoutTheWordsTheFullRunsScanFailsFor()
        {
            // The last line is in every script step's log: tools/qa/run_checks.sh's last scan fails a run for any log
            // holding SCRIPT ERROR, so it never does (else every passed script step failed the run).
            string quiet = AutoTour.ScriptSummary(Path, 0, 0, 0);
            string loud = AutoTour.ScriptSummary(Path, AutoTour.EXIT_STOPPED, 0, 3, 268);
            Assert.That(quiet, Is.EqualTo("res://tests/shots_lobby.gd: exit 0 (run() gave 0, no script error)"));
            Assert.That(loud, Is.EqualTo("res://tests/shots_lobby.gd: exit 101 (run() gave 0 when a script error stopped it at line 268, 3 script errors)"));
            Assert.That(AutoTour.ScriptSummary(Path, 1, 0, 1), Does.EndWith(", 1 script error)"));
            Assert.That(quiet + loud, Does.Not.Contain("SCRIPT ERROR"));
            Assert.That(AutoTour.ScriptSummary(Path, AutoTour.EXIT_STOPPED, null, 0),
                Is.EqualTo("res://tests/shots_lobby.gd: exit 101 (run() gave <null>, no script error)"));
        }

        [Test]
        public void AStoppedRunGaveTheZeroOfItsIntReturn()
        {
            // autotest.gd: a SCRIPT ERROR that stops run() leaves its await the default of `-> int`, 0.
            Assert.That(AutoTour.ScriptResult(null, 268), Is.EqualTo(0L));
            Assert.That(AutoTour.ScriptResult(null, 0), Is.Null, "ran off its end: no number");
            Assert.That(AutoTour.ScriptResult(3L, 0), Is.EqualTo(3L));
            Assert.That(AutoTour.ScriptResult(3L, 12), Is.EqualTo(3L), "what it gave stands");
            object gave = AutoTour.ScriptResult(null, 268);
            Assert.That(AutoTour.ScriptExitCode(gave, 3, 268), Is.EqualTo(AutoTour.EXIT_STOPPED));
            Assert.That(AutoTour.ScriptFailLines(Path, gave, new string[0], 0, 268),
                Is.EqualTo(new[] { "FAIL  res://tests/shots_lobby.gd ran to its end (a SCRIPT ERROR stopped its run() at line 268)" }));
        }

        [Test]
        public void TheScriptErrorsPastTheKeptOnesAreCountedOnOneLine()
        {
            List<string> more = AutoTour.ScriptFailLines(Path, 0, new[] { Err }, 3);
            Assert.That(more.Count, Is.EqualTo(2));
            Assert.That(more[1], Is.EqualTo("FAIL  3 more SCRIPT ERRORS"));
            Assert.That(AutoTour.ScriptFailLines(Path, 0, new string[0], 1)[0], Is.EqualTo("FAIL  1 more SCRIPT ERROR"));
        }

        [Test]
        public void OnlyTheProjectsOwnTestScriptsRun()
        {
            Assert.That(AutoTour.ScriptRefusal("res://tests/autotest_fixture.gd"), Is.Null);
            Assert.That(AutoTour.ScriptRefusal("res://tests/../scripts/game.gd"),
                Is.EqualTo("refusing script outside res://tests/: res://tests/../scripts/game.gd"));
            Assert.That(AutoTour.ScriptRefusal("res://scripts/autotest.gd"),
                Is.EqualTo("refusing script outside res://tests/: res://scripts/autotest.gd"));
            Assert.That(AutoTour.ScriptRefusal("user://tests/x.gd"), Is.Not.Null);
            Assert.That(AutoTour.ScriptRefusal(""), Is.EqualTo("refusing script outside res://tests/: "));
        }

        // ------------------------------------------------------------------ autotest_unit.gd _logger

        const AutoTour.ErrorType Script = AutoTour.ErrorType.Script;

        [Test]
        public void TheLoggerKeepsScriptErrorsOnlyEachOnceWithItsCount()
        {
            // (the test's and the game's)
            var errs = new AutoTour.ScriptErrors();
            errs.LogError("_helper", "res://tests/x.gd", 12, "Invalid call. Nonexistent function 'size' in base 'Nil'.", "", Script);
            errs.LogError("_helper", "res://tests/x.gd", 12, "Invalid call. Nonexistent function 'size' in base 'Nil'.", "", Script);
            errs.LogError("_on_tap", "res://scripts/lobby.gd", 40, "Out of bounds get index '3'", "the rationale", Script);
            errs.LogError("push_error", "core/variant/variant_utility.cpp", 1, "a push_error()", "", AutoTour.ErrorType.Error);
            errs.LogError("push_warning", "core/variant/variant_utility.cpp", 1, "a push_warning()", "", AutoTour.ErrorType.Warning);
            errs.LogError("compile", "shader", 1, "a shader error", "", AutoTour.ErrorType.Shader);
            Assert.That(errs.Count(), Is.EqualTo(3));
            Assert.That(errs.Unkept(), Is.EqualTo(0));
            Assert.That(errs.Lines(), Is.EqualTo(new[]
            {
                "at res://tests/x.gd:12 in _helper: Invalid call. Nonexistent function 'size' in base 'Nil'. (x2)",
                "at res://scripts/lobby.gd:40 in _on_tap: the rationale",
            }));
        }

        [Test]
        public void TheLoggerKeepsAtMostKeepDifferentErrorsTheRestOnlyCounted()
        {
            var many = new AutoTour.ScriptErrors();
            for (int i = 0; i < AutoTour.ScriptErrors.KEEP + 5; i++)
                many.LogError("f", "res://scripts/a.gd", i + 1, "error " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "", Script);
            many.LogError("f", "res://scripts/a.gd", 1, "error 0", "", Script);
            Assert.That(many.Count(), Is.EqualTo(AutoTour.ScriptErrors.KEEP + 6));
            Assert.That(many.Unkept(), Is.EqualTo(5));
            Assert.That(many.Lines().Count, Is.EqualTo(AutoTour.ScriptErrors.KEEP));
            Assert.That(many.Lines()[0], Does.EndWith("error 0 (x2)"));
        }

        [Test]
        public void TheLoggerCountsErrorsFromManyThreadsAtOnce()
        {
            // From other threads at once (Application.logMessageReceivedThreaded calls in on the thread that logs):
            // none lost. (Each task logs line 7 before line 8, so line 7's comes first.)
            var shared = new AutoTour.ScriptErrors();
            Parallel.For(0, 200, i =>
            {
                shared.LogError("job", "res://scripts/cloud.gd", 7, "error from a thread", "", Script);
                if (i % 2 == 0)
                    shared.LogError("job", "res://scripts/cloud.gd", 8, "another error", "", Script);
            });
            Assert.That(shared.Count(), Is.EqualTo(300));
            Assert.That(shared.Lines(), Is.EqualTo(new[]
            {
                "at res://scripts/cloud.gd:7 in job: error from a thread (x200)",
                "at res://scripts/cloud.gd:8 in job: another error (x100)",
            }));
        }

        [Test]
        public void TheLoggerTellsTheLineAScriptErrorStoppedTheWatchedRunAtItsFirstOneThere()
        {
            // The watched run(): only a SCRIPT ERROR in that function of that script stops it, its first one; none
            // for a helper's.
            var watched = new AutoTour.ScriptErrors();
            watched.LogError("run", "res://tests/x.gd", 3, "before the watch", "", Script);
            watched.Watch("res://tests/x.gd", "run");
            watched.LogError("_helper", "res://tests/x.gd", 30, "a helper stopped, run() goes on", "", Script);
            watched.LogError("run", "res://scripts/game_thing.gd", 5, "another script's run()", "", Script);
            watched.LogError("run", "res://tests/x.gd", 9, "an engine error in run(): it goes on", "", AutoTour.ErrorType.Error);
            int before = watched.StoppedAt();
            watched.LogError("run", "res://tests/x.gd", 18, "Invalid call. Nonexistent function 'size' in base 'Nil'.", "", Script);
            watched.LogError("run", "res://tests/x.gd", 25, "a later one", "", Script);
            Assert.That(before, Is.EqualTo(0));
            Assert.That(watched.StoppedAt(), Is.EqualTo(18));
            Assert.That(watched.Count(), Is.EqualTo(5));
            Assert.That(new AutoTour.ScriptErrors().StoppedAt(), Is.EqualTo(0));
        }

        [Test]
        public void ALineZeroStopIsLine1()
        {
            // (maxi(line, 1): a stop with no line still stops)
            var watched = new AutoTour.ScriptErrors();
            watched.Watch("Assets/WolfArena/Tests/Tour/X.cs", "Run");
            watched.LogError("Run", "Assets/WolfArena/Tests/Tour/X.cs", 0, "no line", "", Script);
            Assert.That(watched.StoppedAt(), Is.EqualTo(1));
        }

        // ------------------------------------------------------------------ the Unity log as Godot's logger sees it

        static bool From(string condition, string stack, int type, out string function, out string file, out int line,
            out string code, out AutoTour.ErrorType kind) =>
            AutoTour.FromLog(condition, stack, type, out function, out file, out line, out code, out kind);

        [Test]
        public void AnExceptionIsAScriptErrorAtTheInnermostFrameWithAFile()
        {
            const string stack =
                "WolfArena.Tour.Tests.AutotestFixture+<Run>d__2.MoveNext () (at <8e2b77a56e3e4b0d9a3b1d0b62c1f0aa>:0)\n"
                + "WolfArena.Game.Player.ForgetAimHold () (at Assets/WolfArena/Scripts/Game/Fighters/Player.cs:728)\n"
                + "WolfArena.Tour.Tests.AutoTour.AimAt (WolfArena.Game.Player p, UnityEngine.Vector3 target) (at Assets/WolfArena/Tests/Tour/AutoTour.cs:300)\n"
                + "UnityEngine.SetupCoroutine.InvokeMoveNext (System.Collections.IEnumerator enumerator, System.IntPtr returnValueAddress) (at <0d9ba1bd4d4b4a3e9d8e000000000000>:0)\n";
            Assert.That(From("NotSupportedException: WolfArena: Player.ForgetAimHold comes with unity/arena STEP 2c", stack,
                AutoTour.LOG_EXCEPTION, out string function, out string file, out int line, out string code, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo(Script));
            Assert.That(function, Is.EqualTo("ForgetAimHold"));
            Assert.That(file, Is.EqualTo("Assets/WolfArena/Scripts/Game/Fighters/Player.cs"));
            Assert.That(line, Is.EqualTo(728));
            Assert.That(code, Is.EqualTo("NotSupportedException: WolfArena: Player.ForgetAimHold comes with unity/arena STEP 2c"));
        }

        [Test]
        public void AnExceptionOutOfACoroutineIsNamedAfterTheMethodItWasWrittenIn()
        {
            const string stack = "WolfArena.Tour.Tests.AutotestFixture+<Run>d__2.MoveNext () (at /slots/2/Assets/WolfArena/Tests/Tour/AutotestFixture.cs:31)\n";
            From("NullReferenceException: Object reference not set to an instance of an object\nmore", stack, AutoTour.LOG_EXCEPTION,
                out string function, out string file, out int line, out string code, out var kind);
            Assert.That(kind, Is.EqualTo(Script));
            Assert.That(function, Is.EqualTo("Run"));
            Assert.That(file, Is.EqualTo("Assets/WolfArena/Tests/Tour/AutotestFixture.cs"));
            Assert.That(line, Is.EqualTo(31));
            Assert.That(code, Is.EqualTo("NullReferenceException: Object reference not set to an instance of an object"));
        }

        [Test]
        public void AnExceptionWithNoFrameIsStillAScriptError()
        {
            From("InvalidOperationException: x", "", AutoTour.LOG_EXCEPTION, out string function, out string file, out int line,
                out _, out var kind);
            Assert.That(kind, Is.EqualTo(Script));
            Assert.That(function + file, Is.Empty);
            Assert.That(line, Is.EqualTo(0));
        }

        [Test]
        public void ThePortsScriptErrorLineIsAScriptErrorAtItsAtLine()
        {
            // Core.Rules ScriptError's text (a GDScript runtime error the ported rules reproduce), with Unity's stack
            // trace of the Debug.LogError under it.
            string text = "SCRIPT ERROR: Invalid access to property or key 'rounds' on a base object of type 'Dictionary'.\n"
                + "          at: RoomRules.sanitize (res://scripts/room_rules.gd:57)";
            Assert.That(From(text, "UnityEngine.Debug:LogError (object)\nWolfArena.App.Log:Error (string) (at Assets/WolfArena/Scripts/App/Platform/Log.cs:18)\n",
                AutoTour.LOG_ERROR, out string function, out string file, out int line, out string code, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo(Script));
            Assert.That(function, Is.EqualTo("sanitize"));
            Assert.That(file, Is.EqualTo("res://scripts/room_rules.gd"));
            Assert.That(line, Is.EqualTo(57));
            Assert.That(code, Is.EqualTo("Invalid access to property or key 'rounds' on a base object of type 'Dictionary'."));
            From(text, "", AutoTour.LOG_ASSERT, out _, out _, out _, out _, out kind);
            Assert.That(kind, Is.EqualTo(Script));
        }

        [Test]
        public void AScriptErrorLineWithAWindowsFileKeepsItsLine()
        {
            string text = AutoTour.ScriptErrorText("boom", "Run", "C:\\work\\Unity\\Assets\\WolfArena\\Tests\\Tour\\X.cs", 12);
            From(text, "", AutoTour.LOG_ERROR, out string function, out string file, out int line, out string code, out var kind);
            Assert.That(kind, Is.EqualTo(Script));
            Assert.That(function, Is.EqualTo("Run"));
            Assert.That(file, Is.EqualTo("Assets/WolfArena/Tests/Tour/X.cs"));
            Assert.That(line, Is.EqualTo(12));
            Assert.That(code, Is.EqualTo("boom"));
        }

        [Test]
        public void PushErrorPushWarningAndPrintsAreNoScriptErrors()
        {
            Assert.That(From("autotest fixture: a push_error() does not fail a run", "", AutoTour.LOG_ERROR,
                out _, out _, out _, out _, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo(AutoTour.ErrorType.Error));
            Assert.That(From("autotest fixture: nor does a push_warning()", "", AutoTour.LOG_WARNING,
                out _, out _, out _, out _, out kind), Is.True);
            Assert.That(kind, Is.EqualTo(AutoTour.ErrorType.Warning));
            Assert.That(From("SCRIPT ERROR: a warning that says so is a warning", "", AutoTour.LOG_WARNING,
                out _, out _, out _, out _, out kind), Is.True);
            Assert.That(kind, Is.EqualTo(AutoTour.ErrorType.Warning));
            Assert.That(From("SCRIPT ERROR: a print", "", AutoTour.LOG_LOG, out _, out _, out _, out _, out _), Is.False,
                "a print is no error at all (Godot's _log_message)");
            var errs = new AutoTour.ScriptErrors();
            errs.TakeLog("autotest fixture: a push_error() does not fail a run", "", AutoTour.LOG_ERROR);
            errs.TakeLog("autotest fixture: nor does a push_warning()", "", AutoTour.LOG_WARNING);
            errs.TakeLog("[autotest] saved shots/01_lobby.png", "", AutoTour.LOG_LOG);
            Assert.That(errs.Count(), Is.EqualTo(0));
        }

        [Test]
        public void GodotNamesAMethodWithoutItsClass()
        {
            Assert.That(AutoTour.GodotFunction("WolfArena.UI.Lobby.OpenWardrobe"), Is.EqualTo("OpenWardrobe"));
            Assert.That(AutoTour.GodotFunction("UnityEngine.Debug:LogError"), Is.EqualTo("LogError"));
            Assert.That(AutoTour.GodotFunction("WolfArena.Tour.Tests.AutotestFixture+<Run>d__2.MoveNext"), Is.EqualTo("Run"));
            Assert.That(AutoTour.GodotFunction("<StopsHalfWay>d__3"), Is.EqualTo("StopsHalfWay"));
            Assert.That(AutoTour.GodotFunction("WolfArena.Tour.Tests.X+<>c.<Run>b__3_0"), Is.EqualTo("Run"));
            Assert.That(AutoTour.GodotFunction("WolfArena.Tour.Tests.X+<>c__DisplayClass3_0.<Run>b__1"), Is.EqualTo("Run"));
            Assert.That(AutoTour.GodotFunction("WolfArena.Tour.Tests.X.<Run>g__Settle|3_0"), Is.EqualTo("Settle"));
            Assert.That(AutoTour.GodotFunction("run"), Is.EqualTo("run"));
            Assert.That(AutoTour.GodotFunction(null), Is.EqualTo(""));
        }

        [Test]
        public void AFileIsNamedAsTheProjectNamesIt()
        {
            Assert.That(AutoTour.ProjectFile("Assets/WolfArena/Tests/Tour/X.cs"), Is.EqualTo("Assets/WolfArena/Tests/Tour/X.cs"));
            Assert.That(AutoTour.ProjectFile("/slots/1/Assets/WolfArena/Tests/Tour/X.cs"), Is.EqualTo("Assets/WolfArena/Tests/Tour/X.cs"));
            Assert.That(AutoTour.ProjectFile("/w/Unity/Dotnet/../Assets/WolfArena/Tests/Tour/X.cs"), Is.EqualTo("Assets/WolfArena/Tests/Tour/X.cs"));
            Assert.That(AutoTour.ProjectFile("D:\\u\\Assets\\WolfArena\\X.cs"), Is.EqualTo("Assets/WolfArena/X.cs"));
            Assert.That(AutoTour.ProjectFile("res://tests/autotest_fixture.gd"), Is.EqualTo("res://tests/autotest_fixture.gd"));
            Assert.That(AutoTour.ProjectFile("/usr/lib/mono/Thing.cs"), Is.EqualTo("Thing.cs"));
            Assert.That(AutoTour.ProjectFile(null), Is.EqualTo(""));
        }

        // ------------------------------------------------------------------ TourDriver: GDScript's await under Unity

        readonly List<string> said = new List<string>();
        readonly List<string> reported = new List<string>();
        int stopLine;

        [SetUp]
        public void Clear()
        {
            said.Clear();
            reported.Clear();
            stopLine = 0;
            frame = 0;
            quitFrame = 0;
            exitCode = -1;
        }

        /// <summary>Drives the run frame by frame as Unity would (each object passed up is a frame); the frames.</summary>
        static int Frames(TourDriver driver, int most = 1000)
        {
            IEnumerator unity = driver.Drive();
            int frames = 0;
            while (unity.MoveNext())
            {
                frames++;
                if (frames > most)
                    throw new InvalidOperationException("the run never ended");
            }
            return frames;
        }

        TourDriver Driver(IEnumerator run, Func<bool> stop = null) => new TourDriver(run, reported.Add, stop);

        static int Here([CallerLineNumber] int line = 0) => line;

        static string ThisFile([CallerFilePath] string file = "") => AutoTour.ProjectFile(file);

        IEnumerator GivesAfterAHelper()
        {
            said.Add("run starts");
            yield return Helper();
            said.Add("run goes on");
            yield return null;
            said.Add("run ends");
            yield return new TourResult(3);
            said.Add("never");
        }

        IEnumerator Helper()
        {
            said.Add("helper starts");
            yield return null;
            said.Add("helper ends");
        }

        [Test]
        public void AnAwaitedHelperRunsAtOnceAndItsCallerGoesOnWhenItHasEnded()
        {
            var driver = Driver(GivesAfterAHelper());
            IEnumerator unity = driver.Drive();
            Assert.That(unity.MoveNext(), Is.True);
            Assert.That(said, Is.EqualTo(new[] { "run starts", "helper starts" }), "the helper ran in the run's frame, up to its wait");
            Assert.That(driver.Depth, Is.EqualTo(2));
            Assert.That(unity.MoveNext(), Is.True);
            Assert.That(said, Is.EqualTo(new[] { "run starts", "helper starts", "helper ends", "run goes on" }));
            Assert.That(unity.MoveNext(), Is.False);
            Assert.That(said, Is.EqualTo(new[] { "run starts", "helper starts", "helper ends", "run goes on", "run ends" }));
            Assert.That(driver.Finished && driver.ReachedEnd, Is.True);
            Assert.That(driver.Result, Is.EqualTo(3));
            Assert.That(driver.StoppedAt, Is.EqualTo(0));
            Assert.That(reported, Is.Empty);
        }

        IEnumerator RunsOffItsEnd()
        {
            yield return null;
        }

        [Test]
        public void ARunThatRunsOffItsEndGivesNothing()
        {
            var driver = Driver(RunsOffItsEnd());
            Assert.That(Frames(driver), Is.EqualTo(1));
            Assert.That(driver.ReachedEnd, Is.True);
            Assert.That(driver.Result, Is.Null);
            Assert.That(AutoTour.ScriptExitCode(driver.Result, 0, driver.StoppedAt), Is.EqualTo(AutoTour.EXIT_STOPPED));
        }

        // The message of the exception StopsItself's line throws: a null dereference's, as this runtime words it. Unity's
        // Mono words it without the period that `new NullReferenceException().Message` ends with there; .NET words both
        // alike.
        static string NullDereferenceMessage()
        {
            object nothing = null;
            try
            {
                return nothing.ToString();
            }
            catch (NullReferenceException e)
            {
                return e.Message;
            }
        }

        IEnumerator StopsItself()
        {
            said.Add("run stops on purpose on the next line");
            yield return null;
            object nothing = null;
            stopLine = Here(); said.Add(nothing.ToString());
            said.Add("went on");
            yield return new TourResult(0);
        }

        [Test]
        public void AnExceptionInRunStopsItThere()
        {
            var driver = Driver(StopsItself());
            Frames(driver);
            Assert.That(said, Is.EqualTo(new[] { "run stops on purpose on the next line" }));
            Assert.That(driver.Finished, Is.True);
            Assert.That(driver.ReachedEnd, Is.False);
            Assert.That(driver.Result, Is.Null);
            Assert.That(driver.StoppedAt, Is.EqualTo(stopLine), "the line of Run() it stopped at");
            Assert.That(reported.Count, Is.EqualTo(1));
            Assert.That(reported[0], Does.StartWith("SCRIPT ERROR: NullReferenceException: "));
            Assert.That(reported[0], Does.Contain("\n          at: StopsItself (" + ThisFile() + ":" + stopLine.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"));
            // As the harness gets it: the Unity log's error line, through its logger, watching Run().
            var errs = new AutoTour.ScriptErrors();
            errs.Watch(ThisFile(), "StopsItself");
            errs.TakeLog(reported[0], "UnityEngine.Debug:LogError (object)", AutoTour.LOG_ERROR);
            Assert.That(errs.Count(), Is.EqualTo(1));
            Assert.That(errs.StoppedAt(), Is.EqualTo(stopLine));
            Assert.That(errs.Lines()[0], Is.EqualTo("at " + ThisFile() + ":" + stopLine.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " in StopsItself: NullReferenceException: " + NullDereferenceMessage()));
            Assert.That(AutoTour.ScriptExitCode(driver.Result, errs.Count(), driver.StoppedAt), Is.EqualTo(AutoTour.EXIT_STOPPED));
            // The harness's last line: the await gave the 0 of run()'s `-> int` (autotest_unit's line), not <null>.
            object gave = AutoTour.ScriptResult(driver.Result, driver.StoppedAt);
            Assert.That(gave, Is.EqualTo(0L));
            Assert.That(AutoTour.ScriptSummary("res://tests/x.gd", AutoTour.EXIT_STOPPED, gave, errs.Count(), driver.StoppedAt),
                Is.EqualTo("res://tests/x.gd: exit 101 (run() gave 0 when a script error stopped it at line "
                    + stopLine.ToString(System.Globalization.CultureInfo.InvariantCulture) + ", 1 script error)"));
        }

        IEnumerator HelperStops()
        {
            yield return null;
            said.Add("the helper stops on purpose on the next line");
            object nothing = null;
            stopLine = Here(); said.Add(nothing.ToString());
            said.Add("the helper went on");
        }

        IEnumerator GoesOnAfterItsHelperStopped()
        {
            yield return HelperStops();
            said.Add("run reached its end after its helper stopped");
            yield return new TourResult(0);
        }

        [Test]
        public void AnExceptionInAnAwaitedHelperStopsTheHelperAndRunGoesOn()
        {
            var driver = Driver(GoesOnAfterItsHelperStopped());
            Frames(driver);
            Assert.That(said, Is.EqualTo(new[] { "the helper stops on purpose on the next line", "run reached its end after its helper stopped" }));
            Assert.That(driver.ReachedEnd, Is.True);
            Assert.That(driver.Result, Is.EqualTo(0));
            Assert.That(driver.StoppedAt, Is.EqualTo(0));
            Assert.That(reported.Count, Is.EqualTo(1));
            Assert.That(reported[0], Does.Contain("at: HelperStops (" + ThisFile() + ":" + stopLine.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"));
            var errs = new AutoTour.ScriptErrors();
            errs.Watch(ThisFile(), "GoesOnAfterItsHelperStopped");
            errs.TakeLog(reported[0], "", AutoTour.LOG_ERROR);
            Assert.That(errs.StoppedAt(), Is.EqualTo(0), "a helper's SCRIPT ERROR does not stop the watched Run()");
            Assert.That(AutoTour.ScriptExitCode(driver.Result, errs.Count(), driver.StoppedAt), Is.EqualTo(1));
        }

        int callLine;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Throws() => throw new InvalidOperationException("from a plain method");

        IEnumerator CallsAPlainMethodThatThrows()
        {
            yield return null;
            callLine = Here(); Throws();
            said.Add("went on");
        }

        [Test]
        public void AnExceptionInAPlainMethodAlsoStopsTheCoroutineThatCalledIt()
        {
            // The C# difference: the error is named where it came (Throws), and Run() stopped at its call.
            var driver = Driver(CallsAPlainMethodThatThrows());
            Frames(driver);
            Assert.That(said, Is.Empty);
            Assert.That(driver.StoppedAt, Is.EqualTo(callLine));
            Assert.That(reported.Count, Is.EqualTo(1));
            Assert.That(reported[0], Does.StartWith("SCRIPT ERROR: InvalidOperationException: from a plain method\n          at: Throws (" + ThisFile() + ":"));
        }

        IEnumerator EndsAHelperWithAValue()
        {
            yield return GivesEarly();
            said.Add("run goes on");
            yield return new TourResult(7L);
        }

        IEnumerator GivesEarly()
        {
            said.Add("helper gives");
            yield return new TourResult("ignored");
            said.Add("never");
        }

        [Test]
        public void AValueEndsTheCoroutineThatGivesIt()
        {
            var driver = Driver(EndsAHelperWithAValue());
            Assert.That(Frames(driver), Is.EqualTo(0), "no frame passed: it all ran at once");
            Assert.That(said, Is.EqualTo(new[] { "helper gives", "run goes on" }));
            Assert.That(driver.Result, Is.EqualTo(7L));
        }

        bool cleaned;

        IEnumerator WaitsForever()
        {
            try
            {
                while (true)
                    yield return null;
            }
            finally
            {
                cleaned = true;
            }
        }

        [Test]
        public void AQuitEndsTheRunWhereItIs()
        {
            int frames = 0;
            cleaned = false;
            var driver = Driver(WaitsForever(), () => frames >= 3);
            IEnumerator unity = driver.Drive();
            while (unity.MoveNext())
                frames++;
            Assert.That(frames, Is.EqualTo(3));
            Assert.That(driver.Interrupted && driver.Finished, Is.True);
            Assert.That(driver.ReachedEnd, Is.False);
            Assert.That(driver.Result, Is.Null);
            Assert.That(cleaned, Is.True, "its finally blocks ran");
            Assert.That(driver.Depth, Is.EqualTo(0));
        }

        // get_tree().quit() as AutoTour.Quit has it: the frame count (Time.frameCount) moves on with each frame Unity
        // waits; the process ends at the end of the frame of the first quit (AutoTour.ProcessEnded).
        int frame;
        int quitFrame;
        int exitCode;

        void QuitNow(int code)
        {
            if (exitCode < 0)
                quitFrame = frame;
            exitCode = code;
        }

        bool Ended() => AutoTour.ProcessEnded(exitCode, quitFrame, frame);

        int FramesCounted(TourDriver driver)
        {
            IEnumerator unity = driver.Drive();
            int frames = 0;
            while (unity.MoveNext())
            {
                frame++;
                if (++frames > 1000)
                    throw new InvalidOperationException("the run never ended");
            }
            return frames;
        }

        IEnumerator EndsAtOnce()
        {
            said.Add("helper");
            yield break;
        }

        IEnumerator QuitsAndEndsInOneFrame()
        {
            yield return null;
            QuitNow(3);
            said.Add("quit");
            yield return EndsAtOnce();               // (an awaited helper with no wait: the same frame)
            said.Add("went on in its frame");
            yield return new TourResult(0L);
        }

        [Test]
        public void AQuitLetsTheRunGoOnToTheEndOfItsFrame()
        {
            var driver = Driver(QuitsAndEndsInOneFrame(), Ended);
            Assert.That(FramesCounted(driver), Is.EqualTo(1));
            Assert.That(said, Is.EqualTo(new[] { "quit", "helper", "went on in its frame" }));
            Assert.That(driver.Interrupted, Is.False);
            Assert.That(driver.ReachedEnd, Is.True, "_run_script's lines and code follow it (the last quit() of a frame wins)");
            Assert.That(driver.Result, Is.EqualTo(0L));
        }

        IEnumerator QuitsAndWaits()
        {
            QuitNow(0);
            said.Add("quit");
            yield return null;
            said.Add("never: the process ended with the frame");
            yield return new TourResult(0L);
        }

        [Test]
        public void AQuitEndsTheRunAtItsFirstWaitPastItsFrame()
        {
            var driver = Driver(QuitsAndWaits(), Ended);
            Assert.That(FramesCounted(driver), Is.EqualTo(1));
            Assert.That(said, Is.EqualTo(new[] { "quit" }));
            Assert.That(driver.Interrupted && driver.Finished, Is.True);
            Assert.That(driver.ReachedEnd, Is.False, "no lines of _run_script: its code stands");
            Assert.That(exitCode, Is.EqualTo(0));
        }

        [Test]
        public void TheProcessEndsWithTheFrameOfTheFirstQuit()
        {
            Assert.That(AutoTour.ProcessEnded(-1, 0, 5), Is.False, "nothing quit");
            Assert.That(AutoTour.ProcessEnded(0, 7, 7), Is.False, "the frame of the quit goes on");
            Assert.That(AutoTour.ProcessEnded(3, 7, 8), Is.True);
        }

        [Test]
        public void WhatIsNeitherACoroutineNorAValueIsPassedUpToUnity()
        {
            var token = new object();
            var driver = Driver(Yields(token));
            IEnumerator unity = driver.Drive();
            Assert.That(unity.MoveNext(), Is.True);
            Assert.That(unity.Current, Is.SameAs(token), "a WaitForFixedUpdate, an AsyncOperation...: Unity waits for it");
            Assert.That(unity.MoveNext(), Is.False);
        }

        static IEnumerator Yields(object what)
        {
            yield return what;
        }

        // ------------------------------------------------------------------ ScriptTour.Load: load(path), scr.new()

        [Test]
        public void ATourIsFoundByItsGodotPathAndMadeNew()
        {
            ScriptTour a = ScriptTour.Load(ProbeTour.Script);
            ScriptTour b = ScriptTour.Load(ProbeTour.Script);
            Assert.That(a, Is.InstanceOf<ProbeTour>());
            Assert.That(b, Is.Not.SameAs(a), "a new one each run");
            Assert.That(a.ScriptPath, Is.EqualTo(ProbeTour.Script));
            Assert.That(a.SourceFile, Is.EqualTo(ThisFile()), "the file its Run() is watched in");
            Assert.That(a.SourceFile, Does.StartWith("Assets/WolfArena/Tests/Tour/"));
            Assert.That(ScriptTour.Load("res://tests/no_such_test.gd"), Is.Null);
            Assert.That(ScriptTour.Load(null), Is.Null);
        }

        [Test]
        public void TheProbeTourPasses()
        {
            ScriptTour tour = ScriptTour.Load(ProbeTour.Script);
            var driver = Driver(tour.Run(null));
            Frames(driver);
            Assert.That(AutoTour.ScriptExitCode(driver.Result, 0, driver.StoppedAt), Is.EqualTo(0));
        }
    }

    /// <summary>A tour for the lookup's test: one frame, no check failed.</summary>
    [GodotScript(Script)]
    public sealed class ProbeTour : ScriptTour
    {
        public const string Script = "res://tests/autotour_probe.gd";

        public override IEnumerator Run(AutoTour at)
        {
            yield return null;
            yield return Gave(0);
        }
    }
}
