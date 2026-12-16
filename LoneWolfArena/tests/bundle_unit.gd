extends RefCounted
## Unit tests of the legendary outfit NIGHT ALPHA (CharacterModel.LEGENDARY_ID), run from
## tests/run_tests.gd, as its pieces in character.glb (worn with bodies off, BundleBody.enabled:
## since 1.14 it wears a body of its own, tests/bundle_body_unit.gd):
## - its entry: id, name, rarity, line, the aura flag; the manifest's bundle (meshes in the
##   character, body parts it hides, skins whose textures exist);
## - wearing it: its meshes shown, the hidden parts hidden, its own textures and glow on its own
##   pieces (jacket, hood, joggers, high-tops) and on the meshes it shares (the NEON STRIKER mask,
##   the SHADOW OPS gloves); another outfit gets those shared meshes' own materials back; an id this
##   game does not know wears ROOKIE (never the bare body) on the model, in a saved profile and in a
##   card received from another phone;
## - the glow: on from MEDIUM, off on LOW (set_glow), and the enemy outline on the skins (stencil
##   everywhere, the hull on the opaque ones);
## - the boot's shader warm-up (ShaderWarmup) on LOW and MEDIUM: the outfit's skins warmed at that
##   level's glow, none of its textures kept loaded for the session;
## - the wardrobe's colour and portrait;
## - the lobby (Lobby.wear): the aura on the hero only with this outfit (two quads and a few embers,
##   no script per frame), the podium's edge and light pool in its blue, the stage's amber back with
##   another outfit; on LOW the aura stands still and the embers are off; in the group's line-up
##   its wolf draws in beside the hero (LobbyAura.set_lineup), clear of the member on his right;
## - the line-up's members beside it (Lobby._share_looks): each wears his own outfit's look on the
##   meshes NIGHT ALPHA shares with other outfits (a NEON STRIKER's mask, a SHADOW OPS' gloves are
##   never the hero's skins; a NIGHT ALPHA member keeps his skins beside another hero), the rest is
##   shared with the hero;
## - the aura's art (tools/media/make_aura.py: a translucent wolf facing right, its eye white-hot,
##   its jaw open, clear of the quad's edges; the flames rising to the hero's shoulders) and its
##   import (lossless, kept out of VRAM compression).

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	BundleBody.enabled = false
	me._entry()
	me._wearing()
	me._unknown_ids()
	me._glow_and_outline()
	me._warmup()
	me._lobby_stage()
	me._lineup_looks()
	me._wolf_art()
	me._flames_art()
	BundleBody.enabled = true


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
	_check(UI.texture("bundle_%s.png" % id) != null, "the wardrobe has its portrait")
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
	var jacket: MeshInstance3D = m.meshes.get("Outfit_wolf_Jacket")
	var mask: MeshInstance3D = m.meshes.get("Outfit_neon_Mask")
	var gloves: MeshInstance3D = m.meshes.get("Outfit_shadow_Gloves")
	_check(jacket != null and mask != null and gloves != null, "it wears its jacket, the mask and the gloves")
	if jacket == null or mask == null or gloves == null:
		m.free()
		return
	var jm := jacket.get_surface_override_material(0) as StandardMaterial3D
	_check(jm != null and jm.albedo_texture != null and jm.albedo_texture.resource_path.ends_with("character_wolf_Jacket.jpg"),
		"the jacket wears the outfit's own texture")
	_check(jm != null and jm.emission_texture != null and jm.emission_operator == BaseMaterial3D.EMISSION_OP_MULTIPLY,
		"the jacket's neon glows (an emission mask)")
	_check(jm != null and jm.rim_enabled, "the skin keeps the character's rim light")
	var own_ok := true
	for n: String in ["Outfit_wolf_Hood", "Outfit_wolf_Joggers", "Outfit_wolf_Shoes"]:
		var mi: MeshInstance3D = m.meshes.get(n)
		var sm: StandardMaterial3D = null
		if mi:
			sm = mi.get_surface_override_material(0) as StandardMaterial3D
		own_ok = own_ok and (mi != null and mi.visible and sm != null and sm.albedo_texture != null
			and sm.albedo_texture.resource_path.ends_with("character_wolf_%s.jpg" % n.get_slice("_", 2))
			and sm.emission_texture != null)
	_check(own_ok, "the hood, the joggers and the high-tops wear their own textures and glow")
	var mm := mask.get_surface_override_material(0) as StandardMaterial3D
	_check(mm != null and mm.albedo_texture != null and mm.albedo_texture.resource_path.ends_with("character_wolf_Mask.jpg"),
		"the shared mask wears the outfit's own texture")
	var gm := gloves.get_surface_override_material(0) as StandardMaterial3D
	_check(gm != null and gm.transparency == BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR, "the gloves are fingerless (alpha cut)")
	# NEON STRIKER wears the same mask: its own texture comes back, without the glow; its own jacket
	# goes on, the wolf's comes off
	m.apply_bundle("neon")
	var nm := mask.get_surface_override_material(0) as StandardMaterial3D
	_check(mask.visible and nm != mm and nm.albedo_texture != null
		and nm.albedo_texture.resource_path.ends_with("character_neon_Mask.jpg") and not nm.emission_enabled,
		"NEON STRIKER gets its own mask back")
	_check(not jacket.visible and (m.meshes["Outfit_neon_Jacket"] as MeshInstance3D).visible,
		"NEON STRIKER: its own jacket on, the wolf's off")
	m.apply_bundle(id)
	_check(jacket.get_surface_override_material(0) == jm and mask.get_surface_override_material(0) == mm,
		"wearing it again reuses its materials (no new ones)")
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
	var jm := (m.meshes["Outfit_wolf_Jacket"] as MeshInstance3D).get_surface_override_material(0) as StandardMaterial3D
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


