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
##   its crown past the head zone by at most HeadShare.FIT_END_M (head_share_check.gd's own rule,
##   HeadShare.fits_crown, measured its way), little sheen (CharacterModel.HAIR_SPECULAR), hidden
##   under the cap and the helmet;
## - the lobby's light on his face (Lobby.face_light): soft, shadowless, on the hero's face on the
##   podium and on the line-up's platform, the members' faces outside it;
## - the neck under the collars of the outfits that hide the torso (SHADOW OPS, ROYAL GOLD): each
##   collar stands over the head part's lowest edge all round the neck, at rest and in STAND TALL
##   (a gap there showed the sky);
## - SHADOW OPS' sweater ends in a level hem across the back (no scrap of it hangs over the pants);
## - the manifest records the licence of the base mesh, the skin and the eyes;
## - STAND TALL (CharacterModel.STANCE, the lobby's own pose, the owner's concept), measured on the
##   skeleton through its loop: the feet wider than the hips with the toes out, the knees and the
##   elbows soft, the hands away from the thighs, the head level, a seamless loop that breathes and
##   shifts the weight a little and never jumps; the hands relaxed as in the concept, not claws: the
##   backs of the hands toward the front, the thumbs in along the index, the fingers loosely curled.

const GLB := "res://assets/character/character.glb"
const EPS_M := 0.0005
## The head's hit zone and the mesh's head: fits_crown, FIT_END_M the most the hair's crown may reach
## past it (tests/head_share_check.gd's one fit rule).
const HeadShare := preload("res://tests/head_share_check.gd")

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
	me._shadow_hem()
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
## bone alone (it moves with the head, never with the neck or the hood), its crown past the head's
## hit zone by at most HeadShare.FIT_END_M, measured as tests/head_share_check.gd measures every
## outfit on a fighter: from the zone's centre (Fighter.HEAD_LIFT up the head bone's up axis from
## the bone) along that axis, against Fighter.HEAD_RADIUS. The hair is rigid on the head bone, so the
## rest pose gives every pose's number. A shot at the quiff is a headshot only inside the zone, never
## at its top. Within its triangle budget, dull (HAIR_SPECULAR, rough); hidden in the bundles with a
## cap or a helmet.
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
	var head_rest := sk.get_bone_global_rest(head)
	var up := head_rest.basis.y.normalized()
	var centre := head_rest.origin + up * Fighter.HEAD_LIFT
	var on_head := true
	var crown := -INF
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
			var p := sk.get_bone_global_rest(bone) * hair.skin.get_bind_pose(bind) * verts[v]
			crown = maxf(crown, (p - centre).dot(up))
	_check(on_head, "every vertex of the hair is on the head bone alone")
	_check(crown > Fighter.HEAD_RADIUS and HeadShare.fits_crown(Fighter.HEAD_RADIUS, crown),
		"the hair's crown is past the head zone by at most %.3f m (%.4f m from the zone's centre along the head's up, radius %.3f m)"
		% [HeadShare.FIT_END_M, crown, Fighter.HEAD_RADIUS])
	_check(tris > 500 and tris <= 3500, "the hair keeps to its budget (%d triangles, at most 3500)" % tris)
	m.free()
	var hidden := {}
	for b: Dictionary in CharacterModel.manifest().get("bundles", []):
		if "Hair_Default" in b.get("hide", []):
			hidden[String(b.get("id", ""))] = true
	_check(hidden.has("desert") and hidden.has("shadow") and not hidden.has("default") and not hidden.has("wolf"),
		"the hair is hidden under the cap (DESERT FOX) and the helmet (SHADOW OPS) only (%s)" % ", ".join(hidden.keys()))


## The neck under the collars (build_stage_b.NECK_RING): an outfit that hides Body_Torso (SHADOW
## OPS, ROYAL GOLD) leaves only the head part's skin between its collar and the head, so the collar
## must stand over that part's lowest edge (the neck's open edge) all round the neck, or the sky
## shows through between them (1.14 review: up to 7 mm of it at the back of SHADOW OPS' neck). Over
## each edge vertex the collar's surface (points over its triangles round the neck, in the 3-degree
## slices round the neck's axis within two of the vertex's) reaches at least 3 mm higher: in the rest
## pose and through STAND TALL. TORSO_HIDDEN names each such outfit's collar garment.
const TORSO_HIDDEN := {"shadow": "Outfit_shadow_Top", "royal": "Outfit_royal_Suit"}


