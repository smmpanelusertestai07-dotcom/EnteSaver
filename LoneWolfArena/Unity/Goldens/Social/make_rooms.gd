extends SceneTree
## Goldens of the social lane's rooms protocol ON MAIN: what the Godot game's own cloud.gd on main gives for
## the custom rooms' wire, for the C# tests to compare with (CloudRoomsMainGoldenTests): the versions the rooms'
## messages carry and the rooms' timings (the scripts' constants), the password's key and tags, what a host signs in its answer (with the gun numbers "wv" main added), the gun numbers' checks, the
## ask a joiner publishes (as _tick_room makes it) and the answer a host publishes to an ask (as _on_room_ask
## makes it), each payload byte for byte as it goes on the relay. Run with the real Godot 4.7.2, against the
## worktree's Godot game (main), with the lane's own user folder (it refuses to start without XDG_DATA_HOME:
## _not_own_user_folder; it writes nothing there):
##   XDG_DATA_HOME=<scratch>/social/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Social/make_rooms.gd -- <output folder>
## (check it first with --check-only: a script that does not compile makes Godot run the game.)
## It writes rooms_main.txt into the output folder (LoneWolfArena/Unity/Goldens/Social). Every line is a note
## ("# ...") or one case: <fn> TAB <args JSON> TAB <out JSON>, as make_social.gd writes them (a number with no
## ".", "e" or "E" is an int, any other a float; JSON with every digit, dictionaries in Godot's order).
## The ask and the answer are caught where cloud.gd hands them to the relay (_publish_json), by a copy of
## cloud.gd made here that keeps them (Spy). A signed answer is signed with a key made for the run: its "sig"
## is checked here against that key and written "<signs: TEXT>", its "pk" "<pk>", so no key is ever written.
## The game's scripts are loaded by path once the autoloads exist: a script run with -s is compiled before
## them, so it never names the game's classes itself.

const MAIN := "ead26469"
const ID_A := "0123456789abcdef0123456789abcdef"
const ID_B := "fedcba9876543210fedcba9876543210"
## A stand-in for a public key where only its text matters (never loaded): an asker's id is its SHA-256.
const PK_TEXT := "-----BEGIN PUBLIC KEY-----\nNOT/A+REAL=KEY\n-----END PUBLIC KEY-----\n"
const SEC := "QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVo+/w=="

var out_dir := ""
var G: Node
var Cl: GDScript
var Spy: GDScript
var key: CryptoKey
var _lines: Array = []
var _bad := 0


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so
		# nothing of the game reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_rooms: %s; run it with XDG_DATA_HOME=<scratch>/social/xdg" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not DirAccess.dir_exists_absolute(args[0]):
		printerr("make_rooms: give the output folder (it must exist) after --")
		quit(2)
		return
	out_dir = args[0]
	create_timer(120.0).timeout.connect(func() -> void:
		printerr("make_rooms: did not finish (an error above stopped it)")
		quit(3))
	process_frame.connect(_run, CONNECT_ONE_SHOT)


