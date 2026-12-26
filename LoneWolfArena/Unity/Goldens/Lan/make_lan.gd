extends SceneTree
## unity/lan STEP 1: THE LAN GOLDEN of the Unity port (LoneWolfArena/Unity/Goldens/Lan/lan.json, read by the lan lane's
## LanGoldenTests, Tests/Net.Protocol/Lan): what scripts/lan.gd on main gives for PLAY WITHOUT INTERNET's protocol, made
## by the real Godot game (the worktree's own LoneWolfArena, which must be main's for these files: lan.gd, cloud.gd,
## game.gd, character_model.gd and lobby_lan.gd run as they are). One JSON file:
##   main, godot    main's commit and the Godot version that made it
##   sources        the Godot files and their last commits on main
##   constants      lan.gd's constants and Cloud's that the local match uses (MAX_MESSAGE, SILENCE_MS, AWAY_MS)
##   app            the game's version as lan.gd says it (app_version) and the optional features it lists (CAPS)
##   overrides      what a Lan answers where it changes Cloud: grace_ms, resume_allowed, self_grace_ms,
##                  direct_allowed, link_tag
##   keys           the test keys (Goldens/Crypto: key1 the host's, key2 the guest's, key3 a third phone's; TEST KEYS
##                  FOR GOLDENS ONLY) and the player ids _use_key gives them
##   pairing_key    [pin, nonce, host_id, the key (hex)] for codes, nonces and ids of every kind
##   pair_text      [guest_id, host_id, box, nonce, who, bundle, caps, the text]
##   room_keys      [secret (hex), pairing key (hex), aes (hex), mac (hex)]
##   frames         [the message's JSON, the bytes _frame_to put on a real TCP connection on loopback (hex)]; the
##                  messages hold no int (JSON reads every number as a float), so the JSON reads back to the message
##   beacons        [name, the profile's name, its outfit, the game port, the nonce, the datagram the host sends (hex:
##                  _send_datagram's JSON.stringify(beacon()))] of the host (key1)
##   seek_msg       [the search's random number, the datagram the JOIN sends (hex)]
##   read_beacon    [name, datagram (hex), JSON of what read_beacon gave ({}: dropped)]: main's own protocol, then
##                  those of other versions of the game (UPDATE NEEDED)
##   is_seek        [name, datagram (hex), is_seek's answer, other_seek's] (asked of the host: keys.host_id, OWN_N the
##                  random number of its own last JOIN)
##   version_text   [JSON of what came as "v", version_text's answer]
##   caps           [JSON of what came as "caps", caps_ok's answer, caps_of's]
##   shared_caps    [theirs, ours, shared_caps' answer]
##   texts          what the page says of other versions: update_text [the other's protocol, its version, this phone's
##                  protocol, the text] and line_for's lines {host_other_seek, join_all_update, join_one_playable}
##   check_pair     {name, host: the host's state before {role, code, nonce, room, in_session, blocked, tries},
##                  message: the JSON text of the guest's "pair" message (what _poll_server reads the frame as), answer:
##                  what check_pair gave ({ok, why} or {ok, who, caps, keys: [aes hex, mac hex]}), tries: _tries after,
##                  code_changed: whether code_changed came (the new code and nonce are random)}. Each case starts past
##                  the gap between two tries and the lock, with no guest asking
## The pairing messages are made by Godot's own pair_message (a guest Lan with key2) and parsed as the host's
## _poll_server parses them; their secret and RSA padding are random, so each run makes new ones (and new room keys):
## the C# host must answer every message as Godot's host did, with the same keys. Godot script errors are not cases
## here (a "t" that is a number: lan.gd's != with a String stops the function): LanUnitTests checks what the port does.
## Run from LoneWolfArena/ (imported once with --import), with the lane's own user folder:
##   XDG_DATA_HOME=<lane scratch>/xdg godot --headless --path . -s <this file> -- <out dir>
## <out dir> is LoneWolfArena/Unity/Goldens/Lan (the only argument: no machine path is written into a committed file;
## the test keys are read from the Crypto folder beside it). It refuses to run (exit 2, before the game's autoloads
## start) without that user folder, or with LW_NET_ROLE or LW_MQTT_URL set. Nothing goes online: no Cloud enters the
## tree, Game.autotest is "unit" while it runs (nothing is saved), the only socket is a TCP pair on 127.0.0.1 with a
## port the system picks. The game's scripts are loaded at run time (load()): a -s script is compiled before the
## autoloads exist, and the game's code names them. Exit code: 0 written; 1 a Godot result failed this script's own
## checks; 2 usage.

const MAIN := "ead26469"
const SOURCES := ["scripts/lan.gd", "scripts/cloud.gd", "autoload/game.gd", "scripts/character_model.gd",
	"scripts/lobby_lan.gd", "tests/lan_unit_check.gd"]
