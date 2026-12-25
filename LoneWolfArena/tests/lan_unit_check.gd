extends RefCounted
## Unit tests of PLAY WITHOUT INTERNET (scripts/lan.gd; run from tests/run_tests.gd, which counts the
## checks), PROTOCOL 6: the pairing code; the discovery packets (a host's beacon checked field by
## field, its key of the one form this game writes; a JOIN's question with a random number made for
## each search, never the player id; a host of another protocol listed as UPDATE NEEDED and never
## joined; a JOIN of another protocol noticed by the host, not answered; the beacon broadcast on the
## private networks' /24s only, a seek to 255.255.255.255 too); everything read from the
## network without a sound (junk prints nothing; the escape \u0000, which the engine prints a line
## for each time it reads one, is dropped before the parse, quickly, and an escaped backslash before
## u0000 still reads) and in one pass (a frame whose string never closes costs no more than its
## length); the optional features (caps); pairing (the right
## code gives both phones the same room keys; a wrong code, a changed field, someone else's key or
## signature, a key of another form, an old nonce and a blocked player are refused; one try a
## second; MAX_TRIES wrong codes change the code and no try counts for LOCK_MS); the host's ACCEPT
## over real connections on this machine (the guest waits in the one asking slot past PAIR_WAIT_MS,
## a second guest is busy, no answer in time, NO, a guest that gives up, ACCEPT and the room over
## the same connection; the exact frames; a host that says "ok" again and again cannot keep the
## guest waiting); the send queue (a phone that takes nothing ends the
## match as connection lost and never holds this one); the room on top (Cloud's encrypted
## messages: tampered and replayed ones dropped), the drop rules a match keeps (silence = "left",
## LOAD_STALL_MS later while the other phone said it was loading; away = "connection lost"); a match
## without internet kept out of RECENT; and the tab's guide and the notes of a JOIN that did not get
## through (mobile data off, VPN off).

var t: Node


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	var saved_at := Game.autotest
	var saved_profile := Game.profile.duplicate(true)
	var saved_result := Game.last_result
	Game.autotest = "unit"                  # nothing is saved
	Game.profile = Game.DEFAULT_PROFILE.duplicate(true)
	me._code()
	var c := Crypto.new()
	var host_key := c.generate_rsa(2048)
	var guest_key := c.generate_rsa(2048)
	var third_key := c.generate_rsa(2048)
	me._discovery(host_key, guest_key)
	me._beacon_to(host_key)
	me._beacon_sent(host_key)
	me._quiet(host_key)
	me._unclosed()
	me._nul_flood()
	me._caps()
	me._pairing(host_key, guest_key)
	me._load_wait(host_key, guest_key)
	me._accept(host_key, guest_key, third_key)
	me._ok_once(host_key, guest_key)
	me._recent()
	me._guide()
	Game.profile = saved_profile
	Game.last_result = saved_result
	Game.autotest = saved_at


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _code() -> void:
	var seen := {}
	var ok := true
	for i in 30:
		var code := Lan.new_code()
		ok = ok and code.length() == Lan.CODE_DIGITS and code.is_valid_int()
		seen[code] = true
	_check(ok and seen.size() > 20, "the pairing code is %d random digits (%d different in 30)" % [Lan.CODE_DIGITS, seen.size()])


func _host(key: CryptoKey) -> Lan:
	var h := Lan.new()
	h._use_key(key)
	h.role = "host"
	h._server_port = Lan.GAME_PORT
	h._new_code()
	return h


func _guest(key: CryptoKey) -> Lan:
	var g := Lan.new()
	g._use_key(key)
	return g


## A real connection on this machine settles: `poll` runs until `cond` holds (at most 3 s).
func _settle(cond: Callable, poll: Callable) -> bool:
	var t0 := Time.get_ticks_msec()
	while not cond.call() and Time.get_ticks_msec() - t0 < 3000:
		poll.call()
		OS.delay_msec(2)
	return cond.call()


## A message as the TCP connection carries it: 2 bytes of length, then the bytes.
static func _framed(d: Dictionary) -> PackedByteArray:
	var b := JSON.stringify(d).to_utf8_buffer()
	var f := PackedByteArray([b.size() >> 8 & 0xFF, b.size() & 0xFF])
	f.append_array(b)
	return f


