extends RefCounted
## Unit tests of 1.13's COINS, TRANSACTIONS, PAID CUSTOM, chat and typing parts (run from
## tests/run_tests.gd; no network: a fake transport answers at once from `answers`):
## - TRANSACTIONS (GET /v1/tx): ledger rows and orders merged (an order with a ledger row once; a
##   pending / failed / expired one from `orders`; one made here the server did not list), newest
##   first, the filters ALL / ADDED / MATCHES / WITHDRAWALS (ADDED: never a welcome bonus taken
##   back), the status pills, IST times, rupees, reasons kept to one printable line; each row's
##   wallets (w: the diamonds' part) and a withdrawal's state (REQUESTED / PAID / REJECTED) and
##   note; 404 "route" says SERVER NOT REACHABLE;
## - the orders kept here: a list (ORDERS_MAX, a day at most), check_orders asks each one not
##   finished once, keeps the end, says coins_added for a paid one;
## - a buy that turns paid raises the pill's one balance by the pack's coins (the server adds them to
##   the coins; an older one's paid_coins are counted in too);
## - WITHDRAW (/v1/withdraw): its body, both wallets, error texts, UPI IDs, the amounts (100 only by
##   default; the server's otherwise); no team code call is left;
## - the two wallets on the pages (LobbyCoins): the top bar's COINS and DIAMONDS pills, WITHDRAW's
##   amount picked / NEED n MORE / YOU NEED 100 DIAMONDS TO WITHDRAW, the lobby's notice line (UPDATE
##   NEEDED first, then a maintenance, then the notice), what a closed part says, the online routes
##   UPDATE NEEDED stops (PRACTICE never), the top tabs moved clear of the wallets, the prize in
##   diamonds (the fee question, the banner, the results' line); the notice line's follow lets go of
##   Server with the line; RESTORE COINS greyed while this account is in a paid room, and why under it;
## - SERVER IS FULL (403 "server_full" on a first hello), with the server's own limit;
## - PAID CUSTOM's list (team size, free places first) and its CREATE fees; the glint's timing;
## - VIEW DETAILS (RoomDetails): the challenge page read (GET /v1/t/<tid>: who holds a place, the host
##   first; 404 "none" = gone), a room's state (open, full, started, closed, shut, mine; a free room's
##   playing and update), the time left, how the prize is shared, the places, the rules as text;
## - friends' chat: CHAT_KEEP_HOURS, old messages deleted (the unread count follows), the TEAM /
##   ROOM chat in memory only;
## - KeyboardLift: the bar on top of a fake keyboard, its caption, its mirror, OK = the field's ENTER;
## - the cutout updates (UI.keep_clear_of_cutout, pad_clear_of_cutout) of a page freed first.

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
	me._wallet_ui()
	me._notice_follow()
	me._restore_wait()
	me._paid_list()
	me._paid_details()
	me._view_details()
	me._server_full()
	me._chat_keep()
	me._keyboard()
	me._cutout_gone()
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
		{"at": now - 500, "kind": "prize", "d": 40, "pd": 0, "w": 40, "ref": "t1", "reason": "Prize won: Friday Brawl", "order": null, "withdrawal": null},
		{"at": now - 3000, "kind": "buy", "d": 0, "pd": 100, "ref": OID_A, "reason": "Coins bought (UPI ₹100.00)",
			"order": {"oid": OID_A, "inr": "100.00", "utr": "412345678901", "state": "paid", "pack": "p100"}},
		{"at": now - 200, "kind": "withdraw", "d": -100, "pd": 0, "w": -100, "ref": "w1", "reason": "Withdrawal to x@y (requested)", "order": null,
			"withdrawal": {"upi": "x@y", "state": "requested", "note": ""}},
		{"at": now - 100, "kind": "test", "d": 1000, "pd": 0, "ref": "", "reason": "Test coins (team code)", "order": null},
		{"kind": "fee"}, "junk"]
	var orders := [
		{"oid": OID_A, "inr": "100.00", "coins": 100, "state": "paid", "utr": "412345678901", "created": now - 3100},
		{"oid": OID_B, "inr": 500, "coins": 500, "state": "pending", "utr": "", "created": now - 50},
		{"oid": "WA0000000000000000000000EX", "inr": "10.00", "coins": 10, "state": "expired", "utr": "", "created": now - 9000}]
	var local := [{"oid": "WA00000000000000000000LOCL", "coins": 10, "inr": "10.00", "pack": "p10", "at": now - 8000, "state": "pending"},
		{"oid": OID_B, "coins": 500, "inr": "500.00", "pack": "p500", "at": now - 60, "state": "pending"}]
	var items := ServerApi.tx_items(rows, orders, local)
	_check(items.size() == 8, "tx: 5 ledger rows, 2 orders without one, 1 order made here (%d)" % items.size())
	var ats := items.map(func(e: Dictionary) -> int: return int(e.at))
	var sorted := ats.duplicate()
	sorted.sort()
	sorted.reverse()
	_check(ats == sorted, "tx: newest first")
	var buy: Dictionary = items.filter(func(e: Dictionary) -> bool: return String(e.ref) == OID_A)[0]
	_check(int(buy.d) == 100 and String(buy.state) == "paid" and String(buy.order.utr) == "412345678901" and String(buy.order.inr) == "₹100",
		"tx: a buy's row: +100 (its bought coins), PAID, its UTR and ₹100")
	var pend: Dictionary = items.filter(func(e: Dictionary) -> bool: return String(e.ref) == OID_B)[0]
	_check(ServerApi.tx_status(String(pend.state)) == "PENDING" and String(pend.order.inr) == "₹500", "tx: a pending order from `orders` (once)")
	_check(ServerApi.tx_status("expired") == "EXPIRED" and ServerApi.tx_status("failed") == "FAILED" and ServerApi.tx_status("paid") == "PAID",
		"tx: the status pills")
	_check(ServerApi.tx_filter(items, "added").size() == 5 and ServerApi.tx_filter(items, "matches").size() == 2
		and ServerApi.tx_filter(items, "withdrawals").size() == 1 and ServerApi.tx_filter(items, "all").size() == 8,
		"tx: ADDED (buys, team code), MATCHES (fee, prize), WITHDRAWALS")
	var wd: Dictionary = ServerApi.tx_filter(items, "withdrawals")[0]
	_check(int(wd.d) == -100 and int(wd.w) == -100 and ServerApi.tx_reason(wd) == "WITHDRAWAL TO X@Y" and (wd.order as Dictionary).is_empty()
		and String(wd.withdrawal.state) == "requested" and ServerApi.wd_state_text(String(wd.withdrawal.state)) == "REQUESTED",
		"tx: a withdrawal: 100 diamonds, its state on a chip (not in the words), no rupees")
	var prize: Dictionary = items.filter(func(e: Dictionary) -> bool: return String(e.kind) == "prize")[0]
	var fee: Dictionary = items.filter(func(e: Dictionary) -> bool: return String(e.kind) == "fee")[0]
	_check(ServerApi.tx_parts(prize) == [0, 40] and ServerApi.tx_parts(fee) == [-20, 0] and ServerApi.tx_parts(buy) == [100, 0]
		and (fee.withdrawal as Dictionary).is_empty(), "tx: which wallet moved: a prize's diamonds, a fee's coins (a row of before the wallets: coins)")
	_check(ServerApi.ist_text(1764800000000) == "04 DEC 2025  ·  03:43 IST", "tx: IST time (%s)" % ServerApi.ist_text(1764800000000))
	_check(ServerApi.clean_reason("Prize:\n<b>x</b>" + "y".repeat(100)).length() == ServerApi.TX_REASON_MAX
		and not ServerApi.clean_reason("a\nb").contains("\n"), "tx: a short server text (an ID, a UPI ID) kept to one line, TX_REASON_MAX long")
	_tx_words()
	_check(ServerApi.inr_text("10.00") == "₹10" and ServerApi.inr_text(10.5) == "₹10.50" and ServerApi.inr_text(null) == "", "tx: rupees")
	_check(ServerApi.tx_reason({"kind": "daily", "reason": ""}) == "DAILY COINS" and ServerApi.tx_reason({"kind": "bonus", "reason": ""}) == "WELCOME BONUS"
		and ServerApi.tx_reason({"kind": "withdraw_back", "reason": ""}) == "WITHDRAWAL RETURNED", "tx: no reason: the kind's words")
	_tx_withdrawals()
	_tx_added()


