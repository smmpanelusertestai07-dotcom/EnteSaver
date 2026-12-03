class_name LobbyCoins
extends RefCounted
## The lobby's COINS (the game's server, scripts/server_api.gd: the autoload Server) and the paid
## custom challenges' popups, built through the lobby's popup frame (Lobby.dialogs):
##  * the COIN PILL in the top bar, right of the player card (pill: node CoinPill): our coin and the
##    count, "--" while the server cannot be reached; a yellow dot while a recovery code waits to be
##    written down. A tap opens the COINS page.
##  * the COINS page (open_page: a full page, node CoinsPage): BALANCE (CoinsBalance; the daily coins
##    note in the server's test mode, CoinsDaily) and RECENT COINS (the newest changes from /v1/me,
##    CoinsLedger with CoinsRow_<n>) on the left; BUY COINS (three packs, CoinsPack_<100|500|1000},
##    greyed: PAYMENT COMING SOON; nothing is sold and nothing is called) and ACCOUNT on the right:
##    the player ID (CoinsPlayerId), the one-time recovery code while it is kept on this phone
##    (CoinsRecovery: "write it down to keep your coins on a new phone", I SAVED IT = CoinsSaved drops
##    it for good) and RESTORE COINS (CoinsRestore: a code from an old phone, /v1/recover).
##  * the ENTRY FEE question before a paid room is joined (confirm_fee: FeeText, FeeLine,
##    ConfirmCancel, ConfirmOk).
##  * a host's INVITE ALL ONLINE (process / show_invite, node PaidInvite): host, room, team size,
##    ENTRY and POOL with JOIN / LATER / MUTE (MUTE: Settings > ONLINE > PAID CHALLENGE INVITES off).
##    One at a time, only over a bare lobby (nothing open over it), never in a room, a group, a search
##    or a match, never a blocked host's (ServerApi.next_invite).
## No coin is ever bought or cashed out in this version (design/SERVER.txt, LEGAL GUARD).

const PILL_W := 150.0
const COIN_DARK := Color(0.45, 0.28, 0.0)


## Our coin: a gold disc with a darker rim and an inner ring around a small fang mark, `r` its
## radius, centred on `c`.
static func draw_coin(ci: CanvasItem, c: Vector2, r: float) -> void:
	HudDraw.disk(ci, c + Vector2(0, r * 0.14), r, COIN_DARK)          # (its edge, seen under it)
	HudDraw.disk(ci, c, r, UI.ACCENT_EDGE)
	HudDraw.disk(ci, c, r * 0.84, UI.ACCENT)
	HudDraw.ring(ci, c, r * 0.6, UI.ACCENT_EDGE, maxf(1.5, r * 0.1))
	var k := r * 0.3
	ci.draw_colored_polygon(PackedVector2Array([c + Vector2(-k, -k * 0.75), c + Vector2(k, -k * 0.75), c + Vector2(0, k * 1.15)]), UI.ACCENT_EDGE)


## A control that draws our coin, `px` square (a label's companion in a row).
static func coin_icon(px := 26.0) -> Control:
	var c := Control.new()
	c.custom_minimum_size = Vector2(px, px)
	c.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.draw.connect(func() -> void: draw_coin(c, c.size * 0.5 - Vector2(0, px * 0.05), px * 0.42))
	return c


## A row of our coin and `text` (an amount: ENTRY 20, POOL 80).
static func coin_line(text: String, size := 20, col := UI.TEXT, node_name := "") -> HBoxContainer:
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 8)
	h.mouse_filter = Control.MOUSE_FILTER_IGNORE
	if node_name != "":
		h.name = node_name
	h.add_child(coin_icon(size + 6.0))
	var l := UI.label(text, size, col, "heavy")
	l.name = "Text"
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	h.add_child(l)
	return h


# ---------------------------------------------------------------- the coin pill

