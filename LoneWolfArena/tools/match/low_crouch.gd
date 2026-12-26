extends RefCounted
## Where the bones of a crouching man are with his hips Fighter.CROUCH_LOW lower than in his clip (numbers 4): all of him
## from the hips up goes down with them, and his legs are bent anew, each in its own plane, to the feet that stand where they
## stood. The Unity game draws him so (CharacterWeight.CROUCH_LOW, CharacterModel.Weight.cs LegTo). The model of this game
## keeps its clip, so what is made of its bones for the match server and for the Unity game comes through here:
## tools/match/make_match_data.gd (hit_shapes.js) and Unity/Goldens/Combat/make_combat.gd (the "skeleton").

const LEGS := ["calf_l", "calf_r", "foot_l", "foot_r", "ball_l", "ball_r"]


## The bones `at` (role: Vector3, the fighter's own frame, Y up), with the hips `low` metres lower.
static func bones(at: Dictionary, low: float) -> Dictionary:
	var out := {}
	for role: String in at:
		out[role] = at[role] if role in LEGS else (at[role] as Vector3) + Vector3.DOWN * low
	for side: String in ["l", "r"]:
		out["calf_" + side] = _knee(at["thigh_" + side], at["calf_" + side], at["foot_" + side], out["thigh_" + side])
	return out


## The knee of a leg whose hip went from `hip` to `now`, its ankle where it was: on the side of the line from the hip to the
## ankle it was on.
static func _knee(hip: Vector3, knee: Vector3, ankle: Vector3, now: Vector3) -> Vector3:
	var thigh := hip.distance_to(knee)
	var shin := knee.distance_to(ankle)
	var before := (ankle - hip).normalized()
	var side := (knee - hip) - before * (knee - hip).dot(before)
	var far := clampf(now.distance_to(ankle), absf(thigh - shin) + 0.01, (thigh + shin) * 0.9985)
	var way := (ankle - now).normalized()
	side = (side - way * side.dot(way)).normalized()
	var along := (thigh * thigh + far * far - shin * shin) / (2.0 * far)
	return now + way * along + side * sqrt(maxf(thigh * thigh - along * along, 0.0))


## A hit zone of Fighter.HITBOX_DEFS (`d`) over the bones `at`, as Fighter._update_hitboxes lays it: its centre and its axis
## (`up`: the head's).
static func zone(d: Array, at: Dictionary, head_up: Vector3, lift: float) -> Array:
	var a: Vector3 = at[String(d[1])]
	if String(d[2]) == "":
		return [a + head_up * lift, Vector3.UP]
	var b: Vector3 = at[String(d[2])]
	var axis := (b - a).normalized()
	return [(a + b + axis * float(d[4])) * 0.5, axis]


## Every bone Fighter.HITBOX_DEFS names, off the feet of `f`.
static func read(f: Variant, inv: Transform3D) -> Dictionary:
	var at := {}
	for key: String in f.HITBOX_DEFS:
		for i in [1, 2]:
			var role := String(f.HITBOX_DEFS[key][i])
			if role != "" and not at.has(role):
				at[role] = inv * (f.model.bone_position(role) as Vector3)
	return at
