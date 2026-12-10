extends RefCounted
## Unit tests of RESTORE AFTER A REINSTALL ON THE SAME PHONE (scripts/device_restore.gd and its use in
## scripts/cloud.gd, scripts/server_api.gd, scripts/settings_account.gd; run from tests/run_tests.gd).
## No network: a fake server answers the three restore calls as server/src/restore.js does (one row
## per look-up id and per account; find unsigned, save and forget signed, and, as server/src/auth.js,
## a signed call taken only when its time is newer than the last one the account's calls had: 409
## "ts" else), and keeps what was sent. It can hold the calls (answered later, one by one), give the
## next forgets the answers a test lists, or not answer at all. A "phone" is a Cloud with a
## DeviceRestore on a given id; a reinstall wipes its key and its restore state.
## - the keys: PBKDF2 against RFC vectors and the look-up id against one made outside the game; ids
##   that switch it off (not random, shared, an emulator), and off on a desktop;
## - the copy: exactly FIELDS (never the key, the friends, the history or anything else of the
##   profile), at most BLOB_MAX characters; one cut short, changed anywhere, made on another phone, of
##   another version (the earlier build's, which held a key) or with fields it may not have does not open;
## - save after the hello, then a fresh install finds it: a NEW player ID with the name, look, level
##   and counts, WELCOME BACK once; that install saves its own copy over the one it took;
## - two phones on one id (a review's finding): the second phone's first install gets the first
##   phone's progress at most, never its account: its own key and player ID, nothing signed as the other;
## - each failure (no copy, a broken copy, another phone's, a newer version, a server error) gives a
##   new key that goes online, and no crash; a newer game's copy is kept KEEP_NEWER_MS, then saved over;
## - a first look-up with no answer or an error while another account's copy is there (a finding):
##   the key goes online at once, and the look before its first save adds that copy's progress and
##   saves this account over it (never kept unsaved for good);
## - a first run that quits while its key is still being made and its look-up id derived (a finding):
##   the Cloud waits for both jobs as it goes (one left running crashed the app as it closed);
## - forget (findings): a server error or its rate limit is not "deleted" (the notice says so, the
##   forget is kept, and the same run's new guest makes no look-up and gets nothing back); a save of
##   the account being deleted never follows its forget (one waiting in the queue is dropped, the lobby
##   ticks during DELETE MY DATA's wait send none, and one signed before reaches the server too late);
##   the copies: a time not newer takes the next at once, a rate limit the next later, BLOCKED stops
##   asking; a copy of an account deleted here is never taken; the next account's save replaces it;
## - two phones on one id: the second sees the first's copy and files the shared mark instead; no
##   phone on that id restores or saves after it, and the phone with the mark files it again in its
##   next run when the other one's save (in a run it had looked in already) replaced it;
## - nothing secret is printed (the script's only prints are fixed markers); the notice, the terms
##   and DELETE MY DATA's texts say what it does.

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
var last := {}                 # pid -> the newest X-WA-Ts it took from that account
var sent: Array = []           # what reached it: {"path", "body", "id", "ts"} ("id": X-WA-Id, "" unsigned)
var down := false              # no answer at all (no internet)
var hold := false              # calls wait in `held` until release()
var held: Array = []           # [request, done], as sent
var find_err := ""             # an error every find gets: "rate" (429) or "server" (500)
var forget_answers: Array = [] # the next forgets' answers, in turn: [code, err, whether it takes the time]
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
	me._two_phones()
	me._failures()
	me._late()
	me._quit_mid_jobs()
	me._forget()
	me._forget_errors()
	me._forget_race()
	me._forget_copies()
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
	var r := {"path": String(req.path), "body": body, "id": String(h.get("X-WA-Id", "")), "ts": int(String(h.get("X-WA-Ts", "0")))}
	sent.append(r)
	if down:
		done.call(0, "")
	elif hold:
		held.append([r, done])
	else:
		_serve(r, done)


## Answers the held call `i` now (they wait in the order they were sent).
func _release(i := 0) -> void:
	var item: Array = held[i]
	held.remove_at(i)
	_serve(item[0], item[1])


func _serve(r: Dictionary, done: Callable) -> void:
	var pid := String(r.id)
	var body: Dictionary = r.body
	if pid != "":                                     # (a signed call: its time must be newer, as auth.js take())
		var top := int(last.get(pid, 0))
		if int(r.ts) <= top:
			done.call(409, JSON.stringify({"ok": false, "err": "ts", "last": top}))
			return
		if String(r.path) == DeviceRestore.FORGET_PATH and not forget_answers.is_empty():
			var a: Array = forget_answers.pop_front()
			if bool(a[2]):
				last[pid] = int(r.ts)
			done.call(int(a[0]), JSON.stringify({"ok": false, "err": String(a[1])}))
			return
		last[pid] = int(r.ts)
	match String(r.path):
		DeviceRestore.FIND_PATH:
			if find_err != "":
				done.call(429 if find_err == "rate" else 500, JSON.stringify({"ok": false, "err": find_err}))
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
			for dev: String in rows.keys():
				if String(rows[dev].pid) == pid:
					rows.erase(dev)
			done.call(200, JSON.stringify({"ok": true}))
		_:
			done.call(404, JSON.stringify({"ok": false, "err": "route"}))


