extends RefCounted
## Unit tests of the outfits with a body of their own (scripts/bundle_body.gd: since 1.14 NIGHT
## ALPHA wears the Meshy hero, and BLAZE RUNNER, VOID PHANTOM and GOLD STRIKE are new), run from
## tests/run_tests.gd:
## - the wardrobe's list: the outfits there before keep their places, the three new ones come after
##   them with their names, rarity and one line each; every one has a body the manifest lists, a
##   colour, a portrait and that portrait as a profile picture; every body the manifest lists is
##   one's (nothing unworn shipped); bots wear them (not NIGHT ALPHA), on HIGH and up only (LOW and
##   MEDIUM: the five old ones); a linked match's bots as a 1.13 phone draws them;
## - wearing one: its body's mesh the only one shown (one surface, a material of the model's own),
##   the skeleton untouched (ROOKIE's rests and motion_scale 1, exactly), so every clip poses the
##   model exactly as it poses ROOKIE, and through the model's AnimationTree the soles stand on the
##   floor; another outfit frees the body's mesh; a body after another body;
## - an unknown id: ROOKIE without a body; saved outfits, old and new, load as they were; a body that
##   cannot load changes nothing (the outfit in character.glb, ROOKIE for one without);
## - a fighter in one: every hit zone sized as ROOKIE's (tests/body_parity_unit.gd: placed as his in
##   every stance); a fighter in each outfit there is (CharacterModel.BUNDLE_INFO: a bot draws one at
##   random, an online opponent wears any), with a body or without: in the idle, the crouch and the
##   prone the head zone fits the head as tests/head_share_check.gd measures and judges it in the
##   arena (HeadShare.head_fit, fits_ends and fits_width: the one fit rule);
## - the enemy outline on the body (stencil and hull), none on a teammate's; a body put on later
##   takes the outline too;
## - the boot's shader warm-up: NIGHT ALPHA's body and a double-sided one warmed, plain and outlined,
##   none of their maps kept; a fighter outside it keeps its maps; a body's data and maps go with the
##   last model wearing it;
## - the lobby: NIGHT ALPHA on the hero with its aura, another body without; line-up members wear
##   their bodies and take the hero's material when they wear his;
## - detail (BundleBody.FAR_LOD_BIAS): another fighter's body steps its levels of detail down sooner
##   on LOW and MEDIUM; the player's own body, a model that is no fighter's (the lobby) and every body
##   on HIGH keep the engine's bias; a graphics change mid-match sets it again (update_detail);
## - the glow: NIGHT ALPHA's body alone has a glow map (VRAM compressed, mipmaps), lit on MEDIUM and
##   up, unlit on LOW with its map not even loaded; a graphics change lights it or puts it out; the
##   warm-up warms its lit shader and keeps no glow map;
## - the phone's package: every Android export preset exports all resources and leaves none of the
##   bodies' files out.

const NEW := [["blaze", "BLAZE RUNNER", "orange"], ["phantom", "VOID PHANTOM", "purple"], ["strike", "GOLD STRIKE", "yellow"]]
const OLD := ["default", "desert", "neon", "shadow", "royal", "wolf"]
const CLIP_GLBS := ["res://assets/character/character.glb", "res://assets/character/anims_extra.glb",
	"res://assets/character/anims_extra2.glb"]
const POS_EPS := 0.001            # m
const ROT_EPS_DEG := 0.05
const SOLE_M := 0.02
## The head zone's fit: tests/head_share_check.gd's measure (head_fit) and rule (fits_ends, fits_width).
const HeadShare := preload("res://tests/head_share_check.gd")

var t: Node
var lib: AnimationLibrary


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	BundleBody.enabled = true
	me._entries()
	me._wearing()
	me._unknown_and_saved()
	me._hit_zones()
	me._outline()
	me._warmup()
	me._lobby()
	me._detail()
	me._glow()
	me._export()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


## The ids with a body: NIGHT ALPHA and the new three.
static func body_ids() -> Array:
	return [CharacterModel.LEGENDARY_ID] + NEW.map(func(n: Array) -> String: return String(n[0]))


