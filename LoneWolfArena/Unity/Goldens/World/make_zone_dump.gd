extends SceneTree
## Godot-made golden of the arena's SAFE-ZONE WALL and of the map's SPAWN-BARRIER shaders for the Unity port's world
## lane (lanes/world.txt STEP 3, "the zone wall and barrier shaders"): scripts/arena.gd _build_zone makes the zone's wall
## (a CylinderMesh with a spatial shader of its own) and _update_zone_mesh places it; scripts/map_kit.gd _barrier_shader
## makes the shaders of the two spawn-barrier materials, "barrier" (the glowing wall across an alcove's mouth) and
## "barrier_floor" (the strip on the floor before it). This script makes them with the game's own code at the pin and
## draws their shaders on a frame of the game's renderer (the Compatibility renderer, OpenGL 3), so that the Unity port
## (Scripts/Game/World/ZoneWall.cs with Shaders/Resources/WorldZone.shader; MapMaterials.BarrierColor with
## WorldBarrier.shader) can be compared with it by an EditMode test (Tests/Game/World/ZoneWallTests.cs).
##
## It needs a display (a frame is drawn and read back), so it runs under xvfb-run with Mesa's software OpenGL, as
## make_look_dump.gd does, with the lane's own user folder (<scratch> is the lane's scratch folder: never write a
## machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg xvfb-run -a -s "-screen 0 680x400x24" godot --path <worktree>/LoneWolfArena \
##       --rendering-driver opengl3 --resolution 640x360 \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_zone_dump.gd -- <absolute output folder> <pin>
## It writes <output folder>/zone_dump.json and nothing else (no user:// file). Exit code 0: written and every
## self-check passed; 1: a self-check failed (each printed as "[golden] FAIL"); 2: wrong arguments or no window of
## 640 x 360. The frame's TIME is the engine's clock, so a second run draws other stripes: compare a new file with the
## one here by its self-checks and the test, not byte for byte (everything but "frame" is the same every run).
##
## THE FILE. Godot space (right-handed, +Y up, -Z forward, metres); numbers rounded to 1e-6. A pixel is [r, g, b], the
## bytes of the frame. Lists hold one record per line.
##   meta     the pin, Godot's version, the renderer and its adapter, the SHA-256 of the sources
##   zone     what _build_zone makes: "mesh" the CylinderMesh's values, "arrays" its one surface (every vertex as
##            [x, y, z, nx, ny, nz, u, v], then the indices), "node" the MeshInstance3D's cast_shadow, layers and
##            visible, "material" its class, the shader code's SHA-256 and render_mode line, and the tint uniform's value
##            (the shader's default: _build_zone sets none); "update" _update_zone_mesh for a few zones (zone_center
##            and zone_radius in, the mesh's scale and global position out)
##   barrier  map_kit.gd mat("barrier") and mat("barrier_floor"): class, the shader code's SHA-256 and render_mode line
##   frame    one frame of four patches, each the game's material on a quad that faces an orthographic camera, so its UV
##            is known at every pixel's centre, under an environment with no tone map, adjustment, glow or fog: with
##            nothing to tone, the renderer draws straight into the 8-bit screen. A shader's ALBEDO is sRGB there
##            (the scene shader's srgb_to_linear makes it linear, its linear_to_srgb writes it out) and the GPU blends
##            those sRGB values: blend_mix gives alpha * linear_to_srgb(srgb_to_linear(ALBEDO)) + (1 - alpha) * the
##            background, blend_add the sum, each in [0, 1]. "time" is the shaders' TIME in that frame, read off three
##            probe strips (ALBEDO white where UV.x < fract(TIME / period): "probes" [period, white pixels of 640]);
##            then per patch its "rect" [left, top, width, height] in pixels, "uv" at its top left and bottom right, its
##            background, and its samples [u, v, r, g, b] at pixel centres:
##              zone_black, zone_white      the zone's material over black and over white (the two give its colour
##                                          and its alpha)
##              barrier_wall, barrier_floor the two barrier materials over black
##            A self-check computes every sample from the shader code's maths (copied below) and the renderer's
##            conversions; each must be within 2 bytes.

