extends SceneTree
## unity/sp-body: the golden of a fighter pressed into a corner of spawn A's alcove on CARGO CAGE (the alcove's side
## wall and the pillar beside it, which stands out of that wall about as far as a body's radius), made by the real
## Godot game at the pin 09a2671 (branch integ/fix-godot: scripts/fighter.gd, scripts/map_builder.gd and
## scripts/map_kit.gd run as they are). One file, read by the Unity tests (FighterBodiesGoldenTests, engine-free,
## under dotnet and in the Editor):
##   body_corner.json  the map as arena.gd builds it (MapBuilder.new().build(), the spawn barriers up as in every
##                     PREP: set_barriers(true)) and every box collider of it on LAYER_WORLD as the physics server
##                     holds it (centre, half size, the basis' columns: Godot's own floats, not rounded); one fighter
##                     (the base Fighter: no brain, driven by the inputs here) from spawn A, crouched, the stick
##                     forward into that corner until the walls hold it, then a stand-up with a jump in one tick (as
##                     the match's input asks for them: the stance STAND and JUMP), the stick held, let go, and a
##                     second jump. Two runs: "plain", bodies_on false (the engine's capsule step alone: the match
##                     server's own step, which the phone predicts), and "bodies", bodies_on true (the offline game:
##                     fighter.gd's body rules after each move). Every fighter's feet, velocity, floor and wall
##                     contact and stance after every physics tick (60 a second), the stance changes' answers and
##                     the refusals (stance_refused).
## What the runs show (each run's "expect", checked here, stops the script when the game no longer shows it): pressed
## into that corner, Godot's own move_and_slide holds the body there through the jump: the jump tick lifts it 72 mm, and
## on the next ticks the slide meets the walls with no travel left and the body stays where it is, in the air, while
## its speed says it falls, until its push into the corner has run out with the stick let go (81 ticks); then it drops.
## Godot space throughout: right-handed, -Z forward, Y up, radians (GodotSpace converts in the tests).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file. A second run writes the
## same bytes. The game's scripts are loaded only at run time (load()): a -s script is compiled before the autoloads
## exist.

const PIN := "09a2671"
const SETTLE := 10                      # idle ticks after the reset: every run starts on its floor, at rest
const ROW_COLUMNS := ["x", "y", "z", "vx", "vy", "vz", "floor", "wall", "stance"]
const YAW16 := 8306                     # the yaw a match's input carried into that corner (yaw16: a 16-bit turn)
const TICKS := 330

## The inputs, [tick, kind, args...], applied in order just before that physics tick: "move" x y (move_dir), "yaw" a
## (aim_yaw), "stance" S (set_stance(S): its answer is recorded), "jump" (want_jump = true).
## "expect" (not written out): [tick, column, low, high], a row's value after that tick.
const RUNS := [
	{"name": "plain", "bodies_on": false,
		"inputs": [[0, "stance", "CROUCH"], [0, "move", 0.0, 1.0], [200, "stance", "STAND"], [200, "jump"],
			[260, "move", 0.0, 0.0], [270, "jump"]],
		"expect": EXPECT},
	{"name": "bodies", "bodies_on": true,
		"inputs": [[0, "stance", "CROUCH"], [0, "move", 0.0, 1.0], [200, "stance", "STAND"], [200, "jump"],
			[260, "move", 0.0, 0.0], [270, "jump"]],
		"expect": EXPECT},
]
## Both runs: crouched and pressed into the corner (on the floor, against a wall) before the stand-up; the jump tick
## lifts the body some centimetres and the walls hold it there, in the air, while its speed says it falls; on the
## floor again by the end.
const EXPECT := [[199, "x", -26.19, -26.18], [199, "z", -2.56, -2.55], [199, "floor", 1, 1], [199, "wall", 1, 1],
	[199, "stance", 1, 1], [200, "stance", 0, 0], [200, "y", 0.05, 0.1], [230, "y", 0.05, 0.1], [230, "vy", -10.0, -1.0],
	[259, "y", 0.05, 0.1], [TICKS - 1, "floor", 1, 1]]

