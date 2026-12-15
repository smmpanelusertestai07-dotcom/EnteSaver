extends SceneTree
## unity/combat STEP 2: the goldens of the frag grenade, made by the real Godot game on main (the worktree's own
## LoneWolfArena: grenade.gd, fighter.gd and player.gd run as they are). One file, grenade.json, read by the combat
## lane's Unity tests (Tests/Core.Rules/Combat/GrenadeGoldenTests.cs, Tests/Game/Fighters/GrenadeTests.cs):
##   sources        the Godot files this golden runs
##   constants      grenade.gd's FUSE, RADIUS, MAX_DAMAGE, MIN_DAMAGE, fighter.gd's THROW_RELEASE, Weapons.blast_mult(),
##                  the project's gravity and the world's default damping (a RigidBody3D's)
##   blast          Grenade.blast_at(d) over distances d, and what it takes from a fighter through the vest
##                  (hit_points(blast_at(d), "body")); taken: a Bot's take_damage(blast_at(d), "body", ...) at full HP
##   launch         fighter.gd grenade_launch() of the Player standing at the origin (each stance, aims and velocities):
##                  its eye, its basis.x and aim_forward(), and the launch's [position, velocity]
##   aimed          _release_grenade's throw at a target point (the bots'): the grenade's linear_velocity
##   arc            player.gd grenade_arc() of that Player over a flat floor (its top at y 0): the points and arc_normal
##   flight         a Grenade (no thrower) let go over the floor at a launch's position and velocity: its place, its
##                  linear_velocity, whether it has bounced and its fuse after each physics tick, until it explodes
## Godot space throughout: right-handed, -Z forward, Y up, radians; GDScript floats are doubles, a Vector3's parts
## float32 (written as the doubles they are).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file.

const MAIN := "041233d"
const SOURCES := ["scripts/grenade.gd", "scripts/fighter.gd", "scripts/player.gd", "scripts/weapons.gd"]
const SEED := 20261211
const FLIGHT_MAX := 400

