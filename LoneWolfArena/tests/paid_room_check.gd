extends Node
## The PAID GUARD's bind end to end (G1): a PAID CUSTOM room between two copies of the game over
## tests/mqtt_mock.gd (tools/qa/run_checks.sh's step "paid_room"), the game's server a fake on
## each copy (ServerApi.transport answers here: nothing leaves the machine and no coin is real).
## tests/paid_guard_unit.gd builds the room's Cloud state by hand; here the lobby's and Cloud's own
## flows build it, so a later change of theirs that leaves a paid match unbound fails this check
## (ServerApi.room_match_of reads Cloud's room, its player, the join's START and the session):
## - the host (LW_NET_ROLE=host) makes the room on CREATE PAID's page: /v1/t/create, then the room
##   opens with that challenge's tid;
## - the player (LW_NET_ROLE=guest) finds it on PAID CUSTOM's list (the host's room card on the
##   relay, the fake server's /v1/t/open), taps JOIN, says yes to the fee question
##   (/v1/t/<tid>/join) and is let into the room;
## - the host taps START on the room's page: /v1/t/<tid>/start with both players, then the room's
##   start. On both copies the match that starts is the challenge's (ServerApi.bind_match from
##   LobbyFriends._on_net_session): bound and started in the lobby, before the match loads;
## - each copy's challenge holds its real side in the room (HOST_SIDE: the host BLUE, the player
##   ORANGE), the side the host's /start roster gives the server; not only the side the copy
##   believes it has (its /result's win_team and the results' line are worked out from that);
## - the room's rules reach each copy's match: its one gun (the environment sets no gun) and its one
##   round (the steps set LW_ROUNDS_TO_WIN=2, so the room's number is not the environment's);
## - the match is played (the host wins): on each copy at least one /beat, the prize banner,
##   exactly one /result naming the host's side the winner, the results' outcome line (the host
##   +20 DIAMONDS WON, the player ENTRY LOST);
## - back in the lobby the played challenge is forgotten: nothing holds a bot or LAN match.
## LW_PAID_SIZE=2 (the step "paid_duo"): the same with a DUO room, the host BLUE and the player
## ORANGE. Its START is the room's all-human DUO (Cloud.session_multi: the room's players only, no
## bots, here one a side), so room_match_of reads the other half of its rules: the host's side the
## match it leads from the room (session_host_id), the player's the leader's "gstart" that marked
## its join started. The player goes down in the zone: the host's side wins.
## Prints "PAID ROOM CHECK DONE bad=N".

const TID := "PAIDROOMCHECK0001"
const FEE := 10
const COINS := 100
## The room's rules: one round, one gun for the whole match (no pick panel), a name.
const RULES := {"rounds": 1, "gun": "fixed", "gun_id": "sniper"}
const ROOM_NAME := "PAID CHECK"
## The sides in the host's room: its host on BLUE, the player who joins on ORANGE (a SOLO room's
## guest; a DUO room's player, by NetGroup.room_side). The host's /start roster says so to the server.
const HOST_SIDE := 0

var bad := 0
var at: Node
var is_host := false
var size := 1                    # the room's team size (LW_PAID_SIZE: 1 SOLO, 2 DUO)
var other := ""                  # the other copy's player id
var _host_id := ""
var _code := ""                  # the room's ID (the player learns it from the host's room card)
var _coins := COINS
var _reqs: Array = []            # the fake server's requests here: {method, path, body}
var _cloud: Cloud
var _bound_in := ""              # the scene the challenge was bound in ("" while it is not)
var _bound_team := -1            # the challenge's side then (0 BLUE, 1 ORANGE)
var _room_side := -1             # this copy's side in the room's group, the last seen up to the bind
var _watch := false
var _banner_seen := false
var _look_t := 0.0


