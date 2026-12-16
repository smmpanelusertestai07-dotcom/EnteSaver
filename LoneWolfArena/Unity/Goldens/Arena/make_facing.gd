extends SceneTree
## unity/arena STEP 2a: the golden of where the player's drawn body faces (fighter.gd body_turn, player.gd's
## facing_mode(), run_turn(), face_aim() and _update_body_turn()), made by the real Godot game at the pin 19eeff1 (the
## worktree's own LoneWolfArena: player.gd and fighter.gd run as they are). One file, facing.json, read by the arena
## lane's Unity tests:
##   constants  player.gd's BODY_TURN_RATE, BODY_TURN_MAX, FACE_RUN_DELAY and MOVE_FACE_MIN.
##   blocks     a Player put down as arena.gd puts one (setup_fighter, reset_for_round) and then driven by hand, frame by
##              frame: each block's inputs, then its frames, each one facing_mode() as the frame finds it, then
##              _update_body_turn(delta) (player.gd _process's call), then aim_yaw, body_turn and drawn_yaw(). The
##              blocks stand still while the look turns the camera round (the hold, past half a turn and back), run to
##              the stick's sides (the turn's clamp and its snap, the stick straight down: atan2 of -0), keep the angle
##              to the camera while the look turns a running body, face the crosshair while aiming down the sight and
##              FACE_RUN_DELAY after it, stand within the stick's dead zone, take frames of 0.1 s, 0.5 s and 120 FPS, and
##              face_aim() at once.
## The player's own _process and _physics_process are off (set_process(false)): only the calls written here move it.
## Godot space throughout: right-handed, -Z forward, Y up, radians.
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file. The game's scripts are
## loaded at run time (load()): a -s script is compiled before the autoloads exist, and the game's code names them.

const PIN := "19eeff1"
const AT := Vector3(0.0, 0.0, 0.0)
const FRAME := 1.0 / 60.0
## The blocks: [frames, delta, inputs], the inputs applied before the block's first frame but "turn", which turns
## aim_yaw by its amount before each of the block's frames (a look drag going on). Inputs: ["reset", yaw]
## (reset_for_round(AT, yaw)), ["move", x, y] (move_dir), ["ads", 0 / 1] (ads), ["turn", d], ["face"] (face_aim()).
const BLOCKS := [
	[3, FRAME, [["reset", 0.3]]],
	[20, FRAME, [["turn", 0.05]]],
	[6, FRAME, [["turn", 0.9]]],
	[1, FRAME, [["turn", 4.0]]],
	[30, FRAME, [["move", 1.0, 0.0]]],
	[15, FRAME, [["turn", -0.04]]],
	[30, FRAME, [["move", 0.0, -1.0]]],
	[20, FRAME, [["move", -0.6, 0.5]]],
	[15, FRAME, [["ads", 1]]],
	[40, FRAME, [["ads", 0]]],
	[5, FRAME, [["move", 0.1, 0.05]]],
	[10, FRAME, [["move", 0.0, 0.0], ["turn", -0.07]]],
	[10, FRAME, [["ads", 1]]],
	[5, FRAME, [["ads", 0], ["turn", 0.03]]],
	[3, 0.1, [["move", 0.0, 1.0]]],
	[2, 0.5, [["move", 1.0, 0.0]]],
	[2, FRAME, [["face"]]],
	[4, 1.0 / 120.0, [["move", -1.0, 0.0]]],
	[2, FRAME, [["reset", -2.6]]],
]

var player_gd                           # the game's scripts (untyped: their constants are read by name)
var weapons_gd
var fighter_gd
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_facing: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_facing FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_facing.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	player_gd = load("res://scripts/player.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	fighter_gd = load("res://scripts/fighter.gd")
	for s: Variant in [player_gd, weapons_gd, fighter_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	var g := {"pin": PIN, "godot": Engine.get_version_info().string, "space": "godot (right-handed, -Z forward, Y up, radians)"}
	g["constants"] = {"BODY_TURN_RATE": player_gd.BODY_TURN_RATE, "BODY_TURN_MAX": player_gd.BODY_TURN_MAX,
		"FACE_RUN_DELAY": player_gd.FACE_RUN_DELAY, "MOVE_FACE_MIN": player_gd.MOVE_FACE_MIN}
	var stage := Node3D.new()
	stage.name = "FacingStage"
	root.add_child(stage)
	var floor := StaticBody3D.new()
	floor.collision_layer = fighter_gd.LAYER_WORLD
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
	p.global_position = AT
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	await physics_frame
	await physics_frame
	p.set_process(false)
	p.set_physics_process(false)
	g["blocks"] = _blocks(p)
	g["row_columns"] = ["mode", "aim_yaw", "body_turn", "drawn_yaw"]
	g["note"] = "each block: its inputs, then its frames; a frame's row is facing_mode() before _update_body_turn(delta), then aim_yaw, body_turn and drawn_yaw() after it (GDScript floats: doubles); a \"turn\" input turns aim_yaw before each of the block's frames, the others are applied once before its first"
	p.queue_free()
	stage.queue_free()
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("facing.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write facing.json: %s" % error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_facing wrote facing.json")
	quit(0)


func _blocks(p: Variant) -> Array:
	var out := []
	var modes := {}
	for b: Array in BLOCKS:
		var frames := int(b[0])
		var delta := float(b[1])
		var turn := 0.0
		for e: Array in b[2]:
			match String(e[0]):
				"reset":
					p.reset_for_round(AT, float(e[1]))
				"move":
					p.move_dir = Vector2(float(e[1]), float(e[2]))
				"ads":
					p.ads = int(e[1]) != 0
				"turn":
					turn = float(e[1])
				"face":
					p.face_aim()
				_:
					_fail("unknown input %s" % str(e))
		var rows := []
		for i in frames:
			p.aim_yaw += turn
			var mode: String = p.facing_mode()
			p._update_body_turn(delta)
			modes[mode] = true
			rows.append([mode, p.aim_yaw, p.body_turn, p.drawn_yaw()])
		out.append({"frames": frames, "delta": delta, "inputs": b[2], "rows": rows})
	# what the blocks were built to show: every facing but the eliminated one's
	for m: String in ["aim", "run", "hold"]:
		if not modes.has(m):
			_fail("no frame faced \"%s\"" % m)
	return out


## JSON with full double precision (shortest round trip) and one line per list of plain values (a row, an input),
## so a diff shows what changed (make_motion.gd _json).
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
		var flat := true
		for e: Variant in a:
			if e is Dictionary or e is Array:
				flat = false
				break
		var parts := PackedStringArray()
		if flat:
			for e: Variant in a:
				parts.append(JSON.stringify(e, "", false, true))
			return "[" + ", ".join(parts) + "]"
		for e: Variant in a:
			parts.append(inner + _json(e, inner))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return JSON.stringify(v, "", false, true)
