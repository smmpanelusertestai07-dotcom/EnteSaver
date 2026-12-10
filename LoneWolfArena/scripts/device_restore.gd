class_name DeviceRestore
extends RefCounted
## RESTORE AFTER A REINSTALL ON THE SAME PHONE (the contract's part D; the server's side is
## server/src/restore.js). A reinstall wipes user://: the key behind the player ID (Cloud._key_path)
## and the profile (autoload/game.gd). This keeps an encrypted copy of the player's PROGRESS on the
## game's server, filed under a look-up id; both the look-up id and the copy's keys come from the
## phone's own id, so the same phone can find and open its copy again after a reinstall, and nothing
## else can read it. The copy never holds the key: a reinstall makes a new key (a new player ID) and
## the new profile takes the copy's name, look, level and counts (WELCOME BACK). The coins stay on
## the server with the old player ID; its recovery code moves them to the new one (RESTORE COINS), as
## before. So a copy that reaches the wrong phone gives away no account, no coins and no DIAMONDS.
## One instance per Cloud (Cloud.restore); only the online service's does anything.
##
## THE KEYS. OS.get_unique_id() is Android's ANDROID_ID. Since Android 8 the phone makes it for each
## app signing key and each user (an HMAC of the signer under a random key the phone keeps per user):
## 16 hex digits that stay the same over an uninstall and a reinstall of this game and change with a
## factory reset. From it (derive):
##   secret = SHA-256(LABEL + id), stretched by PBKDF2-HMAC-SHA256 (ROUNDS rounds, SALT) into `root`;
##   dev = HMAC-SHA256(root, "dev") in hex: the look-up id the server files the copy under;
##   enc = HMAC-SHA256(root, "enc"): the AES-256 key; mac = HMAC-SHA256(root, "mac"): the MAC key.
## None of the three tells the others, the root or the id.
## THE COPY (seal / open_blob), base64, BLOB_MAX characters at most: VERSION, a random IV, AES-256-CBC
## of the JSON of FIELDS and nothing else (the player ID that saved it; the name; the outfit, profile
## picture and name card; XP, which makes the level, and the match, win and kill counts; when it was
## made; a random id of the install that made it), then HMAC-SHA256 over all of that. Encrypt-then-
## MAC: the MAC is checked, in constant time, before anything is decrypted. A copy of version 1 (an
## earlier test build's, which held the key) is never opened: this phone's next save replaces it.
## WHEN. find: only on a run that has no key yet (the first after an install, or after DELETE MY
## DATA), while the new key is made (Cloud._begin_identity); the key is used once that look-up is
## over, and a copy that opens gives the new profile its progress (Cloud._settle_identity, apply: the
## name and the look too while the profile is not made yet) and the player hears WELCOME BACK once.
## save: once the server's hello answered, then when the copied fields change (SAVE_GAP_MS apart at
## least) or REFRESH_MS after the last one; only with the lobby on screen, never in a match. forget:
## DELETE MY DATA (stop, then forget). Any failure (no internet, no copy, a copy that does not open, a
## full phone) leaves the game as it is without this: a new profile, nothing shown. Log markers (no
## id, no key): "restore on" / "restore off", "restore found", "restore shared".
## ONE COPY PER PHONE. The server keeps one copy per look-up id: a save replaces whatever is filed
## there. So before the first save of every run the copy filed there is read back (`check`, judge):
## none, one that does not open or is too old, this account's own, the one this profile took (not
## saved again since), or a copy of an account DELETE MY DATA deleted here (`gone`): saved over. A
## newer game's: kept KEEP_NEWER_MS after it was first seen, then saved over. Another account's copy
## that the first look-up could not see (no answer, or an error: most likely this phone's account
## before the reinstall): its progress joins this profile now (the counts; WELCOME BACK), then this
## account saves over it. Any other account's copy means another phone on the same id: the mark below.
##
## WHO COULD GET WHAT (thought through as an attacker):
## - Nothing in a copy signs in anywhere: no key, no recovery code. Whoever opens one gets a name, a
##   look and counts (what the relay's public player card shows anyway, career on), never a player
##   ID to sign in with, coins, DIAMONDS, friends or chats.
## - Another app on the same phone gets its own id (another signer), hence other keys: it can neither
##   find nor open this game's copy. Before Android 8 all apps got one id, so it is off there
##   (per_app_ids). An app signed with the game's own release key is the owner's.
## - Another phone has another id. Guessing is hopeless: dev is 256 bits, and find answers a dev only
##   when the server holds it, 20 times a day per IP address (server RESTORE_FINDS_PER_IP). Even the
##   right dev's copy is useless without enc and mac, which come from the id, never from dev.
## - The server learns an opaque dev, an opaque copy, when it was saved and which account saved it
##   (the account it knows anyway); never the phone's id. Someone with the whole database would have
##   to try 2^64 ids, each through ROUNDS rounds of PBKDF2, before opening a single copy.
## - A rooted phone can make its id read anything, but reading someone's copy needs THEIR id: secret
##   on their phone, readable there only by this game or by root on that phone (which reads the
##   profile itself). A rooted phone gains nothing it did not have.
## - Someone who gets the phone: a factory reset (what a phone sold or given away normally gets) makes
##   new ids, so nothing comes back. Without a reset, a reinstall brings the progress back (never the
##   account) as it would for its owner: DELETE MY DATA before giving the phone away prevents that
##   (the Privacy Notice says so), and a copy older than MAX_AGE_MS is never taken.
## - Two phones with one id: emulators and phones copied from one image (cloud phones, an emulator's
##   instances) can share the per-user key the ids come from. Off on an emulator (looks_emulated) and
##   on an id that is known to be shared or does not look random (plausible_id). A pair not detected:
##   the first install on the second phone takes the first phone's progress (a name, a look and
##   counts; never its account, which keeps its key on the first phone). Then the look before each
##   run's first save catches the pair (another account's copy where this phone saw none or had
##   saved, or the copy it took saved again since), and the phone files a mark there instead
##   (shared), which every later look-up on that id obeys (no restore, no save). The other phone saves
##   without looking for the rest of a run in which it has looked, which can replace the mark: so a
##   phone with the mark looks once a run (`mark`) and files it again over anything else it finds.
## - A deleted account's progress does not come back: DELETE MY DATA first stops the restore (stop: no
##   look-up or save of the account being deleted goes out any more, those waiting in the server's
##   queue are dropped), then signs FORGET_COPIES forgets for times FORGET_AHEAD_MS (and a second
##   each) after any call signed here so far (the server takes a signed call only when its time is
##   newer than the last one it took: a save signed before the forget that reaches it after the
##   forget is refused), and keeps them (OWED_PATH, which erase_files leaves) with the deleted
##   account's id until the server answers: only "deleted", "no such account" or "closed" count (no
##   answer, a server error or its rate limit: asked again, the next copy when the time of one was
##   taken). No look-up is made while one is owed, and a copy of an account deleted here (`gone`) is
##   never taken: the next account saves over it, and once it has, the kept forgets go. (Deleted with
##   no internet and then uninstalled before the game was online again, the kept forgets go with the
##   app and the copy stays on the server: a reinstall on this phone within MAX_AGE_MS of the copy's
##   last save brings that progress back, under a new player ID. DELETE MY DATA's notice says the
##   server is asked again the next time the game is online.)
## - Nothing secret is logged or shown: not the id, not dev, not the keys, not the copy.

