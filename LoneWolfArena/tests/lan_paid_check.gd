extends "res://tests/lan_check.gd"
## The PAID GUARD (G1) under PLAY WITHOUT INTERNET: tools/qa/run_checks.sh's step "lan_paid" plays
## tests/lan_check.gd's two-copy LAN match with LW_PAID_PROBE=1 (without it this is lan_check.gd).
## The game's server is a recorder on each copy (ServerApi.transport: nothing leaves the machine,
## and no coin is real); its calls are signed by a Cloud of the probe's own (ServerApi.identity, a
## key made here) whose paid room stays open as far as the game knows, so nothing forgets the
## challenge while the match runs (ServerApi._forget_unplayed) and the guard itself is what is
## tested. On each copy:
## - first, the lobby's refusals: seated in a paid room before its START, and with its START gone
##   and its match never started (BUG 3.3), a match against the bot does not load (Lobby.load_match:
##   the notice says why), PLAY WITHOUT INTERNET's HOST and JOIN do nothing but say why, and the
##   tab's status line says YOU ARE IN A PAID ROOM before the START (ServerApi.local_match_why);
## - then, once the LAN session is up, the copy holds a paid challenge the way a room's START leaves
##   it when the server took it and the room's start was then refused: started, its first /beat
##   due, bound to no match. Through the whole match and its results: no /beat and no /result reach
##   the recorder, no prize banner shows, no outcome line, the challenge is never reported nor
##   bound, and it is held to the end (the guard was there to be passed); a control call made at
##   the end does reach the recorder.
## Prints "PAID PROBE DONE bad=N" after lan_check.gd's "LAN CHECK DONE bad=N"; returns the failures
## of both.

const PROBE_TID := "LANPAIDPROBE0001"

var _paths: Array[String] = []
var _probe_on := false
var _banner_seen := false
var _dropped := false             # the challenge went from Server.paid while the match ran
var _look_t := 0.0
var _relay: Cloud                 # the server calls' signer during the probe, its paid room open
var _kept_identity: Cloud


func run(autotest: Node) -> int:
	if OS.get_environment("LW_PAID_PROBE") != "1":
		return await super.run(autotest)
	at = autotest
	Server.transport = _record
	_kept_identity = Server.identity
	_relay = Cloud.new()
	_relay._use_key(Crypto.new().generate_rsa(1024))
	_relay.room_tid = PROBE_TID
	Server.identity = _relay
	await _refusals(get_tree().current_scene)
	Server.paid = {}
	Game.lan_service().session_started.connect(_probe, CONNECT_DEFERRED | CONNECT_ONE_SHOT)
	var lan_bad: int = await super.run(autotest)
	_probe_on = false
	var beats := _paths.filter(func(p: String) -> bool: return p.ends_with("/beat")).size()
	var results := _paths.filter(func(p: String) -> bool: return p.ends_with("/result")).size()
	at.log_line("PAID PROBE: the LAN match's own failures %d; %d requests recorded, /beat %d, /result %d, banner seen %s"
		% [lan_bad, _paths.size(), beats, results, _banner_seen])
	if beats > 0 or results > 0:
		_fail("a PLAY WITHOUT INTERNET match sent the paid challenge's /beat or /result")
	if _banner_seen:
		_fail("a PLAY WITHOUT INTERNET match showed the prize banner")
	var scene := get_tree().current_scene
	if scene != null and scene.find_child("PaidOutcome", true, false) != null:
		_fail("the results of a PLAY WITHOUT INTERNET match show a paid outcome line")
	if String(Server.paid.get("tid", "")) != PROBE_TID:
		_fail("the paid challenge never came in, or it was not held to the end (%s)" % str(Server.paid))
	elif _dropped or bool(Server.paid.get("reported", false)) or bool(Server.paid.get("bound", false)):
		_fail("the paid challenge was dropped, reported or bound during the match (%s)" % str(Server.paid))
	var before := _paths.size()
	Server.request("GET", "/v1/t/%s" % PROBE_TID, null)
	if _paths.size() != before + 1 or not _paths[-1].ends_with("/v1/t/%s" % PROBE_TID):
		_fail("a control call never reached the recorder (the probe would prove nothing)")
	Server.paid = {}
	Server.identity = _kept_identity
	Server.transport = Callable()
	_relay.free()
	at.log_line("PAID PROBE DONE bad=%d" % bad)
	return bad


