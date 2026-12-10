extends SceneTree
## THE VOICE GOLDEN of the Unity port (LoneWolfArena/Unity/Goldens/Relay/voice.txt; read by the relay lane's
## NetVoiceTests and CloudGroupVoiceTests): what scripts/net_voice.gd and the group voice of scripts/cloud.gd at the
## Godot pin the port reads (PIN) give. THE OWNER CHANGE of 5 Dec 22:40 moves the match room's traffic to the match
## server; voice stays end to end on the relay (design/MATCH_SERVER.txt), in the lobby's groups and custom rooms
## (ROOT/g/<gid>/v), so this pins:
##   net_voice.gd: its consts; the codec (encode / decode / frame_ok of sample frames of every shape: silence, the
##     test tone, noise, clipping, a ramp, 0 to 3 samples, odd counts, more than a frame; and frames made by hand);
##     rms_of; the open microphone's gate (gate_next over runs of levels and needs); hears / sends over every mode;
##     take_capture's cut to 8 kHz (rates 4000 to 96000, stereo, clipping, chunks, the resampler's state after); the
##     test tone (_read_source with tone_source) over its on / off edges.
##   cloud.gd (4919-5399): gv_text; _gv_tag and _gv_tag_ok (tags as a member makes them, and as the others check them
##     on what came through _seal / _unseal); _vk_seal (packets, Godot's IV kept) and _vk_open (Godot's packets and
##     packets made wrong); voice_mate, voice_mates, team_line_mates, _vk_mate_ids, _vk_channel and voice_group_ready in
##     each state they tell apart; send_group_voice (what it publishes: the packet, Godot's IVs kept); _on_group_voice
##     (what voice_from gets, and what the phone keeps, for packets of every kind a member, a stranger or this phone
##     may send); _vk_on through it ("vp", "vk"); _vk_sync (the messages it sends); _gvk_pk (the key it picks);
##     _gvk_tick (when it sends its "gvk" and to whom) and _on_gvk (what it takes); _sync_group_voice (what it listens
##     to in each state).
## The players' keys are Goldens/Crypto's golden test keys 1-3 (made by Godot for the goldens only; never an account).
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin), with no relay
## or server address set (nothing here goes online: no Cloud enters the tree; what a Cloud would publish is kept by a
## subclass of cloud.gd made here, which records _publish, _subscribe, _unsubscribe and _group_send):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Relay/make_voice.gd -- <out folder> [--check]
## <out folder> is LoneWolfArena/Unity/Goldens/Relay (an argument, so no machine path is written anywhere). A sealed
## packet starts with a random IV: every run keeps a case's committed bytes while they still open to the same message
## under the same keys (else it takes the new ones). Wraps (RSA) and fresh keys are random: the lines give what the C#
## must check of them (who gets one, what it opens to with the golden private keys). --check writes nothing and fails
## when any line differs from the committed file. Exit code: 0 ok; 1 a self-check failed or (--check) a difference;
## 2 usage.
## WHEN THE PIN MOVES past a change to net_voice.gd or to cloud.gd's voice (4919-5399 at 19eeff1, or what it calls:
## _seal, _unseal, _publish, _group_send, in_group, in_room, _group_has, _member_key, Game.is_blocked): set PIN, run
## it, review the diff, and make NetVoice.cs and Cloud.GroupVoice.cs (and their tests' tables) follow.
## (The game's classes are loaded at run time: this script is compiled before the autoloads exist, so it cannot name
## NetVoice, Cloud or Game; it waits a frame for the autoloads, which net_voice.gd and cloud.gd read.)
##
## voice.txt: a header ("#" lines), then tab-separated lines of a kind and name=value fields. Numbers: whole numbers
## as %d; a float as the hex of its 8 bytes (f64=, little-endian), sample arrays as the hex of their float32 bytes
## (f32=, PackedFloat32Array.to_byte_array), bytes as hex, texts as the hex of their UTF-8 (_hex), JSON as Godot's
## JSON.stringify (its UTF-8 hex):
##   meta    pin=
##   const   name=  int= | f64= | text_hex=      (STEPS and INDEX_STEP: ints= comma-separated)
##   encode  name=  in=<f32>  n=  frame=<hex>  decoded=<f32 of decode(frame)>  rms=<f64 of rms_of(in)>
##   decode  name=  frame=<hex>  ok=  out=<f32>
##   gate    name=  in=<f64:f64 rms:need, comma-separated>  out=<open/hang/loud/returned per step, comma-separated>
##   hears   mate=  mode=  muted=  out=
##   sends   mode=  ch=  mates=  out=
##   capture name=  rate=<f64>  chunks=<frames per call, comma-separated>  in=<f32 x,y pairs>  pending=<f32>
##           acc=<f64>  acc_n=  phase=<f64>
##   tone    name=  t0=<f64 _tone_t before>  deltas=<f64, comma-separated>  pending=<f32>  t=<f64 after>  due=<f64 after>
##   gv_text name=  gid=  from=  n=  d_hex=<JSON of d>  parsed=  text_hex=
##   gv_tag  name=  me=  gid=  n=  vo=<id:key hex, comma-separated, in vo's order>  d_hex=  gt=<d.gt after, "" none>
##   tag_ok  name=  me=  gid=  from=  n=  key=<hex>  d_hex=<the dict as _unseal gave it>  out=
##   vk_seal name=  me=  aes=  mac=  frame=<hex>  packet=<b64>  opened=<hex of _vk_open of it by another phone>
##   vk_open name=  me=  from=  ch=<the channel the key was given in>  aes=  mac=  a_hex=<JSON of the argument>  out=<hex>
##   mates   name=  me=  state_hex=<JSON of the state set>  then per id: mate_<id>=  and voice_mates=  team=<n:takers>
##           ids=<_vk_mate_ids, comma-separated>  ch=<_vk_channel>  ready=<voice_group_ready>
##   send    name=  state_hex=  frame=<hex>  group_only=  ret=  seq=<_grp.seq after>  drops=<relay_stall_drops>
##           sent=<topic|b64 packet, ";"-separated>  opened_hex=<JSON of each packet _unseal opened, ";"-separated>
##   recv    name=  me=  state_hex=  packets=<b64, ";"-separated>  heard=<frame hex|from|mate, ";"-separated>
##           vtheir_hex=  vpks=<ids, comma-separated>  vkeys_hex=<JSON: id -> {aes, mac, ch, v2} as hex>
##           sent_kinds=<the "k" of each message it published, comma-separated>
##   vk_sync name=  me=  state_hex=  msgs_hex=<JSON of each message it published, in order, as _unseal opened them;
##           a "vk"'s "s" (an RSA wrap: random) as "opens to raw" when the golden private key of its "to" opens it to
##           _vk.raw, a "vp"'s "pk" as "mine" when it is this phone's public key>  raw=<"kept", or "<size> new": _vk.raw
##           made here (random)>  ch=  given=<ids>  mates=<ids>
##   gvk_pk  name=  me=  id=  state_hex=  out=<the PEM picked, hex of its UTF-8; "" none>
##   gvk     name=  me=  state_hex=  ticks=<now:sent:w ids, comma-separated>  vo_ids=
##   on_gvk  name=  me=  from=  w_hex=<JSON of w>  vi_before=  vi=<hex of _grp.vi[from] after, "" none>  vwi=<its wrap>
##   sync    name=  state_hex=  topic=<_gv_topic after>  subs=<sub:topic | unsub:topic, comma-separated>

const PIN := "19eeff1"
const OUT := "voice.txt"

var _out := ""
var _check := false
var _fails := 0
var _nv: GDScript
var _cloud_gd: GDScript
var _rec_gd: GDScript
var _game: Node
var _committed := {}             # "<kind>:<name>" -> the committed field value kept across runs (random bytes)
var _keys := []                  # golden test keys 1-3: [private CryptoKey, public PEM, id]


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready (Game: settings, is_blocked)
	var usage := false
	for a in OS.get_cmdline_user_args():
		if a == "--check":
			_check = true
		elif a.begins_with("--") or _out != "":
			usage = true
		else:
			_out = a
	if usage or _out == "" or not DirAccess.dir_exists_absolute(_out):
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s make_voice.gd -- <Goldens/Relay folder> [--check]")
		quit(2)
		return
	quit(_run())