## A row's words: whole up to TX_WORDS_MAX (a withdrawal to a long UPI ID loses its "(state)" before
## anything is cut, never half of it), past it cut after a whole word with "…"; cut_words itself.
func _tx_words() -> void:
	_check(ServerApi.cut_words("abc def ghi", 8) == "abc def…" and ServerApi.cut_words("abc defghi", 8) == "abc…"
		and ServerApi.cut_words("abcdefghijk", 8) == "abcdefg…" and ServerApi.cut_words("abc def", 8) == "abc def"
		and ServerApi.cut_words("abc def ghi", 8).length() <= 8 and ServerApi.cut_words("abc de, fghij", 9) == "abc de…"
		and ServerApi.cut_words("abc de: fghij", 9) == "abc de…", "tx: cut_words: after a whole word, with … (no comma or colon before it); inside a word only when no word ends late")
	var upi := "wolf.player.with.a.long.name.for.payouts.2026@okbank"      # (53: WITHDRAW takes up to 60)
	var long_why := "Refund: " + "Friday night brawl ".repeat(12)
	var rows := [
		{"at": 3, "kind": "withdraw", "d": -100, "w": -100, "ref": "w9", "reason": "Withdrawal to %s (requested)" % upi,
			"withdrawal": {"upi": upi, "state": "requested", "note": ""}},
		{"at": 2, "kind": "withdraw", "d": -100, "w": -100, "ref": "w8", "reason": "Withdrawal to %s (PAID)" % upi,
			"withdrawal": {"upi": upi, "state": "paid", "note": ""}},
		{"at": 1, "kind": "refund", "d": 20, "w": 0, "ref": "t9", "reason": long_why, "order": null},
		{"at": 0, "kind": "refund", "d": 20, "w": 0, "ref": "t8", "reason": "Refund: Night Duel (paid)", "order": null}]
	var items := ServerApi.tx_items(rows, [], [])
	var w1 := ServerApi.tx_reason(items[0])
	var w2 := ServerApi.tx_reason(items[1])
	_check(w1 == "WITHDRAWAL TO " + upi.to_upper() and w2 == w1 and not w1.contains("(") and not w1.contains("…"),
		"tx: a withdrawal to a long UPI ID: the whole ID, no half of its state (%s)" % w1)
	var why := String(items[2].reason)
	var stem := why.trim_suffix("…")
	_check(why.length() <= ServerApi.TX_WORDS_MAX and why.ends_with("…") and long_why.begins_with(stem) and long_why[stem.length()] == " "
		and stem.length() > ServerApi.TX_WORDS_MAX - 20, "tx: a long reason: cut after a whole word, with … (%d)" % why.length())
	_check(ServerApi.tx_reason(items[3]) == "REFUND: NIGHT DUEL (PAID)", "tx: only a withdrawal's words lose a (state) at the end")


## The three states of a withdrawal (REQUESTED, PAID, REJECTED with its note, the diamonds back),
## the WITHDRAWALS chip, a broken withdrawal kept to what may show, a welcome bonus under ADDED.
func _tx_withdrawals() -> void:
	var rows := [
		{"at": 50, "kind": "withdraw", "d": -100, "w": -100, "ref": "w1", "reason": "Withdrawal to a@okbank (paid)",
			"withdrawal": {"upi": "a@okbank", "state": "paid", "note": "UTR 412345678901"}},
		{"at": 40, "kind": "withdraw_back", "d": 100, "w": 100, "ref": "w2", "reason": "Withdrawal rejected: Name does not match",
			"withdrawal": {"upi": "a@okbank", "state": "rejected", "note": "Name does not match"}},
		{"at": 30, "kind": "withdraw", "d": -100, "w": -100, "ref": "w2", "reason": "Withdrawal to a@okbank (rejected)",
			"withdrawal": {"upi": "a@okbank", "state": "REJECTED", "note": "Name does not match\nthe UPI ID" + "x".repeat(300)}},
		{"at": 20, "kind": "withdraw", "d": -100, "w": -100, "ref": "w3", "reason": "Withdrawal to a@okbank (requested)",
			"withdrawal": {"upi": "a@okbank", "state": "requested", "note": ""}},
		{"at": 15, "kind": "withdraw", "d": -100, "w": -500, "ref": "w4", "reason": "", "withdrawal": {"upi": 5, "state": "odd", "note": 7}},
		{"at": 10, "kind": "bonus", "d": 10, "w": 0, "ref": "", "reason": "Welcome bonus", "withdrawal": null, "order": null},
		{"at": 5, "kind": "fee", "d": -20, "w": -5, "ref": "t1", "reason": "Entry fee: X", "withdrawal": "junk"}]
	var items := ServerApi.tx_items(rows, [], [])
	var wds := ServerApi.tx_filter(items, "withdrawals")
	_check(wds.size() == 5 and ServerApi.tx_filter(items, "added").size() == 1 and String(ServerApi.tx_filter(items, "added")[0].kind) == "bonus"
		and ServerApi.tx_filter(items, "matches").size() == 1, "tx: WITHDRAWALS lists every row of a withdrawal (the diamonds back too); a welcome bonus is ADDED")
	var states := wds.map(func(e: Dictionary) -> String: return ServerApi.wd_state_text(String(e.withdrawal.state)))
	_check(states == ["PAID", "REJECTED", "REJECTED", "REQUESTED", "REQUESTED"], "tx: the chips: PAID, REJECTED, REQUESTED (an unknown state: REQUESTED) %s" % str(states))
	_check(String(wds[0].withdrawal.note) == "UTR 412345678901" and ServerApi.tx_reason(wds[0]) == "WITHDRAWAL TO A@OKBANK"
		and ServerApi.tx_reason(wds[1]) == "WITHDRAWAL REJECTED: NAME DOES NOT MATCH" and ServerApi.tx_parts(wds[1]) == [0, 100],
		"tx: a paid one's note; a rejected one gives the diamonds back with the reason")
	var long_note := String(wds[2].withdrawal.note)
	_check(long_note.length() == ServerApi.TX_NOTE_MAX and not long_note.contains("\n") and long_note.begins_with("Name does not match the UPI ID"),
		"tx: a note kept to one line, TX_NOTE_MAX long")
	_check(int(wds[4].w) == -100 and String(wds[4].withdrawal.upi) == "" and String(wds[4].withdrawal.note) == "" and ServerApi.tx_reason(wds[4]) == "WITHDRAWAL",
		"tx: a broken row: the diamonds' part never above the change, no UPI or note shown, the kind's words")
	var fee: Dictionary = items.filter(func(e: Dictionary) -> bool: return String(e.kind) == "fee")[0]
	_check((fee.withdrawal as Dictionary).is_empty() and ServerApi.tx_parts(fee) == [-15, -5], "tx: a fee paid partly with diamonds: both parts")


