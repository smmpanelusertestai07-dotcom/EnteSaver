extends SceneTree
## THE REVERSE GOLDEN of the save files (PLAN 2.5g, 3.5; the Unity port's data lane, STEP 3b): the Godot
## fallback build (PLAN 10.5) must be able to take over a phone the Unity build has used. Each folder of
## Goldens/Save/from_unity/ is such a phone: the settings, profile and HUD layout files (with the .bak and
## .tmp of write_json) the Unity build left there, written by its C# port (Tests/Save/FromUnityTests.cs,
## FromUnity.Phones; its profiles signed with Guard keyed for make_save.gd's test device, TEST_ID and the
## secret "dev"). This script puts each phone into user:// (cleaned first) and runs on it the loads of
## autoload/game.gd _ready at the pin, with the game's own code and nothing else:
##   settings = DEFAULT_SETTINGS.duplicate(true); _apply_saved_settings(_load_json(SETTINGS_PATH))
##   _load_profile()     (Guard.verify_dict; a profile whose signature fails is saved over at once)
##   hud_layout = _load_json(HUD_PATH), which scripts/hud_layout.gd current() takes
## (start_auto_graphics, the device's first guess of a graphics level, is left out, as in make_save.gd).
## It writes into from_unity/read_by_godot.json what Godot read: the files it was given (size, SHA-256),
## the file read_json took for each save, what Game holds after the loads (value and Godot type of every
## part), whether Guard verified the profile and the text both games sign, Guard's flags, HudLayout's
## current() layout, whether the loads left the phone's files as they were, and whether Godot's own save
## of what it holds (persist_settings, save_profile, the HUD editor's save_hud_layout(HudLayout.to_save(
## HudLayout.current()))) writes the very bytes of the file it read. FromUnityTests holds that to what the
## Unity game held when it wrote each phone and to what the port reads from the same files.
##
## Run it with Godot 4.7.2 on a worktree whose Godot files are the pin's (PIN), with the lane's own
## user folder (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/data/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Save/read_from_unity.gd -- \
##       <worktree>/LoneWolfArena/Unity/Goldens/Save [--check]
## after the phones were made again (WA_MAKE_GOLDENS=save, FromUnityGoldenMaker; Tools/ported_from/data.txt).
## --check writes nothing into the goldens: it reads the phones and compares with read_by_godot.json.
## Exit code 0: read_by_godot.json written (or, with --check, the same) and every phone taken as written;
## 1: a self-check failed ("[reverse] FAIL" lines: a phone Godot did not take as the Unity game left it,
## read_by_godot.json still written so the tests show how; or --check found a difference); 2: wrong
## arguments, no phones, or a user folder that is not the run's own (then it touched no file).
## Deterministic: a second run writes the same bytes. It writes and deletes the three saves and their
## .bak and .tmp in the run's user folder: that is why it stops unless XDG_DATA_HOME names an absolute
## folder of the run's own (as make_save.gd's _user_folder_problem).

## The commit of the Godot files the phones were last read with: the game at 1.14.1 and later (settings v12, which the
## Unity build writes since sp-release ported it; up to then make_save.gd's pin 19eeff1).
const PIN := "09a26717"
const TEST_ID := "test-device-0001"
const TEST_SECRET := "dev"          # guard.gd's secret when a build has none of 32+ characters
const FOLDER := "from_unity"
const OUT := "read_by_godot.json"
const SAVES := ["settings.json", "profile.json", "hud_layout.json"]
const LOADERS := "autoload/game.gd _ready: _apply_saved_settings(_load_json(SETTINGS_PATH)), _load_profile() " \
		+ "(autoload/guard.gd verify_dict), hud_layout = _load_json(HUD_PATH) and scripts/hud_layout.gd current(); " \
		+ "then persist_settings(), save_profile(), save_hud_layout(HudLayout.to_save(HudLayout.current()))"
const ABOUT := "What Godot 4.7.2 read, with the game's own code at the pin, on each phone of from_unity/ (the user:// " \
		+ "files the Unity build left: Tests/Save/FromUnityTests.cs), as \"loaders\" says, with Guard keyed for " \
		+ "\"test_unique_id\" and \"test_secret\". Per phone: \"given\" = its files (bytes, SHA-256); for each save " \
		+ "\"read_from\" = the file read_json took (\"\" when none) and, when it took one, \"loaded\" = what Game holds " \
		+ "after the loads ({\"value\", \"types\"}); the profile's \"verified\" = Guard.verify_dict's ok, \"signed_text\" = " \
		+ "the text its signature is over, \"flags\" = Guard.flags after _load_profile; the HUD layout's \"uses_saved\" = " \
		+ "HudLayout.current() takes it (\"_v\" is HudLayout.VERSION) and \"current\" = HudLayout.current(); " \
		+ "\"saved_back_same\" = Godot's own save of what it holds writes the bytes of the file it read; \"unchanged\" = " \
		+ "the loads left the phone's files as they were (game.gd saves over a profile whose signature fails)."

