extends SceneTree
## Godot-made golden of the arena map's NAVIGATION MESH for the Unity port's world lane (PLAN 3.5; lanes/world.txt
## STEP 1g): scripts/map_builder.gd builds the NavigationRegion3D "Navigation" with its NavigationMesh settings and
## every box collider the mesh is baked from, and scripts/arena.gd bakes it right after the build
## (map.nav.bake_navigation_mesh(true), then bake_finished). This script builds the map with the game's own code at
## the pin, bakes it the same way and writes what the bake made and what the bots' queries answer on it, so that the
## Unity MapNavMesh (Scripts/Game/World) can be compared with it by an EditMode test.
##
## Run it with Godot 4.7.2 on the world lane's worktree (its Godot files are the pin's), with the lane's own user
## folder (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_nav_dump.gd -- <absolute output folder> <pin>
## It writes <output folder>/nav_dump.json and nothing else (no user:// file). Compare it with the one here (`cmp`)
## and, when the pin moved and a source in meta.sources_sha256 changed, copy it over (PLAN 0.1: regenerate). Exit
## code 0: written and every self-check passed; 1: a self-check failed (each one printed as "[golden] FAIL"); 2:
## wrong arguments. Deterministic: a second run writes the same bytes; every run bakes twice, on the main thread
## and on a thread as arena.gd does, and checks that both bakes made the same mesh.
##
## THE FILE. Godot space (right-handed, +Y up, -Z forward, metres): GodotSpace converts. Numbers are rounded to 1e-6.
## Each list holds one record per line.
##   meta       the pin, Godot's version, the SHA-256 of the sources (the two map scripts, fighter.gd for
##              LAYER_WORLD, the open container's collider file)
##   settings   the NavigationMesh's bake settings, as map_dump.json "navigation" holds them
##   source     what the bake parsed (NavigationServer3D.parse_source_geometry_data on the region, as
##              bake_navigation_mesh does): its triangles and vertices; the static bodies under Navigation on the
##              mask (each box is 12 triangles) and those elsewhere (the spawn barriers' 2, under Decor: never parsed)
##   mesh       the baked NavigationMesh: vertex and polygon counts, the polygons' area (3D, and on the floor plan),
##              their AABB, and the height of the mesh over the hall floor (the lowest and highest vertex height
##              of the flat polygons below 1 m: the mesh floats over the floor, arena.gd dummy_spot says)
##   vertices   [x, y, z] of every vertex of the baked mesh
##   polygons   every polygon's vertex indices (Godot's winding: clockwise seen from above)
##   islands    the polygons joined by their shared edges (the navigation server joins them by the vertex
##              positions): per island its polygon count, area and AABB, largest first
##   paths      NavigationServer3D.map_get_path(map, from, to, true), the corridor-funnel path a NavigationAgent3D
##              (bot.gd) follows: from, to, the path's points, its length, `to`'s closest navigation point (goal)
##              and whether the path ends on it (within 0.05 m). Godot's search is not always the shortest: its
##              spawn_b -> zone_center (north of the east high ground) is longer than its own two legs by the high
##              ground's south end (spawn_b -> high_ground_b_south -> zone_center, a self-check)
##   closest    NavigationServer3D.map_get_closest_point(map, p), arena.gd closest_nav_point(p), for probe points
##              inside obstacles, on roofs, on the ramp, on the pallet stacks and at the spawns, and for spots of the
##              hall's floor under the high ground and its ramp (the floor beside them, never what is over them)

const SOURCES := ["scripts/map_builder.gd", "scripts/map_kit.gd", "scripts/fighter.gd",
	"assets/props/container_open_colliders.json"]
const STEP := 0.000001
## The NavigationMesh properties the bake reads (map_builder.gd sets some; Godot's defaults are the rest).
const NAV_PROPS := ["geometry_parsed_geometry_type", "geometry_collision_mask", "geometry_source_geometry_mode",
	"cell_size", "cell_height", "border_size", "agent_radius", "agent_height", "agent_max_climb", "agent_max_slope",
	"region_min_size", "region_merge_size", "edge_max_length", "edge_max_error", "vertices_per_polygon",
	"detail_sample_distance", "detail_sample_max_error", "filter_low_hanging_obstacles", "filter_ledge_spans",
	"filter_walkable_low_height_spans", "filter_baking_aabb", "filter_baking_aabb_offset", "sample_partition_type"]
