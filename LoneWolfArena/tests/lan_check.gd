extends Node
## PLAY WITHOUT INTERNET end to end with two copies of the game on this machine (tools/qa/run_checks.sh
## starts both, LW_NET_ROLE host / guest, each with its own user data as two phones), through the
## lobby's tab as a player uses it. The host taps HOST and shows its code and #TAG (passed to the
## guest in a file in the folder LW_LAN_SHARE, as a player reads them off the screen); the guest taps
## JOIN, finds the host, picks it (CHECK shows the host's #TAG), types a wrong code (refused: WRONG
## CODE) and then the right one, and waits showing its own #TAG; the host's player sees "<NAME>
## #<TAG> WANTS TO PLAY" with the guest's tag, and the guest is kept past the pairing wait while it
## decides. LW_LAN_CASE says how it goes on:
##   accept (the default)  ACCEPT: both load the arena, exchange their players' state (end-to-end
##       encrypted over the local network), the ping shows the local round trip, each talks to the
##       other (a chat line, the same again at once waits with WAIT, a quick phrase and voice frames,
##       every one heard on the other phone), the host lands lethal hits over two rounds, and both
##       show the result (host VICTORY, guest DEFEAT) as LONE WOLF · LOCAL, which HISTORY keeps with
##       the other phone's id, marked local.
##   no  NO: the guest shows "<HOST> SAID NO" and no match starts.
##   proto  the host is of another protocol (LW_LAN_PROTO=99, as another version of the game): the
##       guest lists it as UPDATE NEEDED (NEWER GAME: UPDATE THIS PHONE), cannot pick it or join it,
##       and says so; the host tells its player that a phone of another version is looking.
## Prints "LAN CHECK DONE bad=N".

const HOST_PORT := 47820
const GUEST_PORT := 47821
const GAME_PORT := 47822
const CODE_FILE := "lan_code_for_test.txt"          # the host's code and #TAG
const GUEST_TAG_FILE := "lan_guest_tag_for_test.txt" # the #TAG the guest's screen shows while it waits
const HOST_DONE := "lan_host_done_for_test.txt"
const GUEST_DONE := "lan_guest_done_for_test.txt"
const VOICE_FRAMES := 8                              # each way in the match (_talk)

var bad := 0
var at: Node
var share := "user://"
var lan_case := "accept"