## The top bar's coin pill (CoinPill): the count from the server, live (Server.coins_changed).
static func pill(lobby: Lobby) -> Button:
	var b := Button.new()
	b.name = "CoinPill"
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(PILL_W, UI.TOUCH_MIN)
	b.size = b.custom_minimum_size
	b.tooltip_text = "COINS"
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var s := b.size
		var plate := Rect2(0, 8, s.x, s.y - 16)
		var pts := UI.chamfer_points(plate, 8.0, ["br"])
		b.draw_colored_polygon(pts, Color(0, 0, 0, 0.82 if b.is_pressed() else 0.62))
		pts.append(pts[0])
		b.draw_polyline(pts, Color(UI.ACCENT, 0.9) if b.is_pressed() else Color(1, 1, 1, 0.2), 1.0)
		draw_coin(b, Vector2(22, s.y * 0.5 - 1.0), 12.0)
		var t := ServerApi.coins_text(Server.coins)
		HudDraw.text(b, RoomList.fit(t, s.x - 52.0, 22, "number"), Vector2(42, s.y * 0.5), 22, UI.TEXT if Server.coins >= 0 else UI.TEXT_DIM, 0, 0, "number")
		if waiting_code():
			HudDraw.disk(b, Vector2(s.x - 7.0, 12.0), 5.0, UI.ACCENT))
	for sig in ["button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	Server.coins_changed.connect(b.queue_redraw.unbind(1))
	Server.account_changed.connect(b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		open_page(lobby))
	return b


## Whether a recovery code waits on this phone to be written down (the pill's dot, the page's box).
static func waiting_code() -> bool:
	var cloud := Game.cloud
	return cloud != null and cloud.my_id != "" and ServerApi.kept_recovery(cloud.my_id) != ""


# ---------------------------------------------------------------- the COINS page

## The COINS page: the balances (COINS, BOUGHT COINS) and the newest changes, BUY COINS (LobbyBuy), the account
## (player ID, the recovery code, RESTORE COINS). Asks /v1/me (and /v1/status once) when it opens
## and follows what comes (Server.account_changed, coins_changed).
static func open_page(lobby: Lobby) -> void:
	var page := lobby.dialogs.open_page("COINS", false)
	var body := page.body as VBoxContainer
	var root := HBoxContainer.new()
	root.name = "CoinsPage"
	root.add_theme_constant_override("separation", 28)
	root.size_flags_vertical = Control.SIZE_EXPAND_FILL
	body.add_child(root)
	var left := VBoxContainer.new()
	left.name = "CoinsLeft"
	left.add_theme_constant_override("separation", 10)
	left.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	left.size_flags_stretch_ratio = 0.9
	root.add_child(left)
	var right := VBoxContainer.new()
	right.name = "CoinsRight"
	right.add_theme_constant_override("separation", 10)
	right.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	root.add_child(right)
	var follow := PageFollow.new()
	follow.name = "CoinsFollow"
	follow.lobby = lobby
	follow.left = left
	follow.right = right
	root.add_child(follow)
	follow.fill()
	Server.account_changed.connect(follow.later)
	Server.coins_changed.connect(follow.later.unbind(1))
	Server.fetch_status()
	Server.fetch_me()


## Keeps the COINS page's columns in step with the server's answers (built again, once a frame at
## most); it goes with the page.
class PageFollow extends Node:
	var lobby: Lobby
	var left: VBoxContainer
	var right: VBoxContainer
	var _asked := false

	func later() -> void:
		if not _asked:
			_asked = true
			fill.call_deferred()

	func fill() -> void:
		_asked = false
		if not is_inside_tree() or not is_instance_valid(left) or not is_instance_valid(right):
			return
		for col: VBoxContainer in [left, right]:
			for c in col.get_children():
				col.remove_child(c)
				c.queue_free()
		LobbyCoins._balance(left)
		LobbyCoins._ledger(left)
		LobbyCoins._packs(lobby, right)
		LobbyCoins._account(lobby, right)


static func _plate() -> PanelContainer:
	var p := PanelContainer.new()
	var st := UI.chamfer(UI.ROW, 8, 0, Color.TRANSPARENT, 16.0, ["br"])
	st.content_margin_top = 10
	st.content_margin_bottom = 10
	p.add_theme_stylebox_override("panel", st)
	return p


static func _balance(col: VBoxContainer) -> void:
	col.add_child(UI.section("BALANCE"))
	var p := _plate()
	p.name = "CoinsBalance"
	col.add_child(p)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 2)
	p.add_child(v)
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 14)
	v.add_child(h)
	h.add_child(coin_icon(52.0))
	var n := UI.label(ServerApi.coins_text(Server.coins), 46, UI.TEXT if Server.coins >= 0 else UI.TEXT_DIM, "number")
	n.name = "CoinsCount"
	n.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	h.add_child(n)
	var w := UI.label("COINS", 20, UI.TEXT_DIM, "heavy")
	w.vertical_alignment = VERTICAL_ALIGNMENT_BOTTOM
	w.size_flags_vertical = Control.SIZE_FILL
	h.add_child(w)
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(gap)
	var bought := UI.label(ServerApi.coins_text(Server.paid_coins if Server.coins >= 0 else -1), 34, UI.TEXT if Server.coins >= 0 else UI.TEXT_DIM, "number")
	bought.name = "CoinsBought"
	bought.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	h.add_child(bought)
	var bw := UI.label("BOUGHT\nCOINS", 15, UI.TEXT_DIM, "heavy")
	bw.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	bw.size_flags_vertical = Control.SIZE_FILL
	h.add_child(bw)
	var note := ""
	if Server.closed:
		note = "%s: THIS PHONE'S RECOVERY CODE WAS USED ON ANOTHER PHONE, SO ITS COINS ARE THERE NOW" % ServerApi.err_text("closed")
	elif Server.coins < 0:
		note = "%s: YOUR COINS ARE KEPT ON THE GAME'S SERVER AND SHOW AGAIN ONCE IT ANSWERS" % ServerApi.NO_ANSWER
	elif Server.test_mode:
		note = "TEST SEASON: FREE DAILY COINS THE FIRST TIME YOU OPEN THE GAME EACH DAY" + (
			"  ·  +%d TODAY" % Server.daily if Server.daily > 0 else "")
	if note != "":
		var l := UI.label(note, 15, UI.ACCENT if Server.coins >= 0 else UI.TEXT_DIM, "bold")
		l.name = "CoinsDaily" if Server.coins >= 0 else "CoinsOffline"
		l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		v.add_child(l)
	var free := UI.label("COINS pay entry fees. BOUGHT COINS never pay an entry fee. No coin can be sold or cashed out.", 14, UI.TEXT_DIM, "semi")
	free.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	v.add_child(free)


