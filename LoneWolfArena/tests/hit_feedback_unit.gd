extends RefCounted
## Unit tests of the hit feedback, one fixed look since 1.14 (no settings but DAMAGE NUMBERS): the
## settings v12 (1.13's HIT FEEDBACK settings gone, an older file's values dropped and harmless),
## the fixed colours, the hit marker (body, head, kill) and its sound, FLOAT damage numbers, the
## damage direction marks, the enemy outline (stencil-masked hull, a fixed red, on for the other
## side only), an old file with every hit switch off still getting the fixed look, and the one hit
## row left on SETTINGS > IN-MATCH > INFORMATION. Run from tests/run_tests.gd.

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	var keep: Dictionary = Game.settings.duplicate(true)
	me._test_settings_v12()
	me._test_colors()
	me._test_marker()
	me._test_float_numbers()
	me._test_damage_dir()
	me._test_old_file_look()
	me._test_outline()
	me._test_page()
	Game.settings = keep


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _hud() -> HUD:
	var hud := HUD.new()
	hud.layout = HudLayout.resolve({})
	return hud


## A v11 file as a player who had changed everything on HIT FEEDBACK left it: every switch off,
## other colours, STACK numbers.
const OLD_PICKS := {"settings_version": 11, "hit_ring": true, "enemy_outline": false, "outline_color": 4, "hit_marker": false,
	"hit_marker_color": 3, "headshot_color": 4, "hit_sound": false, "damage_color": 2, "damage_style": 1, "damage_direction": false}


## Stops every sound player and lets go of its stream, so _played tells what a call played.
func _quiet() -> void:
	for p: AudioStreamPlayer in Audio._players:
		p.stop()
		p.stream = null


## Whether a sound effect player holds `sound` (Audio.play gives it the stream).
func _played(sound: String) -> bool:
	var s := Audio.stream(sound)
	return s != null and Audio._players.any(func(p: AudioStreamPlayer) -> bool: return p.stream == s)


static func _is_red(c: Color) -> bool:
	return c.r > 0.9 and c.g < 0.3 and c.b < 0.3


static func _is_yellow(c: Color) -> bool:
	return c.r > 0.85 and c.g > 0.75 and c.b < 0.4


## Two colours a player tells apart at a glance.
static func _apart(a: Color, b: Color) -> bool:
	return absf(a.r - b.r) + absf(a.g - b.g) + absf(a.b - b.b) > 0.45


## v12: the hit settings have no default (only DAMAGE NUMBERS stays, an on / off switch starting
## on); an older file's values for them are dropped at the load, whatever they were, and the rest
## of it loads as before; a newer or hand-edited file cannot bring one back.
func _test_settings_v12() -> void:
	var d: Dictionary = Game.DEFAULT_SETTINGS
	_check(Game.SETTINGS_VERSION == 12 and int(d.settings_version) == 12, "settings version 12")
	var known := Game.REMOVED_V12.filter(func(k: String) -> bool: return d.has(k) or Game.SETTING_RANGES.has(k) or k in Game.BOOL_SETTINGS or k in Game.BOOL_SETTINGS_R8)
	_check(Game.REMOVED_V12.size() == 10 and known.is_empty(), "the ten hit settings have no default, no range, no switch check (still known: %s)" % [known])
	_check(d.damage_numbers == true and "damage_numbers" in Game.BOOL_SETTINGS_R8, "DAMAGE NUMBERS stays: on / off, starting on")
	var old := OLD_PICKS.duplicate()
	old.merge({"damage_numbers": false, "kill_badges": false, "fps": 90, "vol_sfx": 40})
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify(old)))
	var s := Game.settings
	_check(Game.REMOVED_V12.all(func(k: String) -> bool: return not s.has(k)), "a v11 file: its hit settings are dropped")
	_check(s.damage_numbers == false and s.kill_badges == false and int(s.fps) == 90 and int(s.vol_sfx) == 40
		and int(s.settings_version) == 12, "the rest of the file loads as before (its DAMAGE NUMBERS OFF too), now version 12")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings({"settings_version": 7, "hit_ring": 3, "outline_color": "red", "damage_style": [1]})
	_check(Game.REMOVED_V12.all(func(k: String) -> bool: return not Game.settings.has(k)) and Game.settings.damage_numbers == true,
		"an older file with bad values: dropped too, no error")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings({"settings_version": 12, "hit_marker": false, "outline_color": 9, "damage_numbers": "no"})
	_check(not Game.settings.has("hit_marker") and not Game.settings.has("outline_color") and Game.settings.damage_numbers == true,
		"a v12 file naming a removed setting: dropped by the merge; a bad DAMAGE NUMBERS falls back to on")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)