const TEST_KEY := "TEST KEY FOR GOLDENS ONLY\n"
const CODE := "4821"
const NONCE := "00112233445566778899aabbccddeeff"
const NONCE2 := "ffeeddccbbaa99887766554433221100"
const OWN_N := "a1b2c3d4e5f60789"       # the host's own last JOIN's number (is_seek: not answered)
const N := "0123456789abcdef"           # another phone's

var lan_gd                              # the game's scripts (untyped: their constants are read by name)
var cloud_gd
var lobby_lan_gd
var game: Node
var host                                # the host's Lan (key1) and the guest's (key2)
var guest
var _failed := false


func _initialize() -> void:
	var why := _not_own_user_folder()
	if why != "":
		# before the autoloads enter the tree (on the first frame): Game._ready never reads the folder
		for n: Node in root.get_children():
			root.remove_child(n)
			n.free()
		printerr("make_lan: %s; run it with XDG_DATA_HOME=<lane scratch>/xdg, a folder of its own" % why)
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
	printerr("make_lan FAIL: ", why)


func _run() -> void:
	await process_frame                 # (_initialize runs before the root enters the tree)
	var args := OS.get_cmdline_user_args()
	if args.size() != 1 or OS.get_environment("LW_NET_ROLE") != "" or OS.get_environment("LW_MQTT_URL") != "":
		printerr("usage: godot --headless --path . -s make_lan.gd -- <Goldens/Lan folder> (LW_NET_ROLE and LW_MQTT_URL unset)")
		quit(2)
		return
	var out := args[0].simplify_path()
	for p: String in SOURCES:
		if OS.execute("git", ["diff", "--quiet", MAIN, "--", ProjectSettings.globalize_path("res://" + p)]) != 0:
			printerr("make_lan: the worktree's %s is not main %s's" % [p, MAIN])
			quit(1)
			return
	lan_gd = load("res://scripts/lan.gd")
	cloud_gd = load("res://scripts/cloud.gd")
	lobby_lan_gd = load("res://scripts/lobby_lan.gd")
	game = root.get_node_or_null("Game")
	if not lan_gd is GDScript or not cloud_gd is GDScript or not lobby_lan_gd is GDScript or game == null:
		printerr("make_lan: the game's scripts or the Game autoload did not load")
		quit(1)
		return
	var keys := {}
	for n in [1, 2, 3]:
		var k := CryptoKey.new()
		var text := FileAccess.get_file_as_string(out.get_base_dir().path_join("Crypto/key%d_private.txt" % n))
		if not text.begins_with(TEST_KEY) or k.load_from_string(text.substr(TEST_KEY.length())) != OK:
			printerr("make_lan: Crypto/key%d_private.txt does not load (the out folder must be Goldens/Lan)" % n)
			quit(2)
			return
		keys[n] = k
	var saved_at: String = game.autotest
	var saved_profile: Dictionary = game.profile.duplicate(true)
	game.autotest = "unit"              # (nothing is saved)
	game.profile = game.DEFAULT_PROFILE.duplicate(true)

	host = lan_gd.new()
	host._use_key(keys[1])
	guest = lan_gd.new()
	guest._use_key(keys[2])
	var third = lan_gd.new()
	third._use_key(keys[3])
	var g := {"main": MAIN, "godot": Engine.get_version_info().string}
	g["sources"] = _sources()
	g["constants"] = _constants()
	g["app"] = {"version": lan_gd.app_version(), "caps": lan_gd.CAPS}
	g["overrides"] = _overrides()
	g["keys"] = {"host": "key1_private", "guest": "key2_private", "third": "key3_private", "host_id": host.my_id,
		"guest_id": guest.my_id, "third_id": third.my_id}
	g["pairing_key"] = _pairing_keys()
	g["pair_text"] = _pair_texts()
	g["room_keys"] = _room_keys()
	g["frames"] = _frames()
	g["beacons"] = _beacons()
	g["seek_msg"] = _seek_msgs()
	g["read_beacon"] = _read_beacons()
	g["is_seek"] = _seeks()
	g["version_text"] = _version_texts()
	g["caps"] = _caps_lists()
	g["shared_caps"] = _shared()
	g["texts"] = _texts()
	g["check_pair"] = _check_pairs(third)
	host.free()
	guest.free()
	third.free()
	game.profile = saved_profile
	game.autotest = saved_at
	if _failed:
		quit(1)
		return
	var f := FileAccess.open(out.path_join("lan.json"), FileAccess.WRITE)
	if f == null:
		printerr("make_lan: cannot write lan.json in the out folder")
		quit(1)
		return
	f.store_string(JSON.stringify(g, "\t") + "\n")
	f.close()
	print("make_lan: wrote lan.json (%d read_beacon, %d is_seek, %d check_pair cases)" % [g.read_beacon.size(),
		g.is_seek.size(), g.check_pair.size()])
	quit(0)


func _sources() -> Dictionary:
	var s := {}
	for p: String in SOURCES:
		var o := []
		OS.execute("git", ["log", "-1", "--format=%h", MAIN, "--", ProjectSettings.globalize_path("res://" + p)], o)
		s[p] = String(o[0]).strip_edges() if not o.is_empty() else ""
	return s


