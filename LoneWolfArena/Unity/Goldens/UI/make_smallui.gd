extends SceneTree
## The smallui lane's goldens for the Unity port: Godot 4.7.2 headless runs the game's own scripts
## (this worktree's copy, at the pin) and writes what they make into the folder given after "--":
##   smallui_help.json
##     how_to_play   scripts/how_to_play.gd: MODES and GROUPS as written, each title and text with
##                   rounds_text applied (Game.ROUNDS_TO_WIN), and page()'s tree
##     mode_help     scripts/mode_help.gd: PAGES, SWIPE_PX, PIC_H, pages_of for an unknown mode,
##                   turned() and swipe_step() on edge inputs, each mode's tree as _init builds it
##                   (and an unknown mode's), what show_page shows on each page (title, text, the
##                   arrows' disabled), what turn() and the dots do, the sound a turn plays; and the
##                   drawing: _draw_picture of every picture at two sizes, a dot lit and not, an
##                   arrow either way enabled, hovered and disabled (the dots' and arrows' own draw
##                   lambdas, cut from the file)
##     hud_question  scripts/hud_question.gd: its constants, create()'s tree over a 1280 x 720
##                   screen, what CANCEL, the yes, dismiss() and back answer (and the name and
##                   visibility after), and _draw_band's drawing (with ui.gd's draw_dialog_band and
##                   draw_hazard, cut from the file) at given band sizes
##     room_row      scripts/room_list.gd: PIC_W, PLATE_A, PLATE_B, fit() on given texts and widths, and
##                   draw_row's drawing of a free room's row (with fit, draw_lock, lobby_team.gd's
##                   draw_flag, lobby_coins.gd's draw_coin and draw_gem and ui.gd's draw_hazard, cut from
##                   their files) for rooms open, pressed, full, of an older version, playing, with a
##                   password and long texts, of each team size, PAID, and with the map, at given sizes
##     text_metrics  the font metrics the drawing was laid out with (each face and size drawn in:
##                   get_ascent, get_descent and the width of every text drawn or measured), so a port
##                   run on Godot's metrics must make the very same calls
## Run it in a worktree whose Godot project was imported once, with the lane's own user folder (the
## game's autoloads read their files; it refuses to start without XDG_DATA_HOME):
##   XDG_DATA_HOME=<scratch>/smallui/xdg godot --headless --path <worktree>/LoneWolfArena --import   (once)
##   XDG_DATA_HOME=<scratch>/smallui/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/UI/make_smallui.gd -- <worktree>/LoneWolfArena/Unity/Goldens/UI <pin>
## then restore any tracked .import file the run touched (git status). The output folder and the pin
## are arguments, so no machine path is ever written into a golden. Exit code 0 = written.
## Drawing is recorded by running the game's OWN source of each drawing function, cut from its file at
## run time, with only its `ci: CanvasItem` / `ci: Control` hints taken out (and HudDraw's calls going
## to hud_draw.gd compiled the same way, as Goldens/Hud/make_hud.gd does), so it draws into a recorder;
## if a source no longer has the expected shape the run stops with an error: update this script then.
## The game's scripts name the autoloads, which a "-s" script cannot see when it is compiled: so this
## script names no game class; it loads the scripts once the autoloads are in the tree.
## Godot sources (regenerate when the pin moves past a change to any of them): scripts/hud_question.gd,
## scripts/how_to_play.gd, scripts/mode_help.gd, scripts/ui.gd, scripts/hud_draw.gd,
## scripts/room_list.gd, scripts/lobby_team.gd, scripts/lobby_coins.gd, scripts/net_rooms.gd,
## scripts/server_api.gd (pool), autoload/game.gd (ROUNDS_TO_WIN), assets/ui/icons/,
## assets/ui/mode_lonewolf.jpg, assets/fonts/.

