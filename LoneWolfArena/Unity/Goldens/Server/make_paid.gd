extends SceneTree
## Goldens of the server lane's STEP 2d (WolfArena.Server: ServerApi's PAID CUSTOM rooms, part 2): what
## scripts/server_api.gd at the pin gives for the paid challenge this phone is in (create_challenge, join_challenge,
## start_challenge, invite_all, drop_paid, follow_paid, match_starting, room_paid, leave_then, the window's close),
## its beats (_beat, beat_ends), its result (report_result, result_due, win_team, outcome_line, page_line) and the
## invites (take_invites, invite_shows, next_invite), and for the static helpers on odd inputs (roster_from,
## unpaid_names, team_of, paid_alive), written by the real Godot 4.7.2 from the game's own code (PLAN 3.5). The C#
## port must give the same values. Run it from the worktree's Godot game, with a user folder of its own:
##   XDG_DATA_HOME=<scratch>/server/xdg godot --headless --path <worktree>/LoneWolfArena \
##     -s <worktree>/LoneWolfArena/Unity/Goldens/Server/make_paid.gd -- <worktree>/LoneWolfArena/Unity/Goldens/Server
## It refuses to start (exit 2) without that user folder of its own (as make_server.gd): the game's autoloads stay
## (clean_card cleans names with the Game autoload, next_invite reads its settings and blocked players: set here
## for a case and put back), and they read the user folder. The game's scripts are loaded at run time (a -s script
## is compiled before the autoloads exist). Nothing here talks to a server: the calls go to a fake transport that
## answers at once (server_unit.gd's way), signed with the goldens' TEST key (test_key.txt in the output folder,
## make_server.gd's). The client is in no tree, as server_unit.gd's: _lobby_shown() is false, _mark_started's lobby
## is 0 and _read_outcome says LATER_LINE at once (the reads RESULT_GAP_S apart and leave_then's QUIT_WAIT_S timer
## need a tree: the C# port's own tests cover them).
## It writes paid.json into the folder given (naming the pin):
##   roster_from, unpaid_names, team_of, paid_alive, beat_ends, win_team, outcome_line, page_line, invite_shows
##                   their inputs (JSON texts as the game parses an answer; "ints": the whole numbers as ints, as the
##                   game's own values) and what each gives.
##   calls           scenarios of calls on one client, step by step: what was set (paid, the coins, the server's
##                   active challenge, the Cloud's room as ICloudLink gives it, the beat's timer), the answers queued,
##                   the call; then the requests it sent (method, the path from /v1 on, signed or not, the body's text),
##                   what done / on_line / quit got, what it returned, and the client after it: paid (JSON.stringify;
##                   a started_ms of Time.get_ticks_msec() written "ticks"), coins, win_coins, active_tid,
##                   result_due(), the invites' tids, _beat_t, the calls waiting, how often paid_changed,
##                   coins_changed and invites_changed came.
## Not here: the inputs Godot stops on with a script error (String() of an id, a name, a role, a state or a host
## that is not a text; int() of a team, a slot, a win_team, a prize or an invited time that is null, an array or a
## dictionary; bool() of a "settled" that is not a bool or a number; == between a "public" or "pw" that is not a
## bool or null and true). The C# port does not stop there (WolfArena.Server: Tools/ported_from/server.txt).

const PIN := "19eeff1"
const GODOT := "4.7.2"
const KEY_FILE := "test_key.txt"
const KEY_MARK := "TEST KEY FOR GOLDENS ONLY"
const HOST := "hhhhhhhhhhhhhhhhhhhhhhhhhhhhhhhh"
const HOST_B := "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"

var out := ""
var fails := 0
var Api: GDScript           # scripts/server_api.gd
var CloudCode: GDScript     # scripts/cloud.gd
var cloud: Node             # a Cloud that signs with the test key (its room state set per step)
var me := ""                # its id
var sent: Array = []        # the fake transport's requests
var answers: Array = []     # [code, body text] for the next requests, in order (none left: no answer)


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so nothing of the game
		# reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("[make_paid] %s; run it with XDG_DATA_HOME=<scratch>/server/xdg (the game's autoloads read the user folder)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not String(args[0]).is_absolute_path():
		printerr("[make_paid] usage: godot --headless --path <game> -s make_paid.gd -- <absolute output folder>")
		quit(2)
		return
	out = String(args[0]).trim_suffix("/")
	var v := Engine.get_version_info()
	if "%d.%d.%d" % [v.major, v.minor, v.patch] != GODOT:
		_fail("Godot %s, not %s" % [String(v.string), GODOT])
	OS.unset_environment("LW_SERVER_URL")      # (base_url(): the game's own BASE_URL; the transport is fake)
	Api = load("res://scripts/server_api.gd")
	CloudCode = load("res://scripts/cloud.gd")
	if Api == null or CloudCode == null or root.get_node_or_null("Game") == null:
		_fail("the game's scripts or its Game autoload did not load")
		quit(1)
		return
	var key := _key()
	if key == null:
		quit(1)
		return
	cloud = CloudCode.new()
	cloud.call("_use_key", key)
	me = String(cloud.get("my_id"))
	var data := {}
	data["me"] = me
	data["roster_from"] = _roster_from()
	data["unpaid_names"] = _unpaid_names()
	data["team_of"] = _team_of()
	data["paid_alive"] = _paid_alive()
	data["beat_ends"] = _beat_ends()
	data["win_team"] = _win_team()
	data["outcome_line"] = _outcome_line()
	data["page_line"] = _page_line()
	data["invite_shows"] = _invite_shows()
	data["calls"] = _calls()
	var map: Dictionary = Api.get_script_constant_map()
	data["consts"] = {}
	for k: String in ["BEAT_S", "MATCH_MAX_MS", "INVITE_TTL_MS", "RESULT_TRIES", "RESULT_GAP_S", "QUIT_WAIT_S", "RULES_MAX",
			"WAITING_LINE", "LATER_LINE", "WON_FMT", "REFUND_FMT"]:
		data["consts"][k] = map[k]
	_write("paid.json", data)
	cloud.free()
	print("[make_paid] %s: %s" % [out, "done" if fails == 0 else "%d FAILURES" % fails])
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
	printerr("[make_paid] FAIL " + what)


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