func _entries() -> void:
	var ids: Array = CharacterModel.BUNDLE_INFO.map(func(b: Dictionary) -> String: return String(b.id))
	_check(ids.slice(0, OLD.size()) == OLD, "the outfits there before keep their places in the wardrobe (%s)" % str(ids))
	var names := {}
	for b: Dictionary in CharacterModel.BUNDLE_INFO:
		names[String(b.name)] = true
	_check(names.size() == ids.size(), "no two outfits share a name")
	for n: Array in NEW:
		var id := String(n[0])
		var info := CharacterModel.bundle_info(id)
		_check(String(info.id) == id and String(info.name) == String(n[1]) and ids.find(id) >= OLD.size(),
			"%s is in the wardrobe after the old outfits" % n[1])
		var desc := String(info.get("desc", ""))
		_check(String(info.rarity) in ["epic", "legendary"] and desc.length() >= 15 and desc.length() <= 60 and not desc.contains("\n"),
			"%s: epic or legendary, one short line (%s)" % [n[1], desc])
		_check(BundleBody.key_of(id) == String(n[2]) and ResourceLoader.exists(BundleBody.glb_path(String(n[2]))),
			"%s wears the %s body" % [n[1], n[2]])
		_check(LobbyWardrobe.OUTFIT_COLORS.has(id) and UI.texture("bundle_%s.png" % id) != null and Game.avatar_ids().has(id),
			"%s has its wardrobe colour and portrait, a profile picture too" % n[1])
		_check(not bool(info.get("aura", false)), "%s has no lobby aura (NIGHT ALPHA's own)" % n[1])
	_check(BundleBody.key_of(CharacterModel.LEGENDARY_ID) == "hero_75", "NIGHT ALPHA wears the Meshy hero (hero_75)")
	# every body in the folder is some outfit's (the game ships the folder whole: a body nobody wears,
	# like the lighter hero tried beside hero_75, is only APK size)
	var worn := ids.map(func(id: String) -> String: return BundleBody.key_of(id))
	var unworn := []
	for e: Variant in BundleBody.manifest().get("characters", []):
		if e is Dictionary and not worn.has(String((e as Dictionary).get("key", ""))):
			unworn.append((e as Dictionary).get("key", ""))
	_check(unworn.is_empty() and not BundleBody.manifest().get("characters", []).is_empty(),
		"every body the game ships is an outfit's (unworn: %s)" % [unworn])
	for id: String in ids:
		if not id in body_ids():
			_check(BundleBody.key_of(id) == "", "%s keeps its outfit in character.glb" % id)
	var bots_ok := true
	for id: String in CharacterModel.BOT_BUNDLES:
		bots_ok = bots_ok and ids.has(id)
	_check(bots_ok and not CharacterModel.BOT_BUNDLES.has(CharacterModel.LEGENDARY_ID)
		and NEW.all(func(n: Array) -> bool: return CharacterModel.BOT_BUNDLES.has(n[0])),
		"bots wear the new outfits too, never NIGHT ALPHA")
	var roster: Array = TeamArena.link_match(4, false, {"id": "a", "name": "A", "bundle": "blaze"},
		{"id": "b", "name": "B", "bundle": "wolf"}, true, 77).roster
	var bots_valid := true
	for e: Dictionary in roster:
		bots_valid = bots_valid and ids.has(String(e.bundle))
	_check(bots_valid and String(roster[0].bundle) == "blaze" and String(roster[4].bundle) == "wolf",
		"a linked team match: the players in their outfits, the bots in real ones")
	_bot_outfits()


## The bots' outfits: on LOW and MEDIUM only the five old ones (their maps are character.glb's, which
## every model holds: a SQUAD of bots costs no texture memory more than 1.13's), from HIGH up the new
## ones too; a linked match's bots as a 1.13 phone draws them (the same seed, its five in its order:
## both phones see the same outfits).
func _bot_outfits() -> void:
	const OLD_FIVE := ["desert", "neon", "shadow", "royal", "default"]
	for g in 4:
		var list := BundleBody.bot_bundles(g)
		var expect: Array = CharacterModel.BOT_BUNDLES if g >= 2 else OLD_FIVE
		_check(list == expect, "graphics %d: bots may wear %s (%s)" % [g, expect, list])
		var rng := RandomNumberGenerator.new()
		rng.seed = 1234
		var drawn := {}
		var bodies := 0
		for i in 400:
			var id := BundleBody.pick_bot_bundle(rng, g)
			drawn[id] = true
			if String(CharacterModel.bundle_info(id).get("body", "")) != "":
				bodies += 1
		_check(drawn.size() == expect.size() and (bodies == 0) == (g < 2),
			"graphics %d: 400 bots drawn wear %d outfits, %d of them a body" % [g, drawn.size(), bodies])
	for seed_value: int in [1, 77, 4242, 99991]:
		for size: int in [2, 4]:
			var m := TeamArena.link_match(size, seed_value % 2 == 0, {"id": "a", "name": "A", "bundle": "default"},
				{"id": "b", "name": "B", "bundle": "neon"}, true, seed_value)
			var rng := RandomNumberGenerator.new()
			rng.seed = seed_value
			var same := true
			var guest_slot := 1 if seed_value % 2 == 0 else size
			for e: Dictionary in m.roster:
				rng.randi()                                  # (the bot's name)
				var old_pick := String(OLD_FIVE[rng.randi() % OLD_FIVE.size()])
				if int(e.slot) != 0 and int(e.slot) != guest_slot:
					same = same and String(e.bundle) == old_pick
			_check(same, "a linked match (size %d, seed %d): every bot in the outfit a 1.13 phone gives it" % [size, seed_value])


