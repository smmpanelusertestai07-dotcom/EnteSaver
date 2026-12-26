extends RefCounted
## Unit tests of the Meshy characters on our skeleton (assets/character/meshy/, made by
## tools/character/meshy_fit.py), run from tests/run_tests.gd:
## - the folder's manifest lists them, and each GLB loads as one skinned mesh with one surface and
##   one material, at most MAX_TRIANGLES triangles; its maps are the plain files beside it, each at
##   most MAX_TEXTURE_PX and imported VRAM-compressed (ETC2/ASTC on phones) with mipmaps; the
##   material double-sided exactly when the manifest says the body has open sheets;
## - its skeleton is ours exactly: the bones of character.glb with their names, parents, rest
##   rotations and offsets (the fitter re-posed and re-proportioned the mesh onto our rest pose, so
##   the game never changes the skeleton for an outfit: the hit zones stay ROOKIE's);
## - every clip the game plays (character.glb, anims_extra.glb, anims_extra2.glb) finds every
##   track on it and puts every bone where it puts it on character.glb at the same moment (turn and
##   place);
## - in the idle the soles stand on the floor (as today's character's); in the idle, the crouch and
##   the prone the head's hit zone (Fighter.HEAD_RADIUS, HEAD_LIFT above the head bone) reaches
##   from the chin to the crown (HeadShare.BODY_TIP_SHARE of the points aside at each end) and is
##   not much wider than the head (tests/head_share_check.gd's one fit rule: fits_ends, fits_width);
## - our paint is on the maps (tools/character/meshy_paint.py): where Meshy copied a sportswear
##   brand's check onto NIGHT ALPHA's and VOID PHANTOM's shoes (both shoes, both sides) the side
##   panel is light again (PANEL_SPOTS: the middle of each check, as the maps had it), and GOLD
##   STRIKE's mirrored pseudo-letters down its left thigh and the blurred picture on its left chest
##   are the cloth's black (DARK_BOXES). GOLD STRIKE's shoes had the check on their yellow panels, and
##   all four bodies had other things that look like a brand's letters or a logo (on the jackets, a
##   hood, a mask, the cap, the ear cups, the key tag, the straps, a buckle, the socks, the shoes'
##   tongues, heels and soles, the thighs, the hem tabs): the cloth is plain there (PAINTED_SPOTS: a
##   square in the middle of each), NIGHT ALPHA's do not glow either, and what lies hidden behind them
##   (a sock behind a tongue) is as it was (KEPT_SPOTS).
##   Read from the files, without the renderer.

const DIR := "res://assets/character/meshy/"
const OURS := "res://assets/character/character.glb"
const CLIP_GLBS := ["res://assets/character/character.glb", "res://assets/character/anims_extra.glb",
	"res://assets/character/anims_extra2.glb"]