## What an uninstall leaves of the game on the phone: nothing (the kept forgets only when `owed` stay).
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


## The phone's start until its key is settled: whether it is.
func _start(c: Cloud) -> bool:
	c.prepare_identity()
	var t0 := Time.get_ticks_msec()
	while c.my_id == "" and Time.get_ticks_msec() - t0 < 30000:
		OS.delay_msec(4)
		c._tick_identity(0.01)
	return c.my_id != ""


## The lobby a while: n of DeviceRestore's slow ticks (saves, looks, owed forgets), the key
## derivation's thread waited for.
func _lobby(c: Cloud, n := 1) -> void:
	for i in n:
		c._tick_identity(DeviceRestore.TICK_S + 0.01)
		var t0 := Time.get_ticks_msec()
		while c.restore._derive != -1 and Time.get_ticks_msec() - t0 < 10000:
			OS.delay_msec(4)
			c._tick_identity(0.0)


func _paths(of: String, since := 0) -> int:
	var n := 0
	for i in range(since, sent.size()):
		if String(sent[i].path) == of:
			n += 1
	return n


func _done(c: Cloud) -> void:
	if c._keygen != -1:
		WorkerThreadPool.wait_for_task_completion(c._keygen)
		c._keygen = -1
	c.restore.reset()
	c.free()


## Another phone's key file is not this one's: the key file goes, the rest stays.
func _other_phone() -> void:
	for f: String in [Cloud._key_path(), Cloud._key_path() + ".bak"]:
		if FileAccess.file_exists(f):
			DirAccess.remove_absolute(f)


## The fields of the copy filed under ID's look-up id ({} none, or one that does not open).
func _row_fields() -> Dictionary:
	var row: Dictionary = rows.get(DEV_ID_1000, {})
	var opened := DeviceRestore.open_blob(String(row.get("blob", "")), DeviceRestore.derive(ID, 1000))
	return opened.fields if String(opened.err) == "" else {}


## A copy of `profile` made by account `id` on install `install`, filed under ID's look-up id.
func _file_copy(id: String, profile: Dictionary, install: String, at := DeviceRestore._now_ms()) -> void:
	rows[DEV_ID_1000] = {"pid": id, "blob": DeviceRestore.seal(DeviceRestore.fields_of(profile, id, install, at), DeviceRestore.derive(ID, 1000))}


static func _rand_id() -> String:
	return Crypto.new().generate_random_bytes(16).hex_encode()


## DELETE MY DATA's part here: the forget (told: [answered, deleted]), then the key and id go.
func _delete(c: Cloud, told: Array) -> void:
	c.restore.forget(c, func(ok: bool) -> void:
		told[0] = true
		told[1] = ok)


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
	_check(DeviceRestore.phone_id() == "" and not here.enabled(), "restore: off where the game is not on an Android phone")
	var c := Cloud.new()
	c.prepare_identity()
	_check(c.restore.answer == "off" and _paths(DeviceRestore.FIND_PATH) == 0, "restore: a desktop's first run makes no look-up")
	_done(c)


# ---------------------------------------------------------------- the copy