var game         # the Game autoload (autoload/game.gd). An -s script compiles before the autoloads
var guard        # exist, so it reaches them and the classes they read only at run time.
var GameCode     # autoload/game.gd as a script: its constants and static functions
var HudCode      # scripts/hud_layout.gd
var fails := 0


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	var args := OS.get_cmdline_user_args()
	var check_only := args.size() == 2 and args[1] == "--check"
	if not (args.size() == 1 or check_only) or not args[0].is_absolute_path():
		printerr("[reverse] usage: godot --headless --path <game> -s read_from_unity.gd -- <absolute Goldens/Save folder> [--check]")
		quit(2)
		return
	var folder: String = args[0].simplify_path().path_join(FOLDER)
	var names := Array(DirAccess.get_directories_at(folder))
	names.sort()
	if names.is_empty():
		printerr("[reverse] no phones in " + FOLDER + "/ (FromUnityGoldenMaker makes them)")
		quit(2)
		return
	var not_own := _user_folder_problem()
	if not_own != "":
		printerr("[reverse] " + not_own + "; nothing was touched")
		quit(2)
		return
	game = root.get_node("Game")
	guard = root.get_node("Guard")
	GameCode = load("res://autoload/game.gd")
	HudCode = load("res://scripts/hud_layout.gd")
	_check(game.autotest == "", "run without --autotest= (game.gd's _load_json reads no file then)")
	_check(not OS.has_feature("template"), "run with the editor binary")
	_clean_user()
	guard._hmac_key = _key(TEST_ID, TEST_SECRET)
	var phones := {}
	for name: String in names:
		phones[name] = _phone(folder.path_join(name), name)
	_clean_user()
	var out := {"about": ABOUT, "pin": PIN, "godot": Engine.get_version_info().string, "test_unique_id": TEST_ID,
		"test_secret": TEST_SECRET, "loaders": LOADERS, "phones": phones}
	var text := _standard_json(JSON.stringify(out, "\t", false, true)) + "\n"
	var back := JSON.new()
	var diff := _read_diff(out, back.data, OUT) if back.parse(text) == OK else OUT + ": " + back.get_error_message()
	if diff != "":
		printerr("[reverse] " + diff)
	_check(diff == "", OUT + ": standard JSON that reads back as the same values")
	var path := folder.path_join(OUT)
	if check_only:
		var was := FileAccess.get_file_as_string(path) if FileAccess.file_exists(path) else ""
		_check(was == text, FOLDER + "/" + OUT + " is what Godot reads now (run without --check to write it)")
	else:
		var f := FileAccess.open(path, FileAccess.WRITE)
		if f == null:
			_check(false, "cannot write " + FOLDER + "/" + OUT)
		else:
			f.store_buffer(text.to_utf8_buffer())
			f.close()
	if fails > 0:
		printerr("[reverse] %d self-check(s) FAILED" % fails)
	print("[reverse] %d phones read%s, %d self-check failures" % [phones.size(),
		"" if check_only else ", " + FOLDER + "/" + OUT + " written", fails])
	quit(1 if fails > 0 else 0)