func _discovery(key: CryptoKey, guest_key: CryptoKey) -> void:
	var h := _host(key)
	Game.profile.name = "WIFI WOLF"
	var beacon := h.beacon()
	var told := beacon.keys()
	told.sort()
	_check(told == ["bundle", "caps", "id", "lw", "name", "nonce", "pk", "port", "t", "v"] and beacon.lw == 6 and Lan.PROTOCOL == 6
		and str(beacon.caps) == "[]" and beacon.v == ProjectSettings.get_setting("application/config/version") and Lan.app_version() == beacon.v,
		"PROTOCOL 6: a host's beacon carries the protocol, its fields, the game's version and the caps (%s, %s)" % [str(told), beacon.v])
	var b := Lan.read_beacon(JSON.stringify(beacon).to_utf8_buffer())
	_check(b.get("id") == h.my_id and b.get("name") == "WIFI WOLF" and b.get("port") == Lan.GAME_PORT and b.get("nonce") == h._nonce
		and b.get("bundle") == "default" and b.get("v") == Lan.app_version() and str(b.get("caps")) == "[]" and not b.has("update"),
		"a host's beacon reads back (%s)" % str(b.keys()))
	var bad := {
		"another id than its key's": ["id", "0123456789abcdef0123456789abcdef"],
		"a port that is no game port": ["port", 80],
		"a port that is text": ["port", "47791"],
		"a port with a fraction": ["port", 47791.5],
		"a short nonce": ["nonce", "abc"],
		"a key too long": ["pk", "X".repeat(1300)],
		"not a beacon": ["t", "seek"],
		"a kind that is a number": ["t", 7],
		"a protocol that is text": ["lw", "6"],
		"a protocol with a fraction": ["lw", 6.5],
		"no protocol": ["lw", null],
	}
	for what: String in bad:
		var d := h.beacon()
		d[bad[what][0]] = bad[what][1]
		_check(Lan.read_beacon(JSON.stringify(d).to_utf8_buffer()).is_empty(), "a beacon with %s is dropped" % what)
	# S4: the key must be of the one form this game writes (one key, one id): the same key with
	# other line ends hashes to another id, and is dropped with it.
	var crlf := h.beacon()
	crlf.pk = h._pk_pem.replace("\n", "\r\n")
	crlf.id = String(crlf.pk).sha256_text().left(32)
	_check(Lan.read_beacon(JSON.stringify(crlf).to_utf8_buffer()).is_empty() and not Cloud.key_text_ok(crlf.pk),
		"a beacon whose key is not in the form this game writes is dropped, even with the id of that text")
	var odd := h.beacon()
	odd.name = "<b>W|O\nLF</b>"
	odd.bundle = "no such outfit"
	odd.v = "<script>"
	odd.caps = "rules"
	var ob := Lan.read_beacon(JSON.stringify(odd).to_utf8_buffer())
	_check(not ob.is_empty() and not String(ob.name).contains("<") and not String(ob.name).contains("|") and ob.bundle == "default"
		and ob.v == "" and str(ob.caps) == "[]",
		"a beacon's name is cleaned, an unknown outfit is the default, a wrong version or caps count as none (%s, %s)" % [ob.get("name"), ob.get("bundle")])
	_check(Lan.version_text("1.14.1") == "1.14.1" and Lan.version_text("2.0.0-rc+7") == "2.0.0-rc+7" and Lan.version_text("1".repeat(17)) == ""
		and Lan.version_text("1.14 ") == "" and Lan.version_text(114) == "" and Lan.version_text(null) == "",
		"a version from the network: at most 16 of digits, letters, dot, dash and plus")
	var big := h.beacon()
	big["pad"] = "X".repeat(Lan.MAX_DATAGRAM)
	_check(Lan.read_beacon(JSON.stringify(big).to_utf8_buffer()).is_empty() and Lan.read_beacon(PackedByteArray([1, 2, 3])).is_empty()
		and Lan.read_beacon("[1, 2]".to_utf8_buffer()).is_empty(), "oversized and junk datagrams are dropped")
	# E8: a host of another protocol is listed as UPDATE NEEDED (never joined): 1.13.0's beacon
	# (PROTOCOL 2: no version, no caps) and a newer game's.
	var old := {"lw": 2, "t": "host", "id": h.my_id, "name": "OLD WOLF", "bundle": "default", "pk": h._pk_pem,
		"port": Lan.GAME_PORT, "nonce": h._nonce}
	var older := Lan.read_beacon(JSON.stringify(old).to_utf8_buffer())
	_check(older == {"id": h.my_id, "name": "OLD WOLF", "v": "", "proto": 2, "update": true},
		"1.13.0's beacon (PROTOCOL 2) is listed as UPDATE NEEDED, with nothing to join it by (%s)" % str(older))
	var newer_b := h.beacon()
	newer_b.lw = 99
	newer_b.v = "2.0.0"
	var newer := Lan.read_beacon(JSON.stringify(newer_b).to_utf8_buffer())
	_check(newer.get("update") == true and newer.get("proto") == 99 and newer.get("v") == "2.0.0" and not newer.has("pk") and not newer.has("port"),
		"a newer game's beacon is listed as UPDATE NEEDED with its version (%s)" % str(newer))
	var not_its := old.duplicate()
	not_its.id = "0123456789abcdef0123456789abcdef"
	_check(Lan.read_beacon(JSON.stringify(not_its).to_utf8_buffer()).is_empty(), "another protocol's beacon whose id is not its key's is dropped")
	_check(Lan.read_beacon(JSON.stringify(newer_b).to_utf8_buffer(), 99).get("port") == Lan.GAME_PORT
		and Lan.read_beacon(JSON.stringify(h.beacon()).to_utf8_buffer(), 99).get("update") == true,
		"a phone of protocol 99 (an automated run's LW_LAN_PROTO) joins its own and lists PROTOCOL 6 as UPDATE NEEDED")
	_check(LobbyLan.update_text(older, Lan.PROTOCOL) == "OLDER GAME: UPDATE THAT PHONE"
		and LobbyLan.update_text(newer, Lan.PROTOCOL) == "NEWER GAME (2.0.0): UPDATE THIS PHONE",
		"UPDATE NEEDED says which phone needs it (%s / %s)" % [LobbyLan.update_text(older, Lan.PROTOCOL), LobbyLan.update_text(newer, Lan.PROTOCOL)])
	var g := _guest(guest_key)
	g.role = "join"
	older["ip"] = "127.0.0.1"
	older["seen"] = Time.get_ticks_msec()
	g.hosts[h.my_id] = older
	_check(not g.join(h.my_id, h.code) and g._tcp == null and g.paired_with() == "", "a host of another version cannot be joined")
	_check(LobbyLan.line_for(g, "") == "UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME",
		"a JOIN that finds only other versions says so (%s)" % LobbyLan.line_for(g, ""))
	# S6b: a JOIN's question carries a random number made for each JOIN and the version, never the
	# player id; a host answers it, the phone that asked does not.
	g.listen_port = 0                         # (any free port; nothing is sent: _poll_udp never runs)
	g.dest_ports = []
	var n1 := ""
	var n2 := ""
	if g.seek():
		n1 = String(g.seek_msg().n)
		if g.seek():
			n2 = String(g.seek_msg().n)
	var asked := g.seek_msg().keys()
	asked.sort()
	_check(asked == ["lw", "n", "t", "v"] and g.seek_msg().lw == Lan.PROTOCOL and Lan._hex_ok(n1, 16) and Lan._hex_ok(n2, 16) and n1 != n2
		and not JSON.stringify(g.seek_msg()).contains(g.my_id),
		"a JOIN's question carries a new random number for each JOIN and the version, never the player id (%s, %s / %s)" % [str(asked), n1, n2])
	var seek := JSON.stringify(g.seek_msg()).to_utf8_buffer()
	g.stop()
	_check(h.is_seek(seek) and not g.is_seek(seek), "a host answers a JOIN's question; the phone that asked does not take its own")
	var odd_seeks := {
		"the old shape (an id, no number)": {"lw": Lan.PROTOCOL, "t": "seek", "id": "someone"},
		"a number in capitals": {"lw": Lan.PROTOCOL, "t": "seek", "n": "0123456789ABCDEF"},
		"a short number": {"lw": Lan.PROTOCOL, "t": "seek", "n": "0123"},
		"a number that is not text": {"lw": Lan.PROTOCOL, "t": "seek", "n": 12345},
		"a kind that is a number": {"lw": Lan.PROTOCOL, "t": 5, "n": "0123456789abcdef"},
		"protocol 3": {"lw": 3, "t": "seek", "n": "0123456789abcdef"},
	}
	for what: String in odd_seeks:
		_check(not h.is_seek(JSON.stringify(odd_seeks[what]).to_utf8_buffer()), "a question with %s is not answered" % what)
	_check(not h.is_seek(PackedByteArray([0x7B])) and not h.is_seek(("{\"pad\":\"%s\"}" % "x".repeat(300)).to_utf8_buffer()),
		"a junk or oversized question is not answered")
	# E8, the host's side: a JOIN of another protocol (1.13.0's question) is noticed, not answered.
	var old_seek := JSON.stringify({"lw": 2, "t": "seek", "id": "someone"}).to_utf8_buffer()
	_check(h.other_seek(old_seek) == 2 and h.other_seek(seek) == -1 and h.other_seek(JSON.stringify({"lw": 2, "t": "host"}).to_utf8_buffer()) == -1
		and not h.is_seek(old_seek), "1.13.0's question is another version's (2), not one to answer")
	# The host's socket for real on this machine: its beacon answers a question straight to the
	# asker; another version's question is noticed (HOST_TIMEOUT_MS) and gets no answer.
	h._udp = PacketPeerUDP.new()
	var bound := h._udp.bind(0, "127.0.0.1") == OK
	h._beacon_t = 1000.0                      # (no broadcast from a unit test)
	h.dest_ports = []
	var asker := PacketPeerUDP.new()
	bound = bound and asker.bind(0, "127.0.0.1") == OK
	asker.set_dest_address("127.0.0.1", h._udp.get_local_port())
	asker.put_packet(seek)
	_settle(func() -> bool: return h._udp.get_available_packet_count() > 0, func() -> void: pass)
	h._poll_udp(0.0, 5000)
	_settle(func() -> bool: return asker.get_available_packet_count() > 0, func() -> void: pass)
	var answer := Lan.read_beacon(asker.get_packet()) if asker.get_available_packet_count() > 0 else {}
	_check(bound and answer.get("id") == h.my_id and answer.get("port") == Lan.GAME_PORT, "a host answers a JOIN's question with its beacon")
	asker.put_packet(old_seek)
	_settle(func() -> bool: return h._udp.get_available_packet_count() > 0, func() -> void: pass)
	h._poll_udp(0.0, 6000)
	OS.delay_msec(20)
	_check(h.other_seek_ms == 6000 and h.other_version_looking(6000 + Lan.HOST_TIMEOUT_MS - 1) and not h.other_version_looking(6000 + Lan.HOST_TIMEOUT_MS + 1)
		and asker.get_available_packet_count() == 0, "another version's question is noticed for %d ms and not answered" % Lan.HOST_TIMEOUT_MS)
	h.other_seek_ms = Time.get_ticks_msec()
	_check(LobbyLan.line_for(h, "") == "A PHONE WITH ANOTHER VERSION IS LOOKING: BOTH PHONES NEED THE SAME UPDATE.",
		"the host tells its player that another version looks for games (%s)" % LobbyLan.line_for(h, ""))
	h.asking = {"t": Time.get_ticks_msec()}   # (a guest asks this player: no beacon, no answer)
	_check(not h.beaconing(), "no beacon while a guest asks the host's player")
	h.asking = {}
	asker.close()
	h._udp.close()
	h._udp = null
	h.free()
	g.free()


