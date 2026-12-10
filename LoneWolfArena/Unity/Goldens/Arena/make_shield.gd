extends SceneTree
## unity/arena STEP 2a: the golden of shield_wall.gd (the frozen-foam wall), made by the real Godot game at the pin
## 19eeff1 (the worktree's own LoneWolfArena: shield_wall.gd and player.gd run as they are). One file,
## shield_wall.json, read by the arena lane's Unity tests:
##   constants  shield_wall.gd's MAX_HP, LIFETIME, SIZE, BEND, THICK, LUMP, FORM_TIME and fighter.gd's LAYER_SHIELD.
##   noise      wall_mesh()'s FastNoiseLite as it sets it up (seed 11, frequency 1.1, 3 octaves; its type and
##              fractal are Godot's defaults: OpenSimplex2S, FBm): get_noise_1d at the arguments the mesh takes
##              (each column's s * 2.3 and s * 3.1 + 40.0) and get_noise_3d over a spread of points.
##   mesh       wall_mesh() as Godot commits it (generate_normals, then the SurfaceTool's own index()): its
##              vertices, normals and triangles' indices, wall space (its base on y = 0, the ends toward +Z).
##   placed     a wall put down as fighter.gd deploy_shield puts one (add_child, global_position, then look_at along
##              a flat direction off the axes): its global transform, its collision layer and mask, its group,
##              the mesh's scale at _ready, and its three box shapes (each one's global transform and size).
##   form       _ready's tween of the mesh's scale.y (TRANS_BACK, EASE_OUT over FORM_TIME) at times through it.
##   life       a wall's _process called with given deltas, take_bullet / take_explosion between them: hp, _life,
##              _form, _flash, the shader's flash, fade and damage, and whether it is queued for deletion; for a
##              wall that breaks and one that melts away.
##   walks      a Player walking into the placed wall (its feet, velocity, floor, stance and sprint after every
##              physics tick, as make_motion.gd's runs): into the middle of its hollow side, along its curve past its
##              end, into its back, sprinting at its end. "stage" is what the body meets as boxes (the floor on
##              LAYER_WORLD, the wall's three shapes on LAYER_SHIELD, each with its basis' columns), so the
##              engine-free FighterMotion replays the runs as it replays make_motion.gd's.
## Godot space throughout: right-handed, -Z forward, Y up, radians.
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file. The game's scripts are
## loaded at run time (load()): a -s script is compiled before the autoloads exist, and the game's code names them.

const PIN := "19eeff1"
const SETTLE := 10                      # idle ticks after each reset (make_motion.gd's): the run starts at rest
const WALK_TICKS := 90                  # a second and a half: each run reaches the wall and meets it
const WALL_AT := Vector3(4.0, 0.0, -6.0)
const WALL_FWD := Vector3(0.6, 0.0, -0.8)       # deploy_shield's flattened direction: off the axes
const ROW_COLUMNS := ["x", "y", "z", "vx", "vy", "vz", "floor", "stance", "sprint"]
## The 3D samples: every x with every y and z.
const NOISE_X := [-2.15, -0.7, 0.0, 0.35, 1.6, 2.8, 40.3]
const NOISE_Y := [0.0, 0.31, 1.1, 1.93]
const NOISE_Z := [-0.21, 0.0, 0.144, 7.2]
## [what, amount]: "process" calls _process(amount); "bullet" take_bullet(amount); "explosion" take_explosion(amount).
const LIFE_BREAKS := [["process", 0.1], ["process", 0.1], ["process", 0.1], ["bullet", 150.0], ["process", 0.05],
	["explosion", 250.0], ["process", 0.2], ["process", 30.0], ["process", 0.03], ["bullet", 120.0], ["bullet", 120.0]]
const LIFE_MELTS := [["process", 0.016], ["process", 20.0], ["process", 23.6], ["process", 0.5], ["process", 0.6],
	["process", 0.3], ["process", 0.2]]

