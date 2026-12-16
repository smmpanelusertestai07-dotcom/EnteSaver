class_name LobbyCoins
extends RefCounted
## The lobby's two wallets (the game's server, scripts/server_api.gd: the autoload Server) and the
## paid custom challenges' popups, built through the lobby's popup frame (Lobby.dialogs). The game's
## words for the wallets (the brief's contract F; the server keeps its own names): COINS are the
## DEPOSIT wallet (coins bought with UPI and bonuses, for entry fees: our gold coin, draw_coin) and
## DIAMONDS the WINNING wallet (paid match prizes, the only part that can be withdrawn: our blue gem,
## draw_gem, assets/ui/icons/gem*.png made by tools/media/make_gem.py); 1 coin = 1 diamond = ₹1.
##  * the WALLET BAR in the top bar, right of the player card (pill: WalletBar with CoinPill and
##    GemPill): each wallet's icon, its count ("--" while the server cannot be reached, FULL when it
##    holds no account for this phone) and a "+": the coins' opens the COINS page (ADD COINS), the
##    diamonds' the COINS page on the DIAMONDS side (WIN DIAMONDS IN PAID CUSTOM ROOMS). A yellow
##    dot on the coins while a recovery code waits to be written down. Each icon shines now and
##    then; coins and diamonds that arrive burst out of their own pill (PillFx).
##  * the COINS page (open_page, node CoinsPage): the two wallets big and side by side (COINS:
##    DEPOSIT, FOR ENTRY FEES, with ADD COINS; DIAMONDS: WINNING, YOU CAN WITHDRAW THESE, with
##    WITHDRAW) and their total, TRANSACTIONS (open_tx: the history from GET /v1/tx, which wallet
##    each row moved and a withdrawal's state), ADD COINS (a card per pack the server sells:
##    LobbyBuy's UPI order), WITHDRAW (open_withdraw: diamonds to a UPI ID, paid by hand by the
##    game's operator), the account (player ID, recovery code, RESTORE COINS); every order made here
##    and not finished is asked about when it opens (ServerApi.check_orders).
##  * NOT ENOUGH COINS (not_enough) with ADD COINS, before a paid room's JOIN or CREATE.
##  * the ENTRY FEE question before a paid room is joined (confirm_fee: FeeText, FeeLine,
##    ConfirmCancel, ConfirmOk).
##  * a host's INVITE ALL ONLINE (process / show_invite, node PaidInvite): host, room, team size,
##    ENTRY (coins) and the PRIZE POOL (diamonds) with JOIN / LATER / MUTE (MUTE: Settings > ONLINE >
##    PAID CHALLENGE INVITES off). One at a time, only over a bare lobby (nothing open over it), never
##    in a room, a group, a search or a match, never a blocked host's (ServerApi.next_invite), and
##    not while paid rooms are closed or the game needs an update.
##  * the WELCOME BONUS (show_bonus, node WelcomeBonus): a new account's bonus coins, said once over
##    a bare lobby when the ledger brings them (Server.bonus_due), never while a RESTORE COINS'
##    outcome is not known (it may give that bonus back: Server.restore_pending).
##  * COINS RESTORED (show_restored): what RESTORE COINS did, the welcome bonus it gave back too, in
##    the RESTORE popup's place, or over the bare lobby when that popup was gone by the answer.
##  * what the server's runtime settings close (Server.closed_why): the part's buttons stay where
##    they are and say NOT AVAILABLE RIGHT NOW with the reason (closed_strip, closed_notice), never
##    an error code; UPDATE NEEDED (update_panel) over the online parts when this version is too old
##    (PRACTICE and PLAY WITHOUT INTERNET go on); the lobby's one quiet line (notice_line: the
##    update, a maintenance or the owner's notice).

const PILL_W := 140.0
const PILL_GAP := 6.0
const BAR_X := 312.0                 # where the lobby puts the wallet bar (right of the player card)
const BAR_W := PILL_W * 2.0 + PILL_GAP
const NOTICE_W := 560.0              # the notice line's width at most (narrower while a top tab is shown)
const COIN_DARK := Color(0.45, 0.28, 0.0)
## Our gem's pictures (tools/media/make_gem.py) and how much of each the gem fills across (its
## scale times the girdle's width): gem.png for big uses (20 px radius and up), gem_small.png below.
const GEM_TEX := preload("res://assets/ui/icons/gem.png")
const GEM_SMALL_TEX := preload("res://assets/ui/icons/gem_small.png")
const GEM_BIG_FILL := 0.70 * 0.94
const GEM_SMALL_FILL := 0.94 * 0.94
const GEM_BLUE := Color(0.45, 0.82, 1.0)        # the DIAMONDS' words and numbers
const GEM_EDGE := Color(0.06, 0.33, 0.62)       # the gem "+" square's lower edge
const GEM_PLATE := Color(0.03, 0.08, 0.16, 0.94)
const COIN_PLATE := Color(0.1, 0.075, 0.03, 0.92)
## The lobby's START routes that play online (an old version: UPDATE NEEDED instead; Lobby._start).
const ONLINE_ROUTES := ["quick", "duel", "duel_invite", "team_search"]


## Our coin: a gold disc with a darker rim and an inner ring around a small fang mark, `r` its
## radius, centred on `c`.
static func draw_coin(ci: CanvasItem, c: Vector2, r: float) -> void:
	HudDraw.disk(ci, c + Vector2(0, r * 0.14), r, COIN_DARK)          # (its edge, seen under it)
	HudDraw.disk(ci, c, r, UI.ACCENT_EDGE)
	HudDraw.disk(ci, c, r * 0.84, UI.ACCENT)
	HudDraw.ring(ci, c, r * 0.6, UI.ACCENT_EDGE, maxf(1.5, r * 0.1))
	var k := r * 0.3
	ci.draw_colored_polygon(PackedVector2Array([c + Vector2(-k, -k * 0.75), c + Vector2(k, -k * 0.75), c + Vector2(0, k * 1.15)]), UI.ACCENT_EDGE)


## Our gem (a DIAMOND: the WINNING wallet) centred on `c`, `r` as draw_coin's: 2.2 r across (a
## little wider than the coin, for the same weight), 1.9 r high. The node that draws it should filter
## with mipmaps (gem_icon's, the pills' and the cards' do).
static func draw_gem(ci: CanvasItem, c: Vector2, r: float, alpha := 1.0) -> void:
	var big := r >= 20.0
	var fill := GEM_BIG_FILL if big else GEM_SMALL_FILL
	var side := 2.2 * r / fill
	var dy := side * 0.07 * (0.70 if big else 0.94)       # (the gem sits a little low in its picture)
	ci.draw_texture_rect(GEM_SMALL_TEX if not big else GEM_TEX, Rect2(c - Vector2(side * 0.5, side * 0.5 + dy), Vector2(side, side)),
		false, Color(1, 1, 1, alpha))


## Where the gem of draw_gem(c, r) catches the light: its table's top left corner.
static func gem_glint_at(c: Vector2, r: float) -> Vector2:
	return c + Vector2(-0.23, -0.36) * (2.2 * r / 0.94)


## A control that draws our coin, `px` square (a label's companion in a row).
static func coin_icon(px := 26.0) -> Control:
	var c := Control.new()
	c.custom_minimum_size = Vector2(px, px)
	c.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.draw.connect(func() -> void: draw_coin(c, c.size * 0.5 - Vector2(0, px * 0.05), px * 0.42))
	return c


## A control that draws our gem, `px` square.
static func gem_icon(px := 26.0) -> Control:
	var c := Control.new()
	c.custom_minimum_size = Vector2(px, px)
	c.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	c.draw.connect(func() -> void: draw_gem(c, c.size * 0.5, px * 0.42))
	return c


## A row of our coin and `text` (an amount: ENTRY 20, 100 COINS).
static func coin_line(text: String, size := 20, col := UI.TEXT, node_name := "") -> HBoxContainer:
	return wallet_line(text, size, col, node_name, false)


## A row of our gem and `text` (an amount of diamonds: PRIZE POOL 80, 100 DIAMONDS).
static func gem_line(text: String, size := 20, col := UI.TEXT, node_name := "") -> HBoxContainer:
	return wallet_line(text, size, col, node_name, true)


static func wallet_line(text: String, size: int, col: Color, node_name: String, gem: bool) -> HBoxContainer:
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 8)
	h.mouse_filter = Control.MOUSE_FILTER_IGNORE
	if node_name != "":
		h.name = node_name
	h.add_child(gem_icon(size + 6.0) if gem else coin_icon(size + 6.0))
	var l := UI.label(text, size, col, "heavy")
	l.name = "Text"
	l.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	h.add_child(l)
	return h


## What a wallet holds as the pages write it: "--" until the server said both.
static func deposit_text() -> String:
	return Server.wallet_text(Server.deposit_coins)


static func win_text() -> String:
	return Server.wallet_text(Server.win_coins)


# ---------------------------------------------------------------- the wallet bar

const SHINE_S := 4.5                 # a pill's icon catches a shine this often ..
const SHINE_LEN := 0.6               # .. for this long
const BURST_S := 1.1                 # coins or diamonds that arrive: a small burst out of their pill ..
const PLUS_FROM := 14.0              # .. its "+N" centred this far under the pill (or the notice strip) ..
const PLUS_FALL := 10.0              # .. sinking this much while it fades
const PLUS_HALF := 12.0              # half the "+N"'s height (22 px numbers)
const NOTICE_STRIP_Y := 2.0          # the notice line's dark strip in its 56 px button
const NOTICE_STRIP_H := 30.0
const GREEN := Color(0.38, 0.86, 0.44)


## The top bar's two wallets (WalletBar, BAR_W wide, placed by the lobby at BAR_X): COINS
## (CoinPill: the DEPOSIT wallet) and DIAMONDS (GemPill: the WINNING wallet) side by side.
static func pill(lobby: Lobby) -> Control:
	var bar := Control.new()
	bar.name = "WalletBar"
	bar.custom_minimum_size = Vector2(BAR_W, UI.TOUCH_MIN)
	bar.size = bar.custom_minimum_size
	bar.mouse_filter = Control.MOUSE_FILTER_IGNORE
	bar.add_child(wallet_pill(lobby, false))
	var gems := wallet_pill(lobby, true)
	gems.position = Vector2(PILL_W + PILL_GAP, 0)
	bar.add_child(gems)
	return bar


## One wallet's pill: its icon, its count from the server, live (Server.coins_changed), and a "+" at
## its right end. A tap opens the COINS page (the diamonds' on its DIAMONDS side). Its icon catches a
## soft shine every SHINE_S (the two take turns); what arrives (the count going up, a payment found
## paid: Server.coins_added) bursts out of it with "+N" (PillFx), and a found payment also says
## "+N COINS ADDED".
static func wallet_pill(lobby: Lobby, gem: bool) -> Button:
	var b := Button.new()
	b.name = "GemPill" if gem else "CoinPill"
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(PILL_W, UI.TOUCH_MIN)
	b.size = b.custom_minimum_size
	b.tooltip_text = "DIAMONDS" if gem else "COINS"
	b.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var s := b.size
		var plate := Rect2(0, 8, s.x, s.y - 16)
		var pts := UI.chamfer_points(plate, 8.0, ["br"])
		b.draw_colored_polygon(pts, Color(0, 0, 0, 0.82 if b.is_pressed() else 0.62))
		pts.append(pts[0])
		var lit := GEM_BLUE if gem else UI.ACCENT
		b.draw_polyline(pts, Color(lit, 0.9) if b.is_pressed() else Color(1, 1, 1, 0.2), 1.0)
		var ic := Vector2(21, s.y * 0.5 - 1.0)
		if gem:
			draw_gem(b, ic, 11.5)
		else:
			draw_coin(b, ic, 12.0)
		var t := "FULL" if Server.full else (win_text() if gem else deposit_text())
		var room := s.x - 72.0
		var fs := 22 if HudDraw.text_width(t, 22, "number") <= room else 17
		HudDraw.text(b, RoomList.fit(t, room, fs, "number"), Vector2(38, s.y * 0.5), fs,
			UI.TEXT if Server.wallets_known() else UI.TEXT_DIM, 0, 0, "number")
		# the "+"
		var sq := Rect2(s.x - 30.0, s.y * 0.5 - 11.0, 22.0, 22.0)
		b.draw_rect(sq, lit)
		b.draw_rect(Rect2(sq.position + Vector2(0, 19), Vector2(22, 3)), GEM_EDGE if gem else UI.ACCENT_EDGE)
		b.draw_rect(Rect2(sq.get_center() + Vector2(-6, -2), Vector2(12, 4)), UI.INK)
		b.draw_rect(Rect2(sq.get_center() + Vector2(-2, -6), Vector2(4, 12)), UI.INK)
		if not gem and waiting_code():
			HudDraw.disk(b, Vector2(s.x - 7.0, 12.0), 5.0, UI.ACCENT))
	for sig in ["button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	Server.coins_changed.connect(b.queue_redraw.unbind(1))
	Server.account_changed.connect(b.queue_redraw)
	Server.full_changed.connect(b.queue_redraw)
	b.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		open_page(lobby, "win" if gem else ""))
	var fx := PillFx.new()
	fx.name = "GemPillFx" if gem else "CoinPillFx"
	fx.lobby = lobby
	fx.gem = gem
	fx.mouse_filter = Control.MOUSE_FILTER_IGNORE
	fx.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	fx.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	b.add_child(fx)
	return b


