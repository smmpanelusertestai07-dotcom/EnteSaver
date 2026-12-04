extends Node
## Screenshot tour of the legendary outfit (CharacterModel.LEGENDARY_ID) where a player sees it:
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_bundle.gd
## b01 the lobby with the outfit worn (front, its aura behind the hero, the podium's edge in its
## blue), b02 the hero turned round (back), b03 the same on LOW graphics (the aura's static glow),
## b04 the wardrobe with the outfit's card picked, b05 another outfit picked there (no aura), b06 a
## match in third person (a fight), b07 the results with the hero in it. LW_SHOT_BUNDLE=<id> tours
## another outfit (a before / after comparison). Headless (tools/qa/run_checks.sh style) the checks
## run without pictures; LW_SHOT_QUICK=1 stops before the match. Returns the failed checks.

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
	if lobby.has_method("wear"):
		lobby.call("wear", id)
	else:
		lobby.model.apply_bundle(id)
	await at.wait(1.6)
	_check(lobby.model.bundle == id, "the hero wears " + id)
	await at.shot("b01_lobby_front")
	# the back: the hero turned round as a drag would
	lobby.model.rotation.y = wrapf(Lobby.MODEL_YAW + PI, -PI, PI)
	await at.wait(0.8)
	await at.shot("b02_lobby_back")
	lobby.model.rotation.y = Lobby.MODEL_YAW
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
		b.take_damage(9999.0, "head", p, p.global_position)
		var start := Time.get_ticks_msec()
		while not arena.get("_result_shown") and Time.get_ticks_msec() - start < 90000:
			await at.wait(0.5)
		await at.wait(1.5)
		await at.shot("b07_results")
	Game.profile = saved_profile
	Game.settings = saved_settings
	return _fails


func _check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
		print("FAIL  " + what)
	else:
		print("ok    " + what)