## The merged clips, as CharacterModel merges them (character.glb's first).
func _clips() -> AnimationLibrary:
	if lib == null:
		lib = AnimationLibrary.new()
		for path: String in CLIP_GLBS:
			var inst := (load(path) as PackedScene).instantiate()
			for ap: AnimationPlayer in inst.find_children("*", "AnimationPlayer", true, false):
				for a_name in ap.get_animation_list():
					if not lib.has_animation(a_name):
						lib.add_animation(a_name, ap.get_animation(a_name))
			inst.free()
	return lib


static func _angle_deg(a: Quaternion, b: Quaternion) -> float:
	var d := a.inverse() * b
	return rad_to_deg(2.0 * asin(minf(1.0, Vector3(d.x, d.y, d.z).length())))


## The largest difference between two skeletons' poses (bones matched by name): [m, deg, where].
static func _pose_diff(a: Skeleton3D, b: Skeleton3D, global := true) -> Array:
	var dm := 0.0
	var dr := 0.0
	var where := ""
	for i in a.get_bone_count():
		var j := b.find_bone(a.get_bone_name(i))
		if j < 0:
			return [INF, INF, a.get_bone_name(i) + " missing"]
		var xa := a.get_bone_global_pose(i) if global else a.get_bone_rest(i)
		var xb := b.get_bone_global_pose(j) if global else b.get_bone_rest(j)
		var m := xa.origin.distance_to(xb.origin)
		var r := _angle_deg(xa.basis.get_rotation_quaternion(), xb.basis.get_rotation_quaternion())
		if m > dm or r > dr:
			where = a.get_bone_name(i)
		dm = maxf(dm, m)
		dr = maxf(dr, r)
	return [dm, dr, where]


func _wearing() -> void:
	var ours := CharacterModel.new()
	t.add_child(ours)
	ours.setup("default", false)
	for id: String in body_ids():
		var key := BundleBody.key_of(id)
		var m := CharacterModel.new()
		t.add_child(m)
		m.setup(id, false)
		var mi := m.meshes.get(BundleBody.PREFIX + key) as MeshInstance3D
		_check(m.bundle == id and m.bundle_body != null and m.bundle_body.key == key and mi != null and mi.get_parent() == m.skeleton,
			"%s: the model wears the %s body on its own skeleton" % [id, key])
		if mi == null:
			m.free()
			continue
		var shown := []
		for n: String in m.meshes:
			if (m.meshes[n] as MeshInstance3D).visible:
				shown.append(n)
		_check(shown == [String(mi.name)], "%s: only the body's mesh shown (%s)" % [id, str(shown)])
		var mat := mi.get_surface_override_material(0) as StandardMaterial3D
		_check(mi.mesh.get_surface_count() == 1 and mat != null and mat.albedo_texture != null and mat != m.bundle_body.data.material
			and mi.layers == CharacterModel.LAYER_ACTORS, "%s: one surface, a material of the model's own with its map, the actors' layer" % id)
		var rests := _pose_diff(m.skeleton, ours.skeleton, false)
		_check(float(rests[0]) == 0.0 and float(rests[1]) == 0.0 and m.skeleton.motion_scale == ours.skeleton.motion_scale,
			"%s: the skeleton untouched, ROOKIE's rests and motion_scale exactly (worst %.6f m, %s)" % [id, rests[0], rests[2]])
		# every clip, three moments: the model exactly as ROOKIE
		m.tree.active = false
		ours.tree.active = false
		var worst := [0.0, 0.0, ""]
		for a_name in _clips().get_animation_list():
			var length := _clips().get_animation(a_name).length
			for f in [0.0, 0.4, 0.9]:
				for cm: CharacterModel in [m, ours]:
					cm.anim.play(a_name)
					cm.anim.seek(length * f, true)
				var d := _pose_diff(m.skeleton, ours.skeleton)
				if float(d[0]) > float(worst[0]) or float(d[1]) > float(worst[1]):
					worst = [maxf(float(d[0]), float(worst[0])), maxf(float(d[1]), float(worst[1])), "%s %s@%.2f" % [d[2], a_name, length * f]]
		_check(float(worst[0]) < POS_EPS and float(worst[1]) < ROT_EPS_DEG,
			"%s: every clip poses the model as ROOKIE (worst %.4f m, %.3f deg, %s)" % [id, worst[0], worst[1], worst[2]])
		ours.anim.stop()
		ours.tree.active = true
		# the model's own AnimationTree: standing still, the soles on the floor
		m.anim.stop()
		m.tree.active = true
		for i in 10:
			m.update_locomotion(Vector2.ZERO, Fighter.Stance.STAND, true, 0.05)
			m.tree.advance(0.05)
		var low := INF
		for p: Vector3 in _skinned(m, mi)[0]:
			low = minf(low, p.y)
		_check(absf(low) <= SOLE_M, "%s: through the model's AnimationTree the soles stand on the floor (lowest %+.3f m)" % [id, low])
		# another body: the first one's mesh gone, the skeleton still ROOKIE's
		var other := String(NEW[0][0]) if id != String(NEW[0][0]) else String(NEW[1][0])
		m.apply_bundle(other)
		var r2 := _pose_diff(m.skeleton, ours.skeleton, false)
		_check(float(r2[0]) == 0.0 and not m.meshes.has(String(mi.name)) and mi.is_queued_for_deletion() and not mi.visible
			and m.bundle_body.key == BundleBody.key_of(other), "%s then %s: the first one's mesh gone, ROOKIE's rests still" % [id, other])
		m.apply_bundle("default")
		var back := _pose_diff(m.skeleton, ours.skeleton, false)
		var rookie_ok := m.bundle_body.key == "" and m.skeleton.motion_scale == ours.skeleton.motion_scale
		for n: String in ours.meshes:
			rookie_ok = rookie_ok and m.meshes.has(n) and (m.meshes[n] as MeshInstance3D).visible == (ours.meshes[n] as MeshInstance3D).visible
		_check(float(back[0]) == 0.0 and float(back[1]) == 0.0 and rookie_ok and m.meshes.size() == ours.meshes.size(),
			"%s then ROOKIE: our own rests, motion_scale 1, ROOKIE's meshes as on a new model" % id)
		m.free()
	ours.free()


