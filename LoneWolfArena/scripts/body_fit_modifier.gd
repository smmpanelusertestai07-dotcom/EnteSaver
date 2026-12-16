class_name BodyFitModifier
extends SkeletonModifier3D
## Fits what a body wears to our clips (scripts/bundle_body.gd), on top of the clips and the aim
## (after AimSpineModifier). Only a model wearing a body has one: BundleBody.wear adds it, take_off
## frees it. The bodies are fitted onto our skeleton itself (tools/character/meshy_fit.py), so the
## hands, the gun and every joint are where ROOKIE's are; what differs is what they wear, and
## measured in every clip against ROOKIE (tests/body_fit_unit.gd), two corrections were needed:
## - the gun carried low clear of the right thigh: carried (READY_HOLD after the last shot) or held
##   in a heal, the right arm swings out by CARRY_OUT (the gun follows the hand there): the hand
##   about where ours is, the gun out of the cargo pocket;
## - the shoes on the floor: the bodies' high-tops are bigger than ROOKIE's shoes, and crouched,
##   prone, getting up and falling a shoe could go a few cm into the floor. Each shoe stands for
##   itself as 35 to 45 points (_soles: its farthest in 26 directions, any side of it can face
##   down), each placed as its skin blends the foot and the toes; a foot whose lowest point is under
##   the model's floor goes up by that much, the knee bending to reach it (the hip and the foot's
##   own turn kept).
## The arm's swing only while the gun is in the hands and shown (not dead, not a throw, the fists,
## the victory or the lobby), eased in (HAND_RATE) and out (no slower than the arms go back to the
## aim), and never in the aim pose outside a heal: a shot leaves from the gun's muzzle there
## (CharacterModel.muzzle_position, Fighter.fire's cover trace; while the gun is carried, from the
## aim pose's muzzle, which CharacterModel records in the aim pose too), so the hand and the gun are
## ROOKIE's whenever a shot can leave (a heal blocks the gun: Fighter.fire). Like the aim's bend,
## the corrections leave the hit zones alone (Fighter._update_hitboxes follows the clips' pose,
## which Skeleton3D gives back outside its update): tests/body_parity_unit.gd. Per update a few
## bones' math and two dot products a shoe point (under 15 us on a desktop core); nothing allocated
## (value types only). A body's shoe points are worked out once per session and shared by every
## model wearing it (_fits).

## How far below the floor a sole may go before its foot is lifted (ours stand 5 to 12 mm in it).
const SOLE_SINK := 0.006
## A foot whose ankle is this far above the floor is not checked (a step, a jump).
const FOOT_HIGH := 0.25
## How far the right hand swings out while the gun is carried low or in a heal (m): without it the
## cargo pockets of NIGHT ALPHA, BLAZE RUNNER and GOLD STRIKE go 1.1 to 1.9 cm into the gun's box
## (their trousers are wider than ROOKIE's); 6 cm clears every body (tests/body_fit_unit.gd).
const CARRY_OUT := 0.06
## How fast the arm's swing comes and goes (per second).
const HAND_RATE := 8.0
## The bones that carry a shoe, as _soles and sole_bones list them.
const SOLE_BONES := ["foot_l", "ball_l", "foot_r", "ball_r"]
## How far from its ankle a shoe's vertex may be (m; the longest shoe reaches 0.2 m): _soles skips
## the rest of the body at once.
const SHOE_REACH := 0.35

## What a body needs here, worked out once per body for the session (a few vectors each).
static var _fits := {}

