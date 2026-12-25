class_name Lan
extends Cloud
## PLAY WITHOUT INTERNET: LONE WOLF 1 vs 1 between two phones on the same Wi-Fi, or on one phone's
## hotspot that the other joins (mobile data can stay off). Nothing of who plays leaves the local
## network as far as this phone's addresses tell (the HOST's beacon goes to its private networks'
## broadcasts; broadcast_addresses says where that guess fails) and there is no server: the HOST
## phone listens, the JOIN phone connects to it. Lives under Game (Game.lan_service()), so the
## session outlives the scene change into the arena.
##
## It is a Cloud whose room runs over the local network instead of the relay: the arena reaches it
## as Game.session, and everything a match does (state 20 a second, events, the room ping, chat,
## voice, the limits on what the other phone may send, the keep-alive while a match loads, silence
## = "left", away = "connection lost") is Cloud's own code. Only finding the other phone, pairing
## and the transport are here.
##
## Finding: HOST opens a TCP port and says so on UDP port DISCOVERY_PORT once a second (broadcast to
## its private networks' /24s, to 255.255.255.255 only when it has none: {lw, t "host", id, name,
## outfit, public key, port, nonce, v: the game's version, caps}); JOIN listens there, asks too
## ("seek", to 255.255.255.255 as well: a random number made for each JOIN and the version, never the
## player id, so a phone that only looks for games tells the network nothing of who plays on it;
## a host answers straight back) and lists the hosts it hears (read_beacon checks each). A host of
## another protocol (another version of the game) is listed as UPDATE NEEDED and cannot be joined;
## a host that hears a JOIN of another protocol tells its player (other_version_looking).
## Pairing: the host shows a PAIRING CODE (CODE_DIGITS digits) and its #TAG. The guest picks the
## host, types the code and connects: its "pair" message carries a fresh 32-byte secret encrypted
## with the host's public key (RSA), its own public key and a signature with it (its id is the hash
## of that key, as online), its caps and an HMAC tag with a key stretched from the code
## (pairing_key). The host checks one try a second (WRONG_GAP_MS) and refuses a wrong code (after
## MAX_TRIES wrong ones it shows a new code and checks no try for LOCK_MS), a bad signature, key or
## id, an old nonce and a blocked player. A pairing that checks out is not let in yet: it takes the
## host's one "asking" slot, the guest is told to wait ("wait") and the host's player sees "<NAME>
## #<TAG> WANTS TO PLAY" with ACCEPT and NO (answer_guest; NO by itself after ACCEPT_WAIT_MS). So
## nobody plays without the host's OK, and the two tags (each screen shows its own and the other
## phone's) let the players spot a phone in between. On ACCEPT ("ok") both make the room's AES-256
## and HMAC keys from the secret and the code (room_keys): from then on every message is a Cloud room
## message (AES-256-CBC + HMAC-SHA256, a counter against replays), one frame on the TCP connection
## (2-byte length, then the bytes; TCP keeps them in order, as the relay does). Frames go out without
## ever holding the game (a queue sent with put_partial_data; more than MAX_QUEUE waiting: the other
## phone stopped taking them, connection lost). Others on the same Wi-Fi see the hosts' names,
## outfits and versions, never a match. What comes from the network is read quietly (read_json):
## junk prints nothing.
## A phone whose Wi-Fi address went away in a match ends it as "connection lost" (it is the one that
## dropped out); a closed connection is the other phone leaving.

signal hosts_changed                   # the JOIN list changed
signal pair_failed(why: String)        # this phone's JOIN was refused: "code" (wrong), "busy", "declined" (the
                                       # host said NO), "slow" (it did not answer in time), "gone"
signal code_changed                    # the host shows a new pairing code
signal ask_changed                     # HOST: a guest asks to play (asking) or that ask is over (last_ask)

const DISCOVERY_PORT := 47790
const GAME_PORT := 47791
## The wire contract's number ("lw" in every discovery and pairing message): phones of two numbers
## never pair, each lists the other as UPDATE NEEDED. 2: up to 1.13.0. 3: the gun numbers of
## Weapons.NUMBERS_V 2 (never reached players; see Cloud.same_numbers). 4 (1.14.1): the host's
## ACCEPT ("wait" before "ok"), the version ("v") and the optional features ("caps") in the beacon
## and the pairing, seeks without the player id ("n"), the wrong-code lock. From 4 on an optional
## feature goes through CAPS, not a new number; Godot keeps the numbers below 100 (the Unity game's
## start at 100, so the two engines never pair). 5: the gun numbers of Weapons.NUMBERS_V 3,
## 6: of 4.
const PROTOCOL := 6
const CODE_DIGITS := 4
const MAX_TRIES := 5                   # wrong codes before the host shows a new one (and locks the tries)
const HOST_TIMEOUT_MS := 4500          # a host not heard this long leaves the JOIN list
const PAIR_WAIT_MS := 5000             # a connection that has not paired by then is closed
const ACCEPT_WAIT_MS := 20000          # the host's ACCEPT prompt says NO by itself after this
const WRONG_GAP_MS := 1000             # the host checks one pairing try a second
const LOCK_MS := 30000                 # after MAX_TRIES wrong codes no try is checked this long
const MAX_QUEUE := 256 * 1024          # bytes waiting for the other phone to take them: more = connection lost
const MAX_DATAGRAM := 1400
const MAX_HOSTS := 16
const MAX_PENDING := 4
const STRETCH := 2000                  # HMAC rounds from the code to the pairing key
## The optional features this build has (P4 "caps": a phone uses one only when both phones list
## it; unknown ones are ignored): none yet.
const CAPS: Array[String] = []
const CAPS_MAX := 16                   # a caps list has at most so many, each a short lower-case word