## Why this run's user folder is not one of its own ("" when it is): make_social.gd's guard.
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set (Godot would use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _run() -> void:
	G = root.get_node("Game")
	Cl = load("res://scripts/cloud.gd")
	Spy = GDScript.new()
	Spy.source_code = "extends \"res://scripts/cloud.gd\"\n\nvar said: Array = []\n\n\nfunc _publish_json(topic: String, d: Dictionary) -> void:\n\tsaid.append([topic, JSON.stringify(d)])\n"
	if Spy.reload() != OK:
		printerr("make_rooms: the copy of cloud.gd that keeps what it publishes does not compile")
		quit(1)
		return
	key = Crypto.new().generate_rsa(2048)
	_fresh_game()
	_lines = [
		"# Wolf Arena social goldens: scripts/cloud.gd's custom rooms on the wire, on main %s, made by Goldens/Social/make_rooms.gd (Godot %s)." % [MAIN, Engine.get_version_info().string],
		"# A case a line: <fn> TAB <args JSON> TAB <out JSON>; a number without \".\", \"e\" or \"E\" is an int (long), any other a float (double), with every digit.",
		"# Dictionaries keep Godot's order; INF is spelled 1e99999. A payload is the text cloud.gd hands the relay (JSON.stringify: keys sorted). See make_rooms.gd for how each case is made."]
	_consts()
	_helpers()
	_asks()
	_answers()
	_fresh_game()
	if _bad > 0:
		printerr("make_rooms: %d checks failed, nothing written" % _bad)
		quit(1)
		return
	var path := out_dir.path_join("rooms_main.txt")
	var file := FileAccess.open(path, FileAccess.WRITE)
	if file == null:
		printerr("make_rooms: cannot write rooms_main.txt")
		quit(1)
		return
	file.store_string("\n".join(PackedStringArray(_lines)) + "\n")
	file.close()
	print("make_rooms: %d lines (main %s)" % [_lines.size(), MAIN])
	quit(0)


# ---------------------------------------------------------------- helpers

func _fresh_game() -> void:
	var consts := (G.get_script() as GDScript).get_script_constant_map()
	G.settings = (consts["DEFAULT_SETTINGS"] as Dictionary).duplicate(true)
	G.profile = (consts["DEFAULT_PROFILE"] as Dictionary).duplicate(true)


func _note(text: String) -> void:
	_lines.append("# " + text)


func _case(fn: String, args: Array, out: Variant) -> void:
	_lines.append("%s\t%s\t%s" % [fn, JSON.stringify(args, "", false, true), JSON.stringify(out, "", false, true)])


func _check(ok: bool, what: String) -> void:
	if not ok:
		_bad += 1
		printerr("make_rooms: check failed: " + what)


## A value as it comes off the wire: through JSON (every number a float), dictionaries in order.
func _wire(v: Variant) -> Variant:
	return JSON.parse_string(JSON.stringify(v, "", false))


## A Cloud that keeps what it publishes (never in the tree: no _ready, no link).
func _spy() -> Node:
	return Spy.new()


# ---------------------------------------------------------------- the versions and timings

## const: args [script, name]; out the script's constant on main: the versions a room's messages carry (the
## topics' root, the rules' text "rv", the gun numbers "wv", the card's "sv" SIGNS) and the rooms' and room
## groups' timings and limits.
func _consts() -> void:
	_note("const(script, name): the rooms protocol's versions and timings on main")
	var maps := {
		"cloud.gd": Cl.get_script_constant_map(),
		"net_rooms.gd": (load("res://scripts/net_rooms.gd") as GDScript).get_script_constant_map(),
		"room_rules.gd": (load("res://scripts/room_rules.gd") as GDScript).get_script_constant_map(),
		"weapons.gd": (load("res://scripts/weapons.gd") as GDScript).get_script_constant_map(),
	}
	for p: Array in [["cloud.gd", "ROOT"], ["net_rooms.gd", "SIGNS"], ["room_rules.gd", "TEXT_V"], ["weapons.gd", "NUMBERS_V"],
			["cloud.gd", "JOIN_TIMEOUT_MS"], ["cloud.gd", "ANSWER_WAIT_MS"], ["cloud.gd", "ROOM_SIGNED"],
			["cloud.gd", "REJOIN_TIMEOUT_MS"], ["cloud.gd", "HELD_GAP_MS"], ["cloud.gd", "AWAY_ASKERS"], ["cloud.gd", "AWAY_NEW"],
			["cloud.gd", "ROOM_RULES"], ["cloud.gd", "GROUP_MAX"], ["cloud.gd", "GROUP_BEAT_S"], ["cloud.gd", "GROUP_TIMEOUT_MS"],
			["cloud.gd", "GROUP_SLOW_BEAT_S"], ["cloud.gd", "GROUP_SLOW_TIMEOUT_MS"], ["cloud.gd", "GROUP_RATE"],
			["cloud.gd", "GROUP_JOIN_S"]]:
		var m: Dictionary = maps[p[0]]
		_check(m.has(p[1]), "const: %s has no %s" % [p[0], p[1]])
		_case("const", p, m.get(p[1]))


# ---------------------------------------------------------------- the password's key and tags, the texts

func _helpers() -> void:
	var c: Node = _spy()
	_note("room_key(code, pin): the password's key (_room_key), in hex")
	for p: Array in [["123456", "4321"], ["123456", ""], ["000000", "0"], ["999999", "12345678901234567890"], ["654321", "4321"], ["123456", "43210"]]:
		_case("room_key", p, (c._room_key(String(p[0]), String(p[1])) as PackedByteArray).hex_encode())
	_note("room_tag(key hex, what, sender): _room_tag; an empty key as Godot's HMAC answers it")
	var k: PackedByteArray = c._room_key("123456", "4321")
	for p: Array in [[k.hex_encode(), "ask", ID_B], [k.hex_encode(), "rin" + SEC, ID_A], [k.hex_encode(), "inv", ID_A],
			[k.hex_encode(), "rules[1,5,false]", ID_A], [k.hex_encode(), "", ""], ["", "ask", ID_B]]:
		_case("room_tag", p, c._room_tag(String(p[0]).hex_decode(), String(p[1]), String(p[2])))
	c.free()
	_note("room_answer_text(kind, code, to, an, full, sec, hn, wv): what a host signs in its answer (main: wv)")
	for p: Array in [["rin", "123456", ID_B, "0a1b2c3d", false, SEC, 7, 2], ["rin", "123456", ID_B, "0a1b2c3d", false, SEC, -1, 2],
			["rno", "123456", ID_B, "0a1b2c3d", true, "", -1, 2], ["rno", "123456", ID_B, "0a1b2c3d", false, "", -1, -1],
			["rwait", "654321", ID_A, "ffffffffffffffff", false, "", -1, -1], ["rend", "654321", ID_A, "", false, "", -1, 0],
			["rin", "123456", ID_B, "0a1b2c3d", false, SEC, 0, 9007199254740993]]:
		_case("room_answer_text", p, Cl.room_answer_text(p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7]))
	_note("same_numbers(d) and answer_other_numbers(d): a handshake's or an answer's gun numbers, d off the wire")
	for d: Variant in _wire([{}, {"wv": 3}, {"wv": 4}, {"wv": "4"}, {"wv": 4.5}, {"wv": null}, {"wv": true}, {"wv": -4},
			{"wv": 0}, {"t": "rin"}, {"t": "rin", "wv": 3}, {"t": "rin", "wv": 4}, {"t": "rno"}, {"t": "rno", "wv": 3},
			{"t": "rno", "wv": 4}, {"t": "rno", "full": true, "wv": 1}, {"t": "rwait", "wv": 4}, {"t": "rend", "wv": "x"}]):
		_case("same_numbers", [d], Cl.same_numbers(d))
		_case("answer_other_numbers", [d], Cl.answer_other_numbers(d))
	_note("answer_wv(msg, says_wv): a host's answer with its gun numbers when its asker said its own")
	for p: Array in [[{"t": "rno", "from": ID_A, "code": "123456"}, true], [{"t": "rno", "from": ID_A, "code": "123456"}, false],
			[{"t": "rin", "from": ID_A, "code": "123456", "wv": 7}, true], [{}, true]]:
		_case("answer_wv", p, Cl._answer_wv((p[0] as Dictionary).duplicate(true), bool(p[1])))


