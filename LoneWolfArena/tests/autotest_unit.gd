extends RefCounted
## Unit tests of the autotest harness's verdict on a script test (scripts/autotest.gd), run from
## tests/run_tests.gd: the exit code from what run() gave and the SCRIPT ERRORs logged while it ran
## (script_exit_code: a run() a SCRIPT ERROR stopped, whose await still gave the 0 of `-> int`, one
## that gave no number, a count past 255, a SCRIPT ERROR beside no failed check), the harness's own
## FAIL lines (script_fail_lines), its last line (script_summary) and what its logger keeps
## (ScriptErrors: SCRIPT ERRORs only, each once with how often it came, at most KEEP of them, from
## any thread; the line the watched run() stopped at). End to end on real failing scripts:
## tools/qa/run_checks.sh step "harness" (tests/autotest_fixture.gd).

const Autotest := preload("res://scripts/autotest.gd")


static func run(runner: Node) -> void:
	_exit_codes(runner)
	_fail_lines(runner)
	_logger(runner)


static func _exit_codes(t: Node) -> void:
	t._check(Autotest.script_exit_code(0, 0) == 0, "autotest: a run whose checks all passed exits 0")
	t._check(Autotest.script_exit_code(3, 0) == 3, "autotest: a run exits with its count of failed checks")
	t._check(Autotest.script_exit_code(256, 0) == Autotest.EXIT_MAX_FAILS and Autotest.script_exit_code(1000, 0) == Autotest.EXIT_MAX_FAILS,
		"autotest: a count past what the shell keeps exits as EXIT_MAX_FAILS (256 never reads as 0)")
	t._check(Autotest.script_exit_code(-2, 0) == 1, "autotest: a negative count is a failure")
	t._check(Autotest.script_exit_code(null, 0) == Autotest.EXIT_STOPPED and Autotest.script_exit_code("0", 0) == Autotest.EXIT_STOPPED
		and Autotest.script_exit_code(0.0, 0) == Autotest.EXIT_STOPPED, "autotest: a run() that gives no int did not reach its end (EXIT_STOPPED)")
	t._check(Autotest.script_exit_code(null, 1) == Autotest.EXIT_STOPPED, "autotest: ... also with its SCRIPT ERROR")
	t._check(Autotest.script_exit_code(0, 1, 18) == Autotest.EXIT_STOPPED and Autotest.script_exit_code(2, 1, 18) == Autotest.EXIT_STOPPED,
		"autotest: a run() a SCRIPT ERROR stopped did not reach its end (EXIT_STOPPED), whatever its await gave (the 0 of `-> int`)")
	t._check(Autotest.script_exit_code(0, 1) == 1 and Autotest.script_exit_code(4, 2) == 4,
		"autotest: a SCRIPT ERROR fails a run whose checks passed (exit 1), a count stays as it is")
	t._check(Autotest.EXIT_STOPPED > Autotest.EXIT_MAX_FAILS and Autotest.EXIT_STOPPED < 126,
		"autotest: EXIT_STOPPED is no count of failed checks and no code the shell keeps for itself")


static func _fail_lines(t: Node) -> void:
	var path := "res://tests/shots_lobby.gd"
	var err := "at res://tests/shots_lobby.gd:268 in run: Invalid access to property or key 'text' on a base object of type 'null instance'."
	var stopped := Autotest.script_fail_lines(path, 0, PackedStringArray([err]), 0, 268)
	t._check(stopped.size() == 2 and stopped[0] == "FAIL  res://tests/shots_lobby.gd ran to its end (a SCRIPT ERROR stopped its run() at line 268)"
		and stopped[1] == "FAIL  SCRIPT ERROR " + err, "autotest: a stopped run prints its own FAIL line and its SCRIPT ERROR's (%s)" % str(stopped))
	var no_count := Autotest.script_fail_lines(path, null, PackedStringArray())
	t._check(no_count.size() == 1 and no_count[0] == "FAIL  res://tests/shots_lobby.gd ran to its end (its run() gave <null>, no count of failed checks)",
		"autotest: a run() that gave no number has its own FAIL line (%s)" % str(no_count))
	t._check(Autotest.script_fail_lines(path, 0, PackedStringArray()).is_empty() and Autotest.script_fail_lines(path, 2, PackedStringArray()).is_empty(),
		"autotest: a run that reached its end with no SCRIPT ERROR adds no line (its own FAIL lines say the rest)")
	# The last line is in every script step's log: tools/qa/run_checks.sh's last scan fails a run for
	# any log holding SCRIPT ERROR, so it never does (else every passed script step failed the run).
	var quiet := Autotest.script_summary(path, 0, 0, 0)
	var loud := Autotest.script_summary(path, Autotest.EXIT_STOPPED, 0, 3, 268)
	t._check(quiet == "res://tests/shots_lobby.gd: exit 0 (run() gave 0, no script error)"
		and loud == "res://tests/shots_lobby.gd: exit 101 (run() gave 0 when a script error stopped it at line 268, 3 script errors)"
		and Autotest.script_summary(path, 1, 0, 1).ends_with(", 1 script error)") and "SCRIPT ERROR" not in quiet + loud,
		"autotest: the last line says the exit and the script errors without the words the full run's scan fails for (%s | %s)" % [quiet, loud])
	var more := Autotest.script_fail_lines(path, 0, PackedStringArray([err]), 3)
	t._check(more.size() == 2 and more[1] == "FAIL  3 more SCRIPT ERRORS" and Autotest.script_fail_lines(path, 0, PackedStringArray(), 1)[0] == "FAIL  1 more SCRIPT ERROR",
		"autotest: the SCRIPT ERRORs past the kept ones are counted on one line (%s)" % str(more))


