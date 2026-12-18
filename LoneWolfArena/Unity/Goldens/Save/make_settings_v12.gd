extends SceneTree
## Godot-made goldens of the settings file at settings v12 (the sp-release lane's port of game.gd 1.14's settings,
## commit 3935ea0f "Hit feedback: one fixed look, drop the HIT FEEDBACK settings page"): SETTINGS_VERSION 12, the ten
## settings of 1.13's HIT FEEDBACK page dropped (REMOVED_V12: _migrate_settings erases them from an older file, the
## merge drops them from any other). A player who updates the Godot game to the Unity release has a settings file
## of version 12 (1.14) or older; the Unity game must read each as the Godot game does, and write it back as the
## Godot game writes it. make_save.gd's settings goldens (Goldens/Save/settings/, the pin 19eeff1) are version 11:
## this script takes the same phones (the files in user:// before the load, read from that folder byte for byte)
## and three more, and runs on each the game's own code as it is now (autoload/game.gd at 1.14.1 and later), as
## make_save.gd's _settings does:
##   settings = DEFAULT_SETTINGS.duplicate(true); _apply_saved_settings(_load_json(SETTINGS_PATH)); persist_settings()
## It writes settings_v12/: expected.json (per case what Godot read, holds and writes back, in make_save.gd's form,
## plus "kept_keys"), the texts Godot wrote, the new phones (changed.json, v13.json), two_saves(.bak).json,
## constants.json (the settings constants of game.gd now: those v12 changed, and REMOVED_V12) and manifest.json
## (every file, the SHA-256 of game.gd, the game's version). No player's data is in any of it.
##
## Run it with Godot 4.7.2 on a worktree whose Godot files are the game at 1.14.1 or later, with a user folder of the
## run's own (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/xdg-settings godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Save/make_settings_v12.gd -- \
##       <worktree>/LoneWolfArena/Unity/Goldens/Save <empty absolute output folder> <pin>
## then copy the output folder's settings_v12/ over Goldens/Save/settings_v12/ (and git checkout -- every tracked
## .import file the run touched). <pin>: the commit the Godot files are at. Exit code 0: written and every
## self-check passed; 1: a self-check failed (each one printed as "[settings_v12] FAIL"); 2: wrong arguments, or a
## user folder that is not the run's own (then it touched no file). Deterministic: a second run writes the same bytes.

const AREA := "settings_v12"
## The folder of make_save.gd's settings goldens, inside Goldens/Save: their phones are this script's phones too.
const PIN_AREA := "settings"
const SOURCES := ["autoload/game.gd"]
const USER_FILES := ["settings.json", "golden_tmp.json"]
## The settings version 6 dropped that are not FIXED_SETTINGS (Unity's GameState.DROPPED_IN_V6): like REMOVED_V12,
## keys an older version left, which a port that keeps a newer game's unknown keys (PLAN 2.5c) does not keep.
const DROPPED_IN_V6 := ["crosshair_color", "crosshair_size", "vol_master"]
## make_save.gd's phones taken as they are: this golden's case name -> the pin's case name. Its "changed" is a file
## of version 11 with every setting changed (the hit look too), its "default.saved" the file 1.13 wrote on a new
## install, its "v12" a file that says version 12 but holds version 11's keys (a hand edit; newer than 11 then).
const PIN_PHONES := {
	"v1_no_version": "v1_no_version", "v1": "v1", "v2": "v2", "v3": "v3", "v4": "v4", "v5": "v5",
	"v5_master_default": "v5_master_default", "v6": "v6", "v7": "v7", "v8": "v8", "v9": "v9", "v10": "v10",
	"v11": "changed", "version_string": "version_string", "version_8_5": "version_8_5", "unknown_key": "unknown_key",
	"v12_old_keys": "v12", "out_of_range": "out_of_range", "wrong_types": "wrong_types", "broken": "broken",
	"broken_with_bak": "broken_with_bak", "bak_only": "bak_only", "not_object": "not_object", "empty": "empty",
	"zeros": "zeros", "bom": "bom", "crlf": "crlf"}