# ---------------------------------------------------------------- the ask

## ask: args [my_id, pk, name, bundle, code, pin, an]: a joiner asking (_join as join_room makes it, the nonce
## given), its profile's name and outfit; out [topic, payload]: what its _tick_room publishes, once.
func _asks() -> void:
	_note("ask(my_id, pk, name, bundle, code, pin, an): the ask _tick_room publishes on the room's topic")
	for p: Array in [[ID_B, PK_TEXT, "SWIFTWOLF42", "default", "123456", "4321", "0a1b2c3d4e5f6071"],
			[ID_B, PK_TEXT, "JOINER", "neon", "654321", "", "ffffffffffffffff"],
			[ID_A, "", "", "default", "000000", "0", ""],
			[ID_A, PK_TEXT, "NAME \"Q\" \\ /", "default", "999999", "12345678", "0123456789abcdef"]]:
		_fresh_game()
		G.profile.name = p[2]
		G.profile.bundle = p[3]
		var c: Node = _spy()
		c.my_id = p[0]
		c._pk_pem = p[1]
		c._join = {"code": p[4], "key": c._room_key(String(p[4]), String(p[5])), "t": Time.get_ticks_msec(), "ask_t": 0.0,
			"pw": String(p[5]) != "", "an": p[6], "host": "", "pk": ""}
		c.join_state = "asking"
		c._tick_room(0.016)
		var said: Array = c.said
		_check(said.size() == 1, "ask: one publish (%d)" % said.size())
		_case("ask", p, said[0] if said.size() == 1 else null)
		c.free()
	_fresh_game()


# ---------------------------------------------------------------- the answer