func run(autotest: Node) -> int:
	at = autotest
	var host := OS.get_environment("LW_NET_ROLE") == "host"
	if OS.get_environment("LW_LAN_SHARE") != "":
		share = OS.get_environment("LW_LAN_SHARE")
	if OS.get_environment("LW_LAN_CASE") != "":
		lan_case = OS.get_environment("LW_LAN_CASE")
	if not lan_case in ["accept", "no", "proto"]:
		return _done("LW_LAN_CASE must be accept, no or proto (%s)" % lan_case)
	Game.profile.name = "HOST WOLF" if host else "GUEST WOLF"
	var lan := Game.lan_service()
	lan.listen_port = HOST_PORT if host else GUEST_PORT
	lan.dest_ports = [HOST_PORT, GUEST_PORT]
	lan.game_port = GAME_PORT
	var started := [false]
	lan.session_started.connect(func(_h: bool) -> void: started[0] = true)
	var lobby: Node = get_tree().current_scene
	if host:
		for f: String in [CODE_FILE, GUEST_TAG_FILE, HOST_DONE, GUEST_DONE]:
			if FileAccess.file_exists(_path(f)):
				DirAccess.remove_absolute(_path(f))
	var friends: LobbyFriends = lobby.get("friends")
	friends.open("local")
	await at.wait(0.3)
	if not await _press(lobby, "LanHost" if host else "LanJoin"):
		return _done("no HOST / JOIN button in the tab PLAY WITHOUT INTERNET")
	at.log_line("case %s, protocol %d" % [lan_case, lan.proto])
	if host and lan_case == "proto" and lan.proto != 99:
		return _done("the host does not speak the protocol LW_LAN_PROTO gives (%d)" % lan.proto)
	if host:
		if not await _host_until_asked(lobby, lan):
			return bad
		if lan_case == "proto":
			return await _both_done(HOST_DONE, GUEST_DONE)
		if not await _answer(lobby, lan, started):
			return bad
		if lan_case == "no":
			return await _both_done(HOST_DONE, GUEST_DONE)
	else:
		if not await _guest_until_waiting(lobby, lan, started):
			return bad
		if lan_case == "proto":
			return await _both_done(GUEST_DONE, HOST_DONE)
		if lan_case == "no":
			if not await _until(func() -> bool: return friends.lan.note == "HOST WOLF SAID NO", 40.0):
				_fail("the guest was not told that the host said no (%s)" % friends.lan.note)
			if started[0] or lan.paired_with() != "":
				_fail("a guest the host said no to is still paired or plays")
			return await _both_done(GUEST_DONE, HOST_DONE)
	if not await _until(func() -> bool: return started[0], 40.0):
		return _done("no session")
	at.log_line("session up as %s, opponent %s" % ["host" if host else "guest", lan.opponent.get("name", "?")])
	var heard := {"chat": [], "voice": 0, "senders": {}}          # the other phone's talk in the match (_talk)
	lan.chat_from.connect(func(text: String, from_id: String, _team: bool) -> void:
		heard.chat.append(text)
		heard.senders[from_id] = true)
	lan.voice_from.connect(func(_frame: PackedByteArray, from_id: String, _mate: bool) -> void:
		heard.voice = int(heard.voice) + 1
		heard.senders[from_id] = true)
	var opp_id := String(lan.opponent.get("id", ""))
	var opp_name := String(lan.opponent.get("name", ""))
	if opp_name != ("GUEST WOLF" if host else "HOST WOLF"):
		_fail("the match is not against the other copy's player (%s)" % opp_name)
	if not await _until(func() -> bool: return get_tree().current_scene != null and get_tree().current_scene.name == "Arena", 30.0):
		return _done("the lobby never started the match")
	var arena: Node = get_tree().current_scene
	if Game.session != lan or not String(arena.get("mode_name")).ends_with("LOCAL"):
		_fail("the match is not the local one (%s)" % arena.get("mode_name"))
	await at.wait_for_phase(arena, 1, 60.0)
	if arena.get("phase") != 1:
		return _done("never reached FIGHT")
	await at.wait(2.5)
	var p: Fighter = arena.get("player")
	var b: Fighter = arena.get("bot")
	var map: MapBuilder = arena.get("map")
	var their_spawn: Vector3 = map.spawn_b if host else map.spawn_a
	var hud_net := (arena.get("hud") as Node).get_node_or_null("HudNet")
	var ping: int = hud_net.call("ping_ms") if hud_net else -1
	at.log_line("remote at %s, its spawn %s, remote hp %.0f, ping %d ms" % [str(b.global_position), str(their_spawn), b.hp, ping])
	if not (b is RemoteFighter) or b.global_position.distance_to(their_spawn) > 3.0:
		_fail("the remote player does not follow the other phone's state")
	if ping < 0 or ping > 500:
		_fail("the ping does not show the local round trip (%d)" % ping)
	await _talk(lan, host, heard, opp_id)
	var round_now := 1
	while true:
		if host:
			if round_now > 1:
				await at.wait(1.5)
			await _shoot_down(arena, p, b)
		var t := 0.0
		while t < 30.0 and not arena.get("_result_shown") and not (int(arena.get("round_index")) > round_now and arena.get("phase") == 1):
			await at.wait(0.25)
			t += 0.25
		if arena.get("_result_shown"):
			break
		if int(arena.get("round_index")) <= round_now:
			return _done("round %d never ended" % round_now)
		round_now = int(arena.get("round_index"))
		await at.wait(1.0)
		at.log_line("round %d: me %.0f HP, remote %.0f HP, score %s" % [round_now, p.hp, b.hp, str(arena.get("score"))])
		if not p.alive or not b.alive or p.hp < Fighter.MAX_HP or b.hp < Fighter.MAX_HP - 1.0:
			_fail("round %d did not reset both players" % round_now)
	if round_now < 2:
		_fail("the match ended after one round")
	var winner: Variant = arena.get("_winner")
	at.log_line("result: winner=%s" % ("me" if winner == p else ("them" if winner == b else "none")))
	if host and winner != p:
		_fail("host should win")
	if not host and (winner != b or p.alive):
		_fail("guest should lose")
	var history: Array = Game.profile.history
	var h: Dictionary = history[0] if not history.is_empty() else {}
	at.log_line("history: %s" % str(h))
	if h.get("result") != ("won" if host else "lost") or h.get("mode") != "lonewolf" or h.get("local") != true \
			or h.get("id") != opp_id or opp_id == "" or h.get("enemy") != opp_name:
		_fail("HISTORY does not keep the local match (LONE WOLF, marked local, the opponent's id)")
	await at.wait(1.0)
	return _done("")


