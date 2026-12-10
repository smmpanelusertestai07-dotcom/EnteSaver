extends Node
## Screenshot tour of the outfits with a body of their own (scripts/bundle_body.gd, the clips fitted
## by scripts/body_fit_modifier.gd) in a match, the way a player sees them:
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_bodies.gd
## TRAINING GROUND's target dummy (no zone, no clock: the tour takes its time). The player wears
## each of LW_SHOT_BUNDLES in turn (ids, comma separated; default every outfit with a body), the
## dummy LW_SHOT_BOT (default VOID PHANTOM, BLAZE RUNNER while the player wears it), at each of
## LW_SHOT_GRAPHICS (levels, comma separated: 0 LOW, 1 MEDIUM, 2 HIGH; default 2). Per outfit and
## level, each action in the game's third-person view (<id>_g<level>_<nn>_<action>.png) and from a
## camera of the tour's own in front of the player, to the left (..._q34.png: the face, the support
## hand on the gun): 01 idle, 02 run, 03 sprint, 04 crouch, 05 crouch walk, 06 prone, 07 crawl,
## 08 fire, 09 reload, 10 heal, 11 throw, 12 death, 13 victory, then the dummy close up (14 idle,
## 15 crouched, 16 prone, 17 down; LW_SHOT_DUMMY=0 skips them). Each action starts from the spawn
## in its own stance, so LW_SHOT_ACTIONS (names, comma separated) can play only some (a quick look).
## The waits are in game time (a software renderer at 1560x720 takes about 40 s an action). Headless
## (no pictures) the checks run all the same: the body worn, its fit on the skeleton, each action
## reached. Returns the failed checks.

const ACTIONS := ["idle", "run", "sprint", "crouch", "crouch_walk", "prone", "crawl", "fire", "reload", "heal",
	"throw", "death", "victory"]

var _fails := 0
var _cam: Camera3D
var _only: Array[String] = []


func run(at: Node) -> int:
	var ids := _list("LW_SHOT_BUNDLES", "")
	if ids.is_empty():
		for entry: Dictionary in CharacterModel.BUNDLE_INFO:
			if entry.has("body"):
				ids.append(String(entry.id))
	var levels := _list("LW_SHOT_GRAPHICS", "2")
	_only = _list("LW_SHOT_ACTIONS", "")
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	var saved_settings: Dictionary = Game.settings.duplicate(true)
	await at.wait(1.0)
	Game.profile.bundle = ids[0]
	Game.practice = true
	Game.settings.graphics = int(levels[0])
	Game.goto_arena()
	await at.wait(1.5)
	var arena := get_tree().current_scene
	await at.wait_for_phase(arena, 1, 60.0)
	await at.wait(1.0)
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	_check(p != null and b != null and bool(arena.get("practice")), "a TRAINING GROUND match with the target dummy")
	if p == null or b == null:
		_restore(saved_profile, saved_settings)
		return _fails
	_cam = Camera3D.new()
	_cam.fov = 40.0
	arena.add_child(_cam)
	var spawn := p.global_position
	var yaw := p.aim_yaw
	for id: String in ids:
		var dummy := OS.get_environment("LW_SHOT_BOT")
		if dummy == "":
			dummy = "blaze" if id == "phantom" else "phantom"
		b.model.apply_bundle(dummy)
		p.model.apply_bundle(id)
		var key := BundleBody.key_of(id)
		_check(p.model.bundle_body != null and p.model.bundle_body.key == key and key != "",
			"the player wears %s's body (%s)" % [id, key])
		_check(p.model.skeleton.get_node_or_null("BodyFit") != null, id + ": the clips fitted to the body")
		_check(b.model.bundle_body != null and b.model.bundle_body.key == BundleBody.key_of(dummy),
			"the dummy wears %s's body" % dummy)
		for level: String in levels:
			Game.settings.graphics = int(level)
			Game.settings_changed.emit()
			p.global_position = spawn
			p.velocity = Vector3.ZERO
			p.aim_yaw = yaw
			await _tick(0.8)
			await _tour(at, arena, p, "%s_g%s" % [id, level])
		if OS.get_environment("LW_SHOT_DUMMY") != "0":
			await _dummy(at, arena, b, "%s_g%s" % [id, levels[-1]])
	_cam.queue_free()
	_restore(saved_profile, saved_settings)
	return _fails