## answer: args [host, ask]: a host (its id, room code, password, rules, KICKed ids, the player already in its
## room's 1 vs 1) hears `ask` (a payload as the relay hands it) on its room's topic; out [topic, payload] of what
## it publishes (null: nothing). A signed payload's "sig" is checked here and its text (JSON) written
## "<signs: TEXT>" in the payload, its "pk" "<pk>": the rest of the payload as it went.
## The host keeps no group (its room has no places: the plain "rin" of a 1 vs 1), so nothing random is in it.
func _answers() -> void:
	_note("answer(host, ask payload): what a host's _on_room_ask publishes (signed: sig \"<signs: TEXT>\", pk \"<pk>\"), null when nothing")
	var b_id := PK_TEXT.sha256_text().left(32)
	var c0: Node = _spy()
	var right: String = c0._room_tag(c0._room_key("123456", "4321"), "ask", b_id)
	var wrong: String = c0._room_tag(c0._room_key("123456", "0000"), "ask", b_id)
	c0.free()
	var host := {"id": ID_A, "code": "123456", "pin": "4321", "rules": {}, "kicked": [], "guest": {}}
	var ask := {"t": "ask", "from": b_id, "name": "SWIFTWOLF42", "bundle": "default", "pk": PK_TEXT, "mac": right, "rv": 1,
		"an": "0a1b2c3d4e5f6071", "hv": 1, "wv": 4}
	var cases: Array = [
		[host, ask],
		[host, _with(ask, {"mac": wrong})],
		[host, _with(ask, {"wv": 3})],
		[host, _without(ask, ["wv"])],
		[host, _without(ask, ["rv", "hv", "wv"])],
		[host, _without(ask, ["an"])],
		[host, _with(ask, {"an": "not hex"})],
		[host, _with(ask, {"name": "josé the 3rd"})],
		[host, _with(ask, {"bundle": "not a bundle"})],
		[host, _with(ask, {"from": ID_B})],
		[host, _with(ask, {"t": "asks"})],
		[_with(host, {"kicked": [b_id]}), ask],
		[_with(host, {"guest": {"id": ID_B, "name": "OTHER"}}), ask],
		[_with(host, {"guest": {"id": b_id, "name": "SWIFTWOLF42"}}), ask],
		[_with(host, {"pin": ""}), _with(ask, {"mac": c0_tag("123456", "", b_id)})],
	]
	for p: Array in cases:
		_fresh_game()
		var h: Dictionary = p[0]
		var c: Node = _spy()
		c.my_id = h.id
		c._key = key
		c._pk_pem = key.save_to_string(true)
		c.room_code = h.code
		c.room_pin = h.pin
		c.room_rules = (h.rules as Dictionary).duplicate(true)
		c.room_guest = (h.guest as Dictionary).duplicate(true)
		for id: String in h.kicked:
			c._room_kicked[id] = true
		var payload := JSON.stringify(p[1])
		c._on_room_ask(JSON.parse_string(payload))
		var said: Array = c.said
		_check(said.size() <= 1, "answer: one publish at most")
		var out: Variant = null
		if said.size() == 1:
			var raw := String(said[0][1])
			var d: Dictionary = JSON.parse_string(raw)
			if d.has("sig"):
				var to := String(String(said[0][0]).get_file())
				var text: String = Cl.room_answer_text(String(d.t), String(h.code), to, String(d.an), bool(d.get("full", false)),
					String(d.get("sec", "")), Cl.answer_counter(d.get("hn")), Cl.answer_counter(d.get("wv")))
				_check(String(d.pk) == key.save_to_string(true), "answer: the host's key")
				_check(Crypto.new().verify(HashingContext.HASH_SHA256, text.sha256_buffer(), Marshalls.base64_to_raw(String(d.sig)), key),
					"answer: signed over room_answer_text")
				# (in the payload's own text, the rest of it byte for byte)
				raw = raw.replace(JSON.stringify(String(d.sig)), JSON.stringify("<signs: %s>" % text))
				raw = raw.replace(JSON.stringify(String(d.pk)), JSON.stringify("<pk>"))
			out = [said[0][0], raw]
		_case("answer", [h, payload], out)
		c.free()
	_fresh_game()


func c0_tag(code: String, pin: String, sender: String) -> String:
	var c: Node = _spy()
	var t: String = c._room_tag(c._room_key(code, pin), "ask", sender)
	c.free()
	return t


func _with(base: Dictionary, changes: Dictionary) -> Dictionary:
	var d := base.duplicate(true)
	for k: String in changes:
		d[k] = changes[k]
	return d


func _without(base: Dictionary, keys: Array) -> Dictionary:
	var d := base.duplicate(true)
	for k: String in keys:
		d.erase(k)
	return d
