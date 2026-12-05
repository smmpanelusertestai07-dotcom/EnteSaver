extends SceneTree
## unity/arena STEP 1a: the goldens of the TRAINING GROUND, made by the real Godot game at the pin 19eeff1
## (the worktree's own LoneWolfArena: player.gd, fighter.gd, map_builder.gd and arena.gd run as they are).
## Four files, read by the arena lane's Unity tests:
##   motion_vectors.json  fighter.gd's movement: its constants, the body's CharacterBody3D settings, the
##                    stage's boxes, and a Player driven by fixed input (walk, run, sprint, crouch, prone,
##                    jumps, a stop, a turn, a wall slide, an inside corner, a wall's end, a stand-up under
##                    a low roof, steps up and down) on a flat floor: its feet, velocity, floor contact,
##                    stance and sprint after every physics tick (60 a second). The inputs are data: a test
##                    replays them. THE SAME VECTORS check the Unity client's engine-free FighterMotion (C#)
##                    and the match server's port of it (JS): both step from each run's "first" row with its
##                    inputs ("input_kinds" says what each one does) and compare every tick's row.
##                    Each run's "expect" (here only) asserts what the run was built to show: a stage or
##                    input that no longer meets it stops the script instead of writing a golden that
##                    shows nothing.
##   camera.json      player.gd's camera and look: its constants, the LOOK table with look_travel() and
##                    sens_gain() samples, and where the camera stands for known poses (yaw, pitch, stance,
##                    a pitch past the limits, the spring arm against the floor, ADS).
##   greybox.json     map_builder.gd's shell as the box colliders it makes (the floor, the outer walls, the
##                    spawn alcoves' walls, ceilings and the lintels over their mouths), the spawns and their
##                    yaws, the map's name, rect and zone, the sun and the background colour.
##   dummy_spot.json  arena.gd's dummy_spot() for spawn A (DUMMY_DISTS, DUMMY_SIDES): on the real map, and on
##                    the greybox shell alone (what the Unity greybox must give until the real map comes).
## Godot space throughout: right-handed, -Z forward, Y up, radians (GodotSpace converts in the tests).
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## The output folder is the only argument: no machine path is written into a committed file. Always with
## --fixed-fps 60 (the committed goldens were made so; every such run gives the same bytes): the motion is
## recorded per physics tick and comes out the same without it, but the camera rig's lerps settle over
## frames, and with other frame times their last float bits differ (by under 0.01 mm).
## The game's scripts are loaded only at run time (load(), and make_motion_shell.gd / make_motion_spot.gd):
## a -s script is compiled before the autoloads exist, and the game's code names them (Game, Audio, Guard).

const PIN := "19eeff1"
const TICKS := 60                       # one second of physics ticks per run
const SETTLE := 10                      # idle ticks after each reset: every run starts on its floor, at rest
const YAW := 0.6                        # a yaw off the axes: a swapped sign shows in x and in z
const START := Vector3(-30.0, 0.0, 30.0)        # the open runs (well away from the wall and the steps)
const CAM_AT := Vector3(-30.0, 0.0, -30.0)      # the camera poses (open floor all round)
const ROW_COLUMNS := ["x", "y", "z", "vx", "vy", "vz", "floor", "stance", "sprint"]