func run(autotest: Node) -> int:
	at = autotest
	is_host = OS.get_environment("LW_NET_ROLE") == "host"
	size = 2 if OS.get_environment("LW_PAID_SIZE") == "2" else 1
	at.log_line("paid room check: %s, %s room" % ["host" if is_host else "player", "DUO" if size == 2 else "SOLO"])
	Server.transport = _fake
	Server.paid_changed.connect(_on_paid)
	Server.hello()
	var cloud := Game.cloud_service()
	_cloud = cloud
	cloud.start_lobby()
	if not await _until(func() -> bool: return cloud.status == "online" and not cloud.peers.is_empty(), 40.0):
		return _done("the other copy was never seen in the lobby")
	other = String(cloud.peers.keys()[0])
	_host_id = cloud.my_id if is_host else other
	if not await _until(func() -> bool:
			if not Server.hello_ok:
				Server.hello()                   # (once this phone's key is made; nothing while one is out)
			return Server.hello_ok and Server.coins == COINS and Server.closed_why("paid") == "", 30.0):
		return _done("the fake server's hello never came (coins %d, paid rooms \"%s\")" % [Server.coins, Server.closed_why("paid")])
	var lobby := get_tree().current_scene as Lobby
	if lobby == null:
		return _done("the check does not start in the lobby")
	if is_host:
		if not await _host_room(lobby, cloud):
			return _done("")
	elif not await _join_room(lobby, cloud):
		return _done("")
	# the room's START reached both: the match loads, the challenge bound to it in the lobby already
	_watch = true
	if not await _until(func() -> bool: return get_tree().current_scene != null and get_tree().current_scene.name == "Arena", 40.0):
		return _done("the room's match never loaded")
	var arena: Node = get_tree().current_scene
	at.log_line("bound in: %s; the challenge now: %s" % [_bound_in, str(Server.paid)])
	if _bound_in != "Lobby" or not bool(Server.paid.get("bound", false)) or not bool(Server.paid.get("started", false)) \
			or String(Server.paid.get("tid", "")) != TID or not Server.paid_match_now():
		_fail("the room's match is not the paid challenge's on this copy (bound in \"%s\": %s)" % [_bound_in, str(Server.paid)])
	# The side the challenge took is this copy's real side in the room, the one the host's /start
	# roster gave the server: not only the side this copy believes it has (its /result's win_team
	# and the results' line are worked out from that one).
	at.log_line("sides: this copy's challenge %d, the room's group %d, its real side %d; /start roster %s" % [_bound_team, _room_side,
		_my_side(), str(_start_roster())])
	if _bound_team != _my_side() or _room_side != _my_side():
		_fail("this copy's challenge took the side %d (the room's group said %d), its real side in the room is %d" % [_bound_team,
			_room_side, _my_side()])
	if is_host and not _roster_is_room():
		_fail("the host's /start roster does not give the room's real sides, the host %d and the player %d (%s)" % [HOST_SIDE,
			1 - HOST_SIDE, str(_start_roster())])
	if (arena is TeamArenaNet) != (size > 1) or cloud.session_multi != (size > 1):
		_fail("the room's match is not its size's (team arena %s, all-human session %s)" % [arena is TeamArenaNet, cloud.session_multi])
	# The room's rules reached this copy's match: nothing else sets its one gun, and its one round is
	# not the environment's (the steps set LW_ROUNDS_TO_WIN=2).
	var kept := RoomRules.sanitize(Game.room_rules)
	var rules := arena.get("rules") as RoomRules
	if String(kept.gun) != String(RULES.gun) or String(kept.gun_id) != String(RULES.gun_id) or int(kept.rounds) != int(RULES.rounds) \
			or rules == null or not rules.custom or rules.forced_gun(0) != String(RULES.gun_id) \
			or int(arena.get("rounds_to_win")) != int(RULES.rounds):
		_fail("the paid room's rules did not reach this copy's match (Game.room_rules %s, the match's custom %s, rounds to win %d)" % [
			str(Game.room_rules), rules != null and rules.custom, int(arena.get("rounds_to_win"))])
	await at.wait_for_phase(arena, 1, 60.0)
	if not is_instance_valid(arena) or arena.get("phase") != 1:
		return _done("the room's match never reached its fight")
	var me_f := arena.get("player") as Fighter
	var gun := String(arena.call("_round_gun"))
	var held := String((me_f.weapons[0] as WeaponState).id) if me_f != null and not me_f.weapons.is_empty() else ""
	if gun != String(RULES.gun_id) or held != String(RULES.gun_id):
		_fail("the paid room's one gun is not this copy's fight (the round's gun %s, this player's %s)" % [gun, held])
	await at.wait(1.5)
	if arena is TeamArenaNet:
		await _team_fight(arena as TeamArenaNet)
	elif is_host:
		await _shoot_down(arena, arena.get("player") as Fighter, arena.get("bot") as Fighter)
	if not await _until(func() -> bool: return is_instance_valid(arena) and bool(arena.get("_result_shown")), 40.0):
		return _done("the room's match did not end")
	var me_won: bool = arena.get("_winner") == arena.get("player")
	if me_won != is_host:
		_fail("the host should win the room's match (this copy %s)" % ("won" if me_won else "lost"))
	await _results()
	_watch = false
	await _back_in_lobby()
	await at.wait(5.0)               # (the other copy finishes its own checks)
	return _done("")