func _copy() -> void:
	var keys := DeviceRestore.derive(ID, 1000)
	var pem := Crypto.new().generate_rsa(2048).save_to_string(false)
	var me := _rand_id()
	var p: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	p.merge({"name": "WOLFIE", "bundle": "default", "xp": 4321, "matches": 12, "wins": 7, "kills": 30,
		"friends": {"f": {"name": "FRED"}}, "history": [{"enemy": "X"}], "signature": "hello there", "blocked": [{"id": "b"}]}, true)
	var f := DeviceRestore.fields_of(p, me, "i1", 1700000000000)
	var keys_of := f.keys()
	keys_of.sort()
	var want := DeviceRestore.FIELDS.duplicate()
	want.sort()
	_check(keys_of == want and not DeviceRestore.FIELDS.has("key"), "restore: a copy holds exactly the listed fields, no key (%s)" % str(keys_of))
	var blob := DeviceRestore.seal(f, keys)
	var opened := DeviceRestore.open_blob(blob, keys)
	var back: Dictionary = opened.fields
	var back_keys := back.keys()
	back_keys.sort()
	_check(String(opened.err) == "" and back_keys == want and String(back.id) == me and String(back.name) == "WOLFIE"
		and int(back.xp) == 4321 and int(back.kills) == 30 and int(back.at) == 1700000000000,
		"restore: a copy opens with this phone's keys to the same fields")
	var plain := JSON.stringify(f)
	_check(not plain.contains("FRED") and not plain.contains("hello there") and not plain.contains("enemy") and not plain.contains("blocked")
		and not plain.contains("PRIVATE KEY") and not plain.contains(pem.left(60)),
		"restore: no key, friend, history, signature line or blocked player goes into a copy")
	_check(blob.length() <= DeviceRestore.BLOB_MAX, "restore: a copy fits the server's %d characters (%d)" % [DeviceRestore.BLOB_MAX, blob.length()])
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
	_check(String(DeviceRestore.open_blob(_with_version(raw, DeviceRestore.VERSION + 1, keys), keys).err) == "newer"
		and String(DeviceRestore.open_blob(_with_version(raw, 0, keys), keys).err) == "bad",
		"restore: a newer version's copy is told apart (kept), an unknown older one does not open")
	# The earlier test build's copy (version 1) held the key: it never opens, whatever it holds.
	var v1 := {"key": pem, "name": "WOLFIE", "outfit": "default", "avatar": "", "banner": "", "xp": 1, "matches": 1, "wins": 0,
		"kills": 0, "at": DeviceRestore._now_ms(), "install": "i0"}
	_check(String(DeviceRestore.open_blob(_with_version(Marshalls.base64_to_raw(DeviceRestore.seal(v1, keys)), 1, keys), keys).err) == "bad",
		"restore: a version 1 copy (it held the key) is never opened")
	var extra := f.duplicate()
	extra.friends = {"f": 1}
	var wrong_type := f.duplicate()
	wrong_type.xp = "lots"
	var not_an_id := f.duplicate()
	not_an_id.id = "someone"
	var with_key := f.duplicate()
	with_key.key = pem
	var missing := f.duplicate()
	missing.erase("install")
	var refused := []
	for d: Dictionary in [extra, wrong_type, not_an_id, with_key, missing, {"shared": "yes", "at": 1}, {"shared": true}]:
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
	var made: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	made.merge({"xp": 100, "name": "NEWNAME", "banner": "hive", "guest_ok": true, "name_set": true}, true)
	DeviceRestore.apply(pick, made, false)
	_check(String(made.name) == "NEWNAME" and String(made.banner) == "hive" and int(made.xp) == 4421 and int(made.kills) == 30,
		"restore: without the look (a profile the player made already) only the counts are added")
	var lost_key: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	lost_key.merge({"xp": 4400, "matches": 12, "wins": 7, "kills": 31}, true)
	DeviceRestore.apply(f, lost_key)
	_check(int(lost_key.xp) == 4400 and int(lost_key.matches) == 12 and int(lost_key.wins) == 7 and int(lost_key.kills) == 31
		and String(lost_key.name) == "WOLFIE", "restore: a profile that already holds the copy's progress does not count it twice")


## A copy re-made with another version byte and a valid MAC (what a newer or an unknown game would file).
func _with_version(raw: PackedByteArray, v: int, keys: Dictionary) -> String:
	var body := raw.slice(0, raw.size() - 32)
	body[0] = v
	body.append_array(Crypto.new().hmac_digest(HashingContext.HASH_SHA256, keys.mac as PackedByteArray, body))
	return Marshalls.raw_to_base64(body)


# ---------------------------------------------------------------- save, reinstall, find

## Install 1 plays and saves; a reinstall finds its copy: a new player ID with the old progress.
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
	_check(String(row.get("pid", "")) == id and _paths(DeviceRestore.SAVE_PATH) == 1 and String(_row_fields().get("id", "")) == id,
		"restore: saved after the hello, signed by the account, under the look-up id")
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
	var old_pk := a.public_key_pem()
	_done(a)
	# The reinstall: the key and the state are gone; the server's copy stays.
	_wipe()
	sent.clear()
	var b := _phone(ID)
	_check(_start(b) and b.my_id != id and b.public_key_pem() != old_pk and b.restore.answer == "found" and b.restore.restored
		and b.restore.notice and b.has_identity(), "restore: after a reinstall the same phone gets a new player ID (the copy holds no key)")
	_check(String(Game.profile.name) == "WOLFIE" and int(Game.profile.xp) == 3000 and int(Game.profile.wins) == 3
		and String(Game.profile.banner) == "hive" and bool(Game.profile.guest_ok), "restore: and the old name, look, level and counts")
	var kept := CryptoKey.new()
	_check(FileAccess.file_exists(Cloud._key_path()) and kept.load(Cloud._key_path()) == OK and kept.save_to_string(true) == b.public_key_pem(),
		"restore: the new key is kept as before")
	api.hello_ok = true
	_lobby(b)
	var mine := _row_fields()
	_check(String((rows.get(DEV_ID_1000, {}) as Dictionary).get("pid", "")) == b.my_id and not bool(b.restore._state.shared)
		and String(mine.get("id", "")) == b.my_id and String(mine.get("install", "")) == String(b.restore._state.install) and int(mine.get("xp", 0)) == 3000,
		"restore: the new account saves its own copy over the one it took (no shared mark)")
	_done(b)


