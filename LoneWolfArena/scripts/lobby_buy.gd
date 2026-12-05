class_name LobbyBuy
extends RefCounted
## BUY COINS (the COINS page's packs; design/SERVER.txt): a pack's tap makes a UPI order on the game's
## server (ServerApi.buy: CREATING ORDER... meanwhile), then the PAY WITH UPI page shows it:
## - the order's QR on a white square (padding round it, so a phone's camera can read it), the
##   price and coins under it, "Scan with any UPI app", the order ID in small text;
## - a countdown to the QR's end (red under RED_S), DOWNLOAD QR (a PNG of the white square into the
##   phone's Pictures/WolfArena), BACK and CANCEL (both only close the page: ask_leave);
## - GET /v1/buy/<oid> every ServerApi.BUY_POLL_S while the page is open, and BUY_LATE_S more after
##   the QR expired (a late payment still counts): paid -> PAYMENT RECEIVED (a tick, DONE); failed
##   -> PAYMENT FAILED; expired -> QR EXPIRED (each with TRY AGAIN: a new order of the same pack).
## The order is kept on this phone (ServerApi.keep_order) until it is finished: the COINS page and the
## app's start ask about it (ServerApi.check_orders), so paying and then leaving never loses coins.

const RED_S := 30
const QR_PX := 300.0                    # the QR's side on the page
const SAVE_DIR := "WolfArena"           # in the phone's Pictures folder
const LEAVE_TEXT := "If you already paid, your coins will still be added automatically."


## A pack's tap: CREATING ORDER... over the COINS page, then the PAY page (or why not; a maintenance
## or adding coins switched off: NOT AVAILABLE RIGHT NOW and why, LobbyCoins.closed_notice).
static func start(lobby: Lobby, pack_id: String) -> void:
	var p := Server.pack_of(pack_id)
	if p.is_empty():
		return
	Audio.play("ui_click", -4.0)
	var v := lobby.dialogs.open_modal("BUY COINS", 560.0)
	lobby.dialogs.modal.set_meta("on_back", LobbyCoins.open_page.bind(lobby))
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 16)
	v.add_child(row)
	row.add_child(spinner())
	var l := UI.label("CREATING ORDER...", 22, UI.TEXT, "heavy")
	l.name = "BuyWait"
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	l.size_flags_vertical = Control.SIZE_FILL
	row.add_child(l)
	var modal := lobby.dialogs.modal
	Server.buy(pack_id, func(ok: bool, order: Dictionary, err: String) -> void:
		if not is_instance_valid(lobby) or lobby.dialogs.modal != modal:
			return                       # (the player went back meanwhile: the order is the last one)
		if ok:
			open_pay(lobby, order)
		elif err in ["maintenance", "off"]:
			LobbyCoins.closed_notice(lobby, "buy", LobbyCoins.open_page.bind(lobby))     # (NOT AVAILABLE RIGHT NOW and why)
		else:
			l.text = ServerApi.buy_err_text(err)
			l.add_theme_color_override("font_color", UI.BAD)
			(row.get_child(0) as Control).visible = false)


## A small turning arc (CREATING ORDER...).
static func spinner(px := 40.0) -> Control:
	var c := Control.new()
	c.name = "Spinner"
	c.custom_minimum_size = Vector2(px, px)
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.draw.connect(func() -> void:
		var a := Time.get_ticks_msec() / 1000.0 * TAU
		c.draw_arc(c.size * 0.5, px * 0.4, a, a + PI * 1.4, 24, UI.ACCENT, 4.0, true))
	var t := Timer.new()
	t.wait_time = 1.0 / 30.0
	t.autostart = true
	t.timeout.connect(c.queue_redraw)
	c.add_child(t)
	return c


