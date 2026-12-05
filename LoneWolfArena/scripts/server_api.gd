class_name ServerApi
extends Node
## The game's own server (design/SERVER.txt), the autoload "Server": guest accounts by the phone's
## own key (Cloud's identity: the account's id is Cloud.my_id, every request is signed with
## Cloud.sign_text), the COINS and the PAID CUSTOM challenges. Matches stay phone to phone; the
## server only keeps what must not live on a phone (the coin balance, the entry fees it holds, the
## prize). Off the server (down, over its limit, no internet) the game plays as before: the coins
## read "--" (coins == -1), a paid room says SERVER NOT REACHABLE, free rooms never ask it anything.
## ONE QUEUE (request): one call at a time, HTTP_TIMEOUT_S each, JSON in and out. Every call but GET
## /v1/status carries X-WA-Id, X-WA-Ts and X-WA-Sig, the RSA signature of signed_text: "WA1", the
## method, the path with its query exactly as sent, the time and the SHA-256 (hex) of the body's
## bytes, one per line. The time is next_ts: the clock in ms, always above the last one sent. An
## unknown id (401 "hello"): hello, then the call once more; a time that is not newer (409 "ts" with
## the server's "last"): max(now, last + 1) and the call once more. An account whose coins a RESTORE
## COINS moved to another phone (403 "closed") is never called again (`closed`; DELETE MY DATA's new
## key starts a new one). One the admin panel BLOCKed (403 "blocked") is `closed` too, and
## `account_blocked`: nothing is called but one hello every BLOCKED_RETRY_S while the lobby is on
## screen (UNBLOCK opens it again: that hello's answer lets the phone back in). A first hello the server refuses because it holds all the accounts it
## takes (403 "server_full": a private test) marks `full` (full_changed): nothing signed is sent for
## the rest of the run (no retries), the lobby says SERVER_FULL_TEXT; PRACTICE and PLAY WITHOUT
## INTERNET go on as ever. An account made before is never refused.
## WHEN IT TALKS: hello once per app run when the lobby is up and Cloud has its key (the account is
## made then; its one-time recovery code is kept in RECOVERY_PATH until the player taps I SAVED IT on
## the COINS page, and never sent anywhere), then GET /v1/lobby every POLL_S while the lobby (or a
## page over it) is on screen and the app has the focus (should_poll): the coins, the challenge the
## account is in, the invites (other hosts' INVITE ALL ONLINE). In a match only the paid challenge's
## /beat (BEAT_S) and, at its end, /result; nothing in the background.
## THE PAID CHALLENGE (`paid`) this phone hosts or joined, from /t/create or /t/join until its match
## starts: a room that closes, or a join that ends, before START is told to the server
## (follow_paid: /cancel by the host, /leave by a player), and so is the lobby's QUIT (leave_then)
## and a window closed. The lobby marks the match's start (match_starting); the results screen
## reports its end (report_result) and shows the outcome line (outcome_line).
## TESTS (tests/server_unit.gd): `transport` replaces HTTP: it gets {method, url, path, headers,
## body} and a Callable(code: int, text: String) to call with the answer (code 0: no answer);
## `identity` is the Cloud that signs (Game's own otherwise), `recovery_path` the recovery code's file.

signal coins_changed(coins: int)
signal invites_changed
signal open_changed            # /v1/t/open came: the room list marks its PAID rows
signal account_changed         # /v1/me came (the ledger), or the recovery code changed
signal paid_changed            # the paid challenge this phone is in came, started or went
signal full_changed            # a first hello was refused: the server holds all the accounts it takes
signal coins_added(n: int)     # a kept UPI order turned out paid (check_orders): the coin burst

const BASE_URL := "https://wa-api.wolfarena.workers.dev"
const HTTP_TIMEOUT_S := 8.0
const POLL_S := 20.0
const HELLO_RETRY_S := 20.0
const BLOCKED_RETRY_S := 600.0     # a blocked account (403 "blocked"): one hello this often, while the lobby shows
const BEAT_S := 30.0
const MATCH_MAX_MS := 30 * 60 * 1000          # a started challenge's deadline (no beat after it)
const OPEN_MAX_MS := 20 * 60 * 1000           # an open challenge closes (refunded) this long after it was made
const OPEN_FRESH_MS := 10000                  # /v1/t/open again on a page shown this soon: not asked
const INVITE_TTL_MS := 10 * 60 * 1000
const RESULT_TRIES := 6                       # GET /v1/t/<tid> after /result, while it is not decided ..
const RESULT_GAP_S := 5.0                     # .. this far apart
const QUIT_WAIT_S := 1.5                      # the lobby's QUIT waits this long for /cancel or /leave
const FEES := [5, 10, 20, 30, 40, 50]
## BUY COINS' packs (POST /v1/buy {pack}): id, coins, the price in rupees. Bought coins go into the
## coins like any other (they pay entry fees too); the server's paid_coins stays 0.
const PACKS := [{"id": "c10", "coins": 10, "inr": 1}, {"id": "c100", "coins": 100, "inr": 10},
	{"id": "c500", "coins": 500, "inr": 50}, {"id": "c1000", "coins": 1000, "inr": 100}]
const BUY_POLL_S := 3.0                       # GET /v1/buy/<oid> this often while the PAY page is open ..
const BUY_LATE_S := 60.0                      # .. and this long after its QR expired (a late payment counts)
const ORDER_PATH := "user://server_last_order.json"
const ORDERS_MAX := 10                        # orders kept here (check_orders) ..
const ORDERS_AGE_MS := 24 * 3600 * 1000       # .. none older than a day
const ORDER_DONE := ["paid", "failed", "expired"]
const CHECK_GAP_S := 1.0                      # check_orders: one GET this far apart
## What BUY COINS says for the server's codes (else err_text).
const BUY_ERR_TEXT := {"slow": "TOO MANY ORDERS TODAY", "pay": "PAYMENT SERVICE BUSY, TRY AGAIN", "soon": "PAYMENT COMING SOON"}
const STATUS_PATH := "/v1/status"
const HELLO_PATH := "/v1/hello"
const RECOVERY_PATH := "user://server_recovery.json"
const CODE_LETTERS := "ABCDEFGHJKLMNPQRSTUVWXYZ"     # a recovery code's letters (the server's)
const NAME_MAX := 16
const VER_MAX := 24
const RULES_MAX := 300
## The server's error codes as the game says them; anything else, and no answer: NO_ANSWER.
const ERR_TEXT := {
	"coins": "NOT ENOUGH COINS", "busy": "YOU ARE ALREADY IN A PAID CHALLENGE", "full": "ROOM FULL",
	"unpaid": "SOME PLAYERS HAVE NOT PAID", "state": "THIS CHALLENGE IS CLOSED", "slow": "TOO MANY REQUESTS, TRY LATER",
	"accounts": "TOO MANY REQUESTS, TRY LATER", "invited": "ALREADY INVITED", "soon": "PAYMENT COMING SOON",
	"code": "CODE NOT FOUND", "self": "THIS IS YOUR OWN CODE", "closed": "COINS MOVED TO ANOTHER PHONE",
	"server_full": "SERVER IS FULL", "blocked": "ACCOUNT BLOCKED",
}
## A new account refused (403 "server_full"): what the lobby, the COINS page and PAID CUSTOM say.
const SERVER_FULL_TEXT := "SERVER IS FULL: THIS IS A PRIVATE TEST (100 PLAYERS MAX). ASK THE OWNER FOR A SPOT."
const NO_ANSWER := "SERVER NOT REACHABLE"
## The results screen's outcome line while the server has not decided, and after the last read.
const WAITING_LINE := "WAITING FOR THE RESULT..."
const LATER_LINE := "THE RESULT WILL SHOW IN YOUR COINS"
## A coin change's kind (the ledger) in words.
const GameCode := preload("res://autoload/game.gd")      # (its static save helpers)
const LEDGER_WORDS := {"start": "WELCOME COINS", "daily": "DAILY COINS", "fee": "ENTRY FEE", "refund": "REFUND",
	"prize": "PRIZE", "recover_out": "MOVED TO A NEW PHONE", "recover_in": "RESTORED WITH A CODE", "admin": "CORRECTION",
	"buy": "BOUGHT COINS", "withdraw": "WITHDRAWAL (TEST)", "test": "TEST COINS"}

## TRANSACTIONS (GET /v1/tx): the kinds each filter chip shows ("all": every row).
const TX_FILTERS := {"all": [], "added": ["buy", "test"], "matches": ["fee", "prize", "refund"], "withdrawals": ["withdraw"]}
## WITHDRAW (test mode: recorded, no money sent): the amounts a request may ask, in coins.
const WITHDRAW_AMOUNTS := [50, 100]
const WITHDRAW_ERR_TEXT := {"coins": "NOT ENOUGH COINS", "bad": "CHECK UPI ID", "slow": "MAX 3 REQUESTS A DAY"}
const TX_REASON_MAX := 64
const IST_S := 19800                          # India's clock: UTC + 5:30 (the server's day too)
const MONTHS := ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"]

