extends SceneTree
## Goldens of the social lane's port (PLAN 3.5): what the Godot game's own code gives for the inputs
## below, for the C# tests to compare with. Run with the real Godot 4.7.2, against the worktree's
## Godot game at the pin, with the lane's own user folder (the run writes and deletes user://chat.json,
## .bak and .tmp there, so it refuses to start without XDG_DATA_HOME: _not_own_user_folder):
##   XDG_DATA_HOME=<scratch>/social/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Social/make_social.gd -- <output folder>
## (check it first with --check-only: a script that does not compile makes Godot run the game.)
## It writes into the output folder (LoneWolfArena/Unity/Goldens/Social):
##   cloud_social.txt     cloud.gd, the social lane's sections: team bytes, every signed message text,
##                        career and card helpers, card JSON, room answer texts, GROUP CODE, looks
##   net_rooms.txt        net_rooms.gd's static helpers (rank_of, my_fields included) and room card JSON
##   net_group.txt        net_group.gd's static helpers
##   net_chat.txt         net_chat.gd's static helpers (open_message's checks of a friend's message
##                        included), a run of the friends' store (what it wrote:
##                        chat/godot_wrote.chat.json) and what it reads from each chat/*.chat.json
##   net_match.txt        net_match.gd: its numbers, allowed(), skip_ms()
##   net_team_match.txt   net_team_match.gd: its numbers, fill_s()
##   signed.txt           cards and messages signed with a key made for the run, and what the checks
##                        of net_rooms.gd and cloud.gd say of them
##   chat/                chat.json files: the one Godot wrote and the inputs read
## Every .txt line is a note ("# ...") or one case:  <fn> TAB <args> TAB <out>
## args is the JSON of the argument list, out the JSON of the result (JSON.stringify without sorting:
## dictionaries in the order Godot holds them; with full precision: a float keeps every digit, where
## the default would keep 15 and change the value). A number with no ".", "e" or "E" in it is an int
## (C# long), any other a float (double): the types Godot called with and gave back.
## Godot's JSON spells INF 1e99999 and -INF -1e99999, and writes a control character in a string raw,
## except \b \t \n \f \r and U+000B, which it writes as "\v" (not JSON: SocialGolden reads it).
## A signature in a deterministic file reads "<signs: TEXT>" and an RSA-wrapped text "<enc: TEXT>":
## each was checked here against the key that made it (the C# tests sign with the same placeholder).
## open_message's cases (net_chat.txt) go the other way: their keys are placeholders the C# test
## fills in with keys of its own (_fill), so no private key is ever written.
## The game's scripts are loaded by path once the autoloads exist: a script run with -s is compiled
## before them, so it never names the game's classes (Cloud, NetRooms ...) itself.

const PIN := "19eeff1"
const ID_A := "0123456789abcdef0123456789abcdef"
const ID_B := "fedcba9876543210fedcba9876543210"
const ID_C := "00000000000000000000000000000000"
const ID_D := "abcdefabcdefabcdefabcdefabcdef01"
const GID := "00112233445566778899aabbccddeeff"
const SEC := "QUJDREVGR0hJSktMTU5PUFFSU1RVVldYWVo+/w=="
## A stand-in for a public key where only its text matters (never loaded).
const PK_TEXT := "-----BEGIN PUBLIC KEY-----\nNOT/A+REAL=KEY\n-----END PUBLIC KEY-----\n"
const T0 := 1793800000
## chat.json times: far in the past (gone at any run after 2023-11-15) or far ahead (kept until 2096),
## so what NetChat keeps does not depend on the day of the run.
const OLD := 1700000000
const AHEAD := 4000000000