const GameCode := preload("res://autoload/game.gd")      # (its static save helpers and limits)

const VERSION := 2                         # (1: an earlier test build's copy, which held the key: never opened)
const FIND_PATH := "/v1/restore/find"
const SAVE_PATH := "/v1/restore/save"
const FORGET_PATH := "/v1/restore/forget"
const BLOB_MAX := 8192                     # characters of base64 (the server's RESTORE_BLOB_MAX)
const LABEL := "wolf-arena/device-id/v1|"
const SALT := "wolf-arena/restore/v1"
const ROUNDS := 100000                     # PBKDF2 rounds: about 0.1 s on a desktop core, ~1 s on an old phone (a worker thread)
const SAVE_GAP_MS := 5 * 60 * 1000         # saves at least this far apart
const REFRESH_MS := 7 * 24 * 3600 * 1000   # saved again after this long even with nothing changed ..
const MAX_AGE_MS := 60 * 24 * 3600 * 1000  # .. since a copy older than this is never taken
const KEEP_NEWER_MS := 30 * 24 * 3600 * 1000     # a newer game's copy is kept this long after it was first seen
const SAVE_RETRY_MS := 10 * 60 * 1000      # a save (or the look before it) that failed: again this much later
const OWED_RETRY_MS := 60 * 1000           # an owed forget with no answer, or refused for now: again this much later
const FORGET_COPIES := 6                   # forgets DELETE MY DATA signs, each a second after the one before ..
const FORGET_AHEAD_MS := 2 * 60 * 1000     # .. the first this far after the newest call signed here
const GONE_MAX := 4                        # deleted accounts kept in OWED_PATH (the newest)
const TICK_S := 2.0                        # how often tick looks at what is due
const STATE_PATH := "user://restore_state.json"
const OWED_PATH := "user://restore_forget.owed"     # (not a save extension: DELETE MY DATA's erase_files leaves it)
## Everything a copy holds (the Privacy Notice lists it: tests/restore_unit.gd checks that).
const FIELDS := ["id", "name", "outfit", "avatar", "banner", "xp", "matches", "wins", "kills", "at", "install"]
const COUNTS := {"xp": "xp", "matches": "matches", "wins": "wins", "kills": "kills"}     # copy field -> profile key
## The mark filed under an id two phones share (it holds nothing else).
const SHARED_FIELDS := ["shared", "at"]
## Ids that many phones report (an old emulator's, test values).
const GENERIC_IDS := ["9774d56d682e549c", "0123456789abcdef", "1234567890abcdef", "fedcba9876543210", "abcdef0123456789"]
## Words in an emulator's model name (Build.MODEL).
const EMULATOR_MODELS := ["sdk_gphone", "android sdk built for", "google_sdk", "emulator", "genymotion", "vbox"]
## First look-up answers that could not see what was filed: another account's copy found before
## this key saved is then most likely this phone's account before the reinstall (judge: "take").
const TAKE_LATER := ["net", "error"]
## A forget's answers after which its copy is gone or can never be found: deleted (""), no such
## account ("hello": deleted with it), closed (a recovery deletes its copy), no restore there ("route").
const FORGET_DONE := ["", "hello", "closed", "route"]

