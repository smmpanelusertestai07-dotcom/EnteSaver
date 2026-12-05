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
## - CREATE ROOM's ENTRY FEE row (FREE, 5 ... 50) and its lines; a PAID row marked by its room ID AND
##   host (never another host's room with the same ID); the roster START sends and "unpaid"'s names;
##   a room's ID asked at the server (/v1/t/open?code=); /t/create's body; /beat until the challenge
##   is no longer "started"; win_team (BLUE 0, ORANGE 1, -1); the outcome lines (this player's own
##   prize) and the report at the end;
## - a paid room that closes or a join that ends before START: /cancel, /leave (also when the
##   window closes); a START that came first keeps it;
## - the invites shown: never muted, a blocked host's, this phone's own, too old or while busy;
## - the recovery code kept for its account only, never sent, dropped by I SAVED IT and by forget;
## - BUY COINS: the packs, an order (POST /v1/buy), its state (pending, paid: both balances, expired),
##   the last order kept for CHECK LAST PAYMENT, the QR's SVG to a texture, the clock;
## - the prize banner's numbers (the pot, a team game's share, the count up).
## The settings' version 10 (PAID CHALLENGE INVITES) is in tests/run_tests.gd's _test_settings_v6.

var t: Node
var sent: Array = []           # the fake transport's requests: {method, url, path, headers, body}
var answers: Array = []        # [code, Dictionary] for the next requests, in order (none left: no answer)
var cloud: Cloud               # this phone's identity in the tests (a key of its own)
const RECOVERY_TEST := "user://server_unit_recovery.json"
const CODE := "ABCD-EFGH-JKLM"
const ORDER_TEST := "user://server_unit_order.json"
const OID := "WA0123456789ABCDEF01234567"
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
	me._follow_paid()
	me._invites()
	me._recovery()
	me._texts()
	me._buy()
	me._prize()
	me.cloud.free()


func _check(cond: bool, what: String) -> void:
	t.call("_check", cond, what)


func _transport(req: Dictionary, done: Callable) -> void:
	sent.append(req)
	if answers.is_empty():
		done.call(0, "")
		return
	var a: Array = answers.pop_front()
	done.call(int(a[0]), JSON.stringify(a[1]))


## A fresh client on the fake transport, signing with `cloud`.
func _api(shown := false) -> ServerApi:
	var api: ServerApi = ShownServer.new() if shown else ServerApi.new()
	api.transport = _transport
	api.identity = cloud
	api.recovery_path = RECOVERY_TEST
	sent.clear()
	answers.clear()
	return api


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
	_check(ServerApi.base_url() == (was.trim_suffix("/") if was != "" else ServerApi.BASE_URL), "server: the base URL back")
	api.free()