func _run() -> int:
	_nv = load("res://scripts/net_voice.gd")
	_cloud_gd = load("res://scripts/cloud.gd")
	_game = root.get_node_or_null("Game")
	if _game == null:
		printerr("[voice] the Game autoload did not load")
		return 1
	for v in ["LW_NET_ROLE", "LW_MQTT_URL", "LW_VOICE_TONE"]:
		if OS.get_environment(v) != "":
			printerr("[voice] %s must not be set for this run" % v)
			return 2
	_rec_gd = GDScript.new()
	_rec_gd.source_code = "\n".join(PackedStringArray([
		"extends \"res://scripts/cloud.gd\"",
		"var rec_pub := []",
		"var rec_subs := []",
		"var rec_group := []",
		"func _publish(topic: String, payload: PackedByteArray, retain := false) -> void:",
		"\tif _connected:",
		"\t\trec_pub.append([topic, payload])",
		"func _subscribe(topic: String) -> void:",
		"\trec_subs.append(\"sub:\" + topic)",
		"func _unsubscribe(topic: String) -> void:",
		"\trec_subs.append(\"unsub:\" + topic)",
		"func _group_send(d: Dictionary) -> void:",
		"\trec_group.append(d.duplicate(true))",
	])) + "\n"
	if _rec_gd.reload() != OK:
		printerr("[voice] the recording Cloud does not compile")
		return 1
	var crypto_dir := _out.path_join("..").path_join("Crypto")
	for n in [1, 2, 3]:
		var k := CryptoKey.new()
		if k.load_from_string(_after_test_line(crypto_dir.path_join("key%d_private.txt" % n))) != OK:
			printerr("[voice] golden key %d does not load" % n)
			return 1
		var pem := k.save_to_string(true)
		_keys.append([k, pem, pem.sha256_text().left(32)])
	var path := _out.path_join(OUT)
	if FileAccess.file_exists(path):
		_read_committed(path)
	elif _check:
		printerr("[voice] --check: no %s to check" % OUT)
		return 1
	var saved_settings: Dictionary = _game.settings.duplicate(true)
	var saved_profile: Dictionary = _game.profile.duplicate(true)
	var saved_autotest: String = _game.autotest
	_game.autotest = "unit"              # (nothing is saved)
	var lines := PackedStringArray([
		"# THE VOICE GOLDEN of the Unity port: what scripts/net_voice.gd and the group voice of scripts/cloud.gd at the Godot pin %s" % PIN,
		"# (Godot %s) give, made by make_voice.gd (fields: its header)." % Engine.get_version_info().string,
		_line(["meta", "pin=" + PIN]),
	])
	_consts(lines)
	_codec(lines)
	_gates(lines)
	_tables(lines)
	_captures(lines)
	_tones(lines)
	_gv_texts(lines)
	_gv_tags(lines)
	_vk_seals(lines)
	_vk_opens(lines)
	_mates(lines)
	_sends(lines)
	_recvs(lines)
	_vk_syncs(lines)
	_gvk_pks(lines)
	_gvks(lines)
	_on_gvks(lines)
	_syncs(lines)
	_game.settings = saved_settings
	_game.profile = saved_profile
	_game.autotest = saved_autotest

	var text := "\n".join(lines) + "\n"
	if _fails > 0:
		printerr("[voice] %d self-check(s) failed" % _fails)
		return 1
	if _check:
		var had := FileAccess.get_file_as_string(path)
		if had != text:
			var a := had.split("\n")
			var b := text.split("\n")
			for i in maxi(a.size(), b.size()):
				var x := a[i] if i < a.size() else "<none>"
				var y := b[i] if i < b.size() else "<none>"
				if x != y:
					printerr("[voice] line %d differs:\n  committed: %s\n  now:       %s" % [i + 1, x.left(300), y.left(300)])
					break
			return 1
		print("[voice] check ok: %s is what net_voice.gd and cloud.gd at the pin answer" % OUT)
		return 0
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("[voice] cannot write " + path)
		return 1
	f.store_string(text)
	f.close()
	print("[voice] wrote %s (%d lines)" % [OUT, lines.size()])
	return 0


# ---------------------------------------------------------------- net_voice.gd: consts, codec, gate, tables

func _consts(lines: PackedStringArray) -> void:
	for n: String in ["RATE", "FRAME_MS", "FRAME_SAMPLES", "HEADER", "MAX_FRAME", "MAX_B64", "START_FRAMES", "MAX_QUEUE",
			"OFF", "ALL", "GROUP", "GATE_HANG", "GATE_FRAMES", "ECHO_MS", "SPEAKING_MS", "MAX_TALKERS", "QUIET_FREE_MS",
			"NO_INPUT_MS", "QUICK_DENIAL_MS", "GRANT_CHECK_MS"]:
		lines.append(_line(["const", "name=" + n, "int=%d" % int(_nv.get(n))]))
	for n: String in ["MAX_FRAMES_S", "START_WAIT_S", "GATE_OPEN", "GATE_LOUD", "GATE_ECHO", "OUT_LOUD_DB", "NEVER", "TONE_HZ",
			"TONE_ON_S", "TONE_OFF_S"]:
		lines.append(_line(["const", "name=" + n, "f64=" + _f64(float(_nv.get(n)))]))
	for n: String in ["BUS", "OUT_BUS", "MIC_PERMISSION", "ME", "REFUSED_NOTE", "NO_INPUT_NOTE", "PERM_NOT_ASKED", "PERM_WAITING",
			"PERM_GRANTED", "PERM_DENIED", "PERM_DENIED_FOREVER"]:
		lines.append(_line(["const", "name=" + n, "text_hex=" + String(_nv.get(n)).to_utf8_buffer().hex_encode()]))
	lines.append(_line(["const", "name=MODE_NAMES", "text_hex=" + ",".join(PackedStringArray(_nv.MODE_NAMES)).to_utf8_buffer().hex_encode()]))
	for n: String in ["STEPS", "INDEX_STEP"]:
		var parts := PackedStringArray()
		for v: int in _nv.get(n):
			parts.append("%d" % v)
		lines.append(_line(["const", "name=" + n, "ints=" + ",".join(parts)]))
	for n: String in ["GVK_EVERY_MS", "GVK_FOR_MS", "MK_MAX_W", "STALL_MS"]:
		lines.append(_line(["const", "name=Cloud." + n, "int=%d" % int(_cloud_gd.get(n))]))


func _codec(lines: PackedStringArray) -> void:
	var rng := RandomNumberGenerator.new()
	rng.seed = 20261209
	var cases := []
	cases.append(["silence", _filled(200, 0.0)])
	var tone := PackedFloat32Array()
	for i in 800:
		tone.append(0.4 * sin(TAU * 440.0 * float(i) / 8000.0))
	cases.append(["tone", tone])
	var noise := PackedFloat32Array()
	for i in 800:
		noise.append(rng.randf_range(-1.0, 1.0))
	cases.append(["noise", noise])
	var quiet := PackedFloat32Array()
	for i in 200:
		quiet.append(rng.randf_range(-0.01, 0.01))
	cases.append(["quiet_noise", quiet])
	var square := PackedFloat32Array()
	for i in 200:
		square.append(1.5 if (i / 20) % 2 == 0 else -1.5)      # (beyond -1..1: clamped to int16)
	cases.append(["square_clipped", square])
	var ramp := PackedFloat32Array()
	for i in 200:
		ramp.append(-1.0 + 2.0 * float(i) / 199.0)
	cases.append(["ramp", ramp])
	var jump := _filled(200, 0.0)
	jump[1] = 0.9                                                # (a big first difference: the step index search)
	cases.append(["first_jump", jump])
	var neg := _filled(200, -0.75)
	cases.append(["negative_dc", neg])
	cases.append(["empty", PackedFloat32Array()])
	cases.append(["one", PackedFloat32Array([0.25])])
	cases.append(["two", PackedFloat32Array([0.25, -0.5])])
	cases.append(["three", PackedFloat32Array([-1.0, 1.0, 0.0])])
	var odd := PackedFloat32Array()
	for i in 799:
		odd.append(0.3 * sin(TAU * 300.0 * float(i) / 8000.0))
	cases.append(["odd_799", odd])
	var long := PackedFloat32Array()
	for i in 1000:
		long.append(0.5 * sin(TAU * 1000.0 * float(i) / 8000.0))
	cases.append(["long_1000", long])
	var halves := PackedFloat32Array()
	for v: float in [0.5 / 32767.0, -0.5 / 32767.0, 1.5 / 32767.0, -1.5 / 32767.0, 2.5 / 32767.0, -2.5 / 32767.0, 32767.5 / 32767.0,
			-1.0000153, 1.0, -1.0, 0.0, 1e-9]:
		halves.append(v)                                         # (roundi's halves, and the int16 ends)
	cases.append(["halves", halves])
	for c: Array in cases:
		var samples: PackedFloat32Array = c[1]
		var frame: PackedByteArray = _nv.encode(samples)
		var back: PackedFloat32Array = _nv.decode(frame)
		_self_check(frame.size() == 4 + (mini(samples.size(), 800) + 1) / 2, "encode %s: its size" % c[0])
		lines.append(_line(["encode", "name=" + c[0], "in=" + samples.to_byte_array().hex_encode(), "n=%d" % samples.size(),
			"frame=" + frame.hex_encode(), "decoded=" + back.to_byte_array().hex_encode(), "rms=" + _f64(_nv.rms_of(samples))]))
	var made := []
	made.append(["header_only", PackedByteArray([1, 0, 0, 0])])
	made.append(["one_byte", PackedByteArray([1, 0x34, 0x12, 5, 0x7F])])
	made.append(["negative_pred", PackedByteArray([1, 0x00, 0x80, 0, 0x88, 0x08])])
	made.append(["index_88", PackedByteArray([1, 0xFF, 0x7F, 88, 0x77, 0x77, 0xFF])])
	made.append(["index_89", PackedByteArray([1, 0, 0, 89, 0x12])])
	made.append(["version_2", PackedByteArray([2, 0, 0, 0, 0x12])])
	made.append(["version_0", PackedByteArray([0, 0, 0, 0, 0x12])])
	made.append(["empty", PackedByteArray()])
	var biggest := PackedByteArray([1, 0, 0, 10])
	biggest.resize(404)
	for i in range(4, 404):
		biggest[i] = (i * 29) % 256
	made.append(["max_404", biggest])
	var too_big := biggest.duplicate()
	too_big.append(0x55)
	made.append(["too_big_405", too_big])
	var saw := PackedByteArray([1, 0x00, 0x00, 40])
	for i in 60:
		saw.append(0x7F if i % 2 == 0 else 0xF7)
	made.append(["saw_extremes", saw])
	for m: Array in made:
		var fr: PackedByteArray = m[1]
		lines.append(_line(["decode", "name=" + m[0], "frame=" + fr.hex_encode(), "ok=" + _b(_nv.frame_ok(fr)),
			"out=" + (_nv.decode(fr) as PackedFloat32Array).to_byte_array().hex_encode()]))