static var full_told := false          # the SERVER IS FULL notice was shown this run


## The SERVER IS FULL notice's text, with the server's own limit.
static func full_note() -> String:
	return "This is a private test with %d players max, and every spot is taken. The game asks again the next time it starts.\n\nPRACTICE and PLAY WITHOUT INTERNET still work." \
		% int(Server.cfg.get("max_accounts", ServerApi.MAX_ACCOUNTS))


## A pill's moving parts, drawn over it: its icon's shine and the burst of what arrives (coins for
## the COINS pill, diamonds for the DIAMONDS one). Redrawn only while one runs.
class PillFx extends Control:
	var lobby: Lobby
	var gem := false                 # the DIAMONDS pill's (else the COINS pill's)
	var burst_t := -1.0              # seconds into the burst (-1: none)
	var burst_n := 0                 # the "+N" it shows ..
	var plus_drop := 0.0             # .. this much lower than under the pill: under the notice strip while it shows
	var _last := -1
	var _shine_was := false

	func _ready() -> void:
		_last = _count()
		Server.coins_changed.connect(_on_coins)
		if not gem:
			Server.coins_added.connect(_on_added)
			Server.full_changed.connect(_on_full)
			_on_full.call_deferred()

	## This pill's wallet (-1 until the server said both).
	func _count() -> int:
		if not Server.wallets_known():
			return -1
		return Server.win_coins if gem else Server.deposit_coins

	## The server holds all the accounts it takes (a new install's first hello refused): said once a
	## run, over the bare lobby (else the pills read FULL and the COINS page says why).
	func _on_full() -> void:
		if not Server.full or LobbyCoins.full_told or not is_instance_valid(lobby) or not lobby.is_inside_tree():
			return
		if not LobbyCoins.lobby_bare(lobby):
			return
		LobbyCoins.full_told = true
		lobby.dialogs.notice("SERVER IS FULL", LobbyCoins.full_note())

	## The wallet went up from a known count: coins (or diamonds) arrived.
	func _on_coins(_n: int) -> void:
		var n := _count()
		if _last >= 0 and n > _last:
			burst(n - _last)
		_last = n
		get_parent().queue_redraw()

	## A payment found paid (Server.check_orders): the burst and "+N COINS ADDED", over the bare
	## lobby under the wallets, the notice line and the "+N" (none of them covered), else (a page
	## open over them) where every toast goes.
	func _on_added(n: int) -> void:
		burst(n)
		if is_instance_valid(lobby) and lobby.is_inside_tree():
			Audio.play("ui_select", -2.0)
			var top := plus_bottom() + 8.0 if LobbyCoins.lobby_bare(lobby) else LobbyNet.TOAST_TOP
			LobbyNet.toast(lobby, "+%d COINS ADDED" % n, "YOUR PAYMENT CAME THROUGH", func() -> void: LobbyCoins.open_page(lobby), "v_player", top)

	func burst(n: int) -> void:
		burst_t = 0.0
		burst_n = n
		plus_drop = notice_drop()

	## How much lower than right under the pill the "+N" goes: under the lobby's notice strip while
	## the notice line shows (LobbyNotice, the wallet bar's neighbour), never over its words; 0 else.
	func notice_drop() -> float:
		var bar := get_parent().get_parent() as Control if get_parent() else null
		var line := bar.get_parent().get_node_or_null(^"LobbyNotice") as Control if bar and bar.get_parent() else null
		if line == null or not line.is_visible_in_tree():
			return 0.0
		var strip_end := line.global_position.y + LobbyCoins.NOTICE_STRIP_Y + LobbyCoins.NOTICE_STRIP_H
		return maxf(0.0, strip_end - (global_position.y + size.y) + LobbyCoins.PLUS_HALF - LobbyCoins.PLUS_FROM + 4.0)

	## The "+N"'s centre `k` (0..1) into the burst, in this pill's coordinates.
	func plus_y(k: float) -> float:
		return size.y + plus_drop + LobbyCoins.PLUS_FROM + LobbyCoins.PLUS_FALL * k

	## The lowest the "+N" goes, on the screen (a toast about it drops under this).
	func plus_bottom() -> float:
		return global_position.y + plus_y(1.0) + LobbyCoins.PLUS_HALF

	func _shine_t() -> float:
		return fmod(Time.get_ticks_msec() / 1000.0 + (LobbyCoins.SHINE_S * 0.5 if gem else 0.0), LobbyCoins.SHINE_S)

	func _process(delta: float) -> void:
		var shine := _shine_t() < LobbyCoins.SHINE_LEN
		if burst_t >= 0.0:
			burst_t += delta
			if burst_t > LobbyCoins.BURST_S:
				burst_t = -1.0
			queue_redraw()
		elif shine or _shine_was:
			queue_redraw()
		_shine_was = shine

	func _draw() -> void:
		var c := Vector2(21, size.y * 0.5 - 1.0)
		var st := _shine_t()
		if st < LobbyCoins.SHINE_LEN:
			if gem:
				LobbyCoins.draw_glint(self, LobbyCoins.gem_glint_at(c, 11.5), 9.0, st / LobbyCoins.SHINE_LEN)
			else:
				LobbyCoins.draw_shine(self, c, 12.0, st / LobbyCoins.SHINE_LEN)
		if burst_t >= 0.0:
			var k := burst_t / LobbyCoins.BURST_S
			if gem:
				LobbyCoins.draw_gem_burst(self, c, k)
			else:
				LobbyCoins.draw_coin_burst(self, c, k)
			HudDraw.text(self, "+%d" % burst_n, Vector2(size.x * 0.5, plus_y(k)), 22,
				Color(LobbyCoins.GEM_BLUE if gem else LobbyCoins.GREEN, 1.0 - k * k), 1, 3, "number")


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


## A four-point glint on our gem at `p`, arms up to `r` long, k 0..1 (it grows and fades).
static var glint_arm := PackedVector2Array([Vector2(0, -1), Vector2(0.16, 0), Vector2(0, 1), Vector2(-0.16, 0)])


static func draw_glint(ci: CanvasItem, p: Vector2, r: float, k: float) -> void:
	var a := sin(clampf(k, 0.0, 1.0) * PI)
	if a <= 0.02:
		return
	var col := Color(1, 1, 1, 0.95 * a)
	ci.draw_set_transform(p, 0.0, Vector2(r * a, r * a))
	ci.draw_colored_polygon(glint_arm, col)
	ci.draw_set_transform(p, PI * 0.5, Vector2(r * a, r * a))
	ci.draw_colored_polygon(glint_arm, col)
	ci.draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)
	ci.draw_circle(p, maxf(1.0, r * 0.14 * a), col)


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


## A small cut gem in unit size (the bursts' bits): its body, its crown and its bright middle.
static var mini_gem := PackedVector2Array([Vector2(-1, -0.3), Vector2(-0.5, -0.8), Vector2(0.5, -0.8), Vector2(1, -0.3), Vector2(0, 1)])
static var mini_crown := PackedVector2Array([Vector2(-1, -0.3), Vector2(-0.5, -0.8), Vector2(0.5, -0.8), Vector2(1, -0.3)])
static var mini_mid := PackedVector2Array([Vector2(-0.38, -0.3), Vector2(0.38, -0.3), Vector2(0, 1)])
const MINI_BODY_COL := Color(0.11, 0.57, 0.85)
const MINI_CROWN_COL := Color(0.62, 0.9, 1.0)
const MINI_MID_COL := Color(0.42, 0.8, 0.98)


## One small gem of the bursts at `p`, `r` its half width, turned by `spin` (0..1 squashes it).
static func draw_mini_gem(ci: CanvasItem, p: Vector2, r: float, spin: float, a: float) -> void:
	ci.draw_set_transform(p, 0.0, Vector2(r * spin, r))
	ci.draw_colored_polygon(mini_gem, Color(MINI_BODY_COL, a))
	ci.draw_colored_polygon(mini_crown, Color(MINI_CROWN_COL, a))
	ci.draw_colored_polygon(mini_mid, Color(MINI_MID_COL, a))
	ci.draw_set_transform(Vector2.ZERO, 0.0, Vector2.ONE)


## A small burst of diamonds out of `c` (k 0..1), as draw_coin_burst's coins.
static func draw_gem_burst(ci: CanvasItem, c: Vector2, k: float) -> void:
	if k < 0.0 or k > 1.0:
		return
	var t := k * BURST_S
	for i in 9:
		var ang := -PI * 0.5 + (float(i) / 8.0 - 0.5) * PI * 1.1
		var speed := 110.0 + 50.0 * fmod(i * 0.618, 1.0)
		var p := c + Vector2(cos(ang), sin(ang)) * speed * t + Vector2(0, 300.0 * t * t)
		draw_mini_gem(ci, p, 6.5, absf(cos(t * 9.0 + i)) * 0.7 + 0.3, 1.0 - k * k)


## Whether a recovery code waits on this phone to be written down (the pill's dot, the page's box).
static func waiting_code() -> bool:
	var cloud := Game.cloud
	return cloud != null and cloud.my_id != "" and ServerApi.kept_recovery(cloud.my_id) != ""


# ---------------------------------------------------------------- NOT AVAILABLE, UPDATE NEEDED, the notice

## A part the server closed (Server.closed_why: a maintenance, or the part switched off): a plate
## that says NOT AVAILABLE RIGHT NOW and why (`why`, the server's own text when it sent one).
static func closed_strip(why: String, node_name := "ClosedNote") -> PanelContainer:
	var p := PanelContainer.new()
	p.name = node_name
	p.mouse_filter = Control.MOUSE_FILTER_IGNORE
	p.add_theme_stylebox_override("panel", UI.chamfer(Color(0.15, 0.1, 0.02, 0.95), 8, 2, Color(UI.ACCENT, 0.85), 14.0, ["br"]))
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 14)
	h.mouse_filter = Control.MOUSE_FILTER_IGNORE
	p.add_child(h)
	h.add_child(mark_icon("closed", 40.0))
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 0)
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	v.mouse_filter = Control.MOUSE_FILTER_IGNORE
	h.add_child(v)
	v.add_child(UI.label(ServerApi.CLOSED_TEXT, 20, UI.ACCENT, "heavy"))
	var t := UI.label(why, 16, UI.TEXT, "semi")
	t.name = "ClosedWhy"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	v.add_child(t)
	return p


## A tap on a part the server closed: NOT AVAILABLE RIGHT NOW and why in a popup (ClosedNotice);
## OK, X and back go to `back` (the page it was on) when given.
static func closed_notice(lobby: Lobby, what: String, back := Callable()) -> void:
	var why := Server.closed_why(what)
	var v := lobby.dialogs.open_modal(ServerApi.CLOSED_TEXT, 680.0)
	v.name = "ClosedNotice"
	if back.is_valid():
		lobby.dialogs.modal.set_meta("on_back", back)
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 18)
	v.add_child(h)
	h.add_child(mark_icon("closed", 56.0))
	var t := UI.label(why if why != "" else ServerApi.MAINTENANCE_TEXT, 21, UI.TEXT, "semi")
	t.name = "NoticeText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(540, 0)
	t.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(t)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	v.add_child(row)
	var ok := UI.button("OK", 22, "primary", Vector2(190, UI.TOUCH_MIN))
	ok.name = "NoticeOk"
	ok.pressed.connect(lobby.dialogs.back)
	row.add_child(ok)


