extends RefCounted
## Unit tests of the legendary outfit NIGHT ALPHA (CharacterModel.LEGENDARY_ID), run from
## tests/run_tests.gd:
## - its entry: id, name, rarity, line, the aura flag; the manifest's bundle (meshes in the
##   character, body parts it hides, skins whose textures exist);
## - wearing it: its meshes shown, the hidden parts hidden, its own textures and glow on its own
##   pieces (the jacket and its hood on one atlas, the tee, the joggers, the high-tops, the gear, its
##   own mask: fitted, its top peaking over the nose bridge, not NEON STRIKER's since 1.14) and on the
##   mesh it shares (the SHADOW OPS gloves); another outfit gets that shared mesh's own material back;
##   an id this game does not know wears ROOKIE (never the bare body) on the model, in a saved
##   profile and in a card received from another phone;
## - its cut as in the owner's concept (_shape): the jacket cropped at the waist and worn open, its
##   sleeves pushed up to mid-forearm, the tee's white hem under it (a straight hem), the gear (a strap
##   down the middle of the left thigh's front too), the joggers' cuffs gathered on the high-tops
##   with fold rings over them, the high-tops' shafts black under a white rim, the triangle budget;
## - the glow: on from MEDIUM, off on LOW (set_glow), and the enemy outline on the skins (stencil
##   everywhere, the hull on the opaque ones);
## - the boot's shader warm-up (ShaderWarmup) on LOW and MEDIUM: the outfit's skins warmed at that
##   level's glow, none of its textures kept loaded for the session;
## - the wardrobe's colour and portrait;
## - the lobby (Lobby.wear): the aura on the hero only with this outfit (changed on purpose in 1.14,
##   the owner's concept: two camera-facing quads pushed behind him, the fire round his body and the
##   spirit wolf by his left shoulder, a glow at his feet, a few embers, no script per frame), the
##   podium's edge, its light pool and the warm rim light in cyan, the stage's amber back with
##   another outfit; on LOW the aura stands still and the embers are off; in the group's line-up
##   its wolf draws in beside the hero (LobbyAura.set_lineup), clear of the member on his right;
## - the line-up's members beside it (Lobby._share_looks): each wears his own outfit's look on the
##   mesh NIGHT ALPHA shares with another outfit (a SHADOW OPS' gloves are never the hero's skin; a
##   NEON STRIKER keeps his own mask; a NIGHT ALPHA member keeps his skins beside another hero), the
##   rest is shared with the hero;
## - the aura's art (tools/media/make_aura.py: a translucent wolf facing right, its eye white-hot,
##   its jaw open, its ears up, its neck fading into fire, clear of the quad's edges; the fire
##   brightest at the hero's outline, rising on both sides past his shoulders) and its import
##   (lossless, kept out of VRAM compression).

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._entry()
	me._wearing()
	me._shape()
	me._unknown_ids()
	me._glow_and_outline()
	me._warmup()
	me._lobby_stage()
	me._lineup_looks()
	me._wolf_art()
	me._flames_art()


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
	var mask: MeshInstance3D = m.meshes.get("Outfit_wolf_Mask")
	var neon_mask: MeshInstance3D = m.meshes.get("Outfit_neon_Mask")
	var gloves: MeshInstance3D = m.meshes.get("Outfit_shadow_Gloves")
	_check(jacket != null and mask != null and neon_mask != null and gloves != null, "it wears its jacket, its mask and the gloves")
	if jacket == null or mask == null or neon_mask == null or gloves == null:
		m.free()
		return
	# its own mask (1.14, the owner's concept: fitted black cloth from the nose bridge to under the
	# chin), not NEON STRIKER's: its top edge peaks over the nose bridge, well over its top at the sides
	_check("Outfit_wolf_Mask" in def.meshes and not ("Outfit_neon_Mask" in def.meshes) and mask.visible
		and not neon_mask.visible, "it wears its own mask, not NEON STRIKER's")
	var top_mid := -INF
	var top_side := -INF
	for p in _rest_verts(m, mask):
		if p.z > 0.06 and absf(p.x) < 0.006:
			top_mid = maxf(top_mid, p.y)
		elif p.z > 0.06 and absf(p.x) > 0.035 and absf(p.x) < 0.05:
			top_side = maxf(top_side, p.y)
	_check(top_mid > top_side + 0.012,
		"the mask's top peaks over the nose bridge (%.3f m, its sides %.3f m)" % [top_mid, top_side])
	var jm := jacket.get_surface_override_material(0) as StandardMaterial3D
	_check(jm != null and jm.albedo_texture != null and jm.albedo_texture.resource_path.ends_with("character_wolf_Jacket.jpg"),
		"the jacket wears the outfit's own texture")
	_check(jm != null and jm.emission_texture != null and jm.emission_operator == BaseMaterial3D.EMISSION_OP_MULTIPLY,
		"the jacket's neon glows (an emission mask)")
	_check(jm != null and jm.rim_enabled, "the skin keeps the character's rim light")
	var own_ok := true
	for n: String in ["Outfit_wolf_Tee", "Outfit_wolf_Joggers", "Outfit_wolf_Shoes", "Outfit_wolf_Gear"]:
		var mi: MeshInstance3D = m.meshes.get(n)
		var sm: StandardMaterial3D = null
		if mi:
			sm = mi.get_surface_override_material(0) as StandardMaterial3D
		own_ok = own_ok and (mi != null and mi.visible and sm != null and sm.albedo_texture != null
			and sm.albedo_texture.resource_path.ends_with("character_wolf_%s.jpg" % n.get_slice("_", 2))
			and sm.emission_texture != null)
	_check(own_ok, "the tee, the joggers, the high-tops and the gear wear their own textures and glow")
	# the hood lies behind the neck on the jacket's own atlas (one texture for both, its cyan rim lit)
	var hood: MeshInstance3D = m.meshes.get("Outfit_wolf_Hood")
	var hm: StandardMaterial3D = null
	if hood:
		hm = hood.get_surface_override_material(0) as StandardMaterial3D
	_check(hood != null and hood.visible and hm != null and jm != null and hm.albedo_texture != null
		and hm.albedo_texture.resource_path == jm.albedo_texture.resource_path and hm.emission_texture != null
		and hm.emission_texture.resource_path == jm.emission_texture.resource_path,
		"the hood shares the jacket's atlas and glow")
	var mm := mask.get_surface_override_material(0) as StandardMaterial3D
	_check(mm != null and mm.albedo_texture != null and mm.albedo_texture.resource_path.ends_with("character_wolf_Mask.jpg")
		and mm.emission_texture != null, "the mask wears the outfit's own texture and glows")
	var gm := gloves.get_surface_override_material(0) as StandardMaterial3D
	_check(gm != null and gm.transparency == BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR, "the gloves are fingerless (alpha cut)")
	# NEON STRIKER wears its own mask, without the glow, and NIGHT ALPHA's comes off; its own jacket
	# goes on, the wolf's comes off
	m.apply_bundle("neon")
	var nm := neon_mask.get_surface_override_material(0) as StandardMaterial3D
	_check(neon_mask.visible and not mask.visible and nm != null and nm.albedo_texture != null
		and nm.albedo_texture.resource_path.ends_with("character_neon_Mask.jpg") and not nm.emission_enabled,
		"NEON STRIKER wears its own mask, NIGHT ALPHA's comes off")
	_check(not jacket.visible and (m.meshes["Outfit_neon_Jacket"] as MeshInstance3D).visible,
		"NEON STRIKER: its own jacket on, the wolf's off")
	m.apply_bundle(id)
	_check(jacket.get_surface_override_material(0) == jm and mask.get_surface_override_material(0) == mm,
		"wearing it again reuses its materials (no new ones)")
	m.apply_bundle("shadow")
	_check((gloves.get_surface_override_material(0) as BaseMaterial3D).transparency == BaseMaterial3D.TRANSPARENCY_DISABLED,
		"SHADOW OPS gets its whole gloves back")
	m.free()


