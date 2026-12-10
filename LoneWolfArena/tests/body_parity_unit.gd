extends RefCounted
## Unit tests of what a fighter's outfit must not change, run from tests/run_tests.gd: the outfits
## with a body of their own (NIGHT ALPHA, BLAZE RUNNER, VOID PHANTOM, GOLD STRIKE: scripts/
## bundle_body.gd) against ROOKIE. A body is fitted onto our skeleton as it is (tools/character/
## meshy_fit.py) and the game never changes the skeleton, so every clip poses a fighter in a body
## exactly as it poses ROOKIE:
## - the hit zones and the muzzle: standing, running, the gun carried low, crouched (the gun just
##   raised from the carry), walking crouched, prone, crawling, and a heal with a shot the moment it
##   ends, frame after frame through the model's AnimationTree with the aim and the fit on, every
##   zone (Fighter.HITBOX_DEFS: the head's sphere, every capsule's two ends and radius) and the
##   muzzle (where a shot starts, Fighter.fire; not during a heal, which blocks the gun) within
##   ZONE_M of ROOKIE's; the eyes and the movement capsule are his too (before this a body changed
##   the skeleton's rests and motion scale: its head zone sat 3 to 6 cm off his standing and up to
##   10 cm prone, its chest's up to 6 cm, its arms' and legs' up to 16 cm, its muzzle 8 to 11 cm;
##   and the fit's swing of the carried gun out of the cargo pocket still moved the muzzle 9 mm in
##   the first frames up from the carry, 9 cm the moment a heal ended);
## - the face behind the rifle's sight, prone and crawling (prone_idle, prone_fwd) with the gun up:
##   the drawn face (its head's and neck's vertices, skinned as drawn, with the gun just placed) in
##   line with the sight no more than FACE_M further forward over the sight's back than ROOKIE's,
##   and no nearer the sight's block than his by more than NEAR_M (before: every body's face came 4
##   to 9 cm further over the sight than his and touched it).

const IDS := ["wolf", "blaze", "phantom", "strike"]
const DT := 1.0 / 30.0
const ZONE_M := 0.002
const FACE_M := 0.01
const NEAR_M := 0.005
## Frames of a case, the first ones not measured for the face (the stance's change, the gun going up),
## and how often after them the face is measured.
const FRAMES := 105
const SETTLE := 45
const EVERY := 4
## The sight: the gun's part this high over its bore line (Muzzle) and in front of the grip (m, the
## gun's frame), and the width round the bore the face is in line with it.
const SIGHT_OVER_BORE := 0.045
const SIGHT_BEHIND := 0.1
const SIGHT_HALF_W := 0.06
## [name, stance, move (x, forward), the gun up, the face measured, frames of a heal first (then
## the gun up at once: a shot the moment the heal ends)]
const CASES := [
	["stand", Fighter.Stance.STAND, Vector2.ZERO, true, false, 0],
	["run", Fighter.Stance.STAND, Vector2(0.0, 1.0), true, false, 0],
	["carry", Fighter.Stance.STAND, Vector2.ZERO, false, false, 0],
	["crouch", Fighter.Stance.CROUCH, Vector2.ZERO, true, false, 0],
	["crouch_walk", Fighter.Stance.CROUCH, Vector2(0.4, 0.6), true, false, 0],
	["prone", Fighter.Stance.PRONE, Vector2.ZERO, true, true, 0],
	["crawl", Fighter.Stance.PRONE, Vector2(0.0, 1.0), true, true, 0],
	["heal_then_fire", Fighter.Stance.STAND, Vector2.ZERO, true, false, 45],
]

