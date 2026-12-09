extends SceneTree
## THE CRYPTO GOLDENS of the Unity port (LoneWolfArena/Unity/Goldens/Crypto; read by the tests of
## WolfArena.Core.Crypto and of the relay lane's Cloud): what Godot 4.7.2's Crypto, CryptoKey, AESContext,
## HashingContext and HMACContext give, and the identity rules of scripts/cloud.gd (_use_key: a player id is
## the SHA-256 of the public key's PEM text; key_text_ok, _sign, sign_text, verify_signed, relay_password),
## at the Godot pin the port reads (PIN). The C# must give the same bytes.
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Crypto/make_crypto.gd -- <out folder> [--check | --new-keys]
## <out folder> is LoneWolfArena/Unity/Goldens/Crypto (an argument, so no machine path is written anywhere).
## The three RSA-2048 keys are TEST KEYS made by Godot for these goldens only (no account ever used them).
## A run reuses the keys in <out folder> (--new-keys makes new ones), so a run at a new pin changes only
## what Godot now gives differently; an RSA ciphertext (its padding is random) is kept while Godot still
## decrypts it to its plaintext. --check writes nothing: it makes everything again and fails on any
## difference. Exit code: 0 ok; 1 a difference, or a Godot result failed this script's own checks; 2 usage.
## WHEN THE PIN MOVES past a change to scripts/cloud.gd, scripts/server_api.gd (signed_text) or
## tests/net_security_unit.gd (_fake), or Godot's version changes: set PIN, run it, review the diff.
## (The game's classes are loaded at run time: this script is compiled before the autoloads exist, so it
## cannot name Cloud or ServerApi.)

const PIN := "19eeff1"
const KEY_HEAD := "TEST KEY FOR GOLDENS ONLY\n"
const CASES := "crypto_cases.txt"
const KEYS := 3
## Key generations tried for the last key: one whose d, dp, dq or qinv is shorter than its full length
## (a DER INTEGER with fewer bytes: about 1 key in 64), so the C# DER codec meets that case too.
const SEARCH_MAX := 800
const INT_NAMES := ["version", "n", "e", "d", "p", "q", "dp", "dq", "qinv"]
const INT_FULL := [1, 256, 3, 256, 128, 128, 128, 128, 128]     # bytes of each value at its full length
const RSA_ALG := "300d06092a864886f70d0101010500"               # AlgorithmIdentifier rsaEncryption, NULL
const TS := 1764950400000       # a fixed time (unix ms) for the texts that carry one
const TS_S := 1764950400        # ... in seconds
const MD5 := HashingContext.HASH_MD5
const SHA1 := HashingContext.HASH_SHA1
const SHA256 := HashingContext.HASH_SHA256
const HASH_NAMES := ["MD5", "SHA-1", "SHA-256"]
const ECB_E := AESContext.MODE_ECB_ENCRYPT
const ECB_D := AESContext.MODE_ECB_DECRYPT
const CBC_E := AESContext.MODE_CBC_ENCRYPT
const CBC_D := AESContext.MODE_CBC_DECRYPT

var _cloud: GDScript            # scripts/cloud.gd (class Cloud)
var _server: GDScript           # scripts/server_api.gd (class ServerApi)
var _out := ""
var _check := false
var _new_keys := false
var _files := {}                # file name -> its text (written, or compared with --check, at the end)
var _lines := PackedStringArray()
var _cases := 0
var _bad := PackedStringArray()     # Godot results that failed this script's own checks
var _old := {}                  # "<kind>|<key>|<name>" -> that case's fields in the last run's file
var _clouds: Array = []         # a Cloud per key (_use_key): its id and public text by cloud.gd's own rule
var _keys: Array[CryptoKey] = []
var _pubs: Array[CryptoKey] = []    # each key loaded from its public text (public only), as others' keys are
var _priv := PackedStringArray()
var _pk := PackedStringArray()
var _crypto := Crypto.new()


func _initialize() -> void:
	var usage := false
	for a in OS.get_cmdline_user_args():
		if a == "--check":
			_check = true
		elif a == "--new-keys":
			_new_keys = true
		elif a.begins_with("--") or _out != "":
			usage = true
		else:
			_out = a
	if usage or _out == "" or not DirAccess.dir_exists_absolute(_out) or (_check and _new_keys):
		printerr("usage: godot --headless --path <worktree>/LoneWolfArena -s make_crypto.gd -- <out folder> [--check | --new-keys]")
		quit(2)
		return
	var code := _run()
	for c: Node in _clouds:
		c.free()
	quit(code)


func _run() -> int:
	_cloud = load("res://scripts/cloud.gd")
	_server = load("res://scripts/server_api.gd")
	_read_old()
	if not _make_keys():
		return 1
	_header()
	_key_cases()
	_load_cases()
	_reload_cases()
	_key_file_cases()
	_text_cases()
	_private_text_cases()
	_der_cases()
	_der_long_cases()
	_sign_cases()
	_verify_cases()
	_verify_signed_cases()
	_encrypt_cases()
	_aes_cases()
	_hash_cases()
	_hmac_cases()
	_other_cases()
	_seal_cases()
	_files[CASES] = "\n".join(_lines) + "\n"
	if not _bad.is_empty():
		for b in _bad:
			printerr("make_crypto: " + b)
		printerr("make_crypto: %d of Godot's results failed this script's checks: nothing written" % _bad.size())
		return 1
	return _compare() if _check else _write()


# ---------------------------------------------------------------- the keys

## The last run's cases (its ciphertexts are kept while Godot still decrypts them).
func _read_old() -> void:
	var path := _out.path_join(CASES)
	if _new_keys or not FileAccess.file_exists(path):
		return
	for line in FileAccess.get_file_as_string(path).split("\n"):
		if line == "" or line.begins_with("#"):
			continue
		var parts := line.split("\t")
		var d := {}
		for i in range(1, parts.size()):
			var at := parts[i].find("=")
			d[parts[i].left(at)] = parts[i].substr(at + 1)
		_old["%s|%s|%s" % [parts[0], d.get("key", ""), d.get("name", "")]] = d


func _make_keys() -> bool:
	for n in range(1, KEYS + 1):
		var name := "key%d_private.txt" % n
		var path := _out.path_join(name)
		var key := CryptoKey.new()
		if not _new_keys and FileAccess.file_exists(path):
			var text := FileAccess.get_file_as_string(path)
			if not text.begins_with(KEY_HEAD) or key.load_from_string(text.trim_prefix(KEY_HEAD)) != OK \
					or key.save_to_string() != text.trim_prefix(KEY_HEAD):
				printerr("make_crypto: %s is not a test key as Godot writes it" % name)
				return false
		elif _check:
			printerr("make_crypto: --check: %s is missing" % name)
			return false
		else:
			key = _new_key(n == KEYS)
		var c: Variant = _cloud.new()
		c._use_key(key)
		_clouds.append(c)
		_keys.append(key)
		_priv.append(key.save_to_string(false))
		_pk.append(String(c._pk_pem))
		var pub := CryptoKey.new()
		if pub.load_from_string(_pk[n - 1], true) != OK:
			_bad.append("key %d: its public text does not load" % n)
		_pubs.append(pub)
	return true


func _new_key(want_short: bool) -> CryptoKey:
	var t0 := Time.get_ticks_msec()
	var key: CryptoKey = null
	for tries in range(1, SEARCH_MAX + 1):
		key = _crypto.generate_rsa(2048)
		if not want_short or _short(key) != "":
			print("make_crypto: a new key (%d tries, %d ms)" % [tries, Time.get_ticks_msec() - t0])
			return key
	print("make_crypto: no key with a short value in %d tries: key %d is an ordinary key" % [SEARCH_MAX, KEYS])
	return key


## The names of a private key's values shorter than their full length, comma-separated ("" for none).
static func _short(key: CryptoKey) -> String:
	var ints := _ints(_der(key.save_to_string(false)))
	var names := PackedStringArray()
	for i in range(3, ints.size()):
		if _mag(ints[i]) < int(INT_FULL[i]):
			names.append(INT_NAMES[i])
	return ",".join(names)


func _header() -> void:
	for line: String in [
		"# CRYPTO GOLDENS of the Unity port, made by make_crypto.gd (in this folder) with Godot 4.7.2 at the pin %s:" % PIN,
		"# what Godot's Crypto, CryptoKey, AESContext, HashingContext and HMACContext give, and scripts/cloud.gd's",
		"# identity rules (_use_key, key_text_ok, _sign, sign_text, verify_signed, relay_password) as at the pin.",
		"# One case a line: its kind, then name=value fields, separated by tabs. *_hex: bytes in lowercase hex (none:",
		"# an empty value); text_hex and *_text_hex: a text as the hex of its UTF-8; err: the Error code Godot",
		"# returned (0 OK, 1 FAILED, ...); length: a text's length in characters (code points, as Godot counts).",
		"# op<n>: the n-th call on one context, in order: start:<mode or hash type>[:<key_hex>][:<iv_hex>]:<err>,",
		"# update:<in_hex>:<out_hex> (AESContext) or update:<in_hex>:<err>, iv:<state_hex>, finish[:<out_hex>].",
		"# saves_public / saves_private: a loaded key's text again, by name (key<n>_public, key<n>_private; input:",
		"# the text loaded; empty: \"\"), else in *_hex. key<n>_private.txt and key<n>_public.txt: TEST KEYS made by",
		"# Godot for these goldens only (no account ever used them); their first line, TEST KEY FOR GOLDENS ONLY,",
		"# is not part of the key. key<n>_saved_file.txt: after that line, the bytes CryptoKey.save writes for the",
		"# key (as _settle_identity saves net_identity.key). Made from scripts/cloud.gd, scripts/server_api.gd and",
		"# tests/net_security_unit.gd: remake them when the pin moves past a change to one of those. der: DER and",
		"# PEM spellings at the edges of Godot's key loader (mbedtls 3.6), read by both loaders. der_long: as der, at",
		"# mbedtls's size limit for a number, by recipe (key 1's text in the block label, its INTEGER int after leading",
		"# 0 bytes up to size bytes) with the text's text_len and text_sha256; signs: the loaded key signs and its",
		"# signature verifies with key 1's public key. reload: a CryptoKey",
		"# that holds key 1 loaded again with a text, then with key 3's private text (then_err, then_saves_public).",
		"# generate_size: whether generate_rsa(bits) made a key (made=false: it gave null). seal: a packet",
		"# cloud.gd _seal made (0x01 | IV | AES-256-CBC of the JSON, padded | HMAC-SHA256 of all that) with the room",
		"# keys aes_hex and mac_hex, sender from, counter n; plain_hex: the JSON it sealed (before its padding).",
	]:
		_lines.append(line)
	var v := Engine.get_version_info()
	_case("meta", {"pin": PIN, "godot": "%d.%d.%d.%s.%s.%s" % [v.major, v.minor, v.patch, v.status, v.build, String(v.hash).left(9)],
		"pk_len": _cloud.PK_LEN, "keys": KEYS})


