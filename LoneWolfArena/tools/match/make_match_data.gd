extends SceneTree
## The match server's data from the Godot game itself (design/MATCH_SERVER.txt MOVEMENT, COMBAT):
##   <gen dir>/map_cargo.js       every box collider map_builder.gd makes for CARGO CAGE (centre, size,
##                                its three axes), the spawn barriers apart, the spawns, the zone, the
##                                map's rect and its obstacle footprints.
##   <gen dir>/hit_shapes.js      fighter.gd's hit zones (_build_hitboxes / _update_hitboxes: the head
##                                sphere and the bone capsules) in each stance's still pose with the
##                                default gun, in the fighter's own frame (feet at 0, facing -Z), and
##                                the eye height and the capsule of each stance.
##   <goldens dir>/map_motion.json  a Player driven by fixed inputs ON THE REAL MAP (its ramps, turned and
##                                leaning containers, crates, pallets, walls): its state after every
##                                physics tick, the inputs as data, for the room's motion.js to replay
##                                (the arena lane's motion_vectors.json covers the flat stage). The
##                                engine's capsule step alone (Fighter.bodies_on off): the lying body's
##                                pads and a stance's room are the room's bodies.js, around that step.
## Run from LoneWolfArena/ (imported once), with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/xdg godot --headless --fixed-fps 60 --path . -s tools/match/make_match_data.gd -- \
##     server/match/src/core/gen server/match/test/goldens
## The game's scripts load at run time (they name the autoloads, which exist only once the tree runs).
## Nothing here changes the game; the output folders are the only arguments (no machine path is written).

const MAP_TICKS := 150                  # each targeted run on the map: 2.5 s
const WANDER_TICKS := 240               # each wandering run: 4 s
const WANDERS := 10
const SEED := 20261205
const SETTLE := 20
const POSE_FRAMES := 90                 # physics frames a stance is held before its hit zones are read
const ROW_COLUMNS := ["x", "y", "z", "vx", "vy", "vz", "floor", "fnx", "fny", "fnz", "stance", "sprint"]
const ROW_DECIMALS := 6                 # the motion rows' places (1 micrometre)

## Runs placed where the map has something to meet: [name, start, yaw, inputs]. A start must leave the
## standing capsule clear of every box (checked; the run then settles onto the floor below it).
## Inputs as the arena lane's: [tick, kind, args...] just before that tick: "move" x y, "sprint" 0/1,
## "jump", "crouch", "prone", "yaw" a.
const MAP_RUNS := [
	["ramp_west_up", Vector3(-13.0, 0.0, 2.75), -PI * 0.5, [[0, "move", 0.0, 1.0]]],
	["ramp_east_up", Vector3(13.0, 0.0, -2.75), PI * 0.5, [[0, "move", 0.0, 1.0]]],
	["ramp_west_sprint_jump", Vector3(-13.0, 0.0, 3.3), -PI * 0.5, [[0, "sprint", 1], [0, "move", 0.0, 1.0], [40, "jump"]]],
	["ramp_west_across", Vector3(-8.75, 0.0, 6.5), 0.0, [[0, "move", 0.0, 1.0]]],
	["container_top_off", Vector3(-5.5, 2.7, -3.0), -PI * 0.5, [[0, "move", 0.0, 1.0]]],
	["lean_north", Vector3(-17.9, 0.0, 11.6), -0.667, [[0, "move", 0.0, 1.0], [60, "jump"]]],
	["lean_south", Vector3(14.65, 0.0, -5.55), -0.342, [[0, "move", 0.0, 1.0]]],
	["crate_jump", Vector3(12.6, 0.0, 2.3), -PI * 0.5, [[0, "move", 0.0, 1.0], [12, "jump"]]],
	["pallet_low", Vector3(8.85, 0.0, -4.55), -0.54, [[0, "move", 0.0, 0.7]]],
	["pallet_cross", Vector3(15.6, 0.0, 8.0), -PI * 0.5, [[0, "crouch"], [0, "move", 0.0, 1.0], [70, "crouch"]]],
	["spawn_a_out", Vector3(-23.0, 0.0, 0.0), -PI * 0.5, [[0, "sprint", 1], [0, "move", 0.0, 1.0], [80, "yaw", -PI * 0.25]]],
	["spawn_b_corner", Vector3(23.0, 0.0, 1.5), 0.9, [[0, "move", 0.3, 1.0]]],
	["prone_under", Vector3(9.2, 0.0, 12.2), PI, [[0, "prone"], [0, "move", 0.0, 1.0]]],
]

