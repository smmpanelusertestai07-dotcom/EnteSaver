extends SceneTree
## Goldens of the server lane's STEP 2c (WolfArena.Server: ServerApi's PAID CUSTOM rooms, part 1): what
## scripts/server_api.gd at the pin gives for the open challenges' CARDs (clean_card, paid_rooms, paid_card,
## card_by_tid, card_for, paid_tag, time_left, pool, card_rules), a challenge's page (details_page) and the calls that
## read them (fetch_open, fetch_code, fetch_challenge: what each sends and what it makes of each answer), written by
## the real Godot 4.7.2 from the game's own code (PLAN 3.5). The C# port must give the same values. Run it from the
## worktree's Godot game, with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/server/xdg godot --headless --path <worktree>/LoneWolfArena \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Server/make_rooms.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Server
## It refuses to start (exit 2) without that user folder of its own (as make_server.gd): the game's autoloads stay
## (clean_card and details_page clean names with the Game autoload), and they read the user folder. The game's
## scripts are loaded at run time (a -s script is compiled before the autoloads exist). Nothing here talks to a
## server: the calls go to a fake transport that answers at once (server_unit.gd's way), signed with the goldens'
## TEST key (test_key.txt in the output folder, make_server.gd's).
## It writes rooms.json into the folder given (naming the pin):
##   clean_card      /v1/t/open's CARDs as they reach clean_card (JSON.parse: every number a float; "ints": the whole
##                   numbers as ints, as a test's literal), and what clean_card makes of each.
##   details_page    GET /v1/t/<tid>'s pages (floats), and what details_page makes of each.
##   paid_rooms      lists of CARDs (ints, as open_list holds them; "ints": false, floats) and each team size's list
##                   (the tids in order). Past 16 cards Godot's sort is an introsort: "ties" says whether two cards of
##                   a list are equal for its comparison (one fullness, one time), whose order such a sort may change.
##   paid_card, card_by_tid, time_left, pool, card_rules   on odd inputs.
##   card_for        a client whose open_list is a list of CARDs: card_for and paid_tag for room IDs and hosts.
##   fetch           fetch_open, fetch_code and fetch_challenge against answers: the requests (method, the path from
##                   /v1 on, signed or not), what `done` got, open_list after it and how often open_changed came.
## Not here: the inputs Godot stops on with a script error (String() of a name that is not a text, int() of a size,
## paid, invited or created that is null, an array or a dictionary, == between a "pw" that is not a bool and true,
## RoomRules.sanitize's == of an "ammo", "walls" or "frags" that is not a bool). The C# port does not stop there
## (WolfArena.Server: Tools/ported_from/server.txt).

const PIN := "19eeff1"
const GODOT := "4.7.2"
const KEY_FILE := "test_key.txt"
const KEY_MARK := "TEST KEY FOR GOLDENS ONLY"
const HOST_A := "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
const HOST_B := "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"
## The server's CARD as /v1/t/open sends it (server/src/challenges.js card()), as [key, JSON value text] pairs.
const BASE := [["tid", '"0123456789abcdef"'], ["host", '"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"'], ["host_name", '"NIGHTFOX"'],
	["name", '"FRIDAY BRAWL"'], ["code", '"123456"'], ["fee", "20"], ["size", "2"], ["paid", "1"], ["total", "4"], ["pw", "false"],
	["rules", '""'], ["created", "1796484327693"], ["invited", "0"]]