## The fixed colours (1.13's defaults): the X white for a hit, yellow for a headshot, red for a
## kill; a body hit's number yellow, a headshot's red (never alike); the enemy outline a strong red.
func _test_colors() -> void:
	_check(HudHits.marker_color("body") == Color(1, 1, 1) and HudHits.marker_color("head") == Color(1.0, 0.86, 0.12)
		and HudHits.marker_color("kill") == HudHits.KILL_COLOR and _is_red(HudHits.KILL_COLOR),
		"the X: white for a hit, yellow for a headshot, red for a kill")
	_check(HudHits.number_color(false) == HudDraw.DMG_BODY and _is_yellow(HudHits.number_color(false))
		and _is_red(HudHits.number_color(true)), "the numbers: yellow for the body, red for the head")
	_check(_apart(HudHits.number_color(true), HudHits.number_color(false)) and _apart(HudHits.marker_color("head"), HudHits.marker_color("body"))
		and _apart(HudHits.marker_color("kill"), HudHits.marker_color("head")), "a headshot never looks like a body hit, a kill like either")
	_check(_is_red(CharacterModel.OUTLINE_COLOR) and CharacterModel.OUTLINE_COLOR.g < 0.1 and is_equal_approx(CharacterModel.OUTLINE_PX, 2.5),
		"the enemy outline: a strong red, 2.5 px")
	# Nothing of the old picks is read: the same colours with a v11 file's picks loaded.
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify(OLD_PICKS)))
	_check(HudHits.marker_color("body") == HudHits.MARKER_COLOR and HudHits.marker_color("head") == HudHits.HEAD_COLOR
		and HudHits.number_color(false) == HudHits.DAMAGE_COLOR and HudHits.number_color(true) == HudHits.DAMAGE_HEAD_COLOR,
		"an old file's colour picks change nothing")
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)


## The marker: a headshot's X larger than a hit's and a kill's larger and thicker still; each pops
## in and settles; always shown (no switch) with one hit sound per shot (a headshot's its own),
## and the kill's marker after confirm_kill.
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
	_quiet()
	hud._on_hit_landed(foe, 30.0, false, Vector3.ZERO, false)
	_check(hud.hit_kind() == "body" and _played("hit_body"), "a hit: the body marker and the hit sound")
	_quiet()
	hud._on_hit_landed(foe, 12.0, false, Vector3.ZERO, false)
	_check(not _played("hit_body") and not _played("hit_head"), "the same shot's other part: no second sound")
	hud._hit_tick = -1
	_quiet()
	hud._on_hit_landed(foe, 70.0, true, Vector3.ZERO, false)
	_check(hud.hit_kind() == "head" and hud._head_icon_t > 0.0 and _played("hit_head"),
		"a headshot: the head marker, the head icon and the headshot's sound")
	hud._on_hit_landed(null, 30.0, false, Vector3.ZERO, true)
	_check(hud.hit_kind() == "kill" and hud._kill_x_t > 0.0, "a kill: the kill marker (and the X on the enemy)")
	var hud2 := _hud()
	_quiet()
	hud2.confirm_kill(Vector3.ZERO)
	_check(hud2.hit_kind() == "kill" and _played("kill_confirm"), "a kill reported alone (a frag; online): the kill marker and its sound")
	hud.free()
	hud2.free()
	foe.free()


## FLOAT, the one style: every hit its own number at the point it hit; quick hits on one target
## take lanes side by side (none on top of another); a shot's parts of one kind in the same frame
## add up; head and body stay apart; a hit with no target keeps its own; at most FLOAT_MAX; gone
## after FLOAT_LIFE.
func _test_float_numbers() -> void:
	var hud := _hud()
	var foe := Fighter.new()
	var u := 720.0
	for i in 5:
		hud._add_damage_number(foe, 22.0, false, Vector3(0.1 * i, 1.4, 0.0))
		hud._dmg_numbers[hud._dmg_numbers.size() - 1].tick = -10 - i     # (each hit in a frame of its own)
		for n: Dictionary in hud._dmg_numbers:
			n.t += 0.07
	_check(hud._dmg_numbers.size() == 5, "five quick hits: five numbers (got %d)" % hud._dmg_numbers.size())
	var lanes := hud._dmg_numbers.map(func(n: Dictionary) -> int: return int(n.lane))
	_check(lanes == [0, 1, 2, 3, 4], "the run takes the lanes in turn (%s)" % [lanes])
	_check(hud._dmg_anchor3(hud._dmg_numbers[3]).is_equal_approx(Vector3(0.3, 1.4, 0.0)), "a number hangs from the point it hit")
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
	hud._add_damage_number(foe, 20.0, false, Vector3.ZERO)
	hud._add_damage_number(foe, 15.0, false, Vector3.ZERO)
	hud._add_damage_number(foe, 60.0, true, Vector3.ZERO)
	_check(hud._dmg_numbers.size() == 2 and is_equal_approx(float(hud._dmg_numbers[0].amount), 35.0) and bool(hud._dmg_numbers[1].head),
		"one frame: the body parts add up (a shotgun shell), the head part keeps its own number")
	hud._add_damage_number(null, 22.0, false, Vector3.ZERO)
	_check(hud._dmg_numbers.size() == 3 and is_equal_approx(float(hud._dmg_numbers[2].amount), 22.0), "a hit with no target keeps its own number")
	_check(HudHits.number_size(60.0, true, u) > HudHits.number_size(60.0, false, u), "a headshot's number is larger")
	hud._dmg_numbers.clear()
	for i in HUD.FLOAT_MAX + 4:
		hud._add_damage_number(foe, 10.0, false, Vector3.ZERO)
		hud._dmg_numbers[hud._dmg_numbers.size() - 1].tick = -100 - i
	_check(hud._dmg_numbers.size() == HUD.FLOAT_MAX, "at most %d numbers" % HUD.FLOAT_MAX)
	var n0: Dictionary = hud._dmg_numbers[0]
	n0.t = HudHits.FLOAT_LIFE - 0.01
	_check(HUD.dmg_alive(n0) and HudHits.float_alpha(0.0) == 1.0 and HudHits.float_alpha(HudHits.FLOAT_LIFE - 0.01) < 0.1, "a number fades out at its end")
	n0.t = HudHits.FLOAT_LIFE
	_check(not HUD.dmg_alive(n0), "and goes after %.1f s" % HudHits.FLOAT_LIFE)
	hud.free()
	foe.free()


