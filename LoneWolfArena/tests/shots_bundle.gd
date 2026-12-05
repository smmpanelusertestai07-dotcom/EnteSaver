extends Node
## Screenshot tour of the legendary outfit (CharacterModel.LEGENDARY_ID) where a player sees it:
##   LW_ROUNDS_TO_WIN=1 tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_bundle.gd
## b01 the lobby with the outfit worn (front, its aura behind the hero, the podium's edge in its
## blue), b02 the hero turned round (back), b03 the same on LOW graphics (the aura's static glow),
## b04 the wardrobe with the outfit's card picked, b05 another outfit picked there (no aura), b06 a
## match in third person (a fight), b07 the results with the hero in it. LW_SHOT_BUNDLE=<id> tours
## another outfit (a before / after comparison). Headless (tools/qa/run_checks.sh style) the checks
## run without pictures; LW_SHOT_QUICK=1 stops before the match; LW_SHOT_CLOSE=1 adds close-ups
## after b02 (_close_ups). Returns the failed checks.

var _fails := 0


func run(at: Node) -> int:
	var id := OS.get_environment("LW_SHOT_BUNDLE")
	if id == "":
		id = CharacterModel.LEGENDARY_ID
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	var saved_settings: Dictionary = Game.settings.duplicate(true)
	await at.wait(1.5)
	var lobby := get_tree().current_scene as Lobby
	_check(lobby != null, "the lobby is up")
	if lobby == null:
		return _fails
	if lobby.dialogs.modal:
		lobby.dialogs.close_modal()
	Game.settings.graphics = 2
	Game.settings_changed.emit()
	Game.profile.bundle = id
	lobby.wear(id)
	await at.wait(1.6)
	_check(lobby.model.bundle == id, "the hero wears " + id)
	await at.shot("b01_lobby_front")
	# the back: the hero turned round as a drag would
	lobby.model.rotation.y = wrapf(Lobby.MODEL_YAW + PI, -PI, PI)
	await at.wait(0.8)
	await at.shot("b02_lobby_back")
	lobby.model.rotation.y = Lobby.MODEL_YAW
	if OS.get_environment("LW_SHOT_CLOSE") != "":
		await _close_ups(at, lobby)
	Game.settings.graphics = 0
	Game.settings_changed.emit()
	await at.wait(0.8)
	await at.shot("b03_lobby_low")
	Game.settings.graphics = 2
	Game.settings_changed.emit()
	await at.wait(0.4)
	# WARDROBE: the outfit's card picked
	lobby._open_wardrobe()
	await at.wait(1.2)
	var card := lobby.find_child("Bundle_" + id, true, false) as Button
	_check(card != null, "the wardrobe lists Bundle_" + id)
	if card:
		card.button_pressed = true
		card.pressed.emit()
	await at.wait(1.0)
	await at.shot("b04_wardrobe")
	var other := lobby.find_child("Bundle_neon", true, false) as Button
	if other:
		other.button_pressed = true
		other.pressed.emit()
	await at.wait(0.8)
	await at.shot("b05_wardrobe_other")
	lobby._close_wardrobe()
	await at.wait(0.8)
	_check(lobby.model.bundle == id, "closing the wardrobe puts the worn outfit back")
	if OS.get_environment("LW_SHOT_QUICK") != "":
		Game.profile = saved_profile
		Game.settings = saved_settings
		return _fails
	# a match in third person
	Game.settings.difficulty = 0
	Game.goto_arena()
	await at.wait(1.5)
	var arena := get_tree().current_scene
	await at.wait_for_phase(arena, 1, 60.0)
	await at.wait(1.0)
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	_check(p != null and p.model != null and p.model.bundle == id, "the player wears it in the match")
	if p and b:
		p.move_dir = Vector2(0, 1)
		await at.wait(1.2)
		p.move_dir = Vector2.ZERO
		var fwd := -p.global_basis.z
		b.global_position = arena.call("closest_nav_point", p.global_position + fwd * 9.0)
		await at.wait(0.6)
		await at.shot("b06_match")
		# the bot goes down in every round until the results (FIRST TO n: LW_ROUNDS_TO_WIN=1 makes it
		# one round; the breaks between rounds sped up, as each next round sets the time scale back)
		var start := Time.get_ticks_msec()
		while not arena.get("_result_shown") and Time.get_ticks_msec() - start < 240000:
			Engine.time_scale = 4.0
			if arena.get("phase") == 1 and b.alive:
				b.take_damage(9999.0, "head", p, p.global_position)
			await at.wait(0.25)
		Engine.time_scale = 1.0
		_check(bool(arena.get("_result_shown")), "the match ends on its results")
		await at.wait(1.5)
		await at.shot("b07_results")
	Game.profile = saved_profile
	Game.settings = saved_settings
	return _fails


## Close-ups of the hero in the lobby's light (LW_SHOT_CLOSE=1), the details one looks at before
## calling the outfit done: c01 the face and chest, c02 the legs and shoes, c03 three-quarter,
## c04 the side, c05 the back, c06 the shoes from low in front. A camera of its own on the main
## camera's side of the hero (the stage's camera is left alone); the hero turns, as a drag would.
func _close_ups(at: Node, lobby: Lobby) -> void:
	var hero := lobby.model
	var cam := Camera3D.new()
	cam.fov = 30.0
	lobby.add_child(cam)
	var to_cam := lobby.camera.global_position - hero.global_position
	to_cam.y = 0.0
	to_cam = to_cam.normalized()
	var base := hero.global_position
	# [shot, the hero's turn, look-at height, distance, camera height]
	for v: Array in [["c01_chest", 0.0, 1.38, 1.3, 1.45], ["c02_legs", 0.0, 0.5, 1.45, 0.62],
			["c03_three_quarter", 0.8, 0.95, 3.8, 1.0], ["c04_side", PI / 2.0, 0.95, 3.8, 1.0],
			["c05_back", PI, 1.2, 1.9, 1.35], ["c06_shoes", -0.35, 0.12, 0.95, 0.3]]:
		hero.rotation.y = wrapf(Lobby.MODEL_YAW + float(v[1]), -PI, PI)
		cam.global_position = base + to_cam * float(v[3]) + Vector3.UP * float(v[4])
		cam.look_at(base + Vector3.UP * float(v[2]))
		cam.current = true
		await at.wait(0.5)
		await at.shot(String(v[0]))
	hero.rotation.y = Lobby.MODEL_YAW
	lobby.camera.current = true
	cam.queue_free()
	await at.wait(0.3)


func _check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
		print("FAIL  " + what)
	else:
		print("ok    " + what)
