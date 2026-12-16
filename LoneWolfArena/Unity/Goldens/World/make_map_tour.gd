extends SceneTree
## Godot-made golden of the MAP TOUR's checks for the Unity port's world lane (PLAN 7: tests/shots_map.gd -> world):
## tests/shots_map.gd ("Map tour for CARGO CAGE") checks the map itself besides its screenshots: the zone's final
## circle is open floor, the bots' navigation mesh reaches every part of the map from spawn A (its paths and 60 random
## points), the mesh is one island, and the colliders' dump. This script builds the map with the game's own code at
## the pin (scripts/map_builder.gd build(), the navigation mesh baked as scripts/arena.gd bakes it) and runs the test's
## OWN functions on it: _nav_checks, _nav_overlay and _dump_colliders, with a stand-in for the autotest (its log_line,
## wait and shots_dir: scripts/autotest.gd) and one for the arena (its nav_map, as arena.gd _on_nav_baked sets it).
## It keeps every line the test prints, and the same values at full precision (worked out here with the test's own
## code, each one checked against the line the test printed), so that the Unity port's Tests/Game/World/
## ShotsMapTests.cs can run the same checks on the Unity map and compare.
## Not here (they need a fighter or a frame): the walks (the barrier in PREP and FIGHT, the crate steps, the ramp),
## MAPPERF's draw calls per graphics level, the views and the minimap's hotspot.
##
## Run it with Godot 4.7.2 on the world lane's worktree (its Godot files are the pin's), with the lane's own user
## folder (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_map_tour.gd -- <absolute output folder> <pin>
## It writes <output folder>/map_tour.json and nothing else (the colliders.json _dump_colliders writes goes to a
## folder of its own in the output folder, which is deleted; no user:// file). Compare it with the one here (`cmp`)
## and, when the pin moved and a source in meta.sources_sha256 changed, copy it over (PLAN 0.1: regenerate). Exit code
## 0: written and every self-check passed; 1: a self-check failed (each one printed as "[golden] FAIL"); 2: wrong
## arguments. Deterministic: the random points come from Godot's generator seeded with SEED, and a second run writes
## the same bytes.
##
## THE FILE. Godot space (right-handed, +Y up, -Z forward, metres). Numbers are rounded to 1e-6.
##   meta       the pin, Godot's version, the SHA-256 of the sources (the test, the two map scripts, fighter.gd for
##              LAYER_WORLD, the open container's collider file), SEED
##   verdict    the test's own: its fails counter after the three functions (0: every check passed on Godot's map)
##   lines      every line the test printed (autotest log_line), in order
##   zone       _nav_checks' first part, per radius (4 m, then 6 m): the circle's sample points (an 81 x 81 grid
##              over the square around zone_center, those inside radius - 0.05), how many are in an obstacle's
##              footprint (map_builder.gd obstacles), the fraction and the test's limit (0 at 4 m, 0.25 at 6 m)
##   paths      _nav_checks' second part, per target (in the test's order): its position, the path from spawn_a
##              (NavigationServer3D.map_get_path(nav_map, spawn_a, target, true)): the points, its length, its end,
##              and the test's verdict (more than one point, the end within 1.2 m of the target)
##   random     _nav_checks' last part: 60 random points (map_get_random_point(nav_map, 1, false), drawn here again
##              after seed(SEED)), each with the end of its path from spawn_a and whether it is within 0.8 m; and the
##              count of unreachable ones the test printed
##   islands    _nav_overlay: the baked mesh's polygons joined by their shared edges (vertex indices, as the test
##              joins them), per island its polygon count and area (largest first)
##   colliders  _dump_colliders: the box colliders under Navigation and Decor (with how many are disabled), the
##              obstacles and the cover points

const SOURCES := ["tests/shots_map.gd", "scripts/map_builder.gd", "scripts/map_kit.gd", "scripts/fighter.gd",
	"assets/props/container_open_colliders.json"]