## The damage direction (always on): the mark's angle (ahead up, right right, behind down); one
## mark per shooter, refreshed; the zone's damage makes no mark (the edge glow instead).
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
	hud._on_damaged(20.0, Vector3(1, 0, 0), false, foe)
	_check(hud._dmg_dirs.size() == 1, "a shot taken: a mark toward the shooter")
	hud._on_damaged(5.0, Vector3.ZERO, false, null)
	_check(hud._dmg_dirs.size() == 1 and hud._zone_hurt > 0.0, "the zone's damage: no mark, the edge glow")
	hud.free()
	me.free()
	foe.free()
	other.free()


## An old file with every hit switch off, other colours and STACK numbers still plays the fixed
## look: the marker and its sound, FLOAT numbers in lanes, the direction mark, the kill's marker.
func _test_old_file_look() -> void:
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify(OLD_PICKS)))
	var hud := _hud()
	var foe := Fighter.new()
	var me := Player.new()
	hud.player = me
	_quiet()
	hud._on_hit_landed(foe, 30.0, false, Vector3.ZERO, false)
	_check(hud.hit_kind() == "body" and _played("hit_body"), "HIT MARKER and HIT SOUND were OFF: the marker and its sound all the same")
	hud._dmg_numbers[0].tick = -10
	hud._add_damage_number(foe, 30.0, false, Vector3.ZERO)
	_check(hud._dmg_numbers.size() == 2 and int(hud._dmg_numbers[1].lane) == 1, "STACK was picked: FLOAT numbers side by side")
	hud._on_damaged(20.0, Vector3(1, 0, 0), false, foe)
	_check(hud._dmg_dirs.size() == 1, "DAMAGE DIRECTION was OFF: the mark all the same")
	hud.confirm_kill(Vector3.ZERO)
	_check(hud.hit_kind() == "kill", "and the kill's marker")
	hud.free()
	me.free()
	foe.free()
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)