func _record(req: Dictionary, done: Callable) -> void:
	_paths.append(String(req.get("path", "")))
	done.call(0, "")                     # (no answer: as if the server were out of reach)


## The probe's challenge: the host's of the room `_relay` keeps open, before its START
## (`started` false: this phone seated in that paid room) or with its START taken by the server
## and its match never started (as ServerApi._mark_started leaves it: started now, from this
## scene, its first /beat due).
func _hold(started: bool) -> void:
	var scene := get_tree().current_scene
	Server.paid = {"tid": PROBE_TID, "fee": 10, "code": "135790", "host": _relay.my_id, "role": "host", "size": 1,
		"name": "PAID PROBE", "public": false, "team": 0, "players": 2, "started": started}
	if started:
		Server.paid.started_ms = Time.get_ticks_msec()
		Server.paid.lobby = scene.get_instance_id() if scene else 0
		Server._beat_t = 0.0
	Server.paid_changed.emit()


## Before the LAN match: what a paid challenge held here refuses, and the reason each time.
func _refusals(lobby: Node) -> void:
	var lob := lobby as Lobby
	if lob == null:
		_fail("the probe does not start in the lobby")
		return
	for started: bool in [false, true]:
		var why := ServerApi.PAID_WAIT_TEXT if started else ServerApi.PAID_ROOM_TEXT
		_hold(started)
		lob.load_match()
		await at.wait(0.5)
		var said := _find(lobby, "NoticeText") as Label
		if get_tree().current_scene != lobby or lob.start_btn.disabled or said == null or said.text != why:
			_fail("a match against the bot loaded, or the notice did not say why (%s): %s" % ["START gone" if started else "before START",
				said.text if said else "no notice"])
		lob.dialogs.close_modal()
		await at.wait(0.3)
	var friends: LobbyFriends = lob.get("friends")
	friends.open("local")
	await at.wait(0.3)
	_hold(false)
	friends.lan.note = ""
	if friends.lan.status_text() != ServerApi.PAID_ROOM_TEXT:
		_fail("PLAY WITHOUT INTERNET does not say YOU ARE IN A PAID ROOM before its START (%s)" % friends.lan.status_text())
	for started: bool in [false, true]:
		_hold(started)
		for button: String in ["LanHost", "LanJoin"]:
			friends.lan.note = ""
			if not await _press(lobby, button):
				_fail("no %s button in PLAY WITHOUT INTERNET" % button)
				continue
			var why := ServerApi.PAID_WAIT_TEXT if started else ServerApi.PAID_ROOM_TEXT
			if Game.lan_service().role != "" or friends.lan.note != why:
				_fail("%s went on while a paid challenge holds this phone (role '%s', note '%s')" % [button, Game.lan_service().role,
					friends.lan.note])
				Game.lan_service().stop()
	friends.lan.note = ""
	Server.paid = {}
	lob.dialogs.close_modal()
	await at.wait(0.3)
	at.log_line("PAID PROBE: the lobby's refusals checked (bad so far %d)" % bad)


## Deferred: after the lobby's own handler took the session (LobbyLan._on_session) and its match
## loads: from now on the challenge is held (its START gone, its match never started).
func _probe(_host: bool) -> void:
	_hold(true)
	_probe_on = true
	at.log_line("PAID PROBE: a started paid challenge held from the LAN session's start")


func _process(delta: float) -> void:
	if not _probe_on:
		return
	if String(Server.paid.get("tid", "")) != PROBE_TID:
		_dropped = true
	_look_t -= delta
	if _look_t > 0.0 or _banner_seen:
		return
	_look_t = 0.25
	var scene := get_tree().current_scene
	var banner: PrizeBanner = null
	if scene != null:
		banner = scene.find_child("PrizeBanner", true, false) as PrizeBanner
	if banner != null and banner.is_visible_in_tree():
		_banner_seen = true