## The phone's id ("?" until it is asked: phone_id; "" = off here). Tests give their own.
var device := "?"
## Where the calls go (null: the Server autoload).
var server: ServerApi = null
var state_path := STATE_PATH
var owed_path := OWED_PATH
var rounds := ROUNDS
## Saves only with the lobby on screen (tests that have no lobby turn it off).
var lobby_only := true
## How this run's first look-up ended: "" (none yet), "off", "owed", "found", "gone" (a copy of an
## account deleted here), "shared", "newer", "old", "bad", "none", "net" (no answer), "error" (any
## other answer).
var answer := ""
var restored := false          # this run's profile took a copy's progress
var notice := false            # WELCOME BACK still to be said (the login or the lobby, once)

var _cloud: Cloud = null
var _keys := {}                # {"dev", "enc", "mac"} once derived
var _derive := -1
var _derive_out: Array = []
var _want := ""                # what waits for the keys: "find", "check", "mark", "save", "shared"
var _busy := false             # a find or a save is out
var _owed_busy := false
var _looking := false          # this run's first look-up is not over
var _found := {}               # the copy that look-up opened (its fields)
var _state := {}               # what this phone keeps about its copy (STATE_PATH), for _state.id
var _checked := false          # this run's look before the first save is done ..
var _waits := false            # .. and it keeps a newer game's copy there for this run (no save)
var _stopped := false          # DELETE MY DATA began: nothing more of this account goes out (stop)
var _t := 0.0
var _retry_ms := 0             # nothing more before this (Time.get_ticks_msec)
var _owed_ms := 0
var _owed := {}                # OWED_PATH as this run knows it ({"copies", "gone"}; {} until read: _owed_now)
var _gone: Array = []          # accounts DELETE MY DATA deleted in this run (more in OWED_PATH: gone_ids)
var _gen := 0                  # stop() and reset() make the answers of calls already out stale


func _init(id := "?", api: ServerApi = null) -> void:
	device = id
	server = api


## The game is closing (its Cloud goes): the keys still being derived on the worker thread are
## waited for, so that no job of this script is still running as the engine shuts down. (The job
## holds this object while it runs: the wait has to come from its owner, Cloud._notification.)
func end_jobs() -> void:
	if _derive != -1:
		WorkerThreadPool.wait_for_task_completion(_derive)
		_derive = -1


# ---------------------------------------------------------------- the phone

## The id this phone's copy is made from, "" where the restore is off: Android 8 or newer (an id per
## app signer), an id that looks random, not an emulator.
static func phone_id() -> String:
	if OS.get_name() != "Android":
		return ""
	var id := OS.get_unique_id().strip_edges().to_lower()
	if not plausible_id(id) or looks_emulated(OS.get_model_name(), Engine.get_architecture_name()) or not per_app_ids():
		return ""
	return id


## Whether `id` looks like a per-app ANDROID_ID: 16 lowercase hex digits, not a value many phones
## share, not one digit or a short run of digits repeated.
static func plausible_id(id: String) -> bool:
	if id.length() != 16 or id in GENERIC_IDS:
		return false
	for ch in id:
		if not ch in "0123456789abcdef":
			return false
	for n in [1, 2, 4, 8]:
		if id == id.left(n).repeat(16 / n):
			return false
	return true


## Whether the model name or the engine's processor says emulator (the game ships ARM code for
## phones; an x86 build is the CI emulator's).
static func looks_emulated(model: String, arch: String) -> bool:
	if arch.begins_with("x86"):
		return true
	var m := model.to_lower()
	for word: String in EMULATOR_MODELS:
		if m.contains(word):
			return true
	return false


## Whether the phone gives each app signer its own id: Android 8 (API 26) or newer, told by a
## method that came with it (PackageManager.canRequestPackageInstalls), as Guard tells Android 9.
static func per_app_ids() -> bool:
	if not Engine.has_singleton("AndroidRuntime"):
		return false
	var ctx: Variant = Engine.get_singleton("AndroidRuntime").call("getApplicationContext")
	if not ctx is JavaObject:
		return false
	var pm: Variant = (ctx as JavaObject).call("getPackageManager")
	return pm is JavaObject and (pm as JavaObject).has_java_method("canRequestPackageInstalls")


## Whether the restore is on (asks the phone once).
func enabled() -> bool:
	if device == "?":
		device = phone_id()
		if OS.get_name() == "Android":
			print("[LoneWolf] restore ", "on" if device != "" else "off")
	return device != ""


# ---------------------------------------------------------------- keys and the copy

## PBKDF2-HMAC-SHA256 with a 32-byte result (RFC 8018), the XOR of the rounds kept in four 64-bit
## words.
static func pbkdf2_sha256(pw: PackedByteArray, salt: PackedByteArray, iters: int) -> PackedByteArray:
	var c := Crypto.new()
	var block := salt.duplicate()
	block.append_array(PackedByteArray([0, 0, 0, 1]))
	var u := c.hmac_digest(HashingContext.HASH_SHA256, pw, block)
	var t0 := u.decode_u64(0)
	var t1 := u.decode_u64(8)
	var t2 := u.decode_u64(16)
	var t3 := u.decode_u64(24)
	for i in iters - 1:
		u = c.hmac_digest(HashingContext.HASH_SHA256, pw, u)
		t0 ^= u.decode_u64(0)
		t1 ^= u.decode_u64(8)
		t2 ^= u.decode_u64(16)
		t3 ^= u.decode_u64(24)
	var out := PackedByteArray()
	out.resize(32)
	out.encode_u64(0, t0)
	out.encode_u64(8, t1)
	out.encode_u64(16, t2)
	out.encode_u64(24, t3)
	return out


