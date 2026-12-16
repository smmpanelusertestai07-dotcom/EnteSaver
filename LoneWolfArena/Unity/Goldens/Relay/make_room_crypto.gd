extends SceneTree
## THE ROOM GOLDEN of the Unity port (LoneWolfArena/Unity/Goldens/Relay/room_crypto.txt; read by the relay lane's
## CloudRoomCryptoTests): what scripts/cloud.gd at the Godot pin the port reads (PIN) does in the part of its section
## "the room (end-to-end encrypted)" the Unity game keeps. THE OWNER CHANGE of 5 Dec 22:40 moves the match room's own
## traffic to the match server; the lobby's group rooms (ROOT/g/<gid>) and their voice topic (ROOT/g/<gid>/v) stay on
## the relay, sealed as cloud.gd seals them, so two of the section's functions stay:
##   _seal: the packets cloud.gd seals (what _group_packet, send_group_voice and _vk_out hand it) for fixed keys,
##     sender and counter, around messages of every JSON shape (sorted keys, unicode, escapes, a vertical tab Godot's
##     own reader refuses, floats, nested arrays and dictionaries, null, bools, big and negative counters, a whole block
##     of padding and one byte of it) and with keys of the wrong size; what the caller's dictionary holds after (_seal
##     writes "f" and "n" into it) and what cloud.gd's _unseal opens each packet to.
##   end_session: the end of a session on a phone in each state end_session tells apart (not in one; in one and left,
##     connection lost or the other's bye; entered from the session file with its arena up or not, counted or not, a
##     1 vs 1's opponent or an all-human match's host leaving), with everything it resets, what it hands
##     Game.record_match, the notice it leaves for the lobby (rejoin_notice) and the session_ended it emits.
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin), with no relay
## or server address set (nothing here goes online: no Cloud enters the tree):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Relay/make_room_crypto.gd -- <out folder> [--check]
## <out folder> is LoneWolfArena/Unity/Goldens/Relay (an argument, so no machine path is written anywhere). A sealed
## packet starts with a random IV, so a new run would make new bytes: every run keeps a case's committed packet while
## cloud.gd's _unseal still opens it to the same message and the packet is the one _seal makes from its own IV (its
## blocks decrypted with Godot's AESContext are the message _seal pads, and the HMAC checks), else it takes the new
## one. --check writes nothing and fails when any line differs from the committed file. Exit code: 0 ok; 1 a
## self-check failed or (--check) a difference; 2 usage.
## WHEN THE PIN MOVES past a change to cloud.gd's _seal, _unseal or end_session (or what end_session calls: clear_resume,
## _reset_away, _record_resume_left, _leave_room, _multi_reset, _direct_end, Game.record_match): set PIN, run it, review
## the diff, and make Cloud.RoomCrypto.cs (and its tests' tables, which mirror _seal_table and _end_table) follow.
## (The game's classes are loaded at run time: this script is compiled before the autoloads exist, so it cannot name
## Cloud or Game; it waits a frame for the autoloads, which _record_resume_left reaches.)
##
## room_crypto.txt: a header ("#" lines), then tab-separated lines of a kind and name=value fields:
##   meta  pin=<the pin>
##   seal  name=<case>  from=<the sender given>  n=<the counter given>  aes=<the AES key, hex>  mac=<the HMAC key, hex>
##         packet_b64=<what _seal gave>  size=<its bytes>  after_hex=<JSON.stringify of the caller's dictionary after
##         _seal, UTF-8 hex: the text it sealed>  opened_hex=<JSON.stringify of _unseal(packet, aes, mac), UTF-8 hex;
##         "" for {}>
##   end   name=<case>  reason=<end_session's reason>  theirs=<true|false>  in_session=, resumed=, listens=<"",
##         "event_received" or "event_from": the arena's signal connected>  counted=<resume_note.counted>  multi=
##         <session_multi>  host=<"named": the host in session_roster with a name, "unnamed": not in it>  opp_named=
##         <opponent has a name>  file=<a session file there>: the state before (every other field as _end_phone sets
##         it); then what it was after:  ended_hex=<JSON of the reasons session_ended emitted>  last_end_reason=
##         notice_hex=<JSON of rejoin_notice>  recorded_hex=<JSON of what Game.record_match was given; "" for nothing>
##         history=<the profile's new history[0].result, "" for none>  in_session_after=  resumed_after=  note_hex=
##         <JSON of resume_note>  resume_emit=  resume_wait=  seq_kept=  file_kept=  absent=  rejoin=  away_hex=
##         team_hex=<session_team>  markers_hex=  peer_rtt=  pings=<_peer_pings.size()>  outgoing_hex=  and what
##         _leave_room and _multi_reset leave:  opponent_hex=  room=  aes_size=  mac_size=  multi_after=  roster_hex=
##         host_id=

