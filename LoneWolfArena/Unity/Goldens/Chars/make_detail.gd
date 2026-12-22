extends SceneTree
## unity/looks: the golden of the far fighters' detail, made by the real Godot game at the pin (scripts/bundle_body.gd:
## FAR_LOD_BIAS, lod_bias_for; the levels of detail its import made of the character's meshes; the engine's own pick of a
## level). One file:
##   detail.json  "meshes": every mesh of the four bodies (assets/character/meshy) and of character.glb by its node's
##                name, a list per surface: its triangles, then its levels, each [edge length in metres, triangles].
##                "bias": lod_bias_for of a bot, the player and a model that is no fighter's at graphics 0 to 3.
##                "drawn": what the renderer drew of one body standing alone at a distance (metres from the camera to the
##                middle of the body, ahead of it), for each window width, field of view and bias: the triangles, which
##                tell the level; "box" is the body's box as the renderer has it (position and size at the origin).
##                "fighter": the same for the game's own bot, standing in its idle pose with its gun away, its triangles
##                by the distance from the camera to its feet (camera 1.2 m high, level). "reach": how far the box round
##                that bot (wolf) comes towards the camera from its feet, in metres, turned by each eighth of a turn,
##                standing without a gun and with one in its hands: measured by where its first level begins (the engine
##                measures a fighter's distance to its posed box, which no script can read); "top": how high that box is,
##                measured the same way from above.
## Run from LoneWolfArena/ (imported once with --import) with a display (the renderer draws; xvfb-run is enough) and the
## lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg xvfb-run -a godot --rendering-driver opengl3 --path . -s <this file> -- <out dir>
## It refuses to run (exit 2, before the game's autoloads start) without that folder (XDG_DATA_HOME unset, the
## machine's shared default, or not holding Godot's user folder). The output folder is the only argument: no machine
## path is written into a committed file.

const PIN := "c75d998"
const BODIES := ["hero_75", "orange", "purple", "yellow"]
const WIDTHS := [1280, 2400]
const HEIGHTS := {1280: 720, 2400: 1080}
const FOVS := [60.0, 35.0]
const BIASES := [1.0, 0.4]
const DISTANCES := [2.0, 3.0, 4.0, 5.0, 6.0, 8.0, 10.0, 12.0, 15.0, 19.0, 24.0, 30.0, 40.0, 55.0]

var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_detail: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_detail FAIL: ", why)


func _run() -> void:
	await process_frame
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or DisplayServer.get_name() == "headless":
		printerr("usage: xvfb-run -a godot --rendering-driver opengl3 --path . -s make_detail.gd -- <out dir>")
		quit(2)
		return
	var golden := {"pin": PIN, "godot": Engine.get_version_info().string}
	var meshes := {}
	var body_mesh: Mesh = null
	for key: String in BODIES:
		_levels("res://assets/character/meshy/%s.glb" % key, meshes)
	_levels("res://assets/character/character.glb", meshes)
	golden["meshes"] = meshes
	golden["bias"] = _bias()
	var scene := (load("res://assets/character/meshy/hero_75.glb") as PackedScene).instantiate()
	body_mesh = (scene.find_children("*", "MeshInstance3D", true, false)[0] as MeshInstance3D).mesh
	scene.free()
	golden["drawn"] = await _drawn(body_mesh)
	golden["fighter"] = await _fighter()
	if _failed:
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(args[0])
	var f := FileAccess.open(args[0].path_join("detail.json"), FileAccess.WRITE)
	f.store_string(JSON.stringify(golden, "", false) + "\n")
	f.close()
	print("make_detail: ok")
	quit(0)


func _levels(path: String, into: Dictionary) -> void:
	var inst := (load(path) as PackedScene).instantiate()
	for mi: MeshInstance3D in inst.find_children("*", "MeshInstance3D", true, false):
		var surfaces := []
		for s in mi.mesh.get_surface_count():
			var d := RenderingServer.mesh_get_surface(mi.mesh.get_rid(), s)
			var levels := []
			for l: Dictionary in d.get("lods", []):
				var ib: PackedByteArray = l.index_data
				levels.append([snappedf(l.edge_length, 0.000001), ib.size() / (2 if d.vertex_count <= 65536 else 4) / 3])
			surfaces.append({"triangles": d.index_count / 3, "levels": levels})
		into[String(mi.name)] = surfaces
	inst.free()


func _bias() -> Dictionary:
	var game := root.get_node("Game")
	var bodies: GDScript = load("res://scripts/bundle_body.gd")
	var model: GDScript = load("res://scripts/character_model.gd")
	var saved: int = game.settings.graphics
	var out := {"far": bodies.FAR_LOD_BIAS, "bot": [], "player": [], "nobody": []}
	for g in 4:
		game.settings.graphics = g
		for who: String in ["bot", "player", "nobody"]:
			var holder: Node3D
			if who == "bot":
				holder = load("res://scripts/fighter.gd").new()
			elif who == "player":
				holder = load("res://scripts/player.gd").new()
			else:
				holder = Node3D.new()
			var m: Node3D = model.new()
			holder.add_child(m)
			out[who].append(bodies.lod_bias_for(m))
			holder.free()
	game.settings.graphics = saved
	return out


