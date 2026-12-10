extends SceneTree
## THE SESSION FILE GOLDEN of the Unity port (LoneWolfArena/Unity/Goldens/Relay/session_file.txt; read by the relay
## lane's CloudSessionFileTests): user://match_resume.bin, the file a phone keeps while it is in an online match, as
## scripts/cloud.gd at the Godot pin the port reads (PIN) writes it (its own _save_resume, through note_match: sealed
## with the file's two keys, _resume_keys, from the private PEM text of the golden TEST KEYS of Goldens/Crypto and
## the player id), and what cloud.gd's own load_resume and try_resume make of it, of files sealed with the same keys
## around contents a case changed (cloud.gd's _seal), of packets sealed around a plain text a case wrote (this
## script's _seal_plain: what _seal cannot make) and of files that are no sealed packet at all.
## THE UNITY GAME NEVER ENTERS A MATCH FROM THE FILE (OWNER CHANGE 5 Dec 22:40: online matches go to the match
## server). On a phone the Godot game used, Cloud.SessionFile reads the file the Godot game left as load_resume reads
## it and handles it as try_resume handles one that is too late (the match LEFT in the profile if it was counted,
## the file gone); a file that does not read goes as load_resume's does, after a quarantine copy (PLAN 2.5b). These
## cases hold the C# to Godot's answers for both.
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin), with no relay
## or server address set (the file records relay_url(); nothing here goes online: no Cloud enters the tree):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Relay/make_session_file.gd -- <out folder> [--check]
## <out folder> is LoneWolfArena/Unity/Goldens/Relay (an argument, so no machine path is written anywhere; the keys
## are read from ../Crypto beside it). A sealed file starts with a random IV, so a new run writes new bytes: --check
## writes nothing, takes every case's bytes from the committed file instead, asks cloud.gd again and fails when any
## answer differs from the committed one. Exit code: 0 ok; 1 a key does not load, a self-check failed or (--check)
## a difference; 2 usage.
## WHEN THE PIN MOVES past a change to cloud.gd's session file (RESUME_V, _save_resume's fields, load_resume's
## checks, multi_from_file, try_resume, _record_resume_left) or to NetGroup.roster_from / Game.record_match: set PIN,
## run it, review the diff, and make Cloud.SessionFile.cs follow.
## (The game's classes are loaded at run time: this script is compiled before the autoloads exist, so it cannot name
## Cloud or Game; it waits a frame for the autoloads, which NetGroup.roster_from and _record_resume_left reach.)
##
## session_file.txt: a header ("#" lines), then tab-separated lines of a kind and name=value fields:
##   meta   pin=<the pin>  resume_v=<RESUME_V>  relay=<relay_url(), what _save_resume records>
##   path   role=<LW_NET_ROLE, "" unset>  path=<resume_path()>
##   keys   key=<golden key n>  id=<its player id>  aes=<_resume_keys()[0], hex>  mac=<_resume_keys()[1], hex>
##   load   name=<case>  key=<the reading phone's golden key>  roster=<true: the file's "multi" part reaches
##          NetGroup.roster_from>  file_b64=<the file's bytes>  json_hex=<JSON.stringify of what load_resume gives,
##          as UTF-8 hex; "" for {}>  kept=<the file is still there after it>
##   late   name=<case>  key=<n>  roster=<as load's>  busy=<"": none; "session": in_session; "room": _room set>
##          file_b64=<the file's bytes>  resumed=<try_resume()>  kept=<the file is still there after it>
##          recorded_hex=<JSON.stringify of what Game.record_match was given, UTF-8 hex; "" when nothing>
##          history=<the profile's history[0].result once one was recorded, else "">  matches=<the profile's
##          "matches" after minus before>  in_session=<after>  opponent_hex=<JSON of opponent after, hex>
##          note_hex=<JSON of resume_note after, hex>

const PIN := "19eeff1"
const OUT := "session_file.txt"
const TEST_KEY := "TEST KEY FOR GOLDENS ONLY\n"