var role := ""                         # "", "host" (HOST: shows the code) or "join" (JOIN: lists the hosts)
var code := ""                         # the pairing code this phone shows as the host
## JOIN: id -> {"name", "bundle", "pk", "ip", "port", "nonce", "v", "caps", "seen"}; a host of another
## protocol {"name", "proto", "v", "update": true, "ip", "seen"} (UPDATE NEEDED, never joined).
var hosts := {}
## The protocol this phone speaks (PROTOCOL; an automated run may say another: LW_LAN_PROTO).
var proto := PROTOCOL
## HOST: the guest whose pairing checked out and that waits for this player's ACCEPT ({}: none):
## {"tcp", "rx" (what it sent after its pairing), "who" {id, name, bundle}, "keys", "caps", "t" (since)}.
var asking := {}
var last_ask := {}                     # HOST: how the last ask ended: {"name", "why": "ok", "declined", "slow", "busy", "gone"}
var waiting_accept := false            # JOIN: the host asks its player first (it said "wait")
var refused_by := ""                   # JOIN: the name of the host that said no last
var lock_until := 0                    # HOST: after MAX_TRIES wrong codes no try is checked before this (ticks ms)
var other_seek_ms := 0                 # HOST: when a JOIN of another protocol was heard last (ticks ms)
var session_caps: Array[String] = []   # the optional features both phones of this pairing list
## Ports hellos go to and the one this phone listens on (tests run two copies on one machine).
var dest_ports: Array[int] = [DISCOVERY_PORT]
var listen_port := DISCOVERY_PORT
var game_port := GAME_PORT
var _udp: PacketPeerUDP
var _server: TCPServer
var _server_port := 0
var _tcp: StreamPeerTCP                # the connection to the other phone (pairing, then the match)
var _rxb := PackedByteArray()
var _outq: Array[PackedByteArray] = [] # frames waiting to go out (the connection not open yet, or full for now)
var _outq_off := 0                     # bytes of _outq's first frame already sent
var _outq_bytes := 0                   # bytes waiting in _outq
var _pending: Array = []               # HOST: [{"tcp", "rx", "t"}] connections that have not paired yet
var _nonce := ""
var _tries := 0
var _next_check_ms := 0                # HOST: the next pairing try is checked from then on (WRONG_GAP_MS)
var _seek_n := ""                      # JOIN: this search's random number (its seeks carry it, never the player id)
var _beacon_t := 0.0
var _mlock: Object = null
var _my_ip := ""                       # this phone's local address in the match
var _peer_ip := ""                     # the other phone's
var _ip_t := 0.0
var _want := ""                        # HOST or JOIN tapped before this phone's key was ready
var _ok := false                       # the host took this phone's pairing (it says "ok")


func _ready() -> void:
	name = "Lan"
	process_mode = Node.PROCESS_MODE_ALWAYS
	status = "offline"
	# (automated runs only: a phone of another version, tools/qa/run_checks.sh's lan_proto)
	var other := OS.get_environment("LW_LAN_PROTO")
	if Game.autotest != "" and other.is_valid_int() and int(other) > 0:
		proto = int(other)


## The player id and key are the ones the online mode uses (made once, kept on the phone).
func _identity() -> bool:
	if _key == null:
		var cloud := Game.cloud_service()
		cloud.prepare_identity()
		if cloud._key != null:
			_use_key(cloud._key)
	return _key != null


# ---------------------------------------------------------------- HOST / JOIN

## HOST: a new pairing code, the game port open, the beacon on.
func host() -> bool:
	if in_session or _room != "":
		return false
	stop()
	if not _identity():
		_want = "host"           # (the key is being made: a first run that never went online)
		return true
	if not _open_udp(true):
		return false
	_server = TCPServer.new()
	_server_port = 0
	for p in range(game_port, game_port + 6):
		if _server.listen(p) == OK:
			_server_port = p
			break
	if _server_port == 0:
		_server = null
		stop()
		return false
	role = "host"
	_new_code()
	_beacon_t = 0.0
	return true


## JOIN: listens for hosts (and asks for them once a second).
func seek() -> bool:
	if in_session or _room != "":
		return false
	stop()
	if not _identity():
		_want = "join"
		return true
	if not _open_udp(false):
		return false
	role = "join"
	hosts.clear()
	_seek_n = _crypto.generate_random_bytes(8).hex_encode()     # (new for each JOIN: nothing ties two searches)
	_beacon_t = 0.0
	return true


## Back to neither: discovery and the game port close. A match (or the pairing in progress) is
## not touched: end_session / _leave_room end those.
func stop() -> void:
	role = ""
	_want = ""
	code = ""
	hosts.clear()
	if not asking.is_empty():
		_end_ask("busy")                 # (this phone stopped hosting)
	for c: Dictionary in _pending:
		(c.tcp as StreamPeerTCP).disconnect_from_host()
	_pending.clear()
	if _server:
		_server.stop()
		_server = null
	if _udp:
		_udp.close()
		_udp = null
	_multicast_lock(false)


func _new_code() -> void:
	code = new_code()
	_nonce = _crypto.generate_random_bytes(16).hex_encode()
	_tries = 0
	code_changed.emit()


static func new_code() -> String:
	var b := Crypto.new().generate_random_bytes(4)
	var n := (b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]) % int(pow(10, CODE_DIGITS))
	return str(n).pad_zeros(CODE_DIGITS)


## The discovery socket: the host must have DISCOVERY_PORT (guests ask there); a guest that cannot
## get it (another app holds it) still finds hosts by asking from any port.
func _open_udp(must_listen: bool) -> bool:
	_udp = PacketPeerUDP.new()
	if _udp.bind(listen_port) != OK:
		_udp = PacketPeerUDP.new()
		if must_listen or _udp.bind(0) != OK:
			_udp = null
			return false
	_udp.set_broadcast_enabled(true)
	_multicast_lock(true)
	return true


## This phone's address on the local network ("" when it is on none: no Wi-Fi, no hotspot).
static func local_address() -> String:
	for a in IP.get_local_addresses():
		if a.begins_with("192.168.") or a.begins_with("10.") or _private_172(a):
			return a
	return ""


static func _private_172(a: String) -> bool:
	var parts := a.split(".")
	return parts.size() == 4 and parts[0] == "172" and int(parts[1]) >= 16 and int(parts[1]) <= 31


