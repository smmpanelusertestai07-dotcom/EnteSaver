extends RefCounted
## Unit tests of 1.13's COINS, TRANSACTIONS, PAID CUSTOM, chat and typing parts (run from
## tests/run_tests.gd; no network: a fake transport answers at once from `answers`):
## - TRANSACTIONS (GET /v1/tx): ledger rows and orders merged (an order with a ledger row once; a
##   pending / failed / expired one from `orders`; one made here the server did not list), newest
##   first, the filters ALL / ADDED / MATCHES / WITHDRAWALS, the status pills, IST times, rupees,
##   reasons kept to one printable line; 404 "route" says SERVER NOT REACHABLE;
## - the orders kept here: a list (ORDERS_MAX, a day at most), check_orders asks each one not
##   finished once, keeps the end, says coins_added for a paid one;
## - a buy that turns paid raises the pill's one balance by the pack's coins (the server adds them to
##   the coins; an older one's paid_coins are counted in too);
## - WITHDRAW (/v1/withdraw): its body, the coins, error texts, UPI IDs; no team code call is left;
## - SERVER IS FULL (403 "server_full" on a first hello);
## - PAID CUSTOM's list (team size, free places first) and its CREATE fees; the glint's timing;
## - friends' chat: CHAT_KEEP_HOURS, old messages deleted (the unread count follows), the TEAM /
##   ROOM chat in memory only;
## - KeyboardLift: the bar on top of a fake keyboard, its caption, its mirror, OK = the field's ENTER.

var t: Node
var sent: Array = []
var answers: Array = []
var cloud: Cloud
const ORDERS := "user://ui3_unit_orders.json"
const OID_A := "WA00000000000000000000000A"
const OID_B := "WA00000000000000000000000B"


static func run(runner: Node) -> void:
	var me := new()
	me.t = runner
	me.cloud = Cloud.new()
	me.cloud._use_key(Crypto.new().generate_rsa(2048))
	me._tx_items()
	me._tx_fetch()
	me._orders()
	me._buy_raises_pill()
	me._withdraw()
	me._paid_list()
	me._paid_details()
	me._server_full()
	me._chat_keep()
	me._keyboard()
	me.cloud.free()


func _check(cond: bool, what: String) -> void:
	t._check(cond, what)


func _api() -> ServerApi:
	var api := ServerApi.new()
	api.transport = _transport
	api.identity = cloud
	api.recovery_path = "user://ui3_unit_recovery.json"
	api.order_path = ORDERS
	api.drop_order()
	sent.clear()
	answers.clear()
	return api


func _transport(req: Dictionary, done: Callable) -> void:
	sent.append(req)
	if answers.is_empty():
		done.call(0, "")
		return
	var a: Array = answers.pop_front()
	done.call(int(a[0]), JSON.stringify(a[1]))