var _out := ""
var _check := false
var _fails := 0
var _cloud_gd: GDScript
var _game: Node
var _keys := {}          # golden key n -> CryptoKey
var _ids := {}           # golden key n -> its player id
var _committed := {}     # (--check) "load:<name>" / "late:<name>" -> the committed file bytes


func _initialize() -> void:
	_main.call_deferred()


func _main() -> void:
	await process_frame          # the autoloads are in the tree and ready (Game: roster_from, record_match)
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
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s make_session_file.gd -- <Goldens/Relay folder> [--check]")
		quit(2)
		return
	quit(_run())


func _run() -> int:
	_cloud_gd = load("res://scripts/cloud.gd")
	_game = root.get_node_or_null("Game")
	if _game == null:
		printerr("[session_file] the Game autoload did not load")
		return 1
	for v in ["LW_NET_ROLE", "LW_MQTT_URL"]:
		if OS.get_environment(v) != "":
			printerr("[session_file] %s must not be set for this run" % v)
			return 2
	for n in [1, 2, 3]:
		var key := _key(n)
		if key == null:
			return 1
		_keys[n] = key
		_ids[n] = key.save_to_string(true).sha256_text().left(32)
	if _check and not _read_committed():
		return 1
	var lines := PackedStringArray([
		"# THE SESSION FILE GOLDEN of the Unity port: user://match_resume.bin as scripts/cloud.gd at the Godot pin %s (Godot %s)" \
			% [PIN, Engine.get_version_info().string],
		"# writes it for the golden TEST KEYS of Goldens/Crypto, and what its load_resume and try_resume make of it and of files",
		"# that must not read, made by make_session_file.gd (fields: its header).",
		_line(["meta", "pin=" + PIN, "resume_v=%d" % int(_cloud_gd.RESUME_V), "relay=" + String(_cloud_gd.relay_url())]),
	])
	_clear_file()
	lines.append(_line(["path", "role=", "path=" + String(_cloud_gd.resume_path())]))
	OS.set_environment("LW_NET_ROLE", "host")
	lines.append(_line(["path", "role=host", "path=" + String(_cloud_gd.resume_path())]))
	OS.unset_environment("LW_NET_ROLE")
	for n in [1, 2, 3]:
		var c := _phone(n)
		var k: Array = c._resume_keys()
		lines.append(_line(["keys", "key=%d" % n, "id=" + String(_ids[n]), "aes=" + (k[0] as PackedByteArray).hex_encode(),
			"mac=" + (k[1] as PackedByteArray).hex_encode()]))
		c.free()

	# The three files cloud.gd's own _save_resume writes (through note_match, as the arena's note does).
	var good1 := _pick("load:godot_1v1", _write_1v1())
	var good2 := _pick("load:godot_multi", _write_multi())
	var good3 := _pick("load:godot_rules", _write_rules())
	var k1: Array = _resume_keys(1)
	var k2: Array = _resume_keys(2)
	var base1: Dictionary = _opened(good1, 1)
	var base2: Dictionary = _opened(good2, 2)
	_self_check(not base1.is_empty() and not base2.is_empty() and not _opened(good3, 3).is_empty(), "the written files open")

	# [name, reading key, roster, bytes]
	var cases: Array = [
		["godot_1v1", 1, false, good1],
		["godot_multi", 2, true, good2],
		["godot_rules", 3, false, good3],
		["other_keys", 1, false, good2],                       # key 2's file on key 1's phone: its HMAC
		["cut", 1, false, good1.slice(0, good1.size() - 1)],
		["flipped", 1, false, _flip(good1, 20)],
		["empty", 1, false, PackedByteArray()],
		["one_byte", 1, false, PackedByteArray([1])],
		["version_byte", 1, false, _set_byte(good1, 0, 2)],
	]
	# Contents a case changed, sealed with the file's own keys (_seal: "f" = the sender given, "n" = 0).
	var changed: Array = [
		["f_other", 1, false, base1, func(_d: Dictionary) -> void: pass, _ids[2]],
		["me_other", 1, false, base1, func(d: Dictionary) -> void: d["me"] = _ids[2], ""],
		["v1", 1, false, base1, func(d: Dictionary) -> void: d["v"] = 1, ""],
		["v_text", 1, false, base1, func(d: Dictionary) -> void: d["v"] = "2", ""],
		["v_float", 1, false, base1, func(d: Dictionary) -> void: d["v"] = 2.0, ""],
		["v_missing", 1, false, base1, func(d: Dictionary) -> void: d.erase("v"), ""],
		["room_bad", 1, false, base1, func(d: Dictionary) -> void: d["room"] = "ROOM-1", ""],
		["room_number", 1, false, base1, func(d: Dictionary) -> void: d["room"] = 5, ""],
		["aes_31", 1, false, base1, func(d: Dictionary) -> void: d["aes"] = Marshalls.raw_to_base64(_bytes(31, 3)), ""],
		["aes_not_base64", 1, false, base1, func(d: Dictionary) -> void: d["aes"] = "not base64 at all!", ""],
		["mac_number", 1, false, base1, func(d: Dictionary) -> void: d["mac"] = 7, ""],
		["relay_missing", 1, false, base1, func(d: Dictionary) -> void: d.erase("relay"), ""],
		["opp_no_id", 1, false, base1, func(d: Dictionary) -> void: d["opp"] = {"name": "WOLF"}, ""],
		["opp_id_number", 1, false, base1, func(d: Dictionary) -> void: d["opp"] = {"id": 12}, ""],
		["opp_array", 1, false, base1, func(d: Dictionary) -> void: d["opp"] = [], ""],
		["seq_text", 1, false, base1, func(d: Dictionary) -> void: d["seq"] = "2017", ""],
		["their_missing", 1, false, base1, func(d: Dictionary) -> void: d.erase("their"), ""],
		["t_text", 1, false, base1, func(d: Dictionary) -> void: d["t"] = "now", ""],
		["host_number", 1, false, base1, func(d: Dictionary) -> void: d["host"] = 1, ""],
		["note_array", 1, false, base1, func(d: Dictionary) -> void: d["note"] = [], ""],
		["extra_key", 1, false, base1, func(d: Dictionary) -> void: d["later"] = {"x": [1, 2.5, "y"]}, ""],
		["multi_not_dict", 1, false, base1, func(d: Dictionary) -> void: d["multi"] = [], ""],
		["multi_no_host", 2, false, base2, func(d: Dictionary) -> void: (d["multi"] as Dictionary).erase("host"), ""],
		["multi_size_text", 2, false, base2, func(d: Dictionary) -> void: d["multi"]["size"] = "2", ""],
		["multi_seqs_array", 2, false, base2, func(d: Dictionary) -> void: d["multi"]["seqs"] = [], ""],
		["multi_older", 2, true, base2, func(d: Dictionary) -> void: (d["multi"] as Dictionary).erase("left"), ""],
		["multi_not_me", 2, true, base2, func(d: Dictionary) -> void: _swap_id(d["multi"]["roster"], _ids[2], _id("stranger")), ""],
		["multi_left_host", 2, true, base2, func(d: Dictionary) -> void: d["multi"]["left"] = [d["multi"]["host"]], ""],
		["multi_left_text", 2, true, base2, func(d: Dictionary) -> void: d["multi"]["left"] = "x", ""],
		["multi_seq_stranger", 2, true, base2, func(d: Dictionary) -> void: d["multi"]["seqs"][_id("stranger")] = 3, ""],
		["multi_seq_text", 2, true, base2, func(d: Dictionary) -> void: d["multi"]["seqs"][_ids[2]] = "9", ""],
		["multi_bad_roster", 2, true, base2, func(d: Dictionary) -> void: d["multi"]["roster"] = [d["multi"]["roster"][0]], ""],
	]
	for ch: Array in changed:
		var d: Dictionary = (ch[3] as Dictionary).duplicate(true)
		(ch[4] as Callable).call(d)
		var n: int = ch[1]
		var k: Array = k1 if n == 1 else k2
		var c := _phone(n)
		var sender: String = ch[5] if String(ch[5]) != "" else String(_ids[n])
		var sealed: PackedByteArray = c._seal(d, sender, 0, k[0], k[1])
		c.free()
		cases.append([ch[0], n, ch[2], _pick("load:" + String(ch[0]), sealed)])
	# Packets sealed around a plain text a case wrote (what _seal never makes), with key 1's file keys.
	var plain := [
		["plain_array", "[1,2]", -1],
		["plain_no_f", "{\"n\":0}", -1],
		["plain_n_text", "{\"f\":\"%s\",\"n\":\"7\"}" % _ids[1], -1],
		["plain_not_json", "{\"f\":\"%s\",\"n\":0" % _ids[1], -1],
		["plain_pad_0", JSON.stringify(base1), 0],
		["plain_pad_17", JSON.stringify(base1), 17],
	]
	for p: Array in plain:
		cases.append([p[0], 1, false, _pick("load:" + String(p[0]), _seal_plain(String(p[1]), int(p[2]), k1[0], k1[1]))])
	for cs: Array in cases:
		lines.append(_load_case(String(cs[0]), int(cs[1]), bool(cs[2]), cs[3]))

	# try_resume on a phone that opens the game again: every file here is from a match long over (its "t" is in the
	# past), so too late for it. [name, key, roster, busy, bytes]
	var late: Array = [
		["late_1v1_counted", 1, false, "", good1],
		["late_multi_counted", 2, true, "", good2],
		["late_not_counted", 3, false, "", good3],
		["late_unreadable", 1, false, "", _flip(good1, 20)],
		["late_busy_session", 1, false, "session", good1],
		["late_busy_room", 1, false, "room", good1],
	]
	for l: Array in late:
		lines.append(_late_case(String(l[0]), int(l[1]), bool(l[2]), String(l[3]), _pick("late:" + String(l[0]), l[4])))
	_clear_file()

	var text := "\n".join(lines) + "\n"
	var path := _out.path_join(OUT)
	if _fails > 0:
		printerr("[session_file] %d self-check(s) failed" % _fails)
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
					printerr("[session_file] line %d differs:\n  committed: %s\n  now:       %s" % [i + 1, x.left(300), y.left(300)])
					break
			return 1
		print("[session_file] check ok: %s is what cloud.gd at the pin answers" % OUT)
		return 0
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("[session_file] cannot write " + path)
		return 1
	f.store_string(text)
	f.close()
	print("[session_file] wrote %s (%d lines)" % [OUT, lines.size()])
	return 0


