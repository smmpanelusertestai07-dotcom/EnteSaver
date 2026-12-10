extends SceneTree
## unity/arena STEP 2b: the golden of arena.gd's safe zone, made by the real Godot game at the pin 19eeff1 (the
## worktree's own LoneWolfArena: arena.gd, map_builder.gd and round_rules.gd run as they are). One file, zone.json,
## read by the arena lane's Unity tests (Tests/Game/Arena/ArenaZoneTests.cs):
##   constants  arena.gd's ZONE_EDGE, ROUND_TIME, ZONE_HOLD, ZONE_SHRINK and ZONE_MIN, map_builder.gd's HX and HZ, the
##              physics tick; the built CARGO CAGE's zone_center, map_rect, zone_start_radius (RoundRules.zone_start_for,
##              offline) and obstacles (each Rect2 as [x, z, width, depth]).
##   finals     zone_final_for(1) offline on the built map: arena.gd's own _rng seeded with each seed, then the
##              function (a RandomNumberGenerator seeded with _rng.randi(), at most 16 spots of the hall's floor, each
##              checked against the obstacles grown by 1 m); "tries" is how many spots it drew (0: none was free, the
##              map's centre at y 0), from a replay of its draws here.
##   covered    the same with one obstacle over the whole hall: no spot is free.
##   bare       the same with no obstacles: the first spot.
##   fight      a counted fight's zone tick by tick: _reset_zone(), zone_final = zone_final_for(1) with the arena's
##              _rng seeded FIGHT_SEED, then each 1/60 s _physics_process's FIGHT lines for a counted match offline
##              (elapsed += delta, time_left -= delta) and _update_zone(delta), up to the tick the time-out comes
##              (time_left <= 0): a row at the first two ticks, every 60th, the tick before and the tick of each change
##              of zone_state, and the last: elapsed, time_left, stage(), stage_left(), zone_next(), zone_state,
##              zone_warning, zone_center, zone_radius, and the zone wall's scale and global position (_update_zone_mesh).
## The doubles the tests compare to the bit (the physics tick, zone_start_radius, and each row's elapsed, time_left,
## stage_left, zone_next and radius) are their IEEE-754 bits, 16 hex digits ("3ff8000000000000" is 1.5), as
## Goldens/Rules writes them: Godot's JSON reader (built_in_strtod, which the port's GodotJson keeps) reads the shortest
## decimal of 1/60 back two ulps low. The rest are plain JSON numbers: whole numbers and halves, and float32 values
## (vectors, rects), which any reader gets back exactly once they are rounded to float32.
## Godot space throughout: right-handed, -Z forward, Y up.
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --fixed-fps 60 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder: the game reads and may rewrite its saves there).
## The output folder is the only argument: no machine path is written into a committed file. The game's scripts are
## loaded at run time (load(), and make_motion_spot.gd: arena.gd without its match): a -s script is compiled before
## the autoloads exist, and the game's code names them.

const PIN := "19eeff1"
const SEEDS := [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27,
	28, 29, 30, 31, 4096, 65537, 4294967296, 1099511627783]
const FIGHT_SEED := 7

var arena_gd                            # the game's scripts (untyped: their constants are read by name)
var map_gd
var rules_gd
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_zone: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_zone FAIL: ", why)


func _here(file_name: String) -> String:
	return (get_script() as Script).resource_path.get_base_dir().path_join(file_name)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1:
		printerr("usage: godot --headless --fixed-fps 60 --path . -s make_zone.gd -- <out dir>")
		quit(2)
		return
	var out := args[0]
	arena_gd = load("res://scripts/arena.gd")
	map_gd = load("res://scripts/map_builder.gd")
	rules_gd = load("res://scripts/round_rules.gd")
	for s: Variant in [arena_gd, map_gd, rules_gd]:
		if not s is GDScript or not (s as GDScript).can_instantiate():
			_fail("a game script did not load")
			quit(1)
			return
	if Engine.physics_ticks_per_second != 60:
		_fail("physics_ticks_per_second is %d, the game runs 60" % Engine.physics_ticks_per_second)
	var holder := Node3D.new()
	holder.name = "Map"
	root.add_child(holder)
	var map: Variant = map_gd.new()
	map.build(holder)
	var a: Variant = (load(_here("make_motion_spot.gd")) as GDScript).new()
	a.name = "ZoneArena"
	a.map = map
	holder.add_child(a)
	a.obstacles = map.obstacles
	a.map_rect = map.map_rect
	a.zone_start_radius = rules_gd.zone_start_for(map.map_rect, map.zone_start_radius, false)
	a._build_zone()
	var dt := 1.0 / Engine.physics_ticks_per_second
	var g := {"pin": PIN, "godot": Engine.get_version_info().string, "space": "godot (right-handed, -Z forward, Y up)",
		"source": "scripts/arena.gd zone_final_for, _reset_zone, _update_zone, _update_zone_mesh, stage, stage_left, zone_next"}
	var rects := []
	for o: Rect2 in map.obstacles:
		rects.append([o.position.x, o.position.y, o.size.x, o.size.y])
	g["constants"] = {"ZONE_EDGE": arena_gd.ZONE_EDGE, "ROUND_TIME": arena_gd.ROUND_TIME, "ZONE_HOLD": arena_gd.ZONE_HOLD,
		"ZONE_SHRINK": arena_gd.ZONE_SHRINK, "ZONE_MIN": arena_gd.ZONE_MIN, "HX": map_gd.HX, "HZ": map_gd.HZ, "delta": _bits(dt),
		"zone_center": _v3(map.zone_center), "map_rect": [map.map_rect.position.x, map.map_rect.position.y,
		map.map_rect.size.x, map.map_rect.size.y], "zone_start_radius": _bits(a.zone_start_radius), "obstacles": rects}
	var mx: float = map_gd.HX - arena_gd.ZONE_EDGE - 1.0
	var mz: float = map_gd.HZ - arena_gd.ZONE_EDGE - 1.0
	var finals := []
	var tried := {}
	for s: int in SEEDS:
		var row := _final(a, s, mx, mz)
		tried[int(row.tries)] = true
		finals.append(row)
	if not (tried.has(1) and tried.keys().max() >= 2):
		_fail("the seeds do not show a first spot taken and one turned down: %s" % str(tried.keys()))
	g["finals"] = finals
	var map_obstacles: Array[Rect2] = map.obstacles
	var cover: Array[Rect2] = [Rect2(-60.0, -60.0, 120.0, 120.0)]
	a.obstacles = cover
	g["covered"] = {"obstacles": [[-60.0, -60.0, 120.0, 120.0]], "finals": [_final(a, 3, mx, mz), _final(a, 11, mx, mz)]}
	var none: Array[Rect2] = []
	a.obstacles = none
	g["bare"] = {"finals": [_final(a, 3, mx, mz), _final(a, 11, mx, mz)]}
	for c: Dictionary in g.covered.finals:
		if int(c.tries) != 0:
			_fail("a spot was free under the covering obstacle")
	for c: Dictionary in g.bare.finals:
		if int(c.tries) != 1:
			_fail("the first spot was not taken with no obstacles")
	a.obstacles = map_obstacles
	g["fight"] = _fight(a, dt)
	holder.queue_free()
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("zone.json"), FileAccess.WRITE)
	if f == null:
		_fail("cannot write zone.json: %s" % error_string(FileAccess.get_open_error()))
		quit(1)
		return
	f.store_string(_json(g, "") + "\n")
	f.close()
	print("make_zone wrote zone.json")
	quit(0)


