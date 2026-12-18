extends SceneTree
## Godot-made goldens of what the Godot game keeps of a player's WARDROBE choices in the profile, for the
## Unity port's save (Core.Rules.SaveTables.BUNDLE_INFO_IDS, Save.GameState.LOBBY_POSES): the outfits'
## ids (CharacterModel.BUNDLE_INFO, nine since BLAZE RUNNER, VOID PHANTOM and GOLD STRIKE), the lobby
## poses (Game.LOBBY_POSES, with RANDOM since 1.14), Game.avatar_ids() (every outfit's portrait is a
## profile picture), lobby_pose_clip, what _sanitize_profile keeps of an outfit, a portrait and a pose,
## and signed profile.json files that wear them, as the game's own save_profile writes them, with what
## _load_profile then holds and the text save_profile writes back.
## make_save.gd's goldens (manifest.json) stay at their pin; this file is made at a later commit of the
## Godot game, the one whose wardrobe the port now keeps (wardrobe_save.json "pin", with the SHA-256 of
## the files it read). Same test device and key as make_save.gd: no real player's data, id or secret.
##
## Run it with Godot 4.7.2 on the lane's worktree, with the lane's own user folder (<scratch> is the
## lane's scratch folder: never write a machine path into a file here), after the import once:
##   XDG_DATA_HOME=<scratch>/<lane>/xdg godot --headless --path <worktree>/LoneWolfArena --import
##   XDG_DATA_HOME=<scratch>/<lane>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Save/make_wardrobe_save.gd -- <empty output folder> <commit>
## then copy wardrobe_save.json and wardrobe/ into Goldens/Save (a second run writes the same bytes), and
## restore any tracked .import file the import touched (git checkout -- <path>). Exit code 0: written and
## every self-check passed; 1: a self-check failed (each printed as "[golden] FAIL"); 2: wrong arguments,
## or a user folder that is not the run's own (then it touched no file). As make_save.gd, it writes and
## deletes profile.json (with its .bak and .tmp) and golden_tmp.json in user://, so it stops before it
## touches any file unless XDG_DATA_HOME names an absolute folder of the run's own.

const TEST_ID := "test-device-0001"
const TEST_SECRET := "dev"
const CLOCK_UNIX := 1780000000
const SOURCES := ["autoload/game.gd", "autoload/guard.gd", "scripts/character_model.gd"]
const USER_FILES := ["profile.json", "golden_tmp.json"]

var out := ""
var pin := ""
var game
var guard
var GameCode
var CM
var files := {}
var fails := 0


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not args[0].is_absolute_path() or args[1].strip_edges().is_empty():
		printerr("[golden] usage: godot --headless --path <game> -s make_wardrobe_save.gd -- <absolute output folder> <commit>")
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
	CM = load("res://scripts/character_model.gd")
	_check(not OS.has_feature("template"), "run with the editor binary")
	_clean_user()
	guard._hmac_key = ("lw-arena|%s|%s" % [TEST_ID, TEST_SECRET]).sha256_buffer()
	_tables_and_cases()
	_clean_user()
	if fails > 0:
		printerr("[golden] %d self-check(s) FAILED" % fails)
	print("[golden] %d files written to the output folder, %d self-check failures" % [files.size(), fails])
	quit(1 if fails > 0 else 0)


## make_save.gd _user_folder_problem, word for word.
func _user_folder_problem() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").strip_edges()
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set to an absolute folder: user:// is the user folder every Godot run " \
				+ "shares (run with XDG_DATA_HOME=<scratch>/<lane>/xdg)"
	xdg = xdg.simplify_path().trim_suffix("/")
	var home := OS.get_environment("HOME").strip_edges()
	if home != "" and xdg == home.path_join(".local/share").simplify_path().trim_suffix("/"):
		return "XDG_DATA_HOME is the default folder every Godot run shares (run with XDG_DATA_HOME=<scratch>/<lane>/xdg)"
	var user_dir := OS.get_user_data_dir().simplify_path()
	if not user_dir.begins_with(xdg + "/"):
		return "user:// (%s) is not inside XDG_DATA_HOME (%s)" % [user_dir, xdg]
	return ""


func _check(cond: bool, what: String) -> void:
	if not cond:
		fails += 1
		printerr("[golden] FAIL " + what)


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