func _shadow_collar() -> void:
	var hiding: Array[String] = []
	for b: Dictionary in CharacterModel.manifest().get("bundles", []):
		if "Body_Torso" in b.get("hide", []):
			hiding.append(String(b.get("id", "")))
	hiding.sort()
	var known: Array[String] = []
	known.assign(TORSO_HIDDEN.keys())
	known.sort()
	_check(hiding == known, "the outfits that hide the torso are the ones measured here (%s)" % ", ".join(hiding))
	for id: String in TORSO_HIDDEN:
		var m := CharacterModel.new()
		t.add_child(m)
		m.setup(id, false)
		var head := m.meshes.get("Body_Head") as MeshInstance3D
		var top := m.meshes.get(TORSO_HIDDEN[id]) as MeshInstance3D
		_check(head != null and top != null and head.visible and top.visible, "%s: its head and its collar are worn" % id)
		if head == null or top == null:
			m.free()
			continue
		var loop := _neck_edge(m, head)
		var near := _near_neck(m, top)
		_check(loop.size() >= 20 and near.size() >= 30, "%s: the neck's edge (%d vertices) and the collar round it (%d triangles)"
			% [id, loop.size(), near.size() / 3])
		var worst := INF
		var where := ""
		m.tree.active = false
		for k in 4:
			var at := "rest"
			if k > 0:
				m.anim.play(CharacterModel.STANCE)
				m.anim.seek(1.5 * (k - 1), true)
				at = "STAND TALL %.1f s" % (1.5 * (k - 1))
			var gap := _collar_over_edge(m, head, loop, top, near, k == 0)
			if gap.x < worst:
				worst = gap.x
				where = "%s, %.0f deg round from the back" % [at, gap.y]
		_check(worst >= 0.003, "%s: the collar stands over the neck's edge all round (at least %.1f mm, the least at %s)"
			% [id, worst * 1000.0, where])
		m.free()


## The vertices (surface, index) of the mesh's open edge lowest down where it rests: the neck's, on
## Body_Head (its vertices welded where the seams split them).
func _neck_edge(m: CharacterModel, mi: MeshInstance3D) -> Array[Vector2i]:
	var rest := _rest_surfaces(m, mi)
	var key := {}
	var first: Array[Vector2i] = []
	var pos := PackedVector3Array()
	var edges := {}
	for s in rest.size():
		var verts := rest[s]
		var idx: PackedInt32Array = mi.mesh.surface_get_arrays(s)[Mesh.ARRAY_INDEX]
		var weld := PackedInt32Array()
		weld.resize(verts.size())
		for v in verts.size():
			var kk := Vector3i((verts[v] * 10000.0).round())
			if not key.has(kk):
				key[kk] = pos.size()
				pos.append(verts[v])
				first.append(Vector2i(s, v))
			weld[v] = key[kk]
		for i in range(0, idx.size(), 3):
			for e in 3:
				var a := weld[idx[i + e]]
				var b := weld[idx[i + (e + 1) % 3]]
				var ek := Vector2i(mini(a, b), maxi(a, b))
				edges[ek] = int(edges.get(ek, 0)) + 1
	var nxt := {}
	for ek: Vector2i in edges:
		if edges[ek] == 1:
			(nxt.get_or_add(ek.x, []) as Array).append(ek.y)
			(nxt.get_or_add(ek.y, []) as Array).append(ek.x)
	var seen := {}
	var best: Array[int] = []
	var best_y := INF
	for start: int in nxt:
		if seen.has(start):
			continue
		var comp: Array[int] = []
		var stack: Array[int] = [start]
		while not stack.is_empty():
			var v: int = stack.pop_back()
			if seen.has(v):
				continue
			seen[v] = true
			comp.append(v)
			for w: int in nxt[v]:
				stack.append(w)
		var y := 0.0
		for v in comp:
			y += pos[v].y / comp.size()
		if y < best_y:
			best_y = y
			best = comp
	var out: Array[Vector2i] = []
	for v in best:
		out.append(first[v])
	return out


## The triangles (surface, three indices each) of a garment round the neck where it rests: a vertex
## over 1.35 m within 0.15 m of the neck's axis.
func _near_neck(m: CharacterModel, mi: MeshInstance3D) -> Array[Vector2i]:
	var rest := _rest_surfaces(m, mi)
	var axis := m.skeleton.get_bone_global_rest(m.skeleton.find_bone("neck_01")).origin
	var out: Array[Vector2i] = []
	for s in rest.size():
		var idx: PackedInt32Array = mi.mesh.surface_get_arrays(s)[Mesh.ARRAY_INDEX]
		for i in range(0, idx.size(), 3):
			for e in 3:
				var p := rest[s][idx[i + e]]
				if p.y > 1.35 and Vector2(p.x - axis.x, p.z - axis.z).length() < 0.15:
					out.append_array([Vector2i(s, idx[i]), Vector2i(s, idx[i + 1]), Vector2i(s, idx[i + 2])])
					break
	return out