var out_dir := ""
var G: Node
var Cl: GDScript
var NR: GDScript
var NG: GDScript
var NC: GDScript
var NM: GDScript
var TM: GDScript
var RR: GDScript
var key: CryptoKey
var key2: CryptoKey
var pk_real := ""
var pk2_real := ""
var _lines := {}
var _files := {}
var _bad := 0


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# The game's autoloads are made but not yet in the tree: taken out, they never start, so
		# nothing of the game reads or writes that folder either.
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_social: %s; run it with XDG_DATA_HOME=<scratch>/social/xdg (it writes and deletes user://chat.json)" % why)
		quit(2)
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or not DirAccess.dir_exists_absolute(args[0]):
		printerr("make_social: give the output folder (it must exist) after --")
		quit(2)
		return
	out_dir = args[0]
	create_timer(120.0).timeout.connect(func() -> void:
		printerr("make_social: did not finish (an error above stopped it)")
		quit(3))
	process_frame.connect(_run, CONNECT_ONE_SHOT)


## Why this run's user folder is not one of its own ("" when it is). The run deletes and writes
## user://chat.json (_user_clear, _put), so it never runs in the machine's shared default folder
## (~/.local/share/godot/app_userdata/Wolf Arena), whose saves belong to every Godot run on the
## machine (Tools/AGENTS.txt, THE MACHINE).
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
	NR = load("res://scripts/net_rooms.gd")
	NG = load("res://scripts/net_group.gd")
	NC = load("res://scripts/net_chat.gd")
	NM = load("res://scripts/net_match.gd")
	TM = load("res://scripts/net_team_match.gd")
	RR = load("res://scripts/room_rules.gd")
	key = Crypto.new().generate_rsa(2048)
	key2 = Crypto.new().generate_rsa(2048)
	pk_real = key.save_to_string(true)
	pk2_real = key2.save_to_string(true)
	_fresh_game()
	_cloud_social()
	_net_rooms()
	_net_group()
	_net_chat()
	_net_match()
	_net_team_match()
	_signed()
	_fresh_game()
	if _bad > 0:
		printerr("make_social: %d checks failed, nothing written" % _bad)
		quit(1)
		return
	var n := 0
	for f: String in _lines:
		_write(f + ".txt", "\n".join(PackedStringArray(_lines[f])) + "\n")
		n += (_lines[f] as Array).size()
	for name: String in _files:
		_write(name, _files[name])
	print("make_social: %d lines in %d files, %d chat files (pin %s)" % [n, _lines.size(), _files.size(), PIN])
	quit(0)


# ---------------------------------------------------------------- helpers

func _head(f: String, what: String) -> void:
	_lines[f] = [
		"# Wolf Arena social goldens: %s at the Godot pin %s, made by Goldens/Social/make_social.gd (Godot %s)." % [what, PIN, Engine.get_version_info().string],
		"# A case a line: <fn> TAB <args JSON> TAB <out JSON>; a number without \".\", \"e\" or \"E\" is an int (long), any other a float (double), with every digit.",
		"# Dictionaries keep Godot's order; INF is spelled 1e99999 and -INF -1e99999; a string's control characters are raw but \\b \\t \\n \\f \\r and \\v (U+000B). See make_social.gd for how each case is made."]


func _note(f: String, text: String) -> void:
	(_lines[f] as Array).append("# " + text)


## One case. Full precision: Godot's default keeps 15 significant digits, so a float's text could
## stand for another value than the one Godot computed (0.1 + 0.2 would read 0.3).
func _case(f: String, fn: String, args: Array, out: Variant) -> void:
	(_lines[f] as Array).append("%s\t%s\t%s" % [fn, JSON.stringify(args, "", false, true), JSON.stringify(out, "", false, true)])


func _consts(f: String, script: GDScript, names: Array) -> void:
	var map := script.get_script_constant_map()
	for k: String in names:
		_case(f, "const", [k], map[k])


func _check(ok: bool, what: String) -> void:
	if not ok:
		_bad += 1
		printerr("make_social: check failed: " + what)


## A value as it comes off the wire: through JSON (every number a float), dictionaries in order.
func _wire(v: Variant) -> Variant:
	return JSON.parse_string(JSON.stringify(v, "", false))


func _with(base: Dictionary, changes: Dictionary) -> Dictionary:
	var d := base.duplicate(true)
	for k: String in changes:
		d[k] = changes[k]
	return d


func _sig(text: String, with_key: CryptoKey = null) -> String:
	return Marshalls.raw_to_base64(Crypto.new().sign(HashingContext.HASH_SHA256, text.sha256_buffer(), key if with_key == null else with_key))


func _write(name: String, text: String) -> void:
	var path := out_dir.path_join(name)
	DirAccess.make_dir_recursive_absolute(path.get_base_dir())
	var file := FileAccess.open(path, FileAccess.WRITE)
	if file == null:
		printerr("make_social: cannot write " + name)
		_bad += 1
		return
	file.store_string(text)
	file.close()


## The JSON text of a signed message with each signature (`signs`: field -> the text it signs) put as
## "<signs: text>": the signature is checked against this run's key first, so the text is the one
## it signs.
func _placeholders(json_text: String, signs: Dictionary) -> String:
	var d: Dictionary = JSON.parse_string(json_text)
	var out := json_text
	for k: String in signs:
		var sig := String(d[k])
		_check(Cl.verify_signed(pk_real, String(signs[k]), sig), "%s signs %s" % [k, signs[k]])
		var quoted := JSON.stringify(sig)
		_check(out.count(quoted) == 1, "the signature of %s is in the text once" % k)
		out = out.replace(quoted, JSON.stringify("<signs: %s>" % signs[k]))
	return out


func _fresh_game() -> void:
	var consts := (G.get_script() as GDScript).get_script_constant_map()
	G.settings = (consts["DEFAULT_SETTINGS"] as Dictionary).duplicate(true)
	G.profile = (consts["DEFAULT_PROFILE"] as Dictionary).duplicate(true)


func _m(id: String, team: int, slot: int, who := "P", bundle := "default") -> Dictionary:
	return {"id": id, "name": who, "bundle": bundle, "team": team, "slot": slot}


# ---------------------------------------------------------------- cloud.gd (the social sections)

func _cloud_social() -> void:
	var f := "cloud_social"
	_head(f, "scripts/cloud.gd, the social lane's sections (lobby, DUO / SQUAD, QUICK MATCH, friends, cards, chat, rooms, GROUPS, GROUP CODE, matchmaking, the all-human match)")
	_note(f, "team_byte / team_from_byte: the byte after a team invite's 80 key bytes")
	for size: int in [-1, 0, 1, 2, 3, 4, 5, 6, 8, 10, 12, 18, 20]:
		for coop: bool in [false, true]:
			for quick: bool in [false, true]:
				_case(f, "team_byte", [size, coop, quick], Cl.team_byte(size, coop, quick))
	var bytes: Array = range(-3, 35)
	bytes.append_array([40, 64, 66, 255, 256, 258, -14, -18, 2147483647, -2147483648])
	for b: int in bytes:
		_case(f, "team_from_byte", [b], Cl.team_from_byte(b))

	_note(f, "the lobby: the announce and bye texts, when the regular announce is needed")
	for a: Array in [[ID_A, "SWIFTWOLF42", "neon", false, T0 * 1000 + 123], [ID_A, "SWIFTWOLF42", "neon", true, T0 * 1000 + 124],
			[ID_B, "", "", false, 0], [ID_B, "JOSÉ 😀|X", "wolf", true, -1], ["", "A", "b", false, 9007199254740993]]:
		_case(f, "hello_text", a, Cl.hello_text(a[0], a[1], a[2], a[3], a[4]))
	for a: Array in [[ID_A, T0 * 1000 + 123], [ID_B, 0], ["", -7]]:
		_case(f, "bye_text", a, Cl.bye_text(a[0], a[1]))
	for a: Array in [[0, 0], [0, 149999], [0, 150000], [0, 150001], [1, 999999999], [3, -5], [-1, 150000]]:
		_case(f, "presence_needed", a, Cl.presence_needed(a[0], a[1]))

	_note(f, "challenges, team invites, group invites: what they sign")
	for a: Array in [[ID_A, ID_B, SEC], ["", "", ""], [ID_A, ID_B, "a|b"]]:
		_case(f, "team_invite_text", a, Cl.team_invite_text(a[0], a[1], a[2]))
		_case(f, "invite_text", a, Cl.invite_text(a[0], a[1], a[2]))
		for signs: bool in [false, true]:
			_case(f, "group_invite_text", a + [signs], Cl.group_invite_text(a[0], a[1], a[2], signs))
	for d: Dictionary in _wire([{}, {"v": null}, {"v": 1}, {"v": 2}, {"v": 2.5}, {"v": 1.99}, {"v": 3}, {"v": -2}, {"v": "2"},
			{"v": true}, {"v": [2]}, {"v": INF}]):
		_case(f, "group_invite_signs", [d], Cl.group_invite_signs(d))

	_note(f, "QUICK MATCH and matchmaking: what a seek, a gseek and a gmatch sign (saw / m / roster as the wire gives them, floats)")
	var saw_mixed: Variant = _wire(["x", 1, null, {"b": 1, "a": 2}, [2.5], true])
	for a: Array in [[ID_A, 0, [], "", T0 * 1000 + 123], [ID_A, 2, [ID_B + "0a1b2c3d"], "0a1b2c3d", T0 * 1000 + 123],
			[ID_B, 4, saw_mixed, "ffffffff", -1]]:
		_case(f, "seek_text", a, Cl.seek_text(a[0], a[1], a[2], a[3], a[4]))
	for a: Array in [[ID_A, 2, [[ID_A, "SWIFT", "neon"]], [], "0a1b2c3d", T0 * 1000 + 123],
			[ID_B, 4, _wire([[ID_B, "X", "default"], [ID_C, "Y", "wolf"]]), _wire([ID_A + "0a1b2c3d"]), "", 5],
			[ID_B, 2, _wire({"b": [1, 2], "a": 1.5}), saw_mixed, "c", 0]]:
		_case(f, "gseek_text", a, Cl.gseek_text(a[0], a[1], a[2], a[3], a[4], a[5]))
	for a: Array in [[ID_A, ID_B, SEC, []], [ID_A, ID_B, SEC, [[0, ID_A, "SWIFT", "neon", 0], [2, ID_B, "Y", "wolf", 1]]],
			[ID_A, ID_B, SEC, _wire([[0, ID_A, "S", "neon", 0], {"k": 1, "a": [true]}])]]:
		_case(f, "gmatch_text", a, Cl.gmatch_text(a[0], a[1], a[2], a[3]))

	_note(f, "group room messages and the all-human match: what the leader's signature and the members' tags cover")
	for a: Array in [[GID, ID_A, 1, {"k": "groster", "members": [[ID_A, "S", "neon", 0, 0]], "size": 2, "sg": "x", "f": ID_A, "n": 7}],
			[GID, ID_B, T0 * 1000 + 123, {}], [GID, ID_A, -1, {"z": {"b": 2, "a": [1, 2.5, "x"]}, "a": null, "m": true}],
			[GID, ID_A, 3, _wire({"k": "gchat", "t": "HI", "ts": T0, "n": 3})]]:
		_case(f, "group_msg_text", a, Cl.group_msg_text(a[0], a[1], a[2], a[3]))
	for a: Array in [[GID, ID_A, 1, {}], [GID, ID_A, 17, {ID_B: "d3JhcA==", ID_C: "eA=="}], ["", "", -1, {"z": 1, "a": [1.5, null]}]]:
		_case(f, "mk_text", a, Cl.mk_text(a[0], a[1], a[2], a[3]))
	for parsed: bool in [true, false]:
		for a: Array in [[GID, ID_A, 3, {"k": "ev", "a": "tag", "f": ID_A, "n": 3, "d": [1, 2.5, "x"], "ts": T0 * 1000 + 123}],
				[GID, ID_B, 0, {}], [GID, ID_A, 9, _wire({"k": "chat", "t": "GG", "x": {"b": 1, "a": 2}})]]:
			_case(f, "mk_body", a + [parsed], Cl.mk_body(a[0], a[1], a[2], a[3], parsed))

	_note(f, "custom rooms: what a host signs in an answer and in its room's own messages; the counter off the wire; rules_from (RoomRules.sanitize: its gun ids are weapons.gd's, CATCH-UP guns)")
	for a: Array in [["rin", "123456", ID_B, "0a1b2c3d", false, SEC, -1], ["rno", "123456", ID_B, "", true, "", -1],
			["rin", "000000", ID_B, "an", false, SEC, 0], ["rin", "999999", ID_B, "an", true, SEC, T0 * 1000 + 123]]:
		_case(f, "room_answer_text", a, Cl.room_answer_text(a[0], a[1], a[2], a[3], a[4], a[5], a[6]))
	for v: Variant in _wire([null, 0, 1, 7, 2.5, -1, 9.0e15, 9000000000000001, 1.0e16, "5", true, [], INF]):
		_case(f, "answer_counter", [v], Cl.answer_counter(v))
	for a: Array in [[GID, 0, "{}"], [GID, T0 * 1000 + 123, "{\"k\":\"rkick\",\"id\":\"%s\"}" % ID_B], ["", -5, ""]]:
		_case(f, "room_ctl_text", a, Cl.room_ctl_text(a[0], a[1], a[2]))
	for v: Variant in _wire([null, {}, {"rounds": 3}, [1, 2], "rules",
			{"rounds": 9.7, "hp": 150, "speed": 77, "jump": 200, "gun": "random", "throw": false, "zone": 0, "aim": "no",
				"ammo": true, "walls": false, "frags": true, "gun_id": "sniper", "name": "my  room's  ok", "extra": 1},
			{"rounds": "3", "hp": 150.5, "speed": [], "gun": "fixed", "gun_id": "nope", "name": 5}]):
		_case(f, "rules_from", [v], Cl.rules_from(v))

	_note(f, "player cards: what each version signs, the career summary, card_key, card_json (signatures as placeholders)")
	for a: Array in [[ID_A, "SWIFTWOLF42", "neon", T0], [ID_A, "", "", 0], [ID_B, "JOSÉ|😀", "nope", -1]]:
		_case(f, "card_text", a, Cl.card_text(a[0], a[1], a[2], a[3]))
	for a: Array in [[ID_A, "SWIFTWOLF42", "neon", "royal", "hive", 12, "ONE MORE ROUND", T0],
			[ID_A, "", "", "", "", 0, "", 0], [ID_B, "X", "wolf", "night_mask", "champion", -5, "GG, WP!", 9007199254740993]]:
		_case(f, "card2_text", a, Cl.card2_text(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7]))
		var a3: Array = a.slice(0, 7)
		a3.append_array(["12,5,40,150,33", a[7]])
		_case(f, "card3_text", a3, Cl.card3_text(a[0], a[1], a[2], a[3], a[4], a[5], a[6], "12,5,40,150,33", a[7]))
	for a: Array in [["frq", ID_A, ID_B, T0], ["fra", ID_B, ID_A, 0], ["", "", "", -1]]:
		_case(f, "waiting_text", a, Cl.waiting_text(a[0], a[1], a[2], a[3]))
	for p: Dictionary in [{}, {"matches": 10, "wins": 4, "kills": 25, "deaths": 10, "headshots": 7, "hits": 50},
			{"matches": 3, "wins": 9, "kills": 5, "deaths": 0, "headshots": 0, "hits": 0},
			{"matches": 1, "wins": 0, "kills": 1, "deaths": 8, "headshots": 1, "hits": 8},
			{"matches": 1, "wins": 0, "kills": 1, "deaths": 3, "headshots": 1, "hits": 3},
			{"matches": 5.9, "wins": "3", "kills": -4, "deaths": null, "headshots": 9, "hits": 4},
			{"matches": 2000000000, "wins": 2000000000, "kills": 1500000000, "deaths": 1, "headshots": 5, "hits": 7},
			{"matches": 7, "wins": 2, "kills": 0, "deaths": 4, "headshots": 0, "hits": 0, "name": "X"},
			{"matches": 4, "wins": 1, "kills": 3, "deaths": 2, "headshots": 2.5, "hits": 4.0}]:
		_case(f, "career_summary", [p], Cl.career_summary(p))
	var career := {"matches": 10, "wins": 4, "kills": 25, "kd": 250, "hs": 14}
	for c: Dictionary in [{}, career, {"matches": 1.5, "wins": 0, "kills": 2.9, "kd": -1, "hs": -1}]:
		_case(f, "career_text", [c], Cl.career_text(c))
	var careers: Array = [null, "x", [], {}, career, {"matches": 10, "wins": 4, "kills": 25, "kd": 250},
		_with(career, {"extra": 1}), {"matches": 10, "wins": 4, "kills": 25, "kd": 250, "foo": 14},
		_with(career, {"wins": 11}), _with(career, {"kd": -1, "hs": -1}), _with(career, {"kd": -2}), _with(career, {"hs": 101}),
		_with(career, {"hs": 100}), _with(career, {"matches": -1}), _with(career, {"kills": 100000000000}),
		_with(career, {"kills": 100000000001}), _with(career, {"kills": 1.5}), _with(career, {"kills": "3"}),
		_with(career, {"kills": INF}), _with(career, {"kills": true}), _with(career, {"wins": null})]
	for v: Variant in _wire(careers):
		_case(f, "career_from", [v], Cl.career_from(v))
	var shown := {"name": "SWIFTWOLF42", "bundle": "neon", "avatar": "royal", "banner": "hive", "level": 12, "signature": "ONE MORE ROUND"}
	for c: Dictionary in [_with(shown, {"career": career}), {"name": "", "bundle": "", "avatar": "", "banner": "", "level": 0, "signature": ""},
			_with(shown, {"name": "A|B", "level": 2.7, "career": {}})]:
		_case(f, "card_key", [c], Cl.card_key(c))
	for c: Dictionary in [shown, _with(shown, {"career": career}), _with(shown, {"career": {}}),
			{"name": "JOSÉ 😀", "bundle": "wolf", "avatar": "night_mask", "banner": "champion", "level": 2.7, "signature": "GG, \"WP\"\n", "career": career}]:
		for a: Array in [[c, ID_A, PK_TEXT, T0], [c, ID_B, "", 0]]:
			var text: String = Cl.card_json(a[0], a[1], a[2], a[3], key)
			var p: Dictionary = JSON.parse_string(text)
			var signs := {"sig": Cl.card_text(String(p.id), String(p.name), String(p.bundle), int(p.ts)),
				"sig2": Cl.card2_text(String(p.id), String(p.name), String(p.bundle), String(p.avatar), String(p.banner), int(p.level),
					String(p.signature), int(p.ts))}
			if p.has("sig3"):
				signs.sig3 = Cl.card3_text(String(p.id), String(p.name), String(p.bundle), String(p.avatar), String(p.banner), int(p.level),
					String(p.signature), Cl.career_text(p.career), int(p.ts))
			_case(f, "card_json", a, _placeholders(text, signs))

	_note(f, "GROUP CODE: the bucket topic, what counts as a code, how the GROUP bar shows it")
	for code: String in ["1234567890", "0012345678", "123456789", "12345678901", "12345 67890", "12345678a0", "",
			"１２３４５６７８９０", "+123456789", "-123456789", "12"]:
		_case(f, "is_group_code", [code], Cl.is_group_code(code))
		_case(f, "code_display", [code], Cl.code_display(code))
		_case(f, "code_topic", [code], Cl.code_topic(code))

	_note(f, "a room seat's look: my_look from the profile (args: avatar, banner, xp), look_from off the wire")
	for p: Array in [["emblem", "default", 0], ["night_mask", "hive", 499], ["royal", "scope", 500], ["x", "y", 999999999], ["", "", -500]]:
		_fresh_game()
		G.profile.avatar = p[0]
		G.profile.banner = p[1]
		G.profile.xp = p[2]
		_case(f, "my_look", p, Cl.my_look())
	_fresh_game()
	for v: Variant in _wire([null, [], ["emblem", "default", 1], ["night_mask", "champion", 999], ["dragon", "nope", 5],
			["emblem", "default", 0], ["emblem", "default", 1000], ["emblem", "default", 2.5], ["emblem", "default", "3"],
			[1, "default", 3], ["emblem", 2, 3], ["emblem", "default", 3, 4], ["royal", "hive", INF], "emblem"]):
		_case(f, "look_from", [v], Cl.look_from(v))