## In the match each phone talks over the local connection: one chat line (a second one at once
## waits, NetChat.RATE_S: "WAIT"), one quick phrase and VOICE_FRAMES voice frames (a 440 Hz tone in
## NetVoice's own encoding, a frame every 0.1 s), and hears the other phone's: its line, its phrase
## and every frame, from the other phone's player (`opp_id`).
func _talk(lan: Lan, host: bool, heard: Dictionary, opp_id: String) -> void:
	var line := "HELLO FROM HOST" if host else "HELLO FROM GUEST"
	var theirs := "HELLO FROM GUEST" if host else "HELLO FROM HOST"
	var their_quick := NetChat.quick_text(7 if host else 1)
	var sent := [lan.send_chat(line), lan.send_chat("TOO SOON")]
	await at.wait(NetChat.RATE_S + 0.3)
	sent.append(lan.send_quick(1 if host else 7))          # NetChat.QUICK: NICE SHOT!, HELLO!
	var samples := PackedFloat32Array()
	samples.resize(NetVoice.FRAME_SAMPLES)
	for i in samples.size():
		samples[i] = 0.3 * sin(TAU * 440.0 * float(i) / float(NetVoice.RATE))
	var frame := NetVoice.encode(samples)
	for _k in VOICE_FRAMES:
		lan.send_voice(frame)
		await at.wait(0.1)
	if sent != ["", "WAIT", ""]:
		_fail("the chat did not go out as a player sends it (%s: a line, the same at once WAIT, a quick phrase)" % str(sent))
	var all_heard := func() -> bool: return heard.chat.has(theirs) and heard.chat.has(their_quick) and int(heard.voice) >= VOICE_FRAMES
	if not await _until(all_heard, 15.0) or heard.senders.keys() != [opp_id]:
		_fail("the other phone's talk did not come over the local network (chat %s, %d of %d voice frames, from %s)"
			% [str(heard.chat), int(heard.voice), VOICE_FRAMES, str(heard.senders.keys())])
	at.log_line("talk: sent %s, heard chat %s and %d voice frames of %d bytes" % [str(sent), str(heard.chat), int(heard.voice), frame.size()])


## HOST: the code and #TAG on screen (handed to the guest), then the guest's ask, or (proto) the
## notice that a phone of another version is looking. False when the check cannot go on.
func _host_until_asked(lobby: Node, lan: Lan) -> bool:
	if not await _until(func() -> bool: return lan.role == "host" and lan.code.length() == Lan.CODE_DIGITS, 20.0):
		_done("HOST never showed a code")
		return false
	var shown := _find(lobby, "LanCode") as Label
	var tag := _find(lobby, "LanTag") as Label
	at.log_line("hosting, code %s on screen: %s, %s" % [lan.code, shown.text if shown else "-", tag.text if tag else "-"])
	if shown == null or not shown.text.contains(lan.code):
		_fail("the host's code is not on the screen")
	if tag == null or tag.text != "YOUR TAG  #%s" % lan.my_tag() or lan.my_tag().length() != 8:
		_fail("the host's #TAG is not on the screen")
	_write(CODE_FILE, "%s %s" % [lan.code, lan.my_tag()])
	if lan_case == "proto":
		var notice := "A PHONE WITH ANOTHER VERSION IS LOOKING: BOTH PHONES NEED THE SAME UPDATE."
		if not await _until(func() -> bool: return _status(lobby) == notice, 40.0):
			_fail("the host never said that a phone of another version is looking (%s)" % _status(lobby))
		if not lan.asking.is_empty() or lan.paired_with() != "":
			_fail("a phone of another version got as far as pairing")
		return true
	if not await _until(func() -> bool: return not lan.asking.is_empty(), 60.0):
		_done("no guest ever asked to play")
		return false
	var who: Dictionary = lan.asking.who
	await _until(func() -> bool: return FileAccess.file_exists(_path(GUEST_TAG_FILE)), 10.0)
	var guest_tag := FileAccess.get_file_as_string(_path(GUEST_TAG_FILE)).strip_edges()
	var ask := _find(lobby, "LanAsk") as Label
	at.log_line("asked: %s (the guest's screen shows #%s)" % [ask.text if ask else "-", guest_tag])
	if ask == null or ask.text != "GUEST WOLF  #%s WANTS TO PLAY" % guest_tag or guest_tag != Cloud.friend_code(String(who.id)):
		_fail("the ACCEPT prompt does not show the guest's name and the #TAG its screen shows")
	if _find(lobby, "LanAccept") == null or _find(lobby, "LanDecline") == null:
		_fail("no ACCEPT / NO on the host's prompt")
	if not await _until(func() -> bool: return _status(lobby).begins_with("ACCEPT OR NO? NO BY ITSELF IN "), 5.0):
		_fail("the host's status does not ask for an answer (%s)" % _status(lobby))
	return true


