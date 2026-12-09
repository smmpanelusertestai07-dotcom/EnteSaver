extends SceneTree
## Godot-made golden of the arena map "CARGO CAGE" for the Unity port's world lane (PLAN 2.8, 3.5;
## lanes/world.txt STEP 1a): everything scripts/map_builder.gd and scripts/map_kit.gd build, built by the
## game's own code at the pin and read back from the node tree, so that the Unity MapBuilder
## (Scripts/Game/World) can be compared with it by an EditMode test (counts by kind, positions and sizes
## within 1 mm, colours within 1/255, the spawns exact).
##
## Run it with Godot 4.7.2 on the world lane's worktree (its Godot files are the pin's), with the lane's own
## user folder (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_map_dump.gd -- <absolute output folder> <pin>
## It writes <output folder>/map_dump.json and nothing else (no user:// file). Compare it with the one here
## (`cmp`) and, when the pin moved and a source in meta.sources_sha256 changed, copy it over (PLAN 0.1:
## regenerate). Exit code 0: written and every self-check passed; 1: a self-check failed (each one printed as
## "[golden] FAIL"); 2: wrong arguments. Deterministic: a second run writes the same bytes, and every run
## builds the map twice and checks that both builds dump the same.
##
## THE FILE. Godot space (right-handed, +Y up, -Z forward, metres, radians): GodotSpace converts. Numbers are
## rounded to 1e-6, except in "api": what arena.gd reads from the map is written as Godot holds it (in full: the
## shortest digits that read back as the same double), because the match server takes those numbers as they are
## (map_colliders.json) and must start a player with Godot's own heading, not a rounded one. A colour is
## [r, g, b, a] as the Godot code writes it (sRGB, 0..1). A basis is its three
## columns [x.x, x.y, x.z, y.x, y.y, y.z, z.x, z.y, z.z]; a transform {"pos": origin, "basis": basis}; a Rect2
## [x, y, w, h] (map_rect, obstacles: Godot X / Z); an AABB [x, y, z, w, h, d] (position, size). Node paths are
## relative to the node the map was built under; Godot's "@<name>@<n>" names of unnamed or clashing nodes are
## replaced by <name> (an unnamed node: its class), and siblings that share a name get "#k" (creation order).
## Each list holds one record per line, in the order the Godot code made them.
##   meta            the pin, Godot's version, the SHA-256 of the sources (the two scripts, fighter.gd for
##                   LAYER_WORLD, the open container's collider file and every prop GLB the map draws)
##   constants       MapBuilder's constants (HX, HZ, WALL_H ... the colours, ZONE_START_R), map_kit.gd's
##                   PROPS / TEX, Fighter.LAYER_WORLD
##   api             what arena.gd reads: map_name, spawn_a, spawn_a_yaw, spawn_b, spawn_b_yaw, map_rect,
##                   zone_center, zone_start_radius (not rounded: the yaws and the radius are GDScript floats,
##                   64-bit; the Vector3s and the Rect2 hold 32-bit floats, written as the doubles they widen to)
##   counts          nodes by class; colliders (all, under Navigation, under Decor, disabled); batches,
##                   their surfaces, vertices and triangles; prop placements and parts by set; materials;
##                   obstacles; cover points
##   environment     the WorldEnvironment: background, the procedural sky that lights the ambient, tonemap,
##                   adjustments, glow, fog
##   lights          Sun and Fill; "direction" is the light's -Z (where it shines)
##   navigation      the NavigationMesh's bake settings (the arena bakes it; Unity: STEP 1g)
##   nodes           every node: path, class, global pos / rot (Euler YXZ) / scale; by class: visual layers,
##                   visible, cast_shadow (0 off, 1 on), mesh AABB, surfaces, MultiMesh instances; collision
##                   layer and mask; the shape, its size and disabled; a light's colour and energy
##   colliders       every StaticBody3D with its box: parent (Navigation or Decor), transform, size, layer,
##                   mask, disabled (the spawn barriers' boxes start disabled)
##   materials       map_kit.gd's library by key, in the order first used: StandardMaterial3D values, or a
##                   ShaderMaterial's parameters with the shader's name and the SHA-256 of its code
##   glb_materials   the props' own GLB materials that no override replaced ("<file>/<name>")
##   batches         map_kit.gd's merged meshes (Batch_<name>): node, layers, cast_shadow, material keys
##   batch_surfaces  one surface per material key: vertex, index and triangle counts, AABB, triangle area,
##                   the sums of the positions, the squared positions, the normals, the UVs and the vertex
##                   colours (an order-free fingerprint of the geometry)
##   sets            map_kit.gd's prop sets: file, glb (the GLB exists; else the fallback below is drawn),
##                   overrides, shadow, layers, colors_on, placements, parts, the fallback list
##   set_instances   every placement of a prop: its origin transform and per-instance colour
##   set_parts       every mesh part of a set's prop (one MultiMeshInstance3D each): node, local transform
##                   in the prop, mesh AABB, the material of each surface (a key, or "glb:<file>/<name>")
##   part_surfaces   the parts' surfaces, as batch_surfaces (a GLB's vertex counts are Godot's importer's)
##   obstacles       the Rect2 X / Z footprints (minimap and bots)
##   cover_points    the bots' cover points
##   barriers        set_barriers() / barrier_bodies(): the glow batches and the barrier colliders right
##                   after build, with the barriers on, and off again
##   quality         apply_quality(0..3): the minor decoration's visibility, the small props' cast_shadow

