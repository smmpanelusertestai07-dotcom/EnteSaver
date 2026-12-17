extends SceneTree
## The smallui lane's golden of the licence notice for the Unity port (Scripts/App/Licences.cs): Godot 4.7.2
## headless runs the game's own scripts/licences.gd (this worktree's copy, at the pin), takes what Licences.text()
## prints and writes its own lines and headings into licences.json in the folder given after "--":
##   game, character, fonts   the notice's first three lines (the game's own line, the CC0 character, the fonts)
##   font_licence             what follows the fonts' line: assets/fonts/LICENSE.txt as text() prints it
##   ca                       the line on the CA list the game trusts (certs/ca-bundle.crt), between the fonts and
##                            the engine; only when text() prints one (since 1.14.1, a37fd19: the Unity game ships
##                            no CA list, as it trusts the phone's own authorities, so its notice has no such line)
##   engine                   the engine's line (the Unity notice names its own engine there)
##   components               the heading of the engine's third-party components
##   android                  the line on the Android libraries of Godot's export template
##   licence_texts            the heading of the licence texts
## The engine's own texts (Engine.get_license_text, get_copyright_info, get_license_info) are not written: they
## are Godot's, which the Unity game prints only where it ships Godot's code (WolfArena.Core's GodotNotices).
## Run it in a worktree whose Godot project was imported once, with the lane's own user folder (the game's
## autoloads start with the tree and read their files; it refuses to start without XDG_DATA_HOME):
##   XDG_DATA_HOME=<scratch>/smallui/xdg godot --headless --path <worktree>/LoneWolfArena --import   (once)
##   XDG_DATA_HOME=<scratch>/smallui/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/App/make_licences.gd -- <worktree>/LoneWolfArena/Unity/Goldens/App <pin>
## then restore any tracked .import file the run touched (git status). The output folder and the pin are
## arguments, so no machine path is ever written into a golden. Exit code 0 = written. This script names no
## game class: it loads licences.gd once the tree runs. Godot sources (make it again when the pin moves past a
## change to either): scripts/licences.gd, assets/fonts/LICENSE.txt.

const SRC := "res://scripts/licences.gd"

var _started := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so nothing of the
		# game reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_licences: %s; run it with XDG_DATA_HOME=<scratch>/smallui/xdg" % why)
		quit(2)


func _process(_delta: float) -> bool:
	if not _started:
		_started = true
		_run()
	return false


## Why this run's user folder is not one of its own ("" when it is): the game's autoloads read and write their
## files, so it never runs in the machine's shared default folder (Tools/AGENTS.txt, THE MACHINE).
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set, or not an absolute path (Godot would then use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not DirAccess.dir_exists_absolute(args[0]) or args[1].length() < 7:
		printerr("make_licences: usage: godot --headless --path <worktree>/LoneWolfArena -s <this file> -- <output folder> <pin>")
		quit(2)
		return
	var out: String = args[0].trim_suffix("/")
	var pin: String = args[1]
	var lic: Script = load(SRC)
	if lic == null:
		_stop("scripts/licences.gd did not load")
		return
	var consts: Dictionary = lic.get_script_constant_map()
	if not consts.has("FONT_LICENCE") or not FileAccess.file_exists(consts["FONT_LICENCE"]):
		_stop("licences.gd's FONT_LICENCE is not there")
		return
	var text: String = lic.call("text")
	var lines := text.split("\n")
	if lines.size() < 6 or lines[1] != "" or lines[3] != "":
		_stop("text() no longer starts with the game's, the character's and the fonts' lines, a blank line between")
		return
	var font_licence := FileAccess.get_file_as_string(consts["FONT_LICENCE"]).strip_edges()
	var head := "\n".join(lines.slice(0, 5)) + "\n" + font_licence + "\n\n"
	if not text.begins_with(head):
		_stop("text() no longer prints the fonts' licence right after the fonts' line")
		return
	var rest := text.substr(head.length()).split("\n")
	var ca := ""
	if rest.size() > 2 and rest[0].begins_with("CA CERTIFICATES - ") and rest[1] == "":
		ca = rest[0]
		rest = rest.slice(2)
	var engine_licence := Engine.get_license_text().strip_edges()
	var after_engine := 1 + engine_licence.split("\n").size()
	if rest.size() <= after_engine + 1 or "\n".join(rest.slice(1, after_engine)) != engine_licence \
			or rest[after_engine] != "":
		_stop("text() no longer prints the engine's line with its licence after the fonts")
		return
	var info: Dictionary = Engine.get_license_info()
	var first_text := rest.find(String(info.keys()[0]), after_engine)
	if first_text < 4 or rest[first_text - 2] != "" or rest[first_text - 4] != "":
		_stop("text() no longer prints the Android libraries' line and a heading before the licence texts")
		return
	var body := {
		"pin": pin, "made_by": "LoneWolfArena/Unity/Goldens/App/make_licences.gd", "godot": Engine.get_version_info().string,
		"what": "the licence notice's own lines and headings, as scripts/licences.gd prints them (Licences.text())",
		"sources": ["scripts/licences.gd", "assets/fonts/LICENSE.txt"],
		"game": lines[0],
		"character": lines[2],
		"fonts": lines[4],
		"font_licence": font_licence,
		"engine": rest[0],
		"components": rest[after_engine + 1],
		"android": rest[first_text - 3],
		"licence_texts": rest[first_text - 1],
	}
	if ca != "":
		body["ca"] = ca
	var json := JSON.stringify(body, "\t", false) + "\n"
	var f := FileAccess.open(out.path_join("licences.json"), FileAccess.WRITE)
	if f == null:
		_stop("cannot write licences.json")
		return
	f.store_string(json)
	f.close()
	print("make_licences: wrote licences.json (pin %s)" % pin)
	quit(0)


func _stop(why: String) -> void:
	printerr("make_licences: " + why + "; nothing written")
	quit(1)
