extends SceneTree
## A small MQTT 3.1.1 relay over WebSocket standing in for the game's own relay (server/relay/src:
## wss://wa-relay.wolfarena.workers.dev/mqtt) in the online checks (tests/cloud_check.gd,
## tests/room_check.gd and the rest that tools/qa/run_checks.sh starts with it), WITH ITS RULES:
##  - LOGIN: the first packet is a CONNECT whose user name is an account id (32 lowercase hex) and
##    whose password is "<unix ms>.<base64 of a 256-byte signature>", the time within CLOCK_SLACK of
##    this machine's clock; anything else gets CONNACK 5 and the connection closes, as at the relay.
##    (Whether the signature is the account's is the real relay's own check: tests/run_tests.gd
##    signs and verifies the password, tools/qa/relay_e2e.sh logs in to the relay's code itself.)
##    LW_MOCK_REFUSE=N refuses the first N logins that would pass (the game's CONNACK 5 paths);
##    LW_MOCK_LOGIN=open takes any CONNECT and holds nobody to the topic rules (to measure builds
##    before 1.14, which log in to nobody). An account keeps its MAX_CONNS_PER_ID newest links (a
##    newer one closes the oldest).
##  - TOPICS (the relay's mqtt.js): every topic and filter passes ok_topic (under ROOT, a wildcard
##    only as a whole level of a filter); a filter may_subscribe (one class at a time; of the private
##    classes u, fr, fa, fm only the account's own: else SUBACK 0x80, nothing comes through it); a
##    publish may_publish (the cards p/<id>, rm/<id> only by <id>; a request, answer or chat line
##    fr|fa|fm/<to>/<from> only by <from>, and <to> may delete it; nothing else retained): a refused
##    one is neither kept nor sent on. A retained message is kept up to MAX_RETAINED_PAYLOAD bytes,
##    MAX_RETAINED_PER_ID per writer and MAX_RETAINED in all. A bad topic, a QoS above 0, a payload
##    over MAX_PAYLOAD, more than MAX_SUBS subscriptions or a packet the relay does not take close the
##    connection.
##  - A LONG FILTER ENDS ITS MESSAGE: the relay's first version looked a new subscription's retained
##    messages up with a LIKE pattern, which SQLite takes up to LIKE_MAX bytes only: a filter whose
##    part before the first wildcard is longer (an inbox u/, the waiting fr / fa / fm, a match room
##    r/, a group g/, a phone's own rm/<id>) faulted there once it kept any message, after the
##    SUBACK, and whatever came after that SUBSCRIBE in the same WebSocket message was lost. Packets
##    after one are still a broken rule here (the game must not depend on which version runs).
##  - QoS 0: SUBSCRIBE / UNSUBSCRIBE (several filters a packet, "+" and "#"), PUBLISH to every
##    matching subscriber (the sender too), RETAINED messages kept per topic and handed to later
##    subscribers with the RETAIN flag (an empty one deletes it; a live delivery goes without the
##    flag), PINGREQ, DISCONNECT.
## (The relay's retention, its alarm deleting what is older than a week or a chat line older than
## the server's chat_keep_h, is not played here: no check runs that long.)
## Each broken rule prints "RELAY RULE BROKEN: ..." (run_checks.sh keeps this output and fails the
## run on such a line). More than RATE_PER_S packets in one second from a connection prints "RELAY
## RATE ..." (the relay drops that connection; this one only says so: on a busy machine its own
## frames stall, and it then reads seconds of packets at once).
## LW_MOCK_LOG=<file>: one line per WebSocket message received, "<unix ms> <conn> <user> <packets>
## <bytes> <what>" (what: CON, SUB/n, UNS/n, PING, DIS, P:<topic class>, R:<topic class> for a
## retained one), for tools/qa/relay_cost.py: the relay's host bills incoming WebSocket messages.
##   godot --headless -s res://tests/mqtt_mock.gd -- 47810 [latency_ms]
## latency_ms (tests/sync_check.gd): each PUBLISH reaches its subscribers this much later (in order),
## so phone to phone takes that long and a round trip twice that. Quits after LW_MOCK_S seconds
## (default 180).

