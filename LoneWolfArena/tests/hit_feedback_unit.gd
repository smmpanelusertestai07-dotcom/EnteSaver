extends RefCounted
## Unit tests of HIT FEEDBACK (1.13): the settings and their migration (v11), the enemy outline
## (stencil-masked hull, its colours), the hit marker (body, head, kill, the switches), FLOAT damage
## numbers, the damage direction marks and the settings page. Run from tests/run_tests.gd.

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	var keep: Dictionary = Game.settings.duplicate(true)
	me._test_settings_v11()
	me._test_colors()
	me._test_marker()
	me._test_float_numbers()
	me._test_damage_dir()
	me._test_outline()
	me._test_page()
	Game.settings = keep
	CharacterModel.set_outline_color(int(Game.settings.get("outline_color", 0)))


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _hud() -> HUD:
	var hud := HUD.new()
	hud.layout = HudLayout.resolve({})
	return hud


## v11: the new keys and their defaults; an older file's ring style goes back to the X alone (the
## ring is a style now), a v11 file keeps it; bad values fall back or are clamped.
func _test_settings_v11() -> void:
	var d: Dictionary = Game.DEFAULT_SETTINGS
	_check(d.enemy_outline == true and d.outline_color == 0 and d.hit_marker == true and d.hit_marker_color == 0
		and d.headshot_color == 0 and d.hit_sound == true and d.damage_numbers == true and d.damage_style == HudHits.DMG_FLOAT
		and d.damage_color == 0 and d.damage_direction == true and d.hit_ring == false,
		"v11 defaults: outline ON red, marker ON white, head yellow, hit sound ON, numbers FLOAT yellow, direction ON, the X alone")
	_check(CharacterModel.OUTLINE_COLOR_NAMES[0] == "RED" and HudHits.MARKER_NAMES[0] == "WHITE" and HudHits.HEAD_NAMES[0] == "YELLOW"
		and HudHits.DAMAGE_NAMES[0] == "YELLOW", "the default colours are the first of each list")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify({"settings_version": 10, "hit_ring": true, "enemy_outline": false})))
	_check(Game.settings.hit_ring == false and Game.settings.enemy_outline == false and Game.settings.settings_version == 11,
		"a v10 file: the ring style goes (X alone), its ENEMY OUTLINE OFF stays")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify({"settings_version": 11, "hit_ring": true, "outline_color": 9,
		"hit_marker_color": -3, "headshot_color": 2, "damage_style": 5, "hit_sound": "no", "damage_direction": false})))
	var s := Game.settings
	_check(s.hit_ring == true and s.outline_color == 4 and s.hit_marker_color == 0 and s.headshot_color == 2 and s.damage_style == 1
		and s.hit_sound == true and s.damage_direction == false, "a v11 file keeps its picks; out-of-range colours are clamped, bad switches fall back")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)


## Every list has five colours with a name each; a headshot's number never looks like a body hit's.
func _test_colors() -> void:
	_check(CharacterModel.OUTLINE_COLORS.size() == 5 and CharacterModel.OUTLINE_COLOR_NAMES == ["RED", "YELLOW", "PURPLE", "WHITE", "CYAN"],
		"OUTLINE COLOR: red, yellow, purple, white, cyan")
	_check(HudHits.MARKER_COLORS.size() == HudHits.MARKER_NAMES.size() and HudHits.HEAD_COLORS.size() == HudHits.HEAD_NAMES.size()
		and HudHits.DAMAGE_COLORS.size() == HudHits.DAMAGE_NAMES.size() and HudHits.MARKER_NAMES == ["WHITE", "RED", "YELLOW", "GREEN", "CYAN"],
		"each colour list names its colours (HIT MARKER COLOR white, red, yellow, green, cyan)")
	var apart := true
	for dc in HudHits.DAMAGE_COLORS.size():
		for hc in HudHits.HEAD_COLORS.size():
			Game.settings.damage_color = dc
			Game.settings.headshot_color = hc
			apart = apart and not HudHits.close_colors(HudHits.number_color(true), HudHits.number_color(false))
	_check(apart, "for every pick a headshot's number has its own colour, apart from a body hit's")
	Game.settings.damage_color = 0
	Game.settings.headshot_color = 1
	_check(HudHits.number_color(true) == HudHits.HEAD_COLORS[1] and HudHits.number_color(false) == HudHits.DAMAGE_COLORS[0],
		"numbers: DAMAGE COLOR for the body, HEADSHOT COLOR for the head")
	Game.settings.hit_marker_color = 3
	_check(HudHits.marker_color("body") == HudHits.MARKER_COLORS[3] and HudHits.marker_color("head") == HudHits.HEAD_COLORS[1]
		and HudHits.marker_color("kill") == HudHits.KILL_COLOR, "the marker: its colour, the headshot colour, a kill always red")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)


