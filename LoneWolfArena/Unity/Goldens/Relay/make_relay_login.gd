extends SceneTree
## THE CONNECTION GOLDEN of the Unity port (LoneWolfArena/Unity/Goldens/Relay/relay_login.txt; read by the relay
## lane's CloudConnectionTests): what scripts/cloud.gd at the Godot pin the port reads (PIN) gives for the relay's
## login (relay_text, relay_password with the golden TEST KEYS of Goldens/Crypto: PKCS#1 v1.5 signatures are
## deterministic, so the C# password must be these bytes) and for the connection's rules that do not depend on
## chance or on the clock: login_ready, retry_delay (each wait's exact double), refusal, closed_as_refused,
## offline_line, friend_code, echo_overdue, match_seed, grace_ms / self_grace_ms and relay_url with and without
## LW_MQTT_URL. Each one is cloud.gd's own function, called on the script or on a new Cloud (never added to the
## tree: _ready and _process never run, nothing goes online).
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Relay/make_relay_login.gd -- <out folder> [--check]
## <out folder> is LoneWolfArena/Unity/Goldens/Relay (an argument, so no machine path is written anywhere; the
## keys are read from ../Crypto beside it). --check writes nothing: it makes the file again and fails when it
## differs. Exit code: 0 ok; 1 a key does not load, or (--check) a difference; 2 usage.
## WHEN THE PIN MOVES past a change to cloud.gd's connection or login: set PIN, run it, review the diff, and make
## Cloud.Connection.cs / Cloud.Mqtt.cs follow.
## (The game's classes are loaded at run time: this script is compiled before the autoloads exist, so it
## cannot name Cloud.)
##
## relay_login.txt: a header ("#" lines), then tab-separated lines of a kind and name=value fields:
##   meta               pin=<the pin>  relay_url_const=<RELAY_URL>
##   relay_text         ts=<int>  text_hex=<relay_text(ts) as UTF-8 hex>
##   relay_password     key=<golden key n>  ts=<int>  password=<relay_password(ts, key)>
##   login_ready        hello_ok=<bool>  waited_ms=<int>  test_relay=<bool>  ready=<bool>
##   retry_delay        n=<int>  in_match=<bool>  r=<float>  wait_le=<the double's 8 bytes, little-endian hex>
##   refusal            full=<bool>  closed=<bool>  hello_ok=<bool>  blocked=<bool>  refusal=<text>
##   closed_as_refused  connected=<bool>  sent_connect=<bool>  code=<int>  refused=<bool>
##   offline_line       status=<text>  relay_refused=<text>  line=<offline_line()>
##   friend_code        id_hex=<the id as UTF-8 hex>  code_hex=<friend_code(id) as UTF-8 hex>
##   echo_overdue       now=<int>  echo_ts=<int>  echo_ms=<int>  pingreq_ms=<int>  overdue=<bool>
##   match_seed         mac_hex=<_mac>  room=<_room>  what=<text>  seed=<int>
##   grace              override=<_grace_override>  grace_ms=<int>  self_grace_ms=<int>
##   relay_url          env=<LW_MQTT_URL, "" unset>  url=<relay_url()>

const PIN := "19eeff1"
const OUT := "relay_login.txt"
const TEST_KEY := "TEST KEY FOR GOLDENS ONLY\n"
const MQTT_ENV := "LW_MQTT_URL"

var _out := ""
var _check := false


func _initialize() -> void:
	var usage := false
	for a in OS.get_cmdline_user_args():
		if a == "--check":
			_check = true
		elif a.begins_with("--") or _out != "":
			usage = true
		else:
			_out = a
	if usage or _out == "" or not DirAccess.dir_exists_absolute(_out) \
			or not DirAccess.dir_exists_absolute(_out.path_join("..").path_join("Crypto")):
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s make_relay_login.gd -- <Goldens/Relay folder> [--check]")
		quit(2)
		return
	quit(_run())