## Where a broadcast goes, from this phone's addresses (`addrs`): each private network's /24
## broadcast (a phone's hotspot does not route 255.255.255.255 on every Android version) and the
## limited broadcast 255.255.255.255 (`limited`: a JOIN's seek, a random number and the version only,
## so a Wi-Fi that is no /24 still finds its hosts by seek and answer). The HOST's beacon (its id,
## name and key) goes there only when there is no private /24: 255.255.255.255 leaves on the network
## of the phone's default route, its mobile data on a hotspot phone that shares it or when the Wi-Fi
## has no internet (MI-2). Where the guess fails: a private address that mobile data or a VPN gave
## (some carriers and VPN apps use 10.x) passes for a local network too, so its /24 gets the beacon
## as well, and a HOST with no private address at all beacons to 255.255.255.255; only Android's own
## list of networks tells a Wi-Fi or hotspot from the rest.
## Automated runs (two copies on one machine) add 127.0.0.1.
static func broadcast_addresses(addrs: PackedStringArray = IP.get_local_addresses(), limited := true) -> PackedStringArray:
	var out := PackedStringArray()
	for a in addrs:
		var parts := a.split(".")
		if parts.size() == 4 and (a.begins_with("192.168.") or a.begins_with("10.") or _private_172(a)):
			var b := "%s.%s.%s.255" % [parts[0], parts[1], parts[2]]
			if not b in out:
				out.append(b)
	if limited or out.is_empty():
		out.insert(0, "255.255.255.255")
	if Game.autotest != "":
		out.append("127.0.0.1")
	return out


# ---------------------------------------------------------------- discovery packets

func beacon() -> Dictionary:
	return {"lw": proto, "t": "host", "id": my_id, "name": String(Game.profile.name), "bundle": String(Game.profile.bundle),
		"pk": _pk_pem, "port": _server_port, "nonce": _nonce, "v": app_version(), "caps": CAPS.duplicate()}


## JOIN's question "who hosts here?": this search's random number and the game's version, never the
## player id (a host answers with its beacon; a host of another version tells its player).
func seek_msg() -> Dictionary:
	return {"lw": proto, "t": "seek", "n": _seek_n, "v": app_version()}


## The game's version as the beacon and the seek give it (a phone of another protocol shows it
## next to UPDATE NEEDED).
static func app_version() -> String:
	return version_text(ProjectSettings.get_setting("application/config/version", ""))


## A version text from the network: up to 16 of 0-9, A-Z, a-z, ".", "-" and "+"; "" for anything else.
static func version_text(v: Variant) -> String:
	if typeof(v) != TYPE_STRING or String(v).length() > 16:
		return ""
	for ch in String(v):
		if not ((ch >= "0" and ch <= "9") or (ch >= "a" and ch <= "z") or (ch >= "A" and ch <= "Z") or ch in [".", "-", "+"]):
			return ""
	return String(v)


## A JSON object from the network, read without a sound: {} for anything else. Every message of
## this game is plain ASCII (names are cleaned to A-Z, digits and a few signs; keys, ids, codes and
## versions are ASCII), so bytes that are not (or a NUL) are dropped unread: the engine prints an
## error for each bad UTF-8 sequence it decodes and for JSON that does not parse (JSON.parse_string),
## and a stranger's junk on the Wi-Fi would fill the log. The ASCII read and a JSON instance's
## parse() print nothing; what the parse would print about (_numbers_tame: a number too big to read,
## the escape \u0000) is dropped before it.
static func read_json(b: PackedByteArray) -> Dictionary:
	var text := b.get_string_from_ascii()
	if text.length() != b.size() or text.to_utf8_buffer().size() != b.size() or not _numbers_tame(text):
		return {}
	var j := JSON.new()
	if j.parse(text) != OK or not j.data is Dictionary:
		return {}
	return j.data as Dictionary


## Whether a JSON text holds nothing the engine prints about as it reads it: every number outside
## the strings is at most 24 characters with an exponent of at most two digits (the engine warns
## "Exponent too high" for 1e999 or a 600-digit number as it reads it), and no string holds the
## escape \u0000 (the engine prints "Unexpected NUL character" for each one it reads: a stranger's
## datagram full of them printed a line per escape, hundreds a datagram, and stalled HOST and JOIN;
## every other escape, a lone surrogate included, it reads or refuses without a word). The game's
## own messages carry only small whole numbers and never a NUL; a string (a key, an id, a code) may
## hold any digits. One pass from left to right, so a stranger's packet costs no more than its
## length whatever it holds (a search that started again at every quote of a string never closed
## cost the square of it): a string runs to its closing quote (a backslash takes the next character
## with it, so an escaped backslash before u0000 is plain text; one never closed runs to the end,
## and the parse refuses it); a run of 0-9 + - . e E outside the strings is a number, and its
## exponent is what follows its first e, less the signs right after that e.
static func _numbers_tame(text: String) -> bool:
	var in_string := false
	var escaped := false
	var zeros := -1                        # after a \u in a string: the 0s right after it (-1: not after one)
	var run := 0                           # the number being read: its characters so far
	var exponent := -1                     # its exponent's (-1: no e yet)
	for c: int in text.to_ascii_buffer():
		if in_string:
			if zeros >= 0:
				zeros = zeros + 1 if c == 0x30 else -1      # 0
				if zeros == 4:
					return false           # \u0000
			if escaped:
				escaped = false
				if c == 0x75:              # u
					zeros = 0
			elif c == 0x5C:                # \
				escaped = true
			elif c == 0x22:                # "
				in_string = false
		elif (c >= 0x30 and c <= 0x39) or c == 0x2B or c == 0x2D or c == 0x2E or c == 0x45 or c == 0x65:     # 0-9 + - . E e
			run += 1
			if exponent < 0:
				if c == 0x45 or c == 0x65:
					exponent = 0
			elif exponent > 0 or (c != 0x2B and c != 0x2D):
				exponent += 1
			if run > 24 or exponent > 2:
				return false
		else:
			run = 0
			exponent = -1
			in_string = c == 0x22
	return true