## The account's coins: -1 while not known (no answer yet, or the server cannot be reached).
var coins := -1
var paid_coins := 0             # an older server's apart-kept bought coins (now always 0; counted in total_coins)
## The server's test mode (GET /v1/status: the free daily coins are a test-season offer), and the
## daily coins this run's hello brought (0: none today, or not asked yet).
var test_mode := false
var daily := 0
## The challenge the server says this account is in ("" none: /v1/lobby, /v1/me).
var active_tid := ""
## Invite CARDs not shown yet, newest first (the lobby shows one at a time: next_invite).
var invites: Array = []
## The newest coin changes (/v1/me), newest first: [{d, kind, ref, at, bal}]; ledger_ms when they
## came (ticks, -1 never).
var ledger: Array = []
var ledger_ms := -1
## TRANSACTIONS (GET /v1/tx, tx_items): the rows to show, newest first; tx_ms when they came (ticks,
## -1 never), tx_err the last answer's error ("" ok; "route" while the server has no /v1/tx yet).
var tx: Array = []
var tx_ms := -1
var tx_err := ""
## The open public challenges (/v1/t/open) and when they came (ticks, -1 never).
var open_list: Array = []
var open_ms := -1
## The paid challenge this phone is in: {} none, else {"tid", "fee", "code", "host" (the host's id),
## "role" ("host" | "player"), "size", "name", "public", "team" (this player's side in the room:
## 0 BLUE, 1 ORANGE), "started" (its match began here), "started_ms", "lobby" (the instance of the
## lobby it started from), "invited" (INVITE ALL ONLINE went), "reported" (its /result went)}.
var paid := {}
var hello_ok := false
var closed := false             # 403 "closed": this account's coins went to another phone (no more calls)
var account_blocked := false    # 403 "blocked": the admin panel blocked it (closed too; asked again now and then)
var full := false               # 403 "server_full": no account made for this phone (nothing signed sent this run)
var fresh := false              # this run's hello made the account (its welcome coins)
## The server's clock minus this phone's (ms), from the "now" of every answer.
var server_offset := 0
var transport := Callable()
var identity: Cloud = null
var recovery_path := RECOVERY_PATH     # where hello keeps the recovery code (tests: a file of their own)
var order_path := ORDER_PATH           # the last BUY COINS order (tests: a file of their own)
var _queue: Array = []
var _busy := false
var _pumping := false
var _last_ts := 0
var _since := 0
var _seen := {}                 # invite tid -> true: an invite shows once
var _focused := true
var _was_on := false
var _poll_t := 0.0
var _hello_t := 0.0
var _hello_wait := false
var _blocked_t := 0.0           # (a blocked account: the time to its next hello)
var _beat_t := 0.0
var _status_asked := false
var _checking := false
var _orders_checked := false


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS


func _notification(what: int) -> void:
	if what == NOTIFICATION_APPLICATION_FOCUS_OUT or what == NOTIFICATION_APPLICATION_PAUSED:
		_focused = false
	elif what == NOTIFICATION_APPLICATION_FOCUS_IN or what == NOTIFICATION_APPLICATION_RESUMED:
		_focused = true
	elif what == NOTIFICATION_WM_CLOSE_REQUEST:
		drop_paid()                  # (best effort: the window closes)


func _process(delta: float) -> void:
	follow_paid()
	var cloud := _cloud()
	var on := should_poll(_lobby_shown(), _focused, cloud != null and cloud.has_identity() and not closed)
	if on and not _was_on:
		_poll_t = minf(_poll_t, 1.0)          # (back to the lobby or to the app: soon, not a whole wait later)
		_hello_t = minf(_hello_t, 1.0)
	_was_on = on
	if account_blocked and should_poll(_lobby_shown(), _focused, cloud != null and cloud.has_identity()):
		_blocked_t -= delta
		if _blocked_t <= 0.0 and not _hello_wait:
			_blocked_t = BLOCKED_RETRY_S
			_hello_wait = true
			var job := _hello_job()
			job.reopen = true                # (sent although the account is closed: is it unblocked?)
			_queue.append(job)
			_pump()
	if on and not hello_ok and not full:
		_hello_t -= delta
		if _hello_t <= 0.0 and not _hello_wait:
			_hello_t = HELLO_RETRY_S
			hello()
	elif on:
		_poll_t -= delta
		if _poll_t <= 0.0:
			_poll_t = POLL_S
			poll_lobby()
	_beat(delta)


## Whether the lobby's poll runs: the lobby (or a page over it) on screen, the app in the foreground
## with the focus, and this phone's key made (nothing to sign with before).
static func should_poll(lobby_shown: bool, focused: bool, has_identity: bool) -> bool:
	return lobby_shown and focused and has_identity


func _lobby_shown() -> bool:
	return is_inside_tree() and get_tree().current_scene is Lobby


## The Cloud whose key signs (never made here: the lobby makes Game's).
func _cloud() -> Cloud:
	return identity if identity != null else Game.cloud


# ---------------------------------------------------------------- the queue

## The server's base URL: BASE_URL, or the environment's LW_SERVER_URL (tests, a local server; not in
## a release build), without a trailing "/".
static func base_url() -> String:
	var env := OS.get_environment("LW_SERVER_URL") if not OS.has_feature("template") else ""
	return (env if env != "" else BASE_URL).trim_suffix("/")


## The path part of the base URL ("" for a bare host): it starts every signed path.
static func base_path() -> String:
	var rest := base_url().get_slice("://", 1)
	var at := rest.find("/")
	return rest.substr(at) if at >= 0 else ""


## The text a request's signature covers (LF line ends, no LF at the end).
static func signed_text(method: String, path: String, ts: int, body: String) -> String:
	return "WA1\n%s\n%s\n%d\n%s" % [method, path, ts, body.sha256_text()]


## A request's time: the clock in ms, and always above the last one sent.
static func next_ts(now_ms: int, last: int) -> int:
	return maxi(now_ms, last + 1)


## What the game says for an error code of the server ("" for none).
static func err_text(err: String) -> String:
	if err == "":
		return ""
	return String(ERR_TEXT.get(err, NO_ANSWER))


## The signed headers of a request (X-WA-Id, X-WA-Ts, X-WA-Sig; a POST's Content-Type), its time
## taken now (next_ts).
func headers_for(cloud: Cloud, method: String, path: String, body: String) -> PackedStringArray:
	var ts := next_ts(Cloud.unix_ms(), _last_ts)
	_last_ts = ts
	return signed_headers(cloud, method, path, body, ts)


## The signed headers of a request for the time `ts` (a call signed now to be sent later:
## DeviceRestore's forget).
static func signed_headers(cloud: Cloud, method: String, path: String, body: String, ts: int) -> PackedStringArray:
	var h := PackedStringArray(["X-WA-Id: " + cloud.my_id, "X-WA-Ts: %d" % ts,
		"X-WA-Sig: " + cloud.sign_text(signed_text(method, base_path() + path, ts, body))])
	if method == "POST":
		h.append("Content-Type: application/json")
	return h


## The time of the newest call signed here (ms): one signed later for a time above it is newer
## than any of them, for the server.
func last_ts() -> int:
	return _last_ts


## Queues a call: method "GET" | "POST", path from /v1 on with its query, body a Dictionary (a POST;
## null for a GET); done(ok: bool, data: Dictionary, err: String) once the answer is in (err: the
## server's code, "net" for no answer: err_text says it). front: ahead of the calls waiting (a
## challenge called off). One call at a time. Signed, but for the status and the restore look-up
## (a phone with no key yet asks it: DeviceRestore).
func request(method: String, path: String, body: Variant, done := Callable(), front := false) -> void:
	var job := {"method": method, "path": path, "body": body, "done": done,
		"auth": path != STATUS_PATH and path != DeviceRestore.FIND_PATH}
	if closed and bool(job.auth):
		_answer(job, false, {}, shut_err())   # (the account is closed: nothing is sent)
		return
	if full and bool(job.auth) and path != HELLO_PATH:
		_answer(job, false, {}, "server_full")     # (no account for this phone: nothing is sent)
		return
	if front:
		_queue.push_front(job)
	else:
		_queue.append(job)
	_pump()


## Queues a POST with an empty body signed beforehand (signed_headers): DeviceRestore's forget,
## whose key is deleted right after, or long before a later run sends it again. It goes ahead of the
## calls waiting, as it was signed: never signed again (no hello first, no newer time) and its answer
## changes nothing here (a "closed" is the deleted account's, not this phone's). done as request's.
func request_signed(path: String, headers: PackedStringArray, done: Callable) -> void:
	_queue.push_front({"method": "POST", "path": path, "body": {}, "done": done, "auth": true, "pre": headers})
	_pump()