## The marker: a headshot's X larger than a hit's and a kill's larger and thicker still; each pops
## in and settles; the switches (HIT MARKER off: none) and the kill's marker after confirm_kill.
func _test_marker() -> void:
	var u := 720.0
	var settle := HudHits.POP_T + 0.01
	var b := HudHits.tick_geometry("body", settle, u, 20.0)
	var h := HudHits.tick_geometry("head", settle, u, 20.0)
	var k := HudHits.tick_geometry("kill", settle, u, 20.0)
	_check(b.x > 20.0 and b.y - b.x > 8.0, "the X's ticks start outside the crosshair ring and are about 13 px long at 720p")
	_check(h.y - h.x > b.y - b.x and k.y - k.x > h.y - h.x and k.z > h.z and h.z >= b.z, "head ticks larger than a hit's, a kill's larger and thicker")
	_check(HudHits.pop_factor("kill", 0.0) > HudHits.pop_factor("body", 0.0) and HudHits.pop_factor("body", 0.0) > 1.1
		and is_equal_approx(HudHits.pop_factor("kill", settle), 1.0), "the ticks pop in larger (a kill's most) and settle")
	_check(HudHits.life("kill") > HudHits.life("body"), "a kill's marker stays longer")
	var hud := _hud()
	var foe := Fighter.new()
	Game.settings.hit_sound = false
	hud._on_hit_landed(foe, 30.0, false, Vector3.ZERO, false)
	_check(hud.hit_kind() == "body", "a hit: the body marker")
	hud._hit_tick = -1
	hud._on_hit_landed(foe, 70.0, true, Vector3.ZERO, false)
	_check(hud.hit_kind() == "head", "a headshot: the head marker")
	hud._on_hit_landed(null, 30.0, false, Vector3.ZERO, true)
	_check(hud.hit_kind() == "kill" and hud._kill_x_t > 0.0, "a kill: the kill marker (and the X on the enemy)")
	var hud2 := _hud()
	Game.settings.hit_marker = false
	hud2._on_hit_landed(null, 30.0, true, Vector3.ZERO, true)
	_check(hud2.hit_kind() == "" and hud2._head_icon_t == 0.0, "HIT MARKER OFF: no marker, no head icon, even for a kill")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	hud.free()
	hud2.free()
	foe.free()