const SRC_HQ := "res://scripts/hud_question.gd"
const SRC_HTP := "res://scripts/how_to_play.gd"
const SRC_MH := "res://scripts/mode_help.gd"
const SRC_UI := "res://scripts/ui.gd"
const SRC_HD := "res://scripts/hud_draw.gd"
const SRC_RL := "res://scripts/room_list.gd"
const SRC_LT := "res://scripts/lobby_team.gd"
const SRC_LC := "res://scripts/lobby_coins.gd"
const KINDS := ["bold", "semi", "title", "number", "heavy", "italic", "number_italic"]
const FACE_KINDS := ["bold", "semi", "title", "number", "light", "heavy", "italic", "number_italic"]
## Properties a dump leaves out: engine bookkeeping, and what Godot only computes at layout time.
const SKIP_PROPS := ["script", "layout_mode", "anchors_preset", "size", "position", "global_position",
	"resource_local_to_scene", "resource_name", "resource_path", "resource_scene_unique_id", "load_path"]
## The pictures' sizes (the lobby's popup gives it a little more than its minimum width) and the band's
## (1280 x 720 and a wider screen: 0.41 of the height).
const PICTURE_SIZES := [Vector2(760, 300), Vector2(828.5, 300)]
const BAND_SIZES := [Vector2(1280, 295.2), Vector2(1560, 295.2)]
const QUIT_TEXT := "Quit this match? It counts as a defeat and shows as LEFT in HISTORY."
## draw_row's rooms: each case's changes to ROOM, the row's size (ROW_H high: draw_row leaves 4 px of
## air under it), whether a finger holds it, its PAID card, whether the map is drawn
const ROOM := {"name": "NEO WOLF DEN", "code": "483920", "id": "h7", "host": "NEO WOLF 7", "rules": "NO GRENADES",
	"size": 1, "filled": 1, "total": 2, "pw": false, "sv": 3, "playing": false}
const ROW_CASES := [
	{"case": "open", "room": {}},
	{"case": "open, pressed", "room": {}, "pressed": true},
	{"case": "full, pressed", "room": {"filled": 2}, "pressed": true},
	{"case": "an older version's host", "room": {"sv": 2}},
	{"case": "no version said", "room": {}, "erase": ["sv"]},
	{"case": "playing, pressed", "room": {"playing": true}, "pressed": true},
	{"case": "password, long texts", "room": {"pw": true, "name": "THE VERY LONG NAME OF A ROOM FOR A WHOLE PACK OF WOLVES",
		"host": "A HOST WITH A NAME FAR TOO LONG", "rules": "NO GRENADES, NO HEALING, SNIPERS ONLY, BEST OF FIVE ROUNDS"}},
	{"case": "squad, wide", "room": {"size": 4, "filled": 3, "total": 8, "code": "77"}, "size": Vector2(1400, 88)},
	{"case": "duo, narrow, empty", "room": {"size": 2, "filled": 0, "total": 4, "name": "LOUP SOLITAIRE ÉTERNEL DES MONTAGNES"},
		"size": Vector2(760, 88)},
	{"case": "paid", "room": {"size": 2, "filled": 1, "total": 4}, "paid": {"fee": 50}},
	{"case": "paid, big fee, full", "room": {"size": 4, "filled": 8, "total": 8}, "paid": {"fee": 12500}},
	{"case": "with the map", "room": {}, "map": true},
	{"case": "with the map, password, pressed", "room": {"pw": true}, "map": true, "pressed": true, "size": Vector2(1180, 88)},
]
## fit(): [text, width, size, kind]
const FIT_CASES := [["NEO WOLF DEN", 400.0, 21, "heavy"], ["NEO WOLF DEN", 60.0, 21, "heavy"], ["NEO WOLF DEN", 0.0, 21, "heavy"],
	["AB", 1.0, 14, "bold"], ["A", 1.0, 14, "bold"], ["", 10.0, 14, "bold"], ["HOST OF THE DEN", 90.0, 14, "bold"],
	["WOLF  PACK", 70.0, 16, "bold"], ["WOLF PACK ", 1000.0, 16, "bold"], ["ÉTÉ À LA MONTAGNE", 80.0, 18, "heavy"]]

var _fails := 0
var _started := false
var _kinds := {}            # UI.font(kind) -> the first kind of KINDS that gives it (tree dumps)
var _faces := {}            # HudDraw.face(kind) -> its kind (draw calls)
var _metrics := {}          # kind -> size -> {"ascent", "descent", "widths": {text: width}}
var _audio = null