const ROOT := "lonewolfarena/v1"
const CLOCK_SLACK_MS := 12 * 3600 * 1000      # the relay's numbers (server/relay/src)
const MAX_PAYLOAD := 16 * 1024
const MAX_RETAINED := 5000
const MAX_RETAINED_PAYLOAD := 8 * 1024
const MAX_RETAINED_PER_ID := 128
const MAX_SUBS := 40
const MAX_CONNS_PER_ID := 3
const TOPIC_MAX := 200
const LIKE_MAX := 50                           # SQLite's LIKE pattern limit (the relay's first version: bytes)
const RATE_PER_S := 120
const HEX := "0123456789abcdef"
const PRIVATE := ["u", "fr", "fa", "fm"]       # classes whose topics belong to one account (may_subscribe)
const CARDS := ["p", "rm"]                     # classes whose topics carry their writer's id (may_publish)
const LETTERS := ["fr", "fa", "fm"]

## One entry per connection (its index is its number, never reused): {"ws", "rx", "user", "subs",
## "sec", "n", "peak", "subs_max", "pay_max", "in" (logged in)}, {} once it is gone.
var _clients: Array = []
var _server := TCPServer.new()
var _retained := {}           # topic -> the whole PUBLISH packet kept for later subscribers (RETAIN set)
var _t := 0.0
var _life := 180.0
var _latency_ms := 0
var _late: Array = []          # [due tick ms, client index, packet] while latency_ms holds them
var _open_login := false
var _refuse := 0
var _log: FileAccess = null
var _closing: Array = []       # closed connections still polled until their last packets (CONNACK 5) are out


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var port := int(args[0]) if args.size() > 0 else 47810
	_latency_ms = int(args[1]) if args.size() > 1 else 0
	_open_login = OS.get_environment("LW_MOCK_LOGIN") == "open"
	if OS.get_environment("LW_MOCK_REFUSE").is_valid_int():
		_refuse = maxi(int(OS.get_environment("LW_MOCK_REFUSE")), 0)
	if OS.get_environment("LW_MOCK_S").is_valid_int():
		_life = float(OS.get_environment("LW_MOCK_S"))
	if OS.get_environment("LW_MOCK_LOG") != "":
		_log = FileAccess.open(OS.get_environment("LW_MOCK_LOG"), FileAccess.WRITE)
	if _server.listen(port, "127.0.0.1") != OK:
		print("MOCK cannot listen")
		quit(1)
	print("MOCK listening on ", port)


func _process(delta: float) -> bool:
	_t += delta
	var now := Time.get_ticks_msec()
	while not _late.is_empty() and int(_late[0][0]) <= now:
		var l: Array = _late.pop_front()
		_send(int(l[1]), l[2])
	for ws: WebSocketPeer in _closing.duplicate():
		ws.poll()
		if ws.get_ready_state() == WebSocketPeer.STATE_CLOSED:
			_closing.erase(ws)
	while _server.is_connection_available():
		var ws := WebSocketPeer.new()
		ws.supported_protocols = PackedStringArray(["mqtt"])
		ws.inbound_buffer_size = MAX_PAYLOAD + 4096
		ws.accept_stream(_server.take_connection())
		_clients.append({"ws": ws, "rx": PackedByteArray(), "user": "", "subs": [], "sec": 0, "n": 0, "peak": 0, "subs_max": 0, "pay_max": 0, "in": false})
	for i in _clients.size():
		var c: Dictionary = _clients[i]
		if c.is_empty():
			continue
		var ws: WebSocketPeer = c.ws
		ws.poll()
		if ws.get_ready_state() == WebSocketPeer.STATE_CLOSED:
			_drop(i)
			continue
		while ws.get_ready_state() == WebSocketPeer.STATE_OPEN and ws.get_available_packet_count() > 0:
			var msg := ws.get_packet()
			var rx: PackedByteArray = c.rx      # (packed arrays are values: written back)
			rx.append_array(msg)
			c.rx = rx
			if not _parse(i, msg.size()):
				break
	if _log != null:
		_log.flush()
	if _t > _life:
		_summary()
		return true
	return false


func _send(i: int, p: PackedByteArray) -> void:
	if (_clients[i] as Dictionary).is_empty():
		return
	var ws: WebSocketPeer = _clients[i].ws
	if ws.get_ready_state() == WebSocketPeer.STATE_OPEN:
		ws.send(p)


