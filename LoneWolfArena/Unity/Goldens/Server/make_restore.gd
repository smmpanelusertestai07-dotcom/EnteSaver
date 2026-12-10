extends SceneTree
## Goldens of the server lane's STEP 3a (WolfArena.Server: DeviceRestore's keys and copy): what
## scripts/device_restore.gd at the pin gives, written by the real Godot 4.7.2 from the game's own code (PLAN 3.5).
## The C# port must make the same keys from the same phone id, the same copy's bytes for the same IV, and give the
## same answer for every copy it is asked to open. Run it from the worktree's Godot game, with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/server/xdg godot --headless --path <worktree>/LoneWolfArena \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Server/make_restore.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Server
## The game's autoloads are taken out before they start (nothing here needs them): no request can leave and nothing
## of the game reads or writes the user folder. Godot's own log still goes to the user folder, so the script refuses to
## start (exit 2) without one of its own (as make_server.gd). device_restore.gd and game.gd are loaded at run time (a
## -s script is compiled before the autoloads exist). It takes a few seconds: derive() runs ROUNDS (100000) once.
## It writes restore.json into the folder given (naming the pin):
##   consts        every const of device_restore.gd (JSON.stringify's text of each; GameCode, a preloaded script, has
##                 no value) and game.gd's COUNTER_MAX, which clean_fields and _count read.
##   pbkdf2        pbkdf2_sha256 on the RFC 7914 and RFC 6070-style inputs, on derive's own, an empty password (the
##                 game never has one: HMAC refuses an empty key, decode_u64 of nothing is 0), an empty salt, rounds
##                 of 0 and below (one HMAC, as 1), a password longer than a block, letters of other scripts.
##   derive        derive(id, rounds): dev, enc and mac for restore_unit.gd's two phones (ID with ROUNDS too: its
##                 DEV_ID), an empty id, capitals and other scripts' letters (phone_id gives lowercase hex; derive
##                 takes any text).
##   fields_of     what a copy of a profile holds: its numbers as ints (the game's profile) or as JSON.parse gives
##                 them (floats), missing, out of range, of other kinds; keys in fields_of's own order.
##   sum_of        the text a save compares, for fields_of's copies and for fields of other kinds.
##   seal          copies Godot sealed (a random IV each: the C# port seals the same fields with that IV and must
##                 make the same text) and what open_blob reads from each. Their fields hold ints only: read each
##                 integer literal of "fields" as an int (2^53 - 1 among them, past what "ints" makes an int).
##   open_blob     what open_blob answers for copies made here byte by byte (IV below): Godot's own, cut short,
##                 longer, changed in each part, of other versions (with and without a MAC that holds), opened with
##                 other keys, with bad padding, not UTF-8, a NUL or a byte order mark in the text, JSON that is not
##                 an object, fields of the wrong kinds or sizes, the shared mark in its forms, and both sides of
##                 BLOB_MAX.
##   clean_fields  a copy's fields as JSON.parse gives them (every number a float) and with whole numbers as ints.
##   files         (STEP 3b) the two files the run keeps, written by the game's own code into this run's user folder
##                 and copied byte for byte into files/ (as make_server.gd's): restore_state.json after settled() (a
##                 look-up that found a copy) and a save's answer (_write_state again: the .bak is settled's), and
##                 restore_forget.owed after DELETE MY DATA's forget with no answer (_write_owed, then again for the
##                 answer "net": the .bak is the first); what a new run reads back from them (_state_for, read_owed),
##                 and from files an earlier build or someone else wrote (written here with write_json, copied too).
##                 The forgets are signed with test_key.txt (make_server.gd's test key) for times taken from the clock.
##                 The run's ServerApi has a transport that answers nothing at once: no request can leave.
## An input is JSON text ("ints": true turns its whole numbers into ints, as make_server.gd's _val does). An output
## that is not a String is JSON.stringify's text of it with the keys in their own order (sort_keys false):
## clean_fields keeps the order the copy's JSON had, fields_of its own.
## Not here: values Godot stops on with a script error (String() of a profile's name, bundle, avatar or banner that is
## not a text). The C# port does not stop there (WolfArena.Server: Tools/ported_from/server.txt).