## Each surface's vertices where they rest (the skeleton's space, the model facing +Z).
func _rest_surfaces(m: CharacterModel, mi: MeshInstance3D) -> Array[PackedVector3Array]:
	var arrs: Array = []
	for s in mi.mesh.get_surface_count():
		arrs.append(mi.mesh.surface_get_arrays(s))
	var out: Array[PackedVector3Array] = []
	for s in arrs.size():
		var n := (arrs[s][Mesh.ARRAY_VERTEX] as PackedVector3Array).size()
		var rest := PackedVector3Array()
		rest.resize(n)
		for v in n:
			rest[v] = _skinned(m, mi, arrs, Vector2i(s, v), true)
		out.append(rest)
	return out


## Where the vertex is (the skeleton's space): skinned to the pose the skeleton holds now, or (rest)
## to its rest pose.
func _skinned(m: CharacterModel, mi: MeshInstance3D, arrs: Array, sv: Vector2i, rest: bool) -> Vector3:
	var arr: Array = arrs[sv.x]
	var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
	var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
	var weights: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
	var per := bones.size() / maxi(verts.size(), 1)
	var sk := m.skeleton
	var pos := Vector3.ZERO
	var ws := 0.0
	for k in per:
		var w := weights[sv.y * per + k]
		if w <= 0.0:
			continue
		var bind := bones[sv.y * per + k]
		var bone := mi.skin.get_bind_bone(bind)
		if bone < 0:
			bone = sk.find_bone(mi.skin.get_bind_name(bind))
		var at := sk.get_bone_global_rest(bone) if rest else sk.get_bone_global_pose(bone)
		pos += (at * mi.skin.get_bind_pose(bind) * verts[sv.y]) * w
		ws += w
	return pos / maxf(ws, 1e-6)


## The least height of the collar over the neck's edge (x, m) and where (y: deg round from the back),
## with the skeleton as it stands now.
func _collar_over_edge(m: CharacterModel, head: MeshInstance3D, loop: Array[Vector2i], top: MeshInstance3D,
		near: Array[Vector2i], rest: bool) -> Vector2:
	var harr: Array = []
	for s in head.mesh.get_surface_count():
		harr.append(head.mesh.surface_get_arrays(s))
	var tarr: Array = []
	for s in top.mesh.get_surface_count():
		tarr.append(top.mesh.surface_get_arrays(s))
	var sk := m.skeleton
	var nb := sk.find_bone("neck_01")
	var axis := sk.get_bone_global_rest(nb).origin if rest else sk.get_bone_global_pose(nb).origin
	# the collar's surface: points over each triangle (posed), by direction round the axis (3 deg bins)
	var top_y := PackedFloat32Array()
	top_y.resize(120)
	top_y.fill(-INF)
	var cache := {}
	for i in range(0, near.size(), 3):
		var p: Array[Vector3] = []
		for e in 3:
			var sv := near[i + e]
			if not cache.has(sv):
				cache[sv] = _skinned(m, top, tarr, sv, rest)
			p.append(cache[sv])
		for a in 5:
			for b in 5 - a:
				var u := a / 4.0
				var w := b / 4.0
				var q: Vector3 = p[0] * (1.0 - u - w) + p[1] * u + p[2] * w
				var d := Vector2(q.x - axis.x, q.z - axis.z)
				if d.length() > 0.15:
					continue
				var bin := int(floor((rad_to_deg(atan2(d.x, -d.y)) + 180.0) / 3.0)) % 120
				top_y[bin] = maxf(top_y[bin], q.y)
	var worst := Vector2(INF, 0.0)
	for sv in loop:
		var v := _skinned(m, head, harr, sv, rest)
		var deg := rad_to_deg(atan2(v.x - axis.x, -(v.z - axis.z)))
		var bin := int(floor((deg + 180.0) / 3.0)) % 120
		var reach := -INF
		for k in range(-2, 3):
			reach = maxf(reach, top_y[(bin + k + 120) % 120])
		if reach - v.y < worst.x:
			worst = Vector2(reach - v.y, deg)
	return worst