## NIGHT ALPHA's cut as in the owner's concept (tools/character/build_stage_b.py: WJ_HEM_Z, WJ_OPEN,
## WJ_SLEEVE, TEE_HEM_Z, make_wolf_gear), measured in the rest pose, and its triangle budget:
## - the jacket is cropped at the waist: nothing of its body under 1.0 m (the belt's top: 1.016 m);
## - it is worn open: nothing of it in front of the breastbone (|x| < 5 cm) from the belt up to the
##   collar, so the tee's wolf shows;
## - its sleeves are pushed up: they end between a third and two thirds down the forearm, and the
##   forearms show (Body_ArmsLower is not hidden);
## - the tee's white hem shows under it: the tee reaches at least 3 cm lower in front;
## - the gear (belt, straps, chain, pocket, wrist lights) is one small mesh (at most 1600 triangles)
##   with straps down the front of both thighs, where the lobby's camera sees them past the hands;
##   the whole outfit keeps to at most 12500 triangles (SHADOW OPS: 11873).
func _shape() -> void:
	var id := CharacterModel.LEGENDARY_ID
	var def := CharacterModel.bundle_def(id)
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup(id, false)
	var jacket := _rest_verts(m, m.meshes.get("Outfit_wolf_Jacket"))
	var tee := _rest_verts(m, m.meshes.get("Outfit_wolf_Tee"))
	_check(jacket.size() > 0 and tee.size() > 0, "the jacket and the tee are there")
	if jacket.is_empty() or tee.is_empty():
		m.free()
		return
	var low := INF
	var low_front := INF
	var in_front := 0
	for p in jacket:
		if absf(p.x) < 0.25:
			low = minf(low, p.y)
		if absf(p.x) < 0.15 and p.z > 0.0:
			low_front = minf(low_front, p.y)
		if p.z > 0.0 and absf(p.x) < 0.05 and p.y > 1.0 and p.y < 1.38:
			in_front += 1
	_check(low > 1.0, "the jacket is cropped at the waist (its lowest point %.3f m)" % low)
	_check(in_front == 0, "the jacket is worn open: nothing of it in front of the breastbone (%d)" % in_front)
	var sk := m.skeleton
	var sleeves_ok := true
	var ends: Array[String] = []
	for side: String in ["l", "r"]:
		var e := sk.get_bone_global_rest(sk.find_bone("lowerarm_" + side)).origin
		var ax := sk.get_bone_global_rest(sk.find_bone("hand_" + side)).origin - e
		var sgn := 1.0 if side == "l" else -1.0
		var far := -INF
		for p in jacket:
			if p.x * sgn > 0.3:
				far = maxf(far, (p - e).dot(ax) / ax.length_squared())
		ends.append("%.2f" % far)
		sleeves_ok = sleeves_ok and far > 0.33 and far < 0.67
	_check(sleeves_ok and not ("Body_ArmsLower" in def.hide),
		"the sleeves are pushed up to mid-forearm (%s of the forearm), the forearms show" % ", ".join(ends))
	var tee_front := INF
	for p in tee:
		if absf(p.x) < 0.15 and p.z > 0.0:
			tee_front = minf(tee_front, p.y)
	_check(tee_front < low_front - 0.03,
		"the tee's white hem shows under the jacket (%.3f m under %.3f m)" % [tee_front, low_front])
	var front_l := 0
	var front_r := 0
	for p in _rest_verts(m, m.meshes.get("Outfit_wolf_Gear")):
		if p.z > 0.04 and p.y > 0.55 and p.y < 0.95:
			if p.x > 0.03:
				front_l += 1
			elif p.x < -0.03:
				front_r += 1
	_check(front_l >= 8 and front_r >= 8,
		"straps hang down the front of both thighs (%d, %d vertices)" % [front_l, front_r])
	_gear_front_strap(m)
	_cuffs(m)
	_painted(m)
	var tris := {}
	var total := 0
	for n: String in def.meshes:
		var mi: MeshInstance3D = m.meshes.get(n)
		var c := 0
		if mi:
			for s in mi.mesh.get_surface_count():
				var idx: PackedInt32Array = mi.mesh.surface_get_arrays(s)[Mesh.ARRAY_INDEX]
				c += idx.size() / 3
		tris[n] = c
		total += c
	var gear := int(tris.get("Outfit_wolf_Gear", 0))
	_check(gear > 300 and gear <= 1600, "the gear is one small mesh (%d triangles)" % gear)
	_check(total <= 12500, "the outfit keeps to its budget (%d triangles, at most 12500)" % total)
	m.free()


