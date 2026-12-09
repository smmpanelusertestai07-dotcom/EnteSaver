extends SceneTree
## The golden of Wa1GoldenTests (Tests/Server, the core lane's Wa1): what the Godot game's own
## scripts/server_api.gd at the pin makes of a request before it is signed, written by the real Godot 4.7.2
## from the game's code (PLAN 3.5): the body's text as _send writes it (JSON.stringify of the request's body:
## sorted keys, "" for none), its SHA-256 (String.sha256_text: of its UTF-8 bytes), signed_text (the text the
## RSA signature covers) and next_ts (a request's time). Run it from the worktree's Godot game, with a user
## folder of its own:
##   XDG_DATA_HOME=<scratch>/xdg godot --headless --path <worktree>/LoneWolfArena \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Server/make_wa1.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Server
## It writes wa1.json into the folder given (it names the pin). Nothing here talks to a server. The server
## lane's make_server.gd (signing.json) covers the rest of the signing: base_url, base_path, the headers.

const PIN := "19eeff1"
const GODOT := "4.7.2"
const FILE := "wa1.json"

var fails := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not String(args[0]).is_absolute_path():
		printerr("[make_wa1] usage: godot --headless --path <game> -s make_wa1.gd -- <absolute output folder>")
		quit(2)
		return
	var out := String(args[0]).trim_suffix("/")
	var v := Engine.get_version_info()
	if "%d.%d.%d" % [v.major, v.minor, v.patch] != GODOT:
		_fail("Godot %s, not %s" % [String(v.string), GODOT])
	var api: GDScript = load("res://scripts/server_api.gd")
	if api == null:
		_fail("scripts/server_api.gd did not load")
		quit(1)
		return
	var signed := []
	for r: Array in _requests():
		var body: Variant = r[3]
		# (as _send writes a request's body: none for a GET, else JSON.stringify's text, keys sorted)
		var text: String = "" if body == null else JSON.stringify(body)
		var signed_text: String = api.call("signed_text", r[0], r[1], r[2], text)
		signed.append({"method": r[0], "path": r[1], "ts": r[2], "body": text, "body_sha256": text.sha256_text(),
			"text": signed_text})
	var times := []
	for t: Array in [[1000, 999], [1000, 1000], [5, 1000], [0, 0], [0, -1], [1764950400010, 1764950400010],
			[1764950400011, 1764950400010], [9007199254740990, 9007199254740990]]:
		times.append({"now_ms": t[0], "last": t[1], "ts": api.call("next_ts", t[0], t[1])})
	var data := {"pin": PIN, "godot": GODOT, "source": "scripts/server_api.gd: signed_text, next_ts; _send's body",
		"signed": signed, "next_ts": times}
	var f := FileAccess.open(out + "/" + FILE, FileAccess.WRITE)
	if f == null:
		_fail("cannot write " + out + "/" + FILE)
	else:
		f.store_string(JSON.stringify(data, "\t") + "\n")
		f.close()
	print("[make_wa1] %s/%s: %s" % [out, FILE, "%d requests, %d times" % [signed.size(), times.size()] if fails == 0
		else "%d FAILURES" % fails])
	quit(1 if fails > 0 else 0)


func _fail(what: String) -> void:
	fails += 1
	printerr("[make_wa1] FAIL " + what)


## Requests: method, path (with its query, as sent), time in ms, body (null: none; else what the game sends).
## The letters past ASCII are made with String.chr: the dotless i, an emoji past U+FFFF, the euro sign.
func _requests() -> Array:
	var letters := "Wolf \"Ace\" \\ / " + String.chr(0x131) + " " + String.chr(0x1F600) + " " + String.chr(0x20AC)
	return [
		["GET", "/v1/lobby?since=5", 1700000000123, null],
		["POST", "/v1/x", 1, {"name": "JOS" + String.chr(0xC9), "a": 1}],
		["GET", "/v1/me", 0, null],
		["POST", "/v1/hello", 9007199254740991, {"name": letters, "ver": "1.14.0", "empty": "",
			"pk": "-----BEGIN PUBLIC KEY-----\nAB/CD+==\n-----END PUBLIC KEY-----\n",
			"n": [1, 1.5, 8.0, -2, 0.1, 1e21, true, false, null], "o": {"z": 1, "B": 2, "a": {}, "_": []}}],
		["POST", "/api/v1/buy", 1764950400010, {"pack": "p1", "qty": 3, "tab": "a\tb" + String.chr(1) + "c\r\n"}],
		["POST", "/v1/chat", 1764950400011, ["a", 2, {"k": "v"}]],
		["POST", "/v1/x", 2, {}],
		["POST", "/v1/x?a=1&b=%C3%A9", 3, "text"],
	]