const SOURCES := ["scripts/arena.gd", "scripts/map_kit.gd", "scripts/map_builder.gd"]
const W := 640
const H := 360
const PX_M := 32.0                     # pixels a metre: the orthographic camera's size is H / PX_M = 11.25 m
const PROBE_PERIODS := [4096.0, 64.0, 1.0]
const PROBE_TOPS := [244, 276, 308]    # each probe strip: 16 rows, the frame's full width, UV.x 0 .. 1 left to right
const STEP_X := 12
const STEP_Y := 8
## name, pixel rect [left, top, width, height], UV at the top left, UV at the bottom right, background
const PATCHES := [
	["zone_black", [16, 12, 288, 96], Vector2(0.0, 0.0), Vector2(0.25, 0.5), "black"],
	["zone_white", [336, 12, 288, 96], Vector2(0.0, 0.0), Vector2(0.25, 0.5), "white"],
	["barrier_wall", [16, 124, 288, 96], Vector2(0.0, 1.0), Vector2(0.1, 0.0), "black"],
	["barrier_floor", [336, 124, 288, 96], Vector2(0.0, 0.0), Vector2(1.0, 1.0), "black"],
]
## _update_zone_mesh's inputs: [zone_center, zone_radius]
const UPDATES := [[Vector3(0, 0, 0), 47.0], [Vector3(3.5, 0, -4.25), 12.5], [Vector3(-8.0, 0, 6.0), 0.5]]
const PROBE_CODE := """
shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
uniform float period = 1.0;
void fragment() {
	ALBEDO = vec3(UV.x < fract(TIME / period) ? 1.0 : 0.0);
}
"""

var out_dir := ""
var pin := ""
var fails := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: ... -s make_zone_dump.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	out_dir = args[0]
	pin = args[1].strip_edges()
	_run.call_deferred()


func _fail(what: String) -> void:
	fails += 1
	printerr("[golden] FAIL " + what)


func _run() -> void:
	await process_frame          # the autoloads are in the tree and ready (arena.gd's members read Game)
	if root.size != Vector2i(W, H):
		printerr("[golden] the window is %s, not %dx%d (--resolution %dx%d)" % [str(root.size), W, H, W, H])
		quit(2)
		return
	var method := RenderingServer.get_current_rendering_method()
	if method != "gl_compatibility":
		_fail("the renderer is " + method + ", not the game's gl_compatibility")
	var d := {}
	d["meta"] = {
		"about": "Golden of the arena's safe-zone wall (scripts/arena.gd _build_zone, _update_zone_mesh) and the spawn-barrier shaders (scripts/map_kit.gd _barrier_shader) for the Unity port's world lane, made by Goldens/World/make_zone_dump.gd (its header says how to run it and what each part holds). Regenerate when the pin moves and a source changed (PLAN 0.1).",
		"pin": pin,
		"godot": Engine.get_version_info().string,
		"renderer": method + " on " + RenderingServer.get_video_adapter_name(),
		"size": [W, H],
		"sources_sha256": _sources(),
	}

	# ---- the zone's wall as arena.gd makes it (an Arena that never enters the tree: its _ready does not run)
	var arena: Node3D = load("res://scripts/arena.gd").new()
	arena.call("_build_zone")
	var zm: MeshInstance3D = arena.get("_zone_mesh")
	var holder := Node3D.new()
	root.add_child(holder)
	arena.remove_child(zm)
	holder.add_child(zm)          # _update_zone_mesh sets its global position: it must be in the tree
	var zone := {}
	var cm := zm.mesh as CylinderMesh
	if cm == null:
		_fail("the zone's mesh is not a CylinderMesh")
		quit(1)
		return
	zone["mesh"] = {"class": cm.get_class(), "top_radius": _val(cm.top_radius), "bottom_radius": _val(cm.bottom_radius),
		"height": _val(cm.height), "radial_segments": cm.radial_segments, "rings": cm.rings, "cap_top": cm.cap_top,
		"cap_bottom": cm.cap_bottom}
	zone["arrays"] = _arrays(cm)
	zone["node"] = {"cast_shadow": zm.cast_shadow, "layers": zm.layers, "visible": zm.visible}
	var zmat := zm.material_override as ShaderMaterial
	if zmat == null:
		_fail("the zone's material is not a ShaderMaterial")
		quit(1)
		return
	var tint: Variant = RenderingServer.shader_get_parameter_default(zmat.shader.get_rid(), "tint")
	if not (tint is Color):
		_fail("the zone shader's tint default is not a Color: " + str(tint))
		tint = Color(0, 0, 0, 0)
	zone["material"] = _material(zmat)
	zone["material"]["tint"] = _val(tint)
	if zmat.get_shader_parameter("tint") != null:
		_fail("_build_zone sets the tint (the port takes the shader's default)")
	var updates := []
	for u in UPDATES:
		arena.set("zone_center", u[0])
		arena.set("zone_radius", u[1])
		arena.call("_update_zone_mesh")
		updates.append({"zone_center": _val(u[0]), "zone_radius": _val(u[1]), "scale": _val(zm.scale),
			"position": _val(zm.global_position)})
	zone["update"] = updates
	d["zone"] = zone
	arena.free()

	# ---- the two barrier materials as map_kit.gd makes them
	var kit = load("res://scripts/map_kit.gd").new()
	var bwall: Material = kit.mat("barrier")
	var bfloor: Material = kit.mat("barrier_floor")
	d["barrier"] = {"barrier": _material(bwall), "barrier_floor": _material(bfloor)}

	# ---- the frame
	var mats := {"zone_black": zmat, "zone_white": zmat, "barrier_wall": bwall, "barrier_floor": bfloor}
	d["frame"] = await _frame(mats, float(tint.a), Vector3(tint.r, tint.g, tint.b))
	holder.queue_free()

	var path := out_dir.path_join("zone_dump.json")
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("[golden] cannot write " + path)
		quit(1)
		return
	f.store_string(_json(d) + "\n")
	f.close()
	var n := 0
	for p in PATCHES:
		n += d["frame"][p[0]]["samples"].size()
	print("[golden] wrote %s (%d vertices, %d samples, TIME %s); %d failures" % [path, zone["arrays"]["vertices"].size(),
		n, str(d["frame"]["time"]), fails])
	quit(1 if fails > 0 else 0)