func _tx_items() -> void:
	var now := 1764800000000
	var rows := [
		{"at": now - 1000, "kind": "fee", "d": -20, "pd": 0, "ref": "t1", "reason": "Entry fee: Friday Brawl", "order": null},
		{"at": now - 500, "kind": "prize", "d": 40, "pd": 0, "ref": "t1", "reason": "Prize won: Friday Brawl", "order": null},
		{"at": now - 3000, "kind": "buy", "d": 0, "pd": 100, "ref": OID_A, "reason": "Coins bought (UPI ₹10.00)",
			"order": {"oid": OID_A, "inr": "10.00", "utr": "412345678901", "state": "paid", "pack": "c100"}},
		{"at": now - 200, "kind": "withdraw", "d": -50, "pd": 0, "ref": "w1", "reason": "Withdrawal to x@y (TEST - no money sent)", "order": null},
		{"at": now - 100, "kind": "test", "d": 1000, "pd": 0, "ref": "", "reason": "Test coins (team code)", "order": null},
		{"kind": "fee"}, "junk"]
	var orders := [
		{"oid": OID_A, "inr": "10.00", "coins": 100, "state": "paid", "utr": "412345678901", "created": now - 3100},
		{"oid": OID_B, "inr": 50, "coins": 500, "state": "pending", "utr": "", "created": now - 50},
		{"oid": "WA0000000000000000000000EX", "inr": "1.00", "coins": 10, "state": "expired", "utr": "", "created": now - 9000}]
	var local := [{"oid": "WA00000000000000000000LOCL", "coins": 10, "inr": "1.00", "pack": "c10", "at": now - 8000, "state": "pending"},
		{"oid": OID_B, "coins": 500, "inr": "50.00", "pack": "c500", "at": now - 60, "state": "pending"}]
	var items := ServerApi.tx_items(rows, orders, local)
	_check(items.size() == 8, "tx: 5 ledger rows, 2 orders without one, 1 order made here (%d)" % items.size())
	var ats := items.map(func(e: Dictionary) -> int: return int(e.at))
	var sorted := ats.duplicate()
	sorted.sort()
	sorted.reverse()
	_check(ats == sorted, "tx: newest first")
	var buy: Dictionary = items.filter(func(e: Dictionary) -> bool: return String(e.ref) == OID_A)[0]
	_check(int(buy.d) == 100 and String(buy.state) == "paid" and String(buy.order.utr) == "412345678901" and String(buy.order.inr) == "₹10",
		"tx: a buy's row: +100 (its bought coins), PAID, its UTR and ₹10")
	var pend: Dictionary = items.filter(func(e: Dictionary) -> bool: return String(e.ref) == OID_B)[0]
	_check(ServerApi.tx_status(String(pend.state)) == "PENDING" and String(pend.order.inr) == "₹50", "tx: a pending order from `orders` (once)")
	_check(ServerApi.tx_status("expired") == "EXPIRED" and ServerApi.tx_status("failed") == "FAILED" and ServerApi.tx_status("paid") == "PAID",
		"tx: the status pills")
	_check(ServerApi.tx_filter(items, "added").size() == 5 and ServerApi.tx_filter(items, "matches").size() == 2
		and ServerApi.tx_filter(items, "withdrawals").size() == 1 and ServerApi.tx_filter(items, "all").size() == 8,
		"tx: ADDED (buys, team code), MATCHES (fee, prize), WITHDRAWALS")
	var wd: Dictionary = ServerApi.tx_filter(items, "withdrawals")[0]
	_check(int(wd.d) == -50 and ServerApi.tx_reason(wd) == "WITHDRAWAL TO X@Y (TEST - NO MONEY SENT)" and (wd.order as Dictionary).is_empty(),
		"tx: a withdrawal in coins, no rupees")
	_check(ServerApi.ist_text(1764800000000) == "04 DEC 2025  ·  03:43 IST", "tx: IST time (%s)" % ServerApi.ist_text(1764800000000))
	_check(ServerApi.clean_reason("Prize:\n<b>x</b>" + "y".repeat(100)).length() == ServerApi.TX_REASON_MAX
		and not ServerApi.clean_reason("a\nb").contains("\n"), "tx: a reason kept to one line, TX_REASON_MAX long")
	_check(ServerApi.inr_text("10.00") == "₹10" and ServerApi.inr_text(10.5) == "₹10.50" and ServerApi.inr_text(null) == "", "tx: rupees")
	_check(ServerApi.tx_reason({"kind": "daily", "reason": ""}) == "DAILY COINS", "tx: no reason: the kind's words")


func _tx_fetch() -> void:
	var api := _api()
	answers = [[200, {"ok": true, "rows": [{"at": 5, "kind": "fee", "d": -10, "ref": "t", "reason": "Entry fee: X", "order": null}], "orders": []}]]
	var got := []
	api.fetch_tx(func(ok: bool, err: String) -> void: got.append([ok, err]))
	_check(not sent.is_empty() and String(sent[0].method) == "GET" and String(sent[0].path).ends_with("/v1/tx")
		and (sent[0].headers as PackedStringArray).size() >= 3, "tx: GET /v1/tx, signed")
	_check(got == [[true, ""]] and api.tx.size() == 1 and api.tx_err == "" and api.tx_ms >= 0, "tx: the rows taken")
	answers = [[404, {"ok": false, "err": "route"}]]
	got.clear()
	api.fetch_tx(func(ok: bool, err: String) -> void: got.append([ok, err]))
	_check(got == [[false, "route"]] and ServerApi.err_text(api.tx_err) == ServerApi.NO_ANSWER, "tx: 404 route says SERVER NOT REACHABLE")
	api.free()