var saves := ""      # Goldens/Save
var out := ""
var pin := ""
var game             # the Game autoload (autoload/game.gd)
var GameCode         # autoload/game.gd as a script: its constants and static functions
var files := {}      # every file written: relative path -> what it is (manifest.json)
var fails := 0


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	var args := OS.get_cmdline_user_args()
	if args.size() != 3 or not args[0].is_absolute_path() or not args[1].is_absolute_path() \
			or not FileAccess.file_exists(args[0].path_join(PIN_AREA).path_join("expected.json")) \
			or args[2].strip_edges().is_empty():
		printerr("[settings_v12] usage: godot --headless --path <game> -s make_settings_v12.gd -- <Goldens/Save> " \
				+ "<absolute output folder> <pin>")
		quit(2)
		return
	var not_own := _user_folder_problem()
	if not_own != "":
		printerr("[settings_v12] " + not_own + "; nothing was touched")
		quit(2)
		return
	saves = args[0]
	out = args[1]
	pin = args[2].strip_edges()
	game = root.get_node("Game")
	GameCode = load("res://autoload/game.gd")
	_check(GameCode.SETTINGS_VERSION == 12, "the game's settings are version 12 (game.gd 1.14)")
	_check(not OS.has_feature("template"), "run with the editor binary (game.gd reads test switches there)")
	_clean_user()
	_constants()
	_settings()
	_manifest()
	_clean_user()
	if fails > 0:
		printerr("[settings_v12] %d self-check(s) FAILED" % fails)
	print("[settings_v12] %d files written to the output folder, %d self-check failures" % [files.size(), fails])
	quit(1 if fails > 0 else 0)


# ---------------------------------------------------------------- helpers (make_save.gd's)

func _user_folder_problem() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").strip_edges()
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set to an absolute folder: user:// is the user folder every Godot run shares"
	xdg = xdg.simplify_path().trim_suffix("/")
	var home := OS.get_environment("HOME").strip_edges()
	if home != "" and xdg == home.path_join(".local/share").simplify_path().trim_suffix("/"):
		return "XDG_DATA_HOME is the default folder every Godot run shares"
	var user_dir := OS.get_user_data_dir().simplify_path()
	if not user_dir.begins_with(xdg + "/"):
		return "user:// (%s) is not inside XDG_DATA_HOME (%s)" % [user_dir, xdg]
	return ""


func _check(cond: bool, what: String) -> void:
	if not cond:
		fails += 1
		printerr("[settings_v12] FAIL " + what)


func _put_bytes(rel: String, bytes: PackedByteArray, what: String) -> void:
	var path := out.path_join(rel)
	DirAccess.make_dir_recursive_absolute(path.get_base_dir())
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		_check(false, "cannot write " + rel)
		return
	f.store_buffer(bytes)
	f.close()
	files[rel] = what


## A golden of values: Godot's JSON, keys in the order they were made, every float with 17 significant digits,
## made standard JSON (make_save.gd _put_json; checked: it reads back as the same values).
func _put_json(rel: String, data: Variant, what: String) -> void:
	var text := _standard_json(JSON.stringify(data, "\t", false, true))
	var back := JSON.new()
	var diff := _read_diff(data, back.data, rel) if back.parse(text) == OK else rel + ": " + back.get_error_message()
	if diff != "":
		printerr("[settings_v12] " + diff)
	_check(diff == "", rel + ": standard JSON that reads back as the same values")
	_put_bytes(rel, (text + "\n").to_utf8_buffer(), what)


static func _standard_json(godot_text: String) -> String:
	var parts := PackedStringArray()
	var i := 0
	while i < godot_text.length():
		var c := godot_text.unicode_at(i)
		if c == 0x5C:
			var esc := godot_text.substr(i, 2)
			parts.append("\\u000b" if esc == "\\v" else esc)
			i += 2
		else:
			parts.append("\\u%04x" % c if c < 0x20 and c != 0x09 and c != 0x0A else char(c))
			i += 1
	return "".join(parts)