## Takes the calls on these paths that wait in the queue out of it (answered "net": never sent).
## DELETE MY DATA: no restore save or look-up of the account being deleted may follow its forget,
## which goes ahead of the calls waiting (a call already out is answered before it).
func drop_queued(paths: Array) -> void:
	var kept: Array = []
	var dropped: Array = []
	for job: Dictionary in _queue:
		if String(job.path) in paths and not job.has("pre"):
			dropped.append(job)
		else:
			kept.append(job)
	_queue = kept
	for job: Dictionary in dropped:
		_answer(job, false, {}, "net")


func _pump() -> void:
	if _pumping:
		return
	_pumping = true
	while not _busy and not _queue.is_empty():
		_send(_queue.pop_front() as Dictionary)
	_pumping = false


func _send(job: Dictionary) -> void:
	if job.has("pre"):
		_send_signed(job)
		return
	var body_text := "" if job.body == null else JSON.stringify(job.body)
	var headers := PackedStringArray()
	if bool(job.auth):
		if closed and not bool(job.get("reopen", false)):
			_answer(job, false, {}, shut_err())
			return
		var cloud := _cloud()
		if cloud == null or not cloud.has_identity():
			_answer(job, false, {}, "net")       # (no key yet: nothing to sign with)
			return
		headers = headers_for(cloud, String(job.method), String(job.path), body_text)
	elif String(job.method) == "POST":
		headers.append("Content-Type: application/json")
	_busy = true
	var req := {"method": String(job.method), "url": base_url() + String(job.path), "path": base_path() + String(job.path),
		"headers": headers, "body": body_text}
	if transport.is_valid():
		transport.call(req, _on_reply.bind(job))
	else:
		_http(req, _on_reply.bind(job))


func _send_signed(job: Dictionary) -> void:
	_busy = true
	var req := {"method": "POST", "url": base_url() + String(job.path), "path": base_path() + String(job.path),
		"headers": job.pre as PackedStringArray, "body": JSON.stringify(job.body)}
	var answered := func(code: int, text: String) -> void:
		_busy = false
		var json := JSON.new()
		var data: Dictionary = json.data if text != "" and json.parse(text) == OK and json.data is Dictionary else {}
		var ok: bool = code == 200 and data.get("ok") == true
		var err := String(data.err) if data.get("err") is String else ""
		_answer(job, ok, data, "" if ok else (err if err != "" else "net"))
		_pump()
	if transport.is_valid():
		transport.call(req, answered)
	else:
		_http(req, answered)


## The real transport: an HTTPRequest per call (HTTP_TIMEOUT_S), done(code, text) once; code 0
## when nothing answered (no network, the name not found, the time out).
func _http(req: Dictionary, done: Callable) -> void:
	var h := HTTPRequest.new()
	h.timeout = HTTP_TIMEOUT_S
	add_child(h)
	h.request_completed.connect(func(result: int, code: int, _headers: PackedStringArray, data: PackedByteArray) -> void:
		h.queue_free()
		done.call(code if result == HTTPRequest.RESULT_SUCCESS else 0, data.get_string_from_utf8()), CONNECT_ONE_SHOT)
	var method := HTTPClient.METHOD_POST if String(req.method) == "POST" else HTTPClient.METHOD_GET
	if h.request(String(req.url), req.headers as PackedStringArray, method, String(req.body)) != OK:
		h.queue_free()
		done.call_deferred(0, "")


func _on_reply(code: int, text: String, job: Dictionary) -> void:
	_busy = false
	var data := {}
	var parsed: Variant = JSON.parse_string(text) if text != "" else null
	if parsed is Dictionary:
		data = parsed as Dictionary
	if data.get("now") is float or data.get("now") is int:
		server_offset = int(data.now) - Cloud.unix_ms()
	var err := String(data.err) if data.get("err") is String else ""
	var ok: bool = code == 200 and data.get("ok") == true
	if not ok and code == 401 and err == "hello" and not full and not bool(job.get("hello_again", false)) and String(job.path) != HELLO_PATH:
		job.hello_again = true               # an unknown id: hello first, then this call once more
		_queue.push_front(job)
		_queue.push_front(_hello_job())
	elif not ok and code == 409 and err == "ts" and not bool(job.get("ts_again", false)):
		job.ts_again = true                  # a time not newer: max(now, last + 1), once more (next_ts)
		_last_ts = maxi(_last_ts, int(data.get("last", 0)) if data.get("last") is float or data.get("last") is int else 0)
		_queue.push_front(job)
	else:
		if not ok and code == 403 and (err == "closed" or err == "blocked"):
			_close(err == "blocked")
		_answer(job, ok, data, "" if ok else (err if err != "" else "net"))
	_pump()


## 403 "closed": the coins of this account were moved to another phone (RESTORE COINS there). Nothing
## is called any more (the COINS page says so); the calls waiting are answered "closed". by_admin:
## 403 "blocked", the admin panel's BLOCK (account_blocked: asked again every BLOCKED_RETRY_S).
func _close(by_admin := false) -> void:
	if closed:
		account_blocked = account_blocked and by_admin     # (blocked, then closed by a recovery: for good)
		return
	closed = true
	account_blocked = by_admin
	_blocked_t = BLOCKED_RETRY_S
	paid = {}
	invites = []
	var waiting := _queue
	_queue = []
	for job: Dictionary in waiting:
		_answer(job, false, {}, shut_err())
	_set_coins(-1)
	paid_changed.emit()
	invites_changed.emit()
	account_changed.emit()


## The error a closed account's calls get: "blocked" (the admin panel's BLOCK) or "closed".
func shut_err() -> String:
	return "blocked" if account_blocked else "closed"


func _answer(job: Dictionary, ok: bool, data: Dictionary, err: String) -> void:
	var done: Callable = job.done
	if done.is_valid():
		done.call(ok, data, err)


# ---------------------------------------------------------------- the account

## hello's body: the public key exactly as Cloud keeps it (the PEM text whose SHA-256 makes the id:
## the server checks both), the name (1 to NAME_MAX printable characters) and the version name.
static func hello_body(cloud: Cloud) -> Dictionary:
	var who := Game.clean_name(String(Game.profile.get("name", ""))).left(NAME_MAX)
	return {"pk": cloud.public_key_pem() if cloud else "", "name": who if who != "" else "PLAYER",
		"ver": String(ProjectSettings.get_setting("application/config/version", "")).left(VER_MAX)}


func _hello_job() -> Dictionary:
	var cloud := _cloud()
	var id := cloud.my_id if cloud else ""
	return {"method": "POST", "path": HELLO_PATH, "body": hello_body(cloud), "auth": true, "done": _on_hello.bind(id)}


## POST /v1/hello: the account (made on its first one: its welcome coins and its recovery code, kept
## until I SAVED IT), the name and version, the coins.
func hello() -> void:
	var cloud := _cloud()
	if _hello_wait or closed or full or cloud == null or not cloud.has_identity():
		return
	_hello_wait = true
	_queue.append(_hello_job())
	_pump()


func _on_hello(ok: bool, data: Dictionary, err: String, id: String) -> void:
	_hello_wait = false
	if not ok:
		if err == "server_full" and not full:
			full = true                  # (no retry this run: the next start asks once more)
			_set_coins(-1)
			full_changed.emit()
		return
	if closed:
		closed = false                   # (a blocked account's hello answered: UNBLOCK opened it again)
		account_blocked = false
	hello_ok = true
	fresh = bool(data.get("fresh", false))
	if not _orders_checked:
		_orders_checked = true           # (the app's start: a payment left unfinished is looked at once)
		check_orders.call_deferred()
	daily = maxi(int(data.get("daily", 0)), 0)
	_set_coins(int(data.get("coins", coins)))
	var code := String(data.get("recovery", "")) if data.get("recovery") is String else ""
	if code != "" and id != "":
		keep_recovery(code, id, recovery_path)
		account_changed.emit()
	_poll_t = minf(_poll_t, 1.0)             # (the invites: soon)


## GET /v1/lobby: the coins, the challenge this account is in and the invites since the last poll.
## No answer: the coins read "--" until the server answers again.
func poll_lobby() -> void:
	request("GET", "/v1/lobby?since=%d" % _since, null, func(ok: bool, data: Dictionary, _err: String) -> void:
		if not ok:
			_set_coins(-1)
			return
		_since = maxi(_since, int(data.get("now", 0)))
		_set_coins(int(data.get("coins", coins)))
		_take_paid(data)
		active_tid = String(data.get("active", "")) if data.get("active") is String else ""
		take_invites(data.get("invites", [])))


