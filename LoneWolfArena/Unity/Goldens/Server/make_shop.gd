extends SceneTree
## Goldens of the server lane's STEP 2b (WolfArena.Server: ServerApi's shop and payouts): what scripts/server_api.gd
## at the pin gives for BUY COINS (clean_order, the orders kept on the phone), the fees, WITHDRAW's UPI ID and
## TRANSACTIONS (tx_items and its helpers), written by the real Godot 4.7.2 from the game's own code (PLAN 3.5). The
## C# port must give the same values and bytes. Run it from the worktree's Godot game, with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/server/xdg godot --headless --path <worktree>/LoneWolfArena \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Server/make_shop.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Server
## It writes and deletes user://shop_golden_*.json (with their .bak and .tmp) to read and write the orders' file
## through the game's own functions, so it refuses to start (exit 2) without that user folder of its own (as
## make_server.gd). The game's scripts are loaded at run time (a -s script is compiled before the autoloads exist).
## Nothing here talks to a server: no request is sent.
## It writes shop.json into the folder given (naming the pin):
##   clean_upi         a typed UPI ID (strip_edges, to_lower, one "@", the letters each side may have, 60 at most).
##   clean_order       /v1/buy's answer as it reaches buy (JSON.parse: every number a float) and the ticks.
##   clean_orders      the orders' list as read from the file (floats), and the clock (unix ms).
##   kept_orders       files of user:// read by kept_orders(now_ms) (read_json: the file, else its .bak): Godot's
##                     own v2 file, 1.12's single-order file of today (its "day" is the case's "<TODAY>",
##                     replaced by Time.get_date_string_from_system() before the file is written: "today" is that
##                     date) and of another day, a file that is not JSON next to a good .bak, a byte order mark.
##   keep_order        the bytes keep_order and mark_order leave, over a run of orders: 12 kept (the newest
##                     ORDERS_MAX stay), one kept again, states marked; with the clock at each keep_order (its
##                     "at": Cloud.unix_ms(), the only output that differs from one run to the next), the step
##                     whose bytes the .bak holds, and what last_order and open_orders say after each step.
##   fees              fees, fee_choices, create_fees and pick_fee in each settings state; pack_of likewise.
##   clean_reason, no_wd_state, cut_words, tx_words, clean_tx_order, clean_withdrawal   on odd inputs.
##   tx_items          /v1/tx's rows and orders (floats, as the server's answer reaches fetch_tx) and the orders
##                     kept here (clean_orders' rows: ints), then on each result: tx_filter for every chip,
##                     tx_parts and tx_reason for every item; tx_status for the states. Two pages are past 16
##                     items, where Godot's sort_custom is an introsort, not stable: the account's first "bonus"
##                     and "start" rows share one time (the server writes both at the account's creation and lists
##                     bonus first), and the unpaid orders /v1/tx adds after the rows make the page long.
## Not here: the inputs Godot stops on with a script error (int() of null, an array or a dictionary; String() of
## anything but a String: clean_order's pack and inr, kept_orders' 1.12 "day"). The C# port does not stop there
## (WolfArena.Server: Tools/ported_from/server.txt).

const PIN := "19eeff1"
const GODOT := "4.7.2"
const FILE := "user://shop_golden_%s.json"
const OID := "WA0123456789ABCDEF01234567"
const OID_A := "WA00000000000000000000000A"
const OID_B := "WA00000000000000000000000B"

var out := ""
var fails := 0
var Api: GDScript           # scripts/server_api.gd


