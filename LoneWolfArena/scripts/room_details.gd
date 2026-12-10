class_name RoomDetails
extends Button
## VIEW DETAILS: everything about a CUSTOM ROOM seen from outside, without joining it (the owner's
## wish: a PAID CUSTOM room shows ALL its settings and details from outside). A PAID CUSTOM card's
## VIEW DETAILS opens it, and so does a tap on the rest of that card (RoomList.paid_row) or on a free
## room's row (RoomList.row: the same sheet without the money). It lies over the CUSTOM ROOM page
## (the live list goes on under it); a tap outside it, its X and Android back close it.
## It shows: the room's name, its ID and its host; the map (CARGO CAGE) with the mode, the team size
## and whether it has a password; a paid room's ENTRY FEE in coins, its PRIZE POOL in diamonds (UP
## TO the fees of every place before START, the server's pot once it started: pool_words) and
## how the winners share it (share_text: the server keeps no part of it), and that every fee comes
## back when the match does not start or no result is agreed; the places (n / all), each with its
## player's name (a paid room: the players who paid, from the server's page; a free room: its host,
## then PLAYER for each other place taken) or OPEN; how long until a paid room closes; every rule
## the host set (RoomRules.table: all eleven, each value in words, what is off CLASSIC in yellow; an
## older host's summary or a typed text as it came); this player's coins and diamonds, and JOIN with
## the fee on it.
## LIVE: every TICK_S it looks at the room again: the list this phone has (Server.open_list, asked
## again every RoomList.PAID_POLL_MS; a free room: its card in NetRooms) and, for a paid room, the
## server's page every POLL_S, and at once when the list's count of its players changed
## (ServerApi.fetch_challenge: the names and the state). A room that
## fills says ROOM FULL, one whose match started MATCH STARTED (a free room's: PLAYING A MATCH), one
## that closed (called off, timed out, its card gone) ROOM CLOSED, paid rooms the server closed NOT
## AVAILABLE RIGHT NOW: the state chip at its top, the note at its foot and JOIN say so and JOIN
## stops; a place that frees again opens JOIN again. A label's text is set only when it changes.
## Node names: RoomDetails (this: the dim outside), DetailsPanel, DetailsMark, DetailsName,
## DetailsIdHost, DetailsStateChip (DetailsState), DetailsClose, DetailsMap, DetailsMode,
## DetailsSize, DetailsPassword, DetailsEntry, DetailsPoolHead, DetailsPool, DetailsShare, DetailsRefund (a free room:
## DetailsFree), DetailsPlayers, DetailsSlot_<i> (its Name and Host labels), DetailsRules (the table:
## RuleKey_<key> / RuleValue_<key>) or DetailsRulesText, DetailsRulesHint, DetailsWallet
## (DetailsCoins, DetailsGems), DetailsNote, DetailsJoin.

const W_MAX := 1180.0
const MAP_SIZE := Vector2(260, 128)
const MONEY_W := 320.0
const KEY_W := 104.0
const SLOT_H := 38.0
const TICK_S := 1.0
const POLL_S := 8.0
const OPEN_GREEN := Color(0.38, 0.86, 0.44)
const RULES_TEXT_MAX := 300
## What the state chip and JOIN say of a room that cannot be joined now.
const STATE_WORDS := {"full": "ROOM FULL", "started": "MATCH STARTED", "playing": "PLAYING A MATCH", "closed": "ROOM CLOSED",
	"update": "HOST MUST UPDATE", "mine": "YOUR ROOM", "shut": "NOT AVAILABLE RIGHT NOW"}
## ... and the note at its foot (paid rooms closed by the server: the server's own words).
const STATE_NOTES := {"full": "Every place is taken. If one frees up, JOIN opens again.",
	"started": "Its match has started: it cannot be joined any more.",
	"playing": "Its match is being played. Join when it is over.",
	"closed": "This room has closed.",
	"update": "Its host plays an older version of the game: it cannot be joined from here.",
	"mine": "This is your own room."}