## The posed mesh in the model's space (tests/meshy_char_unit.gd's): [every vertex, the head's].
func _skinned(m: CharacterModel, mi: MeshInstance3D) -> Array:
	var sk := m.skeleton
	var arrays := mi.mesh.surface_get_arrays(0)
	var verts: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var bones: PackedInt32Array = arrays[Mesh.ARRAY_BONES]
	var weights: PackedFloat32Array = arrays[Mesh.ARRAY_WEIGHTS]
	var per := bones.size() / maxi(verts.size(), 1)
	var head := sk.find_bone("head")
	var xf: Array[Transform3D] = []
	var bone_of := PackedInt32Array()
	var to_model := m.global_transform.affine_inverse() * sk.global_transform
	for b in mi.skin.get_bind_count():
		var bone := sk.find_bone(mi.skin.get_bind_name(b))
		bone_of.append(bone)
		xf.append(to_model * sk.get_bone_global_pose(bone) * mi.skin.get_bind_pose(b))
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


func _unknown_and_saved() -> void:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("phantom_v9_from_the_future", false)
	var rookie := false
	for n: String in m.meshes:
		rookie = rookie or (n.begins_with("Outfit_default_") and (m.meshes[n] as MeshInstance3D).visible)
	_check(m.bundle == "default" and (m.bundle_body == null or m.bundle_body.key == "") and rookie, "an unknown outfit id: ROOKIE, no body")
	m.apply_bundle("strike")
	m.apply_bundle("some_newer_outfit")
	_check(m.bundle == "default" and m.bundle_body.key == "" and m.skeleton.motion_scale == 1.0, "a body, then an unknown id: ROOKIE, the body off")
	# a body that cannot load: nothing changes
	var before: Array[Transform3D] = []
	for i in m.skeleton.get_bone_count():
		before.append(m.skeleton.get_bone_rest(i))
	var same := not m.bundle_body.wear("no_such_body")
	for i in m.skeleton.get_bone_count():
		same = same and m.skeleton.get_bone_rest(i) == before[i]
	_check(same and m.bundle_body.key == "" and m.skeleton.motion_scale == 1.0, "a body that cannot load: false, the skeleton as it was")
	m.free()
	var saved: Dictionary = Game.profile.duplicate(true)
	for id: String in ["neon", "royal", CharacterModel.LEGENDARY_ID, "blaze", "phantom", "strike"]:
		Game.profile.bundle = id
		Game._sanitize_profile()
		_check(String(Game.profile.bundle) == id, "a saved %s stays on" % id)
	Game.profile.bundle = "blaze_v2"
	Game._sanitize_profile()
	_check(String(Game.profile.bundle) == "default", "a saved outfit this game does not know becomes ROOKIE")
	Game.profile = saved
	_check(String(CharacterModel.bundle_info("strike").name) == "GOLD STRIKE" and String(CharacterModel.bundle_info("strike_x").id) == "default",
		"a card from another phone: a known new outfit by its name, an unknown one as ROOKIE")