## Each key: its id and friend code by cloud.gd's own rule, its texts, and the DER this script reads in
## them (the INTEGERs' content sizes: version, n, e, d, p, q, dp, dq, qinv).
func _key_cases() -> void:
	for i in KEYS:
		var n := i + 1
		var c: Variant = _clouds[i]
		var key := _keys[i]
		var pk := _pk[i]
		var priv := _priv[i]
		var saved := _saved_bytes(key)
		_files["key%d_private.txt" % n] = KEY_HEAD + priv
		_files["key%d_public.txt" % n] = KEY_HEAD + pk
		_files["key%d_saved_file.txt" % n] = KEY_HEAD + saved.get_string_from_utf8()
		var ints := _ints(_der(priv))
		var sizes := PackedStringArray()
		var body := PackedByteArray()
		for v: PackedByteArray in ints:
			sizes.append(str(v.size()))
			body.append_array(_int_der(v))
		if pk != key.save_to_string(true) or String(c.my_id) != pk.sha256_text().left(32):
			_bad.append("key %d: _use_key does not give the public text and its hash" % n)
		if saved != priv.to_utf8_buffer():
			_bad.append("key %d: CryptoKey.save does not write the private text" % n)
		if _pem("RSA PRIVATE KEY", _tlv(0x30, body)) != priv or _pem("PUBLIC KEY", _spki(ints[1], ints[2])) != pk:
			_bad.append("key %d: not the PEM and DER this script expects (64 columns, LF, minimal INTEGERs)" % n)
		_case("key", {"key": n, "id": c.my_id, "friend_code": _cloud.friend_code(c.my_id), "text_ok": _cloud.key_text_ok(pk),
			"public_len": pk.length(), "private_len": priv.length(), "saved_size": saved.size(),
			"public_sha256": pk.sha256_text(), "private_sha256": priv.sha256_text(), "der_sizes": ",".join(sizes),
			"short": _short(key)})


## The bytes CryptoKey.save writes for `key`, saved as _settle_identity saves net_identity.key (cloud.gd's
## _key_path), here under another name in this run's own user folder.
func _saved_bytes(key: CryptoKey) -> PackedByteArray:
	var path := "user://make_crypto_" + String(_cloud._key_path()).get_file()
	if key.save(path) != OK:
		_bad.append("CryptoKey.save failed")
		return PackedByteArray()
	var bytes := FileAccess.get_file_as_bytes(path)
	DirAccess.remove_absolute(path)
	return bytes


## A key's texts loaded again (CryptoKey.load_from_string), as a private key or as public only.
func _load_cases() -> void:
	var fresh := CryptoKey.new()
	var d := {"name": "a new CryptoKey (nothing loaded)", "public_only": fresh.is_public_only()}
	d.merge(_named("saves_public", fresh.save_to_string(true), ""))
	d.merge(_named("saves_private", fresh.save_to_string(false), ""))
	_case("load", d)
	for i in [0, 2]:
		_load("the private text as a private key", i, _priv[i], false)
		_load("the public text as public only", i, _pk[i], true)
		_load("the public text as a private key", i, _pk[i], false)
		_load("the private text as public only", i, _priv[i], true)
	# A CryptoKey that holds a key takes no other (Godot does not reset the mbedtls context it parses into).
	var again := CryptoKey.new()
	var first := again.load_from_string(_priv[0])
	d = {"name": "a second key loaded into the same CryptoKey", "key": 2, "first_err": first,
		"err": again.load_from_string(_priv[1]), "public_only": again.is_public_only()}
	d.merge(_named("saves_public", again.save_to_string(true), _pk[1]))
	_case("load", d)


## A CryptoKey that holds key 1, loaded again with another text: what the second load returns, what the
## CryptoKey then holds, and whether it takes key 3 after that (it does once mbedtls freed the key it held).
func _reload_cases() -> void:
	var seconds := [
		["an empty text", "", false],
		["a key block whose base64 is bad", _priv[0].replace("\nMII", "\n!II"), false],
		["another key's private text", _priv[1], false],
		["the same private text again", _priv[0], false],
		["another key's public text, as public only", _pk[1], true],
		["the private text, as public only", _priv[0], true],
		["a text with no key", "no key here", false],
	]
	for s: Array in seconds:
		var k := CryptoKey.new()
		var first := k.load_from_string(_priv[0])
		var text: String = s[1]
		var d := {"name": s[0], "first_err": first, "text_hex": _hx(text), "as_public_only": s[2],
			"err": k.load_from_string(text, s[2]), "public_only": k.is_public_only()}
		d.merge(_named("saves_public", k.save_to_string(true), text))
		d["then_err"] = k.load_from_string(_priv[2])
		d.merge(_named("then_saves_public", k.save_to_string(true), _priv[2]))
		_case("reload", d)


func _load(name: String, i: int, text: String, public_only: bool) -> void:
	var k := CryptoKey.new()
	var d := {"name": name, "key": i + 1, "as_public_only": public_only, "err": k.load_from_string(text, public_only),
		"public_only": k.is_public_only()}
	d.merge(_named("saves_public", k.save_to_string(true), text))
	d.merge(_named("saves_private", k.save_to_string(false), text))
	_case("load", d)


## Key files as CryptoKey.load reads them (cloud.gd's _begin_identity: saved.load(_key_path())): the
## file's bytes, a 0 byte added after them; what loads and the id it gives.
func _key_file_cases() -> void:
	var priv := _priv[0].to_utf8_buffer()
	var files := {
		"the key file as the game saves it": priv,
		"key 3's file": _priv[2].to_utf8_buffer(),
		"CRLF line ends": _priv[0].replace("\n", "\r\n").to_utf8_buffer(),
		"a UTF-8 byte order mark first": "efbbbf".hex_decode() + priv,
		"bytes that are not UTF-8 before the header": "fffe80".hex_decode() + priv,
		"a 0 byte before the header": PackedByteArray([0]) + priv,
		"a 0 byte after the footer": priv + PackedByteArray([0]),
		"cut in the middle": priv.slice(0, priv.size() >> 1),
		"the public key's text": _pk[0].to_utf8_buffer(),
		"empty": PackedByteArray(),
		"the key's DER (an RSAPrivateKey, no PEM block)": _der(_priv[0]),
		"the key's DER in a PKCS#8 PrivateKeyInfo": _pkcs8(_der(_priv[0])),
	}
	var path := "user://make_crypto_file.key"
	for name: String in files:
		var bytes: PackedByteArray = files[name]
		var f := FileAccess.open(path, FileAccess.WRITE)
		f.store_buffer(bytes)
		f.close()
		var k := CryptoKey.new()
		var err := k.load(path)
		var d := {"name": name, "bytes_hex": bytes, "err": err}
		if err == OK:
			var pk := k.save_to_string(true)
			d.merge(_named("saves_public", pk, ""))
			d["id"] = pk.sha256_text().left(32)
		_case("key_file", d)
	# Public keys read from a file (CryptoKey.load(path, true)): the bytes and a 0 byte, to the public loader.
	# A DER file never loads: the RSAPublicKey parse fails on the 0 byte (bytes left over), which is not a
	# wrong first tag, so mbedtls does not go on to read a SubjectPublicKeyInfo (that one would take it).
	var publics := {
		"the public key's text": _pk[0].to_utf8_buffer(),
		"the public key's DER (a SubjectPublicKeyInfo, no PEM block)": _der(_pk[0]),
		"the public key's DER (an RSAPublicKey, no PEM block)": _der(_pk[0]).slice(24),
		"the private key's text": priv,
	}
	for name: String in publics:
		var bytes: PackedByteArray = publics[name]
		var f := FileAccess.open(path, FileAccess.WRITE)
		f.store_buffer(bytes)
		f.close()
		var k := CryptoKey.new()
		var err := k.load(path, true)
		var d := {"name": name, "bytes_hex": bytes, "err": err}
		if err == OK:
			d.merge(_named("saves_public", k.save_to_string(true), ""))
		_case("key_file_public", d)
	DirAccess.remove_absolute(path)
	_case("key_file", {"name": "no file", "err": CryptoKey.new().load("user://make_crypto_none.key")})


# ---------------------------------------------------------------- key texts

