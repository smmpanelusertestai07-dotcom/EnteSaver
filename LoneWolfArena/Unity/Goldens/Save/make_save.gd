extends SceneTree
## Godot-made goldens of the Wolf Arena save data for the Unity port's data lane (PLAN 2.5, 3.5): the
## files the Godot game keeps in user:// (settings.json v11, profile.json v3 with its signature,
## hud_layout.json) as the game's own writer leaves them, what game.gd holds in memory after loading
## each one, the text it writes back, the tables its sanitizers read from other classes
## (save_tables.json: Core.Rules.SaveTables), game.gd's and guard.gd's constants, the signer and the
## name rules. Everything goes through the game's own code at the pin (autoload/game.gd,
## autoload/guard.gd and the classes they read), with Guard's key set for a fixed test device:
##   Guard._hmac_key = ("lw-arena|%s|%s" % [TEST_ID, TEST_SECRET]).sha256_buffer()
## No real player's data, device id or secret is in any of it.
##
## Run it with Godot 4.7.2 on the data lane's worktree (its Godot files are the pin's), with the lane's
## own user folder (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/data/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/data/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Save/make_save.gd -- <empty output folder> <pin>
## Then `diff -r` the output folder with this one (nothing but make_save.gd, make_filestore.gd and its
## filestore.json may differ) and, when the pin moved and a source in manifest.json changed, copy it over
## (PLAN 0.1: regenerate). Exit code 0:
## written and every self-check passed; 1: a self-check failed (each one printed as "[golden] FAIL");
## 2: wrong arguments, or a user folder that is not the run's own (then it touched no file).
## Deterministic: a second run writes the same bytes.
## It writes and deletes settings.json, profile.json, hud_layout.json (with their .bak and .tmp) and
## golden_tmp.json in the run's user folder: that is why each run gets its own XDG_DATA_HOME, and why it
## stops before it touches any file unless XDG_DATA_HOME names an absolute folder other than the shared
## default (~/.local/share) and user:// lies inside it (_user_folder_problem). Without that (no
## XDG_DATA_HOME; Windows and macOS, where Godot does not read it) user:// is the folder every Godot run of
## the game shares, with the saves of whoever played or tested there.

const TEST_ID := "test-device-0001"
const TEST_SECRET := "dev"          # guard.gd's secret when a build has none of 32+ characters
const OTHER_ID := "test-device-0002"
## The clock of every save here: save_profile stamps "created" with it when the profile has none (a
## Unity test gives GameState a FakeClock at this unix time).
const CLOCK_UNIX := 1780000000
## The Godot files these goldens come from (manifest.json keeps their SHA-256 at the run).
const SOURCES := ["autoload/game.gd", "autoload/guard.gd", "scripts/character_model.gd", "scripts/lobby_profile.gd",
	"scripts/weapons.gd", "scripts/hud.gd", "scripts/hud_hits.gd", "scripts/hud_draw.gd", "scripts/cloud.gd",
	"scripts/perf_governor.gd", "scripts/hud_layout.gd"]
const USER_FILES := ["settings.json", "profile.json", "hud_layout.json", "golden_tmp.json"]

var out := ""
var pin := ""
var game         # the Game autoload (autoload/game.gd). An -s script compiles before the autoloads
var guard        # exist, so it reaches them and the classes they read only at run time.
var GameCode     # autoload/game.gd as a script: its constants and static functions
var GuardCode
var files := {}  # every file written: relative path -> what it is (manifest.json)
var fails := 0


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: godot --headless --path <game> -s make_save.gd -- <absolute output folder> <pin>")
		quit(2)
		return
	var not_own := _user_folder_problem()
	if not_own != "":
		printerr("[golden] " + not_own + "; nothing was touched")
		quit(2)
		return
	out = args[0]
	pin = args[1].strip_edges()
	game = root.get_node("Game")
	guard = root.get_node("Guard")
	GameCode = load("res://autoload/game.gd")
	GuardCode = load("res://autoload/guard.gd")
	_check(OS.get_environment("LW_ROUNDS_TO_WIN") == "", "LW_ROUNDS_TO_WIN must not be set for this run")
	_check(not OS.has_feature("template"), "run with the editor binary (game.gd reads test switches there)")
	_clean_user()
	guard._hmac_key = _key(TEST_ID, TEST_SECRET)
	_save_tables()
	_constants()
	_guard()
	_names()
	_settings()
	_profile()
	_hud()
	_manifest()
	_clean_user()
	if fails > 0:
		printerr("[golden] %d self-check(s) FAILED" % fails)
	print("[golden] %d files written to the output folder, %d self-check failures" % [files.size(), fails])
	quit(1 if fails > 0 else 0)


# ---------------------------------------------------------------- helpers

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
		printerr("[golden] FAIL " + what)


func _key(id: String, secret: String) -> PackedByteArray:
	return ("lw-arena|%s|%s" % [id, secret]).sha256_buffer()


## A player id as Cloud.my_id makes them (32 lowercase hex), from a readable seed.
func _id(seed_text: String) -> String:
	return seed_text.sha256_text().left(32)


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


## A golden of values (not a game file): Godot's JSON, keys in the order they were made, every float with
## 17 significant digits (a correctly rounded parser reads back the exact double), made standard JSON
## (_standard_json). Checked: Godot's parser reads it back as the same values.
func _put_json(rel: String, data: Variant, what: String) -> void:
	var text := _standard_json(JSON.stringify(data, "\t", false, true))
	var back := JSON.new()
	var diff := _read_diff(data, back.data, rel) if back.parse(text) == OK else rel + ": " + back.get_error_message()
	if diff != "":
		printerr("[golden] " + diff)
	_check(diff == "", rel + ": standard JSON that reads back as the same values")
	_put_bytes(rel, (text + "\n").to_utf8_buffer(), what)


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
## off on some 17-digit text, "0.92000001668930054"), keys and other types as their text.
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
		TYPE_ARRAY, TYPE_PACKED_STRING_ARRAY, TYPE_PACKED_INT32_ARRAY, TYPE_PACKED_INT64_ARRAY, TYPE_PACKED_FLOAT32_ARRAY, \
				TYPE_PACKED_FLOAT64_ARRAY:
			var a := []
			for x: Variant in v:
				a.append(_types(x))
			return a
	return type_string(typeof(v))


func _rgba(colors: Array) -> Array:
	var outc := []
	for c: Color in colors:
		outc.append([c.r, c.g, c.b, c.a])
	return outc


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


## Puts a case's files on the "phone" (user://, cleaned first) and into the goldens:
## <area>/<case>.json for the file itself, <area>/<case>.bak.json for its .bak. Returns user name -> golden path.
func _phone(area: String, case_name: String, phone: Dictionary) -> Dictionary:
	_clean_user()
	var listed := {}
	for f: String in phone:
		var rel := "%s/%s%s" % [area, case_name, ".bak.json" if f.ends_with(".bak") else ".json"]
		_user_put(f, phone[f])
		_put_bytes(rel, phone[f], "user://%s before the load (case %s)" % [f, case_name])
		listed[f] = rel
	return listed


# ---------------------------------------------------------------- SaveTables (other classes' tables)

