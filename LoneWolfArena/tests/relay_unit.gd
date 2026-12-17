extends RefCounted
## The game's own relay (scripts/cloud.gd, "THE RELAY"; its code: server/relay/src), run from
## tests/run_tests.gd:
## - the login: relay_text is the text every call to the game's server signs (ServerApi.signed_text)
##   for "RELAY /mqtt" with no body, exactly the relay's relayText; relay_password "<ms>.<signature>"
##   verifies with the player's public key (for that time only) and passes the checks' relay
##   (tests/mqtt_mock.gd login_error), which refuses a time 13 h off and a user that is not an id;
##   the CONNECT is MQTT 3.1.1, a clean session with a user and a password, keep-alive 0, and its time
##   is on the server's clock (Server.server_offset);
## - the start-up order (login_ready: the server's hello first, HELLO_WAIT_MS at most) and the CONNACK 5
##   paths: no account yet -> the hello goes, the relay again within a second of its answer; SERVER IS
##   FULL / a closed account / a blocked one (403 "blocked": no hello for it either) -> offline with
##   the lobby's words, asked again only REFUSED_RETRY_S later, within a second once unblocked;
##   refused with an account -> REFUSED_RETRY_S at the soonest; a refusal seen only as the relay's
##   clean close before any CONNACK (closed_as_refused) counts as one; a SUBSCRIBE ends its message;
## - the back-off (retry_delay, _link_failed): doubling, capped (lower in a match), jittered, never
##   under 0.7 s; a link that broke soon keeps the count growing, a long one starts it over;
## - presence: alone in the lobby nothing after the first announce; with another player one every
##   PRESENCE_S; a newcomer answered within ANNOUNCE_REPLY_S, and so is a listed phone back with an
##   empty list ("nw": its app was killed), once every NW_REPLY_S at most; a newcomer past the reply
##   budget is owed its answer, not dropped; a match at once, a new look after CARD_CHANGE_S; the own
##   announce's echo times relay_rtt, one overdue is a dead link; a signed "bye" takes its player
##   off the list (a forged or an old one does not), and QUIT says it before the app quits;
## - the pace: a burst of packets (DELETE MY DATA's deletes) never puts more than the relay's
##   RATE_PER_S packets in one calendar second, and a heavy match's steady rate is never held back;
## - groups and rooms: the beat every GROUP_SLOW_BEAT_S between phones of this version only (each
##   says "bt"), GROUP_BEAT_S with an older one; seated in a room's group no join asks;
## - the topics: every topic and filter the game uses passes the relay's okTopic, every filter its
##   maySubscribe, every live message mayPublish and every retained one mayRetain (as its owner);
##   the fr / fa / fm filters bring this phone's waiting messages and nothing else; what the relay
##   refuses (a filter over every class, someone else's private messages or card) it refuses;
## - a match's voice through the relay rides with the state (Cloud._hold_voice): a frame waits for
##   this phone's next state and leaves right after it (one WebSocket message), goes at once while
##   no state flows (before the first, standing still), alone once it waited VOICE_HOLD_MS, never
##   behind the next frame, and a room left drops it;
## - a stalled link (a phone network that holds what the phone sends, then hands it over at once):
##   the PINGREQ that rides with the traffic (PROBE_MS) finds it within STALL_MS, states, the host's
##   bots and voice frames are dropped until its answer, and the backlog and what follows it put at
##   most SEND_BURST + SEND_RATE packets in the relay's busiest second (not RATE_PER_S + 1: the
##   relay would cut the link as it recovers); a healthy link, even a slow one, drops nothing.

const Mock := preload("res://tests/mqtt_mock.gd")

var t: Node


## A Cloud that keeps what it would send: JSON messages, raw publishes and packets.
class Spy extends Cloud:
	var said: Array = []          # [topic, Dictionary]
	var raw: Array = []           # [topic, payload, retain]
	var packets: Array = []

	func _publish(topic: String, payload: PackedByteArray, retain := false) -> void:
		raw.append([topic, payload, retain])

	func _publish_json(topic: String, d: Dictionary) -> void:
		said.append([topic, d.duplicate(true)])
		_publish(topic, JSON.stringify(d).to_utf8_buffer())

	func _send_packet(p: PackedByteArray) -> void:
		packets.append(p)

	## The lobby messages of kind `kind` said so far.
	func lobby(kind := "hi") -> Array:
		return said.filter(func(m: Array) -> bool: return String(m[0]) == ROOT + "/lobby" and String((m[1] as Dictionary).get("t", "")) == kind)


## A Cloud whose own _publish / _subscribe run (their topic guard) and whose packets are kept.
class PacketSpy extends Cloud:
	var packets: Array = []

	func _send_packet(p: PackedByteArray) -> void:
		packets.append(p)


## A Cloud that keeps the kinds of the match-room messages it would send, in order.
class RoomSpy extends Cloud:
	var kinds: Array = []

	func _room_send(d: Dictionary) -> void:
		kinds.append(String(d.get("k", "")))


## A Cloud on an open link of the test's: the WebSocket messages it puts on the wire, each as
## [ms, packets in it, whether it ends with a PINGREQ]; the test flushes (_flush(false, spy_clock)).
class WireSpy extends Cloud:
	var spy_wire: Array = []
	var spy_clock := 0
	var spy_seen := 0

	func _wire_open() -> bool:
		return true

	func _send_packet(p: PackedByteArray) -> void:
		_out_q.append(p)

	func _wire(_msg: PackedByteArray) -> void:
		spy_wire.append([spy_clock, _wire_n - spy_seen, _probe_n == _wire_n and _pingreq_ms == spy_clock])
		spy_seen = _wire_n


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	var saved_profile := Game.profile.duplicate(true)
	var saved_settings := Game.settings.duplicate(true)
	var saved_at := Game.autotest
	var saved_server := [Server.hello_ok, Server.full, Server.closed, Server.server_offset, Server.transport, Server.identity]
	Game.autotest = "unit"                  # nothing is saved
	var key := Crypto.new().generate_rsa(2048)
	var other := Crypto.new().generate_rsa(2048)
	me._login(key)
	me._start_order(key)
	me._refused(key)
	me._backoff()
	me._presence(key, other)
	me._pace()
	me._groups(key)
	me._topics(key, other)
	me._junk_senders(key, other)
	me._voice_rides()
	me._stall()
	Server.hello_ok = saved_server[0]
	Server.full = saved_server[1]
	Server.closed = saved_server[2]
	Server.server_offset = saved_server[3]
	Server.transport = saved_server[4]
	Server.identity = saved_server[5]
	NetChat.reset_for_test()
	Game.profile = saved_profile
	Game.settings = saved_settings
	Game.autotest = saved_at


func _check(ok: bool, what: String) -> void:
	t._check(ok, what)