## The packets that came whole from connection i, whose buffer just got a WebSocket message of
## `bytes` bytes; false once the connection is closed.
func _parse(i: int, bytes: int) -> bool:
	var c: Dictionary = _clients[i]
	var rx: PackedByteArray = c.rx
	var kinds := PackedStringArray()
	var packets := 0
	while rx.size() >= 2:
		var mult := 1
		var length := 0
		var k := 1
		var done := false
		while k < rx.size() and k <= 4:
			var b := rx[k]
			length += (b & 0x7F) * mult
			mult *= 128
			k += 1
			if b & 0x80 == 0:
				done = true
				break
		if not done and k > 4:
			return _broken(i, "a malformed packet length")
		if done and length > MAX_PAYLOAD + 512:
			return _broken(i, "a packet of %d bytes (over MAX_PAYLOAD)" % length)
		if not done or rx.size() < k + length:
			break
		var header := rx[0]
		var body := rx.slice(k, k + length)
		var whole := rx.slice(0, k + length)
		rx = rx.slice(k + length)
		c.rx = rx
		packets += 1
		var sec := int(Time.get_unix_time_from_system())
		if sec != int(c.sec):
			c.sec = sec
			c.n = 0
		c.n = int(c.n) + 1
		c.peak = maxi(int(c.peak), int(c.n))
		if int(c.n) == RATE_PER_S + 1:
			print("RELAY RATE: connection %d (%s) sent more than %d packets in one second" % [i, _who(i), RATE_PER_S])
		if not bool(c.in):
			if header & 0xF0 != 0x10:
				return _broken(i, "a packet before CONNECT")
			kinds.append("CON")
			var why := _login(c, body)
			if why != "":
				print("RELAY REFUSED connection %d: %s" % [i, why])
				_send(i, PackedByteArray([0x20, 2, 0, 5]))
				_note(i, packets, bytes, kinds)
				_drop(i)
				return false
			c.in = true
			_send(i, PackedByteArray([0x20, 2, 0, 0]))
			_only_newest(i)
			continue
		match header & 0xF0:
			0x30:
				if header & 0x06 != 0:
					return _broken(i, "a PUBLISH with QoS above 0")
				var tl := ((body[0] << 8) | body[1]) if body.size() >= 2 else -1
				if tl < 0 or body.size() < 2 + tl:
					return _broken(i, "a malformed PUBLISH")
				var topic := body.slice(2, 2 + tl).get_string_from_utf8()
				if not ok_topic(topic):
					return _broken(i, "PUBLISH to a topic the relay refuses: %s" % topic)
				var pay_n := body.size() - 2 - tl
				if pay_n > MAX_PAYLOAD:
					return _broken(i, "a payload over MAX_PAYLOAD on %s" % topic)
				c.pay_max = maxi(int(c.pay_max), pay_n)
				var empty := pay_n == 0
				var retain := header & 0x01 != 0
				kinds.append(("R:" if retain else "P:") + topic_class(topic))
				if not _open_login and not may_publish(String(c.user), topic, retain, empty):
					print("RELAY RULE BROKEN: connection %d (%s) may not publish%s on %s (not kept, not sent)" % [i, _who(i),
						" a retained message" if retain else "", topic])
					continue
				if retain:
					var not_kept := _keep(topic, whole, empty, pay_n)
					if not_kept != "":
						print("RELAY RULE BROKEN: connection %d (%s): %s (not kept; sent on to who listens now)" % [i, _who(i), not_kept])
				# (a live delivery never carries the RETAIN flag: MQTT 3.1.1, 3.3.1.3; the kept copy does)
				var live := whole.duplicate()
				live[0] = live[0] & 0xFE
				for j in _clients.size():
					var o: Dictionary = _clients[j]
					if o.is_empty() or not bool(o.in):
						continue
					for f: String in o.subs:
						if matches(f, topic):
							if _latency_ms > 0:
								_late.append([Time.get_ticks_msec() + _latency_ms, j, live])
							else:
								_send(j, live)
							break
			0x80:
				var filters := _filters(body, true)
				if filters.is_empty():
					return _broken(i, "a malformed SUBSCRIBE")
				kinds.append("SUB/%d" % filters.size())
				var subs: Array = c.subs
				var granted: Array[String] = []
				var ack := PackedByteArray([0x90, 2 + filters.size(), body[0], body[1]])
				for f: String in filters:
					if not ok_topic(f, true):
						return _broken(i, "SUBSCRIBE to a filter the relay refuses: %s" % f)
					if String(c.user) == "" and f.begins_with(ROOT + "/u/"):
						c.user = f.get_slice("/", 3)        # (a build that logs in to nobody: its inbox names it)
					if not _open_login and not may_subscribe(String(c.user), f):
						print("RELAY RULE BROKEN: connection %d (%s) may not subscribe to %s (SUBACK 0x80: nothing comes through it)" % [i, _who(i), f])
						ack.append(0x80)
						continue
					ack.append(0)
					granted.append(f)
					if not subs.has(f):
						subs.append(f)
				c.subs_max = maxi(int(c.subs_max), subs.size())
				if subs.size() > MAX_SUBS:
					return _broken(i, "%d subscriptions held at once (MAX_SUBS %d): %s" % [subs.size(), MAX_SUBS, str(subs)])
				_send(i, ack)
				for f: String in granted:
					for kept: String in _retained:
						if matches(f, kept):
							_send(i, _retained[kept])
				for f: String in filters:
					if rx.size() > 0 and like_length(f) > LIKE_MAX:
						return _broken(i, "packets after a SUBSCRIBE to %s in one WebSocket message: the relay as it runs loses them (its retained lookup faults on a filter this long)" % f)
			0xA0:
				var gone := _filters(body, false)
				if gone.is_empty():
					return _broken(i, "a malformed UNSUBSCRIBE")
				kinds.append("UNS/%d" % gone.size())
				var held: Array = c.subs
				for f: String in gone:
					held.erase(f)
				_send(i, PackedByteArray([0xB0, 2, body[0], body[1]]))
			0xC0:
				kinds.append("PING")
				_send(i, PackedByteArray([0xD0, 0]))
			0xE0:
				kinds.append("DIS")
				_note(i, packets, bytes, kinds)
				_drop(i)
				return false
			_:
				return _broken(i, "a packet the relay does not take (type %d)" % (header >> 4))
	_note(i, packets, bytes, kinds)
	return true


