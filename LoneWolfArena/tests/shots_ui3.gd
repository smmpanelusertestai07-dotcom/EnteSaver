extends Node
## Screenshot tour of 1.13's coins and PAID CUSTOM pages, with the game's server faked
## (ServerApi.transport answers from `_answer`; nothing leaves the machine) and the online service
## held still, free rooms put in the room list by hand:
##   tools/qa/capture.sh <out_dir> 1280x720 script:res://tests/shots_ui3.gd
## The coin pill at 0 with its "+", CUSTOM ROOM's free tab (no paid room in it) and PAID CUSTOM's
## cards, CREATE PAID ROOM (5 .. 50, no FREE), NOT ENOUGH COINS, the COINS page (big balance, ADD
## COINS cards, WITHDRAW), TRANSACTIONS (ALL, ADDED, WITHDRAWALS, SERVER NOT REACHABLE), the UPI ID
## typed over a fake keyboard (KeyboardLift's bar), WITHDRAW (TEST MODE) and its request, the PAY page's BACK / CANCEL, a payment found paid.
## Checks on the way: 56 px touch targets, the bar right on the fake keyboard, texts that fit.

const OID := "WA00C0FFEE00C0FFEE00C0FFEE"
const KB := 330                       # the fake keyboard's height (canvas px)

var _fails := 0
var _at: Node
var _coins := 0
var _paid_coins := 0
var _tx_route := false
var _hosts: Array = []                # [key, id] of the free and paid rooms' hosts