## A golden of values: Godot's JSON, keys in the order they were made (no float and no control character
## in any text here, so Godot's text is standard JSON as it is). Checked: Godot's parser reads it back as
## the same values (make_save.gd _read_diff).
func _put_json(rel: String, data: Variant, what: String) -> void:
	var text := JSON.stringify(data, "\t", false, true)
	var back := JSON.new()
	var diff := _read_diff(data, back.data, rel) if back.parse(text) == OK else rel + ": " + back.get_error_message()
	if diff != "":
		printerr("[golden] " + diff)
	_check(diff == "", rel + ": standard JSON that reads back as the same values")
	_put_bytes(rel, (text + "\n").to_utf8_buffer(), what)


## make_save.gd _read_diff, word for word: "" when `got` (parsed JSON) is `want` as a JSON parser gives it
## back (numbers come back as floats), else where they first differ.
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


## make_save.gd _typed / _types: a value and the Godot type of every part of it.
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


func _user_bytes(name: String) -> PackedByteArray:
	return FileAccess.get_file_as_bytes("user://" + name) if FileAccess.file_exists("user://" + name) else PackedByteArray()


func _sha256(res_path: String) -> String:
	return FileAccess.get_sha256(ProjectSettings.globalize_path("res://" + res_path))


# ---------------------------------------------------------------- the tables and the profiles

func _tables_and_cases() -> void:
	var bundle_ids := []
	for b: Dictionary in CM.BUNDLE_INFO:
		bundle_ids.append(String(b.id))
	_check(bundle_ids.size() == 9 and bundle_ids.slice(6) == ["blaze", "phantom", "strike"],
		"nine outfits, BLAZE RUNNER, VOID PHANTOM and GOLD STRIKE last")
	var bundle_info := []
	for id: String in bundle_ids + ["", "BLAZE", "Blaze", "blaze ", " phantom", "strikes", "random", "night_mask"]:
		bundle_info.append([id, String(CM.bundle_info(id).id)])
	var clips := []
	for v: String in GameCode.LOBBY_POSES + ["dance", "victory", "lobby_stance"]:
		clips.append([v, game.lobby_pose_clip(v)])
	_check(game.lobby_pose_clip("random") == "" and game.lobby_pose_clip("") == CM.STANCE,
		"RANDOM is a gesture now and then (\"\"), no choice STAND TALL")
	var avatars := Array(game.avatar_ids())
	_check(avatars.slice(avatars.size() - 3) == ["blaze", "phantom", "strike"], "the new outfits' portraits are profile pictures")

	# _sanitize_profile on each choice, kept or not: the outfit, the portrait, the two poses.
	var sanitized := []
	var choices := []
	for id: String in bundle_ids:
		choices.append({"bundle": id, "avatar": id})
	for v: String in GameCode.LOBBY_POSES:
		choices.append({"lobby_pose": v})
	for v: String in GameCode.VICTORY_POSES:
		choices.append({"victory_pose": v})
	for bad: Dictionary in [{"bundle": "BLAZE", "avatar": "Blaze"}, {"bundle": "blaze ", "avatar": " strike"},
			{"lobby_pose": "RANDOM"}, {"lobby_pose": "random "}, {"lobby_pose": "lobby_stance"}, {"victory_pose": "random"},
			{"lobby_pose": 7}, {"bundle": "random", "avatar": "random"}]:
		choices.append(bad)
	for choice: Dictionary in choices:
		game.profile = GameCode.DEFAULT_PROFILE.duplicate(true)
		game.profile.merge(choice, true)
		game._sanitize_profile()
		var kept := {}
		for k: String in ["bundle", "avatar", "lobby_pose", "victory_pose"]:
			kept[k] = game.profile[k]
		sanitized.append({"set": choice, "kept": kept})

	# Profiles that wear them, saved and loaded by the game itself.
	var cases := {}
	_case(cases, "blaze_random", {"name": "BLAZE FAN", "name_set": true, "guest_ok": true, "bundle": "blaze",
		"avatar": "blaze", "lobby_pose": "random", "victory_pose": "victory_pose", "banner": "default"})
	_case(cases, "phantom_hip", {"name": "VOID WALKER", "name_set": true, "guest_ok": true, "bundle": "phantom",
		"avatar": "phantom", "lobby_pose": "lobby_hip", "victory_pose": "victory"})
	_case(cases, "strike_look", {"name": "GOLD RUSH", "name_set": true, "guest_ok": true, "bundle": "strike",
		"avatar": "strike", "lobby_pose": "lobby_look", "victory_pose": ""})
	_case(cases, "wolf_random_blaze_face", {"name": "NIGHT ALPHA", "name_set": true, "guest_ok": true, "bundle": "wolf",
		"avatar": "blaze", "lobby_pose": "random", "victory_pose": ""})

	var sha := {}
	for s: String in SOURCES:
		sha[s] = _sha256(s)
	_put_json("wardrobe_save.json", {
		"about": "What the Godot game keeps of a player's WARDROBE choices in the profile (make_wardrobe_save.gd; its header "
			+ "says how to run it), at the commit \"pin\" (later than manifest.json's pin). \"cases\": profile.json files "
			+ "that wear them, as profile/expected.json's cases: \"phone\" = the file in user:// (written by save_profile "
			+ "with the test key, manifest.json's), \"verified\" = Guard.verify_dict's ok, \"loaded\" = Game.profile after "
			+ "_load_profile, \"saved\" = the text save_profile then writes. \"_sanitize_profile\": the profile's outfit, "
			+ "picture and poses after _sanitize_profile of DEFAULT_PROFILE with \"set\" merged in.",
		"pin": pin, "godot": "%s.%s.%s-%s (%s)" % [Engine.get_version_info().major, Engine.get_version_info().minor,
			Engine.get_version_info().patch, Engine.get_version_info().status, Engine.get_version_info().build],
		"test_unique_id": TEST_ID, "test_secret": TEST_SECRET, "clock_unix": CLOCK_UNIX, "sources_sha256": sha,
		"CharacterModel.BUNDLE_INFO.id": bundle_ids,
		"CharacterModel.bundle_info(id).id": bundle_info,
		"CharacterModel.STANCE": CM.STANCE,
		"Game.LOBBY_POSES": _typed(GameCode.LOBBY_POSES),
		"Game.VICTORY_POSES": _typed(GameCode.VICTORY_POSES),
		"Game.avatar_ids()": avatars,
		"Game.lobby_pose_clip(v)": clips,
		"_sanitize_profile": sanitized,
		"cases": cases,
		"files": files.duplicate(),
	}, "the wardrobe's tables, rules and profile cases")


