extends Node
## The relay's worst real case, measured (tools/qa/relay_load.sh; not a run_checks.sh step: it runs
## eight copies of the game at once): an all-human SQUAD (4 VS 4, LW_NET_ROLE host and m1 .. m7;
## LW_LOAD_TEAM=2: a DUO, host and m1 .. m3) through tests/mqtt_mock.gd with the direct path OFF
## (an automated run's default, NetDirect.mode: every state, event and voice frame goes through the
## relay). The host opens a CUSTOM ROOM of that size with a fixed code and password, the others join
## it, the host starts the match. In the fight, for LOAD_S, every player turns all the time (its
## state changes every tick: 20 states a second), holds FIRE (a "shot" per bullet, reloads between
## magazines) and talks without a pause: a voice frame every NetVoice.FRAME_MS through
## Cloud.send_voice, the open mic's path (a real voice pauses between words; this one never does).
## Each copy prints "COST PHASE load <from ms> <to ms> <role> <first 8 of its id>" for
## tools/qa/relay_cost.py (which counts the mock's log: WebSocket messages and packets a second) and
## "LOAD <role> ..." (what it sent and took, the tag, the frame rate it kept).
## Fails when the match could not be set up, a copy's tag is not RELAY, or a copy took less than half
## of the states and voice frames the others sent it (the relay has to carry them all).
## Prints "LOAD CHECK DONE bad=N".

const CODE := "565656"
const PIN := "9090"
const LOAD_S := 40.0

var bad := 0
var at: Node
var role := ""
var cloud: Cloud
var driving := false
var player: Fighter
var frame := PackedByteArray()
var _voice_t := 0.0
var voice_in := {}                 # sender id -> voice frames taken
var states_in := {}                # sender id -> states taken
var voice_out := 0
var _ticks := 0


