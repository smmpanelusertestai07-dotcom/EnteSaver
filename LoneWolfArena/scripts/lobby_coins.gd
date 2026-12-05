class_name LobbyCoins
extends RefCounted
## The lobby's COINS (the game's server, scripts/server_api.gd: the autoload Server) and the paid
## custom challenges' popups, built through the lobby's popup frame (Lobby.dialogs):
##  * the COIN PILL in the top bar, right of the player card (pill: node CoinPill): our coin and the
##    count, "--" while the server cannot be reached; a yellow dot while a recovery code waits to be
##    written down; a "+" (ADD COINS). A tap opens the COINS page. Its coin shines now and then;
##    coins that arrive burst out of it (PillFx).
##  * the COINS page (open_page, node CoinsPage): the big balance, TRANSACTIONS (open_tx: the history
##    from GET /v1/tx), ADD COINS (a card per pack: LobbyBuy's UPI order), WITHDRAW (TEST MODE:
##    open_withdraw), the account (player ID, recovery code, RESTORE COINS); every
##    order made here and not finished is asked about when it opens (ServerApi.check_orders).
##  * NOT ENOUGH COINS (not_enough) with ADD COINS, before a paid room's JOIN or CREATE.
##  * the ENTRY FEE question before a paid room is joined (confirm_fee: FeeText, FeeLine,
##    ConfirmCancel, ConfirmOk).
##  * a host's INVITE ALL ONLINE (process / show_invite, node PaidInvite): host, room, team size,
##    ENTRY and POOL with JOIN / LATER / MUTE (MUTE: Settings > ONLINE > PAID CHALLENGE INVITES off).
##    One at a time, only over a bare lobby (nothing open over it), never in a room, a group, a search
##    or a match, never a blocked host's (ServerApi.next_invite).
## No coin is ever sold back for money: WITHDRAW is a TEST MODE request that is only recorded.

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

const SHINE_S := 4.5                 # the pill's coin catches a shine this often ..
const SHINE_LEN := 0.6               # .. for this long
const BURST_S := 1.1                 # coins that arrive: a small burst out of the pill
const GREEN := Color(0.38, 0.86, 0.44)


