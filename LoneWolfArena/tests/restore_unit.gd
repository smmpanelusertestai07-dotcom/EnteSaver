extends RefCounted
## Unit tests of RESTORE AFTER A REINSTALL ON THE SAME PHONE (scripts/device_restore.gd and its use in
## scripts/cloud.gd, scripts/server_api.gd; run from tests/run_tests.gd). No network: a fake server
## answers the three restore calls at once, as server/src/restore.js does (one row per look-up id
## and per account; find unsigned, save and forget signed), and keeps what was sent. A "phone" is a
## Cloud with a DeviceRestore on a given id; a reinstall wipes its key and its restore state.
## - the keys: PBKDF2 against RFC vectors and the look-up id against one made outside the game; ids
##   that switch it off (not random, shared, an emulator), and off on a desktop;
## - the copy: exactly FIELDS (never the friends, the history or anything else of the profile),
##   at most BLOB_MAX characters; one cut short, changed anywhere, made on another phone, of another
##   version or with fields it may not have does not open;
## - save after the hello, then a fresh install finds it: the same player ID and name, WELCOME BACK
##   once; the install that came back saves under its own install id (no false "shared");
## - each failure (no copy, a broken copy, another phone's, a newer version, a server error) gives a
##   new key and no crash; a newer game's copy is kept;
## - no answer at all: the new key stays off the server and the relay until a look-up is answered,
##   then becomes the account the copy holds (or goes online when there is none);
## - forget: signed before the key goes, kept until answered (no look-up meanwhile), never signed
##   again, and a "closed" answer to it does not close the account this phone has now; the deleted
##   account's copy may then be replaced;
## - two phones on one id: the second sees the first's copy and files the shared mark instead; no
##   phone on that id restores or saves after it, and the phone with the mark files it again in its
##   next run when the other one's save (in a run it had looked in already) replaced it;
## - nothing secret is printed (the script's only prints are fixed markers).

const GameCode := preload("res://autoload/game.gd")
const ID := "3f9a6c1e2b7d4058"
const OTHER := "a17c09e44b2d6f38"
const DEV_ID := "cb907727fb4f136696b5f8da1b26ccd052cf9c45922405f144cfa064a1e94d6c"       # ID's dev with ROUNDS
const DEV_ID_1000 := "a7424931d4c359a75b23a2e8370919b87b0e77ef1cc5cabd67ea1fc74f22b711"  # .. with 1000 rounds
const ROLE := "restore_unit"          # (Cloud._key_path: this test's own key file)
const STATE := "user://restore_unit_state.json"
const STATE_B := "user://restore_unit_state_b.json"
const OWED := "user://restore_unit_forget.owed"

var t: Node
var rows := {}                 # the fake server's restores: dev -> {"pid", "blob"}
var sent: Array = []           # what reached it: {"path", "body", "id"} ("id": the X-WA-Id header, "" unsigned)
var down := false              # no answer at all (no internet)
var find_err := ""             # an error every find gets ("rate")
var forget_err := ""           # an error every forget gets ("closed")
var api: ServerApi


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	var role := OS.get_environment("LW_NET_ROLE")
	OS.set_environment("LW_NET_ROLE", ROLE)
	var saved_profile: Dictionary = Game.profile.duplicate(true)
	var saved_lan: Lan = Game.lan
	var at := Game.autotest
	Game.autotest = "unit"         # (Game.save_profile writes nothing)
	Game.lan = null
	me.api = ServerApi.new()
	me.api.transport = me._transport
	me._keys()
	me._ids()
	me._copy()
	me._reinstall()
	me._failures()
	me._hold()
	me._forget()
	me._shared()
	me._quiet()
	me.api.free()
	me._wipe()
	Game.profile = saved_profile
	Game.lan = saved_lan
	Game.autotest = at
	OS.set_environment("LW_NET_ROLE", role)


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


# ---------------------------------------------------------------- the fake server and phones