## Two phones that report the same id (one image copied): the second phone's first install never
## becomes the first phone's account.
func _two_phones() -> void:
	_wipe()
	rows.clear()
	sent.clear()
	var p1 := _phone(ID)
	_start(p1)
	Game.profile.merge({"name": "FIRSTPHONE", "xp": 9000, "wins": 40, "kills": 120}, true)
	api.hello_ok = true
	_lobby(p1)
	var first_id := p1.my_id
	var first_pk := p1.public_key_pem()
	var copy := _row_fields()
	_check(String((rows.get(DEV_ID_1000, {}) as Dictionary).get("pid", "")) == first_id and not copy.is_empty()
		and not JSON.stringify(copy).contains("PRIVATE KEY"), "restore: the first phone's copy holds no key")
	_other_phone()                                # (the second phone: a fresh install, its own files)
	sent.clear()
	var p2 := _phone(ID, STATE_B)
	_check(_start(p2) and p2.restore.answer == "found" and p2.my_id != first_id and p2.public_key_pem() != first_pk,
		"restore: a second phone on the same id finds the copy but is never the first phone's account (its own key and player ID)")
	api.identity = p2
	api.hello_ok = true
	_lobby(p2)
	var signers := {}
	for s: Dictionary in sent:
		if String(s.id) != "":
			signers[String(s.id)] = true
	_check(signers.keys() == [p2.my_id], "restore: everything it signs is its own account's (%s)" % str(signers.keys()))
	_check(String(Game.profile.name) == "FIRSTPHONE" and int(Game.profile.xp) == 9000,
		"restore: (it takes the first phone's progress: a name, a look and counts, what the public card shows)")
	_done(p1)
	_done(p2)


## Every failure gives a new key that goes online, with no error and no crash.
func _failures() -> void:
	var keys := DeviceRestore.derive(ID, 1000)
	var someone := _rand_id()
	var good := DeviceRestore.seal(DeviceRestore.fields_of(Game.DEFAULT_PROFILE, someone, "i0", DeviceRestore._now_ms()), keys)
	var raw := Marshalls.base64_to_raw(good)
	var flipped := raw.duplicate()
	flipped[60] = flipped[60] ^ 0x80
	var cases := {
		"bad": [Marshalls.raw_to_base64(flipped), Marshalls.raw_to_base64(raw.slice(0, 81)), _with_version(raw, 1, keys),
			DeviceRestore.seal(DeviceRestore.fields_of(Game.DEFAULT_PROFILE, someone, "i0", DeviceRestore._now_ms()), DeviceRestore.derive(OTHER, 1000))],
		"newer": [_with_version(raw, DeviceRestore.VERSION + 1, keys)],
		"old": [DeviceRestore.seal(DeviceRestore.fields_of(Game.DEFAULT_PROFILE, someone, "i0", DeviceRestore._now_ms() - DeviceRestore.MAX_AGE_MS - 60000), keys)],
	}
	var odd := []
	for want: String in cases:
		for blob: String in cases[want]:
			_wipe()
			rows = {DEV_ID_1000: {"pid": someone, "blob": blob}}
			var c := _phone(ID)
			var ok := _start(c)
			if not ok or c.restore.answer != want or c.restore.restored or not c.has_identity() or c.my_id == someone:
				odd.append([want, c.restore.answer])
			elif want != "newer":
				api.hello_ok = true
				_lobby(c)
				if String(rows[DEV_ID_1000].pid) != c.my_id:
					odd.append([want, "not saved over"])
			_done(c)
	_check(odd.is_empty(), "restore: a copy cut short, changed, of version 1, made on another phone or too old: a new key, saved over it (%s)" % str(odd))
	# A newer game's copy: kept KEEP_NEWER_MS after it was first seen, then saved over.
	_wipe()
	rows = {DEV_ID_1000: {"pid": someone, "blob": cases.newer[0]}}
	var n := _phone(ID)
	_start(n)
	api.hello_ok = true
	sent.clear()
	_lobby(n, 3)
	_check(String(rows[DEV_ID_1000].pid) == someone and _paths(DeviceRestore.SAVE_PATH) == 0 and _paths(DeviceRestore.FIND_PATH) == 1,
		"restore: a newer game's copy is kept (one look a run)")
	n.restore._checked = false                    # (a later run, KEEP_NEWER_MS after it was first seen)
	n.restore._waits = false
	n.restore._state.keep_at = int(n.restore._state.keep_at) - DeviceRestore.KEEP_NEWER_MS - 1000
	_lobby(n)
	_check(String(rows[DEV_ID_1000].pid) == n.my_id, "restore: then this account is saved over it (never unsaved for good)")
	_done(n)


# ---------------------------------------------------------------- no answer at first: taken later