func _gates(lines: PackedStringArray) -> void:
	var go: float = _nv.GATE_OPEN
	var loud: float = _nv.GATE_LOUD
	var echo: float = _nv.GATE_ECHO
	var never: float = _nv.NEVER
	var runs := [
		["click", [[0.5, go], [0.0, go], [0.5, go], [0.0, go]]],
		["word", [[0.05, go], [0.05, go], [0.05, go], [0.0, go], [0.0, go], [0.0, go], [0.0, go], [0.0, go], [0.0, go], [0.0, go]]],
		["edge_values", [[go, go], [go, go], [go - 0.0001, go], [go, go]]],
		["loud_need", [[0.05, loud], [0.05, loud], [0.08, loud], [0.08, loud], [0.05, loud], [0.05, loud], [0.01, loud]]],
		["echo_need", [[0.1, echo], [0.13, echo], [0.13, echo], [0.05, echo], [0.08, echo], [0.0, go]]],
		["never", [[1.5, never], [1.9, never], [2.5, never], [2.5, never]]],
		["hang_reset", [[0.03, go], [0.03, go], [0.0, go], [0.0, go], [0.03, go], [0.0, go], [0.0, go], [0.0, go], [0.0, go], [0.0, go],
			[0.0, go], [0.0, go]]],
		["need_below_open", [[0.015, 0.01], [0.015, 0.01], [0.015, 0.01], [0.019, 0.01]]],
	]
	for r: Array in runs:
		var state := {"open": false, "hang": 0, "loud": 0}
		var ins := PackedStringArray()
		var outs := PackedStringArray()
		for step: Array in r[1]:
			var ret: bool = _nv.gate_next(state, float(step[0]), float(step[1]))
			ins.append(_f64(float(step[0])) + ":" + _f64(float(step[1])))
			outs.append("%d/%d/%d/%d" % [int(bool(state.open)), int(state.hang), int(state.loud), int(ret)])
		lines.append(_line(["gate", "name=" + r[0], "in=" + ",".join(ins), "out=" + ",".join(outs)]))


func _tables(lines: PackedStringArray) -> void:
	for mate: bool in [false, true]:
		for mode: int in [0, 1, 2]:
			for muted: bool in [false, true]:
				lines.append(_line(["hears", "mate=" + _b(mate), "mode=%d" % mode, "muted=" + _b(muted), "out=" + _b(_nv.hears(mate, mode, muted))]))
	for mode: int in [0, 1, 2]:
		for ch: String in ["", "match", "group"]:
			for n: int in [0, 1, 3]:
				lines.append(_line(["sends", "mode=%d" % mode, "ch=" + ch, "mates=%d" % n, "out=" + String(_nv.sends(mode, ch, n))]))


func _captures(lines: PackedStringArray) -> void:
	var cases := []
	for rate: float in [44100.0, 48000.0, 22050.0, 16000.0, 8000.0, 96000.0, 4000.0, 0.0, 11025.0]:
		var n := int(maxf(rate, 8000.0) / 100.0)       # (10 ms of input)
		var buf := PackedVector2Array()
		for i in n:
			var x := 0.3 * sin(TAU * 400.0 * float(i) / maxf(rate, 1.0))
			buf.append(Vector2(x, x))
		cases.append(["sine_%d" % int(rate), rate, [n], buf])
	var chunked := PackedVector2Array()
	for i in 960:
		var x := 0.6 * sin(TAU * 523.0 * float(i) / 48000.0)
		chunked.append(Vector2(x, -0.5 * x))
	cases.append(["stereo_48000_chunks", 48000.0, [1, 7, 512, 300, 140], chunked])
	var clip := PackedVector2Array()
	for i in 441:
		clip.append(Vector2(1.7, 0.9) if i % 3 == 0 else Vector2(-2.0, -1.0))
	cases.append(["clipped_44100", 44100.0, [441], clip])
	var zeros := PackedVector2Array()
	zeros.resize(441)
	cases.append(["zeros_44100", 44100.0, [441], zeros])
	var tiny := PackedVector2Array([Vector2(0.1, 0.2), Vector2(0.3, 0.4), Vector2(-0.5, 0.5)])
	cases.append(["three_frames_44100", 44100.0, [3], tiny])
	for c: Array in cases:
		var v: Node = _nv.new()
		var at := 0
		var parts := PackedStringArray()
		for k: int in c[2]:
			v.take_capture((c[3] as PackedVector2Array).slice(at, at + k), float(c[1]))
			at += k
			parts.append("%d" % k)
		_self_check(at == (c[3] as PackedVector2Array).size(), "capture %s: the chunks cover the input" % c[0])
		var xy := PackedFloat32Array()
		for f: Vector2 in c[3]:
			xy.append(f.x)
			xy.append(f.y)
		lines.append(_line(["capture", "name=" + c[0], "rate=" + _f64(float(c[1])), "chunks=" + ",".join(parts),
			"in=" + xy.to_byte_array().hex_encode(), "pending=" + (v._pending as PackedFloat32Array).to_byte_array().hex_encode(),
			"acc=" + _f64(float(v._acc)), "acc_n=%d" % int(v._acc_n), "phase=" + _f64(float(v._phase))]))
		v.free()


func _tones(lines: PackedStringArray) -> void:
	var saved: bool = _nv.tone_source
	_nv.tone_source = true
	var runs := [
		["start_frames", 0.0, [1.0 / 60.0, 1.0 / 60.0, 1.0 / 60.0, 0.05, 0.0, 0.001]],
		["on_to_off", 0.95, [0.04, 0.04, 0.04]],
		["off_to_on", 2.45, [0.03, 0.03, 0.03, 0.01]],
		["second_cycle", 3.55, [1.0 / 30.0, 1.0 / 30.0, 1.0 / 30.0]],
	]
	for r: Array in runs:
		var v: Node = _nv.new()
		v._tone_t = float(r[1])
		var ds := PackedStringArray()
		for d: float in r[2]:
			v._read_source(d)
			ds.append(_f64(d))
		lines.append(_line(["tone", "name=" + r[0], "t0=" + _f64(float(r[1])), "deltas=" + ",".join(ds),
			"pending=" + (v._pending as PackedFloat32Array).to_byte_array().hex_encode(), "t=" + _f64(float(v._tone_t)),
			"due=" + _f64(float(v._tone_due))]))
		v.free()
	_nv.tone_source = saved


# ---------------------------------------------------------------- cloud.gd: the group's voice topic, who sent it

func _gv_texts(lines: PackedStringArray) -> void:
	var gid := _id("group")
	var me := _id("me")
	var cases := [
		["plain", {"k": "gv", "a": "AQID"}, 7, false],
		["parsed", {"k": "gv", "a": "AQID"}, 7, true],
		["drops_gt_f_n", {"k": "gv", "a": "AQID", "gt": "xx", "f": "someone", "n": 99}, 8, false],
		["group_only", {"k": "gv", "g": true, "s": "c2VhbGVk"}, 9, false],
		["vp", {"k": "vp", "pk": "-----BEGIN PUBLIC KEY-----\nAAAA\n-----END PUBLIC KEY-----\n"}, 10, false],
		["vk_float_v", {"k": "vk", "to": me, "s": "c2VjcmV0", "v": 2}, 11, false],
		["vk_float_v_parsed", {"k": "vk", "to": me, "s": "c2VjcmV0", "v": 2.0}, 11, true],
		["unicode", {"k": "gv", "x": "Wolf " + char(0x2713) + " " + char(0x1F43A), "z": [1, 2.5, null, false]}, 12, false],
		["negative_n", {"k": "gv"}, -3, false],
		["big_n", {"k": "gv"}, 1 << 40, true],
	]
	for c: Array in cases:
		var text: String = _cloud_gd.gv_text(gid, me, int(c[2]), c[1], bool(c[3]))
		lines.append(_line(["gv_text", "name=" + c[0], "gid=" + gid, "from=" + me, "n=%d" % int(c[2]), "d_hex=" + _json_hex(c[1]),
			"parsed=" + _b(bool(c[3])), "text_hex=" + text.to_utf8_buffer().hex_encode()]))