func _transport(req: Dictionary, done: Callable) -> void:
	var h := {}
	for line: String in req.headers as PackedStringArray:
		h[line.get_slice(": ", 0)] = line.substr(line.find(": ") + 2)
	var json := JSON.new()
	var body: Dictionary = json.data if json.parse(String(req.body)) == OK and json.data is Dictionary else {}
	var pid := String(h.get("X-WA-Id", ""))
	sent.append({"path": String(req.path), "body": body, "id": pid})
	if down:
		done.call(0, "")
		return
	match String(req.path):
		DeviceRestore.FIND_PATH:
			if find_err != "":
				done.call(429, JSON.stringify({"ok": false, "err": find_err}))
			elif rows.has(String(body.get("dev", ""))):
				done.call(200, JSON.stringify({"ok": true, "blob": rows[String(body.dev)].blob}))
			else:
				done.call(404, JSON.stringify({"ok": false, "err": "none"}))
		DeviceRestore.SAVE_PATH:
			for dev: String in rows.keys():
				if String(rows[dev].pid) == pid and dev != String(body.dev):
					rows.erase(dev)
			rows[String(body.dev)] = {"pid": pid, "blob": String(body.blob)}
			done.call(200, JSON.stringify({"ok": true}))
		DeviceRestore.FORGET_PATH:
			if forget_err != "":
				done.call(403, JSON.stringify({"ok": false, "err": forget_err}))
				return
			for dev: String in rows.keys():
				if String(rows[dev].pid) == pid:
					rows.erase(dev)
			done.call(200, JSON.stringify({"ok": true}))
		_:
			done.call(404, JSON.stringify({"ok": false, "err": "route"}))


## What an uninstall leaves of the game on the phone: nothing (an owed forget only when `owed` stays).
func _wipe(keep_owed := false) -> void:
	var paths := [Cloud._key_path(), STATE, STATE_B]
	if not keep_owed:
		paths.append(OWED)
	for p: String in paths:
		for f: String in [p, p + ".bak", p + ".tmp"]:
			if FileAccess.file_exists(f):
				DirAccess.remove_absolute(f)


## The game on a phone with this `id` (its key file and restore state as they are now), the profile a
## new install's.
func _phone(id: String, state := STATE) -> Cloud:
	var c := Cloud.new()
	c.restore = DeviceRestore.new(id, api)
	c.restore.state_path = state
	c.restore.owed_path = OWED
	c.restore.lobby_only = false
	c.restore.rounds = 1000
	api.identity = c
	api.hello_ok = false
	api.closed = false
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	return c


## The phone's start until its key is settled (made, or found): whether it is.
func _start(c: Cloud) -> bool:
	c.prepare_identity()
	var t0 := Time.get_ticks_msec()
	while c.my_id == "" and Time.get_ticks_msec() - t0 < 30000:
		OS.delay_msec(4)
		c._tick_identity(0.01)
	return c.my_id != ""


## The lobby a while: n of DeviceRestore's slow ticks (saves, held look-ups, owed forgets), the
## key derivation's thread waited for.
func _lobby(c: Cloud, n := 1) -> void:
	for i in n:
		c._tick_identity(DeviceRestore.TICK_S + 0.01)
		var t0 := Time.get_ticks_msec()
		while c.restore._derive != -1 and Time.get_ticks_msec() - t0 < 10000:
			OS.delay_msec(4)
			c._tick_identity(0.0)


func _paths(of: String) -> int:
	var n := 0
	for s: Dictionary in sent:
		if String(s.path) == of:
			n += 1
	return n


func _done(c: Cloud) -> void:
	if c._keygen != -1:
		WorkerThreadPool.wait_for_task_completion(c._keygen)     # (a key still made for a copy taken first)
		c._keygen = -1
	c.restore.reset()
	c.free()


## Another phone's key file is not this one's: the key file goes, the rest stays.
func _other_phone() -> void:
	for f: String in [Cloud._key_path(), Cloud._key_path() + ".bak"]:
		if FileAccess.file_exists(f):
			DirAccess.remove_absolute(f)


# ---------------------------------------------------------------- the keys

func _keys() -> void:
	var pw := "password".to_utf8_buffer()
	var salt := "salt".to_utf8_buffer()
	_check(DeviceRestore.pbkdf2_sha256(pw, salt, 1).hex_encode() == "120fb6cffcf8b32c43e7225256c4f837a86548c92ccc35480805987cb70be17b"
		and DeviceRestore.pbkdf2_sha256(pw, salt, 2).hex_encode() == "ae4d0c95af6b46d32d0adff928f06dd02a303f8ef3c251dfd6e2d85a95474c43"
		and DeviceRestore.pbkdf2_sha256(pw, salt, 4096).hex_encode() == "c5e478d59288c841aa530db6845c4c8d962893a001ce4e11a4963873aa98134a",
		"restore: PBKDF2-HMAC-SHA256 gives the RFC test vectors")
	var k := DeviceRestore.derive(ID)
	var k2 := DeviceRestore.derive(ID, 1000)
	_check(String(k.dev) == DEV_ID and String(k2.dev) == DEV_ID_1000,
		"restore: the look-up id is HMAC(PBKDF2(SHA-256(label + id)), \"dev\") with %d rounds, as made outside the game" % DeviceRestore.ROUNDS)
	var other := DeviceRestore.derive(OTHER, 1000)
	_check((k2.enc as PackedByteArray).size() == 32 and (k2.mac as PackedByteArray).size() == 32 and k2.enc != k2.mac
		and String(k2.dev) != String(other.dev) and k2.enc != other.enc and not String(k2.dev).contains((k2.enc as PackedByteArray).hex_encode().left(16)),
		"restore: the AES and MAC keys are 32 bytes, unlike each other and the look-up id, and differ per phone")