var out := ""
var fails := 0
var Api: GDScript           # scripts/server_api.gd
var Rules: GDScript         # scripts/room_rules.gd
var CloudCode: GDScript     # scripts/cloud.gd
var cloud: Node             # a Cloud that signs with the test key
var sent: Array = []        # the fake transport's requests
var answers: Array = []     # [code, body] for the next requests, in order (none left: no answer)


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so nothing of the game
		# reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("[make_rooms] %s; run it with XDG_DATA_HOME=<scratch>/server/xdg (the game's autoloads read the user folder)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not String(args[0]).is_absolute_path():
		printerr("[make_rooms] usage: godot --headless --path <game> -s make_rooms.gd -- <absolute output folder>")
		quit(2)
		return
	out = String(args[0]).trim_suffix("/")
	var v := Engine.get_version_info()
	if "%d.%d.%d" % [v.major, v.minor, v.patch] != GODOT:
		_fail("Godot %s, not %s" % [String(v.string), GODOT])
	OS.unset_environment("LW_SERVER_URL")      # (base_url(): the game's own BASE_URL; the transport is fake)
	Api = load("res://scripts/server_api.gd")
	Rules = load("res://scripts/room_rules.gd")
	CloudCode = load("res://scripts/cloud.gd")
	if Api == null or Rules == null or CloudCode == null or root.get_node_or_null("Game") == null:
		_fail("the game's scripts or its Game autoload did not load")
		quit(1)
		return
	var key := _key()
	if key == null:
		quit(1)
		return
	cloud = CloudCode.new()
	cloud.call("_use_key", key)
	var data := {}
	data["clean_card"] = _clean_card()
	data["details_page"] = _details_page()
	data["paid_rooms"] = _paid_rooms()
	data["paid_card"] = _paid_card()
	data["card_by_tid"] = _card_by_tid()
	data["time_left"] = _time_left()
	data["pool"] = _pool()
	data["card_rules"] = _card_rules()
	data["card_for"] = _card_for()
	data["fetch"] = _fetch()
	var map: Dictionary = Api.get_script_constant_map()
	data["consts"] = {}
	for k: String in ["OPEN_MAX_MS", "OPEN_FRESH_MS", "FEE_MAX", "RULES_MAX", "MAX_PLACES", "POT_MAX", "PAGE_STATES", "PLACE_STATES"]:
		data["consts"][k] = map[k]
	_write("rooms.json", data)
	cloud.free()
	print("[make_rooms] %s: %s" % [out, "done" if fails == 0 else "%d FAILURES" % fails])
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
	printerr("[make_rooms] FAIL " + what)


## The goldens' TEST key (make_server.gd writes it; this script only reads it).
func _key() -> CryptoKey:
	var path := out + "/" + KEY_FILE
	if not FileAccess.file_exists(path):
		_fail(KEY_FILE + " is not in the output folder (make_server.gd writes it)")
		return null
	var text := FileAccess.get_file_as_string(path)
	var pem := text.substr(KEY_MARK.length() + 1)
	var key := CryptoKey.new()
	if not text.begins_with(KEY_MARK + "\n") or key.load_from_string(pem, false) != OK or key.save_to_string(false) != pem:
		_fail(KEY_FILE + " is not a test key as make_server.gd writes it")
		return null
	return key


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


## BASE's card text with `over`'s keys: a JSON value text in place of BASE's (or added after them), null to take
## the key out.
func _card(over: Dictionary) -> String:
	var parts := PackedStringArray()
	var used := {}
	for kv: Array in BASE:
		var k: String = kv[0]
		if over.has(k):
			used[k] = true
			if over[k] == null:
				continue
			parts.append('"%s": %s' % [k, over[k]])
		else:
			parts.append('"%s": %s' % [k, kv[1]])
	for k: String in over:
		if not used.has(k) and over[k] != null:
			parts.append('"%s": %s' % [k, over[k]])
	return "{" + ", ".join(parts) + "}"


# ---------------------------------------------------------------- the CARDs