const SOURCES := ["scripts/map_builder.gd", "scripts/map_kit.gd", "scripts/fighter.gd",
	"assets/props/container_open_colliders.json"]
const STEP := 0.000001
## StandardMaterial3D values the map's materials set (map_kit.gd _std, _set_tex, _emissive, _make).
const STD_PROPS := ["albedo_color", "albedo_texture", "roughness", "metallic", "metallic_specular", "normal_enabled",
	"normal_texture", "normal_scale", "emission_enabled", "emission", "emission_energy_multiplier", "uv1_scale",
	"uv1_offset", "transparency", "alpha_scissor_threshold", "shading_mode", "cull_mode", "depth_draw_mode",
	"vertex_color_use_as_albedo", "vertex_color_is_srgb", "disable_receive_shadows", "texture_filter"]
const ENV_PROPS := ["background_mode", "background_color", "background_energy_multiplier", "ambient_light_source",
	"ambient_light_color", "ambient_light_sky_contribution", "ambient_light_energy", "reflected_light_source",
	"tonemap_mode", "tonemap_exposure", "tonemap_white", "ssr_enabled", "ssao_enabled", "ssil_enabled",
	"sdfgi_enabled", "glow_enabled", "glow_normalized", "glow_levels/1", "glow_levels/2", "glow_levels/3",
	"glow_levels/4", "glow_levels/5", "glow_levels/6", "glow_levels/7", "glow_intensity", "glow_strength",
	"glow_mix", "glow_bloom", "glow_blend_mode", "glow_hdr_threshold", "glow_hdr_scale", "glow_hdr_luminance_cap",
	"glow_map_strength", "fog_enabled", "fog_mode", "fog_light_color", "fog_light_energy", "fog_sun_scatter",
	"fog_density", "fog_aerial_perspective", "fog_sky_affect", "fog_height", "fog_height_density",
	"fog_depth_curve", "fog_depth_begin", "fog_depth_end", "volumetric_fog_enabled", "adjustment_enabled",
	"adjustment_brightness", "adjustment_contrast", "adjustment_saturation"]
const SKY_PROPS := ["sky_top_color", "sky_horizon_color", "sky_curve", "sky_energy_multiplier", "ground_bottom_color",
	"ground_horizon_color", "ground_curve", "ground_energy_multiplier", "sun_angle_max", "sun_curve",
	"use_debanding", "energy_multiplier"]
const LIGHT_PROPS := ["rotation_degrees", "light_color", "light_energy", "light_indirect_energy", "light_specular",
	"light_angular_distance", "light_negative", "light_cull_mask", "sky_mode", "shadow_enabled", "shadow_bias",
	"shadow_normal_bias", "shadow_blur", "shadow_opacity", "directional_shadow_mode", "directional_shadow_split_1",
	"directional_shadow_split_2", "directional_shadow_split_3", "directional_shadow_blend_splits",
	"directional_shadow_fade_start", "directional_shadow_max_distance", "directional_shadow_pancake_size"]
const NAV_PROPS := ["geometry_parsed_geometry_type", "geometry_collision_mask", "geometry_source_geometry_mode",
	"cell_size", "cell_height", "border_size", "agent_radius", "agent_height", "agent_max_climb", "agent_max_slope",
	"region_min_size", "region_merge_size", "edge_max_length", "edge_max_error", "vertices_per_polygon",
	"detail_sample_distance", "detail_sample_max_error", "filter_low_hanging_obstacles", "filter_ledge_spans",
	"filter_walkable_low_height_spans", "filter_baking_aabb", "filter_baking_aabb_offset"]

var out := ""
var pin := ""
var fails := 0
var MB: GDScript       # scripts/map_builder.gd, loaded at run time (an -s script compiles before the autoloads
                       # exist; map_builder.gd reads Fighter, whose script reads them)