const LowCrouch := preload("low_crouch.gd")

var fighter_gd
var player_gd
var weapons_gd
var map_gd
var _failed := false
var _space_world: World3D


func _initialize() -> void:
	_run()


func _fail(why: String) -> void:
	_failed = true
	printerr("make_match_data FAIL: ", why)


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 2:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s tools/match/make_match_data.gd -- <gen dir> <goldens dir>")
		quit(2)
		return
	fighter_gd = load("res://scripts/fighter.gd")
	player_gd = load("res://scripts/player.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	map_gd = load("res://scripts/map_builder.gd")
	for s: Variant in [fighter_gd, player_gd, weapons_gd, map_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	var head := {"godot": Engine.get_version_info().string, "physics": _physics_server(),
		"space": "godot (right-handed, -Z forward, Y up, metres, radians)"}
	var holder := Node3D.new()
	holder.name = "Map"
	root.add_child(holder)
	var map: Variant = map_gd.new()
	map.build(holder)
	await physics_frame
	await physics_frame
	var map_data := _map_data(head, map, holder)
	var shapes := await _hit_shapes(head, map)
	var motion := await _map_motion(head, map_data)
	if _failed:
		quit(1)
		return
	_write_js(args[0], "map_cargo.js", "CARGO CAGE's box colliders (map_builder.gd)", map_data)
	_write_js(args[0], "hit_shapes.js", "fighter.gd's hit zones per stance", shapes)
	_write_json(args[1], "map_motion.json", motion, ROW_DECIMALS)
	quit(1 if _failed else 0)


# ---------------------------------------------------------------- the map

func _map_data(head: Dictionary, map: Variant, holder: Node3D) -> Dictionary:
	var barrier_shapes: Array = map._barrier_shapes
	var boxes := []
	var barriers := []
	for n: Node in holder.find_children("*", "CollisionShape3D", true, false):
		var cs := n as CollisionShape3D
		var body := cs.get_parent() as CollisionObject3D
		if body == null or not (cs.shape is BoxShape3D):
			_fail("a collider that is not a box: %s" % cs.get_path())
			continue
		if body.collision_layer != int(fighter_gd.LAYER_WORLD):
			_fail("a box off the world layer: %s" % cs.get_path())
		var xf := cs.global_transform
		var size: Vector3 = (cs.shape as BoxShape3D).size
		var row := {"c": _v3(xf.origin), "h": _v3(size * 0.5),
			"ax": _v3(xf.basis.x), "ay": _v3(xf.basis.y), "az": _v3(xf.basis.z)}
		if not xf.basis.get_scale().is_equal_approx(Vector3.ONE):
			_fail("a scaled box: %s" % cs.get_path())
		if cs in barrier_shapes:
			barriers.append(row)
		elif cs.disabled:
			_fail("a disabled box that is not a barrier: %s" % cs.get_path())
		else:
			boxes.append(row)
	if barriers.size() != 2:
		_fail("%d spawn barriers, not 2" % barriers.size())
	var rect: Rect2 = map.map_rect
	var obstacles := []
	for o: Rect2 in map.obstacles:
		obstacles.append([o.position.x, o.position.y, o.size.x, o.size.y])
	var out := head.duplicate()
	out["source"] = "scripts/map_builder.gd: MapBuilder.build(), every CollisionShape3D it makes (BoxShape3D on LAYER_WORLD)"
	out["box_note"] = "c: centre, h: half size along the box's own axes ax, ay, az (world space, the engine's own single-precision values: unit length to 1e-7)"
	out["map_name"] = map.map_name
	out["constants"] = {"HX": map_gd.HX, "HZ": map_gd.HZ, "WALL_H": map_gd.WALL_H, "AL_D": map_gd.AL_D,
		"AL_HW": map_gd.AL_HW, "AL_H": map_gd.AL_H, "ZONE_START_R": map_gd.ZONE_START_R}
	out["map_rect"] = [rect.position.x, rect.position.y, rect.size.x, rect.size.y]
	out["spawn_a"] = _v3(map.spawn_a)
	out["spawn_a_yaw"] = map.spawn_a_yaw
	out["spawn_b"] = _v3(map.spawn_b)
	out["spawn_b_yaw"] = map.spawn_b_yaw
	out["zone_center"] = _v3(map.zone_center)
	out["zone_start_radius"] = map.zone_start_radius
	out["obstacles"] = obstacles
	out["boxes"] = boxes
	out["barriers"] = barriers
	return out


# ---------------------------------------------------------------- hit zones

func _hit_shapes(head: Dictionary, map: Variant) -> Dictionary:
	var f: Variant = fighter_gd.new()
	f.name = "PoseFighter"
	root.add_child(f)
	f.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	f.reset_for_round(map.spawn_a, 0.0)
	var out := head.duplicate()
	out["source"] = "scripts/fighter.gd HITBOX_DEFS, HEAD_RADIUS, HEAD_LIFT, _build_hitboxes, _update_hitboxes; the model's still pose per stance (CharacterModel, default bundle, the default pick in hand, aim level)"
	out["frame_note"] = "the fighter's own frame: feet at (0, 0, 0), facing -Z (yaw 0), Y up; a capsule is the segment a..b swept by r, a sphere the point a with r"
	out["zone_note"] = "zone: head, body (arms count as body) or limb (legs and feet)"
	out["muzzle_note"] = "the gun's muzzle (CharacterModel.muzzle_position, aiming level): muzzle_pivot (the spine3 bone) + muzzle_offset turned by the aim"
	var stances := {}
	for key: String in ["STAND", "CROUCH", "PRONE"]:
		f.set_stance(fighter_gd.Stance[key], true)
		for i in POSE_FRAMES:
			await physics_frame
		await process_frame
		var inv: Transform3D = (f.global_transform as Transform3D).affine_inverse()
		var shapes := []
		var boxes: Dictionary = f._boxes
		for hb_key: String in boxes:
			var d: Array = fighter_gd.HITBOX_DEFS[hb_key]
			var area: Area3D = boxes[hb_key]
			var cs := area.get_child(0) as CollisionShape3D
			var xf := inv * area.global_transform
			if cs.shape is SphereShape3D:
				shapes.append({"key": hb_key, "zone": d[0], "r": (cs.shape as SphereShape3D).radius,
					"a": _v3(xf.origin), "b": _v3(xf.origin)})
			else:
				var cap := cs.shape as CapsuleShape3D
				var half := cap.height * 0.5 - cap.radius
				var axis := xf.basis.y.normalized()
				shapes.append({"key": hb_key, "zone": d[0], "r": cap.radius,
					"a": _v3(xf.origin - axis * half), "b": _v3(xf.origin + axis * half)})
		var pivot: Vector3 = inv * (f.model.bone_position("spine3") as Vector3)
		var offset: Vector3 = inv * (f.model.muzzle_position() as Vector3) - pivot
		var head_at: Vector3 = inv * (f.head_position() as Vector3)
		var chest_at: Vector3 = inv * (f.chest_position() as Vector3)
		if key == "CROUCH":          # (the hips lower than in the clip: low_crouch.gd)
			var low := float(fighter_gd.CROUCH_LOW)
			var at: Dictionary = LowCrouch.bones(LowCrouch.read(f, inv), low)
			for s: Dictionary in shapes:
				var d: Array = fighter_gd.HITBOX_DEFS[s.key]
				var z: Array = LowCrouch.zone(d, at, inv.basis * (f.model.head_up() as Vector3), fighter_gd.HEAD_LIFT)
				var half := Vector3(s.b[0] - s.a[0], s.b[1] - s.a[1], s.b[2] - s.a[2]).length() * 0.5
				s.a = _v3(z[0] - z[1] * half)
				s.b = _v3(z[0] + z[1] * half)
			pivot += Vector3.DOWN * low
			head_at += Vector3.DOWN * low
			chest_at += Vector3.DOWN * low
		stances[key] = {"value": fighter_gd.Stance[key], "eye_height": f.eye_height(),
			"capsule_radius": f._capsule.radius, "capsule_height": f._capsule.height,
			"head": _v3(head_at), "chest": _v3(chest_at), "muzzle_pivot": _v3(pivot), "muzzle_offset": _v3(offset),
			"shapes": shapes}
	out["stances"] = stances
	f.queue_free()
	await physics_frame
	return out


# ---------------------------------------------------------------- movement on the map

func _map_motion(head: Dictionary, map_data: Dictionary) -> Dictionary:
	var p: Variant = player_gd.new()
	p.name = "Player"
	root.add_child(p)
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	p.bodies_on = false          # the engine's step alone: motion.js's (bodies.js runs around it)
	await physics_frame
	await physics_frame
	if float(weapons_gd.move_mult(p.weapon().def)) != 1.0:
		_fail("the default pick's move_mult is not 1.0")
	_space_world = p.get_world_3d()
	var runs := []
	for r: Array in MAP_RUNS:
		runs.append(await _drive(p, String(r[0]), r[1], float(r[2]), r[3], MAP_TICKS))
	# Wandering runs: starts on a grid over the hall's floor, inputs drawn from a fixed seed (written out
	# as data, so the replay needs no random numbers).
	var rng := RandomNumberGenerator.new()
	rng.seed = SEED
	var made := 0
	var tries := 0
	while made < WANDERS and tries < 400:
		tries += 1
		var start := Vector3(rng.randf_range(-19.0, 19.0), 0.0, rng.randf_range(-13.5, 13.5))
		if not _clear(start):
			continue
		var inputs := []
		var t := 0
		while t < WANDER_TICKS:
			var a := rng.randf() * TAU
			var push := 1.0 if rng.randf() < 0.6 else rng.randf_range(0.2, 0.9)
			inputs.append([t, "move", snappedf(sin(a) * push, 0.001), snappedf(cos(a) * push, 0.001)])
			if rng.randf() < 0.35:
				inputs.append([t, "yaw", snappedf(rng.randf_range(-PI, PI), 0.001)])
			if rng.randf() < 0.3:
				inputs.append([t, "sprint", 1 if rng.randf() < 0.7 else 0])
			var extra := rng.randf()
			if extra < 0.25:
				inputs.append([t + rng.randi_range(0, 20), "jump"])
			elif extra < 0.35:
				inputs.append([t + rng.randi_range(0, 20), "crouch"])
			elif extra < 0.40:
				inputs.append([t + rng.randi_range(0, 20), "prone"])
			t += rng.randi_range(25, 60)
		inputs.sort_custom(func(x: Array, y: Array) -> bool: return int(x[0]) < int(y[0]))
		runs.append(await _drive(p, "wander_%d" % made, start, rng.randf_range(-PI, PI), inputs, WANDER_TICKS))
		made += 1
	if made < WANDERS:
		_fail("only %d wandering starts were clear" % made)
	p.queue_free()
	var out := head.duplicate()
	out["source"] = "scripts/player.gd + fighter.gd (_physics_process's movement, move_speed, set_stance, set_sprint, do_jump, toggle_crouch, toggle_prone) on CARGO CAGE (map_cargo.js's boxes; the barriers off)"
	out["input_note"] = "inputs: [tick, kind, args...], applied in order just before physics tick `tick` (as the arena lane's motion_vectors.json): move x y = move_dir; sprint 0/1 = set_sprint; jump = do_jump; crouch = toggle_crouch; prone = toggle_prone; yaw a = aim_yaw"
	out["row_columns"] = ROW_COLUMNS
	out["row_note"] = "first: after %d settling ticks at the start; ticks[i]: after physics tick i; floor = is_on_floor(), fn = get_floor_normal() (0 off the floor), stance = Fighter.Stance, sprint = sprinting" % SETTLE
	out["runs"] = runs
	return out


func _clear(at: Vector3) -> bool:
	var cap := CapsuleShape3D.new()
	cap.radius = 0.36
	cap.height = 1.8
	var q := PhysicsShapeQueryParameters3D.new()
	q.shape = cap
	q.transform = Transform3D(Basis(), at + Vector3.UP * 0.92)
	q.collision_mask = int(fighter_gd.LAYER_WORLD)
	return _space_world.direct_space_state.intersect_shape(q, 1).is_empty()


func _drive(p: Variant, run_name: String, start: Vector3, yaw: float, inputs: Array, ticks: int) -> Dictionary:
	if not _clear(start):
		_fail("run %s: the start %s is inside a box" % [run_name, start])
	p.reset_for_round(start + Vector3.UP * 0.02, yaw)
	for i in SETTLE:
		await physics_frame
	if not p.is_on_floor():
		_fail("run %s: not on a floor after settling" % run_name)
	var first := _row(p)
	var rows := []
	for t in ticks:
		await physics_frame
		if t > 0:
			rows.append(_row(p))
		for e: Array in inputs:
			if int(e[0]) == t:
				_apply(p, e)
	await physics_frame
	rows.append(_row(p))
	var kept := []
	for e: Array in inputs:
		if int(e[0]) < ticks:
			kept.append(e)
	return {"name": run_name, "start": _v3(start), "yaw": yaw, "inputs": kept, "first": first, "ticks": rows}


func _apply(p: Variant, e: Array) -> void:
	match String(e[1]):
		"move":
			p.move_dir = Vector2(float(e[2]), float(e[3]))
		"sprint":
			p.set_sprint(int(e[2]) != 0)
		"jump":
			p.do_jump()
		"crouch":
			p.toggle_crouch()
		"prone":
			p.toggle_prone()
		"yaw":
			p.aim_yaw = float(e[2])
		_:
			_fail("unknown input %s" % str(e))


func _row(p: Variant) -> Array:
	var g: Vector3 = p.global_position
	var v: Vector3 = p.velocity
	var on: bool = p.is_on_floor()
	var n: Vector3 = p.get_floor_normal() if on else Vector3.ZERO
	return [g.x, g.y, g.z, v.x, v.y, v.z, 1 if on else 0, n.x, n.y, n.z, int(p.stance), 1 if p.sprinting else 0]


# ---------------------------------------------------------------- helpers

func _physics_server() -> String:
	var setting := str(ProjectSettings.get_setting("physics/3d/physics_engine"))
	var space := PhysicsServer3D.space_create()
	PhysicsServer3D.space_set_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS, 0.02)
	var kept := is_equal_approx(PhysicsServer3D.space_get_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS), 0.02)
	PhysicsServer3D.free_rid(space)
	return "%s: %s" % [setting, "GodotPhysics3D" if kept else "Jolt Physics"]