# ---------------------------------------------------------------- the files cloud.gd writes

## A 1 vs 1 this phone (key 1) hosts against key 2's player, counted (its first fight began), round 2 to play.
func _write_1v1() -> PackedByteArray:
	var c := _phone(1)
	c.in_session = true
	c._room = _id("room one")
	c._aes = _bytes(32, 11)
	c._mac = _bytes(32, 47)
	c.opponent = {"id": _ids[2], "name": "WOLF HUNTER", "bundle": "default"}
	c.is_host = true
	c.session_rules = {}
	c._seq = 17
	c._their_seq = 9
	c._in_match_unix = 1796400000.25
	c.note_match(true, 1, 0, "LONE WOLF", 2, "", "lonewolf")
	return _taken(c)


## An all-human DUO (2 VS 2) this phone (key 2) plays in, key 1's player hosting it; one member already left it.
func _write_multi() -> PackedByteArray:
	var c := _phone(2)
	var gone := _id("member gone")
	var mate := _id("teammate")
	c.in_session = true
	c.session_multi = true
	c.session_team = {"size": 2, "coop": false}
	c.session_roster = [
		{"slot": 0, "id": _ids[1], "name": "ALPHA", "bundle": "default", "team": 0},
		{"slot": 1, "id": mate, "name": "BRAVO", "bundle": "default", "team": 0},
		{"slot": 2, "id": _ids[2], "name": "CHARLIE", "bundle": "default", "team": 1},
		{"slot": 3, "id": gone, "name": "DELTA", "bundle": "default", "team": 1},
	]
	c.session_host_id = _ids[1]
	c._multi = {"seq": {_ids[1]: 40, mate: 12, gone: 5}, "left": {gone: true}}
	c._room = _id("room two")
	c._aes = _bytes(32, 5)
	c._mac = _bytes(32, 91)
	c.is_host = false
	c._seq = 230
	c._their_seq = -1
	c._in_match_unix = 1796400123.5
	c.note_match(true, 0, 0, "DUO", 1, "", "duo")
	return _taken(c)


