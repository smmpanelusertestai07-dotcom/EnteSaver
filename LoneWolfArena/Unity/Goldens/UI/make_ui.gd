extends SceneTree
## The ui lane's goldens for the Unity port (PLAN 3.5): what the Godot game's own code gives, made by
## Godot 4.7.2 headless from the lane's worktree copy of the game at the pin. It writes, into the
## folder given after "--" (the lane keeps them in LoneWolfArena/Unity/Goldens/UI):
##   ui_kit.json     scripts/ui.gd: the colour and size constants, the font file each kind resolves
##                   to, every kit function's controls as Godot builds them (sizes, colours, texts,
##                   fonts, style boxes, the tap sound and its volume), the hero button's outline and
##                   drawing, the chamfer outlines and the slider grip's pixels; and Godot's default
##                   theme for Button (what a Button with no override of an item draws with)
##   ui_screen.json  Godot's stretch (canvas_items + expand over 1280 x 720) for given window sizes and
##                   ui.gd's safe-area margins (safe_margins, keep_clear_of_cutout, pad_clear_of_cutout)
##                   for given camera cutouts on those screens
##   loading.json    scripts/loading.gd: its timings, tips, topics and layout numbers, the percent text,
##                   the progress steps, frame-by-frame boot and match timelines, the match card's
##                   texts, the logo's place, the boot and match screens' control trees and the
##                   progress line's drawing
##   ui_art.json     assets/ui: every image the game's UI loads (UI.texture, UI.icon_texture,
##                   HudDraw.tex), with its Godot import settings (the [params] of its .import), its
##                   size and the SHA-256 of the file (the Unity copies in Resources/Art/UI are checked
##                   against them, and imported by the same settings); made alone, with "--art"
##   pictures.json   assets: every picture and every model (.glb) of the game with the SHA-256 of the file, and
##                   a model's binary part's (its meshes and pictures, without the header's text); made with
##                   "--art" too
##   intro_sting.json scripts/intro_sting.gd: the studio mark's constants, mark_alpha, the layer and
##                   controls play_over and _ready build over a host, and its timeline frame by frame
##                   on a recorded clock (60 and 30 frames a second, a slow frame), skip at given
##                   times, a tour's hold_at, and the presses and Android back it takes
##   login.json      scripts/login.gd: its constants, the Privacy Notice and the Terms of Use as the
##                   game makes them (privacy_sections, terms_sections) with the values they are made
##                   from, the guest login's tree (_ready: the backdrop, the guest step, the fade) on
##                   two screens, the music it starts, the Terms / Privacy popups' trees (_open_doc) on
##                   two screens and the quit dialog's (_confirm_quit: LobbyDialogs.quit_popup); and the
##                   profile step (_open_profile): its tree on two screens and with the player ID made, the
##                   art each profile picture and name card id gives, what create_profile writes, the RANDOM
##                   die's pixels, _update_id's dots, an empty name's shake, Tween's TRANS_BACK EASE_OUT,
##                   LineEdit's default theme, and WELCOME's labels and timeline (its tweens stepped)
##   keyboard_lift.json scripts/keyboard_lift.gd: the typing bar on top of the phone's keyboard (the
##                   autoload Keyboard): its constants, the autoload's layer and the bar's tree as _ready
##                   builds it, bar_top, action_for, types_text and shown_text for given fields, scenes
##                   of the autoload with fields focused over fake keyboards (its own _on_focus, _process,
##                   submit and OK, step by step) and _draw_text's drawing of given fields
##   settings_panel.json scripts/settings_panel.gd (its first two of three commits: the panel, DISPLAY and VIBRATION;
##                   SENSITIVITY, CONTROLS, SOUND, HUD, INFORMATION and HIT FEEDBACK): its constants (every
##                   page's), the settings it is built over, _fps_note, the graphics row's note and look for AUTO
##                   (measuring, picked) and each level, the panel's tree on each page (and HUD in a match), the
##                   questions RESET and EXTREME open (Confirm), open_doc's page (Sheet), ui.gd's side_tab drawing
##                   (draw_tab_selected), draw_page_bg and radial_glow; the preview rows' pictures and texts for
##                   given values, the preview's drawing (its live preview too) and the HUD tile's, and what the
##                   pages read from HudHits, CharacterModel, HUD, Weapons and Player
## Run (no machine path ends up in the output):
##   XDG_DATA_HOME=<scratch>/ui/xdg godot --headless --path <worktree>/LoneWolfArena --import   (once)
##   XDG_DATA_HOME=<scratch>/ui/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/UI/make_ui.gd -- <worktree>/LoneWolfArena/Unity/Goldens/UI
## then restore any tracked .import file the run touched (git status). Exit code 0 = all written.
## With "--check" after the folder it writes nothing and compares instead: exit code 0 when the
## files there are what this pin gives, 1 (and the differing files named) when they are not, as
## after the pin moved past a change to a source file (regenerate them then).
## With "--art" after the folder it writes ui_art.json and pictures.json and nothing else. They hold only what the
## files under assets are, so they are made with the game as it is now (ART_PIN), while the others stay at PIN.
## The game's scripts name the autoloads (Game, Audio), which a "-s" script cannot see when it is
## compiled (that happens before they are registered): so this script names no game class; it loads
## ui.gd, loading.gd and intro_sting.gd once the autoloads are in the tree and calls them through
## the script objects. Drawing (the hero button, the progress line), the safe margins (which read
## DisplayServer) and the slider grip (its pixels: the Image before it becomes a texture) are recorded
## by running those functions' OWN source, cut from the game's file at run time, with only their
## canvas, DisplayServer, clock and texture calls pointed at recorders (the studio mark's clock too:
## its now, hold_at and _process in a script that extends intro_sting.gd; the settings' preview and HUD
## tile in one that extends settings_panel.gd, the HUD's own drawing they call recorded as calls); the frame loops of
## _process_boot and _process_match are mirrored here around the file's real static functions, and
## the mirrored lines are checked to be still in the file. If the source no longer has the expected
## shape the run stops with an error: update this script when the pin moves.

const PIN := "19eeff1"
## The commit whose assets ui_art.json and pictures.json hold ("--art"; the last change to them is of 23 Dec 2026).
const ART_PIN := "fb63d34"
const SRC_UI := "res://scripts/ui.gd"
const SRC_LOADING := "res://scripts/loading.gd"
const SRC_INTRO := "res://scripts/intro_sting.gd"
const SRC_LOGIN := "res://scripts/login.gd"
const SRC_KB := "res://scripts/keyboard_lift.gd"
const SRC_SETTINGS := "res://scripts/settings_panel.gd"
## The kinds ui.gd font() knows, then kinds it does not (they fall back to "bold"; the IUiFonts
## contract's comment names some of them).
const KINDS := ["bold", "semi", "title", "number", "heavy", "italic", "number_italic"]
const OTHER_KINDS := ["semibold", "regular", "light", "number_light", ""]
const COLOR_NAMES := ["ACCENT", "ACCENT_EDGE", "GOLD", "AMBER", "BLUE", "ORANGE", "INK", "PANEL", "ROW", "LIGHT",
	"TAB_DARK", "PAGE_TOP", "PAGE_BOTTOM", "CHAT_BG", "BUBBLE", "STATUS_ON", "TEXT", "TEXT_DIM", "BAD"]
## Properties a dump leaves out: engine bookkeeping, and what Godot only computes at layout time.
const SKIP_PROPS := ["script", "layout_mode", "anchors_preset", "size", "position", "global_position",
	"resource_local_to_scene", "resource_name", "resource_path", "resource_scene_unique_id", "load_path"]
## Window sizes for the stretch (landscape phones from 16:9 to 20:9, a 4:3 and a 16:10 tablet).
const WINDOWS := [Vector2i(1280, 720), Vector2i(2400, 1080), Vector2i(1600, 720), Vector2i(1920, 1080),
	Vector2i(2340, 1080), Vector2i(2408, 1080), Vector2i(3200, 1440), Vector2i(1560, 720), Vector2i(2560, 1600),
	Vector2i(1024, 768), Vector2i(1280, 800)]
## Camera cutouts: [window w, h, safe area x, y, w, h, window position x, y, what it shows].
const CUTOUTS := [
	[2400, 1080, 0, 0, 2400, 1080, 0, 0, "no cutout"],
	[2400, 1080, 110, 0, 2290, 1080, 0, 0, "a punch hole on the left"],
	[2400, 1080, 0, 0, 2290, 1080, 0, 0, "the phone turned over: the hole on the right"],
	[2400, 1080, 100, 0, 2200, 1080, 0, 0, "both sides"],
	[1600, 720, 80, 0, 1520, 720, 0, 0, "a 1600 x 720 phone"],
	[1280, 720, 60, 0, 1220, 720, 0, 0, "a 16:9 phone"],
	[2408, 1080, 97, 0, 2311, 1080, 0, 0, "a canvas Godot floors to whole pixels (1605)"],
	[3200, 1440, 144, 0, 3056, 1440, 0, 0, "a 3200 x 1440 phone"],
	[2340, 1080, 0, 0, 2210, 1080, 0, 0, "a 2340 x 1080 phone, the hole on the right"],
	[2400, 1080, 600, 0, 1800, 1080, 0, 0, "a cutout wider than 12 % of the width (clamped)"],
	[2400, 1080, 120, 0, 2280, 1080, 40, 0, "a window not at the screen's left edge"],
	[2400, 1080, 0, 90, 2400, 990, 0, 0, "a cutout along the top only (no side margin)"],
	[2400, 1080, 0, 0, 0, 0, 0, 0, "no safe area reported"],
]

# The game's scripts and autoloads, untyped: their functions are called through the objects.
var _ui = null                 # scripts/ui.gd
var _ld = null                 # scripts/loading.gd
var _intro = null              # scripts/intro_sting.gd
var _login = null              # scripts/login.gd
var _ui_rec = null             # ui.gd's own functions with their canvas / DisplayServer calls recorded
var _ld_rec = null             # loading.gd's draw_line_bar recorded, and its screens built without loads
var _intro_rec = null          # intro_sting.gd on a recorded clock (its own now, hold_at and _process)
var _kb = null                 # scripts/keyboard_lift.gd
var _kb_rec = null             # keyboard_lift.gd's _draw_text with its text_box and clock recorded
var _sp = null                 # scripts/settings_panel.gd
var _page_rec = null           # ui.gd's draw_page_bg, draw_tab_selected and draw_hazard on a recorder
var _sp_rec = null             # settings_panel.gd with its preview's and HUD tile's drawing on a Calls2D
var _game = null
var _audio = null
var _kinds := {}               # a Font -> the first kind of KINDS that gives it
var _fails := 0
var _started := false


## Stands in for a CanvasItem (a Button for the hero drawing): records what is drawn.
class Rec extends RefCounted:
	var size := Vector2.ZERO
	var disabled := false
	var button_pressed := false
	var ops: Array = []

	func is_pressed() -> bool:
		return button_pressed

	func draw_rect(r: Rect2, c: Color, filled := true, width := -1.0, aa := false) -> void:
		ops.append(["rect", r, c, filled, width, aa])

	func draw_line(a: Vector2, b: Vector2, c: Color, width := -1.0, aa := false) -> void:
		ops.append(["line", a, b, c, width, aa])

	## A long hatch is kept as its count and its first and last segment (the rule shows in short ones).
	func draw_multiline(pts: PackedVector2Array, c: Color, width := -1.0, aa := false) -> void:
		if pts.size() <= 40:
			ops.append(["multiline", pts, c, width, aa])
		else:
			ops.append(["multiline", {"points": pts.size(), "first": pts.slice(0, 2), "last": pts.slice(pts.size() - 2)}, c, width, aa])

	func draw_circle(p: Vector2, r: float, c: Color, filled := true, width := -1.0, aa := false) -> void:
		ops.append(["circle", p, r, c, filled, width, aa])

	func draw_polygon(pts: PackedVector2Array, cols: PackedColorArray, _uvs := PackedVector2Array(), _tex: Texture2D = null) -> void:
		ops.append(["polygon", pts, cols])

	## The texture as its resource (a GradientTexture2D: its gradient, fill and size).
	func draw_texture_rect(tex: Texture2D, r: Rect2, tile: bool, modulate := Color(1, 1, 1, 1), transpose := false) -> void:
		ops.append(["texture_rect", tex, r, tile, modulate, transpose])

	func draw_colored_polygon(pts: PackedVector2Array, c: Color, _uvs := PackedVector2Array(), _tex: Texture2D = null) -> void:
		ops.append(["colored_polygon", pts, c])

	func draw_polyline(pts: PackedVector2Array, c: Color, width := -1.0, aa := false) -> void:
		ops.append(["polyline", pts, c, width, aa])

	func draw_string(font: Font, pos: Vector2, text: String, alignment := HORIZONTAL_ALIGNMENT_LEFT, width := -1.0,
			font_size := 16, modulate := Color(1, 1, 1, 1)) -> void:
		ops.append(["string", font, pos, text, alignment, width, font_size, modulate])


## Stands in for a CanvasItem the port draws on through ICanvas2D: each call a dictionary of Godot's parameter
## names, as Scripts/UI/Canvas/RecordingCanvas.cs records it (and Tests/UI/Canvas/CanvasGolden.cs compares it):
## a font as {"font": its kind}, a texture as {"texture": its file's name}. The width of each string drawn, as its
## font measures it at its size, goes to `widths` (the port's tests measure with these). What the HUD's own
## drawing (HudDraw, HudHits) and HudLayout would draw is recorded as {"op": "HudDraw.ring", "args": [...]}.
class Calls2D extends RefCounted:
	var size := Vector2.ZERO
	var kinds := {}
	var calls: Array = []
	var widths := {}

	func _font(f: Font) -> Dictionary:
		return {"font": kinds.get(f, "(not a kind of UI.font)")}

	func _tex(t: Texture2D) -> Variant:
		return null if t == null else {"texture": t.resource_path.get_file().get_basename()}

	func draw_rect(rect: Rect2, color: Color, filled := true, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_rect", "rect": rect, "color": color, "filled": filled, "width": width, "antialiased": antialiased})

	func draw_circle(position: Vector2, radius: float, color: Color, filled := true, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_circle", "position": position, "radius": radius, "color": color, "filled": filled,
			"width": width, "antialiased": antialiased})

	func draw_arc(center: Vector2, radius: float, start_angle: float, end_angle: float, point_count: int, color: Color,
			width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_arc", "center": center, "radius": radius, "start_angle": start_angle, "end_angle": end_angle,
			"point_count": point_count, "color": color, "width": width, "antialiased": antialiased})

	func draw_polyline(points: PackedVector2Array, color: Color, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_polyline", "points": points, "color": color, "width": width, "antialiased": antialiased})

	func draw_colored_polygon(points: PackedVector2Array, color: Color, uvs := PackedVector2Array(), texture: Texture2D = null) -> void:
		calls.append({"op": "draw_colored_polygon", "points": points, "color": color, "uvs": uvs, "texture": _tex(texture)})

	func draw_texture_rect(texture: Texture2D, rect: Rect2, tile: bool, modulate := Color(1, 1, 1, 1), transpose := false) -> void:
		calls.append({"op": "draw_texture_rect", "texture": _tex(texture), "rect": rect, "tile": tile, "modulate": modulate,
			"transpose": transpose})

	func draw_texture_rect_region(texture: Texture2D, rect: Rect2, src_rect: Rect2, modulate := Color(1, 1, 1, 1),
			transpose := false, clip_uv := true) -> void:
		calls.append({"op": "draw_texture_rect_region", "texture": _tex(texture), "rect": rect, "src_rect": src_rect,
			"modulate": modulate, "transpose": transpose, "clip_uv": clip_uv})

	func draw_string(font: Font, pos: Vector2, text: String, alignment := HORIZONTAL_ALIGNMENT_LEFT, width := -1.0,
			font_size := 16, modulate := Color(1, 1, 1, 1)) -> void:
		calls.append({"op": "draw_string", "font": _font(font), "pos": pos, "text": text, "alignment": alignment,
			"width": width, "font_size": font_size, "modulate": modulate})
		var kind: String = kinds.get(font, "(not a kind of UI.font)")
		widths["%s|%d|%s" % [kind, font_size, text]] = [kind, font_size, text,
			font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, font_size).x]

	func hud_ring(c: Vector2, r: float, col: Color, width: float, frac := 1.0, start := -PI * 0.5) -> void:
		calls.append({"op": "HudDraw.ring", "args": [c, r, col, width, frac, start]})

	func hud_disk(c: Vector2, r: float, col: Color) -> void:
		calls.append({"op": "HudDraw.disk", "args": [c, r, col]})

	func hits_marker(c: Vector2, u: float, kind: String, age: float, gap: float, ring := false) -> void:
		calls.append({"op": "HudHits.draw_marker", "args": [c, u, kind, age, gap, ring]})

	func hits_number(sp: Vector2, amount: float, head: bool, fs: int, a: float) -> void:
		calls.append({"op": "HudHits.draw_number", "args": [sp, amount, head, fs, a]})

	func hits_dir(c: Vector2, u: float, ang: float, a: float, strength: float) -> void:
		calls.append({"op": "HudHits.draw_dir", "args": [c, u, ang, a, strength]})

	func layout(r: Rect2) -> void:
		calls.append({"op": "draw_layout", "args": [r]})