static func _read_diff(want: Variant, got: Variant, at: String) -> String:
	match typeof(want):
		TYPE_INT, TYPE_FLOAT:
			if typeof(got) == TYPE_FLOAT and (float(want) == got or absf(float(want) - got) <= 1e-12 * absf(got)):
				return ""
		TYPE_ARRAY, TYPE_PACKED_STRING_ARRAY, TYPE_PACKED_INT32_ARRAY, TYPE_PACKED_INT64_ARRAY, TYPE_PACKED_FLOAT32_ARRAY, \
				TYPE_PACKED_FLOAT64_ARRAY:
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


## {"value", "types"}: a value as it is in memory and the Godot type of every part of it (make_save.gd _typed).
func _typed(v: Variant) -> Dictionary:
	return {"value": v, "types": _types(v)}


func _types(v: Variant) -> Variant:
	match typeof(v):
		TYPE_DICTIONARY:
			var d := {}
			for k: Variant in v:
				d[String(k) if typeof(k) == TYPE_STRING else "(%s)%s" % [type_string(typeof(k)), str(k)]] = _types(v[k])
			return d
		TYPE_ARRAY, TYPE_PACKED_STRING_ARRAY, TYPE_PACKED_INT32_ARRAY, TYPE_PACKED_INT64_ARRAY, TYPE_PACKED_FLOAT32_ARRAY, \
				TYPE_PACKED_FLOAT64_ARRAY:
			var a := []
			for x: Variant in v:
				a.append(_types(x))
			return a
	return type_string(typeof(v))


func _clean_user() -> void:
	var d := DirAccess.open("user://")
	for f: String in USER_FILES:
		for suffix: String in ["", ".bak", ".tmp"]:
			if d.file_exists(f + suffix):
				d.remove(f + suffix)


func _user_put(name: String, bytes: PackedByteArray) -> void:
	var f := FileAccess.open("user://" + name, FileAccess.WRITE)
	f.store_buffer(bytes)
	f.close()


func _user_bytes(name: String) -> PackedByteArray:
	return FileAccess.get_file_as_bytes("user://" + name) if FileAccess.file_exists("user://" + name) else PackedByteArray()


## The bytes Game.write_json writes for `data` (the game's own writer: tab-indented, sorted keys).
func _written(data: Dictionary) -> PackedByteArray:
	_check(GameCode.write_json("user://golden_tmp.json", data), "write_json wrote golden_tmp.json")
	var b := _user_bytes("golden_tmp.json")
	for suffix: String in ["", ".bak"]:
		DirAccess.remove_absolute(ProjectSettings.globalize_path("user://golden_tmp.json" + suffix))
	return b


## Which file Game.read_json takes for user://<f>: the file, else its .bak, else none ("").
func _read_from(f: String) -> String:
	for p: String in [f, f + ".bak"]:
		var json := JSON.new()
		if FileAccess.file_exists("user://" + p) and json.parse(FileAccess.get_file_as_string("user://" + p)) == OK \
				and json.data is Dictionary:
			return p
	return ""


func _with(d: Dictionary, k: String, v: Variant) -> Dictionary:
	var c := d.duplicate(true)
	c[k] = v
	return c


# ---------------------------------------------------------------- the constants

func _constants() -> void:
	var c := {}
	var consts: Dictionary = GameCode.get_script_constant_map()
	for name: String in ["SETTINGS_VERSION", "DEFAULT_SETTINGS", "BOOL_SETTINGS_R8", "REMOVED_V12", "SETTING_RANGES",
			"FIXED_SETTINGS", "BOOL_SETTINGS"]:
		c[name] = _typed(consts[name])
	_check(c.SETTINGS_VERSION.value == 12, "SETTINGS_VERSION 12")
	for k: String in GameCode.REMOVED_V12:
		_check(not GameCode.DEFAULT_SETTINGS.has(k) and not GameCode.BOOL_SETTINGS_R8.has(k)
			and not GameCode.SETTING_RANGES.has(k), "REMOVED_V12: %s is no setting any more" % k)
	_put_json(AREA + "/constants.json", {
		"about": "The settings constants of autoload/game.gd at the pin (1.14's settings v12): those v12 changed "
			+ "(SETTINGS_VERSION, DEFAULT_SETTINGS, BOOL_SETTINGS_R8, SETTING_RANGES), the list it added (REMOVED_V12) "
			+ "and two it kept (FIXED_SETTINGS, BOOL_SETTINGS), each {\"value\", \"types\"} as make_save.gd's "
			+ "game_constants.json has them.",
		"pin": pin, "game_version": String(ProjectSettings.get_setting("application/config/version")),
		"constants": c}, "game.gd's settings constants at the pin")