## A strap hangs from the belt straight down the middle of the left thigh's front, as in the owner's
## concept (build_stage_b.WOLF_STRAPS; the other straps on that thigh lie further out): gear
## within 0.25 rad of the thigh's front between the thigh straps and the hip.
func _gear_front_strap(m: CharacterModel) -> void:
	var sk := m.skeleton
	var hip := sk.get_bone_global_rest(sk.find_bone("thigh_l")).origin
	var knee := sk.get_bone_global_rest(sk.find_bone("calf_l")).origin
	var n := 0
	for p in _rest_verts(m, m.meshes.get("Outfit_wolf_Gear")):
		if p.x <= 0.0 or p.y < 0.74 or p.y > 0.86:
			continue
		var a := hip.lerp(knee, (hip.y - p.y) / (hip.y - knee.y))
		if absf(atan2(p.x - a.x, p.z - a.z)) < 0.25:
			n += 1
	_check(n >= 8, "a strap hangs down the middle of the left thigh's front (%d vertices)" % n)


## The joggers' cuffs gathered on the high-tops (build_stage_b.WJ_GATHER, WJ_FOLDS; the owner's
## concept): the cuff's outside (its lowest 3 cm over CUFF_Y) within a few millimetres of the shaft
## under it all round (16 directions round the leg: the cuff's outermost point against the shaft's),
## never inside it; over the cuff the cloth bunches: a ring of vertices at least 2 mm in from the
## rings over and under it (a valley between two folds), on both legs.
const CUFF_Y := 0.185