## Probe points (west half as authored, and their east twins where the layout's 180-degree symmetry matters).
const POINTS := {
	"spawn_a": Vector3(-23.0, 0.0, 0.0),
	"spawn_b": Vector3(23.0, 0.0, 0.0),
	"zone_center": Vector3(0.0, 0.0, 0.0),
	"alcove_a_corner": Vector3(-26.8, 0.5, 2.8),            # in the spawn alcove's back corner
	"crate_stack_a": Vector3(-15.3, 0.6, -0.6),             # inside the 2-crate stack on the spawn approach
	"long_container_a": Vector3(-4.4, 0.5, 13.25),          # inside the long container by the south wall
	"long_container_a_roof": Vector3(-4.4, 2.7, 13.25),     # on its roof: no ramp, so the bake drops it
	"long_container_b_roof": Vector3(4.4, 2.7, -13.25),
	"high_ground_a_roof": Vector3(-5.469, 2.7, -3.0),       # on the high ground's roof: its ramp makes it reachable
	"high_ground_b_roof": Vector3(5.469, 2.7, 3.0),
	"ramp_a_mid": Vector3(-9.068, 1.5, 2.75),               # half way up the west ramp
	"open_container_a": Vector3(-9.2, 0.3, -8.7),           # inside the walk-through container
	"stack_a_top": Vector3(-17.1, 5.3, -13.23),             # on the 2-high stack: dropped
	"forklift_a": Vector3(-12.4, 1.0, 13.7),                # inside the forklift's box
	"tilted_a": Vector3(-15.9, 2.0, 9.0),                   # by the tilted container's top face
	"barrels_a": Vector3(-20.2, 0.4, -5.8),                 # among the barrels by the north-west pallets
	"pallets_1_a": Vector3(-17.6, 0.5, -8.0),               # on the pallet stacks (1, 2 and 3 high: 0.144, 0.288,
	"pallets_2_a": Vector3(-9.6, 0.5, 5.8),                 # 0.432 m), the 3-high one's east part (the west wall's
	"pallets_3_a": Vector3(-20.05, 0.6, -10.2),             # margin covers the rest): the mesh walks over them
	"corner_b_north": Vector3(19.5, 0.0, -13.5),
	"corner_b_south": Vector3(19.5, 0.0, 13.5),
	"high_ground_b_south": Vector3(5.5, 0.0, -6.75),        # by the east high ground's south end
	"under_high_ground_a": Vector3(-5.9, 0.0, -3.0),        # on the hall's floor inside the closed containers of the
	"under_high_ground_b": Vector3(5.9, 0.0, 3.0),          # high ground, as a bot's spot in the closing zone can be
	"under_high_ground_a_end": Vector3(-5.9, 0.0, 5.2),     # (the zone knows no walls): the floor beside them is
	"under_high_ground_b_goal": Vector3(5.0, 0.0, 2.6),     # nearer than the roof straight over the spot
	"under_ramp_a": Vector3(-7.2, 0.0, 2.75),               # under the west ramp's upper end: the floor beside it too
}
const PATHS := [["spawn_a", "spawn_b"], ["spawn_a", "high_ground_a_roof"], ["spawn_a", "high_ground_b_roof"],
	["spawn_a", "open_container_a"], ["spawn_a", "corner_b_north"], ["spawn_a", "corner_b_south"],
	["spawn_b", "zone_center"], ["spawn_b", "ramp_a_mid"], ["spawn_a", "long_container_a_roof"],
	# spawn_b -> zone_center again, by the high ground's south end: Godot's own search takes the north way (through
	# the open container), which is longer (a self-check)
	["spawn_b", "high_ground_b_south"], ["high_ground_b_south", "zone_center"]]