## HOST: the player looks at the prompt past the pairing wait (the guest is kept), then answers.
func _answer(lobby: Node, lan: Lan, started: Array) -> bool:
	await at.wait(Lan.PAIR_WAIT_MS / 1000.0 + 1.5)
	if lan.asking.is_empty() or started[0] or lan.paired_with() != "":
		_done("the guest was not kept waiting for the host's answer (%s)" % str(lan.last_ask))
		return false
	if not await _press(lobby, "LanAccept" if lan_case == "accept" else "LanDecline"):
		_done("the ACCEPT prompt went away")
		return false
	var why := "ok" if lan_case == "accept" else "declined"
	if not await _until(func() -> bool: return lan.asking.is_empty() and lan.last_ask.get("why") == why, 5.0):
		_fail("the answer did not end the ask (%s)" % str(lan.last_ask))
	if lan_case == "no" and (started[0] or lan.paired_with() != ""):
		_fail("NO still let the guest in")
	return true


## GUEST: finds the host (its #TAG checked), types a wrong code and then the right one (or, proto,
## finds it as UPDATE NEEDED and cannot join it), and waits for the host's ACCEPT showing its own #TAG.
func _guest_until_waiting(lobby: Node, lan: Lan, started: Array) -> bool:
	var given := [""]
	if not await _until(func() -> bool: return _host_listed(lan, given), 30.0):
		_done("the host was never found")
		return false
	var code := String(given[0]).get_slice(" ", 0)
	var host_tag := String(given[0]).get_slice(" ", 1)
	at.log_line("found %s, code %s, tag %s" % [str(lan.hosts.values().map(func(x: Dictionary) -> String: return x.name)), code, host_tag])
	if lan_case == "proto":
		return await _guest_sees_update(lobby, lan, code)
	await _press(lobby, "LanHost_0")
	var check := _find(lobby, "LanCheckTag") as Label
	if check == null or check.text != "CHECK: HOST WOLF'S SCREEN SHOWS #%s" % host_tag:
		_fail("the guest does not say which #TAG the host's screen shows (%s)" % (check.text if check else "-"))
	var friends: LobbyFriends = lobby.get("friends")
	if lan_case == "accept":
		var wrong := str((int(code) + 1) % 10000).pad_zeros(Lan.CODE_DIGITS)
		if not await _type_code(lobby, wrong):
			_done("no code field after picking the host")
			return false
		if not await _until(func() -> bool: return friends.lan.note.begins_with("WRONG CODE"), 15.0):
			_fail("a wrong code was not refused (%s)" % friends.lan.note)
		if started[0]:
			_fail("a wrong code started a match")
		await _press(lobby, "LanHost_0")
	if not await _type_code(lobby, code):
		_done("no code field for the right code")
		return false
	if not await _until(func() -> bool: return lan.waiting_accept, 20.0):
		_done("the guest never waited for the host's ACCEPT (%s)" % friends.lan.note)
		return false
	_write(GUEST_TAG_FILE, lan.my_tag())
	var line := "WAITING FOR HOST WOLF TO ACCEPT...  YOUR TAG #%s" % lan.my_tag()
	if not await _until(func() -> bool: return _status(lobby) == line, 5.0):
		_fail("the waiting guest does not show its own #TAG (%s)" % _status(lobby))
	return true