var shield_gd                           # the game's scripts (untyped: their constants and static functions are read
var player_gd                           # by name)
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
		printerr("make_shield: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_shield FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_shield.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	shield_gd = load("res://scripts/shield_wall.gd")
	player_gd = load("res://scripts/player.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	fighter_gd = load("res://scripts/fighter.gd")
	for s: Variant in [shield_gd, player_gd, weapons_gd, fighter_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	var g := {"pin": PIN, "godot": Engine.get_version_info().string, "space": "godot (right-handed, -Z forward, Y up, radians)"}
	g["constants"] = {"MAX_HP": shield_gd.MAX_HP, "LIFETIME": shield_gd.LIFETIME, "SIZE": _v3(shield_gd.SIZE),
		"BEND": shield_gd.BEND, "THICK": shield_gd.THICK, "LUMP": shield_gd.LUMP, "FORM_TIME": shield_gd.FORM_TIME,
		"LAYER_SHIELD": fighter_gd.LAYER_SHIELD, "LAYER_WORLD": fighter_gd.LAYER_WORLD}
	g["noise"] = _noise()
	g["mesh"] = _mesh()
	var stage := Node3D.new()
	stage.name = "ShieldStage"
	root.add_child(stage)
	var floor_row := _box(stage, Vector3(0.0, -1.0, 0.0), Vector3(200.0, 2.0, 200.0))
	var wall: Node3D = shield_gd.new()
	stage.add_child(wall)
	var form_at_ready: Vector3 = (wall.get("_visual") as Node3D).scale
	wall.global_position = WALL_AT
	wall.look_at(WALL_AT + WALL_FWD, Vector3.UP)
	g["placed"] = _placed(wall, form_at_ready)
	g["form"] = _form()
	g["life"] = {"breaks": await _life(stage, LIFE_BREAKS), "melts": await _life(stage, LIFE_MELTS)}
	g["walks"] = await _walks(stage, floor_row, wall)
	stage.queue_free()
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("shield_wall.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write shield_wall.json: %s" % error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_shield wrote shield_wall.json")
	quit(0)


# ---------------------------------------------------------------- the mesh and its noise

func _wall_noise() -> FastNoiseLite:
	# wall_mesh()'s own set-up, line for line
	var noise := FastNoiseLite.new()
	noise.seed = 11
	noise.frequency = 1.1
	noise.fractal_octaves = 3
	return noise


func _noise() -> Dictionary:
	var noise := _wall_noise()
	var d := {"seed": noise.seed, "frequency": noise.frequency, "fractal_octaves": noise.fractal_octaves,
		"noise_type": noise.noise_type, "fractal_type": noise.fractal_type, "fractal_lacunarity": noise.fractal_lacunarity,
		"fractal_gain": noise.fractal_gain, "fractal_weighted_strength": noise.fractal_weighted_strength,
		"offset": _v3(noise.offset), "domain_warp_enabled": noise.domain_warp_enabled}
	d["note"] = "noise_1d: [x, get_noise_1d(x)] (x a GDScript float, passed as the engine's single-precision real_t); noise_3d: [x, y, z, get_noise_3d(x, y, z)]"
	var one := []
	var nu := 40
	for i in nu + 1:
		var u := float(i) / nu
		var s: float = (u - 0.5) * shield_gd.SIZE.x
		for x: float in [s * 2.3, s * 3.1 + 40.0]:
			one.append([x, noise.get_noise_1d(x)])
	d["noise_1d"] = one
	var three := []
	for x: float in NOISE_X:
		for y: float in NOISE_Y:
			for z: float in NOISE_Z:
				three.append([x, y, z, noise.get_noise_3d(x, y, z)])
	d["noise_3d"] = three
	return d


func _mesh() -> Dictionary:
	var mesh: ArrayMesh = shield_gd.wall_mesh()
	if mesh.get_surface_count() != 1 or mesh.surface_get_primitive_type(0) != Mesh.PRIMITIVE_TRIANGLES:
		_fail("wall_mesh() is not one surface of triangles")
	var arrays := mesh.surface_get_arrays(0)
	var verts: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var normals: PackedVector3Array = arrays[Mesh.ARRAY_NORMAL]
	var index: PackedInt32Array = arrays[Mesh.ARRAY_INDEX]
	if normals.size() != verts.size() or index.size() != 40 * 27 * 6:
		_fail("wall_mesh(): %d vertices, %d normals, %d indices" % [verts.size(), normals.size(), index.size()])
	var v := []
	for p in verts:
		v.append(_v3(p))
	var n := []
	for p in normals:
		n.append(_v3(p))
	var aabb := mesh.get_aabb()
	return {"vertices": v, "normals": n, "index": Array(index), "aabb": [_v3(aabb.position), _v3(aabb.size)],
		"note": "the committed surface (index() merged equal vertices): triangle t's corners are vertices[index[3t + c]], in wall_mesh()'s order of triangles (column by column up the ring, each quad as [a, a + 1, b], [a + 1, b + 1, b]); clockwise seen from outside"}


# ---------------------------------------------------------------- the wall put down, its form, its life

func _placed(wall: Node3D, form_at_ready: Vector3) -> Dictionary:
	var shapes := []
	for c: Node in wall.get_children():
		if c is CollisionShape3D:
			var cs := c as CollisionShape3D
			var box := cs.shape as BoxShape3D
			if box == null:
				_fail("a shape of the wall is not a box")
				continue
			shapes.append({"size": _v3(box.size), "origin": _v3(cs.global_transform.origin), "axes": _axes(cs.global_transform.basis),
				"local_origin": _v3(cs.position), "local_rotation_y": cs.rotation.y})
	if shapes.size() != 3:
		_fail("the wall has %d box shapes, not 3" % shapes.size())
	var body := wall as CollisionObject3D
	return {"at": _v3(WALL_AT), "fwd": _v3(WALL_FWD), "origin": _v3(wall.global_transform.origin),
		"axes": _axes(wall.global_transform.basis), "collision_layer": body.collision_layer,
		"collision_mask": body.collision_mask, "groups": Array(wall.get_groups()).map(func(x: StringName) -> String: return String(x)),
		"visual_scale_at_ready": _v3(form_at_ready), "shapes": shapes,
		"note": "axes = the basis' columns x, y, z as the engine keeps them (single precision)"}


func _form() -> Dictionary:
	var ft: float = shield_gd.FORM_TIME
	var rows := []
	for i in 16:
		var t := ft * float(i) / 14.0           # through FORM_TIME and one sample past it
		var y: Variant = Tween.interpolate_value(0.04, 0.96, minf(t, ft), ft, Tween.TRANS_BACK, Tween.EASE_OUT)
		rows.append([t, y])
	return {"note": "[t, scale.y]: the tween's value t s in (PropertyTweener: interpolate_value(0.04, 0.96, min(t, FORM_TIME), FORM_TIME, TRANS_BACK, EASE_OUT); from FORM_TIME on its final value, 1)",
		"from": 0.04, "rows": rows}


func _life(stage: Node3D, ops: Array) -> Array:
	var wall: Node3D = shield_gd.new()
	stage.add_child(wall)
	wall.global_position = WALL_AT + Vector3(30.0, 0.0, 0.0)
	wall.set_process(false)             # only the calls below step it
	var rows := [_life_row(wall, ["ready", 0.0])]
	for op: Array in ops:
		match String(op[0]):
			"process":
				wall._process(float(op[1]))
			"bullet":
				wall.take_bullet(float(op[1]))
			"explosion":
				wall.take_explosion(float(op[1]))
			_:
				_fail("unknown op %s" % str(op))
		rows.append(_life_row(wall, op))
	await process_frame
	return rows


func _life_row(wall: Node3D, op: Array) -> Dictionary:
	var mat: ShaderMaterial = wall.get("_mat")
	return {"op": op, "hp": wall.hp, "life": wall.get("_life"), "form": wall.get("_form"), "flash": wall.get("_flash"),
		"param_flash": mat.get_shader_parameter("flash"), "param_fade": mat.get_shader_parameter("fade"),
		"param_damage": mat.get_shader_parameter("damage"), "queued": wall.is_queued_for_deletion()}


# ---------------------------------------------------------------- a body walking into the wall

func _walks(stage: Node3D, floor_row: Dictionary, wall: Node3D) -> Dictionary:
	var rows := [floor_row]
	for c: Node in wall.get_children():
		if c is CollisionShape3D:
			var cs := c as CollisionShape3D
			rows.append({"name": "shield_" + str(rows.size()), "center": _v3(cs.global_transform.origin),
				"size": _v3((cs.shape as BoxShape3D).size), "axes": _axes(cs.global_transform.basis),
				"layer": fighter_gd.LAYER_SHIELD})
	var p: Variant = player_gd.new()
	p.name = "Player"
	stage.add_child(p)
	p.global_position = WALL_AT - WALL_FWD * 3.0
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	await physics_frame
	await physics_frame
	var face := atan2(-WALL_FWD.x, -WALL_FWD.z)         # the yaw that looks along WALL_FWD (at the wall's hollow)
	var right := Vector3(-WALL_FWD.z, 0.0, WALL_FWD.x)  # WALL_FWD turned a quarter to the right (seen from above)
	var runs := [
		{"name": "into_hollow", "start": WALL_AT - WALL_FWD * 3.0, "yaw": face, "inputs": [[0, "move", 0.0, 1.0]],
			"side": -1},
		{"name": "along_the_curve", "start": WALL_AT - WALL_FWD * 2.2 - right * 0.4, "yaw": face - 0.55,
			"inputs": [[0, "move", 0.0, 1.0]], "side": -1},
		{"name": "into_its_back", "start": WALL_AT + WALL_FWD * 3.0, "yaw": face + PI, "inputs": [[0, "move", 0.0, 1.0]],
			"side": 1},
		{"name": "sprint_at_its_end", "start": WALL_AT - WALL_FWD * 3.5 + right * 2.6, "yaw": face + 0.3,
			"inputs": [[0, "move", 0.0, 1.0], [0, "sprint", 1]], "side": 0},
	]
	var out := []
	for run: Dictionary in runs:
		var r := await _drive(p, run)
		var last: Array = r.ticks.back()
		var side := (Vector3(float(last[0]), 0.0, float(last[2])) - WALL_AT).dot(WALL_FWD)
		# what each run was built to show: the body stays on its side of the wall (or, at the end, goes round it)
		if int(run.side) == -1 and side > -0.3:
			_fail("run %s ends %s m along the wall's facing: it went through the wall" % [run.name, side])
		if int(run.side) == 1 and side < 0.3:
			_fail("run %s ends %s m along the wall's facing: it went through the wall" % [run.name, side])
		r["end_along_fwd"] = side
		out.append(r)
	p.queue_free()
	return {"stage": rows, "row_columns": ROW_COLUMNS, "settle": SETTLE,
		"stage_note": "boxes: center and size in metres, axes = the box's basis columns x, y, z (single precision), layer = its collision layer (fighter.gd LAYER_WORLD 1, LAYER_SHIELD 8); the floor's top is y = 0",
		"input_note": "as make_motion.gd: [tick, kind, args...] applied before that tick's step (move: move_dir; sprint: set_sprint)",
		"runs": out}


## One run: reset (as a new round does), SETTLE idle ticks, then WALK_TICKS ticks with the run's inputs (make_motion.gd
## _drive).
func _drive(p: Variant, run: Dictionary) -> Dictionary:
	var start: Vector3 = run.start
	var yaw: float = run.yaw
	p.reset_for_round(start, yaw)
	for i in SETTLE:
		await physics_frame
	if not p.is_on_floor():
		_fail("run %s: not on the floor after settling" % run.name)
	var first := _row(p)
	var rows := []
	for t in WALK_TICKS:
		await physics_frame           # tick t starts: the state is the end of tick t - 1
		if t > 0:
			rows.append(_row(p))
		for e: Array in run.inputs:
			if int(e[0]) == t:
				match String(e[1]):
					"move":
						p.move_dir = Vector2(float(e[2]), float(e[3]))
					"sprint":
						p.set_sprint(int(e[2]) != 0)
					_:
						_fail("unknown input %s" % str(e))
	await physics_frame
	rows.append(_row(p))
	return {"name": run.name, "start": _v3(start), "yaw": yaw, "inputs": run.inputs, "first": first, "ticks": rows}


func _row(p: Variant) -> Array:
	var g: Vector3 = p.global_position
	var v: Vector3 = p.velocity
	return [g.x, g.y, g.z, v.x, v.y, v.z, 1 if p.is_on_floor() else 0, int(p.stance), 1 if p.sprinting else 0]


func _box(parent: Node, center: Vector3, size: Vector3) -> Dictionary:
	var body := StaticBody3D.new()
	body.collision_layer = fighter_gd.LAYER_WORLD
	body.collision_mask = 0
	var cs := CollisionShape3D.new()
	var box := BoxShape3D.new()
	box.size = size
	cs.shape = box
	body.add_child(cs)
	parent.add_child(body)
	body.global_position = center
	return {"name": "floor", "center": _v3(center), "size": _v3(size), "axes": _axes(Basis.IDENTITY), "layer": fighter_gd.LAYER_WORLD}


static func _axes(b: Basis) -> Array:
	return [_v3(b.x), _v3(b.y), _v3(b.z)]


static func _v3(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


## JSON with full double precision (shortest round trip) and one line per list of plain values (a vector, a tick),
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