## The host: CREATE PAID (the room's draft: SOLO or DUO, the fee, its rules), the room open with
## the challenge's tid, the player in (a DUO room's: on ORANGE), then START on the room's page.
func _host_room(lobby: Lobby, cloud: Cloud) -> bool:
	var lf := lobby.friends
	lf.room_draft.size = size
	lf.room_draft.fee = FEE
	lf.room_draft.name = ROOM_NAME
	lf.room_draft.rules = RoomRules.classic(size).merged(RULES, true)
	lf.create_page(true)
	await at.wait(0.8)
	var make := lobby.dialogs.modal.find_child("RoomCreate", true, false) as Button if lobby.dialogs.modal else null
	if make == null or not bool(lf.room_draft.get("paid", false)) or int(lf.room_draft.fee) != FEE:
		_fail("CREATE PAID's page with the fee %d did not open (%s)" % [FEE, str(lf.room_draft)])
		return false
	make.pressed.emit()
	if not await _until(func() -> bool: return cloud.room_code != "" and cloud.room_tid == TID, 20.0):
		_fail("the paid room did not open with its challenge (room \"%s\", tid \"%s\")" % [cloud.room_code, cloud.room_tid])
		return false
	_code = cloud.room_code
	if Server.room_paid(cloud).is_empty() or String(Server.paid.get("role", "")) != "host" or _count("/v1/t/create") != 1:
		_fail("the host's challenge is not its room's before START (%s)" % str(Server.paid))
	at.log_line("paid room %s open with challenge %s" % [_code, cloud.room_tid])
	if not await _until(func() -> bool: return _side_of(cloud, other) >= 0 if size > 1 else String(cloud.room_guest.get("id", "")) == other, 60.0):
		_fail("the player never came into the paid room (%s, %s)" % [str(cloud.room_guest), str(cloud.group_members())])
		return false
	if size > 1:
		at.log_line("DUO room's sides: the host %d, the player %d" % [_side_of(cloud, cloud.my_id), _side_of(cloud, other)])
		if _side_of(cloud, cloud.my_id) != 0 or _side_of(cloud, other) != 1:
			_fail("the player did not come into the DUO room on ORANGE, the host on BLUE")
	await at.wait(1.0)
	var start: Array = [null]
	if not await _until(func() -> bool:
			var m := lobby.dialogs.modal
			start[0] = m.find_child("RoomStart", true, false) as Button if m else null
			if start[0] == null and m == null:
				lf.open("room")
			return start[0] != null and not (start[0] as Button).disabled, 20.0):
		_fail("the paid room's START never became ready")
		return false
	if not RoomPage.paid_start_first(cloud):
		_fail("START in the paid room would not send the challenge's START first")
	at.log_line("START in the paid room (%d places taken)" % cloud.group_members().size())
	(start[0] as Button).pressed.emit()
	return true