var lf: LobbyFriends
var paid := false
var room := {}              # the room as listed now: a PAID CUSTOM CARD (ServerApi.clean_card) or a NetRooms card
var page := {}              # a paid room: the server's page (ServerApi.details_page), {} until it answered
var state := ""             # open, full, started, playing, closed, update, mine, shut
var _listed := true         # a paid room: in the last list read since this opened
var _gone := false          # a free room: its card left NetRooms
var _seen: Array = []       # a paid room: the list last read here (Server.open_list: a new Array at each answer)
var _poll_at := 0          # a paid room: when its page is asked next (Time.get_ticks_msec: a slow frame does not stretch it)
var _asking := false
var _back_was: Variant = null
var _holder: Control
var _chip: PanelContainer
var _chip_l: Label
var _count_l: Label
var _slots: Array = []      # per place: [Name label, Host label, person icon]
var _join: Button
var _join_face: Control
var _join_word: Label
var _join_money: Array[Control] = []     # the coin and the fee on JOIN
var _note: Label
var _coins_l: Label
var _gems_l: Label
var _pool_head: Label        # a paid room's PRIZE POOL (UP TO while it is open), its diamonds, how they are shared
var _pool_l: Label
var _share_l: Label


## VIEW DETAILS of a PAID CUSTOM card over the CUSTOM ROOM page (null when no page is open).
static func open_paid(friends: LobbyFriends, card: Dictionary) -> RoomDetails:
	return _open(friends, card, true)


## The same sheet for a free room's row (its NetRooms card).
static func open_free(friends: LobbyFriends, e: Dictionary) -> RoomDetails:
	return _open(friends, e, false)


static func _open(friends: LobbyFriends, r: Dictionary, is_paid: bool) -> RoomDetails:
	var holder := friends.lobby.dialogs.modal if friends and friends.lobby and friends.lobby.dialogs else null
	if holder == null or not is_instance_valid(holder) or r.is_empty():
		return null
	var old := holder.find_child("RoomDetails", false, false) as RoomDetails
	if old:
		old.close(true)
		holder.remove_child(old)     # (its name is the new one's)
	Audio.play("ui_click", -4.0)
	var d := RoomDetails.new()
	d.lf = friends
	d.paid = is_paid
	d.room = r.duplicate()
	d._build(holder)
	return d


## Closes the sheet (a tap outside it, its X, Android back, JOIN): the page's own way back again.
func close(quiet := false) -> void:
	if is_queued_for_deletion():
		return
	if not quiet:
		Audio.play("ui_click", -6.0)
	if _holder and is_instance_valid(_holder):
		if _back_was is Callable:
			_holder.set_meta("on_back", _back_was)
		elif _holder.has_meta("on_back"):
			_holder.remove_meta("on_back")
	queue_free()


# ---------------------------------------------------------------- what it says (tests read these)

## A paid room's state: "shut" (paid rooms closed by the server: `shut` is why), "mine" (this phone
## hosts it: `me`), "started" (its match is on: the server's page), "closed" (the page says it ended,
## was called off or is not known; or it is no longer in a list read after it was, `listed`, while
## the page does not say it is open; or its time ran out), "full" (every place taken), else "open".
## now_ms: the server's clock.
static func paid_state(c: Dictionary, pg: Dictionary, listed: bool, now_ms: int, shut: String, me: String) -> String:
	if shut != "":
		return "shut"
	if me != "" and String(c.get("host", "")) == me:
		return "mine"
	var st := String(pg.get("state", ""))
	if st == "started":
		return "started"
	if st in ["done", "refunded", "gone"] or (not listed and st != "open") or left_ms(c, pg, now_ms) == 0:
		return "closed"
	if int(c.get("paid", 0)) >= int(c.get("total", 2)):
		return "full"
	return "open"


## A free room's state from its live card (`live`, {} when its card left the list): "closed",
## "playing" (its match runs), "full", "update" (an older version's host, NetRooms.SIGNS: it cannot
## prove its answers, or its guns have the numbers before; not joined from here), else "open".
static func free_state(live: Dictionary) -> String:
	if live.is_empty():
		return "closed"
	if bool(live.get("playing", false)):
		return "playing"
	if NetRooms.is_full(live):
		return "full"
	if int(live.get("sv", 1)) < NetRooms.SIGNS:
		return "update"
	return "open"


## A paid room's time left before it closes (ms; -1 when not known): the server's deadline when its
## page said one, else its card's time (ServerApi.time_left).
static func left_ms(c: Dictionary, pg: Dictionary, now_ms: int) -> int:
	var dl := int(pg.get("deadline", 0))
	if dl > 0:
		return maxi(dl - now_ms, 0)
	return ServerApi.time_left(c, now_ms)