static func _ledger(col: VBoxContainer) -> void:
	col.add_child(UI.section("RECENT COINS"))
	var sc := ScrollContainer.new()
	sc.name = "CoinsLedgerScroll"
	sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	sc.size_flags_vertical = Control.SIZE_EXPAND_FILL
	UI.style_scroll(sc)
	col.add_child(sc)
	var list := VBoxContainer.new()
	list.name = "CoinsLedger"
	list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	list.add_theme_constant_override("separation", 4)
	sc.add_child(list)
	UI.drag_scroll(sc, list)
	if Server.ledger.is_empty():
		var t := "LOADING..." if Server.ledger_ms < 0 and Server.coins >= 0 else ("NO COIN CHANGES YET" if Server.ledger_ms >= 0 else "--")
		var l := UI.label(t, 17, UI.TEXT_DIM, "bold")
		l.name = "CoinsLedgerEmpty"
		list.add_child(l)
		return
	for i in Server.ledger.size():
		list.add_child(_ledger_row(Server.ledger[i] as Dictionary, i))


static func _ledger_row(e: Dictionary, i: int) -> Control:
	var p := PanelContainer.new()
	p.name = "CoinsRow_%d" % i
	var st := UI.chamfer(Color(0, 0, 0, 0.35), 5, 0, Color.TRANSPARENT, 12.0, ["br"])
	st.content_margin_top = 4
	st.content_margin_bottom = 4
	p.add_theme_stylebox_override("panel", st)
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 12)
	p.add_child(h)
	var what := UI.label(ServerApi.ledger_word(String(e.kind)), 17, UI.TEXT, "bold")
	what.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	UI.ellipsis(what)
	h.add_child(what)
	var when := UI.label(_date(int(e.at)), 14, UI.TEXT_DIM, "semi")
	when.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	when.size_flags_vertical = Control.SIZE_FILL
	h.add_child(when)
	var d := int(e.d)
	var amount := UI.label("%+d" % d, 19, UI.ACCENT if d > 0 else UI.TEXT, "number")
	amount.custom_minimum_size = Vector2(70, 0)
	amount.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	h.add_child(amount)
	var bal := UI.label(str(int(e.bal)), 15, UI.TEXT_DIM, "number")
	bal.custom_minimum_size = Vector2(64, 0)
	bal.horizontal_alignment = HORIZONTAL_ALIGNMENT_RIGHT
	bal.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	bal.size_flags_vertical = Control.SIZE_FILL
	h.add_child(bal)
	return p


