extends RefCounted
## Unit tests of the 1 vs 1 match feedback (round 8): the ELIMINATED BY card against the HP block,
## whose HP the block shows, damage-number bursts, the minimap's view, the two-line kill feed, the
## quick wall, the settings migration v8 and the hit effects (bursts, the hit splash, the
## explosion's fade). Run from tests/run_tests.gd (which counts the checks).

const LogCount := preload("res://tests/ui3_unit.gd").LogCount

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me._test_death_card()
	me._test_damage_numbers()
	me._test_migration_v8()
	me._test_minimap_whole()
	me._test_break_controls()
	me._test_solo_feed()
	me._test_kill_badge()
	me._test_zoom_label()
	me._test_gun_alert()
	me._test_impact_kind()
	me._test_burst_placed()
	me._test_splash_reuse()
	me._test_explosion_fade()
	me._test_outline_meshes()
	me._test_no_room()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _hud() -> HUD:
	var hud := HUD.new()
	hud.layout = HudLayout.resolve({})
	return hud


## The card ends left of the HP block's first armour icon from 16:10 to 22:9; a dead player (in
## the round or in the break) gets no HP block of their own, a spectator the watched fighter's.
func _test_death_card() -> void:
	var hud := _hud()
	for aspect: float in [16.0 / 10.0, 16.0 / 9.0, 18.0 / 9.0, 19.5 / 9.0, 20.0 / 9.0, 22.0 / 9.0]:
		var vs := Vector2(roundf(720.0 * aspect), 720.0)
		var u := HudLayout.unit(vs)
		var card := hud.death_card_rect(vs, u)
		var icon_x := float(hud.hp_geometry(vs, u).x0)
		_check(card.end.x <= icon_x - 0.01 * u + 0.01, "aspect %.2f: the ELIMINATED BY card (right %.0f) ends 0.01u before the HP icons (%.0f)" % [aspect, card.end.x, icon_x])
		_check(card.position.x >= 0.0 and card.size.x >= 0.2 * u, "aspect %.2f: the card keeps a usable width" % aspect)
	var me := Player.new()
	var foe := Fighter.new()
	hud.player = me
	_check(hud.hp_subject() == me, "alive: the HP block is the player's")
	me.alive = false
	hud.match_over = true
	_check(hud.hp_subject() == null, "dead in the break (match_over): no HP block of the dead player")
	hud.match_over = false
	me.spectating = foe
	_check(hud.hp_subject() == foe, "spectating the killer: the HP block shows the killer's HP")
	foe.hp = 120.0
	_check(hud.hp_label() == "HP 120/%d" % int(foe.hp_max), "the label reads the watched fighter's HP (got %s)" % hud.hp_label())
	foe.alive = false
	_check(hud.hp_subject() == null, "nobody alive to watch: no HP block")
	hud.free()
	me.free()
	foe.free()


## Damage numbers (FLOAT, the one style since 1.14): a 10-hit burst (one hit every 0.07 s) shows
## a number for each hit, each near the point it hit, adding up to the burst's damage, the
## headshot's marked; numbers are 0.032u .. 0.05u (lanes, merging, life: tests/hit_feedback_unit.gd).
func _test_damage_numbers() -> void:
	var hud := _hud()
	var foe := Fighter.new()
	var u := 720.0
	for i in 10:
		hud._add_damage_number(foe, 20.0, i == 4, Vector3(0.05 * i, 1.2, 0.0))
		hud._dmg_numbers[hud._dmg_numbers.size() - 1].tick = -10 - i     # (each hit in a frame of its own)
		for n: Dictionary in hud._dmg_numbers:
			n.t += 0.07
	_check(hud._dmg_numbers.size() == 10 and hud._dmg_numbers.all(func(n: Dictionary) -> bool: return HUD.dmg_alive(n)),
		"a 10-hit burst shows a number for each hit (got %d)" % hud._dmg_numbers.size())
	var total := 0.0
	var near := true
	for i in hud._dmg_numbers.size():
		var n: Dictionary = hud._dmg_numbers[i]
		total += float(n.amount)
		near = near and hud._dmg_anchor3(n).is_equal_approx(Vector3(0.05 * i, 1.2, 0.0)) and HUD.dmg_offset(n, u).length() < 0.15 * u
	_check(near, "each number hangs from the point it hit and stays within 0.15u of it")
	_check(is_equal_approx(total, 200.0), "the numbers add up to the burst's damage (got %.0f)" % total)
	_check(bool(hud._dmg_numbers[4].head) and hud._dmg_numbers.filter(func(n: Dictionary) -> bool: return bool(n.head)).size() == 1,
		"the burst's headshot marks its own number")
	_check(hud._dmg_size(20.0, false, u) <= int(0.05 * u) and hud._dmg_size(20.0, false, u) >= int(0.032 * u), "numbers are 0.032u .. 0.05u")
	hud.free()
	foe.free()