const MAX_TRIANGLES := 20000
const MAX_TEXTURE_PX := 2048
const MIN_CHARACTERS := 4
const ROT_EPS_DEG := 0.05
const POS_EPS_M := 0.0001
## The head zone's fit (tests/head_share_check.gd): FIT_END_M, FIT_SPARE_M and BODY_TIP_SHARE, judged
## by fits_ends and fits_width.
const HeadShare := preload("res://tests/head_share_check.gd")
const SOLE_M := 0.02              # the lowest point of the idle, from the floor (today's: -0.6 cm)
const HEAD_CLIPS := ["idle", "crouch_idle", "prone_idle"]
# Our paint (tools/character/meshy_paint.py), texels of the 2048 maps. PANEL_SPOTS: the deepest texel
# of each check as the maps had it; the square PANEL_R round it must be the panel's light grey
# (meshy_paint.light: value >= PANEL_VALUE, saturation <= PANEL_SAT). DARK_BOXES (x0, y0, x1, y1):
# every texel at most DARK_MAX bright.
const PANEL_SPOTS := {
	"hero_75": [Vector2i(1300, 527), Vector2i(1374, 1771), Vector2i(1280, 1496), Vector2i(1338, 1240)],
	"purple": [Vector2i(1567, 813), Vector2i(1570, 1097), Vector2i(1236, 332), Vector2i(1972, 1742)],
}
const PANEL_R := 3
const PANEL_VALUE := 0.68
const PANEL_SAT := 0.28
const DARK_BOXES := {
	"yellow": [Rect2i(1366, 1370, 81, 111), Rect2i(1771, 7, 91, 57)],
}
const DARK_MAX := 0.3
# PAINTED_SPOTS: for each mark painted over, a place in its middle as the maps had it: x, y, how far its
# square reaches to each side (texels), the colour of the cloth there now, what stood there. Every texel
# of the square is within PAINTED_NEAR of that colour in red, green and blue.
const PAINTED_SPOTS := {
	"yellow": [
		[1564, 1003, 3, "e0ac2b", "the check, left shoe's outer side"],
		[396, 556, 3, "dfb64e", "the check, left shoe's inner side"],
		[1199, 516, 3, "e1b84e", "the check, right shoe's inner side"],
		[1458, 1182, 3, "eab932", "the check, right shoe's outer side"],
		[1018, 156, 3, "2e302c", "the badge on the cap's front"],
		[646, 845, 3, "141919", "the script on the right chest"],
		[729, 1744, 3, "c39327", "the blurred emblem on the left ear cup"],
		[134, 836, 3, "c69729", "the blurred emblem on the right ear cup"],
		[1062, 396, 3, "11110f", "the blurred picture on the jacket's right front"],
		[208, 853, 3, "1b1c1b", "the small picture on the right thigh"],
		[801, 1954, 3, "161817", "the spot under it"],
		[1046, 1347, 3, "191918", "the rest of the letters on the left thigh"],
		[398, 1918, 3, "191a1a", "the scribble on the back of the left thigh"],
		[895, 1614, 3, "1d1f1e", "the scribble on the back of the right thigh"],
		[963, 787, 3, "171918", "the spot on the jacket's right side"],
		[893, 194, 3, "d6a815", "the letters on the key tag"],
		[605, 108, 3, "edc87c", "the badge on the left tongue"],
		[974, 97, 3, "ebc66e", "the badge on the right tongue"],
		[1997, 640, 3, "272522", "the ring and the dot on the left sock"],
		[2002, 149, 3, "262320", "the small emblem inside the left sock"],
		[739, 385, 3, "252420", "the small emblem inside the right sock"],
		[845, 1974, 3, "1c1e1d", "the ring on the right thigh"],
		[224, 539, 3, "1c1e1e", "the signs on the belt's buckle"],
	],
	"orange": [
		[216, 188, 3, "626269", "the check's strip on the left shoe's outer panel"],
		[629, 228, 3, "656065", "the check's strip on the left shoe's inner panel"],
		[900, 574, 3, "686367", "the check's strip on the right shoe's inner panel"],
		[1775, 1346, 3, "5f616b", "the check's strip on the right shoe's outer panel"],
		[1295, 1084, 3, "040406", "the letters down the right thigh"],
		[1320, 935, 3, "04050d", "the small picture on the right thigh"],
		[1280, 724, 3, "090a10", "the small picture on the left thigh"],
		[516, 1623, 3, "b1b0c2", "the triangle and the stroke on the left chest"],
		[293, 1580, 3, "aaa9bc", "the strokes under the chest pocket"],
		[1474, 984, 3, "be5619", "the badge on the left tongue"],
		[1451, 146, 3, "b14e11", "the badge on the right tongue"],
		[31, 1581, 3, "cc540f", "the letters on the left hem tab"],
		[1908, 179, 3, "cb540f", "the letters on the right hem tab"],
	],
	"purple": [
		[1582, 1058, 3, "c1c4d4", "the rest of the check in the left shoe's inner panel"],
		[1988, 794, 1, "cbced7", "the rest of the check in the right shoe's outer panel"],
		[753, 106, 3, "c8ccd5", "the label on the left tongue"],
		[51, 76, 3, "c5ccd4", "the label on the right tongue"],
		[408, 1675, 3, "6d5dac", "the emblem on the left chest"],
	],
	"hero_75": [
		[523, 488, 3, "151515", "the script on the right chest"],
		[768, 768, 3, "141618", "the small emblem on the hood's back"],
		[435, 741, 3, "131416", "the crown on the left chest"],
		[1136, 1408, 3, "14161b", "the letters down the left sleeve"],
		[676, 950, 3, "131516", "the small badge on the right thigh"],
		[72, 1467, 2, "37444a", "the sign on the right strap"],
		[554, 687, 3, "313b42", "the sign on the left strap's end"],
		[1660, 988, 3, "131419", "the spot beside the right strap's end"],
		[1203, 566, 3, "17181c", "the script on the left ankle"],
		[1427, 1686, 3, "242527", "the script inside the left ankle"],
		[1347, 1546, 3, "1a1a1d", "the script inside the right ankle"],
		[1419, 1295, 3, "1b1c20", "the script on the right ankle"],
		[1873, 1475, 3, "303135", "the crown on the left heel"],
		[1564, 1838, 3, "313236", "the crown on the right heel"],
		[1891, 1527, 3, "171b1e", "the label on the left heel"],
		[1556, 1911, 3, "17181a", "the label on the right heel"],
		[1967, 1988, 3, "e1e3e2", "the badge on the left tongue"],
		[1985, 70, 3, "e1e3e2", "the badge on the right tongue"],
		[1217, 534, 3, "161719", "the rest of the check behind the left shoe's outer panel"],
		[1241, 537, 1, "d3d3d3", "the rest of the check in the left shoe's outer panel"],
		[1411, 1260, 3, "15161a", "the rest of the check behind the right shoe's outer panel"],
		[1290, 1555, 3, "cfcfce", "the rest of the check in the right shoe's inner panel"],
		[678, 669, 3, "9d9ea1", "the emblem under the left sole"],
		[1737, 1715, 3, "9a9ea1", "the emblem under the right sole"],
		[555, 641, 3, "606366", "the letters under the left heel"],
		[1936, 1170, 3, "5e6265", "the letters under the right heel"],
		[856, 261, 3, "141616", "the sign on the mask's front, on his left"],
		[1677, 644, 3, "151618", "the sign on the mask's front, on his right"],
		[444, 544, 3, "151719", "the small signs down the jacket's right front"],
		[1976, 1846, 3, "0c0d0f", "the small emblem inside the right sock"],
		[836, 639, 1, "606264", "the script under the left toe"],
		[1705, 1875, 2, "5f6366", "the script under the right toe"],
	],
}
const PAINTED_NEAR := 0.08
# KEPT_SPOTS (as PAINTED_SPOTS): what lies hidden behind a mark painted over keeps the map's own colour.
const KEPT_SPOTS := {
	"yellow": [
		[1954, 153, 1, "201f1b", "the sock behind the left tongue"],
		[2016, 786, 1, "24201c", "the sock behind the right tongue"],
		[883, 147, 3, "261c00", "the hood behind the left ear cup"],
		[756, 262, 3, "221701", "the hood behind the right ear cup"],
	],
	"orange": [
		[468, 170, 3, "0d0200", "the sock behind the left tongue"],
		[505, 149, 3, "0f0100", "the sock behind the right tongue"],
		[179, 1947, 3, "000000", "the trousers behind the left hem tab"],
		[645, 1737, 3, "010000", "the trousers behind the right hem tab"],
	],
	"hero_75": [
		[1611, 48, 1, "525155", "the back of the left tongue's top"],
		[2025, 1000, 1, "7f8485", "the back of the right tongue's top"],
	],
}
const GLOW_MAX := 0.02            # and of a body's glow map, at the same places

