extends Node
## Every gun in the hands, for a look at the guns' own models and how they are held:
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_guns.gd
## In a match, for each gun a fighter holds (Weapons.gun_ids(): the pick's order, then the
## sidearm): the match camera from behind with the gun raised (the HUD's weapon slot shows its
## icon, the kill feed a line with it), aiming (over the shoulder; first person through the scope
## on a scoped gun), close cameras at the hands standing (front-left and right), crouched and
## prone (the firing hand round the pistol grip, the left palm on the model's LeftHand), carried low
## at rest, and on the back while the sidearm is out; last, the bot (the GROZA in its hands) takes
## the player out: the ELIMINATED BY card with the killer's gun. Checks on the way: the model in
## the hands is the gun's own; raised, both hands are on it (GunHoldIK weight 1, the knuckles on
## the grip and the palm on its mark, as tests/anim_check.gd); carried low, the hands are the
## clip's; the card names the killer's gun.
## LW_GUNS=ak,sks limits the tour to those guns. Headless it runs the checks without pictures.
## Returns 0, or 1 if a check failed.

## How far a hand may be from its place on the gun (as tests/anim_check.gd).
const GRIP_OFF := 0.015

var _fails := 0
## The last _until's frames and its longest frame (s): a failed check says them.
var _waited := [0, 0.0]
## At the last skeleton update: [the firing hand's knuckles, their place on the grip, the support
## palm, its place on the gun].
var _grab := [Vector3.INF, Vector3.INF, Vector3.INF, Vector3.INF]


func run(at: Node) -> int:
	Game.settings.difficulty = 0
	await at.wait(1.5)            # let the lobby finish starting before switching scenes
	Game.goto_arena()
	await at.wait(1.0)
	var arena: Node = at.get_tree().current_scene
	var hud: HUD = arena.get("hud")
	var p: Player = arena.get("player")
	arena.set("prep_left", 1.5)
	hud.panels.pick_left = 1.0
	await at.wait_for_phase(arena, 1, 40.0)
	for f: Fighter in arena.get("fighters"):
		if f != p:
			f.frozen = true
	p.global_position = arena.call("closest_nav_point", arena.get("zone_center"))
	p.aim_pitch = 0.0
	await at.wait(0.5)
	var m: CharacterModel = p.model
	var ik := m.hold_ik
	m.skeleton.skeleton_updated.connect(func() -> void:
		if m.weapon_node and m.support_local.is_finite() and ik.palm_surface().is_finite():
			var sk := m.skeleton.global_transform
			var g := m.weapon_node.global_transform
			_grab[0] = sk * m.skeleton.get_bone_global_pose(m.bone_idx["hand_r"]) * ik.r_knuckles
			_grab[1] = g * GunHoldIK.KNUCKLES
			_grab[2] = sk * m.skeleton.get_bone_global_pose(m.bone_idx["hand_l"]) * ik.palm_surface()
			_grab[3] = g * GunHoldIK.palm_goal(m.support_local, m.muzzle_local))
	var close := Camera3D.new()
	close.fov = 40.0
	arena.add_child(close)
	var only := OS.get_environment("LW_GUNS")
	var n := 0
	for id: String in Weapons.gun_ids():
		n += 1
		if only != "" and not id in only.split(","):
			continue
		var def: Dictionary = Weapons.DEFS[id]
		var tag := "gun_%02d_%s" % [n, id]
		arena.set("time_left", 600.0)
		p.hp = p.hp_max
		var own := String(def.model)
		if id == Weapons.SIDEARM:
			p.set_loadout(Weapons.DEFAULT_PICK)
			await at.wait(0.8)
			p.switch_weapon(Weapons.SIDE)
		else:
			p.set_loadout(id)
		await _until(at, func() -> bool: return m.weapon_id == own and m._pending_equip.is_empty(), 3.0)
		await at.wait(0.6)     # no swap still on its way may land after the loadout
		_check(m.weapon_id == own and own == "weapon_" + id, "%s: its own model in the hands (%s)" % [id, m.weapon_id], at)
		# Raised, the match camera: the weapon slot's icon, a kill feed line with the gun.
		hud.add_kill_feed(p.display_name, "BOT", String(def.name), String(def.icon), false, true)
		var up: bool = await _raise(at, m)
		_check(up, "%s: raised, both hands reach for the gun%s" % [id, "" if up else _why(m, p)], at)
		await at.wait(0.2)
		_check_palm(id, "standing", at)
		await _shot(at, tag + "_a_raised")
		# Aiming: over the shoulder, first person through a sniper's scope.
		p.toggle_ads()
		await at.wait(0.7)
		await _shot(at, tag + "_b_aim")
		p.toggle_ads()
		await at.wait(0.3)
		# Close at the hands: standing from the front-left and the right, crouched, prone.
		hud.visible = false
		await _close_shot(at, close, m, tag + "_c_left", -1.0)
		await _close_shot(at, close, m, tag + "_d_right", 1.0)
		for st: Array in [[Fighter.Stance.CROUCH, "crouched", "_e_crouch", 1.0], [Fighter.Stance.PRONE, "prone", "_f_prone", 1.4]]:
			p.set_stance(st[0])
			await at.wait(float(st[3]))
			var held: bool = await _raise(at, m)
			_check(held, "%s %s: raised, both hands reach for the gun%s" % [id, String(st[1]), "" if held else _why(m, p)], at)
			await at.wait(0.2)
			_check_palm(id, String(st[1]), at)
			await _close_shot(at, close, m, tag + String(st[2]), -1.0)
		p.set_stance(Fighter.Stance.STAND)
		await at.wait(1.4)
		p.camera.current = true
		hud.visible = true
		# At rest: carried low in the right hand (the hands are the clip's).
		var low: bool = await _until(at, func() -> bool: return m.hold_ik.weight == 0.0, CharacterModel.READY_HOLD + 3.0)
		_check(low, "%s: carried low, the hands are the clip's%s" % [id, "" if low else _why(m, p)], at)
		await at.wait(0.4)
		await _shot(at, tag + "_g_rest")
		# On the back while the sidearm is out.
		if id != Weapons.SIDEARM:
			p.switch_weapon(Weapons.SIDE)
			var side := String(Weapons.DEFS[Weapons.SIDEARM].model)
			await _until(at, func() -> bool: return m.weapon_id == side and m._pending_equip.is_empty(), 3.0)
			await at.wait(0.6)
			await _shot(at, tag + "_h_back")
	close.queue_free()
	# Last, the card of the player out of the round: the killer's gun, its icon and its name.
	var bot: Fighter = arena.get("bot")
	if bot != null:
		bot.set_loadout("groza")
		await at.wait(0.5)
		p.take_damage(99999.0, "body", bot, bot.global_position)
		await at.wait(2.0)
		var e: Dictionary = arena.get("eliminated_by")
		_check(String(e.get("gun_id", "")) == "groza" and String(e.get("gun", "")) == String(Weapons.DEFS["groza"].name),
			"out of the round: the card names the killer's gun (%s)" % str(e), at)
		await _shot(at, "gun_99_eliminated_by")
	at.log_line("GUN TOUR fails=%d" % _fails)
	return 1 if _fails > 0 else 0