## UPDATE NEEDED (UpdateNeeded) over an online part (COINS, the CUSTOM ROOM page, online START) when
## the server asks for a newer version (Server.update_needed): what to do, that the coins and
## diamonds are safe, that PRACTICE and PLAY WITHOUT INTERNET still work; UPDATE (UpdateGo) opens the
## server's link when it sent one (an https address on the game's download site: ServerApi.clean_url),
## LATER closes.
static func update_panel(lobby: Lobby) -> void:
	var v := lobby.dialogs.open_modal(ServerApi.UPDATE_TITLE, 720.0)
	v.name = "UpdateNeeded"
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 20)
	v.add_child(h)
	h.add_child(mark_icon("update", 72.0))
	var tv := VBoxContainer.new()
	tv.add_theme_constant_override("separation", 8)
	tv.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(tv)
	var t := UI.label(ServerApi.UPDATE_TEXT, 20, UI.TEXT, "semi")
	t.name = "UpdateText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(560, 0)
	tv.add_child(t)
	var url := Server.update_url()
	var o := UI.label(ServerApi.UPDATE_OFFLINE if url != "" else "GET THE NEW VERSION WHERE YOU GOT THE GAME. " + ServerApi.UPDATE_OFFLINE,
		17, UI.TEXT_DIM, "bold")
	o.name = "UpdateOffline"
	o.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	o.custom_minimum_size = Vector2(560, 0)
	tv.add_child(o)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	v.add_child(row)
	var later := UI.button("LATER" if url != "" else "OK", 20, "light" if url != "" else "primary", Vector2(190, UI.TOUCH_MIN))
	later.name = "UpdateLater"
	later.pressed.connect(lobby.dialogs.close_modal)
	row.add_child(later)
	if url != "":
		var go := UI.button("UPDATE", 22, "primary", Vector2(230, UI.TOUCH_MIN))
		go.name = "UpdateGo"
		go.pressed.connect(func() -> void:
			var link := Server.update_url()
			if link != "":
				OS.shell_open(link))
		row.add_child(go)


## A round mark: "closed" (a "!" on yellow), "update" (an arrow down into a tray, on yellow),
## "notice" (an "i" on white), `px` square.
static func mark_icon(kind: String, px: float) -> Control:
	var c := Control.new()
	c.custom_minimum_size = Vector2(px, px)
	c.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.draw.connect(func() -> void: draw_mark(c, c.size * 0.5, px * 0.46, kind))
	return c


static func draw_mark(ci: CanvasItem, c: Vector2, r: float, kind: String) -> void:
	var col := UI.TEXT if kind == "notice" else UI.ACCENT
	HudDraw.disk(ci, c, r, col)
	HudDraw.ring(ci, c, r * 0.86, Color(UI.INK, 0.25), maxf(1.0, r * 0.06))
	var u := r / 10.0
	match kind:
		"update":
			ci.draw_rect(Rect2(c + Vector2(-1.4, -6.5) * u, Vector2(2.8, 7.5) * u), UI.INK)
			ci.draw_colored_polygon(PackedVector2Array([c + Vector2(-4.4, 0.0) * u, c + Vector2(4.4, 0.0) * u, c + Vector2(0, 4.6) * u]), UI.INK)
			ci.draw_rect(Rect2(c + Vector2(-5.5, 5.4) * u, Vector2(11.0, 1.8) * u), UI.INK)
		"notice":
			ci.draw_circle(c + Vector2(0, -4.6) * u, 1.5 * u, UI.INK)
			ci.draw_rect(Rect2(c + Vector2(-1.3, -1.8) * u, Vector2(2.6, 7.6) * u), UI.INK)
		_:
			ci.draw_rect(Rect2(c + Vector2(-1.4, -6.2) * u, Vector2(2.8, 8.0) * u), UI.INK)
			ci.draw_circle(c + Vector2(0, 4.6) * u, 1.6 * u, UI.INK)


## The lobby's one quiet line under the wallet bar (LobbyNotice, notice_w wide; hidden when it has
## nothing to say): UPDATE NEEDED (a tap: the panel), else the maintenance (the paid parts closed:
## the server's text), else the owner's notice (cfg.notice). Followed on Server.config_changed; a tap
## shows the whole text.
static func notice_line(lobby: Lobby) -> Button:
	var b := Button.new()
	b.name = "LobbyNotice"
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(BAR_W, UI.TOUCH_MIN)
	b.size = b.custom_minimum_size
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		b.add_theme_stylebox_override(st, StyleBoxEmpty.new())
	b.draw.connect(func() -> void:
		var said := notice_now()
		if String(said[1]) == "":
			return
		var strip := Rect2(0, NOTICE_STRIP_Y, b.size.x, NOTICE_STRIP_H)
		var pts := UI.chamfer_points(strip, 7.0, ["br"])
		b.draw_colored_polygon(pts, Color(0, 0, 0, 0.72 if b.is_pressed() else 0.5))
		var kind := String(said[0])
		b.draw_rect(Rect2(strip.position, Vector2(3, strip.size.y)), UI.TEXT if kind == "notice" else UI.ACCENT)
		draw_mark(b, Vector2(19, strip.get_center().y), 9.0, "notice" if kind == "notice" else ("update" if kind == "update" else "closed"))
		HudDraw.text(b, RoomList.fit(String(said[1]), strip.size.x - 42.0, 15, "bold"), Vector2(34, strip.get_center().y), 15,
			UI.TEXT if kind == "notice" else UI.ACCENT, 0, 0, "bold"))
	for sig in ["button_down", "button_up"]:
		b.connect(sig, b.queue_redraw)
	var follow := NoticeFollow.new()
	follow.name = "NoticeFollow"
	follow.line = b
	b.add_child(follow)
	Server.config_changed.connect(follow.follow)     # (a method of a node of the line: let go with it)
	follow.follow()
	b.pressed.connect(notice_tap.bind(lobby))
	return b


## Shows the lobby's notice line only while it has something to say. It lives under the line, so its
## connection to the autoload Server goes when the lobby does (a lambda made in a static function
## would stay connected to Server for the rest of the run).
class NoticeFollow extends Node:
	var line: Button

	func follow() -> void:
		if is_instance_valid(line):
			line.visible = String(LobbyCoins.notice_now()[1]) != ""
			line.queue_redraw()


## A tap on the lobby's line: the UPDATE NEEDED panel, the maintenance's notice, or the whole notice.
static func notice_tap(lobby: Lobby) -> void:
	Audio.play("ui_click", -4.0)
	var kind := String(notice_now()[0])
	if kind == "update":
		update_panel(lobby)
	elif kind == "maintenance":
		closed_notice(lobby, "")
	elif kind == "notice":
		lobby.dialogs.notice("NOTICE", Server.notice())


## What the lobby's line says now: [kind ("update", "maintenance", "notice"; "" none), text].
static func notice_now() -> Array:
	if Server.update_needed():
		return ["update", "%s: TAP TO SEE" % ServerApi.UPDATE_TITLE]
	if Server.maintenance() != "":
		return ["maintenance", Server.maintenance()]
	if Server.notice() != "":
		return ["notice", Server.notice()]
	return ["", ""]


## The lobby's top-centre tabs (`tabs`: the search tab, the room tab, anchored to the top centre of
## `holder`) move right on a screen too narrow for them to clear the wallet bar (16:9 to 18:9), the
## logo (`logo`) hides while the search tab would cover it (16:9 only), and the notice line under
## the wallets (`notice`) runs NOTICE_W wide, or up to a tab that is shown (notice_w).
static func keep_tabs_clear(holder: Control, tabs: Array, logo: Control, notice: Control = null) -> void:
	var place := func() -> void:
		if not is_instance_valid(holder):
			return
		var shown: Array[float] = []
		for t: Control in tabs:
			if not is_instance_valid(t):
				continue
			if not t.has_meta("tab_w"):
				t.set_meta("tab_w", t.offset_right - t.offset_left)
			var w := float(t.get_meta("tab_w"))
			var shift := tab_shift(holder.size.x, w)
			t.offset_left = -w * 0.5 + shift
			t.offset_right = w * 0.5 + shift
			if t.visible:
				shown.append(holder.size.x * 0.5 + t.offset_left)
		if notice and is_instance_valid(notice):
			notice.custom_minimum_size.x = notice_w(shown)
			notice.size.x = notice.custom_minimum_size.x
			notice.queue_redraw()
	holder.resized.connect(place)
	for t: Control in tabs:
		t.visibility_changed.connect(place)
	place.call()
	if logo == null or tabs.is_empty():
		return
	var tab := tabs[0] as Control
	tab.visibility_changed.connect(func() -> void:
		if not is_instance_valid(logo) or not is_instance_valid(tab):
			return
		var x0 := tab.get_global_rect().position.x
		var x1 := x0 + float(tab.get_meta("tab_w", tab.size.x))
		var lr := logo.get_global_rect()
		logo.visible = not (tab.visible and x1 > lr.position.x and x0 < lr.end.x))


## How far right a top-centre tab `w` wide moves on a screen `screen_w` wide to clear the wallet bar.
static func tab_shift(screen_w: float, w: float) -> float:
	return maxf(0.0, BAR_X + BAR_W + 8.0 - (screen_w - w) * 0.5)


## The notice line's width: NOTICE_W, or up to 8 px short of the left edge of a top tab shown
## (`tab_lefts`), never narrower than the wallets.
static func notice_w(tab_lefts: Array) -> float:
	var right := BAR_X + NOTICE_W
	for x: float in tab_lefts:
		right = minf(right, x - 8.0)
	return maxf(BAR_W, right - BAR_X)


# ---------------------------------------------------------------- the COINS page

static var check_note := ""          # what the payments' check said last (the page built again keeps it)
const SCROLL_GAP := 10               # COINS and TRANSACTIONS: the room between their scroll bar and the cards
## The COINS page when adding coins and withdrawals are both switched off: one sentence, not two.
const OFF_BOTH := "ADDING COINS AND WITHDRAWALS ARE SWITCHED OFF FOR NOW. YOUR COINS AND DIAMONDS ARE SAFE."
static var page_focus := ""          # "win": the page was opened on its DIAMONDS side (the gem's "+")


## The COINS page (CoinsPage, scrolling): the two wallets (_wallets), ADD COINS: a big card per pack
## (CoinsBuy_<pack id>: a pile of coins, "100 COINS", "₹100", BUY) that makes a UPI order (LobbyBuy);
## ACCOUNT (player ID, the recovery code, RESTORE COINS). `focus` "win": opened from the diamonds'
## "+" (the DIAMONDS card lit, WIN DIAMONDS IN PAID CUSTOM ROOMS under it). Asks /v1/me when it
## opens, and the server about every order made here that is not finished (ServerApi.check_orders:
## CoinsCheckNote says how it went; one found paid bursts coins). An old version: UPDATE NEEDED.
static func open_page(lobby: Lobby, focus := "") -> void:
	if Server.update_needed():
		update_panel(lobby)
		return
	page_focus = focus
	var page := lobby.dialogs.open_page("COINS", false)
	var body := page.body as VBoxContainer
	var sc := ScrollContainer.new()
	sc.name = "CoinsScroll"
	sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	sc.vertical_scroll_mode = ScrollContainer.SCROLL_MODE_RESERVE     # (the bar's lane kept, shown or not: nothing moves when it shows)
	sc.add_theme_constant_override("scrollbar_h_separation", SCROLL_GAP)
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
	Server.config_changed.connect(follow.later)
	Server.paid_changed.connect(follow.later)          # (RESTORE COINS greyed while in a paid room)
	Server.fetch_me()
	var open_n := Server.open_orders().size()
	if open_n > 0:
		check_note = "CHECKING %d UNFINISHED PAYMENT%s..." % [open_n, "" if open_n == 1 else "S"]
		Server.check_orders(func(paid_n: int) -> void:
			check_note = "PAYMENT FOUND: COINS ADDED" if paid_n > 0 else "NO NEW PAYMENT YET: IF YOU PAID, YOUR COINS COME AUTOMATICALLY"
			Server.account_changed.emit())
	else:
		check_note = ""