var out := ""
var pin := ""
var fails := 0
var MB: GDScript       # scripts/map_builder.gd, loaded at run time (an -s script compiles before the autoloads
                       # exist; map_builder.gd reads Fighter, whose script reads them)


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: godot --headless --path <game> -s make_nav_dump.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	out = args[0]
	pin = args[1].strip_edges()
	MB = load("res://scripts/map_builder.gd")
	_check(MB != null, "scripts/map_builder.gd loads")
	if MB == null:
		quit(1)
		return
	# ---- the map as arena.gd builds it (MapBuilder.new().build(<the arena node>))
	var parent := Node3D.new()
	parent.name = "Arena"
	root.add_child(parent)
	var map: RefCounted = MB.new()
	map.call("build", parent)
	await physics_frame
	var nav: NavigationRegion3D = map.get("nav")
	var data := {"meta": _meta(), "settings": _props(nav.navigation_mesh, NAV_PROPS)}
	data["source"] = _source(nav, parent)
	# ---- the bake on the main thread, then as arena.gd bakes it: on a thread, until bake_finished
	nav.bake_navigation_mesh(false)
	var verts := nav.navigation_mesh.get_vertices()
	var polys: Array[PackedInt32Array] = []
	for i in nav.navigation_mesh.get_polygon_count():
		polys.append(nav.navigation_mesh.get_polygon(i))
	var finished := [false]
	nav.bake_finished.connect(func() -> void: finished[0] = true)
	nav.bake_navigation_mesh(true)
	var waited := 0
	while not finished[0] and waited < 600:
		await process_frame
		waited += 1
	_check(finished[0], "the threaded bake (arena.gd's) finishes")
	_check(_same_mesh(nav.navigation_mesh, verts, polys), "the threaded bake makes the main thread's mesh")
	# ---- the navigation map takes the region's new mesh at its next sync (a physics step)
	var map_rid := nav.get_navigation_map()
	for i in 3:
		await physics_frame
	_check(NavigationServer3D.map_get_iteration_id(map_rid) > 0, "the navigation map synced")
	data["mesh"] = _mesh_stats(verts, polys)
	var vl := []
	for v in verts:
		vl.append(_v3(v))
	data["vertices"] = vl
	var pl := []
	for p in polys:
		pl.append(Array(p))
	data["polygons"] = pl
	data["islands"] = _islands(verts, polys)
	data["paths"] = _paths(map_rid)
	data["closest"] = _closest(map_rid)
	_self_checks(data)
	parent.free()
	# ---- the file
	var text := _json_text(data)
	for leak: String in ["<Object#", "<null>", "<EncodedObjectAsID", "<Freed Object>"]:
		_check(not text.contains(leak), "no Godot object text (%s) in nav_dump.json" % leak)
	var back: Variant = JSON.parse_string(text)
	_check(back is Dictionary and JSON.stringify(back, "", true) == JSON.stringify(JSON.parse_string(JSON.stringify(data)), "", true),
		"nav_dump.json parses back to the same data")
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("nav_dump.json"), FileAccess.WRITE)
	_check(f != null, "nav_dump.json can be written to the output folder")
	if f != null:
		f.store_string(text)
		f.close()
	var m: Dictionary = data.mesh
	print("[golden] nav_dump.json: %d source triangles, %d vertices, %d polygons, %.3f m2 (plan %.3f m2), %d island(s), %d paths, %d closest points"
		% [data.source.triangles, m.vertices, m.polygons, m.area, m.area_plan, data.islands.size(), data.paths.size(), data.closest.size()])
	if fails > 0:
		printerr("[golden] %d self-check(s) FAILED" % fails)
	quit(1 if fails > 0 else 0)


func _check(cond: bool, what: String) -> void:
	if not cond:
		fails += 1
		printerr("[golden] FAIL " + what)


# ---------------------------------------------------------------- values

func _f(x: float) -> float:
	var r := snappedf(x, STEP)
	return 0.0 if r == 0.0 else r          # never "-0"


func _v3(v: Vector3) -> Array:
	return [_f(v.x), _f(v.y), _f(v.z)]


func _aabb(mn: Vector3, mx: Vector3) -> Array:
	return [_f(mn.x), _f(mn.y), _f(mn.z), _f(mx.x - mn.x), _f(mx.y - mn.y), _f(mx.z - mn.z)]


func _val(v: Variant) -> Variant:
	match typeof(v):
		TYPE_BOOL, TYPE_INT, TYPE_STRING:
			return v
		TYPE_FLOAT:
			return _f(v)
		TYPE_VECTOR3:
			return _v3(v)
		TYPE_AABB:
			var a: AABB = v
			return _aabb(a.position, a.end)
	return str(v)


func _props(obj: Object, names: Array) -> Dictionary:
	var d := {}
	for n: String in names:
		if n in obj:
			d[n] = _val(obj.get(n))
	return d


func _meta() -> Dictionary:
	var sources := {}
	for s: String in SOURCES:
		sources[s] = FileAccess.get_sha256("res://" + s)
	return {"about": "Golden of the Godot map CARGO CAGE's navigation mesh (scripts/map_builder.gd's NavigationRegion3D, "
		+ "baked as scripts/arena.gd bakes it) for the Unity port's world lane, made by Goldens/World/make_nav_dump.gd "
		+ "(its header says how to run it and what each part holds). Regenerate when the pin moves and a source below "
		+ "changed (PLAN 0.1).",
		"pin": pin, "godot": String(Engine.get_version_info().string), "sources_sha256": sources,
		"space": "Godot: right-handed, +Y up, -Z forward, metres; numbers rounded to 1e-6"}


# ---------------------------------------------------------------- the bake

