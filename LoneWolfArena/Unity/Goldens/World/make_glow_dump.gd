extends SceneTree
## unity/looks: the golden of the glow, made by the real Godot game at the pin: one frozen frame of the lobby and of the
## map (scripts/lobby.gd _build_stage, scripts/map_builder.gd _build_environment) on MEDIUM, drawn by the engine's own
## renderer without its glow and as the game has it, and what the renderer had in its 3D buffer (linear_to_srgb of the
## scene's colours, up to 4.0) before it added the glow and toned the frame. One file:
##   glow_dump.json  "width", "height", and for "lobby" and "map": "glow" (the environment's intensity, bloom, threshold,
##                   scale, cap and white), then four pictures, RGB bytes from the top left, deflated, as base64:
##                   "plain" the frame with its glow at no intensity, "glowing" the game's frame, and "dark" and "bright"
##                   the buffer: the frame with the linear tone map and no adjustment (exact up to 1.0), and the same at
##                   the brightness "bright_by" (up to 4.0). The glow is a blur of the frame over four sizes, each half
##                   the last, so a small window (WIDTH x HEIGHT) shows all of it. 3D scale 1, no anti-aliasing, nothing
##                   of the interface.
## Run from LoneWolfArena/ (imported once with --import) with a display (the renderer draws; xvfb-run is enough) and the
## lane's own user folder, the game's servers pointed at this machine:
##   LW_SERVER_URL=http://127.0.0.1:9 LW_MQTT_URL=ws://127.0.0.1:9 XDG_DATA_HOME=<lane scratch>/xdg \
##     xvfb-run -a godot --rendering-driver opengl3 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder). The output folder is the only argument: no machine
## path is written into a committed file.

const PIN := "c75d998"
const WIDTH := 160
const HEIGHT := 90
const BRIGHT_BY := 0.0327        # 1 / srgb_to_linear(4.0), Godot's cubic: the buffer's largest value shows as white

var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_glow_dump: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_glow_dump FAIL: ", why)


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or DisplayServer.get_name() == "headless":
		printerr("usage: xvfb-run -a godot --rendering-driver opengl3 --path . -s make_glow_dump.gd -- <out dir>")
		quit(2)
		return
	var game := root.get_node("Game")
	game.settings.graphics_auto = false     # (AUTO would measure this machine and take LOW)
	game.settings.graphics_auto_done = true
	game.settings.graphics = 1
	root.size = Vector2i(WIDTH, HEIGHT)
	var out := {"pin": PIN, "godot": Engine.get_version_info().string, "width": WIDTH, "height": HEIGHT, "bright_by": BRIGHT_BY}
	change_scene_to_file("res://scenes/lobby.tscn")
	await _frames(90)
	out["lobby"] = await _picture(args[0], "lobby", null)
	paused = false
	game.practice = true
	change_scene_to_file("res://scenes/arena.tscn")
	await _frames(90)
	# under the roof lights, down the yard: the lamps, the windows and the sun's patches in one picture
	var cam := Camera3D.new()
	current_scene.add_child(cam)
	cam.fov = 60.0
	cam.look_at_from_position(Vector3(-2.0, 1.7, 14.0), Vector3(1.0, 3.2, -10.0))
	out["map"] = await _picture(args[0], "map", cam)
	if _failed:
		quit(1)
		return
	var f := FileAccess.open(args[0].path_join("glow_dump.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(out, "", false) + "\n")
	f.close()
	print("make_glow_dump: ok")
	quit(0)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _picture(dir: String, name: String, cam: Camera3D) -> Dictionary:
	paused = true
	for n: Node in root.find_children("*", "", true, false):
		if n is CanvasLayer:
			(n as CanvasLayer).visible = false
		elif n is CanvasItem:
			(n as CanvasItem).visible = false
	root.scaling_3d_scale = 1.0
	root.msaa_3d = Viewport.MSAA_DISABLED
	if cam != null:
		cam.current = true
	var found := current_scene.find_children("*", "WorldEnvironment", true, false)
	if found.size() != 1:
		_fail("%s: %d environments" % [name, found.size()])
		return {}
	var e: Environment = (found[0] as WorldEnvironment).environment
	if not e.glow_enabled:
		_fail(name + ": no glow on MEDIUM")
	var intensity := e.glow_intensity
	var one := {"glow": {"intensity": intensity, "bloom": e.glow_bloom, "threshold": e.glow_hdr_threshold, "scale": e.glow_hdr_scale,
		"cap": e.glow_hdr_luminance_cap, "white": e.tonemap_white}}
	for kind: String in ["plain", "glowing", "dark", "bright"]:
		e.glow_intensity = intensity if kind == "glowing" else 0.0
		if kind == "dark" or kind == "bright":
			e.tonemap_mode = Environment.TONE_MAPPER_LINEAR
			e.adjustment_enabled = true
			# (the engine reads the brightness as an sRGB value)
			e.adjustment_brightness = Color(BRIGHT_BY, BRIGHT_BY, BRIGHT_BY).linear_to_srgb().r if kind == "bright" else 1.0
			e.adjustment_contrast = 1.0
			e.adjustment_saturation = 1.0
		await _frames(3)
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		if img.get_size() != Vector2i(WIDTH, HEIGHT):
			_fail("%s: the picture is %s" % [name, img.get_size()])
		img.convert(Image.FORMAT_RGB8)
		img.save_png(dir.path_join("glow_%s_%s.png" % [name, kind]))
		one[kind] = Marshalls.raw_to_base64(img.get_data().compress(FileAccess.COMPRESSION_DEFLATE))
	return one