# ---------------------------------------------------------------- settings.json

func _settings() -> void:
	var d: Dictionary = GameCode.DEFAULT_SETTINGS
	var pin_cases: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(
			saves.path_join(PIN_AREA).path_join("expected.json"))).cases
	var cases := {}
	var t := func(dict: Dictionary) -> PackedByteArray: return _written(dict)
	# A new install: no file.
	var c := _case("default", {}, cases)
	var expect: Dictionary = d.duplicate(true)
	expect.merge(GameCode.FIXED_SETTINGS, true)
	_check(c.loaded.value == expect, "default: DEFAULT_SETTINGS and the fixed behaviour")
	# Every key of DEFAULT_SETTINGS changed to another valid value, as save_settings writes it (make_save.gd's
	# "changed" without the settings v12 dropped).
	var changed := {"mode": "lonewolf", "graphics": 3, "graphics_auto": false, "graphics_auto_done": true, "fps": 120,
		"sens_general": 120, "sens_reddot": 30, "sens_2x": 150, "sens_sniper": 10, "sens_freelook": 200, "dynamic_joystick": false,
		"vibrate_footsteps": false, "vibrate_damage": true, "vibrate_shooting": true, "vibration": false, "aim_precision": 2,
		"left_fire": 2, "reload_button": false, "switch_button": false, "reload_on_crosshair": false, "hold_fire_scope": false,
		"freelook_button": true, "run_mode": 0, "visual_effects": false, "minimap_turns": false, "vol_sfx": 0, "vol_music": 100,
		"vol_voice": 12, "mic_mode": 2, "speaker_mode": 0, "push_to_talk": true, "difficulty": 2, "last_pick": "kar98k",
		"team_size": 4, "practice": true, "duel": true, "chat": false, "friend_chat": false, "show_career": false,
		"challenges_from": 2, "team_status": 2, "team_fill": false, "friend_requests": false, "direct_connect": false,
		"paid_invites": false, "wall_quick": false, "gunshot_alerts": false, "kill_badges": false, "damage_numbers": false,
		"dynamic_crosshair": false}
	var every := true
	for k: String in d:
		every = every and (k == "settings_version" or (changed.has(k) and changed[k] != d[k]))
	_check(every and changed.size() == d.size() - 1, "changed: every key but settings_version has another value")
	_clean_user()
	game.settings = d.duplicate(true)
	game.settings.merge(changed, true)
	game.settings.merge(GameCode.FIXED_SETTINGS, true)
	var before: Dictionary = game.settings.duplicate(true)
	game.persist_settings()
	_check(game.settings == before, "changed: every value is valid (the sanitizer kept them all)")
	var changed_file := _user_bytes("settings.json")
	c = _case("changed", {"settings.json": changed_file}, cases)
	_check(c.loaded.value == before and _user_bytes("settings.json") == changed_file,
		"changed: loads back as saved and is written back byte for byte")
	# make_save.gd's phones, as they are.
	for name: String in PIN_PHONES:
		var listed: Dictionary = pin_cases[PIN_PHONES[name]].phone
		var phone := {}
		for f: String in listed:
			phone[f] = FileAccess.get_file_as_bytes(saves.path_join(listed[f]))
			_check(not phone[f].is_empty() or name == "empty", "%s: read %s" % [name, listed[f]])
		_case(name, phone, cases, listed)
		if name == "v11":
			# 1.13 wrote nothing after the hit look: the file 1.13 left on a new install
			_case("v11_default", {"settings.json": FileAccess.get_file_as_bytes(
				saves.path_join(PIN_AREA).path_join("default.saved.json"))}, cases,
				{"settings.json": PIN_AREA + "/default.saved.json"})
		if name == "v12_old_keys":
			# A newer version: this build's settings with a later version's number and a key it does not know.
			var v13: Dictionary = d.duplicate(true)
			v13.merge({"settings_version": 13, "fps": 90, "vol_music": 20, "future_setting": "x"}, true)
			_case("v13", {"settings.json": t.call(v13)}, cases)
	var s: Dictionary = cases.v4.loaded.value
	_check(s.settings_version == 12 and s.graphics == 2 and s.sens_fire == 100 and not s.has("bogus")
		and s.damage_numbers == true, "v4 migrates to 12")
	s = cases.v10.loaded.value
	_check(not s.has("hit_ring") and not s.has("enemy_outline") and s.paid_invites == false and s.sens_general == 99,
		"v10 -> v12: the hit settings go, the rest stays")
	s = cases.v11.loaded.value
	var none_left := true
	for k: String in GameCode.REMOVED_V12:
		none_left = none_left and not s.has(k) and not (cases.v11.unknown_keys.value as Dictionary).has(k)
	_check(none_left and s.settings_version == 12 and s.damage_numbers == false and s.fps == 120 and s.wall_quick == false,
		"v11: the hit look's settings go, every other choice stays (DAMAGE NUMBERS too)")
	_check(cases.v11_default.loaded.value == expect, "v11_default: a 1.13 new install's file is a new install's settings")
	s = cases.v12_old_keys.loaded.value
	_check(s.settings_version == 12 and s.fps == 90 and (cases.v12_old_keys.kept_keys as Array) == ["future_setting"],
		"v12_old_keys: the old keys dropped, the unknown one kept")
	_check(cases.v13.loaded.value.settings_version == 12 and cases.v13.loaded.value.fps == 90,
		"v13: Godot reads it and stamps 12")
	_check((cases.unknown_key.kept_keys as Array).size() == 6 and cases.unknown_key.loaded.value.vol_sfx == 55,
		"unknown_key: six unknown keys")
	_check(cases.broken.read_from == "" and cases.broken.loaded.value == expect, "broken: Godot starts from the defaults")
	_check(cases.broken_with_bak.read_from == "settings.json.bak" and cases.broken_with_bak.loaded.value.fps == 30,
		"broken_with_bak: Godot reads the .bak")
	_check(cases.bom.loaded.value.fps == 90, "bom: Godot skips a UTF-8 byte order mark")
	_check(cases.size() == 31, "31 phones: make_save.gd's 28 (its changed is v11 here, its v12 v12_old_keys), changed, "
		+ "v11_default, v13")
	# write_json's two steps: after two saves the file is the second and its .bak the first, no .tmp left.
	_clean_user()
	game.settings = d.duplicate(true)
	game._apply_saved_settings({})
	game.settings.fps = 30
	game.persist_settings()
	game.settings.fps = 90
	game.persist_settings()
	_check(not FileAccess.file_exists("user://settings.json.tmp"), "write_json leaves no .tmp")
	_put_bytes(AREA + "/two_saves.json", _user_bytes("settings.json"), "user://settings.json after saving fps 30, then fps 90")
	_put_bytes(AREA + "/two_saves.bak.json", _user_bytes("settings.json.bak"), "user://settings.json.bak after those two saves")
	_put_json(AREA + "/expected.json", {
		"about": "settings.json cases at settings v12 (game.gd 1.14), in make_save.gd's form. Each case: \"phone\" = the "
			+ "files in user:// before the load (user name -> golden file, under Goldens/Save: make_save.gd's phones of "
			+ "settings/ as they are, or a new one here); \"read_from\" = the file Game.read_json took (\"\" = none: the "
			+ "defaults); \"loaded\" = Game.settings after game.gd _ready's load (settings = "
			+ "DEFAULT_SETTINGS.duplicate(true); _apply_saved_settings(_load_json(SETTINGS_PATH)); without "
			+ "start_auto_graphics); \"saved\" = the text persist_settings() then writes (Godot's behaviour, also where "
			+ "the Unity carry-over rules forbid writing); \"unknown_keys\" = keys of the file (after _migrate_settings) "
			+ "that neither DEFAULT_SETTINGS nor FIXED_SETTINGS has, as Godot's JSON read them (Godot drops them); "
			+ "\"kept_keys\" = those a port that keeps a newer game's keys (PLAN 2.5c) keeps: all but the ones an older "
			+ "version left (version 6's crosshair_color, crosshair_size, vol_master; REMOVED_V12); "
			+ "\"saved_with_unknown\" (when kept_keys is not empty) = write_json's text of \"loaded\" plus those keys. "
			+ "settings_v12/two_saves(.bak).json: write_json's .bak step.",
		"pin": pin, "game_version": String(ProjectSettings.get_setting("application/config/version")), "cases": cases},
		"settings.json at v12: per case what Godot read, holds in memory and writes back")