var _paths := {}       # Node -> its path in the dump (relative to the map's parent)
var _mat_keys := {}    # Material -> map_kit.gd key (the kit's library, inverted)
var _glb_files: Array[String] = []   # the prop GLBs the map draws (their SHA-256 go to meta)


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: godot --headless --path <game> -s make_map_dump.gd -- <absolute output folder> <pin>")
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
	var dump := _dump_build(map, parent)
	dump["barriers"] = await _barriers(map)
	dump["quality"] = _quality(map)
	parent.free()
	# ---- a second build in the same run must dump the same (nothing in the map may depend on run state)
	var parent2 := Node3D.new()
	parent2.name = "Arena"
	root.add_child(parent2)
	var map2: RefCounted = MB.new()
	map2.call("build", parent2)
	await physics_frame
	var dump2 := _dump_build(map2, parent2)
	for key: String in dump2:
		_check(JSON.stringify(dump2[key], "", false, true) == JSON.stringify(dump[key], "", false, true),
			"a second build dumps the same %s" % key)
	parent2.free()
	# ---- the file
	var data := {"meta": _meta()}
	for key: String in dump:
		data[key] = dump[key]
	var text := _json_text(data)
	for leak: String in ["<Object#", "<null>", "<EncodedObjectAsID", "<Freed Object>"]:
		_check(not text.contains(leak), "no Godot object text (%s) in map_dump.json" % leak)
	var back: Variant = JSON.parse_string(text)
	_check(back is Dictionary and JSON.stringify(back, "", true) == JSON.stringify(JSON.parse_string(JSON.stringify(data)), "", true),
		"map_dump.json parses back to the same data")
	DirAccess.make_dir_recursive_absolute(out)
	var f := FileAccess.open(out.path_join("map_dump.json"), FileAccess.WRITE)
	_check(f != null, "map_dump.json can be written to the output folder")
	if f != null:
		f.store_string(text)
		f.close()
	var c: Dictionary = data.counts
	print("[golden] map_dump.json: %d nodes, %d colliders, %d batch surfaces (%d vertices), %d prop placements, %d obstacles, %d cover points"
		% [c.nodes, c.colliders, c.batch_surfaces, c.batch_vertices, c.set_instances_total, c.obstacles, c.cover_points])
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


func _v2(v: Vector2) -> Array:
	return [_f(v.x), _f(v.y)]


func _v3(v: Vector3) -> Array:
	return [_f(v.x), _f(v.y), _f(v.z)]


## A number of the api block: Godot's own value, not rounded (only a -0 becomes 0).
func _exact(x: float) -> float:
	return 0.0 if x == 0.0 else x


func _v3_exact(v: Vector3) -> Array:
	return [_exact(v.x), _exact(v.y), _exact(v.z)]


func _col(c: Color) -> Array:
	return [_f(c.r), _f(c.g), _f(c.b), _f(c.a)]


func _basis(b: Basis) -> Array:
	return [_f(b.x.x), _f(b.x.y), _f(b.x.z), _f(b.y.x), _f(b.y.y), _f(b.y.z), _f(b.z.x), _f(b.z.y), _f(b.z.z)]


func _xf(t: Transform3D) -> Dictionary:
	return {"pos": _v3(t.origin), "basis": _basis(t.basis)}


func _rect(r: Rect2) -> Array:
	return [_f(r.position.x), _f(r.position.y), _f(r.size.x), _f(r.size.y)]


func _aabb(a: AABB) -> Array:
	return [_f(a.position.x), _f(a.position.y), _f(a.position.z), _f(a.size.x), _f(a.size.y), _f(a.size.z)]


func _tex_name(t: Texture2D) -> String:
	var p := t.resource_path
	if p.begins_with("res://assets/textures/"):
		return p.get_file().get_basename()
	return p.trim_prefix("res://") if p != "" else "(embedded %s)" % t.resource_name


func _val(v: Variant) -> Variant:
	match typeof(v):
		TYPE_NIL:
			return null
		TYPE_BOOL, TYPE_INT, TYPE_STRING:
			return v
		TYPE_FLOAT:
			return _f(v)
		TYPE_STRING_NAME, TYPE_NODE_PATH:
			return String(v)
		TYPE_COLOR:
			return _col(v)
		TYPE_VECTOR2:
			return _v2(v)
		TYPE_VECTOR3:
			return _v3(v)
		TYPE_RECT2:
			return _rect(v)
		TYPE_AABB:
			return _aabb(v)
		TYPE_BASIS:
			return _basis(v)
		TYPE_TRANSFORM3D:
			return _xf(v)
		TYPE_ARRAY:
			var a := []
			for e: Variant in v:
				a.append(_val(e))
			return a
		TYPE_DICTIONARY:
			var d := {}
			for k: Variant in v:
				d[str(k)] = _val(v[k])
			return d
		TYPE_OBJECT:
			if v == null:
				return null          # an empty texture slot
			if v is Texture2D:
				return _tex_name(v)
			if v is Resource:
				return "(%s)" % (v as Resource).get_class()
	return str(v)


