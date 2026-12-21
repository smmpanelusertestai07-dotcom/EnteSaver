extends RefCounted
## Unit tests of the PAID GUARD (G1, run from tests/run_tests.gd): a paid challenge's /beat, its
## /result, its prize banner and its outcome line belong to the match of its own room alone, never
## to a match against bots or PLAY WITHOUT INTERNET (scripts/server_api.gd: bind_match,
## room_match_of, paid_match_now, local_match_why, room_paid_again, _forget_unplayed; the results
## screen's paid_result, the prize banner, the room page's START). No network: a recorder answers
## every request at once and keeps its path. No coin is real: the challenges are made up here.
## - a START the server took whose match never started (the room's start refused): a PLAY WITHOUT
##   INTERNET result, a bot result, a relay match of anything else send no /result and no /beat;
## - the room's own relay match binds it (the host's SOLO 1 vs 1 against the room's player, its
##   DUO / SQUAD, a player's match that the room's START started): one /beat at once, one /result;
## - the three cases the critic added: (a) /start answered, the room's start refused, START tapped
##   again: /start goes again and the match that starts is bound; (b) a relay match while the room
##   holds another challenge (or none): not bound, no /result; (c) after a refused start, START is
##   enabled again (RoomPage.start_back) and goes to the server again first (paid_start_first);
## - a friend's challenge taken while seated in the paid room, or a session that is not the room's
##   START, is not the challenge's;
## - a START whose match never started is forgotten once its room is gone (nothing sent: the server
##   gives every fee back by itself), kept while the room is open or a match runs;
## - local_match_why: in a paid room before START, or its START gone and its result due;
## - the regression through the real results screen and prize banner (the autoload Server):
##   a local or bot result sends no /result while a paid challenge started; the room's own match does.
## The Cloud states here are built by hand (_host_room, _room_match_starts); the same bind through
## the lobby's and Cloud's own flows, two copies over the mock relay, is tests/paid_room_check.gd
## (tools/qa/run_checks.sh's steps "paid_room", and "paid_duo" for a DUO room).

var t: Node
var sent: Array = []           # the recorder's requests: {method, path, body}
var answers: Array = []        # [code, Dictionary] for the next requests, in order (none left: no answer)
var key: CryptoKey
var _game: Array = []          # Game.online / Game.session before a test set them (_game_back)

const TID := "G1TID0123456789AB"
const OTHER_TID := "G1OTHER0123456789"
const CODE := "246802"
const GUEST := "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"
const FRIEND := "cccccccccccccccccccccccccccccccc"


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me.key = Crypto.new().generate_rsa(1024)
	me._static_rules()
	me._unbound_local()
	me._unbound_bot()
	me._bound_relay()
	me._start_again()
	me._other_room()
	me._start_back()
	me._not_room_start()
	me._player_bind()
	me._team_bind()
	me._forget()
	me._why()
	me._results_regression()
	me._banner()
	me._game_back()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, "paid guard: " + what)


func _record(req: Dictionary, done: Callable) -> void:
	sent.append({"method": String(req.get("method", "")), "path": String(req.get("path", "")), "body": String(req.get("body", ""))})
	if answers.is_empty():
		done.call(0, "")
		return
	var a: Array = answers.pop_front()
	done.call(int(a[0]), JSON.stringify(a[1]))


## The paths sent so far that end with `tail` ("/beat", "/result", "/start").
func _sent(tail: String) -> int:
	return sent.filter(func(r: Dictionary) -> bool: return String(r.path).ends_with(tail)).size()


## A fresh client on the recorder, signing with `cloud`.
func _api(cloud: Cloud) -> ServerApi:
	var api := ServerApi.new()
	api.transport = _record
	api.identity = cloud
	api._cfg_t = 1.0e9
	sent.clear()
	answers.clear()
	return api