# ---------------------------------------------------------------- net_rooms.gd

func _net_rooms() -> void:
	var f := "net_rooms"
	_head(f, "scripts/net_rooms.gd's static helpers (the instance's list logic: the run_tests.gd room sections, ported as tests)")
	_consts(f, NR, ["MAX_CARDS", "MAX_AGE_S", "CARD_EVERY_S", "LIVE_AGE_S", "FUTURE_S", "KEPT_WINDOW_MS", "FIELD_MAX", "PK_MAX",
		"LIST_MAX", "SIGNS", "CHECKS_PER_FRAME", "HOST_GAP_MS", "DOUBT_MS", "RESEND_MS", "OFF_MAX", "SKEW_SPREAD_S"])
	var card := {"id": ID_A, "name": "NIGHT ARENA", "host": "SWIFTWOLF42", "size": 1, "filled": 1, "total": 2,
		"rules": "FIRST TO 5 - CLASSIC RULES", "pw": false, "code": "123456", "ts": T0}
	var rr: String = RR.text({"rounds": 3, "hp": 150})
	_note(f, "the signed texts (card_text, ext_text over the extension, gone_text)")
	for d: Dictionary in [card, _with(card, {"pw": true}), _with(card, {"pw": 1}), _with(card, {"pw": "true"}),
			_wire(_with(card, {"size": 2, "filled": 3, "total": 4})), _with(card, {"filled": 2.9, "ts": 9007199254740993}),
			_with(card, {"name": "JOSÉ'S 😀", "host": "", "rules": "", "code": ""})]:
		_case(f, "card_text", [d], NR.card_text(d))
	for d: Dictionary in [card, _with(card, {"pl": 1, "pf": 3, "rr": rr}), _with(card, {"pl": 1}), _with(card, {"pl": false}),
			_with(card, {"rr": "free | text"}), _wire(_with(card, {"pl": 1, "pf": 2.0}))]:
		_case(f, "ext_text", [d], NR.ext_text(d))
	for a: Array in [[ID_A, "123456", T0], ["", "", 0], [ID_B, "12|34", -1]]:
		_case(f, "gone_text", a, NR.gone_text(a[0], a[1], a[2]))
	_note(f, "card_json / gone_json as published (signatures as placeholders; card_json's fields: host, name, size, filled, total, rules, pw, code, rr, pl, pf)")
	for fields: Dictionary in [{"host": "SWIFTWOLF42", "name": "NIGHT ARENA", "size": 1, "filled": 1, "total": 2,
				"rules": "FIRST TO 5 - CLASSIC RULES", "pw": false, "code": "123456"},
			{"host": "X", "name": "", "size": 2, "filled": 3, "total": 4, "rules": "", "pw": true, "code": "000001", "rr": rr},
			{"host": "X", "name": "PLAYING", "size": 4, "filled": 8, "total": 8, "rules": "R", "pw": false, "code": "999999", "rr": rr,
				"pl": true, "pf": 5},
			{"host": "X", "name": "PL NO PF", "size": 2, "filled": 4, "total": 4, "rules": "R", "pw": 1, "code": "123456", "pl": true},
			{"host": "X", "pl": false, "rr": ""},
			{},
			{"host": "Ü\"\\", "size": 2.9, "filled": "3", "total": 4.0, "pw": "yes", "code": "123456"}]:
		var text: String = NR.card_json(fields, ID_A, PK_TEXT, T0, key)
		var p: Dictionary = JSON.parse_string(text)
		var signs := {"sig": NR.card_text(p)}
		if p.has("xs"):
			signs.xs = NR.ext_text(p)
		_case(f, "card_json", [fields, ID_A, PK_TEXT, T0], _placeholders(text, signs))
	for a: Array in [[ID_A, PK_TEXT, "123456", T0], ["", "", "", 0], [ID_B, PK_TEXT, "12|34", -1]]:
		var text: String = NR.gone_json(a[0], a[1], a[2], a[3], key)
		_case(f, "gone_json", a, _placeholders(text, {"sig": NR.gone_text(a[0], a[2], a[3])}))
	_note(f, "the number and time rules (_whole's last value is 0.1 + 0.2 as Godot computes it, not off the wire: the goldens keep every digit of a float)")
	var values: Array = _wire([0, 1, 1.5, -1, 2, 4, 8, 9, 4102444800, 4102444801, INF, -INF, "1", true, null, [], {}])
	values.append(0.1 + 0.2)
	for v: Variant in values:
		for lohi: Array in [[0, 4102444800], [1, 1], [1, 4], [2, 8]]:
			_case(f, "_whole", [v, lohi[0], lohi[1]], NR._whole(v, lohi[0], lohi[1]))
	for ts: int in [T0 + 60, T0 + 61, T0 + 1, T0, T0 - 75, T0 - 76, T0 - 120, T0 - 121, 0]:
		_case(f, "fresh", [ts, T0], NR.fresh(ts, T0))
		for kept: bool in [true, false]:
			_case(f, "_in_window", [ts, T0, kept], NR._in_window(ts, T0, kept))
	_note(f, "a listed entry: what its row shows, full, joinable")
	var entry := {"id": ID_A, "host": "SWIFTWOLF42", "name": "NIGHT ARENA", "size": 2, "filled": 3, "total": 4, "rules": "FIRST TO 3",
		"pw": false, "code": "123456", "ts": T0, "pk": PK_TEXT, "sig": "x", "sv": 2, "playing": false, "full_rules": {}}
	for e: Dictionary in [entry, _with(entry, {"pw": true, "playing": true, "sv": 1}), _with(entry, {"filled": 4}), {},
			_with(entry, {"filled": 5, "sv": 3}), _wire(entry), {"filled": 2}, {"total": 0}]:
		_case(f, "shown", [e], NR.shown(e))
		_case(f, "is_full", [e], NR.is_full(e))
		_case(f, "joinable", [e], NR.joinable(e))
	_note(f, "summary: the rules in a few words for a row (RoomRules.summary's first two; a fixed gun's name is weapons.gd's, CATCH-UP guns)")
	for r: Dictionary in [{}, {"rounds": 5}, {"rounds": 4}, {"rounds": 3}, {"rounds": 7, "hp": 100}, {"speed": 150, "jump": 200},
			{"gun": "random"}, {"gun": "fixed", "gun_id": "sniper"}, {"throw": false}, {"zone": false, "aim": false}, {"ammo": true},
			{"rounds": 1, "hp": 50, "speed": 50, "jump": 150, "gun": "random", "throw": false, "zone": false, "aim": false, "ammo": true}]:
		for team: bool in [false, true]:
			_case(f, "summary", [r, team], NR.summary(r, team))
	_rank_of(f)
	_my_fields(f)


## NetRooms.rank_of reads Game.is_friend and Game.cloud.peers: each case sets both (a Cloud made
## here, never in the tree), then puts back what the Game held.
func _rank_of(f: String) -> void:
	_note(f, "rank_of(id): args [id, the profile's friends, the ids in Game.cloud's peers (null: no Cloud yet)]")
	var was_cloud: Variant = G.get("cloud")
	for st: Array in [[ID_A, [ID_A], [ID_B]], [ID_B, [ID_A], [ID_B]], [ID_C, [ID_A], [ID_B]], [ID_A, [ID_A], [ID_A]],
			[ID_B, [ID_A], null], [ID_A, [ID_A], null], [ID_C, [], []], ["", [], [""]]]:
		_fresh_game()
		var friends := {}
		for id: String in st[1]:
			friends[id] = {"name": "F"}
		G.profile.friends = friends
		var cl: Node = null
		if st[2] != null:
			cl = Cl.new()
			for id: String in st[2]:
				cl.peers[id] = {"name": "P", "bundle": "default", "pk": "", "seen": 0}
		G.set("cloud", cl)
		_case(f, "rank_of", st, NR.rank_of(st[0]))
		G.set("cloud", was_cloud)
		if cl != null:
			cl.free()
	_fresh_game()


## NetRooms.my_fields: the card this phone publishes of its own room, from its Cloud's state (set
## on a Cloud made here, never in the tree). "in_room" stands for Cloud.in_room()'s group keys
## (_grp not empty; in_room() also needs group.room).
func _my_fields(f: String) -> void:
	_note(f, "my_fields(cloud): args [the profile's name, the Cloud's state (null: no Cloud)]: room_code, room_pin, room_public, room_rules, room_again, group, my_id, in_session, session_multi, in_room (its _grp is not empty); a fixed gun's name in rr / rules is weapons.gd's, CATCH-UP guns")
	var me := ID_A
	var host := {"room_code": "654321", "room_pin": "", "room_public": true, "room_rules": {"name": "MINE"}, "room_again": {},
		"group": {"leader": me, "size": 2, "room": "r1", "members": [_m(ID_A, 0, 0)]}, "my_id": me, "in_session": false,
		"session_multi": false, "in_room": true}
	var away := {"host": true, "public": true, "code": "135798", "pin": "", "size": 2, "filled": 3, "rules": RR.classic(2, "AWAY ROOM")}
	var gone := _with(host, {"room_code": "", "room_public": false, "room_rules": {}, "group": {}, "in_room": false})
	var states: Array = [
		["SWIFTWOLF42", null],
		["SWIFTWOLF42", _with(gone, {"my_id": ""})],
		["SWIFTWOLF42", host],
		["SWIFTWOLF42", _with(host, {"room_pin": "2468"})],
		["SWIFTWOLF42", _with(host, {"room_public": false})],
		["SWIFTWOLF42", _with(host, {"group": _with(host.group, {"leader": ID_B})})],
		["SWIFTWOLF42", _with(host, {"in_session": true})],
		["SWIFTWOLF42", _with(host, {"session_multi": true})],
		["SWIFTWOLF42", _with(host, {"in_room": false})],
		["SWIFTWOLF42", _with(host, {"group": _with(host.group, {"room": ""})})],
		["SWIFTWOLF42", _with(host, {"group": _with(host.group, {"size": 1, "members": [_m(ID_A, 0, 0), _m(ID_B, 1, 1), _m(ID_C, 1, -1)]})})],
		["SWIFTWOLF42", _with(host, {"group": _with(host.group, {"size": 4, "members": []})})],
		["SWIFTWOLF42", _with(host, {"group": {"leader": me, "room": "r1"}})],
		["SWIFTWOLF42", _with(host, {"room_rules": {"rounds": 7, "hp": 100, "speed": 150, "gun": "fixed", "gun_id": "sniper", "name": "night  arena!"}})],
		["SWIFTWOLF42", _with(host, {"room_rules": {"rounds": 9, "hp": "x", "name": 5}})],
		["JOSÉ 😀|X", host],
		["", host],
		["SWIFTWOLF42", _with(gone, {"room_again": away})],
		["SWIFTWOLF42", _with(gone, {"room_again": _with(away, {"pin": "13", "filled": 9})})],
		["SWIFTWOLF42", _with(gone, {"room_again": _with(away, {"size": 1, "filled": 0, "rules": {"rounds": 3, "name": "SOLO"}})})],
		["SWIFTWOLF42", _with(gone, {"room_again": {"host": true, "public": true, "code": "111111"}})],
		["SWIFTWOLF42", _with(gone, {"room_again": _with(away, {"public": false})})],
		["SWIFTWOLF42", _with(gone, {"room_again": _with(away, {"host": false})})],
		["SWIFTWOLF42", _with(host, {"room_again": away})]]
	for st: Array in states:
		_fresh_game()
		G.profile.name = st[0]
		if st[1] == null:
			_case(f, "my_fields", st, NR.my_fields(null))
			continue
		var cl: Node = Cl.new()
		var state: Dictionary = st[1]
		for k: String in state:
			if k == "in_room":
				cl.set("_grp", {"gid": GID} if bool(state.in_room) else {})
				continue
			var v: Variant = state[k]
			if v is Dictionary:
				v = (v as Dictionary).duplicate(true)
			cl.set(k, v)
			_check(typeof(cl.get(k)) == typeof(v) and cl.get(k) == v, "my_fields: Cloud.%s as set" % k)
		_check(bool(cl.in_room()) == (bool(state.in_room) and String((state.group as Dictionary).get("room", "")) != ""), "my_fields: in_room() as set")
		_case(f, "my_fields", st, NR.my_fields(cl))
		cl.free()
	_fresh_game()


