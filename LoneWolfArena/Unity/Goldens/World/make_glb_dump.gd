extends SceneTree
## Godot-made golden of the prop GLB models as the Godot game imports and shows them, for the Unity port's world lane
## (PLAN 2.8; lanes/world.txt STEP 1c "GLB import"): every assets/props/*.glb at the pin, loaded through Godot's own
## glTF importer (each file's .import settings) and read back from the instantiated scene. The EditMode test
## Tests/Game/World/GlbImportTests.cs compares the same files as glTFast imports them in Unity
## (Assets/WolfArena/Resources/Art/props, a gun's in Resources/Art/weapons, loaded by name) with it: sizes, axes
## (GodotSpace.GlbTurn), triangle winding, normals, UVs, the marker nodes (a gun's Muzzle and LeftHand) and the models'
## own materials and textures.
##
## Run it with Godot 4.7.2 on the world lane's worktree (its Godot files are the pin's), with the lane's own user
## folder (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/world/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_glb_dump.gd -- <absolute output folder> <pin>
## It writes <output folder>/glb_dump.json and nothing else (no user:// file). Compare it with the one here (`cmp`)
## and copy it over when the pin moved and a GLB changed (PLAN 0.1: regenerate). Exit code 0: written and every
## self-check passed; 1: a self-check failed (each one printed as "[golden] FAIL"); 2: wrong arguments.
## Deterministic: a second run writes the same bytes.
##
## THE FILE. Godot space, which for a GLB is glTF's own (Godot imports glTF as it is: right-handed, +Y up, metres; a
## gun's barrel points to -Z, Godot's front); numbers rounded to 1e-6; a colour is [r, g, b, a] as Godot's material
## holds it (sRGB, 0..1); a basis is its three columns [x.x, x.y, x.z, y.x, y.y, y.z, z.x, z.y, z.z]; an AABB
## [x, y, z, w, h, d] (position, size). One record per line, sorted by file, then in Godot's node order.
##   meta       the pin, Godot's version
##   glbs       every GLB: file, sha256, bytes; root (the imported scene's root: its class and child count; its
##              transform is the identity); import, the .import [params] that change geometry (PARAMS)
##   nodes      every node under each root: file, path (from the root), name, class, pos and basis in the root's space
##              (the glTF scene's space; the root's own transform is the identity)
##   surfaces   every surface of every MeshInstance3D: file, node, surface (its index), material (the glTF material's
##              name), then its geometry in the root's space: verts, indices, tris, area, aabb, the sums of the
##              positions (sum_pos), the squared positions (sum_pos2), the normals (sum_nrm) and the UVs (sum_uv);
##              tris_cw / tris_ccw: the triangles whose corners turn clockwise / counter-clockwise seen from the side
##              their vertex normals point to (Godot's front faces are clockwise)
##   materials  every material of every GLB: file, name, Godot's StandardMaterial3D values (MAT_PROPS; a texture as
##              "(<class> <resource name>)", the glTF image's name) and emissive_strength (the glTF's
##              KHR_materials_emissive_strength, 1 without it)

const PROPS := "res://assets/props/"
const STEP := 0.000001
## The .import [params] of a GLB that change what the importer makes of its geometry and materials.
const PARAMS := {
	"nodes/root_scale": "root_scale",
	"nodes/apply_root_scale": "apply_root_scale",
	"meshes/ensure_tangents": "ensure_tangents",
	"meshes/generate_lods": "generate_lods",
	"meshes/create_shadow_meshes": "create_shadow_meshes",
	"meshes/light_baking": "light_baking",
	"meshes/force_disable_compression": "force_disable_compression",
	"array_mesh/deduplicate_surfaces": "deduplicate_surfaces",
	"gltf/embedded_image_handling": "embedded_image_handling",
	"materials/extract": "materials_extract"}