## A Cloud (this phone, with a key) hosting the SOLO room CODE whose challenge is `tid`, the player
## GUEST joined with its password: its START can go (RoomPage.status ok).
func _host_room(tid: String) -> Cloud:
	var c := Cloud.new()
	c._use_key(key)
	c._grp = {"gid": "g1"}
	c.group = {"room": CODE, "leader": c.my_id, "size": 1, "status": "",
		"members": [{"id": c.my_id, "name": "HOST", "team": 0, "slot": 0}, {"id": GUEST, "name": "GUEST", "team": 1, "slot": 1}]}
	c.room_code = CODE
	c.room_tid = tid
	c.room_guest = {"id": GUEST, "name": "GUEST"}
	c.status = "online"
	return c


## The host's challenge of that room before its START.
static func _host_paid(tid: String) -> Dictionary:
	return {"tid": tid, "fee": 10, "code": CODE, "host": "", "role": "host", "size": 1, "name": "PAID", "public": false, "started": false}


## The room's START starts its match here: the SOLO 1 vs 1 this phone hosts against the room's
## player (Cloud.start_room_match: is_host, the opponent the room's guest).
static func _room_match_starts(c: Cloud) -> void:
	c.in_session = true
	c.is_host = true
	c.opponent = {"id": GUEST, "name": "GUEST", "bundle": "default"}


## Game.online / Game.session as a match sets them (`session` null: a match against the bot).
func _game_on(online: bool, session: Cloud) -> void:
	if _game.is_empty():
		_game = [Game.online, Game.session]
	Game.online = online
	Game.session = session


func _game_back() -> void:
	if not _game.is_empty():
		Game.online = bool(_game[0])
		Game.session = _game[1]
		_game = []


func _static_rules() -> void:
	var c := Cloud.new()
	var lan := Lan.new()
	var p := {"tid": TID, "role": "host", "started": true, "bound": true}
	_check(ServerApi.match_is_paid(p, true, c, c), "a bound, started challenge over the relay's session is the match's")
	_check(not ServerApi.match_is_paid(p, false, c, c), "... not with Game.online off (a match against the bot)")
	_check(not ServerApi.match_is_paid(p, true, lan, c) and not ServerApi.match_is_paid(p, true, lan, lan),
		"... never over PLAY WITHOUT INTERNET (a Lan session), whatever the relay")
	_check(not ServerApi.match_is_paid(p, true, null, c) and not ServerApi.match_is_paid(p, true, c, null),
		"... not without a session or a relay")
	_check(not ServerApi.match_is_paid(p.merged({"bound": false}, true), true, c, c) and not ServerApi.match_is_paid(p.merged({"started": false}, true), true, c, c)
		and not ServerApi.match_is_paid({}, true, c, c), "... not unbound (a START that went alone), not before START, not without a challenge")
	c.free()
	lan.free()


## The bug (BUG 3.3): /start answered, the room's start refused, and then a PLAY WITHOUT INTERNET
## match: its beats and its result never reach the server.
func _unbound_local() -> void:
	var c := _host_room(TID)
	var api := _api(c)
	api.paid = _host_paid(TID)
	answers = [[200, {"ok": true, "pot": 20, "coins": 90}]]
	api.start_challenge([{"id": c.my_id, "team": 0}, {"id": GUEST, "team": 1}])
	_check(_sent("/start") == 1 and bool(api.paid.started) and not bool(api.paid.get("bound", false)) and api.result_due(),
		"the server took START: the challenge started, bound to no match yet")
	var lan := Lan.new()
	_game_on(true, lan)
	sent.clear()
	api._beat_t = 0.0
	for _i in 3:
		api._beat(ServerApi.BEAT_S)
	var lines := []
	api.report_result(0, false, func(x: String) -> void: lines.append(x))
	_check(_sent("/beat") == 0 and _sent("/result") == 0 and lines.is_empty() and not bool(api.paid.get("reported", false)),
		"a PLAY WITHOUT INTERNET match with that challenge started: no /beat, no /result, no outcome line")
	_check(not api.paid_match_now(), "... it is not the challenge's match")
	api.bind_match(lan)
	_check(not bool(api.paid.get("bound", false)), "... and a LAN session never binds it")
	_game_back()
	lan.free()
	api.free()
	c.free()


