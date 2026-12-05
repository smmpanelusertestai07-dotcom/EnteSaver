extends RefCounted
## Unit tests of the hero's 1.14 body (tools/character: a slimmer, taller-looking build, a new face and
## hair), run from tests/run_tests.gd. The body players see changed; the gameplay did not:
## - THE SKELETON IS LOCKED: every bone of character.glb rests where it did in 1.12 and 1.13 (the rig
##   is fitted to char_config.RIG_MACRO; build_stage_b.remap_to_rig moves the new body and every
##   outfit onto it). The hit zones follow the bones (scripts/fighter.gd HITBOX_DEFS), the camera and
##   the aim hang on them too, so old and new phones, which meet online, agree on every hit.
##   Checked to 0.5 mm, the right side the mirror of the left.
## - the gameplay clips (idle, run, crouch, jump) keep their keys: length, key count and a weighted
##   sum of every key's value as in 1.13;
## - the ROOKIE tee is grown TEE_GROW_M over the shorts' waistband (CharacterModel._fix_materials);
## - the hair (tools/character/make_hair.py): one opaque, single-sided mass on the head bone alone,
##   its top within reach of the head zone, little sheen (CharacterModel.HAIR_SPECULAR), hidden under
##   the cap and the helmet;
## - the lobby's light on his face (Lobby.face_light): soft, shadowless, on the hero's face on the
##   podium and on the line-up's platform, the members' faces outside it;
## - SHADOW OPS' sweater round the slimmer neck: its collar overlaps the head's lowest edge all round
##   the back of the neck (the torso is hidden under it: a gap there showed the sky);
## - the manifest records the licence of the base mesh, the skin and the eyes;
## - STAND TALL (CharacterModel.STANCE, the lobby's own pose, the owner's concept), measured on the
##   skeleton through its loop: the feet wider than the hips with the toes out, the knees and the
##   elbows soft, the hands away from the thighs, the head level, a seamless loop that breathes and
##   shifts the weight a little and never jumps.

const GLB := "res://assets/character/character.glb"
const EPS_M := 0.0005

## Rest positions in the skeleton's space (m, the model facing +Z): the centre bones and the left
## side (x > 0); each "_l" bone has an "_r" twin at -x.
const REST := {
	"root": Vector3(0.0, 0.0003, 0.0), "pelvis": Vector3(0.0, 0.9725, 0.0037),
	"spine_01": Vector3(0.0, 1.0597, -0.0287), "spine_02": Vector3(0.0, 1.1228, -0.0191),
	"spine_03": Vector3(0.0, 1.1854, -0.0276), "neck_01": Vector3(0.0, 1.5365, 0.0121),
	"head": Vector3(0.0, 1.6353, 0.0473),
	"clavicle_l": Vector3(0.0234, 1.4604, 0.0246), "upperarm_l": Vector3(0.2281, 1.4314, 0.0189),
	"lowerarm_l": Vector3(0.4012, 1.2342, 0.0176), "hand_l": Vector3(0.5383, 1.1031, 0.2127),
	"index_01_l": Vector3(0.5692, 1.0613, 0.3207), "index_02_l": Vector3(0.5728, 1.0451, 0.3447),
	"index_03_l": Vector3(0.5723, 1.0274, 0.3640), "middle_01_l": Vector3(0.5875, 1.0481, 0.3014),
	"middle_02_l": Vector3(0.5957, 1.0197, 0.3255), "middle_03_l": Vector3(0.5987, 0.9965, 0.3455),
	"pinky_01_l": Vector3(0.5977, 1.0283, 0.2607), "pinky_02_l": Vector3(0.6044, 1.0073, 0.2701),
	"pinky_03_l": Vector3(0.6065, 0.9913, 0.2771), "ring_01_l": Vector3(0.5961, 1.0390, 0.2823),
	"ring_02_l": Vector3(0.6065, 1.0120, 0.2991), "ring_03_l": Vector3(0.6115, 0.9891, 0.3143),
	"thumb_01_l": Vector3(0.5395, 1.0962, 0.2627), "thumb_02_l": Vector3(0.5161, 1.0873, 0.2867),
	"thumb_03_l": Vector3(0.5020, 1.0731, 0.3225),
	"thigh_l": Vector3(0.1110, 0.9665, -0.0070), "calf_l": Vector3(0.1496, 0.5224, 0.0280),
	"foot_l": Vector3(0.2009, 0.0739, 0.0141), "ball_l": Vector3(0.2045, 0.0084, 0.1439),
}