func _gv_tags(lines: PackedStringArray) -> void:
	var gid := _id("group")
	var me := _id("me")
	var a := _id("alpha")
	var b := _id("bravo")
	var c := _id("charlie")
	var cases := [
		["none", {}, {"k": "gv", "a": "AQID"}, 3],
		["none_drops_old", {}, {"k": "gv", "a": "AQID", "gt": "b2xk"}, 3],
		["one", {a: _bytes(32, 1)}, {"k": "gv", "a": "AQID"}, 4],
		["three", {a: _bytes(32, 1), b: _bytes(32, 2), c: _bytes(32, 3)}, {"k": "gv", "g": true, "s": "c2VhbGVk"}, 5],
		["replaces_old", {b: _bytes(32, 2)}, {"k": "vp", "pk": "x", "gt": "b2xk"}, 6],
	]
	for t: Array in cases:
		var cl := _phone(me)
		cl._grp = {"gid": gid, "vo": t[1]}
		var d: Dictionary = (t[2] as Dictionary).duplicate(true)
		cl._gv_tag(d, int(t[3]))
		var vo := PackedStringArray()
		for id: String in t[1]:
			vo.append(id + ":" + (t[1][id] as PackedByteArray).hex_encode())
		lines.append(_line(["gv_tag", "name=" + t[0], "me=" + me, "gid=" + gid, "n=%d" % int(t[3]), "vo=" + ",".join(vo),
			"d_hex=" + _json_hex(t[2]), "gt=" + String(d.get("gt", ""))]))
		cl.free()
	# _gv_tag_ok on what came through _seal and _unseal (the receiver's side of _on_group_voice)
	var aes := _bytes(32, 7)
	var mac := _bytes(32, 13)
	var k := _bytes(32, 21)
	var oks := [
		["good", a, {me: k}, 4, k, ""],
		["good_among_three", a, {b: _bytes(32, 2), me: k, c: _bytes(32, 3)}, 5, k, ""],
		["wrong_key", a, {me: k}, 4, _bytes(32, 22), ""],
		["not_for_me", a, {b: k}, 4, k, ""],
		["no_tags", a, {}, 4, k, ""],
		["counter_changed", a, {me: k}, 4, k, "n"],
		["message_changed", a, {me: k}, 4, k, "a"],
		["tags_not_8", a, {me: k}, 4, k, "cut"],
		["tags_too_long", a, {me: k}, 4, k, "long"],
		["tags_not_text", a, {me: k}, 4, k, "number"],
	]
	for o: Array in oks:
		var sender := _phone(String(o[1]))
		sender._grp = {"gid": gid, "vo": o[2]}
		var d := {"k": "gv", "a": "AQIDBA=="}
		sender._gv_tag(d, int(o[3]))
		var packet: PackedByteArray = sender._seal(d, String(o[1]), int(o[3]), aes, mac)
		sender.free()
		var rcv := _phone(me)
		rcv._grp = {"gid": gid}
		var got: Dictionary = rcv._unseal(packet, aes, mac)
		match String(o[5]):
			"n":
				got["n"] = float(int(o[3]) + 1)
			"a":
				got["a"] = "AQIDBQ=="
			"cut":
				got["gt"] = Marshalls.raw_to_base64(Marshalls.base64_to_raw(String(got.get("gt", ""))).slice(0, 7))
			"long":
				got["gt"] = "A".repeat(164)
			"number":
				got["gt"] = 12345
		var n := int(got.get("n", 0))
		lines.append(_line(["tag_ok", "name=" + o[0], "me=" + me, "gid=" + gid, "from=" + String(o[1]), "n=%d" % n,
			"key=" + (o[4] as PackedByteArray).hex_encode(), "d_hex=" + _json_hex(got), "out=" + _b(rcv._gv_tag_ok(got, String(o[1]), n, o[4]))]))
		rcv.free()


func _vk_seals(lines: PackedStringArray) -> void:
	var me := _id("me")
	var other := _id("other")
	var gid := _id("group")
	var aes := _bytes(32, 31)
	var mac := _bytes(32, 37)
	var frames := [["empty", PackedByteArray()], ["one", PackedByteArray([1])], ["fifteen", _bytes(15, 3)], ["sixteen", _bytes(16, 4)],
		["frame_60", _bytes(60, 5)], ["frame_404", _bytes(404, 6)]]
	for f: Array in frames:
		var cl := _phone(me)
		cl._vk = {"aes": aes, "mac": mac}
		var packet: PackedByteArray = cl._vk_seal(f[1])
		cl.free()
		var key := "vk_seal:" + String(f[0])
		var kept: PackedByteArray = Marshalls.base64_to_raw(String(_committed.get(key, "")))
		if not kept.is_empty() and _vk_plain(kept, aes, mac, me) == (f[1] as PackedByteArray):
			packet = kept
		elif _check:
			_self_check(false, "vk_seal %s: the committed packet is not what _vk_seal makes now" % f[0])
		var rcv := _phone(other)
		rcv._grp = {"gid": gid}
		rcv._vkeys = {me: {"aes": aes, "mac": mac, "ch": "g:" + gid}}
		var opened: PackedByteArray = rcv._vk_open(Marshalls.raw_to_base64(packet), me)
		rcv.free()
		_self_check(opened == (f[1] as PackedByteArray), "vk_seal %s: another phone opens it" % f[0])
		lines.append(_line(["vk_seal", "name=" + f[0], "me=" + me, "aes=" + aes.hex_encode(), "mac=" + mac.hex_encode(),
			"frame=" + (f[1] as PackedByteArray).hex_encode(), "packet=" + Marshalls.raw_to_base64(packet), "opened=" + opened.hex_encode()]))


func _vk_opens(lines: PackedStringArray) -> void:
	var me := _id("me")
	var from := _id("sender")
	var gid := _id("group")
	var aes := _bytes(32, 41)
	var mac := _bytes(32, 43)
	var good := _vk_packet(_bytes(60, 7), aes, mac, from, _bytes(16, 9), 0)
	var cases := [
		["good", "g:" + gid, Marshalls.raw_to_base64(good)],
		["other_channel", "g:" + _id("elsewhere"), Marshalls.raw_to_base64(good)],
		["match_channel", "m:ROOM", Marshalls.raw_to_base64(good)],
		["not_text", "g:" + gid, 42],
		["too_long", "g:" + gid, "A".repeat(721)],
		["longest", "g:" + gid, Marshalls.raw_to_base64(_vk_packet(_bytes(404, 7), aes, mac, from, _bytes(16, 9), 0))],
		["too_short", "g:" + gid, Marshalls.raw_to_base64(_bytes(63, 1))],
		["not_blocks", "g:" + gid, Marshalls.raw_to_base64(_bytes(81, 1))],
		["bad_mac", "g:" + gid, Marshalls.raw_to_base64(_vk_packet(_bytes(60, 7), aes, _bytes(32, 44), from, _bytes(16, 9), 0))],
		["other_sender", "g:" + gid, Marshalls.raw_to_base64(_vk_packet(_bytes(60, 7), aes, mac, me, _bytes(16, 9), 0))],
		["pad_0", "g:" + gid, Marshalls.raw_to_base64(_vk_packet(_bytes(60, 7), aes, mac, from, _bytes(16, 9), 1))],
		["pad_17", "g:" + gid, Marshalls.raw_to_base64(_vk_packet(_bytes(60, 7), aes, mac, from, _bytes(16, 9), 2))],
		["pad_16_whole", "g:" + gid, Marshalls.raw_to_base64(_vk_packet(_bytes(48, 7), aes, mac, from, _bytes(16, 9), 0))],
		["garbage_b64", "g:" + gid, "%%%not base64%%%"],
		["no_key", "", Marshalls.raw_to_base64(good)],
	]
	for c: Array in cases:
		var cl := _phone(me)
		cl._grp = {"gid": gid}
		if String(c[1]) != "":
			cl._vkeys = {from: {"aes": aes, "mac": mac, "ch": String(c[1])}}
		var out: PackedByteArray = cl._vk_open(c[2], from)
		cl.free()
		lines.append(_line(["vk_open", "name=" + c[0], "me=" + me, "from=" + from, "ch=" + String(c[1]), "aes=" + aes.hex_encode(),
			"mac=" + mac.hex_encode(), "a_hex=" + _json_hex(c[2]), "out=" + out.hex_encode()]))


## A GROUP packet as _vk_seal makes it, from a fixed IV; `bad`: 1 the padding byte 0, 2 the padding byte 17.
func _vk_packet(frame: PackedByteArray, aes: PackedByteArray, mac: PackedByteArray, from: String, iv: PackedByteArray, bad: int) -> PackedByteArray:
	var plain := frame.duplicate()
	var pad := 16 - plain.size() % 16
	for i in pad:
		plain.append(pad)
	if bad == 1:
		plain[plain.size() - 1] = 0
	elif bad == 2:
		plain[plain.size() - 1] = 17
	var ctx := AESContext.new()
	ctx.start(AESContext.MODE_CBC_ENCRYPT, aes, iv)
	var body := iv.duplicate()
	body.append_array(ctx.update(plain))
	ctx.finish()
	var signed := from.to_utf8_buffer()
	signed.append_array(body)
	body.append_array(Crypto.new().hmac_digest(HashingContext.HASH_SHA256, mac, signed))
	return body


## The frame a _vk_seal packet holds (its HMAC checked), or [255] when it does not open.
func _vk_plain(packet: PackedByteArray, aes: PackedByteArray, mac: PackedByteArray, from: String) -> PackedByteArray:
	if packet.size() < 64 or (packet.size() - 48) % 16 != 0:
		return PackedByteArray([255])
	var body := packet.slice(0, packet.size() - 32)
	var signed := from.to_utf8_buffer()
	signed.append_array(body)
	if Crypto.new().hmac_digest(HashingContext.HASH_SHA256, mac, signed) != packet.slice(packet.size() - 32):
		return PackedByteArray([255])
	var ctx := AESContext.new()
	ctx.start(AESContext.MODE_CBC_DECRYPT, aes, body.slice(0, 16))
	var plain := ctx.update(body.slice(16))
	ctx.finish()
	return plain.slice(0, plain.size() - plain[plain.size() - 1])


# ---------------------------------------------------------------- who counts as GROUP