## The strings of a CONNECT packet: [protocol, level, flags, keep-alive, client id, user, password].
static func _read_connect(p: PackedByteArray) -> Array:
	var i := 1
	while p[i] & 0x80:
		i += 1
	var b := p.slice(i + 1)
	var out := []
	var o := 0
	var proto_n := (b[0] << 8) | b[1]
	out.append(b.slice(2, 2 + proto_n).get_string_from_utf8())
	o = 2 + proto_n
	out.append(int(b[o]))
	out.append(int(b[o + 1]))
	out.append((b[o + 2] << 8) | b[o + 3])
	o += 4
	for _k in 3:
		var n := (b[o] << 8) | b[o + 1]
		out.append(b.slice(o + 2, o + 2 + n).get_string_from_utf8())
		o += 2 + n
	return out


func _login(key: CryptoKey) -> void:
	var pk := key.save_to_string(true)
	var id := pk.sha256_text().left(32)
	var ts := 1796400000123
	_check(Cloud.relay_text(ts) == "WA1\nRELAY\n/mqtt\n1796400000123\ne3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
		"the relay's login signs its own text (server/relay relayText)")
	_check(Cloud.relay_text(ts) == ServerApi.signed_text("RELAY", "/mqtt", ts, ""), "... the server's signed text for RELAY /mqtt with no body")
	var pw := Cloud.relay_password(ts, key)
	var dot := pw.find(".")
	var sig := Marshalls.base64_to_raw(pw.substr(dot + 1))
	var pub := CryptoKey.new()
	pub.load_from_string(pk, true)
	var c := Crypto.new()
	_check(pw.left(dot) == str(ts) and sig.size() == 256 and c.verify(HashingContext.HASH_SHA256, Cloud.relay_text(ts).sha256_buffer(), sig, pub),
		"the password is <ms>.<signature> and verifies with the player's public key")
	_check(not c.verify(HashingContext.HASH_SHA256, Cloud.relay_text(ts + 1).sha256_buffer(), sig, pub), "... for its own time only")
	var err := Mock.login_error(id, pw, ts + 1000)
	_check(err == "", "the checks' relay takes the login (%s)" % err)
	_check(Mock.login_error(id, pw, ts + 13 * 3600 * 1000) != "" and Mock.login_error(id, pw, ts - 13 * 3600 * 1000) != ""
		and Mock.login_error(id, pw, ts + 11 * 3600 * 1000) == "", "a time 13 h off is refused, 11 h is not (the relay's CLOCK_SLACK)")
	_check(Mock.login_error("PLAYER", pw, ts) != "" and Mock.login_error(id, "x" + pw, ts) != "" and Mock.login_error(id, str(ts) + ".abc", ts) != "",
		"a user that is not an id, a bad time, a short signature: refused")
	var f := _read_connect(Cloud.connect_packet("lw01", id, pw))
	_check(f[0] == "MQTT" and f[1] == 4 and f[2] == 0xC2 and f[3] == 0 and f[4] == "lw01" and f[5] == id and f[6] == pw,
		"CONNECT: MQTT 3.1.1, clean session, user and password, keep-alive 0 (the WebSocket pings keep the link) (%s)" % str(f.slice(0, 5)))
	# The time on the server's clock: a phone 13 h behind it still gets in.
	var spy := Spy.new()
	spy._use_key(key)
	Server.server_offset = 13 * 3600 * 1000
	spy._send_connect()
	var sent := _read_connect(spy.packets.back())
	var their := int(String(sent[6]).get_slice(".", 0))
	_check(sent[5] == id and absi(their - (Cloud.unix_ms() + Server.server_offset)) < 5000 and spy._sent_connect,
		"the CONNECT signs in as the player, its time on the server's clock (Server.server_offset)")
	_check(Mock.login_error(id, String(sent[6]), Cloud.unix_ms() + Server.server_offset) == "", "... which the relay takes")
	var cids := {}
	for _i in 3:
		spy._send_connect()
		cids[String(_read_connect(spy.packets.back())[4])] = true
	_check(cids.size() == 3, "every link has a client id of its own")
	Server.server_offset = 0
	spy.free()


func _start_order(key: CryptoKey) -> void:
	_check(Cloud.login_ready(true, 0, false), "the server's hello answered: the relay at once")
	_check(not Cloud.login_ready(false, Cloud.HELLO_WAIT_MS - 1, false), "no answer to the hello yet: the relay waits")
	_check(Cloud.login_ready(false, Cloud.HELLO_WAIT_MS, false), "... HELLO_WAIT_MS at most (an account from an earlier run gets in)")
	_check(Cloud.login_ready(false, 0, true), "a test relay: at once")
	var named := OS.get_environment("LW_MQTT_URL")
	_check(Cloud.relay_url() == (named if named != "" else Cloud.DEAD_RELAY_URL),
		"a run that is not an exported build: the relay a check names, else the dead local one")
	var c := Spy.new()
	c._use_key(key)
	c._want_lobby = true
	Server.closed = false
	Server.full = true
	c._connect()
	_check(c._ws == null and c.status == "offline" and c.relay_refused == "full" and c._retry_t >= Cloud.REFUSED_RETRY_S
		and c.offline_line().begins_with("SERVER IS FULL"), "SERVER IS FULL: no link at all, the lobby says so, not asked again soon")
	Server.full = false
	Server.closed = true
	c._connect()
	_check(c._ws == null and c.relay_refused == "closed" and c.offline_line().contains("MOVED TO ANOTHER PHONE"),
		"a closed account: no link, the lobby says why")
	Server.closed = false
	c.free()