func _save_tables() -> void:
	var cm: Variant = load("res://scripts/character_model.gd")
	var hits: Variant = load("res://scripts/hud_hits.gd")
	var cloud: Variant = load("res://scripts/cloud.gd")
	var bundle_ids := []
	for b: Dictionary in cm.BUNDLE_INFO:
		bundle_ids.append(String(b.id))
	var bundle_info := []
	for id: String in ["default", "desert", "neon", "shadow", "royal", "wolf", "", "WOLF", "Wolf", "dragon", "emblem", "howler",
			" wolf", "wolf "]:
		bundle_info.append([id, String(cm.bundle_info(id).id)])
	var id_inputs := ["0123456789abcdef0123456789abcdef", _id("player0"), "a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6",
		"deadbeefdeadbeefdeadbeefdeadbeef", "0".repeat(32), "f".repeat(32), "0123456789ABCDEF0123456789abcdef",
		"DEADBEEFdeadbeefdeadbeefdeadbeef", "F".repeat(32), "0123456789abcdef0123456789abcde",
		"0123456789abcdef0123456789abcdef0", "", "+123456789abcdef0123456789abcdef", "-123456789abcdef0123456789abcdef",
		"0x23456789abcdef0123456789abcdef", "g123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdeg",
		"0123456789abcdef 123456789abcdef", " 0123456789abcdef0123456789abcde", "0123456789abcdef0123456789abcde\n",
		"0123456789abcdef0123456789abcde.", "0123456789abcdef-0123456789abcde", "z".repeat(32), "#".repeat(32),
		"+".repeat(32), "/".repeat(32), "０１２３４５６７８９ａｂｃｄｅｆ０１２３４５６７８９ａｂｃｄｅｆ",
		"٠١٢٣٤٥٦٧٨٩abcdef0123456789abcdef", "0123456789abcdef0123456789abcdeé", "0123456789abcdef0123456789abcde😀"]
	_check(id_inputs.size() == 30, "30 inputs for Cloud.is_id_text")
	for i in id_inputs.size():      # all but the three length cases reach the per-character test
		_check((id_inputs[i] as String).length() == (31 if i == 9 else 33 if i == 10 else 0 if i == 11 else 32),
			"Cloud.is_id_text input %d has its intended length" % i)
	var is_id := []
	for s: String in id_inputs:
		is_id.append([s, bool(cloud.is_id_text(s))])
	var tables := {
		"about": "The tables game.gd's sanitizers read from other classes and those its settings index (grep game.gd "
			+ "for \\w+\\.[A-Z_]+), with the Godot names, for WolfArena.Core.Rules.SaveTables. game.gd's comments call "
			+ "the hit colour tables HUD.*: they are HudHits' (scripts/hud_hits.gd), and game.gd's SETTING_RANGES end at "
			+ "each table's last index. (Player.LOOK and NetVoice.OFF are only named in comments.) Colours are "
			+ "[r, g, b, a] (Godot's 32-bit floats, exact).",
		"pin": pin,
		"CharacterModel.BUNDLE_INFO.id": bundle_ids,
		"CharacterModel.bundle_info(id).id": bundle_info,
		"CharacterModel.OUTLINE_COLORS": _rgba(cm.OUTLINE_COLORS),
		"LobbyProfile.AVATAR_NAMES": load("res://scripts/lobby_profile.gd").AVATAR_NAMES,
		"Weapons.PICKABLE": load("res://scripts/weapons.gd").PICKABLE,
		"Weapons.DEFAULT_PICK": load("res://scripts/weapons.gd").DEFAULT_PICK,
		"HUD.LEFT_FIRE_OFF": load("res://scripts/hud.gd").LEFT_FIRE_OFF,
		"HudHits.MARKER_COLORS": _rgba(hits.MARKER_COLORS),
		"HudHits.HEAD_COLORS": _rgba(hits.HEAD_COLORS),
		"HudHits.DAMAGE_COLORS": _rgba(hits.DAMAGE_COLORS),
		"HudHits.DMG_FLOAT": hits.DMG_FLOAT,
		"HudHits.DMG_STACK": hits.DMG_STACK,
		"Cloud.ROOM_RULES": _typed(cloud.ROOM_RULES),
		"Cloud.is_id_text": is_id,
		"PerfGovernor.AUTO_MAX": load("res://scripts/perf_governor.gd").AUTO_MAX,
	}
	# The sanitizers' ranges stay inside these tables (game.gd SETTING_RANGES).
	var r: Dictionary = GameCode.SETTING_RANGES
	_check(int(r.outline_color[1]) == cm.OUTLINE_COLORS.size() - 1 and int(r.hit_marker_color[1]) == hits.MARKER_COLORS.size() - 1
		and int(r.headshot_color[1]) == hits.HEAD_COLORS.size() - 1 and int(r.damage_color[1]) == hits.DAMAGE_COLORS.size() - 1
		and int(r.damage_style[1]) == hits.DMG_STACK and int(r.left_fire[1]) == load("res://scripts/hud.gd").LEFT_FIRE_OFF,
		"SETTING_RANGES end at the last index of each table")
	_check(is_id[0][1] and not is_id[6][1] and not is_id[9][1], "Cloud.is_id_text: 32 lowercase hex only")
	_put_json("save_tables.json", tables, "the tables game.gd's sanitizers read from other classes (SaveTables)")


# ---------------------------------------------------------------- constants of game.gd and guard.gd

func _constants() -> void:
	var g := {}
	var consts: Dictionary = GameCode.get_script_constant_map()
	for k: String in consts:
		g[k] = _typed(consts[k])
	_put_json("game_constants.json", {
		"about": "Every constant of autoload/game.gd at the pin (value and Godot types, in the file's order), and "
			+ "avatar_ids() (the emblem, AVATAR_ART, every outfit's id).",
		"pin": pin, "constants": g, "avatar_ids()": _typed(Array(game.avatar_ids()))},
		"every constant of autoload/game.gd, and avatar_ids()")


# ---------------------------------------------------------------- Guard (guard.gd)

func _guard() -> void:
	var gc := {}
	var consts: Dictionary = GuardCode.get_script_constant_map()
	for k: String in consts:
		gc[k] = _typed(consts[k])
	var keys := []
	for pair: Array in [[TEST_ID, TEST_SECRET], [OTHER_ID, TEST_SECRET], ["Android-ID-ÄÖÜ-😀", TEST_SECRET], ["", TEST_SECRET],
			[TEST_ID, "TEST-ONLY-NOT-A-SECRET-0123456789"]]:
		var text := "lw-arena|%s|%s" % pair
		keys.append({"unique_id": pair[0], "secret": pair[1], "text": text, "sha256_hex": _key(pair[0], pair[1]).hex_encode()})
	_check(String(keys[0].sha256_hex) == "lw-arena|test-device-0001|dev".sha256_text(), "the test key is SHA-256 of its text")
	_check(guard._hmac_key == _key(TEST_ID, TEST_SECRET), "Guard signs with the test key")
	# sign_text: HMAC-SHA256 of the UTF-8 text with the test key, as hex.
	var texts := []
	for t: String in ["", "a", "{}", "{\"name\":\"ROOKIE\",\"wins\":3,\"xp\":1250}", "Ünïcödé 😀 狼", "x".repeat(1000)]:
		texts.append([t, String(guard.sign_text(t))])
	# _canonical: what a parsed JSON value becomes before signing (whole floats -> ints below 1e15, by
	# is_equal_approx and then int(): 3.99999 -> 3). Input: JSON text as Godot's JSON parses it.
	var canon := []
	for t: String in ["3", "3.0", "-0.0", "0", "2.5", "2.000001", "3.99999", "-3.99999", "0.999999", "1e-300", "0.1",
			"-7.0000001", "999999999999999", "999999999999999.9", "1000000000000000", "1e15", "123456789012345.6",
			"4102444800", "1.5e9", "1780000000.5", "3599.999", "2400.5", "1e-5", "100000.4", "[1.0, 2.5, {\"a\": 3.0, \"b\": [4.0]}]",
			"{\"z\": 1.0, \"a\": {\"y\": 2.0000001, \"x\": 0.5}}", "\"text\"", "true", "null"]:
		var parsed: Variant = JSON.parse_string(t)
		var c: Variant = GuardCode._canonical(parsed)
		canon.append({"json": t, "canonical": _typed(c), "signed_as": JSON.stringify(c, "", true)})
	# sign_dict / verify_dict
	var sign_cases := []
	for t: String in ["{\"name\": \"ROOKIE\", \"xp\": 1250, \"wins\": 3}", "{}", "{\"_sig\": \"old\", \"b\": 2.0, \"a\": 1}",
			"{\"name\": \"JOSÉ\", \"modes\": {\"training\": {\"wins\": 1.0, \"matches\": 2.0}}, \"list\": [3.0, 0.5, \"x\", true, null]}"]:
		var data: Dictionary = JSON.parse_string(t)
		var signed: Dictionary = guard.sign_dict(data)
		var body: Dictionary = signed.duplicate(true)
		body.erase("_sig")
		sign_cases.append({"json": t, "signed": _typed(signed), "signed_text": JSON.stringify(body, "", true),
			"file_text": JSON.stringify(signed, "\t")})
	var base: Dictionary = guard.sign_dict({"name": "ROOKIE", "xp": 1250, "wins": 3})
	var round_trip: Dictionary = JSON.parse_string(JSON.stringify(base))
	var verify_cases := []
	var variants := {
		"signed, through JSON (ints read back as floats)": round_trip,
		"an edited value": _with(round_trip, "xp", 999999.0),
		"an added key": _with(round_trip, "coins", 5.0),
		"unsigned": _without(round_trip, "_sig"),
		"_sig a number": _with(round_trip, "_sig", 12345.0),
		"_sig an array": _with(round_trip, "_sig", []),
		"_sig empty": _with(round_trip, "_sig", ""),
		"_sig in capitals": _with(round_trip, "_sig", String(round_trip._sig).to_upper()),
		"signed for another device": _signed_for(OTHER_ID, {"name": "ROOKIE", "xp": 1250, "wins": 3}),
		"signed with a 32+ character secret": _signed_with(_key(TEST_ID, "TEST-ONLY-NOT-A-SECRET-0123456789"),
			{"name": "ROOKIE", "xp": 1250, "wins": 3}),
	}
	for what: String in variants:
		var v: Dictionary = variants[what]
		var res: Dictionary = guard.verify_dict(v)
		verify_cases.append({"case": what, "input": _typed(v), "ok": bool(res.ok), "data": _typed(res.data)})
	_check(verify_cases[0].ok and not verify_cases[1].ok and not verify_cases[3].ok and not verify_cases[8].ok,
		"verify_dict: a JSON round trip passes, an edit, no signature or another device fails")
	# next_mask: xorshift64* from a set state (64-bit wrapping, >> arithmetic); decimal strings (beyond 2^53).
	var masks := []
	for state: int in [1, 0x7FFFFFFF, 0xFFFFFFFF, 0, 0x2545F491, -1, 0x0123456789ABCDEF, -0x7FFFFFFFFFFFFFFF - 1]:
		guard._mask_state = state
		var seq := []
		for i in 12:
			seq.append(str(guard.next_mask()))
		masks.append({"state": str(state), "masks": seq})
	# checksum(raw, mask) with a set salt.
	var sums := []
	for salt: int in [0, 0x5DEECE66D, 0x7FFFFFFF | (0x7FFFFFFF << 31)]:
		guard._salt = salt
		for pair: Array in [[0, 0], [200, 1], [-37, 0x2545F491], [162, -1], [0x7FFFFFFFFFFFFFFF, 12345], [-0x7FFFFFFFFFFFFFFF - 1, -2],
				[1250, 0x0123456789ABCDEF]]:
			sums.append({"salt": str(salt), "raw": str(pair[0]), "mask": str(pair[1]), "checksum": str(guard.checksum(pair[0], pair[1]))})
	var speed := []
	for pair: Array in [[3.0, 3.0], [3.0, 3.3], [3.0, 1.5], [3.0, 6.0], [3.0, -2.0], [3.0, 0.0], [3.0, 1.875], [3.0, 5.0],
			[3.0, 1.87], [3.0, 5.01], [0.0, 3.0], [1e-9, 1e-9], [3.2, 2.0]]:
		speed.append([pair[0], pair[1], GuardCode.speed_window(pair[0], pair[1])])
	var hex := "0123456789abcdef".repeat(4)
	var colons := ":".join(PackedStringArray(Array(range(0, 64, 2)).map(func(i: int) -> String: return hex.substr(i, 2).to_upper())))
	var signers := []
	# is_valid_hex_number() takes one leading sign and hex_decode() then fails on it (Godot prints an error): an
	# empty digest that still counts as a line. strip_edges() strips only characters up to the space.
	for t: String in [hex, colons + "\n", hex + "\n\n" + "ab".repeat(32) + "\n", "", hex.left(62), hex + "\n" + hex.left(63) + "z",
			"  " + hex.to_upper() + "\t\r\n", "0x" + hex.left(62), hex + hex, "-" + hex.substr(1) + "\n" + hex, "+" + hex.substr(1),
			char(1) + char(31) + " " + hex + " " + char(11) + char(12), char(160) + hex, char(0x661) + hex.substr(1), ":\n \t\n:::"]:
		var hexes := []
		for d: PackedByteArray in GuardCode.signer_digests(t):
			hexes.append(d.hex_encode())
		signers.append([t, hexes])
	_put_json("guard.json", {
		"about": "autoload/guard.gd at the pin: the HMAC key (SHA-256 of \"lw-arena|<unique id>|<secret>\"), sign_text, "
			+ "_canonical, sign_dict / verify_dict, next_mask (xorshift64* from a set _mask_state), checksum (a set _salt), "
			+ "speed_window, signer_digests. 64-bit numbers are decimal strings. Every signature uses the first key.",
		"pin": pin, "constants": gc, "keys": keys, "sign_text": texts, "canonical": canon, "sign_dict": sign_cases,
		"verify_dict": verify_cases, "next_mask": masks, "checksum": sums, "speed_window [ticks_s, wall_s, result]": speed,
		"signer_digests [text, hex digests]": signers}, "guard.gd: key, signatures, canonical form, masks, speed, signers")
	guard._mask_state = 1
	guard._salt = 0


