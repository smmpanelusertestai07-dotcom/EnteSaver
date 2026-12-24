extends Node
## Headshots take skill, the aim sticks to the body (runs inside the game, headless is fine):
##   godot --headless --path . -- --autotest=script:res://tests/head_share_check.gd
## - the head's hit zone fits the head the mesh has, in every outfit (CharacterModel.BUNDLE_INFO: a
##   bot draws one at random, an online opponent wears any): the skin and hair skinned to the head
##   bone (the old outfits wear ROOKIE's; the cap and the helmet hide the hair), or an outfit's body
##   of its own (scripts/bundle_body.gd: its one mesh, the mask, visor and hair tips the fitter
##   weights to the head left out, BODY_TIP_SHARE at the chin and at the crown), measured on a
##   fighter standing in the arena, reach from the chin to the crown; the zone's sphere ends within
##   FIT_END_M of both and is at most FIT_SPARE_M wider than the head on either side. That is the
##   one fit rule (head_fit measures, fits_ends and fits_width judge): tests/bundle_body_unit.gd
##   holds every outfit to it in the idle, the crouch and the prone, tests/meshy_char_unit.gd each
##   body's own file, tests/hero_body_unit.gd the built hair's crown (fits_crown), and
##   tools/character/make_hair.py builds the hair's crown under FIT_END_M
## The player's rules (Player.ASSIST, DRAG_HEAD_*, the recoil), on a target 10-16 m away in NIGHT ALPHA's body
## whatever outfit the arena gave the bot (TARGET_BUNDLE: the same bullets every run; every body is
## fitted onto our skeleton as it is, so its zones are ROOKIE's, placed and sized: no outfit is a
## smaller target, tests/body_parity_unit.gd):
## - no drag: FIRE held on the chest (bursts of the rifles and the SMGs, as long as thumbs hold it:
##   NO_DRAG_BURST_S in turn) lands on the body; the climb and the spread find the head now and
##   then: NO_DRAG_HEAD_MIN to NO_DRAG_HEAD_MAX of all the hits, and no gun more than NO_DRAG_GUN_MAX
##   of its own (each gun's share is logged); the same 20-25 m away (FAR_M: the spread is an angle,
##   the head is smaller there)
## - recoil, the assist off: every shot kicks the view (the punch, about the gun's recoil_v), a
##   burst climbs (at least RECOIL_CLIMB_MIN deg after a second of an automatic, the camera and the
##   bullets' line) and it comes back down between bursts (under RECOIL_LEFT_MAX of it 0.6 s after)
## - a strafing target (about 1.5 m each way, 13 m away): held FIRE follows it on the body (on it
##   STRAFE_ON_MIN of the ticks) without going to the head (at most STRAFE_HEAD_MAX of the hits)
## - every pickable gun, its first shot of a press (deterministic, the flicks in screen heights x the
##   gun's assist, FIRST_UP: the drag regions scale with it): no drag, a tiny or a short flick = the
##   body; a right-sized flick with the press = the head (the shotguns' centre pellets); the same
##   flick on the look area just before the press = the head; one that goes far over = not the head.
##   A sniper from the hip may miss without a drag (its spread); a shotgun's pellets may reach the
##   head by their own spread from a tiny or short flick (no drag headshot all the same)
## - random upward thumb drags on FIRE from the chest (seeded: 2 to 70 % of the screen height, up
##   to 40 % of that sideways, a quick flick to a half-second drag), sorted by the thumb's travel
##   when the first shot leaves (x the gun's assist): under DRAG_SHORT (too little) the first shot
##   is the head at most DRAG_MISS_MAX of the time; from DRAG_RIGHT[0] to DRAG_RIGHT[1] (the right
##   amount) at least DRAG_FIRST_MIN; over DRAG_LONG (too much: over the head) at most
##   DRAG_MISS_MAX. The head is no lasting lock: a flick gives at most one drag headshot (the rest of
##   the burst is the body hold's), and BURSTS quick right-sized flicks that stop on the head (the
##   whole travel spread over DRAG_RIGHT), each with FIRE held BURST_S after it: of all their hits
##   at most BURST_HEAD_MAX are on the head
## - in the middle of a burst (FIRE held FLICK_HOLD_S on the chest, the climb up near the head),
##   flicks too small for the head at the press (FIRST_UP tiny and short, x the gun's assist, one
##   every 0.25 s, FLICKS of them) fire no drag headshot and leave the head share in the no-drag
##   band (at most NO_DRAG_HEAD_MAX), for the automatics and the single-shot guns (FLICK_GUNS).
##   Together they raise the hold to the top of the body (as a slow drag does), where a gun with a
##   wide spread finds the head more often than from the chest: no gun over FLICK_GUN_MAX of its
##   own hits (a sure drag headshot from such flicks, the bug this part catches, gave 24-54 %).
##   A deliberate drag still takes the head there: FIRE held FLICK_HOLD_S, then one right-sized
##   flick (FIRST_UP flick) fires its one drag headshot, every time, for each of FLICK_GUNS that
##   fires again within Player.DRAG_HEAD_WINDOW (the automatics: FLICK_RIGHT_BURSTS each)
## - close (NEAR_M): held FIRE with no drag never leaves the body (the climb included, also over a
##   long burst, NEAR_BURST_S in turn: every tick of every burst the aim's line is on it) and at
##   most NEAR_HEAD_MAX of the hits are on the head
## - a body lying down (prone, as every knocked fighter is; side-on, head toward and head away,
##   about PRONE_M away), whose head is not over its chest on screen: held FIRE with no drag never
##   lets the climb go under 0 (it would push the line under the chest), the line never goes more
##   than PRONE_LOW_M under the chest, and at least PRONE_HIT_MIN of the shots hit (as standing)
## - bots shoot at the player (standing still, then strafing) from where they choose to fight: the
##   share of a level's hits on the head is in BOT_HEAD[level]. Long runs give NORMAL about 11 % and
##   HARD about 22 %, but where a bot ends up fighting swings one run's share a lot, so the bands
##   only catch a head-hunter or a bot that never finds the head. LW_HEAD_BOT_S sets the game
##   seconds each level shoots (longer: steadier numbers).
## The player's random numbers (spread, kick) are seeded at the start of each of its parts (SEED),
## so each part draws the same numbers every run. Its bullets still differ a little from run to
## run: the climb's recovery (Player._process), the target's idle and flinch animations and the
## waits between bursts follow the drawn frames, whose timing moves with the machine's load, and a
## hit starts a flinch only after the last one by the wall clock (CharacterModel.play_hit); a
## bullet near the head's edge can land on either side. Repeated runs differ by a few hits per
## part; every bound keeps a margin over that.
## Prints the measured numbers ("HEAD ..." lines) and "HEAD SHARE DONE bad=N"; exits with N.