## How the winners share a paid room's prize pool: the fees of every place, all of it to the
## winners (the server keeps none): one winner gets it all, a team's winners get the same each.
static func share_text(fee: int, per_team: int) -> String:
	if per_team <= 1:
		return "The winner gets all %d diamonds." % ServerApi.pool(fee, 1)
	return "The winning team shares it: %d diamonds each when every place is taken." % (fee * 2)


## A paid room's prize pool as the sheet says it: [head, diamonds, how they are shared]. Before
## START the pool is the fees of every place, the most it can be (PRIZE POOL UP TO: players who
## leave before it take their fees back); once the server fixed it (`pot` > 0: the fees of the
## players who started), that number. pot -1: not said (an older server).
static func pool_words(fee: int, per_team: int, pot: int) -> Array:
	if pot <= 0:
		return ["PRIZE POOL UP TO", "%d DIAMONDS" % ServerApi.pool(fee, per_team), share_text(fee, per_team)]
	return ["PRIZE POOL", "%d DIAMONDS" % pot,
		("The winner gets all %d diamonds." if per_team <= 1 else "The winning team shares all %d diamonds.") % pot]


## The places of a room as the sheet lists them: one [name, host] a place, name "" for an open
## one. `names` (a paid room's page: the players who paid, the host's first when `host_in`) fill
## the first places, then PLAYER for each place taken since; without names the host's name comes
## first, then PLAYER for each other place taken. taken_n: the places taken now (the newest count).
static func places(total: int, taken_n: int, host: String, names: Array, host_in: bool) -> Array:
	var out: Array = []
	var n := clampi(taken_n, 0, total)
	for i in total:
		if i < mini(names.size(), n):
			out.append([String(names[i]), host_in and i == 0])
		elif i < n:
			var first := i == 0 and names.is_empty()
			out.append([host if first and host != "" else "PLAYER", first])
		else:
			out.append(["", false])
	return out


## A room's name on the sheet (a paid card's as the host typed it, a free card's as listed).
static func room_title(r: Dictionary, is_paid: bool) -> String:
	var t := String(r.get("name", "")).strip_edges().to_upper()
	return t if t != "" else ("PAID ROOM" if is_paid else "CUSTOM ROOM")


## A room's host on the sheet.
static func host_of(r: Dictionary, is_paid: bool) -> String:
	var who := String(r.get("host_name" if is_paid else "host", "")).strip_edges()
	return who if who != "" else "PLAYER"


## A room's rules: its rule table's settings ({} when it has none: an older host's summary, or a
## paid card's typed text: rules_text).
static func rules_of(r: Dictionary, is_paid: bool) -> Dictionary:
	if is_paid:
		return ServerApi.card_rules(r)
	var full: Variant = r.get("full_rules", {})
	return full as Dictionary if full is Dictionary else {}


## The rules as text when there is no table: printable characters, RULES_TEXT_MAX at most.
static func rules_text(r: Dictionary) -> String:
	var out := ""
	for ch in String(r.get("rules", "")).strip_edges():
		out += " " if ch.unicode_at(0) < 32 or ch.unicode_at(0) == 127 else ch
	out = out.strip_edges().left(RULES_TEXT_MAX)
	return out if out != "" else "CLASSIC RULES"


## The places taken now: a paid card's players who paid, a free card's players in the room.
func places_taken() -> int:
	return int(room.get("paid" if paid else "filled", 0))


# ---------------------------------------------------------------- building