## The flat floor and the pieces the wall, corner, roof and step runs meet: [name, centre, size] (boxes on
## LAYER_WORLD, far enough apart that no run meets a piece meant for another).
const STAGE := [
	["floor", Vector3(0.0, -1.0, 0.0), Vector3(200.0, 2.0, 200.0)],
	["wall", Vector3(20.5, 1.5, 0.0), Vector3(1.0, 3.0, 20.0)],
	["step_0.10", Vector3(5.0, 0.05, -30.0), Vector3(6.0, 0.1, 3.0)],
	["step_0.12", Vector3(5.0, 0.06, -35.0), Vector3(6.0, 0.12, 3.0)],
	["step_0.14", Vector3(5.0, 0.07, -40.0), Vector3(6.0, 0.14, 3.0)],
	["step_0.25", Vector3(5.0, 0.125, -45.0), Vector3(6.0, 0.25, 3.0)],
	["ledge_0.30", Vector3(5.0, 0.15, -55.0), Vector3(6.0, 0.3, 3.0)],
	["ledge_1.00", Vector3(5.0, 0.5, -60.0), Vector3(6.0, 1.0, 3.0)],
	# an inside corner: two walls that overlap where they meet, as the map's walls do
	["corner_x", Vector3(40.0, 1.5, 40.5), Vector3(10.0, 3.0, 1.0)],
	["corner_z", Vector3(45.5, 1.5, 35.5), Vector3(1.0, 3.0, 11.0)],
	# a low roof, 1.4 m clear: a crouch (1.25 m) goes under it, a stand-up there is refused (set_stance)
	["roof", Vector3(-51.0, 1.55, 0.0), Vector3(2.0, 0.3, 4.0)],
]