## A message's kind, its "t" ("" when it has none or it is not text: comparing a number with text
## would stop the script).
static func _kind(d: Dictionary) -> String:
	var t: Variant = d.get("t")
	return String(t) if typeof(t) == TYPE_STRING else ""


## The protocol a message says ("lw": a whole number from 1 up), -1 when it says none.
static func _protocol_of(d: Dictionary) -> int:
	var v: Variant = d.get("lw")
	return int(v) if _whole(v, 1.0, 9999.0) else -1


## A host's beacon from the network, checked: {} unless every field is right. Of this phone's
## protocol (`mine`): the id is the hash of the key it carries, a key of the one form this game writes
## (Cloud.key_text_ok: one key, one id), the name cleaned, the outfit known, the port a real one, its
## version and caps read (wrong ones count as none). Of another protocol (another version of the game:
## "lw", "t", "id", "name" and "pk" keep their shape in every one): only {"id", "name", "v", "proto",
## "update": true}, listed as UPDATE NEEDED and never joined.
static func read_beacon(pkt: PackedByteArray, mine := PROTOCOL) -> Dictionary:
	if pkt.size() > MAX_DATAGRAM or pkt.is_empty() or pkt[0] != 0x7B:
		return {}
	var d := read_json(pkt)
	var lw := _protocol_of(d)
	if lw < 0 or _kind(d) != "host":
		return {}
	for k in ["id", "name", "pk"]:
		if typeof(d.get(k)) != TYPE_STRING:
			return {}
	var pk := String(d.pk)
	if pk.length() > 1200 or String(d.id) != pk.sha256_text().left(32):
		return {}
	var who := Game.clean_name(String(d.name).left(64))
	var out := {"id": String(d.id), "name": who if who != "" else "PLAYER", "v": version_text(d.get("v"))}
	if lw != mine:
		out.merge({"proto": lw, "update": true})
		return out
	if not key_text_ok(pk) or typeof(d.get("bundle")) != TYPE_STRING or typeof(d.get("nonce")) != TYPE_STRING \
			or String(d.nonce).length() != 32 or not _whole(d.get("port"), 1024.0, 65535.0):
		return {}
	out.merge({"pk": pk, "port": int(d.port), "nonce": String(d.nonce), "caps": caps_of(d.get("caps")),
		"bundle": String(CharacterModel.bundle_info(String(d.bundle).left(32)).id)})
	return out


## A JOIN's question "who hosts here?" of this phone's protocol and not this phone's own (the
## random number of its last JOIN): answered with the beacon, straight to the asker.
func is_seek(pkt: PackedByteArray) -> bool:
	if pkt.size() > 256 or pkt.is_empty() or pkt[0] != 0x7B:
		return false
	var d := read_json(pkt)
	var n: Variant = d.get("n")
	return _protocol_of(d) == proto and _kind(d) == "seek" and typeof(n) == TYPE_STRING and _hex_ok(String(n), 16) \
		and String(n) != _seek_n


## A JOIN's question from a phone of another protocol (another version of the game): its number,
## else -1. The host does not answer it; it tells its player that both phones need the same update.
func other_seek(pkt: PackedByteArray) -> int:
	if pkt.size() > 256 or pkt.is_empty() or pkt[0] != 0x7B:
		return -1
	var d := read_json(pkt)
	var lw := _protocol_of(d)
	return lw if lw > 0 and lw != proto and _kind(d) == "seek" else -1


static func _number(v: Variant) -> bool:
	return (v is int or v is float) and is_finite(float(v))


## A whole number from `lo` to `hi` (JSON numbers come as floats: one without a fraction counts).
static func _whole(v: Variant, lo: float, hi: float) -> bool:
	return _number(v) and float(v) == floorf(float(v)) and float(v) >= lo and float(v) <= hi


## Exactly `n` lower-case hex digits.
static func _hex_ok(s: String, n: int) -> bool:
	if s.length() != n:
		return false
	for ch in s:
		if not ((ch >= "0" and ch <= "9") or (ch >= "a" and ch <= "f")):
			return false
	return true


## A caps list from the network as it is: a list of at most CAPS_MAX short lower-case words.
static func caps_ok(v: Variant) -> bool:
	if not v is Array or (v as Array).size() > CAPS_MAX:
		return false
	for c: Variant in v as Array:
		if typeof(c) != TYPE_STRING or String(c).is_empty() or String(c).length() > 16:
			return false
		for ch in String(c):
			if not ((ch >= "a" and ch <= "z") or (ch >= "0" and ch <= "9") or ch == "_"):
				return false
	return true


## A caps list from the network (none when it is not one: caps_ok).
static func caps_of(v: Variant) -> Array[String]:
	var out: Array[String] = []
	if caps_ok(v):
		for c: Variant in v as Array:
			out.append(String(c))
	return out


## The features both phones list (theirs and this build's `ours`), in this build's order.
static func shared_caps(theirs: Array, ours: Array = CAPS) -> Array[String]:
	var out: Array[String] = []
	for c: Variant in ours:
		if typeof(c) == TYPE_STRING and String(c) in theirs and not String(c) in out:
			out.append(String(c))
	return out


## HOST: whether the beacon goes out now (and seeks are answered): not while a guest is let in or
## asks this player.
func beaconing() -> bool:
	return role == "host" and _tcp == null and asking.is_empty()


## `d` straight to `ip`:`port`, else to broadcast_addresses on each of dest_ports (`limited` false,
## the beacon: 255.255.255.255 only when there is no private /24).
func _send_datagram(d: Dictionary, ip := "", port := 0, limited := true) -> void:
	if _udp == null:
		return
	var bytes := JSON.stringify(d).to_utf8_buffer()
	if ip != "":
		_udp.set_dest_address(ip, port)
		_udp.put_packet(bytes)
		return
	for addr in broadcast_addresses(IP.get_local_addresses(), limited):
		for p in dest_ports:
			_udp.set_dest_address(addr, p)
			_udp.put_packet(bytes)