## The player's actions, each shot twice (the game's view, then the tour's camera), each from the
## spawn (the training ground's crates a few steps ahead), timed in game time (_tick).
func _tour(at: Node, arena: Node, p: Player, tag: String) -> void:
	var spawn := p.global_position
	var yaw := p.aim_yaw
	for i in ACTIONS.size():
		var action: String = ACTIONS[i]
		if not _only.is_empty() and not action in _only:
			continue
		p.move_dir = Vector2.ZERO
		p.set_sprint(false)
		p.set_firing(false)
		p.global_position = spawn
		p.velocity = Vector3.ZERO
		p.aim_yaw = yaw
		var stance := Fighter.Stance.STAND
		if action.begins_with("crouch"):
			stance = Fighter.Stance.CROUCH
		elif action in ["prone", "crawl"]:
			stance = Fighter.Stance.PRONE
		if p.stance != stance:
			var slow := stance == Fighter.Stance.PRONE or p.stance == Fighter.Stance.PRONE    # (down to or up from prone)
			p.set_stance(stance)             # (what CROUCH and PRONE do)
			await _tick(1.8 if slow else 1.0)
		match action:
			"idle":
				await _tick(1.0)
			"run":
				await _hold(0.9, func() -> void: p.move_dir = Vector2(0, 1))
			"sprint":
				await _hold(1.0, func() -> void:
					p.move_dir = Vector2(0, 1)
					p.set_sprint(true))
				_check(p.sprinting, tag + ": sprinting")
			"crouch":
				await _tick(0.3)
				_check(p.stance == Fighter.Stance.CROUCH, tag + ": crouched")
			"crouch_walk":
				await _hold(0.9, func() -> void: p.move_dir = Vector2(0, 1))
			"prone":
				await _tick(0.3)
				_check(p.stance == Fighter.Stance.PRONE, tag + ": prone")
			"crawl":
				await _hold(1.2, func() -> void: p.move_dir = Vector2(0, 1))
			"fire":
				p.set_firing(true)
				await _tick(0.3)
			"reload":
				p.do_reload()
				await _tick(0.6)
				_check(p.weapon().reloading, tag + ": reloading")
			"heal":
				p.hp = 40.0
				p.medkits = maxi(p.medkits, 1)
				p.use_medkit()
				await _tick(1.0)
				_check(p.healing, tag + ": healing")
			"throw":
				p.grenades = maxi(p.grenades, 1)
				var had := p.grenades
				p.use_grenade()
				await _tick(0.3)
				p.set_firing(true)
				await _tick(0.1)
				p.set_firing(false)               # (let go: the throw)
				# the model puts the gun away for the throw by the wall clock, which a slow renderer
				# outruns: held away for the picture, as a phone shows it
				p.model._hide_gun_until = Time.get_ticks_msec() / 1000.0 + 30.0
				await _tick(0.3)
				_check(p.grenades == had - 1, tag + ": throwing")
			"death":
				p.model.play_death()              # (drawn only: the training goes on)
				await _tick(1.6)
			"victory":
				p.model.play_victory()
				await _tick(1.2)
		await _shots(at, arena, p, "%s_%02d_%s" % [tag, i + 1, action], action in ["prone", "crawl", "death"])
		# undo what the action left (the clips' own time to settle is in the next one's waits)
		p.set_firing(false)
		if p.healing:
			p.cancel_heal()
		p.hp = p.hp_max
		p.weapon().cancel_reload()
		p.model._hide_gun_until = 0.0
		if action in ["death", "victory"]:
			p.model.revive()
		await _tick(0.4)
	p.move_dir = Vector2.ZERO
	p.set_stance(Fighter.Stance.STAND)
	p.global_position = spawn
	p.aim_yaw = yaw
	await _tick(1.0)


## The target dummy close up: standing, crouched, prone, down.
func _dummy(at: Node, arena: Node, b: Bot, tag: String) -> void:
	var steps := [["14_dummy_idle", Fighter.Stance.STAND], ["15_dummy_crouch", Fighter.Stance.CROUCH],
		["16_dummy_prone", Fighter.Stance.PRONE]]
	for s: Array in steps:
		b.set_stance(s[1], true)
		await _tick(1.8)
		await _shots(at, arena, b, "%s_%s" % [tag, s[0]], s[1] == Fighter.Stance.PRONE, false)
	b.set_stance(Fighter.Stance.STAND, true)
	await _tick(0.6)
	b.model.play_death()
	await _tick(1.6)
	await _shots(at, arena, b, tag + "_17_dummy_down", true, false)
	b.model.revive()
	await _tick(0.5)


## The game's view (with the HUD) and the tour's camera in front of `f`, to its left, nearer (no HUD;
## in front of any wall or crate between).
func _shots(at: Node, arena: Node, f: Fighter, shot: String, low: bool, game_view := true) -> void:
	var view := get_viewport().get_camera_3d()
	# the gun stays up READY_HOLD s of the wall clock after a shot, which a slow renderer outruns:
	# held up while firing, as a phone shows it
	var firing := f is Player and (f as Player).firing
	if firing:
		f.model.raise_gun()
	if game_view:
		await at.shot(shot)
	var fwd := -f.global_basis.z
	var left := -f.global_basis.x
	var aim := f.global_position + Vector3.UP * (0.35 if low else 1.05)
	var want := aim + (fwd * 0.8 + left * 0.6).normalized() * (2.4 if low else 2.7) + Vector3.UP * (0.45 if low else 0.25)
	var hit := f.get_world_3d().direct_space_state.intersect_ray(PhysicsRayQueryParameters3D.create(aim, want, Fighter.MASK_SIGHT))
	if not hit.is_empty():
		want = aim + (Vector3(hit.position) - aim) * 0.85
	_cam.global_position = want
	_cam.look_at(aim)
	_cam.current = true
	var hud := arena.get("hud") as CanvasItem
	if hud:
		hud.visible = false
	await _tick(0.05)
	if firing:
		f.model.raise_gun()
	await at.shot(shot + "_q34")
	if hud:
		hud.visible = true
	if view:
		view.current = true


## Waits `secs` of game time: physics ticks (a slow renderer draws fewer frames a second and the
## physics, which the clips and the stances run on, catches up only so far per frame).
func _tick(secs: float) -> void:
	for i in ceili(secs * Engine.physics_ticks_per_second):
		await get_tree().physics_frame


## Calls `each` every physics tick for `secs` of game time (a stick held, as the HUD does each frame).
func _hold(secs: float, each: Callable) -> void:
	for i in ceili(secs * Engine.physics_ticks_per_second):
		each.call()
		await get_tree().physics_frame


func _list(env: String, fallback: String) -> Array[String]:
	var out: Array[String] = []
	var v := OS.get_environment(env)
	for s in (v if v != "" else fallback).split(",", false):
		out.append(s.strip_edges())
	return out


func _restore(profile: Dictionary, settings: Dictionary) -> void:
	Game.profile = profile
	Game.settings = settings


func _check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
		print("FAIL  " + what)
	else:
		print("ok    " + what)