## The head zone's fit (fits_ends, fits_width): its ends within FIT_END_M of the chin and of the
## crown, at most FIT_SPARE_M wider than the head on a side.
const FIT_END_M := 0.02
const FIT_SPARE_M := 0.04
## A body's share of its head's vertices left out at the chin and at the crown (head_fit): a body of
## its own (tools/character/meshy_fit.py) weights the tips of a mask, a visor or a hair spike to the
## head too, 1.5-4 cm past the chin or the crown.
const BODY_TIP_SHARE := 0.01
## The fewest of the head's vertices head_fit must find for a measure (ROOKIE's head and hair, a body's head).
const FIT_MIN_VERTICES := 1000
## What the target wears while it is shot at (a body: the shooting covers one too; LW_HEAD_TARGET
## another outfit's id, to compare).
const TARGET_BUNDLE := "wolf"
const NO_DRAG_HEAD_MIN := 0.0          # (most guns do not climb: no bullet need reach the head)
const NO_DRAG_HEAD_MAX := 0.10
const NO_DRAG_GUN_MAX := 0.15     # one gun's own share (about 80 hits each: the band is wider than the pool's)
const NO_DRAG_BURSTS := 8         # bursts per gun, NO_DRAG_BURST_S long in turn
const NO_DRAG_BURST_S := [0.6, 1.0, 1.4, 1.8]
const NO_DRAG_GUNS := ["ar", "ak", "smg", "groza", "bizon"]
const FAR_M := [20.0, 25.0]
const RECOIL_GUNS := ["groza", "m1917", "sg"]          # (the ones whose kick climbs)
const RECOIL_CLIMB_MIN := 1.0     # deg after a second of an automatic (the single shots: 0.5)
const RECOIL_LEFT_MAX := 0.15
const STRAFE_ON_MIN := 0.8
const STRAFE_HEAD_MAX := 0.10
## The first shot's flicks: screen heights x the gun's assist (Player._assist_strength, at most 1)
const FIRST_UP := {"still": 0.0, "tiny": 0.03, "short": 0.05, "flick": 0.16, "before": 0.16, "over": 0.45}
const DRAGS := 80
const DRAG_SHORT := 0.05          # the thumb's travel at the first shot, x the gun's assist
const DRAG_RIGHT := [0.11, 0.245]
const DRAG_LONG := 0.36
const DRAG_FIRST_MIN := 0.75
const DRAG_MISS_MAX := 0.1
const BURSTS := 12               # quick right-sized flicks that stop on the head, each followed by
const BURST_S := 1.0              # ... s of FIRE held
const BURST_HEAD_MAX := 0.5
const FLICK_GUNS := ["ar", "ak", "smg", "pistol", "sidearm"]
const FLICK_BURSTS := 4           # bursts per gun: FIRE held FLICK_HOLD_S with no drag, then FLICKS small flicks
const FLICK_HOLD_S := 0.8
const FLICKS := 7
const FLICK_GUN_MAX := 0.2       # one gun's own share with the flicks (about 75 hits each)
const FLICK_RIGHT_BURSTS := 3     # bursts per gun: FIRE held FLICK_HOLD_S, then one right-sized flick
const NEAR_M := 6.0
const NEAR_BURST_S := [1.0, 2.0]
const NEAR_HEAD_MAX := 0.02
const PRONE_M := 10.0
const PRONE_GUNS := ["smg", "ar", "ak"]
const PRONE_LOW_M := 0.02         # (the hold keeps it within a few mm; a climb under 0 took it 5-16 cm under)
const PRONE_HIT_MIN := 0.95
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
	await at.wait(0.6)                   # (frozen at once in the fight: it stops and stands first)
	for info: Dictionary in CharacterModel.BUNDLE_INFO:
		await _dress(b, String(info.id))
		_check_head_fit(b)
	var target := OS.get_environment("LW_HEAD_TARGET")
	await _dress(b, target if target != "" else TARGET_BUNDLE)
	at.log_line("HEAD target wears %s" % b.model.bundle)
	if not await _place(arena, p, b):
		_expect(false, "found a spot 10-16 m ahead in clear view")
		return _done()
	await _check_no_drag(p, b, "")
	await _check_recoil(p, b)
	await _check_strafe(p, b)
	await _check_first_shots(p, b)
	p.set_loadout("ar")
	await _check_drags(p, b)
	await _check_flick_bursts(p, b)
	await _check_near(arena, p, b)
	# (the far end first: the spread is an angle and the head is small there, so a climb that keeps
	# too near the head shows most there)
	if await _place(arena, p, b, [24.0, 22.0, 23.0, 21.0], 1.0):
		await _check_no_drag(p, b, " FAR")
	else:
		_expect(false, "found a spot %.0f-%.0f m ahead in clear view" % FAR_M)
	await _check_prone(arena, p, b)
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
## fighter's head zone (put on the pose first): {} without a head bone, else "r" the zone's radius,
## "lo" the chin and "hi" the crown along the head's up from the zone's centre, "half" the head's
## widest half width across the head bone's x, "lift" the centre's height over the head bone (m),
## "n" the vertices measured and "body" true on a body of its own (scripts/bundle_body.gd: its one
## mesh, BODY_TIP_SHARE of them left out at the chin and at the crown), false on the skin (Body_*)
## and hair (Hair*) meshes the outfit shows.
static func head_fit(f: Fighter) -> Dictionary:
	var m := f.model
	var sk := m.skeleton
	if sk == null or not m.bone_idx.has("head"):
		return {}
	var head_i: int = m.bone_idx["head"]
	# The zones are put on the bones once a frame (Fighter._process), so they can trail the pose
	# measured here by a frame: put them on it first (one run read the zone 0.04 m off the head of a
	# fighter that was still moving).
	f.call("_update_hitboxes")
	var zone: Area3D = f.hitboxes.filter(func(hb: Area3D) -> bool: return hb.name == "HB_head")[0]
	var r := ((zone.get_child(0) as CollisionShape3D).shape as SphereShape3D).radius
	var c := zone.global_position
	var up := m.head_up()
	var head_xf := sk.global_transform * sk.get_bone_global_pose(head_i)
	var side := head_xf.basis.x.normalized()
	var to_world := sk.global_transform
	var body := m.bundle_body.mesh_instance() if m.bundle_body != null else null
	var ups := PackedFloat32Array()
	var sides := PackedFloat32Array()
	for mesh_name: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[mesh_name]
		if not mi.visible or mi.skin == null:
			continue
		if mi != body and (body != null or not (mesh_name.begins_with("Body_") or mesh_name.begins_with("Hair"))):
			continue
		# each bind's bone and its pose x bind pose, once per mesh
		var bone_of := PackedInt32Array()
		var xf: Array[Transform3D] = []
		for bind in mi.skin.get_bind_count():
			var bone := mi.skin.get_bind_bone(bind)
			if bone < 0:
				bone = sk.find_bone(mi.skin.get_bind_name(bind))
			bone_of.append(bone)
			xf.append(sk.get_bone_global_pose(bone) * mi.skin.get_bind_pose(bind))
		for s in mi.mesh.get_surface_count():
			var arr := mi.mesh.surface_get_arrays(s)
			var verts: PackedVector3Array = arr[Mesh.ARRAY_VERTEX]
			var bones: PackedInt32Array = arr[Mesh.ARRAY_BONES]
			var weights: PackedFloat32Array = arr[Mesh.ARRAY_WEIGHTS]
			if bones.is_empty():
				continue
			var per := bones.size() / verts.size()
			for v in verts.size():
				var best := -1
				var best_w := 0.0
				for k in per:
					if weights[v * per + k] > best_w:
						best_w = weights[v * per + k]
						best = bone_of[bones[v * per + k]]
				if best != head_i:
					continue
				var pos := Vector3.ZERO
				var wsum := 0.0
				for k in per:
					var w := weights[v * per + k]
					if w > 0.0:
						pos += (xf[bones[v * per + k]] * verts[v]) * w
						wsum += w
				var d := to_world * (pos / maxf(wsum, 1e-6)) - c
				ups.append(d.dot(up))
				sides.append(absf(d.dot(side)))
	var n := ups.size()
	ups.sort()
	sides.sort()
	var cut := int(n * BODY_TIP_SHARE) if body != null else 0
	return {"r": r, "lo": ups[cut] if n > 0 else INF, "hi": ups[n - 1 - cut] if n > 0 else -INF,
		"half": sides[n - 1] if n > 0 else 0.0, "lift": (c - head_xf.origin).dot(up), "n": n, "body": body != null}