static func _v3(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


func _write_js(dir: String, file_name: String, what: String, data: Dictionary) -> void:
	var text := "// GENERATED by tools/match/make_match_data.gd from the Godot game: %s.\n" % what
	text += "// Do not edit: run the generator again (its header says how).\n"
	text += "export default " + _json(data, "") + ";\n"
	_store(dir, file_name, text)


func _write_json(dir: String, file_name: String, data: Dictionary, decimals: int = -1) -> void:
	_store(dir, file_name, _json(data, "", decimals) + "\n")


func _store(dir: String, file_name: String, text: String) -> void:
	DirAccess.make_dir_recursive_absolute(dir)
	var f := FileAccess.open(dir.path_join(file_name), FileAccess.WRITE)
	if f == null:
		_fail("cannot write %s: %s" % [file_name, error_string(FileAccess.get_open_error())])
		return
	f.store_string(text)
	f.close()
	print("make_match_data wrote ", file_name)


## JSON, one line per list of plain values (a vector, a tick row). Floats in full precision, but the tick
## rows (under "first" and "ticks") rounded to `decimals` places when given: a micrometre and a micrometre
## per second, far under the room's tolerance, and a third of the size. Inputs, starts and yaws stay exact.
static func _json(v: Variant, indent: String, decimals: int = -1, rounding: bool = false) -> String:
	var inner := indent + "\t"
	if v is Dictionary:
		var d: Dictionary = v
		if d.is_empty():
			return "{}"
		var parts := PackedStringArray()
		for k: Variant in d:
			var row_key := str(k) == "first" or str(k) == "ticks"
			parts.append(inner + JSON.stringify(str(k)) + ": " + _json(d[k], inner, decimals, rounding or row_key))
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
				parts.append(_plain(e, decimals if rounding else -1))
			return "[" + ", ".join(parts) + "]"
		for e: Variant in a:
			parts.append(inner + _json(e, inner, decimals, rounding))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return _plain(v, decimals if rounding else -1)


static func _plain(v: Variant, decimals: int) -> String:
	if v is float and decimals >= 0:
		var t := String.num(v, decimals)
		return "0" if t == "-0" else t
	return JSON.stringify(v, "", false, true)