func _build(holder: Control) -> void:
	name = "RoomDetails"
	focus_mode = Control.FOCUS_NONE
	UI.full_rect(self)
	for st in ["normal", "hover", "pressed", "hover_pressed", "focus"]:
		add_theme_stylebox_override(st, UI.box(Color(0, 0, 0, 0.62), 0, 0, Color.TRANSPARENT, 0.0))
	pressed.connect(close)
	_holder = holder
	_back_was = holder.get_meta("on_back") if holder.has_meta("on_back") else null
	holder.set_meta("on_back", close)
	holder.add_child(self)
	var w := minf(W_MAX, holder.get_viewport_rect().size.x - 64.0)
	var p := PanelContainer.new()
	p.name = "DetailsPanel"
	p.mouse_filter = Control.MOUSE_FILTER_STOP      # (a tap on the sheet itself does not close it)
	p.add_theme_stylebox_override("panel", UI.chamfer(RoomList.GOLD_DARK if paid else Color(0.07, 0.06, 0.075, 0.98), 14,
		2 if paid else 1, PrizeBanner.GOLD_HI if paid else Color(1, 1, 1, 0.16), 22.0, ["br"]))
	p.anchor_left = 0.5
	p.anchor_right = 0.5
	p.anchor_top = 0.5
	p.anchor_bottom = 0.5
	p.offset_left = -w * 0.5
	p.offset_right = w * 0.5
	p.grow_vertical = Control.GROW_DIRECTION_BOTH
	add_child(p)
	p.draw.connect(func() -> void: p.draw_rect(Rect2(0, 0, 84, 3), UI.ACCENT))
	var v := VBoxContainer.new()
	v.add_theme_constant_override("separation", 12)
	p.add_child(v)
	_build_head(v)
	var body := HBoxContainer.new()
	body.add_theme_constant_override("separation", 26)
	v.add_child(body)
	body.add_child(_map_column())
	body.add_child(_money_column())
	body.add_child(_players_column())
	_build_rules(v)
	_build_foot(v)
	var t := Timer.new()
	t.wait_time = TICK_S
	t.autostart = true
	t.timeout.connect(_tick)
	add_child(t)
	if paid:
		_seen = Server.open_list
		_ask_page()
	_show()


## The head: our PAID mark (a paid room), the name, ROOM ID and HOST, the state chip and X.
func _build_head(v: VBoxContainer) -> void:
	var head := HBoxContainer.new()
	head.add_theme_constant_override("separation", 14)
	v.add_child(head)
	if paid:
		var mark := Control.new()
		mark.name = "DetailsMark"
		mark.custom_minimum_size = Vector2(60, 60)
		mark.mouse_filter = Control.MOUSE_FILTER_IGNORE
		mark.draw.connect(func() -> void:
			PrizeBanner.draw_paid_icon(mark, mark.size * 0.5, 52.0, PrizeBanner.glint_at(Time.get_ticks_msec(), PrizeBanner.GLINT_S)))
		PrizeBanner.glint_on(mark)
		head.add_child(mark)
	var tv := VBoxContainer.new()
	tv.add_theme_constant_override("separation", 0)
	tv.alignment = BoxContainer.ALIGNMENT_CENTER
	tv.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	head.add_child(tv)
	var nm := UI.label(room_title(room, paid), 28, UI.TEXT, "heavy")
	nm.name = "DetailsName"
	UI.ellipsis(nm)
	tv.add_child(nm)
	var who := UI.label("ROOM ID %s   ·   HOST %s" % [String(room.get("code", "")), host_of(room, paid)], 17, Color(1, 1, 1, 0.78), "bold")
	who.name = "DetailsIdHost"
	UI.ellipsis(who)
	tv.add_child(who)
	_chip = PanelContainer.new()
	_chip.name = "DetailsStateChip"
	_chip.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_chip.mouse_filter = Control.MOUSE_FILTER_IGNORE
	head.add_child(_chip)
	_chip_l = UI.label("", 19, PrizeBanner.GOLD_HI, "heavy")
	_chip_l.name = "DetailsState"
	_chip.add_child(_chip_l)
	var x := UI.close_button(UI.TOUCH_MIN)
	x.name = "DetailsClose"
	x.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	x.pressed.connect(close.bind(true))
	head.add_child(x)


