extends Node
## Hit feedback screenshot tour (1.14: one fixed look, no settings): the red enemy outline near and
## far, the hit marker (body white, head yellow, kill a larger red X), FLOAT damage numbers, the
## incoming-damage arcs and SETTINGS > IN-MATCH > INFORMATION with the one hit row left (DAMAGE
## NUMBERS). The match starts from a 1.13 player's file with every HIT FEEDBACK switch off, other
## colours and STACK numbers: the fixed look shows all the same.
##   tools/qa/capture.sh <out_dir> 1280x720 script:res://tests/shots_hit.gd
## Returns the number of failed checks.

## A 1.13 (v11) settings file with everything on its HIT FEEDBACK page changed.
const OLD_PICKS := {"settings_version": 11, "hit_ring": true, "enemy_outline": false, "outline_color": 4, "hit_marker": false,
	"hit_marker_color": 3, "headshot_color": 4, "hit_sound": false, "damage_color": 2, "damage_style": 1, "damage_direction": false}

var _fails := 0


func run(at: Node) -> int:
	var saved := Game.settings.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify(OLD_PICKS)))
	_check(Game.REMOVED_V12.all(func(k: String) -> bool: return not Game.settings.has(k)), "a 1.13 file's hit settings are dropped at the load", at)
	Game.settings.difficulty = 0
	Game.settings.graphics_auto = false
	Game.settings.graphics = 1
	Game.apply_settings()
	await at.wait(1.5)
	Game.goto_arena()
	await at.wait(1.0)
	var arena: Node = at.get_tree().current_scene
	var hud: HUD = arena.get("hud")
	var p: Player = arena.get("player")
	var b: Bot = arena.get("bot")
	arena.set("prep_left", 40.0)
	await at.wait(0.3)
	arena.call("_apply_pick", "ar")
	await at.wait(0.3)
	arena.set("prep_left", 0.5)
	await at.wait_for_phase(arena, 1)
	b.frozen = true
	var t := 0.0
	while float(hud._round_banner.t) > 0.0 and t < 10.0:
		await at.wait(0.2)
		t += 0.2
	if hud.panels.pick_open:
		hud.panels.close_pick()
	hud.tips_time = 0.0
	var fwd := -p.global_basis.z
	fwd.y = 0.0
	fwd = fwd.normalized()
	p.global_position = arena.call("closest_nav_point", p.global_position + fwd * 9.0)
	await at.wait(0.2)
	# The outline near (about 5 m) and far (about 20 m), the bot in front of the crosshair.
	for pair: Array in [["near", 5.0], ["mid", 11.0], ["far", 20.0]]:
		await _place(at, arena, p, b, fwd, float(pair[1]))
		await at.shot("hit_outline_%s" % pair[0])
	_check(b.model.outlined and not p.model.outlined, "the bot carries the outline (ENEMY OUTLINE was OFF in the file), the player never", at)
	_check(CharacterModel.outline_material().get_shader_parameter("color") == CharacterModel.OUTLINE_COLOR,
		"the outline is the fixed red (the file's CYAN is not read)", at)
	# HIGH graphics (2x MSAA): the stencil edge holds; a settings change keeps the outline.
	Game.settings.graphics = 2
	Game.apply_settings()
	Game.settings_changed.emit()
	await _place(at, arena, p, b, fwd, 8.0)
	await at.shot("hit_outline_high")
	_check(b.model.outlined and not p.model.outlined, "after a settings change the outline stays", at)
	Game.settings.graphics = 1
	Game.apply_settings()
	Game.settings_changed.emit()
	await _place(at, arena, p, b, fwd, 8.0)
	# The hit feedback, held still (the HUD's clock stopped): the crosshair on the bot.
	for k in 3:
		at.call("_aim_at", p, b.chest_position())
		await at.wait(0.15)
	hud.process_mode = Node.PROCESS_MODE_DISABLED
	# A hit as a shot reports it (the file had HIT MARKER OFF): the marker and its number.
	hud._on_hit_landed(b, 22.0, false, b.chest_position(), false)
	_check(hud.hit_kind() == "body" and hud._dmg_numbers.size() == 1, "a hit: the marker and its number", at)
	hud._dmg_numbers.clear()
	for shot: Array in [["body", false], ["head", true]]:
		hud._hit_t = HUD.HIT_T - 0.05
		hud._hit_head = bool(shot[1])
		hud._head_icon_t = 0.6 if bool(shot[1]) else 0.0
		hud.queue_redraw()
		await at.wait(0.15)
		await at.shot("hit_marker_%s" % shot[0])
	hud._hit_t = 0.0
	hud._head_icon_t = 0.0
	hud._kill_mark_t = HudHits.KILL_T - 0.05
	hud._kill_x_t = HUD.KILL_X_TIME - 0.05
	hud._kill_x_pos = b.chest_position()
	hud.queue_redraw()
	await at.wait(0.15)
	await at.shot("hit_marker_kill")
	_check(hud.hit_kind() == "kill", "the kill's marker shows", at)
	hud._kill_mark_t = 0.0
	hud._kill_x_t = 0.0
	hud._hit_t = 0.0
	# Damage numbers (FLOAT; the file's STACK is not read): a quick burst of five body hits and a
	# headshot, each its own number where it hit, the run in lanes side by side; seen 0.42 s ..
	# 0.05 s after each hit.
	hud._dmg_numbers.clear()
	var hits := [[0.42, 22.0, false], [0.35, 22.0, false], [0.28, 22.0, false], [0.21, 22.0, false], [0.14, 22.0, false], [0.05, 61.0, true]]
	for i in hits.size():
		var h: Array = hits[i]
		var at3: Vector3 = b.head_position() if bool(h[2]) else b.chest_position() + Vector3(randf_range(-0.12, 0.12), randf_range(-0.15, 0.1), 0)
		hud._add_damage_number(b, float(h[1]), bool(h[2]), at3)
		hud._dmg_numbers[hud._dmg_numbers.size() - 1]["tick"] = -100 - i     # (each hit in a frame of its own)
	for i in hud._dmg_numbers.size():
		hud._dmg_numbers[i].t = float(hits[i][0])
	hud._hit_t = HUD.HIT_T - 0.05
	hud._hit_head = true
	hud.queue_redraw()
	await at.wait(0.15)
	await at.shot("hit_numbers_float")
	var lanes := hud._dmg_numbers.map(func(n: Dictionary) -> int: return int(n.lane))
	_check(hud._dmg_numbers.size() == 6 and lanes == [0, 1, 2, 3, 4, 5], "FLOAT: six numbers, the run's lanes in turn (%d, %s)" % [hud._dmg_numbers.size(), lanes], at)
	var u := HudLayout.unit(hud.size)
	var chest := p.camera.unproject_position(b.chest_position())
	var by_bot := hud._dmg_numbers.all(func(n: Dictionary) -> bool: return hud._dmg_point(n, u).distance_to(chest) < 0.3 * u)
	_check(by_bot and bool(hud._dmg_numbers[5].head), "the numbers stay by the bot, the headshot's its own", at)
	hud._dmg_numbers.clear()
	hud._hit_t = 0.0
	# Incoming damage (the file had DAMAGE DIRECTION OFF): a hit taken from behind-left and one
	# from the right.
	var right := p.camera.global_basis.x
	var back := p.camera.global_basis.z
	hud._on_damaged(60.0, p.global_position + (back - right) * 8.0, false, b)
	hud.add_damage_dir(p.global_position + right * 10.0, 25.0, null)
	_check(hud._dmg_dirs.size() == 2, "a mark toward each shooter", at)
	hud._flash = 0.3
	hud.queue_redraw()
	await at.wait(0.15)
	await at.shot("hit_direction")
	hud._dmg_dirs.clear()
	hud._flash = 0.0
	hud.process_mode = Node.PROCESS_MODE_INHERIT
	# The settings page over the match: IN-MATCH > INFORMATION, DAMAGE NUMBERS its one hit row.
	var sp := SettingsPanel.new()
	hud.get_parent().add_child(sp)
	await at.wait(0.4)
	sp._show_tab(SettingsPanel.TABS.find("INFORMATION"))
	sp._select("damage_numbers")
	await at.wait(0.3)
	await at.shot("hit_settings_information")
	_check(sp.find_child("Toggle_damage_numbers", true, false) != null and String(sp.preview_info().get("pic", "")) == "info_hit.png",
		"INFORMATION: the DAMAGE NUMBERS switch with its picture", at)
	var wide := false
	for c in sp._body.find_children("*", "Control", true, false):
		if (c as Control).is_visible_in_tree() and (c as Control).get_global_rect().end.x > sp.get_viewport_rect().size.x + 1.0:
			wide = true
	_check(not wide, "INFORMATION: nothing runs past the right edge", at)
	sp.queue_free()
	Game.settings = saved
	return _fails


## Puts the bot `dist` m ahead in the open (chest, head and knees in sight) and turns the view so the
## crosshair sits just beside it (the outline is not covered by the crosshair).
func _place(at: Node, arena: Node, p: Player, b: Bot, fwd: Vector3, dist: float) -> void:
	for ang in [0.0, -0.12, 0.12, -0.25, 0.25, -0.4, 0.4, -0.6, 0.6, -0.8, 0.8, 1.0, -1.0, 1.3, -1.3]:
		b.global_position = arena.call("closest_nav_point", p.global_position + fwd.rotated(Vector3.UP, ang) * dist)
		await at.wait(0.1)
		if p.can_see(b.chest_position()) and p.can_see(b.head_position()) and p.can_see(b.global_position + Vector3.UP * 0.5):
			break
	for k in 4:
		at.call("_aim_at", p, b.chest_position() + p.camera.global_basis.x * 0.45)
		await at.wait(0.15)


func _check(ok: bool, what: String, at: Node) -> void:
	if not ok:
		_fails += 1
	at.log_line(("ok    " if ok else "FAIL  ") + what)