## Public key texts other than the game's own spelling (net_security_unit.gd's _key_texts and more): what
## key_text_ok says (strict, and as builds up to 1.11.0 took them: ok_loose), whether Godot's loader takes
## them and what it writes for them, and what verify_signed says with key 1's good signature.
func _text_cases() -> void:
	var pk := _pk[0]
	var lines := pk.split("\n", false)
	var body := "".join(lines.slice(1, lines.size() - 1))
	var head := "-----BEGIN PUBLIC KEY-----\n"
	var foot := "-----END PUBLIC KEY-----\n"
	var rest := pk.trim_prefix(head)
	var der := _der(pk)
	# (the offsets below: 33 the modulus's first byte after its 0 byte, 288 its last, 289 e's INTEGER)
	if der.size() != 294 or der[32] != 0 or der[33] < 0x80 or der[289] != 0x02:
		_bad.append("key 1's public DER is not laid out as this script expects")
	var ints := _ints(_der(_priv[0]))
	var n: PackedByteArray = ints[1]
	var e: PackedByteArray = ints[2]
	var n1024 := n.slice(0, 129)
	n1024[128] = n1024[128] | 1
	var texts := {
		"as the game writes it": pk,
		"key 2 as the game writes it": _pk[1],
		"key 3 as the game writes it": _pk[2],
		"text before the header": "note 1\n" + pk,
		"text after the footer": pk + "note 1\n",
		"blank lines at the end": pk + "\n\n",
		"one more line end (PK_LEN + 1)": pk + "\n",
		"no last line end (PK_LEN - 1)": pk.trim_suffix("\n"),
		"a base64 character left out (PK_LEN - 1)": pk.replace(lines[3], lines[3].substr(1)),
		"a base64 character more (PK_LEN + 1)": pk.replace(lines[3], "A" + lines[3]),
		"CRLF line ends": pk.replace("\n", "\r\n"),
		"CR line ends": pk.replace("\n", "\r"),
		"one long line": head + body + "\n" + foot,
		"lines of 32": _wrap(head, body, 32, foot),
		"lines of 63": _wrap(head, body, 63, foot),
		"lines of 65": _wrap(head, body, 65, foot),
		"lines of 76": _wrap(head, body, 76, foot),
		"spaces at line ends": pk.replace("\n", " \n"),
		"a space at the start of a line": pk.replace("\n" + lines[2], "\n " + lines[2]),
		"a space inside a line": pk.replace(lines[2], lines[2].insert(10, " ")),
		"a tab inside a line": pk.replace(lines[2], lines[2].insert(10, "\t")),
		"a space after the header": "-----BEGIN PUBLIC KEY----- \n" + rest,
		"two spaces after the header": "-----BEGIN PUBLIC KEY-----  \n" + rest,
		"no line end after the header": "-----BEGIN PUBLIC KEY-----" + rest,
		"spaces after the footer": pk.trim_suffix("\n") + "  \n",
		"lower-case header and footer": pk.replace("PUBLIC KEY", "public key"),
		"lower case": pk.to_lower(),
		"upper case": pk.to_upper(),
		"a byte order mark first": char(0xFEFF) + pk,
		"another exponent's end": pk.replace("IDAQAB\n", "IDAQAD\n"),
		"a modulus byte changed (no private key has it)": _pem("PUBLIC KEY", _flip(der, 100, 0x01)),
		"an even modulus": _pem("PUBLIC KEY", _flip(der, 288, 0x01)),
		"a modulus with its top bit clear after a needless 0 byte": _pem("PUBLIC KEY", _flip(der, 33, 0x80)),
		"a modulus with its top bit clear, written short": _pem("PUBLIC KEY", _spki(_flip(n, 1, 0x80), e)),
		"a 1024-bit modulus": _pem("PUBLIC KEY", _spki(n1024, e)),
		"exponent 3": _pem("PUBLIC KEY", _spki(n, PackedByteArray([3]))),
		"exponent 65537 after a needless 0 byte": _pem("PUBLIC KEY", _spki_of(_int_der(n) + "020400010001".hex_decode())),
		"RSA PUBLIC KEY block (PKCS#1)": _pem("RSA PUBLIC KEY", der.slice(24)),
		"the base64 alone, no header": body + "\n",
		"PRIVATE KEY header and footer around the public key": _wrap("-----BEGIN PRIVATE KEY-----\n", body, 64, "-----END PRIVATE KEY-----\n"),
		"the private key's text": _priv[0],
		"two keys, one after the other": pk + _pk[1],
		"the header only": head,
		"the header and the footer, nothing between": head + foot,
		"the footer before the header": foot + head,
		"a made-up text in a key's form (net_security_unit.gd's _fake)": _fake_pk(),
		"x 451 times": "x".repeat(451),
		"x 1200 times": "x".repeat(1200),
		"x 1201 times": "x".repeat(1201),
		"601 wolf faces (601 characters, 1202 UTF-16 units)": char(0x1F43A).repeat(601),
		"empty": "",
	}
	var sig := String(_clouds[0]._sign("anything"))
	for name: String in texts:
		var text: String = texts[name]
		var pub := CryptoKey.new()
		var err := pub.load_from_string(text, true)
		var d := {"name": name, "text_hex": _hx(text), "length": text.length(), "ok": _text_ok(text, true),
			"ok_loose": _text_ok(text, false), "load_public_err": err}
		if err == OK:
			d.merge(_named("saves_public", pub.save_to_string(true), text))
		d["load_private_err"] = CryptoKey.new().load_from_string(text, false)
		d["verify_signed"] = _cloud.verify_signed(text, "anything", sig)
		_case("text", d)
	for i in KEYS:
		if not _text_ok(_pk[i], true):
			_bad.append("key %d: key_text_ok refuses the game's own spelling" % (i + 1))


## Private key texts: what Godot's loader takes, what it writes for them and how they sign "anything".
func _private_text_cases() -> void:
	var priv := _priv[0]
	var der := _der(priv)
	var b64 := Marshalls.raw_to_base64(der)
	var head := "-----BEGIN RSA PRIVATE KEY-----\n"
	var foot := "-----END RSA PRIVATE KEY-----\n"
	var spans := _spans(der)
	var lines := priv.split("\n", false)
	var texts := {
		"as the game writes it": priv,
		"key 3 (a short value) as the game writes it": _priv[2],
		"CRLF line ends": priv.replace("\n", "\r\n"),
		"text before and after": "note 1\n" + priv + "note 2\n",
		"lines of 76": _wrap(head, b64, 76, foot),
		"one long line": head + b64 + "\n" + foot,
		"no last line end": priv.trim_suffix("\n"),
		"spaces at line ends": priv.replace("\n", " \n"),
		"PKCS#8 PRIVATE KEY block": _pem("PRIVATE KEY", _pkcs8(der)),
		"version 1": _pem("RSA PRIVATE KEY", _flip(der, spans[0][0], 0x01)),
		"a bit of d changed": _pem("RSA PRIVATE KEY", _flip(der, int(spans[3][0]) + 100, 0x01)),
		"a bit of p changed": _pem("RSA PRIVATE KEY", _flip(der, int(spans[4][0]) + 60, 0x02)),
		"a bit of qinv changed": _pem("RSA PRIVATE KEY", _flip(der, int(spans[8][0]) + 60, 0x02)),
		"the last base64 line left out": "\n".join(lines.slice(0, lines.size() - 2)) + "\n" + lines[lines.size() - 1] + "\n",
		"two keys, one after the other": priv + _priv[1],
		"the public key's text": _pk[0],
		"empty": "",
	}
	for name: String in texts:
		var text: String = texts[name]
		var k := CryptoKey.new()
		var err := k.load_from_string(text, false)
		var d := {"name": name, "text_hex": _hx(text), "load_private_err": err}
		if err == OK:
			d["public_only"] = k.is_public_only()
			d.merge(_named("saves_private", k.save_to_string(false), text))
			d.merge(_named("saves_public", k.save_to_string(true), text))
			d["sig_b64"] = _cloud._sign_with(k, "anything")
		d["load_public_err"] = CryptoKey.new().load_from_string(text, true)
		_case("private_text", d)