## The player: PAID CUSTOM's list, the host's room's JOIN, the fee question's yes, then in.
func _join_room(lobby: Lobby, cloud: Cloud) -> bool:
	var lf := lobby.friends
	var hub := NetRooms.hub()
	cloud.start_rooms("paid_check")
	lf.rooms_paid = true
	lf.open("rooms")
	if not await _until(func() -> bool: return String(hub.card_of(other).get("code", "")) != "", 60.0):
		_fail("the host's paid room never came on the relay's room list")
		return false
	_code = String(hub.card_of(other).code)
	var card := hub.card_of(other)
	at.log_line("the host's room card: ID %s, \"%s\", %s, %d / %d" % [_code, String(card.get("name", "")), String(card.get("rules", "")),
		int(card.get("filled", 0)), int(card.get("total", 0))])
	var join: Array = [null]
	var asked := [0.0]
	if not await _until(func() -> bool:
			var m := lobby.dialogs.modal
			join[0] = m.find_child("PaidJoin_" + _code, true, false) as Button if m else null
			if join[0] == null and Time.get_ticks_msec() - asked[0] > 2000.0:
				asked[0] = float(Time.get_ticks_msec())
				Server.fetch_open(true)                 # (as REFRESH does)
			return join[0] != null, 30.0):
		_fail("the paid room's row never showed on PAID CUSTOM (%s)" % str(Server.open_list))
		return false
	(join[0] as Button).pressed.emit()
	await at.wait(0.6)
	var yes := lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Button if lobby.dialogs.modal else null
	if yes == null or lobby.dialogs.modal.find_child("FeeHead", true, false) == null:
		_fail("JOIN on a paid room did not ask about its entry fee first")
		return false
	if _count("/join") != 0:
		_fail("the entry fee went before the player said yes")
	yes.pressed.emit()
	if not await _until(func() -> bool: return cloud.join_state == "in", 40.0):
		_fail("the player was not let into the paid room (state \"%s\")" % cloud.join_state)
		return false
	cloud.stop_rooms("paid_check")
	if String(Server.paid.get("tid", "")) != TID or String(Server.paid.get("role", "")) != "player" or bool(Server.paid.get("started", false)) \
			or _count("/v1/t/%s/join" % TID) != 1:
		_fail("the player's challenge is not the room's before START (%s)" % str(Server.paid))
	at.log_line("in the paid room %s as its player" % _code)
	return true


## The results: one /result naming the host's real side the winner (on both copies: the player
## that lost names the other side), the outcome line; the beats.
func _results() -> void:
	var line: Array = [""]
	var want := "+%d DIAMONDS WON" % (2 * FEE) if is_host else "ENTRY LOST"
	await _until(func() -> bool:
		var s := get_tree().current_scene
		var l := s.find_child("PaidLine", true, false) as Label if s else null
		line[0] = l.text if l else ""
		return line[0] == want, 20.0)
	var scene := get_tree().current_scene
	var outcome: Node = scene.find_child("PaidOutcome", true, false) if scene else null
	await at.wait(2.0)                           # (nothing more may go)
	var beats := _count("/beat")
	var results := _reqs.filter(func(r: Dictionary) -> bool: return String(r.path) == "/v1/t/%s/result" % TID)
	at.log_line("requests: %s" % str(_reqs.map(func(r: Dictionary) -> String: return "%s %s" % [r.method, r.path])))
	at.log_line("paid room's match: /beat %d, /result %d, banner seen %s, outcome line \"%s\"" % [beats, results.size(), _banner_seen, line[0]])
	if beats < 1:
		_fail("the paid room's match sent no /beat from this copy")
	if results.size() != 1:
		_fail("the paid room's match should send exactly one /result from this copy (%d)" % results.size())
	else:
		var body: Variant = JSON.parse_string(String((results[0] as Dictionary).body))
		if not body is Dictionary or int((body as Dictionary).get("win_team", -2)) != HOST_SIDE or (body as Dictionary).get("cheat") != false:
			_fail("the /result does not name the host's side %d the winner (this copy's challenge on side %d, sent %s)" % [HOST_SIDE,
				_bound_team, str(body)])
	if not _banner_seen:
		_fail("the paid room's match never showed the prize banner")
	if outcome == null or line[0] != want:
		_fail("the results should show the outcome line \"%s\" (\"%s\")" % [want, line[0]])
	if _count("/start") != (1 if is_host else 0) or _count("/join") != (0 if is_host else 1) or _count("/v1/t/create") != (1 if is_host else 0):
		_fail("the challenge's calls did not go as the room's flow sends them")