func _process(_delta: float) -> bool:
	if not _started:
		_started = true
		_run()
	return false


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var check := args.size() == 2 and args[1] == "--check"
	var only_art := args.size() == 2 and args[1] == "--art"
	if not (args.size() == 1 or check or only_art) or not DirAccess.dir_exists_absolute(args[0]):
		push_error("usage: godot --headless --path <game> -s make_ui.gd -- <existing output folder> [--check | --art]")
		quit(2)
		return
	if only_art:
		var ui_art := _art()
		var pictures := _pictures()
		if _fails == 0:
			_write(args[0].path_join("ui_art.json"), ui_art)
			_write(args[0].path_join("pictures.json"), pictures)
			print("make_ui: wrote ui_art.json (%d files) and pictures.json (%d files), pin %s"
				% [ui_art["files"].size(), pictures["files"].size(), ART_PIN])
		quit(1 if _fails > 0 else 0)
		return
	_game = root.get_node_or_null("Game")
	_audio = root.get_node_or_null("Audio")
	_ui = load(SRC_UI)
	_ld = load(SRC_LOADING)
	_intro = load(SRC_INTRO)
	_login = load(SRC_LOGIN)
	_kb = load(SRC_KB)
	_sp = load(SRC_SETTINGS)
	if _game == null or _audio == null or _ui == null or _ld == null or _intro == null or _login == null or _kb == null \
			or _sp == null:
		_fail("the game's autoloads or scripts did not load")
		quit(1)
		return
	_build_recorders()
	if _fails > 0:
		quit(1)
		return
	root.size = Vector2i(1280, 720)
	var kit := _kit()
	var screen := _screen()
	root.size = Vector2i(1280, 720)
	var loading := _loading()
	root.size = Vector2i(1280, 720)
	var intro := _intro_sting()
	root.size = Vector2i(1280, 720)
	var login := _login_data()
	root.size = Vector2i(1280, 720)
	var keyboard := _keyboard()
	root.size = Vector2i(1280, 720)
	var settings := _settings()
	root.size = Vector2i(1280, 720)
	if _fails > 0:
		push_error("make_ui: %d failure(s); nothing written" % _fails)
		quit(1)
		return
	var out: String = args[0]
	var files := {"ui_kit.json": kit, "ui_screen.json": screen, "loading.json": loading,
		"intro_sting.json": intro, "login.json": login, "keyboard_lift.json": keyboard, "settings_panel.json": settings}
	if check:
		var differ := PackedStringArray()
		for f: String in files:
			if FileAccess.get_file_as_string(out.path_join(f)) != _text(files[f]):
				differ.append(f)
		if differ.is_empty():
			print("make_ui: the goldens are what pin %s gives" % PIN)
		else:
			push_error("make_ui: not what pin %s gives (regenerate): %s" % [PIN, ", ".join(differ)])
		quit(0 if differ.is_empty() else 1)
		return
	for f: String in files:
		_write(out.path_join(f), files[f])
	print("make_ui: wrote ui_kit.json, ui_screen.json, loading.json, intro_sting.json, login.json, "
		+ "keyboard_lift.json and settings_panel.json (pin %s)" % PIN)
	quit(1 if _fails > 0 else 0)


func _fail(why: String) -> void:
	_fails += 1
	push_error("make_ui: " + why)


## `sources`: every Godot file the values come from (a pin move past a change to one = regenerate).
func _head(what: String, sources: Array, pin := PIN) -> Dictionary:
	return {"pin": pin, "made_by": "LoneWolfArena/Unity/Goldens/UI/make_ui.gd", "godot": Engine.get_version_info().string,
		"what": what, "sources": sources}


# ---------------------------------------------------------------- recorders (the game's own source)

## `static func <fname>(` of the file at `path`, up to the next line that starts in column 0.
func _cut(path: String, fname: String) -> String:
	return _cut_block(path, "static func %s(" % fname)


## The function of the file at `path` whose first line begins with `head` ("func now(" for a method),
## up to the next line that starts in column 0.
func _cut_block(path: String, head: String) -> String:
	var out := PackedStringArray()
	var on := false
	for l: String in FileAccess.get_file_as_string(path).split("\n"):
		if not on:
			if l.begins_with(head):
				on = true
				out.append(l)
		elif l == "" or l.begins_with("\t") or l.begins_with(" "):
			out.append(l)
		else:
			break
	if not on:
		_fail("%s has no %s...)" % [path, head])
	return "\n".join(out).strip_edges(false, true) + "\n"


func _swap(src: String, what: String, with: String) -> String:
	if not src.contains(what):
		_fail("the source changed: \"%s\" is gone (update make_ui.gd)" % what)
	return src.replace(what, with)


## The lines the frame loops below mirror must still be in the file as they were at the pin.
func _expect(path: String, lines: Array) -> void:
	var src := FileAccess.get_file_as_string(path)
	for l: String in lines:
		if not src.contains(l):
			_fail("%s changed: \"%s\" is gone (update make_ui.gd's mirror of it)" % [path, l])


func _compile(src: String, what: String) -> GDScript:
	var s := GDScript.new()
	s.source_code = src
	var err := s.reload()
	if err != OK:
		_fail("the %s recorder did not compile (%s)" % [what, error_string(err)])
		return null
	return s


func _build_recorders() -> void:
	var u := "extends \"%s\"\n\n" % SRC_UI
	u += "static var rec_now_ms := 0\nstatic var rec_knobs := {}\nstatic var rec_ds := RecScreen.new()\n"
	u += "static var rec_features := PackedStringArray([\"mobile\"])\n\n\n"
	u += "class RecScreen:\n\tvar safe := Rect2i()\n\tvar at := Vector2i()\n\tvar win := Vector2i()\n\n"
	u += "\tfunc get_display_safe_area() -> Rect2i:\n\t\treturn safe\n\n"
	u += "\tfunc window_get_position() -> Vector2i:\n\t\treturn at\n\n"
	u += "\tfunc window_get_size() -> Vector2i:\n\t\treturn win\n\n\n"
	u += "static func rec_has_feature(f: String) -> bool:\n\treturn f in rec_features\n\n\n"
	u += "static func rec_set_margins_for_test(m: Vector2) -> void:\n\tmargins_for_test = m\n\n\n"
	var hero := _cut(SRC_UI, "_draw_hero")
	hero = _swap(hero, "static func _draw_hero(b: Button) -> void:", "static func rec_draw_hero(b) -> void:")
	hero = _swap(hero, "Time.get_ticks_msec()", "rec_now_ms")
	var safe := _cut(SRC_UI, "safe_margins")
	safe = _swap(safe, "static func safe_margins(", "static func rec_safe_margins(")
	safe = _swap(safe, "DisplayServer.", "rec_ds.")
	safe = _swap(safe, "OS.has_feature(", "rec_has_feature(")
	var knob := _cut(SRC_UI, "_knob_texture")
	knob = _swap(knob, "static func _knob_texture(c: Color) -> Texture2D:", "static func rec_knob_image(c: Color) -> Image:")
	knob = _swap(knob, "ImageTexture.create_from_image(img)", "img")
	knob = _swap(knob, "_knobs", "rec_knobs")
	_ui_rec = _compile(u + hero + "\n\n" + safe + "\n\n" + knob, "ui.gd")
	var l := "extends \"%s\"\n\n" % SRC_LOADING
	l += "var rec_mode := \"boot\"\nvar rec_tip := 0\nvar rec_topic := \"zone\"\n\n\n"
	l += "## The boot or match screen as _ready builds it, without the loads, the mark and the timers.\n"
	l += "func _ready() -> void:\n\tUI.full_rect(self)\n\tmouse_filter = Control.MOUSE_FILTER_STOP\n"
	l += "\tif rec_mode == \"boot\":\n\t\t_build_boot()\n\telse:\n\t\t_tip_i = rec_tip\n"
	l += "\t\ttopic_for_test = rec_topic\n\t\t_build_match()\n\t\ttopic_for_test = \"\"\n\n\n"
	var bar := _cut(SRC_LOADING, "draw_line_bar")
	bar = _swap(bar, "static func draw_line_bar(ci: CanvasItem,", "static func rec_draw_line_bar(ci,")
	_ld_rec = _compile(l + bar, "loading.gd")
	# The screens' _ready, as rec_mode's builder above takes it over (layout only).
	_expect(SRC_LOADING, ["\tUI.full_rect(self)\n\tmouse_filter = Control.MOUSE_FILTER_STOP\n",
		"\t\t_build_boot()\n", "\t\t_build_match()\n", "\t_tip_i = randi() % TIPS.size()\n"])
	# _process_boot's and _process_match's frame (mirrored by _sim_boot and _sim_match).
	_expect(SRC_LOADING, [
		"\tvar mark_on := IntroSting.playing(self)\n\tif not mark_on:\n\t\t_vis_t += delta\n\tif not done:\n\t\t_poll_boot()\n"
		+ "\t\tprogress = boot_step(progress, _target, _vis_t, delta)\n\t\tif boot_complete(progress, _target, _vis_t):\n"
		+ "\t\t\tdone = true\n\t\t\t_done_at = _vis_t\n",
		"\t\telif (Time.get_ticks_msec() - _start_ms) / 1000.0 > TIMEOUT_S:   # real time: never hangs\n\t\t\tdone = true\n\t\t\t_done_at = _vis_t\n",
		"\t_text.text = boot_text(_vis_t, progress, done)\n\tif done and not _leaving and not hold_for_test and not mark_on and _vis_t - _done_at >= STATUS_S:\n",
		"\tvar goal := clampf(_t / MATCH_MIN_S, 0.0, 1.0) * (1.0 if loaded else 0.85)\n\tprogress = step_progress(progress, goal, delta, 8.0)\n\t_pct.text = pct_text(progress)\n",
		"\tif not _leaving and real_s >= delay_for_test and ((loaded and _t >= MATCH_MIN_S) or real_s >= MATCH_MAX_S):\n",
		"\t_t += delta\n\tif mode == \"boot\":\n"])
	# IntroSting.playing turns false the frame after the mark's own clock passes LENGTH (the boot's
	# time runs from then): the timelines count the mark as run_tests.gd _boot_seconds does.
	_expect(SRC_INTRO, ["\tif _hold < 0.0 and t >= LENGTH:\n\t\t_finish()\n"])
	# The studio mark on a recorded clock: a script that extends intro_sting.gd with the file's OWN
	# now(), hold_at() and _process(), their Time.get_ticks_usec() pointed at rec_us (everything else
	# is the file's: skip, _apply, _input, _notification, _finish, mark_alpha, playing).
	var i := "extends \"%s\"\n\nvar rec_us := 0\n\n\n" % SRC_INTRO
	for f: String in ["now", "hold_at", "_process"]:
		i += _swap(_cut_block(SRC_INTRO, "func %s(" % f), "Time.get_ticks_usec()", "rec_us") + "\n\n"
	_intro_rec = _compile(i, "intro_sting.gd")
	# play_over's own lines, which _intro_over mirrors around the recorder.
	_expect(SRC_INTRO, ["\tvar layer := CanvasLayer.new()\n\tlayer.name = LAYER_NAME\n\tlayer.layer = 90\n"
		+ "\tvar s := IntroSting.new()\n\ts._host = host\n\ts._layer = layer\n\tlayer.add_child(s)\n\thost.add_child(layer)\n"])
	# The typing bar's mirror: a script that extends keyboard_lift.gd with the file's OWN _draw_text, its
	# text_box pointed at a Rec (rec_box) and its Time.get_ticks_msec() at rec_ms.
	var k := "extends \"%s\"\n\nvar rec_ms := 0\nvar rec_box = null\n\n\n" % SRC_KB
	var dt := _cut_block(SRC_KB, "func _draw_text(")
	dt = _swap(dt, "func _draw_text() -> void:", "func rec_draw_text() -> void:")
	dt = _swap(dt, "text_box.", "rec_box.")
	dt = _swap(dt, "var s := rec_box.size", "var s: Vector2 = rec_box.size")   # (rec_box is untyped)
	dt = _swap(dt, "Time.get_ticks_msec()", "rec_ms")
	_kb_rec = _compile(k + dt, "keyboard_lift.gd")
	# The full pages' drawing: ui.gd's OWN draw_page_bg, draw_tab_selected and draw_hazard, their canvas untyped (a Rec).
	var pg := "extends \"%s\"\n\n\n" % SRC_UI
	var bg := _cut(SRC_UI, "draw_page_bg")
	bg = _swap(bg, "static func draw_page_bg(ci: CanvasItem,", "static func rec_draw_page_bg(ci,")
	var tab := _cut(SRC_UI, "draw_tab_selected")
	tab = _swap(tab, "static func draw_tab_selected(ci: CanvasItem,", "static func rec_draw_tab_selected(ci,")
	tab = _swap(tab, "draw_hazard(ci,", "rec_draw_hazard(ci,")
	var hz := _cut(SRC_UI, "draw_hazard")
	hz = _swap(hz, "static func draw_hazard(ci: CanvasItem,", "static func rec_draw_hazard(ci,")
	_page_rec = _compile(pg + bg + "\n\n" + tab + "\n\n" + hz, "ui.gd page")
	# The settings' pictures: a script that extends settings_panel.gd with the file's OWN _draw_preview, _callout,
	# _draw_swipe, _draw_live, _live_caption and _build_hud, their canvas (the pane, the HUD tile) pointed at rec (a
	# Calls2D), and the HUD's own drawing they call (HudDraw, HudHits, draw_layout) recorded as calls by it.
	var sp := "extends \"%s\"\n\nvar rec = null\n\n\n" % SRC_SETTINGS
	var dp := _cut_block(SRC_SETTINGS, "func _draw_preview(")
	dp = _swap(dp, "func _draw_preview() -> void:", "func rec_draw_preview() -> void:")
	dp = _swap(dp, "var w := _pane.size.x", "var w: float = rec.size.x")       # (rec is untyped)
	dp = _swap(dp, "_draw_live(box, String(inf.live))", "rec_draw_live(box, String(inf.live))")
	dp = _swap(dp, "_draw_swipe(box)", "rec_draw_swipe(box)")
	dp = _swap(dp, "_callout(font, callout,", "rec_callout(font, callout,")
	dp = _swap(dp, "_pane.", "rec.")
	var co := _cut_block(SRC_SETTINGS, "func _callout(")
	co = _swap(co, "func _callout(", "func rec_callout(")
	co = _swap(co, "_pane.", "rec.")
	var sw := _cut_block(SRC_SETTINGS, "func _draw_swipe(")
	sw = _swap(sw, "func _draw_swipe(", "func rec_draw_swipe(")
	sw = _swap(sw, "_pane.", "rec.")
	var lv := _cut_block(SRC_SETTINGS, "func _draw_live(")
	lv = _swap(lv, "func _draw_live(", "func rec_draw_live(")
	lv = _swap(lv, "HudDraw.ring(_pane, ", "rec.hud_ring(")
	lv = _swap(lv, "HudDraw.disk(_pane, ", "rec.hud_disk(")
	lv = _swap(lv, "HudHits.draw_marker(_pane, ", "rec.hits_marker(")
	lv = _swap(lv, "HudHits.draw_number(_pane, ", "rec.hits_number(")
	lv = _swap(lv, "HudHits.draw_dir(_pane, ", "rec.hits_dir(")
	lv = _swap(lv, "_live_caption(box, ", "rec_live_caption(box, ")
	lv = _swap(lv, "_pane.", "rec.")
	var lc := _cut_block(SRC_SETTINGS, "func _live_caption(")
	lc = _swap(lc, "func _live_caption(", "func rec_live_caption(")
	lc = _swap(lc, "_pane.", "rec.")
	var hb := _cut_block(SRC_SETTINGS, "func _build_hud(")
	hb = _swap(hb, "func _build_hud() -> void:", "func rec_build_hud() -> void:")
	hb = _swap(hb, "draw_layout(tile, r)", "rec.layout(r)")
	hb = _swap(hb, "var cx := tile.size.x * 0.5", "var cx: float = rec.size.x * 0.5")
	hb = _swap(hb, "tile.draw_", "rec.draw_")
	hb = _swap(hb, "tile.size", "rec.size")
	_sp_rec = _compile(sp + dp + "\n\n" + co + "\n\n" + sw + "\n\n" + lv + "\n\n" + lc + "\n\n" + hb, "settings_panel.gd")


