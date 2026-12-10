class_name GunHoldIK
extends SkeletonModifier3D
## Both hands on the gun. Runs after the aim bend (AimSpineModifier), on the arms as the aim clip
## holds them. The gun's place comes from the firing hand as the clip holds it
## (CharacterModel.gun_pose(), kept for the gun's own placing in CharacterModel.hold_xf), then:
## 1. the firing hand moves, keeping its turn, so its knuckles sit on the pistol grip (KNUCKLES:
##    every gun model has its grip at its origin, so one place for all of them);
## 2. the support hand turns so its palm faces what it holds (on a long gun the bore, from below;
##    on a handgun the firing hand's fingers) and moves so the palm lies on the gun model's
##    "LeftHand" marker (CharacterModel.support_local: the foregrip or the handguard; on a handgun,
##    round the firing hand), whatever the gun's length and the character's arms.
## Each arm is two bones in closed form: the elbow bends to the reach, then the shoulder swings the
## wrist onto its goal, so the elbow keeps the side the clip gives it. The hands' own measures (the
## knuckles, the palm) come from the finger roots of the rest pose; a rig without them keeps the
## clip's hands. Nothing is allocated per frame.
## weight (0..1) eases it in and out: CharacterModel.update_locomotion turns it off while the hands
## are busy (reload, heal, swap, the flinch), the gun is carried low or the arms pump in a sprint,
## and with no gun in the hands.

## Where the firing hand's knuckles go (the middle of the index and little finger roots), in the
## gun's frame (+X right, +Y up, -Z toward the muzzle; metres from the grip point): on the front
## right of the pistol grip, the index finger along the trigger guard.
const KNUCKLES := Vector3(0.013, -0.015, -0.025)
## The support palm's surface lies this far from the LeftHand marker toward what it holds (the
## models put the marker about 3 cm off the handguard's or the foregrip's surface).
const REACH := 0.028
## A handgun (LeftHand within this of the grip point): the support palm faces right and a little
## up, against the firing hand's fingers, HANDGUN_OUT to the left of the marker.
const HANDGUN_NEAR := 0.06
const HANDGUN_PALM := Vector3(0.92, 0.38, 0.0)
const HANDGUN_OUT := Vector3(-0.022, 0.0, 0.0)
## The palm's skin off the hand's middle plane, as a share of the wrist-to-knuckles length.
const SKIN := 0.11

var model: CharacterModel
var weight := 0.0
## Bones (-1: none). The firing (right) arm and the support (left) arm.
var r_upper := -1
var r_lower := -1
var r_hand := -1
var l_upper := -1
var l_lower := -1
var l_hand := -1
## In each hand's own space: the knuckles' middle and (support hand) the palm's normal.
var r_knuckles := Vector3.INF
var l_knuckles := Vector3.INF
var l_palm := Vector3.INF
## After each run, how far the knuckles and the palm stayed from their goals (skeleton units; the
## checks read them, tests/anim_check.gd).
var err_r := 0.0
var err_l := 0.0


## Reads the arms' bones and the hands' measures from the skeleton (CharacterModel.setup).
func setup(skel: Skeleton3D, bones: Dictionary) -> void:
	r_upper = bones.get("upperarm_r", -1)
	r_lower = bones.get("lowerarm_r", -1)
	r_hand = bones.get("hand_r", -1)
	l_upper = bones.get("upperarm_l", -1)
	l_lower = bones.get("lowerarm_l", -1)
	l_hand = bones.get("hand_l", -1)
	if r_hand >= 0 and bones.has("index1_r") and bones.has("pinky1_r"):
		r_knuckles = hand_frame(skel, r_hand, bones["index1_r"], bones["pinky1_r"], false)[0]
	if l_hand >= 0 and bones.has("index1_l") and bones.has("pinky1_l"):
		var f := hand_frame(skel, l_hand, bones["index1_l"], bones["pinky1_l"], true)
		l_knuckles = f[0]
		l_palm = f[1]


## A hand's knuckles (the middle of the index and little finger roots) and its palm's normal, in
## the hand bone's space, from the rest pose: [knuckles, normal].
static func hand_frame(skel: Skeleton3D, hand: int, index1: int, pinky1: int, left: bool) -> Array:
	var inv := skel.get_bone_global_rest(hand).affine_inverse()
	var i := inv * skel.get_bone_global_rest(index1).origin
	var p := inv * skel.get_bone_global_rest(pinky1).origin
	var k := (i + p) * 0.5
	# The fingers curl toward the palm: across the knuckle line from the finger direction, the
	# side flipping with the hand.
	var n := k.cross(i - p) if left else (i - p).cross(k)
	return [k, n.normalized()]


