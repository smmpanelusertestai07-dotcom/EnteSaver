extends Node
## Headshots take the head (runs inside the game, headless is fine):
##   godot --headless --path . -- --autotest=script:res://tests/head_share_check.gd
## - the head's hit zone fits the head the mesh has: the skin and hair skinned to the head bone,
##   measured on a fighter standing in the arena, reach from the chin to the crown; the zone's sphere
##   ends within FIT_END_M of both and is at most FIT_SPARE_M wider than the head on either side; in
##   ROOKIE (the old outfits' one body) and in every outfit with a body of its own (FIT_BUNDLES,
##   scripts/bundle_body.gd: its one mesh, the mask, visor and hair tips the fitter weights to the
##   head left out, BODY_TIP_SHARE at the chin and at the crown)
## The player's rules (Player.ASSIST, DRAG_HEAD_*), on a target 10-16 m away in NIGHT ALPHA's body
## whatever outfit the arena gave the bot (TARGET_BUNDLE: the same bullets every run; every body is
## fitted onto our skeleton as it is, so its zones are ROOKIE's, placed and sized: no outfit is a
## smaller target, tests/body_parity_unit.gd):
## - no drag: FIRE held on the chest (bursts of the rifles and an SMG) lands on the body; at most
##   NO_DRAG_HEAD_MAX of the hits are headshots (the spread and the kick's own share)
## - every pickable gun, its first shot of a press (deterministic): no drag = not the head; a flick
##   with the press = the head (the shotguns' centre pellets); a flick on the look area just before
##   the press = the head; a flick that goes far over the head = not the head; a tiny one = the body
## - random upward thumb drags on FIRE from the chest (seeded: 2 to 70 % of the screen height, up
##   to 40 % of that sideways, a quick flick to a half-second drag): the first shot of at least
##   DRAG_FIRST_MIN of the right-sized ones (10 to 40 %) is a headshot; the head is no lasting lock:
##   a flick gives at most one drag headshot (the rest of the burst is the body hold's), and of all
##   the hits of those bursts at most BURST_HEAD_MAX are on the head
## - bots shoot at the player (standing still, then strafing) from where they choose to fight: the
##   share of a level's hits on the head is in BOT_HEAD[level]. Long runs give NORMAL about 11 % and
##   HARD about 22 %, but where a bot ends up fighting swings one run's share a lot, so the bands
##   only catch a head-hunter or a bot that never finds the head. LW_HEAD_BOT_S sets the game
##   seconds each level shoots (longer: steadier numbers).
## The player's random numbers (spread, kick) are seeded at the start of each of its parts (SEED),
## so those parts fire the same bullets every run (three runs measured the same numbers to the hit).
## Prints the measured numbers ("HEAD ..." lines) and "HEAD SHARE DONE bad=N"; exits with N.

const FIT_END_M := 0.02
const FIT_SPARE_M := 0.04
## The outfits whose head is measured: ROOKIE and those with a body of their own (bots wear BLAZE
## RUNNER, VOID PHANTOM and GOLD STRIKE too).
const FIT_BUNDLES := ["default", "wolf", "blaze", "phantom", "strike"]
## A body's share of its head's vertices left out at the chin and at the crown (tests/bundle_body_unit.gd).
const BODY_TIP_SHARE := 0.01
## What the target wears while it is shot at (a body: the shooting covers one too; LW_HEAD_TARGET
## another outfit's id, to compare).
const TARGET_BUNDLE := "wolf"
const DRAGS := 60
const NO_DRAG_HEAD_MAX := 0.15
const NO_DRAG_BURSTS := 8         # bursts of NO_DRAG_BURST_S per gun
const NO_DRAG_BURST_S := 1.0
const NO_DRAG_GUNS := ["ar", "ak", "smg"]
const DRAG_FIRST_MIN := 0.75
const BURST_HEAD_MAX := 0.5
const SEED := 20261205            # the player's random numbers at the start of each part
## [lowest, highest] share of a bot level's hits on the head (the levels by Bot.DIFF index).
const BOT_HEAD := {1: [0.03, 0.24], 2: [0.08, 0.42]}
const BOT_GAME_S := 120.0         # game seconds a level shoots (half standing, half strafing)
const BOT_TIME_SCALE := 3.0

var bad := 0
var at: Node
var arena_node: Node