## The top bar's coin pill (CoinPill): the count from the server, live (Server.coins_changed), and a
## "+" at its right end: a tap opens the COINS page (ADD COINS). Its coin catches a soft shine every
## SHINE_S; coins that arrive (the count going up, a payment found paid: Server.coins_added) burst
## out of it with "+N" (PillFx), and a found payment also says "+N COINS ADDED".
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
		var t := "FULL" if Server.full else ServerApi.coins_text(Server.total_coins())
		HudDraw.text(b, RoomList.fit(t, s.x - 80.0, 22, "number"), Vector2(42, s.y * 0.5), 22, UI.TEXT if Server.coins >= 0 else UI.TEXT_DIM, 0, 0, "number")
		# the "+": ADD COINS
		var sq := Rect2(s.x - 32.0, s.y * 0.5 - 12.0, 24.0, 24.0)
		b.draw_rect(sq, UI.ACCENT)
		b.draw_rect(Rect2(sq.position + Vector2(0, 21), Vector2(24, 3)), UI.ACCENT_EDGE)
		b.draw_rect(Rect2(sq.get_center() + Vector2(-7, -2), Vector2(14, 4)), UI.INK)
		b.draw_rect(Rect2(sq.get_center() + Vector2(-2, -7), Vector2(4, 14)), UI.INK)
		if waiting_code():
			HudDraw.disk(b, Vector2(s.x - 7.0, 12.0), 5.0, UI.ACCENT))
	for sig in ["button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	Server.coins_changed.connect(b.queue_redraw.unbind(1))
	Server.account_changed.connect(b.queue_redraw)
	Server.full_changed.connect(b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		open_page(lobby))
	var fx := PillFx.new()
	fx.name = "CoinPillFx"
	fx.lobby = lobby
	fx.mouse_filter = Control.MOUSE_FILTER_IGNORE
	fx.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	b.add_child(fx)
	return b


## The coin pill's moving parts, drawn over it: the coin's shine and the burst of coins that arrive.
## Redrawn only while one runs.
static var full_told := false          # the SERVER IS FULL notice was shown this run
const FULL_NOTE := "This is a private test with 100 players max, and every spot is taken. Ask the owner for a spot.\n\nPRACTICE and PLAY WITHOUT INTERNET still work."


class PillFx extends Control:
	var lobby: Lobby
	var burst_t := -1.0              # seconds into the burst (-1: none)
	var burst_n := 0                 # the "+N" it shows
	var _last := -1
	var _shine_was := false

	func _ready() -> void:
		_last = Server.total_coins()
		Server.coins_changed.connect(_on_coins)
		Server.coins_added.connect(_on_added)
		Server.full_changed.connect(_on_full)
		_on_full.call_deferred()

	## The server holds all the accounts it takes (a new install's first hello refused): said once a
	## run, over the bare lobby (else the pill reads FULL and the COINS page says why).
	func _on_full() -> void:
		if not Server.full or LobbyCoins.full_told or not is_instance_valid(lobby) or not lobby.is_inside_tree():
			return
		if not LobbyCoins.lobby_bare(lobby):
			return
		LobbyCoins.full_told = true
		lobby.dialogs.notice("SERVER IS FULL", LobbyCoins.FULL_NOTE)

	## The count went up from a known one: coins arrived.
	func _on_coins(_n: int) -> void:
		var n := Server.total_coins()
		if _last >= 0 and n > _last:
			burst(n - _last)
		_last = n
		get_parent().queue_redraw()

	## A payment found paid (Server.check_orders): the burst and "+N COINS ADDED".
	func _on_added(n: int) -> void:
		burst(n)
		if is_instance_valid(lobby) and lobby.is_inside_tree():
			Audio.play("ui_select", -2.0)
			LobbyNet.toast(lobby, "+%d COINS ADDED" % n, "YOUR PAYMENT CAME THROUGH", func() -> void: LobbyCoins.open_page(lobby), "v_player")

	func burst(n: int) -> void:
		burst_t = 0.0
		burst_n = n

	func _process(delta: float) -> void:
		var shine := fmod(Time.get_ticks_msec() / 1000.0, LobbyCoins.SHINE_S) < LobbyCoins.SHINE_LEN
		if burst_t >= 0.0:
			burst_t += delta
			if burst_t > LobbyCoins.BURST_S:
				burst_t = -1.0
			queue_redraw()
		elif shine or _shine_was:
			queue_redraw()
		_shine_was = shine

	func _draw() -> void:
		var c := Vector2(22, size.y * 0.5 - 1.0)
		var st := fmod(Time.get_ticks_msec() / 1000.0, LobbyCoins.SHINE_S)
		if st < LobbyCoins.SHINE_LEN:
			LobbyCoins.draw_shine(self, c, 12.0, st / LobbyCoins.SHINE_LEN)
		if burst_t >= 0.0:
			LobbyCoins.draw_coin_burst(self, c, burst_t / LobbyCoins.BURST_S)
			var k := burst_t / LobbyCoins.BURST_S
			HudDraw.text(self, "+%d" % burst_n, Vector2(size.x * 0.5, size.y + 14.0 + 10.0 * k), 22,
				Color(LobbyCoins.GREEN, 1.0 - k * k), 1, 3, "number")


## A shine across our coin (radius r at c): a bright slanted band sweeping over it, k 0..1.
static func draw_shine(ci: CanvasItem, c: Vector2, r: float, k: float) -> void:
	var x := lerpf(-r * 1.6, r * 1.6, k)
	var a := sin(k * PI) * 0.75
	var band := PackedVector2Array([c + Vector2(x - r * 0.25, -r), c + Vector2(x + r * 0.2, -r), c + Vector2(x - r * 0.2, r), c + Vector2(x - r * 0.65, r)])
	var disc := PackedVector2Array()
	for i in 16:
		disc.append(c + Vector2.from_angle(TAU * i / 16.0) * r * 0.86)
	for poly: PackedVector2Array in Geometry2D.intersect_polygons(band, disc):
		ci.draw_colored_polygon(poly, Color(1, 1, 0.92, a))


## A small burst of coins out of `c` (k 0..1): they jump up and out, fall and fade.
static func draw_coin_burst(ci: CanvasItem, c: Vector2, k: float) -> void:
	if k < 0.0 or k > 1.0:
		return
	var t := k * BURST_S
	for i in 9:
		var ang := -PI * 0.5 + (float(i) / 8.0 - 0.5) * PI * 1.1
		var speed := 110.0 + 50.0 * fmod(i * 0.618, 1.0)
		var p := c + Vector2(cos(ang), sin(ang)) * speed * t + Vector2(0, 300.0 * t * t)
		var a := 1.0 - k * k
		ci.draw_set_transform(p, 0.0, Vector2(absf(cos(t * 10.0 + i)) * 0.8 + 0.2, 1.0))
		ci.draw_circle(Vector2.ZERO, 6.0, Color(UI.ACCENT_EDGE, a))
		ci.draw_circle(Vector2(-0.6, -0.6), 4.4, Color(UI.ACCENT, a))
	ci.draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)


## Whether a recovery code waits on this phone to be written down (the pill's dot, the page's box).
static func waiting_code() -> bool:
	var cloud := Game.cloud
	return cloud != null and cloud.my_id != "" and ServerApi.kept_recovery(cloud.my_id) != ""


# ---------------------------------------------------------------- the COINS page

static var check_note := ""          # what the payments' check said last (the page built again keeps it)


