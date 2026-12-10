extends SceneTree
## THE TRANSPORT GOLDEN of the Unity port (LoneWolfArena/Unity/Goldens/Relay/transport.txt; read by the relay
## lane's UnityWebSocketPeerTests and UnityUdpPeerTests, Tests/Net/Transport): what Godot 4.7.2's own
## WebSocketPeer (the client half cloud.gd uses: scripts/cloud.gd _connect, _process, _wire) and PacketPeerUDP
## (lan.gd's and net_direct.gd's) answer, so UnityWebSocketPeer and UnityUdpPeer (Scripts/Net/Transport) answer
## the same: their defaults, the error codes of each call out of turn, the states a link goes through when this
## side or the other closes it, what is left to read then, and a UDP packet to this machine and back. A server of
## Godot's own (TCPServer + WebSocketPeer.accept_stream, on 127.0.0.1 at a port the system picks) plays the other
## side; nothing leaves the machine but one look-up of a name under .invalid (RFC 6761: no server holds one) through
## the system's resolver (udp.dest.bad_host; UnityUdpPeerTests answer it with a resolver of their own).
##
## Run it with the lane's own user folder, against the Godot files of the lane's worktree (at the pin):
##   XDG_DATA_HOME=<lane folder>/xdg godot --headless --path <worktree>/LoneWolfArena \
##       -s <worktree>/LoneWolfArena/Unity/Goldens/Relay/make_transport.gd -- <out folder> [--check]
## <out folder> is LoneWolfArena/Unity/Goldens/Relay (an argument, so no machine path is written anywhere).
## --check writes nothing: it makes the file again and fails when it differs. Exit code: 0 ok; 1 a scenario did
## not finish, or (--check) a difference; 2 usage. Godot prints an ERROR line for each call out of turn: that is
## the point of those cases.
## WHEN THE PIN MOVES past a new Godot version: run it, review the diff, and make the transports follow.
##
## transport.txt: a header ("#" lines), then one case a line: "<case>\t<value>" (lists joined with ",").

const PIN := "19eeff1"
const OUT := "transport.txt"

var _out := ""
var _check := false
var _lines: Array[String] = []
var _srv := TCPServer.new()
var _port := 0
var _server: WebSocketPeer = null
var _ws: WebSocketPeer = null
var _step := 0
var _t := 0
var _states: Array[String] = []
var _got: Array[String] = []


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.is_empty():
		printerr("usage: -- <out folder> [--check]")
		quit(2)
		return
	_out = args[0]
	_check = args.has("--check")
	_put("meta.pin", PIN)
	_put("meta.godot", Engine.get_version_info().string)
	_offline_cases()
	_udp_cases()
	if _srv.listen(0, "127.0.0.1") != OK:
		printerr("cannot listen")
		quit(1)
		return
	_port = _srv.get_local_port()
	_begin(1)


func _put(name: String, value: Variant) -> void:
	_lines.append(name + "\t" + str(value))


func _bytes(p: PackedByteArray) -> String:
	var parts: Array[String] = []
	for b in p:
		parts.append(str(b))
	return ",".join(parts)