## SHADOW OPS' sweater ends in a level hem across the back (build_stage_b.fill_hem_notches; 1.14
## review: a 1.3 cm scrap of its folded hem hung over the pants at the middle of the back, a notch
## in the waistline): in the rest pose the sweater's lowest point round the trunk, in each 10-degree
## slice within 40 degrees of the back's middle, is within 5 mm of every other slice's.
func _shadow_hem() -> void:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("shadow", false)
	var top := m.meshes.get("Outfit_shadow_Top") as MeshInstance3D
	var trunk: Array[Vector3] = []
	var mid := Vector2.ZERO
	for p in _rest_verts(m, top):
		if p.y > 0.8 and p.y < 1.2 and absf(p.x) < 0.2:   # the trunk's part: no sleeve, no collar
			trunk.append(p)
			mid += Vector2(p.x, p.z)
	var low := {}
	if not trunk.is_empty():
		mid /= trunk.size()
		for p in trunk:
			var deg := rad_to_deg(atan2(p.x - mid.x, p.z - mid.y))   # 0 = the front, +-180 = the back
			if absf(deg) > 140.0:
				var slice := int(floor((deg + 180.0) / 10.0)) % 36
				low[slice] = minf(low.get(slice, INF), p.y)
	var lo := INF
	var hi := -INF
	for s: int in low:
		lo = minf(lo, low[s])
		hi = maxf(hi, low[s])
	_check(low.size() == 8 and hi - lo <= 0.005,
		"SHADOW OPS: the sweater's hem runs level across the back, no scrap hangs under it (its lowest points %.1f mm apart in %d slices)"
		% [(hi - lo) * 1000.0, low.size()])
	m.free()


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
	# the hands (both, every frame): how far the back of the hand turns to the front (its normal's
	# forward part), the thumb's last joint from the index's middle joint and how far it stands out
	# on the palm's side, the middle finger's curl (its two joints' bends, the knuckle's from the
	# wrist's line)
	var backs := INF
	var thumb := 0.0
	var thumb_out := -INF
	var curl := Vector2(INF, -INF)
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
			var i1: Vector3 = (bone.call("index_01_" + s) as Transform3D).origin
			var i2: Vector3 = (bone.call("index_02_" + s) as Transform3D).origin
			var p1: Vector3 = (bone.call("pinky_01_" + s) as Transform3D).origin
			var m1: Vector3 = (bone.call("middle_01_" + s) as Transform3D).origin
			var m2: Vector3 = (bone.call("middle_02_" + s) as Transform3D).origin
			var m3: Vector3 = (bone.call("middle_03_" + s) as Transform3D).origin
			var t3: Vector3 = (bone.call("thumb_03_" + s) as Transform3D).origin
			var back := ((i1 - wr).cross(p1 - wr) * side).normalized()
			backs = minf(backs, back.z)
			thumb = maxf(thumb, t3.distance_to(i2))
			thumb_out = maxf(thumb_out, (t3 - i1).dot(-back))
			var c := rad_to_deg((m1 - wr).angle_to(m2 - m1)) + rad_to_deg((m2 - m1).angle_to(m3 - m2))
			curl = Vector2(minf(curl.x, c), maxf(curl.y, c))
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
	# (1.14 review: the palm faced the thigh, the thumb stood out 6 cm on the palm's side and the
	# fingers curled 76 deg: a grabbing claw from the lobby's camera)
	_check(backs >= 0.55, "STAND TALL: the backs of the hands face the front (at least %.2f of the way)" % backs)
	_check(thumb <= 0.05 and thumb_out <= 0.03,
		"STAND TALL: the thumbs lie in along the index (the last joint %.1f cm from the index's middle one, %.1f cm out on the palm's side)"
		% [thumb * 100.0, thumb_out * 100.0])
	_check(curl.x >= 35.0 and curl.y <= 60.0,
		"STAND TALL: the fingers loosely curled (the middle finger %.0f to %.0f deg)" % [curl.x, curl.y])
	var seam := 0.0
	for b: String in names:
		seam = maxf(seam, (first[b] as Vector3).distance_to(last[b]))
	_check(seam < 0.001 and jump < 0.004,
		"STAND TALL: a seamless loop that never jumps (the ends %.4f m apart, at most %.4f m a frame)" % [seam, jump])
	_check(chest.y - chest.x >= 0.001 and chest.y - chest.x <= 0.015 and pelvis.y - pelvis.x >= 0.008 and pelvis.y - pelvis.x <= 0.025,
		"STAND TALL: he breathes and shifts his weight, a little (the shoulders rise %.1f mm, the pelvis %.1f mm to the sides)"
		% [(chest.y - chest.x) * 1000.0, (pelvis.y - pelvis.x) * 1000.0])
	m.free()
