extends SceneTree
## THE IDENTITY REVERSE GOLDEN of the Unity port (PLAN 2.5g; LoneWolfArena/Unity/Goldens/Relay/from_unity): Godot
## reads the key file the Unity code wrote as the game reads its own. from_unity/net_identity_key.txt is, after
## its first line (TEST KEY FOR GOLDENS ONLY: a key made for this golden only, no account ever uses it), the
## net_identity.key a first run of the relay lane's Cloud.Identity saved (CloudIdentityGoldenMaker). This script
## puts those bytes where scripts/cloud.gd keeps its key, lets a new Cloud read them with its own code at the pin
## (prepare_identity: _begin_identity's FileAccess.file_exists and CryptoKey.load, then _use_key) and writes what
## it got into from_unity/read_by_godot.txt; CloudIdentityTests compares it with what the Unity code gives for
## the same file (the same player id, public text and signatures), so the Godot game can take over a phone the
## Unity build has used (PLAN 2.5g).
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Relay/read_from_unity.gd -- <out folder> [--check]
## <out folder> is LoneWolfArena/Unity/Goldens/Relay (an argument, so no machine path is written anywhere). The
## key file goes into the user folder under a role of its own (LW_NET_ROLE=read_from_unity: _key_path() is then
## user://net_identity_read_from_unity.key, never the game's own) and is removed again. --check writes nothing:
## it reads the file again and fails when read_by_godot.txt differs. Exit code: 0 ok; 1 the file is not as it
## should be, Godot did not take it as this phone's key, or (--check) a difference; 2 usage.
## (The game's classes are loaded at run time: this script is compiled before the autoloads exist, so it
## cannot name Cloud.)
##
## read_by_godot.txt: a header ("#" lines), then tab-separated lines of a kind and name=value fields:
##   meta  pin=<the pin>
##   read  name=...  file=<the key file in from_unity>  size=<its bytes after the TEST KEY line>
##         file_sha256=<their SHA-256>  has_identity=true|false  made_new_key=true|false (a key begun: the file
##         did not load)  id=<my_id>  public_text_hex=<public_key_pem() as UTF-8 hex>  text_ok=<key_text_ok of it>
##         sign_anything=<sign_text("anything")>

const PIN := "19eeff1"
const ROLE := "read_from_unity"
const KEY_FILE := "net_identity_key.txt"
const OUT := "read_by_godot.txt"
const TEST_KEY := "TEST KEY FOR GOLDENS ONLY\n"

var _out := ""
var _check := false


func _initialize() -> void:
	var usage := false
	for a in OS.get_cmdline_user_args():
		if a == "--check":
			_check = true
		elif a.begins_with("--") or _out != "":
			usage = true
		else:
			_out = a
	if usage or _out == "" or not DirAccess.dir_exists_absolute(_out.path_join("from_unity")):
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s read_from_unity.gd -- <Goldens/Relay folder> [--check]")
		quit(2)
		return
	quit(_run())


func _run() -> int:
	var from := _out.path_join("from_unity")
	var all := FileAccess.get_file_as_bytes(from.path_join(KEY_FILE))
	var head := TEST_KEY.to_utf8_buffer()
	if all.size() <= head.size() or all.slice(0, head.size()) != head:
		printerr("read_from_unity: from_unity/%s is missing or does not start with the TEST KEY line" % KEY_FILE)
		return 1
	var bytes := all.slice(head.size())
	OS.set_environment("LW_NET_ROLE", ROLE)
	var cloud_gd: GDScript = load("res://scripts/cloud.gd")
	var path: String = cloud_gd._key_path()
	if path != "user://net_identity_%s.key" % ROLE:
		printerr("read_from_unity: the key would go to %s, not this script's own file" % path)
		return 1
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("read_from_unity: cannot write " + path)
		return 1
	f.store_buffer(bytes)
	f.close()
	var c: Node = cloud_gd.new()       # (a Node not in the tree: _ready and _process never run)
	c.prepare_identity()
	var made_new: bool = c._keygen != -1
	if made_new:
		WorkerThreadPool.wait_for_task_completion(c._keygen)     # (nothing saves it: _settle_identity runs in _process)
	var pk: String = c.public_key_pem()
	var fields := PackedStringArray([
		"read",
		"name=the key file a first run of Cloud.Identity saved",
		"file=" + KEY_FILE,
		"size=%d" % bytes.size(),
		"file_sha256=" + _sha256_hex(bytes),
		"has_identity=" + str(c.has_identity()).to_lower(),
		"made_new_key=" + str(made_new).to_lower(),
		"id=" + String(c.my_id),
		"public_text_hex=" + pk.to_utf8_buffer().hex_encode(),
		"text_ok=" + str(cloud_gd.key_text_ok(pk)).to_lower(),
		"sign_anything=" + String(c.sign_text("anything")),
	])
	c.free()
	DirAccess.remove_absolute(ProjectSettings.globalize_path(path))
	if FileAccess.file_exists(path):
		printerr("read_from_unity: could not remove " + path)
		return 1
	var lines := PackedStringArray([
		"# THE IDENTITY REVERSE GOLDEN of the Unity port: what scripts/cloud.gd at the Godot pin %s (Godot %s) read" \
			% [PIN, Engine.get_version_info().string],
		"# of from_unity/%s (after its TEST KEY line), made by read_from_unity.gd (fields: its header)." % KEY_FILE,
		"meta\tpin=" + PIN,
		"\t".join(fields),
	])
	var body := "\n".join(lines) + "\n"
	if not c_ok(fields):
		printerr("read_from_unity: Godot did not take the file as this phone's key:\n" + "\n".join(fields))
		return 1
	var out_path := from.path_join(OUT)
	if _check:
		if FileAccess.get_file_as_string(out_path) != body:
			printerr("read_from_unity: from_unity/%s differs from what Godot reads now (run it without --check and review the diff)" % OUT)
			return 1
		print("read_from_unity: from_unity/%s is what Godot reads" % OUT)
		return 0
	var out := FileAccess.open(out_path, FileAccess.WRITE)
	if out == null:
		printerr("read_from_unity: cannot write " + out_path)
		return 1
	out.store_string(body)
	out.close()
	print("read_from_unity: wrote from_unity/%s" % OUT)
	return 0


## Whether Godot took the file as this phone's key: an identity, no new key begun.
func c_ok(fields: PackedStringArray) -> bool:
	return "has_identity=true" in fields and "made_new_key=false" in fields


func _sha256_hex(b: PackedByteArray) -> String:
	var ctx := HashingContext.new()
	ctx.start(HashingContext.HASH_SHA256)
	if not b.is_empty():
		ctx.update(b)
	return ctx.finish().hex_encode()