## ADDED lists what added coins: buys, test coins and the bonuses that added some (d > 0). A welcome
## bonus taken back (RESTORE COINS: one welcome bonus per player) is under ALL with the server's
## words, never under ADDED; nor is an admin's bonus that took coins.
func _tx_added() -> void:
	var old_id := "0".repeat(32)
	var rows := [
		{"at": 50, "kind": "bonus", "d": -10, "w": 0, "ref": old_id, "reason": "Welcome bonus taken back (one per player)", "withdrawal": null, "order": null},
		{"at": 40, "kind": "recover_in", "d": 10, "w": 0, "ref": old_id, "reason": "Coins moved from your old phone", "withdrawal": null, "order": null},
		{"at": 30, "kind": "admin_bonus", "d": -5, "w": 0, "ref": "", "reason": "Bonus: correction", "withdrawal": null, "order": null},
		{"at": 20, "kind": "admin_bonus", "d": 5, "w": 0, "ref": "", "reason": "Bonus: festival", "withdrawal": null, "order": null},
		{"at": 10, "kind": "bonus", "d": 10, "w": 0, "ref": "", "reason": "Welcome bonus", "withdrawal": null, "order": null},
		{"at": 5, "kind": "buy", "d": 100, "w": 0, "ref": OID_A, "reason": "Coins bought (UPI ₹100.00)",
			"order": {"oid": OID_A, "inr": "100.00", "utr": "412345678901", "state": "paid", "pack": "p100"}}]
	var items := ServerApi.tx_items(rows, [], [])
	var added := ServerApi.tx_filter(items, "added").map(func(e: Dictionary) -> Array: return [String(e.kind), int(e.d)])
	_check(added == [["admin_bonus", 5], ["bonus", 10], ["buy", 100]],
		"tx: ADDED lists the bonuses that added coins and the buy, never a bonus taken back (%s)" % str(added))
	var all := ServerApi.tx_filter(items, "all")
	var first: Dictionary = all[0] if not all.is_empty() else {}
	_check(all.size() == 6 and String(first.get("kind", "")) == "bonus" and ServerApi.tx_parts(first) == [-10, 0]
		and ServerApi.tx_reason(first) == "WELCOME BONUS TAKEN BACK (ONE PER PLAYER)",
		"tx: ALL lists the take-back first: -10 coins, in the server's words")
	_check(ServerApi.tx_filter(items, "matches").is_empty() and ServerApi.tx_filter(items, "withdrawals").is_empty(),
		"tx: a take-back is no match and no withdrawal")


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
		api.keep_order({"oid": "WA%024d" % i, "coins": 10, "inr": "10.00", "pack": "p10"})
	_check(api.kept_orders().size() == ServerApi.ORDERS_MAX and String(api.last_order().oid) == "WA%024d" % 11, "orders: the newest 10 kept")
	_check(ServerApi.clean_orders([{"oid": "WA1", "at": now - ServerApi.ORDERS_AGE_MS - 1}, {"oid": "WA2", "at": now}], now).size() == 1,
		"orders: none older than a day")
	api.drop_order()
	api.keep_order({"oid": OID_A, "coins": 100, "inr": "100.00", "pack": "p100"})
	api.keep_order({"oid": OID_B, "coins": 500, "inr": "500.00", "pack": "p500"})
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
	api._set_coins(1010, 200)
	_check(not api.has_method("test_coins"), "no TEAM CODE call left (/v1/testcoins is gone)")
	_check(ServerApi.clean_upi(" Name.1@okBank ") == "name.1@okbank" and ServerApi.clean_upi("name") == "" and ServerApi.clean_upi("a@b@c") == ""
		and ServerApi.clean_upi("x@bank") == "" and ServerApi.clean_upi("ab@b1") == "" and ServerApi.clean_upi("a b@bank") == "",
		"withdraw: a UPI ID like name@bank")
	answers = [[200, {"ok": true, "wid": "W1", "amount": 100, "state": "requested", "note": "", "coins": 910, "win_coins": 100}]]
	var wd := []
	api.withdraw("name@bank", 100, func(ok: bool, data: Dictionary, err: String) -> void: wd.append([ok, data.get("wid", ""), err]))
	_check(String(sent.back().path).ends_with("/v1/withdraw") and JSON.parse_string(String(sent.back().body)) == {"upi": "name@bank", "amount": 100.0}
		and wd == [[true, "W1", ""]] and api.coins == 910 and api.win_coins == 100 and api.deposit_coins == 810,
		"withdraw: POST /v1/withdraw {upi, amount}; both wallets follow (100 diamonds out)")
	_check(ServerApi.withdraw_err("win") == "NOT ENOUGH DIAMONDS: ONLY DIAMONDS CAN BE WITHDRAWN, NOT COINS"
		and ServerApi.withdraw_err("coins") == "NOT ENOUGH DIAMONDS FOR THIS AMOUNT" and ServerApi.withdraw_err("bad").contains("CHECK THE UPI ID")
		and ServerApi.withdraw_err("slow").begins_with("MAX 3 REQUESTS A DAY") and ServerApi.withdraw_err("amount").contains("PICK ONE SHOWN HERE")
		and ServerApi.withdraw_err("net") == ServerApi.NO_ANSWER and ServerApi.UPI_ERR_TEXT == "CHECK UPI ID", "withdraw: its error texts, in plain words")
	_check(ServerApi.withdraw_err("buy", {"ok": false, "err": "buy", "need": 10.0, "bought": 0.0}) == "BUY COINS FOR AT LEAST ₹10 FIRST, THEN WITHDRAW"
		and ServerApi.withdraw_err("buy", {"need": 50.0, "bought": 10.0}) == "BUY COINS FOR ₹40 MORE FIRST, THEN WITHDRAW"
		and ServerApi.withdraw_err("buy", {"need": 50.0, "bought": 49.0}) == "BUY COINS FOR ₹1 MORE FIRST, THEN WITHDRAW"
		and ServerApi.withdraw_err("buy") == "BUY COINS FIRST, THEN WITHDRAW"
		and ServerApi.withdraw_err("buy", {"need": "10", "bought": null}) == "BUY COINS FIRST, THEN WITHDRAW"
		and ServerApi.withdraw_err("win", {"need": 10.0, "bought": 0.0}) == ServerApi.withdraw_err("win"),
		"withdraw: 402 buy {need, bought} (the server's rule): how many rupees of coins to buy first, never SERVER NOT REACHABLE")
	_check(ServerApi.WITHDRAW_AMOUNTS == [100] and api.withdraw_amounts() == [100], "withdraw: 100 diamonds only (the default: minimum and maximum 100)")
	api.set_cfg(ServerApi.clean_cfg({"withdraw_amounts": [500, 100, 200]}))
	_check(api.withdraw_amounts() == [100, 200, 500], "withdraw: the server's amounts (cfg.withdraw_amounts)")
	api.free()