## The same with a match against the bot (Game.online off).
func _unbound_bot() -> void:
	var c := _host_room(TID)
	var api := _api(c)
	api.paid = _host_paid(TID).merged({"started": true, "started_ms": Time.get_ticks_msec()}, true)
	_game_on(false, null)
	api._beat_t = 0.0
	for _i in 3:
		api._beat(ServerApi.BEAT_S)
	var lines := []
	api.report_result(1, false, func(x: String) -> void: lines.append(x))
	_check(sent.is_empty() and lines.is_empty() and api.result_due(), "a match against the bot with a paid challenge started: nothing sent, nothing shown")
	_game_on(false, c)
	api.report_result(1, false, func(x: String) -> void: lines.append(x))
	_check(sent.is_empty(), "... also when the relay's session object is still Game.session")
	_game_back()
	api.free()
	c.free()


## The room's own relay match: bound as it starts; one /beat at once, then every BEAT_S; one /result.
func _bound_relay() -> void:
	var c := _host_room(TID)
	var api := _api(c)
	api.paid = _host_paid(TID)
	answers = [[200, {"ok": true, "pot": 20, "coins": 90}]]
	api.start_challenge([{"id": c.my_id, "team": 0}, {"id": GUEST, "team": 1}])
	_room_match_starts(c)
	api.match_starting(c)
	_check(bool(api.paid.get("bound", false)) and bool(api.paid.started), "the room's START started its 1 vs 1 here: the challenge is bound to it")
	_check(not api.bind_match(c), "... once (a second bind does nothing)")
	_game_on(true, c)
	_check(api.paid_match_now(), "... and it is the match on now (Game.online, the relay's session)")
	sent.clear()
	answers = [[200, {"ok": true, "state": "started"}], [200, {"ok": true, "state": "started"}]]
	api._beat(0.05)
	_check(_sent("/beat") == 1, "its first /beat at once (in the match well before NOSTART)")
	api._beat(1.0)
	_check(_sent("/beat") == 1, "... the next one BEAT_S later")
	api._beat(ServerApi.BEAT_S)
	_check(_sent("/beat") == 2 and String(sent[0].path).ends_with("/v1/t/%s/beat" % TID), "... every BEAT_S while it runs")
	sent.clear()
	var lines := []
	api.report_result(0, false, func(x: String) -> void: lines.append(x))
	api.report_result(0, false, func(x: String) -> void: lines.append(x))
	_check(_sent("/result") == 1 and bool(api.paid.reported) and not lines.is_empty() and lines[0] == ServerApi.WAITING_LINE,
		"the bound relay match reports its end: exactly one /result")
	_game_back()
	api.free()
	c.free()


## Critic (a): /start answered, the room's start refused, START tapped again: /start goes again (the
## server answers the same players again and takes nothing twice) and the match that starts then is
## bound, although the challenge was started already.
func _start_again() -> void:
	var c := _host_room(TID)
	var api := _api(c)
	api.paid = _host_paid(TID)
	_check(api.room_paid(c) == api.paid and api.room_paid_again(c).is_empty(), "before START: the room's paid challenge, START's first go")
	answers = [[200, {"ok": true, "pot": 20, "coins": 90}]]
	api.start_challenge([{"id": c.my_id, "team": 0}, {"id": GUEST, "team": 1}])
	# (the room's start is refused here: no session starts)
	for _i in 3:
		api.follow_paid()
	_check(not api.paid.is_empty() and api.room_paid(c).is_empty() and api.room_paid_again(c) == api.paid,
		"the room's start refused: the challenge stays while its room is open, and START goes to the server again")
	answers = [[200, {"ok": true, "pot": 20, "coins": 90}]]
	var got := []
	api.start_challenge([{"id": c.my_id, "team": 0}, {"id": GUEST, "team": 1}], func(ok: bool, _d: Dictionary, _e: String) -> void: got.append(ok))
	_check(_sent("/start") == 2 and got == [true] and not bool(api.paid.get("bound", false)), "START again: /start sent again and answered")
	_room_match_starts(c)
	api.match_starting(c)
	_check(bool(api.paid.get("bound", false)) and api.room_paid_again(c).is_empty(), "the match that starts then is bound (the challenge had started already)")
	_game_on(true, c)
	sent.clear()
	api._beat(0.05)
	api.report_result(1, false, func(_x: String) -> void: pass)
	_check(_sent("/beat") == 1 and _sent("/result") == 1, "... it beats at once and reports its end")
	_game_back()
	api.free()
	c.free()