func _with(d: Dictionary, k: String, v: Variant) -> Dictionary:
	var c := d.duplicate(true)
	c[k] = v
	return c


func _without(d: Dictionary, k: String) -> Dictionary:
	var c := d.duplicate(true)
	c.erase(k)
	return c


## `data` signed as the game on device `id` (secret "dev") signs it, through JSON as a file holds it.
func _signed_for(id: String, data: Dictionary) -> Dictionary:
	return _signed_with(_key(id, TEST_SECRET), data)


func _signed_with(key: PackedByteArray, data: Dictionary) -> Dictionary:
	guard._hmac_key = key
	var s: Dictionary = guard.sign_dict(data)
	guard._hmac_key = _key(TEST_ID, TEST_SECRET)
	return JSON.parse_string(JSON.stringify(s))


# ---------------------------------------------------------------- names and small rules of game.gd

func _names() -> void:
	var cases := []
	for c: Array in [["ROOKIE", 14], ["rookie", 14], ["  Night Howler  ", 14], ["Night Howler The Great", 14],
			["  [color=red]hacker[/color]\u0007\u202e", 14], ["  [color=red]Night Howler The Great[/color]\u0007\u202e", 14],
			["José", 14], ["MÜLLER", 14], ["straße", 14], ["Ærøskøbing", 14], ["Œuvre", 14], ["Þórr", 14], ["İstanbul", 14],
			["ıiIi", 14], ["ǅemal ǈ", 14], ["ÿ Ÿ", 14], ["ﬁx", 14], ["ẞ", 14], ["Łódź", 14], ["Đorđe", 14], ["Ŀ ŀ", 14],
			["ŉ", 14], ["Ĳ ĳ", 14], ["Ñandú", 14], ["Çağrı", 14], ["Søren", 14], ["ŠŽČ ŐŰ", 14], ["ÐÞ ðþ", 14], ["µ", 14],
			["ª º", 14], ["×÷", 14], ["Привет", 14], ["Ωμέγα", 14], ["狼", 14], ["🐺 WOLF 🐺", 14], ["ＷＯＬＦ", 14],
			["٣٤ 34", 14], ["e\u0301", 14], ["a\u200db", 14], ["\u00a0nbsp\u00a0", 14], ["tab\there", 14], ["new\nline", 14],
			["a.b-c_d e", 14], ["a  b", 14], ["   ", 14], ["", 14], ["x".repeat(20), 14], ["é".repeat(20), 14],
			["  ab  ", 1], ["ab cd", 3], ["ab é", 4], ["COLORREDNIGHT HOWLER", 14], [" trailing.", 14], ["...", 14],
			["  [b]Hello[/b] world: the very best player of all time!! ", 30], ["  Hi, [b]you[/b]!  ", 30], ["abcdefgh", 5],
			["GG WP", 30], ["first to five", 30]]:
		cases.append([c[0], c[1], String(game.clean_text(c[0], c[1]))])
	_check(String(game.clean_name("  [color=red]hacker[/color]\u0007\u202e")) == "COLORREDHACKER"
		and String(game.clean_text("  Hi, [b]you[/b]!  ", 30)) == "HI BYOUB" and String(game.clean_text("abcdefgh", 5)) == "ABCDE",
		"clean_text as run_tests.gd checks it")
	var fold := []
	for plain: String in GameCode.FOLD:
		for ch: String in String(GameCode.FOLD[plain]):
			fold.append([ch, String(GameCode._fold_letter(ch))])
	for ch: String in ["A", "a", "à", "ẞ", "ß", "Ø", "ø", "€", "😀"]:
		fold.append([ch, String(GameCode._fold_letter(ch))])
	# random_name: FIRST.pick_random(), SECOND.pick_random(), "%02d" % randi_range(1, 99), on the global
	# generator after seed(s).
	var names := []
	for s: int in [1, 2, 3, 42, 12345, 987654321]:
		seed(s)
		var five := []
		for i in 5:
			five.append(String(game.random_name()))
		names.append({"seed": s, "names": five})
	var levels := []
	var saved_profile: Dictionary = game.profile
	game.profile = GameCode.DEFAULT_PROFILE.duplicate(true)
	for xp: int in [0, 1, 499, 500, 501, 999, 1000, 1250, 12345, 1000000000]:
		game.profile.xp = xp
		levels.append([xp, int(game.level()), float(game.level_progress())])
	game.profile = saved_profile
	var mode_names := []
	var saved_settings: Dictionary = game.settings
	game.settings = GameCode.DEFAULT_SETTINGS.duplicate(true)
	for current: String in ["training", "lonewolf"]:
		game.mode = current
		for m: String in ["", "training", "lonewolf", "duo", "squad", "battle"]:
			mode_names.append([current, m, String(game.mode_name(m))])
	game.mode = "battle"
	var mode_setter := String(game.settings.mode)
	# team_type / set_team_type, step by step from the defaults.
	game.settings = GameCode.DEFAULT_SETTINGS.duplicate(true)
	var team := []
	for t: String in ["", "duel", "squad", "bogus", "duo", "solo", "duel"]:
		if t != "":
			game.set_team_type(t)
		team.append({"set_team_type": t, "team_size": int(game.team_size), "duel": bool(game.duel),
			"team_type(lonewolf)": String(game.team_type("lonewolf")), "team_type(training)": String(game.team_type("training"))})
	var sizes := []
	for n: Variant in [1, 2, 3, 4, 0, 8, -1]:
		game.team_size = n
		sizes.append([n, int(game.settings.team_size), int(game.team_size)])
	game.settings = GameCode.DEFAULT_SETTINGS.duplicate(true)
	var vib := []
	for k: String in ["footsteps", "damage", "shooting", "lobby", "nope", ""]:
		vib.append([k, bool(game.vibration_on(k))])
	game.settings = saved_settings
	var rounds := []
	var saved_rules: Dictionary = game.room_rules
	for rules: Dictionary in [{}, {"rounds": 3}, {"rounds": 0}, {"rounds": 9}, {"rounds": 3.7}, {"rounds": "x"}, {"ammo": true}]:
		game.room_rules = rules
		rounds.append({"room_rules": rules, "offline": int(game.rounds_to_win(false)), "online": int(game.rounds_to_win(true))})
	game.room_rules = saved_rules
	var player_ids := []
	for v: Variant in [_id("player0"), "0123456789ABCDEF0123456789abcdef", 42, 3.0, null, [], {}, "", true]:
		player_ids.append({"input": _typed(v), "is_player_id": bool(game.is_player_id(v))})
	var fps := []
	for hz: float in [60.0, 59.94, 50.0, 90.0, 89.0, 88.0, 120.0, 119.88, 144.0, 0.0, -1.0]:
		fps.append([hz, game.fps_options_for(hz)])
	var mates := []
	for tm: Dictionary in [{}, {"roster": "junk"}, {"my_slot": 0, "roster": [{"slot": 0, "team": 0, "bot": false, "name": "ME"},
				{"slot": 1, "team": 0, "bot": false, "name": "BUDDY"}, {"slot": 2, "team": 1, "bot": false, "name": "FOE"}]},
			{"my_slot": 1, "roster": [{"slot": 0, "team": 0, "bot": true, "name": "BOT A"}, {"slot": 1, "team": 0, "bot": false, "name": "ME"}]},
			{"my_slot": 2, "roster": [{"slot": 0, "team": 1, "name": "NO BOT KEY"}, {"slot": 2, "team": 1, "bot": false},
				{"slot": 3, "team": 1, "bot": false}]}]:
		mates.append({"team_match": tm, "team_mate_name": String(game.team_mate_name(tm))})
	_put_json("names.json", {
		"about": "game.gd's small rules at the pin: clean_text (and clean_name = clean_text(t, NAME_MAX)), _fold_letter, "
			+ "random_name after seed(s), level / level_progress, mode_name, the mode setter, team_type / set_team_type, "
			+ "the team_size setter, vibration_on (default settings), rounds_to_win, is_player_id, fps_options_for, "
			+ "team_mate_name.",
		"pin": pin, "clean_text [text, max_len, result]": cases, "_fold_letter [char, result]": fold, "random_name": names,
		"level [xp, level(), level_progress()]": levels, "mode_name [current mode, m, result]": mode_names,
		"mode = \"battle\" stores": mode_setter, "team_type": team, "team_size = n [n, stored, read]": sizes,
		"vibration_on [kind, result]": vib, "rounds_to_win": rounds, "is_player_id": player_ids,
		"fps_options_for [hz, options]": fps, "team_mate_name": mates},
		"game.gd's name rules, random names, levels, modes, team types and other small rules")


