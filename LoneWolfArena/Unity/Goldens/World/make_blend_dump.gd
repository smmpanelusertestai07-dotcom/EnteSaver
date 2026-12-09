extends SceneTree
## Godot-made golden of HOW the game's renderer (the Compatibility renderer, OpenGL 3) puts a world pixel together
## under the arena map's WorldEnvironment, for the Unity port's world lane (lanes/world.txt, the round 2 review of
## STEP 1f / STEP 3): the sun's own pass, the blends of transparent surfaces and the albedo of a material. The port
## (Scripts/Game/World/MapLook.cs and Shaders/WorldLook.hlsl, WorldLighting.hlsl, Resources/WorldMap.shader) is
## compared with it by Tests/Game/World/MapBlendTests.cs.
##
## It needs a display, so it runs as make_look_dump.gd does (<scratch> is the lane's scratch folder: never write a
## machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg xvfb-run -a -s "-screen 0 680x400x24" godot --path <worktree>/LoneWolfArena \
##       --rendering-driver opengl3 --resolution 640x360 \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_blend_dump.gd -- <absolute output folder> <pin>
## It writes <output folder>/blend_dump.json and nothing else. Exit code 0: written and every self-check passed;
## 1: a self-check failed ("[golden] FAIL"); 2: wrong arguments or no window of 640 x 360.
##
## THE FILE. A pixel is [r, g, b], the frame's bytes (the 5 x 5 mean around a patch's centre). A LINEAR value is a
## colour after Godot's srgb_to_linear (its cubic approximation); an sRGB value is a material's colour as written.
##   meta    the pin, Godot's version, the renderer, the SHA-256 of map_builder.gd
##   sun     lit grey and coloured quads (StandardMaterial3D, roughness 1, metallic 0, metallic_specular 0: diffuse
##           only), "albedo" LINEAR, facing a DirectionalLight3D with the map's sun values (rotation (-66, -36, 0),
##           colour (1, 0.97, 0.92), energy 1.05), seen along the light by an orthographic camera (n.l = 1, the normal
##           is the light's reverse "normal"); "case": "shadow" (the sun casts shadows and the glow is on: the game
##           from MEDIUM up), "no_shadow" (no shadows, glow on) or "low" (no shadows, glow off: the game on LOW);
##           "distance" the view-space distance of the patch's centre (fog from 38 m), "light_direction"
##   blend   unshaded floors of LINEAR value "floor" under an unshaded transparent quad of sRGB "colour" and
##           "alpha", blend "mix" (BLEND_MODE_MIX) or "add" (BLEND_MODE_ADD), glow on (the game's 3D buffer)
##   albedo  unshaded quads: "colour" (albedo_color, sRGB) x "texture" (an albedo_texture of one sRGB colour) or x
##           a vertex colour ("vertex", vertex_color_use_as_albedo, "srgb": vertex_color_is_srgb); and "emission":
##           a lit black quad (no light in the scene) with emission "colour" (sRGB) x emission_energy_multiplier
##           "energy"
## Godot space: right-handed, +Y up, -Z forward.

const SOURCES := ["scripts/map_builder.gd"]
const W := 640
const H := 360
const SUN_ROTATION := Vector3(-66, -36, 0)
const SUN_COLOR := Color(1.0, 0.97, 0.92)
const SUN_ENERGY := 1.05
const SUN_ALBEDOS := [[0.0, 0.0, 0.0], [0.02, 0.02, 0.02], [0.05, 0.05, 0.05], [0.1, 0.1, 0.1], [0.2, 0.2, 0.2],
	[0.3, 0.3, 0.3], [0.5, 0.5, 0.5], [0.75, 0.75, 0.75], [1.0, 1.0, 1.0], [0.6, 0.2, 0.05], [0.05, 0.3, 0.6],
	[0.2, 0.5, 0.1]]
const FLOORS := [0.0, 0.01, 0.03, 0.08, 0.2, 0.5]
## [mode, sRGB colour, alpha], one row of FLOORS each, four rows a frame
const OVERLAYS := [
	["mix", [0.0, 0.0, 0.0], 0.25], ["mix", [0.0, 0.0, 0.0], 0.5], ["mix", [0.0, 0.0, 0.0], 0.75],
	["mix", [1.0, 0.12, 0.08], 0.2],
	["add", [1.0, 0.13, 0.07], 0.2], ["add", [1.0, 0.13, 0.07], 0.6], ["add", [1.0, 0.13, 0.07], 1.0],
	["mix", [0.35, 0.62, 1.0], 0.42],
]
const TEXTURED := [[[0.5, 0.5, 0.5], [0.5, 0.5, 0.5]], [[0.9, 0.6, 0.3], [0.3, 0.8, 0.9]],
	[[1.0, 1.0, 1.0], [0.25, 0.5, 0.75]], [[0.7, 0.7, 0.7], [1.0, 1.0, 1.0]], [[0.4, 0.8, 1.0], [0.9, 0.9, 0.4]],
	[[0.2, 0.2, 0.2], [0.6, 0.6, 0.6]]]