## What bake_navigation_mesh parses: the static colliders under the region on the geometry mask.
func _source(nav: NavigationRegion3D, parent: Node3D) -> Dictionary:
	var src := NavigationMeshSourceGeometryData3D.new()
	NavigationServer3D.parse_source_geometry_data(nav.navigation_mesh, src, nav)
	var mask: int = nav.navigation_mesh.geometry_collision_mask
	var under := 0
	var elsewhere := 0
	for body in parent.find_children("*", "StaticBody3D", true, false):
		var sb := body as StaticBody3D
		if nav.is_ancestor_of(sb) and (sb.collision_layer & mask) != 0:
			under += 1
		else:
			elsewhere += 1
	return {"triangles": src.get_indices().size() / 3, "vertices": src.get_vertices().size() / 3,
		"bodies_parsed": under, "bodies_not_parsed": elsewhere}


func _same_mesh(nm: NavigationMesh, verts: PackedVector3Array, polys: Array[PackedInt32Array]) -> bool:
	if nm.get_vertices() != verts or nm.get_polygon_count() != polys.size():
		return false
	for i in polys.size():
		if nm.get_polygon(i) != polys[i]:
			return false
	return true


## Area of a polygon (a fan from its first vertex), in 3D and projected on the floor plan.
func _area(verts: PackedVector3Array, p: PackedInt32Array) -> Vector2:
	var a3 := 0.0
	var a2 := 0.0
	for k in range(1, p.size() - 1):
		var a := verts[p[0]]
		var b := verts[p[k]]
		var c := verts[p[k + 1]]
		a3 += (b - a).cross(c - a).length() * 0.5
		a2 += absf((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x)) * 0.5
	return Vector2(a3, a2)


func _mesh_stats(verts: PackedVector3Array, polys: Array[PackedInt32Array]) -> Dictionary:
	var a3 := 0.0
	var a2 := 0.0
	var mn := Vector3(INF, INF, INF)
	var mx := Vector3(-INF, -INF, -INF)
	var floor_lo := INF
	var floor_hi := -INF
	for p in polys:
		var a := _area(verts, p)
		a3 += a.x
		a2 += a.y
		var lo := INF
		var hi := -INF
		for i in p:
			mn = mn.min(verts[i])
			mx = mx.max(verts[i])
			lo = minf(lo, verts[i].y)
			hi = maxf(hi, verts[i].y)
		if hi < 1.0 and hi - lo < 0.01:          # a flat polygon over the hall floor
			floor_lo = minf(floor_lo, lo)
			floor_hi = maxf(floor_hi, hi)
	return {"vertices": verts.size(), "polygons": polys.size(), "area": _f(a3), "area_plan": _f(a2),
		"aabb": _aabb(mn, mx), "floor_y_min": _f(floor_lo), "floor_y_max": _f(floor_hi)}


func _vkey(v: Vector3) -> String:
	return "%d,%d,%d" % [roundi(v.x * 1000.0), roundi(v.y * 1000.0), roundi(v.z * 1000.0)]


func _find(parents: PackedInt32Array, i: int) -> int:
	while parents[i] != i:
		parents[i] = parents[parents[i]]
		i = parents[i]
	return i


func _islands(verts: PackedVector3Array, polys: Array[PackedInt32Array]) -> Array:
	var parents := PackedInt32Array()
	parents.resize(polys.size())
	for i in polys.size():
		parents[i] = i
	var edges := {}
	for pi in polys.size():
		var p := polys[pi]
		for k in p.size():
			var a := _vkey(verts[p[k]])
			var b := _vkey(verts[p[(k + 1) % p.size()]])
			var key := a + "|" + b if a < b else b + "|" + a
			if edges.has(key):
				var r1 := _find(parents, pi)
				var r2 := _find(parents, int(edges[key]))
				if r1 != r2:
					parents[maxi(r1, r2)] = mini(r1, r2)
			else:
				edges[key] = pi
	var by_root := {}
	for pi in polys.size():
		var r := _find(parents, pi)
		if not by_root.has(r):
			by_root[r] = {"polygons": 0, "area": 0.0, "mn": Vector3(INF, INF, INF), "mx": Vector3(-INF, -INF, -INF)}
		var e: Dictionary = by_root[r]
		e.polygons += 1
		e.area += _area(verts, polys[pi]).x
		for i in polys[pi]:
			e.mn = (e.mn as Vector3).min(verts[i])
			e.mx = (e.mx as Vector3).max(verts[i])
	var list := []
	for r: int in by_root:
		var e: Dictionary = by_root[r]
		list.append({"polygons": e.polygons, "area": _f(e.area), "aabb": _aabb(e.mn, e.mx)})
	list.sort_custom(func(x: Dictionary, y: Dictionary) -> bool: return x.area > y.area)
	return list