func _refused(key: CryptoKey) -> void:
	var asked: Array = []
	Server.transport = func(req: Dictionary, done: Callable) -> void:
		asked.append(String(req.get("path", "")))
		done.call(0, "")                 # (no answer: the hello failed)
	var c := Spy.new()
	c._use_key(key)
	c._want_lobby = true
	var saved_q := [Server._busy, Server._queue.duplicate(), Server._hello_wait]
	Server._busy = false                 # (no call of an earlier test in the way)
	Server._queue = []
	Server._hello_wait = false
	Server.identity = c
	Server.hello_ok = false
	Server.full = false
	Server.closed = false
	c._connected = false
	c._rx = PackedByteArray([0x20, 0x02, 0x00, 0x05])     # CONNACK 5
	c._parse()
	_check(not c._connected and c.status == "offline" and c.relay_refused == "hello" and c._retry_t >= 30.0
		and asked.any(func(p: String) -> bool: return p.ends_with(ServerApi.HELLO_PATH)),
		"CONNACK 5 before the server's hello answered: the hello goes now, the relay waits (%s, %.1f s)" % [str(asked), c._retry_t])
	_check(c.offline_line().contains("RETRYING"), "... and the lobby says it is retrying")
	Server.hello_ok = true               # the hello answers: the account exists
	c._process(0.0)
	_check(c.relay_refused == "" and c._retry_t > 0.0 and c._retry_t <= 1.0, "the hello answered: the relay again within a second (%.2f s)" % c._retry_t)
	c._rx = PackedByteArray([0x20, 0x02, 0x00, 0x05])
	c._parse()
	_check(c.relay_refused == "refused" and c._retry_t >= Cloud.REFUSED_RETRY_S, "refused with an account the server knows: asked again REFUSED_RETRY_S later")
	Server.full = true
	c._rx = PackedByteArray([0x20, 0x02, 0x00, 0x05])
	c._parse()
	_check(c.relay_refused == "full" and c._retry_t >= Cloud.REFUSED_RETRY_S and c.offline_line().begins_with("SERVER IS FULL"),
		"refused while the server is full: offline with the lobby's words, no retry storm")
	Server.full = false
	Server.closed = true                 # 403 "blocked": the admin panel's BLOCK (ServerApi._close)
	Server.account_blocked = true
	var asked_n := asked.size()
	c._rx = PackedByteArray([0x20, 0x02, 0x00, 0x05])
	c._parse()
	_check(c.relay_refused == "blocked" and c._retry_t >= Cloud.REFUSED_RETRY_S and asked.size() == asked_n
		and c.offline_line().begins_with("THIS ACCOUNT IS BLOCKED"),
		"refused while the account is blocked: offline with the lobby's words, no hello, no retry storm (%.0f s)" % c._retry_t)
	c._retry_t = 0.0
	c._connect()
	_check(c._ws == null and c.relay_refused == "blocked" and c._retry_t >= Cloud.REFUSED_RETRY_S and asked.size() == asked_n,
		"... and no login while it stays blocked")
	Server.closed = false                # UNBLOCK: ServerApi's next hello was answered
	Server.account_blocked = false
	c._process(0.0)
	_check(c.relay_refused == "" and c._retry_t > 0.0 and c._retry_t <= 1.0, "unblocked: the relay again within a second (%.2f s)" % c._retry_t)
	_check(Cloud.refusal(false, true, true, true) == "blocked" and Cloud.refusal(false, true, true) == "closed"
		and Cloud.refusal(true, true, true, true) == "full", "a blocked account's refusal is its own (not a recovery's \"closed\")")
	c._rx = PackedByteArray([0x20, 0x02, 0x00, 0x00])     # CONNACK 0
	c._parse()
	_check(c._connected and c.status == "online" and c.relay_refused == "" and c._pingreq_ms > 0,
		"CONNACK 0: online, the refusal forgotten, the round trip measured at once")
	var subs := []
	for p: PackedByteArray in c.packets:
		if p[0] == 0x82:
			subs.append(p.slice(6, 6 + ((p[4] << 8) | p[5])).get_string_from_utf8())
	var waiting := [Cloud.ROOT + "/fr/" + c.my_id + "/+", Cloud.ROOT + "/fa/" + c.my_id + "/+", Cloud.ROOT + "/fm/" + c.my_id + "/+"]
	_check(subs.has(Cloud.ROOT + "/u/" + c.my_id) and waiting.all(func(f: String) -> bool: return subs.has(f)) and subs.has(Cloud.ROOT + "/lobby"),
		"on the new link: the inbox, a filter for each class of what waits (fr / fa / fm), the lobby (%s)" % str(subs))
	_check(subs.all(func(f: String) -> bool: return Mock.ok_topic(f, true) and Mock.may_subscribe(c.my_id, f)),
		"the relay grants every one of them (one class a filter, only this phone's own private ones)")
	# Both relays send CONNACK 5 and close at once: the WebSocket shows only the close (1000).
	_check(Cloud.closed_as_refused(false, true, 1000), "a clean close after the CONNECT and before any CONNACK is the relay's refusal")
	_check(not Cloud.closed_as_refused(false, true, -1) and not Cloud.closed_as_refused(false, true, 1006)
		and not Cloud.closed_as_refused(false, true, 1001) and not Cloud.closed_as_refused(true, true, 1000)
		and not Cloud.closed_as_refused(false, false, 1000),
		"... and nothing else is: no close frame (the network), the host going away, a close after the CONNACK or before the CONNECT")
	# Each SUBSCRIBE ends its WebSocket message: a fault in the relay's retained lookup that follows
	# it loses nothing else (the relay's first version: a LIKE pattern over 50 bytes, any longer filter).
	var long := subs.filter(func(f: String) -> bool: return Mock.like_length(f) > Mock.LIKE_MAX).size()
	_check(long > 0 and c.packets.all(func(p: PackedByteArray) -> bool: return Cloud.ends_message(p) == (p[0] == 0x82))
		and not Cloud.ends_message(PackedByteArray()),
		"every SUBSCRIBE ends its WebSocket message, nothing else does (filters too long for the relay's lookup here: %d)" % long)
	Server.identity = null
	Server.transport = Callable()
	Server._busy = saved_q[0]
	Server._queue = saved_q[1]
	Server._hello_wait = saved_q[2]
	c.free()


func _backoff() -> void:
	_check(is_equal_approx(Cloud.retry_delay(1, false, 0.5), Cloud.RETRY_MIN_S) and is_equal_approx(Cloud.retry_delay(2, false, 0.5), 2.0 * Cloud.RETRY_MIN_S)
		and is_equal_approx(Cloud.retry_delay(3, false, 0.5), 4.0 * Cloud.RETRY_MIN_S), "the wait doubles: 1 s, 2 s, 4 s")
	_check(is_equal_approx(Cloud.retry_delay(40, false, 0.5), Cloud.RETRY_MAX_S) and is_equal_approx(Cloud.retry_delay(40, true, 0.5), Cloud.RETRY_MATCH_S),
		"... up to RETRY_MAX_S, RETRY_MATCH_S in a match (its other players wait for this phone)")
	var lo := Cloud.retry_delay(1, false, 0.0)
	var hi := Cloud.retry_delay(1, false, 1.0)
	_check(lo >= 0.7 * Cloud.RETRY_MIN_S - 0.001 and hi <= 1.3 * Cloud.RETRY_MIN_S + 0.001 and hi - lo > 0.5 * Cloud.RETRY_MIN_S,
		"each wait has its jitter, and is never under 0.7 s: no tight loop (%.2f .. %.2f)" % [lo, hi])
	var c := Spy.new()
	c._up_ms = -1
	var waits := []
	for _i in 4:
		c._link_failed()
		waits.append(c._retry_t)
	_check(c._fail_n == 4 and waits[3] > waits[0] * 4.0 and c.status == "offline", "failed tries in a row wait longer each time (%s)" % str(waits))
	c._up_ms = 500000                               # a link the relay cut 2 s after taking it
	c._link_failed(502000)
	_check(c._fail_n == 5, "a link that broke soon after the relay took it counts as one more failure")
	c._up_ms = 500000
	c._link_failed(500000 + Cloud.STABLE_MS)
	_check(c._fail_n == 1 and c._retry_t <= 1.3 * Cloud.RETRY_MIN_S, "a good link that broke: the count starts over, back within a second or so")
	c.free()