var fighter_gd
var weapons_gd
var map_gd
var _spawn_a := Vector3.ZERO           # the map's spawn A (map_builder.gd spawn_a)
var _refused := false
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_corner: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
		quit(2)
		return
	_run()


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
	printerr("make_corner FAIL: ", why)


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_corner.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	fighter_gd = load("res://scripts/fighter.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	map_gd = load("res://scripts/map_builder.gd")
	for s: Variant in [fighter_gd, weapons_gd, map_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	var arena := Node3D.new()
	arena.name = "Arena"
	root.add_child(arena)
	var map: Variant = map_gd.new()
	map.build(arena)
	map.set_barriers(true)
	_spawn_a = map.spawn_a
	await process_frame                 # set_barriers sets "disabled" deferred
	await physics_frame
	var f: Variant = fighter_gd.new()
	f.name = "F0"
	arena.add_child(f)
	f.global_position = map.spawn_a
	f.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	f.add_to_group("fighters")              # (player.gd and bot.gd join it in _ready)
	f.stance_refused.connect(_on_refused)
	await physics_frame
	await physics_frame
	var consts := {}
	for key: String in ["BODY_RADIUS", "STAND_HEIGHT", "CROUCH_HEIGHT", "PRONE_HEIGHT", "JUMP_V", "GRAVITY", "RUN_SPEED",
			"CROUCH_SPEED", "LAYER_WORLD", "LAYER_BODY", "LAYER_SHIELD"]:
		consts[key] = fighter_gd.get(key)
	var yaw := float(YAW16) * TAU / 65536.0
	var data := {"pin": PIN, "branch": "integ/fix-godot", "godot": Engine.get_version_info().string,
		"space": "godot (right-handed, -Z forward, Y up, radians)", "physics_engine": _physics_server(),
		"source": "scripts/fighter.gd _physics_process (move_and_slide; with bodies_on, then _keep_apart and _keep_out_of_room), set_stance; scripts/map_builder.gd build() and set_barriers(true) (CARGO CAGE as arena.gd builds it, the barriers up)",
		"constants": consts,
		"map": {"name": map.map_name, "spawn_a": _v3(map.spawn_a), "spawn_a_yaw": map.spawn_a_yaw, "barriers": true,
			"box_note": "every BoxShape3D collider on LAYER_WORLD, in tree order: centre, half size, the basis' columns x, y, z (the shape's global transform as the physics server holds it); barrier: under a barrier body (set_barriers)",
			"boxes": _boxes(arena, map)},
		"yaw16": YAW16, "yaw": yaw,
		"row_columns": ROW_COLUMNS,
		"row_note": "first: the fighter after reset_for_round(spawn_a, yaw) and %d idle ticks; rows[i]: the fighter after physics tick i, whose inputs came just before it; floor = is_on_floor(), wall = is_on_wall(), stance 0 STAND 1 CROUCH 2 PRONE" % SETTLE,
		"input_note": "inputs: [tick, kind, args...], applied in order just before physics tick `tick`; move x y: move_dir; stance S: set_stance(S) (answers: [tick, true|false]); jump: want_jump = true"}
	var runs := []
	for r: Dictionary in RUNS:
		runs.append(await _drive(f, r, yaw))
	data["runs"] = runs
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	_write(out, "body_corner.json", data)
	quit(1 if _failed else 0)


func _on_refused(_s: int) -> void:
	_refused = true


## Every box collider of the map on LAYER_WORLD, in tree order, as the physics server holds it.
func _boxes(arena: Node, map: Variant) -> Array:
	var barrier_ids := {}
	for rid: RID in map.barrier_bodies():
		barrier_ids[rid] = true
	var boxes := []
	var others := 0
	var stack: Array[Node] = [arena]
	while not stack.is_empty():
		var n: Node = stack.pop_front()
		var kids := n.get_children()
		for i in range(kids.size() - 1, -1, -1):
			stack.push_front(kids[i])
		if not n is CollisionShape3D:
			continue
		var cs := n as CollisionShape3D
		var body := cs.get_parent() as CollisionObject3D
		if body == null or (body.collision_layer & int(fighter_gd.LAYER_WORLD)) == 0:
			continue
		if not cs.shape is BoxShape3D:
			others += 1
			continue
		var xf := cs.global_transform
		var half := (cs.shape as BoxShape3D).size * 0.5
		boxes.append([_v3(xf.origin), _v3(half), _v3(xf.basis.x), _v3(xf.basis.y), _v3(xf.basis.z),
			barrier_ids.has(body.get_rid())])
	if others > 0:
		_fail("the map has %d colliders on LAYER_WORLD that are not boxes" % others)
	return boxes


func _drive(f: Variant, r: Dictionary, yaw: float) -> Dictionary:
	f.bodies_on = bool(r.bodies_on)
	f.frozen = false
	f.team = -1
	f.reset_for_round(_spawn_a, yaw)
	for i in SETTLE:
		await physics_frame
	await physics_frame
	if not f.is_on_floor():
		_fail("run %s: the fighter is not on the floor after settling" % r.name)
	var first := _row(f)
	_refused = false
	var rows := []
	var answers := []
	var refused := []
	for t in TICKS:
		if t > 0:
			await physics_frame         # tick t starts: the state is the end of tick t - 1
			rows.append(_row(f))
			if _refused:
				refused.append(t - 1)
			_refused = false
		for e: Array in r.inputs:
			if int(e[0]) == t:
				match String(e[1]):
					"move":
						f.move_dir = Vector2(float(e[2]), float(e[3]))
					"yaw":
						f.aim_yaw = float(e[2])
					"stance":
						answers.append([t, f.set_stance(fighter_gd.Stance[String(e[2])])])
					"jump":
						f.want_jump = true
					_:
						_fail("unknown input %s" % str(e))
	await physics_frame
	rows.append(_row(f))
	if _refused:
		refused.append(TICKS - 1)
	_refused = false
	for e: Array in r.get("expect", []):
		var v := float(rows[int(e[0])][ROW_COLUMNS.find(String(e[1]))])
		if v < float(e[2]) or v > float(e[3]):
			_fail("run %s: %s after tick %d is %s, not in [%s, %s]" % [r.name, e[1], e[0], v, e[2], e[3]])
	print("make_corner run %s: first %s answers %s refused %s" % [r.name, str(first), str(answers), str(refused)])
	for k in [199, 200, 201, 230, 259, TICKS - 1]:
		print("  %d %s" % [k, str(rows[k])])
	return {"name": r.name, "bodies_on": bool(r.bodies_on), "start": _v3(_spawn_a), "inputs": r.inputs, "first": first,
		"rows": rows, "answers": answers, "refused": refused}


func _row(f: Variant) -> Array:
	var g: Vector3 = f.global_position
	var v: Vector3 = f.velocity
	return [g.x, g.y, g.z, v.x, v.y, v.z, 1 if f.is_on_floor() else 0, 1 if f.is_on_wall() else 0, int(f.stance)]


## The 3D physics server the runs ran on (make_motion.gd's check).
func _physics_server() -> String:
	var setting := str(ProjectSettings.get_setting("physics/3d/physics_engine"))
	var space := PhysicsServer3D.space_create()
	PhysicsServer3D.space_set_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS, 0.02)
	var kept := is_equal_approx(PhysicsServer3D.space_get_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS), 0.02)
	PhysicsServer3D.free_rid(space)
	return "%s: %s" % [setting, "GodotPhysics3D" if kept else "Jolt Physics"]


static func _v3(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


func _write(dir: String, file_name: String, data: Dictionary) -> void:
	var fa := FileAccess.open(dir.path_join(file_name), FileAccess.WRITE)
	if fa == null:
		_fail("cannot write %s: %s" % [file_name, error_string(FileAccess.get_open_error())])
		return
	fa.store_string(_json(data, "") + "\n")
	fa.close()
	print("make_corner wrote ", file_name)


## JSON with full double precision (shortest round trip) and one line per list of plain values (make_motion.gd's).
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
