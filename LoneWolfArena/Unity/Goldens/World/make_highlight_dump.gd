extends SceneTree
## The golden of how much a light's highlight counts in a match, made by the real Godot game at the pin: small plates that
## give back no diffuse light (black ones and bare metal), each turned to within 35 degrees of where it would mirror the
## light into the camera, under one light at a time: the map's sun and its fill (scripts/map_builder.gd
## _build_environment) and the flash of a shot (scripts/effects.gd muzzle_flash), drawn by the engine's own renderer with
## nothing else in the picture (no ambient light, no reflections, no fog, no glow, the linear tone map, no adjustment). It
## settles what light_specular each of them has and whether the renderer counts it once or twice. One file:
##   highlight_dump.json  "materials": [r, g, b (sRGB), metallic, roughness, specular] each; "lights": for each light its
##                        name, class, light_specular, energy, colour (sRGB) and where it shines (`toward`) or stands (`at`,
##                        `range`, `attenuation`), the camera's place, its plates, [px, py, pz, nx, ny, nz, material]
##                        each (Godot's world), and their colours in the picture, three bytes a plate, as base64.
## 3D scale 1, no anti-aliasing, no interface. Run from LoneWolfArena/ (imported once with --import) with a display (the
## renderer draws; xvfb-run is enough) and the lane's own user folder, the game's servers pointed at this machine:
##   LW_SERVER_URL=http://127.0.0.1:9 LW_MQTT_URL=ws://127.0.0.1:9 XDG_DATA_HOME=<lane scratch>/xdg \
##     xvfb-run -a godot --rendering-driver opengl3 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder). The output folder is the only argument: no machine
## path is written into a committed file.

const PIN := "c75d998"
const CELL := 9                  # (odd: a pixel lies exactly on a cell's middle)
const COLS := 12
const ROWS := 8                  # (the window is at least 64 px high)
## Shield ice at its roughest and in between (shield_wall.gd: specular 0.65, roughness 0.18 to 0.55), the floor's gloss, bare metal.
const MATERIALS := [
	[0.0, 0.0, 0.0, 0.0, 0.55, 0.65],
	[0.0, 0.0, 0.0, 0.0, 0.38, 0.65],
	[0.0, 0.0, 0.0, 0.0, 0.62, 0.5],
	[0.5, 0.52, 0.55, 1.0, 0.7, 0.5],
]
const EYE := Vector3(0.6, 0.75, 0.15)            # toward the camera from the plates: 50 to 60 degrees off the sun's and the fill's light
const FAR := 3.0
const FLASH_AT := Vector3(0.95, 0.35, 0.45)