# ---------------------------------------------------------------- the static helpers

## server_unit.gd _roster's room, with more of the odd members Godot takes (a team or slot as text or a float, a
## member that is not a Dictionary, no id, a side off the two).
const MEMBERS := '[{"id": "h", "name": "HOST", "team": 0, "slot": 0}, {"id": "p2", "name": "TWO", "team": 1, "slot": 2}, {"id": "p1", "name": "ONE", "team": 0, "slot": 1}, {"id": "x", "name": "OUT", "team": -1, "slot": 5}, {"id": "", "team": 1, "slot": 3}]'
const ODD_MEMBERS := '[{"id": "a", "team": "1", "slot": "4"}, {"id": "b", "team": 1.0, "slot": 2.5}, {"id": "c", "team": true, "slot": true}, {"id": "d", "team": "x", "slot": "x"}, "junk", 7, null, {"team": 0, "slot": 0}, {"id": "e", "team": 2, "slot": 0}, {"id": "f", "slot": 1}, {"id": "g", "team": 0}, {"id": "h", "team": 1, "slot": -3}, {"id": "i", "team": 0, "slot": 9.9}, {"id": "j", "team": -0.5, "slot": 1}, {"id": "k", "team": 1.7, "slot": 1}]'
const SAME_SLOTS := '[{"id": "a", "team": 0, "slot": 1}, {"id": "b", "team": 1, "slot": 1}, {"id": "c", "team": 0, "slot": 0}, {"id": "d", "team": 1, "slot": 1}, {"id": "e", "team": 0, "slot": 1}, {"id": "f", "team": 1, "slot": 0}, {"id": "g", "team": 0, "slot": 1}]'
const SQUAD := '[{"id": "o4", "team": 1, "slot": 7}, {"id": "b1", "team": 0, "slot": 0}, {"id": "o1", "team": 1, "slot": 4}, {"id": "b2", "team": 0, "slot": 1}, {"id": "o2", "team": 1, "slot": 5}, {"id": "b3", "team": 0, "slot": 2}, {"id": "o3", "team": 1, "slot": 6}, {"id": "b4", "team": 0, "slot": 3}, {"id": "s1", "team": -1, "slot": 8}]'


func _roster_from() -> Array:
	var res: Array = []
	for text: String in [MEMBERS, ODD_MEMBERS, SAME_SLOTS, SQUAD, "[]", '[{}]', '[{"id": "solo", "team": 0, "slot": 0}]']:
		for ints: bool in [true, false]:
			var members: Array = _val(text, ints)
			var by_size := {}
			for size: int in [0, 1, 2, 3, 4, -1]:
				by_size[str(size)] = JSON.stringify(Api.call("roster_from", members, size))
			res.append({"members": text, "ints": ints, "by_size": by_size})
	return res


func _unpaid_names() -> Array:
	var members := '[{"id": "h", "name": "HOST", "team": 0}, {"id": "p2", "name": "TWO", "team": 1}, {"id": "p2", "name": "TWO AGAIN"}, {"id": "nn"}, "junk", {"name": "NOID"}, {"id": "", "name": "EMPTY"}]'
	var cases := [
		['["p2", "zz"]', members], ["null", members], ["[]", members], ['["h"]', members], ['["nn", "h", "nn"]', members],
		['["", "x"]', members], ['"p2"', members], ['{"p2": 1}', members], ["5", members], ['["p2"]', "[]"],
		['["h", "h"]', members], ['["NOID"]', members],
	]
	var res: Array = []
	for c: Array in cases:
		res.append({"ids": c[0], "members": c[1], "out": Api.call("unpaid_names", _val(String(c[0]), true), _val(String(c[1]), true))})
	return res


func _team_of() -> Array:
	var res: Array = []
	for text: String in [MEMBERS, ODD_MEMBERS, '[{"id": "a", "team": 0}, {"id": "a", "team": 1}]', "[]"]:
		for ints: bool in [true, false]:
			var members: Array = _val(text, ints)
			var got := {}
			for id: String in ["h", "p2", "p1", "x", "", "nobody", "a", "b", "c", "d", "e", "f", "g", "j", "k"]:
				got[id] = Api.call("team_of", members, id)
			res.append({"members": text, "ints": ints, "out": got})
	return res


func _paid_alive() -> Array:
	var ps := ['{"role": "host", "tid": "a"}', '{"role": "player", "code": "1"}', '{}', '{"tid": "a", "code": "1"}', '{"role": "host"}',
		'{"role": "player"}', '{"role": "HOST", "tid": "a", "code": "1"}', '{"role": "host", "tid": "", "code": "1"}']
	var rooms := [["a", "", ""], ["b", "", ""], ["", "1", "asking"], ["", "1", "in"], ["", "2", "in"], ["", "1", "wrong"],
		["", "1", ""], ["a", "1", "in"], ["", "", "in"], ["", "", ""]]
	var res: Array = []
	for p: String in ps:
		var got: Array = []
		for r: Array in rooms:
			got.append(Api.call("paid_alive", _val(p, true), r[0], r[1], r[2]))
		res.append({"p": p, "rooms": rooms, "out": got})
	return res