## Every outfit on a fighter: one with a body of its own wears it, every hit zone sized as ROOKIE's;
## in the idle, the crouch and the prone (each posed through the model's AnimationTree) the head zone
## fits the head by tests/head_share_check.gd's rule, measured its way.
func _hit_zones() -> void:
	var rookie := Fighter.new()
	t.add_child(rookie)
	rookie.setup_fighter("default", Weapons.DEFAULT_PICK)
	for info: Dictionary in CharacterModel.BUNDLE_INFO:
		var id := String(info.id)
		var f := Fighter.new()
		t.add_child(f)
		f.setup_fighter(id, Weapons.DEFAULT_PICK)
		var m := f.model
		if id in body_ids():
			var mi := m.bundle_body.mesh_instance() if m.bundle_body else null
			_check(mi != null, "%s: the fighter wears its body" % id)
			if mi == null:
				f.free()
				continue
			# every zone sized as ROOKIE's (his bones: the body is fitted onto them)
			var worst := 0.0
			var worst_at := ""
			for key: String in Fighter.HITBOX_DEFS:
				var a := (f.get_node_or_null(NodePath("HB_" + key)) as Area3D).get_child(0) as CollisionShape3D
				var b := (rookie.get_node_or_null(NodePath("HB_" + key)) as Area3D).get_child(0) as CollisionShape3D
				var da := Vector2(a.shape.get("radius"), a.shape.get("height") if a.shape is CapsuleShape3D else 0.0)
				var db := Vector2(b.shape.get("radius"), b.shape.get("height") if b.shape is CapsuleShape3D else 0.0)
				if da.distance_to(db) > worst or worst_at == "":
					worst = maxf(worst, da.distance_to(db))
					worst_at = key
			_check(worst < 0.001, "%s: its %d hit zones sized as ROOKIE's (worst %.4f m off, %s)" % [id, Fighter.HITBOX_DEFS.size(), worst, worst_at])
		for st: Array in [[Fighter.Stance.STAND, "idle"], [Fighter.Stance.CROUCH, "crouch"], [Fighter.Stance.PRONE, "prone"]]:
			f.set_stance(st[0], true)
			for i in 40:
				m.update_locomotion(Vector2.ZERO, st[0], true, 0.05)
				m.tree.advance(0.05)
			var fit: Dictionary = HeadShare.head_fit(f)
			var n := int(fit.get("n", 0))
			var r := float(fit.get("r", Fighter.HEAD_RADIUS))
			var lo := float(fit.get("lo", INF))
			var hi := float(fit.get("hi", -INF))
			var half := float(fit.get("half", 0.0))
			var what := "%s %s: %d vertices of %s on the head bone" % [id, st[1], n, "its body" if fit.get("body", false) else "skin and hair"]
			_check(n > HeadShare.FIT_MIN_VERTICES and HeadShare.fits_ends(r, lo, hi),
				"%s; the head zone from the chin to the crown (ends %+.4f, %+.4f m off, at most %.2f)" % [what, -r - lo, r - hi, HeadShare.FIT_END_M])
			_check(n > HeadShare.FIT_MIN_VERTICES and HeadShare.fits_width(r, half),
				"%s; the head zone at most %.2f m wider than the head on a side (%.3f m)" % [what, HeadShare.FIT_SPARE_M, r - half])
		f.free()
	rookie.free()


func _outline() -> void:
	var foe := CharacterModel.new()
	t.add_child(foe)
	foe.setup("blaze", false)
	foe.set_outline(true)
	var bm := foe.bundle_body.mesh_instance().get_surface_override_material(0) as BaseMaterial3D
	_check(bm.stencil_mode == BaseMaterial3D.STENCIL_MODE_CUSTOM and bm.next_pass == CharacterModel.outline_material(),
		"an enemy in a body: the outline's stencil and hull on it")
	foe.apply_bundle(CharacterModel.LEGENDARY_ID)
	var bm2 := foe.bundle_body.mesh_instance().get_surface_override_material(0) as BaseMaterial3D
	_check(bm2.stencil_mode == BaseMaterial3D.STENCIL_MODE_CUSTOM and bm2.next_pass == CharacterModel.outline_material(),
		"a body put on an outlined enemy later takes the outline too")
	foe.set_outline(false)
	_check(bm2.stencil_mode == BaseMaterial3D.STENCIL_MODE_DISABLED and bm2.next_pass == null, "the outline off: neither")
	var mate := CharacterModel.new()
	t.add_child(mate)
	mate.setup("blaze", false)
	var mm := mate.bundle_body.mesh_instance().get_surface_override_material(0) as BaseMaterial3D
	_check(mm.stencil_mode == BaseMaterial3D.STENCIL_MODE_DISABLED and mm.next_pass == null and mm != bm,
		"a teammate in the same body: no outline, a material of his own")
	foe.free()
	mate.free()


