extends SceneTree
## The smallui lane's golden of the custom HUD editor for the Unity port (Scripts/UI/Screens/HudEditor/HudEditor.cs,
## Scripts/UI/Screens/Pause/PauseMenu.HudEditor.cs): Godot 4.7.2 headless runs the game's own scripts/hud_editor.gd and
## scripts/hud_editor_overlay.gd (this worktree's copy, at the pin), with the game's HUD in them, and writes what they do
## into hud_editor.json in the folder given after "--":
##   constants    NUDGE_PX; hud_layout.gd's SIZE_MIN, SIZE_MAX, OPACITY_MIN, MIN_TOUCH, ORDER and NET ("ids": ORDER
##                then NET, as _widget_at looks at them)
##   tree         the editor's panel as _build_panel builds it (classes, the names the code gave, stored properties)
##   screens      for each canvas size (16:9, 20:9, 4:3): HudLayout.inset, the panel's place and size once laid out,
##                hud.editor_panel, the first selection and the sliders; each widget's centre, hit rect and what
##                _widget_at picks there; and _widget_at on a grid of points (every 16 px from 8), each row a string of
##                one letter per point: the letter of the widget's index in "ids", "." for none
##   place_panel  _place_panel on the default layout and with CHANGE GUN, the minimap or the weapon panel moved (the
##                three widgets as the editor holds them, the panel's size then, its place after)
##   select       _select(id) of every widget: the selection line, the sliders' values
##   steps        one session on a 1280 x 720 canvas: each step's action and input (touches are Godot's
##                InputEventScreenTouch / InputEventScreenDrag given to the editor's _input, as tests/shots_hud.gd's
##                go through the window), then whether _input marked it handled, the selection, its line, the sliders
##                (their values and numbers), _drag_index, _dirty, _back_armed, the panel's rect, the selected widget, and
##                the saved layout (Game.hud_layout) where SAVE ran; the whole layout at the end
##   overlay      hud_editor_overlay.gd: its name, BACK without and with unsaved changes (the line, closed emitted,
##                queued for deletion)
##   grid_draw, arrow_draw   the backdrop grid's and the arrows' draw lambdas (cut from hud_editor.gd) on a recorder, as
##                Scripts/UI/Canvas/RecordingCanvas.cs records a call
## Run it in a worktree whose Godot project was imported once, with the lane's own user folder (the game's autoloads
## read their files and SAVE writes the layout there; it refuses to start without XDG_DATA_HOME):
##   XDG_DATA_HOME=<scratch>/smallui/xdg godot --headless --path <worktree>/LoneWolfArena --import   (once)
##   XDG_DATA_HOME=<scratch>/smallui/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/UI/make_hud_editor.gd -- <worktree>/LoneWolfArena/Unity/Goldens/UI <pin>
## then restore any tracked .import file the run touched (git status). The output folder and the pin are arguments, so
## no machine path is ever written into a golden. Exit code 0 = written. The game's scripts name the autoloads, which a
## "-s" script cannot see when it is compiled: so this script names no game class; it loads the scripts once the
## autoloads are in the tree. Godot sources (make it again when the pin moves past a change to any of them):
## scripts/hud_editor.gd, scripts/hud_editor_overlay.gd, scripts/hud_layout.gd, scripts/hud.gd, scripts/hud_net.gd,
## scripts/ui.gd, autoload/game.gd, assets/fonts/.

const SRC_ED := "res://scripts/hud_editor.gd"
const SRC_OV := "res://scripts/hud_editor_overlay.gd"
const SRC_HL := "res://scripts/hud_layout.gd"
const SRC_UI := "res://scripts/ui.gd"
const KINDS := ["bold", "semi", "title", "number", "heavy", "italic", "number_italic"]
const SKIP_PROPS := ["script", "layout_mode", "anchors_preset", "size", "position", "global_position",
	"resource_local_to_scene", "resource_name", "resource_path", "resource_scene_unique_id", "load_path"]
## Canvas sizes: a 16:9 screen, a 20:9 phone, a 4:3 tablet (the canvas is 720 high at least, 1280 wide at least).
const SCREENS := [Vector2(1280, 720), Vector2(1600, 720), Vector2(1280, 960)]
const GRID := 16.0
const LETTERS := "abcdefghijklmnopqrstuvwxyz"