func _cuffs(m: CharacterModel) -> void:
	var jog := _rest_verts(m, m.meshes.get("Outfit_wolf_Joggers"))
	var shoe := _rest_verts(m, m.meshes.get("Outfit_wolf_Shoes"))
	for side: int in [1, -1]:
		var s := float(side)
		var c := Vector2.ZERO
		var nc := 0
		for p in jog:
			if p.x * s > 0.0 and absf(p.y - CUFF_Y) < 0.003:
				c += Vector2(p.x, p.z)
				nc += 1
		if nc == 0:
			_check(false, "the cuff's edge is at CUFF_Y (side %+d)" % side)
			continue
		c /= nc
		var jr := PackedFloat32Array()
		var sr := PackedFloat32Array()
		jr.resize(16)
		sr.resize(16)
		jr.fill(-1.0)
		sr.fill(-1.0)
		for pass_: int in 2:
			for p in (jog if pass_ == 0 else shoe):
				if p.x * s <= 0.0:
					continue
				var inside := (p.y >= CUFF_Y - 0.001 and p.y <= CUFF_Y + 0.03) if pass_ == 0 else (p.y >= 0.175 and p.y <= 0.215)
				if not inside:
					continue
				var d := Vector2(p.x, p.z) - c
				var b := int(floor((atan2(d.x * s, d.y) + PI) / TAU * 16.0)) % 16
				if pass_ == 0:
					jr[b] = maxf(jr[b], d.length())
				else:
					sr[b] = maxf(sr[b], d.length())
		var gaps := PackedFloat32Array()
		for b in 16:
			if jr[b] > 0.0 and sr[b] > 0.0:
				gaps.append(jr[b] - sr[b])
		var mean := 0.0
		var low := INF
		for g in gaps:
			mean += g / gaps.size()
			low = minf(low, g)
		_check(gaps.size() >= 12 and mean <= 0.005 and low > -0.0005,
			"the cuff is gathered on the shaft (side %+d: %.1f mm off it on average, %.1f mm at the closest)" % [side, mean * 1000.0, low * 1000.0])
		# the rings of vertices over the cuff, by height
		var rings := {}
		for p in jog:
			if p.x * s > 0.0 and p.y > CUFF_Y + 0.015 and p.y < CUFF_Y + 0.09:
				var k := int(round(p.y * 1000.0))
				if not rings.has(k):
					rings[k] = []
				(rings[k] as Array).append(p)
		var ys: Array = rings.keys()
		ys.sort()
		var radii: Array[float] = []
		for k: int in ys:
			var ring: Array = rings[k]
			if ring.size() < 12:
				continue
			var rc := Vector2.ZERO
			for p: Vector3 in ring:
				rc += Vector2(p.x, p.z) / ring.size()
			var r := 0.0
			for p: Vector3 in ring:
				r += (Vector2(p.x, p.z) - rc).length() / ring.size()
			radii.append(r)
		var valley := false
		for i in range(1, radii.size() - 1):
			valley = valley or (radii[i - 1] - radii[i] >= 0.002 and radii[i + 1] - radii[i] >= 0.002)
		_check(valley, "the cloth bunches in fold rings over the cuff (side %+d: ring radii %s)" % [side, str(radii)])


## The painted look where the reviewers found it wrong (samples over every triangle, its texture read
## at each sample's UV, the sample's place in the rest pose):
## - the high-tops: the shaft black on its sides and back between the shoe's collar and the white
##   rim (the ankle's disc aside), the padded rim under the cuff white all round;
## - the tee: its black ends in a straight hem at TEE_WHITE_Y (make_wolf_bundle.py): nothing white
##   over it, the white undershirt all the way down to the belt in front.
func _painted(m: CharacterModel) -> void:
	var on_shaft := func(p: Vector3) -> bool:
		return p.y > 0.12 and p.y < 0.157 and p.z < 0.02 \
			and not (absf(p.x) > 0.23 and Vector2(p.y - 0.135, p.z - 0.004).length() < 0.024)
	var on_rim := func(p: Vector3) -> bool:
		return p.y > 0.168 and p.y < 0.183
	var shaft := _bright_share(m, "Outfit_wolf_Shoes", "character_wolf_Shoes.jpg", on_shaft)
	var rim := _bright_share(m, "Outfit_wolf_Shoes", "character_wolf_Shoes.jpg", on_rim)
	_check(shaft >= 0.0 and shaft < 0.05, "the high-tops' shafts are black (%.0f %% bright)" % (shaft * 100.0))
	_check(rim > 0.8, "a padded white rim round their top, under the cuffs (%.0f %% bright)" % (rim * 100.0))
	var over_hem := func(p: Vector3) -> bool:
		return p.z > 0.02 and p.y > 1.119 and p.y < 1.14
	var under_hem := func(p: Vector3) -> bool:
		return p.z > 0.02 and p.y > 1.03 and p.y < 1.10
	var over := _bright_share(m, "Outfit_wolf_Tee", "character_wolf_Tee.jpg", over_hem)
	var under := _bright_share(m, "Outfit_wolf_Tee", "character_wolf_Tee.jpg", under_hem)
	_check(over >= 0.0 and over < 0.02 and under > 0.9,
		"the tee's black ends in a straight hem over the white undershirt (%.0f %% white over it, %.0f %% under it)"
		% [over * 100.0, under * 100.0])