## The wallets as the pages show them (LobbyCoins, with the game's Server autoload: its settings
## swapped for a moment and put back).
func _wallet_ui() -> void:
	# WITHDRAW's amounts
	_check(LobbyCoins.pick_amount([100], 0, 250) == 100 and LobbyCoins.pick_amount([100, 200, 500], 200, 250) == 200
		and LobbyCoins.pick_amount([100, 200, 500], 500, 250) == 100 and LobbyCoins.pick_amount([100, 200], 300, -1) == 100
		and LobbyCoins.pick_amount([100, 200], 0, 40) == 100 and LobbyCoins.pick_amount([], 100, 500) == 0,
		"withdraw: the amount picked kept when covered, else the first one covered, else the smallest")
	_check(LobbyCoins.amount_line(100, 250) == "= ₹100" and LobbyCoins.amount_line(100, 60) == "NEED 40 MORE" and LobbyCoins.amount_line(100, -1) == "= ₹100",
		"withdraw: an amount's line: its rupees (1 diamond = ₹1), or how many diamonds it still needs")
	_check(LobbyCoins.amount_line(100, 250, false) == "" and LobbyCoins.amount_line(100, 60, false) == "NEED 40 MORE",
		"withdraw: no rupees on an amount while a coin sells for less than a diamond pays out")
	# VIEW DETAILS' rules (RoomRules.table): WALLS AND FRAGS off says NONE on WALLS and FRAGS too
	# (never UNLIMITED under NONE), yellow as off CLASSIC; on, their own switches as before
	var rows_of := func(r: Dictionary) -> Dictionary:
		var out := {}
		for row: Array in RoomRules.table(r):
			out[String(row[0])] = row
		return out
	var no_throw := RoomRules.classic(1)
	no_throw.throw = false
	no_throw.walls = true
	no_throw.frags = true
	var none_rows: Dictionary = rows_of.call(no_throw)
	var unl := RoomRules.classic(1)
	unl.walls = true
	var unl_rows: Dictionary = rows_of.call(unl)
	_check(none_rows.throw[2] == "NONE" and none_rows.walls[2] == "NONE" and none_rows.frags[2] == "NONE" and none_rows.walls[3] and none_rows.frags[3]
		and none_rows.size() == RoomRules.table({}).size() and unl_rows.walls[2] == "UNLIMITED" and unl_rows.walls[3] and unl_rows.frags[2] == "NORMAL" and not unl_rows.frags[3]
		and not (rows_of.call(RoomRules.classic(1)) as Dictionary).walls[3],
		"rules: no walls and frags: WALLS and FRAGS say NONE too (%s, %s); with them, their own values" % [none_rows.walls[2], none_rows.frags[2]])
	# the amounts' rows: up to 3 chips of 200 px, more in rows of 4 sharing the form's width (the 8 the
	# settings may hold in two rows); the biggest amount and its NEED n MORE still fit such a chip
	_check(LobbyCoins.amount_cols(1) == 1 and LobbyCoins.amount_cols(3) == 3 and LobbyCoins.amount_cols(4) == 4
		and LobbyCoins.amount_cols(ServerApi.AMOUNTS_MAX) == 4 and ceili(ServerApi.AMOUNTS_MAX / 4.0) == 2
		and 3 * 200.0 + 2 * 12.0 <= LobbyCoins.WITHDRAW_FORM_W, "withdraw: 3 amounts in a row, more in rows of 4 (8 in two rows)")
	var chip_w := (LobbyCoins.WITHDRAW_FORM_W - 12.0 * (LobbyCoins.AMOUNT_COLS - 1)) / LobbyCoins.AMOUNT_COLS
	var big := str(ServerApi.AMOUNT_MAX)
	var need_big := LobbyCoins.amount_line(ServerApi.AMOUNT_MAX, 1)
	_check(HudDraw.text_width(big, LobbyCoins.fit_px(big, 30, 18, chip_w - 50.0, "number"), "number") <= chip_w - 50.0
		and HudDraw.text_width(need_big, LobbyCoins.fit_px(need_big, 16, 11, chip_w - 14.0, "heavy"), "heavy") <= chip_w - 14.0
		and LobbyCoins.fit_px("100", 30, 18, chip_w - 50.0, "number") == 30,
		"withdraw: %d and %s fit a chip of a row of 4 (%.0f px); a short amount keeps its size" % [ServerApi.AMOUNT_MAX, need_big, chip_w])
	_check(LobbyCoins.need_line([100], 60) == "YOU NEED 100 DIAMONDS TO WITHDRAW" and LobbyCoins.need_line([100], 100) == ""
		and LobbyCoins.need_line([100], -1) == "" and LobbyCoins.need_line([200, 500], 150) == "YOU NEED 200 DIAMONDS TO WITHDRAW"
		and LobbyCoins.need_line([], 0) == "", "withdraw: YOU NEED 100 DIAMONDS TO WITHDRAW when none is covered")
	# the top bar: COINS and DIAMONDS side by side, each a 56 px button with its "+"
	var bar := LobbyCoins.pill(null)
	var coin := bar.get_node_or_null(^"CoinPill") as Button
	var gem := bar.get_node_or_null(^"GemPill") as Button
	_check(coin != null and gem != null and coin.size.y >= UI.TOUCH_MIN and gem.size.y >= UI.TOUCH_MIN
		and gem.position.x >= coin.position.x + coin.size.x and gem.position.x + gem.size.x <= LobbyCoins.BAR_W + 0.5
		and coin.get_node_or_null(^"CoinPillFx") != null and gem.get_node_or_null(^"GemPillFx") != null,
		"top bar: COINS then DIAMONDS side by side, 56 px high, inside the bar's width")
	bar.free()
	# a burst's "+N": right under its pill, or under the notice strip while the notice line shows
	var top := Control.new()
	top.size = Vector2(1280, 720)
	t.add_child(top)
	var bar2 := LobbyCoins.pill(null)
	bar2.position = Vector2(LobbyCoins.BAR_X, 3)
	top.add_child(bar2)
	var line := Control.new()
	line.name = "LobbyNotice"
	line.position = Vector2(LobbyCoins.BAR_X, 60)
	line.size = Vector2(LobbyCoins.NOTICE_W, UI.TOUCH_MIN)
	top.add_child(line)
	var fx := bar2.get_node(^"CoinPill/CoinPillFx") as LobbyCoins.PillFx
	var strip_end := line.global_position.y + LobbyCoins.NOTICE_STRIP_Y + LobbyCoins.NOTICE_STRIP_H
	fx.burst(100)
	var under_strip := fx.global_position.y + fx.plus_y(0.0) - LobbyCoins.PLUS_HALF
	var low := fx.plus_bottom()
	line.visible = false
	fx.burst(100)
	var under_pill := fx.global_position.y + fx.plus_y(0.0) - LobbyCoins.PLUS_HALF
	var pill_end := (bar2.get_node(^"CoinPill") as Control).get_global_rect().end.y
	_check(under_strip >= strip_end and under_strip - strip_end <= 8.0 and low >= under_strip + 2.0 * LobbyCoins.PLUS_HALF
		and under_pill >= pill_end - 2.0 and under_pill < strip_end and fx.plus_drop == 0.0,
		"top bar: a burst's +N under the notice strip while the line shows (%.0f >= %.0f), right under the pill without it" % [under_strip, strip_end])
	top.free()
	_check(LobbyCoins.BAR_X + LobbyCoins.BAR_W <= 1280.0 * 0.5 + 20.0, "top bar: the wallets stay in the left half")
	# the top tabs move right only when the screen is too narrow for them to clear the wallets
	var clear := LobbyCoins.BAR_X + LobbyCoins.BAR_W + 8.0
	for w: float in [340.0, 260.0]:
		for sw: float in [1280.0, 1440.0, 1560.0]:
			var x0 := (sw - w) * 0.5 + LobbyCoins.tab_shift(sw, w)
			_check(x0 >= clear - 0.01 and (LobbyCoins.tab_shift(sw, w) == 0.0 or absf(x0 - clear) < 0.01) and x0 + w <= sw,
				"top tabs: %d wide on a %d px screen start at %.0f, clear of the wallets (%.0f)" % [w, sw, x0, clear])
	_check(LobbyCoins.tab_shift(1560.0, 340.0) == 0.0 and LobbyCoins.tab_shift(1280.0, 340.0) > 0.0, "top tabs: centred at 19.5:9, moved at 16:9")
	_check(LobbyCoins.notice_w([]) == LobbyCoins.NOTICE_W and LobbyCoins.notice_w([700.0]) == 700.0 - 8.0 - LobbyCoins.BAR_X
		and LobbyCoins.notice_w([clear]) == LobbyCoins.BAR_W and LobbyCoins.notice_w([200.0, 900.0]) == LobbyCoins.BAR_W,
		"notice line: NOTICE_W wide, up to a top tab shown, never narrower than the wallets")
	_check(LobbyCoins.pile_of(0, 4) == 0 and LobbyCoins.pile_of(3, 4) == 3 and LobbyCoins.pile_of(0, 1) == 1 and LobbyCoins.pile_of(5, 6) == 3
		and LobbyCoins.pile_of(0, 8) == 0 and LobbyCoins.pile_of(7, 8) == 3, "add coins: piles grow with the pack, whatever their number")
	# the lobby's notice line, what a closed part says, UPDATE NEEDED
	var keep: Dictionary = Server.cfg
	Server.cfg = ServerApi.clean_cfg({})
	_check(LobbyCoins.notice_now() == ["", ""] and LobbyCoins.closed_words(["buy", "withdraw"]) == "" and not Server.update_needed(),
		"settings: by default no notice line, nothing closed, no update needed")
	Server.cfg = ServerApi.clean_cfg({"notice": "  New season\nstarts friday  "})
	_check(LobbyCoins.notice_now() == ["notice", "New season starts friday"], "notice: the owner's line, one line, trimmed (%s)" % str(LobbyCoins.notice_now()))
	Server.cfg = ServerApi.clean_cfg({"notice": "x", "features": {"withdraw": false, "buy": false, "paid": true}})
	var off := LobbyCoins.closed_words(["buy", "withdraw"])
	_check(off == LobbyCoins.OFF_BOTH and Server.closed_why("paid") == "" and LobbyCoins.closed_words(["withdraw", "withdraw"]) == String(ServerApi.OFF_TEXT.withdraw)
		and LobbyCoins.closed_words(["buy"]) == String(ServerApi.OFF_TEXT.buy) and LobbyCoins.closed_words(["paid", "withdraw"]) == String(ServerApi.OFF_TEXT.withdraw),
		"switched off: each part's own words, once; adding coins and withdrawals both off in one sentence (%s)" % off)
	Server.cfg = ServerApi.clean_cfg({"notice": "x", "maintenance": "Back at 6 PM", "features": {"withdraw": false}})
	_check(LobbyCoins.notice_now() == ["maintenance", "Back at 6 PM"] and LobbyCoins.closed_words(["buy", "withdraw"]) == "Back at 6 PM"
		and Server.closed_why("paid") == "Back at 6 PM", "maintenance: before the notice; every part says the server's text")
	Server.cfg = ServerApi.clean_cfg({"packs": [{"id": "p10", "coins": 10, "inr": 1}, {"id": "p100", "coins": 100, "inr": 100}]})
	_check(LobbyCoins.closed_words(["buy", "withdraw"]) == String(ServerApi.OFF_TEXT.withdraw) and Server.closed_why("buy") == "",
		"mispriced packs (10 coins for ₹1): withdrawals say switched off, adding coins stays open")
	Server.cfg = ServerApi.clean_cfg({"maintenance": "Back at 6 PM", "min_version_code": ServerApi.VERSION_CODE + 1,
		"update_url": "https://wa-dl.wolfarena.workers.dev/wolf.apk"})
	_check(Server.update_needed() and String(LobbyCoins.notice_now()[0]) == "update" and String(LobbyCoins.notice_now()[1]).begins_with(ServerApi.UPDATE_TITLE)
		and Server.update_url() == "https://wa-dl.wolfarena.workers.dev/wolf.apk", "update needed: said first in the lobby's line, with the link")
	Server.cfg = ServerApi.clean_cfg({"min_version_code": ServerApi.VERSION_CODE})
	_check(not Server.update_needed(), "update needed: not for this very version")
	Server.cfg = keep
	for route in ["quick", "duel", "duel_invite", "team_search"]:
		_check(route in LobbyCoins.ONLINE_ROUTES, "update needed: %s (online play) waits for the update" % route)
	_check(Lobby.start_route("lonewolf", 1) in LobbyCoins.ONLINE_ROUTES and not Lobby.start_route("training", 1) in LobbyCoins.ONLINE_ROUTES
		and not Lobby.start_route("training", 2) in LobbyCoins.ONLINE_ROUTES, "update needed: PRACTICE (training) keeps working")
	# the prize in diamonds, the fee in coins
	_check(LobbyCoins.fee_text(10).begins_with("ENTRY FEE 10 COINS") and LobbyCoins.fee_text(10).contains("diamonds"),
		"fee question: the fee in coins, the prize in diamonds")
	var keep_c := Server.coins           # (set straight: no signal, the wallets' known state kept)
	var keep_w := Server.win_coins
	var splits: Array = []
	for cw: Array in [[30, 25], [40, 40], [300, 25], [20, 0], [-1, 0]]:
		Server.coins = int(cw[0])
		Server.win_coins = int(cw[1])
		splits.append(LobbyCoins.fee_split_text(20))
	Server.coins = keep_c
	Server.win_coins = keep_w
	_check(splits == ["The fee takes your 5 coins and 15 diamonds.", "You have no coins: the fee comes from your diamonds.", "", "", ""],
		"fee question: what the diamonds pay of a fee the coins do not cover; nothing when the coins cover it or are not known (%s)" % str(splits))
	_check(PrizeBanner.prize_amount({"team": true}, 40) == "40 EACH" and PrizeBanner.prize_amount({}, 80) == "80"
		and PrizeBanner.prize_text({}, 80) == "PRIZE 80", "prize banner: PRIZE, our gem, then the diamonds")
	_check(ResultsScreen.won_line(ServerApi.WON_FMT % 40) and not ResultsScreen.won_line("ENTRY LOST") and not ResultsScreen.won_line(ServerApi.REFUND_FMT % 20)
		and not ResultsScreen.won_line(ServerApi.WAITING_LINE), "results: a prize line (+40 DIAMONDS WON) shows our gem")