func _constants() -> Dictionary:
	var c := {}
	var lan_c: Dictionary = lan_gd.get_script_constant_map()
	for k: String in ["DISCOVERY_PORT", "GAME_PORT", "PROTOCOL", "CODE_DIGITS", "MAX_TRIES", "HOST_TIMEOUT_MS",
			"PAIR_WAIT_MS", "ACCEPT_WAIT_MS", "WRONG_GAP_MS", "LOCK_MS", "MAX_QUEUE", "MAX_DATAGRAM", "MAX_HOSTS",
			"MAX_PENDING", "STRETCH", "CAPS_MAX"]:
		c[k] = lan_c[k]
	var cloud_c: Dictionary = cloud_gd.get_script_constant_map()
	for k: String in ["MAX_MESSAGE", "SILENCE_MS", "AWAY_MS", "AWAY_GRACE_MS", "SELF_GRACE_MS"]:
		c["Cloud." + k] = cloud_c[k]
	return c


func _overrides() -> Dictionary:
	var l = lan_gd.new()
	var o := {"grace_ms": l.grace_ms(), "resume_allowed": l.resume_allowed(), "self_grace_ms": l.self_grace_ms(),
		"direct_allowed": l.direct_allowed(), "link_tag": l.link_tag()}
	l.free()
	return o


func _pairing_keys() -> Array:
	var rows := []
	for p: Array in [[CODE, NONCE, host.my_id], ["0000", NONCE, host.my_id], ["9999", NONCE2, guest.my_id],
			["", NONCE, host.my_id], ["12345", NONCE, host.my_id], ["١٢٣٤", NONCE, host.my_id],
			[CODE, "é".repeat(32), host.my_id], [CODE, NONCE, ""], [CODE, NONCE, "0123456789abcdef0123456789abcdef"],
			["4822", NONCE, host.my_id]]:
		rows.append([p[0], p[1], p[2], lan_gd.pairing_key(p[0], p[1], p[2]).hex_encode()])
	return rows


func _pair_texts() -> Array:
	var rows := []
	for p: Array in [[guest.my_id, host.my_id, "Ym94", NONCE, "GUEST", "default", []], ["", "", "", "", "", "", []],
			["a|b", "c", "d=", "e", "ÉLAN WOLF ✓ 🐺", "neon", []],
			[guest.my_id, host.my_id, "Ym94", NONCE, "GUEST", "default", ["rules"]],
			[guest.my_id, host.my_id, "Ym94", NONCE, "GUEST", "default", ["rules", "again", "lan_id2"]]]:
		rows.append(p + [lan_gd.pair_text(p[0], p[1], p[2], p[3], p[4], p[5], p[6])])
	return rows


func _room_keys() -> Array:
	var counting := PackedByteArray()
	for i in 32:
		counting.append(i)
	var ones := PackedByteArray()
	ones.resize(32)
	ones.fill(255)
	var pk: PackedByteArray = lan_gd.pairing_key(CODE, NONCE, host.my_id)
	var rows := []
	for p: Array in [[counting, pk], [ones, counting], [PackedByteArray(), pk], [counting, PackedByteArray([7])],
			[ones.slice(0, 16), pk]]:
		var k: Array = lan_gd.room_keys(p[0], p[1])
		rows.append([(p[0] as PackedByteArray).hex_encode(), (p[1] as PackedByteArray).hex_encode(),
			(k[0] as PackedByteArray).hex_encode(), (k[1] as PackedByteArray).hex_encode()])
	return rows


## _frame_to on a real connection: a TCP pair on 127.0.0.1 (a port the system picks), each message's bytes as the
## other end reads them.
func _frames() -> Array:
	var server := TCPServer.new()
	if server.listen(0, "127.0.0.1") != OK:
		_fail("no TCP port on 127.0.0.1")
		return []
	var client := StreamPeerTCP.new()
	client.connect_to_host("127.0.0.1", server.get_local_port())
	var peer: StreamPeerTCP = null
	for i in 400:
		client.poll()
		if peer == null and server.is_connection_available():
			peer = server.take_connection()
		if peer != null and client.get_status() == StreamPeerTCP.STATUS_CONNECTED:
			break
		OS.delay_msec(5)
	if peer == null or client.get_status() != StreamPeerTCP.STATUS_CONNECTED:
		_fail("the loopback connection did not open")
		return []
	var rows := []
	for d: Dictionary in [{"t": "ok"}, {"t": "no", "why": "code"}, {"t": "no", "why": "busy"}, {"t": "no", "why": "bad"},
			{"t": "no", "why": "ünïcode ✓ 🐺 \"q\" \\ \n"}, {"t": "no", "why": "x".repeat(300)}, {},
			{"t": "no", "n": 1.5, "w": 2.0, "list": [true, null, "3", 0.25], "nested": {"b": false, "a": {}}}]:
		host._frame_to(client, d)
		var want := 2 + JSON.stringify(d).to_utf8_buffer().size()
		var got := PackedByteArray()
		for i in 400:
			peer.poll()
			var n := peer.get_available_bytes()
			if n > 0:
				got.append_array(peer.get_data(n)[1])
			if got.size() >= want:
				break
			OS.delay_msec(5)
		if got.size() != want:
			_fail("frame %s: %d bytes came, %d expected" % [JSON.stringify(d).left(40), got.size(), want])
		rows.append([JSON.stringify(d), got.hex_encode()])
	client.disconnect_from_host()
	peer.disconnect_from_host()
	server.stop()
	return rows