func run(at: Node) -> int:
	_at = at
	if DisplayServer.get_name() == "headless":
		get_tree().root.size = Vector2i(1280, 720)
	Server.transport = _fake
	await at.wait(1.5)
	var lobby := get_tree().current_scene as Lobby
	var cloud := Game.cloud_service()
	cloud.set_process(false)
	cloud.status = "online"
	Server.hello()
	Server.poll_lobby()
	await at.wait(0.8)
	var pill := lobby.find_child("CoinPill", true, false) as Control
	_check(pill != null and Server.total_coins() == 0, "a new account: the pill shows 0 with its +")
	await at.shot("u01_pill_zero")
	_coins = 1350
	Server.poll_lobby()
	await at.wait(0.3)
	await at.shot("u01b_pill_burst")
	# CUSTOM ROOM: free rooms in the hub, paid challenges from the server
	lobby.friends.rooms_paid = false
	lobby.friends.open("rooms")
	cloud.status = "online"              # (opening the page asks the cloud to connect: the tour holds it online)
	await at.wait(0.8)
	_put_rooms()
	cloud.status = "online"
	cloud.rooms_changed.emit()
	await at.wait(1.0)
	var m := lobby.dialogs.modal
	_check(m.find_child("RoomsKind_free", true, false) != null and m.find_child("RoomsKind_paid", true, false) != null, "CUSTOM ROOM has its two tabs")
	_check(m.find_child("PublicRoom_111111", true, false) != null and m.find_child("PublicRoom_424242", true, false) == null,
		"the free tab lists free rooms only (the paid one is on PAID CUSTOM)")
	await at.shot("u02_free_tab")
	await _tap(m.find_child("RoomsKind_paid", true, false) as Control)
	await at.wait(1.2)
	m = lobby.dialogs.modal
	var card := m.find_child("PaidRoom_424242", true, false) as Control
	_check(card != null and card.size.y >= 100.0 and m.find_child("PublicRoom_111111", true, false) == null, "PAID CUSTOM lists the paid cards")
	_check((m.find_child("RoomsCreate", true, false) as Button).text == "CREATE PAID", "PAID CUSTOM's CREATE makes a paid room")
	await at.wait(0.4)
	await at.shot("u03_paid_tab")
	# a tap on the card (not on JOIN): every detail from outside
	card.set_meta("tap_x", 120.0)
	await _tap(card)
	await at.wait(0.6)
	var sheet := m.find_child("PaidSheet", true, false) as Control
	_check(sheet != null and sheet.find_child("PaidSheetRules", true, false) != null
		and (sheet.find_child("PaidSheetLeft", true, false) as Label).text.begins_with("CLOSES IN")
		and sheet.find_child("PaidSheetPool", true, false) != null and sheet.find_child("PaidSheetJoin", true, false) != null,
		"a paid card's DETAILS: entry, pool, mode, time left, the whole rule table, JOIN")
	await at.shot("u03b_paid_details")
	if sheet:
		sheet.queue_free()
	await at.wait(0.2)
	await _tap(m.find_child("RoomsCreate", true, false) as Control)
	await at.wait(0.8)
	m = lobby.dialogs.modal
	_check(m.find_child("RoomFee_0", true, false) == null and m.find_child("RoomFee_10", true, false) != null, "CREATE PAID: 5 .. 50, no FREE")
	for n: int in ServerApi.FEES:
		var r := m.find_child("RoomFee_%d" % n, true, false) as Control
		_check(r != null and r.size.y >= 56.0, "fee %d: 56 px high" % n)
	await at.shot("u04_create_paid")
	lobby.friends.create_page(false)
	await at.wait(0.6)
	_check(lobby.dialogs.modal.find_child("RoomFee_10", true, false) == null, "CREATE on the free tab: no fee row")
	await at.shot("u04b_create_free")
	# NOT ENOUGH COINS
	var keep := Server.coins
	Server._set_coins(5)
	var was_paid := Server.paid_coins
	Server.paid_coins = 0
	lobby.friends.rooms_paid = true
	lobby.friends.open("rooms")
	await at.wait(0.6)
	await _tap(lobby.dialogs.modal.find_child("PaidRoom_424242", true, false) as Control)
	await at.wait(0.5)
	_check(lobby.dialogs.modal.find_child("NoCoinsAdd", true, false) != null, "JOIN without the fee: NOT ENOUGH COINS with ADD COINS")
	await at.shot("u05_not_enough")
	Server.paid_coins = was_paid
	Server._set_coins(keep)
	# COINS
	LobbyCoins.open_page(lobby)
	await at.wait(0.9)
	m = lobby.dialogs.modal
	_check((m.find_child("CoinsCount", true, false) as Label).text == "1350" and m.find_child("CoinsTx", true, false) != null
		and m.find_child("CoinsWithdraw", true, false) != null and m.find_child("CoinsTeamBanner", true, false) == null
		and m.find_child("CoinsBought", true, false) == null, "COINS: one big balance, TRANSACTIONS, WITHDRAW (no team code)")
	for id in ["c10", "c100", "c500", "c1000"]:
		var b := m.find_child("CoinsBuy_" + id, true, false) as Control
		_check(b != null and b.size.y >= 200.0, "ADD COINS card %s is big" % id)
	_check(m.find_child("CoinsDaily", true, false) == null, "no daily coins note")
	await at.shot("u06_coins_page")
	var sc := m.find_child("CoinsScroll", true, false) as ScrollContainer
	sc.scroll_vertical = 2000
	await at.wait(0.4)
	await at.shot("u07_coins_account")
	# TRANSACTIONS
	await _tap(m.find_child("CoinsTx", true, false) as Control)
	await at.wait(0.8)
	m = lobby.dialogs.modal
	_check(m.find_child("TxRow_0", true, false) != null and m.find_child("TxFilter_withdrawals", true, false) != null, "TRANSACTIONS lists the rows")
	await at.shot("u08_tx_all")
	await _tap(m.find_child("TxFilter_added", true, false) as Control)
	await at.wait(0.3)
	await at.shot("u09_tx_added")
	await _tap(m.find_child("TxFilter_withdrawals", true, false) as Control)
	await at.wait(0.3)
	await at.shot("u09b_tx_withdrawals")
	await _tap(m.find_child("TxFilter_all", true, false) as Control)
	_tx_route = true
	LobbyCoins.open_tx(lobby)
	await at.wait(0.8)
	_check(lobby.dialogs.modal.find_child("TxError", true, false) != null, "TRANSACTIONS off the server: SERVER NOT REACHABLE")
	await at.shot("u10_tx_unreachable")
	_tx_route = false
	# the UPI ID typed over a fake keyboard
	LobbyCoins.open_withdraw(lobby)
	await at.wait(0.5)
	var field := lobby.dialogs.modal.find_child("WithdrawUpi", true, false) as LineEdit
	var keys := _fake_keyboard()
	field.grab_focus()
	field.text = "wolf.player@okbank"
	field.caret_column = field.text.length()
	KeyboardLift.fake_height = KB
	await at.wait(0.4)
	var kb := get_node(^"/root/Keyboard") as KeyboardLift
	var vs := get_viewport().get_visible_rect().size
	_check(kb.bar.visible and absf(kb.bar.position.y + kb.bar.size.y - (vs.y - KB)) < 1.0 and kb.ok.text == "OK" and kb.ok.size.y >= 56.0,
		"typing: the bar with OK sits right on the keyboard (%.0f)" % kb.bar.position.y)
	await at.shot("u11_keyboard_lift")
	KeyboardLift.fake_height = 0
	await at.wait(0.2)
	_check(not kb.bar.visible and not field.has_focus(), "the keyboard closed: the bar goes, the typing ends")
	KeyboardLift.fake_height = -1
	keys.queue_free()
	lobby.dialogs.close_modal()
	# the chat's bar (SEND) over a fake keyboard
	var fox := "f0f0f0f0f0f0f0f0f0f0f0f0f0f0f0f0"
	LobbyNet.open(lobby, fox, "NIGHTFOX21", "friends")
	await at.wait(0.8)
	var cf := lobby.dialogs.modal.find_child("ChatField", true, false) as LineEdit
	if cf:
		keys = _fake_keyboard()
		cf.grab_focus()
		cf.text = "READY FOR THE PAID ROOM?"
		cf.caret_column = cf.text.length()
		KeyboardLift.fake_height = KB
		await at.wait(0.4)
		_check(kb.bar.visible and kb.ok.text == "SEND", "the chat's bar says SEND")
		await at.shot("u12b_chat_keyboard")
		KeyboardLift.fake_height = -1
		cf.release_focus()
		keys.queue_free()
	# WITHDRAW
	LobbyCoins.open_withdraw(lobby)
	await at.wait(0.5)
	m = lobby.dialogs.modal
	_check(m.find_child("WithdrawBanner", true, false) != null and m.find_child("WithdrawAmount_100", true, false) != null, "WITHDRAW: TEST MODE banner, 50 / 100")
	(m.find_child("WithdrawUpi", true, false) as LineEdit).text = "wolf"
	await _tap(m.find_child("WithdrawGo", true, false) as Control)
	_check((m.find_child("WithdrawNote", true, false) as Label).text == "CHECK UPI ID", "a UPI ID that is not one: CHECK UPI ID")
	(m.find_child("WithdrawUpi", true, false) as LineEdit).text = "wolf.player@okbank"
	await at.shot("u13_withdraw")
	await _tap(m.find_child("WithdrawGo", true, false) as Control)
	await at.wait(0.3)
	await at.shot("u13b_withdraw_confirm")
	await _tap(lobby.dialogs.modal.find_child("ConfirmOk", true, false) as Control)
	await at.wait(0.6)
	_check(lobby.dialogs.modal.find_child("WithdrawDone", true, false) != null, "the request's panel")
	await at.shot("u14_withdraw_done")
	# the PAY page: BACK and CANCEL only close it
	var order := ServerApi.clean_order({"oid": OID, "pack": "c100", "coins": 100, "inr": "10.00", "qr_svg": "", "ttl": 180}, Time.get_ticks_msec())
	LobbyBuy.open_pay(lobby, order)
	await at.wait(0.5)
	await at.shot("u15_pay_page")
	await _tap(lobby.dialogs.modal.find_child("PayCancel", true, false) as Control)
	await at.wait(0.3)
	await at.shot("u16_cancel_payment")
	lobby.dialogs.close_modal()
	await at.wait(0.3)
	Server.coins_added.emit(100)
	await at.wait(0.35)
	await at.shot("u17_coins_added")
	# a new install the server has no room for (403 server_full): said once over the lobby, the pill
	# reads FULL, the COINS page says why; nothing else changes
	await at.wait(1.2)
	Server.full = true
	Server._set_coins(-1)
	LobbyCoins.full_told = false
	Server.full_changed.emit()
	await at.wait(0.4)
	_check(lobby.dialogs.modal != null and lobby.dialogs.modal.find_child("NoticeText", true, false) != null, "SERVER IS FULL said over the lobby")
	await at.shot("u18_server_full")
	lobby.dialogs.close_modal()
	LobbyCoins.open_page(lobby)
	await at.wait(0.6)
	_check((lobby.dialogs.modal.find_child("CoinsOffline", true, false) as Label).text == ServerApi.SERVER_FULL_TEXT
		and (lobby.dialogs.modal.find_child("CoinsBuy_c10", true, false) as Button).disabled, "COINS: the server is full")
	await at.shot("u18b_coins_full")
	lobby.dialogs.close_modal()
	Server.full = false
	Server.transport = Callable()
	return _fails