const PIN := "19eeff1"
const OUT := "room_crypto.txt"
const TS := 1796400000123        # a fixed time (unix ms) for the messages that carry one

var _out := ""
var _check := false
var _fails := 0
var _cloud_gd: GDScript
var _game: Node
var _committed := {}             # seal case name -> its committed packet


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready (Game: record_match)
	var usage := false
	for a in OS.get_cmdline_user_args():
		if a == "--check":
			_check = true
		elif a.begins_with("--") or _out != "":
			usage = true
		else:
			_out = a
	if usage or _out == "" or not DirAccess.dir_exists_absolute(_out):
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s make_room_crypto.gd -- <Goldens/Relay folder> [--check]")
		quit(2)
		return
	quit(_run())


func _run() -> int:
	_cloud_gd = load("res://scripts/cloud.gd")
	_game = root.get_node_or_null("Game")
	if _game == null:
		printerr("[room_crypto] the Game autoload did not load")
		return 1
	for v in ["LW_NET_ROLE", "LW_MQTT_URL"]:
		if OS.get_environment(v) != "":
			printerr("[room_crypto] %s must not be set for this run" % v)
			return 2
	var path := _out.path_join(OUT)
	if FileAccess.file_exists(path):
		_read_committed(path)
	elif _check:
		printerr("[room_crypto] --check: no %s to check" % OUT)
		return 1
	var lines := PackedStringArray([
		"# THE ROOM GOLDEN of the Unity port: what scripts/cloud.gd at the Godot pin %s (Godot %s) seals (_seal, and" \
			% [PIN, Engine.get_version_info().string],
		"# what _unseal opens it to) and what its end_session does, made by make_room_crypto.gd (fields: its header).",
		_line(["meta", "pin=" + PIN]),
	])
	for s: Array in _seal_table():
		lines.append(_seal_case(s[0], s[1], s[2], s[3], s[4], s[5]))
	var sender := _id("sender")
	var c := _phone()
	if c._seal({"k": "gbeat"}, sender, 1, _bytes(32, 7), _bytes(32, 13)) == c._seal({"k": "gbeat"}, sender, 1, _bytes(32, 7), _bytes(32, 13)):
		_self_check(false, "two packets of one message are the same (the IV is not random)")
	c.free()
	for e: Array in _end_table():
		lines.append(_end_case(e))
	_clear_file()

	var text := "\n".join(lines) + "\n"
	if _fails > 0:
		printerr("[room_crypto] %d self-check(s) failed" % _fails)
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
					printerr("[room_crypto] line %d differs:\n  committed: %s\n  now:       %s" % [i + 1, x.left(300), y.left(300)])
					break
			return 1
		print("[room_crypto] check ok: %s is what cloud.gd at the pin answers" % OUT)
		return 0
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("[room_crypto] cannot write " + path)
		return 1
	f.store_string(text)
	f.close()
	print("[room_crypto] wrote %s (%d lines)" % [OUT, lines.size()])
	return 0


# ---------------------------------------------------------------- _seal

