extends SceneTree
## Goldens/UI/make_lobby.gd (sp-fixnow, the lobby's goldens): the constants of the Godot lobby's three
## scripts as Godot 4.7.2 itself evaluates them, for the Unity ports to be held to (Tests/UI/LobbyGoldenTests
## and Tests/App/LobbyStageGoldenTests read lobby.json): scripts/lobby.gd (the stage, the line-up, the
## lights, the mode art, the chat and voice places, the card, the pills, the gates), scripts/lobby_dialogs.gd
## (SELECT MODE, the size box) and scripts/lobby_coins.gd (the wallet bar, the pills, the coins pages' sizes
## and texts). Each script's get_script_constant_map(), every constant as the game has it after its own
## expressions ran (PI - 0.12, PILL_W * 2.0 + PILL_GAP, Vector2(170, UI.TOUCH_MIN)):
##   a float or an int    a JSON number (a float at full precision: 17 digits, so a C# double reads the
##                        exact value back; (float) of it is a Unity float the game's float32 maths had)
##   a text               a JSON string
##   a Color              [r, g, b, a]; a Vector2 / Vector3 its parts; a Rect2 [x, y, w, h]; an Array a
##                        list; a Dictionary an object (its keys as texts)
##   a loaded file        {"res": its res:// path} (a texture, a script); an inner class is left out (code)
## It writes lobby.json into the folder given after "--": the pin, the Godot version, the SHA-256 of each
## source and the constants by script, one key per line, sorted. Run (no machine path ends up in the output):
##   XDG_DATA_HOME=<scratch>/xdg godot --headless --path <worktree>/LoneWolfArena --import   (once)
##   XDG_DATA_HOME=<scratch>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/UI/make_lobby.gd -- <worktree>/LoneWolfArena/Unity/Goldens/UI
## then restore any tracked .import file the run touched (git status). Exit code 0 = written. With
## "--check" after the folder it writes nothing and compares: 0 when lobby.json is what this pin gives, 1
## when it is not (after the pin moved past a change to a source: make it again and update the tests).
## The scripts name the autoloads (Game, Audio), which a "-s" script cannot see when it is compiled: they
## are loaded once the autoloads are in the tree, and nothing here names a game class.

const PIN := "45b75c41"     # the last commit of the three sources below
const MAKER := "LoneWolfArena/Unity/Goldens/UI/make_lobby.gd"
const SOURCES := ["scripts/lobby.gd", "scripts/lobby_dialogs.gd", "scripts/lobby_coins.gd"]
const OUT := "lobby.json"

var _started := false
var _fails := 0


func _process(_delta: float) -> bool:
	if not _started:
		_started = true
		_run()
	return false


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var check := args.size() == 2 and args[1] == "--check"
	if not (args.size() == 1 or check) or not DirAccess.dir_exists_absolute(args[0]):
		push_error("usage: godot --headless --path <game> -s make_lobby.gd -- <existing output folder> [--check]")
		quit(2)
		return
	if root.get_node_or_null("Game") == null or root.get_node_or_null("Audio") == null:
		_fail("the game's autoloads are not in the tree")
		quit(1)
		return
	var constants := {}
	var sha := {}
	for src: String in SOURCES:
		var script := load("res://" + src) as Script
		if script == null:
			_fail("%s did not load" % src)
			continue
		var values := {}
		var map: Dictionary = script.get_script_constant_map()
		for k: Variant in map:
			var v: Variant = map[k]
			if v is Script and (v as Script).resource_path.get_file() == "":
				continue                # an inner class (class PillFx: ...): code, not a value
			values[str(k)] = _value(v, "%s %s" % [src, k])
		constants[src] = values
		sha[src] = FileAccess.get_sha256("res://" + src)
	if _fails > 0:
		push_error("make_lobby: %d failure(s); nothing written" % _fails)
		quit(1)
		return
	var data := {
		"about": "The constants of the Godot lobby's scripts, as Godot evaluates them (make_lobby.gd's head says how each is written).",
		"pin": PIN, "made_by": MAKER, "godot": Engine.get_version_info().string, "sources": sha,
		"constants": constants}
	var path: String = args[0].path_join(OUT)
	if check:
		var same := FileAccess.get_file_as_string(path) == _text(data)
		if same:
			print("make_lobby: %s is what pin %s gives" % [OUT, PIN])
		else:
			push_error("make_lobby: %s is not what pin %s gives (make it again)" % [OUT, PIN])
		quit(0 if same else 1)
		return
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		_fail("cannot write %s" % path)
		quit(1)
		return
	f.store_string(_text(data))
	f.close()
	print("make_lobby: wrote %s (pin %s, %d constants)" % [OUT, PIN, _count(constants)])
	quit(0)


func _fail(why: String) -> void:
	_fails += 1
	push_error("make_lobby: " + why)


func _count(constants: Dictionary) -> int:
	var n := 0
	for src: String in constants:
		n += (constants[src] as Dictionary).size()
	return n


## A constant's value as JSON data (the head says how).
func _value(v: Variant, what: String) -> Variant:
	match typeof(v):
		TYPE_NIL, TYPE_BOOL, TYPE_INT, TYPE_FLOAT, TYPE_STRING:
			return v
		TYPE_STRING_NAME, TYPE_NODE_PATH:
			return str(v)
		TYPE_COLOR:
			var c: Color = v
			return [c.r, c.g, c.b, c.a]
		TYPE_VECTOR2:
			return [v.x, v.y]
		TYPE_VECTOR2I:
			return [v.x, v.y]
		TYPE_VECTOR3:
			return [v.x, v.y, v.z]
		TYPE_VECTOR3I:
			return [v.x, v.y, v.z]
		TYPE_RECT2, TYPE_RECT2I:
			return [v.position.x, v.position.y, v.size.x, v.size.y]
		TYPE_ARRAY, TYPE_PACKED_STRING_ARRAY, TYPE_PACKED_FLOAT32_ARRAY, TYPE_PACKED_FLOAT64_ARRAY, \
				TYPE_PACKED_INT32_ARRAY, TYPE_PACKED_INT64_ARRAY, TYPE_PACKED_VECTOR2_ARRAY, TYPE_PACKED_COLOR_ARRAY:
			var out := []
			for e: Variant in v:
				out.append(_value(e, what))
			return out
		TYPE_DICTIONARY:
			var out := {}
			for k: Variant in v:
				out[str(k)] = _value(v[k], what)
			return out
		TYPE_OBJECT:
			if v is Resource and (v as Resource).resource_path != "":
				return {"res": (v as Resource).resource_path}
	_fail("%s: a value this maker does not write (%s)" % [what, type_string(typeof(v))])
	return null


# ---------------------------------------------------------------- JSON text (as make_ui.gd's)

## One key per line (sorted), short arrays on one line, floats at full precision (17 digits).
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
		for e: Variant in a:
			parts.append(ind + "\t" + _json(e, ind + "\t"))
		return "[\n" + ",\n".join(parts) + "\n" + ind + "]"
	return JSON.stringify(v, "", true, true)


func _text(data: Dictionary) -> String:
	return _json(data) + "\n"