# ---------------------------------------------------------------- values as JSON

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
	if r is ShaderMaterial and (r as ShaderMaterial).shader:
		var params := {}
		var rx := RegEx.create_from_string("uniform\\s+\\w+\\s+(\\w+)")
		for m in rx.search_all((r as ShaderMaterial).shader.code):
			params[m.get_string(1)] = _value((r as ShaderMaterial).get_shader_parameter(m.get_string(1)))
		d["shader_parameters"] = params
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


## The sound a tap on `b` plays (Audio.play's name and volume), or null.
func _tap_sound(b: BaseButton) -> Variant:
	var players: Array = _audio.get("_players")
	for p: AudioStreamPlayer in players:
		p.stream = null
	b.pressed.emit()
	for p: AudioStreamPlayer in players:
		if p.stream != null:
			var heard := [p.stream.resource_path.get_file().get_basename(), p.volume_db]
			p.stream = null
			return heard
	return null


func _add_sounds(n: Node, d: Dictionary) -> void:
	if n is BaseButton:
		d["tap_sound"] = _tap_sound(n as BaseButton)
	var kids: Array = d.get("children", [])
	var i := 0
	for c in n.get_children():
		if i < kids.size():
			_add_sounds(c, kids[i])
		i += 1


## A kit control's dump: built in the tree (its _ready runs as in the game), then each button in it
## tapped once for its sound (after the dump, so the taps change nothing dumped).
func _ctl(c: Node) -> Dictionary:
	var holder := root.get_node_or_null("Kit")
	if holder == null:
		holder = Control.new()
		holder.name = "Kit"
		root.add_child(holder)
	holder.add_child(c)
	var d := _node(c)
	_add_sounds(c, d)
	c.queue_free()
	return d


# ---------------------------------------------------------------- JSON text

## One key per line (sorted), short arrays on one line, numbers eight to a line, floats at full
## precision (17 digits: a C# double reads back the exact value; a Godot Color's components are
## floats, so (float) of the number is the Unity component).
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


func _text(data: Dictionary) -> String:
	return _json(data) + "\n"


func _write(path: String, data: Dictionary) -> void:
	var text := _text(data)
	if JSON.parse_string(text) == null:
		_fail("%s is not valid JSON" % path.get_file())
		return
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		_fail("cannot write %s" % path.get_file())
		return
	f.store_string(text)
	f.close()


# ---------------------------------------------------------------- ui.gd

func _kit() -> Dictionary:
	var u = _ui
	var out := _head("scripts/ui.gd: constants, fonts, the kit's controls (the tap_sound of a button is "
		+ "[Audio.play's sound name, volume_db]; int properties with names are Godot enums by name), the hero "
		+ "button's outline and drawing, chamfer outlines, the slider grip; button_theme: Godot's default theme "
		+ "for Button (the game sets no theme)",
		["scripts/ui.gd", "autoload/audio.gd", "autoload/game.gd"])
	var consts := {}
	for n: String in COLOR_NAMES:
		consts[n] = _value(u.get(n))
	for n: String in ["FONT_FILES", "ICON_DIR", "ART_DIR", "TOUCH_MIN", "SCROLL_DEADZONE"]:
		consts[n] = _value(u.get(n))
	out["constants"] = consts
	var html := {}
	for n: String in COLOR_NAMES:
		html[n] = (u.get(n) as Color).to_html(true)
	out["constants_html"] = html
	# Fonts: the file each kind resolves to (derived kinds: their base and variation).
	var fonts := {}
	for k: String in KINDS + OTHER_KINDS:
		var f: Font = u.font(k)
		var e := _font_file(f)
		if _kinds.has(f):
			e["same_as"] = _kinds[f]
		elif k in KINDS:
			_kinds[f] = k
		fonts[k if k != "" else "(empty)"] = e
	out["fonts"] = fonts
	out["kit"] = _kit_controls()
	out["hero"] = _hero()
	out["chamfer_points"] = _chamfers()
	out["knob"] = _knobs()
	out["button_theme"] = _button_theme()
	return out


## Godot's default theme as a Button in the game's tree gets it (the game sets no theme): the colours
## it draws its text and icon with and the StyleBoxes it draws where it has no override of the item
## (null: the theme has no such box; a hover_pressed button then draws its pressed box), its
## align_to_largest_stylebox and icon_max_width, and the minimum size of a toggle Button with no text
## in each draw mode, with the overrides of "min_size_overrides" (content margins left, top, right,
## bottom) and none for hover_pressed or disabled: the draw mode's own box sizes the button (the
## theme's box where the button has no override).
func _button_theme() -> Dictionary:
	var b := Button.new()
	b.focus_mode = Control.FOCUS_NONE
	root.add_child(b)
	var colors := {}
	for n: String in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color",
			"font_focus_color", "font_disabled_color", "icon_normal_color", "icon_hover_color", "icon_pressed_color",
			"icon_hover_pressed_color", "icon_focus_color", "icon_disabled_color"]:
		colors[n] = _value(b.get_theme_color(n))
	var boxes := {}
	for n: String in ["normal", "hover", "pressed", "hover_pressed", "disabled", "focus"]:
		boxes[n] = _resource(b.get_theme_stylebox(n)) if b.has_theme_stylebox(n) else null
	var consts := {}
	for n: String in ["align_to_largest_stylebox", "icon_max_width"]:
		consts[n] = b.get_theme_constant(n)
	b.free()
	var m := Button.new()
	m.focus_mode = Control.FOCUS_NONE
	m.toggle_mode = true
	var margins := {"normal": [10.0, 11.0, 12.0, 13.0], "hover": [15.0, 16.0, 17.0, 18.0], "pressed": [20.0, 21.0, 22.0, 23.0]}
	for st: String in margins:
		var box := StyleBoxFlat.new()
		box.content_margin_left = margins[st][0]
		box.content_margin_top = margins[st][1]
		box.content_margin_right = margins[st][2]
		box.content_margin_bottom = margins[st][3]
		m.add_theme_stylebox_override(st, box)
	m.add_theme_stylebox_override("focus", StyleBoxEmpty.new())
	root.add_child(m)
	var sizes := {}
	var take := func(mode: int, what: String) -> void:
		if m.get_draw_mode() != mode:
			_fail("button_theme: the button is not in draw mode " + what)
		sizes[what] = _value(m.get_minimum_size())
	take.call(BaseButton.DRAW_NORMAL, "normal")
	m.notification(Control.NOTIFICATION_MOUSE_ENTER)
	take.call(BaseButton.DRAW_HOVER, "hover")
	m.button_pressed = true
	take.call(BaseButton.DRAW_HOVER_PRESSED, "hover_pressed")
	m.notification(Control.NOTIFICATION_MOUSE_EXIT)
	take.call(BaseButton.DRAW_PRESSED, "pressed")
	m.button_pressed = false
	m.disabled = true
	take.call(BaseButton.DRAW_DISABLED, "disabled")
	m.free()
	return {"colors": colors, "styles": boxes, "constants": consts, "min_size_overrides": margins, "min_size": sizes}


func _kit_controls() -> Dictionary:
	var u = _ui
	var none := func(_x: Variant = null) -> void: pass
	var k := {}
	# Style boxes.
	k["box(PANEL)"] = _resource(u.box(u.PANEL))
	k["box(Color(1, 1, 1, 0.16), 2, 0, Color.TRANSPARENT, 0.0)"] = _resource(u.box(Color(1, 1, 1, 0.16), 2, 0, Color.TRANSPARENT, 0.0))
	k["box(ROW, 8, 2, ACCENT, 20.0)"] = _resource(u.box(u.ROW, 8, 2, u.ACCENT, 20.0))
	k["chamfer(PANEL)"] = _resource(u.chamfer(u.PANEL))
	k["chamfer(LIGHT, 6, 1, LIGHT, 8.0, [\"tl\", \"tr\", \"br\", \"bl\"], 0.2)"] = _resource(u.chamfer(u.LIGHT, 6, 1, u.LIGHT, 8.0, ["tl", "tr", "br", "bl"], 0.2))
	k["chamfer(Color(0, 0, 0, 0.35), 6, 1, Color(1, 1, 1, 0.22), 8.0, [])"] = _resource(u.chamfer(Color(0, 0, 0, 0.35), 6, 1, Color(1, 1, 1, 0.22), 8.0, []))
	# Labels.
	k["label(\"HELLO\")"] = _ctl(u.label("HELLO"))
	k["label(\"MODE\", 30, ACCENT, \"heavy\")"] = _ctl(u.label("MODE", 30, u.ACCENT, "heavy"))
	k["outlined(label(\"WIN\", 40))"] = _ctl(u.outlined(u.label("WIN", 40)))
	k["outlined(label(\"WIN\", 40), 3, Color(0, 0, 0, 0.5))"] = _ctl(u.outlined(u.label("WIN", 40), 3, Color(0, 0, 0, 0.5)))
	k["shadowed(label(\"TITLE\", 48))"] = _ctl(u.shadowed(u.label("TITLE", 48)))
	k["shadowed(label(\"TITLE\", 48), Vector2(2, 4), Color(0, 0, 0, 0.8))"] = _ctl(u.shadowed(u.label("TITLE", 48), Vector2(2, 4), Color(0, 0, 0, 0.8)))
	# Buttons: every style; the cut follows the height (clamped 6 .. 11).
	for st: String in ["primary", "light", "dark", "ghost", "danger", "other"]:
		k["button(\"PLAY\", 22, \"%s\")" % st] = _ctl(u.button("PLAY", 22, st))
	for h: int in [30, 40, 64, 80]:
		k["button(\"OK\", 18, \"primary\", Vector2(0, %d))" % h] = _ctl(u.button("OK", 18, "primary", Vector2(0, h)))
	k["hero_button(\"START\")"] = _ctl(u.hero_button("START"))
	k["hero_button(\"PLAY AGAIN\", 36, Vector2(260, 70), \"light\")"] = _ctl(u.hero_button("PLAY AGAIN", 36, Vector2(260, 70), "light"))
	k["hero_button(\"CANCEL\", 30, Vector2(220, 64), \"dark\")"] = _ctl(u.hero_button("CANCEL", 30, Vector2(220, 64), "dark"))
	var hb: Button = u.hero_button("START")
	u.set_caption(hb, "EQUIP")
	k["set_caption(hero_button(\"START\"), \"EQUIP\")"] = _ctl(hb)
	var pb: Button = u.button("PLAY")
	u.set_caption(pb, "STOP")
	k["set_caption(button(\"PLAY\"), \"STOP\")"] = _ctl(pb)
	k["panel()"] = _ctl(u.panel())
	k["panel(ROW, 2, 0)"] = _ctl(u.panel(u.ROW, 2, 0))
	k["panel(PANEL, 40, 1)"] = _ctl(u.panel(u.PANEL, 40, 1))
	k["spacer()"] = _ctl(u.spacer())
	k["spacer(14)"] = _ctl(u.spacer(14))
	k["full_rect(Control.new())"] = _ctl(u.full_rect(Control.new()))
	# Part 2 of the kit.
	var sc := ScrollContainer.new()
	u.style_scroll(sc)
	k["style_scroll(ScrollContainer.new()): its vertical scroll bar"] = _node(sc.get_v_scroll_bar())
	sc.free()
	var dsc := ScrollContainer.new()
	var content := VBoxContainer.new()
	dsc.add_child(content)
	for c: Control in [Button.new(), Label.new(), PanelContainer.new(), u.label("ROW"), u.plate_row("ROW", Button.new())]:
		content.add_child(c)
	u.drag_scroll(dsc, content)
	k["drag_scroll(sc, content) over [Button, Label, PanelContainer, label(), plate_row(..., Button)]"] = _ctl(dsc)
	k["icon(\"v_settings\")"] = _ctl(u.icon("v_settings"))
	k["icon(\"v_settings\", 40.0, ACCENT)"] = _ctl(u.icon("v_settings", 40.0, u.ACCENT))
	k["glyph_button(\"v_settings\")"] = _ctl(u.glyph_button("v_settings"))
	k["glyph_button(\"no_such_icon\", 48.0, \"?\")"] = _ctl(u.glyph_button("no_such_icon", 48.0, "?"))
	k["close_button()"] = _ctl(u.close_button())
	k["close_button(60.0)"] = _ctl(u.close_button(60.0))
	var graphics: Variant = _game.settings.get("graphics", 1)
	for g: int in [0, 1, 2]:
		_game.settings["graphics"] = g
		k["blur_shade() at graphics %d" % g] = _ctl(u.blur_shade())
		k["blur_shade(0.5) at graphics %d" % g] = _ctl(u.blur_shade(0.5))
	_game.settings["graphics"] = graphics
	k["popup_header(\"SETTINGS\")"] = _ctl(u.popup_header("SETTINGS"))
	k["popup_header(\"Quit match\", 22, 48.0)"] = _ctl(u.popup_header("Quit match", 22, 48.0))
	k["popup_body()"] = _ctl(u.popup_body())
	k["segmented([\"LOW\", \"MEDIUM\", \"HIGH\"], 1, f)"] = _ctl(u.segmented(["LOW", "MEDIUM", "HIGH"], 1, none))
	k["segmented([\"OFF\", \"ON\"], 0, f, 16, 120.0)"] = _ctl(u.segmented(["OFF", "ON"], 0, none, 16, 120.0))
	k["slider(50.0, 0.0, 100.0, f)"] = _ctl(u.slider(50.0, 0.0, 100.0, none))
	k["styled_slider(30.0, 0.0, 200.0)"] = _ctl(u.styled_slider(30.0, 0.0, 200.0))
	k["stepper(5.0, 1.0, 10.0, f)"] = _ctl(u.stepper(5.0, 1.0, 10.0, none))
	k["row(\"SOUND\", Control.new())"] = _ctl(u.row("SOUND", Control.new()))
	k["row(\"SOUND\", Control.new(), 200.0)"] = _ctl(u.row("SOUND", Control.new(), 200.0))
	k["plate_row(\"MUSIC\", Control.new())"] = _ctl(u.plate_row("MUSIC", Control.new()))
	k["plate_row(\"MUSIC\", Control.new(), \"The lobby's music.\", 320.0)"] = _ctl(u.plate_row("MUSIC", Control.new(), "The lobby's music.", 320.0))
	k["section(\"graphics\")"] = _ctl(u.section("graphics"))
	k["section(\"Basic\", 32)"] = _ctl(u.section("Basic", 32))
	k["help_button(\"What this page does.\")"] = _help()
	k["show_tooltip(at, \"What this page does.\")"] = _tooltips()
	# The rest of ui.gd (STEP 2), from the same run.
	for on: bool in [false, true]:
		k["side_tab(\"FRIENDS\", %s)" % on] = _ctl(u.side_tab("FRIENDS", on))
		k["top_tab(\"WORLD\", %s)" % on] = _ctl(u.top_tab("WORLD", on))
	k["link_button(\"ADD FRIEND\")"] = _ctl(u.link_button("ADD FRIEND"))
	k["empty_state(\"NO FRIENDS YET\")"] = _ctl(u.empty_state("NO FRIENDS YET"))
	k["empty_state(\"NO FRIENDS YET\", \"ADD FRIEND\")"] = _ctl(u.empty_state("NO FRIENDS YET", "ADD FRIEND"))
	var page := Control.new()
	u.full_rect(page)
	u.page_corner(page, "Profile", none)
	k["page_corner(full_rect, \"Profile\", f)"] = _ctl(page)
	for s: int in [20, 30, 44, 64]:
		var l: Label = u.label("VICTORY", s, u.TEXT, "italic")
		u.full_rect(l)
		k["center_italic(full_rect(label(\"VICTORY\", %d, TEXT, \"italic\")), %d)" % [s, s]] = _ctl(u.center_italic(l, s))
	k["ellipsis(label(\"A VERY LONG NAME\"))"] = _ctl(u.ellipsis(u.label("A VERY LONG NAME")))
	k["cover(texture(\"keyart_clean.jpg\"))"] = _ctl(u.cover(u.texture("keyart_clean.jpg")))
	k["gradient_rect(loading's shade)"] = _ctl(u.gradient_rect([[0.0, Color(0, 0, 0, 0.28)], [0.14, Color(0, 0, 0, 0.0)], [0.86, Color(0, 0, 0, 0.0)], [1.0, Color(0, 0, 0, 0.7)]]))
	k["gradient_rect(loading's band, true)"] = _ctl(u.gradient_rect([[0.0, Color(0, 0, 0, 0.0)], [0.22, Color(0, 0, 0, 0.55)], [0.78, Color(0, 0, 0, 0.55)], [1.0, Color(0, 0, 0, 0.0)]], true))
	k["radial_glow(Color(0.85, 0.45, 0.25, 0.14))"] = _resource(u.radial_glow(Color(0.85, 0.45, 0.25, 0.14)))
	k["search_button()"] = _ctl(u.search_button())
	k["texture(\"logo.png\")"] = _resource(u.texture("logo.png"))
	k["texture(\"no_such_file.png\")"] = _value(u.texture("no_such_file.png"))
	k["icon_texture(\"v_settings\")"] = _resource(u.icon_texture("v_settings"))
	return k