var _fails := 0
var _started := false
var _kinds := {}            # UI.font(kind) -> the first kind of KINDS that gives it (tree dumps)
var HL = null
var _game: Node = null
var _screen: Control = null


## Stands in for the Control a draw lambda draws on: each call a dictionary of Godot's parameter names, as
## Scripts/UI/Canvas/RecordingCanvas.cs records it.
class Calls2D extends RefCounted:
	var size := Vector2.ZERO
	var calls: Array = []

	func draw_line(from: Vector2, to: Vector2, color: Color, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_line", "from": from, "to": to, "color": color, "width": width, "antialiased": antialiased})

	func draw_polyline(points: PackedVector2Array, color: Color, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_polyline", "points": points, "color": color, "width": width, "antialiased": antialiased})


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so nothing of the game
		# reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_hud_editor: %s; run it with XDG_DATA_HOME=<scratch>/smallui/xdg" % why)
		quit(2)


func _process(_delta: float) -> bool:
	if not _started:
		_started = true
		_run()
	return false


## Why this run's user folder is not one of its own ("" when it is): the game's autoloads read and write their files,
## so it never runs in the machine's shared default folder (Tools/AGENTS.txt, THE MACHINE).
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set, or not an absolute path (Godot would then use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not DirAccess.dir_exists_absolute(args[0]) or args[1].length() < 7:
		printerr("make_hud_editor: usage: godot --headless --path <worktree>/LoneWolfArena -s <this file> -- <output folder> <pin>")
		quit(2)
		return
	var out: String = args[0].trim_suffix("/")
	var pin: String = args[1]
	_game = root.get_node_or_null("Game")
	HL = load(SRC_HL)
	var ed_script = load(SRC_ED)
	var ov_script = load(SRC_OV)
	var ui = load(SRC_UI)
	if _game == null or root.get_node_or_null("Audio") == null or HL == null or ed_script == null or ov_script == null \
			or ui == null:
		_fail("the game's autoloads or scripts did not load")
		quit(1)
		return
	for k: String in KINDS:
		var f: Font = ui.font(k)
		if not _kinds.has(f):
			_kinds[f] = k
	var ids: Array = Array(HL.ORDER) + Array(HL.NET)
	if ids.size() > LETTERS.length():
		_fail("more widgets than letters (%d)" % ids.size())
		quit(1)
		return
	_game.set("hud_layout", {})              # no saved layout: HudLayout.current() is the defaults
	_screen = Control.new()
	_screen.name = "Screen"
	root.add_child(_screen)
	var body := {
		"pin": pin, "made_by": "LoneWolfArena/Unity/Goldens/UI/make_hud_editor.gd", "godot": Engine.get_version_info().string,
		"what": "the custom HUD editor (hud_editor.gd, hud_editor_overlay.gd) as the Godot game runs it",
		"sources": ["scripts/hud_editor.gd", "scripts/hud_editor_overlay.gd", "scripts/hud_layout.gd", "scripts/hud.gd",
			"scripts/hud_net.gd", "scripts/ui.gd", "autoload/game.gd", "assets/fonts/"],
		"ids": ids,
		"constants": {"NUDGE_PX": ed_script.NUDGE_PX, "SIZE_MIN": HL.SIZE_MIN, "SIZE_MAX": HL.SIZE_MAX,
			"OPACITY_MIN": HL.OPACITY_MIN, "MIN_TOUCH": HL.MIN_TOUCH, "ORDER": HL.ORDER, "NET": HL.NET},
	}
	var screens := []
	for s: Vector2 in SCREENS:
		screens.append(await _screen_case(ed_script, s, ids))
	body["screens"] = screens
	var ed = await _open(ed_script, Vector2(1280, 720))
	body["tree"] = _node(ed.get("_panel"))
	body["place_panel"] = await _place_cases(ed)
	body["select"] = _select_cases(ed, ids)
	await _close(ed)
	body["steps"] = await _steps(ed_script)
	_game.set("hud_layout", {})
	body["overlay"] = await _overlay(ov_script)
	body["grid_draw"] = _grid_draw()
	body["arrow_draw"] = _arrow_draw()
	if _fails > 0:
		printerr("make_hud_editor: %d failure(s); nothing written" % _fails)
		quit(1)
		return
	var text := _json(_value(body)) + "\n"
	if JSON.parse_string(text) == null:
		printerr("make_hud_editor: not valid JSON; nothing written")
		quit(1)
		return
	var f := FileAccess.open(out.path_join("hud_editor.json"), FileAccess.WRITE)
	if f == null:
		printerr("make_hud_editor: cannot write hud_editor.json")
		quit(1)
		return
	f.store_string(text)
	f.close()
	print("make_hud_editor: wrote hud_editor.json (pin %s)" % pin)
	quit(0)


func _fail(why: String) -> void:
	_fails += 1
	printerr("make_hud_editor: " + why)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


## A fresh editor on an `s` canvas (the window and the editor's parent that size), laid out and placed.
func _open(ed_script, s: Vector2):
	root.size = Vector2i(int(s.x), int(s.y))
	_screen.position = Vector2.ZERO
	_screen.size = s
	var ed = ed_script.new()
	_screen.add_child(ed)
	await _frames(4)
	if ed.size != s:
		_fail("the editor is %s on a %s canvas" % [ed.size, s])
	return ed


func _close(ed) -> void:
	ed.queue_free()
	await _frames(2)


func _state(ed) -> Dictionary:
	var panel: Control = ed.get("_panel")
	var hud = ed.get("hud")
	return {"selected": String(hud.selected_id), "text": String((ed.get("_sel_label") as Label).text),
		"size_value": (ed.get("_size_slider") as Range).value, "alpha_value": (ed.get("_alpha_slider") as Range).value,
		"size_text": _slider_text(ed.get("_size_slider")), "alpha_text": _slider_text(ed.get("_alpha_slider")),
		"drag_index": ed.get("_drag_index"), "dirty": ed.get("_dirty"), "back_armed": ed.get("_back_armed"),
		"panel_rect": Rect2(panel.position, panel.size), "editor_panel": hud.editor_panel,
		"body_visible": (ed.get("_body") as Control).visible, "hide_text": String((ed.get("_hide_btn") as Button).text)}


## UI.slider's number beside the slider (the row's second child).
func _slider_text(s: Range) -> String:
	return String((s.get_parent().get_child(1) as Label).text)


func _screen_case(ed_script, s: Vector2, ids: Array) -> Dictionary:
	var ed = await _open(ed_script, s)
	var vs: Vector2 = ed.size
	var d := _state(ed)
	d["canvas"] = s
	d["inset"] = HL.inset
	var rows := PackedStringArray()
	var y := GRID * 0.5
	while y < vs.y:
		var row := ""
		var x := GRID * 0.5
		while x < vs.x:
			var id := String(ed.call("_widget_at", Vector2(x, y), vs))
			row += "." if id == "" else LETTERS[ids.find(id)]
			x += GRID
		rows.append(row)
		y += GRID
	d["widget_at"] = {"step": GRID, "first": GRID * 0.5, "rows": rows}
	var layout: Dictionary = ed.get("layout")
	var places := {}
	for id: String in ids:
		var c: Vector2 = HL.center(layout[id], vs)
		places[id] = {"widget": layout[id].duplicate(), "center": c, "hit_rect": HL.hit_rect(id, layout[id], vs),
			"picked": String(ed.call("_widget_at", c, vs))}
	d["places"] = places
	await _close(ed)
	return d


## _place_panel on changed layouts: the default; CHANGE GUN up in the gap, left of the weapon panel, low; the minimap
## right of the middle; the weapon panel left of the middle (the panel clamped at the minimap's end); both moved.
func _place_cases(ed) -> Array:
	var out := []
	var vs: Vector2 = ed.size
	var layout: Dictionary = ed.get("layout")
	var cases := [
		["default", {}],
		["CHANGE GUN up in the gap, right of the middle", {"repick": Vector2(vs.x * 0.62, 40.0)}],
		["CHANGE GUN up, left of the weapon panel", {"repick": Vector2(vs.x * 0.80, 60.0)}],
		["CHANGE GUN low", {"repick": Vector2(vs.x * 0.80, 400.0)}],
		["the minimap right of the middle", {"minimap": Vector2(vs.x * 0.70, 120.0)}],
		["the weapon panel left of the middle", {"weapons": Vector2(vs.x * 0.30, 80.0)}],
		["both moved", {"minimap": Vector2(vs.x * 0.45, 100.0), "weapons": Vector2(vs.x * 0.55, 90.0)}],
	]
	for c: Array in cases:
		var fresh: Dictionary = HL.resolve({})
		for id: String in c[1]:
			HL.place(fresh[id], c[1][id], vs)
		layout.clear()
		layout.merge(fresh)
		var panel: Control = ed.get("_panel")
		var size_then := panel.size
		ed.call("_place_panel")
		var at := panel.position
		await _frames(2)
		if panel.position != at or panel.size != size_then:
			_fail("the panel moved after _place_panel (%s)" % c[0])
		var widgets := {}
		for id: String in ["minimap", "weapons", "repick"]:
			widgets[id] = layout[id].duplicate()
		out.append({"case": c[0], "vs": vs, "widgets": widgets, "panel_size": size_then, "position": at})
	layout.clear()
	layout.merge(HL.resolve({}))
	ed.call("_place_panel")
	await _frames(2)
	return out


func _select_cases(ed, ids: Array) -> Dictionary:
	var out := {}
	for id: String in ids:
		ed.call("_select", id)
		out[id] = {"text": String((ed.get("_sel_label") as Label).text), "size_value": (ed.get("_size_slider") as Range).value,
			"alpha_value": (ed.get("_alpha_slider") as Range).value}
	ed.call("_select", "no such widget")
	out["(not a widget)"] = {"selected": String(ed.get("hud").selected_id)}
	return out


func _touch(ed, index: int, pos: Vector2, pressed: bool) -> bool:
	var e := InputEventScreenTouch.new()
	e.index = index
	e.position = pos
	e.pressed = pressed
	return _input_to(ed, e)


func _drag(ed, index: int, pos: Vector2, rel: Vector2) -> bool:
	var e := InputEventScreenDrag.new()
	e.index = index
	e.position = pos
	e.relative = rel
	return _input_to(ed, e)


## The event given to the editor's _input (as the window gives it, before the GUI): true when _input marked it handled.
## (An empty action pushed through the window first clears the window's "handled": nothing takes it.)
func _input_to(ed, e: InputEvent) -> bool:
	root.push_input(InputEventAction.new())
	if root.is_input_handled():
		_fail("the window's handled flag stayed set")
	ed._input(e)
	return root.is_input_handled()


## A point inside `r` (on a 4 px grid) where _widget_at picks `id`, off the panel.
func _spot_of(ed, id: String, r: Rect2, vs: Vector2) -> Vector2:
	var y := r.position.y + 2.0
	while y < r.end.y:
		var x := r.position.x + 2.0
		while x < r.end.x:
			var p := Vector2(x, y)
			if String(ed.call("_widget_at", p, vs)) == id and not (ed.get("_panel") as Control).get_global_rect().has_point(p):
				return p
			x += 4.0
		y += 4.0
	_fail("no spot of " + id)
	return Vector2.ZERO


## A point where _widget_at finds nothing, off the panel (the first of a scan from the middle of the canvas down).
func _empty_spot(ed, vs: Vector2) -> Vector2:
	var y := vs.y * 0.5
	while y < vs.y:
		var x := vs.x * 0.5
		while x < vs.x:
			var p := Vector2(x, y)
			if String(ed.call("_widget_at", p, vs)) == "" and not (ed.get("_panel") as Control).get_global_rect().has_point(p):
				return p
			x += 10.0
		y += 10.0
	_fail("no empty spot")
	return Vector2.ZERO


func _step(ed, what: Dictionary, handled = null) -> Dictionary:
	var d := what.duplicate()
	d["after"] = _state(ed)
	var sel := String(ed.get("hud").selected_id)
	var layout: Dictionary = ed.get("layout")
	if sel != "" and layout.has(sel):
		d["after"]["widget"] = layout[sel].duplicate()
	if handled != null:
		d["handled"] = handled
	return d


func _steps(ed_script) -> Array:
	var ed = await _open(ed_script, Vector2(1280, 720))
	var vs: Vector2 = ed.size
	var layout: Dictionary = ed.get("layout")
	var size_slider: Range = ed.get("_size_slider")
	var alpha_slider: Range = ed.get("_alpha_slider")
	var steps := []
	steps.append(_step(ed, {"do": "open"}))
	size_slider.value = 150
	steps.append(_step(ed, {"do": "size", "value": 150}))
	alpha_slider.value = 40
	steps.append(_step(ed, {"do": "alpha", "value": 40}))
	for d: Vector2 in [Vector2.LEFT, Vector2.LEFT, Vector2.LEFT, Vector2.UP, Vector2.UP, Vector2.RIGHT, Vector2.DOWN]:
		ed.call("_nudge", d)
		steps.append(_step(ed, {"do": "nudge", "dir": d}))
	# tests/shots_hud.gd: JUMP dragged by finger 3, six moves of (-14, -10), then let go
	var c: Vector2 = HL.center(layout.jump, vs)
	var h := _touch(ed, 3, c, true)
	steps.append(_step(ed, {"do": "touch", "index": 3, "pressed": true, "pos": c}, h))
	for i in 6:
		var p := c + Vector2(-14.0 * (i + 1), -10.0 * (i + 1))
		h = _drag(ed, 3, p, Vector2(-14, -10))
		steps.append(_step(ed, {"do": "drag", "index": 3, "pos": p}, h))
	h = _drag(ed, 1, c, Vector2.ZERO)
	steps.append(_step(ed, {"do": "drag", "index": 1, "pos": c}, h))
	h = _touch(ed, 3, c + Vector2(-84, -60), false)
	steps.append(_step(ed, {"do": "touch", "index": 3, "pressed": false, "pos": c + Vector2(-84, -60)}, h))
	h = _drag(ed, 3, c, Vector2.ZERO)
	steps.append(_step(ed, {"do": "drag", "index": 3, "pos": c}, h))
	# the gear on the weapon panel's corner (finger 4)
	var gear: Vector2 = HL.center(layout.settings, vs)
	h = _touch(ed, 4, gear, true)
	steps.append(_step(ed, {"do": "touch", "index": 4, "pressed": true, "pos": gear}, h))
	h = _touch(ed, 4, gear, false)
	steps.append(_step(ed, {"do": "touch", "index": 4, "pressed": false, "pos": gear}, h))
	# a press on the panel, then one on nothing: the selection stays, neither is handled
	var on_panel := (ed.get("_panel") as Control).get_global_rect().get_center()
	h = _touch(ed, 0, on_panel, true)
	steps.append(_step(ed, {"do": "touch", "index": 0, "pressed": true, "pos": on_panel}, h))
	h = _touch(ed, 0, on_panel, false)
	steps.append(_step(ed, {"do": "touch", "index": 0, "pressed": false, "pos": on_panel}, h))
	var nothing := _empty_spot(ed, vs)
	h = _touch(ed, 0, nothing, true)
	steps.append(_step(ed, {"do": "touch", "index": 0, "pressed": true, "pos": nothing}, h))
	h = _touch(ed, 0, nothing, false)
	steps.append(_step(ed, {"do": "touch", "index": 0, "pressed": false, "pos": nothing}, h))
	# the weapon panel and the minimap, picked by their rect, dragged by the mouse's finger 0
	for id: String in ["weapons", "minimap"]:
		var at := _spot_of(ed, id, HL.hit_rect(id, layout[id], vs).grow(6), vs)
		h = _touch(ed, 0, at, true)
		steps.append(_step(ed, {"do": "touch", "index": 0, "pressed": true, "pos": at}, h))
		var to := at + Vector2(-37.5, 21.25)
		h = _drag(ed, 0, to, Vector2(-37.5, 21.25))
		steps.append(_step(ed, {"do": "drag", "index": 0, "pos": to}, h))
		h = _touch(ed, 0, to, false)
		steps.append(_step(ed, {"do": "touch", "index": 0, "pressed": false, "pos": to}, h))
	for v: float in [50.0, 200.0, 123.0, 123.4]:
		size_slider.value = v
		steps.append(_step(ed, {"do": "size", "value": v}))
	for v: float in [10.0, 100.0, 57.0, 9.0]:
		alpha_slider.value = v
		steps.append(_step(ed, {"do": "alpha", "value": v}))
	ed.call("_select", "minimap")
	steps.append(_step(ed, {"do": "select", "id": "minimap"}))
	size_slider.value = 200
	steps.append(_step(ed, {"do": "size", "value": 200}))
	ed.call("_on_back")
	steps.append(_step(ed, {"do": "back"}))
	ed.call("_nudge", Vector2.DOWN)
	steps.append(_step(ed, {"do": "nudge", "dir": Vector2.DOWN}))
	ed.call("_on_back")
	steps.append(_step(ed, {"do": "back"}))
	ed.call("_on_save")
	var s := _step(ed, {"do": "save"})
	s["saved"] = _game.get("hud_layout")
	steps.append(s)
	ed.call("_on_reset")
	steps.append(_step(ed, {"do": "reset"}))
	ed.call("_on_back")
	steps.append(_step(ed, {"do": "back"}))
	# HIDE folds the sliders and the arrows away; QUICK CHAT, under the panel, can then be picked up
	layout = ed.get("layout")                # (RESET gave the editor a new dictionary)
	var qc: Vector2 = HL.center(layout.quickchat, vs)
	for what: String in ["hide", "show"]:
		(ed.get("_hide_btn") as Button).pressed.emit()
		await _frames(4)
		steps.append(_step(ed, {"do": what}))
		h = _touch(ed, 2, qc, true)
		steps.append(_step(ed, {"do": "touch", "index": 2, "pressed": true, "pos": qc}, h))
		h = _touch(ed, 2, qc, false)
		steps.append(_step(ed, {"do": "touch", "index": 2, "pressed": false, "pos": qc}, h))
	var all := {}
	layout = ed.get("layout")
	for id: String in layout:
		all[id] = layout[id].duplicate()
	steps.append({"do": "end", "layout": all})
	await _close(ed)
	return steps


func _overlay(ov_script) -> Dictionary:
	var out := {}
	for dirty: bool in [false, true]:
		root.size = Vector2i(1280, 720)
		_screen.size = Vector2(1280, 720)
		var menu := Control.new()
		menu.name = "PauseMenu"
		_screen.add_child(menu)
		menu.size = Vector2(1280, 720)
		var ov = ov_script.new()
		var closed := [0]
		ov.connect("closed", func() -> void: closed[0] += 1)
		menu.add_child(ov)
		await _frames(4)
		var d := {"name": String(ov.name), "process_always": ov.process_mode == Node.PROCESS_MODE_ALWAYS,
			"size": ov.size, "first_text": String((ov.get("_sel_label") as Label).text)}
		if dirty:
			ov.call("_nudge", Vector2.LEFT)
		var backs := []
		while closed[0] == 0 and backs.size() < 3:
			ov.call("_on_back")
			backs.append({"text": String((ov.get("_sel_label") as Label).text), "closed": closed[0],
				"queued": ov.is_queued_for_deletion(), "back_armed": ov.get("_back_armed")})
		d["backs"] = backs
		out["dirty" if dirty else "clean"] = d
		menu.queue_free()
		await _frames(2)
	return out


# ---------------------------------------------------------------- the draw lambdas (the game's own source)

## The body of the draw lambda that starts with the line `start` in hud_editor.gd and is followed by the line `after`
## (its connect's closing parenthesis taken off), moved `dedent` tabs to the left, under the function header `header`.
func _lambda(start: String, after: String, dedent: int, header: String) -> String:
	var src := FileAccess.get_file_as_string(SRC_ED)
	var a := src.find(start)
	var b := src.find(after, a + 1) if a >= 0 else -1
	if a < 0 or b < 0:
		_fail("hud_editor.gd has no draw lambda \"%s\" ... \"%s\" (update make_hud_editor.gd)" % [start.strip_edges(), after.strip_edges()])
		return ""
	var body := src.substr(a + start.length(), b - a - start.length()).strip_edges(false, true)
	if not body.ends_with(")"):
		_fail("hud_editor.gd: the draw lambda \"%s\" does not end its connect (update make_hud_editor.gd)" % start.strip_edges())
		return ""
	body = body.substr(0, body.length() - 1)
	var lines := PackedStringArray()
	for l: String in body.split("\n"):
		lines.append(l.substr(dedent) if l.begins_with("\t".repeat(dedent)) else l)
	return header + "\n" + "\n".join(lines) + "\n"


func _swap(src: String, what: String, with: String) -> String:
	if not src.contains(what):
		_fail("the source changed: \"%s\" is gone (update make_hud_editor.gd)" % what)
	return src.replace(what, with)


## One script with the grid's and an arrow's draw lambdas as methods drawing on the recorder they are given.
func _drawing():
	var parts := PackedStringArray(["extends RefCounted", ""])
	parts.append(_swap(_lambda("\tgrid.draw.connect(func() -> void:\n", "\n\tadd_child(grid)", 1, "func grid_draw(grid) -> void:"),
		"var s := grid.size", "var s: Vector2 = grid.size"))
	parts.append(_swap(_lambda("\tglyph.draw.connect(func() -> void:\n", "\n\tb.add_child(glyph)", 1,
		"func arrow_draw(glyph, dir: Vector2) -> void:"), "var c := glyph.size * 0.5", "var c: Vector2 = glyph.size * 0.5"))
	var s := GDScript.new()
	s.source_code = "\n".join(parts)
	if _fails > 0 or s.reload() != OK:
		_fail("the cut draw lambdas do not compile:\n" + s.source_code)
		return null
	return s.new()


func _grid_draw() -> Array:
	var drawing = _drawing()
	if drawing == null:
		return []
	var out := []
	for size: Vector2 in [Vector2(1280, 720), Vector2(1600, 720), Vector2(1280, 960), Vector2(1000.5, 563.25)]:
		var rec := Calls2D.new()
		rec.size = size
		drawing.grid_draw(rec)
		out.append({"size": size, "calls": rec.calls})
	return out


func _arrow_draw() -> Array:
	var drawing = _drawing()
	if drawing == null:
		return []
	var out := []
	for size: Vector2 in [Vector2(62, 56), Vector2(70.5, 56)]:
		for d: Vector2 in [Vector2.LEFT, Vector2.UP, Vector2.DOWN, Vector2.RIGHT]:
			var rec := Calls2D.new()
			rec.size = size
			drawing.arrow_draw(rec, d)
			out.append({"size": size, "dir": d, "calls": rec.calls})
	return out


# ---------------------------------------------------------------- values as JSON (as make_smallui.gd writes them)

func _value(v: Variant, hint: Dictionary = {}) -> Variant:
	match typeof(v):
		TYPE_NIL, TYPE_BOOL, TYPE_FLOAT, TYPE_STRING:
			return v
		TYPE_INT:
			if int(hint.get("hint", 0)) == PROPERTY_HINT_ENUM:
				return _enum_name(v, String(hint.get("hint_string", "")))
			return v
		TYPE_STRING_NAME, TYPE_NODE_PATH:
			return String(v)
		TYPE_COLOR:
			var c: Color = v
			return [c.r, c.g, c.b, c.a]
		TYPE_VECTOR2, TYPE_VECTOR2I:
			return [v.x, v.y]
		TYPE_RECT2, TYPE_RECT2I:
			return [v.position.x, v.position.y, v.size.x, v.size.y]
		TYPE_TRANSFORM2D:
			var t: Transform2D = v
			return [t.x.x, t.x.y, t.y.x, t.y.y, t.origin.x, t.origin.y]
		TYPE_ARRAY, TYPE_PACKED_VECTOR2_ARRAY, TYPE_PACKED_COLOR_ARRAY, TYPE_PACKED_FLOAT32_ARRAY, \
				TYPE_PACKED_FLOAT64_ARRAY, TYPE_PACKED_INT32_ARRAY, TYPE_PACKED_INT64_ARRAY, TYPE_PACKED_STRING_ARRAY:
			var out := []
			for e: Variant in v:
				out.append(_value(e))
			return out
		TYPE_DICTIONARY:
			var d := {}
			for k: Variant in v:
				d[str(k)] = _value(v[k])
			return d
		TYPE_OBJECT:
			return _object(v)
	return var_to_str(v)


func _enum_name(i: int, hint_string: String) -> Variant:
	var entries := hint_string.split(",")
	for n in entries.size():
		var e := entries[n]
		var at := e.rfind(":")
		var val := int(e.substr(at + 1)) if at >= 0 else n
		if val == i:
			return e.substr(0, at) if at >= 0 else e
	return i


func _object(o: Object) -> Variant:
	if o == null:
		return null
	if o is Font:
		return _font_desc(o as Font)
	if o is Image:
		var img := o as Image
		return {"class": "Image", "size": [img.get_width(), img.get_height()]}
	if o is Resource:
		return _resource(o as Resource)
	if o is Node:
		return {"node": (o as Node).get_class()}
	return {"class": o.get_class()}


## Every stored property of `o` that differs from its class's default.
func _props(o: Object) -> Dictionary:
	var cls := o.get_class()
	var props := {}
	for p: Dictionary in o.get_property_list():
		var pname: String = p.name
		if not (int(p.usage) & PROPERTY_USAGE_STORAGE) or int(p.usage) & PROPERTY_USAGE_SCRIPT_VARIABLE:
			continue
		if pname in SKIP_PROPS or pname.begins_with("metadata/"):
			continue
		var v: Variant = o.get(pname)
		if v == null:
			continue
		var def: Variant = ClassDB.class_get_property_default_value(cls, pname)
		if def != null and typeof(def) == typeof(v) and def == v:
			continue
		props[pname] = _value(v, p)
	return props


func _resource(r: Resource) -> Dictionary:
	var d := _props(r)
	d["class"] = r.get_class()
	if r.resource_path != "" and not r.resource_path.contains("::"):
		d["path"] = r.resource_path.trim_prefix("res://")
	if r is Texture2D:
		d["texture_size"] = [(r as Texture2D).get_width(), (r as Texture2D).get_height()]
	return d


func _font_file(f: Font) -> Dictionary:
	if f is FontVariation:
		var fv := f as FontVariation
		var t := fv.variation_transform
		return {"base": _font_file(fv.base_font), "variation_embolden": fv.variation_embolden,
			"variation_transform": [t.x.x, t.x.y, t.y.x, t.y.y, t.origin.x, t.origin.y]}
	if f == ThemeDB.fallback_font:
		return {"file": "(the engine's fallback font)"}
	return {"file": f.resource_path.get_file()}


func _font_desc(f: Font) -> Dictionary:
	if _kinds.has(f):
		return {"kind": _kinds[f]}
	return _font_file(f)


## A node as Godot built it: its class, the name the code gave it (not the engine's "@..." names),
## every stored property that differs from the class default (theme overrides included), its
## metadata (not hero_button's start time) and its children.
func _node(n: Node) -> Dictionary:
	var d := {"class": n.get_class()}
	var nm := String(n.name)
	if nm != "" and not nm.begins_with("@"):
		d["name"] = nm
	var props := _props(n)
	if not props.is_empty():
		d["props"] = props
	var meta := {}
	for m: StringName in n.get_meta_list():
		if m != &"t0":
			meta[String(m)] = _value(n.get_meta(m))
	if not meta.is_empty():
		d["meta"] = meta
	var kids := []
	for c in n.get_children():
		kids.append(_node(c))
	if not kids.is_empty():
		d["children"] = kids
	return d


## One key per line (sorted), short arrays on one line, numbers eight to a line, floats at full
## precision (17 digits: a C# double reads back the exact value; a Vector2's components are float32,
## so (float) of the number is the value).
func _json(v: Variant, ind := "") -> String:
	if v is Dictionary:
		var keys: Array = (v as Dictionary).keys()
		if keys.is_empty():
			return "{}"
		keys.sort()
		var parts := PackedStringArray()
		for k: Variant in keys:
			parts.append(ind + "\t" + JSON.stringify(str(k)) + ": " + _json(v[k], ind + "\t"))
		return "{\n" + ",\n".join(parts) + "\n" + ind + "}"
	if v is Array:
		var a: Array = v
		if a.is_empty():
			return "[]"
		var flat := JSON.stringify(a, "", true, true)
		if flat.length() <= 110:
			return flat
		var parts := PackedStringArray()
		var numbers := a.all(func(e: Variant) -> bool: return typeof(e) in [TYPE_INT, TYPE_FLOAT, TYPE_BOOL])
		if numbers:
			for i in range(0, a.size(), 8):
				parts.append(ind + "\t" + JSON.stringify(a.slice(i, i + 8), "", true, true).trim_prefix("[").trim_suffix("]"))
		else:
			for e: Variant in a:
				parts.append(ind + "\t" + _json(e, ind + "\t"))
		return "[\n" + ",\n".join(parts) + "\n" + ind + "]"
	return JSON.stringify(v, "", true, true)
