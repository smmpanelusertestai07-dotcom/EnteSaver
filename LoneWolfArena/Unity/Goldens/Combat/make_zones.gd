extends SceneTree
## Lane sp-zones: the golden of the fighters' hit zones on the character model's bones, made by the real Godot game (the
## worktree's own LoneWolfArena: fighter.gd, bot.gd and character_model.gd run as they are). One file, zones.json, read
## by the Unity tests of the zones (Tests/Core.Rules/Combat/ZonePlaceGoldenTests.cs: the placing rule under dotnet;
## Tests/Game/Fighters/ZonesOnBonesTests.cs: the Unity model played the same way):
##   sources   the Godot files and their last commits when the golden was made
##   defs      fighter.gd HITBOX_DEFS and HEAD_RADIUS / HEAD_LIFT
##   built     a Bot as setup_fighter made it (the model's pose before any clip played): the bones _build_hitboxes sized
##             the capsules on and every zone's height
##   cases     a Bot at the origin (turned `yaw` about Y) whose own ticks and frames are off, its model driven as
##             fighter.gd drives it each physics tick: model.sprint, model.aiming, then update_locomotion(v, stance,
##             on_floor, FRAME) (v the local velocity: x right, y forward), with model.on_jump() and
##             model.play_reload(s) where the case says; after each tick its AnimationTree (and AnimationPlayer) is
##             advanced by hand by one FRAME (their process mode manual: the game's frame, the physics tick then the
##             tree's process, with no frame of the engine's own in between, so the clips' times are exact). The gun
##             is not up (the model's _ready_until 0: carried low, unless aiming), so no real time reaches the pose.
##             At each frame of `record` (after that frame's clips): every bone the zones and the aim assist read
##             (bone_position), head_up(), and every zone as _update_hitboxes() puts it (its centre, local Y axis,
##             radius, height)
## Godot space throughout: right-handed, -Z forward, Y up, radians; a Vector3's parts float32 (written as the doubles
## they are).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file.

const SOURCES := ["scripts/fighter.gd", "scripts/bot.gd", "scripts/character_model.gd", "assets/character/character.glb",
	"assets/character/anims_extra.glb", "assets/character/anims_extra2.glb"]
const FRAME := 1.0 / 60.0
const BONES := ["head", "neck", "spine1", "spine2", "spine3", "pelvis", "upperarm_l", "upperarm_r", "lowerarm_l",
	"lowerarm_r", "hand_l", "hand_r", "thigh_l", "thigh_r", "calf_l", "calf_r", "foot_l", "foot_r", "ball_l", "ball_r"]
## Each case: id, stance (0 STAND, 1 CROUCH, 2 PRONE), v (the local velocity, m/s), floor, sprint, aiming, yaw (the
## fighter's turn, rad), jump (on_jump() before the first tick), reload_at / reload_s (play_reload(s) before that
## frame's tick), record (the frames, counted from 1, whose pose is written).
const CASES := [
	{"id": "stand_idle", "stance": 0, "v": [0.0, 0.0], "record": [90]},
	{"id": "stand_aim", "stance": 0, "v": [0.0, 0.0], "aiming": true, "record": [90]},
	{"id": "crouch_idle", "stance": 1, "v": [0.0, 0.0], "record": [90]},
	{"id": "prone_idle", "stance": 2, "v": [0.0, 0.0], "record": [120]},
	{"id": "run_fwd", "stance": 0, "v": [0.0, 4.6], "aiming": true, "record": [60, 66, 72, 78]},
	{"id": "run_right", "stance": 0, "v": [4.6, 0.0], "aiming": true, "record": [60, 70]},
	{"id": "run_back", "stance": 0, "v": [0.0, -4.6], "aiming": true, "record": [60, 70]},
	{"id": "sprint", "stance": 0, "v": [0.0, 5.5], "sprint": true, "record": [60, 70]},
	{"id": "crouch_walk", "stance": 1, "v": [0.0, 1.6], "aiming": true, "record": [60, 75]},
	{"id": "crawl", "stance": 2, "v": [0.0, 0.7], "record": [120, 140]},
	{"id": "air", "stance": 0, "v": [0.0, 0.0], "floor": false, "jump": true, "aiming": true, "record": [10, 20]},
	{"id": "turned", "stance": 0, "v": [0.0, 0.0], "aiming": true, "yaw": 0.9, "record": [60]},
	{"id": "prone_turned", "stance": 2, "v": [0.0, 0.0], "yaw": -2.2, "record": [120]},
	{"id": "reload", "stance": 0, "v": [0.0, 0.0], "aiming": true, "reload_at": 30, "reload_s": 2.0, "record": [50, 70]},
]