func _mates(lines: PackedStringArray) -> void:
	var me := _id("me")
	var a := _id("alpha")
	var b := _id("bravo")
	var c := _id("charlie")
	var gid := _id("group")
	var states := [
		["alone", {}],
		["lobby_group", {"connected": true, "group": {"members": [_m(me, -1), _m(a, -1), _m(b, -1)]}, "grp": {"gid": gid}}],
		["lobby_group_joining", {"connected": true, "group": {"members": [_m(me, -1), _m(a, -1)]}, "grp": {"gid": gid, "joining": true}}],
		["lobby_group_offline", {"connected": false, "group": {"members": [_m(me, -1), _m(a, -1)]}, "grp": {"gid": gid}}],
		["group_of_one", {"connected": true, "group": {"members": [_m(me, -1)]}, "grp": {"gid": gid}}],
		["group_no_grp", {"connected": true, "group": {"members": [_m(me, -1), _m(a, -1)]}, "grp": {}}],
		["room_sides", {"connected": true, "group": {"room": "424242", "members": [_m(me, 0), _m(a, 0), _m(b, 1), _m(c, -1)]},
			"grp": {"gid": gid}}],
		["room_me_unseated", {"connected": true, "group": {"room": "424242", "members": [_m(me, -1), _m(a, -1), _m(b, 1)]},
			"grp": {"gid": gid}}],
		["duel", {"in_session": true, "room": "ROOMX", "opponent": {"id": a}, "session_team": {}}],
		["duel_coop", {"in_session": true, "room": "ROOMX", "opponent": {"id": a}, "session_team": {"coop": true}}],
		["multi", {"in_session": true, "multi": true, "room": "ROOMY", "roster": [{"id": me, "team": 0}, {"id": a, "team": 0},
			{"id": b, "team": 1}, {"id": c, "team": 0}], "left": {c: true}, "vkeys": {a: {"v2": true, "ch": "m:ROOMY"},
			c: {"v2": true, "ch": "m:ROOMY"}}}],
		["multi_old_build", {"in_session": true, "multi": true, "room": "ROOMY", "roster": [{"id": me, "team": 1}, {"id": a, "team": 1}],
			"vkeys": {a: {"v2": false, "ch": "m:ROOMY"}}}],
		["multi_key_other_channel", {"in_session": true, "multi": true, "room": "ROOMY", "roster": [{"id": me, "team": 1},
			{"id": a, "team": 1}], "vkeys": {a: {"v2": true, "ch": "g:" + gid}}}],
		["multi_me_not_listed", {"in_session": true, "multi": true, "room": "ROOMY", "roster": [{"id": a, "team": 1}, {"id": b, "team": 1}]}],
	]
	for s: Array in states:
		var cl := _state_phone(me, s[1])
		var fields := ["mates", "name=" + s[0], "me=" + me, "state_hex=" + _json_hex(_state_json(s[1]))]
		for id: String in [me, a, b, c, _id("stranger")]:
			fields.append("mate_%s=%s" % [id, _b(cl.voice_mate(id))])
		var tl: Array = cl.team_line_mates()
		fields.append_array(["voice_mates=%d" % int(cl.voice_mates()), "team=%d:%d" % [int(tl[0]), int(tl[1])],
			"ids=" + ",".join(PackedStringArray(cl._vk_mate_ids())), "ch=" + String(cl._vk_channel()), "ready=" + _b(cl.voice_group_ready())])
		lines.append(_line(fields))
		cl.free()


# ---------------------------------------------------------------- send_group_voice

func _sends(lines: PackedStringArray) -> void:
	var me := _id("me")
	var a := _id("alpha")
	var b := _id("bravo")
	var gid := _id("group")
	var aes := _bytes(32, 51)
	var mac := _bytes(32, 53)
	var vaes := _bytes(32, 55)
	var vmac := _bytes(32, 57)
	var frame: PackedByteArray = _nv.encode(_sine(800, 0.3, 440.0))
	var base := {"connected": true, "group": {"members": [_m(me, -1), _m(a, -1)]}, "grp": {"gid": gid, "aes": aes, "mac": mac, "seq": 4}}
	var cases := [
		["all", base, frame, false],
		["all_tagged", _with(base, "grp", {"gid": gid, "aes": aes, "mac": mac, "seq": 9, "vo": {a: _bytes(32, 61)}}), frame, false],
		["group_only", _with(base, "vk", {"aes": vaes, "mac": vmac, "raw": vaes + vmac, "ch": "g:" + gid, "mates": {a: true},
			"given": {a: true}}), frame, true],
		["small_frame", base, _nv.encode(PackedFloat32Array([0.1, 0.2, 0.3])), false],
		["not_a_frame", base, PackedByteArray([2, 0, 0, 0, 1]), false],
		["offline", _with(base, "connected", false), frame, false],
		["alone", _with(base, "group", {"members": [_m(me, -1)]}), frame, false],
		["joining", _with(base, "grp", {"gid": gid, "aes": aes, "mac": mac, "seq": 4, "joining": true}), frame, false],
		["stalled", _with(base, "pingreq_ms", 1), frame, false],
		["room_both_sides", {"connected": true, "group": {"room": "424242", "members": [_m(me, 0), _m(a, 1), _m(b, 0)]},
			"grp": {"gid": gid, "aes": aes, "mac": mac, "seq": 2}, "vk": {"aes": vaes, "mac": vmac, "raw": vaes + vmac,
			"ch": "g:" + gid, "mates": {b: true}, "given": {b: true}}}, frame, true],
	]
	for c: Array in cases:
		var cl := _state_phone(me, c[1])
		var ret: bool = cl.send_group_voice(c[2], bool(c[3]))
		var sent := PackedStringArray()
		var opened := PackedStringArray()
		var i := 0
		for p: Array in cl.rec_pub:
			var packet: PackedByteArray = p[1]
			var key := "send:%s:%d" % [c[0], i]
			var kept: PackedByteArray = Marshalls.base64_to_raw(String(_committed.get(key, "")))
			var now_d: Dictionary = cl._unseal(packet, aes, mac)
			if not kept.is_empty() and _same_send(cl._unseal(kept, aes, mac), now_d, vaes, vmac, me):
				packet = kept
			elif _check:
				_self_check(false, "send %s: the committed packet is not what send_group_voice makes now" % c[0])
			sent.append(String(p[0]) + "|" + Marshalls.raw_to_base64(packet))
			opened.append(_json_hex(cl._unseal(packet, aes, mac)))
			i += 1
		lines.append(_line(["send", "name=" + c[0], "state_hex=" + _json_hex(_state_json(c[1])), "frame=" + (c[2] as PackedByteArray).hex_encode(),
			"group_only=" + _b(bool(c[3])), "ret=" + _b(ret), "seq=%d" % int(cl._grp.get("seq", -1)), "drops=%d" % int(cl.relay_stall_drops),
			"sent=" + ";".join(sent), "opened_hex=" + ";".join(opened)]))
		cl.free()


## Whether two packets of send_group_voice say the same (their "s", sealed under random IVs, opened to the same frame).
func _same_send(x: Dictionary, y: Dictionary, vaes: PackedByteArray, vmac: PackedByteArray, from: String) -> bool:
	if x.is_empty() or y.is_empty():
		return false
	var xs := x.duplicate()
	var ys := y.duplicate()
	if xs.has("s") or ys.has("s"):
		if _vk_plain(Marshalls.base64_to_raw(String(xs.get("s", ""))), vaes, vmac, from) != _vk_plain(Marshalls.base64_to_raw(String(ys.get("s", ""))), vaes, vmac, from):
			return false
		xs.erase("s")
		ys.erase("s")
		xs.erase("gt")
		ys.erase("gt")
	return JSON.stringify(xs) == JSON.stringify(ys)


# ---------------------------------------------------------------- _on_group_voice (and _vk_on through it)