## v8: LEFT FIRE moves from always (0) to while aiming (1) only in older files still on the old
## default; a v8 file keeps 0, an older OFF stays OFF.
func _test_migration_v8() -> void:
	var keep := Game.settings.duplicate(true)
	_check(int(Game.DEFAULT_SETTINGS.left_fire) == 1, "LEFT FIRE starts while aiming")
	for case: Array in [[7, 0, 1], [5, 0, 1], [7, 2, 2], [8, 0, 0], [8, 1, 1]]:
		Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
		Game._apply_saved_settings(JSON.parse_string(JSON.stringify({"settings_version": case[0], "left_fire": case[1]})))
		_check(int(Game.settings.left_fire) == int(case[2]), "a v%d file with left_fire %d reads %d (got %d)" % [case[0], case[1], case[2], int(Game.settings.left_fire)])
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings({"settings_version": 7, "wall_quick": "yes", "hit_ring": 3})
	_check(Game.settings.wall_quick == true and not Game.settings.has("hit_ring") and not Game.settings.has("enemy_outline")
		and Game.settings.gunshot_alerts == true and Game.settings.kill_badges == true and Game.settings.damage_numbers == true,
		"round 8's switches start on and bad values fall back (the ring style and the outline switch gone since v12)")
	Game.settings = keep


## At the spawn (an end alcove) the minimap shows the whole arena: the view covers map_rect along
## its long side (a turned map may clip the corners), with at most ~10 % of the view outside it.
func _test_minimap_whole() -> void:
	var mr := Rect2(-27.6, -15.6, 55.2, 31.2)          # the arena's map_rect (MapBuilder)
	var side := 200.0
	var spawn := Vector2(-25.0, 0.0)
	var vm := HudMinimap.view_m(mr)
	_check(vm >= 55.2 and vm <= 60.0, "the view is the map's long side + 5 %% (%.1f m)" % vm)
	var xf := HudMinimap.view_xform(spawn, 0.0, side, mr, false)
	var shown := HudMinimap.view_world_rect(xf, side)
	_check(shown.encloses(mr), "north up at the spawn: the view covers map_rect (%s)" % shown)
	var xt := HudMinimap.view_xform(spawn, PI * 0.5, side, mr, true)
	var a := xt * Vector2(mr.position.x, mr.get_center().y)
	var b := xt * Vector2(mr.end.x, mr.get_center().y)
	_check(Rect2(0, 0, side, side).grow(0.5).has_point(a) and Rect2(0, 0, side, side).grow(0.5).has_point(b),
		"turned at the spawn: both short walls are on the minimap")
	var outside := 1.0 - shown.intersection(mr.grow(0.0)).get_area() / shown.get_area()
	_check(HudMinimap.view_center(spawn, Rect2(-100, -100, 200, 200), 28.0).distance_to(spawn) < 0.01,
		"on a big map the view follows the player")
	_check(HudMinimap.view_m(Rect2(-100, -100, 200, 200)) == HudMinimap.VIEW_M, "a map too big to show whole keeps the 28 m window")
	_check(shown.get_center().distance_to(mr.get_center()) < 0.01, "the map sits in the middle of the view (%.0f %% of the view is outside its long walls)" % (outside * 100.0))