const STEP := 0.000001
const SEED := 19
## shots_map.gd _nav_checks' targets (a local of the function, so a copy: each one's line in what the test printed
## must be the one worked out here, which also proves the copy is the test's).
const TARGETS := {
	"spawn_b": Vector3(23.0, 0.0, 0.0), "high_ground": Vector3(-5.2, 2.591, 1.0),
	"high_ground_far": Vector3(5.2, 2.591, -1.0), "bay_centre": Vector3.ZERO, "bay_north": Vector3(0.0, 0, -4.5),
	"bay_south": Vector3(0.0, 0, 4.5), "open_container_a": Vector3(-9.2, 0.12, -8.7),
	"open_container_b": Vector3(9.2, 0.12, 8.7), "sw_pocket": Vector3(-19.0, 0, 8.5), "ne_pocket": Vector3(19.0, 0, -8.5),
	"nw_pad": Vector3(-17.0, 0, -8.0), "north_lane": Vector3(0.0, 0, -9.0), "south_lane": Vector3(0.0, 0, 9.0),
	"behind_crates_a": Vector3(-13.8, 0, 0.0),
}
## The autotest's helpers the test calls (scripts/autotest.gd: log_line, wait, shots_dir).
const AT_SOURCE := """extends Node
var shots_dir := ""
var log_lines: PackedStringArray = []
func log_line(t: String) -> void:
	log_lines.append(t)
func wait(sec: float) -> void:
	await get_tree().create_timer(sec, true, false, true).timeout
"""
## The arena's navigation map (arena.gd: var nav_map := RID(); _on_nav_baked sets it).
const ARENA_SOURCE := """extends Node
var nav_map := RID()
"""

var out := ""
var pin := ""
var fails := 0


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: godot --headless --path <game> -s make_map_tour.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	out = args[0]
	pin = args[1].strip_edges()
	# (loaded at run time: an -s script compiles before the autoloads exist, and these read them)
	var MB: GDScript = load("res://scripts/map_builder.gd")
	var TOUR: GDScript = load("res://tests/shots_map.gd")
	_check(MB != null and TOUR != null, "scripts/map_builder.gd and tests/shots_map.gd load")
	if MB == null or TOUR == null:
		quit(1)
		return
	# ---- the map as arena.gd builds it, its navigation mesh baked as arena.gd bakes it (on a thread, bake_finished)
	var parent := Node3D.new()
	parent.name = "Arena"
	root.add_child(parent)
	var map: RefCounted = MB.new()
	map.call("build", parent)
	await physics_frame
	var nav: NavigationRegion3D = map.get("nav")
	var finished := [false]
	nav.bake_finished.connect(func() -> void: finished[0] = true)
	nav.bake_navigation_mesh(true)
	var waited := 0
	while not finished[0] and waited < 600:
		await process_frame
		waited += 1
	_check(finished[0], "the threaded bake (arena.gd's) finishes")
	# ---- the stand-ins and the test
	var tmp := out.path_join(".map_tour_tmp")
	DirAccess.make_dir_recursive_absolute(tmp)
	var at: Node = _stand_in(AT_SOURCE)
	at.set("shots_dir", tmp)
	root.add_child(at)
	var arena: Node = _stand_in(ARENA_SOURCE)
	arena.set("nav_map", nav.get_navigation_map())      # arena.gd _on_nav_baked
	root.add_child(arena)
	var tour: Variant = TOUR.new()
	tour.set("at", at)
	tour.set("arena", arena)
	tour.set("map", map)
	seed(SEED)
	await tour._nav_checks(map, arena)
	var overlay: Variant = tour._nav_overlay(map)
	if overlay is Node:
		(overlay as Node).free()
	tour._dump_colliders(map)
	var lines: PackedStringArray = at.get("log_lines")
	var data := {"meta": _meta(), "verdict": {"fails": int(tour.get("fails"))}, "lines": Array(lines)}
	_check(int(tour.get("fails")) == 0, "the test's own checks pass on Godot's map (fails = %d)" % int(tour.get("fails")))
	# ---- the same values at full precision, each checked against the line the test printed
	var nav_map: RID = nav.get_navigation_map()
	data["zone"] = _zone(map, lines)
	data["paths"] = _paths(map, nav_map, lines)
	data["random"] = _random(map, nav_map, lines)
	data["islands"] = _islands(nav.navigation_mesh, lines)
	data["colliders"] = _colliders(map, tmp, lines)
	DirAccess.remove_absolute(tmp)
	_check(not DirAccess.dir_exists_absolute(tmp), "the test's colliders.json folder is deleted")
	(tour as Node).free()
	at.free()
	arena.free()
	parent.free()
	# ---- the file
	var text := _json_text(data)
	for leak: String in ["<Object#", "<null>", "<EncodedObjectAsID", "<Freed Object>"]:
		_check(not text.contains(leak), "no Godot object text (%s) in map_tour.json" % leak)
	var back: Variant = JSON.parse_string(text)
	_check(back is Dictionary and JSON.stringify(back, "", true) == JSON.stringify(JSON.parse_string(JSON.stringify(data)), "", true),
		"map_tour.json parses back to the same data")
	var f := FileAccess.open(out.path_join("map_tour.json"), FileAccess.WRITE)
	_check(f != null, "map_tour.json can be written to the output folder")
	if f != null:
		f.store_string(text)
		f.close()
	print("[golden] map_tour.json: %d lines of the test, %d zone circles, %d paths, %d random points, %d island(s), %d boxes"
		% [lines.size(), data.zone.size(), data.paths.size(), (data.random.get("points", []) as Array).size(), data.islands.size(),
		int(data.colliders.get("boxes", -1))])
	if fails > 0:
		printerr("[golden] %d self-check(s) FAILED" % fails)
	quit(1 if fails > 0 else 0)


