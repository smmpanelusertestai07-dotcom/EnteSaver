extends Node
## Screenshot tour of the game's server parts, with the server faked (ServerApi.transport answers
## from `_answer`; nothing leaves the machine) and the online service held still:
##   tools/qa/capture.sh <out_dir> 1280x720 script:res://tests/shots_server.gd
## The lobby's wallet bar, the COINS page (both wallets, ADD COINS' packs), CREATING ORDER, the PAY
## WITH UPI page, LEAVE PAYMENT?, PAYMENT RECEIVED, QR EXPIRED, CHECK LAST PAYMENT, CREATE ROOM's
## ENTRY FEE row, the paid room's page (PRIZE / ENTRY chip, INVITE ALL ONLINE), an invite, the fee
## question, the match's PRIZE banner and the results' outcome line (a win: our gem, a burst of
## diamonds). BUY, RESTORE COINS, INVITE ALL ONLINE and START refused by a maintenance or paid rooms
## switched off: NOT AVAILABLE RIGHT NOW and the server's reason. The server here is an older one (no win_coins): every coin is a COIN, 0 DIAMONDS.
## Checks on the way: touch targets of 56 px, texts that fit, the banner clear of the crosshair.
## Returns the failed checks.

const OID := "WA00C0FFEE00C0FFEE00C0FFEE"
const HOST := "aaaabbbbccccddddeeeeffff00001111"

var _fails := 0
var _at: Node
var _buy_state := "pending"
var _paid_coins := 100
var _refuse_on := ""                  # a path's end the fake server refuses with `_refuse` ("" none)
var _refuse: Array = []