func _arrays(cm: CylinderMesh) -> Dictionary:
	var a := cm.get_mesh_arrays()
	var pos: PackedVector3Array = a[Mesh.ARRAY_VERTEX]
	var nrm: PackedVector3Array = a[Mesh.ARRAY_NORMAL]
	var uv: PackedVector2Array = a[Mesh.ARRAY_TEX_UV]
	var vertices := []
	for i in pos.size():
		vertices.append([_r(pos[i].x), _r(pos[i].y), _r(pos[i].z), _r(nrm[i].x), _r(nrm[i].y), _r(nrm[i].z), _r(uv[i].x),
			_r(uv[i].y)])
	var idx: PackedInt32Array = a[Mesh.ARRAY_INDEX]
	return {"vertices": vertices, "indices": Array(idx)}


func _material(m: Material) -> Dictionary:
	var out := {"class": m.get_class()}
	var sm := m as ShaderMaterial
	if sm == null:
		_fail("%s is not a ShaderMaterial" % m)
		return out
	var code := sm.shader.code
	var ctx := HashingContext.new()
	ctx.start(HashingContext.HASH_SHA256)
	ctx.update(code.to_utf8_buffer())
	out["shader_sha256"] = ctx.finish().hex_encode()
	for line in code.split("\n"):
		if line.strip_edges().begins_with("render_mode"):
			out["render_mode"] = line.strip_edges()
	return out


## A quad of the frame: the pixel rect at depth z, its UV at the top left and the bottom right.
func _quad(rect: Array, uv_tl: Vector2, uv_br: Vector2, z: float, mat: Material) -> MeshInstance3D:
	var left: float = rect[0]
	var top: float = rect[1]
	var x0 := (left - W / 2.0) / PX_M
	var x1 := (left + float(rect[2]) - W / 2.0) / PX_M
	var y1 := (H / 2.0 - top) / PX_M
	var y0 := (H / 2.0 - top - float(rect[3])) / PX_M
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = PackedVector3Array([Vector3(x0, y1, z), Vector3(x1, y1, z), Vector3(x1, y0, z),
		Vector3(x0, y0, z)])
	arrays[Mesh.ARRAY_NORMAL] = PackedVector3Array([Vector3.BACK, Vector3.BACK, Vector3.BACK, Vector3.BACK])
	arrays[Mesh.ARRAY_TEX_UV] = PackedVector2Array([uv_tl, Vector2(uv_br.x, uv_tl.y), uv_br, Vector2(uv_tl.x, uv_br.y)])
	arrays[Mesh.ARRAY_INDEX] = PackedInt32Array([0, 1, 2, 0, 2, 3])
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	return mi