func _initialize() -> void:
	# The game's autoloads are made but not yet in the tree: taken out, they never start (nothing here needs them),
	# so no request can leave and nothing of the game reads or writes the user folder.
	for n: Node in root.get_children():
		root.remove_child(n)
		n.free()
	var why := _not_own_user_folder()
	if why != "":
		printerr("[make_shop] %s; run it with XDG_DATA_HOME=<scratch>/server/xdg (it writes and deletes user://shop_golden_*.json)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not String(args[0]).is_absolute_path():
		printerr("[make_shop] usage: godot --headless --path <game> -s make_shop.gd -- <absolute output folder>")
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
	data["clean_upi"] = _clean_upi()
	data["clean_order"] = _clean_order()
	data["clean_orders"] = _clean_orders()
	data["kept_orders"] = _kept_orders()
	data["keep_order"] = _keep_order()
	data["fees"] = _fees()
	data["pack_of"] = _pack_of()
	data["clean_reason"] = _clean_reason()
	data["no_wd_state"] = _no_wd_state()
	data["cut_words"] = _cut_words()
	data["tx_words"] = _tx_words()
	data["clean_tx_order"] = _clean_tx_order()
	data["clean_withdrawal"] = _clean_withdrawal()
	data["tx_items"] = _tx_items()
	data["tx_status"] = _tx_status()
	data["tx_reason"] = _tx_reason()
	_write("shop.json", data)
	print("[make_shop] %s: %s" % [out, "done" if fails == 0 else "%d FAILURES" % fails])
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
	printerr("[make_shop] FAIL " + what)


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


## A fresh client (not in the tree: no request is ever sent here) whose orders are kept in `path`.
func _api(path: String) -> Node:
	var api: Node = Api.new()
	api.set("order_path", path)
	return api


# ---------------------------------------------------------------- WITHDRAW's UPI ID

func _clean_upi() -> Array:
	var res: Array = []
	for typed: String in [" Name.1@okBank ", "name", "a@b@c", "x@bank", "ab@b1", "a b@bank", "ab@cd", "a@cd", "ab@c", "", "@",
			"ab@", "@bank", "AB@CD", "a.b-c_d@ybl", "ab@okaxis ", "\tab@okicici\n", "a".repeat(57) + "@ok", "a".repeat(58) + "@ok",
			"ab@ok bank", "ab@ok.bank", "ab@ökbank", "öb@okbank", "İİ@OKBANK", "ab@OKKbank", "ab@bb", "a_b@xy", "12@xy", "ab@xy1",
			" ab@xy", "ab@xy ", "ab@@xy", "ab@xy@", "x.y@upi", "..@xy", "-_@xy", "ab@😀x", "😀b@xy", "ab@ＸＹ", "Ab@Xy",
			"name@bank", "wolf.player.with.a.long.name.for.payouts.2026@okbank", "\n\nab@xy\r\n", "a\u0001b@xy", "ab\u007f@xy",
			"ab@x́y", "ſb@xy", "ab@ſt"]:
		res.append({"in": typed, "out": Api.call("clean_upi", typed)})
	return res


# ---------------------------------------------------------------- BUY COINS: an order

func _clean_order() -> Array:
	var cases := [
		['{"ok": true, "oid": "WA0123456789ABCDEF01234567", "pack": "p10", "coins": 10, "inr": "10.00", "ttl": 180, "qr_svg": "PHN2Zz4=", "pay_url": "upi://pay?pa=wolf@okbank"}', 0],
		['{"ok": true, "oid": "WA76543210FEDCBA9876543210", "pack": "p50", "coins": 50, "inr": "50.50", "ttl": 180}', 0],
		['{"ok": true, "oid": "%s", "pack": "p100", "coins": 100, "inr": "100.00", "qr_svg": "PHN2Zz4=", "ttl": 180, "pay_url": "https://tranzupi.com/pay/x"}' % OID, 123456],
		['{"oid": "%s", "ttl": 99999}' % OID, 0],
		['{"oid": "WA1"}', 0],
		['{"oid": "%s"}' % OID, 5000],
		['{"oid": "%s", "ttl": -5}' % OID, 7],
		['{"oid": "%s", "ttl": 2.7}' % OID, 0],
		['{"oid": "%s", "ttl": "45"}' % OID, 0],
		['{"oid": "%s", "ttl": "45.9abc"}' % OID, 0],
		['{"oid": "%s", "ttl": true}' % OID, 0],
		['{"oid": "%s", "ttl": false}' % OID, 1000],
		['{"oid": "%s", "ttl": 900}' % OID, 0],
		['{"oid": "%s", "ttl": 901}' % OID, 0],
		['{"oid": "%s", "ttl": 0}' % OID, 0],
		['{"oid": "%s", "ttl": 1e300}' % OID, 0],
		['{"oid": "%s", "ttl": -1e300}' % OID, 0],
		['{"oid": "%s", "coins": "12abc", "pack": "", "inr": ""}' % OID, 0],
		['{"oid": "%s", "coins": 2.9}' % OID, 0],
		['{"oid": "%s", "coins": -3.9}' % OID, 0],
		['{"oid": "%s", "coins": true}' % OID, 0],
		['{"oid": "wa0123456789ABCDEF01234567"}', 0],
		['{"oid": "%sX"}' % OID, 0],
		['{"oid": "WA012345678901234567890123"}', 0],
		['{"oid": 5}', 0],
		['{"oid": null}', 0],
		['{"oid": ["%s"]}' % OID, 0],
		['{}', 0],
		['{"oid": "%s", "qr_svg": 5, "pay_url": null}' % OID, 0],
		['{"oid": "%s", "qr_svg": ["x"], "pay_url": {"a": 1}}' % OID, 0],
		['{"oid": "%s", "pack": "p\\u00e9 \\"q\\" \\\\ \\n", "inr": "  10.50 ", "pay_url": ""}' % OID, 0],
		['{"oid": "WA\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9\\u00e9"}', 0],
		['{"oid": "WA\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00"}', 0],
		['{"oid": "WA\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00"}', 0],
		['{"oid": "%s", "ttl": 180}' % OID, 9007199254000000],
	]
	var res: Array = []
	for c: Array in cases:
		var r: Dictionary = Api.call("clean_order", _val(c[0], false), c[1])
		res.append({"in": c[0], "ticks": c[1], "out": JSON.stringify(r)})
	return res


# ---------------------------------------------------------------- the orders kept on this phone

func _clean_orders() -> Array:
	var now := 1796484327693
	var day := 24 * 3600 * 1000
	var o := '{"oid": "%s", "coins": 10, "inr": "10.00", "pack": "p10", "at": %d, "state": "pending"}'
	var twelve: Array = []
	for i in 12:
		twelve.append(o % ["WA%024d" % i, now - 1000 * (12 - i)])
	var cases := [
		["[]", now],
		["[%s, %s]" % [o % [OID_A, now - 1000], o % [OID_B, now - 500]], now],
		["[%s, %s]" % [o % [OID_A, now - day - 1], o % [OID_B, now - day]], now],
		["[%s, %s]" % [o % [OID_A, now + 600001], o % [OID_B, now + 600000]], now],
		['[{"oid": "%s"}]' % OID_A, now],
		['[{"oid": "%s", "at": "%d"}]' % [OID_A, now], now],
		['[{"oid": "%s", "at": true}]' % OID_A, 500],
		['[{"oid": 5, "at": %d}, {"oid": null, "at": %d}, "x", 7, null, [1], {"at": %d}]' % [now, now, now], now],
		['[{"oid": "%s", "at": %d, "coins": "12abc"}, {"oid": "%s", "at": %d, "coins": true}, {"oid": "%s", "at": %d, "coins": 2.9}]' % [OID_A, now, OID_B, now - 1, OID, now - 2], now],
		['[{"oid": "%s", "at": %d, "inr": 10, "pack": 7.5}, {"oid": "%s", "at": %d, "inr": null, "pack": [1, "a"]}, {"oid": "%s", "at": %d, "inr": {"a": 1}, "pack": true}]' % [OID_A, now, OID_B, now - 1, OID, now - 2], now],
		['[{"oid": "%s", "at": %d, "state": 5}, {"oid": "%s", "at": %d, "state": "paid"}, {"oid": "%s", "at": %d, "state": ""}]' % [OID_A, now, OID_B, now - 1, OID, now - 2], now],
		["[%s]" % ", ".join(twelve), now],
		["[%s, %s, %s]" % [o % [OID_A, now - 5], o % [OID_B, now - 5], o % [OID, now - 5]], now],
		['[{"oid": "%s", "at": 1796484327692.75}]' % OID_A, now],
		['[{"oid": "%s", "at": -5}]' % OID_A, 10],
		['[{"oid": "%s", "at": 0}]' % OID_A, 0],
		['[{"oid": "", "at": %d, "coins": 1}]' % now, now],
		['[{"oid": "%s", "at": %d, "coins": 1, "extra": [1, 2], "utr": "U1"}]' % [OID_A, now], now],
	]
	var res: Array = []
	for c: Array in cases:
		res.append({"in": c[0], "now": c[1], "out": JSON.stringify(Api.call("clean_orders", _val(c[0], false), c[1]))})
	return res


## A file of user:// with these bytes (null: none), its .bak (null: none).
func _put(name: String, main: Variant, bak: Variant) -> String:
	var path := FILE % name
	_drop(path)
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


## The cases' file texts: "main" and "bak" as text (UTF-8, "<TODAY>" replaced by today's date), or "main_hex" for
## bytes a text cannot hold.
func _bytes(c: Dictionary, key: String, today: String) -> Variant:
	if c.has(key + "_hex"):
		return String(c[key + "_hex"]).hex_decode()
	if c.has(key):
		return String(c[key]).replace("<TODAY>", today).to_utf8_buffer()
	return null


func _kept_orders() -> Dictionary:
	var today := Time.get_date_string_from_system()
	var now := 1796484327693
	var v2 := '{\n\t"orders": [\n\t\t{\n\t\t\t"at": 1796484327699,\n\t\t\t"coins": 50,\n\t\t\t"inr": "50.50",\n\t\t\t"oid": "WA76543210FEDCBA9876543210",\n\t\t\t"pack": "p50",\n\t\t\t"state": "pending"\n\t\t},\n\t\t{\n\t\t\t"at": 1796484327693,\n\t\t\t"coins": 10,\n\t\t\t"inr": "10.00",\n\t\t\t"oid": "WA0123456789ABCDEF01234567",\n\t\t\t"pack": "p10",\n\t\t\t"state": "paid"\n\t\t}\n\t],\n\t"v": 2\n}'
	var one := '{"oid": "%s", "coins": 100, "inr": "100.00", "pack": "p100", "at": %d, "state": "pending"}' % [OID_A, now - 1000]
	var cases := [
		{"main": v2, "now": [now, now + 24 * 3600 * 1000, now + 24 * 3600 * 1000 + 1, now + 24 * 3600 * 1000 + 7, now - 600000, now - 600001, now - 599994]},
		{"main": '{"oid": "%s", "coins": 100, "inr": "100.00", "pack": "p100", "day": "<TODAY>"}' % OID_A, "now": [now, 5]},
		{"main": '{"oid": "%s", "coins": 100, "inr": "100.00", "pack": "p100", "day": "2025-01-01"}' % OID_A, "now": [now]},
		{"main": '{"oid": "%s", "day": "<TODAY>"}' % OID_A, "now": [now]},
		{"main": '{"oid": "%s", "coins": "7", "inr": 10.5, "pack": 3, "day": "<TODAY>", "state": "paid"}' % OID_A, "now": [now]},
		{"main": '{"oid": 5, "day": "<TODAY>"}', "now": [now]},
		{"main": '{"oid": "%s"}' % OID_A, "now": [now]},
		{"main": '{"v": 2, "orders": "x", "oid": "%s", "day": "<TODAY>"}' % OID_A, "now": [now]},
		{"main": '{"v": 2, "orders": [%s], "oid": "%s", "day": "<TODAY>"}' % [one, OID_B], "now": [now]},
		{"main": '{"v": 2, "orders": {"a": %s}}' % one, "now": [now]},
		{"main": '{"orders": [%s]}' % one, "now": [now]},
		{"main": '{"v": 3, "orders": [%s], "later": {"by": "a later version"}}' % one, "now": [now]},
		{"main": '{"v": 2, "orders": []}', "now": [now]},
		{"main": "not json", "bak": '{"v": 2, "orders": [%s]}' % one, "now": [now]},
		{"main": "[1, 2]", "bak": '{"v": 2, "orders": [%s]}' % one, "now": [now]},
		{"main": "", "bak": "nope", "now": [now]},
		{"bak": '{"v": 2, "orders": [%s]}' % one, "now": [now]},
		{"main_hex": "efbbbf" + ('{"v": 2, "orders": [%s]}' % one).to_utf8_buffer().hex_encode(), "now": [now]},
		{"now": [now]},
	]
	var res: Array = []
	for c: Dictionary in cases:
		var path := _put("kept", _bytes(c, "main", today), _bytes(c, "bak", today))
		var api := _api(path)
		var got: Array = []
		for n: int in c.now:
			got.append(JSON.stringify(api.call("kept_orders", n)))
		api.free()
		_drop(path)
		var row := c.duplicate()
		row["kept_orders"] = got
		res.append(row)
	return {"today": today, "cases": res}


## keep_order and mark_order over a run of orders: after each step the file's bytes, which earlier step's bytes its
## .bak holds, what last_order and open_orders say, and the clock keep_order took ("at").
func _keep_order() -> Dictionary:
	var path := FILE % "keep"
	_drop(path)
	var api := _api(path)
	var steps: Array = []
	var ops: Array = []
	for i in 12:
		ops.append(["keep", {"oid": "WA%024d" % i, "coins": 10 * (i + 1), "inr": "%d.00" % (10 * (i + 1)), "pack": "p%d" % (10 * (i + 1))}])
	ops.append(["keep", {"oid": "WA%024d" % 5, "coins": 60, "inr": "60.00", "pack": "p60"}])
	ops.append(["mark", "WA%024d" % 11, "paid"])
	ops.append(["mark", "WA%024d" % 11, "paid"])
	ops.append(["mark", "WA%024d" % 3, "expired"])
	ops.append(["mark", "WA%024d" % 0, "failed"])
	ops.append(["mark", "WA%024d" % 4, "odd"])
	ops.append(["keep", {"oid": "WAé\"q\"\\/%020d" % 7, "coins": 5, "inr": "4.50", "pack": "pé €\n"}])
	ops.append(["mark", "nope", "paid"])
	for op: Array in ops:
		var step := {"op": op[0]}
		if op[0] == "keep":
			step["order"] = op[1]
			var before := Time.get_ticks_msec()
			api.call("keep_order", op[1])
			var kept: Array = api.call("kept_orders")
			step["at"] = int((kept[0] as Dictionary).at) if not kept.is_empty() else -1
			while Time.get_ticks_msec() < before + 3:
				OS.delay_msec(1)             # (each order its own millisecond: kept newest first)
		else:
			step["oid"] = op[1]
			step["state"] = op[2]
			api.call("mark_order", op[1], op[2])
		step["text"] = FileAccess.get_file_as_string(path) if FileAccess.file_exists(path) else null
		# The .bak: the file as an earlier step left it (write_json renames the old file): that step's index (the
		# latest with those bytes), -1 for none.
		step["bak"] = -1
		if FileAccess.file_exists(path + ".bak"):
			var bak := FileAccess.get_file_as_string(path + ".bak")
			step["bak"] = -2
			for i in range(steps.size() - 1, -1, -1):
				if steps[i].text == bak:
					step["bak"] = i
					break
			if int(step.bak) == -2:
				_fail("keep_order's .bak is no file an earlier step left")
		step["tmp"] = FileAccess.file_exists(path + ".tmp")
		step["last_order"] = JSON.stringify(api.call("last_order"))
		step["open_orders"] = JSON.stringify(api.call("open_orders"))
		steps.append(step)
	api.call("drop_order")
	for q: String in [path, path + ".bak", path + ".tmp"]:
		if FileAccess.file_exists(q):
			_fail("drop_order left " + q)
	api.free()
	var ats: Array = []
	for s: Dictionary in steps:
		if s.op == "keep":
			ats.append(s.at)
	for i in range(1, ats.size()):
		if int(ats[i]) <= int(ats[i - 1]):
			_fail("keep_order's clock did not move on: " + str(ats))
	return {"path": path, "steps": steps}


# ---------------------------------------------------------------- the fees and the packs

func _fees() -> Array:
	var cfgs := ["{}", '{"fees": [25, 15, 100]}', '{"fees": [40]}', '{"fees": [25, 50]}', '{"fees": [5, 10, 20, 30, 40, 50, 60, 70]}']
	var asks := [0, 5, 7, 10, 15, 20, 25, 40, 50, 100, -1, 1000000]
	var res: Array = []
	for text: String in cfgs:
		var api := _api(FILE % "fees")
		api.call("set_cfg", Api.call("clean_cfg", _val(text, false)))
		res.append(_fee_row(api, text, asks))
		api.free()
	# a settings Dictionary with no fees at all (set_cfg takes what it is given; clean_cfg never leaves them empty)
	var bare := _api(FILE % "fees")
	var c: Dictionary = Api.call("default_cfg")
	c["fees"] = []
	bare.call("set_cfg", c)
	res.append(_fee_row(bare, "empty", asks))
	bare.free()
	return res


func _fee_row(api: Node, cfg: String, asks: Array) -> Dictionary:
	var picks: Array = []
	for f: int in asks:
		picks.append([f, api.call("pick_fee", f)])
	return {"cfg": cfg, "fees": JSON.stringify(api.call("fees")), "fee_choices": JSON.stringify(api.call("fee_choices")),
		"create_fees_paid": JSON.stringify(api.call("create_fees", true)), "create_fees_free": JSON.stringify(api.call("create_fees", false)),
		"pick_fee": picks}


func _pack_of() -> Array:
	var cfgs := ["{}", '{"packs": [{"id": "p25", "coins": 25, "inr": 25}]}', '{"packs": [{"id": "p_1", "coins": 120, "inr": "12.50"}, {"id": "big-2", "coins": 1000, "inr": 99}]}']
	var res: Array = []
	for text: String in cfgs:
		var api := _api(FILE % "packs")
		api.call("set_cfg", Api.call("clean_cfg", _val(text, false)))
		var got: Array = []
		for id: String in ["p10", "p25", "p100", "p500", "", "P10", "p_1", "big-2", "p10 "]:
			got.append([id, JSON.stringify(api.call("pack_of", id))])
		res.append({"cfg": text, "pack_of": got})
		api.free()
	return res


# ---------------------------------------------------------------- TRANSACTIONS' helpers

func _clean_reason() -> Array:
	var res: Array = []
	for text: String in ['"Prize won: Friday Brawl"', '"  a\\nb\\tc  "', '"a\\u0001b\\u001fc\\u007fd\\u0080e"', '"%s"' % ("y".repeat(100)),
			'"Prize:\\n<b>x</b>%s"' % "y".repeat(100), '"%s"' % ("é".repeat(70)), '"%s"' % ("😀".repeat(70)), '"\\u2028x\\u2029"',
			'"\\u00a0x\\u00a0"', '""', '"   "', '5', '5.5', 'null', 'true', '["a"]', '{"a": "b"}', '"WA0123456789ABCDEF01234567"',
			'"%s 😀"' % ("x".repeat(62)), '"\\r\\n x \\r\\n"']:
		res.append({"in": text, "out": Api.call("clean_reason", _val(text, false))})
	return res


func _no_wd_state() -> Array:
	var res: Array = []
	for r: String in ["Withdrawal to x@y (requested)", "Withdrawal to x@y (PAID)", "Withdrawal to x@y (Rejected)", "Withdrawal to x@y",
			"(paid)", " (paid)", "x (paid) ", "x(paid)", "x  (paid)", "Refund: Night Duel (paid)", "x (paid) (requested)", "",
			"x (PAİD)", "x (odd)", "x (requested)  ", "  y (rejected)", "é😀 (paid)", "😀😀 (paid)", "x (Kaid)"]:
		res.append({"in": r, "out": Api.call("no_wd_state", r)})
	return res


func _cut_words() -> Array:
	var res: Array = []
	var cases := [["abc def ghi", 8], ["abc defghi", 8], ["abcdefghijk", 8], ["abc def", 8], ["abc de, fghij", 9], ["abc de: fghij", 9],
		["", 0], ["", 5], ["abc", 0], ["abc", 1], ["abc", 2], ["abc", 3], ["a b", 2], ["ab cd", 3], [" abcdef", 4], ["abc ·def", 6],
		["abc - - def", 9], ["abc;;; def", 8], ["abcd ef", 6], ["a bcdefgh", 6], ["abcdefgh ij", 10], ["😀😀😀 😀😀😀", 5], ["éé éé éé", 6],
		["abc def ghi", -3], ["x" + " ".repeat(10) + "y", 6], ["Refund: " + "Friday night brawl ".repeat(12), 160]]
	for c: Array in cases:
		res.append({"in": c[0], "most": c[1], "out": Api.call("cut_words", c[0], c[1])})
	return res


func _tx_words() -> Array:
	var upi := "wolf.player.with.a.long.name.for.payouts.2026@okbank"
	var long_why := "Refund: " + "Friday night brawl ".repeat(12)
	var res: Array = []
	var cases := [
		['"Withdrawal to %s (requested)"' % upi, true], ['"Withdrawal to %s (PAID)"' % upi, true], ['"%s"' % long_why, false],
		['"Refund: Night Duel (paid)"', false], ['"Refund: Night Duel (paid)"', true], ['"a\\nb (paid)"', true], ['5', true], ['null', false],
		['"%s (requested)"' % "w".repeat(170), true], ['"%s"' % "z".repeat(400), false], ['"  x\\u0085y\\u2028z  "', false]]
	for c: Array in cases:
		res.append({"in": c[0], "withdrawal": c[1], "out": Api.call("tx_words", _val(c[0], false), c[1])})
	return res


func _clean_tx_order() -> Array:
	var res: Array = []
	for text: String in [
			'{"oid": "%s", "inr": "100.00", "utr": "412345678901", "state": "paid", "pack": "p100"}' % OID_A,
			'{"oid": "%s", "inr": 500, "coins": 500, "state": "pending", "utr": "", "created": 1764799999950}' % OID_B,
			'{"oid": "%s", "inr": "10.50", "coins": 10.9, "state": "PAID", "created": 1.5}' % OID_A,
			'{"oid": "%s", "inr": "abc", "coins": "10", "state": "", "created": "5"}' % OID_A,
			'{"oid": "", "inr": "10.00"}', '{"inr": "10.00"}', '{"oid": 5}', '{"oid": "  \\n  "}', '"x"', 'null', '[1]',
			'{"oid": "%s", "rules": "%s"}' % [OID_A, "r".repeat(310)], '{"oid": "%s", "rules": 5, "state": 5, "utr": null, "pack": ["p"]}' % OID_A,
			'{"oid": "  %s\\n", "state": " Expired ", "inr": 10.004}' % OID_A, '{"oid": "%s", "inr": null, "coins": null, "created": null}' % OID_A]:
		res.append({"in": text, "out": JSON.stringify(Api.call("clean_tx_order", _val(text, false)))})
	return res


func _clean_withdrawal() -> Array:
	var res: Array = []
	for text: String in ['{"upi": "x@y", "state": "requested", "note": ""}', '{"upi": "a@okbank", "state": "REJECTED", "note": "Name does not match\\nthe UPI ID"}',
			'{"upi": 5, "state": "odd", "note": 7}', '{}', '"x"', 'null', '{"state": "paid", "note": "%s"}' % "n".repeat(200),
			'{"upi": "  A@B  ", "state": " Paid ", "note": "  UTR 1  "}', '{"upi": null, "state": null, "note": null}']:
		res.append({"in": text, "out": JSON.stringify(Api.call("clean_withdrawal", _val(text, false)))})
	return res


# ---------------------------------------------------------------- TRANSACTIONS: tx_items and its chips

func _tx_items() -> Array:
	var now := 1764800000000
	var upi := "wolf.player.with.a.long.name.for.payouts.2026@okbank"
	var long_why := "Refund: " + "Friday night brawl ".repeat(12)
	var old_id := "0".repeat(32)
	var cases := [
		# ui3_unit.gd _tx_items
		{"rows": ('[{"at": %d, "kind": "fee", "d": -20, "pd": 0, "ref": "t1", "reason": "Entry fee: Friday Brawl", "order": null},'
			+ ' {"at": %d, "kind": "prize", "d": 40, "pd": 0, "w": 40, "ref": "t1", "reason": "Prize won: Friday Brawl", "order": null, "withdrawal": null},'
			+ ' {"at": %d, "kind": "buy", "d": 0, "pd": 100, "ref": "%s", "reason": "Coins bought (UPI ₹100.00)",'
			+ ' "order": {"oid": "%s", "inr": "100.00", "utr": "412345678901", "state": "paid", "pack": "p100"}},'
			+ ' {"at": %d, "kind": "withdraw", "d": -100, "pd": 0, "w": -100, "ref": "w1", "reason": "Withdrawal to x@y (requested)", "order": null,'
			+ ' "withdrawal": {"upi": "x@y", "state": "requested", "note": ""}},'
			+ ' {"at": %d, "kind": "test", "d": 1000, "pd": 0, "ref": "", "reason": "Test coins (team code)", "order": null}, {"kind": "fee"}, "junk"]')
			% [now - 1000, now - 500, now - 3000, OID_A, OID_A, now - 200, now - 100],
		"orders": ('[{"oid": "%s", "inr": "100.00", "coins": 100, "state": "paid", "utr": "412345678901", "created": %d},'
			+ ' {"oid": "%s", "inr": 500, "coins": 500, "state": "pending", "utr": "", "created": %d},'
			+ ' {"oid": "WA0000000000000000000000EX", "inr": "10.00", "coins": 10, "state": "expired", "utr": "", "created": %d}]')
			% [OID_A, now - 3100, OID_B, now - 50, now - 9000],
		"local": ('[{"oid": "WA00000000000000000000LOCL", "coins": 10, "inr": "10.00", "pack": "p10", "at": %d, "state": "pending"},'
			+ ' {"oid": "%s", "coins": 500, "inr": "500.00", "pack": "p500", "at": %d, "state": "pending"}]') % [now - 8000, OID_B, now - 60]},
		# ui3_unit.gd _tx_words
		{"rows": ('[{"at": 3, "kind": "withdraw", "d": -100, "w": -100, "ref": "w9", "reason": "Withdrawal to %s (requested)", "withdrawal": {"upi": "%s", "state": "requested", "note": ""}},'
			+ ' {"at": 2, "kind": "withdraw", "d": -100, "w": -100, "ref": "w8", "reason": "Withdrawal to %s (PAID)", "withdrawal": {"upi": "%s", "state": "paid", "note": ""}},'
			+ ' {"at": 1, "kind": "refund", "d": 20, "w": 0, "ref": "t9", "reason": "%s", "order": null},'
			+ ' {"at": 0, "kind": "refund", "d": 20, "w": 0, "ref": "t8", "reason": "Refund: Night Duel (paid)", "order": null}]') % [upi, upi, upi, upi, long_why],
		"orders": "[]", "local": "[]"},
		# ui3_unit.gd _tx_withdrawals
		{"rows": ('[{"at": 50, "kind": "withdraw", "d": -100, "w": -100, "ref": "w1", "reason": "Withdrawal to a@okbank (paid)", "withdrawal": {"upi": "a@okbank", "state": "paid", "note": "UTR 412345678901"}},'
			+ ' {"at": 40, "kind": "withdraw_back", "d": 100, "w": 100, "ref": "w2", "reason": "Withdrawal rejected: Name does not match", "withdrawal": {"upi": "a@okbank", "state": "rejected", "note": "Name does not match"}},'
			+ ' {"at": 30, "kind": "withdraw", "d": -100, "w": -100, "ref": "w2", "reason": "Withdrawal to a@okbank (rejected)", "withdrawal": {"upi": "a@okbank", "state": "REJECTED", "note": "Name does not match\\nthe UPI ID%s"}},'
			+ ' {"at": 20, "kind": "withdraw", "d": -100, "w": -100, "ref": "w3", "reason": "Withdrawal to a@okbank (requested)", "withdrawal": {"upi": "a@okbank", "state": "requested", "note": ""}},'
			+ ' {"at": 15, "kind": "withdraw", "d": -100, "w": -500, "ref": "w4", "reason": "", "withdrawal": {"upi": 5, "state": "odd", "note": 7}},'
			+ ' {"at": 10, "kind": "bonus", "d": 10, "w": 0, "ref": "", "reason": "Welcome bonus", "withdrawal": null, "order": null},'
			+ ' {"at": 5, "kind": "fee", "d": -20, "w": -5, "ref": "t1", "reason": "Entry fee: X", "withdrawal": "junk"}]') % "x".repeat(300),
		"orders": "[]", "local": "[]"},
		# ui3_unit.gd _tx_added
		{"rows": ('[{"at": 50, "kind": "bonus", "d": -10, "w": 0, "ref": "%s", "reason": "Welcome bonus taken back (one per player)", "withdrawal": null, "order": null},'
			+ ' {"at": 40, "kind": "recover_in", "d": 10, "w": 0, "ref": "%s", "reason": "Coins moved from your old phone", "withdrawal": null, "order": null},'
			+ ' {"at": 30, "kind": "admin_bonus", "d": -5, "w": 0, "ref": "", "reason": "Bonus: correction", "withdrawal": null, "order": null},'
			+ ' {"at": 20, "kind": "admin_bonus", "d": 5, "w": 0, "ref": "", "reason": "Bonus: festival", "withdrawal": null, "order": null},'
			+ ' {"at": 10, "kind": "bonus", "d": 10, "w": 0, "ref": "", "reason": "Welcome bonus", "withdrawal": null, "order": null},'
			+ ' {"at": 5, "kind": "buy", "d": 100, "w": 0, "ref": "%s", "reason": "Coins bought (UPI ₹100.00)", "order": {"oid": "%s", "inr": "100.00", "utr": "412345678901", "state": "paid", "pack": "p100"}}]')
			% [old_id, old_id, OID_A, OID_A],
		"orders": "[]", "local": "[]"},
		# bonuses that added nothing (d 0; pd 0) are not under ADDED, one of pd 3 is; a "test" row is, whatever its d
		{"rows": ('[{"at": 9, "kind": "bonus", "d": 0, "w": 0, "ref": "", "reason": "Welcome bonus (none left)", "withdrawal": null, "order": null},'
			+ ' {"at": 8, "kind": "admin_bonus", "d": 0, "pd": 0, "w": 0, "ref": "", "reason": "", "withdrawal": null, "order": null},'
			+ ' {"at": 7, "kind": "admin_bonus", "d": 0, "pd": 3, "w": 0, "ref": "", "reason": "Bonus: three", "withdrawal": null, "order": null},'
			+ ' {"at": 6, "kind": "bonus", "d": 1, "w": 0, "ref": "", "reason": "Bonus: one", "withdrawal": null, "order": null},'
			+ ' {"at": 5, "kind": "test", "d": 0, "w": 0, "ref": "", "reason": "Test coins: none", "withdrawal": null, "order": null}]'),
		"orders": "[]", "local": "[]"},
		# odd rows: no d (pd only), d as text, w past d, w as text, at as text, a kind in capitals, a buy by its ref, the same time twice
		{"rows": ('[{"at": 9, "kind": "BUY", "d": 0, "pd": 50, "ref": "%s", "reason": ""}, {"at": 9, "kind": "Fee", "d": "-5", "pd": -5, "w": 2.7, "ref": "t2", "reason": "x"},'
			+ ' {"at": "8", "kind": "prize", "d": 2.9, "w": 99, "ref": "t3"}, {"at": 7.9, "kind": "daily", "d": -3, "w": "-1"}, {"at": 6, "pd": 4, "kind": 5, "ref": 7, "reason": 8},'
			+ ' {"at": 5, "d": true}, {"at": 4, "d": 0, "w": -7}, {"at": 3, "d": -9223372036854775807, "w": -9223372036854775807, "kind": "admin"},'
			+ ' {"at": 9, "kind": "gift", "d": 5, "w": 0, "ref": "p", "reason": "Gift from P", "order": {"oid": "%s", "inr": 1, "state": "paid"}}]') % [OID_A, OID_B],
		"orders": ('[{"oid": "%s", "inr": "50.00", "coins": 50, "state": "pending", "created": 99}, {"oid": "%s", "inr": "9.00", "coins": 9, "state": "paid", "created": 98},'
			+ ' {"oid": "%s", "inr": "1.50", "coins": 1, "state": "FAILED", "created": 9}, {"oid": "%s", "inr": "1.50", "coins": 1, "state": "", "created": "9"},'
			+ ' {"oid": "", "coins": 3}, "x", {"oid": "%s", "coins": 2, "created": 9}]') % [OID_A, OID_B, OID, "WA" + "1".repeat(24), OID],
		"local": ('[{"oid": "%s", "coins": 50, "inr": "50.00", "pack": "p50", "at": 1, "state": "pending"}, {"oid": "WA%024d", "coins": 7, "inr": "7.00", "pack": "p7", "at": 9, "state": "paid"},'
			+ ' {"oid": "WA%024d", "coins": 8, "inr": "", "pack": "", "at": 9, "state": "expired"}]') % [OID_A, 7, 8]},
		# no rows, no orders: only the orders kept here; not lists at all
		{"rows": "[]", "orders": "[]", "local": '[{"oid": "%s", "coins": 10, "inr": "10.00", "pack": "p10", "at": 5, "state": "pending"}]' % OID_A},
		{"rows": "null", "orders": '{"a": 1}', "local": "[]"},
		{"rows": '{"at": 1, "d": 5}', "orders": '"x"', "local": "[]"},
		{"rows": "[]", "orders": "[]", "local": "[]"},
		_long_page(now, 1, 14, false),
		_long_page(now, 10, 30, true),
	]
	var res: Array = []
	for c: Dictionary in cases:
		var items: Array = Api.call("tx_items", _val(c.rows, false), _val(c.orders, false), _val(c.local, true))
		var filters := {}
		for f: String in ["all", "added", "matches", "withdrawals", "odd", ""]:
			filters[f] = JSON.stringify(Api.call("tx_filter", items, f))
		var parts: Array = []
		var reasons: Array = []
		for e: Dictionary in items:
			parts.append(Api.call("tx_parts", e))
			reasons.append(Api.call("tx_reason", e))
		var row := c.duplicate()
		row["out"] = JSON.stringify(items)
		row["tx_filter"] = filters
		row["tx_parts"] = JSON.stringify(parts)
		row["tx_reason"] = reasons
		res.append(row)
	return res


## A /v1/tx page past 16 items, as an account's first days make it: `days` "daily" rows (one a day, newest first),
## then the "bonus" and "start" rows of the account's creation at one time (accounts.js writes both with its
## `created`; /v1/tx lists the newest row first: bonus, then start), and `unpaid` orders the server lists after the
## rows (ORDERS_SQL: newest first, a minute apart, pending or expired: none in the ledger), and with `kept` one order
## kept here that the server did not list. Godot's sort_custom past 16 items is its introsort: the order it leaves
## the two rows of one time in is its own.
func _long_page(now: int, days: int, unpaid: int, kept: bool) -> Dictionary:
	var created := now - (days + 1) * 86400000
	var rows: Array = []
	for i in days:
		rows.append('{"at": %d, "kind": "daily", "d": 5, "pd": 0, "w": 0, "ref": "", "reason": "Daily coins", "withdrawal": null, "order": null}'
			% (created + (days - i) * 86400000))
	rows.append('{"at": %d, "kind": "bonus", "d": 10, "pd": 0, "w": 0, "ref": "", "reason": "Welcome bonus", "withdrawal": null, "order": null}' % created)
	rows.append('{"at": %d, "kind": "start", "d": 100, "pd": 0, "w": 0, "ref": "", "reason": "Welcome coins", "withdrawal": null, "order": null}' % created)
	var orders: Array = []
	for k in unpaid:
		orders.append('{"oid": "WA%024d", "inr": "10.00", "coins": 10, "pack": "p10", "utr": null, "created": %d, "state": "%s"}'
			% [k + 1, created + (unpaid - k) * 60000, "pending" if k % 3 == 0 else "expired"])
	var local := '[{"oid": "WA%024d", "coins": 50, "inr": "50.00", "pack": "p50", "at": %d, "state": "pending"}]' % [999, now - 5000] if kept else "[]"
	return {"rows": "[%s]" % ", ".join(rows), "orders": "[%s]" % ", ".join(orders), "local": local}


func _tx_status() -> Array:
	var res: Array = []
	for s: String in ["paid", "expired", "failed", "cancelled", "refused", "pending", "", "PAID", "orphan", "odd"]:
		res.append({"in": s, "out": Api.call("tx_status", s)})
	return res


func _tx_reason() -> Array:
	var res: Array = []
	for text: String in ['{"kind": "daily", "reason": ""}', '{"kind": "bonus", "reason": ""}', '{"kind": "withdraw_back", "reason": ""}',
			'{"kind": "buy", "reason": ""}', '{"kind": "buy", "reason": "Coins bought"}', '{"kind": "odd", "reason": ""}', '{"reason": "x"}', '{}',
			'{"kind": "withdraw", "reason": "Withdrawal to a@b (paid)", "withdrawal": {"upi": "a@b"}}',
			'{"kind": "withdraw", "reason": "Withdrawal to a@b (paid)", "withdrawal": {}}', '{"kind": "withdraw", "reason": " (paid)", "withdrawal": {"x": 1}}',
			'{"kind": "fee", "reason": "straße ǆ ıi"}', '{"kind": "", "reason": ""}']:
		res.append({"in": text, "out": Api.call("tx_reason", _val(text, false))})
	return res