var grenade_gd
var fighter_gd
var player_gd
var bot_gd
var weapons_gd
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_grenade: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_grenade FAIL: ", why)


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_grenade.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	grenade_gd = load("res://scripts/grenade.gd")
	fighter_gd = load("res://scripts/fighter.gd")
	player_gd = load("res://scripts/player.gd")
	bot_gd = load("res://scripts/bot.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	for s: Variant in [grenade_gd, fighter_gd, player_gd, bot_gd, weapons_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	seed(SEED)
	var g := {"main": MAIN, "godot": Engine.get_version_info().string, "seed": SEED,
		"space": "godot (right-handed, -Z forward, Y up, radians)"}
	g["sources"] = SOURCES.duplicate()
	g["constants"] = {"FUSE": grenade_gd.FUSE, "RADIUS": grenade_gd.RADIUS, "MAX_DAMAGE": grenade_gd.MAX_DAMAGE,
		"MIN_DAMAGE": grenade_gd.MIN_DAMAGE, "THROW_RELEASE": fighter_gd.THROW_RELEASE,
		"blast_mult": weapons_gd.blast_mult(),
		"gravity": float(ProjectSettings.get_setting("physics/3d/default_gravity", 9.8)),
		"linear_damp": float(ProjectSettings.get_setting("physics/3d/default_linear_damp", 0.1)),
		"angular_damp": float(ProjectSettings.get_setting("physics/3d/default_angular_damp", 0.1)),
		"physics_ticks": int(ProjectSettings.get_setting("physics/common/physics_ticks_per_second", 60))}
	var stage := Node3D.new()
	stage.name = "GrenadeStage"
	root.add_child(stage)
	current_scene = stage                  # (fighter.gd puts grenades under the current scene)
	var floor := StaticBody3D.new()
	floor.collision_layer = fighter_gd.LAYER_WORLD
	floor.collision_mask = 0
	var cs := CollisionShape3D.new()
	var box := BoxShape3D.new()
	box.size = Vector3(400.0, 2.0, 400.0)
	cs.shape = box
	floor.add_child(cs)
	stage.add_child(floor)
	floor.global_position = Vector3(0.0, -1.0, 0.0)
	var p: Variant = player_gd.new()
	p.name = "Player"
	stage.add_child(p)
	p.global_position = Vector3.ZERO
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	p.reset_for_round(Vector3.ZERO, 0.0)
	var b: Variant = bot_gd.new()
	b.name = "Bot"
	stage.add_child(b)
	b.global_position = Vector3(-60.0, 0.0, 0.0)
	b.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	b.reset_for_round(Vector3(-60.0, 0.0, 0.0), 0.0)
	b.frozen = true
	for i in 4:
		await physics_frame
	p.set_process(false)
	p.set_physics_process(false)
	b.set_process(false)
	b.set_physics_process(false)
	g["blast"] = _blast(b)
	g["launch"] = _launches(p)
	g["aimed"] = _aimed(b)
	g["arc"] = _arcs(p)
	g["flight"] = await _flight(p)
	p.queue_free()
	b.queue_free()
	stage.queue_free()
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("grenade.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write grenade.json: %s" % error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_grenade wrote grenade.json")
	quit(0)


func _v(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


func _blast(b: Variant) -> Dictionary:
	var ds := []
	for i in 29:
		ds.append(i * 0.25)
	ds.append_array([0.1, 4.99, 5.01, 5.999, 6.0, 6.001, 6.5])
	var rows := []
	for d: float in ds:
		var amount: float = grenade_gd.blast_at(d)
		b.reset_for_round(Vector3(-60.0, 0.0, 0.0), 0.0)
		var taken: float = b.take_damage(amount, "body", null, Vector3(-60.0, 1.0, 0.0), "frag")
		rows.append([d, amount, b.hit_points(amount, "body"), taken, b.hp, b.last_hit_cause])
	b.reset_for_round(Vector3(-60.0, 0.0, 0.0), 0.0)
	return {"columns": ["d", "blast_at(d)", "hit_points(blast_at(d), body)", "taken (take_damage at full HP)", "hp after",
		"last_hit_cause"], "rows": rows}


func _launches(p: Variant) -> Array:
	var rows := []
	for s: int in [0, 1, 2]:
		for aim: Array in [[0.0, 0.0], [0.0, 0.35], [1.2, -0.2], [-2.5, 0.9], [3.0, -1.1]]:
			for vel: Vector3 in [Vector3.ZERO, Vector3(3.0, -1.0, -2.0)]:
				p.reset_for_round(Vector3(1.5, 0.0, -2.0), 0.0)
				p.set_stance(s, true)
				p.aim_yaw = float(aim[0])
				p.aim_pitch = float(aim[1])
				p.rotation.y = p.aim_yaw            # (fighter.gd _physics_process turns the body to the aim)
				p.velocity = vel
				var launch: Array = p.grenade_launch()
				rows.append({"stance": s, "aim_yaw": p.aim_yaw, "aim_pitch": p.aim_pitch, "velocity": _v(vel),
					"position": _v(p.global_position), "eye": _v(p.eye_position()), "right": _v(p.global_basis.x),
					"forward": _v(p.aim_forward()), "pos": _v(launch[0]), "vel": _v(launch[1])})
	p.reset_for_round(Vector3.ZERO, 0.0)
	p.velocity = Vector3.ZERO
	return rows


func _aimed(b: Variant) -> Array:
	var rows := []
	for target: Vector3 in [Vector3(-60.0, 0.0, -10.0), Vector3(-52.0, 0.0, 3.0), Vector3(-61.0, 2.0, -1.0),
			Vector3(-30.0, 0.0, -20.0), Vector3(-60.0, -3.0, -40.0)]:
		b.reset_for_round(Vector3(-60.0, 0.0, 0.0), 0.0)
		b.aim_yaw = 0.3
		b.aim_pitch = 0.1
		b.rotation.y = b.aim_yaw
		b.velocity = Vector3(1.0, 0.0, -1.0)
		b._throwing = true
		b._throw_target = target
		b._release_grenade()
		var gr: Variant = null
		for n: Node in current_scene.get_children():
			if n is RigidBody3D and "thrower" in n and n.thrower == b:
				gr = n
		if gr == null:
			_fail("the aimed throw made no grenade")
			return rows
		rows.append({"from_position": _v(b.global_position), "aim_yaw": b.aim_yaw, "aim_pitch": b.aim_pitch,
			"velocity": _v(b.velocity), "target": _v(target), "launch_pos": _v(gr.global_position),
			"gravity_scale": gr.gravity_scale, "vel": _v(gr.linear_velocity)})
		current_scene.remove_child(gr)
		gr.free()
	b.reset_for_round(Vector3(-60.0, 0.0, 0.0), 0.0)
	b.velocity = Vector3.ZERO
	return rows


func _arcs(p: Variant) -> Array:
	var rows := []
	for aim: Array in [[0.0, 0.0], [0.0, 0.4], [0.8, -0.3], [-1.6, 0.9], [2.4, -0.9]]:
		p.reset_for_round(Vector3.ZERO, 0.0)
		p.aim_yaw = float(aim[0])
		p.aim_pitch = float(aim[1])
		p.rotation.y = p.aim_yaw
		p.velocity = Vector3.ZERO
		var pts: PackedVector3Array = p.grenade_arc()
		var points := []
		for q: Vector3 in pts:
			points.append(_v(q))
		rows.append({"aim_yaw": p.aim_yaw, "aim_pitch": p.aim_pitch, "points": points, "normal": _v(p.arc_normal)})
	p.reset_for_round(Vector3.ZERO, 0.0)
	return rows


## A grenade (no thrower) let go far from the fighters at a launch's place and speed: each physics tick's state after
## it (rows[k]: after k + 1 ticks), as the next physics_frame sees it, until _explode frees it.
func _flight(p: Variant) -> Dictionary:
	p.reset_for_round(Vector3(40.0, 0.0, 0.0), 0.0)
	p.aim_yaw = 0.0
	p.aim_pitch = 0.25
	p.rotation.y = 0.0
	p.velocity = Vector3.ZERO
	var launch: Array = p.grenade_launch()
	p.reset_for_round(Vector3(40.0, 0.0, 60.0), 0.0)        # (out of the blast)
	await physics_frame
	var gr: Variant = grenade_gd.new()
	current_scene.add_child(gr)
	gr.global_position = launch[0]
	gr.linear_velocity = launch[1]
	var start := {"position": _v(gr.global_position), "linear_velocity": _v(gr.linear_velocity),
		"angular_velocity": _v(gr.angular_velocity), "mass": gr.mass, "gravity_scale": gr.gravity_scale,
		"linear_damp": gr.linear_damp, "angular_damp": gr.angular_damp, "fuse": gr._fuse}
	var rows := []
	var exploded := -1
	for k in FLIGHT_MAX:
		await physics_frame
		if not is_instance_valid(gr) or gr.is_queued_for_deletion() or not gr.is_physics_processing():
			exploded = k + 1
			break
		rows.append([k + 1, gr.global_position.x, gr.global_position.y, gr.global_position.z, gr.linear_velocity.x,
			gr.linear_velocity.y, gr.linear_velocity.z, gr._bounced, gr._fuse])
	if exploded < 0:
		_fail("the grenade never exploded")
	return {"start": start, "columns": ["tick", "x", "y", "z", "vx", "vy", "vz", "bounced", "fuse"], "rows": rows,
		"gone_at_tick": exploded}


## JSON with full double precision (shortest round trip) and one line per list of plain values (make_combat.gd _json).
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