## A stand-in arena in the break (phase 3).
class BreakArena extends Node:
	var phase := 3


## The round break keeps the controls for a player still standing; a dead one gets them back at the
## next round's band; the match's end shows none.
func _test_break_controls() -> void:
	var hud := _hud()
	var a := BreakArena.new()
	var me := Player.new()
	hud.player = me
	hud.arena = a
	_check(hud._break.is_empty() and hud.break_score(true) == 0 and hud.break_score(false) == 0,
		"no break on screen: the plates' break score is 0 (no error on an empty break)")
	_check(hud.controls_shown(), "in the fight the controls show")
	hud.match_over = true
	hud._break = {"age": RoundRules.BREAK_RESULT_AT + 0.5, "title": "VICTORY", "round": 2}
	_check(hud.controls_shown(), "the break: a living player keeps the controls")
	me.alive = false
	_check(not hud.controls_shown(), "the break: a dead player has no controls")
	hud._break.age = RoundRules.BREAK_BAND_AT + 0.2
	_check(hud.controls_shown(), "from the next round's band everyone has the controls")
	me.alive = true
	hud._result = {"title": "VICTORY", "age": 0.5, "sub": ""}
	_check(not hud.controls_shown(), "the match's end: no controls")
	hud.free()
	me.free()
	a.free()


## The 1 vs 1 feed: one line at 0.767; a second at the same time under it at 0.80; a third pushes
## the oldest out; lines live 3.5 s; a death to the zone reads "<NAME> ELIMINATED" with no killer.
func _test_solo_feed() -> void:
	var hud := _hud()
	hud.feed_lines = 2
	_check(is_equal_approx(HUD.solo_feed_y(0, 1), 0.767), "one line at 0.767")
	_check(is_equal_approx(HUD.solo_feed_y(1, 2), 0.767) and is_equal_approx(HUD.solo_feed_y(0, 2), 0.80), "a second line stacks under the first (0.80)")
	hud.add_kill_feed("A", "B", "AR", "", false, false)
	hud.add_kill_feed("C", "", "", "", false, false, "ELIMINATED")
	hud.add_kill_feed("D", "", "", "", false, false, "LEFT")
	_check(hud._kill_feed.size() == 2 and String(hud._kill_feed[1].killer) == "C", "two lines at most, the oldest goes")
	_check(is_equal_approx(float(hud._kill_feed[0].t), HUD.FEED_LIFE_SOLO) and HUD.FEED_LIFE_SOLO <= 4.0, "1 vs 1 lines stay about 3 s")
	_check(String(hud._kill_feed[1].victim) == "" and String(hud._kill_feed[1].verb) == "ELIMINATED", "a zone death names no killer")
	hud.free()


## The kill badge names the player; DOUBLE / TRIPLE only in DUO / SQUAD.
func _test_kill_badge() -> void:
	_check(HUD.streak_word(1, true, false) == "ELIMINATED" and HUD.streak_word(2, true, false) == "DOUBLE"
		and HUD.streak_word(3, true, true) == "TRIPLE" and HUD.streak_word(4, true, false) == "TRIPLE", "DUO / SQUAD streak words")
	_check(HUD.streak_word(2, false, true) == "HEADSHOT" and HUD.streak_word(2, false, false) == "ELIMINATED", "no streak words in the 1 vs 1")
	var hud := _hud()
	var me := Player.new()
	me.display_name = "WOLF"
	hud.player = me
	hud.kill_banner("BOT X", false)
	_check(String(hud._kill_banner.by) == "WOLF", "the badge's plate names the player")
	hud.free()
	me.free()


## The scope button's zoom label follows the gun's sight.
func _test_zoom_label() -> void:
	var ok := true
	for id: String in Weapons.DEFS:
		var d: Dictionary = Weapons.DEFS[id]
		var want := String({"reddot": "1X", "2x": "2X", "sniper": "8X"}.get(Player.sight_of(d), ""))
		ok = ok and HUD.zoom_label(d) == want
	_check(ok, "every gun's scope label matches its sight (none without one)")
	_check(HUD.zoom_label({"scope": "none"}) == "" and HUD.zoom_label({"scope": "sniper"}) == "8X", "no sight, no label; a sniper scope 8X")