func _presence(key: CryptoKey, other_key: CryptoKey) -> void:
	Game.profile.name = "LONEWOLF"
	var a := Spy.new()
	a._use_key(key)
	a._connected = true
	a._want_lobby = true
	var now := 10000000
	a._lobby_heard_ms = now - 10 * Cloud.PEER_TIMEOUT_MS
	a._announce_soon(0.0)
	a._tick_presence(0.016, now)
	_check(a.lobby().size() == 1, "coming online: an announce at once")
	for i in 600:
		a._tick_presence(1.0, now + 1000 * (i + 1))
	_check(a.lobby().size() == 1, "alone in the lobby: nothing more in 10 minutes (%d)" % a.lobby().size())
	now += 600000
	a.said.clear()
	a.peers["0123456789abcdef0123456789abcdef"] = {"name": "X", "bundle": "default", "pk": "", "seen": now, "ts": 0}
	for i in 600:
		a._tick_presence(1.0, now + 1000 * (i + 1))
	var n := a.lobby().size()
	_check(n >= 9 and n <= 11, "with another player in the lobby: one announce a minute (%d in 10 minutes)" % n)
	a.peers.clear()
	# A newcomer's signed announce: answered within ANNOUNCE_REPLY_S.
	var b := Spy.new()
	b._use_key(other_key)
	b._connected = true
	b._want_lobby = true
	var hb := b.hello_msg()
	a.said.clear()
	a._announce_t = Cloud.PRESENCE_S
	a._on_lobby(hb)
	a._tick_hellos()
	a._tick_presence(0.0, now)           # (the same frame: Cloud._process)
	_check(a.peers.has(b.my_id) and a._announce_t <= Cloud.ANNOUNCE_REPLY_S, "a newcomer is listed and answered soon")
	a._tick_presence(Cloud.ANNOUNCE_REPLY_S, now)
	_check(a.lobby().size() == 1, "... within ANNOUNCE_REPLY_S")
	# The own announce's echo times the relay's round trip; one that never comes means a dead link.
	var mine: Dictionary = a.lobby().back()[1]
	a.relay_rtt = -1
	a._echo_ts = int(mine.ts)
	a._echo_ms = Time.get_ticks_msec() - 80
	a._on_lobby(mine)
	_check(a.relay_rtt >= 80 and a.relay_rtt < 2000 and a._echo_ts == 0, "this phone's own announce back from the relay times relay_rtt (%d ms)" % a.relay_rtt)
	_check(Cloud.echo_overdue(50000, 7, 50000 - Cloud.ECHO_WAIT_MS, 0) and not Cloud.echo_overdue(50000, 7, 49000, 0)
		and Cloud.echo_overdue(50000, 0, 0, 50000 - Cloud.ECHO_WAIT_MS) and not Cloud.echo_overdue(50000, 0, 0, 0),
		"an own announce or a PINGREQ not back within ECHO_WAIT_MS: the link is dead")
	# A match beginning: at once. A new name: CARD_CHANGE_S later (a run of taps, one announce).
	a.said.clear()
	a.in_session = true
	a._tick_presence(0.016, now)
	_check(a.lobby().size() == 1 and bool((a.lobby()[0][1] as Dictionary).get("im", false)), "a match begins: friends see IN A MATCH at once")
	a.in_session = false
	a._tick_presence(0.016, now)
	a.said.clear()
	Game.profile.name = "LONEWOLF2"
	a._tick_presence(0.016, now)
	var soon := a.lobby().size()
	a._tick_presence(Cloud.CARD_CHANGE_S, now)
	_check(soon == 0 and a.lobby().size() == 1 and String((a.lobby()[0][1] as Dictionary).name) == "LONEWOLF2", "a new name goes out CARD_CHANGE_S later")
	# A signed bye takes the player off the list; one signed by another key, or an old one, does not.
	b._say_bye()
	var bye: Dictionary = b.lobby("bye").back()[1]
	_check(bye.keys().size() == 4 and bye.has("id") and bye.has("ts") and bye.has("sig"), "a bye carries the ID, its time and its signature only")
	var forged := bye.duplicate()
	forged.sig = Cloud._sign_with(key, Cloud.bye_text(b.my_id, int(bye.ts)))
	a._on_lobby(forged)
	a._tick_hellos()
	_check(a.peers.has(b.my_id), "a bye signed with another key changes nothing")
	var old := bye.duplicate()
	old.ts = int(hb.ts) - 1
	old.sig = Cloud._sign_with(other_key, Cloud.bye_text(b.my_id, int(old.ts)))
	a._on_lobby(old)
	a._tick_hellos()
	_check(a.peers.has(b.my_id), "a bye older than the player's last announce changes nothing")
	a._on_lobby(bye)
	a._tick_hellos()
	_check(not a.peers.has(b.my_id), "the player's own bye takes it off the list at once")
	# A phone whose app was killed (no bye) comes back within PEER_TIMEOUT_MS: the others still list
	# it, so it is new to nobody, and it lists nobody. Its announce says so ("nw") and is answered
	# (an older build's waited for the next PRESENCE_S, up to a minute alone in its lobby); a phone
	# that lists anyone says nothing of it; one player cannot make the lobby answer it more often
	# than every NW_REPLY_S.
	var a_alone := a.hello_msg().has("nw")
	a.peers["cd".repeat(16)] = {"name": "Y", "bundle": "default", "pk": "", "seen": now, "ts": 0}
	_check(bool(hb.get("nw", false)) and a_alone and not a.hello_msg().has("nw"), "an announce says nw only while its phone lists nobody")
	a.said.clear()
	a._announce_due = false
	a._announce_t = Cloud.PRESENCE_S
	a._buckets.erase("hi-reply")
	a._on_lobby(b.hello_msg())           # (b, new to a again after its bye)
	a._tick_hellos()
	a._tick_presence(0.0, now)
	a._tick_presence(Cloud.ANNOUNCE_REPLY_S, now)
	_check(a.peers.has(b.my_id) and a.lobby().size() == 1, "b listed again and answered")
	a.said.clear()
	a._buckets.erase("hi-reply")
	b.peers.clear()                      # (b's app killed and started again: it lists nobody)
	a._on_lobby(b.hello_msg())
	a._tick_hellos()
	a._tick_presence(0.0, now)
	var answered := a._announce_t <= Cloud.ANNOUNCE_REPLY_S
	a._tick_presence(Cloud.ANNOUNCE_REPLY_S, now)
	_check(answered and a.lobby().size() == 1, "a listed player back with an empty list (nw) is answered within ANNOUNCE_REPLY_S")
	a.said.clear()
	a._buckets.erase("hi-reply")
	a._on_lobby(b.hello_msg())
	a._tick_hellos()
	a._tick_presence(0.0, now)
	_check(not a._reply_owed and a._announce_t > Cloud.ANNOUNCE_REPLY_S, "... once every NW_REPLY_S at most (%.1f s)" % a._announce_t)
	b.peers[a.my_id] = {"name": "A", "bundle": "default", "pk": "", "seen": now, "ts": 0}
	var listing := b.hello_msg()
	b.peers.clear()
	a._buckets.erase("nw" + b.my_id)
	a._on_lobby(listing)
	a._tick_hellos()
	a._tick_presence(0.0, now)
	_check(not listing.has("nw") and not a._reply_owed and a._announce_t > Cloud.ANNOUNCE_REPLY_S, "a listed player that lists anyone is not answered")
	# Newcomers faster than the reply budget (REPLY_BURST at once, REPLY_RATE a second): the one it
	# cannot pay now is owed and answered as soon as the budget allows (an older build dropped it:
	# that newcomer waited for the next PRESENCE_S).
	var third := Spy.new()
	third._use_key(Crypto.new().generate_rsa(2048))
	third._connected = true
	third._want_lobby = true
	a.said.clear()
	a._buckets["hi-reply"] = [0.0, Time.get_ticks_msec()]     # (two replies just went)
	a._on_lobby(third.hello_msg())
	a._tick_hellos()
	a._tick_presence(0.0, now)
	_check(a.peers.has(third.my_id) and a._reply_owed and a._announce_t > Cloud.ANNOUNCE_REPLY_S, "a newcomer past the reply budget is owed its answer")
	a._buckets["hi-reply"] = [0.0, Time.get_ticks_msec() - int(1000.0 / Cloud.REPLY_RATE)]     # (the budget's next reply)
	a._tick_presence(0.0, now)
	a._tick_presence(Cloud.ANNOUNCE_REPLY_S, now)
	_check(not a._reply_owed and a.lobby().size() == 1, "... and answered as soon as the budget allows")
	third.free()
	# QUIT: the bye goes before the app quits (LobbyDialogs.quit_steps; the paid challenge's leave
	# comes after it: ServerApi.leave_then).
	var saved_paid := Server.paid
	Server.paid = {}
	b.said.clear()
	var quit_saw := []
	LobbyDialogs.quit_steps(b, func() -> void: quit_saw.append(b.lobby("bye").size()))
	Server.paid = saved_paid
	_check(quit_saw == [1], "QUIT says the signed bye before the app quits (%s)" % str(quit_saw))
	# Idle in the lobby: at most about 2 messages a minute (PRESENCE_S; the WebSocket's pings are free).
	_check(60.0 / Cloud.PRESENCE_S <= 2.0 and Cloud.HEARTBEAT_S >= 15.0 and Cloud.PEER_TIMEOUT_MS > 2 * int(Cloud.PRESENCE_S * 1000.0),
		"an idle phone announces at most twice a minute; a player is dropped only after two announces lost")
	a.free()
	b.free()