func _props(obj: Object, names: Array) -> Dictionary:
	var d := {}
	for n: String in names:
		if n in obj:
			d[n] = _val(obj.get(n))
	return d


# ---------------------------------------------------------------- the build

func _meta() -> Dictionary:
	var sources := {}
	for s: String in SOURCES + _glb_files:
		sources[s] = FileAccess.get_sha256("res://" + s)
	return {"about": "Golden of the Godot map CARGO CAGE (scripts/map_builder.gd + map_kit.gd) for the Unity port's world "
		+ "lane, made by Goldens/World/make_map_dump.gd (its header says how to run it and what each part holds). "
		+ "Regenerate when the pin moves and a source below changed (PLAN 0.1).",
		"pin": pin, "godot": String(Engine.get_version_info().string), "sources_sha256": sources,
		"space": "Godot: right-handed, +Y up, -Z forward, metres, radians; numbers rounded to 1e-6, except the api block's (exact)"}


func _dump_build(map: RefCounted, parent: Node3D) -> Dictionary:
	var kit: RefCounted = map.get("kit")
	_mat_keys.clear()
	var mats: Dictionary = kit.get("_mats")
	for key: String in mats:
		_mat_keys[mats[key]] = key
	var nodes: Array[Node] = []
	_paths.clear()
	_walk(parent, "", nodes)
	var d := {}
	d["constants"] = _constants(kit)
	var rect: Rect2 = map.get("map_rect")
	d["api"] = {"map_name": map.get("map_name"), "spawn_a": _v3_exact(map.get("spawn_a")),
		"spawn_a_yaw": _exact(map.get("spawn_a_yaw")), "spawn_b": _v3_exact(map.get("spawn_b")),
		"spawn_b_yaw": _exact(map.get("spawn_b_yaw")),
		"map_rect": [_exact(rect.position.x), _exact(rect.position.y), _exact(rect.size.x), _exact(rect.size.y)],
		"zone_center": _v3_exact(map.get("zone_center")), "zone_start_radius": _exact(map.get("zone_start_radius"))}
	d["counts"] = {}
	var env: WorldEnvironment = map.get("env")
	var e := env.environment
	var envd := {"node": _paths[env]}
	envd.merge(_props(e, ENV_PROPS))
	var sky_mat: Material = e.sky.sky_material if e.sky != null else null
	envd["sky_material"] = sky_mat.get_class() if sky_mat != null else null
	if sky_mat != null:
		envd["sky"] = _props(sky_mat, SKY_PROPS)
	d["environment"] = envd
	var lights := []
	for n in nodes:
		if n is Light3D:
			var l := {"node": _paths[n], "class": n.get_class(), "direction": _v3(-(n as Node3D).global_transform.basis.z)}
			l.merge(_xf((n as Node3D).global_transform))
			l.merge(_props(n, LIGHT_PROPS))
			lights.append(l)
	d["lights"] = lights
	var nav: NavigationRegion3D = map.get("nav")
	var navd := {"node": _paths[nav]}
	navd.merge(_props(nav.navigation_mesh, NAV_PROPS))
	d["navigation"] = navd
	var node_list := []
	for n in nodes:
		node_list.append(_node_entry(n))
	d["nodes"] = node_list
	d["colliders"] = _colliders(nodes)
	d["materials"] = _materials(kit)
	d["glb_materials"] = {}
	var batches := []
	var bsurf := []
	for n in nodes:
		if n is MeshInstance3D and String(n.name).begins_with("Batch_"):
			var mi := n as MeshInstance3D
			var keys := []
			for i in mi.mesh.get_surface_count():
				keys.append(_mat_name(mi.mesh.surface_get_material(i), d.glb_materials, ""))
				var s := {"batch": String(n.name).trim_prefix("Batch_"), "surface": i, "mat": keys[i]}
				s.merge(_surface_stats(mi.mesh, i))
				bsurf.append(s)
			batches.append({"node": _paths[n], "batch": String(n.name).trim_prefix("Batch_"), "layers": mi.layers,
				"cast_shadow": mi.cast_shadow, "visible": mi.visible, "mats": keys})
	d["batches"] = batches
	d["batch_surfaces"] = bsurf
	_sets(kit, nodes, d)
	var obstacles := []
	for r: Rect2 in map.get("obstacles"):
		obstacles.append(_rect(r))
	d["obstacles"] = obstacles
	var cover := []
	for p: Vector3 in map.get("cover_points"):
		cover.append(_v3(p))
	d["cover_points"] = cover
	d["counts"] = _counts(nodes, d)
	_self_checks(map, nodes, d)
	return d