func run(at: Node) -> int:
	_at = at
	OS.set_environment("LW_MQTT_URL", "ws://127.0.0.1:9")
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
	await at.wait(0.6)
	var pill := lobby.find_child("CoinPill", true, false) as Control
	_check(pill != null and pill.size.y >= 56.0 and Server.coins == 1250, "the lobby's coin pill shows the coins (56 px high)")
	await at.shot("s01_lobby_pill")
	LobbyCoins.open_page(lobby)
	await at.wait(0.8)
	var m := lobby.dialogs.modal
	_check(m.find_child("CoinsBought", true, false) == null and _text(m, "CoinsDepositCount") == "1350" and _text(m, "CoinsWinCount") == "0",
		"COINS: an older server's answer (no win_coins): every coin owned in COINS, 0 DIAMONDS (%s, %s)" % [_text(m, "CoinsDepositCount"),
		_text(m, "CoinsWinCount")])
	for id in ["p10", "p50", "p100", "p500"]:
		var b := m.find_child("CoinsBuy_" + id, true, false) as Control
		_check(b != null and b.size.y >= 56.0 and b.size.x >= 56.0, "pack %s is a card to tap (%s)" % [id, str(b.size if b else Vector2.ZERO)])
	await at.shot("s02_coins_page")
	# BUY: CREATING ORDER..., then the PAY page
	Server.transport = _slow
	await _tap(m.find_child("CoinsBuy_p100", true, false) as Control)
	await at.shot("s03_creating_order")
	await _until(func() -> bool: return lobby.dialogs.modal.find_child("PayQr", true, false) != null, 8.0)
	Server.transport = _fake
	m = lobby.dialogs.modal
	_check(m.find_child("PayQr", true, false) != null and (m.find_child("PayQr", true, false) as TextureRect).texture != null,
		"PAY WITH UPI shows the order's QR")
	_check(_fits(m), "PAY page: every text fits its box")
	_check(m.find_child("PayOpen", true, false) == null, "no OPEN PAYMENT PAGE: the QR is paid in the app")
	for n in ["PayDownload", "PayBack", "PayCancel"]:
		var b := m.find_child(n, true, false) as Control
		_check(b != null and b.size.y >= 56.0, "%s is 56 px high" % n)
	await at.wait(1.0)
	await at.shot("s04_pay_page")
	# BACK: LEAVE PAYMENT? (STAY: the page again)
	lobby.dialogs.back()
	await at.wait(0.4)
	_check((lobby.dialogs.modal.find_child("ConfirmCancel", true, false) as Button).text == "STAY", "BACK asks LEAVE PAYMENT? with STAY")
	_check((lobby.dialogs.modal.find_child("ConfirmCancel", true, false) as Button) != null and _modal_has_text(lobby, LobbyBuy.LEAVE_TEXT), "BACK says the coins still come")
	await at.shot("s05_leave_payment")
	await _tap(lobby.dialogs.modal.find_child("ConfirmCancel", true, false) as Control)
	m = lobby.dialogs.modal
	_check(m.find_child("PayQr", true, false) != null, "STAY: the same order's page")
	_buy_state = "paid"
	_paid_coins = 200
	await _until(func() -> bool: return lobby.dialogs.modal.find_child("PayEndText", true, false) != null, 12.0)
	await at.wait(0.5)
	m = lobby.dialogs.modal
	var end := m.find_child("PayEndText", true, false) as Label
	_check(end != null and end.text == "PAYMENT RECEIVED  +100 COINS" and Server.paid_coins == 200, "paid: PAYMENT RECEIVED +100 COINS")
	await at.shot("s06_payment_received")
	# an order that expires: QR EXPIRED, TRY AGAIN
	_buy_state = "pending"
	var order := ServerApi.clean_order({"oid": OID, "pack": "p10", "coins": 10, "inr": "10.00", "qr_svg": _qr(), "ttl": 2,
		"pay_url": "https://tranzupi.com/pay/x"}, Time.get_ticks_msec())
	LobbyBuy.open_pay(lobby, order)
	await _until(func() -> bool: return lobby.dialogs.modal.find_child("PayEndText", true, false) != null, 8.0)
	await at.wait(0.3)
	m = lobby.dialogs.modal
	end = m.find_child("PayEndText", true, false) as Label
	_check(end != null and end.text == "QR EXPIRED" and m.find_child("PayAgain", true, false) != null, "the clock at 0: QR EXPIRED with TRY AGAIN")
	await at.shot("s07_qr_expired")
	# after LEAVE: CHECK LAST PAYMENT on the COINS page
	Server.keep_order(order)
	LobbyCoins.open_page(lobby)
	await at.wait(0.6)
	await at.wait(0.6)
	var said := lobby.dialogs.modal.find_child("CoinsCheckNote", true, false) as Label
	_check(said != null and said.text.begins_with("NO NEW PAYMENT YET"), "COINS asks about the unfinished order by itself (%s)" % (said.text if said else "?"))
	await at.shot("s08_check_last_payment")
	Server.drop_order()
	# BUY and RESTORE COINS refused by a maintenance this phone has not heard of yet (503): NOT
	# AVAILABLE RIGHT NOW and the server's text, never a bare NOT AVAILABLE RIGHT NOW
	_refuse_on = "/v1/buy"
	_refuse = [503, {"ok": false, "err": "maintenance", "msg": "BACK AT 6 PM"}]
	LobbyBuy.start(lobby, "p10")
	await _until(func() -> bool: return lobby.dialogs.modal.find_child("ClosedNotice", true, false) != null, 3.0)
	m = lobby.dialogs.modal
	_check(m.find_child("ClosedNotice", true, false) != null and _text(m, "NoticeText") == "BACK AT 6 PM" and _modal_has_text(lobby, ServerApi.CLOSED_TEXT),
		"BUY in a maintenance: NOT AVAILABLE RIGHT NOW and the server's text (%s)" % _text(m, "NoticeText"))
	await at.shot("s08b_buy_maintenance")
	lobby.dialogs.close_modal()
	Server.fetch_config()
	await at.wait(0.4)
	_refuse_on = "/v1/recover"
	LobbyCoins.restore_popup(lobby)
	await at.wait(0.4)
	m = lobby.dialogs.modal
	(m.find_child("RestoreCode", true, false) as LineEdit).text = "ABCD-EFGH-JKLM"
	await _tap(m.find_child("RestoreGo", true, false) as Control)
	await at.wait(0.3)
	_check(_text(m, "RestoreNote") == "NOT AVAILABLE RIGHT NOW: BACK AT 6 PM" and _fits(m),
		"RESTORE COINS in a maintenance: NOT AVAILABLE RIGHT NOW and the server's text (%s)" % _text(m, "RestoreNote"))
	lobby.dialogs.close_modal()
	_refuse_on = ""
	Server.fetch_config()
	await at.wait(0.4)
	# CREATE ROOM with an ENTRY FEE, then the paid room's page
	lobby.friends.room_draft.fee = 20
	lobby.friends.create_page(true)
	await at.wait(0.8)
	m = lobby.dialogs.modal
	_check(m.find_child("RoomFee_20", true, false) != null and _fits(m), "CREATE ROOM's ENTRY FEE row fits")
	for n: int in ServerApi.FEES:
		var r := m.find_child("RoomFee_%d" % n, true, false) as Control
		_check(r != null and r.size.y >= 56.0, "fee %d: 56 px high" % n)
	await at.shot("s09_create_fee")
	await _tap(m.find_child("RoomCreate", true, false) as Control)
	await at.wait(1.0)
	m = lobby.dialogs.modal
	var chip := m.find_child("RoomPaid", true, false) as Control
	var inv := m.find_child("RoomInviteAll", true, false) as Control
	_check(chip != null and chip.visible and inv != null and inv.visible and inv.size.y >= 56.0, "the paid room shows PRIZE / ENTRY and INVITE ALL ONLINE")
	var when := m.find_child("RoomFeeWhen", true, false) as Label
	var hit := ""
	for n: String in ["RoomInvite", "RoomInviteAll", "RoomStart", "RoomVoice"]:
		var o := m.find_child(n, true, false) as Control
		if when and o and o.is_visible_in_tree() and o.get_global_rect().intersects(when.get_global_rect()):
			hit += " " + n
	_check(when != null and when.is_visible_in_tree() and hit == "" and when.get_line_count() * when.get_line_height() <= when.size.y,
		"the host's line (the fee is taken at the start) clear of INVITE, START and the voice%s" % hit)
	await at.shot("s10_paid_room")
	# INVITE ALL ONLINE and START refused by a maintenance / paid rooms switched off that this phone
	# has not heard of yet: NOT AVAILABLE RIGHT NOW and the server's reason over the room's page
	_refuse_on = "/invite"
	_refuse = [503, {"ok": false, "err": "maintenance", "msg": "BACK AT 6 PM"}]
	await _tap(inv)
	await at.wait(0.3)
	m = lobby.dialogs.modal
	_check(m.find_child("RoomAsk", true, false) != null and _text(m, "NoticeText") == "BACK AT 6 PM" and _modal_has_text(lobby, ServerApi.CLOSED_TEXT)
		and not (inv as Button).disabled, "INVITE ALL ONLINE in a maintenance: NOT AVAILABLE RIGHT NOW and the server's text over the page")
	await at.shot("s10b_invite_all_maintenance")
	RoomPage.shut(lobby.friends)
	Server.fetch_config()
	await at.wait(0.4)
	_refuse_on = "/start"
	_refuse = [403, {"ok": false, "err": "off", "what": "paid"}]
	m = lobby.dialogs.modal
	RoomPage.start_paid(lobby.friends, m.find_child("RoomStart", true, false) as Button, func() -> void: pass)
	await at.wait(0.3)
	m = lobby.dialogs.modal
	_check(m.find_child("RoomAsk", true, false) != null and _text(m, "NoticeText") == "NOT AVAILABLE RIGHT NOW: " + ServerApi.OFF_TEXT.paid
		and _modal_has_text(lobby, "CANNOT START") and _fits(m), "START with paid rooms switched off: CANNOT START, NOT AVAILABLE RIGHT NOW and why")
	RoomPage.shut(lobby.friends)
	_refuse_on = ""
	Server.fetch_config()
	await at.wait(0.4)
	# an invite, then the fee question
	cloud.close_room()
	Server.drop_paid()
	lobby.friends.open("rooms")
	await at.wait(0.4)
	lobby.dialogs.close_modal()
	await at.wait(0.3)
	var card := {"tid": "t2", "host": HOST, "host_name": "NIGHTFOX", "name": "FRIDAY BRAWL", "code": "424242", "fee": 20, "size": 2,
		"paid": 2, "total": 4, "pw": false, "invited": Cloud.unix_ms()}
	LobbyCoins.show_invite(lobby.friends, card)
	await at.wait(0.6)
	var popup := lobby.find_child("PaidInvite", true, false) as Control
	_check(popup != null, "an invite shows JOIN / LATER / MUTE")
	if popup:
		for n in ["InviteJoin", "InviteLater", "InviteMute"]:
			var b := popup.find_child(n, true, false) as Control
			_check(b != null and b.size.y >= 56.0, "%s is 56 px high" % n)
		var ip := popup.find_child("InvitePool", true, false)
		_check(ip != null and _text(ip, "Text") == "UP TO 80 DIAMONDS" and _fits(popup),
			"an invite says the prize pool UP TO the full room's (players who leave before START take their fees back)")
	await at.shot("s11_invite")
	if popup:
		popup.queue_free()
	LobbyCoins.confirm_fee(lobby, card, func() -> void: pass)
	await at.wait(0.5)
	_check(_fits(lobby.dialogs.modal), "the fee question fits")
	var pool := lobby.dialogs.modal.find_child("FeePool", true, false)
	_check(_text(lobby.dialogs.modal, "FeeText") == LobbyCoins.FEE_RULES and pool != null and _text(pool, "Text") == "PRIZE POOL UP TO 80 DIAMONDS",
		"the fee question says the fee once (its head), the prize pool in diamonds, then what happens to the fees")
	await at.shot("s12_fee_question")
	lobby.dialogs.close_modal()
	# the match's PRIZE banner (a 2 vs 2 paid challenge: PRIZE 40 EACH). Bound as if its room's match
	# had started here: G1 keeps such a challenge through this bot match (one started and not bound,
	# with no room, is forgotten at once: _forget_unplayed), and the bot match still shows no banner.
	Server.paid = {"tid": "t3", "role": "player", "fee": 20, "size": 2, "players": 4, "code": "1", "started": true, "team": 0,
		"started_ms": Time.get_ticks_msec(), "beat_over": true, "bound": true}
	Game.settings.difficulty = 0
	Game.goto_arena()
	await at.wait(3.0)
	var hud: Variant = get_tree().current_scene.get("hud")
	var panels: Variant = (hud as Node).get("panels") if hud is Node else null
	if panels is Control:
		(panels as Control).visible = false        # (the weapon pick closed: the banner in the open)
	await at.wait(1.0)
	var banner := get_tree().current_scene.find_child("PrizeBanner", true, false) as PrizeBanner
	_check(banner != null and not banner.visible and bool(Server.paid.get("bound", false)),
		"a match against the bot never shows the PRIZE banner, also while a bound paid challenge is held (G1)")
	if banner:
		banner.force = true                        # (the picture: the banner as the paid room's own match shows it)
		banner.info = PrizeBanner.numbers(Server.paid)
	await at.wait(0.5)
	_check(banner != null and banner.visible, "a paid match shows the PRIZE banner")
	if banner:
		var r := Rect2(banner.position, banner.size)
		var vs := get_viewport().get_visible_rect().size
		_check(not r.has_point(vs * 0.5) and r.end.y < vs.y * 0.25, "the banner keeps clear of the crosshair %s" % str(r))
	await at.shot("s13_prize_banner")
	# the results' outcome line: a win, our gem and a burst of diamonds
	var rs := await _results()
	await at.wait(0.5)
	var line := rs.find_child("PaidLine", true, false) as Label
	var gem := rs.find_child("PaidGem", true, false) as Control
	_check(line != null and line.text == "+40 DIAMONDS WON" and gem != null and gem.visible,
		"the results: our gem and +40 DIAMONDS WON (%s)" % (line.text if line else "?"))
	await at.shot("s14_results_won")
	Server.paid = {}
	Server.transport = Callable()
	Game.online = false
	Game.session = null
	return _fails