## The primitives the window's 3D view drew in the frame just drawn.
func _count() -> int:
	return root.get_render_info(Viewport.RENDER_INFO_TYPE_VISIBLE, Viewport.RENDER_INFO_PRIMITIVES_IN_FRAME)


func _set_window(width: int) -> void:
	root.size = Vector2i(width, HEIGHTS[width])
	for i in 4:
		await process_frame


func _drawn(mesh: Mesh) -> Dictionary:
	var world := Node3D.new()
	root.add_child(world)
	var cam := Camera3D.new()
	world.add_child(cam)
	cam.current = true
	cam.far = 200.0
	var mi := MeshInstance3D.new()
	mi.mesh = mesh
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	world.add_child(mi)
	var box := mesh.get_aabb()
	var out := {"mesh": "Char_hero_75", "box": [box.position.x, box.position.y, box.position.z, box.size.x, box.size.y, box.size.z],
		"distances": DISTANCES, "runs": []}
	for width: int in WIDTHS:
		await _set_window(width)
		if root.size.x != width:
			_fail("the window is %d wide, not %d" % [root.size.x, width])
		for fov: float in FOVS:
			cam.fov = fov
			for bias: float in BIASES:
				mi.lod_bias = bias
				var row := []
				for d: float in DISTANCES:
					cam.position = box.get_center() + Vector3(0.0, 0.0, d)
					await process_frame
					await RenderingServer.frame_post_draw
					await RenderingServer.frame_post_draw
					row.append(_count())
				out.runs.append({"width": width, "height": HEIGHTS[width], "fov": fov, "bias": bias, "triangles": row})
	world.queue_free()
	await process_frame
	return out


func _fighter() -> Dictionary:
	var game := root.get_node("Game")
	var world := Node3D.new()
	root.add_child(world)
	var cam := Camera3D.new()
	world.add_child(cam)
	cam.current = true
	cam.far = 200.0
	cam.fov = 60.0
	await _set_window(1280)
	var out := {"width": 1280, "height": 720, "fov": 60.0, "eye": 1.2, "runs": []}
	for look: String in ["wolf", "default"]:
		var holder: Node3D = load("res://scripts/fighter.gd").new()
		var m: Node3D = load("res://scripts/character_model.gd").new()
		world.add_child(holder)
		holder.set_process(false)
		holder.set_physics_process(false)
		holder.add_child(m)
		m.setup(look, false)
		for mi: MeshInstance3D in m.find_children("*", "MeshInstance3D", true, false):
			mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		for i in 30:
			await process_frame
		for g: int in [1, 2]:
			game.settings.graphics = g
			if m.bundle_body != null:
				m.bundle_body.update_detail()
			var row := []
			for d: float in DISTANCES:
				row.append(await _at(cam, d))
			out.runs.append({"outfit": look, "graphics": g, "triangles": row})
		holder.queue_free()
		await process_frame
	out["reach"] = {}
	out["top"] = {}
	for gun: bool in [false, true]:
		var name := "gun" if gun else "none"
		var measured := await _reach(world, cam, gun)
		out.top[name] = measured.pop_back()
		out.reach[name] = measured
	world.queue_free()
	return out


## How far a standing bot's box comes towards the camera (metres from its feet), turned by each eighth of a turn; the last
## number is how far up it comes, seen from above.
func _reach(world: Node3D, cam: Camera3D, gun: bool) -> Array:
	var holder: Node3D = load("res://scripts/fighter.gd").new()
	var m: Node3D = load("res://scripts/character_model.gd").new()
	world.add_child(holder)
	holder.set_process(false)
	holder.set_physics_process(false)
	holder.add_child(m)
	m.setup("wolf", gun)
	for mi: GeometryInstance3D in m.find_children("*", "GeometryInstance3D", true, false):
		mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	for i in 30:
		await process_frame
	root.get_node("Game").settings.graphics = 2
	m.bundle_body.update_detail()
	var edge := 0.0
	for mi: MeshInstance3D in m.find_children("Char_hero_75", "MeshInstance3D", true, false):
		edge = RenderingServer.mesh_get_surface(mi.mesh.get_rid(), 0).lods[0].edge_length
	if edge <= 0.0:
		_fail("no body to measure")
		return []
	var border := edge * 1280.0 / (2.0 * tan(deg_to_rad(30.0)) * 1280.0 / 720.0)
	var out := []
	for k in 9:
		holder.rotation.y = TAU * k / 8.0
		var above := k == 8
		cam.rotation.x = -PI / 2.0 if above else 0.0
		var near := border - 0.5 + (1.2 if above else 0.0)
		var far := border + 1.5 + (1.2 if above else 0.0)
		var full := await _at(cam, near, above)
		if full - await _at(cam, far, above) < 9000:
			_fail("the first level does not begin between %.2f and %.2f m" % [near, far])
			return []
		while far - near > 0.002:
			var mid := (near + far) / 2.0
			if full - await _at(cam, mid, above) < 9000:
				near = mid
			else:
				far = mid
		out.append(snappedf((near + far) / 2.0 - border, 0.001))
	cam.rotation.x = 0.0
	holder.queue_free()
	await process_frame
	return out


func _at(cam: Camera3D, d: float, above := false) -> int:
	cam.position = Vector3(0.0, d, 0.0) if above else Vector3(0.0, 1.2, d)
	await process_frame
	await RenderingServer.frame_post_draw
	await RenderingServer.frame_post_draw
	return _count()