## The map's picture with its name, then MODE, TEAM SIZE and PASSWORD.
func _map_column() -> VBoxContainer:
	var col := VBoxContainer.new()
	col.add_theme_constant_override("separation", 4)
	col.custom_minimum_size.x = MAP_SIZE.x
	var pic := Control.new()
	pic.name = "DetailsMap"
	pic.custom_minimum_size = MAP_SIZE
	pic.clip_contents = true
	pic.mouse_filter = Control.MOUSE_FILTER_IGNORE
	col.add_child(pic)
	var art := UI.texture("mode_lonewolf.jpg")
	if art:
		pic.add_child(UI.cover(art))
	var strip := ColorRect.new()
	strip.color = Color(0, 0, 0, 0.66)
	strip.mouse_filter = Control.MOUSE_FILTER_IGNORE
	strip.anchor_top = 1.0
	strip.anchor_right = 1.0
	strip.anchor_bottom = 1.0
	strip.offset_top = -28.0
	pic.add_child(strip)
	var mn := UI.label(RoomList.MAP_NAME, 16, UI.TEXT, "heavy")
	mn.name = "DetailsMapName"
	UI.full_rect(mn)
	mn.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	mn.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	strip.add_child(mn)
	pic.draw.connect(func() -> void: pic.draw_rect(Rect2(Vector2.ZERO, pic.size), Color(1, 1, 1, 0.2), false, 1.0))
	var per := int(room.get("size", 1))
	col.add_child(_info_row("MODE", "LONE WOLF", "DetailsMode"))
	col.add_child(_info_row("TEAM SIZE", "%s  ·  %d VS %d" % [String(RoomList.SIZE_WORD.get(per, "SOLO")), per, per], "DetailsSize"))
	var pw := _info_row("PASSWORD", "YES" if bool(room.get("pw", false)) else "NO", "DetailsPassword")
	if bool(room.get("pw", false)):
		var lock := Control.new()
		lock.custom_minimum_size = Vector2(24, 24)
		lock.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		lock.mouse_filter = Control.MOUSE_FILTER_IGNORE
		lock.draw.connect(func() -> void: RoomList.draw_lock(lock, lock.size * 0.5 + Vector2(0, 1), UI.TEXT))
		pw.add_child(lock)
		pw.move_child(lock, 1)
	col.add_child(pw)
	return col


## A row of the map's column: its key, dim, and its value.
func _info_row(key: String, value: String, node_name: String) -> HBoxContainer:
	var h := HBoxContainer.new()
	h.add_theme_constant_override("separation", 8)
	h.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var k := UI.label(key, 15, UI.TEXT_DIM, "heavy")
	k.custom_minimum_size.x = KEY_W
	k.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	h.add_child(k)
	var val := UI.label(value, 18, UI.TEXT, "heavy")
	val.name = node_name
	val.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	val.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	UI.ellipsis(val)
	h.add_child(val)
	return h


## A paid room's ENTRY FEE (coins), PRIZE POOL (diamonds), how the winners share it and the refund;
## a free room's FREE.
func _money_column() -> VBoxContainer:
	var col := VBoxContainer.new()
	col.add_theme_constant_override("separation", 2)
	col.custom_minimum_size.x = MONEY_W
	col.add_child(UI.label("ENTRY FEE", 15, UI.TEXT_DIM, "heavy"))
	if not paid:
		var free_l := UI.label("FREE", 30, UI.TEXT, "heavy")
		free_l.name = "DetailsFree"
		col.add_child(free_l)
		col.add_child(_wrapped("No entry fee and no prize: just the match.", 16, UI.TEXT_DIM, "DetailsFreeNote", MONEY_W))
		return col
	var fee := int(room.get("fee", 0))
	var per := int(room.get("size", 1))
	col.add_child(LobbyCoins.coin_line("%d COINS" % fee, 30, UI.TEXT, "DetailsEntry"))
	col.add_child(UI.spacer(6))
	var words := pool_words(fee, per, int(page.get("pot", -1)))
	_pool_head = UI.label(String(words[0]), 15, LobbyCoins.GEM_BLUE, "heavy")
	_pool_head.name = "DetailsPoolHead"
	col.add_child(_pool_head)
	var pool_line := LobbyCoins.gem_line(String(words[1]), 30, LobbyCoins.GEM_BLUE, "DetailsPool")
	_pool_l = pool_line.get_node("Text") as Label
	col.add_child(pool_line)
	col.add_child(UI.spacer(6))
	_share_l = _wrapped(String(words[2]), 16, UI.TEXT, "DetailsShare", MONEY_W)
	col.add_child(_share_l)
	col.add_child(_wrapped("No start, or no agreed result: every fee comes back.", 15, UI.TEXT_DIM, "DetailsRefund", MONEY_W))
	return col


func _wrapped(t: String, font_size: int, col: Color, node_name: String, w: float) -> Label:
	var l := UI.label(t, font_size, col, "semi")
	l.name = node_name
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.custom_minimum_size.x = w
	return l