## One phone: its files into user://, the loads of game.gd _ready, what Godot made of them, then Godot's own
## saves of what it holds.
func _phone(dir: String, name: String) -> Dictionary:
	_clean_user()
	var given := {}
	var listed := Array(DirAccess.get_files_at(dir))
	listed.sort()
	for f: String in listed:
		if not f in _user_files():
			_check(false, "%s/%s is not a save or its .bak or .tmp" % [name, f])
			continue
		var bytes := FileAccess.get_file_as_bytes(dir.path_join(f))
		_user_put(f, bytes)
		given[f] = {"bytes": bytes.size(), "sha256": _sha256_hex(bytes)}
	# game.gd _ready's loads, in its order, on a Game as a new start has it.
	guard.flags = PackedStringArray()
	game.settings = GameCode.DEFAULT_SETTINGS.duplicate(true)
	game.profile = GameCode.DEFAULT_PROFILE.duplicate(true)
	game.hud_layout = {}
	var settings := {"read_from": _read_from("settings.json")}
	game._apply_saved_settings(game._load_json(GameCode.SETTINGS_PATH))
	if settings.read_from != "":
		settings.loaded = _typed(game.settings.duplicate(true))
	var profile := {"read_from": _read_from("profile.json")}
	var raw: Dictionary = GameCode.read_json(GameCode.PROFILE_PATH)
	var check: Dictionary = guard.verify_dict(raw) if not raw.is_empty() else {}
	game._load_profile()
	if profile.read_from != "":
		profile.verified = bool(check.ok)
		profile.signed_text = JSON.stringify(check.data, "", true)
		profile.flags = Array(guard.flags)
		profile.loaded = _typed(game.profile.duplicate(true))
		_check(profile.verified, "%s: Guard verifies the profile the Unity game signed" % name)
		_check(guard.flags.is_empty(), "%s: Guard flags nothing" % name)
	var hud: Variant = game._load_json(GameCode.HUD_PATH)
	game.hud_layout = hud if hud is Dictionary else {}
	var layout := {"read_from": _read_from("hud_layout.json")}
	if layout.read_from != "":
		var loaded: Dictionary = game.hud_layout.duplicate(true)
		var v: Variant = loaded.get("_v", 0)
		layout.loaded = _typed(loaded)
		layout.uses_saved = (v is int or v is float) and int(v) == HudCode.VERSION
		layout.current = _typed(HudCode.current())
		_check(layout.uses_saved, "%s: HudLayout takes the layout the Unity game saved" % name)
	var unchanged := true
	for f: String in _user_files():
		var there := FileAccess.file_exists("user://" + f)
		if there != given.has(f) or (there and _sha256_hex(_user_bytes(f)) != String(given[f].sha256)):
			unchanged = false
	_check(unchanged, "%s: the loads leave the phone's files as they were" % name)
	# Godot's own saves of what it holds, each compared with the file it read.
	if settings.read_from != "":
		var before := _user_bytes(settings.read_from)
		game.persist_settings()
		settings.saved_back_same = _user_bytes("settings.json") == before
	if profile.read_from != "":
		var before := _user_bytes(profile.read_from)
		game.save_profile()
		profile.saved_back_same = _user_bytes("profile.json") == before
	if layout.read_from != "":
		var before := _user_bytes(layout.read_from)
		game.save_hud_layout(HudCode.to_save(HudCode.current()))
		layout.saved_back_same = _user_bytes("hud_layout.json") == before
	_clean_user()
	return {"given": given, "settings": settings, "profile": profile, "hud_layout": layout, "unchanged": unchanged}


# ---------------------------------------------------------------- helpers (as make_save.gd's)

## "" when user:// is this run's own folder, else why it is not: XDG_DATA_HOME must be an absolute folder
## that is not the XDG default every Godot run without it uses (~/.local/share), and user:// must lie
## inside it. Checked before the script touches any file (_clean_user deletes the save files it finds).
func _user_folder_problem() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").strip_edges()
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set to an absolute folder: user:// is the user folder every Godot run " \
				+ "shares (run with XDG_DATA_HOME=<scratch>/data/xdg)"
	xdg = xdg.simplify_path().trim_suffix("/")
	var home := OS.get_environment("HOME").strip_edges()
	if home != "" and xdg == home.path_join(".local/share").simplify_path().trim_suffix("/"):
		return "XDG_DATA_HOME is the default folder every Godot run shares (run with XDG_DATA_HOME=<scratch>/data/xdg)"
	var user_dir := OS.get_user_data_dir().simplify_path()
	if not user_dir.begins_with(xdg + "/"):
		return "user:// (%s) is not inside XDG_DATA_HOME (%s)" % [user_dir, xdg]
	return ""


func _check(cond: bool, what: String) -> void:
	if not cond:
		fails += 1
		printerr("[reverse] FAIL " + what)


func _key(id: String, secret: String) -> PackedByteArray:
	return ("lw-arena|%s|%s" % [id, secret]).sha256_buffer()


## The files a phone may hold: the three saves, each with write_json's .bak and .tmp.
func _user_files() -> Array:
	var out := []
	for f: String in SAVES:
		for suffix: String in ["", ".bak", ".tmp"]:
			out.append(f + suffix)
	return out