## DER and PEM spellings at the edges of Godot's key loader (CryptoKey.load_from_string over mbedtls 3.6's
## pkparse.c, rsa.c, pem.c, base64.c and asn1parse.c): what it takes and refuses, and what it writes again
## for what it takes. The C# DER / PEM codec (KeyCodec in WolfArena.Core.Crypto) must give the same answers.
## Every text is read by both loaders (as public only, and as a private key).
func _der_cases() -> void:
	var der := _der(_pk[0])             # key 1's SubjectPublicKeyInfo
	var rsa_pub := der.slice(24)        # the RSAPublicKey in its BIT STRING: SEQUENCE {n, e}
	var pd := _der(_priv[0])            # key 1's RSAPrivateKey
	var ints := _ints(pd)               # its INTEGERs' contents: version, n, e, d, p, q, dp, dq, qinv
	var n: PackedByteArray = ints[1]
	var e: PackedByteArray = ints[2]
	var alg := RSA_ALG.hex_decode()
	var oid := "06092a864886f70d010101".hex_decode()                             # rsaEncryption
	var ec_alg := "301306072a8648ce3d020106082a8648ce3d030107".hex_decode()       # id-ecPublicKey, prime256v1
	var pss_alg := "300b06092a864886f70d01010a".hex_decode()                      # RSASSA-PSS
	var null_der := "0500".hex_decode()
	var bits := _tlv(0x03, PackedByteArray([0]) + rsa_pub)
	var spki_body := alg + bits
	var head := "-----BEGIN PUBLIC KEY-----\n"
	var foot := "-----END PUBLIC KEY-----\n"
	var pk := _pk[0]
	var lines := pk.split("\n", false)
	var e3 := _pem("PUBLIC KEY", _spki(n, PackedByteArray([3])))
	var e3_b64 := Marshalls.raw_to_base64(_spki(n, PackedByteArray([3])))
	var at := e3_b64.length() - 3                                                 # the last digit before "=="
	var alphabet := "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/"
	var e3_loose := e3_b64.left(at) + alphabet[alphabet.find(e3_b64[at]) + 1] + e3_b64.substr(at + 1)
	var n_8192 := PackedByteArray([0]) + _filled(1024, 0xff)
	var n_8200 := PackedByteArray([0]) + _filled(1025, 0xff)
	var n_128 := PackedByteArray([0, 0x80]) + _zeros(14) + PackedByteArray([1])
	var n_127 := PackedByteArray([0x40]) + _zeros(14) + PackedByteArray([1])
	var p_4000 := _bytes("p 4000", 4000)
	p_4000[0] = p_4000[0] & 0x7f
	p_4000[3999] = p_4000[3999] | 1
	var p_5000 := _bytes("p 5000", 5000)
	p_5000[0] = p_5000[0] & 0x7f
	p_5000[4999] = p_5000[4999] | 1
	var texts := {
		"SPKI: bytes after its SEQUENCE": _pem("PUBLIC KEY", der + null_der),
		"SPKI: bytes after the BIT STRING, inside the SEQUENCE": _pem("PUBLIC KEY", _tlv(0x30, spki_body + null_der)),
		"SPKI: bytes after the RSAPublicKey, inside the BIT STRING": _pem("PUBLIC KEY", _tlv(0x30, alg + _tlv(0x03, PackedByteArray([0]) + rsa_pub + null_der))),
		"SPKI: no NULL after the algorithm": _pem("PUBLIC KEY", _tlv(0x30, _tlv(0x30, oid) + bits)),
		"SPKI: a NULL with a content byte": _pem("PUBLIC KEY", _tlv(0x30, _tlv(0x30, oid + "050100".hex_decode()) + bits)),
		"SPKI: an INTEGER where the NULL goes": _pem("PUBLIC KEY", _tlv(0x30, _tlv(0x30, oid + "020100".hex_decode()) + bits)),
		"SPKI: the elliptic-curve algorithm": _pem("PUBLIC KEY", _tlv(0x30, ec_alg + bits)),
		"SPKI: the RSASSA-PSS algorithm": _pem("PUBLIC KEY", _tlv(0x30, pss_alg + bits)),
		"SPKI: the BIT STRING's unused-bits byte 1": _pem("PUBLIC KEY", _flip(der, 23, 0x01)),
		"SPKI: an empty BIT STRING": _pem("PUBLIC KEY", _tlv(0x30, alg + "0300".hex_decode())),
		"SPKI: a SET where its SEQUENCE goes": _pem("PUBLIC KEY", _flip(der, 0, 0x01)),
		"SPKI: lengths in the long form where the short one fits": _pem("PUBLIC KEY", _tlv(0x30, "30810e0681092a864886f70d0101010500".hex_decode() + bits)),
		"SPKI: a length in four bytes": _pem("PUBLIC KEY", _tlv_n(0x30, spki_body, 4)),
		"SPKI: a length in five bytes": _pem("PUBLIC KEY", _tlv_n(0x30, spki_body, 5)),
		"SPKI: an indefinite length": _pem("PUBLIC KEY", PackedByteArray([0x30, 0x80]) + spki_body + PackedByteArray([0, 0])),
		"SPKI: a length one past the end": _pem("PUBLIC KEY", _flip(der, 3, 0x22 ^ 0x23)),
		"SPKI: the modulus without its 0 byte (a negative INTEGER)": _pem("PUBLIC KEY", _spki_of(_tlv(0x02, n.slice(1)) + _int_der(e))),
		"SPKI: the modulus after two needless 0 bytes": _pem("PUBLIC KEY", _spki_of(_tlv(0x02, PackedByteArray([0, 0]) + n) + _int_der(e))),
		"SPKI: exponent 0": _pem("PUBLIC KEY", _spki(n, PackedByteArray([0]))),
		"SPKI: an empty exponent": _pem("PUBLIC KEY", _spki_of(_int_der(n) + "0200".hex_decode())),
		"SPKI: exponent 1": _pem("PUBLIC KEY", _spki(n, PackedByteArray([1]))),
		"SPKI: exponent 2": _pem("PUBLIC KEY", _spki(n, PackedByteArray([2]))),
		"SPKI: exponent 65539": _pem("PUBLIC KEY", _spki(n, PackedByteArray([1, 0, 3]))),
		"SPKI: the exponent equal to the modulus": _pem("PUBLIC KEY", _spki(n, n)),
		"SPKI: a 128-bit modulus": _pem("PUBLIC KEY", _spki_of(_tlv(0x02, n_128) + _int_der(e))),
		"SPKI: a 127-bit modulus": _pem("PUBLIC KEY", _spki_of(_tlv(0x02, n_127) + _int_der(e))),
		"SPKI: an 8192-bit modulus": _pem("PUBLIC KEY", _spki_of(_tlv(0x02, n_8192) + _int_der(e))),
		"SPKI: an 8200-bit modulus": _pem("PUBLIC KEY", _spki_of(_tlv(0x02, n_8200) + _int_der(e))),
		"RSA PUBLIC KEY: bytes after its SEQUENCE": _pem("RSA PUBLIC KEY", rsa_pub + null_der),
		"key 2's PUBLIC KEY block, then key 1's RSA PUBLIC KEY block": _pk[1] + _pem("RSA PUBLIC KEY", rsa_pub),
		"an RSA PUBLIC KEY block of bad base64, then the game's text": "-----BEGIN RSA PUBLIC KEY-----\n!!!!\n-----END RSA PUBLIC KEY-----\n" + pk,
		"base64: an '=' inside": pk.replace(lines[2], lines[2].left(20) + "=" + lines[2].substr(21)),
		"base64: the unused bits of the last digit set": _wrap(head, e3_loose, 64, foot),
		"base64: the canonical text of the case above": e3,
		"base64: three '=' at the end": _wrap(head, e3_b64 + "=", 64, foot),
		"base64: a line of spaces only": head + "   \n" + pk.trim_prefix(head),
		"base64: a CR alone inside": pk.replace(lines[1] + "\n", lines[1] + "\r"),
		"base64: a letter above 127": pk.replace(lines[2], lines[2].left(20) + char(0xE9) + lines[2].substr(21)),
		"base64: the URL-safe digit '-'": pk.replace(lines[2], lines[2].left(20) + "-" + lines[2].substr(21)),
		"PEM: the header twice": head + pk,
		"PEM: an encrypted PUBLIC KEY block": head + "Proc-Type: 4,ENCRYPTED\nDEK-Info: AES-128-CBC,00112233445566778899AABBCCDDEEFF\n\n" + pk.trim_prefix(head),
		"PEM: an encrypted RSA PRIVATE KEY block": _encrypted(_priv[0]),
		"RSA PRIVATE: bytes after its SEQUENCE": _pem("RSA PRIVATE KEY", pd + null_der),
		"RSA PRIVATE: otherPrimeInfos after qinv": _pem("RSA PRIVATE KEY", _rsa_priv(ints, _tlv(0x30, PackedByteArray()))),
		"RSA PRIVATE: version 0 after a needless 0 byte": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 0, PackedByteArray([0, 0])))),
		"RSA PRIVATE: version -1": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 0, PackedByteArray([0xff])))),
		"RSA PRIVATE: an empty version": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 0, PackedByteArray()))),
		"RSA PRIVATE: d after a needless 0 byte": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 3, PackedByteArray([0]) + ints[3]))),
		"RSA PRIVATE: an even p": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 4, _flip(ints[4], ints[4].size() - 1, 0x01)))),
		"RSA PRIVATE: dp 0": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 6, PackedByteArray([0])))),
		"RSA PRIVATE: e 1": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 2, PackedByteArray([1])))),
		"RSA PRIVATE: an 8200-bit n": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 1, n_8200))),
		"RSA PRIVATE: a p of 4000 bytes": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 4, p_4000))),
		"RSA PRIVATE: a p of 5000 bytes": _pem("RSA PRIVATE KEY", _rsa_priv(_with(ints, 4, p_5000))),
		"PKCS#8: bytes after its SEQUENCE": _pem("PRIVATE KEY", _pkcs8(pd) + null_der),
		"PKCS#8: attributes after the key": _pem("PRIVATE KEY", _tlv(0x30, "020100".hex_decode() + alg + _tlv(0x04, pd) + "a000".hex_decode())),
		"PKCS#8: version 1": _pem("PRIVATE KEY", _tlv(0x30, "020101".hex_decode() + alg + _tlv(0x04, pd))),
		"PKCS#8: no NULL after the algorithm": _pem("PRIVATE KEY", _tlv(0x30, "020100".hex_decode() + _tlv(0x30, oid) + _tlv(0x04, pd))),
		"PKCS#8: the elliptic-curve algorithm": _pem("PRIVATE KEY", _tlv(0x30, "020100".hex_decode() + ec_alg + _tlv(0x04, pd))),
		"PKCS#8: an empty OCTET STRING": _pem("PRIVATE KEY", _tlv(0x30, "020100".hex_decode() + alg + "0400".hex_decode())),
		"PKCS#8: bytes after the RSAPrivateKey, inside the OCTET STRING": _pem("PRIVATE KEY", _tlv(0x30, "020100".hex_decode() + alg + _tlv(0x04, pd + null_der))),
		"key 1's PRIVATE KEY block, then key 2's RSA PRIVATE KEY block": _pem("PRIVATE KEY", _pkcs8(pd)) + _priv[1],
		"an ENCRYPTED PRIVATE KEY block": _pem("ENCRYPTED PRIVATE KEY", _pkcs8(pd)),
	}
	for name: String in texts:
		var text: String = texts[name]
		var d := {"name": name, "text_hex": _hx(text)}
		var pub := CryptoKey.new()
		d["load_public_err"] = pub.load_from_string(text, true)
		if d["load_public_err"] == OK:
			d.merge(_named("saves_public", pub.save_to_string(true), text))
		var k := CryptoKey.new()
		d["load_private_err"] = k.load_from_string(text, false)
		if d["load_private_err"] == OK:
			d.merge(_named("saves_private", k.save_to_string(false), text))
			d.merge(_named("saves_public_of_private", k.save_to_string(true), text))
		_case("der", d)


## Numbers at the size limit of mbedtls's reading: mbedtls_mpi_read_binary (under mbedtls_asn1_get_mpi and
## mbedtls_rsa_import_raw) sizes a number from its whole INTEGER content, leading 0 bytes counted, and refuses
## more than MBEDTLS_MPI_MAX_LIMBS (10000) limbs: 80000 bytes with this build's 64-bit limbs. Key 1's text in
## the block `label`, with its INTEGER `int` (n, e, d, ..., qinv as INT_NAMES) after leading 0 bytes up to
## `size` bytes, read by both loaders. Each text is about 110 KB, so a case gives that recipe, the text's
## length and its SHA-256 (text_len, text_sha256), not the text: the C# makes it again and checks the hash.
func _der_long_cases() -> void:
	var ints := _ints(_der(_priv[0]))   # version, n, e, d, p, q, dp, dq, qinv as key 1's DER has them
	for recipe: Array in [
		["RSA PUBLIC KEY", "e", 80000], ["RSA PUBLIC KEY", "e", 80001],
		["RSA PUBLIC KEY", "n", 80000], ["RSA PUBLIC KEY", "n", 80001],
		["PUBLIC KEY", "e", 80000], ["PUBLIC KEY", "e", 80001], ["PUBLIC KEY", "n", 80001],
		["RSA PRIVATE KEY", "d", 80000], ["RSA PRIVATE KEY", "d", 80001],
		["RSA PRIVATE KEY", "n", 80001], ["RSA PRIVATE KEY", "e", 80001], ["RSA PRIVATE KEY", "qinv", 80001],
		["PRIVATE KEY", "d", 80000], ["PRIVATE KEY", "d", 80001],
	]:
		var label: String = recipe[0]
		var which: String = recipe[1]
		var size: int = recipe[2]
		var at := INT_NAMES.find(which)
		var v: PackedByteArray = ints[at]
		var values := _with(ints, at, _zeros(size - v.size()) + v)
		var der := PackedByteArray()
		match label:
			"RSA PUBLIC KEY":
				der = _tlv(0x30, _tlv(0x02, values[1]) + _tlv(0x02, values[2]))
			"PUBLIC KEY":
				der = _spki_of(_tlv(0x02, values[1]) + _tlv(0x02, values[2]))
			"RSA PRIVATE KEY":
				der = _rsa_priv(values)
			"PRIVATE KEY":
				der = _pkcs8(_rsa_priv(values))
		var text := _pem(label, der)
		var d := {"name": "%s: %s in %d bytes" % [label, which, size], "label": label, "int": which, "size": size,
			"text_len": text.length(), "text_sha256": text.sha256_text()}
		var pub := CryptoKey.new()
		d["load_public_err"] = pub.load_from_string(text, true)
		if d["load_public_err"] == OK:
			d.merge(_named("saves_public", pub.save_to_string(true), text))
		var k := CryptoKey.new()
		d["load_private_err"] = k.load_from_string(text, false)
		if d["load_private_err"] == OK:
			d.merge(_named("saves_private", k.save_to_string(false), text))
			d.merge(_named("saves_public_of_private", k.save_to_string(true), text))
			var digest := "der_long".sha256_buffer()
			var sig := _crypto.sign(SHA256, digest, k)
			d["signs"] = not sig.is_empty() and _crypto.verify(SHA256, digest, sig, _pubs[0])
		for field: String in d:
			if field.ends_with("_hex"):
				_bad.append("der_long %s: Godot wrote a text that is not key 1's (%s)" % [d["name"], field])
		_case("der_long", d)