## The lobby's notice line follows the settings (shown with something to say, hidden else) through a
## node of its own: freed with the line, nothing is left connected to the autoload Server (a lobby
## is built again after every match).
func _notice_follow() -> void:
	var keep: Dictionary = Server.cfg
	Server.set_cfg(ServerApi.clean_cfg({}))
	var n0 := Server.config_changed.get_connections().size()
	var lines: Array = []
	for i in 3:
		lines.append(LobbyCoins.notice_line(null))
	var hidden := lines.all(func(l: Button) -> bool: return not l.visible)
	Server.set_cfg(ServerApi.clean_cfg({"notice": "Cup final tonight"}))
	var shown := lines.all(func(l: Button) -> bool: return l.visible)
	var n1 := Server.config_changed.get_connections().size()
	for l: Button in lines:
		l.free()
	var n2 := Server.config_changed.get_connections().size()
	Server.set_cfg(ServerApi.clean_cfg({}))          # (after the lines went: nothing of theirs is called)
	Server.set_cfg(keep)
	_check(hidden and shown, "notice line: hidden with nothing to say, shown when the settings bring a notice")
	_check(n1 == n0 + 3 and n2 == n0, "notice line: one follow per line, gone with it (%d, %d, %d connections)" % [n0, n1, n2])


## The COINS page's ACCOUNT: RESTORE COINS greyed while this account is in a paid room (the server's
## active one, or one made or joined here: the server would refuse it), why under it; usable (and
## nothing under it) otherwise. A room this phone shows can be left (RESTORE_MINE); one only the
## server knows of (the app started again since, or its /leave got no answer) cannot: the server
## lets the fee go when it ends (RESTORE_HELD_FMT, 30 minutes at most), never LEAVE IT.
func _restore_wait() -> void:
	var keep_active := Server.active_tid
	var keep_paid: Dictionary = Server.paid
	var joined := {"tid": "t6", "role": "player", "code": "777777", "fee": 20, "size": 1, "started": false}
	var seen: Array = []
	for room: Array in [["", {}], ["t5", {}], ["", joined], ["t6", joined]]:
		Server.active_tid = String(room[0])
		Server.paid = room[1]
		var col := VBoxContainer.new()
		LobbyCoins._account(null, col)
		var b := col.find_child("CoinsRestore", true, false) as Button
		var w := col.find_child("CoinsRestoreWait", true, false) as Label
		seen.append([b != null and b.disabled, w.text if w else "", w != null and w.autowrap_mode != TextServer.AUTOWRAP_OFF])
		col.free()
	Server.active_tid = keep_active
	Server.paid = keep_paid
	var held := [true, "A PAID ROOM STILL HOLDS YOUR ENTRY FEE: WAIT UNTIL THE SERVER CLOSES IT (30 MINUTES AT MOST), THEN RESTORE", true]
	var mine := [true, LobbyCoins.RESTORE_MINE, true]
	_check(seen == [[false, "", false], held, mine, mine],
		"account: RESTORE COINS greyed while in a paid room: LEAVE IT ... for one this phone shows, the server's own (nothing to leave here): it holds the fee until it closes it (%s)" % str(seen))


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
	var typed := "no grenades, pistols only, no camping in the cargo bay, first to five, be fair and have fun ".repeat(3)
	var line := RoomList.rules_line({"rules": typed})
	var stem := line.trim_suffix("…")
	_check(line.length() <= RoomList.RULES_LINE_MAX and line.ends_with("…") and typed.to_upper().begins_with(stem) and typed[stem.length()] in [" ", ","]
		and not stem.ends_with(",") and not stem.ends_with(" "), "paid card: typed rules past RULES_LINE_MAX cut after a whole word, with … (%s)" % line)
	var words := "RULES: HP 100  ·  FIRST TO 5  ·  PISTOLS ONLY"
	var room := HudDraw.text_width("RULES: HP 100  ·  FIRST TO 5…", 15, "bold") + 1.0
	_check(RoomList.fit_words(words, room, 15, "bold") == "RULES: HP 100  ·  FIRST TO 5…"
		and RoomList.fit_words(words, HudDraw.text_width("RULES: HP 100  ·  FI…", 15, "bold") + 1.0, 15, "bold") == "RULES: HP 100…"
		and RoomList.fit_words(words, 9999.0, 15, "bold") == words
		and RoomList.fit_words("RULES: NO CAMPING, ONE GUN", HudDraw.text_width("RULES: NO CAMPING, ON…", 15, "bold"), 15, "bold") == "RULES: NO CAMPING…",
		"paid card: the RULES line cut to its room after a whole rule or word, with …, no · or comma left")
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