## [name, message, sender, counter, aes, mac]. CloudRoomCryptoTests mirrors this table (its SealTable).
func _seal_table() -> Array:
	var sender := _id("sender")
	var aes := _bytes(32, 7)
	var mac := _bytes(32, 13)
	return [
		["beat", {"k": "gbeat"}, sender, 5, aes, mac],
		["chat_unicode", {"k": "gchat", "x": _unicode(), "ts": TS}, sender, 6, aes, mac],
		["escapes", {"k": "gchat", "x": "\"quoted\" back\\slash /slash\ttab\nline\rret\bbs\fff" + char(1) + char(0x7F) + "end", "ts": 0},
			sender, 7, aes, mac],
		# (Godot writes a vertical tab as "\v", which its own JSON reader refuses: _unseal gives {})
		["vertical_tab", {"k": "gchat", "x": "a" + char(0x0B) + "b", "ts": 1}, sender, 8, aes, mac],
		["roster", {"k": "groster", "m": [[0, _id("alpha"), "ALPHA", "default", 0], [1, _id("bravo"), "BRAVO", "default", 1]],
			"size": 2, "open": true, "cj": false, "lk": null, "rules": {"rounds": 3, "time": 90.5, "map": "TRAINING GROUND"}},
			sender, 9, aes, mac],
		["floats", {"k": "fl", "a": 0.1, "b": -0.0, "c": 1e20, "d": 3.0, "e": 1.0 / 3.0, "g": -2.5e-7, "h": 123456789.125,
			"i": 1e-300, "j": 2.0e15, "l": [0.5, -1.25]}, sender, 10, aes, mac],
		["replaced", {"f": "someone else", "n": 999, "k": "gend"}, sender, 11, aes, mac],
		["sorted", {"z": 1, "a": 2, "M": 3, char(0xE9): 4, char(0x1F600): 5, char(0xFFFF): 6, "10": 7, "9": 8, "": 9},
			sender, 12, aes, mac],
		["empty", {}, sender, 13, aes, mac],
		# 32 bytes of JSON ({"f":"","k":"ABCDEFGHIJK","n":0}): a whole block of padding; 31 bytes: one byte of it
		["whole_block", {"k": "ABCDEFGHIJK"}, "", 0, aes, mac],
		["one_byte_pad", {"k": "ABCDEFGHIJ"}, "", 0, aes, mac],
		["voice", {"k": "gv", "a": Marshalls.raw_to_base64(_bytes(60, 9))}, sender, 14, aes, mac],
		["counter_2_40", {"k": "gbeat"}, sender, 1 << 40, aes, mac],
		["counter_negative", {"k": "gbeat"}, sender, -7, aes, mac],
		# keys of the wrong size: AES-128 (start takes 16 bytes; _unseal takes only 32), no AES key (start refuses it:
		# no ciphertext), no HMAC key (hmac_digest refuses it: no HMAC)
		["aes_16", {"k": "gbeat"}, sender, 15, _bytes(16, 7), mac],
		["aes_none", {"k": "gbeat"}, sender, 16, PackedByteArray(), mac],
		["mac_none", {"k": "gbeat"}, sender, 17, aes, PackedByteArray()],
	]


func _seal_case(name: String, msg: Dictionary, from: String, n: int, aes: PackedByteArray, mac: PackedByteArray) -> String:
	var c := _phone()
	var d := msg.duplicate(true)
	var packet: PackedByteArray = c._seal(d, from, n, aes, mac)
	var after := JSON.stringify(d)
	var kept: PackedByteArray = _committed.get(name, PackedByteArray())
	if not kept.is_empty() and _same_seal(kept, packet, aes, mac):
		packet = kept
	elif _check:
		_self_check(false, "seal %s: the committed packet is not what _seal makes now" % name)
	var opened: Dictionary = c._unseal(packet, aes, mac)
	c.free()
	_self_check(not after.contains("someone else") and d.get("f") == from and d.get("n") == n,
		"seal %s: _seal wrote the sender and the counter into the caller's dictionary" % name)
	_self_check(packet.size() >= 17 and packet[0] == 1, "seal %s: version byte 1, then the IV" % name)
	return _line(["seal", "name=" + name, "from=" + from, "n=%d" % n, "aes=" + aes.hex_encode(), "mac=" + mac.hex_encode(),
		"packet_b64=" + Marshalls.raw_to_base64(packet), "size=%d" % packet.size(), "after_hex=" + after.to_utf8_buffer().hex_encode(),
		"opened_hex=" + ("" if opened.is_empty() else JSON.stringify(opened).to_utf8_buffer().hex_encode())])


## Whether `kept` (a packet made by an earlier run) is the packet _seal makes from its own IV for the message `made`
## holds: the same version byte and size, its blocks decrypt to the same padded message, and its HMAC is the one
## hmac_digest gives over the rest (so it is the same packet _seal makes from that IV).
func _same_seal(kept: PackedByteArray, made: PackedByteArray, aes: PackedByteArray, mac: PackedByteArray) -> bool:
	if kept.size() != made.size() or kept.size() < 17 or kept[0] != made[0]:
		return false
	var tag_size := 0 if mac.is_empty() else 32
	var body := kept.slice(0, kept.size() - tag_size)
	if tag_size > 0 and Crypto.new().hmac_digest(HashingContext.HASH_SHA256, mac, body) != kept.slice(kept.size() - tag_size):
		return false
	return _blocks(kept, aes, tag_size) == _blocks(made, aes, tag_size)


