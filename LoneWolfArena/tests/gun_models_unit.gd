extends RefCounted
## Unit tests of the guns' own models and icons (run from tests/run_tests.gd, which counts the checks):
## - every gun a fighter can hold (the pick grid's and the sidearm) has its own model,
##   assets/props/weapon_<id>.glb, and its own icon, assets/ui/icons/weapon_<id>.png: no two guns
##   share either and no gun is told apart by a tint any more;
## - each model is one mesh with one material (one draw call and one shadow), within its class's
##   triangle budget (tools/props/manifest.py: rifles, shotguns and snipers 3000, SMGs 2000,
##   handguns 1200), its palette embedded (no texture files next to the models);
## - each model's Muzzle is ahead of the grip (the origin, the right hand) and on the barrel's
##   line, and its LeftHand (where the support palm goes, GunHoldIK) is within an arm's reach:
##   on the long guns ahead of the grip under the barrel, on a handgun round the firing hand;
## - each icon is a white silhouette on a clear canvas of the old size (512x192, the pistols
##   320x192), the gun filling its width or its height; the two handguns at one scale, so the
##   compact WREN 9 is drawn smaller than the BRUTE .50 and their outlines overlap at most
##   HANDGUN_OVERLAP (filled alike they read as one gun).

## Triangle budgets per class (tools/props/manifest.py BUDGET).
const BUDGET := {"AR": 3000, "DMR": 3000, "SNIPER": 3000, "SG": 3000, "SMG": 2000, "PISTOL": 1200}
## The handguns: the narrow icon canvas and the support hand round the firing hand.
const HANDGUNS := ["pistol", "sidearm"]
## The most the two handgun icons' outlines may overlap (intersection over union of their pixels).
const HANDGUN_OVERLAP := 0.6

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._own_files()
	me._models()
	me._icons()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _own_files() -> void:
	var models := {}
	var icons := {}
	for id: String in Weapons.gun_ids():
		var d: Dictionary = Weapons.DEFS[id]
		var model := String(d.get("model", ""))
		var icon := String(d.get("icon", ""))
		_check(model == "weapon_" + id, "%s: its own model weapon_%s (is %s)" % [id, id, model])
		_check(icon == "weapon_" + id, "%s: its own icon weapon_%s (is %s)" % [id, id, icon])
		_check(ResourceLoader.exists("res://assets/props/%s.glb" % model), "%s: the model file is there" % id)
		_check(ResourceLoader.exists("res://assets/ui/icons/%s.png" % icon), "%s: the icon file is there" % id)
		_check(not models.has(model) and not icons.has(icon), "%s: no other gun shares its model or icon" % id)
		_check(not d.has("tint"), "%s: no tint (its own finish is in its model)" % id)
		models[model] = id
		icons[icon] = id
	_check(Weapons.models().size() == Weapons.gun_ids().size() and Weapons.icons().size() == Weapons.gun_ids().size(),
		"Weapons.models() / icons(): one per gun (the boot and the HUD load them all)")
	_check(not ResourceLoader.exists("res://assets/ui/icons/weapon_sg_lever.png"), "the lever gun's stand-in icon is gone")