## MI-2: the HOST's beacon (its id, name and key) stays on the local networks: it goes to each private
## network's /24 broadcast, and to 255.255.255.255 (which leaves on the network of the phone's default
## route: its mobile data) only when there is none. A JOIN's seek (a random number and the version)
## goes to 255.255.255.255 too, so a Wi-Fi that is no /24 still finds its hosts (seek, then the answer
## straight back). Automated runs add 127.0.0.1 to both (two copies on one machine).
func _beacon_to(key: CryptoKey) -> void:
	var wifi := PackedStringArray(["10.94.7.20"])
	var phone := PackedStringArray(["127.0.0.1", "fe80::1%wlan0", "100.64.6.2", "192.168.43.1", "192.168.43.7", "172.20.1.9", "172.32.1.9",
		"10.94.7.20"])
	Game.autotest = ""                        # (no 127.0.0.1)
	var to := {"beacon": Lan.broadcast_addresses(wifi, false), "none": Lan.broadcast_addresses(PackedStringArray(), false),
		"public": Lan.broadcast_addresses(PackedStringArray(["100.64.6.2", "203.0.113.5", "fe80::1"]), false),
		"seek": Lan.broadcast_addresses(wifi), "phone": Lan.broadcast_addresses(phone, false), "phone_seek": Lan.broadcast_addresses(phone)}
	Game.autotest = "unit"
	_check(to.beacon == PackedStringArray(["10.94.7.255"]) and to.none == PackedStringArray(["255.255.255.255"])
		and to.public == PackedStringArray(["255.255.255.255"]),
		"the host's beacon goes to the Wi-Fi's /24 broadcast only, to 255.255.255.255 only with no private network (%s)" % str(to))
	_check(to.seek == PackedStringArray(["255.255.255.255", "10.94.7.255"]),
		"a JOIN's seek still goes to 255.255.255.255 and the /24 broadcast (%s)" % str(to.seek))
	_check(to.phone == PackedStringArray(["192.168.43.255", "172.20.1.255", "10.94.7.255"])
		and to.phone_seek == PackedStringArray(["255.255.255.255", "192.168.43.255", "172.20.1.255", "10.94.7.255"]),
		"each private network's /24 once; loopback, IPv6, 100.64 and 172.32 are no private network (%s, %s)" % [str(to.phone), str(to.phone_seek)])
	_check(Lan.broadcast_addresses(wifi, false) == PackedStringArray(["10.94.7.255", "127.0.0.1"])
		and Lan.broadcast_addresses(PackedStringArray(), false) == PackedStringArray(["255.255.255.255", "127.0.0.1"])
		and Lan.broadcast_addresses(wifi) == PackedStringArray(["255.255.255.255", "10.94.7.255", "127.0.0.1"])
		and Lan.broadcast_addresses() == Lan.broadcast_addresses(IP.get_local_addresses()),
		"automated runs add 127.0.0.1 (two copies on one machine); by default this phone's own addresses")
	# Which addresses each datagram takes (SendSpy notes the sends): the beacon not the limited broadcast;
	# the seek, and the answer to one straight to the asker, as before.
	var h := SendSpy.new()
	h._use_key(key)
	h.role = "host"
	h._server_port = Lan.GAME_PORT
	h._new_code()
	h._udp = PacketPeerUDP.new()
	var asker := PacketPeerUDP.new()
	var bound := h._udp.bind(0, "127.0.0.1") == OK and asker.bind(0, "127.0.0.1") == OK
	h._poll_udp(0.0, 5000)
	asker.set_dest_address("127.0.0.1", h._udp.get_local_port())
	asker.put_packet(JSON.stringify({"lw": Lan.PROTOCOL, "t": "seek", "n": "0123456789abcdef", "v": Lan.app_version()}).to_utf8_buffer())
	_settle(func() -> bool: return h._udp.get_available_packet_count() > 0, func() -> void: pass)
	h._poll_udp(0.0, 5100)
	var g := SendSpy.new()
	g.role = "join"
	g._seek_n = "fedcbafedcbafedc"
	g._udp = PacketPeerUDP.new()
	bound = bound and g._udp.bind(0, "127.0.0.1") == OK
	g._poll_udp(0.0, 5000)
	_check(bound and h.sent == [["host", "", 0, false], ["host", "127.0.0.1", asker.get_local_port(), true]] and g.sent == [["seek", "", 0, true]],
		"the beacon goes out without the limited broadcast, the seek with it, the answer to the asker (%s, %s)" % [str(h.sent), str(g.sent)])
	asker.close()
	h._udp.close()
	g._udp.close()
	h._udp = null
	g._udp = null
	h.free()
	g.free()


## The sends themselves (Lan._send_datagram as it is, not SendSpy's): the beacon asks broadcast_addresses
## for this phone's own addresses without the limited broadcast, a seek with it. (TargetSpy answers with
## no address, so nothing is sent.)
func _beacon_sent(key: CryptoKey) -> void:
	TargetSpy.asked = []
	var h := TargetSpy.new()
	h._use_key(key)
	h.role = "host"
	h._server_port = Lan.GAME_PORT
	h._new_code()
	h._udp = PacketPeerUDP.new()
	var g := TargetSpy.new()
	g.role = "join"
	g._seek_n = "fedcbafedcbafedc"
	g._udp = PacketPeerUDP.new()
	var bound := h._udp.bind(0, "127.0.0.1") == OK and g._udp.bind(0, "127.0.0.1") == OK
	h._poll_udp(0.0, 5000)
	g._poll_udp(0.0, 5000)
	var mine := IP.get_local_addresses()
	var asked := TargetSpy.asked.map(func(a: Array) -> Array: return [a[0] == mine, a[1]])     # (no address printed)
	_check(bound and asked == [[true, false], [true, true]],
		"Lan's own send: the beacon asks for this phone's broadcasts without 255.255.255.255, a seek with it (%s)" % str(asked))
	h._udp.close()
	g._udp.close()
	h._udp = null
	g._udp = null
	h.free()
	g.free()


## A Lan that notes each datagram it would send ([its "t", ip, port, limited]) and sends none.
class SendSpy extends Lan:
	var sent := []

	func _send_datagram(d: Dictionary, ip := "", port := 0, limited := true) -> void:
		sent.append([String(d.get("t", "")), ip, port, limited])


## A Lan whose broadcast_addresses notes what it is asked ([addrs, limited]) and gives no address: Lan's
## own _send_datagram calls it (a static function called by its bare name is the object's class's).
class TargetSpy extends Lan:
	static var asked := []

	static func broadcast_addresses(addrs: PackedStringArray = IP.get_local_addresses(), limited := true) -> PackedStringArray:
		asked.append([addrs, limited])
		return PackedStringArray()


## Counts what the engine reports (error and warning lines) while it is added (OS.add_logger).
class Reports extends Logger:
	var n := 0
	var seen: Array[String] = []

	func _log_message(message: String, error: bool) -> void:
		if error:
			n += 1
			seen.append(message.strip_edges().left(80))

	func _log_error(_function: String, _file: String, _line: int, code: String, rationale: String, _editor_notify: bool,
			_error_type: int, _script_backtraces: Array[ScriptBacktrace]) -> void:
		n += 1
		seen.append((code + " " + rationale).strip_edges().left(80))