## The relay's login for a CONNECT body: "" when it lets the connection in, else why not.
func _login(c: Dictionary, body: PackedByteArray) -> String:
	if body.size() < 10 or body.slice(0, 6) != PackedByteArray([0, 4, 0x4D, 0x51, 0x54, 0x54]) or body[6] != 4:
		return "not MQTT 3.1.1"
	var flags := body[7]
	var cid := _read_str(body, 10)
	if cid.is_empty():
		return "no client id"
	var o := int(cid[1])
	if flags & 0x04:
		return "a will (the game never sends one)"
	var user := ""
	var password := ""
	if flags & 0x80:
		var u := _read_str(body, o)
		if u.is_empty():
			return "a malformed user name"
		user = String(u[0])
		o = int(u[1])
	if flags & 0x40:
		var p := _read_str(body, o)
		if p.is_empty():
			return "a malformed password"
		password = String(p[0])
	c.user = user
	if _open_login:
		return ""
	var why := login_error(user, password, int(Time.get_unix_time_from_system() * 1000.0))
	if why == "" and _refuse > 0:
		_refuse -= 1
		return "refused on purpose (LW_MOCK_REFUSE)"
	return why


## Why the relay would refuse this user name and password at `now_ms` ("" if it would not, its
## signature check apart), its checks in the relay's order (server/relay/src/index.js, login).
static func login_error(user: String, password: String, now_ms: int) -> String:
	if user.length() != 32 or not _is_hex(user):
		return "the user name is not an account id: '%s'" % user
	var dot := password.find(".")
	if dot < 1:
		return "the password is not <ms>.<signature>"
	var ts_text := password.left(dot)
	if ts_text.length() > 16 or not ts_text.is_valid_int() or ts_text[0] in ["0", "-", "+"]:
		return "the password's time is not a number: %s" % ts_text
	if absi(int(ts_text) - now_ms) > CLOCK_SLACK_MS:
		return "the password's time is %d s off" % ((int(ts_text) - now_ms) / 1000)
	var sig := password.substr(dot + 1)
	if sig.length() != 344 or Marshalls.base64_to_raw(sig).size() != 256:
		return "the signature is not 256 bytes of base64"
	return ""


