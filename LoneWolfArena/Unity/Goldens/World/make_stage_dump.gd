extends SceneTree
## unity/looks: the golden of the lobby's light, made by the real Godot game at the pin: small plates of known colours,
## roughness and metal at known places and turns inside the lobby's own stage (scripts/lobby.gd _build_stage: its
## environment, its sun, its five lights), drawn by the engine's own renderer, and what the renderer had in its 3D buffer
## for each (linear_to_srgb of the scene's colours, up to 4.0) before it toned the frame. One file:
##   stage_dump.json  "bright_by"; "materials": [r, g, b (sRGB), metallic, roughness, specular] each; "views": for each
##                    view its camera (Godot's world) and its plates, [px, py, pz, nx, ny, nz, material] each; "pictures":
##                    for each view and kind the plates' colours, three bytes a plate, as base64. A kind is the graphics
##                    level ("low": one pass, "medium": the key light in a pass of its own), "lights" without the sky's
##                    reflection or "sky" with it as the game has it, and "dark" (the linear tone map and no adjustment:
##                    exact up to 1.0) or "bright" (the same at the brightness "bright_by": up to 4.0). "sky": the sky
##                    without a plate, [dx, dy, dz] and its colours the same way.
## The plates cast no shadow and nothing else of the stage is shown. 3D scale 1, no anti-aliasing, no interface.
## The reference is the game on a phone, so the engine's phone settings are asked for in an override.cfg beside
## project.godot (it refuses to run without the first):
##   [rendering]
##   shading/overrides/force_lambert_over_burley=true
##   reflections/sky_reflections/ggx_samples=16
## Run from LoneWolfArena/ (imported once with --import) with a display (the renderer draws; xvfb-run is enough) and the
## lane's own user folder, the game's servers pointed at this machine:
##   LW_SERVER_URL=http://127.0.0.1:9 LW_MQTT_URL=ws://127.0.0.1:9 XDG_DATA_HOME=<lane scratch>/xdg \
##     xvfb-run -a godot --rendering-driver opengl3 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder). The output folder is the only argument: no machine
## path is written into a committed file.

const PIN := "c75d998"
const CELL := 9                  # (odd: a pixel lies exactly on a cell's middle)
const COLS := 16
const ROWS := 9
const BRIGHT_BY := 0.0327        # 1 / srgb_to_linear(4.0), Godot's cubic: the buffer's largest value shows as white
const LAMBERT := "rendering/shading/overrides/force_lambert_over_burley"
## The floor's and the podium plate's, white cloth, skin, bare steel, a gloss.
const MATERIALS := [
	[0.30, 0.28, 0.29, 0.15, 0.62, 0.5],
	[0.42, 0.42, 0.44, 0.75, 0.38, 0.5],
	[0.85, 0.85, 0.85, 0.0, 1.0, 0.5],
	[0.76, 0.55, 0.42, 0.0, 0.7, 0.5],
	[0.60, 0.60, 0.62, 1.0, 0.3, 0.5],
	[0.15, 0.15, 0.20, 0.0, 0.2, 0.5],
]
## Each view: its name, where its camera is and looks, its field of view, and how near and far its plates are.
const VIEWS := [
	["stage", Vector3(0, 0.95, 3.18), Vector3(0, 1.1, 0), 38.0, 2.0, 4.6],
	["face", Vector3(0.1, 1.8, 1.5), Vector3(0, 1.87, 0), 38.0, 0.9, 2.2],
	["behind", Vector3(1.2, 1.6, -3.4), Vector3(0, 1.0, 0), 50.0, 1.6, 6.0],
]

var _failed := false
var _plates: Array[MeshInstance3D] = []


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why == "" and not bool(ProjectSettings.get_setting(LAMBERT)):
		why = "no override.cfg with the phone's settings"
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_stage_dump: %s; run it as its header says" % why)
		quit(2)
		return
	_run()