var t: Node
var lib: AnimationLibrary
var ours: Node3D
var ours_sk: Skeleton3D
var ours_ap: AnimationPlayer


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._all()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _all() -> void:
	var man: Variant = JSON.parse_string(FileAccess.get_file_as_string(DIR + "manifest.json")) if FileAccess.file_exists(DIR + "manifest.json") else null
	var chars: Array = (man as Dictionary).get("characters", []) if man is Dictionary else []
	_check(chars.size() >= MIN_CHARACTERS, "the Meshy characters' manifest lists them (%d)" % chars.size())
	if chars.is_empty():
		return
	_clips()
	ours = (load(OURS) as PackedScene).instantiate()
	t.add_child(ours)
	ours_sk = ours.find_children("*", "Skeleton3D", true, false)[0]
	ours_ap = _player(ours)
	for e: Dictionary in chars:
		_character(e)
	ours.free()
	_painted(chars)


## Our paint on the maps (the file's help): the checks gone from the shoes, GOLD STRIKE's letters and
## picture painted over, and what else looked like a brand's. The base colour maps read as files (the
## same JPEGs the fitter wrote).
func _painted(chars: Array) -> void:
	var keys := {}
	var glows := {}
	for e: Dictionary in chars:
		keys[String(e.get("key", ""))] = String((e.get("textures", {}) as Dictionary).get("albedo", ""))
		glows[String(e.get("key", ""))] = String((e.get("glow", {}) as Dictionary).get("file", ""))
	for key: String in PANEL_SPOTS:
		var img := _albedo(key, keys)
		if img == null:
			continue
		for i in (PANEL_SPOTS[key] as Array).size():
			var at: Vector2i = PANEL_SPOTS[key][i]
			var worst := 1.0
			var worst_sat := 0.0
			for dy in range(-PANEL_R, PANEL_R + 1):
				for dx in range(-PANEL_R, PANEL_R + 1):
					var c := img.get_pixel(at.x + dx, at.y + dy)
					var v := maxf(c.r, maxf(c.g, c.b))
					worst = minf(worst, v)
					worst_sat = maxf(worst_sat, (v - minf(c.r, minf(c.g, c.b))) / maxf(v, 0.001))
			_check(worst >= PANEL_VALUE and worst_sat <= PANEL_SAT,
				"%s: no check on the shoe's side panel at %s (the panel's light grey: darkest %.2f, saturation %.2f)" % [key, at, worst, worst_sat])
	for key: String in DARK_BOXES:
		var img := _albedo(key, keys)
		if img == null:
			continue
		for box: Rect2i in DARK_BOXES[key]:
			var brightest := 0.0
			for y in range(box.position.y, box.end.y):
				for x in range(box.position.x, box.end.x):
					var c := img.get_pixel(x, y)
					brightest = maxf(brightest, maxf(c.r, maxf(c.g, c.b)))
			_check(brightest <= DARK_MAX, "%s: the patch at %s is the cloth's black (brightest %.2f)" % [key, box, brightest])
	_check(PAINTED_SPOTS.size() == chars.size(), "every body's marks are listed (%d of %d)" % [PAINTED_SPOTS.size(), chars.size()])
	for key: String in PAINTED_SPOTS:
		var img := _albedo(key, keys)
		if img == null:
			continue
		var glow: Image = null
		if String(glows.get(key, "")) != "":
			glow = Image.new()
			_check(glow.load_png_from_buffer(FileAccess.get_file_as_bytes(DIR + String(glows[key]))) == OK, "%s: its glow map reads" % key)
			if glow.is_empty():
				continue
		for spot: Array in PAINTED_SPOTS[key]:
			var off := _off(img, spot)
			var lit := 0.0
			for dy in range(-spot[2], spot[2] + 1):
				for dx in range(-spot[2], spot[2] + 1):
					if glow != null:
						var g := glow.get_pixel((spot[0] + dx) * glow.get_width() / img.get_width(), (spot[1] + dy) * glow.get_height() / img.get_height())
						lit = maxf(lit, maxf(g.r, maxf(g.g, g.b)))
			_check(off <= PAINTED_NEAR, "%s: plain cloth at (%d, %d), once %s (up to %.2f from the cloth's colour)" % [key, spot[0], spot[1], spot[4], off])
			_check(lit <= GLOW_MAX, "%s: no glow at (%d, %d), once %s (%.2f)" % [key, spot[0], spot[1], spot[4], lit])
		for spot: Array in KEPT_SPOTS.get(key, []):
			var off := _off(img, spot)
			_check(off <= PAINTED_NEAR, "%s: %s at (%d, %d) is as it was (up to %.2f from its colour)" % [key, spot[4], spot[0], spot[1], off])