# ---------------------------------------------------------------- settings.json

func _settings() -> void:
	var d: Dictionary = GameCode.DEFAULT_SETTINGS
	var cases := {}
	var t := func(dict: Dictionary) -> PackedByteArray: return _written(dict)
	var raw := func(text: String) -> PackedByteArray: return text.to_utf8_buffer()
	# A new install: no file.
	var c := _settings_case("default", {}, cases)
	var expect: Dictionary = d.duplicate(true)
	expect.merge(GameCode.FIXED_SETTINGS, true)
	_check(c.loaded.value == expect, "default: DEFAULT_SETTINGS and the fixed behaviour")
	# Every key of DEFAULT_SETTINGS changed to another valid value, as save_settings writes it.
	var changed := {"mode": "lonewolf", "graphics": 3, "graphics_auto": false, "graphics_auto_done": true, "fps": 120,
		"sens_general": 120, "sens_reddot": 30, "sens_2x": 150, "sens_sniper": 10, "sens_freelook": 200, "dynamic_joystick": false,
		"vibrate_footsteps": false, "vibrate_damage": true, "vibrate_shooting": true, "vibration": false, "aim_precision": 2,
		"left_fire": 2, "reload_button": false, "switch_button": false, "reload_on_crosshair": false, "hold_fire_scope": false,
		"freelook_button": true, "run_mode": 0, "visual_effects": false, "minimap_turns": false, "vol_sfx": 0, "vol_music": 100,
		"vol_voice": 12, "mic_mode": 2, "speaker_mode": 0, "push_to_talk": true, "difficulty": 2, "last_pick": "kar98k",
		"team_size": 4, "practice": true, "duel": true, "chat": false, "friend_chat": false, "show_career": false,
		"challenges_from": 2, "team_status": 2, "team_fill": false, "friend_requests": false, "direct_connect": false,
		"paid_invites": false, "wall_quick": false, "hit_ring": true, "enemy_outline": false, "gunshot_alerts": false,
		"kill_badges": false, "damage_numbers": false, "dynamic_crosshair": false, "outline_color": 4, "hit_marker": false,
		"hit_marker_color": 3, "headshot_color": 2, "hit_sound": false, "damage_color": 1, "damage_style": 1, "damage_direction": false}
	var every := true
	for k: String in d:
		every = every and (k == "settings_version" or (changed.has(k) and changed[k] != d[k]))
	_check(every and changed.size() == d.size() - 1, "changed: every key but settings_version has another value")
	game.settings = d.duplicate(true)
	game.settings.merge(changed, true)
	game.settings.merge(GameCode.FIXED_SETTINGS, true)
	var before: Dictionary = game.settings.duplicate(true)
	game.persist_settings()
	_check(game.settings == before, "changed: every value is valid (the sanitizer kept them all)")
	var changed_file := _user_bytes("settings.json")
	c = _settings_case("changed", {"settings.json": changed_file}, cases)
	_check(c.loaded.value == before and _user_bytes("settings.json") == changed_file,
		"changed: loads back as saved and is written back byte for byte")
	# Older files, one per version game.gd migrates (as JSON holds them: numbers read back as floats).
	_settings_case("v1_no_version", {"settings.json": t.call({"graphics": 2, "sens_general": 40, "sens_reddot": 55,
		"sens_fire": 70, "vol_sfx": 70, "vol_music": 10, "difficulty": 0, "fps": 30, "show_fps": true, "dynamic_joystick": false,
		"mode": "lonewolf", "crosshair_color": 1})}, cases)
	c = _settings_case("v1", {"settings.json": t.call({"settings_version": 1, "sens_general": 40, "sens_reddot": 40,
		"dynamic_joystick": false, "vol_music": 10})}, cases)
	var s: Dictionary = c.loaded.value
	_check(s.sens_general == 65 and s.sens_freelook == 65 and s.sens_2x == 65 and s.dynamic_joystick == true and s.vol_music == 10,
		"v1 migrates as run_tests.gd checks")
	_settings_case("v2", {"settings.json": t.call({"settings_version": 2, "sens_general": 120, "sens_reddot": 90,
		"sens_sniper": 60, "sens_fire": 80, "dynamic_joystick": false, "graphics": 1, "vol_sfx": 85, "last_pick": "smg",
		"crosshair_color": 1, "crosshair_size": 120})}, cases)
	_settings_case("v3", {"settings.json": t.call({"settings_version": 3, "sens_general": 110, "sens_reddot": 95, "vibration": false,
		"graphics": 0, "show_fps": true, "dynamic_joystick": true, "difficulty": 2, "vol_music": 30})}, cases)
	c = _settings_case("v4", {"settings.json": t.call({"settings_version": 4, "graphics": 2, "sens_general": 150,
		"sens_reddot": 120, "sens_sniper": 60, "vibration": false, "show_fps": true, "crosshair_color": 2, "crosshair_size": 50,
		"sens_fire": 30, "dynamic_joystick": false, "difficulty": 2, "damage_numbers": false, "bogus": 1})}, cases)
	s = c.loaded.value
	_check(s.settings_version == 11 and s.graphics == 2 and s.difficulty == 2 and s.sens_general == 65 and s.sens_reddot == 85
		and s.sens_sniper == 75 and s.sens_freelook == 65 and s.sens_2x == 65 and s.vibration == true and s.vibrate_footsteps == true
		and s.show_fps == false and s.sens_fire == 100 and s.dynamic_joystick == true and not s.has("crosshair_color")
		and s.graphics_auto == false and s.mode == "training" and s.damage_numbers == true and not s.has("bogus")
		and typeof(s.graphics) == TYPE_INT, "v4 migrates as run_tests.gd checks")
	c = _settings_case("v5", {"settings.json": t.call({"settings_version": 5, "mode": "lonewolf", "graphics_auto": false,
		"show_fps": true, "vibration": false, "crosshair_color": 3, "crosshair_size": 140, "sens_fire": 80, "sens_freelook": 90,
		"sens_2x": 110, "sens_general": 150, "dynamic_joystick": false, "freelook_button": true, "vol_master": 50, "vol_sfx": 90,
		"vol_music": 41, "vol_voice": 100, "left_fire": 1, "switch_button": false})}, cases)
	s = c.loaded.value
	_check(s.mode == "lonewolf" and s.graphics_auto == false and s.left_fire == 1 and s.switch_button == false
		and s.sens_freelook == 65 and s.sens_2x == 65 and s.sens_general == 65 and s.show_fps == false and s.sens_fire == 100
		and not s.has("vol_master") and s.vol_sfx == 45 and s.vol_music == 21 and s.vol_voice == 50 and s.dynamic_joystick == true
		and s.freelook_button == false and s.vibration == false and s.vibrate_footsteps == false, "v5 migrates as run_tests.gd checks")
	c = _settings_case("v5_master_default", {"settings.json": t.call({"settings_version": 5,
		"vol_master": GameCode.OLD_MASTER_DEFAULT, "vol_sfx": 70, "vibration": true})}, cases)
	s = c.loaded.value
	_check(s.vol_sfx == 70 and s.vol_music == 45 and s.vibration == true and s.vibrate_footsteps == true, "v5 at the old master default")
	c = _settings_case("v6", {"settings.json": t.call({"settings_version": 6, "dynamic_joystick": false, "freelook_button": true,
		"vibrate_damage": true, "vibrate_footsteps": false, "vibration": false, "vol_sfx": 33, "voice_chat": true,
		"minimap_turns": false})}, cases)
	s = c.loaded.value
	_check(s.dynamic_joystick == false and s.freelook_button == true and s.vibrate_damage == true and s.vibrate_footsteps == false
		and s.vibration == false and s.vol_sfx == 33 and s.mic_mode == 1 and s.push_to_talk == true and s.minimap_turns == true,
		"v6 keeps its choices; VOICE CHAT on becomes the mic to everyone with PUSH TO TALK")
	c = _settings_case("v7", {"settings.json": t.call({"settings_version": 7, "left_fire": 0, "damage_numbers": false,
		"dynamic_crosshair": false, "minimap_turns": false, "voice_chat": false, "sens_general": 150, "wall_quick": false})}, cases)
	s = c.loaded.value
	_check(s.left_fire == 1 and s.damage_numbers == true and s.minimap_turns == false and s.mic_mode == 0 and s.wall_quick == false,
		"v7: LEFT FIRE always becomes while aiming, the minimap choice is kept")
	_settings_case("v8", {"settings.json": t.call({"settings_version": 8, "left_fire": 0, "sens_general": 150, "sens_reddot": 20,
		"sens_2x": 30, "sens_sniper": 40, "sens_freelook": 50, "damage_numbers": false, "mic_mode": 1, "push_to_talk": true})}, cases)
	_settings_case("v9", {"settings.json": t.call({"settings_version": 9, "paid_invites": false, "sens_general": 120,
		"team_size": 2, "mode": "lonewolf", "duel": true})}, cases)
	c = _settings_case("v10", {"settings.json": t.call({"settings_version": 10, "hit_ring": true, "enemy_outline": false,
		"paid_invites": false, "sens_general": 99})}, cases)
	s = c.loaded.value
	_check(s.hit_ring == false and s.enemy_outline == false and s.paid_invites == false and s.sens_general == 99, "v10 -> v11")
	_settings_case("version_string", {"settings.json": t.call({"settings_version": "7", "sens_general": 150, "left_fire": 0,
		"minimap_turns": false})}, cases)
	_settings_case("version_8_5", {"settings.json": t.call({"settings_version": 8.5, "sens_general": 150, "paid_invites": false})}, cases)
	# Keys this build does not know (a newer Godot build adds keys without a new version), and a newer version.
	var future: Dictionary = d.duplicate(true)
	future.merge({"vol_sfx": 55, "future_toggle": true, "future_level": 3, "future_ratio": 0.25, "future_list": [1, "two", false],
		"future_map": {"b": 2, "a": "x"}, "zz_last": null}, true)
	c = _settings_case("unknown_key", {"settings.json": t.call(future)}, cases)
	_check((c.unknown_keys.value as Dictionary).size() == 6 and c.loaded.value.vol_sfx == 55, "unknown_key: six unknown keys")
	var v12: Dictionary = d.duplicate(true)
	v12.merge({"settings_version": 12, "fps": 90, "vol_music": 20, "future_setting": "x"}, true)
	c = _settings_case("v12", {"settings.json": t.call(v12)}, cases)
	_check(c.loaded.value.settings_version == 11 and c.loaded.value.fps == 90, "v12: Godot reads it and stamps 11")
	# Values out of every range, wrong types, floats where ints belong.
	c = _settings_case("out_of_range", {"settings.json": t.call({"settings_version": 11, "graphics": 7, "sens_general": -40,
		"sens_reddot": 5000, "sens_2x": 200.9, "sens_sniper": -0.5, "sens_freelook": 65.7, "vol_sfx": 140, "vol_music": -1,
		"vol_voice": 250, "difficulty": 9, "aim_precision": -3, "left_fire": 3, "run_mode": 5, "mic_mode": 9, "speaker_mode": -2,
		"challenges_from": 7, "team_status": 3, "team_size": 3, "outline_color": 5, "hit_marker_color": -1, "headshot_color": 99,
		"damage_color": 4.5, "damage_style": 2, "fps": 75, "last_pick": "railgun", "mode": "battle", "vibrate_damage": "yes",
		"vibration": 0, "graphics_auto": [], "dynamic_joystick": null, "chat": "true", "practice": 1, "duel": "yes",
		"hit_marker": {}, "show_fps": true, "sens_fire": 30, "difficulty_extra": 1})}, cases)
	s = c.loaded.value
	_check(s.graphics == 3 and s.sens_general == 0 and s.sens_reddot == 200 and s.sens_2x == 200 and s.sens_sniper == 0
		and s.sens_freelook == 65 and s.vol_sfx == 100 and s.difficulty == 2 and s.fps == 60 and s.last_pick == "ar"
		and s.mode == "training" and s.vibrate_damage == false and s.show_fps == false and s.sens_fire == 100 and s.team_size == 3
		and s.damage_color == 4, "out_of_range: clamped, wrong values back to the defaults")
	_settings_case("wrong_types", {"settings.json": t.call({"settings_version": 11, "graphics": "2", "mode": 7, "last_pick": 5,
		"fps": "60", "vol_sfx": true, "difficulty": [2], "minimap_turns": "false", "sens_general": 3000000000.0,
		"sens_reddot": -1000000000000000000.0})}, cases)
	# Files a full phone, a crash or a hand edit leaves. (A whole file that no longer reads; its .bak.)
	var good_bak: PackedByteArray = t.call(_with(d, "fps", 30))
	var cut: String = changed_file.get_string_from_utf8().left(200)
	c = _settings_case("broken", {"settings.json": raw.call(cut)}, cases)
	_check(c.read_from == "" and c.loaded.value == expect, "broken: Godot starts from the defaults")
	c = _settings_case("broken_with_bak", {"settings.json": raw.call(cut), "settings.json.bak": good_bak}, cases)
	_check(c.read_from == "settings.json.bak" and c.loaded.value.fps == 30, "broken_with_bak: Godot reads the .bak")
	c = _settings_case("bak_only", {"settings.json.bak": good_bak}, cases)
	_check(c.read_from == "settings.json.bak" and c.loaded.value.fps == 30, "bak_only: Godot reads the .bak")
	_settings_case("not_object", {"settings.json": raw.call("[1, 2, 3]\n")}, cases)
	_settings_case("empty", {"settings.json": PackedByteArray()}, cases)
	var zeros := PackedByteArray()
	zeros.resize(64)
	zeros.fill(0)
	_settings_case("zeros", {"settings.json": zeros}, cases)
	var bom := PackedByteArray([0xEF, 0xBB, 0xBF])
	bom.append_array(t.call(_with(d, "fps", 90)))
	c = _settings_case("bom", {"settings.json": bom}, cases)
	_check(c.loaded.value.fps == 90, "bom: Godot skips a UTF-8 byte order mark")
	_settings_case("crlf", {"settings.json": raw.call(good_bak.get_string_from_utf8().replace("\n", "\r\n"))}, cases)
	# write_json's two steps: after two saves the file is the second and its .bak the first, no .tmp left.
	_clean_user()
	game.settings = d.duplicate(true)
	game._apply_saved_settings({})
	game.settings.fps = 30
	game.persist_settings()
	game.settings.fps = 90
	game.persist_settings()
	_check(not FileAccess.file_exists("user://settings.json.tmp"), "write_json leaves no .tmp")
	_put_bytes("settings/two_saves.json", _user_bytes("settings.json"), "user://settings.json after saving fps 30, then fps 90")
	_put_bytes("settings/two_saves.bak.json", _user_bytes("settings.json.bak"), "user://settings.json.bak after those two saves")
	_put_json("settings/expected.json", {
		"about": "settings.json cases. Each case: \"phone\" = the files in user:// before the load (user name -> golden file); "
			+ "\"read_from\" = the file Game.read_json took (\"\" = none: the defaults); \"loaded\" = Game.settings after game.gd "
			+ "_ready's load (settings = DEFAULT_SETTINGS.duplicate(true); _apply_saved_settings(_load_json(SETTINGS_PATH)); "
			+ "without start_auto_graphics); \"saved\" = the text persist_settings() then writes (Godot's behaviour, also where "
			+ "the Unity carry-over rules forbid writing); \"unknown_keys\" = keys of the file (after _migrate_settings) that "
			+ "neither DEFAULT_SETTINGS nor FIXED_SETTINGS has, as Godot's JSON read them (Godot drops them); "
			+ "\"saved_with_unknown\" = write_json's text of \"loaded\" plus those keys (what keeping them writes). "
			+ "settings/two_saves(.bak).json: write_json's .bak step.",
		"pin": pin, "cases": cases}, "settings.json: per case what Godot read, holds in memory and writes back")