## help_button: its dump, and what a tap opens (the tooltip layer; closed again).
func _help() -> Dictionary:
	var at := Control.new()
	root.add_child(at)
	var b: Button = _ui.help_button("What this page does.")
	at.add_child(b)
	var d := _node(b)
	d["tap_sound"] = _tap_sound(b)
	var tip := root.get_node_or_null("HelpTip")
	d["tap_opens"] = tip.name if tip else null
	if tip:
		tip.free()
	at.free()
	return d


## show_tooltip under a control near the top (the tip goes below it) and one near the bottom of the
## 1280 x 720 screen (the tip goes above it): the layer, and where the tip sits (Godot's font
## metrics size it: the Unity port takes the rule, not the pixels).
func _tooltips() -> Dictionary:
	var d := {}
	for at_rect: Rect2 in [Rect2(100, 80, 56, 56), Rect2(1200, 640, 56, 56)]:
		var at := Control.new()
		at.position = at_rect.position
		at.size = at_rect.size
		root.add_child(at)
		var layer: CanvasLayer = _ui.show_tooltip(at, "What this page does.")
		var catcher := layer.get_child(0) as Control
		var tip := catcher.get_child(0) as Control
		var e := _node(layer)
		e["tip_position"] = _value(tip.position)
		e["tip_min_size"] = _value(tip.get_combined_minimum_size())
		d["at %s" % str(at_rect)] = e
		layer.free()
		at.free()
	return d


## hero_points and the hero button's drawing (_draw_hero) for each style and state; the sweep at
## 0.5 s after the button was made (it crosses for 1.1 s of every 3.2 s) and, for the plain
## primary button, at 2.0 s (no sweep).
func _hero() -> Dictionary:
	var d := {}
	var pts := {}
	for r: Rect2 in [Rect2(0, 0, 300, 80), Rect2(0, 0, 260, 70), Rect2(10, 5, 200, 100)]:
		var cut := minf(r.size.y * 0.24, 22.0)
		pts["hero_points(%s, %s)" % [str(r), str(cut)]] = _value(_ui.hero_points(r, cut))
	d["hero_points"] = pts
	var draws := {}
	for sz: Vector2 in [Vector2(300, 80), Vector2(260, 70)]:
		for style: String in ["primary", "light", "dark"]:
			for state: String in ["normal", "pressed", "disabled"]:
				for ms: int in [500, 2000]:
					if ms == 2000 and (state != "normal" or style != "primary"):
						continue
					if sz != Vector2(300, 80) and (state != "normal" or ms != 500):
						continue
					var rec := Rec.new()
					rec.size = sz
					rec.disabled = state == "disabled"
					rec.button_pressed = state == "pressed"
					rec.set_meta("style", style)
					rec.set_meta("t0", 0.0)
					_ui_rec.set("rec_now_ms", ms)
					_ui_rec.rec_draw_hero(rec)
					draws["%s %s %s at %d ms" % [str(sz), style, state, ms]] = _value(rec.ops)
	d["draw"] = draws
	return d


func _chamfers() -> Dictionary:
	var d := {}
	var r := Rect2(0, 0, 200, 54)
	for corners: Array in [["tl", "br"], ["br"], ["tl", "tr", "br", "bl"], [], ["tr", "bl"]]:
		d["chamfer_points(Rect2(0, 0, 200, 54), 8.0, %s)" % str(corners)] = _value(_ui.chamfer_points(r, 8.0, corners))
	d["chamfer_points(Rect2(10, 20, 100, 40), 6.0)"] = _value(_ui.chamfer_points(Rect2(10, 20, 100, 40), 6.0))
	return d


## The slider grip _knob_texture makes, pixel by pixel (rows top to bottom, RGBA8 hex).
func _knobs() -> Dictionary:
	var d := {}
	for c: Color in [Color.WHITE, Color(1, 0.95, 0.8)]:
		var img: Image = _ui_rec.rec_knob_image(c)
		var rows := []
		for y in img.get_height():
			var row := PackedStringArray()
			for x in img.get_width():
				row.append(img.get_pixel(x, y).to_html(true))
			rows.append(" ".join(row))
		d[c.to_html(true)] = {"size": [img.get_width(), img.get_height()], "rows": rows}
	return d


# ---------------------------------------------------------------- assets/ui: the images and their import

const UI_ART := "res://assets/ui"
## The settings of a Godot texture import that decide how the picture is stored and drawn.
const ART_PARAMS := ["compress/mode", "compress/high_quality", "compress/lossy_quality", "compress/normal_map",
	"mipmaps/generate", "mipmaps/limit", "process/fix_alpha_border", "process/premult_alpha", "process/size_limit",
	"process/hdr_as_srgb", "detect_3d/compress_to"]


func _art() -> Dictionary:
	var out := _head("assets/ui: every image of the game's UI (UI.texture, UI.icon_texture, HudDraw.tex), with its "
		+ "Godot import ([remap] importer and type, the [params] that decide how it is stored and drawn: "
		+ "compress/mode 0 lossless, 1 lossy; mipmaps/generate), its size in pixels and the SHA-256 of the file",
		["assets/ui"], ART_PIN)
	var files := {}
	for path: String in _images(UI_ART):
		var cfg := ConfigFile.new()
		if cfg.load(path + ".import") != OK:
			_fail("%s has no .import" % path)
			continue
		var params := {}
		for key: String in ART_PARAMS:
			if not cfg.has_section_key("params", key):
				_fail("%s.import has no %s" % [path, key])
				continue
			params[key] = _value(cfg.get_value("params", key))
		var tex := load(path) as Texture2D
		if tex == null:
			_fail("%s does not load as a texture" % path)
			continue
		files[path.trim_prefix("res://")] = {"importer": cfg.get_value("remap", "importer", ""),
			"type": cfg.get_value("remap", "type", ""), "import": params,
			"size": [tex.get_width(), tex.get_height()], "sha256": FileAccess.get_sha256(path)}
	out["files"] = files
	return out


## A file's kinds in _images: the pictures; and with the models, which carry their own pictures.
const PICTURES := ["png", "jpg", "jpeg", "webp", "svg", "tga", "exr", "hdr"]
const MODELS := ["glb"]


func _pictures() -> Dictionary:
	var out := _head("assets: every picture and every model (.glb) of the game: the SHA-256 of the file; binary_parts: of a "
		+ "model's binary part alone (its meshes and pictures), which the header's text (who made it) does not change",
		["assets"], ART_PIN)
	var files := {}
	var parts := {}
	for path: String in _images("res://assets", PICTURES + MODELS):
		files[path.trim_prefix("res://")] = FileAccess.get_sha256(path)
		if path.get_extension().to_lower() in MODELS:
			parts[path.trim_prefix("res://")] = _binary_part(path)
	out["files"] = files
	out["binary_parts"] = parts
	return out


## The SHA-256 of a .glb file's second chunk ("BIN"), in hex: 12 bytes of head, then each chunk's length, kind and bytes.
func _binary_part(path: String) -> String:
	var b := FileAccess.get_file_as_bytes(path)
	var at := 20 + int(b.decode_u32(12))
	if b.size() < at + 8 or b.slice(at + 4, at + 7).get_string_from_ascii() != "BIN" or at + 8 + int(b.decode_u32(at)) > b.size():
		_fail("%s has no binary part" % path)
		return ""
	var hc := HashingContext.new()
	hc.start(HashingContext.HASH_SHA256)
	hc.update(b.slice(at + 8, at + 8 + int(b.decode_u32(at))))
	return hc.finish().hex_encode()


## The files of these kinds under `dir` (as given: the .png and .jpg files), every folder down, sorted.
func _images(dir: String, kinds: Array = ["png", "jpg", "jpeg"]) -> PackedStringArray:
	var found := PackedStringArray()
	for f: String in DirAccess.get_files_at(dir):
		if f.get_extension().to_lower() in kinds:
			found.append(dir.path_join(f))
	for d: String in DirAccess.get_directories_at(dir):
		found.append_array(_images(dir.path_join(d), kinds))
	found.sort()
	return found


# ---------------------------------------------------------------- the screen: stretch and cutouts

func _screen() -> Dictionary:
	var out := _head("Godot's stretch (project.godot: 1280 x 720, canvas_items, expand) for window sizes; "
		+ "ui.gd safe_margins for camera cutouts (a phone build: OS feature mobile), and what "
		+ "keep_clear_of_cutout (offset_left, offset_right) and pad_clear_of_cutout (margin_left, "
		+ "margin_right for left only, both, right only) make of them", ["scripts/ui.gd", "project.godot"])
	out["project"] = {"viewport": [ProjectSettings.get_setting("display/window/size/viewport_width"),
		ProjectSettings.get_setting("display/window/size/viewport_height")],
		"stretch_mode": ProjectSettings.get_setting("display/window/stretch/mode"),
		"stretch_aspect": ProjectSettings.get_setting("display/window/stretch/aspect")}
	var st := []
	for w: Vector2i in WINDOWS:
		root.size = w
		var t := root.get_final_transform()
		st.append({"window": _value(w), "canvas": _value(root.get_visible_rect().size),
			"scale": [t.x.x, t.y.y], "origin": _value(t.origin)})
	out["stretch"] = st
	var cuts := []
	var ds = _ui_rec.get("rec_ds")
	for c: Array in CUTOUTS:
		var w := Vector2i(c[0], c[1])
		root.size = w
		ds.set("safe", Rect2i(c[2], c[3], c[4], c[5]))
		ds.set("at", Vector2i(c[6], c[7]))
		ds.set("win", w)
		_ui_rec.rec_set_margins_for_test(Vector2(-1.0, -1.0))     # (else the last case's margins come back)
		var m: Vector2 = _ui_rec.rec_safe_margins(root)
		var e := {"what": c[8], "window": _value(w), "safe_area": [c[2], c[3], c[4], c[5]], "window_position": [c[6], c[7]],
			"canvas": _value(root.get_visible_rect().size), "margins": _value(m)}
		# The real keep_clear / pad_clear functions, fed `m` through margins_for_test.
		_ui_rec.rec_set_margins_for_test(m)
		var full := Control.new()
		_ui.full_rect(full)
		root.add_child(full)
		_ui.keep_clear_of_cutout(full)
		e["keep_clear_of_cutout"] = [full.offset_left, full.offset_right]
		var pads := []
		for sides: Array in [[true, false], [true, true], [false, true]]:
			var mc := MarginContainer.new()
			root.add_child(mc)
			_ui.pad_clear_of_cutout(mc, sides[0], sides[1])
			pads.append([mc.get_theme_constant("margin_left"), mc.get_theme_constant("margin_right")])
			mc.queue_free()           # (after its deferred cutout call)
		e["pad_clear_of_cutout"] = pads
		full.queue_free()
		cuts.append(e)
	_ui_rec.rec_set_margins_for_test(Vector2(-1.0, -1.0))
	out["safe_margins"] = cuts
	root.size = Vector2i(1280, 720)
	out["desktop_safe_margins"] = _value(_ui.safe_margins(root))
	return out


# ---------------------------------------------------------------- loading.gd