## The boot's warm-up with the player in ROOKIE and in NIGHT ALPHA, on LOW and MEDIUM.
func _warmup() -> void:
	var saved_settings: Dictionary = Game.settings.duplicate(true)
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	var saved_kept: Array = ShaderWarmup.kept.duplicate()
	for c: Array in [[0, "default"], [2, "default"], [1, CharacterModel.LEGENDARY_ID]]:
		Game.settings.graphics = c[0]
		Game.profile.bundle = c[1]
		ShaderWarmup.kept.clear()
		var w := ShaderWarmup.new()
		t.add_child(w)
		var other := CharacterModel.new()
		t.add_child(other)
		other.setup("phantom", false)
		w.finish()
		var other_mat := other.bundle_body.mesh_instance().get_surface_override_material(0) as StandardMaterial3D
		_check(other_mat.albedo_texture != null, "a fighter in a body outside the warm-up keeps its map (%s)" % str(c))
		other.free()
		var kinds := {}
		var maps := []
		var hero_lit := []
		for m: Variant in ShaderWarmup.kept:
			if not (m is StandardMaterial3D and String((m as StandardMaterial3D).resource_name).begins_with("M_Char_")):
				continue
			var sm := m as StandardMaterial3D
			var kind := ("hero" if sm.normal_enabled else "open" if sm.cull_mode == BaseMaterial3D.CULL_DISABLED else "?") \
				+ ("+outline" if sm.next_pass != null else "")
			kinds[kind] = true
			for tx: Texture2D in [sm.albedo_texture, sm.normal_texture, sm.roughness_texture, sm.metallic_texture, sm.emission_texture]:
				if tx:
					maps.append(tx.resource_path.get_file())
			if String(sm.resource_name) == "M_Char_hero_75":
				hero_lit.append(sm.emission_enabled)
		var want := ["hero", "hero+outline", "open", "open+outline"]
		_check(want.all(func(k: String) -> bool: return kinds.has(k)), "the warm-up keeps the bodies' shaders, plain and outlined (%s: %s)" % [str(c), str(kinds.keys())])
		_check(maps.is_empty(), "the warm-up keeps none of the bodies' maps (%s): %s" % [str(c), str(maps)])
		var lit: bool = int(c[0]) >= 1
		_check(not hero_lit.is_empty() and hero_lit.all(func(x: bool) -> bool: return x == lit),
			"the warm-up's NIGHT ALPHA body %s (%s: %s)" % ["lit: its glow's shader warmed" if lit else "unlit", str(c), str(hero_lit)])
		w.free()
	ShaderWarmup.kept = saved_kept
	Game.settings = saved_settings
	Game.profile = saved_profile
	# the weak cache: a body's data, and its maps, go with the last model wearing it
	var a := CharacterModel.new()
	t.add_child(a)
	a.setup("strike", false)
	var b := CharacterModel.new()
	t.add_child(b)
	b.setup("strike", false)
	_check(a.bundle_body.data == b.bundle_body.data and a.bundle_body.data.mesh == (b.bundle_body.mesh_instance() as MeshInstance3D).mesh,
		"two models in one body share its mesh and data")
	var map_path := (a.bundle_body.data.material as StandardMaterial3D).albedo_texture.resource_path
	a.free()
	_check(BundleBody.load_data("yellow") != null and (BundleBody._cache["yellow"] as WeakRef).get_ref() != null, "kept while one model still wears it")
	b.free()
	_check((BundleBody._cache["yellow"] as WeakRef).get_ref() == null and not ResourceLoader.has_cached(map_path),
		"gone with the last one, its map too (%s)" % map_path.get_file())


func _lobby() -> void:
	var saved: Dictionary = Game.settings.duplicate(true)
	Game.settings.graphics = 2
	Game.settings.visual_effects = true
	var lobby := Lobby.new()
	var hero := CharacterModel.new()
	t.add_child(hero)
	hero.setup("default", false)
	lobby.model = hero
	lobby.podium_edge = MeshInstance3D.new()
	lobby.podium_edge.material_override = StandardMaterial3D.new()
	lobby.podium_pool = MeshInstance3D.new()
	lobby.podium_pool.material_override = StandardMaterial3D.new()
	lobby.wear(CharacterModel.LEGENDARY_ID)
	_check(hero.bundle_body != null and hero.bundle_body.key == "hero_75" and lobby.aura != null and lobby.aura.visible,
		"the lobby's hero in NIGHT ALPHA: the Meshy hero with its aura")
	lobby.wear("phantom")
	_check(hero.bundle_body.key == "purple" and not lobby.aura.visible, "in VOID PHANTOM: its body, no aura")
	# line-up members beside him: their own bodies, no shadow; the hero's material where they wear his
	for id: String in ["blaze", "phantom", "strike", "neon"]:
		var cm := CharacterModel.new()
		t.add_child(cm)
		cm.setup(id, false)
		var own := cm.bundle_body.mesh_instance().get_surface_override_material(0) if cm.bundle_body and cm.bundle_body.key != "" else null
		lobby._share_looks(cm)
		var mi := cm.bundle_body.mesh_instance() if cm.bundle_body else null
		if id == "neon":
			_check(mi == null and cm.meshes.has("Outfit_neon_Jacket"), "a NEON STRIKER member beside him: his outfit, no body")
		elif id == "phantom":
			_check(mi != null and mi.get_surface_override_material(0) == hero.bundle_body.mesh_instance().get_surface_override_material(0)
				and mi.cast_shadow == GeometryInstance3D.SHADOW_CASTING_SETTING_OFF, "a member in the hero's body shares his material, casts no shadow")
		else:
			_check(mi != null and mi.visible and mi.get_surface_override_material(0) == own
				and mi.cast_shadow == GeometryInstance3D.SHADOW_CASTING_SETTING_OFF, "a %s member: his own body and material, no shadow" % id)
		cm.free()
	lobby.podium_edge.free()
	lobby.podium_pool.free()
	lobby.friends.lan.friends = null    # (the lobby breaks this cycle in _exit_tree; this one was never in the tree)
	lobby.free()
	hero.free()
	Game.settings = saved