## The StandardMaterial3D values Godot's glTF importer sets from a glTF material.
const MAT_PROPS := ["albedo_color", "albedo_texture", "metallic", "roughness", "metallic_texture", "roughness_texture",
	"metallic_specular", "emission_enabled",
	"emission", "emission_energy_multiplier", "emission_texture", "normal_enabled", "normal_texture", "transparency",
	"alpha_scissor_threshold", "cull_mode", "shading_mode", "vertex_color_use_as_albedo", "texture_filter"]

var fails := 0


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: godot --headless --path <game> -s make_glb_dump.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	var out: String = args[0]
	var pin: String = args[1].strip_edges()
	var data := _dump()
	var again := _dump()
	_check(JSON.stringify(again) == JSON.stringify(data), "a second load of every GLB dumps the same")
	data["meta"] = {"about": "Golden of the prop GLB models (assets/props/*.glb) as the Godot game imports and shows them, "
		+ "for the Unity port's world lane, made by Goldens/World/make_glb_dump.gd (its header says how to run it and "
		+ "what each part holds). Regenerate when the pin moves and a GLB changed (PLAN 0.1).",
		"pin": pin, "godot": String(Engine.get_version_info().string),
		"space": "Godot (= glTF for a GLB): right-handed, +Y up, metres, a gun's barrel towards -Z (Godot's front); "
			+ "numbers rounded to 1e-6"}
	var ordered := {"meta": data.meta, "glbs": data.glbs, "nodes": data.nodes, "surfaces": data.surfaces,
		"materials": data.materials}
	var text := _json_text(ordered)
	for leak: String in ["<Object#", "<null>", "<EncodedObjectAsID", "<Freed Object>"]:
		_check(not text.contains(leak), "no Godot object text (%s) in glb_dump.json" % leak)
	_check(JSON.parse_string(text) is Dictionary, "glb_dump.json parses")
	DirAccess.make_dir_recursive_absolute(out)
	var fa := FileAccess.open(out.path_join("glb_dump.json"), FileAccess.WRITE)
	_check(fa != null, "glb_dump.json can be written to the output folder")
	if fa != null:
		fa.store_string(text)
		fa.close()
	print("[golden] glb_dump.json: %d GLBs, %d nodes, %d surfaces, %d materials" % [(data.glbs as Array).size(),
		(data.nodes as Array).size(), (data.surfaces as Array).size(), (data.materials as Array).size()])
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


func _col(c: Color) -> Array:
	return [_f(c.r), _f(c.g), _f(c.b), _f(c.a)]


func _basis(b: Basis) -> Array:
	return [_f(b.x.x), _f(b.x.y), _f(b.x.z), _f(b.y.x), _f(b.y.y), _f(b.y.z), _f(b.z.x), _f(b.z.y), _f(b.z.z)]


func _aabb(a: AABB) -> Array:
	return [_f(a.position.x), _f(a.position.y), _f(a.position.z), _f(a.size.x), _f(a.size.y), _f(a.size.z)]


func _val(v: Variant) -> Variant:
	match typeof(v):
		TYPE_NIL:
			return null
		TYPE_BOOL, TYPE_INT, TYPE_STRING:
			return v
		TYPE_FLOAT:
			return _f(v)
		TYPE_COLOR:
			return _col(v)
		TYPE_VECTOR3:
			return _v3(v)
		TYPE_OBJECT:
			if v == null:
				return null          # an empty texture slot
			if v is Resource:
				return "(%s %s)" % [(v as Resource).get_class(), (v as Resource).resource_name]
	return str(v)


# ---------------------------------------------------------------- the GLBs

## Every GLB of assets/props, sorted.
func _files() -> Array[String]:
	var out: Array[String] = []
	for f: String in DirAccess.get_files_at(PROPS):
		if f.get_extension() == "glb":
			out.append(f)
	out.sort()
	return out


func _dump() -> Dictionary:
	var d := {"glbs": [], "nodes": [], "surfaces": [], "materials": []}
	var files := _files()
	_check(not files.is_empty(), "assets/props has GLB files")
	for f: String in files:
		_glb(f, d)
	return d