## One settings.json case: the files on the phone, game.gd _ready's load, what it holds and writes.
func _settings_case(case_name: String, phone: Dictionary, cases: Dictionary) -> Dictionary:
	var listed := _phone("settings", case_name, phone)
	game.settings = GameCode.DEFAULT_SETTINGS.duplicate(true)
	var raw: Variant = game._load_json(GameCode.SETTINGS_PATH)
	var read_from := _read_from("settings.json")
	game._apply_saved_settings(raw)             # (migrates `raw` in place)
	var loaded: Dictionary = game.settings.duplicate(true)
	var unknown := {}
	for k: String in raw:
		if not GameCode.DEFAULT_SETTINGS.has(k) and not GameCode.FIXED_SETTINGS.has(k):
			unknown[k] = raw[k]
	game.persist_settings()
	var saved := "settings/%s.saved.json" % case_name
	_put_bytes(saved, _user_bytes("settings.json"), "the text Godot writes after loading case %s" % case_name)
	_check(game.settings == loaded, "%s: saving changes nothing in memory" % case_name)
	var c := {"phone": listed, "read_from": read_from, "loaded": _typed(loaded), "saved": saved, "unknown_keys": _typed(unknown)}
	if not unknown.is_empty():
		var kept := loaded.duplicate(true)
		kept.merge(unknown, true)
		c.saved_with_unknown = "settings/%s.saved_with_unknown.json" % case_name
		_put_bytes(c.saved_with_unknown, _written(kept), "case %s's loaded settings plus its unknown keys, as write_json writes them"
			% case_name)
	cases[case_name] = c
	return c