func _pace() -> void:
	# 400 packets at once (DELETE MY DATA with many friends), sent at 60 frames a second.
	var tokens := Cloud.SEND_BURST
	var waiting := 400
	var per_s := {}
	var last := 0
	var ms := 0
	while waiting > 0 and ms < 60000:
		tokens = Cloud.pace_refill(tokens, ms - last)
		last = ms
		var n := 0
		while waiting > 0 and tokens >= 1.0:
			waiting -= 1
			tokens -= 1.0
			n += 1
		per_s[ms / 1000] = int(per_s.get(ms / 1000, 0)) + n
		ms += 16
	var worst: int = per_s.values().max()
	_check(waiting == 0 and worst <= Mock.RATE_PER_S, "a burst of 400 packets goes out in %d s, %d in the busiest second (the relay cuts over %d)"
		% [ms / 1000, worst, Mock.RATE_PER_S])
	# A heavy match over the relay (a packet a frame at 60 frames a second: states, voice, events,
	# pings) is never held back.
	tokens = Cloud.SEND_BURST
	var held := 0
	last = 0
	for f in 600:
		ms = f * 16
		tokens = Cloud.pace_refill(tokens, ms - last)
		last = ms
		if tokens >= 1.0:
			tokens -= 1.0
		else:
			held += 1
	_check(held == 0, "a packet every frame (62 a second) is never held back (%d frames held)" % held)
	_check(Cloud.SEND_BURST + Cloud.SEND_RATE < Mock.RATE_PER_S, "the pace's worst second (burst and rate) stays under the relay's RATE_PER_S")


## Groups and rooms: the beat slows down between phones of this version only; a player seated in
## a room's group asks the host nothing more (the group's beats say the room is there).
func _groups(key: CryptoKey) -> void:
	var c := Spy.new()
	c._use_key(key)
	var a := "a1".repeat(16)
	var b := "b2".repeat(16)
	var cr := Crypto.new()
	c._grp = {"gid": "cd".repeat(16), "seq": 0, "aes": cr.generate_random_bytes(32), "mac": cr.generate_random_bytes(32)}
	c.group = {"leader": c.my_id, "members": [{"id": c.my_id}, {"id": a}, {"id": b}]}
	_check(c.group_beat_s() == Cloud.GROUP_BEAT_S and c._group_timeout_ms(a) == Cloud.GROUP_TIMEOUT_MS,
		"a group of older phones: the beat and the wait as before")
	c._grp.slow = {a: true}
	_check(c.group_beat_s() == Cloud.GROUP_BEAT_S and c._group_timeout_ms(a) == Cloud.GROUP_SLOW_TIMEOUT_MS
		and c._group_timeout_ms(b) == Cloud.GROUP_TIMEOUT_MS, "a leader with an older member beats as before; a member of this version is waited for longer")
	c._grp.slow[b] = true
	_check(c.group_beat_s() == Cloud.GROUP_SLOW_BEAT_S, "a leader whose members are all of this version beats every GROUP_SLOW_BEAT_S")
	c.group.leader = a
	_check(c.group_beat_s() == Cloud.GROUP_SLOW_BEAT_S, "a member of a leader of this version beats slowly")
	(c._grp.slow as Dictionary).erase(a)
	_check(c.group_beat_s() == Cloud.GROUP_BEAT_S, "... of an older leader as before")
	_check(Cloud.GROUP_SLOW_TIMEOUT_MS >= 3 * int(Cloud.GROUP_SLOW_BEAT_S * 1000.0) and Cloud.GROUP_TIMEOUT_MS >= 3 * int(Cloud.GROUP_BEAT_S * 1000.0),
		"a phone has left only after three beats did not come")
	var beat := {"k": "gbeat"}
	var sealed := c._group_packet(beat)
	var back := c._unseal(sealed, c._grp.aes, c._grp.mac)
	_check(beat.has("bt") and back.has("bt"), "what this phone says in its group says it is of this version (bt)")
	c.free()
	# Seated in a room's group: no asks; still joining: asks, and the join gives up in time.
	var g := Spy.new()
	g._use_key(key)
	g._connected = true
	g._grp = {"gid": "ef".repeat(16), "joining": false}
	g.group = {"leader": a, "room": "123456", "members": [{"id": a}, {"id": g.my_id}]}
	g._join = {"code": "123456", "key": cr.generate_random_bytes(32), "t": 100000, "ask_t": 0.0}
	g.join_state = "in"
	for i in 30:
		g._tick_room(1.0, 100000 + 1000 * (i + 1))
	var asks := g.said.filter(func(m: Array) -> bool: return String(m[0]).begins_with(Cloud.ROOT + "/c/"))
	_check(asks.is_empty() and g.join_state == "in", "seated in the room's group: no asks in 30 s, the room kept (%d)" % asks.size())
	g._grp.joining = true
	g._join.t = 200000
	for i in 30:
		g._tick_room(1.0, 200000 + 1000 * (i + 1))
	asks = g.said.filter(func(m: Array) -> bool: return String(m[0]).begins_with(Cloud.ROOT + "/c/"))
	_check(asks.size() >= 2 and g.join_state == "none", "a join not seated yet asks, and gives up when nobody answers (%d asks)" % asks.size())
	g.free()


