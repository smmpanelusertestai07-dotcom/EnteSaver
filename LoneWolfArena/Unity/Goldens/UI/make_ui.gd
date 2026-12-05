extends SceneTree
## The ui lane's goldens for the Unity port (PLAN 3.5): what the Godot game's own code gives, made by
## Godot 4.7.2 headless from the lane's worktree copy of the game at the pin. It writes, into the
## folder given after "--" (the lane keeps them in LoneWolfArena/Unity/Goldens/UI):
##   ui_kit.json     scripts/ui.gd: the colour and size constants, the font file each kind resolves
##                   to, every kit function's controls as Godot builds them (sizes, colours, texts,
##                   fonts, style boxes, the tap sound and its volume), the hero button's outline and
##                   drawing, the chamfer outlines and the slider grip's pixels
##   ui_screen.json  Godot's stretch (canvas_items + expand over 1280 x 720) for given window sizes and
##                   ui.gd's safe-area margins (safe_margins, keep_clear_of_cutout, pad_clear_of_cutout)
##                   for given camera cutouts on those screens
##   loading.json    scripts/loading.gd: its timings, tips, topics and layout numbers, the percent text,
##                   the progress steps, frame-by-frame boot and match timelines, the match card's
##                   texts, the logo's place, the boot and match screens' control trees and the
##                   progress line's drawing
## Run (no machine path ends up in the output):
##   XDG_DATA_HOME=<scratch>/ui/xdg godot --headless --path <worktree>/LoneWolfArena --import   (once)
##   XDG_DATA_HOME=<scratch>/ui/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/UI/make_ui.gd -- <worktree>/LoneWolfArena/Unity/Goldens/UI
## then restore any tracked .import file the run touched (git status). Exit code 0 = all written.
## With "--check" after the folder it writes nothing and compares instead: exit code 0 when the
## files there are what this pin gives, 1 (and the differing files named) when they are not, as
## after the pin moved past a change to a source file (regenerate them then).
## The game's scripts name the autoloads (Game, Audio), which a "-s" script cannot see when it is
## compiled (that happens before they are registered): so this script names no game class; it loads
## ui.gd, loading.gd and intro_sting.gd once the autoloads are in the tree and calls them through
## the script objects. Drawing (the hero button, the progress line), the safe margins (which read
## DisplayServer) and the slider grip (its pixels: the Image before it becomes a texture) are recorded
## by running those functions' OWN source, cut from the game's file at run time, with only their
## canvas, DisplayServer, clock and texture calls pointed at recorders; the frame loops of
## _process_boot and _process_match are mirrored here around the file's real static functions, and
## the mirrored lines are checked to be still in the file. If the source no longer has the expected
## shape the run stops with an error: update this script when the pin moves.

const PIN := "19eeff1"
const SRC_UI := "res://scripts/ui.gd"
const SRC_LOADING := "res://scripts/loading.gd"
const SRC_INTRO := "res://scripts/intro_sting.gd"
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
var _ui_rec = null             # ui.gd's own functions with their canvas / DisplayServer calls recorded
var _ld_rec = null             # loading.gd's draw_line_bar recorded, and its screens built without loads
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

	func draw_colored_polygon(pts: PackedVector2Array, c: Color, _uvs := PackedVector2Array(), _tex: Texture2D = null) -> void:
		ops.append(["colored_polygon", pts, c])

	func draw_polyline(pts: PackedVector2Array, c: Color, width := -1.0, aa := false) -> void:
		ops.append(["polyline", pts, c, width, aa])


func _process(_delta: float) -> bool:
	if not _started:
		_started = true
		_run()
	return false


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var check := args.size() == 2 and args[1] == "--check"
	if not (args.size() == 1 or check) or not DirAccess.dir_exists_absolute(args[0]):
		push_error("usage: godot --headless --path <game> -s make_ui.gd -- <existing output folder> [--check]")
		quit(2)
		return
	_game = root.get_node_or_null("Game")
	_audio = root.get_node_or_null("Audio")
	_ui = load(SRC_UI)
	_ld = load(SRC_LOADING)
	_intro = load(SRC_INTRO)
	if _game == null or _audio == null or _ui == null or _ld == null or _intro == null:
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
	if _fails > 0:
		push_error("make_ui: %d failure(s); nothing written" % _fails)
		quit(1)
		return
	var out: String = args[0]
	var files := {"ui_kit.json": kit, "ui_screen.json": screen, "loading.json": loading}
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
	print("make_ui: wrote ui_kit.json, ui_screen.json and loading.json (pin %s)" % PIN)
	quit(1 if _fails > 0 else 0)


func _fail(why: String) -> void:
	_fails += 1
	push_error("make_ui: " + why)


## `sources`: every Godot file the values come from (a pin move past a change to one = regenerate).
func _head(what: String, sources: Array) -> Dictionary:
	return {"pin": PIN, "made_by": "LoneWolfArena/Unity/Goldens/UI/make_ui.gd", "godot": Engine.get_version_info().string,
		"what": what, "sources": sources}


# ---------------------------------------------------------------- recorders (the game's own source)

## `static func <fname>(` of the file at `path`, up to the next line that starts in column 0.
func _cut(path: String, fname: String) -> String:
	var head := "static func %s(" % fname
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
		+ "button's outline and drawing, chamfer outlines, the slider grip",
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
	return out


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