# ---------------------------------------------------------------- profile.json

func _profile() -> void:
	var dp: Dictionary = GameCode.DEFAULT_PROFILE
	var cases := {}
	var signed := func(dict: Dictionary) -> PackedByteArray: return _written(guard.sign_dict(dict))
	var raw := func(text: String) -> PackedByteArray: return text.to_utf8_buffer()
	# The default profile as its first save writes it (the clock at CLOCK_UNIX).
	_clean_user()
	game.profile = dp.duplicate(true)
	game.profile.created = CLOCK_UNIX
	game.save_profile()
	var c := _profile_case("default", {"profile.json": _user_bytes("profile.json")}, cases)
	_check(c.verified and c.loaded.value == _with(dp, "created", CLOCK_UNIX), "default: the default profile, created stamped")
	# A played profile: every key in use, as save_profile writes it.
	var played := _played()
	game.profile = played.duplicate(true)
	game._sanitize_profile()
	_check(game.profile == played, "played: every value is valid (the sanitizer keeps them all)")
	_clean_user()
	game.save_profile()
	var played_file := _user_bytes("profile.json")
	c = _profile_case("played", {"profile.json": played_file}, cases)
	_check(c.verified and c.loaded.value == played and c.saved_bytes == played_file,
		"played: verifies, loads back exactly and is written back byte for byte")
	# Edited after it was signed: Godot keeps only the name, flags "save" and saves over the file.
	var played_text := played_file.get_string_from_utf8()
	_check(played_text.contains("\"xp\": 12345\n"), "the played file holds its xp (its last key)")
	c = _profile_case("tampered", {"profile.json": raw.call(played_text.replace("\"xp\": 12345\n", "\"xp\": 999999\n"))}, cases)
	_check(not c.verified and c.loaded.value.name == "NIGHT HOWLER" and c.loaded.value.xp == 0 and c.flags == ["save"]
		and c.godot_saved_over and c.loaded_unverified.value.xp == 999999, "tampered: rejected, only the name kept, saved over")
	# A newer version (signed as such): Godot reads it and stamps version 3.
	var v4 := _with(played, "profile_version", 4)
	v4.future_key = "a newer build's"
	c = _profile_case("v4", {"profile.json": signed.call(v4)}, cases)
	_check(c.verified and c.loaded.value.profile_version == 3 and not c.loaded.value.has("future_key"),
		"v4: verified, merged as version 3")
	# Floats where ints belong (whole ones are signed as ints: guard.gd _canonical).
	var floats := dp.duplicate(true)
	floats.merge({"profile_version": 3.0, "name": "FLOAT FAN", "name_set": true, "guest_ok": true, "matches": 12.0, "wins": 5.0,
		"kills": 30.5, "xp": 2400.5, "created": 1780000000.0, "damage": 1800.75, "time_played": 3599.999, "shots": 100.0,
		"hits": 40.9, "modes": {"training": {"matches": 12.0, "wins": 5.0, "kills": 30.0}}, "recent": [{"id": _id("rival-a"),
		"name": "RIVAL", "t": 1780000100.0}], "history": [{"result": "won", "mode": "training", "enemy": "BOT", "id": "", "score": 5.0,
		"enemy_score": 2.0, "kills": 4.0, "damage": 812.5, "headshots": 1.0, "t": 1780000200.0}]}, true)
	var floats_file := floats.duplicate(true)
	floats_file._sig = guard.sign_dict(floats)._sig
	c = _profile_case("floats", {"profile.json": _written(floats_file)}, cases)
	_check(c.verified and c.loaded.value.matches == 12 and typeof(c.loaded.value.matches) == TYPE_INT and c.loaded.value.xp == 2400
		and c.loaded.value.time_played == 3599 and c.loaded.value.hits == 40, "floats: verified, whole numbers in memory")
	# Values out of every range (signed, so they get past the signature): the sanitizer repairs them.
	c = _profile_case("out_of_range", {"profile.json": signed.call(_out_of_range())}, cases)
	var p: Dictionary = c.loaded.value
	_check(c.verified and p.guest_ok == false and p.created == GameCode.UNIX_MAX and p.avatar == "emblem" and p.banner == "default"
		and p.bundle == "default" and p.signature == "BHELLOB WORLD THE VERY BEST PL" and p.hits == 10 and p.headshots == 10
		and p.damage == 3 and p.kills == GameCode.COUNTER_MAX and p.recent.size() == GameCode.MAX_RECENT
		and p.blocked.size() == GameCode.MAX_BLOCKED and p.friends.size() == GameCode.MAX_FRIENDS
		and p.friend_in.size() == GameCode.MAX_REQUESTS and p.withdrawn.size() == GameCode.MAX_REQUESTS
		and p.history.size() == GameCode.MAX_HISTORY and p.modes.training == {"matches": 3, "wins": 3, "kills": 0},
		"out_of_range: every limit holds (run_tests.gd _test_profile_keys)")
	# Older versions (run_tests.gd _test_profile_migration).
	var friend_id := _id("friend")
	c = _profile_case("v1", {"profile.json": signed.call({"name": "Old Timer", "bundle": "neon", "matches": 12, "wins": 5,
		"kills": 30, "xp": 2400, "name_set": true, "friends": {friend_id: {"name": "BUDDY"}}})}, cases)
	p = c.loaded.value
	_check(c.verified and p.guest_ok == true and p.name == "OLD TIMER" and p.modes.training == {"matches": 12, "wins": 5, "kills": 30}
		and p.profile_version == 3 and p.friends == {friend_id: {"name": "BUDDY"}}, "v1 migrates as run_tests.gd checks")
	c = _profile_case("v1_unnamed", {"profile.json": signed.call({"name": "ROOKIE", "matches": 1, "name_set": false})}, cases)
	_check(c.loaded.value.guest_ok == false and c.loaded.value.modes.training.matches == 1, "v1 without a chosen name")
	var v2 := _v2()
	c = _profile_case("v2", {"profile.json": signed.call(v2)}, cases)
	var v3: Dictionary = v2.duplicate(true)
	v3.profile_version = 3
	v3.history = []
	v3.modes.merge({"duo": {"matches": 0, "wins": 0, "kills": 0}, "squad": {"matches": 0, "wins": 0, "kills": 0}})
	v3.blocked = [{"id": _id("b"), "name": "", "t": 0}]
	_check(c.verified and c.loaded.value == v3, "v2 keeps every key and gets an empty HISTORY")
	var odd := v2.duplicate(true)
	odd.history = [{"result": "won", "mode": "training", "enemy": "BOT REX", "id": "", "score": 5, "enemy_score": 0, "kills": 5,
		"damage": 900, "headshots": 2, "t": 1780000400}]
	c = _profile_case("v2_with_history", {"profile.json": signed.call(odd)}, cases)
	_check(c.verified and (c.loaded.value.history as Array).is_empty(), "the move to version 3 starts HISTORY empty")
	# Signatures that do not hold.
	var unsigned := played.duplicate(true)
	_profile_case("unsigned", {"profile.json": _written(unsigned)}, cases)
	_profile_case("sig_number", {"profile.json": _written(_with(played, "_sig", 12345))}, cases)
	_profile_case("sig_empty", {"profile.json": _written(_with(played, "_sig", ""))}, cases)
	_profile_case("sig_array", {"profile.json": _written(_with(played, "_sig", []))}, cases)
	guard._hmac_key = _key(OTHER_ID, TEST_SECRET)
	var other := _written(guard.sign_dict(played))
	guard._hmac_key = _key(TEST_ID, TEST_SECRET)
	c = _profile_case("other_device", {"profile.json": other}, cases)
	_check(not c.verified and c.loaded_unverified.value == played, "other_device: another ANDROID_ID's signature fails")
	# Keys this build does not know, signed with the rest.
	var future := played.duplicate(true)
	future.merge({"future_key": {"nested": [1, 2.5, "x"]}, "zz_flag": true})
	c = _profile_case("unknown_key", {"profile.json": signed.call(future)}, cases)
	_check(c.verified and (c.unknown_keys.value as Dictionary).size() == 2 and c.loaded.value == played,
		"unknown_key: verified, two unknown keys (Godot drops them)")
	# Files that do not read.
	var cut := played_text.left(300)
	c = _profile_case("broken", {"profile.json": raw.call(cut)}, cases)
	_check(c.read_from == "" and c.loaded.value == dp and not c.godot_saved_over, "broken: Godot keeps the default profile, writes nothing")
	c = _profile_case("broken_with_bak", {"profile.json": raw.call(cut), "profile.json.bak": played_file}, cases)
	_check(c.read_from == "profile.json.bak" and c.verified and c.loaded.value == played, "broken_with_bak: Godot reads the .bak")
	c = _profile_case("bak_only", {"profile.json.bak": played_file}, cases)
	_check(c.read_from == "profile.json.bak" and c.loaded.value == played, "bak_only: Godot reads the .bak")
	_profile_case("not_object", {"profile.json": raw.call("[]")}, cases)
	_profile_case("empty", {"profile.json": PackedByteArray()}, cases)
	_put_json("profile/expected.json", {
		"about": "profile.json cases. \"phone\" = the files in user:// before the load; \"read_from\" = the file "
			+ "Game.read_json took; \"verified\" = Guard.verify_dict's ok (null: nothing read); \"signed_text\" = the exact "
			+ "text the signature is over (JSON.stringify of the canonical body, sorted, compact); \"flags\" = Guard.flags "
			+ "after the load; \"godot_saved_over\" = game.gd's _load_profile wrote profile.json (it saves over a rejected "
			+ "profile, and that first save stamps \"created\" with the clock: here clock_unix); \"loaded\" = Game.profile "
			+ "after _load_profile from DEFAULT_PROFILE; \"loaded_unverified\" = for a "
			+ "signature that fails, what the same migrate / merge / sanitize makes of the file's data; \"saved\" = the "
			+ "text save_profile() then writes (only for a verified file; the clock at " + str(CLOCK_UNIX)
			+ " when \"created\" is 0); \"unknown_keys\" = keys of the (migrated) data DEFAULT_PROFILE does not have; "
			+ "\"saved_with_unknown\" = the signed text of \"loaded\" plus those keys. Signed with the test key "
			+ "(manifest.json); other_device with " + OTHER_ID + "'s.",
		"pin": pin, "clock_unix": CLOCK_UNIX, "cases": cases}, "profile.json: per case what Godot verified, holds and writes back")