## The look-up id and the two keys this phone's copy is filed, encrypted and signed with.
static func derive(id: String, iters := ROUNDS) -> Dictionary:
	var c := Crypto.new()
	var root := pbkdf2_sha256((LABEL + id).sha256_buffer(), SALT.to_utf8_buffer(), iters)
	return {"dev": c.hmac_digest(HashingContext.HASH_SHA256, root, "dev".to_utf8_buffer()).hex_encode(),
		"enc": c.hmac_digest(HashingContext.HASH_SHA256, root, "enc".to_utf8_buffer()),
		"mac": c.hmac_digest(HashingContext.HASH_SHA256, root, "mac".to_utf8_buffer())}


## What a copy of account `id` holds: FIELDS, taken from the profile, with the time and the
## install's id.
static func fields_of(profile: Dictionary, id: String, install: String, now_ms: int) -> Dictionary:
	var f := {"id": id, "name": String(profile.get("name", "")), "outfit": String(profile.get("bundle", "")),
		"avatar": String(profile.get("avatar", "")), "banner": String(profile.get("banner", "")), "at": now_ms,
		"install": install}
	for k: String in COUNTS:
		f[k] = _count(profile.get(COUNTS[k]))
	return f


## What the copy's fields say beyond the account and the time: a save is due when it changes.
static func sum_of(fields: Dictionary) -> String:
	var parts := []
	for k: String in ["name", "outfit", "avatar", "banner", "xp", "matches", "wins", "kills"]:
		parts.append(fields.get(k, ""))
	return JSON.stringify(parts).sha256_text()


## The copy: base64 of VERSION, the IV, the AES-256-CBC of the fields' JSON and the HMAC of those.
static func seal(fields: Dictionary, keys: Dictionary) -> String:
	var plain := JSON.stringify(fields).to_utf8_buffer()
	var pad := 16 - plain.size() % 16
	for i in pad:
		plain.append(pad)
	var c := Crypto.new()
	var iv := c.generate_random_bytes(16)
	var aes := AESContext.new()
	aes.start(AESContext.MODE_CBC_ENCRYPT, keys.enc as PackedByteArray, iv)
	var body := PackedByteArray([VERSION])
	body.append_array(iv)
	body.append_array(aes.update(plain))
	aes.finish()
	body.append_array(c.hmac_digest(HashingContext.HASH_SHA256, keys.mac as PackedByteArray, body))
	return Marshalls.raw_to_base64(body)


## Opens a copy: {"err": "", "fields": {...}} with its fields checked (FIELDS, or the SHARED_FIELDS
## mark), or {"err": "bad"} (not base64, cut short, not made with these keys, not the fields, or of
## an older version) or {"err": "newer"} (a newer game's version). The MAC is checked before
## anything is decrypted.
static func open_blob(blob: String, keys: Dictionary) -> Dictionary:
	var bad := {"err": "bad", "fields": {}}
	if blob.length() < 4 or blob.length() > BLOB_MAX or blob.length() % 4 != 0 or not _b64_rx().search(blob):
		return bad
	var raw := Marshalls.base64_to_raw(blob)
	if raw.size() < 1 + 16 + 16 + 32 or (raw.size() - 49) % 16 != 0:
		return bad
	if raw[0] != VERSION:
		return {"err": "newer", "fields": {}} if raw[0] > VERSION else bad
	var c := Crypto.new()
	var body := raw.slice(0, raw.size() - 32)
	if not c.constant_time_compare(c.hmac_digest(HashingContext.HASH_SHA256, keys.mac as PackedByteArray, body), raw.slice(raw.size() - 32)):
		return bad
	var aes := AESContext.new()
	aes.start(AESContext.MODE_CBC_DECRYPT, keys.enc as PackedByteArray, body.slice(1, 17))
	var plain := aes.update(body.slice(17))
	aes.finish()
	var pad := plain[plain.size() - 1]
	if pad < 1 or pad > 16:
		return bad
	for i in pad:
		if plain[plain.size() - 1 - i] != pad:
			return bad
	var json := JSON.new()
	if json.parse(plain.slice(0, plain.size() - pad).get_string_from_utf8()) != OK or not json.data is Dictionary:
		return bad
	var fields := clean_fields(json.data as Dictionary)
	return {"err": "" if not fields.is_empty() else "bad", "fields": fields}