func run(autotest: Node) -> int:
	at = autotest
	Game.settings.difficulty = 1
	Game.goto_arena()
	await at.wait(1.0)
	var arena: Node = get_tree().current_scene
	arena_node = arena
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
	for id: String in FIT_BUNDLES:
		await _dress(b, id)
		_check_head_fit(b)
	var target := OS.get_environment("LW_HEAD_TARGET")
	await _dress(b, target if target != "" else TARGET_BUNDLE)
	at.log_line("HEAD target wears %s" % b.model.bundle)
	if not await _place(arena, p, b):
		_expect(false, "found a spot 10-16 m ahead in clear view")
		return _done()
	await _check_no_drag(p, b)
	await _check_first_shots(p, b)
	p.set_loadout("ar")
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
## head's hit zone: along the head's up from the chin to the crown, and its widest half width. On a
## body of its own (scripts/bundle_body.gd) its one mesh, BODY_TIP_SHARE left out at the chin and at
## the crown.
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
	var body := m.bundle_body.mesh_instance() if m.bundle_body != null else null
	var ups := PackedFloat32Array()
	var sides := PackedFloat32Array()
	for mesh_name: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[mesh_name]
		if not mi.visible or mi.skin == null:
			continue
		if mi != body and (body != null or not (mesh_name.begins_with("Body_") or mesh_name.begins_with("Hair"))):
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
				ups.append(d.dot(up))
				sides.append(absf(d.dot(side)))
	var n := ups.size()
	ups.sort()
	sides.sort()
	var cut := int(n * BODY_TIP_SHARE) if body != null else 0
	var lo := ups[cut] if n > 0 else INF
	var hi := ups[n - 1 - cut] if n > 0 else -INF
	var half := sides[n - 1] if n > 0 else 0.0
	var who := String(CharacterModel.bundle_info(m.bundle).get("name", m.bundle))
	_expect(n > 1000, "%s: measured the head: %d vertices of %s on the head bone" % [who, n, "its body" if body else "skin and hair"])
	at.log_line("HEAD FIT %s: head %.3f m tall (chin %.3f, crown %+.3f m from the zone's centre), %.3f m wide; zone radius %.3f m, centre %.3f m above the head bone"
		% [who, hi - lo, lo, hi, half * 2.0, r, (c - head_xf.origin).dot(up)])
	_expect(absf(-r - lo) <= FIT_END_M and absf(r - hi) <= FIT_END_M,
		"%s: the head zone reaches from the chin to the crown (its ends %+.3f and %+.3f m off)" % [who, -r - lo, r - hi])
	_expect(r - half <= FIT_SPARE_M, "%s: the head zone is at most %.2f m wider than the head on a side (%.3f m)" % [who, FIT_SPARE_M, r - half])


## Dresses the bot in an outfit and builds its hit zones again (Fighter._build_hitboxes sizes them
## on the outfit's bones once, when the fighter is made; its own shots pass through them, as
## Fighter.setup_fighter lets them), then lets the clips pose it.
func _dress(f: Fighter, bundle: String) -> void:
	if f.model.bundle != bundle:
		f.model.apply_bundle(bundle)
		f.bundle_id = bundle
		var old: Array[RID] = []
		for hb: Area3D in f.hitboxes:
			old.append(hb.get_rid())
			hb.free()
		f.hitboxes.clear()
		f._boxes.clear()
		f._build_hitboxes()
		var keep: Array[RID] = []
		for rid: RID in f._exclude:
			if not rid in old:
				keep.append(rid)
		for hb: Area3D in f.hitboxes:
			keep.append(hb.get_rid())
		f._exclude = keep
	await at.wait(0.3)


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


## Aims at the chest afresh (the camera sits on the shoulder: re-aimed once it has moved), the gun
## full and ready.
func _ready_shot(p: Player, b: Bot) -> void:
	arena_node.set("elapsed", 1.0)            # (no zone, no clock: the round goes on)
	arena_node.set("time_left", 100.0)
	for k in 3:
		_aim_at(p, b.chest_position())
		await get_tree().process_frame
		await get_tree().physics_frame
	var w := p.weapon()
	w.cancel_reload()
	w.ammo = int(w.def.mag)
	w.cooldown = 0.0
	w.since_shot = 99.0
	w.bloom = 0.0
	w.burst = 0