## One profile.json case: the files on the phone, game.gd _ready's _load_profile, what it holds and writes.
func _profile_case(case_name: String, phone: Dictionary, cases: Dictionary) -> Dictionary:
	var listed := _phone("profile", case_name, phone)
	game.profile = GameCode.DEFAULT_PROFILE.duplicate(true)
	guard.flags = PackedStringArray()
	var raw: Dictionary = GameCode.read_json(GameCode.PROFILE_PATH)
	var read_from := _read_from("profile.json")
	var before := _user_bytes("profile.json")
	var had_main := FileAccess.file_exists("user://profile.json")
	var check: Dictionary = guard.verify_dict(raw) if not raw.is_empty() else {}
	var t0 := int(Time.get_unix_time_from_system())
	game._load_profile()
	var t1 := int(Time.get_unix_time_from_system())
	var loaded: Dictionary = game.profile.duplicate(true)
	var saved_over := FileAccess.file_exists("user://profile.json") and (not had_main or _user_bytes("profile.json") != before)
	if saved_over:
		# A rejected profile is saved over at once, and that first save stamps "created" with the wall
		# clock: recorded at CLOCK_UNIX, the clock of every save here.
		_check(int(loaded.created) >= t0 and int(loaded.created) <= t1, "%s: the save over stamped the clock" % case_name)
		loaded.created = CLOCK_UNIX
	var c := {"phone": listed, "read_from": read_from, "verified": bool(check.ok) if not check.is_empty() else null,
		"signed_text": JSON.stringify(check.data, "", true) if not check.is_empty() else null,
		"flags": Array(guard.flags), "godot_saved_over": saved_over, "loaded": _typed(loaded)}
	guard.flags = PackedStringArray()
	var data: Dictionary = (check.data as Dictionary).duplicate(true) if not check.is_empty() else {}
	if not check.is_empty():
		game._migrate_profile(data)
	var unknown := {}
	for k: String in data:
		if not GameCode.DEFAULT_PROFILE.has(k):
			unknown[k] = data[k]
	c.unknown_keys = _typed(unknown)
	if not check.is_empty() and not bool(check.ok):
		game.profile = GameCode.DEFAULT_PROFILE.duplicate(true)
		var again: Dictionary = (check.data as Dictionary).duplicate(true)
		game._migrate_profile(again)
		game._merge_into(game.profile, again)
		game._sanitize_profile()
		c.loaded_unverified = _typed(game.profile.duplicate(true))
	if c.verified == true:
		game.profile = loaded.duplicate(true)
		if int(game.profile.get("created", 0)) <= 0:
			game.profile.created = CLOCK_UNIX
		_clean_user()
		game.save_profile()
		c.saved = "profile/%s.saved.json" % case_name
		c.saved_bytes = _user_bytes("profile.json")
		_put_bytes(c.saved, c.saved_bytes, "the text Godot writes when it saves case %s's profile" % case_name)
		if not unknown.is_empty():
			var kept := (game.profile as Dictionary).duplicate(true)
			kept.merge(unknown, true)
			c.saved_with_unknown = "profile/%s.saved_with_unknown.json" % case_name
			_put_bytes(c.saved_with_unknown, _written(guard.sign_dict(kept)),
				"case %s's profile plus its unknown keys, signed and written as save_profile writes" % case_name)
	cases[case_name] = c
	var kept_case := c.duplicate()
	c.erase("saved_bytes")       # (bytes are in the file; the caller's copy keeps them for its checks)
	return kept_case


## A profile in use: every key, every list, every kind of HISTORY entry.
func _played() -> Dictionary:
	var p: Dictionary = GameCode.DEFAULT_PROFILE.duplicate(true)
	p.merge({"name": "NIGHT HOWLER", "name_set": true, "guest_ok": true, "created": 1779000000, "bundle": "wolf", "avatar": "howler",
		"banner": "night_alpha", "signature": "FIRST TO FIVE", "lobby_pose": "lobby_look", "victory_pose": "victory_pose",
		"matches": 42, "wins": 23, "kills": 187, "xp": 12345, "deaths": 120, "headshots": 61, "damage": 45678, "shots": 3210,
		"hits": 1456, "rounds_won": 160, "rounds_lost": 131, "time_played": 25200,
		"modes": {"training": {"matches": 20, "wins": 14, "kills": 90}, "lonewolf": {"matches": 15, "wins": 6, "kills": 60},
			"duo": {"matches": 4, "wins": 2, "kills": 22}, "squad": {"matches": 3, "wins": 1, "kills": 15}},
		"friends": {_id("friend-a"): {"name": "ALPHA ONE"}, _id("friend-b"): {"name": "BRAVO"}, _id("friend-c"): {"name": "JOSE"}},
		"friend_in": {_id("asker-a"): {"name": "ASKER", "t": 1779000100}, _id("asker-b"): {"name": "SECOND ASKER", "t": 1779000200}},
		"friend_out": {_id("asked-a"): {"name": "ASKED", "t": 1779000300}},
		"withdrawn": [_id("gone-a")],
		"recent": [{"id": _id("rival-a"), "name": "RIVAL", "t": 1779000400}, {"id": _id("friend-a"), "name": "ALPHA ONE",
			"t": 1779000350}],
		"blocked": [{"id": _id("rude-a"), "name": "RUDE GUY", "t": 1779000050}, {"id": _id("rude-b"), "name": "", "t": 0}],
		"history": [
			{"result": "won", "mode": "lonewolf", "enemy": "RIVAL", "id": _id("rival-a"), "score": 5, "enemy_score": 3, "kills": 6,
				"damage": 1240, "headshots": 3, "t": 1779000400, "left_by_them": true},
			{"result": "lost", "mode": "training", "enemy": "BOT REX", "id": "", "score": 2, "enemy_score": 5, "kills": 3,
				"damage": 640, "headshots": 1, "t": 1779000300},
			{"result": "draw", "mode": "lonewolf", "enemy": "ALPHA ONE", "id": _id("friend-a"), "score": 4, "enemy_score": 4,
				"kills": 5, "damage": 980, "headshots": 2, "t": 1779000200, "local": true},
			{"result": "left", "mode": "duo", "enemy": "PLAYER", "id": "", "score": 1, "enemy_score": 3, "kills": 2, "damage": 300,
				"headshots": 0, "t": 1779000100, "size": 2, "bots": 1, "with": "BRAVO"},
			{"result": "ended", "mode": "squad", "enemy": "PLAYER", "id": "", "score": 0, "enemy_score": 0, "kills": 1,
				"damage": 120, "headshots": 0, "t": 1779000000, "size": 4, "bots": 7, "with": ""}]}, true)
	return p