## S4: what comes from the network is read without a sound: junk of every kind prints nothing
## (a stranger on the Wi-Fi cannot fill the log), and none of it is taken.
func _quiet(key: CryptoKey) -> void:
	var h := _host(key)
	var beacon := JSON.stringify(h.beacon())
	# Bytes that are no JSON object of this game: read_json gives {} for each.
	var unreadable: Array[PackedByteArray] = [
		PackedByteArray([0x7B, 0xFF, 0xFE, 0x22, 0xC3, 0xA9, 0x7D]),         # not UTF-8
		beacon.replace("\"t\":\"host\"", "\"t\":\"h\u00f6st\"").to_utf8_buffer(),      # good UTF-8, not ASCII
		PackedByteArray([0x7B, 0x22, 0x74, 0x00, 0x22, 0x7D]),                 # a NUL
		"{junk".to_utf8_buffer(),
		("[".repeat(3000) + "]".repeat(3000)).to_utf8_buffer(),
		"{\"lw\":1e999,\"t\":\"host\"}".to_utf8_buffer(),                     # the engine warns of such numbers as it reads them
		"{\"lw\":-1e-999,\"t\":\"seek\"}".to_utf8_buffer(),
		("{\"lw\":1%s,\"t\":\"seek\"}" % "0".repeat(600)).to_utf8_buffer(),
		PackedByteArray([0x7B]),
		# The escape \u0000: the engine prints a line for each one it reads (a value, a key, at any depth).
		"{\"lw\":6,\"t\":\"seek\",\"n\":\"0123456789abcdef\",\"v\":\"\\u0000\"}".to_utf8_buffer(),     # a seek otherwise right
		("{\"lw\":6,\"t\":\"seek\",\"n\":\"%s\"}" % "\\u0000".repeat(38)).to_utf8_buffer(),        # as long as a seek may be
		beacon.replace("\"t\":\"host\"", "\"t\":\"host\",\"x\":\"\\u0000\"").to_utf8_buffer(),     # a beacon otherwise right
		"{\"\\u0000\":1}".to_utf8_buffer(),
		("[".repeat(500) + "\"\\u0000\"" + "]".repeat(500)).to_utf8_buffer(),
	]
	# JSON (or nearly) that is no message of this game: nothing of it is taken.
	var odd: Array[PackedByteArray] = [
		("{\"a\":".repeat(600) + "1" + "}".repeat(600)).to_utf8_buffer(),
		"{\"t\":\"\\ud800\"}".to_utf8_buffer(),
		"{\"t\":\"\\x\"}".to_utf8_buffer(),
		"{\"lw\":4,\"t\":7,\"n\":[1,{\"x\":null}]}".to_utf8_buffer(),
		"{\"lw\":4,\"t\":\"pair\",\"id\":5,\"caps\":{}}".to_utf8_buffer(),
	]
	var junk: Array[PackedByteArray] = []
	junk.append_array(unreadable)
	junk.append_array(odd)
	var reports := Reports.new()
	OS.add_logger(reports)
	var taken: Array[int] = []              # (which ones: their places in junk)
	for i in junk.size():
		var pkt := junk[i]
		if not Lan.read_beacon(pkt).is_empty() or h.is_seek(pkt) or h.other_seek(pkt) > 0 or h.check_pair(Lan.read_json(pkt), 0).get("ok", false):
			taken.append(i)
	var read: Array[int] = []
	for i in unreadable.size():
		if not Lan.read_json(unreadable[i]).is_empty():
			read.append(i)
	# Near the escape \u0000 but not it: an escaped backslash before u0000 (text), other \u escapes, a
	# surrogate pair; each one reads, without a sound.
	var near := Lan.read_json(("{\"a\":\"\\\\u0000\",\"b\":\"\\u0001\\u0010\\u0100\\u1000\",\"c\":\"u0000\\u0041\\ud83d\\ude00\","
		+ "\"d\":\"\\\\\\\\u0000\"}").to_utf8_buffer())
	var heard := reports.n
	printerr("lan_unit_check: a line the logger must hear (its own control)")
	OS.remove_logger(reports)
	_check(heard == 0 and taken.is_empty() and read.is_empty() and reports.n == 1,
		"junk from the network prints nothing and is not taken (%d lines: %s; taken: %s, read: %s)" % [heard, str(reports.seen), str(taken), str(read)])
	_check(Lan.read_json("{\"lw\":4,\"n\":\"1e999\",\"t\":\"seek\"}".to_utf8_buffer()).get("n") == "1e999"
		and Lan.read_json("{\"a\":-12.5e+10,\"b\":\"0123456789012345678901234567890123\"}".to_utf8_buffer()).size() == 2,
		"strings with any digits and plain numbers still read")
	_check(near.get("a") == "\\u0000" and near.get("d") == "\\\\u0000" and near.get("c") == "u0000A" + String.chr(0x1F600)
		and near.get("b") == String.chr(0x1) + String.chr(0x10) + String.chr(0x100) + String.chr(0x1000) and near.size() == 4,
		"an escaped backslash before u0000 is text, and the escapes near \\u0000 still read (%s)" % JSON.stringify(near))
	h.free()


## A frame as long as a pairing frame may be (Cloud.MAX_MESSAGE) that opens a string and never
## closes it, full of escaped quotes: dropped without a sound, and as fast as the same frame with
## its string closed (the number check reads a text once, from left to right; a search that started
## again at every quote took about 50 ms for it, hundreds of times the closed one). And the check's
## answers: digits in a string are no number, an escaped quote ends no string, an escaped backslash
## before a quote does, the signs right after an e are not its digits, a number has at most 24
## characters and two exponent digits; the escape \u0000 is dropped wherever a string holds it (a
## key too), an escaped backslash before u0000 is text, and a \u cut short or a backslash outside a
## string is left to the parse, which refuses it without a word.
func _unclosed() -> void:
	var unclosed := ("{\"" + "\\\"".repeat(2047)).to_ascii_buffer()
	var closed := ("{\"" + "\\\"".repeat(2045) + "\":1}").to_ascii_buffer()
	var reports := Reports.new()
	OS.add_logger(reports)
	var dropped := true
	var read := true
	var slow := 1 << 40                     # the best of 5 reads, in microseconds
	var fast := 1 << 40
	for i in 5:
		var t0 := Time.get_ticks_usec()
		dropped = Lan.read_json(unclosed).is_empty() and dropped
		var t1 := Time.get_ticks_usec()
		read = Lan.read_json(closed).size() == 1 and read
		var t2 := Time.get_ticks_usec()
		slow = mini(slow, t1 - t0)
		fast = mini(fast, t2 - t1)
	var heard := reports.n
	printerr("lan_unit_check: a line the logger must hear (its own control)")
	OS.remove_logger(reports)
	_check(unclosed.size() == Cloud.MAX_MESSAGE and closed.size() == Cloud.MAX_MESSAGE and dropped and read and heard == 0
		and reports.n == 1 and slow <= 8 * fast + 2000,
		"a %d-byte frame whose string never closes is dropped quietly and as fast as the same one closed (%d us, closed %d us; %d lines: %s)"
		% [unclosed.size(), slow, fast, heard, str(reports.seen)])
	var answers := {
		"{\"lw\":4,\"t\":\"seek\",\"n\":\"1e999\"}": true,
		"{\"lw\":1e999}": false,
		"{\"a\":\"x\\\",1e999\"}": true,
		"{\"a\":\"x\\\\\",\"b\":1e999}": false,
		"{\"a\":-12.5e+10,\"b\":1E-02,\"c\":1e+-+99}": true,
		"{\"a\":1e+100}": false,
		"{\"a\":1e5e5}": false,
		"{\"a\":%s}" % "1".repeat(24): true,
		"{\"a\":%s}" % "1".repeat(25): false,
		"{\"a\":true,\"b\":false,\"c\":null}": true,
		"{\"a\":\"\\u0000\"}": false,
		"{\"\\u0000\":1}": false,
		"{\"a\":\"x\\u00000\"}": false,
		"{\"a\":\"\\\\\\u0000\"}": false,
		"{\"a\":\"\\\\u0000\"}": true,
		"{\"a\":\"u0000\",\"b\":\"\\u0001\\u0010\\u0100\\u1000\\ud800\"}": true,
		"{\"a\":\"\\u000\"}": true,
		"{\"a\":1}\\u0000": true,
	}
	var wrong: Array[String] = []
	for text: String in answers:
		if Lan._numbers_tame(text) != answers[text]:
			wrong.append(text)
	_check(wrong.is_empty(), "the check's answers on numbers and the escape \\u0000 (wrong: %s)" % str(wrong))