## The fake server: what each path answers (async, as HTTP is).
func _fake(req: Dictionary, done: Callable) -> void:
	var a := _answer(String(req.method), String(req.path).trim_prefix(ServerApi.base_path()), String(req.body))
	done.call_deferred(int(a[0]), JSON.stringify(a[1]))


## The same, a second later (CREATING ORDER... on screen).
func _slow(req: Dictionary, done: Callable) -> void:
	await get_tree().create_timer(1.0).timeout
	_fake(req, done)


func _answer(method: String, path: String, _body: String) -> Array:
	var me := Game.cloud_service().my_id
	if _refuse_on != "" and path.ends_with(_refuse_on):
		return _refuse
	if path == ServerApi.HELLO_PATH:
		return [200, {"ok": true, "id": me, "coins": 1250, "fresh": false, "recovery": "", "daily": 50}]
	if path.begins_with("/v1/lobby"):
		return [200, {"ok": true, "coins": 1250, "active": "", "invites": []}]
	if path == "/v1/me":
		return [200, {"ok": true, "coins": 1250, "paid_coins": _paid_coins, "active": "", "ledger": [
			{"d": 50, "kind": "daily", "ref": "", "at": Cloud.unix_ms() - 3600000, "bal": 1250},
			{"d": 40, "kind": "prize", "ref": "t1", "at": Cloud.unix_ms() - 7200000, "bal": 1200},
			{"d": -20, "kind": "fee", "ref": "t1", "at": Cloud.unix_ms() - 7300000, "bal": 1160}]}]
	if path == ServerApi.STATUS_PATH:
		return [200, {"ok": true, "v": 1, "test_mode": true, "fees": ServerApi.FEES}]
	if path.begins_with("/v1/t/open"):
		return [200, {"ok": true, "list": []}]
	if path == "/v1/t/create":
		return [200, {"ok": true, "tid": "0123456789abcdef", "coins": 1230}]
	if path == "/v1/buy" and method == "POST":
		return [200, {"ok": true, "oid": OID, "pack": "p100", "coins": 100, "inr": "100.00", "qr_svg": _qr(), "ttl": 180,
			"pay_url": "https://tranzupi.com/pay/x"}]
	if path.begins_with("/v1/buy/"):
		return [200, {"ok": true, "oid": OID, "state": _buy_state, "coins": 100, "paid_coins": _paid_coins, "balance": 1250}]
	if path.ends_with("/result"):
		return [200, {"ok": true, "settled": true, "coins": 1290, "outcome": {"win_team": 0, "prize_each": 40, "winners": [me], "why": "votes"}}]
	if path.begins_with("/v1/t/"):
		return [200, {"ok": true, "t": {"state": "done", "outcome": {"win_team": 0, "prize_each": 40, "winners": [me]}},
			"me": {"st": "won", "team": 0, "prize": 40}, "players": []}]
	return [200, {"ok": true}]