## Back in the lobby the played challenge is forgotten: a bot or LAN match may start again.
func _back_in_lobby() -> void:
	Game.goto_lobby()
	if not await _until(func() -> bool: return get_tree().current_scene is Lobby and Server.paid.is_empty(), 20.0):
		_fail("the played challenge was not forgotten back in the lobby (%s)" % str(Server.paid))
	elif Server.local_match_why() != "":
		_fail("back in the lobby a bot or LAN match is still held (%s)" % Server.local_match_why())


func _on_paid() -> void:
	if _bound_in == "" and bool(Server.paid.get("bound", false)):
		var scene := get_tree().current_scene
		_bound_in = String(scene.name) if scene else "(none)"
		_bound_team = int(Server.paid.get("team", -1))
		_see_room_side()                 # (the bind comes before the room closes for its match)


func _process(delta: float) -> void:
	if _bound_in == "":
		_see_room_side()
	if not _watch or _banner_seen:
		return
	_look_t -= delta
	if _look_t > 0.0:
		return
	_look_t = 0.25
	var scene := get_tree().current_scene
	var banner := scene.find_child("PrizeBanner", true, false) as PrizeBanner if scene else null
	if banner != null and banner.is_visible_in_tree():
		_banner_seen = true


## The fake game server: each request kept, then answered a moment later (as HTTP is).
func _fake(req: Dictionary, done: Callable) -> void:
	var path := String(req.get("path", "")).trim_prefix(ServerApi.base_path())
	_reqs.append({"method": String(req.get("method", "")), "path": path, "body": String(req.get("body", ""))})
	var a := _answer(path)
	done.call_deferred(int(a[0]), JSON.stringify(a[1]))


func _answer(path: String) -> Array:
	var me := Game.cloud_service().my_id
	var t := "/v1/t/" + TID
	if path == ServerApi.HELLO_PATH:
		return [200, {"ok": true, "id": me, "coins": _coins, "fresh": false, "recovery": "", "daily": 0}]
	if path.begins_with("/v1/lobby"):
		return [200, {"ok": true, "coins": _coins, "active": String(Server.paid.get("tid", "")), "invites": []}]
	if path == ServerApi.STATUS_PATH:
		return [200, {"ok": true, "v": 1, "test_mode": true, "cfg": {"fees": ServerApi.FEES}}]
	if path.begins_with("/v1/t/open"):
		return [200, {"ok": true, "list": [] if is_host or _code == "" else [_card()]}]
	if path == "/v1/t/create" and is_host:
		_coins -= FEE
		return [200, {"ok": true, "tid": TID, "coins": _coins}]
	if path == t + "/join" and not is_host:
		_coins -= FEE
		return [200, {"ok": true, "coins": _coins}]
	if path == t + "/start" and is_host:
		return [200, {"ok": true, "pot": 2 * FEE, "coins": _coins}]
	if path == t + "/beat":
		return [200, {"ok": true, "state": "started"}]
	if path == t + "/result":
		if is_host:
			_coins += 2 * FEE
		return [200, {"ok": true, "settled": true, "coins": _coins, "outcome": _outcome()}]
	if path == t:
		return [200, {"ok": true, "t": {"state": "done", "outcome": _outcome()}, "players": [],
			"me": {"st": "won" if is_host else "lost", "team": _my_side(), "prize": 2 * FEE if is_host else 0}}]
	return [0, {}]                               # (anything else: no answer, a server out of reach)


## The host's paid room as the server lists it (one place paid: the host's).
func _card() -> Dictionary:
	return {"tid": TID, "host": _host_id, "host_name": "HOST", "name": ROOM_NAME, "code": _code, "fee": FEE, "size": size,
		"total": 2 * size, "paid": 1, "pw": false, "created": Cloud.unix_ms(), "rules": ""}