## The COINS page (CoinsPage, scrolling): the big BALANCE (our coin, every coin owned: CoinsCount,
## one balance, bought coins in it; a note while the server
## cannot be reached) with TRANSACTIONS (CoinsTx: the
## history page, open_tx); ADD COINS: a big card per pack (CoinsBuy_<pack id>: a pile of coins,
## "100 COINS", "₹10", BUY) that makes a UPI order (LobbyBuy); ACCOUNT (player ID, the recovery code,
## RESTORE COINS). Asks /v1/me when it opens, and the server about every order made here that is not
## finished (ServerApi.check_orders: CoinsCheckNote says how it went; one found paid bursts coins).
static func open_page(lobby: Lobby) -> void:
	var page := lobby.dialogs.open_page("COINS", false)
	var body := page.body as VBoxContainer
	var sc := ScrollContainer.new()
	sc.name = "CoinsScroll"
	sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	sc.size_flags_vertical = Control.SIZE_EXPAND_FILL
	UI.style_scroll(sc)
	body.add_child(sc)
	var root := VBoxContainer.new()
	root.name = "CoinsPage"
	root.add_theme_constant_override("separation", 12)
	root.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	sc.add_child(root)
	var follow := PageFollow.new()
	follow.name = "CoinsFollow"
	follow.lobby = lobby
	follow.col = root
	follow.scroll = sc
	body.add_child(follow)
	follow.fill()
	Server.account_changed.connect(follow.later)
	Server.coins_changed.connect(follow.later.unbind(1))
	Server.fetch_me()
	var open_n := Server.open_orders().size()
	if open_n > 0:
		check_note = "CHECKING %d UNFINISHED PAYMENT%s..." % [open_n, "" if open_n == 1 else "S"]
		Server.check_orders(func(paid_n: int) -> void:
			check_note = "PAYMENT FOUND: COINS ADDED" if paid_n > 0 else "NO NEW PAYMENT YET: IF YOU PAID, YOUR COINS COME AUTOMATICALLY"
			Server.account_changed.emit())
	else:
		check_note = ""


## Keeps the COINS page in step with the server's answers (built again, once a frame at most, its
## scroll kept); it goes with the page.
class PageFollow extends Node:
	var lobby: Lobby
	var col: VBoxContainer
	var scroll: ScrollContainer
	var _asked := false

	func later() -> void:
		if not _asked:
			_asked = true
			fill.call_deferred()

	func fill() -> void:
		_asked = false
		if not is_inside_tree() or not is_instance_valid(col):
			return
		var at := scroll.scroll_vertical if is_instance_valid(scroll) else 0
		for c in col.get_children():
			col.remove_child(c)
			c.queue_free()
		LobbyCoins._balance(lobby, col)
		LobbyCoins._packs(lobby, col)
		LobbyCoins._account(lobby, col)
		if at > 0 and is_instance_valid(scroll):
			(func() -> void:
				if is_instance_valid(scroll):
					scroll.scroll_vertical = at).call_deferred()


static func _plate() -> PanelContainer:
	var p := PanelContainer.new()
	var st := UI.chamfer(UI.ROW, 8, 0, Color.TRANSPARENT, 16.0, ["br"])
	st.content_margin_top = 10
	st.content_margin_bottom = 10
	p.add_theme_stylebox_override("panel", st)
	return p


## The balance row: the big count with our coin (a shine across it now and then; one balance, bought
## coins in it) and TRANSACTIONS at the right.
static func _balance(lobby: Lobby, col: VBoxContainer) -> void:
	var row := HBoxContainer.new()
	row.name = "CoinsTop"
	row.add_theme_constant_override("separation", 14)
	col.add_child(row)
	var p := PanelContainer.new()
	p.name = "CoinsBalance"
	p.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var st := UI.chamfer(Color(0.1, 0.075, 0.03, 0.92), 12, 2, Color(UI.ACCENT, 0.55), 18.0, ["br"])
	st.content_margin_top = 8
	st.content_margin_bottom = 8
	p.add_theme_stylebox_override("panel", st)
	row.add_child(p)
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 16)
	p.add_child(h)
	var coin := Control.new()
	coin.name = "CoinsBigCoin"
	coin.custom_minimum_size = Vector2(84, 84)
	coin.mouse_filter = Control.MOUSE_FILTER_IGNORE
	coin.draw.connect(func() -> void:
		var c := coin.size * 0.5
		draw_coin(coin, c, 36.0)
		var t := fmod(Time.get_ticks_msec() / 1000.0, SHINE_S)
		if t < SHINE_LEN:
			draw_shine(coin, c, 36.0, t / SHINE_LEN))
	PrizeBanner.glint_on(coin, 0.0, SHINE_S)      # (drawn again while the shine runs)
	h.add_child(coin)
	var nv := VBoxContainer.new()
	nv.add_theme_constant_override("separation", -6)
	nv.alignment = BoxContainer.ALIGNMENT_CENTER
	h.add_child(nv)
	nv.add_child(UI.label("COINS", 20, UI.ACCENT, "heavy"))
	var n := UI.label(ServerApi.coins_text(Server.total_coins()), 64, UI.TEXT if Server.coins >= 0 else UI.TEXT_DIM, "number")
	n.name = "CoinsCount"
	nv.add_child(n)
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	gap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	h.add_child(gap)
	var tx := Button.new()
	tx.name = "CoinsTx"
	tx.focus_mode = Control.FOCUS_NONE
	tx.custom_minimum_size = Vector2(250, 0)
	tx.size_flags_vertical = Control.SIZE_FILL
	for sn in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		tx.add_theme_stylebox_override(sn, StyleBoxEmpty.new())
	tx.draw.connect(func() -> void:
		var s := tx.size
		var pts := UI.chamfer_points(Rect2(Vector2.ZERO, s), 12.0, ["br"])
		tx.draw_colored_polygon(pts, Color(0.2, 0.19, 0.21, 0.95) if not tx.is_pressed() else Color(UI.ACCENT, 0.3))
		pts.append(pts[0])
		tx.draw_polyline(pts, Color(1, 1, 1, 0.25) if not tx.is_pressed() else UI.ACCENT, 1.5)
		# a receipt: a slip with lines and a torn foot
		var r := Rect2(Vector2(24, s.y * 0.5 - 22), Vector2(32, 42))
		var slip := PackedVector2Array([r.position, Vector2(r.end.x, r.position.y), Vector2(r.end.x, r.end.y)])
		for i in 4:
			slip.append(Vector2(r.end.x - (i + 0.5) * r.size.x / 4.0, r.end.y - (5.0 if i % 2 == 0 else 0.0)))
		slip.append(Vector2(r.position.x, r.end.y))
		tx.draw_colored_polygon(slip, UI.TEXT)
		for i in 4:
			tx.draw_rect(Rect2(r.position + Vector2(6, 8 + i * 7), Vector2(20 - (i % 2) * 6, 2.5)), UI.INK)
		HudDraw.text(tx, "TRANSACTIONS", Vector2(70, s.y * 0.5 - 10), 22, UI.TEXT, 0, 0, "heavy")
		HudDraw.text(tx, "COINS IN AND OUT", Vector2(70, s.y * 0.5 + 14), 14, UI.TEXT_DIM, 0, 0, "bold"))
	for sig in ["button_down", "button_up"]:
		tx.connect(sig, tx.queue_redraw)
	tx.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		open_tx(lobby))
	row.add_child(tx)
	var note := ""
	if Server.full:
		note = ServerApi.SERVER_FULL_TEXT
	elif Server.account_blocked:
		note = "%s: ITS COINS AND ONLINE PLAY ARE OFF UNTIL IT IS UNBLOCKED" % ServerApi.err_text("blocked")
	elif Server.closed:
		note = "%s: THIS PHONE'S RECOVERY CODE WAS USED ON ANOTHER PHONE, SO ITS COINS ARE THERE NOW" % ServerApi.err_text("closed")
	elif Server.coins < 0:
		note = "%s: YOUR COINS ARE KEPT ON THE GAME'S SERVER AND SHOW AGAIN ONCE IT ANSWERS" % ServerApi.NO_ANSWER
	if note != "":
		var l := UI.label(note, 15, UI.TEXT_DIM, "bold")
		l.name = "CoinsOffline"
		l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		col.add_child(l)