func _ids() -> void:
	_check(DeviceRestore.plausible_id(ID) and DeviceRestore.plausible_id(OTHER), "restore: a random-looking 16-hex id is taken")
	var bad := ["", "9774d56d682e549c", "0000000000000000", "ffffffffffffffff", "abababababababab", "1234123412341234",
		"0123456789abcdef", "3F9A6C1E2B7D4058", "3f9a6c1e2b7d405", "3f9a6c1e2b7d40581", "3f9a6c1e2b7d405g", "-f9a6c1e2b7d4058"]
	var taken := []
	for id: String in bad:
		if DeviceRestore.plausible_id(id):
			taken.append(id)
	_check(taken.is_empty(), "restore: off for ids that are empty, shared, repeated or not 16 lowercase hex digits (%s)" % str(taken))
	_check(DeviceRestore.looks_emulated("sdk_gphone64_x86_64", "arm64") and DeviceRestore.looks_emulated("Android SDK built for x86", "arm64")
		and DeviceRestore.looks_emulated("Pixel 7", "x86_64") and not DeviceRestore.looks_emulated("SM-A155F", "arm64")
		and not DeviceRestore.looks_emulated("Redmi Note 12", "arm32"), "restore: off on an emulator (its model name or an x86 build)")
	_wipe()
	var here := DeviceRestore.new()
	_check(DeviceRestore.phone_id() == "" and not here.enabled() and not here.holds("x"), "restore: off where the game is not on an Android phone")
	var c := Cloud.new()
	c.prepare_identity()
	_check(c.restore.answer == "off" and _paths(DeviceRestore.FIND_PATH) == 0, "restore: a desktop's first run makes no look-up")
	_done(c)


# ---------------------------------------------------------------- the copy