func _loading() -> Dictionary:
	var L = _ld
	var out := _head("scripts/loading.gd: constants, the percent text, the progress steps, boot and match "
		+ "timelines frame by frame (dt 1/60), the match card's texts, the logo's place, the screens' trees "
		+ "(_build_boot, _build_match) and the progress line's drawing",
		["scripts/loading.gd", "scripts/intro_sting.gd", "scripts/ui.gd", "autoload/game.gd", "scripts/team_arena.gd"])
	var consts := {}
	for n: String in ["TIMEOUT_S", "LOADING_S", "VISIBLE_MIN", "STATUS_S", "LAST_STATUS", "MATCH_MIN_S", "MATCH_MAX_S",
			"PROPS", "TIPS", "BAR_X", "BAR_W", "BAR_Y", "MATCH_BAR_Y", "MATCH_BAR_W", "TRACK", "FILL", "SHOWN_MAX",
			"BOOT_RATE", "BOOT_DONE", "LOGO_W", "LOGO_MAX_H", "LOGO_RIGHT", "LOGO_TOP", "TOPICS"]:
		consts[n] = _value(L.get(n))
	out["constants"] = consts
	out["topics_order"] = _value((L.get("TOPICS") as Dictionary).keys())
	var upper := []
	for tip: String in L.get("TIPS"):
		upper.append(tip.to_upper())
	out["tips_upper"] = upper
	var intro := {}
	for n: String in ["FADE_IN", "HOLD_END", "LENGTH", "SKIP_AFTER", "LAYER_NAME", "MARK", "MARK_H", "MARK_Y"]:
		intro[n] = _value(_intro.get(n))
	out["intro_sting"] = intro
	var images := {}
	for f: String in ["keyart_clean.jpg", "logo.png", "emblem.png"]:
		var t: Texture2D = _ui.texture(f)
		images[f] = _value(t.get_size()) if t else null
	out["images"] = images
	var team_arena: GDScript = load("res://scripts/team_arena.gd")
	var game_script = _game.get_script()
	out["context"] = {"Game.ROUNDS_TO_WIN": game_script.get("ROUNDS_TO_WIN"), "Game.rounds_to_win(false)": _game.rounds_to_win(false),
		"Game.DIFFICULTY_NAMES": game_script.get("DIFFICULTY_NAMES"), "Game.mode_name(\"training\")": _game.mode_name("training"),
		"Game.mode_name(\"lonewolf\")": _game.mode_name("lonewolf"),
		"TeamArena.TEAM_ROUNDS_TO_WIN": team_arena.get("TEAM_ROUNDS_TO_WIN") if team_arena else null,
		"Loading.team_rounds_to_win()": L.team_rounds_to_win()}
	var pct := []
	for p: float in [-0.3, 0.0, 0.004, 0.0099, 0.0099999, 0.01, 0.0100001, 0.0199999, 0.1, 0.29, 0.3, 0.42, 0.5, 0.57,
			0.58, 0.69999, 0.7, 0.98999, 0.99, 0.999, 1.0, 1.4]:
		pct.append([p, L.pct_text(p)])
	out["pct_text"] = pct
	var steps := []
	for a: Array in [[0.6, 0.2, 0.016, 10.0], [0.2, 0.6, 0.016, 10.0], [0.0, 1.0, 1.0 / 60.0, 10.0], [0.0, 1.0, 0.2, 10.0],
			[0.5, 0.5, 0.016, 8.0], [0.1, 0.85, 1.0 / 60.0, 8.0], [0.97, 1.0, 0.05, 10.0]]:
		steps.append([a[0], a[1], a[2], a[3], L.step_progress(a[0], a[1], a[2], a[3])])
	out["step_progress"] = steps
	var bs := []
	for shown: float in [0.0, 0.4, 0.97]:
		for target: float in [0.0, 0.5, 1.0]:
			for vis: float in [0.0, 0.29, 0.3, 0.31, 0.65, 1.0, 1.5]:
				for dt: float in [1.0 / 60.0, 0.1]:
					bs.append([shown, target, vis, dt, L.boot_step(shown, target, vis, dt)])
	out["boot_step"] = bs
	var bc := []
	for shown: float in [0.969, 0.97, 0.99]:
		for target: float in [0.999, 1.0]:
			for vis: float in [0.99, 1.0, 1.2]:
				bc.append([shown, target, vis, L.boot_complete(shown, target, vis)])
	out["boot_complete"] = bc
	var bt := []
	for vis: float in [0.0, 0.15, 0.29, 0.3, 0.8, 2.0]:
		for shown: float in [0.0, 0.009, 0.01, 0.42, 0.99, 1.0]:
			for complete: bool in [false, true]:
				bt.append([vis, shown, complete, L.boot_text(vis, shown, complete)])
	out["boot_text"] = bt
	var dt := 1.0 / 60.0
	var mark: float = _intro.get("LENGTH")
	out["boot_timelines"] = {
		"warm: the files in at once": _sim_boot(func(_t: float) -> float: return 1.0, dt, mark),
		"cold: the files in at 2.6 s": _sim_boot(func(t: float) -> float: return minf(1.0, t / 2.6), dt, mark),
		"run_tests.gd: a load that reports a little less now and then, in at 2.0 s":
			_sim_boot(func(t: float) -> float: return minf(1.0, t / 2.0) - (0.05 if int(t * 10.0) % 3 == 0 and t < 2.0 else 0.0), dt, mark),
		"timeout: the files never all in": _sim_boot(func(t: float) -> float: return minf(0.6, t / 4.0), dt, mark),
		"no mark (an automated run's timing)": _sim_boot(func(t: float) -> float: return minf(1.0, t / 1.5), dt, 0.0),
	}
	out["match_timelines"] = {
		"the arena loaded at once": _sim_match(0.0, dt),
		"the arena loaded at 2.0 s": _sim_match(2.0, dt),
		"the arena never loaded": _sim_match(-1.0, dt),
	}
	var mi := []
	for a: Array in [[false, "", false, 0, 5, false], [false, "", false, 1, 5, false], [false, "", false, 2, 1, false],
			[false, "", false, 7, 3, false], [false, "", false, -2, 3, false], [false, "", true, 1, 5, false],
			[true, "VIPER", false, 1, 3, false], [true, "VIPER", false, 1, 3, true], [true, "VIPER", true, 2, 5, false],
			[true, "PLAYER", false, 1, 7, false]]:
		mi.append({"args": a, "info": _value(L.match_info(a[0], a[1], a[2], a[3], a[4], a[5]))})
	out["match_info"] = mi
	var ti := []
	for a: Array in _team_cases():
		ti.append({"tm": a[0], "rounds": a[1], "info": _value(L.team_info(a[0], a[1]))})
	out["team_info"] = ti
	var logos := []
	for vs: Vector2 in [Vector2(1280, 720), Vector2(1600, 720), Vector2(1605, 720), Vector2(1560, 720), Vector2(1280, 960),
			Vector2(1280, 800)]:
		var lg: TextureRect = L.make_logo("BootLogo", vs)
		logos.append({"screen": _value(vs), "logo": _node(lg) if lg else null})
		if lg:
			lg.free()
	out["make_logo"] = logos
	var bars := {}
	for s: Vector2 in [Vector2(60, 8), Vector2(1100.8, 8), Vector2(1057.28, 8)]:
		for frac: float in [0.0, 0.0005, 0.004, 0.25, 0.5, 0.99]:
			if s.x > 100.0 and frac in [0.0005, 0.004]:
				continue
			var rec := Rec.new()
			_ld_rec.rec_draw_line_bar(rec, s, frac)
			bars["%s at %s" % [str(s), str(frac)]] = _value(rec.ops)
	out["draw_line_bar"] = bars
	out["screens"] = _screens()
	return out


## The DUO / SQUAD cases of team_info: [Game.team_match, rounds].
func _team_cases() -> Array:
	var me := {"slot": 0, "team": 0, "bot": false, "name": "ME"}
	return [
		[{"size": 2, "my_slot": 0, "online": true, "mode_id": "lonewolf", "roster": [me,
			{"slot": 1, "team": 0, "bot": false, "name": "ALPHA"}, {"slot": 2, "team": 1, "bot": true, "diff": 2},
			{"slot": 3, "team": 1, "bot": true, "diff": 2}]}, 3],
		[{"size": 2, "my_slot": 0, "online": true, "mode_id": "lonewolf", "roster": [me,
			{"slot": 1, "team": 0, "bot": true, "diff": 1}, {"slot": 2, "team": 1, "bot": false, "name": "VIPER"},
			{"slot": 3, "team": 1, "bot": true, "diff": 1}]}, 3],
		[{"size": 4, "my_slot": 1, "online": true, "mode_id": "lonewolf", "roster": [{"slot": 0, "team": 1, "bot": false},
			{"slot": 1, "team": 0, "bot": false, "name": "ME"}]}, 5],
		[{"size": 4, "my_slot": 0, "online": true, "mode_id": "lonewolf", "roster": [me]}, 5],
		[{"size": 2, "my_slot": 0, "online": false, "mode_id": "training", "roster": [me,
			{"slot": 1, "team": 0, "bot": true, "diff": 0}, {"slot": 2, "team": 1, "bot": true, "diff": 0}]}, 3],
		[{"size": 4, "my_slot": 0, "online": false, "mode_id": "lonewolf", "roster": [me,
			{"slot": 1, "team": 1, "bot": true, "diff": 2}, "not a dictionary"]}, 5],
		[{}, 3],
	]


## loading.gd _process_boot, frame by frame at `dt`: the mark covers the launch's first `mark_len`
## seconds (as run_tests.gd _boot_seconds counts it: launch time t >= LENGTH = the mark gone), the
## loads' progress at launch time t is `target`, the timeout counts launch time (real time).
## Per frame: the goal and the shown progress; the line's text when it changes; when the load
## counts as done (or timed out) and when the screen cuts away (Game.goto_login).
func _sim_boot(target: Callable, dt: float, mark_len: float) -> Dictionary:
	var L = _ld
	var t := 0.0
	var vis := 0.0
	var shown := 0.0
	var done := false
	var done_at := 0.0
	var goals := []
	var showns := []
	var texts := []
	var last_text := ""
	var ev := {"done_frame": -1, "timed_out": false, "leave_frame": -1}
	var k := 0
	while k < 3000:
		k += 1
		t += dt
		var mark_on := not (t >= mark_len)
		if not mark_on:
			vis += dt
		var goal: float = target.call(t)
		if not done:
			shown = L.boot_step(shown, goal, vis, dt)
			if L.boot_complete(shown, goal, vis):
				done = true
				done_at = vis
				ev["done_frame"] = k
			elif t > float(L.get("TIMEOUT_S")):
				done = true
				done_at = vis
				ev["done_frame"] = k
				ev["timed_out"] = true
		goals.append(goal)
		showns.append(shown)
		var text: String = L.boot_text(vis, shown, done)
		if text != last_text:
			texts.append([k, text])
			last_text = text
		if done and not mark_on and vis - done_at >= float(L.get("STATUS_S")):
			ev["leave_frame"] = k
			ev["leave_t"] = t
			ev["leave_vis"] = vis
			break
	ev["done_vis"] = done_at
	return {"dt": dt, "mark_len": mark_len, "events": ev, "texts": texts, "goal": goals, "shown": showns}


## loading.gd _process_match, frame by frame at `dt`: the arena scene loaded from `loaded_at` s
## (never when negative); the goal, the shown progress, the percent's text when it changes and the
## frame of the cut to the arena (Game.goto_arena).
func _sim_match(loaded_at: float, dt: float) -> Dictionary:
	var L = _ld
	var t := 0.0
	var shown := 0.0
	var goals := []
	var showns := []
	var texts := []
	var last_text := ""
	var leave := -1
	var k := 0
	while k < 3000:
		k += 1
		t += dt
		var loaded := loaded_at >= 0.0 and t >= loaded_at
		var goal := clampf(t / float(L.get("MATCH_MIN_S")), 0.0, 1.0) * (1.0 if loaded else 0.85)
		shown = L.step_progress(shown, goal, dt, 8.0)
		goals.append(goal)
		showns.append(shown)
		var text: String = L.pct_text(shown)
		if text != last_text:
			texts.append([k, text])
			last_text = text
		if (loaded and t >= float(L.get("MATCH_MIN_S"))) or t >= float(L.get("MATCH_MAX_S")):
			leave = k
			break
	return {"dt": dt, "loaded_at": loaded_at, "leave_frame": leave, "texts": texts, "goal": goals, "shown": showns}


## The boot screen (1280 x 720 and 1600 x 720) and the match card (1280 x 720, topic ROUNDS, tip 3,
## a bot match at the default settings) as _build_boot / _build_match make them.
func _screens() -> Dictionary:
	var d := {}
	for c: Array in [["boot", Vector2i(1280, 720)], ["boot", Vector2i(1600, 720)], ["match", Vector2i(1280, 720)]]:
		root.size = c[1]
		var s: Control = _ld_rec.new()
		s.set("rec_mode", c[0])
		s.set("rec_tip", 3)
		s.set("rec_topic", "rounds")
		root.add_child(s)
		d["%s %dx%d" % [c[0], c[1].x, c[1].y]] = _node(s)
		s.set_process(false)       # (no frame of its own: the match card would go on to the arena)
		s.queue_free()             # (after its deferred cutout call)
	root.size = Vector2i(1280, 720)
	return d


# ---------------------------------------------------------------- intro_sting.gd

## scripts/intro_sting.gd: the constants, mark_alpha, the mark play_over builds over a host, and
## scenes: a mark built (as play_over builds one) with the clock at start_us, then steps run on it,
## each kept with what it left.
func _intro_sting() -> Dictionary:
	var I = _intro
	var out := _head("scripts/intro_sting.gd: the studio mark at launch: its constants, mark_alpha, the layer and controls "
		+ "play_over and _ready build over a host (tree), and scenes of a mark built over a new host with the clock at "
		+ "start_us (the file's own code; only Time.get_ticks_usec is the scene's clock), each step [action, what it "
		+ "left: clock us, now(), the mark's modulate.a, done, IntroSting.playing(host), what skip() returned or null]: "
		+ "frame (the clock moves to us, then _process), clock (the clock alone), hold_at, skip, touch (pressed), mouse "
		+ "(Godot's button index, pressed), key (a key press), back (NOTIFICATION_WM_GO_BACK_REQUEST)",
		["scripts/intro_sting.gd", "scripts/ui.gd", "autoload/game.gd"])
	var consts := {}
	for n: String in ["FADE_IN", "HOLD_END", "LENGTH", "SKIP_AFTER", "LAYER_NAME", "MARK", "MARK_H", "MARK_Y"]:
		consts[n] = _value(I.get(n))
	out["constants"] = consts
	var alpha := []
	for t: float in [-0.5, 0.0, 0.001, 0.05, 0.1, 0.15, 0.2, 0.25, 0.2999999, 0.3, 0.3000001, 0.4, 0.6, 0.99, 0.9999999,
			1.0, 1.0000001, 1.1, 1.3, 2.0]:
		alpha.append([t, I.mark_alpha(t)])
	out["mark_alpha"] = alpha
	out["tree"] = _intro_tree()
	var scenes := {}
	scenes["60 fps"] = _intro_scene(2000000, [], 60.0)
	scenes["30 fps"] = _intro_scene(2000000, [], 30.0)
	scenes["a slow frame in the fade: 0.5 s more from frame 10"] = _intro_scene(2000000, [], 60.0, 10, 500000)
	scenes["a slow frame past the end: 1 s more from frame 40"] = _intro_scene(2000000, [], 60.0, 40, 1000000)
	scenes["a tap before the first frame"] = _intro_scene(1000000, [["skip"]])
	for tap: float in [0.0, 0.2, 0.3999, 0.4, 0.6, 0.9999, 1.0, 1.2, 1.35]:
		var at := 1016667 + roundi(tap * 1000000.0)
		scenes["a tap %s s after the first frame" % tap] = _intro_scene(1000000,
			[["frame", 1016667], ["clock", at], ["skip"], ["frame", at + 16667]])
	scenes["two taps"] = _intro_scene(1000000, [["frame", 1016667], ["clock", 1616667], ["skip"], ["skip"]])
	scenes["a tap while held at 0.6 s"] = _intro_scene(1000000, [["frame", 1016667], ["hold_at", 0.6], ["skip"]])
	scenes["a tap while held at 0.2 s"] = _intro_scene(1000000, [["frame", 1016667], ["hold_at", 0.2], ["skip"],
		["clock", 9000000], ["frame", 9016667]])
	for p: Array in [["a touch", ["touch", true]], ["a touch's release", ["touch", false]],
			["a left click", ["mouse", MOUSE_BUTTON_LEFT, true]], ["a right click", ["mouse", MOUSE_BUTTON_RIGHT, true]],
			["a left button's release", ["mouse", MOUSE_BUTTON_LEFT, false]], ["a wheel", ["mouse", MOUSE_BUTTON_WHEEL_UP, true]],
			["a key", ["key"]], ["back", ["back"]]]:
		for at_s: float in [0.2, 0.6, 1.1]:
			var at := 1016667 + roundi(at_s * 1000000.0)
			scenes["%s %s s after the first frame" % [p[0], at_s]] = _intro_scene(1000000,
				[["frame", 1016667], ["clock", at], p[1]])
	# shots_login.gd _intro_tour: frozen at its three shots' times, held past LENGTH, then let go.
	scenes["a tour's hold_at"] = _intro_scene(1000000, [["frame", 1016667], ["hold_at", -1.0], ["clock", 1100000],
		["hold_at", 0.12], ["frame", 1116667], ["hold_at", 0.6], ["frame", 1500000], ["hold_at", 1.1], ["frame", 6000000],
		["clock", 6000000], ["hold_at", -1.0]], 60.0)
	out["scenes"] = scenes
	return out


## play_over over a host in the tree (the game's own function; no automated run here: Game.autotest
## is ""): the host's children, the layer and the controls _ready builds as Godot made them.
func _intro_tree() -> Dictionary:
	var host := Control.new()
	host.name = "Host"
	root.add_child(host)
	var s: Control = _intro.play_over(host)
	if s == null:
		_fail("IntroSting.play_over gave no mark")
		host.queue_free()
		return {}
	s.set_process(false)
	s.set_process_input(false)
	var d := {"host_children": host.get_child_count(), "playing": _intro.playing(host),
		"layer": _node(host.get_node(String(_intro.get("LAYER_NAME"))))}
	host.queue_free()
	return d


## A mark from the recorder over a new host, built as play_over builds one (its lines are checked to
## be still in the file), the clock at `us`; [host, the mark]. Its frames are the scene's to run.
func _intro_over(us: int) -> Array:
	var host := Control.new()
	root.add_child(host)
	var layer := CanvasLayer.new()
	layer.name = String(_intro.get("LAYER_NAME"))
	layer.layer = 90
	var s = _intro_rec.new()
	s.rec_us = us
	s._host = host
	s._layer = layer
	layer.add_child(s)
	host.add_child(layer)
	s.set_process(false)
	s.set_process_input(false)
	return [host, s]


## A scene (see _intro_sting); with `run_fps`, after the steps frames at that rate from the clock
## the steps left (`jump_us` more from frame `jump_at` on: a slow frame) until the frame after the
## mark is done.
func _intro_scene(start_us: int, steps: Array, run_fps := 0.0, jump_at := 0, jump_us := 0) -> Dictionary:
	var hs := _intro_over(start_us)
	var host: Node = hs[0]
	var s = hs[1]
	var built := _intro_left(host, s, null)
	var out := []
	for st: Array in steps:
		out.append([st, _intro_do(host, s, st)])
	if run_fps > 0.0:
		var from: int = s.rec_us
		var done_at := -1
		var k := 0
		while k < 600 and (done_at < 0 or k <= done_at):
			k += 1
			var st := ["frame", from + roundi(k * 1000000.0 / run_fps) + (jump_us if jump_at > 0 and k >= jump_at else 0)]
			out.append([st, _intro_do(host, s, st)])
			if s.done and done_at < 0:
				done_at = k
		if done_at < 0:
			_fail("the studio mark never ended in a scene")
	host.queue_free()
	return {"start_us": start_us, "built": built, "steps": out}


