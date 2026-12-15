extends SceneTree
## The HUD's goldens for the Unity port (hud lane): Godot 4.7.2 runs the game's own scripts (this
## worktree's copy, at the pin) and writes what they make; the Unity tests compare with these files.
## Run it in a worktree whose Godot project was imported once, with the lane's own user folder (the run
## writes and deletes user://make_hud_tmp there and the game's autoloads read their files, so it refuses
## to start without XDG_DATA_HOME: _not_own_user_folder):
##   XDG_DATA_HOME=<scratch>/hud/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Hud/make_hud.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Hud <pin>
## (the output folder and the pin are arguments, so no machine path is ever written into a golden; check
## it first with --check-only: a script that does not compile makes Godot run the game.)
## It checks what it can against Godot itself and exits 1 (writing nothing) when a check fails.
## Writes into the output folder:
##   hud_layout_v5.json          scripts/hud_layout.gd: its tables, kind() and size_range() of every widget,
##                               resolve({}) (the default layout, version 5) and to_save() of it
##   hud_layout_geometry.json    unit() and every default widget's pixels (raw_center, center, size_px,
##                               radius, touch_radius, half_extent, hit_rect; the weapon panel's slots, the
##                               minimap's square, the gear's ping chip) on screens from 4:3 to 22:9, with
##                               and without a camera cutout (HudLayout.inset); place() at edge positions
##   hud_layout_migrations.json  saved files (older versions, a newer one, widgets at old default places,
##                               older sizes, no CHANGE GUN, edge and wrongly typed values, damaged files
##                               with and without their .bak) and what Godot makes of each: which of the
##                               two Game.read_json reads, HudLayout.current() then and what the next save
##                               writes; the player's own layout of from_godot/ as it was in memory
##   from_godot/hud_layout.json  the files Game.write_json wrote for two HUD editor saves, byte for byte:
##   from_godot/hud_layout.json.bak  first the default layout (now the .bak), then a player's own
##   hud_draw_helpers.json       scripts/hud_draw.gd's helpers that draw nothing (time_text,
##                               weapon_icon_name, tex / weapon_tex and their fallbacks, two_tone_alphas,
##                               face, text_width, parts_width) on edge inputs, its constants, the fonts'
##                               metrics, the icons' sizes and the SHA-256 of each icon file (the Unity
##                               copies in Resources/Art/Hud must be these files)
##   hud_draw_calls.json         the CanvasItem calls each drawing helper of hud_draw.gd makes, and what it
##                               returns: hud_draw.gd's own code, run with a recording canvas in place of
##                               the CanvasItem (its `ci: CanvasItem` hints taken out, nothing else changed);
##                               text_metrics: the font metrics those calls were laid out with (each font
##                               and size the cases drew text in: get_ascent, get_descent and the width of
##                               every text the cases measure), so a port run on Godot's metrics must make
##                               the very same calls
##   draw_arc_points.json        the points CanvasItem.draw_arc draws for given point counts (Godot's angle
##                               steps: theta_i = start + i / (n - 1) * clamp(end - start, -TAU, TAU), in
##                               float32), each case's bounds checked against Godot's own canvas
##                               (RenderingServer.debug_canvas_item_get_rect)
## Godot sources (regenerate when the pin moves past a change to any of them): scripts/hud_layout.gd,
## scripts/hud_draw.gd, scripts/ui.gd (font), autoload/game.gd (read_json, write_json, hud_layout),
## assets/ui/icons/, assets/fonts/.

const SCREENS := [Vector2(1280, 720), Vector2(1280, 800), Vector2(1280, 960), Vector2(1440, 720), Vector2(1560, 720),
	Vector2(1600, 720), Vector2(1760, 720), Vector2(2400, 1080)]
## Camera cutouts (x the left side, y the right side, canvas px) tried on two screens; (100, 0) on 16:9
## pushes the ping chip into its compact form.
const INSETS := [Vector2(64, 0), Vector2(0, 48), Vector2(64, 30), Vector2(100, 0)]
const INSET_SCREENS := [Vector2(1280, 720), Vector2(1560, 720)]
const FONT_KINDS := ["bold", "semi", "title", "number", "light", "heavy", "italic", "number_italic"]
const FONT_SIZES := [6, 9, 12, 13, 14, 15, 16, 18, 20, 22, 24, 28, 32, 40, 48, 64]
const SAMPLES := ["999 ms", "00:00", "12:34", "0123456789", "FIRE", "CHANGE GUN", "Eliminated", "Headshot",
	"WOLF ARENA", "Wolf_99 [x2]", "ABCDEFGHIJKLMNOPQRSTUVWXYZ", "abcdefghijklmnopqrstuvwxyz", " ", "W", "i", "+125", "1/30"]
const TIMES := [-5.0, -0.0001, 0.0, 0.0005, 0.001, 0.0011, 0.5, 0.999, 1.0, 1.0009, 1.001, 1.0011, 1.5, 9.999, 59.0,
	59.0005, 59.001, 59.0011, 59.5, 60.0, 60.0005, 60.5, 61.0, 119.999, 599.9, 600.0, 3599.0, 3600.0, 3600.5, 5999.0,
	6000.0, 35999.0, 360000.0]

var out_dir := ""
var pin := ""
var checks := 0
var failures := PackedStringArray()
var files := {}                     # file name -> text, written only when every check passed
var HL: GDScript                    # scripts/hud_layout.gd (loaded at run time: its `Game` needs the autoloads)
var GameCode: GDScript              # autoload/game.gd's static read_json / write_json
var game: Node                      # the Game autoload (HudLayout.current() reads its hud_layout)
var HD: GDScript                    # hud_draw.gd's code without its CanvasItem hints (_draw_copy)
var font_kind := {}                 # Font -> the face() kind it is
var measured := {}                  # kind -> {font size: true}: where the text helpers measured text (text_metrics)
var measured_texts := {}            # the texts they measured