## GET /v1/me: the coins and the newest coin changes (the COINS page).
func fetch_me(done := Callable()) -> void:
	request("GET", "/v1/me", null, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			_set_coins(int(data.get("coins", coins)))
			_take_paid(data)
			active_tid = String(data.get("active", "")) if data.get("active") is String else ""
			ledger = clean_ledger(data.get("ledger", []))
			ledger_ms = Time.get_ticks_msec()
			account_changed.emit()
		if done.is_valid():
			done.call(ok, data, err))


## GET /v1/status once a run (the COINS page): the test mode (the daily coins note).
func fetch_status() -> void:
	if _status_asked:
		return
	_status_asked = true
	request("GET", STATUS_PATH, null, func(ok: bool, data: Dictionary, _err: String) -> void:
		if ok:
			test_mode = bool(data.get("test_mode", false))
			account_changed.emit()
		else:
			_status_asked = false)


## POST /v1/recover: the coins of the account `code` belongs to move onto this one (RESTORE COINS).
func recover(code: String, done := Callable()) -> void:
	request("POST", "/v1/recover", {"code": code}, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			_set_coins(int(data.get("coins", coins)))
			ledger_ms = -1                     # (the ledger is read again)
			account_changed.emit()
		if done.is_valid():
			done.call(ok, data, err))


## A recovery code as the server writes it ("ABCD-EFGH-JKLM": 12 of CODE_LETTERS, no I or O), from
## what the player typed (any case, spaces and dashes anywhere); "" when it is not one.
static func clean_code(typed: String) -> String:
	var only := ""
	for ch in typed.to_upper():
		if ch in CODE_LETTERS:
			only += ch
		elif ch != " " and ch != "-":
			return ""
	if only.length() != 12:
		return ""
	return "%s-%s-%s" % [only.substr(0, 4), only.substr(4, 4), only.substr(8, 4)]


func _set_coins(n: int) -> void:
	n = maxi(n, -1)
	if n == coins:
		return
	coins = n
	coins_changed.emit(n)


## BOUGHT COINS from an answer that carries "paid_coins" (the coin pill follows: coins_changed).
func _take_paid(data: Dictionary) -> void:
	if not (data.get("paid_coins") is float or data.get("paid_coins") is int):
		return
	var n := maxi(int(data.paid_coins), 0)
	if n != paid_coins:
		paid_coins = n
		coins_changed.emit(coins)


## Every coin the player owns: the coins and the bought ones (the coin pill, the COINS page's big
## balance); -1 while not known.
func total_coins() -> int:
	return -1 if coins < 0 else coins + paid_coins


## The coin pill's text: the count, "--" while it is not known.
static func coins_text(n: int) -> String:
	return "--" if n < 0 else str(n)


## The ledger as the server sent it, kept to well-formed rows: [{d, kind, ref, at, bal}].
static func clean_ledger(rows: Variant) -> Array:
	var out: Array = []
	if not rows is Array:
		return out
	for r: Variant in rows:
		if r is Dictionary and (r as Dictionary).has("d") and (r as Dictionary).has("kind"):
			var e := r as Dictionary
			out.append({"d": int(e.get("d", 0)), "kind": String(e.get("kind", "")), "ref": String(e.get("ref", "")),
				"at": int(e.get("at", 0)), "bal": int(e.get("bal", 0))})
	return out


## A coin change in words (its kind).
static func ledger_word(kind: String) -> String:
	return String(LEDGER_WORDS.get(kind, kind.to_upper()))


# ---------------------------------------------------------------- WITHDRAW

## A UPI ID as WITHDRAW takes it ("name@bank": letters, digits, . - _ before the @, letters after
## it), lower case and trimmed; "" when it is not one.
static func clean_upi(typed: String) -> String:
	var t := typed.strip_edges().to_lower()
	var at := t.find("@")
	if at < 2 or at != t.rfind("@") or t.length() > 60:
		return ""
	var user := t.substr(0, at)
	var bank := t.substr(at + 1)
	if bank.length() < 2:
		return ""
	for ch in user:
		if not ((ch >= "a" and ch <= "z") or (ch >= "0" and ch <= "9") or ch in [".", "-", "_"]):
			return ""
	for ch in bank:
		if not (ch >= "a" and ch <= "z"):
			return ""
	return t


## POST /v1/withdraw {upi, amount} (TEST MODE: the request is recorded, no money is sent).
## done(ok, data {wid, amount, state, note, coins}, err); the coins follow the answer.
func withdraw(upi: String, amount: int, done := Callable()) -> void:
	request("POST", "/v1/withdraw", {"upi": upi, "amount": amount}, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			_set_coins(int(data.get("coins", coins)))
			_take_paid(data)
			tx_ms = -1
			account_changed.emit()
		if done.is_valid():
			done.call(ok, data, err))


## What WITHDRAW says for an error code.
static func withdraw_err(err: String) -> String:
	return String(WITHDRAW_ERR_TEXT.get(err, err_text(err)))


# ---------------------------------------------------------------- TRANSACTIONS

## GET /v1/tx: every coin change of the account with the server's short reason, and the newest UPI
## orders in any state (TRANSACTIONS page). done(ok, err) once it is in; `tx` (tx_items) follows.
func fetch_tx(done := Callable()) -> void:
	request("GET", "/v1/tx", null, func(ok: bool, data: Dictionary, err: String) -> void:
		tx_err = "" if ok else (err if err != "" else "net")
		if ok:
			tx = tx_items(data.get("rows", []), data.get("orders", []), kept_orders())
			tx_ms = Time.get_ticks_msec()
		else:
			tx = tx_items([], [], kept_orders())   # (this phone's own orders still show)
		account_changed.emit()
		if done.is_valid():
			done.call(ok, tx_err))


## A server text kept to what the page shows: printable, one line, at most TX_REASON_MAX.
static func clean_reason(v: Variant) -> String:
	if not v is String:
		return ""
	var out := ""
	for ch in (v as String).strip_edges():
		out += " " if ch.unicode_at(0) < 32 or ch.unicode_at(0) == 127 else ch
	return out.strip_edges().left(TX_REASON_MAX)


## An order as /v1/tx sends it (a row's "order", or one of "orders"), kept to well-formed fields:
## {oid, inr (text), coins, state, utr, pack, created}; {} when it is not one.
static func clean_tx_order(v: Variant) -> Dictionary:
	if not v is Dictionary:
		return {}
	var d := v as Dictionary
	var oid := clean_reason(d.get("oid"))
	if oid == "":
		return {}
	var inr: Variant = d.get("inr")
	var st := clean_reason(d.get("state")).to_lower()
	return {"oid": oid, "inr": inr_text(inr), "coins": int(d.get("coins", 0)) if (d.get("coins") is float or d.get("coins") is int) else 0,
		"state": st if st != "" else "pending", "utr": clean_reason(d.get("utr")), "pack": clean_reason(d.get("pack")),
		"created": int(d.get("created", 0)) if (d.get("created") is float or d.get("created") is int) else 0,
		"rules": String(d.rules).left(RULES_MAX) if d.get("rules") is String else ""}


## Rupees as the page writes them: "₹10", "₹10.50" ("" for none).
static func inr_text(v: Variant) -> String:
	if v is float or v is int:
		var f := float(v)
		return "₹%d" % int(f) if is_equal_approx(f, roundf(f)) else "₹%.2f" % f
	if v is String and (v as String).is_valid_float():
		return inr_text((v as String).to_float())
	return ""


## What TRANSACTIONS lists, newest first: each ledger row {at, d, kind, reason, ref, order, state}
## (state "" for a coin change that is no order; a buy's order state), then the orders with no
## ledger row (a payment PENDING or FAILED: no coins came; d = the pack's coins, not added).
static func tx_items(rows: Variant, orders: Variant, local: Array = []) -> Array:
	var out: Array = []
	var seen := {}
	if rows is Array:
		for r: Variant in rows:
			if not r is Dictionary or not ((r as Dictionary).get("d") is float or (r as Dictionary).get("d") is int
					or (r as Dictionary).get("pd") is float or (r as Dictionary).get("pd") is int):
				continue
			var e := r as Dictionary
			var kind := clean_reason(e.get("kind")).to_lower()
			var o := clean_tx_order(e.get("order"))
			var d := int(e.get("d", 0)) if (e.get("d") is float or e.get("d") is int) else 0
			if d == 0 and (e.get("pd") is float or e.get("pd") is int):
				d = int(e.pd)              # (an older row of bought coins kept apart)
			if not o.is_empty():
				seen[String(o.oid)] = true
			var ref := clean_reason(e.get("ref"))
			if kind == "buy" and ref != "":
				seen[ref] = true
			out.append({"at": int(e.get("at", 0)) if (e.get("at") is float or e.get("at") is int) else 0, "d": d, "kind": kind,
				"reason": clean_reason(e.get("reason")), "ref": ref, "order": o,
				"state": "paid" if kind == "buy" else ""})      # (a ledger row: the coins came)
	if orders is Array:
		for v: Variant in orders:
			var o := clean_tx_order(v)
			if o.is_empty() or seen.has(String(o.oid)):
				continue
			seen[String(o.oid)] = true
			out.append({"at": int(o.created), "d": int(o.coins), "kind": "buy", "reason": "", "ref": String(o.oid), "order": o,
				"state": String(o.state), "pending": true})
	for o: Dictionary in local:              # (orders made here the server did not list: kept_orders)
		if seen.has(String(o.get("oid", ""))):
			continue
		seen[String(o.oid)] = true
		out.append({"at": int(o.get("at", 0)), "d": int(o.get("coins", 0)), "kind": "buy", "reason": "", "ref": String(o.oid),
			"order": {"oid": String(o.oid), "inr": inr_text(o.get("inr", "")), "coins": int(o.get("coins", 0)), "state": String(o.get("state", "pending")),
			"utr": "", "pack": String(o.get("pack", "")), "created": int(o.get("at", 0))}, "state": String(o.get("state", "pending")),
			"pending": String(o.get("state", "pending")) != "paid"})
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.at) > int(b.at))
	return out