func _frame(mats: Dictionary, tint_a: float, tint_rgb: Vector3) -> Dictionary:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0, 0, 0)
	env.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	env.glow_enabled = false
	env.fog_enabled = false
	env.adjustment_enabled = false
	var scene := Node3D.new()
	root.add_child(scene)
	var we := WorldEnvironment.new()
	we.environment = env
	scene.add_child(we)
	var cam := Camera3D.new()
	cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	cam.size = H / PX_M
	cam.position = Vector3(0, 0, 10)
	scene.add_child(cam)
	cam.current = true
	var white := StandardMaterial3D.new()
	white.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	white.albedo_color = Color(1, 1, 1)
	white.cull_mode = BaseMaterial3D.CULL_DISABLED
	for p in PATCHES:
		var rect: Array = p[1]
		scene.add_child(_quad(rect, p[2], p[3], 0.0, mats[p[0]]))
		if p[4] == "white":
			scene.add_child(_quad([rect[0] - 8, rect[1] - 8, rect[2] + 16, rect[3] + 16], Vector2.ZERO, Vector2.ONE, -1.0,
				white))
	var probe_shader := Shader.new()
	probe_shader.code = PROBE_CODE
	for i in PROBE_PERIODS.size():
		var pm := ShaderMaterial.new()
		pm.shader = probe_shader
		pm.set_shader_parameter("period", PROBE_PERIODS[i])
		scene.add_child(_quad([0, PROBE_TOPS[i], W, 16], Vector2(0, 0), Vector2(1, 1), 0.0, pm))
	for i in 8:
		await process_frame
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	scene.queue_free()
	await process_frame

	var out := {}
	# ---- the frame's TIME from the probes
	var whites := []
	for i in PROBE_PERIODS.size():
		var y: int = PROBE_TOPS[i] + 8
		var n := 0
		var ended := false
		for x in W:
			var lit := img.get_pixel(x, y).g > 0.5
			if lit and ended:
				_fail("probe %s: its white part is not one run from the left" % str(PROBE_PERIODS[i]))
			if lit:
				n += 1
			else:
				ended = true
		whites.append(n)
	var t: float = float(whites[0]) / W * PROBE_PERIODS[0]
	for i in range(1, PROBE_PERIODS.size()):
		var per: float = PROBE_PERIODS[i]
		var frac: float = float(whites[i]) / W * per
		var t_next: float = round((t - frac) / per) * per + frac
		if absf(t_next - t) > (PROBE_PERIODS[i - 1] + per) * 0.5 / W + 0.000001:
			_fail("probe %s gives TIME %s, probe %s %s: they disagree" % [str(per), str(t_next), str(PROBE_PERIODS[i - 1]), str(t)])
		t = t_next
	out["time"] = snappedf(t, 0.000001)
	var probes := []
	for i in PROBE_PERIODS.size():
		probes.append([PROBE_PERIODS[i], whites[i]])
	out["probes"] = probes
	# ---- the patches
	var worst := 0
	for p in PATCHES:
		var rect: Array = p[1]
		var uv_tl: Vector2 = p[2]
		var uv_br: Vector2 = p[3]
		var samples := []
		var y: int = rect[1] + 3
		while y < rect[1] + rect[3] - 3:
			var x: int = rect[0] + 3
			while x < rect[0] + rect[2] - 3:
				var fx: float = (x + 0.5 - float(rect[0])) / float(rect[2])
				var fy: float = (y + 0.5 - float(rect[1])) / float(rect[3])
				var uv := Vector2(lerpf(uv_tl.x, uv_br.x, fx), lerpf(uv_tl.y, uv_br.y, fy))
				var c := img.get_pixel(x, y)
				var px := [roundi(c.r * 255.0), roundi(c.g * 255.0), roundi(c.b * 255.0)]
				samples.append([_r(uv.x), _r(uv.y), px[0], px[1], px[2]])
				var want := _model(p[0], uv, t, tint_a, tint_rgb)
				for k in 3:
					worst = maxi(worst, absi(px[k] - want[k]))
					if absi(px[k] - want[k]) > 2:
						_fail("%s at %s (uv %s): %s, the shader's maths give %s" % [p[0], str(Vector2i(x, y)), str(uv), str(px), str(want)])
				x += STEP_X
			y += STEP_Y
		out[p[0]] = {"rect": rect, "uv": [_val(uv_tl), _val(uv_br)], "background": p[4], "samples": samples}
	# the white background where no patch covers it, the black one
	if img.get_pixel(PATCHES[1][1][0] - 4, PATCHES[1][1][1] + 20) != Color(1, 1, 1):
		_fail("the white background is not white")
	if img.get_pixel(320, 116) != Color(0, 0, 0):
		_fail("the background is not black")
	print("[golden] frame: TIME %s, the samples within %d bytes of the shader code's maths" % [str(t), worst])
	return out