func _process_modification_with_delta(_delta: float) -> void:
	if weight <= 0.0 or model == null:
		return
	var skel := get_skeleton()
	if skel == null:
		return
	var g := model.gun_pose()
	if not g.origin.is_finite():
		return
	model.hold_xf = g
	model.hold_fresh = true
	var gs := skel.global_transform.affine_inverse() * g
	var w := clampf(weight, 0.0, 1.0)
	# 1. The firing hand: its knuckles onto the grip, its turn as the clip has it.
	if r_upper >= 0 and r_lower >= 0 and r_hand >= 0 and r_knuckles.is_finite():
		var hr := skel.get_bone_global_pose(r_hand)
		var goal := gs * KNUCKLES
		_reach(skel, r_upper, r_lower, r_hand, hr.origin + (goal - hr * r_knuckles) * w, hr.basis)
		err_r = (skel.get_bone_global_pose(r_hand) * r_knuckles).distance_to(goal) if w >= 1.0 else 0.0
	# 2. The support hand: the palm turned to what it holds, its surface on the mark.
	var mark := model.support_local
	if l_upper < 0 or l_lower < 0 or l_hand < 0 or not mark.is_finite() or not l_palm.is_finite():
		return
	var hl := skel.get_bone_global_pose(l_hand)
	var face_skel := (gs.basis * palm_face(mark, model.muzzle_local)).normalized()
	var now := hl.basis.orthonormalized()
	var turned := now
	var n_now := (now * l_palm).normalized()
	if n_now.dot(face_skel) > -0.999:
		turned = Basis(Quaternion(now).slerp(Quaternion(n_now, face_skel) * Quaternion(now), w))
	var surface := palm_surface()
	var on := gs * palm_goal(mark, model.muzzle_local)
	var wrist := on - turned * surface
	_reach(skel, l_upper, l_lower, l_hand, hl.origin.lerp(wrist, w), turned)
	err_l = (skel.get_bone_global_pose(l_hand) * surface).distance_to(on) if w >= 1.0 else 0.0


## Which way the support palm faces in the gun's frame for a LeftHand mark: on a long gun from the
## mark toward the bore (from below a handguard: up), on a handgun against the firing hand.
static func palm_face(mark: Vector3, muzzle: Vector3) -> Vector3:
	if mark.length() < HANDGUN_NEAR:
		return HANDGUN_PALM.normalized()
	var f := Vector3(-mark.x, muzzle.y - mark.y, 0.0)
	return f.normalized() if f.length() > 0.001 else Vector3.UP


## Where the support palm's surface goes in the gun's frame for a LeftHand mark.
static func palm_goal(mark: Vector3, muzzle: Vector3) -> Vector3:
	if mark.length() < HANDGUN_NEAR:
		return mark + HANDGUN_OUT
	return mark + palm_face(mark, muzzle) * REACH


## The support palm's surface point (halfway to the knuckles, on the palm's skin) in the left
## hand bone's space (INF: the rig has no finger roots).
func palm_surface() -> Vector3:
	if not l_palm.is_finite():
		return Vector3.INF
	return l_knuckles * 0.5 + l_palm * l_knuckles.length() * SKIN


## Two bones: the elbow bends so the shoulder-to-wrist distance is the reach to the goal, then the
## shoulder swings the wrist onto it; the hand ends turned as hand_basis (skeleton space).
static func _reach(skel: Skeleton3D, upper: int, lower: int, hand: int, goal: Vector3, hand_basis: Basis) -> void:
	var a := skel.get_bone_global_pose(upper).origin
	var b := skel.get_bone_global_pose(lower).origin
	var c := skel.get_bone_global_pose(hand).origin
	var l1 := a.distance_to(b)
	var l2 := b.distance_to(c)
	if l1 < 0.01 or l2 < 0.01:
		return
	var reach := clampf(a.distance_to(goal), absf(l1 - l2) + 0.002, l1 + l2 - 0.002)
	var u := (a - b) / l1
	var v := (c - b) / l2
	var axis := u.cross(v)
	if axis.length_squared() < 1e-8:
		# A straight arm: it bends with the elbow going down.
		axis = u.cross(skel.global_basis.inverse() * Vector3.DOWN)
		if axis.length_squared() < 1e-8:
			return
	var want := acos(clampf((l1 * l1 + l2 * l2 - reach * reach) / (2.0 * l1 * l2), -1.0, 1.0))
	_turn(skel, lower, axis.normalized(), want - u.angle_to(v))
	var from := skel.get_bone_global_pose(hand).origin - a
	var to := goal - a
	var swing := from.cross(to)
	if swing.length_squared() > 1e-12:
		_turn(skel, upper, swing.normalized(), from.angle_to(to))
	var parent := skel.get_bone_parent(hand)
	var pb := skel.get_bone_global_pose(parent).basis.orthonormalized() if parent >= 0 else Basis.IDENTITY
	skel.set_bone_pose_rotation(hand, Quaternion((pb.inverse() * hand_basis.orthonormalized()).orthonormalized()))


## Turns a bone about an axis (skeleton space) through its own origin, as AimSpineModifier does.
static func _turn(skel: Skeleton3D, bone: int, axis_skel: Vector3, angle: float) -> void:
	if absf(angle) < 0.00001:
		return
	var parent := skel.get_bone_parent(bone)
	var parent_basis := Basis.IDENTITY
	if parent >= 0:
		parent_basis = skel.get_bone_global_pose(parent).basis
	var ax := (parent_basis.inverse() * axis_skel).normalized()
	if not ax.is_normalized():
		return
	skel.set_bone_pose_rotation(bone, (Quaternion(ax, angle) * skel.get_bone_pose_rotation(bone)).normalized())