func _clean_card() -> Array:
	var long_rules := "x".repeat(301)
	var overs := [
		{}, {"fee": "0"}, {"fee": "-5"}, {"fee": "1"}, {"fee": "7"}, {"fee": "100000"}, {"fee": "100001"}, {"fee": '"20"'},
		{"fee": "2.5"}, {"fee": "20.0"}, {"fee": "1e300"}, {"fee": "true"}, {"fee": "null"}, {"fee": null}, {"fee": "[20]"},
		{"size": "1"}, {"size": "4"}, {"size": "3"}, {"size": "0"}, {"size": "-1"}, {"size": "2.0"}, {"size": "4.9"},
		{"size": '"2"'}, {"size": '"4abc"'}, {"size": '"x"'}, {"size": "true"}, {"size": "false"}, {"size": "1e300"},
		{"size": null}, {"size": "8"},
		{"paid": "1.9"}, {"paid": '"3"'}, {"paid": "true"}, {"paid": "-2"}, {"paid": "1e20"}, {"paid": null}, {"paid": "4"},
		{"invited": "3.7"}, {"invited": '"2"'}, {"invited": "false"}, {"invited": null}, {"invited": "1796484327000"},
		{"pw": "true"}, {"pw": "null"}, {"pw": null},
		{"created": "1.5"}, {"created": '"7"'}, {"created": "-5"}, {"created": "true"}, {"created": "1e300"}, {"created": "null"},
		{"created": null}, {"created": "0"}, {"created": "[1]"},
		{"rules": '"%s"' % "x".repeat(300)}, {"rules": '"%s"' % long_rules}, {"rules": '"%s"' % "é".repeat(301)},
		{"rules": '"%s"' % "😀".repeat(301)}, {"rules": '"pistols only\\nno grenades"'}, {"rules": "5"}, {"rules": "null"},
		{"rules": null}, {"rules": "[1]"},
		{"host_name": '"anna"'}, {"host_name": '"José Müller"'}, {"host_name": '"straße"'}, {"host_name": '"  x  "'},
		{"host_name": '"abcdefghijklmnopqrst"'}, {"host_name": '"😀wolf"'}, {"host_name": '"Иван"'}, {"host_name": '""'},
		{"host_name": null}, {"host_name": '"night fox_21-x.y"'}, {"host_name": '"ǅemal ŉ"'},
		{"name": '"the pit"'}, {"name": '"nightfox21\'s room"'}, {"name": '"\\u2019quote\\u2019 room"'}, {"name": '"\'\'\'"'},
		{"name": '"a\'\'b"'}, {"name": '"%s"' % "abcdefghij".repeat(3)}, {"name": '"x\' "'}, {"name": '"it\'s 😀 ok"'},
		{"name": '"ROOM\\u2019S"'}, {"name": null}, {"name": '"  \'a b\'  "'}, {"name": '"nightfox21\'s room for friday"'},
		{"name": '"ÆØ\'s Ölbar"'},
		{"tid": '""'}, {"tid": "5"}, {"tid": "null"}, {"tid": null}, {"host": '" "'}, {"host": '""'}, {"host": "[1]"},
		{"code": '""'}, {"code": "123456"}, {"code": null},
		{"extra": "[1, 2]", "state": '"open"'},
	]
	var res: Array = []
	for o: Dictionary in overs:
		var text := _card(o)
		res.append(_cleaned(text, false))
	for text: String in [_card({}), _card({"created": "7", "fee": "5", "size": "1", "paid": "2", "total": "2"}),
			'{"tid": "t", "host": "h", "code": "1", "fee": 5, "size": 1, "created": 7}',
			'{"tid": "t1", "host": "%s", "host_name": "anna", "name": "the pit", "code": "123456", "fee": 20, "size": 2, "paid": 1, "total": 4, "pw": false, "rules": "", "created": 1, "invited": 0}' % HOST_A]:
		res.append(_cleaned(text, true))
	for text: String in ['"x"', "5", "null", "[]", "[{}]", "{}", "true"]:
		res.append(_cleaned(text, false))
	return res


## A clean_card case: its output's text (JSON.stringify: sorted keys) and its keys in their order.
func _cleaned(text: String, ints: bool) -> Dictionary:
	var got: Dictionary = Api.call("clean_card", _val(text, ints))
	return {"in": text, "ints": ints, "out": JSON.stringify(got), "keys": got.keys()}