## A datagram as long as a beacon may be (MAX_DATAGRAM) full of the escape \u0000, which the engine
## prints a line for each time it reads one: dropped without a sound, before the parse, and about as
## fast as the same datagram with \u0041 (A) in place of each escape, which reads (read whole, its 232
## escapes cost 232 lines, and a stranger sending such datagrams to a phone on HOST or JOIN filled the
## log and stalled the screen).
func _nul_flood() -> void:
	var flood := ("{\"t\":\"%s\"}" % "\\u0000".repeat(232)).to_ascii_buffer()
	var plain := ("{\"t\":\"%s\"}" % "\\u0041".repeat(232)).to_ascii_buffer()
	var reports := Reports.new()
	OS.add_logger(reports)
	var dropped := true
	var read := true
	var slow := 1 << 40                     # the best of 5 reads, in microseconds
	var fast := 1 << 40
	for i in 5:
		var t0 := Time.get_ticks_usec()
		dropped = Lan.read_json(flood).is_empty() and dropped
		var t1 := Time.get_ticks_usec()
		read = Lan.read_json(plain).get("t") == "A".repeat(232) and read
		var t2 := Time.get_ticks_usec()
		slow = mini(slow, t1 - t0)
		fast = mini(fast, t2 - t1)
	dropped = Lan.read_beacon(flood).is_empty() and dropped
	var heard := reports.n
	printerr("lan_unit_check: a line the logger must hear (its own control)")
	OS.remove_logger(reports)
	_check(flood.size() == Lan.MAX_DATAGRAM and plain.size() == Lan.MAX_DATAGRAM and dropped and read and heard == 0
		and reports.n == 1 and slow <= 8 * fast + 2000,
		"a %d-byte datagram full of \\u0000 escapes is dropped quietly and as fast as the same one with \\u0041 (%d us, that one %d us; %d lines: %s)"
		% [flood.size(), slow, fast, heard, str(reports.seen.slice(0, 2))])


func _caps() -> void:
	_check(Lan.CAPS.is_empty(), "this build lists no optional feature yet (caps)")
	var too_many := range(Lan.CAPS_MAX + 1).map(func(i: int) -> String: return "c%d" % i)
	_check(Lan.caps_ok([]) and Lan.caps_ok(["rules", "again", "lan_id2"]) and not Lan.caps_ok("rules") and not Lan.caps_ok([1])
		and not Lan.caps_ok(["Rules"]) and not Lan.caps_ok([""]) and not Lan.caps_ok(["x".repeat(17)]) and not Lan.caps_ok(["a b"])
		and not Lan.caps_ok(too_many) and Lan.caps_ok(too_many.slice(1)),
		"a caps list is at most %d short lower-case words" % Lan.CAPS_MAX)
	_check(str(Lan.caps_of(["rules", 7])) == "[]" and str(Lan.caps_of(null)) == "[]" and str(Lan.caps_of(["again"])) == "[\"again\"]",
		"a caps list that is not one counts as none")
	_check(str(Lan.shared_caps(["again", "rules", "known"], ["rules", "again", "lanid"])) == "[\"rules\", \"again\"]"
		and str(Lan.shared_caps([], ["rules"])) == "[]" and str(Lan.shared_caps(["rules"], ["rules", "rules"])) == "[\"rules\"]",
		"a feature is used only when both phones list it (in this build's order, once)")