## A first look-up with no answer or an error, with the copy of this phone's account before the
## reinstall there: the key goes online at once; the look before its first save adds that progress
## and saves this account over it.
func _late() -> void:
	var before: Dictionary = Game.DEFAULT_PROFILE.duplicate(true)
	before.merge({"name": "OLDWOLF", "xp": 1000, "matches": 8, "wins": 2, "kills": 11, "banner": "gold_rush"}, true)
	for how: String in ["rate", "server", "net"]:
		_wipe()
		rows.clear()
		var old_id := _rand_id()
		_file_copy(old_id, before, "old-install")
		find_err = how if how != "net" else ""
		down = how == "net"
		var c := _phone(ID)
		_check(_start(c) and c.restore.answer == ("net" if how == "net" else "error") and c.has_identity() and c.my_id != old_id
			and String(Game.profile.name) == String(Game.DEFAULT_PROFILE.name),
			"restore: a first look-up answered \"%s\": a new key, online at once, nothing taken yet" % how)
		find_err = ""
		down = false
		Game.profile.merge({"name": "NEWWOLF", "xp": 40, "guest_ok": true, "name_set": true}, true)     # (the login, a match meanwhile)
		api.hello_ok = true
		sent.clear()
		_lobby(c)
		var row := _row_fields()
		_check(c.restore.notice and c.restore.restored and int(Game.profile.xp) == 1040 and int(Game.profile.kills) == 11
			and String(Game.profile.name) == "NEWWOLF" and String(Game.profile.banner) == String(Game.DEFAULT_PROFILE.banner),
			"restore: (%s) the look before the first save adds the old copy's counts (the name and look stay the player's)" % how)
		_check(String(rows[DEV_ID_1000].pid) == c.my_id and String(row.get("id", "")) == c.my_id and int(row.get("xp", 0)) == 1040,
			"restore: (%s) and saves this account over it: backed up, never kept unsaved for good" % how)
		c.restore._checked = false                # (its next run)
		c.restore._state.at = int(c.restore._state.at) - DeviceRestore.REFRESH_MS
		Game.profile.xp = 1100
		var saves := _paths(DeviceRestore.SAVE_PATH)
		_lobby(c)
		_check(not bool(c.restore._state.shared) and _paths(DeviceRestore.SAVE_PATH) == saves + 1 and int(Game.profile.xp) == 1100,
			"restore: (%s) its next run finds its own copy: saved again, nothing counted twice" % how)
		_done(c)
	# The first look-up saw no copy: one that turns up later is another phone's, never taken.
	_wipe()
	rows.clear()
	var d := _phone(ID)
	_start(d)
	_file_copy(_rand_id(), before, "elsewhere")
	api.hello_ok = true
	_lobby(d)
	_check(not d.restore.restored and int(Game.profile.xp) == 0 and bool(d.restore._state.shared),
		"restore: a copy that turns up after a look-up that saw none is not taken (another phone: the shared mark)")
	_done(d)


## QUIT in a first run's first seconds (a finding: the name prompt's QUIT, a tour that stops at once):
## the game closing frees the Cloud while the new key is still being made on a worker thread and the
## look-up id derived on another. The Cloud waits for both jobs as it goes: the key job writes into
## it, and one left running wrote into freed memory (the app crashed as it closed). This phone goes
## the way the game's Cloud goes, with the node that holds it (Game, at the close; a script's own
## free() of a node whose job is running is refused instead), and with no wait of the test's own (_done).
func _quit_mid_jobs() -> void:
	_wipe()
	rows.clear()
	var game := Node.new()                       # (Game: it frees its Cloud as the game closes)
	var c := _phone(ID)
	game.add_child(c)
	c.restore.rounds = DeviceRestore.ROUNDS      # (the phone's own: still deriving when it goes)
	c.prepare_identity()
	var key_out: Array = c._keygen_out
	var keys_out: Array = c.restore._derive_out
	var running := c._keygen != -1 and c.restore._derive != -1 and key_out.is_empty() and keys_out.is_empty()
	game.free()
	_check(running and key_out.size() == 1 and keys_out.size() == 1,
		"restore: a first run that quits while its key is made and its look-up id derived waits for both jobs (%s, %d, %d)"
		% [running, key_out.size(), keys_out.size()])
	_wipe()


# ---------------------------------------------------------------- DELETE MY DATA

