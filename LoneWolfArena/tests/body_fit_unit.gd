extends RefCounted
## Unit tests of what the bodies of their own wear fitted to our clips (scripts/body_fit_modifier.gd,
## on every model wearing a body: NIGHT ALPHA, BLAZE RUNNER, VOID PHANTOM, GOLD STRIKE,
## scripts/bundle_body.gd), run from tests/run_tests.gd. Every pose is read where the game uses it:
## in the skeleton's skeleton_updated, after the aim and the fit, with the gun just placed there by
## CharacterModel. ROOKIE (our own body, no fit) is the measure:
## - the support hand: aiming standing, crouched and prone, and running with the gun up, the left
##   palm sits on the gun where ours does (in the gun's frame) within HAND_M (the bodies are fitted
##   onto our bones, arms included: before that a body's shorter arm left it 5 to 8 cm back);
## - the soles: in the clips that bend the legs (crouch, prone, getting up, the fall, the landing)
##   and the ones that do not, at several moments, a body's feet go no deeper in the floor than
##   ours within SOLE_M, and they do not float either;
## - the gun carried low (carry_idle) and in a heal: the right thigh no more than THIGH_M inside the
##   gun's box (an upper bound of its depth in the gun itself);
## - a heal started during a reload (Fighter.start_heal cancels the reload) ends the reload's clip
##   too, on ROOKIE as on a body: its arms no longer finish the reload over the heal's, the kit in
##   the left hand pushed through the gun's fore-end;
## - the arm's swing only while the gun is in the hands and shown (a throw, the victory, a death);
## - the fit's life: one active fit after the aim's modifier on a model in a body, none in an
##   outfit of character.glb, one after a body put on over another; nothing made per frame (the
##   object count stays as it was over a hundred updates).

const IDS := ["wolf", "blaze", "phantom", "strike"]
const DT := 0.05
const HAND_M := 0.01
const SOLE_M := 0.012
const FLOAT_M := 0.015
const THIGH_M := 0.008
const SOLE_CLIPS := ["idle", "crouch_idle", "crouch_fwd", "prone_idle", "prone_fwd", "prone_up", "death", "jump_land",
	"runx_fwd", "sprint_fwd", "carry_idle", "victory"]
const MOMENTS := [0.0, 0.3, 0.6, 0.99]
const FEET := ["foot_l", "ball_l", "foot_r", "ball_r"]

var t: Node
var _want := ""          # what the next skeleton_updated takes: "palm", "soles", "thigh"
var _got: Variant = null
var _verts := {}         # model -> {"feet": [...], "thigh": [...]}: the vertices each part follows most


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	BundleBody.enabled = true
	var ours := me._model("default")
	me._support_hand(ours)
	me._soles(ours)
	me._carry()
	me._heal_ends_reload()
	me._gates()
	me._life()
	ours.free()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


## A model as a fighter's, with the rifle; its skeleton's modifiers run when the test says.
func _model(id: String) -> CharacterModel:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup(id, true)
	m.equip_weapon("weapon_ar")
	m.skeleton.modifier_callback_mode_process = Skeleton3D.MODIFIER_CALLBACK_MODE_PROCESS_MANUAL
	m.skeleton.skeleton_updated.connect(_grab.bind(m))
	_verts[m] = _parts(m)
	return m


## One update as a match makes it: the model's state and clips, then the skeleton (aim, fit, gun);
## `want`: what to take from the posed skeleton (_grab), returned.
func _step(m: CharacterModel, stance: int, v := Vector2.ZERO, gun_up := true, want := "") -> Variant:
	if gun_up:
		m.raise_gun()
	else:
		m._ready_until = 0.0
	m.set_aim(0.0, -m.global_basis.z)
	m.update_locomotion(v, stance, true, DT)
	m.tree.advance(DT)
	return _take(m, want)


## Updates the skeleton (its pose changed since the last update: it skips the update otherwise)
## and returns what _grab took from it (`want`).
func _take(m: CharacterModel, want: String) -> Variant:
	_want = want
	_got = null
	m.skeleton.advance(DT)
	m.skeleton.notification(Skeleton3D.NOTIFICATION_UPDATE_SKELETON)
	_want = ""
	return _got


func _grab(m: CharacterModel) -> void:
	if _want == "palm":
		var sk := m.skeleton
		var palm := sk.global_transform * ((sk.get_bone_global_pose(sk.find_bone("hand_l")).origin
			+ sk.get_bone_global_pose(sk.find_bone("middle_01_l")).origin) * 0.5)
		_got = m.weapon_node.global_transform.affine_inverse() * palm
	elif _want == "soles":
		var low := INF
		for p: Vector3 in _posed(m, "feet"):
			low = minf(low, p.y)
		_got = low
	elif _want == "thigh":
		var box := _gun_box(m)
		var to_gun := m.weapon_node.global_transform.affine_inverse() * m.global_transform
		var deepest := 0.0
		for p: Vector3 in _posed(m, "thigh"):
			var q := to_gun * p
			if box.has_point(q):
				var e := box.end
				deepest = maxf(deepest, minf(minf(minf(q.x - box.position.x, e.x - q.x), minf(q.y - box.position.y, e.y - q.y)),
					minf(q.z - box.position.z, e.z - q.z)))
		_got = deepest


