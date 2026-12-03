extends Node
## Headshots take the head (runs inside the game, headless is fine):
##   godot --headless --path . -- --autotest=script:res://tests/head_share_check.gd
## - the head's hit zone fits the head the mesh has: the skin and hair skinned to the head bone,
##   measured on a fighter standing in the arena, reach from the chin to the crown; the zone's sphere
##   ends within FIT_END_M of both and is at most FIT_SPARE_M wider than the head on either side
## - random upward thumb drags on FIRE from the chest of a target 10-16 m away (seeded: 2 to 45 % of
##   the screen height, up to 40 % of that sideways, a quick flick to a half-second drag): at most
##   DRAG_HEAD_MAX of them end with the crosshair on the head (the earlier head stop took every
##   drag from 4 to about 38 % of the screen there), at least DRAG_HEAD_MIN still do (a right-sized
##   drag is still helped onto it), and at most SHOT_HEAD_MAX of the shots they fire are headshots
## - bots shoot at the player (standing still, then strafing) from where they choose to fight: the
##   share of a level's hits on the head is in BOT_HEAD[level]. Long runs give NORMAL about 11 % and
##   HARD about 22 %, but where a bot ends up fighting swings one run's share a lot, so the bands
##   only catch a head-hunter or a bot that never finds the head. LW_HEAD_BOT_S sets the game
##   seconds each level shoots (longer: steadier numbers).
## Prints the measured numbers ("HEAD ..." lines) and "HEAD SHARE DONE bad=N"; exits with N.

const FIT_END_M := 0.02
const FIT_SPARE_M := 0.04
const DRAGS := 60
const DRAG_HEAD_MAX := 0.25
const DRAG_HEAD_MIN := 0.04
const SHOT_HEAD_MAX := 0.15
## [lowest, highest] share of a bot level's hits on the head (the levels by Bot.DIFF index).
const BOT_HEAD := {1: [0.03, 0.24], 2: [0.08, 0.42]}
const BOT_GAME_S := 120.0         # game seconds a level shoots (half standing, half strafing)
const BOT_TIME_SCALE := 3.0

var bad := 0
var at: Node


func run(autotest: Node) -> int:
	at = autotest
	Game.settings.difficulty = 1
	Game.goto_arena()
	await at.wait(1.0)
	var arena: Node = get_tree().current_scene
	await at.wait_for_phase(arena, 1, 40.0)
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	_expect(p != null and b != null and arena.get("phase") == 1, "arena reached FIGHT")
	if p == null or b == null:
		return _done()
	var hud: Node = arena.get("hud")
	hud.process_mode = Node.PROCESS_MODE_DISABLED        # (its stick would reset move_dir)
	b.frozen = true
	p.set_loadout("ar")
	b.set_loadout("ar")
	_check_head_fit(b)
	if not await _place(arena, p, b):
		_expect(false, "found a spot 10-16 m ahead in clear view")
		return _done()
	await _check_drags(p, b)
	await _check_bots(arena, p, b)
	hud.process_mode = Node.PROCESS_MODE_INHERIT
	return _done()


func _done() -> int:
	Engine.time_scale = 1.0
	at.log_line("HEAD SHARE DONE bad=%d" % bad)
	return bad


func _expect(ok: bool, what: String) -> void:
	if not ok:
		bad += 1
	at.log_line(("ok   " if ok else "FAIL ") + what)