## The calls that need no other side.
func _offline_cases() -> void:
	var w := WebSocketPeer.new()
	_put("ws.default.supported_protocols", ",".join(w.supported_protocols))
	_put("ws.default.heartbeat_interval", w.heartbeat_interval)
	_put("ws.default.inbound_buffer_size", w.inbound_buffer_size)
	_put("ws.default.outbound_buffer_size", w.outbound_buffer_size)
	_put("ws.default.max_queued_packets", w.max_queued_packets)
	_put("ws.default.state", w.get_ready_state())
	_put("ws.default.close_code", w.get_close_code())
	_put("ws.default.close_reason", w.get_close_reason())
	_put("ws.default.selected_protocol", w.get_selected_protocol())
	_put("ws.default.buffered", w.get_current_outbound_buffered_amount())
	_put("ws.default.count", w.get_available_packet_count())
	_put("ws.closed.send", w.send(PackedByteArray([1, 2])))
	_put("ws.closed.get_packet.size", w.get_packet().size())
	w.close()
	_put("ws.closed.close.state", w.get_ready_state())
	_put("ws.closed.close.code", w.get_close_code())
	_put("ws.connect.empty", WebSocketPeer.new().connect_to_url(""))
	_put("ws.connect.http", WebSocketPeer.new().connect_to_url("http://127.0.0.1:1/x"))
	_put("ws.connect.ftp", WebSocketPeer.new().connect_to_url("ftp://127.0.0.1:1/x"))
	_put("ws.connect.port_zero", WebSocketPeer.new().connect_to_url("ws://127.0.0.1:0/x"))
	_put("ws.connect.port_big", WebSocketPeer.new().connect_to_url("ws://127.0.0.1:65536/x"))
	_put("ws.connect.port_word", WebSocketPeer.new().connect_to_url("ws://127.0.0.1:ab/x"))
	_put("ws.connect.no_host", WebSocketPeer.new().connect_to_url("ws:///x"))
	_put("ws.connect.ipv6_open", WebSocketPeer.new().connect_to_url("ws://[::1/x"))
	var w2 := WebSocketPeer.new()
	_put("ws.connect.no_scheme", w2.connect_to_url("127.0.0.1:9"))
	_put("ws.connecting.state", w2.get_ready_state())
	_put("ws.connecting.send", w2.send(PackedByteArray([1])))
	_put("ws.connecting.count", w2.get_available_packet_count())
	_put("ws.connect.again", w2.connect_to_url("ws://127.0.0.1:9"))
	w2.close()
	_put("ws.connecting.close.state", w2.get_ready_state())
	_put("ws.connecting.close.code", w2.get_close_code())


func _udp_cases() -> void:
	var u := PacketPeerUDP.new()
	_put("udp.unbound.is_bound", u.is_bound())
	_put("udp.unbound.local_port", u.get_local_port())
	_put("udp.unbound.put_packet", u.put_packet(PackedByteArray([1])))
	_put("udp.unbound.count", u.get_available_packet_count())
	_put("udp.unbound.get_packet.size", u.get_packet().size())
	_put("udp.unbound.packet_ip", u.get_packet_ip())
	_put("udp.unbound.packet_port", u.get_packet_port())
	_put("udp.unbound.leave", u.leave_multicast_group("224.0.0.1", "lo"))
	_put("udp.bind.bad_address", u.bind(0, "nonsense"))
	_put("udp.bind.short_address", u.bind(0, "127.1"))
	_put("udp.bind.bad_port", u.bind(70000))
	_put("udp.bind.negative_port", u.bind(-1))
	_put("udp.bind", u.bind(0, "127.0.0.1"))
	_put("udp.bound.is_bound", u.is_bound())
	_put("udp.bound.local_port_set", u.get_local_port() > 0)
	_put("udp.bind.again", u.bind(0))
	var taken := PacketPeerUDP.new()
	_put("udp.bind.port_in_use", taken.bind(u.get_local_port(), "127.0.0.1"))
	_put("udp.bind.port_in_use.is_bound", taken.is_bound())
	_put("udp.dest.bad_host", u.set_dest_address("no.such.host.invalid", 1))
	_put("udp.dest.self", u.set_dest_address("127.0.0.1", u.get_local_port()))
	_put("udp.self.put", u.put_packet(PackedByteArray([7, 8, 9])))
	_put("udp.self.put_empty", u.put_packet(PackedByteArray()))
	OS.delay_msec(100)
	_put("udp.self.count", u.get_available_packet_count())
	var p := u.get_packet()
	_put("udp.self.packet", _bytes(p))
	_put("udp.self.packet_ip", u.get_packet_ip())
	_put("udp.self.packet_port_is_local", u.get_packet_port() == u.get_local_port())
	_put("udp.self.empty_packet.size", u.get_packet().size())
	_put("udp.self.count_after", u.get_available_packet_count())
	_put("udp.self.none.size", u.get_packet().size())
	_put("udp.multicast.bad_address", u.join_multicast_group("not.an.ip", "lo"))
	u.close()
	_put("udp.closed.is_bound", u.is_bound())
	_put("udp.closed.count", u.get_available_packet_count())
	_put("udp.closed.local_port", u.get_local_port())
	_put("udp.closed.packet_ip", u.get_packet_ip())
	_put("udp.closed.put_packet", u.put_packet(PackedByteArray([1])))
	_put("udp.closed.reopened.is_bound", u.is_bound())
	u.close()
	var u2 := PacketPeerUDP.new()
	_put("udp.autobind.dest", u2.set_dest_address("127.0.0.1", 9))
	_put("udp.autobind.put", u2.put_packet(PackedByteArray([1])))
	_put("udp.autobind.is_bound", u2.is_bound())
	_put("udp.autobind.local_port_set", u2.get_local_port() > 0)
	u2.close()
	# recv_buf_size 64: a ring of 128 bytes (nearest_shift), one never used; a packet costs 24 more than its bytes,
	# so of three 40-byte packets one fits (39-byte ones: two).
	for size in [40, 39]:
		var small := PacketPeerUDP.new()
		_put("udp.small%d.bind" % size, small.bind(0, "127.0.0.1", 64))
		small.set_dest_address("127.0.0.1", small.get_local_port())
		var p2 := PackedByteArray()
		p2.resize(size)
		for i in 3:
			small.put_packet(p2)
		OS.delay_msec(100)
		_put("udp.small%d.count" % size, small.get_available_packet_count())
		small.close()


