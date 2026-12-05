extends Node
## The game against the relay's own code: tools/qa/relay_e2e.sh runs server/ (the game's server)
## and server/relay (the relay) with `wrangler dev --local` on one local D1 database and points
## LW_SERVER_URL / LW_MQTT_URL at them. LW_E2E_ROLE:
##   late  the relay is asked before the server's hello has made this phone's account (the
##         server's calls are held back meanwhile): the relay refuses it (CONNACK 5), the lobby
##         says why, the hello then makes the account and the relay takes this phone within
##         seconds (its signature checked against the key the server keeps). Online, the link
##         lives through three of the WebSocket's own pings (HEARTBEAT_S: the relay's host answers
##         them), the relay's round trip is measured (relay_rtt), and a link found dead is made
##         again within seconds.
##   full  the server is full (MAX_ACCOUNTS reached): no account, so no link to the relay, and the
##         lobby says SERVER IS FULL; nothing is tried again for as long as it waits.
## Friends through what the relay keeps, each message sent while the other phone is OFFLINE: two
## players, A and B (each its own data folder), run one after the other, their ids passed in files
## in LW_E2E_SHARE:
##   fb1   B comes online once: its account, its card on the relay;
##   fa1   A finds B's kept card (ALL PLAYERS) and asks B to be friends: the request waits;
##   fb2   B is back: the request comes from the relay's kept copy (fr/<B>/+); B accepts and sends
##         A a chat line (A's key from A's kept card): the answer and the line wait;
##   fa2   A is back: the answer (fa/<A>/+) makes them friends, the chat line (fm/<A>/+) reads.
##         (A check saves no profile: what A's would hold after fa1, its request to B, is put back.)
## Prints "RELAY E2E DONE bad=N".

const FRIEND_LINE := "HELLO FROM B"

var bad := 0
var at: Node
var _held: Array = []          # the server's calls held back (late): [request, done]


func run(autotest: Node) -> int:
	at = autotest
	var role := OS.get_environment("LW_E2E_ROLE")
	if role == "late":
		Server.transport = func(req: Dictionary, done: Callable) -> void: _held.append([req, done])
	if role == "fa2":
		Game.profile.friend_out[_peer_id("fb")] = {"name": "PLAYER", "t": int(Time.get_unix_time_from_system())}
	if not await _until(func() -> bool: return get_tree().current_scene is Lobby, 30.0):
		return _done("the lobby never came up")
	var cloud := Game.cloud_service()
	cloud.start_lobby()
	if role == "late":
		await _late(cloud)
	elif role == "full":
		await _full(cloud)
	elif role in ["fb1", "fa1", "fb2", "fa2"]:
		await _friends(cloud, role)
	else:
		_fail("LW_E2E_ROLE is late, full, fb1, fa1, fb2 or fa2")
	return _done("")


func _friends(cloud: Cloud, role: String) -> void:
	if not await _until(func() -> bool: return cloud.status == "online", 30.0):
		_fail("%s: never online (%s, '%s')" % [role, cloud.status, cloud.relay_refused])
		return
	var f := FileAccess.open(OS.get_environment("LW_E2E_SHARE").path_join(role.left(2) + ".id"), FileAccess.WRITE)
	f.store_string(cloud.my_id)
	f.close()
	match role:
		"fb1":
			if not await _until(func() -> bool: return cloud._card_ts > 0, 10.0):
				_fail("B's card never went out")
				return
			await at.wait(1.5)
			at.log_line("ok   B online once: its account, its card on the relay")
		"fa1":
			var b := _peer_id("fb")
			cloud.start_directory("e2e")
			if not await _until(func() -> bool: return cloud.directory.has(b), 15.0):
				_fail("A never got B's card kept on the relay (p/+)")
				return
			if not cloud.request_friend(b):
				_fail("A could not ask B to be friends")
				return
			await at.wait(1.5)
			at.log_line("ok   A found B's kept card and asked B to be friends while B was offline")
		"fb2":
			var a := _peer_id("fa")
			if not await _until(func() -> bool: return cloud.friend_requests.has(a), 15.0):
				_fail("B never got the friend request kept for it on the relay (fr/<B>/+)")
				return
			at.log_line("ok   B got the friend request that waited on the relay")
			cloud.answer_friend(a, true)
			cloud.start_directory("e2e")
			if not await _until(func() -> bool: return cloud.friend_key(a) != "", 15.0):
				_fail("B never got A's key (A's kept card)")
				return
			var why := cloud.send_friend_chat(a, FRIEND_LINE)
			if why != "":
				_fail("B's chat line to A did not go out (%s)" % why)
				return
			await at.wait(1.5)
			at.log_line("ok   B accepted and sent A a chat line: both wait on the relay for A")
		"fa2":
			var b := _peer_id("fb")
			if not await _until(func() -> bool: return Game.is_friend(b), 15.0):
				_fail("A never got B's answer kept for it on the relay (fa/<A>/+)")
				return
			at.log_line("ok   A got the answer that waited on the relay: A and B are friends")
			if not await _until(func() -> bool: return NetChat.messages(b).any(func(m: Array) -> bool: return not bool(m[1]) and String(m[2]) == FRIEND_LINE), 10.0):
				_fail("A never got B's chat line kept for it on the relay (fm/<A>/+)")
				return
			at.log_line("ok   A read the chat line that waited on the relay")