func _copy() -> void:
	var keys := DeviceRestore.derive(ID, 1000)
	var pem := Crypto.new().generate_rsa(2048).save_to_string(false)
	var p: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	p.merge({"name": "WOLFIE", "bundle": "default", "xp": 4321, "matches": 12, "wins": 7, "kills": 30,
		"friends": {"f": {"name": "FRED"}}, "history": [{"enemy": "X"}], "signature": "hello there", "blocked": [{"id": "b"}]}, true)
	var f := DeviceRestore.fields_of(p, pem, "i1", 1700000000000)
	var keys_of := f.keys()
	keys_of.sort()
	var want := DeviceRestore.FIELDS.duplicate()
	want.sort()
	_check(keys_of == want, "restore: a copy holds exactly the listed fields (%s)" % str(keys_of))
	var blob := DeviceRestore.seal(f, keys)
	var opened := DeviceRestore.open_blob(blob, keys)
	var back: Dictionary = opened.fields
	var back_keys := back.keys()
	back_keys.sort()
	_check(String(opened.err) == "" and back_keys == want and String(back.key) == pem and String(back.name) == "WOLFIE"
		and int(back.xp) == 4321 and int(back.kills) == 30 and int(back.at) == 1700000000000,
		"restore: a copy opens with this phone's keys to the same fields")
	var plain := JSON.stringify(f)
	_check(not plain.contains("FRED") and not plain.contains("hello there") and not plain.contains("enemy") and not plain.contains("blocked"),
		"restore: no friend, history, signature line or blocked player goes into a copy")
	_check(blob.length() <= DeviceRestore.BLOB_MAX and blob.length() > 2000, "restore: a copy fits the server's %d characters (%d)" % [DeviceRestore.BLOB_MAX, blob.length()])
	_check(DeviceRestore.seal(f, keys) != blob, "restore: each copy has its own IV")
	var raw := Marshalls.base64_to_raw(blob)
	var broken := []
	for at_byte: int in [0, 5, 40, raw.size() - 40, raw.size() - 1]:
		var b := raw.duplicate()
		b[at_byte] = b[at_byte] ^ 0x01
		if String(DeviceRestore.open_blob(Marshalls.raw_to_base64(b), keys).err) == "":
			broken.append(at_byte)
	_check(broken.is_empty(), "restore: a copy changed in its version, IV, text or MAC does not open (%s)" % str(broken))
	var cut := Marshalls.raw_to_base64(raw.slice(0, raw.size() - 16))
	_check(String(DeviceRestore.open_blob(cut, keys).err) == "bad" and String(DeviceRestore.open_blob(blob.left(blob.length() - 8), keys).err) == "bad"
		and String(DeviceRestore.open_blob("", keys).err) == "bad" and String(DeviceRestore.open_blob("not base64 at all!!", keys).err) == "bad"
		and String(DeviceRestore.open_blob(blob + "AAAA", keys).err) == "bad" and String(DeviceRestore.open_blob(blob + "\n", keys).err) == "bad",
		"restore: a copy cut short, too long or not base64 does not open")
	_check(String(DeviceRestore.open_blob(blob, DeviceRestore.derive(OTHER, 1000)).err) == "bad", "restore: another phone's keys do not open a copy")
	_check(String(DeviceRestore.open_blob(_with_version(raw, 2, keys), keys).err) == "newer"
		and String(DeviceRestore.open_blob(_with_version(raw, 0, keys), keys).err) == "bad",
		"restore: a newer version's copy is told apart (kept), an unknown older one does not open")
	var extra := f.duplicate()
	extra.friends = {"f": 1}
	var wrong_type := f.duplicate()
	wrong_type.xp = "lots"
	var no_key := f.duplicate()
	no_key.key = "hello"
	var missing := f.duplicate()
	missing.erase("install")
	var refused := []
	for d: Dictionary in [extra, wrong_type, no_key, missing, {"shared": "yes", "at": 1}, {"shared": true}]:
		if String(DeviceRestore.open_blob(DeviceRestore.seal(d, keys), keys).err) == "":
			refused.append(d.keys())
	_check(refused.is_empty(), "restore: a copy whose fields are not exactly the listed ones, of their kinds, does not open (%s)" % str(refused))
	var mark := DeviceRestore.open_blob(DeviceRestore.seal({"shared": true, "at": 5}, keys), keys)
	_check(String(mark.err) == "" and (mark.fields as Dictionary).has("shared"), "restore: the shared mark opens as itself")
	var q: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	q.merge({"xp": 100, "matches": 1, "name": "NEWNAME"}, true)
	var pick := f.duplicate()
	pick.avatar = "nobody_has_this"
	pick.banner = "gold_rush"
	DeviceRestore.apply(pick, q)
	_check(String(q.name) == "WOLFIE" and int(q.xp) == 4421 and int(q.matches) == 13 and int(q.wins) == 7 and String(q.banner) == "gold_rush"
		and String(q.avatar) == String(Game.DEFAULT_PROFILE.avatar) and bool(q.guest_ok) and bool(q.name_set),
		"restore: a copy brings back the name, look and counts (added to this install's), skipping a picture the game does not have")
	var lost_key: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	lost_key.merge({"xp": 4400, "matches": 12, "wins": 7, "kills": 31}, true)
	DeviceRestore.apply(f, lost_key)
	_check(int(lost_key.xp) == 4400 and int(lost_key.matches) == 12 and int(lost_key.wins) == 7 and int(lost_key.kills) == 31
		and String(lost_key.name) == "WOLFIE", "restore: a profile that already holds the copy's progress (its key file lost) does not count it twice")


## A copy re-made with another version byte and a valid MAC (what a newer or an unknown game would file).
func _with_version(raw: PackedByteArray, v: int, keys: Dictionary) -> String:
	var body := raw.slice(0, raw.size() - 32)
	body[0] = v
	body.append_array(Crypto.new().hmac_digest(HashingContext.HASH_SHA256, keys.mac as PackedByteArray, body))
	return Marshalls.raw_to_base64(body)


# ---------------------------------------------------------------- save, reinstall, find