## The head's skin and hair (vertices skinned mostly to the head bone, posed as drawn) against the
## head's hit zone: along the head's up from the chin to the crown, and its widest half width.
func _check_head_fit(f: Fighter) -> void:
	var m := f.model
	var sk := m.skeleton
	if sk == null or not m.bone_idx.has("head"):
		_expect(false, "the character has a head bone")
		return
	var head_i: int = m.bone_idx["head"]
	var zone: Area3D = f.hitboxes.filter(func(hb: Area3D) -> bool: return hb.name == "HB_head")[0]
	var r := ((zone.get_child(0) as CollisionShape3D).shape as SphereShape3D).radius
	var c := zone.global_position
	var up := m.head_up()
	var head_xf := sk.global_transform * sk.get_bone_global_pose(head_i)
	var side := head_xf.basis.x.normalized()
	var lo := INF
	var hi := -INF
	var half := 0.0
	var n := 0
	for mesh_name: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[mesh_name]
		if not mi.visible or mi.skin == null or not (mesh_name.begins_with("Body_") or mesh_name.begins_with("Hair")):
			continue
		for s in mi.mesh.get_surface_count():
			var arr := mi.mesh.surface_get_arrays(s)
			var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
			var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
			var weights: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
			if bones.is_empty():
				continue
			var per := bones.size() / verts.size()
			for v in verts.size():
				var pos := Vector3.ZERO
				var wsum := 0.0
				var best := -1
				var best_w := 0.0
				for k in per:
					var w := weights[v * per + k]
					if w <= 0.0:
						continue
					var bind := bones[v * per + k]
					var bone := mi.skin.get_bind_bone(bind)
					if bone < 0:
						bone = sk.find_bone(mi.skin.get_bind_name(bind))
					pos += (sk.get_bone_global_pose(bone) * mi.skin.get_bind_pose(bind) * verts[v]) * w
					wsum += w
					if w > best_w:
						best_w = w
						best = bone
				if best != head_i:
					continue
				var d := sk.global_transform * (pos / maxf(wsum, 1e-6)) - c
				lo = minf(lo, d.dot(up))
				hi = maxf(hi, d.dot(up))
				half = maxf(half, absf(d.dot(side)))
				n += 1
	_expect(n > 1000, "measured the head: %d vertices of skin and hair on the head bone" % n)
	at.log_line("HEAD FIT: head %.3f m tall (chin %.3f, crown %+.3f m from the zone's centre), %.3f m wide; zone radius %.3f m, centre %.3f m above the head bone"
		% [hi - lo, lo, hi, half * 2.0, r, (c - head_xf.origin).dot(up)])
	_expect(absf(-r - lo) <= FIT_END_M and absf(r - hi) <= FIT_END_M,
		"the head zone reaches from the chin to the crown (its ends %+.3f and %+.3f m off)" % [-r - lo, r - hi])
	_expect(r - half <= FIT_SPARE_M, "the head zone is at most %.2f m wider than the head on a side (%.3f m)" % [FIT_SPARE_M, r - half])


## The bot frozen 10-16 m ahead where the player's eye and the crosshair's ray (from the shoulder
## camera) see its head and chest (as the aim check stands it).
func _place(arena: Node, p: Player, b: Bot) -> bool:
	for dist in [14.0, 12.0, 16.0, 10.0]:
		for ang in [0.0, 12.0, -12.0, 25.0, -25.0, 40.0, -40.0, 60.0, -60.0, 90.0, -90.0, 180.0]:
			var dir := Vector3(0, 0, -1).rotated(Vector3.UP, p.aim_yaw + deg_to_rad(ang))
			b.global_position = arena.call("closest_nav_point", p.global_position + dir * dist)
			b.velocity = Vector3.ZERO
			await at.wait(0.25)
			if absf(p.global_position.distance_to(b.global_position) - dist) < 3.0 \
					and p.can_see(b.chest_position()) and p.can_see(b.head_position()) \
					and await _ray_hits(p, b, b.chest_position()) and await _ray_hits(p, b, b.head_position()):
				at.log_line("HEAD placed the target %.1f m away" % p.global_position.distance_to(b.global_position))
				return true
	return false


func _ray_hits(p: Player, b: Fighter, point: Vector3) -> bool:
	for k in 2:
		_aim_at(p, point)
		await get_tree().process_frame
		await get_tree().physics_frame
	var ray: Array = p.call("_shot_ray")
	var hit := p.trace(ray[0], ray[1], 60.0)
	return hit.get("collider") is Area3D and (hit.collider as Area3D).get_meta("fighter", null) == b