func _orders() -> void:
	var api := _api()
	var now := Cloud.unix_ms()
	for i in 12:
		api.keep_order({"oid": "WA%024d" % i, "coins": 10, "inr": "1.00", "pack": "c10"})
	_check(api.kept_orders().size() == ServerApi.ORDERS_MAX and String(api.last_order().oid) == "WA%024d" % 11, "orders: the newest 10 kept")
	_check(ServerApi.clean_orders([{"oid": "WA1", "at": now - ServerApi.ORDERS_AGE_MS - 1}, {"oid": "WA2", "at": now}], now).size() == 1,
		"orders: none older than a day")
	api.drop_order()
	api.keep_order({"oid": OID_A, "coins": 100, "inr": "10.00", "pack": "c100"})
	api.keep_order({"oid": OID_B, "coins": 500, "inr": "50.00", "pack": "c500"})
	var added := []
	api.coins_added.connect(func(n: int) -> void: added.append(n))
	answers = [[200, {"ok": true, "state": "paid", "coins": 500, "paid_coins": 500, "balance": 0}],
		[200, {"ok": true, "coins": 0, "paid_coins": 500, "ledger": []}],     # (/v1/me after a paid one)
		[200, {"ok": true, "state": "pending", "coins": 100}]]
	var done := []
	api.check_orders(func(n: int) -> void: done.append(n))
	_check(sent.size() == 3 and String(sent[0].path).ends_with("/v1/buy/" + OID_B) and String(sent[2].path).ends_with("/v1/buy/" + OID_A)
		and done == [1] and added == [500],
		"orders: each one not finished asked once; a paid one says +500")
	_check(api.open_orders().size() == 1 and String(api.open_orders()[0].oid) == OID_A, "orders: the paid one is finished, the pending one asked again later")
	sent.clear()
	answers = [[200, {"ok": true, "state": "expired"}]]
	api.check_orders()
	_check(sent.size() == 1 and api.open_orders().is_empty(), "orders: an expired one is finished too")
	sent.clear()
	api.check_orders()
	_check(sent.is_empty(), "orders: nothing left to ask")
	api.drop_order()
	api.free()


## A buy pending then paid: the pill's count (coins + bought coins) rises by the pack's coins, in
## both of the server's ways (a test account's coins, or the bought coins).
func _buy_raises_pill() -> void:
	for way in ["coins", "paid_coins"]:
		var api := _api()
		answers = [[200, {"ok": true, "coins": 40, "paid_coins": 10, "active": "", "ledger": []}]]
		api.fetch_me()
		var before := api.total_coins()
		var seen := []
		api.coins_changed.connect(func(_n: int) -> void: seen.append(api.total_coins()))
		answers = [[200, {"ok": true, "state": "pending", "paid_coins": 10, "balance": 40}]]
		api.buy_state(OID_A, func(_ok: bool, _s: String, _e: String) -> void: pass)
		_check(api.total_coins() == before, "buy (%s): pending changes nothing" % way)
		var paid := {"ok": true, "state": "paid", "paid_coins": 110, "balance": 40} if way == "paid_coins" else {"ok": true, "state": "paid", "paid_coins": 10, "balance": 140}
		answers = [[200, paid], [200, {"ok": true, "coins": int(paid.balance), "paid_coins": int(paid.paid_coins), "ledger": []}]]
		api.buy_state(OID_A, func(_ok: bool, _s: String, _e: String) -> void: pass)
		_check(before == 50 and api.total_coins() == 150 and not seen.is_empty() and int(seen.back()) == 150,
			"buy (%s): paid raises the pill from 50 to 150 (%d)" % [way, api.total_coins()])
		api.free()