## Critic (b): a relay match while the room holds another challenge, or none: not bound, no /result.
func _other_room() -> void:
	for room_tid: String in [OTHER_TID, ""]:
		var c := _host_room(room_tid)
		var api := _api(c)
		api.paid = _host_paid(TID).merged({"started": true, "started_ms": Time.get_ticks_msec()}, true)
		_room_match_starts(c)
		api.match_starting(c)
		_game_on(true, c)
		api._beat_t = 0.0
		api._beat(ServerApi.BEAT_S)
		api.report_result(0, false, func(_x: String) -> void: pass)
		_check(not bool(api.paid.get("bound", false)) and sent.is_empty() and not api.paid_match_now(),
			"a relay match from a room of %s: not the challenge's, no /beat, no /result" % ("another challenge" if room_tid != "" else "no challenge"))
		_game_back()
		api.free()
		c.free()


## Critic (c): after the room's start was refused, START is enabled again (once the room is ready)
## and, the challenge's START gone already, goes to the server again first.
func _start_back() -> void:
	var c := _host_room(TID)
	var start := Button.new()
	var why_b := Button.new()
	why_b.name = "RoomStartWhy"
	start.add_child(why_b)
	start.disabled = true
	UI.set_caption(start, "STARTING")
	why_b.visible = false
	_check(bool(RoomPage.status(c).ok), "the room is ready (its player joined)")
	RoomPage.start_back(start, c)
	_check(not start.disabled and start.text == "START" and not why_b.visible, "a refused start: START enabled again, its caption START")
	c.room_guest = {}
	start.disabled = true
	RoomPage.start_back(start, c)
	_check(start.disabled and start.text == "START" and why_b.visible, "... dimmed while the room is not ready (a tap says why), START once it is")
	start.free()
	c.room_guest = {"id": GUEST, "name": "GUEST"}
	var keep: Dictionary = Server.paid
	Server.paid = _host_paid(TID)
	var first := RoomPage.paid_start_first(c)
	Server.paid = _host_paid(TID).merged({"started": true, "started_ms": Time.get_ticks_msec()}, true)
	var again := RoomPage.paid_start_first(c)
	Server.paid = _host_paid(TID).merged({"started": true, "bound": true}, true)
	var bound := RoomPage.paid_start_first(c)
	Server.paid = {}
	var unpaid := RoomPage.paid_start_first(c)
	Server.paid = keep
	_check(first and again and not bound and not unpaid, "START sends the challenge's START first, also again after a refused start; not for a free room")
	c.free()


## A session that starts while seated in the paid room but is not its START: a friend's challenge
## taken meanwhile (another opponent, or this phone not the inviter).
func _not_room_start() -> void:
	var c := _host_room(TID)
	var api := _api(c)
	api.paid = _host_paid(TID).merged({"started": true, "started_ms": Time.get_ticks_msec()}, true)
	c.in_session = true
	c.is_host = true
	c.opponent = {"id": FRIEND, "name": "FRIEND", "bundle": "default"}
	_check(not ServerApi.room_match_of(api.paid, c), "a 1 vs 1 against a friend, not the room's player: not the room's match")
	c.is_host = false
	c.opponent = {"id": GUEST, "name": "GUEST", "bundle": "default"}
	_check(not ServerApi.room_match_of(api.paid, c), "the room's player's own challenge taken here (this phone not its host): not the room's match")
	c.group.leader = GUEST
	c.is_host = true
	_check(not ServerApi.room_match_of(api.paid, c), "a room this phone no longer leads: not its match")
	api.match_starting(c)
	_check(not bool(api.paid.get("bound", false)), "... none of them binds the challenge")
	api.free()
	c.free()