func _retries() -> void:
	ServerApi.drop_recovery(RECOVERY_TEST)
	var api := _api()
	var got := []
	var hello_ok := {"ok": true, "id": cloud.my_id, "coins": 200, "fresh": true, "recovery": CODE, "daily": 50, "now": 1}
	answers = [[401, {"ok": false, "err": "hello"}], [200, hello_ok], [200, {"ok": true, "coins": 200, "ledger": [], "now": 2}]]
	api.fetch_me(func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	var paths := sent.map(func(r: Dictionary) -> String: return String(r.path).trim_prefix(ServerApi.base_path()))
	_check(paths == ["/v1/me", ServerApi.HELLO_PATH, "/v1/me"] and got == [[true, ""]],
		"server: 401 hello -> hello, then the call once more (%s)" % str(paths))
	var hb: Variant = JSON.parse_string(String(sent[1].body)) if sent.size() > 1 else null
	_check(hb is Dictionary and String((hb as Dictionary).get("pk", "")) == cloud.public_key_pem() and (hb as Dictionary).has("name")
		and (hb as Dictionary).has("ver"), "server: hello carries the public key, the name and the version")
	_check(api.hello_ok and api.fresh and api.coins == 200 and api.daily == 50, "server: hello's coins, fresh and daily coins are kept")
	_check(ServerApi.kept_recovery(cloud.my_id, RECOVERY_TEST) == CODE, "server: the first hello's recovery code is kept on this phone")
	got.clear()
	sent.clear()
	answers = [[401, {"ok": false, "err": "hello"}], [200, hello_ok], [401, {"ok": false, "err": "hello"}], [200, {"ok": true}]]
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
	_check(ServerApi.fee_choices() == [0, 5, 10, 20, 30, 40, 50] and ServerApi.FEES == [5, 10, 20, 30, 40, 50],
		"server: the fees are 5, 10, 20, 30, 40 and 50")
	_check(ServerApi.create_fees(true) == [5, 10, 20, 30, 40, 50] and ServerApi.create_fees(false).is_empty(),
		"server: CREATE on PAID CUSTOM offers 5 .. 50 (no FREE), on CUSTOM ROOM no fee")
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
	_check(line != null and line.text == RoomCreate.fee_line(20, 2) and line.text.contains("UP TO 80") and RoomCreate.fee_line(0, 2) == RoomCreate.FREE_LINE,
		"server: the line under it says the pool of a full room")
	_check(RoomCreate.create_caption(0) == "CREATE ROOM" and RoomCreate.create_caption(20) == "CREATE PAID ROOM"
		and RoomCreate.fee_line(20, 2).contains("ONLY WHEN THE MATCH STARTS"), "server: CREATE PAID ROOM pays nothing: the host's fee is taken at START")
	page.free()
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
	_check(ServerApi.clean_card(raw.merged({"fee": 7}, true)).is_empty() and ServerApi.clean_card(raw.merged({"size": 3}, true)).is_empty()
		and ServerApi.clean_card(raw.merged({"tid": ""}, true)).is_empty() and ServerApi.clean_card("x").is_empty(),
		"server: a CARD with a fee or size off the list, or no tid, is dropped")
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
	_check(not api.closed and sent.size() == 2 and String(sent[1].path).ends_with(ServerApi.HELLO_PATH), "server: DELETE MY DATA (a new key): hello again")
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
	api.paid = {"tid": "b1", "role": "player", "code": "1", "fee": 5, "started": true, "started_ms": Time.get_ticks_msec()}
	answers = [[200, {"ok": true, "state": "started"}], [200, {"ok": true, "state": "refunded"}]]
	api._beat_t = 0.0
	api._beat(0.1)
	api._beat(ServerApi.BEAT_S)
	api._beat(ServerApi.BEAT_S)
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
	_check(ServerApi.outcome_line("done", won, "", me, 20) == "+40 COINS WON" and ServerApi.outcome_line("done", lost, "", me, 20) == "ENTRY LOST"
		and ServerApi.outcome_line("done", lost, "won", me, 20) == "+40 COINS WON" and ServerApi.outcome_line("done", won, "lost", "z", 20) == "ENTRY LOST",
		"server: +N COINS WON / ENTRY LOST")
	_check(ServerApi.outcome_line("refunded", {}, "", me, 20) == "REFUNDED 20 COINS"
		and ServerApi.outcome_line("done", {"win_team": -1, "prize_each": 0, "winners": []}, "", me, 20) == "REFUNDED 20 COINS"
		and ServerApi.outcome_line("started", {}, "refunded", me, 10) == "REFUNDED 10 COINS", "server: REFUNDED N COINS")
	_check(ServerApi.outcome_line("done", won, "won", me, 20, 41) == "+41 COINS WON" and ServerApi.outcome_line("done", won, "", me, 20, 0) == "+40 COINS WON",
		"server: the prize this player won (me.prize: a share's leftover coins too)")
	var page := {"t": {"state": "done", "outcome": won}, "players": [], "me": {"st": "won", "team": 1, "prize": 41}}
	_check(ServerApi.page_line(page, me, 20) == "+41 COINS WON" and ServerApi.page_line({"t": {"state": "started", "outcome": null}, "me": null}, me, 20) == ServerApi.WAITING_LINE
		and ServerApi.page_line({"t": {"state": "started"}, "me": {"st": "refunded", "prize": 0}}, me, 20) == "REFUNDED 20 COINS",
		"server: GET /v1/t/<tid>'s line (left out of the roster at START: the fee back)")
	_check(ServerApi.outcome_line("started", {}, "paid", me, 20) == ServerApi.WAITING_LINE and ServerApi.outcome_line("", {}, "", me, 20) == ServerApi.WAITING_LINE
		and ServerApi.WAITING_LINE == "WAITING FOR THE RESULT...", "server: WAITING FOR THE RESULT... while it is not decided")
	var api := _api()
	api.paid = {"tid": "t5", "fee": 20, "role": "player", "code": "1", "started": true, "team": 1}
	var lines := []
	answers = [[200, {"ok": true, "settled": true, "outcome": won, "coins": 240}]]
	api.report_result(1, false, func(x: String) -> void: lines.append(x))
	var body: Variant = JSON.parse_string(String(sent[0].body)) if not sent.is_empty() else null
	_check(String(sent[0].path).ends_with("/v1/t/t5/result") and body is Dictionary and int((body as Dictionary).win_team) == 1
		and (body as Dictionary).cheat == false, "server: /result carries the side that won and cheat")
	_check(lines == [ServerApi.WAITING_LINE, "+40 COINS WON"] and api.coins == 240 and not api.result_due(),
		"server: the outcome line: WAITING at once, the prize once settled")
	_check(sent.size() == 2 and String(sent[1].path).ends_with("/v1/t/t5") and String(sent[1].method) == "GET",
		"server: a prize won: the challenge read once for this player's own prize")
	api.report_result(0, false, func(x: String) -> void: lines.append(x))
	_check(sent.size() == 2 and lines.size() == 2, "server: one report a match")
	lines.clear()
	sent.clear()
	api.paid = {"tid": "t6", "fee": 20, "role": "player", "code": "1", "started": true, "team": 0}
	answers = [[200, {"ok": true, "settled": true, "outcome": won, "coins": 240}], [200, page.merged({"ok": true})]]
	api.report_result(0, false, func(x: String) -> void: lines.append(x))
	_check(lines == [ServerApi.WAITING_LINE, "+40 COINS WON", "+41 COINS WON"], "server: then the line with this player's own prize (%s)" % str(lines))
	lines.clear()
	api._read_outcome("t5", 20, me, 0, func(x: String) -> void: lines.append(x))
	_check(lines == [ServerApi.LATER_LINE], "server: the reads done, the line says the coins will show it")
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
		raw.merged({"tid": "i4", "fee": 3}, true)])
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
	answers = [[200, {"ok": true, "coins": 200, "fresh": true, "recovery": CODE, "daily": 0, "now": 1}], [200, {"ok": true, "coins": 200}],
		[200, {"ok": true, "coins": 200, "ledger": []}], [200, {"ok": true, "coins": 200}]]
	api.hello()
	api.poll_lobby()
	api.fetch_me()
	api.recover("WXYZ-WXYZ-WXYZ")
	var leaked := false
	for r: Dictionary in sent:
		if String(r.url).contains("ABCD") or String(r.body).contains(CODE) or " ".join(r.headers as PackedStringArray).contains(CODE):
			leaked = true
	_check(ServerApi.kept_recovery(cloud.my_id, path) == CODE and sent.size() == 4 and not leaked, "server: the kept recovery code is never sent")
	_check(String(sent[3].body).contains("WXYZ-WXYZ-WXYZ"), "server: RESTORE COINS sends only the code typed")
	api.forget()
	_check(ServerApi.kept_recovery(cloud.my_id, path) == "" and api.coins == -1 and api.paid.is_empty() and api.invites.is_empty(),
		"server: DELETE MY DATA forgets the coins shown and the recovery code")
	api.free()
	_check(ServerApi.clean_code("abcd efgh-jklm") == CODE and ServerApi.clean_code("ABCD-EFGH-JKL") == "" and ServerApi.clean_code("") == "",
		"server: a typed recovery code is taken in any case, with any spaces and dashes")
	_check(ServerApi.clean_code("ABCD-EFGH-JKL1") == "" and ServerApi.clean_code("ABCD-EFGH-JKLO") == "" and ServerApi.clean_code("ABCD_EFGH_JKLM") == "",
		"server: a recovery code has the server's letters only (no digits, no I or O)")