## The id the other player's run wrote (fa / fb).
func _peer_id(who: String) -> String:
	return FileAccess.get_file_as_string(OS.get_environment("LW_E2E_SHARE").path_join(who + ".id")).strip_edges()


func _late(cloud: Cloud) -> void:
	if not await _until(func() -> bool: return cloud.relay_refused == "hello", 30.0):
		_fail("the relay never refused the login of an id with no account (%s, '%s')" % [cloud.status, cloud.relay_refused])
		return
	at.log_line("ok   the relay refused an id with no account (CONNACK 5); the lobby says: %s" % cloud.offline_line())
	# The server's calls go out now (the hello first: _on_refused asked for it).
	Server.transport = Callable()
	for h: Array in _held:
		Server._http(h[0], h[1])
	_held.clear()
	var t0 := Time.get_ticks_msec()
	if not await _until(func() -> bool: return Server.hello_ok, 20.0):
		_fail("the server's hello never answered")
		return
	if not await _until(func() -> bool: return cloud.status == "online", 10.0):
		_fail("the relay did not take the login once the account existed (%s, '%s')" % [cloud.status, cloud.relay_refused])
		return
	at.log_line("ok   online %d ms after the hello went out: the relay checked the login against the server's account" % (Time.get_ticks_msec() - t0))
	var up := cloud._up_ms
	await at.wait(Cloud.HEARTBEAT_S * 3.0 + 2.0)
	if cloud.status != "online" or cloud._up_ms != up:
		_fail("the link did not live through three of the WebSocket's pings (%s)" % cloud.status)
	else:
		at.log_line("ok   the same link after %d s: the relay's host answers the WebSocket's pings" % int(Cloud.HEARTBEAT_S * 3.0 + 2.0))
	if not await _until(func() -> bool: return cloud.relay_rtt > 0, 70.0):
		_fail("no round trip to the relay measured")
	else:
		at.log_line("ok   relay_rtt %d ms" % cloud.relay_rtt)
	# A link that went dead (the network changed: what the game does once it finds that out, an
	# own message not back or the WebSocket's ping unanswered): made again at once, a new login.
	cloud._reconnect()
	var t1 := Time.get_ticks_msec()
	if not await _until(func() -> bool: return cloud.status == "online" and cloud._up_ms != up, 5.0):
		_fail("a dead link was not made again within 5 s (%s)" % cloud.status)
	else:
		at.log_line("ok   a dead link made again in %d ms (a new login)" % (Time.get_ticks_msec() - t1))


func _full(cloud: Cloud) -> void:
	if not await _until(func() -> bool: return Server.full, 30.0):
		_fail("the server never said it was full")
		return
	if not await _until(func() -> bool: return cloud.relay_refused == "full", 5.0):
		_fail("the relay state does not say SERVER IS FULL ('%s')" % cloud.relay_refused)
		return
	var seen := 0
	for _i in 40:
		await at.wait(0.25)
		if cloud._ws != null:
			seen += 1
	if seen > 0 or cloud.status == "online" or not cloud.offline_line().begins_with("SERVER IS FULL"):
		_fail("a full server's phone asked the relay (%d) or the lobby does not say why: %s" % [seen, cloud.offline_line()])
	else:
		at.log_line("ok   no account, no link to the relay; the lobby says: %s" % cloud.offline_line())


func _until(cond: Callable, timeout: float) -> bool:
	var t := 0.0
	while not cond.call() and t < timeout:
		await at.wait(0.25)
		t += 0.25
	return cond.call()


func _fail(what: String) -> void:
	bad += 1
	at.log_line("FAIL: " + what)


func _done(why: String) -> int:
	if why != "":
		_fail(why)
	at.log_line("RELAY E2E DONE bad=%d" % bad)
	return 1 if bad > 0 else 0