func _view_details() -> void:
	# the challenge page as VIEW DETAILS reads it
	var page := ServerApi.details_page({"t": {"state": "open", "deadline": 5000, "host": "H"}, "players": [
		{"id": "A", "name": "alpha", "st": "paid"}, {"id": "H", "name": "Host One", "st": "paid"}, {"id": "B", "name": "", "st": "paid"},
		{"id": "C", "name": "GONE", "st": "refunded"}, {"id": "D", "name": "LEFTY", "st": "left"}, "junk", {"id": "E", "name": "X", "st": 5},
		{"id": "F", "name": "WINNER", "st": "won"}]})
	_check(String(page.state) == "open" and int(page.deadline) == 5000 and int(page.paid) == 4 and bool(page.host_in)
		and page.names == ["HOST ONE", "ALPHA", "PLAYER", "WINNER"], "details page: the players holding a place, the host first, names cleaned")
	page = ServerApi.details_page({"t": {"state": "weird", "deadline": -5, "host": "H"}})
	_check(String(page.state) == "" and int(page.deadline) == 0 and int(page.paid) == -1 and (page.names as Array).is_empty() and not bool(page.host_in),
		"details page: an unknown state, a bad deadline, no players listed")
	page = ServerApi.details_page({"t": "x", "players": "y"})
	_check(String(page.state) == "" and int(page.paid) == -1, "details page: a broken answer reads as nothing known")
	var many: Array = []
	for i in 10:
		many.append({"id": str(i), "name": "P%d" % i, "st": "in"})
	page = ServerApi.details_page({"t": {"state": "started", "deadline": 9}, "players": many})
	_check(int(page.paid) == 10 and (page.names as Array).size() == ServerApi.MAX_PLACES and not bool(page.host_in), "details page: at most a SQUAD room's names")
	# the prize pool the server fixed at START (fee x the players who started; 0 before it), -1 not said
	_check(int(ServerApi.details_page({"t": {"state": "started", "pot": 60}}).pot) == 60 and int(ServerApi.details_page({"t": {"state": "open", "pot": 0}}).pot) == 0
		and int(ServerApi.details_page({"t": {"state": "open"}}).pot) == -1 and int(ServerApi.details_page({"t": {"pot": "9"}}).pot) == -1
		and int(ServerApi.details_page({"t": {"pot": -4}}).pot) == 0 and int(ServerApi.details_page({"t": {"pot": 1.0e15}}).pot) == ServerApi.POT_MAX,
		"details page: the pot the server fixed at START (an older server's page: -1)")
	_check(String(ServerApi.card_by_tid([{"tid": "a"}, "junk", {"tid": "b", "code": "2"}], "b").get("code", "")) == "2"
		and ServerApi.card_by_tid([{"tid": ""}], "").is_empty() and ServerApi.card_by_tid([], "a").is_empty(), "card_by_tid: the card of a challenge in the list")
	var api := _api()
	answers = [[200, {"ok": true, "t": {"tid": "0123456789abcdef", "state": "open", "deadline": 99, "host": "H"}, "players": [{"id": "H", "name": "hosty", "st": "paid"}], "me": null}],
		[404, {"ok": false, "err": "none"}]]
	var got := []
	var keep := func(ok: bool, d: Dictionary) -> void: got.append([ok, d])
	api.fetch_challenge("0123456789abcdef", keep)
	_check(sent.size() == 1 and String(sent[0].method) == "GET" and String(sent[0].path).ends_with("/v1/t/0123456789abcdef")
		and (sent[0].headers as PackedStringArray).size() >= 3 and got.size() == 1 and bool(got[0][0]) and String(got[0][1].state) == "open"
		and got[0][1].names == ["HOSTY"] and bool(got[0][1].host_in), "fetch_challenge: GET /v1/t/<tid>, signed, its page read")
	api.fetch_challenge("0123456789abcdef", keep)
	_check(got.size() == 2 and bool(got[1][0]) and String(got[1][1].state) == "gone", "fetch_challenge: 404 none is a room gone")
	api.fetch_challenge("0123456789abcdef", keep)
	_check(got.size() == 3 and not bool(got[2][0]) and (got[2][1] as Dictionary).is_empty(), "fetch_challenge: no answer is nothing known")
	api.free()
	# a paid room's state
	var made := 1_000_000
	var now := made + 60_000
	var c := {"host": "H", "paid": 2, "total": 4, "created": made}
	var open := {"state": "open"}
	_check(RoomDetails.paid_state(c, open, true, now, "", "ME") == "open" and RoomDetails.paid_state(c, {}, true, now, "", "") == "open",
		"details: a room with a free place is open (its page read or not)")
	_check(RoomDetails.paid_state(c, open, true, now, "PAID ROOMS ARE CLOSED", "ME") == "shut" and RoomDetails.paid_state(c, open, true, now, "", "H") == "mine",
		"details: paid rooms closed by the server; this phone's own room")
	_check(RoomDetails.paid_state(c, {"state": "started"}, true, now, "", "") == "started" and RoomDetails.paid_state(c, {"state": "started"}, false, now, "", "") == "started",
		"details: its match started (out of the list then)")
	for st in ["done", "refunded", "gone"]:
		_check(RoomDetails.paid_state(c, {"state": st}, true, now, "", "") == "closed", "details: a room %s is closed" % st)
	_check(RoomDetails.paid_state(c, {}, false, now, "", "") == "closed" and RoomDetails.paid_state(c, open, false, now, "", "") == "open",
		"details: gone from the list is closed, unless its page says it is open")
	_check(RoomDetails.paid_state(c, {}, true, made + ServerApi.OPEN_MAX_MS + 1, "", "") == "closed"
		and RoomDetails.paid_state(c, {"state": "open", "deadline": made + ServerApi.OPEN_MAX_MS + 60_000}, true, made + ServerApi.OPEN_MAX_MS + 1, "", "") == "open",
		"details: its time ran out (the server's deadline first when its page said one)")
	var full := c.duplicate()
	full.paid = 4
	_check(RoomDetails.paid_state(full, open, true, now, "", "") == "full" and RoomDetails.paid_state(full, {"state": "refunded"}, true, now, "", "") == "closed",
		"details: every place taken is full")
	# a free room's state
	var e := {"filled": 1, "total": 2, "sv": NetRooms.SIGNS}
	var e_full := e.duplicate()
	e_full.filled = 2
	var e_old := e.duplicate()
	e_old.sv = 1
	var e_play := e.duplicate()
	e_play.playing = true
	_check(RoomDetails.free_state(e) == "open" and RoomDetails.free_state({}) == "closed" and RoomDetails.free_state(e_full) == "full"
		and RoomDetails.free_state(e_old) == "update" and RoomDetails.free_state(e_play) == "playing", "details: a free room's open, closed, full, update, playing")
	# the time left, the share, the places, the names, the rules
	_check(RoomDetails.left_ms(c, {"deadline": made + 90_000}, made + 30_000) == 60_000 and RoomDetails.left_ms(c, {}, now) == ServerApi.OPEN_MAX_MS - 60_000
		and RoomDetails.left_ms(c, {"deadline": made}, made + 1) == 0 and RoomDetails.left_ms({}, {}, now) == -1, "details: the time left (the page's deadline first)")
	_check(RoomDetails.share_text(25, 1) == "The winner gets all 50 diamonds."
		and RoomDetails.share_text(20, 2) == "The winning team shares it: 40 diamonds each when every place is taken."
		and RoomDetails.share_text(10, 4) == "The winning team shares it: 20 diamonds each when every place is taken.", "details: how the prize pool is shared")
	# the prize pool's words: UP TO the fees of every place before START (players who leave take theirs
	# back), the server's pot once it started with fewer players
	_check(RoomDetails.pool_words(20, 2, -1) == ["PRIZE POOL UP TO", "80 DIAMONDS", RoomDetails.share_text(20, 2)]
		and RoomDetails.pool_words(20, 2, 0) == RoomDetails.pool_words(20, 2, -1)
		and RoomDetails.pool_words(20, 2, 60) == ["PRIZE POOL", "60 DIAMONDS", "The winning team shares all 60 diamonds."]
		and RoomDetails.pool_words(25, 1, 50) == ["PRIZE POOL", "50 DIAMONDS", "The winner gets all 50 diamonds."],
		"details: PRIZE POOL UP TO before START, the pot the server fixed after it")
	_check(RoomDetails.places(4, 2, "HOSTY", ["HOSTY", "ALPHA"], true) == [["HOSTY", true], ["ALPHA", false], ["", false], ["", false]]
		and RoomDetails.places(4, 3, "HOSTY", ["HOSTY", "ALPHA"], true)[2] == ["PLAYER", false]
		and RoomDetails.places(2, 1, "KESTREL", [], false) == [["KESTREL", true], ["", false]]
		and RoomDetails.places(4, 1, "X", ["ALPHA", "BETA"], false) == [["ALPHA", false], ["", false], ["", false], ["", false]]
		and RoomDetails.places(2, 5, "X", [], false).size() == 2 and RoomDetails.places(2, -1, "X", [], false) == [["", false], ["", false]],
		"details: the places (the page's names first, PLAYER for one taken since, the host first without names, OPEN)")
	_check(RoomDetails.room_title({"name": " friday brawl "}, true) == "FRIDAY BRAWL" and RoomDetails.room_title({}, true) == "PAID ROOM"
		and RoomDetails.room_title({}, false) == "CUSTOM ROOM" and RoomDetails.host_of({"host_name": "NIGHTFOX"}, true) == "NIGHTFOX"
		and RoomDetails.host_of({"host": "KESTREL"}, false) == "KESTREL" and RoomDetails.host_of({}, true) == "PLAYER", "details: the room's name and host")
	var r := RoomRules.classic(1, "X")
	r.hp = 100
	_check(int(RoomDetails.rules_of({"rules": RoomRules.text(r)}, true).get("hp", 0)) == 100 and RoomDetails.rules_of({"full_rules": {"hp": 50}}, false) == {"hp": 50}
		and RoomDetails.rules_of({"full_rules": "bad"}, false).is_empty() and RoomDetails.rules_of({"rules": "free text"}, true).is_empty(), "details: a room's rule table")
	_check(RoomDetails.rules_text({"rules": " pistols only\nno grenades "}) == "pistols only no grenades" and RoomDetails.rules_text({}) == "CLASSIC RULES"
		and RoomDetails.rules_text({"rules": "x".repeat(400)}).length() == RoomDetails.RULES_TEXT_MAX, "details: typed rules on one line, cut to fit")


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
		and ServerApi.SERVER_FULL_TEXT.contains("THE GAME ASKS AGAIN THE NEXT TIME IT STARTS") and not ServerApi.SERVER_FULL_TEXT.contains("OWNER")
		and not LobbyCoins.full_note().to_upper().contains("OWNER") and LobbyCoins.full_note().contains("asks again")
		and api.full_text() == ServerApi.SERVER_FULL_TEXT, "server full: what it says (when it asks again; no one to ask)")
	api.set_cfg(ServerApi.clean_cfg({"max_accounts": 300}))
	_check(api.full_text().contains("300 PLAYERS MAX"), "server full: with the server's own limit (cfg.max_accounts)")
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
	# a display with no on-screen keyboard (this run's: headless, or a desktop) is not asked: asking
	# it printed a warning every frame a field had the focus
	if not DisplayServer.has_feature(DisplayServer.FEATURE_VIRTUAL_KEYBOARD):
		var warns := LogCount.new("Virtual keyboard", Logger.ERROR_TYPE_WARNING)
		OS.add_logger(warns)
		var h := KeyboardLift.keyboard_height()
		OS.remove_logger(warns)
		_check(h == 0 and warns.n == 0, "keyboard: no on-screen keyboard on this display: height 0, not asked (%d warning)" % warns.n)