## A copy's fields as they may be: exactly FIELDS with their types (a player ID, short texts, counts,
## the time, the install's id), or exactly SHARED_FIELDS; {} for anything else.
static func clean_fields(d: Dictionary) -> Dictionary:
	var keys := d.keys()
	keys.sort()
	var shared := SHARED_FIELDS.duplicate()
	shared.sort()
	if keys == shared:
		return {"shared": true, "at": _count(d.at, 1 << 62)} if typeof(d.shared) == TYPE_BOOL and bool(d.shared) and _is_num(d.at) else {}
	var want := FIELDS.duplicate()
	want.sort()
	if keys != want:
		return {}
	for k: String in ["id", "name", "outfit", "avatar", "banner", "install"]:
		if not d[k] is String or String(d[k]).length() > 64:
			return {}
	for k: String in COUNTS:
		if not _is_num(d[k]) or float(d[k]) < 0.0 or float(d[k]) > GameCode.COUNTER_MAX:
			return {}
	if not _is_num(d.at) or not Cloud.is_id_text(String(d.id)):
		return {}
	var out := d.duplicate()
	for k: String in COUNTS:
		out[k] = int(d[k])
	out.at = int(d.at)
	return out


## Takes a copy's progress into `profile`: the counts added to what this install made before the
## copy came (nothing, on a first run), and with `look` (a profile not made yet: the login's) the
## name, the outfit, the profile picture and the name card too (each only when this game knows it).
## A profile whose counts all reach the copy's already holds its progress (counts only grow) and
## keeps its own counts.
static func apply(fields: Dictionary, profile: Dictionary, look := true) -> void:
	if look:
		var n := Game.clean_name(String(fields.get("name", "")))
		if n != "":
			profile.name = n
			profile.name_set = true
		profile.bundle = String(CharacterModel.bundle_info(String(fields.get("outfit", ""))).id)
		if String(fields.get("avatar", "")) in Game.avatar_ids():
			profile.avatar = String(fields.avatar)
		if String(fields.get("banner", "")) in GameCode.BANNERS:
			profile.banner = String(fields.banner)
		profile.guest_ok = true
	var holds_copy := true
	for k: String in COUNTS:
		holds_copy = holds_copy and _count(profile.get(COUNTS[k])) >= _count(fields.get(k))
	for k: String in COUNTS:
		if not holds_copy:
			profile[COUNTS[k]] = mini(_count(profile.get(COUNTS[k])) + _count(fields.get(k)), GameCode.COUNTER_MAX)


## What the look before a run's first save does with another install's copy it found (`c`, opened;
## `st` this account's state, `my_id` its id): "save" over it (this account's own, or the copy this
## profile took, not saved again since), "take" its progress first (another account's copy before
## this key saved here, where the first look-up could not see: no answer, or an error), else
## "shared": another phone on this id (its copy turned up where this phone saw none, or after this
## key saved here, or the copy this profile took was saved again since).
static func judge(c: Dictionary, st: Dictionary, my_id: String) -> String:
	if String(c.get("id", "")) == my_id:
		return "save"
	var took := String(st.get("took", ""))
	if took != "" and String(c.get("install", "")) == took:
		return "save" if int(c.get("at", 0)) <= int(st.get("took_at", 0)) else "shared"
	if int(st.get("at", 0)) <= 0 and took == "" and String(st.get("was", "")) in TAKE_LATER:
		return "take"
	return "shared"


static func _count(v: Variant, top := GameCode.COUNTER_MAX) -> int:
	return clampi(int(v), 0, top) if _is_num(v) else 0


static func _is_num(v: Variant) -> bool:
	return typeof(v) == TYPE_INT or typeof(v) == TYPE_FLOAT


static var _b64: RegEx = null

static func _b64_rx() -> RegEx:
	if _b64 == null:
		_b64 = RegEx.create_from_string("^[A-Za-z0-9+/]+={0,2}\\z")
	return _b64


static func _now_ms() -> int:
	return int(Time.get_unix_time_from_system() * 1000.0)


# ---------------------------------------------------------------- the run

func _api() -> ServerApi:
	return server if server != null else Server


## A first run (no key yet): looks for this phone's copy while Cloud makes the new key; busy() until
## the look-up is over, then take_copy() has what it found. A forget still owed goes first, instead.
func begin_lookup(cloud: Cloud) -> void:
	_cloud = cloud
	_found = {}
	answer = "off"
	if _looking or not enabled():
		return
	if _owes():
		answer = "owed"                  # (a deleted account never comes back: no look-up before its forget went)
		send_owed()
		return
	answer = ""
	_looking = true
	_need("find")


## Whether this run's first look-up is still going (Cloud waits for it before it uses the new key).
func busy() -> bool:
	return _looking


## The copy the look-up opened, once ({} when there is none).
func take_copy() -> Dictionary:
	var f := _found
	_found = {}
	return f


## This phone's account is settled: the new key's `id`, whose profile took the progress of `copy`
## (the copy the look-up opened; {} none). What the look-up said is kept for that key (`was`): the
## look before its first save reads it (judge).
func settled(id: String, copy: Dictionary = {}) -> void:
	if not enabled() or answer == "off":
		return
	_state = _fresh_state(id)
	_state.was = answer
	_state.shared = answer == "shared"
	if answer == "newer":
		_state.keep_at = _now_ms()
	if not copy.is_empty():
		_state.took = String(copy.get("install", ""))
		_state.took_at = int(copy.get("at", 0))
		restored = true
		notice = true
		print("[LoneWolf] restore found")
	_write_state()