## Keeps the COINS page in step with the server's answers and settings (built again, once a frame
## at most, its scroll kept); it goes with the page.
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
		LobbyCoins._wallets(lobby, col)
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


## The two wallets side by side (CoinsTop: CoinsWallet_coins, CoinsWallet_diamonds), under them the
## total (CoinsTotal) with TRANSACTIONS at the right (CoinsTx), the DIAMONDS hint when the page was
## opened on that side (CoinsWinHint), why the server cannot be used (CoinsOffline) and what it
## closed (CoinsClosed: one plate, the maintenance's text or each part switched off).
static func _wallets(lobby: Lobby, col: VBoxContainer) -> void:
	var row := HBoxContainer.new()
	row.name = "CoinsTop"
	row.add_theme_constant_override("separation", 14)
	col.add_child(row)
	row.add_child(_wallet_card(lobby, col, false))
	row.add_child(_wallet_card(lobby, col, true))
	var bar := HBoxContainer.new()
	bar.name = "CoinsTotalRow"
	bar.add_theme_constant_override("separation", 14)
	col.add_child(bar)
	var tv := VBoxContainer.new()
	tv.add_theme_constant_override("separation", -2)
	tv.alignment = BoxContainer.ALIGNMENT_CENTER
	tv.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	bar.add_child(tv)
	var total := UI.label("TOTAL  %s" % Server.wallet_text(Server.total_coins()), 24, UI.TEXT, "heavy")
	total.name = "CoinsTotal"
	tv.add_child(total)
	var how := UI.label("COINS + DIAMONDS. ENTRY FEES USE YOUR COINS FIRST, THEN YOUR DIAMONDS.", 15, UI.TEXT_DIM, "bold")
	how.name = "CoinsTotalHow"
	how.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	tv.add_child(how)
	var tx := Button.new()
	tx.name = "CoinsTx"
	tx.focus_mode = Control.FOCUS_NONE
	tx.custom_minimum_size = Vector2(300, 64)
	for sn in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		tx.add_theme_stylebox_override(sn, StyleBoxEmpty.new())
	tx.draw.connect(func() -> void:
		var s := tx.size
		var pts := UI.chamfer_points(Rect2(Vector2.ZERO, s), 12.0, ["br"])
		tx.draw_colored_polygon(pts, Color(0.2, 0.19, 0.21, 0.95) if not tx.is_pressed() else Color(UI.ACCENT, 0.3))
		pts.append(pts[0])
		tx.draw_polyline(pts, Color(1, 1, 1, 0.25) if not tx.is_pressed() else UI.ACCENT, 1.5)
		# a receipt: a slip with lines and a torn foot
		var r := Rect2(Vector2(20, s.y * 0.5 - 19), Vector2(28, 36))
		var slip := PackedVector2Array([r.position, Vector2(r.end.x, r.position.y), Vector2(r.end.x, r.end.y)])
		for i in 4:
			slip.append(Vector2(r.end.x - (i + 0.5) * r.size.x / 4.0, r.end.y - (5.0 if i % 2 == 0 else 0.0)))
		slip.append(Vector2(r.position.x, r.end.y))
		tx.draw_colored_polygon(slip, UI.TEXT)
		for i in 4:
			tx.draw_rect(Rect2(r.position + Vector2(5, 7 + i * 6), Vector2(18 - (i % 2) * 6, 2.5)), UI.INK)
		HudDraw.text(tx, "TRANSACTIONS", Vector2(62, s.y * 0.5 - 9), 22, UI.TEXT, 0, 0, "heavy")
		HudDraw.text(tx, "COINS AND DIAMONDS, IN AND OUT", Vector2(62, s.y * 0.5 + 14), 13, UI.TEXT_DIM, 0, 0, "bold"))
	for sig in ["button_down", "button_up"]:
		tx.connect(sig, tx.queue_redraw)
	tx.pressed.connect(func() -> void:
		Audio.play("ui_click", -4.0)
		open_tx(lobby))
	bar.add_child(tx)
	if page_focus == "win":
		col.add_child(_win_hint(lobby))
	var note := ""
	if Server.full:
		note = Server.full_text()
	elif Server.account_blocked:
		note = "%s: ITS COINS AND ONLINE PLAY ARE OFF UNTIL IT IS UNBLOCKED" % ServerApi.err_text("blocked")
	elif Server.closed:
		note = "%s: THIS PHONE'S RECOVERY CODE WAS USED ON ANOTHER PHONE, SO ITS COINS ARE THERE NOW" % ServerApi.err_text("closed")
	elif Server.coins < 0:
		note = "%s: YOUR COINS AND DIAMONDS ARE KEPT ON THE GAME'S SERVER AND SHOW AGAIN ONCE IT ANSWERS" % ServerApi.NO_ANSWER
	if note != "":
		var l := UI.label(note, 15, UI.TEXT_DIM, "bold")
		l.name = "CoinsOffline"
		l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		col.add_child(l)
	var shut := closed_words(["buy", "withdraw"])
	if shut != "" and not Server.closed and not Server.full:
		col.add_child(closed_strip(shut, "CoinsClosed"))


## Why the parts `whats` are closed, in one text: the maintenance's (once), else each part's own
## sentence when it is switched off (adding coins and withdrawals both off: OFF_BOTH, one sentence);
## "" when they are all open.
static func closed_words(whats: Array) -> String:
	if Server.maintenance() != "":
		return Server.maintenance()
	var out := PackedStringArray()
	for w: String in whats:
		var why := Server.closed_why(w)
		if why != "" and not why in out:
			out.append(why)
	if String(ServerApi.OFF_TEXT.buy) in out and String(ServerApi.OFF_TEXT.withdraw) in out:
		out.remove_at(out.find(String(ServerApi.OFF_TEXT.withdraw)))
		out[out.find(String(ServerApi.OFF_TEXT.buy))] = OFF_BOTH
	return " ".join(out)


## A wallet's card: COINS (CoinsWallet_coins: our coin, DEPOSIT, the count CoinsDepositCount, FOR
## ENTRY FEES, ADD COINS: CoinsAddGo, to the packs) or DIAMONDS (CoinsWallet_diamonds: our gem,
## WINNING, CoinsWinCount, YOU CAN WITHDRAW THESE, WITHDRAW: CoinsWithdraw). A part the server
## closed keeps its button, which then says why (closed_notice).
static func _wallet_card(lobby: Lobby, col: VBoxContainer, gem: bool) -> PanelContainer:
	var p := PanelContainer.new()
	p.name = "CoinsWallet_diamonds" if gem else "CoinsWallet_coins"
	p.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var lit := gem and page_focus == "win"
	var hue := GEM_BLUE if gem else UI.ACCENT
	var st := UI.chamfer(GEM_PLATE if gem else COIN_PLATE, 12, 3 if lit else 2, Color(hue, 1.0 if lit else 0.55), 18.0, ["br"])
	st.content_margin_top = 10
	st.content_margin_bottom = 10
	p.add_theme_stylebox_override("panel", st)
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 16)
	p.add_child(h)
	var icon := Control.new()
	icon.name = "CoinsBigGem" if gem else "CoinsBigCoin"
	icon.custom_minimum_size = Vector2(88, 88)
	icon.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	icon.mouse_filter = Control.MOUSE_FILTER_IGNORE
	icon.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	var phase := SHINE_S * 0.5 if gem else 0.0
	icon.draw.connect(func() -> void:
		var c := icon.size * 0.5
		var t := fmod(Time.get_ticks_msec() / 1000.0 + phase, SHINE_S)
		if gem:
			draw_gem(icon, c, 38.0)
			if t < SHINE_LEN:
				draw_glint(icon, gem_glint_at(c, 38.0), 22.0, t / SHINE_LEN)
		else:
			draw_coin(icon, c, 36.0)
			if t < SHINE_LEN:
				draw_shine(icon, c, 36.0, t / SHINE_LEN))
	PrizeBanner.glint_on(icon, phase, SHINE_S)      # (drawn again while the shine runs)
	h.add_child(icon)
	var nv := VBoxContainer.new()
	nv.add_theme_constant_override("separation", -6)
	nv.alignment = BoxContainer.ALIGNMENT_CENTER
	nv.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(nv)
	var top := HBoxContainer.new()
	top.add_theme_constant_override("separation", 10)
	nv.add_child(top)
	top.add_child(UI.label("DIAMONDS" if gem else "COINS", 22, hue, "heavy"))
	var tag := PanelContainer.new()
	tag.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	var ts := UI.box(Color(hue, 0.16), 4, 1, Color(hue, 0.5), 6.0)
	ts.content_margin_top = 0
	ts.content_margin_bottom = 0
	tag.add_theme_stylebox_override("panel", ts)
	tag.add_child(UI.label("WINNING" if gem else "DEPOSIT", 13, hue, "heavy"))
	top.add_child(tag)
	var n := UI.label(win_text() if gem else deposit_text(), 60, UI.TEXT if Server.wallets_known() else UI.TEXT_DIM, "number")
	n.name = "CoinsWinCount" if gem else "CoinsDepositCount"
	nv.add_child(n)
	var what := "withdraw" if gem else "buy"
	var why := Server.closed_why(what)
	var sub := UI.label(("YOU CAN WITHDRAW THESE" if gem else "FOR ENTRY FEES") if why == "" else ServerApi.CLOSED_TEXT, 15,
		UI.TEXT_DIM if why == "" else UI.ACCENT, "bold")
	sub.name = "CoinsWinSub" if gem else "CoinsDepositSub"
	nv.add_child(sub)
	var go := UI.button("WITHDRAW" if gem else "ADD COINS", 20, "primary" if why == "" else "dark", Vector2(184, 60))
	go.name = "CoinsWithdraw" if gem else "CoinsAddGo"
	go.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	go.disabled = Server.closed or Server.full
	go.pressed.connect(func() -> void:
		if Server.closed_why(what) != "":
			closed_notice(lobby, what, open_page.bind(lobby, page_focus))
		elif gem:
			open_withdraw(lobby)
		else:
			var head := col.get_node_or_null(^"CoinsAddHead") as Control
			var sc := col.get_parent() as ScrollContainer
			if head and sc:
				sc.create_tween().tween_property(sc, "scroll_vertical", int(head.position.y), 0.25))
	h.add_child(go)
	return p


## Under the cards when the page was opened on the DIAMONDS side (CoinsWinHint): our gem, WIN
## DIAMONDS IN PAID CUSTOM ROOMS, and PAID CUSTOM (CoinsPaidGo: that tab of the CUSTOM ROOM page).
static func _win_hint(lobby: Lobby) -> PanelContainer:
	var p := PanelContainer.new()
	p.name = "CoinsWinHint"
	p.add_theme_stylebox_override("panel", UI.chamfer(Color(0.04, 0.12, 0.22, 0.92), 8, 1, Color(GEM_BLUE, 0.6), 14.0, ["br"]))
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 14)
	p.add_child(h)
	h.add_child(gem_icon(40.0))
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 0)
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(v)
	var t := UI.label("WIN DIAMONDS IN PAID CUSTOM ROOMS", 21, GEM_BLUE, "heavy")
	t.name = "CoinsWinHintText"
	v.add_child(t)
	var s := UI.label("The winners of a paid match share its prize pool as diamonds. Diamonds can be withdrawn to your UPI ID.", 15, UI.TEXT, "semi")
	s.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	v.add_child(s)
	var go := UI.button("PAID CUSTOM", 20, "light", Vector2(210, UI.TOUCH_MIN))
	go.name = "CoinsPaidGo"
	go.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	go.pressed.connect(func() -> void:
		lobby.friends.rooms_paid = true
		lobby.friends.open("rooms"))
	h.add_child(go)
	return p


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


## The pile pack `i` of `n` shows: from the smallest (0) to the biggest (3), whatever their number.
static func pile_of(i: int, n: int) -> int:
	return clampi(i * 4 / maxi(n, 1), 0, 3) if n > 1 else 1