## A canvas that records every CanvasItem call hud_draw.gd makes, with Godot's parameter names and
## defaults (the parameters typed as CanvasItem's, so ints become floats where Godot's take floats).
class Recorder extends RefCounted:
	var calls: Array = []

	func draw_arc(center: Vector2, radius: float, start_angle: float, end_angle: float, point_count: int, color: Color,
			width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_arc", "center": center, "radius": radius, "start_angle": start_angle,
			"end_angle": end_angle, "point_count": point_count, "color": color, "width": width, "antialiased": antialiased})

	func draw_circle(position: Vector2, radius: float, color: Color, filled := true, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_circle", "position": position, "radius": radius, "color": color, "filled": filled,
			"width": width, "antialiased": antialiased})

	func draw_line(from: Vector2, to: Vector2, color: Color, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_line", "from": from, "to": to, "color": color, "width": width, "antialiased": antialiased})

	func draw_multiline(points: PackedVector2Array, color: Color, width := -1.0, antialiased := false) -> void:
		calls.append({"op": "draw_multiline", "points": points, "color": color, "width": width, "antialiased": antialiased})

	func draw_colored_polygon(points: PackedVector2Array, color: Color, uvs := PackedVector2Array(), texture: Texture2D = null) -> void:
		calls.append({"op": "draw_colored_polygon", "points": points, "color": color, "uvs": uvs, "texture": texture})

	func draw_polygon(points: PackedVector2Array, colors: PackedColorArray, uvs := PackedVector2Array(), texture: Texture2D = null) -> void:
		calls.append({"op": "draw_polygon", "points": points, "colors": colors, "uvs": uvs, "texture": texture})

	func draw_string(font: Font, pos: Vector2, text: String, alignment := 0, width := -1.0, font_size := 16,
			modulate := Color(1, 1, 1, 1)) -> void:
		calls.append({"op": "draw_string", "font": font, "pos": pos, "text": text, "alignment": alignment, "width": width,
			"font_size": font_size, "modulate": modulate})

	func draw_string_outline(font: Font, pos: Vector2, text: String, alignment := 0, width := -1.0, font_size := 16,
			size := 1, modulate := Color(1, 1, 1, 1)) -> void:
		calls.append({"op": "draw_string_outline", "font": font, "pos": pos, "text": text, "alignment": alignment,
			"width": width, "font_size": font_size, "size": size, "modulate": modulate})

	func draw_texture_rect(texture: Texture2D, rect: Rect2, tile: bool, modulate := Color(1, 1, 1, 1), transpose := false) -> void:
		calls.append({"op": "draw_texture_rect", "texture": texture, "rect": rect, "tile": tile, "modulate": modulate,
			"transpose": transpose})


## Draws one draw_arc on its own canvas item, so Godot's canvas measures its points' bounds.
class ArcNode extends Node2D:
	var spec: Array = []         # [center, radius, start, end, point_count]

	func _draw() -> void:
		draw_arc(spec[0], spec[1], spec[2], spec[3], spec[4], Color.WHITE, -1.0, false)


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so
		# nothing of the game reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_hud: %s; run it with XDG_DATA_HOME=<scratch>/hud/xdg (it writes and deletes user://make_hud_tmp)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not DirAccess.dir_exists_absolute(args[0]) or args[1].length() < 7:
		printerr("make_hud: usage: godot --headless --path <worktree>/LoneWolfArena -s <this file> -- <output folder> <pin>")
		quit(2)
		return
	out_dir = args[0].trim_suffix("/")
	pin = args[1]
	game = root.get_node("Game")
	HL = load("res://scripts/hud_layout.gd")
	GameCode = load("res://autoload/game.gd")
	HD = _draw_copy()
	for kind: String in FONT_KINDS:
		var f: Font = HD.face(kind)
		font_kind[f] = (String(font_kind[f]) + "|" + kind) if font_kind.has(f) else kind
	_check(font_kind.size() == FONT_KINDS.size(), "every face kind is a font of its own %s" % [font_kind.values()])
	_layout_v5()
	_layout_geometry()
	_layout_migrations()
	_two_saves()
	_draw_helpers()
	_draw_calls()
	await _arc_points()
	HL.inset = Vector2.ZERO
	if not failures.is_empty():
		for f in failures:
			printerr("make_hud: CHECK FAILED: ", f)
		printerr("make_hud: %d of %d checks failed, nothing written" % [failures.size(), checks])
		quit(1)
		return
	for name: String in files:
		var path := out_dir + "/" + name
		DirAccess.make_dir_recursive_absolute(path.get_base_dir())
		var f := FileAccess.open(path, FileAccess.WRITE)
		f.store_string(files[name])
		f.close()
	print("make_hud: %d checks passed; wrote %s (pin %s)" % [checks, ", ".join(files.keys()), pin])
	quit(0)


## Why this run's user folder is not one of its own ("" when it is). The run writes and deletes
## user://make_hud_tmp (_layout_migrations, _two_saves) and the game's autoloads read and write their
## files, so it never runs in the machine's shared default folder
## (~/.local/share/godot/app_userdata/Wolf Arena), whose saves belong to every Godot run on the
## machine (Tools/AGENTS.txt, THE MACHINE).
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set, or not an absolute path (Godot would then use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _check(ok: bool, what: String) -> void:
	checks += 1
	if not ok:
		failures.append(what)


## hud_draw.gd compiled again with its `ci: CanvasItem` hints taken out (and without its class_name),
## so its helpers draw into a Recorder; every other line runs as the game runs it.
func _draw_copy() -> GDScript:
	var src := FileAccess.get_file_as_string("res://scripts/hud_draw.gd")
	var hints := src.count("ci: CanvasItem")
	src = src.replace("class_name HudDraw\n", "").replace("ci: CanvasItem", "ci")
	var gs := GDScript.new()
	gs.source_code = src
	_check(hints >= 18 and gs.reload() == OK, "hud_draw.gd compiles without its CanvasItem hints (%d hints)" % hints)
	return gs


# ------------------------------------------------------------------------------------------ JSON

## A value as JSON data: Vector2 [x, y], Rect2 [x, y, w, h], Color [r, g, b, a], the packed arrays as
## arrays of those, a texture as {"texture": its icon name}, a font as {"font": its face() kind}.
func _j(v: Variant) -> Variant:
	match typeof(v):
		TYPE_VECTOR2:
			return [v.x, v.y]
		TYPE_RECT2:
			return [v.position.x, v.position.y, v.size.x, v.size.y]
		TYPE_COLOR:
			return [v.r, v.g, v.b, v.a]
		TYPE_PACKED_VECTOR2_ARRAY, TYPE_PACKED_COLOR_ARRAY, TYPE_ARRAY, TYPE_PACKED_STRING_ARRAY:
			var a := []
			for e in v:
				a.append(_j(e))
			return a
		TYPE_DICTIONARY:
			var d := {}
			for k in v:
				d[k] = _j(v[k])
			return d
		TYPE_OBJECT:
			if v == null:
				return null
			if v is Texture2D:
				return {"texture": (v as Texture2D).resource_path.get_file().get_basename()}
			if v is Font:
				return {"font": font_kind.get(v, "?")}
			return str(v)
	return v


## JSON text with every top-level key on its own line (in the order given) and arrays of objects or
## arrays one element per line; numbers with every digit (Godot's full precision: exact doubles).
func _text(body: Dictionary) -> String:
	var lines := PackedStringArray()
	var keys := body.keys()
	for i in keys.size():
		var v: Variant = _j(body[keys[i]])
		var head := JSON.stringify(String(keys[i])) + ": "
		var tail := "," if i < keys.size() - 1 else ""
		if v is Array and not (v as Array).is_empty() and ((v as Array)[0] is Dictionary or (v as Array)[0] is Array):
			var rows := PackedStringArray()
			for e in v:
				rows.append("  " + JSON.stringify(e, "", true, true))
			lines.append(" " + head + "[\n" + ",\n".join(rows) + "\n ]" + tail)
		else:
			lines.append(" " + head + JSON.stringify(v, "", true, true) + tail)
	return "{\n" + "\n".join(lines) + "\n}\n"


## Notes that the text helpers measured `texts` in the face of `kind` at `size` (a kind "" only adds the texts).
func _measure(kind: String, size: int, texts: Array) -> void:
	for t: String in texts:
		measured_texts[t] = true
	if kind == "":
		return
	if not measured.has(kind):
		measured[kind] = {}
	measured[kind][size] = true


func _put(name: String, about: String, body: Dictionary) -> void:
	var all := {"_about": about, "pin": pin, "godot": Engine.get_version_info().string}
	all.merge(body)
	files[name] = _text(all)


## The value Godot keeps for x as a float (real_t, 32 bits).
static func f32(x: float) -> float:
	return Vector2(x, 0.0).x


# ---------------------------------------------------------------------------------- hud_layout.gd

func _layout_v5() -> void:
	var ids: Array = HL.DEFAULTS.keys()
	var kinds := {}
	var ranges := {}
	for id: String in ids:
		kinds[id] = HL.kind(id)
		ranges[id] = HL.size_range(id)
	for id: String in ["", "bogus"]:
		kinds[id] = HL.kind(id)
	var def: Dictionary = HL.resolve({})
	var saved: Dictionary = HL.to_save(def)
	_check(def.size() == ids.size() and int(saved._v) == HL.VERSION, "the default layout has every widget")
	_check(_same_layout(HL.resolve(saved), def), "to_save of the defaults loads back the same")
	_put("hud_layout_v5.json", "scripts/hud_layout.gd's tables and its default layout (version 5): resolve({}) and to_save(resolve({}))", {
		"VERSION": HL.VERSION, "REF_ASPECT": HL.REF_ASPECT, "MIN_ASPECT": HL.MIN_ASPECT, "SIZE_MIN": HL.SIZE_MIN,
		"SIZE_MAX": HL.SIZE_MAX, "OPACITY_MIN": HL.OPACITY_MIN, "PANEL_W": HL.PANEL_W, "PANEL_H": HL.PANEL_H,
		"STRIP_H": HL.STRIP_H, "MIN_TOUCH": HL.MIN_TOUCH, "REPICK_DX": HL.REPICK_DX, "REPICK_DY": HL.REPICK_DY,
		"ORDER": HL.ORDER, "NET": HL.NET, "DEFAULTS_ORDER": ids, "DEFAULTS": HL.DEFAULTS, "MOVED": HL.MOVED,
		"OLD_SIZES": HL.OLD_SIZES, "SIZES_1110": HL.SIZES_1110, "LABELS": HL.LABELS, "kind": kinds, "size_range": ranges,
		"resolve_empty": def, "to_save_default": saved})


## Two resolved layouts alike (sizes, places and opacities to 1e-6: to_save rounds them).
func _same_layout(a: Dictionary, b: Dictionary) -> bool:
	if a.size() != b.size():
		return false
	for id in a:
		if not b.has(id):
			return false
		for k in ["x", "y", "s", "o"]:
			if absf(float(a[id][k]) - float(b[id][k])) > 1e-6:
				return false
		if a[id].a != b[id].a or a[id].id != b[id].id:
			return false
	return true


## The score bar's box as the HUD tests take it (what the ping chip keeps clear of).
func _score_bar(vs: Vector2) -> Rect2:
	var u: float = HL.unit(vs)
	return Rect2(Vector2(vs.x * 0.5 - 0.33 * u, 0.0), Vector2(0.66 * u, 0.09 * u))


func _widget_pixels(def: Dictionary, vs: Vector2) -> Dictionary:
	var out := {}
	for id: String in def:
		var w: Dictionary = def[id]
		var g := {"raw_center": HL.raw_center(w, vs), "center": HL.center(w, vs), "size_px": HL.size_px(w, vs),
			"radius": HL.radius(w, vs), "touch_radius": HL.touch_radius(w, vs), "half_extent": HL.half_extent(w, vs),
			"hit_rect": HL.hit_rect(id, w, vs)}
		match HL.kind(id):
			"panel":
				g["weapon_main"] = HL.weapon_main(w, vs)
				g["weapon_slots"] = HL.weapon_slots(w, vs)
			"square":
				g["minimap_rect"] = HL.minimap_rect(w, vs)
		if id == "settings":
			g["ping_spot"] = HL.ping_spot(w, vs)
			g["ping_box_score_bar"] = HL.ping_box(w, vs, _score_bar(vs))
			g["ping_box_no_avoid"] = HL.ping_box(w, vs, Rect2())
		out[id] = g
	return out


func _layout_geometry() -> void:
	var def: Dictionary = HL.resolve({})
	var screens := []
	var cases: Array = []
	for vs: Vector2 in SCREENS:
		cases.append([vs, Vector2.ZERO])
	for vs: Vector2 in INSET_SCREENS:
		for ins: Vector2 in INSETS:
			cases.append([vs, ins])
	for c: Array in cases:
		var vs: Vector2 = c[0]
		HL.inset = c[1]
		screens.append({"vs": vs, "inset": c[1], "unit": HL.unit(vs), "score_bar": _score_bar(vs), "widgets": _widget_pixels(def, vs)})
	HL.inset = Vector2.ZERO
	# A gear the player moved to the right half: no ping chip beside it.
	var right_gear: Dictionary = def.settings.duplicate()
	right_gear.x = 0.9
	right_gear.a = "r"
	var right := {"widget": right_gear, "vs": Vector2(1280, 720), "ping_spot": HL.ping_spot(right_gear, Vector2(1280, 720)),
		"ping_box": HL.ping_box(right_gear, Vector2(1280, 720), _score_bar(Vector2(1280, 720)))}
	_check(right.ping_spot == null and (right.ping_box as Dictionary).is_empty(), "a gear in the right half has no ping chip")
	var compact: Dictionary = screens[SCREENS.size() + INSETS.size() - 1].widgets.settings.ping_box_score_bar
	_check(bool(compact.get("compact", false)), "a 100 px cutout on 16:9 makes the ping chip compact")
	# place(): positions at the screen's thirds (0.36 and 0.64 of the width: the anchor changes there),
	# its edges and beyond; each as the float32 Vector2 the HUD editor hands in.
	var places := []
	var place_cases: Array = []
	for vs: Vector2 in [Vector2(1280, 720), Vector2(1600, 720), Vector2(1280, 960)]:
		place_cases.append([vs, Vector2.ZERO])
	place_cases.append([Vector2(1560, 720), Vector2(64, 30)])
	for c: Array in place_cases:
		var vs: Vector2 = c[0]
		HL.inset = c[1]
		for fx: float in [-0.05, 0.0, 0.01, 0.2, 0.3599, 0.36, 0.3601, 0.5, 0.6399, 0.64, 0.6401, 0.8, 0.99, 1.0, 1.1]:
			for fy: float in [-0.1, 0.0, 0.03, 0.5, 0.99, 1.2]:
				var pos := Vector2(vs.x * fx, vs.y * fy)
				var w := {"x": 0.5, "y": 0.5, "s": 0.1, "o": 0.9, "a": "c", "id": "jump"}
				HL.place(w, pos, vs)
				places.append({"vs": vs, "inset": c[1], "pos": pos, "x": w.x, "y": w.y, "a": w.a})
	HL.inset = Vector2.ZERO
	_put("hud_layout_geometry.json", "scripts/hud_layout.gd in pixels: the default layout on each screen size vs (with a camera cutout HudLayout.inset, x left, y right); the ping chip beside the gear keeps clear of score_bar; place() of a widget to pos", {
		"screens": screens, "right_gear": right, "place": places})


## The layouts players have saved (tables from tests/run_tests.gd's _test_hud_close_up): [x, y, s, o, a].
func _saved_tables() -> Dictionary:
	var v1102 := {"joystick": [0.135, 0.75, 0.23, 0.8, "l"], "fire_r": [0.8624, 0.687, 0.17, 0.9, "r"],
		"fire_l": [0.044, 0.64, 0.13, 0.85, "l"], "scope": [0.964, 0.53, 0.104, 0.85, "r"], "freelook": [0.964, 0.4, 0.09, 0.85, "r"],
		"wall": [0.7904, 0.757, 0.098, 0.85, "r"], "jump": [0.964, 0.7, 0.115, 0.85, "r"], "crouch": [0.964, 0.9, 0.115, 0.85, "r"],
		"prone": [0.8952, 0.9, 0.115, 0.85, "r"], "sprint": [0.136, 0.49, 0.115, 0.85, "l"], "medkit": [0.1832, 0.897, 0.104, 0.85, "l"],
		"grenade": [0.7408, 0.9, 0.1, 0.85, "r"], "reload": [0.9, 0.47, 0.09, 0.85, "r"], "swap": [0.848, 0.47, 0.09, 0.85, "r"],
		"settings": [0.148, 0.04, 0.06, 0.9, "l"], "weapons": [0.9184, 0.1535, 0.108, 0.95, "r"], "minimap": [0.0625, 0.137, 0.27, 0.95, "l"],
		"speaker": [0.148, 0.125, 0.066, 0.9, "l"], "mic": [0.148, 0.21, 0.066, 0.9, "l"], "quickchat": [0.61, 0.355, 0.055, 0.9, "c"],
		"marker": [0.66, 0.354, 0.06, 0.9, "c"]}
	var v1110 := v1102.duplicate(true)
	v1110.weapons = [0.9224, 0.1535, 0.108, 0.95, "r"]
	v1110.repick = [0.7856, 0.145, 0.065, 0.95, "r"]
	var own := v1110.duplicate(true)
	own.reload = [0.55, 0.62, 0.18, 0.4, "c"]
	own.swap = [0.3, 0.3, 0.045, 0.6, "l"]
	own.speaker = [0.2, 0.3, 0.132, 0.9, "l"]
	own.marker = [0.7, 0.5, 0.03, 0.9, "c"]
	own.settings = [0.97, 0.05, 0.12, 0.9, "r"]
	own.scope = [0.9, 0.3, 0.052, 0.85, "r"]
	return {"1.10.2": v1102, "1.11.0": v1110, "own 1.11.0": own}


static func _from_table(table: Dictionary) -> Dictionary:
	var save := {"_v": 5}
	for id: String in table:
		var w: Array = table[id]
		save[id] = {"x": w[0], "y": w[1], "s": w[2], "o": w[3], "a": w[4]}
	return save


## What a save holds, by the case's name: a Dictionary is written as Game.write_json writes it; a
## String is the file's text as it is (damaged files); null: no such file.
func _migration_cases() -> Array:
	var t := _saved_tables()
	var old_sizes := {"_v": 5}
	for id: String in HL.OLD_SIZES:
		old_sizes[id] = {"s": HL.OLD_SIZES[id]}
	var sizes_1110 := {"_v": 5}
	for id: String in HL.SIZES_1110:
		sizes_1110[id] = {"s": HL.SIZES_1110[id]}
	var cases := [
		["no file", null, null],
		["an empty object", {}, null],
		["the default layout as saved", HL.to_save(HL.resolve({})), null],
		["1.10.2 as saved untouched", _from_table(t["1.10.2"]), null],
		["1.11.0 as saved untouched", _from_table(t["1.11.0"]), null],
		["a player's own 1.11.0 layout", _from_table(t["own 1.11.0"]), null],
		["an older version (4)", {"_v": 4, "fire_r": {"x": 0.3, "y": 0.3, "s": 0.2, "o": 0.5, "a": "c"}}, null],
		["no version", {"fire_r": {"x": 0.3}}, null],
		["the version as text", {"_v": "5", "fire_r": {"x": 0.3}}, null],
		["the version as an array", {"_v": [], "fire_r": {"x": 0.3}}, null],
		["version 5.5 (int() makes it 5)", {"_v": 5.5, "fire_r": {"x": 0.3}}, null],
		["a newer version (6)", {"_v": 6, "fire_r": {"x": 0.3, "y": 0.3, "s": 0.2, "o": 0.5, "a": "c"}, "future": {"x": 1}}, null],
		["PRONE at its old default place", {"_v": 5, "prone": {"x": 0.673, "y": 0.073, "s": 0.12, "o": 0.5, "a": "c"},
			"jump": {"x": 0.5, "y": 0.5, "a": "c"}}, null],
		["SWITCH at its old default place", {"_v": 5, "swap": {"x": 0.712, "y": 0.235, "s": 0.1, "o": 0.6, "a": "r"}}, null],
		["the weapon panel at its old default place, larger", {"_v": 5, "weapons": {"x": 0.9184, "y": 0.1535, "s": 0.13,
			"o": 0.5, "a": "r"}}, null],
		["the weapon panel at its old default place, its size", {"_v": 5, "weapons": {"x": 0.9184, "y": 0.1535, "s": 0.108,
			"o": 0.95, "a": "r"}}, null],
		["PRONE 0.0005 from its old place", {"_v": 5, "prone": {"x": 0.6735, "y": 0.0725, "a": "c"}}, null],
		["PRONE 0.0007 from its old place", {"_v": 5, "prone": {"x": 0.6737, "y": 0.073, "a": "c"}}, null],
		["PRONE at its old place, another anchor", {"_v": 5, "prone": {"x": 0.673, "y": 0.073, "a": "r"}}, null],
		["PRONE at its old place without an anchor", {"_v": 5, "prone": {"x": 0.673, "y": 0.073}}, null],
		["every widget at its oldest default size", old_sizes, null],
		["every widget at its 1.11.0 default size", sizes_1110, null],
		["out of range and wrongly typed", {"_v": 5, "fire_r": {"x": 2.0, "y": -1.0, "s": 9.0, "o": 3.0}, "jump": {"o": 0.12},
			"crouch": {"o": 0.0}, "scope": {"x": "left", "a": "up"}, "bogus": {}}, null],
		["sizes of the older, bigger defaults", {"_v": 5, "fire_r": {"s": 0.5}, "jump": {"s": 0.3}, "weapons": {"s": 0.2}}, null],
		["edge values", {"_v": 5, "joystick": {"s": 0.0, "o": -1}, "minimap": {"s": -5, "x": -3, "y": 99},
			"medkit": {"o": 0.1}, "grenade": {"o": 0.0999}, "settings": {"a": "x"}, "wall": {"a": 3}, "sprint": "not a widget",
			"reload": [1, 2], "swap": null, "fire_l": {"x": null, "y": true}, "freelook": {"x": 0.02, "y": 0.98, "o": 1.0},
			"marker": {"x": 0.0199, "y": 0.0399, "s": 0.0, "o": 0.1001}}, null],
		["unknown keys", {"_v": 5, "fire_r": {"x": 0.5, "y": 0.5, "s": 0.2, "o": 0.7, "a": "c", "zz": 1}, "bogus": {"x": 1},
			"_extra": "kept?"}, null],
		["CHANGE GUN placed by the player", {"_v": 5, "weapons": {"x": 0.09, "y": 0.5, "a": "l"},
			"repick": {"x": 0.5, "y": 0.5, "s": 0.065, "o": 0.9, "a": "c"}}, null],
		["broken file, no .bak", '{"_v": 5, "fire_r": {"x": 0.3', null],
		["broken file, its .bak whole", '{"_v": 5, "fire_r": {"x": 0.3', {"_v": 5, "fire_r": {"x": 0.31, "y": 0.6, "a": "c"}}],
		["an array, not an object", "[1, 2, 3]", null],
		["an empty file", "", null],
		["no file, its .bak whole", null, {"_v": 5, "jump": {"x": 0.5, "y": 0.5, "a": "c"}}],
		["text after the object", '{"_v": 5, "fire_r": {"x": 0.3}} x', null],
	]
	# A layout saved before CHANGE GUN was a widget: the button beside the moved weapon panel.
	for mp: Dictionary in [{"x": 0.09, "y": 0.5, "a": "l"}, {"x": 0.5, "y": 0.6, "a": "c"}, {"x": 0.7, "y": 0.3, "a": "r"},
			{"x": 0.9224, "y": 0.1535, "s": 0.2, "a": "r"}, {"x": 0.98, "y": 0.04, "s": 0.15, "a": "r"},
			{"x": 0.3, "y": 0.96, "s": 0.2, "a": "l"}, {"x": 0.02, "y": 0.5, "s": 0.216, "a": "l"},
			{"x": 0.2, "y": 0.5, "s": 0.054, "a": "l"}, {"x": 0.9224, "y": 0.1535, "s": 0.1083, "a": "r"}]:
		var save := {"_v": 5, "weapons": mp}
		cases.append(["CHANGE GUN beside the weapon panel at %s" % JSON.stringify(mp, "", true), save, null])
	return cases


func _layout_migrations() -> void:
	var dir := "user://make_hud_tmp"
	DirAccess.make_dir_recursive_absolute(dir)
	var path := dir + "/hud_layout.json"
	var kept: Dictionary = game.hud_layout
	var out := []
	for c: Array in _migration_cases():
		for p: String in [path, path + ".bak"]:
			if FileAccess.file_exists(p):
				DirAccess.remove_absolute(p)
		var texts := []
		for i in 2:
			var v: Variant = c[1 + i]
			var text: Variant = null
			if v is Dictionary:
				text = JSON.stringify(v, "\t")       # (as Game.write_json writes it)
			elif v is String:
				text = v
			if text != null:
				var f := FileAccess.open(path + ("" if i == 0 else ".bak"), FileAccess.WRITE)
				f.store_string(text)
				f.close()
			texts.append(text)
		# Game._ready: hud_layout = _load_json(HUD_PATH) (a Dictionary, else {}); then the HUD asks current().
		var read: Dictionary = GameCode.read_json(path)
		var read_from := "none"            # (the first of the file and its .bak that is a JSON object)
		for i in 2:
			var j := JSON.new()
			if texts[i] != null and j.parse(texts[i]) == OK and j.data is Dictionary:
				read_from = ["file", "bak"][i]
				_check(read == j.data, "%s: Game.read_json reads the %s" % [c[0], read_from])
				break
		_check(read_from != "none" or read.is_empty(), "%s: nothing to read reads as {}" % c[0])
		game.hud_layout = read
		var cur: Dictionary = HL.current()
		out.append({"name": c[0], "file": texts[0], "bak": texts[1], "read_from": read_from, "current": cur, "to_save": HL.to_save(cur)})
	game.hud_layout = kept
	for p: String in [path, path + ".bak"]:
		DirAccess.remove_absolute(p)
	DirAccess.remove_absolute(dir)
	var by := {}
	for e: Dictionary in out:
		by[e.name] = e
	var def: Dictionary = HL.resolve({})
	_check(_same_layout(by["no file"].current, def) and _same_layout(by["a newer version (6)"].current, def)
		and _same_layout(by["an older version (4)"].current, def), "older, newer and missing layouts load as the defaults")
	_check(is_equal_approx(float(by["version 5.5 (int() makes it 5)"].current.fire_r.x), 0.3), "version 5.5 is taken as 5")
	_check(is_equal_approx(float(by["broken file, its .bak whole"].current.fire_r.x), 0.31), "a broken file falls back to its .bak")
	_check(by["PRONE at its old default place"].current.prone.x == HL.DEFAULTS.prone.x, "PRONE at its old place takes the new")
	var custom := _custom_layout()
	_put("hud_layout_migrations.json", "What Godot makes of saved HUD layout files: each case's file and its .bak as written (null: no such file), which of them Game.read_json reads (read_from: file, bak or none; every JSON number reads as a float), HudLayout.current() then, and what the next HUD editor save would write (to_save). custom_layout: the player's own layout of from_godot/hud_layout.json as it was in memory", {
		"cases": out, "custom_layout": custom, "custom_to_save": HL.to_save(custom)})


## A player's own layout as the HUD editor holds it before SAVE: moved (place()), sized and faded,
## with values whose snapping to 0.0001 / 0.01 sits on a half step.
func _custom_layout() -> Dictionary:
	var lay: Dictionary = HL.resolve({})
	var vs := Vector2(1280, 720)
	HL.place(lay.fire_r, Vector2(1100.123, 500.789), vs)
	HL.place(lay.joystick, Vector2(201.5, 530.25), vs)
	HL.place(lay.minimap, Vector2(640.0, 90.0), vs)
	lay.fire_r.s = 0.18765
	lay.fire_r.o = 0.455
	lay.joystick.s = 0.12345
	lay.joystick.o = 0.625
	lay.minimap.o = 0.125
	lay.scope.x = 0.98765432
	lay.scope.y = 0.04
	lay.weapons.s = 0.2
	lay.repick.a = "c"
	lay.jump.o = 1.0
	lay.crouch.o = 0.1
	lay.medkit.s = 0.104999999
	return lay


## Two HUD editor saves by Game.write_json itself, in a scratch folder of user://: the default layout,
## then the player's own (the first save becomes hud_layout.json.bak); both files go to from_godot/ as
## they were written, once they read back.
func _two_saves() -> void:
	var dir := "user://make_hud_tmp"
	DirAccess.make_dir_recursive_absolute(dir)
	var path := dir + "/hud_layout.json"
	var all := [path, path + ".bak", path + ".tmp"]
	for p: String in all:
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(p)
	var def: Dictionary = HL.to_save(HL.resolve({}))
	var own: Dictionary = HL.to_save(_custom_layout())
	_check(GameCode.write_json(path, def) and GameCode.write_json(path, own), "Game.write_json saved twice")
	var text := FileAccess.get_file_as_string(path)
	var bak := FileAccess.get_file_as_string(path + ".bak")
	_check(text == JSON.stringify(own, "\t") and bak == JSON.stringify(def, "\t") and not FileAccess.file_exists(path + ".tmp"),
		"the second save is the file, the first its .bak")
	var back: Dictionary = GameCode.read_json(path)
	_check(_same_layout(HL.resolve(back), HL.resolve(own)), "the player's layout reads back as saved")
	files["from_godot/hud_layout.json"] = text
	files["from_godot/hud_layout.json.bak"] = bak
	for p: String in all:
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(p)
	DirAccess.remove_absolute(dir)


# ----------------------------------------------------------------------------------- hud_draw.gd

func _font_info(f: Font) -> Variant:
	if f is FontVariation:
		var fv := f as FontVariation
		var t := fv.variation_transform
		return {"variation_of": fv.base_font.resource_path.get_file(), "embolden": fv.variation_embolden,
			"transform": [t.x.x, t.x.y, t.y.x, t.y.y, t.origin.x, t.origin.y]}
	return {"file": f.resource_path.get_file()}


func _draw_helpers() -> void:
	var times := []
	for s: float in TIMES:
		times.append([s, HD.time_text(s)])
	_check(HD.time_text(0.0) == "00:00" and HD.time_text(61.0) == "01:01" and HD.time_text(1.0011) == "00:02", "time_text")
	var icon_names := []
	for d: Dictionary in [{}, {"icon": "weapon_smg"}, {"icon": ""}, {"icon": "weapon_lever"}, {"name": "AR", "icon": "weapon_sniper"}]:
		icon_names.append([d, HD.weapon_icon_name(d)])
	var weapon_tex := []
	# (every gun's own icon, Weapons.icons(): main has no weapon_sg_lever and no pump gun fallback for it any more)
	for n: String in ["weapon_ar", "weapon_smg", "weapon_lever", "weapon_sg", "weapon_pistol", "weapon_sniper", "weapon_ak",
			"weapon_groza", "weapon_bizon", "weapon_m1917", "weapon_sks", "weapon_kar98k", "weapon_sidearm", "weapon_none", ""]:
		weapon_tex.append([n, HD.weapon_tex({"icon": n})])
	# tex(): in this order (a name that failed once is remembered as failed; its fallback is asked each time).
	var tex := []
	for c: Array in [["v_fire", ""], ["no_such_icon", ""], ["no_such_icon", "v_skull"], ["", ""], ["", "weapon_ar"],
			["v_change_gun", "v_fire"], ["no_such_icon", "also_missing"]]:
		tex.append([c[0], c[1], HD.tex(c[0], c[1])])
	var alphas := []
	for a: float in [-0.1, 0.0, 0.003, 0.1, 0.2, HD.BTN_BG.a * 0.85, HD.SMALL_BG.a * 0.9, HD.BTN_BG.a, HD.SMALL_BG.a,
			HD.BTN_BG_PRESSED.a, 0.5, HD.DISC_INNER * HD.DISC_INNER, 0.7, 0.8, HD.FIRE_BG.a, 0.95, 0.99, 1.0, 1.2]:
		alphas.append([a, HD.two_tone_alphas(a)])
	var faces := {}
	for kind: String in FONT_KINDS + ["unknown_kind"]:
		faces[kind] = _font_info(HD.face(kind))
	var metrics := {}
	for kind: String in FONT_KINDS:
		var f: Font = HD.face(kind)
		var by_size := {}
		for size: int in FONT_SIZES:
			var widths := {}
			for s: String in SAMPLES:
				widths[s] = f.get_string_size(s, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x
			by_size[str(size)] = {"ascent": f.get_ascent(size), "descent": f.get_descent(size), "height": f.get_height(size),
				"widths": widths}
		metrics[kind] = by_size
	var tw := []
	for c: Array in [["999 ms", 15, "bold"], ["999 ms", 12, "bold"], ["FIRE", 4, "bold"], ["FIRE", 6, "bold"], ["", 20, "bold"],
			["12:34", 30, "light"], ["x2", 18, "heavy"], ["Eliminated", 16, "semi"], ["3", 12, "number"]]:
		tw.append([c[0], c[1], c[2], HD.text_width(c[0], c[1], c[2])])
	var pw := []
	for c: Array in [[[["Wolf", HD.BLUE], [" eliminated ", Color.WHITE], ["Bot 2", HD.ORANGE]], 18, "bold"],
			[[], 18, "bold"], [[["", Color.WHITE], ["A", Color.WHITE]], 3, "heavy"]]:
		pw.append([c[0], c[1], c[2], HD.parts_width(c[0], c[1], c[2])])
	# what text_width / parts_width measured: the texts in the face of their kind at maxi(size, 6), the size
	# hud_draw.gd measures at (the draw cases show it: text() of size 4 draws at 6)
	for c: Array in tw:
		_measure(String(c[2]), maxi(int(c[1]), 6), [String(c[0])])
	for c: Array in pw:
		var parts := []
		for p: Array in c[0]:
			parts.append(String(p[0]))
		_measure(String(c[2]), maxi(int(c[1]), 6), parts)
	var icons := {}
	var icon_sha := {}
	var names := Array(DirAccess.get_files_at("res://assets/ui/icons/")).filter(func(n: String) -> bool: return n.ends_with(".png"))
	names.sort()
	for n: String in names:
		var t: Texture2D = load("res://assets/ui/icons/" + n)
		icons[n.get_basename()] = t.get_size()
		icon_sha[n.get_basename()] = FileAccess.get_sha256("res://assets/ui/icons/" + n)
	_check(icons.size() >= 50 and icons.has("v_fire"), "the HUD icons load (%d)" % icons.size())
	_check(icon_sha.values().all(func(h: String) -> bool: return h.length() == 64), "every icon file hashes")
	var consts := {}
	var cm: Dictionary = HD.get_script_constant_map()
	for k: String in cm:
		if not (cm[k] is Object):
			consts[k] = cm[k]
	_put("hud_draw_helpers.json", "scripts/hud_draw.gd's helpers that draw nothing, each [inputs..., result] in the order called (tex() remembers a name that failed); face(kind) as a font file or a variation of one; the fonts' metrics (get_ascent, get_descent, get_height, get_string_size(...).x of samples) per kind and size; the icons' sizes in px; the SHA-256 of each icon file (assets/ui/icons/<name>.png)", {
		"constants": consts, "time_text": times, "weapon_icon_name": icon_names, "weapon_tex": weapon_tex, "tex": tex,
		"two_tone_alphas": alphas, "face": faces, "text_width": tw, "parts_width": pw, "font_metrics": metrics, "icons": icons,
		"icon_sha256": icon_sha})


## The drawing helpers' cases: [function, arguments after the canvas]. Each runs on a fresh Recorder.
func _draw_cases() -> Array:
	var c := Vector2(640.5, 360.25)
	var fire: Texture2D = HD.tex("v_fire")
	var gear: Texture2D = HD.tex("v_settings")
	var ar: Texture2D = HD.tex("weapon_ar")
	var white := Color(1, 1, 1, 0.8)
	var parts := [["Wolf", HD.BLUE], [" eliminated ", Color.WHITE], ["Bot 2", HD.ORANGE]]
	return [
		["ring", [c, 50.0, white, 3.0]],
		["ring", [c, 50.0, white, 3.0, 0.25]],
		["ring", [c, 50.0, white, 3.0, 0.1]],
		["ring", [c, 50.0, white, 3.0, 0.5, 0.0]],
		["ring", [c, 50.0, white, 3.0, 1.5]],
		["ring", [c, 50.0, white, 3.0, 0.0]],
		["ring", [c, 50.0, white, 3.0, -0.5]],
		["ring", [c, 50.0, Color(1, 1, 1, 0.003), 3.0]],
		["ring", [c, 50.0, Color(1, 1, 1, 0.0031), 3.0]],
		["disk", [c, 20.0, Color(0, 0, 0, 0.5)]],
		["disk", [c, 20.0, Color(0, 0, 0, 0.003)]],
		["disk", [c, 20.0, Color(0, 0, 0, 0.0031)]],
		["two_tone", [c, 40.0, Color(HD.BTN_BG, HD.BTN_BG.a * 0.85)]],
		["two_tone", [c, 40.0, Color(HD.FIRE_BG, 0.95)]],
		["two_tone", [c, 40.0, Color(HD.BTN_BG, 0.0)]],
		["button", [c, 40.0, fire, 0.85]],
		["button", [c, 40.0, fire, 0.85, true]],
		["button", [c, 40.0, fire, 0.85, false, true]],
		["button", [c, 40.0, fire, 0.85, false, false, false]],
		["button", [c, 40.0, fire, 0.85, true, true, false]],
		["button", [c, 40.0, fire, 0.6, false, false, true, 0.5, Vector2(3, -2)]],
		["button", [c, 48.0, fire, 0.9, false, false, true, 0.62, Vector2.ZERO, HD.FIRE_BG]],
		["button", [c, 48.0, fire, 0.9, true, false, true, 0.62, Vector2.ZERO, HD.FIRE_BG]],
		["button", [c, 40.0, null, 0.85]],
		["button", [c, 40.0, fire, 0.0]],
		["small_disc", [c, 20.0, 0.9]],
		["small_disc", [c, 20.0, 0.9, true]],
		["small_disc", [c, 20.0, 0.5]],
		["glyph_button", [c, 20.0, gear, 0.9]],
		["glyph_button", [c, 20.0, gear, 0.9, true]],
		["glyph_button", [c, 20.0, gear, 0.9, false, 0.8, true]],
		["item_arc", [c, 38.0, 0.85]],
		["item_arc", [c, 38.0, 0.85, true]],
		["item_arc", [c, 38.0, 0.85, false, false]],
		["item_arc", [c, 20.0, 0.5]],
		["fire_frame", [c, 61.2, 0.9]],
		["fire_frame", [c, 61.2, 0.9, 1.15]],
		["fire_frame", [c, 61.2, 0.9, 1.21]],
		["fire_frame", [c, 61.2, 0.9, 1.3]],
		["fire_frame", [c, 30.0, 0.5]],
		["slot_rect", [Rect2(1000, 40, 180, 60), 12.0, Color(HD.SLOT_BG, 0.7)]],
		["slot_rect", [Rect2(1000, 40, 180, 60), 50.0, Color(HD.SLOT_BG, 0.7)]],
		["slot_rect", [Rect2(1000, 40, 180, 60), 12.0, Color(HD.SLOT_BG, 0.003)]],
		["plate", [Rect2(400, 200, 480, 40)]],
		["plate", [Rect2(400, 200, 480, 40), 0.3]],
		["count_badge", [c, 38.0, 2, 0.85]],
		["count_badge", [c, 38.0, 0, 0.85]],
		["count_badge", [c, 50.0, 12, 1.0]],
		["count_badge", [c, 41.0, -1, 0.5]],
		["slanted", [100.0, 300.0, 50.0, 24.0, -8.0, Color(0, 0, 0, 0.6)]],
		["slanted", [100.0, 300.0, 50.0, 24.0, 8.0, HD.YELLOW]],
		["slanted", [100.0, 300.0, 50.0, 24.0, 8.0, Color(1, 1, 1, 0.003)]],
		["corner_brackets", [Rect2(100, 100, 200, 120), 14.0, HD.GOLD]],
		["corner_brackets", [Rect2(100, 100, 200, 120), 14.0, HD.GOLD, 3.0]],
		["band", [Rect2(10, 20, 300, 30), Color(0, 0, 0, 0), Color(0, 0, 0, 0.7)]],
		["vband", [Rect2(10, 20, 300, 30), Color(1, 0, 0, 1), Color(0, 0, 1, 0.5)]],
		["close_button", [c, 28.0]],
		["close_button", [c, 28.0, 0.5]],
		["close_button", [c, 10.0]],
		["icon", [ar, c, Vector2(60, 60), Color(1, 1, 1, 0.9)]],
		["icon", [ar, c, Vector2(200, 40), Color(1, 1, 1, 0.9)]],
		["icon", [fire, c, Vector2(30, 50), HD.ON_INK]],
		["icon", [null, c, Vector2(60, 60), Color.WHITE]],
		["icon", [fire, c, Vector2(60, 60), Color(1, 1, 1, 0.003)]],
		["text", ["FIRE", Vector2(100, 50), 20, Color.WHITE]],
		["text", ["FIRE", Vector2(100, 50), 20, Color.WHITE, 0]],
		["text", ["FIRE", Vector2(100, 50), 20, Color.WHITE, 2]],
		["text", ["999 ms", Vector2(100.5, 50.25), 15, Color(1, 1, 1, 0.8), 1, 2]],
		["text", ["Eliminated", Vector2(100, 50), 18, HD.FEED_ELIM, 0, 3, "semi", Color(0.1, 0, 0, 0.5)]],
		["text", ["12:34", Vector2(640, 30), 30, Color.WHITE, 1, 0, "light"]],
		["text", ["x2", Vector2(640, 30), 24, HD.YELLOW, 1, 2, "heavy"]],
		["text", ["3", Vector2(640, 30), 13, Color.WHITE, 1, 2, "number"]],
		["text", ["WOLF", Vector2(640, 30), 40, Color.WHITE, 1, 0, "title"]],
		["text", ["tiny", Vector2(640, 30), 4, Color.WHITE]],
		["text", ["", Vector2(640, 30), 20, Color.WHITE]],
		["text", ["gone", Vector2(640, 30), 20, Color(1, 1, 1, 0.003)]],
		["text", ["faint", Vector2(640, 30), 20, Color(1, 1, 1, 0.0031)]],
		["text_parts", [parts, Vector2(640, 100), 18]],
		["text_parts", [parts, Vector2(640, 100), 18, 0]],
		["text_parts", [parts, Vector2(640, 100), 18, 2, 2]],
		["text_parts", [parts, Vector2(640, 100), 18, 1, 2, "heavy", 0.5]],
		["text_parts", [parts, Vector2(640, 100), 18, 1, 0, "bold", 0.0]],
		["text_parts", [[["Wolf", HD.BLUE], [" hidden ", Color(1, 1, 1, 0.0)], ["", Color.WHITE], ["Bot", HD.ORANGE]],
			Vector2(640, 100), 18]],
	]


func _draw_calls() -> void:
	var out := []
	for c: Array in _draw_cases():
		var rec := Recorder.new()
		var ret: Variant = HD.callv(c[0], [rec] + c[1])
		out.append({"fn": c[0], "args": c[1], "calls": rec.calls, "ret": ret})
	var ring: Dictionary = out[0]
	_check(ring.calls.size() == 1 and ring.calls[0].point_count == 72, "ring() draws one 72-point arc")
	_check(out.filter(func(e: Dictionary) -> bool: return e.fn == "text" and String(e.args[0]) == "").front().calls.is_empty(),
		"text() draws nothing for an empty string")
	# The metrics the text helpers laid those calls out with (and text_width / parts_width measured with, above):
	# for each face kind and size they drew or measured text in, get_ascent, get_descent and the width
	# (get_string_size(...).x) of every text they measured (the texts of text() and of text_parts()'s parts, drawn
	# or not, and every text drawn).
	for e: Dictionary in out:
		var texts := []
		if e.fn == "text":
			texts.append(String(e.args[0]))
		elif e.fn == "text_parts":
			for p: Array in e.args[0]:
				texts.append(String(p[0]))
		for call: Dictionary in e.calls:
			if call.op == "draw_string":
				texts.append(String(call.text))
				_measure(String(font_kind[call.font]), int(call.font_size), texts)
		if e.calls.is_empty() and not texts.is_empty():
			_measure("", 0, texts)
	var sorted_texts := measured_texts.keys()
	sorted_texts.sort()
	var text_metrics := {}
	for kind: String in measured:
		var f: Font = HD.face(kind)
		var by_size := {}
		var sizes: Array = (measured[kind] as Dictionary).keys()
		sizes.sort()
		for size: int in sizes:
			var widths := {}
			for t: String in sorted_texts:
				widths[t] = f.get_string_size(t, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x
			by_size[str(size)] = {"ascent": f.get_ascent(size), "descent": f.get_descent(size), "widths": widths}
		text_metrics[kind] = by_size
	# what text() returned is the width these metrics give its text
	for e: Dictionary in out:
		if e.fn == "text" and not e.calls.is_empty():
			var drawn: Dictionary = e.calls.back()
			var m: Dictionary = text_metrics[String(font_kind[drawn.font])][str(int(drawn.font_size))]
			_check(float(e.ret) == float(m.widths[String(e.args[0])]), "text_metrics give text()'s width of %s" % e.args[0])
	_check(text_metrics.has("light") and text_metrics.has("number") and text_metrics.has("heavy"), "text_metrics of every face drawn")
	_check(text_metrics["heavy"].has("6") and text_metrics["number"].has("12"), "text_metrics of what text_width / parts_width measured")
	_put("hud_draw_calls.json", "The CanvasItem calls scripts/hud_draw.gd's drawing helpers make: each case is a helper (fn), its arguments after the canvas (args) and every call it made, in order, with Godot's parameter names (calls), and what it returned (ret); text_metrics: per face kind and font size the cases (and hud_draw_helpers.json's text_width / parts_width) drew or measured text in, the font's get_ascent, get_descent and get_string_size(text).x of every text they measure", {
		"cases": out, "text_metrics": text_metrics})


# ------------------------------------------------------------------------------------- draw_arc

## Godot 4.7's CanvasItem::draw_arc: point i of n at the angle start + i / (n - 1) * the arc's span
## (end - start, clamped to one turn either way), in float32 (real_t), as a polyline.
static func arc_points(center: Vector2, radius: float, start: float, end: float, n: int) -> PackedVector2Array:
	var span := f32(clampf(f32(end) - f32(start), -TAU, TAU))
	var pts := PackedVector2Array()
	for i in n:
		var theta := f32(f32(f32(i / f32(n - 1.0)) * span) + f32(start))
		pts.append(center + Vector2(cos(theta), sin(theta)) * f32(radius))
	return pts


func _arc_points() -> void:
	var c := Vector2(640.5, 360.25)
	var specs := [
		[c, 50.0, -PI * 0.5, -PI * 0.5 + TAU, 72],              # ring(): a full ring
		[c, 50.0, -PI * 0.5, -PI * 0.5 + TAU * 0.25, 18],       # ring(): a quarter (maxi(12, int(72 * frac)))
		[c, 50.0, -PI * 0.5, -PI * 0.5 + TAU * 0.1, 12],
		[c, 36.5, deg_to_rad(96.0), deg_to_rad(318.0), 40],     # item_arc()
		[c, 61.0, 0.0, TAU, 72],                                # fire_frame(): the band
		[c, 59.5, 0.0, TAU, 96],                                # fire_frame(): the ring
		[Vector2.ZERO, 100.0, 0.0, PI * 0.5, 2],
		[Vector2.ZERO, 100.0, -PI * 0.25, PI * 0.25, 3],        # the middle point at angle 0: steps end at `end`
		[Vector2.ZERO, 100.0, 0.0, TAU, 3],                     # a full turn ends where it starts
		[Vector2.ZERO, 100.0, 0.0, TAU, 5],
		[Vector2.ZERO, 100.0, 0.0, 3.0 * PI, 3],                # more than a turn: clamped to one
		[Vector2.ZERO, 100.0, 0.0, -3.0 * PI, 3],
		[Vector2.ZERO, 100.0, 0.0, -PI, 3],                     # negative: up on screen (y down)
		[Vector2.ZERO, 100.0, PI, 0.0, 4],
	]
	var nodes := []
	for s: Array in specs:
		var nd := ArcNode.new()
		nd.spec = s
		root.add_child(nd)
		nodes.append(nd)
	await process_frame
	await process_frame
	var out := []
	for i in specs.size():
		var s: Array = specs[i]
		var pts := arc_points(s[0], s[1], s[2], s[3], s[4])
		var lo := pts[0]
		var hi := pts[0]
		for p in pts:
			lo = lo.min(p)
			hi = hi.max(p)
		var godot := RenderingServer.debug_canvas_item_get_rect((nodes[i] as Node2D).get_canvas_item())
		var near := godot.position.distance_to(lo) < 0.001 and godot.end.distance_to(hi) < 0.001
		_check(near, "draw_arc %s: Godot's canvas bounds %s, the steps' %s" % [str(s), godot, Rect2(lo, hi - lo)])
		out.append({"center": s[0], "radius": s[1], "start_angle": s[2], "end_angle": s[3], "point_count": s[4],
			"points": pts, "godot_bounds": godot})
	for nd in nodes:
		(nd as Node).free()
	_put("draw_arc_points.json", "CanvasItem.draw_arc(center, radius, start_angle, end_angle, point_count, ...) draws a polyline through points: point i at the angle start + i / (point_count - 1) * clamp(end - start, -TAU, TAU), center + (cos, sin) * radius, in float32 (angles in radians, y down); godot_bounds is the box of the points Godot's own canvas measured (RenderingServer.debug_canvas_item_get_rect, [x, y, w, h])", {
		"cases": out})