## Install 1 plays and saves; a reinstall finds its copy: the same account.
func _reinstall() -> void:
	_wipe()
	rows.clear()
	sent.clear()
	var a := _phone(ID)
	_check(_start(a) and a.restore.answer == "none" and a.has_identity() and not a.restore.restored,
		"restore: a first run with no copy makes a new key as before")
	var first: Dictionary = sent[0] if not sent.is_empty() else {}
	_check(String(first.get("path", "")) == DeviceRestore.FIND_PATH and String(first.get("id", "x")) == ""
		and String((first.get("body", {}) as Dictionary).get("dev", "")) == DEV_ID_1000 and (first.get("body", {}) as Dictionary).size() == 1,
		"restore: the look-up is unsigned and carries only the look-up id")
	var id := a.my_id
	Game.profile.merge({"name": "WOLFIE", "xp": 2600, "wins": 3, "matches": 5, "kills": 9, "banner": "hive"}, true)
	_lobby(a)
	_check(_paths(DeviceRestore.SAVE_PATH) == 0, "restore: no save before the server's hello answered")
	api.hello_ok = true
	_lobby(a)
	var row: Dictionary = rows.get(DEV_ID_1000, {})
	_check(String(row.get("pid", "")) == id and _paths(DeviceRestore.SAVE_PATH) == 1, "restore: saved after the hello, signed by the account, under the look-up id")
	a.session_multi = true
	Game.profile.xp = 3000
	_lobby(a, 3)
	a.session_multi = false
	_check(_paths(DeviceRestore.SAVE_PATH) == 1, "restore: never saved in a match")
	_lobby(a, 3)
	_check(_paths(DeviceRestore.SAVE_PATH) == 1, "restore: a change waits SAVE_GAP_MS after the last save")
	a.restore._state.at = int(a.restore._state.at) - DeviceRestore.SAVE_GAP_MS - 1000
	_lobby(a)
	_check(_paths(DeviceRestore.SAVE_PATH) == 2, "restore: saved again once the copied fields changed, SAVE_GAP_MS later")
	_lobby(a, 3)
	_check(_paths(DeviceRestore.SAVE_PATH) == 2, "restore: nothing saved while nothing changed")
	_done(a)
	# The reinstall: the key and the state are gone; the server's copy stays.
	_wipe()
	sent.clear()
	var b := _phone(ID)
	_check(_start(b) and b.my_id == id and b.restore.answer == "found" and b.restore.restored and b.restore.notice and b.has_identity(),
		"restore: after a reinstall the same phone gets the same player ID back")
	_check(String(Game.profile.name) == "WOLFIE" and int(Game.profile.xp) == 3000 and int(Game.profile.wins) == 3
		and String(Game.profile.banner) == "hive" and bool(Game.profile.guest_ok), "restore: and its name, look, level and counts")
	var kept := CryptoKey.new()
	_check(FileAccess.file_exists(Cloud._key_path()) and kept.load(Cloud._key_path()) == OK and kept.save_to_string(true) == b.public_key_pem(),
		"restore: the key that came back is kept as a new key would be")
	api.hello_ok = true
	_lobby(b)
	row = rows.get(DEV_ID_1000, {})
	var mine := DeviceRestore.open_blob(String(row.get("blob", "")), DeviceRestore.derive(ID, 1000))
	_check(String(row.get("pid", "")) == id and not bool(b.restore._state.shared) and String((mine.fields as Dictionary).get("install", "")) == String(b.restore._state.install),
		"restore: the install that came back saves its own copy (its own install id; no shared mark)")
	_done(b)


## Every failure gives a new key, with no error and no crash.
func _failures() -> void:
	var keys := DeviceRestore.derive(ID, 1000)
	var pem := Crypto.new().generate_rsa(2048).save_to_string(false)
	var good := DeviceRestore.seal(DeviceRestore.fields_of(Game.DEFAULT_PROFILE, pem, "i0", DeviceRestore._now_ms()), keys)
	var raw := Marshalls.base64_to_raw(good)
	var flipped := raw.duplicate()
	flipped[60] = flipped[60] ^ 0x80
	var cases := {
		"bad": [Marshalls.raw_to_base64(flipped), Marshalls.raw_to_base64(raw.slice(0, 81)),
			DeviceRestore.seal(DeviceRestore.fields_of(Game.DEFAULT_PROFILE, pem, "i0", DeviceRestore._now_ms()), DeviceRestore.derive(OTHER, 1000))],
		"newer": [_with_version(raw, 2, keys)],
		"old": [DeviceRestore.seal(DeviceRestore.fields_of(Game.DEFAULT_PROFILE, pem, "i0", DeviceRestore._now_ms() - DeviceRestore.MAX_AGE_MS - 60000), keys)],
	}
	var odd := []
	for want: String in cases:
		for blob: String in cases[want]:
			_wipe()
			rows = {DEV_ID_1000: {"pid": "someone", "blob": blob}}
			var c := _phone(ID)
			var ok := _start(c)
			var crypto_pk := CryptoKey.new()
			crypto_pk.load_from_string(pem, false)
			if not ok or c.restore.answer != want or c.restore.restored or c.public_key_pem() == crypto_pk.save_to_string(true) \
					or not c.has_identity() or bool(c.restore._state.keep) != (want == "newer"):
				odd.append([want, c.restore.answer])
			_done(c)
	_check(odd.is_empty(), "restore: a copy cut short, changed, made on another phone, too old or of a newer version: a new key, no crash (%s)" % str(odd))
	for err: String in ["rate", "maintenance"]:
		_wipe()
		rows = {DEV_ID_1000: {"pid": "someone", "blob": good}}
		find_err = err
		var c := _phone(ID)
		_check(_start(c) and c.restore.answer == "error" and c.has_identity() and not bool(c.restore._state.hold),
			"restore: a look-up answered \"%s\": a new key that goes online (it may not replace the copy)" % err)
		find_err = ""
		api.hello_ok = true
		sent.clear()
		_lobby(c, 2)
		_check(String(rows[DEV_ID_1000].pid) == "someone" and bool(c.restore._state.keep) and _paths(DeviceRestore.SAVE_PATH) == 0,
			"restore: that key never replaces the copy it began without (the account this phone had)")
		_done(c)