static func _sha256_hex(bytes: PackedByteArray) -> String:
	var ctx := HashingContext.new()
	ctx.start(HashingContext.HASH_SHA256)
	if not bytes.is_empty():
		ctx.update(bytes)
	return ctx.finish().hex_encode()


## Godot's JSON text as standard JSON. Godot's writer (String.json_escape) leaves a control character
## other than \b \f \n \r \t raw inside a string and writes U+000B as "\v", both invalid JSON: here they
## become \u00XX. A raw tab or line feed in its text is only indentation or a line break.
static func _standard_json(godot_text: String) -> String:
	var parts := PackedStringArray()
	var i := 0
	while i < godot_text.length():
		var c := godot_text.unicode_at(i)
		if c == 0x5C:                   # a backslash and the character it escapes
			var esc := godot_text.substr(i, 2)
			parts.append("\\u000b" if esc == "\\v" else esc)
			i += 2
		else:
			parts.append("\\u%04x" % c if c < 0x20 and c != 0x09 and c != 0x0A else char(c))
			i += 1
	return "".join(parts)


## "" when `got` (parsed JSON) is `want` as a JSON parser gives it back, else where they first differ:
## numbers come back as floats (within 1e-12 relative: Godot's own parser, String.to_float, is a few ulps
## off on some 17-digit text), keys and other types as their text.
static func _read_diff(want: Variant, got: Variant, at: String) -> String:
	match typeof(want):
		TYPE_INT, TYPE_FLOAT:
			if typeof(got) == TYPE_FLOAT and (float(want) == got or absf(float(want) - got) <= 1e-12 * absf(got)):
				return ""
		TYPE_ARRAY, TYPE_PACKED_STRING_ARRAY:
			if typeof(got) == TYPE_ARRAY and (got as Array).size() == want.size():
				for i in want.size():
					var d := _read_diff(want[i], got[i], "%s[%d]" % [at, i])
					if d != "":
						return d
				return ""
		TYPE_DICTIONARY:
			if typeof(got) == TYPE_DICTIONARY and (got as Dictionary).size() == (want as Dictionary).size():
				for k: Variant in want:
					if not (got as Dictionary).has(str(k)):
						return "%s: no key %s" % [at, str(k)]
					var d := _read_diff(want[k], got[str(k)], "%s.%s" % [at, str(k)])
					if d != "":
						return d
				return ""
		TYPE_NIL, TYPE_BOOL, TYPE_STRING:
			if typeof(got) == typeof(want) and got == want:
				return ""
		_:
			if typeof(got) == TYPE_STRING and got == str(want):
				return ""
	return "%s: %s reads back as %s" % [at, str(want).left(80), str(got).left(80)]


## A value as it is in memory and the Godot type of every part of it: {"value", "types"}. In "types" a
## leaf is its type's name ("int", "float", "bool", "String", "Nil"), an array a list, a dictionary a map
## (a key that is not a String shows as "(<type>)<key>").
func _typed(v: Variant) -> Dictionary:
	return {"value": v, "types": _types(v)}


func _types(v: Variant) -> Variant:
	match typeof(v):
		TYPE_DICTIONARY:
			var d := {}
			for k: Variant in v:
				d[String(k) if typeof(k) == TYPE_STRING else "(%s)%s" % [type_string(typeof(k)), str(k)]] = _types(v[k])
			return d
		TYPE_ARRAY, TYPE_PACKED_STRING_ARRAY:
			var a := []
			for x: Variant in v:
				a.append(_types(x))
			return a
	return type_string(typeof(v))


func _clean_user() -> void:
	var d := DirAccess.open("user://")
	for f: String in _user_files():
		if d.file_exists(f):
			d.remove(f)


func _user_put(name: String, bytes: PackedByteArray) -> void:
	var f := FileAccess.open("user://" + name, FileAccess.WRITE)
	f.store_buffer(bytes)
	f.close()


func _user_bytes(name: String) -> PackedByteArray:
	return FileAccess.get_file_as_bytes("user://" + name) if FileAccess.file_exists("user://" + name) else PackedByteArray()


## Which file Game.read_json takes for user://<f>: the file, else its .bak, else none ("").
func _read_from(f: String) -> String:
	for p: String in [f, f + ".bak"]:
		var json := JSON.new()
		if FileAccess.file_exists("user://" + p) and json.parse(FileAccess.get_file_as_string("user://" + p)) == OK \
				and json.data is Dictionary:
			return p
	return ""
