extends SceneTree
## Goldens of the server lane's STEP 2a (WolfArena.Server: ServerApi's account half): what scripts/server_api.gd at
## the pin gives for the ledger, the welcome bonus, the recovery code and the restore, written by the real Godot
## 4.7.2 from the game's own code (PLAN 3.5). The C# port must give the same values and bytes. Run it from the
## worktree's Godot game, with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/server/xdg godot --headless --path <worktree>/LoneWolfArena \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Server/make_account.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Server
## It writes and deletes user://account_golden_*.json (with their .bak and .tmp) to read files through the game's
## own loaders, so it refuses to start (exit 2) without that user folder of its own (as make_server.gd).
## The game's scripts are loaded at run time (a -s script is compiled before the autoloads exist). Nothing here
## talks to a server.
## It writes account.json into the folder given (naming the pin):
##   clean_ledger     /v1/me's "ledger" as the server's answers reach it (JSON.parse: every number a float), with
##                    the types int() and String() take (a String "7", a float, a bool), rows that are not rows,
##                    and input that is not a list.
##   ledger_word      a coin change's kind in words (LEDGER_WORDS, else its to_upper()).
##   bonus_row, bonus_went_back, restore_row   on clean_ledger's rows (ints: "ints": true).
##   bonus_back_of    recover's answer's "bonus_back" (clean_int: a whole number from 0 to AMOUNT_MAX).
##   clean_code       a typed recovery code (to_upper(), CODE_LETTERS, spaces and dashes).
##   kept_recovery, bonus_seen   files of user:// read by the game's loaders (read_json: the file, else its
##                    .bak): the file's text as written (a byte order mark, a number for the id, a float time, a
##                    text time, a file that is not JSON next to a good .bak).
##   keep_recovery    the bytes write_json leaves for a code and an id (escapes, non-ASCII).
## Not here: the inputs Godot stops on with a script error (int() of null, an array or a dictionary; String() of
## anything but a String). The C# port does not stop there (WolfArena.Server: Tools/ported_from/server.txt).

const PIN := "19eeff1"
const GODOT := "4.7.2"
const FILE := "user://account_golden_%s.json"