## PLAYERS n / all and a place for each: its player's name (HOST on the host's) or OPEN.
func _players_column() -> VBoxContainer:
	var col := VBoxContainer.new()
	col.name = "DetailsPlayers"
	col.add_theme_constant_override("separation", 8)
	col.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	var top := HBoxContainer.new()
	top.add_theme_constant_override("separation", 12)
	col.add_child(top)
	var k := UI.label("PLAYERS", 15, UI.TEXT_DIM, "heavy")
	k.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	top.add_child(k)
	_count_l = UI.label("", 24, UI.TEXT, "number")
	_count_l.name = "DetailsCount"
	top.add_child(_count_l)
	var grid := GridContainer.new()
	grid.columns = 2
	grid.add_theme_constant_override("h_separation", 10)
	grid.add_theme_constant_override("v_separation", 6)
	col.add_child(grid)
	for i in int(room.get("total", 2)):
		var slot := PanelContainer.new()
		slot.name = "DetailsSlot_%d" % i
		slot.custom_minimum_size = Vector2(0, SLOT_H)
		slot.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		slot.mouse_filter = Control.MOUSE_FILTER_IGNORE
		slot.add_theme_stylebox_override("panel", UI.chamfer(Color(0, 0, 0, 0.38), 6, 1, Color(1, 1, 1, 0.1), 10.0, ["br"]))
		grid.add_child(slot)
		var h := HBoxContainer.new()
		h.add_theme_constant_override("separation", 8)
		h.mouse_filter = Control.MOUSE_FILTER_IGNORE
		slot.add_child(h)
		var ic := UI.icon("v_player", 18.0, UI.TEXT)
		ic.size_flags_vertical = Control.SIZE_SHRINK_CENTER
		h.add_child(ic)
		var who := UI.label("", 17, UI.TEXT, "heavy")
		who.name = "Name"
		who.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		who.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		UI.ellipsis(who)
		h.add_child(who)
		var tag := UI.label("HOST", 14, PrizeBanner.GOLD_HI, "heavy")
		tag.name = "Host"
		tag.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		tag.visible = false
		h.add_child(tag)
		_slots.append([who, tag, ic])
	return col


## RULES: the whole rule table (off CLASSIC in yellow), or the rules as text when there is no table.
func _build_rules(v: VBoxContainer) -> void:
	var rules := rules_of(room, paid)
	var team := int(room.get("size", 1)) > 1
	var top := HBoxContainer.new()
	top.add_theme_constant_override("separation", 12)
	v.add_child(top)
	var sec := UI.section("RULES", 18)
	sec.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	top.add_child(sec)
	var hint := UI.label("", 15, UI.TEXT_DIM, "semi")
	hint.name = "DetailsRulesHint"
	hint.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	top.add_child(hint)
	if rules.is_empty():
		var t := UI.label(rules_text(room), 18, UI.TEXT, "bold")
		t.name = "DetailsRulesText"
		t.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
		t.custom_minimum_size.x = 600.0
		v.add_child(t)
		hint.text = "AS THE ROOM LISTS THEM"
		return
	var g := RoomPage.rule_grid(rules, team)
	g.name = "DetailsRules"
	g.add_theme_constant_override("h_separation", 18)
	v.add_child(g)
	hint.text = "CLASSIC RULES" if RoomRules.is_classic(rules, team) else "YELLOW: CHANGED FROM CLASSIC"