## Every node under `n` in creation order (depth first), with its dump path in _paths.
func _walk(n: Node, path: String, list: Array[Node]) -> void:
	var total := {}
	for c in n.get_children():
		var b := _base_name(c)
		total[b] = int(total.get(b, 0)) + 1
	var seen := {}
	for c in n.get_children():
		var b := _base_name(c)
		var k: int = seen.get(b, 0)
		seen[b] = k + 1
		var nm := b if int(total[b]) == 1 else "%s#%d" % [b, k]
		var p := nm if path == "" else path + "/" + nm
		_paths[c] = p
		list.append(c)
		_walk(c, p, list)


## "@Props_c40@17" (a name Godot made unique with a global counter) -> "Props_c40"; an unnamed node -> its class.
func _base_name(n: Node) -> String:
	var s := String(n.name)
	if not s.begins_with("@"):
		return s
	var parts := s.split("@", false)
	return parts[0] if parts.size() >= 2 else n.get_class()


func _constants(kit: RefCounted) -> Dictionary:
	var d := {}
	var cm := MB.get_script_constant_map()
	for k: String in cm:
		if typeof(cm[k]) != TYPE_OBJECT:
			d[k] = _val(cm[k])
	var km := (kit.get_script() as GDScript).get_script_constant_map()
	d["Kit.PROPS"] = km.get("PROPS")
	d["Kit.TEX"] = km.get("TEX")
	var fighter: GDScript = load("res://scripts/fighter.gd")
	d["Fighter.LAYER_WORLD"] = fighter.get_script_constant_map().get("LAYER_WORLD")
	return d


func _node_entry(n: Node) -> Dictionary:
	var d := {"path": _paths[n], "class": n.get_class()}
	if n is Node3D:
		var t := (n as Node3D).global_transform
		d["pos"] = _v3(t.origin)
		d["rot"] = _v3(t.basis.get_euler())
		d["scale"] = _v3(t.basis.get_scale())
	if n is VisualInstance3D:
		d["layers"] = (n as VisualInstance3D).layers
		d["visible"] = (n as Node3D).visible
	if n is GeometryInstance3D:
		d["cast_shadow"] = (n as GeometryInstance3D).cast_shadow
	if n is MeshInstance3D:
		var m := (n as MeshInstance3D).mesh
		d["mesh_aabb"] = _aabb(m.get_aabb())
		d["surfaces"] = m.get_surface_count()
	if n is MultiMeshInstance3D:
		var mm := (n as MultiMeshInstance3D).multimesh
		d["instances"] = mm.instance_count
		d["use_colors"] = mm.use_colors
		d["mesh_aabb"] = _aabb(mm.mesh.get_aabb())
		d["surfaces"] = mm.mesh.get_surface_count()
	if n is CollisionObject3D:
		d["collision_layer"] = (n as CollisionObject3D).collision_layer
		d["collision_mask"] = (n as CollisionObject3D).collision_mask
	if n is CollisionShape3D:
		var cs := n as CollisionShape3D
		d["shape"] = cs.shape.get_class() if cs.shape != null else null
		if cs.shape is BoxShape3D:
			d["size"] = _v3((cs.shape as BoxShape3D).size)
		d["disabled"] = cs.disabled
	if n is Light3D:
		d["color"] = _col((n as Light3D).light_color)
		d["energy"] = _f((n as Light3D).light_energy)
	return d


func _colliders(nodes: Array[Node]) -> Array:
	var list := []
	for n in nodes:
		if not (n is StaticBody3D):
			continue
		var body := n as StaticBody3D
		var shapes := body.get_children().filter(func(c: Node) -> bool: return c is CollisionShape3D)
		_check(shapes.size() == 1 and (shapes[0] as CollisionShape3D).shape is BoxShape3D,
			"%s has one CollisionShape3D with a BoxShape3D" % _paths[n])
		if shapes.is_empty():
			continue
		var cs := shapes[0] as CollisionShape3D
		var e := {"i": list.size(), "body": _paths[n], "parent": _paths[body.get_parent()]}
		e.merge(_xf(cs.global_transform))
		e["size"] = _v3((cs.shape as BoxShape3D).size) if cs.shape is BoxShape3D else null
		e["layer"] = body.collision_layer
		e["mask"] = body.collision_mask
		e["disabled"] = cs.disabled
		list.append(e)
	return list


func _shader_name(code: String) -> String:
	if code.contains("open_inside"):
		return "container"
	if code.contains("float edge"):
		return "barrier_floor"
	if code.contains("base_glow"):
		return "barrier_wall"
	return "unknown"