## The boot's shader warm-up (ShaderWarmup: the arena, the player's fighter, an outlined enemy and,
## unless the player wears it, NIGHT ALPHA on a teammate and an enemy), finished at once: on LOW and
## on MEDIUM its skins are kept at that level's glow (unlit on LOW: still shaders of their own, which
## a NIGHT ALPHA enemy would otherwise compile in the match), and no texture of the outfit stays
## referenced (on LOW all twelve, about 16 MB, stayed loaded for the session before 1.14). A player
## who wears it: the same, from his own fighter and the enemy. What it lets go is its own fighters'
## only: a NIGHT ALPHA fighter outside it (the lobby's hero, a match's) keeps all its textures.
func _warmup() -> void:
	var saved_settings: Dictionary = Game.settings.duplicate(true)
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	var saved_kept: Array = ShaderWarmup.kept.duplicate()
	for c: Array in [[0, "default"], [2, "default"], [0, CharacterModel.LEGENDARY_ID]]:
		Game.settings.graphics = c[0]
		Game.profile.bundle = c[1]
		ShaderWarmup.kept.clear()
		var w := ShaderWarmup.new()
		t.add_child(w)
		var other := CharacterModel.new()
		t.add_child(other)
		other.setup(CharacterModel.LEGENDARY_ID, false)
		w.finish()
		_check(_skins_textured(other), "a NIGHT ALPHA fighter outside the warm-up keeps its textures (graphics %d, the player in %s)" % c)
		other.free()
		var textures := {}
		var skins := 0
		var lit_ok := true
		for m: Variant in ShaderWarmup.kept:
			if not m is BaseMaterial3D:
				continue
			var bm := m as BaseMaterial3D
			for tx: Texture2D in [bm.albedo_texture, bm.emission_texture]:
				if tx and tx.resource_path.get_file().begins_with("character_wolf_"):
					textures[tx.resource_path.get_file()] = true
			if bm.emission_operator == BaseMaterial3D.EMISSION_OP_MULTIPLY:    # (only the skins set it)
				skins += 1
				lit_ok = lit_ok and bm.emission_enabled == CharacterModel.glow_wanted()
		var what := "graphics %d, the player in %s" % c
		_check(textures.is_empty(), "the warm-up keeps none of NIGHT ALPHA's textures (%s): %s" % [what, str(textures.keys())])
		_check(skins >= 6 and lit_ok, "the warm-up keeps NIGHT ALPHA's skins at the level's glow (%s: %d)" % [what, skins])
		w.free()
	ShaderWarmup.kept = saved_kept
	Game.settings = saved_settings
	Game.profile = saved_profile