func _recvs(lines: PackedStringArray) -> void:
	var me: String = _keys[0][2]
	var s: String = _keys[1][2]
	var t: String = _keys[2][2]
	var z := _id("stranger")
	var gid := _id("group")
	var aes := _bytes(32, 71)
	var mac := _bytes(32, 73)
	var vk := _bytes(32, 75)
	var vkm := _bytes(32, 77)
	var tagk := _bytes(32, 79)
	var frame: PackedByteArray = _nv.encode(_sine(800, 0.3, 440.0))
	var b64 := Marshalls.raw_to_base64(frame)
	var lobby := {"connected": true, "group": {"members": [_m(me, -1), _m(s, -1), _m(t, -1)]}, "grp": {"gid": gid, "aes": aes, "mac": mac, "seq": 3}}
	var room := {"connected": true, "group": {"room": "424242", "members": [_m(me, 0), _m(s, 1), _m(t, 0)]}, "grp": {"gid": gid, "aes": aes, "mac": mac, "seq": 3}}
	var gs := Marshalls.raw_to_base64(_vk_packet(frame, vk, vkm, s, _bytes(16, 3), 0))
	var cases := [
		["gv_a", lobby, [[s, 1, {"k": "gv", "a": b64}]]],
		["gv_replay_and_older", lobby, [[s, 2, {"k": "gv", "a": b64}], [s, 2, {"k": "gv", "a": b64}], [s, 1, {"k": "gv", "a": b64}],
			[s, 3, {"k": "gv", "a": b64}]]],
		["gv_two_senders", lobby, [[s, 5, {"k": "gv", "a": b64}], [t, 1, {"k": "gv", "a": b64}]]],
		["gv_from_me", lobby, [[me, 1, {"k": "gv", "a": b64}]]],
		["gv_stranger", lobby, [[z, 1, {"k": "gv", "a": b64}]]],
		["other_kind", lobby, [[s, 1, {"k": "gchat", "a": b64}]]],
		["gv_wrong_keys", lobby, [[s, 1, {"k": "gv", "a": b64}, "wrong_keys"]]],
		["gv_a_too_long", lobby, [[s, 1, {"k": "gv", "a": Marshalls.raw_to_base64(_bytes(451, 1))}]]],
		["gv_a_longest", lobby, [[s, 1, {"k": "gv", "a": Marshalls.raw_to_base64(_frame_of(404))}]]],
		["gv_not_frame", lobby, [[s, 1, {"k": "gv", "a": Marshalls.raw_to_base64(PackedByteArray([2, 0, 0, 0, 1, 2]))}]]],
		["gv_a_not_text", lobby, [[s, 1, {"k": "gv", "a": 12}]]],
		["gv_g_with_key", _with(lobby, "vkeys", {s: {"aes": vk, "mac": vkm, "ch": "g:" + gid}}), [[s, 1, {"k": "gv", "g": true, "s": gs}]]],
		["gv_g_without_key", lobby, [[s, 1, {"k": "gv", "g": true, "s": gs}]]],
		["gv_g_enemy", _with(room, "vkeys", {s: {"aes": vk, "mac": vkm, "ch": "g:" + gid}}), [[s, 1, {"k": "gv", "g": true, "s": gs}]]],
		["gv_a_enemy_in_room", room, [[s, 1, {"k": "gv", "a": b64}]]],
		["gv_tag_good", _with(lobby, "vi", {s: tagk}), [[s, 1, {"k": "gv", "a": b64}, "tag", {me: tagk}]]],
		["gv_tag_missing", _with(lobby, "vi", {s: tagk}), [[s, 1, {"k": "gv", "a": b64}], [s, 2, {"k": "gv", "a": b64}, "tag", {me: tagk}]]],
		["gv_tag_wrong", _with(lobby, "vi", {s: tagk}), [[s, 1, {"k": "gv", "a": b64}, "tag", {me: _bytes(32, 80)}]]],
		["gv_tag_unasked", lobby, [[s, 1, {"k": "gv", "a": b64}, "tag", {me: tagk}]]],
		["vp_member", lobby, [[s, 1, {"k": "vp", "pk": _keys[1][1]}]]],
		["vp_twice", lobby, [[s, 1, {"k": "vp", "pk": _keys[1][1]}], [s, 2, {"k": "vp", "pk": _keys[1][1]}]]],
		["vp_not_theirs", lobby, [[s, 1, {"k": "vp", "pk": _keys[2][1]}]]],
		["vp_not_text", lobby, [[s, 1, {"k": "vp", "pk": 7}]]],
		["vk_to_me", lobby, [[s, 1, {"k": "vk", "to": me, "s": Marshalls.raw_to_base64(_wrap(0, _bytes(64, 81))), "v": 2}]]],
		["vk_v1", lobby, [[s, 1, {"k": "vk", "to": me, "s": Marshalls.raw_to_base64(_wrap(0, _bytes(64, 81)))}]]],
		["vk_to_other", lobby, [[s, 1, {"k": "vk", "to": t, "s": Marshalls.raw_to_base64(_wrap(2, _bytes(64, 81))), "v": 2}]]],
		["vk_short_raw", lobby, [[s, 1, {"k": "vk", "to": me, "s": Marshalls.raw_to_base64(_wrap(0, _bytes(32, 81))), "v": 2}]]],
		["vk_enemy", room, [[s, 1, {"k": "vk", "to": me, "s": Marshalls.raw_to_base64(_wrap(0, _bytes(64, 81))), "v": 2}]]],
		["vk_then_g", lobby, [[s, 1, {"k": "vk", "to": me, "s": Marshalls.raw_to_base64(_wrap(0, vk + vkm)), "v": 2}],
			[s, 2, {"k": "gv", "g": true, "s": gs}]]],
		["no_group", {"connected": true, "group": {}, "grp": {}}, [[s, 1, {"k": "gv", "a": b64}]]],
		["vp_reply_and_key", _with(lobby, "vk", {"aes": vk, "mac": vkm, "raw": vk + vkm, "ch": "g:" + gid, "mates": {s: true, t: true},
			"given": {t: true}}), [[s, 1, {"k": "vp", "pk": _keys[1][1]}]]],
	]
	for c: Array in cases:
		var cl := _state_phone(me, c[1])
		cl._key = _keys[0][0]
		cl._pk_pem = _keys[0][1]
		var heard := PackedStringArray()
		cl.voice_from.connect(func(f: PackedByteArray, id: String, mate: bool) -> void:
			heard.append(f.hex_encode() + "|" + id + "|" + _b(mate)))
		var packets := PackedStringArray()
		var i := 0
		for p: Array in c[2]:
			var key := "recv:%s:%d" % [c[0], i]
			var packet: PackedByteArray = Marshalls.base64_to_raw(String(_committed.get(key, "")))
			if packet.is_empty() or not _same_dict(cl._unseal(packet, _recv_aes(p, aes), _recv_mac(p, mac)), _recv_made(p, gid, aes, mac)):
				if _check:
					_self_check(false, "recv %s: the committed packet %d is not what the sender makes now" % [c[0], i])
				packet = _recv_packet(p, gid, aes, mac)
			packets.append(Marshalls.raw_to_base64(packet))
			cl._on_group_voice(packet)
			i += 1
		var vkeys := {}
		for id: String in cl._vkeys:
			var e: Dictionary = cl._vkeys[id]
			vkeys[id] = {"aes": (e.get("aes", PackedByteArray()) as PackedByteArray).hex_encode(), "mac": (e.get("mac", PackedByteArray()) as PackedByteArray).hex_encode(),
				"ch": String(e.get("ch", "")), "v2": bool(e.get("v2", false))}
		var kinds := PackedStringArray()
		for pub: Array in cl.rec_pub:
			kinds.append(String(cl._unseal(pub[1], aes, mac).get("k", "?")))
		var vpks := PackedStringArray()
		for id: String in cl._vpks:
			if id != "ch":
				vpks.append(id)
		lines.append(_line(["recv", "name=" + c[0], "me=" + me, "state_hex=" + _json_hex(_state_json(c[1])), "packets=" + ";".join(packets),
			"heard=" + ";".join(heard), "vtheir_hex=" + _json_hex(cl._grp.get("vtheir", {})), "vpks=" + ",".join(vpks),
			"vkeys_hex=" + _json_hex(vkeys), "sent_kinds=" + ",".join(kinds)]))
		cl.free()


func _recv_aes(p: Array, aes: PackedByteArray) -> PackedByteArray:
	return _bytes(32, 99) if p.size() > 3 and String(p[3]) == "wrong_keys" else aes


func _recv_mac(p: Array, mac: PackedByteArray) -> PackedByteArray:
	return _bytes(32, 98) if p.size() > 3 and String(p[3]) == "wrong_keys" else mac


## What the sender seals for [from, n, message, ("tag", vo) | "wrong_keys"]: the message with its tags.
func _recv_made(p: Array, gid: String, _aes: PackedByteArray, _mac: PackedByteArray) -> Dictionary:
	var d: Dictionary = (p[2] as Dictionary).duplicate(true)
	if p.size() > 4 and String(p[3]) == "tag":
		var sender := _phone(String(p[0]))
		sender._grp = {"gid": gid, "vo": p[4]}
		sender._gv_tag(d, int(p[1]))
		sender.free()
	d["f"] = String(p[0])
	d["n"] = float(int(p[1]))
	return d


func _recv_packet(p: Array, gid: String, aes: PackedByteArray, mac: PackedByteArray) -> PackedByteArray:
	var d: Dictionary = (p[2] as Dictionary).duplicate(true)
	var sender := _phone(String(p[0]))
	if p.size() > 4 and String(p[3]) == "tag":
		sender._grp = {"gid": gid, "vo": p[4]}
		sender._gv_tag(d, int(p[1]))
	var packet: PackedByteArray = sender._seal(d, String(p[0]), int(p[1]), _recv_aes(p, aes), _recv_mac(p, mac))
	sender.free()
	return packet


## Whether a committed packet still says what the sender makes now: the same JSON once parsed (ints read back as
## floats), a "vk"'s wrap (RSA: random padding) compared by what it opens to with the golden private key of "to".
func _same_dict(x: Dictionary, y: Dictionary) -> bool:
	if x.is_empty():
		return false
	var a: Dictionary = JSON.parse_string(JSON.stringify(x))
	var b: Dictionary = JSON.parse_string(JSON.stringify(y))
	for d: Dictionary in [a, b]:
		if String(d.get("k", "")) == "vk" and typeof(d.get("s")) == TYPE_STRING:
			for k: Array in _keys:
				if String(k[2]) == String(d.get("to", "")):
					d["s"] = Crypto.new().decrypt(k[0], Marshalls.base64_to_raw(String(d.s))).hex_encode()
	return JSON.stringify(a) == JSON.stringify(b)


## `data` wrapped (RSA) to golden key `n`'s public key (0-based), as _vk_sync and _gvk_tick wrap.
func _wrap(n: int, data: PackedByteArray) -> PackedByteArray:
	var pub := CryptoKey.new()
	pub.load_from_string(_keys[n][1], true)
	return Crypto.new().encrypt(pub, data)


# ---------------------------------------------------------------- _vk_sync