## The farthest any texel of a spot's square (PAINTED_SPOTS, KEPT_SPOTS) is from its colour, in red, green and blue.
func _off(img: Image, spot: Array) -> float:
	var want := Color.html(spot[3])
	var off := 0.0
	for dy in range(-spot[2], spot[2] + 1):
		for dx in range(-spot[2], spot[2] + 1):
			var c := img.get_pixel(spot[0] + dx, spot[1] + dy)
			off = maxf(off, maxf(absf(c.r - want.r), maxf(absf(c.g - want.g), absf(c.b - want.b))))
	return off


func _albedo(key: String, files: Dictionary) -> Image:
	var file: String = files.get(key, "")
	var img := Image.new()
	var err := img.load_jpg_from_buffer(FileAccess.get_file_as_bytes(DIR + file)) if file != "" else ERR_FILE_NOT_FOUND
	_check(err == OK and img.get_width() == 2048 and img.get_height() == 2048, "%s: its base colour map reads (2048 x 2048)" % key)
	if err != OK or img.get_width() != 2048 or img.get_height() != 2048:
		return null
	img.convert(Image.FORMAT_RGB8)
	return img


## Every clip once, by name (character.glb's first, as CharacterModel merges them).
func _clips() -> void:
	lib = AnimationLibrary.new()
	for path: String in CLIP_GLBS:
		var inst := (load(path) as PackedScene).instantiate()
		for ap: AnimationPlayer in inst.find_children("*", "AnimationPlayer", true, false):
			for a_name in ap.get_animation_list():
				if not lib.has_animation(a_name):
					lib.add_animation(a_name, ap.get_animation(a_name))
		inst.free()