## A page closed in the frame it opened in (LEAVE GROUP opens the room list, whose join opens the
## room at once) can be freed before the end-of-frame call of its cutout update (UI._follow_cutout):
## the update then finds nothing to move and the engine reports nothing (an update that held the
## page itself was reported as a lambda called with a capture that was freed).
func _cutout_gone() -> void:
	var c := Control.new()
	t.add_child(c)
	var keep := UI.keep_clear_of_cutout(c)
	var m := MarginContainer.new()
	t.add_child(m)
	var pad := UI.pad_clear_of_cutout(m, true, true)
	c.free()
	m.free()
	var errs := LogCount.new("was freed", Logger.ERROR_TYPE_ERROR)
	OS.add_logger(errs)
	keep.call()
	pad.call()
	OS.remove_logger(errs)
	_check(errs.n == 0, "cutout: the update of a page freed before it ran leaves it alone, no engine error (%d)" % errs.n)


## Counts the engine's messages of one type that contain `part` while it is added (OS.add_logger):
## a display's warning that it has no on-screen keyboard (_keyboard), the error of a lambda called
## with a freed capture (_cutout_gone).
class LogCount extends Logger:
	var part := ""
	var kind := 0
	var n := 0

	func _init(what: String, of_kind: int) -> void:
		part = what
		kind = of_kind

	func _log_error(_function: String, _file: String, _line: int, code: String, rationale: String, _editor_notify: bool,
			error_type: int, _script_backtraces: Array[ScriptBacktrace]) -> void:
		if error_type == kind and (code + rationale).contains(part):
			n += 1