## A custom room's 1 vs 1 (its rules kept) this phone (key 3) joined, not counted yet (no fight began).
func _write_rules() -> PackedByteArray:
	var c := _phone(3)
	c.in_session = true
	c._room = _id("room three")
	c._aes = _bytes(32, 23)
	c._mac = _bytes(32, 29)
	c.opponent = {"id": _ids[1], "name": "PACK LEADER", "bundle": "default"}
	c.is_host = false
	c.session_rules = {"rounds": 3, "time": 90.5, "map": "TRAINING GROUND"}
	c._seq = 0
	c._their_seq = 4
	c._in_match_unix = 1796399000.0
	c.note_match(false, 0, 0, "LONE WOLF", 0, "", "lonewolf")
	return _taken(c)


## The file the phone just wrote (and the phone freed); it stays nowhere.
func _taken(c: Node) -> PackedByteArray:
	var path := String(_cloud_gd.resume_path())
	var b := FileAccess.get_file_as_bytes(path)
	_self_check(b.size() > 49, "note_match wrote the session file")
	c.free()
	_clear_file()
	return b


# ---------------------------------------------------------------- the cases

func _load_case(name: String, n: int, roster: bool, bytes: PackedByteArray) -> String:
	var c := _phone(n)
	_put_file(bytes)
	var d: Dictionary = c.load_resume()
	var kept := FileAccess.file_exists(String(_cloud_gd.resume_path()))
	c.free()
	_clear_file()
	return _line(["load", "name=" + name, "key=%d" % n, "roster=%s" % roster, "file_b64=" + Marshalls.raw_to_base64(bytes),
		"json_hex=" + ("" if d.is_empty() else JSON.stringify(d).to_utf8_buffer().hex_encode()), "kept=%s" % kept])


