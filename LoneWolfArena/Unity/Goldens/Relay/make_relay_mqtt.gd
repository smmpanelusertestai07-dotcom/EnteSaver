extends SceneTree
## THE MQTT GOLDEN of the Unity port (LoneWolfArena/Unity/Goldens/Relay/relay_mqtt.txt; read by the relay lane's
## CloudMqttGoldenTests): what scripts/cloud.gd's section "MQTT 3.1.1 (QoS 0)" and scripts/net_ping.gd at the Godot
## pin the port reads (PIN) give for fixed inputs: the bytes of every packet the phone makes (_str, _packet's
## lengths, connect_packet, _publish, _publish_json, _subscribe, _unsubscribe, _next_pid), the pace's exact doubles
## (pace_refill), scripted runs of _flush (the messages it puts on the wire, the pace, the PINGREQ that rides with
## the traffic, the answer to it: _on_pingresp) and of the parser (_parse: streams of WebSocket messages, whole, cut,
## oversized, malformed: what reaches _on_publish and what stays in _rx), the topic rule (ok_topic, with the checks'
## relay rule beside it: tests/mqtt_mock.gd ok_topic), is_id_text, is_room_code, waiting_filters, and NetPing's
## color, bars, label, smooth and match_ms. Each one is the game's own function, on the script or on a Cloud made
## and never added to the tree (_ready and _process never run, nothing goes online); the runs of _flush and _parse
## use a Cloud whose _wire_open, _send_packet, _wire and _on_publish are the test's (as tests/relay_unit.gd's WireSpy:
## the wire is a list, a packet goes straight into _out_q, a PUBLISH that came is kept), made from SPY at run time.
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Relay/make_relay_mqtt.gd -- <out folder> [--check]
## <out folder> is LoneWolfArena/Unity/Goldens/Relay (an argument, so no machine path is written anywhere). --check
## writes nothing: it makes the file again and fails when it differs. Exit code: 0 ok; 1 (--check) a difference or
## a file that cannot be written; 2 usage.
## WHEN THE PIN MOVES past a change to cloud.gd's MQTT section or net_ping.gd: set PIN, run it, review the diff, and
## make Cloud.Mqtt.cs / NetPing.cs follow.
## (The game's classes are loaded at run time: this script is compiled before the autoloads exist, so it cannot name
## Cloud.)
##
## relay_mqtt.txt: a header ("#" lines), then tab-separated lines of a kind and name=value fields (*_hex: bytes, or a
## text's UTF-8, as hex; *_le: a double's 8 bytes, little-endian, as hex; "" an empty field):
##   meta          pin=<the pin>  root=<ROOT>
##   str           text_hex  bytes_hex=<_str(text)>
##   packet        header=<int>  body_len=<int>  head_hex=<_packet's bytes before the body>  size=<int>
##   connect       client  user  password  hex=<connect_packet(...)>
##   publish       topic_hex  payload_hex  retain  connected  packets_hex=<what _publish queued, "," between packets>
##   publish_json  name  packets_hex=<_publish_json(ROOT/lobby, the dictionary JSON_CASES names)>
##   subscribe     topic_hex  pid_before  packets_hex  pid_after    (one Cloud for all of them, in order)
##   unsubscribe   topic_hex  pid_before  packets_hex  pid_after
##   next_pid      start=<_pid>  hex=<_next_pid()>  after=<_pid>
##   pace_refill   tokens_le  elapsed=<int>  result_le
##   ok_topic      topic_hex  topic=<ok_topic(t)>  filter=<ok_topic(t, true)>  mock_topic  mock_filter (the checks' relay)
##   is_id_text    text_hex  ok      is_room_code  text_hex  ok
##   waiting       id  f1  f2  f3
##   flush_run     name  steps=<the script: the steps below, ";" between>, before the run's "step" lines
##   step          name  step=<n>  do=<the step>  msgs=<WebSocket messages it put on the wire>  packets=<each one's,
##                 ",">  sizes=<each one's bytes, ",">  pingreq_last=<each one ends with a PINGREQ: 0/1, ",">
##                 sha=<SHA-256 of those messages one after the other, "" none>  tokens_le  out_ms  wire_n  probe_n
##                 heard_n  pingreq_ms  probe_ms  left=<packets still queued>  bye=<_bye_after_flush>  rtt=<relay_rtt>
##                 One line for each "f", "F", "a" and "g" step of a FLUSH_RUNS script, run on a new spy Cloud:
##                 o0|o1 the wire open, c0|c1 _connected, t<float> _out_tokens, b1 _bye_after_flush (with a
##                 WebSocketPeer never connected, which close() leaves alone), q<kind>x<n> n packets into _out_q
##                 (kind: p<N> a PUBLISH on ROOT/r/x with N zero bytes, s a SUBSCRIBE of ROOT/lobby with packet id 1,
##                 i a PINGREQ, d a DISCONNECT), f<ms> _flush(false, ms), F<ms> _flush(true, ms), a<ms>
##                 _on_pingresp(ms), g<ms> _send_ping(ms).
##   parse         name  step=<n>  chunk=<what came: h<hex> bytes, z<n> zero bytes, "+" between parts>
##                 heard=<the PUBLISHes _on_publish got from that chunk: topic_hex/payload bytes/first 16 hex of the
##                 payload's SHA-256/kept 0|1, "," between>  rx=<_rx.size()>  skip=<_rx_skip>   (PARSE_RUNS, one spy
##                 Cloud a stream, a chunk appended to _rx and _parse() for each)
##   net_ping      ms  color_le=<r, g, b, a as 4 floats, little-endian>  bars  label
##   smooth        prev  sample  out          match_ms  peer  relay  connected  out

