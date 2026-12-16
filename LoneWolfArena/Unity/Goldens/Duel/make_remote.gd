extends SceneTree
## unity/duelnet STEP 1: the goldens of the other phone's fighter in the LAN's 1 vs 1, made by the real Godot game on
## main (the worktree's own LoneWolfArena: remote_fighter.gd, net_smoother.gd and fighter.gd run as they are). One file,
## remote.json, read by the duelnet lane's Unity tests (Tests/Core.Rules/Net):
##   sources      the Godot files this golden runs (the caller's git names their last commits: MAIN is main's)
##   constants    remote_fighter.gd's STATE_SIZE, FACING_SENT, FACING_STEPS, SHOT_FACE_S, RESYNC_S, HELD_GRACE_MS and
##                net_smoother.gd's DELAY_MS, EXTRAP_MS, MAX_SAMPLES, RELAX, MAX_SPEED
##   facing_bits  RemoteFighter.facing_bits(turn) over turns round the circle (several times), the steps' edges and
##                the wrap: [turn, bits]
##   facing_from  RemoteFighter.facing_from(flags) over flags with and without FACING_SENT, every step's edge, the low
##                bits set, negative and large numbers: [flags, turn]
##   pack         RemoteFighter.pack(f, round) of a Player and a Bot on a floor, standing and in the air, in each stance,
##                sprinting, aiming, healing, knocked, reviving, with each weapon of the kit in hand and the player's body
##                turned off its aim: {in: what pack read, out: the state, each float32 as the double it is}
##   smoother     NetSmoother programs: states from a sender (its clock, the arrival on this phone's clock, the place,
##                yaw, pitch and body turn) pushed in arrival order between frames that sample it; every op as
##                ["push", x, y, z, yaw, pitch, sent_ms, now, turn] or ["sample", now, size, offset, pose or null]
##                (pose [x, y, z, yaw, pitch, turn]; size() and offset() after the sample)
## Godot space throughout: right-handed, -Z forward, Y up, radians; GDScript floats are doubles, a Vector3's parts and a
## PackedFloat32Array's float32 (as the doubles they are). Every number but a whole one (an int, a flag, a size) is
## written as its double's 64 bits, 16 hex digits ("3fd3333333333333": 0.3), so the tests read exactly what Godot had:
## a decimal read back by Godot's own JSON parser (and the port's GodotJson, its twin) may be a bit off in the last place.
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file. The game's scripts are
## loaded at run time (load()): a -s script is compiled before the autoloads exist, and the game's code names them.

const MAIN := "b2353d6"
const SOURCES := ["scripts/remote_fighter.gd", "scripts/net_smoother.gd", "scripts/fighter.gd"]
const SEED := 20261211
const FRAME_MS := 1000.0 / 60.0