## FLOAT: every hit its own number; quick hits on one target take lanes side by side (none on top
## of another); a shot's parts of one kind in the same frame add up; head and body stay apart; at
## most FLOAT_MAX; gone after FLOAT_LIFE.
func _test_float_numbers() -> void:
	Game.settings.damage_style = HudHits.DMG_FLOAT
	var hud := _hud()
	var foe := Fighter.new()
	var u := 720.0
	for i in 5:
		hud._add_float_number(foe, 22.0, false, Vector3.ZERO)
		hud._dmg_numbers[hud._dmg_numbers.size() - 1].tick = -10 - i     # (each hit in a frame of its own)
		for n: Dictionary in hud._dmg_numbers:
			n.t += 0.07
	_check(hud._dmg_numbers.size() == 5, "five quick hits: five numbers (got %d)" % hud._dmg_numbers.size())
	var lanes := hud._dmg_numbers.map(func(n: Dictionary) -> int: return int(n.lane))
	_check(lanes == [0, 1, 2, 3, 4], "the run takes the lanes in turn (%s)" % [lanes])
	var apart := true
	for i in hud._dmg_numbers.size():
		for j in range(i + 1, hud._dmg_numbers.size()):
			var a := HUD.dmg_offset(hud._dmg_numbers[i], u)
			var c := HUD.dmg_offset(hud._dmg_numbers[j], u)
			apart = apart and absf(a.x - c.x) > 0.025 * u
	_check(apart, "numbers of a quick run sit side by side, at least 0.025u apart")
	var first: Dictionary = hud._dmg_numbers[0]
	_check(HUD.dmg_offset(first, u).y < -0.02 * u and HUD.dmg_offset(first, u).length() < 0.15 * u, "a number rises from where it hit, and stays near it")
	hud._dmg_numbers.clear()
	hud._add_float_number(foe, 20.0, false, Vector3.ZERO)
	hud._add_float_number(foe, 15.0, false, Vector3.ZERO)
	hud._add_float_number(foe, 60.0, true, Vector3.ZERO)
	_check(hud._dmg_numbers.size() == 2 and is_equal_approx(float(hud._dmg_numbers[0].amount), 35.0) and bool(hud._dmg_numbers[1].head),
		"one frame: the body parts add up (a shotgun shell), the head part keeps its own number")
	_check(HudHits.number_size(60.0, true, u) > HudHits.number_size(60.0, false, u), "a headshot's number is larger")
	hud._dmg_numbers.clear()
	for i in HUD.FLOAT_MAX + 4:
		hud._add_float_number(foe, 10.0, false, Vector3.ZERO)
		hud._dmg_numbers[hud._dmg_numbers.size() - 1].tick = -100 - i
	_check(hud._dmg_numbers.size() == HUD.FLOAT_MAX, "at most %d numbers" % HUD.FLOAT_MAX)
	var n0: Dictionary = hud._dmg_numbers[0]
	n0.t = HudHits.FLOAT_LIFE - 0.01
	_check(HUD.dmg_alive(n0) and HudHits.float_alpha(0.0) == 1.0 and HudHits.float_alpha(HudHits.FLOAT_LIFE - 0.01) < 0.1, "a number fades out at its end")
	n0.t = HudHits.FLOAT_LIFE
	_check(not HUD.dmg_alive(n0), "and goes after %.1f s" % HudHits.FLOAT_LIFE)
	Game.settings.damage_style = HudHits.DMG_STACK
	hud._dmg_numbers.clear()
	hud._add_damage_number(foe, 20.0, false, Vector3.ZERO)
	hud._add_damage_number(foe, 20.0, false, Vector3.ZERO)
	_check(hud._dmg_numbers.size() == 1 and is_equal_approx(float(hud._dmg_numbers[0].amount), 40.0), "STACK adds a burst into one number")
	# The settings' preview plays the same styles.
	var fl := SettingsPanel.live_numbers(0.5, HudHits.DMG_FLOAT, u)
	var st := SettingsPanel.live_numbers(0.5, HudHits.DMG_STACK, u)
	_check(fl.size() == 4 and st.size() == 1 and is_equal_approx(float(st[0].amount), 92.0), "the preview: FLOAT four numbers, STACK their sum")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	hud.free()
	foe.free()


## DAMAGE DIRECTION: the mark's angle (ahead up, right right, behind down); one mark per shooter,
## refreshed; none with the setting off.
func _test_damage_dir() -> void:
	var at := Vector3.ZERO
	var fwd := Vector3(0, 0, -1)
	var right := Vector3(1, 0, 0)
	_check(is_equal_approx(HudHits.dir_angle(at, Vector3(0, 0, -5), fwd, right), -PI * 0.5)
		and is_equal_approx(HudHits.dir_angle(at, Vector3(5, 0, 0), fwd, right), 0.0)
		and is_equal_approx(absf(HudHits.dir_angle(at, Vector3(0, 0, 5), fwd, right)), PI * 0.5), "the mark points ahead up, right right, behind down")
	var hud := _hud()
	var foe := Fighter.new()
	var other := Fighter.new()
	hud.add_damage_dir(Vector3(1, 0, 0), 20.0, foe)
	hud.add_damage_dir(Vector3(2, 0, 0), 20.0, foe)
	hud.add_damage_dir(Vector3(0, 0, 3), 20.0, other)
	_check(hud._dmg_dirs.size() == 2 and (hud._dmg_dirs[0].pos as Vector3).x == 2.0 and float(hud._dmg_dirs[0].dmg) > 20.0,
		"one mark per shooter: a new hit moves and strengthens it")
	hud._dmg_dirs.clear()
	var me := Player.new()
	hud.player = me
	Game.settings.damage_direction = false
	hud._on_damaged(20.0, Vector3(1, 0, 0), false, foe)
	_check(hud._dmg_dirs.is_empty(), "DAMAGE DIRECTION OFF: no mark")
	Game.settings.damage_direction = true
	hud._on_damaged(20.0, Vector3(1, 0, 0), false, foe)
	_check(hud._dmg_dirs.size() == 1, "on: a mark toward the shooter")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	hud.free()
	me.free()
	foe.free()
	other.free()