## FIRE held on the chest with no drag, bursts of each of NO_DRAG_GUNS: the hits on the head.
func _check_no_drag(p: Player, b: Bot) -> void:
	b.endless_hp = true                  # hits count, its HP stays
	b.invulnerable = false
	p.rng.seed = SEED
	var hits := 0
	var heads := 0
	var rows := PackedStringArray()
	for gun: String in NO_DRAG_GUNS:
		p.set_loadout(gun)
		await at.wait(0.5)
		var h0 := int(p.stats.hits)
		var hd0 := int(p.stats.headshots)
		var s0 := int(p.stats.shots)
		for i in NO_DRAG_BURSTS:
			await _ready_shot(p, b)
			p.set_firing(true)
			await at.wait(NO_DRAG_BURST_S)
			p.set_firing(false)
			await at.wait(0.35)
		var gh := int(p.stats.hits) - h0
		var ghd := int(p.stats.headshots) - hd0
		hits += gh
		heads += ghd
		rows.append("%s %d/%d of %d shots" % [gun, ghd, gh, int(p.stats.shots) - s0])
	b.endless_hp = false
	b.invulnerable = true
	var share := heads / float(maxi(hits, 1))
	at.log_line("HEAD NO DRAG: %d of %d hits on the head (%.0f %%; %s)" % [heads, hits, share * 100.0, ", ".join(rows)])
	_expect(hits >= 100 and share <= NO_DRAG_HEAD_MAX,
		"no drag, FIRE held on the body: %.0f %% of the hits on the head (want at most %.0f %%, of at least 100 hits)" % [share * 100.0, NO_DRAG_HEAD_MAX * 100.0])


## The first shot of a press with each pickable gun (deterministic): "still" (no drag), "flick" (8 %
## of the screen up in 4 ticks with the press), "before" (the same flick on the look area, then
## FIRE the next tick), "tiny" (1.5 % with the press), "over" (60 % on the look area in 4 ticks,
## then FIRE: far over the head). A sniper from the hip may miss without a drag (its spread).
## What it hit: "head", "body", "miss" or "none" (no shot).
func _check_first_shots(p: Player, b: Bot) -> void:
	var vh := get_viewport().get_visible_rect().size.y
	var scope_hold: bool = Game.settings.hold_fire_scope
	Game.settings.hold_fire_scope = false            # (a sniper's press fires from the hip)
	b.endless_hp = true
	b.invulnerable = false
	p.rng.seed = SEED
	var want := {"still": ["body"], "flick": ["head"], "before": ["head"], "tiny": ["body"], "over": ["miss", "body"]}
	var want_sniper := {"still": ["body", "miss"], "flick": ["head"], "before": ["head"], "tiny": ["body", "miss"], "over": ["miss", "body"]}
	for gun: String in Weapons.PICKABLE:
		p.set_loadout(gun)
		await at.wait(0.4)
		var got := PackedStringArray()
		var ok := true
		for trial: String in want:
			await _ready_shot(p, b)
			var s0 := int(p.stats.shots)
			var h0 := int(p.stats.hits)
			var hd0 := int(p.stats.headshots)
			var d0 := p.drag_shots
			var up := {"still": 0.0, "flick": 0.08, "before": 0.08, "tiny": 0.015, "over": 0.6}[trial] as float
			if trial == "before" or trial == "over":
				p.look_begin()
				for i in 4:
					p.add_look(Vector2(0, -up * vh / 4.0), false)
					await get_tree().physics_frame
				p.set_firing(true)
			else:
				p.set_firing(true)
				for i in 4:
					if up > 0.0:
						p.add_look(Vector2(0, -up * vh / 4.0), true)
					await get_tree().physics_frame
			for i in 40:
				if int(p.stats.shots) > s0:
					break
				await get_tree().physics_frame
			p.set_firing(false)
			var res := "none"
			if int(p.stats.shots) > s0:
				res = "head" if int(p.stats.headshots) > hd0 else ("body" if int(p.stats.hits) > h0 else "miss")
			got.append("%s=%s%s" % [trial, res, " (drag)" if p.drag_shots > d0 else ""])
			if not res in ((want_sniper if String(p.weapon().def["class"]) == "SNIPER" else want)[trial] as Array):
				ok = false
			await at.wait(0.15)
		_expect(ok, "%s first shot: %s (want still, tiny = body; flick, before = head; over = not the head)" % [gun, ", ".join(got)])
	Game.settings.hold_fire_scope = scope_hold
	b.endless_hp = false
	b.invulnerable = true