## A player's challenge: bound when the room's START reached this phone (Cloud.room_started_code),
## not for a session while only joined.
func _player_bind() -> void:
	var c := Cloud.new()
	c._use_key(key)
	var api := _api(c)
	api.paid = {"tid": TID, "fee": 10, "code": CODE, "host": GUEST, "role": "player", "size": 1, "started": false}
	c._join = {"code": CODE}
	c.join_state = "in"
	c.in_session = true
	_check(not api.bind_match(c) and not bool(api.paid.started), "a player's session while only joined (no START of the room): not bound")
	c._join = {"code": "999999", "started": true}
	_check(not api.bind_match(c), "the START of a room with another ID: not bound")
	c._join = {"code": CODE, "started": true}
	_check(api.bind_match(c) and bool(api.paid.started) and bool(api.paid.bound), "the room's START came: its match is the challenge's (started and bound)")
	api.free()
	c.free()


## DUO / SQUAD: the host's all-human match from the room it leads; not one another phone hosts.
func _team_bind() -> void:
	var c := _host_room(TID)
	c.group.size = 2
	var p := _host_paid(TID).merged({"size": 2, "started": true}, true)
	c.session_multi = true
	c.session_host_id = c.my_id
	_check(ServerApi.room_match_of(p, c), "the DUO / SQUAD match the host leads from its room: the room's")
	c.session_host_id = FRIEND
	_check(not ServerApi.room_match_of(p, c), "an all-human match another phone hosts: not the room's")
	c.free()


## A START whose match never started: forgotten once its room is gone (no /cancel: the server
## voids it and gives every fee back by itself), kept while the room is open or a match runs.
func _forget() -> void:
	var c := _host_room(TID)
	var api := _api(c)
	var changed := [0]
	api.paid_changed.connect(func() -> void: changed[0] += 1)
	api.paid = _host_paid(TID).merged({"started": true, "started_ms": Time.get_ticks_msec()}, true)
	api.follow_paid()
	_check(not api.paid.is_empty(), "its room open: kept (START may go again)")
	c.room_tid = ""
	c.in_session = true
	api.follow_paid()
	_check(not api.paid.is_empty(), "a session on: kept meanwhile")
	c.in_session = false
	api.follow_paid()
	_check(api.paid.is_empty() and sent.is_empty() and changed[0] == 1, "its room gone, no match: forgotten, nothing sent (no /cancel after START)")
	api.paid = _host_paid(TID).merged({"started": true, "bound": true}, true)
	api.follow_paid()
	_check(not api.paid.is_empty(), "a bound challenge is not forgotten so (its match's lobby forgets it after the match)")
	api.free()
	c.free()


func _why() -> void:
	var api := ServerApi.new()
	_check(api.local_match_why() == "", "no paid challenge: any match may start")
	api.paid = _host_paid(TID)
	_check(api.local_match_why() == ServerApi.PAID_ROOM_TEXT, "seated in a paid room before its START: %s" % ServerApi.PAID_ROOM_TEXT)
	api.paid.started = true
	_check(api.local_match_why() == ServerApi.PAID_WAIT_TEXT, "its START went, its result due: the paid match comes first")
	api.paid.reported = true
	_check(api.local_match_why() == "", "its result sent: any match may start")
	_check(ServerApi.PAID_WAIT_TEXT.contains("EVERY ENTRY FEE COMES BACK") and ServerApi.PAID_MATCH_TITLE == "PAID MATCH",
		"the notice says the fees come back when nobody plays it")
	api.free()


