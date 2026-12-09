extends SceneTree
## Godot-made golden of the arena map's LOOK for the Unity port's world lane (lanes/world.txt STEP 1f): what the
## map's WorldEnvironment (scripts/map_builder.gd _build_environment) does to a pixel, measured on the frames the
## game's own renderer draws (the Compatibility renderer, OpenGL 3), so that the Unity port of the environment
## (Scripts/Game/World/MapLook.cs and Shaders/WorldLook.hlsl) can be compared with it by an EditMode test.
##
## It needs a display (a frame is drawn and read back), so it runs under xvfb-run with Mesa's software OpenGL, as
## the game's screenshot tours do (tools/qa/capture.sh), with the lane's own user folder (<scratch> is the lane's
## scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/world/xdg xvfb-run -a -s "-screen 0 680x400x24" godot --path <worktree>/LoneWolfArena \
##       --rendering-driver opengl3 --resolution 640x360 \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/World/make_look_dump.gd -- <absolute output folder> <pin>
## It writes <output folder>/look_dump.json and nothing else (no user:// file). Exit code 0: written and every
## self-check passed; 1: a self-check failed (each printed as "[golden] FAIL"); 2: wrong arguments or no window of
## 640 x 360. Deterministic: the first capture is taken twice and must give the same bytes.
##
## THE FILE. A pixel is [r, g, b], the bytes of the frame (sRGB as the screen shows it). "v" is a LINEAR scene
## value: the colour a surface has after its light and before the environment's fog and tone (Godot's
## frag_color before `mix(frag_color.rgb, fog.rgb, fog.a)`); the patches are unshaded quads whose albedo_color is
## the sRGB value that the Compatibility renderer's srgb_to_linear (its cubic approximation, below) turns into v.
## Godot space: right-handed, +Y up, -Z forward.
##   meta         the pin, Godot's version, the renderer and its adapter, the SHA-256 of map_builder.gd
##   environment  the map's Environment values this golden depends on (as map_dump.json has them)
##   transfer     grey patches: v -> pixel, under the map's environment as the game has it: exposure, the Filmic tone
##                map (white 6), the brightness / contrast / saturation adjustment, Godot's linear_to_srgb, and the
##                glow. With its glow on, the renderer keeps the scene above 1.0 (the tone map sees v itself), and the
##                glow adds light only where a channel passes glow_hdr_threshold 1.05 (the patches above it bloom)
##   transfer_rgb coloured patches, the same (the saturation and contrast work on the three channels)
##   no_glow      the grey patches' pixels (in GREYS' order) with the glow off: the renderer's 3D buffer is then 8-bit
##                sRGB and the scene clips at 1.0 before the tone map (every v from 1.0 up shows alike). The game
##                never draws so (its glow is on): kept for the record, with a self-check
##   ambient      a white sphere (roughness 1, metallic 0, metallic_specular 0: no specular) lit only by the
##                environment's ambient light (the procedural sky's radiance at its last mip, x ambient_light_energy),
##                with the tone map LINEAR, no adjustment, glow or fog: "n" the normal, "pixel" the frame's bytes
##                (= linear_to_srgb(ambient), Godot's approximation: with nothing to tone or adjust, the renderer draws
##                without its post pass)
##   fog          black and white unshaded patches straight in front of the camera at a distance "d" (metres from the
##                camera: Godot's length(vertex)), under the map's fog, the tone map LINEAR, no adjustment or glow
##                (no post pass either: pixel = linear_to_srgb(mix(v, fog colour, fog amount)))
##   sky_column   nothing in view, under the map's environment as it is: with its fog on, the Compatibility renderer
##                draws the procedural SKY (the ambient's sky) behind everything instead of background_color (with the
##                fog off it would clear to background_color, and with the glow on too that shows white: the game never
##                draws so). The pixels of the frame's middle column, [row, pixel] from top to bottom, for a camera at
##                the origin looking along -Z (Camera3D's default vertical fov of 75 degrees)

const SOURCES := ["scripts/map_builder.gd"]
const W := 640
const H := 360
## The environment values the look depends on (map_builder.gd _build_environment).
const ENV_PROPS := ["background_mode", "background_color", "background_energy_multiplier", "ambient_light_source",
	"ambient_light_sky_contribution", "ambient_light_energy", "reflected_light_source", "tonemap_mode",
	"tonemap_exposure", "tonemap_white", "adjustment_enabled", "adjustment_brightness", "adjustment_contrast",
	"adjustment_saturation", "glow_enabled", "fog_enabled", "fog_mode", "fog_light_color", "fog_light_energy",
	"fog_sun_scatter", "fog_density", "fog_aerial_perspective", "fog_sky_affect", "fog_height_density",
	"fog_depth_curve", "fog_depth_begin", "fog_depth_end"]