## The head zone's ends: its sphere of radius r ends within FIT_END_M of the chin (lo) and of the
## crown (hi), both along the head's up from its centre.
static func fits_ends(r: float, lo: float, hi: float) -> bool:
	return absf(-r - lo) <= FIT_END_M and fits_crown(r, hi)


## The crown's end alone (tests/hero_body_unit.gd: the hair's crown, built at rest).
static func fits_crown(r: float, hi: float) -> bool:
	return absf(r - hi) <= FIT_END_M


## The head zone's width: at most FIT_SPARE_M wider than the head's widest half (half) on a side.
static func fits_width(r: float, half: float) -> bool:
	return r - half <= FIT_SPARE_M


## head_fit on the bot in the outfit it wears, judged by fits_ends and fits_width: a "HEAD FIT" line
## and three checks.
func _check_head_fit(f: Fighter) -> void:
	var m := f.model
	var who := "%s (%s)" % [String(CharacterModel.bundle_info(m.bundle).get("name", m.bundle)), m.bundle]
	var fit := head_fit(f)
	if fit.is_empty():
		_expect(false, "%s: the character has a head bone" % who)
		return
	var r: float = fit.r
	var lo: float = fit.lo
	var hi: float = fit.hi
	var half: float = fit.half
	_expect(int(fit.n) > FIT_MIN_VERTICES, "%s: measured the head: %d vertices of %s on the head bone (want over %d)"
		% [who, fit.n, "its body" if fit.body else "skin and hair", FIT_MIN_VERTICES])
	at.log_line("HEAD FIT %s: head %.3f m tall (chin %+.4f, crown %+.4f m from the zone's centre), %.3f m wide; zone radius %.3f m, centre %.3f m above the head bone"
		% [who, hi - lo, lo, hi, half * 2.0, r, fit.lift])
	_expect(fits_ends(r, lo, hi),
		"%s: the head zone reaches from the chin to the crown (its ends %+.4f and %+.4f m off, at most %.2f)" % [who, -r - lo, r - hi, FIT_END_M])
	_expect(fits_width(r, half), "%s: the head zone is at most %.2f m wider than the head on a side (%.3f m)" % [who, FIT_SPARE_M, r - half])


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


## The bot frozen 10-16 m ahead (or at one of dists, within tol) where the player's eye and the
## crosshair's ray (from the shoulder camera) see its head and chest (as the aim check stands it).
func _place(arena: Node, p: Player, b: Bot, dists := [14.0, 12.0, 16.0, 10.0], tol := 3.0) -> bool:
	for dist: float in dists:
		for ang in [0.0, 12.0, -12.0, 25.0, -25.0, 40.0, -40.0, 60.0, -60.0, 90.0, -90.0, 180.0, 135.0, -135.0]:
			var dir := Vector3(0, 0, -1).rotated(Vector3.UP, p.aim_yaw + deg_to_rad(ang))
			b.global_position = arena.call("closest_nav_point", p.global_position + dir * dist)
			b.velocity = Vector3.ZERO
			await at.wait(0.25)
			if absf(p.global_position.distance_to(b.global_position) - dist) < tol \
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