func _withdraw() -> void:
	var api := _api()
	api._set_coins(1010)
	_check(not api.has_method("test_coins"), "no TEAM CODE call left (/v1/testcoins is gone)")
	_check(ServerApi.clean_upi(" Name.1@okBank ") == "name.1@okbank" and ServerApi.clean_upi("name") == "" and ServerApi.clean_upi("a@b@c") == ""
		and ServerApi.clean_upi("x@bank") == "" and ServerApi.clean_upi("ab@b1") == "" and ServerApi.clean_upi("a b@bank") == "",
		"withdraw: a UPI ID like name@bank")
	answers = [[200, {"ok": true, "wid": "W1", "amount": 50, "state": "test", "note": "TEST", "coins": 960}]]
	var wd := []
	api.withdraw("name@bank", 50, func(ok: bool, data: Dictionary, err: String) -> void: wd.append([ok, data.get("wid", ""), err]))
	_check(String(sent.back().path).ends_with("/v1/withdraw") and JSON.parse_string(String(sent.back().body)) == {"upi": "name@bank", "amount": 50.0}
		and wd == [[true, "W1", ""]] and api.coins == 960, "withdraw: POST /v1/withdraw {upi, amount}, the coins follow")
	_check(ServerApi.withdraw_err("coins") == "NOT ENOUGH COINS" and ServerApi.withdraw_err("bad") == "CHECK UPI ID"
		and ServerApi.withdraw_err("slow") == "MAX 3 REQUESTS A DAY" and ServerApi.WITHDRAW_AMOUNTS == [50, 100], "withdraw: its error texts, 50 and 100 coins")
	api.free()


func _paid_list() -> void:
	var a := {"tid": "a", "size": 1, "paid": 2, "total": 2, "created": 30}
	var b := {"tid": "b", "size": 2, "paid": 1, "total": 4, "created": 10}
	var c := {"tid": "c", "size": 1, "paid": 1, "total": 2, "created": 20}
	_check(ServerApi.paid_rooms([a, b, c]).map(func(x: Dictionary) -> String: return String(x.tid)) == ["c", "b", "a"]
		and ServerApi.paid_rooms([a, b, c], 1).size() == 2, "paid custom: free places first, newest first; a team size's tab")
	_check(PrizeBanner.glinting(0, 3.5) and not PrizeBanner.glinting(2000, 3.5) and PrizeBanner.glinting(3600, 3.5), "paid custom: the glint's window")
	_check(ServerApi.clean_card({"tid": "t", "host": "h", "code": "1", "fee": 5, "size": 1, "created": 7}).created == 7, "paid custom: a card keeps its time")


