extends Node
## The WARDROBE's picture of an outfit, rendered by the game itself (its renderer, its character,
## its rifle) in the other portraits' framing (tools/media/render_keyart.py's "portrait" scene: the
## rifle-ready idle, the body turned 22 degrees, a 50 mm camera at 3 m, a warm key, a cool fill and
## two rims, a transparent background), then cut and fitted like them (tools/media/make_keyart.py
## portraits(): the figure's box, 97 % of 300 x 400, standing on the bottom edge):
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/portrait_bundle.gd
## writes <out_dir>/bundle_<id>.png for LW_PORTRAIT_BUNDLE (default: the legendary outfit); with
## LW_PORTRAIT_TO_ASSETS=1 also assets/ui/bundle_<id>.png and its print of the hero in PRINTS (a
## development run from the project's folder; import it afterwards: godot --headless --path .
## --import). Returns the failed checks. Render every outfit again when the character is rebuilt
## (a new body, face, hair or outfit) or an outfit's skins change: tests/bundle_unit.gd fails for a
## picture whose print is not the hero's as built now.

const RENDER := Vector2i(900, 1200)
const OUT_SIZE := Vector2i(300, 400)
## {outfit id: look_print of the hero its picture shows}, written with the picture.
const PRINTS := "res://tests/portrait_bundle.json"
var _fails := 0


## The hero in the outfit as built now, as a print: the MD5 of the character (its meshes, skeleton,
## idle and embedded textures) and of the outfit's own skins' textures (manifest.json), together.
static func look_print(id: String) -> String:
	var parts: Array[String] = [FileAccess.get_md5(CharacterModel.GLB)]
	var skins: Dictionary = CharacterModel.bundle_def(id).get("skins", {})
	var names := skins.keys()
	names.sort()
	for n: String in names:
		var s: Dictionary = skins[n]
		for k: String in ["albedo", "glow"]:
			if s.has(k):
				parts.append(FileAccess.get_md5(CharacterModel.SKIN_DIR + String(s[k])))
	return ":".join(parts).md5_text()


## PRINTS as kept ({} without it).
static func read_prints() -> Dictionary:
	if not FileAccess.file_exists(PRINTS):
		return {}
	var d: Variant = JSON.parse_string(FileAccess.get_file_as_string(PRINTS))
	return d as Dictionary if d is Dictionary else {}


## Keeps the outfit's print in PRINTS (the other outfits' as they are).
static func _save_print(id: String) -> Error:
	var kept := read_prints()
	kept[id] = look_print(id)
	var f := FileAccess.open(ProjectSettings.globalize_path(PRINTS), FileAccess.WRITE)
	if f == null:
		return FileAccess.get_open_error()
	f.store_string(JSON.stringify(kept, "\t", true) + "\n")
	f.close()
	return OK


func run(at: Node) -> int:
	var id := OS.get_environment("LW_PORTRAIT_BUNDLE")
	if id == "":
		id = CharacterModel.LEGENDARY_ID
	await at.wait(0.5)
	var vp := SubViewport.new()
	vp.size = RENDER
	vp.own_world_3d = true
	vp.transparent_bg = true
	vp.msaa_3d = Viewport.MSAA_4X
	vp.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	add_child(vp)
	var env := WorldEnvironment.new()
	var e := Environment.new()
	e.background_mode = Environment.BG_CLEAR_COLOR
	e.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	e.ambient_light_color = Color(0.32, 0.33, 0.38)
	e.ambient_light_energy = 1.3
	e.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	e.tonemap_exposure = 1.0
	env.environment = e
	vp.add_child(env)
	# the studio: [position, colour, energy] of each light, aimed at the chest
	for l: Array in [[Vector3(1.8, 2.6, 2.6), Color(1.0, 0.92, 0.84), 1.5], [Vector3(-2.4, 1.4, 2.0), Color(0.7, 0.8, 1.0), 0.8],
			[Vector3(-1.2, 2.4, -2.2), Color(0.9, 0.95, 1.0), 1.3], [Vector3(1.6, 1.8, -2.0), Color(1.0, 0.8, 0.6), 0.9]]:
		var d := DirectionalLight3D.new()
		d.light_color = l[1]
		d.light_energy = l[2]
		vp.add_child(d)
		d.look_at_from_position(l[0], Vector3(0, 1.1, 0))
	var cam := Camera3D.new()
	cam.fov = 39.6                          # a 50 mm lens on the 36 mm film, along the height
	vp.add_child(cam)
	cam.look_at_from_position(Vector3(0.2, 1.05, 3.0), Vector3(0.08, 0.92, 0.0))
	cam.current = true
	var m := CharacterModel.new()
	vp.add_child(m)
	m.setup(id, true)
	m.set_glow(true)
	m.equip_weapon("weapon_ar")
	m.rotation.y = PI + deg_to_rad(22.0)     # (the model faces -Z: turned to the camera, then 22 degrees to its left)
	m.set_aim(0.0, -m.basis.z)              # the gun along his facing, level
	await at.wait(1.5)                      # the idle's grip settles, the gun follows the hand
	await RenderingServer.frame_post_draw
	var img := vp.get_texture().get_image()
	_check(img != null and not img.is_empty(), "the portrait rendered")
	if img == null or img.is_empty():
		return _fails
	img.convert(Image.FORMAT_RGBA8)
	var box := img.get_used_rect()
	_check(box.size.x > 100 and box.size.y > 300, "the figure is in the picture (%s)" % box)
	var fig := img.get_region(box)
	var sc := minf(OUT_SIZE.y * 0.97 / box.size.y, OUT_SIZE.x * 0.96 / box.size.x)
	fig.resize(maxi(1, int(box.size.x * sc)), maxi(1, int(box.size.y * sc)), Image.INTERPOLATE_LANCZOS)
	var out := Image.create_empty(OUT_SIZE.x, OUT_SIZE.y, false, Image.FORMAT_RGBA8)
	out.fill(Color(0, 0, 0, 0))
	out.blend_rect(fig, Rect2i(Vector2i.ZERO, fig.get_size()),
		Vector2i((OUT_SIZE.x - fig.get_width()) / 2, OUT_SIZE.y - fig.get_height() - 4))
	var file_name := "bundle_%s.png" % id
	out.save_png(String(at.get("shots_dir")).path_join(file_name))
	if OS.get_environment("LW_PORTRAIT_TO_ASSETS") == "1":
		_check(out.save_png(ProjectSettings.globalize_path("res://assets/ui/" + file_name)) == OK,
			"written to assets/ui/" + file_name)
		_check(_save_print(id) == OK, "its print of the hero kept in " + PRINTS)
	print("portrait %s: figure %s scaled %.3f" % [file_name, box, sc])
	vp.queue_free()
	return _fails


func _check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
		print("FAIL  " + what)
	else:
		print("ok    " + what)
