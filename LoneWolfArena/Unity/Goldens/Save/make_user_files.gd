extends SceneTree
## Godot-made golden of the files the Godot game keeps in user:// (PLAN 2.5, the carry-over), for the Unity port's
## data lane (STEP 3a: Tests/App/CarryOverProofTests, the ledger of each file's C# reader, its golden test and its
## quarantine test): every user:// path as the game's own constants and functions give it on a player's phone (no
## LW_NET_ROLE: the identity key and the session file of a phone, not of a local test role), with the script and the
## name that hold it, and every "user://" text in the code of scripts/ and autoload/ with the scripts it is in. That
## second list is the safety net: a file the game starts to keep at a later pin is a text that FILES does not name,
## and this script fails until FILES (and with it the Unity ledger) names it.
##
## Run it with Godot 4.7.2 on the data lane's worktree (imported once), with the lane's own user folder (<scratch>
## is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/data/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Save/make_user_files.gd -- <empty output folder> <pin>
## Then compare <output folder>/user_files.json with this folder's (cmp) and copy it over when the pin moved and a
## script named in it changed (PLAN 0.1). It reads the game's scripts and writes only user_files.json in the output
## folder (no file of user://). Exit code 0: written and every check passed; 1: a check failed (each printed as
## "CHECK FAILED"); 2: wrong arguments or LW_NET_ROLE set. Deterministic: a second run writes the same bytes.

## Each file the game keeps in user://: the script and the constant (or the static function, "name()") that holds
## its path, in PLAN 2.5's order.
const FILES := [
	["autoload/game.gd", "SETTINGS_PATH"],
	["autoload/game.gd", "PROFILE_PATH"],
	["autoload/game.gd", "HUD_PATH"],
	["scripts/net_chat.gd", "CHAT_PATH"],
	["scripts/cloud.gd", "_key_path()"],
	["scripts/cloud.gd", "resume_path()"],
	["scripts/server_api.gd", "RECOVERY_PATH"],
	["scripts/server_api.gd", "BONUS_PATH"],
	["scripts/server_api.gd", "ORDER_PATH"],
	["scripts/device_restore.gd", "STATE_PATH"],
	["scripts/device_restore.gd", "OWED_PATH"],
]
## The folders whose scripts are the game's code.
const CODE := ["autoload", "scripts"]
## user:// itself: the root that CLEAR CACHE (cache_cleaner.gd) and DELETE MY DATA (settings_account.gd
## erase_files) walk; not a file.
const ROOT := "user://"

var fails := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not DirAccess.dir_exists_absolute(args[0]) or args[1].strip_edges().is_empty():
		printerr("usage: ... -s make_user_files.gd -- <empty output folder> <pin>")
		quit(2)
		return
	if OS.get_environment("LW_NET_ROLE") != "":
		printerr("LW_NET_ROLE is set: the paths would be a local test role's, not a phone's")
		quit(2)
		return
	await process_frame          # the autoloads are in the tree and ready
	var out_dir: String = args[0]

	# Every "user://" text of the game's code (comment lines left out), and the scripts it is in.
	var texts := {}
	var scripts := PackedStringArray()
	for folder: String in CODE:
		_collect("res://" + folder, scripts)
	scripts.sort()
	var quoted := RegEx.create_from_string("([\"'])(user://[^\"']*)\\1")
	for rel: String in scripts:
		var lines := FileAccess.get_file_as_string("res://" + rel).split("\n")
		for line: String in lines:
			if line.strip_edges().begins_with("#"):
				continue
			for m in quoted.search_all(line):
				var text := m.get_string(2)
				if not texts.has(text):
					texts[text] = []
				if not (texts[text] as Array).has(rel):
					(texts[text] as Array).append(rel)
	_check(scripts.size() > 50, "the game's scripts were read (%d)" % scripts.size())

	# Each file's path as the game gives it on a phone (loaded now, not named in this script: these scripts name
	# the autoloads, which a script parsed before the autoloads are in the tree cannot see).
	var files := []
	var named := {}
	for f: Array in FILES:
		var rel: String = f[0]
		var name: String = f[1]
		var code: GDScript = load("res://" + rel)
		var path := ""
		if name.ends_with("()"):
			path = String(code.call(name.trim_suffix("()")))
		else:
			path = String(code.get_script_constant_map().get(name, ""))
		# The text in the code that gives it: the path itself, or for a function the text it formats ("%s": the
		# test role's suffix, "" on a phone).
		var text := ""
		for t: String in texts:
			if (texts[t] as Array).has(rel) and (t == path or (name.ends_with("()") and t.replace("%s", "") == path)):
				text = t
		_check(path.begins_with(ROOT) and path.length() > ROOT.length() and not path.substr(ROOT.length()).contains("/"),
			"%s %s is a file at the top of user:// (%s)" % [rel, name, path])
		_check(text != "", "%s %s: its text is in the script" % [rel, name])
		_check(not named.has(path), "%s is named once" % path)
		named[path] = true
		files.append({"from": rel + " " + name, "path": path, "text": text})

	# The safety net: every user:// text is one of FILES' or the root.
	var known := {ROOT: true}
	for f: Dictionary in files:
		known[f.text] = true
	for t: String in texts:
		_check(known.has(t), "\"%s\" (%s) is a file FILES names, or user:// itself" % [t, ", ".join(texts[t])])

	var info := Engine.get_version_info()
	var doc := {
		"about": "The files the Godot game keeps in user:// (make_user_files.gd says how it was made): files[] = "
			+ "each file's path on a phone as the game's own code gives it (from: the script and the constant or "
			+ "static function that holds it; text: the text in that script, \"%s\" being a local test role's "
			+ "suffix, \"\" on a phone), in PLAN 2.5's order; texts = every \"user://\" text in the code of "
			+ "scripts/ and autoload/ (comment lines left out) and the scripts it is in: each is a file of files[] "
			+ "or user:// itself (the root CLEAR CACHE and DELETE MY DATA walk). Besides the files, the game's safe "
			+ "saves leave <save>.tmp and <save>.bak (game.gd write_json; read_json reads the .bak), which "
			+ "Goldens/Save/settings and profile hold as Godot wrote them.",
		"godot": "%s.%s.%s-%s" % [info.major, info.minor, info.patch, info.status],
		"pin": args[1],
		"files": files,
		"texts": texts,
	}
	_check(files.size() == FILES.size(), "every file of FILES")

	var file := FileAccess.open(out_dir.path_join("user_files.json"), FileAccess.WRITE)
	if file == null:
		printerr("cannot write user_files.json in the output folder")
		quit(1)
		return
	file.store_string(JSON.stringify(doc, "\t", true) + "\n")
	file.close()
	print("user_files.json written: ", files.size(), " files, ", texts.size(), " texts (", fails, " failed checks)")
	quit(1 if fails > 0 else 0)


## Every .gd file under `dir` (res://...), relative to res:// with "/", into `into`.
func _collect(dir: String, into: PackedStringArray) -> void:
	for f in DirAccess.get_files_at(dir):
		if f.get_extension() == "gd":
			into.append(dir.trim_prefix("res://").path_join(f))
	for d in DirAccess.get_directories_at(dir):
		_collect(dir.path_join(d), into)


func _check(ok: bool, what: String) -> void:
	if not ok:
		fails += 1
		printerr("CHECK FAILED: ", what)