## The shown skinned meshes' vertices that follow the feet (foot, ball) and the right thigh most:
## {"feet": [[mesh, vertex, [[bone, weight, bind pose]...]]...], "thigh": [...]}.
func _parts(m: CharacterModel) -> Dictionary:
	var out := {"feet": [], "thigh": []}
	var sk := m.skeleton
	for n: String in m.meshes:
		var mi := m.meshes[n] as MeshInstance3D
		if not mi.visible or mi.skin == null or mi.mesh == null:
			continue
		for s in mi.mesh.get_surface_count():
			var arr := mi.mesh.surface_get_arrays(s)
			var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
			var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
			var weights: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
			if verts.is_empty() or bones.size() % verts.size() != 0:
				continue
			var per := bones.size() / verts.size()
			var bone_of := PackedInt32Array()
			for b in mi.skin.get_bind_count():
				var bone := mi.skin.get_bind_bone(b)
				bone_of.append(bone if bone >= 0 else sk.find_bone(mi.skin.get_bind_name(b)))
			for v in verts.size():
				var best := -1
				var bw := 0.0
				var ws := []
				for k in per:
					var w := weights[v * per + k]
					if w <= 0.0:
						continue
					var b := bones[v * per + k]
					ws.append([bone_of[b], w, mi.skin.get_bind_pose(b)])
					if w > bw:
						bw = w
						best = bone_of[b]
				var bn := String(sk.get_bone_name(best)) if best >= 0 else ""
				var part := "feet" if bn in FEET else "thigh" if bn == "thigh_r" else ""
				if part != "":
					(out[part] as Array).append([verts[v], ws])
	return out


## A part's vertices posed now, in the model's space (its floor at y = 0).
func _posed(m: CharacterModel, part: String) -> PackedVector3Array:
	var sk := m.skeleton
	var to_model := m.global_transform.affine_inverse() * sk.global_transform
	var out := PackedVector3Array()
	for e: Array in _verts[m][part]:
		var p := Vector3.ZERO
		var wsum := 0.0
		for bw: Array in e[1]:
			p += (sk.get_bone_global_pose(int(bw[0])) * (bw[2] as Transform3D) * (e[0] as Vector3)) * float(bw[1])
			wsum += float(bw[1])
		out.append(to_model * (p / maxf(wsum, 1e-6)))
	return out


## The gun's box in its own frame (the weapon node's).
static func _gun_box(m: CharacterModel) -> AABB:
	var inv := m.weapon_node.global_transform.affine_inverse()
	var box := AABB()
	var first := true
	for mi: MeshInstance3D in m.weapon_node.find_children("*", "MeshInstance3D", true, false):
		var b := (inv * mi.global_transform) * mi.get_aabb()
		box = b if first else box.merge(b)
		first = false
	return box


func _support_hand(ours: CharacterModel) -> void:
	var bodies: Array[CharacterModel] = []
	for id: String in IDS:
		bodies.append(_model(id))
	for st: Array in [[Fighter.Stance.STAND, Vector2.ZERO, "standing"], [Fighter.Stance.CROUCH, Vector2.ZERO, "crouched"],
			[Fighter.Stance.PRONE, Vector2.ZERO, "prone"], [Fighter.Stance.STAND, Vector2(0, 3.0), "running"]]:
		var palms := {}
		for m: CharacterModel in [ours] + bodies:
			for i in 60:
				palms[m] = _step(m, int(st[0]), st[1], true, "palm" if i == 59 else "")
		var want: Vector3 = palms[ours]
		for m: CharacterModel in bodies:
			var got: Vector3 = palms[m]
			_check(got.distance_to(want) <= HAND_M, "%s %s, the gun up: the left palm on the gun where ours is (%.3f m off; at %s, ours %s)"
				% [m.bundle, st[2], got.distance_to(want), _v(got), _v(want)])
	for m: CharacterModel in bodies:
		m.free()


func _soles(ours: CharacterModel) -> void:
	for id: String in IDS:
		var m := _model(id)
		m.tree.active = false
		ours.tree.active = false
		var worst := [INF, "", 0.0, 0.0]          # [the body's margin over ours, where, body, ours]
		var floats := [-INF, "", 0.0, 0.0]
		for clip: String in SOLE_CLIPS:
			if not m.anim.has_animation(clip):
				_check(false, "%s: the clip %s is there" % [id, clip])
				continue
			var length := m.anim.get_animation(clip).length
			for f: float in MOMENTS:
				for cm: CharacterModel in [m, ours]:
					cm.anim.play(clip)
					cm.anim.seek(length * f, true)
				var mine: float = _take(m, "soles")
				var theirs: float = _take(ours, "soles")
				var margin := mine - minf(theirs, 0.0)
				if margin < float(worst[0]):
					worst = [margin, "%s@%.2f" % [clip, length * f], mine, theirs]
				if theirs < 0.01 and mine - theirs > float(floats[0]):
					floats = [mine - theirs, "%s@%.2f" % [clip, length * f], mine, theirs]
		_check(float(worst[0]) >= -SOLE_M, "%s: the soles no deeper in the floor than ours (worst %+.3f m at %s: %+.3f, ours %+.3f)"
			% [id, worst[0], worst[1], worst[2], worst[3]])
		_check(float(floats[0]) <= FLOAT_M, "%s: where ours stand on the floor, its feet do too (worst %+.3f m higher at %s: %+.3f, ours %+.3f)"
			% [id, floats[0], floats[1], floats[2], floats[3]])
		m.free()
	ours.tree.active = true