## The items a filter chip shows ("all", "added": buys, "matches": fees, prizes and refunds).
static func tx_filter(items: Array, filter: String) -> Array:
	var kinds: Array = TX_FILTERS.get(filter, [])
	if kinds.is_empty():
		return items.duplicate()
	return items.filter(func(e: Dictionary) -> bool: return String(e.kind) in kinds)


## A buy's status pill: PAID, PENDING, FAILED (a payment refused) or EXPIRED (its QR ran out unpaid).
static func tx_status(state: String) -> String:
	match state:
		"paid":
			return "PAID"
		"expired":
			return "EXPIRED"
		"failed", "cancelled", "refused":
			return "FAILED"
	return "PENDING"


## A row's words: the server's reason in caps, else the kind's (LEDGER_WORDS).
static func tx_reason(e: Dictionary) -> String:
	var r := String(e.get("reason", ""))
	if r != "":
		return r.to_upper()
	if String(e.get("kind", "")) == "buy":
		return "ADD COINS (UPI)"
	return ledger_word(String(e.get("kind", "")))


## A time in India's clock (unix ms): "04 DEC 2026  ·  18:42 IST".
static func ist_text(ms: int) -> String:
	if ms <= 0:
		return ""
	var d := Time.get_datetime_dict_from_unix_time(ms / 1000 + IST_S)
	return "%02d %s %d  ·  %02d:%02d IST" % [int(d.day), MONTHS[clampi(int(d.month) - 1, 0, 11)], int(d.year), int(d.hour), int(d.minute)]


## The one-time recovery code is kept on this phone, for this account only, until the player taps
## I SAVED IT (drop_recovery); the game never sends it anywhere.
static func keep_recovery(code: String, id: String, path := RECOVERY_PATH) -> bool:
	return GameCode.write_json(path, {"code": code, "id": id})


## The kept recovery code of the account `id`, "" when none (or another account's).
static func kept_recovery(id: String, path := RECOVERY_PATH) -> String:
	var d := GameCode.read_json(path)
	if id == "" or String(d.get("id", "")) != id or not d.get("code") is String:
		return ""
	return String(d.code)


static func drop_recovery(path := RECOVERY_PATH) -> void:
	for p: String in [path, path + ".bak", path + ".tmp"]:
		if FileAccess.file_exists(p):
			DirAccess.remove_absolute(p)


## DELETE MY DATA: everything kept here about the account goes (the server is not told: the paid
## challenge, if any, refunds itself there).
func forget() -> void:
	_queue.clear()
	paid = {}
	invites = []
	ledger = []
	ledger_ms = -1
	tx = []
	tx_ms = -1
	tx_err = ""
	open_list = []
	open_ms = -1
	active_tid = ""
	hello_ok = false
	closed = false
	account_blocked = false
	full = false
	fresh = false
	daily = 0
	_since = 0
	_seen = {}
	_set_coins(-1)
	drop_recovery(recovery_path)
	drop_order()
	paid_coins = 0
	paid_changed.emit()
	coins_changed.emit(coins)
	invites_changed.emit()
	account_changed.emit()


# ---------------------------------------------------------------- BUY COINS

## The pack `id` of PACKS ({} for none).
static func pack_of(id: String) -> Dictionary:
	for p: Dictionary in PACKS:
		if String(p.id) == id:
			return p
	return {}


## A pack card's text: "100 COINS ₹10".
static func pack_text(p: Dictionary) -> String:
	return "%d COINS ₹%d" % [int(p.get("coins", 0)), int(p.get("inr", 0))]


## What BUY COINS says for an error code.
static func buy_err_text(err: String) -> String:
	return String(BUY_ERR_TEXT.get(err, err_text(err)))


## POST /v1/buy {pack}: a UPI order. done(ok, order, err): order {oid, pack, coins, inr, qr_svg,
## pay_url, ttl, until_ms: when its QR expires on this phone's clock (Time.get_ticks_msec)}. The
## order is kept as the last one (CHECK LAST PAYMENT) for the day.
func buy(pack_id: String, done: Callable) -> void:
	request("POST", "/v1/buy", {"pack": pack_id}, func(ok: bool, data: Dictionary, err: String) -> void:
		var order := clean_order(data, Time.get_ticks_msec()) if ok else {}
		if ok and order.is_empty():
			ok = false
			err = "pay"
		if ok:
			keep_order(order)
		done.call(ok, order, err))


## An order as /v1/buy answers it, kept to well-formed fields ({} when it is not one).
static func clean_order(d: Dictionary, now_ticks: int) -> Dictionary:
	var oid: Variant = d.get("oid")
	if not oid is String or not (oid as String).begins_with("WA") or (oid as String).length() != 26:
		return {}
	var ttl := clampi(int(d.get("ttl", 180)), 0, 900)
	return {"oid": String(oid), "pack": String(d.get("pack", "")), "coins": int(d.get("coins", 0)), "inr": String(d.get("inr", "")),
		"qr_svg": String(d.get("qr_svg", "")) if d.get("qr_svg") is String else "",
		"pay_url": String(d.get("pay_url", "")) if d.get("pay_url") is String else "", "ttl": ttl, "until_ms": now_ticks + ttl * 1000}


## GET /v1/buy/<oid>: done(ok, state, err), state "pending" | "paid" | "failed" | "expired". The
## coins follow its answer ("balance"; paid_coins too, which stays 0).
func buy_state(oid: String, done: Callable) -> void:
	request("GET", "/v1/buy/%s" % oid.uri_encode(), null, func(ok: bool, data: Dictionary, err: String) -> void:
		var state := String(data.get("state", "")) if ok and data.get("state") is String else ""
		if ok:
			var before := paid_coins
			_take_paid(data)
			if data.get("balance") is float or data.get("balance") is int:
				_set_coins(int(data.balance))
			if state in ORDER_DONE:
				mark_order(oid, state)       # (finished: not asked again by check_orders)
			if state == "paid":
				ledger_ms = -1               # (the COINS page reads its rows again)
				fetch_me()
			if before != paid_coins or state == "paid":
				account_changed.emit()
		done.call(ok and state != "", state, err))


## Every UPI order made on this phone is kept (ORDER_PATH, a list: the newest ORDERS_MAX, none older
## than ORDERS_AGE_MS) until it is finished: paid, failed or expired. The COINS page and the app's
## start ask the server about each one not finished (check_orders), so a payment made and then left
## (BACK, CANCEL, the app closed) still shows: the server credits it by itself either way.
func keep_order(order: Dictionary) -> void:
	var list := kept_orders()
	list = list.filter(func(o: Dictionary) -> bool: return String(o.oid) != String(order.oid))
	list.push_front({"oid": String(order.oid), "coins": int(order.get("coins", 0)), "inr": String(order.get("inr", "")),
		"pack": String(order.get("pack", "")), "at": Cloud.unix_ms(), "state": "pending"})
	_write_orders(list)


## The orders kept here, newest first: [{oid, coins, inr, pack, at (unix ms), state}] (an old
## single-order file of 1.12 counts when it is today's).
func kept_orders(now_ms := Cloud.unix_ms()) -> Array:
	var d := GameCode.read_json(order_path)
	var raw: Array = []
	if d.get("orders") is Array:
		raw = d.orders
	elif d.get("oid") is String and String(d.get("day", "")) == Time.get_date_string_from_system():
		raw = [{"oid": d.oid, "coins": d.get("coins", 0), "inr": d.get("inr", ""), "pack": d.get("pack", ""), "at": now_ms, "state": "pending"}]
	return clean_orders(raw, now_ms)


