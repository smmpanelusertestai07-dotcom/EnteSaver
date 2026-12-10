extends SceneTree
## The reverse golden of the server lane (PLAN 3.5): the files the C# port wrote (Goldens/Server/from_unity/, made by
## WolfArena.Server's tests: ServerFromUnityTests with WA_WRITE_FROM_UNITY=1) read by the real Godot 4.7.2 with the
## game's own loaders at the pin: scripts/server_api.gd's kept_recovery, bonus_seen (STEP 2a) and kept_orders (STEP
## 2b: on a client of its own, not in the tree), autoload/game.gd's read_json (the file, else its .bak), and
## scripts/device_restore.gd's open_blob (STEP 3a: a copy the port sealed, opened with the keys derive() makes from the
## phone id and rounds the question names). Run it from the worktree's Godot game, with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/server/xdg godot --headless --path <worktree>/LoneWolfArena \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Server/read_from_unity.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Server/from_unity
## It copies the folder's files into user://from_unity/ (deleted again at the end), so it refuses to start (exit 2)
## without that user folder of its own (as make_server.gd). It answers each question of the folder's cases.json
## and writes them to read.json in that folder (naming the pin): {"fn", "file", "out"} per question, in order. The
## C# test compares each answer with its own reading of the same files. Nothing here talks to a server: the game's
## autoloads are taken out before they start.

const PIN := "19eeff1"
const GODOT := "4.7.2"
const INTO := "user://from_unity"
const SOURCE := "scripts/server_api.gd, autoload/game.gd, scripts/device_restore.gd"     # (the loaders it asks)

var fails := 0


func _initialize() -> void:
	# The game's autoloads are made but not yet in the tree: taken out, they never start (nothing here needs them),
	# so no request can leave and nothing of the game reads or writes the user folder.
	for n: Node in root.get_children():
		root.remove_child(n)
		n.free()
	var why := _not_own_user_folder()
	if why != "":
		printerr("[read_from_unity] %s; run it with XDG_DATA_HOME=<scratch>/server/xdg (it writes and deletes %s/)" % [why, INTO])
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not String(args[0]).is_absolute_path():
		printerr("[read_from_unity] usage: godot --headless --path <game> -s read_from_unity.gd -- <absolute from_unity folder>")
		quit(2)
		return
	var folder := String(args[0]).trim_suffix("/")
	var v := Engine.get_version_info()
	if "%d.%d.%d" % [v.major, v.minor, v.patch] != GODOT:
		_fail("Godot %s, not %s" % [String(v.string), GODOT])
	var api: GDScript = load("res://scripts/server_api.gd")
	var game: GDScript = load("res://autoload/game.gd")
	var restore: GDScript = load("res://scripts/device_restore.gd")
	var cases: Variant = JSON.parse_string(FileAccess.get_file_as_string(folder + "/cases.json"))
	if api == null or game == null or restore == null or not cases is Dictionary or not (cases as Dictionary).get("asks") is Array:
		_fail("the game's scripts or %s/cases.json did not load" % folder)
		quit(1)
		return
	_clear()
	DirAccess.make_dir_recursive_absolute(INTO)
	for name: String in DirAccess.get_files_at(folder):
		if name == "cases.json" or name == "read.json":
			continue
		var f := FileAccess.open(INTO.path_join(name), FileAccess.WRITE)
		f.store_buffer(FileAccess.get_file_as_bytes(folder.path_join(name)))
		f.close()
	var read: Array = []
	for ask: Dictionary in (cases as Dictionary).asks:
		var path := INTO.path_join(String(ask.file))
		var out: Variant = null
		match String(ask.fn):
			"kept_recovery":
				out = api.call("kept_recovery", String(ask.id), path)
			"bonus_seen":
				out = api.call("bonus_seen", String(ask.id), int(ask.at), path)
			"kept_orders":
				var node: Node = api.new()
				node.set("order_path", path)
				out = JSON.stringify(node.call("kept_orders", int(ask.at)))
				node.free()
			"read_json":
				out = JSON.stringify(game.call("read_json", path))
			"open_blob":
				var keys: Dictionary = restore.call("derive", String(ask.id), int(ask.rounds))
				out = JSON.stringify(restore.call("open_blob", FileAccess.get_file_as_string(path), keys))
			_:
				_fail("a question this script does not know: " + JSON.stringify(ask))
		read.append({"fn": ask.fn, "file": ask.file, "out": out})
	_clear()
	var f := FileAccess.open(folder + "/read.json", FileAccess.WRITE)
	if f == null:
		_fail("cannot write read.json")
	else:
		f.store_string(JSON.stringify({"pin": PIN, "source": SOURCE, "godot": GODOT, "read": read}, "\t") + "\n")
		f.close()
	print("[read_from_unity] %s: %d answers, %s" % [folder, read.size(), "done" if fails == 0 else "%d FAILURES" % fails])
	quit(1 if fails > 0 else 0)


## As make_server.gd's: why this run's user folder is not one of its own ("" when it is).
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set (Godot would use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


## The copies of an earlier or this run taken away.
func _clear() -> void:
	if not DirAccess.dir_exists_absolute(INTO):
		return
	for name: String in DirAccess.get_files_at(INTO):
		DirAccess.remove_absolute(INTO.path_join(name))
	DirAccess.remove_absolute(INTO)


func _fail(what: String) -> void:
	fails += 1
	printerr("[read_from_unity] FAIL " + what)