func _aim_at(p: Player, target: Vector3) -> void:
	var dir := (target - p.camera.global_position).normalized()
	p.aim_yaw = atan2(-dir.x, -dir.z) - deg_to_rad(p.recoil_yaw)
	p.aim_pitch = asin(clampf(dir.y, -1.0, 1.0)) - deg_to_rad(p.recoil_pitch)
	p.forget_aim_hold()


## Random upward drags on FIRE from the chest, as thumbs make them: where the crosshair rests once
## the thumb stops, and what the bullets fired meanwhile hit.
func _check_drags(p: Player, b: Bot) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 20261203
	var vh := get_viewport().get_visible_rect().size.y
	b.endless_hp = true                  # hits count, its HP stays
	b.invulnerable = false
	var on_head := 0
	var zones := {"head": 0, "body": 0, "over": 0}
	var shots0 := int(p.stats.shots)
	var hits0 := int(p.stats.hits)
	var heads0 := int(p.stats.headshots)
	var by_len := {}                     # drag length band (5 % steps) -> [drags, on the head]
	var heads_by_end := {"head": 0, "body": 0, "over": 0}     # headshots by where the drag ended
	for i in DRAGS:
		var up := rng.randf_range(0.02, 0.45)
		var sideways := up * rng.randf_range(-0.4, 0.4)
		var ticks := rng.randi_range(3, 30)
		for k in 3:
			_aim_at(p, b.chest_position())
			await get_tree().process_frame
			await get_tree().physics_frame
		p.weapon().cancel_reload()
		p.weapon().ammo = 30
		p.weapon().cooldown = 0.0
		var hd0 := int(p.stats.headshots)
		p.set_firing(true)
		for k in ticks:
			p.add_look(Vector2(sideways * vh / ticks, -up * vh / ticks), true)
			await get_tree().physics_frame
		await at.wait(0.4)
		var zone := p.aim_zone if p.aim_zone != "" else "over"
		p.set_firing(false)
		zones[zone] = int(zones[zone]) + 1
		heads_by_end[zone] = int(heads_by_end[zone]) + int(p.stats.headshots) - hd0
		on_head += 1 if zone == "head" else 0
		var band := int(up / 0.05)
		var row: Array = by_len.get(band, [0, 0])
		row[0] = int(row[0]) + 1
		row[1] = int(row[1]) + (1 if zone == "head" else 0)
		by_len[band] = row
		await at.wait(0.1)
	b.endless_hp = false
	b.invulnerable = true
	var shots := int(p.stats.shots) - shots0
	var hits := int(p.stats.hits) - hits0
	var heads := int(p.stats.headshots) - heads0
	var share := on_head / float(DRAGS)
	var hit_share := heads / float(maxi(hits, 1))
	var shot_share := heads / float(maxi(shots, 1))
	var bands := PackedStringArray()
	var keys := by_len.keys()
	keys.sort()
	for k: int in keys:
		bands.append("%d-%d%%: %d/%d" % [k * 5, k * 5 + 5, by_len[k][1], by_len[k][0]])
	at.log_line("HEAD DRAGS: %d of %d random upward drags end on the head (%.0f %%; body %d, over %d); they fire %d shots, %d hits, %d headshots (%.0f %% of the shots, %.0f %% of the hits; %d from drags ending on the head, %d on the body, %d over it)"
		% [on_head, DRAGS, share * 100.0, zones.body, zones.over, shots, hits, heads, shot_share * 100.0, hit_share * 100.0,
		heads_by_end.head, heads_by_end.body, heads_by_end.over])
	at.log_line("HEAD DRAGS by length (on the head / drags): " + ", ".join(bands))
	_expect(share <= DRAG_HEAD_MAX and share >= DRAG_HEAD_MIN,
		"random upward drags end on the head %.0f %% of the time (want %.0f-%.0f %%)" % [share * 100.0, DRAG_HEAD_MIN * 100.0, DRAG_HEAD_MAX * 100.0])
	_expect(shots > 100 and shot_share <= SHOT_HEAD_MAX,
		"headshots are %.0f %% of the shots they fire (want at most %.0f %%)" % [shot_share * 100.0, SHOT_HEAD_MAX * 100.0])