func _forget() -> void:
	_wipe()
	rows.clear()
	var a := _phone(ID)
	_start(a)
	api.hello_ok = true
	_lobby(a)
	var id := a.my_id
	var told := [false, false]
	_delete(a, told)
	_check(bool(told[0]) and bool(told[1]) and rows.is_empty() and not FileAccess.file_exists(OWED), "restore: DELETE MY DATA deletes the account's copy on the server")
	a.forget_me()
	a.free()
	_wipe()
	var b := _phone(ID)
	_check(_start(b) and b.my_id != id and b.restore.answer == "none" and not b.restore.restored, "restore: a deleted account's progress does not come back")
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
	_delete(c, told)
	var owed := DeviceRestore.read_owed(OWED)
	_check(bool(told[0]) and not bool(told[1]) and (owed.copies as Array).size() == DeviceRestore.FORGET_COPIES and owed.gone == [cid]
		and rows.has(DEV_ID_1000), "restore: with no answer the signed forgets are kept, with the deleted account's id")
	c.forget_me()
	c.free()
	_wipe(true)                                   # (DELETE MY DATA's erase_files leaves them)
	down = false
	sent.clear()
	var d := _phone(ID)
	_check(_start(d) and d.my_id != cid and d.restore.answer == "owed" and not rows.has(DEV_ID_1000) and not FileAccess.file_exists(OWED)
		and _paths(DeviceRestore.FIND_PATH) == 0 and String(sent[0].id) == cid and int(sent[0].ts) == _ts_of((owed.copies as Array)[0]),
		"restore: the next run sends the kept forget first, as it was signed, and looks for no copy")
	api.hello_ok = true
	_lobby(d)
	_check(String((rows.get(DEV_ID_1000, {}) as Dictionary).get("pid", "")) == d.my_id, "restore: the new account saves its own copy")
	_done(d)
	# An earlier build's kept forget (one signed request) is still sent, as that build wrote it.
	_wipe()
	var gone_id := _rand_id()
	_file_copy(gone_id, Game.DEFAULT_PROFILE, "g")
	GameCode.write_json(OWED, {"path": DeviceRestore.FORGET_PATH, "headers": ["X-WA-Id: " + gone_id, "X-WA-Ts: 5", "X-WA-Sig: x",
		"Content-Type: application/json"]})
	sent.clear()
	var e := _phone(ID)
	_check(_start(e) and e.restore.answer == "owed" and String(sent[0].id) == gone_id and int(sent[0].ts) == 5 and not rows.has(DEV_ID_1000)
		and not FileAccess.file_exists(OWED), "restore: an earlier build's kept forget is sent as it was")
	_done(e)
	# A "closed" answer to the kept forget is the deleted account's, not this phone's.
	_wipe()
	GameCode.write_json(OWED, {"path": DeviceRestore.FORGET_PATH, "copies": [["X-WA-Id: " + _rand_id(), "X-WA-Ts: 1", "X-WA-Sig: x",
		"Content-Type: application/json"]], "gone": []})
	forget_answers = [[403, "closed", false]]
	var f := _phone(ID)
	_start(f)
	forget_answers = []
	_check(not api.closed and f.has_identity() and not FileAccess.file_exists(OWED), "restore: a \"closed\" answer to the kept forget does not close this phone's account")
	_done(f)


## The answer's time of a signed request's headers (X-WA-Ts).
static func _ts_of(headers: Array) -> int:
	for h: Variant in headers:
		if String(h).begins_with("X-WA-Ts: "):
			return int(String(h).substr(9))
	return -1


## A server error or the server's rate limit is not "deleted": the notice says so, the forget is kept,
## and the same run's new guest (PLAY AS GUEST after DELETE MY DATA) gets nothing back.
func _forget_errors() -> void:
	for how: Array in [[500, "server", false], [429, "slow", true], [503, "maintenance", false]]:
		_wipe()
		rows.clear()
		var a := _phone(ID)
		_start(a)
		Game.profile.merge({"name": "DELETEME", "xp": 5000}, true)
		api.hello_ok = true
		_lobby(a)
		var id := a.my_id
		forget_answers = [how]
		var told := [false, true]
		_delete(a, told)
		forget_answers = []
		_check(bool(told[0]) and not bool(told[1]) and rows.has(DEV_ID_1000) and DeviceRestore.read_owed(OWED).gone == [id]
			and SettingsAccount.done_text(true, bool(told[1])).contains("did not confirm that it deleted"),
			"restore: a forget answered %d \"%s\" is not counted as deleted (kept; the notice says so)" % [how[0], how[1]])
		# The same run: the game goes back to the guest login, PLAY AS GUEST.
		a.forget_me()
		Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
		_other_phone()
		var since := sent.size()
		_check(_start(a) and a.my_id != id and a.restore.answer == "owed" and _paths(DeviceRestore.FIND_PATH, since) == 0
			and not a.restore.restored and String(Game.profile.name) != "DELETEME" and int(Game.profile.xp) == 0,
			"restore: (%s) the same run's new guest makes no look-up and gets nothing of the deleted account back" % how[1])
		_check(not rows.has(DEV_ID_1000) and not FileAccess.file_exists(OWED) and String(sent[since].id) == id
			and (how[1] != "slow" or int(sent[since].ts) > int(sent[since - 1].ts)),
			"restore: (%s) it sends the kept forget again first (the next copy after a rate limit): deleted" % how[1])
		_done(a)