## A QR-like picture (random modules, three corner squares; not a real code), base64 SVG.
func _qr() -> String:
	var rng := RandomNumberGenerator.new()
	rng.seed = 7
	var n := 29
	var s := "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"%d\" height=\"%d\" viewBox=\"0 0 %d %d\" shape-rendering=\"crispEdges\">" % [n, n, n, n]
	s += "<rect width=\"%d\" height=\"%d\" fill=\"#fff\"/>" % [n, n]
	for y in n:
		for x in n:
			var corner := (x < 8 and y < 8) or (x >= n - 8 and y < 8) or (x < 8 and y >= n - 8)
			if not corner and rng.randf() < 0.5:
				s += "<rect x=\"%d\" y=\"%d\" width=\"1\" height=\"1\"/>" % [x, y]
	for c: Vector2i in [Vector2i(0, 0), Vector2i(n - 7, 0), Vector2i(0, n - 7)]:
		s += "<rect x=\"%d\" y=\"%d\" width=\"7\" height=\"7\"/><rect x=\"%d\" y=\"%d\" width=\"5\" height=\"5\" fill=\"#fff\"/>" % [c.x, c.y, c.x + 1, c.y + 1]
		s += "<rect x=\"%d\" y=\"%d\" width=\"3\" height=\"3\"/>" % [c.x + 2, c.y + 2]
	return Marshalls.raw_to_base64((s + "</svg>").to_utf8_buffer())