## The aim's line (the camera without the drawn punch, the climb in it) on b: 0 the chest, 1 the
## head band's bottom (Player._aim_angles_for gives the aim that puts the camera on a point).
func _aim_height(p: Player, b: Fighter) -> float:
	_aim_camera(p)
	var chest: Vector2 = p.call("_aim_angles_for", b.chest_position())
	var lo: Vector2 = p.call("_aim_angles_for", b.head_position() - Vector3.UP * Fighter.HEAD_RADIUS)
	return (p.aim_pitch - chest.y) / maxf(lo.y - chest.y, 1e-5)


## Turns the camera to the aim of this moment, as the player does before every shot and assist
## tick (Player._sync_aim_rig): the frames draw the punch on it too, which swings the camera on
## its arm (about 6 cm a degree), so angles taken from there mix a kicked camera with an aim
## without the kick. The next frame draws the punch again.
func _aim_camera(p: Player) -> void:
	p.call("_sync_aim_rig")


## The gun's assist (Player._assist_strength, at most 1): the drag regions' shares of the screen
## scale with it, so the flicks of the checks do too.
func _assist_k(p: Player) -> float:
	return clampf(float(p.call("_assist_strength")), 0.0, 1.0)


## Aims at the chest afresh (the camera sits on the shoulder: re-aimed once it has moved), the gun
## full and ready.
func _ready_shot(p: Player, b: Bot) -> void:
	arena_node.set("elapsed", 1.0)            # (no zone, no clock: the round goes on)
	arena_node.set("time_left", 100.0)
	p.recoil_pitch = 0.0                      # (a press after a pause: the last burst's climb is gone)
	p.recoil_yaw = 0.0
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


## FIRE held on the chest with no drag, bursts of each of NO_DRAG_GUNS: the hits on the head, all
## of them and each gun's. `tag` names the range in the log (" FAR": 20-25 m).
func _check_no_drag(p: Player, b: Bot, tag: String) -> void:
	var dist := p.global_position.distance_to(b.global_position)
	b.endless_hp = true                  # hits count, its HP stays
	b.invulnerable = false
	p.rng.seed = SEED
	var hits := 0
	var heads := 0
	var worst := 0.0
	var worst_gun := ""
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
			var t := 0.0
			while t < float(NO_DRAG_BURST_S[i % NO_DRAG_BURST_S.size()]):
				await get_tree().physics_frame
				t += get_physics_process_delta_time()
			p.set_firing(false)
			await at.wait(0.35)
		var gh := int(p.stats.hits) - h0
		var ghd := int(p.stats.headshots) - hd0
		hits += gh
		heads += ghd
		var gun_share := ghd / float(maxi(gh, 1))
		if gun_share >= worst:
			worst = gun_share
			worst_gun = gun
		rows.append("%s %d/%d (%.1f %%) of %d shots" % [gun, ghd, gh, gun_share * 100.0, int(p.stats.shots) - s0])
	b.endless_hp = false
	b.invulnerable = true
	var share := heads / float(maxi(hits, 1))
	at.log_line("HEAD NO DRAG%s (%.1f m): %d of %d hits on the head (%.1f %%; %s)" % [tag, dist, heads, hits, share * 100.0, ", ".join(rows)])
	_expect(hits >= 100 and share >= NO_DRAG_HEAD_MIN and share <= NO_DRAG_HEAD_MAX and worst <= NO_DRAG_GUN_MAX,
		"no drag, FIRE held on the body %.0f m away: %.1f %% of the hits on the head, %s's %.1f %% the most of a gun (want %.0f-%.0f %%: now and then, of at least 100 hits; no gun over %.0f %%)"
		% [dist, share * 100.0, worst_gun, worst * 100.0, NO_DRAG_HEAD_MIN * 100.0, NO_DRAG_HEAD_MAX * 100.0, NO_DRAG_GUN_MAX * 100.0])


## Recoil with the assist off (what the thumb pulls down against): each of RECOIL_GUNS fires for a
## second at the chest (a single-shot gun as fast as it goes): the punch (the view's kick, drawn
## only) at its highest, the climb (recoil_pitch: the camera and the bullets' line) at the end of
## an automatic's burst (a single shot's own climb: its highest), and what is left 0.6 s after.
func _check_recoil(p: Player, b: Bot) -> void:
	p.assist_on = false
	p.rng.seed = SEED
	var rows := PackedStringArray()
	var ok := true
	for gun: String in RECOIL_GUNS:
		p.set_loadout(gun)
		await at.wait(0.4)
		await _ready_shot(p, b)
		var d := p.weapon().def
		var auto := bool(d.auto)
		var punch := 0.0
		var peak := 0.0
		var s0 := int(p.stats.shots)
		p.set_firing(true)
		var t := 0.0
		while t < 1.0:
			await get_tree().physics_frame
			t += get_physics_process_delta_time()
			punch = maxf(punch, float(p.get("_punch")))
			peak = maxf(peak, p.recoil_pitch)
			if not auto and int(p.stats.shots) > s0 and p.weapon().cooldown <= 0.0:
				p.set_firing(false)          # (a single-shot gun: the next press)
				p.set_firing(true)
		var shots := int(p.stats.shots) - s0
		var end := p.recoil_pitch
		p.set_firing(false)
		await at.wait(0.6)
		var climb := end if auto else peak
		var want_climb := RECOIL_CLIMB_MIN if auto else 0.5 * float(d.recoil_v)
		var left := p.recoil_pitch / maxf(peak, 1e-3)
		var good := shots >= 2 and punch >= 0.6 * float(d.recoil_v) and climb >= want_climb and left <= RECOIL_LEFT_MAX
		ok = ok and good
		rows.append("%s%s %d shots: punch %.2f, climb %.2f, %.0f %% left" % ["" if good else "BAD ", gun, shots, punch, climb, left * 100.0])
	p.assist_on = true
	at.log_line("HEAD RECOIL (deg, the assist off): " + "; ".join(rows))
	_expect(ok, "recoil: every shot kicks the view (punch >= 0.6 x recoil_v), a burst climbs (an automatic >= %.1f deg in 1 s, a single shot >= 0.5 x recoil_v) and comes back (<= %.0f %% left 0.6 s after)"
		% [RECOIL_CLIMB_MIN, RECOIL_LEFT_MAX * 100.0])