## Runs one step on the mark `s` (over `host`); what it left (_intro_left).
func _intro_do(host: Node, s, st: Array) -> Array:
	var got: Variant = null
	match String(st[0]):
		"frame":
			s.rec_us = int(st[1])
			s._process(0.0)
		"clock":
			s.rec_us = int(st[1])
		"hold_at":
			s.hold_at(float(st[1]))
		"skip":
			got = s.skip()
		"touch":
			var e := InputEventScreenTouch.new()
			e.pressed = bool(st[1])
			e.position = Vector2(640, 360)
			s._input(e)
		"mouse":
			var e := InputEventMouseButton.new()
			e.button_index = int(st[1]) as MouseButton
			e.pressed = bool(st[2])
			e.position = Vector2(640, 360)
			s._input(e)
		"key":
			var e := InputEventKey.new()
			e.keycode = KEY_SPACE
			e.pressed = true
			s._input(e)
		"back":
			s.notification(Node.NOTIFICATION_WM_GO_BACK_REQUEST)
		_:
			_fail("a studio mark step the maker does not know: %s" % [st])
	return _intro_left(host, s, got)


## [clock us, now(), the mark's modulate.a, done, IntroSting.playing(host), `got`].
func _intro_left(host: Node, s, got: Variant) -> Array:
	var mark: TextureRect = s.get("_mark")
	return [s.rec_us, s.now(), mark.modulate.a, s.done, _intro.playing(host), got]


# ---------------------------------------------------------------- login.gd

## scripts/login.gd: the constants, the two documents with the values they name, and the guest
## login as _ready builds it (the screen's own code: a login.gd node in the tree), its popups as
## _open_doc and _confirm_quit add them. DeviceRestore.enabled() picks the guest note: the maker
## sets its cached `device` ("" off, a plausible id on) before each build; nothing goes online.
func _login_data() -> Dictionary:
	var L = _login
	var out := _head("scripts/login.gd: constants, privacy_sections and terms_sections (and the values they are made "
		+ "from), the guest login's tree as _ready builds it (DeviceRestore off: GUEST_NOTE; on: its note), the music it "
		+ "starts, the Terms of Use and Privacy Notice popups' trees (_open_doc) and the quit dialog's (_confirm_quit: "
		+ "LobbyDialogs.quit_popup); profile: the profile step (_open_profile with a name that is set and a key in place: "
		+ "nothing is made, nothing goes online), its tree (the ProfileStep) on two screens and with the restore copy on "
		+ "and the player ID made, the art of each profile picture and name card id, what create_profile writes, the "
		+ "RANDOM die's pixels, Tween's TRANS_BACK EASE_OUT, LineEdit's default theme, _update_id's dots stepped by 0.1 "
		+ "s, CONFIRM with an empty name (the hint, the field's shake stepped by 0.02 s) and WELCOME (its labels, then "
		+ "the tweens _welcome made stepped by 0.05 s: [s, the card's x, y and scale, the first fading part's alpha, the "
		+ "title's alpha and scale, the line's alpha])",
		["scripts/login.gd", "scripts/lobby_dialogs.gd", "scripts/ui.gd", "scripts/loading.gd", "scripts/cloud.gd",
			"scripts/server_api.gd", "scripts/net_direct.gd", "scripts/device_restore.gd", "scripts/net_chat.gd",
			"autoload/game.gd", "project.godot"])
	var consts := {}
	for n: String in ["GUEST_NOTE", "GUEST_NOTE_BACK", "NAME_HINT", "NAME_EMPTY", "PORTRAIT_CROP", "COL_W", "CARD", "BOX_H",
			"TILE", "BANNER_TILE"]:
		consts[n] = _value(L.get(n))
	out["constants"] = consts
	var cloud: GDScript = load("res://scripts/cloud.gd")
	var direct: GDScript = load("res://scripts/net_direct.gd")
	var server: GDScript = load("res://scripts/server_api.gd")
	var restore: GDScript = load("res://scripts/device_restore.gd")
	var chat: GDScript = load("res://scripts/net_chat.gd")
	out["context"] = {"Cloud.RELAY_URL": cloud.get("RELAY_URL"), "Cloud.RELAY_KEEP_DAYS": cloud.get("RELAY_KEEP_DAYS"),
		"Cloud.CARD_MAX_AGE_S": cloud.get("CARD_MAX_AGE_S"), "Cloud.REQUEST_MAX_AGE_S": cloud.get("REQUEST_MAX_AGE_S"),
		"NetDirect.STUN_SERVERS": _value(direct.get("STUN_SERVERS")), "ServerApi.BASE_URL": server.get("BASE_URL"),
		"DeviceRestore.MAX_AGE_MS": restore.get("MAX_AGE_MS"), "NetChat.HISTORY_MAX": chat.get("HISTORY_MAX"),
		"application/config/version": ProjectSettings.get_setting("application/config/version", "1.0")}
	out["privacy_sections"] = _value(L.privacy_sections())
	out["terms_sections"] = _value(L.terms_sections())
	var guest := {}
	var music := {}
	for c: Array in [[Vector2i(1280, 720), false], [Vector2i(1560, 720), false], [Vector2i(1280, 720), true]]:
		root.size = c[0]
		var s := _login_scene(bool(c[1]))
		var key := "%dx%d%s" % [c[0].x, c[0].y, ", restore on" if c[1] else ""]
		guest[key] = _node(s)
		var mp: AudioStreamPlayer = _audio.get("_music")
		music[key] = [mp.stream.resource_path.get_file().get_basename() if mp.stream else null, _audio.get("_music_db")]
		_login_gone(s)
	out["guest"] = guest
	out["music"] = music
	var docs := {}
	for c: Array in [["privacy", Vector2i(1280, 720)], ["terms", Vector2i(1280, 720)], ["privacy", Vector2i(1024, 768)],
			["terms", Vector2i(1560, 720)]]:
		root.size = c[1]
		var s := _login_scene(false)
		if c[0] == "privacy":
			s.call("_open_doc", "PRIVACY NOTICE", L.privacy_sections())
		else:
			s.call("_open_doc", "TERMS OF USE", L.terms_sections())
		var m: Control = s.get("_modal")
		docs["%s %dx%d" % [c[0], c[1].x, c[1].y]] = {"modal": _node(m) if m else null, "index": m.get_index() if m else -1,
			"children": s.get_child_count(), "fade_last": s.get_child(s.get_child_count() - 1).name == "Fade"}
		_login_gone(s)
	out["docs"] = docs
	root.size = Vector2i(1280, 720)
	var q := _login_scene(false)
	q.call("_confirm_quit")
	var qm: Control = q.get("_modal")
	out["quit"] = {"modal": _node(qm) if qm else null, "index": qm.get_index() if qm else -1, "children": q.get_child_count(),
		"fade_last": q.get_child(q.get_child_count() - 1).name == "Fade"}
	_login_gone(q)
	root.size = Vector2i(1280, 720)
	out["profile"] = _login_profile()
	root.size = Vector2i(1280, 720)
	return out


const PLAYER_ID := "9f86d081884c7d659a2feaa0c55ad015"


## The profile step (login.gd's second half) with a name that is set (no random one) and a key in place (so
## prepare_identity makes none and nothing goes online): the tree _open_profile builds (the ProfileStep, and where it
## sits among the screen's children), the art each id gives, what create_profile writes, the die, the dots, the
## shake, the easing, LineEdit's default theme and WELCOME (its labels, then its tweens stepped by custom_step).
func _login_profile() -> Dictionary:
	var L = _login
	var GS: GDScript = _game.get_script()
	var cloud: Object = _game.cloud_service()
	var saved_profile: Dictionary = (_game.get("profile") as Dictionary).duplicate(true)
	var saved_key: Variant = cloud.get("_key")
	var saved_id: String = cloud.get("my_id")
	cloud.set("_key", CryptoKey.new())
	var out := {}
	out["game"] = {"NAME_MAX": GS.get("NAME_MAX"), "BANNERS": _value(GS.get("BANNERS")),
		"AVATAR_ART": _value(GS.get("AVATAR_ART")), "avatar_ids": _value(_game.avatar_ids()),
		"DEFAULT_PROFILE.avatar": (GS.get("DEFAULT_PROFILE") as Dictionary).avatar,
		"DEFAULT_PROFILE.banner": (GS.get("DEFAULT_PROFILE") as Dictionary).banner}
	var trees := {}
	for c: Array in [[Vector2i(1280, 720), false, ""], [Vector2i(1560, 720), false, ""], [Vector2i(1280, 720), true, PLAYER_ID]]:
		root.size = c[0]
		_login_profile_of("NEO WOLF 7")
		cloud.set("my_id", c[2])
		var s := _login_scene(bool(c[1]))
		s.call("_open_profile")
		var pu: Control = s.get("_profile_ui")
		var key := "%dx%d%s" % [c[0].x, c[0].y, ", restore on, the player ID made" if c[1] else ""]
		trees[key] = {"profile_ui": _node(pu), "index": pu.get_index(), "children": s.get_child_count(),
			"fade_last": s.get_child(s.get_child_count() - 1).name == "Fade", "step": s.get("_step"),
			"guest_visible": (s.get("_guest_ui") as Control).visible}
		_login_gone(s)
	out["trees"] = trees
	root.size = Vector2i(1280, 720)
	cloud.set("my_id", "")
	var art := {}
	for id: String in _game.avatar_ids():
		art["avatar " + id] = _value(L.avatar_texture(id))
	art["avatar nope"] = _value(L.avatar_texture("nope"))
	for id: String in GS.get("BANNERS"):
		art["banner " + id] = _value(L.banner_texture(id))
	art["banner nope"] = _value(L.banner_texture("nope"))
	out["art"] = art
	var made := []
	for c: Array in [["  ?! ", "dragon", "gold"], ["x".repeat(30), "royal", "hive"], ["  neo wolf-7 ", "shadow", "scope"],
			["Jos\u00e9 M\u00fcller", "emblem", "default"], ["", "night_mask", "aurora"]]:
		_login_profile_of("OLD NAME")
		(_game.get("profile") as Dictionary).name_set = false
		L.create_profile(c[0], c[1], c[2])
		var q: Dictionary = _game.get("profile")
		made.append({"name": c[0], "avatar": c[1], "banner": c[2], "profile": {"name": q.name, "avatar": q.avatar,
			"banner": q.banner, "name_set": q.name_set, "guest_ok": q.guest_ok, "created": int(q.get("created", 0)) > 0}})
	out["create_profile"] = made
	var die: Texture2D = L._dice_texture()
	var img := die.get_image()
	out["dice"] = {"size": [img.get_width(), img.get_height()], "format": img.get_format(), "rgba": Array(img.get_data())}
	var ease := []
	for i in 21:
		var t := i / 20.0
		ease.append([t, Tween.interpolate_value(0.0, 1.0, t, 1.0, Tween.TRANS_BACK, Tween.EASE_OUT)])
	out["back_out"] = ease
	var le := LineEdit.new()
	root.add_child(le)
	var le_colors := {}
	for n: String in ["font_color", "font_uneditable_color", "font_placeholder_color", "font_selected_color",
			"selection_color", "caret_color", "font_outline_color", "clear_button_color", "clear_button_color_pressed"]:
		le_colors[n] = _value(le.get_theme_color(n))
	var le_boxes := {}
	for n: String in ["normal", "focus", "read_only"]:
		le_boxes[n] = _resource(le.get_theme_stylebox(n)) if le.has_theme_stylebox(n) else null
	var le_consts := {}
	for n: String in ["minimum_character_width", "outline_size", "caret_width"]:
		le_consts[n] = le.get_theme_constant(n)
	out["line_edit_theme"] = {"colors": le_colors, "styles": le_boxes, "constants": le_consts,
		"font_size": le.get_theme_font_size("font_size"), "editable": le.editable, "select_all_on_focus": le.select_all_on_focus,
		"virtual_keyboard_enabled": le.virtual_keyboard_enabled, "virtual_keyboard_show_on_focus": le.virtual_keyboard_show_on_focus}
	le.free()
	# _update_id while the key is being made: "CREATING" and 1 to 3 dots by _id_t (the build's own call first)
	_login_profile_of("NEO WOLF 7")
	var s := _login_scene(false)
	s.call("_open_profile")
	var dots := [[0.0, (s.get("_id_value") as Label).text, (s.get("_id_note") as Label).text, (s.get("_card_id") as Label).text]]
	var at := 0.0
	for i in 12:
		s.call("_update_id", 0.1)
		at += 0.1
		dots.append([at, (s.get("_id_value") as Label).text])
	out["dots"] = dots
	# CONFIRM with an empty name: the hint, and the field's shake (position.x from where it was, stepped by 0.02 s)
	var field: LineEdit = s.get("_name_field")
	var hint: Label = s.get("_name_hint")
	field.text = " ?! "
	var x0 := field.position.x
	var before := get_processed_tweens()
	s.call("_confirm")
	var shake := []
	for t in get_processed_tweens():
		if not before.has(t):
			shake.append(t)
	var xs := []
	at = 0.0
	for i in 12:
		for t: Tween in shake:
			if t.is_valid():
				t.custom_step(0.02)
		at += 0.02
		xs.append([at, field.position.x - x0])
	out["empty_name"] = {"step": s.get("_step"), "hint": _node(hint), "shake": xs, "tweens": shake.size()}
	field.text = "NEO"
	s.call("_refresh")
	out["empty_name"]["hint_after_refresh"] = _node(hint)
	# WELCOME: its labels as _welcome adds them, then every tween it made stepped by 0.05 s up to 1.65 s (the cut
	# to the lobby comes at 1.7 s: those tweens are killed before it)
	field.text = "NEO WOLF 7"
	before = get_processed_tweens()
	s.call("_welcome")
	var mine := []
	for t in get_processed_tweens():
		if not before.has(t):
			mine.append(t)
	var box: Control = s.get("_box")
	var card: Control = s.get("_card")
	var hi := box.find_child("Welcome", false, false) as Control
	var ready_l := box.get_child(box.get_child_count() - 1) as Control
	var fading: Array = s.get("_fading")
	var w := {"step": s.get("_step"), "editable": field.editable, "box_size": _value(box.size),
		"card_from": _value(card.position), "welcome": _node(hi), "line": _node(ready_l), "tweens": mine.size(),
		"fading": fading.size()}
	var frames := []
	at = 0.0
	for i in 33:
		for t: Tween in mine:
			if t.is_valid():
				t.custom_step(0.05)
		at += 0.05
		frames.append([at, card.position.x, card.position.y, card.scale.x, (fading[0] as Control).modulate.a,
			hi.modulate.a, hi.scale.x, ready_l.modulate.a])
	for t: Tween in mine:
		if t.is_valid():
			t.kill()
	w["frames"] = frames
	out["welcome"] = w
	_login_gone(s)
	_game.set("profile", saved_profile)
	cloud.set("_key", saved_key)
	cloud.set("my_id", saved_id)
	return out


## Game.profile as a new install's with the name `n`, set (name_set: no random name in the field).
func _login_profile_of(n: String) -> void:
	var p: Dictionary = (_game.get_script().get("DEFAULT_PROFILE") as Dictionary).duplicate(true)
	p.name = n
	p.name_set = true
	_game.set("profile", p)


## scenes/login.tscn in the tree (its root is login.gd: its _ready builds the screen), DeviceRestore
## on or off.
func _login_scene(restore_on: bool) -> Control:
	var restore: Object = _game.cloud_service().get("restore")
	restore.set("device", "0123456789abcdef" if restore_on else "")
	var s: Control = (load("res://scenes/login.tscn") as PackedScene).instantiate()
	root.add_child(s)
	s.set_process(false)
	return s


func _login_gone(s: Control) -> void:
	var restore: Object = _game.cloud_service().get("restore")
	restore.set("device", "?")
	s.queue_free()             # (after its deferred cutout call)


# ---------------------------------------------------------------- keyboard_lift.gd