## Gunshot alerts fade with distance: full close by, none at 60 m and beyond.
func _test_gun_alert() -> void:
	_check(is_equal_approx(HUD.gun_alert_alpha(0.0), 1.0) and is_equal_approx(HUD.gun_alert_alpha(30.0), 0.5)
		and HUD.gun_alert_alpha(60.0) == 0.0 and HUD.gun_alert_alpha(90.0) == 0.0, "a gunshot alert's opacity is 1 - dist / 60")
	var hud := _hud()
	var me := Player.new()
	var foe := Fighter.new()
	hud.player = me
	var keep: Variant = Game.settings.get("gunshot_alerts", true)
	Game.settings.gunshot_alerts = false
	hud.gun_alert(foe)
	_check(hud._gun_alerts.is_empty(), "GUNSHOT ALERTS off: no alert")
	Game.settings.gunshot_alerts = keep
	hud.gun_alert(me)
	_check(hud._gun_alerts.is_empty(), "the player's own shots never alert")
	hud.free()
	me.free()
	foe.free()


## Impact sounds by what the bullet hit.
func _test_impact_kind() -> void:
	var a := Node3D.new()
	a.name = "Container_3"
	var b := Node3D.new()
	b.name = "Crate_1"
	var c := Node3D.new()
	c.name = "WallNorth"
	var g := Node3D.new()
	g.add_to_group("wood")
	_check(Effects.impact_kind(a) == "metal" and Effects.impact_kind(b) == "wood" and Effects.impact_kind(c) == "concrete"
		and Effects.impact_kind(g) == "wood" and Effects.impact_kind(null) == "concrete", "impact sounds: metal, wood, concrete")
	for n in [a, b, c, g]:
		n.free()
	for f: String in ["weapon_draw", "punch_swish", "punch_hit", "dry_click", "bullet_whiz", "impact_metal", "impact_wood",
			"impact_concrete", "grunt_1", "grunt_2", "grunt_3"]:
		_check(ResourceLoader.exists("res://assets/audio/%s.wav" % f), "the sound %s ships" % f)


## The tweens made since `before` (an earlier get_processed_tweens()), to step them by hand.
func _new_tweens(before: Array) -> Array[Tween]:
	var made: Array[Tween] = []
	for tw: Tween in t.get_tree().get_processed_tweens():
		if not before.has(tw):
			made.append(tw)
	return made


## A particle burst emits only where it is put. A CPUParticles3D that enters the tree emitting
## spawns its one-shot burst there and then, where it stands: added before it was placed, every
## burst flashed at the world origin. (A headless run draws no particles: the check is on the
## burst as it enters the tree, emitting or not and where.)
func _test_burst_placed() -> void:
	var root := Node3D.new()
	t.add_child(root)
	var at := Vector3(40.0, 3.0, -25.0)
	var entered: Array = []           # [emitting, where] of each burst as it entered the tree
	root.child_entered_tree.connect(func(n: Node) -> void:
		if n is CPUParticles3D:
			entered.append([(n as CPUParticles3D).emitting, (n as Node3D).global_position]))
	Effects._burst(root, at, Vector3.UP, Color.WHITE, 8, 3.5, 0.03, 0.25)
	var p := root.get_child(root.get_child_count() - 1) as CPUParticles3D
	var ok_in := false
	if entered.size() == 1:
		var was_emitting: bool = entered[0][0]
		var where: Vector3 = entered[0][1]
		ok_in = not was_emitting or where.is_equal_approx(at)
	_check(ok_in and p.emitting and p.global_position.is_equal_approx(at),
		"a burst emits only where it is put (as it entered the tree: %s; then emitting %s at %s)" % [entered, p.emitting, p.global_position])
	root.free()