func _beat_ends() -> Array:
	var cases := [
		[true, '{"ok": true, "state": "done"}', ""], [true, '{"ok": true, "state": "started"}', ""], [true, '{"ok": true}', ""],
		[true, '{"ok": true, "state": "refunded"}', ""], [true, '{"ok": true, "state": ""}', ""], [true, '{"ok": true, "state": "STARTED"}', ""],
		[false, "{}", "state"], [false, "{}", "player"], [false, "{}", "none"], [false, "{}", "closed"], [false, "{}", "net"],
		[false, "{}", "slow"], [false, "{}", "blocked"], [false, "{}", ""], [false, '{"state": "done"}', "server"],
		[true, '{"ok": true, "state": "open"}', "none"],
	]
	var res: Array = []
	for c: Array in cases:
		res.append({"ok": c[0], "data": c[1], "err": c[2], "out": Api.call("beat_ends", c[0], _val(String(c[1]), false), c[2])})
	return res


func _win_team() -> Array:
	var res: Array = []
	for won: bool in [false, true]:
		for draw: bool in [false, true]:
			for invalid: bool in [false, true]:
				for team: int in [-1, 0, 1, 2]:
					res.append({"won": won, "draw": draw, "invalid": invalid, "team": team, "out": Api.call("win_team", won, draw, invalid, team)})
	return res


func _outcome_line() -> Array:
	var won := '{"win_team": 1, "prize_each": 40, "winners": ["%s", "q"]}' % me
	var lost := '{"win_team": 0, "prize_each": 40, "winners": ["q"]}'
	var cases := [
		["done", won, "", me, 20, -1], ["done", lost, "", me, 20, -1], ["done", lost, "won", me, 20, -1], ["done", won, "lost", "z", 20, -1],
		["refunded", "{}", "", me, 20, -1], ["done", '{"win_team": -1, "prize_each": 0, "winners": []}', "", me, 20, -1],
		["started", "{}", "refunded", me, 10, -1], ["done", won, "won", me, 20, 41], ["done", won, "", me, 20, 0],
		["started", "{}", "paid", me, 20, -1], ["", "{}", "", me, 20, -1], ["open", "{}", "", me, 5, -1], ["started", "{}", "won", me, 5, 7],
		["started", "{}", "lost", me, 5, -1], ["done", "{}", "", me, 5, -1], ["done", '{"win_team": 0}', "", me, 5, -1],
		["done", '{"win_team": 0, "winners": "x"}', "", me, 5, -1], ["done", '{"win_team": 0, "winners": [5, "%s"]}' % me, "", me, 5, -1],
		["done", '{"win_team": "-1"}', "", me, 5, -1], ["done", '{"win_team": 1.0, "prize_each": 12.9, "winners": ["%s"]}' % me, "", me, 5, -1],
		["done", '{"win_team": true, "prize_each": "8", "winners": ["%s"]}' % me, "", me, 5, -1], ["done", won, "", "", 5, -1],
		["done", '{"prize_each": 3, "winners": ["%s"]}' % me, "", me, 5, -1], ["done", won, "refunded", me, 5, 99],
		["refunded", won, "won", me, 5, 99], ["started", won, "", me, 5, -1], ["weird", lost, "weird", me, 0, -5],
		["done", '{"win_team": 0, "prize_each": -4, "winners": ["%s"]}' % me, "", me, 5, -1], ["done", won, "", me, -3, -1],
	]
	var res: Array = []
	for c: Array in cases:
		for ints: bool in [true, false]:
			res.append({"state": c[0], "outcome": c[1], "ints": ints, "my_st": c[2], "me": c[3], "fee": c[4], "my_prize": c[5],
				"out": Api.call("outcome_line", c[0], _val(String(c[1]), ints), c[2], c[3], c[4], c[5])})
	return res


func _page_line() -> Array:
	var won := '{"win_team": 1, "prize_each": 40, "winners": ["%s", "q"]}' % me
	var cases := [
		'{"t": {"state": "done", "outcome": %s}, "players": [], "me": {"st": "won", "team": 1, "prize": 41}}' % won,
		'{"t": {"state": "started", "outcome": null}, "me": null}', '{"t": {"state": "started"}, "me": {"st": "refunded", "prize": 0}}',
		'{"t": {"state": "done", "outcome": %s}, "me": {"st": "won", "prize": 0}}' % won, '{"t": {"state": "done", "outcome": %s}}' % won,
		'{"t": {"state": "done", "outcome": {"win_team": 0, "prize_each": 40, "winners": ["q"]}}, "me": {"st": "lost", "prize": 0}}',
		'{"t": {"state": "refunded", "outcome": {"win_team": -1, "prize_each": 0, "winners": [], "why": "split"}}, "me": {"st": "refunded", "prize": 0}}',
		'{"t": "x", "me": "y"}', "{}", '{"t": {"state": "open"}, "me": {"st": "paid"}}', '{"t": {"outcome": []}, "me": {"st": "won", "prize": "9"}}',
		'{"t": {"state": "done", "outcome": %s}, "me": {"st": "won", "prize": 41.7}}' % won,
		'{"t": {"state": "done", "outcome": %s}, "me": {"st": "won", "prize": true}}' % won,
		'{"t": {"state": "done", "outcome": %s}, "me": {"st": "", "prize": 50}}' % won,
	]
	var res: Array = []
	for text: String in cases:
		for fee: int in [20, 0]:
			res.append({"data": text, "fee": fee, "out": Api.call("page_line", _val(text, false), me, fee)})
	return res