## Whether each of the model's skins (its outfit's, manifest.json) has its texture on every surface,
## and its glow texture where the skin has one.
func _skins_textured(m: CharacterModel) -> bool:
	var skins: Dictionary = CharacterModel.bundle_def(m.bundle).get("skins", {})
	var ok := not skins.is_empty()
	for n: String in skins:
		var mi := m.meshes.get(n) as MeshInstance3D
		ok = ok and mi != null and mi.mesh != null
		for i in (mi.mesh.get_surface_count() if mi and mi.mesh else 0):
			var bm := mi.get_surface_override_material(i) as BaseMaterial3D
			ok = ok and bm != null and bm.albedo_texture != null
			ok = ok and bm != null and (bm.emission_texture != null) == (skins[n] as Dictionary).has("glow")
	return ok


func _lobby_stage() -> void:
	var id := CharacterModel.LEGENDARY_ID
	var saved: Dictionary = Game.settings.duplicate(true)
	Game.settings.graphics = 2
	Game.settings.visual_effects = true
	var lobby := Lobby.new()
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("default", false)
	lobby.model = m
	lobby.podium_edge = MeshInstance3D.new()
	lobby.podium_edge.material_override = StandardMaterial3D.new()
	lobby.podium_pool = MeshInstance3D.new()
	lobby.podium_pool.material_override = StandardMaterial3D.new()
	var edge := lobby.podium_edge.material_override as StandardMaterial3D
	var pool := lobby.podium_pool.material_override as StandardMaterial3D
	lobby.wear("neon")
	_check(lobby.aura == null and edge.albedo_color == Lobby.PODIUM_EDGE, "no aura for an outfit without one: the amber podium")
	lobby.wear(id)
	var aura := lobby.aura
	_check(aura != null and aura.get_parent() == m and aura.visible, "NIGHT ALPHA: its aura on the hero")
	_check(edge.albedo_color == LobbyAura.EDGE_COLOR and pool.albedo_color == LobbyAura.POOL_COLOR,
		"the podium's edge and light pool in its blue")
	if aura:
		var quads := aura.find_children("*", "MeshInstance3D", false, false)
		var embers := aura.find_child("AuraEmbers", false, false) as GPUParticles3D
		_check(quads.size() == 2 and embers != null and embers.amount <= 12, "two quads and a handful of embers")
		_check(not aura.is_processing() and not aura.is_physics_processing(), "no script runs per frame")
		var mat := (quads[0] as MeshInstance3D).material_override as ShaderMaterial
		_check(mat != null and mat.shader.code.contains("blend_add") and mat.shader.code.contains("depth_draw_never")
			and mat.get_shader_parameter("art") != null, "additive, depth-tested, with its art")
		_check(aura.animated() and embers.emitting and float(mat.get_shader_parameter("flow")) == 1.0, "MEDIUM up: it moves, embers rise")
		aura.set_quality(0, true)
		_check(not aura.animated() and not embers.emitting and float(mat.get_shader_parameter("flow")) == 0.0,
			"LOW: a still glow, no embers")
		aura.set_quality(2, false)
		_check(not aura.animated() and not embers.emitting, "VISUAL EFFECTS off: still too")
		aura.set_quality(2, true)
		lobby.wear("royal")
		_check(not aura.visible and not embers.emitting and edge.albedo_color == Lobby.PODIUM_EDGE
			and pool.albedo_color == Lobby.PODIUM_POOL, "another outfit: the aura hidden, the amber back")
		lobby.wear(id)
		_check(lobby.aura == aura and aura.visible and embers.emitting, "worn again: the same aura back (none made twice)")
		# the group's line-up: the wolf drawn in beside the hero, clear of the member on his right
		var wolf := aura.find_child("AuraWolf", false, false) as MeshInstance3D
		var wm := wolf.material_override as ShaderMaterial
		var solo: Array = LobbyAura.LAYERS.AuraWolf
		aura.set_lineup(true)
		var wq := (wolf.mesh as QuadMesh).size
		var off: Vector3 = wm.get_shader_parameter("offset")
		_check(wq.x < (solo[1] as Vector2).x and off.x < (solo[2] as Vector3).x
			and off.x + wq.x * 0.5 < (Lobby.MEMBER_SPOTS[0] as Vector3).x - 0.25,
			"the line-up: a smaller wolf by the hero's shoulder, clear of the member beside him (%s, %s)" % [str(wq), str(off)])
		aura.set_lineup(false)
		_check((wolf.mesh as QuadMesh).size == solo[1] and wm.get_shader_parameter("offset") == solo[2], "alone: the wolf as before")
		lobby.wear("nobody_knows_this_one")
		_check(m.bundle == "default" and not aura.visible, "an unknown outfit: ROOKIE, no aura")
	var imp := FileAccess.get_file_as_string("res://assets/textures/aura_wolf.png.import")
	_check(imp.contains("compress/mode=0") and imp.contains("mipmaps/generate=true"), "the aura's art is lossless with mipmaps")
	lobby.podium_edge.free()
	lobby.podium_pool.free()
	lobby.friends.lan.friends = null    # (the lobby breaks this cycle in _exit_tree; this one was never in the tree)
	lobby.free()
	m.free()
	Game.settings = saved