func _details_page() -> Array:
	var many: Array = []
	for i in 10:
		many.append('{"id": "%d", "name": "P%d", "st": "in"}' % [i, i])
	var cases := [
		'{"t": {"state": "open", "deadline": 5000, "host": "H"}, "players": [{"id": "A", "name": "alpha", "st": "paid"}, {"id": "H", "name": "Host One", "st": "paid"}, {"id": "B", "name": "", "st": "paid"}, {"id": "C", "name": "GONE", "st": "refunded"}, {"id": "D", "name": "LEFTY", "st": "left"}, "junk", {"id": "E", "name": "X", "st": 5}, {"id": "F", "name": "WINNER", "st": "won"}]}',
		'{"t": {"state": "weird", "deadline": -5, "host": "H"}}',
		'{"t": "x", "players": "y"}',
		'{"t": {"state": "started", "deadline": 9}, "players": [%s]}' % ", ".join(many),
		'{"t": {"state": "started", "pot": 60}}', '{"t": {"state": "open", "pot": 0}}', '{"t": {"state": "open"}}',
		'{"t": {"pot": "9"}}', '{"t": {"pot": -4}}', '{"t": {"pot": 1.0e15}}', '{"t": {"pot": 800001}}', '{"t": {"pot": 2.7}}',
		'{"t": {"pot": 1e300}}', '{"t": {"pot": null}}', '{"t": {"pot": true}}',
		'{"t": {"state": "done", "deadline": 1.5}}', '{"t": {"state": "refunded", "deadline": "9"}}', '{"t": {"state": "OPEN", "deadline": 1e300}}',
		'{"t": {"state": 5, "deadline": true}}', '{"t": {"state": null, "deadline": null}}', '{"t": {"deadline": 1796484327693}}',
		'{"t": {"state": "open", "deadline": 1796485527693, "host": "H", "pot": 0, "tid": "0123456789abcdef", "fee": 20}, "players": [{"id": "H", "name": "hosty", "st": "paid", "team": -1, "prize": 0}], "me": null}',
		'{"t": {"host": "H"}, "players": [{"id": "H", "name": "one", "st": "paid"}, {"id": "H", "name": "two", "st": "in"}, {"id": "X", "name": "three", "st": "lost"}]}',
		'{"t": {"host": ""}, "players": [{"id": "", "name": "empty", "st": "paid"}, {"name": "noid", "st": "paid"}]}',
		'{"t": {"host": 5}, "players": [{"id": 5, "name": "num", "st": "paid"}, {"id": "5", "name": "text", "st": "paid"}]}',
		'{"t": {"host": "H"}, "players": [{"id": "A", "st": "paid"}, {"id": "B", "name": 5, "st": "paid"}, {"id": "C", "name": null, "st": "paid"}, {"id": "D", "name": "😀", "st": "paid"}, {"id": "E", "name": "José", "st": "paid"}, {"id": "F", "name": "  abcdefghijklmnopq  ", "st": "paid"}]}',
		'{"t": {"host": "H"}, "players": [{"id": "A", "name": "a", "st": "PAID"}, {"id": "B", "name": "b"}, {"id": "C", "name": "c", "st": null}, null, 5, []]}',
		'{"t": {"host": "H"}, "players": []}', '{"t": {"host": "H"}, "players": {}}', '{"t": {"host": "H"}, "players": null}',
		'{"players": [{"id": "A", "name": "solo", "st": "won"}]}', '{"t": [], "players": [{"id": "A", "name": "x", "st": "paid"}]}', '{}',
		'{"t": {"host": "H9"}, "players": [%s, {"id": "H9", "name": "the host", "st": "paid"}]}' % ", ".join(many),
	]
	var res: Array = []
	for text: String in cases:
		var got: Dictionary = Api.call("details_page", _val(text, false))
		res.append({"in": text, "out": JSON.stringify(got), "keys": got.keys()})
	return res


func _paid_rooms() -> Array:
	var lists := [
		['[{"tid": "a", "size": 1, "paid": 2, "total": 2, "created": 30}, {"tid": "b", "size": 2, "paid": 1, "total": 4, "created": 10}, {"tid": "c", "size": 1, "paid": 1, "total": 2, "created": 20}]', true],
		['[{"tid": "a", "size": 1, "paid": 2, "total": 2, "created": 30}, {"tid": "b", "size": 2, "paid": 1, "total": 4, "created": 10}, {"tid": "c", "size": 1, "paid": 1, "total": 2, "created": 20}]', false],
		['[]', true],
		['[{"tid": "a"}, {"tid": "b", "created": 5}, {"tid": "c", "paid": 2}, {"tid": "d", "paid": 1, "total": 1}, {"tid": "e", "size": 4, "total": 8, "paid": 8, "created": 99}]', true],
		['[{"tid": "a", "created": 5}, {"tid": "b", "created": 5}, {"tid": "c", "created": 5, "paid": 2}, {"tid": "d", "created": 5}, {"tid": "e", "created": 6}, {"tid": "f", "created": 5, "paid": 2}]', true],
		['[{"tid": "s", "size": "2", "created": 1}, {"tid": "f", "size": 2.0, "created": 2}, {"tid": "t", "size": true, "created": 3}, {"tid": "x", "size": "x", "created": 4}]', false],
		['[{"tid": "a", "paid": "2", "total": 2, "created": "9"}, {"tid": "b", "paid": 1.5, "total": 2.5, "created": 8.5}, {"tid": "c", "paid": true, "total": false, "created": true}]', false],
	]
	# past 16 cards (Godot's introsort): every card its own time, then cards of a few times only (ties)
	var distinct: Array = []
	var ties: Array = []
	for i in 23:
		var full := i % 3 == 0
		distinct.append('{"tid": "d%02d", "size": %d, "paid": %d, "total": %d, "created": %d}' % [i, [1, 2, 4][i % 3], 4 if full else 1, 4 if full else 8, 1000 + (i * 37) % 23])
		ties.append('{"tid": "t%02d", "size": %d, "paid": %d, "total": 4, "created": %d}' % [i, [1, 2, 4][i % 3], 4 if i % 4 == 1 else 2, 500 + (i * 7) % 3])
	lists.append(["[%s]" % ", ".join(distinct), true])
	lists.append(["[%s]" % ", ".join(ties), true])
	var res: Array = []
	for l: Array in lists:
		var list: Array = _val(String(l[0]), bool(l[1]))
		var by_size := {}
		for size: int in [0, 1, 2, 3, 4]:
			var got: Array = Api.call("paid_rooms", list, size)
			by_size[str(size)] = got.map(func(c: Dictionary) -> String: return String(c.tid))
		var row := {"in": l[0], "ints": l[1], "by_size": by_size, "ties": _has_ties(list)}
		res.append(row)
	return res