## ADD COINS (CoinsAddHead): a big card per pack the server sells now (Server.packs: 4 in a row,
## more on a second row): a pile of coins, "100 COINS", the price, BUY. A tap makes a UPI order and
## its PAY page (LobbyBuy). Switched off (or a maintenance: CoinsClosed says why), each BUY is greyed
## and says NOT AVAILABLE RIGHT NOW (a tap: why). Under them what the payments' check said.
static func _packs(lobby: Lobby, col: VBoxContainer) -> void:
	var head := UI.section("ADD COINS")
	head.name = "CoinsAddHead"
	col.add_child(head)
	var why := Server.closed_why("buy")
	var list := Server.packs()
	var grid := GridContainer.new()
	grid.name = "CoinsPacks"
	grid.columns = clampi(list.size(), 1, 4)
	grid.add_theme_constant_override("h_separation", 12)
	grid.add_theme_constant_override("v_separation", 12)
	col.add_child(grid)
	for k in list.size():
		var pk: Dictionary = list[k]
		var pile := pile_of(k, list.size())
		var b := Button.new()
		b.name = "CoinsBuy_%s" % String(pk.id)
		b.custom_minimum_size = Vector2(0, 236)
		b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		b.focus_mode = Control.FOCUS_NONE
		b.disabled = Server.closed or Server.full
		b.set_meta("closed", why != "")
		for st_name in ["normal", "hover", "pressed", "disabled", "focus"]:
			b.add_theme_stylebox_override(st_name, StyleBoxEmpty.new())
		grid.add_child(b)
		var price := ServerApi.inr_text(pk.get("inr", 0))
		b.draw.connect(func() -> void:
			var s := b.size
			var r := Rect2(Vector2.ZERO, s)
			var shut := bool(b.get_meta("closed", false))
			var pts := UI.chamfer_points(r, 14.0, ["br"])
			var top := Color(0.2, 0.14, 0.05, 0.96) if not b.is_pressed() else Color(0.32, 0.22, 0.06, 0.98)
			b.draw_colored_polygon(pts, top)
			b.draw_texture_rect(UI.radial_glow(Color(1.0, 0.78, 0.2, 0.28)), Rect2(s.x * 0.5 - 90, -30, 180, 150), false)
			pts.append(pts[0])
			b.draw_polyline(pts, UI.ACCENT if b.is_pressed() else Color(UI.ACCENT, 0.45), 1.5)
			draw_pile(b, Vector2(s.x * 0.5, 96.0), pile)
			HudDraw.text(b, "%d COINS" % int(pk.coins), Vector2(s.x * 0.5, 124.0), 26, UI.TEXT, 1, 0, "heavy")
			HudDraw.text(b, price, Vector2(s.x * 0.5, 158.0), 30, UI.ACCENT, 1, 0, "number")
			var buy := Rect2(12, s.y - 60, s.x - 24, 48)
			if shut or b.disabled:
				b.draw_rect(buy, Color(0.25, 0.22, 0.2, 0.95))
				if shut:
					HudDraw.text(b, RoomList.fit(ServerApi.CLOSED_TEXT, buy.size.x - 12.0, 16, "heavy"), buy.get_center(), 16, UI.TEXT_DIM, 1, 0, "heavy")
				else:
					HudDraw.text(b, "BUY", buy.get_center(), 24, UI.TEXT_DIM, 1, 0, "heavy")
				return
			b.draw_rect(buy, UI.ACCENT.darkened(0.15) if b.is_pressed() else UI.ACCENT)
			b.draw_rect(Rect2(buy.position.x, buy.end.y - 3, buy.size.x, 3), UI.ACCENT_EDGE)
			HudDraw.text(b, "BUY", buy.get_center(), 24, UI.INK, 1, 0, "heavy"))
		for sig in ["button_down", "button_up"]:
			b.connect(sig, b.queue_redraw)
		var id := String(pk.id)
		b.pressed.connect(func() -> void:
			if Server.closed_why("buy") != "":
				closed_notice(lobby, "buy", open_page.bind(lobby, page_focus))
			else:
				LobbyBuy.start(lobby, id))
	var said := UI.label(check_note if check_note != "" else "PAY WITH ANY UPI APP. COINS ARE FOR ENTRY FEES: ONLY DIAMONDS CAN BE WITHDRAWN.", 15,
		UI.ACCENT if check_note != "" else UI.TEXT_DIM, "bold")
	said.name = "CoinsCheckNote"
	said.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	col.add_child(said)


# ---------------------------------------------------------------- TRANSACTIONS

static var tx_filter := "all"
const TX_CHIPS := [["all", "ALL"], ["added", "ADDED"], ["matches", "MATCHES"], ["withdrawals", "WITHDRAWALS"]]
const TX_REASON_LINES := 2             # a row's words wrap on this many lines, then end at a word with "…"


## TRANSACTIONS (TxPage): the chips ALL / ADDED (coins bought, bonuses) / MATCHES (entry fees,
## prizes, refunds) / WITHDRAWALS (TxFilter_<key>), both wallets at the right (TxBalance: coins,
## TxGems: diamonds) and the list (TxList: TxRow_<n>, newest first): each a big +/- amount per wallet
## it moved with that wallet's icon (green in, red out; grey for a payment that brought nothing), the
## server's reason, the day and time in IST, a payment's ORDER ID, UTR, the rupees and its status
## pill (PAID, PENDING, FAILED, EXPIRED), a withdrawal's state chip (REQUESTED, PAID, REJECTED) and
## its note. From GET /v1/tx (ServerApi.fetch_tx) and the orders made on this phone; no answer:
## SERVER NOT REACHABLE (TxError). Back: the COINS page.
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
	var bal := coin_line(deposit_text(), 22, UI.TEXT, "TxBalance")
	chips.add_child(bal)
	var gems := gem_line(win_text(), 22, GEM_BLUE, "TxGems")
	chips.add_child(gems)
	var sc := ScrollContainer.new()
	sc.name = "TxScroll"
	sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	sc.vertical_scroll_mode = ScrollContainer.SCROLL_MODE_RESERVE     # (the bar's lane kept, shown or not: nothing moves when it shows)
	sc.add_theme_constant_override("scrollbar_h_separation", SCROLL_GAP)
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
	follow.gems = gems
	root.add_child(follow)
	follow.fill()
	Server.account_changed.connect(follow.later)
	Server.coins_changed.connect(follow.later.unbind(1))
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
	var gems: Control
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
			(balance.get_node("Text") as Label).text = LobbyCoins.deposit_text()
		if is_instance_valid(gems):
			(gems.get_node("Text") as Label).text = LobbyCoins.win_text()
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


## One TRANSACTIONS row (TxRow_<n>, meta "tx": the item): the amount per wallet it moved (TxAmount:
## the coins', with our coin; TxGemAmount: the diamonds', with our gem; both on two lines when an
## entry fee took some of each), the reason (TxReason), the time (TxWhen), a payment's order line
## (TxOrder) and status pill (TxStatus), a withdrawal's note (TxNote) and state chip (TxState).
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
	var state := String(e.get("state", ""))
	var credited := state == "" or state == "paid"
	var parts := ServerApi.tx_parts(e)
	var coins_n := int(parts[0])
	var gems_n := int(parts[1])
	var amt := VBoxContainer.new()
	amt.add_theme_constant_override("separation", -2)
	amt.custom_minimum_size = Vector2(190, 0)
	amt.alignment = BoxContainer.ALIGNMENT_CENTER
	h.add_child(amt)
	var both := coins_n != 0 and gems_n != 0
	if coins_n != 0 or gems_n == 0:
		amt.add_child(_tx_amount(coins_n, false, credited, 26 if both else 34, "TxAmount"))
	if gems_n != 0:
		amt.add_child(_tx_amount(gems_n, true, credited, 26 if both else 34, "TxGemAmount"))
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 0)
	v.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	h.add_child(v)
	var what := UI.label(ServerApi.tx_reason(e), 20, UI.TEXT, "heavy")
	what.name = "TxReason"
	what.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART        # (a long UPI ID goes on a second line, whole)
	what.max_lines_visible = TX_REASON_LINES
	what.text_overrun_behavior = TextServer.OVERRUN_TRIM_WORD_ELLIPSIS
	v.add_child(what)
	var when := UI.label(ServerApi.ist_text(int(e.get("at", 0))), 15, UI.TEXT_DIM, "bold")
	when.name = "TxWhen"
	v.add_child(when)
	var o: Dictionary = e.get("order", {}) if e.get("order") is Dictionary else {}
	if not o.is_empty():
		var bits := PackedStringArray(["ORDER ID %s" % String(o.get("oid", ""))])
		if String(o.get("utr", "")) != "":
			bits.append("UTR %s" % String(o.utr))
		if String(o.get("inr", "")) != "":
			bits.append(String(o.inr))
		var ol := UI.label("  ·  ".join(bits), 14, UI.TEXT, "semi")
		ol.name = "TxOrder"
		UI.ellipsis(ol)
		v.add_child(ol)
	var wd: Dictionary = e.withdrawal if e.get("withdrawal") is Dictionary else {}
	if not wd.is_empty() and String(wd.get("note", "")) != "":
		var nl := UI.label("NOTE: %s" % String(wd.note), 15, UI.TEXT if String(wd.get("state", "")) != "rejected" else UI.BAD.lightened(0.35), "semi")
		nl.name = "TxNote"
		nl.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		v.add_child(nl)
	if String(e.get("kind", "")) == "buy":
		h.add_child(status_pill(ServerApi.tx_status(state if state != "" else "paid")))
	elif not wd.is_empty():
		var chip_node := status_pill(ServerApi.wd_state_text(String(wd.get("state", ""))))
		chip_node.name = "TxState"
		h.add_child(chip_node)
	return p


## A row's amount of one wallet: "+80" / "-20" and the wallet's icon, right-aligned.
static func _tx_amount(n: int, gem: bool, credited: bool, font: int, node_name: String) -> HBoxContainer:
	var row := HBoxContainer.new()
	row.add_theme_constant_override("separation", 8)
	row.alignment = BoxContainer.ALIGNMENT_END
	var col := GREEN if n > 0 else (UI.BAD.lightened(0.15) if n < 0 else UI.TEXT_DIM)
	if not credited:
		col = UI.TEXT_DIM
	var al := UI.label("%+d" % n if n != 0 else "0", font, col, "number")
	al.name = node_name
	al.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	al.size_flags_vertical = Control.SIZE_FILL
	row.add_child(al)
	row.add_child(gem_icon(font - 4.0) if gem else coin_icon(font - 4.0))
	return row


## A status pill (TxStatus): a payment's PAID green, PENDING yellow, FAILED / EXPIRED red; a
## withdrawal's (TxState) REQUESTED yellow, PAID green, REJECTED red.
static func status_pill(text: String) -> Control:
	var c := Control.new()
	c.name = "TxStatus"
	c.custom_minimum_size = Vector2(136, 36)
	c.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	c.mouse_filter = Control.MOUSE_FILTER_IGNORE
	c.set_meta("text", text)
	var col: Color = {"PAID": GREEN, "PENDING": UI.ACCENT, "REQUESTED": UI.ACCENT}.get(text, UI.BAD)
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


## WITHDRAW (WithdrawPage): diamonds to a UPI ID, which the game's operator checks and pays by hand.
## Left the form (WITHDRAW_FORM_W wide whatever the server offers): the UPI ID (WithdrawUpi, checked
## like name@bank), the amounts the server takes now (WithdrawAmounts: up to AMOUNT_ROW 200 px chips
## in a row, more in rows of AMOUNT_COLS that share the form's width; WithdrawAmount_<n>: the
## diamonds and their rupees; one the diamonds cannot cover is greyed and says how many more it
## needs), YOU NEED n DIAMONDS TO WITHDRAW (WithdrawNeed) when none is covered, the note
## (WithdrawNote: why not), WITHDRAW (WithdrawGo: a confirm, then POST /v1/withdraw) and, short of
## diamonds, WIN DIAMONDS IN PAID CUSTOM ROOMS (CoinsWinHint: PAID CUSTOM). Right the DIAMONDS the
## player has (WithdrawHave), the rate (WithdrawRate: "100 DIAMONDS = ₹100") and how it works
## (WithdrawHow). Switched off (or a maintenance): NOT AVAILABLE RIGHT NOW and why on top
## (WithdrawClosed), WITHDRAW greyed. All of it but the UPI ID and the note follows the wallets and
## the settings while the page is open (WithdrawFollow, withdraw_fill). Done: the request's panel
## (withdraw_done).
static var withdraw_amount := 0       # the amount picked (one not offered now: the first one covered)
const WITHDRAW_FORM_W := 640.0
const AMOUNT_ROW := 3                 # amounts that still fit one row of 200 px chips ..
const AMOUNT_COLS := 4                # .. more: rows of this many chips, as wide as the form allows