func _player(inst: Node) -> AnimationPlayer:
	var ap := AnimationPlayer.new()
	inst.add_child(ap)
	ap.add_animation_library("", lib)
	return ap


func _character(e: Dictionary) -> void:
	var key := String(e.get("key", ""))
	var path := DIR + String(e.get("file", ""))
	var ps: PackedScene = load(path) if ResourceLoader.exists(path) else null
	_check(ps != null, "%s: %s loads" % [key, path])
	if ps == null:
		return
	var inst: Node3D = ps.instantiate()
	t.add_child(inst)
	var sks := inst.find_children("*", "Skeleton3D", true, false)
	var mis := inst.find_children("*", "MeshInstance3D", true, false)
	_check(sks.size() == 1 and mis.size() == 1, "%s: one skeleton, one mesh" % key)
	if sks.size() != 1 or mis.size() != 1:
		inst.free()
		return
	var sk: Skeleton3D = sks[0]
	var mi: MeshInstance3D = mis[0]
	_mesh(key, mi, e)
	if _bones(key, sk):
		var ap := _player(inst)
		_check(not e.has("motion_scale"), "%s: no motion_scale of its own (the pelvis moves as ours)" % key)
		_tracks(key, inst, sk)
		_clips_play(key, sk, ap)
		_body(key, sk, mi, ap)
	inst.free()


func _mesh(key: String, mi: MeshInstance3D, e: Dictionary) -> void:
	var mesh := mi.mesh as ArrayMesh
	_check(mesh != null and mesh.get_surface_count() == 1 and mi.skin != null, "%s: one skinned surface" % key)
	if mesh == null or mesh.get_surface_count() != 1:
		return
	var tris := mesh.surface_get_array_index_len(0) / 3
	_check(tris > 5000 and tris <= MAX_TRIANGLES, "%s: %d triangles, at most %d" % [key, tris, MAX_TRIANGLES])
	_check(tris == int(e.get("triangles", -1)), "%s: the manifest's triangle count is the mesh's" % key)
	var mat := mi.get_active_material(0) as StandardMaterial3D
	_check(mat != null and mat.albedo_texture != null, "%s: one material with its base colour map" % key)
	if mat == null:
		return
	var two_sided := bool(e.get("double_sided", false))
	_check((mat.cull_mode == BaseMaterial3D.CULL_DISABLED) == two_sided,
		"%s: %s, as the manifest says" % [key, "double-sided (open sheets)" if two_sided else "back faces culled (a closed body)"])
	var files := {}           # (the packed map is both the roughness and the metallic texture)
	for tex: Texture2D in [mat.albedo_texture, mat.normal_texture, mat.roughness_texture, mat.metallic_texture]:
		if tex == null or files.has(tex.resource_path):
			continue
		files[tex.resource_path] = true
		var src := tex.resource_path
		_check(src.begins_with(DIR) and FileAccess.file_exists(src), "%s: its map %s is a file beside it" % [key, src.get_file()])
		_check(tex.get_width() <= MAX_TEXTURE_PX and tex.get_height() <= MAX_TEXTURE_PX, "%s: %s at most %d px" % [key, src.get_file(), MAX_TEXTURE_PX])
		var cfg := ConfigFile.new()
		var ok := cfg.load(src + ".import") == OK
		_check(ok and int(cfg.get_value("params", "compress/mode", 0)) == 2 and bool(cfg.get_value("params", "mipmaps/generate", false)),
			"%s: %s imported VRAM-compressed with mipmaps" % [key, src.get_file()])
		if src.ends_with("_normal.png"):
			_check(ok and int(cfg.get_value("params", "compress/normal_map", 0)) == 1, "%s: the normal map imported as one" % key)
	_check(files.size() == (e.get("textures", {}) as Dictionary).size(), "%s: the material uses every map the manifest names (%d)" % [key, files.size()])