# ---------------------------------------------------------------- the bots' queries

func _paths(map_rid: RID) -> Array:
	var list := []
	for pair: Array in PATHS:
		var a: Vector3 = POINTS[pair[0]]
		var b: Vector3 = POINTS[pair[1]]
		var path := NavigationServer3D.map_get_path(map_rid, a, b, true)
		var length := 0.0
		var pts := []
		for i in path.size():
			pts.append(_v3(path[i]))
			if i > 0:
				length += path[i - 1].distance_to(path[i])
		var goal := NavigationServer3D.map_get_closest_point(map_rid, b)
		var reached := path.size() > 0 and path[path.size() - 1].distance_to(goal) < 0.05
		list.append({"from": pair[0], "to": pair[1], "from_pos": _v3(a), "to_pos": _v3(b), "points": pts,
			"length": _f(length), "goal": _v3(goal), "reached": reached})
	return list


func _closest(map_rid: RID) -> Array:
	var list := []
	for key: String in POINTS:
		var p: Vector3 = POINTS[key]
		list.append({"name": key, "pos": _v3(p), "closest": _v3(NavigationServer3D.map_get_closest_point(map_rid, p))})
	return list


func _self_checks(data: Dictionary) -> void:
	var src: Dictionary = data.source
	_check(src.bodies_parsed == 139 and src.bodies_not_parsed == 2,
		"the bake parses the 139 bodies under Navigation, not the 2 spawn barriers (map_dump.json counts)")
	_check(src.triangles == 12 * src.bodies_parsed, "every parsed body is one box (12 triangles)")
	var mesh: Dictionary = data.mesh
	_check(mesh.floor_y_min <= mesh.floor_y_max and mesh.floor_y_max < 1.0, "the mesh has flat polygons over the hall floor")
	_check(data.islands.size() == 1, "one island: every unreachable top is dropped (region_min_size)")
	var lengths := {}
	for p: Dictionary in data.paths:
		_check(p.reached, "the path %s -> %s ends on its goal's closest point" % [p.from, p.to])
		lengths[p.from + ">" + p.to] = p.length
	_check(lengths["spawn_b>high_ground_b_south"] + lengths["high_ground_b_south>zone_center"] < lengths["spawn_b>zone_center"] - 1.0,
		"map_get_path spawn_b -> zone_center is longer than its own two legs by the high ground's south end")
	# the roofs without a ramp and the stack's top are dropped (their closest point is on the floor beside them);
	# the high ground's roofs, with their ramps, stay
	for c: Dictionary in data.closest:
		var p: Array = c.pos
		var q: Array = c.closest
		var flat := Vector2(p[0] - q[0], p[2] - q[2]).length()
		if c.name in ["long_container_a_roof", "long_container_b_roof", "stack_a_top"]:
			_check(q[1] < 1.0 and flat > 1.5, "%s is not on the mesh" % c.name)
		elif c.name in ["high_ground_a_roof", "high_ground_b_roof"]:
			_check(q[1] > 2.5 and flat < 0.01, "%s is on the mesh" % c.name)
		elif c.name.begins_with("under_"):
			_check(p[1] == 0.0 and q[1] < 1.0 and flat > 1.0, "%s is on the floor beside it" % c.name)
		elif c.name.begins_with("pallets_"):
			# the 2- and 3-high stacks are taller than agent_max_climb (0.25), yet climbed: the hall floor (y = 0, on
			# a cell boundary) is quantized into the cell above it (the mesh is two cells over it: mesh.floor_y), so
			# every top below 0.5 m is within a cell of it
			_check(q[1] < 1.0 and flat < 0.01, "%s is on the mesh" % c.name)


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
	if v is Array and not (v as Array).is_empty() and ((v as Array)[0] is Dictionary or (v as Array)[0] is Array):
		var parts := PackedStringArray()
		for e: Variant in v:
			parts.append(JSON.stringify(e, "", false))
		return "[\n" + ",\n".join(parts) + "\n]"
	if v is Dictionary and not (v as Dictionary).is_empty():
		var nested := false
		for k: Variant in v:
			nested = nested or v[k] is Dictionary
		if nested:
			var parts := PackedStringArray()
			for k: Variant in v:
				parts.append(JSON.stringify(str(k)) + ": " + JSON.stringify(v[k], "", false))
			return "{\n" + ",\n".join(parts) + "\n}"
	return JSON.stringify(v, "", false)