## The runs: inputs are [tick, kind, args...], applied just before that tick's _physics_process, in order:
## "move" x y (move_dir), "sprint" 0/1 (set_sprint), "jump" (do_jump), "crouch" (toggle_crouch),
## "prone" (toggle_prone), "yaw" a (aim_yaw: the look). "start" and "yaw" default to START and YAW.
## "expect" (not written out): [tick, column, low, high], what the run must show (a row's value in range).
const RUNS := [
	{"name": "walk", "inputs": [[0, "move", 0.0, 0.4]]},            # a light push walks: WALK_SPEED * 0.4 / 0.45
	{"name": "walk_diagonal", "inputs": [[0, "move", 0.25, 0.25]]},
	{"name": "creep", "inputs": [[0, "move", 0.0, 0.1]]},           # just past the 0.08 dead zone
	{"name": "dead_zone", "inputs": [[0, "move", 0.0, 0.06]]},      # inside it: no motion
	{"name": "run", "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "run_spawn_a_yaw", "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},   # spawn A's yaw: along +X
	{"name": "strafe_left", "inputs": [[0, "move", -1.0, 0.0]]},
	{"name": "run_back", "inputs": [[0, "move", 0.0, -1.0]]},
	{"name": "run_overlong", "inputs": [[0, "move", 0.9, 0.9]]},    # a stick past 1: limit_length
	{"name": "sprint", "inputs": [[0, "sprint", 1], [0, "move", 0.0, 1.0]]},
	{"name": "sprint_sideways", "inputs": [[0, "sprint", 1], [0, "move", 1.0, 0.0]]},  # sprint drops: a run
	{"name": "crouch", "inputs": [[0, "crouch"], [0, "move", 0.0, 1.0]]},
	{"name": "prone", "inputs": [[0, "prone"], [0, "move", 0.0, 1.0]]},
	{"name": "stop", "inputs": [[0, "move", 0.0, 1.0], [30, "move", 0.0, 0.0]]},
	{"name": "jump", "inputs": [[0, "jump"]]},
	{"name": "run_jump", "inputs": [[0, "move", 0.0, 1.0], [20, "jump"]]},
	{"name": "air_turn", "inputs": [[0, "move", 0.0, 1.0], [20, "jump"], [21, "move", 1.0, 0.0]]},
	{"name": "jump_from_crouch", "inputs": [[0, "crouch"], [5, "jump"], [10, "jump"]]},   # the first stands up
	# a quarter turn left while running: the stick goes with the look, the velocity follows by move_toward
	{"name": "turn", "inputs": [[0, "move", 0.0, 1.0], [30, "yaw", YAW + PI * 0.5]],
		"expect": [[59, "vx", -3.81, -3.78], [59, "vz", 2.58, 2.61]]},
	{"name": "wall_slide", "start": Vector3(18.5, 0.0, 4.0), "yaw": -PI * 0.25, "inputs": [[0, "move", 0.0, 1.0]]},
	# 30 degrees into the corner's x wall: it slides along that wall into the z wall and stays in the corner
	{"name": "corner_inside", "start": Vector3(42.5, 0.0, 39.2), "yaw": -PI * 2.0 / 3.0, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[20, "z", 39.62, 39.645], [20, "x", 43.3, 44.3], [59, "x", 44.62, 44.645], [59, "z", 39.62, 39.645]]},
	# 20 degrees into the wall's face, along it past its end: it slides along the face, then round the end
	{"name": "wall_end", "start": Vector3(19.4, 0.0, -8.0), "yaw": -0.35, "inputs": [[0, "move", 0.0, 1.0]],
		"expect": [[20, "x", 19.62, 19.645], [20, "z", -9.8, -8.8], [59, "x", 20.1, 21.0], [59, "z", -13.0, -11.5]]},
	# crouched under the roof, then a stand-up and a jump (which stands up first) are refused: no head room
	{"name": "stand_blocked", "start": Vector3(-52.9, 0.0, 0.0), "yaw": -PI * 0.5,
		"inputs": [[0, "crouch"], [0, "move", 0.0, 1.0], [42, "move", 0.0, 0.0], [42, "crouch"], [50, "jump"]],
		"expect": [[41, "stance", 1, 1], [41, "x", -52.0, -51.5], [59, "stance", 1, 1], [59, "x", -52.0, -51.5],
			[59, "y", -0.01, 0.01], [59, "floor", 1, 1]]},
	{"name": "step_0.10", "start": Vector3(0.0, 0.0, -30.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "step_0.12", "start": Vector3(0.0, 0.0, -35.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "step_0.14", "start": Vector3(0.0, 0.0, -40.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "step_0.25", "start": Vector3(0.0, 0.0, -45.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "ledge_0.30", "start": Vector3(6.0, 0.3, -55.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
	{"name": "ledge_1.00", "start": Vector3(6.0, 1.0, -60.0), "yaw": -PI * 0.5, "inputs": [[0, "move", 0.0, 1.0]]},
]

## The camera poses: [name, stance (Fighter.Stance key), yaw, pitch, ads]. aim_pitch is set as it is; the rig
## clamps it.
const POSES := [
	["stand_level", "STAND", -PI * 0.5, 0.0, false],
	["stand_up", "STAND", 0.6, 0.35, false],
	["crouch_down", "CROUCH", -2.4, -0.5, false],
	["prone", "PRONE", 1.9, -0.2, false],
	["pitch_past_min", "STAND", 0.0, -1.5, false],
	["spring_on_floor", "STAND", 0.0, 1.2, false],       # past PITCH_MAX; the spring arm meets the floor
	["ads", "STAND", 0.3, 0.1, true],
]

var fighter_gd                          # the game's scripts (untyped: their constants and static functions are
var player_gd                           # read by name)
var weapons_gd
var map_gd
var arena_gd
var _failed := false


func _initialize() -> void:
	_run()


func _fail(why: String) -> void:
	_failed = true
	printerr("make_motion FAIL: ", why)


func _here(file_name: String) -> String:
	return (get_script() as Script).resource_path.get_base_dir().path_join(file_name)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	# One synchronous navigation map update per physics frame: the game's asynchronous ones run on another
	# thread, and one begun before a bake could land after it without the baked mesh.
	NavigationServer3D.map_set_use_async_iterations(root.get_world_3d().navigation_map, false)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --path . -s make_motion.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	fighter_gd = load("res://scripts/fighter.gd")
	player_gd = load("res://scripts/player.gd")
	weapons_gd = load("res://scripts/weapons.gd")
	map_gd = load("res://scripts/map_builder.gd")
	arena_gd = load("res://scripts/arena.gd")
	for s: Variant in [fighter_gd, player_gd, weapons_gd, map_gd, arena_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	var head := {"pin": PIN, "godot": Engine.get_version_info().string, "space": "godot (right-handed, -Z forward, Y up, radians)"}
	var maps := await _map_goldens(head)
	var motion := await _motion_goldens(head)
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	_write(out, "greybox.json", maps[0])
	_write(out, "dummy_spot.json", maps[1])
	_write(out, "motion_vectors.json", motion[0])
	_write(out, "camera.json", motion[1])
	quit(1 if _failed else 0)


# ---------------------------------------------------------------- the map: greybox shell and dummy_spot

func _map_goldens(head: Dictionary) -> Array:
	var holder := Node3D.new()
	holder.name = "Map"
	root.add_child(holder)
	var map: Variant = (load(_here("make_motion_shell.gd")) as GDScript).new()
	map.build(holder)
	var boxes := []
	var ceiling := Vector3(map_gd.AL_D + 0.4, 0.3, map_gd.AL_HW * 2.0 + 0.4)
	var lintel := Vector3(0.4, map_gd.WALL_H - map_gd.AL_H, map_gd.AL_HW * 2.0 + 0.4)
	var count := {"floor": 0, "wall": 0, "alcove_ceiling": 0, "lintel": 0}
	for r: Array in map.rows:
		var part: String = r[0]
		var size: Vector3 = r[1]
		var xf: Transform3D = r[2]
		var kind := ""
		if part == "floor" or part == "wall":
			kind = part
		elif part == "shell" and size == ceiling:
			kind = "alcove_ceiling"
		elif part == "shell" and size == lintel:
			kind = "lintel"
		if kind == "":
			continue                 # columns, the roll-up doors, the fire cabinets, the layout's pieces
		var yaw := xf.basis.get_euler().y
		if not xf.basis.is_equal_approx(Basis(Vector3.UP, yaw)):
			_fail("a %s collider is not turned about Y only" % kind)
		count[kind] += 1
		boxes.append({"kind": kind, "center": _v3(xf.origin), "size": _v3(size), "yaw": yaw})
	if count != {"floor": 3, "wall": 12, "alcove_ceiling": 2, "lintel": 2}:
		_fail("the shell's colliders changed: %s" % str(count))
	var sun: DirectionalLight3D = map.sun
	var bg: Color = map.env.environment.background_color
	var greybox := head.duplicate()
	greybox["source"] = "scripts/map_builder.gd (MapBuilder.build: _floor, _shell_half, _wall_run, _collider; _build_environment)"
	greybox["constants"] = {"HX": map_gd.HX, "HZ": map_gd.HZ, "WALL_H": map_gd.WALL_H, "BAY": map_gd.BAY,
		"AL_D": map_gd.AL_D, "AL_HW": map_gd.AL_HW, "AL_H": map_gd.AL_H, "ZONE_START_R": map_gd.ZONE_START_R}
	greybox["map_name"] = map.map_name
	var rect: Rect2 = map.map_rect
	greybox["map_rect"] = [rect.position.x, rect.position.y, rect.size.x, rect.size.y]
	greybox["spawn_a"] = _v3(map.spawn_a)
	greybox["spawn_a_yaw"] = map.spawn_a_yaw
	greybox["spawn_b"] = _v3(map.spawn_b)
	greybox["spawn_b_yaw"] = map.spawn_b_yaw
	greybox["zone_center"] = _v3(map.zone_center)
	greybox["zone_start_radius"] = map.zone_start_radius
	greybox["sun"] = {"rotation_degrees": _v3(sun.rotation_degrees), "direction": _v3(-sun.global_basis.z),
		"energy": sun.light_energy, "color": [sun.light_color.r, sun.light_color.g, sun.light_color.b], "shadow": sun.shadow_enabled}
	greybox["background"] = [bg.r, bg.g, bg.b]
	greybox["box_note"] = "center and size in metres, yaw about +Y (radians); every box is a collider on LAYER_WORLD"
	greybox["boxes"] = boxes

	# dummy_spot() on the real map: its navigation baked as arena.gd bakes it (on the main thread here).
	var nav: NavigationRegion3D = map.nav
	var nm_settings := nav.navigation_mesh.duplicate() as NavigationMesh
	var real_spot := await _dummy_spot(map, holder, nav)
	# ... and on the shell alone: the same boxes under a navigation region with the map's own bake settings.
	holder.queue_free()
	await physics_frame
	await physics_frame
	var grey := Node3D.new()
	grey.name = "Greybox"
	root.add_child(grey)
	var region := NavigationRegion3D.new()
	nm_settings.clear()
	region.navigation_mesh = nm_settings
	grey.add_child(region)
	for b: Dictionary in boxes:
		_box(region, _vec(b.center), _vec(b.size), float(b.yaw))
	var shell: Variant = map_gd.new()    # (not built: only its spawns and its empty barrier list are read)
	var grey_spot := await _dummy_spot(shell, grey, region)
	grey.queue_free()
	await physics_frame
	await physics_frame
	var dummy := head.duplicate()
	dummy["source"] = "scripts/arena.gd dummy_spot() (DUMMY_DISTS, DUMMY_SIDES, closest_nav_point), for spawn A"
	dummy["DUMMY_DISTS"] = arena_gd.DUMMY_DISTS
	dummy["DUMMY_SIDES"] = arena_gd.DUMMY_SIDES
	dummy["EYE_HEIGHT"] = fighter_gd.EYE_HEIGHT
	dummy["spawn_a"] = _v3(map.spawn_a)
	dummy["spawn_a_yaw"] = map.spawn_a_yaw
	dummy["map"] = real_spot
	dummy["greybox"] = grey_spot
	return [greybox, dummy]


## arena.gd's own dummy_spot() over the navigation region `nav` (baked here) of the world `holder` is in.
func _dummy_spot(map: Variant, holder: Node3D, nav: NavigationRegion3D) -> Dictionary:
	var rid := nav.get_navigation_map()
	# The region's polygons go into the map's next update on this thread too (not on a worker thread).
	NavigationServer3D.region_set_use_async_iterations(nav.get_rid(), false)
	nav.bake_navigation_mesh(false)
	# Ready once the map holds only this region and stands on its baked floor at spawn A (the alcove floor,
	# in both worlds); at most 30 s.
	var until := Time.get_ticks_msec() + 30000
	var ready := false
	var at_spawn := Vector3.INF
	while not ready and Time.get_ticks_msec() < until:
		await physics_frame
		if NavigationServer3D.map_get_iteration_id(rid) > 0 and NavigationServer3D.map_get_regions(rid).size() == 1:
			at_spawn = NavigationServer3D.map_get_closest_point(rid, map.spawn_a)
			ready = Vector2(at_spawn.x - map.spawn_a.x, at_spawn.z - map.spawn_a.z).length() <= 0.6
	if not ready:
		_fail("the navigation map was not ready (%d regions, %d polygons baked, closest point to spawn A %s)" % [
			NavigationServer3D.map_get_regions(rid).size(), nav.navigation_mesh.get_polygon_count(), at_spawn])
	var a: Variant = (load(_here("make_motion_spot.gd")) as GDScript).new()
	a.name = "SpotArena"
	a.map = map
	holder.add_child(a)
	a.nav_map = rid
	a.zone_center = map.zone_center
	var spot: Vector3 = a.dummy_spot()
	# which candidate it was (side, dist), or -1 / -1 for the centre bay's fallback
	var which := [-1, -1]
	var from: Vector3 = map.spawn_a
	var ahead := Vector3(0, 0, -1).rotated(Vector3.UP, float(map.spawn_a_yaw))
	for side: float in arena_gd.DUMMY_SIDES:
		for dist: float in arena_gd.DUMMY_DISTS:
			var want := from + ahead.rotated(Vector3.UP, deg_to_rad(side)) * dist
			if int(which[0]) == -1 and Vector2(spot.x - want.x, spot.z - want.z).length() <= 0.35:
				which = [side, dist]
	a.queue_free()
	return {"spot": _v3(spot), "side_deg": which[0], "dist": which[1]}


# ---------------------------------------------------------------- the Player: movement and camera

func _motion_goldens(head: Dictionary) -> Array:
	await process_frame                 # (built between physics ticks, as a scene loads)
	var stage := Node3D.new()
	stage.name = "Stage"
	root.add_child(stage)
	var stage_rows := []
	for s: Array in STAGE:
		_box(stage, s[1], s[2], 0.0)
		stage_rows.append({"name": s[0], "center": _v3(s[1]), "size": _v3(s[2])})
	var p: Variant = player_gd.new()
	p.name = "Player"
	stage.add_child(p)
	p.global_position = START
	p.setup_fighter("default", weapons_gd.DEFAULT_PICK)
	await physics_frame
	await physics_frame
	var factor: float = weapons_gd.move_mult(p.weapon().def)
	var motion := head.duplicate()
	motion["source"] = "scripts/fighter.gd (constants, setup_fighter, move_speed, set_stance, _physics_process) and scripts/player.gd (the input API)"
	var consts := {}
	for key: String in ["GRAVITY", "JUMP_V", "RUN_SPEED", "SPRINT_SPEED", "WALK_SPEED", "CROUCH_SPEED", "PRONE_SPEED",
			"KNOCK_SPEED", "ADS_MULT", "HEAL_MULT", "EYE_HEIGHT", "CROUCH_EYE", "PRONE_EYE", "STAND_HEIGHT",
			"CROUCH_HEIGHT", "PRONE_HEIGHT", "STANCE_TIME", "FALL_SAFE", "FALL_DMG_PER_M", "LAYER_WORLD",
			"LAYER_BODY", "LAYER_SHIELD"]:
		consts[key] = fighter_gd.get(key)
	motion["constants"] = consts
	motion["body"] = {"collision_layer": p.collision_layer, "collision_mask": p.collision_mask,
		"floor_snap_length": p.floor_snap_length, "floor_max_angle_deg": rad_to_deg(p.floor_max_angle),
		"safe_margin": p.safe_margin, "max_slides": p.max_slides, "wall_min_slide_angle_deg": rad_to_deg(p.wall_min_slide_angle),
		"floor_stop_on_slope": p.floor_stop_on_slope, "floor_constant_speed": p.floor_constant_speed,
		"floor_block_on_wall": p.floor_block_on_wall, "slide_on_ceiling": p.slide_on_ceiling,
		"motion_mode": p.motion_mode, "up_direction": _v3(p.up_direction)}
	motion["weapon"] = {"id": weapons_gd.DEFAULT_PICK, "class": String(p.weapon().def.get("class", "")), "move_mult": factor}
	if factor != 1.0:
		_fail("the default pick's move_mult is %s: the runs need the rifle's 1.0" % factor)
	motion["physics_ticks_per_second"] = Engine.physics_ticks_per_second
	motion["physics_engine"] = _physics_server()
	motion["step_source"] = "fighter.gd at the pin: _physics_process (the living fighter's movement lines), move_speed(), set_stance() (its head-room ray), reset_for_round(); player.gd: do_jump, toggle_crouch, toggle_prone, set_sprint"
	motion["stage"] = stage_rows
	motion["stage_note"] = "boxes on LAYER_WORLD, not turned: center and size in metres; the floor's top is y = 0"
	motion["input_note"] = "inputs: [tick, kind, args...], applied in order just before physics tick `tick`; then fighter.gd's _physics_process runs that tick with the player's own state (aim_yaw = the run's yaw until a \"yaw\" input)"
	motion["input_kinds"] = {
		"move": "x y: move_dir = Vector2(x, y), the stick (x right, y forward); it stays until the next move",
		"sprint": "on (0 / 1): set_sprint(on): sprinting = on and stance == STAND and not ads and not healing and not firing; the tick drops it again while the stick is under 0.3 or not forward",
		"jump": "do_jump(): want_jump = true; the next tick on the floor jumps, or from a crouch or prone stands up instead (set_stance); every tick clears it",
		"crouch": "toggle_crouch(): set_stance(STAND if stance == CROUCH else CROUCH); a stance taller than the capsule needs head room (a ray up from the capsule's top - 0.1 m, 0.15 m past the new height, against LAYER_WORLD) or nothing changes",
		"prone": "toggle_prone(): set_stance(STAND if stance == PRONE else PRONE), with the same head room",
		"yaw": "a: aim_yaw = a (radians), the look the stick moves along",
	}
	motion["row_columns"] = ROW_COLUMNS
	motion["row_note"] = "first: after %d idle ticks at the run's start (the state a replay starts from); ticks[i]: after physics tick i, whose inputs came just before it; floor = is_on_floor(), stance = Fighter.Stance (0 STAND, 1 CROUCH, 2 PRONE), sprint = sprinting" % SETTLE
	var runs := []
	for run: Dictionary in RUNS:
		runs.append(await _drive(p, run))
	motion["runs"] = runs
	var camera := head.duplicate()
	camera["source"] = "scripts/player.gd (constants, _build_camera, _process's camera, look_travel, sens_gain) and scripts/fighter.gd eye_height()"
	var cam_consts := {}
	for key: String in ["CAM_HEIGHT", "CAM_SHOULDER", "CAM_RAISE", "CAM_DIST", "CAM_RADIUS", "CAM_MASK", "HEAD_CLEAR",
			"FADE_DIST", "COVER_GAP", "ADS_DIST", "FOV_HIP", "PITCH_MIN", "PITCH_MAX", "AIR_LOOK_RETURN",
			"BODY_TURN_RATE", "BODY_TURN_MAX", "FACE_RUN_DELAY", "MOVE_FACE_MIN", "HEAD_FOLLOW", "RECOIL_KEEP"]:
		cam_consts[key] = player_gd.get(key)
	camera["constants"] = cam_consts
	var sphere: SphereShape3D = p.spring.shape
	camera["rig"] = {"spring_margin": p.spring.margin, "camera_near": p.camera.near, "camera_far": p.camera.far,
		"spring_collision_mask": p.spring.collision_mask, "sphere_radius": sphere.radius}
	camera["LOOK"] = player_gd.LOOK
	var travel := []
	for d: float in [0.0, 0.04, 0.0833, 0.1, 0.2, 0.347, 0.4, 0.521, 0.6, 0.729, 1.0, 1.5]:
		travel.append([d, player_gd.look_travel(d)])
	camera["look_travel"] = travel
	var gains := []
	for v: float in [-10.0, 0.0, 65.0, 100.0, 200.0, 250.0]:
		gains.append([v, player_gd.sens_gain(v)])
	camera["sens_gain"] = gains
	var poses := []
	for pose: Array in POSES:
		poses.append(await _pose(p, pose))
	camera["pose_note"] = "feet at CAM_AT on an open floor; values after 2.5 s still (the rig's lerps settled); pivot = the spring's position in the pitch node"
	camera["poses"] = poses
	# The body's capsule in each stance (set_stance), measured last: a stance change moves the capsule's shape.
	var stances := {}
	for key: String in ["STAND", "CROUCH", "PRONE"]:
		p.set_stance(fighter_gd.Stance[key], true)
		stances[key] = {"value": fighter_gd.Stance[key], "capsule_radius": p._capsule.radius,
			"capsule_height": p._capsule.height, "collider_y": p._collider.position.y, "eye_height": p.eye_height()}
	motion["body"]["stances"] = stances
	stage.queue_free()
	return [motion, camera]


## One run: reset (as a new round does), SETTLE idle ticks, then TICKS ticks with the run's inputs.
func _drive(p: Variant, run: Dictionary) -> Dictionary:
	var start: Vector3 = run.get("start", START)
	var yaw: float = run.get("yaw", YAW)
	p.reset_for_round(start, yaw)
	var settle := []
	for i in SETTLE:
		await physics_frame
		settle.append([p.global_position, p.velocity, p.is_on_floor()])
	if not p.is_on_floor():
		_fail("run %s: not on the floor after settling: %s" % [run.name, str(settle)])
	var first := _row(p)
	var rows := []
	for t in TICKS:
		await physics_frame           # tick t starts: the state is the end of tick t - 1
		if t > 0:
			rows.append(_row(p))
		for e: Array in run.inputs:
			if int(e[0]) == t:
				_apply(p, e)
	await physics_frame
	rows.append(_row(p))
	for e: Array in run.get("expect", []):
		var v := float(rows[int(e[0])][ROW_COLUMNS.find(String(e[1]))])
		if v < float(e[2]) or v > float(e[3]):
			_fail("run %s: %s after tick %d is %s, not in [%s, %s]" % [run.name, e[1], e[0], v, e[2], e[3]])
	return {"name": run.name, "start": _v3(start), "yaw": yaw, "inputs": run.inputs, "first": first, "ticks": rows}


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
	return [g.x, g.y, g.z, v.x, v.y, v.z, 1 if p.is_on_floor() else 0, int(p.stance), 1 if p.sprinting else 0]


## One camera pose: the feet at CAM_AT, the stance, the aim, ADS; the rig's lerps settle, then the numbers.
func _pose(p: Variant, pose: Array) -> Dictionary:
	p.reset_for_round(CAM_AT, float(pose[2]))
	p.set_stance(fighter_gd.Stance[pose[1]], true)
	p.aim_pitch = float(pose[3])
	if bool(pose[4]):
		p.toggle_ads()
	await create_timer(2.5).timeout
	var cam: Camera3D = p.camera
	var spring: SpringArm3D = p.spring
	var rig: Node3D = p.rig
	var out := {"name": pose[0], "stance": pose[1], "yaw": pose[2], "pitch": pose[3], "ads": p.ads,
		"feet": _v3(p.global_position), "head": _v3(rig.global_position), "pivot": _v3(spring.position),
		"spring_length": spring.spring_length, "hit_length": spring.get_hit_length(),
		"camera": _v3(cam.global_position), "forward": _v3(-cam.global_basis.z), "up": _v3(cam.global_basis.y),
		"fov": cam.fov}
	if bool(pose[4]):
		out["ads_fov"] = float(p.weapon().def.ads_fov)
		p.toggle_ads()
	return out


# ---------------------------------------------------------------- helpers

func _box(parent: Node, center: Vector3, size: Vector3, yaw: float) -> void:
	var body := StaticBody3D.new()
	body.collision_layer = int(fighter_gd.LAYER_WORLD)
	body.collision_mask = 0
	var cs := CollisionShape3D.new()
	var bs := BoxShape3D.new()
	bs.size = size
	cs.shape = bs
	body.add_child(cs)
	body.transform = Transform3D(Basis(Vector3.UP, yaw), center)     # (placed before it enters the space)
	parent.add_child(body)


## The 3D physics server the runs ran on. The game leaves physics/3d/physics_engine at "DEFAULT"; which server
## that is shows in a space's contact recycle radius: Godot's own physics keeps one, Jolt ignores it.
func _physics_server() -> String:
	var setting := str(ProjectSettings.get_setting("physics/3d/physics_engine"))
	var space := PhysicsServer3D.space_create()
	PhysicsServer3D.space_set_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS, 0.02)
	var kept := is_equal_approx(PhysicsServer3D.space_get_param(space, PhysicsServer3D.SPACE_PARAM_CONTACT_RECYCLE_RADIUS), 0.02)
	PhysicsServer3D.free_rid(space)
	return "%s: %s" % [setting, "GodotPhysics3D" if kept else "Jolt Physics"]


static func _v3(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


static func _vec(a: Array) -> Vector3:
	return Vector3(float(a[0]), float(a[1]), float(a[2]))


func _write(dir: String, file_name: String, data: Dictionary) -> void:
	var f := FileAccess.open(dir.path_join(file_name), FileAccess.WRITE)
	if f == null:
		_fail("cannot write %s: %s" % [file_name, error_string(FileAccess.get_open_error())])
		return
	f.store_string(_json(data, "") + "\n")
	f.close()
	print("make_motion wrote ", file_name)


## JSON with full double precision (shortest round trip) and one line per list of plain values (a vector, a
## tick), so a diff shows what changed.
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