## A pile of our coins for pack `k` (0 the smallest .. 3), its foot centred on `c`: stacks that grow
## with the pack, a few coins lying in front.
static func draw_pile(ci: CanvasItem, c: Vector2, k: int, r := 15.0) -> void:
	var stacks: Array = [[2], [3, 4], [3, 5, 4], [4, 6, 7, 5]][clampi(k, 0, 3)]
	var w := r * 1.7
	var x0 := c.x - (stacks.size() - 1) * w * 0.5
	for i in stacks.size():
		var n := int(stacks[i])
		var x := x0 + i * w
		for j in n:
			var y := c.y - r * 0.5 - j * r * 0.42
			ci.draw_set_transform(Vector2(x, y), 0.0, Vector2(1.0, 0.42))
			ci.draw_circle(Vector2(0, r * 0.32 / 0.42), r, COIN_DARK)
			ci.draw_circle(Vector2.ZERO, r, UI.ACCENT_EDGE)
			ci.draw_circle(Vector2.ZERO, r * 0.82, UI.ACCENT)
			ci.draw_arc(Vector2.ZERO, r * 0.58, 0.0, TAU, 20, UI.ACCENT_EDGE, 1.2)
			ci.draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
	if k >= 1:
		draw_coin(ci, Vector2(c.x + (stacks.size() * w * 0.5) + r * 0.2, c.y - r * 0.9), r * 0.8)
	if k >= 2:
		draw_coin(ci, Vector2(c.x - (stacks.size() * w * 0.5) - r * 0.1, c.y - r * 0.75), r * 0.7)


