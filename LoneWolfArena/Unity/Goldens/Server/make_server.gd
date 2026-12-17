extends SceneTree
## Goldens of the server lane (WolfArena.Server): what scripts/server_api.gd at the pin makes, written by the
## real Godot 4.7.2 from the game's own code (PLAN 3.5). The C# port must give the same texts, bytes and
## signatures. Run it from the worktree's Godot game, with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/server/xdg godot --headless --path <worktree>/LoneWolfArena \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Server/make_server.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Server
## It deletes and writes user://server_recovery.json, server_bonus.json and server_last_order.json (with their
## .bak and .tmp), so it refuses to start (exit 2) without that user folder of its own: _not_own_user_folder.
## The game's scripts are loaded at run time: a -s script is compiled before the autoloads exist (it cannot
## name Game), the game's own scripts after them. Nothing here talks to a server: no request is sent.
## It writes, into the folder given (each file names the pin):
##   test_key.txt   the goldens' RSA-2048 key: "TEST KEY FOR GOLDENS ONLY", then the private key's text as
##                  CryptoKey.save_to_string gives it. Made once by Godot, then read again (one key, the same
##                  signatures: PKCS#1 v1.5 is deterministic). No account ever uses it.
##   signing.json   base_url / base_path, signed_text, signed_headers (X-WA-Id, X-WA-Ts, X-WA-Sig and a
##                  POST's Content-Type) for fixed methods, paths, bodies and times; hello_body.
##   texts.json     err_text, buy_err_text and withdraw_err for every error word the server answers with;
##                  closed_why, refused_why, err_why and full_text in each settings state; coins_text,
##                  wallet_text, inr_text, pack_text, wd_state_text, left_text, ist_text.
##   clean.json     default_cfg, clean_cfg, clean_int, clean_amounts, clean_packs, clean_text, clean_url on
##                  odd inputs.
##   consts.json    every const of server_api.gd (JSON.stringify's text of each: 8.0 is a float, 8 an int).
##   files.json and files/   user://server_recovery.json, server_bonus.json and server_last_order.json as the
##                  game's own functions write them (twice each: the .bak the second write leaves too). An
##                  order's "at" is the clock at keep_order: files.json keeps both times (the only output
##                  that differs from one run to the next).
## An input is JSON text, as the server's answers reach these functions (JSON.parse: every number a float);
## "ints": true turns its whole numbers into ints (as the game's own literals are). An output that is not a
## String is JSON.stringify's text of it (sorted keys; its number types exact).

const PIN := "2e3ed58"
const GODOT := "4.7.2"
const KEY_FILE := "test_key.txt"
const KEY_MARK := "TEST KEY FOR GOLDENS ONLY"
const RECOVERY := "user://server_recovery.json"
const BONUS := "user://server_bonus.json"
const ORDERS := "user://server_last_order.json"
## Every error word the server answers with (server/src: HttpError, fail), the game's own "net" (no
## answer), none, a word nobody sends, and a known one in capitals.
const WORDS := ["", "net", "accounts", "amount", "bad", "big", "blocked", "busy", "buy", "cap", "closed", "code",
	"coins", "deposit", "full", "hello", "host", "invited", "maintenance", "method", "none", "off", "op", "pay",
	"player", "rate", "route", "self", "server", "server_full", "sig", "slow", "soon", "state", "to", "ts",
	"unpaid", "win", "weird", "COINS"]
## The parts a page asks about (closed_why, refused_why, err_why), and one this build does not know.
const WHATS := ["", "paid", "buy", "withdraw", "gift", "chat"]
## The words refused_why and err_why are asked with in each settings state (only "maintenance" and
## "off" depend on the state; the rest are err_text's, which WORDS covers).
const WHY_WORDS := ["", "net", "maintenance", "off", "coins", "closed", "weird"]