## The regression through the real results screen (the autoload Server on the recorder): a local
## or bot result sends no /result while a paid challenge started; the room's own match does.
func _results_regression() -> void:
	var c := _host_room(TID)
	var keep := {"transport": Server.transport, "identity": Server.identity, "paid": Server.paid, "busy": Server._busy,
		"queue": Server._queue, "closed": Server.closed, "full": Server.full, "result_out": Server.result_out}
	Server.transport = _record
	Server.identity = c
	Server._busy = false
	Server._queue = []
	Server.result_out = {}
	Server.closed = false
	Server.full = false
	sent.clear()
	answers.clear()
	var started := _host_paid(TID).merged({"started": true, "started_ms": Time.get_ticks_msec(), "team": 0, "players": 2}, true)
	var bot := {"won": true, "draw": false, "invalid": false, "kills": 3, "damage": 640, "headshots": 1, "accuracy": 40.0, "time": 120.0,
		"xp": 0, "enemy": "BOT KAI", "mode": "TRAINING GROUND", "mode_id": "training", "map": "CARGO CAGE", "weapon": "M4A1",
		"score_player": 3, "score_bot": 1, "hp_left": 80, "difficulty": "NORMAL", "taken": 120, "deaths": 1, "local": false}
	var local := bot.merged({"enemy": "RIVAL", "enemy_id": GUEST, "mode": "LONE WOLF · LOCAL", "mode_id": "lonewolf", "difficulty": "LOCAL", "local": true}, true)
	var lan := Lan.new()
	var cases := [["a PLAY WITHOUT INTERNET result", local, true, lan], ["a bot result", bot, false, null]]
	for k: Array in cases:
		Server.paid = started.duplicate()
		_game_on(bool(k[2]), k[3])
		var rs := ResultsScreen.new()
		t.add_child(rs)
		rs.setup(k[1])
		_check(_sent("/result") == 0 and rs.find_child("PaidOutcome", true, false) == null and not bool(Server.paid.get("reported", false))
			and not ResultsScreen.paid_result(k[1]), "%s while a paid challenge started: no /result, no outcome line" % k[0])
		rs.free()
	Server.paid = started.duplicate()
	_game_on(true, lan)
	var rs2 := ResultsScreen.new()
	t.add_child(rs2)
	rs2.setup(bot)
	_check(_sent("/result") == 0 and rs2.find_child("PaidOutcome", true, false) == null, "... nor a LAN session's result not marked local")
	rs2.free()
	Server.paid = started.merged({"bound": true}, true)
	_game_on(true, c)
	var rs3 := ResultsScreen.new()
	t.add_child(rs3)
	rs3.setup(bot)
	_check(_sent("/result") == 1 and rs3.find_child("PaidOutcome", true, false) != null and bool(Server.paid.get("reported", false)),
		"the room's own relay match (bound): its results report it once, with the outcome line")
	rs3.free()
	_game_back()
	lan.free()
	Server.paid = keep.paid
	Server.result_out = keep.result_out    # (rs3's vote, whose /result had no answer, stays in this test's own table: not sent again later in the run)
	Server.transport = keep.transport
	Server.identity = keep.identity
	Server._queue = keep.queue
	Server._busy = keep.busy
	Server.closed = keep.closed
	Server.full = keep.full
	c.free()


## The prize banner: never for a match that is not the challenge's own.
func _banner() -> void:
	var c := Cloud.new()
	var keep := {"paid": Server.paid, "identity": Server.identity}
	Server.identity = c
	var hud := Control.new()
	hud.size = Vector2(1280, 720)
	var b := PrizeBanner.attach(hud)
	_check(not b.visible, "a new HUD's prize banner is hidden before it first looks at the match (no PRIZE 0 for a frame)")
	var started := {"tid": TID, "fee": 20, "size": 1, "players": 2, "role": "host", "code": CODE, "started": true, "started_ms": Time.get_ticks_msec()}
	var lan := Lan.new()
	Server.paid = started.duplicate()
	_game_on(false, null)
	b._process(0.1)
	var bot_shown := b.visible
	_game_on(true, lan)
	b._process(0.1)
	var lan_shown := b.visible
	_game_on(true, c)
	b._process(0.1)
	var unbound_shown := b.visible
	Server.paid = started.merged({"bound": true}, true)
	b._process(0.1)
	_check(not bot_shown and not lan_shown and not unbound_shown and b.visible,
		"the prize banner: not in a bot match, a PLAY WITHOUT INTERNET match or a relay match that is not the challenge's; in its own")
	_game_back()
	hud.free()
	lan.free()
	Server.paid = keep.paid
	Server.identity = keep.identity
	c.free()
