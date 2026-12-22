extends SceneTree
## The LAN duel's opponent as it is seen and met (PLAY WITHOUT INTERNET, 1 vs 1): the goldens of what the Godot game
## itself does with the other phone's fighter, made by the game's own scripts at MAIN, run as they are. One file a part:
##   ahead.json   net_smoother.gd ahead(now, trip_ms) in programs of states that come steady, late, bunched, doubled,
##                with a gap, without a clock and with a clock gone back, asked each frame as remote_fighter.gd asks it
##                (sample, then ahead); arena.gd ahead_trip_for(peer_rtt, relay_rtt) over measured and unmeasured trips.
##   push.json    a fighter run here (fighter.gd's own, driven by the inputs given) and the other phone's
##                (remote_fighter.gd: LAYER_PUPPET, put where the states that arrive say) at the same place, in real
##                physics ticks: walked and sprinted into, walking into it and through it, both running at each other
##                (they meet halfway), passing by, lying, stood on, in a corner, dying, gone away. Both fighters after
##                every tick, and where its phone has the other now (ahead_motion).
##   stream.json  6.4 s of a player on the other phone (it stands, runs with its body turned, sprints, jumps, walks
##                aiming, crouches, runs on, changes its weapon, heals, lies turning on a slope, stands up, is put
##                elsewhere twice, shoots) as its states come here late, bunched, doubled, some lost: remote_fighter.gd
##                after every frame at 30, 60, 90 and 120 frames a second (60 physics ticks a second, the states read
##                after a frame's ticks, then its _process), with what its model was told in the 60 one.
##   wall_spot.json  shield_wall.gd clear_spot(pos, fwd, fighters, space) as arena.gd _net_wall_at asks it for the wall the
##                other phone put down: seeded places of fighters run here and of the other phone's (standing, crouched,
##                lying each way, in the air, eliminated) round it, in the open and with map walls or another shield wall
##                near: where it stands here, or none.
## Godot space throughout: right-handed, -Z forward, Y up, radians. Every number but a whole one (an int, a flag, a
## size) is written as its double's 64 bits, 16 hex digits in two halves (exactly what Godot had; the "_" between them
## keeps a scan for phone numbers off the digits).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder. The output folder is the only
## argument: no machine path is written into a committed file. The game's scripts are loaded at run time (load()): a -s
## script is compiled before the autoloads exist, and the game's code names them.

const MAIN := "a404eb58"
const SEED := 20261222
const TICK_MS := 1000.0 / 60.0
const SETTLE := 10                      # idle ticks after a run's resets: it starts on its floor, at rest
const T0 := 40000.0                     # this phone's clock (ms) as a run's first tick comes
const S0 := 812345.0                    # the other phone's clock at that moment

## The other phone's fighter with this phone's clock held by this script (its two clock functions, nothing else).
const HELD_CLOCK := """extends "res://scripts/remote_fighter.gd"

var clock := 0.0


func _clock_ms() -> float:
	return clock


func _now() -> float:
	return clock / 1000.0
"""