func _invite_shows() -> Array:
	var now := 1796484327693
	var ttl: int = Api.get_script_constant_map()["INVITE_TTL_MS"]
	var cards := ['{"tid": "t1", "host": "h1", "invited": %d}' % (now - 1000), '{"tid": "t1", "host": "h1", "invited": %d}' % (now - ttl),
		'{"tid": "t1", "host": "h1", "invited": %d}' % (now - ttl - 1), '{"tid": "t1", "host": "h1", "invited": 0}', '{"tid": "t1", "host": "h1"}',
		'{"tid": "t1", "host": "h1", "invited": -5}', '{"tid": "t1", "host": "h1", "invited": %d}' % (now + 5000), '{"tid": "t1", "host": ""}',
		'{"tid": "t1"}', "{}", '{"tid": "t1", "host": "me", "invited": %d}' % now, '{"host": "h1", "invited": "%d"}' % (now - 10),
		'{"host": "h1", "invited": true}', '{"host": "h1", "invited": %d.5}' % (now - 1000)]
	var flags := [[false, true, false], [true, true, false], [false, false, false], [false, true, true], [true, false, true]]
	var res: Array = []
	for text: String in cards:
		for ints: bool in [true, false]:
			var got: Array = []
			for f: Array in flags:
				got.append(Api.call("invite_shows", _val(text, ints), "me", f[0], f[1], f[2], now))
			res.append({"card": text, "ints": ints, "me": "me", "now": now, "flags": flags, "out": got})
	return res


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


## The requests sent since the last step: [method, the path from /v1 on, signed, the body's text].
func _sent(base: String) -> Array:
	var res: Array = []
	for req: Dictionary in sent:
		var signed := false
		for h: String in req.headers as PackedStringArray:
			signed = signed or h.begins_with("X-WA-Sig: ")
		res.append([String(req.method), String(req.url).trim_prefix(base), signed, String(req.body)])
	sent.clear()
	return res


## paid as JSON.stringify writes it (sorted keys), its started_ms (Time.get_ticks_msec()) written "ticks".
func _paid_text(api: Node) -> String:
	var p: Dictionary = (api.get("paid") as Dictionary).duplicate(true)
	if p.get("started_ms") is int:
		p.started_ms = "ticks"
	return JSON.stringify(p)


## The Cloud's room state for a step: the fields as cloud.gd keeps them ({"room_tid", "join": _join, "join_state",
## "group", "in_session", "session_multi", "left_room": _left_room with "fresh" true for a room left a moment ago});
## the step then records what Cloud answers (room_tid, join_state, joining_code(), room_started_code(), in_session,
## session_multi, group), which the C# test's ICloudLink gives back.
func _set_cloud(state: Dictionary) -> Dictionary:
	cloud.set("room_tid", String(state.get("room_tid", "")))
	cloud.set("_join", state.get("join", {}))
	cloud.set("join_state", String(state.get("join_state", "")))
	cloud.set("group", state.get("group", {}))
	cloud.set("in_session", bool(state.get("in_session", false)))
	cloud.set("session_multi", bool(state.get("session_multi", false)))
	var left: Dictionary = (state.get("left_room", {}) as Dictionary).duplicate(true)
	if left.has("fresh"):
		left.ms = Time.get_ticks_msec() if bool(left.fresh) else Time.get_ticks_msec() - 20000
		left.erase("fresh")
	cloud.set("_left_room", left)
	return {"room_tid": cloud.get("room_tid"), "join_state": cloud.get("join_state"), "joining_code": cloud.call("joining_code"),
		"room_started_code": cloud.call("room_started_code"), "in_session": cloud.get("in_session"),
		"session_multi": cloud.get("session_multi"), "group": JSON.stringify(cloud.get("group"))}