const PIN := "19eeff1"
const GODOT := "4.7.2"
const ID := "3f9a6c1e2b7d4058"            # tests/restore_unit.gd's phone ..
const OTHER := "a17c09e44b2d6f38"         # .. and the other one
const ROUNDS_HERE := 1000                 # (restore_unit.gd's phones derive with 1000 rounds)
const PID := "2d33ecef4c6207ffbef52a4bcd514cac"     # an account id (Cloud.is_id_text)
const IV := "000102030405060708090a0b0c0d0e0f"     # the IV of the copies made here byte by byte
const NOW := 1764990000000                # a copy's time (unix ms)

var out := ""
var fails := 0
var R: GDScript             # scripts/device_restore.gd
var Game: GDScript          # autoload/game.gd (its consts)
var _keys := {}             # derive() of "<id>/<rounds>", made once


func _initialize() -> void:
	# The game's autoloads are made but not yet in the tree: taken out, they never start.
	for n: Node in root.get_children():
		root.remove_child(n)
		n.free()
	var why := _not_own_user_folder()
	if why != "":
		printerr("[make_restore] %s; run it with XDG_DATA_HOME=<scratch>/server/xdg (Godot writes its log to the user folder)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not String(args[0]).is_absolute_path():
		printerr("[make_restore] usage: godot --headless --path <game> -s make_restore.gd -- <absolute output folder>")
		quit(2)
		return
	out = String(args[0]).trim_suffix("/")
	var v := Engine.get_version_info()
	if "%d.%d.%d" % [v.major, v.minor, v.patch] != GODOT:
		_fail("Godot %s, not %s" % [String(v.string), GODOT])
	R = load("res://scripts/device_restore.gd")
	Game = load("res://autoload/game.gd")
	if R == null or Game == null:
		_fail("scripts/device_restore.gd or autoload/game.gd did not load")
		quit(1)
		return
	var data := {}
	data["consts"] = _consts()
	data["pbkdf2"] = _pbkdf2()
	data["derive"] = _derive()
	data["fields_of"] = _fields_of()
	data["sum_of"] = _sum_of()
	data["seal"] = _seal()
	data["open_blob"] = _open_blob()
	data["clean_fields"] = _clean_fields()
	data["files"] = _files()
	data["iv"] = IV
	_write("restore.json", data)
	print("[make_restore] %s: %s" % [out, "done" if fails == 0 else "%d FAILURES" % fails])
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


func _fail(what: String) -> void:
	fails += 1
	printerr("[make_restore] FAIL " + what)


func _write(file: String, data: Dictionary) -> void:
	data["pin"] = PIN
	data["source"] = "scripts/device_restore.gd"
	var f := FileAccess.open(out + "/" + file, FileAccess.WRITE)
	if f == null:
		_fail("cannot write " + file)
		return
	f.store_string(JSON.stringify(data, "\t") + "\n")
	f.close()


## A case's input: its JSON text parsed as JSON.parse does; `ints` turns whole numbers into ints (make_server.gd's).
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
			d[k] = _ints(v[k])
		return d
	return v


## JSON.stringify's text with the keys in their own order.
func _text(v: Variant) -> String:
	return JSON.stringify(v, "", false)


func _keys_of(id: String, rounds: int) -> Dictionary:
	var k := "%s/%d" % [id, rounds]
	if not _keys.has(k):
		_keys[k] = R.call("derive", id, rounds)
	return _keys[k]


# ---------------------------------------------------------------- consts, keys

func _consts() -> Dictionary:
	var texts := {}
	var map: Dictionary = R.get_script_constant_map()
	for k: String in map:
		if map[k] is Object:
			continue                     # (GameCode: a preloaded script, no value of its own)
		texts[k] = JSON.stringify(map[k])
	return {"consts": texts, "counter_max": JSON.stringify(Game.get_script_constant_map()["COUNTER_MAX"])}


func _pbkdf2() -> Array:
	var label: String = R.get_script_constant_map()["LABEL"]
	var salt: String = R.get_script_constant_map()["SALT"]
	var game_pw := (label + ID).sha256_buffer()
	# [password, salt, rounds]: Strings (their UTF-8) or bytes
	var cases: Array = [
		["password", "salt", 1], ["password", "salt", 2], ["password", "salt", 4096],
		["passwordPASSWORDpassword", "saltSALTsaltSALTsaltSALTsaltSALTsalt", 4096],
		["passwd", "salt", 1], ["Password", "NaCl", 80000],
		[game_pw, salt.to_utf8_buffer(), 1], [game_pw, salt.to_utf8_buffer(), 2], [game_pw, salt.to_utf8_buffer(), 1000],
		["", "salt", 3], ["password", "", 3], ["password", "salt", 0], ["password", "salt", -2],
		["0123456789".repeat(10), "salt", 5], ["päss 😀", "sält 😀", 7],
	]
	var rows := []
	for c: Array in cases:
		var pw: PackedByteArray = c[0] if c[0] is PackedByteArray else String(c[0]).to_utf8_buffer()
		var s: PackedByteArray = c[1] if c[1] is PackedByteArray else String(c[1]).to_utf8_buffer()
		var got: PackedByteArray = R.call("pbkdf2_sha256", pw, s, int(c[2]))
		rows.append({"pw": pw.hex_encode(), "salt": s.hex_encode(), "rounds": int(c[2]), "out": got.hex_encode()})
	return rows


func _derive() -> Array:
	var rows := []
	var rounds: int = R.get_script_constant_map()["ROUNDS"]
	for c: Array in [[ID, 1], [ID, 2], [ID, ROUNDS_HERE], [OTHER, ROUNDS_HERE], ["", ROUNDS_HERE], ["3F9A6C1E2B7D4058", ROUNDS_HERE],
			[" " + ID, 10], ["ä😀 x\n", 10], [ID, rounds]]:
		var k: Dictionary = R.call("derive", String(c[0]), int(c[1]))
		rows.append({"id": c[0], "rounds": c[1], "dev": String(k.dev), "enc": (k.enc as PackedByteArray).hex_encode(),
			"mac": (k.mac as PackedByteArray).hex_encode()})
	return rows


# ---------------------------------------------------------------- the copy's fields

## [profile JSON, ints]
const PROFILES := [
	['{"name": "WOLFIE", "bundle": "default", "avatar": "wolf", "banner": "hive", "xp": 4321, "matches": 12, "wins": 7, "kills": 30, "friends": {"f": {"name": "FRED"}}, "history": [{"enemy": "X"}], "signature": "hello there", "blocked": [{"id": "b"}]}', true],
	['{"name": "WOLFIE", "bundle": "default", "avatar": "wolf", "banner": "hive", "xp": 4321, "matches": 12, "wins": 7, "kills": 30}', false],
	['{}', true],
	['{"xp": 4.7, "matches": -5, "wins": 1000000001, "kills": "12"}', false],
	['{"xp": 1e300, "matches": true, "wins": null, "kills": [1], "name": ""}', false],
	['{"xp": 1000000000, "matches": 999999999.9, "wins": -0.0, "kills": 0}', false],
	['{"name": "Jos\\u00e9 \\"q\\" \\\\ \\u20ac \\ud83d\\ude00", "bundle": "neon", "avatar": "", "banner": "", "xp": 1, "matches": 2, "wins": 3, "kills": 4}', true],
]


func _fields_of() -> Array:
	var rows := []
	for c: Array in PROFILES:
		var p: Dictionary = _val(String(c[0]), bool(c[1]))
		for who: Array in [[PID, "i1", NOW], ["", "", 0]]:
			var f: Dictionary = R.call("fields_of", p, String(who[0]), String(who[1]), int(who[2]))
			rows.append({"profile": c[0], "ints": c[1], "id": who[0], "install": who[1], "now": who[2], "out": _text(f)})
	return rows


func _sum_of() -> Array:
	var rows := []
	var inputs: Array = []
	for c: Array in PROFILES:
		inputs.append([_text(R.call("fields_of", _val(String(c[0]), bool(c[1])), PID, "i1", NOW)), true])
	inputs.append_array([
		['{}', true],
		['{"name": "A", "xp": 1.0, "matches": 2.5}', false],
		['{"name": null, "outfit": true, "avatar": [1, "a"], "banner": {"b": 2}, "xp": -3, "matches": 1e300, "wins": "7", "kills": 0}', false],
		['{"shared": true, "at": 5}', true],
	])
	for c: Array in inputs:
		rows.append({"fields": c[0], "ints": c[1], "out": String(R.call("sum_of", _val(String(c[0]), bool(c[1]))))})
	return rows


# ---------------------------------------------------------------- the copy

## A copy's fields as fields_of makes them (ints), with `over` and without `drop`.
func _f(over := {}, drop := []) -> Dictionary:
	var f := {"id": PID, "name": "WOLFIE", "outfit": "default", "avatar": "wolf", "banner": "hive", "at": NOW,
		"install": "0f1e2d3c4b5a69788796a5b4c3d2e1f0", "xp": 4321, "matches": 12, "wins": 7, "kills": 30}
	f.merge(over, true)
	for k: String in drop:
		f.erase(k)
	return f


func _seal() -> Array:
	var rows := []
	var cases: Array = [
		[_f(), ID],
		[_f({"name": "José \"q\" \\ € \U01F600", "outfit": "", "avatar": "", "banner": ""}), ID],
		[_f({"name": "😀".repeat(64), "outfit": "x".repeat(64), "avatar": "\u0001".repeat(64), "banner": "\"".repeat(64),
			"install": "é".repeat(64), "xp": 1000000000, "matches": 1000000000, "wins": 1000000000, "kills": 1000000000,
			"at": 9007199254740991}), ID],
		[{"shared": true, "at": NOW}, ID],
		[_f(), OTHER],
		[{"a": 1}, ID],
	]
	for c: Array in cases:
		var keys := _keys_of(String(c[1]), ROUNDS_HERE)
		var blob: String = R.call("seal", c[0], keys)
		var opened: Dictionary = R.call("open_blob", blob, keys)
		rows.append({"fields": _text(c[0]), "id": c[1], "rounds": ROUNDS_HERE, "blob": blob, "out": _text(opened)})
	return rows


## A copy made here byte by byte: version `v`, the IV, AES-256-CBC of `plain` (whole blocks: padded, or not, by the
## caller) and the HMAC of all of that with the keys' mac.
func _raw(plain: PackedByteArray, keys: Dictionary, v := 2) -> PackedByteArray:
	var iv := IV.hex_decode()
	var aes := AESContext.new()
	aes.start(AESContext.MODE_CBC_ENCRYPT, keys.enc as PackedByteArray, iv)
	var body := PackedByteArray([v])
	body.append_array(iv)
	body.append_array(aes.update(plain))
	aes.finish()
	body.append_array(Crypto.new().hmac_digest(HashingContext.HASH_SHA256, keys.mac as PackedByteArray, body))
	return body


## PKCS#7 as seal pads.
func _pad(b: PackedByteArray) -> PackedByteArray:
	var p := b.duplicate()
	var n := 16 - p.size() % 16
	for i in n:
		p.append(n)
	return p


func _b64(raw: PackedByteArray) -> String:
	return Marshalls.raw_to_base64(raw)


## The copy of `text` (its UTF-8, padded) made here.
func _blob(text: String, keys: Dictionary, v := 2) -> String:
	return _b64(_raw(_pad(text.to_utf8_buffer()), keys, v))


## `raw` with another MAC: the HMAC of its body again (after a change), or 32 bytes that are no MAC.
func _remac(raw: PackedByteArray, keys: Dictionary, good := true) -> PackedByteArray:
	var body := raw.slice(0, raw.size() - 32)
	if good:
		body.append_array(Crypto.new().hmac_digest(HashingContext.HASH_SHA256, keys.mac as PackedByteArray, body))
	else:
		var junk := PackedByteArray()
		junk.resize(32)
		body.append_array(junk)
	return body


func _open_blob() -> Array:
	var k := _keys_of(ID, ROUNDS_HERE)
	var good := _blob(JSON.stringify(_f()), k)
	var raw := Marshalls.base64_to_raw(good)
	var cases: Array = []     # [what, blob] (opened with ID's keys) or [what, blob, id, rounds]
	cases.append(["a copy made here", good])
	cases.append(["the same fields in their own order", _blob(_text(_f()), k)])
	cases.append(["JSON with spaces and line ends", _blob(JSON.stringify(_f(), " "), k)])
	# the text
	for c: Array in [["empty", ""], ["3 characters", "AAA"], ["4 characters", "AAAA"], ["8 characters", "AAAAAAAA"],
			["not base64", "not base64 at all!!"], ["4 more characters", good + "AAAA"], ["a line end after", good + "\n"],
			["a line end before", "\n" + good], ["8 characters short", good.left(good.length() - 8)],
			["4 characters short", good.left(good.length() - 4)], ["a space inside", good.left(8) + " " + good.substr(9)],
			["= inside", good.left(8) + "=" + good.substr(9)], ["three =", good.left(good.length() - 4) + "A==="],
			["no = where one belongs", good.trim_suffix("=") + "A"], ["lowercase", good.to_lower()],
			["a letter of another script", good.left(8) + "ä" + good.substr(9)], ["an emoji", good.left(8) + "😀" + good.substr(10)]]:
		cases.append(c)
	# the bytes
	cases.append(["16 bytes short", _b64(raw.slice(0, raw.size() - 16))])
	cases.append(["16 bytes short, MAC again", _b64(_remac(raw.slice(0, raw.size() - 16), k))])
	cases.append(["16 bytes more, MAC again", _b64(_remac(raw.slice(0, raw.size() - 32) + raw.slice(17, 33) + raw.slice(raw.size() - 32), k))])
	cases.append(["1 byte more, MAC again", _b64(_remac(raw.slice(0, raw.size() - 32) + PackedByteArray([1]) + raw.slice(raw.size() - 32), k))])
	for at_byte: int in [0, 5, 16, 17, 40, raw.size() - 40, raw.size() - 33, raw.size() - 32, raw.size() - 1]:
		var b := raw.duplicate()
		b[at_byte] = b[at_byte] ^ 0x01
		cases.append(["byte %d changed" % at_byte, _b64(b)])
	for ver: int in [0, 1, 3, 255]:
		var b := raw.duplicate()
		b[0] = ver
		cases.append(["version %d, MAC again" % ver, _b64(_remac(b, k))])
		cases.append(["version %d, no MAC" % ver, _b64(_remac(b, k, false))])
	cases.append(["65 bytes, version 3", _b64(PackedByteArray([3]) + raw.slice(1, 65))])
	cases.append(["64 bytes, version 3", _b64(PackedByteArray([3]) + raw.slice(1, 64))])
	# the keys
	cases.append(["another phone's keys", good, OTHER, ROUNDS_HERE])
	cases.append(["the same id with 1 round", good, ID, 1])
	cases.append(["made with another phone's keys", _blob(JSON.stringify(_f()), _keys_of(OTHER, ROUNDS_HERE))])
	# the padding (a MAC that holds)
	var text := JSON.stringify(_f()).to_utf8_buffer()
	for p: Array in [["pad 0", [0]], ["pad 17", [17]], ["pad 2 of 3", [3, 2, 3]], ["pad 3", [3, 3, 3]], ["pad 1", [1]]]:
		var plain := text.duplicate()
		var tail: Array = p[1]
		var n := 16 - (plain.size() + tail.size()) % 16
		for i in n:
			plain.append(0x20)
		for x: int in tail:
			plain.append(x)
		cases.append([p[0], _b64(_raw(plain, k))])
	var whole := '{"shared": true, "at": 1764990000000}'      # 16 * 2 + 5 bytes: padded with 11
	whole += " ".repeat(48 - whole.length())                  # 48 bytes: a whole block of padding
	cases.append(["a whole block of padding", _blob(whole, k)])
	cases.append(["only padding", _b64(_raw(_pad(PackedByteArray()), k))])
	# the text inside
	var bad_utf8 := PackedByteArray([0xff, 0xfe])
	bad_utf8.append_array(JSON.stringify({"shared": true, "at": 5}).to_utf8_buffer())
	cases.append(["not UTF-8", _b64(_raw(_pad(bad_utf8), k))])
	var nul := JSON.stringify({"shared": true, "at": 5}).to_utf8_buffer()
	nul.append(0)
	nul.append_array("garbage".to_utf8_buffer())
	cases.append(["a NUL after the JSON", _b64(_raw(_pad(nul), k))])
	var bom := PackedByteArray([0xef, 0xbb, 0xbf])
	bom.append_array(JSON.stringify(_f()).to_utf8_buffer())
	cases.append(["a byte order mark", _b64(_raw(_pad(bom), k))])
	for t: Array in [["an array", "[1, 2]"], ["a number", "5"], ["a text", "\"x\""], ["null", "null"], ["empty", ""],
			["not JSON", "{\"id\": "], ["two objects", "{} {}"]]:
		cases.append(["JSON: " + String(t[0]), _blob(String(t[1]), k)])
	# the fields
	var pem_like := "-----BEGIN RSA PRIVATE KEY-----\nMIIB\n-----END RSA PRIVATE KEY-----\n"
	for c: Array in [
			["an extra field", _f({"friends": {"f": 1}})], ["xp a text", _f({"xp": "lots"})], ["id not an id", _f({"id": "someone"})],
			["id in capitals", _f({"id": PID.to_upper()})], ["id of 31", _f({"id": PID.left(31)})], ["id a number", _f({"id": 5})],
			["with the key", _f({"key": pem_like})], ["no install", _f({}, ["install"])], ["no at", _f({}, ["at"])],
			["no fields", {}],
			["version 1's fields (the key)", {"key": pem_like, "name": "WOLFIE", "outfit": "default", "avatar": "", "banner": "",
				"xp": 1, "matches": 1, "wins": 0, "kills": 0, "at": NOW, "install": "i0"}],
			["xp 4.5", _f({"xp": 4.5})], ["xp at COUNTER_MAX", _f({"xp": 1000000000})], ["xp past COUNTER_MAX", _f({"xp": 1000000001})],
			["xp 1000000000.5", _f({"xp": 1000000000.5})], ["xp -0.0", _f({"xp": -0.0})], ["xp -1", _f({"xp": -1})],
			["xp 1e300", _f({"xp": 1e300})], ["xp null", _f({"xp": null})], ["xp true", _f({"xp": true})], ["kills [1]", _f({"kills": [1]})],
			["at -5", _f({"at": -5})], ["at 1.9", _f({"at": 1.9})], ["at 1e300", _f({"at": 1e300})], ["at a text", _f({"at": "5"})],
			["at null", _f({"at": null})], ["at true", _f({"at": true})], ["at 2^53", _f({"at": 9007199254740992})],
			["name of 64 letters", _f({"name": "W".repeat(64)})], ["name of 65 letters", _f({"name": "W".repeat(65)})],
			["name of 64 emoji", _f({"name": "😀".repeat(64)})], ["name of 65 emoji", _f({"name": "😀".repeat(65)})],
			["install of 64 é", _f({"install": "é".repeat(64)})], ["install of 65 é", _f({"install": "é".repeat(65)})],
			["banner a number", _f({"banner": 5})], ["outfit null", _f({"outfit": null})], ["avatar a list", _f({"avatar": ["a"]})],
			["an empty name", _f({"name": ""})], ["escapes", _f({"name": "\"q\" \\ \u0001 \t é 😀"})],
			["the shared mark", {"shared": true, "at": 5}], ["the mark, at 0", {"shared": true, "at": 0}],
			["the mark, at -5", {"shared": true, "at": -5}], ["the mark, at 1.9", {"shared": true, "at": 1.9}],
			["the mark, at 5e18", {"shared": true, "at": 5e18}], ["the mark, at 1e300", {"shared": true, "at": 1e300}],
			["the mark, at 2^62", {"shared": true, "at": 4611686018427387904}],
			["the mark, false", {"shared": false, "at": 5}], ["the mark, \"yes\"", {"shared": "yes", "at": 1}],
			["the mark, 1", {"shared": 1, "at": 1}], ["the mark, at a text", {"shared": true, "at": "1"}],
			["the mark, no at", {"shared": true}], ["the mark and a field", {"shared": true, "at": 5, "id": PID}],
			["the mark and the fields", _f({"shared": true})]]:
		cases.append(["fields: " + String(c[0]), _blob(JSON.stringify(c[1]), k)])
	cases.append(["fields: a key twice (the last one counts)", _blob('{"xp": "lots", ' + JSON.stringify(_f()).substr(1), k)])
	cases.append(["fields: \\u escapes", _blob(JSON.stringify(_f()).replace('"WOLFIE"', '"W\\u00f6lf\\ud83d\\ude00"'), k)])
	cases.append(["fields: the mark in its own order", _blob('{"at": 7, "shared": true}', k)])
	# BLOB_MAX (8192 characters): a copy of 6080 bytes of AES (8172 characters) opens; of 6096 (8196) it does not
	var fields_text := JSON.stringify(_f())
	for target: int in [6079, 6080]:
		var padded := fields_text.left(fields_text.length() - 1) + " ".repeat(target - fields_text.to_utf8_buffer().size()) + "}"
		cases.append(["%d bytes of JSON (%s)" % [padded.to_utf8_buffer().size(), "under BLOB_MAX" if target == 6079 else "past BLOB_MAX"], _blob(padded, k)])
	var rows := []
	for c: Array in cases:
		var id := String(c[2]) if c.size() > 2 else ID
		var rounds := int(c[3]) if c.size() > 3 else ROUNDS_HERE
		var blob := String(c[1])
		var got: Dictionary = R.call("open_blob", blob, _keys_of(id, rounds))
		rows.append({"what": c[0], "blob": blob, "id": id, "rounds": rounds, "out": _text(got)})
	return rows


func _clean_fields() -> Array:
	var rows := []
	var inputs: Array = [
		JSON.stringify(_f()), _text(_f()), JSON.stringify(_f({"xp": 4.5, "at": 1.9})), JSON.stringify(_f({"xp": "1"})),
		JSON.stringify(_f({"id": PID.to_upper()})), JSON.stringify(_f({}, ["kills"])), JSON.stringify(_f({"more": 1})),
		JSON.stringify(_f({"name": "😀".repeat(64)})), JSON.stringify(_f({"name": "😀".repeat(65)})),
		'{"shared": true, "at": 5}', '{"at": 5, "shared": true}', '{"shared": true, "at": 5.5}', '{"shared": true, "at": -1}',
		'{"shared": true, "at": 1e300}', '{"shared": false, "at": 5}', '{"shared": 1, "at": 5}', '{"shared": true, "at": "5"}',
		'{"shared": true}', '{}', '{"id": 1}',
	]
	for text: String in inputs:
		for ints: bool in [false, true]:
			var d: Dictionary = _val(text, ints)
			rows.append({"in": text, "ints": ints, "out": _text(R.call("clean_fields", d))})
	return rows


# ---------------------------------------------------------------- files: restore_state.json, restore_forget.owed

const STATE := "user://restore_state.json"
const OWED := "user://restore_forget.owed"
const STATE_OLD := "user://restore_state_old.json"
const OWED_OLD := "user://restore_forget_old.owed"
const OWED_MIXED := "user://restore_forget_mixed.owed"
const OWED_OTHER := "user://restore_forget_other.owed"
const KEY_FILE := "test_key.txt"                  # (make_server.gd's test key: it must be there)
const KEY_MARK := "TEST KEY FOR GOLDENS ONLY"
const INSTALL := "00112233445566778899aabbccddeeff"
const OTHER_PID := "0123456789abcdef0123456789abcdef"


func _files() -> Dictionary:
	var Api: GDScript = load("res://scripts/server_api.gd")
	var CloudCode: GDScript = load("res://scripts/cloud.gd")
	if Api == null or CloudCode == null:
		_fail("scripts/server_api.gd or scripts/cloud.gd did not load")
		return {}
	DirAccess.make_dir_recursive_absolute(out + "/files")
	for p: String in [STATE, OWED, STATE_OLD, OWED_OLD, OWED_MIXED, OWED_OTHER]:
		for q: String in [p, p + ".bak", p + ".tmp"]:
			if FileAccess.file_exists(q):
				DirAccess.remove_absolute(q)
	var cloud: Node = CloudCode.new()
	cloud.call("_use_key", _test_key())
	var id := String(cloud.get("my_id"))
	var api: Node = Api.new()
	api.set("identity", cloud)
	api.set("transport", func(_req: Dictionary, done: Callable) -> void: done.call(0, ""))     # (no network: nothing leaves)
	var r: RefCounted = R.new(ID, api)
	r.set("state_path", STATE)
	r.set("owed_path", OWED)
	r.set("rounds", ROUNDS_HERE)
	# restore_state.json: this account settled after a look-up that found a copy, then a save's answer.
	var copy := {"id": PID, "name": "WOLFIE", "outfit": "default", "avatar": "", "banner": "hive", "xp": 4321, "matches": 12,
		"wins": 7, "kills": 30, "at": NOW - 5000, "install": INSTALL}
	r.set("answer", "found")
	r.call("settled", id, copy)
	var saved := R.call("fields_of", {"name": "WOLFIE", "bundle": "default", "xp": 4400}, id, "", NOW) as Dictionary
	var st: Dictionary = r.call("_state_for", id)
	st.at = NOW
	st.sum = String(R.call("sum_of", saved))
	r.call("_write_state")
	var again: RefCounted = R.new(ID, api)
	again.set("state_path", STATE)
	var state_read: Dictionary = again.call("_state_for", id)
	if String(state_read.took) != INSTALL or int(state_read.took_at) != NOW - 5000 or int(state_read.at) != NOW or String(state_read.was) != "found":
		_fail("restore_state.json does not read back: " + JSON.stringify(state_read))
	# restore_forget.owed: DELETE MY DATA's forget, the server not reached (told: false).
	var told := []
	r.call("forget", cloud, func(ok: bool) -> void: told.append(ok))
	var owed_read: Dictionary = R.call("read_owed", OWED)
	if told != [false] or (owed_read.copies as Array).size() != int(R.get_script_constant_map().FORGET_COPIES) or owed_read.gone != [id]:
		_fail("the forgets were not kept: %s %s" % [str(told), JSON.stringify(owed_read)])
	var first: Array = (owed_read.copies as Array)[0]
	# Files of an earlier build, and of no build: what a run reads from them.
	var state_old := {"id": id, "install": INSTALL, "was": 3, "shared": 1, "at": float(NOW), "sum": "abc", "took": "", "took_at": "9",
		"keep_at": NOW + 123, "hold": true, "free_of": ["x"], "keep": 1, "from": "y", "later": "kept"}
	Game.call("write_json", STATE_OLD, state_old)
	var old_reader: RefCounted = R.new(ID, api)
	old_reader.set("state_path", STATE_OLD)
	var state_old_read: Dictionary = old_reader.call("_state_for", id)
	Game.call("write_json", OWED_OLD, {"path": R.get_script_constant_map().FORGET_PATH, "headers": first})
	var mixed := {"path": R.get_script_constant_map().FORGET_PATH, "copies": [first, ["a", "b", "c"], [1, 2, 3, 4],
		["X-WA-Id: nobody", "b", "c", "d"], (owed_read.copies as Array)[1], "not a copy"], "gone": [id, id, "nobody", 5, OTHER_PID]}
	Game.call("write_json", OWED_MIXED, mixed)
	Game.call("write_json", OWED_OTHER, {"path": "/v1/forget", "copies": [first], "gone": [id]})
	var copied := []
	for p: String in [STATE, STATE + ".bak", OWED, OWED + ".bak", STATE_OLD, OWED_OLD, OWED_MIXED, OWED_OTHER]:
		if not FileAccess.file_exists(p):
			_fail(p + " was not written")
			continue
		var f := FileAccess.open(out + "/files/" + p.get_file(), FileAccess.WRITE)
		f.store_buffer(FileAccess.get_file_as_bytes(p))
		f.close()
		copied.append("files/" + p.get_file())
	for p: String in [STATE, OWED]:
		if FileAccess.file_exists(p + ".tmp"):
			_fail(p + ".tmp left behind")
	api.free()
	cloud.free()
	return {"id": id, "copied": copied,
		"state": {"path": STATE, "settled": {"answer": "found", "copy": copy}, "saved_at": NOW, "saved_sum": st.sum,
			"read": state_read},
		"owed": {"path": OWED, "told": told, "read": owed_read},
		"state_old": {"path": STATE_OLD, "file": state_old, "read": state_old_read},
		"owed_old": {"path": OWED_OLD, "read": R.call("read_owed", OWED_OLD)},
		"owed_mixed": {"path": OWED_MIXED, "read": R.call("read_owed", OWED_MIXED)},
		"owed_other": {"path": OWED_OTHER, "read": R.call("read_owed", OWED_OTHER)}}


## make_server.gd's test key (test_key.txt, in the output folder): the forgets are signed with it.
func _test_key() -> CryptoKey:
	var key := CryptoKey.new()
	var path := out + "/" + KEY_FILE
	var text := FileAccess.get_file_as_string(path) if FileAccess.file_exists(path) else ""
	var pem := text.substr(KEY_MARK.length() + 1)
	if not text.begins_with(KEY_MARK + "\n") or key.load_from_string(pem, false) != OK:
		_fail(KEY_FILE + " is not make_server.gd's test key")
	return key