func _vk_syncs(lines: PackedStringArray) -> void:
	var me: String = _keys[0][2]
	var s: String = _keys[1][2]
	var t: String = _keys[2][2]
	var u := _id("unknown")
	var gid := _id("group")
	var aes := _bytes(32, 91)
	var mac := _bytes(32, 93)
	var grp := {"gid": gid, "aes": aes, "mac": mac, "seq": 1}
	var cases := [
		["fresh_two_known", {"connected": true, "group": {"members": [_m(me, -1), _m(s, -1), _m(t, -1)]}, "grp": grp,
			"peers": {s: {"pk": _keys[1][1]}}, "directory": {t: {"pk": _keys[2][1]}}}, 0],
		["fresh_one_unknown", {"connected": true, "group": {"members": [_m(me, -1), _m(s, -1), _m(u, -1)]}, "grp": grp,
			"vpks": {"ch": "g:" + gid, s: _keys[1][1]}}, 0],
		["kept_key", {"connected": true, "group": {"members": [_m(me, -1), _m(s, -1)]}, "grp": grp, "peers": {s: {"pk": _keys[1][1]}},
			"vk": {"aes": aes, "mac": mac, "raw": aes + mac, "ch": "g:" + gid, "mates": {s: true}, "given": {s: true}}}, 0],
		["mate_gone_new_key", {"connected": true, "group": {"members": [_m(me, -1), _m(s, -1)]}, "grp": grp, "peers": {s: {"pk": _keys[1][1]}},
			"vk": {"aes": aes, "mac": mac, "raw": aes + mac, "ch": "g:" + gid, "mates": {s: true, t: true}, "given": {s: true, t: true}}}, 0],
		["wrong_pem", {"connected": true, "group": {"members": [_m(me, -1), _m(s, -1)]}, "grp": grp, "peers": {s: {"pk": _keys[2][1]}}}, 0],
		["ask_throttled", {"connected": true, "group": {"members": [_m(me, -1), _m(u, -1)]}, "grp": grp,
			"vk": {"aes": aes, "mac": mac, "raw": aes + mac, "ch": "g:" + gid, "mates": {u: true}, "given": {}, "asked": "now-1000"}}, 0],
		["ask_again", {"connected": true, "group": {"members": [_m(me, -1), _m(u, -1)]}, "grp": grp,
			"vk": {"aes": aes, "mac": mac, "raw": aes + mac, "ch": "g:" + gid, "mates": {u: true}, "given": {}, "asked": "now-3001"}}, 0],
		["room_enemy_not_given", {"connected": true, "group": {"room": "424242", "members": [_m(me, 0), _m(s, 1), _m(t, 0)]}, "grp": grp,
			"peers": {s: {"pk": _keys[1][1]}, t: {"pk": _keys[2][1]}}}, 0],
		["offline_nothing_sent", {"connected": false, "group": {"members": [_m(me, -1), _m(s, -1)]}, "grp": grp,
			"peers": {s: {"pk": _keys[1][1]}}}, 0],
	]
	for c: Array in cases:
		var cl := _state_phone(me, c[1])
		cl._key = _keys[0][0]
		cl._pk_pem = _keys[0][1]
		cl._vk_sync()
		var vkd: Dictionary = cl._vk
		var raw: PackedByteArray = vkd.get("raw", PackedByteArray())
		var msgs := []
		for pub: Array in cl.rec_pub:
			var m: Dictionary = cl._unseal(pub[1], aes, mac)
			_self_check(not m.is_empty(), "vk_sync %s: every message opens" % c[0])
			if m.has("s"):
				var opened := PackedByteArray()
				for k: Array in _keys:
					if String(k[2]) == String(m.get("to", "")):
						opened = Crypto.new().decrypt(k[0], Marshalls.base64_to_raw(String(m.s)))
				m["s"] = "opens to raw" if not opened.is_empty() and opened == raw else "does not open to raw"
			if m.has("pk"):
				m["pk"] = "mine" if String(m.pk) == String(_keys[0][1]) else "not mine"
			msgs.append(m)
		lines.append(_line(["vk_sync", "name=" + c[0], "me=" + me, "state_hex=" + _json_hex(_state_json(c[1])), "msgs_hex=" + _json_hex(msgs),
			"raw=" + ("kept" if raw == (c[1] as Dictionary).get("vk", {}).get("raw", PackedByteArray([1])) else "%d new" % raw.size()),
			"ch=" + String(vkd.get("ch", "")),
			"given=" + ",".join(PackedStringArray((vkd.get("given", {}) as Dictionary).keys())),
			"mates=" + ",".join(PackedStringArray((vkd.get("mates", {}) as Dictionary).keys()))]))
		cl.free()


# ---------------------------------------------------------------- _gvk_pk, _gvk_tick, _on_gvk

func _gvk_pks(lines: PackedStringArray) -> void:
	var me: String = _keys[0][2]
	var s: String = _keys[1][2]
	var pem: String = _keys[1][1]
	var wrong: String = _keys[2][1]
	var crlf := pem.replace("\n", "\r\n")
	var cases := [
		["none", {}],
		["member_key", {"grp": {"msk": {s: pem}}}],
		["peer_with_ts", {"peers": {s: {"pk": pem, "ts": 5}}}],
		["peer_without_ts", {"peers": {s: {"pk": pem}}}],
		["directory", {"directory": {s: {"pk": pem}}}],
		["vpks", {"vpks": {"ch": "x", s: pem}}],
		["leader_lpk", {"group": {"leader": s, "members": []}, "grp": {"lpk": pem}}],
		["not_leader_lpk", {"group": {"leader": me, "members": []}, "grp": {"lpk": pem}}],
		["leader_host_pk", {"group": {"leader": s, "members": []}, "grp": {"host_pk": pem}}],
		["wrong_then_right", {"peers": {s: {"pk": wrong}}, "directory": {s: {"pk": pem}}}],
		["crlf_text", {"directory": {s: {"pk": crlf}}}],
		["not_text", {"directory": {s: {"pk": 12}}}],
	]
	for c: Array in cases:
		var cl := _state_phone(me, c[1])
		var out: String = cl._gvk_pk(s)
		lines.append(_line(["gvk_pk", "name=" + c[0], "me=" + me, "id=" + s, "state_hex=" + _json_hex(_state_json(c[1])),
			"out=" + out.to_utf8_buffer().hex_encode()]))
		cl.free()


func _gvks(lines: PackedStringArray) -> void:
	var me: String = _keys[0][2]
	var s: String = _keys[1][2]
	var t: String = _keys[2][2]
	var u := _id("unknown")
	var gid := _id("group")
	var cases := [
		["timeline", {"group": {"members": [_m(me, -1), _m(s, -1), _m(t, -1), _m(u, -1)]}, "grp": {"gid": gid},
			"peers": {s: {"pk": _keys[1][1], "ts": 1}}, "directory": {t: {"pk": _keys[2][1]}}},
			[1000, 1200, 1499, 4000, 4100, 6999, 7000, 31000, 33999, 34001, 40000]],
		["joins_later", {"group": {"members": [_m(me, -1), _m(s, -1)]}, "grp": {"gid": gid}, "peers": {s: {"pk": _keys[1][1], "ts": 1}}},
			[1000, 1400, "join", 1450, 1600, 4100]],
		["nobody_known", {"group": {"members": [_m(me, -1), _m(u, -1)]}, "grp": {"gid": gid}}, [1000, 5000]],
		["no_key", {"group": {"members": [_m(me, -1), _m(s, -1)]}, "grp": {"gid": gid}, "peers": {s: {"pk": _keys[1][1], "ts": 1}},
			"no_key": true}, [1000]],
	]
	for c: Array in cases:
		var cl := _state_phone(me, c[1])
		if not bool((c[1] as Dictionary).get("no_key", false)):
			cl._key = _keys[0][0]
			cl._pk_pem = _keys[0][1]
		var ticks := PackedStringArray()
		for now: Variant in c[2]:
			if typeof(now) == TYPE_STRING:
				(cl.group.members as Array).append(_m(t, -1))
				cl.directory[t] = {"pk": _keys[2][1]}
				ticks.append("join")
				continue
			var before: int = cl.rec_group.size()
			cl._gvk_tick(int(now))
			var ids := PackedStringArray()
			if cl.rec_group.size() > before:
				var w: Dictionary = (cl.rec_group[cl.rec_group.size() - 1] as Dictionary).get("w", {})
				for id: String in w:
					ids.append(id)
					var opened := Crypto.new().decrypt(_keys[1 if id == s else 2][0], Marshalls.base64_to_raw(String(w[id])))
					_self_check(opened == (cl._grp.vo[id] as PackedByteArray), "gvk %s: the wrap to %s opens to its key" % [c[0], id])
			ticks.append("%d:%s:%s" % [int(now), _b(cl.rec_group.size() > before), "+".join(ids)])
		var vo_ids := PackedStringArray()
		for id: String in cl._grp.get("vo", {}):
			vo_ids.append(id)
		lines.append(_line(["gvk", "name=" + c[0], "me=" + me, "state_hex=" + _json_hex(_state_json(c[1])), "ticks=" + ",".join(ticks),
			"vo_ids=" + ",".join(vo_ids)]))
		cl.free()


func _on_gvks(lines: PackedStringArray) -> void:
	var me: String = _keys[0][2]
	var s: String = _keys[1][2]
	var k := _bytes(32, 111)
	var cases := []
	var wrap := _kept_wrap("take", k)
	var other_wrap := _kept_wrap("new_wrap", _bytes(32, 112))
	var short_wrap := _kept_wrap("short_key", _bytes(16, 113))
	var many := {}
	for i in 9:
		many[_id("m%d" % i)] = "x"
	cases.append(["take", {me: _keyed("w", wrap)}, {}])
	cases.append(["same_again", {me: _keyed("w", wrap)}, {"vi": {s: k}, "vwi": {s: wrap}}])
	cases.append(["new_wrap", {me: _keyed("w", other_wrap)}, {"vi": {s: k}, "vwi": {s: wrap}}])
	cases.append(["none_for_me", {_id("other"): _keyed("w", wrap)}, {"vi": {s: k}, "vwi": {s: wrap}}])
	cases.append(["too_long", {me: "A".repeat(401)}, {"vi": {s: k}, "vwi": {s: wrap}}])
	cases.append(["not_text", {me: 5}, {"vi": {s: k}, "vwi": {s: wrap}}])
	cases.append(["short_key", {me: _keyed("w", short_wrap)}, {}])
	cases.append(["garbage", {me: "bm90IGEgd3JhcA=="}, {}])
	cases.append(["too_many", many, {"vi": {s: k}, "vwi": {s: wrap}}])
	cases.append(["w_not_dict", "x", {"vi": {s: k}, "vwi": {s: wrap}}])
	for c: Array in cases:
		var cl := _phone(me)
		cl._key = _keys[0][0]
		cl._pk_pem = _keys[0][1]
		var w: Variant = c[1]
		if w is Dictionary:
			var plain := {}
			for id: String in w:
				var v: Variant = (w as Dictionary)[id]
				plain[id] = v.get("w") if v is Dictionary else v
			w = plain
		cl._grp = (c[2] as Dictionary).duplicate(true)
		var before := _json_hex(_hexed(c[2]))
		cl._on_gvk(s, {"k": "gvk", "w": w})
		var vi: PackedByteArray = (cl._grp.get("vi", {}) as Dictionary).get(s, PackedByteArray())
		lines.append(_line(["on_gvk", "name=" + c[0], "me=" + me, "from=" + s, "w_hex=" + _json_hex(w), "vi_before=" + before,
			"vi=" + vi.hex_encode(), "vwi=" + String((cl._grp.get("vwi", {}) as Dictionary).get(s, ""))]))
		cl.free()