func _host_as(who: String, bundle: String, port: int, nonce: String) -> void:
	game.profile.name = who
	game.profile.bundle = bundle
	host.role = "host"
	host._server_port = port
	host.code = CODE
	host._nonce = nonce
	host._tries = 0


func _beacons() -> Array:
	var rows := []
	for p: Array in [["plain", "WIFI WOLF", "default", 47791, NONCE], ["unicode", "ÉLAN ✓ WOLF", "neon", 47792, NONCE2],
			["empty_name", "", "wolf", 65535, NONCE]]:
		_host_as(p[1], p[2], p[3], p[4])
		rows.append([p[0], p[1], p[2], p[3], p[4], JSON.stringify(host.beacon()).to_utf8_buffer().hex_encode()])
	return rows


## The JOIN's question for a search's random number (seek makes a new one for each JOIN).
func _seek_msgs() -> Array:
	var rows := []
	for n: String in [N, "ffffffffffffffff", ""]:
		guest._seek_n = n
		rows.append([n, JSON.stringify(guest.seek_msg()).to_utf8_buffer().hex_encode()])
	guest._seek_n = ""
	return rows


func _version_texts() -> Array:
	var rows := []
	for v: Variant in ["1.14.1", "2.0.0-rc+7", "1".repeat(16), "1".repeat(17), "", "1.14 ", "<script>", "1,14", "1.14.1\n",
			"١.14", "v1.15.0", "ABCxyz-.+", 114.0, 1.5, null, true, ["1.14.1"], {"v": "1.14.1"}]:
		rows.append([JSON.stringify(v), lan_gd.version_text(v)])
	return rows


func _caps_lists() -> Array:
	var most := range(lan_gd.CAPS_MAX).map(func(i: int) -> String: return "c%d" % i)
	var rows := []
	for v: Variant in [[], ["rules"], ["rules", "again", "lan_id2"], ["again", "again"], most, most + ["one_more"], ["x".repeat(16)],
			["x".repeat(17)], ["Rules"], [""], ["a b"], ["a-b"], ["١"], [1.0], [null], [["rules"]], ["rules", 7.0], "rules", null, 5.0,
			true, {"0": "rules"}]:
		rows.append([JSON.stringify(v), lan_gd.caps_ok(v), lan_gd.caps_of(v)])
	return rows


func _shared() -> Array:
	var rows := []
	for p: Array in [[["again", "rules", "known"], ["rules", "again", "lanid"]], [[], ["rules"]], [["rules"], []],
			[["rules"], ["rules", "rules"]], [["rules", "rules"], ["rules"]], [["again"], ["rules"]], [[], []]]:
		rows.append([p[0], p[1], lan_gd.shared_caps(p[0], p[1])])
	return rows


## What the page says of other versions of the game (lobby_lan.gd's own functions, asked of a host and a JOIN that heard
## one).
func _texts() -> Dictionary:
	var t := {"update_text": []}
	for p: Array in [[2, "", 4], [4, "1.14.1", 100], [100, "1.15.0", 4], [99, "2.0.0", 4], [101, "1.16.0", 100], [100, "", 101], [4, "1.14.1", 4]]:
		t.update_text.append(p + [lobby_lan_gd.update_text({"proto": p[0], "v": p[1]}, p[2])])
	_host_as("WIFI WOLF", "default", 47791, NONCE)
	host.other_seek_ms = Time.get_ticks_msec()
	t["host_other_seek"] = lobby_lan_gd.line_for(host, "")
	host.other_seek_ms = 0
	t["host_waiting"] = lobby_lan_gd.line_for(host, "")
	guest.role = "join"
	guest.hosts = {"a": {"name": "A", "update": true}, "b": {"name": "B", "update": true}}
	t["join_all_update"] = lobby_lan_gd.line_for(guest, "")
	guest.hosts["c"] = {"name": "C"}
	t["join_one_playable"] = lobby_lan_gd.line_for(guest, "")
	guest.hosts = {}
	guest.role = ""
	host.role = ""
	return t


func _changed(d: Dictionary, k: String, v: Variant) -> PackedByteArray:
	var c := d.duplicate(true)
	c[k] = v
	return JSON.stringify(c).to_utf8_buffer()


func _without(d: Dictionary, k: String) -> PackedByteArray:
	var c := d.duplicate(true)
	c.erase(k)
	return JSON.stringify(c).to_utf8_buffer()