## The group's line-up: a member takes the hero's materials only where both wear the same look
## (Lobby._share_looks). Beside a NIGHT ALPHA hero a NEON STRIKER keeps his own mask and a SHADOW
## OPS his own gloves (the meshes NIGHT ALPHA wears with its skins); beside a NEON STRIKER hero a
## NIGHT ALPHA member keeps his skins; the head is shared either way.
func _lineup_looks() -> void:
	var id := CharacterModel.LEGENDARY_ID
	var lobby := Lobby.new()
	var hero := CharacterModel.new()
	t.add_child(hero)
	hero.setup(id, false)
	lobby.model = hero
	for pair: Array in [["neon", "Outfit_neon_Mask"], ["shadow", "Outfit_shadow_Gloves"]]:
		var cm := CharacterModel.new()
		t.add_child(cm)
		cm.setup(String(pair[0]), false)
		var mine := cm.meshes.get(pair[1]) as MeshInstance3D
		var his := hero.meshes.get(pair[1]) as MeshInstance3D
		_check(mine != null and his != null and mine.mesh == his.mesh, "%s and NIGHT ALPHA wear the same %s mesh" % pair)
		if mine == null or his == null:
			cm.free()
			continue
		var own := mine.get_surface_override_material(0)
		lobby._share_looks(cm)
		var tex := (mine.get_surface_override_material(0) as StandardMaterial3D).albedo_texture
		var skin := (his.get_surface_override_material(0) as StandardMaterial3D).albedo_texture
		_check(mine.get_surface_override_material(0) == own and tex != skin,
			"beside a NIGHT ALPHA hero, %s keeps his own %s (not the hero's skin)" % pair)
		var head := cm.meshes.get("Body_Head") as MeshInstance3D
		_check(head != null and head.get_surface_override_material(0) == (hero.meshes.Body_Head as MeshInstance3D).get_surface_override_material(0),
			"%s shares the hero's head material" % pair[0])
		cm.free()
	# the other way round: a NIGHT ALPHA member beside a NEON STRIKER hero keeps every skin
	hero.apply_bundle("neon")
	var wolf := CharacterModel.new()
	t.add_child(wolf)
	wolf.setup(id, false)
	var skins: Dictionary = CharacterModel.bundle_def(id).get("skins", {})
	var before := {}
	for n: String in skins:
		before[n] = (wolf.meshes[n] as MeshInstance3D).get_surface_override_material(0)
	lobby._share_looks(wolf)
	var kept := true
	for n: String in skins:
		var mat := (wolf.meshes[n] as MeshInstance3D).get_surface_override_material(0) as StandardMaterial3D
		kept = kept and mat == before[n] and mat.albedo_texture != null \
			and mat.albedo_texture.resource_path.ends_with(String((skins[n] as Dictionary).albedo))
	_check(kept, "beside a NEON STRIKER hero, a NIGHT ALPHA member keeps all his skins")
	wolf.free()
	lobby.friends.lan.friends = null    # (the lobby breaks this cycle in _exit_tree; this one was never in the tree)
	lobby.free()
	hero.free()