# ---------------------------------------------------------------- no answer: the key waits

func _hold() -> void:
	_wipe()
	var keys := DeviceRestore.derive(ID, 1000)
	var old := Crypto.new().generate_rsa(2048)
	var p: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	p.merge({"name": "OLDWOLF", "xp": 1000}, true)
	var old_id := old.save_to_string(true).sha256_text().left(32)
	rows = {DEV_ID_1000: {"pid": old_id, "blob": DeviceRestore.seal(DeviceRestore.fields_of(p, old.save_to_string(false), "i9", DeviceRestore._now_ms()), keys)}}
	down = true
	var c := _phone(ID)
	_check(_start(c) and c.restore.answer == "net" and c.my_id != old_id and not c.has_identity() and c.has_key() and c.restore.holds(c.my_id),
		"restore: no answer at all: a new key, kept off the server and the relay until a look-up is answered")
	c._want_lobby = true
	c._connect()
	_check(c._ws == null and c.status == "offline", "restore: a waiting key does not log in to the relay")
	sent.clear()
	api.hello()
	_check(sent.is_empty(), "restore: nor say hello to the game's server")
	Game.profile.xp = 40                          # (played offline meanwhile)
	_lobby(c)
	_check(c.restore.holds(c.my_id) and _paths(DeviceRestore.FIND_PATH) == 1, "restore: it looks again from the lobby, and waits on")
	down = false
	_lobby(c)
	_check(c.restore.holds(c.my_id), "restore: not again before RETRY_MS")
	c.restore._retry_ms = 0
	_lobby(c)
	_check(c.my_id == old_id and c.has_identity() and c.restore.notice and String(Game.profile.name) == "OLDWOLF" and int(Game.profile.xp) == 1040,
		"restore: the answer finds the copy: the waiting key gives way to the account (the offline XP added)")
	_done(c)
	_wipe()
	rows.clear()
	down = true
	var d := _phone(ID)
	_start(d)
	down = false
	d.restore._retry_ms = 0
	_lobby(d)
	_check(d.has_identity() and not d.restore.holds(d.my_id) and String(d.restore._state.was) == "none" and not d.restore.notice,
		"restore: no copy there: the waiting key goes online")
	_done(d)


# ---------------------------------------------------------------- forget