# ---------------------------------------------------------------- signatures

## Signatures as cloud.gd makes them (_sign: RSASSA-PKCS1-v1_5 / SHA-256 of the text, in base64; the same
## bytes every time), the relay login's password, and Crypto.sign with each hash type.
func _sign_cases() -> void:
	var texts := {
		"empty": "",
		"anything": "anything",
		"the relay login's text": String(_cloud.relay_text(TS)),
		"a server request's text": String(_server.signed_text("POST", "/v1/hello", TS, '{"id":"%s","ver":31}' % _clouds[0].my_id)),
		"a card's text": String(_cloud.card_text(_clouds[0].my_id, "NIGHTFOX", "default", TS_S)),
		"unicode, a tab and CRLF": _unicode() + "\tend\r\n",
		"a long text": "lonewolfarena/v1/lobby|".repeat(50),
	}
	for i in KEYS:
		var c: Variant = _clouds[i]
		for name: String in texts:
			var text: String = texts[name]
			var sig := String(c._sign(text))
			if sig != String(c._sign(text)) or sig != String(c.sign_text(text)) or sig != String(_cloud._sign_with(_keys[i], text)) \
					or not _cloud.verify_signed(_pk[i], text, sig) or Marshalls.base64_to_raw(sig).size() != 256:
				_bad.append("key %d, %s: _sign, sign_text and _sign_with differ, or do not verify" % [i + 1, name])
			_case("sign", {"key": i + 1, "name": name, "text_hex": _hx(text), "sig_b64": sig})
	for i in KEYS:
		_case("relay_password", {"key": i + 1, "name": "relay_password", "ts": TS, "text_hex": _hx(_cloud.relay_text(TS)),
			"password": _cloud.relay_password(TS, _keys[i])})
	var bare: Variant = _cloud.new()
	_case("no_key", {"name": "a Cloud before its key exists", "sign_text": bare.sign_text("anything"),
		"has_identity": bare.has_identity(), "public_key_pem": bare.public_key_pem(), "my_id": bare.my_id})
	bare.free()
	var abc := "abc".to_utf8_buffer()
	for t: int in [MD5, SHA1, SHA256]:
		_sign_digest(HASH_NAMES[t] + " digest", 0, "private", t, _digest(t, abc))
	_sign_digest("a public-only key", 0, "public", SHA256, _digest(SHA256, abc))
	_sign_digest("a digest of 31 bytes", 0, "private", SHA256, _digest(SHA256, abc).slice(0, 31))
	_sign_digest("a digest of 33 bytes", 0, "private", SHA256, _digest(SHA256, abc) + PackedByteArray([0]))
	_sign_digest("a SHA-1 digest named SHA-256", 0, "private", SHA256, _digest(SHA1, abc))
	_sign_digest("a hash type out of range", 0, "private", 3, _digest(SHA256, abc))


func _sign_digest(name: String, i: int, kind: String, t: int, digest: PackedByteArray) -> void:
	var key := _pubs[i] if kind == "public" else _keys[i]
	_case("sign_digest", {"name": name, "key": i + 1, "key_kind": kind, "hash": t, "digest_hex": digest,
		"sig_hex": _crypto.sign(t, digest, key)})


## Crypto.verify, good and bad.
func _verify_cases() -> void:
	var d256 := "anything".sha256_buffer()
	var d1 := _digest(SHA1, "anything".to_utf8_buffer())
	var d5 := _digest(MD5, "anything".to_utf8_buffer())
	var sig := _crypto.sign(SHA256, d256, _keys[0])
	var sig1 := _crypto.sign(SHA1, d1, _keys[0])
	_verify("good, the public key", 0, "public", SHA256, d256, sig)
	_verify("good, the private key", 0, "private", SHA256, d256, sig)
	_verify("another key", 1, "public", SHA256, d256, sig)
	_verify("a bit flipped", 0, "public", SHA256, d256, _flip(sig, 100, 0x01))
	_verify("one byte more", 0, "public", SHA256, d256, sig + PackedByteArray([0]))
	_verify("one byte less", 0, "public", SHA256, d256, sig.slice(0, 255))
	_verify("an empty signature", 0, "public", SHA256, d256, PackedByteArray())
	_verify("another digest", 0, "public", SHA256, "anything else".sha256_buffer(), sig)
	_verify("a digest of 31 bytes", 0, "public", SHA256, d256.slice(0, 31), sig)
	_verify("SHA-1", 0, "public", SHA1, d1, sig1)
	_verify("a SHA-1 signature checked as SHA-256", 0, "public", SHA256, d256, sig1)
	_verify("MD5", 0, "public", MD5, d5, _crypto.sign(MD5, d5, _keys[0]))
	_verify("a hash type out of range", 0, "public", 3, d256, sig)


func _verify(name: String, i: int, kind: String, t: int, digest: PackedByteArray, sig: PackedByteArray) -> void:
	var key := _pubs[i] if kind == "public" else _keys[i]
	_case("verify", {"name": name, "key": i + 1, "key_kind": kind, "hash": t, "digest_hex": digest, "sig_hex": sig,
		"ok": _crypto.verify(t, digest, sig, key)})


## cloud.gd's verify_signed(pk, text, sig): the key's text (key_text_ok, then loaded), the signature's
## text (at most 700 characters, base64 of exactly 256 bytes as Marshalls.base64_to_raw reads it).
func _verify_signed_cases() -> void:
	var text := "anything"
	var sig := String(_clouds[0]._sign(text))
	var raw := Marshalls.base64_to_raw(sig)
	var with_lines := ""
	for at in range(0, sig.length(), 64):
		with_lines += sig.substr(at, 64) + "\n"
	var crlf := _pk[0].replace("\n", "\r\n")
	_vs("good", _pk[0], text, sig)
	_vs("another text", _pk[0], "anything else", sig)
	_vs("key 2's text", _pk[1], text, sig)
	_vs("a signature by key 2", _pk[0], text, _clouds[1]._sign(text))
	_vs("key 2's own signature", _pk[1], text, _clouds[1]._sign(text))
	_vs("key 3's own signature", _pk[2], text, _clouds[2]._sign(text))
	_vs("a base64 character changed", _pk[0], text, _swap(sig, 10))
	_vs("an empty signature", _pk[0], text, "")
	_vs("spaces after it up to 700 characters", _pk[0], text, sig + " ".repeat(700 - sig.length()))
	_vs("spaces after it up to 701 characters", _pk[0], text, sig + " ".repeat(701 - sig.length()))
	_vs("a line end every 64 characters", _pk[0], text, with_lines)
	_vs("a CRLF inside", _pk[0], text, sig.insert(100, "\r\n"))
	_vs("a space inside", _pk[0], text, sig.insert(100, " "))
	_vs("a space before a line end inside", _pk[0], text, sig.insert(100, " \n"))
	_vs("without its = padding", _pk[0], text, sig.rstrip("="))
	_vs("the URL-safe alphabet", _pk[0], text, sig.replace("+", "-").replace("/", "_"))
	_vs("base64 of 255 bytes", _pk[0], text, Marshalls.raw_to_base64(raw.slice(0, 255)))
	_vs("base64 of 257 bytes", _pk[0], text, Marshalls.raw_to_base64(raw + PackedByteArray([0])))
	_vs("not base64", _pk[0], text, "!!!!")
	_vs("the key's text with CRLF line ends", crlf, text, sig)
	_vs("the key's text with CRLF line ends, the rules of builds up to 1.11.0", crlf, text, sig, false)
	_vs("a made-up key text", _fake_pk(), text, sig)
	_vs("an empty key text", "", text, sig)
	_vs("the empty text", _pk[0], "", _clouds[0]._sign(""))
	_vs("unicode", _pk[0], _unicode(), _clouds[0]._sign(_unicode()))


func _vs(name: String, pk: String, text: String, sig: String, strict := true) -> void:
	var was: bool = _cloud.key_texts_strict
	_cloud.key_texts_strict = strict
	var ok: bool = _cloud.verify_signed(pk, text, sig)
	_cloud.key_texts_strict = was
	_case("verify_signed", {"name": name, "strict": strict, "pk_text_hex": _hx(pk), "text_hex": _hx(text),
		"sig_text_hex": _hx(sig), "ok": ok})


# ---------------------------------------------------------------- RSA encryption