var t: Node
var _measure := false
var _sight := AABB()
var _faces := {}         # model -> {"binds": [[bone, bind pose]...], "verts": [[vertex, [[bind, weight]...]]...]}
var _face_min := {}      # model -> [the face's front over the sight's back, its nearest to the sight] (m)


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	BundleBody.enabled = true
	me._parity()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _parity() -> void:
	var fighters: Array[Fighter] = []
	for id: String in ["default"] + IDS:
		var f := Fighter.new()
		t.add_child(f)
		f.setup_fighter(id, "ar")
		var m := f.model
		m.skeleton.modifier_callback_mode_process = Skeleton3D.MODIFIER_CALLBACK_MODE_PROCESS_MANUAL
		m.skeleton.skeleton_updated.connect(_grab.bind(m))
		_faces[m] = _face_points(m)
		fighters.append(f)
	for i in range(1, fighters.size()):
		_check(fighters[i].model.bundle_body != null, "%s: the fighter wears its body" % IDS[i - 1])
	_sight = _sight_box(fighters[0].model)
	_check(_sight.size.z > 0.01, "the rifle has a sight to measure the face against (%s)" % str(_sight))
	for c: Array in CASES:
		var worst := []
		worst.resize(fighters.size())
		for k in fighters.size():
			worst[k] = [0.0, ""]
			fighters[k].set_stance(c[1], true)
			_face_min[fighters[k].model] = [INF, INF]
		for frame in FRAMES:
			_measure = bool(c[4]) and frame >= SETTLE and (frame - SETTLE) % EVERY == 0
			var healing := frame < int(c[5])
			var ours := {}
			for k in fighters.size():
				var f := fighters[k]
				if f.model._healing != healing:
					f.model.play_heal(healing)
				_step(f.model, int(c[1]), c[2] as Vector2, bool(c[3]) and not healing)
				f._update_hitboxes()
				var now := _zones(f, not healing)
				if k == 0:
					ours = now
					continue
				for z: String in now:
					var off := _off(now[z] as Array, ours[z] as Array)
					if off > float(worst[k][0]):
						worst[k] = [off, "%s, frame %d" % [z, frame]]
			_measure = false
		for k in range(1, fighters.size()):
			var id := String(IDS[k - 1])
			_check(float(worst[k][0]) <= ZONE_M, "%s %s: every hit zone and the muzzle where ROOKIE's are (worst %.4f m off: %s)"
				% [id, c[0], worst[k][0], worst[k][1]])
			var f := fighters[k]
			var r := fighters[0]
			_check((f.eye_position() - f.global_position).is_equal_approx(r.eye_position() - r.global_position)
				and is_equal_approx(f._capsule.height, r._capsule.height) and is_equal_approx(f._capsule.radius, r._capsule.radius),
				"%s %s: the eyes and the movement capsule are ROOKIE's" % [id, c[0]])
			if not bool(c[4]):
				continue
			var got: Array = _face_min[f.model]
			var ref: Array = _face_min[r.model]
			_check(float(got[0]) < INF and float(ref[0]) < INF, "%s %s: the face measured in line with the sight" % [id, c[0]])
			_check(float(got[0]) >= float(ref[0]) - FACE_M,
				"%s %s: the face no further over the sight than ROOKIE's (its front %+.3f m behind the sight's back, his %+.3f)"
				% [id, c[0], got[0], ref[0]])
			_check(float(got[1]) >= float(ref[1]) - NEAR_M,
				"%s %s: the face no nearer the sight than ROOKIE's (%.3f m, his %.3f)" % [id, c[0], got[1], ref[1]])
	for f in fighters:
		f.free()
	_faces.clear()
	_face_min.clear()


## One update as a match makes it: the model's state and clips, then the skeleton (aim, fit, the gun
## placed; the face read in _grab when measured).
func _step(m: CharacterModel, stance: int, v: Vector2, gun_up: bool) -> void:
	if gun_up:
		m.raise_gun()
	else:
		m._ready_until = 0.0
	m.set_aim(0.0, -m.global_basis.z)
	m.update_locomotion(v, stance, true, DT)
	m.tree.advance(DT)
	m.skeleton.advance(DT)
	m.skeleton.notification(Skeleton3D.NOTIFICATION_UPDATE_SKELETON)


## A fighter's hit zones as points from its origin ({zone: [radius, the sphere's centre or a capsule's
## two ends]}) and, when a shot can leave, its muzzle ("muzzle": [0, the point]).
func _zones(f: Fighter, muzzle: bool) -> Dictionary:
	var out := {}
	var o := f.global_position
	for key: String in Fighter.HITBOX_DEFS:
		var area := f.get_node(NodePath("HB_" + key)) as Area3D
		var shape := (area.get_child(0) as CollisionShape3D).shape
		var p := area.global_position - o
		if shape is CapsuleShape3D:
			var cap := shape as CapsuleShape3D
			var half := area.global_basis.y.normalized() * (cap.height * 0.5 - cap.radius)
			out[key] = [cap.radius, p - half, p + half]
		else:
			out[key] = [(shape as SphereShape3D).radius, p]
	if muzzle:
		out["muzzle"] = [0.0, f.model.muzzle_position() - o]
	return out