## The gameplay clips of 1.13: [length (s), keys, weighted sum of the keys' values] (_fingerprint).
const CLIPS := {
	"idle": [2.0, 329, 1402.73600], "run_fwd": [0.7, 418, 1758.77358], "run_back": [0.7, 414, 1758.44867],
	"run_left": [0.7, 392, 1683.79097], "run_right": [0.7, 391, 1674.27174],
	"crouch_idle": [2.0, 210, 882.28978], "crouch_fwd": [1.0, 515, 2081.68471], "jump": [0.6, 311, 1337.21619],
}

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._skeleton_and_clips()
	me._tee()
	me._hair()
	me._shadow_collar()
	me._licences()
	me._face_light()
	me._stance()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _skeleton_and_clips() -> void:
	# a copy of its own: CharacterModel._fix_base_toes edits the cached clips (the toes in heel-up
	# frames) once a model is set up, the same on every phone; this compares the file's keys
	var ps := ResourceLoader.load(GLB, "", ResourceLoader.CACHE_MODE_IGNORE) as PackedScene
	_check(ps != null, "character.glb loads")
	if ps == null:
		return
	var root := ps.instantiate()
	var skels := root.find_children("*", "Skeleton3D", true, false)
	var players := root.find_children("*", "AnimationPlayer", true, false)
	_check(skels.size() == 1 and players.size() == 1, "one skeleton, one animation player")
	if skels.size() != 1 or players.size() != 1:
		root.free()
		return
	var sk: Skeleton3D = skels[0]
	_check(sk.get_bone_count() == 53, "53 bones, as in 1.13 (got %d)" % sk.get_bone_count())
	var want := {}
	for n: String in REST:
		want[n] = REST[n]
		if n.ends_with("_l"):
			var v: Vector3 = REST[n]
			want[n.trim_suffix("_l") + "_r"] = Vector3(-v.x, v.y, v.z)
	var bad: Array[String] = []
	for n: String in want:
		var i := sk.find_bone(n)
		if i < 0:
			bad.append(n + " missing")
			continue
		var got := sk.get_bone_global_rest(i).origin
		if got.distance_to(want[n]) > EPS_M:
			bad.append("%s at %s, not %s" % [n, got, want[n]])
	_check(bad.is_empty() and want.size() == 53, "every bone rests where it did in 1.13 (%s)" % ", ".join(bad))
	var ap: AnimationPlayer = players[0]
	for clip: String in CLIPS:
		var c: Array = CLIPS[clip]
		var a := ap.get_animation(clip) if ap.has_animation(clip) else null
		var fp := _fingerprint(a) if a else Vector2(-1, -1)
		_check(a != null and absf(a.length - float(c[0])) < 0.001 and int(fp.x) == int(c[1])
			and absf(fp.y - float(c[2])) < 0.01,
			"the clip %s is 1.13's (length %.3f, keys %d, sum %.5f)" % [clip, a.length if a else -1.0, int(fp.x), fp.y])
	root.free()


## [number of keys, sum of |x| 1 + |y| 2 + |z| 3 + |w| 4 over rotation keys and |x| 5 + |y| 6 + |z| 7
## over position / scale keys]: any key moved by more than ~0.002 changes it.
static func _fingerprint(a: Animation) -> Vector2:
	var s := 0.0
	var keys := 0
	for ti in a.get_track_count():
		for k in a.track_get_key_count(ti):
			var v: Variant = a.track_get_key_value(ti, k)
			keys += 1
			if v is Quaternion:
				var q: Quaternion = v
				s += absf(q.x) + absf(q.y) * 2.0 + absf(q.z) * 3.0 + absf(q.w) * 4.0
			elif v is Vector3:
				var p: Vector3 = v
				s += absf(p.x) * 5.0 + absf(p.y) * 6.0 + absf(p.z) * 7.0
	return Vector2(keys, s)


func _tee() -> void:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("default", false)
	var tee: MeshInstance3D = m.meshes.get("Outfit_default_Top")
	var ok := tee != null and tee.get_surface_override_material_count() > 0
	if ok:
		for s in tee.get_surface_override_material_count():
			var sm := tee.get_surface_override_material(s) as StandardMaterial3D
			ok = ok and sm != null and sm.grow and is_equal_approx(sm.grow_amount, CharacterModel.TEE_GROW_M)
	_check(ok and CharacterModel.TEE_GROW_M > 0.0 and CharacterModel.TEE_GROW_M <= 0.008,
		"the ROOKIE tee is grown a few mm over the shorts (TEE_GROW_M)")
	m.free()


