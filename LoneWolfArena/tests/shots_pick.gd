extends Node
## The weapon pick's STAT PANEL, one picture per gun kind (Weapons.stat_bars, HudPanels):
##   tools/qa/capture.sh <out_dir> 1280x720 script:res://tests/shots_pick.gd
##   tools/qa/capture.sh <out_dir> 1560x720 script:res://tests/shots_pick.gd
## The first pick (M4A1 preselected: three chips), cards tapped for the FALCON SR (the MAGAZINE's
## "5 -> 7"), the GROZA (the widest chips), the M1014 (its one STOCK chip), the M1887 (NO
## ATTACHMENTS) and the M1917; then a later pick with two guns resting (the KAR98K preselected),
## and the waiting side's read-only panel (no stat panel: no gun is chosen there). Every picture:
## the panel inside the screen and clear of the HP bar, the eight rows under the cards and above
## SELECT, the chosen gun's numbers.
## Headless it runs every check without pictures. Returns 0, or 1 if a check failed.

var _fails := 0


func run(at: Node) -> int:
	Game.settings.difficulty = 0
	await at.wait(1.5)            # let the lobby finish starting before switching scenes
	Game.goto_arena()
	await at.wait(1.0)
	var arena: Node = at.get_tree().current_scene
	var hud: HUD = arena.get("hud")
	# Hold the prep while the pick panel is looked at.
	arena.set("prep_left", 60.0)
	hud.panels.pick_left = 50.0
	await at.wait(0.5)
	_check(hud.panels.pick_open and hud.panels.pick_choice == Weapons.DEFAULT_PICK, "the pick opens on the M4A1", at)
	_look(hud, at)
	await at.shot("pick_01_m4a1")
	var n := 2
	for id: String in ["sniper", "groza", "sg", "lever", "m1917"]:
		await _tap(at, hud.panels.card_rect(Weapons.PICKABLE.find(id)).get_center())
		await at.wait(0.3)
		_check(hud.panels.pick_choice == id, "a tap on its card chooses the %s" % Weapons.DEFS[id].name, at)
		_look(hud, at)
		await at.shot("pick_%02d_%s" % [n, id])
		n += 1
	_check(Weapons.magazine_text("sniper") == "5 -> 7", "the FALCON SR's magazine reads 5 -> 7", at)
	# A later pick: two guns resting, the KAR98K preselected.
	hud.open_weapon_pick(Weapons.PICKABLE, "kar98k", 50.0, func(_id: String) -> void: pass, {"ar": 2, "sniper": 4},
		RoundRules.picker_rows(9, true))
	await at.wait(1.0)            # (the panel slides in again: real time, slow under software GL)
	_look(hud, at)
	await at.shot("pick_%02d_strip" % n)
	n += 1
	# The side that does not pick: the same panel read-only, without a stat panel.
	hud.watch_weapon_pick(Weapons.PICKABLE, 50.0, "WOLF", {"ar": 2}, RoundRules.picker_rows(9, false))
	await at.wait(1.0)
	_check(hud.panels.stats_h() == 0.0, "the waiting side's panel has no stat panel", at)
	_check(hud.panels.pick_rect().end.y <= hud.size.y * 0.93, "the waiting side's panel stays clear of the HP bar", at)
	await at.shot("pick_%02d_watch" % n)
	at.log_line("PICK TOUR fails=%d" % _fails)
	return 1 if _fails > 0 else 0


## The open panel's layout and its stat panel's numbers for the chosen gun.
func _look(hud: HUD, at: Node) -> void:
	var p := hud.panels
	var vs := hud.size
	var r := p.pick_rect()
	var sr := p.stats_rect()
	var last := p.card_rect(p.pick_options.size() - 1)
	var id := p.pick_choice
	_check(Rect2(Vector2.ZERO, vs).encloses(r) and r.end.y <= vs.y * 0.93,
		"%s: the panel inside the screen and clear of the HP bar (bottom %.0f of %.0f)" % [id, r.end.y, vs.y], at)
	_check(r.encloses(sr) and sr.position.y > last.end.y and sr.end.y < p.select_rect().position.y,
		"%s: the stat panel under the cards and above SELECT" % id, at)
	_check(p.stat_rect(0).size.y >= 18.0, "%s: stat rows %.0f px tall" % [id, p.stat_rect(0).size.y], at)
	var bars := Weapons.stat_bars(id)
	var ok := true
	for key: String in Weapons.STATS:
		if key != "MAGAZINE":
			ok = ok and float(bars[key]) >= 0.0 and float(bars[key]) <= 100.0
	_check(ok and int(bars.MAGAZINE) == int(Weapons.DEFS[id].mag), "%s: eight stats from its numbers" % id, at)
	at.log_line("%s bars: %s" % [id, str(bars)])


## The autotest helpers take window pixels; HUD rects are in the (stretched) viewport.
func _tap(at: Node, pos: Vector2) -> void:
	var xf: Transform2D = at.get_tree().root.get_final_transform()
	at.touch(7, xf * pos, true)
	await at.wait(0.05)
	at.touch(7, xf * pos, false)
	await at.wait(0.05)


func _check(ok: bool, what: String, at: Node) -> void:
	if not ok:
		_fails += 1
	at.log_line(("ok: " if ok else "FAIL: ") + what)