func run(autotest: Node) -> int:
	at = autotest
	role = OS.get_environment("LW_NET_ROLE")
	var team := clampi(int(OS.get_environment("LW_LOAD_TEAM")) if OS.get_environment("LW_LOAD_TEAM") != "" else 4, 2, 4)
	var host := role == "host"
	Game.settings.speaker_mode = NetVoice.ALL
	Game.settings.mic_mode = NetVoice.OFF          # (the frames go out from here, every 100 ms)
	Game.settings.push_to_talk = false
	var tone := PackedFloat32Array()
	tone.resize(NetVoice.FRAME_SAMPLES)
	for i in NetVoice.FRAME_SAMPLES:
		tone[i] = 0.4 * sin(TAU * 440.0 * float(i) / float(NetVoice.RATE)) + 0.05 * sin(TAU * 97.0 * float(i) / float(NetVoice.RATE))
	frame = NetVoice.encode(tone)
	cloud = Game.cloud_service()
	at.log_line("relay load check: %s, a %s match, direct %s, voice frame %d bytes" % [role, "SQUAD" if team == 4 else "DUO", NetDirect.mode(), frame.size()])
	cloud.voice_from.connect(func(_f: PackedByteArray, id: String, _mate: bool) -> void: voice_in[id] = int(voice_in.get(id, 0)) + 1)
	cloud.state_from.connect(func(_s: PackedFloat32Array, id: String) -> void: states_in[id] = int(states_in.get(id, 0)) + 1)
	cloud.start_lobby()
	if not await _until(func() -> bool: return cloud.status == "online" and cloud.my_id != "", 40.0):
		return _done("never online (%s)" % cloud.status)
	if host:
		await at.wait(1.0)
		cloud.open_room(PIN, {}, CODE, team)
		if not await _until(func() -> bool: return (cloud.group.get("members", []) as Array).size() == 2 * team, 120.0):
			return _done("the others never all joined the room (%d of %d)" % [(cloud.group.get("members", []) as Array).size(), 2 * team])
		await at.wait(2.0)
		var why := cloud.room_start()
		if why != "":
			return _done("START refused: " + why)
	else:
		await at.wait(3.0 + 0.4 * float(role.trim_prefix("m").to_int()))
		cloud.join_room(CODE, PIN)
	if not await _until(func() -> bool: return get_tree().current_scene is TeamArenaNet, 90.0):
		return _done("the match did not load")
	var arena := get_tree().current_scene
	await at.wait_for_phase(arena, 1, 90.0)
	if not is_instance_valid(arena) or int(arena.get("phase")) != 1:
		return _done("the fight never began")
	var others := (arena.get("roster") as Array).size() - 1
	player = arena.get("player") as Fighter
	await at.wait(1.0)
	# The load: turning, FIRE held, a voice frame every 100 ms, for LOAD_S.
	voice_in.clear()
	states_in.clear()
	var s0 := cloud.relay_states_out
	var v0 := cloud.relay_voice_out
	var t0 := int(Time.get_unix_time_from_system() * 1000.0)
	var f0 := Engine.get_process_frames()
	var k0 := _ticks
	driving = true
	player.call("set_firing", true)
	var fps_min := 1000.0
	var t := 0.0
	while t < LOAD_S:
		await at.wait(1.0)
		t += 1.0
		fps_min = minf(fps_min, Engine.get_frames_per_second())
		if player.alive and not bool(player.get("firing")):
			player.call("set_firing", true)
	driving = false
	player.call("set_firing", false)
	var t1 := int(Time.get_unix_time_from_system() * 1000.0)
	var secs := float(t1 - t0) / 1000.0
	var st_in := 0
	var vo_in := 0
	for id: String in states_in:
		st_in += int(states_in[id])
	for id: String in voice_in:
		vo_in += int(voice_in[id])
	var st_out := cloud.relay_states_out - s0
	var vo_out := cloud.relay_voice_out - v0
	at.log_line("COST PHASE load %d %d %s %s" % [t0, t1, role, cloud.my_id.left(8)])
	at.log_line("LOAD %s states out %.1f/s in %.1f/s from %d players, voice out %.1f/s in %.1f/s from %d, tag %s, %.0f fps (lowest %.0f), %.1f ticks/s"
		% [role, st_out / secs, st_in / secs, states_in.size(), vo_out / secs, vo_in / secs, voice_in.size(), cloud.link_tag(),
		float(Engine.get_process_frames() - f0) / secs, fps_min, float(_ticks - k0) / secs])
	if cloud.link_tag() != "RELAY":
		_fail("the tag is not RELAY with the direct path off (%s)" % cloud.link_tag())
	if st_out < int(secs * 10.0):
		_fail("this copy sent only %d states through the relay in %.0f s" % [st_out, secs])
	if vo_out < int(secs * 8.0):
		_fail("this copy sent only %d voice frames through the relay in %.0f s" % [vo_out, secs])
	# What the others sent: each about 20 states and 10 frames a second (this copy's own numbers).
	if states_in.size() < others or st_in < int(others * secs * 10.0 * 0.5):
		_fail("the states the others sent did not all come through the relay (%d from %d players in %.0f s)" % [st_in, states_in.size(), secs])
	if voice_in.size() < others or vo_in < int(others * secs * 10.0 * 0.4):
		_fail("the voice the others sent did not all come through the relay (%d frames from %d players in %.0f s)" % [vo_in, voice_in.size(), secs])
	await at.wait(6.0)                 # (the others finish their own count before anyone leaves)
	return _done("")


func _physics_process(delta: float) -> void:
	if not driving or player == null or not is_instance_valid(player):
		return
	_ticks += 1
	player.set("aim_yaw", float(player.get("aim_yaw")) + 0.02)
	_voice_t += delta
	if _voice_t >= float(NetVoice.FRAME_MS) / 1000.0:
		_voice_t -= float(NetVoice.FRAME_MS) / 1000.0
		cloud.send_voice(frame)
		voice_out += 1


func _until(cond: Callable, seconds: float) -> bool:
	var t := 0.0
	while not cond.call() and t < seconds:
		await at.wait(0.25)
		t += 0.25
	return cond.call()


func _fail(what: String) -> void:
	bad += 1
	at.log_line("FAIL: " + what)


func _done(why: String) -> int:
	if why != "":
		_fail(why)
	driving = false
	at.log_line("LOAD CHECK DONE bad=%d" % bad)
	return 1 if bad > 0 else 0