## The hair: drawn as an opaque, single-sided mass (no alpha-cut cards), every vertex on the head
## bone alone (it moves with the head, never with the neck or the hood), its top in the rest pose at
## most 2.5 cm over the head zone's (Fighter.HEAD_LIFT + HEAD_RADIUS over the head bone: a shot at the
## quiff counts where the zone is; tests/head_share_check.gd measures the posed head), within its
## triangle budget, dull (HAIR_SPECULAR, rough); hidden in the bundles with a cap or a helmet.
func _hair() -> void:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("default", false)
	var hair: MeshInstance3D = m.meshes.get("Hair_Default")
	_check(hair != null and hair.visible and hair.skin != null, "the hero wears his hair (Hair_Default) in ROOKIE")
	if hair == null or hair.skin == null:
		m.free()
		return
	var ok := hair.get_surface_override_material_count() > 0
	for s in hair.get_surface_override_material_count():
		var sm := hair.get_surface_override_material(s) as StandardMaterial3D
		ok = ok and sm != null and sm.transparency == BaseMaterial3D.TRANSPARENCY_DISABLED \
			and sm.cull_mode == BaseMaterial3D.CULL_BACK \
			and is_equal_approx(sm.metallic_specular, CharacterModel.HAIR_SPECULAR) and sm.roughness >= 0.75
	_check(ok and CharacterModel.HAIR_SPECULAR < 0.5,
		"the hair is opaque, single-sided and dull (HAIR_SPECULAR %.2f, rough)" % CharacterModel.HAIR_SPECULAR)
	var sk := m.skeleton
	var head := sk.find_bone("head")
	var on_head := true
	var top := -INF
	var tris := 0
	for s in hair.mesh.get_surface_count():
		var arr := hair.mesh.surface_get_arrays(s)
		var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
		var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
		var weights: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
		var index: PackedInt32Array = arr[Mesh.ARRAY_INDEX]
		tris += index.size() / 3 if not index.is_empty() else verts.size() / 3
		var per := bones.size() / maxi(verts.size(), 1)
		if per == 0:
			on_head = false
			continue
		for v in verts.size():
			var bind := bones[v * per]
			var bone := hair.skin.get_bind_bone(bind)
			if bone < 0:
				bone = sk.find_bone(hair.skin.get_bind_name(bind))
			on_head = on_head and bone == head and weights[v * per] > 0.999
			top = maxf(top, (sk.get_bone_global_rest(bone) * hair.skin.get_bind_pose(bind) * verts[v]).y)
	_check(on_head, "every vertex of the hair is on the head bone alone")
	var zone_top := sk.get_bone_global_rest(head).origin.y + Fighter.HEAD_LIFT + Fighter.HEAD_RADIUS
	_check(top > zone_top and top <= zone_top + 0.025,
		"the hair's top (rest %.4f m) is at most 2.5 cm over the head zone's (%.4f m)" % [top, zone_top])
	_check(tris > 500 and tris <= 3500, "the hair keeps to its budget (%d triangles, at most 3500)" % tris)
	m.free()
	var hidden := {}
	for b: Dictionary in CharacterModel.manifest().get("bundles", []):
		if "Hair_Default" in b.get("hide", []):
			hidden[String(b.get("id", ""))] = true
	_check(hidden.has("desert") and hidden.has("shadow") and not hidden.has("default") and not hidden.has("wolf"),
		"the hair is hidden under the cap (DESERT FOX) and the helmet (SHADOW OPS) only (%s)" % ", ".join(hidden.keys()))