## How far apart two zones are: the worst of their radii's and their points' distances (m).
func _off(a: Array, b: Array) -> float:
	var worst := absf(float(a[0]) - float(b[0]))
	for i in range(1, a.size()):
		worst = maxf(worst, (a[i] as Vector3).distance_to(b[i] as Vector3))
	return worst


## In the skeleton's update, after CharacterModel placed the gun: the face against the sight, the
## smallest of each measure kept.
func _grab(m: CharacterModel) -> void:
	if not _measure or m.weapon_node == null or not m.weapon_node.visible:
		return
	var sk := m.skeleton
	var to_gun := m.weapon_node.global_transform.affine_inverse() * sk.global_transform
	var face: Dictionary = _faces[m]
	var xf: Array[Transform3D] = []
	for b: Array in face.binds:
		xf.append(sk.get_bone_global_pose(int(b[0])) * (b[1] as Transform3D))
	var lo := _sight.position
	var hi := _sight.end
	var bore := m.muzzle_local.y
	var front := INF
	var near := INF
	for e: Array in face.verts:
		var v := e[0] as Vector3
		var p := Vector3.ZERO
		var ws := 0.0
		for bw: Array in e[1]:
			p += (xf[int(bw[0])] * v) * float(bw[1])
			ws += float(bw[1])
		var q := to_gun * (p / maxf(ws, 1e-6))
		if absf(q.x) < SIGHT_HALF_W and q.y > bore:
			front = minf(front, q.z)
		var d := Vector3(maxf(maxf(lo.x - q.x, q.x - hi.x), 0.0), maxf(maxf(lo.y - q.y, q.y - hi.y), 0.0),
			maxf(maxf(lo.z - q.z, q.z - hi.z), 0.0))
		near = minf(near, d.length_squared())
	var got: Array = _face_min[m]
	got[0] = minf(float(got[0]), front - hi.z)
	got[1] = minf(float(got[1]), sqrt(near))


## The shown skinned meshes' vertices that follow the head and the neck most (the face, the hair, a
## hood): their skin's binds and, per vertex, its binds and weights.
func _face_points(m: CharacterModel) -> Dictionary:
	var binds := []
	var verts := []
	var sk := m.skeleton
	var wanted := [sk.find_bone("head"), sk.find_bone("neck_01")]
	for n: String in m.meshes:
		var mi := m.meshes[n] as MeshInstance3D
		if not mi.visible or mi.skin == null or mi.mesh == null:
			continue
		var first := binds.size()
		for b in mi.skin.get_bind_count():
			var bone := mi.skin.get_bind_bone(b)
			binds.append([bone if bone >= 0 else sk.find_bone(mi.skin.get_bind_name(b)), mi.skin.get_bind_pose(b)])
		for s in mi.mesh.get_surface_count():
			var arr := mi.mesh.surface_get_arrays(s)
			var pts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
			var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
			var weights: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
			if pts.is_empty() or bones.size() % pts.size() != 0:
				continue
			var per := bones.size() / pts.size()
			for v in pts.size():
				var on_head := 0.0
				var ws := []
				for k in per:
					var w := weights[v * per + k]
					if w <= 0.0:
						continue
					var bi := first + bones[v * per + k]
					ws.append([bi, w])
					if int(binds[bi][0]) in wanted:
						on_head += w
				if on_head >= 0.5:
					verts.append([pts[v], ws])
	return {"binds": binds, "verts": verts}


## The sight's box in the gun's frame: the gun's vertices SIGHT_OVER_BORE over the bore line and in
## front of SIGHT_BEHIND.
func _sight_box(m: CharacterModel) -> AABB:
	var box := AABB()
	var first := true
	var inv := m.weapon_node.global_transform.affine_inverse()
	for mi: MeshInstance3D in m.weapon_node.find_children("*", "MeshInstance3D", true, false):
		var xf := inv * mi.global_transform
		for s in mi.mesh.get_surface_count():
			var pts: PackedVector3Array = mi.mesh.surface_get_arrays(s)[Mesh.ARRAY_VERTEX]
			for v in pts:
				var q := xf * v
				if q.y > m.muzzle_local.y + SIGHT_OVER_BORE and q.z < SIGHT_BEHIND:
					if first:
						box = AABB(q, Vector3.ZERO)
						first = false
					else:
						box = box.expand(q)
	return box
