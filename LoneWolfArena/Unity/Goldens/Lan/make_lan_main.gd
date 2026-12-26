extends SceneTree
## unity/lan: THE LAN GOLDEN OF THE QUIET READER AND THE SEEK (LoneWolfArena/Unity/Goldens/Lan/lan_main.json, read by the
## lan lane's LanGoldenTests beside lan.json): what scripts/lan.gd on main gives for what comes from the network
## (read_json and _numbers_tame, the seek's random number and is_seek), made by the real Godot game (the worktree's own
## LoneWolfArena, which must be main's for these files). lan.json is the golden of the rest (make_lan.gd, the same main:
## run that one first, its datagrams and messages are read here). One JSON file:
##   main, godot    main's commit and the Godot version that made it
##   sources        lan.gd's and lan_unit_check.gd's last commits at main
##   constants      lan.gd's PROTOCOL at main (the Godot game's numbers stay below 100: the Unity game's start at 100)
##   seek           what the is_seek rows were asked with: the host's protocol (lan.json's PROTOCOL) and own_n, the
##                  random number of the host's own last JOIN
##   read_json      [name, the bytes (hex), JSON of what read_json gave ({}: nothing read)]: every datagram of
##                  lan.json's read_beacon and is_seek cases ("read_beacon/<name>", "is_seek/<name>"), every pairing
##                  message of its check_pair cases as _poll_server reads the frame ("check_pair/<name>"), then
##                  lan_unit_check.gd's junk (_quiet, _unclosed, _nul_flood) and a stranger's datagrams
##   numbers_tame   [text, _numbers_tame's answer]: lan_unit_check.gd's answers and a few more
##   is_seek        [name, datagram (hex), is_seek's answer], asked of a host Lan with seek's protocol and own_n: each
##                  is_seek datagram of lan.json ("golden/<name>") and seeks of main's shape ({"lw", "t": "seek", "n": 16
##                  lower-case hex digits}, each with one thing changed)
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder, as make_lan.gd:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --path . -s Unity/Goldens/Lan/make_lan_main.gd -- <out dir>
## <out dir> is LoneWolfArena/Unity/Goldens/Lan (the only argument: no machine path is written into a committed file;
## lan.json is read from it). It refuses to run (exit 2, before the game's autoloads start) without that user folder,
## or with LW_NET_ROLE or LW_MQTT_URL set, and (exit 1) when the worktree's lan.gd or lan_unit_check.gd is not main's.
## Nothing goes online and no socket is opened: the Lan is never in the tree, and only its static functions and
## is_seek run. Exit code: 0 written; 1 a Godot result failed this script's own checks; 2 usage.

const MAIN := "ead26469"
const SOURCES := ["scripts/lan.gd", "tests/lan_unit_check.gd"]
const OWN_N := "a1b2c3d4e5f60789"       # the host's own last JOIN's number (is_seek: not answered)
const N := "0123456789abcdef"           # another phone's

var lan_gd                              # the game's lan.gd (untyped: its constants are read by name)
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_lan_main: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
		quit(2)
		return
	_run()


## Why this run would touch a Godot user folder that is not its own ("" when it is its own): XDG_DATA_HOME must be
## set, must not be the machine's shared default, and must hold the user folder Godot uses.
func _not_own_user_folder() -> String:
	var xdg := OS.get_environment("XDG_DATA_HOME").simplify_path().trim_suffix("/")
	if xdg == "" or not xdg.is_absolute_path():
		return "XDG_DATA_HOME is not set (Godot would use the machine's shared user folder)"
	if xdg == OS.get_environment("HOME").path_join(".local/share").simplify_path():
		return "XDG_DATA_HOME is the machine's shared default"
	if not OS.get_user_data_dir().simplify_path().begins_with(xdg + "/"):
		return "the user folder is not inside XDG_DATA_HOME"
	return ""