## The flame wolf as tools/media/make_aura.py draws it (the source picture, read without the
## renderer): a translucent spirit (dim on average), clear of the quad's edges (no mipmap bleed),
## facing right with its eye white-hot, the jaw open (the mouth dim under a lit snout).
func _wolf_art() -> void:
	var img := Image.new()
	var err := img.load_png_from_buffer(FileAccess.get_file_as_bytes("res://assets/textures/aura_wolf.png"))
	_check(err == OK and img.get_width() == 512 and img.get_height() == 512, "the wolf's art: 512 x 512")
	if err != OK or img.get_width() != 512 or img.get_height() != 512:
		return
	img.convert(Image.FORMAT_L8)
	var sum := 0.0
	for y in range(0, 512, 2):
		for x in range(0, 512, 2):
			sum += img.get_pixel(x, y).r
	var mean := sum / (256.0 * 256.0)
	var ring := 0.0
	for i in 512:
		for j: int in [0, 1, 510, 511]:
			ring = maxf(ring, maxf(img.get_pixel(i, j).r, img.get_pixel(j, i).r))
	_check(mean > 0.1 and mean < 0.35, "the wolf is translucent (mean %.2f)" % mean)
	_check(ring < 0.1, "the wolf keeps clear of the quad's edges")
	_check(_px(img, 0.652, 0.333) > 0.95, "its eye is white-hot")
	_check(_px(img, 0.75, 0.52) < 0.3 and _px(img, 0.85, 0.41) > 0.3, "its jaw is open under a lit snout")
	_check(_px(img, 0.985, 0.41) < 0.05, "it faces right, the nose clear of the edge")


## The flames round the hero as tools/media/make_aura.py draws them (read without the renderer). On
## their quad (LobbyAura.LAYERS: 2.3 m tall from the floor, his shoulders at v 0.64) they rise to his
## shoulders at the sides, as strong there as half their strength at his shins at least, and do not
## stop at his waist (before 1.14: a third, and 94 % of the light under v 0.6).
func _flames_art() -> void:
	var img := Image.new()
	var err := img.load_png_from_buffer(FileAccess.get_file_as_bytes("res://assets/textures/aura_flames.png"))
	_check(err == OK and img.get_width() == 256 and img.get_height() == 512, "the flames' art: 256 x 512")
	if err != OK or img.get_width() != 256 or img.get_height() != 512:
		return
	img.convert(Image.FORMAT_L8)
	var shins := 0.0
	var shoulders := 0.0
	var low := 0.0
	var total := 0.0
	for y in range(0, 512, 2):
		var v := 1.0 - (y + 0.5) / 512.0
		for x in range(0, 256, 2):
			var i := img.get_pixel(x, y).r
			total += i
			if v < 0.6:
				low += i
			if absf((x + 0.5) / 256.0 * 2.0 - 1.0) > 0.4:
				if v >= 0.2 and v < 0.33:
					shins += i
				elif v >= 0.55 and v < 0.68:
					shoulders += i
	_check(shoulders > shins * 0.5, "the flames rise to his shoulders at the sides (%.2f of their strength at his shins)" % (shoulders / maxf(shins, 0.001)))
	_check(low < total * 0.88, "the flames do not stop at his waist (%.0f %% of their light under v 0.6)" % (100.0 * low / maxf(total, 0.001)))


func _px(img: Image, u: float, v: float) -> float:
	return img.get_pixel(int(u * img.get_width()), int(v * img.get_height())).r