## The foot: this player's coins and diamonds (a paid room), the note, JOIN.
func _build_foot(v: VBoxContainer) -> void:
	var foot := HBoxContainer.new()
	foot.add_theme_constant_override("separation", 18)
	v.add_child(foot)
	var left := VBoxContainer.new()
	left.add_theme_constant_override("separation", 2)
	left.alignment = BoxContainer.ALIGNMENT_CENTER
	left.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	foot.add_child(left)
	if paid:
		var wallet := HBoxContainer.new()
		wallet.name = "DetailsWallet"
		wallet.add_theme_constant_override("separation", 18)
		left.add_child(wallet)
		var have := UI.label("YOU HAVE", 15, UI.TEXT_DIM, "heavy")
		have.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
		wallet.add_child(have)
		var cl := LobbyCoins.coin_line("", 22, UI.TEXT, "DetailsCoins")
		wallet.add_child(cl)
		_coins_l = cl.get_node("Text") as Label
		var gl := LobbyCoins.gem_line("", 22, LobbyCoins.GEM_BLUE, "DetailsGems")
		wallet.add_child(gl)
		_gems_l = gl.get_node("Text") as Label
	_note = UI.label("", 16, UI.TEXT_DIM, "semi")
	_note.name = "DetailsNote"
	_note.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_note.custom_minimum_size.x = 420.0
	left.add_child(_note)
	_join = UI.button("", 24, "primary", Vector2(330, 64))
	_join.name = "DetailsJoin"
	_join.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	_join.add_theme_color_override("font_disabled_color", Color(1, 1, 1, 0.78))     # (ROOM FULL, ... readable on the greyed button)
	_join.pressed.connect(_join_pressed)
	foot.add_child(_join)
	var face := HBoxContainer.new()
	face.name = "JoinFace"
	face.alignment = BoxContainer.ALIGNMENT_CENTER
	face.add_theme_constant_override("separation", 10)
	face.mouse_filter = Control.MOUSE_FILTER_IGNORE
	UI.full_rect(face)
	_join.add_child(face)
	_join_word = UI.label("JOIN FOR" if paid else "JOIN", 28, UI.INK, "heavy")
	_join_word.name = "JoinWord"
	face.add_child(_join_word)
	if paid:
		var coin := LobbyCoins.coin_icon(30.0)
		face.add_child(coin)
		var n := UI.label(str(int(room.get("fee", 0))), 30, UI.INK, "heavy")
		n.name = "JoinFee"
		face.add_child(n)
		_join_money.assign([coin, n])
	for l: Node in face.get_children():
		if l is Label:
			(l as Label).vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_join_face = face


# ---------------------------------------------------------------- live

## Every TICK_S: the room as the list has it now (and a paid room's page every POLL_S), then _show.
func _tick() -> void:
	if paid:
		if not is_same(Server.open_list, _seen):
			_seen = Server.open_list
			var c := ServerApi.card_by_tid(_seen, String(room.get("tid", "")))
			_listed = not c.is_empty()
			if not _listed or int(c.get("paid", 0)) != places_taken():
				_poll_at = 0             # (gone from the list, or its players changed: the server's page says why / who, at once)
			if _listed:
				room = c.duplicate()
		if Time.get_ticks_msec() >= _poll_at and not _asking and not state in ["closed", "started", "shut"]:
			_ask_page()
	else:
		var e := NetRooms.hub().card_of(String(room.get("id", "")))
		_gone = e.is_empty() or String(e.get("code", "")) != String(room.get("code", ""))
		if not _gone and NetRooms.shown(e) != NetRooms.shown(room):
			room = e.duplicate()
	_show()


## GET /v1/t/<tid> (ServerApi.fetch_challenge): the names and the state; POLL_S to the next one.
func _ask_page() -> void:
	var tid := String(room.get("tid", ""))
	if tid == "":
		return
	_asking = true
	_poll_at = Time.get_ticks_msec() + int(POLL_S * 1000.0)
	Server.fetch_challenge(tid, _on_page)


func _on_page(ok: bool, got: Dictionary) -> void:
	_asking = false
	if not ok:
		return
	if String(got.get("state", "")) in ["refunded", "gone"] and not page.is_empty():
		got = got.duplicate()            # (called off: its fees went back, so no one holds a place now; the
		for k: String in ["paid", "names", "host_in"]:    # places keep the players it had)
			got[k] = page.get(k, got.get(k))
	page = got
	if int(got.get("paid", -1)) >= 0:
		room.paid = int(got.paid)
	if String(got.get("state", "")) == "open":
		_listed = true               # (the server says it is open: a list that missed it was cut short)
	_show()