## The enemy outline: every surface of an outlined fighter writes the stencil, only the skin and
## outfit carry the hull, which reads it (drawn outside the silhouette only); off clears both; the
## hull is the fixed red at OUTLINE_PX; the arena outlines the other side and never the player's,
## whatever an old file said.
func _test_outline() -> void:
	var code := CharacterModel.OUTLINE_SHADER
	_check(code.contains("stencil_mode read, compare_not_equal, %d" % CharacterModel.OUTLINE_STENCIL) and code.contains("cull_front")
		and code.contains("unshaded") and code.contains("depth_draw_never") and not code.contains("depth_test_disabled"),
		"the hull: unshaded, front faces culled, outside the stencil only, depth-tested (never through walls)")
	var mat := CharacterModel.outline_material()
	_check(mat.get_shader_parameter("color") == CharacterModel.OUTLINE_COLOR
		and is_equal_approx(float(mat.get_shader_parameter("width_px")), CharacterModel.OUTLINE_PX), "the hull is the fixed red, OUTLINE_PX wide")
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
			hull_ok = hull_ok and (bm.next_pass == mat) == want
			hulls += 1 if bm.next_pass != null else 0
	_check(all_stencil, "every surface (eyes and hair too) writes the stencil")
	_check(hull_ok and hulls >= 8, "the hull on the skin and outfit only (%d surfaces)" % hulls)
	m.set_outline(false)
	var left := false
	for n: String in m.meshes:
		var mi: MeshInstance3D = m.meshes[n]
		for i in mi.mesh.get_surface_count():
			var bm := mi.get_surface_override_material(i) as BaseMaterial3D
			left = left or (bm != null and (bm.next_pass != null or bm.stencil_mode != BaseMaterial3D.STENCIL_MODE_DISABLED))
	_check(not left, "set_outline(false) clears the hull and the stencil")
	m.free()
	# The arena: an old file's ENEMY OUTLINE OFF changes nothing.
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	Game._apply_saved_settings(JSON.parse_string(JSON.stringify(OLD_PICKS)))
	var duel: Node = load("res://scripts/arena.gd").new()
	var me := Player.new()
	var foe := Fighter.new()
	for f: Fighter in [me, foe]:
		f.model = CharacterModel.new()
		duel.fighters.append(f)
	duel.player = me
	duel.apply_outlines()
	_check(foe.model.outlined and not me.model.outlined, "1 vs 1: the other fighter outlined, the player not")
	var team := TeamArena.new()
	var mate := Fighter.new()
	var rival := Fighter.new()
	me.team = 0
	mate.team = 0
	rival.team = 1
	for f: Fighter in [me, mate, rival]:
		if f.model == null:
			f.model = CharacterModel.new()
		team.fighters.append(f)
	team.player = me
	team.apply_outlines()
	_check(rival.model.outlined and not mate.model.outlined and not me.model.outlined, "teams: the other team outlined, never a teammate")
	for f: Fighter in [me, foe, mate, rival]:
		f.model.free()
		f.free()
	duel.free()
	team.free()
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)


## The page: no HIT FEEDBACK (IN-MATCH: HUD, CONTROLS, INFORMATION, SENSITIVITY, VIBRATION);
## INFORMATION opens with HITS > Damage numbers, an OFF / ON row with its picture that switches the
## numbers at once; no removed setting is on a page or in the panel's tables.
func _test_page() -> void:
	_check(not ("HIT FEEDBACK" in SettingsPanel.TABS) and SettingsPanel.TABS.size() == SettingsPanel.TAB_KEYS.size(),
		"no HIT FEEDBACK page; a key list for every page")
	var info := SettingsPanel.TABS.find("INFORMATION")
	_check(info == 8 and String(SettingsPanel.TAB_KEYS[info][0]) == "damage_numbers" and info in SettingsPanel.PREVIEW_TABS
		and info in SettingsPanel.MENU[0][1], "IN-MATCH > INFORMATION: a page with pictures, DAMAGE NUMBERS its first row")
	var shown := []
	for keys: Array in SettingsPanel.TAB_KEYS:
		shown.append_array(keys)
	var listed := Game.REMOVED_V12.filter(func(k: String) -> bool: return k in shown or k in SettingsPanel.NOT_SHOWN or k in SettingsPanel.SCENE_KEYS or SettingsPanel.INFO_PIC.has(k))
	_check(listed.is_empty(), "no removed hit setting on a page or in the panel's tables (%s)" % [listed])
	var saved_at := Game.autotest
	Game.autotest = "unit"          # (nothing is saved)
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
	var panel := SettingsPanel.new()
	t.add_child(panel)
	panel._show_tab(info)
	_check(panel._prows.has("damage_numbers"), "a row for DAMAGE NUMBERS")
	panel._select("damage_numbers")
	var p := panel.preview_info()
	_check(String(p.get("pic", "")) == "info_hit.png" and String(p.get("value", "")) == "ON", "its picture is a hit with its number; ON")
	var tog := panel.find_child("Toggle_damage_numbers", true, false)
	if tog:
		(tog.get_child(0) as Button).pressed.emit()
	_check(tog != null and Game.settings.damage_numbers == false and String(panel.preview_info().get("value", "")) == "OFF",
		"OFF switches the numbers off at once, and the picture's line says so")
	var hud := _hud()
	hud._on_hit_landed(null, 30.0, false, Vector3.ZERO, false)
	_check(hud._dmg_numbers.is_empty() and hud.hit_kind() == "body", "numbers off: no number, the marker all the same")
	if tog:
		(tog.get_child(1) as Button).pressed.emit()
	_check(Game.settings.damage_numbers == true, "ON brings them back")
	var gone := Game.REMOVED_V12.all(func(k: String) -> bool:
		return ["Toggle_", "Colors_", "Choice_"].all(func(pre: String) -> bool: return panel.find_child(pre + k, true, false) == null))
	_check(gone and panel.find_child("OutlineView", true, false) == null, "no control of a removed setting on the page")
	hud.free()
	panel.queue_free()
	Game.autotest = saved_at
	Game.settings = Game.DEFAULT_SETTINGS.duplicate(true)
