extends RefCounted
## Unit tests of the legendary outfit NIGHT ALPHA (CharacterModel.LEGENDARY_ID), run from
## tests/run_tests.gd:
## - its entry: id, name, rarity, line, the aura flag; the manifest's bundle (meshes in the
##   character, body parts it hides, skins whose textures exist);
## - wearing it: its meshes shown, the hidden parts hidden, its own textures and glow on the
##   shared meshes; another outfit gets those meshes' own materials back; an id this game does
##   not know wears ROOKIE (never the bare body) on the model, in a saved profile and in a card
##   received from another phone;
## - the glow: on from MEDIUM, off on LOW (set_glow), and the enemy outline on the skins (stencil
##   everywhere, the hull on the opaque ones);
## - the wardrobe's colour for it.

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._entry()
	me._wearing()
	me._unknown_ids()
	me._glow_and_outline()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _entry() -> void:
	var id := CharacterModel.LEGENDARY_ID
	var info := CharacterModel.bundle_info(id)
	_check(String(info.id) == id and String(info.name) == "NIGHT ALPHA" and String(info.rarity) == "legendary",
		"NIGHT ALPHA is listed, legendary")
	_check(String(info.desc).length() > 10 and bool(info.get("aura", false)), "it has its line and the lobby aura")
	var ids := {}
	for b: Dictionary in CharacterModel.BUNDLE_INFO:
		ids[String(b.id)] = true
		_check(bool(b.get("aura", false)) == (String(b.id) == id), "only the legendary outfit has the aura (%s)" % b.id)
	_check(ids.size() == CharacterModel.BUNDLE_INFO.size(), "outfit ids are unique")
	var def := CharacterModel.bundle_def(id)
	_check(not def.is_empty(), "the manifest has the outfit")
	var skins: Dictionary = def.get("skins", {})
	_check(skins.size() == (def.get("meshes", []) as Array).size(), "every mesh it wears has its own skin")
	var files_ok := true
	for n: String in skins:
		var s: Dictionary = skins[n]
		for k in ["albedo", "glow"]:
			files_ok = files_ok and ResourceLoader.exists(CharacterModel.SKIN_DIR + String(s.get(k, "")))
	_check(files_ok, "its skins' textures exist")
	_check(LobbyWardrobe.OUTFIT_COLORS.has(id), "the wardrobe has its colour")
	_check(Game.avatar_ids().has(id), "its portrait is a profile picture too")


func _wearing() -> void:
	var id := CharacterModel.LEGENDARY_ID
	var def := CharacterModel.bundle_def(id)
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup(id, false)
	_check(m.bundle == id, "the model wears it")
	var shown_ok := true
	for n: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[n]
		if n.begins_with("Outfit_"):
			shown_ok = shown_ok and mi.visible == (n in def.meshes)
		elif n in def.hide:
			shown_ok = shown_ok and not mi.visible
	_check(shown_ok, "its meshes shown, every other outfit's hidden, the covered body parts hidden")
	var jacket: MeshInstance3D = m.meshes.get("Outfit_neon_Jacket")
	var gloves: MeshInstance3D = m.meshes.get("Outfit_shadow_Gloves")
	_check(jacket != null and gloves != null, "it wears the jacket and the gloves")
	if jacket == null or gloves == null:
		m.free()
		return
	var jm := jacket.get_surface_override_material(0) as StandardMaterial3D
	_check(jm != null and jm.albedo_texture != null and jm.albedo_texture.resource_path.ends_with("character_wolf_Jacket.jpg"),
		"the jacket wears the outfit's own texture")
	_check(jm != null and jm.emission_texture != null and jm.emission_operator == BaseMaterial3D.EMISSION_OP_MULTIPLY,
		"the jacket's neon glows (an emission mask)")
	_check(jm != null and jm.rim_enabled, "the skin keeps the character's rim light")
	var gm := gloves.get_surface_override_material(0) as StandardMaterial3D
	_check(gm != null and gm.transparency == BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR, "the gloves are fingerless (alpha cut)")
	# NEON STRIKER wears the same jacket: its own texture comes back, without the glow
	m.apply_bundle("neon")
	var nm := jacket.get_surface_override_material(0) as StandardMaterial3D
	_check(jacket.visible and nm != jm and nm.albedo_texture != null
		and nm.albedo_texture.resource_path.ends_with("character_neon_Jacket.jpg") and not nm.emission_enabled,
		"NEON STRIKER gets its own jacket back")
	m.apply_bundle(id)
	_check(jacket.get_surface_override_material(0) == jm, "wearing it again reuses its materials (no new ones)")
	m.apply_bundle("shadow")
	_check((gloves.get_surface_override_material(0) as BaseMaterial3D).transparency == BaseMaterial3D.TRANSPARENCY_DISABLED,
		"SHADOW OPS gets its whole gloves back")
	m.free()