func _topics(key: CryptoKey, other_key: CryptoKey) -> void:
	var c := Spy.new()
	c._use_key(key)
	c._connected = true
	var me := c.my_id
	var o := other_key.save_to_string(true).sha256_text().left(32)
	var r := Cloud.ROOT
	var waiting := Cloud.waiting_filters(me)
	var brings := func(tp: String) -> bool: return waiting.any(func(f: String) -> bool: return Mock.matches(f, tp))
	_check(waiting.size() == 3 and brings.call(r + "/fr/" + me + "/" + o) and brings.call(r + "/fa/" + me + "/" + o)
		and brings.call(r + "/fm/" + me + "/" + o), "the waiting filters bring this phone's friend requests, answers and chat lines")
	_check(not brings.call(r + "/p/" + me) and not brings.call(r + "/u/" + me) and not brings.call(r + "/fr/" + o + "/" + me)
		and not brings.call(r + "/lobby") and not brings.call(r + "/fm/" + o + "/" + me), "... and nothing meant for others")
	# Every topic and filter the game uses (the functions that make them), as the relay's rules see
	# this phone's account: okTopic, maySubscribe for a filter, mayPublish for a live message.
	c.seek_team = 0
	var live := [r + "/lobby", r + "/u/" + o, r + "/rm/" + me, Cloud.SEEK_TOPIC, c._seek_topic(), r + "/mm/t2", r + "/mm/g4", r + "/c/123456",
		Cloud.code_topic("4812345678"), r + "/r/" + "ab".repeat(16), r + "/g/" + "cd".repeat(16), r + "/g/" + "cd".repeat(16) + "/v"]
	for tp: String in live:
		_check(Mock.ok_topic(tp) and Mock.may_publish(me, tp, false, false), "the relay passes on this phone's live message on %s" % tp)
	for tp: String in [r + "/p/" + me, r + "/fr/" + o + "/" + me, r + "/fa/" + o + "/" + me, r + "/fm/" + o + "/" + me]:
		_check(Mock.ok_topic(tp), "the relay takes the topic %s" % tp)
	var filters := [r + "/u/" + me, r + "/lobby", r + "/p/+", r + "/rm/+", r + "/rm/" + me, Cloud.SEEK_TOPIC, r + "/mm/t2", r + "/mm/g4",
		r + "/c/123456", Cloud.code_topic("4812345678"), r + "/r/" + "ab".repeat(16), r + "/g/" + "cd".repeat(16), r + "/g/" + "cd".repeat(16) + "/v"]
	filters.append_array(waiting)
	for fl: String in filters:
		_check(Mock.ok_topic(fl, true) and Mock.may_subscribe(me, fl), "the relay grants this phone the filter %s" % fl)
	for fl: String in [r + "/p/+", r + "/rm/+", waiting[0]]:
		_check(not Mock.ok_topic(fl), "... %s only as a filter" % fl)
	# (what the relay refuses: a filter over every class, another phone's private messages, a card
	# or a message in someone else's name)
	_check(not Mock.may_subscribe(me, r + "/+/" + me + "/+") and not Mock.may_subscribe(me, r + "/fr/" + o + "/+")
		and not Mock.may_subscribe(me, r + "/u/" + o) and not Mock.may_subscribe(me, r + "/fm/+/" + me),
		"the relay refuses a filter over every class and another phone's private ones")
	_check(not Mock.may_publish(me, r + "/rm/" + o, false, true) and not Mock.may_publish(me, r + "/p/" + o, false, false)
		and not Mock.may_publish(me, r + "/fr/" + me + "/" + o, true, false) and not Mock.may_publish(me, r + "/lobby", true, false),
		"... and a card or a request in someone else's name, a retained message on a shared topic")
	# Every retained message the game writes, as the relay's mayRetain sees its owner.
	c.raw.clear()
	c._publish_card()
	c._publish_waiting("frq", o)
	c._publish_waiting("fra", o)
	Game.profile.friends[o] = {"name": "OTTO"}
	NetChat.cache_key(o, other_key.save_to_string(true))
	Game.settings.friend_chat = true
	var chat := c.send_friend_chat(o, "HELLO")
	c.publish_room_card({"host": "H", "name": "R", "size": 1, "filled": 1, "total": 2, "rules": "X", "pw": false, "code": "123456"})
	var kept := c.raw.filter(func(m: Array) -> bool: return bool(m[2]))
	var kinds := {}
	for m: Array in kept:
		kinds[String(m[0]).get_slice("/", 2)] = true
		_check(Mock.may_retain(me, String(m[0]), (m[1] as PackedByteArray).is_empty()), "the relay keeps %s from this phone" % m[0])
	_check(chat == "" and kinds.has("p") and kinds.has("fr") and kinds.has("fa") and kinds.has("fm") and kinds.has("rm"),
		"the card, a request, an answer, a chat line and a room card are all retained writes (%s)" % str(kinds.keys()))
	# DELETE MY DATA's deletes: every one is this phone's to make.
	Game.profile.friend_out[o] = {"name": "OTTO", "t": 1}
	Game.profile.friend_in["ef".repeat(16)] = {"name": "IVY", "t": 1}
	c.raw.clear()
	c._want_lobby = true
	c.forget_me()
	var deletes := c.raw.filter(func(m: Array) -> bool: return bool(m[2]))
	_check(deletes.size() >= 8 and deletes.all(func(m: Array) -> bool: return (m[1] as PackedByteArray).is_empty() and Mock.may_retain(me, String(m[0]), true)),
		"DELETE MY DATA's deletes are all this phone's to make (%d)" % deletes.size())
	var bye_at := -1
	var first_delete := -1
	for k in c.raw.size():
		if bye_at < 0 and String(c.raw[k][0]) == r + "/lobby" and not bool(c.raw[k][2]):
			bye_at = k
		if first_delete < 0 and bool(c.raw[k][2]):
			first_delete = k
	_check(bye_at >= 0 and bye_at < first_delete, "... after a bye to the lobby (%d, %d)" % [bye_at, first_delete])
	c.free()