var out := ""
var fails := 0
var Api: GDScript           # scripts/server_api.gd


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("[make_account] %s; run it with XDG_DATA_HOME=<scratch>/server/xdg (it writes and deletes user://account_golden_*.json)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not String(args[0]).is_absolute_path():
		printerr("[make_account] usage: godot --headless --path <game> -s make_account.gd -- <absolute output folder>")
		quit(2)
		return
	out = String(args[0]).trim_suffix("/")
	var v := Engine.get_version_info()
	if "%d.%d.%d" % [v.major, v.minor, v.patch] != GODOT:
		_fail("Godot %s, not %s" % [String(v.string), GODOT])
	Api = load("res://scripts/server_api.gd")
	if Api == null:
		_fail("scripts/server_api.gd did not load")
		quit(1)
		return
	var data := {}
	data["clean_ledger"] = _clean_ledger()
	data["ledger_word"] = _ledger_word()
	data["bonus_row"] = _rows_cases("bonus_row")
	data["bonus_went_back"] = _rows_cases("bonus_went_back")
	data["restore_row"] = _restore_row()
	data["bonus_back_of"] = _bonus_back_of()
	data["clean_code"] = _clean_code()
	data["kept_recovery"] = _kept_recovery()
	data["bonus_seen"] = _bonus_seen()
	data["keep_recovery"] = _keep_recovery()
	_write("account.json", data)
	print("[make_account] %s: %s" % [out, "done" if fails == 0 else "%d FAILURES" % fails])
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
	printerr("[make_account] FAIL " + what)


func _write(file: String, data: Dictionary) -> void:
	data["pin"] = PIN
	data["source"] = "scripts/server_api.gd"
	var f := FileAccess.open(out + "/" + file, FileAccess.WRITE)
	if f == null:
		_fail("cannot write " + file)
		return
	f.store_string(JSON.stringify(data, "\t") + "\n")
	f.close()


## A case's input: its JSON text parsed as the game parses an answer; `ints` turns whole numbers into ints
## (make_server.gd's _val and _ints).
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


# ---------------------------------------------------------------- the ledger

func _clean_ledger() -> Array:
	var cases := [
		'[{"d": 5, "kind": "daily", "at": 3, "bal": 9}, {"x": 1}, "no"]',
		'[{"d": 10, "w": 0, "kind": "bonus", "ref": "", "at": 1764950400000, "bal": 10}, {"d": -5, "w": -2, "kind": "fee", "ref": "0123456789abcdef", "at": 1764950460123, "bal": 5}]',
		'[{"d": "7", "kind": "daily", "at": "1.5e3", "bal": true}]',
		'[{"d": 2.9, "kind": "fee", "ref": "t1", "at": 1764950400000.75, "bal": -3.7}]',
		'[{"d": -2.9, "kind": "prize", "at": -1.5}]',
		'[{"d": false, "kind": "", "ref": "", "at": false, "bal": "12abc"}]',
		'[{"d": 1, "kind": "recover_in"}]',
		'[{"d": 1}, {"kind": "daily"}, {"kind": "daily", "d": 1, "extra": [1, 2]}]',
		'[[1, 2], 5, null, true, {"d": 1, "kind": "a"}]',
		'[{"d": 9007199254740993, "kind": "admin", "at": 1e15, "bal": 123456789012345}]',
		'[]',
		'{"d": 1, "kind": "daily"}',
		'"ledger"',
		'5',
		'null',
	]
	var res: Array = []
	for text: String in cases:
		var input: Variant = _val(text, false)
		res.append({"in": text, "out": JSON.stringify(Api.call("clean_ledger", input))})
	return res


func _ledger_word() -> Array:
	var res: Array = []
	for kind: String in ["start", "daily", "fee", "refund", "prize", "recover_out", "recover_in", "admin", "buy", "withdraw",
			"withdraw_back", "test", "bonus", "admin_bonus", "gift", "writeoff", "odd", "", "Prize", "new_kind 2", "straße",
			"ıi", "ǆ", "ſ", "ﬁ", "émigré", "x\ny"]:
		res.append({"in": kind, "out": Api.call("ledger_word", kind)})
	return res


## bonus_row / bonus_went_back over ledgers of clean rows (as clean_ledger leaves them: ints).
func _rows_cases(fn: String) -> Array:
	var cases := [
		'[]',
		'[{"d": 5, "kind": "daily", "ref": "", "at": 1000, "bal": 15}, {"d": 10, "kind": "bonus", "ref": "", "at": 900, "bal": 10}]',
		'[{"d": 0, "kind": "bonus", "ref": "", "at": 1, "bal": 0}]',
		'[{"d": -10, "kind": "bonus", "ref": "o", "at": 50, "bal": 10}, {"d": 10, "kind": "recover_in", "ref": "o", "at": 50, "bal": 20}, {"d": 10, "kind": "bonus", "ref": "", "at": 10, "bal": 10}]',
		'[{"d": -5, "kind": "bonus", "ref": "o", "at": 50, "bal": 30}, {"d": 10, "kind": "recover_in", "ref": "o", "at": 50, "bal": 35}, {"d": -5, "kind": "gift", "ref": "o", "at": 30, "bal": 5}, {"d": 10, "kind": "bonus", "ref": "", "at": 10, "bal": 10}]',
		'[{"d": 10, "kind": "bonus", "ref": "", "at": 60, "bal": 10}, {"d": -20, "kind": "bonus", "ref": "", "at": 1, "bal": 0}]',
		'[{"d": -10, "kind": "bonus", "ref": "", "at": 5, "bal": 0}]',
		'[{"d": 10, "kind": "bonus", "ref": "", "at": 70, "bal": 10}, {"d": -10, "kind": "bonus", "ref": "o", "at": 50, "bal": 10}, {"d": 10, "kind": "recover_in", "ref": "o", "at": 50, "bal": 20}, {"d": 10, "kind": "bonus", "ref": "", "at": 10, "bal": 10}]',
		'[{"d": 3, "kind": "bonus", "ref": "", "at": 9, "bal": 3}, {"d": 7, "kind": "bonus", "ref": "", "at": 8, "bal": 0}]',
		'[{"d": 10, "kind": "bonus", "ref": "", "at": 9, "bal": 3}, {"d": -4, "kind": "bonus", "ref": "", "at": 8, "bal": 0}, {"d": -6, "kind": "bonus", "ref": "", "at": 7, "bal": 0}]',
		'[{"d": 10, "kind": "recover_in", "ref": "o", "at": 50, "bal": 20}]',
		'[{"d": 4, "kind": "admin_bonus", "ref": "", "at": 50, "bal": 4}]',
		'["x", 5, {"d": 10, "kind": "bonus", "at": 3}]',
	]
	var res: Array = []
	for text: String in cases:
		var r: Variant = Api.call(fn, _val(text, true))
		res.append({"in": text, "out": JSON.stringify(r) if r is Dictionary else r})
	return res


func _restore_row() -> Array:
	var moved := '{"d": 10, "kind": "recover_in", "ref": "%s", "at": %d, "bal": 20}'
	var back := '{"d": -10, "kind": "bonus", "ref": "%s", "at": %d, "bal": 10}'
	var o := "0".repeat(32)
	var p := "1".repeat(32)
	var cases := [
		["[%s, %s]" % [back % [o, 1005], moved % [o, 1005]], 1000],
		["[%s]" % (moved % [o, 1005]), 1000],
		["[%s, %s]" % [back % [p, 1005], moved % [o, 1005]], 1000],
		["[%s, %s]" % [back % [o, 1005], moved % [o, 1005]], 1006],
		["[%s, %s]" % [back % [o, 1005], moved % [o, 1005]], 1005],
		["[%s, %s]" % [back % [o, 1004], moved % [o, 1005]], 0],
		["[%s, %s, %s, %s]" % [back % [o, 2000], moved % [o, 2000], back % [p, 1500], moved % [p, 1500]], 0],
		["[%s, %s, %s]" % [back % [o, 1005], back % [o, 1005], moved % [o, 1005]], 0],
		['[{"d": -3, "kind": "bonus", "ref": "%s", "at": 1005, "bal": 1}, %s]' % [o, moved % [o, 1005]], 0],
		['[{"d": 0, "kind": "bonus", "ref": "%s", "at": 1005, "bal": 1}, %s]' % [o, moved % [o, 1005]], 0],
		['[{"d": 10, "kind": "bonus", "ref": "", "at": 1, "bal": 10}]', 0],
		["[]", 0],
		['["x", 7, %s]' % (moved % [o, 3]), 0],
	]
	var res: Array = []
	for c: Array in cases:
		res.append({"in": c[0], "from": c[1], "out": JSON.stringify(Api.call("restore_row", _val(c[0], true), c[1]))})
	return res


func _bonus_back_of() -> Array:
	var res: Array = []
	for text: String in ['{"bonus_back": 10}', '{"bonus_back": 5.0}', '{}', '{"bonus_back": "10"}', '{"bonus_back": -10}',
			'{"bonus_back": 2.5}', '{"bonus_back": 0}', '{"bonus_back": 100000}', '{"bonus_back": 100001}', '{"bonus_back": true}',
			'{"bonus_back": null}', '{"bonus_back": [10]}', '{"bonus_back": 1e300}']:
		res.append({"in": text, "out": Api.call("bonus_back_of", _val(text, false))})
	return res


func _clean_code() -> Array:
	var res: Array = []
	for typed: String in ["ABCD-EFGH-JKLM", "abcd efgh-jklm", "ABCD-EFGH-JKL", "", "ABCD-EFGH-JKL1", "ABCD-EFGH-JKLO",
			"ABCD_EFGH_JKLM", " a b c d e f g h j k l m ", "ABCDEFGHJKLM", "--ABCD--EFGH--JKLM--", "ABCD-EFGH-JKLMN",
			"ABCD-EFGH-JKLI", "ABCD\tEFGH-JKLM", "ABCD\u00a0EFGH-JKLM", "abcdefghjklſ", "ABCD-EFGH-JKLＭ", "ABCD-EFGH-JKLı",
			"ABCD-EFGH-JK😀M", "zzzz-zzzz-zzzz", "QRST-UVWX-YZAB"]:
		res.append({"in": typed, "out": Api.call("clean_code", typed)})
	return res


# ---------------------------------------------------------------- the files (read_json, write_json)

## A file of user:// with these bytes (null: none), its .bak (null: none).
func _put(name: String, main: Variant, bak: Variant) -> String:
	var path := FILE % name
	for q: String in [path, path + ".bak", path + ".tmp"]:
		if FileAccess.file_exists(q):
			DirAccess.remove_absolute(q)
	for pair: Array in [[path, main], [path + ".bak", bak]]:
		if pair[1] == null:
			continue
		var f := FileAccess.open(pair[0], FileAccess.WRITE)
		f.store_buffer(pair[1] as PackedByteArray)
		f.close()
	return path


func _drop(path: String) -> void:
	for q: String in [path, path + ".bak", path + ".tmp"]:
		if FileAccess.file_exists(q):
			DirAccess.remove_absolute(q)


## The cases' file texts: "main" and "bak" as text (UTF-8), or "main_hex" for bytes a text cannot hold.
func _bytes(c: Dictionary, key: String) -> Variant:
	if c.has(key + "_hex"):
		return String(c[key + "_hex"]).hex_decode()
	if c.has(key):
		return String(c[key]).to_utf8_buffer()
	return null


func _kept_recovery() -> Array:
	var id := "2d33ecef4c6207ffbef52a4bcd514cac"
	var cases := [
		{"main": '{\n\t"code": "QRST-UVWX-YZAB",\n\t"id": "%s"\n}' % id, "ids": [id, "0123456789abcdef0123456789abcdef", ""]},
		{"main_hex": "efbbbf" + '{"code": "ABCD-EFGH-JKLM", "id": "abc"}'.to_utf8_buffer().hex_encode(), "ids": ["abc"]},
		{"main": '{"code": "C", "id": "abc", "newer": {"by": "a later version"}}', "ids": ["abc"]},
		{"main": '{"code": 5, "id": "abc"}', "ids": ["abc"]},
		{"main": '{"id": "abc"}', "ids": ["abc"]},
		{"main": '{"code": "C"}', "ids": ["abc", ""]},
		{"main": '{"code": "", "id": "abc"}', "ids": ["abc"]},
		{"main": "{", "bak": '{"code": "ABCD-EFGH-JKLM", "id": "abc"}', "ids": ["abc", "x"]},
		{"main": "[1, 2]", "bak": '{"code": "ABCD-EFGH-JKLM", "id": "abc"}', "ids": ["abc"]},
		{"main": "", "bak": '{"code": "ABCD-EFGH-JKLM", "id": "abc"}', "ids": ["abc"]},
		{"main": '"text"', "bak": "nope", "ids": ["abc"]},
		{"bak": '{"code": "ABCD-EFGH-JKLM", "id": "abc"}', "ids": ["abc"]},
		{"main": '{"code": "QRST-UVWX-YZAB", "id": "abc"}', "bak": '{"code": "ABCD-EFGH-JKLM", "id": "abc"}', "ids": ["abc"]},
		{"main": '{"code": "ÄÖ \\"q\\" \\\\ é", "id": "x/y"}', "ids": ["x/y"]},
		{"ids": ["abc"]},
	]
	var res: Array = []
	for c: Dictionary in cases:
		var path := _put("recovery", _bytes(c, "main"), _bytes(c, "bak"))
		var got := {}
		for k: String in c.ids:
			got[k] = Api.call("kept_recovery", k, path)
		_drop(path)
		var row := c.duplicate()
		row.erase("ids")
		row["kept_recovery"] = got
		res.append(row)
	return res


func _bonus_seen() -> Array:
	var id := "2d33ecef4c6207ffbef52a4bcd514cac"
	var cases := [
		{"main": '{\n\t"at": 1764990000000,\n\t"id": "%s"\n}' % id, "ask": [[id, 1764990000000], [id, 1764900000000], ["0".repeat(32), 1764990000000]]},
		{"main": '{"at": "1764990000000", "id": "abc"}', "ask": [["abc", 1764990000000]]},
		{"main": '{"at": 1764990000000.75, "id": "abc"}', "ask": [["abc", 1764990000000]]},
		{"main": '{"at": 1.76499e12, "id": "abc"}', "ask": [["abc", 1764990000000]]},
		{"main": '{"id": "abc"}', "ask": [["abc", -1], ["abc", 0]]},
		{"main": '{"at": true, "id": "abc"}', "ask": [["abc", 1]]},
		{"main": '{"at": 5}', "ask": [["", 5], ["abc", 5]]},
		{"main": "not json", "bak": '{"at": 7, "id": "abc"}', "ask": [["abc", 7], ["abc", 8]]},
		{"ask": [["abc", -1], ["", -1]]},
	]
	var res: Array = []
	for c: Dictionary in cases:
		var path := _put("bonus", _bytes(c, "main"), _bytes(c, "bak"))
		var got: Array = []
		for a: Array in c.ask:
			got.append(Api.call("bonus_seen", a[0], a[1], path))
		_drop(path)
		var row := c.duplicate()
		row["bonus_seen"] = got
		res.append(row)
	return res


## keep_recovery's bytes (write_json: tab-indented, keys sorted; a second write leaves the first as .bak).
func _keep_recovery() -> Array:
	var cases := [["ABCD-EFGH-JKLM", "0123456789abcdef0123456789abcdef"], ["ÄÖ \"q\" \\ é/€", "x/y"], ["", ""],
		["A\nB\u2028C", "tab\there"]]
	var res: Array = []
	var path := FILE % "keep"
	_drop(path)
	for c: Array in cases:
		var ok: bool = Api.call("keep_recovery", c[0], c[1], path)
		res.append({"code": c[0], "id": c[1], "ok": ok, "text": FileAccess.get_file_as_string(path),
			"bak": FileAccess.get_file_as_string(path + ".bak") if FileAccess.file_exists(path + ".bak") else null})
	Api.call("drop_recovery", path)
	for q: String in [path, path + ".bak", path + ".tmp"]:
		if FileAccess.file_exists(q):
			_fail("drop_recovery left " + q)
	return res