## SHADOW OPS' sweater round the slimmer neck (build_stage_b.SH_COLLAR): seen from behind, in every
## direction from 30 deg either side of the back, its collar rises over the head's lowest edge
## (Body_Torso is hidden under the sweater, so a gap between them showed the sky), by a centimetre
## at the middle of the back; around the neck's centre at the head's low edge.
func _shadow_collar() -> void:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("shadow", false)
	var head := _rest_verts(m, m.meshes.get("Body_Head"))
	var top := _rest_verts(m, m.meshes.get("Outfit_shadow_Top"))
	var c := Vector2.ZERO
	var nc := 0
	for p in head:
		if p.y > 1.50 and p.y < 1.56:
			c += Vector2(p.x, p.z)
			nc += 1
	_check(nc > 0 and top.size() > 0, "SHADOW OPS: the head and the sweater are there")
	if nc == 0 or top.is_empty():
		m.free()
		return
	c /= nc
	var worst := INF
	var back := 0.0
	var parts: Array[String] = []
	for deg: int in [150, 165, 180, 195, 210]:
		var a := deg_to_rad(float(deg))
		var head_low := INF
		var collar := -INF
		for p in head:
			var d := Vector2(p.x, p.z) - c
			if p.y < 1.65 and absf(angle_difference(atan2(d.x, d.y), a)) < deg_to_rad(7.5):
				head_low = minf(head_low, p.y)
		for p in top:
			var d := Vector2(p.x, p.z) - c
			if p.y > 1.35 and d.length() < 0.2 and absf(angle_difference(atan2(d.x, d.y), a)) < deg_to_rad(7.5):
				collar = maxf(collar, p.y)
		var over := collar - head_low
		worst = minf(worst, over)
		if deg == 180:
			back = over
		parts.append("%d: %+.1f" % [deg, over * 100.0])
	m.free()
	_check(worst > 0.003 and back > 0.008,
		"SHADOW OPS' collar rises over the head's edge round the back of the neck (cm: %s)" % ", ".join(parts))


## The manifest's notes record the licence of the pieces every outfit wears: the base mesh and its
## targets, the skin and the eyes (MakeHuman system assets, CC0 1.0).
func _licences() -> void:
	var found := false
	for n: String in CharacterModel.manifest().get("notes", []):
		found = found or (n.contains("MPFB 2.0.18") and n.contains("young_caucasian_male") and n.contains("brown_eye.png")
			and n.contains("CC0 1.0"))
	_check(found, "the manifest records the base mesh's, the skin's and the eyes' licence (CC0 1.0)")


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


## The lobby's light on the hero's face: soft (under the key's 2.5) and shadowless, his face on the
## podium and on the line-up's platform inside its cone and in range, the members' faces outside.
func _face_light() -> void:
	var l := Lobby.face_light()
	var face := 1.63
	# within frac of the cone's half-angle (the hero: well inside, clear of its soft edge)
	var inside := func(p: Vector3, frac: float) -> bool:
		var to := p - l.position
		return to.length() < l.spot_range and rad_to_deg((-l.basis.z).angle_to(to)) < l.spot_angle * frac
	_check(not l.shadow_enabled and l.light_energy > 0.0 and l.light_energy <= 1.0,
		"the face light is soft and casts no shadow (energy %.2f)" % l.light_energy)
	_check(inside.call(Vector3(0.0, Lobby.PODIUM_TOP + face, 0.0), 0.8)
		and inside.call(Vector3(0.0, Lobby.LINEUP_TOP + face, 0.0), 0.8),
		"the face light is on the hero's face, on the podium and on the line-up's platform")
	var members_out := true
	for spot: Vector3 in Lobby.MEMBER_SPOTS:
		members_out = members_out and not inside.call(spot + Vector3(0.0, face * Lobby.MEMBER_SCALE, 0.0), 1.0)
	_check(members_out, "the line-up's members stand outside the face light")
	l.free()