func _poll_udp(delta: float, now: int) -> void:
	if _udp == null:
		return
	var n := 0
	while _udp.get_available_packet_count() > 0 and n < 64:
		n += 1
		var pkt := _udp.get_packet()
		var ip := _udp.get_packet_ip()
		var port := _udp.get_packet_port()
		if role == "host":
			if is_seek(pkt):
				if beaconing():
					_send_datagram(beacon(), ip, port)
			elif other_seek(pkt) > 0:
				other_seek_ms = now          # (a phone of another version looks for games: other_version_looking)
		elif role == "join":
			var b := read_beacon(pkt, proto)
			if b.is_empty() or b.id == my_id or Game.is_blocked(String(b.id)):
				continue
			if not hosts.has(b.id) and hosts.size() >= MAX_HOSTS:
				continue
			var was: Dictionary = hosts.get(b.id, {})
			var known: bool = not was.is_empty() and String(was.name) == b.name and String(was.ip) == ip \
				and String(was.get("nonce", "")) == String(b.get("nonce", "")) and was.get("update", false) == b.get("update", false)
			b["ip"] = ip
			b["seen"] = now
			hosts[b.id] = b
			if not known:
				hosts_changed.emit()
	_beacon_t -= delta
	if _beacon_t <= 0.0:
		_beacon_t = 1.0
		if beaconing():
			_send_datagram(beacon(), "", 0, false)       # (on the local networks only: broadcast_addresses)
		elif role == "join":
			_send_datagram(seek_msg())
	if role == "join":
		var gone := []
		for id in hosts:
			if now - int(hosts[id].seen) > HOST_TIMEOUT_MS:
				gone.append(id)
		for id in gone:
			hosts.erase(id)
		if not gone.is_empty():
			hosts_changed.emit()


## HOST: a JOIN of another version was heard lately (its player is told both phones need the same update).
func other_version_looking(now := Time.get_ticks_msec()) -> bool:
	return other_seek_ms > 0 and now - other_seek_ms < HOST_TIMEOUT_MS


# ---------------------------------------------------------------- pairing

## The key the pairing code stretches to (the host's nonce and id make it new for each HOST).
static func pairing_key(pin: String, nonce: String, host_id: String) -> PackedByteArray:
	var c := Crypto.new()
	var k := ("lonewolfarena-lan|%s|%s|%s" % [pin, nonce, host_id]).sha256_buffer()
	for i in STRETCH:
		k = c.hmac_digest(HashingContext.HASH_SHA256, k, nonce.to_utf8_buffer())
	return k


## What a pairing message signs and tags: who asks whom (with the name and outfit it shows), the
## wrapped secret, the host's nonce and the guest's caps (none: an empty last field).
static func pair_text(guest_id: String, host_id: String, box: String, nonce: String, who: String, bundle: String, caps: Array = []) -> String:
	return "lanpair|%s|%s|%s|%s|%s|%s|%s" % [guest_id, host_id, box, nonce, who, bundle, ",".join(PackedStringArray(caps))]


## The room's AES-256 and HMAC keys from the guest's secret and the pairing key: [aes, mac].
static func room_keys(secret: PackedByteArray, pkey: PackedByteArray) -> Array:
	var c := Crypto.new()
	var a := secret.duplicate()
	a.append_array("aes".to_utf8_buffer())
	var m := secret.duplicate()
	m.append_array("mac".to_utf8_buffer())
	return [c.hmac_digest(HashingContext.HASH_SHA256, pkey, a), c.hmac_digest(HashingContext.HASH_SHA256, pkey, m)]


## The guest's "pair" message for a listed host and the code typed: [message, [aes, mac]] ([] when
## the host's key does not load).
func pair_message(h: Dictionary, pin: String) -> Array:
	var pub := CryptoKey.new()
	if pub.load_from_string(String(h.pk), true) != OK:
		return []
	var secret := _crypto.generate_random_bytes(32)
	var wrapped := _crypto.encrypt(pub, secret)
	if wrapped.is_empty():
		return []
	var box := Marshalls.raw_to_base64(wrapped)
	var pkey := pairing_key(pin, String(h.nonce), String(h.id))
	var text := pair_text(my_id, String(h.id), box, String(h.nonce), String(Game.profile.name), String(Game.profile.bundle), CAPS)
	var msg := {"lw": proto, "t": "pair", "id": my_id, "name": String(Game.profile.name),
		"bundle": String(Game.profile.bundle), "pk": _pk_pem, "box": box, "nonce": String(h.nonce), "caps": CAPS.duplicate(),
		"tag": _crypto.hmac_digest(HashingContext.HASH_SHA256, pkey, text.to_utf8_buffer()).hex_encode(),
		"sig": _sign(text)}
	return [msg, room_keys(secret, pkey)]