func _detail() -> void:
	var saved: Dictionary = Game.settings.duplicate(true)
	var far := BundleBody.FAR_LOD_BIAS
	_check(far > 0.0 and far < 1.0, "a far body's LOD bias steps down sooner than the engine's (%.2f)" % far)
	for g in [0, 1, 2]:
		Game.settings.graphics = g
		var want := far if g <= 1 else 1.0
		var bot := Fighter.new()
		t.add_child(bot)
		bot.setup_fighter("blaze", Weapons.DEFAULT_PICK)
		var mi := bot.model.bundle_body.mesh_instance() if bot.model.bundle_body else null
		_check(mi != null and is_equal_approx(mi.lod_bias, want),
			"graphics %d: another fighter's body at LOD bias %.2f (%.2f)" % [g, want, mi.lod_bias if mi else -1.0])
		var me := Player.new()
		t.add_child(me)
		me.setup_fighter("phantom", Weapons.DEFAULT_PICK)
		var mine := me.model.bundle_body.mesh_instance() if me.model.bundle_body else null
		_check(mine != null and is_equal_approx(mine.lod_bias, 1.0), "graphics %d: the player's own body at full detail" % g)
		var shown := CharacterModel.new()
		t.add_child(shown)
		shown.setup("strike", false)
		var lobby_mi := shown.bundle_body.mesh_instance() if shown.bundle_body else null
		_check(lobby_mi != null and is_equal_approx(lobby_mi.lod_bias, 1.0), "graphics %d: a lobby's model in a body at full detail" % g)
		# a body put on later (an opponent's outfit heard late) takes the bias as well
		bot.model.apply_bundle("default")
		bot.model.apply_bundle(CharacterModel.LEGENDARY_ID)
		var later := bot.model.bundle_body.mesh_instance()
		_check(later != null and is_equal_approx(later.lod_bias, want), "graphics %d: a body put on later at %.2f too" % [g, want])
		bot.free()
		me.free()
		shown.free()
	# the graphics level changed mid-match (Arena.apply_graphics): the bias follows
	Game.settings.graphics = 2
	var foe := Fighter.new()
	t.add_child(foe)
	foe.setup_fighter("strike", Weapons.DEFAULT_PICK)
	var fm := foe.model.bundle_body.mesh_instance()
	var before := fm.lod_bias
	Game.settings.graphics = 0
	foe.model.bundle_body.update_detail()
	_check(is_equal_approx(before, 1.0) and is_equal_approx(fm.lod_bias, far), "HIGH then LOW mid-match: full detail, then %.2f" % far)
	Game.settings.graphics = 2
	foe.model.bundle_body.update_detail()
	_check(is_equal_approx(fm.lod_bias, 1.0), "and back on HIGH: full detail again")
	foe.free()
	Game.settings = saved