## Crypto.encrypt with each key's public text (as cloud.gd seals a room's secret for a player): the C# must
## decrypt these; then Crypto.decrypt of what it refuses.
func _encrypt_cases() -> void:
	var plains := {
		"1 byte": PackedByteArray([42]),
		"32 bytes": _bytes("lan secret", 32),
		"64 bytes": _bytes("voice key", 64),
		"80 bytes": _bytes("invite secret", 80),
		"245 bytes (the most a 2048-bit key takes)": _bytes("most", 245),
		"246 bytes (one too many)": _bytes("too many", 246),
	}
	var made := {}
	for i in KEYS:
		for name: String in plains:
			var plain: PackedByteArray = plains[name]
			var cipher := _kept_cipher(i, name, plain)
			if cipher.is_empty():
				cipher = _crypto.encrypt(_pubs[i], plain)
			var fits := plain.size() <= 245
			if fits != (cipher.size() == 256) or (fits and _crypto.decrypt(_keys[i], cipher) != plain):
				_bad.append("key %d, %s: encrypt and decrypt do not round-trip" % [i + 1, name])
			made["%d|%s" % [i, name]] = cipher
			_case("encrypt", {"key": i + 1, "name": name, "plain_hex": plain, "cipher_hex": cipher})
	# (an empty plaintext: decrypt gives back an empty array for it and for an error alike, so only its size here)
	_case("encrypt_size", {"key": 1, "name": "an empty plaintext", "plain_size": 0,
		"cipher_size": _crypto.encrypt(_pubs[0], PackedByteArray()).size()})
	var c80: PackedByteArray = made["0|80 bytes"]
	_decrypt("with the public key", 0, "public", c80)
	_decrypt("a bit flipped", 0, "private", _flip(c80, 200, 0x01))
	_decrypt("255 bytes", 0, "private", c80.slice(0, 255))
	_decrypt("257 bytes", 0, "private", c80 + PackedByteArray([0]))
	_decrypt("256 zero bytes", 0, "private", _zeros(256))
	_decrypt("made for key 2", 0, "private", made["1|80 bytes"])
	_decrypt("an empty ciphertext", 0, "private", PackedByteArray())


## The last run's ciphertext of this case, while Godot still decrypts it to the same plaintext.
func _kept_cipher(i: int, name: String, plain: PackedByteArray) -> PackedByteArray:
	var old: Dictionary = _old.get("encrypt|%d|%s" % [i + 1, name], {})
	if String(old.get("plain_hex", "-")) != plain.hex_encode():
		return PackedByteArray()
	var cipher := String(old.get("cipher_hex", "")).hex_decode()
	if cipher.size() == 256 and _crypto.decrypt(_keys[i], cipher) == plain:
		return cipher
	return PackedByteArray()


func _decrypt(name: String, i: int, kind: String, cipher: PackedByteArray) -> void:
	var key := _pubs[i] if kind == "public" else _keys[i]
	_case("decrypt", {"name": name, "key": i + 1, "key_kind": kind, "cipher_hex": cipher, "plain_hex": _crypto.decrypt(key, cipher)})


# ---------------------------------------------------------------- AES, hashes, HMAC

func _aes_cases() -> void:
	var k32 := "aes key".sha256_buffer()
	var k16 := k32.slice(0, 16)
	var iv := "aes iv".sha256_buffer().slice(0, 16)
	var data := "aes data 1".sha256_buffer() + "aes data 2".sha256_buffer()
	var cbc256 := _aes_once(CBC_E, k32, iv, data)
	_aes("ECB AES-256 encrypt", [["start", ECB_E, k32], ["update", data], ["finish"]])
	_aes("ECB AES-256 decrypt", [["start", ECB_D, k32], ["update", _aes_once(ECB_E, k32, PackedByteArray(), data)], ["finish"]])
	_aes("ECB AES-128 encrypt", [["start", ECB_E, k16], ["update", data], ["finish"]])
	_aes("ECB AES-128 decrypt", [["start", ECB_D, k16], ["update", _aes_once(ECB_E, k16, PackedByteArray(), data)], ["finish"]])
	_aes("ECB a block, then three", [["start", ECB_E, k32], ["update", data.slice(0, 16)], ["update", data.slice(16)], ["finish"]])
	_aes("ECB with an IV given (not used)", [["start", ECB_E, k32, iv], ["update", data], ["finish"]])
	_aes("CBC AES-256 encrypt in two parts", [["start", CBC_E, k32, iv], ["iv"], ["update", data.slice(0, 32)], ["iv"],
		["update", data.slice(32)], ["iv"], ["finish"]])
	_aes("CBC AES-256 encrypt at once", [["start", CBC_E, k32, iv], ["update", data], ["iv"], ["finish"]])
	_aes("CBC AES-256 decrypt in two parts", [["start", CBC_D, k32, iv], ["update", cbc256.slice(0, 16)], ["iv"],
		["update", cbc256.slice(16)], ["iv"], ["finish"]])
	_aes("CBC AES-128 encrypt", [["start", CBC_E, k16, iv], ["update", data], ["iv"], ["finish"]])
	_aes("CBC AES-128 decrypt", [["start", CBC_D, k16, iv], ["update", _aes_once(CBC_E, k16, iv, data)], ["iv"], ["finish"]])
	_aes("CBC an update of 0 bytes", [["start", CBC_E, k32, iv], ["update", PackedByteArray()], ["iv"],
		["update", data.slice(0, 16)], ["iv"], ["finish"]])
	_aes("CBC the IV state after finish", [["start", CBC_E, k32, iv], ["update", data], ["finish"], ["iv"]])
	_aes("a key of 24 bytes", [["start", ECB_E, k32.slice(0, 24)], ["update", data]])
	_aes("a key of 0 bytes", [["start", ECB_E, PackedByteArray()], ["update", data]])
	_aes("CBC with an IV of 15 bytes", [["start", CBC_E, k32, iv.slice(0, 15)], ["update", data], ["iv"]])
	_aes("CBC with an IV of 17 bytes", [["start", CBC_E, k32, iv + PackedByteArray([0])], ["update", data]])
	_aes("CBC without an IV", [["start", CBC_E, k32], ["update", data]])
	_aes("start twice", [["start", ECB_E, k32], ["start", ECB_D, k32], ["update", data], ["finish"]])
	_aes("update before start", [["update", data], ["iv"]])
	_aes("ECB an update of 15 bytes", [["start", ECB_E, k32], ["update", data.slice(0, 15)], ["update", data.slice(0, 16)], ["finish"]])
	_aes("CBC an update of 17 bytes", [["start", CBC_E, k32, iv], ["update", data.slice(0, 17)], ["iv"], ["finish"]])
	_aes("the IV state in ECB", [["start", ECB_E, k32], ["iv"], ["finish"]])
	_aes("start again after finish", [["start", ECB_E, k32], ["update", data.slice(0, 16)], ["finish"],
		["start", CBC_D, k32, iv], ["update", cbc256], ["iv"], ["finish"]])
	_aes("a mode out of range", [["start", 4, k32, iv], ["update", data]])


## An AESContext driven call by call: each call and what it gave, as op<n> fields.
func _aes(name: String, calls: Array) -> void:
	var ctx := AESContext.new()
	var d := {"name": name}
	for call: Array in calls:
		var op := ""
		match String(call[0]):
			"start":
				var iv: PackedByteArray = call[3] if call.size() > 3 else PackedByteArray()
				var err := ctx.start(call[1], call[2], iv)
				op = "start:%d:%s:%s:%d" % [call[1], (call[2] as PackedByteArray).hex_encode(), iv.hex_encode(), err]
			"update":
				op = "update:%s:%s" % [(call[1] as PackedByteArray).hex_encode(), ctx.update(call[1]).hex_encode()]
			"iv":
				op = "iv:" + ctx.get_iv_state().hex_encode()
			"finish":
				ctx.finish()
				op = "finish"
		d["op%d" % d.size()] = op
	_case("aes", d)


func _aes_once(mode: int, key: PackedByteArray, iv: PackedByteArray, data: PackedByteArray) -> PackedByteArray:
	var ctx := AESContext.new()
	ctx.start(mode, key, iv)
	var out := ctx.update(data)
	ctx.finish()
	return out


func _hash_cases() -> void:
	var abc := "abc".to_utf8_buffer()
	var big := _bytes("hash input", 1000)
	for t: int in [MD5, SHA1, SHA256]:
		var h: String = HASH_NAMES[t]
		_hash(h + " of abc", [["start", t], ["update", abc], ["finish"]])
		_hash(h + " of nothing (no update)", [["start", t], ["finish"]])
		_hash(h + " of 1000 bytes at once", [["start", t], ["update", big], ["finish"]])
		_hash(h + " of 1000 bytes in parts of 1, 63, 64, 65 and 807", [["start", t], ["update", big.slice(0, 1)],
			["update", big.slice(1, 64)], ["update", big.slice(64, 128)], ["update", big.slice(128, 193)],
			["update", big.slice(193)], ["finish"]])
	_hash("update before start", [["update", abc], ["finish"]])
	_hash("finish before start", [["finish"]])
	_hash("an empty update", [["start", SHA256], ["update", PackedByteArray()], ["update", abc], ["finish"]])
	_hash("start twice", [["start", SHA256], ["start", MD5], ["update", abc], ["finish"]])
	_hash("finish twice", [["start", SHA256], ["update", abc], ["finish"], ["finish"]])
	_hash("start again after finish", [["start", SHA256], ["update", abc], ["finish"], ["start", SHA1], ["update", abc], ["finish"]])
	_hash("a hash type out of range", [["start", 3], ["update", abc], ["finish"]])
	var names := ["empty", "abc", "unicode"]
	var texts := ["", "abc", _unicode()]
	for i in texts.size():
		var text: String = texts[i]
		_case("hash_text", {"name": names[i], "text_hex": _hx(text), "md5_text": text.md5_text(), "sha1_text": text.sha1_text(),
			"sha256_text": text.sha256_text(), "md5_buffer_hex": text.md5_buffer(), "sha1_buffer_hex": text.sha1_buffer(),
			"sha256_buffer_hex": text.sha256_buffer()})


## A HashingContext driven call by call (op<n> fields as in _aes).
func _hash(name: String, calls: Array) -> void:
	var ctx := HashingContext.new()
	var d := {"name": name}
	for call: Array in calls:
		var op := ""
		match String(call[0]):
			"start":
				op = "start:%d:%d" % [call[1], ctx.start(call[1])]
			"update":
				op = "update:%s:%d" % [(call[1] as PackedByteArray).hex_encode(), ctx.update(call[1])]
			"finish":
				op = "finish:" + ctx.finish().hex_encode()
		d["op%d" % d.size()] = op
	_case("hash", d)