func _glb(file: String, d: Dictionary) -> void:
	var path := PROPS + file
	var cf := ConfigFile.new()
	_check(cf.load(path + ".import") == OK, "%s has its .import" % file)
	_check(cf.get_value("remap", "importer", "") == "scene", "%s is imported as a scene" % file)
	var imp := {}
	for key: String in PARAMS:
		_check(cf.has_section_key("params", key), "%s.import has %s" % [file, key])
		imp[PARAMS[key]] = _val(cf.get_value("params", key, null))
	var ps := load(path) as PackedScene
	_check(ps != null, "%s loads as a scene" % file)
	if ps == null:
		return
	var root := ps.instantiate() as Node3D
	_check(root != null, "%s: its root is a Node3D" % file)
	if root == null:
		return
	_check(root.transform.is_equal_approx(Transform3D.IDENTITY), "%s: the root's transform is the identity" % file)
	(d.glbs as Array).append({"file": file, "sha256": FileAccess.get_sha256(path),
		"bytes": FileAccess.get_file_as_bytes(path).size(), "root": {"class": root.get_class(),
		"children": root.get_child_count()}, "import": imp})
	var mats := {}          # material name -> the material (in first-use order)
	var names := {}
	for n: Node in root.find_children("*", "", true, false):
		var xf := _to_root(n, root)
		(d.nodes as Array).append({"file": file, "path": String(root.get_path_to(n)), "name": String(n.name),
			"class": n.get_class(), "pos": _v3(xf.origin), "basis": _basis(xf.basis)})
		_check(not names.has(n.name), "%s: node names are unique (%s)" % [file, n.name])
		names[n.name] = true
		if n is MeshInstance3D and (n as MeshInstance3D).mesh != null:
			var mesh := (n as MeshInstance3D).mesh
			for i in mesh.get_surface_count():
				var m := mesh.surface_get_material(i)
				_check(m is StandardMaterial3D, "%s/%s surface %d: a StandardMaterial3D" % [file, n.name, i])
				var mname := m.resource_name if m != null else "(none)"
				_check(not mats.has(mname), "%s: each material is used by one surface (%s)" % [file, mname])
				if m != null:
					mats[mname] = m
				var rec := {"file": file, "node": String(n.name), "surface": i, "material": mname}
				rec.merge(_surface_stats(mesh, i, xf))
				(d.surfaces as Array).append(rec)
	var gltf := _gltf_materials(path)
	for mname: String in mats:
		var m: StandardMaterial3D = mats[mname]
		var rec := {"file": file, "name": mname}
		for p: String in MAT_PROPS:
			rec[p] = _val(m.get(p))
		var g: Dictionary = gltf.get(mname, {})
		_check(not g.is_empty(), "%s: material %s is in the glTF" % [file, mname])
		rec["emissive_strength"] = _f(float(g.get("extensions", {}).get("KHR_materials_emissive_strength", {}).get(
			"emissiveStrength", 1.0)))
		(d.materials as Array).append(rec)
	root.free()


## The node's transform in the root's space (the product of its and its parents' transforms below the root).
func _to_root(n: Node, root: Node) -> Transform3D:
	var xf := Transform3D.IDENTITY
	var p: Node = n
	while p != null and p != root:
		if p is Node3D:
			xf = (p as Node3D).transform * xf
		p = p.get_parent()
	return xf


## The glTF's own materials by name, read from the GLB's JSON chunk (Godot keeps no emissive strength apart).
func _gltf_materials(path: String) -> Dictionary:
	var b := FileAccess.get_file_as_bytes(path)
	var out := {}
	_check(b.size() > 20 and b.slice(0, 4).get_string_from_ascii() == "glTF", "%s is a binary glTF" % path.get_file())
	if b.size() <= 20:
		return out
	var json_len := b.decode_u32(12)
	_check(b.slice(16, 20).get_string_from_ascii() == "JSON", "%s: its first chunk is JSON" % path.get_file())
	var j: Variant = JSON.parse_string(b.slice(20, 20 + json_len).get_string_from_utf8())
	_check(j is Dictionary, "%s: its JSON parses" % path.get_file())
	if j is Dictionary:
		for m: Dictionary in (j as Dictionary).get("materials", []):
			out[String(m.get("name", ""))] = m
	return out