func _late_case(name: String, n: int, roster: bool, busy: String, bytes: PackedByteArray) -> String:
	var c := _phone(n)
	if busy == "session":
		c.in_session = true
	elif busy == "room":
		c._room = _id("another room")
	_put_file(bytes)
	_game.last_result = {}
	var history: Array = _game.profile.history
	var before := history.size()
	var matches_before := int(_game.profile.matches)
	var resumed: bool = c.try_resume()
	var kept := FileAccess.file_exists(String(_cloud_gd.resume_path()))
	var recorded: Dictionary = _game.last_result
	history = _game.profile.history
	var first := ""
	if history.size() > before:
		_self_check(history.size() == before + 1, name + ": one history entry at most")
		first = String((history[0] as Dictionary).get("result", ""))
	var line := _line(["late", "name=" + name, "key=%d" % n, "roster=%s" % roster, "busy=" + busy,
		"file_b64=" + Marshalls.raw_to_base64(bytes), "resumed=%s" % resumed, "kept=%s" % kept,
		"recorded_hex=" + ("" if recorded.is_empty() else JSON.stringify(recorded).to_utf8_buffer().hex_encode()),
		"history=" + first, "matches=%d" % (int(_game.profile.matches) - matches_before), "in_session=%s" % c.in_session,
		"opponent_hex=" + JSON.stringify(c.opponent).to_utf8_buffer().hex_encode(),
		"note_hex=" + JSON.stringify(c.resume_note).to_utf8_buffer().hex_encode()])
	c.free()
	_clear_file()
	return line


# ---------------------------------------------------------------- helpers

## A Cloud with golden key n as its identity (_use_key), outside the tree: nothing runs, nothing goes online.
func _phone(n: int) -> Node:
	var c: Node = _cloud_gd.new()
	c._use_key(_keys[n])
	return c


func _resume_keys(n: int) -> Array:
	var c := _phone(n)
	var k: Array = c._resume_keys()
	c.free()
	return k


## What the file opens to with key n's file keys ({} when it does not).
func _opened(bytes: PackedByteArray, n: int) -> Dictionary:
	var c := _phone(n)
	var k: Array = c._resume_keys()
	var d: Dictionary = c._unseal(bytes, k[0], k[1])
	c.free()
	return d