## Called every frame by Cloud: the key derivation's end at once, the rest every TICK_S.
func tick(delta: float, cloud: Cloud) -> void:
	if _derive != -1 and not _derive_out.is_empty():
		WorkerThreadPool.wait_for_task_completion(_derive)
		_derive = -1
		_keys = _derive_out[0]
		_derive_out.clear()
		_go()
	_t -= delta
	if _t > 0.0 or device == "":
		return
	_t = TICK_S
	_cloud = cloud
	if _derive != -1 or _looking or not enabled():
		return
	var now := Time.get_ticks_msec()
	if _owes() and now >= _owed_ms and not _owed_busy:
		send_owed()
	if _stopped or _busy or now < _retry_ms or not cloud.has_identity() or (lobby_only and not _lobby_shown(cloud)) \
			or cloud.in_match_now():
		return
	var st := _state_for(cloud.my_id)
	if bool(st.shared):
		if not _checked and _may_save():
			_need("mark")                # (once a run: the mark again where the other phone's save replaced it)
	elif not _waits and _save_due(st):
		_need("save" if _checked else "check")


## Whether a save is due: the server's hello answered for this account, the restore not shared
## here, and the copy never saved, changed (SAVE_GAP_MS after the last) or REFRESH_MS old.
func _save_due(st: Dictionary) -> bool:
	if bool(st.shared) or not _may_save():
		return false
	var at := int(st.at)
	var wall := _now_ms()
	if at <= 0:
		return true
	var f := fields_of(Game.profile, "", "", 0)
	return wall - at >= REFRESH_MS or (sum_of(f) != String(st.sum) and wall - at >= SAVE_GAP_MS)


## Whether this account may file anything: the server's hello answered it, and it is open.
func _may_save() -> bool:
	var api := _api()
	return api.hello_ok and not api.closed and not api.full and _cloud.has_identity()


func _lobby_shown(cloud: Cloud) -> bool:
	return cloud.is_inside_tree() and cloud.get_tree().current_scene is Lobby


## Something needs the keys: now, or once the worker thread made them.
func _need(what: String) -> void:
	_want = what
	if not _keys.is_empty():
		_go()
	elif _derive == -1:
		_derive = WorkerThreadPool.add_task(_derive_job)


func _derive_job() -> void:
	_derive_out.append(derive(device, rounds))     # appended once; read on the main thread


func _go() -> void:
	var what := _want
	_want = ""
	match what:
		"find", "check", "mark":
			_busy = true
			_api().request("POST", FIND_PATH, {"dev": _keys.dev}, _on_find.bind(what, _gen))
		"save":
			_save(false)
		"shared":
			_save(true)


## A find's answer: the first run's look-up, the look before a save, or the look of a phone that
## filed the shared mark.
func _on_find(ok: bool, data: Dictionary, err: String, what: String, gen: int) -> void:
	if gen != _gen:
		return                           # (asked before DELETE MY DATA)
	_busy = false
	var got := _read(ok, data, err)
	var said := String(got.answer)
	if _looking:
		_looking = false
		answer = said
		_found = got.fields if said == "found" else {}
		return
	if _cloud == null or not _cloud.has_identity():
		return
	var st := _state_for(_cloud.my_id)
	if what == "mark":
		match said:
			"shared", "newer":
				_checked = true
			"found", "none", "bad", "old", "gone":
				_checked = true
				_need("shared")              # (the other phone's save replaced it, or nothing is there)
			_:
				_retry_ms = Time.get_ticks_msec() + SAVE_RETRY_MS
		return
	# The look before this run's first save.
	match said:
		"none", "bad", "old", "gone":
			_checked = true
			_need("save")
		"found":
			_checked = true
			match judge(got.fields, st, _cloud.my_id):
				"save":
					_need("save")
				"take":
					_take_late(got.fields, st)
					_need("save")
				_:
					_need("shared")          # (another phone on this id)
		"shared":
			_checked = true
			st.shared = true
			_write_state()
		"newer":
			_checked = true
			if int(st.keep_at) <= 0:
				st.keep_at = _now_ms()
				_write_state()
			if _now_ms() - int(st.keep_at) >= KEEP_NEWER_MS:
				_need("save")
			else:
				_waits = true            # (kept for this run; looked at again in the next)
		_:
			_retry_ms = Time.get_ticks_msec() + SAVE_RETRY_MS


## Another account's copy that the first look-up could not see: its progress joins this profile now
## (the counts; the name and the look stay the player's), WELCOME BACK.
func _take_late(fields: Dictionary, st: Dictionary) -> void:
	apply(fields, Game.profile, false)
	Game.save_profile()
	st.took = String(fields.install)
	st.took_at = int(fields.at)
	_write_state()
	restored = true
	notice = true
	print("[LoneWolf] restore found")
	_cloud.progress_back()


## How a find ended: "found" (a copy that opens), "gone" (one of an account DELETE MY DATA deleted
## here), "shared" (the mark of an id two phones share), "newer" (a newer game's copy), "old" (older
## than MAX_AGE_MS), "bad" (does not open with this phone's keys), "none" (no copy), "net" (no
## answer), "error" (anything else).
func _read(ok: bool, data: Dictionary, err: String) -> Dictionary:
	if not ok:
		return {"answer": "none" if err == "none" else ("net" if err == "net" else "error"), "fields": {}}
	var opened := open_blob(String(data.blob) if data.get("blob") is String else "", _keys)
	if String(opened.err) != "":
		return {"answer": String(opened.err), "fields": {}}
	var fields: Dictionary = opened.fields
	if fields.has("shared"):
		return {"answer": "shared", "fields": {}}
	if _now_ms() - int(fields.at) > MAX_AGE_MS:
		return {"answer": "old", "fields": {}}
	if String(fields.id) in gone_ids():
		return {"answer": "gone", "fields": {}}
	return {"answer": "found", "fields": fields}