## A beacon (or any message) padded with a "pad" text to exactly `size` bytes.
func _sized(d: Dictionary, size: int) -> PackedByteArray:
	var c := d.duplicate(true)
	c["pad"] = ""
	var n := JSON.stringify(c).to_utf8_buffer().size()
	c["pad"] = "X".repeat(size - n)
	var b := JSON.stringify(c).to_utf8_buffer()
	if b.size() != size:
		_fail("a padded message is %d bytes, not %d" % [b.size(), size])
	return b


## A key text of `n` X's and the id that is its hash.
func _with_key(d: Dictionary, n: int) -> PackedByteArray:
	var c := d.duplicate(true)
	c.pk = "X".repeat(n)
	c.id = String(c.pk).sha256_text().left(32)
	return JSON.stringify(c).to_utf8_buffer()


func _read_beacons() -> Array:
	_host_as("WIFI WOLF", "default", 47791, NONCE)
	var base: Dictionary = host.beacon()
	var text := JSON.stringify(base)
	var cases := [
		["ok", text.to_utf8_buffer()],
		["another_id", _changed(base, "id", "0123456789abcdef0123456789abcdef")],
		["another_protocol", _changed(base, "lw", lan_gd.PROTOCOL + 1)],
		["protocol_2", _changed(base, "lw", 2)],
		["protocol_2_as_1_13_sends_it", JSON.stringify({"lw": 2, "t": "host", "id": base.id, "name": "OLD WOLF", "bundle": "default",
			"pk": base.pk, "port": 47791, "nonce": NONCE}).to_utf8_buffer()],
		["protocol_100", _changed(base, "lw", 100)],
		["protocol_101_with_its_own_fields", JSON.stringify(_merged(base, {"lw": 101, "v": "1.16.0", "port": "none", "nonce": 7, "bundle": null,
			"caps": "all", "lws": [101, 102]})).to_utf8_buffer()],
		["protocol_9999", _changed(base, "lw", 9999)],
		["protocol_10000", _changed(base, "lw", 10000)],
		["protocol_0", _changed(base, "lw", 0)],
		["protocol_negative", _changed(base, "lw", -4)],
		["another_protocol_another_id", JSON.stringify(_merged(base, {"lw": 99, "id": "0123456789abcdef0123456789abcdef"})).to_utf8_buffer()],
		["another_protocol_no_name", _without(_merged(base, {"lw": 99}), "name")],
		["another_protocol_no_key", _without(_merged(base, {"lw": 99}), "pk")],
		["another_protocol_no_id", _without(_merged(base, {"lw": 99}), "id")],
		["another_protocol_a_seek", JSON.stringify(_merged(base, {"lw": 99, "t": "seek"})).to_utf8_buffer()],
		["another_protocol_odd_name", JSON.stringify(_merged(base, {"lw": 99, "name": "<b>W|O\nLF</b>"})).to_utf8_buffer()],
		["another_protocol_empty_name", JSON.stringify(_merged(base, {"lw": 99, "name": ""})).to_utf8_buffer()],
		["another_protocol_odd_version", JSON.stringify(_merged(base, {"lw": 99, "v": "<script>"})).to_utf8_buffer()],
		["another_protocol_no_version", _without(_merged(base, {"lw": 99}), "v")],
		["another_protocol_key_1200", _with_key(_merged(base, {"lw": 99}), 1200)],
		["another_protocol_key_1201", _with_key(_merged(base, {"lw": 99}), 1201)],
		["another_protocol_short_key", _with_key(_merged(base, {"lw": 99}), 44)],
		["another_protocol_size_1400", _sized(_merged(base, {"lw": 99}), lan_gd.MAX_DATAGRAM)],
		["another_protocol_size_1401", _sized(_merged(base, {"lw": 99}), lan_gd.MAX_DATAGRAM + 1)],
		["version_odd", _changed(base, "v", "<script>")],
		["version_number", _changed(base, "v", 114)],
		["version_missing", _without(base, "v")],
		["version_17", _changed(base, "v", "1".repeat(17))],
		["caps_known", _changed(base, "caps", ["rules", "again"])],
		["caps_text", _changed(base, "caps", "rules")],
		["caps_17", _changed(base, "caps", range(17).map(func(i: int) -> String: return "c%d" % i))],
		["caps_missing", _without(base, "caps")],
		["key_other_line_ends", _other_line_ends(base)],
		["port_80", _changed(base, "port", 80)],
		["port_text", _changed(base, "port", "47791")],
		["short_nonce", _changed(base, "nonce", "abc")],
		["key_too_long", _changed(base, "pk", "X".repeat(1300))],
		["seek_not_beacon", _changed(base, "t", "seek")],
		["odd_name_outfit", JSON.stringify(_merged(base, {"name": "<b>W|O\nLF</b>", "bundle": "no such outfit"})).to_utf8_buffer()],
		["oversized", JSON.stringify(_merged(base, {"pad": "X".repeat(lan_gd.MAX_DATAGRAM)})).to_utf8_buffer()],
		["junk_bytes", PackedByteArray([1, 2, 3])],
		["array", "[1, 2]".to_utf8_buffer()],
		["brace_only", PackedByteArray([0x7B])],
		["empty", PackedByteArray()],
		["lw_float", _changed(base, "lw", lan_gd.PROTOCOL + 0.9)],
		["lw_text", _changed(base, "lw", str(lan_gd.PROTOCOL))],
		["lw_infinite", text.replace("\"lw\":%d" % lan_gd.PROTOCOL, "\"lw\":1e99999").to_utf8_buffer()],
		["lw_missing", _without(base, "lw")],
		["port_1024", _changed(base, "port", 1024)],
		["port_1023", _changed(base, "port", 1023)],
		["port_65535", _changed(base, "port", 65535)],
		["port_65536", _changed(base, "port", 65536)],
		["port_float", _changed(base, "port", 47791.7)],
		["port_negative", _changed(base, "port", -47791)],
		["port_missing", _without(base, "port")],
		["name_empty", _changed(base, "name", "")],
		["name_long", _changed(base, "name", "ABCDEFGHIJ".repeat(10))],
		["name_accents", _changed(base, "name", "  josé müller ß  ")],
		["name_only_symbols", _changed(base, "name", "✓🐺<>|")],
		["name_number", _changed(base, "name", 42)],
		["name_missing", _without(base, "name")],
		["bundle_neon", _changed(base, "bundle", "neon")],
		["bundle_blaze", _changed(base, "bundle", "blaze")],
		["bundle_long", _changed(base, "bundle", "default" + "x".repeat(40))],
		["bundle_capitals", _changed(base, "bundle", "NEON")],
		["bundle_null", _changed(base, "bundle", null)],
		["id_capitals", _changed(base, "id", String(base.id).to_upper())],
		["key_1200", _with_key(base, 1200)],
		["key_1201", _with_key(base, 1201)],
		["nonce_unicode", _changed(base, "nonce", "é".repeat(32))],
		["nonce_33", _changed(base, "nonce", "a".repeat(33))],
		["nonce_number", _changed(base, "nonce", 12345678901234567890.0)],
		["t_missing", _without(base, "t")],
		["leading_space", (" " + text).to_utf8_buffer()],
		["bom", PackedByteArray([0xEF, 0xBB, 0xBF]) + text.to_utf8_buffer()],
		["trailing_garbage", (text + "x").to_utf8_buffer()],
		["trailing_space", (text + " \n").to_utf8_buffer()],
		["extra_fields", JSON.stringify(_merged(base, {"extra": [1, {"x": 2}], "zz": null})).to_utf8_buffer()],
		["size_1400", _sized(base, lan_gd.MAX_DATAGRAM)],
		["size_1401", _sized(base, lan_gd.MAX_DATAGRAM + 1)],
		["bad_utf8_name", _bad_utf8(base)],
		["nul_inside", _nul_inside(text)],
	]
	var rows := []
	for c: Array in cases:
		var r: Dictionary = lan_gd.read_beacon(c[1])
		rows.append([c[0], (c[1] as PackedByteArray).hex_encode(), JSON.stringify(r)])
	if (rows[0][2] as String) == "{}":
		_fail("the host's own beacon does not read")
	if not String(rows[2][2]).contains("\"update\":true"):
		_fail("another version's beacon is not listed as UPDATE NEEDED: %s" % rows[2][2])
	return rows