func _calls() -> Array:
	var base: String = Api.call("base_url")
	var card := '{"tid": "t6", "fee": 20, "code": "777777", "host": "%s", "size": 1, "name": "DUEL"}' % HOST
	var won := '{"win_team": 1, "prize_each": 40, "winners": ["%s", "q"]}' % me
	var lost := '{"win_team": 0, "prize_each": 40, "winners": ["q"]}'
	var page_won := '{"ok": true, "t": {"state": "done", "outcome": %s}, "players": [], "me": {"st": "won", "team": 1, "prize": 41}}' % won
	var host_paid := '{"tid": "t9", "role": "host", "fee": 10, "code": "111111", "host": "%s", "size": 2, "name": "R", "public": true, "started": false}' % me
	var player_paid := '{"tid": "t8", "role": "player", "fee": 10, "code": "222222", "host": "%s", "size": 2, "name": "R", "public": true, "started": false}' % HOST
	var started := '{"tid": "t5", "fee": 20, "role": "player", "code": "1", "started": true, "team": 1}'
	var now_unix := int(Time.get_unix_time_from_system() * 1000.0)
	var c_room := {"room_tid": "t9", "group": {"members": [{"id": me, "team": 0, "slot": 0}, {"id": HOST, "team": 1, "slot": 1}]}}
	var scenarios := [
		# [name, steps]; a step: {"do": "paid" | "coins" | "active" | "cloud" | "beat_t" | "settings" | "call", ...}
		["create", [
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "777777", "name": "  ", "size": 2, "fee": 30, "rules": "%s", "public": true, "pw": false}' % "x".repeat(301),
				"answers": [[200, '{"ok": true, "tid": "abcdef0123456789", "coins": 170}']]}]],
		["create_names", [
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "1", "name": "nightfox21’s room for friday nights", "size": 1, "fee": 5, "rules": "%s"}' % "r".repeat(300),
				"answers": [[200, '{"ok": true, "tid": "0000000000000001", "coins": 10, "win_coins": 4}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "2", "name": "  \'\'a b\'\'  ", "size": 4.0, "fee": "50", "public": null, "pw": true}',
				"answers": [[200, '{"ok": true, "tid": "0000000000000002", "coins": 5}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{"name": "é😀 Ölbar", "size": "2", "fee": 20.9, "rules": "", "public": false}',
				"answers": [[200, '{"ok": true, "tid": "0000000000000003"}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{}', "answers": [[200, '{"ok": true, "tid": "0000000000000004", "coins": "9"}']]}]],
		["create_refused", [
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "3", "name": "R", "size": 1, "fee": 7}', "answers": [[400, '{"ok": false, "err": "bad"}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "3", "name": "R", "size": 1, "fee": 5}', "answers": [[402, '{"ok": false, "err": "coins", "coins": 3}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "3", "name": "R", "size": 1, "fee": 5}', "answers": [[200, '{"ok": true, "coins": 50}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "3", "name": "R", "size": 1, "fee": 5}', "answers": [[200, '{"ok": true, "tid": "", "coins": 49}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "3", "name": "R", "size": 1, "fee": 5}', "answers": [[200, '{"ok": true, "tid": 12, "coins": 48}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "3", "name": "R", "size": 1, "fee": 5}', "answers": [[409, '{"ok": false, "err": "busy"}']]},
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "3", "name": "R", "size": 1, "fee": 5}', "answers": []},
			{"do": "call", "fn": "create_challenge", "arg": '{"code": "3", "name": "R", "size": 1, "fee": 5}', "answers": [[200, "<html>"]]}]],
		["join", [
			{"do": "coins", "n": 200, "win": 30},
			{"do": "call", "fn": "join_challenge", "arg": card, "answers": [[200, '{"ok": true, "coins": 180}']]},
			{"do": "call", "fn": "join_challenge", "arg": '{"tid": "t7"}', "answers": [[200, '{"ok": true, "coins": 175, "win_coins": 30}']]},
			{"do": "call", "fn": "join_challenge", "arg": '{"tid": "t8", "fee": 15.0, "code": "x", "host": "h", "size": "4", "name": "N"}', "answers": [[402, '{"ok": false, "err": "coins"}']]},
			{"do": "call", "fn": "join_challenge", "arg": '{"tid": "t8", "fee": 15, "size": 2}', "answers": [[409, '{"ok": false, "err": "full"}']]},
			{"do": "call", "fn": "join_challenge", "arg": '{"tid": "t8", "fee": 15, "size": 2}', "answers": []}]],
		["start", [
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "start_challenge", "arg": '[{"id": "h", "team": 0}, {"id": "p1", "team": 0}, {"id": "p2", "team": 1}]',
				"answers": [[409, '{"ok": false, "err": "unpaid", "ids": ["p2"]}']]},
			{"do": "call", "fn": "start_challenge", "arg": '[{"id": "h", "team": 0}, {"id": "p2", "team": 1}]', "answers": [[200, '{"ok": true, "pot": 20, "coins": 30}']]},
			{"do": "call", "fn": "start_challenge", "arg": '[{"id": "h", "team": 0}, {"id": "p2", "team": 1}]', "answers": [[200, '{"ok": true, "pot": 20, "coins": 25}']]}]],
		["start_ui3", [
			{"do": "coins", "n": 50, "win": -1},
			{"do": "paid", "value": '{"tid": "T1", "started": true}'},
			{"do": "call", "fn": "start_challenge", "arg": '["a", "b"]', "answers": [[200, '{"ok": true, "pot": 20, "coins": 40}']]},
			{"do": "call", "fn": "start_challenge", "arg": '["a", "b"]', "answers": [[402, '{"ok": false, "err": "coins"}']]}]],
		["start_none", [
			{"do": "call", "fn": "start_challenge", "arg": '[]', "answers": [[200, '{"ok": true}']]},
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "start_challenge", "arg": '[]', "answers": []},
			{"do": "call", "fn": "start_challenge", "arg": '[]', "answers": [[200, '{"ok": false}']]}]],
		["invite", [
			{"do": "call", "fn": "invite_all", "arg": "", "answers": [[200, '{"ok": true}']]},
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "invite_all", "arg": "", "answers": [[409, '{"ok": false, "err": "slow"}']]},
			{"do": "call", "fn": "invite_all", "arg": "", "answers": [[409, '{"ok": false, "err": "invited"}']]},
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "invite_all", "arg": "", "answers": [[200, '{"ok": true, "n": 4}']]},
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "invite_all", "arg": "", "answers": []}]],
		["drop", [
			{"do": "coins", "n": 100, "win": 20},
			{"do": "call", "fn": "drop_paid", "arg": "", "answers": [[200, '{"ok": true, "coins": 1}']]},
			{"do": "paid", "value": host_paid},
			{"do": "active", "tid": "t9"},
			{"do": "call", "fn": "drop_paid", "arg": "", "answers": [[200, '{"ok": true, "coins": 120}']]},
			{"do": "paid", "value": player_paid},
			{"do": "active", "tid": "t9"},
			{"do": "call", "fn": "drop_paid", "arg": "", "answers": [[200, '{"ok": true, "coins": 130, "win_coins": 20}']]},
			{"do": "paid", "value": player_paid},
			{"do": "active", "tid": "t8"},
			{"do": "call", "fn": "drop_paid", "arg": "", "answers": [[409, '{"ok": false, "err": "state"}']]},
			{"do": "call", "fn": "drop_paid", "arg": "", "answers": []},
			{"do": "paid", "value": player_paid},
			{"do": "call", "fn": "drop_paid", "arg": "", "answers": []},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "drop_paid", "arg": "", "answers": [[200, '{"ok": true, "coins": 1}']]},
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "close", "arg": "", "answers": [[200, '{"ok": true, "coins": 140}']]},
			{"do": "call", "fn": "leave_then", "arg": "", "answers": []},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "leave_then", "arg": "", "answers": []}]],
		["report_won", [
			{"do": "coins", "n": 200, "win": 0},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [1, false], "answers": [[200, '{"ok": true, "settled": true, "outcome": %s, "coins": 240}' % won], [200, page_won]]},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": [[200, '{"ok": true}']]}]],
		["report_prize_unread", [
			{"do": "coins", "n": 200, "win": 10},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [1, true], "answers": [[200, '{"ok": true, "settled": true, "outcome": %s, "coins": 240, "win_coins": 50}' % won]]}]],
		["report_lost", [
			{"do": "coins", "n": 200, "win": 10},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [1, false], "answers": [[200, '{"ok": true, "settled": true, "outcome": %s, "coins": 200}' % lost]]}]],
		["report_refunded", [
			{"do": "coins", "n": 180, "win": 10},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [-1, false], "answers": [[200, '{"ok": true, "settled": true, "outcome": {"win_team": -1, "prize_each": 0, "winners": [], "why": "draw"}, "coins": 200}']]}]],
		["report_waiting", [
			{"do": "coins", "n": 180, "win": 10},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [1, false], "answers": [[200, '{"ok": true, "settled": false, "coins": 180}']]}]],
		["report_odd", [
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": [[200, '{"ok": true, "settled": true, "outcome": [], "coins": 1}']]},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": [[200, '{"ok": true, "settled": true, "coins": 2}']]},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": [[200, '{"ok": true, "settled": 1, "outcome": %s, "coins": 3}' % won], [200, '{"ok": true, "t": {"state": "done"}}']]},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": [[200, '{"ok": true, "settled": true, "outcome": {"win_team": 1, "winners": ["%s"]}, "coins": 4}' % me], [500, '{"ok": false}']]},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": [[403, '{"ok": false, "err": "player"}']]},
			{"do": "paid", "value": started},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": []},
			{"do": "paid", "value": '{"tid": "t4", "fee": 20, "role": "host", "code": "1", "started": false}'},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": [[200, '{"ok": true}']]},
			{"do": "paid", "value": '{"tid": "t4", "fee": 20, "role": "host", "code": "1", "started": true, "reported": true}'},
			{"do": "call", "fn": "report_result", "arg": [0, false], "answers": [[200, '{"ok": true}']]}]],
		["beat", [
			{"do": "paid", "value": '{"tid": "b1", "role": "player", "code": "1", "fee": 5, "started": true}', "started_ago_ms": 0},
			{"do": "beat_t", "t": 0.0},
			{"do": "call", "fn": "_beat", "arg": 0.1, "answers": [[200, '{"ok": true, "state": "started"}']]},
			{"do": "call", "fn": "_beat", "arg": 10.0, "answers": []},
			{"do": "call", "fn": "_beat", "arg": 20.0, "answers": [[500, '{"ok": false, "err": "server"}']]},
			{"do": "call", "fn": "_beat", "arg": 30.0, "answers": [[200, '{"ok": true, "state": "refunded"}']]},
			{"do": "call", "fn": "_beat", "arg": 30.0, "answers": [[200, '{"ok": true}']]}]],
		["beat_ends_on_errors", [
			{"do": "paid", "value": '{"tid": "b2", "role": "host", "code": "1", "fee": 5, "started": true}', "started_ago_ms": 1000},
			{"do": "beat_t", "t": 0.0},
			{"do": "call", "fn": "_beat", "arg": 0.0, "answers": [[403, '{"ok": false, "err": "player"}']]},
			{"do": "call", "fn": "_beat", "arg": 30.0, "answers": []},
			{"do": "paid", "value": '{"tid": "b3", "role": "host", "code": "1", "fee": 5, "started": true}', "started_ago_ms": 1000},
			{"do": "beat_t", "t": 0.0},
			{"do": "call", "fn": "_beat", "arg": 0.0, "answers": [[404, '{"ok": false, "err": "none"}']]},
			{"do": "paid", "value": '{"tid": "b4", "role": "host", "code": "1", "fee": 5, "started": true}', "started_ago_ms": 1000},
			{"do": "beat_t", "t": 0.0},
			{"do": "call", "fn": "_beat", "arg": 0.0, "answers": [[409, '{"ok": false, "err": "state"}']]},
			{"do": "paid", "value": '{"tid": "b5", "role": "host", "code": "1", "fee": 5, "started": true}', "started_ago_ms": 1000},
			{"do": "beat_t", "t": 0.0},
			{"do": "call", "fn": "_beat", "arg": 0.0, "answers": []},
			{"do": "call", "fn": "_beat", "arg": 30.0, "answers": [[409, '{"ok": false, "err": "slow"}']]}]],
		["beat_none", [
			{"do": "paid", "value": '{"tid": "b6", "role": "host", "code": "1", "fee": 5, "started": true}', "started_ago_ms": 30 * 60 * 1000 + 1},
			{"do": "beat_t", "t": 0.0},
			{"do": "call", "fn": "_beat", "arg": 1.0, "answers": [[200, '{"ok": true, "state": "started"}']]},
			{"do": "paid", "value": '{"tid": "b7", "role": "host", "code": "1", "fee": 5, "started": true, "reported": true}', "started_ago_ms": 0},
			{"do": "call", "fn": "_beat", "arg": 1.0, "answers": [[200, '{"ok": true, "state": "started"}']]},
			{"do": "paid", "value": '{"tid": "b8", "role": "host", "code": "1", "fee": 5, "started": false}'},
			{"do": "call", "fn": "_beat", "arg": 1.0, "answers": [[200, '{"ok": true, "state": "started"}']]},
			{"do": "paid", "value": '{"tid": "b9", "role": "host", "code": "1", "fee": 5, "started": true, "beat_over": true}', "started_ago_ms": 0},
			{"do": "call", "fn": "_beat", "arg": 1.0, "answers": [[200, '{"ok": true, "state": "started"}']]},
			{"do": "paid", "value": '{"tid": "ba", "role": "host", "code": "1", "fee": 5, "started": true}', "started_ago_ms": 0},
			{"do": "beat_t", "t": 5.0},
			{"do": "call", "fn": "_beat", "arg": 4.5, "answers": [[200, '{"ok": true, "state": "started"}']]},
			{"do": "call", "fn": "_beat", "arg": 0.5, "answers": [[200, '{"ok": true, "state": "started"}']]}]],
		["follow_host", [
			{"do": "coins", "n": 300, "win": 0},
			{"do": "cloud", "state": c_room},
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": [[200, '{"ok": true, "coins": 310}']]},
			{"do": "call", "fn": "room_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"room_tid": "other", "group": c_room.group}},
			{"do": "call", "fn": "room_paid", "arg": "", "answers": []},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": [[200, '{"ok": true, "coins": 310}']]},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []}]],
		["follow_player", [
			{"do": "cloud", "state": {"join": {"code": "222222"}, "join_state": "in", "group": {"members": [{"id": me, "team": 1, "slot": 2}, {"id": HOST, "team": 0, "slot": 0}, {"id": "s", "team": -1, "slot": 9}]}}},
			{"do": "paid", "value": player_paid},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"join": {"code": "222222"}, "join_state": "asking", "group": {}}},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "call", "fn": "room_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"join": {"code": "222222"}, "join_state": "in", "group": {"members": [{"id": me, "team": -1, "slot": 2}, {"id": HOST, "team": 0, "slot": 0}]}}},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"join": {"code": "222222"}, "join_state": "wrong"}},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": [[200, '{"ok": true, "coins": 310}']]}]],
		["follow_kept", [
			{"do": "cloud", "state": {"join": {"code": "333333", "started": true}, "join_state": ""}},
			{"do": "paid", "value": '{"tid": "t3", "role": "player", "code": "333333", "fee": 10, "size": 1, "started": false}'},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "call", "fn": "room_paid", "arg": "", "answers": []},
			{"do": "call", "fn": "match_starting", "arg": "", "answers": []},
			{"do": "call", "fn": "match_starting", "arg": "", "answers": []},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "call", "fn": "room_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"left_room": {"j": {"code": "444444", "started": true}, "fresh": true}}},
			{"do": "paid", "value": '{"tid": "t4", "role": "player", "code": "444444", "fee": 10, "size": 1, "started": false}'},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"left_room": {"j": {"code": "444444", "started": true}, "fresh": false}}},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": [[200, '{"ok": true}']]},
			{"do": "cloud", "state": {"left_room": {"j": {"code": "555555", "started": true}, "fresh": true}}},
			{"do": "paid", "value": '{"tid": "t5", "role": "host", "code": "555555", "fee": 10, "size": 1, "started": false}'},
			{"do": "call", "fn": "match_starting", "arg": "", "answers": []},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": [[200, '{"ok": true}']]}]],
		["follow_session", [
			{"do": "cloud", "state": {"in_session": true}},
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"session_multi": true}},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"room_tid": "t9"}},
			{"do": "call", "fn": "match_starting", "arg": "", "answers": []},
			{"do": "call", "fn": "room_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {}},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "call", "fn": "drop_paid", "arg": "", "answers": []}]],
		["follow_seats", [
			{"do": "cloud", "state": {"room_tid": "t9", "group": {"members": [{"id": me, "team": 0, "slot": 0}]}}},
			{"do": "paid", "value": host_paid},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"room_tid": "t9", "group": {"members": [{"id": me, "team": 1, "slot": 3}, {"id": "a", "team": 0, "slot": 0}, {"id": "b", "team": 0, "slot": 1}, {"id": "c", "team": 0, "slot": 2}, {"id": "d", "team": 1, "slot": 4}]}}},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []},
			{"do": "cloud", "state": {"room_tid": "t9", "group": {"members": [{"id": me, "team": "0", "slot": 0}, {"id": "a", "team": 1.0, "slot": 1}]}}},
			{"do": "call", "fn": "follow_paid", "arg": "", "answers": []}]],
		["invites", [
			{"do": "settings", "paid_invites": true, "blocked": [HOST_B]},
			{"do": "call", "fn": "take_invites", "arg": "[%s, %s, %s, %s, %s]" % [_inv("i1", HOST, now_unix), _inv("i1", HOST, now_unix),
				_inv("i2", HOST_B, now_unix), _inv("i3", me, now_unix), _inv("i4", HOST, now_unix, 0)], "answers": []},
			{"do": "call", "fn": "take_invites", "arg": "[%s]" % _inv("i1", HOST, now_unix), "answers": []},
			{"do": "call", "fn": "next_invite", "arg": true, "answers": []},
			{"do": "call", "fn": "next_invite", "arg": false, "answers": []},
			{"do": "call", "fn": "next_invite", "arg": false, "answers": []},
			{"do": "call", "fn": "take_invites", "arg": "[%s, %s, %s]" % [_inv("i5", HOST, now_unix - 5000), _inv("i6", HOST, now_unix - 1000),
				_inv("i7", HOST, 0)], "answers": []},
			{"do": "call", "fn": "take_invites", "arg": "[%s]" % _inv("i8", HOST, now_unix - 20 * 60 * 1000), "answers": []},
			{"do": "call", "fn": "next_invite", "arg": false, "answers": []},
			{"do": "settings", "paid_invites": false, "blocked": []},
			{"do": "call", "fn": "next_invite", "arg": false, "answers": []},
			{"do": "call", "fn": "take_invites", "arg": '"x"', "answers": []},
			{"do": "call", "fn": "take_invites", "arg": "[]", "answers": []},
			{"do": "call", "fn": "take_invites", "arg": '[5, null, {"tid": "i9"}, %s]' % _inv("i9", HOST_B, now_unix - 2000, 20), "answers": []},
			{"do": "settings", "paid_invites": true, "blocked": []},
			{"do": "call", "fn": "next_invite", "arg": false, "answers": []},
			{"do": "call", "fn": "next_invite", "arg": false, "answers": []}]],
	]
	var game: Node = root.get_node("Game")
	var saved_settings: Dictionary = (game.get("settings") as Dictionary).duplicate(true)
	var saved_blocked: Array = ((game.get("profile") as Dictionary).get("blocked", []) as Array).duplicate(true)
	var res: Array = []
	for sc: Array in scenarios:
		_set_cloud({})
		var api := _api()
		var emits := {"paid": 0, "coins": 0, "invites": 0}
		api.connect("paid_changed", func() -> void: emits.paid += 1)
		api.connect("coins_changed", func(_n: int) -> void: emits.coins += 1)
		api.connect("invites_changed", func() -> void: emits.invites += 1)
		var steps: Array = []
		for step: Dictionary in sc[1]:
			var rec := step.duplicate(true)
			match String(step.do):
				"paid":
					var p: Dictionary = _val(String(step.value), true)
					if step.has("started_ago_ms"):
						p.started_ms = Time.get_ticks_msec() - int(step.started_ago_ms)
					api.set("paid", p)
				"coins":
					api.call("_set_coins", int(step.n), int(step.win))
				"active":
					api.call("_set_active", String(step.tid))
				"cloud":
					rec["cloud"] = _set_cloud(step.state)
				"beat_t":
					api.set("_beat_t", float(step.t))
				"settings":
					game.get("settings").paid_invites = bool(step.paid_invites)
					var blocked: Array = []
					for id: String in step.blocked:
						blocked.append({"id": id, "name": "DAN", "t": 0})
					game.get("profile").blocked = blocked
				"call":
					for a: Array in step.answers:
						answers.append([int(a[0]), String(a[1])])
					rec.merge(_call(api, String(step.fn), step.arg), true)
					rec["sent"] = _sent(base)
					rec["answers_left"] = answers.size()
					answers.clear()
			rec["paid"] = _paid_text(api)
			rec["coins"] = api.get("coins")
			rec["win_coins"] = api.get("win_coins")
			rec["active"] = api.get("active_tid")
			rec["result_due"] = api.call("result_due")
			rec["invites"] = (api.get("invites") as Array).map(func(c: Dictionary) -> String: return String(c.tid))
			rec["beat_t"] = api.get("_beat_t")
			rec["queued"] = (api.get("_queue") as Array).size()
			rec["emits"] = emits.duplicate()
			steps.append(rec)
		res.append({"name": sc[0], "now_ms": now_unix, "steps": steps})
		api.free()
	game.set("settings", saved_settings)
	game.get("profile").blocked = saved_blocked
	_set_cloud({})
	return res