## The bytes the frame should show at `uv` for patch `name`: the shader code's maths (scripts/arena.gd _build_zone,
## scripts/map_kit.gd _barrier_shader, copied), the scene shader's srgb_to_linear and linear_to_srgb (the Compatibility
## renderer's approximations), and the GPU's blend in the 8-bit screen.
func _model(name: String, uv: Vector2, t: float, tint_a: float, tint_rgb: Vector3) -> Array:
	var albedo := Vector3.ZERO
	var alpha := 1.0
	var bg := 0.0
	if name.begins_with("zone"):
		var stripes := 0.5 + 0.5 * sin((uv.x * 260.0 + uv.y * 30.0) + t * 3.0)
		var fade := _smoothstep(1.0, 0.35, uv.y) * _smoothstep(0.0, 0.08, uv.y)
		albedo = tint_rgb.lerp(Vector3.ONE, 0.25 * stripes)
		alpha = tint_a * (0.4 + 0.6 * stripes) * fade
		bg = 1.0 if name == "zone_white" else 0.0
	elif name == "barrier_floor":
		var edge := _smoothstep(0.0, 0.35, uv.y) * _smoothstep(1.0, 0.65, uv.y)
		var pulse := 0.8 + 0.2 * sin(t * 5.0)
		albedo = Vector3(1.0, 0.16, 0.08) * (0.6 + 1.6 * edge) * pulse
	else:
		var h := uv.y
		var bands := 0.5 + 0.5 * sin(h * 40.0 - t * 3.0)
		var grid := _smoothstep(0.85, 1.0, sin(uv.x * 120.0) * 0.5 + 0.5) * 0.35
		var base_glow := exp(-h * 6.0)
		var k := (0.12 + 0.16 * bands + grid * 0.5) * _smoothstep(1.0, 0.55, h) + 1.3 * base_glow
		albedo = Vector3(1.0, 0.13, 0.07) * k
	var out := []
	for k in 3:
		var s := clampf(_linear_to_srgb(_srgb_to_linear(albedo[k])), 0.0, 1.0)
		out.append(roundi((alpha * s + (1.0 - alpha) * bg) * 255.0))
	return out


## GLSL's smoothstep as the GPU computes it (also with edge0 > edge1, as the shaders use it).
func _smoothstep(e0: float, e1: float, x: float) -> float:
	var t := clampf((x - e0) / (e1 - e0), 0.0, 1.0)
	return t * t * (3.0 - 2.0 * t)


## The Compatibility renderer's srgb_to_linear (its cubic approximation).
func _srgb_to_linear(c: float) -> float:
	return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878)


## The Compatibility renderer's linear_to_srgb (its approximation; non-negative input).
func _linear_to_srgb(c: float) -> float:
	return maxf(1.055 * pow(maxf(c, 0.0), 0.416666667) - 0.055, 0.0)


func _sources() -> Dictionary:
	var out := {}
	for s: String in SOURCES:
		var f := FileAccess.open("res://" + s, FileAccess.READ)
		var ctx := HashingContext.new()
		ctx.start(HashingContext.HASH_SHA256)
		ctx.update(f.get_buffer(f.get_length()))
		out[s] = ctx.finish().hex_encode()
	return out


func _r(x: float) -> float:
	return snappedf(x, 0.000001)


func _val(v: Variant) -> Variant:
	if v is Color:
		return [_r(v.r), _r(v.g), _r(v.b), _r(v.a)]
	if v is Vector3:
		return [_r(v.x), _r(v.y), _r(v.z)]
	if v is Vector2:
		return [_r(v.x), _r(v.y)]
	if v is float:
		return _r(v)
	return v


## JSON with one list entry per line (lists of lists or of dictionaries) and the keys in the order they were added.
func _json(v: Variant, indent := "") -> String:
	if v is Dictionary:
		var parts := []
		for k in v:
			parts.append(indent + "  " + JSON.stringify(k) + ": " + _json(v[k], indent + "  "))
		return "{\n" + ",\n".join(parts) + "\n" + indent + "}"
	if v is Array and v.size() > 0 and (v[0] is Dictionary or v[0] is Array):
		var parts := []
		for e in v:
			parts.append(indent + "  " + JSON.stringify(e))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return JSON.stringify(v)