func _run() -> int:
	var cloud_gd: GDScript = load("res://scripts/cloud.gd")
	var lines := PackedStringArray([
		"# THE CONNECTION GOLDEN of the Unity port: what scripts/cloud.gd at the Godot pin %s (Godot %s) gives for the" \
			% [PIN, Engine.get_version_info().string],
		"# relay's login (with the golden TEST KEYS of Goldens/Crypto) and the connection's rules, made by",
		"# make_relay_login.gd (fields: its header).",
		_line(["meta", "pin=" + PIN, "relay_url_const=" + String(cloud_gd.RELAY_URL)]),
	])
	var stamps := [1796400000123, 1764950400000, 1, 0, -5, 9007199254740993]
	for ts: int in stamps:
		lines.append(_line(["relay_text", "ts=%d" % ts, "text_hex=" + String(cloud_gd.relay_text(ts)).to_utf8_buffer().hex_encode()]))
	for n in [1, 2, 3]:
		var key := _key(n)
		if key == null:
			return 1
		for ts: int in [1796400000123, 1764950400000]:
			lines.append(_line(["relay_password", "key=%d" % n, "ts=%d" % ts, "password=" + String(cloud_gd.relay_password(ts, key))]))
	for hello_ok in [false, true]:
		for waited: int in [-1, 0, 1, cloud_gd.HELLO_WAIT_MS - 1, cloud_gd.HELLO_WAIT_MS, cloud_gd.HELLO_WAIT_MS + 1, 100000]:
			for test_relay in [false, true]:
				lines.append(_line(["login_ready", "hello_ok=" + _b(hello_ok), "waited_ms=%d" % waited, "test_relay=" + _b(test_relay),
					"ready=" + _b(cloud_gd.login_ready(hello_ok, waited, test_relay))]))
	for n: int in [-1, 0, 1, 2, 3, 4, 5, 6, 7, 16, 17, 18, 40, 1000]:
		for in_match in [false, true]:
			for r: float in [0.0, 0.25, 0.3, 0.5, 0.75, 1.0, -1.0, 2.0]:
				var wait: float = cloud_gd.retry_delay(n, in_match, r)
				lines.append(_line(["retry_delay", "n=%d" % n, "in_match=" + _b(in_match), "r=" + str(r),
					"wait_le=" + PackedFloat64Array([wait]).to_byte_array().hex_encode()]))
	for full in [false, true]:
		for closed in [false, true]:
			for hello_ok in [false, true]:
				for blocked in [false, true]:
					lines.append(_line(["refusal", "full=" + _b(full), "closed=" + _b(closed), "hello_ok=" + _b(hello_ok),
						"blocked=" + _b(blocked), "refusal=" + String(cloud_gd.refusal(full, closed, hello_ok, blocked))]))
	for connected in [false, true]:
		for sent in [false, true]:
			for code: int in [1000, 1001, 1006, 1011, 4000, -1, 0]:
				lines.append(_line(["closed_as_refused", "connected=" + _b(connected), "sent_connect=" + _b(sent), "code=%d" % code,
					"refused=" + _b(cloud_gd.closed_as_refused(connected, sent, code))]))
	var c: Node = cloud_gd.new()       # (a Node not in the tree: _ready and _process never run)
	for status: String in ["", "preparing", "connecting", "online", "offline"]:
		for refused: String in ["", "full", "closed", "blocked", "hello", "refused", "other"]:
			c.status = status
			c.relay_refused = refused
			lines.append(_line(["offline_line", "status=" + status, "relay_refused=" + refused, "line=" + String(c.offline_line())]))
	for id: String in ["0123456789abcdef0123456789abcdef", "c0ffeeba", "abc", "", "ÿabcdefghij", "straße12", "ıiİI0123"]:
		lines.append(_line(["friend_code", "id_hex=" + id.to_utf8_buffer().hex_encode(),
			"code_hex=" + String(cloud_gd.friend_code(id)).to_utf8_buffer().hex_encode()]))
	var wait_ms: int = cloud_gd.ECHO_WAIT_MS
	for e: Array in [[50000, 0, 0, 0], [50000, 7, 40000, 0], [50000, 7, 40001, 0], [50000, 7, 39999, 0], [50000, 0, 0, 40000],
			[50000, 0, 0, 40001], [50000, 0, 0, 39999], [50000, 7, 49000, 30000], [50000, 7, 30000, 49000], [50000, 0, 30000, 0],
			[-5, 7, -5 - wait_ms, 0], [50000, -3, 40000, 0], [50000, 0, 0, -1]]:
		lines.append(_line(["echo_overdue", "now=%d" % e[0], "echo_ts=%d" % e[1], "echo_ms=%d" % e[2], "pingreq_ms=%d" % e[3],
			"overdue=" + _b(cloud_gd.echo_overdue(e[0], e[1], e[2], e[3]))]))
	var macs := [PackedByteArray(), PackedByteArray([1, 2, 3]), "a 32-byte room key for the test!".to_utf8_buffer()]
	for mac: PackedByteArray in macs:
		for room: String in ["", "r0123456789abcdef"]:
			for what: String in ["", "zone1", "zone/2", "été"]:
				c._mac = mac
				c._room = room
				lines.append(_line(["match_seed", "mac_hex=" + mac.hex_encode(), "room=" + room, "what=" + what,
					"seed=%d" % c.match_seed(what)]))
	for g: int in [0, -5, 1, 4999, 5000, 100000]:
		c._grace_override = g
		lines.append(_line(["grace", "override=%d" % g, "grace_ms=%d" % c.grace_ms(), "self_grace_ms=%d" % c.self_grace_ms()]))
	c.free()
	var saved_env := OS.get_environment(MQTT_ENV)
	for env: String in ["", "ws://127.0.0.1:47821/mqtt"]:
		if env == "":
			OS.unset_environment(MQTT_ENV)
		else:
			OS.set_environment(MQTT_ENV, env)
		lines.append(_line(["relay_url", "env=" + env, "url=" + String(cloud_gd.relay_url())]))
	if saved_env != "":
		OS.set_environment(MQTT_ENV, saved_env)
	else:
		OS.unset_environment(MQTT_ENV)
	var body := "\n".join(lines) + "\n"
	var out_path := _out.path_join(OUT)
	if _check:
		if FileAccess.get_file_as_string(out_path) != body:
			printerr("make_relay_login: %s differs from what Godot gives now (run it without --check and review the diff)" % OUT)
			return 1
		print("make_relay_login: %s is what Godot gives (%d lines)" % [OUT, lines.size()])
		return 0
	var f := FileAccess.open(out_path, FileAccess.WRITE)
	if f == null:
		printerr("make_relay_login: cannot write " + out_path)
		return 1
	f.store_string(body)
	f.close()
	print("make_relay_login: wrote %s (%d lines)" % [OUT, lines.size()])
	return 0


## Golden key n of Goldens/Crypto (key<n>_private.txt after its TEST KEY line), or null.
func _key(n: int) -> CryptoKey:
	var path := _out.path_join("..").path_join("Crypto").path_join("key%d_private.txt" % n)
	var text := FileAccess.get_file_as_string(path)
	if not text.begins_with(TEST_KEY):
		printerr("make_relay_login: %s is missing or does not start with the TEST KEY line" % path.get_file())
		return null
	var key := CryptoKey.new()
	if key.load_from_string(text.substr(TEST_KEY.length())) != OK:
		printerr("make_relay_login: golden key %d does not load" % n)
		return null
	return key


static func _b(v: bool) -> String:
	return "true" if v else "false"


static func _line(fields: Array) -> String:
	return "\t".join(PackedStringArray(fields))