var out := ""
var fails := 0
var Api: GDScript           # scripts/server_api.gd
var CloudCode: GDScript     # scripts/cloud.gd
var game: Node              # the Game autoload (hello_body reads its profile's name)
var cloud: Node             # a Cloud that signs with the test key


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so nothing of
		# the game reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("[make_server] %s; run it with XDG_DATA_HOME=<scratch>/server/xdg (it deletes and writes user://server_recovery.json, server_bonus.json and server_last_order.json)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not String(args[0]).is_absolute_path():
		printerr("[make_server] usage: godot --headless --path <game> -s make_server.gd -- <absolute output folder>")
		quit(2)
		return
	out = String(args[0]).trim_suffix("/")
	var v := Engine.get_version_info()
	if "%d.%d.%d" % [v.major, v.minor, v.patch] != GODOT:
		_fail("Godot %s, not %s" % [String(v.string), GODOT])
	OS.unset_environment("LW_SERVER_URL")      # (base_url(): the game's own BASE_URL unless a case sets one)
	Api = load("res://scripts/server_api.gd")
	CloudCode = load("res://scripts/cloud.gd")
	game = root.get_node_or_null("Game")
	if Api == null or CloudCode == null or game == null:
		_fail("the game's scripts or its Game autoload did not load")
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out + "/files")
	cloud = CloudCode.new()
	cloud.call("_use_key", _key())
	_write("signing.json", _signing())
	_write("texts.json", _texts())
	_write("clean.json", _clean())
	_write("consts.json", _consts())
	_write("files.json", _files())
	cloud.free()
	print("[make_server] %s: %s" % [out, "done" if fails == 0 else "%d FAILURES" % fails])
	quit(1 if fails > 0 else 0)