func _unknown_ids() -> void:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("wolf_v9_from_the_future", false)
	var any_outfit := false
	for n: String in m.meshes:
		any_outfit = any_outfit or (n.begins_with("Outfit_default_") and (m.meshes[n] as MeshInstance3D).visible)
	_check(m.bundle == "default" and any_outfit, "an unknown outfit id wears ROOKIE (never the bare body)")
	m.free()
	_check(String(CharacterModel.bundle_info("").id) == "default", "an empty id reads as ROOKIE")
	# a saved profile with an unknown outfit, and with this one
	var saved: Dictionary = Game.profile.duplicate(true)
	Game.profile.bundle = "no_such_outfit"
	Game._sanitize_profile()
	_check(String(Game.profile.bundle) == "default", "a saved unknown outfit becomes ROOKIE")
	Game.profile.bundle = CharacterModel.LEGENDARY_ID
	Game._sanitize_profile()
	_check(String(Game.profile.bundle) == CharacterModel.LEGENDARY_ID, "a saved NIGHT ALPHA stays on")
	Game.profile = saved


func _glow_and_outline() -> void:
	var id := CharacterModel.LEGENDARY_ID
	var saved: Dictionary = Game.settings.duplicate(true)
	Game.settings.graphics = 0
	_check(not CharacterModel.glow_wanted(), "no outfit glow on LOW")
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup(id, false)
	var jm := (m.meshes["Outfit_neon_Jacket"] as MeshInstance3D).get_surface_override_material(0) as StandardMaterial3D
	_check(not jm.emission_enabled, "a model made on LOW does not glow")
	m.set_glow(true)
	_check(jm.emission_enabled, "set_glow(true) lights the neon")
	Game.settings.graphics = 2
	_check(CharacterModel.glow_wanted(), "the glow from MEDIUM up")
	m.set_glow(false)
	_check(not jm.emission_enabled, "set_glow(false) turns it off")
	m.set_glow(true)
	m.set_outline(true)
	var ok := true
	for n: String in CharacterModel.bundle_def(id).meshes:
		var mi: MeshInstance3D = m.meshes[n]
		for i in mi.mesh.get_surface_count():
			var bm := mi.get_surface_override_material(i) as BaseMaterial3D
			ok = ok and bm.stencil_mode == BaseMaterial3D.STENCIL_MODE_CUSTOM
			var want := bm.transparency == BaseMaterial3D.TRANSPARENCY_DISABLED
			ok = ok and (bm.next_pass == CharacterModel.outline_material()) == want
	_check(ok, "an enemy in NIGHT ALPHA is outlined like any other (stencil, the hull on opaque skins)")
	# the outline carries over when the outfit changes while outlined
	m.apply_bundle("neon")
	var nm := (m.meshes["Outfit_neon_Jacket"] as MeshInstance3D).get_surface_override_material(0) as BaseMaterial3D
	_check(nm.stencil_mode == BaseMaterial3D.STENCIL_MODE_CUSTOM and nm.next_pass == CharacterModel.outline_material(),
		"the outline stays on an outfit put on while outlined")
	m.free()
	Game.settings = saved