func _carry() -> void:
	for id: String in IDS:
		var m := _model(id)
		var carried := 0.0
		for i in 60:
			var got: Variant = _step(m, Fighter.Stance.STAND, Vector2.ZERO, false, "thigh" if i == 59 else "")
			if got != null:
				carried = got
		_check(carried <= THIGH_M, "%s: the gun carried low clear of the right thigh (%.3f m inside its box)" % [id, carried])
		m.play_heal(true)
		var healing := 0.0
		for i in 60:
			var got: Variant = _step(m, Fighter.Stance.STAND, Vector2.ZERO, false, "thigh" if i == 59 else "")
			if got != null:
				healing = got
		_check(healing <= THIGH_M, "%s: healing, the gun clear of the right thigh (%.3f m inside its box)" % [id, healing])
		m.free()


func _heal_ends_reload() -> void:
	for id: String in ["default", "strike"]:
		var m := _model(id)
		for i in 10:
			_step(m, Fighter.Stance.STAND)
		m.play_reload(2.0)
		for i in 6:
			_step(m, Fighter.Stance.STAND)
		var reloading := bool(m.tree.get("parameters/reload_shot/active"))
		m.play_heal(true)
		for i in 8:
			_step(m, Fighter.Stance.STAND, Vector2.ZERO, false)
		_check(reloading and not bool(m.tree.get("parameters/reload_shot/active")),
			"%s: a heal started 0.3 s into a 2 s reload ends the reload's clip (the kit not through the gun)" % id)
		m.free()


## The arm's swing only while the gun is in the hands and shown: a throw or the victory started
## while the gun is carried low ease the swing out off (the clip's own right arm), so does a death;
## the soles' correction stays on.
func _gates() -> void:
	for end: String in ["throw", "victory", "death"]:
		var m := _model("strike")
		var fit := m.bundle_body._fit
		for i in 60:
			_step(m, Fighter.Stance.STAND, Vector2.ZERO, false)
		var was := fit._carry_w
		if end == "throw":
			m.play_throw()
		elif end == "victory":
			m.play_victory()
		else:
			m.play_death()
		for i in 6:
			if m.tree.active:
				_step(m, Fighter.Stance.STAND, Vector2.ZERO, false)
			else:
				m.anim.advance(DT)
				_take(m, "")
		_check(was > 0.99 and fit._carry_w == 0.0 and fit.active,
			"carrying, then the %s: the arm's swing off (%.2f, then %.2f), the soles' correction still on" % [end, was, fit._carry_w])
		m.free()


## The fits on a model's skeleton: [active ones, all].
static func _fits(m: CharacterModel) -> Array:
	var on := 0
	var all := 0
	for c in m.skeleton.get_children():
		if c is BodyFitModifier:
			all += 1
			if (c as BodyFitModifier).active and not c.is_queued_for_deletion():
				on += 1
	return [on, all]


func _life() -> void:
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("neon", true)
	_check(_fits(m)[1] == 0, "an outfit of character.glb: no fit on the skeleton")
	m.apply_bundle("phantom")
	var fit := m.bundle_body._fit
	_check(_fits(m)[0] == 1 and fit != null and fit.get_index() > m.aim_mod.get_index(),
		"a body put on: one fit, after the aim's modifier (the hands and feet go where the aim left them)")
	m.apply_bundle("strike")
	_check(_fits(m)[0] == 1 and m.bundle_body._fit != fit and not fit.active and fit.is_queued_for_deletion(),
		"a body over a body: the first one's fit off and going, one fit on")
	m.apply_bundle("default")
	_check(_fits(m)[0] == 0 and m.bundle_body._fit == null, "back in ROOKIE: no fit on")
	m.free()
	# nothing made per frame: a fighter in a body aiming, then carrying, crouched and prone
	var f := _model("blaze")
	for i in 20:
		_step(f, Fighter.Stance.STAND)
	var before := Performance.get_monitor(Performance.OBJECT_COUNT)
	for st: int in [Fighter.Stance.STAND, Fighter.Stance.CROUCH, Fighter.Stance.PRONE, Fighter.Stance.STAND]:
		for i in 25:
			_step(f, st, Vector2(0, 1.0), st != Fighter.Stance.STAND or i < 12)
	var after := Performance.get_monitor(Performance.OBJECT_COUNT)
	_check(after == before, "a hundred updates of a fighter in a body make no object (%d before, %d after)" % [before, after])
	f.free()


static func _v(p: Vector3) -> String:
	return "(%.3f, %.3f, %.3f)" % [p.x, p.y, p.z]