## An order-free fingerprint of one surface in the root's space (positions through xf, normals through its basis),
## and the turn of its triangles against their normals.
func _surface_stats(mesh: Mesh, i: int, xf: Transform3D) -> Dictionary:
	var arr := mesh.surface_get_arrays(i)
	var raw: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
	var nrm_raw: Variant = arr[Mesh.ARRAY_NORMAL]
	var uv: Variant = arr[Mesh.ARRAY_TEX_UV]
	var idx: Variant = arr[Mesh.ARRAY_INDEX]
	var index := PackedInt32Array(idx) if idx is PackedInt32Array else PackedInt32Array()
	var nb := xf.basis.inverse().transposed()
	var verts := PackedVector3Array()
	for v in raw:
		verts.append(xf * v)
	var nrm := PackedVector3Array()
	if nrm_raw is PackedVector3Array:
		for v: Vector3 in nrm_raw:
			nrm.append((nb * v).normalized())
	_check(mesh.surface_get_primitive_type(i) == Mesh.PRIMITIVE_TRIANGLES, "surface %d: triangles" % i)
	_check(nrm.size() == verts.size(), "surface %d: a normal per vertex" % i)
	var d := {"verts": verts.size(), "indices": index.size()}
	var tris := index.size() / 3 if index.size() > 0 else verts.size() / 3
	d["tris"] = tris
	var area := 0.0
	var cw := 0
	var ccw := 0
	for t in tris:
		var ia := index[t * 3] if index.size() > 0 else t * 3
		var ib := index[t * 3 + 1] if index.size() > 0 else t * 3 + 1
		var ic := index[t * 3 + 2] if index.size() > 0 else t * 3 + 2
		var cr := (verts[ib] - verts[ia]).cross(verts[ic] - verts[ia])
		area += 0.5 * cr.length()
		var turn := cr.dot(nrm[ia] + nrm[ib] + nrm[ic]) if nrm.size() == verts.size() else 0.0
		if turn < 0.0:
			cw += 1
		elif turn > 0.0:
			ccw += 1
	d["area"] = _f(area)
	d["tris_cw"] = cw
	d["tris_ccw"] = ccw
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
	var sn := [0.0, 0.0, 0.0]
	for v: Vector3 in nrm:
		for k in 3:
			sn[k] += v[k]
	d["sum_nrm"] = [_f(sn[0]), _f(sn[1]), _f(sn[2])]
	_check(uv is PackedVector2Array and (uv as PackedVector2Array).size() == verts.size(), "surface %d: a UV per vertex" % i)
	var su := [0.0, 0.0]
	if uv is PackedVector2Array:
		for v: Vector2 in uv:
			su[0] += v.x
			su[1] += v.y
	d["sum_uv"] = [_f(su[0]), _f(su[1])]
	return d


# ---------------------------------------------------------------- the JSON text

## One top-level key per line; a list of records gets one record per line.
func _json_text(data: Dictionary) -> String:
	var lines := PackedStringArray(["{"])
	var keys := data.keys()
	for ki in keys.size():
		var k: String = keys[ki]
		var v: Variant = data[k]
		var block := JSON.stringify(v, "", false)
		if v is Array:
			var parts := PackedStringArray()
			for e: Variant in v:
				parts.append(JSON.stringify(e, "", false))
			block = "[\n" + ",\n".join(parts) + "\n]"
		lines.append(JSON.stringify(k) + ": " + block + ("," if ki < keys.size() - 1 else ""))
	lines.append("}")
	return "\n".join(lines) + "\n"