## STAND TALL on the skeleton (the model's space: facing +Z, his left at +x), sampled through its loop.
func _stance() -> void:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("default", false)
	var a := m.anim.get_animation(CharacterModel.STANCE) if m.anim and m.anim.has_animation(CharacterModel.STANCE) else null
	_check(a != null and absf(a.length - 6.0) < 0.05 and a.loop_mode == Animation.LOOP_LINEAR,
		"STAND TALL is a 6 s loop (%s)" % (str(a.length) if a else "missing"))
	if a == null:
		m.free()
		return
	var sk := m.skeleton
	m.tree.active = false
	m.anim.play(CharacterModel.STANCE)
	var bone := func(bn: String) -> Transform3D:
		return sk.get_bone_global_pose(sk.find_bone(bn))
	var bend := func(p0: Vector3, p1: Vector3, p2: Vector3) -> float:
		return rad_to_deg((p1 - p0).angle_to(p2 - p1))
	var knees := Vector2(INF, -INF)
	var elbows := Vector2(INF, -INF)
	var hands := Vector2(INF, -INF)
	var feet_ok := true
	var level := 0.0
	var chest := Vector2(INF, -INF)
	var pelvis := Vector2(INF, -INF)
	var jump := 0.0
	var first := {}
	var last := {}
	var prev := {}
	var names := ["pelvis", "upperarm_l", "head", "hand_l", "hand_r", "foot_l", "foot_r", "lowerarm_l", "lowerarm_r"]
	var n := int(round(a.length * 30.0))
	for f in n + 1:
		m.anim.seek(f / 30.0, true)
		var now := {}
		for b: String in names:
			now[b] = (bone.call(b) as Transform3D).origin
		if f == 0:
			first = now
		last = now
		if not prev.is_empty():
			for b: String in names:
				jump = maxf(jump, (now[b] as Vector3).distance_to(prev[b]))
		prev = now
		chest = Vector2(minf(chest.x, (now.upperarm_l as Vector3).y), maxf(chest.y, (now.upperarm_l as Vector3).y))
		pelvis = Vector2(minf(pelvis.x, (now.pelvis as Vector3).x), maxf(pelvis.y, (now.pelvis as Vector3).x))
		for s: String in ["l", "r"]:
			var side := 1.0 if s == "l" else -1.0
			var hip: Vector3 = (bone.call("thigh_" + s) as Transform3D).origin
			var knee: Vector3 = (bone.call("calf_" + s) as Transform3D).origin
			var ankle: Vector3 = (bone.call("foot_" + s) as Transform3D).origin
			var ball: Vector3 = (bone.call("ball_" + s) as Transform3D).origin
			var sh: Vector3 = (bone.call("upperarm_" + s) as Transform3D).origin
			var el: Vector3 = (bone.call("lowerarm_" + s) as Transform3D).origin
			var wr: Vector3 = (bone.call("hand_" + s) as Transform3D).origin
			var kb: float = bend.call(hip, knee, ankle)
			var eb: float = bend.call(sh, el, wr)
			knees = Vector2(minf(knees.x, kb), maxf(knees.y, kb))
			elbows = Vector2(minf(elbows.x, eb), maxf(elbows.y, eb))
			# the hand's distance from the thigh's line, at its own height
			var k := clampf((wr - hip).dot(knee - hip) / (knee - hip).length_squared(), 0.0, 1.0)
			var gap := wr.distance_to(hip + (knee - hip) * k)
			hands = Vector2(minf(hands.x, gap), maxf(hands.y, gap))
			var toe := Vector2(ball.x - ankle.x, ball.z - ankle.z)
			var out := rad_to_deg(atan2(toe.x * side, toe.y))
			feet_ok = feet_ok and ankle.x * side > hip.x * side + 0.03 and out > 4.0 and out < 22.0
		var hb := bone.call("head") as Transform3D
		level = maxf(level, rad_to_deg(hb.basis.y.normalized().angle_to(Vector3.UP)))
	var hips: float = (bone.call("thigh_l") as Transform3D).origin.x - (bone.call("thigh_r") as Transform3D).origin.x
	var ankles: float = (first.foot_l as Vector3).x - (first.foot_r as Vector3).x
	_check(feet_ok and ankles > hips * 1.2 and ankles < hips * 1.9,
		"STAND TALL: the feet wider than the hips (ankles %.2f m apart, the hips %.2f m), the toes turned out" % [ankles, hips])
	_check(knees.x >= 1.5 and knees.y <= 12.0, "STAND TALL: the knees straight, not locked (%.1f to %.1f deg)" % [knees.x, knees.y])
	_check(elbows.x >= 8.0 and elbows.y <= 25.0, "STAND TALL: the elbows soft (%.1f to %.1f deg)" % [elbows.x, elbows.y])
	_check(hands.x >= 0.15 and hands.y <= 0.27,
		"STAND TALL: the hands hang a little away from the thighs (%.2f to %.2f m from the thigh's line)" % [hands.x, hands.y])
	_check(level <= 4.0, "STAND TALL: the head level (at most %.1f deg off the upright)" % level)
	var seam := 0.0
	for b: String in names:
		seam = maxf(seam, (first[b] as Vector3).distance_to(last[b]))
	_check(seam < 0.001 and jump < 0.004,
		"STAND TALL: a seamless loop that never jumps (the ends %.4f m apart, at most %.4f m a frame)" % [seam, jump])
	_check(chest.y - chest.x >= 0.001 and chest.y - chest.x <= 0.015 and pelvis.y - pelvis.x >= 0.008 and pelvis.y - pelvis.x <= 0.025,
		"STAND TALL: he breathes and shifts his weight, a little (the shoulders rise %.1f mm, the pelvis %.1f mm to the sides)"
		% [(chest.y - chest.x) * 1000.0, (pelvis.y - pelvis.x) * 1000.0])
	m.free()