static func _is_hex(s: String) -> bool:
	for ch in s:
		if not HEX.contains(ch):
			return false
	return true


static func _read_str(b: PackedByteArray, o: int) -> Array:
	if o + 2 > b.size():
		return []
	var n := (b[o] << 8) | b[o + 1]
	if o + 2 + n > b.size():
		return []
	return [b.slice(o + 2, o + 2 + n).get_string_from_utf8(), o + 2 + n]


## The topic filters of a SUBSCRIBE (qos: each followed by its QoS byte) or UNSUBSCRIBE body.
static func _filters(b: PackedByteArray, qos: bool) -> PackedStringArray:
	var out := PackedStringArray()
	var o := 2
	while o < b.size():
		var s := _read_str(b, o)
		if s.is_empty():
			return PackedStringArray()
		out.append(String(s[0]))
		o = int(s[1]) + (1 if qos else 0)
	return out


## Any topic or filter the game uses lives under ROOT and has at most TOPIC_MAX characters, no NUL;
## a topic has no wildcard; in a filter "+" is a whole level and "#" the whole last level (okTopic).
static func ok_topic(t: String, filter := false) -> bool:
	if t.length() > TOPIC_MAX or not t.begins_with(ROOT + "/") or t.to_utf8_buffer().has(0):
		return false
	var levels := t.split("/")
	for k in levels.size():
		var l := levels[k]
		if not filter:
			if l.contains("+") or l.contains("#"):
				return false
		elif (l.contains("+") and l != "+") or (l.contains("#") and (l != "#" or k != levels.size() - 1)):
			return false
	return true


## Whether account `me` may subscribe to a filter (ok_topic already, maySubscribe): one class at a
## time (no wildcard in the class level), and of the private classes only its own: u/<me>,
## fr|fa|fm/<me>/<from or +>. Anything else (the lobby, cards, rooms, groups, searches) is open.
static func may_subscribe(me: String, filter: String) -> bool:
	var s := filter.split("/")
	if s.size() < 3 or s[2] == "+" or s[2] == "#":
		return false
	if not PRIVATE.has(s[2]):
		return true
	if s.size() < 4 or s[3] != me:
		return false
	return s.size() == 4 if s[2] == "u" else s.size() == 5


## Whether account `me` may publish on a topic (ok_topic already), retained or not (mayPublish):
## p/<id>, rm/<id> only <id> itself; fr|fa|fm/<to>/<from> only <from>, to an account id, and <to>
## may delete a retained one (it was read, or answered); any other class: anyone, never retained.
static func may_publish(me: String, topic: String, retain: bool, empty: bool) -> bool:
	var s := topic.split("/")
	if s.size() < 3:
		return false
	if CARDS.has(s[2]):
		return s.size() == 4 and s[3] == me
	if LETTERS.has(s[2]):
		if s.size() != 5:
			return false
		if s[4] == me:
			return is_id(s[3]) or (retain and empty)
		return retain and empty and s[3] == me
	return not retain


## Who may write a retained message (a stored one) on a topic: may_publish's rule for retained.
static func may_retain(me: String, topic: String, empty: bool) -> bool:
	return may_publish(me, topic, true, empty)


static func is_id(s: String) -> bool:
	return s.length() == 32 and _is_hex(s)


## Keeps (or with an empty payload deletes) the retained copy of a topic may_retain allowed: "" when
## done, else why not (the relay then only passes the message on): over MAX_RETAINED_PAYLOAD bytes,
## its writer (the topic's last 32 characters) at MAX_RETAINED_PER_ID, or MAX_RETAINED in all.
func _keep(topic: String, whole: PackedByteArray, empty: bool, pay_n: int) -> String:
	if empty:
		_retained.erase(topic)
		return ""
	if pay_n > MAX_RETAINED_PAYLOAD:
		return "a retained message of %d bytes on %s (MAX_RETAINED_PAYLOAD %d)" % [pay_n, topic, MAX_RETAINED_PAYLOAD]
	if not _retained.has(topic):
		if _retained.size() >= MAX_RETAINED:
			return "MAX_RETAINED (%d) messages kept already: %s" % [MAX_RETAINED, topic]
		var mine := 0
		for t: String in _retained:
			if t.right(32) == topic.right(32):
				mine += 1
		if mine >= MAX_RETAINED_PER_ID:
			return "its writer keeps MAX_RETAINED_PER_ID (%d) messages already: %s" % [MAX_RETAINED_PER_ID, topic]
	_retained[topic] = whole
	return ""


