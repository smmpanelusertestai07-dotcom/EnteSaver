extends "res://tests/lan_check.gd"
## The PAID GUARD (G1) under PLAY WITHOUT INTERNET: tools/qa/run_checks.sh's step "lan_paid" plays
## tests/lan_check.gd's two-copy LAN match with LW_PAID_PROBE=1 (without it this is lan_check.gd).
## The game's server is a recorder on each copy (ServerApi.transport: nothing leaves the machine,
## and no coin is real). Once the LAN session is up, each copy holds a paid challenge the way a
## room's START leaves it when the server took it and the room's start was then refused (BUG 3.3):
## started, its first /beat due, bound to no match, its room still open as far as the game knows.
## (The lobby refuses HOST, JOIN and a LAN session while a paid challenge holds the phone,
## ServerApi.local_match_why: the challenge comes in after the session started, so the guard under
## that refusal is what is tested.) Through the whole match and its results: no /beat and no
## /result reach the recorder, no prize banner shows, no outcome line, the challenge is never
## reported, and it is still held at the end (the guard was there to be passed). Prints "PAID PROBE
## DONE bad=N" after lan_check.gd's "LAN CHECK DONE bad=N"; returns the failures of both.

const PROBE_TID := "LANPAIDPROBE0001"

var _paths: Array[String] = []
var _probe_on := false
var _banner_seen := false
var _look_t := 0.0


func run(autotest: Node) -> int:
	if OS.get_environment("LW_PAID_PROBE") != "1":
		return await super.run(autotest)
	at = autotest
	Server.transport = _record
	Game.lan_service().session_started.connect(_probe, CONNECT_DEFERRED | CONNECT_ONE_SHOT)
	var lan_bad: int = await super.run(autotest)
	var beats := _paths.filter(func(p: String) -> bool: return p.ends_with("/beat")).size()
	var results := _paths.filter(func(p: String) -> bool: return p.ends_with("/result")).size()
	at.log_line("PAID PROBE: the LAN match's own failures %d; %d requests recorded, /beat %d, /result %d, banner seen %s"
		% [lan_bad, _paths.size(), beats, results, _banner_seen])
	if not _probe_on:
		_fail("the paid challenge never came in (no LAN session)")
	if beats > 0 or results > 0:
		_fail("a PLAY WITHOUT INTERNET match sent the paid challenge's /beat or /result")
	if _banner_seen:
		_fail("a PLAY WITHOUT INTERNET match showed the prize banner")
	var scene := get_tree().current_scene
	if scene != null and scene.find_child("PaidOutcome", true, false) != null:
		_fail("the results of a PLAY WITHOUT INTERNET match show a paid outcome line")
	if _probe_on and (Server.paid.is_empty() or bool(Server.paid.get("reported", false)) or bool(Server.paid.get("bound", false))):
		_fail("the paid challenge was not held unbound and unreported through the match (%s)" % str(Server.paid))
	Server.paid = {}
	Game.cloud_service().room_tid = ""
	Server.transport = Callable()
	at.log_line("PAID PROBE DONE bad=%d" % bad)
	return bad


func _record(req: Dictionary, done: Callable) -> void:
	_paths.append(String(req.get("path", "")))
	done.call(0, "")                     # (no answer: as if the server were out of reach)


## Deferred: after the lobby's own handler took the session (LobbyLan._on_session) and its match
## loads. As ServerApi._mark_started leaves a challenge: started now, from this lobby, its beat due.
func _probe(_host: bool) -> void:
	var cloud := Game.cloud_service()
	var scene := get_tree().current_scene
	cloud.room_tid = PROBE_TID           # (the host's paid room still carries it: follow_paid keeps it)
	Server.paid = {"tid": PROBE_TID, "fee": 10, "code": "135790", "host": cloud.my_id, "role": "host", "size": 1,
		"name": "PAID PROBE", "public": false, "team": 0, "players": 2, "started": true, "started_ms": Time.get_ticks_msec(),
		"lobby": scene.get_instance_id() if scene else 0}
	Server._beat_t = 0.0
	Server.paid_changed.emit()
	_probe_on = true
	at.log_line("PAID PROBE: a started paid challenge held from the LAN session's start")


func _process(delta: float) -> void:
	if not _probe_on or _banner_seen:
		return
	_look_t -= delta
	if _look_t > 0.0:
		return
	_look_t = 0.25
	var scene := get_tree().current_scene
	var banner: PrizeBanner = null
	if scene != null:
		banner = scene.find_child("PrizeBanner", true, false) as PrizeBanner
	if banner != null and banner.is_visible_in_tree():
		_banner_seen = true