## The runs of push.json, each on a floor of its own round its spot `at` (its top y = 0): "me" [offset, aim_yaw] the
## fighter run here with its `inputs` ([tick, kind, args...], before that tick), "it" [offset, aim_yaw, stance] the other
## phone's: its own phone moves it along `path` ([from tick, vx, vz] m/s; "jump": the ticks it jumps at, 7.6 m/s up,
## 22 m/s2 down), changes its stance (`stances` [tick, stance]) and sends a state every 3rd tick, which arrives `lag`
## ticks later; `trip` (ms): the trip its states are taken to take (trip_ms). `boxes`: walls. "away" and "it_dies"
## are inputs too. "expect" (not written out): [tick, "me" or "it", column, low, high], what the run is there to show.
const PUSH := [
	{"name": "walk_into_it", "at": Vector3(-150.0, 0.0, 0.0), "ticks": 70, "lag": 1, "trip": 10.0,
		"me": [Vector3(0.0, 0.0, 2.0), 0.0], "it": [Vector3.ZERO, PI, 0], "inputs": [[5, "move", 0.0, 1.0]],
		"expect": [[69, "me", "z", 0.7195, 0.73], [69, "me", "vz", -0.001, 0.001]]},
	{"name": "sprint_past_it", "at": Vector3(-120.0, 0.0, 0.0), "ticks": 75, "lag": 1, "trip": 10.0,
		"me": [Vector3(0.3, 0.0, 3.0), 0.0], "it": [Vector3.ZERO, PI, 0],
		"inputs": [[5, "sprint"], [5, "move", 0.0, 1.0]], "expect": [[74, "me", "z", -9.0, -0.5], [74, "me", "x", 0.7, 1.2]]},
	{"name": "it_walks_up", "at": Vector3(-90.0, 0.0, 0.0), "ticks": 90, "lag": 3, "trip": 50.0,
		"me": [Vector3.ZERO, 0.0], "it": [Vector3(0.1, 0.0, -3.0), PI, 0], "path": [[6, 0.0, 4.6], [35, 0.0, 0.0]], "inputs": [],
		"expect": [[89, "me", "z", -0.001, 0.2]]},
	{"name": "it_runs_through", "at": Vector3(-60.0, 0.0, 0.0), "ticks": 100, "lag": 6, "trip": 100.0,
		"me": [Vector3.ZERO, 0.0], "it": [Vector3(0.15, 0.0, -3.0), PI, 0], "path": [[6, 0.0, 4.6]], "inputs": [],
		"expect": [[99, "me", "x", -1.0, -0.2]]},
	{"name": "head_on", "at": Vector3(-30.0, 0.0, 0.0), "ticks": 100, "lag": 2, "trip": 34.0,
		"me": [Vector3(0.0, 0.0, 4.0), 0.0], "it": [Vector3(0.02, 0.0, -4.0), PI, 0],
		"path": [[6, 0.0, 4.6], [53, 0.0, 0.0]], "inputs": [[6, "move", 0.0, 1.0]],
		"expect": [[99, "me", "vz", -0.01, 0.01], [99, "me", "z", 0.30, 0.34]]},
	{"name": "head_on_late", "at": Vector3(0.0, 0.0, 0.0), "ticks": 120, "lag": 9, "trip": 300.0,
		"me": [Vector3(0.0, 0.0, 4.0), 0.0], "it": [Vector3(0.0, 0.0, -4.0), PI, 0],
		"path": [[6, 0.0, 4.6], [44, 0.0, 0.0]], "inputs": [[6, "move", 0.0, 1.0]]},
	{"name": "pass_by", "at": Vector3(30.0, 0.0, 0.0), "ticks": 90, "lag": 3, "trip": 50.0,
		"me": [Vector3(0.5, 0.0, 3.5), 0.0], "it": [Vector3(0.0, 0.0, -3.5), PI, 0], "path": [[6, 0.0, 4.6]],
		"inputs": [[6, "move", 0.0, 1.0]], "expect": [[89, "me", "z", -9.0, -0.5]]},
	{"name": "round_its_head_lying", "at": Vector3(60.0, 0.0, 0.0), "ticks": 80, "lag": 1, "trip": 10.0,
		"me": [Vector3(-0.3, 0.0, 2.4), 0.0], "it": [Vector3.ZERO, PI * 0.5, 0], "stances": [[4, 2]],
		"inputs": [[25, "move", 0.0, 1.0]], "expect": [[79, "it", "stance", 2, 2], [79, "me", "x", -0.8, -0.5]]},
	{"name": "into_its_legs_lying", "at": Vector3(0.0, 0.0, 40.0), "ticks": 80, "lag": 1, "trip": 10.0,
		"me": [Vector3(0.45, 0.0, 2.4), 0.0], "it": [Vector3.ZERO, PI * 0.5, 0], "stances": [[4, 2]],
		"inputs": [[25, "move", 0.0, 1.0]], "expect": [[79, "it", "stance", 2, 2], [79, "me", "z", 0.5, 0.8]]},
	{"name": "it_walks_over_me_lying", "at": Vector3(90.0, 0.0, 0.0), "ticks": 110, "lag": 3, "trip": 50.0,
		"me": [Vector3.ZERO, 0.0], "it": [Vector3(-3.0, 0.0, 0.5), -PI * 0.5, 0], "path": [[20, 4.6, 0.0], [60, 0.0, 0.0]],
		"inputs": [[2, "stance", "PRONE"]], "expect": [[109, "me", "stance", 2, 2]]},
	{"name": "drop_on_it", "at": Vector3(120.0, 0.0, 0.0), "ticks": 90, "lag": 1, "trip": 10.0,
		"me": [Vector3(0.1, 2.6, 0.05), 0.0], "it": [Vector3.ZERO, 0.0, 1], "inputs": [], "settle": 0,
		"expect": [[89, "me", "y", -0.01, 0.01]]},
	{"name": "it_jumps_past", "at": Vector3(150.0, 0.0, 0.0), "ticks": 80, "lag": 3, "trip": 50.0,
		"me": [Vector3(0.4, 0.0, 1.0), 0.0], "it": [Vector3(0.0, 0.0, -2.0), PI, 0], "path": [[6, 0.0, 4.6]], "jump": [12],
		"inputs": [[20, "move", 0.0, 0.6]]},
	{"name": "corner", "at": Vector3(-150.0, 0.0, 40.0), "ticks": 90, "lag": 3, "trip": 50.0,
		"boxes": [[Vector3(1.0, 1.5, 0.0), Vector3(1.0, 3.0, 6.0), 0.0], [Vector3(0.0, 1.5, 1.5), Vector3(6.0, 3.0, 1.0), 0.0]],
		"me": [Vector3(0.0, 0.0, 0.5), 0.0], "it": [Vector3(-2.5, 0.0, -1.5), PI, 0],
		"path": [[6, 3.4, 3.0], [50, 0.0, 0.0]], "inputs": [[60, "move", 0.0, 1.0]]},
	{"name": "lie_down_beside_it", "at": Vector3(-120.0, 0.0, 40.0), "ticks": 80, "lag": 1, "trip": 10.0,
		"me": [Vector3.ZERO, 0.0], "it": [Vector3(0.75, 0.0, 0.0), 0.0, 0],
		"inputs": [[3, "stance", "PRONE"], [30, "stance", "STAND"], [45, "stance", "CROUCH"], [60, "move", 1.0, 0.0]]},
	{"name": "it_lies_down_on_me", "at": Vector3(-90.0, 0.0, 40.0), "ticks": 80, "lag": 1, "trip": 10.0,
		"me": [Vector3(0.0, 0.0, -0.8), 0.0], "it": [Vector3.ZERO, 0.0, 0], "stances": [[10, 2], [50, 0]],
		"inputs": [[40, "stance", "CROUCH"]]},
	{"name": "it_dies", "at": Vector3(-60.0, 0.0, 40.0), "ticks": 80, "lag": 1, "trip": 10.0,
		"me": [Vector3(0.0, 0.0, 2.0), 0.0], "it": [Vector3.ZERO, PI, 0], "inputs": [[5, "move", 0.0, 1.0], [45, "it_dies"]],
		"expect": [[44, "me", "z", 0.7195, 0.73], [79, "me", "z", -9.0, -0.5]]},
	{"name": "it_goes_away", "at": Vector3(-30.0, 0.0, 40.0), "ticks": 90, "lag": 3, "trip": 50.0,
		"me": [Vector3(0.0, 0.0, 3.0), 0.0], "it": [Vector3(0.0, 0.0, -3.0), PI, 0], "path": [[6, 0.0, 4.6]],
		"inputs": [[24, "away"], [30, "move", 0.0, 1.0]]},
]

## stream.json: the ramp its player lies on: its top goes through RAMP_AT, rising toward -Z at RAMP rad.
const RAMP := 0.3
const RAMP_AT := Vector3(8.0, 0.0, 106.0)      # (a place of its own: the push runs' floors stay)
const STREAM_FPS := [30, 60, 90, 120]
const STREAM_S := 6.4

## wall_spot.json: how many places are asked, and the boxes round each stage's middle ([centre, size, yaw, layer]).
const WALL_CASES := 480
const WALL_AT := Vector3(0.0, 0.0, 300.0)
const WALL_STAGES := [
	[],
	[[Vector3(0.0, 1.5, 0.75), Vector3(8.0, 3.0, 0.4), 0.0, 1]],                   # a map wall behind, on the side of the one who put it down
	[[Vector3(0.0, 1.5, -0.8), Vector3(8.0, 3.0, 0.4), 0.0, 1]],                   # one ahead
	[[Vector3(0.0, 1.5, 0.7), Vector3(8.0, 3.0, 0.4), 0.0, 1], [Vector3(0.0, 1.5, -0.7), Vector3(8.0, 3.0, 0.4), 0.0, 1]],
	[[Vector3(0.0, 1.0, 0.8), Vector3(1.23, 2.0, 0.36), 0.0, 8]],                  # another shield wall behind
	[[Vector3(0.6, 1.5, 0.5), Vector3(0.4, 3.0, 0.4), 0.0, 1], [Vector3(0.0, 0.4, -0.5), Vector3(8.0, 0.8, 0.4), 0.0, 1]],    # a post off the middle, a low box: none of them in the ray's way
]