static func _logger(t: Node) -> void:
	var errs := Autotest.ScriptErrors.new()
	var none: Array[ScriptBacktrace] = []
	errs._log_error("_helper", "res://tests/x.gd", 12, "Invalid call. Nonexistent function 'size' in base 'Nil'.", "", false, Logger.ERROR_TYPE_SCRIPT, none)
	errs._log_error("_helper", "res://tests/x.gd", 12, "Invalid call. Nonexistent function 'size' in base 'Nil'.", "", false, Logger.ERROR_TYPE_SCRIPT, none)
	errs._log_error("_on_tap", "res://scripts/lobby.gd", 40, "Out of bounds get index '3'", "the rationale", false, Logger.ERROR_TYPE_SCRIPT, none)
	errs._log_error("push_error", "core/variant/variant_utility.cpp", 1, "a push_error()", "", false, Logger.ERROR_TYPE_ERROR, none)
	errs._log_error("push_warning", "core/variant/variant_utility.cpp", 1, "a push_warning()", "", false, Logger.ERROR_TYPE_WARNING, none)
	errs._log_error("compile", "shader", 1, "a shader error", "", false, Logger.ERROR_TYPE_SHADER, none)
	var lines := errs.lines()
	t._check(errs.count() == 3 and errs.unkept() == 0 and lines.size() == 2
		and lines[0] == "at res://tests/x.gd:12 in _helper: Invalid call. Nonexistent function 'size' in base 'Nil'. (x2)"
		and lines[1] == "at res://scripts/lobby.gd:40 in _on_tap: the rationale",
		"autotest: the logger keeps SCRIPT ERRORs only, each once with its count, the test's and the game's (%s)" % str(lines))
	var many := Autotest.ScriptErrors.new()
	for i in Autotest.ScriptErrors.KEEP + 5:
		many._log_error("f", "res://scripts/a.gd", i + 1, "error %d" % i, "", false, Logger.ERROR_TYPE_SCRIPT, none)
	many._log_error("f", "res://scripts/a.gd", 1, "error 0", "", false, Logger.ERROR_TYPE_SCRIPT, none)
	t._check(many.count() == Autotest.ScriptErrors.KEEP + 6 and many.unkept() == 5 and many.lines().size() == Autotest.ScriptErrors.KEEP
		and many.lines()[0].ends_with("error 0 (x2)"), "autotest: the logger keeps at most KEEP different errors, the rest only counted")
	# From other threads at once (a WorkerThreadPool task's SCRIPT ERROR comes in there): none lost.
	# (Each task logs line 7 before line 8, so line 7's comes first.)
	var shared := Autotest.ScriptErrors.new()
	var task := WorkerThreadPool.add_group_task(func(i: int) -> void:
		shared._log_error("job", "res://scripts/cloud.gd", 7, "error from a thread", "", false, Logger.ERROR_TYPE_SCRIPT, none)
		if i % 2 == 0:
			shared._log_error("job", "res://scripts/cloud.gd", 8, "another error", "", false, Logger.ERROR_TYPE_SCRIPT, none), 200)
	WorkerThreadPool.wait_for_group_task_completion(task)
	t._check(shared.count() == 300 and shared.lines() == PackedStringArray(["at res://scripts/cloud.gd:7 in job: error from a thread (x200)",
		"at res://scripts/cloud.gd:8 in job: another error (x100)"]), "autotest: the logger counts errors from many threads at once (%s)" % str(shared.lines()))
	# The watched run(): only a SCRIPT ERROR in that function of that script stops it, its first one.
	var watched := Autotest.ScriptErrors.new()
	watched._log_error("run", "res://tests/x.gd", 3, "before the watch", "", false, Logger.ERROR_TYPE_SCRIPT, none)
	watched.watch("res://tests/x.gd", "run")
	watched._log_error("_helper", "res://tests/x.gd", 30, "a helper stopped, run() goes on", "", false, Logger.ERROR_TYPE_SCRIPT, none)
	watched._log_error("run", "res://scripts/game_thing.gd", 5, "another script's run()", "", false, Logger.ERROR_TYPE_SCRIPT, none)
	watched._log_error("run", "res://tests/x.gd", 9, "an engine error in run(): it goes on", "", false, Logger.ERROR_TYPE_ERROR, none)
	var before := watched.stopped_at()
	watched._log_error("run", "res://tests/x.gd", 18, "Invalid call. Nonexistent function 'size' in base 'Nil'.", "", false, Logger.ERROR_TYPE_SCRIPT, none)
	watched._log_error("run", "res://tests/x.gd", 25, "a later one", "", false, Logger.ERROR_TYPE_SCRIPT, none)
	t._check(before == 0 and watched.stopped_at() == 18 and watched.count() == 5 and Autotest.ScriptErrors.new().stopped_at() == 0,
		"autotest: the logger tells the line a SCRIPT ERROR stopped the watched run() at, its first one there, none for a helper's (%d, %d)"
		% [before, watched.stopped_at()])