## Random upward drags on FIRE from the chest, as thumbs make them: the first shot, and what the
## bullets of the burst (the drag and 0.4 s after it) hit.
func _check_drags(p: Player, b: Bot) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 20261203
	var vh := get_viewport().get_visible_rect().size.y
	b.endless_hp = true                  # hits count, its HP stays
	b.invulnerable = false
	var proper := [0, 0]                 # right-sized drags (10 to 40 %): drags, first shot on the head
	var burst := [0, 0, 0]               # their bursts: shots, hits, headshots
	var by_len := {}                     # drag length band (10 % steps) -> [drags, first shot on the head]
	var flick_heads := [0, 0]            # drag headshots of all the drags, the most in one drag
	p.rng.seed = SEED
	for i in DRAGS:
		var up := rng.randf_range(0.02, 0.7)
		var sideways := up * rng.randf_range(-0.4, 0.4)
		var ticks := rng.randi_range(3, 30)
		await _ready_shot(p, b)
		var s0 := int(p.stats.shots)
		var h0 := int(p.stats.hits)
		var hd0 := int(p.stats.headshots)
		var d0 := p.drag_shots
		var first := ""
		p.set_firing(true)
		for k in ticks:
			p.add_look(Vector2(sideways * vh / ticks, -up * vh / ticks), true)
			await get_tree().physics_frame
			if first == "" and int(p.stats.shots) > s0:
				first = "head" if int(p.stats.headshots) > hd0 else "other"
		var t := 0.0
		while t < 0.4:
			await get_tree().physics_frame
			t += get_physics_process_delta_time()
			if first == "" and int(p.stats.shots) > s0:
				first = "head" if int(p.stats.headshots) > hd0 else "other"
		p.set_firing(false)
		flick_heads[0] += p.drag_shots - d0
		flick_heads[1] = maxi(flick_heads[1], p.drag_shots - d0)
		var band := int(up / 0.1)
		var row: Array = by_len.get(band, [0, 0])
		row[0] = int(row[0]) + 1
		row[1] = int(row[1]) + (1 if first == "head" else 0)
		by_len[band] = row
		if up >= 0.1 and up <= 0.4:
			proper[0] += 1
			proper[1] += 1 if first == "head" else 0
			burst[0] += int(p.stats.shots) - s0
			burst[1] += int(p.stats.hits) - h0
			burst[2] += int(p.stats.headshots) - hd0
		await at.wait(0.1)
	b.endless_hp = false
	b.invulnerable = true
	var bands := PackedStringArray()
	var keys := by_len.keys()
	keys.sort()
	for k: int in keys:
		bands.append("%d-%d%%: %d/%d" % [k * 10, k * 10 + 10, by_len[k][1], by_len[k][0]])
	var first_share: float = proper[1] / float(maxi(proper[0], 1))
	var burst_share: float = burst[2] / float(maxi(burst[1], 1))
	at.log_line("HEAD DRAGS: right-sized drags (10-40 %%): first shot on the head %d of %d (%.0f %%); their bursts %d shots, %d hits, %d on the head (%.0f %% of the hits)"
		% [proper[1], proper[0], first_share * 100.0, burst[0], burst[1], burst[2], burst_share * 100.0])
	at.log_line("HEAD DRAGS by length (first shot on the head / drags): " + ", ".join(bands))
	at.log_line("HEAD DRAGS: %d drag headshots in %d drags, at most %d in one" % [flick_heads[0], DRAGS, flick_heads[1]])
	_expect(proper[0] >= 10 and first_share >= DRAG_FIRST_MIN,
		"a right-sized drag's first shot is a headshot %.0f %% of the time (want at least %.0f %%)" % [first_share * 100.0, DRAG_FIRST_MIN * 100.0])
	_expect(flick_heads[1] <= 1, "a flick gives at most one drag headshot (%d at most)" % flick_heads[1])
	_expect(burst[1] >= 50 and burst_share <= BURST_HEAD_MAX,
		"no lasting head lock: %.0f %% of those bursts' hits on the head (want at most %.0f %%)" % [burst_share * 100.0, BURST_HEAD_MAX * 100.0])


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