## A target strafing about 1.5 m each way (up to about 5 m/s, the run's speed): held FIRE with no
## drag (each of NO_DRAG_GUNS) follows it on the body and does not go to its head.
func _check_strafe(p: Player, b: Bot) -> void:
	b.endless_hp = true
	b.invulnerable = false
	p.rng.seed = SEED
	var base := b.global_position
	var side := p.camera.global_basis.x
	side.y = 0.0
	side = side.normalized()
	var ticks := 0
	var on := 0
	var shots := 0
	var hits := 0
	var heads := 0
	for gun: String in NO_DRAG_GUNS:
		p.set_loadout(gun)
		await at.wait(0.4)
		for i in 3:
			var phase := i * 2.1
			b.global_position = base + side * sin(phase) * 1.5
			await _ready_shot(p, b)
			var s0 := int(p.stats.shots)
			var h0 := int(p.stats.hits)
			var hd0 := int(p.stats.headshots)
			p.set_firing(true)
			for k in 72:
				b.global_position = base + side * sin(phase + k / 60.0 * 3.5) * 1.5
				await get_tree().physics_frame
				ticks += 1
				on += 1 if p.crosshair_on_target else 0
			p.set_firing(false)
			shots += int(p.stats.shots) - s0
			hits += int(p.stats.hits) - h0
			heads += int(p.stats.headshots) - hd0
			await at.wait(0.3)
	b.global_position = base
	b.velocity = Vector3.ZERO
	await at.wait(0.3)
	b.endless_hp = false
	b.invulnerable = true
	var on_share := on / float(maxi(ticks, 1))
	var head_share := heads / float(maxi(hits, 1))
	at.log_line("HEAD STRAFE: on the target %.0f %% of %d ticks; %d shots, %d hits, %d on the head (%.1f %% of the hits)"
		% [on_share * 100.0, ticks, shots, hits, heads, head_share * 100.0])
	_expect(on_share >= STRAFE_ON_MIN and hits >= shots / 2 and head_share <= STRAFE_HEAD_MAX,
		"a strafing target: held FIRE stays on it %.0f %% of the time (want %.0f %%), half the shots or more hit, %.1f %% of the hits on the head (want at most %.0f %%)"
		% [on_share * 100.0, STRAFE_ON_MIN * 100.0, head_share * 100.0, STRAFE_HEAD_MAX * 100.0])


## Close (NEAR_M): held FIRE with no drag (each of NO_DRAG_GUNS) never leaves the body - every
## tick of every burst the aim's line is on it, the climb included - and hardly finds the head.
func _check_near(arena: Node, p: Player, b: Bot) -> void:
	if not await _place(arena, p, b, [NEAR_M], 1.0):
		_expect(false, "found a spot %.0f m ahead in clear view" % NEAR_M)
		return
	at.log_line("HEAD placed the target %.1f m away" % p.global_position.distance_to(b.global_position))
	b.endless_hp = true
	b.invulnerable = false
	p.rng.seed = SEED
	var ticks := 0
	var off := 0
	var hits := 0
	var heads := 0
	var rows := PackedStringArray()
	for gun: String in NO_DRAG_GUNS:
		p.set_loadout(gun)
		await at.wait(0.4)
		var h0 := int(p.stats.hits)
		var hd0 := int(p.stats.headshots)
		var top := -INF
		for i in 4:
			await _ready_shot(p, b)
			p.set_firing(true)
			var t := 0.0
			while t < float(NEAR_BURST_S[i % NEAR_BURST_S.size()]):
				await get_tree().physics_frame
				t += get_physics_process_delta_time()
				ticks += 1
				off += 0 if p.aim_zone == "body" else 1
				top = maxf(top, _aim_height(p, b))
			p.set_firing(false)
			await at.wait(0.35)
		hits += int(p.stats.hits) - h0
		heads += int(p.stats.headshots) - hd0
		rows.append("%s %d/%d, the aim's line at most %.2f of the way to the head" % [gun, int(p.stats.headshots) - hd0, int(p.stats.hits) - h0, top])
	b.endless_hp = false
	b.invulnerable = true
	var share := heads / float(maxi(hits, 1))
	at.log_line("HEAD NEAR: %d of %d hits on the head (%s); %d of %d ticks off the body" % [heads, hits, "; ".join(rows), off, ticks])
	_expect(hits >= 100 and off == 0 and share <= NEAR_HEAD_MAX,
		"%.0f m, no drag: the aim never leaves the body (%d ticks off it), %.1f %% of the hits on the head (want at most %.0f %%)"
		% [NEAR_M, off, share * 100.0, NEAR_HEAD_MAX * 100.0])