## A coin change's day and time, short ("3 DEC 18:42"), from its unix ms.
static func _date(ms: int) -> String:
	if ms <= 0:
		return ""
	var d := Time.get_datetime_dict_from_unix_time(ms / 1000 + int(Time.get_time_zone_from_system().get("bias", 0)) * 60)
	var months := ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"]
	return "%d %s %02d:%02d" % [int(d.day), months[clampi(int(d.month) - 1, 0, 11)], int(d.hour), int(d.minute)]


## BUY COINS: the packs (ServerApi.PACKS), each a card to tap: a UPI order and its PAY page
## (LobbyBuy). CHECK LAST PAYMENT under them while today's last order is kept (one GET when tapped).
static func _packs(lobby: Lobby, col: VBoxContainer) -> void:
	col.add_child(UI.section("BUY COINS"))
	var row := HBoxContainer.new()
	row.name = "CoinsPacks"
	row.add_theme_constant_override("separation", 8)
	col.add_child(row)
	for k in ServerApi.PACKS.size():
		var pk: Dictionary = ServerApi.PACKS[k]
		var b := Button.new()
		b.name = "CoinsBuy_%s" % String(pk.id)
		b.custom_minimum_size = Vector2(0, 112)
		b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		b.focus_mode = Control.FOCUS_NONE
		b.disabled = Server.closed
		for st_name in ["normal", "hover", "pressed", "disabled", "focus"]:
			b.add_theme_stylebox_override(st_name, StyleBoxEmpty.new())
		row.add_child(b)
		b.draw.connect(func() -> void:
			var s := b.size
			var r := Rect2(Vector2.ZERO, s)
			var bg := Color(0.16, 0.12, 0.1, 0.95) if b.is_pressed() else Color(0.07, 0.06, 0.075, 0.9)
			var pts := UI.chamfer_points(r, 10.0, ["br"])
			b.draw_colored_polygon(pts, bg)
			pts.append(pts[0])
			b.draw_polyline(pts, Color(UI.ACCENT, 0.7) if b.is_pressed() else Color(1, 1, 1, 0.12), 1.0)
			var c := Vector2(s.x * 0.5, 26.0)
			for j in k + 1:
				draw_coin(b, c + Vector2((j - k * 0.5) * 13.0, -j * 2.0 + 2.0), 14.0)
			HudDraw.text(b, "%d COINS" % int(pk.coins), Vector2(s.x * 0.5, 62.0), 20, UI.TEXT, 1, 0, "heavy")
			HudDraw.text(b, "₹%d" % int(pk.inr), Vector2(s.x * 0.5, 92.0), 24, UI.ACCENT, 1, 0, "number"))
		for sig in ["button_down", "button_up"]:
			b.connect(sig, b.queue_redraw)
		b.pressed.connect(LobbyBuy.start.bind(lobby, String(pk.id)))
	var last := Server.last_order()
	if not last.is_empty():
		var check := UI.button("CHECK LAST PAYMENT  ·  %d COINS" % int(last.get("coins", 0)), 17, "dark", Vector2(0, UI.TOUCH_MIN))
		check.name = "CoinsCheckLast"
		col.add_child(check)
		var said := UI.label("", 15, UI.ACCENT, "bold")
		said.name = "CoinsCheckNote"
		said.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		col.add_child(said)
		check.pressed.connect(func() -> void:
			check.disabled = true
			said.text = "ASKING..."
			Server.buy_state(String(last.oid), func(ok: bool, state: String, err: String) -> void:
				if not is_instance_valid(said):
					return
				check.disabled = false
				said.text = check_text(ok, state, err, int(last.get("coins", 0)))))


## What CHECK LAST PAYMENT says of the last order's state.
static func check_text(ok: bool, state: String, err: String, n: int) -> String:
	if not ok:
		return ServerApi.buy_err_text(err if err != "" else "net")
	match state:
		"paid":
			return "PAYMENT RECEIVED: +%d COINS" % n
		"failed":
			return "PAYMENT FAILED"
		"expired":
			return "QR EXPIRED: NO PAYMENT CAME"
	return "NOT PAID YET"


