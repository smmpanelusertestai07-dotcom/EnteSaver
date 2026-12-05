extends Node
## What one phone sends to the relay, phase by phase (tools/qa/relay_cost.sh runs two copies of
## this through tests/mqtt_mock.gd with LW_MOCK_LOG, then tools/qa/relay_cost.py counts the log):
## the relay's host bills every incoming WebSocket message, so this is what the game costs to run.
## LW_NET_ROLE host / guest. The phases, both copies online and seeing each other:
##   lobby        both idle in the lobby (presence on, no window open), LOBBY_S
##   room         the host's PUBLIC custom room (SOLO), the guest joined it, both waiting, ROOM_S
##   search       the guest searches QUICK MATCH alone (the host idle in the lobby), SEARCH_S
##   match        a 1 vs 1 (the host's DUEL, the guest takes it), both players running, MATCH_S,
##                with the direct path up (LW_DIRECT=local)
##   match_relay  the same with DIRECT CONNECTION off: everything through the relay
## Each phase prints "COST PHASE <name> <from unix ms> <to unix ms> <role> <first 8 of my id>".
## Prints "COST CHECK DONE bad=N" (N: phases that could not be set up).

const LOBBY_S := 150.0
const ROOM_S := 70.0
const SEARCH_S := 45.0
const MATCH_S := 70.0
const CODE := "731731"

var bad := 0
var at: Node
var host := false
var cloud: Cloud


func run(autotest: Node) -> int:
	at = autotest
	host = OS.get_environment("LW_NET_ROLE") == "host"
	if not await _until(func() -> bool: return get_tree().current_scene is Lobby, 30.0):
		return _done("the lobby never came up")
	cloud = Game.cloud_service()
	cloud.start_lobby()
	var started := [false]
	cloud.session_started.connect(func(_h: bool) -> void: started[0] = true)
	if not host:
		cloud.invited.connect(func(_who: String) -> void: cloud.answer(true))
	if not await _until(func() -> bool: return cloud.status == "online" and not cloud.peers.is_empty(), 60.0):
		return _done("the other copy was never seen in the lobby")
	var other := String(cloud.peers.keys()[0])
	await at.wait(2.0)
	await _phase("lobby", LOBBY_S)
	# room
	if host:
		cloud.open_room("", {"name": "COST CHECK"}, CODE, 1, true)
		await _until(func() -> bool: return (cloud.group.get("members", []) as Array).size() == 2, 40.0)
	else:
		await at.wait(3.0)
		cloud.join_room(CODE, "")
		await _until(func() -> bool: return cloud.join_state == "in" and cloud.in_room(), 40.0)
	if not cloud.in_room():
		_fail("the room never got its two players")
	await at.wait(2.0)
	await _phase("room", ROOM_S)
	if host:
		await at.wait(1.0)
		cloud.close_room()
	else:
		cloud.leave_join()
	await at.wait(4.0)
	# search
	var lobby := get_tree().current_scene as Lobby
	if not host:
		Game.mode = "lonewolf"
		lobby.call("_start")
		await at.wait(1.0)
	await _phase("search", SEARCH_S)
	if not host:
		var nm := lobby.get_node_or_null("NetMatch") as NetMatch
		if nm == null or not nm.searching:
			_fail("the search never ran")
		else:
			nm.cancel()
	await at.wait(4.0)
	# matches
	for m in ["match", "match_relay"]:
		OS.set_environment("LW_DIRECT", "local" if m == "match" else "off")
		started[0] = false
		await at.wait(2.0)
		if host:
			if not cloud.invite(other):
				_fail("%s: the challenge did not go out" % m)
		if not await _until(func() -> bool: return started[0], 40.0):
			return _done("%s: no session" % m)
		if not await _until(func() -> bool: return get_tree().current_scene != null and get_tree().current_scene.name == "Arena", 40.0):
			return _done("%s: the lobby never started the match" % m)
		var arena: Node = get_tree().current_scene
		await at.wait_for_phase(arena, 1, 60.0)
		if arena.get("phase") != 1:
			return _done("%s: never reached FIGHT" % m)
		var p: Fighter = arena.get("player")
		var hud: Node = arena.get("hud")
		hud.process_mode = Node.PROCESS_MODE_DISABLED       # (its joystick would stop the run)
		var from := Cloud.unix_ms()
		var t := 0.0
		while t < MATCH_S and arena.get("phase") == 1:
			p.move_dir = Vector2.from_angle(t * 0.7)          # running in circles: a state that changes
			await at.wait(0.1)
			t += 0.1
		p.move_dir = Vector2.ZERO
		_mark(m, from, Cloud.unix_ms())
		at.log_line("%s: direct path %s, states through the relay %d out / %d in" % [m,
			"up" if cloud.direct_up() else "down", cloud.relay_states_out, cloud.relay_states_in])
		hud.process_mode = Node.PROCESS_MODE_INHERIT
		if host:
			var b: Fighter = arena.get("bot")
			await _shoot_down(arena, p, b)
		await _until(func() -> bool: return bool(arena.get("_result_shown")), 40.0)
		await at.wait(2.0)
		Game.goto_lobby()
		await _until(func() -> bool: return get_tree().current_scene is Lobby, 30.0)
		await at.wait(3.0)
	return _done("")


func _phase(phase_name: String, secs: float) -> void:
	var from := Cloud.unix_ms()
	await at.wait(secs)
	_mark(phase_name, from, Cloud.unix_ms())


func _mark(phase_name: String, from: int, to: int) -> void:
	at.log_line("COST PHASE %s %d %d %s %s" % [phase_name, from, to, "host" if host else "guest", cloud.my_id.left(8)])


func _shoot_down(match_arena: Node, shooter: Fighter, target: Fighter) -> void:
	var d: Dictionary = Weapons.DEFS[String(match_arena.call("_round_gun"))]
	var hit := float(d.damage) * float(d.head_mult) * Weapons.pen_mult(d, "head")
	for _i in 20:
		if not target.alive:
			return
		target.take_damage(hit, "head", shooter, shooter.global_position)
		await at.wait(maxf(float(d.interval), 0.12))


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
	at.log_line("COST CHECK DONE bad=%d" % bad)
	return 1 if bad > 0 else 0