## A body lying down (prone, as every knocked fighter lies) PRONE_M away, side-on, its head toward
## the player and away: its head band is not over its chest on screen. FIRE held on it with no
## drag (each of PRONE_GUNS, bursts of 1 s): the climb never goes under 0 (Player._climb_top),
## the aim's line never more than PRONE_LOW_M under the chest, and the shots hit as on a body
## standing.
func _check_prone(arena: Node, p: Player, b: Bot) -> void:
	var rows := PackedStringArray()
	var ok := true
	for facing: String in ["side", "toward", "away"]:
		if not await _place_prone(arena, p, b, facing):
			_expect(false, "found a spot %.0f m ahead for a body lying %s in clear view" % [PRONE_M, facing])
			continue
		var dist := p.global_position.distance_to(b.global_position)
		b.endless_hp = true
		b.invulnerable = false
		p.rng.seed = SEED
		var shots := 0
		var hits := 0
		var climb_min := INF
		var low := INF                   # the aim's line over the chest at its lowest (m at the chest)
		for gun: String in PRONE_GUNS:
			p.set_loadout(gun)
			await at.wait(0.4)
			var s0 := int(p.stats.shots)
			var h0 := int(p.stats.hits)
			for i in 3:
				await _ready_shot(p, b)
				p.set_firing(true)
				var t := 0.0
				while t < 1.0:
					await get_tree().physics_frame
					t += get_physics_process_delta_time()
					climb_min = minf(climb_min, p.recoil_pitch)
					_aim_camera(p)
					var chest: Vector2 = p.call("_aim_angles_for", b.chest_position())
					low = minf(low, (p.aim_pitch - chest.y) * p.camera.global_position.distance_to(b.chest_position()))
				p.set_firing(false)
				await at.wait(0.35)
			shots += int(p.stats.shots) - s0
			hits += int(p.stats.hits) - h0
		b.endless_hp = false
		b.invulnerable = true
		var good := climb_min >= -1e-4 and low >= -PRONE_LOW_M and shots >= 40 and hits >= PRONE_HIT_MIN * shots
		ok = ok and good
		rows.append("%s%s %.1f m: %d of %d shots hit, the climb at least %+.2f deg, the line at least %+.3f m from the chest"
			% ["" if good else "BAD ", facing, dist, hits, shots, climb_min, low])
	b.set_stance(Fighter.Stance.STAND, true)
	at.log_line("HEAD PRONE (no drag): " + "; ".join(rows))
	_expect(ok, "a body lying down, no drag: the climb never under 0, the line never more than %.2f m under the chest, at least %.0f %% of the shots hit"
		% [PRONE_LOW_M, PRONE_HIT_MIN * 100.0])


## The bot lying down about PRONE_M ahead, its head toward the player, away or side-on (facing),
## where the player's eye and the crosshair's ray see its chest and its head.
func _place_prone(arena: Node, p: Player, b: Bot, facing: String) -> bool:
	for ang in [0.0, 12.0, -12.0, 25.0, -25.0, 40.0, -40.0, 60.0, -60.0, 90.0, -90.0, 135.0, -135.0, 180.0]:
		b.set_stance(Fighter.Stance.STAND, true)
		var dir := Vector3(0, 0, -1).rotated(Vector3.UP, p.aim_yaw + deg_to_rad(ang))
		b.global_position = arena.call("closest_nav_point", p.global_position + dir * PRONE_M)
		b.velocity = Vector3.ZERO
		await at.wait(0.25)
		if absf(p.global_position.distance_to(b.global_position) - PRONE_M) > 1.5:
			continue
		var to_p := p.global_position - b.global_position
		b.aim_yaw = atan2(-to_p.x, -to_p.z) + float({"toward": 0.0, "away": PI, "side": PI * 0.5}[facing])
		b.set_stance(Fighter.Stance.PRONE, true)
		await at.wait(0.8)
		if p.can_see(b.chest_position()) and p.can_see(b.head_position()) and await _ray_hits(p, b, b.chest_position()):
			return true
	b.set_stance(Fighter.Stance.STAND, true)
	return false


## The first shot of a press with each pickable gun (deterministic), the flicks FIRST_UP x the
## gun's assist: "still" (no drag), "tiny" and "short" (with the press), "flick" (4 ticks with the
## press: the head's middle), "before" (the same flick on the look area, then FIRE the next tick),
## "over" (on the look area in 4 ticks, then FIRE: far over the head). Only "flick" and "before"
## fire a drag headshot. A sniper from the hip may miss without a drag (its spread); a shotgun's
## tiny or short flick may find the head with the pellets' own spread. What it hit: "head", "body",
## "miss" or "none" (no shot).
func _check_first_shots(p: Player, b: Bot) -> void:
	var vh := get_viewport().get_visible_rect().size.y
	var scope_hold: bool = Game.settings.hold_fire_scope
	Game.settings.hold_fire_scope = false            # (a sniper's press fires from the hip)
	b.endless_hp = true
	b.invulnerable = false
	p.rng.seed = SEED
	var want := {"still": ["body"], "tiny": ["body"], "short": ["body"], "flick": ["head"], "before": ["head"], "over": ["miss", "body"]}
	var want_sniper := {"still": ["body", "miss"], "tiny": ["body", "miss"], "short": ["body", "miss"], "flick": ["head"],
		"before": ["head"], "over": ["miss", "body"]}
	for gun: String in Weapons.PICKABLE:
		p.set_loadout(gun)
		await at.wait(0.4)
		var k := _assist_k(p)
		var got := PackedStringArray()
		var ok := true
		for trial: String in want:
			await _ready_shot(p, b)
			var s0 := int(p.stats.shots)
			var h0 := int(p.stats.hits)
			var hd0 := int(p.stats.headshots)
			var d0 := p.drag_shots
			var up := float(FIRST_UP[trial]) * k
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
			var dragged := p.drag_shots > d0
			got.append("%s=%s%s" % [trial, res, " (drag)" if dragged else ""])
			var res_ok := res in ((want_sniper if String(p.weapon().def["class"]) == "SNIPER" else want)[trial] as Array)
			if (trial == "tiny" or trial == "short") and int(p.weapon().def.pellets) > 1:
				res_ok = res != "none"           # (a shell's pellets spread from the upper chest to the head by themselves)
			if not res_ok or dragged != (trial == "flick" or trial == "before"):
				ok = false
			await at.wait(0.15)
		_expect(ok, "%s first shot (flicks x %.2f): %s (want still, tiny, short = body; flick, before = a drag headshot; over = not the head)"
			% [gun, k, ", ".join(got)])
	Game.settings.hold_fire_scope = scope_hold
	b.endless_hp = false
	b.invulnerable = true