const PIN := "19eeff1"
const OUT := "relay_mqtt.txt"
const ID := "0123456789abcdef0123456789abcdef"

## The spy Cloud of the _flush and _parse runs (relay_unit.gd's WireSpy and Spy, as one class).
const SPY := "extends \"res://scripts/cloud.gd\"\n\nvar spy_open := true\nvar spy_wire: Array = []\nvar spy_heard: Array = []\n\n" \
	+ "func _wire_open() -> bool:\n\treturn spy_open\n\n" \
	+ "func _send_packet(p: PackedByteArray) -> void:\n\t_out_q.append(p)\n\n" \
	+ "func _wire(msg: PackedByteArray) -> void:\n\tspy_wire.append(msg)\n\n" \
	+ "func _on_publish(topic: String, payload: PackedByteArray, kept := false) -> void:\n\tspy_heard.append([topic, payload, kept])\n"

## [name, steps] (the step language: the header's "step" kind).
const FLUSH_RUNS := [
	["burst", "c1;qp8x100;f0;f16;f32;f48;f64;f80;f96;f112;f128;f144;f160;f176;f192;f208;f224;f240;f256;f272;f288;f304;f320;f336;f352;f368;f384;f400;f416;f432;f448;f464;f480;f496;f512;f528;f544;f560;f576;f592;f608;f624;f640;f656;f672;f688;f704;f720;f736;f752;f768;f784;f800;f816;f832;f848;f864;f880;f896;f912;f928;f944;f960;f976;f992;f1008"],
	["subscribe", "c1;qp8x2;qsx1;qp8x2;qsx1;qsx1;qp8x1;f0;f300"],
	["flush_max", "qp20000x6;f0"],
	["force", "t-10;qp8x50;f0;F0"],
	["probe", "c1;qp8x1;f5000;qp8x1;f5300;a5100;qp8x1;f5249;qp8x1;f5250;a5260;c0;qp8x1;f9000;c1;qsx1;f9000;g9001;f9001;a9050"],
	["stall", "c1;qp8x40;f100;qp8x3;f116;qp8x3;f132;qp8x3;f148;qp8x3;f1184;a1200;qp8x3;f1200;qp8x3;f1216;qp8x3;f1232;f2232;a2300;qp8x2;f2316"],
	["late_answer", "c1;qp8x2;f0;a999;qp8x2;f1500;a2500;qp8x31;f2500"],
	["bye", "c1;b1;t2;qp8x4;qdx1;f0;f1000"],
	["closed", "o0;qp8x3;f0"],
	["time_back", "t5;qp8x10;f1000;qp8x10;f500"],
]