## ADD COINS: a big card per pack (ServerApi.PACKS): a pile of coins, "100 COINS", the price, BUY.
## A tap makes a UPI order and its PAY page (LobbyBuy). Under them what the payments' check said.
static func _packs(lobby: Lobby, col: VBoxContainer) -> void:
	var head := HBoxContainer.new()
	head.add_theme_constant_override("separation", 12)
	col.add_child(head)
	var sec := UI.section("ADD COINS")
	sec.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.add_child(sec)
	var wd := UI.button("WITHDRAW", 22, "light", Vector2(240, UI.TOUCH_MIN))
	wd.name = "CoinsWithdraw"
	wd.disabled = Server.closed or Server.full
	wd.pressed.connect(func() -> void: open_withdraw(lobby))
	head.add_child(wd)
	var row := HBoxContainer.new()
	row.name = "CoinsPacks"
	row.add_theme_constant_override("separation", 12)
	col.add_child(row)
	for k in ServerApi.PACKS.size():
		var pk: Dictionary = ServerApi.PACKS[k]
		var b := Button.new()
		b.name = "CoinsBuy_%s" % String(pk.id)
		b.custom_minimum_size = Vector2(0, 236)
		b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		b.focus_mode = Control.FOCUS_NONE
		b.disabled = Server.closed or Server.full
		for st_name in ["normal", "hover", "pressed", "disabled", "focus"]:
			b.add_theme_stylebox_override(st_name, StyleBoxEmpty.new())
		row.add_child(b)
		b.draw.connect(func() -> void:
			var s := b.size
			var r := Rect2(Vector2.ZERO, s)
			var pts := UI.chamfer_points(r, 14.0, ["br"])
			var top := Color(0.2, 0.14, 0.05, 0.96) if not b.is_pressed() else Color(0.32, 0.22, 0.06, 0.98)
			b.draw_colored_polygon(pts, top)
			b.draw_texture_rect(UI.radial_glow(Color(1.0, 0.78, 0.2, 0.28)), Rect2(s.x * 0.5 - 90, -30, 180, 150), false)
			pts.append(pts[0])
			b.draw_polyline(pts, UI.ACCENT if b.is_pressed() else Color(UI.ACCENT, 0.45), 1.5)
			draw_pile(b, Vector2(s.x * 0.5, 96.0), k)
			HudDraw.text(b, "%d COINS" % int(pk.coins), Vector2(s.x * 0.5, 124.0), 26, UI.TEXT, 1, 0, "heavy")
			HudDraw.text(b, "₹%d" % int(pk.inr), Vector2(s.x * 0.5, 158.0), 30, UI.ACCENT, 1, 0, "number")
			var buy := Rect2(12, s.y - 60, s.x - 24, 48)
			b.draw_rect(buy, UI.ACCENT.darkened(0.15) if b.is_pressed() else UI.ACCENT)
			b.draw_rect(Rect2(buy.position.x, buy.end.y - 3, buy.size.x, 3), UI.ACCENT_EDGE)
			HudDraw.text(b, "BUY", buy.get_center(), 24, UI.INK, 1, 0, "heavy"))
		for sig in ["button_down", "button_up"]:
			b.connect(sig, b.queue_redraw)
		b.pressed.connect(LobbyBuy.start.bind(lobby, String(pk.id)))
	var said := UI.label(check_note if check_note != "" else "PAY WITH ANY UPI APP. COINS CANNOT BE SOLD OR CASHED OUT.", 15,
		UI.ACCENT if check_note != "" else UI.TEXT_DIM, "bold")
	said.name = "CoinsCheckNote"
	said.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	col.add_child(said)


# ---------------------------------------------------------------- TRANSACTIONS

static var tx_filter := "all"
const TX_CHIPS := [["all", "ALL"], ["added", "ADDED"], ["matches", "MATCHES"], ["withdrawals", "WITHDRAWALS"]]


## TRANSACTIONS (TxPage): the chips ALL / ADDED (coins bought) / MATCHES (entry fees, prizes, refunds)
## (TxFilter_<all|added|matches>) and the list (TxList: TxRow_<n>, newest first): each a big +/-
## amount with our coin (green in, red out; grey for a payment that brought nothing), the server's
## reason, the day and time in IST, and for a payment its ORDER ID, UTR, the rupees and a status
## pill (PAID, PENDING, FAILED, EXPIRED). From GET /v1/tx (ServerApi.fetch_tx) and the orders made
## on this phone; no answer: SERVER NOT REACHABLE (TxError). Back: the COINS page.
static func open_tx(lobby: Lobby) -> void:
	var page := lobby.dialogs.open_page("TRANSACTIONS", false)
	lobby.dialogs.modal.set_meta("on_back", open_page.bind(lobby))
	var body := page.body as VBoxContainer
	var root := VBoxContainer.new()
	root.name = "TxPage"
	root.add_theme_constant_override("separation", 10)
	root.size_flags_vertical = Control.SIZE_EXPAND_FILL
	body.add_child(root)
	var chips := HBoxContainer.new()
	chips.name = "TxChips"
	chips.add_theme_constant_override("separation", 10)
	root.add_child(chips)
	var follow := TxFollow.new()
	follow.name = "TxFollow"
	for c: Array in TX_CHIPS:
		var key := String(c[0])
		var b := chip(String(c[1]), tx_filter == key)
		b.name = "TxFilter_" + key
		b.pressed.connect(func() -> void:
			tx_filter = key
			for o in chips.get_children():
				if o is Button:
					o.set_meta("on", String(o.name) == "TxFilter_" + key)
					(o as Button).queue_redraw()
			follow.fill())
		chips.add_child(b)
	var gap := Control.new()
	gap.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	gap.mouse_filter = Control.MOUSE_FILTER_IGNORE
	chips.add_child(gap)
	var bal := coin_line(ServerApi.coins_text(Server.total_coins()), 24, UI.TEXT, "TxBalance")
	chips.add_child(bal)
	var sc := ScrollContainer.new()
	sc.name = "TxScroll"
	sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	sc.size_flags_vertical = Control.SIZE_EXPAND_FILL
	UI.style_scroll(sc)
	root.add_child(sc)
	var list := VBoxContainer.new()
	list.name = "TxList"
	list.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	list.add_theme_constant_override("separation", 6)
	sc.add_child(list)
	follow.list = list
	follow.scroll = sc
	follow.balance = bal
	root.add_child(follow)
	follow.fill()
	Server.account_changed.connect(follow.later)
	Server.fetch_tx()