## The share of a mesh's texture samples (where want(rest position) holds) that are bright
## (luminance over 0.45); -1 when there is no such sample. 10 samples a triangle.
func _bright_share(m: CharacterModel, mesh: String, file: String, want: Callable) -> float:
	var mi := m.meshes.get(mesh) as MeshInstance3D
	var img := Image.new()
	if mi == null or img.load_jpg_from_buffer(FileAccess.get_file_as_bytes(CharacterModel.SKIN_DIR + file)) != OK:
		return -1.0
	var w := img.get_width()
	var h := img.get_height()
	var pos := _rest_verts(m, mi)
	var uvs := PackedVector2Array()
	var idx := PackedInt32Array()
	for s in mi.mesh.get_surface_count():
		var arr := mi.mesh.surface_get_arrays(s)
		var base := uvs.size()
		uvs.append_array(arr[Mesh.ARRAY_TEX_UV])
		for i: int in (arr[Mesh.ARRAY_INDEX] as PackedInt32Array):
			idx.append(base + i)
	if uvs.size() != pos.size():
		return -1.0
	var n := 0
	var bright := 0
	for t3 in range(0, idx.size(), 3):
		var a := idx[t3]
		var b := idx[t3 + 1]
		var c := idx[t3 + 2]
		for i in 4:
			for j in 4 - i:
				var u := (i + 0.5) / 4.0
				var v := (j + 0.5) / 4.0
				if u + v > 1.0:
					continue
				var p := pos[a] * (1.0 - u - v) + pos[b] * u + pos[c] * v
				if not want.call(p):
					continue
				var uv := uvs[a] * (1.0 - u - v) + uvs[b] * u + uvs[c] * v
				var col := img.get_pixel(clampi(int(uv.x * w), 0, w - 1), clampi(int(uv.y * h), 0, h - 1))
				n += 1
				if col.get_luminance() > 0.45:
					bright += 1
	return float(bright) / n if n > 0 else -1.0


## The mesh's vertices where they rest, in the skeleton's space (m, the model facing +Z).
func _rest_verts(m: CharacterModel, mi: MeshInstance3D) -> PackedVector3Array:
	var out := PackedVector3Array()
	if mi == null or mi.skin == null:
		return out
	var sk := m.skeleton
	for s in mi.mesh.get_surface_count():
		var arr := mi.mesh.surface_get_arrays(s)
		var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
		var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
		var per := bones.size() / maxi(verts.size(), 1)
		if per == 0:
			continue
		for v in verts.size():
			var bind := bones[v * per]
			var bone := mi.skin.get_bind_bone(bind)
			if bone < 0:
				bone = sk.find_bone(mi.skin.get_bind_name(bind))
			out.append(sk.get_bone_global_rest(bone) * mi.skin.get_bind_pose(bind) * verts[v])
	return out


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
	var rim2 := SpotLight3D.new()
	rim2.name = "RimLight2"
	lobby.add_child(rim2)
	lobby.wear("neon")
	_check(lobby.aura == null and edge.albedo_color == Lobby.PODIUM_EDGE and rim2.light_color == Lobby.RIM2_COLOR,
		"no aura for an outfit without one: the amber podium, the warm rim light")
	lobby.wear(id)
	var aura := lobby.aura
	_check(aura != null and aura.get_parent() == m and aura.visible, "NIGHT ALPHA: its aura on the hero")
	# (changed on purpose in 1.14: cyan, as the concept's platform edge, floor glow and rim light)
	var cyan := func(c: Color) -> bool: return c.r < 0.5 and c.g > 0.75 and c.b > 0.9
	_check(edge.albedo_color == LobbyAura.EDGE_COLOR and pool.albedo_color == LobbyAura.POOL_COLOR
		and rim2.light_color == LobbyAura.RIM_COLOR and cyan.call(LobbyAura.EDGE_COLOR) and cyan.call(LobbyAura.POOL_COLOR)
		and cyan.call(LobbyAura.RIM_COLOR), "the podium's edge, its light pool and the warm rim light turn cyan")
	if aura:
		_aura_parts(lobby, aura, id, edge, pool, rim2)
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