## A won 1 vs 1 result over an empty scene (shots_results' way).
func _results() -> ResultsScreen:
	var stub := GDScript.new()
	stub.source_code = "extends Control\nvar rows: Array = []\nfunc scoreboard_rows() -> Array:\n\treturn rows\n"
	stub.reload()
	var root := Control.new()
	root.set_script(stub)
	root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var tex := UI.texture("keyart_clean.jpg")
	if tex:
		root.add_child(UI.cover(tex))
	get_tree().change_scene_to_node(root)
	await _at.wait(0.3)
	var r := {"kind": "online", "won": true, "draw": false, "invalid": false, "kills": 5, "damage": 1214, "headshots": 3, "accuracy": 46.7,
		"time": 412.0, "xp": 330, "deaths": 2, "enemy": "NIGHTFOX", "mode": Game.mode_name("lonewolf"), "mode_id": "lonewolf",
		"map": "CARGO CAGE", "weapon": String(Weapons.DEFS[Weapons.DEFAULT_PICK].name), "score_player": 5, "score_bot": 3, "hp_left": 96,
		"difficulty": "ONLINE", "taken": 88, "enemy_id": HOST, "opponent_left": false}
	Server.paid = {"tid": "t4", "role": "player", "fee": 20, "size": 1, "players": 2, "code": "1", "started": true, "team": 0,
		"started_ms": Time.get_ticks_msec(), "beat_over": true, "bound": true}
	Game.online = true                     # (the paid room's own match over the relay: G1, ServerApi.paid_match_now)
	Game.session = Game.cloud_service()
	var rs := ResultsScreen.new()
	root.add_child(rs)
	rs.setup(r)
	await _at.wait(2.0)
	return rs