## An account keeps its MAX_CONNS_PER_ID newest links (the relay's onlyNewest: a phone that changed
## networks may leave a dead one behind): connection i just logged in, the oldest others go.
func _only_newest(i: int) -> void:
	var user := String((_clients[i] as Dictionary).get("user", ""))
	if user == "" or _open_login:
		return
	var others: Array[int] = []
	for j in range(_clients.size() - 1, -1, -1):          # (newest first: connections are numbered in order)
		var o: Dictionary = _clients[j]
		if j != i and not o.is_empty() and bool(o.in) and String(o.user) == user:
			others.append(j)
	for k in range(MAX_CONNS_PER_ID - 1, others.size()):
		print("MOCK closes connection %d (%s): its account has %d newer links" % [others[k], _who(others[k]), MAX_CONNS_PER_ID])
		_drop(others[k])


## The length in bytes of the LIKE pattern the relay looks a filter's retained messages up with
## (relay/src/index.js sendRetained): the filter's part before the first wildcard, with a backslash
## before each backslash, "%" and "_" in it, and a "%" at the end.
static func like_length(filter: String) -> int:
	var cut := filter.length()
	for w: String in ["+", "#"]:
		if filter.find(w) >= 0:
			cut = mini(cut, filter.find(w))
	var fixed := filter.left(cut)
	return fixed.to_utf8_buffer().size() + fixed.count("\\") + fixed.count("%") + fixed.count("_") + 1


## A topic's class for the log: its third level ("lobby", "u", "r", "g", "p", ...), "g/v" for a
## group's voice.
static func topic_class(t: String) -> String:
	var s := t.split("/")
	if s.size() < 3:
		return "?"
	if s[2] == "g" and s.size() >= 5:
		return "g/" + s[4]
	return s[2]


## MQTT topic filter match: + is one level, # (last) is the rest.
static func matches(filter: String, topic: String) -> bool:
	var f := filter.split("/")
	var t := topic.split("/")
	for k in f.size():
		if f[k] == "#":
			return true
		if k >= t.size() or (f[k] != "+" and f[k] != t[k]):
			return false
	return f.size() == t.size()


func _who(i: int) -> String:
	var c: Dictionary = _clients[i]
	return String(c.get("user", "")).left(8) if not c.is_empty() else "gone"


func _broken(i: int, what: String) -> bool:
	print("RELAY RULE BROKEN: connection %d (%s): %s" % [i, _who(i), what])
	_drop(i)
	return false


func _note(i: int, packets: int, bytes: int, kinds: PackedStringArray) -> void:
	if _log != null and packets > 0:
		_log.store_line("%d %d %s %d %d %s" % [int(Time.get_unix_time_from_system() * 1000.0), i,
			_who(i) if _who(i) != "" else "-", packets, bytes, ",".join(kinds)])


func _drop(i: int) -> void:
	var c: Dictionary = _clients[i]
	if c.is_empty():
		return
	if int(c.peak) > 0:
		print("MOCK connection %d (%s) closed: at most %d packets in a second, %d subscriptions at once, payloads up to %d bytes"
			% [i, _who(i), int(c.peak), int(c.subs_max), int(c.pay_max)])
	var ws: WebSocketPeer = c.ws
	if ws.get_ready_state() == WebSocketPeer.STATE_OPEN:
		ws.close()
		_closing.append(ws)
	_clients[i] = {}


func _summary() -> void:
	for i in _clients.size():
		if not (_clients[i] as Dictionary).is_empty():
			print("MOCK connection %d (%s): at most %d packets in a second, %d subscriptions at once, payloads up to %d bytes"
				% [i, _who(i), int(_clients[i].peak), int(_clients[i].subs_max), int(_clients[i].pay_max)])