## Each bot level shoots at the player (who takes the hits, its HP stays) from wherever it chooses
## to fight: half the time the player stands, half the time it strafes.
func _check_bots(arena: Node, p: Player, b: Bot) -> void:
	p.endless_hp = true
	p.invulnerable = false
	b.invulnerable = true
	b.frozen = false
	_aim_at(p, b.chest_position())
	for level: int in BOT_HEAD:
		b.configure(level, p)
		b.rng.seed = 7 + level
		var still := [0, 0]
		var strafe := [0, 0]
		var by_aim := {true: [0, 0, 0], false: [0, 0, 0]}      # bursts aimed at the head or not: shots, hits, on the head
		var dist_sum := 0.0                                      # the distance of each shot, summed
		Engine.time_scale = BOT_TIME_SCALE
		var t := 0.0
		var game_s := float(OS.get_environment("LW_HEAD_BOT_S")) if OS.get_environment("LW_HEAD_BOT_S").is_valid_float() else BOT_GAME_S
		while t < game_s:
			arena.set("elapsed", 1.0)            # (no zone, no clock: the round goes on)
			arena.set("time_left", 100.0)
			b.gun().reserve = 300
			b.hp = b.hp_max
			var moving := t >= game_s * 0.5
			p.move_dir = Vector2(1.0 if fmod(t, 1.2) < 0.6 else -1.0, 0.0) if moving else Vector2.ZERO
			var s0 := int(b.stats.shots)
			var h0 := int(b.stats.hits)
			var hd0 := int(b.stats.headshots)
			var aimed: Array = by_aim[b.aim_head]
			await get_tree().physics_frame
			var row: Array = strafe if moving else still
			row[0] = int(row[0]) + int(b.stats.hits) - h0
			row[1] = int(row[1]) + int(b.stats.headshots) - hd0
			aimed[0] = int(aimed[0]) + int(b.stats.shots) - s0
			dist_sum += (int(b.stats.shots) - s0) * b.global_position.distance_to(p.global_position)
			aimed[1] = int(aimed[1]) + int(b.stats.hits) - h0
			aimed[2] = int(aimed[2]) + int(b.stats.headshots) - hd0
			t += get_physics_process_delta_time()
		Engine.time_scale = 1.0
		p.move_dir = Vector2.ZERO
		var hits := int(still[0]) + int(strafe[0])
		var heads := int(still[1]) + int(strafe[1])
		var share := heads / float(maxi(hits, 1))
		var level_name := ["EASY", "NORMAL", "HARD"][level] as String
		var lim: Array = BOT_HEAD[level]
		var shots := int(by_aim[true][0]) + int(by_aim[false][0])
		at.log_line("HEAD BOT %s: %d of %d hits on the head (%.0f %%; standing %d/%d, strafing %d/%d; aimed at the head: %d shots, %d hits, %d on the head; at the body: %d shots, %d hits, %d on the head; %.1f m away on average)"
			% [level_name, heads, hits, share * 100.0, still[1], still[0], strafe[1], strafe[0],
			by_aim[true][0], by_aim[true][1], by_aim[true][2], by_aim[false][0], by_aim[false][1], by_aim[false][2], dist_sum / maxf(shots, 1.0)])
		_expect(hits >= 40 and share >= float(lim[0]) and share <= float(lim[1]),
			"a %s bot's hits on the head: %.0f %% (want %.0f-%.0f %%, of at least 40 hits)" % [level_name, share * 100.0, float(lim[0]) * 100.0, float(lim[1]) * 100.0])
	b.frozen = true
	p.endless_hp = false