## Kept orders as they may be: well-formed, not older than ORDERS_AGE_MS, the newest ORDERS_MAX.
static func clean_orders(raw: Array, now_ms: int) -> Array:
	var out: Array = []
	for v: Variant in raw:
		if not v is Dictionary or not (v as Dictionary).get("oid") is String:
			continue
		var o := v as Dictionary
		var at := int(o.get("at", 0)) if (o.get("at") is float or o.get("at") is int) else 0
		if now_ms - at > ORDERS_AGE_MS or at > now_ms + 600000:
			continue
		out.append({"oid": String(o.oid), "coins": int(o.get("coins", 0)), "inr": str(o.get("inr", "")), "pack": str(o.get("pack", "")),
			"at": at, "state": String(o.get("state", "pending")) if o.get("state") is String else "pending"})
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.at) > int(b.at))
	return out.slice(0, ORDERS_MAX)


func _write_orders(list: Array) -> void:
	GameCode.write_json(order_path, {"v": 2, "orders": list.slice(0, ORDERS_MAX)})


## The newest order kept ({} none): {oid, coins, inr, pack, at, state}.
func last_order() -> Dictionary:
	var list := kept_orders()
	return list[0] if not list.is_empty() else {}


## The kept orders not finished yet (no paid / failed / expired from the server).
func open_orders() -> Array:
	return kept_orders().filter(func(o: Dictionary) -> bool: return not String(o.state) in ORDER_DONE)


## An order's state as the server said it, kept.
func mark_order(oid: String, state: String) -> void:
	var list := kept_orders()
	for o: Dictionary in list:
		if String(o.oid) == oid and String(o.state) != state:
			o.state = state
			_write_orders(list)
			return


func drop_order() -> void:
	drop_recovery(order_path)


## Asks the server about every kept order not finished (one GET /v1/buy/<oid> each, CHECK_GAP_S
## apart; once at a time): a finished one is kept so (mark_order); a paid one emits coins_added(its
## coins) (the coin burst and "+N COINS ADDED"). done(paid_n) after the last.
func check_orders(done := Callable()) -> void:
	if _checking or closed:
		return
	var todo := open_orders()
	if todo.is_empty():
		if done.is_valid():
			done.call(0)
		return
	_checking = true
	_check_next(todo, 0, done)


func _check_next(todo: Array, paid_n: int, done: Callable) -> void:
	if todo.is_empty():
		_checking = false
		if done.is_valid():
			done.call(paid_n)
		return
	var o: Dictionary = todo.pop_front()
	buy_state(String(o.oid), func(ok: bool, state: String, _err: String) -> void:
		var n := paid_n
		if ok and state in ORDER_DONE:
			mark_order(String(o.oid), state)
			if state == "paid":
				n += 1
				coins_added.emit(int(o.coins))
		if todo.is_empty() or not is_inside_tree():
			_check_next(todo, n, done)       # (the last one; tests: no tree, no wait)
		else:
			get_tree().create_timer(CHECK_GAP_S).timeout.connect(_check_next.bind(todo, n, done)))


# ---------------------------------------------------------------- paid challenges

## The fees the create page offers: 0 (FREE), then FEES.
static func fee_choices() -> Array:
	return [0] + FEES


## The fees a CREATE in each CUSTOM ROOM tab offers: PAID CUSTOM's FEES (no FREE), the free tab's
## none (its rooms never ask a fee).
static func create_fees(paid_tab: bool) -> Array:
	return FEES.duplicate() if paid_tab else []


## An open challenge's time left before it closes (ms, server clock `now_ms`; -1 when not known).
static func time_left(card: Dictionary, now_ms: int) -> int:
	var made := int(card.get("created", 0))
	return -1 if made <= 0 else maxi(made + OPEN_MAX_MS - now_ms, 0)


## "CLOSES IN 12:34" ("" when not known).
static func left_text(ms: int) -> String:
	if ms < 0:
		return ""
	var s := ms / 1000
	return "CLOSES IN %d:%02d" % [s / 60, s % 60]


## A challenge's rules for the PAID CUSTOM cards: the create page's encoded settings read back
## (RoomRules.parse) into the room's rule table, else {} (the card then shows its text as it came).
static func card_rules(card: Dictionary) -> Dictionary:
	return RoomRules.parse(String(card.get("rules", "")))


## PAID CUSTOM's list: the open challenges of `list` (/v1/t/open's CARDs) of a team size (0: all),
## the ones with a free place first, the newest first among them.
static func paid_rooms(list: Array, size := 0) -> Array:
	var out: Array = list.filter(func(c: Dictionary) -> bool: return size == 0 or int(c.get("size", 1)) == size)
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
		var af := int(a.get("paid", 0)) >= int(a.get("total", 2))
		var bf := int(b.get("paid", 0)) >= int(b.get("total", 2))
		if af != bf:
			return bf
		return int(a.get("created", 0)) > int(b.get("created", 0)))
	return out


## A challenge's prize pool: the fee of every place (2 x size).
static func pool(fee: int, size: int) -> int:
	return fee * 2 * size


## The open challenge of the room `code` hosted by `host_id` in `list` (/v1/t/open's): its CARD,
## or {} for a free room. host_id "": the one challenge with that code (a typed room ID; two with it:
## neither).
static func paid_card(list: Array, code: String, host_id: String) -> Dictionary:
	var found := {}
	for c: Variant in list:
		if not c is Dictionary or String((c as Dictionary).get("code", "")) != code:
			continue
		if host_id != "":
			if String((c as Dictionary).get("host", "")) == host_id:
				return c as Dictionary
		elif not found.is_empty():
			return {}
		else:
			found = c as Dictionary
	return found


## Whether the server answered lately (its hello and last poll, not closed): a join then asks it
## about the room first (fetch_code); off the server a join goes on without waiting for it.
func reachable() -> bool:
	return hello_ok and not closed and coins >= 0


## paid_card in the list this phone has.
func card_for(code: String, host_id: String) -> Dictionary:
	return paid_card(open_list, code, host_id)


## A CARD as the room list and the invites use it: well-formed, or {}.
static func clean_card(c: Variant) -> Dictionary:
	if not c is Dictionary:
		return {}
	var d := c as Dictionary
	for k in ["tid", "host", "code"]:
		if not d.get(k) is String or String(d.get(k)) == "":
			return {}
	var fee := int(d.get("fee", 0))
	var size := int(d.get("size", 1))
	if not fee in FEES or not size in [1, 2, 4]:
		return {}
	return {"tid": String(d.tid), "host": String(d.host), "host_name": Game.clean_name(String(d.get("host_name", ""))),
		"name": RoomRules.clean_name(String(d.get("name", ""))), "code": String(d.code), "fee": fee, "size": size,
		"paid": int(d.get("paid", 0)), "total": 2 * size, "pw": d.get("pw") == true, "invited": int(d.get("invited", 0)),
		"created": int(d.get("created", 0)) if (d.get("created") is float or d.get("created") is int) else 0,
		"rules": String(d.rules).left(RULES_MAX) if d.get("rules") is String else ""}


## GET /v1/t/open: the open public challenges (the room list marks their rows). force: REFRESH;
## otherwise a list younger than OPEN_FRESH_MS is not asked for again.
func fetch_open(force := false) -> void:
	if not force and open_ms >= 0 and Time.get_ticks_msec() - open_ms < OPEN_FRESH_MS:
		return
	open_ms = Time.get_ticks_msec()
	request("GET", "/v1/t/open", null, func(ok: bool, data: Dictionary, _err: String) -> void:
		if not ok:
			return
		var list: Array = []
		var raw: Variant = data.get("list")
		if raw is Array:
			for c: Variant in raw:
				var card := clean_card(c)
				if not card.is_empty():
					list.append(card)
		open_list = list
		open_ms = Time.get_ticks_msec()
		open_changed.emit())


## GET /v1/t/open?code=<code>: the open challenges of one room ID, public or not (a room joined by its
## ID, or one the list has not marked: its fee is asked before the join). done(ok, list of CARDs);
## the cards also join `open_list` (the room list marks their rows).
func fetch_code(code: String, done: Callable) -> void:
	request("GET", "/v1/t/open?code=%s" % code.uri_encode(), null, func(ok: bool, data: Dictionary, _err: String) -> void:
		var list: Array = []
		var raw: Variant = data.get("list")
		if ok and raw is Array:
			for c: Variant in raw:
				var card := clean_card(c)
				if not card.is_empty() and String(card.code) == code:
					list.append(card)
		if ok:
			var kept: Array = open_list.filter(func(c: Dictionary) -> bool: return String(c.code) != code)
			open_list = kept + list
			open_changed.emit()
		done.call(ok, list))


## What a room row draws of its challenge, as one text (the row is drawn again when it changes).
func paid_tag(code: String, host_id: String) -> String:
	var c := card_for(code, host_id)
	return "" if c.is_empty() else "|P%d" % int(c.fee)