func _hmac_cases() -> void:
	var key := "hmac key".sha256_buffer()
	var one := "part one".to_utf8_buffer()
	var two := "part two".to_utf8_buffer()
	var abc := "abc".to_utf8_buffer()
	var long_key := _bytes("long hmac key", 200)
	_hmac("SHA-256 in two parts", [["start", SHA256, key], ["update", one], ["update", two], ["finish"]])
	_hmac("SHA-1 in two parts", [["start", SHA1, key], ["update", one], ["update", two], ["finish"]])
	_hmac("MD5", [["start", MD5, key], ["update", abc], ["finish"]])
	_hmac("a key of 200 bytes", [["start", SHA256, long_key], ["update", abc], ["finish"]])
	_hmac("a key of 1 byte", [["start", SHA256, PackedByteArray([0])], ["update", abc], ["finish"]])
	_hmac("finish with no update", [["start", SHA256, key], ["finish"]])
	_hmac("an empty key", [["start", SHA256, PackedByteArray()], ["update", abc], ["finish"]])
	_hmac("an empty update", [["start", SHA256, key], ["update", PackedByteArray()], ["update", abc], ["finish"]])
	_hmac("update before start", [["update", abc], ["finish"]])
	_hmac("finish before start", [["finish"]])
	_hmac("start twice", [["start", SHA256, key], ["start", SHA1, key], ["update", abc], ["finish"]])
	_hmac("finish twice", [["start", SHA256, key], ["update", abc], ["finish"], ["finish"]])
	_hmac("start again after finish", [["start", SHA256, key], ["update", abc], ["finish"], ["start", SHA1, key], ["update", abc], ["finish"]])
	_hmac("a hash type out of range", [["start", 3, key], ["update", abc], ["finish"]])
	var ctx := HMACContext.new()
	ctx.start(SHA256, key)
	ctx.update(one)
	ctx.update(two)
	if ctx.finish() != _crypto.hmac_digest(SHA256, key, one + two):
		_bad.append("HMACContext in two parts is not hmac_digest of the whole")
	var big := _bytes("hmac input", 1000)
	_hd("SHA-256, a key of 1 byte (0, as cloud.gd's echo tag without a room key)", SHA256, PackedByteArray([0]), "x".to_utf8_buffer())
	_hd("SHA-256, a key of 32 bytes, 1000 bytes", SHA256, key, big)
	_hd("SHA-256, a key of 64 bytes (one block)", SHA256, _bytes("block key", 64), abc)
	_hd("SHA-256, a key of 65 bytes", SHA256, _bytes("block key", 65), abc)
	_hd("SHA-256, a key of 200 bytes", SHA256, long_key, abc)
	_hd("SHA-1", SHA1, _bytes("sha1 key", 20), abc)
	_hd("MD5", MD5, _bytes("md5 key", 16), abc)
	_hd("an empty key", SHA256, PackedByteArray(), abc)
	_hd("an empty message", SHA256, key, PackedByteArray())
	_hd("a hash type out of range", 3, key, abc)


## A HMACContext driven call by call (op<n> fields as in _aes).
func _hmac(name: String, calls: Array) -> void:
	var ctx := HMACContext.new()
	var d := {"name": name}
	for call: Array in calls:
		var op := ""
		match String(call[0]):
			"start":
				op = "start:%d:%s:%d" % [call[1], (call[2] as PackedByteArray).hex_encode(), ctx.start(call[1], call[2])]
			"update":
				op = "update:%s:%d" % [(call[1] as PackedByteArray).hex_encode(), ctx.update(call[1])]
			"finish":
				op = "finish:" + ctx.finish().hex_encode()
		d["op%d" % d.size()] = op
	_case("hmac", d)


func _hd(name: String, t: int, key: PackedByteArray, msg: PackedByteArray) -> void:
	_case("hmac_digest", {"name": name, "hash": t, "key_hex": key, "msg_hex": msg, "out_hex": _crypto.hmac_digest(t, key, msg)})


## Random bytes (only their count), constant_time_compare, and what every key Godot makes is like.
func _other_cases() -> void:
	for size: int in [0, 1, 16, 32, 80, 4096, -1]:
		_case("random", {"name": "%d bytes" % size, "size": size, "out_size": _crypto.generate_random_bytes(size).size()})
	if _crypto.generate_random_bytes(16) == _crypto.generate_random_bytes(16):
		_bad.append("generate_random_bytes gave the same 16 bytes twice")
	var a := "compare".sha256_buffer()
	_ctc("equal", a, a.duplicate())
	_ctc("the last bit differs", a, _flip(a, 31, 0x01))
	_ctc("the first bit differs", a, _flip(a, 0, 0x80))
	_ctc("shorter", a, a.slice(0, 31))
	_ctc("longer", a, a + PackedByteArray([0]))
	_ctc("both empty", PackedByteArray(), PackedByteArray())
	_ctc("empty and one byte", PackedByteArray(), PackedByteArray([0]))
	var t0 := Time.get_ticks_msec()
	var key := _crypto.generate_rsa(2048)
	var ms := Time.get_ticks_msec() - t0
	var c: Variant = _cloud.new()
	c._use_key(key)
	var ints := _ints(_der(key.save_to_string(false)))
	var n: PackedByteArray = ints[1]
	_case("generate", {"name": "generate_rsa(2048)", "bits": 2048, "public_only": key.is_public_only(),
		"public_len": String(c._pk_pem).length(), "text_ok": _cloud.key_text_ok(c._pk_pem), "e_hex": ints[2],
		"modulus_bytes": _mag(n), "modulus_top_bit": (n[n.size() - _mag(n)] & 0x80) != 0, "modulus_odd": (n[n.size() - 1] & 1) == 1})
	c.free()
	print("make_crypto: Godot's generate_rsa(2048) took %d ms" % ms)
	# The sizes generate_rsa refuses (mbedtls_rsa_gen_key: null), and the smallest it makes. (Nothing above 8192
	# bits is tried: such a key takes minutes to make, and save_to_string could not write it.)
	for bits: int in [2047, 1022, 512, 0, -2048, 1024]:
		var made := _crypto.generate_rsa(bits)
		var g := {"name": "generate_rsa(%d)" % bits, "bits": bits, "made": made != null}
		if made != null:
			var parts := _ints(_der(made.save_to_string(false)))
			g["e_hex"] = parts[2]
			g["modulus_bytes"] = _mag(parts[1])
		_case("generate_size", g)


func _ctc(name: String, a: PackedByteArray, b: PackedByteArray) -> void:
	_case("ctc", {"name": name, "a_hex": a, "b_hex": b, "ok": _crypto.constant_time_compare(a, b)})


# ---------------------------------------------------------------- sealed packets

## cloud.gd _seal, as a match room and a group's room seal every message (and net_security_unit.gd's group and team
## cases): the packets Godot made for fixed keys, which the C# must open as _unseal does and make again from the
## same IV. A packet's IV is random: the last run's packet is kept while Godot still opens it to the same JSON.
func _seal_cases() -> void:
	var aes := _bytes("room aes", 32)
	var mac := _bytes("room mac", 32)
	var c: Node = _clouds[0]
	var from := String(c.my_id)
	var sealed := {
		"a group heartbeat": [{"k": "gbeat"}, 1],
		"a chat line in unicode": [{"k": "gchat", "x": _unicode(), "ts": TS}, 2],
		"a counter past 2^40": [{"k": "ev", "e": "bye", "d": []}, 1 << 41],
		"JSON of whole blocks (a whole block of padding)": [_padded_to(0, from, 3), 3],
		"JSON one byte short of whole blocks (one byte of padding)": [_padded_to(15, from, 4), 4],
		"a long chat line (46 blocks)": [{"k": "gchat", "x": "w".repeat(640), "ts": TS}, 5],
	}
	for name: String in sealed:
		var d: Dictionary = (sealed[name][0] as Dictionary).duplicate(true)
		var n: int = sealed[name][1]
		var packet: PackedByteArray = c._seal(d, from, n, aes, mac)
		var plain := JSON.stringify(d).to_utf8_buffer()      # (_seal put "f" and "n" in d, then stringified it)
		var old := _kept_seal(name, aes, mac, plain)
		if not old.is_empty():
			packet = old
		var opened: Dictionary = c._unseal(packet, aes, mac)
		if _open(packet, aes, mac) != plain or String(opened.get("f", "")) != from or int(opened.get("n", -1)) != n:
			_bad.append("seal %s: _unseal does not give back what _seal sealed" % name)
		if packet.size() != 1 + 16 + (plain.size() / 16 + 1) * 16 + 32:
			_bad.append("seal %s: the packet is not 0x01 | IV | CBC | HMAC" % name)
		_case("seal", {"name": name, "aes_hex": aes, "mac_hex": mac, "from": from, "n": n, "plain_hex": plain,
			"packet_hex": packet})
	if c._seal({"k": "gbeat"}, from, 1, aes, mac) == c._seal({"k": "gbeat"}, from, 1, aes, mac):
		_bad.append("seal: two packets of one message are the same (the IV is not random)")


## A chat message whose sealed JSON (with "f" = from and "n" = n) is `rest` bytes past whole blocks.
static func _padded_to(rest: int, from: String, n: int) -> Dictionary:
	for size in 64:
		var d := {"k": "gchat", "x": "w".repeat(size), "ts": TS}
		var probe := d.duplicate()
		probe["f"] = from
		probe["n"] = n
		if JSON.stringify(probe).to_utf8_buffer().size() % 16 == rest:
			return d
	return {}


## The last run's packet of this case, while it still opens with these keys to `plain`.
func _kept_seal(name: String, aes: PackedByteArray, mac: PackedByteArray, plain: PackedByteArray) -> PackedByteArray:
	var old: Dictionary = _old.get("seal||%s" % name, {})
	if String(old.get("plain_hex", "-")) != plain.hex_encode() or String(old.get("aes_hex", "")) != aes.hex_encode() \
			or String(old.get("mac_hex", "")) != mac.hex_encode():
		return PackedByteArray()
	var packet := String(old.get("packet_hex", "")).hex_decode()
	return packet if _open(packet, aes, mac) == plain else PackedByteArray()


## What cloud.gd _unseal decrypts in a packet (the JSON's bytes without the padding), or nothing when its HMAC
## or its padding is wrong: Godot's own AESContext and HMAC, step by step as _unseal takes them.
func _open(packet: PackedByteArray, aes: PackedByteArray, mac: PackedByteArray) -> PackedByteArray:
	if packet.size() < 1 + 16 + 16 + 32 or packet[0] != 1 or (packet.size() - 49) % 16 != 0:
		return PackedByteArray()
	var body := packet.slice(0, packet.size() - 32)
	if not _crypto.constant_time_compare(_crypto.hmac_digest(SHA256, mac, body), packet.slice(packet.size() - 32)):
		return PackedByteArray()
	var ctx := AESContext.new()
	ctx.start(CBC_D, aes, body.slice(1, 17))
	var plain := ctx.update(body.slice(17))
	ctx.finish()
	var pad := plain[plain.size() - 1]
	if pad < 1 or pad > 16:
		return PackedByteArray()
	return plain.slice(0, plain.size() - pad)