## One settings.json case: the files on the phone, game.gd _ready's load, what it holds and writes. `listed`: the
## golden files the phone's files are (make_save.gd's), else the phone's files are written here.
func _case(case_name: String, phone: Dictionary, cases: Dictionary, listed: Dictionary = {}) -> Dictionary:
	_clean_user()
	var golden := {}
	for f: String in phone:
		_user_put(f, phone[f])
		if listed.has(f):
			golden[f] = listed[f]
		else:
			golden[f] = "%s/%s%s" % [AREA, case_name, ".bak.json" if f.ends_with(".bak") else ".json"]
			_put_bytes(golden[f], phone[f], "user://%s before the load (case %s)" % [f, case_name])
	game.settings = GameCode.DEFAULT_SETTINGS.duplicate(true)
	var raw: Variant = game._load_json(GameCode.SETTINGS_PATH)
	var read_from := _read_from("settings.json")
	game._apply_saved_settings(raw)             # (migrates `raw` in place)
	var loaded: Dictionary = game.settings.duplicate(true)
	var unknown := {}
	var kept := []
	for k: String in raw:
		if not GameCode.DEFAULT_SETTINGS.has(k) and not GameCode.FIXED_SETTINGS.has(k):
			unknown[k] = raw[k]
			if not DROPPED_IN_V6.has(k) and not GameCode.REMOVED_V12.has(k):
				kept.append(k)
	game.persist_settings()
	var saved := "%s/%s.saved.json" % [AREA, case_name]
	_put_bytes(saved, _user_bytes("settings.json"), "the text Godot writes after loading case %s" % case_name)
	_check(game.settings == loaded, "%s: saving changes nothing in memory" % case_name)
	var c := {"phone": golden, "read_from": read_from, "loaded": _typed(loaded), "saved": saved,
		"unknown_keys": _typed(unknown), "kept_keys": kept}
	if not kept.is_empty():
		var with_kept := loaded.duplicate(true)
		for k: String in kept:
			with_kept[k] = unknown[k]
		c.saved_with_unknown = "%s/%s.saved_with_unknown.json" % [AREA, case_name]
		_put_bytes(c.saved_with_unknown, _written(with_kept),
			"case %s's loaded settings plus its kept unknown keys, as write_json writes them" % case_name)
	cases[case_name] = c
	return c


func _manifest() -> void:
	var sources := {}
	for s: String in SOURCES:
		sources[s] = FileAccess.get_sha256("res://" + s)
	var listed := {}
	var names := files.keys()
	names.sort()
	for n: String in names:
		listed[n.trim_prefix(AREA + "/")] = files[n]
	listed["manifest.json"] = "this list"
	_put_json(AREA + "/manifest.json", {
		"about": "Goldens of the settings file at settings v12 (game.gd 1.14) for the Unity port, made by "
			+ "make_settings_v12.gd (its header says how to run it) on make_save.gd's settings phones and its own. "
			+ "Regenerate when the pin moves and game.gd's settings code changed.",
		"pin": pin, "game_version": String(ProjectSettings.get_setting("application/config/version")),
		"godot": String(Engine.get_version_info().string), "sources_sha256": sources, "files": listed}, "this list")