## Saves this account's copy (or, shared, the mark that this id is shared, after which nothing more
## is saved here). Once the server took it, no copy of an account deleted here is left under this
## phone's look-up id: the kept forgets go.
func _save(shared: bool) -> void:
	var id := _cloud.my_id
	var st := _state_for(id)
	var f := {"shared": true, "at": _now_ms()} if shared else fields_of(Game.profile, id, String(st.install), _now_ms())
	var blob := seal(f, _keys)
	if shared:
		st.shared = true                 # (whatever the server says: never again here)
		_write_state()
		print("[LoneWolf] restore shared")
	if blob.length() > BLOB_MAX:
		return
	_busy = true
	var gen := _gen
	_api().request("POST", SAVE_PATH, {"dev": _keys.dev, "blob": blob}, func(ok: bool, _data: Dictionary, _err: String) -> void:
		if gen != _gen:
			return
		_busy = false
		if not ok:
			_retry_ms = Time.get_ticks_msec() + SAVE_RETRY_MS
			return
		_drop_owed()
		if shared or _cloud == null or _cloud.my_id != id:
			return
		var now_st := _state_for(id)
		now_st.at = int(f.at)
		now_st.sum = sum_of(f)
		_write_state())


# ---------------------------------------------------------------- DELETE MY DATA

## DELETE MY DATA's start: nothing more of this account goes out (no look-up, no save; those waiting
## in the server's queue are dropped) until reset().
func stop() -> void:
	_stopped = true
	_gen += 1
	_busy = false
	_want = ""
	_api().drop_queued([FIND_PATH, SAVE_PATH])


## DELETE MY DATA, before the key goes: stops the restore, then asks the server to delete this
## account's copy. FORGET_COPIES forgets are signed now, the first for a time FORGET_AHEAD_MS after
## the newest call signed so far (so no save signed before it is taken after it) and each next one a
## second later, and kept (OWED_PATH) with this account's id until the server answers; the first
## goes now. done(told) once: whether the server deleted the copy (or holds none it could give out);
## false when it did not say so (it is asked again later, and the copy is never taken here).
func forget(cloud: Cloud, done: Callable) -> void:
	stop()
	if not enabled() or not cloud.has_identity():
		done.call(true)                  # (no restore here, or no key: nothing filed)
		return
	var id := cloud.my_id
	var base := maxi(Cloud.unix_ms(), _api().last_ts() + 1) + FORGET_AHEAD_MS
	var copies: Array = []
	for k in FORGET_COPIES:
		copies.append(Array(ServerApi.signed_headers(cloud, "POST", FORGET_PATH, JSON.stringify({}), base + k * 1000)))
	var owed := _owed_now()
	var gone: Array = (owed.gone as Array).duplicate()
	gone.erase(id)
	gone.append(id)
	while gone.size() > GONE_MAX:
		gone.pop_front()
	if not _gone.has(id):
		_gone.append(id)
	_write_owed(copies + (owed.copies as Array), gone)     # (this account's first; a full phone: sent all the same, not again later)
	_owed_busy = false                   # (an older account's forget still out: this one queues behind it)
	_send_forget(done)


## Sends the first forget DELETE MY DATA left (OWED_PATH), as it was signed: the key that signed it
## is gone.
func send_owed() -> void:
	_send_forget(Callable())


func _send_forget(done: Callable) -> void:
	var copies: Array = _owed_now().copies
	if _owed_busy or copies.is_empty():
		if done.is_valid():
			done.call(false)
		return
	_owed_busy = true
	var sent: Array = copies[0]
	_api().request_signed(FORGET_PATH, PackedStringArray(sent), func(_ok: bool, _data: Dictionary, err: String) -> void:
		_owed_busy = false
		var next := _forget_answered(sent, err)
		if next == "again":
			_send_forget(done)
		elif done.is_valid():
			done.call(next == "told"))


## What the server's answer to a forget (`sent`: the copy it was) changes, and what comes next:
## "told" (deleted, or nothing there that could be found again: that account's forgets go), "again"
## (its time was not newer than one the server took: the next copy, now), else "later": the server's
## rate limit took its time (the next copy, OWED_RETRY_MS later); refused for good (blocked, a bad
## signature: no more asking; the next account's save replaces the copy); anything else (no answer,
## a server error) the same copy OWED_RETRY_MS later. The account's id stays in `gone` either way.
func _forget_answered(sent: Array, err: String) -> String:
	var who := _signer(sent)
	if who != "" and not _gone.has(who):
		_gone.append(who)
	var owed := _owed_now()
	var copies: Array = (owed.copies as Array).duplicate()
	var gone: Array = (owed.gone as Array).duplicate()
	var next := "later"
	if err in FORGET_DONE:
		copies = copies.filter(func(h: Array) -> bool: return _signer(h) != who)
		gone.erase(who)
		next = "told"
	elif not copies.is_empty() and copies[0] == sent:
		match err:
			"ts":
				copies.pop_front()
				next = "again" if not copies.is_empty() and _signer(copies[0]) == who else "later"
			"slow":
				copies.pop_front()
				_owed_ms = Time.get_ticks_msec() + OWED_RETRY_MS
			"blocked", "sig", "bad":
				copies = copies.filter(func(h: Array) -> bool: return _signer(h) != who)
			_:
				_owed_ms = Time.get_ticks_msec() + OWED_RETRY_MS
	else:
		return "later"                   # (an answer to a copy this phone moved on from, or none kept)
	_write_owed(copies, gone)
	return next