## ACCOUNT: the player ID, the recovery code while it is kept here (I SAVED IT), RESTORE COINS.
static func _account(lobby: Lobby, col: VBoxContainer) -> void:
	col.add_child(UI.section("ACCOUNT"))
	var cloud := Game.cloud
	var id := cloud.my_id if cloud else ""
	var idrow := _plate()
	col.add_child(idrow)
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 14)
	idrow.add_child(h)
	var k := UI.label("PLAYER ID", 18, UI.TEXT_DIM, "bold")
	k.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	k.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(k)
	var v := UI.label(Cloud.friend_code(id) if id != "" else "--------", 24, UI.TEXT, "number")
	v.name = "CoinsPlayerId"
	h.add_child(v)
	var code := ServerApi.kept_recovery(id)
	if code != "":
		var box := PanelContainer.new()
		box.name = "CoinsRecovery"
		box.add_theme_stylebox_override("panel", UI.chamfer(Color(0.12, 0.09, 0.02, 0.92), 8, 2, UI.ACCENT, 14.0, ["br"]))
		col.add_child(box)
		var bv := VBoxContainer.new()
		bv.add_theme_constant_override("separation", 6)
		box.add_child(bv)
		var top := HBoxContainer.new()
		top.add_theme_constant_override("separation", 14)
		bv.add_child(top)
		var cv := VBoxContainer.new()
		cv.add_theme_constant_override("separation", 0)
		cv.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		top.add_child(cv)
		cv.add_child(UI.label("RECOVERY CODE", 15, UI.ACCENT, "heavy"))
		var cl := UI.label(code, 30, UI.TEXT, "number")
		cl.name = "CoinsRecoveryCode"
		cv.add_child(cl)
		var saved := UI.button("I SAVED IT", 18, "primary", Vector2(170, UI.TOUCH_MIN))
		saved.name = "CoinsSaved"
		saved.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		saved.pressed.connect(func() -> void:
			lobby.dialogs.confirm("SAVED YOUR CODE?", "The code is shown only here, once. Without it, coins cannot move to a new phone.",
				"I SAVED IT", func() -> void:
					ServerApi.drop_recovery()
					Server.account_changed.emit()
					open_page(lobby), open_page.bind(lobby)))
		top.add_child(saved)
		var why := UI.label("Write it down to keep your coins on a new phone: RESTORE COINS there takes it. It is never sent anywhere.", 14, UI.TEXT, "semi")
		why.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		bv.add_child(why)
	var rrow := HBoxContainer.new()
	rrow.add_theme_constant_override("separation", 14)
	col.add_child(rrow)
	var rl := UI.label("Coins on an old phone? Type its recovery code here.", 15, UI.TEXT_DIM, "semi")
	rl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	rl.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	rl.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	rrow.add_child(rl)
	var restore := UI.button("RESTORE COINS", 18, "light", Vector2(220, UI.TOUCH_MIN))
	restore.name = "CoinsRestore"
	restore.pressed.connect(func() -> void: restore_popup(lobby))
	rrow.add_child(restore)


## RESTORE COINS: the old phone's recovery code (ABCD-EFGH-JKLM), then /v1/recover: its coins move
## onto this account (the old one closes; a code works once). Nodes: RestoreCode, RestoreGo, RestoreNote.
static func restore_popup(lobby: Lobby) -> void:
	var v := lobby.dialogs.open_modal("RESTORE COINS", 680.0, true)
	lobby.dialogs.modal.set_meta("on_back", open_page.bind(lobby))
	var t := UI.label("Type the recovery code of your old phone: its coins move onto this phone, and the old account closes.", 18, UI.TEXT, "semi")
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(600, 0)
	v.add_child(t)
	var le := LineEdit.new()
	le.name = "RestoreCode"
	le.placeholder_text = "ABCD-EFGH-JKLM"
	le.max_length = 18
	le.custom_minimum_size = Vector2(0, UI.TOUCH_MIN)
	le.add_theme_font_override("font", UI.font("number"))
	le.add_theme_font_size_override("font_size", 24)
	le.add_theme_stylebox_override("normal", UI.box(Color(0, 0, 0, 0.5), 0, 0, Color.TRANSPARENT, 12.0))
	var fs := UI.box(Color(0, 0, 0, 0.5), 0, 0, Color.TRANSPARENT, 12.0)
	fs.border_width_bottom = 2
	fs.border_color = UI.ACCENT
	le.add_theme_stylebox_override("focus", fs)
	v.add_child(le)
	var note := UI.label("", 17, UI.ACCENT, "bold")
	note.name = "RestoreNote"
	note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	v.add_child(note)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	v.add_child(row)
	var cancel := UI.button("CANCEL", 20, "light", Vector2(190, UI.TOUCH_MIN))
	cancel.name = "ConfirmCancel"
	cancel.pressed.connect(lobby.dialogs.back)
	row.add_child(cancel)
	var go := UI.button("RESTORE", 22, "primary", Vector2(210, UI.TOUCH_MIN))
	go.name = "RestoreGo"
	row.add_child(go)
	var send := func() -> void:
		var code := ServerApi.clean_code(le.text)
		if code == "":
			note.text = "THE CODE HAS 12 LETTERS, LIKE ABCD-EFGH-JKLM"
			return
		go.disabled = true
		note.text = "RESTORING..."
		Server.recover(code, func(ok: bool, data: Dictionary, err: String) -> void:
			if not is_instance_valid(note):
				return
			go.disabled = false
			if ok:
				lobby.dialogs.notice("COINS RESTORED", "You have %d coins on this phone now." % int(data.get("coins", Server.coins)))
				return
			note.text = restore_error(err))
	go.pressed.connect(send)
	le.text_submitted.connect(func(_s: String) -> void: send.call())


