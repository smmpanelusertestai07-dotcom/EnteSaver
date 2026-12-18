extends SceneTree
## THE UPDATE OVER THE GODOT GAME (the sp-release lane, the switch-over plan of 17 Dec): a phone's user:// as the
## Godot game 1.14.1 itself writes it while a test player plays, for the Unity release that updates the game in
## place to open (Tests/Net.Protocol/GodotPhoneTests.cs and Tests/Server/GodotPhoneTests.cs). In phone/: the
## settings and the profile, each saved twice (game.gd write_json keeps the first save as the .bak beside it), the
## profile signed by Guard as on a phone, a new identity key (cloud.gd's own key and key file: a test key made here,
## never sent to any server), the account's recovery code, a coin order not finished and the welcome bonus shown
## (server_api.gd's files: the coins themselves are on the server, held by that key). In phone.json: what the
## Godot game reads back from those files with its own readers, and the SHA-256 of each file and of the sources.
## (The key file is kept as phone/net_identity.key.txt, its first line TEST KEY FOR GOLDENS ONLY, as every golden key
## file of the repository starts: the repository never holds a file named as a key file, and its scans let a private
## key through only after that line. The tests drop the line when they put the file into user://; phone.json's
## SHA-256 of net_identity.key is the file's as the game wrote it, without the line.)
## Everything goes through the game's own code (autoload/game.gd, autoload/guard.gd, scripts/cloud.gd,
## scripts/server_api.gd) with Guard's key set for a fixed test device, as Goldens/Save/make_save.gd does:
##   Guard._hmac_key = ("lw-arena|%s|%s" % [TEST_ID, TEST_SECRET]).sha256_buffer()
## No real player's data, device id or secret is in any of it, and nothing goes online (no Cloud joins the tree,
## no lobby opens). Run it with Godot 4.7.2 on the game at 1.14.1, without a network and with a new user folder
## of its own (<scratch> is the lane's scratch folder: never write a machine path into a file here):
##   XDG_DATA_HOME=<scratch>/xdg godot --headless --path <worktree>/LoneWolfArena --import     (once)
##   XDG_DATA_HOME=<scratch>/xdg-phone unshare -n godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Update/make_godot_phone.gd -- <empty output folder>
## then copy the output folder's phone/ and phone.json over this folder's (and git checkout -- every tracked
## .import file the run touched). Exit code 0: written, every self-check passed; 1: a self-check failed (each one
## printed as "[phone] FAIL"); 2: wrong arguments, or a user folder that is not the run's own or holds the game's
## files already (then it touched no file). Each run makes a new key, so its id differs from the last run's.

const TEST_ID := "test-device-0001"
const TEST_SECRET := "dev"          # guard.gd's secret when a build has none of 32+ characters
## The profile's first save ("created", unix s), and the welcome bonus row the lobby showed (its "at", unix ms).
const CREATED_UNIX := 1780000000
const BONUS_AT_MS := 1780000300000
## A recovery code as the server writes them (server_api.gd clean_code: 12 of CODE_LETTERS); made up here.
const RECOVERY_CODE := "WXYZ-ABCD-EFGH"
## The coin order the player left before it was paid (server_api.gd keep_order's fields).
const ORDER := {"oid": "test-order-0001", "coins": 50, "inr": "50.00", "pack": "p50"}
## The game's files this run leaves at the top of user://: any other file there fails the run.
const FILES := ["settings.json", "settings.json.bak", "profile.json", "profile.json.bak", "net_identity.key",
	"server_recovery.json", "server_last_order.json", "server_bonus.json"]
## The files a first start never writes: user:// must hold none of them before the run.
const NOT_AT_START := ["profile.json", "net_identity.key", "server_recovery.json", "server_last_order.json",
	"server_bonus.json"]
const SOURCES := ["autoload/game.gd", "autoload/guard.gd", "scripts/cloud.gd", "scripts/server_api.gd"]
## The first line of the key file as phone/ keeps it (Goldens/Crypto/make_crypto.gd's KEY_HEAD): not part of the key.
const KEY_HEAD := "TEST KEY FOR GOLDENS ONLY\n"