## The host's check of a "pair" message at `now` (ticks ms): {"ok": true, "who": {id, name, bundle},
## "keys": [aes, mac], "caps": the features both list} or {"ok": false, "why": "code" | "busy" | "bad"
## | "later"}. One try is checked a second: "later" is a try that came within WRONG_GAP_MS of the last
## one checked (nothing of it is checked; _poll_server asks again once the gap is over). A wrong code
## counts towards MAX_TRIES; the last one makes a new code and no try is checked for LOCK_MS ("busy").
## While a guest asks this player (asking) every other is "busy".
func check_pair(d: Dictionary, now := Time.get_ticks_msec()) -> Dictionary:
	for k in ["id", "name", "bundle", "pk", "box", "nonce", "tag", "sig"]:
		if typeof(d.get(k)) != TYPE_STRING or String(d.get(k)).length() > 1200:
			return {"ok": false, "why": "bad"}
	var id := String(d.id)
	if _protocol_of(d) != proto or _kind(d) != "pair" or id == my_id or id != String(d.pk).sha256_text().left(32) \
			or not key_text_ok(String(d.pk)) or not caps_ok(d.get("caps")):
		return {"ok": false, "why": "bad"}
	if role != "host" or _room != "" or in_session or not asking.is_empty() or Game.is_blocked(id):
		return {"ok": false, "why": "busy"}
	if String(d.nonce) != _nonce:
		return {"ok": false, "why": "code"}         # made for an older code
	if now < lock_until:
		return {"ok": false, "why": "busy"}         # (MAX_TRIES wrong codes: no try counts for now)
	if now < _next_check_ms:
		return {"ok": false, "why": "later"}
	_next_check_ms = now + WRONG_GAP_MS
	var caps: Array = d.caps
	var pkey := pairing_key(code, _nonce, my_id)
	var text := pair_text(id, my_id, String(d.box), _nonce, String(d.name), String(d.bundle), caps)
	var tag := _crypto.hmac_digest(HashingContext.HASH_SHA256, pkey, text.to_utf8_buffer())
	if not _hex_ok(String(d.tag), 64) or not _crypto.constant_time_compare(tag, String(d.tag).hex_decode()):
		_tries += 1
		if _tries >= MAX_TRIES:
			lock_until = now + LOCK_MS
			_new_code()
		return {"ok": false, "why": "code"}
	if not verify_signed(String(d.pk), text, String(d.sig)):
		return {"ok": false, "why": "bad"}
	var secret := _crypto.decrypt(_key, Marshalls.base64_to_raw(String(d.box)))
	if secret.size() != 32:
		return {"ok": false, "why": "bad"}
	var who := Game.clean_name(String(d.name).left(64))
	return {"ok": true, "keys": room_keys(secret, pkey), "caps": shared_caps(caps), "who": {"id": id, "name": who if who != "" else "PLAYER",
		"bundle": String(CharacterModel.bundle_info(String(d.bundle).left(32)).id)}}


## JOIN on a listed host with the code typed: connects and asks to pair. False when it cannot
## start (no such host, one of another version, a code that is not CODE_DIGITS digits, a match
## going on).
func join(host_id: String, pin: String) -> bool:
	pin = pin.strip_edges()
	if not hosts.has(host_id) or pin.length() != CODE_DIGITS or not pin.is_valid_int() or in_session or _room != "":
		return false
	var h: Dictionary = hosts[host_id]
	if h.get("update", false):
		return false                     # (another version of the game: UPDATE NEEDED)
	var made := pair_message(h, pin)
	if made.is_empty():
		return false
	_tcp = StreamPeerTCP.new()
	if _tcp.connect_to_host(String(h.ip), int(h.port)) != OK:
		_tcp = null
		return false
	_tcp.set_no_delay(true)
	_rxb = PackedByteArray()
	_queue_clear()
	_ok = false
	waiting_accept = false
	refused_by = ""
	_peer_ip = String(h.ip)
	_send_frame(JSON.stringify(made[0]).to_utf8_buffer())
	is_host = false
	session_rules = {}
	_enter_room({"id": host_id, "name": h.name, "bundle": h.bundle, "room": "lan", "aes": made[1][0], "mac": made[1][1]})
	session_caps = shared_caps(h.get("caps", []))
	_accept_ms = Time.get_ticks_msec()         # Cloud._tick_room gives up after JOIN_TIMEOUT_MS
	return true


## HOST or JOIN waits for this phone's key (made once, a few seconds on a first run).
func getting_ready() -> bool:
	return _want != ""


## Who this phone is pairing with or plays ("" when nobody).
func paired_with() -> String:
	return String(opponent.get("name", "")) if _room != "" else ""


## This phone's #TAG (the start of its player id, as the JOIN list shows a host): the host shows it
## beside its code, the guest while it waits for ACCEPT, so each player can check the other screen.
func my_tag() -> String:
	return friend_code(my_id) if my_id != "" else ""


## HOST: the seconds before the ACCEPT prompt says NO by itself (0: no prompt).
func ask_left_s(now := Time.get_ticks_msec()) -> int:
	if asking.is_empty():
		return 0
	return maxi(0, ceili(float(int(asking.t) + ACCEPT_WAIT_MS - now) / 1000.0))


## HOST: the seconds before pairing tries are checked again after MAX_TRIES wrong codes (0: none).
func lock_left_s(now := Time.get_ticks_msec()) -> int:
	return maxi(0, ceili(float(lock_until - now) / 1000.0))


## HOST: this player's answer to the guest asking (the ACCEPT prompt). ACCEPT lets it in ("ok": the
## room starts as a pairing did at once before ACCEPT); NO tells it "declined" and closes.
func answer_guest(accept: bool) -> void:
	if asking.is_empty():
		return
	var a := asking
	var who: Dictionary = a.who
	if not accept or role != "host" or _room != "" or in_session or Game.is_blocked(String(who.id)):
		_end_ask("declined" if not accept else "busy")
		return
	asking = {}
	_tcp = a.tcp
	_peer_ip = _tcp.get_connected_host()
	_rxb = a.rx
	_queue_clear()
	_send_frame(JSON.stringify({"t": "ok"}).to_utf8_buffer())
	_ok = true
	is_host = true
	session_rules = {}
	_enter_room({"id": who.id, "name": who.name, "bundle": who.bundle, "room": "lan", "aes": a.keys[0], "mac": a.keys[1]})
	session_caps = shared_caps(a.caps)
	_accept_ms = Time.get_ticks_msec()
	last_ask = {"name": String(who.name), "why": "ok"}
	ask_changed.emit()


# ---------------------------------------------------------------- the connection