const SKY_PROPS := ["sky_top_color", "sky_horizon_color", "sky_curve", "sky_energy_multiplier", "ground_bottom_color",
	"ground_horizon_color", "ground_curve", "ground_energy_multiplier", "sun_angle_max", "sun_curve", "energy_multiplier"]
const GREYS := [0.0, 0.005, 0.01, 0.02, 0.035, 0.05, 0.075, 0.1, 0.15, 0.2, 0.3, 0.4, 0.5, 0.6, 0.75, 0.9, 1.0,
	1.25, 1.5, 2.0, 3.0, 4.0, 6.0, 10.0]
const COLOURS := [[0.6, 0.2, 0.05], [0.05, 0.3, 0.6], [0.2, 0.5, 0.1], [0.9, 0.85, 0.1], [0.4, 0.1, 0.4],
	[1.2, 0.6, 0.2], [0.12, 0.12, 0.4], [2.0, 1.0, 0.3], [0.3, 0.3, 0.3], [0.05, 0.02, 0.01], [0.7, 0.75, 0.8],
	[0.25, 0.12, 0.08]]
const FOG_D := [20.0, 38.0, 42.0, 48.0, 55.0, 62.0, 70.0, 75.0, 90.0]

var out_dir := ""
var pin := ""
var frames_dir := ""   # (an optional third argument: every frame is also written there as a PNG, to look at)
var frame_no := 0
var fails := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() < 2 or args.size() > 3 or not args[0].is_absolute_path():
		printerr("[golden] usage: ... -s make_look_dump.gd -- <absolute output folder> <pin> [<frames folder>]")
		quit(2)
		return
	out_dir = args[0]
	pin = args[1]
	if args.size() == 3:
		frames_dir = args[2]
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
	# The map's environment, as the game builds it.
	var holder := Node3D.new()
	root.add_child(holder)
	var map = load("res://scripts/map_builder.gd").new()
	map.build(holder)
	var env: Environment = map.env.environment
	holder.queue_free()
	await process_frame

	var d := {}
	d["meta"] = {
		"about": "Golden of the arena map's look (scripts/map_builder.gd _build_environment) for the Unity port's world lane, measured on frames of Godot's Compatibility renderer by Goldens/World/make_look_dump.gd (its header says how to run it and what each part holds). Regenerate when the pin moves and map_builder.gd changed (PLAN 0.1).",
		"pin": pin,
		"godot": Engine.get_version_info().string,
		"renderer": method + " on " + RenderingServer.get_video_adapter_name(),
		"size": [W, H],
		"sources_sha256": _sources(),
	}
	var envd := {}
	for p: String in ENV_PROPS:
		envd[p] = _val(env.get(p))
	var sky := {}
	for p: String in SKY_PROPS:
		sky[p] = _val(env.sky.sky_material.get(p))
	envd["sky"] = sky
	d["environment"] = envd

	var no_glow: Environment = env.duplicate()
	no_glow.glow_enabled = false
	var plain: Environment = env.duplicate()
	plain.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	plain.adjustment_enabled = false
	plain.glow_enabled = false
	var plain_fog: Environment = plain.duplicate()
	plain.fog_enabled = false

	# ---- transfer: grey patches under the game's environment (twice: the frames must be the same bytes)
	var greys := []
	for g in GREYS:
		greys.append([g, g, g])
	var t1: Array = await _patches(env, greys)
	var t2: Array = await _patches(env, greys)
	if t1 != t2:
		_fail("the transfer capture is not deterministic")
	var transfer := []
	for i in GREYS.size():
		transfer.append({"v": GREYS[i], "pixel": t1[i]})
	d["transfer"] = transfer
	for i in range(1, transfer.size()):
		if transfer[i]["pixel"][1] < transfer[i - 1]["pixel"][1]:
			_fail("the transfer is not monotonic at v=%s" % str(GREYS[i]))
	var rgb: Array = await _patches(env, COLOURS)
	var transfer_rgb := []
	for i in COLOURS.size():
		transfer_rgb.append({"v": COLOURS[i], "pixel": rgb[i]})
	d["transfer_rgb"] = transfer_rgb

	# ---- no_glow: the same grey patches with the glow off (the scene clips at 1.0 before the tone map)
	var ng: Array = await _patches(no_glow, greys)
	d["no_glow"] = ng
	var at_one: Array = ng[GREYS.find(1.0)]
	for i in GREYS.size():
		if GREYS[i] > 1.0 and ng[i] != at_one:
			_fail("without the glow, v=%s shows %s, not v=1.0's %s (no clip at 1.0)" % [str(GREYS[i]), str(ng[i]), str(at_one)])

	# ---- ambient: a white sphere lit only by the sky's ambient
	d["ambient"] = await _ambient(plain)

	# ---- fog
	d["fog"] = await _fog(plain_fog)

	# ---- sky: what the game draws behind everything
	d["sky_column"] = await _sky_column(env)

	var path := out_dir.path_join("look_dump.json")
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("[golden] cannot write " + path)
		quit(1)
		return
	f.store_string(_json(d) + "\n")
	f.close()
	print("[golden] wrote %s (%d transfer, %d colours, %d ambient, %d fog); %d failures" % [path, transfer.size(),
		transfer_rgb.size(), d["ambient"].size(), d["fog"].size(), fails])
	quit(1 if fails > 0 else 0)