## [name, chunks] (each chunk: parts "h<hex>" or "z<n>", "+" between them; "{T}" in a part is the topic
## ROOT/lobby's UTF-8 hex with its length first, "{P}" ROOT/p/<ID>'s).
const PARSE_RUNS := [
	["two", ["h30{L1}{T}7b2261223a317d+h31{L2}{P}78"]],
	["cut", ["h30", "h19", "h0016", "h6c6f6e65776f6c666172656e612f76312f6c6f62627978"]],
	["kinds", ["h321c{T}12344142", "h9003000100", "hb0020001", "hd000", "hf000", "h0000", "h3018{T}"]],
	["malformed", ["h308080808001+h3018{T}"]],
	["waiting_len", ["h30", "h80", "h8001", "z16000", "z384"]],
	["oversized", ["h30818001", "z5000", "z5000", "z5000", "z1385+h301a{T}7b7d"]],
	["oversized_whole", ["h30818001+z16385+h301a{T}7b7d"]],
	["max_message", ["h309820{T}+z4096", "h309920{T}+z4097"]],
	["utf8", ["h3005000 2c3287a", "h30090006f09f9880c3a978", "h3006000361006278", "h3004000141ff"]],
	["qos", ["h3405000141aabb", "h3606000141aabbcc", "h3b06000141aabbdd"]],
	["short", ["h300100+h3003000941+h301a{T}6f6b"]],
	["empty_payload", ["h3018{T}", "h3118{T}"]],
]

const JSON_CASES := ["hi", "empty"]

var _out := ""
var _check := false
var _cloud_gd: GDScript


func _initialize() -> void:
	var usage := false
	for a in OS.get_cmdline_user_args():
		if a == "--check":
			_check = true
		elif a.begins_with("--") or _out != "":
			usage = true
		else:
			_out = a
	if usage or _out == "" or not DirAccess.dir_exists_absolute(_out):
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s make_relay_mqtt.gd -- <Goldens/Relay folder> [--check]")
		quit(2)
		return
	quit(_run())