func _material_entry(m: Material) -> Dictionary:
	var d := {"class": m.get_class()}
	if m is ShaderMaterial:
		var sm := m as ShaderMaterial
		d["shader"] = _shader_name(sm.shader.code)
		d["shader_sha256"] = sm.shader.code.sha256_text()
		var params := {}
		for u: Dictionary in sm.shader.get_shader_uniform_list():
			params[String(u.name)] = _val(sm.get_shader_parameter(u.name))
		d["params"] = params
	elif m is BaseMaterial3D:
		d.merge(_props(m, STD_PROPS))
	return d


func _materials(kit: RefCounted) -> Dictionary:
	var d := {}
	var mats: Dictionary = kit.get("_mats")
	for key: String in mats:
		d[key] = _material_entry(mats[key])
	return d


## The material's kit key; a GLB's own material -> "glb:<file>/<name>" (its values go to glb_materials).
func _mat_name(m: Material, glb: Dictionary, file: String) -> String:
	if m == null:
		return "(none)"
	if _mat_keys.has(m):
		return _mat_keys[m]
	var id := "%s/%s" % [file, m.resource_name]
	glb[id] = _material_entry(m)
	return "glb:" + id


## An order-free fingerprint of one surface: counts, AABB, triangle area and the sums of the vertex data.
func _surface_stats(mesh: Mesh, i: int) -> Dictionary:
	var arr := mesh.surface_get_arrays(i)
	var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
	var nrm: Variant = arr[Mesh.ARRAY_NORMAL]
	var uv: Variant = arr[Mesh.ARRAY_TEX_UV]
	var col: Variant = arr[Mesh.ARRAY_COLOR]
	var idx: Variant = arr[Mesh.ARRAY_INDEX]
	var index := PackedInt32Array(idx) if idx is PackedInt32Array else PackedInt32Array()
	var d := {"verts": verts.size(), "indices": index.size()}
	var tris := index.size() / 3 if index.size() > 0 else verts.size() / 3
	d["tris"] = tris
	var area := 0.0
	for t in tris:
		var a: Vector3 = verts[index[t * 3]] if index.size() > 0 else verts[t * 3]
		var b: Vector3 = verts[index[t * 3 + 1]] if index.size() > 0 else verts[t * 3 + 1]
		var c: Vector3 = verts[index[t * 3 + 2]] if index.size() > 0 else verts[t * 3 + 2]
		area += 0.5 * (b - a).cross(c - a).length()
	d["area"] = _f(area)
	var mn := Vector3(INF, INF, INF)
	var mx := Vector3(-INF, -INF, -INF)
	var s := [0.0, 0.0, 0.0]
	var q := [0.0, 0.0, 0.0]
	for v in verts:
		mn = mn.min(v)
		mx = mx.max(v)
		for k in 3:
			s[k] += v[k]
			q[k] += v[k] * v[k]
	d["aabb"] = _aabb(AABB(mn, mx - mn)) if verts.size() > 0 else null
	d["sum_pos"] = [_f(s[0]), _f(s[1]), _f(s[2])]
	d["sum_pos2"] = [_f(q[0]), _f(q[1]), _f(q[2])]
	if nrm is PackedVector3Array:
		var sn := [0.0, 0.0, 0.0]
		for v: Vector3 in nrm:
			for k in 3:
				sn[k] += v[k]
		d["sum_nrm"] = [_f(sn[0]), _f(sn[1]), _f(sn[2])]
	if uv is PackedVector2Array:
		var su := [0.0, 0.0]
		for v: Vector2 in uv:
			su[0] += v.x
			su[1] += v.y
		d["sum_uv"] = [_f(su[0]), _f(su[1])]
	if col is PackedColorArray and (col as PackedColorArray).size() > 0:
		var sc := [0.0, 0.0, 0.0, 0.0]
		for v: Color in col:
			sc[0] += v.r
			sc[1] += v.g
			sc[2] += v.b
			sc[3] += v.a
		d["sum_col"] = [_f(sc[0]), _f(sc[1]), _f(sc[2]), _f(sc[3])]
	return d