## The albedo_color (sRGB, as the material holds it) that the Compatibility renderer's srgb_to_linear turns into v:
## color * (color * (color * 0.305306011 + 0.682171111) + 0.012522878), solved by Newton's method.
func _albedo_for(v: float) -> float:
	if v <= 0.0:
		return 0.0
	var s := 0.5
	for i in 60:
		var f := s * (s * (s * 0.305306011 + 0.682171111) + 0.012522878) - v
		var df := 3.0 * 0.305306011 * s * s + 2.0 * 0.682171111 * s + 0.012522878
		s -= f / df
	return s


func _unshaded(rgb: Array) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	m.albedo_color = Color(_albedo_for(rgb[0]), _albedo_for(rgb[1]), _albedo_for(rgb[2]), 1.0)
	return m


## Draws the scene under `env`, seen by `cam`, and returns the frame.
func _frame(env: Environment, cam: Camera3D, nodes: Array, frames: int) -> Image:
	var scene := Node3D.new()
	root.add_child(scene)
	var we := WorldEnvironment.new()
	we.environment = env
	scene.add_child(we)
	scene.add_child(cam)
	cam.current = true
	for n: Node3D in nodes:
		scene.add_child(n)
	for i in frames:
		await process_frame
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	if frames_dir != "":
		frame_no += 1
		img.save_png(frames_dir.path_join("frame_%02d.png" % frame_no))
	scene.queue_free()
	await process_frame
	await process_frame
	return img


## The mean of the 5 x 5 pixels around (x, y), as bytes; a patch that is not even there is a failure.
func _pixel(img: Image, x: int, y: int, what: String) -> Array:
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
			_fail("%s is not even around (%d, %d): %s .. %s" % [what, x, y, str(lo), str(hi)])
	return [roundi(sum[0] / 25.0), roundi(sum[1] / 25.0), roundi(sum[2] / 25.0)]


## Up to 24 unshaded patches (2 x 2 m quads, 6 x 4, 72 px each) seen straight on by an orthographic camera 10 m
## away (no fog before 38 m), one per linear value.
func _patches(env: Environment, values: Array) -> Array:
	var cam := Camera3D.new()
	cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	cam.size = 10.0
	cam.position = Vector3(0, 0, 10)
	var nodes := []
	for i in values.size():
		var q := MeshInstance3D.new()
		var mesh := QuadMesh.new()
		mesh.size = Vector2(2.0, 2.0)
		q.mesh = mesh
		q.material_override = _unshaded(values[i])
		q.position = Vector3((i % 6 - 2.5) * 2.5, (1.5 - i / 6) * 2.5, 0.0)
		nodes.append(q)
	var img: Image = await _frame(env, cam, nodes, 8)
	var out := []
	for i in values.size():
		var x := W / 2 + roundi((i % 6 - 2.5) * 2.5 * 36.0)
		var y := H / 2 - roundi((1.5 - i / 6) * 2.5 * 36.0)
		out.append(_pixel(img, x, y, "patch %s" % str(values[i])))
	return out


## A white sphere of radius 2 at the origin, seen from +Z by an orthographic camera (72 px a metre): the pixels
## along its vertical and horizontal diameters, with the normal at each pixel's centre.
func _ambient(env: Environment) -> Array:
	var cam := Camera3D.new()
	cam.projection = Camera3D.PROJECTION_ORTHOGONAL
	cam.size = 5.0
	cam.position = Vector3(0, 0, 10)
	var s := MeshInstance3D.new()
	var mesh := SphereMesh.new()
	mesh.radius = 2.0
	mesh.height = 4.0
	mesh.radial_segments = 256
	mesh.rings = 128
	s.mesh = mesh
	var m := StandardMaterial3D.new()
	m.albedo_color = Color(1, 1, 1)
	m.roughness = 1.0
	m.metallic = 0.0
	m.metallic_specular = 0.0
	s.material_override = m
	var img: Image = await _frame(env, cam, [s], 30)
	var out := []
	var px_m := float(H) / 5.0
	for k in range(-19, 20):
		var t := k * 0.05
		# vertical diameter: the pixel row whose centre is nearest to y = t * 2 m
		var y := int(floor(H / 2.0 - t * 2.0 * px_m))
		var x := W / 2
		out.append(_ambient_sample(img, x, y, px_m))
		if k != 0:
			x = int(floor(W / 2.0 + t * 2.0 * px_m))
			y = H / 2
			out.append(_ambient_sample(img, x, y, px_m))
	return out