func _check(cond: bool, what: String) -> void:
	if not cond:
		fails += 1
		printerr("[golden] FAIL " + what)


func _stand_in(source: String) -> Node:
	var s := GDScript.new()
	s.source_code = source
	_check(s.reload() == OK, "a stand-in compiles")
	var n: Node = Node.new()
	n.set_script(s)
	return n


## The test printed `line` (exactly).
func _printed(lines: PackedStringArray, line: String) -> void:
	_check(lines.has(line), "the test printed: " + line)


# ---------------------------------------------------------------- values

func _f(x: float) -> float:
	var r := snappedf(x, STEP)
	return 0.0 if r == 0.0 else r          # never "-0"


func _v3(v: Vector3) -> Array:
	return [_f(v.x), _f(v.y), _f(v.z)]


func _meta() -> Dictionary:
	var sources := {}
	for s: String in SOURCES:
		sources[s] = FileAccess.get_sha256("res://" + s)
	return {"about": "Golden of tests/shots_map.gd's map checks (the zone's open centre, the navigation mesh's paths, "
		+ "random points and islands, the colliders' dump: the test's own _nav_checks, _nav_overlay and _dump_colliders "
		+ "run on the Godot map CARGO CAGE) for the Unity port's world lane, made by Goldens/World/make_map_tour.gd (its "
		+ "header says how to run it and what each part holds). Regenerate when the pin moves and a source below "
		+ "changed (PLAN 0.1).",
		"pin": pin, "godot": String(Engine.get_version_info().string), "sources_sha256": sources, "seed": SEED,
		"space": "Godot: right-handed, +Y up, -Z forward, metres; numbers rounded to 1e-6"}


# ---------------------------------------------------------------- _nav_checks, _nav_overlay, _dump_colliders