## A filter chip: a rounded tag, yellow when picked (meta "on").
static func chip(text: String, on: bool) -> Button:
	var b := Button.new()
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(maxf(HudDraw.text_width(text, 20, "heavy") + 48.0, 120.0), UI.TOUCH_MIN)
	b.set_meta("on", on)
	for sn in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(sn, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var r := Rect2(Vector2(0, 6), b.size - Vector2(0, 12))
		var lit := bool(b.get_meta("on", false))
		var sb := UI.box(UI.ACCENT if lit else Color(1, 1, 1, 0.08), int(r.size.y * 0.5), 0 if lit else 1, Color(1, 1, 1, 0.3), 0.0)
		b.draw_style_box(sb, r)
		HudDraw.text(b, text, r.get_center(), 20, UI.INK if lit else UI.TEXT, 1, 0, "heavy"))
	b.pressed.connect(func() -> void: Audio.play("ui_select", -6.0))
	return b


## Keeps the TRANSACTIONS list in step with GET /v1/tx and the filter (built again once a frame at most).
class TxFollow extends Node:
	var list: VBoxContainer
	var scroll: ScrollContainer
	var balance: Control
	var _asked := false

	func later() -> void:
		if not _asked:
			_asked = true
			fill.call_deferred()

	func fill() -> void:
		_asked = false
		if not is_inside_tree() or not is_instance_valid(list):
			return
		if is_instance_valid(balance):
			(balance.get_node("Text") as Label).text = ServerApi.coins_text(Server.total_coins())
		for c in list.get_children():
			list.remove_child(c)
			c.queue_free()
		if Server.tx_err != "":
			var e := UI.empty_state(ServerApi.err_text(Server.tx_err))
			e.name = "TxError"
			e.custom_minimum_size.y = 180 if not Server.tx.is_empty() else 320
			list.add_child(e)
		var items := ServerApi.tx_filter(Server.tx, LobbyCoins.tx_filter)
		if items.is_empty() and Server.tx_err == "":
			var e := UI.empty_state("LOADING..." if Server.tx_ms < 0 else "NO TRANSACTIONS YET")
			e.name = "TxEmpty"
			e.custom_minimum_size.y = 320
			list.add_child(e)
		for i in items.size():
			list.add_child(LobbyCoins.tx_row(items[i] as Dictionary, i))
		UI.drag_scroll(scroll, list)


## One TRANSACTIONS row (TxRow_<n>, meta "tx": the item).
static func tx_row(e: Dictionary, i: int) -> Control:
	var p := PanelContainer.new()
	p.name = "TxRow_%d" % i
	p.set_meta("tx", e)
	var st := UI.chamfer(Color(0.08, 0.07, 0.085, 0.9), 8, 0, Color.TRANSPARENT, 16.0, ["br"])
	st.content_margin_top = 8
	st.content_margin_bottom = 8
	p.add_theme_stylebox_override("panel", st)
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 16)
	p.add_child(h)
	var d := int(e.get("d", 0))
	var state := String(e.get("state", ""))
	var credited := state == "" or state == "paid"
	var col := GREEN if d > 0 else (UI.BAD.lightened(0.15) if d < 0 else UI.TEXT_DIM)
	if not credited:
		col = UI.TEXT_DIM
	var amt := HBoxContainer.new()
	amt.add_theme_constant_override("separation", 8)
	amt.custom_minimum_size = Vector2(170, 0)
	amt.alignment = BoxContainer.ALIGNMENT_END
	h.add_child(amt)
	var al := UI.label("%+d" % d if d != 0 else "0", 34, col, "number")
	al.name = "TxAmount"
	al.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	al.size_flags_vertical = Control.SIZE_FILL
	amt.add_child(al)
	amt.add_child(coin_icon(30.0))
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 0)
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(v)
	var what := UI.label(ServerApi.tx_reason(e), 20, UI.TEXT, "heavy")
	what.name = "TxReason"
	UI.ellipsis(what)
	v.add_child(what)
	var when := UI.label(ServerApi.ist_text(int(e.get("at", 0))), 15, UI.TEXT_DIM, "bold")
	when.name = "TxWhen"
	v.add_child(when)
	var o: Dictionary = e.get("order", {}) if e.get("order") is Dictionary else {}
	if not o.is_empty():
		var parts := PackedStringArray(["ORDER ID %s" % String(o.get("oid", ""))])
		if String(o.get("utr", "")) != "":
			parts.append("UTR %s" % String(o.utr))
		if String(o.get("inr", "")) != "":
			parts.append(String(o.inr))
		var ol := UI.label("  ·  ".join(parts), 14, UI.TEXT, "semi")
		ol.name = "TxOrder"
		UI.ellipsis(ol)
		v.add_child(ol)
	if String(e.get("kind", "")) == "buy":
		h.add_child(status_pill(ServerApi.tx_status(state if state != "" else "paid")))
	return p