## Whether two cards of `list` are equal for paid_rooms' comparison (one fullness, one time).
func _has_ties(list: Array) -> bool:
	var seen := {}
	for c: Dictionary in list:
		var k := "%s|%d" % [str(int(c.get("paid", 0)) >= int(c.get("total", 2))), int(c.get("created", 0))]
		if seen.has(k):
			return true
		seen[k] = true
	return false


func _paid_card() -> Array:
	var cards := '[{"tid": "t1", "host": "%s", "code": "123456", "fee": 20}, {"tid": "t2", "host": "%s", "code": "123456", "fee": 30}, {"tid": "t3", "host": "%s", "code": "654321", "fee": 5}, "x", 7, {"tid": "t4", "code": "777777", "fee": 10}, {"tid": "t5", "host": "%s"}, {"tid": "t6", "host": "%s", "code": "", "fee": 1}]' % [HOST_A, HOST_B, HOST_A, HOST_A, HOST_B]
	var one := '[{"tid": "t1", "host": "%s", "code": "123456", "fee": 20}]' % HOST_A
	var queries := [
		[cards, "123456", HOST_A], [cards, "123456", HOST_B], [cards, "123456", ""], [cards, "654321", ""], [cards, "654321", HOST_B],
		[cards, "000000", ""], [cards, "777777", ""], [cards, "777777", HOST_A], [cards, "", ""], [cards, "", HOST_B], [cards, "", HOST_A],
		[one, "123456", ""], [one, "123456", HOST_B], ["[]", "123456", ""], [one, "654321", HOST_A],
	]
	var res: Array = []
	for q: Array in queries:
		res.append({"list": q[0], "code": q[1], "host": q[2], "out": JSON.stringify(Api.call("paid_card", _val(String(q[0]), true), q[1], q[2]))})
	return res


func _card_by_tid() -> Array:
	var list := '[{"tid": "a"}, "junk", {"tid": "b", "code": "2"}, {"tid": ""}, {"code": "3"}, 5, null, {"tid": "b", "code": "second"}]'
	var res: Array = []
	for q: Array in [[list, "b"], [list, "a"], [list, ""], [list, "c"], ['[{"tid": ""}]', ""], ["[]", "a"], [list, "B"]]:
		res.append({"list": q[0], "tid": q[1], "out": JSON.stringify(Api.call("card_by_tid", _val(String(q[0]), true), q[1]))})
	return res


func _time_left() -> Array:
	var made := 1_000_000
	var open_max: int = Api.get_script_constant_map()["OPEN_MAX_MS"]
	var cards := ['{"created": 1000000}', '{"created": 1000000.0}', '{}', '{"created": 0}', '{"created": -5}', '{"created": "7"}',
		'{"created": true}', '{"created": 1.9}', '{"created": 1796484327693}', '{"created": 1e300}', '{"created": "abc"}']
	var nows := [made + 60_000, made + open_max + 5, made, 0, made + open_max, made + open_max - 1, -9_000_000_000_000_000_000,
		-9223372036854775807, 1796484327693]
	var res: Array = []
	for text: String in cards:
		for ints: bool in [true, false]:
			var card: Dictionary = _val(text, ints)
			var got: Array = []
			for n: int in nows:
				got.append(Api.call("time_left", card, n))
			res.append({"card": text, "ints": ints, "now": nows, "out": got})
	return res