## map_kit.gd's prop sets: the placements (kit._sets), the parts (kit.prop_parts or the fallback mesh) and
## their MultiMeshInstance3D nodes ("Props_<set>", one per part, in part order).
func _sets(kit: RefCounted, nodes: Array[Node], d: Dictionary) -> void:
	var sets := []
	var inst := []
	var parts_out := []
	var psurf := []
	var all_sets: Dictionary = kit.get("_sets")
	for set_name: String in kit.get("_set_order"):
		var s: Dictionary = all_sets[set_name]
		var xfs: Array = s.xforms
		var file := String(s.file)
		var glb_path := String(kit.get_script().get_script_constant_map().PROPS) + file + ".glb"
		var glb_found := ResourceLoader.exists(glb_path)
		if glb_found and not _glb_files.has(glb_path.trim_prefix("res://")):
			_glb_files.append(glb_path.trim_prefix("res://"))
		var parts: Array = kit.call("prop_parts", file)
		var mmis := []
		for n in nodes:
			if n is MultiMeshInstance3D and _base_name(n) == "Props_" + set_name:
				mmis.append(n)
		var n_parts := 0 if xfs.is_empty() else (parts.size() if not parts.is_empty() else 1)
		sets.append({"set": set_name, "file": file, "glb": glb_found, "overrides": _val(s.overrides), "shadow": s.shadow,
			"layers": s.layers, "colors_on": s.colors_on, "placements": xfs.size(), "parts": n_parts,
			"fallback": _val(s.fallback)})
		_check(mmis.size() == n_parts, "set %s: %d MultiMeshInstance3D nodes for %d parts" % [set_name, mmis.size(), n_parts])
		_check(glb_found == not parts.is_empty(), "set %s: the GLB %s is drawn when it exists" % [set_name, file])
		for i in xfs.size():
			var e := {"set": set_name, "i": i}
			e.merge(_xf(xfs[i]))
			e["color"] = _col(s.colors[i])
			inst.append(e)
		for k in mmis.size():
			var mmi := mmis[k] as MultiMeshInstance3D
			var mm := mmi.multimesh
			var local: Transform3D = (parts[k][1] as Transform3D) if not parts.is_empty() else Transform3D.IDENTITY
			_check(mm.instance_count == xfs.size(), "%s draws every placement of %s" % [_paths[mmi], set_name])
			var keys := []
			for i in mm.mesh.get_surface_count():
				keys.append(_mat_name(mm.mesh.surface_get_material(i), d.glb_materials, file))
				var ps := {"set": set_name, "part": k, "surface": i, "mat": keys[i]}
				ps.merge(_surface_stats(mm.mesh, i))
				psurf.append(ps)
			var pe := {"set": set_name, "part": k, "node": _paths[mmi], "local": _xf(local), "mesh_aabb": _aabb(mm.mesh.get_aabb()),
				"layers": mmi.layers, "cast_shadow": mmi.cast_shadow, "use_colors": mm.use_colors, "mats": keys}
			parts_out.append(pe)
	d["sets"] = sets
	d["set_instances"] = inst
	d["set_parts"] = parts_out
	d["part_surfaces"] = psurf


func _counts(nodes: Array[Node], d: Dictionary) -> Dictionary:
	var by_class := {}
	for n in nodes:
		by_class[n.get_class()] = int(by_class.get(n.get_class(), 0)) + 1
	var cols: Array = d.colliders
	var nav := 0
	var decor := 0
	var disabled := 0
	for c: Dictionary in cols:
		nav += 1 if String(c.parent) == "Navigation" else 0
		decor += 1 if String(c.parent) == "Decor" else 0
		disabled += 1 if c.disabled else 0
	var verts := 0
	var tris := 0
	for s: Dictionary in d.batch_surfaces:
		verts += int(s.verts)
		tris += int(s.tris)
	var per_set := {}
	var per_set_parts := {}
	var total := 0
	for s: Dictionary in d.sets:
		per_set[s.set] = s.placements
		per_set_parts[s.set] = s.parts
		total += int(s.placements)
	return {"nodes": nodes.size(), "by_class": by_class, "colliders": cols.size(), "colliders_navigation": nav,
		"colliders_decor": decor, "colliders_disabled": disabled, "batches": (d.batches as Array).size(),
		"batch_surfaces": (d.batch_surfaces as Array).size(), "batch_vertices": verts, "batch_triangles": tris,
		"set_instances": per_set, "set_instances_total": total, "set_parts": per_set_parts,
		"materials": (d.materials as Dictionary).size(), "glb_materials": (d.glb_materials as Dictionary).size(),
		"obstacles": (d.obstacles as Array).size(), "cover_points": (d.cover_points as Array).size()}