## The aura's parts on the lobby's hero wearing NIGHT ALPHA (_lobby_stage): what it is made of, where
## its layers stand, LOW, another outfit, the line-up.
func _aura_parts(lobby: Lobby, aura: LobbyAura, id: String, edge: StandardMaterial3D, pool: StandardMaterial3D, rim2: SpotLight3D) -> void:
	var cyan := func(c: Color) -> bool: return c.r < 0.5 and c.g > 0.75 and c.b > 0.9
	# (changed on purpose in 1.14: the fire round the body, the wolf by his shoulder and a flat
	# glow at his feet; before, a wolf far to the right and a column of flames)
	var meshes := aura.find_children("*", "MeshInstance3D", false, false)
	var fire := aura.find_child("AuraFlames", false, false) as MeshInstance3D
	var wolf := aura.find_child("AuraWolf", false, false) as MeshInstance3D
	var foot := aura.find_child("FootGlow", false, false) as MeshInstance3D
	var embers := aura.find_child("AuraEmbers", false, false) as GPUParticles3D
	_check(meshes.size() == 3 and fire != null and wolf != null and foot != null and embers != null and embers.amount <= 12,
		"the fire, the wolf, the glow at his feet and a handful of embers")
	_check(not aura.is_processing() and not aura.is_physics_processing(), "no script runs per frame")
	if fire == null or wolf == null or foot == null or embers == null:
		return
	var mat := fire.material_override as ShaderMaterial
	var wm := wolf.material_override as ShaderMaterial
	_check(mat != null and wm != null and mat.shader == wm.shader and mat.shader.code.contains("blend_premul_alpha")
		and mat.shader.code.contains("depth_draw_never") and mat.get_shader_parameter("art") != null
		and wm.get_shader_parameter("art") != null, "one shader: added light over a dimmed background, depth-tested, with their art")
	# both pushed back along the line of sight, further than his body is deep (his back, the
	# hood: about 0.25 m behind his feet), so he hides what is behind him
	_check(float(mat.get_shader_parameter("push")) > 0.3 and float(wm.get_shader_parameter("push")) > 0.3,
		"the fire and the wolf are drawn behind him")
	# the fire covers him from his soles to over his head; it narrows side-on, the wolf does not
	var fl: Array = LobbyAura.LAYERS.AuraFlames
	var fsz: Vector2 = fl[1]
	var fc: Vector2 = fl[2]
	_check(is_zero_approx(fc.x) and fc.y - fsz.y * 0.5 <= 0.0 and fc.y + fsz.y * 0.5 >= 2.0 and fsz.x >= 1.2
		and float(fl[8]) > 0.0 and float((LobbyAura.LAYERS.AuraWolf as Array)[8]) == 0.0,
		"the fire's quad holds him, soles to over his head, and narrows as he turns")
	# the wolf right behind his left shoulder (the viewer's right), close to his head: its quad
	# reaches his head's middle, its centre over his shoulder at about his head's height
	var solo: Array = LobbyAura.LAYERS.AuraWolf
	var ws: Vector2 = solo[1]
	var wc: Vector2 = solo[2]
	_check(wc.x > 0.15 and wc.x - ws.x * 0.5 < 0.1 and wc.y > 1.4 and wc.y < 1.8 and ws.x > 0.45 and ws.x < 0.9,
		"the wolf by his left shoulder, close to his head (%s at %s)" % [str(ws), str(wc)])
	var foot_mat: StandardMaterial3D = (foot.mesh as PlaneMesh).material as StandardMaterial3D if foot.mesh is PlaneMesh else null
	_check(foot_mat != null and foot.position.y < 0.05 and foot_mat.blend_mode == BaseMaterial3D.BLEND_MODE_ADD
		and cyan.call(foot_mat.albedo_color), "a soft cyan glow on the platform round his feet")
	_check(aura.animated() and embers.emitting and float(mat.get_shader_parameter("flow")) == 1.0, "MEDIUM up: it moves, embers rise")
	aura.set_quality(0, true)
	_check(not aura.animated() and not embers.emitting and float(mat.get_shader_parameter("flow")) == 0.0
		and float(wm.get_shader_parameter("flow")) == 0.0 and foot.visible, "LOW: a still glow, no embers")
	aura.set_quality(2, false)
	_check(not aura.animated() and not embers.emitting, "VISUAL EFFECTS off: still too")
	aura.set_quality(2, true)
	lobby.wear("royal")
	_check(not aura.visible and not embers.emitting and edge.albedo_color == Lobby.PODIUM_EDGE
		and pool.albedo_color == Lobby.PODIUM_POOL and rim2.light_color == Lobby.RIM2_COLOR, "another outfit: the aura hidden, the amber back")
	lobby.wear(id)
	_check(lobby.aura == aura and aura.visible and embers.emitting, "worn again: the same aura back (none made twice)")
	# the group's line-up: the wolf drawn in beside the hero, clear of the member on his right
	aura.set_lineup(true)
	var wq := (wolf.mesh as QuadMesh).size
	var off: Vector2 = wm.get_shader_parameter("centre")
	_check(wq.x < ws.x and off.x <= wc.x and off.x + wq.x * 0.5 < (Lobby.MEMBER_SPOTS[0] as Vector3).x - 0.25,
		"the line-up: a smaller wolf by the hero's shoulder, clear of the member beside him (%s, %s)" % [str(wq), str(off)])
	aura.set_lineup(false)
	_check((wolf.mesh as QuadMesh).size == ws and wm.get_shader_parameter("centre") == wc, "alone: the wolf as before")