## A payment's status pill (TxStatus): PAID green, PENDING yellow, FAILED / EXPIRED red.
static func status_pill(text: String) -> Control:
	var c := Control.new()
	c.name = "TxStatus"
	c.custom_minimum_size = Vector2(124, 36)
	c.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.set_meta("text", text)
	var col: Color = {"PAID": GREEN, "PENDING": UI.ACCENT}.get(text, UI.BAD)
	c.draw.connect(func() -> void:
		var r := Rect2(Vector2.ZERO, c.size)
		c.draw_style_box(UI.box(Color(col, 0.18), 18, 2, col, 0.0), r)
		HudDraw.text(c, text, r.get_center(), 16, col.lightened(0.2), 1, 0, "heavy"))
	return c


# ---------------------------------------------------------------- WITHDRAW

## A text box of the COINS pages (the UPI ID): typed on a phone through KeyboardLift's bar.
static func coin_field(placeholder: String, max_len: int) -> LineEdit:
	var le := LineEdit.new()
	le.placeholder_text = placeholder
	le.max_length = max_len
	le.custom_minimum_size = Vector2(0, UI.TOUCH_MIN)
	le.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	le.virtual_keyboard_enabled = true
	le.add_theme_font_override("font", UI.font("bold"))
	le.add_theme_font_size_override("font_size", 22)
	le.add_theme_stylebox_override("normal", UI.chamfer(Color(0, 0, 0, 0.5), 8, 1, Color(1, 1, 1, 0.25), 14.0, ["br"]))
	le.add_theme_stylebox_override("focus", UI.chamfer(Color(0, 0, 0, 0.5), 8, 2, UI.ACCENT, 14.0, ["br"]))
	le.add_theme_color_override("caret_color", UI.ACCENT)
	return le


## WITHDRAW (TEST MODE; WithdrawPage): the yellow TEST MODE banner (WithdrawBanner), the UPI ID
## (WithdrawUpi, checked like name@bank), the amount (WithdrawAmount_<50|100>, coins), WITHDRAW
## (WithdrawGo: a confirm, then POST /v1/withdraw), the note (WithdrawNote: why not). Done: the
## request's panel (WithdrawDone: its ID, the coins, the UPI ID, "TEST MODE - no money sent").
## Only coins are shown, never money.
static var withdraw_amount := 50


static func open_withdraw(lobby: Lobby, upi := "") -> void:
	var page := lobby.dialogs.open_page("WITHDRAW", false)
	lobby.dialogs.modal.set_meta("on_back", open_page.bind(lobby))
	var body := page.body as VBoxContainer
	var root := VBoxContainer.new()
	root.name = "WithdrawPage"
	root.add_theme_constant_override("separation", 14)
	root.size_flags_vertical = Control.SIZE_EXPAND_FILL
	body.add_child(root)
	root.add_child(test_banner())
	var top := HBoxContainer.new()
	top.add_theme_constant_override("separation", 16)
	root.add_child(top)
	top.add_child(coin_line("YOU HAVE %s COINS" % ServerApi.coins_text(Server.total_coins()), 24, UI.TEXT, "WithdrawHave"))
	var form := VBoxContainer.new()
	form.name = "WithdrawForm"
	form.add_theme_constant_override("separation", 12)
	form.custom_minimum_size = Vector2(720, 0)
	form.size_flags_horizontal = Control.SIZE_SHRINK_BEGIN
	root.add_child(form)
	form.add_child(UI.section("UPI ID"))
	var le := coin_field("NAME@BANK", 60)
	le.name = "WithdrawUpi"
	le.text = upi
	le.set_meta("kb_action", "OK")
	form.add_child(le)
	form.add_child(UI.section("AMOUNT"))
	var chips := HBoxContainer.new()
	chips.add_theme_constant_override("separation", 12)
	form.add_child(chips)
	for n: int in ServerApi.WITHDRAW_AMOUNTS:
		var b := chip("%d COINS" % n, withdraw_amount == n)
		b.name = "WithdrawAmount_%d" % n
		b.custom_minimum_size.x = 180
		b.pressed.connect(func() -> void:
			withdraw_amount = n
			for o in chips.get_children():
				o.set_meta("on", String(o.name) == "WithdrawAmount_%d" % n)
				(o as Control).queue_redraw())
		chips.add_child(b)
	var note := UI.label("", 18, UI.BAD.lightened(0.2), "bold")
	note.name = "WithdrawNote"
	note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	form.add_child(note)
	var go := UI.button("WITHDRAW", 24, "primary", Vector2(300, 64))
	go.name = "WithdrawGo"
	form.add_child(go)
	go.pressed.connect(func() -> void:
		var id := ServerApi.clean_upi(le.text)
		if id == "":
			note.text = ServerApi.withdraw_err("bad")
			return
		if short_of(withdraw_amount):
			note.text = ServerApi.withdraw_err("coins")
			return
		var amount := withdraw_amount
		lobby.dialogs.confirm("WITHDRAW %d COINS?" % amount, "A request to %s is recorded. TEST MODE: no money is sent." % id, "WITHDRAW",
			func() -> void: _send_withdraw(lobby, id, amount), open_withdraw.bind(lobby, id)))