func _models() -> void:
	for id: String in Weapons.gun_ids():
		var d: Dictionary = Weapons.DEFS[id]
		var path := "res://assets/props/%s.glb" % String(d.model)
		if not ResourceLoader.exists(path):
			continue
		var scene := (load(path) as PackedScene).instantiate() as Node3D
		var meshes := scene.find_children("*", "MeshInstance3D", true, false)
		var tris := 0
		var surfaces := 0
		var textured := true
		for mi: MeshInstance3D in meshes:
			if mi.mesh == null:
				continue
			tris += mi.mesh.get_faces().size() / 3
			surfaces += mi.mesh.get_surface_count()
			for s in mi.mesh.get_surface_count():
				var mat := mi.mesh.surface_get_material(s) as BaseMaterial3D
				textured = textured and mat != null and mat.albedo_texture != null
		var budget: int = BUDGET.get(String(d["class"]), 0)
		_check(meshes.size() == 1 and surfaces == 1, "%s: one mesh, one material (%d meshes, %d surfaces)" % [id, meshes.size(), surfaces])
		_check(tris > 200 and tris <= budget, "%s: %d triangles within the %s budget of %d" % [id, tris, d["class"], budget])
		_check(textured, "%s: its palette is embedded in the model" % id)
		var muzzle := CharacterModel.gun_marker(scene, "Muzzle")
		var palm := CharacterModel.gun_marker(scene, "LeftHand")
		_check(muzzle.is_finite() and muzzle.z < -0.12 and absf(muzzle.x) < 0.005 and muzzle.y > 0.05 and muzzle.y < 0.11,
			"%s: the Muzzle ahead of the grip on the barrel's line (%s)" % [id, muzzle])
		if id in HANDGUNS:
			_check(palm.is_finite() and palm.length() < 0.05, "%s: the support palm round the firing hand (%s)" % [id, palm])
		else:
			_check(palm.is_finite() and palm.z < -0.14 and palm.z > -0.31 and palm.x < 0.0 and palm.y < 0.06,
				"%s: the support palm under the gun, ahead of the grip within reach (%s)" % [id, palm])
		scene.free()
	var stray := 0
	for f in ResourceLoader.list_directory("res://assets/props/"):
		if f.begins_with("weapon_") and f.get_extension() in ["png", "jpg", "jpeg", "webp"]:
			stray += 1
	_check(stray == 0, "no texture files extracted next to the gun models (%d)" % stray)


func _icons() -> void:
	var handguns := {}
	for id: String in Weapons.gun_ids():
		var path := "res://assets/ui/icons/%s.png" % String(Weapons.DEFS[id].icon)
		if not ResourceLoader.exists(path):
			continue
		var img := (load(path) as Texture2D).get_image()
		var want := Vector2i(320, 192) if id in HANDGUNS else Vector2i(512, 192)
		_check(img.get_size() == want, "%s: the icon is %dx%d (is %s)" % [id, want.x, want.y, img.get_size()])
		if img.is_compressed():
			img.decompress()
		var used := img.get_used_rect()
		var white := true
		for k in 9:
			var c := img.get_pixel(used.position.x + used.size.x * (k + 1) / 10, used.get_center().y)
			if c.a > 0.5:
				white = white and c.r > 0.9 and c.g > 0.9 and c.b > 0.9
		_check(white, "%s: a white silhouette" % id)
		if id == Weapons.SIDEARM:
			# (changed on purpose in 1.14.0, review: filled to its canvas the compact WREN 9 had the
			# BRUTE .50's outline; at the BRUTE .50's scale it is smaller, checked below)
			_check(img.get_pixel(0, 0).a < 0.05 and used.size.x >= want.x * 0.5 and used.size.y >= want.y * 0.6,
				"%s: on a clear canvas, at the BRUTE .50's scale (%s)" % [id, str(used.size)])
		else:
			_check(img.get_pixel(0, 0).a < 0.05 and (used.size.x >= want.x * 0.8 or used.size.y >= want.y * 0.8),
				"%s: on a clear canvas, filling its width or height" % id)
		if id in HANDGUNS:
			handguns[id] = img
	if handguns.size() == 2:
		var big: Image = handguns.pistol
		var small: Image = handguns[Weapons.SIDEARM]
		var both := 0
		var either := 0
		for y in big.get_height():
			for x in big.get_width():
				var a := big.get_pixel(x, y).a > 0.5
				var b := small.get_pixel(x, y).a > 0.5
				both += int(a and b)
				either += int(a or b)
		var overlap := float(both) / maxf(float(either), 1.0)
		_check(overlap <= HANDGUN_OVERLAP and small.get_used_rect().size.x < big.get_used_rect().size.x
			and small.get_used_rect().size.y < big.get_used_rect().size.y,
			"the WREN 9's icon is the smaller handgun and told apart from the BRUTE .50's (outlines overlap %.0f %%, at most %.0f %%)"
			% [overlap * 100.0, HANDGUN_OVERLAP * 100.0])