## _nav_checks' first part (its own loop): the zone's final circle and the ring around it.
func _zone(mb: RefCounted, lines: PackedStringArray) -> Array:
	var list := []
	var zc: Vector3 = mb.get("zone_center")
	var obstacles: Array = mb.get("obstacles")
	for rad: float in [4.0, 6.0]:
		var inside := 0
		var blocked := 0
		var c := Vector2(zc.x, zc.z)
		for ix in range(-40, 41):
			for iz in range(-40, 41):
				var q := c + Vector2(ix, iz) * (rad / 40.0)
				if q.distance_to(c) > rad - 0.05:
					continue
				inside += 1
				for r: Rect2 in obstacles:
					if r.has_point(q):
						blocked += 1
						break
		var frac := float(blocked) / maxf(inside, 1)
		var limit := 0.0 if rad <= 4.0 else 0.25
		var ok := frac <= limit
		_printed(lines, "MAPNAV %s zone centre r=%.0f m: obstacles cover %.1f %% of the circle" % ["OK" if ok else "FAIL", rad, frac * 100.0])
		list.append({"radius": _f(rad), "inside": inside, "blocked": blocked, "fraction": _f(frac), "limit": _f(limit), "ok": ok})
	return list


## _nav_checks' paths: from spawn_a to each target.
func _paths(mb: RefCounted, nav_map: RID, lines: PackedStringArray) -> Array:
	var list := []
	var from: Vector3 = mb.get("spawn_a")
	for key: String in TARGETS:
		var to: Vector3 = TARGETS[key]
		var path := NavigationServer3D.map_get_path(nav_map, from, to, true)
		var end := path[path.size() - 1] if path.size() > 0 else Vector3.INF
		var ok := path.size() > 1 and end.distance_to(to) < 1.2
		var length := 0.0
		var pts := []
		for i in path.size():
			pts.append(_v3(path[i]))
			if i > 0:
				length += path[i].distance_to(path[i - 1])
		_printed(lines, "MAPNAV %s %s path_points=%d length=%.1f end=%s" % ["OK" if ok else "FAIL", key, path.size(), length, str(end)])
		list.append({"key": key, "from": _v3(from), "to": _v3(to), "points": pts, "length": _f(length),
			"end": _v3(end) if path.size() > 0 else null, "end_distance": _f(end.distance_to(to)) if path.size() > 0 else null,
			"ok": ok})
	return list


## _nav_checks' random points, drawn again after seed(SEED) (the test drew its own after the same seed).
func _random(mb: RefCounted, nav_map: RID, lines: PackedStringArray) -> Dictionary:
	seed(SEED)
	var from: Vector3 = mb.get("spawn_a")
	var pts := []
	var bad := 0
	for i in 60:
		var rp := NavigationServer3D.map_get_random_point(nav_map, 1, false)
		var path := NavigationServer3D.map_get_path(nav_map, from, rp, true)
		var end := path[path.size() - 1] if path.size() > 0 else Vector3.INF
		var ok := path.size() > 0 and end.distance_to(rp) <= 0.8
		if not ok:
			bad += 1
		pts.append({"point": _v3(rp), "end": _v3(end) if path.size() > 0 else null, "ok": ok})
	var printed := -1
	for line in lines:
		if line.begins_with("MAPNAV random points unreachable="):
			printed = int(line.trim_prefix("MAPNAV random points unreachable=").get_slice("/", 0))
	_check(printed == 0 and bad == 0, "every random point is reachable from spawn_a (the test: %d, again here: %d)" % [printed, bad])
	return {"count": 60, "unreachable_printed": printed, "unreachable": bad, "points": pts}