## A packet's blocks decrypted from its IV with Godot's own AESContext (empty when the key does not start one).
func _blocks(packet: PackedByteArray, aes: PackedByteArray, tag_size: int) -> PackedByteArray:
	var ctx := AESContext.new()
	if aes.size() != 16 and aes.size() != 32:
		return PackedByteArray()
	ctx.start(AESContext.MODE_CBC_DECRYPT, aes, packet.slice(1, 17))
	var plain := ctx.update(packet.slice(17, packet.size() - tag_size))
	ctx.finish()
	return plain


# ---------------------------------------------------------------- end_session

## [name, reason, theirs, in_session, resumed, listens, counted, multi, host, opp_named, file]. CloudRoomCryptoTests
## mirrors the state _end_phone sets.
func _end_table() -> Array:
	return [
		["idle", "left", false, false, false, "", false, false, "", true, true],
		["idle_lost_no_file", "connection lost", false, false, false, "", false, false, "", true, false],
		["idle_resumed", "left", false, false, true, "", true, false, "", true, true],
		["live_left", "left", false, true, false, "", false, false, "", true, true],
		["live_lost", "connection lost", false, true, false, "", false, false, "", true, true],
		["live_theirs", "left", true, true, false, "", false, false, "", true, false],
		["resumed_arena_up", "connection lost", false, true, true, "event_received", true, false, "", true, true],
		["resumed_arena_up_multi", "left", true, true, true, "event_from", true, true, "named", true, true],
		["resumed_left_counted", "left", false, true, true, "", true, false, "", true, true],
		["resumed_lost_counted", "connection lost", false, true, true, "", true, false, "", true, true],
		["resumed_lost_not_counted", "connection lost", false, true, true, "", false, false, "", true, true],
		["resumed_theirs", "left", true, true, true, "", true, false, "", true, true],
		["resumed_theirs_no_name", "left", true, true, true, "", false, false, "", false, true],
		["resumed_host_left_counted", "left", true, true, true, "", true, true, "named", true, true],
		["resumed_host_left_unnamed", "left", true, true, true, "", false, true, "unnamed", true, true],
		["resumed_multi_lost_counted", "connection lost", false, true, true, "", true, true, "named", true, true],
	]


## A phone (golden-free: no key needed) in the state an "end" case names, with everything else end_session resets set
## to something it is not after.
func _end_phone(e: Array) -> Node:
	var c := _phone()
	var host := _id("host")
	c.in_session = e[3]
	c.resumed = e[4]
	if String(e[5]) == "event_received":
		c.event_received.connect(func(_k: String, _d: Array) -> void: pass)
	elif String(e[5]) == "event_from":
		c.event_from.connect(func(_k: String, _d: Array, _f: String) -> void: pass)
	var multi: bool = e[7]
	c.resume_note = {"counted": e[6], "mine": 1, "theirs": 2, "mode": "DUO" if multi else "LONE WOLF",
		"mode_id": "duo" if multi else "lonewolf", "round": 2, "picks": ""}
	c.opponent = {"id": _id("opponent"), "name": "WOLF HUNTER", "bundle": "default"} if e[9] else {"id": _id("opponent")}
	c.session_multi = multi
	if multi:
		c.session_host_id = host
		c.session_roster = [
			{"slot": 0, "id": host if String(e[8]) == "named" else _id("someone"), "name": "ÅLPHA " + char(0x1F43A), "bundle": "default", "team": 0},
			{"slot": 1, "id": _id("me"), "name": "BRAVO", "bundle": "default", "team": 1},
		]
	c.last_end_reason = "before"
	c.rejoin_notice = ["OLD", "old notice"]
	c._resume_emit = true
	c._resume_wait = true
	c._seq_kept = 500
	c._absent = true
	c._rejoin = true
	c._away_ids = {_id("away"): true}
	c.session_team = {"size": 2, "coop": false}
	c.markers = {_id("marked"): [1.5, 0.0, -2.0]}
	c.peer_rtt = 120
	c._peer_pings = {3: 1000}
	c._outgoing = {"id": _id("outgoing"), "name": "OUT"}
	c._aes = _bytes(32, 21)
	c._mac = _bytes(32, 22)
	if e[10]:
		_put_file(PackedByteArray([1, 2, 3]))
	else:
		_clear_file()
	return c