## The autoload Keyboard (scripts/keyboard_lift.gd) as the game has it: its constants, the layer and the bar
## _ready built (the OK button tapped once for its sound, with no field: submit drops), its static rules for
## given fields, scenes of the autoload itself with fields in a host under the root, and _draw_text's drawing.
func _keyboard() -> Dictionary:
	var K = _kb
	var out := _head("scripts/keyboard_lift.gd: the typing bar on top of the phone's keyboard (the autoload Keyboard): its "
		+ "constants; the autoload's tree as _ready builds it (its layer, process mode and the bar: KbBar with KbText and "
		+ "KbOk; KbOk tapped once for its sound) and whether it processes; bar_top [kb_px, canvas_h, window_h, top]; "
		+ "action_for [name, meta kb_action or null, caption]; types_text [class, editable, meta no_kb_bar, result]; "
		+ "shown_text [text, secret, shown]; scenes {name, window, field, metas, steps}, in order on the autoload itself (each "
		+ "one starts with what the one before left; its _on_focus through the viewport's "
		+ "gui_focus_changed) with a LineEdit \"field\" (the scene's name and metas), a LineEdit ChatField (\"field2\") and "
		+ "a Button Other (focus_mode ALL) in a host under the root of the scene's window size, each step [step, what it "
		+ "left: the bar's visible, position and size, OK's text, the field's focus, which field the bar serves, _seen, "
		+ "processing, the texts the field submitted]: focus / field2 / other (grab_focus), release (the field's "
		+ "release_focus), kb h (fake_height = h), process (_process(0.0)), text s (the field's text, its caret at the "
		+ "end), submit, ok (KbOk pressed), remove (the field taken out of the tree), editable b; draw_text: the file's "
		+ "own _draw_text with its text_box a recorder of the given size and its clock at ms, for a LineEdit of the "
		+ "given text, caret_column, secret and placeholder (or none), with the bold font's ascent and descent at 26 px "
		+ "and the width of the shown text before the caret",
		["scripts/keyboard_lift.gd", "scripts/ui.gd"])
	var kb: Node = root.get_node_or_null("Keyboard")
	if kb == null or kb.get_script() != K:
		_fail("the autoload Keyboard is not scripts/keyboard_lift.gd")
		return out
	K.set("fake_height", -1)
	kb.call("_drop")
	var consts := {}
	for n: String in ["BAR_H", "LAYER"]:
		consts[n] = _value(K.get(n))
	consts["fake_height"] = K.get("fake_height")
	out["constants"] = consts
	var tree := _node(kb)
	_add_sounds(kb, tree)
	out["autoload"] = {"tree": tree, "processing": kb.is_processing()}
	var tops := []
	for c: Array in [[300, 720.0, 720.0], [1080, 720.0, 1440.0], [540, 720.0, 1080.0], [330, 720.0, 720.0], [0, 720.0, 720.0],
			[400, 960.0, 768.0], [700, 720.0, 1080.0], [1, 720.0, 1080.0], [863, 720.0, 1080.0], [300, 720.0, 0.0],
			[300, 720.0, 0.5], [2000, 720.0, 1080.0]]:
		tops.append([c[0], c[1], c[2], K.bar_top(c[0], c[1], c[2])])
	out["bar_top"] = tops
	var actions := []
	for c: Array in [["ChatField", null], ["RoomName", null], ["RoomName", "DONE"], ["ChatField", "OK"], ["WithdrawUpi", "OK"],
			["NameField", null], ["ChatField", ""]]:
		var le := LineEdit.new()
		le.name = c[0]
		if c[1] != null:
			le.set_meta("kb_action", c[1])
		actions.append([c[0], c[1], K.action_for(le)])
		le.free()
	out["action_for"] = actions
	var types := []
	for c: Array in [["LineEdit", true, false], ["LineEdit", false, false], ["LineEdit", true, true], ["LineEdit", false, true],
			["Button", true, false], ["Control", true, false]]:
		var n: Control
		if c[0] == "LineEdit":
			n = LineEdit.new()
			(n as LineEdit).editable = c[1]
		elif c[0] == "Button":
			n = Button.new()
		else:
			n = Control.new()
		if c[2]:
			n.set_meta("no_kb_bar", true)
		types.append([c[0], c[1], c[2], K.types_text(n)])
		n.free()
	types.append([null, false, false, K.types_text(null)])
	out["types_text"] = types
	var shown := []
	for c: Array in [["", false], ["HELLO", false], ["1234", true], ["", true], ["wolf.player@okbank", false],
			["h\u00e9llo w\u00f6rld", true], ["a\U01F600b", true], ["a\U01F600b", false], ["  two  ", true]]:
		var le := LineEdit.new()
		le.text = c[0]
		le.secret = c[1]
		shown.append([c[0], c[1], K.shown_text(le)])
		le.free()
	out["shown_text"] = shown
	# The scenes run in this order on the one autoload, each starting with what the one before left (the bar keeps
	# its place, size and caption from field to field, as in the game): a list, since a dictionary's keys are sorted.
	var scenes := []
	for sc: Array in [
			["ui3_unit _keyboard", Vector2i(1280, 720), "RoomName", {"kb_action": "DONE"}, [["focus"], ["kb", 0],
				["process"], ["kb", 300], ["process"], ["text", "HELLO"], ["submit"], ["focus"], ["process"], ["kb", 0],
				["process"]]],
			["a chat goes on (kb_keep), SEND", Vector2i(1280, 720), "ChatField", {"kb_keep": true}, [["focus"],
				["kb", 330], ["process"], ["text", "SEE YOU IN THE ROOM"], ["submit"], ["process"], ["text", "GG"],
				["ok"], ["process"], ["kb", 0], ["process"], ["process"]]],
			["the keyboard comes up late, then moves", Vector2i(1280, 720), "NameField", {}, [["kb", 0], ["focus"],
				["process"], ["process"], ["kb", 280], ["process"], ["kb", 300], ["process"], ["kb", 0], ["process"],
				["process"]]],
			["another control takes the focus", Vector2i(1280, 720), "Field", {}, [["focus"], ["kb", 300], ["process"],
				["other"], ["process"]]],
			["another field takes the focus", Vector2i(1280, 720), "Field", {}, [["focus"], ["kb", 300], ["process"],
				["field2"], ["process"], ["focus"], ["process"]]],
			["the page releases the field", Vector2i(1280, 720), "Field", {}, [["focus"], ["kb", 300], ["process"],
				["release"], ["process"]]],
			["the field leaves the tree", Vector2i(1280, 720), "Field", {}, [["focus"], ["kb", 300], ["process"],
				["remove"], ["process"]]],
			["a field that is not editable", Vector2i(1280, 720), "Field", {}, [["editable", false], ["focus"],
				["kb", 300], ["process"]]],
			["a field marked no_kb_bar", Vector2i(1280, 720), "Field", {"no_kb_bar": true}, [["focus"], ["kb", 300],
				["process"]]],
			["OK on the bar (the UPI ID)", Vector2i(1280, 720), "WithdrawUpi", {"kb_action": "OK"}, [["focus"],
				["text", "wolf.player@okbank"], ["kb", 330], ["process"], ["ok"], ["process"]]],
			["submit with no field", Vector2i(1280, 720), "Field", {}, [["submit"], ["kb", 300], ["process"]]],
			["a 2400 x 1080 screen", Vector2i(2400, 1080), "Field", {}, [["focus"], ["kb", 300], ["process"]]],
			["a 1024 x 768 screen", Vector2i(1024, 768), "Field", {}, [["focus"], ["kb", 300], ["process"]]]]:
		scenes.append({"name": sc[0], "window": _value(sc[1]), "field": sc[2], "metas": sc[3],
			"steps": _kb_scene(kb, sc[1], sc[2], sc[3], sc[4])})
	out["scenes"] = scenes
	out["draw_text"] = _kb_draws()
	K.set("fake_height", -1)
	kb.call("_drop")
	root.size = Vector2i(1280, 720)
	return out


## One scene on the autoload (see _keyboard's "what"): the window `screen`, the field named `fname` with `metas`.
func _kb_scene(kb: Node, screen: Vector2i, fname: String, metas: Dictionary, steps: Array) -> Array:
	var K = _kb
	root.size = screen
	K.set("fake_height", -1)
	kb.call("_drop")
	var host := Control.new()
	host.name = "KbHost"
	root.add_child(host)
	host.size = root.get_visible_rect().size
	var le := LineEdit.new()
	le.name = fname
	for m: String in metas:
		le.set_meta(m, metas[m])
	host.add_child(le)
	var le2 := LineEdit.new()
	le2.name = "ChatField"
	host.add_child(le2)
	var other := Button.new()
	other.name = "Other"
	other.focus_mode = Control.FOCUS_ALL
	host.add_child(other)
	var subs := []
	le.text_submitted.connect(func(t: String) -> void: subs.append(t))
	var out := []
	for st: Array in steps:
		match String(st[0]):
			"focus":
				le.grab_focus()
			"field2":
				le2.grab_focus()
			"other":
				other.grab_focus()
			"release":
				le.release_focus()
			"kb":
				K.set("fake_height", int(st[1]))
			"process":
				kb.call("_process", 0.0)
			"text":
				le.text = String(st[1])
				le.caret_column = le.text.length()
			"submit":
				kb.call("submit")
			"ok":
				(kb.get("ok") as Button).pressed.emit()
			"remove":
				host.remove_child(le)
			"editable":
				le.editable = bool(st[1])
			_:
				_fail("keyboard scene: no step " + String(st[0]))
		out.append([st, _kb_state(kb, le, le2, subs)])
	K.set("fake_height", -1)
	kb.call("_drop")
	if not le.is_inside_tree():
		le.free()
	host.free()
	root.size = Vector2i(1280, 720)
	return out


func _kb_state(kb: Node, le: LineEdit, le2: LineEdit, subs: Array) -> Dictionary:
	var bar: Control = kb.get("bar")
	var f: Variant = kb.get("field")
	var which := "none"
	if f == le:
		which = "field"
	elif f == le2:
		which = "field2"
	elif f != null:
		which = "other"
	return {"visible": bar.visible, "position": _value(bar.position), "size": _value(bar.size),
		"ok": (kb.get("ok") as Button).text, "focus": le.is_inside_tree() and le.has_focus(), "field": which,
		"seen": kb.get("_seen"), "processing": kb.is_processing(), "submitted": subs.duplicate()}


## _draw_text (the file's own, through the recorder) for given fields: [box size, text, caret_column, secret,
## placeholder, clock ms] -> what it drew; and once with no field.
func _kb_draws() -> Dictionary:
	var K = _kb
	var font: Font = _ui.font("bold")
	var out := {"font": {"kind": "bold", "size": 26, "ascent": font.get_ascent(26), "descent": font.get_descent(26)}}
	var long := "THE QUICK BROWN WOLF RUNS PAST THE OLD WAREHOUSE AND INTO THE ZONE WHILE THE STORM CLOSES IN ON THE LAST TEAM"
	var cases := [["HELLO", 5, false, "", 0], ["HELLO", 5, false, "", 599], ["HELLO", 5, false, "", 600],
		["HELLO", 5, false, "", 1500], ["HELLO", 2, false, "", 0], ["HELLO", 0, false, "", 0], ["", 0, false, "YOUR NAME", 0],
		["", 0, false, "", 0], ["1234", 4, true, "", 0], [long, long.length(), false, "", 0], [long, 10, false, "", 0],
		["wolf.player@okbank", 18, false, "UPI ID", 300], ["a\U01F600b", 3, true, "", 0], ["a\U01F600b", 2, false, "", 0]]
	var draws := []
	for size: Vector2 in [Vector2(1068, 56), Vector2(1388, 56)]:
		for c: Array in cases:
			var le := LineEdit.new()
			le.text = c[0]
			le.caret_column = c[1]
			le.secret = c[2]
			le.placeholder_text = c[3]
			var box := Rec.new()
			box.size = size
			var r: Node = _kb_rec.new()
			r.set("rec_box", box)
			r.set("rec_ms", c[4])
			r.set("field", le)
			r.call("rec_draw_text")
			var t: String = K.shown_text(le)
			var caret := clampi(le.caret_column, 0, t.length())
			draws.append({"size": _value(size), "text": c[0], "caret_column": c[1], "secret": c[2], "placeholder": c[3],
				"ms": c[4], "before": font.get_string_size(t.substr(0, caret), HORIZONTAL_ALIGNMENT_LEFT, -1, 26).x,
				"ops": _value(box.ops)})
			r.free()
			le.free()
	var none := Rec.new()
	none.size = Vector2(1068, 56)
	var rn: Node = _kb_rec.new()
	rn.set("rec_box", none)
	rn.call("rec_draw_text")
	draws.append({"size": _value(none.size), "field": null, "ops": _value(none.ops)})
	rn.free()
	out["cases"] = draws
	return out


# ---------------------------------------------------------------- settings_panel.gd