## _nav_overlay's islands: the polygons joined by their shared edges (vertex indices), as the test joins them.
func _islands(nm: NavigationMesh, lines: PackedStringArray) -> Array:
	var verts := nm.get_vertices()
	var n := nm.get_polygon_count()
	var parent := PackedInt32Array()
	parent.resize(n)
	for i in n:
		parent[i] = i
	var edge_owner := {}
	for i in n:
		var poly := nm.get_polygon(i)
		for k in poly.size():
			var a := poly[k]
			var c := poly[(k + 1) % poly.size()]
			var key := "%d_%d" % [mini(a, c), maxi(a, c)]
			if edge_owner.has(key):
				var ra := _find(parent, i)
				var rb := _find(parent, int(edge_owner[key]))
				if ra != rb:
					parent[ra] = rb
			else:
				edge_owner[key] = i
	var by_root := {}
	for i in n:
		var r := _find(parent, i)
		if not by_root.has(r):
			by_root[r] = {"polygons": 0, "area": 0.0}
		var e: Dictionary = by_root[r]
		var poly := nm.get_polygon(i)
		e["polygons"] = int(e["polygons"]) + 1
		for k in range(1, poly.size() - 1):
			var a := verts[poly[0]]
			var b := verts[poly[k]]
			var c := verts[poly[k + 1]]
			e["area"] = float(e["area"]) + 0.5 * (b - a).cross(c - a).length()
	var list := []
	for r: int in by_root:
		var e: Dictionary = by_root[r]
		list.append({"polygons": int(e["polygons"]), "area": _f(float(e["area"]))})
		# the test's line for the island (its number is the order the test first met it in)
		var seen := false
		for id in by_root.size():
			seen = seen or lines.has("MAPNAV island %d area=%.1f m2" % [id, float(e["area"])])
		_check(seen, "the test printed the island of %d polygons, %.1f m2" % [int(e["polygons"]), float(e["area"])])
	list.sort_custom(func(x: Dictionary, y: Dictionary) -> bool: return x.area > y.area)
	_printed(lines, "MAPNAV islands=%d polygons=%d" % [list.size(), n])
	return list


func _find(parent: PackedInt32Array, i: int) -> int:
	while parent[i] != i:
		parent[i] = parent[parent[i]]
		i = parent[i]
	return i


## _dump_colliders: what it wrote (colliders.json, read back and deleted) and printed.
func _colliders(mb: RefCounted, tmp: String, lines: PackedStringArray) -> Dictionary:
	var path := tmp.path_join("colliders.json")
	var text := FileAccess.get_file_as_string(path)
	DirAccess.remove_absolute(path)
	var parsed: Variant = JSON.parse_string(text)
	_check(parsed is Dictionary, "the test wrote colliders.json")
	if not parsed is Dictionary:
		return {}
	var boxes: Array = parsed.boxes
	var disabled := 0
	for b: Dictionary in boxes:
		disabled += 1 if b.disabled else 0
	var obstacles: Array = mb.get("obstacles")
	var cover: Array = mb.get("cover_points")
	_printed(lines, "colliders=%d obstacles=%d cover_points=%d" % [boxes.size(), obstacles.size(), cover.size()])
	_check((parsed.obstacles as Array).size() == obstacles.size() and int(parsed.cover_points) == cover.size(),
		"colliders.json holds the map's obstacles and cover points")
	return {"boxes": boxes.size(), "disabled": disabled, "obstacles": obstacles.size(), "cover_points": cover.size()}


# ---------------------------------------------------------------- the file

func _json_text(data: Dictionary) -> String:
	var lines := PackedStringArray(["{"])
	var keys := data.keys()
	for ki in keys.size():
		var k: String = keys[ki]
		lines.append(JSON.stringify(k) + ": " + _block(data[k]) + ("," if ki < keys.size() - 1 else ""))
	lines.append("}")
	return "\n".join(lines) + "\n"


func _block(v: Variant) -> String:
	if v is Array and not (v as Array).is_empty() and ((v as Array)[0] is Dictionary or (v as Array)[0] is Array \
			or (v as Array)[0] is String):
		var parts := PackedStringArray()
		for e: Variant in v:
			parts.append(JSON.stringify(e, "", false))
		return "[\n" + ",\n".join(parts) + "\n]"
	if v is Dictionary and not (v as Dictionary).is_empty():
		var nested := false
		for k: Variant in v:
			nested = nested or v[k] is Dictionary or v[k] is Array
		if nested:
			var parts := PackedStringArray()
			for k: Variant in v:
				parts.append(JSON.stringify(str(k)) + ": " + _block(v[k]))
			return "{\n" + ",\n".join(parts) + "\n}"
	return JSON.stringify(v, "", false)
