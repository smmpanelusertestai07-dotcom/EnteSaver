extends RefCounted
## Unit tests of the game's server client (scripts/server_api.gd: the autoload Server) and the PAID
## CUSTOM parts around it (run from tests/run_tests.gd; no network: a fake transport answers each
## request at once, from `answers`, and keeps what was sent):
## - the signed text (LF lines, no LF at the end, the SHA-256 of the body's UTF-8 bytes, of "" for a
##   GET) and the headers: X-WA-Id, a time always newer than the last (next_ts), a signature that
##   Cloud.verify_signed takes over exactly that text (and no other), the base URL's own path in it;
## - 401 "hello": hello, then the call once more, never twice; 409 "ts": max(now, last + 1), once
##   more; 403 "closed" (the coins moved to another phone): no call any more, until DELETE MY DATA;
##   403 "blocked" (the admin panel's BLOCK): no call but one hello every BLOCKED_RETRY_S, whose
##   answer after an UNBLOCK lets the phone back in;
## - the lobby's poll only while the lobby shows, the app has the focus and the key exists;
## - CREATE ROOM's ENTRY FEE row (the server's fees: 5 ... 50 by default) and its lines; a PAID row marked by its room ID AND
##   host (never another host's room with the same ID); the roster START sends and "unpaid"'s names;
##   a room's ID asked at the server (/v1/t/open?code=); /t/create's body; /beat until the challenge
##   is no longer "started"; win_team (BLUE 0, ORANGE 1, -1); the outcome lines (this player's own
##   prize) and the report at the end; a /result with no answer sent again (RESULT_RESEND_S, then when
##   the app comes back to the foreground), the same vote, one at a time, until a 200 or a refusal a
##   re-send cannot change, and the results' lines those of the first try;
## - a paid room that closes or a join that ends before START: /cancel, /leave (also when the
##   window closes); a START that came first keeps it;
## - the invites shown: never muted, a blocked host's, this phone's own, too old or while busy;
## - the recovery code kept for its account only, never sent, dropped by I SAVED IT and by forget;
## - DELETE MY DATA with calls waiting: the account's answered "net", never sent (hello and CHECK
##   LAST PAYMENT let go), the settings' call kept;
## - BUY COINS: the packs, an order (POST /v1/buy), its state (pending, paid: both balances, expired),
##   the last order kept for CHECK LAST PAYMENT, the QR's SVG to a texture, the clock;
## - the prize banner's numbers (the pot, a team game's share, the count up);
## - THE TWO WALLETS: the balance and its WINNING part (diamonds) from every answer that carries
##   them, deposit = the rest, "--" until an answer said both, an old server's answers (winning 0),
##   an entry fee (deposit first), a prize (diamonds), a refund, a withdrawal;
## - RUNTIME SETTINGS (GET /v1/status's cfg): cleaned key by key (types, ranges, list sizes; the
##   defaults else), asked when the lobby shows and every CFG_REFRESH_S while it does (CFG_MAINT_S
##   in a maintenance, CFG_RETRY_S after no answer), a 503 "maintenance" / 403 "off" answer taken at
##   once and the settings asked again soon, UPDATE NEEDED against VERSION_CODE (the same as
##   export_presets.cfg's version/code) with a link to the download site only (UPDATE_HOSTS), the
##   switch of the direct path with players who are not friends, the server's account limit in
##   SERVER IS FULL; withdrawals closed while the server sells a coin for less than a diamond pays
##   out;
## - the welcome bonus: a ledger's "bonus" row due once per account and row, then kept as shown;
##   never once it went back (RESTORE COINS's bonus_back, a take-back row: one per player), and
##   COINS RESTORED says it went back;
## - RESTORE COINS waits while this account is in a paid room (in_paid_room: one made or joined
##   here, or the server's "active"; out of it when /leave or /cancel is answered): the server's
##   409 "busy" {mine: true} in words (YOU ARE IN A PAID ROOM ...);
## - a RESTORE COINS whose answer is slow or never comes: no WELCOME BONUS while its outcome is not
##   known (restore_pending), COINS RESTORED kept for whoever says it (restored, take_restored), the
##   ledger read after a lost answer says what the server did (restore_row: a "recover_in" row since
##   it was sent, and its take-back); none there RESTORE_SETTLE_MS after it was sent: not done; a
##   refusal holds nothing; DELETE MY DATA with one waiting leaves nothing behind;
## - the built-in packs are the server's own (server/src/config.js), every version name the same.
## The settings' version 10 (PAID CHALLENGE INVITES) is in tests/run_tests.gd's _test_settings_v6.

var t: Node
var sent: Array = []           # the fake transport's requests: {method, url, path, headers, body}
var answers: Array = []        # [code, Dictionary] for the next requests, in order (none left: no answer)
var hold := false              # the next requests wait for _release (a slow network): their callbacks in held
var held: Array = []
var cloud: Cloud               # this phone's identity in the tests (a key of its own)
var _kept_match: Array = []    # Game.online / Game.session before _match_on (_match_back)
const RECOVERY_TEST := "user://server_unit_recovery.json"
const CODE := "ABCD-EFGH-JKLM"
const ORDER_TEST := "user://server_unit_order.json"
const OID := "WA0123456789ABCDEF01234567"
const BONUS_TEST := "user://server_unit_bonus.json"
## A tiny valid SVG (three squares, like a QR's corners), base64 as /v1/buy sends qr_svg.
const QR_B64 := "PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSIyOSIgaGVpZ2h0PSIyOSIgdmlld0JveD0iMCAwIDI5IDI5Ij48cmVjdCB3aWR0aD0iMjkiIGhlaWdodD0iMjkiIGZpbGw9IiNmZmYiLz48cmVjdCB4PSIyIiB5PSIyIiB3aWR0aD0iNyIgaGVpZ2h0PSI3IiBmaWxsPSIjMDAwIi8+PHJlY3QgeD0iMjAiIHk9IjIiIHdpZHRoPSI3IiBoZWlnaHQ9IjciIGZpbGw9IiMwMDAiLz48cmVjdCB4PSIyIiB5PSIyMCIgd2lkdGg9IjciIGhlaWdodD0iNyIgZmlsbD0iIzAwMCIvPjwvc3ZnPg=="


## The lobby's visibility as the tests set it (ServerApi asks the scene tree otherwise).
class ShownServer extends ServerApi:
	var shown := true

	func _lobby_shown() -> bool:
		return shown


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me.cloud = Cloud.new()
	me.cloud._use_key(Crypto.new().generate_rsa(2048))
	me._signing()
	me._base_path()
	me._retries()
	me._closed()
	me._blocked()
	me._polling()
	me._fees()
	me._paid_rows()
	me._roster()
	me._calls()
	me._win_team()
	me._outcome()
	me._result_resend()
	me._follow_paid()
	me._invites()
	me._recovery()
	me._texts()
	me._buy()
	me._prize()
	me._wallets()
	me._cfg_clean()
	me._cfg_fetch()
	me._cfg_closed()
	me._cfg_priced()
	me._cfg_bad()
	me._forget_queue()
	me._version()
	me._bonus()
	me._bonus_back()
	me._restore_unknown()
	me._paid_room()
	me.cloud.free()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _transport(req: Dictionary, done: Callable) -> void:
	sent.append(req)
	if hold:
		held.append(done)
		return
	if answers.is_empty():
		done.call(0, "")
		return
	var a: Array = answers.pop_front()
	done.call(int(a[0]), JSON.stringify(a[1]))


## The requests held (hold) answered now, in order, from `answers` (none left: no answer); the calls
## they let go are answered at once again.
func _release() -> void:
	hold = false
	var list := held
	held = []
	for done: Callable in list:
		if answers.is_empty():
			done.call(0, "")
		else:
			var a: Array = answers.pop_front()
			done.call(int(a[0]), JSON.stringify(a[1]))


## A fresh client on the fake transport, signing with `cloud`. The runtime settings are held still
## (no GET /v1/status from _process) unless `cfg` (the settings' own tests).
func _api(shown := false, cfg := false) -> ServerApi:
	var api: ServerApi = ShownServer.new() if shown else ServerApi.new()
	api.transport = _transport
	api.identity = cloud
	api.recovery_path = RECOVERY_TEST
	api.bonus_path = BONUS_TEST
	if not cfg:
		api._cfg_t = 1.0e9
	sent.clear()
	answers.clear()
	hold = false
	held.clear()
	return api


## The paid room's own match on now (G1, ServerApi.paid_match_now): Game.online, and Game.session the
## client's identity (`cloud`, the relay's Cloud here) until _match_back. The challenge must be bound.
func _match_on() -> void:
	if _kept_match.is_empty():
		_kept_match = [Game.online, Game.session]
	Game.online = true
	Game.session = cloud


func _match_back() -> void:
	if not _kept_match.is_empty():
		Game.online = bool(_kept_match[0])
		Game.session = _kept_match[1]
		_kept_match = []


static func _headers(req: Dictionary) -> Dictionary:
	var h := {}
	for line: String in req.headers as PackedStringArray:
		h[line.get_slice(": ", 0)] = line.substr(line.find(": ") + 2)
	return h


func _signing() -> void:
	var empty_sha := "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
	var text := ServerApi.signed_text("GET", "/v1/lobby?since=5", 1700000000123, "")
	_check(text == "WA1\nGET\n/v1/lobby?since=5\n1700000000123\n" + empty_sha and not text.ends_with("\n"),
		"server: the signed text is WA1, method, path with its query, time, SHA-256 of the body (of \"\" for a GET), no LF at the end")
	var body := JSON.stringify({"name": "JOSÉ", "a": 1})
	var ctx := HashingContext.new()
	ctx.start(HashingContext.HASH_SHA256)
	ctx.update(body.to_utf8_buffer())
	_check(ServerApi.signed_text("POST", "/v1/x", 1, body).ends_with(ctx.finish().hex_encode()),
		"server: the body's hash is the SHA-256 of its UTF-8 bytes as sent")
	_check(ServerApi.next_ts(1000, 999) == 1000 and ServerApi.next_ts(1000, 1000) == 1001 and ServerApi.next_ts(5, 1000) == 1001,
		"server: a request's time is the clock, always above the last one sent")
	var api := _api()
	answers = [[200, {"ok": true, "coins": 5}], [200, {"ok": true, "coins": 5}], [200, {"ok": true, "v": 1}]]
	api.request("POST", "/v1/t/abc/join", {"b": 1, "a": "é"})
	api.request("GET", "/v1/me", null)
	api.request("GET", ServerApi.STATUS_PATH, null)
	var post: Dictionary = sent[0]
	var get_req: Dictionary = sent[1]
	var h := _headers(post)
	var h2 := _headers(get_req)
	var ts := int(h.get("X-WA-Ts", "0"))
	var signed := ServerApi.signed_text("POST", ServerApi.base_path() + "/v1/t/abc/join", ts, String(post.body))
	_check(String(post.method) == "POST" and String(h.get("X-WA-Id", "")) == cloud.my_id and ts > 0
		and Cloud.verify_signed(cloud.public_key_pem(), signed, String(h.get("X-WA-Sig", ""))),
		"server: a POST carries the id, the time and a signature Cloud.verify_signed takes over the signed text")
	_check(not Cloud.verify_signed(cloud.public_key_pem(), signed.replace("/join", "/leave"), String(h.get("X-WA-Sig", ""))),
		"server: the signature covers the path (another path does not verify)")
	_check(String(h.get("Content-Type", "")) == "application/json" and not h2.has("Content-Type")
		and String(get_req.body) == "" and Cloud.verify_signed(cloud.public_key_pem(),
			ServerApi.signed_text("GET", ServerApi.base_path() + "/v1/me", int(h2.get("X-WA-Ts", "0")), ""), String(h2.get("X-WA-Sig", ""))),
		"server: a GET has no body (the hash of \"\") and no Content-Type")
	_check(int(h2.get("X-WA-Ts", "0")) > ts, "server: the next request's time is newer, even in the same millisecond")
	_check(not _headers(sent[2]).has("X-WA-Sig") and not _headers(sent[2]).has("X-WA-Id"), "server: GET /v1/status is not signed")
	_check(String(post.url) == ServerApi.base_url() + "/v1/t/abc/join", "server: the URL is the base URL and the path")
	var nokey := Cloud.new()
	api.identity = nokey
	sent.clear()
	var said := []
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: said.append([ok, err]))
	_check(sent.is_empty() and said == [[false, "net"]], "server: without a key nothing is sent (answered as no answer)")
	nokey.free()
	api.free()


func _base_path() -> void:
	var was := OS.get_environment("LW_SERVER_URL")
	OS.set_environment("LW_SERVER_URL", "https://x.test/api/")
	var api := _api()
	answers = [[200, {"ok": true}]]
	api.request("GET", "/v1/me", null)
	var req: Dictionary = sent[0] if not sent.is_empty() else {}
	var h := _headers(req)
	_check(ServerApi.base_url() == "https://x.test/api" and ServerApi.base_path() == "/api" and String(req.get("url", "")) == "https://x.test/api/v1/me"
		and String(req.get("path", "")) == "/api/v1/me" and Cloud.verify_signed(cloud.public_key_pem(),
			ServerApi.signed_text("GET", "/api/v1/me", int(h.get("X-WA-Ts", "0")), ""), String(h.get("X-WA-Sig", ""))),
		"server: LW_SERVER_URL sets the base URL; its own path starts the signed path")
	if was != "":
		OS.set_environment("LW_SERVER_URL", was)
	else:
		OS.unset_environment("LW_SERVER_URL")
	_check(ServerApi.base_url() == (was.trim_suffix("/") if was != "" else ServerApi.DEAD_BASE_URL), "server: the base URL back")
	api.free()