func _ambient_sample(img: Image, x: int, y: int, px_m: float) -> Dictionary:
	var wx := (x + 0.5 - W / 2.0) / px_m / 2.0
	var wy := (H / 2.0 - (y + 0.5)) / px_m / 2.0
	var n := Vector3(wx, wy, sqrt(maxf(0.0, 1.0 - wx * wx - wy * wy)))
	var c := img.get_pixel(x, y)
	return {"n": [snappedf(n.x, 0.000001), snappedf(n.y, 0.000001), snappedf(n.z, 0.000001)],
		"pixel": [roundi(c.r * 255.0), roundi(c.g * 255.0), roundi(c.b * 255.0)]}


## Black and white unshaded patches straight ahead of a perspective camera at the origin, each at its distance:
## the pixel at the patch's centre (its length(vertex) is the distance).
func _fog(env: Environment) -> Array:
	var cam := Camera3D.new()
	cam.fov = 70.0
	cam.far = 300.0
	var nodes := []
	var dirs := []
	for i in FOG_D.size():
		for white in 2:
			var yaw := deg_to_rad((i - (FOG_D.size() - 1) * 0.5) * 9.0)
			var pitch := deg_to_rad(8.0 if white == 0 else -8.0)
			var dir := Vector3(sin(yaw) * cos(pitch), sin(pitch), -cos(yaw) * cos(pitch))
			var q := MeshInstance3D.new()
			var mesh := QuadMesh.new()
			var dist: float = FOG_D[i]
			mesh.size = Vector2(dist * 0.06, dist * 0.06)
			q.mesh = mesh
			q.material_override = _unshaded([1.0, 1.0, 1.0] if white == 1 else [0.0, 0.0, 0.0])
			q.position = dir * dist
			nodes.append(q)
			dirs.append([dir * dist, white, dist])
	for n: MeshInstance3D in nodes:
		n.look_at_from_position(n.position, Vector3.ZERO, Vector3.UP)
		n.rotate_object_local(Vector3.UP, PI)   # a QuadMesh faces +Z: turn it to the camera
	var img: Image = await _frame(env, cam, nodes, 8)
	# (the camera is freed with its scene: project with its settings: a vertical fov of 70 degrees)
	var proj := Projection.create_perspective(70.0, float(W) / float(H), 0.05, 300.0)
	var res := []
	for e in dirs:
		var pos: Vector3 = e[0]
		var clip: Vector4 = proj * Vector4(pos.x, pos.y, pos.z, 1.0)
		var sx := (clip.x / clip.w * 0.5 + 0.5) * W
		var sy := (0.5 - clip.y / clip.w * 0.5) * H
		res.append({"d": e[2], "white": e[1] == 1,
			"pixel": _pixel(img, int(floor(sx)), int(floor(sy)), "fog patch %s" % str(e[2]))})
	return res


## What is drawn behind everything when the fog is on (the sky): the middle column, every 20th row, for a camera at
## the origin looking along -Z (a vertical fov of 75 degrees, Camera3D's default).
func _sky_column(env: Environment) -> Array:
	var cam := Camera3D.new()
	var img: Image = await _frame(env, cam, [], 30)
	var out := []
	for y in range(10, H, 20):
		var c := img.get_pixel(W / 2, y)
		out.append([y, [roundi(c.r * 255.0), roundi(c.g * 255.0), roundi(c.b * 255.0)]])
	return out


func _sources() -> Dictionary:
	var out := {}
	for s: String in SOURCES:
		var f := FileAccess.open("res://" + s, FileAccess.READ)
		var ctx := HashingContext.new()
		ctx.start(HashingContext.HASH_SHA256)
		ctx.update(f.get_buffer(f.get_length()))
		out[s] = ctx.finish().hex_encode()
	return out


func _val(v: Variant) -> Variant:
	if v is Color:
		return [snappedf(v.r, 0.000001), snappedf(v.g, 0.000001), snappedf(v.b, 0.000001), snappedf(v.a, 0.000001)]
	if v is float:
		return snappedf(v, 0.000001)
	return v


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