## Two free rooms and one with the paid challenge's ID and host in the hub (as the relay's cards
## are listed), then the paid cards again for those hosts.
func _put_rooms() -> void:
	var hub := NetRooms.hub()
	var now := int(Time.get_unix_time_from_system())
	var rooms := [{"host": "HOSTY", "name": "FRIDAY FIGHTS", "size": 2, "filled": 1, "total": 4, "rules": "FIRST TO 4 - HP 200", "pw": false, "code": "111111"},
		{"host": "RAVEN", "name": "SNIPERS ONLY", "size": 1, "filled": 1, "total": 2, "rules": "FIRST TO 5 - ONE GUN", "pw": true, "code": "222222"},
		{"host": "NIGHTFOX", "name": "FRIDAY BRAWL", "size": 2, "filled": 2, "total": 4, "rules": "FIRST TO 4 - HP 200", "pw": false, "code": "424242"}]
	for f: Dictionary in rooms:
		var id := ("%s-host" % String(f.code)).sha256_text().left(32)
		_hosts.append(id)
		var e := f.duplicate()
		e.merge({"id": id, "ts": now, "seen": Time.get_ticks_msec() + 600000, "first": hub.cards.size() + 1, "sv": NetRooms.SIGNS, "rank": 2})
		hub.cards[id] = e
	Server.fetch_open(true)