## GUEST, proto: the host of another protocol is listed as UPDATE NEEDED, cannot be picked or joined.
func _guest_sees_update(lobby: Node, lan: Lan, code: String) -> bool:
	var id: String = lan.hosts.keys()[0]
	var h: Dictionary = lan.hosts[id]
	if h.get("update") != true or h.get("proto") != 99 or h.has("pk") or h.has("port"):
		_fail("a host of another protocol is not listed as UPDATE NEEDED (%s)" % str(h))
	if not await _until(func() -> bool: return _find(lobby, "LanUpdate_0") != null, 5.0):
		_fail("the list does not show the UPDATE NEEDED row")
	var row := _find(lobby, "LanHost_0") as Button
	var why := _find(lobby, "LanUpdate_0") as Label
	at.log_line("listed: %s / %s" % [row.text if row else "-", why.text if why else "-"])
	if row == null or not row.disabled or row.text != "UPDATE NEEDED":
		_fail("the host of another version can be picked")
	if why == null or why.text != "NEWER GAME (%s): UPDATE THIS PHONE" % Lan.app_version():
		_fail("the row does not say which phone needs the update")
	await _press(lobby, "LanHost_0")
	if _find(lobby, "LanCodeField") != null:
		_fail("a host of another version asks for its code")
	if lan.join(id, code) or lan.paired_with() != "":
		_fail("a host of another version could be joined")
	var line := "UPDATE NEEDED: BOTH PHONES NEED THE SAME VERSION OF THE GAME"
	if not await _until(func() -> bool: return _status(lobby) == line, 5.0):
		_fail("the guest's status does not say an update is needed (%s)" % _status(lobby))
	return true


## GUEST: the host is listed and its code is handed over (the file names a listed host's #TAG, so an
## old file from another run is never taken). `given` gets "<code> <tag>".
func _host_listed(lan: Lan, given: Array) -> bool:
	if lan.hosts.is_empty() or not FileAccess.file_exists(_path(CODE_FILE)):
		return false
	var text := FileAccess.get_file_as_string(_path(CODE_FILE)).strip_edges()
	for id: String in lan.hosts:
		if text.get_slice_count(" ") == 2 and text.get_slice(" ", 1) == Cloud.friend_code(id):
			given[0] = text
			return true
	return false


## This copy's checks are over (`mine` written); it waits for the other copy's (`theirs`), so neither
## goes away while the other still looks at it.
func _both_done(mine: String, theirs: String) -> int:
	_write(mine, "done")
	if not await _until(func() -> bool: return FileAccess.file_exists(_path(theirs)), 60.0):
		_fail("the other copy never finished its checks")
	return _done("")


func _path(file: String) -> String:
	return share.path_join(file)


func _write(file: String, text: String) -> void:
	var f := FileAccess.open(_path(file), FileAccess.WRITE)
	if f == null:
		_fail("cannot write %s" % _path(file))
		return
	f.store_string(text)
	f.close()


## The status line under the tabs, as the screen shows it.
func _status(lobby: Node) -> String:
	var l := (lobby.get("friends") as LobbyFriends).get("_net_status") as Label
	return l.text if l else ""


func _find(lobby: Node, node_name: String) -> Node:
	var m: Node = (lobby.get("dialogs") as LobbyDialogs).modal
	return m.find_child(node_name, true, false) if m and is_instance_valid(m) else null


func _press(lobby: Node, node_name: String) -> bool:
	var b := _find(lobby, node_name) as BaseButton
	if b == null:
		return false
	b.pressed.emit()
	await at.wait(0.3)
	return true


func _type_code(lobby: Node, code: String) -> bool:
	var le := _find(lobby, "LanCodeField") as LineEdit
	if le == null:
		return false
	le.text = code
	le.text_changed.emit(code)
	return await _press(lobby, "LanConnect")


func _until(cond: Callable, timeout: float) -> bool:
	var t := 0.0
	while not cond.call() and t < timeout:
		await at.wait(0.25)
		t += 0.25
	return cond.call()


func _fail(what: String) -> void:
	bad += 1
	at.log_line("FAIL " + what)


func _done(error: String) -> int:
	if error != "":
		_fail(error)
	at.log_line("LAN CHECK DONE bad=%d" % bad)
	return bad


## The other phone takes only real hits (one bullet of the round's gun at most, at most as fast
## as it fires), so the host lands real headshots until the remote player goes down.
func _shoot_down(match_arena: Node, shooter: Fighter, target: Fighter) -> void:
	var d: Dictionary = Weapons.DEFS[String(match_arena.call("_round_gun"))]
	var hit := float(d.damage) * float(d.head_mult) * Weapons.pen_mult(d, "head")
	for _i in 20:
		if not target.alive:
			return
		target.take_damage(hit, "head", shooter, shooter.global_position)
		await at.wait(maxf(float(d.interval), 0.12))