## POST /v1/t/create (the host's CREATE ROOM with a fee): {code, name, size, fee, rules, public, pw}.
## On ok the challenge is this phone's (`paid`, role host; its fee is paid), then done(ok, data, err).
func create_challenge(info: Dictionary, done := Callable()) -> void:
	var room_name := RoomRules.clean_name(String(info.get("name", ""))).strip_edges().left(RoomRules.NAME_MAX)
	var rules := String(info.get("rules", ""))
	var body := {"code": String(info.get("code", "")), "name": room_name if room_name != "" else "ROOM",
		"size": int(info.get("size", 1)), "fee": int(info.get("fee", 0)), "rules": rules if rules.length() <= RULES_MAX else "",
		"public": info.get("public", true) == true, "pw": info.get("pw", false) == true}
	request("POST", "/v1/t/create", body, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok and data.get("tid") is String and String(data.tid) != "":
			var cloud := _cloud()
			paid = {"tid": String(data.tid), "fee": int(body.fee), "code": String(body.code), "host": cloud.my_id if cloud else "",
				"role": "host", "size": int(body.size), "name": String(body.name), "public": bool(body.public), "started": false}
			_set_coins(int(data.get("coins", coins)))
			paid_changed.emit()
		elif ok:
			ok = false
			err = "net"
		if done.is_valid():
			done.call(ok, data, err))


## POST /v1/t/<tid>/join (a player's JOIN on a paid room, after the fee was confirmed): on ok the
## challenge is this phone's (`paid`, role player), then done; the Cloud join comes after it.
func join_challenge(card: Dictionary, done := Callable()) -> void:
	var tid := String(card.get("tid", ""))
	request("POST", "/v1/t/%s/join" % tid, {}, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			paid = {"tid": tid, "fee": int(card.get("fee", 0)), "code": String(card.get("code", "")), "host": String(card.get("host", "")),
				"role": "player", "size": int(card.get("size", 1)), "name": String(card.get("name", "")), "public": true, "started": false}
			_set_coins(int(data.get("coins", coins)))
			paid_changed.emit()
		if done.is_valid():
			done.call(ok, data, err))


## Whether the paid challenge `p` still belongs to the room this phone is in (before its START):
## the host's room carries its tid (Cloud.room_tid); a player's join of its room ID goes on
## (JOINING or IN).
static func paid_alive(p: Dictionary, room_tid: String, join_code: String, join_state: String) -> bool:
	if p.is_empty():
		return false
	if String(p.get("role", "")) == "host":
		return room_tid != "" and room_tid == String(p.get("tid", ""))
	return join_code != "" and join_code == String(p.get("code", "")) and join_state in ["asking", "in"]


## Every frame: before its match starts, the paid challenge follows its room. A room this phone no
## longer hosts (closed, the lobby left, another one opened) is called off; a join that ended (left,
## refused, the room gone) gets its fee back (drop_paid). A match starting is the lobby's to mark.
func follow_paid() -> void:
	if paid.is_empty() or bool(paid.get("started", false)):
		_forget_played()
		return
	var cloud := _cloud()
	if cloud == null or cloud.in_session or cloud.session_multi or _start_came(cloud):
		return
	if not paid_alive(paid, cloud.room_tid, cloud.joining_code(), cloud.join_state):
		drop_paid()
		return
	var members: Array = cloud.group.get("members", []) as Array
	var team := team_of(members, cloud.my_id)
	if team >= 0:
		paid.team = team                     # (the side /result names: this player's at the room's START)
	var seated := roster_from(members, int(paid.get("size", 1))).size()
	if seated >= 2:
		paid.players = seated                # (the prize banner's pot: the fee of each player seated)


## Whether the START of the paid challenge's room reached this phone (a player's: Cloud.room_started_code)
## and its match is on its way: the room may close under it meanwhile.
func _start_came(cloud: Cloud) -> bool:
	var code := cloud.room_started_code()
	return code != "" and String(paid.get("role", "")) == "player" and code == String(paid.get("code", ""))


## This player's team (0 BLUE, 1 ORANGE) among a room's members, -1 when not seated there.
static func team_of(members: Array, id: String) -> int:
	for m: Variant in members:
		if m is Dictionary and String((m as Dictionary).get("id", "")) == id and id != "":
			var t := int((m as Dictionary).get("team", -1))
			return t if t in [0, 1] else -1
	return -1


## Calls the paid challenge off before its START: /cancel from its host (every fee back), /leave
## from a player (its own). Best effort, ahead of the calls waiting; done() when it is answered.
func drop_paid(done := Callable()) -> void:
	if paid.is_empty() or bool(paid.get("started", false)):
		if done.is_valid():
			done.call()
		return
	var tid := String(paid.tid)
	var what := "cancel" if String(paid.role) == "host" else "leave"
	paid = {}
	paid_changed.emit()
	request("POST", "/v1/t/%s/%s" % [tid, what], {}, func(ok: bool, data: Dictionary, _err: String) -> void:
		if ok:
			_set_coins(int(data.get("coins", coins)))
		if done.is_valid():
			done.call(), true)


## The lobby's QUIT: a paid challenge not started yet is called off first (drop_paid), then `quit`
## runs, at the latest QUIT_WAIT_S later.
func leave_then(quit: Callable) -> void:
	if paid.is_empty() or bool(paid.get("started", false)):
		quit.call()
		return
	var once := [false]
	var go := func() -> void:
		if not once[0]:
			once[0] = true
			quit.call()
	drop_paid(go)
	get_tree().create_timer(QUIT_WAIT_S).timeout.connect(go)


## A match starts on this phone (LobbyFriends._on_net_session, before the room closes for it): when
## the paid challenge still belongs to the room, it is this match's (started: no more /cancel or
## /leave; /beat until its result).
func match_starting(cloud: Cloud) -> void:
	if paid.is_empty() or bool(paid.get("started", false)):
		return
	if paid_alive(paid, cloud.room_tid, cloud.joining_code(), cloud.join_state) or _start_came(cloud):
		_mark_started()


func _mark_started() -> void:
	paid.started = true
	paid.started_ms = Time.get_ticks_msec()
	var scene := get_tree().current_scene if is_inside_tree() else null
	paid.lobby = scene.get_instance_id() if scene else 0
	_beat_t = BEAT_S
	paid_changed.emit()


## A played challenge is forgotten when a lobby opens again after its match (BACK TO ROOM, LOBBY).
func _forget_played() -> void:
	if paid.is_empty() or not bool(paid.get("started", false)) or not _lobby_shown():
		return
	if get_tree().current_scene.get_instance_id() != int(paid.get("lobby", 0)):
		paid = {}
		paid_changed.emit()


## The paid challenge of the room this phone is in now, before its START ({} for a free room).
func room_paid(cloud: Cloud) -> Dictionary:
	if paid.is_empty() or bool(paid.get("started", false)) or cloud == null:
		return {}
	return paid if paid_alive(paid, cloud.room_tid, cloud.joining_code(), cloud.join_state) else {}


## POST /v1/t/<tid>/invite (the host's INVITE ALL ONLINE, once): done(ok, data, err); "invited"
## (already done) counts as done.
func invite_all(done := Callable()) -> void:
	if paid.is_empty():
		return
	var tid := String(paid.tid)
	request("POST", "/v1/t/%s/invite" % tid, {}, func(ok: bool, data: Dictionary, err: String) -> void:
		if (ok or err == "invited") and String(paid.get("tid", "")) == tid:
			paid.invited = true
		if done.is_valid():
			done.call(ok, data, err))


## The roster START sends: the room's seated players [{id, team}] (team 0 BLUE, 1 ORANGE), in their
## places' order, at most `size` a team.
static func roster_from(members: Array, size: int) -> Array:
	var seated: Array = []
	for m: Variant in members:
		if m is Dictionary and String((m as Dictionary).get("id", "")) != "" and int((m as Dictionary).get("team", -1)) in [0, 1]:
			seated.append(m)
	seated.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.get("slot", 0)) < int(b.get("slot", 0)))
	var out: Array = []
	var per := [0, 0]
	for d: Dictionary in seated:
		var team := int(d.team)
		if per[team] < size:
			per[team] += 1
			out.append({"id": String(d.id), "team": team})
	return out


## The names of the players "unpaid" names (`ids`), from the room's members.
static func unpaid_names(ids: Variant, members: Array) -> String:
	var names := PackedStringArray()
	if ids is Array:
		for id: Variant in ids:
			var who := "PLAYER"
			for m: Variant in members:
				if m is Dictionary and String((m as Dictionary).get("id", "")) == String(id):
					who = String((m as Dictionary).get("name", "PLAYER"))
			names.append(who)
	return ", ".join(names)