## A room packet as _seal makes one, around `text` (padded as _seal pads it, or with every pad byte `pad_byte`), with
## a fixed IV.
func _seal_plain(text: String, pad_byte: int, aes: PackedByteArray, mac: PackedByteArray) -> PackedByteArray:
	var plain := text.to_utf8_buffer()
	var pad := 16 - plain.size() % 16
	for i in pad:
		plain.append(pad if pad_byte < 0 else pad_byte)
	var iv := _bytes(16, 3)
	var ctx := AESContext.new()
	ctx.start(AESContext.MODE_CBC_ENCRYPT, aes, iv)
	var body := PackedByteArray([1])
	body.append_array(iv)
	body.append_array(ctx.update(plain))
	ctx.finish()
	body.append_array(Crypto.new().hmac_digest(HashingContext.HASH_SHA256, mac, body))
	return body


## (--check) The committed bytes of a case, else the ones just made.
func _pick(case_key: String, made: PackedByteArray) -> PackedByteArray:
	if not _check:
		return made
	if not _committed.has(case_key):
		_self_check(false, "the committed file has no case " + case_key)
		return made
	return _committed[case_key]


func _read_committed() -> bool:
	var path := _out.path_join(OUT)
	if not FileAccess.file_exists(path):
		printerr("[session_file] --check: no %s to check" % OUT)
		return false
	for line in FileAccess.get_file_as_string(path).split("\n"):
		if line == "" or line.begins_with("#"):
			continue
		var parts := line.split("\t")
		if parts[0] != "load" and parts[0] != "late":
			continue
		var name := ""
		var b64 := ""
		for p in parts:
			if p.begins_with("name="):
				name = p.substr(5)
			elif p.begins_with("file_b64="):
				b64 = p.substr(9)
		_committed[parts[0] + ":" + name] = Marshalls.base64_to_raw(b64)
	return true


func _put_file(bytes: PackedByteArray) -> void:
	var f := FileAccess.open(String(_cloud_gd.resume_path()), FileAccess.WRITE)
	f.store_buffer(bytes)
	f.close()


func _clear_file() -> void:
	var path := String(_cloud_gd.resume_path())
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)


## n bytes of a fixed pattern (a key, an IV: any fixed bytes do).
func _bytes(n: int, seed_n: int) -> PackedByteArray:
	var b := PackedByteArray()
	b.resize(n)
	for i in n:
		b[i] = (i * 37 + seed_n * 101 + 7) % 256
	return b


func _flip(b: PackedByteArray, at: int) -> PackedByteArray:
	var c := b.duplicate()
	c[at] = c[at] ^ 1
	return c


func _set_byte(b: PackedByteArray, at: int, v: int) -> PackedByteArray:
	var c := b.duplicate()
	c[at] = v
	return c


## A player id (32 of 0-9 a-f, as my_id) from a readable seed.
func _id(seed_text: String) -> String:
	return seed_text.sha256_text().left(32)


## A packed roster ([slot, id, name, bundle, team] rows, NetGroup.pack_roster) with `from`'s id replaced by `to`.
func _swap_id(roster: Array, from: String, to: String) -> void:
	for row: Array in roster:
		if String(row[1]) == from:
			row[1] = to


func _key(n: int) -> CryptoKey:
	var path := _out.path_join("..").path_join("Crypto").path_join("key%d_private.txt" % n)
	var text := FileAccess.get_file_as_string(path)
	if not text.begins_with(TEST_KEY):
		printerr("[session_file] %s does not start with the TEST KEY line" % path.get_file())
		return null
	var key := CryptoKey.new()
	if key.load_from_string(text.substr(TEST_KEY.length())) != OK:
		printerr("[session_file] golden key %d does not load" % n)
		return null
	return key


func _self_check(ok: bool, what: String) -> void:
	if not ok:
		_fails += 1
		printerr("[session_file] FAIL " + what)


func _line(fields: Array) -> String:
	return "\t".join(PackedStringArray(fields))