# ---------------------------------------------------------------- net_group.gd

func _net_group() -> void:
	var f := "net_group"
	_head(f, "scripts/net_group.gd's static helpers (members from code hold ints, off the wire floats)")
	_consts(f, NG, ["MAX"])
	for size: int in [-1, 0, 1, 2, 3, 4, 5, 8]:
		_case(f, "per_team", [size], NG.per_team(size))
		for room: bool in [false, true]:
			_case(f, "places", [size, room], NG.places(size, room))
			_case(f, "cap", [size, room], NG.cap(size, room))
	_note(f, "first_free: args [the taken slots (the keys of its `taken`), team, per, n]")
	for a: Array in [[[], 0, 2, -1], [[0], 0, 2, -1], [[0, 1], 0, 2, -1], [[0, 1], 1, 2, -1], [[2, 3], 1, 2, -1], [[], 1, 4, 1],
			[[4], 1, 4, 1], [[0], 0, 4, 1], [[0, 2], 1, 2, 1]]:
		var taken := {}
		for s: int in a[0]:
			taken[s] = true
		_case(f, "first_free", a, NG.first_free(taken, a[1], a[2], a[3]))
	_note(f, "arrange(members, size, manual, room): out is the members after it")
	var arr_cases: Array = [
		[[_m(ID_A, -1, -1)], 2, false, false],
		[[_m(ID_A, -1, -1), _m(ID_B, -1, -1)], 2, false, false],
		[[_m(ID_A, -1, -1), _m(ID_B, -1, -1), _m(ID_C, -1, -1)], 2, false, false],
		[[_m(ID_A, 1, 3), _m(ID_B, -1, -1), _m(ID_C, -1, -1), _m(ID_D, -1, -1)], 2, false, false],
		[[_m(ID_A, -1, -1), _m(ID_B, -1, -1), _m(ID_C, -1, -1), _m(ID_D, -1, -1)], 4, false, false],
		[[_m(ID_A, -1, -1), _m(ID_B, -1, -1), _m(ID_C, -1, -1)], 1, false, false],
		[[_m(ID_A, 0, 1), _m(ID_B, 1, 2), _m(ID_C, 0, 1), _m(ID_D, 1, 9)], 2, true, false],
		[[_m(ID_A, 0, 0), _m(ID_B, 1, 4), _m(ID_C, -1, -1), _m(ID_D, 1, 3)], 4, true, false],
		[[_m(ID_A, 0, 2), _m(ID_B, 0, 3), _m(ID_C, 1, 5)], 2, true, false],
		[[{"id": ID_A, "name": "P", "bundle": "default"}, {"id": ID_B, "name": "Q", "bundle": "neon", "team": 1}], 2, true, false],
		[[_m(ID_A, 0, 0), _m(ID_B, 0, -1)], 1, true, true],
		[[_m(ID_A, 0, 0), _m(ID_B, 1, 2), _m(ID_C, 0, -1)], 1, true, true],
		[[_m(ID_A, 0, 0), _m(ID_B, 1, -1), _m(ID_C, 1, -1), _m(ID_D, 1, -1)], 2, true, true],
		[[_m(ID_A, 0, 0), _m(ID_B, 1, 3), _m(ID_C, 1, 3), _m(ID_D, -1, -1)], 2, true, true],
		[[_m(ID_A, 1, 4), _m(ID_B, 1, 7), _m(ID_C, 0, 3), _m(ID_D, 0, -1)], 4, true, true],
		[[_m(ID_A, -1, -1), _m(ID_B, -1, -1), _m(ID_C, -1, -1)], 2, false, true],
		_wire([[_m(ID_A, 0, 0), _m(ID_B, 1, 2)], 2, true, false])]
	for a: Array in arr_cases:
		var members: Array = (a[0] as Array).duplicate(true)
		var args := [members.duplicate(true), a[1], a[2], a[3]]
		NG.arrange(members, a[1], a[2], a[3])
		_case(f, "arrange", args, members)
	_note(f, "move(members, id, team, slot, size) and take_empty(members, id, team, slot, size): out {\"ret\", \"members\"}")
	var four := [_m(ID_A, 0, 0), _m(ID_B, 0, 1), _m(ID_C, 1, 2), _m(ID_D, 1, 3)]
	var three := [_m(ID_A, 0, 0), _m(ID_B, 0, 1), _m(ID_C, 1, 2)]
	for a: Array in [[four, ID_A, 0, 1, 2], [four, ID_A, 1, 3, 2], [four, ID_A, 1, -1, 2], [three, ID_A, 1, -1, 2],
			[three, ID_C, 1, -1, 2], [three, ID_C, 0, -1, 2], [four, ID_A, 0, -1, 2], [four, ID_A, 1, 1, 2], [four, ID_A, 2, 0, 2],
			[four, "nobody", 0, 0, 2], [three, ID_B, 1, 5, 4], [three, ID_B, 1, 4, 4], [three, ID_B, 0, 4, 4]]:
		var members: Array = (a[0] as Array).duplicate(true)
		var args := [members.duplicate(true), a[1], a[2], a[3], a[4]]
		var ret: bool = NG.move(members, a[1], a[2], a[3], a[4])
		_case(f, "move", args, {"ret": ret, "members": members})
	var room1 := [_m(ID_A, 0, 0), _m(ID_B, 1, -1)]
	var room2 := [_m(ID_A, 0, 0), _m(ID_B, 0, 1), _m(ID_C, 1, 2)]
	for a: Array in [[room1, ID_B, 1, 2, 1], [room1, ID_B, 1, 3, 1], [room1, ID_B, 0, 0, 1], [room1, ID_B, 0, 1, 1],
			[room2, ID_C, 1, 3, 2], [room2, ID_C, 1, 2, 2], [room2, ID_B, 1, 3, 2], [room2, ID_B, 1, 4, 2], [room2, "nobody", 1, 3, 2],
			[room2, ID_A, -1, 0, 2], [room2, ID_A, 1, 7, 4], [room2, ID_A, 1, 8, 4]]:
		var members: Array = (a[0] as Array).duplicate(true)
		var args := [members.duplicate(true), a[1], a[2], a[3], a[4]]
		var ret: bool = NG.take_empty(members, a[1], a[2], a[3], a[4])
		_case(f, "take_empty", args, {"ret": ret, "members": members})
	_note(f, "room_side, plan, match_roster, pack_members, pack_roster")
	for members: Array in [[], [_m(ID_A, 0, 0)], [_m(ID_A, 0, 0), _m(ID_B, 1, 2)], [_m(ID_A, 0, 0), _m(ID_B, 0, 1), _m(ID_C, 1, 2)],
			[_m(ID_A, -1, -1), _m(ID_B, 1, 2)], [{"id": ID_A}], [_m(ID_A, 1, 2), _m(ID_B, 1, 3), _m(ID_C, 0, 0), _m(ID_D, 2, 5)]]:
		_case(f, "room_side", [members], NG.room_side(members))
	for a: Array in [[[], 2], [[_m(ID_A, 0, 0)], 2], [[_m(ID_A, 0, 0), _m(ID_B, 1, 2)], 2],
			[[_m(ID_A, 0, 0), _m(ID_B, 0, 1), _m(ID_C, 0, -1)], 2], [[_m(ID_A, 0, 0), _m(ID_B, 0, 1), _m(ID_C, 0, -1)], 4],
			[[_m(ID_A, 1, 4), _m(ID_B, 1, 5), _m(ID_C, 1, 6), _m(ID_D, 1, 7), _m("e", 1, 8)], 4],
			[[_m(ID_A, 7, 0), _m(ID_B, -2, 1)], 2], [[{"id": ID_A}, {"id": ID_B, "team": 1}], 1],
			[[_m(ID_A, 0, 0), _m(ID_B, 0, 1), _m(ID_C, 0, 2)], 1]]:
		_case(f, "plan", a, NG.plan(a[0], a[1]))
	var unsorted := [_m(ID_C, 1, 3, "C", "wolf"), _m(ID_A, 0, 0, "A", "neon"), _m(ID_D, 1, 2, "D"), _m(ID_B, 0, 1, "B", "royal")]
	_case(f, "match_roster", [unsorted], NG.match_roster(unsorted))
	_case(f, "pack_members", [unsorted], NG.pack_members(unsorted))
	_case(f, "pack_roster", [NG.match_roster(unsorted)], NG.pack_roster(NG.match_roster(unsorted)))
	# Two members on each slot (arrange never leaves that; a roster put together by hand may): the order
	# sort_custom leaves them in. Then no members at all.
	var ties := [_m(ID_C, 1, 2, "C"), _m(ID_A, 0, 0, "A"), _m(ID_D, 1, 2, "D"), _m(ID_B, 0, 0, "B")]
	_case(f, "match_roster", [ties], NG.match_roster(ties))
	_case(f, "match_roster", [[]], NG.match_roster([]))
	_note(f, "members_from(v, leader, size, room) and roster_from(v, size): off the wire")
	var good := [[ID_A, "swift wolf", "neon", 0, 0], [ID_B, "BÉA", "nope", 0, 1], [ID_C, "", "wolf", 1, 2]]
	var mf: Array = [
		[good, ID_A, 2, false], [good, ID_B, 2, false], [good, ID_A, 4, false], [good, ID_A, 2, true], [good, ID_A, 1, true],
		[null, ID_A, 2, false], [{}, ID_A, 2, false], ["x", ID_A, 2, false], [[], ID_A, 2, false],
		[good + [[ID_D, "D", "default", 1, 3], ["abcdef0123456789abcdef0123456789", "E", "default", 1, 2]], ID_A, 2, false],
		[[[ID_A, "A", "neon", 0, 0], [ID_B, "B", "neon", 1, 2], [ID_C, "C", "neon", 1, 3]], ID_A, 1, true],
		[[[ID_A, "A", "neon", 0, 0], [ID_B, "B", "neon", 1, 2]], ID_A, 1, true],
		[[[ID_A, "A", "neon", 0, 0], [ID_B, "B", "neon", 1, 3]], ID_A, 1, true],
		[[[ID_A, "A", "neon", 0]], ID_A, 2, false],
		[[[ID_A, "A", "neon", 0, 0, 1]], ID_A, 2, false],
		[[[ID_A.to_upper(), "A", "neon", 0, 0]], ID_A.to_upper(), 2, false],
		[[[ID_A, "A", "neon", 0, 0], [ID_A, "B", "neon", 1, 2]], ID_A, 2, false],
		[[[ID_A, "A", "neon", 2, 0]], ID_A, 2, false],
		[[[ID_A, "A", "neon", 0, 2]], ID_A, 2, false],
		[[[ID_A, "A", "neon", 0, 0], [ID_B, "B", "neon", 0, 0]], ID_A, 2, false],
		[[[ID_A, "A", "neon", 0.5, 0]], ID_A, 2, false],
		[[[ID_A, "A", "neon", 0, "1"]], ID_A, 2, false],
		[[[ID_A, 5, "neon", 0, 0]], ID_A, 2, false],
		[[[ID_A, "A", null, 0, 0]], ID_A, 2, false],
		[[[ID_A, "x".repeat(70) + "yz", "NEON", 0, 0]], ID_A, 2, false],
		[[[ID_A, "😀", "neon", 1, 3]], ID_A, 2, false],
		[[[ID_A, "A", "neon", 1, 5], [ID_B, "B", "royal", 1, 7], [ID_C, "C", "wolf", 0, 3], [ID_D, "D", "desert", 0, 0]], ID_A, 4, true]]
	for a: Array in mf:
		var v: Variant = _wire(a[0])
		_case(f, "members_from", [v, a[1], a[2], a[3]], NG.members_from(v, a[1], a[2], a[3]))
	var rgood := [[2, ID_B, "b", "wolf", 1], [0, ID_A, "a", "neon", 0]]
	for a: Array in [[rgood, 2], [rgood, 4], [rgood, 1], [rgood, 3], [null, 2], [[], 2], [[[0, ID_A, "a", "neon", 0]], 2],
			[[[0, ID_A, "a", "neon", 0], [1, ID_B, "b", "neon", 0]], 2],
			[rgood + [[1, ID_C, "c", "default", 0], [3, ID_D, "d", "default", 1], [0, "abcdef0123456789abcdef0123456789", "e", "default", 0]], 2],
			[[[0, ID_A, "a", "neon", 0], [4, ID_B, "b", "neon", 1], [1, ID_C, "", "nope", 0], [7, ID_D, "D D", "royal", 1]], 4],
			[[[0, ID_A, "a", "neon", 0], [2, ID_A, "b", "neon", 1]], 2], [[[0, ID_A, "a", "neon", 0], [0, ID_B, "b", "neon", 1]], 2],
			[[[0, ID_A, "a", "neon", 0], [1, ID_B, "b", "neon", 1]], 2], [[[0, ID_A, "a", "neon", 0], [2, ID_B, "b", "neon", 0]], 2],
			[[[0, ID_A, "a", "neon", 0], [2.5, ID_B, "b", "neon", 1]], 2], [[[0, ID_A, "a", "neon", 0], [2, ID_B, 7, "neon", 1]], 2],
			[[[0, ID_A, "a", "neon", 0], [2, "nope", "b", "neon", 1]], 2], [[[0, ID_A, "a", "neon"], [2, ID_B, "b", "neon", 1]], 2]]:
		var v: Variant = _wire(a[0])
		_case(f, "roster_from", [v, a[1]], NG.roster_from(v, a[1]))
	_note(f, "the small checks: _whole (finite whole numbers), _name, _bundle (CharacterModel.bundle_info: hero's file, CATCH-UP hero)")
	for v: Variant in _wire([0, 1, 1.5, -1, -0.5, 9007199254740993, INF, -INF, "1", true, null, [], {}]):
		_case(f, "_whole", [v], NG._whole(v))
	for v: String in ["swift wolf", "", "   ", "😀", "x".repeat(70), "JOSÉ-ÑOÑO_1.2", "a\tb\nc", "ÆSIR ŒUVRE ß Þ"]:
		_case(f, "_name", [v], NG._name(v))
	for v: String in ["default", "neon", "wolf", "royal", "desert", "shadow", "nope", "", "NEON", "x".repeat(40), "neon" + "x".repeat(30)]:
		_case(f, "_bundle", [v], NG._bundle(v))
	_note(f, "matchmaking: pick_units(units, size) and unit_from(v, leader, size)")
	var units_cases: Array = [
		[[], 2], [[{"n": 0}], 2], [[{"n": 3}], 2], [[{"n": 1}], 2], [[{"n": 2}, {"n": 2}], 2], [[{"n": 1}, {"n": 1}, {"n": 1}, {"n": 1}], 2],
		[[{"n": 2}, {"n": 1}], 2], [[{"n": 1}, {"n": 2}, {"n": 1}], 2], [[{"n": 2}, {"n": 1}, {"n": 1}], 2],
		[[{"n": 3}, {"n": 4}, {"n": 1}], 4], [[{"n": 2}, {"n": 3}, {"n": 2}, {"n": 2}], 4], [[{"n": 4}, {"n": 4}], 4],
		[[{"n": 1}, {}, {"n": 1}, {"n": 2}], 2], [[{"n": 2}, {"n": -1}, {"n": 2}], 2], [[{"n": 1}, {"n": 5}, {"n": 1}, {"n": 2}], 2],
		[[{"n": 4}, {"n": 1}, {"n": 1}, {"n": 1}, {"n": 1}, {"n": 1}, {"n": 1}, {"n": 1}], 4],
		[[{"n": 1}, {"n": 2}, {"n": 2}, {"n": 2}, {"n": 2}, {"n": 2}, {"n": 2}, {"n": 2}, {"n": 2}, {"n": 3}], 4],
		[[{"n": 1}, {"n": 3}, {"n": 2}, {"n": 2}], 4], [[{"n": 1}, {"n": 1}], 1]]
	for a: Array in units_cases:
		_case(f, "pick_units", a, NG.pick_units(a[0], a[1]))
	var wired: Array = _wire([[{"n": 2}, {"n": 1}, {"n": 1}], 2])
	_case(f, "pick_units", wired, NG.pick_units(wired[0], 2))
	var ugood := [[ID_A, "a", "neon"], [ID_B, "b b", "nope"]]
	for a: Array in [[ugood, ID_A, 2], [ugood, ID_B, 2], [ugood + [[ID_C, "c", "wolf"]], ID_A, 2], [ugood + [[ID_C, "c", "wolf"]], ID_A, 4],
			[ugood + [[ID_C, "c", "wolf"], [ID_D, "d", "royal"], ["abcdef0123456789abcdef0123456789", "e", "default"]], ID_A, 4],
			[null, ID_A, 2], [[], ID_A, 2], [[[ID_A, "a"]], ID_A, 2], [[[ID_A, "a", "neon", 0]], ID_A, 2], [[[ID_A, 1, "neon"]], ID_A, 2],
			[[[ID_A, "a", "neon"], [ID_A, "b", "neon"]], ID_A, 2], [[["nope", "a", "neon"]], "nope", 2], [[[ID_A, "", ""]], ID_A, 1]]:
		var v: Variant = _wire(a[0])
		_case(f, "unit_from", [v, a[1], a[2]], NG.unit_from(v, a[1], a[2]))