## The beacon with its key in another text of the same key (other line ends) and that text's id.
func _other_line_ends(base: Dictionary) -> PackedByteArray:
	var c := base.duplicate(true)
	c.pk = String(base.pk).replace("\n", "\r\n")
	c.id = String(c.pk).sha256_text().left(32)
	return JSON.stringify(c).to_utf8_buffer()


func _merged(d: Dictionary, more: Dictionary) -> Dictionary:
	var c := d.duplicate(true)
	c.merge(more, true)
	return c


## The beacon with a name whose bytes are not UTF-8 (W, 0xFF, a lead byte cut short, then OLF).
func _bad_utf8(base: Dictionary) -> PackedByteArray:
	var text := JSON.stringify(_merged(base, {"name": "QQQQOLF"}))
	var at := text.substr(0, text.find("QQQQ")).to_utf8_buffer().size()
	var b := text.to_utf8_buffer()
	b[at] = 0x57
	b[at + 1] = 0xFF
	b[at + 2] = 0xC3
	b[at + 3] = 0x20
	return b


## The beacon's text with a 0 byte in the middle of it (get_string_from_utf8 ends the text there).
func _nul_inside(text: String) -> PackedByteArray:
	var b := text.to_utf8_buffer()
	b[b.size() / 2] = 0
	return b