## Scenario n's client: a new WebSocketPeer asking for "mqtt" (as cloud.gd's _connect) to the local server.
func _begin(n: int) -> void:
	_step = n
	_t = 0
	_states.clear()
	_got.clear()
	_server = null
	_ws = WebSocketPeer.new()
	_ws.supported_protocols = PackedStringArray(["mqtt"])
	if n == 4:
		_ws.inbound_buffer_size = 1024
	if n == 3:
		_ws.outbound_buffer_size = 16
	_ws.connect_to_url("ws://127.0.0.1:%d/mqtt" % _port)


func _accept() -> void:
	if _server == null and _srv.is_connection_available():
		_server = WebSocketPeer.new()
		_server.supported_protocols = PackedStringArray(["mqtt"])
		_server.inbound_buffer_size = 1 << 16
		_server.accept_stream(_srv.take_connection())


func _note_state() -> void:
	var s := str(_ws.get_ready_state())
	if _states.is_empty() or _states[-1] != s:
		_states.append(s)


func _process(_delta: float) -> bool:
	_t += 1
	if _t > 2000:
		printerr("scenario %d did not finish" % _step)
		quit(1)
		return true
	_accept()
	if _server != null:
		_server.poll()
	_ws.poll()
	match _step:
		1:
			return _remote_close()
		2:
			return _local_close()
		3:
			return _big_send()
		4:
			return _big_message()
	return _finish()


## 1: open, a binary message each way (and a text one to the client), then the server sends one more and closes
## with 4000 "bye now": what the client sees from then on.
var _phase := 0
func _remote_close() -> bool:
	if _phase == 0 and _ws.get_ready_state() == WebSocketPeer.STATE_OPEN:
		_put("ws.open.selected_protocol", _ws.get_selected_protocol())
		_put("ws.open.count", _ws.get_available_packet_count())
		_put("ws.open.send", _ws.send(PackedByteArray([1, 2, 3])))
		_phase = 1
	elif _phase == 1 and _server != null and _server.get_available_packet_count() > 0:
		var m := _server.get_packet()
		_put("ws.open.server_got", _bytes(m))
		_put("ws.open.server_got_text", _server.was_string_packet())
		_server.send(PackedByteArray([4, 5]))
		_server.send_text("hi")
		_phase = 2
	elif _phase == 2 and _ws.get_available_packet_count() >= 2:
		_put("ws.open.got_count", _ws.get_available_packet_count())
		_put("ws.open.got", _bytes(_ws.get_packet()))
		_put("ws.open.got_text", _bytes(_ws.get_packet()))
		_put("ws.open.none.size", _ws.get_packet().size())
		_server.send(PackedByteArray([9]))
		_server.close(4000, "bye now")
		_phase = 3
	elif _phase == 3:
		_note_state()
		if _ws.get_ready_state() == WebSocketPeer.STATE_CLOSED:
			_put("ws.remote_close.states", ",".join(_states))
			_put("ws.remote_close.count", _ws.get_available_packet_count())
			_put("ws.remote_close.get_packet.size", _ws.get_packet().size())
			_put("ws.remote_close.code", _ws.get_close_code())
			_put("ws.remote_close.reason", _ws.get_close_reason())
			_put("ws.remote_close.send", _ws.send(PackedByteArray([1])))
			_put("ws.remote_close.selected_protocol", _ws.get_selected_protocol())
			_ws.close()
			_put("ws.remote_close.close_again.state", _ws.get_ready_state())
			_phase = 0
			_begin(2)
	return false