func _pairing(host_key: CryptoKey, guest_key: CryptoKey) -> void:
	var h := _host(host_key)
	var g := _guest(guest_key)
	Game.profile.name = "GUEST"
	var listed := Lan.read_beacon(JSON.stringify(h.beacon()).to_utf8_buffer())
	var made := g.pair_message(listed, h.code)
	var msg: Dictionary = made[0]
	var sent := msg.keys()
	sent.sort()
	_check(sent == ["box", "bundle", "caps", "id", "lw", "name", "nonce", "pk", "sig", "t", "tag"] and msg.lw == Lan.PROTOCOL and str(msg.caps) == "[]",
		"PROTOCOL 6: the pairing message carries the guest's caps, covered by its tag and signature (%s)" % str(sent))
	var clock := 100000                       # (the host's clock here, ticks ms: it checks one try a second)
	var r := h.check_pair(msg.duplicate(), clock)
	_check(r.get("ok") == true and r.who.id == g.my_id and r.who.name == "GUEST" and r.keys[0] == made[1][0] and r.keys[1] == made[1][1]
		and (r.keys[0] as PackedByteArray).size() == 32 and r.keys[0] != r.keys[1] and str(r.caps) == "[]",
		"the right code gives both phones the same room keys (%s)" % str(r.get("why", "")))
	var wrong := str((int(h.code) + 1) % 10000).pad_zeros(Lan.CODE_DIGITS)
	_check(h.check_pair(g.pair_message(listed, wrong)[0], clock + Lan.WRONG_GAP_MS - 1).get("why") == "later" and h._tries == 0,
		"a try within %d ms of the last one is not checked yet (and not counted)" % Lan.WRONG_GAP_MS)
	clock += Lan.WRONG_GAP_MS
	var w := h.check_pair(g.pair_message(listed, wrong)[0], clock)
	_check(w.get("ok") == false and w.get("why") == "code" and h._tries == 1, "a wrong code is refused")
	var secret := Crypto.new().generate_random_bytes(32)
	_check(Lan.room_keys(secret, Lan.pairing_key("1234", h._nonce, h.my_id)) != Lan.room_keys(secret, Lan.pairing_key("1235", h._nonce, h.my_id)),
		"the room keys depend on the code")
	var changed := {"name": "BOSS", "bundle": "neon", "box": String(g.pair_message(listed, h.code)[0].box), "nonce": "0".repeat(32),
		"caps": ["rules"]}
	for k: String in changed:
		h._tries = 0
		clock += Lan.WRONG_GAP_MS
		var d := msg.duplicate()
		d[k] = changed[k]
		var cr := h.check_pair(d, clock)
		_check(cr.get("ok") == false and cr.get("why") == "code", "a pairing message with a changed %s is refused (%s)" % [k, cr.get("why")])
	h._tries = 0
	var other := msg.duplicate()
	other.id = "0123456789abcdef0123456789abcdef"
	_check(h.check_pair(other, clock).get("why") == "bad", "a pairing message whose id is not its key's is refused")
	var crlf := msg.duplicate()
	crlf.pk = g._pk_pem.replace("\n", "\r\n")
	crlf.id = String(crlf.pk).sha256_text().left(32)
	_check(h.check_pair(crlf, clock).get("why") == "bad", "a pairing message with a key not in the form this game writes is refused")
	var odd := {"caps": {"caps that are no list": "rules", "too many caps": range(Lan.CAPS_MAX + 1).map(func(i: int) -> String: return "c%d" % i)},
		"lw": {"protocol 5": 5, "a protocol that is text": "6"}}
	for field: String in odd:
		for what: String in odd[field]:
			var d := msg.duplicate()
			d[field] = odd[field][what]
			_check(h.check_pair(d, clock).get("why") == "bad", "a pairing message with %s is refused" % what)
	clock += Lan.WRONG_GAP_MS
	var resigned := msg.duplicate()
	resigned.sig = g._sign("something else")
	_check(h.check_pair(resigned, clock).get("why") == "bad", "a pairing message with a signature that does not match is refused")
	clock += Lan.WRONG_GAP_MS
	var junk := msg.duplicate()
	junk.tag = "zz"
	_check(h.check_pair(junk, clock).get("why") == "code" and h.check_pair({"t": "pair"}, clock).get("why") == "bad", "a junk tag or message is refused")
	Game.block(g.my_id, "GUEST")
	clock += Lan.WRONG_GAP_MS
	_check(h.check_pair(msg.duplicate(), clock).get("why") == "busy", "a blocked player cannot pair")
	Game.unblock(g.my_id)
	# S3: MAX_TRIES wrong codes: a new code (and nonce), so the old message is refused too, and no
	# try is checked for LOCK_MS, not even with the new code; the host's player is told why.
	listed = Lan.read_beacon(JSON.stringify(h.beacon()).to_utf8_buffer())
	var first := h.code
	wrong = str((int(first) + 1) % 10000).pad_zeros(Lan.CODE_DIGITS)
	var old: Dictionary = g.pair_message(listed, first)[0]
	var changes := [0]
	h.code_changed.connect(func() -> void: changes[0] += 1)
	h._tries = 0
	for i in Lan.MAX_TRIES:
		clock += Lan.WRONG_GAP_MS
		h.check_pair(g.pair_message(listed, wrong)[0], clock)
	_check(changes[0] == 1 and h._tries == 0 and h._nonce != listed.nonce and h.lock_until == clock + Lan.LOCK_MS
		and h.check_pair(old, clock + Lan.LOCK_MS + 1).get("why") == "code",
		"%d wrong codes change the code (%s -> %s) and the right old one no longer pairs" % [Lan.MAX_TRIES, first, h.code])
	listed = Lan.read_beacon(JSON.stringify(h.beacon()).to_utf8_buffer())
	made = g.pair_message(listed, h.code)
	_check(h.check_pair(made[0], clock + Lan.WRONG_GAP_MS).get("why") == "busy" and h.check_pair(made[0], clock + Lan.LOCK_MS - 1).get("why") == "busy"
		and h._tries == 0, "for %d s after that no try is checked, not even the new code" % (Lan.LOCK_MS / 1000))
	r = h.check_pair(made[0], clock + Lan.LOCK_MS)
	_check(r.get("ok") == true, "once the lock is over the new code pairs")
	var lock_end := h.lock_until
	h.lock_until = Time.get_ticks_msec() + 12000
	_check(LobbyLan.line_for(h, "") == "SOMEONE TYPED A WRONG CODE 5 TIMES. NEW CODE BELOW; NEW TRIES IN 12 S. IF IT KEEPS HAPPENING, USE A PHONE'S HOTSPOT",
		"the host's player is told why the code changed (%s)" % LobbyLan.line_for(h, ""))
	h.lock_until = lock_end
	# Paired: the room is Cloud's own (encrypted, counted), the rules a match keeps are Cloud's too.
	h._enter_room({"id": r.who.id, "name": r.who.name, "bundle": r.who.bundle, "room": "lan", "aes": r.keys[0], "mac": r.keys[1]})
	g._enter_room({"id": h.my_id, "name": "WIFI WOLF", "bundle": "default", "room": "lan", "aes": made[1][0], "mac": made[1][1]})
	_check(h.check_pair(g.pair_message(listed, h.code)[0], clock + Lan.LOCK_MS + Lan.WRONG_GAP_MS).get("why") == "busy",
		"a second guest is refused while the host is paired")
	var heard := {"ended": [], "states": 0, "events": []}
	h.session_ended.connect(func(reason: String) -> void: heard.ended.append(reason))
	h.state_received.connect(func(_s: PackedFloat32Array) -> void: heard.states += 1)
	var tampered := g._room_packet({"k": "join", "wv": Weapons.NUMBERS_V})
	tampered[20] ^= 0x01
	h._on_room(tampered)
	_check(not h.in_session, "a tampered room message is dropped")
	var join := g._room_packet({"k": "join", "wv": Weapons.NUMBERS_V})
	h._on_room(join)
	_check(h.in_session and h.opponent.get("id") == g.my_id, "the room handshake starts the session")
	h.event_received.connect(func(k: String, d: Array) -> void: heard.events.append([k, d]))
	var state := []
	state.resize(RemoteFighter.STATE_SIZE)
	state.fill(1)
	var st := g._room_packet({"k": "st", "s": state, "t": 5})
	h._on_room(st)
	h._on_room(st)
	h._on_room(g._room_packet({"k": "ev", "e": "hit", "d": [10, "head", {"x": 1}]}))
	h._on_room(g._room_packet({"k": "ev", "e": "pick", "d": ["rifle", 1]}))
	_check(heard.states == 1 and heard.events.size() == 1 and heard.events[0][0] == "pick",
		"a replayed state and an event with a nested value are dropped (%d states, %s)" % [heard.states, str(heard.events)])
	h._process(0.016)
	_check(h.in_session, "a normal frame keeps the local match")
	h._last_heard = Time.get_ticks_msec() - Cloud.SILENCE_MS - 100
	h._process(0.016)
	_check(not h.in_session and heard.ended == ["left"], "a silent other phone has left the local match (%s)" % str(heard.ended))
	h._enter_room({"id": r.who.id, "name": r.who.name, "bundle": r.who.bundle, "room": "lan", "aes": r.keys[0], "mac": r.keys[1]})
	h._ok = true
	h._on_room(g._room_packet({"k": "join", "wv": Weapons.NUMBERS_V}))
	h._process(0.016)
	# (well into the match: a frame gap in the first LOAD_STALL_MS after the arena listens is the load)
	h._frame_ms = maxi(h._frame_ms, Cloud.LOAD_STALL_MS + 2000)      # (a clock early in a test run)
	h._listen_ms = h._frame_ms - Cloud.LOAD_STALL_MS - 1000
	h._check_away(h._frame_ms + Cloud.AWAY_MS + 500)
	_check(not h.in_session and heard.ended.size() == 2 and heard.ended[1] == "connection lost",
		"a phone away about as long as the other waits ends the local match as connection lost (%s)" % str(heard.ended))
	h.free()
	g.free()


## GL-R4: the other phone says it is loading ("ka", every second until its arena listens): the local
## match waits for it LOAD_STALL_MS longer than SILENCE_MS (its arena's first frames may stall), the
## relay's rule (Cloud._process). With no keep-alive heard, or its last one SILENCE_MS + LOAD_STALL_MS
## behind (the match loaded), a silent other phone has left after SILENCE_MS as before.
func _load_wait(host_key: CryptoKey, guest_key: CryptoKey) -> void:
	var loading := [_silent_for(host_key, guest_key, Cloud.SILENCE_MS + 100, 1000),
		_silent_for(host_key, guest_key, Cloud.SILENCE_MS + Cloud.LOAD_STALL_MS + 100, 1000)]
	_check(loading[0].started and loading[0].ka and loading[0].ended == [] and loading[1].ended == ["left"],
		"a keep-alive heard 1 s ago: still in the local match after %d ms of silence, left after %d ms (%s)"
		% [Cloud.SILENCE_MS + 100, Cloud.SILENCE_MS + Cloud.LOAD_STALL_MS + 100, str(loading)])
	var last_word := [_silent_for(host_key, guest_key, Cloud.SILENCE_MS + Cloud.LOAD_STALL_MS - 1000, Cloud.SILENCE_MS + Cloud.LOAD_STALL_MS - 1000),
		_silent_for(host_key, guest_key, Cloud.SILENCE_MS + Cloud.LOAD_STALL_MS + 100, Cloud.SILENCE_MS + Cloud.LOAD_STALL_MS + 100)]
	_check(last_word[0].ended == [] and last_word[1].ended == ["left"],
		"its last word a keep-alive: the other phone is waited for SILENCE_MS + LOAD_STALL_MS, no longer (%s)" % str(last_word))
	var none := [_silent_for(host_key, guest_key, Cloud.SILENCE_MS - 1000, -1), _silent_for(host_key, guest_key, Cloud.SILENCE_MS + 100, -1)]
	_check(none[0].started and not none[0].ka and none[0].ended == [] and none[1].ended == ["left"],
		"no keep-alive heard: a silent other phone has left after SILENCE_MS as before (%s)" % str(none))
	var loaded := [_silent_for(host_key, guest_key, Cloud.SILENCE_MS - 1000, 20000), _silent_for(host_key, guest_key, Cloud.SILENCE_MS + 100, 20000)]
	_check(loaded[0].ended == [] and loaded[1].ended == ["left"],
		"in the match, its last keep-alive 20 s ago: a silent other phone has left after SILENCE_MS as before (%s)" % str(loaded))