var remote_gd
var smoother_gd
var player_gd
var bot_gd
var weapons_gd
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_remote: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_remote FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_remote.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	remote_gd = load("res://scripts/remote_fighter.gd")
	smoother_gd = load("res://scripts/net_smoother.gd")
	player_gd = load("res://scripts/player.gd")
	bot_gd = load("res://scripts/bot.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	for s: Variant in [remote_gd, smoother_gd, player_gd, bot_gd, weapons_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	var g := {"main": MAIN, "godot": Engine.get_version_info().string, "seed": SEED,
		"space": "godot (right-handed, -Z forward, Y up, radians)"}
	g["sources"] = SOURCES.duplicate()
	g["constants"] = {
		"STATE_SIZE": remote_gd.STATE_SIZE, "FACING_SENT": remote_gd.FACING_SENT, "FACING_STEPS": remote_gd.FACING_STEPS,
		"SHOT_FACE_S": remote_gd.SHOT_FACE_S, "RESYNC_S": remote_gd.RESYNC_S, "HELD_GRACE_MS": remote_gd.HELD_GRACE_MS,
		"DELAY_MS": smoother_gd.DELAY_MS, "EXTRAP_MS": smoother_gd.EXTRAP_MS, "MAX_SAMPLES": smoother_gd.MAX_SAMPLES,
		"RELAX": smoother_gd.RELAX, "MAX_SPEED": smoother_gd.MAX_SPEED,
	}
	g["facing_bits"] = _facing_bits()
	g["facing_from"] = _facing_from()
	g["pack"] = await _packs()
	g["smoother"] = _smoother_programs()
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("remote.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write remote.json: %s" % error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_remote wrote remote.json")
	quit(0)


func _facing_bits() -> Array:
	var turns := [0.0, -0.0, PI, -PI, PI * 0.5, -PI * 0.5, TAU, -TAU, 3.0 * PI, -3.0 * PI, 1e-9, -1e-9, 0.001, -0.001]
	var step: float = TAU / float(remote_gd.FACING_STEPS)
	for k in [1, 2, 511, 512, 513, 1023]:
		turns.append(step * k)
		turns.append(-step * k)
		turns.append(step * (k + 0.5))           # a step's edge (round half away from zero)
		turns.append(step * (k - 0.5))
		turns.append(-step * (k + 0.5))
	for i in 97:
		turns.append(-4.0 * PI + 8.0 * PI * i / 96.0)
	var rng := RandomNumberGenerator.new()
	rng.seed = SEED
	for i in 64:
		turns.append(rng.randf_range(-7.0, 7.0))
	var rows := []
	for t: float in turns:
		rows.append([_d(t), remote_gd.facing_bits(t)])
	return rows


func _facing_from() -> Array:
	var flags := [0, 1, 15, 63, 64, 65, 79, 127, 128, 192, 64 | 1, 64 | (1 << 7), 64 | (511 << 7), 64 | (512 << 7),
		64 | (513 << 7), 64 | (1023 << 7), 64 | (1024 << 7), 64 | (1025 << 7), 64 | 15 | (300 << 7), 15 | (300 << 7),
		-1, -64, -65, -129, -(64 | (5 << 7)), 1 << 30, (1 << 31) | 64, 1 << 40, (1 << 40) | 64 | (7 << 7)]
	for k in range(0, 1024, 37):
		flags.append(64 | (k << 7))
		flags.append(64 | 8 | 1 | (k << 7))
	var rows := []
	for fl: int in flags:
		rows.append([fl, _d(remote_gd.facing_from(fl))])
	return rows


## pack() of a Player (its facing sent) and a Bot standing on a floor, then in the air, in each stance and state.
func _packs() -> Array:
	var stage := Node3D.new()
	stage.name = "DuelStage"
	root.add_child(stage)
	var floor := StaticBody3D.new()
	floor.collision_layer = 1           # Fighter.LAYER_WORLD
	floor.collision_mask = 0
	var cs := CollisionShape3D.new()
	var box := BoxShape3D.new()
	box.size = Vector3(200.0, 2.0, 200.0)
	cs.shape = box
	floor.add_child(cs)
	stage.add_child(floor)
	floor.global_position = Vector3(0.0, -1.0, 0.0)
	var p: Variant = player_gd.new()
	p.name = "Player"
	stage.add_child(p)
	p.global_position = Vector3(1.25, 0.0, -3.5)
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	p.reset_for_round(Vector3(1.25, 0.0, -3.5), 0.3)
	var b: Variant = bot_gd.new()
	b.name = "Bot"
	stage.add_child(b)
	b.global_position = Vector3(-7.125, 0.0, 12.0625)
	b.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	b.reset_for_round(Vector3(-7.125, 0.0, 12.0625), -2.2)
	b.frozen = true
	for i in 6:
		await physics_frame
	p.set_process(false)
	p.set_physics_process(false)
	b.set_process(false)
	b.set_physics_process(false)
	var rows := []
	var turns := [0.0, 0.7, -1.3, PI, -PI + 0.002, 2.9]
	var k := 0
	for f: Variant in [p, b]:
		for st in [0, 1, 2]:
			for w in [0, 1, 2]:
				var turn: float = turns[k % turns.size()]
				k += 1
				f.stance = st
				f.current = w
				f.sprinting = (k % 2) == 0
				f.ads = (k % 3) == 0
				f.healing = (k % 4) == 1
				f.body_turn = turn
				f.aim_yaw = -3.0 + 0.37 * k
				f.aim_pitch = -0.9 + 0.11 * k
				f.hp = 200.0 - 13.37 * k
				rows.append(_pack_row(f, k))
		f.stance = 0
		f.current = 0
		f.sprinting = false
		f.ads = false
		f.healing = false
	# knocked (the knock HP is sent) and reviving (DUO / SQUAD only)
	b.knocked = true
	b.knock_hp = 37.25
	b.hp = 0.0
	rows.append(_pack_row(b, 2))
	b.knocked = false
	b.knock_hp = 0.0
	b.hp = 151.5
	b.reviving = p
	rows.append(_pack_row(b, 3))
	b.reviving = null
	p.knocked = true
	p.knock_hp = 99.999
	p.body_turn = -0.4
	rows.append(_pack_row(p, 4))
	p.knocked = false
	p.knock_hp = 0.0
	# in the air: one physics frame from 3 m up (is_on_floor() is the last move's)
	for f: Variant in [p, b]:
		f.global_position = f.global_position + Vector3(0.0, 3.0, 0.0)
		f.set_physics_process(true)
	await physics_frame
	await physics_frame
	for f: Variant in [p, b]:
		f.set_physics_process(false)
	p.body_turn = 1.1
	rows.append(_pack_row(p, 5))
	rows.append(_pack_row(b, 6))
	p.queue_free()
	b.queue_free()
	stage.queue_free()
	return rows


func _pack_row(f: Variant, round_index: int) -> Dictionary:
	var at: Vector3 = f.global_position
	var inp := {"pos": [_d(at.x), _d(at.y), _d(at.z)], "aim_yaw": _d(f.aim_yaw), "aim_pitch": _d(f.aim_pitch),
		"stance": int(f.stance), "sprinting": f.sprinting, "ads": f.ads, "healing": f.healing, "on_floor": f.is_on_floor(),
		"knocked": f.knocked, "knock_hp": _d(f.knock_hp), "reviving": f.reviving != null, "is_player": f.is_player,
		"body_turn": _d(f.body_turn), "current": f.current, "hp": _d(f.hp), "round": round_index}
	var s: PackedFloat32Array = remote_gd.pack(f, round_index)
	var o := []
	for v: float in s:
		o.append(_d(v))
	return {"in": inp, "out": o}


# ---------------------------------------------------------------- the smoother

## The programs: each a list of states [sent_ms (-1: none), arrival ms (this phone), pos, yaw, pitch, turn] and the
## frames (this phone's ms) that sample it, run in time order (a state that has arrived by a frame is pushed first).
func _smoother_programs() -> Dictionary:
	var rng := RandomNumberGenerator.new()
	rng.seed = SEED + 1
	var progs := {}
	# steady: every 50 ms, 30 ms on the way, running along x at 4 m/s and turning
	progs["steady"] = _run_program(_states(500000.0, 1000.0, 32, func(i: int) -> float: return 30.0,
		func(i: int) -> Vector3: return Vector3(0.2 * i, 0.0, 1.5), 0.05, 0.0), _frames(1000.0, 1800.0))
	# jitter: 20 to 110 ms on the way, never overtaking (a link keeps its order)
	progs["jitter"] = _run_program(_states(77777.0, 2000.0, 40, func(i: int) -> float: return 20.0 + rng.randf_range(0.0, 90.0),
		func(i: int) -> Vector3: return Vector3(3.0 - 0.17 * i, 0.25 * sin(i * 0.4), -0.11 * i), 0.07, -0.02),
		_frames(2000.0, 4300.0))
	# gap: 12 states, then 700 ms of nothing (the carry-on, capped), a jump in the air before it, then states again
	var gap := _states(12000.0, 500.0, 12, func(i: int) -> float: return 40.0,
		func(i: int) -> Vector3: return Vector3(0.23 * i, 0.4 * i if i >= 9 else 0.0, 0.0), 0.0, 0.0)
	gap.append_array(_states(12000.0 + 50.0 * 26, 500.0 + 50.0 * 26, 8, func(i: int) -> float: return 40.0,
		func(i: int) -> Vector3: return Vector3(6.0 + 0.2 * i, 0.0, 0.5), 0.0, 0.0))
	progs["gap"] = _run_program(gap, _frames(500.0, 2200.0))
	# fast: a sender that moves 2 m a state (40 m/s): the carry-on is capped at MAX_SPEED
	progs["fast"] = _run_program(_states(9000.0, 100.0, 8, func(i: int) -> float: return 25.0,
		func(i: int) -> Vector3: return Vector3(2.0 * i, 0.0, -1.0 * i), 0.0, 0.0), _frames(100.0, 900.0))
	# fall: going down fast, then nothing: never drawn below the lower of the last two heights
	progs["fall"] = _run_program(_states(3000.0, 4000.0, 10, func(i: int) -> float: return 35.0,
		func(i: int) -> Vector3: return Vector3(0.1 * i, 8.0 - 0.6 * i, 0.0), 0.0, 0.0), _frames(4000.0, 4900.0))
	# old: an older build's states (no clock): their arrival counts, two in the same ms one apart
	var old := []
	var at := 700.0
	for i in 20:
		at += [50.0, 0.0, 33.0, 71.0][i % 4]
		old.append([-1.0, at, Vector3(0.3 * i, 0.0, -0.2 * i), 0.1 * i, 0.01 * i, 0.0])
	progs["old"] = _run_program(old, _frames(700.0, 1900.0))
	# back: the sender's clock goes back 10 s in the middle (never on an honest phone): it starts over
	var back := _states(50000.0, 600.0, 10, func(i: int) -> float: return 30.0,
		func(i: int) -> Vector3: return Vector3(0.2 * i, 0.0, 0.0), 0.02, 0.0)
	back.append_array(_states(40000.0, 600.0 + 50.0 * 10, 10, func(i: int) -> float: return 30.0,
		func(i: int) -> Vector3: return Vector3(2.0 + 0.2 * i, 0.0, 0.0), 0.02, 0.0))
	progs["back"] = _run_program(back, _frames(600.0, 1800.0))
	# trim: 40 states arrive before the first frame (24 kept)
	var trim := _states(1000.0, 0.0, 40, func(i: int) -> float: return 2000.0 - 50.0 * i,
		func(i: int) -> Vector3: return Vector3(0.1 * i, 0.0, 0.0), 0.01, 0.0)
	progs["trim"] = _run_program(trim, _frames(2000.0, 2500.0))
	# wrap: the yaw and the body's turn cross +-PI
	var wrap := []
	for i in 24:
		wrap.append([100.0 + 50.0 * i, 3100.0 + 50.0 * i, Vector3(0.0, 0.0, 0.05 * i), wrapf(2.9 + 0.13 * i, -PI, PI),
			clampf(-1.6 + 0.15 * i, -1.5, 1.5), wrapf(-2.8 - 0.2 * i, -PI, PI)])
	progs["wrap"] = _run_program(wrap, _frames(3100.0, 4400.0))
	# slower: the route gets slower and slower (the offset follows at RELAX ms a ms), then quick again
	progs["slower"] = _run_program(_states(250000.0, 10000.0, 60, func(i: int) -> float: return 20.0 + (4.0 * i if i < 45 else 0.0),
		func(i: int) -> Vector3: return Vector3(0.0, 0.0, 0.15 * i), 0.0, 0.0), _frames(10000.0, 13500.0))
	return progs


## `n` states 50 ms apart on the sender's clock from `sent0`, sent at this phone's `arrive0` + 50 ms each plus
## `delay.call(i)` on the way (never before the one before), placed at `place.call(i)`, the yaw and the turn going
## round by `yaw_step` and `turn_step` a state.
func _states(sent0: float, arrive0: float, n: int, delay: Callable, place: Callable, yaw_step: float, turn_step: float) -> Array:
	var out := []
	var last := -INF
	for i in n:
		var arrive := maxf(arrive0 + 50.0 * i + float(delay.call(i)), last)
		last = arrive
		out.append([sent0 + 50.0 * i, arrive, place.call(i) as Vector3, wrapf(0.4 + yaw_step * i, -PI, PI),
			clampf(-0.2 + 0.013 * i, -1.5, 1.5), wrapf(turn_step * i, -PI, PI)])
	return out


## The frames' times (ms, this phone's clock) from `from` to `to`, a 60th of a second apart.
func _frames(from: float, to: float) -> Array:
	var out := []
	var t := from
	while t <= to:
		out.append(t)
		t += FRAME_MS
	return out


func _run_program(states: Array, frames: Array) -> Array:
	var sm: Variant = smoother_gd.new()
	var ops := []
	var at := 0
	for now: float in frames:
		while at < states.size() and float(states[at][1]) <= now:
			var s: Array = states[at]
			var pos: Vector3 = s[2]
			sm.push(pos, float(s[3]), float(s[4]), float(s[0]), float(s[1]), float(s[5]))
			ops.append(["push", _d(pos.x), _d(pos.y), _d(pos.z), _d(float(s[3])), _d(float(s[4])), _d(float(s[0])),
				_d(float(s[1])), _d(float(s[5]))])
			at += 1
		var d: Dictionary = sm.sample(now)
		var pose: Variant = null
		if not d.is_empty():
			var q: Vector3 = d.pos
			pose = [_d(q.x), _d(q.y), _d(q.z), _d(float(d.yaw)), _d(float(d.pitch)), _d(float(d.turn))]
		ops.append(["sample", _d(now), sm.size(), _d(sm.offset()), pose])
	return ops


## A double's 64 bits as 16 hex digits, most significant first (the tests' DuelGolden.D reads it back exactly).
static func _d(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	var s := ""
	for i in range(7, -1, -1):
		s += "%02x" % b[i]
	return s


## JSON with full double precision (shortest round trip): a list of plain values on one line, and a list of lists one
## line per element when that element holds plain values and plain lists only (a row, an op), so a diff shows what
## changed (make_combat.gd _json).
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