## The trim's glow (manifest "glow": tools/character/meshy_glow.py): NIGHT ALPHA's body alone glows
## (its cyan lines; the other bodies' trims are panels, not lines), lit on MEDIUM and up as the
## outfits' glow (CharacterModel.glow_wanted), its map loaded only then: on LOW the body is unlit and
## its map not loaded at all; a graphics change (CharacterModel.set_glow) lights it or puts it out,
## the map going with it, whatever the model wore before.
func _glow() -> void:
	var saved: Dictionary = Game.settings.duplicate(true)
	var lit := ""
	for e: Variant in BundleBody.manifest().get("characters", []):
		var d := e as Dictionary
		if not d.has("glow"):
			continue
		_check(lit == "", "one body glows (%s, %s)" % [lit, String(d.key)])
		lit = String(d.key)
		var g := d.glow as Dictionary
		var path := BundleBody.DIR + String(g.get("file", ""))
		_check(ResourceLoader.exists(path) and int(g.get("px", 0)) == 1024 and float(g.get("energy", 0.0)) > 0.5,
			"%s: its glow map %s, 1024 px, an energy (%s)" % [lit, path.get_file(), str(g)])
		var cfg := ConfigFile.new()
		var ok := cfg.load(path + ".import") == OK
		_check(ok and int(cfg.get_value("params", "compress/mode", 0)) == 2 and bool(cfg.get_value("params", "mipmaps/generate", false))
			and int(cfg.get_value("params", "compress/normal_map", 0)) != 1, "%s: the glow map imported VRAM compressed with mipmaps" % lit)
	_check(lit == "hero_75", "NIGHT ALPHA's body is the one that glows (%s)" % lit)
	var hero_glow := BundleBody.entry("hero_75").get("glow", {}) as Dictionary
	var glow_path := BundleBody.DIR + String(hero_glow.get("file", "?"))
	for g in [0, 1, 2]:
		Game.settings.graphics = g
		var on: bool = g >= 1
		var hero := CharacterModel.new()
		t.add_child(hero)
		hero.setup(CharacterModel.LEGENDARY_ID, false)
		var m := hero.bundle_body.mesh_instance().get_surface_override_material(0) as StandardMaterial3D
		_check(m.emission_enabled == on and (m.emission_texture != null) == on,
			"graphics %d: NIGHT ALPHA's body %s" % [g, "lit, its glow map on" if on else "unlit, no glow map"])
		if on:
			_check(m.emission_texture != null and m.emission_texture.resource_path == glow_path
				and m.emission_operator == BaseMaterial3D.EMISSION_OP_MULTIPLY
				and m.emission == Color.WHITE and is_equal_approx(m.emission_energy_multiplier, float(hero_glow.get("energy", 0.0))),
				"graphics %d: the trim in its own colour at the manifest's energy" % g)
		else:
			_check(not ResourceLoader.has_cached(glow_path), "graphics 0: the glow map not even loaded")
		var other := CharacterModel.new()
		t.add_child(other)
		other.setup("blaze", false)
		var om := other.bundle_body.mesh_instance().get_surface_override_material(0) as StandardMaterial3D
		_check(not om.emission_enabled and om.emission_texture == null, "graphics %d: BLAZE RUNNER's body does not glow" % g)
		other.set_glow(true)
		_check(not om.emission_enabled, "graphics %d: nor once glow is wanted (no glow map)" % g)
		other.free()
		# the level changes (the lobby, Arena.apply_graphics): CharacterModel.set_glow
		hero.set_glow(not on)
		_check(m.emission_enabled == (not on) and (m.emission_texture != null) == (not on),
			"graphics %d, then %s: the glow follows" % [g, "MEDIUM" if not on else "LOW"])
		hero.set_glow(on)
		_check(m.emission_enabled == on and (m.emission_texture != null) == on, "graphics %d: and back" % g)
		hero.free()
	_check(not ResourceLoader.has_cached(glow_path), "the glow map gone with the last model lit")
	# a model in another outfit first (its own glow state), then NIGHT ALPHA on LOW, then MEDIUM
	Game.settings.graphics = 1
	var cm := CharacterModel.new()
	t.add_child(cm)
	cm.setup("royal", false)
	Game.settings.graphics = 0
	cm.apply_bundle(CharacterModel.LEGENDARY_ID)
	var cmm := cm.bundle_body.mesh_instance().get_surface_override_material(0) as StandardMaterial3D
	_check(not cmm.emission_enabled, "NIGHT ALPHA put on on LOW: unlit")
	Game.settings.graphics = 1
	cm.set_glow(true)
	_check(cmm.emission_enabled and cmm.emission_texture != null, "then MEDIUM: lit")
	cm.free()
	Game.settings = saved


## The phone's package: every Android preset (export_presets.cfg) exports all resources (the
## bodies' GLBs and maps, and their manifest: a JSON file is a resource, so it ships with them, as a
## pack exported with --export-pack "Android" shows) and its exclude_filter leaves none of the bodies'
## files out (without the manifest no body loads on a phone: every bundle with one back on its outfit
## in character.glb). Godot matches each filter as here (EditorExportPlatform: a case-blind wildcard
## match of the path, with or without res://).
func _export() -> void:
	var cfg := ConfigFile.new()
	_check(cfg.load("res://export_presets.cfg") == OK, "export_presets.cfg reads")
	var files: Array[String] = [BundleBody.MANIFEST]
	for e: Variant in BundleBody.manifest().get("characters", []):
		var d := e as Dictionary
		files.append(BundleBody.DIR + String(d.get("file", "")))
		for m: Variant in (d.get("textures", {}) as Dictionary).values():
			files.append(BundleBody.DIR + String(m))
		if d.has("glow"):
			files.append(BundleBody.DIR + String((d.glow as Dictionary).get("file", "")))
	var presets := 0
	for s: String in cfg.get_sections():
		if not s.begins_with("preset.") or s.ends_with(".options") or String(cfg.get_value(s, "platform", "")) != "Android":
			continue
		presets += 1
		var preset := String(cfg.get_value(s, "name", s))
		var exclude := String(cfg.get_value(s, "exclude_filter", "")).split(",", false)
		_check(String(cfg.get_value(s, "export_filter", "")) == "all_resources", "%s exports all resources (the bodies' files among them)" % preset)
		var out: Array[String] = []
		for f in files:
			if _filtered(f, exclude):
				out.append(f.get_file())
		_check(out.is_empty(), "%s leaves none of the bodies' %d files out: %s" % [preset, files.size(), str(out)])
	_check(presets >= 3, "the Android presets checked (%d)" % presets)


## Whether a filter of the export's list matches a path (with or without res://, case-blind).
static func _filtered(path: String, filters: PackedStringArray) -> bool:
	var bare := path.trim_prefix("res://")
	for f: String in filters:
		var p := f.strip_edges()
		if p != "" and (path.matchn(p) or bare.matchn(p)):
			return true
	return false