## The account id a signed request's headers name (X-WA-Id), "" when there is none.
static func _signer(headers: Variant) -> String:
	if headers is Array or headers is PackedStringArray:
		for h: Variant in headers:
			if h is String and String(h).begins_with("X-WA-Id: "):
				return String(h).substr(9)
	return ""


## What OWED_PATH holds: {"path", "copies": [the headers of each signed forget], "gone": [deleted
## account ids]}, read once a run (then kept here: a full phone that could not write it still sends
## what it holds); none, or not one this game wrote: no copies, no ids. An earlier build's single
## forget ({"path", "headers"}) reads as one copy of its signer.
func _owed_now() -> Dictionary:
	if _owed.is_empty():
		_owed = read_owed(owed_path)
	return _owed


static func read_owed(path: String) -> Dictionary:
	var d := GameCode.read_json(path)
	if String(d.get("path", "")) != FORGET_PATH:
		return {"copies": [], "gone": []}
	var old: Variant = d.get("headers")
	var raw: Variant = d.get("copies", [old] if old != null else [])
	var copies: Array = []
	if raw is Array:
		for h: Variant in raw as Array:
			if h is Array and (h as Array).size() == 4 and (h as Array).all(func(x: Variant) -> bool: return x is String) \
					and Cloud.is_id_text(_signer(h)):
				copies.append(h)
	var ids: Variant = d.get("gone", [_signer(old)] if old != null else [])
	var gone: Array = []
	if ids is Array:
		for id: Variant in ids as Array:
			if id is String and Cloud.is_id_text(String(id)) and not gone.has(id):
				gone.append(id)
	return {"copies": copies, "gone": gone}


func _write_owed(copies: Array, gone: Array) -> void:
	if copies.is_empty() and gone.is_empty():
		_drop_owed()
		return
	_owed = {"copies": copies, "gone": gone}
	GameCode.write_json(owed_path, {"path": FORGET_PATH, "copies": copies, "gone": gone})


## The accounts DELETE MY DATA deleted here whose copies are never taken: this run's and the ones
## OWED_PATH keeps.
func gone_ids() -> Array:
	var ids := _gone.duplicate()
	for id: Variant in _owed_now().gone as Array:
		if not ids.has(id):
			ids.append(id)
	return ids


## Whether a forget is owed.
func _owes() -> bool:
	return not (_owed_now().copies as Array).is_empty()


func _drop_owed() -> void:
	_owed = {"copies": [], "gone": []}
	for p: String in [owed_path, owed_path + ".bak", owed_path + ".tmp"]:
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(p)


## This run forgets everything it knew (DELETE MY DATA: the files go with erase_files), but for the
## forgets it owes and the accounts deleted in it (never taken back in this run).
func reset() -> void:
	if _derive != -1:
		WorkerThreadPool.wait_for_task_completion(_derive)
		_derive = -1
		_derive_out.clear()
	_gen += 1
	_busy = false
	_owed_busy = false                   # (a forget still queued was dropped with the server's queue: sent again)
	_want = ""
	_looking = false
	_found = {}
	_state = {}
	_checked = false
	_waits = false
	_stopped = false
	_retry_ms = 0
	_owed_ms = 0
	answer = ""
	restored = false
	notice = false


# ---------------------------------------------------------------- the state file

## What this phone keeps about the copy of account `id`: `install` (this install's random id), `was`
## (the first look-up's answer), `shared`, `at` and `sum` (the last save: when, of what), `took` and
## `took_at` (the install and the time of the copy whose progress this profile took), `keep_at`
## (when a newer game's copy was first seen there).
func _fresh_state(id: String) -> Dictionary:
	return {"id": id, "install": Crypto.new().generate_random_bytes(16).hex_encode(), "was": "", "shared": false,
		"at": 0, "sum": "", "took": "", "took_at": 0, "keep_at": 0}


## What this phone keeps about the copy of account `id` (read once; a fresh one for another id;
## the keys of an earlier build that are not kept now are left out).
func _state_for(id: String) -> Dictionary:
	if String(_state.get("id", "")) == id:
		return _state
	var st := GameCode.read_json(state_path)
	var fresh := _fresh_state(id)
	if String(st.get("id", "")) != id:
		_state = fresh
		return _state
	for k: String in fresh:
		if typeof(st.get(k)) == typeof(fresh[k]) or (_is_num(st.get(k)) and _is_num(fresh[k])):
			fresh[k] = st[k]
	for k: String in ["at", "took_at", "keep_at"]:
		fresh[k] = int(fresh[k])
	_state = fresh
	return _state


func _write_state() -> void:
	if not _state.is_empty():
		GameCode.write_json(state_path, _state)