## What RESTORE COINS says when the server did not move the coins: CODE NOT FOUND, THIS IS YOUR OWN
## CODE, the old account in a live challenge ("busy"), the server's own words, or no answer; any
## other answer: the code did not work.
static func restore_error(err: String) -> String:
	if err == "busy":
		return "THAT PHONE IS IN A PAID CHALLENGE: TRY AGAIN WHEN ITS MATCH IS OVER"
	if err == "net" or ServerApi.ERR_TEXT.has(err):
		return ServerApi.err_text(err)
	return "THAT CODE DID NOT WORK"


# ---------------------------------------------------------------- paid challenges

## The ENTRY FEE question's sentence.
static func fee_text(fee: int) -> String:
	return "ENTRY FEE %d COINS - the winners share the pool - refunded if the match does not start or no result is agreed" % fee


## Before a paid room is joined: its fee, what happens to it, the pool and this player's coins;
## CANCEL (also X, back: `back`) or JOIN (on_ok).
static func confirm_fee(lobby: Lobby, card: Dictionary, on_ok: Callable, back := Callable()) -> void:
	var fee := int(card.get("fee", 0))
	var v := lobby.dialogs.open_modal("PAID CHALLENGE", 700.0)
	lobby.dialogs.modal.name = "Modal"
	if back.is_valid():
		lobby.dialogs.modal.set_meta("on_back", back)
	lobby.dialogs.modal.set_meta("rooms_live", true)        # (the list behind it stays live)
	var head := coin_line("ENTRY FEE %d COINS" % fee, 26, UI.ACCENT, "FeeHead")
	v.add_child(head)
	var t := UI.label(fee_text(fee), 19, UI.TEXT, "semi")
	t.name = "FeeText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(620, 0)
	v.add_child(t)
	var line := "%s  ·  POOL UP TO %d COINS  ·  YOU HAVE %s COINS" % [String(card.get("name", "PAID ROOM")).to_upper(),
		ServerApi.pool(fee, int(card.get("size", 1))), ServerApi.coins_text(Server.coins)]
	var l := UI.label(line, 16, UI.TEXT_DIM, "bold")
	l.name = "FeeLine"
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.custom_minimum_size = Vector2(620, 0)
	v.add_child(l)
	v.add_child(UI.spacer(2))
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	v.add_child(row)
	var cancel := UI.button("CANCEL", 20, "light", Vector2(190, UI.TOUCH_MIN))
	cancel.name = "ConfirmCancel"
	cancel.pressed.connect(lobby.dialogs.back)
	row.add_child(cancel)
	var ok := UI.button("JOIN FOR %d" % fee, 22, "primary", Vector2(230, UI.TOUCH_MIN))
	ok.name = "ConfirmOk"
	ok.pressed.connect(func() -> void:
		lobby.dialogs.close_modal()
		on_ok.call())
	row.add_child(ok)


## Whether this phone is busy for an invite: in a room (hosting, joining or in one), a group, a
## search or a match (ServerApi.invite_shows' `busy`).
static func busy_for_invites(lobby: Lobby) -> bool:
	var cloud := Game.cloud
	if cloud == null:
		return true
	return cloud.room_code != "" or cloud.join_state != "" or cloud.in_room() or cloud.in_group() or cloud.in_session \
		or cloud.session_multi or lobby.search_kind() != "" or not Server.paid.is_empty() or lobby.start_btn.disabled