## A profile with every value out of its range (run_tests.gd _test_profile_keys, and more).
func _out_of_range() -> Dictionary:
	var ids := []
	for i in 70:
		ids.append(_id("player%d" % i))
	var recent := [{"id": "not-an-id", "name": "X", "t": 1}]
	for i in 25:
		recent.append({"id": ids[i], "name": "  foe %d!" % i, "t": 1700000000 + i})
	recent.insert(2, {"id": ids[0], "name": "AGAIN", "t": 5})
	recent.append("junk")
	var reqs := {"bad": {"name": "X", "t": 1}, ids[65]: "not a dict"}
	for i in 60:
		reqs[ids[i]] = {"name": "asker %d" % i, "t": -5 if i == 0 else 1700000000}
	var pals := {"not-an-id": {"name": "X"}}
	for i in 55:
		pals[ids[i]] = {"name": "pal %d" % i}
	var hist: Array = [{"result": "victory", "mode": "training", "enemy": "X", "id": "", "score": 1, "enemy_score": 0, "kills": 1,
			"damage": 1, "headshots": 0, "t": 1}, "junk",
		{"result": "won", "mode": "battle", "enemy": 5, "id": "zz", "score": 150, "enemy_score": -3, "kills": 5000, "damage": 2000000,
			"headshots": 99999, "t": -5, "local": "yes", "left_by_them": true, "size": 3, "bots": 9, "with": 5},
		{"result": "lost", "mode": "duo", "enemy": "  team rival! ", "id": ids[1], "score": 2.7, "enemy_score": 5, "kills": 1,
			"damage": 100, "headshots": 0, "t": 1780000000, "size": 2, "bots": 9, "with": "  buddy "}]
	for i in 22:
		hist.append({"result": "draw", "mode": "training", "enemy": "BOT %d" % i, "id": "", "score": 1, "enemy_score": 1,
			"kills": i, "damage": i * 10, "headshots": 0, "t": 1780000000 + i})
	var p: Dictionary = GameCode.DEFAULT_PROFILE.duplicate(true)
	p.merge({"name": "  [color=red]Night Howler The Great[/color]\u0007\u202e", "bundle": "dragon", "matches": -5, "wins": 9,
		"kills": 2000000000, "xp": -40, "deaths": -1, "headshots": 40, "damage": 3.7, "shots": 10, "hits": 25, "rounds_won": 4.0,
		"rounds_lost": 2, "time_played": -60, "name_set": "yes", "guest_ok": 1, "created": 5000000000, "avatar": "dragon",
		"banner": "gold", "signature": "  [b]Hello[/b] world: the very best player of all time!! ", "lobby_pose": "dance",
		"victory_pose": 5, "modes": {"training": {"matches": 3, "wins": 9, "kills": -2}, "battle": {"matches": 5}, "duo": "junk",
			"lonewolf": {"matches": 2.5, "wins": "x", "kills": 10000000000}, "squad": {"matches": 7, "wins": 7, "kills": 7}},
		"recent": recent, "friend_in": reqs, "friend_out": reqs.duplicate(true), "friends": pals,
		"blocked": [{"id": ids[60], "name": "  rude guy! ", "t": 1700000000}, {"id": ids[60], "name": "AGAIN"}, {"id": "zz"},
			{"name": "X"}, ids[61], 42, {"id": ids[62], "name": 5, "t": -4}] + ids.slice(0, 60),
		"withdrawn": [ids[3], 7, "zz", ids[3]] + ids.slice(4, 60), "history": hist}, true)
	return p


## run_tests.gd _test_profile_migration's version 2 profile (from before HISTORY).
func _v2() -> Dictionary:
	var v2: Dictionary = GameCode.DEFAULT_PROFILE.duplicate(true)
	v2.merge({"name": "NEW ONE", "name_set": true, "guest_ok": false, "created": 1780000000, "avatar": "royal", "signature": "GG",
		"matches": 9, "wins": 4, "kills": 11, "xp": 900, "deaths": 7, "headshots": 3, "damage": 1800, "shots": 120, "hits": 40,
		"rounds_won": 20, "rounds_lost": 15, "time_played": 3600,
		"modes": {"training": {"matches": 6, "wins": 3, "kills": 8}, "lonewolf": {"matches": 3, "wins": 1, "kills": 2}},
		"recent": [{"id": _id("r"), "name": "RIVAL", "t": 1780000100}], "blocked": [_id("b")],
		"friend_in": {_id("i"): {"name": "ASKER", "t": 1780000200}},
		"friend_out": {_id("o"): {"name": "ASKED", "t": 1780000300}}, "friends": {_id("friend"): {"name": "BUDDY"}}}, true)
	v2.profile_version = 2
	v2.erase("history")
	return v2


# ---------------------------------------------------------------- hud_layout.json (read and written by Game)

func _hud() -> void:
	var hl: Variant = load("res://scripts/hud_layout.gd")
	var cases := {}
	# The default layout and one the editor changed, as the HUD editor saves them (HudLayout.to_save).
	_clean_user()
	game.save_hud_layout(hl.to_save(hl.resolve({})))
	_hud_case("default", {"hud_layout.json": _user_bytes("hud_layout.json")}, cases, hl)
	_clean_user()
	game.save_hud_layout(hl.to_save(hl.resolve({"fire_r": {"x": 0.81234567, "y": 0.70004, "s": 0.2, "o": 0.756, "a": "r"},
		"joystick": {"x": 0.2, "y": 0.7, "s": 0.3, "o": 0.6, "a": "l"}, "minimap": {"x": 0.1, "y": 0.15, "s": 0.3, "o": 1.0, "a": "c"}})))
	var edited := _user_bytes("hud_layout.json")
	var c := _hud_case("edited", {"hud_layout.json": edited}, cases, hl)
	_check(c.uses_saved and is_equal_approx(float(c.current.value.fire_r.x), 0.8123), "edited: the HUD uses the saved places")
	# A layout of a newer version (the HUD ignores it) and a file that does not read.
	var newer: Dictionary = JSON.parse_string(edited.get_string_from_utf8())
	newer._v = 6
	c = _hud_case("v6", {"hud_layout.json": _written(newer)}, cases, hl)
	_check(not c.uses_saved, "v6: the HUD falls back to the defaults")
	_hud_case("broken", {"hud_layout.json": edited.get_string_from_utf8().left(120).to_utf8_buffer()}, cases, hl)
	_put_json("hud/expected.json", {
		"about": "hud_layout.json as Game reads and writes it (the layout's meaning is HudLayout's, the hud lane's). "
			+ "\"loaded\" = Game.hud_layout after _ready's load (read_json: numbers as floats); \"uses_saved\" = "
			+ "HudLayout.current() takes it (\"_v\" == HudLayout.VERSION); \"current\" = HudLayout.current(); \"saved_as_is\" = "
			+ "the text Game.save_hud_layout writes for \"loaded\" unchanged (floats as read: \"_v\": 5.0); \"saved\" = the "
			+ "text the HUD editor's save writes (Game.save_hud_layout(HudLayout.to_save(HudLayout.current()))).",
		"pin": pin, "cases": cases}, "hud_layout.json: what Game reads, keeps and writes")


func _hud_case(case_name: String, phone: Dictionary, cases: Dictionary, hl: Variant) -> Dictionary:
	var listed := _phone("hud", case_name, phone)
	var read: Variant = game._load_json(GameCode.HUD_PATH)
	game.hud_layout = read if read is Dictionary else {}
	var read_from := _read_from("hud_layout.json")
	var loaded: Dictionary = game.hud_layout.duplicate(true)
	var v: Variant = loaded.get("_v", 0)
	var current: Dictionary = hl.current()
	var c := {"phone": listed, "read_from": read_from, "loaded": _typed(loaded),
		"uses_saved": (v is int or v is float) and int(v) == hl.VERSION, "current": _typed(current)}
	_clean_user()
	game.save_hud_layout(loaded)
	c.saved_as_is = "hud/%s.saved_as_is.json" % case_name
	_put_bytes(c.saved_as_is, _user_bytes("hud_layout.json"), "Game.save_hud_layout of case %s's layout as read" % case_name)
	_clean_user()
	game.save_hud_layout(hl.to_save(current))
	c.saved = "hud/%s.saved.json" % case_name
	_put_bytes(c.saved, _user_bytes("hud_layout.json"), "the HUD editor's save of case %s's layout" % case_name)
	cases[case_name] = c
	return c


# ---------------------------------------------------------------- manifest

func _manifest() -> void:
	var sources := {}
	for s: String in SOURCES:
		sources[s] = FileAccess.get_sha256("res://" + s)
	var listed := {}
	var names := files.keys()
	names.sort()
	for n: String in names:
		listed[n] = files[n]
	_put_json("manifest.json", {
		"about": "Goldens of the Godot game's save data for the Unity port (data lane), made by make_save.gd (its header "
			+ "says how to run it). Regenerate when the pin moves and a source below changed (PLAN 0.1). The user:// files "
			+ "are byte for byte what the game wrote or reads; the value files (manifest.json, save_tables.json, "
			+ "game_constants.json, guard.json, names.json, <area>/expected.json) are standard JSON whose numbers have 17 "
			+ "significant digits: a correctly rounded parser (System.Text.Json) reads back Godot's exact doubles.",
		"pin": pin, "godot": String(Engine.get_version_info().string), "test_unique_id": TEST_ID, "test_secret": TEST_SECRET,
		"hmac_key_text": "lw-arena|%s|%s" % [TEST_ID, TEST_SECRET], "hmac_key_hex": _key(TEST_ID, TEST_SECRET).hex_encode(),
		"clock_unix": CLOCK_UNIX, "sources_sha256": sources, "files": listed}, "this list")