## The amount WITHDRAW starts on: the one picked before when the server still offers it and the
## diamonds cover it, else the first one they cover, else the smallest (have: the diamonds, -1 not known).
static func pick_amount(amounts: Array, picked: int, have: int) -> int:
	if amounts.is_empty():
		return 0
	if picked in amounts and (have < 0 or picked <= have):
		return picked
	for n: int in amounts:
		if have < 0 or n <= have:
			return n
	return int(amounts[0])


## What an amount's chip says under it: its rupees (ServerApi.DIAMOND_INR a diamond; nothing while
## a coin sells for less: `priced` false, Server.withdraw_priced), or how many diamonds it still needs.
static func amount_line(n: int, have: int, priced := true) -> String:
	if have >= 0 and have < n:
		return "NEED %d MORE" % (n - have)
	return "= ₹%d" % (n * ServerApi.DIAMOND_INR) if priced else ""


## The line under the amounts when the diamonds cover none of them ("" when they cover one, or
## while they are not known: the server says then).
static func need_line(amounts: Array, have: int) -> String:
	if have < 0 or amounts.is_empty() or have >= int(amounts[0]):
		return ""
	return "YOU NEED %d DIAMONDS TO WITHDRAW" % int(amounts[0])


## The columns of WITHDRAW's amounts: one row up to AMOUNT_ROW, else AMOUNT_COLS (at most two rows of
## the AMOUNTS_MAX the server may offer).
static func amount_cols(n: int) -> int:
	return clampi(n, 1, AMOUNT_ROW) if n <= AMOUNT_ROW else AMOUNT_COLS


static func open_withdraw(lobby: Lobby, upi := "") -> void:
	var page := lobby.dialogs.open_page("WITHDRAW", false)
	lobby.dialogs.modal.set_meta("on_back", open_page.bind(lobby, "win"))
	var body := page.body as VBoxContainer
	var root := VBoxContainer.new()
	root.name = "WithdrawPage"
	root.add_theme_constant_override("separation", 12)
	root.size_flags_vertical = Control.SIZE_EXPAND_FILL
	body.add_child(root)
	var top := VBoxContainer.new()
	top.name = "WithdrawTop"                  # (WithdrawClosed when it is closed: withdraw_fill)
	root.add_child(top)
	var cols := HBoxContainer.new()
	cols.add_theme_constant_override("separation", 22)
	cols.size_flags_vertical = Control.SIZE_EXPAND_FILL
	root.add_child(cols)
	var form := VBoxContainer.new()
	form.name = "WithdrawForm"
	form.add_theme_constant_override("separation", 10)
	form.custom_minimum_size = Vector2(WITHDRAW_FORM_W, 0)
	cols.add_child(form)
	var side := VBoxContainer.new()
	side.name = "WithdrawSide"
	side.add_theme_constant_override("separation", 12)
	side.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	cols.add_child(side)
	# the form
	form.add_child(UI.section("UPI ID"))
	var le := coin_field("NAME@BANK", 60)
	le.name = "WithdrawUpi"
	le.text = upi
	le.set_meta("kb_action", "OK")
	form.add_child(le)
	form.add_child(UI.section("AMOUNT"))
	var chips := GridContainer.new()
	chips.name = "WithdrawAmounts"
	chips.add_theme_constant_override("h_separation", 12)
	chips.add_theme_constant_override("v_separation", 12)
	form.add_child(chips)
	var need := UI.label("", 20, UI.ACCENT, "heavy")
	need.name = "WithdrawNeed"
	need.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	form.add_child(need)
	var note := UI.label("", 18, UI.BAD.lightened(0.2), "bold")
	note.name = "WithdrawNote"
	note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	form.add_child(note)
	var go := UI.button("WITHDRAW", 24, "primary", Vector2(300, 64))
	go.name = "WithdrawGo"
	form.add_child(go)
	var hint := VBoxContainer.new()
	hint.name = "WithdrawHint"                # (short of diamonds: where they are won)
	form.add_child(hint)
	go.pressed.connect(func() -> void:
		var id := ServerApi.clean_upi(le.text)
		if id == "":
			note.text = ServerApi.UPI_ERR_TEXT
			return
		var amount := withdraw_amount
		if Server.wallets_known() and Server.win_coins < amount:
			note.text = "YOU NEED %d DIAMONDS TO WITHDRAW" % amount
			return
		lobby.dialogs.confirm("WITHDRAW %d DIAMONDS?" % amount,
			"₹%d to %s. The game's operator checks your request and pays it by hand; its state shows in TRANSACTIONS." % [amount * ServerApi.DIAMOND_INR, id],
			"WITHDRAW", func() -> void: _send_withdraw(lobby, id, amount), open_withdraw.bind(lobby, id)))
	# the side: the diamonds, the rate, how it works
	var card := PanelContainer.new()
	card.name = "WithdrawCard"
	card.add_theme_stylebox_override("panel", UI.chamfer(GEM_PLATE, 12, 2, Color(GEM_BLUE, 0.6), 18.0, ["br"]))
	side.add_child(card)
	var ch := HBoxContainer.new()
	ch.add_theme_constant_override("separation", 14)
	card.add_child(ch)
	ch.add_child(gem_icon(72.0))
	var cv := VBoxContainer.new()
	cv.add_theme_constant_override("separation", -6)
	cv.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	ch.add_child(cv)
	cv.add_child(UI.label("YOUR DIAMONDS", 18, GEM_BLUE, "heavy"))
	var hv := UI.label("", 52, UI.TEXT, "number")
	hv.name = "WithdrawHave"
	cv.add_child(hv)
	var rate := UI.label("", 22, UI.TEXT, "heavy")
	rate.name = "WithdrawRate"
	side.add_child(rate)
	var how := UI.label("Only diamonds (prizes of paid matches) can be withdrawn, not coins. The game's operator checks each request and pays it by hand to your UPI ID. TRANSACTIONS shows its state: REQUESTED, then PAID, or REJECTED with the reason (the diamonds come back).",
		16, UI.TEXT_DIM, "semi")
	how.name = "WithdrawHow"
	how.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	side.add_child(how)
	withdraw_fill(lobby, root)
	var follow := WithdrawFollow.new()
	follow.name = "WithdrawFollow"
	follow.lobby = lobby
	follow.root = root
	root.add_child(follow)
	Server.coins_changed.connect(follow.later.unbind(1))     # (a node of the page: let go with it)
	Server.config_changed.connect(follow.later)


## WITHDRAW's parts that follow the wallets and the settings (open_withdraw builds the page, this
## fills it, WithdrawFollow again on a change): why it is closed (WithdrawClosed), the amounts offered
## now (the one picked kept when it still can be), YOU NEED n DIAMONDS TO WITHDRAW, WITHDRAW's state
## (greyed while a request is sending too), the hint short of diamonds, the diamonds and the rate (no
## rupees while a coin sells for less than a diamond pays out). The UPI ID typed and the note stay.
static func withdraw_fill(lobby: Lobby, root: Control) -> void:
	var why := Server.closed_why("withdraw")
	var top := root.get_node(^"WithdrawTop") as Control
	for c in top.get_children():
		top.remove_child(c)
		c.queue_free()
	if why != "":
		top.add_child(closed_strip(why, "WithdrawClosed"))
	var have := Server.win_coins if Server.wallets_known() else -1
	var amounts := Server.withdraw_amounts()
	var priced := Server.withdraw_priced()
	withdraw_amount = pick_amount(amounts, withdraw_amount, have)
	var chips := root.find_child("WithdrawAmounts", true, false) as GridContainer
	for c in chips.get_children():
		chips.remove_child(c)
		c.queue_free()
	chips.columns = amount_cols(amounts.size())
	for n: int in amounts:
		var b := amount_chip(n, have, amounts.size() > AMOUNT_ROW, priced)
		chips.add_child(b)
		b.pressed.connect(func() -> void:
			withdraw_amount = n
			for o in chips.get_children():
				o.set_meta("on", String(o.name) == "WithdrawAmount_%d" % n)
				(o as Control).queue_redraw())
	var need := root.find_child("WithdrawNeed", true, false) as Label
	need.text = need_line(amounts, have)
	need.visible = need.text != ""
	var go := root.find_child("WithdrawGo", true, false) as Button
	go.disabled = why != "" or need.text != "" or amounts.is_empty() or Server.closed or Server.full or bool(go.get_meta("sending", false))
	var hint := root.find_child("WithdrawHint", true, false) as Control
	if need.text != "" and hint.get_child_count() == 0:
		hint.add_child(_win_hint(lobby))
	hint.visible = need.text != ""
	var hv := root.find_child("WithdrawHave", true, false) as Label
	hv.text = win_text()
	hv.add_theme_color_override("font_color", UI.TEXT if Server.wallets_known() else UI.TEXT_DIM)
	var low := int(amounts[0]) if not amounts.is_empty() else 0
	var rate := root.find_child("WithdrawRate", true, false) as Label
	rate.text = "%d DIAMONDS = ₹%d" % [low, low * ServerApi.DIAMOND_INR]
	rate.visible = priced and low > 0             # (no rupee rate while a coin sells for less)


## Keeps WITHDRAW in step with the wallets and the settings (withdraw_fill, once a frame at most); it
## goes with the page, and so do its connections to the autoload Server.
class WithdrawFollow extends Node:
	var lobby: Lobby
	var root: Control
	var _asked := false

	func later() -> void:
		if not _asked:
			_asked = true
			fill.call_deferred()

	func fill() -> void:
		_asked = false
		if is_inside_tree() and is_instance_valid(root):
			LobbyCoins.withdraw_fill(lobby, root)


## An amount of WITHDRAW (WithdrawAmount_<n>, meta "on" when picked): our gem and the number, under
## it the rupees (none when not `priced`), or NEED n MORE greyed (disabled) when the diamonds cannot
## cover it. 200 px wide, or (`share`: more amounts than one row holds) a share of the form's width,
## its words made smaller to fit it.
static func amount_chip(n: int, have: int, share := false, priced := true) -> Button:
	var b := Button.new()
	b.name = "WithdrawAmount_%d" % n
	b.focus_mode = Control.FOCUS_NONE
	b.custom_minimum_size = Vector2(0.0 if share else 200.0, 80)
	if share:
		b.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	b.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS
	b.disabled = have >= 0 and have < n
	b.set_meta("on", withdraw_amount == n and not b.disabled)
	for sn in ["normal", "hover", "pressed", "hover_pressed", "disabled", "focus"]:
		b.add_theme_stylebox_override(sn, StyleBoxEmpty.new())
	var under := amount_line(n, have, priced)
	b.draw.connect(func() -> void:
		var r := Rect2(Vector2.ZERO, b.size)
		var lit := bool(b.get_meta("on", false))
		var pts := UI.chamfer_points(r, 12.0, ["br"])
		b.draw_colored_polygon(pts, Color(0.04, 0.12, 0.22, 0.95) if not b.disabled else Color(0.12, 0.12, 0.13, 0.9))
		pts.append(pts[0])
		b.draw_polyline(pts, UI.ACCENT if lit else (Color(GEM_BLUE, 0.55) if not b.disabled else Color(1, 1, 1, 0.15)), 3.0 if lit else 1.5)
		var t := str(n)
		var fs := fit_px(t, 30, 18, r.size.x - 50.0, "number")
		var tw := HudDraw.text_width(t, fs, "number")
		var x := r.get_center().x - (tw + 34.0) * 0.5
		draw_gem(b, Vector2(x + 13.0, 30.0), 12.0, 1.0 if not b.disabled else 0.4)
		HudDraw.text(b, t, Vector2(x + 34.0, 30.0), fs, UI.TEXT if not b.disabled else UI.TEXT_DIM, 0, 0, "number")
		HudDraw.text(b, under, Vector2(r.get_center().x, 62.0), fit_px(under, 16, 11, r.size.x - 14.0, "heavy"),
			(UI.ACCENT if lit else UI.TEXT_DIM) if not b.disabled else UI.BAD.lightened(0.25), 1, 0, "heavy"))
	b.pressed.connect(func() -> void: Audio.play("ui_select", -6.0))
	return b