func _forget() -> void:
	_wipe()
	rows.clear()
	var a := _phone(ID)
	_start(a)
	api.hello_ok = true
	_lobby(a)
	var id := a.my_id
	var told := [false, false]
	a.restore.forget(a, func(ok: bool) -> void:
		told[0] = true
		told[1] = ok)
	_check(bool(told[0]) and bool(told[1]) and rows.is_empty() and not FileAccess.file_exists(OWED), "restore: DELETE MY DATA deletes the account's copy on the server")
	a.forget_me()
	a.free()
	_wipe()
	var b := _phone(ID)
	_check(_start(b) and b.my_id != id and b.restore.answer == "none", "restore: a deleted account does not come back")
	_done(b)
	# No answer: the forget is kept, sent first by the next run (no look-up before it), never signed again.
	_wipe()
	rows.clear()
	var c := _phone(ID)
	_start(c)
	api.hello_ok = true
	_lobby(c)
	var cid := c.my_id
	down = true
	told = [false, true]
	c.restore.forget(c, func(ok: bool) -> void:
		told[0] = true
		told[1] = ok)
	_check(bool(told[0]) and not bool(told[1]) and FileAccess.file_exists(OWED) and rows.has(DEV_ID_1000),
		"restore: with no answer the signed forget is kept")
	c.forget_me()
	c.free()
	_wipe(true)                                   # (DELETE MY DATA's erase_files leaves it)
	down = false
	sent.clear()
	var d := _phone(ID)
	_check(_start(d) and d.my_id != cid and d.restore.answer == "owed" and not rows.has(DEV_ID_1000) and not FileAccess.file_exists(OWED)
		and _paths(DeviceRestore.FIND_PATH) == 0 and String(sent[0].id) == cid,
		"restore: the next run sends the kept forget first, as the deleted account, and looks for no copy")
	api.hello_ok = true
	_lobby(d)
	_check(String((rows.get(DEV_ID_1000, {}) as Dictionary).get("pid", "")) == d.my_id, "restore: the new account saves its own copy")
	_done(d)
	# The deleted account's copy may be replaced even when its forget came too late.
	_wipe()
	var keys := DeviceRestore.derive(ID, 1000)
	var gone := Crypto.new().generate_rsa(2048)
	var gone_id := gone.save_to_string(true).sha256_text().left(32)
	rows = {DEV_ID_1000: {"pid": gone_id, "blob": DeviceRestore.seal(DeviceRestore.fields_of(Game.DEFAULT_PROFILE, gone.save_to_string(false), "g", DeviceRestore._now_ms()), keys)}}
	GameCode.write_json(OWED, {"path": DeviceRestore.FORGET_PATH, "headers": ["X-WA-Id: " + gone_id, "X-WA-Ts: 1", "X-WA-Sig: x", "Content-Type: application/json"]})
	down = true
	var e := _phone(ID)
	_start(e)
	down = false
	forget_err = "ts"                             # (answered, but too late to delete it: a newer call of that account came first)
	api.hello_ok = true
	e.restore._owed_ms = 0
	_lobby(e, 2)
	forget_err = ""
	_check(e.restore.answer == "owed" and String(e.restore._state.free_of) == gone_id and String((rows.get(DEV_ID_1000, {}) as Dictionary).get("pid", "")) == e.my_id
		and not bool(e.restore._state.shared), "restore: the copy of the account DELETE MY DATA deleted is replaced (no shared mark)")
	_done(e)
	# A "closed" answer to the kept forget is the deleted account's, not this phone's.
	_wipe()
	GameCode.write_json(OWED, {"path": DeviceRestore.FORGET_PATH, "headers": ["X-WA-Id: old", "X-WA-Ts: 1", "X-WA-Sig: x", "Content-Type: application/json"]})
	forget_err = "closed"
	var f := _phone(ID)
	_start(f)
	forget_err = ""
	_check(not api.closed and f.has_identity() and not FileAccess.file_exists(OWED), "restore: a \"closed\" answer to the kept forget does not close this phone's account")
	_done(f)


# ---------------------------------------------------------------- one id, two phones