const EMISSIONS := [[[0.86, 0.8, 0.6], 1.7], [[1.0, 0.6, 0.2], 1.0], [[0.3, 0.5, 0.9], 2.0], [[0.5, 0.5, 0.5], 0.5],
	[[0.36, 0.37, 0.39], 1.0], [[0.2, 0.2, 0.2], 1.0]]

var out_dir := ""
var pin := ""
var fails := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path():
		printerr("[golden] usage: ... -s make_blend_dump.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	out_dir = args[0]
	pin = args[1]
	_run.call_deferred()


func _fail(what: String) -> void:
	fails += 1
	printerr("[golden] FAIL " + what)


func _run() -> void:
	if root.size != Vector2i(W, H):
		printerr("[golden] the window is %s, not %dx%d (--resolution %dx%d)" % [str(root.size), W, H, W, H])
		quit(2)
		return
	var method := RenderingServer.get_current_rendering_method()
	if method != "gl_compatibility":
		_fail("the renderer is " + method + ", not the game's gl_compatibility")
	var holder := Node3D.new()
	root.add_child(holder)
	var map = load("res://scripts/map_builder.gd").new()
	map.build(holder)
	var env: Environment = map.env.environment
	holder.queue_free()
	await process_frame
	if not env.glow_enabled:
		_fail("the map's environment has its glow off")
	var low: Environment = env.duplicate()
	low.glow_enabled = false

	var d := {}
	d["meta"] = {
		"about": "Golden of how Godot's Compatibility renderer puts a world pixel together under the arena map's environment (scripts/map_builder.gd): the sun's own pass, blends, albedo; made by Goldens/World/make_blend_dump.gd (its header says how to run it and what each part holds). Regenerate when the pin moves and map_builder.gd changed (PLAN 0.1).",
		"pin": pin,
		"godot": Engine.get_version_info().string,
		"renderer": method + " on " + RenderingServer.get_video_adapter_name(),
		"size": [W, H],
		"sources_sha256": _sources(),
	}
	var sun := []
	for c in [["shadow", env, true, 20.0], ["no_shadow", env, false, 20.0], ["low", low, false, 20.0],
			["shadow", env, true, 60.0], ["low", low, false, 60.0]]:
		sun.append_array(await _sun(c[0], c[1], c[2], c[3]))
	d["sun"] = sun
	var blend := []
	for first in [0, 4]:
		blend.append_array(await _blend(env, OVERLAYS.slice(first, first + 4)))
	d["blend"] = blend
	d["albedo"] = await _albedo(env)

	# self-checks: the sun's own pass is brighter than the same light in the base pass (the reason for this golden)
	for i in SUN_ALBEDOS.size():
		var a: Dictionary = sun[i]
		var b: Dictionary = sun[SUN_ALBEDOS.size() + i]
		if a["albedo"][1] >= 0.05 and a["albedo"][1] <= 0.5 and a["pixel"][1] <= b["pixel"][1] + 10:
			_fail("albedo %s: shadowed sun %s is not brighter than the base pass's %s" % [str(a["albedo"]),
				str(a["pixel"]), str(b["pixel"])])
	var f := FileAccess.open(out_dir.path_join("blend_dump.json"), FileAccess.WRITE)
	f.store_string(_json(d) + "\n")
	f.close()
	print("[golden] blend_dump.json: %d sun, %d blend, %d albedo patches, %d failure(s)" % [sun.size(), blend.size(),
		d["albedo"].size(), fails])
	quit(1 if fails > 0 else 0)


func _albedo_for(v: float) -> float:
	if v <= 0.0:
		return 0.0
	var s := 0.5
	for i in 60:
		var f := s * (s * (s * 0.305306011 + 0.682171111) + 0.012522878) - v
		var df := 3.0 * 0.305306011 * s * s + 2.0 * 0.682171111 * s + 0.012522878
		s -= f / df
	return s


func _unshaded(srgb: Color) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = srgb
	return m


func _grey(v: float) -> Color:
	return Color(_albedo_for(v), _albedo_for(v), _albedo_for(v), 1.0)


func _quad(m: Material, pos: Vector3) -> MeshInstance3D:
	var q := MeshInstance3D.new()
	var mesh := QuadMesh.new()
	mesh.size = Vector2(2.0, 2.0)
	q.mesh = mesh
	q.material_override = m
	q.position = pos
	return q


func _slot(i: int) -> Vector2:
	return Vector2((i % 6 - 2.5) * 2.5, (1.5 - i / 6) * 2.5)


func _frame(env: Environment, cam: Camera3D, nodes: Array) -> Image:
	var scene := Node3D.new()
	root.add_child(scene)
	var we := WorldEnvironment.new()
	we.environment = env
	scene.add_child(we)
	scene.add_child(cam)
	cam.current = true
	for n: Node in nodes:
		scene.add_child(n)
	for i in 8:
		await process_frame
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	scene.queue_free()
	await process_frame
	await process_frame
	return img


func _pixel(img: Image, i: int, what: String) -> Array:
	var x := W / 2 + roundi(_slot(i).x * 36.0)
	var y := H / 2 - roundi(_slot(i).y * 36.0)
	var lo := [255, 255, 255]
	var hi := [0, 0, 0]
	var sum := [0.0, 0.0, 0.0]
	for dy in range(-2, 3):
		for dx in range(-2, 3):
			var c := img.get_pixel(x + dx, y + dy)
			var b := [roundi(c.r * 255.0), roundi(c.g * 255.0), roundi(c.b * 255.0)]
			for k in 3:
				lo[k] = mini(lo[k], b[k])
				hi[k] = maxi(hi[k], b[k])
				sum[k] += b[k]
	for k in 3:
		if hi[k] - lo[k] > 1:
			_fail("%s is not even: %s .. %s" % [what, str(lo), str(hi)])
	return [roundi(sum[0] / 25.0), roundi(sum[1] / 25.0), roundi(sum[2] / 25.0)]


func _ortho(pos: Vector3) -> Camera3D:
	var cam := Camera3D.new()
	cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	cam.size = 10.0
	cam.position = pos
	return cam


func _sun(what: String, env: Environment, shadow: bool, distance: float) -> Array:
	var light := DirectionalLight3D.new()
	light.rotation_degrees = SUN_ROTATION
	light.light_color = SUN_COLOR
	light.light_energy = SUN_ENERGY
	light.shadow_enabled = shadow
	light.sky_mode = DirectionalLight3D.SKY_MODE_LIGHT_ONLY
	var basis := Basis.from_euler(SUN_ROTATION * (PI / 180.0))
	var dir := -basis.z   # the light's direction of travel
	var cam := _ortho(Vector3.ZERO)
	var up := Vector3.UP if absf(dir.y) < 0.99 else Vector3.FORWARD
	cam.transform = Transform3D(Basis.looking_at(dir, up), -dir * 20.0)
	var nodes: Array = [light]
	for i in SUN_ALBEDOS.size():
		var m := StandardMaterial3D.new()
		var a: Array = SUN_ALBEDOS[i]
		m.albedo_color = Color(_albedo_for(a[0]), _albedo_for(a[1]), _albedo_for(a[2]))
		m.roughness = 1.0
		m.metallic = 0.0
		m.metallic_specular = 0.0
		var q := _quad(m, Vector3.ZERO)
		q.transform = cam.transform * Transform3D(Basis(), Vector3(_slot(i).x, _slot(i).y, -distance))
		nodes.append(q)
	var img: Image = await _frame(env, cam, nodes)
	var out := []
	for i in SUN_ALBEDOS.size():
		var s := _slot(i)
		out.append({"case": what, "albedo": SUN_ALBEDOS[i], "distance": snappedf(Vector3(s.x, s.y, distance).length(),
			0.000001), "light_direction": [snappedf(dir.x, 0.000001), snappedf(dir.y, 0.000001), snappedf(dir.z,
			0.000001)], "pixel": _pixel(img, i, "%s sun patch %s" % [what, str(SUN_ALBEDOS[i])])})
	return out


func _blend(env: Environment, overlays: Array) -> Array:
	var nodes := []
	var cases := []
	for row in overlays.size():
		var o: Array = overlays[row]
		for col in FLOORS.size():
			var i: int = row * 6 + col
			var s := _slot(i)
			nodes.append(_quad(_unshaded(_grey(FLOORS[col])), Vector3(s.x, s.y, 0.0)))
			var m := _unshaded(Color(o[1][0], o[1][1], o[1][2], o[2]))
			m.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
			m.blend_mode = BaseMaterial3D.BLEND_MODE_ADD if o[0] == "add" else BaseMaterial3D.BLEND_MODE_MIX
			nodes.append(_quad(m, Vector3(s.x, s.y, 0.05)))
			cases.append({"floor": FLOORS[col], "mode": o[0], "colour": o[1], "alpha": o[2]})
	var img: Image = await _frame(env, _ortho(Vector3(0, 0, 10)), nodes)
	for i in cases.size():
		cases[i]["pixel"] = _pixel(img, i, "blend " + str(cases[i]))
	return cases


func _vertex_quad(m: Material, vc: Color, pos: Vector3) -> MeshInstance3D:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	for p in [Vector3(-1, -1, 0), Vector3(1, 1, 0), Vector3(1, -1, 0), Vector3(-1, -1, 0), Vector3(-1, 1, 0),
			Vector3(1, 1, 0)]:
		st.set_color(vc)
		st.set_normal(Vector3(0, 0, 1))
		st.set_uv(Vector2(p.x * 0.5 + 0.5, 0.5 - p.y * 0.5))
		st.add_vertex(p)
	var q := MeshInstance3D.new()
	q.mesh = st.commit()
	q.material_override = m
	q.position = pos
	return q


func _albedo(env: Environment) -> Array:
	var nodes := []
	var cases := []
	for k in TEXTURED.size():
		var c: Array = TEXTURED[k][0]
		var t: Array = TEXTURED[k][1]
		var img := Image.create(4, 4, false, Image.FORMAT_RGBA8)
		img.fill(Color(t[0], t[1], t[2], 1.0))
		var m := _unshaded(Color(c[0], c[1], c[2]))
		m.albedo_texture = ImageTexture.create_from_image(img)
		var s := _slot(cases.size())
		nodes.append(_quad(m, Vector3(s.x, s.y, 0.0)))
		cases.append({"kind": "texture", "colour": c, "other": t, "srgb": false, "energy": 0.0})
	for srgb in [false, true]:
		for k in TEXTURED.size():
			var c: Array = TEXTURED[k][0]
			var t: Array = TEXTURED[k][1]
			var m := _unshaded(Color(c[0], c[1], c[2]))
			m.vertex_color_use_as_albedo = true
			m.vertex_color_is_srgb = srgb
			var s := _slot(cases.size())
			nodes.append(_vertex_quad(m, Color(t[0], t[1], t[2]), Vector3(s.x, s.y, 0.0)))
			cases.append({"kind": "vertex", "colour": c, "other": t, "srgb": srgb, "energy": 0.0})
	for e: Array in EMISSIONS:
		var m := StandardMaterial3D.new()
		m.albedo_color = Color(0, 0, 0)
		m.roughness = 1.0
		m.metallic_specular = 0.0
		m.emission_enabled = true
		m.emission = Color(e[0][0], e[0][1], e[0][2])
		m.emission_energy_multiplier = e[1]
		var s := _slot(cases.size())
		nodes.append(_quad(m, Vector3(s.x, s.y, 0.0)))
		cases.append({"kind": "emission", "colour": e[0], "other": [1.0, 1.0, 1.0], "srgb": false, "energy": e[1]})
	var img: Image = await _frame(env, _ortho(Vector3(0, 0, 10)), nodes)
	for i in cases.size():
		cases[i]["pixel"] = _pixel(img, i, "albedo " + str(cases[i]))
	return cases


func _sources() -> Dictionary:
	var out := {}
	for s: String in SOURCES:
		var f := FileAccess.open("res://" + s, FileAccess.READ)
		var ctx := HashingContext.new()
		ctx.start(HashingContext.HASH_SHA256)
		ctx.update(f.get_buffer(f.get_length()))
		out[s] = ctx.finish().hex_encode()
	return out


## JSON with one list entry per line and the keys in the order they were added.
func _json(v: Variant, indent := "") -> String:
	if v is Dictionary:
		var parts := []
		for k in v:
			parts.append(indent + "  " + JSON.stringify(k) + ": " + _json(v[k], indent + "  "))
		return "{\n" + ",\n".join(parts) + "\n" + indent + "}"
	if v is Array and v.size() > 0 and (v[0] is Dictionary):
		var parts := []
		for e in v:
			parts.append(indent + "  " + JSON.stringify(e))
		return "[\n" + ",\n".join(parts) + "\n" + indent + "]"
	return JSON.stringify(v)