func _self_checks(map: RefCounted, nodes: Array[Node], d: Dictionary) -> void:
	var hx: float = MB.get_script_constant_map().HX
	var api: Dictionary = d.api
	_check(api.spawn_a == [-hx - 2.0, 0.0, 0.0] and api.spawn_b == [hx + 2.0, 0.0, 0.0],
		"the spawns sit 2 m into the alcoves (%s, %s)" % [str(api.spawn_a), str(api.spawn_b)])
	# the api block is written in full: what the file gives back is what arena.gd reads. The yaws and the radius
	# are doubles and read back exactly; the Vector3s and the Rect2 hold 32-bit floats and are compared as they
	# read back into those types (Godot's own JSON reader can miss the last digit of a long double, e.g.
	# -15.600000381469727; a correctly rounding reader - C#, JavaScript, Python - does not)
	var back: Variant = JSON.parse_string(JSON.stringify(api, "", false, true))
	_check(back is Dictionary, "the api block parses back")
	if back is Dictionary:
		for key: String in ["spawn_a_yaw", "spawn_b_yaw", "zone_start_radius"]:
			_check(float(back[key]) == float(map.get(key)),
				"api.%s reads back as Godot's own %s" % [key, String.num_scientific(float(map.get(key)))])
		for key: String in ["spawn_a", "spawn_b", "zone_center"]:
			var v: Array = back[key]
			_check(Vector3(v[0], v[1], v[2]) == map.get(key), "api.%s reads back as Godot's own Vector3" % key)
		var r: Array = back.map_rect
		_check(Rect2(r[0], r[1], r[2], r[3]) == map.get("map_rect"), "api.map_rect reads back as Godot's own Rect2")
	var layer_world: int = d.constants["Fighter.LAYER_WORLD"]
	for c: Dictionary in d.colliders:
		_check(int(c.layer) == layer_world and int(c.mask) == 0, "collider %s is on LAYER_WORLD with mask 0" % c.body)
	for s: Dictionary in d.batch_surfaces:
		_check(not String(s.mat).begins_with("glb:") and s.mat != "(none)", "batch %s surface %d has a kit material" % [s.batch, s.surface])
		_check(int(s.verts) > 0 and int(s.tris) > 0, "batch %s surface %d (%s) has geometry" % [s.batch, s.surface, s.mat])
	var shapes: Array = map.get("_barrier_shapes")
	_check(shapes.size() == 2, "two spawn barriers")
	var counted := 0
	for n in nodes:
		counted += 1 if _paths.has(n) else 0
	_check(counted == nodes.size() and nodes.size() == _paths.size(), "every node has one dump path")


# ---------------------------------------------------------------- barriers and quality

func _barrier_state(map: RefCounted) -> Dictionary:
	var vis := []
	for n: Node3D in map.get("_barrier_vis"):
		vis.append(n.visible)
	var dis := []
	for cs: CollisionShape3D in map.get("_barrier_shapes"):
		dis.append(cs.disabled)
	return {"visible": vis, "disabled": dis}


func _barriers(map: RefCounted) -> Dictionary:
	var d := {}
	var vis := []
	for n: Node3D in map.get("_barrier_vis"):
		vis.append(_paths[n])
	d["vis"] = vis
	var bodies := []
	for cs: CollisionShape3D in map.get("_barrier_shapes"):
		bodies.append(_paths[cs.get_parent()])
	d["bodies"] = bodies
	var rids := []
	var by_rid := {}
	for cs: CollisionShape3D in map.get("_barrier_shapes"):
		by_rid[(cs.get_parent() as CollisionObject3D).get_rid()] = _paths[cs.get_parent()]
	for rid: RID in map.call("barrier_bodies"):
		rids.append(by_rid.get(rid, "(unknown)"))
	d["barrier_bodies"] = rids
	d["after_build"] = _barrier_state(map)
	map.call("set_barriers", true)
	await process_frame          # set_barriers sets "disabled" deferred
	await physics_frame
	d["on"] = _barrier_state(map)
	map.call("set_barriers", false)
	await process_frame
	await physics_frame
	d["off"] = _barrier_state(map)
	_check(d.on.visible == [true, true] and d.on.disabled == [false, false], "set_barriers(true) shows and enables both barriers")
	_check(d.off.visible == [false, false] and d.off.disabled == [true, true], "set_barriers(false) hides and disables both barriers")
	return d


func _quality(map: RefCounted) -> Dictionary:
	var d := {}
	for g in 4:
		map.call("apply_quality", g)
		var vis := {}
		for n: Node3D in map.get("_minor"):
			vis[_paths[n]] = n.visible
		var sh := {}
		for gi: GeometryInstance3D in map.get("_small"):
			sh[_paths[gi]] = gi.cast_shadow
		d[str(g)] = {"minor_visible": vis, "small_cast_shadow": sh}
	return d


# ---------------------------------------------------------------- the JSON text

## One top-level key per line; a list of records or a map of records gets one record per line.
func _json_text(data: Dictionary) -> String:
	var lines := PackedStringArray(["{"])
	var keys := data.keys()
	for ki in keys.size():
		var k: String = keys[ki]
		var block := JSON.stringify(data[k], "", false, true) if k == "api" else _block(data[k])
		lines.append(JSON.stringify(k) + ": " + block + ("," if ki < keys.size() - 1 else ""))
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