## The text of the Label `node_name` in `c` ("?" when there is none).
func _text(c: Node, node_name: String) -> String:
	var l := c.find_child(node_name, true, false) as Label
	return l.text if l else "?"


## Whether a label of the open popup says `text`.
func _modal_has_text(lobby: Lobby, text: String) -> bool:
	for n: Node in lobby.dialogs.modal.find_children("*", "Label", true, false):
		if (n as Label).text == text:
			return true
	return false


## Every Label and Button in `c` shows its whole text (no cut text).
func _fits(c: Control) -> bool:
	var ok := true
	for n: Node in c.find_children("*", "Label", true, false):
		var l := n as Label
		if l.is_visible_in_tree() and l.autowrap_mode == TextServer.AUTOWRAP_OFF and l.text_overrun_behavior == TextServer.OVERRUN_NO_TRIMMING:
			var w := l.get_theme_font("font").get_string_size(l.text, HORIZONTAL_ALIGNMENT_LEFT, -1, l.get_theme_font_size("font_size")).x
			if w > l.size.x + 2.0:
				print("[shots_server] cut: '%s' %.0f > %.0f" % [l.text, w, l.size.x])
				ok = false
	return ok


## Waits until `cond` holds, `limit` seconds of the game's own time at most: the fake server's
## answers (_slow) and the pages' polls run on that time, which falls behind the clock when frames
## come slowly (a loaded machine: under 10 a second, project.godot's physics_ticks_per_second over
## its max_physics_steps_per_frame).
func _until(cond: Callable, limit: float) -> void:
	var t := 0.0
	while not cond.call() and t < limit:
		await _at.wait(0.2)
		t += 0.2


func _tap(c: Control) -> void:
	if c == null:
		_check(false, "a control to tap is missing")
		return
	(c as BaseButton).pressed.emit()
	await _at.wait(0.4)


func _check(cond: bool, what: String) -> void:
	if not cond:
		_fails += 1
		print("[shots_server] FAIL " + what)
	else:
		print("[shots_server] ok   " + what)