func _run() -> int:
	_cloud_gd = load("res://scripts/cloud.gd")
	var mock: GDScript = load("res://tests/mqtt_mock.gd")
	var ping: GDScript = load("res://scripts/net_ping.gd")
	var spy_gd := GDScript.new()
	spy_gd.source_code = SPY
	if spy_gd.reload() != OK:
		printerr("make_relay_mqtt: the spy Cloud does not compile")
		return 1
	var root: String = _cloud_gd.ROOT
	var lines := PackedStringArray([
		"# THE MQTT GOLDEN of the Unity port: what scripts/cloud.gd's MQTT section and scripts/net_ping.gd at the Godot" ,
		"# pin %s (Godot %s) give for fixed inputs, made by make_relay_mqtt.gd (fields: its header)." % [PIN, Engine.get_version_info().string],
		_line(["meta", "pin=" + PIN, "root=" + root]),
	])
	# the strings and the packets' lengths
	for s: String in ["", "MQTT", root + "/lobby", "é", "😀", "x".repeat(300), "ı İ ß"]:
		lines.append(_line(["str", "text_hex=" + s.to_utf8_buffer().hex_encode(), "bytes_hex=" + _cloud_gd._str(s).hex_encode()]))
	for header: int in [0x30, 0x82]:
		for n: int in [0, 1, 127, 128, 129, 255, 16383, 16384, 65535, 2097151, 2097152]:
			var body := PackedByteArray()
			body.resize(n)
			var p: PackedByteArray = _cloud_gd._packet(header, body)
			lines.append(_line(["packet", "header=%d" % header, "body_len=%d" % n, "head_hex=" + p.slice(0, p.size() - n).hex_encode(),
				"size=%d" % p.size()]))
	for k: Array in [["lw0123456789abcdef0123", ID, "1796400000123.c2lnbmF0dXJl"], ["lwffffffffffffffffffff", "a1".repeat(16), ""],
			["", "", "x".repeat(400)], ["lw00000000000000000000", "é", "😀"]]:
		lines.append(_line(["connect", "client=" + k[0], "user=" + k[1], "password=" + k[2],
			"hex=" + _cloud_gd.connect_packet(k[0], k[1], k[2]).hex_encode()]))
	# what the phone sends: PUBLISH, its JSON, SUBSCRIBE, UNSUBSCRIBE, the packet ids
	var c: Node = spy_gd.new()
	var big := PackedByteArray()
	big.resize(200)
	big.fill(120)
	for k: Array in [[root + "/lobby", PackedByteArray(), false], [root + "/lobby", "{}".to_utf8_buffer(), false],
			[root + "/u/" + ID, big, false], [root + "/p/" + ID, "é".repeat(150).to_utf8_buffer(), true], [root + "/p/" + ID, PackedByteArray(), true],
			[root + "/u/#", "x".to_utf8_buffer(), false], [root + "/p/+", PackedByteArray(), true], [root + "/" + "x".repeat(183), "y".to_utf8_buffer(), false]]:
		for connected in [true, false]:
			c._connected = connected
			c._out_q.clear()
			c._publish(k[0], k[1], k[2])
			lines.append(_line(["publish", "topic_hex=" + String(k[0]).to_utf8_buffer().hex_encode(), "payload_hex=" + (k[1] as PackedByteArray).hex_encode(),
				"retain=" + _b(k[2]), "connected=" + _b(connected), "packets_hex=" + _packets_hex(c._out_q)]))
	c._connected = true
	for name: String in JSON_CASES:
		c._out_q.clear()
		c._publish_json(root + "/lobby", _json_case(name))
		lines.append(_line(["publish_json", "name=" + name, "packets_hex=" + _packets_hex(c._out_q)]))
	var filters: Array = [root + "/u/" + ID, root + "/lobby", root + "/p/+"]
	filters.append_array(_cloud_gd.waiting_filters(ID))
	filters.append_array([root + "/c/+12345", root + "/u/a+", root + "/" + "x".repeat(183), root + "/" + "é".repeat(183), root + "/rm/+"])
	for f: String in filters:
		var before: int = c._pid
		c._out_q.clear()
		c._subscribe(f)
		lines.append(_line(["subscribe", "topic_hex=" + f.to_utf8_buffer().hex_encode(), "pid_before=%d" % before,
			"packets_hex=" + _packets_hex(c._out_q), "pid_after=%d" % c._pid]))
	for f: String in [root + "/lobby", root + "/p/+", root + "/u/a#", root + "/rm/+"]:
		var before: int = c._pid
		c._out_q.clear()
		c._unsubscribe(f)
		lines.append(_line(["unsubscribe", "topic_hex=" + f.to_utf8_buffer().hex_encode(), "pid_before=%d" % before,
			"packets_hex=" + _packets_hex(c._out_q), "pid_after=%d" % c._pid]))
	for start: int in [0, 1, 255, 256, 65534, 65535]:
		c._pid = start
		var pid: PackedByteArray = c._next_pid()
		lines.append(_line(["next_pid", "start=%d" % start, "hex=" + pid.hex_encode(), "after=%d" % c._pid]))
	c.free()
	# the pace
	for tokens: float in [30.0, 0.0, -10.0, 29.5, 0.999, 1.0, -0.0125, 12.34]:
		for elapsed: int in [-50, 0, 1, 12, 13, 16, 17, 100, 375, 1000, 100000]:
			lines.append(_line(["pace_refill", "tokens_le=" + _le(tokens), "elapsed=%d" % elapsed,
				"result_le=" + _le(_cloud_gd.pace_refill(tokens, elapsed))]))
	# the topic rule, the ids, the room IDs, the waiting filters
	var o := "fe".repeat(16)
	var topics := [root + "/lobby", root + "/u/" + o, root + "/u/#", root + "/u/+", root + "/c/+12345", root + "/c/12#456", root + "/p/+",
		root + "/fr/" + o + "/+", root + "/+/" + o, root + "/#", root + "/a/#/b", root + "/a/b#", root + "/a+/b", root + "/a/++",
		"lonewolfarena/v2/lobby", "lonewolfarena/v1", root + "/", root + "//x", root + "/" + "x".repeat(200), root + "/" + "x".repeat(183),
		"x/" + root, root + "/u/a b", root + "/+", root + "/#/", root + "/" + "é".repeat(183), root + "/" + "é".repeat(184),
		root + "/" + "😀".repeat(91), root + "/" + "😀".repeat(100), root + "/" + "😀".repeat(184), root + "/u/😀", "", root + "/rm/" + ID, _cloud_gd.SEEK_TOPIC,
		root + "/mm/t2", root + "/mm/g4", root + "/c/123456", root + "/r/" + "ab".repeat(16), root + "/g/" + "cd".repeat(16) + "/v",
		root + "/fm/+/" + ID, root + "/+/" + ID + "/+", root + "/u/a\\b", root + "/u/%_"]
	for t: String in topics:
		lines.append(_line(["ok_topic", "topic_hex=" + t.to_utf8_buffer().hex_encode(), "topic=" + _b(_cloud_gd.ok_topic(t)),
			"filter=" + _b(_cloud_gd.ok_topic(t, true)), "mock_topic=" + _b(mock.ok_topic(t)), "mock_filter=" + _b(mock.ok_topic(t, true))]))
	var a31 := "a".repeat(31)
	for s: String in [ID, "0123456789ABCDEF0123456789abcdef", "+" + a31, "-" + a31, a31 + "#", a31 + "/", a31 + " ", a31 + "aa", a31,
			"0x" + "a".repeat(30), "", "١" + a31, "😀" + a31, a31 + "g", "f".repeat(32)]:
		lines.append(_line(["is_id_text", "text_hex=" + s.to_utf8_buffer().hex_encode(), "ok=" + _b(_cloud_gd.is_id_text(s))]))
	for s: String in ["123456", "000000", "+12345", "-12345", " 12345", "12345", "1234567", "12345a", "1e5000", "12 456", "١٢٣٤٥٦", "", "99999９"]:
		lines.append(_line(["is_room_code", "text_hex=" + s.to_utf8_buffer().hex_encode(), "ok=" + _b(_cloud_gd.is_room_code(s))]))
	for id: String in [ID, "a1".repeat(16)]:
		var w: Array = _cloud_gd.waiting_filters(id)
		lines.append(_line(["waiting", "id=" + id, "f1=" + w[0], "f2=" + w[1], "f3=" + w[2]]))
	# _flush and _parse, scripted
	for run: Array in FLUSH_RUNS:
		_flush_run(spy_gd, run[0], run[1], lines)
	for run: Array in PARSE_RUNS:
		_parse_run(spy_gd, run[0], run[1], lines)
	# NetPing
	for ms: int in [-5, -1, 0, 1, 99, 100, 101, 199, 200, 201, 299, 300, 301, 9998, 9999, 10000, 123456]:
		var col: Color = ping.color(ms)
		lines.append(_line(["net_ping", "ms=%d" % ms, "color_le=" + PackedFloat32Array([col.r, col.g, col.b, col.a]).to_byte_array().hex_encode(),
			"bars=%d" % ping.bars(ms), "label=" + String(ping.label(ms))]))
	for prev: int in [-1, 0, 1, 100, 101, 9999]:
		for sample: int in [-5, -1, 0, 1, 2, 101, 102, 9998, 9999, 10000, 50000]:
			lines.append(_line(["smooth", "prev=%d" % prev, "sample=%d" % sample, "out=%d" % ping.smooth(prev, sample)]))
	for peer: int in [-1, 0, 140]:
		for relay: int in [-1, 230]:
			for connected in [false, true]:
				lines.append(_line(["match_ms", "peer=%d" % peer, "relay=%d" % relay, "connected=" + _b(connected),
					"out=%d" % ping.match_ms(peer, relay, connected)]))
	var body := "\n".join(lines) + "\n"
	var out_path := _out.path_join(OUT)
	if _check:
		if FileAccess.get_file_as_string(out_path) != body:
			printerr("make_relay_mqtt: %s differs from what Godot gives now (run it without --check and review the diff)" % OUT)
			return 1
		print("make_relay_mqtt: %s is what Godot gives (%d lines)" % [OUT, lines.size()])
		return 0
	var f := FileAccess.open(out_path, FileAccess.WRITE)
	if f == null:
		printerr("make_relay_mqtt: cannot write " + out_path)
		return 1
	f.store_string(body)
	f.close()
	print("make_relay_mqtt: wrote %s (%d lines)" % [OUT, lines.size()])
	return 0