## A picture from a camera close to the hands, on the gun's left (side -1, a little ahead) or
## right (+1), aimed between the grip and the support hand; the gun raised, both hands on it
## (saving the last picture can outlast READY_HOLD).
func _close_shot(at: Node, cam: Camera3D, m: CharacterModel, shot_name: String, side: float) -> void:
	await _raise(at, m)
	await at.wait(0.15)
	var gt := m.weapon_node.global_transform
	var fwd := -gt.basis.z.normalized()
	var flat := Vector3(fwd.x, 0.0, fwd.z).normalized()
	var right := flat.cross(Vector3.UP).normalized()
	var length := absf(m.muzzle_local.z)
	var mid := gt * Vector3(0.0, 0.02, m.muzzle_local.z * 0.3)
	var dist := 0.75 + 0.55 * length
	var at_pos := mid + right * side * dist + flat * (0.45 * dist if side < 0.0 else 0.1 * dist) + Vector3.UP * 0.12
	cam.global_position = at_pos
	cam.look_at(mid, Vector3.UP)
	cam.current = true
	await at.wait(0.1)
	await _shot(at, shot_name)


## A picture, then two frames: saving it holds the main loop up, and the next frame's long step
## would finish at once any wait started in it (and run a swap's wall-clock timer late).
func _shot(at: Node, shot_name: String) -> void:
	await at.shot(shot_name)
	await at.get_tree().process_frame
	await at.get_tree().process_frame


## Raises the gun and keeps it up (as FIRE held) until both hands are on it (GunHoldIK weight 1);
## returns whether they got there. Kept up every frame: READY_HOLD runs on the wall clock, and on
## the software renderer a picture's save or a first draw (a gun's material, the scope) can hold
## the main loop up for longer than that, so a single raise_gun() before the wait could already
## have run out when the frames go on.
func _raise(at: Node, m: CharacterModel) -> bool:
	var held := func() -> bool:
		m.raise_gun()
		return m.hold_ik.weight == 1.0
	return await _until(at, held, 3.0)


## Waits until cond() holds, at most `limit` seconds (wall clock) but at least 30 frames (one long
## stall must not use the whole time up); returns whether it held.
func _until(at: Node, cond: Callable, limit: float) -> bool:
	var end := Time.get_ticks_msec() + int(limit * 1000.0)
	var last := Time.get_ticks_msec()
	_waited = [0, 0.0]
	while not bool(cond.call()):
		if Time.get_ticks_msec() > end and int(_waited[0]) >= 30:
			return false
		await at.get_tree().process_frame
		var t := Time.get_ticks_msec()
		_waited = [int(_waited[0]) + 1, maxf(float(_waited[1]), (t - last) / 1000.0)]
		last = t
	return true


func _check_palm(id: String, how: String, at: Node) -> void:
	var off_r := (_grab[0] as Vector3).distance_to(_grab[1])
	var off_l := (_grab[2] as Vector3).distance_to(_grab[3])
	_check(off_r <= GRIP_OFF, "%s %s: the firing hand round the pistol grip (%.3f m off)" % [id, how, off_r], at)
	_check(off_l <= GRIP_OFF, "%s %s: the left palm on the gun's LeftHand (%.3f m off)" % [id, how, off_l], at)


## What holds the hands' hold where it is (a failed check says it).
func _why(m: CharacterModel, p: Player) -> String:
	var now := Time.get_ticks_msec() / 1000.0
	return " (weight %.2f; follow %.2f for %.2f s more, carry %.2f, carry_gun %.2f, sprint %.2f, healing %s, gun shown %s, hp %.0f, stance %d; %d frames waited, the longest %.2f s)" % [
		m.hold_ik.weight, m._hand_follow, maxf(m._follow_until - now, 0.0), m._carry, m._carry_gun, m._sprint_amt,
		str(m._healing), str(m.weapon_node != null and m.weapon_node.visible), p.hp, p.stance, int(_waited[0]), float(_waited[1])]


func _check(ok: bool, what: String, at: Node) -> void:
	if not ok:
		_fails += 1
	at.log_line(("ok: " if ok else "FAIL: ") + what)