## No save of the account being deleted follows its forget.
func _forget_race() -> void:
	# A save waiting in the server's queue (behind a slow call) when DELETE MY DATA starts.
	_wipe()
	rows.clear()
	var a := _phone(ID)
	_start(a)
	api.hello_ok = true
	_lobby(a)
	hold = true
	api.request("GET", "/v1/lobby", null)         # (a lobby poll still out)
	Game.profile.xp = 777
	a.restore._state.at = int(a.restore._state.at) - DeviceRestore.REFRESH_MS
	_lobby(a)                                     # (a save comes due: it waits behind the poll)
	var queued: bool = api._queue.any(func(j: Dictionary) -> bool: return String(j.path) == DeviceRestore.SAVE_PATH)
	var told := [false, false]
	_delete(a, told)
	var gone_at := sent.size()
	while not held.is_empty():
		_release()
	hold = false
	var forget_at := -1
	for i in range(gone_at - 1, sent.size()):
		if forget_at < 0 and i >= 0 and String(sent[i].path) == DeviceRestore.FORGET_PATH:
			forget_at = i
	_check(queued and forget_at >= 0 and _paths(DeviceRestore.SAVE_PATH, forget_at) == 0 and not rows.has(DEV_ID_1000) and bool(told[1]),
		"restore: a save waiting in the queue when DELETE MY DATA starts is dropped, never sent after the forget")
	# The lobby keeps ticking during DELETE MY DATA's wait, with the key still there: nothing is saved.
	var since := sent.size()
	Game.profile.xp = 999
	a.restore._state.at = 1
	_lobby(a, 4)
	_check(_paths(DeviceRestore.SAVE_PATH, since) == 0 and _paths(DeviceRestore.FIND_PATH, since) == 0 and not rows.has(DEV_ID_1000),
		"restore: the lobby's ticks during DELETE MY DATA's wait send no save or look-up")
	_done(a)
	# A save of that account signed after the forget (the key is still there during the wait) that
	# reaches the server after it is refused: the forget's time is FORGET_AHEAD_MS ahead.
	_wipe()
	rows.clear()
	var b := _phone(ID)
	_start(b)
	api.hello_ok = true
	_lobby(b)
	var before := api.last_ts()
	told = [false, false]
	_delete(b, told)
	var forget_ts := int(sent[sent.size() - 1].ts)
	var late_body := JSON.stringify({"dev": DEV_ID_1000, "blob": "AAAA"})
	var late := Array(api.headers_for(b, "POST", DeviceRestore.SAVE_PATH, late_body))
	var answer := [0]
	_serve({"path": DeviceRestore.SAVE_PATH, "body": JSON.parse_string(late_body), "id": b.my_id, "ts": _ts_of(late)},
		func(code: int, _text: String) -> void: answer[0] = code)
	_check(bool(told[1]) and forget_ts >= before + DeviceRestore.FORGET_AHEAD_MS and int(answer[0]) == 409 and not rows.has(DEV_ID_1000),
		"restore: the forget's time is FORGET_AHEAD_MS ahead: a save of that account signed after it that reaches the server after it is refused")
	_done(b)


## The kept forgets: a time not newer takes the next copy at once; BLOCKED, or no copy left, stops
## asking; the deleted account's copy is never taken here, and the next account's save replaces it.
func _forget_copies() -> void:
	_wipe()
	rows.clear()
	var a := _phone(ID)
	_start(a)
	api.hello_ok = true
	_lobby(a)
	forget_answers = [[409, "ts", false], [409, "ts", false]]
	var told := [false, false]
	sent.clear()
	_delete(a, told)
	forget_answers = []
	var ts: Array = []
	for s: Dictionary in sent:
		ts.append(int(s.ts))
	_check(bool(told[1]) and not rows.has(DEV_ID_1000) and ts.size() == 3 and ts[0] < ts[1] and ts[1] < ts[2] and not FileAccess.file_exists(OWED),
		"restore: a forget whose time was not newer moves on to the next copy at once (%s)" % str(ts))
	_done(a)
	for how: Array in [[[403, "blocked", false]], [[409, "ts", false], [409, "ts", false], [409, "ts", false], [409, "ts", false],
			[409, "ts", false], [409, "ts", false]]]:
		_wipe()
		rows.clear()
		var b := _phone(ID)
		_start(b)
		Game.profile.merge({"name": "BLOCKEDONE", "xp": 3333}, true)
		api.hello_ok = true
		_lobby(b)
		var bid := b.my_id
		var what := String(how[0][1]) if how.size() == 1 else "no copy left"
		forget_answers = how.duplicate()
		told = [false, true]
		_delete(b, told)
		forget_answers = []
		var owed := DeviceRestore.read_owed(OWED)
		_check(not bool(told[1]) and (owed.copies as Array).is_empty() and owed.gone == [bid] and rows.has(DEV_ID_1000),
			"restore: (%s) no more asking; the deleted account's id is kept" % what)
		b.forget_me()
		b.free()
		_wipe(true)
		sent.clear()
		var c := _phone(ID)
		_check(_start(c) and c.restore.answer == "gone" and not c.restore.restored and int(Game.profile.xp) == 0 and _paths(DeviceRestore.FORGET_PATH) == 0,
			"restore: (%s) the next install finds that copy but never takes it" % what)
		api.hello_ok = true
		_lobby(c)
		_check(String(rows[DEV_ID_1000].pid) == c.my_id and not bool(c.restore._state.shared) and not FileAccess.file_exists(OWED),
			"restore: (%s) its account saves over it, and the kept id goes" % what)
		_done(c)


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
	_check(bool(p2.restore._state.shared) and (row.fields as Dictionary).has("shared") and String(rows[DEV_ID_1000].pid) == p2.my_id
		and not p2.restore.restored, "restore: a second phone that finds another account where it saw none files the shared mark instead of its copy")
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
		"restore: a later install on that id restores nothing")
	_done(p3)
	# The copy a phone took, saved again by the install that made it: that install is alive (another
	# phone on the id): the mark.
	_wipe()
	rows.clear()
	var a := _phone(ID)
	_start(a)
	api.hello_ok = true
	_lobby(a)
	var a_state: Dictionary = a.restore._state.duplicate()
	_other_phone()
	var b := _phone(ID, STATE_B)
	_start(b)                                     # (b took a's progress: the risk the mark limits)
	api.identity = a
	api.hello_ok = true
	a.restore._state = a_state
	Game.profile.xp = 4444
	a.restore._state.at = int(a_state.at) - DeviceRestore.REFRESH_MS
	_lobby(a)                                     # (a saves again in its run)
	api.identity = b
	api.hello_ok = true
	_lobby(b)
	_check(b.restore.restored and b.my_id != a.my_id and bool(b.restore._state.shared),
		"restore: the copy a phone took, saved again since by the install that made it: the shared mark")
	_done(a)
	_done(b)