func _poll_server(now: int) -> void:
	if _server == null:
		return
	while _server.is_connection_available():
		var c := _server.take_connection()
		if _pending.size() >= MAX_PENDING or _room != "" or role != "host":
			c.disconnect_from_host()
			continue
		c.set_no_delay(true)
		_pending.append({"tcp": c, "rx": PackedByteArray(), "t": now})
	_poll_asking(now)
	var keep: Array = []
	for c: Dictionary in _pending:
		var tcp := c.tcp as StreamPeerTCP
		tcp.poll()
		if tcp.get_status() != StreamPeerTCP.STATUS_CONNECTED or now - int(c.t) > PAIR_WAIT_MS:
			tcp.disconnect_from_host()
			continue
		var rx: PackedByteArray = c.rx
		var avail := tcp.get_available_bytes()
		if avail > 0:
			rx.append_array(tcp.get_data(mini(avail, Cloud.MAX_MESSAGE))[1])
			c.rx = rx                      # (a PackedByteArray is a value: put it back)
		if rx.size() < 2:
			keep.append(c)
			continue
		var size := rx[0] << 8 | rx[1]
		if size == 0 or size > Cloud.MAX_MESSAGE:
			tcp.disconnect_from_host()
			continue
		if rx.size() < 2 + size:
			keep.append(c)
			continue
		var d := read_json(rx.slice(2, 2 + size))
		var r := check_pair(d, now) if not d.is_empty() else {"ok": false, "why": "bad"}
		if r.get("why", "") == "later":
			keep.append(c)                 # (one try a second: this one is checked once the gap is over)
			continue
		if not r.ok:
			_frame_to(tcp, {"t": "no", "why": String(r.get("why", "busy"))})
			tcp.get_data(tcp.get_available_bytes())      # (unread bytes would make the close a reset that loses the answer)
			tcp.disconnect_from_host()
			continue
		# Checked out: the guest waits ("wait") for this player's ACCEPT, in the one asking slot.
		asking = {"tcp": tcp, "rx": rx.slice(2 + size), "who": r.who, "keys": r.keys, "caps": r.caps, "t": now}
		_frame_to(tcp, {"t": "wait"})
		ask_changed.emit()
	_pending = keep


## HOST: the guest asking keeps its connection until this player answers, up to ACCEPT_WAIT_MS ("slow"
## after it), past PAIR_WAIT_MS; one that closes it (CANCEL, gone) frees the slot.
func _poll_asking(now: int) -> void:
	if asking.is_empty():
		return
	var tcp := asking.tcp as StreamPeerTCP
	tcp.poll()
	if tcp.get_status() != StreamPeerTCP.STATUS_CONNECTED:
		_end_ask("")
		return
	var avail := tcp.get_available_bytes()
	if avail > 0:
		var rx: PackedByteArray = asking.rx
		rx.append_array(tcp.get_data(mini(avail, Cloud.MAX_MESSAGE))[1])
		asking.rx = rx
		if rx.size() > Cloud.MAX_MESSAGE + 2:
			_end_ask("busy")                 # (a guest says nothing until it is let in)
			return
	if now - int(asking.t) > ACCEPT_WAIT_MS:
		_end_ask("slow")


## HOST: the ask is over without a match: the guest is told why ("declined", "slow", "busy"; nothing
## when it went away itself, last_ask says "gone") and its connection closes; the slot is free again
## (and the beacon back on).
func _end_ask(why: String) -> void:
	var a := asking
	asking = {}
	var tcp := a.tcp as StreamPeerTCP
	if why != "" and tcp.get_status() == StreamPeerTCP.STATUS_CONNECTED:
		_frame_to(tcp, {"t": "no", "why": why})
		tcp.get_data(tcp.get_available_bytes())          # (as _poll_server: the answer must arrive)
	tcp.disconnect_from_host()
	last_ask = {"name": String((a.who as Dictionary).name), "why": why if why != "" else "gone"}
	ask_changed.emit()


## A pairing answer ("wait", "no") on a connection that is not this phone's match: a few bytes that
## a fresh connection always takes at once (put_partial_data: never waits).
func _frame_to(tcp: StreamPeerTCP, d: Dictionary) -> void:
	var b := JSON.stringify(d).to_utf8_buffer()
	var f := PackedByteArray([b.size() >> 8 & 0xFF, b.size() & 0xFF])
	f.append_array(b)
	tcp.put_partial_data(f)


func _send_frame(b: PackedByteArray) -> void:
	if _tcp == null or b.size() > Cloud.MAX_MESSAGE or _outq_bytes > MAX_QUEUE:
		return                           # (over MAX_QUEUE: _poll_tcp ends the connection, nothing more piles up)
	var f := PackedByteArray([b.size() >> 8 & 0xFF, b.size() & 0xFF])
	f.append_array(b)
	_outq.append(f)
	_outq_bytes += f.size()
	_drain()


## Sends what the connection takes now and never waits (put_data would hold the game until the other
## phone took every byte: one that stops reading would freeze this one). The rest waits in _outq for
## the next frame; more than MAX_QUEUE waiting: _poll_tcp ends it as connection lost.
func _drain() -> void:
	if _tcp == null or _tcp.get_status() != StreamPeerTCP.STATUS_CONNECTED or _outq_bytes > MAX_QUEUE:
		return
	while not _outq.is_empty():
		var f: PackedByteArray = _outq[0]
		var r := _tcp.put_partial_data(f.slice(_outq_off) if _outq_off > 0 else f)
		var sent: int = r[1] if r[0] == OK else 0
		_outq_off += sent
		_outq_bytes -= sent
		if _outq_off < f.size():
			return                       # (the connection takes no more now)
		_outq.pop_front()
		_outq_off = 0


func _queue_clear() -> void:
	_outq.clear()
	_outq_off = 0
	_outq_bytes = 0


func _poll_tcp() -> void:
	if _tcp == null:
		return
	_tcp.poll()
	var st := _tcp.get_status()
	if st == StreamPeerTCP.STATUS_CONNECTING:
		return
	var choked := st == StreamPeerTCP.STATUS_CONNECTED and _outq_bytes > MAX_QUEUE
	if st != StreamPeerTCP.STATUS_CONNECTED or choked:
		# Closed, or the other phone stopped taking what this one sends (it froze or went away
		# without a word): the frames would only pile up.
		if choked:
			_tcp.disconnect_from_host()
		_tcp = null
		_queue_clear()
		status = "offline"
		if in_session:
			end_session("connection lost" if choked or _dropped_out() else "left")     # else the other phone closed it
		elif _room != "":
			_leave_room()
			pair_failed.emit("gone")
		return
	status = "online"
	_drain()
	var avail := _tcp.get_available_bytes()
	if avail > 0:
		_rxb.append_array(_tcp.get_data(mini(avail, 1 << 16))[1])
	var n := 0
	while _rxb.size() >= 2 and n < 200 and _tcp != null:
		n += 1
		var size := _rxb[0] << 8 | _rxb[1]
		if size == 0 or size > Cloud.MAX_MESSAGE:
			_rxb = PackedByteArray()
			if in_session:
				end_session("left")
			else:
				_leave_room()
			return
		if _rxb.size() < 2 + size:
			break
		var f := _rxb.slice(2, 2 + size)
		_rxb = _rxb.slice(2 + size)
		_on_frame(f)