## Why this run's user folder is not one of its own ("" when it is). The run deletes and writes the server_*
## files of user:// (_files), so it never runs in the machine's shared default folder
## (~/.local/share/godot/app_userdata/Wolf Arena), whose saves belong to every Godot run on the machine
## (Tools/AGENTS.txt, THE MACHINE): a recovery code there may be the only record of an account's coins.
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set (Godot would use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _fail(what: String) -> void:
	fails += 1
	printerr("[make_server] FAIL " + what)


func _write(file: String, data: Dictionary) -> void:
	data["pin"] = PIN
	data["source"] = "scripts/server_api.gd"
	var f := FileAccess.open(out + "/" + file, FileAccess.WRITE)
	if f == null:
		_fail("cannot write " + file)
		return
	f.store_string(JSON.stringify(data, "\t") + "\n")
	f.close()


## A case's input: its JSON text parsed as the game parses an answer; `ints` turns whole numbers into ints.
func _val(text: String, ints: bool) -> Variant:
	var json := JSON.new()
	if json.parse(text) != OK:
		_fail("a case is not JSON: " + text)
		return null
	return _ints(json.data) if ints else json.data


func _ints(v: Variant) -> Variant:
	if v is float and is_finite(v) and float(v) == floorf(float(v)) and absf(float(v)) < 9.0e15:
		return int(v)
	if v is Array:
		var a: Array = []
		for x: Variant in v:
			a.append(_ints(x))
		return a
	if v is Dictionary:
		var d := {}
		for k: Variant in v:
			d[k] = _ints((v as Dictionary)[k])
		return d
	return v


func _set_env(url: String) -> void:
	if url == "":
		OS.unset_environment("LW_SERVER_URL")
	else:
		OS.set_environment("LW_SERVER_URL", url)


## The goldens' key: test_key.txt when it is there (the same key, the same signatures), else a new one
## made by Godot and kept there.
func _key() -> CryptoKey:
	var path := out + "/" + KEY_FILE
	var key := CryptoKey.new()
	if FileAccess.file_exists(path):
		var text := FileAccess.get_file_as_string(path)
		var pem := text.substr(KEY_MARK.length() + 1)
		if not text.begins_with(KEY_MARK + "\n") or key.load_from_string(pem, false) != OK or key.save_to_string(false) != pem:
			_fail(KEY_FILE + " is not a test key as this script writes it")
		return key
	key = Crypto.new().generate_rsa(2048)
	var f := FileAccess.open(path, FileAccess.WRITE)
	f.store_string(KEY_MARK + "\n" + key.save_to_string(false))
	f.close()
	return key


# ---------------------------------------------------------------- signing.json

func _signing() -> Dictionary:
	var pk := String(cloud.call("public_key_pem"))
	var id := String(cloud.get("my_id"))
	if not bool(CloudCode.call("key_text_ok", pk)) or id.length() != 32:
		_fail("the test key's public text or id")
	var base: Array = []
	for url: String in ["", "https://x.test/api/", "https://x.test", "http://127.0.0.1:8787/", "https://x.test/a/b//",
			"x.test/api", "https://x.test/api://y/z"]:
		_set_env(url)
		base.append({"env": url, "base_url": String(Api.call("base_url")), "base_path": String(Api.call("base_path"))})
	_set_env("")
	var profile: Dictionary = game.get("profile")
	var name_was: Variant = profile.get("name", "")
	profile["name"] = "WOLF"
	var hello_text := JSON.stringify(Api.call("hello_body", cloud))
	# [method, path from /v1 on, X-WA-Ts, the body as request() sends it (JSON.stringify of its Dictionary,
	# "" for a GET), LW_SERVER_URL]
	var cases := [
		["GET", "/v1/lobby?since=5", 1700000000123, "", ""],
		["GET", "/v1/me", 1764950400000, "", ""],
		["POST", "/v1/hello", 1764950400001, hello_text, ""],
		["POST", "/v1/t/abc/join", 1764950400002, JSON.stringify({"b": 1, "a": "é"}), ""],
		["POST", "/v1/recover", 1764950400003, JSON.stringify({"code": "ABCD-EFGH-JKLM"}), ""],
		["POST", "/v1/buy", 1764950400004, JSON.stringify({"pack": "p10"}), ""],
		["GET", "/v1/buy/WA0123456789ABCDEF01234567", 1764950400005, "", ""],
		["POST", "/v1/withdraw", 1764950400006, JSON.stringify({"upi": "name@okbank", "amount": 100}), ""],
		["POST", "/v1/restore/forget", 1764950400007, JSON.stringify({}), ""],
		["POST", "/v1/t/create", 1764950400008, JSON.stringify({"name": "狼 🐺 ROOM", "public": true, "fee": 10, "share": 0.5}), ""],
		["GET", "/v1/t/open?code=AB12CD&host=0123abcd", 1764950400009, "", ""],
		["GET", "/v1/lobby?since=0", 1, "", ""],
		["GET", "/v1/lobby?since=1764950400000", 9007199254740991, "", ""],
		["GET", "/v1/me", 1764950400010, "", "https://x.test/api/"],
		["POST", "/v1/hello", 1764950400011, hello_text, "https://x.test/api/"],
	]
	var signed: Array = []
	for c: Array in cases:
		_set_env(String(c[4]))
		var method := String(c[0])
		var path := String(c[1])
		var ts := int(c[2])
		var body := String(c[3])
		var full_path := String(Api.call("base_path")) + path
		var text := String(Api.call("signed_text", method, full_path, ts, body))
		var headers := Array(Api.call("signed_headers", cloud, method, path, body, ts) as PackedStringArray)
		var sig := ""
		for h: String in headers:
			if h.begins_with("X-WA-Sig: "):
				sig = h.substr(10)
		if not bool(CloudCode.call("verify_signed", pk, text, sig)) or bool(CloudCode.call("verify_signed", pk, text + " ", sig)):
			_fail("the signature of %s %s does not verify over exactly its text" % [method, path])
		signed.append({"env": c[4], "base_url": String(Api.call("base_url")), "method": method, "path": path, "signed_path": full_path,
			"ts": ts, "body": body, "body_sha256": body.sha256_text(), "signed_text": text, "headers": headers, "sig": sig})
	_set_env("")
	var hello: Array = []
	for who: String in ["WOLF", "ROOKIE", "", "   ", "  José  ", "Müller ß", "A NAME LONGER THAN SIXTEEN", "狼🐺", "ab\tc",
			"x<y>z", "0123456789ABCDEFG"]:
		profile["name"] = who
		var b: Dictionary = Api.call("hello_body", cloud)
		hello.append({"profile_name": who, "cloud": true, "body": b, "text": JSON.stringify(b)})
	profile["name"] = "WOLF"
	var nobody: Dictionary = Api.call("hello_body", null)
	hello.append({"profile_name": "WOLF", "cloud": false, "body": nobody, "text": JSON.stringify(nobody)})
	profile["name"] = name_was
	return {"key": {"file": KEY_FILE, "public_pem": pk, "id": id}, "base": base, "signed": signed, "hello_body": hello,
		"version_name": String(ProjectSettings.get_setting("application/config/version", ""))}


# ---------------------------------------------------------------- texts.json

func _texts() -> Dictionary:
	var err: Array = []
	var buy: Array = []
	var wd: Array = []
	for w: String in WORDS:
		err.append([w, String(Api.call("err_text", w))])
		buy.append([w, String(Api.call("buy_err_text", w))])
		wd.append({"err": w, "json": "{}", "ints": false, "text": String(Api.call("withdraw_err", w, {}))})
	for c: Array in [['{"need": 10}', false], ['{"need": 10}', true], ['{"need": 10, "bought": 4}', false],
			['{"need": 10, "bought": 10}', false], ['{"need": 10, "bought": 12}', false], ['{"need": 0, "bought": 0}', false],
			['{"need": -5}', false], ['{"bought": 4}', false], ['{"need": "10"}', false], ['{"need": 10.7, "bought": 3.2}', false],
			['{"need": 1000000, "bought": 999999}', true]]:
		wd.append({"err": "buy", "json": c[0], "ints": c[1], "text": String(Api.call("withdraw_err", "buy", _val(c[0], c[1])))})
	wd.append({"err": "coins", "json": '{"need": 10, "bought": 4}', "ints": false,
		"text": String(Api.call("withdraw_err", "coins", _val('{"need": 10, "bought": 4}', false)))})
	# [state, GET /v1/status's raw cfg, _closed_now calls (a 503 "maintenance" or 403 "off" answer: maint, msg, what)]
	var states := [
		["default", "null", []],
		["maintenance", '{"maintenance": "BACK AT 6 PM"}', []],
		["maintenance_503", "null", [[true, "", ""]]],
		["maintenance_503_text", "null", [[true, "WORK ON THE SERVER TILL 9 PM", ""]]],
		["buy_off", '{"features": {"buy": false}}', []],
		["paid_off", '{"features": {"paid": false}}', []],
		["withdraw_off", '{"features": {"withdraw": false}}', []],
		["gift_off", '{"features": {"gift": false}}', []],
		["off_403_paid", "null", [[false, "", "paid"]]],
		["off_403_unknown", "null", [[false, "", "chat"]]],
		["coin_under_a_diamond", '{"packs": [{"id": "p20", "coins": 20, "inr": 10}]}', []],
		["maintenance_and_buy_off", '{"maintenance": "X", "features": {"buy": false}}', []],
		["accounts_250", '{"max_accounts": 250}', []],
	]
	var why: Array = []
	for s: Array in states:
		var api: Node = Api.new()
		api.call("set_cfg", Api.call("clean_cfg", _val(String(s[1]), false)))
		for c: Array in s[2]:
			api.call("_closed_now", c[0], c[1], c[2])
		var closed: Array = []
		var refused: Array = []
		var said: Array = []
		for what: String in WHATS:
			closed.append([what, String(api.call("closed_why", what))])
			for w: String in WHY_WORDS:
				refused.append([w, what, String(api.call("refused_why", w, what))])
				said.append([w, what, String(api.call("err_why", w, what))])
		why.append({"state": s[0], "cfg": s[1], "closed_now": s[2], "cfg_after": JSON.stringify(api.get("cfg")),
			"withdraw_priced": api.call("withdraw_priced"), "full_text": String(api.call("full_text")),
			"closed_why": closed, "refused_why": refused, "err_why": said})
		api.free()
	var coins: Array = []
	for n: int in [-7, -1, 0, 1, 42, 1000000]:
		coins.append([n, String(Api.call("coins_text", n))])
	var wallet: Array = []
	var holder: Node = Api.new()
	for known: bool in [false, true]:
		if known:
			holder.set("coins", 50)          # (as an answer with both wallets leaves it: wallets_known)
			holder.set("_win_known", true)
		for n: int in [-1, 0, 25]:
			wallet.append([known, n, String(holder.call("wallet_text", n))])
	holder.free()
	var inr: Array = []
	for c: Array in [["10", true], ["10", false], ["10.5", false], ["10.555", false], ["10.005", false], ["10.004", false],
			["0", true], ["0", false], ["-3", true], ["-3.25", false], ["99999.99", false], ["0.005", false], ["1e3", false],
			['"10"', false], ['"10.50"', false], ['"10.555"', false], ['"abc"', false], ['""', false], ['"1e3"', false],
			["null", false], ["true", false], ["[]", false]]:
		inr.append({"json": c[0], "ints": c[1], "text": String(Api.call("inr_text", _val(c[0], c[1])))})
	var pack: Array = []
	for c: Array in [['{"coins": 100, "inr": 100}', true], ['{"coins": 100, "inr": 100}', false], ['{"coins": 50, "inr": 10.5}', false],
			['{}', false], ['{"coins": "7", "inr": "12.50"}', false], ['{"coins": 12.9, "inr": 12.9}', false],
			['{"inr": null}', false], ['{"coins": -5, "inr": -5}', true], ['{"id": "p10", "coins": 10, "inr": 10}', false]]:
		pack.append({"json": c[0], "ints": c[1], "text": String(Api.call("pack_text", _val(c[0], c[1])))})
	var wd_state: Array = []
	for st: String in ["requested", "paid", "rejected", "", "PAID", "cancelled"]:
		wd_state.append([st, String(Api.call("wd_state_text", st))])
	var left: Array = []
	for ms: int in [-1, 0, 999, 1000, 59999, 60000, 754000, 1199999, 1200000, 3600000, 86399999]:
		left.append([ms, String(Api.call("left_text", ms))])
	var ist: Array = []
	for ms: int in [0, -5, 1, 1000, 1764950400000, 1764950399999, 1764932400000, 1709145000000, 1709231399000,
			4102444800000, 253402300799000]:
		ist.append([ms, String(Api.call("ist_text", ms))])
	return {"err_text": err, "buy_err_text": buy, "withdraw_err": wd, "why": why, "coins_text": coins, "wallet_text": wallet,
		"inr_text": inr, "pack_text": pack, "wd_state_text": wd_state, "left_text": left, "ist_text": ist}


# ---------------------------------------------------------------- clean.json

func _clean() -> Dictionary:
	var ints_out: Array = []
	for r: Array in [[0, 100, 7], [1, 720, 24]]:
		for c: Array in [["5", true], ["5", false], ["5.5", false], ["-1", true], ["0", true], ["0", false], ["1", false],
				["100", false], ["101", false], ["720", false], ["721", false], ["1e2", false], ["-0.0", false],
				["99.9999999", false], ["0.1", false], ['"5"', false], ["true", false], ["false", false], ["null", false],
				["[]", false], ["{}", false], ["1e300", false], ["-1e300", false]]:
			ints_out.append({"json": c[0], "ints": c[1], "lo": r[0], "hi": r[1], "def": r[2],
				"out": JSON.stringify(Api.call("clean_int", _val(c[0], c[1]), r[0], r[1], r[2]))})
	var amounts: Array = []
	for r: Array in [[100000, 8], [100, 3]]:
		for c: Array in [["[5, 10, 20, 30, 40, 50]", true], ["[5, 10, 20, 30, 40, 50]", false], ["[50, 5, 20, 5]", false],
				["[]", false], ["[0]", false], ["[1.5]", false], ['["5"]', false], ["[5, null]", false], ['"5,10"', false],
				["null", false], ["[1, 2, 3, 4, 5, 6, 7, 8]", false], ["[1, 2, 3, 4, 5, 6, 7, 8, 9]", false], ["[100]", false],
				["[101]", false], ["[100000]", false], ["[100001]", false], ["[10.0, 20.0]", false], ["[3, 2, 1]", true],
				["[1, 2, 3, 4]", false], ['{"a": 1}', false], ["[-5]", false], ["[2, 2, 2]", false]]:
			amounts.append({"json": c[0], "ints": c[1], "hi": r[0], "most": r[1],
				"out": JSON.stringify(Api.call("clean_amounts", _val(c[0], c[1]), r[0], r[1]))})
	var p8 := []
	for i: int in 9:
		p8.append('{"id": "p%d", "coins": %d, "inr": %d}' % [i + 1, i + 1, i + 1])
	var packs: Array = []
	for c: Array in [[JSON.stringify(Api.get_script_constant_map()["PACKS"]), true],
			[JSON.stringify(Api.get_script_constant_map()["PACKS"]), false],
			['[{"id": "p10", "coins": 10, "inr": "10.50"}]', false], ['[{"id": "p10", "coins": 10, "inr": "abc"}]', false],
			['[{"id": "p10", "coins": 10, "inr": 0.5}]', false], ['[{"id": "p10", "coins": 10, "inr": 1}]', false],
			['[{"id": "p10", "coins": 10, "inr": 100000}]', false], ['[{"id": "p10", "coins": 10, "inr": 100000.01}]', false],
			['[{"id": "p10", "coins": 10, "inr": 10.555}]', false], ['[{"id": "p10", "coins": 10, "inr": 10.004}]', false],
			['[{"id": "p10", "coins": 10, "inr": 10.005}]', false], ['[{"id": "P10", "coins": 10, "inr": 10}]', false],
			['[{"id": "p 10", "coins": 10, "inr": 10}]', false], ['[{"id": "", "coins": 10, "inr": 10}]', false],
			['[{"id": "abcdefghijklmnop", "coins": 10, "inr": 10}]', false],
			['[{"id": "abcdefghijklmnopq", "coins": 10, "inr": 10}]', false], ['[{"id": "a_b-c9", "coins": 10, "inr": 10}]', false],
			['[{"id": 5, "coins": 10, "inr": 10}]', false], ['[{"id": "pé", "coins": 10, "inr": 10}]', false],
			['[{"id": "p10", "coins": 10, "inr": 10}, {"id": "p10", "coins": 20, "inr": 20}]', false],
			['[{"id": "p10", "coins": 0, "inr": 10}]', false], ['[{"id": "p10", "coins": 1000000, "inr": 10}]', false],
			['[{"id": "p10", "coins": 1000001, "inr": 10}]', false], ['[{"id": "p10", "coins": 10.5, "inr": 10}]', false],
			['[{"id": "p10", "coins": "10", "inr": 10}]', false], ['[{"id": "p10", "coins": 10, "inr": true}]', false],
			['[{"id": "p10", "coins": 10, "inr": null}]', false], ['[{"id": "p10", "coins": 10}]', false],
			['[{"id": "p10", "coins": 10, "inr": 10, "x": 1}]', false], ["[" + ", ".join(p8.slice(0, 8)) + "]", false],
			["[" + ", ".join(p8) + "]", false], ["{}", false], ["[]", false], ["[5]", false], ["null", false], ['"p10"', false]]:
		packs.append({"json": c[0], "ints": c[1], "out": JSON.stringify(Api.call("clean_packs", _val(c[0], c[1])))})
	var texts: Array = []
	for c: Array in [['"  hello  "', 160], ['"a\\tb\\nc"', 160], ['"x\\u0001y"', 160], ['"\\u007fz"', 160], ['"a\\u0085b"', 160],
			['"a\\u009fb"', 160], ['"\\u00a0x\\u00a0"', 160], ['"a\\u2028b\\u2029c"', 160], ['""', 160], ["null", 160],
			["5", 160], ["[]", 160], ['"é狼🐺 wolf"', 3], ['"🐺🐺🐺"', 2], ['"' + "A".repeat(200) + '"', 160],
			['"ab   cd"', 3], ['"  a  "', 1], ['"\\t\\n"', 160], ['"abc"', 0], ['"A NOTICE: SERVER WORK AT 9 PM."', 160]]:
		texts.append({"json": c[0], "most": c[1], "out": String(Api.call("clean_text", _val(c[0], false), c[1]))})
	var urls: Array = []
	for j: String in ['"https://example.com/app"', '"https://wolfarena.example/dl?v=1.14.0&x=y"', '"http://example.com"',
			'"https://"', '"https://x"', '"https://a.b"', '"https://user@x.com/"', '"https://x.com/a b"', '"https://x.com/\\""',
			'"https://x.com/é"', '"https://x.com/{a}"', '"https://x.com/a|b"', '"https://x.com/a\\\\b"', '"https://x.com/a^b"',
			'"https://x.com/a`b"', "\"https://x.com/'\"", '"https://x.com/a<b>"', '"https://x.com/\\u0001"', '"https:///x.com"',
			'"https://.com"', '"HTTPS://x.com"', '"https://x.com:8080/p#frag"', '"https://x.com/' + "a".repeat(286) + '"',
			'"https://x.com/' + "a".repeat(287) + '"', "null", "5", '["https://x.com"]']:
		urls.append({"json": j, "out": String(Api.call("clean_url", _val(j, false)))})
	# 1.14.1 (UPDATE_HOSTS): the update link on the game's download site, and look-alikes of it (tests/server_unit.gd's)
	var dl := "https://" + String(Api.get_script_constant_map()["UPDATE_HOSTS"][0])
	var host := dl.substr(8)
	for u: String in [dl + "/TOKEN_-9/WolfArena-1.14.1.apk", dl + "/", dl, dl + "?v=32", dl + "#new", dl + "/x?a=1",
			"http://" + host + "/", dl + ".example.com/", "https://x" + host + "/", "https://example.com/" + host,
			"https://example.com?" + host, "https://example.com#" + host, dl + ":8443/x", dl + ":443/", "https://me@" + host + "/",
			dl + "@example.com/", dl + "\\@example.com/", dl.to_upper() + "/", "https://" + host.to_upper() + "/", dl + "./",
			dl + "/a b", dl + '/"x"', dl + "/\u00e9", dl + "/" + "x".repeat(300 - dl.length() - 1),
			dl + "/" + "x".repeat(300 - dl.length()), " " + dl + "/"]:
		urls.append({"json": JSON.stringify(u), "out": String(Api.call("clean_url", u))})
	var full := '{"fees": [10, 20], "packs": [{"id": "p20", "coins": 20, "inr": 20}], "withdraw_amounts": [100, 200], ' \
		+ '"features": {"buy": true, "paid": false, "withdraw": true, "gift": false}, "notice": "HELLO WOLVES", "maintenance": "", ' \
		+ '"min_version_code": 32, "update_url": "https://example.com/get", "chat_keep_h": 48, "max_accounts": 500, ' \
		+ '"signup_bonus": 20, "gift_amounts": [2, 4], "gift_daily_max": 30}'
	var cfgs: Array = []
	for c: Array in [["null", false], ["[]", false], ['"x"', false], ["5", false], ["{}", false], [full, false], [full, true],
			['{"fees": []}', false], ['{"fees": [0]}', false], ['{"fees": "10"}', false], ['{"fees": [1, 2, 3, 4, 5, 6, 7, 8, 9]}', false],
			['{"fees": [100000]}', false], ['{"packs": [{"id": "X", "coins": 1, "inr": 1}]}', false], ['{"packs": []}', false],
			['{"withdraw_amounts": [100001]}', false], ['{"withdraw_amounts": [50, 100]}', false],
			['{"features": {"buy": "no", "paid": 0, "gift": null, "extra": false}}', false], ['{"features": {"withdraw": false}}', false],
			['{"features": []}', false], ['{"notice": "  a\\tb  "}', false], ['{"notice": 5}', false], ['{"maintenance": "  "}', false],
			['{"min_version_code": 31.5}', false], ['{"min_version_code": 31.0}', false], ['{"min_version_code": 1000001}', false],
			['{"min_version_code": "40"}', false], ['{"update_url": "http://x.com"}', false], ['{"chat_keep_h": 0}', false],
			['{"chat_keep_h": 720}', false], ['{"chat_keep_h": 721}', false], ['{"max_accounts": 0}', false],
			['{"max_accounts": -1}', false], ['{"signup_bonus": 100001}', false], ['{"signup_bonus": 0}', false],
			['{"gift_amounts": [1, 2, 3, 4, 5, 6, 7, 8, 9]}', false], ['{"gift_amounts": [100000]}', false],
			['{"gift_daily_max": 0}', false], ['{"gift_daily_max": 100001}', false], ['{"unknown": 1}', false],
			['{"update_url": "https://wa-dl.wolfarena.workers.dev/get"}', false], ['{"features": {"direct_strangers": false}}', false],
			['{"features": {"direct_strangers": "false"}}', false], ['{"features": {"direct_strangers": 0}}', false]]:
		cfgs.append({"json": c[0], "ints": c[1], "out": JSON.stringify(Api.call("clean_cfg", _val(c[0], c[1])))})
	return {"default_cfg": JSON.stringify(Api.call("default_cfg")), "clean_cfg": cfgs, "clean_int": ints_out,
		"clean_amounts": amounts, "clean_packs": packs, "clean_text": texts, "clean_url": urls}


# ---------------------------------------------------------------- consts.json

func _consts() -> Dictionary:
	var texts := {}
	var map: Dictionary = Api.get_script_constant_map()
	for k: String in map:
		if map[k] is Object:
			continue                     # (GameCode: a preloaded script, no value of its own)
		texts[k] = JSON.stringify(map[k])
	return {"consts": texts}


# ---------------------------------------------------------------- files.json, files/

func _files() -> Dictionary:
	for p: String in [RECOVERY, BONUS, ORDERS]:
		for q: String in [p, p + ".bak", p + ".tmp"]:
			if FileAccess.file_exists(q):
				DirAccess.remove_absolute(q)
	var id := String(cloud.get("my_id"))
	# server_recovery.json: a first hello kept another account's code (keep_recovery), then this one's.
	var codes := [["ABCD-EFGH-JKLM", "0123456789abcdef0123456789abcdef"], ["QRST-UVWX-YZAB", id]]
	for c: Array in codes:
		if not bool(Api.call("keep_recovery", c[0], c[1], RECOVERY)):
			_fail("keep_recovery did not write")
	# server_bonus.json: the lobby showed a welcome bonus (bonus_shown), then a later one.
	var api: Node = Api.new()
	api.set("identity", cloud)
	api.set("bonus_path", BONUS)
	api.set("order_path", ORDERS)
	var bonuses := [{"d": 10, "at": 1764900000000}, {"d": 25, "at": 1764990000000}]
	for b: Dictionary in bonuses:
		api.set("bonus_due", b.duplicate())
		api.call("bonus_shown")
	# server_last_order.json: two BUY COINS orders kept from /v1/buy's answers (clean_order, keep_order: their
	# "at" is the clock then), then the first one paid (mark_order). The server sends "inr" as text
	# (server/src/settings.js rupees: "10.00"); clean_order's String() takes no number.
	var answers := ['{"ok": true, "oid": "WA0123456789ABCDEF01234567", "pack": "p10", "coins": 10, "inr": "10.00", "ttl": 180, ' \
		+ '"qr_svg": "PHN2Zz4=", "pay_url": "upi://pay?pa=wolf@okbank"}',
		'{"ok": true, "oid": "WA76543210FEDCBA9876543210", "pack": "p50", "coins": 50, "inr": "50.50", "ttl": 180}']
	var orders: Array = []
	for a: String in answers:
		var order: Dictionary = Api.call("clean_order", _val(a, false), 0)
		orders.append(order)
		api.call("keep_order", order)
		OS.delay_msec(5)                 # (two orders, two times: kept newest first)
	api.call("mark_order", "WA0123456789ABCDEF01234567", "paid")
	var kept: Array = api.call("kept_orders")
	var ats: Array = []
	for o: Dictionary in kept:
		ats.push_front(int(o.at))        # (the first order's time first)
	if kept.size() != 2 or String((kept[1] as Dictionary).state) != "paid" or int(ats[0]) >= int(ats[1]):
		_fail("the orders kept: " + JSON.stringify(kept))
	if String(Api.call("kept_recovery", id, RECOVERY)) != "QRST-UVWX-YZAB" or String(Api.call("kept_recovery", "0123456789abcdef0123456789abcdef", RECOVERY)) != "":
		_fail("kept_recovery does not read back")
	if not bool(Api.call("bonus_seen", id, 1764990000000, BONUS)) or bool(Api.call("bonus_seen", id, 1764900000000, BONUS)):
		_fail("bonus_seen does not read back")
	api.free()
	var copied: Array = []
	for p: String in [RECOVERY, BONUS, ORDERS]:
		if FileAccess.file_exists(p + ".tmp"):
			_fail(p + ".tmp left behind")
		for q: String in [p, p + ".bak"]:
			if not FileAccess.file_exists(q):
				_fail(q + " was not written")
				continue
			var f := FileAccess.open(out + "/files/" + q.get_file(), FileAccess.WRITE)
			f.store_buffer(FileAccess.get_file_as_bytes(q))
			f.close()
			copied.append("files/" + q.get_file())
	return {"id": id, "copied": copied,
		"recovery": {"path": RECOVERY, "keep_recovery": codes},
		"bonus": {"path": BONUS, "bonus_shown": bonuses},
		"orders": {"path": ORDERS, "answers": answers, "clean_order": orders, "keep_order_at": ats,
			"mark_order": ["WA0123456789ABCDEF01234567", "paid"]}}