## Every part that changes, from `room`, `page` and the state now.
func _show() -> void:
	var me := Game.cloud.my_id if Game.cloud else ""
	var now_ms := Cloud.unix_ms() + Server.server_offset
	var paid_in := paid and String(room.get("tid", "")) != "" and String(Server.paid.get("tid", "")) == String(room.get("tid", ""))
	var was := state
	state = paid_state(room, page, _listed, now_ms, Server.closed_why("paid"), me) if paid else free_state({} if _gone else room)
	var chip := STATE_WORDS.get(state, "") as String
	if state == "open":
		chip = (ServerApi.left_text(left_ms(room, page, now_ms)) if paid else "OPEN")
		if chip == "":
			chip = "OPEN"
	_put_text(_chip_l, chip)
	if was != state:
		var col := PrizeBanner.GOLD_HI if paid else OPEN_GREEN
		match state:
			"full", "closed", "shut":
				col = UI.BAD.lightened(0.3)
			"started", "playing":
				col = RoomList.PLAYING_GOLD
			"update", "mine":
				col = UI.TEXT_DIM
		_chip_l.add_theme_color_override("font_color", col)
		_chip.add_theme_stylebox_override("panel", UI.chamfer(Color(0, 0, 0, 0.5), 6, 1, Color(col, 0.7), 14.0, ["br"]))
	var total := int(room.get("total", 2))
	var n := clampi(places_taken(), 0, total)
	_put_text(_count_l, "%d / %d" % [n, total])
	var names: Array = page.get("names", []) if paid else []
	var list := places(total, n, host_of(room, paid), names, bool(page.get("host_in", false)) if paid else true)
	var free_word := "OPEN" if state in ["open", "full", "mine"] else "-"     # (a place no one can take now: no OPEN)
	for i in mini(list.size(), _slots.size()):
		var who := String(list[i][0])
		var parts: Array = _slots[i]
		var nl := parts[0] as Label
		_put_text(nl, who if who != "" else free_word)
		_put_color(nl, UI.TEXT if who != "" else Color(1, 1, 1, 0.38))
		(parts[1] as Label).visible = bool(list[i][1])
		(parts[2] as Control).modulate = Color(1, 1, 1, 1.0 if who != "" else 0.3)
	if paid:
		_put_text(_coins_l, "%s COINS" % LobbyCoins.deposit_text())
		_put_text(_gems_l, "%s DIAMONDS" % LobbyCoins.win_text())
		var words := pool_words(int(room.get("fee", 0)), int(room.get("size", 1)), int(page.get("pot", -1)))
		_put_text(_pool_head, String(words[0]))
		_put_text(_pool_l, String(words[1]))
		_put_text(_share_l, String(words[2]))
	var note := ""
	var note_col := UI.TEXT_DIM
	if state == "shut":
		note = Server.closed_why("paid")
	elif state != "open":
		note = String(STATE_NOTES.get(state, ""))
	elif paid:
		var fee := int(room.get("fee", 0))
		if paid_in:
			note = "Your fee for this room is paid: JOIN takes you in."
		elif LobbyCoins.short_of(fee):
			note = "You need %d more coins to join: add coins on the COINS page." % (fee - Server.total_coins())
			note_col = UI.BAD.lightened(0.3)
		else:
			note = LobbyCoins.fee_split_text(fee)     # (the coins do not cover it: what the diamonds pay)
			if note == "":
				note = "The fee is taken from your coins first, then your diamonds."
		if bool(room.get("pw", false)):
			note += " The host's password is asked when you join."
	elif bool(room.get("pw", false)):
		note = "The host's password is asked when you join."
	_put_text(_note, note)
	_put_color(_note, note_col)
	var can := state == "open"
	_join.disabled = not can
	_join_face.visible = can
	for m: Control in _join_money:
		m.visible = not paid_in              # (the fee is paid already: JOIN alone)
	_put_text(_join_word, "JOIN" if paid_in or not paid else "JOIN FOR")
	_put_button_text(_join, "" if can else String(STATE_WORDS.get(state, "")))


## JOIN: the sheet closes, then the room is joined as its card's JOIN does (a paid room: the fee
## asked first, LobbyFriends.join_paid; a free room: LobbyFriends.room_tapped, at its host's card).
func _join_pressed() -> void:
	_show()                              # (the newest state: a room that just filled is not joined)
	if state != "open":
		return
	var r := room.duplicate()
	var friends := lf
	var is_paid := paid
	close(true)
	if is_paid:
		friends.join_paid(r)
	else:
		friends.room_tapped(r, false, true)


static func _put_text(l: Label, t: String) -> void:
	if l and l.text != t:
		l.text = t


static func _put_color(l: Label, c: Color) -> void:
	if l and l.get_theme_color("font_color") != c:
		l.add_theme_color_override("font_color", c)


static func _put_button_text(b: Button, t: String) -> void:
	if b.text != t:
		b.text = t