var model: CharacterModel
## The shoes' points (_soles): SOLE_BONES' bones (foot_l, ball_l, foot_r, ball_r) in sole_bones; a
## side's points (0 left, 1 right) from sole_from[side] up to sole_from[side + 1], each in its foot's
## space (sole_foot) and its toes' (sole_ball) with the toes' share of it (sole_toe), as its skin
## blends them.
var sole_bones: PackedInt32Array = []
var sole_from: PackedInt32Array = []
var sole_foot: PackedVector3Array = []
var sole_ball: PackedVector3Array = []
var sole_toe: PackedFloat32Array = []
var _legs: PackedInt32Array = []         # thigh, calf, foot of the left leg, then the right
var _arm_l: PackedInt32Array = []        # upperarm_l (the swing's side: the left shoulder to the right)
var _arm_r: PackedInt32Array = []        # upperarm_r, hand_r
var _row := Vector3.ZERO                 # a skeleton point's height in the model: _row.dot(p) + _y0
var _y0 := 0.0
var _up := Vector3.UP                    # one metre up the model, in the skeleton's space
var _to_skel := Basis.IDENTITY           # the model's frame to the skeleton's
var _carry_w := 0.0                     # how much of the carry's swing out is on (eased)


## Takes the body's measures (from the cache, or worked out now).
func setup(on_model: CharacterModel, body: BundleBody.Data) -> void:
	model = on_model
	name = "BodyFit"
	var sk := model.skeleton
	var xf := _skeleton_in_model(sk)
	_row = Vector3(xf.basis.x.y, xf.basis.y.y, xf.basis.z.y)
	_y0 = xf.origin.y
	_to_skel = xf.basis.inverse()
	_up = _to_skel * Vector3.UP
	_legs = PackedInt32Array([sk.find_bone("thigh_l"), sk.find_bone("calf_l"), sk.find_bone("foot_l"),
		sk.find_bone("thigh_r"), sk.find_bone("calf_r"), sk.find_bone("foot_r")])
	_arm_l = PackedInt32Array([sk.find_bone("upperarm_l")])
	_arm_r = PackedInt32Array([sk.find_bone("upperarm_r"), sk.find_bone("hand_r")])
	var fit: Dictionary = _fits.get(body.key, {})
	if fit.is_empty():
		fit = {"soles": _soles(body, sk)}
		_fits[body.key] = fit
	var soles: Dictionary = fit.soles
	sole_bones = soles.bones
	sole_from = soles.from
	sole_foot = soles.foot
	sole_ball = soles.ball
	sole_toe = soles.toe
	active = not (-1 in _legs or -1 in _arm_l or -1 in _arm_r)


func _process_modification_with_delta(delta: float) -> void:
	var sk := get_skeleton()
	if sk == null or model == null:
		return
	_feet(sk)
	# the arm only while the gun is in the hands and shown: not dead, not a throw (the gun hidden),
	# not the fists, the victory or the lobby (no gun)
	var shown := not model._dead and model.weapon_id != "" and model.weapon_node != null and model.weapon_node.visible
	var low := clampf(maxf(model._carry * (1.0 - model._sprint_amt), model._heal_amt), 0.0, 1.0) if shown else 0.0
	_carry_w = move_toward(_carry_w, low, delta * HAND_RATE)
	if shown:
		_carry_w = minf(_carry_w, low)      # back to the aim no slower than the arms go
		if model.arms_up() and not model._healing:
			_carry_w = 0.0                  # the aim pose: where a shot leaves (see the file's help)
	if _carry_w > 0.001:
		var sh := sk.get_bone_global_pose(_arm_r[0]).origin
		var out := sh - sk.get_bone_global_pose(_arm_l[0]).origin     # (the left shoulder to the right one)
		out -= _up * (out.dot(_up) / _up.length_squared())
		if out.length_squared() > 1e-8:
			_swing(sk, _arm_r[0], _arm_r[1], out.normalized() * (CARRY_OUT * _up.length() * _carry_w))