func _seeks() -> Array:
	_host_as("WIFI WOLF", "default", 47791, NONCE)
	host._seek_n = OWN_N
	var p: int = lan_gd.PROTOCOL
	var seek := {"lw": p, "t": "seek", "n": N, "v": lan_gd.app_version()}
	var cases := [
		["seek", JSON.stringify(seek).to_utf8_buffer()],
		["own", _changed(seek, "n", OWN_N)],
		["protocol_1", _changed(seek, "lw", 1)],
		["protocol_100", _changed(seek, "lw", 100)],
		["protocol_2_as_1_13_sends_it", JSON.stringify({"lw": 2, "t": "seek", "id": "someone"}).to_utf8_buffer()],
		["another_protocol_own_number", JSON.stringify(_merged(seek, {"lw": 100, "n": OWN_N})).to_utf8_buffer()],
		["another_protocol_a_beacon", JSON.stringify(_merged(host.beacon(), {"lw": 100})).to_utf8_buffer()],
		["another_protocol_size_256", _sized(_merged(seek, {"lw": 100}), 256)],
		["another_protocol_size_257", _sized(_merged(seek, {"lw": 100}), 257)],
		["protocol_0", _changed(seek, "lw", 0)],
		["protocol_10000", _changed(seek, "lw", 10000)],
		["brace_only", PackedByteArray([0x7B])],
		["empty", PackedByteArray()],
		["n_missing", _without(seek, "n")],
		["old_shape", JSON.stringify({"lw": p, "t": "seek", "id": "someone"}).to_utf8_buffer()],
		["version_missing", _without(seek, "v")],
		["version_odd", _changed(seek, "v", 7)],
		["t_missing", _without(seek, "t")],
		["t_host", _changed(seek, "t", "host")],
		["lw_text", _changed(seek, "lw", str(p))],
		["lw_float", _changed(seek, "lw", p + 0.5)],
		["lw_missing", _without(seek, "lw")],
		["size_256", _sized(seek, 256)],
		["size_257", _sized(seek, 257)],
		["array", "[3]".to_utf8_buffer()],
		["host_beacon", JSON.stringify(host.beacon()).to_utf8_buffer()],
	]
	var rows := []
	for c: Array in cases:
		rows.append([c[0], (c[1] as PackedByteArray).hex_encode(), host.is_seek(c[1]), host.other_seek(c[1])])
	host._seek_n = ""
	if rows[0][2] != true or rows[3][3] != 100:
		_fail("a seek of main's shape is not answered, or another version's not noticed")
	return rows


## The host's state for a case: {role, code, nonce, room, in_session, blocked, tries} over the defaults.
func _host_state(more: Dictionary) -> Dictionary:
	var s := {"role": "host", "code": CODE, "nonce": NONCE, "room": "", "in_session": false, "blocked": [], "tries": 0}
	s.merge(more, true)
	host.role = s.role
	host.code = s.code
	host._nonce = s.nonce
	host._room = s.room
	host.in_session = s.in_session
	host._tries = s.tries
	host._next_check_ms = 0
	host.lock_until = 0
	host.asking = {}
	for id: String in s.blocked:
		game.block(id, "GUEST")
	return s


func _host_reset(s: Dictionary) -> void:
	for id: String in s.blocked:
		game.unblock(id)
	host._room = ""
	host.in_session = false


## A pairing message from the guest as the guest's profile says (name, outfit), for the code typed.
func _pair_from(g, listed: Dictionary, pin: String, who := "GUEST", bundle := "default") -> Dictionary:
	game.profile.name = who
	game.profile.bundle = bundle
	var made: Array = g.pair_message(listed, pin)
	if made.is_empty():
		_fail("pair_message made nothing")
		return {}
	return made[0]


## A pairing message with a valid tag and signature (the right code) around a box of its own, or with the optional
## features of another build (`caps`: this one lists none).
func _pair_with_box(listed: Dictionary, box: String, caps: Array = []) -> Dictionary:
	var pkey: PackedByteArray = lan_gd.pairing_key(CODE, String(listed.nonce), String(listed.id))
	var text: String = lan_gd.pair_text(guest.my_id, String(listed.id), box, String(listed.nonce), "GUEST", "default", caps)
	var c := Crypto.new()
	return {"lw": lan_gd.PROTOCOL, "t": "pair", "id": guest.my_id, "name": "GUEST", "bundle": "default", "pk": guest._pk_pem,
		"box": box, "nonce": String(listed.nonce), "caps": caps,
		"tag": c.hmac_digest(HashingContext.HASH_SHA256, pkey, text.to_utf8_buffer()).hex_encode(),
		"sig": guest._sign(text)}