var fighter_gd                          # the game's scripts (untyped: their constants are read by name)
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
		printerr("make_zones: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_zones FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_zones.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	fighter_gd = load("res://scripts/fighter.gd")
	bot_gd = load("res://scripts/bot.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	for s: Variant in [fighter_gd, bot_gd, weapons_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	var g := {"godot": Engine.get_version_info().string, "frame": FRAME,
		"space": "godot (right-handed, -Z forward, Y up, radians)"}
	g["sources"] = _sources()
	var defs := []
	for key: String in fighter_gd.HITBOX_DEFS:
		defs.append([key] + Array(fighter_gd.HITBOX_DEFS[key]))
	g["defs"] = {"head_radius": fighter_gd.HEAD_RADIUS, "head_lift": fighter_gd.HEAD_LIFT,
		"columns": ["key", "zone", "bone a", "bone b", "radius", "extension"], "rows": defs}
	var stage := Node3D.new()
	stage.name = "ZonesStage"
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
	g["built"] = _built(stage)
	var cases := []
	for c: Dictionary in CASES:
		cases.append(_case(stage, c))
	g["cases"] = cases
	if _failed:
		quit(1)
		return
	var path := out.path_join("zones.json")
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("make_zones: cannot write ", path)
		quit(1)
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_zones: wrote ", path, " (", cases.size(), " cases)")
	quit(0)


## The files the golden reads and their last commits (git log in the worktree; "" without git).
func _sources() -> Dictionary:
	var s := {}
	for file: String in SOURCES:
		var o: Array = []
		var code := OS.execute("git", ["log", "-1", "--format=%h", "--", file], o)
		s[file] = String(o[0]).strip_edges() if code == 0 and not o.is_empty() else ""
	return s


## A Bot as setup_fighter made it (no clip played yet): the bones the capsules were sized on, every zone's height.
func _built(stage: Node3D) -> Dictionary:
	var b: Variant = bot_gd.new()
	b.name = "BuiltBot"
	stage.add_child(b)
	b.global_position = Vector3.ZERO
	b.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	var bones := {}
	for bone: String in BONES:
		bones[bone] = _v(b.model.bone_position(bone))
	var heights := {}
	for key: String in fighter_gd.HITBOX_DEFS:
		var shape: Shape3D = ((b._boxes[key] as Area3D).get_child(0) as CollisionShape3D).shape
		heights[key] = (shape as CapsuleShape3D).height if shape is CapsuleShape3D else 0.0
	b.set_process(false)
	b.set_physics_process(false)
	stage.remove_child(b)
	b.free()
	return {"bones": bones, "heights": heights}


func _case(stage: Node3D, c: Dictionary) -> Dictionary:
	var b: Variant = bot_gd.new()
	b.name = "Bot_" + String(c.id)
	stage.add_child(b)
	b.global_position = Vector3.ZERO
	b.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	b.reset_for_round(Vector3.ZERO, 0.0)
	b.frozen = true
	b.set_physics_process(false)
	b.set_process(false)
	b.rotation = Vector3(0.0, float(c.get("yaw", 0.0)), 0.0)
	var m: Variant = b.model
	m._ready_until = 0.0
	var tree: AnimationTree = m.tree
	var player: AnimationPlayer = m.anim
	tree.callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
	player.callback_mode_process = AnimationMixer.ANIMATION_CALLBACK_MODE_PROCESS_MANUAL
	var v := Vector2(float(c.v[0]), float(c.v[1]))
	var stance := int(c.stance)
	var on_floor := bool(c.get("floor", true))
	var record: Array = c.record
	var last := int(record.max())
	var rows := []
	for f in range(1, last + 1):
		# frame f's tick: fighter.gd _physics_process's model calls
		if f == 1 and bool(c.get("jump", false)):
			m.on_jump()
		if c.has("reload_at") and f == int(c.reload_at):
			m.play_reload(float(c.reload_s))
		m.sprint = bool(c.get("sprint", false))
		m.aiming = bool(c.get("aiming", false))
		m.update_locomotion(v, stance, on_floor, FRAME)
		# then frame f's clips (Godot's frame: the physics tick, then the AnimationTree's process)
		tree.advance(FRAME)
		player.advance(FRAME)
		if record.has(f):
			b._update_hitboxes()
			rows.append(_row(b, f))
	var res := {"id": c.id, "stance": stance, "v": [v.x, v.y], "floor": on_floor, "sprint": bool(c.get("sprint", false)),
		"aiming": bool(c.get("aiming", false)), "yaw": float(c.get("yaw", 0.0)), "jump": bool(c.get("jump", false)),
		"reload_at": int(c.get("reload_at", 0)), "reload_s": float(c.get("reload_s", 0.0)), "rows": rows}
	stage.remove_child(b)
	b.free()
	return res


func _row(b: Variant, frame: int) -> Dictionary:
	var m: Variant = b.model
	var bones := {}
	for bone: String in BONES:
		bones[bone] = _v(m.bone_position(bone))
	var zones := {}
	for key: String in fighter_gd.HITBOX_DEFS:
		var area: Area3D = b._boxes[key]
		var shape: Shape3D = (area.get_child(0) as CollisionShape3D).shape
		var xf := area.global_transform
		var z := {"zone": String(area.get_meta("zone")), "centre": _v(xf.origin), "axis": _v(xf.basis.y)}
		if shape is SphereShape3D:
			z["shape"] = "sphere"
			z["radius"] = (shape as SphereShape3D).radius
		else:
			z["shape"] = "capsule"
			z["radius"] = (shape as CapsuleShape3D).radius
			z["height"] = (shape as CapsuleShape3D).height
		zones[key] = z
	return {"frame": frame, "bones": bones, "head_up": _v(m.head_up()), "zones": zones,
		"head_position": _v(b.head_position()), "chest_position": _v(b.chest_position())}


static func _v(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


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