func _pool() -> Array:
	var res: Array = []
	for q: Array in [[20, 2], [5, 1], [50, 4], [0, 4], [-5, 2], [4611686018427387904, 1], [100000, 4], [7, 3], [3, 0]]:
		res.append({"fee": q[0], "size": q[1], "out": Api.call("pool", q[0], q[1])})
	return res


func _card_rules() -> Array:
	var classic: Dictionary = Rules.call("classic", 1, "X")
	classic.hp = 100
	var custom := {"rounds": 3, "ammo": true, "walls": true, "frags": true, "throw": false, "hp": 50, "speed": 150, "jump": 200,
		"gun": "fixed", "gun_id": "smg", "zone": false, "aim": false, "name": "friday's brawl"}
	var texts := [Rules.call("text", classic), Rules.call("text", Rules.get_script_constant_map()["DEFAULTS"]), Rules.call("text", custom),
		'[1, "x", false, null, true, "no", 333, 101, 99.5, "rocket", "zz", "no", 0, 5]',
		'[1.0, 7, false, false, false, true, 150, 75, 150, "random", "ar", true, true, "   it’s mine   "]',
		'[2, 5, false, false, false, true, 200, 100, 100, "pick", "ar", true, true, ""]', "[1]", "free text", "", "[",
		"[" + " ".repeat(400) + "]", '[1, 5, false, false, false, true, 200, 100, 100, "pick", "ar", true, true]',
		'[1, 5, false, false, false, true, 200, 100, 100, "pick", "ar", true, true, "", "extra"]', ' [1]', '{"rounds": 3}']
	var res: Array = []
	for t: String in texts:
		res.append({"card": JSON.stringify({"rules": t}), "out": JSON.stringify(Api.call("card_rules", {"rules": t}))})
	res.append({"card": "{}", "out": JSON.stringify(Api.call("card_rules", {}))})
	return res


func _card_for() -> Dictionary:
	var list := '[{"tid": "t1", "host": "%s", "host_name": "ANNA", "name": "THE PIT", "code": "123456", "fee": 20, "size": 2, "paid": 1, "total": 4, "pw": false, "invited": 0, "created": 1, "rules": ""}, {"tid": "t2", "host": "%s", "host_name": "BEN", "name": "", "code": "123456", "fee": 5, "size": 1, "paid": 1, "total": 2, "pw": true, "invited": 0, "created": 2, "rules": ""}, {"tid": "t3", "host": "%s", "host_name": "ANNA", "name": "", "code": "999999", "fee": 100000, "size": 4, "paid": 1, "total": 8, "pw": false, "invited": 0, "created": 3, "rules": ""}]' % [HOST_A, HOST_B, HOST_A]
	var api: Node = Api.new()
	api.set("open_list", _val(list, true))
	var res: Array = []
	for q: Array in [["123456", HOST_A], ["123456", HOST_B], ["123456", ""], ["999999", ""], ["999999", HOST_B], ["555555", HOST_A], ["", ""]]:
		res.append({"code": q[0], "host": q[1], "card_for": JSON.stringify(api.call("card_for", q[0], q[1])), "paid_tag": api.call("paid_tag", q[0], q[1])})
	api.free()
	return {"open_list": list, "cases": res}


# ---------------------------------------------------------------- the calls (a fake transport)

func _transport(req: Dictionary, done: Callable) -> void:
	sent.append(req)
	if answers.is_empty():
		done.call(0, "")
		return
	var a: Array = answers.pop_front()
	done.call(int(a[0]), a[1] if a[1] is String else JSON.stringify(a[1]))


## A fresh client on the fake transport, signing with the test key (never in the tree: nothing else runs).
func _api() -> Node:
	var api: Node = Api.new()
	api.set("transport", _transport)
	api.set("identity", cloud)
	sent.clear()
	answers.clear()
	return api


## The requests sent since the last call: [method, the path from /v1 on, signed].
func _sent(base: String) -> Array:
	var res: Array = []
	for req: Dictionary in sent:
		var signed := false
		for h: String in req.headers as PackedStringArray:
			signed = signed or h.begins_with("X-WA-Sig: ")
		res.append([String(req.method), String(req.url).trim_prefix(base), signed])
	sent.clear()
	return res