## A hit splash taken again from the pool drops its last tween: the two fought over its scale and
## alpha, and the old one's end (hide) cut the new splash short.
func _test_splash_reuse() -> void:
	Effects.load_textures()
	_check(Effects.splash_tex != null, "the hit splash's texture ships")
	if Effects.splash_tex == null:
		return
	var kept: Array[Sprite3D] = Effects._splash
	var kept_next := Effects._splash_next
	var fresh: Array[Sprite3D] = []
	Effects._splash = fresh
	Effects._splash_next = 0
	var before := t.get_tree().get_processed_tweens()
	# A new splash has no last tween to drop, and looking for one reports nothing: get_meta() with
	# a null default still made the engine report a missing key once for every new sprite.
	var errs := LogCount.new("'meta' values", Logger.ERROR_TYPE_ERROR)
	OS.add_logger(errs)
	for i in Effects.SPLASH_POOL:
		Effects.hit_splash(t, Vector3(i, 60.0, 0.0))
	OS.remove_logger(errs)
	_check(errs.n == 0, "a new hit splash looks for a last tween without an engine error (%d reported)" % errs.n)
	var first: Sprite3D = Effects._splash[0]
	var tweens := _new_tweens(before)
	for tw in tweens:
		tw.custom_step(0.15)
	before = t.get_tree().get_processed_tweens()
	Effects.hit_splash(t, Vector3(9.0, 60.0, 0.0))        # the pool is full: its first splash again
	tweens.append_array(_new_tweens(before))
	_check(Effects._splash.size() == Effects.SPLASH_POOL and first.global_position.is_equal_approx(Vector3(9.0, 60.0, 0.0)),
		"a full pool of hit splashes takes its first one again")
	for tw in tweens:
		if tw.is_valid():
			tw.custom_step(0.12)      # past the old tween's end (0.25 s), not the new one's
	_check(first.visible and first.modulate.a > 0.3, "a reused hit splash lives its whole time, its old tween gone (shown %s, alpha %.2f)"
		% [first.visible, first.modulate.a])
	for tw in tweens:
		tw.kill()
	for s in Effects._splash:
		s.free()
	Effects._splash = kept
	Effects._splash_next = kept_next


## The explosion's ball fades by its own material's alpha: GeometryInstance3D.transparency, which
## the Compatibility renderer (the phones') does not draw, left it solid to its end. The material
## all the effects share stays as it was.
func _test_explosion_fade() -> void:
	var scene := t.get_tree().current_scene
	var kids := scene.get_children()
	var before := t.get_tree().get_processed_tweens()
	Effects.explosion(t, Vector3(0.0, 60.0, 0.0))
	var made: Array[Node] = []
	var ball: MeshInstance3D = null
	for c in scene.get_children():
		if not kids.has(c):
			made.append(c)
			if c is MeshInstance3D and (c as MeshInstance3D).mesh is SphereMesh:
				ball = c as MeshInstance3D
	_check(ball != null, "an explosion makes its ball")
	if ball == null:
		return
	var shared := Effects._mat(Color(1.0, 0.7, 0.3, 0.7))
	var m := ball.material_override as StandardMaterial3D
	_check(m != null and m != shared and m.transparency == BaseMaterial3D.TRANSPARENCY_ALPHA and m.blend_mode == shared.blend_mode
		and m.shading_mode == shared.shading_mode and m.albedo_color.is_equal_approx(shared.albedo_color),
		"the explosion's ball starts with its own copy of the effects' material")
	var tweens := _new_tweens(before)
	for tw in tweens:
		tw.custom_step(0.125)        # half its 0.25 s
	var a := m.albedo_color.a if m else -1.0
	_check(absf(a - 0.35) < 0.01 and is_zero_approx(ball.transparency) and absf(shared.albedo_color.a - 0.7) < 0.001,
		"half way the ball's material is half as opaque (alpha %.3f), no GeometryInstance3D.transparency (%.2f), the shared material kept"
		% [a, ball.transparency])
	for tw in tweens:
		tw.kill()
	for n in made:
		n.free()