func _retries() -> void:
	ServerApi.drop_recovery(RECOVERY_TEST)
	var api := _api()
	var got := []
	var hello_ok := {"ok": true, "id": cloud.my_id, "coins": 200, "fresh": true, "recovery": CODE, "daily": 50, "now": 1}
	answers = [[401, {"ok": false, "err": "hello"}], [200, hello_ok], [200, {"ok": true, "coins": 200, "ledger": [], "now": 2}],
		[200, {"ok": true, "coins": 200, "ledger": [], "now": 3}]]
	api.fetch_me(func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	var paths := sent.map(func(r: Dictionary) -> String: return String(r.path).trim_prefix(ServerApi.base_path()))
	_check(paths.slice(0, 3) == ["/v1/me", ServerApi.HELLO_PATH, "/v1/me"] and got == [[true, ""]],
		"server: 401 hello -> hello, then the call once more (%s)" % str(paths))
	_check(paths.size() == 4 and paths[3] == "/v1/me", "server: a new account (fresh): its ledger read too (the welcome bonus)")
	var hb: Variant = JSON.parse_string(String(sent[1].body)) if sent.size() > 1 else null
	_check(hb is Dictionary and String((hb as Dictionary).get("pk", "")) == cloud.public_key_pem() and (hb as Dictionary).has("name")
		and (hb as Dictionary).has("ver"), "server: hello carries the public key, the name and the version")
	_check(api.hello_ok and api.fresh and api.coins == 200 and api.daily == 50, "server: hello's coins, fresh and daily coins are kept")
	_check(ServerApi.kept_recovery(cloud.my_id, RECOVERY_TEST) == CODE, "server: the first hello's recovery code is kept on this phone")
	got.clear()
	sent.clear()
	answers = [[401, {"ok": false, "err": "hello"}], [200, hello_ok.merged({"fresh": false}, true)], [401, {"ok": false, "err": "hello"}], [200, {"ok": true}]]
	api.fetch_me(func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(sent.size() == 3 and got == [[false, "hello"]], "server: a second 401 is an answer, not another hello")
	got.clear()
	sent.clear()
	answers = [[409, {"ok": false, "err": "ts", "now": 5000000000000, "last": 5000000000005}], [200, {"ok": true}]]
	api.request("GET", "/v1/lobby?since=0", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	var t0 := int(_headers(sent[0]).get("X-WA-Ts", "0"))
	var t1 := int(_headers(sent[1]).get("X-WA-Ts", "0")) if sent.size() > 1 else 0
	_check(sent.size() == 2 and t1 > 5000000000005 and t1 > t0 and got == [[true, ""]], "server: 409 ts -> a newer time (above the server's last), once more")
	got.clear()
	sent.clear()
	answers = [[409, {"ok": false, "err": "ts"}], [409, {"ok": false, "err": "ts"}], [200, {"ok": true}]]
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(sent.size() == 2 and got == [[false, "ts"]], "server: a second 409 is an answer")
	got.clear()
	sent.clear()
	answers = []
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(got == [[false, "net"]] and ServerApi.err_text("net") == ServerApi.NO_ANSWER, "server: no answer is \"net\": SERVER NOT REACHABLE")
	api.free()


## 403 "blocked" (the admin panel's BLOCK; UNBLOCK opens the account again): closed as for "closed"
## (the calls waiting answered "blocked", ACCOUNT BLOCKED; no poll, no hello every HELLO_RETRY_S:
## an older game asked every 20-39 s), but one hello every BLOCKED_RETRY_S while the lobby shows,
## whose answer lets the phone back in once it is unblocked.
func _blocked() -> void:
	var api := _api(true) as ShownServer
	api.hello_ok = true
	var got := []
	answers = [[403, {"ok": false, "err": "blocked"}]]
	api._busy = true                     # (two calls queued behind one in flight)
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	api.request("GET", "/v1/t/open", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	api._busy = false
	api._pump()
	_check(api.closed and api.account_blocked and sent.size() == 1 and got == [[false, "blocked"], [false, "blocked"]] and api.coins == -1
		and ServerApi.err_text("blocked") == "ACCOUNT BLOCKED", "server: 403 blocked: closed, the calls waiting answered \"blocked\" (ACCOUNT BLOCKED)")
	for _k in 60:
		api._process(1.0)                # (a minute of the lobby: polls and hellos would be due)
	api.hello()
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(sent.size() == 1 and got.size() == 3 and got[2] == [false, "blocked"] and not api.reachable(),
		"server: blocked: nothing is sent meanwhile (%d)" % sent.size())
	answers = [[403, {"ok": false, "err": "blocked"}]]
	var waited := 60
	while sent.size() == 1 and waited < 2 * int(ServerApi.BLOCKED_RETRY_S):
		api._process(10.0)
		waited += 10
	_check(sent.size() == 2 and absi(waited - int(ServerApi.BLOCKED_RETRY_S)) <= 10 and String(sent[1].path).ends_with(ServerApi.HELLO_PATH) and api.closed and api.account_blocked,
		"server: blocked: one hello BLOCKED_RETRY_S later (%d sent after %d s), still blocked" % [sent.size(), waited])
	for _k in 30:
		api._process(10.0)               # (5 minutes more: nothing)
	answers = [[200, {"ok": true, "coins": 7, "fresh": false, "recovery": "", "daily": 0}]]
	var before := sent.size()
	while sent.size() == 2 and waited < 4 * int(ServerApi.BLOCKED_RETRY_S):
		api._process(10.0)
		waited += 10
	_check(before == 2 and sent.size() == 3 and not api.closed and not api.account_blocked and api.hello_ok and api.coins == 7,
		"server: UNBLOCK: the next hello's answer lets the phone back in (%d sent, %d coins)" % [sent.size(), api.coins])
	api.free()


func _polling() -> void:
	_check(ServerApi.should_poll(true, true, true) and not ServerApi.should_poll(false, true, true)
		and not ServerApi.should_poll(true, false, true) and not ServerApi.should_poll(true, true, false),
		"server: the lobby's poll needs the lobby shown, the focus and the key")
	var api := _api(true) as ShownServer
	var lobby_ok := {"ok": true, "coins": 120, "active": "", "invites": [], "now": 1000}
	answers = [[200, {"ok": true, "coins": 120, "fresh": false, "recovery": "", "daily": 0, "now": 1}], [200, lobby_ok]]
	api._process(0.1)
	_check(sent.size() == 1 and String(sent[0].path).ends_with(ServerApi.HELLO_PATH) and api.hello_ok, "server: the lobby on screen: hello first")
	api._process(0.1)
	_check(sent.size() == 2 and String(sent[1].path).ends_with("/v1/lobby?since=0") and api.coins == 120, "server: then GET /v1/lobby soon")
	answers = [[200, lobby_ok], [200, lobby_ok]]
	api._process(ServerApi.POLL_S - 1.0)
	var n := sent.size()
	api._process(1.5)
	_check(n == 2 and sent.size() == 3 and String(sent[2].path).ends_with("/v1/lobby?since=1000"), "server: every POLL_S, since the server's last time")
	api.shown = false
	api._process(100.0)
	_check(sent.size() == 3, "server: no poll while the lobby is not on screen")
	api.shown = true
	api.notification(Node.NOTIFICATION_APPLICATION_FOCUS_OUT)
	api._process(100.0)
	_check(sent.size() == 3, "server: no poll without the focus")
	api.notification(Node.NOTIFICATION_APPLICATION_FOCUS_IN)
	api._process(0.5)
	var soon := sent.size()
	api._process(0.6)
	_check(soon == 3 and sent.size() == 4, "server: back in focus, the poll comes within a second")
	answers = []
	api._process(ServerApi.POLL_S + 1.0)
	_check(api.coins == -1 and ServerApi.coins_text(api.coins) == "--", "server: no answer, the coins read \"--\"")
	var nokey := Cloud.new()
	api.identity = nokey
	sent.clear()
	api._process(100.0)
	_check(sent.is_empty(), "server: no key yet, no poll")
	nokey.free()
	api.free()


func _fees() -> void:
	var api := _api()
	_check(api.fee_choices() == [0, 5, 10, 20, 30, 40, 50] and ServerApi.FEES == [5, 10, 20, 30, 40, 50] and api.fees() == ServerApi.FEES,
		"server: the fees are 5, 10, 20, 30, 40 and 50 (the defaults, until the server says others)")
	_check(api.create_fees(true) == [5, 10, 20, 30, 40, 50] and api.create_fees(false).is_empty(),
		"server: CREATE on PAID CUSTOM offers 5 .. 50 (no FREE), on CUSTOM ROOM no fee")
	_check(api.pick_fee(20) == 20 and api.pick_fee(0) == 10 and api.pick_fee(7) == 10, "server: the draft's fee kept while offered, else 10")
	api.set_cfg(ServerApi.clean_cfg({"fees": [25, 15, 100]}))
	_check(api.create_fees(true) == [15, 25, 100] and api.fee_choices() == [0, 15, 25, 100] and api.pick_fee(20) == 25 and api.pick_fee(100) == 100,
		"server: the owner's fees (cfg.fees, in rising order) are the ones offered; a fee no longer offered: the second one")
	api.set_cfg(ServerApi.clean_cfg({"fees": [40]}))
	_check(api.pick_fee(5) == 40, "server: one fee offered: that one")
	api.free()
	var lf := LobbyFriends.new(null)
	lf.room_draft.page = "room"
	lf.room_draft.fee = 20
	lf.room_draft.paid = true
	lf.room_draft.size = 2
	var page := RoomCreate.build(lf)
	var texts := []
	for n: int in ServerApi.FEES:
		var r := page.find_child("RoomFee_%d" % n, true, false) as Button
		texts.append(r.text if r else "?")
	var on20 := page.find_child("RoomFee_20", true, false) as Button
	var line := page.find_child("RoomFeeLine", true, false) as Label
	_check(texts == ["5", "10", "20", "30", "40", "50"] and on20 != null and bool(on20.get_meta("on"))
		and page.find_child("RoomFee_0", true, false) == null, "server: the paid create page's ENTRY FEE row (%s), the draft's fee chosen, no FREE" % str(texts))
	_check(line != null and line.text == RoomCreate.fee_line(20, 2) and line.text.contains("UP TO 80 DIAMONDS") and RoomCreate.fee_line(0, 2) == RoomCreate.FREE_LINE,
		"server: the line under it says the pool of a full room, in diamonds (a prize goes to the WINNING wallet)")
	_check(RoomCreate.create_caption(0) == "CREATE ROOM" and RoomCreate.create_caption(20) == "CREATE PAID ROOM"
		and RoomCreate.fee_line(20, 2).contains("ONLY WHEN THE MATCH STARTS"), "server: CREATE PAID ROOM pays nothing: the host's fee is taken at START")
	page.free()
	# the server's own fees (Server.cfg): the row offers them
	Server.set_cfg(ServerApi.clean_cfg({"fees": [15, 25, 60]}))
	lf.room_draft.fee = 25
	page = RoomCreate.build(lf)
	_check(page.find_child("RoomFee_15", true, false) != null and page.find_child("RoomFee_60", true, false) != null
		and page.find_child("RoomFee_5", true, false) == null and bool((page.find_child("RoomFee_25", true, false) as Button).get_meta("on")),
		"server: the create page's fee row is the server's fees (cfg.fees)")
	page.free()
	Server.set_cfg(ServerApi.default_cfg())
	# the free tab's create page: no fee row, whatever fee a paid draft left
	lf.room_draft.paid = false
	page = RoomCreate.build(lf)
	_check(page.find_child("RoomFee_20", true, false) == null and page.find_child("RoomFeeLine", true, false) == null,
		"server: a free room's create page has no ENTRY FEE row")
	page.free()


func _paid_rows() -> void:
	var host_a := "a".repeat(32)
	var host_b := "b".repeat(32)
	var raw := {"tid": "t1", "host": host_a, "host_name": "anna", "name": "the pit", "code": "123456", "fee": 20, "size": 2,
		"paid": 1, "total": 4, "pw": false, "rules": "", "created": 1, "invited": 0}
	var card_a := ServerApi.clean_card(raw)
	var other := raw.duplicate()
	other.tid = "t2"
	other.host = host_b
	var card_b := ServerApi.clean_card(other)
	_check(String(card_a.get("tid", "")) == "t1" and int(card_a.get("fee", 0)) == 20 and String(card_a.get("host_name", "")) == "ANNA",
		"server: a CARD is taken cleaned")
	_check(ServerApi.clean_card(raw.merged({"fee": 0}, true)).is_empty() and ServerApi.clean_card(raw.merged({"fee": -5}, true)).is_empty()
		and ServerApi.clean_card(raw.merged({"fee": ServerApi.FEE_MAX + 1}, true)).is_empty() and ServerApi.clean_card(raw.merged({"fee": "20"}, true)).is_empty()
		and ServerApi.clean_card(raw.merged({"fee": 2.5}, true)).is_empty() and ServerApi.clean_card(raw.merged({"size": 3}, true)).is_empty()
		and ServerApi.clean_card(raw.merged({"tid": ""}, true)).is_empty() and ServerApi.clean_card("x").is_empty(),
		"server: a CARD with no fee (or not a whole number in range), a size off the list or no tid is dropped")
	_check(int(ServerApi.clean_card(raw.merged({"fee": 7}, true)).get("fee", 0)) == 7,
		"server: a CARD's fee need not be one offered now (a room made before the owner changed the fees)")
	_check(String(ServerApi.paid_card([card_a, card_b], "123456", host_a).get("tid", "")) == "t1"
		and String(ServerApi.paid_card([card_a, card_b], "123456", host_b).get("tid", "")) == "t2"
		and ServerApi.paid_card([card_a], "123456", host_b).is_empty() and ServerApi.paid_card([card_a], "654321", host_a).is_empty(),
		"server: a row is PAID by its room ID and its host, never another host's room with the same ID")
	_check(ServerApi.paid_card([card_a, card_b], "123456", "").is_empty() and String(ServerApi.paid_card([card_a], "123456", "").get("tid", "")) == "t1",
		"server: a typed ID: the one challenge with it (two: neither)")
	_check(ServerApi.pool(20, 2) == 80 and ServerApi.pool(5, 1) == 10 and ServerApi.pool(50, 4) == 400, "server: the pool is the fee x every place")
	var saved: Array = Server.open_list
	Server.open_list = [card_a]
	var lf := LobbyFriends.new(null)
	var e := {"id": host_a, "code": "123456", "name": "THE PIT", "host": "ANNA", "size": 2, "filled": 1, "total": 4, "rules": "X",
		"pw": false, "sv": NetRooms.SIGNS, "playing": false, "full_rules": {}}
	var e2 := e.duplicate()
	e2.id = host_b
	var row := RoomList.row(lf, e)
	var row2 := RoomList.row(lf, e2)
	_check(int((row.get_meta("paid", {}) as Dictionary).get("fee", 0)) == 20 and (row2.get_meta("paid", {}) as Dictionary).is_empty(),
		"server: the list's row of that host's room carries its CARD (ENTRY 20), the other host's not")
	_check(RoomList.shown(e) != NetRooms.shown(e) and RoomList.shown(e2) == NetRooms.shown(e2) and Server.paid_tag("123456", host_a) == "|P20",
		"server: a PAID row is drawn again when the server's list marks it")
	row.free()
	row2.free()
	Server.open_list = saved


func _roster() -> void:
	var members := [{"id": "h", "name": "HOST", "team": 0, "slot": 0}, {"id": "p2", "name": "TWO", "team": 1, "slot": 2},
		{"id": "p1", "name": "ONE", "team": 0, "slot": 1}, {"id": "x", "name": "OUT", "team": -1, "slot": 5}, {"id": "", "team": 1, "slot": 3}]
	_check(ServerApi.roster_from(members, 2) == [{"id": "h", "team": 0}, {"id": "p1", "team": 0}, {"id": "p2", "team": 1}],
		"server: START's roster: the seated players in their places' order with their sides")
	_check(ServerApi.roster_from(members, 1) == [{"id": "h", "team": 0}, {"id": "p2", "team": 1}], "server: at most `size` a side")
	_check(ServerApi.unpaid_names(["p2", "zz"], members) == "TWO, PLAYER" and ServerApi.unpaid_names(null, members) == "",
		"server: \"unpaid\" names the players")
	_check(ServerApi.team_of(members, "p2") == 1 and ServerApi.team_of(members, "x") == -1 and ServerApi.team_of(members, "nobody") == -1,
		"server: this player's side in the room")
	var api := _api()
	api.paid = {"tid": "t9", "role": "host", "fee": 10, "code": "111111", "size": 2, "started": false}
	var got := []
	answers = [[409, {"ok": false, "err": "unpaid", "ids": ["p2"]}]]
	api.start_challenge(ServerApi.roster_from(members, 2), func(ok: bool, d: Dictionary, err: String) -> void: got.append([ok, err, d.get("ids")]))
	var body: Variant = JSON.parse_string(String(sent[0].body)) if not sent.is_empty() else null
	var sent_roster: Array = (body as Dictionary).get("roster", []) if body is Dictionary else []
	_check(String(sent[0].path).ends_with("/v1/t/t9/start") and sent_roster.map(func(r: Dictionary) -> String: return "%s:%d" % [r.id, int(r.team)])
		== ["h:0", "p1:0", "p2:1"] and got == [[false, "unpaid", ["p2"]]]
		and not bool(api.paid.started), "server: START sends the roster; \"unpaid\" comes with the ids, nothing starts")
	got.clear()
	answers = [[200, {"ok": true, "pot": 30}]]
	api.start_challenge([{"id": "h", "team": 0}, {"id": "p2", "team": 1}], func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(got == [[true, ""]] and bool(api.paid.started) and api.result_due(), "server: START taken: the challenge is this match's")
	api.free()


## 403 "closed": RESTORE COINS used this account's code on another phone; the calls waiting are
## answered, nothing is sent any more (no hello, no poll) until DELETE MY DATA (a new key).
func _closed() -> void:
	var api := _api(true) as ShownServer
	api.hello_ok = true
	var got := []
	answers = [[403, {"ok": false, "err": "closed"}]]
	api._busy = true                     # (two calls queued behind one in flight)
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	api.request("GET", "/v1/t/open", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	api._busy = false
	api._pump()
	_check(api.closed and sent.size() == 1 and got == [[false, "closed"], [false, "closed"]] and api.coins == -1,
		"server: 403 closed: this account is closed, the calls waiting answered \"closed\"")
	api._process(100.0)
	api.hello()
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(sent.size() == 1 and got.size() == 3 and got[2] == [false, "closed"] and not api.reachable(), "server: closed: nothing is sent any more")
	api.forget()
	answers = [[200, {"ok": true, "coins": 0, "fresh": true, "recovery": "", "daily": 0}]]
	api._process(1.5)
	_check(not api.closed and sent.size() == 3 and String(sent[1].path).ends_with(ServerApi.HELLO_PATH) and String(sent[2].path).ends_with("/v1/me"),
		"server: DELETE MY DATA (a new key): hello again (a new account: its ledger read)")
	api.free()


## /v1/t/open?code=, /t/create's body, hello's pk, the beats.
func _calls() -> void:
	var api := _api()
	var host := "e".repeat(32)
	var raw := {"tid": "c1", "host": host, "host_name": "EVA", "name": "R", "code": "555555", "fee": 30, "size": 1, "paid": 1, "invited": 0}
	api.open_list = [ServerApi.clean_card(raw.merged({"tid": "c0", "code": "999999"}, true)), ServerApi.clean_card(raw.merged({"tid": "old"}, true))]
	var got := []
	answers = [[200, {"ok": true, "list": [raw, raw.merged({"tid": "c2", "code": "111111"}, true), {"tid": 5}]}]]
	api.fetch_code("555555", func(ok: bool, list: Array) -> void: got.append([ok, list.size()]))
	var tids := api.open_list.map(func(c: Dictionary) -> String: return String(c.tid))
	_check(not sent.is_empty() and String(sent[0].path).ends_with("/v1/t/open?code=555555") and got == [[true, 1]] and tids == ["c0", "c1"],
		"server: a room's ID asked at the server: its challenges, also in the list's marks (%s)" % str(tids))
	_check(String(ServerApi.paid_card(api.open_list, "555555", host).get("tid", "")) == "c1", "server: then the fee is asked before the join")
	got.clear()
	answers = []
	api.fetch_code("555555", func(ok: bool, list: Array) -> void: got.append([ok, list.size()]))
	_check(got == [[false, 0]] and api.open_list.size() == 2, "server: no answer: the join goes on as before")
	sent.clear()
	answers = [[200, {"ok": true, "tid": "abcdef0123456789", "coins": 170}]]
	api.create_challenge({"code": "777777", "name": "  ", "size": 2, "fee": 30, "rules": "x".repeat(ServerApi.RULES_MAX + 1), "public": true, "pw": false})
	var body: Variant = JSON.parse_string(String(sent[0].body)) if not sent.is_empty() else null
	_check(body is Dictionary and String((body as Dictionary).name) == "ROOM" and String((body as Dictionary).rules) == ""
		and int((body as Dictionary).fee) == 30 and int((body as Dictionary).size) == 2 and String((body as Dictionary).code) == "777777",
		"server: /t/create's body: a name always (1 to 24 characters), rules only within 300")
	_check(String(api.paid.get("tid", "")) == "abcdef0123456789" and String(api.paid.get("role", "")) == "host" and api.coins == 170,
		"server: created: this phone hosts it")
	var hb := ServerApi.hello_body(cloud)
	_check(String(hb.ver).length() <= ServerApi.VER_MAX and String(hb.pk) == cloud.public_key_pem()
		and cloud.public_key_pem().sha256_text().left(32) == cloud.my_id, "server: hello's pk is the text the id is the hash of")
	var pem := cloud.public_key_pem()
	var lines := pem.split("\n")
	var b64_ok := lines.size() >= 3 and lines[-1] == ""
	for i in range(1, lines.size() - 2):
		b64_ok = b64_ok and lines[i].length() <= 64 and (lines[i].length() == 64 or i == lines.size() - 3)
	_check(pem.begins_with("-----BEGIN PUBLIC KEY-----\n") and pem.ends_with("-----END PUBLIC KEY-----\n") and pem.length() <= 600 and b64_ok
		and not pem.contains("\r"), "server: the pk is the canonical PEM (lines of 64, LF, a last LF, at most 600 characters)")
	_check(ServerApi.beat_ends(true, {"ok": true, "state": "done"}, "") and not ServerApi.beat_ends(true, {"ok": true, "state": "started"}, "")
		and ServerApi.beat_ends(false, {}, "state") and ServerApi.beat_ends(false, {}, "player") and not ServerApi.beat_ends(false, {}, "net")
		and not ServerApi.beat_ends(false, {}, "slow"), "server: the beats end once the challenge is no longer started")
	sent.clear()
	api.paid = {"tid": "b1", "role": "player", "code": "1", "fee": 5, "started": true, "started_ms": Time.get_ticks_msec(), "bound": true}
	answers = [[200, {"ok": true, "state": "started"}], [200, {"ok": true, "state": "refunded"}]]
	_match_on()
	api._beat_t = 0.0
	api._beat(0.1)
	api._beat(ServerApi.BEAT_S)
	api._beat(ServerApi.BEAT_S)
	_match_back()
	_check(sent.size() == 2 and String(sent[0].path).ends_with("/v1/t/b1/beat") and bool(api.paid.get("beat_over", false)),
		"server: /beat every BEAT_S while started, none once it is not")
	api.free()


func _win_team() -> void:
	_check(ServerApi.win_team(true, false, false, 0) == 0 and ServerApi.win_team(false, false, false, 0) == 1
		and ServerApi.win_team(true, false, false, 1) == 1 and ServerApi.win_team(false, false, false, 1) == 0,
		"server: the side that won as this screen shows it (BLUE 0, ORANGE 1)")
	_check(ServerApi.win_team(false, true, false, 0) == -1 and ServerApi.win_team(true, false, true, 1) == -1
		and ServerApi.win_team(true, false, false, -1) == -1, "server: a draw, INVALID or no side: -1")
	var tm := {"my_slot": 3, "roster": [{"slot": 0, "team": 0}, {"slot": 3, "team": 1}]}
	_check(ResultsScreen.paid_team(tm, 0) == 1 and ResultsScreen.paid_team({}, 1) == 1 and ResultsScreen.paid_team({}, -1) == -1,
		"server: the side reported: the team match's roster, else the room's")


func _outcome() -> void:
	var me := cloud.my_id
	var won := {"win_team": 1, "prize_each": 40, "winners": [me, "q"]}
	var lost := {"win_team": 0, "prize_each": 40, "winners": ["q"]}
	_check(ServerApi.outcome_line("done", won, "", me, 20) == "+40 DIAMONDS WON" and ServerApi.outcome_line("done", lost, "", me, 20) == "ENTRY LOST"
		and ServerApi.outcome_line("done", lost, "won", me, 20) == "+40 DIAMONDS WON" and ServerApi.outcome_line("done", won, "lost", "z", 20) == "ENTRY LOST",
		"server: +N DIAMONDS WON (a prize goes to the WINNING wallet) / ENTRY LOST")
	_check(ServerApi.outcome_line("refunded", {}, "", me, 20) == "ENTRY FEE 20 REFUNDED"
		and ServerApi.outcome_line("done", {"win_team": -1, "prize_each": 0, "winners": []}, "", me, 20) == "ENTRY FEE 20 REFUNDED"
		and ServerApi.outcome_line("started", {}, "refunded", me, 10) == "ENTRY FEE 10 REFUNDED", "server: ENTRY FEE N REFUNDED")
	_check(ServerApi.outcome_line("done", won, "won", me, 20, 41) == "+41 DIAMONDS WON" and ServerApi.outcome_line("done", won, "", me, 20, 0) == "+40 DIAMONDS WON",
		"server: the prize this player won (me.prize: a share's leftover coins too)")
	var page := {"t": {"state": "done", "outcome": won}, "players": [], "me": {"st": "won", "team": 1, "prize": 41}}
	_check(ServerApi.page_line(page, me, 20) == "+41 DIAMONDS WON" and ServerApi.page_line({"t": {"state": "started", "outcome": null}, "me": null}, me, 20) == ServerApi.WAITING_LINE
		and ServerApi.page_line({"t": {"state": "started"}, "me": {"st": "refunded", "prize": 0}}, me, 20) == "ENTRY FEE 20 REFUNDED",
		"server: GET /v1/t/<tid>'s line (left out of the roster at START: the fee back)")
	_check(ServerApi.outcome_line("started", {}, "paid", me, 20) == ServerApi.WAITING_LINE and ServerApi.outcome_line("", {}, "", me, 20) == ServerApi.WAITING_LINE
		and ServerApi.WAITING_LINE == "WAITING FOR THE RESULT...", "server: WAITING FOR THE RESULT... while it is not decided")
	var api := _api()
	api.paid = {"tid": "t5", "fee": 20, "role": "player", "code": "1", "started": true, "team": 1, "bound": true}
	var lines := []
	answers = [[200, {"ok": true, "settled": true, "outcome": won, "coins": 240}]]
	_match_on()
	api.report_result(1, false, func(x: String) -> void: lines.append(x))
	var body: Variant = JSON.parse_string(String(sent[0].body)) if not sent.is_empty() else null
	_check(String(sent[0].path).ends_with("/v1/t/t5/result") and body is Dictionary and int((body as Dictionary).win_team) == 1
		and (body as Dictionary).cheat == false, "server: /result carries the side that won and cheat")
	_check(lines == [ServerApi.WAITING_LINE, "+40 DIAMONDS WON"] and api.coins == 240 and not api.result_due(),
		"server: the outcome line: WAITING at once, the prize once settled")
	_check(sent.size() == 2 and String(sent[1].path).ends_with("/v1/t/t5") and String(sent[1].method) == "GET",
		"server: a prize won: the challenge read once for this player's own prize")
	api.report_result(0, false, func(x: String) -> void: lines.append(x))
	_check(sent.size() == 2 and lines.size() == 2, "server: one report a match")
	lines.clear()
	sent.clear()
	api.paid = {"tid": "t6", "fee": 20, "role": "player", "code": "1", "started": true, "team": 0, "bound": true}
	answers = [[200, {"ok": true, "settled": true, "outcome": won, "coins": 240}], [200, page.merged({"ok": true})]]
	api.report_result(0, false, func(x: String) -> void: lines.append(x))
	_match_back()
	_check(lines == [ServerApi.WAITING_LINE, "+40 DIAMONDS WON", "+41 DIAMONDS WON"], "server: then the line with this player's own prize (%s)" % str(lines))
	lines.clear()
	api._read_outcome("t5", 20, me, 0, func(x: String) -> void: lines.append(x))
	_check(lines == [ServerApi.LATER_LINE] and ServerApi.LATER_LINE.contains("COINS PAGE"), "server: the reads done, the line says the COINS page will show it")
	api.free()


## A /result the server did not answer (no network, a 5xx) goes again, the same vote, until the server
## has it: RESULT_RESEND_S after each try, then once more when the app comes back to the foreground; a
## 200 or a refusal no re-send changes ends it; never two out at once; DELETE MY DATA drops it. The
## results screen's lines stay those of the first try.
func _result_resend() -> void:
	var api := _api()
	api.paid = {"tid": "r1", "fee": 20, "role": "player", "code": "1", "started": true, "team": 1, "bound": true}
	var lines := []
	_match_on()
	api.report_result(1, false, func(x: String) -> void: lines.append(x))
	_check(sent.size() == 1 and String(sent[0].path).ends_with("/v1/t/r1/result") and not api.result_due()
		and lines == [ServerApi.WAITING_LINE, ServerApi.LATER_LINE], "resend: the first /result has no answer: the results' lines as ever (%s)" % str(lines))
	_check(api.result_out.has("r1") and int(api.result_out.r1.tries) == 1 and int(api.result_out.r1.at) > Time.get_ticks_msec(),
		"resend: the vote is kept, its next try RESULT_RESEND_S[0] later")
	api._resend_results(Time.get_ticks_msec() + int(ServerApi.RESULT_RESEND_S[0] * 1000.0) - 1000)
	_check(sent.size() == 1, "resend: not before its time")
	answers = [[500, {"ok": false, "err": "server"}]]
	api._resend_results(Time.get_ticks_msec() + int(ServerApi.RESULT_RESEND_S[0] * 1000.0) + 1000)
	_check(sent.size() == 2 and String(sent[1].path).ends_with("/v1/t/r1/result") and String(sent[1].body) == String(sent[0].body),
		"resend: the same vote again once its time came (%s)" % String(sent[1].body if sent.size() > 1 else ""))
	_check(int(api.result_out.r1.tries) == 2 and int(api.result_out.r1.at) > Time.get_ticks_msec() + int(ServerApi.RESULT_RESEND_S[0] * 1000.0),
		"resend: a 5xx: kept, the next try further off (RESULT_RESEND_S[1])")
	api.result_out.r1.at = 0
	answers = [[200, {"ok": true, "settled": false, "coins": 180, "win_coins": 0}]]
	api._process(0.0)
	_check(sent.size() == 3 and not api.result_out.has("r1") and api.coins == 180 and lines.size() == 2,
		"resend: _process sends it when its time comes; the server has it (200): no vote kept, its coins taken, no new line")
	api._resend_results(Time.get_ticks_msec() + 3600 * 1000)
	api.notification(Node.NOTIFICATION_APPLICATION_FOCUS_IN)
	api._resend_results(Time.get_ticks_msec() + 3600 * 1000)
	_check(sent.size() == 3, "resend: once the server has it, nothing more (later, or when the app comes back)")
	sent.clear()
	api.paid = {"tid": "r2", "fee": 20, "role": "host", "code": "2", "started": true, "team": 0, "bound": true}
	api.report_result(0, false, func(_x: String) -> void: pass)
	for i in ServerApi.RESULT_RESEND_S.size():
		api._resend_results(Time.get_ticks_msec() + int(ServerApi.RESULT_RESEND_S[i] * 1000.0) + 1000)
	api._resend_results(Time.get_ticks_msec() + 3600 * 1000)
	_check(sent.size() == 1 + ServerApi.RESULT_RESEND_S.size() and int(api.result_out.r2.at) == -1,
		"resend: no answer to %d tries: none more while the app stays (%d sent)" % [1 + ServerApi.RESULT_RESEND_S.size(), sent.size()])
	answers = [[403, {"ok": false, "err": "player"}]]
	api.notification(Node.NOTIFICATION_APPLICATION_FOCUS_IN)
	api._resend_results(Time.get_ticks_msec())
	_check(sent.size() == 2 + ServerApi.RESULT_RESEND_S.size() and not api.result_out.has("r2"),
		"resend: the app back in the foreground: once more at once; a refusal no re-send changes (403 player) ends it")
	api.notification(Node.NOTIFICATION_APPLICATION_FOCUS_IN)
	api._resend_results(Time.get_ticks_msec() + 3600 * 1000)
	_check(sent.size() == 2 + ServerApi.RESULT_RESEND_S.size(), "resend: ... and nothing after it")
	sent.clear()
	hold = true
	api.paid = {"tid": "r3", "fee": 20, "role": "player", "code": "3", "started": true, "team": 1, "bound": true}
	api.report_result(1, false, func(_x: String) -> void: pass)
	api.notification(Node.NOTIFICATION_APPLICATION_FOCUS_IN)
	api._resend_results(Time.get_ticks_msec() + 3600 * 1000)
	_check(sent.size() == 1 and held.size() == 1, "resend: one /result out at a time (a slow answer: none more meanwhile)")
	answers = [[200, {"ok": true, "settled": false, "coins": 240, "win_coins": 40}]]
	_release()
	api._resend_results(Time.get_ticks_msec() + 3600 * 1000)
	_check(sent.size() == 1 and api.result_out.is_empty() and api.coins == 240 and api.win_coins == 40,
		"resend: its answer a 200: done, its wallets taken")
	api.paid = {"tid": "r4", "fee": 20, "role": "player", "code": "4", "started": true, "team": 1, "bound": true}
	api.report_result(1, false, func(_x: String) -> void: pass)
	_check(api.result_out.has("r4"), "resend: a vote kept ..")
	api.forget()
	api._resend_results(Time.get_ticks_msec() + 3600 * 1000)
	_check(api.result_out.is_empty() and sent.size() == 2, "resend: .. DELETE MY DATA drops it (its key is gone)")
	sent.clear()
	api.paid = {"tid": "r5", "fee": 20, "role": "player", "code": "5", "started": true, "team": 1, "bound": true}
	api.report_result(1, false, func(_x: String) -> void: pass)
	hold = true
	api._resend_results(Time.get_ticks_msec() + int(ServerApi.RESULT_RESEND_S[0] * 1000.0) + 1000)
	api._resend_results(Time.get_ticks_msec() + 3600 * 1000)
	api._process(0.0)
	_check(sent.size() == 2 and held.size() == 1 and api._queue.is_empty() and bool(api.result_out.get("r5", {}).get("out", false)),
		"resend: a re-send out (a slow answer): none more meanwhile, however late (%d sent, %d queued)" % [sent.size(), api._queue.size()])
	answers = [[200, {"ok": true, "settled": false, "coins": 260, "win_coins": 40}]]
	_release()
	_check(sent.size() == 2 and api.result_out.is_empty() and api.coins == 260 and api.win_coins == 40,
		"resend: .. its answer a 200: done, its wallets taken, nothing sent after it (%d sent)" % sent.size())
	_match_back()
	api.free()


func _follow_paid() -> void:
	var api := _api()
	cloud.room_tid = "t7"
	api.paid = {"tid": "t7", "role": "host", "code": "111111", "fee": 10, "size": 1, "started": false}
	answers = [[200, {"ok": true, "coins": 300}]]
	api.follow_paid()
	_check(sent.is_empty() and not api.paid.is_empty(), "server: the host's paid room still open: nothing sent")
	cloud.room_tid = ""
	api.follow_paid()
	_check(sent.size() == 1 and String(sent[0].path).ends_with("/v1/t/t7/cancel") and api.paid.is_empty() and api.coins == 300,
		"server: the room closed before START: /cancel (every fee back)")
	sent.clear()
	cloud._join = {"code": "222222"}
	cloud.join_state = "in"
	cloud.group = {"members": [{"id": cloud.my_id, "team": 1, "slot": 2}]}
	api.paid = {"tid": "t8", "role": "player", "code": "222222", "fee": 10, "size": 2, "started": false}
	api.follow_paid()
	_check(sent.is_empty() and int(api.paid.get("team", -1)) == 1, "server: a player in the room: nothing sent, its side kept")
	cloud.join_state = "wrong"
	answers = [[200, {"ok": true, "coins": 310}]]
	api.follow_paid()
	_check(sent.size() == 1 and String(sent[0].path).ends_with("/v1/t/t8/leave") and api.paid.is_empty(), "server: a join that ended: /leave (the fee back)")
	sent.clear()
	cloud._join = {"code": "333333", "started": true}
	cloud.join_state = ""
	api.paid = {"tid": "t3", "role": "player", "code": "333333", "fee": 10, "size": 1, "started": false}
	api.follow_paid()
	_check(sent.is_empty() and not api.paid.is_empty(), "server: the room's START came (its host closed the room for the match): kept")
	api.match_starting(cloud)
	_check(bool(api.paid.get("started", false)), "server: the match starts: the challenge is this match's")
	cloud._join = {}
	cloud.group = {}
	cloud.room_tid = "t4"
	api.paid = {"tid": "t4", "role": "host", "code": "444444", "fee": 5, "size": 1, "started": false}
	answers = [[200, {"ok": true, "coins": 1}]]
	api.notification(Node.NOTIFICATION_WM_CLOSE_REQUEST)
	_check(sent.size() == 1 and String(sent[0].path).ends_with("/v1/t/t4/cancel"), "server: the window closes before START: /cancel")
	cloud.room_tid = ""
	var quit := [0]
	api.paid = {}
	api.leave_then(func() -> void: quit[0] += 1)
	_check(quit[0] == 1, "server: QUIT without a paid room quits at once")
	_check(ServerApi.paid_alive({"role": "host", "tid": "a"}, "a", "", "") and not ServerApi.paid_alive({"role": "host", "tid": "a"}, "b", "", "")
		and ServerApi.paid_alive({"role": "player", "code": "1"}, "", "1", "asking") and not ServerApi.paid_alive({"role": "player", "code": "1"}, "", "2", "in")
		and not ServerApi.paid_alive({}, "a", "1", "in"), "server: a paid challenge follows its room (host: the tid; player: the ID and the join)")
	api.free()


func _invites() -> void:
	var now := Cloud.unix_ms()
	var card := {"tid": "t1", "host": "h1", "invited": now - 1000}
	_check(ServerApi.invite_shows(card, "me", false, true, false, now), "server: an invite shows")
	_check(not ServerApi.invite_shows(card, "me", false, false, false, now), "server: muted: no invite")
	_check(not ServerApi.invite_shows(card, "me", true, true, false, now), "server: a blocked host's: no invite")
	_check(not ServerApi.invite_shows(card, "me", false, true, true, now), "server: in a room, group, search or match: no invite")
	_check(not ServerApi.invite_shows(card, "h1", false, true, false, now), "server: never this phone's own")
	_check(not ServerApi.invite_shows(card.merged({"invited": now - ServerApi.INVITE_TTL_MS - 1}, true), "me", false, true, false, now)
		and ServerApi.invite_shows(card.merged({"invited": 0}, true), "me", false, true, false, now), "server: an invite older than INVITE_TTL_MS: none")
	var api := _api()
	var host_ok := "c".repeat(32)
	var host_blocked := "d".repeat(32)
	var raw := {"tid": "i1", "host": host_ok, "host_name": "CARL", "name": "ROOM", "code": "121212", "fee": 10, "size": 1, "invited": now}
	api.take_invites([raw, raw, raw.merged({"tid": "i2", "host": host_blocked}, true), raw.merged({"tid": "i3", "host": cloud.my_id}, true),
		raw.merged({"tid": "i4", "fee": 0}, true)])
	_check(api.invites.size() == 3, "server: invites taken once each, well-formed only")
	api.take_invites([raw])
	_check(api.invites.size() == 3, "server: an invite shown before never comes back")
	var saved_settings: Dictionary = Game.settings.duplicate(true)
	var saved_blocked: Array = (Game.profile.blocked as Array).duplicate(true)
	Game.settings.paid_invites = true
	Game.profile.blocked = [{"id": host_blocked, "name": "DAN", "t": 0}]
	var got := api.next_invite(true)
	_check(got.is_empty() and api.invites.size() == 1 and String(api.invites[0].tid) == "i1",
		"server: busy: none shows; a blocked host's and this phone's own are dropped")
	got = api.next_invite(false)
	_check(String(got.get("tid", "")) == "i1" and api.invites.is_empty(), "server: free: the invite shows, one at a time")
	api.take_invites([raw.merged({"tid": "i5"}, true)])
	Game.settings.paid_invites = false
	got = api.next_invite(false)
	_check(got.is_empty() and api.invites.is_empty(), "server: PAID CHALLENGE INVITES off (MUTE): none shows")
	Game.settings = saved_settings
	Game.profile.blocked = saved_blocked
	_check(Game.DEFAULT_SETTINGS.paid_invites == true and "paid_invites" in Game.BOOL_SETTINGS and "paid_invites" in SettingsPanel.TAB_KEYS[4],
		"server: PAID CHALLENGE INVITES is a setting, on by default, on Settings > ONLINE")
	Game._apply_saved_settings({"settings_version": 9, "paid_invites": false})
	var migrated := bool(Game.settings.paid_invites)
	Game._apply_saved_settings({"settings_version": 10, "paid_invites": false})
	var kept := bool(Game.settings.paid_invites)
	Game.settings = saved_settings
	_check(migrated and not kept, "server: a settings file before version 10 starts with the invites on; a newer one keeps its choice")
	api.free()


func _recovery() -> void:
	var path := RECOVERY_TEST
	ServerApi.drop_recovery(path)
	_check(ServerApi.kept_recovery("id1", path) == "", "server: no recovery code kept at first")
	_check(ServerApi.keep_recovery(CODE, "id1", path) and ServerApi.kept_recovery("id1", path) == CODE
		and ServerApi.kept_recovery("id2", path) == "" and ServerApi.kept_recovery("", path) == "",
		"server: the recovery code is kept for its own account only")
	ServerApi.drop_recovery(path)
	_check(ServerApi.kept_recovery("id1", path) == "" and not FileAccess.file_exists(path) and not FileAccess.file_exists(path + ".bak"),
		"server: I SAVED IT drops it from this phone")
	# hello keeps it; no request ever carries it; forget drops it
	var api := _api()
	answers = [[200, {"ok": true, "coins": 200, "fresh": true, "recovery": CODE, "daily": 0, "now": 1}], [200, {"ok": true, "coins": 200, "ledger": []}],
		[200, {"ok": true, "coins": 200}], [200, {"ok": true, "coins": 200, "ledger": []}], [200, {"ok": true, "coins": 200}],
		[200, {"ok": true, "coins": 200, "win_coins": 0, "ledger": []}]]
	api.hello()
	api.poll_lobby()
	api.fetch_me()
	api.recover("WXYZ-WXYZ-WXYZ")
	var leaked := false
	for r: Dictionary in sent:
		if String(r.url).contains("ABCD") or String(r.body).contains(CODE) or " ".join(r.headers as PackedStringArray).contains(CODE):
			leaked = true
	var paths := sent.map(func(r: Dictionary) -> String: return String(r.path).trim_prefix(ServerApi.base_path()))
	_check(ServerApi.kept_recovery(cloud.my_id, path) == CODE and sent.size() == 6 and not leaked, "server: the kept recovery code is never sent (%s)" % str(paths))
	_check(paths.size() == 6 and paths[4] == "/v1/recover" and String(sent[4].body).contains("WXYZ-WXYZ-WXYZ") and paths[5] == "/v1/me",
		"server: RESTORE COINS sends only the code typed; both wallets read after it")
	api.forget()
	_check(ServerApi.kept_recovery(cloud.my_id, path) == "" and api.coins == -1 and api.paid.is_empty() and api.invites.is_empty(),
		"server: DELETE MY DATA forgets the coins shown and the recovery code")
	api.free()
	_check(ServerApi.clean_code("abcd efgh-jklm") == CODE and ServerApi.clean_code("ABCD-EFGH-JKL") == "" and ServerApi.clean_code("") == "",
		"server: a typed recovery code is taken in any case, with any spaces and dashes")
	_check(ServerApi.clean_code("ABCD-EFGH-JKL1") == "" and ServerApi.clean_code("ABCD-EFGH-JKLO") == "" and ServerApi.clean_code("ABCD_EFGH_JKLM") == "",
		"server: a recovery code has the server's letters only (no digits, no I or O)")


func _texts() -> void:
	_check(LobbyCoins.fee_text(20) == "ENTRY FEE 20 COINS. The winners share the prize pool as diamonds. Every fee comes back if the match does not start or no result is agreed."
		and LobbyCoins.fee_text(20).ends_with(LobbyCoins.FEE_RULES) and not LobbyCoins.FEE_RULES.contains("20"),
		"server: a paid room's fee in coins, then what happens to it in whole sentences (the prize in diamonds, the refund)")
	_check(ServerApi.err_text("coins") == "NOT ENOUGH COINS" and ServerApi.err_text("busy") == "YOU ARE ALREADY IN A PAID CHALLENGE"
		and ServerApi.err_text("full") == "ROOM FULL" and ServerApi.err_text("unpaid") == "SOME PLAYERS HAVE NOT PAID"
		and ServerApi.err_text("state") == "THIS CHALLENGE IS CLOSED" and ServerApi.err_text("slow") == "TOO MANY REQUESTS, TRY LATER"
		and ServerApi.err_text("accounts") == "TOO MANY REQUESTS, TRY LATER" and ServerApi.err_text("invited") == "ALREADY INVITED"
		and ServerApi.err_text("soon") == "PAYMENT COMING SOON" and ServerApi.err_text("whatever") == "SERVER NOT REACHABLE" and ServerApi.err_text("") == ""
		and ServerApi.err_text("code") == "CODE NOT FOUND" and ServerApi.err_text("self") == "THIS IS YOUR OWN CODE"
		and ServerApi.err_text("closed") == "COINS MOVED TO ANOTHER PHONE", "server: every error code in words (design/SERVER.txt)")
	var others := ["bad", "big", "route", "method", "server", "none", "host", "player"].map(func(e: String) -> String: return ServerApi.err_text(e))
	_check(others.all(func(x: String) -> bool: return x == ServerApi.NO_ANSWER), "server: the other codes: SERVER NOT REACHABLE")
	_check(LobbyCoins.restore_error("code") == "CODE NOT FOUND" and LobbyCoins.restore_error("self") == "THIS IS YOUR OWN CODE"
		and LobbyCoins.restore_error("busy").begins_with("THAT PHONE IS IN A PAID CHALLENGE") and LobbyCoins.restore_error("bad") == "THAT CODE DID NOT WORK"
		and LobbyCoins.restore_error("net") == ServerApi.NO_ANSWER
		and LobbyCoins.restore_error("maintenance") == "NOT AVAILABLE RIGHT NOW: " + (Server.maintenance() if Server.maintenance() != "" else ServerApi.MAINTENANCE_TEXT),
		"server: RESTORE COINS says why a code did not work (a maintenance: and the server's text)")
	# 409 busy {mine: true}: this account's fee is held in a paid room. One this phone shows (made or
	# joined here) can be left; one only the server knows of (the app started again since, a /leave
	# with no answer) cannot: the server lets it go when that room ends, 30 minutes at most
	var keep_paid: Dictionary = Server.paid
	Server.paid = {"tid": "t6", "role": "player", "code": "777777", "fee": 20, "size": 1, "started": false}
	var shown_here := LobbyCoins.restore_error("busy", {"ok": false, "err": "busy", "mine": true})
	Server.paid = {}
	var server_only := LobbyCoins.restore_error("busy", {"ok": false, "err": "busy", "mine": true})
	var other_phone := [LobbyCoins.restore_error("busy", {"ok": false, "err": "busy"}), LobbyCoins.restore_error("busy", {"mine": "true"})]
	Server.paid = keep_paid
	_check(shown_here == LobbyCoins.RESTORE_MINE
		and LobbyCoins.RESTORE_MINE == "YOU ARE IN A PAID ROOM: LEAVE IT, OR WAIT FOR ITS MATCH TO END, THEN RESTORE"
		and server_only == "A PAID ROOM STILL HOLDS YOUR ENTRY FEE: WAIT UNTIL THE SERVER CLOSES IT (30 MINUTES AT MOST), THEN RESTORE"
		and ServerApi.MATCH_MAX_MS == 30 * 60000 and ServerApi.OPEN_MAX_MS <= ServerApi.MATCH_MAX_MS
		and other_phone.all(func(x: String) -> bool: return x.begins_with("THAT PHONE IS IN A PAID CHALLENGE"))
		and LobbyCoins.restore_error("code", {"mine": true}) == "CODE NOT FOUND",
		"server: RESTORE COINS refused as this account is in a paid room (409 busy, mine): YOU ARE IN A PAID ROOM: LEAVE IT ... for one this phone shows, "
		+ "A PAID ROOM STILL HOLDS YOUR ENTRY FEE ... for one only the server knows (nothing to leave here); the old phone's: THAT PHONE ...")
	_check(ServerApi.coins_text(-1) == "--" and ServerApi.coins_text(0) == "0" and ServerApi.coins_text(1250) == "1250", "server: the coin pill's text")
	_check(ServerApi.ledger_word("prize") == "PRIZE" and ServerApi.ledger_word("odd") == "ODD"
		and ServerApi.clean_ledger([{"d": 5, "kind": "daily", "at": 3, "bal": 9}, {"x": 1}, "no"]) == [{"d": 5, "kind": "daily", "ref": "", "at": 3, "bal": 9}],
		"server: the ledger's rows cleaned and named")
	_check(ServerApi.PACKS.map(func(p: Dictionary) -> String: return ServerApi.pack_text(p)) == ["10 COINS ₹10", "50 COINS ₹50",
		"100 COINS ₹100", "500 COINS ₹500"], "server: BUY COINS shows the 10, 50, 100 and 500 packs with their prices")
	_check(ServerApi.PACKS.map(func(p: Dictionary) -> String: return String(p.id)) == ["p10", "p50", "p100", "p500"],
		"server: the built-in packs have the server's new ids (1.12.0 and 1.13.0's c10 ... c1000 are never sold again)")
	# a prize turns entry fees into diamonds one for one, and a diamond is withdrawn at DIAMOND_INR: a
	# coin sold for less would pay out more than it brought in
	_check(ServerApi.DIAMOND_INR == 1 and ServerApi.PACKS.all(func(p: Dictionary) -> bool: return float(p.inr) == float(p.coins) * ServerApi.DIAMOND_INR)
		and ServerApi.priced_right(ServerApi.PACKS), "server: the built-in packs sell a coin for what a diamond pays out (1 coin = 1 diamond = ₹1)")
	_check(not ServerApi.priced_right([{"coins": 10, "inr": 10.0}, {"coins": 100, "inr": 10.0}]) and not ServerApi.priced_right([{"coins": 1000, "inr": 999.5}])
		and ServerApi.priced_right([{"coins": 120, "inr": 150.0}]) and not ServerApi.priced_right([{"coins": 0, "inr": 5}]) and not ServerApi.priced_right([{"coins": 5}])
		and not ServerApi.priced_right(["x"]), "server: a pack that sells a coin for less than a diamond pays out is not priced right")
	_check(ServerApi.pack_text({"coins": 50, "inr": 4.5}) == "50 COINS ₹4.50" and ServerApi.pack_text({"coins": 20, "inr": "2.00"}) == "20 COINS ₹2",
		"server: a pack's price with paise (the server's packs)")
	_packs_match_server()


## The built-in packs (what BUY COINS shows until GET /v1/status answers) are the server's own
## default (server/src/config.js PACKS): the same ids, coins and prices, so the first BUY of a run
## never names a pack the server does not sell, nor shows a price it does not charge.
func _packs_match_server() -> void:
	var js := FileAccess.get_file_as_string("res://server/src/config.js")
	var block := js.get_slice("export const PACKS", 1).get_slice("]);", 0) if js.contains("export const PACKS") else ""
	var re := RegEx.create_from_string("id:\\s*'([a-z0-9_-]+)',\\s*coins:\\s*(\\d+),\\s*inr:\\s*'(\\d+(?:\\.\\d+)?)'")
	var server: Array = []
	for m: RegExMatch in re.search_all(block):
		server.append([m.get_string(1), int(m.get_string(2)), float(m.get_string(3))])
	var game := ServerApi.PACKS.map(func(p: Dictionary) -> Array: return [String(p.id), int(p.coins), float(p.inr)])
	_check(not server.is_empty() and server == game,
		"server: the built-in packs are the server's default packs (server/src/config.js): %s / %s" % [str(game), str(server)])


## BUY COINS on the fake transport: an order, pending, paid (both balances), a broken answer, an
## expired order, the last order kept for CHECK LAST PAYMENT and forgotten by DELETE MY DATA.
func _buy() -> void:
	var api := _api()
	api.order_path = ORDER_TEST
	api.drop_order()
	_check(api.last_order().is_empty(), "buy: no last order at first")
	_check(ServerApi.buy_err_text("slow") == "TOO MANY ORDERS TODAY" and ServerApi.buy_err_text("pay") == "PAYMENT SERVICE BUSY, TRY AGAIN"
		and ServerApi.buy_err_text("soon") == "PAYMENT COMING SOON" and ServerApi.buy_err_text("net") == ServerApi.NO_ANSWER, "buy: its errors in words")
	var got := []
	var answer := {"ok": true, "oid": OID, "pack": "p100", "coins": 100, "inr": "100.00", "qr_svg": QR_B64, "ttl": 180,
		"pay_url": "https://tranzupi.com/pay/x"}
	answers = [[200, answer]]
	api.buy("p100", func(ok: bool, o: Dictionary, err: String) -> void: got.append([ok, o, err]))
	var body: Variant = JSON.parse_string(String(sent[0].body)) if not sent.is_empty() else null
	_check(String(sent[0].path).ends_with("/v1/buy") and body is Dictionary and String((body as Dictionary).get("pack", "")) == "p100",
		"buy: POST /v1/buy {pack}")
	var order: Dictionary = got[0][1] if not got.is_empty() else {}
	_check(not got.is_empty() and got[0][0] and String(order.oid) == OID and int(order.coins) == 100 and String(order.inr) == "100.00"
		and int(order.until_ms) > Time.get_ticks_msec() + 170000, "buy: the order, its QR's end on this phone's clock")
	_check(String(api.last_order().get("oid", "")) == OID, "buy: the order is kept as today's last (CHECK LAST PAYMENT)")
	_check(LobbyBuy.qr_texture(QR_B64) != null and is_equal_approx(LobbyBuy.qr_texture(QR_B64).get_width(), LobbyBuy.QR_PX)
		and LobbyBuy.qr_texture("") == null and LobbyBuy.qr_texture("bm90IGFuIHN2Zw==") == null, "buy: the QR's SVG becomes a texture of QR_PX")
	_check(LobbyBuy.clock(180) == "03:00" and LobbyBuy.clock(29) == "00:29" and LobbyBuy.clock(-4) == "00:00"
		and LobbyBuy.price_line(order) == "₹100.00 · 100 COINS", "buy: the clock and the price line")
	var states := []
	answers = [[200, {"ok": true, "oid": OID, "state": "pending", "coins": 100, "paid_coins": 0}],
		[200, {"ok": true, "oid": OID, "state": "paid", "coins": 100, "paid_coins": 100, "balance": 250}]]
	api.buy_state(OID, func(ok: bool, st: String, _e: String) -> void: states.append([ok, st]))
	_check(states == [[true, "pending"]] and api.paid_coins == 0 and String(sent[1].path).ends_with("/v1/buy/" + OID) and String(sent[1].method) == "GET",
		"buy: GET /v1/buy/<oid>: pending")
	api.buy_state(OID, func(ok: bool, st: String, _e: String) -> void: states.append([ok, st]))
	_check(states[1] == [true, "paid"] and api.paid_coins == 100 and api.coins == 250, "buy: paid: BOUGHT COINS and the coins (balance) follow")
	_check(sent.size() == 4 and String(sent[3].path).ends_with("/v1/me"), "buy: paid: the COINS page's rows read again")
	_check(LobbyCoins.check_text(true, "paid", "", 100) == "PAYMENT RECEIVED: +100 COINS" and LobbyCoins.check_text(true, "pending", "", 100) == "NOT PAID YET"
		and LobbyCoins.check_text(true, "expired", "", 5).begins_with("QR EXPIRED") and LobbyCoins.check_text(false, "", "", 5) == ServerApi.NO_ANSWER,
		"buy: CHECK LAST PAYMENT's words")
	got.clear()
	answers = [[200, {"ok": true, "oid": "nope"}]]
	api.buy("p10", func(ok: bool, o: Dictionary, err: String) -> void: got.append([ok, o, err]))
	_check(got == [[false, {}, "pay"]] and String(api.last_order().get("oid", "")) == OID, "buy: a broken answer is PAYMENT SERVICE BUSY (the last order stays)")
	got.clear()
	answers = [[429, {"ok": false, "err": "slow"}]]
	api.buy("p10", func(ok: bool, o: Dictionary, err: String) -> void: got.append([ok, o, err]))
	_check(got == [[false, {}, "slow"]], "buy: 429 slow: TOO MANY ORDERS TODAY")
	states.clear()
	answers = [[200, {"ok": true, "oid": OID, "state": "expired", "coins": 100, "paid_coins": 100}]]
	api.buy_state(OID, func(ok: bool, st: String, _e: String) -> void: states.append([ok, st]))
	_check(states == [[true, "expired"]], "buy: expired")
	_check(ServerApi.clean_order({"oid": OID, "ttl": 99999}, 0).ttl == 900 and ServerApi.clean_order({"oid": "WA1"}, 0).is_empty(), "buy: an order cleaned")
	api.forget()
	_check(api.last_order().is_empty() and api.paid_coins == 0, "buy: DELETE MY DATA forgets the last order")
	api.free()


func _prize() -> void:
	var duel := PrizeBanner.numbers({"fee": 20, "size": 1, "players": 2})
	var squad := PrizeBanner.numbers({"fee": 20, "size": 2, "players": 4})
	var unknown := PrizeBanner.numbers({"fee": 10, "size": 4})
	_check(int(duel.pot) == 40 and int(duel.share) == 40 and not bool(duel.team) and PrizeBanner.prize_text(duel, 40) == "PRIZE 40",
		"prize: a 1 vs 1's pot: the fee of both")
	_check(int(squad.pot) == 80 and int(squad.share) == 40 and PrizeBanner.prize_text(squad, 40) == "PRIZE 40 EACH",
		"prize: a team game's pot (fee x roster) and each winner's share")
	_check(int(unknown.pot) == 80 and int(unknown.share) == 20, "prize: the roster not known: every place")
	_check(PrizeBanner.counted(80, 0.0) == 0 and PrizeBanner.counted(80, PrizeBanner.COUNT_S) == 80 and PrizeBanner.counted(80, 0.4) > 0
		and PrizeBanner.counted(80, 0.4) < 80, "prize: the number counts up from 0 when the match starts")
	var hud := Control.new()
	hud.size = Vector2(1280, 720)
	var b := PrizeBanner.attach(hud)
	b._process(0.1)
	_check(not b.visible and b.mouse_filter == Control.MOUSE_FILTER_IGNORE, "prize: no paid match, no banner; it never takes a tap")
	b.force = true
	b.info = squad
	b._process(0.1)
	var r := Rect2(b.position, b.size)
	var u := HudLayout.unit(hud.size)
	_check(b.visible and r.position.y >= 0.078 * u and r.end.y < 720 * 0.25 and not r.has_point(Vector2(640, 360))
		and r.position.x > 1280 * 0.25 and r.end.x < 1280 * 0.75, "prize: small, top centre under the score bar, clear of the crosshair %s" % str(r))
	hud.free()


## THE TWO WALLETS: what each answer says of the balance and its WINNING part (the diamonds).
func _wallets() -> void:
	var api := _api()
	api.order_path = ORDER_TEST
	var changes := [0]
	api.coins_changed.connect(func(_n: int) -> void: changes[0] += 1)
	_check(api.coins == -1 and not api.wallets_known() and api.wallet_text(api.win_coins) == "--" and api.wallet_text(api.deposit_coins) == "--",
		"wallets: nothing known at first: both read \"--\"")
	answers = [[200, {"ok": true, "coins": 120, "fresh": false, "recovery": "", "daily": 0}]]
	api.hello()
	_check(api.coins == 120 and not api.wallets_known() and api.wallet_text(api.deposit_coins) == "--",
		"wallets: hello says the balance only: the wallets wait for the lobby's poll (never a wrong split)")
	answers = [[200, {"ok": true, "coins": 120, "win_coins": 45, "active": "", "invites": [], "now": 5}]]
	api.poll_lobby()
	_check(api.wallets_known() and api.win_coins == 45 and api.deposit_coins == 75 and api.wallet_text(api.win_coins) == "45"
		and api.wallet_text(api.deposit_coins) == "75" and api.total_coins() == 120, "wallets: /v1/lobby: 45 diamonds (WINNING) and 75 coins (DEPOSIT) of 120")
	var n: int = changes[0]
	answers = [[200, {"ok": true, "coins": 120, "win_coins": 60, "ledger": []}]]
	api.fetch_me()
	_check(changes[0] == n + 1 and api.win_coins == 60 and api.deposit_coins == 60, "wallets: /v1/me: only the split moved: coins_changed all the same")
	answers = [[200, {"ok": true, "coins": 50, "win_coins": 80, "ledger": []}]]
	api.fetch_me()
	_check(api.coins == 50 and api.win_coins == 50 and api.deposit_coins == 0, "wallets: WINNING never above the balance, DEPOSIT never negative")
	answers = [[200, {"ok": true, "coins": 90, "active": "", "invites": [], "now": 6}]]
	api.poll_lobby()
	_check(api.coins == 90 and api.win_coins == 0 and api.deposit_coins == 90 and api.wallets_known() and api.wallet_text(api.win_coins) == "0",
		"wallets: an old server's answer (no win_coins): winning 0, no \"--\"")
	# an entry fee takes the deposit first: the WINNING part only drops down to the balance
	answers = [[200, {"ok": true, "coins": 100, "win_coins": 30, "ledger": []}], [200, {"ok": true, "coins": 50}]]
	api.fetch_me()
	api.join_challenge({"tid": "j1", "fee": 50, "code": "121212", "host": "h", "size": 1})
	_check(api.coins == 50 and api.win_coins == 30 and api.deposit_coins == 20 and api.wallets_known(),
		"wallets: a fee of 50 from 70 coins and 30 diamonds: the coins pay it")
	api.paid = {"tid": "j1", "role": "host", "fee": 40, "code": "1", "size": 1, "started": false}
	answers = [[200, {"ok": true, "coins": 10}]]
	api.start_challenge([{"id": "a", "team": 0}, {"id": "b", "team": 1}])
	_check(api.coins == 10 and api.win_coins == 10 and api.deposit_coins == 0, "wallets: a fee of 40 from 20 coins and 30 diamonds: 20 coins, then 20 diamonds")
	answers = [[200, {"ok": true, "settled": true, "outcome": {"win_team": 0, "prize_each": 80, "winners": [cloud.my_id, "q"]}, "coins": 90}]]
	api.paid.bound = true                # (the paid room's own match: G1)
	_match_on()
	api.report_result(0, false, func(_x: String) -> void: pass)
	_match_back()
	_check(api.coins == 90 and api.win_coins == 90 and api.deposit_coins == 0, "wallets: a prize goes to the diamonds (WINNING)")
	api.paid = {"tid": "j2", "role": "player", "fee": 20, "code": "2", "size": 1, "started": false}
	api._poll_t = 50.0
	answers = [[200, {"ok": true, "coins": 110}]]
	api.drop_paid()
	_check(api.coins == 110 and api.win_coins == 90 and api.deposit_coins == 20 and api._poll_t <= 1.0,
		"wallets: a fee back: counted as coins at once, the lobby's poll soon says both exactly")
	answers = [[402, {"ok": false, "err": "win"}]]
	var wd := []
	api.withdraw("name@bank", 100, func(ok: bool, _d: Dictionary, err: String) -> void: wd.append([ok, err]))
	_check(wd == [[false, "win"]] and api.coins == 110 and ServerApi.withdraw_err("win").contains("ONLY DIAMONDS CAN BE WITHDRAWN")
		and ServerApi.withdraw_err("coins").begins_with("NOT ENOUGH DIAMONDS"), "wallets: 402 win: only diamonds are withdrawn, never coins")
	answers = [[402, {"ok": false, "err": "buy", "need": 10, "bought": 0}]]
	var wb := []
	api.withdraw("name@bank", 100, func(ok: bool, d: Dictionary, err: String) -> void: wb.append([ok, err, ServerApi.withdraw_err(err, d)]))
	_check(wb == [[false, "buy", "BUY COINS FOR AT LEAST ₹10 FIRST, THEN WITHDRAW"]] and api.coins == 110 and api.win_coins == 90,
		"wallets: 402 buy {need, bought} (no coins bought yet): both wallets stay; WITHDRAW says what to buy first")
	answers = [[200, {"ok": true, "coins": 120, "win_coins": 100, "ledger": []}],
		[200, {"ok": true, "wid": "W9", "amount": 100, "state": "requested", "note": "", "coins": 20, "win_coins": 0}]]
	api.fetch_me()
	api.tx_ms = 5
	api.withdraw("name@bank", 100, func(ok: bool, d: Dictionary, err: String) -> void: wd.append([ok, String(d.get("wid", "")), err]))
	_check(wd[1] == [true, "W9", ""] and api.coins == 20 and api.win_coins == 0 and api.deposit_coins == 20 and api.tx_ms == -1,
		"wallets: a withdrawal takes 100 diamonds; TRANSACTIONS reads again")
	answers = [[200, {"ok": true, "oid": OID, "state": "paid", "coins": 100, "paid_coins": 0, "balance": 120, "win_coins": 0}],
		[200, {"ok": true, "coins": 120, "win_coins": 0, "ledger": []}]]
	api.buy_state(OID, func(_ok: bool, _s: String, _e: String) -> void: pass)
	_check(api.coins == 120 and api.deposit_coins == 120 and api.win_coins == 0, "wallets: a payment: the coins it brought are DEPOSIT")
	api.forget()
	_check(not api.wallets_known() and api.wallet_text(api.deposit_coins) == "--", "wallets: DELETE MY DATA: \"--\" until the new account's answer")
	api.drop_order()
	api.free()


## RUNTIME SETTINGS: GET /v1/status's cfg cleaned key by key.
func _cfg_clean() -> void:
	var d := ServerApi.default_cfg()
	_check(ServerApi.clean_cfg(null) == d and ServerApi.clean_cfg("x") == d and ServerApi.clean_cfg({}) == d and ServerApi.clean_cfg([1]) == d,
		"cfg: nothing (an old server) or not a Dictionary: the built-in defaults")
	_check(d.fees == ServerApi.FEES and d.packs == ServerApi.PACKS and d.withdraw_amounts == [100]
		and d.features == {"buy": true, "paid": true, "withdraw": true, "gift": true, "direct_strangers": true} and d.notice == "" and d.maintenance == ""
		and int(d.min_version_code) == 0 and d.update_url == "" and int(d.signup_bonus) == 10 and d.gift_amounts == [1, 5, 10]
		and int(d.gift_daily_max) == 50 and int(d.max_accounts) == 100 and int(d.chat_keep_h) == 24,
		"cfg: the defaults (withdraw 100 only, a welcome bonus of 10, gifts of 1, 5, 10 up to 50 a day, everything on)")
	var good := {"fees": [50, 10, 10, 25], "packs": [{"id": "p_1", "coins": 120, "inr": "12.50"}, {"id": "big-2", "coins": 1000, "inr": 99}],
		"withdraw_amounts": [200, 100], "features": {"buy": false, "gift": false}, "notice": "  Double prizes\ttonight!\n  ",
		"maintenance": "", "min_version_code": 31, "update_url": "https://wa-dl.wolfarena.workers.dev/wolf-arena", "chat_keep_h": 48, "max_accounts": 250,
		"signup_bonus": 0, "gift_amounts": [5, 1], "gift_daily_max": 20, "something_new": {"a": 1}}
	var c := ServerApi.clean_cfg(good)
	_check(c.fees == [10, 25, 50] and c.withdraw_amounts == [100, 200] and c.gift_amounts == [1, 5], "cfg: number lists kept once each, in rising order")
	_check(c.packs == [{"id": "p_1", "coins": 120, "inr": 12.5}, {"id": "big-2", "coins": 1000, "inr": 99.0}], "cfg: the packs taken, the price a number")
	_check(c.features == {"buy": false, "paid": true, "withdraw": true, "gift": false, "direct_strangers": true}, "cfg: a part not said stays on")
	_check(c.notice == "Double prizes tonight!" and int(c.min_version_code) == 31 and c.update_url == "https://wa-dl.wolfarena.workers.dev/wolf-arena"
		and int(c.chat_keep_h) == 48 and int(c.max_accounts) == 250 and int(c.signup_bonus) == 0 and int(c.gift_daily_max) == 20
		and not c.has("something_new") and c.keys().size() == d.keys().size(), "cfg: texts on one line, numbers in range kept, keys this build does not know left out")
	var bad := {"fees": [5, "10"], "packs": [{"id": "UPPER", "coins": 10, "inr": 1}], "withdraw_amounts": [0], "features": {"buy": "no", "paid": 0},
		"notice": 42, "maintenance": ["x"], "min_version_code": "31", "update_url": "http://example.com", "chat_keep_h": 0,
		"max_accounts": -1, "signup_bonus": 2.5, "gift_amounts": [1, 2, 3, 4, 5, 6, 7, 8, 9], "gift_daily_max": 1e12}
	_check(ServerApi.clean_cfg(bad) == d, "cfg: a wrong type, a number out of range or a list too long: that key's default")
	# The game's own switch in cfg.features: a free match's direct path with players who are not
	# friends (Cloud.direct_peer_ok). Only false switches it off; not said, or not a bool: on.
	_check(not bool(ServerApi.clean_cfg({"features": {"direct_strangers": false}}).features.direct_strangers)
		and bool(ServerApi.clean_cfg({"features": {"direct_strangers": true}}).features.direct_strangers)
		and bool(ServerApi.clean_cfg({"features": {"direct_strangers": "false"}}).features.direct_strangers)
		and bool(ServerApi.clean_cfg({"features": {"direct_strangers": 0}}).features.direct_strangers)
		and bool(ServerApi.clean_cfg({"features": {"buy": false}}).features.direct_strangers),
		"cfg: features.direct_strangers: false switches it off; true, not said or not a bool: on")
	var sw := _api()
	_check(sw.direct_strangers(), "cfg: the direct path with players who are not friends is on by default (no settings yet)")
	sw.set_cfg(ServerApi.clean_cfg({"features": {"direct_strangers": false, "buy": true}}))
	_check(not sw.direct_strangers() and sw.feature("buy") and sw.closed_why("buy") == "", "cfg: switched off by the server, nothing else changes")
	sw.set_cfg(ServerApi.clean_cfg({}))
	_check(sw.direct_strangers(), "cfg: a server that does not say it: on (as before 1.14.1)")
	sw.free()
	_check(ServerApi.clean_amounts([1, 2.0, 3], 10, 8) == [1, 2, 3] and ServerApi.clean_amounts([1, 2.5], 10, 8).is_empty()
		and ServerApi.clean_amounts([11], 10, 8).is_empty() and ServerApi.clean_amounts([], 10, 8).is_empty() and ServerApi.clean_amounts(null, 10, 8).is_empty()
		and ServerApi.clean_amounts([1, null], 10, 8).is_empty() and ServerApi.clean_amounts([true], 10, 8).is_empty(), "cfg: a list of whole numbers in range, else none")
	var pk := {"id": "a", "coins": 10, "inr": 1}
	_check(ServerApi.clean_packs([pk, pk]).is_empty() and ServerApi.clean_packs([pk.merged({"id": "x".repeat(ServerApi.PACK_ID_MAX + 1)}, true)]).is_empty()
		and ServerApi.clean_packs([pk.merged({"coins": 0}, true)]).is_empty() and ServerApi.clean_packs([pk.merged({"inr": "abc"}, true)]).is_empty()
		and ServerApi.clean_packs([pk.merged({"inr": 0.5}, true)]).is_empty() and ServerApi.clean_packs([pk.merged({"id": "a b"}, true)]).is_empty()
		and ServerApi.clean_packs(["a"]).is_empty() and ServerApi.clean_packs([pk]).size() == 1
		and ServerApi.clean_packs([pk, pk.merged({"id": "b"}, true), pk.merged({"id": "c"}, true), pk.merged({"id": "d"}, true), pk.merged({"id": "e"}, true),
			pk.merged({"id": "f"}, true), pk.merged({"id": "g"}, true), pk.merged({"id": "h"}, true), pk.merged({"id": "i"}, true)]).is_empty(),
		"cfg: a pack list with any broken pack, or more than PACKS_MAX, is not taken")
	var long := "N".repeat(ServerApi.CFG_TEXT_MAX + 40)
	_check(ServerApi.clean_text(long, ServerApi.CFG_TEXT_MAX).length() == ServerApi.CFG_TEXT_MAX and ServerApi.clean_text("a\u0001b c", 20) == "a b c"
		and ServerApi.clean_text(null, 20) == "", "cfg: a text kept printable, on one line, at most CFG_TEXT_MAX")
	var dl := "https://" + String(ServerApi.UPDATE_HOSTS[0])
	_check(ServerApi.UPDATE_HOSTS == ["wa-dl.wolfarena.workers.dev"], "cfg: the update link's one host is the game's download site")
	var kept := [dl + "/TOKEN_-9/WolfArena-1.14.1.apk", dl + "/", dl, dl + "?v=32", dl + "#new", dl + "/x?a=1"]
	var wrong := []
	for u: String in kept:
		if ServerApi.clean_url(u) != u:
			wrong.append(u)
	_check(wrong.is_empty(), "cfg: the update link on the download site is kept as sent (%s)" % ", ".join(wrong))
	var dropped := ["https://example.com/x?a=1", "http://example.com", "javascript:alert(1)", "https://a@example.com", "https://localhost/x",
		"https://example.com/a b", "https://" + "x".repeat(400) + ".com", "http://" + dl.substr(8) + "/", dl + ".example.com/", "https://x" + dl.substr(8) + "/",
		"https://example.com/" + dl.substr(8), "https://example.com?" + dl.substr(8), dl + ":8443/x", dl + ":443/", "https://me@" + dl.substr(8) + "/",
		dl + "@example.com/", dl + "\\@example.com/", dl.to_upper() + "/", "https://" + dl.substr(8).to_upper() + "/", dl + "./", dl + "/a b",
		dl + "/\"x\"", dl + "/\u00e9", dl + "/" + "x".repeat(400),
		"https://", "https:///x", "", " " + dl + "/"]
	for u: String in dropped:
		if ServerApi.clean_url(u) != "":
			wrong.append(u)
	_check(wrong.is_empty() and ServerApi.clean_url(5) == "" and ServerApi.clean_url(null) == "",
		"cfg: any other update link is dropped: another host, a look-alike, a port, a user name, odd characters (%s)" % ", ".join(wrong))
	_check(ServerApi.clean_int(31.0, 0, 100, -1) == 31 and ServerApi.clean_int(31.5, 0, 100, -1) == -1 and ServerApi.clean_int("31", 0, 100, -1) == -1
		and ServerApi.clean_int(101, 0, 100, -1) == -1 and ServerApi.clean_int(true, 0, 100, -1) == -1, "cfg: a whole number in range, else the default")


## RUNTIME SETTINGS: when GET /v1/status is asked.
func _cfg_fetch() -> void:
	var api := _api(true, true) as ShownServer
	var nokey := Cloud.new()
	api.identity = nokey                 # (no key: no hello, no poll; the settings are unsigned)
	var changed := [0]
	api.config_changed.connect(func() -> void: changed[0] += 1)
	var status := {"ok": true, "v": 2, "test_mode": false, "fees": [5, 10], "now": 1,
		"cfg": {"fees": [5, 10], "notice": "Server update at 10 PM", "withdraw_amounts": [100]}}
	answers = [[200, status]]
	api._process(0.1)
	_check(sent.size() == 1 and String(sent[0].path).ends_with(ServerApi.STATUS_PATH) and not _headers(sent[0]).has("X-WA-Sig"),
		"cfg: the lobby shows: GET /v1/status at once (unsigned: before the account too)")
	_check(api.fees() == [5, 10] and api.notice() == "Server update at 10 PM" and api.withdraw_amounts() == [100] and api.cfg_ms >= 0 and changed[0] == 1,
		"cfg: the settings taken (config_changed)")
	api._process(ServerApi.CFG_REFRESH_S - 5.0)
	_check(sent.size() == 1, "cfg: not again before CFG_REFRESH_S")
	answers = [[200, status]]
	api._process(6.0)
	_check(sent.size() == 2 and changed[0] == 1, "cfg: again every CFG_REFRESH_S while the lobby shows; the same settings: no config_changed")
	api.shown = false
	api._process(ServerApi.CFG_REFRESH_S * 3.0)
	_check(sent.size() == 2, "cfg: not while the lobby is not on screen")
	api.cfg_ms = Time.get_ticks_msec() - int(ServerApi.CFG_REFRESH_S * 1000.0) - 10
	api.shown = true
	answers = [[200, status.merged({"cfg": {"maintenance": "Coins are being counted", "features": {"buy": false}}}, true)]]
	api._process(0.5)
	var early := sent.size()
	api._process(0.6)
	_check(early == 2 and sent.size() == 3, "cfg: the lobby again after a long while: the settings within a second")
	_check(api.maintenance() == "Coins are being counted" and not api.feature("buy") and api.feature("paid") and api.fees() == ServerApi.FEES
		and changed[0] == 2 and api.closed_why("paid") == "Coins are being counted" and api.notice() == "",
		"cfg: a maintenance: its text for every paid part; a key the server left out: the default")
	api._process(ServerApi.CFG_MAINT_S - 1.0)
	var maint_n := sent.size()
	answers = [[200, status]]
	api._process(1.5)
	_check(maint_n == 3 and sent.size() == 4 and api.maintenance() == "" and api.feature("buy") and api.closed_why("buy") == "",
		"cfg: in a maintenance asked every CFG_MAINT_S: open again soon after it ends")
	answers = []
	api._process(ServerApi.CFG_REFRESH_S + 1.0)
	var failed_n := sent.size()
	var kept := api.notice()
	api._process(ServerApi.CFG_RETRY_S - 1.0)
	var still := sent.size()
	answers = [[200, {"ok": true, "v": 1, "test_mode": true, "fees": [5]}]]
	api._process(1.5)
	_check(failed_n == 5 and kept == "Server update at 10 PM" and still == 5 and sent.size() == 6, "cfg: no answer: the settings kept, asked again CFG_RETRY_S later")
	_check(api.cfg == ServerApi.default_cfg() and api.test_mode, "cfg: an old server (no cfg): the built-in defaults")
	nokey.free()
	api.free()


## RUNTIME SETTINGS: a call answered 503 "maintenance" or 403 "off".
func _cfg_closed() -> void:
	var api := _api(true, true) as ShownServer
	api._cfg_t = 1.0e9
	api.hello_ok = true
	var got := []
	answers = [[503, {"ok": false, "err": "maintenance", "msg": "Back at 6 PM\n"}]]
	api.request("POST", "/v1/buy", {"pack": "p10"}, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(got == [[false, "maintenance"]] and api.maintenance() == "Back at 6 PM" and api.closed_why("withdraw") == "Back at 6 PM"
		and ServerApi.err_text("maintenance") == ServerApi.CLOSED_TEXT and ServerApi.CLOSED_TEXT == "NOT AVAILABLE RIGHT NOW",
		"cfg: 503 maintenance: taken at once; the page says NOT AVAILABLE RIGHT NOW with the server's text")
	_check(api.err_why("maintenance", "paid") == "NOT AVAILABLE RIGHT NOW: Back at 6 PM" and api.refused_why("maintenance", "buy") == "Back at 6 PM"
		and api.err_why("coins", "paid") == ServerApi.err_text("coins") and api.refused_why("coins", "paid") == "" and api.err_why("") == "",
		"cfg: a call refused in a maintenance (START, INVITE ALL ONLINE, BUY, RESTORE COINS): NOT AVAILABLE RIGHT NOW and the server's text")
	var nokey := Cloud.new()
	api.identity = nokey
	answers = [[200, {"ok": true, "v": 2, "cfg": {}}]]
	api._process(ServerApi.CFG_NOW_S + 0.1)
	_check(sent.size() == 2 and String(sent[1].path).ends_with(ServerApi.STATUS_PATH) and api.maintenance() == "",
		"cfg: then the settings asked again soon (here: open again)")
	api.identity = cloud
	answers = [[403, {"ok": false, "err": "off", "what": "withdraw"}]]
	api.withdraw("name@bank", 100, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(got[1] == [false, "off"] and not api.feature("withdraw") and api.feature("buy") and api.closed_why("withdraw") == ServerApi.OFF_TEXT.withdraw
		and api.closed_why("buy") == "" and ServerApi.withdraw_err("off") == ServerApi.CLOSED_TEXT and api.maintenance() == "",
		"cfg: 403 off: that part switched off at once, with its own sentence")
	_check(api.err_why("off", "withdraw") == "NOT AVAILABLE RIGHT NOW: " + ServerApi.OFF_TEXT.withdraw
		and api.refused_why("off", "paid") == ServerApi.OFF_TEXT.paid and api.err_why("off") == ServerApi.CLOSED_TEXT,
		"cfg: a call refused with its part switched off: NOT AVAILABLE RIGHT NOW and the part's sentence (its own when the settings have not caught up)")
	api.identity = nokey
	api._process(ServerApi.CFG_NOW_S + 0.1)
	_check(sent.size() == 3, "cfg: at most one quick refresh every CFG_SOON_S")
	api._cfg_soon_ms -= int(ServerApi.CFG_SOON_S * 1000.0) + 1
	api.identity = cloud
	answers = [[403, {"ok": false, "err": "off", "what": "zzz"}], [403, {"ok": false, "err": "off"}]]
	api.request("POST", "/v1/x", {})
	api.request("POST", "/v1/x", {})
	_check(api.maintenance() == "" and api.feature("buy") and api.feature("paid"), "cfg: 403 off for a part this build does not know: nothing switched off")
	api.identity = nokey
	answers = [[200, {"ok": true, "v": 2, "cfg": {"features": {"withdraw": true}}}]]
	api._process(ServerApi.CFG_NOW_S + 0.1)
	_check(sent.size() == 6 and String(sent[5].path).ends_with(ServerApi.STATUS_PATH) and api.feature("withdraw"), "cfg: later, the settings asked again soon")
	nokey.free()
	api.free()


## RUNTIME SETTINGS: packs that sell a coin for less than a diamond pays out (DIAMOND_INR) close
## withdrawals, whatever the owner switched on: a prize turns fees into diamonds one for one.
func _cfg_priced() -> void:
	var api := _api()
	_check(api.withdraw_priced() and api.closed_why("withdraw") == "", "cfg: the built-in packs: withdrawals open")
	var changed := [0]
	api.config_changed.connect(func() -> void: changed[0] += 1)
	api.set_cfg(ServerApi.clean_cfg({"packs": [{"id": "p10", "coins": 10, "inr": 1}, {"id": "p100", "coins": 100, "inr": 10}]}))
	_check(not api.withdraw_priced() and api.feature("withdraw") and api.closed_why("withdraw") == ServerApi.OFF_TEXT.withdraw
		and api.closed_why("buy") == "" and api.closed_why("paid") == "" and changed[0] == 1,
		"cfg: 10 coins for ₹1 while a diamond pays ₹1: withdrawals closed (switched off), buying and paid rooms still open")
	api.set_cfg(ServerApi.clean_cfg({"packs": [{"id": "p10", "coins": 10, "inr": 10}, {"id": "p120", "coins": 120, "inr": 150}]}))
	_check(api.withdraw_priced() and api.closed_why("withdraw") == "" and changed[0] == 2, "cfg: every coin sold for at least ₹1: withdrawals open again")
	api.set_cfg(ServerApi.clean_cfg({"maintenance": "Back soon", "packs": [{"id": "p10", "coins": 10, "inr": 1}]}))
	_check(api.closed_why("withdraw") == "Back soon", "cfg: a maintenance still says its own text first")
	api.free()


## RUNTIME SETTINGS: a 400 "bad" from a call that sends an entry fee, a pack or a withdraw amount
## the settings offer (the owner may have taken it away): said in plain words, the settings asked
## again soon; a 400 "bad" from any other call: no refresh.
func _cfg_bad() -> void:
	var api := _api(true, true) as ShownServer
	api._cfg_t = 1.0e9
	api.hello_ok = true
	var got := []
	answers = [[400, {"ok": false, "err": "bad"}]]
	api.request("POST", "/v1/t/0123456789abcdef/join", {}, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(got == [[false, "bad"]] and api._cfg_t > 1000.0, "cfg: 400 bad from a call that sends nothing the settings offer: no refresh")
	for path: String in ["/v1/t/create", "/v1/buy", "/v1/withdraw"]:
		api._cfg_t = 1.0e9
		api._cfg_soon_ms = -1
		answers = [[400, {"ok": false, "err": "bad"}]]
		api.request("POST", path, {}, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
		_check(got.back() == [false, "bad"] and api._cfg_t <= ServerApi.CFG_NOW_S, "cfg: 400 bad from %s: the settings asked again soon" % path)
	var nokey := Cloud.new()
	api.identity = nokey
	answers = [[200, {"ok": true, "v": 2, "cfg": {"fees": [25, 50], "packs": [{"id": "p25", "coins": 25, "inr": 25}]}}]]
	var n := sent.size()
	api._process(ServerApi.CFG_NOW_S + 0.1)
	_check(sent.size() == n + 1 and String(sent[n].path).ends_with(ServerApi.STATUS_PATH) and api.fees() == [25, 50] and api.pick_fee(10) == 50
		and api.pack_of("p10").is_empty() and int(api.pack_of("p25").get("coins", 0)) == 25,
		"cfg: ... the new fees and packs taken (a create page's fee 10 is picked again: 50; the pack p10 gone, p25 sold)")
	_check(ServerApi.buy_err_text("bad") == "THIS PACK IS NOT SOLD RIGHT NOW: PICK ANOTHER ONE"
		and ServerApi.FEE_GONE_TEXT == "THIS ENTRY FEE IS NOT OFFERED RIGHT NOW: PICK ONE AGAIN" and ServerApi.withdraw_err("bad").contains("AMOUNT")
		and not ServerApi.buy_err_text("bad").contains(ServerApi.NO_ANSWER), "cfg: a pack or a fee taken away said in plain words, not SERVER NOT REACHABLE")
	nokey.free()
	api.free()


## UPDATE NEEDED: this build's version code against the server's minimum.
## DELETE MY DATA (forget) with calls waiting behind one in flight: the account's are answered "net"
## and never sent, so what waits on them lets go (hello asked again, CHECK LAST PAYMENT again); the
## settings' call (unsigned: no account's) stays queued and is sent, so the settings keep coming.
func _forget_queue() -> void:
	var api := _api(false, true)
	api.order_path = ORDER_TEST
	api.keep_order({"oid": OID, "coins": 100, "inr": "100.00", "pack": "p100"})
	var got := []
	api._busy = true                     # (one call in flight: these wait behind it)
	api.fetch_config(func(ok: bool) -> void: got.append(["cfg", ok]))
	api.hello()
	api.check_orders(func(n: int) -> void: got.append(["orders", n]))
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append(["me", ok, err]))
	var waiting := api._queue.size()
	api.forget()
	_check(waiting == 4 and got == [["orders", 0], ["me", false, "net"]] and not api._hello_wait and not api._checking
		and api._cfg_wait and api._queue.size() == 1 and sent.is_empty(),
		"server: DELETE MY DATA with calls waiting: the account's answered \"net\", never sent; hello and CHECK LAST PAYMENT let go (%s)" % str(got))
	answers = [[200, {"ok": true, "v": 2, "cfg": {"fees": [25, 50]}}]]
	api._busy = false
	api._pump()
	_check(sent.size() == 1 and String(sent[0].path).ends_with(ServerApi.STATUS_PATH) and not api._cfg_wait and got.back() == ["cfg", true]
		and api.fees() == [25, 50], "server: ... the settings' call kept and sent: the settings keep coming")
	answers = [[200, {"ok": true, "coins": 0, "fresh": false, "recovery": "", "daily": 0}]]
	api.hello()
	_check(sent.size() == 2 and String(sent[1].path).ends_with(ServerApi.HELLO_PATH) and api.hello_ok, "server: ... and hello is asked again")
	api.free()


func _version() -> void:
	var codes := []
	var names := []
	var f := FileAccess.open("res://export_presets.cfg", FileAccess.READ)
	if f:
		for line in f.get_as_text().split("\n"):
			if line.begins_with("version/code="):
				codes.append(int(line.get_slice("=", 1)))
			elif line.begins_with("version/name="):
				names.append(line.get_slice("=", 1).trim_prefix("\"").trim_suffix("\""))
	_check(not codes.is_empty() and codes.all(func(c: int) -> bool: return c == ServerApi.VERSION_CODE),
		"cfg: ServerApi.VERSION_CODE (%d) is export_presets.cfg's version/code %s: bump both together" % [ServerApi.VERSION_CODE, str(codes)])
	# every preset's version name is the one the game shows (the login screen) and says in hello
	var shown := String(ProjectSettings.get_setting("application/config/version", ""))
	_check(names.size() == codes.size() and shown != "" and names.all(func(n: String) -> bool: return n == shown),
		"cfg: every preset's version/name %s is the project's version %s: bump them together" % [str(names), shown])
	var api := _api()
	_check(not api.update_needed() and api.update_url() == "", "cfg: no minimum version: no update needed")
	api.set_cfg(ServerApi.clean_cfg({"min_version_code": ServerApi.VERSION_CODE}))
	_check(not api.update_needed(), "cfg: this very version: no update needed")
	api.set_cfg(ServerApi.clean_cfg({"min_version_code": ServerApi.VERSION_CODE + 1, "update_url": "https://wa-dl.wolfarena.workers.dev/get"}))
	_check(api.update_needed() and api.update_url() == "https://wa-dl.wolfarena.workers.dev/get", "cfg: a newer one asked: UPDATE NEEDED, with its link")
	api.set_cfg(ServerApi.clean_cfg({"min_version_code": ServerApi.VERSION_CODE + 1, "update_url": "https://example.com/get"}))
	_check(api.update_needed() and api.update_url() == "", "cfg: a link to another site: UPDATE NEEDED without a link")
	api.set_cfg(ServerApi.clean_cfg({"max_accounts": 250}))
	_check(api.full_text().contains("250 PLAYERS MAX") and api.full_text().contains("ASKS AGAIN THE NEXT TIME IT STARTS") and not api.full_text().contains("OWNER")
		and ServerApi.SERVER_FULL_FMT % ServerApi.MAX_ACCOUNTS == ServerApi.SERVER_FULL_TEXT, "cfg: SERVER IS FULL says the server's own limit")
	api.free()


## THE WELCOME BONUS: a new account's "bonus" row, shown once.
func _bonus() -> void:
	var path := BONUS_TEST
	ServerApi.drop_recovery(path)
	var now := Cloud.unix_ms()
	var ledger := [{"d": 5, "kind": "daily", "ref": "", "at": now - 1000, "bal": 15}, {"d": 10, "kind": "bonus", "ref": "", "at": now - 5000, "bal": 10}]
	_check(ServerApi.bonus_row(ServerApi.clean_ledger(ledger)) == {"d": 10, "at": now - 5000} and ServerApi.bonus_row([]).is_empty()
		and ServerApi.bonus_row([{"d": 0, "kind": "bonus", "at": 1}]).is_empty(), "bonus: the ledger's welcome bonus row")
	var api := _api()
	var ready := [0]
	api.bonus_ready.connect(func() -> void: ready[0] += 1)
	var me := {"ok": true, "coins": 15, "win_coins": 0, "ledger": ledger, "now": now}
	answers = [[200, me]]
	api.fetch_me()
	_check(ready[0] == 1 and int(api.bonus_due.get("d", 0)) == 10, "bonus: a welcome bonus not shown yet: due (bonus_ready)")
	answers = [[200, me]]
	api.fetch_me()
	_check(ready[0] == 1, "bonus: said once while due")
	api.bonus_shown()
	_check(api.bonus_due.is_empty() and ServerApi.bonus_seen(cloud.my_id, now - 5000, path), "bonus: shown: kept on this phone")
	answers = [[200, me]]
	api.fetch_me()
	_check(ready[0] == 1 and api.bonus_due.is_empty(), "bonus: never again for this account")
	_check(not ServerApi.bonus_seen("z".repeat(32), now - 5000, path), "bonus: another account's is not seen")
	ServerApi.drop_recovery(path)
	answers = [[200, me.merged({"ledger": [{"d": 10, "kind": "bonus", "ref": "", "at": now - ServerApi.BONUS_SHOW_MS - 60000, "bal": 10}]}, true)]]
	api.fetch_me()
	_check(ready[0] == 1 and api.bonus_due.is_empty(), "bonus: an old one (an account of before, the game installed again later): not shown")
	answers = [[200, {"ok": true, "coins": 10, "fresh": true, "recovery": "", "daily": 0, "now": now}], [200, me]]
	api.hello()
	_check(ready[0] == 2 and int(api.bonus_due.get("d", 0)) == 10, "bonus: a new account's first hello: its ledger read, the bonus due")
	api.forget()
	_check(api.bonus_due.is_empty(), "bonus: DELETE MY DATA forgets it")
	ServerApi.drop_recovery(path)
	api.free()


## ONE WELCOME BONUS PER PLAYER: RESTORE COINS from an old phone that had its own welcome bonus
## gives this account's back (recover's bonus_back; a "bonus" row with d < 0 in the ledger). The
## lobby never says WELCOME BONUS +10 COINS for coins that went back: neither one still waiting when
## the restore answers, nor one a later ledger brings.
func _bonus_back() -> void:
	var path := BONUS_TEST
	ServerApi.drop_recovery(path)
	var now := Cloud.unix_ms()
	var old_id := "0".repeat(32)
	var given := {"d": 10, "kind": "bonus", "ref": "", "at": now - 60000, "bal": 10}
	var moved := {"d": 10, "kind": "recover_in", "ref": old_id, "at": now - 1000, "bal": 20}
	var back := {"d": -10, "kind": "bonus", "ref": old_id, "at": now - 1000, "bal": 10}
	# the ledger's word on it: the newest "bonus" row, or "bonus" rows that add up to 0 or less
	_check(ServerApi.bonus_went_back([back, moved, given]) and ServerApi.bonus_row([back, moved, given]).is_empty()
		and not ServerApi.bonus_went_back([given]) and ServerApi.bonus_row([given]) == {"d": 10, "at": now - 60000}
		and not ServerApi.bonus_went_back([]) and not ServerApi.bonus_went_back([moved]),
		"bonus back: a take-back row (d < 0) after the welcome bonus: it went back, no bonus row to show")
	var half := {"d": -5, "kind": "bonus", "ref": old_id, "at": now - 1000, "bal": 30}
	var gift := {"d": -5, "kind": "gift", "ref": old_id, "at": now - 30000, "bal": 5}
	_check(ServerApi.bonus_went_back([half, moved, gift, given]) and ServerApi.bonus_row([half, moved, gift, given]).is_empty(),
		"bonus back: part of it taken back (the rest was spent): it went back all the same")
	_check(ServerApi.bonus_went_back([given.merged({"d": 10}, true), {"d": -20, "kind": "bonus", "at": 1}])
		and ServerApi.bonus_went_back([{"d": -10, "kind": "bonus", "at": 5}]),
		"bonus back: bonus rows that add up to 0 or less (or a take-back alone, its bonus past the newest 20 rows)")
	var renewed := {"d": 10, "kind": "bonus", "ref": "", "at": now - 500, "bal": 10}
	_check(not ServerApi.bonus_went_back([renewed, back, moved, given]) and ServerApi.bonus_row([renewed, back, moved, given]) == {"d": 10, "at": now - 500},
		"bonus back: a newer bonus after an older take-back (an admin DELETE's new account, same id): that one is shown")
	_check(ServerApi.bonus_back_of({"bonus_back": 10}) == 10 and ServerApi.bonus_back_of({"bonus_back": 5.0}) == 5 and ServerApi.bonus_back_of({}) == 0
		and ServerApi.bonus_back_of({"bonus_back": "10"}) == 0 and ServerApi.bonus_back_of({"bonus_back": -10}) == 0 and ServerApi.bonus_back_of({"bonus_back": 2.5}) == 0,
		"bonus back: recover's bonus_back read (none, or not a whole number: 0)")
	# what the player reads: COINS RESTORED's line, the WELCOME BONUS's rule
	_check(LobbyCoins.restored_text(210, 0) == "Your coins and diamonds are on this phone now: 210 in all."
		and LobbyCoins.restored_text(400, 10) == "Your coins and diamonds are on this phone now: 400 in all.\nThis phone's welcome bonus (10 coins) went back: one welcome bonus per player."
		and LobbyCoins.restored_text(209, 1).ends_with("\nThis phone's welcome bonus (1 coin) went back: one welcome bonus per player."),
		"bonus back: COINS RESTORED says the coins in all and, when it went back, this phone's welcome bonus (one per player)")
	_check(LobbyCoins.BONUS_RULE.begins_with("One welcome bonus per player") and LobbyCoins.BONUS_RULE.contains("RESTORE COINS")
		and LobbyCoins.BONUS_RULE.contains("this one goes back"), "bonus back: the WELCOME BONUS says one per player, and what RESTORE COINS does to it")
	# the reviewer's case: a bonus due, not said yet (the COINS page over the lobby), then RESTORE
	# COINS gives it back: never shown, and kept as shown even before the ledger is read again
	var api := _api()
	var ready := [0]
	api.bonus_ready.connect(func() -> void: ready[0] += 1)
	var me := {"ok": true, "coins": 10, "win_coins": 0, "ledger": [given], "now": now}
	answers = [[200, me]]
	api.fetch_me()
	_check(ready[0] == 1 and int(api.bonus_due.get("d", 0)) == 10, "bonus back: a new account's bonus due (not said yet)")
	answers = [[200, {"ok": true, "coins": 10, "win_coins": 0, "bonus_back": 10, "now": now}]]     # (/v1/me after it: no answer)
	api.recover("WXYZ-WXYZ-WXYZ")
	_check(api.bonus_due.is_empty() and ServerApi.bonus_seen(cloud.my_id, now - 60000, path) and api.coins == 10,
		"bonus back: RESTORE COINS gave it back: the waiting WELCOME BONUS dropped and kept as shown")
	answers = [[200, me]]
	api.fetch_me()
	_check(ready[0] == 1 and api.bonus_due.is_empty(), "bonus back: ... never due again, even from a ledger of before the restore")
	ServerApi.drop_recovery(path)
	# the same bonus waiting when the ledger brings the take-back (the restore's own answer missed)
	answers = [[200, me]]
	api.fetch_me()
	_check(ready[0] == 2 and not api.bonus_due.is_empty(), "bonus back: (due again on a phone that never kept it)")
	answers = [[200, me.merged({"ledger": [back, moved, given]}, true)]]
	api.fetch_me()
	_check(ready[0] == 2 and api.bonus_due.is_empty() and ServerApi.bonus_seen(cloud.my_id, now - 60000, path),
		"bonus back: the ledger's take-back drops the waiting WELCOME BONUS, kept as shown")
	ServerApi.drop_recovery(path)
	answers = [[200, me.merged({"ledger": [back, moved, given]}, true)]]
	api.fetch_me()
	_check(ready[0] == 2 and api.bonus_due.is_empty(), "bonus back: a ledger with the take-back never makes it due (nothing kept here)")
	# a restore that gave nothing back (the old phone never had a bonus): the bonus stays, and is said
	answers = [[200, me]]
	api.fetch_me()
	answers = [[200, {"ok": true, "coins": 30, "win_coins": 5, "bonus_back": 0, "now": now}]]
	api.recover("WXYZ-WXYZ-WXYZ")
	_check(ready[0] == 3 and int(api.bonus_due.get("d", 0)) == 10 and not ServerApi.bonus_seen(cloud.my_id, now - 60000, path),
		"bonus back: a restore with nothing given back keeps the WELCOME BONUS due")
	ServerApi.drop_recovery(path)
	api.free()


## RESTORE COINS whose answer is slow or never comes (the reviewers' cases: the player backed out
## while RESTORING..., the answer lost to the time out while the server did the restore). While a
## /v1/recover is out, and after one got no answer until the ledger says what the server did, no
## WELCOME BONUS shows (restore_pending): it may be the one that restore gives back. COINS RESTORED
## is kept for whoever can say it (restored): the popup that asked may be gone. A refusal is the
## server's word that nothing moved: nothing is held.
func _restore_unknown() -> void:
	var path := BONUS_TEST
	ServerApi.drop_recovery(path)
	var now := Cloud.unix_ms()
	var old_id := "0".repeat(32)
	var given := {"d": 10, "kind": "bonus", "ref": "", "at": now - 60000, "bal": 10}
	var me := {"ok": true, "coins": 10, "win_coins": 0, "ledger": [given], "now": now}
	# the ledger's word on a restore since a time: its "recover_in" row, the take-back the same batch wrote
	var moved := {"d": 10, "kind": "recover_in", "ref": old_id, "at": now + 5, "bal": 20}
	var back := {"d": -10, "kind": "bonus", "ref": old_id, "at": now + 5, "bal": 10}
	var other := {"d": -10, "kind": "bonus", "ref": "1".repeat(32), "at": now + 5, "bal": 10}
	_check(ServerApi.restore_row([back, moved, given], now) == {"at": now + 5, "ref": old_id, "bonus_back": 10}
		and ServerApi.restore_row([moved, given], now) == {"at": now + 5, "ref": old_id, "bonus_back": 0}
		and int(ServerApi.restore_row([other, moved], now).get("bonus_back", -1)) == 0
		and ServerApi.restore_row([back, moved, given], now + 6).is_empty() and ServerApi.restore_row([given], 0).is_empty()
		and ServerApi.restore_row([], 0).is_empty(),
		"restore unknown: the ledger's restore since a time (recover_in), with the bonus it gave back (same old account, same time)")
	var api := _api(true) as ShownServer
	api.shown = false                     # (_process: no hello, no poll, until the poll's own case)
	var ready := [0, true]                # (how often COINS RESTORED was to say, and never with a WELCOME BONUS still due)
	api.restored_ready.connect(func() -> void:
		ready[0] += 1
		ready[1] = ready[1] and api.bonus_due.is_empty())
	answers = [[200, me]]
	api.fetch_me()
	_check(not api.bonus_due.is_empty() and not api.restore_pending() and api.restored.is_empty(), "restore unknown: (a WELCOME BONUS due, no restore out)")
	# a slow answer: RESTORING... for a while (the player may back out meanwhile)
	hold = true
	api.recover("WXYZ-WXYZ-WXYZ")
	_check(api.restore_pending() and not api.bonus_due.is_empty() and api.restored.is_empty() and ready[0] == 0,
		"restore unknown: RESTORE sent, its answer slow: not known yet, no WELCOME BONUS meanwhile (restore_pending)")
	answers = [[200, {"ok": true, "coins": 10, "win_coins": 0, "bonus_back": 10, "now": now}], [200, me.merged({"ledger": [back, moved, given]}, true)]]
	_release()
	_check(not api.restore_pending() and api.bonus_due.is_empty() and api.restored == {"coins": 10, "bonus_back": 10} and ready[0] == 1 and ready[1],
		"restore unknown: the slow answer (bonus_back 10): the WELCOME BONUS dropped, COINS RESTORED kept for whoever says it (restored_ready)")
	_check(api.take_restored() == {"coins": 10, "bonus_back": 10} and api.take_restored().is_empty() and api.restored.is_empty(),
		"restore unknown: COINS RESTORED handed over once (take_restored)")
	# no answer at all (the time out), the server did it: the ledger read at once says so
	ServerApi.drop_recovery(path)
	answers = [[200, me]]
	api.fetch_me()
	_check(not api.bonus_due.is_empty(), "restore unknown: (the WELCOME BONUS due again, on a phone that never kept it)")
	answers = []
	api.recover("WXYZ-WXYZ-WXYZ")
	_check(api.restore_pending() and not api.bonus_due.is_empty() and api.restored.is_empty(),
		"restore unknown: no answer at all: still not known, no WELCOME BONUS (the server may have taken it back)")
	var later := Cloud.unix_ms() + 1000                  # (the server's rows: after the phone sent it)
	var n := sent.size()
	answers = [[200, me.merged({"ledger": [back.merged({"at": later}, true), moved.merged({"at": later}, true), given]}, true)]]
	api._process(0.0)
	_check(sent.size() == n + 1 and String(sent[-1].path).ends_with("/v1/me") and not api.restore_pending() and api.bonus_due.is_empty()
		and api.restored == {"coins": 10, "bonus_back": 10} and ready[0] == 2 and ready[1],
		"restore unknown: the ledger read after it shows the restore: COINS RESTORED with the bonus that went back, no WELCOME BONUS (dropped first)")
	api.take_restored()
	# no answer, and the server never did it: too soon to tell at once; RESTORE_SETTLE_MS later, not done
	ServerApi.drop_recovery(path)
	answers = [[200, me]]
	api.fetch_me()
	answers = []
	api.recover("WXYZ-WXYZ-WXYZ")
	answers = [[200, me]]
	api._process(0.0)
	_check(api.restore_pending() and not api.bonus_due.is_empty() and api.restored.is_empty(),
		"restore unknown: a ledger asked at once without it: too soon to tell (the server may do it yet), still no WELCOME BONUS")
	api._unsure["ms"] = int(api._unsure.ms) - ServerApi.RESTORE_SETTLE_MS       # (that long after it was sent)
	api.hello_ok = true
	api.shown = true
	n = sent.size()
	answers = [[200, {"ok": true, "coins": 10, "win_coins": 0, "active": "", "invites": [], "now": now}], [200, me]]
	api._process(ServerApi.POLL_S + 1.0)
	api.shown = false
	_check(sent.size() == n + 2 and String(sent[-1].path).ends_with("/v1/me") and not api.restore_pending() and not api.bonus_due.is_empty()
		and api.restored.is_empty() and ready[0] == 2,
		"restore unknown: the poll's ledger, still without it, that long after: never done; the WELCOME BONUS is the player's again")
	# a refusal: the server's word that nothing moved
	answers = [[404, {"ok": false, "err": "code"}]]
	n = sent.size()
	api.recover("WXYZ-WXYZ-WXYZ")
	api._process(0.0)
	_check(not api.restore_pending() and not api.bonus_due.is_empty() and api.restored.is_empty() and sent.size() == n + 1,
		"restore unknown: refused (CODE NOT FOUND): nothing held, no ledger asked for it")
	# no answer, then again with the same code: CODE NOT FOUND, as the first one used it: COINS RESTORED
	answers = []
	api.recover("WXYZ-WXYZ-WXYZ")
	later = Cloud.unix_ms() + 1000
	answers = [[404, {"ok": false, "err": "code"}], [200, me.merged({"ledger": [back.merged({"at": later}, true), moved.merged({"at": later}, true), given]}, true)]]
	api.recover("WXYZ-WXYZ-WXYZ")
	api._process(0.0)
	_check(not api.restore_pending() and api.bonus_due.is_empty() and api.restored == {"coins": 10, "bonus_back": 10},
		"restore unknown: no answer, then CODE NOT FOUND again (the first one used it): the ledger says the first was done, COINS RESTORED")
	api.take_restored()
	# two with no answer in a row: the server has until RESTORE_SETTLE_MS after the latest, not the first
	ServerApi.drop_recovery(path)
	answers = [[200, me]]
	api.fetch_me()
	answers = []
	api.recover("WXYZ-WXYZ-WXYZ")
	api._unsure["ms"] = int(api._unsure.ms) - ServerApi.RESTORE_SETTLE_MS       # (the first sent that long ago)
	api.recover("WXYZ-WXYZ-WXYZ")
	answers = [[200, me]]
	api._process(0.0)
	_check(api.restore_pending() and not api.bonus_due.is_empty() and api.restored.is_empty(),
		"restore unknown: a second one with no answer: a ledger asked at once is too soon for it (the first one's time does not count)")
	api._unsure["ms"] = int(api._unsure.ms) - ServerApi.RESTORE_SETTLE_MS       # (the second sent that long ago too)
	answers = [[200, me]]
	api.fetch_me()
	_check(not api.restore_pending() and not api.bonus_due.is_empty() and api.restored.is_empty(),
		"restore unknown: ... and a ledger that long after the second, without either: neither was done, the WELCOME BONUS is the player's")
	# DELETE MY DATA with a RESTORE waiting behind a call out: never sent, nothing left behind
	hold = true
	api.fetch_me()
	api.recover("WXYZ-WXYZ-WXYZ")
	n = sent.size()
	api.forget()
	api._process(0.0)
	_check(not api.restore_pending() and api.restored.is_empty() and sent.size() == n,
		"restore unknown: DELETE MY DATA with a RESTORE waiting: never sent, nothing held, no ledger asked")
	answers = [[200, me]]
	_release()
	ServerApi.drop_recovery(path)
	api.free()


## RESTORE COINS waits while this account is in a paid room: one this phone made or joined (paid), or
## the one the server says it is in (active: also after the app was started again). paid_changed when
## the server's changes (the COINS page follows it), not for the same answer again; out of it at once
## when its /leave (or /cancel) is answered.
func _paid_room() -> void:
	var api := _api()
	var changed := [0]
	api.paid_changed.connect(func() -> void: changed[0] += 1)
	_check(not api.in_paid_room() and api.active_tid == "", "paid room: none at first")
	answers = [[200, {"ok": true, "coins": 180, "win_coins": 0, "active": "t5", "invites": [], "now": 1}]]
	api.poll_lobby()
	_check(api.in_paid_room() and api.active_tid == "t5" and changed[0] == 1,
		"paid room: the server says this account is in one (/v1/lobby's active): in it, paid_changed")
	answers = [[200, {"ok": true, "coins": 180, "win_coins": 0, "active": "t5", "ledger": []}]]
	api.fetch_me()
	_check(api.in_paid_room() and changed[0] == 1, "paid room: the same answer again: no paid_changed (the COINS page not built again)")
	answers = [[200, {"ok": true, "coins": 200, "win_coins": 0, "active": "", "ledger": []}]]
	api.fetch_me()
	_check(not api.in_paid_room() and changed[0] == 2, "paid room: its match over (/v1/me's active \"\"): out of it, paid_changed")
	answers = [[200, {"ok": true, "coins": 200, "win_coins": 0, "active": 5, "invites": []}]]
	api.poll_lobby()
	_check(not api.in_paid_room() and changed[0] == 2, "paid room: an active that is not a text: none")
	# one this phone joins: in it at once; its /leave answered: out of it at once (not a poll later)
	answers = [[200, {"ok": true, "coins": 180, "win_coins": 0}]]
	api.join_challenge({"tid": "t6", "fee": 20, "code": "777777", "host": "h".repeat(32), "size": 1, "name": "DUEL"})
	_check(api.in_paid_room() and api.active_tid == "", "paid room: joined here: in it before any poll")
	answers = [[200, {"ok": true, "coins": 180, "win_coins": 0, "active": "t6", "invites": []}]]
	api.poll_lobby()
	answers = [[200, {"ok": true, "coins": 200, "win_coins": 0}]]
	api.drop_paid()
	_check(not api.in_paid_room() and api.paid.is_empty() and api.active_tid == "" and String(sent[-1].path).ends_with("/v1/t/t6/leave"),
		"paid room: left (/leave answered): out of it at once")
	# a /leave nobody answered: the server's word stands until it says otherwise
	answers = [[200, {"ok": true, "coins": 180, "win_coins": 0}], [200, {"ok": true, "coins": 180, "win_coins": 0, "active": "t7", "invites": []}]]
	api.join_challenge({"tid": "t7", "fee": 20, "code": "888888", "host": "h".repeat(32), "size": 1, "name": "DUEL"})
	api.poll_lobby()
	api.drop_paid()
	_check(api.paid.is_empty() and api.in_paid_room() and api.active_tid == "t7", "paid room: a /leave not answered: still in it as the server last said")
	answers = [[200, {"ok": true, "coins": 180, "win_coins": 0, "active": "t8", "invites": []}]]
	api.poll_lobby()
	answers = [[200, {"ok": true, "coins": 200, "win_coins": 0}]]
	api.paid = {"tid": "t9", "role": "player", "code": "999999", "fee": 20, "size": 1, "started": false}
	api.drop_paid()
	_check(api.in_paid_room() and api.active_tid == "t8", "paid room: another room's /leave answered: the server's room still stands")
	api.forget()
	_check(not api.in_paid_room() and api.active_tid == "", "paid room: DELETE MY DATA forgets it")
	api.free()