func _shared() -> void:
	_wipe()
	rows.clear()
	var p1 := _phone(ID)
	_start(p1)
	_other_phone()
	var p2 := _phone(ID, STATE_B)
	_start(p2)
	api.identity = p1
	api.hello_ok = true
	_lobby(p1)
	var first_id := p1.my_id
	_check(String(rows[DEV_ID_1000].pid) == first_id, "restore: the first phone on the id saves")
	api.identity = p2
	_lobby(p2)
	var row := DeviceRestore.open_blob(String(rows[DEV_ID_1000].blob), DeviceRestore.derive(ID, 1000))
	_check(bool(p2.restore._state.shared) and (row.fields as Dictionary).has("shared") and String(rows[DEV_ID_1000].pid) == p2.my_id,
		"restore: a second phone that finds another account where it saw none files the shared mark instead of its copy")
	var saves := _paths(DeviceRestore.SAVE_PATH)
	var finds := _paths(DeviceRestore.FIND_PATH)
	Game.profile.xp = 777
	p2.restore._state.at = 0
	_lobby(p2, 2)
	_check(_paths(DeviceRestore.SAVE_PATH) == saves and _paths(DeviceRestore.FIND_PATH) == finds, "restore: and never saves there again")
	# The first phone looked in this run already: its next save replaces the mark. The second phone
	# looks once in each of its runs and files the mark again.
	api.identity = p1
	Game.profile.xp = 888
	p1.restore._state.at = int(p1.restore._state.at) - DeviceRestore.SAVE_GAP_MS - 1000
	_lobby(p1)
	_check(String(rows[DEV_ID_1000].pid) == first_id, "restore: (the first phone's next save in that run replaces the mark)")
	api.identity = p2
	p2.restore._checked = false                   # (its next run)
	_lobby(p2, 3)
	row = DeviceRestore.open_blob(String(rows[DEV_ID_1000].blob), DeviceRestore.derive(ID, 1000))
	_check((row.fields as Dictionary).has("shared") and String(rows[DEV_ID_1000].pid) == p2.my_id
		and _paths(DeviceRestore.FIND_PATH) == finds + 1, "restore: the phone with the mark files it again in its next run (one look a run)")
	_lobby(p2, 2)
	p2.restore._checked = false                   # (a run after that: the mark is there)
	saves = _paths(DeviceRestore.SAVE_PATH)
	_lobby(p2, 2)
	_check(_paths(DeviceRestore.FIND_PATH) == finds + 2 and _paths(DeviceRestore.SAVE_PATH) == saves,
		"restore: a run that finds the mark there leaves it")
	api.identity = p1
	p1.restore._checked = false                   # (its next run)
	Game.profile.xp = 999
	p1.restore._state.at = int(p1.restore._state.at) - DeviceRestore.REFRESH_MS
	_lobby(p1)
	_check(bool(p1.restore._state.shared) and _paths(DeviceRestore.SAVE_PATH) == saves, "restore: the first phone reads the mark and stops saving too")
	_done(p1)
	_done(p2)
	_wipe()
	var p3 := _phone(ID)
	_check(_start(p3) and p3.restore.answer == "shared" and p3.my_id != first_id and not p3.restore.restored,
		"restore: a later install on that id restores nobody")
	_done(p3)
	# The same account seen from another install (a phone copied after it was restored): the mark too.
	_wipe()
	rows.clear()
	var a := _phone(ID)
	_start(a)
	api.hello_ok = true
	_lobby(a)
	var a_state: Dictionary = a.restore._state.duplicate()
	_wipe()
	var b := _phone(ID, STATE_B)
	_start(b)                                     # (b is the same account now: the risk the mark limits)
	api.identity = b
	api.hello_ok = true
	_lobby(b)
	api.identity = a
	a.restore._state = a_state
	a.restore._checked = false
	a.restore._state.at = int(a_state.at) - DeviceRestore.REFRESH_MS
	_lobby(a)
	_check(b.my_id == a.my_id and bool(a.restore._state.shared), "restore: this account's copy from an install it did not come from: the shared mark")
	_done(a)
	_done(b)


# ---------------------------------------------------------------- nothing secret printed

func _quiet() -> void:
	var src := FileAccess.get_file_as_string("res://scripts/device_restore.gd")
	var printed := []
	for line in src.split("\n"):
		if line.contains("print(") and not line.strip_edges().begins_with("#"):
			printed.append(line.strip_edges())
	_check(printed == ['print("[LoneWolf] restore ", "on" if device != "" else "off")', 'print("[LoneWolf] restore found")',
		'print("[LoneWolf] restore shared")'] and not src.contains("push_warning") and not src.contains("push_error") and not src.contains("printerr"),
		"restore: nothing it prints or logs carries the id, a key, the look-up id or a copy (%s)" % str(printed))
	var notice := ""
	for s: Array in Login.privacy_sections():
		notice += String(s[0]) + " " + String(s[1]) + " "
	_check(DeviceRestore.FIELDS == ["key", "name", "outfit", "avatar", "banner", "xp", "matches", "wins", "kills", "at", "install"]
		and notice.contains("a restore copy of the key behind your player ID with your name, outfit, profile picture, name card, level and match, win and kill counts")
		and notice.contains("which never leaves the phone: the server cannot read it"),
		"restore: the Privacy Notice lists what a copy holds (a new field needs the notice changed)")
	var days := DeviceRestore.MAX_AGE_MS / (24 * 3600 * 1000)
	_check(days * 24 * 3600 * 1000 == DeviceRestore.MAX_AGE_MS and DeviceRestore.REFRESH_MS < DeviceRestore.MAX_AGE_MS
		and notice.contains("the game renews it while you play online and does not use a copy more than %d days old" % days),
		"restore: the Privacy Notice gives the age after which a copy is not used (%d days)" % days)
	var terms := ""
	for s: Array in Login.terms_sections():
		terms += String(s[0]) + " " + String(s[1]) + " "
	_check(terms.contains("so the game reinstalled on the same phone brings it back") and terms.contains("DELETE MY DATA (Settings, ACCOUNT) deletes that copy too")
		and not terms.contains("kept only on this phone"), "restore: the Terms of Use say a reinstall brings the account back, and DELETE MY DATA deletes the copy")
	_check(SettingsAccount.done_text(true, false).contains("asked to delete the copy that would bring your account back")
		and not SettingsAccount.done_text(true, true).contains("copy"), "restore: DELETE MY DATA says when the server's copy is deleted later")
