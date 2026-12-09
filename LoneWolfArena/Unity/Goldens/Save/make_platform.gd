extends SceneTree
## Godot-made golden of the OS calls the Godot game makes (OS.*, Engine.*, DisplayServer.*), as Godot 4.7.2
## answers them in its editor binary running the game on a Linux x86_64 desktop, for the Unity port's Platform
## (data lane, Scripts/App/Platform/Platform.cs, Core's IPlatform; PLAN 2.5): the Unity Editor stands where
## Godot's editor binary stood, so its Platform must answer the same (the phone's answers come from Godot's
## Android Java code, which Platform.cs names call by call; they are checked on the phone, STEP 2e). With the
## game's own off-Android answers that hang on them: guard.gd _signature_state(), DeviceRestore.per_app_ids()
## and phone_id().
## OS.get_unique_id() is this machine's id (/etc/machine-id): never written here. platform.json says only
## whether it equals the first non-empty line of /etc/machine-id with strip_edges() (Godot's linuxbsd rule) and
## how long it is.
##
## Run it with Godot 4.7.2 on the data lane's worktree (imported once), with the lane's own user folder
## (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/data/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Save/make_platform.gd -- <empty output folder> <pin>
## Then compare <output folder>/platform.json with this folder's (cmp) and copy it over when Godot's version or
## a source named in it changed. It writes only platform.json in the output folder. Exit code 0: written; 1: a
## check failed; 2: wrong arguments. Deterministic on one machine: a second run writes the same bytes.

## Every feature tag of Godot 4.7.2's OS.has_feature that names the platform, the build or the processor
## (Platform.HasFeature answers these; the texture-format tags and the rest are not asked by the game).
const TAGS := ["android", "mobile", "pc", "web", "linux", "linuxbsd", "bsd", "windows", "macos", "ios",
	"editor", "editor_hint", "editor_runtime", "template", "template_debug", "template_release", "debug", "release",
	"64", "32", "x86_64", "x86_32", "x86", "arm64", "arm32", "arm", "arm64-v8a", "armeabi-v7a", "armeabi",
	"armv7a", "armv7", "rv64", "riscv", "ppc64", "ppc", "wasm64", "wasm32", "wasm", "loongarch64",
	"threads", "nothreads", "single", "double"]

var fails := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not DirAccess.dir_exists_absolute(args[0]):
		printerr("usage: ... -s make_platform.gd -- <empty output folder> <pin>")
		quit(2)
		return
	await process_frame          # the autoloads are in the tree and ready
	var out_dir: String = args[0]
	var guard: Node = root.get_node("Guard")
	# Loaded now, not named in this script: device_restore.gd names the Game autoload, which a script parsed
	# before the autoloads are in the tree cannot see.
	var restore: GDScript = load("res://scripts/device_restore.gd")

	var machine_id := ""
	var f := FileAccess.open("/etc/machine-id", FileAccess.READ)
	if f != null:
		while machine_id.is_empty() and not f.eof_reached():
			machine_id = f.get_line().strip_edges()
	var unique := OS.get_unique_id()

	var features := {}
	for tag: String in TAGS:
		features[tag] = OS.has_feature(tag)
	var granted := Array(OS.get_granted_permissions())

	var doc := {
		"about": "How Godot 4.7.2 answers the OS calls of the Godot game in its editor binary running the game on "
			+ "a Linux x86_64 desktop (make_platform.gd says how it was made). features[tag] = OS.has_feature(tag); "
			+ "unique_id_is_machine_id: OS.get_unique_id() is the first non-empty line of /etc/machine-id with "
			+ "strip_edges() (the id itself is never written); signature_state = guard.gd _signature_state(), "
			+ "per_app_ids = DeviceRestore.per_app_ids(), phone_id = DeviceRestore.phone_id(), off Android; "
			+ "request_permission = OS.request_permission(\"android.permission.RECORD_AUDIO\") and granted = "
			+ "OS.get_granted_permissions() (net_voice.gd's seams), off Android; keyboard_height = "
			+ "DisplayServer.virtual_keyboard_get_height() and refresh_rate_no_screen = "
			+ "DisplayServer.screen_get_refresh_rate() where the display server has no screen (headless): Godot's "
			+ "answer when it cannot tell.",
		"godot": "%s.%s.%s-%s" % [Engine.get_version_info().major, Engine.get_version_info().minor,
			Engine.get_version_info().patch, Engine.get_version_info().status],
		"pin": args[1],
		"sources": ["autoload/guard.gd", "scripts/device_restore.gd", "scripts/net_voice.gd"],
		"os_name": OS.get_name(),
		"model_name": OS.get_model_name(),
		"architecture": Engine.get_architecture_name(),
		"unique_id_is_machine_id": unique == machine_id and not unique.is_empty(),
		"unique_id_length": unique.length(),
		"features": features,
		"keyboard_height": DisplayServer.virtual_keyboard_get_height(),
		"refresh_rate_no_screen": DisplayServer.screen_get_refresh_rate(),
		"signature_state": guard._signature_state(),
		"cert_input_sha256": guard.CERT_INPUT_SHA256,
		"per_app_ids": restore.per_app_ids(),
		"phone_id": restore.phone_id(),
		"request_permission": OS.request_permission("android.permission.RECORD_AUDIO"),
		"granted": granted,
	}
	_check(doc.os_name == "Linux" and doc.architecture == "x86_64", "a Linux x86_64 desktop")
	_check(bool(doc.unique_id_is_machine_id), "OS.get_unique_id() is /etc/machine-id's id")
	_check(bool(features["editor"]) and not bool(features["template"]), "Godot's editor binary, not an export")

	var file := FileAccess.open(out_dir.path_join("platform.json"), FileAccess.WRITE)
	if file == null:
		printerr("cannot write platform.json in the output folder")
		quit(1)
		return
	file.store_string(JSON.stringify(doc, "\t", true) + "\n")
	file.close()
	print("platform.json written (", fails, " failed checks)")
	quit(1 if fails > 0 else 0)


func _check(ok: bool, what: String) -> void:
	if not ok:
		fails += 1
		printerr("CHECK FAILED: ", what)