## Whether the lobby is bare: nothing open over it (no popup or page, panel, window or TEAM box).
static func lobby_bare(lobby: Lobby) -> bool:
	var m := lobby.dialogs.modal
	return (m == null or not is_instance_valid(m)) and lobby.dialogs.size_box == null and lobby._find_settings() == null \
		and lobby.profile_ui.layer == null and lobby.wardrobe == null


## Every frame (LobbyFriends.process): the next invite shows when the lobby is bare and this
## phone is free (one at a time: its popup is the open one meanwhile).
static func process(lf: LobbyFriends) -> void:
	if Server.invites.is_empty() or not lobby_bare(lf.lobby):
		return
	var card := Server.next_invite(busy_for_invites(lf.lobby))
	if not card.is_empty():
		show_invite(lf, card)


## A host's INVITE ALL ONLINE (PaidInvite): who invites, the room, its team size, ENTRY and POOL;
## JOIN (the fee asked first: LobbyFriends.join_invite), LATER (also X and back: it is not shown again) or
## MUTE (PAID CHALLENGE INVITES off: none shows any more; Settings > ONLINE turns them on again).
static func show_invite(lf: LobbyFriends, card: Dictionary) -> void:
	var lobby := lf.lobby
	Audio.play("ui_select", 0.0)
	Game.vibrate(120, "lobby")
	var v := lobby.dialogs.open_modal("PAID CHALLENGE INVITE", 700.0)
	v.name = "PaidInvite"
	var host := String(card.get("host_name", "")) if String(card.get("host_name", "")) != "" else "A PLAYER"
	var who := UI.label("%s invites every player online to a paid custom room" % host.to_upper(), 21, UI.TEXT, "bold")
	who.name = "InviteHost"
	who.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	who.custom_minimum_size = Vector2(620, 0)
	v.add_child(who)
	var grid := GridContainer.new()
	grid.columns = 2
	grid.add_theme_constant_override("h_separation", 24)
	grid.add_theme_constant_override("v_separation", 6)
	v.add_child(grid)
	var size := int(card.get("size", 1))
	var fee := int(card.get("fee", 0))
	var room := String(card.get("name", "")) if String(card.get("name", "")) != "" else "CUSTOM ROOM"
	for r: Array in [["ROOM", room.to_upper(), "InviteRoom"], ["TEAM SIZE", "%s (%d VS %d)" % [String(RoomList.SIZE_WORD.get(size, "SOLO")), size, size], "InviteSize"]]:
		grid.add_child(UI.label(String(r[0]), 17, UI.TEXT_DIM, "bold"))
		var val := UI.label(String(r[1]), 19, UI.TEXT, "heavy")
		val.name = String(r[2])
		UI.ellipsis(val)
		val.custom_minimum_size = Vector2(420, 0)
		grid.add_child(val)
	grid.add_child(UI.label("ENTRY", 17, UI.TEXT_DIM, "bold"))
	grid.add_child(coin_line("%d COINS" % fee, 19, UI.ACCENT, "InviteEntry"))
	grid.add_child(UI.label("POOL", 17, UI.TEXT_DIM, "bold"))
	grid.add_child(coin_line("%d COINS" % ServerApi.pool(fee, size), 19, UI.TEXT, "InvitePool"))
	v.add_child(UI.spacer(2))
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 12)
	v.add_child(row)
	var mute := UI.button("MUTE", 19, "dark", Vector2(150, UI.TOUCH_MIN))
	mute.name = "InviteMute"
	mute.pressed.connect(func() -> void:
		Game.settings.paid_invites = false
		Game.save_settings()
		lobby.dialogs.close_modal()
		LobbyNet.toast(lobby, "PAID CHALLENGE INVITES OFF", "SETTINGS, ONLINE TURNS THEM ON", func() -> void: pass))
	row.add_child(mute)
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	gap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	row.add_child(gap)
	var later := UI.button("LATER", 20, "light", Vector2(170, UI.TOUCH_MIN))
	later.name = "InviteLater"
	later.pressed.connect(lobby.dialogs.close_modal)
	row.add_child(later)
	var join := UI.button("JOIN", 22, "primary", Vector2(200, UI.TOUCH_MIN))
	join.name = "InviteJoin"
	join.pressed.connect(func() -> void:
		lobby.dialogs.close_modal()
		lf.join_invite(card))
	row.add_child(join)