## Why this run would touch a Godot user folder that is not its own ("" when it is its own).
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
	printerr("make_stage_dump FAIL: ", why)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or DisplayServer.get_name() == "headless":
		printerr("usage: xvfb-run -a godot --rendering-driver opengl3 --path . -s make_stage_dump.gd -- <out dir>")
		quit(2)
		return
	var game := root.get_node("Game")
	game.settings.graphics_auto = false     # (AUTO would measure this machine and take LOW)
	game.settings.graphics_auto_done = true
	game.settings.graphics = 1
	root.size = Vector2i(COLS * CELL, ROWS * CELL)
	change_scene_to_file("res://scenes/lobby.tscn")
	await _frames(60)
	paused = true
	for n: Node in root.find_children("*", "", true, false):
		if n is CanvasLayer:
			(n as CanvasLayer).visible = false
		elif n is CanvasItem:
			(n as CanvasItem).visible = false
	var e: Environment = (current_scene.get_node("StageEnv") as WorldEnvironment).environment
	var out := {"pin": PIN, "godot": Engine.get_version_info().string, "bright_by": BRIGHT_BY, "materials": MATERIALS,
		"lights": _lights(), "views": {}, "pictures": {}}
	var cam := Camera3D.new()
	current_scene.add_child(cam)
	cam.current = true
	for v: Array in VIEWS:
		cam.fov = v[3]
		cam.look_at_from_position(v[1], v[2])
		cam.force_update_transform()
		out["views"][v[0]] = {"camera": _three(v[1]), "plates": _place(cam, v[4], v[5])}
		for level: String in ["low", "medium"]:
			_level(game, e, level)
			for part: String in ["lights", "sky"]:
				e.reflected_light_source = (Environment.REFLECTION_SOURCE_DISABLED if part == "lights"
					else Environment.REFLECTION_SOURCE_BG)
				for kind: String in (["dark"] if level == "low" else ["dark", "bright"]):
					out["pictures"]["%s_%s_%s_%s" % [v[0], level, part, kind]] = await _picture(args[0],
						"%s_%s_%s_%s" % [v[0], level, part, kind], e, kind)
		for p in _plates:
			p.free()
		_plates.clear()
	# the sky itself, its sun in the middle
	_level(game, e, "medium")
	cam.fov = 60.0
	cam.look_at_from_position(Vector3(0, 0.95, 3.18), Vector3(0, 0.95, 3.18) + Vector3(0.85, 0.17, -1.0))
	cam.force_update_transform()
	var toward := []
	for k in COLS * ROWS:
		toward.append(_three(cam.project_ray_normal(_cell(k))))
	out["sky"] = {"toward": toward, "dark": await _picture(args[0], "sky_dark", e, "dark"),
		"bright": await _picture(args[0], "sky_bright", e, "bright")}
	if _failed:
		quit(1)
		return
	var f := FileAccess.open(args[0].path_join("stage_dump.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(out, "", false) + "\n")
	f.close()
	print("make_stage_dump: ok")
	quit(0)


## The stage's lights that are on, as the scene holds them (the port's own table is checked against them).
func _lights() -> Array:
	var a := []
	for n: Node in current_scene.find_children("*", "Light3D", true, false):
		var l := n as Light3D
		if not l.is_visible_in_tree():
			continue
		var one := {"name": String(l.name), "at": _three(l.global_position), "toward": _three(-l.global_basis.z), "color": [l.light_color.r,
			l.light_color.g, l.light_color.b], "energy": l.light_energy, "specular": l.light_specular}
		if l is SpotLight3D:
			one.merge({"range": (l as SpotLight3D).spot_range, "attenuation": (l as SpotLight3D).spot_attenuation,
				"angle": (l as SpotLight3D).spot_angle, "angle_attenuation": (l as SpotLight3D).spot_angle_attenuation})
		elif l is OmniLight3D:
			one.merge({"range": (l as OmniLight3D).omni_range, "attenuation": (l as OmniLight3D).omni_attenuation})
		a.append(one)
	return a


func _three(v: Vector3) -> Array:
	return [snappedf(v.x, 1e-6), snappedf(v.y, 1e-6), snappedf(v.z, 1e-6)]


## The middle of the k-th cell, in the picture's pixels.
func _centre(k: int) -> Vector2:
	return Vector2((k % COLS) * CELL + CELL * 0.5, int(k / float(COLS)) * CELL + CELL * 0.5)


## The same in the interface's units, which the camera's projections take.
func _cell(k: int) -> Vector2:
	return _centre(k) * root.get_visible_rect().size / Vector2(COLS * CELL, ROWS * CELL)


## One plate in the middle of each cell of the window, facing the camera, at a depth between `near` and `far`, its normal
## turned away from the camera by up to 87 degrees: [place, normal, material] each.
func _place(cam: Camera3D, near: float, far: float) -> Array:
	var a := []
	var n := COLS * ROWS
	for k in n:
		var p := cam.project_position(_cell(k), lerpf(near, far, fposmod(k * 0.7548777, 1.0)))
		var to_eye := (cam.global_position - p).normalized()
		var x := to_eye.cross(Vector3.UP).normalized()
		var y := x.cross(to_eye)
		var c := 1.0 - fposmod(k * 0.5698403, 1.0) * 0.95
		var turn := k * 2.3999632
		var normal := (to_eye * c + (x * cos(turn) + y * sin(turn)) * sqrt(1.0 - c * c)).normalized()
		var m: int = k % MATERIALS.size()
		_plates.append(_plate(p, cam.global_basis, p.distance_to(cam.global_position) * 0.03, normal, m))
		a.append(_three(p) + _three(normal) + [m])
	return a


func _plate(p: Vector3, facing: Basis, half: float, normal: Vector3, m: int) -> MeshInstance3D:
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = PackedVector3Array([facing.x * -half + facing.y * half, facing.x * half + facing.y * half,
		facing.x * half - facing.y * half, facing.x * -half - facing.y * half])
	arrays[Mesh.ARRAY_NORMAL] = PackedVector3Array([normal, normal, normal, normal])
	arrays[Mesh.ARRAY_INDEX] = PackedInt32Array([0, 1, 2, 0, 2, 3])
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	var sm := StandardMaterial3D.new()
	var v: Array = MATERIALS[m]
	sm.albedo_color = Color(v[0], v[1], v[2])
	sm.metallic = v[3]
	sm.roughness = v[4]
	sm.metallic_specular = v[5]
	mesh.surface_set_material(0, sm)
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mi.position = p
	current_scene.add_child(mi)
	return mi


func _level(game: Node, e: Environment, level: String) -> void:
	game.settings.graphics = 0 if level == "low" else 1
	current_scene.call("_apply_quality")
	root.scaling_3d_scale = 1.0
	root.msaa_3d = Viewport.MSAA_DISABLED
	for n: Node in current_scene.find_children("*", "GeometryInstance3D", true, false):
		(n as GeometryInstance3D).visible = n in _plates      # (the call above turns the dust on again)
	if e.glow_enabled != (level == "medium"):
		_fail(level + ": the glow")
	e.glow_intensity = 0.0           # (the buffer stays the glow's: up to 4.0)
	e.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	e.tonemap_exposure = 1.0
	e.adjustment_enabled = true
	e.adjustment_contrast = 1.0
	e.adjustment_saturation = 1.0


func _picture(dir: String, name: String, e: Environment, kind: String) -> String:
	# (the engine reads the brightness as an sRGB value)
	e.adjustment_brightness = Color(BRIGHT_BY, BRIGHT_BY, BRIGHT_BY).linear_to_srgb().r if kind == "bright" else 1.0
	await _frames(4)
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	if img.get_size() != Vector2i(COLS * CELL, ROWS * CELL):
		_fail("%s: the picture is %s" % [name, img.get_size()])
		return ""
	img.convert(Image.FORMAT_RGB8)
	img.save_png(dir.path_join("stage_%s.png" % name))
	var bytes := PackedByteArray()
	for k in COLS * ROWS:
		var c := img.get_pixelv(Vector2i(_centre(k)))
		bytes.append_array([c.r8, c.g8, c.b8])
	return Marshalls.raw_to_base64(bytes)