var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_highlight_dump: %s; run it as its header says" % why)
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
	printerr("make_highlight_dump FAIL: ", why)


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or DisplayServer.get_name() == "headless":
		printerr("usage: xvfb-run -a godot --rendering-driver opengl3 --path . -s make_highlight_dump.gd -- <out dir>")
		quit(2)
		return
	root.size = Vector2i(COLS * CELL, ROWS * CELL)
	root.scaling_3d_scale = 1.0
	root.msaa_3d = Viewport.MSAA_DISABLED
	var scene := Node3D.new()
	root.add_child(scene)
	current_scene = scene
	# the map's lights and its environment, as the game builds them
	var holder := Node3D.new()
	scene.add_child(holder)
	var map = load("res://scripts/map_builder.gd").new()
	map.build(holder)
	var e: Environment = map.env.environment.duplicate()
	e.background_mode = Environment.BG_COLOR
	e.background_color = Color.BLACK
	e.ambient_light_source = Environment.AMBIENT_SOURCE_DISABLED
	e.reflected_light_source = Environment.REFLECTION_SOURCE_DISABLED
	e.fog_enabled = false
	e.glow_enabled = false
	e.adjustment_enabled = false
	e.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	e.tonemap_exposure = 1.0
	# a shot's flash, as the game makes it (a copy: the game's own is freed after 0.05 s)
	var fx = load("res://scripts/effects.gd")
	fx.lights_enabled = true
	fx.muzzle_flash(scene, FLASH_AT, Vector3.FORWARD)
	var flash: OmniLight3D = null
	for n: Node in scene.get_children():
		if n is OmniLight3D:
			flash = (n as OmniLight3D).duplicate()
	if flash == null:
		_fail("muzzle_flash made no light")
		quit(1)
		return
	flash.name = "Flash"
	var lights: Array[Light3D] = [map.sun.duplicate(), map.fill.duplicate(), flash]
	holder.free()
	for n: Node in scene.get_children():
		n.queue_free()
	await process_frame
	var we := WorldEnvironment.new()
	we.environment = e
	scene.add_child(we)
	for l in lights:
		scene.add_child(l)
		l.visible = false
	var cam := Camera3D.new()
	scene.add_child(cam)
	cam.current = true
	cam.fov = 25.0
	cam.look_at_from_position(EYE.normalized() * FAR, Vector3.ZERO)
	cam.force_update_transform()
	var out := {"pin": PIN, "godot": Engine.get_version_info().string, "materials": MATERIALS, "lights": []}
	for l in lights:
		l.visible = true
		var plates: Array[MeshInstance3D] = []
		var one := {"name": String(l.name), "class": l.get_class(), "specular": snappedf(l.light_specular, 1e-6),
			"energy": snappedf(l.light_energy, 1e-6), "color": _three(Vector3(l.light_color.r, l.light_color.g, l.light_color.b)),
			"camera": _three(cam.global_position)}
		if l is OmniLight3D:
			one.merge({"at": _three(l.global_position), "range": (l as OmniLight3D).omni_range,
				"attenuation": (l as OmniLight3D).omni_attenuation})
		else:
			one["toward"] = _three(-l.global_basis.z)
		one["plates"] = _place(scene, cam, l, plates)
		one["bytes"] = await _picture(args[0], String(l.name))
		out["lights"].append(one)
		for p in plates:
			p.free()
		l.visible = false
	if _failed:
		quit(1)
		return
	var f := FileAccess.open(args[0].path_join("highlight_dump.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(out, "", false) + "\n")
	f.close()
	print("make_highlight_dump: ok")
	quit(0)


func _three(v: Vector3) -> Array:
	return [snappedf(v.x, 1e-6), snappedf(v.y, 1e-6), snappedf(v.z, 1e-6)]


## The middle of the k-th cell, in the picture's pixels.
func _centre(k: int) -> Vector2:
	return Vector2((k % COLS) * CELL + CELL * 0.5, int(k / float(COLS)) * CELL + CELL * 0.5)


## One plate in the middle of each cell of the window, facing the camera, its normal turned away from the middle between the
## camera and the light by up to 35 degrees: [place, normal, material] each.
func _place(scene: Node3D, cam: Camera3D, l: Light3D, plates: Array[MeshInstance3D]) -> Array:
	var a := []
	var to_units := root.get_visible_rect().size / Vector2(COLS * CELL, ROWS * CELL)
	for k in COLS * ROWS:
		var p := cam.project_position(_centre(k) * to_units, FAR)
		var to_eye := (cam.global_position - p).normalized()
		var to_light := (l.global_position - p).normalized() if l is OmniLight3D else l.global_basis.z
		var half := (to_eye + to_light).normalized()
		var x := half.cross(Vector3.UP).normalized()
		var y := x.cross(half)
		var c := 1.0 - fposmod(k * 0.5698403, 1.0) * 0.18
		var turn := k * 2.3999632
		var normal := (half * c + (x * cos(turn) + y * sin(turn)) * sqrt(1.0 - c * c)).normalized()
		if normal.dot(to_eye) < 0.1 or normal.dot(to_light) < 0.1:
			_fail("%s: plate %d looks away" % [l.name, k])
		var m: int = k % MATERIALS.size()
		plates.append(_plate(scene, p, cam.global_basis, FAR * 0.03, normal, m))
		a.append(_three(p) + _three(normal) + [m])
	return a


func _plate(scene: Node3D, p: Vector3, facing: Basis, half: float, normal: Vector3, m: int) -> MeshInstance3D:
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
	scene.add_child(mi)
	return mi


func _picture(dir: String, name: String) -> String:
	for i in 4:
		await process_frame
	await RenderingServer.frame_post_draw
	var img := root.get_texture().get_image()
	if img.get_size() != Vector2i(COLS * CELL, ROWS * CELL):
		_fail("%s: the picture is %s" % [name, img.get_size()])
		return ""
	img.convert(Image.FORMAT_RGB8)
	img.save_png(dir.path_join("highlight_%s.png" % name))
	var bytes := PackedByteArray()
	for k in COLS * ROWS:
		var c := img.get_pixelv(Vector2i(_centre(k)))
		bytes.append_array([c.r8, c.g8, c.b8])
	return Marshalls.raw_to_base64(bytes)