## A local match whose other phone has been silent `gap` ms, its last keep-alive heard `ka_ago` ms ago
## (-1: none): in the match at first (started), the keep-alive taken from the room (ka), and what ended
## at the next frame ([]: still in the match). The clock is the real one: the times heard move back.
func _silent_for(host_key: CryptoKey, guest_key: CryptoKey, gap: int, ka_ago: int) -> Dictionary:
	var h := _host(host_key)
	var g := _guest(guest_key)
	var aes := Crypto.new().generate_random_bytes(32)
	var mac := Crypto.new().generate_random_bytes(32)
	h._enter_room({"id": g.my_id, "name": "GUEST WOLF", "bundle": "default", "room": "lan", "aes": aes, "mac": mac})
	g._enter_room({"id": h.my_id, "name": "HOST WOLF", "bundle": "default", "room": "lan", "aes": aes, "mac": mac})
	h._ok = true
	h._on_room(g._room_packet({"k": "join", "wv": Weapons.NUMBERS_V}))
	var out := {"started": h.in_session, "ka": false, "ended": []}
	h.session_ended.connect(func(why: String) -> void: out.ended.append(why))
	if ka_ago >= 0:
		h._on_room(g._room_packet({"k": "ka"}))
		out.ka = h._peer_ka_ms == h._last_heard
	var now := Time.get_ticks_msec()
	h._last_heard = now - gap
	if ka_ago >= 0:
		h._peer_ka_ms = now - ka_ago
	h._process(0.016)
	h.free()
	g.free()
	return out


## S1 / E6: the host's ACCEPT over real connections on this machine (a game port the system picks).
## The host's clock (`now`) is the real one, moved on by hand for the waits; the connections are real.
func _accept(host_key: CryptoKey, guest_key: CryptoKey, third_key: CryptoKey) -> void:
	Game.profile.name = "WIFI WOLF"
	var h := _host(host_key)
	h._server = TCPServer.new()
	if h._server.listen(0, "127.0.0.1") != OK:
		_check(false, "a game port on this machine for the ACCEPT checks")
		h.free()
		return
	h._server_port = h._server.get_local_port()
	var listed := Lan.read_beacon(JSON.stringify(h.beacon()).to_utf8_buffer())
	listed["ip"] = "127.0.0.1"
	Game.profile.name = "THIRD"
	var third := _guest(third_key)
	var third_msg := _framed(third.pair_message(listed, h.code)[0])
	Game.profile.name = "GUEST WOLF"
	var g := _guest(guest_key)
	g.role = "join"
	g.hosts[h.my_id] = listed.duplicate()
	var failed: Array[String] = []
	g.pair_failed.connect(func(why: String) -> void: failed.append(why))
	var asks := [0]
	h.ask_changed.connect(func() -> void: asks[0] += 1)
	var now := [Time.get_ticks_msec()]
	var both := func() -> void:
		h._poll_server(now[0])
		g._poll_tcp()
	# The right code: the guest waits for the host's player, who is asked (its name and tag).
	var t0: int = now[0]
	_check(g.join(h.my_id, h.code), "the guest connects with the right code")
	_settle(func() -> bool: return g.waiting_accept, both)
	_check(g.waiting_accept and not h.asking.is_empty() and h.asking.who.id == g.my_id and h.asking.who.name == "GUEST WOLF" and asks[0] == 1
		and h._pending.is_empty() and not h.beaconing() and g.paired_with() == "WIFI WOLF" and not g._ok and h._room == "",
		"a right code waits for the host's ACCEPT, in the host's one asking slot (no beacon meanwhile)")
	var waited := g._accept_ms - Time.get_ticks_msec()
	g._on_frame("{\"t\":\"wait\"}".to_utf8_buffer())
	var waited_again := g._accept_ms - Time.get_ticks_msec()
	_check(waited > Lan.ACCEPT_WAIT_MS + 5000 - Cloud.JOIN_TIMEOUT_MS - 3000 and waited <= Lan.ACCEPT_WAIT_MS + 5000 - Cloud.JOIN_TIMEOUT_MS
		and waited_again <= waited, "the guest waits ACCEPT_WAIT_MS and a little, once: a second \"wait\" does not keep it longer")
	_check(LobbyLan.line_for(g, "") == "WAITING FOR WIFI WOLF TO ACCEPT...  YOUR TAG #%s" % Cloud.friend_code(g.my_id)
		and LobbyLan.line_for(h, "").begins_with("ACCEPT OR NO? NO BY ITSELF IN ") and h.ask_left_s(t0) == Lan.ACCEPT_WAIT_MS / 1000,
		"the guest shows its own tag while it waits; the host's player has %d s to answer (%s / %s)"
		% [Lan.ACCEPT_WAIT_MS / 1000, LobbyLan.line_for(g, ""), LobbyLan.line_for(h, "")])
	# Kept past PAIR_WAIT_MS while the host's player looks at the prompt; a second guest is busy.
	now[0] = t0 + Lan.PAIR_WAIT_MS + 1000
	both.call()
	_check(not h.asking.is_empty() and g.waiting_accept and failed.is_empty(), "the asking guest is kept past PAIR_WAIT_MS")
	var raw := StreamPeerTCP.new()
	raw.connect_to_host("127.0.0.1", h._server_port)
	_settle(func() -> bool: return raw.get_status() == StreamPeerTCP.STATUS_CONNECTED, func() -> void: raw.poll())
	raw.put_data(third_msg)
	var busy_frame := _framed({"t": "no", "why": "busy"})
	_settle(func() -> bool: return raw.get_available_bytes() >= busy_frame.size(), func() -> void:
		h._poll_server(now[0])
		raw.poll())
	var got: PackedByteArray = raw.get_data(raw.get_available_bytes())[1] if raw.get_available_bytes() > 0 else PackedByteArray()
	_check(got == busy_frame and busy_frame.hex_encode() == "00177b2274223a226e6f222c22776879223a2262757379227d" and h.asking.who.id == g.my_id,
		"a second guest meanwhile gets \"busy\" (%s) and the first one keeps the slot" % got.get_string_from_ascii())
	raw.disconnect_from_host()
	# No answer within ACCEPT_WAIT_MS: "slow" for the guest, the slot is free again.
	now[0] = t0 + Lan.ACCEPT_WAIT_MS + 1
	_settle(func() -> bool: return not failed.is_empty(), both)
	_check(h.asking.is_empty() and h.beaconing() and h.last_ask == {"name": "GUEST WOLF", "why": "slow"} and failed == ["slow"]
		and g.refused_by == "WIFI WOLF" and g._room == "" and not g.waiting_accept,
		"no answer within %d s: the guest hears \"slow\" and the slot is free again (%s)" % [Lan.ACCEPT_WAIT_MS / 1000, str(failed)])
	# NO: "declined".
	now[0] += Lan.WRONG_GAP_MS
	failed.clear()
	g.join(h.my_id, h.code)
	_settle(func() -> bool: return g.waiting_accept, both)
	h.answer_guest(false)
	_settle(func() -> bool: return not failed.is_empty(), both)
	_check(failed == ["declined"] and h.asking.is_empty() and h.last_ask.why == "declined" and g.refused_by == "WIFI WOLF",
		"NO tells the guest \"declined\" (%s)" % str(failed))
	# A guest that gives up (it closes the connection while it waits) frees the slot. PROTOCOL 4's
	# "wait" frame, byte for byte.
	now[0] += Lan.WRONG_GAP_MS
	raw = StreamPeerTCP.new()
	raw.connect_to_host("127.0.0.1", h._server_port)
	_settle(func() -> bool: return raw.get_status() == StreamPeerTCP.STATUS_CONNECTED, func() -> void: raw.poll())
	raw.put_data(third_msg)
	var wait_frame := _framed({"t": "wait"})
	_settle(func() -> bool: return raw.get_available_bytes() >= wait_frame.size(), func() -> void:
		h._poll_server(now[0])
		raw.poll())
	got = raw.get_data(raw.get_available_bytes())[1] if raw.get_available_bytes() > 0 else PackedByteArray()
	var asker_name := String((h.asking.get("who", {}) as Dictionary).get("name", ""))
	_check(got == wait_frame and wait_frame.hex_encode() == "000c7b2274223a2277616974227d" and asker_name == "THIRD",
		"the host's \"wait\" frame (%s)" % got.hex_encode())
	raw.disconnect_from_host()
	_settle(func() -> bool: return h.asking.is_empty(), func() -> void: h._poll_server(now[0]))
	_check(h.asking.is_empty() and h.last_ask == {"name": "THIRD", "why": "gone"}, "a guest that gives up frees the slot (%s)" % str(h.last_ask))
	# ACCEPT: "ok", and the room's keys work over the same connection.
	now[0] += Lan.WRONG_GAP_MS
	failed.clear()
	g.join(h.my_id, h.code)
	_settle(func() -> bool: return g.waiting_accept, both)
	h.answer_guest(true)
	_settle(func() -> bool: return g._ok, both)
	_check(g._ok and not g.waiting_accept and h._ok and h.is_host and h.paired_with() == "GUEST WOLF" and h.last_ask == {"name": "GUEST WOLF", "why": "ok"}
		and h.asking.is_empty() and not h.beaconing() and failed.is_empty() and absi(g._accept_ms - Time.get_ticks_msec()) < 3000,
		"ACCEPT lets the guest in (\"ok\"; the room handshake then has its usual time)")
	g._room_send({"k": "join", "wv": Weapons.NUMBERS_V})
	_settle(func() -> bool: return h.in_session, func() -> void: h._poll_tcp())
	h._room_send({"k": "join", "wv": Weapons.NUMBERS_V})
	_settle(func() -> bool: return g.in_session, func() -> void: g._poll_tcp())
	_check(h.in_session and g.in_session and h.opponent.get("id") == g.my_id and g.opponent.get("id") == h.my_id,
		"after ACCEPT both phones are in the match over that connection, with the same keys")
	# S5: the guest's game stops taking what the host sends (frozen, or gone without a word): the
	# host never waits on it; past MAX_QUEUE waiting it ends the match as connection lost.
	var ended: Array[String] = []
	h.session_ended.connect(func(reason: String) -> void: ended.append(reason))
	var chunk := PackedByteArray()
	chunk.resize(4000)
	var most := 0
	var frames := 0
	while h._tcp != null and frames < 20000:
		h._send_frame(chunk)
		frames += 1
		most = maxi(most, h._outq_bytes)
		if frames % 16 == 0:
			h._poll_tcp()
	_check(h._tcp == null and not h.in_session and ended == ["connection lost"] and most <= Lan.MAX_QUEUE + 4002 and h._outq_bytes == 0,
		"a phone that takes nothing: the host never waits, and past %d KB waiting the match ends as connection lost (%d frames, %s)"
		% [Lan.MAX_QUEUE / 1024, frames, str(ended)])
	h.free()
	g.free()
	third.free()