## The largest font size from `size` down to `smallest` at which `t` is at most `w` px wide (drawn
## with HudDraw).
static func fit_px(t: String, size: int, smallest: int, w: float, kind: String) -> int:
	var fs := size
	while fs > smallest and HudDraw.text_width(t, fs, kind) > w:
		fs -= 1
	return fs


static func _send_withdraw(lobby: Lobby, upi: String, amount: int) -> void:
	open_withdraw(lobby, upi)
	var m := lobby.dialogs.modal
	var note := m.find_child("WithdrawNote", true, false) as Label
	var go := m.find_child("WithdrawGo", true, false) as Button
	note.text = "SENDING..."
	note.add_theme_color_override("font_color", UI.ACCENT)
	go.set_meta("sending", true)                 # (greyed until the answer, whatever changes meanwhile)
	go.disabled = true
	Server.withdraw(upi, amount, func(ok: bool, data: Dictionary, err: String) -> void:
		if not is_instance_valid(note):
			return
		go.set_meta("sending", false)
		go.disabled = false
		if not ok:
			if err in ["maintenance", "off"]:
				open_withdraw(lobby, upi)          # (the page says why now: NOT AVAILABLE RIGHT NOW)
				return
			note.text = ServerApi.withdraw_err(err, data)   # (402 "buy": how much to buy first)
			note.add_theme_color_override("font_color", UI.BAD.lightened(0.2))
			return
		withdraw_done(lobby, String(data.get("wid", "")), int(data.get("amount", amount)), upi))


## The request went (WithdrawDone): REQUEST SENT, its ID (WithdrawId), the UPI ID (WithdrawTo), the
## diamonds and their rupees (WithdrawCoins), its state REQUESTED (WithdrawState), what happens now;
## TRANSACTIONS (WithdrawTx: its WITHDRAWALS) and DONE (WithdrawOk: the COINS page).
static func withdraw_done(lobby: Lobby, wid: String, amount: int, upi: String) -> void:
	var page := lobby.dialogs.open_page("WITHDRAW", false)
	lobby.dialogs.modal.set_meta("on_back", open_page.bind(lobby, "win"))
	var body := page.body as VBoxContainer
	var p := PanelContainer.new()
	p.name = "WithdrawDone"
	p.size_flags_horizontal = Control.SIZE_SHRINK_CENTER
	p.size_flags_vertical = Control.SIZE_EXPAND | Control.SIZE_SHRINK_CENTER
	p.add_theme_stylebox_override("panel", UI.chamfer(UI.PANEL, 14, 2, GEM_BLUE, 28.0, ["tl", "br"]))
	body.add_child(p)
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 12)
	p.add_child(v)
	var head := HBoxContainer.new()
	head.add_theme_constant_override("separation", 14)
	v.add_child(head)
	head.add_child(gem_icon(48.0))
	var title := UI.label("REQUEST SENT", 32, GEM_BLUE, "heavy")
	title.name = "WithdrawSent"
	title.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	head.add_child(title)
	var grid := GridContainer.new()
	grid.columns = 2
	grid.add_theme_constant_override("h_separation", 28)
	grid.add_theme_constant_override("v_separation", 8)
	v.add_child(grid)
	for r: Array in [["REQUEST ID", wid if wid != "" else "-", "WithdrawId"], ["UPI ID", upi, "WithdrawTo"]]:
		grid.add_child(UI.label(String(r[0]), 17, UI.TEXT_DIM, "bold"))
		var val := UI.label(String(r[1]), 21, UI.TEXT, "number" if String(r[2]) == "WithdrawId" else "heavy")
		val.name = String(r[2])
		grid.add_child(val)
	grid.add_child(UI.label("AMOUNT", 17, UI.TEXT_DIM, "bold"))
	grid.add_child(gem_line("%d DIAMONDS  =  ₹%d" % [amount, amount * ServerApi.DIAMOND_INR], 21, UI.TEXT, "WithdrawCoins"))
	grid.add_child(UI.label("STATE", 17, UI.TEXT_DIM, "bold"))
	var stp := status_pill(ServerApi.wd_state_text("requested"))
	stp.name = "WithdrawState"
	grid.add_child(stp)
	var t := UI.label("The game's operator checks it and pays it by hand to this UPI ID. TRANSACTIONS shows when it is PAID.", 17, UI.TEXT, "semi")
	t.name = "WithdrawNext"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(560, 0)
	v.add_child(t)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_END
	row.add_theme_constant_override("separation", 12)
	v.add_child(row)
	var txb := UI.button("TRANSACTIONS", 20, "light", Vector2(240, UI.TOUCH_MIN))
	txb.name = "WithdrawTx"
	txb.pressed.connect(func() -> void:
		tx_filter = "withdrawals"
		open_tx(lobby))
	row.add_child(txb)
	var done := UI.button("DONE", 22, "primary", Vector2(200, UI.TOUCH_MIN))
	done.name = "WithdrawOk"
	done.pressed.connect(open_page.bind(lobby, "win"))
	row.add_child(done)


# ---------------------------------------------------------------- not enough coins

## NOT ENOUGH COINS (NoCoins): what this player has in both wallets (NoCoinsHave) and what the room
## asks (`need`: 0 when not known), CANCEL (also X, back: `back`) and ADD COINS (NoCoinsAdd: the
## COINS page).
static func not_enough(lobby: Lobby, need := 0, back := Callable()) -> void:
	var v := lobby.dialogs.open_modal("NOT ENOUGH COINS", 660.0)
	v.name = "NoCoins"
	if back.is_valid():
		lobby.dialogs.modal.set_meta("on_back", back)
	var have := HBoxContainer.new()
	have.name = "NoCoinsHave"
	have.add_theme_constant_override("separation", 26)
	v.add_child(have)
	have.add_child(UI.label("YOU HAVE", 20, UI.TEXT_DIM, "heavy"))
	have.add_child(coin_line("%s COINS" % deposit_text(), 24, UI.TEXT, "NoCoinsHaveCoins"))
	have.add_child(gem_line("%s DIAMONDS" % win_text(), 24, GEM_BLUE, "NoCoinsHaveGems"))
	var t := UI.label("This room's entry fee is %d coins. Entry fees use your coins first, then your diamonds. Add coins with any UPI app, then join." % need if need > 0
		else "Entry fees use your coins first, then your diamonds. Add coins with any UPI app, then try again.", 19, UI.TEXT, "semi")
	t.name = "NoCoinsText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(580, 0)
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
	add.pressed.connect(func() -> void: open_page(lobby))
	row.add_child(add)


## Whether this player is known to have fewer coins than `fee` (both wallets: an entry fee takes
## the coins first, then the diamonds; an unknown count never stops it: the server says so then).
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


## What RESTORE COINS says while this account is in a paid room (restore_wait_text: CoinsRestoreWait
## under it greyed, and RestoreNote when the server refused it: 409 "busy" {mine: true}): its fee is
## held there until the room ends or the player leaves it. RESTORE_MINE for a room this phone shows
## (made or joined here: Server.paid; it can be left), RESTORE_HELD_FMT for one only the server knows
## (Server.active_tid alone: the app was started again since, or its /leave or /cancel got no answer;
## nothing to leave here): the server lets the fee go when that room ends, at the latest
## ServerApi.OPEN_MAX_MS after it was made or MATCH_MAX_MS after its START.
const RESTORE_MINE := "YOU ARE IN A PAID ROOM: LEAVE IT, OR WAIT FOR ITS MATCH TO END, THEN RESTORE"
const RESTORE_HELD_FMT := "A PAID ROOM STILL HOLDS YOUR ENTRY FEE: WAIT UNTIL THE SERVER CLOSES IT (%d MINUTES AT MOST), THEN RESTORE"
## COINS RESTORED's line when this phone's own welcome bonus went back (restored_text).
const BONUS_BACK_FMT := "This phone's welcome bonus (%d %s) went back: one welcome bonus per player."


## RESTORE_MINE, or the room only the server knows of (RESTORE_HELD_FMT with the longest a room holds
## a fee: an open one is refunded OPEN_MAX_MS after it was made, a started one settled MATCH_MAX_MS
## after its START at the latest).
static func restore_wait_text() -> String:
	if not Server.paid.is_empty():
		return RESTORE_MINE
	return RESTORE_HELD_FMT % (maxi(ServerApi.OPEN_MAX_MS, ServerApi.MATCH_MAX_MS) / 60000)


## ACCOUNT: the player ID, the recovery code while it is kept here (I SAVED IT), RESTORE COINS: greyed
## while this account is in a paid room (Server.in_paid_room: the server would refuse it, 409 "busy"
## {mine: true}), why under it (CoinsRestoreWait: restore_wait_text).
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
			lobby.dialogs.confirm("SAVED YOUR CODE?", "The code is shown only here, once. Without it, coins and diamonds cannot move to a new phone.",
				"I SAVED IT", func() -> void:
					ServerApi.drop_recovery()
					Server.account_changed.emit()
					open_page(lobby), open_page.bind(lobby)))
		top.add_child(saved)
		var why := UI.label("Write it down to keep your coins and diamonds on a new phone: RESTORE COINS there takes it. It is never sent anywhere.", 14, UI.TEXT, "semi")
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
	restore.disabled = Server.in_paid_room()
	restore.pressed.connect(func() -> void: restore_popup(lobby))
	rrow.add_child(restore)
	if restore.disabled:
		var wait := UI.label(restore_wait_text(), 15, UI.ACCENT, "bold")
		wait.name = "CoinsRestoreWait"
		wait.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		col.add_child(wait)


## RESTORE COINS: the old phone's recovery code (ABCD-EFGH-JKLM), then /v1/recover: its coins and
## diamonds move onto this account (the old one closes; a code works once). RestoreFollow sends it
## and keeps the popup until the answer (RESTORING...: the server moves the coins whatever the phone
## does meanwhile), then COINS RESTORED (show_restored) or why not (restore_error). Nodes:
## RestoreCode, RestoreGo, RestoreNote, ConfirmCancel, RestoreFollow.
static func restore_popup(lobby: Lobby) -> void:
	var v := lobby.dialogs.open_modal("RESTORE COINS", 680.0, true)
	var modal := lobby.dialogs.modal
	modal.set_meta("on_back", open_page.bind(lobby))
	var t := UI.label("Type the recovery code of your old phone: its coins and diamonds move onto this phone, and the old account closes.", 18, UI.TEXT, "semi")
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
	le.add_theme_stylebox_override("read_only", UI.box(Color(0, 0, 0, 0.5), 0, 0, Color.TRANSPARENT, 12.0))   # (RESTORING...: the same box, the code greyed)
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
	var follow := RestoreFollow.new()
	follow.name = "RestoreFollow"
	follow.lobby = lobby
	follow.modal = modal
	follow.field = le
	follow.note = note
	follow.locks = [go, cancel]
	follow.close_x = modal.find_child("Close", true, false) as BaseButton
	v.add_child(follow)
	Server.restored_ready.connect(follow.on_restored)        # (a node of the popup: let go with it)
	go.pressed.connect(follow.send)
	le.text_submitted.connect(follow.send.unbind(1))