func _end_case(e: Array) -> String:
	var c := _end_phone(e)
	var ended := []
	c.session_ended.connect(func(r: String) -> void: ended.append(r))
	_game.last_result = {}
	var history: Array = _game.profile.history
	var before := history.size()
	c.end_session(String(e[1]), bool(e[2]))
	var recorded: Dictionary = _game.last_result
	history = _game.profile.history
	var first := ""
	if history.size() > before:
		_self_check(history.size() == before + 1, String(e[0]) + ": one history entry at most")
		first = String((history[0] as Dictionary).get("result", ""))
	var line := _line(["end", "name=" + String(e[0]), "reason=" + String(e[1]), "theirs=%s" % e[2], "in_session=%s" % e[3],
		"resumed=%s" % e[4], "listens=" + String(e[5]), "counted=%s" % e[6], "multi=%s" % e[7], "host=" + String(e[8]),
		"opp_named=%s" % e[9], "file=%s" % e[10],
		"ended_hex=" + _json_hex(ended), "last_end_reason=" + String(c.last_end_reason), "notice_hex=" + _json_hex(c.rejoin_notice),
		"recorded_hex=" + ("" if recorded.is_empty() else _json_hex(recorded)), "history=" + first,
		"in_session_after=%s" % c.in_session, "resumed_after=%s" % c.resumed, "note_hex=" + _json_hex(c.resume_note),
		"resume_emit=%s" % c._resume_emit, "resume_wait=%s" % c._resume_wait, "seq_kept=%d" % c._seq_kept,
		"file_kept=%s" % FileAccess.file_exists(String(_cloud_gd.resume_path())), "absent=%s" % c._absent,
		"rejoin=%s" % c._rejoin, "away_hex=" + _json_hex(c._away_ids), "team_hex=" + _json_hex(c.session_team),
		"markers_hex=" + _json_hex(c.markers), "peer_rtt=%d" % c.peer_rtt, "pings=%d" % c._peer_pings.size(),
		"outgoing_hex=" + _json_hex(c._outgoing), "opponent_hex=" + _json_hex(c.opponent), "room=" + String(c._room),
		"aes_size=%d" % c._aes.size(), "mac_size=%d" % c._mac.size(), "multi_after=%s" % c.session_multi,
		"roster_hex=" + _json_hex(c.session_roster), "host_id=" + String(c.session_host_id)])
	c.free()
	_clear_file()
	return line


# ---------------------------------------------------------------- helpers

## A Cloud outside the tree with an id (as _use_key leaves one; no key: nothing here signs): nothing runs, nothing
## goes online.
func _phone() -> Node:
	var c: Node = _cloud_gd.new()
	c.my_id = _id("me")
	return c


func _read_committed(path: String) -> void:
	for line in FileAccess.get_file_as_string(path).split("\n"):
		if not line.begins_with("seal\t"):
			continue
		var name := ""
		var b64 := ""
		for p in line.split("\t"):
			if p.begins_with("name="):
				name = p.substr(5)
			elif p.begins_with("packet_b64="):
				b64 = p.substr(11)
		_committed[name] = Marshalls.base64_to_raw(b64)


func _put_file(bytes: PackedByteArray) -> void:
	var f := FileAccess.open(String(_cloud_gd.resume_path()), FileAccess.WRITE)
	f.store_buffer(bytes)
	f.close()


func _clear_file() -> void:
	var path := String(_cloud_gd.resume_path())
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)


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


## A chat line in three scripts and an emoji (as Goldens/Crypto's make_crypto.gd writes one).
static func _unicode() -> String:
	var text := "Wolf Arena " + char(0x2713) + " "
	for code: int in [0x0928, 0x092E, 0x0938, 0x094D, 0x0924, 0x0947]:
		text += char(code)
	return text + " " + char(0x1F43A)


static func _json_hex(v: Variant) -> String:
	return JSON.stringify(v).to_utf8_buffer().hex_encode()


func _self_check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
		printerr("[room_crypto] FAIL " + what)


func _line(fields: Array) -> String:
	return "\t".join(PackedStringArray(fields))