## A topic the relay's okTopic refuses (a "+" or "#" inside a topic, a filter's wildcard that is not
## a whole level) makes the relay close the link. Ids and room IDs out of other phones' messages go
## into topics (u/<from>, c/<code>): a sender that is not an id ("#", "+", a sign, a capital, a "/")
## is nobody's and is never answered, a room card whose ID is not 6 digits is not listed, a typed
## one is not asked for; and Cloud's own guard (ok_topic, the relay's rule) never sends such a topic.
func _junk_senders(key: CryptoKey, other_key: CryptoKey) -> void:
	var r := Cloud.ROOT
	var opk := other_key.save_to_string(true)
	var o := opk.sha256_text().left(32)
	# The ids and room IDs
	_check(Game.is_player_id(o) and Game.is_player_id("0123456789abcdef".repeat(2)), "a player id is 32 of 0-9 a-f")
	var bad_ids: Array = ["+" + "a".repeat(31), "-" + "a".repeat(31), "AB".repeat(16), "a".repeat(31) + "#", "a".repeat(31) + "/",
		"a".repeat(31) + " ", "a".repeat(33), "a".repeat(31), "0x" + "a".repeat(30), "", 12345678901234567890123456789012.0, null]
	_check(bad_ids.all(func(v: Variant) -> bool: return not Game.is_player_id(v)), "... and nothing else (a sign, capitals, '#', '/', a space, another length, a number)")
	_check(Cloud.is_room_code("123456") and Cloud.is_room_code("000000"), "a room ID is 6 digits")
	_check(["+12345", "-12345", " 12345", "12345", "1234567", "12345a", "1e5000", "12 456", "\u0661\u0662\u0663\u0664\u0665\u0666"].all(
		func(v: String) -> bool: return not Cloud.is_room_code(v)), "... and nothing else (a sign, a space, a letter, other digits)")
	# The topic rule: the relay's okTopic, as tests/mqtt_mock.gd has it, on topics and filters alike.
	var cases := [r + "/lobby", r + "/u/" + o, r + "/u/#", r + "/u/+", r + "/c/+12345", r + "/c/" + "12#456", r + "/p/+", r + "/fr/" + o + "/+",
		r + "/+/" + o, r + "/#", r + "/a/#/b", r + "/a/b#", r + "/a+/b", r + "/a/++", "lonewolfarena/v2/lobby", "lonewolfarena/v1", r + "/",
		r + "//x", r + "/" + "x".repeat(200), r + "/" + "x".repeat(183), "x/" + r, r + "/u/a b"]
	for tp: String in cases:
		_check(Cloud.ok_topic(tp) == Mock.ok_topic(tp) and Cloud.ok_topic(tp, true) == Mock.ok_topic(tp, true),
			"Cloud.ok_topic is the relay's rule for %s (%s / %s as a filter)" % [tp.left(60), Mock.ok_topic(tp), Mock.ok_topic(tp, true)])
	# Cloud's own guard: such a topic never leaves (the relay would close the link).
	var g := PacketSpy.new()
	g._use_key(key)
	g._connected = true
	g._publish(r + "/u/#", PackedByteArray([123]))
	g._publish(r + "/c/+12345", PackedByteArray([123]))
	g._publish(r + "/p/+", PackedByteArray(), true)
	g._subscribe(r + "/c/+12345")
	g._subscribe(r + "/u/a+")
	g._unsubscribe(r + "/u/a#")
	_check(g.packets.is_empty() and g._subs.is_empty(), "Cloud sends no topic the relay refuses (%d packets)" % g.packets.size())
	g._publish(r + "/u/" + o, PackedByteArray([123]))
	g._subscribe(r + "/p/+")
	_check(g.packets.size() == 2, "... and every one it takes (%d packets)" % g.packets.size())
	g.free()
	# Every inbox kind and every room / group ask, from senders that are not ids.
	var c := Spy.new()
	c._use_key(key)
	c._connected = true
	c.open_room("4321", {}, "", 1)
	var kinds := ["inv", "tinv", "ginv", "gmatch", "gacc", "gin", "gno", "gwait", "can", "dec", "acc", "frq", "fra", "rin", "rno", "rwait", "rend"]
	var junk: Array = ["#", "+", "a".repeat(31) + "+", "a".repeat(31) + "#", "#" + "a".repeat(31), "+" + "a".repeat(31), "-" + "a".repeat(31),
		"AB".repeat(16), "a/b", "ab".repeat(15) + "/#", "ab".repeat(16) + "/#", "", "abc", 12345, null, ["x"]]
	var fed := 0
	for from: Variant in junk:
		for k: String in kinds:
			c._buckets.clear()
			c._inbox_budget = 8.0
			c._on_inbox({"t": k, "from": from, "sec": Marshalls.raw_to_base64(PackedByteArray([1, 2, 3])), "pk": opk, "name": "X",
				"mac": "00".repeat(32), "code": c.room_code, "gid": "ab".repeat(16), "roster": [], "sig": "x"})
			fed += 1
		for ask: Dictionary in [{"t": "ask", "from": from, "pk": opk, "mac": "00", "an": "ab"}, {"t": "gask", "from": from, "pk": opk, "mac": "00"}]:
			c._buckets.clear()
			c._inbox_budget = 8.0
			if String(ask.t) == "ask":
				c._on_room_ask(ask)
				c._on_room_ask_away(ask)
			else:
				c._on_code_ask(ask)
	var to_junk := c.raw.filter(func(m: Array) -> bool:
		var tp := String(m[0])
		return not Mock.ok_topic(tp) or (tp.begins_with(r + "/u/") and not Cloud.is_id_text(tp.trim_prefix(r + "/u/"))))
	_check(fed == junk.size() * kinds.size() and to_junk.is_empty(),
		"a sender that is not an id is never answered, on no topic the relay would refuse (%s)" % str(to_junk.map(func(m: Array) -> String: return String(m[0]).c_escape())))
	# (a real id whose challenge does not prove itself is still answered: a "dec" to it)
	c.raw.clear()
	c._buckets.clear()
	c._inbox_budget = 8.0
	c._on_inbox({"t": "inv", "from": o, "sec": Marshalls.raw_to_base64(PackedByteArray([1, 2, 3])), "pk": opk, "name": "X"})
	_check(c.said.any(func(m: Array) -> bool: return String(m[0]) == r + "/u/" + o and String((m[1] as Dictionary).get("t", "")) == "dec"),
		"... while a real id's unproven challenge is declined as before")
	# A room card whose ID is not 6 digits (its host's own signature over it) is not listed; a typed
	# one is not asked for (no "ask" on c/<it>: the join ends as NO ROOM FOUND).
	var now := int(Time.get_unix_time_from_system())
	var fields := {"host": "H", "name": "R", "size": 1, "filled": 1, "total": 2, "rules": "X", "pw": false}
	var listed := func(code: String) -> bool:
		fields.code = code
		return not NetRooms.check(NetRooms.card_json(fields, o, opk, now, other_key).to_utf8_buffer(), o, now, c.my_id).is_empty()
	_check(listed.call("123456") and not listed.call("+12345") and not listed.call("-12345") and not listed.call(" 12345"),
		"a public room's card is listed only with a 6-digit ID")
	c.close_room()
	c.raw.clear()
	c.join_room("+12345", "")
	var refused := c.join_state == "none" and c._join.is_empty()
	c._tick_room(3.0)
	_check(refused and c.raw.is_empty(), "a typed room ID that is not 6 digits is not asked for (%s, %d sent)" % [c.join_state, c.raw.size()])
	c.join_room("123456", "")
	c._tick_room(3.0)
	_check(c.join_state == "asking" and c.raw.any(func(m: Array) -> bool: return String(m[0]) == r + "/c/123456"), "... a 6-digit one is")
	c.leave_join()
	c.free()