## Lifts a foot whose shoe is under the model's floor (any part of it: the sole, the toe cap, the
## heel, its top or side in the prone and a fall).
func _feet(sk: Skeleton3D) -> void:
	for side in 2:
		var foot := _legs[side * 3 + 2]
		var gf := sk.get_bone_global_pose(foot)
		if _row.dot(gf.origin) + _y0 > FOOT_HIGH or sole_bones[side * 2 + 1] < 0:
			continue
		var gb := sk.get_bone_global_pose(sole_bones[side * 2 + 1])
		var rf := gf.basis.transposed() * _row      # (a point's height in the model: rf.dot(p) + hf)
		var hf := _row.dot(gf.origin) + _y0
		var rb := gb.basis.transposed() * _row
		var hb := _row.dot(gb.origin) + _y0
		var low := INF
		for i in range(sole_from[side], sole_from[side + 1]):
			low = minf(low, lerpf(rf.dot(sole_foot[i]) + hf, rb.dot(sole_ball[i]) + hb, sole_toe[i]))
		if low != INF and -SOLE_SINK - low > 0.0005:
			_reach(sk, _legs[side * 3], _legs[side * 3 + 1], foot, _up * (-SOLE_SINK - low))


## Moves bone c's origin, the end of the chain a-b-c, by `move` (skeleton space): a and b bend (b
## stays in the plane it bends in now), c keeps its global turn. Out of reach: as far as it goes.
static func _reach(sk: Skeleton3D, a: int, b: int, c: int, move: Vector3) -> void:
	var ga := sk.get_bone_global_pose(a)
	var gb := sk.get_bone_global_pose(b)
	var gc := sk.get_bone_global_pose(c)
	var s := ga.origin
	var e := gb.origin
	var w := gc.origin
	var la := s.distance_to(e)
	var lb := e.distance_to(w)
	var to := w + move - s
	if to.length_squared() < 1e-10 or la < 1e-5 or lb < 1e-5:
		return
	var dist := clampf(to.length(), absf(la - lb) + 1e-4, (la + lb) * 0.9995)
	var dir := to.normalized()
	var se := e - s
	var side := se - dir * se.dot(dir)
	if side.length_squared() < 1e-12:
		return
	side = side.normalized()
	var x := (la * la - lb * lb + dist * dist) / (2.0 * dist)
	var e2 := s + dir * x + side * sqrt(maxf(la * la - x * x, 0.0))
	var w2 := s + dir * dist
	var r1 := Basis(Quaternion(se.normalized(), (e2 - s).normalized()))
	var ba := r1 * ga.basis
	var r2 := Basis(Quaternion((r1 * (w - e)).normalized(), (w2 - e2).normalized()))
	var bb := r2 * r1 * gb.basis
	var pa := sk.get_bone_parent(a)
	var pb := sk.get_bone_global_pose(pa).basis if pa >= 0 else Basis.IDENTITY
	sk.set_bone_pose_rotation(a, (pb.inverse() * ba).get_rotation_quaternion())
	sk.set_bone_pose_rotation(b, (ba.inverse() * bb).get_rotation_quaternion())
	sk.set_bone_pose_rotation(c, (bb.inverse() * gc.basis).get_rotation_quaternion())


## Turns bone a so that c (down its chain) moves by `move` (skeleton space), the chain held as it is.
static func _swing(sk: Skeleton3D, a: int, c: int, move: Vector3) -> void:
	var ga := sk.get_bone_global_pose(a)
	var v := sk.get_bone_global_pose(c).origin - ga.origin
	if v.length_squared() < 1e-10:
		return
	var r := Basis(Quaternion(v.normalized(), (v + move).normalized()))
	var pa := sk.get_bone_parent(a)
	var pb := sk.get_bone_global_pose(pa).basis if pa >= 0 else Basis.IDENTITY
	sk.set_bone_pose_rotation(a, (pb.inverse() * (r * ga.basis)).get_rotation_quaternion())


## The skeleton's transform in the model's space (its parents up to the model).
static func _skeleton_in_model(sk: Skeleton3D) -> Transform3D:
	var xf := Transform3D.IDENTITY
	var n: Node = sk
	while n != null and not n is CharacterModel:
		if n is Node3D:
			xf = (n as Node3D).transform * xf
		n = n.get_parent()
	return xf