# ---------------------------------------------------------------- net_chat.gd

func _net_chat() -> void:
	var f := "net_chat"
	_head(f, "scripts/net_chat.gd: its static helpers, the friends' store as it writes and reads user://chat.json (Game.write_json / read_json)")
	_consts(f, NC, ["MATCH_MAX", "FRIEND_MAX", "RATE_S", "FRIEND_RATE_MS", "HISTORY_MAX", "CHAT_KEEP_HOURS", "EXTRA", "QUICK",
		"TEAM_QUICK", "TEAM_BASE", "STICKERS", "CHAT_PATH", "MAX_AGE_S"])
	_note(f, "quick_text and sticker_ok: ints as code calls them, floats as the wire gives them")
	var ids: Array = [0, 1, 7, 8, 99, 100, 107, 108, -1, 200]
	ids.append_array(_wire([0, 7, 100, 1.5, INF, -INF, "1", null, true, [1]]))
	for v: Variant in ids:
		_case(f, "quick_text", [v], NC.quick_text(v))
		_case(f, "sticker_ok", [v], NC.sticker_ok(v))
	for v: Variant in [2, 5, 6, -1]:
		_case(f, "sticker_ok", [v], NC.sticker_ok(v))
	_note(f, "clean(t, max_len): the text others see (only space, TAB and LF part words: CR, VT, FF, the other controls, NEL, U+2028 and U+3000 go, which .NET's char.IsWhiteSpace or Trim would take for spaces)")
	for t: String in ["hello there", "  GG  WP  ", "nice shot!!", "wait... (2) + 1/2 #1 'ok': yes?", "a|b;c@d~e*f=g", "tab\there\nnew  line",
			"José Müller ß Æsir Œuvre Þor", "😀 emoji 😀", "Ж кириллица 中文", "€uro ÿes ŸES ı İ", "", "   ", "x".repeat(120),
			"ab cd", "a" + " " + "b", "ﬁne", "ǅemal",
			"a\rb", "a\r\nb", "a\vb", "a\fb", "a\u0001b", "a\u001fb", "a\u007fb", "a\u0085b", "a\u2028b", "a\u3000b",
			"\u0001\u3000 \u0085a\r\nb\v\u2028 \u0001"]:
		for max_len: int in [100, 60, 3, 0]:
			_case(f, "clean", [t, max_len], NC.clean(t, max_len))
	for a: Array in [[ID_A, ID_B, T0, "Y2lwaGVy"], ["", "", 0, ""], [ID_A, ID_B, -1, "a|b"]]:
		_case(f, "fchat_text", a, NC.fchat_text(a[0], a[1], a[2], a[3]))
	for ts: int in [T0, T0 - 86399, T0 - 86400, T0 + 5, 0]:
		_case(f, "kept", [ts, T0], NC.kept(ts, T0))
	for a: Array in [["GG", 34], ["x".repeat(34), 34], ["x".repeat(35), 34], ["HELLO THERE HOW ARE YOU DOING TODAY MY FRIEND", 34],
			["AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA BBB", 34], ["AAA BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB", 34],
			["AAAAAAAAAAAAAAAAA BBBBBBBBBBBBBBBBBBBBBBBB", 34], ["AAAAAAAAAAAAAAAA BBBBBBBBBBBBBBBBBBBBBBBBB", 34],
			["HELLO THERE FRIEND", 5], ["HELLO THERE", 6], ["HELLO THERE", 5], ["😀😀😀 😀😀😀😀", 4], ["A B C D E F", 0]]:
		_case(f, "first_words", a, NC.first_words(a[0], a[1]))
	_note(f, "seal(text, from, to, ts, their_pk, key, my_pk): the sealed message, \"c\" as <enc: text> and \"sig\" as <signs: fchat_text with that c>; their_pk THEIR_KEY = a 2048-bit key's public PEM")
	for a: Array in [["HELLO THERE", ID_A, ID_B, T0], ["É😀", ID_A, ID_B, 0], ["x".repeat(200), ID_A, ID_B, T0],
			["x".repeat(201), ID_A, ID_B, T0], ["", ID_A, ID_B, T0], ["é".repeat(100), ID_A, ID_B, T0], ["é".repeat(101), ID_A, ID_B, T0]]:
		var d: Dictionary = NC.seal(a[0], a[1], a[2], a[3], pk2_real, key, PK_TEXT)
		_case(f, "seal", a + ["THEIR_KEY", PK_TEXT], _sealed_placeholders(d, a[0]))
	for their: String in ["not a key", "x".repeat(1201)]:
		_case(f, "seal", ["HELLO", ID_A, ID_B, T0, their, PK_TEXT], NC.seal("HELLO", ID_A, ID_B, T0, their, key, PK_TEXT))
	_open_cases(f)
	_chat_store(f)
	_chat_reads(f)
	_note(f, "the TEAM / ROOM chat (memory only): group_add(gid, ts, mine, who, text, from), then what it gives")
	NC.reset_for_test()
	var ops: Array = [["group_add", "g1", T0, false, "BEA", "HI", ID_B], ["group_add", "g1", T0 + 1, true, "ME", "YO", ""],
		["group_unread", "g1"], ["group_unread", "g2"], ["group_unread", ""], ["group_messages", "g1"], ["group_messages", ""],
		["group_mark_read", "g2"], ["group_unread", "g1"], ["group_mark_read", "g1"], ["group_unread", "g1"],
		["group_add", "g2", T0 + 2, false, "CY", "NEW GROUP", ID_C], ["group_messages", "g1"], ["group_messages", "g2"], ["group_unread", "g2"]]
	for i in 52:
		ops.append(["group_add", "g2", T0 + 10 + i, i % 3 == 0, "N%d" % i, "M%d" % i, ""])
	ops.append_array([["group_unread", "g2"], ["group_messages", "g2"]])
	for op: Array in ops:
		var out: Variant = null
		match String(op[0]):
			"group_add":
				NC.group_add(op[1], op[2], op[3], op[4], op[5], op[6])
			"group_unread":
				out = NC.group_unread(op[1])
			"group_messages":
				out = NC.group_messages(op[1])
			"group_mark_read":
				NC.group_mark_read(op[1])
		_case(f, String(op[0]), op.slice(1), out)
	NC.reset_for_test()