## POST /v1/t/<tid>/start (the host's START in a paid room) with the roster: on ok the challenge is
## started (its pot held) and done(ok, data, err) starts the match; "unpaid": data.ids.
func start_challenge(roster: Array, done := Callable()) -> void:
	if paid.is_empty():
		return
	var tid := String(paid.tid)
	request("POST", "/v1/t/%s/start" % tid, {"roster": roster}, func(ok: bool, data: Dictionary, err: String) -> void:
		if ok:
			_set_coins(int(data.get("coins", coins)))      # (the host's own fee is taken now, at START)
		if ok and String(paid.get("tid", "")) == tid and not bool(paid.get("started", false)):
			paid.players = roster.size()
			_mark_started()
		if done.is_valid():
			done.call(ok, data, err))


func _beat(delta: float) -> void:
	if paid.is_empty() or not bool(paid.get("started", false)) or bool(paid.get("reported", false)) or _lobby_shown():
		return
	if bool(paid.get("beat_over", false)):
		return
	if Time.get_ticks_msec() - int(paid.get("started_ms", 0)) > MATCH_MAX_MS:
		return
	_beat_t -= delta
	if _beat_t <= 0.0:
		_beat_t = BEAT_S
		var tid := String(paid.tid)
		request("POST", "/v1/t/%s/beat" % tid, {}, func(ok: bool, data: Dictionary, err: String) -> void:
			if beat_ends(ok, data, err) and String(paid.get("tid", "")) == tid:
				paid.beat_over = true)


## Whether a /beat answer ends the beats: the challenge no longer "started" (decided, refunded), or
## this phone not one of its roster's (403 "player"), or the challenge gone (404 "none").
static func beat_ends(ok: bool, data: Dictionary, err: String) -> bool:
	if ok:
		return String(data.get("state", "started")) != "started"
	return err in ["state", "player", "none", "closed"]


## Whether this phone's match is a paid challenge's whose result is still to be sent (the results
## screen then reports it and shows the outcome line).
func result_due() -> bool:
	return not paid.is_empty() and bool(paid.get("started", false)) and not bool(paid.get("reported", false))


## The side a results screen reports as the winner (win_team): this player's side (`my_team`, 0
## BLUE, 1 ORANGE) when it won, the other when it lost; -1 for a draw, no result, or a match this
## phone's Guard voided (its vote is dropped anyway: cheat).
static func win_team(won: bool, draw: bool, invalid: bool, my_team: int) -> int:
	if invalid or draw or not my_team in [0, 1]:
		return -1
	return my_team if won else 1 - my_team


## The outcome line of a paid challenge: the prize this player won, ENTRY LOST, the fee back, or
## WAITING_LINE while it is not decided. state: the challenge's ("open", "started", "done",
## "refunded"), outcome its {win_team, prize_each, winners, why} ({} before), my_st this player's
## entry ("won", "lost", "refunded", ...; "" when not known), my_prize what it won (GET /v1/t/<tid>'s
## me.prize: one winner may get the coins a share leaves over; -1 when not known: prize_each).
static func outcome_line(state: String, outcome: Dictionary, my_st: String, me_id: String, fee: int, my_prize := -1) -> String:
	var winners: Array = outcome.get("winners", []) if outcome.get("winners") is Array else []
	if state == "refunded" or my_st == "refunded" or (not outcome.is_empty() and int(outcome.get("win_team", -1)) == -1):
		return "REFUNDED %d COINS" % fee
	if my_st == "won" or (state == "done" and winners.has(me_id)):
		return "+%d COINS WON" % (my_prize if my_prize > 0 else int(outcome.get("prize_each", 0)))
	if my_st == "lost" or state == "done":
		return "ENTRY LOST"
	return WAITING_LINE


## POST /v1/t/<tid>/result with this phone's view of the end, then the outcome line: on_line(text)
## with WAITING_LINE at once, the line once the server has decided (at /result, or by GET
## /v1/t/<tid> up to RESULT_TRIES times, RESULT_GAP_S apart), LATER_LINE after the last read.
func report_result(win: int, cheat: bool, on_line: Callable) -> void:
	if not result_due():
		return
	paid.reported = true
	var tid := String(paid.tid)
	var fee := int(paid.fee)
	var cloud := _cloud()
	var me := cloud.my_id if cloud else ""
	on_line.call(WAITING_LINE)
	request("POST", "/v1/t/%s/result" % tid, {"win_team": win, "cheat": cheat}, func(ok: bool, data: Dictionary, _err: String) -> void:
		if ok:
			_set_coins(int(data.get("coins", coins)))
		var oc: Dictionary = data.get("outcome", {}) if data.get("outcome") is Dictionary else {}
		if ok and bool(data.get("settled", false)) and not oc.is_empty():
			var line := outcome_line("refunded" if int(oc.get("win_team", -1)) == -1 else "done", oc, "", me, fee)
			if on_line.is_valid():
				on_line.call(line)
			if line.ends_with("WON"):
				_read_prize(tid, fee, me, on_line)     # (this player's own prize: a share's leftover coins)
			return
		_read_outcome(tid, fee, me, RESULT_TRIES, on_line))


## GET /v1/t/<tid> once, at once: the outcome line again with this player's own prize (me.prize).
func _read_prize(tid: String, fee: int, me: String, on_line: Callable) -> void:
	request("GET", "/v1/t/%s" % tid, null, func(ok: bool, data: Dictionary, _err: String) -> void:
		var line := page_line(data, me, fee) if ok else WAITING_LINE
		if line != WAITING_LINE and on_line.is_valid():
			on_line.call(line))


## The outcome line of a GET /v1/t/<tid> answer ({t, players, me}).
static func page_line(data: Dictionary, me: String, fee: int) -> String:
	var t: Dictionary = data.get("t", {}) if data.get("t") is Dictionary else {}
	var mine: Dictionary = data.get("me", {}) if data.get("me") is Dictionary else {}
	var oc: Dictionary = t.get("outcome", {}) if t.get("outcome") is Dictionary else {}
	return outcome_line(String(t.get("state", "")), oc, String(mine.get("st", "")), me, fee, int(mine.get("prize", -1)))


func _read_outcome(tid: String, fee: int, me: String, tries: int, on_line: Callable) -> void:
	if not on_line.is_valid():
		return
	if tries <= 0 or not is_inside_tree():
		on_line.call(LATER_LINE)
		return
	get_tree().create_timer(RESULT_GAP_S).timeout.connect(func() -> void:
		if not on_line.is_valid():
			return
		request("GET", "/v1/t/%s" % tid, null, func(ok: bool, data: Dictionary, _err: String) -> void:
			var line := page_line(data, me, fee) if ok else WAITING_LINE
			if line != WAITING_LINE:
				if on_line.is_valid():
					on_line.call(line)
				return
			_read_outcome(tid, fee, me, tries - 1, on_line)))


# ---------------------------------------------------------------- invites

## Takes /v1/lobby's invites: new ones (never one shown before) go first in `invites`.
func take_invites(list: Variant) -> void:
	if not list is Array:
		return
	var added := false
	for c: Variant in list:
		var card := clean_card(c)
		if card.is_empty() or _seen.has(String(card.tid)):
			continue
		_seen[String(card.tid)] = true
		invites.push_front(card)
		added = true
	if added:
		invites.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return int(a.invited) > int(b.invited))
		invites_changed.emit()


## Whether an invite may show now: somebody else's challenge (never this phone's own, never a
## blocked host's), PAID CHALLENGE INVITES on, this phone free (not in a room, a group, a search or
## a match: `busy`), and its INVITE ALL less than INVITE_TTL_MS ago (`now_ms`: the server's clock).
static func invite_shows(card: Dictionary, me: String, blocked: bool, on: bool, busy: bool, now_ms: int) -> bool:
	if not on or busy or blocked or card.is_empty():
		return false
	var host := String(card.get("host", ""))
	if host == "" or host == me:
		return false
	var at := int(card.get("invited", 0))
	return at <= 0 or now_ms - at <= INVITE_TTL_MS


## The invite to show now ({} none): the first of `invites` that may show (invite_shows), taken off
## the list; invites that can never show any more (too old, muted, blocked, own) go too.
func next_invite(busy: bool) -> Dictionary:
	var cloud := _cloud()
	var me := cloud.my_id if cloud else ""
	var on := bool(Game.settings.get("paid_invites", true))
	var now_ms := Cloud.unix_ms() + server_offset
	var keep: Array = []
	var found := {}
	for card: Dictionary in invites:
		var blocked := Game.is_blocked(String(card.host))
		if not on or blocked or String(card.host) == me or not invite_shows(card, me, false, true, false, now_ms):
			continue                     # (never: dropped)
		if found.is_empty() and invite_shows(card, me, blocked, on, busy, now_ms):
			found = card
		else:
			keep.append(card)
	if keep.size() != invites.size():
		invites = keep
		invites_changed.emit()
	return found