func _texts() -> void:
	_check(LobbyCoins.fee_text(20) == "ENTRY FEE 20 COINS - the winners share the pool - refunded if the match does not start or no result is agreed",
		"server: the fee question's sentence")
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
		and LobbyCoins.restore_error("net") == ServerApi.NO_ANSWER, "server: RESTORE COINS says why a code did not work")
	_check(ServerApi.coins_text(-1) == "--" and ServerApi.coins_text(0) == "0" and ServerApi.coins_text(1250) == "1250", "server: the coin pill's text")
	_check(ServerApi.ledger_word("prize") == "PRIZE" and ServerApi.ledger_word("odd") == "ODD"
		and ServerApi.clean_ledger([{"d": 5, "kind": "daily", "at": 3, "bal": 9}, {"x": 1}, "no"]) == [{"d": 5, "kind": "daily", "ref": "", "at": 3, "bal": 9}],
		"server: the ledger's rows cleaned and named")
	_check(ServerApi.PACKS.map(func(p: Dictionary) -> String: return ServerApi.pack_text(p)) == ["10 COINS ₹1", "100 COINS ₹10",
		"500 COINS ₹50", "1000 COINS ₹100"], "server: BUY COINS shows the 10, 100, 500 and 1000 packs with their prices")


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
	var answer := {"ok": true, "oid": OID, "pack": "c100", "coins": 100, "inr": "10.00", "qr_svg": QR_B64, "ttl": 180,
		"pay_url": "https://tranzupi.com/pay/x"}
	answers = [[200, answer]]
	api.buy("c100", func(ok: bool, o: Dictionary, err: String) -> void: got.append([ok, o, err]))
	var body: Variant = JSON.parse_string(String(sent[0].body)) if not sent.is_empty() else null
	_check(String(sent[0].path).ends_with("/v1/buy") and body is Dictionary and String((body as Dictionary).get("pack", "")) == "c100",
		"buy: POST /v1/buy {pack}")
	var order: Dictionary = got[0][1] if not got.is_empty() else {}
	_check(not got.is_empty() and got[0][0] and String(order.oid) == OID and int(order.coins) == 100 and String(order.inr) == "10.00"
		and int(order.until_ms) > Time.get_ticks_msec() + 170000, "buy: the order, its QR's end on this phone's clock")
	_check(String(api.last_order().get("oid", "")) == OID, "buy: the order is kept as today's last (CHECK LAST PAYMENT)")
	_check(LobbyBuy.qr_texture(QR_B64) != null and is_equal_approx(LobbyBuy.qr_texture(QR_B64).get_width(), LobbyBuy.QR_PX)
		and LobbyBuy.qr_texture("") == null and LobbyBuy.qr_texture("bm90IGFuIHN2Zw==") == null, "buy: the QR's SVG becomes a texture of QR_PX")
	_check(LobbyBuy.clock(180) == "03:00" and LobbyBuy.clock(29) == "00:29" and LobbyBuy.clock(-4) == "00:00"
		and LobbyBuy.price_line(order) == "₹10.00 · 100 COINS", "buy: the clock and the price line")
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
	api.buy("c10", func(ok: bool, o: Dictionary, err: String) -> void: got.append([ok, o, err]))
	_check(got == [[false, {}, "pay"]] and String(api.last_order().get("oid", "")) == OID, "buy: a broken answer is PAYMENT SERVICE BUSY (the last order stays)")
	got.clear()
	answers = [[429, {"ok": false, "err": "slow"}]]
	api.buy("c10", func(ok: bool, o: Dictionary, err: String) -> void: got.append([ok, o, err]))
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