# ---------------------------------------------------------------- nothing secret printed, the texts

func _quiet() -> void:
	var src := FileAccess.get_file_as_string("res://scripts/device_restore.gd")
	var printed := []
	for line in src.split("\n"):
		if line.contains("print(") and not line.strip_edges().begins_with("#"):
			printed.append(line.strip_edges())
	_check(printed == ['print("[LoneWolf] restore ", "on" if device != "" else "off")', 'print("[LoneWolf] restore found")',
		'print("[LoneWolf] restore found")', 'print("[LoneWolf] restore shared")'] and not src.contains("push_warning")
		and not src.contains("push_error") and not src.contains("printerr"),
		"restore: nothing it prints or logs carries the id, a key, the look-up id or a copy (%s)" % str(printed))
	var notice := ""
	for s: Array in Login.privacy_sections():
		notice += String(s[0]) + " " + String(s[1]) + " "
	_check(DeviceRestore.FIELDS == ["id", "name", "outfit", "avatar", "banner", "xp", "matches", "wins", "kills", "at", "install"]
		and notice.contains("a restore copy of your name, outfit, profile picture, name card, level and match, win and kill counts with the player ID that made it (never the key behind it)")
		and notice.contains("which never leaves the phone: the server cannot read it")
		and notice.contains("A reinstall gives you a new player ID with that progress; coins move to it only with your recovery code"),
		"restore: the Privacy Notice lists what a copy holds, and that a reinstall gives a new player ID (a new field needs the notice changed)")
	var days := DeviceRestore.MAX_AGE_MS / (24 * 3600 * 1000)
	_check(days * 24 * 3600 * 1000 == DeviceRestore.MAX_AGE_MS and DeviceRestore.REFRESH_MS < DeviceRestore.MAX_AGE_MS
		and notice.contains("the game renews it while you play online and does not use a copy more than %d days old" % days),
		"restore: the Privacy Notice gives the age after which a copy is not used (%d days)" % days)
	var terms := ""
	for s: Array in Login.terms_sections():
		terms += String(s[0]) + " " + String(s[1]) + " "
	_check(terms.contains("so the game reinstalled on the same phone brings it back, under a new player ID")
		and terms.contains("DELETE MY DATA (Settings, ACCOUNT) deletes that copy too") and terms.contains("Your coins move to a new player ID only with the recovery code")
		and not terms.contains("kept only on this phone"), "restore: the Terms of Use say a reinstall brings the progress back (coins: the recovery code), and DELETE MY DATA deletes the copy")
	_check(SettingsAccount.done_text(true, false).contains("did not confirm that it deleted the copy that would bring your progress back")
		and SettingsAccount.done_text(true, false).contains("never takes that copy back on this phone")
		and not SettingsAccount.done_text(true, true).contains("copy"), "restore: DELETE MY DATA says when the server's copy is not deleted yet")
	_check(not Login.GUEST_NOTE_BACK.contains("account") and SettingsAccount.DELETE_TEXT.contains("bring your progress back"),
		"restore: the guest note and DELETE MY DATA speak of the progress, not the account")