func _paid_details() -> void:
	var made := 1_000_000
	var r := RoomRules.classic(1, "X")
	r.hp = 100
	var c := {"tid": "t", "code": "424242", "fee": 10, "size": 1, "created": made, "rules": RoomRules.text(r)}
	_check(ServerApi.time_left(c, made + 60_000) == ServerApi.OPEN_MAX_MS - 60_000 and ServerApi.time_left(c, made + ServerApi.OPEN_MAX_MS + 5) == 0
		and ServerApi.time_left({}, made) == -1, "paid card: the time left before it closes")
	_check(ServerApi.left_text(754_000) == "CLOSES IN 12:34" and ServerApi.left_text(-1) == "", "paid card: CLOSES IN m:ss")
	_check(int(ServerApi.card_rules(c).get("hp", 0)) == 100 and ServerApi.card_rules({"rules": "free text"}).is_empty(), "paid card: the rules decoded")
	_check(RoomList.rules_line(c).contains("HP 100") and RoomList.rules_line({"rules": "no grenades"}) == "NO GRENADES", "paid card: the rules in one line")
	var api := _api()
	api._set_coins(50)
	api.paid = {"tid": "T1", "started": true}
	answers = [[200, {"ok": true, "pot": 20, "coins": 40}], [402, {"ok": false, "err": "coins"}]]
	var got := []
	api.start_challenge(["a", "b"], func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(String(sent[0].path).ends_with("/v1/t/T1/start") and api.coins == 40, "paid start: the fee is taken at START, coins from the answer")
	api.start_challenge(["a", "b"], func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	_check(got == [[true, ""], [false, "coins"]] and api.coins == 40 and RoomPage.start_coins_text(10).begins_with("YOU NEED 10 COINS TO START THIS MATCH"),
		"paid start: 402 coins, the room stays")
	api.free()


func _server_full() -> void:
	var api := _api()
	var told := []
	api.full_changed.connect(func() -> void: told.append(1))
	answers = [[403, {"ok": false, "err": "server_full"}]]
	api.hello()
	_check(api.full and not api.hello_ok and told.size() == 1 and sent.size() == 1, "server full: the first hello refused (403 server_full)")
	var got := []
	api.request("GET", "/v1/me", null, func(ok: bool, _d: Dictionary, err: String) -> void: got.append([ok, err]))
	api.hello()
	_check(sent.size() == 1 and got == [[false, "server_full"]] and not api._hello_wait, "server full: nothing signed sent after it, no hello again")
	_check(ServerApi.err_text("server_full") == "SERVER IS FULL" and ServerApi.SERVER_FULL_TEXT.contains("100 PLAYERS MAX")
		and ServerApi.SERVER_FULL_TEXT.contains("ASK THE OWNER FOR A SPOT"), "server full: what it says")
	api.forget()
	_check(not api.full, "server full: a new key asks again")
	api.free()


func _chat_keep() -> void:
	NetChat.reset_for_test()
	_check(NetChat.CHAT_KEEP_HOURS == 24, "chat: messages kept 24 hours")
	var id := "f".repeat(32)
	var now := int(Time.get_unix_time_from_system())
	NetChat.add(id, now - 25 * 3600, false, "OLD")
	NetChat.add(id, now - 24 * 3600 - 5, true, "OLD MINE")
	NetChat.add(id, now - 3600, false, "NEW")
	_check(NetChat.unread(id) == 2, "chat: two unread")
	var msgs := NetChat.messages(id)
	_check(msgs.size() == 1 and String(msgs[0][2]) == "NEW" and NetChat.unread(id) == 1, "chat: older than 24 hours deleted, the unread count follows")
	_check(not NetChat.prune(now) and NetChat.kept(now - 60, now) and not NetChat.kept(now - 24 * 3600, now), "chat: nothing more to delete")
	NetChat.group_add("g1", now - 48 * 3600, false, "A", "HI", "x")
	_check(NetChat.group_messages("g1").size() == 1 and not NetChat._store.has("g1"), "chat: TEAM / ROOM chat in memory only, never in the saved store")
	NetChat.reset_for_test()


func _keyboard() -> void:
	_check(is_equal_approx(KeyboardLift.bar_top(300, 720.0, 720.0), 720.0 - 300.0 - KeyboardLift.BAR_H)
		and is_equal_approx(KeyboardLift.bar_top(1080, 720.0, 1440.0), 720.0 - 540.0 - KeyboardLift.BAR_H), "keyboard: the bar sits right on the keyboard")
	var le := LineEdit.new()
	le.name = "ChatField"
	_check(KeyboardLift.action_for(le) == "SEND" and KeyboardLift.types_text(le), "keyboard: a chat's bar says SEND")
	le.name = "RoomName"
	le.set_meta("kb_action", "DONE")
	_check(KeyboardLift.action_for(le) == "DONE", "keyboard: a field names its action")
	le.secret = true
	le.text = "1234"
	_check(KeyboardLift.shown_text(le) == "••••", "keyboard: a password shows dots")
	le.secret = false
	le.editable = false
	_check(not KeyboardLift.types_text(le), "keyboard: a field that cannot be typed in has no bar")
	le.editable = true
	var kb := t.get_node_or_null(^"/root/Keyboard") as KeyboardLift
	_check(kb != null, "keyboard: the autoload Keyboard")
	if kb == null:
		le.free()
		return
	var host := Control.new()
	host.size = Vector2(1280, 720)
	t.add_child(host)
	host.add_child(le)
	var subs := []
	le.text_submitted.connect(func(s: String) -> void: subs.append(s))
	le.grab_focus()
	kb._on_focus(le)
	KeyboardLift.fake_height = 0
	kb._process(0.0)
	_check(not kb.bar.visible, "keyboard: no keyboard, no bar")
	KeyboardLift.fake_height = 300
	kb._process(0.0)
	var vh := t.get_viewport().get_visible_rect().size.y
	_check(kb.bar.visible and is_equal_approx(kb.bar.position.y, roundf(vh - 300.0 - KeyboardLift.BAR_H)) and kb.ok.text == "DONE",
		"keyboard: a fake 300 px keyboard: the bar right on top of it (%.0f)" % kb.bar.position.y)
	le.text = "HELLO"
	kb.submit()
	_check(subs == ["HELLO"] and not le.has_focus() and not kb.bar.visible, "keyboard: OK is the field's ENTER, the typing ends")
	le.grab_focus()
	kb._on_focus(le)
	kb._process(0.0)
	KeyboardLift.fake_height = 0
	kb._process(0.0)
	_check(not le.has_focus() and not kb.bar.visible, "keyboard: the keyboard closed (the phone's back): the typing ends")
	KeyboardLift.fake_height = -1
	host.queue_free()