## The dictionaries of publish_json (CloudMqttGoldenTests makes the same ones).
static func _json_case(name: String) -> Dictionary:
	if name == "hi":
		return {"t": "hi", "n": 3, "f": 0.5, "s": "é😀", "a": [1, "x", true, null], "d": {"z": 1, "a": 2}}
	return {}


## A packet of the step language's kinds.
func _kind_packet(kind: String) -> PackedByteArray:
	var root: String = _cloud_gd.ROOT
	match kind.substr(0, 1):
		"p":
			var body: PackedByteArray = _cloud_gd._str(root + "/r/x")
			var zeros := PackedByteArray()
			zeros.resize(kind.substr(1).to_int())
			body.append_array(zeros)
			return _cloud_gd._packet(0x30, body)
		"s":
			var body := PackedByteArray([0, 1])
			body.append_array(_cloud_gd._str(root + "/lobby"))
			body.append(0)
			return _cloud_gd._packet(0x82, body)
		"i":
			return PackedByteArray([0xC0, 0x00])
		"d":
			return PackedByteArray([0xE0, 0x00])
	push_error("make_relay_mqtt: no packet kind " + kind)
	return PackedByteArray()


func _flush_run(spy_gd: GDScript, name: String, steps: String, lines: PackedStringArray) -> void:
	lines.append(_line(["flush_run", "name=" + name, "steps=" + steps]))
	var c: Node = spy_gd.new()
	var n := 0
	for st: String in steps.split(";"):
		var op := st.substr(0, 1)
		var arg := st.substr(1)
		var before: int = c.spy_wire.size()
		match op:
			"o":
				c.spy_open = arg == "1"
			"c":
				c._connected = arg == "1"
			"t":
				c._out_tokens = arg.to_float()
			"b":
				c._bye_after_flush = arg == "1"
				if c._ws == null:
					c._ws = WebSocketPeer.new()       # (never connected: close() leaves it as it is)
			"q":
				var x := arg.rfind("x")
				var p := _kind_packet(arg.substr(0, x))
				for i in arg.substr(x + 1).to_int():
					c._out_q.append(p)
			"f", "F":
				c._flush(op == "F", arg.to_int())
			"a":
				c._on_pingresp(arg.to_int())
			"g":
				c._send_ping(arg.to_int())
		if op in ["f", "F", "a", "g"]:
			var counts := PackedStringArray()
			var sizes := PackedStringArray()
			var lasts := PackedStringArray()
			var all := PackedByteArray()
			for k in range(before, c.spy_wire.size()):
				var msg: PackedByteArray = c.spy_wire[k]
				var packets := _split(msg)
				counts.append(str(packets.size()))
				sizes.append(str(msg.size()))
				lasts.append("1" if not packets.is_empty() and _cloud_gd.is_pingreq(packets.back()) else "0")
				all.append_array(msg)
			lines.append(_line(["step", "name=" + name, "step=%d" % n, "do=" + st, "msgs=%d" % (c.spy_wire.size() - before),
				"packets=" + ",".join(counts), "sizes=" + ",".join(sizes), "pingreq_last=" + ",".join(lasts), "sha=" + _sha(all),
				"tokens_le=" + _le(c._out_tokens), "out_ms=%d" % c._out_ms, "wire_n=%d" % c._wire_n, "probe_n=%d" % c._probe_n,
				"heard_n=%d" % c._heard_n, "pingreq_ms=%d" % c._pingreq_ms, "probe_ms=%d" % c._probe_ms, "left=%d" % c._out_q.size(),
				"bye=" + _b(c._bye_after_flush), "rtt=%d" % c.relay_rtt]))
		n += 1
	c.free()