## 2: this side sends two messages and closes with 1000 at once (cloud.gd's stop_lobby: the DISCONNECT, then
## close()): its state then, what the server got in order, and the state and code once the server answered.
func _local_close() -> bool:
	if _phase == 0 and _ws.get_ready_state() == WebSocketPeer.STATE_OPEN and _server != null:
		_ws.send(PackedByteArray([0xE0, 0]))
		_ws.send(PackedByteArray([7]))
		_ws.close()
		_put("ws.local_close.state", _ws.get_ready_state())
		_put("ws.local_close.count", _ws.get_available_packet_count())
		_put("ws.local_close.send", _ws.send(PackedByteArray([1])))
		_put("ws.local_close.close_again", "called")
		_ws.close()
		_put("ws.local_close.close_again.state", _ws.get_ready_state())
		_phase = 1
	elif _phase == 1:
		_note_state()
		while _server.get_available_packet_count() > 0:
			_got.append(_bytes(_server.get_packet()))
		if _ws.get_ready_state() == WebSocketPeer.STATE_CLOSED and _server.get_ready_state() == WebSocketPeer.STATE_CLOSED:
			_put("ws.local_close.states", ",".join(_states))
			_put("ws.local_close.server_got", "|".join(_got))
			_put("ws.local_close.server_code", _server.get_close_code())
			_put("ws.local_close.code", _ws.get_close_code())
			_put("ws.local_close.reason", _ws.get_close_reason())
			_phase = 0
			_begin(3)
	return false


## 3: outbound_buffer_size 16: a message of 16 bytes, then one of 17.
func _big_send() -> bool:
	if _ws.get_ready_state() == WebSocketPeer.STATE_OPEN and _server != null:
		_put("ws.big_send.fits", _ws.send(PackedByteArray(range(16))))
		_ws.poll()
		_put("ws.big_send.over", _ws.send(PackedByteArray(range(17))))
		_ws.close(-1)
		_put("ws.close_now.state", _ws.get_ready_state())
		_put("ws.close_now.code", _ws.get_close_code())
		_begin(4)
	return false


## 4: inbound_buffer_size 1024: the server sends a message of 2000 bytes, then one of 10.
func _big_message() -> bool:
	if _phase == 0 and _ws.get_ready_state() == WebSocketPeer.STATE_OPEN and _server != null \
			and _server.get_ready_state() == WebSocketPeer.STATE_OPEN:
		var big := PackedByteArray()
		big.resize(2000)
		_server.send(big)
		_server.send(PackedByteArray(range(10)))
		_phase = 1
	elif _phase == 1:
		_note_state()
		if _ws.get_ready_state() == WebSocketPeer.STATE_CLOSED or _t > 300:
			_put("ws.big_message.states", ",".join(_states))
			_put("ws.big_message.count", _ws.get_available_packet_count())
			_put("ws.big_message.code", _ws.get_close_code())
			_step = 5
	return false


func _finish() -> bool:
	var text := "# TRANSPORT GOLDEN (make_transport.gd): Godot's WebSocketPeer and PacketPeerUDP answers, at the pin %s\n" % PIN
	text += "# <case>\\t<value>; states: 0 CONNECTING, 1 OPEN, 2 CLOSING, 3 CLOSED; codes: Godot's Error (0 OK)\n"
	text += "\n".join(_lines) + "\n"
	var path := _out.path_join(OUT)
	if _check:
		var old := FileAccess.get_file_as_string(path)
		if old != text:
			printerr("transport.txt differs from what Godot answers now")
			quit(1)
			return true
		print("transport.txt: the same")
		quit(0)
		return true
	var f := FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		printerr("cannot write " + path)
		quit(1)
		return true
	f.store_string(text)
	f.close()
	print("wrote ", path, " (", _lines.size(), " cases)")
	quit(0)
	return true