## A grey block where a phone's keyboard would be (the capture shows where the bar sits).
func _fake_keyboard() -> CanvasLayer:
	var l := CanvasLayer.new()
	l.layer = KeyboardLift.LAYER - 1
	var r := ColorRect.new()
	r.color = Color(0.17, 0.17, 0.19)
	var vs := get_viewport().get_visible_rect().size
	r.position = Vector2(0, vs.y - KB)
	r.size = Vector2(vs.x, KB)
	l.add_child(r)
	for row in 4:
		for k in 10:
			var key := ColorRect.new()
			key.color = Color(0.3, 0.3, 0.33)
			key.position = Vector2(20 + k * (vs.x - 40) / 10.0, vs.y - KB + 14 + row * 78)
			key.size = Vector2((vs.x - 40) / 10.0 - 10, 64)
			l.add_child(key)
	get_tree().root.add_child(l)
	return l


func _fake(req: Dictionary, done: Callable) -> void:
	var a := _answer(String(req.method), String(req.path).trim_prefix(ServerApi.base_path()), String(req.body))
	done.call_deferred(int(a[0]), JSON.stringify(a[1]))


func _answer(method: String, path: String, _body: String) -> Array:
	var me := Game.cloud_service().my_id
	var now := Cloud.unix_ms()
	if path == ServerApi.HELLO_PATH:
		return [200, {"ok": true, "id": me, "coins": _coins, "fresh": false, "recovery": "", "daily": 0}]
	if path.begins_with("/v1/lobby"):
		return [200, {"ok": true, "coins": _coins, "paid_coins": _paid_coins, "active": "", "invites": []}]
	if path == "/v1/me":
		return [200, {"ok": true, "coins": _coins, "paid_coins": _paid_coins, "active": "", "ledger": []}]
	if path.begins_with("/v1/t/open"):
		var host: String = _hosts[2] if _hosts.size() > 2 else "c".repeat(32)
		var r1 := RoomRules.classic(2, "FRIDAY BRAWL")
		r1.hp = 100
		r1.speed = 125
		r1.rounds = 7
		return [200, {"ok": true, "list": [
			{"tid": "t1", "host": host, "host_name": "NIGHTFOX", "name": "FRIDAY BRAWL", "code": "424242", "fee": 20, "size": 2, "paid": 2, "total": 4, "pw": false, "created": now - 60000, "rules": RoomRules.text(r1)},
			{"tid": "t2", "host": "d".repeat(32), "host_name": "KESTREL", "name": "HIGH STAKES DUEL", "code": "515151", "fee": 50, "size": 1, "paid": 1, "total": 2, "pw": true, "created": now - 30000, "rules": RoomRules.text(RoomRules.classic(1, "HIGH STAKES DUEL"))},
			{"tid": "t3", "host": "e".repeat(32), "host_name": "MONSOON", "name": "SQUAD SUNDAY", "code": "616161", "fee": 10, "size": 4, "paid": 8, "total": 8, "pw": false, "created": now - 90000, "rules": "Pistols only, no grenades, best of 5"}]}]
	if path == "/v1/tx":
		if _tx_route:
			return [404, {"ok": false, "err": "route"}]
		return [200, {"ok": true, "rows": [
			{"at": now - 600000, "kind": "prize", "d": 80, "pd": 0, "ref": "t9", "reason": "Prize won: Friday Brawl", "order": null},
			{"at": now - 1800000, "kind": "fee", "d": -20, "pd": 0, "ref": "t9", "reason": "Entry fee: Friday Brawl", "order": null},
			{"at": now - 3600000, "kind": "buy", "d": 100, "pd": 0, "ref": OID, "reason": "Coins bought (UPI ₹10.00)",
				"order": {"oid": OID, "inr": "10.00", "utr": "412345678901", "state": "paid", "pack": "c100"}},
			{"at": now - 5000000, "kind": "withdraw", "d": -50, "pd": 0, "ref": "W7", "reason": "Withdrawal to wolf@okbank (TEST - no money sent)", "order": null},
			{"at": now - 7000000, "kind": "refund", "d": 20, "pd": 0, "ref": "t8", "reason": "Refund: Night Duel (host closed the room)", "order": null},
			{"at": now - 9000000, "kind": "start", "d": 0, "pd": 0, "ref": "", "reason": "Welcome", "order": null}],
			"orders": [{"oid": "WA00BEEF00BEEF00BEEF00BEEF", "inr": "50.00", "coins": 500, "pack": "c500", "state": "pending", "utr": "", "created": now - 120000},
				{"oid": "WA00DEAD00DEAD00DEAD00DEAD", "inr": "1.00", "coins": 10, "pack": "c10", "state": "expired", "utr": "", "created": now - 8000000}]}]
	if path == "/v1/withdraw":
		_coins -= 50
		return [200, {"ok": true, "wid": "W0000042", "amount": 50, "state": "test", "note": "TEST", "coins": _coins}]
	if path.begins_with("/v1/buy/"):
		return [200, {"ok": true, "state": "pending", "paid_coins": _paid_coins, "balance": _coins}]
	if path == ServerApi.STATUS_PATH:
		return [200, {"ok": true, "v": 1, "test_mode": true, "fees": ServerApi.FEES}]
	return [200, {"ok": true}] if method == "GET" else [200, {"ok": true}]


func _tap(c: Control) -> void:
	if c == null:
		_check(false, "a control to tap is missing")
		return
	(c as BaseButton).pressed.emit()
	await _at.wait(0.4)


func _check(cond: bool, what: String) -> void:
	if not cond:
		_fails += 1
		print("[shots_ui3] FAIL " + what)
	else:
		print("[shots_ui3] ok   " + what)