var fails := 0


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not args[0].is_absolute_path() or not DirAccess.dir_exists_absolute(args[0]) \
			or not DirAccess.get_files_at(args[0]).is_empty() or not DirAccess.get_directories_at(args[0]).is_empty():
		printerr("[phone] usage: godot --headless --path <game> -s make_godot_phone.gd -- <empty absolute output folder>")
		quit(2)
		return
	var problem := _user_folder_problem()
	for name: String in NOT_AT_START:
		if problem == "" and FileAccess.file_exists("user://" + name):
			problem = "user:// holds %s already: run with a new XDG_DATA_HOME" % name
	if problem == "" and OS.get_environment("LW_NET_ROLE") != "":
		problem = "LW_NET_ROLE is set: the key file would be a test role's (cloud.gd _key_path)"
	if problem != "":
		printerr("[phone] " + problem + "; nothing was touched")
		quit(2)
		return
	var out: String = args[0]
	var game: Node = root.get_node("Game")
	var guard: Node = root.get_node("Guard")
	var server: Node = root.get_node("Server")
	var GameCode: Script = load("res://autoload/game.gd")
	var ServerCode: Script = load("res://scripts/server_api.gd")
	var CloudCode: Script = load("res://scripts/cloud.gd")
	_check(ProjectSettings.get_setting("application/config/version") == "1.14.1", "the game is 1.14.1")
	_check(String(game.autotest) == "", "no --autotest (game.gd writes no file in an autotest)")
	guard._hmac_key = ("lw-arena|%s|%s" % [TEST_ID, TEST_SECRET]).sha256_buffer()

	# The settings: the player's first changes, then more (the first save stays as settings.json.bak).
	game.settings["sens_general"] = 80
	game.settings["fps"] = 30
	game.settings["vol_music"] = 20
	game.save_settings()
	game.settings["graphics_auto"] = false
	game.settings["graphics"] = 2
	game.settings["dynamic_joystick"] = false
	game.settings["left_fire"] = 2
	game.settings["vibrate_damage"] = true
	game.save_settings()

	# The profile: the name chosen, then a few matches later (the first save stays as profile.json.bak).
	game.profile["name"] = "TESTER"
	game.profile["name_set"] = true
	game.profile["guest_ok"] = true
	game.profile["created"] = CREATED_UNIX
	game.save_profile()
	var rival := "rival-player".sha256_text().left(32)
	var ally := "ally-player".sha256_text().left(32)
	var counts := {"matches": 7, "wins": 3, "kills": 21, "xp": 1250, "deaths": 4, "headshots": 5, "damage": 2400,
		"shots": 310, "hits": 120, "rounds_won": 9, "rounds_lost": 6, "time_played": 1800}
	for key: String in counts:
		game.profile[key] = counts[key]
	game.profile["modes"]["lonewolf"] = {"matches": 5, "wins": 2, "kills": 15}
	game.profile["modes"]["training"] = {"matches": 2, "wins": 1, "kills": 6}
	game.profile["signature"] = "SEE YOU"
	game.profile["friends"] = {ally: {"name": "ALLY"}}
	game.profile["recent"] = [{"id": rival, "name": "RIVAL", "t": CREATED_UNIX + 600}]
	game.profile["history"] = [{"result": "won", "mode": "lonewolf", "enemy": "RIVAL", "id": rival, "score": 3,
		"enemy_score": 1, "kills": 5, "damage": 500, "headshots": 2, "t": CREATED_UNIX + 600}]
	game.save_profile()

	# The identity, as cloud.gd's first run makes and keeps it (_make_key, _use_key, _settle_identity's save),
	# on a Cloud that never joins the tree: no restore look-up, no relay.
	var cloud: Node = CloudCode.new()
	cloud._make_key()
	var key: CryptoKey = cloud._keygen_out[0]
	cloud._use_key(key)
	_check(key.save(CloudCode._key_path()) == OK, "the key file is saved as _settle_identity saves it")
	_check(CloudCode._key_path() == "user://net_identity.key", "the key file is a phone's")
	var my_id: String = cloud.my_id
	var public_key: String = cloud._pk_pem

	# The account's files: the recovery code kept until I SAVED IT, a coin order not finished, the bonus shown.
	_check(ServerCode.clean_code(RECOVERY_CODE) == RECOVERY_CODE, "the recovery code is one the server writes")
	_check(ServerCode.keep_recovery(RECOVERY_CODE, my_id), "keep_recovery wrote the code")
	server.keep_order(ORDER)
	_check(GameCode.write_json(server.bonus_path, {"id": my_id, "at": BONUS_AT_MS}), "the bonus shown, as bonus_shown writes it")
	var orders_now: int = CloudCode.unix_ms()

	# What the game reads back from those files, with its own readers (as its next start reads them).
	game.settings = GameCode.DEFAULT_SETTINGS.duplicate(true)
	game._apply_saved_settings(GameCode.read_json(GameCode.SETTINGS_PATH))
	var raw_profile: Dictionary = GameCode.read_json(GameCode.PROFILE_PATH)
	var verified: bool = guard.verify_dict(raw_profile).ok
	game.profile = GameCode.DEFAULT_PROFILE.duplicate(true)
	game._load_profile()
	var again: Node = CloudCode.new()
	var saved := CryptoKey.new()
	_check(saved.load(CloudCode._key_path()) == OK, "the key file loads (cloud.gd _begin_identity)")
	again._use_key(saved)
	var orders: Array = server.kept_orders(orders_now)
	_check(verified, "the profile's signature verifies on the same device")
	_check(String(game.profile.name) == "TESTER" and int(game.profile.xp) == 1250, "the profile reads back")
	_check(int(game.settings.graphics) == 2 and int(game.settings.sens_general) == 80, "the settings read back")
	_check(again.my_id == my_id and my_id.length() == 32, "the key file gives the same player id")
	_check(ServerCode.kept_recovery(my_id) == RECOVERY_CODE, "the recovery code reads back for the account")
	_check(orders.size() == 1 and String(orders[0].oid) == String(ORDER.oid), "the order reads back")
	_check(ServerCode.bonus_seen(my_id, BONUS_AT_MS), "the bonus reads back as shown")
	cloud.free()
	again.free()

	# The files, byte for byte, and every file the game left at the top of user://.
	var listed := {}
	for name: String in DirAccess.get_files_at("user://"):
		listed[name] = true
		_check(name in FILES, "user:// holds only the game's files listed here (%s is not)" % name)
	DirAccess.make_dir_absolute(out.path_join("phone"))
	var sums := {}
	for name: String in FILES:
		_check(listed.has(name), "the game wrote " + name)
		var bytes := FileAccess.get_file_as_bytes("user://" + name)
		var f := FileAccess.open(out.path_join("phone").path_join(_stored_name(name)), FileAccess.WRITE)
		if name.ends_with(".key"):
			f.store_buffer(KEY_HEAD.to_utf8_buffer())
		f.store_buffer(bytes)
		f.close()
		sums[name] = _sha256(bytes)
	var sources := {}
	for path: String in SOURCES:
		sources[path] = _sha256(FileAccess.get_file_as_bytes("res://" + path))
	var expected := {
		"about": "phone/ is user:// as the Godot game 1.14.1 wrote it for a test player (make_godot_phone.gd); "
			+ "(net_identity.key as net_identity.key.txt, after a first line TEST KEY FOR GOLDENS ONLY); this file is what the game read back from it with its own readers: the settings and the profile as "
			+ "game.gd holds them after loading (profile_verified: its signature verified with the test device's "
			+ "key), the identity's player id and public key (cloud.gd _use_key), the recovery code, the orders "
			+ "kept_orders gives at orders_now_ms and the bonus bonus_seen finds; files: each file's SHA-256; "
			+ "sources: the SHA-256 of the game's code that wrote and read them.",
		"godot": String(Engine.get_version_info().string),
		"game_version": String(ProjectSettings.get_setting("application/config/version")),
		"test_unique_id": TEST_ID, "test_secret": TEST_SECRET,
		"settings": game.settings, "profile": game.profile, "profile_verified": verified,
		"identity": {"my_id": my_id, "public_key": public_key},
		"recovery_code": RECOVERY_CODE, "orders": orders, "orders_now_ms": orders_now,
		"bonus": {"id": my_id, "at": BONUS_AT_MS},
		"files": sums, "sources": sources,
	}
	var text := JSON.stringify(expected, "\t", true) + "\n"
	var j := FileAccess.open(out.path_join("phone.json"), FileAccess.WRITE)
	j.store_string(text)
	j.close()
	if fails > 0:
		printerr("[phone] %d self-check(s) FAILED" % fails)
	print("[phone] %d files and phone.json written, %d self-check failures; player id %s" % [FILES.size(), fails, my_id])
	quit(1 if fails > 0 else 0)


## "" when user:// is this run's own folder, else why it is not (make_save.gd's rule): XDG_DATA_HOME must be an
## absolute folder that is not the XDG default every Godot run without it uses (~/.local/share), and user:// must
## lie inside it.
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


## The name a file of user:// is kept under in phone/: its own, but a key file's is <name>.txt (the repository never
## holds a file named as the game's key file: LoneWolfArena/.gitignore's net_identity*.key), after the KEY_HEAD line.
func _stored_name(name: String) -> String:
	return name + ".txt" if name.ends_with(".key") else name


func _check(cond: bool, what: String) -> void:
	if not cond:
		fails += 1
		printerr("[phone] FAIL " + what)


func _sha256(bytes: PackedByteArray) -> String:
	var ctx := HashingContext.new()
	ctx.start(HashingContext.HASH_SHA256)
	ctx.update(bytes)
	return ctx.finish().hex_encode()
