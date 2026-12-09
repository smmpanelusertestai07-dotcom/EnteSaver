extends Node
## A test that fails on purpose, for the harness's own check (tools/qa/run_checks.sh step "harness"):
## scripts/autotest.gd must never pass a run that a SCRIPT ERROR stopped. LW_FIXTURE picks how:
##   stop    a SCRIPT ERROR in run() itself after its first await (as a tour's): run() stops there
##           and its await gives the 0 of `-> int` ("every check passed"); the harness exits
##           EXIT_STOPPED with a FAIL line for each;
##   helper  a helper of run() stops on a SCRIPT ERROR, run() goes on to its end with no failed
##           check: the harness exits 1 with a FAIL line for the error;
##   pass    no SCRIPT ERROR, only a push_error() and a push_warning() (engine messages): exit 0.
## No real check (its name is neither shots_*.gd nor *_check.gd); the unit side: tests/autotest_unit.gd.


func run(at: Node) -> int:
	var how := OS.get_environment("LW_FIXTURE")
	await at.wait(0.1)
	if how == "stop":
		print("fixture: run() stops on purpose on the next line")
		var nothing: Variant = null
		nothing.call("size")          # a SCRIPT ERROR (Nil has no call()): run() stops here
		print("fixture: run() went on (never printed)")
		return 0
	if how == "helper":
		await _stops_half_way(at)
		print("fixture: run() reached its end after its helper stopped")
		return 0
	push_error("autotest fixture: a push_error() does not fail a run")
	push_warning("autotest fixture: nor does a push_warning()")
	return 0


func _stops_half_way(at: Node) -> void:
	await at.wait(0.1)
	print("fixture: the helper stops on purpose on the next line")
	var nothing: Variant = null
	nothing.call("size")              # a SCRIPT ERROR: this helper stops here, run() goes on
	print("fixture: the helper went on (never printed)")