## RESTORE COINS's popup and its /v1/recover (RestoreFollow, a node of the popup: it goes with it, and
## so do Server's calls to it). While the call is out (RESTORING...) the popup stays as it is:
## RESTORE, CANCEL and the X greyed, the code not editable, back does nothing (stay): the server moves
## the coins whatever the phone does meanwhile, so the player is never left on a page whose coins
## change with no word. The answer: COINS RESTORED in the popup's place (show_restored: Server keeps
## it for the bare lobby when the popup is gone by then), else why not (restore_error) and the popup
## usable again. A restore whose answer never came but that the ledger shows later
## (Server.restored_ready) says COINS RESTORED here too while the popup is open.
class RestoreFollow extends Node:
	var lobby: Lobby
	var modal: Control
	var field: LineEdit
	var note: Label
	var locks: Array = []
	var close_x: BaseButton             # the header's X
	var _out := false

	func send() -> void:
		if _out:
			return                          # (ENTER again while RESTORING...)
		var code := ServerApi.clean_code(field.text)
		if code == "":
			note.text = "THE CODE HAS 12 LETTERS, LIKE ABCD-EFGH-JKLM"
			return
		_lock(true)
		note.text = "RESTORING..."
		Server.recover(code, answered)

	func answered(ok: bool, data: Dictionary, err: String) -> void:
		_lock(false)
		if not _open():
			return
		if not Server.restored.is_empty():
			LobbyCoins.show_restored(lobby)     # (this restore's, or one before it whose answer never came)
		elif not ok:
			note.text = LobbyCoins.restore_error(err, data)

	func on_restored() -> void:
		if _open() and not _out:
			LobbyCoins.show_restored(lobby)

	func _open() -> bool:
		return is_inside_tree() and is_instance_valid(modal) and lobby.dialogs.modal == modal and not modal.is_queued_for_deletion()

	func _lock(on: bool) -> void:
		_out = on
		for b: Variant in locks:
			if is_instance_valid(b) and b is BaseButton:
				(b as BaseButton).disabled = on
		if is_instance_valid(close_x):
			close_x.disabled = on
			close_x.modulate.a = 0.35 if on else 1.0     # (it draws its own X: no greyed look of its own)
		if is_instance_valid(field):
			field.editable = not on
		if is_instance_valid(modal):
			modal.set_meta("on_back", LobbyCoins.stay if on else LobbyCoins.open_page.bind(lobby))


## A popup's back that does nothing (RESTORE COINS while its call is out).
static func stay() -> void:
	pass


## COINS RESTORED (Server.take_restored: said once): the coins and diamonds on this phone now and,
## when this phone's welcome bonus went back with them, a line that says so (restored_text). In the
## RESTORE popup's place when it is still open, else over the bare lobby (process).
static func show_restored(lobby: Lobby) -> void:
	var r := Server.take_restored()
	if r.is_empty():
		return
	lobby.dialogs.notice("COINS RESTORED", restored_text(int(r.get("coins", 0)), int(r.get("bonus_back", 0))))


## What COINS RESTORED says: the coins and diamonds on this phone now (`coins`, in all) and, when the
## server gave this phone's own welcome bonus back (`bonus_back`, recover's answer: one welcome bonus
## per player), a line that says so: no coins that seem to vanish.
static func restored_text(coins: int, bonus_back: int) -> String:
	var t := "Your coins and diamonds are on this phone now: %d in all." % coins
	if bonus_back > 0:
		t += "\n" + BONUS_BACK_FMT % [bonus_back, "coin" if bonus_back == 1 else "coins"]
	return t


## What RESTORE COINS says when the server did not move the coins: CODE NOT FOUND, THIS IS YOUR OWN
## CODE, the old account in a live challenge ("busy"), this account in one ("busy" with mine in the
## answer `data`: its fee is held there, restore_wait_text), a maintenance (NOT AVAILABLE RIGHT NOW
## and the server's text), the server's own words, or no answer; any other answer: the code did not
## work.
static func restore_error(err: String, data := {}) -> String:
	if err == "busy":
		var mine: bool = data.get("mine") is bool and bool(data.mine)
		return restore_wait_text() if mine else "THAT PHONE IS IN A PAID CHALLENGE: TRY AGAIN WHEN ITS MATCH IS OVER"
	if err in ["maintenance", "off"]:
		return Server.err_why(err)
	if err == "net" or ServerApi.ERR_TEXT.has(err):
		return ServerApi.err_text(err)
	return "THAT CODE DID NOT WORK"


# ---------------------------------------------------------------- paid challenges

## What happens to a paid room's fees (the ENTRY FEE question says it under the fee and the pool).
const FEE_RULES := "The winners share the prize pool as diamonds. Every fee comes back if the match does not start or no result is agreed."


## A paid room's fee and what happens to it (the room page's PAID chip).
static func fee_text(fee: int) -> String:
	return "ENTRY FEE %d COINS. %s" % [fee, FEE_RULES]


## What the diamonds pay of a fee the coins do not cover (the server takes the coins first, then the
## diamonds): "" when the coins cover it, or when the wallets are not known.
static func fee_split_text(fee: int) -> String:
	var dep := Server.deposit_coins
	if Server.coins < 0 or fee <= 0 or dep >= fee:
		return ""
	if dep == 0:
		return "You have no coins: the fee comes from your diamonds."
	return "The fee takes your %d coins and %d diamonds." % [dep, fee - dep]


## Before a paid room is joined: its fee in coins (FeeHead), the prize pool in diamonds (FeePool),
## what happens to the fees and, when the coins do not cover the fee, what the diamonds pay
## (FeeText), the room and this player's wallets (FeeLine); CANCEL (also X, back: `back`) or JOIN
## (on_ok). The wallets followed while it is open (FeeFollow): fee_fill, or NOT ENOUGH COINS once
## they no longer cover the fee.
static func confirm_fee(lobby: Lobby, card: Dictionary, on_ok: Callable, back := Callable()) -> void:
	var fee := int(card.get("fee", 0))
	if short_of(fee):
		not_enough(lobby, fee, back)
		return
	var v := lobby.dialogs.open_modal("PAID CHALLENGE", 720.0)
	lobby.dialogs.modal.name = "Modal"
	if back.is_valid():
		lobby.dialogs.modal.set_meta("on_back", back)
	lobby.dialogs.modal.set_meta("rooms_live", true)        # (the list behind it stays live)
	var top := HBoxContainer.new()
	top.add_theme_constant_override("separation", 30)
	v.add_child(top)
	top.add_child(coin_line("ENTRY FEE %d COINS" % fee, 26, UI.ACCENT, "FeeHead"))
	top.add_child(gem_line("PRIZE POOL UP TO %d DIAMONDS" % ServerApi.pool(fee, int(card.get("size", 1))), 22, GEM_BLUE, "FeePool"))
	var t := UI.label("", 19, UI.TEXT, "semi")
	t.name = "FeeText"
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(640, 0)
	v.add_child(t)
	var l := UI.label("", 16, UI.TEXT_DIM, "bold")
	l.name = "FeeLine"
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.custom_minimum_size = Vector2(640, 0)
	v.add_child(l)
	fee_fill(v, card)
	var follow := FeeFollow.new()
	follow.name = "FeeFollow"
	follow.lobby = lobby
	follow.box = v
	follow.card = card
	follow.back = back
	v.add_child(follow)
	Server.coins_changed.connect(follow.later.unbind(1))     # (a node of the question: let go with it)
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


## The fee question's parts that follow the wallets: what happens to the fees and what the diamonds
## pay of it (FeeText: the fee itself is on the line above, not said twice), the room and the wallets
## (FeeLine).
static func fee_fill(box: Control, card: Dictionary) -> void:
	var split := fee_split_text(int(card.get("fee", 0)))
	(box.find_child("FeeText", true, false) as Label).text = FEE_RULES + (" " + split if split != "" else "")
	(box.find_child("FeeLine", true, false) as Label).text = "%s  ·  YOU HAVE %s COINS AND %s DIAMONDS" % [
		String(card.get("name", "PAID ROOM")).to_upper(), deposit_text(), win_text()]


## Keeps the fee question in step with the wallets (once a frame at most): fee_fill, or NOT ENOUGH
## COINS in its place once they no longer cover the fee (as when it opens). It goes with the question.
class FeeFollow extends Node:
	var lobby: Lobby
	var box: Control
	var card: Dictionary
	var back: Callable
	var _asked := false

	func later() -> void:
		if not _asked:
			_asked = true
			fill.call_deferred()

	func fill() -> void:
		_asked = false
		if not is_inside_tree() or not is_instance_valid(box):
			return
		var fee := int(card.get("fee", 0))
		if LobbyCoins.short_of(fee):
			LobbyCoins.not_enough(lobby, fee, back)
		else:
			LobbyCoins.fee_fill(box, card)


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


## Every frame (LobbyFriends.process): over a bare lobby, with this phone free, COINS RESTORED that
## its popup could not say (gone before the answer came, or a restore whose answer never came: the
## ledger showed it), then the welcome bonus (once; never while a restore's outcome is not known:
## Server.restore_pending, it may give that bonus back), then the next invite (one at a time: its
## popup is the open one meanwhile; none while paid rooms are closed or the game needs an update).
static func process(lf: LobbyFriends) -> void:
	if Server.restored.is_empty() and Server.bonus_due.is_empty() and Server.invites.is_empty():
		return
	if not lobby_bare(lf.lobby):
		return
	var busy := busy_for_invites(lf.lobby)
	if not Server.restored.is_empty():
		if not busy:
			show_restored(lf.lobby)
		return
	if not Server.bonus_due.is_empty() and not Server.restore_pending():
		if not busy:
			show_bonus(lf.lobby)
		return
	if Server.update_needed() or Server.closed_why("paid") != "":
		return
	var card := Server.next_invite(busy)
	if not card.is_empty():
		show_invite(lf, card)


## The WELCOME BONUS's rule (BonusRule): RESTORE COINS from an old phone that had its own gives this
## account's back (the server's recover: one welcome bonus per player).
const BONUS_RULE := "One welcome bonus per player: if you RESTORE COINS from an old phone that had one, you keep that phone's bonus and this one goes back."


## The WELCOME BONUS (WelcomeBonus): a pile of coins, "+10 COINS" (BonusAmount: the ledger row's
## amount), what they are for (BonusText), one per player (BonusRule), OK (BonusOk). Shown once:
## Server.bonus_shown keeps it as seen.
static func show_bonus(lobby: Lobby) -> void:
	var n := int(Server.bonus_due.get("d", 0))
	Server.bonus_shown()
	if n <= 0:
		return
	Audio.play("ui_select", 0.0)
	var v := lobby.dialogs.open_modal("WELCOME BONUS", 600.0)
	v.name = "WelcomeBonus"
	var art := Control.new()
	art.name = "BonusArt"
	art.custom_minimum_size = Vector2(0, 118)
	art.mouse_filter = Control.MOUSE_FILTER_IGNORE
	art.draw.connect(func() -> void:
		var c := Vector2(art.size.x * 0.5, 104.0)
		art.draw_texture_rect(UI.radial_glow(Color(1.0, 0.78, 0.2, 0.35)), Rect2(c.x - 130, -10, 260, 140), false)
		draw_pile(art, c, 2, 20.0))
	v.add_child(art)
	var amt := UI.label("+%d COINS" % n, 46, UI.ACCENT, "heavy")
	amt.name = "BonusAmount"
	amt.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	v.add_child(amt)
	var t := UI.label("A welcome gift for your account: coins for the entry fees of PAID CUSTOM rooms, where the winners get diamonds.", 19, UI.TEXT, "semi")
	t.name = "BonusText"
	t.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	t.custom_minimum_size = Vector2(540, 0)
	v.add_child(t)
	var rule := UI.label(BONUS_RULE, 16, UI.TEXT_DIM, "semi")
	rule.name = "BonusRule"
	rule.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	rule.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	rule.custom_minimum_size = Vector2(540, 0)
	v.add_child(rule)
	var row := HBoxContainer.new()
	row.alignment = BoxContainer.ALIGNMENT_CENTER
	v.add_child(row)
	var ok := UI.button("OK", 22, "primary", Vector2(220, UI.TOUCH_MIN))
	ok.name = "BonusOk"
	ok.pressed.connect(lobby.dialogs.close_modal)
	row.add_child(ok)


## A host's INVITE ALL ONLINE (PaidInvite): who invites, the room, its team size, ENTRY (coins) and
## the PRIZE POOL (diamonds); JOIN (the fee asked first: LobbyFriends.join_invite), LATER (also X
## and back: it is not shown again) or MUTE (PAID CHALLENGE INVITES off: none shows any more;
## Settings > ONLINE turns them on again).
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
	grid.add_child(UI.label("PRIZE POOL", 17, UI.TEXT_DIM, "bold"))
	grid.add_child(gem_line("UP TO %d DIAMONDS" % ServerApi.pool(fee, size), 19, GEM_BLUE, "InvitePool"))     # (an open room: every place's fee at most)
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