## scripts/settings_panel.gd, the first two of its three commits (the panel, DISPLAY and VIBRATION; then _settings_pages:
## SENSITIVITY, CONTROLS, SOUND, HUD, INFORMATION, HIT FEEDBACK): the constants (every page's), the settings the panel is built over, _fps_note, the graphics row's note, pressed
## segments and colours as _refresh_graphics leaves them, the panel's tree (_ready, then _show_tab) on DISPLAY and
## on VIBRATION, the questions (_ask: RESET's and EXTREME's), open_doc's page and ui.gd's page drawing. An automated
## run (Game.autotest "unit": AUTO graphics guesses and measures nothing), the settings a new install's with the
## fixed ones (run_tests.gd _test_settings_panel), the player "NEO WOLF 7".
func _settings() -> Dictionary:
	var S = _sp
	var GS: GDScript = _game.get_script()
	var out := _head("scripts/settings_panel.gd (parts 1 and 2 of 3: the panel and every page but ONLINE and ACCOUNT): its constants, the settings it is "
		+ "built over (DEFAULT_SETTINGS' keys, GRAPHICS_NAMES, FPS_OPTIONS, the frame rates this run's screen offers), "
		+ "_fps_note for given rates, the graphics row (its note, the pressed segment, each segment's font colour, the "
		+ "framed picture) for AUTO measuring, AUTO done and each level picked, the panel's tree (_ready, then _show_tab) "
		+ "on DISPLAY and on VIBRATION, the questions RESET (on DISPLAY) and EXTREME open (_ask: the node Confirm), "
		+ "open_doc's page with the Privacy Notice (the node Sheet), and ui.gd's drawing of a side tab that is on "
		+ "(draw_tab_selected), of a full page's backdrop (draw_page_bg) and its glow (radial_glow: its pixels' SHA-256 "
		+ "and a few of them). Its second commit's pages (SENSITIVITY, CONTROLS, SOUND, HUD, INFORMATION, HIT FEEDBACK): what "
		+ "they read from other classes (pages_context), the panel's tree on each and on HUD in a match (page_trees; HIT "
		+ "FEEDBACK's 3D view on its own: outline_view), each preview row's picture and text for given values (preview: "
		+ "preview_info and the text under the picture), the preview's drawing (preview_draws: _draw_preview with its live "
		+ "preview, the widths of the strings drawn; the HUD's own drawing it calls as calls) and the HUD tile's "
		+ "(hud_tile_draw). An automated run (Game.autotest \"unit\"), the settings a new install's with FIXED_SETTINGS, the "
		+ "player NEO WOLF 7",
		["scripts/settings_panel.gd", "scripts/ui.gd", "scripts/login.gd", "autoload/game.gd", "scripts/hud_hits.gd",
			"scripts/character_model.gd", "scripts/weapons.gd", "scripts/player.gd", "scripts/hud.gd", "scripts/voice_buttons.gd"])
	var consts := {}
	for n: String in ["SAVE_DELAY_S", "GRAPHICS_NOTES", "TABS", "MENU", "LOBBY_ONLY", "TAB_KEYS", "PREVIEW_TABS", "SCENE_KEYS",
			"NOT_SHOWN", "INFO_PIC", "GRAPHICS_CHOICES", "MINIMAP_NAMES", "MINIMAP_NOTES", "JOYSTICK_NAMES", "JOYSTICK_NOTES",
			"VIBRATION_ROWS", "PRECISION_NAMES", "PRECISION_NOTES", "LEFT_FIRE_NAMES", "LEFT_FIRE_NOTES", "RUN_MODE_NAMES",
			"RUN_MODE_NOTES", "FREELOOK_NOTES", "LEFT_FIRE_VALUES", "FREELOOK_OFF_NOTE", "SENS_ROWS", "PRESET_NAMES",
			"SENS_PRESETS", "MENU_W", "PIC_DIR", "SPOTS", "COLUMN_BG", "ROW_BG", "SEG_OFF", "SUBBAR_BG", "SUBTAB_ON",
			"LIVE_LOOP", "LIVE_HITS"]:
		consts[n] = _value(S.get(n))
	out["constants"] = consts
	var saved: Dictionary = (_game.get("settings") as Dictionary).duplicate(true)
	var saved_profile: Dictionary = (_game.get("profile") as Dictionary).duplicate(true)
	var saved_at: String = _game.get("autotest")
	var saved_pending: bool = _game.get("auto_graphics_pending")
	_game.set("autotest", "unit")
	var fresh: Dictionary = (GS.get("DEFAULT_SETTINGS") as Dictionary).duplicate(true)
	fresh.merge(GS.get("FIXED_SETTINGS"), true)
	_game.set("settings", fresh.duplicate(true))
	_game.set("auto_graphics_pending", false)
	_login_profile_of("NEO WOLF 7")
	out["context"] = {"DEFAULT_SETTINGS": _value(GS.get("DEFAULT_SETTINGS")), "FIXED_SETTINGS": _value(GS.get("FIXED_SETTINGS")),
		"GRAPHICS_NAMES": _value(GS.get("GRAPHICS_NAMES")), "FPS_OPTIONS": _value(GS.get("FPS_OPTIONS")),
		"VIBRATE_KEYS": _value(GS.get("VIBRATE_KEYS")), "screen_get_refresh_rate": DisplayServer.screen_get_refresh_rate(),
		"fps_choices": _value(_game.fps_choices())}
	# The panel on DISPLAY, then on VIBRATION (IN-MATCH's sub-tabs over it).
	root.size = Vector2i(1280, 720)
	var p = _settings_panel()
	p._show_tab(0)
	var trees := {"display 1280x720": _node(p)}
	var notes := {}
	for r: Array in [[30, 60], [30, 60, 90], [30, 60, 90, 120]]:
		notes[JSON.stringify(r)] = p._fps_note(r)
	out["fps_note"] = notes
	var rows := {}
	for c: Array in [["auto measuring", true, true, 1], ["auto picked", true, false, 2], ["LOW", false, false, 0],
			["MEDIUM", false, false, 1], ["HIGH", false, false, 2], ["EXTREME", false, false, 3]]:
		_game.settings.graphics_auto = c[1]
		_game.set("auto_graphics_pending", c[2])
		_game.settings.graphics = c[3]
		p._refresh_graphics()
		var seg: Node = p.get("_graphics_seg")
		var tiles: Node = p.get("_graphics_tiles")
		var pressed := []
		var colours := []
		for b: Button in seg.get_children():
			pressed.append(b.button_pressed)
			colours.append(_value(b.get_theme_color("font_color")))
		var framed := []
		for t: Button in tiles.get_children():
			framed.append(t.button_pressed)
		rows[c[0]] = {"graphics_auto": c[1], "auto_graphics_pending": c[2], "graphics": c[3],
			"note": (p.get("_graphics_note") as Label).text, "pressed": pressed, "font_color": colours, "tiles_pressed": framed}
	out["graphics_row"] = rows
	_game.set("settings", fresh.duplicate(true))
	_game.set("auto_graphics_pending", false)
	p._show_tab(7)
	trees["vibration 1280x720"] = _node(p)
	p.queue_free()
	out["trees"] = trees
	# The questions: RESET on DISPLAY, then EXTREME (each a new Confirm over the panel), and open_doc's page.
	_game.set("settings", fresh.duplicate(true))
	var q = _settings_panel()
	q._show_tab(0)
	q._ask_reset()
	var asks := {"reset DISPLAY": _node(q.get_node("Confirm"))}
	q._close_ask()
	q._on_graphics(4)
	asks["EXTREME"] = _node(q.get_node("Confirm"))
	out["confirm"] = asks
	q._close_ask()
	q.open_doc("PRIVACY NOTICE", _login.privacy_sections())
	out["sheet"] = _node(q.get_node("Sheet"))
	q.queue_free()
	# ui.gd's own drawing of the panel's backdrop and of a side tab that is on (its size in the column).
	var bg := Rec.new()
	bg.size = Vector2(1280, 720)
	_page_rec.rec_draw_page_bg(bg, bg.size)
	var tab := Rec.new()
	tab.size = Vector2(194, 58)
	_page_rec.rec_draw_tab_selected(tab, tab.size)
	out["draw"] = {"draw_page_bg 1280x720": _value(bg.ops), "draw_tab_selected 194x58": _value(tab.ops)}
	# radial_glow's pixels (the GradientTexture2D's Image: RGBA8, rows top to bottom): their SHA-256 and a few.
	var glow: Texture2D = _ui.radial_glow(Color(0.85, 0.45, 0.25, 0.14))
	var img := glow.get_image()
	var hc := HashingContext.new()
	hc.start(HashingContext.HASH_SHA256)
	hc.update(img.get_data())
	var samples := []
	for xy: Vector2i in [Vector2i(0, 0), Vector2i(64, 64), Vector2i(63, 63), Vector2i(96, 64), Vector2i(64, 20), Vector2i(127, 64), Vector2i(110, 30)]:
		samples.append([xy.x, xy.y, img.get_pixel(xy.x, xy.y).to_html(true)])
	out["radial_glow"] = {"size": [img.get_width(), img.get_height()], "format": img.get_format(),
		"sha256": hc.finish().hex_encode(), "pixels": samples}
	(_ui.get("_glows") as Dictionary).clear()     # (ui.gd's cache: its texture would outlive the run)
	_settings_pages(out, fresh)
	_game.set("settings", saved)
	_game.set("profile", saved_profile)
	_game.set("autotest", saved_at)
	_game.set("auto_graphics_pending", saved_pending)
	return out


## A SettingsPanel in the tree (its _ready builds the panel and opens HUD, as the game's).
func _settings_panel() -> Control:
	var p: Control = _sp.new()
	root.add_child(p)
	return p


# ---------------------------------------------------------------- settings_panel.gd: its second commit's pages

## The setting a preview row shows where the row's id is not the setting's own name.
const PREVIEW_ROW_KEYS := {"aim": "aim_precision", "joystick": "dynamic_joystick"}
## The values each preview row's picture and text are recorded for; a row not named here: true and false for an
## on / off setting, else its default.
const PREVIEW_VALUES := {
	"aim_precision": [0, 1, 2, 7, -1], "left_fire": [2, 0, 1, 9], "dynamic_joystick": [true, false], "run_mode": [0, 1, 2, -3, 5],
	"outline_color": [0, 1, 2, 3, 4, 9, -2], "hit_marker_color": [0, 1, 2, 3, 4, 9, -2], "headshot_color": [0, 1, 2, 3, 4, 9, -2],
	"damage_color": [0, 1, 2, 3, 4, 9, -2], "damage_style": [0, 1, 4],
}
## The preview's drawings recorded: [page, row selected, settings over the defaults, the live preview's clock (_live_t)].
const PREVIEW_DRAWS := [
	[1, "sens_general", {}, 0.0], [1, "sens_reddot", {}, 0.0], [1, "sens_2x", {}, 0.0], [1, "sens_sniper", {}, 0.0],
	[1, "sens_freelook", {}, 0.0], [1, "sens_freelook", {"freelook_button": true}, 0.0],
	[2, "aim", {}, 0.0], [2, "left_fire", {}, 0.0], [2, "hold_fire_scope", {}, 0.0], [2, "switch_button", {}, 0.0],
	[2, "reload_button", {"reload_button": false}, 0.0], [2, "reload_on_crosshair", {}, 0.0], [2, "freelook_button", {}, 0.0],
	[2, "freelook_button", {"freelook_button": true}, 0.0], [2, "wall_quick", {}, 0.0], [2, "joystick", {}, 0.0],
	[2, "joystick", {"dynamic_joystick": false}, 0.0], [2, "run_mode", {"run_mode": 0}, 0.0], [2, "run_mode", {"run_mode": 1}, 0.0],
	[2, "run_mode", {}, 0.0],
	[8, "dynamic_crosshair", {}, 0.0], [8, "gunshot_alerts", {}, 0.0], [8, "gunshot_alerts", {"gunshot_alerts": false}, 0.0],
	[8, "kill_badges", {}, 0.0],
	[9, "enemy_outline", {}, 0.0], [9, "hit_marker", {}, 0.05], [9, "hit_marker", {}, 0.95], [9, "hit_marker", {}, 1.6],
	[9, "hit_marker", {"hit_marker": false}, 1.6], [9, "hit_ring", {"hit_ring": true}, 0.2], [9, "damage_numbers", {}, 0.35],
	[9, "damage_numbers", {}, 2.5], [9, "damage_style", {"damage_style": 1}, 0.5], [9, "damage_numbers", {"damage_numbers": false}, 0.5],
	[9, "damage_direction", {}, 0.3], [9, "damage_direction", {"damage_direction": false}, 1.3],
]


## What a page of the panel builds: the rows' scroll box ("scroll"), the preview pane ("pane"), the hint and RESET.
func _page_parts(p: Control) -> Dictionary:
	return {"scroll": _node(p.get("_scroll")), "pane": _node(p.get("_pane")), "hint": _node(p.get("_hint")),
		"reset": _node(p.get("_reset_btn"))}


## settings_panel.gd's second commit's pages (SENSITIVITY, CONTROLS, SOUND, HUD, INFORMATION, HIT FEEDBACK) over the
## settings `fresh`: what they read from other classes (HudHits' and CharacterModel's names and colours, HUD.DMG_LIFE,
## the pickable guns' names and sights, guns_with_sight), their trees (what each page builds; the whole panel on HUD in a
## match, and HUD with the in-match editor; HIT FEEDBACK's 3D OutlineView taken out of its tree and described on its own), each
## preview row's picture and text (preview_info and the text under the picture, _desc) for given values, and the
## preview's drawing (_draw_preview with its live preview, _callout, _draw_swipe, _live_caption) and the HUD tile's.
func _settings_pages(out: Dictionary, fresh: Dictionary) -> void:
	var hh: GDScript = load("res://scripts/hud_hits.gd")
	var cm: GDScript = load("res://scripts/character_model.gd")
	var wp: GDScript = load("res://scripts/weapons.gd")
	var pl: GDScript = load("res://scripts/player.gd")
	var hd: GDScript = load("res://scripts/hud.gd")
	var guns := []
	var sights := {}
	var defs: Dictionary = wp.get("DEFS")
	for id: String in wp.get("PICKABLE"):
		var sight: String = pl.call("sight_of", defs[id])
		guns.append([id, String(defs[id].name), sight])
		sights[sight] = true
	var with := {}
	for s: String in sights:
		with[s] = _value(_sp.guns_with_sight(s))
	var hits := {}
	for n: String in ["MARKER_NAMES", "HEAD_NAMES", "DAMAGE_NAMES", "STYLE_NAMES", "MARKER_COLORS", "HEAD_COLORS", "DAMAGE_COLORS",
			"DMG_FLOAT", "DMG_STACK", "FLOAT_LIFE"]:
		hits[n] = _value(hh.get(n))
	out["pages_context"] = {"HudHits": hits,
		"CharacterModel": {"OUTLINE_COLORS": _value(cm.get("OUTLINE_COLORS")), "OUTLINE_COLOR_NAMES": _value(cm.get("OUTLINE_COLOR_NAMES"))},
		"HUD": {"DMG_LIFE": hd.get("DMG_LIFE")}, "guns": guns, "guns_with_sight": with, "SCROLL_DEADZONE": _ui.get("SCROLL_DEADZONE")}
	# The trees: what each page builds (the panel itself is part 1's: its DISPLAY and VIBRATION trees), on the panel as
	# it opens (HUD), then on each page; in a match the whole panel.
	root.size = Vector2i(1280, 720)
	_game.set("settings", fresh.duplicate(true))
	var p = _settings_panel()
	var trees := {"hud 1280x720": _page_parts(p)}
	for pg: Array in [[1, "sensitivity"], [2, "controls"], [3, "sound"], [8, "information"], [9, "hit feedback"]]:
		p._show_tab(pg[0])
		var tn := "%s 1280x720" % pg[1]
		var ov: Control = p.get("_outline_view")
		if ov == null:
			trees[tn] = _page_parts(p)
			continue
		var holder := ov.get_parent()
		var at := ov.get_index()
		holder.remove_child(ov)
		trees[tn] = _page_parts(p)
		holder.add_child(ov)
		holder.move_child(ov, at)
		out["outline_view"] = {"page": pg[1], "class": ov.get_class(), "name": String(ov.name), "parent": String(holder.name),
			"index": at, "props": _props(ov)}
	p.queue_free()
	for c: Array in [["hud in a match 1280x720", false], ["hud in a match with its editor 1280x720", true]]:
		var m: Control = _sp.new()
		m.set("in_match", true)
		if c[1]:
			m.set("edit_hud", func() -> void: pass)
		root.add_child(m)
		trees[c[0]] = _page_parts(m) if c[1] else _node(m)
		m.queue_free()
	out["page_trees"] = trees
	# Each preview row's picture and text for given values (the row selected, as a tap on it does).
	var cases := {}
	var q = _settings_panel()
	for pg: int in [1, 2, 8, 9]:
		_game.set("settings", fresh.duplicate(true))
		q._show_tab(pg)
		var prows: Dictionary = q.get("_prows")
		var page := {"rows": prows.keys(), "selected": q.get("_sel"), "row_alpha": {}, "cases": {}}
		for id: String in prows.keys():
			page.row_alpha[id] = ((prows[id] as Array)[0] as Control).modulate.a
			var key: String = PREVIEW_ROW_KEYS.get(id, id)
			var values: Array = PREVIEW_VALUES.get(key, [true, false] if fresh[key] is bool else [fresh[key]])
			var list := []
			for v: Variant in values:
				_game.settings[key] = v
				q._select(id)
				var ov: Control = q.get("_outline_view")
				list.append({"value": _value(v), "info": _value(q.preview_info()), "desc": (q.get("_desc") as RichTextLabel).text,
					"outline_view": _value(Rect2(ov.position, ov.size)) if ov != null and ov.visible else null})
			_game.settings[key] = fresh[key]
			page.cases[id] = list
		cases[_sp.TABS[pg]] = page
	# Free Look with the free look button on (the row is not dimmed; its own picture and note).
	_game.set("settings", fresh.duplicate(true))
	_game.settings.freelook_button = true
	q._show_tab(1)
	q._select("sens_freelook")
	var fl_row: Control = q.find_child("Row_sens_freelook", true, false)
	cases["SENSITIVITY with the free look button on"] = {"row": "sens_freelook", "row_alpha": fl_row.modulate.a,
		"info": _value(q.preview_info()), "desc": (q.get("_desc") as RichTextLabel).text}
	q.queue_free()
	out["preview"] = cases
	# The preview's drawing and the HUD tile's, on a Calls2D.
	var r: Control = _sp_rec.new()
	root.add_child(r)
	var rec := Calls2D.new()
	rec.kinds = _kinds
	r.set("rec", rec)
	var draws := []
	for c: Array in PREVIEW_DRAWS:
		var s := fresh.duplicate(true)
		s.merge(c[2], true)
		_game.set("settings", s)
		r._show_tab(c[0])
		r._select(c[1])
		r.set("_live_t", c[3])
		rec.size = (r.get("_pane") as Control).size
		rec.calls = []
		r.rec_draw_preview()
		draws.append({"page": _sp.TABS[c[0]], "row": c[1], "settings": _value(c[2]), "live_t": c[3], "size": _value(rec.size),
			"pic_h": r._pic_h(), "calls": _value(rec.calls)})
	_game.set("settings", fresh.duplicate(true))
	r._show_tab(6)
	r.rec_build_hud()
	var tile: Control = r.get("_hud_tile")
	rec.size = tile.custom_minimum_size
	rec.calls = []
	tile.draw.emit()
	out["hud_tile_draw"] = {"size": _value(rec.size), "calls": _value(rec.calls)}
	out["preview_draws"] = {"cases": draws, "widths": _value(rec.widths.values())}
	r.queue_free()
	_game.set("settings", fresh.duplicate(true))