## An invite as /v1/lobby sends it (server/src/challenges.js card(), with its INVITE ALL time), as a JSON text.
func _inv(tid: String, host: String, invited: int, fee := 10) -> String:
	return '{"tid": "%s", "host": "%s", "host_name": "CARL", "name": "ROOM", "code": "121212", "fee": %d, "size": 1, "paid": 1, "total": 2, "pw": false, "rules": "", "created": %d, "invited": %d}' % [
		tid, host, fee, maxi(invited - 60000, 0), invited]


## One call of a scenario: what done / on_line / quit got and what it returned.
func _call(api: Node, fn: String, arg: Variant) -> Dictionary:
	var got: Array = []
	var rec := {}
	match fn:
		"create_challenge":
			api.call("create_challenge", _val(String(arg), true), func(ok: bool, d: Dictionary, err: String) -> void: got.append([ok, d, err]))
		"join_challenge":
			api.call("join_challenge", _val(String(arg), true), func(ok: bool, d: Dictionary, err: String) -> void: got.append([ok, d, err]))
		"start_challenge":
			api.call("start_challenge", _val(String(arg), true), func(ok: bool, d: Dictionary, err: String) -> void: got.append([ok, d, err]))
		"invite_all":
			api.call("invite_all", func(ok: bool, d: Dictionary, err: String) -> void: got.append([ok, d, err]))
		"drop_paid":
			api.call("drop_paid", func() -> void: got.append("done"))
		"close":
			api.notification(Node.NOTIFICATION_WM_CLOSE_REQUEST)
		"leave_then":
			api.call("leave_then", func() -> void: got.append("quit"))
		"report_result":
			api.call("report_result", int(arg[0]), bool(arg[1]), func(x: String) -> void: got.append(x))
		"_beat":
			api.call("_beat", float(arg))
		"follow_paid":
			api.call("follow_paid")
		"match_starting":
			api.call("match_starting", cloud)
		"room_paid":
			var p: Dictionary = api.call("room_paid", cloud)
			rec["ret"] = JSON.stringify(p)
			rec["ret_is_paid"] = is_same(p, api.get("paid"))
		"take_invites":
			api.call("take_invites", _val(String(arg), true))
		"next_invite":
			rec["ret"] = JSON.stringify(api.call("next_invite", bool(arg)))
		_:
			_fail("no such call: " + fn)
	rec["done"] = JSON.stringify(got)
	return rec