func _check_pairs(third) -> Array:
	_host_as("WIFI WOLF", "default", 47791, NONCE)
	var listed: Dictionary = lan_gd.read_beacon(JSON.stringify(host.beacon()).to_utf8_buffer())
	game.profile.name = "GUEST"
	game.profile.bundle = "default"
	var made: Array = guest.pair_message(listed, CODE)
	var right: Dictionary = made[0]
	var c := Crypto.new()
	var short_secret := Marshalls.raw_to_base64(c.encrypt(host._key, c.generate_random_bytes(16)))
	var cases := [
		["right_code", {}, right],
		["wrong_code", {}, _pair_from(guest, listed, "4822")],
		["changed_name", {}, _merged(right, {"name": "BOSS"})],
		["changed_bundle", {}, _merged(right, {"bundle": "neon"})],
		["changed_box", {}, _merged(right, {"box": String(_pair_from(guest, listed, CODE).box)})],
		["changed_nonce", {}, _merged(right, {"nonce": "0".repeat(32)})],
		["another_id", {}, _merged(right, {"id": "0123456789abcdef0123456789abcdef"})],
		["resigned", {}, _merged(right, {"sig": guest._sign("something else")})],
		["junk_tag", {}, _merged(right, {"tag": "zz"})],
		["junk_message", {}, {"t": "pair"}],
		["blocked", {"blocked": [guest.my_id]}, right],
		["not_host", {"role": "join"}, right],
		["no_role", {"role": ""}, right],
		["paired", {"room": "lan"}, right],
		["in_session", {"in_session": true}, right],
		["protocol_2", {}, _merged(right, {"lw": 2})],
		["protocol_100", {}, _merged(right, {"lw": 100})],
		["protocol_float", {}, _merged(right, {"lw": lan_gd.PROTOCOL + 0.2})],
		["protocol_text", {}, _merged(right, {"lw": str(lan_gd.PROTOCOL)})],
		["caps_missing", {}, _drop(right, "caps")],
		["caps_text", {}, _merged(right, {"caps": "rules"})],
		["caps_17", {}, _merged(right, {"caps": range(17).map(func(i: int) -> String: return "c%d" % i)})],
		["caps_changed", {}, _merged(right, {"caps": ["rules"]})],
		["caps_of_a_later_build", {}, _pair_with_box(listed, String(right.box), ["rules", "again"])],
		["fields_of_a_later_build", {}, _merged(right, {"v": "1.16.0", "lws": [4, 5], "mode": {"map": "yard"}})],
		["not_pair", {}, _merged(right, {"t": "hello"})],
		["t_missing", {}, _drop(right, "t")],
		["field_too_long", {}, _merged(right, {"name": "N".repeat(1201)})],
		["field_number", {}, _merged(right, {"bundle": 5})],
		["tag_not_hex", {}, _merged(right, {"tag": "zz".repeat(32)})],
		["tag_capitals", {}, _merged(right, {"tag": String(right.tag).to_upper()})],
		["tag_short", {}, _merged(right, {"tag": String(right.tag).left(62)})],
		["sig_too_long", {}, _merged(right, {"sig": "A".repeat(701)})],
		["sig_empty", {}, _merged(right, {"sig": ""})],
		["own_id", {}, _pair_from(host, listed, CODE)],
		["third_phone", {}, _pair_from(third, listed, CODE)],
		["short_secret", {}, _pair_with_box(listed, short_secret)],
		["box_not_base64", {}, _pair_with_box(listed, "!!!")],
		["old_nonce", {"nonce": NONCE2}, right],
		["other_code", {"code": "4822"}, right],
		["fifth_wrong", {"tries": 4}, _pair_from(guest, listed, "4822")],
		["fourth_wrong", {"tries": 3}, _pair_from(guest, listed, "4822")],
		["name_cleaned", {}, _pair_from(guest, listed, CODE, "  josé <b>wolf</b> ✓", "desert")],
		["name_empty", {}, _pair_from(guest, listed, CODE, "", "royal")],
		["name_symbols", {}, _pair_from(guest, listed, CODE, "✓✓", "shadow")],
		["outfit_unknown", {}, _pair_from(guest, listed, CODE, "GUEST", "no such outfit")],
		["outfit_blaze", {}, _pair_from(guest, listed, CODE, "GUEST", "blaze")],
		["outfit_long", {}, _pair_from(guest, listed, CODE, "GUEST", "neon" + "x".repeat(40))],
	]
	var rows := []
	for cs: Array in cases:
		var msg_text := JSON.stringify(cs[2])
		var s := _host_state(cs[1])
		var changes := [0]
		var count := func() -> void: changes[0] += 1
		host.code_changed.connect(count)
		var d: Dictionary = lan_gd.read_json(msg_text.to_utf8_buffer())        # (as _poll_server reads the frame)
		var r: Dictionary = host.check_pair(d) if not d.is_empty() else {"ok": false, "why": "bad"}
		host.code_changed.disconnect(count)
		var answer := r.duplicate(true)
		if answer.has("keys"):
			answer.keys = [(r.keys[0] as PackedByteArray).hex_encode(), (r.keys[1] as PackedByteArray).hex_encode()]
		rows.append({"name": cs[0], "host": s, "message": msg_text, "answer": answer, "tries": host._tries,
			"code_changed": changes[0] > 0})
		_host_reset(s)
	if rows[0].answer.get("ok") != true or rows[0].answer.keys != [(made[1][0] as PackedByteArray).hex_encode(),
			(made[1][1] as PackedByteArray).hex_encode()]:
		_fail("the right code does not give the host the guest's room keys")
	return rows


func _drop(d: Dictionary, k: String) -> Dictionary:
	var c := d.duplicate(true)
	c.erase(k)
	return c