static func _send_withdraw(lobby: Lobby, upi: String, amount: int) -> void:
	open_withdraw(lobby, upi)
	var m := lobby.dialogs.modal
	var note := m.find_child("WithdrawNote", true, false) as Label
	var go := m.find_child("WithdrawGo", true, false) as Button
	note.text = "SENDING..."
	note.add_theme_color_override("font_color", UI.ACCENT)
	go.disabled = true
	Server.withdraw(upi, amount, func(ok: bool, data: Dictionary, err: String) -> void:
		if not is_instance_valid(note):
			return
		go.disabled = false
		if not ok:
			note.text = ServerApi.withdraw_err(err)
			note.add_theme_color_override("font_color", UI.BAD.lightened(0.2))
			return
		withdraw_done(lobby, String(data.get("wid", "")), int(data.get("amount", amount)), upi))


## The request went: its panel over the WITHDRAW page.
static func withdraw_done(lobby: Lobby, wid: String, amount: int, upi: String) -> void:
	var page := lobby.dialogs.open_page("WITHDRAW", false)
	lobby.dialogs.modal.set_meta("on_back", open_page.bind(lobby))
	var body := page.body as VBoxContainer
	body.add_child(test_banner())
	var p := PanelContainer.new()
	p.name = "WithdrawDone"
	p.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	p.size_flags_vertical = Control.SIZE_EXPAND | Control.SIZE_SHRINK_CENTER
	p.add_theme_stylebox_override("panel", UI.chamfer(UI.PANEL, 14, 2, UI.ACCENT, 28.0, ["tl", "br"]))
	body.add_child(p)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 10)
	p.add_child(v)
	v.add_child(UI.label("REQUEST RECORDED", 30, UI.ACCENT, "heavy"))
	var grid := GridContainer.new()
	grid.columns = 2
	grid.add_theme_constant_override("h_separation", 24)
	grid.add_theme_constant_override("v_separation", 6)
	v.add_child(grid)
	for r: Array in [["REQUEST ID", wid if wid != "" else "-", "WithdrawId"], ["UPI ID", upi, "WithdrawTo"]]:
		grid.add_child(UI.label(String(r[0]), 17, UI.TEXT_DIM, "bold"))
		var val := UI.label(String(r[1]), 21, UI.TEXT, "number" if String(r[2]) == "WithdrawId" else "heavy")
		val.name = String(r[2])
		grid.add_child(val)
	grid.add_child(UI.label("AMOUNT", 17, UI.TEXT_DIM, "bold"))
	grid.add_child(coin_line("%d COINS" % amount, 21, UI.TEXT, "WithdrawCoins"))
	var t := UI.label("TEST MODE - no money sent", 20, UI.ACCENT, "heavy")
	t.name = "WithdrawTest"
	v.add_child(t)
	var done := UI.button("DONE", 22, "primary", Vector2(240, UI.TOUCH_MIN))
	done.name = "WithdrawOk"
	done.pressed.connect(open_page.bind(lobby))
	v.add_child(done)


## The yellow TEST MODE banner of WITHDRAW (WithdrawBanner).
static func test_banner() -> Control:
	var p := PanelContainer.new()
	p.name = "WithdrawBanner"
	p.add_theme_stylebox_override("panel", UI.chamfer(UI.ACCENT, 8, 0, Color.TRANSPARENT, 16.0, ["br"]))
	var l := UI.label("TEST MODE: requests are recorded, no money is sent", 20, UI.INK, "heavy")
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	p.add_child(l)
	return p


# ---------------------------------------------------------------- not enough coins

## NOT ENOUGH COINS (NoCoins): what this player has and what the room asks (`need`: 0 when not
## known), CANCEL (also X, back: `back`) and ADD COINS (NoCoinsAdd: the COINS page).
static func not_enough(lobby: Lobby, need := 0, back := Callable()) -> void:
	var v := lobby.dialogs.open_modal("NOT ENOUGH COINS", 640.0)
	v.name = "NoCoins"
	if back.is_valid():
		lobby.dialogs.modal.set_meta("on_back", back)
	var have := coin_line("YOU HAVE %s COINS" % ServerApi.coins_text(Server.total_coins()), 26, UI.TEXT, "NoCoinsHave")
	v.add_child(have)
	var t := UI.label("This room's entry fee is %d coins. Add coins with any UPI app, then join." % need if need > 0
		else "Add coins with any UPI app, then try again.", 19, UI.TEXT, "semi")
	t.name = "NoCoinsText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(560, 0)
	v.add_child(t)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	v.add_child(row)
	var cancel := UI.button("CANCEL", 20, "light", Vector2(190, UI.TOUCH_MIN))
	cancel.name = "ConfirmCancel"
	cancel.pressed.connect(lobby.dialogs.back)
	row.add_child(cancel)
	var add := UI.button("ADD COINS", 22, "primary", Vector2(230, UI.TOUCH_MIN))
	add.name = "NoCoinsAdd"
	add.pressed.connect(open_page.bind(lobby))
	row.add_child(add)


## Whether this player is known to have fewer coins than `fee` (an unknown count never stops it:
## the server says so then).
static func short_of(fee: int) -> bool:
	return Server.coins >= 0 and Server.total_coins() < fee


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
	if short_of(fee):
		not_enough(lobby, fee, back)
		return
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
		ServerApi.pool(fee, int(card.get("size", 1))), ServerApi.coins_text(Server.total_coins())]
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