func _parse_run(spy_gd: GDScript, name: String, chunks: Array, lines: PackedStringArray) -> void:
	var c: Node = spy_gd.new()
	var n := 0
	for chunk: String in chunks:
		c.spy_heard.clear()
		c._rx.append_array(_chunk_bytes(chunk))
		c._parse()
		var heard := PackedStringArray()
		for h: Array in c.spy_heard:
			var payload: PackedByteArray = h[1]
			heard.append("%s/%d/%s/%s" % [String(h[0]).to_utf8_buffer().hex_encode(), payload.size(), _sha(payload).left(16), "1" if h[2] else "0"])
		lines.append(_line(["parse", "name=" + name, "step=%d" % n, "chunk=" + chunk, "heard=" + ",".join(heard),
			"rx=%d" % c._rx.size(), "skip=%d" % c._rx_skip]))
		n += 1
	c.free()


## A chunk of PARSE_RUNS as bytes ({T}, {P}: a topic with its length; {L1}, {L2}: the two lengths of "two"; spaces
## in a part are left out).
func _chunk_bytes(chunk: String) -> PackedByteArray:
	var root: String = _cloud_gd.ROOT
	var t: String = _cloud_gd._str(root + "/lobby").hex_encode()
	var p: String = _cloud_gd._str(root + "/p/" + ID).hex_encode()
	var out := PackedByteArray()
	for part: String in chunk.split("+"):
		if part.begins_with("z"):
			var zeros := PackedByteArray()
			zeros.resize(part.substr(1).to_int())
			out.append_array(zeros)
		else:
			var hex := part.substr(1).replace(" ", "").replace("{T}", t).replace("{P}", p)
			hex = hex.replace("{L1}", "%02x" % (t.length() / 2 + 7)).replace("{L2}", "%02x" % (p.length() / 2 + 1))
			out.append_array(hex.hex_decode())
	return out


## The packets of one WebSocket message (a length cut short: the rest as one).
static func _split(msg: PackedByteArray) -> Array:
	var packets := []
	var at := 0
	while at < msg.size():
		var i := at + 1
		var length := 0
		var mult := 1
		while i < msg.size():
			var b := msg[i]
			length += (b & 0x7F) * mult
			mult *= 128
			i += 1
			if b & 0x80 == 0:
				break
		packets.append(msg.slice(at, i + length))
		at = i + length
	return packets


static func _packets_hex(q: Array) -> String:
	var parts := PackedStringArray()
	for p: PackedByteArray in q:
		parts.append(p.hex_encode())
	return ",".join(parts)


static func _sha(b: PackedByteArray) -> String:
	if b.is_empty():
		return ""
	var h := HashingContext.new()
	h.start(HashingContext.HASH_SHA256)
	h.update(b)
	return h.finish().hex_encode()


static func _le(x: float) -> String:
	return PackedFloat64Array([x]).to_byte_array().hex_encode()


static func _b(v: bool) -> String:
	return "true" if v else "false"


static func _line(fields: Array) -> String:
	return "\t".join(PackedStringArray(fields))