## The group's line-up: a member takes the hero's materials only where both wear the same look
## (Lobby._share_looks). Beside a NIGHT ALPHA hero a SHADOW OPS keeps his own gloves (the mesh NIGHT
## ALPHA wears with its skin) and a NEON STRIKER his own mask (NIGHT ALPHA's mask is a mesh of its own
## since 1.14); beside a NEON STRIKER hero a NIGHT ALPHA member keeps his skins; the head is shared
## either way.
func _lineup_looks() -> void:
	var id := CharacterModel.LEGENDARY_ID
	var lobby := Lobby.new()
	var hero := CharacterModel.new()
	t.add_child(hero)
	hero.setup(id, false)
	lobby.model = hero
	var wolf_mask := hero.meshes.get("Outfit_wolf_Mask") as MeshInstance3D
	for pair: Array in [["neon", "Outfit_neon_Mask", "character_neon_Mask.jpg"],
			["shadow", "Outfit_shadow_Gloves", "character_shadow_Gloves.jpg"]]:
		var cm := CharacterModel.new()
		t.add_child(cm)
		cm.setup(String(pair[0]), false)
		var mine := cm.meshes.get(pair[1]) as MeshInstance3D
		var his := hero.meshes.get(pair[1]) as MeshInstance3D
		_check(mine != null and his != null and mine.mesh == his.mesh and mine.visible,
			"%s wears his %s (a mesh of the character)" % [pair[0], pair[1]])
		if mine == null or his == null:
			cm.free()
			continue
		if pair[0] == "neon":
			_check(wolf_mask != null and wolf_mask.mesh != mine.mesh and wolf_mask.visible and not his.visible,
				"NIGHT ALPHA's mask is its own, not NEON STRIKER's")
		var own := mine.get_surface_override_material(0)
		lobby._share_looks(cm)
		var tex := (mine.get_surface_override_material(0) as StandardMaterial3D).albedo_texture
		var skin := (his.get_surface_override_material(0) as StandardMaterial3D).albedo_texture
		_check(tex != null and tex.resource_path.ends_with(String(pair[2]))
			and (pair[0] == "neon" or (mine.get_surface_override_material(0) == own and tex != skin)),
			"beside a NIGHT ALPHA hero, %s keeps his own %s (not the hero's skin)" % [pair[0], pair[1]])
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


## The spirit wolf as tools/media/make_aura.py draws it (the source picture, read without the
## renderer): a translucent spirit (dim on average), clear of the quad's edges (no mipmap bleed),
## facing right with its eye white-hot, the jaw open (the mouth dim under a lit snout), its ears up,
## its neck fading into the body's fire at the bottom (changed on purpose in 1.14: the new head).
func _wolf_art() -> void:
	var img := Image.new()
	var err := img.load_png_from_buffer(FileAccess.get_file_as_bytes("res://assets/textures/aura_wolf.png"))
	_check(err == OK and img.get_width() == 512 and img.get_height() == 512, "the wolf's art: 512 x 512")
	if err != OK or img.get_width() != 512 or img.get_height() != 512:
		return
	img.convert(Image.FORMAT_L8)
	var sum := 0.0
	var bottom := 0.0
	var middle := 0.0
	for y in range(0, 512, 2):
		for x in range(0, 512, 2):
			var lum := img.get_pixel(x, y).r
			sum += lum
			if y >= 490:
				bottom += lum
			elif y >= 200 and y < 300:
				middle += lum
	var mean := sum / (256.0 * 256.0)
	var ring := 0.0
	for i in 512:
		for j: int in [0, 1, 510, 511]:
			ring = maxf(ring, maxf(img.get_pixel(i, j).r, img.get_pixel(j, i).r))
	_check(mean > 0.1 and mean < 0.35, "the wolf is translucent (mean %.2f)" % mean)
	_check(ring < 0.1, "the wolf keeps clear of the quad's edges")
	_check(_px(img, 0.595, 0.425) > 0.95, "its eye is white-hot")
	_check(_px(img, 0.68, 0.645) < 0.3 and _px(img, 0.78, 0.50) > 0.5, "its jaw is open under a lit snout")
	_check(_px(img, 0.95, 0.58) < 0.05, "it faces right, the nose clear of the edge")
	_check(_px(img, 0.31, 0.09) > 0.4 and _px(img, 0.597, 0.12) > 0.4, "its two ears stand up")
	_check(bottom / (256.0 * 11.0) < 0.25 * middle / (256.0 * 50.0), "its neck fades into fire at the bottom")