## The points that stand in for each shoe: of the vertices the body's skin gives mostly (half or
## more) to a foot's two bones, the farthest in each of the 26 directions of a cube's faces, edges
## and corners, among those of each bone (a quarter of the vertex or more on it) in that bone's own
## space (the foot's and the toes' apart: whichever way a clip bends the toes, the lowest point is
## one of them or a few mm from one); each vertex once, 20 to 40 a foot, with its place in both
## bones' spaces and the toes' share of the two weights. {bones, from, foot, ball, toe} as setup()
## keeps them (no points for a foot the mesh has none on).
static func _soles(body: BundleBody.Data, sk: Skeleton3D) -> Dictionary:
	var bone_ids := PackedInt32Array()
	var from := PackedInt32Array([0])
	var at_foot := PackedVector3Array()
	var at_ball := PackedVector3Array()
	var toes := PackedFloat32Array()
	var binds := PackedInt32Array([-1, -1, -1, -1])      # SOLE_BONES -> skin bind
	for j in SOLE_BONES.size():
		bone_ids.append(sk.find_bone(SOLE_BONES[j]))
	var mesh := body.mesh as ArrayMesh
	var arrays := mesh.surface_get_arrays(0) if mesh != null and body.skin != null and mesh.get_surface_count() > 0 else []
	var verts: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX] if not arrays.is_empty() else PackedVector3Array()
	var bones: PackedInt32Array = arrays[Mesh.ARRAY_BONES] if not arrays.is_empty() else PackedInt32Array()
	var weights: PackedFloat32Array = arrays[Mesh.ARRAY_WEIGHTS] if not arrays.is_empty() else PackedFloat32Array()
	var ok := not verts.is_empty() and bones.size() == weights.size() and bones.size() % verts.size() == 0
	if ok:
		for b in body.skin.get_bind_count():
			var j := SOLE_BONES.find(String(body.skin.get_bind_name(b)))
			if j >= 0:
				binds[j] = b
	var dirs: Array[Vector3] = []
	for x in [-1, 0, 1]:
		for y in [-1, 0, 1]:
			for z in [-1, 0, 1]:
				if x != 0 or y != 0 or z != 0:
					dirs.append(Vector3(x, y, z).normalized())
	@warning_ignore("integer_division")
	var per := bones.size() / verts.size() if ok else 0
	for side in 2:
		var bf := binds[side * 2]
		var bb := binds[side * 2 + 1]
		var vs := PackedInt32Array()          # the shoe's vertices: [vertex, ...]
		var toe := PackedFloat32Array()       # the toes' share of each
		if bf >= 0 and bb >= 0:
			var ankle := body.skin.get_bind_pose(bf).affine_inverse().origin
			for v in verts.size():
				if verts[v].distance_squared_to(ankle) > SHOE_REACH * SHOE_REACH:
					continue
				var wf := 0.0
				var wb := 0.0
				for k in per:
					if bones[v * per + k] == bf:
						wf += weights[v * per + k]
					elif bones[v * per + k] == bb:
						wb += weights[v * per + k]
				if wf + wb >= 0.5:
					vs.append(v)
					toe.append(wb / (wf + wb))
		var inv_f := body.skin.get_bind_pose(bf) if bf >= 0 else Transform3D.IDENTITY
		var inv_b := body.skin.get_bind_pose(bb) if bb >= 0 else Transform3D.IDENTITY
		var pf := PackedVector3Array()        # each in the foot's space and in the toes'
		var pb := PackedVector3Array()
		for v in vs:
			pf.append(inv_f * verts[v])
			pb.append(inv_b * verts[v])
		var picked := {}
		for on_toes in [false, true]:
			var pts := pb if on_toes else pf
			for d in dirs:
				var far := -1
				var fd := -INF
				for i in vs.size():
					if (toe[i] if on_toes else 1.0 - toe[i]) < 0.25:
						continue
					var dd := pts[i].dot(d)
					if dd > fd:
						fd = dd
						far = i
				if far >= 0 and not picked.has(far):
					picked[far] = true
					at_foot.append(pf[far])
					at_ball.append(pb[far])
					toes.append(toe[far])
		from.append(at_foot.size())
	return {"bones": bone_ids, "from": from, "foot": at_foot, "ball": at_ball, "toe": toes}