## The relay's host bills every WebSocket message it gets, and in a match through the relay a voice
## frame went out in a message of its own (a state leaves in the physics step, a frame later in the
## frame): the frame now waits for this phone's next state and leaves with it (Cloud._hold_voice).
func _voice_rides() -> void:
	var c := RoomSpy.new()
	c.in_session = true
	c._room = "r"
	var samples := PackedFloat32Array()
	samples.resize(NetVoice.FRAME_SAMPLES)
	for i in samples.size():
		samples[i] = 0.3 * sin(float(i) * 0.35)
	var frame := NetVoice.encode(samples)
	var st := PackedFloat32Array()
	st.resize(RemoteFighter.STATE_SIZE)
	c.send_voice(frame)
	_check(c.kinds == ["vo"] and c._voice_held.is_empty(), "before the first state a voice frame goes through the relay at once (%s)" % str(c.kinds))
	c.kinds.clear()
	c.send_state(st)
	c.send_voice(frame)
	_check(c.kinds == ["st"] and not c._voice_held.is_empty() and c.relay_voice_out == 2,
		"while the states flow a frame waits for the next one (%s)" % str(c.kinds))
	OS.delay_msec(2)
	st[0] = 1.0
	c.send_state(st)
	_check(c.kinds == ["st", "st", "vo"] and c._voice_held.is_empty(),
		"... and leaves right after it, in the same WebSocket message (%s)" % str(c.kinds))
	c.kinds.clear()
	c.send_voice(frame)
	var at := c._voice_held_ms
	c._tick_held_voice(at + Cloud.VOICE_HOLD_MS - 1)
	_check(c.kinds.is_empty(), "a frame that meets no state still waits under VOICE_HOLD_MS")
	c._tick_held_voice(at + Cloud.VOICE_HOLD_MS)
	_check(c.kinds == ["vo"] and c._voice_held.is_empty(), "... and goes alone at VOICE_HOLD_MS (%s)" % str(c.kinds))
	c.kinds.clear()
	c._state_ms = Time.get_ticks_msec()
	c.send_voice(frame)
	c.send_voice(frame)
	_check(c.kinds == ["vo"] and not c._voice_held.is_empty(), "a new frame sends the one that waits first, in order (%s)" % str(c.kinds))
	c._leave_room()
	_check(c._voice_held.is_empty(), "leaving the room drops a frame that waits")
	c._room = "r"
	c.kinds.clear()
	c._state_ms = Time.get_ticks_msec()
	c._same_n = 2
	c.send_voice(frame)
	_check(c.kinds == ["vo"] and c._voice_held.is_empty(), "standing still (a state only every STATE_IDLE_MS) a frame goes at once (%s)" % str(c.kinds))
	c.in_session = false
	c._room = ""
	c.free()


## A match's traffic through the relay (SQUAD-like: a state every 3 frames, a voice frame, the
## host's bots every 6, a shot every 30; about 58 packets a second with the PINGREQs) over a link
## `up` ms each way that holds everything from 2 s on for `stall_ms` (both ways: what was sent
## meanwhile reaches the relay at once when it ends). Returns the relay's packets per calendar
## second, what was dropped, the PINGREQs sent and the states the relay got after the stall.
func _stall_run(stall_ms: int, up: int) -> Dictionary:
	var c := WireSpy.new()
	var cr := Crypto.new()
	c.my_id = "a1".repeat(16)
	c.in_session = true
	c._connected = true
	c._room = "r"
	c._aes = cr.generate_random_bytes(32)
	c._mac = cr.generate_random_bytes(32)
	var samples := PackedFloat32Array()
	samples.resize(NetVoice.FRAME_SAMPLES)
	for i in samples.size():
		samples[i] = 0.3 * sin(float(i) * 0.35)
	var frame := NetVoice.encode(samples)
	var st := PackedFloat32Array()
	st.resize(RemoteFighter.STATE_SIZE)
	var s0 := 2000
	var s1 := s0 + stall_ms
	var per_s := {}
	var answers: Array = []
	var shown := 0
	var probes := 0
	var states_after := 0
	for f in 600:
		var now := f * 16
		c.spy_clock = now
		while not answers.is_empty() and int(answers[0]) <= now:
			answers.pop_front()
			c._on_pingresp(now)
		if f % 3 == 0:
			st[0] = float(f)
			var before := c.relay_states_out
			c.send_state(st, now)
			if now >= s1 + 2 * up and c.relay_states_out > before:
				states_after += 1
		elif f % 3 == 1:
			c.send_voice(frame, false, now)
		if f % 6 == 2:
			c.send_event("tk", [f], now)
		if f % 30 == 5:
			c.send_event("shot", [f], now)
		c._tick_held_voice(now)
		c._flush(false, now)
		while shown < c.spy_wire.size():
			var w: Array = c.spy_wire[shown]
			shown += 1
			var at := int(w[0]) + up
			if at >= s0 and at < s1:
				at = s1                  # (held: it reaches the relay when the stall ends)
			per_s[at / 1000] = int(per_s.get(at / 1000, 0)) + int(w[1])
			if bool(w[2]):
				probes += 1
				var back := at + up
				if back >= s0 and back < s1:
					back = s1
				answers.append(back)
	var out := {"per_s": per_s, "worst": per_s.values().max(), "drops": c.relay_stall_drops, "probes": probes,
		"after": states_after, "landed": int(per_s.get(s1 / 1000, 0))}
	c.free()
	return out


func _stall() -> void:
	var ok := _stall_run(0, 40)
	_check(ok.drops == 0 and ok.worst <= 70 and ok.probes <= 10 * (1000 / Cloud.PROBE_MS) + 10,
		"a healthy link: nothing dropped, %d packets in the busiest second, %d PINGREQs in 9.6 s (%s)" % [ok.worst, ok.probes, str(ok.per_s)])
	var slow := _stall_run(0, 400)
	_check(slow.drops == 0, "a slow link (an 800 ms round trip) is not taken for a stalled one (%d dropped)" % slow.drops)
	for ms in [3000, 6000]:
		var r := _stall_run(ms, 40)
		_check(r.drops > 0 and r.worst <= int(Cloud.SEND_BURST + Cloud.SEND_RATE) and r.worst < Mock.RATE_PER_S and r.after > 20,
			"a link stalled %d s: %d packets in the relay's busiest second (%d where the backlog landed; the relay cuts over %d), %d states, bots and frames dropped meanwhile, %d states after it (%s)"
			% [ms / 1000, r.worst, r.landed, Mock.RATE_PER_S, r.drops, r.after, str(r.per_s)])