## The server's decision as the real one makes it from the roster's sides: the host's side won.
func _outcome() -> Dictionary:
	return {"win_team": HOST_SIDE, "prize_each": 2 * FEE, "winners": [_host_id], "why": "votes"}


## This copy's real side in the room (HOST_SIDE: the host BLUE, the player ORANGE).
func _my_side() -> int:
	return HOST_SIDE if is_host else 1 - HOST_SIDE


## Notes this copy's side in the room's group while the room is up (the last seen before the bind).
func _see_room_side() -> void:
	if _cloud != null and is_instance_valid(_cloud):
		var side := _side_of(_cloud, _cloud.my_id)
		if side >= 0:
			_room_side = side


## The roster of the host's /start as the fake server got it ([] when none went).
func _start_roster() -> Array:
	for r: Dictionary in _reqs:
		if String(r.path) == "/v1/t/%s/start" % TID:
			var body: Variant = JSON.parse_string(String(r.body))
			if body is Dictionary and (body as Dictionary).get("roster") is Array:
				return (body as Dictionary).roster
	return []


## Whether the host's /start gave the server the room's real sides: the host on HOST_SIDE, the
## other copy on the other side, nobody else.
func _roster_is_room() -> bool:
	var want := {_host_id: HOST_SIDE, other: 1 - HOST_SIDE}
	var roster := _start_roster()
	if roster.size() != want.size():
		return false
	for e: Variant in roster:
		var id := String((e as Dictionary).get("id", "")) if e is Dictionary else ""
		if not want.has(id) or int((e as Dictionary).get("team", -1)) != int(want[id]):
			return false
		want.erase(id)
	return want.is_empty()


## The requests whose path ends with `tail`.
func _count(tail: String) -> int:
	return _reqs.filter(func(r: Dictionary) -> bool: return String(r.path).ends_with(tail)).size()


## The other copy takes only real hits (one bullet of the round's gun at most, at most as fast as
## it fires): headshots until the remote player goes down.
func _shoot_down(arena: Node, shooter: Fighter, target: Fighter) -> void:
	var d: Dictionary = Weapons.DEFS[String(arena.call("_round_gun"))]
	var hit := float(d.damage) * float(d.head_mult) * Weapons.pen_mult(d, "head")
	for _i in 30:
		if not is_instance_valid(target) or not target.alive:
			return
		target.take_damage(hit, "head", shooter, shooter.global_position)
		await at.wait(maxf(float(d.interval), 0.12))


## DUO: the room's all-human match holds its players only (TeamArena.link_roster: no bots), one a
## side here. The player goes down in the zone (as tests/team_direct_check.gd ends its match):
## ORANGE is out and the host's side wins the only round.
func _team_fight(arena: TeamArenaNet) -> void:
	if arena.slots.size() != 2 or arena.members(0).size() != 1 or arena.members(1).size() != 1:
		_fail("the DUO room's match is not its two players, one a side (%d fighters)" % arena.slots.size())
	if is_host:
		return
	var me: Fighter = arena.player
	var n := 0
	while me.alive and n < 20:
		n += 1
		me.take_damage(100.0, "body", null, me.global_position, "zone")
		await at.wait(0.2)


## The side (0 BLUE, 1 ORANGE) of the member `id` in the room's group, -1 when it is not in it.
func _side_of(cloud: Cloud, id: String) -> int:
	for m: Dictionary in cloud.group_members():
		if String(m.id) == id:
			return int(m.team)
	return -1


## Waits (game time) until cond() is true or `seconds` pass; returns whether it came true.
func _until(cond: Callable, seconds: float) -> bool:
	var waited := 0.0
	while not cond.call() and waited < seconds:
		await at.wait(0.25)
		waited += 0.25
	return cond.call()


func _fail(what: String) -> void:
	bad += 1
	at.log_line("FAIL " + what)


func _done(error: String) -> int:
	if error != "":
		_fail(error)
	_watch = false
	Server.transport = Callable()
	at.log_line("PAID ROOM CHECK DONE bad=%d" % bad)
	return bad