func _fetch() -> Array:
	var base: String = Api.call("base_url")
	var card := _card({})
	var card_b := _card({"tid": '"fedcba9876543210"', "host": '"%s"' % HOST_B, "code": '"555555"', "fee": "30", "size": "1", "total": "2"})
	var card_c := _card({"tid": '"00000000000000c0"', "code": '"999999"', "fee": "5"})
	var listing := '{"ok": true, "list": [%s, %s, "junk", {"tid": 5}, %s, %s], "now": 1796484327700}' % [card, card_b, _card({"fee": "0"}), card_c]
	var scenarios := [
		# [name, the calls: [fn, arg, answer (code, body text) or null for no answer]...]
		["open", [["fetch_open", true, [200, listing]]]],
		["open_none_listed", [["fetch_open", true, [200, '{"ok": true}']]]],
		["open_list_not_a_list", [["fetch_open", true, [200, '{"ok": true, "list": {"a": 1}}']]]],
		["open_then_refused", [["fetch_open", true, [200, listing]], ["fetch_open", true, [500, '{"ok": false, "err": "server"}']]]],
		["open_then_no_answer", [["fetch_open", true, [200, listing]], ["fetch_open", true, null]]],
		["open_then_not_ok", [["fetch_open", true, [200, listing]], ["fetch_open", true, [200, '{"ok": false}']]]],
		["open_not_json", [["fetch_open", true, [200, "<html>"]]]],
		["code", [["fetch_open", true, [200, listing]], ["fetch_code", "555555", [200, '{"ok": true, "list": [%s, %s, %s]}' % [card_b, _card({"tid": '"fedcba98765432ff"', "code": '"555555"', "fee": "40"}), card]]]]],
		["code_none", [["fetch_open", true, [200, listing]], ["fetch_code", "555555", [200, '{"ok": true, "list": []}']]]],
		["code_refused", [["fetch_open", true, [200, listing]], ["fetch_code", "555555", [400, '{"ok": false, "err": "bad"}']]]],
		["code_no_answer", [["fetch_open", true, [200, listing]], ["fetch_code", "555555", null]]],
		["code_odd", [["fetch_code", "12 34/é?&=#", [200, '{"ok": true, "list": [%s]}' % _card({"code": '"12 34/é?&=#"'})]]]],
		["code_new", [["fetch_code", "123456", [200, '{"ok": true, "list": [%s, %s]}' % [card, _card({"tid": '"ffffffffffffffff"', "host": '"%s"' % HOST_B})]]]]],
		["challenge", [["fetch_challenge", "0123456789abcdef", [200, '{"ok": true, "t": {"tid": "0123456789abcdef", "state": "open", "deadline": 99, "host": "H", "pot": 0}, "players": [{"id": "H", "name": "hosty", "st": "paid"}], "me": null}']]]],
		["challenge_gone", [["fetch_challenge", "0123456789abcdef", [404, '{"ok": false, "err": "none"}']]]],
		["challenge_route", [["fetch_challenge", "0123456789abcdef", [404, '{"ok": false, "err": "route"}']]]],
		["challenge_server", [["fetch_challenge", "0123456789abcdef", [500, '{"ok": false}']]]],
		["challenge_no_answer", [["fetch_challenge", "0123456789abcdef", null]]],
		["challenge_ok_false", [["fetch_challenge", "0123456789abcdef", [200, '{"ok": false, "err": "none"}']]]],
		["challenge_odd", [["fetch_challenge", "a b/c?d#é", [200, '{"ok": true, "t": {"state": "done"}}']]]],
	]
	var res: Array = []
	for sc: Array in scenarios:
		var api := _api()
		var emits := [0]
		api.connect("open_changed", func() -> void: emits[0] += 1)
		var calls: Array = []
		for call: Array in sc[1]:
			if call[2] != null:
				answers.append([call[2][0], call[2][1]])
			var got: Array = []
			match String(call[0]):
				"fetch_open":
					api.call("fetch_open", call[1])
				"fetch_code":
					api.call("fetch_code", call[1], func(ok: bool, list: Array) -> void: got.append([ok, list]))
				"fetch_challenge":
					api.call("fetch_challenge", call[1], func(ok: bool, page: Dictionary) -> void: got.append([ok, page]))
			calls.append({"fn": call[0], "arg": call[1], "answer": call[2], "sent": _sent(base), "done": JSON.stringify(got),
				"open_list": JSON.stringify(api.get("open_list")), "open_changed": emits[0]})
		res.append({"name": sc[0], "calls": calls})
		api.free()
	return res