## Stands in for the CanvasItem a drawing function draws on: each call a dictionary of Godot's parameter
## names, as Scripts/UI/Canvas/RecordingCanvas.cs records it (and Tests/UI/Canvas/CanvasGolden.cs compares it):
## a font as {"font": its face kind}, a texture as {"texture": its file's name}. It is a Button too, for the
## arrows' and dots' draw (disabled, is_hovered, is_pressed).
class Calls2D extends RefCounted:
	var size := Vector2.ZERO
	var disabled := false
	var hovered := false
	var pressed := false
	var faces := {}
	var metrics := {}
	var calls: Array = []

	func is_hovered() -> bool:
		return hovered

	func is_pressed() -> bool:
		return pressed

	func _font(f: Font) -> Dictionary:
		return {"font": faces.get(f, "(not a face)")}

	func _tex(t: Texture2D) -> Variant:
		return null if t == null else {"texture": t.resource_path.get_file().get_basename()}

	func _measure(f: Font, text: String, font_size: int) -> void:
		var kind: String = faces.get(f, "(not a face)")
		if not metrics.has(kind):
			metrics[kind] = {}
		var key := str(font_size)
		if not metrics[kind].has(key):
			metrics[kind][key] = {"ascent": f.get_ascent(font_size), "descent": f.get_descent(font_size), "widths": {}}
		metrics[kind][key]["widths"][text] = f.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, font_size).x

	func draw_rect(rect: Rect2, color: Color, filled := true, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_rect", "rect": rect, "color": color, "filled": filled, "width": width, "antialiased": antialiased})

	func draw_circle(position: Vector2, radius: float, color: Color, filled := true, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_circle", "position": position, "radius": radius, "color": color, "filled": filled,
			"width": width, "antialiased": antialiased})

	func draw_arc(center: Vector2, radius: float, start_angle: float, end_angle: float, point_count: int, color: Color,
			width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_arc", "center": center, "radius": radius, "start_angle": start_angle, "end_angle": end_angle,
			"point_count": point_count, "color": color, "width": width, "antialiased": antialiased})

	func draw_line(from: Vector2, to: Vector2, color: Color, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_line", "from": from, "to": to, "color": color, "width": width, "antialiased": antialiased})

	func draw_polyline(points: PackedVector2Array, color: Color, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_polyline", "points": points, "color": color, "width": width, "antialiased": antialiased})

	func draw_colored_polygon(points: PackedVector2Array, color: Color, uvs := PackedVector2Array(), texture: Texture2D = null) -> void:
		calls.append({"op": "draw_colored_polygon", "points": points, "color": color, "uvs": uvs, "texture": _tex(texture)})

	func draw_polygon(points: PackedVector2Array, colors: PackedColorArray, uvs := PackedVector2Array(), texture: Texture2D = null) -> void:
		calls.append({"op": "draw_polygon", "points": points, "colors": colors, "uvs": uvs, "texture": _tex(texture)})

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
		_measure(font, text, font_size)

	func draw_string_outline(font: Font, pos: Vector2, text: String, alignment := HORIZONTAL_ALIGNMENT_LEFT, width := -1.0,
			font_size := 16, size := 1, modulate := Color(1, 1, 1, 1)) -> void:
		calls.append({"op": "draw_string_outline", "font": _font(font), "pos": pos, "text": text, "alignment": alignment,
			"width": width, "font_size": font_size, "size": size, "modulate": modulate})
		_measure(font, text, font_size)


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so
		# nothing of the game reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_smallui: %s; run it with XDG_DATA_HOME=<scratch>/smallui/xdg" % why)
		quit(2)


func _process(_delta: float) -> bool:
	if not _started:
		_started = true
		_run()
	return false


## Why this run's user folder is not one of its own ("" when it is): the game's autoloads read and write
## their files, so it never runs in the machine's shared default folder (Tools/AGENTS.txt, THE MACHINE).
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
		printerr("make_smallui: usage: godot --headless --path <worktree>/LoneWolfArena -s <this file> -- <output folder> <pin>")
		quit(2)
		return
	var out: String = args[0].trim_suffix("/")
	var pin: String = args[1]
	_audio = root.get_node_or_null("Audio")
	var ui = load(SRC_UI)
	var hq = load(SRC_HQ)
	var htp = load(SRC_HTP)
	var mh = load(SRC_MH)
	var rl = load(SRC_RL)
	var hd = _draw_copy()
	if _audio == null or root.get_node_or_null("Game") == null or ui == null or hq == null or htp == null or mh == null \
			or rl == null or hd == null:
		_fail("the game's autoloads or scripts did not load")
		quit(1)
		return
	for k: String in KINDS:
		var f: Font = ui.font(k)
		if not _kinds.has(f):
			_kinds[f] = k
	for k: String in FACE_KINDS:
		var f: Font = hd.face(k)
		if not _faces.has(f):
			_faces[f] = k
	var rec_script := _recorder()
	if rec_script == null:
		quit(1)
		return
	var drawing = rec_script.new()
	drawing.HD = hd
	drawing.MET = _metrics
	drawing.FACES = _faces
	root.size = Vector2i(1280, 720)
	var screen := Control.new()
	screen.name = "Screen"
	screen.size = Vector2(1280, 720)
	root.add_child(screen)
	var body := {
		"pin": pin, "made_by": "LoneWolfArena/Unity/Goldens/UI/make_smallui.gd", "godot": Engine.get_version_info().string,
		"what": "the in-match question band, HOW TO PLAY, the modes' picture help and a free room's row, as the Godot game makes them",
		"sources": ["scripts/hud_question.gd", "scripts/how_to_play.gd", "scripts/mode_help.gd", "scripts/ui.gd",
			"scripts/hud_draw.gd", "scripts/room_list.gd", "scripts/lobby_team.gd", "scripts/lobby_coins.gd",
			"scripts/net_rooms.gd", "scripts/server_api.gd", "autoload/game.gd", "assets/ui/icons/",
			"assets/ui/mode_lonewolf.jpg", "assets/fonts/"],
		"hud_question": _hud_question(hq, drawing, screen),
		"how_to_play": _how_to_play(htp, screen),
		"mode_help": _mode_help(mh, drawing, screen),
		"room_row": _room_row(rl, ui, drawing),
	}
	body["text_metrics"] = _metrics
	if _fails > 0:
		printerr("make_smallui: %d failure(s); nothing written" % _fails)
		quit(1)
		return
	var text := _json(_value(body)) + "\n"
	if JSON.parse_string(text) == null:
		printerr("make_smallui: not valid JSON; nothing written")
		quit(1)
		return
	var f := FileAccess.open(out.path_join("smallui_help.json"), FileAccess.WRITE)
	if f == null:
		printerr("make_smallui: cannot write smallui_help.json")
		quit(1)
		return
	f.store_string(text)
	f.close()
	print("make_smallui: wrote smallui_help.json (pin %s)" % pin)
	quit(0)


func _fail(why: String) -> void:
	_fails += 1
	printerr("make_smallui: " + why)


# ---------------------------------------------------------------- the recorders (the game's own source)

## hud_draw.gd compiled again with its `ci: CanvasItem` hints taken out (and without its class_name),
## so its helpers draw into a Calls2D; every other line runs as the game runs it.
func _draw_copy() -> GDScript:
	var src := FileAccess.get_file_as_string(SRC_HD)
	var hints := src.count("ci: CanvasItem")
	src = src.replace("class_name HudDraw\n", "").replace("ci: CanvasItem", "ci")
	var gs := GDScript.new()
	gs.source_code = src
	if hints < 18 or gs.reload() != OK:
		_fail("hud_draw.gd does not compile without its CanvasItem hints (%d hints)" % hints)
		return null
	return gs


## `static func <fname>(` of the file at `path`, up to the next line that starts in column 0.
func _cut(path: String, fname: String) -> String:
	return _cut_block(path, "static func %s(" % fname)


## The function of the file at `path` whose first line begins with `head`, up to the next line that
## starts in column 0.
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


## The body of the draw lambda that starts with the line `start` in the file at `path` and is followed by
## the line `after` (its connect's closing parenthesis taken off), moved `dedent` tabs to the left, under
## the function header `header`.
func _lambda(path: String, start: String, after: String, dedent: int, header: String) -> String:
	var src := FileAccess.get_file_as_string(path)
	var a := src.find(start)
	var b := src.find(after, a + 1) if a >= 0 else -1
	if a < 0 or b < 0:
		_fail("%s has no draw lambda \"%s\" ... \"%s\" (update make_smallui.gd)" % [path, start.strip_edges(), after.strip_edges()])
		return ""
	var body := src.substr(a + start.length(), b - a - start.length()).strip_edges(false, true)
	if not body.ends_with(")"):
		_fail("%s: the draw lambda \"%s\" does not end its connect (update make_smallui.gd)" % [path, start.strip_edges()])
		return ""
	body = body.substr(0, body.length() - 1)
	var lines := PackedStringArray()
	for l: String in body.split("\n"):
		lines.append(l.substr(dedent) if l.begins_with("\t".repeat(dedent)) else l)
	return header + "\n" + "\n".join(lines) + "\n"


func _swap(src: String, what: String, with: String) -> String:
	if not src.contains(what):
		_fail("the source changed: \"%s\" is gone (update make_smallui.gd)" % what)
	return src.replace(what, with)


func _plain(src: String) -> String:
	return src.replace("static func ", "func ").replace("ci: CanvasItem", "ci").replace("ci: Control", "ci")


## One script with the drawing functions as instance methods drawing on any `ci`: ui.gd's draw_hazard and
## draw_dialog_band, hud_question.gd's _draw_band (on its `_band`), mode_help.gd's pictures and its dots'
## and arrows' draw lambdas, room_list.gd's draw_row (on its button `b`) with fit and draw_lock,
## lobby_team.gd's draw_flag, lobby_coins.gd's draw_coin and draw_gem; HudDraw's calls go to `HD`
## (hud_draw.gd without its hints), and its text_width to `_tw`, which also notes what it measured in
## the text metrics (`MET`, by `FACES`), as a Calls2D notes what is drawn.
func _recorder() -> GDScript:
	var parts := PackedStringArray(["extends RefCounted", "", "const ACCENT := UI.ACCENT", "var HD = null", "var MET = null",
		"var FACES = null", ""])
	for c: String in ["PIC_W", "PLATE_A", "PLATE_B", "MAP_NAME", "SIZE_WORD", "PLAYING_GOLD"]:
		parts.append("const %s := RoomList.%s" % [c, c])
	for c: String in ["COIN_DARK", "GEM_TEX", "GEM_SMALL_TEX", "GEM_BIG_FILL", "GEM_SMALL_FILL"]:
		parts.append("const %s := LobbyCoins.%s" % [c, c])
	parts.append("""func _tw(t: String, size: int, kind := "bold") -> float:
	var f: Font = HD.face(kind)
	var k: String = FACES.get(f, "(not a face)")
	var px := maxi(size, 6)
	if not MET.has(k):
		MET[k] = {}
	if not MET[k].has(str(px)):
		MET[k][str(px)] = {"ascent": f.get_ascent(px), "descent": f.get_descent(px), "widths": {}}
	MET[k][str(px)]["widths"][t] = f.get_string_size(t, HORIZONTAL_ALIGNMENT_LEFT, -1, px).x
	return HD.text_width(t, size, kind)
""")
	parts.append(_plain(_cut(SRC_UI, "draw_hazard")))
	parts.append(_plain(_cut(SRC_UI, "draw_dialog_band")))
	var band := _cut_block(SRC_HQ, "func _draw_band(")
	band = _swap(band, "func _draw_band() -> void:", "func _draw_band(_band) -> void:")
	band = _swap(band, "HudDraw.vband(", "HD.vband(")
	band = _swap(band, "UI.draw_dialog_band(", "draw_dialog_band(")
	band = _swap(band, "var s := _band.size", "var s: Vector2 = _band.size")
	parts.append(band)
	for fname: String in ["_draw_picture", "_fighter", "_score_box", "_pic_duel", "_pic_pick", "_pic_clock", "_pic_types",
			"_pic_bot", "_pic_kit"]:
		var f := _plain(_cut(SRC_MH, fname)).replace("HudDraw.", "HD.")
		f = f.replace("UI.draw_hazard(", "draw_hazard(")
		if fname == "_draw_picture":
			f = _swap(f, "var s := ci.size", "var s: Vector2 = ci.size")
		parts.append(f)
	parts.append(_swap(_lambda(SRC_MH, "\t\td.draw.connect(func() -> void:\n", "\n\t\td.pressed.connect(", 2,
		"func _dot(d, i: int, page: int) -> void:"), "var c := d.size * 0.5", "var c: Vector2 = d.size * 0.5"))
	parts.append(_swap(_lambda(SRC_MH, "\tb.draw.connect(func() -> void:\n", "\n\tfor sig in", 1,
		"func _arrow_draw(b, right: bool) -> void:"), "var c := b.size * 0.5", "var c: Vector2 = b.size * 0.5"))
	var row := _plain(_cut(SRC_RL, "draw_row"))
	row = _swap(row, "func draw_row(b: Button,", "func draw_row(b,")
	row = _swap(row, "var sz := b.size", "var sz: Vector2 = b.size")
	row = _swap(row, "var idw := HudDraw.text(", "var idw: float = HudDraw.text(")
	row = _swap(row, "HudDraw.text_width(", "_tw(")
	row = _swap(row, "UI.draw_hazard(", "draw_hazard(")
	row = _swap(row, "LobbyTeam.draw_flag(", "draw_flag(")
	row = _swap(row, "LobbyCoins.draw_coin(", "draw_coin(")
	row = _swap(row, "LobbyCoins.draw_gem(", "draw_gem(")
	parts.append(row.replace("HudDraw.", "HD."))
	parts.append(_swap(_plain(_cut(SRC_RL, "fit")), "HudDraw.text_width(", "_tw("))
	parts.append(_plain(_cut(SRC_RL, "draw_lock")))
	parts.append(_plain(_cut(SRC_LT, "draw_flag")))
	parts.append(_swap(_plain(_cut(SRC_LC, "draw_coin")), "HudDraw.", "HD."))
	parts.append(_plain(_cut(SRC_LC, "draw_gem")))
	if _fails > 0:
		return null
	var s := GDScript.new()
	s.source_code = "\n\n".join(parts)
	var err := s.reload()
	if err != OK:
		_fail("the drawing recorder did not compile (%s)" % error_string(err))
		return null
	return s


func _calls(size: Vector2, draw: Callable, disabled := false, hovered := false, pressed := false) -> Array:
	var rec := Calls2D.new()
	rec.faces = _faces
	rec.metrics = _metrics
	rec.size = size
	rec.disabled = disabled
	rec.hovered = hovered
	rec.pressed = pressed
	draw.call(rec)
	return rec.calls


# ---------------------------------------------------------------- room_list.gd

func _room_row(rl, ui, drawing) -> Dictionary:
	var out := {}
	out["constants"] = {"ROW_H": rl.ROW_H, "PIC_W": rl.PIC_W, "PLATE_A": rl.PLATE_A, "PLATE_B": rl.PLATE_B,
		"MAP_NAME": rl.MAP_NAME, "PLAYING_GOLD": rl.PLAYING_GOLD, "JOIN_W": rl.JOIN_W}
	var fits := []
	for c: Array in FIT_CASES:
		fits.append([c[0], c[1], c[2], c[3], drawing.fit(c[0], c[1], c[2], c[3])])
	out["fit"] = fits
	var map: Texture2D = ui.texture("mode_lonewolf.jpg")
	var people: Texture2D = ui.icon_texture("v_player")
	if map == null or people == null:
		_fail("the rooms' map or people picture did not load")
		return out
	out["map_size"] = map.get_size()
	out["people_size"] = people.get_size()
	var draws := []
	for c: Dictionary in ROW_CASES:
		var e: Dictionary = ROOM.duplicate()
		e.merge(c["room"], true)
		for k: String in c.get("erase", []):
			e.erase(k)
		var s: Vector2 = c.get("size", Vector2(1000, rl.ROW_H))
		var with_map: bool = c.get("map", false)
		var pc: Dictionary = c.get("paid", {})
		draws.append({"case": c["case"], "size": s, "room": e, "paid": pc, "map": with_map, "pressed": c.get("pressed", false),
			"calls": _calls(s, func(rec) -> void: drawing.draw_row(rec, e, map if with_map else null, people, pc),
				false, false, c.get("pressed", false))})
	out["row_draw"] = draws
	return out


# ---------------------------------------------------------------- hud_question.gd

func _hud_question(hq, drawing, screen: Control) -> Dictionary:
	var out := {}
	out["constants"] = {"BAND_TOP": hq.BAND_TOP, "BAND_BOTTOM": hq.BAND_BOTTOM, "TEXT_X": hq.TEXT_X, "BUTTON": hq.BUTTON}
	var q = hq.create("QUIT MATCH", QUIT_TEXT, "QUIT")
	screen.add_child(q)
	out["tree"] = _node(q)
	out["band_size_1280x720"] = q.get_node("Band").size
	# the answers: the yes, CANCEL, dismiss() and back each answer once; the name and visibility after
	var answers := {}
	for how: String in ["ok", "cancel", "dismiss", "back", "ok then dismiss"]:
		var a = hq.create("RESET DISPLAY", "Put every DISPLAY setting back to its default?", "RESET")
		var holder := Control.new()         # (each its own parent: Godot renames a sibling of the same name)
		screen.add_child(holder)
		holder.add_child(a)
		var got := []
		a.answered.connect(func(yes: bool) -> void: got.append(yes))
		match how:
			"ok":
				a.get_node("Band/Buttons/ConfirmOk").pressed.emit()
			"cancel":
				a.get_node("Band/Buttons/ConfirmCancel").pressed.emit()
			"dismiss":
				a.dismiss()
			"back":
				a.propagate_notification(Node.NOTIFICATION_WM_GO_BACK_REQUEST)
			"ok then dismiss":
				a.get_node("Band/Buttons/ConfirmOk").pressed.emit()
				a.dismiss()
				a.propagate_notification(Node.NOTIFICATION_WM_GO_BACK_REQUEST)
		answers[how] = {"answered": got, "name": String(a.name), "visible": a.visible,
			"queued_for_deletion": a.is_queued_for_deletion()}
	out["answers"] = answers
	var draws := []
	for s: Vector2 in BAND_SIZES:
		draws.append({"size": s, "calls": _calls(s, func(rec) -> void: drawing._draw_band(rec))})
	out["band_draw"] = draws
	q.queue_free()
	return out


# ---------------------------------------------------------------- how_to_play.gd

func _how_to_play(htp, screen: Control) -> Dictionary:
	var out := {}
	out["MODES"] = htp.MODES
	out["GROUPS"] = htp.GROUPS
	var filled := {}
	for it: Array in htp.MODES[1]:
		for t: String in [String(it[1]), String(it[2])]:
			filled[t] = htp.rounds_text(t)
	for g: Array in htp.GROUPS:
		for it: Array in g[1]:
			for t: String in [String(it[1]), String(it[2])]:
				filled[t] = htp.rounds_text(t)
	out["rounds_text"] = filled
	var page = htp.page()
	screen.add_child(page)
	out["tree"] = _node(page)
	page.queue_free()
	return out


# ---------------------------------------------------------------- mode_help.gd

func _mode_help(mh, drawing, screen: Control) -> Dictionary:
	var out := {}
	out["PAGES"] = mh.PAGES
	out["SWIPE_PX"] = mh.SWIPE_PX
	out["PIC_H"] = mh.PIC_H
	out["TOUCH_MIN"] = load(SRC_UI).TOUCH_MIN
	out["pages_of_unknown"] = mh.pages_of("duo")
	var turned := []
	for c: Array in [[0, 1, 4], [3, 1, 4], [0, -1, 4], [2, -1, 4], [0, 1, 0], [0, -1, 0], [5, 1, 4], [-2, 1, 4], [1, 5, 4]]:
		turned.append([c[0], c[1], c[2], mh.turned(c[0], c[1], c[2])])
	out["turned"] = turned
	var swipes := []
	for dx: float in [-200.0, -60.0, -59.999, -1.0, 0.0, 1.0, 59.999, 60.0, 200.0]:
		swipes.append([dx, mh.swipe_step(dx)])
	out["swipe_step"] = swipes
	var trees := {}
	var shown := {}
	for m: String in ["lonewolf", "training", "duo"]:
		var h = mh.new(m)
		screen.add_child(h)
		trees[m] = _node(h)
		var pages := []
		for i in range(-1, mh.pages_of(h.mode).size() + 1):
			h.show_page(i)
			pages.append({"asked": i, "page": h.page, "title": h._title.text, "text": h._text.text,
				"prev_disabled": h._prev.disabled, "next_disabled": h._next.disabled})
		shown[m] = {"mode": h.mode, "pages": pages}
		h.queue_free()
	out["trees"] = trees
	out["show_page"] = shown
	# turn(), the arrows, the dots and the swipe: the page after each step and the sound a turn plays
	var h = mh.new("training")
	screen.add_child(h)
	var steps := []
	var players: Array = _audio.get("_players")
	for step: Array in [["next"], ["next"], ["dot", 3], ["next"], ["prev"], ["swipe", 300.0, 200.0], ["swipe", 200.0, 300.0],
			["swipe", 300.0, 250.0], ["turn", -1], ["dot", 0], ["prev"], ["turn", 9]]:
		for p: AudioStreamPlayer in players:
			p.stream = null
		match String(step[0]):
			"next":
				h._next.pressed.emit()
			"prev":
				h._prev.pressed.emit()
			"dot":
				h._dots.get_child(int(step[1])).pressed.emit()
			"turn":
				h.turn(int(step[1]))
			"swipe":
				var down := InputEventScreenTouch.new()
				down.pressed = true
				down.position = Vector2(float(step[1]), 150)
				h._on_picture_input(down)
				var up := InputEventScreenTouch.new()
				up.pressed = false
				up.position = Vector2(float(step[2]), 150)
				h._on_picture_input(up)
		var heard = null
		for p: AudioStreamPlayer in players:
			if p.stream != null:
				heard = [p.stream.resource_path.get_file().get_basename(), p.volume_db]
				p.stream = null
		steps.append({"step": step, "page": h.page, "sound": heard})
	out["steps"] = steps
	h.queue_free()
	# the drawing
	var pictures := []
	for s: Vector2 in PICTURE_SIZES:
		for kind: String in ["duel", "pick", "clock", "types", "bot", "kit", "(none)"]:
			pictures.append({"kind": kind, "size": s, "calls": _calls(s, func(rec) -> void: drawing._draw_picture(rec, kind))})
	out["picture_draw"] = pictures
	out["dot_draw"] = [
		{"lit": true, "size": Vector2(44, 32), "calls": _calls(Vector2(44, 32), func(rec) -> void: drawing._dot(rec, 0, 0))},
		{"lit": false, "size": Vector2(44, 32), "calls": _calls(Vector2(44, 32), func(rec) -> void: drawing._dot(rec, 1, 0))},
	]
	var arrows := []
	for right: bool in [false, true]:
		for look: Array in [[false, false, false], [false, true, false], [false, false, true], [true, false, false], [true, true, true]]:
			var s := Vector2(load(SRC_UI).TOUCH_MIN, mh.PIC_H)
			arrows.append({"right": right, "disabled": look[0], "hovered": look[1], "pressed": look[2], "size": s,
				"calls": _calls(s, func(rec) -> void: drawing._arrow_draw(rec, right), look[0], look[1], look[2])})
	out["arrow_draw"] = arrows
	return out


# ---------------------------------------------------------------- values as JSON (as make_ui.gd writes them)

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