## Random upward drags on FIRE from the chest, as thumbs make them: the thumb's travel when the
## first shot leaves (a drag longer than Player.DRAG_SHOT_WINDOW is still going on then) and what
## that shot hit. Then quick right-sized flicks that stop on the head, FIRE held on: what the
## bullets of each burst (the flick and BURST_S after it) hit.
func _check_drags(p: Player, b: Bot) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 20261203
	var vh := get_viewport().get_visible_rect().size.y
	var k := _assist_k(p)
	b.endless_hp = true                  # hits count, its HP stays
	b.invulnerable = false
	var short := [0, 0]                  # drags by the travel at the first shot: drags, first shot on the head
	var proper := [0, 0]
	var long := [0, 0]
	var burst := [0, 0, 0]               # the bursts of the flicks that stop on the head: shots, hits, headshots
	var burst_firsts := 0                # of them, the first shot on the head
	var by_travel := {}                  # travel band (5 % steps, x the gun's assist) -> [drags, first shot on the head]
	var flick_heads := [0, 0]            # drag headshots of all the drags, the most in one drag
	p.rng.seed = SEED
	for i in DRAGS:
		var up := rng.randf_range(0.02, 0.7)
		var sideways := up * rng.randf_range(-0.4, 0.4)
		var ticks := rng.randi_range(3, 30)
		await _ready_shot(p, b)
		var s0 := int(p.stats.shots)
		var hd0 := int(p.stats.headshots)
		var d0 := p.drag_shots
		var first := ""
		var travel := 0.0                # screen heights the thumb went up by the first shot
		p.set_firing(true)
		for t in ticks:
			p.add_look(Vector2(sideways * vh / ticks, -up * vh / ticks), true)
			if first == "":
				travel += up / ticks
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
		var f := travel / k
		var band := int(f / 0.05)
		var row: Array = by_travel.get(band, [0, 0])
		row[0] = int(row[0]) + 1
		row[1] = int(row[1]) + (1 if first == "head" else 0)
		by_travel[band] = row
		var which := "short" if f < DRAG_SHORT else ("long" if f > DRAG_LONG else ("right" if f >= DRAG_RIGHT[0] and f <= DRAG_RIGHT[1] else ""))
		if which != "":
			var sort: Array = {"short": short, "right": proper, "long": long}[which]
			sort[0] += 1
			sort[1] += 1 if first == "head" else 0
		await at.wait(0.1)
	# The bursts: the thumb flicks up by a right-sized amount (spread evenly over DRAG_RIGHT, x the
	# gun's assist) in 4 to 9 ticks and stops on the head; FIRE stays held BURST_S after the flick.
	p.rng.seed = SEED
	for i in BURSTS:
		var up := lerpf(float(DRAG_RIGHT[0]), float(DRAG_RIGHT[1]), (i + 0.5) / BURSTS) * k
		var ticks := 4 + i % 6
		await _ready_shot(p, b)
		var s0 := int(p.stats.shots)
		var h0 := int(p.stats.hits)
		var hd0 := int(p.stats.headshots)
		var d0 := p.drag_shots
		var first := ""
		p.set_firing(true)
		var t := 0.0
		var n := 0
		while n < ticks or t < BURST_S:
			if n < ticks:
				p.add_look(Vector2(0.0, -up * vh / ticks), true)
				n += 1
			else:
				t += get_physics_process_delta_time()
			await get_tree().physics_frame
			if first == "" and int(p.stats.shots) > s0:
				first = "head" if int(p.stats.headshots) > hd0 else "other"
		p.set_firing(false)
		flick_heads[0] += p.drag_shots - d0
		flick_heads[1] = maxi(flick_heads[1], p.drag_shots - d0)
		burst_firsts += 1 if first == "head" else 0
		burst[0] += int(p.stats.shots) - s0
		burst[1] += int(p.stats.hits) - h0
		burst[2] += int(p.stats.headshots) - hd0
		await at.wait(0.1)
	b.endless_hp = false
	b.invulnerable = true
	var bands := PackedStringArray()
	var keys := by_travel.keys()
	keys.sort()
	for key: int in keys:
		bands.append("%d-%d%%: %d/%d" % [key * 5, key * 5 + 5, by_travel[key][1], by_travel[key][0]])
	var share := func(row: Array) -> float: return int(row[1]) / float(maxi(int(row[0]), 1))
	var burst_share: float = burst[2] / float(maxi(burst[1], 1))
	at.log_line("HEAD DRAGS (x %.2f, the gun's assist): the thumb's travel at the first shot under %.0f %%: %d of %d on the head; %.0f-%.0f %%: %d of %d (%.0f %%); over %.0f %%: %d of %d"
		% [k, DRAG_SHORT * 100.0, short[1], short[0], DRAG_RIGHT[0] * 100.0, DRAG_RIGHT[1] * 100.0, proper[1], proper[0],
		share.call(proper) * 100.0, DRAG_LONG * 100.0, long[1], long[0]])
	at.log_line("HEAD DRAGS by the travel at the first shot / the assist (first shot on the head / drags): " + ", ".join(bands))
	at.log_line("HEAD DRAGS: %d right-sized flicks that stop on the head, FIRE held %.1f s after: first shot on the head %d times; %d shots, %d hits, %d on the head (%.0f %% of the hits); %d drag headshots in %d drags and flicks, at most %d in one"
		% [BURSTS, BURST_S, burst_firsts, burst[0], burst[1], burst[2], burst_share * 100.0, flick_heads[0], DRAGS + BURSTS, flick_heads[1]])
	_expect(short[0] >= 10 and share.call(short) <= DRAG_MISS_MAX,
		"too little drag stays on the body: the first shot on the head %.0f %% of the time (want at most %.0f %%)" % [share.call(short) * 100.0, DRAG_MISS_MAX * 100.0])
	_expect(proper[0] >= 10 and share.call(proper) >= DRAG_FIRST_MIN,
		"a right-sized drag's first shot is a headshot %.0f %% of the time (want at least %.0f %%)" % [share.call(proper) * 100.0, DRAG_FIRST_MIN * 100.0])
	_expect(long[0] >= 10 and share.call(long) <= DRAG_MISS_MAX,
		"too much drag goes over the head: the first shot on the head %.0f %% of the time (want at most %.0f %%)" % [share.call(long) * 100.0, DRAG_MISS_MAX * 100.0])
	_expect(flick_heads[1] <= 1, "a flick gives at most one drag headshot (%d at most)" % flick_heads[1])
	_expect(burst[1] >= 50 and burst_share <= BURST_HEAD_MAX,
		"no lasting head lock: %.0f %% of the %d hits of the bursts after a flick to the head on the head (want at most %.0f %%, of at least 50 hits)" % [burst_share * 100.0, burst[1], BURST_HEAD_MAX * 100.0])