## The QR of an order as a texture (null when its SVG does not load).
static func qr_texture(svg_b64: String, side := QR_PX) -> Texture2D:
	if svg_b64 == "":
		return null
	var raw := Marshalls.base64_to_raw(svg_b64)
	var probe := Image.new()
	if raw.is_empty() or probe.load_svg_from_buffer(raw, 1.0) != OK or probe.get_width() <= 0:
		return null
	var img := Image.new()
	if img.load_svg_from_buffer(raw, clampf(side / float(probe.get_width()), 0.1, 16.0)) != OK:
		return null
	return ImageTexture.create_from_image(img)


## "mm:ss" of a number of seconds (never below 0).
static func clock(s: int) -> String:
	s = maxi(s, 0)
	return "%02d:%02d" % [s / 60, s % 60]


## The PAY WITH UPI page of `order` (ServerApi.clean_order). Built again by STAY and TRY AGAIN.
static func open_pay(lobby: Lobby, order: Dictionary) -> void:
	var page := lobby.dialogs.open_page("PAY WITH UPI", false)
	lobby.dialogs.modal.set_meta("on_back", ask_leave.bind(lobby, order))
	var body := page.body as VBoxContainer
	var root := HBoxContainer.new()
	root.name = "PayPage"
	root.alignment = BoxContainer.ALIGNMENT_CENTER
	root.add_theme_constant_override("separation", 40)
	root.size_flags_vertical = Control.SIZE_EXPAND_FILL
	body.add_child(root)
	# the white square: the QR and, under it, the price (DOWNLOAD QR saves exactly this square)
	var white := PanelContainer.new()
	white.name = "PayQrCard"
	var ws := UI.box(Color.WHITE, 10, 0, Color.TRANSPARENT, 18.0)
	white.add_theme_stylebox_override("panel", ws)
	white.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	root.add_child(white)
	var wv := VBoxContainer.new()
	wv.add_theme_constant_override("separation", 6)
	white.add_child(wv)
	var qr := TextureRect.new()
	qr.name = "PayQr"
	qr.custom_minimum_size = Vector2(QR_PX, QR_PX)
	qr.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	qr.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	qr.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	qr.texture = qr_texture(String(order.get("qr_svg", "")))
	wv.add_child(qr)
	if qr.texture == null:
		var none := UI.label("NO QR: TRY AGAIN", 18, UI.INK, "heavy")
		none.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		wv.add_child(none)
	var price := UI.label(price_line(order), 24, UI.INK, "heavy")
	price.name = "PayPrice"
	price.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	wv.add_child(price)
	# the right column: how, the time left, the buttons, the state
	var col := VBoxContainer.new()
	col.name = "PayInfo"
	col.add_theme_constant_override("separation", 10)
	col.custom_minimum_size = Vector2(470, 0)
	col.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	root.add_child(col)
	var how := UI.label("Scan with any UPI app (GPay, PhonePe, Paytm...)", 20, UI.TEXT, "semi")
	how.name = "PayHow"
	how.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	col.add_child(how)
	var oid := UI.label("ORDER %s" % String(order.get("oid", "")), 14, UI.TEXT_DIM, "semi")
	oid.name = "PayOrder"
	col.add_child(oid)
	var time_row := HBoxContainer.new()
	time_row.add_theme_constant_override("separation", 12)
	col.add_child(time_row)
	var tl := UI.label("QR VALID FOR", 18, UI.TEXT_DIM, "bold")
	tl.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	tl.size_flags_vertical = Control.SIZE_FILL
	time_row.add_child(tl)
	var left := UI.label(clock(int(order.get("ttl", 0))), 44, UI.TEXT, "number")
	left.name = "PayClock"
	time_row.add_child(left)
	var save := UI.button("DOWNLOAD QR", 20, "light", Vector2(0, UI.TOUCH_MIN))
	save.name = "PayDownload"
	save.disabled = qr.texture == null
	col.add_child(save)
	var row := HBoxContainer.new()
	row.name = "PayButtons"
	row.add_theme_constant_override("separation", 12)
	col.add_child(row)
	var back := UI.button("BACK", 20, "dark", Vector2(0, UI.TOUCH_MIN))
	back.name = "PayBack"
	back.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	back.pressed.connect(ask_leave.bind(lobby, order))
	row.add_child(back)
	var cancel := UI.button("CANCEL", 20, "dark", Vector2(0, UI.TOUCH_MIN))
	cancel.name = "PayCancel"
	cancel.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	cancel.pressed.connect(ask_leave.bind(lobby, order, true))
	row.add_child(cancel)
	var note := UI.label("WAITING FOR YOUR PAYMENT...", 17, UI.ACCENT, "bold")
	note.name = "PayNote"
	note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	col.add_child(note)
	save.pressed.connect(func() -> void:
		note.text = "QR SAVED TO GALLERY - open your UPI app > Scan > upload from gallery" if save_qr(white, order) \
			else "TAKE A SCREENSHOT INSTEAD")
	var watch := PayWatch.new()
	watch.name = "PayWatch"
	watch.lobby = lobby
	watch.order = order
	watch.clock_label = left
	watch.note = note
	watch.page = root
	root.add_child(watch)