## A frame from the other phone: a room message, or (the guest) the host's plain answer to the
## pairing: "wait" (its player is asked: wait up to ACCEPT_WAIT_MS and a little, not JOIN_TIMEOUT_MS),
## "ok" (let in: the room handshake then has JOIN_TIMEOUT_MS) or "no" with why. Only the first "wait"
## and the first "ok" count, so a host cannot keep this phone waiting by saying them again.
func _on_frame(f: PackedByteArray) -> void:
	if f[0] == 1:
		if _room != "":
			_on_room(f)
		return
	if is_host or f[0] != 0x7B or in_session:
		return
	var d := read_json(f)
	match _kind(d):
		"ok":
			if not _ok:
				_ok = true
				waiting_accept = false
				if _accept_ms > 0:
					_accept_ms = Time.get_ticks_msec()
		"wait":
			if not _ok and _room != "" and not waiting_accept:
				waiting_accept = true
				_accept_ms = Time.get_ticks_msec() + ACCEPT_WAIT_MS + 5000 - JOIN_TIMEOUT_MS     # (Cloud._tick_room's wait)
		"no":
			var why := String(d.why) if typeof(d.get("why")) == TYPE_STRING else "busy"
			refused_by = String(opponent.get("name", ""))
			_leave_room()
			pair_failed.emit(why if why in ["code", "busy", "declined", "slow"] else "busy")


## The room's messages go on the connection (Cloud publishes them on the relay).
func _room_send(d: Dictionary) -> void:
	if _room == "" or _tcp == null or not _ok:
		return
	_send_frame(_room_packet(d))


func _leave_room() -> void:
	super._leave_room()
	if _tcp:
		_tcp.disconnect_from_host()
		_tcp = null
	_rxb = PackedByteArray()
	_queue_clear()
	_my_ip = ""
	_ok = false
	waiting_accept = false
	session_caps = []
	status = "offline"


# ---------------------------------------------------------------- every frame

func _process(delta: float) -> void:
	var now := Time.get_ticks_msec()
	_check_away(now)                         # before anything that waits is read
	if _want != "" and _identity():
		var w := _want
		_want = ""
		if not (host() if w == "host" else seek()):
			pair_failed.emit("gone")
		code_changed.emit()
	_poll_udp(delta, now)
	_poll_server(now)
	_poll_tcp()
	if _room == "":
		return
	_pong_budget = minf(_pong_budget + delta, 3.0)
	_tick_room(delta, now)
	# (the other phone said it was loading LOAD_STALL_MS + SILENCE_MS ago at most: its arena's first
	# frames may stall a while longer, so it is waited for as on the relay, Cloud._process)
	var wait_ms := SILENCE_MS + (LOAD_STALL_MS if now - _peer_ka_ms < SILENCE_MS + LOAD_STALL_MS else 0)
	if in_session and now - _last_heard > wait_ms:
		end_session("left")
	if in_session:
		# This phone's Wi-Fi went away (Wi-Fi off, out of range, the hotspot closed): it is the
		# one that dropped out.
		_ip_t -= delta
		if _ip_t <= 0.0:
			_ip_t = 1.0
			if _my_ip == "":
				_my_ip = address_towards(_peer_ip) if Game.autotest == "" else "127.0.0.1"
			elif _dropped_out():
				end_session("connection lost")


## The local match keeps the old waits: a silent other phone has left after SILENCE_MS (its socket
## goes too; LOAD_STALL_MS more while its keep-alives said it was loading, _process), and this phone
## away AWAY_MS has dropped out (Cloud's relay grace is for the relay).
func grace_ms() -> int:
	return SILENCE_MS


## PLAY WITHOUT INTERNET keeps no session file: a closed app cannot come back to its match.
func resume_allowed() -> bool:
	return false


func self_grace_ms() -> int:
	return AWAY_MS


## This phone's address on the other phone's network (the same first three numbers), else any local one.
static func address_towards(peer: String) -> String:
	var net := peer.substr(0, peer.rfind(".") + 1)
	for a in IP.get_local_addresses():
		if net != "" and a.begins_with(net):
			return a
	return local_address()


## The address this phone had in the match is gone: its Wi-Fi or hotspot went away.
func _dropped_out() -> bool:
	return _my_ip != "" and Game.autotest == "" and not _my_ip in IP.get_local_addresses()


# ---------------------------------------------------------------- Android

## Android drops broadcast packets to save power unless the app holds a Wi-Fi multicast lock
## (CHANGE_WIFI_MULTICAST_STATE): held only while HOST or JOIN is open.
func _multicast_lock(on: bool) -> void:
	if OS.get_name() != "Android":
		return
	if on and _mlock == null:
		var rt: Object = Engine.get_singleton("AndroidRuntime") if Engine.has_singleton("AndroidRuntime") else null
		var ctx: Variant = rt.call("getApplicationContext") if rt else null
		var wifi: Variant = (ctx as Object).call("getSystemService", "wifi") if ctx is Object else null
		if wifi is Object:
			var lock: Variant = (wifi as Object).call("createMulticastLock", "lonewolf")
			if lock is Object:
				(lock as Object).call("setReferenceCounted", false)
				(lock as Object).call("acquire")
				_mlock = lock
	elif not on and _mlock != null:
		_mlock.call("release")
		_mlock = null


## A local-network session already runs straight between the two phones: it never asks a STUN
## server or sends an address (NetDirect stays off).
func direct_allowed() -> bool:
	return false


## The match HUD's tag under the ping: the match goes over the local network.
func link_tag() -> String:
	return "LOCAL"