func _fail(why: String) -> void:
	_failed = true
	printerr("make_lan_main FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or OS.get_environment("LW_NET_ROLE") != "" or OS.get_environment("LW_MQTT_URL") != "":
		printerr("usage: godot --headless --path . -s make_lan_main.gd -- <Goldens/Lan folder> (LW_NET_ROLE and LW_MQTT_URL unset)")
		quit(2)
		return
	var out := args[0].simplify_path()
	for p: String in SOURCES:
		if OS.execute("git", ["diff", "--quiet", MAIN, "--", ProjectSettings.globalize_path("res://" + p)]) != 0:
			printerr("make_lan_main: the worktree's %s is not main %s's" % [p, MAIN])
			quit(1)
			return
	var old = JSON.parse_string(FileAccess.get_file_as_string(out.path_join("lan.json")))
	if not old is Dictionary or String(old.get("main", "")) != MAIN:
		printerr("make_lan_main: no lan.json of main %s in the out folder (it must be Goldens/Lan; make_lan.gd first)" % MAIN)
		quit(2)
		return
	lan_gd = load("res://scripts/lan.gd")
	if not lan_gd is GDScript or root.get_node_or_null("Game") == null:
		printerr("make_lan_main: the game's scripts or the Game autoload did not load")
		quit(1)
		return
	var proto := int(old.constants.PROTOCOL)
	var g := {"main": MAIN, "godot": Engine.get_version_info().string, "sources": _sources(),
		"constants": {"PROTOCOL": lan_gd.get_script_constant_map()["PROTOCOL"]}, "seek": {"protocol": proto, "own_n": OWN_N}}
	g["read_json"] = _read_json(old)
	g["numbers_tame"] = _numbers_tame()
	g["is_seek"] = _is_seek(old, proto)
	if _failed:
		quit(1)
		return
	var f := FileAccess.open(out.path_join("lan_main.json"), FileAccess.WRITE)
	if f == null:
		printerr("make_lan_main: cannot write lan_main.json in the out folder")
		quit(1)
		return
	f.store_string(JSON.stringify(g, "\t") + "\n")
	f.close()
	print("make_lan_main: wrote lan_main.json (%d read_json, %d numbers_tame, %d is_seek cases)" % [g.read_json.size(),
		g.numbers_tame.size(), g.is_seek.size()])
	quit(0)


func _sources() -> Dictionary:
	var s := {}
	for p: String in SOURCES:
		var o := []
		OS.execute("git", ["log", "-1", "--format=%h", MAIN, "--", ProjectSettings.globalize_path("res://" + p)], o)
		s[p] = String(o[0]).strip_edges() if not o.is_empty() else ""
	return s


## Bytes from their hex (lan.json's datagrams).
static func _unhex(h: String) -> PackedByteArray:
	var b := PackedByteArray()
	for i in range(0, h.length(), 2):
		b.append(h.substr(i, 2).hex_to_int())
	return b


## `head`, then `unit` as often as it fits in `size` bytes with `tail` after it, then `tail` (ASCII).
static func _pad(head: String, unit: String, tail: String, size: int) -> PackedByteArray:
	var s := head
	while s.length() + unit.length() + tail.length() <= size:
		s += unit
	return (s + tail).to_ascii_buffer()


## What came from the network that read_json reads: lan.json's datagrams and messages, then junk.
func _read_json(old: Dictionary) -> Array:
	var cases := []
	for r: Array in old.read_beacon:
		cases.append(["read_beacon/" + String(r[0]), _unhex(String(r[1]))])
	for r: Array in old.is_seek:
		cases.append(["is_seek/" + String(r[0]), _unhex(String(r[1]))])
	for c: Dictionary in old.check_pair:
		cases.append(["check_pair/" + String(c.name), String(c.message).to_utf8_buffer()])
	# lan_unit_check.gd _quiet: bytes that are no JSON object of this game
	var beacon := "{\"bundle\":\"default\",\"id\":\"x\",\"lw\":4,\"name\":\"A\",\"nonce\":\"00112233445566778899aabbccddeeff\",\"pk\":\"k\",\"port\":47791,\"t\":\"host\"}"
	cases.append(["not_utf8", PackedByteArray([0x7B, 0xFF, 0xFE, 0x22, 0xC3, 0xA9, 0x7D])])
	cases.append(["utf8_not_ascii", beacon.replace("\"t\":\"host\"", "\"t\":\"h\u00f6st\"").to_utf8_buffer()])
	cases.append(["a_nul_byte", PackedByteArray([0x7B, 0x22, 0x74, 0x00, 0x22, 0x7D])])
	cases.append(["open_brace_junk", "{junk".to_utf8_buffer()])
	cases.append(["brackets_3000", ("[".repeat(3000) + "]".repeat(3000)).to_utf8_buffer()])
	cases.append(["exponent_999", "{\"lw\":1e999,\"t\":\"host\"}".to_utf8_buffer()])
	cases.append(["exponent_minus_999", "{\"lw\":-1e-999,\"t\":\"seek\"}".to_utf8_buffer()])
	cases.append(["digits_601", ("{\"lw\":1%s,\"t\":\"seek\"}" % "0".repeat(600)).to_utf8_buffer()])
	cases.append(["lone_brace", PackedByteArray([0x7B])])
	cases.append(["seek_nul_escape", "{\"lw\":4,\"t\":\"seek\",\"n\":\"0123456789abcdef\",\"v\":\"\\u0000\"}".to_utf8_buffer()])
	cases.append(["seek_nul_escapes_38", ("{\"lw\":4,\"t\":\"seek\",\"n\":\"%s\"}" % "\\u0000".repeat(38)).to_utf8_buffer()])
	cases.append(["beacon_nul_escape", beacon.replace("\"t\":\"host\"", "\"t\":\"host\",\"x\":\"\\u0000\"").to_utf8_buffer()])
	cases.append(["key_nul_escape", "{\"\\u0000\":1}".to_utf8_buffer()])
	cases.append(["deep_nul_escape", ("[".repeat(500) + "\"\\u0000\"" + "]".repeat(500)).to_utf8_buffer()])
	# _quiet: JSON (or nearly) that is no message of this game
	cases.append(["objects_600_deep", ("{\"a\":".repeat(600) + "1" + "}".repeat(600)).to_utf8_buffer()])
	cases.append(["lone_surrogate", "{\"t\":\"\\ud800\"}".to_utf8_buffer()])
	cases.append(["bad_escape", "{\"t\":\"\\x\"}".to_utf8_buffer()])
	cases.append(["kind_number_nested", "{\"lw\":4,\"t\":7,\"n\":[1,{\"x\":null}]}".to_utf8_buffer()])
	cases.append(["pair_id_number", "{\"lw\":4,\"t\":\"pair\",\"id\":5,\"caps\":{}}".to_utf8_buffer()])
	cases.append(["digits_in_strings", "{\"lw\":4,\"n\":\"1e999\",\"t\":\"seek\"}".to_utf8_buffer()])
	cases.append(["plain_numbers", "{\"a\":-12.5e+10,\"b\":\"0123456789012345678901234567890123\"}".to_utf8_buffer()])
	cases.append(["escaped_backslash_u0000", "{\"a\":\"\\\\u0000\",\"d\":\"\\\\\\\\u0000\"}".to_utf8_buffer()])
	# _unclosed: a frame as long as a pairing frame may be whose string never closes, and the same closed
	cases.append(["unclosed_4096", ("{\"" + "\\\"".repeat(2047)).to_ascii_buffer()])
	cases.append(["closed_4096", ("{\"" + "\\\"".repeat(2045) + "\":1}").to_ascii_buffer()])
	# _nul_flood: a datagram as long as a beacon may be, of \u0000 escapes, and the same with \u0041
	cases.append(["nul_flood_232", ("{\"t\":\"%s\"}" % "\\u0000".repeat(232)).to_ascii_buffer()])
	cases.append(["a_flood_232", ("{\"t\":\"%s\"}" % "\\u0041".repeat(232)).to_ascii_buffer()])
	# a stranger's datagrams on the Wi-Fi (the Unity port's probe of 21 Dec: each one logged there)
	cases.append(["nul_escapes_1400", _pad("{\"lw\":3,\"t\":\"host\",\"x\":\"", "\\u0000", "\"}", 1400)])
	cases.append(["a_escapes_1400", _pad("{\"lw\":3,\"t\":\"host\",\"x\":\"", "\\u0041", "\"}", 1400)])
	cases.append(["junk_brace", "{this is not json at all}".to_ascii_buffer()])
	cases.append(["huge_number", "{\"lw\":1e999,\"t\":\"host\"}".to_ascii_buffer()])
	cases.append(["long_number", ("{\"lw\":" + "9".repeat(600) + ",\"t\":\"host\"}").to_ascii_buffer()])
	cases.append(["open_string_quotes_1400", _pad("{\"t\":\"", "\\\"", "", 1400)])
	cases.append(["nul_escapes_256", _pad("{\"lw\":3,\"t\":\"seek\",\"x\":\"", "\\u0000", "\"}", 256)])
	cases.append(["godot_p4_shape", ("{\"bundle\":\"default\",\"caps\":[],\"id\":\"x\",\"lw\":4,\"name\":\"A\",\"nonce\":"
		+ "\"00112233445566778899aabbccddeeff\",\"pk\":\"k\",\"port\":47791,\"t\":\"host\",\"v\":\"1.14.1\"}").to_ascii_buffer()])
	cases.append(["empty_object", "{}".to_ascii_buffer()])
	cases.append(["an_array", "[1,2]".to_ascii_buffer()])
	cases.append(["nothing", PackedByteArray()])
	cases.append(["bom_first", PackedByteArray([0xEF, 0xBB, 0xBF, 0x7B, 0x7D])])
	cases.append(["a_byte_7f", PackedByteArray([0x7B, 0x22, 0x74, 0x22, 0x3A, 0x22, 0x7F, 0x22, 0x7D])])
	var rows := []
	for c: Array in cases:
		rows.append([c[0], (c[1] as PackedByteArray).hex_encode(), JSON.stringify(lan_gd.read_json(c[1]))])
	for r: Array in rows:
		if String(r[0]) in ["nul_escapes_1400", "nul_escapes_256", "nul_flood_232", "huge_number", "long_number",
				"junk_brace", "open_string_quotes_1400", "not_utf8", "utf8_not_ascii", "a_nul_byte"] and String(r[2]) != "{}":
			_fail("read_json read %s: %s" % [r[0], r[2]])
		if String(r[0]) in ["a_escapes_1400", "a_flood_232", "closed_4096", "plain_numbers"] and String(r[2]) == "{}":
			_fail("read_json did not read %s" % r[0])
	return rows


## _numbers_tame's answers: lan_unit_check.gd _unclosed's, then a few more.
func _numbers_tame() -> Array:
	var texts := ["{\"lw\":4,\"t\":\"seek\",\"n\":\"1e999\"}", "{\"lw\":1e999}", "{\"a\":\"x\\\",1e999\"}",
		"{\"a\":\"x\\\\\",\"b\":1e999}", "{\"a\":-12.5e+10,\"b\":1E-02,\"c\":1e+-+99}", "{\"a\":1e+100}", "{\"a\":1e5e5}",
		"{\"a\":%s}" % "1".repeat(24), "{\"a\":%s}" % "1".repeat(25), "{\"a\":true,\"b\":false,\"c\":null}",
		"{\"a\":\"\\u0000\"}", "{\"\\u0000\":1}", "{\"a\":\"x\\u00000\"}", "{\"a\":\"\\\\\\u0000\"}", "{\"a\":\"\\\\u0000\"}",
		"{\"a\":\"u0000\",\"b\":\"\\u0001\\u0010\\u0100\\u1000\\ud800\"}", "{\"a\":\"\\u000\"}", "{\"a\":1}\\u0000",
		"{\"a\":1e99}", "{\"a\":1e-99}", "{\"a\":-1E+99}", "{\"a\":0.000000000000000000001}", "{\"a\":\"\\u00\"}",
		"{\"a\":\"\\U0000\"}", "{\"a\":\"\\u0000", "\\u0000", "{\"a\":\"\\\\\"}\"\\u0000\"", "", "{}", "1e5",
		"{\"a\":[1,2,3e+12,-4.5E-6]}", "{\"a\":\"%s\"}" % "9".repeat(200)]
	var rows := []
	for t: String in texts:
		rows.append([t, lan_gd._numbers_tame(t)])
	return rows


## is_seek of a host Lan (never in the tree) with lan.json's protocol and its own last JOIN's number.
func _is_seek(old: Dictionary, proto: int) -> Array:
	var host = lan_gd.new()
	host.proto = proto
	host._seek_n = OWN_N
	var cases := []
	for r: Array in old.is_seek:
		cases.append(["golden/" + String(r[0]), _unhex(String(r[1]))])
	var seek := {"lw": proto, "t": "seek", "n": N}
	var changed := [["seek", {}], ["own_number", {"n": OWN_N}], ["with_a_version", {"v": "1.14.1"}],
		["with_an_id_too", {"id": "someone"}], ["number_capitals", {"n": N.to_upper()}], ["number_short", {"n": N.left(15)}],
		["number_long", {"n": N + "0"}], ["number_not_hex", {"n": N.left(15) + "g"}], ["number_a_number", {"n": 1234}],
		["number_null", {"n": null}], ["kind_number", {"t": 7}], ["kind_host", {"t": "host"}], ["protocol_2", {"lw": 2}],
		["protocol_6", {"lw": 6}], ["protocol_100", {"lw": 100}], ["protocol_whole_float", {"lw": float(proto)}],
		["protocol_fraction", {"lw": proto + 0.5}], ["protocol_text", {"lw": str(proto)}], ["protocol_0", {"lw": 0}]]
	for c: Array in changed:
		var d := seek.duplicate()
		d.merge(c[1], true)
		cases.append([c[0], JSON.stringify(d).to_utf8_buffer()])
	for k: String in ["n", "t", "lw"]:
		var d := seek.duplicate()
		d.erase(k)
		cases.append(["no_" + k, JSON.stringify(d).to_utf8_buffer()])
	var old_shape := {"lw": proto, "t": "seek", "id": "someone"}
	cases.append(["old_shape", JSON.stringify(old_shape).to_utf8_buffer()])
	var text := JSON.stringify(seek)
	for size: int in [256, 257]:          # (a "pad" first: {"pad":"x...", then the seek's own keys)
		var k := size - 9 - text.length()
		cases.append(["size_%d" % size, (("{\"pad\":\"%s\"," % "x".repeat(k)) + text.substr(1)).to_ascii_buffer()])
	cases.append(["nul_escape", text.replace("}", ",\"x\":\"\\u0000\"}").to_ascii_buffer()])
	cases.append(["not_ascii", text.replace("}", ",\"x\":\"\u00e9\"}").to_utf8_buffer()])
	cases.append(["huge_number", text.replace("}", ",\"x\":1e999}").to_ascii_buffer()])
	cases.append(["space_first", (" " + text).to_ascii_buffer()])
	cases.append(["an_array", ("[" + text + "]").to_ascii_buffer()])
	cases.append(["not_json", "{seek".to_ascii_buffer()])
	cases.append(["nothing", PackedByteArray()])
	var rows := []
	for c: Array in cases:
		rows.append([c[0], (c[1] as PackedByteArray).hex_encode(), host.is_seek(c[1])])
	host.free()
	for r: Array in rows:
		var want: bool = String(r[0]) in ["seek", "with_a_version", "with_an_id_too", "protocol_6", "protocol_whole_float", "size_256",
			"golden/seek", "golden/version_missing", "golden/version_odd", "golden/size_256"]
		if bool(r[2]) != want:
			_fail("is_seek(%s) gave %s" % [r[0], r[2]])
		if String(r[0]).begins_with("size_") and _unhex(String(r[1])).size() != int(String(r[0]).trim_prefix("size_")):
			_fail("%s is %d bytes" % [r[0], _unhex(String(r[1])).size()])
	return rows