var smoother_gd
var arena_gd
var fighter_gd
var weapons_gd
var wall_gd
var remote_held                          # remote_fighter.gd with HELD_CLOCK
var _stage: Node3D
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_opponent: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
		quit(2)
		return
	_run()


## Why this run would touch a Godot user folder that is not its own ("" when it is its own): XDG_DATA_HOME must be
## set, must not be the machine's shared default, and must hold the user folder Godot uses.
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set (Godot would use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _fail(why: String) -> void:
	_failed = true
	printerr("make_opponent FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_opponent.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	smoother_gd = load("res://scripts/net_smoother.gd")
	arena_gd = load("res://scripts/arena.gd")
	fighter_gd = load("res://scripts/fighter.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	var held := GDScript.new()
	held.source_code = HELD_CLOCK
	if held.reload() != OK:
		_fail("remote_fighter.gd with a held clock did not compile")
	remote_held = held
	wall_gd = load("res://scripts/shield_wall.gd")
	for s: Variant in [smoother_gd, arena_gd, fighter_gd, weapons_gd, remote_held, wall_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	_stage = Node3D.new()
	_stage.name = "OpponentStage"
	root.add_child(_stage)
	DirAccess.make_dir_recursive_absolute(out)
	_write(out, "ahead.json", _ahead_file())
	_write(out, "push.json", await _push_file())
	_write(out, "stream.json", await _stream_file())
	_write(out, "wall_spot.json", await _wall_file())
	quit(1 if _failed else 0)


func _head(sources: Array) -> Dictionary:
	return {"main": MAIN, "godot": Engine.get_version_info().string, "seed": SEED,
		"space": "godot (right-handed, -Z forward, Y up, radians)", "sources": sources}


func _write(out: String, name: String, g: Dictionary) -> void:
	if _failed:
		return
	var f := FileAccess.open(out.path_join(name), FileAccess.WRITE)
	if f == null:
		_fail("cannot write %s: %s" % [name, error_string(FileAccess.get_open_error())])
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_opponent wrote ", name)


# ---------------------------------------------------------------- ahead.json

func _ahead_file() -> Dictionary:
	var g := _head(["scripts/net_smoother.gd", "scripts/arena.gd"])
	g["constants"] = {"AHEAD_MARGIN_MS": smoother_gd.AHEAD_MARGIN_MS, "AHEAD_MAX_MS": smoother_gd.AHEAD_MAX_MS,
		"AHEAD_SPEED": smoother_gd.AHEAD_SPEED, "AHEAD_TRIP_S": arena_gd.AHEAD_TRIP_S,
		"AHEAD_TRIP_MAX_S": arena_gd.AHEAD_TRIP_MAX_S}
	g["trip_note"] = "ahead_trip_for(peer_rtt, relay_rtt) (whole ms; 0 or less: not measured): [peer_rtt, relay_rtt, s]"
	var trips := []
	for peer: int in [-1, 0, 1, 2, 3, 17, 60, 299, 300, 600, 601, 999, 1999, 2000, 2001, 9000]:
		for relay: int in [-1, 0, 1, 90, 149, 150, 299, 300, 301, 750, 1000, 1001, 5000]:
			trips.append([peer, relay, _d(arena_gd.ahead_trip_for(peer, relay))])
	g["ahead_trip_for"] = trips
	g["program_note"] = "in order: [\"push\", x, y, z, sent_ms, now] a state; [\"ask\", now, trip_ms, size, sampled, ahead]: sample(now), then ahead(now, trip_ms): size() after both, sampled [x, y, z] or null, ahead [x, y, z (its newest state's place), vx, vy, vz (m/s), age (s)] or null before the first state"
	g["programs"] = _ahead_programs()
	return g


## Each program: states [sent_ms (-1: no clock), arrival (this phone's ms), place] in arrival order, asked every frame
## between two times with a trip.
func _ahead_programs() -> Dictionary:
	var rng := RandomNumberGenerator.new()
	rng.seed = SEED
	var progs := {}
	# a run at 4.6 m/s, 25 ms on the way
	progs["steady"] = _ask(_stream(500000.0, 1000.0, 20, func(_i: int) -> float: return 25.0,
		func(i: int) -> Vector3: return Vector3(0.23 * i, 0.0, 1.5 - 0.02 * i)), 990.0, 2100.0, 12.0, 60.0)
	# 5 to 180 ms on the way, never overtaking, a zigzag
	progs["late"] = _ask(_stream(77777.0, 2000.0, 24, func(_i: int) -> float: return rng.randf_range(5.0, 180.0),
		func(i: int) -> Vector3: return Vector3(3.0 - 0.2 * absf(float(i % 8) - 4.0), 0.25 * sin(i * 0.4), -0.11 * i)), 2000.0, 3500.0,
		150.0, 90.0)
	# bunched: three states at once every 150 ms
	progs["bunched"] = _ask(_stream(8000.0, 300.0, 24, func(i: int) -> float: return 20.0 + 50.0 * (2 - i % 3),
		func(i: int) -> Vector3: return Vector3(0.0, 0.0, -0.31 * i)), 300.0, 1700.0, 40.0, 120.0)
	# lost: states 5 to 7 and 12 to 19 never come (the last movement carried on, its age capped)
	var lost := []
	for s: Array in _stream(12000.0, 500.0, 26, func(_i: int) -> float: return 40.0,
			func(i: int) -> Vector3: return Vector3(0.2 * i, 0.0, 0.1 * i)):
		var i := int((float(s[0]) - 12000.0) / 50.0 + 0.5)
		if not (i >= 5 and i <= 7) and not (i >= 12 and i <= 19):
			lost.append(s)
	progs["lost"] = _ask(lost, 500.0, 2100.0, 700.0, 60.0)
	# doubled: every third state comes twice (the same clock: it starts over from it, no movement until the next)
	var doubled := []
	for s: Array in _stream(3000.0, 4000.0, 18, func(_i: int) -> float: return 15.0,
			func(i: int) -> Vector3: return Vector3(-0.15 * i, 0.0, 0.2 * i)):
		doubled.append(s)
		if int(float(s[0])) % 150 == 0:
			doubled.append([s[0], float(s[1]) + 4.0, s[2]])
	progs["doubled"] = _ask(doubled, 4000.0, 5000.0, 0.0, 60.0)
	# 20 m/s and up and down: held to AHEAD_SPEED on the flat, never up or down
	progs["fast"] = _ask(_stream(9000.0, 100.0, 10, func(_i: int) -> float: return 25.0,
		func(i: int) -> Vector3: return Vector3(1.0 * i, 0.7 * (i % 4), -0.4 * i)), 100.0, 800.0, 1000.0, 60.0)
	# an older build's states (no clock): their arrival counts, two in the same ms one apart (no movement from those)
	var old := []
	var at := 700.0
	for i in 16:
		at += [50.0, 0.0, 33.0, 71.0][i % 4]
		old.append([-1.0, at, Vector3(0.3 * i, 0.0, -0.2 * i)])
	progs["old"] = _ask(old, 690.0, 1500.0, 300.0, 60.0)
	# the sender's clock goes back 10 s in the middle: it starts over
	var back := _stream(50000.0, 600.0, 8, func(_i: int) -> float: return 30.0,
		func(i: int) -> Vector3: return Vector3(0.2 * i, 0.0, 0.0))
	back.append_array(_stream(40000.0, 1000.0, 8, func(_i: int) -> float: return 30.0,
		func(i: int) -> Vector3: return Vector3(2.0, 0.0, 0.2 * i)))
	progs["back"] = _ask(back, 600.0, 1500.0, 80.0, 60.0)
	# one state alone, asked for 3 s (its age grows to AHEAD_MAX_MS), and once before it came (its age held at 0)
	var one := _ask([[5000.0, 200.0, Vector3(1.25, 0.5, -3.0)]], 190.0, 3200.0, 5000.0, 7.0)
	var sm: Variant = smoother_gd.new()
	sm.push(Vector3(1.25, 0.5, -3.0), 0.0, 0.0, 5000.0, 200.0, 0.0)
	one.append(["push", _d(1.25), _d(0.5), _d(-3.0), _d(5000.0), _d(200.0)])
	one.append(_asked(sm, -900.0, 0.0))
	progs["one"] = one
	return progs


## `n` states 50 ms apart on the sender's clock from `sent0`, each sent at this phone's `arrive0` + 50 ms each and
## `delay.call(i)` ms on the way (never before the one before), placed at `place.call(i)`.
func _stream(sent0: float, arrive0: float, n: int, delay: Callable, place: Callable) -> Array:
	var out := []
	var last := -INF
	for i in n:
		last = maxf(arrive0 + 50.0 * i + float(delay.call(i)), last)
		out.append([sent0 + 50.0 * i, last, place.call(i) as Vector3])
	return out


## The states pushed as they arrive between frames `fps` a second from `from` to `to`, each asking sample and ahead.
func _ask(states: Array, from: float, to: float, trip_ms: float, fps: float) -> Array:
	var sm: Variant = smoother_gd.new()
	var ops := []
	var at := 0
	var k := 0
	while true:
		var now := from + 1000.0 / fps * k
		if now > to:
			return ops
		k += 1
		while at < states.size() and float(states[at][1]) <= now:
			var s: Array = states[at]
			var pos: Vector3 = s[2]
			sm.push(pos, 0.0, 0.0, float(s[0]), float(s[1]), 0.0)
			ops.append(["push", _d(pos.x), _d(pos.y), _d(pos.z), _d(float(s[0])), _d(float(s[1]))])
			at += 1
		ops.append(_asked(sm, now, trip_ms))
	return ops


func _asked(sm: Variant, now: float, trip_ms: float) -> Array:
	var d: Dictionary = sm.sample(now)
	var a: Dictionary = sm.ahead(now, trip_ms)
	var drawn: Variant = null
	if not d.is_empty():
		drawn = _v3(d.pos)
	var ahead: Variant = null
	if not a.is_empty():
		ahead = _v3(a.pos) + _v3(a.vel) + [_d(float(a.age))]
	return ["ask", _d(now), _d(trip_ms), sm.size(), drawn, ahead]


# ---------------------------------------------------------------- push.json

const PUSH_COLUMNS := ["x", "y", "z", "vx", "vy", "vz", "floor", "stance", "prone_yaw"]


func _push_file() -> Dictionary:
	var g := _head(["scripts/remote_fighter.gd", "scripts/fighter.gd", "scripts/net_smoother.gd"])
	g["constants"] = {"LAYER_PUPPET": fighter_gd.LAYER_PUPPET, "STANDOFF_REST": fighter_gd.STANDOFF_REST,
		"STANDOFF_MIN": fighter_gd.STANDOFF_MIN, "STANDOFF_HELD_S": fighter_gd.STANDOFF_HELD_S,
		"STANDOFF_WAIT_S": fighter_gd.STANDOFF_WAIT_S, "SOFT_PUSH": fighter_gd.SOFT_PUSH}
	g["note"] = "each run: its boxes [centre, size, yaw] on LAYER_WORLD (the first the floor, its top y = 0); me: the fighter run here (feet, aim_yaw), it: the other phone's (feet, aim_yaw, stance: what its states say from the start), trip: its trip_ms, settle: idle ticks before tick 0; clock: this phone's ms at tick 0 (whole ms, tick / 60 s on: Time.get_ticks_msec()); states: [tick, sent_ms, state (float32 bits)] delivered just before tick `tick` (at the clock of the tick before); inputs: [tick, kind, args...] just before the tick: move x y (move_dir), sprint, stance S (answers: [tick, true|false]), jump (want_jump), away (set_away(true, true)), it_dies (die(null)); order in a tick: me, then it"
	g["row_note"] = "first (after the settling) and rows[i] (after tick i), each one text: me x y z vx vy vz (float32 bits), on the floor, stance, prone_yaw (double bits) | it x y z, stance, alive, prone_yaw, tilt x z | ahead_motion: feet x y z, movement x y z, s (double bits), or - for none"
	var runs := []
	for r: Dictionary in PUSH:
		runs.append(await _push_run(r))
	g["runs"] = runs
	return g


func _push_run(r: Dictionary) -> Dictionary:
	var at: Vector3 = r.at
	var boxes := [[at + Vector3(0.0, -1.0, 0.0), Vector3(24.0, 2.0, 24.0), 0.0]]
	for b: Array in r.get("boxes", []):
		boxes.append([at + (b[0] as Vector3), b[1], b[2]])
	for b: Array in boxes:
		_box(b)
	var me: Variant = fighter_gd.new()
	me.name = "Me"
	_stage.add_child(me)
	me.global_position = at + (r.me[0] as Vector3)
	me.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	me.add_to_group("fighters")            # (player.gd and bot.gd join it in _ready)
	me.reset_for_round(at + (r.me[0] as Vector3), float(r.me[1]))
	var it: Variant = remote_held.new()
	it.name = "Bot"
	_stage.add_child(it)
	it.global_position = at + (r.it[0] as Vector3)
	it.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	it.trip_ms = float(r.trip)
	it.reset_for_round(at + (r.it[0] as Vector3), float(r.it[1]))
	it.clock = _clock_at(-1)
	if int(r.it[2]) != 0:
		it.set_stance(int(r.it[2]), true, true)
	if it.collision_layer != fighter_gd.LAYER_PUPPET or it.collision_mask != 0:
		_fail("run %s: the other phone's fighter is not on LAYER_PUPPET alone" % r.name)
	var settle := int(r.get("settle", SETTLE))
	for i in settle:
		await physics_frame
	await physics_frame
	var states := _push_states(r, at)
	var sent := []
	var first := _push_row(me, it)
	var rows := []
	var answers := []
	var ticks: int = r.ticks
	for t in ticks:
		if t > 0:
			await physics_frame             # tick t starts: the state is the end of tick t - 1
			rows.append(_push_row(me, it))
		for e: Array in states:
			if int(e[0]) == t:
				it.apply_state(e[2], int(e[1]))
				sent.append([t, int(e[1]), _floats(e[2])])
		for e: Array in r.inputs:
			if int(e[0]) != t:
				continue
			match String(e[1]):
				"move":
					me.move_dir = Vector2(float(e[2]), float(e[3]))
				"sprint":
					me.sprinting = true
				"stance":
					answers.append([t, me.set_stance(fighter_gd.Stance[String(e[2])])])
				"away":
					it.set_away(true, true)
				"it_dies":
					it.die(null)
				_:
					_fail("unknown input %s" % str(e))
		it.clock = _clock_at(t)
	await physics_frame
	rows.append(_push_row(me, it))
	for e: Array in r.get("expect", []):
		var parts := String(rows[int(e[0])]).split(" | ")
		var v := _column(parts, String(e[1]), String(e[2]), at)
		if v < float(e[3]) or v > float(e[4]):
			_fail("run %s: %s's %s after tick %d is %s, not in [%s, %s]" % [r.name, e[1], e[2], e[0], v, e[3], e[4]])
	print("make_opponent push %s: me %s it %s answers %s" % [r.name, str(me.global_position - at), str(it.global_position - at), str(answers)])
	var out := {"name": r.name}
	var box_rows := []
	for b: Array in boxes:
		box_rows.append(_v3(b[0]) + _v3(b[1]) + [_d(float(b[2]))])
	out["boxes"] = box_rows
	out["me"] = _v3(at + (r.me[0] as Vector3)) + [_d(float(r.me[1]))]
	out["it"] = _v3(at + (r.it[0] as Vector3)) + [_d(float(r.it[1])), int(r.it[2])]
	out["trip"] = _d(float(r.trip))
	out["settle"] = settle + 1              # (and the tick that ends in "first")
	out["clock"] = _d(_clock_at(0))
	out["inputs"] = r.inputs if not (r.inputs as Array).is_empty() else []
	out["states"] = sent
	out["answers"] = answers
	out["first"] = first
	out["rows"] = rows
	me.queue_free()
	it.queue_free()
	await physics_frame
	return out


## Time.get_ticks_msec() as tick t comes: whole ms.
static func _clock_at(t: int) -> float:
	return T0 + floorf(t * TICK_MS)


## The states the other phone sends (every 3rd tick from tick -30 on), each [tick it is here, sent_ms, state].
func _push_states(r: Dictionary, at: Vector3) -> Array:
	var out := []
	var pos: Vector3 = at + (r.it[0] as Vector3)
	var stance := int(r.it[2])
	var up := 0.0
	var high := 0.0
	var on_floor := true
	for t in range(-30, int(r.ticks)):
		var v := Vector2.ZERO
		for p: Array in r.get("path", []):
			if t >= int(p[0]):
				v = Vector2(float(p[1]), float(p[2]))
		for s: Array in r.get("stances", []):
			if t == int(s[0]):
				stance = int(s[1])
		if t in (r.get("jump", []) as Array):
			up = 7.6
			on_floor = false
		if not on_floor:
			high += up / 60.0
			up -= 22.0 / 60.0
			if high <= 0.0:
				high = 0.0
				on_floor = true
		pos += Vector3(v.x, 0.0, v.y) / 60.0
		if posmod(t, 3) == 0:
			var here := maxi(t + int(r.lag), 0)
			var flags := (8 if on_floor else 0) | 64
			out.append([here, S0 + t / 3 * 50.0, PackedFloat32Array([pos.x, pos.y + high, pos.z, float(r.it[1]), 0.0, float(stance),
				float(flags), 0.0, 200.0, 1.0])])
	return out


func _push_row(me: Variant, it: Variant) -> String:
	var g: Vector3 = me.global_position
	var v: Vector3 = me.velocity
	var row := " ".join([_f(g.x), _f(g.y), _f(g.z), _f(v.x), _f(v.y), _f(v.z), "1" if me.is_on_floor() else "0", str(int(me.stance)),
		_d(me.prone_yaw)])
	var p: Vector3 = it.global_position
	row += " | " + " ".join([_f(p.x), _f(p.y), _f(p.z), str(int(it.stance)), "1" if it.alive else "0", _d(it.prone_yaw),
		_f(it._prone_tilt.x), _f(it._prone_tilt.z)])
	return row + " | " + _ahead_text(it)


static func _ahead_text(it: Variant) -> String:
	var a: Array = it.ahead_motion()
	if a.is_empty():
		return "-"
	var q: Vector3 = a[0]
	var m: Vector3 = a[1]
	return " ".join([_f(q.x), _f(q.y), _f(q.z), _f(m.x), _f(m.y), _f(m.z), _d(float(a[2]))])


## A run's expectation read back from its row: a place relative to the run's spot.
func _column(parts: PackedStringArray, who: String, column: String, at: Vector3) -> float:
	var f := parts[0 if who == "me" else 1].split(" ")
	if column == "stance":
		return float(f[7 if who == "me" else 3])
	var i := PUSH_COLUMNS.find(column)
	var v := _from_f(f[i])
	return v - (at[i] if i < 3 else 0.0)


## A box collider on LAYER_WORLD: [centre, size, yaw about Y, then a turn about X (0 without it)].
func _box(b: Array, layer := 0) -> void:
	var body := StaticBody3D.new()
	body.collision_layer = layer if layer != 0 else int(fighter_gd.LAYER_WORLD)
	body.collision_mask = 0
	var cs := CollisionShape3D.new()
	var bs := BoxShape3D.new()
	bs.size = b[1]
	cs.shape = bs
	body.add_child(cs)
	var turned := Basis(Vector3.UP, float(b[2]))
	body.transform = Transform3D(turned * Basis(Vector3.RIGHT, float(b[3])) if b.size() > 3 else turned, b[0])
	_stage.add_child(body)


# ---------------------------------------------------------------- stream.json

func _stream_file() -> Dictionary:
	var g := _head(["scripts/remote_fighter.gd", "scripts/net_smoother.gd", "scripts/fighter.gd", "scripts/character_model.gd"])
	g["constants"] = {"SHOT_FACE_S": _d(remote_held.SHOT_FACE_S), "STATE_SIZE": remote_held.STATE_SIZE}
	var floor_box := [Vector3(0.0, -1.0, 100.0), Vector3(12.0, 2.0, 24.0), 0.0]
	var n := Vector3(0.0, cos(RAMP), sin(RAMP))
	var ramp_box := [RAMP_AT - n * 0.5, Vector3(4.0, 1.0, 12.0), 0.0, RAMP]
	_box(floor_box)
	_box(ramp_box)
	await physics_frame
	await physics_frame
	var sent := _stream_states()
	var came := _stream_arrivals(sent)
	var shots := _stream_shots(sent)
	g["note"] = "floor and ramp: boxes on LAYER_WORLD [centre, size, turn about +Y, then about +X]; start: feet and aim_yaw (reset_for_round), trip: trip_ms; states: [here_ms, sent_ms, state (float32 bits)] and shots: [here_ms, origin and dir (float32 bits)] (remote_shot) in the order they are read; fps: a pass each. Frame k of a pass at f frames a second: this phone's clock is floor(clock + k * 1000 / f) ms (Time.get_ticks_msec()); first the physics ticks due (floor(k * 60 / f + 1e-9) + 1 since the start, 1/60 s each), then the states and shots that are here by then, then _process(1 / f)"
	g["row_note"] = "after frame k, one text (= when it is the row before's again): ticks so far, stance, sprinting, ads, on the floor, healing, current | feet x y z velocity x y z | aim_yaw aim_pitch body_turn prone_yaw | lean x z, drawn lean x z | ahead_motion movement x z, for s, or - for none (each a float32's bits); at 60 also: | model: sprint, aiming, _speed, _loco x y, _crouch_amt, _prone_amt, _air, _heal_amt, aim pitch, twist, aim direction x y z"
	g["floor"] = _v3(floor_box[0]) + _v3(floor_box[1])
	g["ramp"] = _v3(ramp_box[0]) + _v3(ramp_box[1]) + [_d(RAMP)]
	g["start"] = _v3(sent[0][1]) + [_d(float(sent[0][2]))]
	g["trip"] = _d(11.0)
	g["clock"] = _d(T0)
	g["states"] = came
	g["shots"] = shots
	var passes := []
	for f: int in STREAM_FPS:
		passes.append(_stream_pass(f, sent, came, shots))
	g["fps"] = passes
	return g


## Where the player is and what it does `t` s in: [feet, aim_yaw, aim_pitch, body_turn, stance, flags, weapon, hp].
func _stream_at(t: float) -> Array:
	var yaw := 0.3 + 0.0 * t
	var pitch := -0.05
	var turn := 0.0
	var stance := 0
	var flags := 0
	var weapon := 0
	var hp := 200.0
	var up := 0.0
	var feet := Vector3(0.0, 0.0, 105.0)
	# the ways it goes, each [from s, to s, m/s x, m/s z]
	for w: Array in [[0.4, 1.1, 1.2, -4.4], [1.1, 1.6, -3.0, -4.6], [1.6, 2.3, -1.0, -4.3], [2.3, 2.8, 1.8, 0.4],
			[2.8, 3.2, 0.9, 1.3], [3.2, 3.9, 0.6, 4.5]]:
		var d := clampf(t, float(w[0]), float(w[1])) - float(w[0])
		feet += Vector3(float(w[2]), 0.0, float(w[3])) * d
	if t >= 0.4 and t < 1.1:
		turn = 0.6
	elif t >= 1.1 and t < 1.6:
		flags |= 1
		yaw += (t - 1.1) * 1.8
	elif t >= 1.6 and t < 2.3:
		yaw += 0.9
		turn = -0.4
		up = maxf(7.6 * (t - 1.6) - 11.0 * (t - 1.6) * (t - 1.6), 0.0)
	elif t >= 2.3 and t < 2.8:
		yaw = wrapf(2.7 + (t - 2.3) * 2.0, -PI, PI)      # (through PI)
		pitch = -0.2 - (t - 2.3) * 0.5
		flags |= 2
	elif t >= 2.8 and t < 3.2:
		yaw = -2.5
		pitch = 0.3
		stance = 1
	elif t >= 3.2 and t < 3.9:
		yaw = -2.2
		turn = -0.9
	elif t >= 3.9 and t < 4.4:
		yaw = -2.2 + (t - 3.9)
		weapon = 2 if t < 4.1 else (1 if t < 4.3 else 0)
		flags |= 4 if t >= 4.0 else 0
		hp = 120.0 + clampf(t - 4.1, 0.0, 0.3) * 100.0
	elif t >= 4.4 and t < 6.0:
		# on the ramp: lying till 5.5, crawling up and turning; then crouched, then standing, walking up
		var on := RAMP_AT + Vector3(-0.5, 0.0, 1.0)
		var way := minf(t - 4.4, 1.1) * 0.7 + maxf(t - 5.5, 0.0) * 1.6
		on.z -= way * cos(RAMP)
		on.y = (RAMP_AT.z - on.z) * tan(RAMP)
		feet = on
		yaw = clampf(t - 4.6, 0.0, 0.7) * 1.7
		turn = clampf(t - 4.7, 0.0, 0.5) * -1.0
		stance = 2 if t < 5.5 else (1 if t < 5.75 else 0)
		hp = 150.0
	else:
		if t >= 6.0:
			feet = Vector3(2.0, 0.0, 98.0)
			yaw = 1.0
			hp = 150.0
	feet.y += up
	if up <= 0.0:
		flags |= 8
	return [feet, yaw, pitch, turn, stance, flags, weapon, hp]


## Every state it sends (20 a second): [s, feet, aim_yaw, state].
func _stream_states() -> Array:
	var out := []
	for k in int(STREAM_S * 20.0) + 1:
		var t := k * 0.05
		var a := _stream_at(t)
		var at: Vector3 = a[0]
		var flags: int = int(a[5]) | int(remote_held.facing_bits(float(a[3])))
		out.append([t, at, float(a[1]), PackedFloat32Array([at.x, at.y, at.z, float(a[1]), float(a[2]), float(a[4]), float(flags),
			float(a[6]), float(a[7]), 1.0])])
	return out


## The states as this phone reads them, [here_ms, sent_ms, state bits], in that order: a trip of 22 ms; from the 14th on
## up to 70 ms more, each its own; 34 to 36 lost; 42 to 53 come three at a time; 60 comes twice; 66 to 73 lost; 80 to 84
## held up to 250 ms, all at once.
func _stream_arrivals(sent: Array) -> Array:
	var out := []
	for k in sent.size():
		if (k >= 34 and k <= 36) or (k >= 66 and k <= 73):
			continue
		var sent_ms := 50 * k
		var here := sent_ms + 22
		if k >= 14 and k <= 30:
			here += (k * 37 + 11) % 71
		elif k >= 42 and k <= 53:
			here += 50 * (2 - (k - 42) % 3)
		elif k >= 80 and k <= 84:
			here = 50 * 84 + 22 + 50
		out.append([int(T0) + here, int(S0) + sent_ms, _floats(sent[k][3])])
		if k == 60:
			out.append([int(T0) + here + 17, int(S0) + sent_ms, _floats(sent[k][3])])
	var order := range(out.size())
	order.sort_custom(func(a: int, b: int) -> bool: return out[a][0] < out[b][0] or (out[a][0] == out[b][0] and a < b))
	var sorted := []
	for i: int in order:
		sorted.append(out[i])
	return sorted


## Its shots, [here_ms, origin and direction bits]: turned in its run, in its sprint, crouched, a punch, lying (twice).
func _stream_shots(_sent: Array) -> Array:
	var out := []
	for t: float in [0.853, 1.35, 3.01, 4.2, 4.93, 5.27]:
		var a := _stream_at(t)
		var at: Vector3 = a[0]
		var stance := int(a[4])
		var from := at + Vector3.UP * (1.5 if stance == 0 else (1.05 if stance == 1 else 0.35))
		var dir := -(Basis(Vector3.UP, float(a[1])) * Basis(Vector3.RIGHT, float(a[2]))).z
		out.append([int(T0 + t * 1000.0) + 22, _floats(PackedFloat32Array([from.x, from.y, from.z, dir.x, dir.y, dir.z]))])
	return out


func _stream_pass(f: int, sent: Array, came: Array, shots: Array) -> Dictionary:
	var it: Variant = remote_held.new()
	it.name = "Bot"
	_stage.add_child(it)
	it.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	it.trip_ms = 11.0
	it.clock = T0
	it.reset_for_round(sent[0][1], float(sent[0][2]))
	it.set_physics_process(false)
	it.set_process(false)
	var rows := []
	var ticks := 0
	var next := 0
	var next_shot := 0
	var last := ""
	var frames := int(STREAM_S * f)
	var seen := {}
	for k in frames:
		it.clock = floorf(T0 + k * 1000.0 / f)
		var due := int(floorf(k * 60.0 / f + 1e-9)) + 1
		while ticks < due:
			it._physics_process(1.0 / 60.0)
			ticks += 1
		while next < came.size() and float(came[next][0]) <= it.clock:
			var s := PackedFloat32Array()
			for h: String in String(came[next][2]).split(" "):
				s.append(_from_f(h))
			it.apply_state(s, int(came[next][1]))
			next += 1
		while next_shot < shots.size() and float(shots[next_shot][0]) <= it.clock:
			var h := String(shots[next_shot][1]).split(" ")
			it.remote_shot(Vector3(_from_f(h[0]), _from_f(h[1]), _from_f(h[2])), Vector3(_from_f(h[3]), _from_f(h[4]), _from_f(h[5])))
			next_shot += 1
		it._process(1.0 / f)
		var row := _stream_row(it, ticks, f == 60)
		rows.append("=" if row == last else row)
		last = row
		seen[int(it.stance)] = true
		if it._prone_tilt.length() > 0.2:
			seen["lean"] = true
		if it.global_position.y > 0.6 and it.global_position.x < 4.0:
			seen["air"] = true
	if seen.size() != 5:
		_fail("stream at %d frames a second: not every stance, lean and jump was seen: %s" % [f, str(seen)])
	print("make_opponent stream at %d: %d frames, %d ticks, ends at %s" % [f, frames, ticks, str(it.global_position)])
	it.queue_free()
	return {"fps": f, "rows": rows}


func _stream_row(it: Variant, ticks: int, with_model: bool) -> String:
	var p: Vector3 = it.global_position
	var v: Vector3 = it.velocity
	var row := "%d %d %d %d %d %d %d" % [ticks, int(it.stance), int(it.sprinting), int(it.ads), int(it._net_floor), int(it._net_heal), it.current]
	row += " | " + " ".join([_f(p.x), _f(p.y), _f(p.z), _f(v.x), _f(v.y), _f(v.z)])
	row += " | " + " ".join([_f(it.aim_yaw), _f(it.aim_pitch), _f(it.body_turn), _f(it.prone_yaw)])
	row += " | " + " ".join([_f(it._prone_tilt.x), _f(it._prone_tilt.z), _f(it._tilt_drawn.x), _f(it._tilt_drawn.y)])
	var a: Array = it.ahead_motion()
	row += " | " + ("-" if a.is_empty() else " ".join([_f((a[1] as Vector3).x), _f((a[1] as Vector3).z), _f(float(a[2]))]))
	if with_model:
		var m: Variant = it.model
		row += " | %d %d " % [int(m.sprint), int(m.aiming)]
		row += " ".join([_f(m._speed), _f(m._loco.x), _f(m._loco.y), _f(m._crouch_amt), _f(m._prone_amt), _f(m._air), _f(m._heal_amt),
			_f(m.aim_mod.pitch), _f(m.aim_mod.twist), _f(m._aim_dir.x), _f(m._aim_dir.y), _f(m._aim_dir.z)])
	return row


# ---------------------------------------------------------------- wall_spot.json

func _wall_file() -> Dictionary:
	var g := _head(["scripts/shield_wall.gd", "scripts/arena.gd", "scripts/fighter.gd"])
	g["constants"] = {"SHIFT_MAX": _d(wall_gd.SHIFT_MAX), "BEND": _d(wall_gd.BEND), "THICK": _d(wall_gd.THICK), "SIZE": _v3(wall_gd.SIZE),
		"LAYER_WORLD": fighter_gd.LAYER_WORLD, "LAYER_SHIELD": fighter_gd.LAYER_SHIELD}
	g["note"] = "stages: each one's boxes [centre, size, turn about +Y, collision layer], stage k's middle at k * 40 m along +X from WALL_AT"
	g["case_note"] = "stage | the wall as the other phone sent it: x y z (float32 bits) yaw (float64 bits) | the fighters: each 'stance alive puppet x y z (feet) prone_yaw (float64) lean_x lean_z' (puppet: the other phone's, _placed_by_net), ';' between | where it stands here: x y z, or none"
	var stages := []
	for k in WALL_STAGES.size():
		var boxes := []
		for b: Array in WALL_STAGES[k]:
			var c: Vector3 = _wall_stage(k) + (b[0] as Vector3)
			_box([c, b[1], b[2]], int(b[3]))
			boxes.append(_v3(c) + _v3(b[1]) + [_d(float(b[2])), int(b[3])])
		stages.append(boxes)
	g["stages"] = stages
	await physics_frame
	await physics_frame
	var pool := []
	for k in 5:
		var f: Variant = remote_held.new() if k >= 3 else fighter_gd.new()
		f.name = "Wall%d" % k
		_stage.add_child(f)
		f.setup_fighter("default", weapons_gd.DEFAULT_PICK)
		f.set_physics_process(false)
		f.set_process(false)
		pool.append(f)
	var rng := RandomNumberGenerator.new()
	rng.seed = SEED
	var space := _stage.get_world_3d().direct_space_state
	var cases := []
	var seen := {"as sent": 0, "as sent in a puppet": 0, "back": 0, "ahead": 0, "none": 0, "a wall in the way": 0}
	for i in WALL_CASES:
		var stage := 0 if rng.randf() < 0.45 else rng.randi_range(1, WALL_STAGES.size() - 1)
		var yaw := rng.randf_range(-PI, PI) if stage == 0 else rng.randf_range(-0.25, 0.25)
		var pos: Vector3 = _wall_stage(stage) + Vector3(rng.randf_range(-0.15, 0.15), rng.randf_range(-0.05, 0.3) if rng.randf() < 0.3 else 0.0, rng.randf_range(-0.15, 0.15))
		var fwd := Vector3(-sin(yaw), 0, -cos(yaw))
		var right := Vector3(-fwd.z, 0.0, fwd.x)
		var around := []
		var told := []
		for k in rng.randi_range(1, 4):
			var at_puppet := rng.randf() < 0.4
			var f: Variant = null
			for c: Variant in pool:
				if not c in around and (c._placed_by_net()) == at_puppet:
					f = c
					break
			if f == null:
				continue
			var close := rng.randf() < 0.7
			var at: Vector3 = pos + fwd * rng.randf_range(-0.6 if close else -1.7, 0.6 if close else 1.7) + right * rng.randf_range(-2.3, 2.3)
			at.y = pos.y + (rng.randf_range(-2.0, 2.6) if rng.randf() < 0.2 else 0.0)
			f.global_position = at
			f.stance = [0, 0, 0, 1, 1, 2, 2, 2][rng.randi_range(0, 7)]
			f.alive = rng.randf() > 0.08
			f.prone_yaw = rng.randf_range(-PI, PI)
			f._prone_tilt = Vector3(rng.randf_range(-0.4, 0.4), 0.0, rng.randf_range(-0.4, 0.4)) if rng.randf() < 0.3 else Vector3.ZERO
			around.append(f)
			var p: Vector3 = f.global_position
			told.append("%d %d %d %s %s %s %s" % [int(f.stance), int(f.alive), int(f._placed_by_net()), " ".join([_f(p.x), _f(p.y), _f(p.z)]),
				_d(f.prone_yaw), _f(f._prone_tilt.x), _f(f._prone_tilt.z)])
		var spot: Vector3 = wall_gd.clear_spot(pos, fwd, around, space)
		var open: Vector3 = wall_gd.clear_spot(pos, fwd, around, null)
		if not spot.is_finite():
			seen["none"] += 1
		elif spot == pos:
			seen["as sent"] += 1
			for f: Variant in around:
				if f.alive and f._placed_by_net() and absf(f.global_position.y - pos.y) < 0.1 \
						and absf((f.global_position - pos).dot(fwd)) < 0.3 and absf((f.global_position - pos).dot(right)) < 0.6:
					seen["as sent in a puppet"] += 1
		elif (spot - pos).dot(fwd) < 0.0:
			seen["back"] += 1
		else:
			seen["ahead"] += 1
		if open != spot:
			seen["a wall in the way"] += 1
		cases.append("%d | %s %s | %s | %s" % [stage, " ".join([_f(pos.x), _f(pos.y), _f(pos.z)]), _d(yaw), "; ".join(PackedStringArray(told)),
			" ".join([_f(spot.x), _f(spot.y), _f(spot.z)]) if spot.is_finite() else "none"])
	print("make_opponent walls: ", seen)
	for k: String in seen:
		if int(seen[k]) < 5:
			_fail("wall_spot: only %d cases of '%s'" % [int(seen[k]), k])
	for f: Variant in pool:
		f.queue_free()
	g["cases"] = cases
	return g


func _wall_stage(k: int) -> Vector3:
	return WALL_AT + Vector3(40.0 * k, 0.0, 0.0)


# ---------------------------------------------------------------- the file's form

## A float32's bits as 8 hex digits (a Vector3's part, a state's number).
static func _f(x: float) -> String:
	var b := PackedByteArray()
	b.resize(4)
	b.encode_float(0, x)
	return "%02x%02x%02x%02x" % [b[3], b[2], b[1], b[0]]


static func _from_f(s: String) -> float:
	var b := PackedByteArray()
	b.resize(4)
	b.encode_u32(0, s.hex_to_int())
	return b.decode_float(0)


static func _floats(a: PackedFloat32Array) -> String:
	var parts := PackedStringArray()
	for x: float in a:
		parts.append(_f(x))
	return " ".join(parts)


static func _v3(v: Vector3) -> Array:
	return [_d(v.x), _d(v.y), _d(v.z)]


## A double's 64 bits as 16 hex digits, most significant first, "_" in the middle (the tests' DuelGolden.D reads it back
## exactly).
static func _d(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	var s := ""
	for i in range(7, -1, -1):
		s += "%02x" % b[i]
		if i == 4:
			s += "_"
	return s


## JSON with full double precision (shortest round trip): a list of plain values on one line, and a list of lists one
## line per element when that element holds plain values and plain lists only (a row, an op), so a diff shows what
## changed (make_remote.gd _json).
static func _json(v: Variant, indent: String) -> String:
	var inner := indent + "\t"
	if v is Dictionary:
		var d: Dictionary = v
		if d.is_empty():
			return "{}"
		var parts := PackedStringArray()
		for k: Variant in d:
			parts.append(inner + JSON.stringify(str(k)) + ": " + _json(d[k], inner))
		return "{\n" + ",\n".join(parts) + "\n" + indent + "}"
	if v is Array:
		var a: Array = v
		var plain := true
		for e: Variant in a:
			if e is Dictionary or e is Array:
				plain = false
				break
		var parts := PackedStringArray()
		if plain:
			for e: Variant in a:
				parts.append(JSON.stringify(e, "", false, true))
			return "[" + ", ".join(parts) + "]"
		for e: Variant in a:
			if e is Array and not _deep(e):
				parts.append(inner + JSON.stringify(e, "", false, true))
			else:
				parts.append(inner + _json(e, inner))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return JSON.stringify(v, "", false, true)


## Whether an array holds a dictionary, or a list that holds a list or a dictionary.
static func _deep(a: Array) -> bool:
	for e: Variant in a:
		if e is Dictionary:
			return true
		if e is Array:
			for x: Variant in e:
				if x is Array or x is Dictionary:
					return true
	return false
