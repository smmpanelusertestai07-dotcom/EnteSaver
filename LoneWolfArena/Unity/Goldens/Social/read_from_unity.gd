extends SceneTree
## The social lane's REVERSE GOLDEN (PLAN 3.5): what the Godot game's own net_chat.gd reads from each
## chat.json the C# port wrote (Goldens/Social/from_unity/*.chat.json: NetChatFileTests writes them and
## checks they are still what C# writes), so a phone that goes back to the Godot game reads its chats.
## Run with the real Godot 4.7.2, against the worktree's Godot game at the pin, with the lane's own
## user folder (the run writes and deletes user://chat.json, .bak and .tmp there, so it refuses to
## start without XDG_DATA_HOME: _not_own_user_folder):
##   XDG_DATA_HOME=<scratch>/social/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Social/read_from_unity.gd -- <the Goldens/Social folder>
## (check it first with --check-only: a script that does not compile makes Godot run the game.)
## It reads <folder>/from_unity/*.chat.json and writes <folder>/read_from_unity.txt, a case a file:
##   read_from_unity TAB ["<name>"] TAB {store, reads, file_after, bak_after}
## as make_social.gd's chat.load (net_chat.txt): the file put as user://chat.json byte for byte (no
## .bak), net_chat.gd's own _load, its store right after it, then every read in the same profile
## (friends a, b, d; blocked c; FRIENDS CHAT on) and the files after. NetChatFileTests reads the same
## files with the C# port and compares (GodotReadsWhatCSharpWrote).
## The game's scripts are loaded by path once the autoloads exist: a script run with -s is compiled
## before them, so it never names the game's classes itself.

const PIN := "19eeff1"

var out_dir := ""
var G: Node
var NC: GDScript
var _lines: Array = []
var _bad := 0


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so
		# nothing of the game reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("read_from_unity: %s; run it with XDG_DATA_HOME=<scratch>/social/xdg (it writes and deletes user://chat.json)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not DirAccess.dir_exists_absolute(args[0].path_join("from_unity")):
		printerr("read_from_unity: give the Goldens/Social folder (from_unity/ in it) after --")
		quit(2)
		return
	out_dir = args[0]
	create_timer(60.0).timeout.connect(func() -> void:
		printerr("read_from_unity: did not finish (an error above stopped it)")
		quit(3))
	process_frame.connect(_run, CONNECT_ONE_SHOT)


## Why this run's user folder is not one of its own ("" when it is): make_social.gd's guard.
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set (Godot would use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _run() -> void:
	G = root.get_node("Game")
	NC = load("res://scripts/net_chat.gd")
	var dir := out_dir.path_join("from_unity")
	var names := PackedStringArray()
	for f: String in DirAccess.get_files_at(dir):
		if f.ends_with(".chat.json"):
			names.append(f.trim_suffix(".chat.json"))
	names.sort()
	if names.is_empty():
		printerr("read_from_unity: no from_unity/*.chat.json (NetChatFileTests writes them: WA_WRITE_FROM_UNITY=1)")
		quit(1)
		return
	_lines = [
		"# Wolf Arena social goldens: what scripts/net_chat.gd reads from each chat.json the C# port wrote (Goldens/Social/from_unity, the reverse golden) at the Godot pin %s, made by Goldens/Social/read_from_unity.gd (Godot %s)." % [PIN, Engine.get_version_info().string],
		"# A case a line: <fn> TAB <args JSON> TAB <out JSON>; a number without \".\", \"e\" or \"E\" is an int (long), any other a float (double), with every digit.",
		"# Dictionaries keep Godot's order. read_from_unity: args [name]: from_unity/<name>.chat.json put as user://chat.json (no .bak), then loaded; out {store, reads, file_after, bak_after} (null: no such file), as net_chat.txt's chat.load. The profile's friends: a, b, d; blocked: c; FRIENDS CHAT on."]
	var a := "friend-a".sha256_text().left(32)
	var b := "friend-b".sha256_text().left(32)
	var c := "friend-c".sha256_text().left(32)
	var d := "friend-d".sha256_text().left(32)
	for name: String in names:
		_user_clear()
		_fresh_game()
		G.profile.friends = {a: {"name": "A"}, b: {"name": "B"}, d: {"name": "D"}}
		G.profile.blocked = [{"id": c, "name": "C", "t": 1}]
		var raw := FileAccess.get_file_as_bytes(dir.path_join(name + ".chat.json"))
		if raw.is_empty():
			printerr("read_from_unity: cannot read from_unity/%s.chat.json" % name)
			_bad += 1
			continue
		var file := FileAccess.open("user://chat.json", FileAccess.WRITE)
		file.store_buffer(raw)
		file.close()
		NC.set("_store", {})
		NC.set("_loaded", false)
		NC._load()
		var store: Dictionary = (NC.get("_store") as Dictionary).duplicate(true)
		var reads := {}
		for id: String in [a, b, c, d]:
			reads[id] = {"messages": NC.messages(id), "unread": NC.unread(id), "last_received": NC.last_received(id),
				"last_sent": NC.last_sent(id), "cached_key": NC.cached_key(id)}
		reads["unread_key"] = NC.unread_key()
		reads["unread_total"] = NC.unread_total()
		var out := {"store": store, "reads": reads, "file_after": _user_text("user://chat.json"), "bak_after": _user_text("user://chat.json.bak")}
		_lines.append("%s\t%s\t%s" % ["read_from_unity", JSON.stringify([name], "", false, true), JSON.stringify(out, "", false, true)])
	_user_clear()
	_fresh_game()
	NC.reset_for_test()
	if _bad > 0:
		printerr("read_from_unity: %d files not read, nothing written" % _bad)
		quit(1)
		return
	var path := out_dir.path_join("read_from_unity.txt")
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("read_from_unity: cannot write read_from_unity.txt")
		quit(1)
		return
	f.store_string("\n".join(PackedStringArray(_lines)) + "\n")
	f.close()
	print("read_from_unity: %d chat.json files read (pin %s)" % [names.size(), PIN])
	quit(0)


func _fresh_game() -> void:
	var consts := (G.get_script() as GDScript).get_script_constant_map()
	G.settings = (consts["DEFAULT_SETTINGS"] as Dictionary).duplicate(true)
	G.profile = (consts["DEFAULT_PROFILE"] as Dictionary).duplicate(true)


func _user_clear() -> void:
	for p: String in ["user://chat.json", "user://chat.json.bak", "user://chat.json.tmp"]:
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(ProjectSettings.globalize_path(p))


## A user:// file's text as it is on disk, or null when there is none (a leading byte order mark,
## which Godot's UTF-8 decoding drops, put back: make_social.gd's _user_text).
func _user_text(p: String) -> Variant:
	if not FileAccess.file_exists(p):
		return null
	var raw := FileAccess.get_file_as_bytes(p)
	var bom := raw.size() >= 3 and raw[0] == 0xEF and raw[1] == 0xBB and raw[2] == 0xBF
	return ("﻿" if bom else "") + raw.get_string_from_utf8()