## Our bones, by name, with our parents, rest rotations and offsets.
func _bones(key: String, sk: Skeleton3D) -> bool:
	var same := sk.get_bone_count() == ours_sk.get_bone_count()
	var worst := 0.0
	var off := 0.0
	var off_at := ""
	for i in ours_sk.get_bone_count():
		var j := sk.find_bone(ours_sk.get_bone_name(i))
		if j < 0:
			same = false
			continue
		var p := ours_sk.get_bone_parent(i)
		var q := sk.get_bone_parent(j)
		if (ours_sk.get_bone_name(p) if p >= 0 else "") != (sk.get_bone_name(q) if q >= 0 else ""):
			same = false
		var ra := ours_sk.get_bone_rest(i).basis.get_rotation_quaternion()
		var rb := sk.get_bone_rest(j).basis.get_rotation_quaternion()
		worst = maxf(worst, _angle_deg(ra, rb))
		var d := ours_sk.get_bone_rest(i).origin.distance_to(sk.get_bone_rest(j).origin)
		if d > off:
			off = d
			off_at = ours_sk.get_bone_name(i)
	_check(same, "%s: our %d bones, names and parents" % [key, ours_sk.get_bone_count()])
	_check(worst < ROT_EPS_DEG, "%s: our bones' rest rotations (worst %.3f deg off)" % [key, worst])
	_check(off < POS_EPS_M, "%s: our bones' rest offsets, the skeleton's lengths ours (worst %.5f m off, %s)" % [key, off, off_at])
	return same


func _tracks(key: String, inst: Node, sk: Skeleton3D) -> void:
	var lost := 0
	for a_name in lib.get_animation_list():
		var a := lib.get_animation(a_name)
		for i in a.get_track_count():
			var p := String(a.track_get_path(i))
			var node := inst.get_node_or_null(NodePath(p.get_slice(":", 0)))
			if node != sk or sk.find_bone(p.get_slice(":", 1)) < 0:
				lost += 1
	_check(lost == 0, "%s: every track of the %d clips finds its bone (%d do not)" % [key, lib.get_animation_list().size(), lost])


## The angle between two rotations in degrees, exact near zero (Quaternion.angle_to, an acos of the
## dot product, cannot tell rotations under about 0.04 degrees apart in single precision).
static func _angle_deg(a: Quaternion, b: Quaternion) -> float:
	var d := a.inverse() * b
	return rad_to_deg(2.0 * asin(minf(1.0, Vector3(d.x, d.y, d.z).length())))


func _pose(ap: AnimationPlayer, clip: String, at: float) -> void:
	ap.play(clip)
	ap.seek(at, true)


## Each clip at five moments: every bone turned and placed as on character.glb.
func _clips_play(key: String, sk: Skeleton3D, ap: AnimationPlayer) -> void:
	var worst := 0.0
	var worst_at := ""
	var far := 0.0
	var far_at := ""
	var map := PackedInt32Array()
	for i in ours_sk.get_bone_count():
		map.append(sk.find_bone(ours_sk.get_bone_name(i)))
	var hand := ours_sk.find_bone("hand_r")
	var hand_rest := ours_sk.get_bone_global_rest(hand).origin
	var moved := 0.0          # (the comparisons mean something only if the clips really pose the skeletons)
	for a_name in lib.get_animation_list():
		var length := lib.get_animation(a_name).length
		for f in [0.0, 0.25, 0.5, 0.75, 1.0]:
			_pose(ours_ap, a_name, length * f)
			_pose(ap, a_name, length * f)
			moved = maxf(moved, ours_sk.get_bone_global_pose(hand).origin.distance_to(hand_rest))
			for i in ours_sk.get_bone_count():
				var qa := ours_sk.get_bone_global_pose(i).basis.get_rotation_quaternion()
				var qb := sk.get_bone_global_pose(map[i]).basis.get_rotation_quaternion()
				var d := _angle_deg(qa, qb)
				if d > worst:
					worst = d
					worst_at = "%s %s@%.2f" % [ours_sk.get_bone_name(i), a_name, length * f]
				var m := ours_sk.get_bone_global_pose(i).origin.distance_to(sk.get_bone_global_pose(map[i]).origin)
				if m > far:
					far = m
					far_at = "%s %s@%.2f" % [ours_sk.get_bone_name(i), a_name, length * f]
	_check(moved > 0.5, "%s: the clips pose the skeletons (today's right hand moves up to %.2f m from its rest)" % [key, moved])
	_check(worst < ROT_EPS_DEG, "%s: every clip turns every bone as on today's character (worst %.3f deg, %s)" % [key, worst, worst_at])
	_check(far < POS_EPS_M * 10.0, "%s: every clip puts every bone where it puts today's (worst %.5f m, %s)" % [key, far, far_at])