## In the middle of a burst: FIRE held FLICK_HOLD_S on the chest with no drag (the climb up near
## the head), then FLICKS small flicks with FIRE still held, each in 3 ticks, one every 0.25 s,
## FIRST_UP tiny and short in turn (x the gun's assist: too little for the head at the press);
## FLICK_BURSTS bursts of each of FLICK_GUNS (a single-shot gun fires on while FIRE is held).
## None of the flicks fires a drag headshot, the head's share of all the hits stays in the no-drag
## band and no gun's goes over FLICK_GUN_MAX. Then, for each gun that fires again within
## Player.DRAG_HEAD_WINDOW of a flick, FLICK_RIGHT_BURSTS bursts of FIRE held FLICK_HOLD_S and one
## right-sized flick (FIRST_UP flick, in 4 ticks): each fires exactly one drag headshot (a slower
## gun's next shot comes after that window: its drag headshot comes from a flick with a press,
## _check_first_shots).
func _check_flick_bursts(p: Player, b: Bot) -> void:
	var vh := get_viewport().get_visible_rect().size.y
	b.endless_hp = true
	b.invulnerable = false
	p.rng.seed = SEED
	var hits := 0
	var heads := 0
	var drags := 0
	var worst := 0.0
	var worst_gun := ""
	var rows := PackedStringArray()
	var right := [0, 0]                  # the right-sized flicks in the middle of a burst: flicks, with one drag headshot
	for gun: String in FLICK_GUNS:
		p.set_loadout(gun)
		await at.wait(0.4)
		var k := _assist_k(p)
		var h0 := int(p.stats.hits)
		var hd0 := int(p.stats.headshots)
		var s0 := int(p.stats.shots)
		var d0 := p.drag_shots
		var top := -INF
		for i in FLICK_BURSTS:
			await _ready_shot(p, b)
			p.set_firing(true)
			var t := 0.0
			while t < FLICK_HOLD_S:
				await get_tree().physics_frame
				t += get_physics_process_delta_time()
			for f in FLICKS:
				var up := float(FIRST_UP["tiny" if f % 2 == 0 else "short"]) * k
				var n := 0
				t = 0.0
				while t < 0.25:
					if n < 3:
						p.add_look(Vector2(0.0, -up * vh / 3.0), true)
						n += 1
					await get_tree().physics_frame
					t += get_physics_process_delta_time()
					top = maxf(top, _aim_height(p, b))
			p.set_firing(false)
			await at.wait(0.35)
		var gh := int(p.stats.hits) - h0
		var ghd := int(p.stats.headshots) - hd0
		hits += gh
		heads += ghd
		drags += p.drag_shots - d0
		var gun_share := ghd / float(maxi(gh, 1))
		if gun_share >= worst:
			worst = gun_share
			worst_gun = gun
		var row := "%s %d/%d (%.1f %%) of %d shots, %d drag headshots, the line at most %.2f of the way to the head" \
			% [gun, ghd, gh, gun_share * 100.0, int(p.stats.shots) - s0, p.drag_shots - d0, top]
		# The right-sized flick after FLICK_HOLD_S (its bullets are not in the numbers above).
		if float(p.weapon().def.interval) < Player.DRAG_HEAD_WINDOW:
			var got := 0
			for i in FLICK_RIGHT_BURSTS:
				await _ready_shot(p, b)
				p.set_firing(true)
				var t := 0.0
				while t < FLICK_HOLD_S:
					await get_tree().physics_frame
					t += get_physics_process_delta_time()
				var d1 := p.drag_shots
				var up := float(FIRST_UP["flick"]) * k
				var n := 0
				t = 0.0
				while t < 0.3:
					if n < 4:
						p.add_look(Vector2(0.0, -up * vh / 4.0), true)
						n += 1
					await get_tree().physics_frame
					t += get_physics_process_delta_time()
				p.set_firing(false)
				got += 1 if p.drag_shots - d1 == 1 else 0
				await at.wait(0.35)
			right[0] += FLICK_RIGHT_BURSTS
			right[1] += got
			row += ", a right-sized flick %d of %d times one drag headshot" % [got, FLICK_RIGHT_BURSTS]
		rows.append(row)
	b.endless_hp = false
	b.invulnerable = true
	var share := heads / float(maxi(hits, 1))
	at.log_line("HEAD FLICKS IN A BURST: %d of %d hits on the head (%.1f %%), %d drag headshots (%s)" % [heads, hits, share * 100.0, drags, "; ".join(rows)])
	_expect(hits >= 100 and drags == 0 and share <= NO_DRAG_HEAD_MAX and worst <= FLICK_GUN_MAX,
		"flicks too small for the head in the middle of a burst: %d drag headshots (want none), %.1f %% of the hits on the head, %s's %.1f %% the most of a gun (want at most %.0f %%, no gun over %.0f %%, of at least 100 hits)"
		% [drags, share * 100.0, worst_gun, worst * 100.0, NO_DRAG_HEAD_MAX * 100.0, FLICK_GUN_MAX * 100.0])
	_expect(right[0] >= FLICK_RIGHT_BURSTS and right[1] == right[0],
		"a right-sized flick in the middle of a burst takes the head: %d of %d fired exactly one drag headshot (want all)" % [right[1], right[0]])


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