## The wrap (to golden key 1) of `data` that the committed on_gvk case `name` gave this phone, while it still opens to
## `data`; else a new one (RSA padding is random).
func _kept_wrap(name: String, data: PackedByteArray) -> String:
	var kept := String(_committed.get("on_gvk:" + name, ""))
	if kept != "" and Crypto.new().decrypt(_keys[0][0], Marshalls.base64_to_raw(kept)) == data:
		return kept
	if _check:
		_self_check(false, "on_gvk %s: the committed wrap does not open to its key" % name)
	return Marshalls.raw_to_base64(_wrap(0, data))


func _keyed(k: String, v: Variant) -> Dictionary:
	return {k: v}


# ---------------------------------------------------------------- _sync_group_voice

func _syncs(lines: PackedStringArray) -> void:
	var me := _id("me")
	var gid := _id("group")
	var topic := String(_cloud_gd.ROOT) + "/g/" + gid + "/v"
	var cases := [
		["speaker_all", {"connected": true, "grp": {"gid": gid}, "speaker": 1, "mic": 0}],
		["speaker_group", {"connected": true, "grp": {"gid": gid}, "speaker": 2, "mic": 0}],
		["speaker_off_mic_group", {"connected": true, "grp": {"gid": gid}, "speaker": 0, "mic": 2}],
		["speaker_off_mic_all", {"connected": true, "grp": {"gid": gid}, "speaker": 0, "mic": 1, "gv_topic": topic}],
		["in_session", {"connected": true, "in_session": true, "room": "R1", "grp": {"gid": gid}, "speaker": 1, "mic": 0, "gv_topic": topic}],
		["offline", {"connected": false, "grp": {"gid": gid}, "speaker": 1, "mic": 0, "gv_topic": topic}],
		["no_group", {"connected": true, "grp": {}, "speaker": 1, "mic": 0, "gv_topic": topic}],
		["already", {"connected": true, "grp": {"gid": gid}, "speaker": 1, "mic": 0, "gv_topic": topic}],
		["other_group", {"connected": true, "grp": {"gid": gid}, "speaker": 1, "mic": 0, "gv_topic": String(_cloud_gd.ROOT) + "/g/" + _id("old") + "/v"}],
	]
	for c: Array in cases:
		var cl := _state_phone(me, c[1])
		_game.settings["speaker_mode"] = int((c[1] as Dictionary).get("speaker", 1))
		_game.settings["mic_mode"] = int((c[1] as Dictionary).get("mic", 0))
		cl._gv_topic = String((c[1] as Dictionary).get("gv_topic", ""))
		cl._sync_group_voice()
		lines.append(_line(["sync", "name=" + c[0], "state_hex=" + _json_hex(_state_json(c[1])), "topic=" + String(cl._gv_topic),
			"subs=" + ",".join(PackedStringArray(cl.rec_subs))]))
		cl.free()
	_game.settings["speaker_mode"] = 1
	_game.settings["mic_mode"] = 0


# ---------------------------------------------------------------- helpers

## A recording Cloud (never in the tree) with my_id set.
func _phone(me: String) -> Node:
	var c: Node = _rec_gd.new()
	c.my_id = me
	return c


## A recording Cloud in a state: connected, group, grp, in_session (+ room, opponent, session_team, multi, roster,
## left), vk, vkeys, vpks, vi, peers, directory, pingreq_ms ("now-<ms>" in vk.asked: relative to the ticks now).
func _state_phone(me: String, s: Dictionary) -> Node:
	var c := _phone(me)
	c._connected = bool(s.get("connected", false))
	c.group = (s.get("group", {}) as Dictionary).duplicate(true)
	c._grp = (s.get("grp", {}) as Dictionary).duplicate(true)
	if s.has("vi"):
		c._grp["vi"] = (s.vi as Dictionary).duplicate(true)
	c.in_session = bool(s.get("in_session", false))
	c._room = String(s.get("room", ""))
	c.opponent = (s.get("opponent", {}) as Dictionary).duplicate(true)
	c.session_team = (s.get("session_team", {}) as Dictionary).duplicate(true)
	c.session_multi = bool(s.get("multi", false))
	c.session_roster = (s.get("roster", []) as Array).duplicate(true)
	if s.has("left"):
		c._multi = {"left": (s.left as Dictionary).duplicate(true)}
	if s.has("vk"):
		var vk: Dictionary = (s.vk as Dictionary).duplicate(true)
		if typeof(vk.get("asked")) == TYPE_STRING:
			vk.asked = Time.get_ticks_msec() - int(String(vk.asked).substr(4))
		c._vk = vk
	c._vkeys = (s.get("vkeys", {}) as Dictionary).duplicate(true)
	c._vpks = (s.get("vpks", {}) as Dictionary).duplicate(true)
	c.peers = (s.get("peers", {}) as Dictionary).duplicate(true)
	c.directory = (s.get("directory", {}) as Dictionary).duplicate(true)
	c._pingreq_ms = int(s.get("pingreq_ms", 0))
	return c


## A state as JSON (bytes as hex, so it reads back the same in C#).
func _state_json(s: Dictionary) -> Dictionary:
	return _hexed(s)


func _hexed(v: Variant) -> Variant:
	if v is PackedByteArray:
		return "hex:" + (v as PackedByteArray).hex_encode()
	if v is Dictionary:
		var d := {}
		for k: Variant in v:
			d[k] = _hexed((v as Dictionary)[k])
		return d
	if v is Array:
		var a := []
		for x: Variant in v:
			a.append(_hexed(x))
		return a
	return v


func _with(s: Dictionary, key: String, v: Variant) -> Dictionary:
	var d := s.duplicate(true)
	d[key] = v
	return d


func _m(id: String, team: int) -> Dictionary:
	return {"id": id, "name": id.left(6).to_upper(), "team": team}


## A frame of `size` bytes that frame_ok takes.
func _frame_of(size: int) -> PackedByteArray:
	var f := PackedByteArray([1, 0, 0, 0])
	for i in range(4, size):
		f.append((i * 13) % 256)
	return f


func _sine(n: int, amp: float, hz: float) -> PackedFloat32Array:
	var s := PackedFloat32Array()
	for i in n:
		s.append(amp * sin(TAU * hz * float(i) / 8000.0))
	return s


func _filled(n: int, v: float) -> PackedFloat32Array:
	var s := PackedFloat32Array()
	s.resize(n)
	s.fill(v)
	return s


func _after_test_line(path: String) -> String:
	var text := FileAccess.get_file_as_string(path)
	var head := "TEST KEY FOR GOLDENS ONLY\n"
	if not text.begins_with(head):
		printerr("[voice] %s does not start with the TEST KEY line" % path)
		_fails += 1
		return ""
	return text.substr(head.length())


func _read_committed(path: String) -> void:
	for line in FileAccess.get_file_as_string(path).split("\n"):
		var kind := line.get_slice("\t", 0)
		if not kind in ["vk_seal", "send", "recv", "on_gvk"]:
			continue
		var name := ""
		var fields := {}
		for p in line.split("\t"):
			var at := p.find("=")
			if at > 0:
				fields[p.left(at)] = p.substr(at + 1)
		name = String(fields.get("name", ""))
		if kind == "vk_seal":
			_committed["vk_seal:" + name] = String(fields.get("packet", ""))
		elif kind == "on_gvk":
			var w: Variant = JSON.parse_string(String(fields.get("w_hex", "")).hex_decode().get_string_from_utf8())
			if w is Dictionary and typeof((w as Dictionary).get(String(fields.get("me", "")))) == TYPE_STRING:
				_committed["on_gvk:" + name] = String((w as Dictionary)[String(fields.get("me", ""))])
		elif kind == "send":
			var i := 0
			for one in String(fields.get("sent", "")).split(";", false):
				_committed["send:%s:%d" % [name, i]] = one.get_slice("|", 1)
				i += 1
		else:
			var i := 0
			for one in String(fields.get("packets", "")).split(";", false):
				_committed["recv:%s:%d" % [name, i]] = one
				i += 1


## n bytes of a fixed pattern (a key: any fixed bytes do).
static func _bytes(n: int, seed_n: int) -> PackedByteArray:
	var b := PackedByteArray()
	b.resize(n)
	for i in n:
		b[i] = (i * 37 + seed_n * 101 + 7) % 256
	return b


## A player id (32 of 0-9 a-f, as my_id) from a readable seed.
static func _id(seed_text: String) -> String:
	return seed_text.sha256_text().left(32)


static func _json_hex(v: Variant) -> String:
	return JSON.stringify(v).to_utf8_buffer().hex_encode()


static func _f64(x: float) -> String:
	return PackedFloat64Array([x]).to_byte_array().hex_encode()


static func _b(v: bool) -> String:
	return "true" if v else "false"


func _self_check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
		printerr("[voice] FAIL " + what)


func _line(fields: Array) -> String:
	return "\t".join(PackedStringArray(fields))