func _body(key: String, sk: Skeleton3D, mi: MeshInstance3D, ap: AnimationPlayer) -> void:
	var arrays := mi.mesh.surface_get_arrays(0)
	var head := sk.find_bone("head")
	for clip: String in HEAD_CLIPS:
		if not lib.has_animation(clip):
			_check(false, "clip %s exists" % clip)
			continue
		_pose(ap, clip, lib.get_animation(clip).length * 0.5)
		var pts := _skinned(sk, mi, arrays)
		if clip == "idle":
			var floor_y := INF
			for p: Vector3 in pts[0]:
				floor_y = minf(floor_y, p.y)
			_check(absf(floor_y) <= SOLE_M, "%s: the soles on the floor in the idle (lowest point %+.3f m)" % [key, floor_y])
		var hx := sk.get_bone_global_pose(head)
		var up := hx.basis.y.normalized()
		var side := hx.basis.x.normalized()
		var c := hx.origin + up * Fighter.HEAD_LIFT
		var r := Fighter.HEAD_RADIUS
		var heights := PackedFloat32Array()
		var half := 0.0
		for p: Vector3 in pts[1]:
			var d := p - c
			heights.append(d.dot(up))
			half = maxf(half, absf(d.dot(side)))
		_check(heights.size() > HeadShare.FIT_MIN_VERTICES, "%s: a head on the head bone (%d points, want over %d)"
			% [key, heights.size(), HeadShare.FIT_MIN_VERTICES])
		if heights.size() <= HeadShare.FIT_MIN_VERTICES:
			continue
		heights.sort()
		var cut := int(heights.size() * HeadShare.BODY_TIP_SHARE)
		var lo := heights[cut]
		var hi := heights[heights.size() - 1 - cut]
		_check(HeadShare.fits_ends(r, lo, hi),
			"%s %s: the head zone reaches from the chin to the crown (its ends %+.3f and %+.3f m off)" % [key, clip, -r - lo, r - hi])
		_check(HeadShare.fits_width(r, half), "%s %s: the head zone at most %.2f m wider than the head on a side (%.3f)" % [key, clip, HeadShare.FIT_SPARE_M, r - half])


## The posed mesh (skeleton space): [every vertex, the vertices whose strongest bone is the head].
func _skinned(sk: Skeleton3D, mi: MeshInstance3D, arrays: Array) -> Array:
	var verts: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var bones: PackedInt32Array = arrays[Mesh.ARRAY_BONES]
	var weights: PackedFloat32Array = arrays[Mesh.ARRAY_WEIGHTS]
	var per := bones.size() / maxi(verts.size(), 1)
	var head := sk.find_bone("head")
	var xf: Array[Transform3D] = []
	var bone_of := PackedInt32Array()
	for b in mi.skin.get_bind_count():
		var bone := mi.skin.get_bind_bone(b)
		if bone < 0:
			bone = sk.find_bone(mi.skin.get_bind_name(b))
		bone_of.append(bone)
		xf.append(sk.get_bone_global_pose(bone) * mi.skin.get_bind_pose(b))
	var all := PackedVector3Array()
	var on_head := PackedVector3Array()
	for v in verts.size():
		var p := Vector3.ZERO
		var ws := 0.0
		var best := -1
		var bw := 0.0
		for k in per:
			var w := weights[v * per + k]
			if w <= 0.0:
				continue
			var bi := bones[v * per + k]
			p += (xf[bi] * verts[v]) * w
			ws += w
			if w > bw:
				bw = w
				best = bone_of[bi]
		p /= maxf(ws, 1e-6)
		all.append(p)
		if best == head:
			on_head.append(p)
	return [all, on_head]