# ---------------------------------------------------------------- output

## One case line: its kind, then name=value fields (no tab or line end inside a value).
func _case(kind: String, fields: Dictionary) -> void:
	var parts := PackedStringArray([kind])
	for k: String in fields:
		var v: Variant = fields[k]
		var s := ""
		match typeof(v):
			TYPE_BOOL:
				s = "true" if v else "false"
			TYPE_PACKED_BYTE_ARRAY:
				s = (v as PackedByteArray).hex_encode()
			_:
				s = str(v)
		if s.contains("\t") or s.contains("\n") or s.contains("\r") or k.contains("="):
			_bad.append("%s %s: the field %s does not fit on one line" % [kind, fields.get("name", ""), k])
		parts.append(k + "=" + s)
	_lines.append("\t".join(parts))
	_cases += 1


## A text a case gave back: by name when it is a key's own text, the case's input or "", else in hex.
func _named(field: String, text: String, input: String) -> Dictionary:
	for i in KEYS:
		if text == _pk[i]:
			return {field: "key%d_public" % (i + 1)}
		if text == _priv[i]:
			return {field: "key%d_private" % (i + 1)}
	if text == "":
		return {field: "empty"}
	if text == input:
		return {field: "input"}
	return {field + "_hex": _hx(text)}


func _write() -> int:
	for name: String in _files:
		var f := FileAccess.open(_out.path_join(name), FileAccess.WRITE)
		if f == null:
			printerr("make_crypto: cannot write %s" % name)
			return 1
		f.store_string(_files[name])
		f.close()
	print("make_crypto: wrote %d files (%d cases) at the pin %s" % [_files.size(), _cases, PIN])
	return 0


func _compare() -> int:
	var differ := 0
	for name: String in _files:
		var path := _out.path_join(name)
		var have := FileAccess.get_file_as_string(path) if FileAccess.file_exists(path) else ""
		if have != String(_files[name]):
			differ += 1
			printerr("make_crypto: %s is not what Godot gives (%s)" % [name, _first_difference(have, _files[name])])
	if differ > 0:
		printerr("make_crypto: check FAILED: %d of %d files differ" % [differ, _files.size()])
		return 1
	print("make_crypto: check passed: %d files (%d cases) are what Godot gives at the pin %s" % [_files.size(), _cases, PIN])
	return 0


static func _first_difference(have: String, want: String) -> String:
	var a := have.split("\n")
	var b := want.split("\n")
	for i in maxi(a.size(), b.size()):
		var x := a[i] if i < a.size() else "(no line)"
		var y := b[i] if i < b.size() else "(no line)"
		if x != y:
			var name := ""
			for part in y.split("\t"):
				if part.begins_with("name="):
					name = ", " + part.substr(5)
			return ("line %d: %s%s" % [i + 1, y.get_slice("\t", 0), name]).left(120)
	return "?"


# ---------------------------------------------------------------- DER, PEM and small helpers

## The DER inside a PEM text as this game writes it (the base64 lines between the header and the footer).
static func _der(pem: String) -> PackedByteArray:
	var lines := pem.split("\n", false)
	return Marshalls.base64_to_raw("".join(lines.slice(1, lines.size() - 1)))


## [tag, content size, content start] of the DER element at `at`.
static func _tl(der: PackedByteArray, at: int) -> Array:
	var size := int(der[at + 1])
	var start := at + 2
	if size & 0x80:
		var count := size & 0x7f
		size = 0
		for i in count:
			size = (size << 8) | der[start + i]
		start += count
	return [der[at], size, start]


## [content start, content size] of each element inside the SEQUENCE that starts `der`.
static func _spans(der: PackedByteArray) -> Array:
	var out := []
	var outer := _tl(der, 0)
	var at: int = outer[2]
	while at < int(outer[2]) + int(outer[1]):
		var tl := _tl(der, at)
		out.append([tl[2], tl[1]])
		at = int(tl[2]) + int(tl[1])
	return out


## The contents of an RSAPrivateKey's INTEGERs (version, n, e, d, p, q, dp, dq, qinv) as its DER has them.
static func _ints(der: PackedByteArray) -> Array:
	var out := []
	for span: Array in _spans(der):
		out.append(der.slice(span[0], int(span[0]) + int(span[1])))
	return out


## A number's size in bytes (DER's sign byte and any other leading 0 not counted).
static func _mag(v: PackedByteArray) -> int:
	var i := 0
	while i < v.size() - 1 and v[i] == 0:
		i += 1
	return v.size() - i


## A DER INTEGER as mbedtls writes one: the shortest big-endian form, a 0 byte first when the top bit is set.
static func _int_der(v: PackedByteArray) -> PackedByteArray:
	var m := v.slice(v.size() - _mag(v))
	if m[0] & 0x80:
		m.insert(0, 0)
	return _tlv(0x02, m)


static func _tlv(tag: int, content: PackedByteArray) -> PackedByteArray:
	var size := content.size()
	var out := PackedByteArray([tag])
	if size < 0x80:
		out.append(size)
	elif size < 0x100:
		out.append_array(PackedByteArray([0x81, size]))
	elif size < 0x10000:
		out.append_array(PackedByteArray([0x82, size >> 8, size & 0xff]))
	else:
		out.append_array(PackedByteArray([0x83, size >> 16, (size >> 8) & 0xff, size & 0xff]))
	out.append_array(content)
	return out


## A SubjectPublicKeyInfo (the DER of a PUBLIC KEY block) of the modulus n and exponent e.
static func _spki(n: PackedByteArray, e: PackedByteArray) -> PackedByteArray:
	return _spki_of(_int_der(n) + _int_der(e))


static func _spki_of(rsa_body: PackedByteArray) -> PackedByteArray:
	return _tlv(0x30, RSA_ALG.hex_decode() + _tlv(0x03, PackedByteArray([0]) + _tlv(0x30, rsa_body)))


## A PKCS#8 PrivateKeyInfo around a PKCS#1 RSAPrivateKey.
static func _pkcs8(pkcs1: PackedByteArray) -> PackedByteArray:
	return _tlv(0x30, "020100".hex_decode() + RSA_ALG.hex_decode() + _tlv(0x04, pkcs1))


## A PEM block as Godot writes one: base64 in lines of 64, LF line ends, a line end after the footer.
static func _pem(label: String, der: PackedByteArray) -> String:
	return _wrap("-----BEGIN %s-----\n" % label, Marshalls.raw_to_base64(der), 64, "-----END %s-----\n" % label)


static func _wrap(head: String, b64: String, width: int, foot: String) -> String:
	var out := head
	for at in range(0, b64.length(), width):
		out += b64.substr(at, width) + "\n"
	return out + foot


static func _flip(v: PackedByteArray, at: int, mask: int) -> PackedByteArray:
	var out := v.duplicate()
	out[at] = out[at] ^ mask
	return out


## An RSAPrivateKey of these INTEGER contents (as they are: no sign byte added or taken away), then `more`.
static func _rsa_priv(contents: Array, more := PackedByteArray()) -> PackedByteArray:
	var body := PackedByteArray()
	for v: PackedByteArray in contents:
		body.append_array(_tlv(0x02, v))
	return _tlv(0x30, body + more)


## A copy of `values` with the one at `at` replaced.
static func _with(values: Array, at: int, v: PackedByteArray) -> Array:
	var out := values.duplicate()
	out[at] = v
	return out


## A DER element whose length takes `count` bytes after the 0x80 + count byte (longer than DER's shortest).
static func _tlv_n(tag: int, content: PackedByteArray, count: int) -> PackedByteArray:
	var out := PackedByteArray([tag, 0x80 + count])
	for i in range(count - 1, -1, -1):
		out.append((content.size() >> (8 * i)) & 0xff if i < 8 else 0)
	return out + content


static func _filled(size: int, value: int) -> PackedByteArray:
	var out := PackedByteArray()
	out.resize(size)
	out.fill(value)
	return out


## A private key's text with the RFC 1421 lines of an encrypted block after its header (no key decrypts it).
static func _encrypted(priv: String) -> String:
	var at := priv.find("\n") + 1
	return priv.left(at) + "Proc-Type: 4,ENCRYPTED\nDEK-Info: AES-128-CBC,00112233445566778899AABBCCDDEEFF\n\n" + priv.substr(at)


static func _zeros(size: int) -> PackedByteArray:
	var out := PackedByteArray()
	out.resize(size)
	out.fill(0)
	return out


## `size` bytes made from a label (SHA-256 of "<label> 0", "<label> 1", ...): the same every run.
static func _bytes(label: String, size: int) -> PackedByteArray:
	var out := PackedByteArray()
	var i := 0
	while out.size() < size:
		out.append_array(("%s %d" % [label, i]).sha256_buffer())
		i += 1
	return out.slice(0, size)


static func _digest(t: int, data: PackedByteArray) -> PackedByteArray:
	var ctx := HashingContext.new()
	ctx.start(t)
	ctx.update(data)
	return ctx.finish()


static func _hx(text: String) -> String:
	return text.to_utf8_buffer().hex_encode()


## A base64 text with the character at `at` changed to another base64 character.
static func _swap(text: String, at: int) -> String:
	return text.left(at) + ("B" if text[at] == "A" else "A") + text.substr(at + 1)


## "Wolf Arena", a check mark, a Hindi greeting and a wolf face (3- and 4-byte UTF-8; the face is one
## character in Godot, two UTF-16 units in C#).
static func _unicode() -> String:
	var text := "Wolf Arena " + char(0x2713) + " "
	for code: int in [0x0928, 0x092E, 0x0938, 0x094D, 0x0924, 0x0947]:
		text += char(code)
	return text + " " + char(0x1F43A)


func _text_ok(text: String, strict: bool) -> bool:
	var was: bool = _cloud.key_texts_strict
	_cloud.key_texts_strict = strict
	var ok: bool = _cloud.key_text_ok(text)
	_cloud.key_texts_strict = was
	return ok


## net_security_unit.gd's made-up key text (_fake("nobody")): a key's fixed start and end around bytes
## that are no key's; it passes every cheap test and no signature check.
func _fake_pk() -> String:
	var unit: Variant = load("res://tests/net_security_unit.gd").new()
	return String(unit._fake("nobody")[1])