## ENEMY OUTLINE: only the outer silhouette (skin and outfit) gets the hull; the eyes, brows,
## lashes, hair and alpha-cut cards never do (a hull round them rang the eyes and painted the face).
func _test_outline_meshes() -> void:
	for n: String in ["Eyes", "Eyebrows", "Eyelashes", "Hair_Default", "Teeth"]:
		_check(not CharacterModel.outline_mesh_ok(n), "no outline on %s" % n)
	for n: String in ["Body_Head", "Body_Torso", "Body_Hands", "Outfit_shadow_Top", "Outfit_desert_Cap"]:
		_check(CharacterModel.outline_mesh_ok(n), "the outline on %s" % n)
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("neon", false)
	m.set_outline(true)
	var on_body := false
	var on_inner := false
	for n: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[n]
		for i in mi.mesh.get_surface_count():
			var bm := mi.get_surface_override_material(i) as BaseMaterial3D
			if bm == null or bm.next_pass == null:
				continue
			if CharacterModel.outline_mesh_ok(n) and bm.transparency == BaseMaterial3D.TRANSPARENCY_DISABLED:
				on_body = true
			else:
				on_inner = true
	_check(on_body and not on_inner, "set_outline puts the hull on the body and outfit only (body %s, inner %s)" % [on_body, on_inner])
	m.set_outline(false)
	var left := false
	for n: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[n]
		for i in mi.mesh.get_surface_count():
			var bm := mi.get_surface_override_material(i) as BaseMaterial3D
			left = left or (bm != null and bm.next_pass != null)
	_check(not left, "set_outline(false) clears every hull")
	m.free()


## NO ROOM (a stance, JUMP or SPRINT the body has no room for) sits just above its own button, whole on
## the screen and away from the crosshair, and leaves the middle slot alone: ZONE SHRINKING stays,
## a kill banner up or not.
func _test_no_room() -> void:
	var hud := _hud()
	var run_was: Variant = Game.settings.get("run_mode", 2)
	Game.settings["run_mode"] = 2             # (MIXED: the SPRINT button shows)
	for id: String in ["prone", "crouch", "jump", "sprint"]:
		for banner: float in [0.0, 1.0]:
			hud.show_center("ZONE SHRINKING", 2.0, Color(1.0, 0.3, 0.3), 80)
			hud._kill_banner.t = banner
			hud._no_room(id)
			_check(String(hud._center.text) == "ZONE SHRINKING" and float(hud._center.t) == 2.0,
				"a refused %s keeps ZONE SHRINKING in the middle (kill banner %s)" % [id.to_upper(), str(banner > 0.0)])
		for aspect: float in [16.0 / 9.0, 20.0 / 9.0, 22.0 / 9.0]:
			var vs := Vector2(roundf(720.0 * aspect), 720.0)
			var u := HudLayout.unit(vs)
			var w: Dictionary = hud.layout[id]
			var c := HudLayout.center(w, vs)
			var r := HudLayout.radius(w, vs)
			var at := hud.no_room_spot(vs, u)
			var half := HudDraw.text_width("NO ROOM", int(0.034 * u)) * 0.5
			_check(at.is_finite() and at.y < c.y - r and at.y > c.y - r - 0.08 * u and absf(at.x - c.x) <= half + r,
				"aspect %.2f: NO ROOM for %s sits just above its button (%s, button %s r %.0f)" % [aspect, id.to_upper(), str(at), str(c), r])
			_check(at.x - half >= 0.0 and at.x + half <= vs.x and at.y >= 0.0,
				"aspect %.2f: NO ROOM for %s is whole on the screen" % [aspect, id.to_upper()])
			_check(at.distance_to(vs * 0.5) > 0.2 * u, "aspect %.2f: NO ROOM for %s is away from the crosshair" % [aspect, id.to_upper()])
	hud._room_note.t = 0.0
	_check(not hud.no_room_spot(Vector2(1600, 720), 720.0).is_finite(), "NO ROOM gone once its time is up")
	hud._no_room("nothing")
	_check(not hud.no_room_spot(Vector2(1600, 720), 720.0).is_finite(), "no NO ROOM for a button the layout has not")
	Game.settings["run_mode"] = run_was
	hud.free()