## seal()'s message with its RSA-wrapped text and its signature as placeholders (both checked first).
func _sealed_placeholders(d: Dictionary, text: String) -> Dictionary:
	if d.is_empty():
		return d
	var raw := Crypto.new().decrypt(key2, Marshalls.base64_to_raw(String(d.c)))
	_check(raw == text.to_utf8_buffer(), "seal wraps the text for their key")
	_check(Cl.verify_signed(pk_real, NC.fchat_text(String(d.from), String(d.to), int(d.ts), String(d.c)), String(d.sig)), "seal signs fchat_text")
	var enc := "<enc: %s>" % text
	var out := {}
	for k: String in d:
		out[k] = d[k]
	out.c = enc
	out.sig = "<signs: %s>" % NC.fchat_text(String(d.from), String(d.to), int(d.ts), enc)
	return out


## open_message's checks of a friend's message as it comes off the relay, each case changing one
## thing of a good one. A sends, B reads (`key` is B's): this run's two keys, written only as the
## placeholders _fill fills in, so the C# test runs the same cases with two keys of its own and gets
## the same texts.
func _open_cases(f: String) -> void:
	_note(f, "open_message(d, from, me, key, now, last_ts): args [name, d, from, me, now, last_ts], key B's. Placeholders (_fill): \"<A_PK>\" / \"<B_PK>\" a public key's PEM text, \"<A_ID>\" / \"<B_ID>\" its id (sha256_text(pk).left(32)); a c \"<enc A: TEXT>\" / \"<enc B: TEXT>\" TEXT (UTF-8) encrypted to that key, in base64; a sig \"<signs A: TEXT>\" / \"<signs B: TEXT>\" TEXT signed with that key once its placeholders are filled (its <enc ...>: the c made for that case). d is as the wire gives it (numbers floats) unless the name says int. out: the text B reads, \"\" refused")
	var now := T0
	var ts := T0 - 5
	var age: int = NC.MAX_AGE_S
	var x150 := "x".repeat(150)
	# [name, changes (signed), signer (A, B or "" for none), after signing ("<ERASE>": the field goes), from, me, last_ts, off the wire]
	var cases: Array = [
		["valid", {}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["valid, ts an int", {}, "A", {}, "<A_ID>", "<B_ID>", 0, false],
		["valid, an unknown field", {"x": 1}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["text cleaned", {"c": "<enc B: hi there,  friend! café ß 😀>"}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["text over FRIEND_MAX", {"c": "<enc B: %s>" % x150}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["text cleaned to nothing", {"c": "<enc B: 😀 ~~ 😀>"}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["ts 600 s ahead", {"ts": now + 600}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["ts 601 s ahead", {"ts": now + 601}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["ts MAX_AGE_S old", {"ts": now - age}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["ts MAX_AGE_S + 1 old", {"ts": now - age - 1}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["last_ts 1 s before", {}, "A", {}, "<A_ID>", "<B_ID>", ts - 1, true],
		["last_ts the same", {}, "A", {}, "<A_ID>", "<B_ID>", ts, true],
		["last_ts after", {}, "A", {}, "<A_ID>", "<B_ID>", ts + 1, true],
		["no t", {}, "A", {"t": "<ERASE>"}, "<A_ID>", "<B_ID>", 0, true],
		["t fchat2", {"t": "fchat2"}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["no ts", {}, "A", {"ts": "<ERASE>"}, "<A_ID>", "<B_ID>", 0, true],
		["ts as text", {}, "A", {"ts": str(ts)}, "<A_ID>", "<B_ID>", 0, true],
		["ts null", {}, "A", {"ts": null}, "<A_ID>", "<B_ID>", 0, true],
		["from not text", {}, "A", {"from": 5}, "<A_ID>", "<B_ID>", 0, true],
		["no to", {}, "A", {"to": "<ERASE>"}, "<A_ID>", "<B_ID>", 0, true],
		["c not text", {}, "A", {"c": 5}, "<A_ID>", "<B_ID>", 0, true],
		["pk null", {}, "A", {"pk": null}, "<A_ID>", "<B_ID>", 0, true],
		["sig not text", {}, "A", {"sig": 5}, "<A_ID>", "<B_ID>", 0, true],
		["no sig", {}, "", {}, "<A_ID>", "<B_ID>", 0, true],
		["sig empty", {}, "", {"sig": ""}, "<A_ID>", "<B_ID>", 0, true],
		["from another player than asked", {}, "A", {}, ID_C, "<B_ID>", 0, true],
		["to another player", {"to": ID_C}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["from me to me", {"from": "<B_ID>", "pk": "<B_PK>"}, "B", {}, "<B_ID>", "<B_ID>", 0, true],
		["pk not the sender's", {"pk": "<B_PK>"}, "B", {}, "<A_ID>", "<B_ID>", 0, true],
		["signed by another key", {}, "B", {}, "<A_ID>", "<B_ID>", 0, true],
		["ts changed after signing", {}, "A", {"ts": ts + 1}, "<A_ID>", "<B_ID>", 0, true],
		["c changed after signing", {}, "A", {"c": "<enc B: HACKED>"}, "<A_ID>", "<B_ID>", 0, true],
		["c to the sender's key", {"c": "<enc A: HELLO THERE>"}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["c 401 characters", {"c": "A".repeat(401)}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["c 400 characters, no message", {"c": "A".repeat(400)}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["c not base64", {"c": "!!!"}, "A", {}, "<A_ID>", "<B_ID>", 0, true],
		["c empty", {"c": ""}, "A", {}, "<A_ID>", "<B_ID>", 0, true]]
	var read := 0
	for cs: Array in cases:
		var t := {"t": "fchat", "from": "<A_ID>", "to": "<B_ID>", "ts": ts, "c": "<enc B: HELLO THERE>", "pk": "<A_PK>"}
		var changes: Dictionary = cs[1]
		for k: String in changes:
			t[k] = changes[k]
		if String(cs[2]) != "":
			t.sig = "<signs %s: %s>" % [cs[2], NC.fchat_text(String(t.from), String(t.to), int(t.ts), String(t.c))]
		var after: Dictionary = cs[3]
		for k: String in after:
			if after[k] is String and String(after[k]) == "<ERASE>":
				t.erase(k)
			else:
				t[k] = after[k]
		if bool(cs[7]):
			t = _wire(t)
		var real: Variant = _fill(t, {})
		var out: String = NC.open_message(real, _fill_ids(cs[4]), _fill_ids(cs[5]), key2, now, cs[6])
		if out != "":
			read += 1
		_case(f, "open_message", [cs[0], t, cs[4], cs[5], now, cs[6]], out)
	_check(read == 8, "open_message: the 8 good cases read, %d read" % read)


## A template of _open_cases filled in with this run's keys (`made`: the c made for each
## "<enc ...>" of the case, so a signature covers the c the message carries).
func _fill(v: Variant, made: Dictionary) -> Variant:
	if v is Dictionary:
		var out := {}
		for k: Variant in v:
			out[k] = _fill(v[k], made)
		return out
	if not v is String:
		return v
	var s := _fill_ids(String(v))
	for who: String in ["A", "B"]:
		var head := "<signs %s: " % who
		if s.begins_with(head) and s.ends_with(">"):
			return _sig(_fill_encs(s.substr(head.length(), s.length() - head.length() - 1), made), key if who == "A" else key2)
	return _fill_encs(s, made)


func _fill_ids(s: String) -> String:
	return s.replace("<A_PK>", pk_real).replace("<B_PK>", pk2_real) \
		.replace("<A_ID>", pk_real.sha256_text().left(32)).replace("<B_ID>", pk2_real.sha256_text().left(32))


## Each "<enc A: TEXT>" / "<enc B: TEXT>" in `s` (TEXT without "<" or ">") as TEXT encrypted to
## that key, in base64: once per case.
func _fill_encs(s: String, made: Dictionary) -> String:
	var out := s
	for m: RegExMatch in RegEx.create_from_string("<enc ([AB]): ([^<>]*)>").search_all(s):
		var tmpl := m.get_string()
		if not made.has(tmpl):
			var pub := CryptoKey.new()
			_check(pub.load_from_string(pk_real if m.get_string(1) == "A" else pk2_real, true) == OK, "a run key loads")
			made[tmpl] = Marshalls.raw_to_base64(Crypto.new().encrypt(pub, m.get_string(2).to_utf8_buffer()))
		out = out.replace(tmpl, String(made[tmpl]))
	return out


func _user_clear() -> void:
	for p: String in ["user://chat.json", "user://chat.json.bak", "user://chat.json.tmp"]:
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(ProjectSettings.globalize_path(p))


## A user:// file's text as it is on disk, or null when there is none. Godot's UTF-8 decoding drops a
## leading byte order mark: it is put back, so a file Godot left alone reads the same as the one put there.
func _user_text(p: String) -> Variant:
	if not FileAccess.file_exists(p):
		return null
	var raw := FileAccess.get_file_as_bytes(p)
	var bom := raw.size() >= 3 and raw[0] == 0xEF and raw[1] == 0xBB and raw[2] == 0xBF
	return ("\uFEFF" if bom else "") + raw.get_string_from_utf8()


## A run of the friends' store from no file at all: what each call gives, and the chat.json (and its
## .bak, the file before the last write) Godot wrote: chat/godot_wrote.chat.json(.bak).
func _chat_store(f: String) -> void:
	_note(f, "the friends' store from no chat.json (Game.autotest \"\": it writes user://chat.json); ids a..e are sha256_text(\"friend-<x>\").left(32), the public key of <x> the text \"friend-<x>\"; out of a call that gives nothing: null")
	_user_clear()
	_fresh_game()
	NC.set("_store", {})
	NC.set("_loaded", false)
	var a := "friend-a".sha256_text().left(32)
	var b := "friend-b".sha256_text().left(32)
	var c := "friend-c".sha256_text().left(32)
	var d := "friend-d".sha256_text().left(32)
	var e := "friend-e".sha256_text().left(32)
	var ops: Array = [["cache_key", a, "friend-a"], ["cache_key", b, "not friend-b"], ["cached_key", a], ["cached_key", b],
		["add", a, AHEAD, true, "HELLO THERE"], ["add", a, AHEAD + 5, false, "HI! HOW ARE YOU?"], ["add", b, AHEAD + 10, false, "GG"],
		["add", b, AHEAD + 11, false, "REMATCH?"], ["unread", b], ["unread_key"], ["mark_read", b], ["unread", b],
		["add", c, AHEAD + 20, false, "CAFÉ 😀"], ["add", e, AHEAD + 30, true, "BYE"], ["forget", e], ["forget", "nobody"],
		["cache_key", c, "friend-c"], ["cache_key", c, "friend-c"], ["add", a, AHEAD + 2, true, "OUT OF ORDER"]]
	for i in 53:
		ops.append(["add", d, AHEAD + 100 + i, i % 4 == 0, "MESSAGE %d" % i])
	ops.append_array([["unread", d], ["unread", a], ["last_received", a], ["last_sent", a], ["last_received", d], ["last_sent", d],
		["last_received", "nobody"], ["unread_key"], ["messages", c], ["messages", "nobody"]])
	for op: Array in ops:
		_case(f, "store." + String(op[0]), op.slice(1), _store_op(op))
	_case(f, "store.dump", [], NC.get("_store"))
	var wrote: Variant = _user_text("user://chat.json")
	var bak: Variant = _user_text("user://chat.json.bak")
	_check(wrote is String and bak is String, "the store wrote chat.json and its .bak")
	_files["chat/godot_wrote.chat.json"] = String(wrote)
	_files["chat/godot_wrote.chat.json.bak"] = String(bak)


func _store_op(op: Array) -> Variant:
	match String(op[0]):
		"cache_key":
			NC.cache_key(op[1], op[2])
		"cached_key":
			return NC.cached_key(op[1])
		"add":
			NC.add(op[1], op[2], op[3], op[4])
		"unread":
			return NC.unread(op[1])
		"unread_key":
			return NC.unread_key()
		"unread_total":
			return NC.unread_total()
		"mark_read":
			NC.mark_read(op[1])
		"forget":
			NC.forget(op[1])
		"last_received":
			return NC.last_received(op[1])
		"last_sent":
			return NC.last_sent(op[1])
		"messages":
			return NC.messages(op[1])
	return null


## What net_chat.gd reads from each chat/<case>.chat.json (and .bak): the store it loads, the reads,
## and the files after the load (a load that deletes old messages saves at once).
func _chat_reads(f: String) -> void:
	_note(f, "chat.load: args [case]: chat/<case>.chat.json (and chat/<case>.chat.json.bak when there is one) put as user://chat.json(.bak), then loaded; out {store, reads, file_after, bak_after} (null: no such file). The profile's friends: a, b, d; blocked: c; FRIENDS CHAT on.")
	var a := "friend-a".sha256_text().left(32)
	var b := "friend-b".sha256_text().left(32)
	var c := "friend-c".sha256_text().left(32)
	var d := "friend-d".sha256_text().left(32)
	var many := []
	for i in 60:
		many.append([AHEAD + i, i % 2 == 0, "m%d" % i])
	var mixed := {"v": 7, "x": "unknown kept?", "friends": {
		a: {"pk": "friend-a", "last": AHEAD + 5, "sent": AHEAD, "unread": 1, "msgs": [[AHEAD, true, "hello"], [AHEAD + 5, false, "HI 😀 there"]], "extra": 1},
		b: {"pk": 7, "last": "5", "sent": AHEAD + 0.9, "unread": -3, "msgs": [[AHEAD + 0.7, false, "ok"], [AHEAD, 1, "mine as 1"], [AHEAD, false],
			["5", false, "ts as text"], [AHEAD, false, 5], {"ts": AHEAD}, [AHEAD, false, "x", "y"]]},
		c: {"pk": "friend-c", "last": 0, "sent": 0, "unread": 99, "msgs": many},
		d: "not an entry",
		"ABCDEF0123456789ABCDEF0123456789": {"msgs": [[AHEAD, false, "upper case id"]]},
		"0123456789abcdef0123456789abcde": {"msgs": [[AHEAD, false, "31 characters"]]},
		"": {"msgs": []}}}
	var old := {"v": 1, "friends": {
		a: {"pk": "", "last": AHEAD, "sent": OLD, "unread": 5, "msgs": [[OLD, false, "OLD 1"], [OLD + 1, true, "OLD 2"], [OLD + 2, false, "OLD 3"],
			[AHEAD, false, "NEW 1"], [AHEAD + 1, false, "NEW 2"], [AHEAD + 2, true, "NEW 3"]]},
		b: {"pk": "", "last": OLD, "sent": 0, "unread": 2, "msgs": [[OLD, false, "ALL OLD"]]},
		d: {"pk": "friend-d", "last": AHEAD, "sent": AHEAD, "unread": 0, "msgs": [[AHEAD, true, "KEPT"]]}}}
	var plain := {"v": 1, "friends": {a: {"pk": "friend-a", "last": AHEAD + 5, "sent": AHEAD, "unread": 1,
		"msgs": [[AHEAD, true, "HELLO"], [AHEAD + 5, false, "HI"]]}}}
	var cases := [
		["godot_wrote", _files["chat/godot_wrote.chat.json"], _files["chat/godot_wrote.chat.json.bak"]],
		["plain", JSON.stringify(plain, "\t"), null],
		["compact", JSON.stringify(plain), null],
		["mixed", JSON.stringify(mixed, "\t", false), null],
		["old_messages", JSON.stringify(old, "\t"), null],
		["not_json", "{\"v\": 1, \"friends\": {", null],
		["not_json_bak_good", "{\"v\": 1, \"friends\": {", JSON.stringify(plain, "\t")],
		["only_bak", null, JSON.stringify(plain, "\t")],
		["both_bad", "garbage", "[1, 2]"],
		["empty_file", "", null],
		["not_object", "[1, 2, 3]", null],
		["friends_not_object", "{\"v\": 1, \"friends\": [1, 2]}", null],
		["no_friends", "{\"v\": 1}", null],
		["empty_friends", "{\"v\": 1, \"friends\": {}}", null],
		["bom", "\uFEFF" + JSON.stringify(plain, "\t"), null]]
	for cs: Array in cases:
		var name: String = cs[0]
		_user_clear()
		_fresh_game()
		G.profile.friends = {a: {"name": "A"}, b: {"name": "B"}, d: {"name": "D"}}
		G.profile.blocked = [{"id": c, "name": "C", "t": 1}]
		if cs[1] != null:
			_put("user://chat.json", cs[1])
			if name != "godot_wrote":
				_files["chat/%s.chat.json" % name] = cs[1]
		if cs[2] != null:
			_put("user://chat.json.bak", cs[2])
			if name != "godot_wrote":
				_files["chat/%s.chat.json.bak" % name] = cs[2]
		NC.set("_store", {})
		NC.set("_loaded", false)
		var reads := {}
		NC._load()
		var store: Dictionary = (NC.get("_store") as Dictionary).duplicate(true)
		for id: String in [a, b, c, d]:
			reads[id] = {"messages": NC.messages(id), "unread": NC.unread(id), "last_received": NC.last_received(id),
				"last_sent": NC.last_sent(id), "cached_key": NC.cached_key(id)}
		reads["unread_key"] = NC.unread_key()
		reads["unread_total"] = NC.unread_total()
		_case(f, "chat.load", [name], {"store": store, "reads": reads, "file_after": _user_text("user://chat.json"),
			"bak_after": _user_text("user://chat.json.bak")})
	_note(f, "unread_total with FRIENDS CHAT off: chat/godot_wrote.chat.json(.bak) loaded again, the same profile")
	_user_clear()
	_put("user://chat.json", _files["chat/godot_wrote.chat.json"])
	_put("user://chat.json.bak", _files["chat/godot_wrote.chat.json.bak"])
	NC.set("_store", {})
	NC.set("_loaded", false)
	G.settings.friend_chat = false
	_case(f, "chat.unread_total_off", ["godot_wrote"], NC.unread_total())
	_fresh_game()
	_user_clear()
	NC.reset_for_test()


func _put(p: String, text: String) -> void:
	var file := FileAccess.open(p, FileAccess.WRITE)
	file.store_string(text)
	file.close()


# ---------------------------------------------------------------- net_match.gd, net_team_match.gd

func _net_match() -> void:
	var f := "net_match"
	_head(f, "scripts/net_match.gd (QUICK MATCH): its numbers, allowed(id, mine) under DUEL CHALLENGES FROM, skip_ms")
	_consts(f, NM, ["SEEK_S", "SEEK_ALONE_S", "SEEN_MS", "SNUB_MS", "SILENT_MS", "SILENT_AGAIN_MS", "SNUBBED_MAX"])
	_note(f, "allowed: args [id, mine, the state: challenges_from (null: not in the settings), friends, blocked]")
	for cf: Variant in [null, 0, 1, 2, 1.0, 3]:
		_fresh_game()
		if cf == null:
			G.settings.erase("challenges_from")
		else:
			G.settings.challenges_from = cf
		G.profile.friends = {ID_B: {"name": "B"}, ID_C: {"name": "C"}}
		G.profile.blocked = [{"id": ID_C, "name": "C", "t": 1}]
		for id: String in ["", ID_A, ID_B, ID_C, ID_D]:
			_case(f, "allowed", [id, ID_A, {"challenges_from": cf, "friends": [ID_B, ID_C], "blocked": [ID_C]}], NM.allowed(id, ID_A))
	_fresh_game()
	_note(f, "skip_ms(id, unanswered) on one search, in this order; \"fill_snubbed\" puts n entries in _snubbed (its overflow clears it and _silent)")
	var m: Node = NM.new()
	for op: Array in [["skip_ms", ID_A, false], ["skip_ms", ID_A, true], ["skip_ms", ID_A, true], ["skip_ms", ID_A, true],
			["skip_ms", ID_B, true], ["skip_ms", ID_B, false], ["skip_ms", ID_B, true], ["fill_snubbed", 256], ["skip_ms", ID_A, true],
			["fill_snubbed", 257], ["skip_ms", ID_A, true], ["skip_ms", ID_B, true]]:
		if String(op[0]) == "fill_snubbed":
			var sn := {}
			for i in int(op[1]):
				sn["x%d" % i] = i
			m.set("_snubbed", sn)
			_case(f, "fill_snubbed", op.slice(1), null)
		else:
			_case(f, "skip_ms", op.slice(1), m.skip_ms(op[1], op[2]))
	m.free()


func _net_team_match() -> void:
	var f := "net_team_match"
	_head(f, "scripts/net_team_match.gd (DUO / SQUAD QUICK MATCH): its numbers and fill_s (LW_FILL_S in test runs of the editor binary)")
	_consts(f, TM, ["SEEK_S", "FILL_S", "SEEN_MS", "SNUB_MS"])
	var before := OS.get_environment("LW_FILL_S")
	for v: String in ["", "0.5", "3", "40.5", "abc", "-2", "1e1", " 7 "]:
		OS.set_environment("LW_FILL_S", v)
		_case(f, "fill_s", [v], TM.fill_s())
	if before == "":
		OS.unset_environment("LW_FILL_S")
	else:
		OS.set_environment("LW_FILL_S", before)


# ---------------------------------------------------------------- signed with this run's key

func _signed() -> void:
	var f := "signed"
	_head(f, "cards and messages signed with a 2048-bit key made for this run (net_rooms.gd, cloud.gd, net_chat.gd)")
	_note(f, "The key, the ids and the signatures change at every run (nothing secret is kept: the private key lives only in the run); the rest does not.")
	var pk := pk_real
	var id := pk.sha256_text().left(32)
	_case(f, "key", [], {"pk": pk, "id": id})
	_room_checks(f, pk, id)
	_card_checks(f, pk, id)
	var d: Dictionary = NC.seal("HELLO THERE", id, ID_B, T0, pk2_real, key, pk)
	_check(Cl.verify_signed(pk, NC.fchat_text(id, ID_B, T0, String(d.c)), String(d.sig)), "a sealed message's signature")
	_case(f, "seal", ["HELLO THERE", id, ID_B, T0, "THEIR_KEY", pk], d)


## NetRooms.check: a card of this key, and each variant signed again after its change, so only the
## rule it breaks can turn it down. args [name, payload text, topic id, now, me, any_age].
func _room_checks(f: String, pk: String, id: String) -> void:
	_note(f, "rooms.check: NetRooms.check(payload, topic_id, now, me, any_age): args [name, payload text, topic, now, me, any_age]; each card signed (sig over card_text, xs over ext_text) after its change. Lengths count code points (😀 is 1, 2 UTF-16 units: PLAN 2.9); \"written\" cases put a number's text into the payload as is, where Godot's JSON parse is not correctly rounded (1.00000000000000011 reads 1.0000000000000002)")
	var now := T0 + 10
	var base := {"t": "room", "v": 1, "sv": 2, "id": id, "pk": pk, "host": "swift wolf", "name": "night's arena", "size": 2, "filled": 3,
		"total": 4, "rules": "FIRST TO 3 - HP 150", "pw": false, "code": "123456", "ts": T0}
	var rr: String = RR.text({"rounds": 3, "hp": 150})
	var smile := "😀"
	# [name, changes, extension, erase after signing, topic, me, any_age, broken after signing, (written:
	# a field's number text, put into the payload as is)]. A case whose extension can be dropped has
	# "pl" and "pf": a kept extension shows as playing with pf players, a dropped one not.
	var variants: Array = [
		["valid", {}, {}, [], id, "", false, {}],
		["valid, PLAYER's room", {"host": "", "name": ""}, {}, [], id, "", false, {}],
		["valid, names cleaned", {"host": "  josé.müller_99  ", "name": " ma’ room ", "rules": "first to 3, hp 150!"}, {}, [], id, "", false, {}],
		["valid, password, SOLO", {"pw": true, "size": 1, "total": 2, "filled": 2}, {}, [], id, "", false, {}],
		["valid, SQUAD", {"size": 4, "total": 8, "filled": 1}, {}, [], id, "", false, {}],
		["valid, no sv", {}, {}, ["sv"], id, "", false, {}],
		["valid, sv 100", {"sv": 100}, {}, [], id, "", false, {}],
		["valid, sv 1.5", {"sv": 1.5}, {}, [], id, "", false, {}],
		["valid, 75 s old", {"ts": now - 75}, {}, [], id, "", false, {}],
		["stale, 76 s old", {"ts": now - 76}, {}, [], id, "", false, {}],
		["stale, any_age", {"ts": now - 5000}, {}, [], id, "", true, {}],
		["ahead 60 s", {"ts": now + 60}, {}, [], id, "", false, {}],
		["ahead 61 s", {"ts": now + 61}, {}, [], id, "", false, {}],
		["playing, players", {}, {"pl": 1, "pf": 2, "rr": rr}, [], id, "", false, {}],
		["playing, no pf", {}, {"pl": 1}, [], id, "", false, {}],
		["full rules only", {}, {"rr": rr}, [], id, "", false, {}],
		["rr free text", {}, {"rr": "anything"}, [], id, "", false, {}],
		["pl 2: the extension dropped", {}, {"pl": 2, "pf": 2}, [], id, "", false, {}],
		["pf over total: dropped", {}, {"pl": 1, "pf": 5}, [], id, "", false, {}],
		["rr not text: dropped", {}, {"pl": 1, "pf": 2, "rr": 5}, [], id, "", false, {}],
		["rr over 400: dropped", {}, {"pl": 1, "pf": 2, "rr": "[" + "x".repeat(400)}, [], id, "", false, {}],
		["rr 399 + 😀: 400 characters", {}, {"pl": 1, "pf": 2, "rr": "x".repeat(399) + smile}, [], id, "", false, {}],
		["rr 400 + 😀: 401 characters, dropped", {}, {"pl": 1, "pf": 2, "rr": "x".repeat(400) + smile}, [], id, "", false, {}],
		["xs broken: dropped", {}, {"pl": 1, "pf": 2, "rr": rr}, [], id, "", false, {"rr": RR.text({"rounds": 7})}],
		["xs good, sig broken", {}, {"pl": 1, "pf": 2, "rr": rr}, [], id, "", false, {"sig": "AAAA"}],
		["sig broken, no xs", {}, {}, [], id, "", false, {"sig": "AAAA"}],
		["changed after signing", {}, {}, [], id, "", false, {"name": "OTHER ROOM"}],
		["t rgone", {"t": "rgone"}, {}, [], id, "", false, {}],
		["v 2", {"v": 2}, {}, [], id, "", false, {}],
		["v 1.5", {"v": 1.5}, {}, [], id, "", false, {}],
		["v written 1.00000000000000011", {}, {}, [], id, "", false, {}, {"v": "1.00000000000000011"}],
		["v written 1.0000000000000001", {}, {}, [], id, "", false, {}, {"v": "1.0000000000000001"}],
		["no v", {}, {}, ["v"], id, "", false, {}],
		["| in name", {"name": "A|B"}, {}, [], id, "", false, {}],
		["| in host", {"host": "A|B"}, {}, [], id, "", false, {}],
		["| in rules", {"rules": "A|B"}, {}, [], id, "", false, {}],
		["| in code", {"code": "12|456"}, {}, [], id, "", false, {}],
		["pw 1", {"pw": 1}, {}, [], id, "", false, {}],
		["no pw", {}, {}, ["pw"], id, "", false, {}],
		["ts -1", {"ts": -1}, {}, [], id, "", true, {}],
		["ts too big", {"ts": 4102444801}, {}, [], id, "", true, {}],
		["ts 1.5", {"ts": now + 0.5}, {}, [], id, "", false, {}],
		["size 3", {"size": 3, "total": 6, "filled": 1}, {}, [], id, "", false, {}],
		["size 0", {"size": 0, "total": 0, "filled": 0}, {}, [], id, "", false, {}],
		["total not 2 x size", {"total": 6}, {}, [], id, "", false, {}],
		["filled 0", {"filled": 0}, {}, [], id, "", false, {}],
		["filled over total", {"filled": 5}, {}, [], id, "", false, {}],
		["code 5 digits", {"code": "12345"}, {}, [], id, "", false, {}],
		["code +12345", {"code": "+12345"}, {}, [], id, "", false, {}],
		["host 48", {"host": "H".repeat(48)}, {}, [], id, "", false, {}],
		["host 49", {"host": "H".repeat(49)}, {}, [], id, "", false, {}],
		["host 47 + 😀: 48 characters", {"host": "H".repeat(47) + smile}, {}, [], id, "", false, {}],
		["host 48 + 😀: 49 characters", {"host": "H".repeat(48) + smile}, {}, [], id, "", false, {}],
		["rules 48", {"rules": "R".repeat(48)}, {}, [], id, "", false, {}],
		["rules 49", {"rules": "R".repeat(49)}, {}, [], id, "", false, {}],
		["rules 47 + 😀: 48 characters", {"rules": "R".repeat(47) + smile}, {}, [], id, "", false, {}],
		["rules 48 + 😀: 49 characters", {"rules": "R".repeat(48) + smile}, {}, [], id, "", false, {}],
		["name 24", {"name": "N".repeat(24)}, {}, [], id, "", false, {}],
		["name 25", {"name": "N".repeat(25)}, {}, [], id, "", false, {}],
		["name 23 + 😀: 24 characters", {"name": "N".repeat(23) + smile}, {}, [], id, "", false, {}],
		["name 24 + 😀: 25 characters", {"name": "N".repeat(24) + smile}, {}, [], id, "", false, {}],
		["sig over 700", {}, {}, [], id, "", false, {"sig": "A".repeat(701)}],
		["another topic", {}, {}, [], ID_B, "", false, {}],
		["own card", {}, {}, [], id, id, false, {}],
		["id not the key's", {"id": ID_B}, {}, [], ID_B, "", false, {}],
		["blocked host", {}, {}, [], id, "", false, {}]]
	for v: Array in variants:
		var d := _with(base, v[1])
		d.sig = _sig(NR.card_text(d))
		var ext: Dictionary = v[2]
		if not ext.is_empty():
			for k: String in ext:
				d[k] = ext[k]
			# (ext_text stops with a script error on an "rr" that is not text: such a card's "xs" is never
			# checked, so any signature does)
			d.xs = _sig(NR.ext_text(_with(d, {"rr": str(d.rr)}) if d.has("rr") else d))
		for k: String in v[3]:
			d.erase(k)
		for k: String in v[7]:
			d[k] = v[7][k]
		var written: Dictionary = v[8] if v.size() > 8 else {}
		for k: String in written:
			d[k] = "<written %s>" % k
		var payload := JSON.stringify(d)
		for k: String in written:
			var mark := JSON.stringify("<written %s>" % k)
			_check(payload.count(mark) == 1, "rooms.check %s: %s written once" % [v[0], k])
			payload = payload.replace(mark, String(written[k]))
		_fresh_game()
		if String(v[0]) == "blocked host":
			G.profile.blocked = [{"id": id, "name": "X", "t": 1}]
		_case(f, "rooms.check", [v[0], payload, v[4], now, v[5], v[6]], NR.check(payload.to_utf8_buffer(), v[4], now, v[5], v[6]))
	_fresh_game()
	_note(f, "rooms.gone_json: a closing card as published; rooms.card_json: a card as published (both real)")
	var gone: String = NR.gone_json(id, pk, "123456", T0, key)
	_check(Cl.verify_signed(pk, NR.gone_text(id, "123456", T0), String((JSON.parse_string(gone) as Dictionary).sig)), "gone_json's signature")
	_case(f, "rooms.gone_json", [id, pk, "123456", T0], gone)
	var fields := {"host": "SWIFTWOLF42", "name": "NIGHT ARENA", "size": 2, "filled": 4, "total": 4, "rules": "FIRST TO 3", "pw": false,
		"code": "123456", "rr": rr, "pl": true, "pf": 3}
	var card: String = NR.card_json(fields, id, pk, T0, key)
	_case(f, "rooms.card_json", [fields, id, pk, T0], card)
	_case(f, "rooms.check", ["card_json's card", card, id, now, "", false], NR.check(card.to_utf8_buffer(), id, now, "", false))


## Cloud._check_card (a Cloud made here, never in the tree: no connection): player cards of this key
## at this run's wall clock, each variant signed again after its change. args [name, payload, now].
func _card_checks(f: String, pk: String, id: String) -> void:
	_note(f, "cloud.check_card: Cloud._check_card(payload) at the run's wall clock (args [name, payload, now]): out the directory entry, {} when not listed")
	var now := int(Time.get_unix_time_from_system())
	var c := {"name": "josé wolf", "bundle": "neon", "avatar": "royal", "banner": "hive", "level": 12, "signature": "gg, wp!"}
	var career := {"matches": 10, "wins": 4, "kills": 25, "kd": 250, "hs": 14}
	var cl: Node = Cl.new()
	var payloads: Array = []
	payloads.append(["v3", Cl.card_json(_with(c, {"career": career}), id, pk, now, key)])
	payloads.append(["v3 career hidden", Cl.card_json(_with(c, {"career": {}}), id, pk, now, key)])
	payloads.append(["v2", Cl.card_json(c, id, pk, now, key)])
	payloads.append(["v2 unknown picture and banner, level 5000", Cl.card_json(_with(c, {"avatar": "dragon", "banner": "nope", "level": 5000}), id, pk, now, key)])
	payloads.append(["v2 level 0, unknown outfit", Cl.card_json(_with(c, {"level": 0, "bundle": "nope"}), id, pk, now, key)])
	payloads.append(["v2 level -1", Cl.card_json(_with(c, {"level": -1}), id, pk, now, key)])
	payloads.append(["v2 | in signature", Cl.card_json(_with(c, {"signature": "GG|WP"}), id, pk, now, key)])
	payloads.append(["v2 signature 64", Cl.card_json(_with(c, {"signature": "S".repeat(64)}), id, pk, now, key)])
	payloads.append(["v2 signature 65", Cl.card_json(_with(c, {"signature": "S".repeat(65)}), id, pk, now, key)])
	payloads.append(["v2 signature 63 + 😀: 64 characters", Cl.card_json(_with(c, {"signature": "S".repeat(63) + "😀"}), id, pk, now, key)])
	payloads.append(["v2 signature 64 + 😀: 65 characters", Cl.card_json(_with(c, {"signature": "S".repeat(64) + "😀"}), id, pk, now, key)])
	payloads.append(["v3 wins over matches", Cl.card_json(_with(c, {"career": _with(career, {"wins": 11})}), id, pk, now, key)])
	payloads.append(["v2 nine minutes ahead", Cl.card_json(c, id, pk, now + 540, key)])
	payloads.append(["v2 eleven minutes ahead", Cl.card_json(c, id, pk, now + 660, key)])
	var v1 := {"t": "card", "id": id, "name": "OLDTIMER", "bundle": "desert", "pk": pk, "ts": now,
		"sig": _sig(Cl.card_text(id, "OLDTIMER", "desert", now))}
	payloads.append(["v1", JSON.stringify(v1)])
	payloads.append(["v explicit 1", JSON.stringify(_with(v1, {"v": 1}))])
	var level_half: Dictionary = JSON.parse_string(Cl.card_json(c, id, pk, now, key))
	level_half.level = 12.5
	level_half.sig2 = _sig(Cl.card2_text(id, String(c.name), String(c.bundle), String(c.avatar), String(c.banner), 12, String(c.signature), now))
	payloads.append(["v2 level 12.5", JSON.stringify(level_half)])
	var other: Dictionary = JSON.parse_string(Cl.card_json(c, id, pk, now, key))
	other.sig2 = _sig(Cl.card2_text(id, String(c.name), String(c.bundle), String(c.avatar), String(c.banner), 12, String(c.signature), now), key2)
	payloads.append(["v2 signed by another key", JSON.stringify(other)])
	for p: Array in payloads:
		cl.directory.clear()
		cl._check_card(String(p[1]).to_utf8_buffer())
		_case(f, "cloud.check_card", [p[0], p[1], now], cl.directory.get(id, {}))
	cl.free()