## ENEMY OUTLINE: every surface of an outlined fighter writes the stencil, only the skin and outfit
## carry the hull, which reads it (drawn outside the silhouette only); off clears both; the colour
## follows OUTLINE COLOR.
func _test_outline() -> void:
	var code := CharacterModel.OUTLINE_SHADER
	_check(code.contains("stencil_mode read, compare_not_equal, %d" % CharacterModel.OUTLINE_STENCIL) and code.contains("cull_front")
		and code.contains("unshaded") and code.contains("depth_draw_never") and not code.contains("depth_test_disabled"),
		"the hull: unshaded, front faces culled, outside the stencil only, depth-tested (never through walls)")
	var m := CharacterModel.new()
	t.add_child(m)
	m.setup("shadow", false)
	m.set_outline(true)
	var all_stencil := true
	var hull_ok := true
	var hulls := 0
	for n: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[n]
		for i in mi.mesh.get_surface_count():
			var bm := mi.get_surface_override_material(i) as BaseMaterial3D
			if bm == null:
				continue
			all_stencil = all_stencil and bm.stencil_mode == BaseMaterial3D.STENCIL_MODE_CUSTOM \
				and bm.stencil_flags == BaseMaterial3D.STENCIL_FLAG_WRITE and bm.stencil_reference == CharacterModel.OUTLINE_STENCIL
			var want := CharacterModel.outline_mesh_ok(n) and bm.transparency == BaseMaterial3D.TRANSPARENCY_DISABLED
			hull_ok = hull_ok and (bm.next_pass == CharacterModel.outline_material()) == want
			hulls += 1 if bm.next_pass != null else 0
	_check(all_stencil, "every surface (eyes and hair too) writes the stencil")
	_check(hull_ok and hulls >= 8, "the hull on the skin and outfit only (%d surfaces)" % hulls)
	Game.settings.outline_color = 2
	CharacterModel.set_outline_color(2)
	_check(CharacterModel.outline_material().get_shader_parameter("color") == CharacterModel.OUTLINE_COLORS[2], "OUTLINE COLOR sets the hull's colour")
	m.set_outline(false)
	var left := false
	for n: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[n]
		for i in mi.mesh.get_surface_count():
			var bm := mi.get_surface_override_material(i) as BaseMaterial3D
			left = left or (bm != null and (bm.next_pass != null or bm.stencil_mode != BaseMaterial3D.STENCIL_MODE_DISABLED))
	_check(not left, "set_outline(false) clears the hull and the stencil")
	m.free()
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	CharacterModel.set_outline_color(0)


## The page: IN-MATCH > HIT FEEDBACK holds every new setting with its row; a colour swatch and a
## style segment change the setting at once; the preview is live for each row.
func _test_page() -> void:
	var keys: Array = SettingsPanel.TAB_KEYS[9]
	_check(SettingsPanel.TABS[9] == "HIT FEEDBACK" and 9 in SettingsPanel.PREVIEW_TABS
		and keys.all(func(k: String) -> bool: return Game.DEFAULT_SETTINGS.has(k)), "HIT FEEDBACK is a preview page of real settings")
	_check(not ("enemy_outline" in SettingsPanel.TAB_KEYS[8]) and not ("damage_numbers" in SettingsPanel.TAB_KEYS[8]),
		"INFORMATION no longer holds what moved to HIT FEEDBACK")
	var panel := SettingsPanel.new()
	t.add_child(panel)
	panel._show_tab(9)
	var rows_ok := keys.all(func(k: String) -> bool: return panel._prows.has(k))
	_check(rows_ok, "a row for each HIT FEEDBACK setting")
	var sw := panel.find_child("Colors_hit_marker_color", true, false)
	_check(sw != null and sw.get_child_count() == 5, "HIT MARKER COLOR: five swatches")
	if sw:
		(sw.get_child(2) as Button).pressed.emit()
		_check(int(Game.settings.hit_marker_color) == 2, "a swatch picks its colour at once")
	var style := panel.find_child("Choice_damage_style", true, false)
	if style:
		(style.get_child(1) as Button).pressed.emit()
	_check(style != null and int(Game.settings.damage_style) == HudHits.DMG_STACK, "the number style: STACK")
	var live_ok := true
	for k: String in keys:
		panel._select(k)
		live_ok = live_ok and panel.preview_info().has("live") and String(panel.preview_info().get("value", "")) != ""
	_check(live_ok, "every row has a live preview and a value line")
	panel._select("outline_color")
	_check(panel._outline_view != null and panel._outline_view.visible, "the outline rows show the outlined fighter")
	panel._select("hit_marker")
	_check(panel._outline_view == null or not panel._outline_view.visible, "the other rows hide it")
	panel.queue_free()
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