## The fire round the hero as tools/media/make_aura.py draws it (read without the renderer), on its
## quad (LobbyAura.LAYERS.AuraFlames: FIRE_QUAD m wide and tall, its bottom FIRE_Y0 from his soles,
## STAND TALL's outline in it): brightest at his outline (just off his elbows, three times the far
## sides at least), rising on both sides past his shoulders (to his head's height), not stopping at
## his waist, clear of the quad's edges (changed on purpose in 1.14: the fire envelops the body;
## before, a column of flames up to his shoulders).
func _flames_art() -> void:
	var img := Image.new()
	var err := img.load_png_from_buffer(FileAccess.get_file_as_bytes("res://assets/textures/aura_flames.png"))
	_check(err == OK and img.get_width() == 256 and img.get_height() == 512, "the fire's art: 256 x 512")
	if err != OK or img.get_width() != 256 or img.get_height() != 512:
		return
	img.convert(Image.FORMAT_L8)
	var l: Array = LobbyAura.LAYERS.AuraFlames
	var sz: Vector2 = l[1]
	var c: Vector2 = l[2]
	var bottom := c.y - sz.y * 0.5
	var at := func(xm: float, ym: float) -> float:
		return _px(img, clampf(xm / sz.x + 0.5, 0.0, 0.999), clampf(1.0 - (ym - bottom) / sz.y, 0.0, 0.999))
	_check(at.call(-0.37, 1.17) > 0.5 and at.call(0.37, 1.17) > 0.5, "the fire hugs his outline (just off his elbows)")
	var far := 0.0
	var left_up := 0.0
	var right_up := 0.0
	var low := 0.0
	var total := 0.0
	var n_far := 0
	var n_left := 0
	var n_right := 0
	for y in range(0, 512, 2):
		var ym := bottom + (1.0 - (y + 0.5) / 512.0) * sz.y
		for x in range(0, 256, 2):
			var xm := ((x + 0.5) / 256.0 - 0.5) * sz.x
			var i := img.get_pixel(x, y).r
			total += i
			if ym < 1.0:
				low += i
			if ym >= 1.05 and ym < 1.3 and absf(xm) > 0.55 and absf(xm) < 0.7:
				far += i
				n_far += 1
			if ym >= 1.45 and ym < 1.85 and absf(xm) > 0.2 and absf(xm) < 0.5:
				if xm < 0.0:
					left_up += i
					n_left += 1
				else:
					right_up += i
					n_right += 1
	var near: float = (at.call(-0.37, 1.17) + at.call(0.37, 1.17)) * 0.5
	_check(near > 3.0 * far / maxi(n_far, 1), "brightest at his outline (%.2f there, %.2f out at the sides)" % [near, far / maxi(n_far, 1)])
	_check(left_up / maxi(n_left, 1) > 0.15 and right_up / maxi(n_right, 1) > 0.15,
		"tongues rise past his shoulders on both sides (%.2f, %.2f)" % [left_up / maxi(n_left, 1), right_up / maxi(n_right, 1)])
	_check(low < total * 0.7, "the fire does not stop at his waist (%.0f %% of its light under 1 m)" % (100.0 * low / maxf(total, 0.001)))
	var ring := 0.0
	for k in 512:
		for j: int in [0, 255]:
			ring = maxf(ring, img.get_pixel(j, k).r)
	for k in 256:
		ring = maxf(ring, img.get_pixel(k, 0).r)
	_check(ring < 0.12, "the fire keeps clear of the quad's sides and top")


func _px(img: Image, u: float, v: float) -> float:
	return img.get_pixel(int(u * img.get_width()), int(v * img.get_height())).r