## arena.gd's own zone_final_for(1) with its _rng seeded `s` (offline: the round is not used), and how many spots it
## drew (a replay of its draws: the same RandomNumberGenerator calls).
func _final(a: Variant, s: int, mx: float, mz: float) -> Dictionary:
	a._rng.seed = s
	var p: Vector3 = a.zone_final_for(1)
	var outer := RandomNumberGenerator.new()
	outer.seed = s
	var rng := RandomNumberGenerator.new()
	rng.seed = outer.randi()
	var tries := 0
	var replay := Vector3(a.map.zone_center.x, 0.0, a.map.zone_center.z)
	for i in 16:
		var q := Vector3(rng.randf_range(-mx, mx), 0.0, rng.randf_range(-mz, mz))
		var free := true
		for o: Rect2 in a.obstacles:
			if o.grow(1.0).has_point(Vector2(q.x, q.z)):
				free = false
				break
		if free:
			tries = i + 1
			replay = q
			break
	if replay != p:
		_fail("the replay of seed %d drew %s, zone_final_for %s" % [s, replay, p])
	return {"seed": s, "final": _v3(p), "tries": tries}


## A counted fight's zone, tick by tick (see the header), from zone_final_for(1) with _rng seeded FIGHT_SEED.
func _fight(a: Variant, dt: float) -> Dictionary:
	a.time_left = a.round_time()
	a._reset_zone()
	a._rng.seed = FIGHT_SEED
	a.zone_final = a.zone_final_for(1)
	var out := {"seed": FIGHT_SEED, "final": _v3(a.zone_final), "start": _row(a, 0)}
	var rows := []
	var last := {}
	var tick := 0
	while a.time_left > 0.0 and tick < 10000:
		var before: String = a.zone_state
		tick += 1
		a.elapsed += dt
		a.time_left -= dt
		a._update_zone(dt)
		var row := _row(a, tick)
		var changed: bool = a.zone_state != before
		if changed and not last.is_empty() and (rows.is_empty() or int(rows.back().tick) != int(last.tick)):
			rows.append(last)
		if tick <= 2 or tick % 60 == 0 or changed or a.time_left <= 0.0:
			rows.append(row)
		last = row
	if a.zone_state != "closed" or tick != 6601:
		_fail("the fight's zone did not close with the time-out at tick 6601 (%s at tick %d)" % [a.zone_state, tick])
	out["rows"] = rows
	return out


func _row(a: Variant, tick: int) -> Dictionary:
	var mesh: MeshInstance3D = a.get("_zone_mesh")
	return {"tick": tick, "elapsed": _bits(a.elapsed), "time_left": _bits(a.time_left), "stage": a.stage(),
		"stage_left": _bits(a.stage_left()), "zone_next": _bits(a.zone_next()), "state": a.zone_state,
		"warning": a.zone_warning, "center": _v3(a.zone_center), "radius": _bits(a.zone_radius),
		"mesh_scale": _v3(mesh.scale), "mesh_position": _v3(mesh.global_position)}


static func _v3(v: Vector3) -> Array:
	return [v.x, v.y, v.z]


## A double's IEEE-754 bits, 16 hex digits, most significant first (make_rules.gd F).
static func _bits(x: float) -> String:
	var b := PackedByteArray()
	b.resize(8)
	b.encode_double(0, x)
	b.reverse()
	return b.hex_encode()


## JSON with full double precision (shortest round trip) and one line per list of plain values (a vector, a rect),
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