## "₹100.00 · 100 COINS"
static func price_line(order: Dictionary) -> String:
	return "₹%s · %d COINS" % [String(order.get("inr", "")), int(order.get("coins", 0))]


## DOWNLOAD QR: the white square as a PNG in Pictures/WolfArena (false when it cannot be written:
## the page then says TAKE A SCREENSHOT INSTEAD).
static func save_qr(card: Control, order: Dictionary) -> bool:
	var vp := card.get_viewport()
	if vp == null:
		return false
	var shot := vp.get_texture().get_image() if vp.get_texture() else null
	if shot == null or shot.is_empty():
		return false
	var xf := card.get_global_transform_with_canvas()
	var r := Rect2i(Rect2(xf.origin, card.size * xf.get_scale()).intersection(Rect2(Vector2.ZERO, shot.get_size())))
	if r.size.x < 32 or r.size.y < 32:
		return false
	var dir := OS.get_system_dir(OS.SYSTEM_DIR_PICTURES)
	if dir == "":
		return false
	dir = dir.path_join(SAVE_DIR)
	if DirAccess.make_dir_recursive_absolute(dir) != OK and not DirAccess.dir_exists_absolute(dir):
		return false
	return shot.get_region(r).save_png(dir.path_join("WolfArena-%s.png" % String(order.get("oid", "QR")))) == OK


## BACK (the X, the phone's back, PayBack) and CANCEL (PayCancel) on the PAY page: they only close it,
## never the order (LEAVE_TEXT: a payment made still adds its coins: the server credits it by itself,
## and the COINS page and the app's start ask about every order not finished). STAY: the same page.
static func ask_leave(lobby: Lobby, order: Dictionary, cancel := false) -> void:
	lobby.dialogs.confirm("CANCEL PAYMENT?" if cancel else "LEAVE PAYMENT?", LEAVE_TEXT, "CANCEL PAYMENT" if cancel else "LEAVE",
		LobbyCoins.open_page.bind(lobby), open_pay.bind(lobby, order))
	var stay := lobby.dialogs.modal.find_child("ConfirmCancel", true, false) as Button
	if stay:
		stay.text = "STAY"