## One profile wearing `wears`: DEFAULT_PROFILE with it, created at CLOCK_UNIX, written by save_profile
## (signed with the test key), then loaded by _load_profile from DEFAULT_PROFILE and saved again.
func _case(cases: Dictionary, case_name: String, wears: Dictionary) -> void:
	_clean_user()
	game.profile = GameCode.DEFAULT_PROFILE.duplicate(true)
	game.profile.merge(wears, true)
	game.profile.created = CLOCK_UNIX
	game._sanitize_profile()
	for k: String in wears:
		_check(game.profile[k] == wears[k], "%s: %s is kept as chosen" % [case_name, k])
	game.save_profile()
	var file := _user_bytes("profile.json")
	var rel := "wardrobe/%s.json" % case_name
	_put_bytes(rel, file, "user://profile.json before the load (case %s)" % case_name)
	game.profile = GameCode.DEFAULT_PROFILE.duplicate(true)
	guard.flags = PackedStringArray()
	var check: Dictionary = guard.verify_dict(GameCode.read_json(GameCode.PROFILE_PATH))
	game._load_profile()
	var loaded: Dictionary = game.profile.duplicate(true)
	_check(bool(check.ok) and _user_bytes("profile.json") == file and guard.flags.is_empty(),
		"%s: verified, loaded without a write or a flag" % case_name)
	for k: String in wears:
		_check(loaded[k] == wears[k], "%s: the load keeps %s" % [case_name, k])
	_clean_user()
	game.save_profile()
	var saved := _user_bytes("profile.json")
	_check(saved == file, "%s: saved back byte for byte" % case_name)
	var saved_rel := "wardrobe/%s.saved.json" % case_name
	_put_bytes(saved_rel, saved, "the text Godot writes when it saves case %s's profile" % case_name)
	cases[case_name] = {"phone": {"profile.json": rel}, "verified": bool(check.ok), "flags": Array(guard.flags),
		"loaded": _typed(loaded), "saved": saved_rel}
	_clean_user()