## A host that lets the guest in ("ok") and then says "ok" again and again without ever starting the
## match: only its first "ok" counts (as only the first "wait"), so the guest still gives up
## JOIN_TIMEOUT_MS after it (Cloud._tick_room): a host cannot keep this phone waiting.
func _ok_once(host_key: CryptoKey, guest_key: CryptoKey) -> void:
	Game.profile.name = "WIFI WOLF"
	var h := _host(host_key)
	var port := TCPServer.new()             # (the host's game port: it takes the connection and never answers)
	if port.listen(0, "127.0.0.1") != OK:
		_check(false, "a game port on this machine for the repeated \"ok\" check")
		h.free()
		return
	h._server_port = port.get_local_port()
	var listed := Lan.read_beacon(JSON.stringify(h.beacon()).to_utf8_buffer())
	listed["ip"] = "127.0.0.1"
	Game.profile.name = "GUEST WOLF"
	var g := _guest(guest_key)
	g.role = "join"
	g.hosts[h.my_id] = listed
	var gave_up: Array[String] = []
	g.invite_failed.connect(func(who: String) -> void: gave_up.append(who))
	var ok := "{\"t\":\"ok\"}".to_utf8_buffer()
	var joined := g.join(h.my_id, h.code)
	g._on_frame("{\"t\":\"wait\"}".to_utf8_buffer())
	g._on_frame(ok)
	var first := g._accept_ms
	var let_in := g._ok and not g.waiting_accept and absi(first - Time.get_ticks_msec()) < 3000
	var moved := 0                          # how far a later "ok" moved the give-up clock (ms)
	for i in 3:
		OS.delay_msec(20)
		g._on_frame(ok)
		moved = maxi(moved, g._accept_ms - first)
	g._tick_room(0.0, first + Cloud.JOIN_TIMEOUT_MS)
	var waits := g._room != "" and gave_up.is_empty()
	g._tick_room(0.0, first + Cloud.JOIN_TIMEOUT_MS + 1)
	_check(joined and let_in and moved == 0 and waits and g._room == "" and gave_up == ["WIFI WOLF"],
		"a host that says \"ok\" again and again cannot keep the guest waiting: it gives up %d s after the first (moved %d ms, gave up: %s)"
		% [Cloud.JOIN_TIMEOUT_MS / 1000, moved, str(gave_up)])
	g.free()
	h.free()
	port.stop()


## S6: a match without internet stays in HISTORY only; RECENT lists the online opponents.
func _recent() -> void:
	var before: Array = (Game.profile.recent as Array).duplicate(true)
	var them := "0123456789abcdef0123456789abcdef"
	Game.record_match({"mode_id": "lonewolf", "enemy": "WIFI WOLF", "enemy_id": them, "won": true, "local": true,
		"score_player": 2, "score_bot": 1})
	var last: Dictionary = Game.profile.history[0]
	_check(last.get("local") == true and last.get("id") == them and Game.profile.recent == before,
		"a match without internet is in HISTORY, not in RECENT (%s)" % str(Game.profile.recent))
	Game.record_match({"mode_id": "lonewolf", "enemy": "NET WOLF", "enemy_id": them, "won": false, "score_player": 0, "score_bot": 2})
	_check((Game.profile.recent as Array).size() == before.size() + 1 and Game.profile.recent[0].id == them,
		"an online match puts the opponent in RECENT")


## The tab's guide and the notes of a JOIN that did not get through name the phone settings that most
## often stop a hotspot match: the joining phone's mobile data (on a hotspot without internet its
## connection goes there) and a VPN, and the mic allowed in the lobby (MIC TEST). The host's own answers
## (a wrong code, busy, NO, no answer in time) are no network failure: their notes stay as they were.
func _guide() -> void:
	_check(LobbyLan.GUIDE == "One phone: turn on hotspot. Other phone: join it and TURN MOBILE DATA OFF. VPN off on both. Keep the phone's "
		+ "microphone access on and allow the mic in SETTINGS > SOUND > VOICE CHAT > Mic test before a match. (The same Wi-Fi works too.)"
		and LobbyLan.GUIDE.contains("MOBILE DATA OFF") and LobbyLan.GUIDE.contains("VPN off"),
		"the guide says: the joining phone's mobile data off, VPN off, the mic allowed in MIC TEST (%s)" % LobbyLan.GUIDE)
	var notes := [LobbyLan.CONNECT_FAILED, LobbyLan.pair_failed_note("gone", "HOST WOLF"), LobbyLan.pair_failed_note("", "HOST WOLF"),
		LobbyLan.unreachable_note("HOST WOLF")]
	_check(notes == ["COULD NOT CONNECT - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN", "THE OTHER PHONE WENT AWAY - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN",
		"THE OTHER PHONE WENT AWAY - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN", "HOST WOLF COULD NOT BE REACHED - MOBILE DATA OFF, VPN OFF, THEN TRY AGAIN"]
		and notes.all(func(n: String) -> bool: return n.contains("MOBILE DATA OFF")),
		"a JOIN that did not get through says: mobile data off, VPN off, then try again (%s)" % str(notes))
	var answers := ["code", "busy", "declined", "slow"].map(func(why: String) -> String: return LobbyLan.pair_failed_note(why, "HOST WOLF"))
	_check(answers == ["WRONG CODE: ASK FOR IT AGAIN", "THAT GAME IS BUSY", "HOST WOLF SAID NO", "HOST WOLF DID NOT ACCEPT IN TIME: TRY AGAIN"],
		"the host's own answers keep their notes (%s)" % str(answers))