## The end of an order on its page: RECEIVED (a tick, DONE), FAILED or EXPIRED (TRY AGAIN).
static func show_end(lobby: Lobby, page: Control, order: Dictionary, state: String) -> void:
	if not is_instance_valid(page):
		return
	var host := page.get_parent() as VBoxContainer
	var old := host.find_child("PayEnd", true, false)
	if old:
		old.queue_free()
	page.visible = state != "paid"
	page.modulate.a = 0.35 if state == "expired" or state == "failed" else 1.0     # (that QR is no use any more)
	var panel := PanelContainer.new()
	panel.name = "PayEnd"
	panel.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	panel.size_flags_vertical = Control.SIZE_SHRINK_CENTER if state == "paid" else Control.SIZE_SHRINK_BEGIN
	panel.add_theme_stylebox_override("panel", UI.chamfer(UI.PANEL, 14, 2, UI.ACCENT if state == "paid" else UI.BAD, 26.0, ["tl", "br"]))
	host.add_child(panel)
	if state == "paid":
		host.move_child(panel, 0)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 12)
	v.alignment = BoxContainer.ALIGNMENT_CENTER
	panel.add_child(v)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_CENTER
	row.add_theme_constant_override("separation", 16)
	v.add_child(row)
	if state == "paid":
		row.add_child(tick())
	var words := {"paid": "PAYMENT RECEIVED  +%d COINS" % int(order.get("coins", 0)), "failed": "PAYMENT FAILED"}
	var t := UI.label(String(words.get(state, "QR EXPIRED")), 30 if state == "paid" else 24, UI.ACCENT if state == "paid" else UI.BAD, "heavy")
	t.name = "PayEndText"
	t.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	t.size_flags_vertical = Control.SIZE_FILL
	row.add_child(t)
	if state == "paid":
		var sub := UI.label("YOU HAVE %s COINS" % LobbyCoins.deposit_text(), 18, UI.TEXT_DIM, "bold")
		sub.name = "PayEndSub"
		sub.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		v.add_child(sub)
	var b := UI.button("DONE" if state == "paid" else "TRY AGAIN", 22, "primary", Vector2(240, UI.TOUCH_MIN))
	b.name = "PayDone" if state == "paid" else "PayAgain"
	b.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	v.add_child(b)
	if state == "paid":
		b.pressed.connect(LobbyCoins.open_page.bind(lobby))
		lobby.dialogs.modal.set_meta("on_back", LobbyCoins.open_page.bind(lobby))
	else:
		b.pressed.connect(start.bind(lobby, String(order.get("pack", ""))))


## A drawn tick in a gold ring (PAYMENT RECEIVED).
static func tick(px := 64.0) -> Control:
	var c := Control.new()
	c.name = "PayTick"
	c.custom_minimum_size = Vector2(px, px)
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.draw.connect(func() -> void:
		var m := c.size * 0.5
		c.draw_circle(m, px * 0.46, UI.ACCENT)
		c.draw_polyline(PackedVector2Array([m + Vector2(-px * 0.22, 0), m + Vector2(-px * 0.06, px * 0.16), m + Vector2(px * 0.24, -px * 0.17)]),
			UI.INK, px * 0.1, true))
	return c


## The PAY page's clock and its GET /v1/buy/<oid> every BUY_POLL_S (BUY_LATE_S more after the QR
## expired); it goes with the page.
class PayWatch extends Node:
	var lobby: Lobby
	var order: Dictionary
	var clock_label: Label
	var note: Label
	var page: Control
	var ended := ""                   # "paid", "failed", "expired" once shown
	var _poll := ServerApi.BUY_POLL_S
	var _asking := false

	func _process(delta: float) -> void:
		var left_ms := int(order.get("until_ms", 0)) - Time.get_ticks_msec()
		var left_s := ceili(left_ms / 1000.0)
		if is_instance_valid(clock_label):
			clock_label.text = LobbyBuy.clock(left_s)
			clock_label.add_theme_color_override("font_color", UI.BAD if left_s < LobbyBuy.RED_S else UI.TEXT)
		if ended == "" and left_ms <= 0:
			_end("expired")
		if ended == "paid" or ended == "failed" or left_ms < -int(ServerApi.BUY_LATE_S * 1000.0):
			return
		_poll -= delta
		if _poll <= 0.0 and not _asking:
			_poll = ServerApi.BUY_POLL_S
			_asking = true
			Server.buy_state(String(order.oid), func(ok: bool, state: String, _err: String) -> void:
				_asking = false
				if ok and is_inside_tree() and state in ["paid", "failed", "expired"]:
					_end(state))

	func _end(state: String) -> void:
		if ended == state or ended == "paid":
			return
		ended = state
		if state == "paid":
			Audio.play("ui_click", -2.0)
		LobbyBuy.show_end(lobby, page, order, state)
